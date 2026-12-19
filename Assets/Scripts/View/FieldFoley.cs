using UnityEngine;

namespace Siltline
{
    internal enum FoleyTone
    {
        Turf, Grit, Bank, Boards, Cloth, Spade, Knock, Latch, Freight, Breath, Snow,
        Tab, Detent, Turn, Blocked, Lift, Stake, Timber, Earth, Canvas, Bolt, Concrete
    }

    // Short contact sounds under the field mix. The view offers only contacts
    // it actually rendered. No scene queries, timers on actors or event queue
    // that can play out after a pause, camera cut or loss of sight.
    internal sealed class FieldFoley
    {
        struct Pick
        {
            public FoleyTone Tone;
            public Vector3 Point;
            public Transform Head;
            public float Load, Gain, Pitch;
        }

        struct Contact
        {
            public FieldVoice Voice;
            public Pick Pick;
            public FieldAcoustics.Path Path;
            public float Level;
        }

        const int Step=0, Work=1, Breath=2, Lanes=3;
        readonly GameObject owner;
        readonly FieldAcoustics ear;
        // Six steps, four work strikes and a breath can overlap, plus the outgoing view.
        Contact[] playing=new Contact[2*(6+4+1)];
        int count;
        readonly FieldVoice echo, completion;
        Vector3 completedAt;
        internal AudioClip Clip(FoleyTone tone) => clips[(int)tone];
        readonly AudioClip[] clips=new AudioClip[(int)FoleyTone.Concrete+1];
        // Art/district.py lays a cross timber every .372 m. At normal
        // pitch the deck loop passes 18 per second, with staggered joints
        // in the two wheel boards every nine timbers.
        const int Timbers=18;
        internal const float DeckSpeed=.372f*Timbers;
        // Keep the rolling position across dry gaps and changes of surface,
        // without running silent copies of the recordings.
        internal struct WheelPhase
        {
            double tread, deck;

            public WheelPhase(float offset) => tread=deck=offset;

            public void Advance(float elapsed,float speed,float pitch)
            {
                if (speed<=0) return;
                tread+=elapsed*pitch;
                deck+=elapsed*speed/DeckSpeed;
            }

            public float Seek(float length,bool timber) => length>0 ? (float)((timber ? deck : tread)%length) : 0;
        }

        internal readonly BattleBus.Sound Deck=new(Make(FoleyTone.Boards,true));
        internal readonly BattleBus.Sound Powder=new(Make(FoleyTone.Snow,true));
        internal readonly BattleBus.Sound Spray=new(Make(FoleyTone.Bank,true));
        readonly Pick[] picks=new Pick[2*Lanes];
        readonly float[] next=new float[Lanes];
        float gain, clock, interval, breath, bounce;
        Vector2 image;
        FieldVoice reflecting;
        Transform speaker;
        bool accepting, present, active;

        public FieldFoley(GameObject owner,FieldAcoustics ear)
        {
            this.owner=owner;
            this.ear=ear;
            for (int i=0;i<playing.Length;i++) playing[i].Voice=new FieldVoice(owner,"Contact");
            echo=new FieldVoice(owner,"Early return");
            echo.Source.priority=210;
            completion=new FieldVoice(owner,"Site completion");
            for (int i=0;i<clips.Length;i++) clips[i]=Make((FoleyTone)i);
        }

        void Retire(int i)
        {
            var voice=playing[i].Voice;
            if (reflecting==voice) reflecting=null;
            playing[i]=playing[--count];
            playing[count]=new Contact { Voice=voice };
        }

        public void Reset()
        {
            for (int i=0;i<count;i++) playing[i].Voice.Source.Stop();
            echo.Source.Stop();
            completion.Source.Stop();
            gain=breath=0;
            accepting=active=false;
            ForgetContacts();
            count=0;
        }

