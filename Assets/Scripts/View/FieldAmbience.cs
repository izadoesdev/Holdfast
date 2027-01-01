using UnityEngine;

namespace Siltline
{
    // Reusable field mix, independent of the UI radio and simulation RNG.
    internal sealed class FieldAmbience
    {
        internal enum Sound { Clearing, Song, Feed, Iris }
        const float TrillStart=.49f, IrisSeconds=.16f;
        readonly FieldVoice clearing, song, feed;
        readonly FieldVoice breeze, power, activity, habitat, village;
        AudioClip birds;
        readonly AudioClip crows=Clip("Crows"), leaves=Clip("Leaves"), pines=Clip("Pines"), crickets=Clip("Night"),
            fly=Clip("Buzz"), hen=Clip("Hen"), alarm=Clip("Alarm"), canvas=Clip("Canvas"),
            work=Clip("Work"), murmur=Clip("Murmur");
        internal AudioClip Iris { get; private set; }
        static AudioClip Clip(string name) => Resources.Load<AudioClip>("Field/Quiet/"+name);
        Vector3 villageAt;
        float nextVillage, nextWork=1.7f;
        int chore, visit;
        readonly System.Random pauses=new(1865);
        float Vary() => (float)pauses.NextDouble();
        public readonly FieldAcoustics Ear=new() { Listening=new(AudioSettings.outputSampleRate) };
        public readonly FieldFoley Foley;
        const int Cell=16;
        FieldSize size;
        int Columns, Rows;
        Vector3[] perches;
        Vector3 clearingAt, songAt;
        FieldAcoustics.Path breezePath;
        float wind;
        float nextSong;
        int phrase;
        int heard;
        bool paused;

        public FieldAmbience(GameObject owner)
        {
            FieldVoice Source(Sound sound,int seconds)
            {
                var voice=new FieldVoice(owner,sound.ToString(),Ear);
                voice.Source.loop=Loop(sound);
                voice.Source.clip=Synthesize(sound,seconds);
                return voice;
            }
            clearing=Source(Sound.Clearing,1);
            song=Source(Sound.Song,1);
            feed=Source(Sound.Feed,4);
            birds=song.Source.clip;
            habitat=new FieldVoice(owner,"Canopy",Ear);
            habitat.Source.loop=true;
            village=new FieldVoice(owner,"Village",Ear);
            // These three sources survive a map load, even while the field clock is paused.
            breeze=new FieldVoice(owner,"Camp wind",Ear);
            power=new FieldVoice(owner,"Generator",Ear);
            activity=new FieldVoice(owner,"Camp work",Ear);
            breeze.Source.ignoreListenerPause=power.Source.ignoreListenerPause=activity.Source.ignoreListenerPause=true;
            breeze.Source.loop=power.Source.loop=true;
            breeze.Source.clip=Resources.Load<AudioClip>("Field/ValleyWind");
            power.Source.clip=Clip("Generator");
            Iris=Synthesize(Sound.Iris,IrisSeconds);
            Foley=new FieldFoley(owner,Ear);
            AudioSettings.OnAudioConfigurationChanged+=Remake;
        }

        // A new audio device throws away every clip made in code. The loops among them
        // start again by themselves the next frame they are wanted.
        void Remake(bool deviceChanged)
        {
            bool birdsong=song.Source.clip==birds;
            Object.Destroy(clearing.Source.clip);
            Object.Destroy(birds);
            Object.Destroy(feed.Source.clip);
            Object.Destroy(Iris);
            clearing.Source.clip=Synthesize(Sound.Clearing,1);
            birds=Synthesize(Sound.Song,1);
            if (birdsong) song.Source.clip=birds;
            feed.Source.clip=Synthesize(Sound.Feed,4);
            Iris=Synthesize(Sound.Iris,IrisSeconds);
            Foley.Remake();
        }

        static bool Loop(Sound kind) => kind==Sound.Feed;

