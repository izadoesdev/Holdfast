using UnityEngine;

namespace Siltline
{
    // Reusable field mix, independent of the UI radio and simulation RNG.
    internal sealed class FieldAmbience
    {
        enum Sound { Wind, River, Clearing, Song }
        readonly AudioSource wind, river, clearing, song;
        public readonly FieldFoley Foley;
        float nextSong;
        int phrase;
        int heard;
        bool paused;

        public FieldAmbience(GameObject owner)
        {
            AudioSource Source(Sound sound,int seconds)
            {
                var source=owner.AddComponent<AudioSource>();
                source.playOnAwake=false;
                source.loop=sound is Sound.Wind or Sound.River;
                source.clip=Synthesize(sound,seconds);
                return source;
            }
            wind=Source(Sound.Wind,9);
            river=Source(Sound.River,7);
            clearing=Source(Sound.Clearing,1);
            song=Source(Sound.Song,1);
            Foley=new FieldFoley(owner);
        }

        static AudioClip Synthesize(Sound kind,int seconds)
        {
            bool loop=kind is Sound.Wind or Sound.River;
            const int rate=22050, blend=rate/4;
            var samples=new float[seconds*rate];
            var random=new System.Random(217+seconds);
            float bass=0,mid=0,high=0,flutter=0,angle=0;
            for (int i=0;i<samples.Length+(loop ? blend : 0);i++)
            {
                float t=(float)i/rate;
                float noise=(float)random.NextDouble()*2-1;
                bass+=(noise-bass)*.014f;
                mid+=(noise-mid)*.095f;
                high+=(noise-high)*.5f;
                flutter+=(noise-flutter)*.0009f;
                float sound;
                if (kind==Sound.Song)
                {
                    // Frequency-swept whistles, with soft attacks and a short trill.
                    bool trill=t>.49f;
                    float u=trill ? (t-.49f)*9 : t*4;
                    float note=u%1;
                    float pitch=trill ? 2810-1020*note+160*Mathf.Sin(31*t) :
                        1850+700*Mathf.Sin(note*3.7f)+325*Mathf.Floor(u);
                    angle=Mathf.Repeat(angle+pitch*(2*Mathf.PI/rate),2*Mathf.PI);
                    float env=Mathf.Sin(Mathf.PI*Mathf.Min(1,note*1.38f));
                    sound=(Mathf.Sin(angle)+.084f*Mathf.Sin(angle*2))*env*env*
                        Mathf.Clamp01((.96f-t)*4)*.38f;
                }
                else if (!loop)
                {
                    // Two snaps, a low impact and the trailing leaf rustle.
                    float snap=t<.14f ? t : t-.14f;
                    sound=(high-mid)*Mathf.Exp(-snap*48)*.54f+
                        mid*Mathf.Exp(-t*4)*.41f+
                        .19f*Mathf.Sin(461*snap)*Mathf.Exp(-snap*19);
                    sound*=Mathf.Clamp01((1-t)*15);
                }
                else if (kind==Sound.Wind)
                    sound=(bass*.84f+mid*.13f+(high-mid)*.038f)*(.81f+flutter*5);
                else
                    sound=(mid-bass)*.33f+(high-mid)*(.13f+flutter*1.4f);
                // Crossfade the continuation into the start to avoid loop clicks.
                int j=i%samples.Length;
                samples[j]=i<samples.Length ? sound : Mathf.Lerp(sound,samples[j],(float)j/blend);
            }
            var clip=AudioClip.Create(kind.ToString(),samples.Length,1,rate,false);
            clip.SetData(samples,0);
            return clip;
        }

        public void Reset()
        {
            Foley.Reset();
            heard=0;
            phrase=0;
            nextSong=3;
            paused=false;
            clearing.Stop();
            song.Stop();
            wind.volume=river.volume=0;
            wind.Play();
            river.Play();
        }

        public void Update(Battlefield map,FieldCamera rig,float phase,bool stopped,bool muted)
        {
            wind.mute=river.mute=clearing.mute=song.mute=muted;
            if (paused!=stopped)
            {
                paused=stopped;
                if (paused) { wind.Pause(); river.Pause(); clearing.Pause(); song.Pause(); }
                else { wind.UnPause(); river.UnPause(); clearing.UnPause(); song.UnPause(); }
            }
            if (paused) return;
            var at=rig.Focus;
            float near=1-Mathf.InverseLerp(10,92,rig.Span);
            float gust=Landscape.Gust(phase,at.x,at.y);
            wind.volume=(.12f+.19f*near)*(.7f+.46f*gust);
            river.volume=.37f*near*(1-Mathf.InverseLerp(0,18,map.Shore(at)));
            if (phase>=nextSong)
            {
                ++phrase;
                nextSong=phase+13+5*Mathf.Sin(phrase*2.71f);
                if (!muted && near>.25f)
                {
                    song.panStereo=.68f*Mathf.Sin(phrase*2.32f);
                    song.pitch=.95f+.18f*Mathf.Cos(phrase*4.35f);
                    song.volume=.058f*near;
                    song.timeSamples=phrase%3==0 ? song.clip.samples/2 : 0;
                    song.Play();
                }
            }
            float closest=38;
            while (heard<map.Cleared.Count)
            {
                var item=map.Cleared[heard++];
                if (item.side<0 || item.prop.model=="Tuft" || muted) continue;
                var offset=item.prop.Point-at;
                float distance=offset.magnitude;
                if (distance>=closest) continue;
                closest=distance;
                clearing.panStereo=Mathf.Clamp(Vector2.Dot(offset,rig.Right)/Mathf.Max(6,rig.Span),-.85f,.85f);
                clearing.pitch=Battlefield.Tree(item.prop.model) ? .8f : 1.24f;
            }
            if (closest<38)
            {
                clearing.volume=.72f*(1-closest/38)*near;
                clearing.Play();
            }
        }

        public void Dispose()
        {
            Foley.Dispose();
            Object.Destroy(wind.clip);
            Object.Destroy(river.clip);
            Object.Destroy(clearing.clip);
            Object.Destroy(song.clip);
        }
    }
}