        void ForgetContacts()
        {
            reflecting=null;
            speaker=null;
            System.Array.Clear(next,0,next.Length);
            System.Array.Clear(picks,0,picks.Length);
            for (int i=0;i<count;i++) playing[i].Pick=default;
        }

        public void Begin(float phase,bool fast,bool stopped)
        {
            if (stopped || phase<clock)
            {
                if (active) Reset();
                clock=phase;
                return;
            }
            if (completion.Source.isPlaying)
            {
                if (ear.Cut) completion.Source.Stop();
                else MixCompletion(false);
            }
            // Prime one continuous pose on entry. Old contacts can fade
            // across a cut, but must never be traced from the new view.
            float mix=ear.Silent ? 0 : Mathf.InverseLerp(32,9,ear.Span);
            accepting=gain>0 && mix>0 && !ear.Cut;
            if (active && !accepting)
            {
                if (gain>0) ForgetContacts();
                for (int i=count-1;i>=0;--i)
                    if (playing[i].Voice.Release()==0) Retire(i);
                echo.Release();
            }
            active|=mix>0;
            gain=mix*(fast ? .105f : .18f);
            breath=fast ? 0 : Mathf.InverseLerp(14,7,ear.Span);
            interval=fast ? .18f : .055f;
            clock=phase;
            present=false;
            if (accepting) System.Array.Clear(picks,0,picks.Length);
        }

        internal static FoleyTone Completion(Works type) => type switch
        {
            Works.Trench=>FoleyTone.Spade,
            Works.MGNest=>FoleyTone.Bolt,
            Works.Bunker=>FoleyTone.Concrete,
            Works.Sandbags or Works.Fortify=>FoleyTone.Bank,
            Works.Wire or Works.TankTraps=>FoleyTone.Latch,
            _=>FoleyTone.Canvas
        };

        internal void ConstructionComplete(Vector3 at,Works type)
        {
            if (ear.Silent || AudioListener.pause || FieldAudio.EffectsVolume<=0 || Application.isBatchMode) return;
            if ((at.Ground()-ear.Focus).sqrMagnitude>=48*48) return;
            completedAt=at;
            active=true;
            MixCompletion(true);
            completion.Source.clip=Clip(Completion(type));
            completion.Source.Play();
        }

        void MixCompletion(bool start)
        {
            var path=ear.Trace(completedAt);
            float range=Mathf.InverseLerp(48,5,(completedAt.Ground()-ear.Focus).magnitude);
            completion.Set(.48f*range*path.Gain*FieldAudio.EffectsVolume,path.Pan,path.Cutoff,start);
        }

        public bool Breathing => accepting && breath>0;

        // Only an exhale starts a voice. While it lasts the same head must
        // keep reporting in the live pose pass, not just in a fading sighting.
        public void Breathe(Transform head,float effort,float opacity,float seed,bool exhale)
        {
            if (head==speaker) present=true;
            if (exhale && clock>=next[Breath])
                Propose(Breath,FoleyTone.Breath,head.position,(.14f+.39f*effort)*opacity,seed,head);
        }

        float Level(FoleyTone tone,Vector3 point,float load)
        {
            float distance=(point.Ground()-ear.Focus).magnitude;
            return gain*load*(tone==FoleyTone.Breath ? breath*Mathf.InverseLerp(7,1,distance) :
                Mathf.InverseLerp(18,1,distance));
        }

        public void Offer(FoleyTone tone,Vector3 point,float load,float seed) =>
            Propose(tone<=FoleyTone.Cloth || tone==FoleyTone.Snow ? Step : Work,tone,point,load,seed,null);

