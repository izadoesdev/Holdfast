using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The camera hears reports, close passes and landings separately. It reads the
    // same records as the tracers and dust, so a sound never tells more than the
    // picture: an unseen rifle is heard only where its rounds land, and its
    // report comes from no particular side. Loudness and side follow the view:
    // near the middle of the screen and zoomed in is loud, the far side of the
    // district a murmur. Sounds are made by Art/sounds.py.
    //
    // A firefight should be heard, not endured. Combat voices share one bus
    // that sits well under the ambience and the interface,
    // with a -6 dBFS ceiling. Only fire close to the middle of a close view
    // keeps the crack of the muzzle; further off it is the dull far take,
    // filtered and late. Group simultaneous shots, letting the tails ring out.
    // The fire swells as the fighting around the middle of the view hardens:
    // our people pinned or shot at there, enemies in sight close by.
    //
    // Engines and tracks are a bed under all of it, not a solo: the
    // three loudest vehicles in earshot each get a set of loops whose pitch and
    // level follow their speed, faded in and out as they come and go, and
    // quieter zoomed out, at 4x and under heavy fighting. Buildings that fall
    // rumble, wrecks crackle, and each line on the radio gets a squelch.
    public sealed class FieldAudio
    {
        // Each constant starts a non-overlapping range. A shower of debris
        // cannot consume the voices reserved for the events that caused it.
        const int Pass=6, Landing=8, Heavy=11, Grenade=14, Collapse=16,
            Incoming=18, Blast=20, WreckBoom=22, WreckMetal=26, Voices=30, Beds=3;
        static int EndOfLane(int lane) => lane switch
        {
            0=>Pass, Pass=>Landing, Landing=>Heavy, Heavy=>Grenade, Grenade=>Collapse,
            Collapse=>Incoming, Incoming=>Blast, Blast=>WreckBoom, WreckBoom=>WreckMetal, WreckMetal=>Voices,
            _=>throw new System.ArgumentOutOfRangeException(nameof(lane))
        };
        const float IncomingSeconds = 1.6f;
        readonly double epoch=AudioSettings.dspTime;
        float lastSpeed=1;
        float landedTo;
        // The bus level at the height of a fight, the peak ceiling (-6 dBFS)
        // and the envelope step. A quiet stretch sits 4 dB under the bus.
        const float Bus = .36f, Calm = .62f, Ceiling = .5f, Block = .01f;
        // Levels the player chose, 0 to 1: weapons and blasts, and machines,
        // fires and the radio. The settings screen puts "Combat volume" and
        // "Effects volume" sliders next to master volume and writes them here.
        public static float CombatVolume = 1, EffectsVolume = 1;
        readonly Skirmish game;
        readonly FieldView view;
        readonly GameObject host;
        readonly AudioSource[] voices = new AudioSource[Voices];
        readonly AudioLowPassFilter[] air = new AudioLowPassFilter[Voices];
        readonly float[] startedAt = new float[Voices], endsAt = new float[Voices], level = new float[Voices];
        readonly float[][] shapes = new float[Voices][];
        readonly Heard[] active = new Heard[Voices];
        readonly float[] initialLevel = new float[Voices];
        readonly Bed[] beds = new Bed[Beds];
        readonly AudioSource radio, fire;
        readonly AudioLowPassFilter fireAir;
        // Takes of each sound by name, and the far takes of those that have them.
        readonly Dictionary<string,AudioClip[]> takes = new Dictionary<string,AudioClip[]>(), far = new Dictionary<string,AudioClip[]>();
        readonly Dictionary<AudioClip[],int> lastTake = new Dictionary<AudioClip[],int>(32);
        // Each clip's peak every 10 ms, for the ceiling. Clips outlive a battle.
        static readonly Dictionary<AudioClip,float[]> envelopes = new Dictionary<AudioClip,float[]>();
        static float[] samples;
        readonly List<Heard> heard = new List<Heard>(128);
        static readonly System.Comparison<Heard> louder = (a,b) => b.Gain.CompareTo(a.Gain);
        internal FieldAcoustics Ear;
        readonly Rumble[] rumbles = new Rumble[Beds*2];
        int rumbleCount;
        readonly List<VisibleEnemy> seen = new List<VisibleEnemy>(64);
        bool[] fallen = new bool[64];
        uint dice = 0x9e3779b9;
        int heardTo, radioAt = -1;
        string radioText;
        bool primed, radioPrimed;
        float bus = 1, lastTime, intensity, fireLevel, quiet = 1, nextPass, nextSkip, duckPass;

        // How hard the fighting is around the middle of the view, 0 to 1.
        public float Intensity => intensity;

        struct Heard
        {
            public string Sound;
            public bool Distant;
            public int Lane, Explosion;
            public float Gain, Pan, EndPan, Distance, Ground, Delay, Offset, ListenerGain, CenterPan;
            public Vector2 At;
        }

        // A vehicle in earshot this frame.
        struct Rumble
        {
            public int Key;
            public Role Role;
            public Vector2 Point;
            public float Gain, Pan, Distance, Load, Cutoff;
            public bool Digging, Watching;
        }

        // One vehicle's loops: engine, running gear, and the work it does
        // (an excavator's hydraulics, a turret's traverse), all on one filter.
        sealed class Bed
        {
            public AudioSource Engine, Gear, Work;
            public AudioLowPassFilter Air;
            public int Key = int.MinValue, Next = int.MinValue;
            public Rumble Coming, Now;
            public float Level, Target, Throttle, WorkLevel, TurretFrom, TurretUntil;
        }

        public FieldAudio(Skirmish game,Transform parent)
        {
            this.game = game;
            view = parent.GetComponent<FieldPosePass>()?.View;
            host = new GameObject("Field sounds");
            host.transform.SetParent(parent,false);
            var groups = new Dictionary<string,List<AudioClip>>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Field/Sounds"))
            {
                string sound = clip.name.TrimEnd('0','1','2','3','4','5','6','7','8','9');
                if (!groups.TryGetValue(sound,out var list)) groups.Add(sound,list = new List<AudioClip>());
                list.Add(clip);
                if (!envelopes.ContainsKey(clip)) envelopes.Add(clip,Envelope(clip));
            }
            foreach (var pair in groups)
            {
                bool distant = pair.Key.EndsWith("Far");
                (distant ? far : takes).Add(distant ? pair.Key.Substring(0,pair.Key.Length-3) : pair.Key,pair.Value.ToArray());
            }
            for (int i=0;i<Voices;++i)
            {
                voices[i]=Voice(out air[i]);
                // Unity also ranks the entire scene against its real voice
                // limit, independently of our per-category slot allocation.
                if (i>=Heavy) voices[i].priority=i>=WreckBoom ? 48 : 96;
            }
            for (int i = 0; i < Beds; ++i)
            {
                var bed = new Bed();
                bed.Engine = Voice(out bed.Air);
                bed.Gear = bed.Engine.gameObject.AddComponent<AudioSource>();
                bed.Work = bed.Engine.gameObject.AddComponent<AudioSource>();
                foreach (var loop in new[] { bed.Engine, bed.Gear, bed.Work }) Settle(loop,true);
                beds[i] = bed;
            }
            fire = Voice(out fireAir);
            fire.loop = true;
            fire.clip = Clip("Fire");
            radio = Voice(out _);
            landedTo = heardTo = game.Ticks;
        }

        // Each voice has its own filter, so it needs its own object.
        AudioSource Voice(out AudioLowPassFilter filter)
        {
            var holder = new GameObject("Voice");
            holder.transform.SetParent(host.transform,false);
            var voice = holder.AddComponent<AudioSource>();
            Settle(voice,false);
            filter = FieldVoice.Filter(holder);
            if (filter) filter.cutoffFrequency = 22000;
            return voice;
        }

        static void Settle(AudioSource voice,bool loop)
        {
            voice.playOnAwake = false;
            voice.spatialBlend = 0;
            voice.dopplerLevel = 0;
            voice.loop = loop;
            voice.volume = 0;
        }

        AudioClip Clip(string name) => takes.TryGetValue(name,out var clips) && clips.Length > 0 ? clips[0] : null;

        static float[] Envelope(AudioClip clip)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Browser-backed compressed clips cannot reliably expose PCM.
            // The limiter already treats an unknown envelope as full scale.
            return null;
#else
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            int count = clip.samples*clip.channels;
            if (samples == null || samples.Length < count) samples = new float[count];
            if (count == 0 || !clip.GetData(samples,0)) return null;
            int step = Mathf.Max(1,Mathf.RoundToInt(clip.frequency*Block))*clip.channels;
            var shape = new float[(count+step-1)/step];
            for (int i = 0; i < count; ++i)
            {
                float v = Mathf.Abs(samples[i]);
                if (v > shape[i/step]) shape[i/step] = v;
            }
            return shape;
#endif
        }

        // The loudest a looping clip gets anywhere.
        static readonly Dictionary<AudioClip,float> peaks = new Dictionary<AudioClip,float>();
        static float Peak(AudioClip clip)
        {
            if (clip == null) return 0;
            if (peaks.TryGetValue(clip,out float most)) return most;
            most = envelopes.TryGetValue(clip,out var shape) && shape != null ? 0 : 1;
            if (shape != null) foreach (float v in shape) most = Mathf.Max(most,v);
            peaks.Add(clip,most);
            return most;
        }

        float Roll()
        {
            dice ^= dice<<13; dice ^= dice>>17; dice ^= dice<<5;
            return (dice&0xffffff)/16777216f;
        }

        static string Report(Weapon weapon) => weapon switch
        {
            Weapon.Marksman => "Marksman", Weapon.Machinegun => "Machinegun", Weapon.Cannon => "Cannon",
            Weapon.Autocannon => "Autocannon", Weapon.Launcher => "Launcher", _ => "Rifle"
        };

        static float Strength(Weapon weapon) => weapon switch
        {
            Weapon.Marksman => .61f, Weapon.Machinegun => .44f, Weapon.Cannon => 1.2f,
            Weapon.Autocannon => .74f, Weapon.Launcher => .84f, _ => .4f
        };

        // The loops a vehicle runs, and how loud it is: a tank driving past the
        // middle of the view about as loud as the fire of a company fight there,
        // an idling truck well under it.
        static (string engine,string gear,float level) Machine(Role role) => role switch
        {
            Role.Tank => ("EngineTrack","Tracks",.16f),
            Role.IFV or Role.Mole => ("EngineTrack","Tracks",.13f),
            Role.Warden or Role.AFV => ("EngineTruck","Tyres",.1f),
            Role.Hauler or Role.Ambulance or Role.Workshop => ("EngineTruck","Tyres",.08f),
            _ => (null,null,0)
        };

        // Gain, side and distance of a sound at `at`. The ear sits above the
        // middle of the view, higher the further out the view is, and zoomed far
        // out the battle drops to a murmur under the map.
        static (float gain,float pan,float distance,float ground) Place(FieldCamera rig,Vector2 at)
        {
            var offset = at-rig.Focus;
            float ground = offset.magnitude, height = rig.Span*.9f;
            float distance = Mathf.Sqrt(ground*ground+height*height);
            float gain = Mathf.Clamp01(30/distance)*Mathf.Lerp(1,.5f,Mathf.InverseLerp(60,160,rig.Span));
            float pan = Mathf.Clamp(Vector2.Dot(offset,rig.Right)/Mathf.Max(18,rig.Span*.75f),-1,1)*.7f;
            return (gain,pan,distance,ground);
        }

        // Air takes the top off distant sound.
        static float Muffle(float distance) => 22000*Mathf.Pow(1500/22000f,Mathf.InverseLerp(30,230,distance));

        // `distant`: only the far take, from no particular side.
        void Hear(FieldCamera rig,Vector2 at,string sound,float strength,int lane = 0,
            float delay = 0,float approach = 0,float depart = 0,bool distant = false)
        {
            var (gain,pan,distance,ground) = Place(rig,at);
            if (gain*strength < .02f) return;
            if (distant) pan = 0;
            heard.Add(new Heard
            {
                Sound = sound, Distant = distant, Gain = gain*strength, Distance = distance, Ground = ground, At = at,
                ListenerGain=gain, CenterPan=pan,
                Lane = lane, Delay = delay+TravelDelay(ground), Pan = Mathf.Clamp(pan-approach,-.92f,.92f),
                EndPan = Mathf.Clamp(pan+depart,-.92f,.92f)
            });
        }

        // Project the ear onto the visible segment. A shot fired from outside
        // sight has no segment at all: no direction, delay or gain from its origin.
        void Fired(FieldCamera rig,in Shot shot,float speed)
        {
            var end = shot.Impact.Ground();
            var weapon = shot.Weapon;
            string report = shot.Sniper && weapon==Weapon.Marksman ? "Sniper" : Report(weapon);
            bool heavy = weapon is Weapon.Cannon or Weapon.Autocannon or Weapon.Launcher;
            Vector2 closest = end;
            float travel = 0, along = .75f;
            if (shot.Seen)
            {
                var start = (view != null ? view.LaunchPoint(shot) : shot.Muzzle).Ground();
                Hear(rig,start,report,Strength(weapon));
                var path = end-start;
                if (path.sqrMagnitude < 16) return;
                along = Mathf.Clamp01(Vector2.Dot(rig.Focus-start,path)/path.sqrMagnitude);
                if (along < .08f && weapon != Weapon.Launcher) return;
                closest = start+along*path;
                travel = Vector2.Dot(path,rig.Right)/Mathf.Max(13,rig.Span*.56f);
            }
            else Hear(rig,end,report,Strength(weapon)*.36f,delay:.18f,distant:true);

            float near = Mathf.InverseLerp(heavy ? 28 : shot.Sniper ? 21 : 14,2,Vector2.Distance(closest,rig.Focus))*
                         Mathf.InverseLerp(heavy ? 93 : 66,32,rig.Span);
            if (near <= 0) return;
            bool trail = weapon == Weapon.Launcher;
            float onset = trail ? .045f : heavy ? .038f : .023f;
            float delay = Mathf.Max(0,Mathf.Min(along,.78f)*FieldEffects.Flight(shot)/speed-onset);
            // Clip each side of the sweep independently: the sound doesn't
            // cross the ear if its visible path ends just short of it.
            Hear(rig,closest,trail ? "Trail" : heavy ? "Rush" : "Snap",
                near*(trail ? .55f : heavy ? .67f : shot.Sniper ? .87f : .57f),Pass,delay,
                Mathf.Clamp(travel*along,-.63f,.63f),Mathf.Clamp(travel*(1-along),-.87f,.87f));
        }

        void Landed(FieldCamera rig,in Shot shot,bool fast)
        {
            var end = shot.Impact.Ground();
            bool armor = shot.Strike == Strike.Armor, wall = shot.Strike == Strike.Wall;
            bool heavy = shot.Weapon is Weapon.Cannon or Weapon.Autocannon or Weapon.Launcher;
            if (heavy)
            {
                float size = shot.Weapon == Weapon.Cannon ? .97f : shot.Weapon == Weapon.Launcher ? .84f : .55f;
                Hear(rig,end,armor ? "Crush" : "Burst",size,Heavy);
                if (!wall) return;
            }
            else if (shot.Strike == Strike.Person) return;

            // Small details recede sooner than reports. Hard surfaces may
            // throw a short after-ring; its side is independent of the shooter.
            float detail = Mathf.InverseLerp(82,35,rig.Span)*Mathf.InverseLerp(64,14,Vector2.Distance(end,rig.Focus));
            if (detail <= 0) return;
            Hear(rig,end,armor ? "Plate" : wall ? "Chip" : "Thud",
                detail*(armor ? .47f : wall ? .38f : .29f),Landing,heavy ? .055f : 0);
            if (!heavy && (armor || wall) && Roll() < (armor ? .32f : .12f)*detail*(fast ? .5f : 1))
                Hear(rig,end,"Ricochet",.34f*detail,Landing,.017f,depart:Roll() < .5f ? -.63f : .63f);
        }

        // Called after the field is drawn. Speed is the actual simulation
        // multiplier, so the incoming clip keeps its real-time duration.
        public void Listen(FieldCamera rig,float speed,float fraction,IReadOnlyList<Vector3> burning)
        {
            bool fast = speed>1;
            // Delayed playback and the limiter must freeze together on pause.
            if (AudioListener.pause) return;
            float time = (float)(AudioSettings.dspTime-epoch);
            float dt = Mathf.Clamp(time-lastTime,0,.1f);
            lastTime = time;
            duckPass = Mathf.MoveTowards(duckPass,0,dt*3);
            seen.Clear();
            game.VisibleEnemies(fraction,seen);
            Measure(rig,dt);
            int now = game.Ticks;
            float tick=now+fraction;
            if (now < heardTo)
            {
                heardTo = now;
                landedTo=tick;
                for (int v=0;v<Voices;v++)
                {
                    voices[v].Stop();
                    endsAt[v]=0;
                    active[v]=default;
                }
            }
            if (speed!=lastSpeed) RetimeWarnings(time,tick,speed);
            heard.Clear();
            var shots = game.Shots;
            for (int i = shots.Count-1; i >= 0 && (tick>landedTo || now>heardTo); --i)
            {
                var shot = shots[i];
                if (shot.Tick+2 <= landedTo) break;
                if (shot.Tick > heardTo) Fired(rig,shot,speed);
                float lands=FieldEffects.LandingTick(shot);
                if (lands>landedTo && lands<=tick) Landed(rig,shot,fast);
            }
            landedTo=tick;
            foreach (var round in game.Grenades)
                if (round.Explosion > heardTo && round.Explosion <= now) Hear(rig,round.Landing.Ground(),"Grenade",1,Grenade);
            foreach (var round in game.Shells) Mortar(rig,round,now,speed,fraction);
            lastSpeed=speed;
            Collapses(rig);
            if (now>heardTo) VehicleLosses(rig,now);
            heardTo = now;
            if (heard.Count > 0)
            {
                heard.Sort(louder);
                int reports = 0, impacts = 0;
                foreach (var item in heard)
                {
                    if (item.Lane == Pass && time < nextPass || item.Sound == "Ricochet" && time < nextSkip) continue;
                    if (item.Lane == 0 && reports >= 3 || item.Lane == Landing && impacts >= 3) continue;
                    if (!Play(item,time,fast,rig.Span)) continue;
                    if (item.Lane == Pass)
                    {
                        nextPass = time+(fast ? .28f : .17f);
                        duckPass = Mathf.Max(duckPass,Mathf.Min(1,item.Gain*1.8f));
                    }
                    else if (item.Lane == Landing) ++impacts;
                    else if (item.Lane == 0) ++reports;
                    if (item.Sound == "Ricochet") nextSkip = time+.48f;
                }
            }
            Gather(rig,fraction,fast);
            Assign(time);
            Fire(rig,burning,dt);
            Radio();
            Limit(time,dt,rig);
        }

        // Our people strained around the middle of the view, and enemies in
        // sight there, make the fight louder. It hardens within a second and
        // eases off over a few.
        void Measure(FieldCamera rig,float dt)
        {
            float reach = Mathf.Max(30,rig.Span*.7f), strain = 0, contact = 0;
            var ours = game.Teams(1);
            for (int i = 0; i < ours.Count; ++i)
            {
                if (ours[i].Safe) continue;
                foreach (var p in ours[i].People)
                {
                    if (!p.Mobile || p.Strain <= 0) continue;
                    float d = Vector2.Distance(p.Position,rig.Focus);
                    if (d < reach) strain += p.Strain*(1-d/reach);
                }
            }
            for (int i = 0; i < seen.Count; ++i)
            {
                float d = Vector2.Distance(seen[i].Motion.Position,rig.Focus);
                if (d < reach) contact += 1-d/reach;
            }
            float target = Mathf.Max(Mathf.Clamp01(strain/3),.7f*Mathf.Clamp01(contact/4));
            intensity = Mathf.MoveTowards(intensity,target,dt*(target > intensity ? 1.5f : .25f));
        }

        bool Play(in Heard item,float time,bool fast,float span)
        {
            // A stable perspective for a whole volley. Roll off the close
            // take progressively before switching to the more reflective one.
            float perspective = item.Distant ? 1 : Mathf.Max(Mathf.InverseLerp(14,54,item.Ground),Mathf.InverseLerp(38,82,span));
            bool remote = far.TryGetValue(item.Sound,out var clips) && perspective >= .68f;
            if (!remote && !takes.TryGetValue(item.Sound,out clips)) return false;
            float delay = item.Delay;
            float start = time+delay;
            bool wreck=item.Lane>=WreckBoom;
            float gain = wreck ? item.Gain*Bus : item.Gain*Bus*Mathf.Lerp(Calm,1,intensity)*(fast ? .8f : 1)*
                (remote && item.Lane!=Blast ? .76f : 1);
            int end = EndOfLane(item.Lane);
            int slot = -1;
            float weakest = gain;
            for (int v = item.Lane; v < end; ++v)
            {
                if (item.Lane==Incoming && active[v].Explosion>game.Ticks) continue;
                if (time >= endsAt[v]) { slot = v; weakest = 0; continue; }
                if (!wreck && active[v].Sound == item.Sound && Mathf.Abs(start-startedAt[v]) < (fast ? .11f : .064f) &&
                    (active[v].At-item.At).sqrMagnitude < 64) return false;
                if (weakest == 0) continue;
                // Keep the attack intact and steal quiet tails first. Only
                // a much louder foreground event can replace a pending one.
                if (time >= startedAt[v] && time-startedAt[v] < .085f) continue;
                float left = level[v]*(time < startedAt[v] ? 1.6f : Mathf.Max(.06f,Ahead(v,time)));
                if (left < weakest) { weakest = left; slot = v; }
            }
            if (slot < 0) return false;
            // Reports that start together add their peaks: share the headroom.
            int together = 1;
            for (int v = 0; v < Voices; ++v)
                if (v != slot && Mathf.Abs(start-startedAt[v]) < .05f && time < endsAt[v]) ++together;
            var voice = voices[slot];
            int take = (int)(Roll()*clips.Length);
            if (clips.Length > 1 && lastTake.TryGetValue(clips,out int last) && take == last)
                take = (take+1+(int)(Roll()*(clips.Length-1)))%clips.Length;
            lastTake[clips] = take;
            var clip = clips[take];
            voice.Stop();
            voice.clip = clip;
            voice.pitch = item.Lane == Incoming ? clip.length/IncomingSeconds :
                item.Lane==WreckBoom ? .72f+.06f*Roll() : .94f+Roll()*.12f;
            voice.panStereo = item.Pan;
            if (item.Offset>0) voice.time=item.Offset*voice.pitch;
            if (air[slot]) air[slot].cutoffFrequency = Mathf.Min(Muffle(item.Distance),Mathf.Lerp(19500,3100,Mathf.Clamp01(perspective*1.4f)));
            // The limiter still sees every peak. Don't additionally bury
            // an impact under the number of simultaneous rifle reports.
            initialLevel[slot]=level[slot] = gain*(.9f+Roll()*.1f)/Mathf.Sqrt(item.Lane>=Heavy ? 1 : together);
            voice.volume = level[slot]*bus*CombatVolume;
            if (delay > 0) voice.PlayDelayed(delay);
            else voice.Play();
            startedAt[slot] = start-item.Offset;
            endsAt[slot] = startedAt[slot]+clip.length/voice.pitch;
            active[slot]=item;
            envelopes.TryGetValue(clip,out shapes[slot]);
            return true;
        }

        static float TravelDelay(float ground) => Mathf.Min(.6f,Mathf.Max(0,ground-25)/343);

        internal static int WarningTicks(float speed) => Mathf.RoundToInt(IncomingSeconds*speed/Skirmish.Step);

        // Keep the delay of the sound already playing. Let a camera cut
        // change the perspective, but not turn a close rush into silence.
        internal static (float gain,float delay) BlastMix(float currentGain,float ground,float warningGain,float warningGround)
            => (Mathf.Max(currentGain,warningGain*.85f),TravelDelay(warningGain>0 ? warningGround : ground));

        internal static (float cursor,float pitch) RushTiming(float length,float cursor,float remaining)
        {
            // Skip the quiet lead-in rather than pitching past Unity's limit.
            float pitch=Mathf.Clamp((length-cursor)/remaining,.05f,3);
            return (Mathf.Max(cursor,length-remaining*pitch),pitch);
        }

        void RetimeWarnings(float time,float tick,float speed)
        {
            for (int i=Incoming;i<Blast;i++)
            {
                var cue=active[i];
                if (cue.Explosion==0 || time>=endsAt[i]) continue;
                var voice=voices[i];
                // startedAt includes skipped audio. A delayed voice cannot
                // advance past its seek point before playback actually starts.
                float start=Mathf.Max(time,startedAt[i]+cue.Offset);
                float remaining=time+cue.Delay+(cue.Explosion-tick)*Skirmish.Step/speed-start;
                if (remaining<=0)
                {
                    voice.Stop();
                    endsAt[i]=time;
                    continue;
                }
                float cursor=(start-startedAt[i])*voice.pitch;
                var timing=RushTiming(voice.clip.length,cursor,remaining);
                if (timing.cursor>cursor+.001f) voice.time=timing.cursor;
                voice.pitch=timing.pitch;
                active[i].Offset=timing.cursor/voice.pitch;
                startedAt[i]=start-active[i].Offset;
                endsAt[i]=start+remaining;
            }
        }

        void Mortar(FieldCamera rig,in Shell round,int now,float speed,float fraction)
        {
            if (round.Tick > heardTo && round.Tick <= now)
                Hear(rig,round.Muzzle.Ground(),"MortarLaunch",round.Launch ? .78f : .34f,delay:round.Launch ? 0 : .2f,distant:!round.Launch);
            var at = round.Landing.Ground();
            int warn = round.Explosion-WarningTicks(speed);
            bool incoming=warn<=now && now<round.Explosion &&
                (warn>heardTo || speed>lastSpeed && round.Explosion-WarningTicks(lastSpeed)>heardTo);
            bool hit=round.Explosion>heardTo && round.Explosion<=now;
            if (!incoming && !hit) return;
            var (gain,pan,distance,ground)=Place(rig,at);
            float listenerGain=gain;
            gain*=incoming ? .9f : 1.2f;
            Heard prior=default;
            for (int i=Incoming;i<Blast;i++)
            {
                ref var cue=ref active[i];
                if (cue.Explosion!=round.Explosion || cue.At!=at) continue;
                if (incoming) return;
                prior=cue;
                cue.Explosion=0;
                break;
            }
            if (gain<.02f && prior.Gain==0) return;
            float delay;
            if (hit) (gain,delay)=BlastMix(gain,ground,prior.Gain,prior.Ground);
            else delay=TravelDelay(ground);
            heard.Add(new Heard
            {
                Sound=incoming ? "MortarIncoming" : "MortarBlast", Lane=incoming ? Incoming : Blast,
                At=at, Explosion=round.Explosion, Gain=gain, Ground=ground, Distance=distance,
                Pan=pan, EndPan=pan, CenterPan=pan, ListenerGain=listenerGain, Delay=delay,
                Offset=incoming ? Mathf.Min(IncomingSeconds-.01f,(now-warn+fraction)*Skirmish.Step/speed) : 0
            });
        }

        internal static bool NewLoss(bool dead,int damageTick,int heardThrough,int now) =>
            dead && damageTick>=0 && damageTick>heardThrough && damageTick<=now;

        // Use the simulation clock, not creation of a visible rig. A pan can
        // change the mix of a tail but never start a second explosion.
        void VehicleLosses(FieldCamera rig,int now)
        {
            foreach (var wreck in game.WitnessedWrecks)
                if (NewLoss(true,wreck.Motion.DamageTick,heardTo,now)) Detonate(rig,wreck.Motion.Position);
            foreach (var team in game.Teams(1))
            {
                if (team.Stats.Travel!=Travel.Wheel || team.Safe || team.Isolated) continue;
                var p=team.Leader;
                if (NewLoss(p.Health==Condition.Dead,p.DamageTick,heardTo,now)) Detonate(rig,p.Position);
            }
            foreach (var site in game.Sites)
                if (site.Run is { Wrecked:true } run && NewLoss(true,run.DamageTick,heardTo,now))
                    Detonate(rig,run.Position);
        }

        void Detonate(FieldCamera rig,Vector2 at)
        {
            var (gain,pan,distance,ground)=Place(rig,at);
            // Keep on-screen losses audible even at district zoom. Low boom
            // first, then the shell of the vehicle tearing apart. Both pass
            // through the normal combat slider, listener tracking and limiter.
            var screen=rig.Lens.WorldToViewportPoint(at.World(game.Map.Elevation(at)));
            if (screen.z>0 && screen.x>=0 && screen.x<=1 && screen.y>=0 && screen.y<=1)
                gain=Mathf.Max(.48f,gain);
            if (gain<.06f) return;
            var cue=new Heard { Sound="MortarBlast", Lane=WreckBoom, At=at, Gain=gain*1.85f,
                ListenerGain=gain, CenterPan=pan, Pan=pan, EndPan=pan, Distance=distance, Ground=ground };
            heard.Add(cue);
            cue.Sound="Crush";
            cue.Lane=WreckMetal;
            cue.Gain=gain*.95f;
            cue.Delay=.046f;
            heard.Add(cue);
        }

        // A building coming down is heard like a blast.
        void Collapses(FieldCamera rig)
        {
            var all = game.Structures;
            if (fallen.Length < all.Count) System.Array.Resize(ref fallen,all.Count+16);
            for (int i = 0; i < all.Count; ++i)
            {
                bool down = all[i].Collapsed;
                if (down == fallen[i]) continue;
                fallen[i] = down;
                // Ruins from before the battle are not news.
                if (down && primed) Hear(rig,all[i].Center,"Collapse",1,Collapse);
            }
            primed = true;
        }

        // Our vehicles and the enemy's in sight, loudest first.
        void Gather(FieldCamera rig,float fraction,bool fast)
        {
            rumbleCount = 0;
            // Zoomed out to the district the engines fall silent; at 4x, under
            // heavy fighting and while rounds fly near the middle of the view
            // they sink under the fire.
            float reach = Mathf.Max(30,rig.Span*.7f);
            int near = 0;
            var shots = game.Shots;
            for (int i = 0; i < shots.Count && near < 4; ++i)
                if ((shots[i].Seen && (shots[i].Muzzle.Ground()-rig.Focus).sqrMagnitude < reach*reach) ||
                    (shots[i].Impact.Ground()-rig.Focus).sqrMagnitude < reach*reach) ++near;
            float fighting = Mathf.Max(Mathf.Max(intensity,duckPass),near/4f)*CombatVolume;
            float duck = quiet = Mathf.InverseLerp(150,75,rig.Span)*(fast ? .6f : 1)*Mathf.Lerp(1,.35f,fighting);
            if (duck <= 0 || EffectsVolume <= 0 || Ear is { Silent:true } || Ear is { Cut:true })
            {
                foreach (var bed in beds)
                {
                    bed.Next = int.MinValue;
                    Stop(bed);
                }
                return;
            }
            var groups = game.Groups;
            for (int i = 0; i < groups.Count; ++i)
            {
                var g = groups[i];
                if (g.ReportedAt < 0 || g.Safe || g.Stats.Human || g.People == null || g.People.Length == 0) continue;
                var pose = game.FriendlyMotion(g,0,fraction);
                if (!pose.Dead && !pose.Recovered) Add(rig,g.Id,g.Role,pose,duck);
            }
            for (int i = 0; i < seen.Count; ++i)
                if (!Profile.Roster[(int)seen[i].Role].Human && !seen[i].Motion.Dead)
                    Add(rig,-1-seen[i].Key,seen[i].Role,seen[i].Motion,duck);

            // The visible delivery and our depot trucks aren't roster groups.
            // Use the same interpolated movement and offline hold as FieldView.
            bool offline = game.Sites[0].Lost;
            var arrival = game.Inbound;
            if (arrival.Visible)
            {
                var at = offline ? arrival.Position : Vector2.Lerp(arrival.Previous,arrival.Position,fraction);
                Add(rig,int.MaxValue,Role.Hauler,new Motion(at,arrival.Direction,arrival.Speed,arrival.State,arrival.Loaded,idle:offline),duck);
            }
            for (int i = 0; i < game.Sites.Count; ++i)
            {
                var site = game.Sites[i];
                var run = site.Run;
                if (site.Lost || run == null || run.Wrecked) continue;
                var at = offline ? run.Position : Vector2.Lerp(run.Previous,run.Position,fraction);
                Add(rig,int.MaxValue-1-i,Role.Hauler,new Motion(at,run.Facing,run.Speed,run.State,run.Loaded,idle:offline || run.Idle),duck);
            }

            // Trace at most two candidates per bed, then re-rank the prefix
            // in place so a screened engine can yield to one on the open road.
            if (Ear == null) return;
            int count = rumbleCount;
            rumbleCount = 0;
            for (int i = 0; i < count; ++i)
            {
                var r = rumbles[i];
                var path = Ear.Trace(r.Point.World(game.Map.Natural(r.Point)+1.1f));
                r.Gain *= path.Gain;
                r.Pan = path.Pan;
                r.Cutoff = path.Cutoff;
                if (r.Gain >= .004f) Rank(r);
            }
        }

        void Add(FieldCamera rig,int key,Role role,in Motion pose,float duck)
        {
            var machine = Machine(role);
            if (machine.engine == null) return;
            var (gain,pan,distance,ground) = Place(rig,pose.Position);
            // Place has a 30 m plateau. Resolve the near field too when
            // following a vehicle, without raising its existing bus level.
            float range = Mathf.Max(12,rig.Span*.8f);
            gain *= machine.level*duck/Mathf.Sqrt(1+ground*ground/(range*range));
            if (gain < .004f) return;
            float load = Mathf.Clamp01(pose.Speed/Mathf.Max(.5f,Profile.Roster[(int)role].Speed)+Mathf.Abs(pose.Turn)*.2f);
            Rank(new Rumble
            {
                Key = key, Role = role, Gain = gain, Pan = pan, Distance = distance, Load = load, Point = pose.Position, Cutoff = 22000,
                Digging = role == Role.Mole && pose.Pose == Duty.Working,
                Watching = Profile.Armored(role) && pose.Alert && !pose.Firing && pose.Speed < .3f
            });
        }

        void Rank(in Rumble item)
        {
            if (rumbleCount == rumbles.Length && item.Gain <= rumbles[^1].Gain) return;
            int i = Mathf.Min(rumbleCount,rumbles.Length-1);
            while (i > 0 && rumbles[i-1].Gain < item.Gain)
            {
                rumbles[i] = rumbles[i-1];
                --i;
            }
            rumbles[i] = item;
            if (rumbleCount < rumbles.Length) ++rumbleCount;
        }

        static void Stop(Bed bed)
        {
            if (bed.Key == int.MinValue) return;
            bed.Engine.Stop(); bed.Gear.Stop(); bed.Work.Stop();
            bed.Key = int.MinValue;
            bed.Level = bed.Target = 0;
            bed.Now = default;
        }

        // Keep each bed on its vehicle while that stays among the loudest; a
        // bed whose vehicle drops out fades, then takes the next one.
        void Assign(float time)
        {
            int count = Mathf.Min(Beds,rumbleCount);
            foreach (var bed in beds)
            {
                bed.Target = 0;
                for (int i = 0; i < count; ++i)
                    if (rumbles[i].Key == bed.Key) { bed.Now = rumbles[i]; bed.Target = rumbles[i].Gain; break; }
                // Don't fade a last-known engine through a loss of sight.
                if (bed.Key < 0 && bed.Key != int.MinValue && bed.Target == 0 &&
                    (view == null || !view.InSight.Contains(-1-bed.Key))) Stop(bed);
                // If the current engine came back before fading out, release
                // its queued replacement for another bed this frame.
                if (bed.Target > 0) bed.Next = int.MinValue;
                if (bed.Next != int.MinValue)
                {
                    bool wanted = false;
                    for (int i = 0; i < count; ++i)
                        if (rumbles[i].Key == bed.Next) { bed.Coming = rumbles[i]; wanted = true; break; }
                    if (!wanted) bed.Next = int.MinValue;
                }
            }
            for (int i = 0; i < count; ++i)
            {
                int key = rumbles[i].Key;
                bool held = false;
                foreach (var bed in beds) held |= bed.Key == key || bed.Next == key;
                if (held) continue;
                foreach (var bed in beds)
                    if (bed.Target == 0 && bed.Next == int.MinValue) { bed.Next = key; bed.Coming = rumbles[i]; break; }
            }
            foreach (var bed in beds)
            {
                if (bed.Next == int.MinValue || bed.Level > .002f) continue;
                Switch(bed,time);
            }
        }

        void Switch(Bed bed,float time)
        {
            var machine = Machine(bed.Coming.Role);
            bed.Key = bed.Next;
            bed.Next = int.MinValue;
            bed.Now = bed.Coming;
            bed.Target = bed.Now.Gain;
            bed.Throttle = bed.Now.Load;
            bed.WorkLevel = 0;
            bed.TurretFrom = time+1+Roll()*3;
            Start(bed.Engine,Clip(machine.engine));
            Start(bed.Gear,Clip(machine.gear));
            Start(bed.Work,bed.Now.Role == Role.Mole ? Clip("Hydraulic") : Profile.Armored(bed.Now.Role) ? Clip("Turret") : null);
        }

        // Loops start at a random point so two of the same never phase.
        void Start(AudioSource loop,AudioClip clip)
        {
            loop.Stop();
            loop.clip = clip;
            loop.volume = 0;
            if (clip == null) return;
            loop.time = Roll()*clip.length*.95f;
            loop.Play();
        }

        // The nearest burning wreck in earshot crackles.
        void Fire(FieldCamera rig,IReadOnlyList<Vector3> burning,float dt)
        {
            float target = 0;
            if (fire.clip != null && burning != null)
                for (int i = 0; i < burning.Count; ++i)
                {
                    var (gain,pan,distance,_) = Place(rig,burning[i].Ground());
                    // A crackle under the fight, never over it.
                    if (gain*.08f*quiet <= target) continue;
                    target = gain*.08f*quiet;
                    fire.panStereo = pan;
                    if (fireAir) fireAir.cutoffFrequency = Muffle(distance);
                }
            fireLevel = Mathf.MoveTowards(fireLevel,target,dt*.8f);
            if (fireLevel > .002f && !fire.isPlaying && fire.clip != null) { fire.time = Roll()*fire.clip.length*.95f; fire.Play(); }
            else if (fireLevel <= .002f && fire.isPlaying) fire.Stop();
        }

        // A squelch for each new line on the radio log: orders going out,
        // answers and reports coming in. Lines from before the battle are not.
        void Radio()
        {
            var log = game.Headquarters.Log;
            bool fresh = radioPrimed;
            radioPrimed = true;
            if (log.Count == 0) return;
            var top = log[0];
            if (top.At == radioAt && ReferenceEquals(top.Text,radioText)) return;
            radioAt = top.At;
            radioText = top.Text;
            var clips = takes.TryGetValue("Radio",out var found) ? found : null;
            // Coalesce rapid log entries into one squelch, not a series of
            // attacks that repeatedly truncate the same clip.
            if (!fresh || clips == null || clips.Length == 0 || radio.isPlaying) return;
            radio.clip = clips[Mathf.Min(clips.Length-1,(int)(Roll()*clips.Length))];
            radio.pitch = .97f+Roll()*.06f;
            radio.volume = (top.Urgent ? .2f : .14f)*EffectsVolume;
            radio.Play();
        }

        internal static float ListenerScale(float gain,float original,bool protectedCue) =>
            Mathf.Clamp(gain/Mathf.Max(.001f,original),protectedCue ? .8f : 0,1);

        void FollowListener(FieldCamera rig,int v,float time,float dt)
        {
            ref var sound=ref active[v];
            var (gain,pan,_,_)=Place(rig,sound.At);
            // Never amplify an old distant tail into a new foreground event.
            float target=initialLevel[v]*ListenerScale(gain,sound.ListenerGain,v>=Heavy);
            level[v]=Mathf.MoveTowards(level[v],target,initialLevel[v]*dt*10);
            if (sound.Distant) return;
            var voice=voices[v];
            if (sound.Pan!=sound.EndPan)
            {
                float duration=sound.Sound=="Snap" ? .077f : sound.Sound=="Ricochet" ? .19f : .119f;
                float progress=(time-startedAt[v])*voice.pitch/duration;
                pan+=Mathf.SmoothStep(sound.Pan,sound.EndPan,progress)-sound.CenterPan;
            }
            pan=Mathf.Clamp(pan,-.92f,.92f);
            float old=voice.panStereo;
            if (old!=pan) voice.panStereo=Mathf.MoveTowards(old,pan,dt*20);
        }

        // The bus ceiling: add up how loud each voice and each bed gets over
        // the next 60 ms and turn the whole bus down at once if that would pass
        // -6 dBFS, letting it back up over a third of a second.
        void Limit(float time,float dt,FieldCamera rig)
        {
            float peak = 0;
            for (int v = 0; v < Voices; ++v)
            {
                if (time>=endsAt[v]) continue;
                FollowListener(rig,v,time,dt);
                peak += level[v]*Ahead(v,time)*CombatVolume;
            }
            foreach (var bed in beds)
            {
                bed.Level = Mathf.MoveTowards(bed.Level,bed.Target,dt*(bed.Target > bed.Level ? 1.2f : 2.5f));
                // Engines spool up and down over about a second.
                bed.Throttle = Mathf.MoveTowards(bed.Throttle,bed.Now.Load,dt*.9f);
                // A turret tracking a target traverses for a moment every few seconds.
                if (bed.Now.Watching && time >= bed.TurretFrom)
                {
                    bed.TurretUntil = time+.5f+Roll()*.7f;
                    bed.TurretFrom = bed.TurretUntil+2.5f+Roll()*4;
                }
                float work = bed.Now.Digging ? .7f : bed.Now.Watching && time < bed.TurretUntil ? .25f : 0;
                bed.WorkLevel = Mathf.MoveTowards(bed.WorkLevel,work,dt*2);
                peak += bed.Level*((.3f+.7f*bed.Throttle)*Peak(bed.Engine.clip)+bed.Throttle*Peak(bed.Gear.clip)+
                    bed.WorkLevel*Peak(bed.Work.clip))*EffectsVolume;
            }
            peak += fireLevel*Peak(fire.clip)*EffectsVolume;
            float target = peak > Ceiling ? Ceiling/peak : 1;
            bus = target < bus ? target : Mathf.MoveTowards(bus,target,dt*3);
            for (int v = 0; v < Voices; ++v)
            {
                if (time >= endsAt[v]) continue;
                voices[v].volume = level[v]*bus*CombatVolume;
            }
            foreach (var bed in beds)
            {
                if (bed.Key == int.MinValue) continue;
                float lift = bed.Level*bus*EffectsVolume;
                // An idling engine is a murmur; under load it comes up.
                bed.Engine.volume = lift*(.3f+.7f*bed.Throttle);
                bed.Engine.pitch = bed.Now.Role == Role.Tank ? Mathf.Lerp(.84f,1.14f,bed.Throttle) : Mathf.Lerp(.72f,1.32f,bed.Throttle);
                bed.Gear.volume = lift*bed.Throttle;
                bed.Gear.pitch = Mathf.Lerp(.55f,1.25f,bed.Throttle);
                bed.Work.volume = lift*bed.WorkLevel;
                bed.Engine.panStereo = bed.Gear.panStereo = bed.Work.panStereo = bed.Now.Pan;
                if (bed.Air) bed.Air.cutoffFrequency = Mathf.Min(Muffle(bed.Now.Distance),bed.Now.Cutoff);
                if (bed.Level <= .002f && bed.Target == 0 && bed.Engine.isPlaying && bed.Next == int.MinValue)
                    Stop(bed);
            }
            fire.volume = fireLevel*bus*EffectsVolume;
        }

        float Ahead(int v,float time)
        {
            var shape = shapes[v];
            if (shape == null) return 1;
            float pitch = voices[v].pitch;
            // Include the preceding buffer too: Play() starts at the next
            // audio boundary, not necessarily at this frame's timestamp.
            int from = Mathf.Max(0,(int)((time-.03f-startedAt[v])*pitch/Block));
            int to = Mathf.Min(shape.Length-1,(int)((time+.06f-startedAt[v])*pitch/Block));
            float most = 0;
            for (int b = from; b <= to; ++b) most = Mathf.Max(most,shape[b]);
            return most;
        }
    }
}
