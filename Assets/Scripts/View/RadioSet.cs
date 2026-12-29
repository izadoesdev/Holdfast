using System.Threading;
using UnityEngine;

namespace Siltline
{
    // The company net as electronics, sample by sample on the audio thread:
    // a man's microphone, his transmitter, the ground between the two sets
    // and the headset on the commander's ear.
    //
    // No noise is recorded or pasted in. Each set modulates a narrow-band FM
    // carrier, the terrain weakens it, and a discriminator turns it back into
    // sound. A weak link therefore hisses, crackles and flutters under the
    // words, a released key leaves the burst of noise before the squelch
    // shuts, and two men keying at once whistle and garble until the stronger
    // one captures the receiver.
    internal sealed class RadioSet
    {
        internal const int Rate=32000, SpeechRate=Rate/2;

        // What a set of one army does to a voice, and all that is done to it:
        // the recordings are plain. Low and High bound the audio in hertz,
        // Lift is the rise towards 3 kHz in decibels. Every
        // is how many samples share one bit of delta modulation: 2 for
        // 16 kbit/s, 1 for 32, 0 for an analogue set.
        readonly struct Make
        {
            public readonly float Low, High, Lift, Drive, Tail, Hiss;
            public readonly int Every;
            // Tones the set itself sends: hertz and seconds, before and after the speech.
            public readonly float Opening, OpeningFor, Closing, ClosingFor;

            public Make(float low,float high,float lift,float drive,float tail,float hiss,int every=0,
                float opening=0,float openingFor=0,float closing=0,float closingFor=0)
            {
                Low=low; High=high; Lift=lift; Drive=drive; Tail=tail; Hiss=hiss; Every=every;
                Opening=opening; OpeningFor=openingFor; Closing=closing; ClosingFor=closingFor;
            }
        }

        static Make Of(Faction army) => army switch
        {
            // SINCGARS with an H-250 handset: 16 kbit/s delta modulation, hard edges.
            Faction.Union => new(300,3400,25,2.8f,.26f,1,every:2),
            // Analogue manpack: open hiss and a long crash when the key goes up.
            Faction.Frontier => new(320,3250,24,3.1f,.37f,1.4f),
            // Digital set that announces itself with a short tone. It lets more
            // of the low voice through and codes it finer, because in Mandarin
            // the tune of a syllable is part of the word.
            Faction.China => new(210,3500,19,2.3f,.25f,.7f,every:1,opening:1950,openingFor:.055f),
            // A cheap handheld, overdriven, with the beep nobody turned off.
            Faction.FreeTowns => new(340,3300,19,2.6f,.3f,1.4f,closing:1180,closingFor:.09f)
        };

        internal enum Mount : byte { Handset, Vehicle, Desk }

        // One key press. The game thread fills it in and never touches it
        // again; the audio thread owns everything below the line.
        internal sealed class Station
        {
            public readonly float[] Speech;   // SpeechRate, mono, breaths and pauses included
            public readonly int Length;
            readonly Make make;
            readonly float carrier, flutter, surroundings, offset, floor;
            readonly int hush, lead, tail;
            volatile bool released;
            internal float Seconds => (lead+Length*2+tail)/(float)Rate;
            internal float SquelchTail => make.Tail;
            // Let go of the key now, mid-word if need be.
            internal void Release() => released=true;

            uint noise;
            int at;
            bool up;
            float envelope=.02f, phase, fade, fadeTo, tone, y, slope, previous;
            int bits;
            Biquad low1, low2, high1, high2, presence;