        // Two finalists per lane: a muffled step behind a wall can lose to
        // one in the open. A crowd never costs more than six path traces.
        void Propose(int lane,FoleyTone tone,Vector3 point,float load,float seed,Transform head)
        {
            if (!accepting || clock<next[lane]) return;
            float amount=Level(tone,point,load);
            int i=lane*2;
            if (amount<.004f || amount<=picks[i+1].Gain) return;
            if (amount>picks[i].Gain) picks[i+1]=picks[i];
            else ++i;
            picks[i]=new Pick
            {
                Tone=tone, Point=point, Head=head, Load=load, Gain=amount,
                Pitch=lane==Breath ? .88f+.21f*seed+.12f*load :
                    .94f+.19f*Mathf.Repeat(seed*3.77f+clock*.49f,1)-.085f*load
            };
        }

        public void Flush()
        {
            if (!accepting) return;
            if (reflecting!=null && !echo.Source.isPlaying) reflecting=null;
            float volume=FieldAudio.EffectsVolume;
            float blend=count>0 ? FieldVoice.Blend(Time.unscaledDeltaTime) : 1;
            float total=0, fading=0;
            for (int i=count-1;i>=0;--i)
            {
                ref var contact=ref playing[i];
                var voice=contact.Voice;
                if (!voice.Source.isPlaying)
                {
                    Retire(i);
                    continue;
                }
                ref var pick=ref contact.Pick;
                bool trace=ear.PathsChanged || pick.Gain==0;
                if (pick.Tone==FoleyTone.Breath)
                {
                    if (present && pick.Head==speaker)
                    {
                        var point=speaker.position;
                        trace|=!pick.Point.Equals(point);
                        pick.Point=point;
                    }
                    else pick=default;
                }
                pick.Gain=pick.Load>0 ? Level(pick.Tone,pick.Point,pick.Load) : 0;
                if (pick.Gain<.002f)
                {
                    pick.Gain=0;
                    contact.Level=voice.Release();
                    if (reflecting==voice) contact.Level+=echo.Release();
                    fading+=contact.Level;
                    continue;
                }
                if (trace) contact.Path=ear.Trace(pick.Point);
                else contact.Path.Pan=ear.Pan(pick.Point.Ground());
                contact.Level=Mathf.Lerp(contact.Level,pick.Gain*contact.Path.Gain*volume,blend);
                total+=contact.Level;
            }
            if (reflecting==null) fading+=echo.Release();
            int continuing=count;
            total+=Select(Work,volume);
            total+=Select(Step,volume);
            total+=Select(Breath,volume);
            // Limit after smoothing so new attacks share the previous mix's headroom with fading tails.
            float available=Mathf.Max(0,4*.18f*volume-fading);
            float scale=total>available ? available/total : 1;
            for (int i=0;i<count;i++)
            {
                ref var contact=ref playing[i];
                if (contact.Pick.Gain<=0) continue;
                contact.Level*=scale;
                Mix(contact.Voice,contact.Level,contact.Path,i>=continuing);
            }
            accepting=false;
        }

        float Select(int lane,float volume)
        {
            var pick=picks[2*lane];
            if (pick.Gain<=0) return 0;
            bool reflect=lane!=Breath && reflecting==null && !echo.Source.isPlaying;
            var path=ear.Trace(pick.Point,reflect);
            var other=picks[2*lane+1];
            if (other.Gain>pick.Gain*path.Gain)
            {
                var alternative=ear.Trace(other.Point,reflect);
                if (other.Gain*alternative.Gain>pick.Gain*path.Gain) { pick=other; path=alternative; }
            }
            if (pick.Gain*path.Gain<.003f) return 0;
            if (count==playing.Length) System.Array.Resize(ref playing,count*2);
            ref var contact=ref playing[count++];
            contact.Voice??=new FieldVoice(owner,"Contact");
            if (lane==Breath) speaker=pick.Head;
            contact.Pick=pick;
            contact.Path=path;
            var direct=contact.Voice.Source;
            Debug.Assert(!direct.isPlaying);
            var clip=clips[(int)pick.Tone];
            direct.clip=clip;
            direct.pitch=pick.Pitch;
            if (path.Echo*pick.Gain*path.Gain>.002f)
            {
                reflecting=contact.Voice;
                image=path.Image;
                bounce=path.Echo;
                echo.Source.clip=clip;
                echo.Source.pitch=pick.Pitch;
            }
            next[lane]=clock+(lane==Breath ? 1.06f : interval*(lane==Step ? 1 : 1.75f));
            contact.Level=pick.Gain*path.Gain*volume;
            return contact.Level;
        }

