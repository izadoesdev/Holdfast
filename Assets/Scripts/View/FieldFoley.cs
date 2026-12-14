using UnityEngine;

namespace Siltline
{
    internal enum FoleyTone { Turf, Grit, Bank, Boards, Cloth, Spade, Knock, Latch, Freight }

    // Short contact sounds under the field mix. The view offers only contacts
    // it actually rendered. No scene queries, timers on actors or event queue
    // that can play out after a pause, camera cut or loss of sight.
    internal sealed class FieldFoley
    {
        struct Pick
        {
            public FoleyTone Tone;
            public float Gain, Pan, Pitch;
        }

        readonly AudioSource[] voices=new AudioSource[4];
        readonly AudioClip[] clips=new AudioClip[(int)FoleyTone.Freight+1];
        readonly Pick[] picks=new Pick[2];
        readonly float[] next=new float[2];
        Vector2 focus, right;
        float gain, panScale, clock, interval;

        public FieldFoley(GameObject owner)
        {
            for (int i=0;i<voices.Length;i++)
            {
                voices[i]=owner.AddComponent<AudioSource>();
                voices[i].playOnAwake=false;
            }
            for (int i=0;i<clips.Length;i++) clips[i]=Make((FoleyTone)i);
        }

        public void Reset()
        {
            foreach (var voice in voices) voice.Stop();
            gain=next[0]=next[1]=0;
            picks[0]=picks[1]=default;
        }

        public void Begin(FieldCamera rig,float phase,bool quiet,bool fast)
        {
            float mix=quiet ? 0 : FieldAudio.EffectsVolume*(1-Mathf.InverseLerp(9,32,rig.Span));
            if (mix<=0)
            {
                if (gain>0) Reset();
                return;
            }
            focus=rig.Focus;
            right=rig.Right;
            panScale=1/Mathf.Max(5,rig.Span*.84f);
            gain=mix*(fast ? .105f : .18f);
            interval=fast ? .18f : .055f;
            clock=phase;
            picks[0]=picks[1]=default;
        }

        // Take the strongest step and the strongest work sound in the frame.
        // A platoon arriving together should not drown out a quiet tool stroke.
        public void Offer(FoleyTone tone,Vector3 point,float load,float seed)
        {
            int lane=tone<=FoleyTone.Cloth ? 0 : 1;
            if (gain<=0 || clock<next[lane]) return;
            var d=point.Ground()-focus;
            float amount=gain*load*(1-Mathf.InverseLerp(1,18,d.magnitude));
            if (amount<.004f || amount<=picks[lane].Gain) return;
            picks[lane]=new Pick
            {
                Tone=tone, Gain=amount,
                Pan=Mathf.Clamp(Vector2.Dot(d,right)*panScale,-.83f,.83f),
                Pitch=.94f+.19f*Mathf.Repeat(seed*3.77f+clock*.49f,1)-.085f*load
            };
        }

        public void Flush()
        {
            if (gain<=0) return;
            for (int lane=1;lane>=0;lane--)
            {
                var pick=picks[lane];
                if (pick.Gain<=0) continue;
                picks[lane]=default;
                foreach (var voice in voices)
                {
                    if (voice.isPlaying) continue;
                    voice.clip=clips[(int)pick.Tone];
                    voice.panStereo=pick.Pan;
                    voice.volume=pick.Gain;
                    voice.pitch=pick.Pitch;
                    voice.Play();
                    next[lane]=clock+interval*(lane==0 ? 1 : 1.75f);
                    break;
                }
            }
        }

        // One short sample per material, made once with a private noise
        // stream. Separate the initial load, the sole rolling down, and
        // the much softer shift of cloth, gravel or fittings afterwards.
        static AudioClip Make(FoleyTone tone)
        {
            const int rate=22050;
            var data=new float[rate/4];
            var random=new System.Random(9053+(int)tone);
            float low=0,mid=0,high=0;
            for (int i=0;i<data.Length;i++)
            {
                float t=i/(float)rate;
                float n=(float)random.NextDouble()*2-1;
                low+=(n-low)*.033f;
                mid+=(n-mid)*.21f;
                high+=(n-high)*.74f;
                float thump=(.35f*Mathf.Sin((658-2200*t)*t)+1.4f*low)*Mathf.Exp(-36*t);
                float scrape=(mid-low)*Mathf.Exp(-15*t)*Mathf.Clamp01(t*45);
                float tick=(high-mid)*Mathf.Exp(-64*t);
                float u=Mathf.Max(0,t-.054f);
                float follow=Mathf.Clamp01(u*340)*Mathf.Exp(-37*u);
                float sound=tone switch
                {
                    FoleyTone.Grit=>thump*.75f+tick*.55f+scrape*.68f+(n-low)*follow*.17f,
                    FoleyTone.Bank=>thump+scrape*.38f+mid*follow*.69f,
                    FoleyTone.Boards=>thump+tick*.42f+Mathf.Sin(1245*t)*Mathf.Exp(-27*t)*.23f+low*follow,
                    FoleyTone.Cloth=>scrape*(.77f+follow)+(high-mid)*follow*.13f,
                    FoleyTone.Spade=>thump*.7f+scrape*1.4f+tick*.63f+mid*follow*.58f,
                    FoleyTone.Knock=>thump*.6f+tick*.72f+Mathf.Sin(2137*t)*Mathf.Exp(-47*t)*.34f,
                    FoleyTone.Latch=>tick*.7f+thump*.75f+follow*(.26f*Mathf.Sin(4160*u)+.47f*mid),
                    FoleyTone.Freight=>thump+low*follow*1.7f+tick*.37f,
                    _=>thump*.78f+scrape*.65f+(mid-low)*follow*.33f
                };
                data[i]=Mathf.Clamp(sound,-.75f,.75f)*Mathf.Clamp01(t*660)*Mathf.Clamp01((.25f-t)*39);
            }
            var clip=AudioClip.Create(tone.ToString(),data.Length,1,rate,false);
            clip.SetData(data,0);
            return clip;
        }

        public void Dispose()
        {
            Reset();
            foreach (var clip in clips) Object.Destroy(clip);
        }
    }
}