            // signal: carrier over noise in dB. Twenty and more is a strong
            // set, twelve is thin, under nine it starts to break up.
            // place: 0 to 1, how much walls and wrecks make it flutter.
            // around: how loud the fight reaches the open microphone.
            internal Station(float[] speech,int length,Faction army,Mount mount,float signal,float place,float around,uint seed)
            {
                Speech=speech;
                Length=length;
                make=Of(army);
                carrier=Mathf.Pow(10,signal/20);
                flutter=place;
                surroundings=around;
                noise=seed*2654435761u|1;
                // Two transmitters are never on quite the same frequency. The
                // step is the click when either key moves.
                offset=(Uniform()*.5f+.5f)*(mount==Mount.Desk ? .05f : .14f)*(Uniform()>0 ? 1 : -1);
                // The squelch opens on noise before this carrier takes hold.
                hush=(int)(Rate*(.15f+(Uniform()*.5f+.5f)*.07f));
                lead=hush+(int)(Rate*(.045f+make.OpeningFor*1.35f+(Uniform()*.5f+.5f)*.05f));
                tail=(int)(Rate*(.05f+make.ClosingFor*1.2f));
                // A desk stands in a quiet room, so nothing is pulled up between the words.
                floor=mount==Mount.Desk ? .13f : .055f;
                low1=low2=Biquad.Pass(make.Low*(mount==Mount.Vehicle ? 1.2f : 1),Rate,true);
                high1=high2=Biquad.Pass(make.High,Rate,false);
                // The microphone itself rises towards 3 kHz.
                presence=Biquad.Shelf(1250,Rate,make.Lift*(mount==Mount.Vehicle ? .8f : 1));
                fade=fadeTo=1;
            }

            float Uniform() => Dice.Signed(ref noise);

            // One sample of this set's carrier. False once the key is up.
            internal bool Transmit(float around,out float i,out float q)
            {
                i=q=0;
                if (at<hush && !released) { ++at; return true; }
                if (!up && (released || at>=lead+Length*2)) { up=true; upAt=at; }
                if (up && at>=upAt+tail) return false;
                int press=up ? at-upAt : at<lead ? at-hush : -1;

                float speech=0;
                int index=at-lead;
                if (!up && index>=0)
                {
                    // The bank is stored at half this rate.
                    int s=index>>1;
                    speech=Speech[s];
                    if ((index&1)!=0 && s+1<Length) speech=(speech+Speech[s+1])*.5f;
                }
                // Switch contacts and the body of the handset moving in the hand.
                float handling=0;
                if (press>=0 && press<Rate/40)
                {
                    float t=press/(float)Rate;
                    handling=Mathf.Exp(-t*620)*Mathf.Sin(t*2*Mathf.PI*2350)*.5f+Uniform()*Mathf.Exp(-t*900)*.4f;
                    if (t>.011f) handling+=Mathf.Exp(-(t-.011f)*750)*Mathf.Sin((t-.011f)*2*Mathf.PI*3050)*.3f;
                }
                // The switch clicks in the set, behind the microphone. In front
                // of it the click would hold the first word down.
                float x=presence.Run(low2.Run(low1.Run(speech+around*surroundings)))+handling;

                // Automatic level: quick to back off, slow to come up, so breath
                // and nearby shots swell between the words and a close report
                // knocks the next syllable down.
                float size=Mathf.Abs(x);
                envelope+=(size-envelope)*(size>envelope ? .012f : .00016f);
                x*=.42f/Mathf.Max(envelope,floor);
                x=Tanh(x*make.Drive);
                x=high2.Run(high1.Run(x));

                int since=at-hush-Rate/50;
                if (make.OpeningFor>0 && since>0 && since<make.OpeningFor*Rate) x=Tone(make.Opening);
                else if (up && make.ClosingFor>0 && at-upAt>Rate/80 && at-upAt<Rate/80+make.ClosingFor*Rate) x=Tone(make.Closing);
                if (make.Every>0) x=Delta(x);

                // Walls and wrecks: the signal swims as either end moves.
                if ((at&1023)==0) fadeTo=1-flutter*(.5f+.5f*Uniform())*.86f;
                fade+=(fadeTo-fade)*.0011f;

                phase+=2*Mathf.PI*4200/Rate*(x+offset);
                if (phase>Mathf.PI) phase-=2*Mathf.PI;
                else if (phase<-Mathf.PI) phase+=2*Mathf.PI;
                float strength=carrier*fade;
                i=Mathf.Cos(phase)*strength;
                q=Mathf.Sin(phase)*strength;
                ++at;
                return true;
            }
            int upAt;

