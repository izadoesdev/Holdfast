using UnityEngine;

namespace Siltline
{
    // Reusable field mix, independent of the UI radio and simulation RNG.
    internal sealed class FieldAmbience
    {
        enum Sound { Wind, River, Clearing, Song, Feed, Iris }
        readonly FieldVoice wind, river, clearing, song, feed;
        internal readonly AudioClip Iris;
        public readonly FieldAcoustics Ear=new();
        public readonly FieldFoley Foley;
        const int Cell=16, Columns=Battlefield.Width/Cell, Rows=Battlefield.Height/Cell;
        readonly Vector3[] perches=new Vector3[Columns*Rows];
        Vector3 clearingAt, songAt;
        float nextSong;
        int phrase;
        int heard;
        bool paused;

        public FieldAmbience(GameObject owner)
        {
            FieldVoice Source(Sound sound,int seconds)
            {
                var voice=new FieldVoice(owner,sound.ToString());
                voice.Source.loop=Loop(sound);
                voice.Source.clip=Synthesize(sound,seconds);
                return voice;
            }
            wind=Source(Sound.Wind,9);
            river=Source(Sound.River,7);
            clearing=Source(Sound.Clearing,1);
            song=Source(Sound.Song,1);
            feed=Source(Sound.Feed,4);
            Iris=Synthesize(Sound.Iris,.16f);
            Foley=new FieldFoley(owner,Ear);
        }

        static bool Loop(Sound kind) => kind is Sound.Wind or Sound.River or Sound.Feed;

