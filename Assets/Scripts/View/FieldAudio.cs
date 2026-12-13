using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What the camera hears: the report of every shot and grenade the field
    // draws, and rounds from out of sight cracking past our people. It reads the
    // same records as the tracers and dust, so a sound never tells more than the
    // picture: an unseen rifle is heard only where its rounds land, and its
    // report comes from no particular side. Loudness and side follow the view:
    // near the middle of the screen and zoomed in is loud, the far side of the
    // district a murmur. Sounds are made by Art/sounds.py.
    //
    // A firefight should be heard, not endured. Every combat sound shares ten
    // voices on one bus that sits well under the ambience and the interface,
    // with a -6 dBFS ceiling. Only fire close to the middle of a close view
    // keeps the crack of the muzzle; further off it is the dull far take,
    // filtered and late, as air and distance make it. A squad's burst is one
    // voice that each round restarts, not a stack of full reports and tails.
    // The fire swells as the fighting around the middle of the view hardens:
    // our people pinned or shot at there, enemies in sight close by.
    //
    // Engines, tracks and rotors are a bed under all of it, not a solo: the
    // three loudest vehicles in earshot each get a set of loops whose pitch and
    // level follow their speed, faded in and out as they come and go, and
    // quieter zoomed out, at 4x and under heavy fighting. Buildings that fall
    // rumble, wrecks crackle, and each line on the radio gets a squelch.
    public sealed class FieldAudio
    {
        const int Voices = 10, PerFrame = 4, Beds = 3;
        // The bus level at the height of a fight, the peak ceiling (-6 dBFS)
        // and the envelope step. A quiet stretch sits 4 dB under the bus.
        const float Bus = .36f, Calm = .62f, Ceiling = .5f, Block = .01f;
        // Levels the player chose, 0 to 1: weapons and blasts, and machines,
        // fires and the radio. The settings screen puts "Combat volume" and
        // "Effects volume" sliders next to master volume and writes them here.
        public static float CombatVolume = 1, EffectsVolume = 1;
        readonly Skirmish game;
        readonly GameObject host;
        readonly AudioSource[] voices = new AudioSource[Voices];
        readonly AudioLowPassFilter[] air = new AudioLowPassFilter[Voices];
        readonly float[] startedAt = new float[Voices], endsAt = new float[Voices], level = new float[Voices];
        readonly float[][] shapes = new float[Voices][];
        readonly Vector2[] origin = new Vector2[Voices];
        readonly string[] playing = new string[Voices];
        readonly Bed[] beds = new Bed[Beds];
        readonly AudioSource radio, fire;
        readonly AudioLowPassFilter fireAir;
        // Takes of each sound by name, and the far takes of those that have them.
        readonly Dictionary<string,AudioClip[]> takes = new Dictionary<string,AudioClip[]>(), far = new Dictionary<string,AudioClip[]>();
        // Each clip's peak every 10 ms, for the ceiling. Clips outlive a battle.
        static readonly Dictionary<AudioClip,float[]> envelopes = new Dictionary<AudioClip,float[]>();
        static float[] samples;
        readonly List<Heard> heard = new List<Heard>(64);
        static readonly System.Comparison<Heard> louder = (a,b) => b.Gain.CompareTo(a.Gain);
        readonly List<Rumble> rumbles = new List<Rumble>(64);
        static readonly System.Comparison<Rumble> nearer = (a,b) => b.Gain.CompareTo(a.Gain);
        readonly List<VisibleEnemy> seen = new List<VisibleEnemy>(64);
        bool[] fallen = new bool[64];
        uint dice = 0x9e3779b9;
        int heardTo, radioAt = -1;
        string radioText;
        bool primed, radioPrimed;
        float bus = 1, lastTime, intensity, fireLevel, quiet = 1;

        // How hard the fighting is around the middle of the view, 0 to 1.
        public float Intensity => intensity;

        struct Heard
        {
            public string Sound;
            public bool Distant;
            public float Gain, Pan, Distance, Ground;
            public Vector2 At;
        }

        // A vehicle in earshot this frame.
        struct Rumble
        {
            public int Key;
            public Role Role;
            public float Gain, Pan, Distance, Load;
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
            for (int i = 0; i < Voices; ++i) voices[i] = Voice(out air[i]);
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
            heardTo = game.Ticks;
        }

        // Each voice has its own filter, so it needs its own object.
        AudioSource Voice(out AudioLowPassFilter filter)
        {
            var holder = new GameObject("Voice");
            holder.transform.SetParent(host.transform,false);
            var voice = holder.AddComponent<AudioSource>();
            Settle(voice,false);
            filter = holder.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = 22000;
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
            Weapon.Marksman => .75f, Weapon.Machinegun => .58f, Weapon.Cannon => 1.15f,
            Weapon.Autocannon => .8f, Weapon.Launcher => .48f, _ => .52f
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
            Role.Kestrel => ("Rotor",null,.15f),
            Role.Kite => ("Drone",null,.05f),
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
        void Hear(FieldCamera rig,Vector2 at,string sound,float strength,bool distant = false)
        {
            var (gain,pan,distance,ground) = Place(rig,at);
            gain *= strength;
            if (gain < .02f) return;
            heard.Add(new Heard { Sound = sound, Distant = distant, Gain = gain, Pan = distant ? 0 : pan, Distance = distance, Ground = ground, At = at });
        }

        // Called once a frame after the field is drawn. `fast`: the game runs
        // at 4x. `burning`: wrecks on fire.
        public void Listen(FieldCamera rig,bool fast,float fraction,IReadOnlyList<Vector3> burning)
        {
            float time = Time.unscaledTime;
            float dt = Mathf.Clamp(time-lastTime,0,.1f);
            lastTime = time;
            seen.Clear();
            game.VisibleEnemies(fraction,seen);
            Measure(rig,dt);
            int now = game.Ticks;
            if (now < heardTo) heardTo = now;
            heard.Clear();
            var shots = game.Shots;
            for (int i = 0; i < shots.Count; ++i)
            {
                var shot = shots[i];
                if (shot.Tick <= heardTo) continue;
                if (shot.Seen)
                {
                    Hear(rig,shot.Muzzle.Ground(),Report(shot.Weapon),Strength(shot.Weapon));
                    continue;
                }
                // Fired from out of sight: the crack of the round going by, and
                // the report from somewhere out there.
                Hear(rig,shot.Impact.Ground(),"Snap",.5f);
                if (!shot.Hit) Hear(rig,shot.Impact.Ground(),"Thud",.22f);
                Hear(rig,shot.Impact.Ground(),Report(shot.Weapon),Strength(shot.Weapon)*.42f,true);
            }
            foreach (var round in game.Grenades)
                if (round.Explosion > heardTo && round.Explosion <= now) Hear(rig,round.Landing.Ground(),"Grenade",1);
            Collapses(rig);
            heardTo = now;
            if (heard.Count > 0)
            {
                heard.Sort(louder);
                for (int i = 0; i < heard.Count && i < PerFrame; ++i) Play(heard[i],time,fast,rig.Span);
            }
            Gather(rig,fraction,fast);
            Assign(time);
            Fire(rig,burning,dt);
            Radio();
            Limit(time,dt);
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

        void Play(in Heard item,float time,bool fast,float span)
        {
            // The muzzle's crack only close to the middle of a close view.
            float crack = item.Distant ? 0 : Mathf.InverseLerp(26,10,item.Ground)*Mathf.InverseLerp(70,40,span);
            bool remote = far.TryGetValue(item.Sound,out var clips) && Roll() >= crack;
            if (!remote && !takes.TryGetValue(item.Sound,out clips)) return;
            // Sound takes time to arrive: fire 200 m off is seen before it is heard.
            float delay = Mathf.Min(.6f,Mathf.Max(0,item.Ground-25)/343);
            float start = time+delay;
            float gain = item.Gain*Bus*Mathf.Lerp(Calm,1,intensity)*(fast ? .8f : 1)*(.84f+Roll()*.16f);
            int slot = -1;
            // A squad's burst close by: each round restarts the squad's voice
            // rather than stacking another full report and tail. Distant fire
            // is quiet and late already, and a voice still on its way is left be.
            if (delay == 0)
                for (int v = 0; v < Voices; ++v)
                    if (playing[v] == item.Sound && time >= startedAt[v] && time < endsAt[v] && time-startedAt[v] < .6f &&
                        (origin[v]-item.At).sqrMagnitude < 64)
                    {
                        if (time-startedAt[v] < .06f) return;
                        slot = v;
                        break;
                    }
            if (slot < 0)
            {
                float weakest = gain;
                for (int v = 0; v < Voices; ++v)
                {
                    if (time >= endsAt[v]) { slot = v; break; }
                    // Steal the voice whose sound is quietest by now.
                    float left = level[v]*Mathf.Clamp01((endsAt[v]-time)/Mathf.Max(.01f,voices[v].clip ? voices[v].clip.length : 1));
                    if (left < weakest) { weakest = left; slot = v; }
                }
            }
            if (slot < 0) return;
            // Reports that start together add their peaks: share the headroom.
            int together = 1;
            for (int v = 0; v < Voices; ++v)
                if (v != slot && Mathf.Abs(start-startedAt[v]) < .05f && time < endsAt[v]) ++together;
            var voice = voices[slot];
            var clip = clips[Mathf.Min(clips.Length-1,(int)(Roll()*clips.Length))];
            voice.Stop();
            voice.clip = clip;
            voice.pitch = .94f+Roll()*.12f;
            voice.panStereo = item.Pan;
            air[slot].cutoffFrequency = Muffle(item.Distance);
            level[slot] = gain/Mathf.Sqrt(together);
            voice.volume = level[slot]*bus*CombatVolume;
            if (delay > 0) voice.PlayDelayed(delay);
            else voice.Play();
            startedAt[slot] = start;
            endsAt[slot] = start+clip.length/voice.pitch;
            playing[slot] = item.Sound;
            origin[slot] = item.At;
            envelopes.TryGetValue(clip,out shapes[slot]);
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
                if (down && primed) Hear(rig,all[i].Center,"Collapse",1);
            }
            primed = true;
        }

        // Our vehicles and the enemy's in sight, loudest first.
        void Gather(FieldCamera rig,float fraction,bool fast)
        {
            rumbles.Clear();
            // Zoomed out to the district the engines fall silent; at 4x, under
            // heavy fighting and while rounds fly near the middle of the view
            // they sink under the fire.
            float reach = Mathf.Max(30,rig.Span*.7f);
            int near = 0;
            var shots = game.Shots;
            for (int i = 0; i < shots.Count; ++i)
                if ((shots[i].Muzzle.Ground()-rig.Focus).sqrMagnitude < reach*reach || (shots[i].Impact.Ground()-rig.Focus).sqrMagnitude < reach*reach) ++near;
            float fighting = Mathf.Max(intensity,Mathf.Clamp01(near/4f));
            float duck = quiet = Mathf.InverseLerp(150,75,rig.Span)*(fast ? .6f : 1)*Mathf.Lerp(1,.35f,fighting);
            if (duck <= 0) return;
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
            rumbles.Sort(nearer);
        }

        void Add(FieldCamera rig,int key,Role role,in Motion pose,float duck)
        {
            var machine = Machine(role);
            if (machine.engine == null) return;
            var (gain,pan,distance,_) = Place(rig,pose.Position);
            gain *= machine.level*duck;
            if (gain < .004f) return;
            float load = Mathf.Clamp01(pose.Speed/Mathf.Max(.5f,Profile.Roster[(int)role].Speed)+Mathf.Abs(pose.Turn)*.2f);
            rumbles.Add(new Rumble
            {
                Key = key, Role = role, Gain = gain, Pan = pan, Distance = distance, Load = load,
                Digging = role == Role.Mole && pose.Pose == Duty.Working,
                Watching = Profile.Armored(role) && pose.Alert && !pose.Firing && pose.Speed < .3f
            });
        }

        // Keep each bed on its vehicle while that stays among the loudest; a
        // bed whose vehicle drops out fades, then takes the next one.
        void Assign(float time)
        {
            int count = Mathf.Min(Beds,rumbles.Count);
            foreach (var bed in beds)
            {
                bed.Target = 0;
                for (int i = 0; i < count; ++i)
                    if (rumbles[i].Key == bed.Key) { bed.Now = rumbles[i]; bed.Target = rumbles[i].Gain; break; }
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
            Start(bed.Gear,machine.gear != null ? Clip(machine.gear) : null);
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
                    fireAir.cutoffFrequency = Muffle(distance);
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
            if (!fresh || clips == null || clips.Length == 0) return;
            radio.Stop();
            radio.clip = clips[Mathf.Min(clips.Length-1,(int)(Roll()*clips.Length))];
            radio.pitch = .97f+Roll()*.06f;
            radio.volume = (top.Urgent ? .2f : .14f)*EffectsVolume;
            radio.Play();
        }

        // The bus ceiling: add up how loud each voice and each bed gets over
        // the next 60 ms and turn the whole bus down at once if that would pass
        // -6 dBFS, letting it back up over a third of a second.
        void Limit(float time,float dt)
        {
            float peak = 0;
            for (int v = 0; v < Voices; ++v)
                if (time < endsAt[v]) peak += level[v]*Ahead(v,time)*CombatVolume;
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
                if (time < endsAt[v]) voices[v].volume = level[v]*bus*CombatVolume;
            foreach (var bed in beds)
            {
                float lift = bed.Level*bus*EffectsVolume;
                // An idling engine is a murmur; under load it comes up.
                bed.Engine.volume = lift*(.3f+.7f*bed.Throttle);
                bed.Engine.pitch = Mathf.Lerp(.72f,1.32f,bed.Throttle);
                bed.Gear.volume = lift*bed.Throttle;
                bed.Gear.pitch = Mathf.Lerp(.55f,1.25f,bed.Throttle);
                bed.Work.volume = lift*bed.WorkLevel;
                bed.Engine.panStereo = bed.Gear.panStereo = bed.Work.panStereo = bed.Now.Pan;
                bed.Air.cutoffFrequency = Muffle(bed.Now.Distance);
                if (bed.Level <= .002f && bed.Target == 0 && bed.Engine.isPlaying && bed.Next == int.MinValue)
                {
                    bed.Engine.Stop(); bed.Gear.Stop(); bed.Work.Stop();
                    bed.Key = int.MinValue;
                }
            }
            fire.volume = fireLevel*bus*EffectsVolume;
        }

        float Ahead(int v,float time)
        {
            var shape = shapes[v];
            if (shape == null) return 1;
            float pitch = voices[v].pitch;
            int from = Mathf.Max(0,(int)((time-startedAt[v])*pitch/Block));
            int to = Mathf.Min(shape.Length-1,(int)((time+.06f-startedAt[v])*pitch/Block));
            float most = 0;
            for (int b = from; b <= to; ++b) most = Mathf.Max(most,shape[b]);
            return most;
        }
    }
}