        void Mix(FieldVoice voice,float level,in FieldAcoustics.Path path,bool start)
        {
            if (voice==reflecting)
            {
                // Share the original level between the direct sound and one
                // darker, later image. No feedback loop or accumulated tail.
                echo.Set(level*bounce,ear.Pan(image),Mathf.Min(6400,path.Cutoff*.72f),start,mixed:true);
                level*=1-bounce;
            }
            voice.Set(level,path.Pan,path.Cutoff,start,mixed:true);
            if (!start) return;
            voice.Source.Play();
            if (voice==reflecting) echo.Source.PlayDelayed(path.Delay);
        }

        // Bake the rail knock, accelerating whistle and exhaust into one
        // mono voice. The field bus applies pitch, reflections and distance.
        static AudioClip rocketRush;
        internal static AudioClip RocketRush()
        {
            if (rocketRush!=null) return rocketRush;
            const int rate=22050;
            var data=new float[rate*4/5];
            var random=new System.Random(7139);
            float rumble=0,jet=0,phase=0;
            for (int i=0;i<data.Length;i++)
            {
                float t=i/(float)rate;
                float n=(float)random.NextDouble()*2-1;
                rumble+=(n-rumble)*.052f;
                jet+=(n-jet)*.47f;
                float rise=1-Mathf.Exp(-5*t);
                phase+=(2*Mathf.PI/rate)*(245+665*rise+36*rumble);
                // A sharp rail strike, then a downward pressure sweep under
                // the rising motor. Leave a gap in the roar before the next rail.
                float knock=(.62f*Mathf.Sin(967*t)+.45f*(n-jet))*Mathf.Exp(-52*t);
                float shove=.68f*Mathf.Sin(390*t+15*(1-Mathf.Exp(-31*t)))*Mathf.Exp(-13*t);
                float rush=1.62f*rumble+(.48f-.24f*rise)*(jet-rumble);
                float whistle=(.17f+.08f*jet)*Mathf.Sin(phase)+.068f*Mathf.Sin(phase*2.013f);
                float tail=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.8f,t));
                float wave=knock+shove+Mathf.Clamp01(64*t)*tail*(rush*(1-.56f*rise)+rise*whistle);
                data[i]=Mathf.Clamp01(400*t)*wave/(1+Mathf.Abs(wave));
            }
            rocketRush=AudioClip.Create("Katyusha",data.Length,1,rate,false);
            rocketRush.SetData(data,0);
            return rocketRush;
        }

        // The low pulse lands behind the crack. Its second harmonic keeps
        // the punch audible on small speakers without lifting the whole tail.
        static AudioClip pressure;
        internal static AudioClip Pressure()
        {
            if (pressure!=null) return pressure;
            const int rate=22050;
            var data=new float[rate/2];
            var random=new System.Random(1791);
            float air=0;
            for (int i=0;i<data.Length;i++)
            {
                float t=i/(float)rate;
                air+=((float)random.NextDouble()*2-1-air)*.036f;
                float phase=314*t+16*(1-Mathf.Exp(-27*t));
                float pulse=Mathf.Sin(phase)+.34f*Mathf.Sin(phase*2.07f);
                data[i]=Mathf.Clamp01(t*142)*Mathf.Clamp01((.5f-t)*12)*
                    (.51f*pulse*Mathf.Exp(-14*t)+.57f*air*Mathf.Exp(-6*t));
            }
            pressure=AudioClip.Create("Pressure",data.Length,1,rate,false);
            pressure.SetData(data,0);
            return pressure;
        }

        // Keep each dive on the warning clock. Changing the pitch of a
        // stock whistle would also move its crescendo away from the blast.
        static readonly System.Collections.Generic.Dictionary<Role,(string name,AudioClip clip)> dives=new();
        internal static (string name,AudioClip clip) Dive(Role role)
        {
            if (dives.TryGetValue(role,out var cached) && cached.clip!=null) return cached;
            var (high,low,air)=role switch
            {
                Role.Badger=>(1370,510,.25f),
                Role.Sokol=>(765,185,.52f),
                Role.Branik=>(1080,320,.93f),
                Role.Katyusha=>(1570,410,.74f),
                _=>throw new System.ArgumentOutOfRangeException(nameof(role))
            };
            const int rate=22050;
            var data=new float[Mathf.RoundToInt(rate*FieldAudio.IncomingSeconds)];
            var random=new System.Random(4510+(int)role);
            float lowPass=0,phase=0;
            for (int i=0;i<data.Length;i++)
            {
                float u=i/(float)(data.Length-1);
                float n=(float)random.NextDouble()*2-1;
                lowPass+=(n-lowPass)*.16f;
                float hz=Mathf.Lerp(high,low,u*(.34f+.66f*u));
                phase+=2*Mathf.PI/rate*hz*(1+.045f*lowPass);
                float cry=Mathf.Sin(phase)+.29f*Mathf.Sin(phase*1.97f);
                float roar=lowPass*2.8f+n*.28f;
                float wave=(1-air*.76f)*cry+air*u*roar;
                data[i]=u*u*Mathf.Clamp01((1-u)*320)*wave/(1+Mathf.Abs(wave));
            }
            string name=role+"Dive";
            var clip=AudioClip.Create(name,data.Length,1,rate,false);
            clip.SetData(data,0);
            return dives[role]=(name,clip);
        }

        // One contact per material and continuous wheel textures,
        // made once with private noise streams, shared across matches.
        internal static AudioClip Make(FoleyTone tone,bool rolling=false)
        {
            const int rate=22050;
            var data=new float[rolling ? rate*2 : tone==FoleyTone.Breath ? rate*43/100 : rate/4];
            var random=new System.Random(9053+(int)tone);
            float low=0,mid=0,high=0,crust=0,jet=0;
            for (int i=0;i<data.Length;i++)
            {
                float t=i/(float)rate;
                float n=(float)random.NextDouble()*2-1;
                low+=(n-low)*.033f;
                mid+=(n-mid)*.21f;
                high+=(n-high)*.74f;
                if (rolling && tone==FoleyTone.Bank)
                {
                    // Each pocket of water briefly opens up the high hiss
                    // above the softer wash from the contact patch.
                    jet*=.997f;
                    if (random.NextDouble()<.003) jet=Mathf.Max(jet,Mathf.Abs(n));
                    float spray=(mid-low)*.18f+(high-mid)*(.30f+.42f*jet)+(n-high)*.16f*jet;
                    data[i]=Mathf.Clamp(spray,-.76f,.76f);
                    continue;
                }
                if (rolling && tone==FoleyTone.Boards)
                {
                    const int plank=rate/Timbers;
                    float age=(i%plank)/(float)rate;
                    float joint=(i/plank)%9 is 0 or 4 ? 1 : .5f;
                    float knock=.42f*Mathf.Sin(659*age)+.26f*Mathf.Sin(1245*age)+mid;
                    data[i]=joint*knock*Mathf.Exp(-45*age)*Mathf.Clamp01(age*900)*
                        Mathf.Clamp01((plank-i%plank)*.01f);
                    continue;
                }
                if (tone==FoleyTone.Breath)
                {
                    // A soft rush of air, briefly brighter at the lips, then
                    // narrowing as the shoulders settle. No impact transient.
                    float puff=Mathf.SmoothStep(0,1,t/.061f)*Mathf.SmoothStep(1,0,(t-.065f)/.365f);
                    data[i]=puff*((mid-low)*.65f+(high-mid)*(.19f-.36f*t))*(.9f+.1f*Mathf.Sin(43*t));
                    continue;
                }
                float thump=(.35f*Mathf.Sin((658-2200*t)*t)+1.4f*low)*Mathf.Exp(-36*t);
                float u=Mathf.Max(0,t-.054f);
                float follow=Mathf.Clamp01(u*340)*Mathf.Exp(-37*u);
                // A boot breaks the crust in little clusters, then the
                // forefoot rolls through a second, softer layer of crystals.
                if (tone==FoleyTone.Snow)
                {
                    crust*=.941f;
                    if (random.NextDouble()<.014) crust=.2f+.8f*Mathf.Abs(n);
                    float grains=(high-mid)*(.18f+.93f*crust)+(mid-low)*(.82f+.45f*crust);
                    if (rolling)
                    {
                        // Continuous compression, without the heel strike.
                        data[i]=Mathf.Clamp(.72f*grains,-.76f,.76f);
                        continue;
                    }
                    float press=Mathf.Clamp01(t*115)*Mathf.Exp(-23*t)+.68f*follow;
                    data[i]=Mathf.Clamp(.57f*thump+press*grains,-.76f,.76f)*
                        Mathf.Clamp01(t*570)*Mathf.Clamp01((.25f-t)*35);
                    continue;
                }
                float scrape=(mid-low)*Mathf.Exp(-15*t)*Mathf.Clamp01(t*45);
                float tick=(high-mid)*Mathf.Exp(-64*t);
                float sound=tone switch
                {
                    // A short contact, then the tab, pawl or loose fitting springs back.
                    FoleyTone.Tab=>.64f*tick+.73f*scrape+.37f*(high-mid)*follow,
                    FoleyTone.Detent=>.71f*tick+.46f*Mathf.Sin(3860*t)*Mathf.Exp(-106*t),
                    FoleyTone.Turn=>.46f*thump+.71f*tick+(.64f*(high-mid)+.31f*mid)*follow,
                    FoleyTone.Blocked=>.76f*thump+.64f*low*Mathf.Exp(-58*t),
                    FoleyTone.Lift=>scrape*.68f+(high-mid)*follow*.4f,
                    FoleyTone.Stake=>.78f*thump+.66f*tick+(.34f*Mathf.Sin(2790*u)+.68f*mid)*follow,
                    FoleyTone.Timber=>thump+.13f*tick+.41f*Mathf.Sin(1260*t)*Mathf.Exp(-31*t)+low*follow,
                    FoleyTone.Earth=>1.15f*thump+.59f*scrape+1.6f*low*follow,
                    FoleyTone.Canvas=>thump*.73f+scrape*.86f+follow*(mid+.57f*(high-mid)),
                    FoleyTone.Bolt=>thump+scrape*.51f+follow*(.44f*Mathf.Sin(4970*u)+.58f*(high-mid)),
                    FoleyTone.Concrete=>1.26f*thump+.33f*scrape+follow*(low+.31f*Mathf.Sin(3140*u)+.23f*tick),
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
            // Timber knocks already taper at every joint.
            const int edge=50;
            if (rolling && tone!=FoleyTone.Boards)
                for (int i=0;i<edge;i++)
                {
                    float fade=(float)i/edge;
                    data[i]*=fade;
                    data[data.Length-1-i]*=fade;
                }
            var clip=AudioClip.Create(rolling ? "Rolling "+tone : tone.ToString(),data.Length,1,rate,false);
            clip.SetData(data,0);
            return clip;
        }

        public void Dispose()
        {
            Reset();
            foreach (var clip in clips) Object.Destroy(clip);
            Object.Destroy(Deck.Clip);
            Object.Destroy(Powder.Clip);
            Object.Destroy(Spray.Clip);
        }
    }
}