        internal static AudioClip Synthesize(Sound kind,float seconds)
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
                    bool trill=t>=TrillStart;
                    float u=trill ? (t-TrillStart)*9 : t*4;
                    float note=u%1;
                    float pitch=trill ? 2810-1020*note+160*Mathf.Sin(31*t) :
                        1850+700*Mathf.Sin(note*3.7f)+325*Mathf.Floor(u);
                    angle=Mathf.Repeat(angle+pitch*(2*Mathf.PI/rate),2*Mathf.PI);
                    float env=Mathf.Sin(Mathf.PI*Mathf.Min(1,note*1.38f));
                    sound=(Mathf.Sin(angle)+.084f*Mathf.Sin(angle*2))*env*env*
                        Mathf.Clamp01((.96f-t)*4)*.38f;
                }
                else
                {
                    // Two snaps, a low impact and the trailing leaf rustle.
                    float snap=t<.14f ? t : t-.14f;
                    sound=(high-mid)*Mathf.Exp(-snap*48)*.54f+
                        mid*Mathf.Exp(-t*4)*.41f+
                        .19f*Mathf.Sin(461*snap)*Mathf.Exp(-snap*19);
                    sound*=Mathf.Clamp01((1-t)*15);
                }
                // Crossfade the continuation into the start to avoid loop clicks.
                int j=i%samples.Length;
                samples[j]=i<samples.Length ? sound : Mathf.Lerp(sound,samples[j],(float)j/blend);
            }
            var clip=AudioClip.Create(kind.ToString(),samples.Length,1,rate,false);
            clip.SetData(samples,0);
            return clip;
        }

        int CellAt(Vector2 p) => (int)p.y/Cell*Columns+(int)p.x/Cell;

        public void Reset(Battlefield map)
        {
            Ear.Reset(map);
            Foley.Reset();
            Stop();
            phrase=0;
            nextSong=3;
            nextVillage=5;
            visit=0;
            villageAt=default;
            bool salt=map.Layout.Land.Desert;
            habitat.Source.clip=salt ? crickets : map.Layout.Land.Celsius<0 ? pines : leaves;
            song.Source.clip=salt ? birds : crows;
            songAt=clearingAt=default;
            // One real tree per patch; no prop search during play. Pre-built
            // yards should neither sing from a removed tree nor replay its fall.
            size=map.Size;
            Columns=(map.Width+Cell-1)/Cell;
            Rows=(map.Height+Cell-1)/Cell;
            if (perches?.Length!=Columns*Rows) perches=new Vector3[Columns*Rows];
            else System.Array.Clear(perches,0,perches.Length);
            foreach (var p in map.Layout.props)
                if (size.Inside(p.Point) && Battlefield.Tree(p.model))
                    perches[CellAt(p.Point)]=p.Point.World(map.Natural(p.Point)+3.7f*p.size);
            foreach (var item in map.Cleared) RemovePerch(item.prop);
            heard=map.Cleared.Count;
        }

        void Stop()
        {
            habitat.Source.Stop();
            village.Source.Stop();
            clearing.Source.Stop();
            song.Source.Stop();
            feed.Source.Stop();
            paused=true;
        }

        void RemovePerch(Vale.Prop prop)
        {
            if (!Battlefield.Tree(prop.model) || !size.Inside(prop.Point)) return;
            int cell=CellAt(prop.Point);
            if (perches[cell].Ground()!=prop.Point) return;
            perches[cell]=default;
        }

        bool Perch(Vector2 at,out Vector3 perch,bool calling=false)
        {
            perch=default;
            int col=(int)at.x/Cell,row=(int)at.y/Cell;
            var aim=at+new Vector2(Mathf.Cos(phrase*2.32f),Mathf.Sin(phrase*2.32f))*9;
            float best=float.MaxValue;
            for (int z=Mathf.Max(0,row-2);z<=Mathf.Min(Rows-1,row+2);z++)
            for (int x=Mathf.Max(0,col-2);x<=Mathf.Min(Columns-1,col+2);x++)
            {
                var p=perches[z*Columns+x];
                if (p==Vector3.zero || (p.Ground()-at).sqrMagnitude>=36*36) continue;
                float cost=(p.Ground()-aim).sqrMagnitude;
                if (cost>=best || calling && Ear.Trace(p).Gain<.8f) continue;
                best=cost;
                perch=p;
            }
            return best<float.MaxValue;
        }

        void Sustain(FieldVoice voice,float level,float pan,float cutoff)
        {
            var source=voice.Source;
            bool playing=source.isPlaying;
            voice.Set(level,pan,cutoff,!playing || Ear.Cut);
            if (playing) return;
            // Re-enter a shower where the running loop would be.
            var clip=source.clip;
            voice.Level(0);
            source.timeSamples=(int)(AudioSettings.dspTime*clip.frequency%clip.samples);
            source.Play();
        }

        // Keep a phrase or a falling branch in world space as the view turns.
        void Local(FieldVoice voice,Vector3 point,float level,float radius,bool start)
        {
            bool playing=voice.Source.isPlaying;
            if (!start && !playing) return;
            level*=Mathf.InverseLerp(radius,0,(point.Ground()-Ear.Focus).magnitude);
            if (point==default || level<=0) { voice.Release(); return; }
            var path=Ear.Trace(point);
            voice.Set(level*path.Gain,path.Pan,path.Cutoff,!playing || Ear.Cut);
            if (start) voice.Source.Play();
        }

        // A loading screen has no world to listen through. Keep the camp running
        // there, then let the actual field (or the quiet after the result) take over.
        public void Passage(Panel panel,Faction army,Skirmish game,bool muted,bool talking,FieldView view=null)
        {
            bool title=panel is Panel.Main or Panel.Loading;
            if (title || panel==Panel.Report && AudioListener.pause) Ear.Listening.Rest(FilmTime.Step);
            bool field=panel==Panel.Field && game!=null && !AudioListener.pause;
            float volume=muted || FieldAudio.MasterVolume<=0 ? 0 : FieldAudio.EffectsVolume;
            float dt=FilmTime.Step;
            var home=field ? game.Own : null;
            if (home!=null) army=home.Faction;
            bool camp=home!=null && home.Sites[0].Powered && Ear.Detailed &&
                (home.Yard-Ear.Focus).sqrMagnitude<105*105;
            float engineLevel=(field && Ear.Firing ? .061f : .09f)*Camp("Power",out var pan,out var cutoff);
            if (!camp && field && Ear.Detailed && game.Map.Layout.Land.Desert &&
                Landscape.DaylightFactor>0 && Ear.StreetPoint(.38f,out var engine))
            {
                var path=Ear.Trace(engine);
                engineLevel=.026f*path.Gain*Ear.Detail*Landscape.DaylightFactor*
                    Mathf.InverseLerp(46,8,(engine.Ground()-Ear.Focus).magnitude);
                pan=path.Pan;
                cutoff=Mathf.Min(path.Cutoff,1550);
            }
            // Keep one valley wind loop and its sample position across all four screens.
            float air=title ? .054f : panel==Panel.Report ? .05f : field ? wind : 0;
            Fade(breeze,air,field ? breezePath.Pan*.24f : -.08f,field ? breezePath.Cutoff : 5600);
            if (field) breeze.Source.volume*=Ear.Background*Ear.Aside;
            power.Source.pitch=army switch { Faction.Frontier=>.89f,Faction.China=>1.06f,Faction.FreeTowns=>1.15f,Faction.Union=>1 };
            Fade(power,engineLevel,pan,cutoff);
            bool busy=title || camp && !Ear.Startled && !talking;
            if (busy && volume>0) nextWork-=dt;
            if (busy && volume>0 && nextWork<=0 && !activity.Source.isPlaying)
            {
                var sound=(chore++%3) switch { 0=>canvas,1=>work,_=>murmur };
                nextWork=(title ? 4 : 8)+Vary()*5;
                activity.Source.clip=sound;
                activity.Level(0);
                activity.Source.pitch=.91f+.18f*Vary();
                activity.Source.Play();
            }
            if (activity.Source.isPlaying)
            {
                var sound=activity.Source.clip;
                float gain=sound==murmur ? .031f : sound==canvas ? .069f : .056f;
                string model=sound==murmur ? "Power" : sound==canvas ?
                    army switch { Faction.FreeTowns=>"Awning",Faction.China=>"Section",Faction.Union or Faction.Frontier=>"Shelter" } :
                    army switch { Faction.FreeTowns=>"Hearth",Faction.Frontier=>"Kitchen",Faction.Union or Faction.China=>"Pallet" };
                float level=Camp(model,out var side,out var hz);
                activity.Set(busy ? gain*level*volume : 0,title ? sound==canvas ? -.36f : .38f : side,hz,false);
            }

            float Camp(string model,out float side,out float hz)
            {
                side=-.28f;
                hz=2900;
                if (title) return 1;
                if (!camp) return 0;
                var at=home.Yard;
                if (view!=null && !view.CampPoint(model,out at)) return 0;
                float level=Ear.Detail*Mathf.InverseLerp(68,20,(at-Ear.Focus).magnitude);
                if (level<=0) return 0;
                var path=Ear.Trace(at.World(game.Map.Natural(at)+1));
                side=path.Pan;
                hz=Mathf.Min(hz,path.Cutoff);
                return level*path.Gain;
            }

            void Fade(FieldVoice voice,float level,float side,float hz)
            {
                var source=voice.Source;
                float gain=volume==0 ? 0 : Mathf.Lerp(source.isPlaying ? voice.Dry : 0,level*volume,1-Mathf.Exp(-dt*3));
                if (level*volume==0 && gain<.0001f) { if (source.isPlaying) source.Stop(); return; }
                voice.Set(gain,side,hz,false,1-Mathf.Exp(-dt*5));
                if (!source.isPlaying) source.Play();
            }
        }

        void Outdoors(Vector2 at,float phase,bool salt,float near,float gust,bool entering)
        {
            float day=Landscape.DaylightFactor, gain=near*FieldAudio.EffectsVolume;
            float bed=0, pan=breezePath.Pan;
            if (salt)
            {
                if (!Ear.Startled) bed=.028f*(1-day);
            }
            else if (Perch(at,out var branch))
            {
                bed=(.024f+.046f*gust)*(Ear.Firing ? 1 : 2)*Mathf.InverseLerp(42,0,(branch.Ground()-at).magnitude);
                pan=Ear.Pan(branch.Ground());
            }
            if (bed*gain>0) Sustain(habitat,bed*gain*breezePath.Gain,pan*.4f,breezePath.Cutoff);
            else habitat.Release();
            if (entering) nextVillage=phase+4+3*Vary();
            bool start=phase>=nextVillage;
            if (start)
            {
                nextVillage=phase+(salt ? 12 : 42)+Vary()*16;
                start=near>.1f && !Ear.Startled && (!salt || day>.35f) &&
                    Ear.StreetPoint(Vary(),out villageAt,clear:true);
                if (start)
                {
                    village.Source.clip=salt ? visit++%2==0 ? fly : hen : alarm;
                    village.Source.pitch=.92f+.16f*Vary();
                }
            }
            float strength=village.Source.clip==alarm ? .038f : .09f*day;
            Local(village,villageAt,Ear.Startled ? 0 : strength*gain,62,start);
        }

        internal static float WindLevel(bool firing,float gust,float near,float span,float gain)
        {
            float breezeLevel=firing ? .54f+1.1f*gust : 2.06f+1.02f*gust;
            float strength=(.025f+.0058f*near)*breezeLevel*Mathf.Lerp(.52f,1,Mathf.InverseLerp(150,92,span));
            return strength*gain;
        }

        internal static float BirdSong(bool crow,bool startled,float near,float daylight,float volume) =>
            startled ? 0 : (crow ? .081f : .058f)*near*daylight*volume;

        public void Update(Skirmish game,FieldCamera rig,float phase,bool stopped,bool muted,bool fast,FieldEffects effects=null)
        {
            var map=game.Map;
            float volume=FieldAudio.EffectsVolume;
            // A guest at fraction one can receive a new tick without a change
            // of phase. Hold samples only if both clocks are still stopped.
            if (stopped && !muted && volume>0 && Ear.Holding(map,phase,game.Ticks)) return;
            var at=rig.SoundFocus;
            float span=rig.SoundSpan;
            bool airborne=rig.AirCenter.HasValue;
            // Combat shares the listener, but has its own volume control.
            bool quiet=stopped || muted;
            Ear.Listen(map,at,rig.SoundRight,span,quiet,game.Sites,game.Viewer,(effects,phase,game.Ticks),rig.SoundHeight);
            quiet|=volume<=0;
            Foley.Begin(phase,fast,quiet);
            if (quiet)
            {
                if (!paused) Stop();
            }
            else if (Ear.Silent)
            {
                habitat.Release();
                village.Release();
                clearing.Release();
                song.Release();
                feed.Release();
            }
            bool entering=paused || Ear.Cut;
            if (entering) songAt=clearingAt=default;
            float near=Mathf.InverseLerp(92,10,span);
            if (airborne) near*=.28f;
            float closest=38*38;
            int clearingIndex=-1;
            while (heard<map.Cleared.Count)
            {
                var item=map.Cleared[heard++];
                RemovePerch(item.prop);
                if (songAt.Ground()==item.prop.Point) songAt=default;
                if (entering || item.side!=0 && item.side!=game.Viewer || item.prop.model=="Tuft" || near<=0) continue;
                float distance=(item.prop.Point-at).sqrMagnitude;
                if (distance>=closest) continue;
                closest=distance;
                clearingIndex=heard-1;
            }
            wind=0;
            if (quiet) return;
            float gust=Landscape.Gust(phase,at.x,at.y);
            if (Ear.Silent)
            {
                // From this high the valley wind is all that is left, with nothing in its way.
                breezePath=new FieldAcoustics.Path { Gain=1, Cutoff=22000 };
                wind=WindLevel(Ear.Firing,gust,near,span,breezePath.Gain);
                return;
            }
            if (clearingIndex>=0)
            {
                var prop=map.Cleared[clearingIndex].prop;
                clearingAt=prop.Point.World(map.Elevation(prop.Point)+.56f);
                clearing.Source.pitch=Battlefield.Tree(prop.model) ? .8f : 1.24f;
            }
            // The breeze arrives from up-valley, opposite the lean in Landscape.
            var upstream=at-new Vector2(11,3.96f);
            if (entering || Ear.PathsChanged)
                breezePath=Ear.Trace(upstream.World(map.Elevation(upstream)+1.6f));
            else
            {
                Ear.ApplyZoom(ref breezePath);
                breezePath.Pan=Ear.Pan(upstream);
            }
            wind=WindLevel(Ear.Firing,gust,near,span,breezePath.Gain);
            if (airborne)
            {
                float level=(.19f-.29f*near)*volume;
                Sustain(feed,level*(.88f+.22f*gust),breezePath.Pan*.13f,1550+2700*near);
            }
            else feed.Release();
            Outdoors(at,phase,map.Layout.Land.Desert,near,gust,entering);
            bool sing=false;
            if (phase>=nextSong)
            {
                ++phrase;
                nextSong=phase+13+5*Mathf.Sin(phrase*2.71f);
                sing=!entering && !Ear.Startled && near>.25f && Landscape.DaylightFactor>0 && Perch(at,out songAt,calling:true);
                if (sing)
                {
                    song.Source.pitch=.95f+.18f*Mathf.Cos(phrase*4.35f);
                    song.Source.timeSamples=song.Source.clip==birds && phrase%3==0 ? Mathf.CeilToInt(TrillStart*song.Source.clip.frequency) : 0;
                }
            }
            if (sing || song.Source.isPlaying)
            {
                bool crow=song.Source.clip==crows;
                Local(song,songAt,BirdSong(crow,Ear.Startled || songAt==default,near,Landscape.DaylightFactor,volume),crow ? 110 : 36,sing);
            }
            Local(clearing,clearingAt,.72f*near*volume,38,clearingIndex>=0);
            paused=false;
        }

        public void Dispose()
        {
            AudioSettings.OnAudioConfigurationChanged-=Remake;
            Foley.Dispose();
            Object.Destroy(clearing.Source.clip);
            Object.Destroy(birds);
            Object.Destroy(feed.Source.clip);
            Object.Destroy(Iris);
        }
    }
}
