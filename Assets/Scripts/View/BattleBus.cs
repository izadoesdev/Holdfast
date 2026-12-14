using System.Collections.Generic;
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

        internal sealed class Voice
        {
            internal Sound Sound;
            internal volatile float Gain, Pan, Pitch=1, Cutoff=22000;
            internal volatile bool Playing, Started;
            internal bool Loop;
            internal int Delay;
            // An intermediate perspective shares one onset, pan, pitch and
            // lifetime. Only the overlap region needs the second PCM stream.
            internal Sound Far;
            internal float Perspective;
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
            }

            // Audio thread: immutable PCM, no Unity object calls or allocations.
            internal void Mix(float[] data,int channels,int rate)
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                if (Sound.Samples==null) Sound.Read();
                if (Far!=null && Far.Samples==null) Far.Read();
                if (Sound.Samples==null || (Far!=null && Far.Samples==null)) return;
#endif
                int frames=data.Length/channels;
                if (Delay>=frames) { Delay-=frames; return; }
                int start=Delay*channels;
                Delay=0;
                bool first=!Started;
                Started=true;
                float pan=Pan, gain=Gain, pitch=Pitch;
                float left=gain*Mathf.Sqrt(1-pan),right=gain*Mathf.Sqrt(1+pan);
                float smooth=1f-Mathf.Exp(-1f/(.004f*rate));
                float filter=1f-Mathf.Exp(-6.283185f*Cutoff/rate);
                bool live=Render(ref direct,Sound,Loop ? 1 : Sound.Trim*Mathf.Sqrt(1-Perspective));
                if (Far!=null) live|=Render(ref distant,Far,Far.Trim*Mathf.Sqrt(Perspective));
                if (!live) Playing=false;

                bool Render(ref Track track,Sound source,float weight)
                {
                    var pcm=source.Samples;
                    int stride=source.Channels, count=pcm.Length/stride;
                    double step=(double)source.Rate*pitch/rate;
                    float toLeft=left*weight,toRight=right*weight;
                    if (first)
                    {
                        track.Cursor=Seek*source.Rate;
                        // One-shots have authored attacks. Only a loop or a
                        // seek into the middle of a waveform needs a fade-in.
                        if (!Loop && Seek==0) { track.Left=toLeft; track.Right=toRight; }
                    }
                    int other=stride>1?1:0;
                    for (int i=start;i<data.Length;i+=channels)
                    {
                        if (track.Cursor>=count)
                        {
                            if (!Loop) return false;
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
                        if (channels==1) data[i]+=(track.Left*track.LowL+track.Right*track.LowR)*.5f;
                        else { data[i]+=track.Left*track.LowL; data[i+1]+=track.Right*track.LowR; }
                        track.Cursor+=step;
                    }
                    return true;
                }
            }
        }

        static readonly Dictionary<AudioClip,Sound> library=new();
        readonly List<Voice> voices=new();
        int rate;
        float limiter=1;
        internal volatile bool Suspended;
        internal volatile int Rendered;

        internal static Sound Decode(AudioClip clip)
        {
            if (!library.TryGetValue(clip,out var sound)) library.Add(clip,sound=new Sound(clip));
            return sound;
        }

        internal void Open()
        {
            rate=AudioSettings.outputSampleRate;
#if !UNITY_WEBGL || UNITY_EDITOR
            var output=gameObject.AddComponent<AudioSource>();
            output.playOnAwake=false;
            output.priority=0;
            output.spatialBlend=0;
            output.loop=true;
            output.Play();
#endif
        }

        internal Voice Create()
        {
            var voice=new Voice();
            lock (voices) voices.Add(voice);
            return voice;
        }

        internal void StartVoice(Voice v,AudioClip clip,float delay,float seek,bool loop,
            AudioClip far=null,float perspective=0)
        {
            var sound=Decode(clip);
            var distant=far ? Decode(far) : null;
            lock (voices)
            {
                v.Reset();
                v.Sound=sound;
                v.Far=distant;
                v.Perspective=distant!=null ? perspective : 0;
                v.Loop=loop;
                v.Seek=seek;
                v.Delay=Mathf.RoundToInt(delay*rate);
                v.Playing=true;
            }
        }

        internal void StopVoice(Voice v)
        {
            lock (voices)
            {
                v.Reset();
            }
        }

        internal void Retime(Voice v,float remaining)
        {
            lock (voices)
            {
                if (!v.Playing) return;
                if (v.Sound.Samples==null) return;
                float cursor=v.Started?(float)(v.Cursor/v.Sound.Rate):v.Seek;
                var timing=FieldAudio.RushTiming(v.Sound.Clip.length,cursor,remaining);
                v.Pitch=timing.pitch;
                v.Seek=timing.cursor;
                v.Cursor=timing.cursor*v.Sound.Rate;
            }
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
        void Mix(float[] data,int channels)
        {
            System.Array.Clear(data,0,data.Length);
            if (Suspended || rate<=0) return;
            lock (voices)
                foreach (var v in voices)
                {
                    if (!v.Playing) continue;
                    bool first=!v.Started && !v.Loop;
                    v.Mix(data,channels,rate);
                    if (first && v.Started) ++Rendered;
                }
            // Linked lookahead over this actual stereo block. Attack before
            // the first peak; recover without changing the stereo image.
            float peak=.5f;
            for (int i=0;i<data.Length;i++) peak=Mathf.Max(peak,Mathf.Abs(data[i]));
            limiter=Mathf.Min(.5f/peak,limiter+3f*data.Length/(rate*channels));
            for (int i=0;i<data.Length;i++) data[i]*=limiter;
        }
    }
}