            float Tone(float hertz)
            {
                tone+=2*Mathf.PI*hertz/Rate;
                if (tone>Mathf.PI) tone-=2*Mathf.PI;
                return Mathf.Sin(tone)*.5f;
            }

            // Continuously variable slope delta modulation: one bit says up or
            // down, and a run of equal bits makes the steps larger.
            float Delta(float x)
            {
                if (at%make.Every!=0) return y;
                bool bit=x>=y;
                bits=(bits<<1|(bit ? 1 : 0))&7;
                float share=.5f*make.Every;
                slope+=((bits is 0 or 7 ? 1f : 0)-slope)*.0125f*share;
                float step=(.012f+.3f*slope)*share;
                previous=y;
                y=y*(1-.06f*share)+(bit ? step : -step);
                return (previous+y)*.5f;
            }
        }

        // Second-order sections.
        internal struct Biquad
        {
            float b0,b1,b2,a1,a2,x1,x2,y1,y2;

            internal static Biquad Pass(float cutoff,float rate,bool high)
            {
                float w=2*Mathf.PI*cutoff/rate, cos=Mathf.Cos(w), alpha=Mathf.Sin(w)/(2*.7071f), a0=1+alpha;
                float side=(high ? -(1+cos) : 1-cos)/a0;
                return new Biquad { b0=Mathf.Abs(side)*.5f, b1=side, b2=Mathf.Abs(side)*.5f, a1=-2*cos/a0, a2=(1-alpha)/a0 };
            }

            internal static Biquad Shelf(float centre,float rate,float decibels,float damping=.7071f)
            {
                float a=Mathf.Pow(10,decibels/40), w=2*Mathf.PI*centre/rate, cos=Mathf.Cos(w), root=2*Mathf.Sqrt(a)*Mathf.Sin(w)*damping;
                float a0=(a+1)-(a-1)*cos+root;
                return new Biquad
                {
                    b0=a*((a+1)+(a-1)*cos+root)/a0, b1=-2*a*((a-1)+(a+1)*cos)/a0, b2=a*((a+1)+(a-1)*cos-root)/a0,
                    a1=2*((a-1)-(a+1)*cos)/a0, a2=((a+1)-(a-1)*cos-root)/a0
                };
            }

            internal static Biquad Peak(float centre,float rate,float decibels,float width)
            {
                float a=Mathf.Pow(10,decibels/40), w=2*Mathf.PI*centre/rate, cos=Mathf.Cos(w), alpha=Mathf.Sin(w)*.5f/width, a0=1+alpha/a;
                return new Biquad { b0=(1+alpha*a)/a0, b1=-2*cos/a0, b2=(1-alpha*a)/a0, a1=-2*cos/a0, a2=(1-alpha/a)/a0 };
            }

            internal float Run(float x)
            {
                float y=b0*x+b1*x1+b2*x2-a1*y1-a2*y2;
                x2=x1; x1=x; y2=y1; y1=y;
                return y;
            }
        }

        static float Tanh(float x)
        {
            if (x>4) return 1;
            if (x<-4) return -1;
            float e=Mathf.Exp(2*x);
            return (e-1)/(e+1);
        }

        // ---- the commander's end ----

        readonly Make own;
        Station first, second;
        Station next;                 // handed over from the game thread
        uint noise=0x2f6e2b1;
        Biquad inPhase1, inPhase2, quadrature1, quadrature2, cut1, cut2, roof1, roof2, cup;
        float lastI, lastQ, deemphasis, gate, silence, level=.25f;
        double step, clock;
        float before, after;