        static AudioClip Synthesize(Sound kind,float seconds)
        {
            bool loop=Loop(kind);
            const int rate=22050, blend=rate/4;
            var samples=new float[(int)(seconds*rate)];
            var random=new System.Random(217+(int)seconds);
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
                if (kind==Sound.Feed)
                {
                    // Two soft beating harmonics under the wind. The same
                    // loop continues across zoom and palette changes.
                    angle+=.0236f+flutter*.003f;
                    sound=bass*.52f+(mid-bass)*.067f+
                        (.051f*Mathf.Sin(angle)+.021f*Mathf.Sin(angle*2.034f))*(1+flutter*4);
                }
                else if (kind==Sound.Iris)
                {
                    // The motor coasts between the opening click and the catch.
                    float tap=t<.066f ? t : t-.066f;
                    float click=Mathf.Exp(-tap*92)*Mathf.Min(1,tap*1200);
                    float motor=Mathf.Sin(t*Mathf.PI/seconds);
                    sound=(high-mid+.28f*Mathf.Sin(5200*tap))*click*.55f+
                        motor*motor*(.042f*Mathf.Sin(t*(3800-11000*t))+.12f*mid);
                }
                else if (kind==Sound.Song)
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

        static int CellAt(Vector2 p) => (int)p.y/Cell*Columns+(int)p.x/Cell;

        public void Reset(Battlefield map)
        {
            Foley.Reset();
            Stop();
            phrase=0;
            nextSong=3;
            songAt=clearingAt=default;
            // One real tree per patch; no prop search during play. Pre-built
            // yards should neither sing from a removed tree nor replay its fall.
            System.Array.Clear(perches,0,perches.Length);
            foreach (var p in map.Layout.props)
                if (Battlefield.Inside(p.Point) && Battlefield.Tree(p.model))
                    perches[CellAt(p.Point)]=p.Point.World(map.Natural(p.Point)+3.7f*p.size);
            foreach (var item in map.Cleared) RemovePerch(item.prop);
            heard=map.Cleared.Count;
        }

        void Stop()
        {
            wind.Source.Stop();
            river.Source.Stop();
            clearing.Source.Stop();
            song.Source.Stop();
            feed.Source.Stop();
            paused=true;
        }

        void RemovePerch(Vale.Prop prop)
        {
            if (!Battlefield.Tree(prop.model) || !Battlefield.Inside(prop.Point)) return;
            int cell=CellAt(prop.Point);
            if (perches[cell].Ground()!=prop.Point) return;
            perches[cell]=default;
        }

        bool Perch(Vector2 at)
        {
            int col=(int)at.x/Cell,row=(int)at.y/Cell;
            var aim=at+new Vector2(Mathf.Cos(phrase*2.32f),Mathf.Sin(phrase*2.32f))*9;
            float best=float.MaxValue;
            for (int z=Mathf.Max(0,row-2);z<=Mathf.Min(Rows-1,row+2);z++)
            for (int x=Mathf.Max(0,col-2);x<=Mathf.Min(Columns-1,col+2);x++)
            {
                var p=perches[z*Columns+x];
                if (p==Vector3.zero || (p.Ground()-at).sqrMagnitude>=36*36) continue;
                float cost=(p.Ground()-aim).sqrMagnitude;
                if (cost>=best) continue;
                best=cost;
                songAt=p;
            }
            return best<float.MaxValue;
        }

        // Keep a phrase or a falling branch in world space as the view turns.
        void Local(FieldVoice voice,Vector3 point,float level,float radius,bool start)
        {
            if (!start && !voice.Source.isPlaying) return;
            level*=Mathf.InverseLerp(radius,0,(point.Ground()-Ear.Focus).magnitude);
            if (level<=0) { voice.Release(); return; }
            var path=Ear.Trace(point);
            voice.Set(level*path.Gain,path.Pan,path.Cutoff);
            if (start) voice.Source.Play();
        }

        public void Update(Skirmish game,FieldCamera rig,float phase,bool stopped,bool muted,bool fast)
        {
            var map=game.Map;
            var at=rig.SoundFocus;
            float span=rig.SoundSpan;
            bool airborne=rig.AirCenter.HasValue;
            Ear.Listen(map,at,rig.SoundRight,span,stopped || muted,game.Sites,game.Viewer);
            Foley.Begin(phase,fast,stopped || muted);
            if (stopped || muted)
            {
                if (!paused) Stop();
            }
            else if (Ear.Silent)
            {
                wind.Release();
                river.Release();
                clearing.Release();
                song.Release();
                feed.Release();
            }
            bool entering=paused || Ear.Cut;
            float near=Mathf.InverseLerp(92,10,span);
            if (airborne) near*=.28f;
            float closest=38;
            while (heard<map.Cleared.Count)
            {
                var item=map.Cleared[heard++];
                RemovePerch(item.prop);
                if (songAt.Ground()==item.prop.Point) songAt=default;
                if (entering || item.side==-game.Viewer || item.prop.model=="Tuft" || near<=0) continue;
                float distance=(item.prop.Point-at).magnitude;
                if (distance>=closest) continue;
                closest=distance;
                clearingAt=item.prop.Point.World(map.Elevation(item.prop.Point)+.56f);
                clearing.Source.pitch=Battlefield.Tree(item.prop.model) ? .8f : 1.24f;
            }
            if (Ear.Silent) return;
            // The breeze arrives from up-valley, opposite the lean in Landscape.
            float gust=Landscape.Gust(phase,at.x,at.y);
            var upstream=at-new Vector2(11,3.96f);
            var air=Ear.Trace(upstream.World(map.Elevation(upstream)+1.6f));
            float breeze=(.12f+.19f*near)*(.7f+.46f*gust)*Mathf.InverseLerp(150,92,span);
            wind.Set(breeze*air.Gain,air.Pan*.24f,air.Cutoff);
            if (!wind.Source.isPlaying) wind.Source.Play();
            if (airborne && FieldAudio.EffectsVolume>0)
            {
                float level=(.19f-.29f*near)*FieldAudio.EffectsVolume;
                feed.Set(level*(.88f+.22f*gust),air.Pan*.13f,1550+2700*near);
                if (!feed.Source.isPlaying) feed.Source.Play();
            }
            else if (feed.Source.isPlaying)
            {
                if (FieldAudio.EffectsVolume<=0) feed.Source.Stop();
                else feed.Release();
            }
            float water=.37f*near*Mathf.InverseLerp(18,0,map.Shore(at));
            if (water>0)
            {
                int i=Mathf.Clamp((int)at.y,0,Battlefield.Height-1);
                float x=Mathf.Lerp(map.Layout.middle[i],map.Layout.middle[i+1],at.y-i);
                var flow=Ear.Trace(new Vector3(x,0,at.y));
                river.Set(water*flow.Gain,flow.Pan*.72f,flow.Cutoff);
                if (!river.Source.isPlaying) river.Source.Play();
            }
            else river.Release();
            bool sing=false;
            if (phase>=nextSong)
            {
                ++phrase;
                nextSong=phase+13+5*Mathf.Sin(phrase*2.71f);
                sing=!entering && near>.25f && Landscape.DaylightFactor>0 && Perch(at);
                if (sing)
                {
                    song.Source.pitch=.95f+.18f*Mathf.Cos(phrase*4.35f);
                    song.Source.timeSamples=phrase%3==0 ? song.Source.clip.samples/2 : 0;
                }
            }
            Local(song,songAt,songAt==default ? 0 : .058f*near*Landscape.DaylightFactor,36,sing);
            Local(clearing,clearingAt,.72f*near,38,closest<38);
            paused=false;
        }

        public void Dispose()
        {
            Foley.Dispose();
            Object.Destroy(wind.Source.clip);
            Object.Destroy(river.Source.clip);
            Object.Destroy(clearing.Source.clip);
            Object.Destroy(song.Source.clip);
            Object.Destroy(feed.Source.clip);
            Object.Destroy(Iris);
        }
    }
}
