using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Siltline
{
    // One native stereo generator. Unity ranks this, not the individual
    // reports and engines, against the scene's real voice budget.
    //
    // Close passes and warnings keep more presence than general fire under
    // speech. The company net runs through its own
    // radio set, and what is loud around the man who speaks is in his microphone.
    internal sealed class BattleBus : MonoBehaviour
    {
        // Leave headroom for the main guns. The handset input has its own level control.
        internal const float Reference=.65f;

        // Measure the recorded crack under the same envelope used at playback.
        static float CrackEnvelope(float seconds) => .17f+1.58f/(1+12*seconds);
        internal enum Route : byte { Close, Battle, Microphone }

        // Short mono takes use just the signed bits needed for each 64 frames.
        // A block takes one 64-bit word per bit of depth. Seeking and retiming do not require a decoder history.
        internal sealed class Pcm
        {
            internal readonly int Length;
            internal readonly float[] Raw;
            readonly int[] starts;
            readonly ulong[] words;

            internal Pcm(float[] samples) { Raw=samples; Length=samples.Length; }

            internal Pcm(System.ReadOnlySpan<float> samples)
            {
                Length=samples.Length;
                starts=new int[(Length+63)/64+1];
                for (int block=0;block<starts.Length-1;block++)
                {
                    int mask=0, end=System.Math.Min(Length,(block+1)*64);
                    for (int i=block*64;i<end;i++)
                    {
                        int v=Sample(samples[i]);
                        mask|=v^(v>>31);
                    }
                    int bits=1;
                    while (mask!=0) { bits++; mask>>=1; }
                    starts[block+1]=starts[block]+bits;
                }
                words=new ulong[starts[starts.Length-1]+1];
                for (int i=0;i<Length;i++)
                {
                    int block=i>>6,bits=starts[block+1]-starts[block],bit=(i&63)*bits;
                    int at=starts[block]+(bit>>6),shift=bit&63;
                    ulong v=(uint)Sample(samples[i])&((1u<<bits)-1);
                    words[at]|=v<<shift;
                    if (shift+bits>64) words[at+1]|=v>>(64-shift);
                }

                static int Sample(float x) => Mathf.Clamp(Mathf.RoundToInt(x*32768),-32768,32767);
            }

            internal float this[int i]
            {
                get
                {
                    if (Raw!=null) return Raw[i];
                    int block=i>>6,bits=starts[block+1]-starts[block],bit=(i&63)*bits;
                    int at=starts[block]+(bit>>6),shift=bit&63;
                    ulong v=words[at]>>shift;
                    if (shift+bits>64) v|=words[at+1]<<(64-shift);
                    return ((int)v<<(32-bits)>>(32-bits))*(1f/32768);
                }
            }

            internal void Expand(int first,int end,float[] output)
            {
                int dst=0;
                for (int block=first>>6;block*64<end;block++)
                {
                    int at=starts[block],bits=starts[block+1]-at,left=32-bits;
                    ulong data=words[at++];
                    int available=64;
                    for (int n=0;n<64;n++)
                    {
                        if (available<bits)
                        {
                            ulong next=words[at++];
                            output[dst++]=((int)(data|(next<<available))<<left>>left)*(1f/32768);
                            data=next>>(bits-available);
                            available+=64-bits;
                            continue;
                        }
                        output[dst++]=((int)data<<left>>left)*(1f/32768);
                        data>>=bits;
                        available-=bits;
                    }
                }
            }
        }

        internal sealed class Sound
        {
            internal readonly AudioClip Clip;
            internal Pcm Samples;
            internal int Rate, Channels;
            internal float Length;
            internal float Trim=1, Attack, Crack;

            internal Sound(AudioClip clip) : this(clip,out var sums) => sums?.Invoke();

            // Unity gives the samples to the main thread only. What is worked out from the copy is handed back, for any thread.
            internal Sound(AudioClip clip,out System.Action sums)
            {
                Clip=clip;
                if (clip.loadState!=AudioDataLoadState.Loaded) clip.LoadAudioData();
                sums=Copy();
            }

            internal void Read() => Copy()?.Invoke();

            // A laptop's speakers give little below this, and a loop may lose this much of itself to that.
            internal const float SpeakerHz=250, SpeakerLoss=6;

            // What a loop loses on such speakers, in dB.
            internal static float Lost(System.ReadOnlySpan<float> loop,int rate)
            {
                var first=RadioSet.Biquad.Pass(SpeakerHz,rate,true);
                var second=first;
                double all=0, through=0;
                // Round the loop once before counting, so the seam is filtered like any other sample.
                for (int i=-loop.Length;i<loop.Length;i++)
                {
                    float x=loop[i<0 ? i+loop.Length : i], high=second.Run(first.Run(x));
                    if (i<0) continue;
                    all+=x*x;
                    through+=high*high;
                }
                return through>0 ? 10*Mathf.Log10((float)(all/through)) : float.PositiveInfinity;
            }

            // The loop's own sound above the corner is raised until it loses no more than that, at the same level as before.
            internal static void ForSmallSpeakers(System.Span<float> loop,int rate)
            {
                if (Lost(loop,rate)<=SpeakerLoss) return;
                var lifted=new float[loop.Length];
                float low=0, high=24;
                for (int step=0;step<10;step++)
                {
                    float shelf=(low+high)*.5f;
                    Shelve(loop,lifted,shelf,rate);
                    if (Lost(lifted,rate)>SpeakerLoss) low=shelf; else high=shelf;
                }
                Shelve(loop,lifted,high,rate);
                double before=0, after=0;
                for (int i=0;i<loop.Length;i++)
                {
                    before+=loop[i]*loop[i];
                    after+=lifted[i]*lifted[i];
                }
                float level=Mathf.Sqrt((float)(before/after));
                for (int i=0;i<loop.Length;i++) loop[i]=lifted[i]*level;

                static void Shelve(System.ReadOnlySpan<float> from,float[] to,float decibels,int rate)
                {
                    var shelf=RadioSet.Biquad.Shelf(SpeakerHz,rate,decibels);
                    for (int i=-from.Length;i<from.Length;i++)
                    {
                        float y=shelf.Run(from[i<0 ? i+from.Length : i]);
                        if (i>=0) to[i]=y;
                    }
                }
            }

            System.Action Copy()
            {
                var clip=Clip;
#if UNITY_WEBGL && !UNITY_EDITOR
                if (clip.loadState!=AudioDataLoadState.Loaded) return null;
#endif
                Rate=clip.frequency;
                Channels=clip.channels;
                Length=clip.length;
                int count=clip.samples*Channels;
                bool pack=Channels==1 && !clip.preloadAudioData && clip.name.Length>0 && char.IsDigit(clip.name[^1]);
                var buffer=pack ? System.Buffers.ArrayPool<float>.Shared.Rent(count) : new float[count];
                if (count==0 || !clip.GetData(new System.Span<float>(buffer,0,count),0))
                {
                    if (pack) System.Buffers.ArrayPool<float>.Shared.Return(buffer);
                    throw new System.InvalidOperationException("Cannot decode "+clip.name);
                }
                // An engine that idles is nearly all bass, and its loop holds nothing but what it sounds like.
                bool engine=Channels==1 && clip.name.StartsWith("Engine",System.StringComparison.Ordinal) && !char.IsDigit(clip.name[^1]);
                return () =>
                {
                    var pcm=new System.Span<float>(buffer,0,count);
                    if (engine) ForSmallSpeakers(pcm,Rate);
                    // Match the loudest half-second to the reference report
                    // (-16.5 dBFS RMS). Late-building whistles keep their attack.
                    int window=System.Math.Min(pcm.Length,Rate*Channels/2);
                    double energy=0,peak=0;
                    for (int i=0;i<pcm.Length;i++)
                    {
                        energy+=pcm[i]*pcm[i];
                        if (i>=window) energy-=pcm[i-window]*pcm[i-window];
                        if (energy>peak) peak=energy;
                    }
                    // Do not amplify a short snap until it has the energy of
                    // half a second of sustained fire.
                    if (peak>0) Trim=Mathf.Min(3.6f,.15f/Mathf.Sqrt((float)(peak/window)));
                    // The same 50 ms of a report can sit at very different
                    // levels in two takes with the same half-second energy.
                    int onset=System.Math.Min(window,Rate*Channels/20);
                    double first=0, crack=0;
                    // Separate a tube's crack from its low pressure. The two
                    // have different levels in the distant recordings.
                    float low=0, follow=1-Mathf.Exp(-2*Mathf.PI*500/Rate);
                    for (int i=0;i<onset;i++)
                    {
                        float sample=pcm[i], high=sample-low;
                        first+=sample*sample;
                        float shaped=high*CrackEnvelope(i/(float)(Rate*Channels));
                        crack+=shaped*shaped;
                        low+=follow*high;
                    }
                    Crack=Trim*Mathf.Sqrt((float)(crack/onset));
                    Attack=Trim*Mathf.Sqrt((float)(first/onset));
                    Samples=pack ? new Pcm(pcm) : new Pcm(buffer);
                    if (pack) System.Buffers.ArrayPool<float>.Shared.Return(buffer);
#if UNITY_WEBGL && !UNITY_EDITOR
                    // The web has only the one thread, so this is still the main one.
                    if (pack) clip.UnloadAudioData();
#endif
                };
            }
        }

        // A single shared return for the whole field. The mono recordings
        // already carry valley echoes. Send only the brief leading impulse,
        // so a long recording cannot keep exciting the room.
        internal readonly struct Send
        {
            internal readonly float Left, Right, Scatter, FarLeft, FarRight, FarScatter;
            internal readonly int Delay, FarDelay;
            internal readonly int LeftDelay, RightDelay, FarLeftDelay, FarRightDelay;
            internal readonly float Pulse, Metres, Street, Damping;

            internal Send(in FieldAcoustics.Path path,float amount,int rate,bool report=false)
            {
                Metres=path.Distance;
                Delay=Mathf.RoundToInt(path.Delay*rate);
                // The take includes a diffuse roll. Leave the first distinct
                // reflection from each wall above it, with its own direction.
                float face=amount;
                if (report)
                {
                    face*=path.Room==null ? .32f : .12f;
                    amount*=.12f;
                }
                Left=face*path.Echo*Mathf.Sqrt(1-path.EchoPan);
                Right=face*path.Echo*Mathf.Sqrt(1+path.EchoPan);
                // Keep the two hard reflections. Repeated light reports
                // between houses lose most of their energy in the first bounce.
                bool street=path.OppositeFaces && path.ShortReport;
                float roll=amount*(street ? .12f : path.OppositeFaces ? .7f : 1);
                Damping=0;
                if (path.Room is Structure room)
                {
                    // A low furnished storey absorbs a return much sooner
                    // than a bare shed. Use the surveyed span between decks.
                    float deck=room.TwoStorey ? Structure.Upstairs : room.Overhead;
                    float volume=room.Half.x*room.Half.y*4*deck;
                    float hall=Mathf.InverseLerp(120,500,volume);
                    float soft=room.TwoStorey && !room.Damaged ? 1 : .4f;
                    Damping=7.8f*soft*(1-hall);
                    roll*=Mathf.Lerp(.016f,.41f,hall);
                }
                // The short wash has crossed both faces. Relative to the
                // muzzle it is weakest when we are right beside the gun.
                float across=FieldAudio.SoundSpeed*(path.Delay+path.ReturnDelay);
                Street=path.Room!=null ? amount*.063f : street ? amount*.34f*Metres/Mathf.Max(1,Metres+across) : 0;
                Scatter=roll*(.81f+.4f*path.Echo);
                float range=Mathf.InverseLerp(120,800,path.Distance);
                float delay=path.Return>0 ? path.ReturnDelay : Mathf.Lerp(.11f,.28f,range);
                FarDelay=Mathf.RoundToInt(delay*rate);
                float outdoor=Mathf.InverseLerp(120,350,path.Distance);
                FarScatter=roll*Mathf.Max(path.Return,1.8f*path.Ridge)+1.39f*outdoor*Mathf.Min(1,amount);
                Pulse=Mathf.Lerp(.042f,.2f,outdoor);
                // Relative to the nearer ear, the other ear is at most
                // one head width farther along the reflected path.
                float acrossHead=.18f*rate/FieldAudio.SoundSpeed;
                int near=Mathf.RoundToInt(acrossHead*path.EchoPan);
                int far=Mathf.RoundToInt(acrossHead*path.ReturnPan);
                LeftDelay=Delay+Mathf.Max(0,near);
                RightDelay=Delay+Mathf.Max(0,-near);
                FarLeftDelay=FarDelay+Mathf.Max(0,far);
                FarRightDelay=FarDelay+Mathf.Max(0,-far);
                float direct=face*path.Return*(path.OppositeFaces ? 1 : .41f);
                FarLeft=direct*Mathf.Sqrt(1-path.ReturnPan);
                FarRight=direct*Mathf.Sqrt(1+path.ReturnPan);
            }
        }

        internal sealed class Reverb
        {
            // The callback writes the block ahead of the read head. Leave
            // enough room for both that block and the longest wall path.
            struct Frame
            {
                public float Left, Right, Near, Far, Energy, Travel, Street;

                public void Scatter(float sample,float metres,bool far)
                {
                    if (far) Far+=sample;
                    else Near+=sample;
                    float energy=sample*sample;
                    Energy+=energy;
                    Travel+=energy*metres;
                }
            }

            // Six equal low-pass sections approximate air loss without resonances.
            struct Air
            {
                float a,b,c,d,e,f;

                public float Pass(float signal,float k)
                {
                    a+=k*(signal-a);
                    b+=k*(a-b);
                    c+=k*(b-c);
                    d+=k*(c-d);
                    e+=k*(d-e);
                    f+=k*(e-f);
                    return f;
                }
            }
            readonly Frame[] line;
            readonly int mask, tail, early, late;
            readonly float filter, low, split, quick, slow, trim, step, scale, fast;
            int cursor, remaining;
            float left, right, local, field, closeEnergy, groundEnergy, airEnergy, bass, rumble;
            float energy, travel, air, streetEnergy;
            Air airL, airR;
            uint scatter=1;

            internal Reverb(int rate,int frames)
            {
                int delay=Mathf.CeilToInt(rate*(FieldAcoustics.LastReflection+.073f));
                line=new Frame[Mathf.NextPowerOfTwo(frames+delay)];
                mask=line.Length-1;
                early=Mathf.RoundToInt(rate*.031f);
                late=Mathf.RoundToInt(rate*.073f);
                filter=1-Mathf.Exp(-6.283185f*3150/rate);
                low=1-Mathf.Exp(-6.283185f*280/rate);
                split=1-Mathf.Exp(-6.283185f*790/rate);
                step=FieldAudio.SoundSpeed/rate;
                scale=2/(1-Mathf.Cos(6.283185f*4000/rate));
                fast=4.605f/(rate*.28f);
                quick=4.605f/(rate*1.55f);
                slow=4.605f/(rate*3.1f);
                trim=Mathf.Sqrt(rate/48000f);
                tail=rate*8;
            }

            internal void Answer(int frame,float sample,ref Voice.Wall wall)
            {
                wall.Low+=wall.Filter*(sample-wall.Low);
                ref var tap=ref line[(cursor+frame+wall.Frames)&mask];
                tap.Left+=wall.Low*wall.Left;
                tap.Right+=wall.Low*wall.Right;
            }

            internal void Add(int frame,float sample,in Send send)
            {
                line[(cursor+frame+send.LeftDelay)&mask].Left+=sample*send.Left;
                line[(cursor+frame+send.RightDelay)&mask].Right+=sample*send.Right;
                int localDelay=send.Delay+early;
                ref var a=ref line[(cursor+frame+localDelay)&mask];
                a.Scatter(sample*send.Scatter,send.Metres+step*localDelay,false);
                a.Street+=sample*send.Street;
                if (send.FarScatter>0)
                {
                    line[(cursor+frame+send.FarLeftDelay)&mask].Left+=sample*send.FarLeft;
                    line[(cursor+frame+send.FarRightDelay)&mask].Right+=sample*send.FarRight;
                    int fieldDelay=send.FarDelay+late;
                    ref var b=ref line[(cursor+frame+fieldDelay)&mask];
                    b.Scatter(sample*send.FarScatter,send.Metres+step*fieldDelay,true);
                }
                remaining=tail;
            }

            internal void Clear()
            {
                if (remaining==0) return;
                System.Array.Clear(line,0,line.Length);
                left=right=local=field=closeEnergy=groundEnergy=airEnergy=bass=rumble=energy=travel=air=streetEnergy=0;
                airL=airR=default;
                remaining=0;
            }

            internal void Mix(float[] data,int channels)
            {
                if (remaining==0) return;
                for (int i=0;i<data.Length;i+=channels)
                {
                    ref var tap=ref line[cursor];
                    left+=filter*(tap.Left-left);
                    right+=filter*(tap.Right-right);
                    // Track mean path length by incident energy. Every sample
                    // adds another step of travel to the decaying field.
                    travel+=(tap.Travel-travel)*quick+energy*step;
                    energy+=(tap.Energy-energy)*quick;
                    if ((cursor&31)==0 && energy>1e-20f)
                    {
                        // Solve the pole at 4 kHz for 3 dB per 100 m across six sections.
                        float metres=travel/energy;
                        float loss=(float)System.Math.Exp(metres*(2.302585f*3/(10*100*6)));
                        air=2/(1+Mathf.Sqrt(1+scale*(loss-1)));
                    }
                    streetEnergy+=fast*(tap.Street*tap.Street-streetEnergy);
                    float near=tap.Near, far=tap.Far;
                    tap=default;
                    local+=split*(near-local);
                    field+=split*(far-field);
                    float edge=near-local, away=far-field;
                    closeEnergy+=quick*(local*local-closeEnergy);
                    groundEnergy+=slow*(field*field-groundEnergy);
                    airEnergy+=1.23f*quick*(edge*edge+away*away-airEnergy);
                    // Scatter the incident energy with decorrelated phase. No wave
                    // recirculates, so there can be no periodic return.
                    float body=trim*26*Mathf.Sqrt(closeEnergy+groundEnergy);
                    float diffuse=trim*10*Mathf.Sqrt(airEnergy+streetEnergy);
                    bass+=low*(Dice.Signed(ref scatter)*body-bass);
                    rumble+=low*(bass-rumble);
                    float l=left+airL.Pass(rumble+(((scatter>>12)&1023)/512f-1)*diffuse,air);
                    float r=right+airR.Pass(rumble+((scatter&1023)/512f-1)*diffuse,air);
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
            internal bool Loop;
            internal Route Route;
            internal int Delay, TurnEnd;
            internal long Arrival;
            // An intermediate perspective shares one onset, pan, pitch and
            // lifetime. Only the overlap region needs the second PCM stream.
            internal Sound Far;
            internal float Perspective;
            internal Send Return;
            internal struct Wall
            {
                internal int Frames;
                internal float Left,Right,Filter,Low;
            }
            Wall[] walls;
            int wallCount;
            internal void Reflect(in FieldAcoustics.Path path,float level,int rate)
            {
                if (path.Answers==null || path.Answers.Count==0) return;
                walls??=new Wall[FieldAcoustics.MaxAnswers];
                foreach (var (gain,delay,pan) in path.Answers)
                {
                    float amount=level*gain;
                    walls[wallCount++]=new Wall
                    {
                        Frames=Mathf.RoundToInt(delay*rate),
                        Left=amount*Mathf.Sqrt(1-pan), Right=amount*Mathf.Sqrt(1+pan),
                        Filter=1-Mathf.Exp(-2*Mathf.PI*2400/((1+delay*2)*rate))
                    };
                }
            }
            Track direct, distant;
            internal double Cursor { get => direct.Cursor; set => direct.Cursor=value; }
            // A ring of scatterers grows as R. The two legs lose R² each,
            // so energy falls as R⁻³. Convert to amplitude and remove the
            // 1/(20t) storage envelope from Art/sounds.py. E = −4 dB by ear.
            static float EchoGain(float t,float metres)
            {
                const float level=.63095734f;
                float spread=FieldAudio.SoundSpeed/(2*Mathf.Max(20,metres));
                // A distant ring must not be louder than the body it follows.
                float join=1+.25f*spread, radius=1+t*spread;
                float amplitude=Mathf.Min(level,.2f*join*Mathf.Sqrt(join));
                float tail=amplitude*20*t/(radius*Mathf.Sqrt(radius));
                return Mathf.Lerp(1,tail,Mathf.InverseLerp(.25f,.33f,t));
            }

            // Friedlander pressure front for a report, linear N wave for a pass.
            // Their integrals of squared pressure are T/4 and T/3 respectively.
            struct Pulse
            {
                float phase,step,decay,front,low,follow,filtered;
                float current,prior,ring,fade;
                public float Length,Normal;

                // One positive phase controls the pressure wave and the roll.
                // The recorded body is referenced to a 6 dB fall per 100 ms.
                float body,roll,change;
                public void Body(int rate,float bass,float seconds,float level)
                {
                    float mass=Mathf.InverseLerp(.0028f,.0067f,seconds);
                    follow=1-Mathf.Exp(-2*Mathf.PI*160/rate);
                    body=1.04f*bass-1.03f;
                    step=1/(seconds*rate);
                    decay=Mathf.Exp(-step);
                    float impulse=Mathf.Clamp01(seconds/.0027f);
                    front=level*(.889f+.111f*impulse)*(2.27f+.88f*mass*mass)*(1+.33f*(bass-1));
                    roll=1;
                    change=Mathf.Exp(Mathf.Lerp(-.53f,1.24f,mass)/rate);
                }

                public void Start(float seconds,int rate,float level)
                {
                    Length=seconds;
                    if (seconds>0)
                    {
                        // Per octave, Laws.Loudness integrates x³/(1+x²)².
                        // Its maximum is at x=√3, where x=2πfT.
                        float hz=Mathf.Sqrt(3)/(2*Mathf.PI*seconds);
                        float w=2*Mathf.PI*hz/rate, damping=Mathf.Exp(-hz/rate);
                        ring=2*Mathf.Cos(w)*damping;
                        fade=damping*damping;
                        // Preserve the calibrated low-band amplitude as the
                        // cycle moves upward and becomes shorter.
                        prior=-level*Mathf.Sqrt(.2f*120)*Mathf.Sin(w)/damping;
                    }
                    follow=1-Mathf.Exp(-2*Mathf.PI*500/rate);
                    if (seconds==0) return;
                    step=1/(rate*seconds);
                    decay=seconds>0 ? Mathf.Exp(-step) : 1;
                    front=level*Mathf.Sqrt((seconds>0 ? .2f : .15f)/Mathf.Abs(seconds));
                }

                public float Next(float raw,float seconds,float filter,bool crossing)
                {
                    if (Length==0)
                    {
                        // Let the coherent pressure front arrive before the recording peaks.
                        if (seconds<.01f) raw*=.75f+seconds*25;
                        low+=follow*(raw-low);
                        float edge=0;
                        if (phase<9)
                        {
                            float rise=Mathf.Min(1,phase*46);
                            float start=Mathf.Max(0,1-seconds*1250);
                            edge=front*rise*(1-phase)*(.35f+.73f*start*start);
                            filtered+=filter*(edge-filtered);
                            edge+=.103f*(filtered-edge);
                            front*=decay;
                            phase+=step;
                        }
                        if (seconds>.025f) roll*=change;
                        return (raw+low*body)*roll+edge;
                    }
                    float wave=0;
                    if (Length>0 && phase<10)
                    {
                        // Resolve the wavefront over a few samples. A discontinuous first
                        // sample would drive the true-peak guard before the attack.
                        float rise=Mathf.Min(1,phase*48), edge=Mathf.Max(0,1-8*phase);
                        wave=rise*front*(1-phase)*(1+2*edge*edge);
                        front*=decay;
                        phase+=step;
                    }
                    else if (crossing && Length<0 && phase>-1)
                    {
                        wave=front*(1+2*phase);
                        phase+=step;
                    }
                    float recorded=raw-low;
                    low+=follow*recorded;
                    float pressure=wave;
                    if (Length>0)
                    {
                        float next=current*ring-prior*fade;
                        pressure=current+wave*Mathf.Max(0,1-4*phase);
                        prior=current;
                        current=next;
                    }
                    filtered+=filter*(pressure-filtered);
                    if (Length<0) return raw+filtered;
                    return filtered+recorded*Normal*CrackEnvelope(seconds);
                }
            }
            struct Track
            {
                public double Cursor;
                public float Left, Right, LowL, LowR;
                public Pulse Front;
            }
            internal float Duration,Bass,Crossing;
            internal bool Report, Large;
            // For how many seconds everything else steps back once this is heard.
            internal float Hush;
            internal float Seek;

            internal void Reset()
            {
                Playing=Started=false;
                direct=distant=default;
                Far=null;
                Perspective=0;
                Return=default;
                wallCount=0;
            }

            // Audio thread: immutable PCM, no Unity object calls or allocations.
            internal static float Smoothing(int rate) => 1f-Mathf.Exp(-1f/(.004f*rate));

            internal void Mix(float[] data,int channels,int rate,Reverb room=null) =>
                Playing=RenderBlock(data,channels,rate,room,Smoothing(rate));

            internal float FilterHz;
            float coefficient,nearWeight,farWeight;
            int filterRate;

            internal bool RenderBlock(float[] data,int channels,int rate,Reverb room,float smooth,float[] scratch=null)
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
                float pan=Pan, gain=Route==Route.Microphone ? Gain : Gain*Reference, pitch=Pitch;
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
                // The recording pair and perspective are fixed at launch, even as the listener moves.
                if (first)
                {
                    float a=Mathf.Sqrt(1-Perspective),b=Mathf.Sqrt(Perspective);
                    nearWeight=Loop ? 1 : Sound.Trim*a;
                    farWeight=Far==null ? 0 : Far.Trim*b;
                    if (Report)
                    {
                        // The matched report is referenced to its first 50 ms.
                        nearWeight=Sound.Trim*1.544f/Mathf.Max(.02f,.40f*Sound.Attack+.70f*Sound.Crack);
                        direct.Front.Body(rate,Bass,Duration,Sound.Attack/Sound.Trim);
                    }
                    else if (Duration!=0)
                    {
                        // One coherent pressure front shared by the two microphones.
                        direct.Front.Start(Duration,rate,Bass/(Sound.Trim*(a+b)));
                        direct.Front.Normal=1/Mathf.Max(.02f,Sound.Crack);
                        if (Far!=null)
                        {
                            distant.Front.Start(Duration,rate,Bass/(Far.Trim*(a+b)));
                            distant.Front.Normal=1/Mathf.Max(.02f,Far.Crack);
                        }
                    }
                }
                bool live=Render(ref direct,Sound,nearWeight);
                if (Far!=null) live|=Render(ref distant,Far,farWeight);
                return live;

                bool Render(ref Track state,Sound source,float weight)
                {
                    // Only the mixer uses this cursor and filter history. Keep
                    // them local across the block, including the last partial one.
                    var track=state;
                    var samples=source.Samples;
                    int stride=source.Channels, count=samples.Length/stride;
                    // A conversation shares one recording. Never read the next speaker's turn.
                    if (TurnEnd>0) count=System.Math.Min(count,TurnEnd);
                    if (!Loop && !first && track.Cursor>=count) return false;
                    double step=(double)source.Rate*pitch/rate;
                    if (Report && track.Cursor>source.Rate/4)
                        weight*=EchoGain((float)(track.Cursor/source.Rate),Return.Metres);
                    if (Return.Damping>0)
                        weight*=(float)System.Math.Exp(-Return.Damping*System.Math.Max(0,track.Cursor/source.Rate-.038));
                    float toLeft=left*weight,toRight=right*weight;
                    int pulse=room!=null && Return.Scatter>0 ? (int)(source.Rate*Return.Pulse) : 0;
                    bool shapedReturn=Report || wallCount>0;
                    // Speech keeps exciting the room until the speaker stops.
                    if (TurnEnd>0 && pulse>0) pulse=count;
                    float fade=TurnEnd==0 && pulse>0 ? 1f/pulse : 0;
                    int frame=offset;
                    int crossing=(int)(Crossing*source.Rate);
                    int wave=Report ? source.Rate/2 : Duration!=0 ? source.Rate/5 : 0;
                    float seconds=Duration!=0 ? 1/(source.Rate*pitch) : 0;
                    if (first)
                    {
                        track.Cursor=Seek*source.Rate;
                        // One-shots have authored attacks. Only a loop or a
                        // seek into the middle of a waveform needs a fade-in.
                        if (!Loop && Seek==0) { track.Left=toLeft; track.Right=toRight; }
                    }
                    var pcm=samples.Raw;
                    int origin=0;
                    if (pcm==null && scratch!=null && !Loop)
                    {
                        origin=(int)track.Cursor&~63;
                        int until=Mathf.Min(count,(int)(track.Cursor+step*(frames-offset))+2);
                        if (until-origin+63<=scratch.Length)
                        {
                            samples.Expand(origin,until,scratch);
                            pcm=scratch;
                        }
                    }
                    // Every field report is mono. The usual block has no loop
                    // boundary, second channel or early reflections left.
                    if (pcm!=null && stride==1 && channels==2 && track.Cursor>=pulse && track.Cursor>=wave &&
                        track.Cursor+step*(frames-offset)<count-1)
                    {
                        double cursor=track.Cursor;
                        float low=track.LowL, l=track.Left, r=track.Right;
                        bool ramp=l!=toLeft || r!=toRight;
                        for (int i=start;i<data.Length;i+=2)
                        {
                            int a=(int)cursor;
                            float blend=(float)(cursor-a);
                            a-=origin;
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
                        if (b==count*stride) b=Loop?0:a;
                        float x=pcm==null ? samples[a] : pcm[a-origin];
                        float y=pcm==null ? samples[b] : pcm[b-origin];
                        track.LowL+=filter*(x+(y-x)*blend-track.LowL);
                        // A mono source has only one filter history. Apply the
                        // independent stereo gains below, after interpolation.
                        if (other==0) track.LowR=track.LowL;
                        else track.LowR+=filter*(pcm[a+other]+(pcm[b+other]-pcm[a+other])*blend-track.LowR);
                        track.Left+=(toLeft-track.Left)*smooth;
                        track.Right+=(toRight-track.Right)*smooth;
                        float l=track.Left*track.LowL,r=track.Right*track.LowR;
                        if (sample<pulse && !shapedReturn) room.Add(frame++,(l+r)*.5f*(1-sample*fade),Return);
                        if (sample<wave)
                        {
                            float mix=Mathf.Min(1,(wave-sample)*2f/wave);
                            float value=track.Front.Next(track.LowL,sample*seconds,filter,sample>=crossing);
                            float change=(value-track.LowL)*mix;
                            l+=track.Left*change;
                            r+=track.Right*change;
                        }
                        if (sample<pulse && shapedReturn)
                        {
                            float send=(l+r)*.5f*(1-sample*fade);
                            for (int j=0;j<wallCount;j++) room.Answer(frame,send,ref walls[j]);
                            room.Add(frame++,send,Return);
                        }
                        if (channels==1) data[i]+=(l+r)*.5f;
                        else { data[i]+=l; data[i+1]+=r; }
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
        enum Op { Create, Start, Stop, Retime, Cut, ResetMix, Press, Vote, Hush }
        (Op op,Channel channel,Voice voice,float remaining)[] commands=new (Op,Channel,Voice,float)[128];
        int written,consumed;
        Channel firstChannel, lastChannel;
        int rate;
        float smoothing;
        long nextFrame;
        internal long SampleClock => Volatile.Read(ref nextFrame);
        Reverb room;
        internal volatile bool MuteReturns;
        internal volatile bool Suspended;
        internal volatile int Rendered, Finished;

        internal static Sound Decode(AudioClip clip)
        {
            if (!library.TryGetValue(clip,out var sound)) library.Add(clip,sound=new Sound(clip));
            return sound;
        }

        // Decode with the sums left to the caller, for another thread. Null if the clip was decoded before.
        internal static System.Action Begin(AudioClip clip)
        {
            if (library.ContainsKey(clip)) return null;
            library.Add(clip,new Sound(clip,out var sums));
            return sums;
        }

        internal static void ReleaseGenerated(AudioClip clip)
        {
            if (!clip) return;
            library.Remove(clip);
            Object.Destroy(clip);
        }

        internal readonly FieldBanter.Noise LocalNoise=new();
        Spring spring;

        internal void Press(float strength,bool vote)
        {
            if (!Suspended) Post(vote ? Op.Vote : Op.Press,remaining:strength);
        }
        float[] scratch;

        internal void Configure(int sampleRate,int frames)
        {
            rate=sampleRate;
            spring=new Spring(rate);
            hearing.Reset(rate);
            output.Clear(rate);
            scratch=new float[Mathf.Max(1024,frames)*4+128];
            smoothing=Voice.Smoothing(rate);
            split=1-Mathf.Exp(-6.283185f*350/rate);
            room=new Reverb(rate,Mathf.Max(1024,frames));
        }

        // The commander's own set, and how loud the player wants it.
        internal RadioSet Net { get; private set; }
        internal volatile float NetGain=1;
        internal void Tune(Faction army) => Net=new RadioSet(army);

        // Where the man who has the key stands, or null. The game thread sets
        // it, and gives loud things near him a second voice on that route.
        internal Vector2? Microphone;

        AudioSource speaker;
        internal void Open()
        {
            Fit();
#if !UNITY_WEBGL || UNITY_EDITOR
            speaker=gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake=false;
            speaker.priority=0;
            speaker.spatialBlend=0;
            speaker.loop=true;
            speaker.Play();
            AudioSettings.OnAudioConfigurationChanged+=Reopen;
#endif
        }

        void OnDestroy() => AudioSettings.OnAudioConfigurationChanged-=Reopen;

        // A new output device stops every source and may run at another rate.
        // The mixer stands still while its buffers are made again; its voices stay.
        void Reopen(bool deviceChanged)
        {
            speaker.Stop();
            Fit();
            speaker.Play();
        }

        void Fit()
        {
            AudioSettings.GetDSPBufferSize(out int frames,out _);
            Configure(AudioSettings.outputSampleRate,frames);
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

        internal void StartVoice(Channel channel,Sound sound,float delay,float seek,bool loop,
            Sound distant=null,float perspective=0,FieldAcoustics.Path path=default,float send=0,long emitted=-1,Route route=Route.Close,float duration=0,float bass=1,float crossing=0,bool report=false,bool large=false,int turnEnd=0,float hush=0)
        {
            var v=channel.Prepare();
            v.Sound=sound;
            v.Far=distant;
            v.Duration=duration;
            v.Report=report;
            v.Large=large;
            v.Hush=hush;
            v.TurnEnd=turnEnd;
            v.Bass=bass;
            v.Crossing=crossing;
            v.Perspective=distant!=null ? perspective : 0;
            if (send>0)
            {
                v.Return=new Send(path,send,rate,report);
                v.Reflect(path,send,rate);
            }
            v.Loop=loop;
            v.Route=route;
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

        // The rest of the field steps back at once, for a signal that has no voice in this mix.
        internal void Hush(float seconds) => Post(Op.Hush,remaining:seconds);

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
                if (op is Op.Press or Op.Vote)
                {
                    spring.Strike(remaining,op==Op.Vote);
                    continue;
                }
                if (op==Op.Hush)
                {
                    hearing.Hush(0,Mathf.RoundToInt(remaining*rate));
                    continue;
                }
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
                    spring.Clear();
                    hearing.Reset(rate);
                    if (op==Op.ResetMix) output.Clear();
                    if (op==Op.Cut)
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
        // The audio thread's own state.
        float[] battle={}, reports={}, open={}, net={};
        float duck, lowLeft, lowRight, split;
        // The last block of the net alone, for whoever measures it.
        internal float[] Stem;

        // DICE, HDR Audio (GDC 2009), slides 10–12. Ease up the quiet detail
        // without pulling distant fire to the front of the mix.
        internal sealed class ListeningWindow
        {
            internal const float Maximum=1.4125375f; // +3 dB
            // Allow 10 dB crest over the -30 dB working floor.
            const float Floor=.1f/OutputStage.Lift;
            internal volatile float Gain=1;
            readonly float[] power;
            double sum;
            int head,hold;

            internal ListeningWindow(int rate) => power=new float[Mathf.Max(1,rate/100)];

            // During the report Unity suspends the battlefield audio callback.
            internal void Rest(float seconds) => Gain=Recover(Gain,seconds);
            static float Recover(float gain,float seconds) =>
                Mathf.Min(Maximum,gain*Mathf.Pow(Maximum,seconds/3.5f));

            internal void Apply(float[] data,int channels,int rate,bool speaking=false,int arrival=int.MaxValue)
            {
                int frames=data.Length/channels;
                float start=Gain;
                double peak=0, threshold=Floor*Floor*power.Length/(start*start);
                int ramp=frames;
                // A single sharp sample belongs to the output ceiling. Measure
                // the surrounding ten milliseconds, including across callbacks.
                for (int i=0;i<data.Length;i+=channels)
                {
                    float e=data[i]*data[i];
                    if (channels>1) e=.5f*(e+data[i+1]*data[i+1]);
                    sum-=power[head];
                    power[head]=e;
                    sum+=e;
                    if (++head==power.Length) head=0;
                    if (sum<=peak) continue;
                    peak=sum;
                    if (peak>threshold && ramp==frames) ramp=Mathf.Max(0,i/channels+1-power.Length);
                }
                float rms=Mathf.Sqrt((float)(peak/power.Length));
                // Keep the measured clearance for the entire transmission.
                // A scheduled blast may straddle the block boundary. Release
                // the lift one energy window ahead, even before its first sample.
                bool imminent=arrival<frames+power.Length;
                if (imminent) ramp=Mathf.Min(ramp,Mathf.Max(0,arrival-power.Length));
                float limit=speaking || imminent ? 1 : rms<=Floor/Maximum ? Maximum : Mathf.Max(1,Floor/rms);
                // The current block is already in memory. Close before its first
                // attack, then wait across gaps in a burst before opening again.
                float end=start;
                if (limit<=start && limit<Maximum)
                {
                    hold=rate*3/4;
                    end=limit;
                }
                else if (hold>0) hold-=frames;
                else if (start<Maximum)
                    end=Mathf.Min(limit,Recover(start,frames/(float)rate));

                if (start==1 && end==1) return;
                float step=ramp>0 ? (end-start)/ramp : 0;
                for (int i=0,f=0;i<data.Length;i+=channels,f++)
                {
                    float gain=f<ramp ? start+step*f : end;
                    data[i]*=gain;
                    if (channels>1) data[i+1]*=gain;
                }
                Gain=end;
            }
        }

        internal volatile ListeningWindow Window;
        // Between two bursts nothing lifts the street.
        internal volatile bool Fighting;
        readonly OutputStage output=new();

        internal void Mix(float[] data,int channels)
        {
            System.Array.Clear(data,0,data.Length);
            if (Suspended || rate<=0) return;
            Drain();
            // One clock for all layers. Paused blocks consume no propagation time.
            int frames=data.Length/channels;
            Volatile.Write(ref nextFrame,nextFrame+frames);
            if (battle.Length!=data.Length || net.Length!=frames)
            {
                battle=new float[data.Length];
                reports=new float[data.Length];
                open=new float[frames];
                net=new float[frames];
            }
            System.Array.Clear(battle,0,battle.Length);
            System.Array.Clear(reports,0,reports.Length);
            System.Array.Clear(open,0,frames);
            System.Array.Clear(net,0,frames);
            var returns=MuteReturns ? null : room;
            if (returns==null) room.Clear();
            int arrival=int.MaxValue;
            for (var channel=firstChannel;channel!=null;channel=channel.Next)
            {
                var v=channel.Active;
                if (v==null) continue;
                bool first=!v.Started && !v.Loop && v.Route!=Route.Microphone;
                if (first && v.Large && v.Gain>0) arrival=Mathf.Min(arrival,v.Delay);
                if (first && v.Hush>0 && v.Gain>0 && v.Delay<frames) hearing.Hush(v.Delay,Mathf.RoundToInt(v.Hush*rate));
                bool mic=v.Route==Route.Microphone;
                var target=mic ? open : v.Large ? reports : v.Route==Route.Close ? data : battle;
                bool live=v.RenderBlock(target,mic ? 1 : channels,rate,mic ? null : returns,smoothing,scratch);
                if (first && v.Started) ++Rendered;
                if (!live)
                {
                    channel.Active=null;
                    v.Playing=false; // publish only after the final read
                    ++Finished;
                }
            }
            hearing.Aftermath(battle,reports,channels,rate);
            returns?.Mix(battle,channels);
            bool speaking=Net is { Busy:true } && NetGain>0;
            Net?.Mix(net,1,rate,.3f*Reference*NetGain,open);
            Join(data,channels,speaking);
            LocalNoise.Measure(data,channels,rate);
            float contact=spring.Measure(data,channels);
            Window?.Apply(data,channels,rate,speaking || Fighting,arrival);
            spring.Mix(data,channels,contact);
            output.Apply(data,channels,net,Stem);
        }

        // A switch's sliding contact rides just above the field in the octave
        // above speech. The dry button still plays on its own while paused.
        internal sealed class Spring
        {
            // Band-pass section with unity gain at the centre.
            struct Band
            {
                readonly float b,c,d;
                float x,y;
                internal Band(int rate,float centre,float width)
                {
                    float w=2*Mathf.PI*centre/rate, a=Mathf.Sin(w)*width/(2*centre);
                    b=a/(1+a);
                    c=2*Mathf.Cos(w)/(1+a);
                    d=(1-a)/(1+a);
                    x=y=0;
                }
                internal float Read(float v)
                {
                    float result=x+b*v;
                    x=y+c*result;
                    y=-b*v-d*result;
                    return result;
                }
            }

            Band low,midLow,midHigh,high;
            readonly int rate;
            readonly float[][] strokes=new float[4][];
            float[] slip;
            int next;
            int cursor;
            float force,bed,used,floor;

            internal Spring(int rate)
            {
                this.rate=rate;
                var rng=new System.Random(6103);
                for (int k=0;k<strokes.Length;k++) strokes[k]=Contact(rng,rate);
                slip=strokes[0];
                Clear();
            }

            static float[] Contact(System.Random rng,int rate)
            {
                var slip=new float[rate/20];
                var a=new Band(rate,6050,1900);
                var b=a;
                var c=a;
                for (int i=0;i<slip.Length;i++)
                {
                    float t=(float)i/slip.Length;
                    float rub=c.Read(b.Read(a.Read((float)rng.NextDouble()-.5f)));
                    slip[i]=rub*Mathf.Min(1,Mathf.Min(t*70,(1-t)*9))*(1.25f-t);
                }
                return slip;
            }

            internal void Clear() { cursor=slip.Length; bed=0; }

            internal void Strike(float pressure,bool vote)
            {
                if (rate<20000) return;
                slip=strokes[next++ & 3];
                cursor=0;
                force=pressure;
                used=0;
                floor=vote ? .000000125f : .00000145f; // the countdown latch is softer than the order key
                // 4–8 kHz Butterworth approximation at the player output rates.
                low=new Band(rate,4095,1160);
                midLow=new Band(rate,4940,3550);
                midHigh=new Band(rate,6610,4750);
                high=new Band(rate,7840,2220);
            }

            internal float Measure(float[] data,int channels)
            {
                int frames=data.Length/channels;
                int n=Mathf.Min(frames,slip.Length-cursor);
                // Track the last half second at low cost. Analyse the actual
                // masking octave only during the first 50 ms of an answer.
                float field=0;
                for (int i=0;i<data.Length;i+=16*channels)
                    field+=data[i]*data[i]+(channels==1 ? 0 : data[i+1]*data[i+1]);
                bed+=Mathf.Min(1,2f*frames/rate)*(field*(channels==1 ? 16 : 8)/frames-bed);
                if (n==0) return 0;
                float octave=0,friction=0;
                for (int f=0,i=0;f<n;f++,i+=channels)
                {
                    float v=channels==1 ? data[i] : (data[i]+data[i+1])*.5f;
                    float edge=9.32f*high.Read(midHigh.Read(midLow.Read(low.Read(v))));
                    octave+=edge*edge;
                    friction+=slip[cursor+f]*slip[cursor+f];
                }
                float pressure=Mathf.InverseLerp(.000007f,.000075f,bed);
                // The original dry contact already covers a quiet field.
                octave=Mathf.Max(0,octave-floor*n);
                float ceiling=.0348f/OutputStage.Lift;
                float energy=Mathf.Min(Mathf.Min(2.14f*2.14f*octave,ceiling*ceiling*n*1.65f),
                    Mathf.Max(0,slip.Length*ceiling*ceiling-used));
                used+=energy;
                return force*pressure*Mathf.Sqrt(energy/(friction+.00001f));
            }

            internal void Mix(float[] data,int channels,float gain)
            {
                int n=Mathf.Min(data.Length/channels,slip.Length-cursor);
                for (int i=0;i<n*channels;i+=channels)
                {
                    float touch=gain*slip[cursor++];
                    data[i]+=touch;
                    if (channels>1) data[i+1]+=touch;
                }
            }
        }

        // One linked ceiling after the handset and field meet. The 64-frame delay
        // includes the interpolation window, even when a peak straddles two blocks.
        internal sealed class OutputStage
        {
            internal const float Lift=1.4962357f, Ceiling=.867f; // +3.5 dB, 0.24 dB margin at -1 dBTP.
            internal const int Delay=64;
            const int Taps=20;
            readonly (float left,float right,float radio)[] line=new (float,float,float)[Delay];
            readonly float[] filter=new float[3*Taps];
            int pos, loud, hold;
            float gain=1, target=1, attack;

            float dcLeft,dcRight,dcNet,follow;
            internal OutputStage(int rate=48000)
            {
                Clear(rate);
                // Three quarter-sample phases between each pair of original samples.
                for (int p=0;p<3;p++)
                for (int i=0;i<Taps;i++)
                {
                    float x=Mathf.PI*(i-Taps/2+(p+1)*.25f);
                    filter[p*Taps+i]=Mathf.Sin(x)/x*(.5f+.5f*Mathf.Cos(x*2/Taps));
                }
            }

            internal void Clear(int rate=0)
            {
                if (rate>0) follow=1-Mathf.Exp(-2*Mathf.PI*17/rate);
                dcLeft=dcRight=dcNet=0;
                System.Array.Clear(line,0,Delay);
                pos=loud=hold=0;
                gain=target=1;
                attack=0;
            }

            float Peak(float peak)
            {
                // The largest sum of absolute coefficients is below 2.5.
                if (peak>Ceiling/2.5f) loud=Taps;
                if (loud==0) return peak;
                loud--;
                for (int p=0;p<filter.Length;p+=Taps)
                {
                    float l=0,r=0;
                    for (int i=0;i<Taps;i++)
                    {
                        var sample=line[(pos-i)&(Delay-1)];
                        float k=filter[p+i];
                        l+=sample.left*k;
                        r+=sample.right*k;
                    }
                    peak=Mathf.Max(peak,Mathf.Max(Mathf.Abs(l),Mathf.Abs(r)));
                }
                return peak;
            }

            internal void Apply(float[] data,int channels,float[] radio,float[] stem)
            {
                for (int i=0,n=0;i<data.Length;i+=channels,n++)
                {
                    var prior=line[pos];
                    float voice=radio[n]*Lift;
                    float l=data[i]*Lift+voice,r=channels>1 ? data[i+1]*Lift+voice : l;
                    // Remove DC before peak detection. Keep the isolated radio
                    // stem on the same response for subtraction in mix checks.
                    dcLeft+=follow*(l-dcLeft);
                    dcRight+=follow*(r-dcRight);
                    dcNet+=follow*(voice-dcNet);
                    l-=dcLeft;
                    r-=dcRight;
                    line[pos]=(l,r,voice-dcNet);
                    float peak=Peak(Mathf.Max(Mathf.Abs(l),Mathf.Abs(r)));
                    pos=(pos+1)&(Delay-1);
                    if (peak>Ceiling)
                    {
                        target=Mathf.Min(target,Ceiling/peak);
                        attack=Mathf.Max(attack,(gain-target)/(Delay-Taps));
                        hold=Delay+Taps;
                    }
                    if (hold>0)
                    {
                        gain=Mathf.Max(target,gain-attack);
                        hold--;
                    }
                    else
                    {
                        target=1;
                        attack=0;
                        gain=Mathf.Min(1,gain+.0005f);
                    }
                    data[i]=prior.left*gain;
                    if (channels>1) data[i+1]=prior.right*gain;
                    if (stem!=null && n<stem.Length) stem[n]=prior.radio*gain;
                }
            }
        }

        // Measure the field after the microphone knee. Neither the radio
        // nor a key press can close the listener's ear, or be turned down by it.
        struct Hearing
        {
            struct Band
            {
                RadioSet.Biquad high,low,lowerA,lowerB,upperA,upperB;
                public Band(int rate)
                {
                    high=RadioSet.Biquad.Pass(1000,rate,true);
                    low=RadioSet.Biquad.Pass(4000,rate,false);
                    // A pair of fourth-order shelves. The full cut is 5 dB
                    // in the speech band and less than .1 dB at 500 Hz.
                    lowerA=RadioSet.Biquad.Shelf(830,rate,-2.5f,.382683f);
                    lowerB=RadioSet.Biquad.Shelf(830,rate,-2.5f,.92388f);
                    upperA=RadioSet.Biquad.Shelf(5300,rate,2.5f,.382683f);
                    upperB=RadioSet.Biquad.Shelf(5300,rate,2.5f,.92388f);
                }
                public float Energy(float sample)
                {
                    float x=low.Run(high.Run(sample));
                    return x*x;
                }
                public float Clear(float x) => upperB.Run(upperA.Run(lowerB.Run(lowerA.Run(x))));
            }

            Band left,right,voice;
            float field,words,mask,stay,cut;

            internal void Reset(int rate)
            {
                this=default;
                left=right=voice=new Band(rate);
            }

            float pressure, recovery, dullLeft, dullRight, hush;
            int hushFrom, hushUntil;
            // The strongest events take 10 dB off the surroundings.
            const float Deepest=.68f;

            // A moment that has the field to itself, in samples from the start of this block.
            internal void Hush(int from,int length)
            {
                hushFrom=hushUntil>0 ? Mathf.Min(hushFrom,from) : from;
                hushUntil=Mathf.Max(hushUntil,from+length);
            }

            // A close blast briefly masks quieter sounds. Work from the audible
            // report so a hidden, distant or muffled event cannot close the ear.
            internal void Aftermath(float[] fieldMix,float[] reports,int channels,int rate)
            {
                float follow=1-Mathf.Exp(-2*Mathf.PI*850/rate);
                float attack=1-Mathf.Exp(-1/(.003f*rate));
                for (int i=0,n=0;i<reports.Length;i+=channels,n++)
                {
                    float l=reports[i], r=channels>1 ? reports[i+1] : l;
                    float level=(l*l+r*r)*.5f;
                    pressure+=attack*(level-pressure);
                    hush=n>=hushFrom && n<hushUntil ? Mathf.Min(Deepest,hush+Deepest/(.01f*rate)) : 0;
                    float target=Mathf.Max(hush,Deepest*Mathf.InverseLerp(.015f,.06f,pressure));
                    recovery=Mathf.Max(target,recovery-.5f/rate);
                    float a=fieldMix[i],b=channels>1 ? fieldMix[i+1] : a;
                    dullLeft+=follow*(a-dullLeft);
                    dullRight+=follow*(b-dullRight);
                    fieldMix[i]=(1-recovery)*(a+recovery*(dullLeft-a));
                    if (channels>1) fieldMix[i+1]=(1-recovery)*(b+recovery*(dullRight-b));
                }
                int frames=reports.Length/channels;
                hushFrom=Mathf.Max(0,hushFrom-frames);
                hushUntil=Mathf.Max(0,hushUntil-frames);
            }

            // Everything heard counts against the words, but only the background gives way.
            internal void Apply(float[] data,float[] strikes,int channels,int rate,float[] net,float radio)
            {
                float dt=(data.Length/channels)/(float)rate;
                if (radio>0)
                {
                    float sum=0,spoken=0;
                    for (int i=0,n=0;i<data.Length;i+=channels,n++)
                    {
                        spoken+=voice.Energy(net[n]);
                        sum+=left.Energy(data[i]+strikes[i]);
                        if (channels>1) sum+=right.Energy(data[i+1]+strikes[i+1]);
                    }
                    // Average enough of a word to ignore short rifle cracks.
                    float scale=OutputStage.Lift*OutputStage.Lift/net.Length;
                    field+=(sum*scale/channels-field)*dt/(.19f+dt);
                    words+=(spoken*scale-words)*dt/(.45f+dt);
                    // Leave 4 dB for actual speech. The receiver noise floor
                    // sets the minimum threshold in the gaps between words.
                    float limit=Mathf.Max(words*.3981f,.00018f*radio*radio);
                    float target=Mathf.Clamp01((field/limit-1)/2.1623f);
                    if (target>=mask) { mask=target; stay=.25f; }
                    else if (stay>0) stay-=dt;
                    else mask=target;
                }
                else field=words=mask=stay=0;
                if (mask==0 && cut==0) return;
                float step=1f/(rate*(mask>cut ? .001f : .3f));
                for (int i=0;i<data.Length;i+=channels)
                {
                    cut=Mathf.MoveTowards(cut,mask,step);
                    float l=data[i];
                    data[i]=(l+cut*(left.Clear(l)-l));
                    if (channels<2) continue;
                    float r=data[i+1];
                    data[i+1]=(r+cut*(right.Clear(r)-r));
                }
            }
        }

        Hearing hearing;

        internal const float FieldGain=.7079458f; // 3 dB of headroom before the field microphone.

        // The field microphone overloads before the player hears it through the headset.
        // One envelope closes the headset over 80 ms and opens it in 300. Only the background steps back for speech.
        // Whatever strikes or passes keeps its full level and covers the words, as it does in a real headset.
        void Join(float[] data,int channels,bool speaking)
        {
            float step=1f/(rate*(speaking ? .08f : .3f));
            float depth=duck;
            for (int i=0;i<data.Length;i+=channels)
            {
                float left=data[i]+reports[i], right=channels>1 ? data[i+1]+reports[i+1] : left;
                float other=channels>1 ? battle[i+1] : battle[i];
                float gain=FieldGain*PeakGain((left+battle[i])*FieldGain,(right+other)*FieldGain,.49f,.195f);
                reports[i]=left*gain;
                data[i]=battle[i]*gain;
                if (channels>1) (reports[i+1],data[i+1])=(right*gain,other*gain);
                depth=speaking ? Mathf.Min(1,depth+step) : Mathf.Max(0,depth-step);
                // The headset takes treble from outside.
                lowLeft+=(data[i]-lowLeft)*split;
                data[i]-=depth*(.28f*data[i]+.44f*(data[i]-lowLeft));
                if (channels<2) continue;
                lowRight+=(data[i+1]-lowRight)*split;
                data[i+1]-=depth*(.28f*data[i+1]+.44f*(data[i+1]-lowRight));
            }
            duck=depth;
            hearing.Apply(data,reports,channels,rate,net,speaking ? NetGain : 0);
            for (int i=0;i<data.Length;i++) data[i]+=reports[i];
        }

        // A single spike must not turn down the following DSP block.
        static float PeakGain(float left,float right,float knee,float roomAbove)
        {
            float peak=Mathf.Max(Mathf.Abs(left),Mathf.Abs(right));
            float excess=peak-knee;
            return excess<=0 ? 1 : (knee+roomAbove*excess/(roomAbove+excess))/peak;
        }
    }
}