        internal RadioSet(Faction army)
        {
            own=Of(army);
            inPhase1=inPhase2=quadrature1=quadrature2=Biquad.Pass(7600,Rate,false);
            cut1=cut2=Biquad.Pass(own.Low*.97f,Rate,true);
            // The voice ends near 3.4 kHz, the receiver's own hiss reaches higher.
            roof1=roof2=Biquad.Pass(5300,Rate,false);
            // The ear cup rings a little where speech is clearest.
            cup=Biquad.Peak(2450,Rate,4.5f,1.3f);
        }

        // Key a set. Whoever is still talking stays on the air until told to let go.
        // Null takes back one the mixer has not started.
        internal void Key(Station station) => Volatile.Write(ref next,station);
        // Somebody holds his key.
        internal bool Busy => Volatile.Read(ref next)!=null || Volatile.Read(ref first)!=null;
        // The same, or the squelch has yet to shut behind him.
        internal bool Open => Busy || Volatile.Read(ref gate)>0;
        // An answer is on its way, so the squelch stays open until it comes.
        internal volatile bool Expecting;

        // Adds the net to an interleaved block. `around` is what the open
        // microphone hears, mono, one sample a frame, or null.
        internal void Mix(float[] data,int channels,int rate,float gain,float[] around)
        {
            if (Volatile.Read(ref next) is { } keyed)
            {
                (first,second)=(keyed,first);
                // Last, so that the net never looks free in between.
                Interlocked.CompareExchange(ref next,null,keyed);
            }
            if (first==null && gate<=0) return;
            step=Rate/(double)rate;
            for (int frame=0,i=0;i<data.Length;frame++,i+=channels)
            {
                clock+=step;
                while (clock>=1)
                {
                    clock-=1;
                    before=after;
                    after=Receive(around!=null ? around[frame] : 0);
                }
                float sample=(before+(after-before)*(float)clock)*gain;
                for (int c=0;c<channels;c++) data[i+c]+=sample;
            }
        }

        float Uniform() => Dice.Signed(ref noise);

        internal float Receive(float around)
        {
            float i=0,q=0;
            bool carrier=false;
            if (second!=null)
            {
                if (second.Transmit(around,out float a,out float b)) { i+=a; q+=b; carrier=true; }
                else second=null;
            }
            if (first!=null)
            {
                if (first.Transmit(around,out float a,out float b)) { i+=a; q+=b; carrier=true; }
                else { first=second; second=null; }
            }
            // Noise operates the squelch, so it opens on noise and shuts some
            // time after the carrier has gone.
            silence=carrier ? 0 : silence+1f/Rate;
            float open=silence<(Expecting ? 2.2f : own.Tail) ? 1 : 0;
            gate=open>gate ? Mathf.Min(1,gate+.02f) : Mathf.Max(0,gate-.02f);
            if (gate<=0 && !carrier) { lastI=lastQ=deemphasis=0; return 0; }

            float hiss=own.Hiss;
            i+=(Uniform()+Uniform()+Uniform())*hiss;
            q+=(Uniform()+Uniform()+Uniform())*hiss;
            i=inPhase2.Run(inPhase1.Run(i));
            q=quadrature2.Run(quadrature1.Run(q));
            float cross=lastI*q-lastQ*i, dot=lastI*i+lastQ*q;
            lastI=i; lastQ=q;
            float sound=cross==0 && dot==0 ? 0 : Mathf.Atan2(cross,dot)*(Rate/(2*Mathf.PI*4200));
            // Partial de-emphasis: the highs the microphone lifted stay up.
            deemphasis+=(sound-deemphasis)*.42f;
            sound=cut2.Run(cut1.Run(deemphasis*gate*(carrier ? 1 : .6f)));
            sound=cup.Run(roof2.Run(roof1.Run(sound)));
            // The headset amplifier holds everything at one level.
            float size=Mathf.Abs(sound);
            level+=(size-level)*(size>level ? .01f : .0002f);
            return Tanh(sound*.62f/Mathf.Max(level,.12f)*.5f);
        }
    }
}
