using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Siltline
{
    // One native stereo generator. Unity ranks this, not the individual
    // reports and engines, against the scene's real voice budget.
    internal sealed class BattleBus : MonoBehaviour
    {
        internal sealed class Sound
        {
            internal readonly AudioClip Clip;
            internal float[] Samples;
            internal int Rate, Channels;
            internal float Length;
            internal float Trim=1;
            internal Sound(AudioClip clip)
            {
                Clip=clip;
                if (clip.loadState!=AudioDataLoadState.Loaded) clip.LoadAudioData();
                Read();
            }

            internal void Read()
            {
                var clip=Clip;
#if UNITY_WEBGL && !UNITY_EDITOR
                if (clip.loadState!=AudioDataLoadState.Loaded) return;
#endif
                Rate=clip.frequency;
                Channels=clip.channels;
                Length=clip.length;
                Samples=new float[clip.samples*Channels];
                if (Samples.Length==0 || !clip.GetData(Samples,0))
                    throw new System.InvalidOperationException("Cannot decode "+clip.name);
                // Match the loudest half-second to the reference report
                // (-16.5 dBFS RMS). Late-building whistles keep their attack.
                int window=System.Math.Min(Samples.Length,Rate*Channels/2);
                double energy=0,peak=0;
                for (int i=0;i<Samples.Length;i++)
                {
                    energy+=Samples[i]*Samples[i];
                    if (i>=window) energy-=Samples[i-window]*Samples[i-window];
                    if (energy>peak) peak=energy;
                }
                if (peak>0) Trim=.15f/Mathf.Sqrt((float)(peak/window));
            }
        }

        // A single shared return for the whole field. The mono recordings
        // already carry valley echoes. Send only the brief leading impulse,
        // so a long recording cannot keep exciting the room.
        internal readonly struct Send
        {
            internal readonly float Left, Right, Scatter;
            internal readonly int Delay;

            internal Send(in FieldAcoustics.Path path,float amount,int rate)
            {
                Delay=Mathf.RoundToInt(path.Delay*rate);
                Left=amount*path.Echo*Mathf.Sqrt(1-path.EchoPan);
                Right=amount*path.Echo*Mathf.Sqrt(1+path.EchoPan);
                Scatter=amount*(.12f+.52f*path.Echo);
            }
        }

        internal sealed class Reverb
        {
            // The callback writes the block ahead of the read head. Leave
            // enough room for both that block and the longest wall path.
            struct Frame { public float Left, Right, In, A, B, C, D; }
            readonly Frame[] line;
            readonly int mask, a, b, c, d, tail;
            readonly float filter;
            int cursor, remaining;
            float left, right, x, y, z, w;

            internal Reverb(int rate,int frames)
            {
                line=new Frame[Mathf.NextPowerOfTwo(frames+Mathf.CeilToInt(rate*.07f))];
                mask=line.Length-1;
                a=Mathf.RoundToInt(rate*.0271f);
                b=Mathf.RoundToInt(rate*.0349f);
                c=Mathf.RoundToInt(rate*.0437f);
                d=Mathf.RoundToInt(rate*.0577f);
                filter=1-Mathf.Exp(-6.283185f*4650/rate);
                tail=rate*2;
            }

            internal void Add(int frame,float sample,in Send send)
            {
                ref var tap=ref line[(cursor+frame+send.Delay)&mask];
                tap.Left+=sample*send.Left;
                tap.Right+=sample*send.Right;
                tap.In+=sample*send.Scatter;
                remaining=tail;
            }

            internal void Clear()
            {
                if (remaining==0) return;
                System.Array.Clear(line,0,line.Length);
                left=right=x=y=z=w=0;
                remaining=0;
            }

            internal void Mix(float[] data,int channels)
            {
                if (remaining==0) return;
                for (int i=0;i<data.Length;i+=channels)
                {
                    var tap=line[cursor];
                    line[cursor]=default;
                    left+=filter*(tap.Left-left);
                    right+=filter*(tap.Right-right);
                    // Four different paths exchange energy after each
                    // bounce. The orthogonal reflection preserves energy
                    // before damping, so the tail can only decay.
                    x+=filter*(tap.A-x);
                    y+=filter*(tap.B-y);
                    z+=filter*(tap.C-z);
                    w+=filter*(tap.D-w);
                    float sum=.5f*(x+y+z+w);
                    line[(cursor+a)&mask].A=tap.In+.66f*(sum-x);
                    line[(cursor+b)&mask].B=tap.In+.66f*(sum-y);
                    line[(cursor+c)&mask].C=tap.In+.66f*(sum-z);
                    line[(cursor+d)&mask].D=tap.In+.66f*(sum-w);
                    float l=left+.71f*(x+z), r=right+.71f*(y+w);
                    if (channels==1) data[i]+=.5f*(l+r);
                    else { data[i]+=l; data[i+1]+=r; }
                    cursor=(cursor+1)&mask;
                }
                if (remaining<=data.Length/channels) Clear();
                else remaining-=data.Length/channels;
            }
        }

        internal sealed class Voice
        {
            internal Sound Sound;
            internal volatile float Gain, Pan, Pitch=1, Cutoff=22000;
            internal volatile bool Playing, Started;
            internal bool Loop, Duck;
            internal int Delay;
            internal long Arrival;
            // An intermediate perspective shares one onset, pan, pitch and
            // lifetime. Only the overlap region needs the second PCM stream.
            internal Sound Far;
            internal float Perspective;
            internal Send Return;
            Track direct, distant;
            internal double Cursor { get => direct.Cursor; set => direct.Cursor=value; }
            struct Track
            {
                public double Cursor;
                public float Left, Right, LowL, LowR;
            }
            internal float Seek;

            internal void Reset()
            {
                Playing=Started=false;
                direct=distant=default;
                Far=null;
                Perspective=0;
                Return=default;
            }

            // Audio thread: immutable PCM, no Unity object calls or allocations.
            internal static float Smoothing(int rate) => 1f-Mathf.Exp(-1f/(.004f*rate));

            internal void Mix(float[] data,int channels,int rate,Reverb room=null) =>
                Playing=RenderBlock(data,channels,rate,room,Smoothing(rate));

            internal float FilterHz;
            float coefficient;
            int filterRate;

            internal bool RenderBlock(float[] data,int channels,int rate,Reverb room,float smooth,float combatGain=1)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                if (Sound.Samples==null) Sound.Read();
                if (Far!=null && Far.Samples==null) Far.Read();
                if (Sound.Samples==null || (Far!=null && Far.Samples==null)) return true;
#endif
                int frames=data.Length/channels;
                if (Delay>=frames) { Delay-=frames; return true; }
                int offset=Delay;
                int start=offset*channels;
                Delay=0;
                bool first=!Started;
                Started=true;
                float pan=Pan, gain=Duck ? Gain*combatGain : Gain, pitch=Pitch;
                float left=gain*Mathf.Sqrt(1-pan),right=gain*Mathf.Sqrt(1+pan);
                float target=Cutoff;
                // Cuts zero FilterHz and pooled voices always begin a new attack.
                if (first || FilterHz<=0 || FilterHz!=target || filterRate!=rate)
                {
                    FilterHz=first ? target : FieldAcoustics.SmoothCutoff(FilterHz,target,frames/(float)rate);
                    coefficient=1f-Mathf.Exp(-6.283185f*FilterHz/rate);
                    filterRate=rate;
                }
                float filter=coefficient;
                bool live=Render(ref direct,Sound,Loop ? 1 : Sound.Trim*Mathf.Sqrt(1-Perspective));
                if (Far!=null) live|=Render(ref distant,Far,Far.Trim*Mathf.Sqrt(Perspective));
                return live;

                bool Render(ref Track state,Sound source,float weight)
                {
                    // Only the mixer uses this cursor and filter history. Keep
                    // them local across the block, including the last partial one.
                    var track=state;
                    var pcm=source.Samples;
                    int stride=source.Channels, count=pcm.Length/stride;
                    double step=(double)source.Rate*pitch/rate;
                    float toLeft=left*weight,toRight=right*weight;
                    int pulse=room!=null && Return.Scatter>0 ? source.Rate/5 : 0;
                    float fade=pulse>0 ? 1f/pulse : 0;
                    int frame=offset;
                    if (first)
                    {
                        track.Cursor=Seek*source.Rate;
                        // One-shots have authored attacks. Only a loop or a
                        // seek into the middle of a waveform needs a fade-in.
                        if (!Loop && Seek==0) { track.Left=toLeft; track.Right=toRight; }
                    }
                    // Every field report is mono. The usual block has no loop
                    // boundary, second channel or early reflections left.
                    if (stride==1 && channels==2 && track.Cursor>=pulse &&
                        track.Cursor+step*(frames-offset)<count-1)
                    {
                        double cursor=track.Cursor;
                        float low=track.LowL, l=track.Left, r=track.Right;
                        bool ramp=l!=toLeft || r!=toRight;
                        for (int i=start;i<data.Length;i+=2)
                        {
                            int a=(int)cursor;
                            float blend=(float)(cursor-a);
                            low+=filter*(pcm[a]+(pcm[a+1]-pcm[a])*blend-low);
                            if (ramp)
                            {
                                l+=(toLeft-l)*smooth;
                                r+=(toRight-r)*smooth;
                            }
                            data[i]+=l*low;
                            data[i+1]+=r*low;
                            cursor+=step;
                        }
                        state=new Track { Cursor=cursor, Left=l, Right=r, LowL=low, LowR=low };
                        return true;
                    }
                    int other=stride>1?1:0;
                    for (int i=start;i<data.Length;i+=channels)
                    {
                        if (track.Cursor>=count)
                        {
                            if (!Loop) { state=track; return false; }
                            track.Cursor%=count;
                        }
                        int sample=(int)track.Cursor;
                        float blend=(float)(track.Cursor-sample);
                        int a=sample*stride,b=a+stride;
                        if (b==pcm.Length) b=Loop?0:a;
                        track.LowL+=filter*(pcm[a]+(pcm[b]-pcm[a])*blend-track.LowL);
                        // A mono source has only one filter history. Apply the
                        // independent stereo gains below, after interpolation.
                        if (other==0) track.LowR=track.LowL;
                        else track.LowR+=filter*(pcm[a+other]+(pcm[b+other]-pcm[a+other])*blend-track.LowR);
                        track.Left+=(toLeft-track.Left)*smooth;
                        track.Right+=(toRight-track.Right)*smooth;
                        float l=track.Left*track.LowL,r=track.Right*track.LowR;
                        if (channels==1) data[i]+=(l+r)*.5f;
                        else { data[i]+=l; data[i+1]+=r; }
                        if (sample<pulse) room.Add(frame++,(l+r)*.5f*(1-sample*fade),Return);
                        track.Cursor+=step;
                    }
                    state=track;
                    return true;
                }
            }
        }

        // The game controls the requested voice immediately. The mixer can
        // still be finishing a block with the previous one after a stop.
        internal sealed class Channel
        {
            internal Voice Source=new();
            Voice spare;
            internal bool Playing => Source.Playing;
            internal bool Started => Source.Started;
            internal float Gain { get => Source.Gain; set => Source.Gain=value; }
            internal float Pan { get => Source.Pan; set => Source.Pan=value; }
            internal float Pitch { get => Source.Pitch; set => Source.Pitch=value; }
            internal float Cutoff { get => Source.Cutoff; set => Source.Cutoff=value; }

            internal Voice Prepare()
            {
                if (Source.Playing)
                {
                    var next=spare is { Playing:false } ? spare : new Voice();
                    next.Gain=Gain;
                    next.Pan=Pan;
                    next.Pitch=Pitch;
                    next.Cutoff=Cutoff;
                    spare=Source;
                    Source=next;
                }
                Source.Reset();
                return Source;
            }

            // Mixer only, in creation order for identical floating-point sums.
            internal Channel Next;
            internal Voice Active;
        }

        static readonly Dictionary<AudioClip,Sound> library=new();
        enum Op { Create, Start, Stop, Retime, Cut, ResetMix }
        (Op op,Channel channel,Voice voice,float remaining)[] commands=new (Op,Channel,Voice,float)[128];
        int written,consumed;
        Channel firstChannel, lastChannel;
        int rate;
        float smoothing;
        long nextFrame;
        internal long SampleClock => Volatile.Read(ref nextFrame);
        Reverb room;
        internal volatile bool MuteReturns, Speaking;
        float combatGain=1;
        float limiter=1;
        internal volatile bool Suspended;
        internal volatile int Rendered, Finished;

        internal static Sound Decode(AudioClip clip)
        {
            if (!library.TryGetValue(clip,out var sound)) library.Add(clip,sound=new Sound(clip));
            return sound;
        }

        internal static void ReleaseGenerated(AudioClip clip)
        {
            if (!clip) return;
            library.Remove(clip);
            Object.Destroy(clip);
        }

        internal void Configure(int sampleRate,int frames)
        {
            rate=sampleRate;
            smoothing=Voice.Smoothing(rate);
            room=new Reverb(rate,Mathf.Max(1024,frames));
        }

        internal void Open()
        {
            AudioSettings.GetDSPBufferSize(out int frames,out _);
            Configure(AudioSettings.outputSampleRate,frames);
#if !UNITY_WEBGL || UNITY_EDITOR
            var output=gameObject.AddComponent<AudioSource>();
            output.playOnAwake=false;
            output.priority=0;
            output.spatialBlend=0;
            output.loop=true;
            output.Play();
#endif
        }

        // One game-thread producer, one DSP reader. A growing ring keeps
        // the old indices valid for an audio block already reading its snapshot.
        void Post(Op op,Channel channel=null,Voice voice=null,float remaining=0)
        {
            var ring=commands;
            if (unchecked(written-Volatile.Read(ref consumed))==ring.Length)
            {
                var larger=new (Op,Channel,Voice,float)[ring.Length*2];
                ring.CopyTo(larger,0);
                ring.CopyTo(larger,ring.Length);
                Volatile.Write(ref commands,larger);
                ring=larger;
            }
            ring[written&(ring.Length-1)]=(op,channel,voice,remaining);
            Volatile.Write(ref written,unchecked(written+1));
        }

        internal Channel Create()
        {
            var channel=new Channel();
            Post(Op.Create,channel);
            return channel;
        }

        internal void StartVoice(Channel channel,AudioClip clip,float delay,float seek,bool loop) =>
            StartVoice(channel,Decode(clip),delay,seek,loop);

        internal void StartVoice(Channel channel,Sound sound,float delay,float seek,bool loop,
            Sound distant=null,float perspective=0,FieldAcoustics.Path path=default,float send=0,long emitted=-1,bool duck=false)
        {
            var v=channel.Prepare();
            v.Sound=sound;
            v.Far=distant;
            v.Perspective=distant!=null ? perspective : 0;
            if (send>0) v.Return=new Send(path,send,rate);
            v.Loop=loop;
            v.Duck=duck;
            v.Seek=seek;
            v.Arrival=(emitted<0 ? SampleClock : emitted)+Mathf.RoundToInt(delay*rate);
            v.Playing=true;
            Post(Op.Start,channel,v);
        }

        internal void StopVoice(Channel channel)
        {
            channel.Prepare();
            Post(Op.Stop,channel);
        }

        internal void Retime(Channel channel,float remaining)
        {
            Post(Op.Retime,channel,remaining:remaining);
        }

        internal void ListenerCut()
        {
            Post(Op.Cut);
        }

        internal void ResetMix()
        {
            // Drop the old tail after the queued stops, before any new sounds.
            Post(Op.ResetMix);
#if UNITY_WEBGL && !UNITY_EDITOR
            FieldClose(stream);
#endif
        }

        void Drain()
        {
            int end=Volatile.Read(ref written);
            if (consumed==end) return;
            var ring=Volatile.Read(ref commands);
            for (int i=consumed;i!=end;i=unchecked(i+1))
            {
                var (op,channel,voice,remaining)=ring[i&(ring.Length-1)];
                if (op==Op.Create)
                {
                    if (lastChannel==null) firstChannel=channel;
                    else lastChannel.Next=channel;
                    lastChannel=channel;
                    continue;
                }
                if (op is Op.ResetMix or Op.Cut)
                {
                    room.Clear();
                    if (op==Op.ResetMix) limiter=1;
                    else
                        for (var c=firstChannel;c!=null;c=c.Next)
                            if (c.Active is Voice old)
                            {
                                old.Return=default;
                                old.FilterHz=0;
                            }
                    continue;
                }
                var v=channel.Active;
                if (op!=Op.Retime)
                {
                    if (op==Op.Start) voice.Delay=(int)System.Math.Max(0,voice.Arrival-nextFrame);
                    channel.Active=voice;
                    if (v!=null) v.Playing=false;
                    continue;
                }
                if (v?.Sound.Samples==null) continue;
                remaining-=v.Delay/(float)rate;
                if (remaining<=0)
                {
                    channel.Active=null;
                    v.Playing=false;
                    ++Finished;
                    continue;
                }
                float cursor=v.Started?(float)(v.Cursor/v.Sound.Rate):v.Seek;
                var timing=FieldAudio.RushTiming(v.Sound.Length,cursor,remaining);
                v.Pitch=timing.pitch;
                v.Seek=timing.cursor;
                v.Cursor=timing.cursor*v.Sound.Rate;
            }
            Volatile.Write(ref consumed,end);
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        // Web has no Unity DSP callback. Feed the same stereo blocks to
        // Web Audio, allowing for variable intervals between animation frames.
        readonly float[] block=new float[2048];
        static int nextStream;
        readonly int stream=++nextStream;
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int FieldBlocks(int id,int rate,float volume,int paused);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void FieldWrite(float[] data,int frames);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void FieldClose(int id);
        void LateUpdate()
        {
            int count=FieldBlocks(stream,rate,AudioListener.volume,AudioListener.pause || Suspended ? 1:0);
            for (int i=0;i<count;i++)
            {
                Mix(block,2);
                FieldWrite(block,block.Length/2);
            }
        }
        void OnDisable() => FieldClose(stream);
#else
        void OnAudioFilterRead(float[] data,int channels) => Mix(data,channels);
#endif
        internal void Mix(float[] data,int channels)
        {
            System.Array.Clear(data,0,data.Length);
            if (Suspended || rate<=0) return;
            Drain();
            // One clock for all layers. Paused blocks consume no propagation time.
            int frames=data.Length/channels;
            Volatile.Write(ref nextFrame,nextFrame+frames);
            // Make room for speech by at most 1.5 dB. Warnings and passes keep their full attacks.
            bool speaking=Speaking;
            float target=speaking ? .84139514f : 1;
            if (combatGain!=target)
                combatGain=Mathf.Lerp(combatGain,target,1-Mathf.Exp(-(float)frames/rate/(speaking ? .04f : .2f)));
            var returns=MuteReturns ? null : room;
            if (returns==null) room.Clear();
            for (var channel=firstChannel;channel!=null;channel=channel.Next)
            {
                var v=channel.Active;
                if (v==null) continue;
                bool first=!v.Started && !v.Loop;
                bool live=v.RenderBlock(data,channels,rate,returns,smoothing,combatGain);
                if (first && v.Started) ++Rendered;
                if (!live)
                {
                    channel.Active=null;
                    v.Playing=false; // publish only after the final read
                    ++Finished;
                }
            }
            returns?.Mix(data,channels);
            // Linked lookahead over this actual stereo block. Attack before
            // the first peak; recover without changing the stereo image.
            float peak=.5f;
            for (int i=0;i<data.Length;i++) peak=Mathf.Max(peak,Mathf.Abs(data[i]));
            limiter=Mathf.Min(.5f/peak,limiter+3f*data.Length/(rate*channels));
            if (limiter==1) return;
            for (int i=0;i<data.Length;i++) data[i]*=limiter;
        }
    }
}
