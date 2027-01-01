using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal (float? began,IReadOnlyList<FieldEffects.Slab> slabs,bool planning) FirstBreak(Structure house)
        {
            if ((uint)house.Id>=(uint)buildings.Count) return default;
            var fall=buildings[house.Id].First;
            return (fall.Began,fall.Cascade?.Slabs,fall.Cascade is { Planning:true });
        }

        internal static bool SkidContact(in Motion pose,Battlefield map,float age,out Vector2 point)
        {
            point=pose.Position;
            return pose.Slid!=default && Sliding(pose,map,age,ref point);
        }

        // Only register tips from a witnessed breakup. Fling moves the actual meshes,
        // including tips whose travel is cut short by a building.
        internal void LooseTips(VehicleRig rig,string model,List<Transform> tips)
        {
            if (!rig.Bellied || rig.DiscoveredWreck || !rig.Wreck ||
                !vehicleLosses.TryGetValue(model,out var loss) || loss.Flat==null) return;
            var blade=(rig.Rolled ? loss.Rolled : loss.Flat).Blade;
            for (int i=0;i<rig.Wreck.childCount;i++)
            {
                var part=rig.Wreck.GetChild(i);
                if (part.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh==blade)
                    tips.Add(part);
            }
        }

        internal VehicleRig WreckHull(int key,int group)
        {
            if (group<0) return sightings.TryGetValue(key,out var f) && f.Shown ? f.Vehicle : null;
            if (group>=groups.Count || groups[group].Length==0) return null;
            var leader=groups[group][0];
            return leader.Shown ? leader.Vehicle : null;
        }
    }

    // The camera hears reports, close passes and landings separately. It reads the
    // same records as the tracers and dust. An incoming round can give a
    // rough bearing to an unseen gun. Loudness and side follow the view:
    // near the middle of the screen and zoomed in is loud, the far side of the
    // district a murmur. FieldFoley supplements the Art/sounds.py recordings.
    //
    // Each report blends a close take into its distant counterpart as
    // the camera pulls away. Both share a single delayed event on the
    // combat bus, and both tails can finish.
    //
    // Engines and tracks are a bed under all of it. Visible machines each
    // get a set of loops whose pitch and
    // level follow their speed, faded in and out as they come and go, and
    // quieter zoomed out and under heavy fighting. Buildings that fall
    // rumble, wrecks crackle, and alerts follow the reported position.
    public sealed class FieldAudio
    {
        // Mix classes, not slot ranges. No class owns or preempts a voice.
        const int Pass=1, Landing=2, Heavy=3, Grenade=4, Collapse=5,
            Incoming=6, Blast=7, WreckBoom=8, WreckMetal=9;
        internal const float IncomingSeconds = 1.6f;
        const float AnonymousDelay=.6f;
        double epoch=AudioSettings.dspTime, clocked;
        // A new output device starts the audio clock over. The alerts' time runs on.
        float Now => Onward(AudioSettings.dspTime,ref epoch,ref clocked);
        internal static float Onward(double time,ref double epoch,ref double last)
        {
            if (time<last) epoch-=last-time;
            last=time;
            return (float)(time-epoch);
        }
        float lastSpeed=1;
        float landedTo, lastFraction, motionStep;
        const float Bus = .36f, MicrophoneGain=.04f, MinimumReference = .001f;
        readonly float districtDistance;
        // Levels the player chose, 0 to 1: weapons and blasts, and machines,
        // fires and street sounds. The settings screen puts "Combat volume" and
        // "Effects volume" sliders next to master volume and writes them here.
        public static float CombatVolume = 1, EffectsVolume = 1;
        // Keep the full mix running when checks silence the output device.
        internal static float MasterVolume = 1;
        readonly Skirmish game;
        readonly FieldView view;
        readonly BattleBus mixer;
        internal BattleBus Mixer => mixer;
        BattleBus.Channel street;
        Vector3 streetAt;
        float nextStreet=7,streetLevel;
        string lastStreet;
        // A glide moves the listener, never a report's origin. Bind its layers
        // once and refresh only the shared direct path on each listener change.
        sealed class Direct
        {
            public Playing First;
            public FieldAcoustics.Path Acoustic;
            public float Elevation;
            public float Gain, Pan, Cutoff, MaxReference;
            public bool Settled;

            public void Add(Playing p)
            {
                Debug.Assert(p.Path==null && p.Previous==null && p.Next==null);
                // A fresh layer still has its own launch mix until the next retrace.
                Settled=false;
                Cutoff=0;
                // Removing a layer may leave a conservative upper bound until the path empties.
                MaxReference=Mathf.Max(First==null ? MinimumReference : MaxReference,p.Cue.ListenerGain);
                p.Path=this;
                p.Next=First;
                if (First!=null) First.Previous=p;
                First=p;
            }

            public void Remove(Playing p)
            {
                if (p.Previous==null) First=p.Next;
                else p.Previous.Next=p.Next;
                if (p.Next!=null) p.Next.Previous=p.Previous;
                p.Previous=p.Next=null;
                p.Path=null;
            }
        }

        sealed class Playing
        {
            public BattleBus.Channel Voice;
            public Direct Path;
            public Playing Previous, Next, NextFade;
            public float Start, Initial, Level, Target, Pan, Duration;
            // What the wide mix leaves of it, and that together with the step back after a hit.
            public float Kept, Share;
            public Heard Cue;

            public void Aim(float gain,float pan,in FieldAcoustics.Path path)
            {
                Debug.Assert(Path==null || Path.MaxReference>=Mathf.Max(MinimumReference,Cue.ListenerGain));
                // Cap distance gain at the original range, independently of
                // walls the listener can move behind or out from under.
                Target=Initial*ListenerScale(gain,Cue.ListenerGain,Cue.Lane is Incoming or Blast);
                if (Cue.Lane is not (Incoming or Blast or WreckBoom or WreckMetal))
                    Target*=Cue.Report || Cue.Steel ? Mathf.Max(path.Gain,path.Pressure) : path.Gain;
                Pan=pan;
            }
        }
        (Vector2 focus,float span,Vector2 right,bool detailed) lastListener;
        Vector2 listenerRight;
        float heightSq, listenerY, panWidth, groundDetail, lastVolume;
        readonly List<Playing> playing=new();
        readonly List<BattleBus.Channel> overheard=new();
        Vector2? microphone;
        Playing fading;
        readonly Stack<Playing> free=new();
        readonly Dictionary<(Vector2 at,float? elevation,bool incoming),Direct> direct=new(128);
        readonly Stack<Direct> sparePaths=new();
        readonly Direct anonymous=new();
        readonly Dictionary<int,(Heard cue,Playing player)> warnings=new();
        // Contact can change in place and whole ticks expire together. Only a
        // witnessed round that has yet to pass carries its last tip forward.
        Dictionary<(int tick,int ordinal),Vector3> flying=new(), nextFlying=new();
        readonly List<(Person gunner,int ready)> tubes=new();
        readonly List<Transform> tips=new();
        readonly List<(int tick,int key,int group,string model,float seed,Vector2 at,Vector2 facing)> turrets=new();
        readonly List<(float tick,Vector2 at,string sound,float level,float pitch,int lane,FieldView.VehicleRig hull,float seed)> debris=new();
        readonly List<Bed> beds=new();
        internal int Requested { get; private set; }
        internal int Scheduled { get; private set; }
        internal int PeakOverlap { get; private set; }
        internal int Rendered => mixer.Rendered;
        internal int ActiveMachines => machines.Count;
        internal float EngineGain(int group) => machines.TryGetValue(group,out var bed) ? bed.Engine.Gain : 0;
        internal int ActiveWarnings => warnings.Count;
        internal int ActivePaths => direct.Count;
        internal IEnumerable<BattleBus.Channel> TurningBlades
        {
            get { foreach (var b in blades) if (b.Voice.Playing) yield return b.Voice; }
        }
        internal IEnumerable<BattleBus.Voice> PlayingSounds
        {
            get { foreach (var p in playing) if (p.Voice.Playing && p.Voice.Started) yield return p.Voice.Source; }
        }
        internal IEnumerable<Heard> AudibleCues
        {
            get { foreach (var p in playing) if (p.Voice.Playing && p.Voice.Started && p.Voice.Gain>0) yield return p.Cue; }
        }
        readonly AudioSource radio;
        internal SquadVoices Voices;
        internal readonly FieldBanter Banter;
        readonly Dictionary<DeskUpdate,AudioClip> signals=new();
        (DeskUpdate kind,Vector2 at,int unit,float since) alert,reply,result;
        (DeskUpdate kind,Vector2 at,float until) lastAlert;
        DeskUpdate playingSignal;
        float nextReply,nextResult;
        readonly Preferences prefs;
        readonly List<Loop> fires=new(), rotors=new();
        readonly List<Vector3> aircraft=new();
        // Convert the one-metre rotor level from dB SPL to Pa. The rotor
        // recording is mixed at .91 per Pa. Loops applies distance and cover.
        static readonly float RotorGain=.91f*20e-6f*Mathf.Pow(10,Skirmish.DroneDb/20);

        // One helicopter by its blades. A place, a beat and a level are all the mixer learns of it.
        class Loop
        {
            public BattleBus.Channel Voice;
            public Vector3 Point;
            public bool Heard;
        }
        sealed class Blades : Loop
        {
            public float Hz, Recorded, Spin, Shift, Db;
        }
        readonly List<Blades> blades=new();
        readonly List<(Vector3 point,float hz,float db)> aloft=new();
        readonly List<(Vector3 point,Rotorcraft craft,bool powered)> landed=new();
        // Both loops come from filmed rotors, a two-bladed Huey and a four-bladed
        // Apache. Every aircraft plays the one that needs less bending.
        const float SlapHz=10.8f, BladeHz=19;
        // Two rotors cannot come closer than their blades allow.
        const float RotorRoom=15;
        // A moving M1A1 gives 89 dBA at 50 ft (U.S. Army Alaska, BAX and CACTF EIS). At
        // full load its layers add up to TankMix times its volume, measured on the finished mix.
        // RangeGain takes 4 dB per doubling where open air takes 6, so a rotor keeps two
        // thirds of its real lead over the tank and the ratio of their ranges stays true.
        const float TrackPresence=1.95f;
        internal static float BladeGain(float db,float detail) =>
            VehicleLibrary.For(Profile.Roster[(int)Role.Tank],Faction.Union).Volume*Laws.TankMix*(1+TrackPresence*detail)*
            Mathf.Pow(10,(db-Laws.TankDb)/30);
        // What was measured on the ground is turbine and flat blades together. Nobody measured them apart,
        // so each gets half the power. The turbine keeps its half in the air, where the blades drown it.
        const float FlatDb=Laws.FlatPitchDb-3;
        // A pilot takes about a second and a half to lower or raise the blades (dB per second). By ear.
        const float Collective=12;
        // One draw selects the take in every space and at both distances.
        sealed class Takes
        {
            public BattleBus.Sound[] Clips;
            public TakeOrder Order;
            public Takes Far,Street,Court,Room;
            public bool SmallArm;
            public (float far,float level) PerspectiveFor(in Heard item,float span)
            {
                if (item.Distant) return (1,1);
                if (item.Report) return (Mathf.SmoothStep(0,1,Mathf.InverseLerp(50,150,item.Distance)),1);
                if (item.Lane==Blast && item.Sound=="MortarBlast") return BlastPerspective(item.Distance);
                // Across a field the far microphone comes in sooner than when zooming out.
                if (SmallArm) return (Mathf.SmoothStep(0,1,Mathf.Max(Mathf.InverseLerp(48,150,item.Distance),
                    Mathf.InverseLerp(29,62,item.Ground))),1);
                return (Perspective(item.Ground,span),1);
            }

            public Takes InSpace(in Heard item,float far)
            {
                // The far microphone already captured the intervening landscape.
                if (far>=1 || Street==null || item.Lane is not (0 or Heavy)) return this;
                return item.Path.Surroundings switch
                {
                    FieldAcoustics.Space.Street=>Street,
                    FieldAcoustics.Space.Court=>Court,
                    FieldAcoustics.Space.Room=>Room,
                    _=>this
                };
            }
        }
        readonly Dictionary<string,Takes> takes=new();
        readonly List<Heard> heard = new List<Heard>(128);
        internal IReadOnlyList<Heard> LastCues => heard;
        FieldAcoustics ear;
        internal FieldAcoustics Ear
        {
            get => ear;
            set { ear=value; mixer.Window=value?.Listening; }
        }
        readonly Dictionary<int,Bed> machines=new();
        readonly Stack<Bed> parked=new();
        readonly List<VisibleEnemy> filtered = new(64);
        IReadOnlyList<VisibleEnemy> seen=System.Array.Empty<VisibleEnemy>();
        (bool down,int panes,int breach,bool damaged)[] damage;
        readonly HashSet<int> gliding=new();
        int spills;
        readonly int surveyedBuildings;
        int collapseRevision;
        uint dice = 0x9e3779b9, streetDice=0x85ebca6b;
        int heardTo, losses, bursts, heavyBursts, finished;
        bool primed, skipped;
        float lastReport=float.NegativeInfinity;
        float lastTime, intensity, quiet = 1, duckPass, lastEffects;

        // How hard the fighting is around the middle of the view, 0 to 1.
        public float Intensity => intensity;

        readonly Laws.Air air;
        // Acoustic proxy masses (grams). Salomons, JASA 156 (2024), tables I–II,
        // doi:10.1121/10.0030301. A type names a recording family, never damage.
        internal enum Wave
        {
            None, Rifle, Suppressed, Belt, HeavyMG, Cannon25, Cannon30, Tank, Tube,
            Ejection, Missile, Backblast, Rocket, Gun122, Gun155
        }

        enum Size { Small, Report, Large }
        static (float grams,Size size) ProfileOf(Wave wave) => wave switch
        {
            Wave.None=>default,
            Wave.Rifle=>(1.8f,Size.Small),
            Wave.Belt or Wave.Suppressed=>(2.9f,Size.Small),
            Wave.HeavyMG=>(14.9f,Size.Small),
            Wave.Cannon25=>(107,Size.Report), // GICHD Ukraine 3rd ed. p.139
            Wave.Cannon30=>(123,Size.Report),
            Wave.Tank=>(8600,Size.Large), // GD-OTS KE-W A2 fact sheet
            Wave.Gun122=>(2080,Size.Large), // two M109 loads
            Wave.Gun155=>(3425,Size.Large),
            Wave.Tube=>(339f/8,Size.Report), // 60 mm proxy scaled from 120 mm
            Wave.Backblast=>(420,Size.Report), // GICHD 2nd ed. p.136
            // By ear, ejection and initial ignition only.
            Wave.Ejection=>(14.9f,Size.Report),
            Wave.Missile=>(107,Size.Report),
            Wave.Rocket=>(420,Size.Report),
            _=>throw new System.ArgumentOutOfRangeException(nameof(wave))
        };

        internal static float Grams(Wave wave) => ProfileOf(wave).grams;

        // Reference ground range in the listening survey, with the ear
        // 29 m above the source. Integrate once per family, never per sample.
        internal const float ReferenceRange=36.40055f;
        internal const float Slope=.30f;
        readonly (float gain,float bass,float duration)[] sources=new (float,float,float)[(int)Wave.Gun155+1];
        readonly Dictionary<BlastCharge,(float gain,float bass,float duration)> burstLevels=new();
        float reference;

        void Calibrate()
        {
            reference=Laws.Loudness(Laws.MuzzleRadius(Grams(Wave.Rifle)*.001f,air.Speed),ReferenceRange,air.Speed).a;
            for (int i=1;i<sources.Length;i++)
            {
                var kind=(Wave)i;
                float radius=Laws.MuzzleRadius(Grams(kind)*.001f,air.Speed);
                sources[i]=Source(radius,kind==Wave.Suppressed ? 15 : 0);
            }
        }

        (float gain,float bass,float duration) Source(float radius,float suppression=0)
        {
            var pulse=Laws.Loudness(radius,ReferenceRange,air.Speed);
            return (Playback(pulse.a-reference-suppression),Mathf.Pow(10,Slope*(pulse.bass-pulse.a)/20),pulse.seconds);
        }

        // Game scale. One metre of acoustic radius per unit of the displayed burst.
        (float gain,float bass,float duration) Burst(BlastCharge charge)
        {
            if (!burstLevels.TryGetValue(charge,out var pulse))
                burstLevels.Add(charge,pulse=Source(charge.Scale));
            return pulse;
        }

        // Gain for a dry pulse at the reference range. Account for the
        // common master lift, pan reference and the field's -3 dB fader.
        internal static float Playback(float difference) =>
            Mathf.Pow(10,(-23.1f+Slope*difference)/20)/
            (BattleBus.Reference*BattleBus.OutputStage.Lift*BattleBus.FieldGain*RangeGain(ReferenceRange));

        internal struct Heard
        {
            public string Sound;
            public bool Distant, Steel;
            // Ground is the distance to our men under fire, never to an unseen gun.
            public bool Ours;
            public string Debris;
            public bool Large => !Distant && (ProfileOf(Wave).size==Size.Large ||
                Charge!=null && Charge!=BlastCharge.Autocannon && Lane!=Grenade);
            public Wave Wave;
            public BlastCharge Charge;
            public float Opening,Scale,CrackTime,CrackLevel;
            public uint Gun;
            public int Lane, Explosion, Round;
            public bool Report => Charge!=null && Lane!=Grenade || ProfileOf(Wave).size!=Size.Small;
            public float Gain, Pan, EndPan, Distance, Ground, Delay, Offset, ListenerGain, CenterPan, PitchShift;
            public FieldAcoustics.Path Path;
            public Vector2 At;
            // Where a report's round lands, also when nobody saw the gun. It tells which fight the shot belongs to.
            public Vector2? Target;
            public float? Elevation;
            public readonly (Vector2 at,float? elevation,bool incoming) Origin => (At,Elevation,Lane==Incoming);
            public Vector2 Segment;
            public float Along;

            // A turn before arrival can reverse a visible pass. Clip each
            // end independently so a short path stays on its own side.
            public void Sweep(Vector2 right,float span,float center)
            {
                float travel=Vector2.Dot(Segment,right)/Mathf.Max(13,span*.56f);
                CenterPan=center;
                Pan=Mathf.Clamp(center-Mathf.Clamp(travel*Along,-.63f,.63f),-.92f,.92f);
                EndPan=Mathf.Clamp(center+Mathf.Clamp(travel*(1-Along),-.87f,.87f),-.92f,.92f);
            }
        }

        // A vehicle in earshot this frame.
        struct Rumble
        {
            public Role Role;
            public float Pan, Cutoff, Presence;
            public bool Digging;
            public FieldAcoustics.WheelContact Wheels;
        }

        internal enum Drive { Idle, Starting, Pulling, Running, Coasting, Stopping }

        internal struct Motor
        {
            bool sampled;
            float hull, ring, elevation, pace, held;
            Vector2 previous;
            internal Drive State;
            internal float Shift;
            internal bool Brake;
            internal float Traverse, Speed, SpeedFraction, GearPitch, Load;
            internal float Throttle, Pull, Rolling;

            // A halt can take a single tick. Let the turbine and tread settle
            // in listening time, independently of the simulation speed.
            internal float Settle(VehicleSpec machine,float seconds,bool cut)
            {
                bool turbine=machine.Engine=="EngineTurbine";
                float decay=cut ? 0 : Mathf.Exp(-seconds/(turbine ? .58f : .32f));
                Throttle=cut ? Load : Load<Throttle ? Mathf.Lerp(Load,Throttle,decay) :
                    Mathf.MoveTowards(Throttle,Load,seconds*(turbine ? .72f : 1.6f));
                float demand=State switch
                {
                    Drive.Starting=>.44f, Drive.Pulling=>.42f+.58f*Throttle,
                    Drive.Running=>Laws.RunningPull(Throttle), Drive.Coasting=>.14f*Throttle, _=>0
                };
                Pull=demand<Pull ? Mathf.Lerp(demand,Pull,decay) : demand;
                float coast=cut ? 0 : Mathf.Exp(-seconds/(machine.Tracked ? .48f : .17f));
                Rolling=Mathf.Max(SpeedFraction,Rolling*coast);
                return 1-coast;
            }

            internal void Observe(VehicleSpec profile,in Motion pose,float seconds,Vector2 listener=default,float distance=0)
            {
                float gauge=profile.Tracked ? profile.HalfTrack : 0;
                float top=Mathf.Max(.5f,profile.Speed);
                bool continuous=sampled && seconds>0;
                sampled=true;
                float heading=gauge>0 || profile.Gun!=null ? Mathf.Atan2(pose.Facing.x,pose.Facing.y)*Mathf.Rad2Deg : 0;
                if (profile.Gun!=null)
                {
                    // A gun holding its world bearing still turns on a pivoting hull.
                    float yaw=Mathf.Atan2(pose.TurretFacing.x,pose.TurretFacing.y)*Mathf.Rad2Deg-heading;
                    float pitch=Mathf.Atan(pose.GunSlope)*Mathf.Rad2Deg;
                    float slew=continuous ? Mathf.Abs(Mathf.DeltaAngle(ring,yaw))/seconds : 0;
                    float lift=continuous ? Mathf.Abs(pitch-elevation)/seconds : 0;
                    Traverse=Mathf.Max(Mathf.InverseLerp(.5f,profile.Gun.Traverse,slew),
                        Mathf.InverseLerp(.5f,profile.Gun.Elevation,lift));
                    ring=yaw;
                    elevation=pitch;
                }

                // Mean absolute belt speed, including opposite runs during a pivot.
                float pivot=continuous && gauge>0 ? Mathf.Abs(Mathf.DeltaAngle(hull,heading))*Mathf.Deg2Rad*gauge/seconds : 0;
                hull=heading;
                // Project the hull displacement, never a camera pan, onto the sound path.
                float radial=continuous && distance>0 ?
                    Vector2.Dot(pose.Position-previous,pose.Position-listener)/(distance*seconds) : 0;
                Shift=SoundSpeed/(SoundSpeed+Mathf.Clamp(radial,-top,top));
                previous=pose.Position;
                if (profile.Airframe.Radius>0)
                {
                    // The governor holds the turbine at one speed.
                    // Road speed stays zero, so no tyre rolls and no brake squeals.
                    return;
                }
                float prior=Speed;
                Speed=Mathf.Max(pose.Speed,pivot);
                SpeedFraction=Mathf.Clamp01(Speed/top);
                GearPitch=gauge>0 ? Mathf.Clamp(.39f+Speed*.18f,.45f,1.43f) : Mathf.Lerp(.55f,1.25f,SpeedFraction);
                // Pull harder under acceleration and unload on the overrun.
                pace=continuous ? Mathf.Lerp(pace,pose.Speed,1-Mathf.Exp(-seconds*4)) : pose.Speed;
                float turn=gauge>0 ? pivot : Mathf.Abs(pose.Turn)*pose.Speed*.2f;
                Load=Mathf.Clamp01((pose.Speed+turn+(pose.Speed-pace)*3)/top);
                // A sighting midway through a manoeuvre has no start or brake transient.
                Brake=continuous && prior>Laws.IdleSpeed && Speed<=Laws.IdleSpeed && pace>.35f;
                held=continuous ? Mathf.Max(0,held-seconds) : 0;
                if (Brake) { State=Drive.Stopping; held=.38f; }
                else if (continuous && prior<=Laws.IdleSpeed && Speed>Laws.IdleSpeed) { State=Drive.Starting; held=.31f; }
                else if (Speed<=Laws.IdleSpeed && State!=Drive.Stopping) State=Drive.Idle;
                else if (held==0) State=Speed<=Laws.IdleSpeed ? Drive.Idle :
                    pose.Speed<pace-.12f ? Drive.Coasting :
                    pose.Speed>pace+.12f ? Drive.Pulling : Drive.Running;
            }
        }

        // One vehicle's loops. Wheel contacts sit lower than the engine
        // and the work it does, so they can have a different acoustic path.
        sealed class Bed
        {
            public BattleBus.Channel Engine, Gear, Work, Reflection, Pull, Brake, Stone, Road;
            public BattleBus.Sound Loaded;
            public float Shift=1;
            public int Key = int.MinValue;
            public Rumble Now;
            public FieldFoley.WheelPhase Phase;
            public Motor Motor;
            public VehicleSpec Spec;
            public bool Turret => Spec.Armored || Spec.Build=="FreeWarden";
            public float Level, Target, WorkLevel;
            public bool Broken;
        }

        static BattleBus.Sound Unpacked(AudioClip clip)
        {
            var sound=BattleBus.Decode(clip);
            Unload(clip);
            return sound;
        }

        // Unity's copy goes once ours is made.
        static void Unload(AudioClip clip)
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (clip.loadState==AudioDataLoadState.Loaded) clip.UnloadAudioData();
#endif
        }

        static bool Signal(AudioClip clip) => clip.name.StartsWith("Radio",System.StringComparison.Ordinal);

        // Unpacking every recording takes long, the first time in a run. Spread it over frames, so the loading
        // page keeps moving, and measure and pack each one on another processor while the next is read.
        // The constructor then finds them all unpacked.
        internal static IEnumerable<object> Unpack()
        {
            var whole=System.Diagnostics.Stopwatch.StartNew();
            var step=System.Diagnostics.Stopwatch.StartNew();
            var working=new List<System.Threading.Tasks.Task>();
            int ahead=System.Environment.ProcessorCount;
            foreach (var clip in Resources.LoadAll<AudioClip>("Field/Sounds"))
            {
                if (Signal(clip)) continue;
                if (BattleBus.Begin(clip) is { } sums) working.Add(FieldGame.Beside(()=>{ sums(); return true; }));
                Unload(clip);
                // One waiting to be measured is held in full: no more of them than there are processors to take them.
                if (working.Count>ahead) working[working.Count-1-ahead].Wait();
                if (step.ElapsedMilliseconds<FieldGame.LoadStep) continue;
                yield return null;
                step.Restart();
            }
            foreach (var model in Profile.Batteries)
            {
                BattleBus.Decode(FieldFoley.Dive(model.Family).clip);
                if (step.ElapsedMilliseconds<FieldGame.LoadStep) continue;
                yield return null;
                step.Restart();
            }
            var all=System.Threading.Tasks.Task.WhenAll(working);
            while (!all.IsCompleted) yield return null;
            all.GetAwaiter().GetResult(); // a sound that could not be measured is said here, as before
            Debug.Log($"LOAD sounds unpacked in {whole.ElapsedMilliseconds} ms");
        }

        public FieldAudio(Skirmish game,Transform parent)
        {
            this.game = game;
            air=Laws.Air.For(game.Map.Layout.Land);
            Calibrate();
            var buildings=game.Map.Structures;
            damage=new (bool,int,int,bool)[buildings.Count+16];
            while (surveyedBuildings<buildings.Count && buildings[surveyedBuildings].SightMap==game.Map)
                ++surveyedBuildings;
            districtDistance=game.Map.Size.Center.magnitude;
            view = parent.GetComponent<FieldPosePass>()?.View;
            var host = new GameObject("Field sounds");
            host.transform.SetParent(parent,false);
            mixer=host.AddComponent<BattleBus>();
            Banter=new FieldBanter(game,mixer);
            if (Application.isPlaying) mixer.Open();
            var groups = new Dictionary<string,List<BattleBus.Sound>>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Field/Sounds"))
            {
                if (Signal(clip))
                {
                    if (System.Enum.TryParse<DeskUpdate>(clip.name.Substring(5),out var key)) signals.Add(key,clip);
                    continue;
                }
                string sound = clip.name.TrimEnd('0','1','2','3','4','5','6','7','8','9');
                if (!groups.TryGetValue(sound,out var list)) groups.Add(sound,list = new());
                list.Add(Unpacked(clip));
            }
            foreach (var model in Profile.Batteries)
            {
                var dive=FieldFoley.Dive(model.Family);
                groups.Add(dive.name,new() { BattleBus.Decode(dive.clip) });
            }
            foreach (var pair in groups)
            {
                // Unity does not guarantee resource order. Keep each numbered
                // performance paired with its distant recording.
                pair.Value.Sort((a,b)=>string.CompareOrdinal(a.Clip.name,b.Clip.name));
                var clips=pair.Value.ToArray();
                takes.Add(pair.Key,new Takes { Clips=clips, SmallArm=pair.Key is "Rifle" or "RifleAK" or "Machinegun" or "Coax" or "HeavyMG" });
            }
            // Only the base bank can be triggered or shuffled independently.
            foreach (var name in groups.Keys)
            {
                if (!takes.Remove(name+"Far",out var far)) continue;
                var near=takes[name];
                near.Far=far;
                takes.Remove(name+"Street",out near.Street);
                takes.Remove(name+"Court",out near.Court);
                takes.Remove(name+"Room",out near.Room);
                int count=near.Clips.Length;
                bool spaces=near.Street!=null || near.Court!=null || near.Room!=null;
                if (far.Clips.Length!=count || spaces && (count<11 ||
                    near.Street?.Clips.Length!=count || near.Court?.Clips.Length!=count || near.Room?.Clips.Length!=count))
                    throw new System.InvalidOperationException("Incomplete field recordings: "+name);
            }
            foreach (var bank in takes.Values)
                if (bank.Clips.Length>1) bank.Order=new TakeOrder(bank.Clips.Length);
            var holder = new GameObject("Radio");
            holder.transform.SetParent(host.transform,false);
            radio = holder.AddComponent<AudioSource>();
            radio.playOnAwake=false;
            prefs=parent.GetComponentInParent<FieldGame>()?.Prefs;
            MarkHeard(game.Ticks,game.Ticks);
            spills=game.Map.ClearedSpills+game.Map.Spills.Count;
        }

        BattleBus.Sound Clip(string name) => takes.TryGetValue(name,out var bank) ? bank.Clips[0] : null;

        float Roll() => Dice.Roll(ref dice);

        // The air feed can narrow the picture. Reveal must never widen the mix.
        static bool Visible(in Shot shot,FieldView view) => shot.Seen && (view==null || view.ShowsLaunch(shot));

        // Sound design from the shipped takes, not recordings of these exact guns.
        // A matched close/far pair carries the report. The second take is the
        // action, recoil or motor, delayed from the same firing position.
        internal readonly struct GunSound
        {
            internal readonly Wave Wave;
            internal readonly string Bank, Action;
            internal readonly float Pitch, ActionPitch, Weight, Lag;

            internal GunSound(Wave wave,string bank,float pitch,string action,float actionPitch,float weight,int ms)
            {
                Wave=wave;
                Bank=bank;
                Pitch=pitch;
                Action=action;
                ActionPitch=actionPitch;
                Weight=weight;
                Lag=ms*.001f;
            }
        }

        internal static GunSound Report(in Shot shot,Faction equipment,bool distant=false)
        {
            if (!shot.Seen || distant)
            {
                // Only the family of the sound survives. No faction, action, gun ID or mount.
                var (wave,bank)=shot.Weapon switch
                {
                    Weapon.Marksman => (Wave.Belt,"Marksman"),
                    Weapon.Machinegun => (Wave.Belt,"Machinegun"),
                    Weapon.MountedGun => (Wave.HeavyMG,"HeavyMG"),
                    Weapon.Cannon => (Wave.Tank,"Cannon"),
                    Weapon.Autocannon => (Wave.Cannon30,"Autocannon"),
                    Weapon.Launcher => (Wave.Backblast,"Launcher"),
                    _ => (Wave.Rifle,"Rifle")
                };
                return new(wave,bank,1,null,0,0,0);
            }
            bool us=equipment==Faction.Union, russian=equipment==Faction.Frontier, chinese=equipment==Faction.China;
            switch (shot.Weapon)
            {
                case Weapon.Marksman:
                    if (!shot.Sniper) return new(Wave.Belt,"Marksman",1,"Bolt",1.24f,.14f,51);
                    if (us) return new(Wave.Belt,"Sniper",.98f,"Bolt",.72f,.31f,23);       // M110
                    if (russian) return new(Wave.Belt,"Sniper",.85f,"Bolt",1.23f,.18f,64); // SVD
                    if (chinese) return new(Wave.Belt,"Marksman",1.12f,"Bolt",1.31f,.16f,39);
                    return new(Wave.Belt,"Marksman",.81f,"Bolt",.91f,.21f,79);
                case Weapon.Machinegun:
                    // The line squad's automatic rifle occupies its own slot.
                    if (Profile.Roster[(int)Role.Line].Member(shot.Slot,equipment).Family==Role.Guard)
                    {
                        if (us) return new(Wave.Belt,"Machinegun",1.12f,"Bolt",1.37f,.44f,18); // M250
                        if (russian) return new(Wave.Rifle,"RifleAK",1.02f,"Bolt",1.17f,.18f,48); // RPK-74M
                        if (!chinese) return new(Wave.Rifle,"RifleAK",.9f,"Bolt",1.17f,.22f,52); // RPK
                        return new(Wave.Rifle,"Rifle",1.04f,"Bolt",1.48f,.17f,37);
                    }
                    if (us) return new(Wave.Belt,"Machinegun",.93f,"Bolt",.88f,.34f,46); // M240B
                    if (russian) return new(Wave.Belt,"Machinegun",.81f,"Bolt",.68f,.32f,32); // PKP
                    if (chinese) return new(Wave.Belt,"Machinegun",1.04f,"Bolt",1.28f,.19f,58);
                    return shot.Slot==0 ? new(Wave.Rifle,"RifleAK",.9f,"Bolt",1.17f,.22f,52) :
                        new(Wave.Belt,"Machinegun",.87f,"Bolt",.93f,.23f,67); // RPD / PKM
                case Weapon.MountedGun:
                    bool light=shot.Mount is VehicleMount.Coax or VehicleMount.BowL or VehicleMount.BowR ||
                        shot.Mount==VehicleMount.Loader && us || shot.Mount==VehicleMount.Roof && equipment==Faction.FreeTowns;
                    if (light)
                    {
                        if (us) return new(Wave.Belt,"Coax",.94f,"Bolt",.88f,.25f,27);
                        if (chinese) return new(Wave.Belt,"Coax",1.03f,"Bolt",1.18f,.18f,35);
                        return new(Wave.Belt,"Coax",.86f,"Bolt",.97f,.2f,43); // PKT on both hulls
                    }
                    if (us) return new(Wave.HeavyMG,"HeavyMG",1,"Bolt",.62f,.41f,36);
                    if (russian) return new(Wave.HeavyMG,"HeavyMG",.91f,"Bolt",.71f,.35f,28);
                    if (chinese) return new(Wave.HeavyMG,"HeavyMG",1.07f,"Bolt",.83f,.34f,54);
                    return new(Wave.HeavyMG,"HeavyMG",.84f,"Bolt",.54f,.43f,47);
                case Weapon.Cannon:
                    if (shot.Caliber==73) return new(Wave.Backblast,"Launcher",1.18f,"Autocannon",.76f,.58f,14); // SPG-9
                    if (shot.Mount==VehicleMount.Aux) return new(Wave.Tank,"Cannon",.95f,"Bolt",.47f,.29f,148); // 2A70
                    if (us) return new(Wave.Tank,"Cannon",1.02f,"Pressure",.94f,.46f,31);
                    if (russian) return new(Wave.Tank,"Cannon",.85f,"MortarLaunch",.71f,.36f,47);
                    if (chinese) return new(Wave.Tank,"Cannon",.93f,"Pressure",.78f,.44f,58);
                    return new(Wave.Tank,"Cannon",1.11f,"Bolt",.53f,.23f,132);
                case Weapon.Autocannon:
                    var cannon=shot.Caliber==25 ? Wave.Cannon25 : Wave.Cannon30;
                    if (us) return new(cannon,"Autocannon",1.04f,"Bolt",.88f,.28f,76);
                    if (russian) return new(cannon,"Autocannon",.87f,"Pressure",1.38f,.31f,21);
                    if (chinese) return new(cannon,"Autocannon",.96f,"Thud",.69f,.33f,33);
                    return new(cannon,"Autocannon",1.17f,"Bolt",1.12f,.24f,39);
                case Weapon.Launcher:
                    if (shot.Vehicle>=0)
                    {
                        if (shot.TubeIndex>=0) return new(Wave.Missile,"Launcher",.87f,"Rocket",1.16f,.29f,114); // AFT-10
                        if (shot.Mount==VehicleMount.Aux) return new(Wave.Missile,"Launcher",.79f,"MortarLaunch",1.12f,.4f,8);
                        if (russian) return new(Wave.Missile,"Launcher",.86f,"Cannon",1.17f,.36f,12);
                        return us ? new(Wave.Missile,"Launcher",.92f,"Trail",.82f,.47f,68) :
                            new(Wave.Missile,"Launcher",1.07f,"Trail",1.19f,.42f,96);
                    }
                    float pitch=us ? 1.13f : russian ? .96f : chinese ? .8f : 1.04f;
                    // The motor is heard when it is seen to light. One that burns in the tube is part of the report.
                    var launcher=shot.Launcher;
                    var wave=launcher switch { { Soft:true }=>Wave.Ejection, { Guided:true }=>Wave.Missile, _=>Wave.Backblast };
                    return launcher is { LightsAfter:>0 } tube
                        ? new(wave,"Launcher",pitch,"Rocket",1.05f,1,Mathf.RoundToInt(tube.LightsAfter*1000))
                        : new(wave,"Launcher",pitch,"Pressure",1,1,0);
                case Weapon.Rifle:
                    // The suppressor attenuates the M7 muzzle, not the projectile's shock.
                    if (us) return new(Wave.Suppressed,"Rifle",1,"Bolt",.76f,.32f,16);
                    if (russian) return new(Wave.Rifle,"RifleAK",.96f,"Bolt",1.39f,.29f,47); // AK-12
                    if (chinese) return new(Wave.Rifle,"Rifle",1.12f,"Bolt",1.25f,.18f,34);
                    return new(Wave.Rifle,"RifleAK",.87f,"Bolt",.93f,.29f,28); // AKM
                default: throw new System.InvalidOperationException("No sound for "+shot.Weapon);
            }
        }

        Faction Equipment(in Shot shot)
        {
            if (shot.Vehicle>=0)
            {
                if (shot.Side!=game.Viewer) return game.EquipmentFaction(shot.Vehicle);
                var units=game.OwnDesk.Units;
                if (shot.Vehicle<units.Count) return game.EquipmentFaction(units[shot.Vehicle]);
            }
            return game.Of(shot.Side).Faction;
        }

        // The mix keeps Slope of every difference in decibels. A gun that fires on is heard as one source, so that holds for
        // its string of shots, not for each: the first round is whole, then ten a second end 7 dB lower and stay below a warhead.
        // Exposure over the second of a sound-level meter set to Slow, IEC 61672-1.
        readonly Dictionary<uint,(float time,float shots)> strings=new();
        float Steady(uint gun,float time)
        {
            if (gun==0) return 1;
            float shots=1;
            if (strings.TryGetValue(gun,out var before)) shots+=before.shots*Mathf.Exp(Mathf.Min(0,before.time-time));
            strings[gun]=(time,shots);
            return Mathf.Pow(shots,(Slope-1)*.5f);
        }

        // One audible source feeds the direct report, mechanism and open radio.
        float ReportGain(in Heard item) => sources[(int)item.Wave].gain*item.ListenerGain*item.Scale;

        // Gain, side and distance of a sound at `at`. The ear sits above the
        // middle of the view, higher the further out the view is, and zoomed far
        // out the battle drops to a murmur under the map.
        (float gain,float pan,float distance,float ground) Place(Vector2 focus,Vector2 at,float? elevation=null)
        {
            var offset = at-focus;
            float ground = offset.magnitude;
            float dy=listenerY-elevation.GetValueOrDefault();
            float distance = Mathf.Sqrt(ground*ground+(elevation.HasValue ? dy*dy : heightSq));
            return (RangeGain(distance),Pan(offset),distance,ground);
        }

        float Pan(Vector2 offset) => Mathf.Clamp(Vector2.Dot(offset,listenerRight)/panWidth,-1,1)*.7f;

        // Soft near field, about 4 dB down per doubling in the distance.
        // Height already accounts for zoom; never attenuate for zoom twice.
        internal static float RangeGain(float distance) => Mathf.Pow(1+distance*distance/(30*30),-1f/3);

        // No source coordinates, room return or camera-dependent travel time.
        void Anonymous(string sound,float strength,int lane,float delay=AnonymousDelay,float opening=0,float distance=0,Vector2? target=null)
        {
            if (distance<=0) distance=districtDistance;
            heard.Add(new Heard { Sound=sound, Distant=true, Lane=lane, Opening=opening,
                Gain=RangeGain(distance)*strength, Distance=distance, Target=target,
                Delay=delay });
        }

        // Keep stereo width for visible transients. Passes have their own
        // stereo sweep, and an incoming warning must not reveal its source.
        static bool Reflects(int lane) => lane is 0 or Heavy or Grenade or Blast or WreckBoom or Collapse;

        // Place already supplies pan. At wide zoom the ear adds no filtering or reflections.
        FieldAcoustics.Path Trace(Vector2 at,float? elevation=null,bool reflect=false,float height=1) =>
            Ear is { Detailed:true } ? Ear.Trace(at.World(elevation ?? game.Map.Natural(at)+height),reflect,directPan:false)
                : new FieldAcoustics.Path { Gain=1, Cutoff=22000,
                    Distance=reflect && Ear!=null ? (at-Ear.Focus).magnitude : 0 };

        Heard Locate(FieldCamera rig,Vector2 at,int lane,float? elevation)
        {
            // Trace cover to the player's focus but propagate through the
            // full distance to the camera, including the source height.
            var (gain,pan,distance,ground) = Place(rig.SoundFocus,at,elevation);
            var path=Trace(at,elevation,Reflects(lane));
            return new Heard
            {
                Distance = distance, Ground = ground, At = at,
                ListenerGain=gain, CenterPan=pan, Elevation=elevation, Path=path,
                Lane=lane, Pan=pan, EndPan=pan,
                Delay=TravelDelay(distance,air.Speed)
            };
        }

        void Hear(Heard cue,string sound,float strength,float pitch=0)
        {
            cue.Sound=sound;
            cue.Gain=cue.ListenerGain*strength;
            cue.PitchShift=pitch;
            heard.Add(cue);
        }

        // The shock comes from the point on the observed flight that minimises
        // projectile time plus sound travel. A cone can't start behind the muzzle.
        internal static bool Shock(Vector3 segment,Vector3 listener,float flight,out float along,float speed=SoundSpeed)
        {
            float lengthSq=segment.sqrMagnitude;
            along=lengthSq>0 ? Vector3.Dot(listener,segment)/lengthSq : 0;
            float air=speed*flight;
            if (along<=0 || lengthSq<=air*air) return false;
            float miss=(listener-segment*along).magnitude;
            float emitted=along-miss*air/Mathf.Sqrt(lengthSq*(lengthSq-air*air));
            if (emitted<=0 || emitted>1) return false;
            along=emitted;
            return true;
        }

        // Whitham N-wave, Beck (2011), slide 7. Length is a four-calibre
        // approximation. Stop extrapolating far-field pressure inside 1000 bores.
        internal static (float exposure,float duration) BowWave(float mach,float bore,float miss,float speed)
        {
            float length=4*bore,b=Mathf.Max(miss,1000*bore);
            float h=Mathf.Pow(Mathf.Max(.0404f,mach*mach-1),.125f);
            float p=.53f*101325*bore*h/(Mathf.Pow(b,.75f)*Mathf.Pow(length,.25f));
            float t=1.82f*mach*bore*Mathf.Pow(b/length,.25f)/(speed*h*h*h);
            return (10*Mathf.Log10(p*p*t/1.2e-9f),t);
        }

        // Age in ticks can be negative when two rounds share a tick but leave
        // at different times. Clamp only after adding the acoustic path.
        internal static float ShotDelay(float travel,float age,float speed) =>
            Mathf.Max(0,(travel-age*Skirmish.Step)/speed);

        // For a round crossing the focus, bring the ear down to the men.
        // A near miss at the end of an extended line is not a pass.
        internal static float ClosePass(Vector2 segment,Vector2 offset)
        {
            float projection=Vector2.Dot(offset,segment);
            if (projection<=0 || projection>segment.sqrMagnitude) return 0;
            float length=segment.magnitude;
            float miss=Mathf.Abs(Vector2.Dot(offset,Vector2.Perpendicular(segment)))/length;
            return Laws.PassWeight(miss)*Mathf.InverseLerp(6,22,projection/length);
        }

        internal static float BulletTrail(float distance) => Mathf.InverseLerp(24,4,distance);
        internal static float BulletImpact(float ground) => Mathf.InverseLerp(240,125,ground);
        internal const float DebrisRange=78;

        void Passing(FieldCamera rig,in Shot shot,Vector3 from,Vector3 tip,float seconds,float age,float speed,
            float along=0,float height=0)
        {
            bool bullet=shot.Weapon is Weapon.Rifle or Weapon.Machinegun or Weapon.Marksman or Weapon.MountedGun;
            bool crack=false;
            var path=(tip-from).Ground();
            float close=0,earY=listenerY,mach=0,miss=0;
            if (bullet)
            {
                if (Ear is { Detailed:true })
                {
                    close=ClosePass(path,rig.SoundFocus-from.Ground())*groundDetail;
                    earY=Mathf.Lerp(listenerY,Ear.Height,close);
                }
                // The tracer is stretched to whole ticks. Use the continuous
                // flight for the cone only. Damage still sounds on the hit tick.
                seconds=Mathf.Min(seconds,(tip-from).magnitude/(shot.Weapon==Weapon.Rifle ? 860 : 800));
                var offset=rig.SoundFocus.World(earY)-from;
                var segment=tip-from;
                crack=Shock(segment,offset,seconds,out along,air.Speed);
                if (crack)
                {
                    mach=segment.magnitude/(seconds*air.Speed);
                    miss=(offset-segment*(Vector3.Dot(offset,segment)/segment.sqrMagnitude)).magnitude;
                }
                // Without a cone, the bullet must actually pass the listener.
                if (along<=0 || along>1) return;
                height=Mathf.Lerp(from.y,tip.y,along);
                seconds*=along;
            }
            var point=from.Ground()+path*along;
            var cue=Locate(rig,point,Pass,height);
            bool sniper=shot.Sniper;
            float width=bullet ? sniper ? 21 : 14 : 28;
            float gain=bullet ? (crack ? sniper ? .76f : .69f : .085f)*PassSeparation(from.Ground(),point) :
                shot.Weapon==Weapon.Launcher ? .55f : .67f;
            cue.Sound=crack ? sniper ? "SniperPass" : "Snap" : bullet || shot.Weapon==Weapon.Launcher ? "Trail" : "Rush";
            cue.Gain=cue.ListenerGain*gain*PassGain(rig,point,width);
            if (crack && close>0)
            {
                float distance=Vector3.Distance(point.World(height),rig.SoundFocus.World(earY));
                cue.Delay=TravelDelay(distance,air.Speed);
                cue.Gain*=1+close*Mathf.InverseLerp(14,38,cue.Distance);
            }
            if (crack && cue.Gain>0)
            {
                float bore=shot.Caliber>0 ? shot.Caliber*.001f : shot.Weapon==Weapon.Rifle ? .00556f : .00762f;
                var cone=BowWave(mach,bore,miss,air.Speed);
                cue.CrackTime=cone.duration;
                cue.CrackLevel=Playback(cone.exposure-reference)*RangeGain(ReferenceRange)*PassGain(rig,point,width)*PassSeparation(from.Ground(),point);
            }
            if (bullet && !crack) cue.Gain*=BulletTrail(cue.Distance);
            if (cue.Gain<=0) return;
            cue.Delay=ShotDelay(cue.Delay+seconds,age,speed);
            cue.Segment=path;
            cue.Along=along;
            cue.Sweep(listenerRight,rig.SoundSpan,cue.CenterPan);
            heard.Add(cue);
        }

        // Subtract whole ticks first to retain sample precision late in a match.
        internal static float LaunchAge(in Shot shot,int now,float fraction) =>
            now-shot.Tick+fraction-(float)shot.OffsetMs/FireClock.TickMs;

        // A squad ID and slot identify our man. A visible opponent already
        // has an actor key. This never runs for an anonymous launch.
        internal static uint GunIdentity(in Shot shot)
        {
            if (!shot.Seen || shot.Shooter<0) return 0;
            unchecked
            {
                uint key=(uint)shot.Shooter*0x9e3779b9u+(uint)(shot.Slot+2)*0x85ebca6bu+(uint)shot.Side;
                key=(key^(key>>16))*0x7feb352du;
                return (key^(key>>15))|1u;
            }
        }

        // The listener recovers during a lull. Only a witnessed launch or
        // contact can reset that clock. Hidden fire elsewhere cannot change it.
        internal static float Opening(float time,float distance,ref float previous)
        {
            float local=Mathf.InverseLerp(FieldAcoustics.NearFire,110,distance);
            if (local<=0) return 0;
            float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.55f,2.25f,time-previous));
            previous=time;
            return lift*local;
        }

        void Fired(FieldCamera rig,in Shot shot,float speed,float age)
        {
            Vector2? target=shot.DepartureOnly ? null : shot.Impact.Ground();
            if (!Visible(shot,view))
            {
                // The air feed can hide a launch that the ground picture admitted.
                var sound=Report(shot,default,distant:true);
                float opening=shot.DepartureOnly || shot.Strike==Strike.Pass ? 0 :
                    Opening(lastTime,(shot.Impact.Ground()-rig.SoundFocus).magnitude,ref lastReport);
                float distance=opening>0 ? 65 : districtDistance;
                Anonymous(sound.Bank,sources[(int)sound.Wave].gain*OverlapLevel(speed),0,ShotDelay(TravelDelay(distance,air.Speed),age,speed),opening,distance,target);
                var report=heard[^1];
                byte sector=shot.Seen ? new Shot(shot).HeardFrom : shot.HeardFrom;
                if (sector!=0) report.Pan=report.EndPan=Pan(Group.Bearing(sector-1)*panWidth);
                // Nobody saw the gun, but the men it fires at have called in where they are.
                if (target is Vector2 at && shot.Strike!=Strike.Pass && Ours(at))
                {
                    report.Ground=(rig.SoundFocus-at).magnitude;
                    report.Ours=true;
                }
                heard[^1]=report;
                return;
            }
            var source=view!=null ? view.LaunchPoint(shot) : shot.Muzzle;
            Ear?.Disturb(source.Ground());
            bool heavy=FieldEffects.HeavyRound(shot);
            var cue=Locate(rig,source.Ground(),heavy ? Heavy : 0,source.y);
            var army=Equipment(shot);
            var gun=Report(shot,army);
            float far=Perspective(cue.Ground,rig.SoundSpan);
            float crowd=heavy && shot.Weapon!=Weapon.Autocannon ? 1 : OverlapLevel(speed);
            if (cue.Ground<InPicture(rig.SoundSpan)) firedAt=game.Ticks;
            cue.Path.ShortReport=!heavy;
            cue.Target=target;
            cue.Sound=gun.Bank;
            Opening(lastTime,cue.Ground,ref lastReport);
            cue.Wave=gun.Wave;
            cue.Scale=crowd;
            cue.Gun=GunIdentity(shot);
            cue.Scale*=Steady(cue.Gun,lastTime+cue.Delay);
            float tune=cue.Gun==0 ? 0 : ((cue.Gun>>16)/65535f-.5f)*.09f;
            cue.PitchShift=gun.Pitch*(1+tune)-1;
            if (!shot.DepartureOnly)
            {
                var direction=(shot.Impact-source).normalized;
                Ear?.FieldReturn(source,direction,listenerY,cue.Distance,ref cue.Path);
                if (!heavy)
                {
                    float facing=Vector3.Dot(direction,rig.SoundFocus.World(listenerY)-source)/Mathf.Max(1,cue.Distance);
                    // Inside, the reflected pressure reaches both sides of the rifle.
                    if (cue.Path.Room==null) cue.Scale*=Mathf.Lerp(.38f,1.51f,.5f+.5f*facing);
                }
                // Out in the open, the ground image follows the direct wave
                // by a few milliseconds. Its path shortens as the gunner ducks.
                if (!heavy && cue.Path.Echo==0 && cue.Path.Transmission>=.85f && Ear is { Detailed:true } && game.Map.Size.Inside(cue.At))
                {
                    float floor=game.Map.Elevation(cue.At);
                    if (source.y>floor && listenerY>floor && !Ear.FloorBelow(cue.At,source.y,ref floor))
                    {
                        float extra=Mathf.Sqrt(cue.Distance*cue.Distance+4*(source.y-floor)*(listenerY-floor))-cue.Distance;
                        cue.Path.Reflect(extra,game.Map.OnRoad(cue.At) ? .52f : .35f,cue.At);
                        cue.Path.EchoPan=cue.CenterPan;
                    }
                }
            }
            cue.Gain=ReportGain(cue);
            float travel=cue.Delay;
            cue.Delay=ShotDelay(travel,age,speed);
            heard.Add(cue);
            // Only a witnessed weapon has moving parts. Share the same path,
            // leaving the quieter mechanism behind as the listener pulls away.
            if (shot.Shooter>=0)
            {
                cue.Wave=Wave.None;
                cue.Gun=0;
                cue.Sound=gun.Action;
                cue.PitchShift=gun.ActionPitch-1;
                cue.Lane=Landing;
                if (shot.Weapon==Weapon.Launcher && shot.Vehicle<0 && gun.Action=="Rocket")
                {
                    // Out of the tube, then the motor. A short shot can end before it lights.
                    cue.Delay=ShotDelay(travel+gun.Lag,age,speed);
                    if (!shot.DepartureOnly && shot.Flight<=gun.Lag) cue.Gain=0;
                    else { cue.Wave=Wave.Rocket; cue.Gain=ReportGain(cue); }
                }
                else
                {
                    cue.Delay+=gun.Lag;
                    cue.Gain*=gun.Weight*(heavy ? Mathf.Lerp(1,.72f,far) : Mathf.InverseLerp(58,2,cue.Distance)*.29f);
                }
                // The measured report already includes the backblast.
                if (cue.Gain>0 && gun.Action!="Pressure") heard.Add(cue);
                if (!heavy && !shot.DepartureOnly && far<1)
                    Brass(rig,shot,source,age,speed,1-far);
                if (shot.Side==game.Viewer && shot.Mount==VehicleMount.Main &&
                    shot.Weapon is Weapon.Cannon or Weapon.Launcher)
                {
                    // NextRound can also mean a pause in aiming. Remember it
                    // only at an actual discharge of the primary tube.
                    var teams=game.Teams(game.Viewer);
                    int slot=Mathf.Max(0,shot.Slot);
                    if (shot.Shooter<teams.Count && slot<teams[shot.Shooter].People.Length)
                    {
                        var p=teams[shot.Shooter].People[slot];
                        if ((p.Launcher || p.Team.Role==Role.Tank) && p.NextRound>game.Ticks)
                            tubes.Add((p,p.NextRound));
                    }
                }
            }
            if (!shot.Travelling && !shot.DepartureOnly)
                Passing(rig,shot,source,shot.Impact,shot.Flight,age,speed);
        }

        bool Ours(Vector2 at)
        {
            const float close=35;
            foreach (var g in game.OwnDesk.Units)
                if (g.ReportedAt>=0 && !g.Safe && (g.Position-at).sqrMagnitude<close*close) return true;
            return false;
        }

        void Brass(FieldCamera rig,in Shot shot,Vector3 source,float age,float speed,float detail)
        {
            // Only open stations throw links over the hull (FieldEffects.Eject).
            bool belt=shot.Weapon==Weapon.MountedGun;
            if (belt && shot.Mount is not (VehicleMount.Main or VehicleMount.Roof or VehicleMount.Loader)) return;
            var axis=(shot.Impact-source).Ground().normalized;
            var at=source.Ground()-axis*.57f-Vector2.Perpendicular(axis)*(.64f+Roll()*(belt ? 1.9f : .68f));
            float near=Mathf.InverseLerp(22,4,(at-rig.SoundFocus).magnitude)*detail;
            if (near<=0 || !game.Map.Size.Inside(at)) return;
            float floor=game.Map.Elevation(at);
            bool deck=Ear is { Detailed:true } && Ear.FloorBelow(at,source.y,ref floor);
            var surface=FieldView.Tread(game.Map,at,deck);
            bool soft=surface is FoleyTone.Turf or FoleyTone.Snow;
            float fall=(belt ? 1.45f : .6f)+Roll()*.38f;
            float seconds=(fall+Mathf.Sqrt(fall*fall+2*Shell.Gravity*Mathf.Max(0,source.y-floor)))/Shell.Gravity;
            var cue=Locate(rig,at,Landing,floor+.035f);
            cue.Sound=soft ? "Chip" : "Bolt";
            cue.PitchShift=(belt ? .38f : .82f)+Roll()*.19f;
            cue.Gain=cue.ListenerGain*near*OverlapLevel(speed)*(soft ? .011f : surface==FoleyTone.Boards ? .039f : .025f);
            cue.Delay=ShotDelay(cue.Delay+seconds,age,speed);
            heard.Add(cue);
        }

        // Never ask an opponent's magazine, loader or ammunition reserve.
        // The current feed can change at a gun post or when supplies arrive.
        void SquadSounds(FieldCamera rig,FieldEffects.FrameEvents events,int now)
        {
            Frame.Each((a:this,rig,events,now,last:tubes.Count-1),tubes.Count,static (x,k) =>
            {
                int i=x.last-k;
                var (p,ready)=x.a.tubes[i];
                if (ready!=p.NextRound || ready<=x.now || !p.Mobile || p.Recovered || p.Team.Isolated ||
                    p.Crew.Disabled || p.Ammo<=0 || p.Team.People[p.Slot]!=p)
                {
                    x.a.tubes.RemoveAt(i);
                    return;
                }
                if (p.Team.Side==x.a.game.Viewer)
                    x.a.Change(x.rig,x.events,p,ready,p.Team.Vehicle?.Autoloader==true ? 31 : 19,true);
            });
            if (rig.SoundSpan>=58) return;
            var teams=game.Teams(game.Viewer);
            Frame.Each((a:this,rig,events,now,teams),teams.Count,static (x,i) =>
            {
                var team=x.teams[i];
                if (team.Safe || team.Isolated || (!team.Stats.Human && !team.Stats.MountedGun)) return;
                var group=x.a.game.OwnDesk.Units[team.Id];
                if (group.ReportedAt<0 || group.Safe) return;
                if (group.Entry is { Active:true, Open:true } entry)
                    Frame.Part((x.a,x.rig,x.now,entry),static y => y.a.Breach(y.rig,y.now,y.entry));
                Frame.Each((x.a,x.rig,x.events,x.now,team,group),team.People.Length,static (y,j) =>
                {
                    var p=y.team.People[j];
                    var reports=y.group.Reports;
                    if (!p.Mobile || p.Recovered || p.Crew.Disabled || p.Slot>=reports.Length || reports[p.Slot].Key!=p.Key) return;
                    ref readonly var feed=ref p.Feed;
                    if (feed.ReloadUntil<=y.now) return;
                    y.a.Change(y.rig,y.events,p,feed.ReloadUntil,feed.Belt ? 16 : 9,feed.Belt,p.Emplacement==null && !p.Gunner);
                },static (y,j) => Frame.Of(y.team));
            },static (x,i) => Frame.Of(x.teams[i]));
        }

        void Breach(FieldCamera rig,int now,EntryReport entry)
        {
            if ((uint)entry.Building>=(uint)damage.Length) return;
            ref int kick=ref damage[entry.Building].breach;
            if (kick<=0 || entry.At<kick) return;
            int stamp=kick;
            kick=-1;
            var house=game.Map.Structures[entry.Building];
            if (house.DoorForced && (now-stamp)*Skirmish.Step<=1)
            {
                var at=house.ToWorld(new Vector2(0,-house.Half.y));
                Hear(Locate(rig,at,Landing,house.Foundation+house.Floor+.9f),"Thud",.96f);
                debris.Add((now+FieldView.DoorMotion.ForceTime/Skirmish.Step,at,
                    house.HasPorch ? "Timber" : "Sheet",.71f,-.16f,Landing,null,0));
            }
        }

        internal static float ReloadMix(float span,float distance,bool heavy,float hands) =>
            Mathf.InverseLerp(58,15,span)*Mathf.InverseLerp(heavy ? 32 : 18,3,distance)*(1-hands);

        void Change(FieldCamera rig,FieldEffects.FrameEvents events,Person p,int ready,int lead,bool heavy,bool personal=false)
        {
            bool insert=events.Published(ready-lead), latch=events.Published(ready-3);
            if (!insert && !latch) return;
            // A rendered hand can be well outside the reach of its contact sound.
            float hands=personal ? view?.HandReload(p) ?? 0 : 0;
            float near=ReloadMix(rig.SoundSpan,(p.Position-rig.SoundFocus).magnitude,heavy,hands);
            if (near<=0) return;
            float floor=p.Inside ? game.Map.Natural(p.Building.Center)+p.FloorHeight : game.Map.Elevation(p.Position);
            var cue=Locate(rig,p.Position,Landing,floor+(p.Team.Stats.Human ? 1 : 1.8f));
            cue.Sound=latch ? "Bolt" : "Thud";
            cue.PitchShift=p.Team.Role==Role.Tank ? -.42f : heavy ? -.13f : .31f;
            cue.Gain=cue.ListenerGain*near*(heavy ? .15f : .08f);
            heard.Add(cue);
        }

        internal static bool Crossing(in Shot shot,int now,Vector3 previous,Vector2 focus,
            out Vector3 tip,out float along,out float height)
        {
            // Match the tracer's clock even when the launch falls between ticks.
            if (now<=shot.LaunchTime)
            {
                tip=shot.Muzzle;
                along=height=0;
                return false;
            }
            float t=shot.Fraction(now>=shot.LandingTick ? shot.FlightTicks :
                LaunchAge(shot,now,0)*Skirmish.Step/shot.Flight*shot.FlightTicks);
            tip=FieldEffects.RocketPoint(shot,t);
            var path=(tip-shot.Muzzle).Ground();
            height=along=0;
            if (path.sqrMagnitude==0) return false;
            along=Vector2.Dot(focus-shot.Muzzle.Ground(),path)/path.sqrMagnitude;
            if (along<=0 || along>1 || Vector2.Dot(focus-previous.Ground(),path)<=0) return false;
            // The swept arc is a shortened copy with its own acceleration.
            float k=-Vector2.Dot(shot.Bend.Ground(),path)*t*t/path.sqrMagnitude;
            height=FieldEffects.RocketPoint(shot,t*ShotPath.Clock(along,k)).y;
            return true;
        }

        void Flyby(FieldCamera rig,in Shot shot,int fromTick,int now,int ordinal,bool launch,float age,float speed)
        {
            var key=(shot.Tick,ordinal);
            var previous=shot.Muzzle;
            if ((!launch && !flying.TryGetValue(key,out previous)) || !Visible(shot,view)) return;
            var from=view!=null ? view.LaunchPoint(shot) : shot.Muzzle;
            var flight=new Shot(shot,from,shot.Impact);
            if (launch) previous=from;
            if (Crossing(flight,now,previous,rig.SoundFocus,out var tip,out float along,out float height))
            {
                float elapsed=now>=shot.LandingTick ? shot.Flight : LaunchAge(shot,now,0)*Skirmish.Step;
                if (shot.Weapon!=Weapon.MountedGun)
                {
                    // Only interpolate across the witnessed part of a mutable flight.
                    var axis=(tip-from).Ground();
                    float prior=Vector2.Dot((previous-from).Ground(),axis)/axis.sqrMagnitude;
                    float start=Mathf.Max(0,LaunchAge(shot,fromTick,0))*Skirmish.Step;
                    elapsed=Mathf.Lerp(start,elapsed,Mathf.InverseLerp(prior,1,along));
                }
                Passing(rig,shot,from,tip,elapsed,age,speed,along,height);
            }
            else if (now<shot.LandingTick) nextFlying[key]=tip;
        }

        // Right beside the shooter the pass would otherwise mask the report.
        static float PassSeparation(Vector2 start,Vector2 closest) => Mathf.Lerp(.2f,1,(closest-start).sqrMagnitude/25);

        static float PassGain(FieldCamera rig,Vector2 point,float width) =>
            1/(1+(point-rig.SoundFocus).sqrMagnitude/(width*width));

        // The strike belongs to the hull, independent of muzzle volume. A
        // short metallic attack leads the lower, slower body of the impact.
        // Only a visible source gets the lighter, quicker repeating cue.
        internal static void HeavyLanding(in Shot shot,Heard cue,float span,List<Heard> output,FieldView view=null,VehicleSpec target=null)
        {
            bool visible=Visible(shot,view);
            var weapon=visible ? shot.Weapon : Weapon.Cannon;
            if (shot.Strike==Strike.Armor)
            {
                // A heavier plate rings lower and for longer. Only use a displayed vehicle.
                // A missile whose fuse fails hits like a thrown girder: the whole hull rings, without a pressure wave.
                bool rapid=weapon==Weapon.Autocannon, dud=shot.Dud;
                float detail=Mathf.Lerp(1,.3f,Perspective(cue.Ground,span));
                cue.Steel=!rapid;
                cue.PitchShift=rapid ? .12f : -.34f;
                cue.Sound="Plate";
                cue.Lane=Landing;
                // Ten kilograms at 250 m/s bring 310 kJ, a .50's powder 70. So a dud stands above the hull's own gun.
                cue.Gain=cue.ListenerGain*(rapid ? .91f : 3.4f)*detail;
                output.Add(cue);
                cue.Sound=rapid ? "Clank" : "Armour";
                cue.PitchShift=Mathf.Lerp(.09f,-.065f,Mathf.InverseLerp(14,65,target?.Ride.Tonnes ?? 40));
                // The deep body of a big hit carries by the distance law alone. Only the bright edge recedes.
                cue.Gain=cue.ListenerGain*(rapid ? .485f*detail : 2.2f);
                output.Add(cue);
                if (rapid || dud) return;
                // A live shaped charge detonates on the plate even if the armour holds.
                if (weapon==Weapon.Launcher && !shot.Deflected)
                {
                    cue.Delay+=.003f; // Metal leads the overlapping pressure front.
                    cue.Lane=Heavy;
                    cue.Sound="Burst";
                    cue.Charge=BlastCharge.Recoilless;
                    cue.PitchShift=.08f;
                    cue.Gain=cue.ListenerGain*.84f;
                    output.Add(cue);
                    return;
                }
                cue.Sound="Pressure";
                cue.PitchShift=.76f;
                cue.Delay+=.01f;
                cue.Gain=cue.ListenerGain*1.27f;
                output.Add(cue);
                return;
            }
            if (visible) cue.Charge=Load(shot);
            GroundImpact(cue,weapon,visible && shot.BlastRound,output);
        }

        static BlastCharge Load(in Shot shot) => shot.Charge ?? (shot.Weapon==Weapon.Launcher ? BlastCharge.Recoilless : BlastCharge.Tank);

        const float HeavyGain=1.26f;
        static void GroundImpact(Heard cue,Weapon weapon,bool blast,List<Heard> output)
        {
            cue.Sound="Burst";
            cue.PitchShift=weapon==Weapon.Autocannon ? .24f : weapon==Weapon.Launcher ? .08f : blast ? -.18f : 0;
            // Rapid HE bursts must decay between shots. A hidden weapon
            // always uses the same anonymous landing.
            cue.Gain=cue.ListenerGain*(weapon==Weapon.Autocannon ? .53f : weapon==Weapon.Launcher ? .84f : HeavyGain);
            cue.Lane=Heavy;
            output.Add(cue);
        }

        internal static (string sound,float pitch,float gain) StrikeSound(Strike strike,CoverMaterial material) =>
            strike==Strike.Armor ? ("Plate",-.13f,.47f) : material switch
            {
                CoverMaterial.Metal=>("Plate",.21f,.41f),
                CoverMaterial.Stone=>("Chip",.12f,.4f),
                CoverMaterial.Timber=>("Timber",-.11f,.33f),
                CoverMaterial.Fabric=>("Thud",.43f,.15f),
                CoverMaterial.Sandbag=>("Thud",-.23f,.22f),
                _ when strike==Strike.Wall=>("Chip",0f,.38f),
                _ when strike==Strike.Person=>("Thud",-.12f,.2f),
                _=>("Thud",0f,.29f)
            };

        // What a round came down on, asked for every gun: the wall of a house or the covering of its roof.
        // The coverings are the ones the models carry (Art/district.py and the family files beside it).
        string Stuff(Structure house,bool roof) => !roof || !house.CanAdapt ? WallStuff.Of(house).Sound :
            Covering(house,view!=null && (uint)house.Id<(uint)view.buildings.Count ? view.buildings[house.Id].RoofStyle : 0);

        internal static string Covering(Structure house,int style) =>
            house.Desert || house.HasTerrace || house.Tower || house.Plan?.family=="bazaar" ? "Chip" : house.Model switch
            {
                "Farm"=>style>0 ? "Sheet" : "Brick", "Barn"=>style==2 ? "Brick" : "Sheet",
                "Bakery" or "Inn" or "Smithy" or "Lodge"=>"Brick", // Tiles and slates.
                _=>"Sheet"
            };

        // What pieces a cover gives. Bags, cloth and bare ground only throw earth.
        static string Stuff(CoverMaterial material) => material switch
        {
            CoverMaterial.Metal=>"Plate", CoverMaterial.Stone=>"Chip", CoverMaterial.Timber=>"Timber", _=>null
        };

        // What a burst went off on, as this side sees it: a house, a vehicle in the picture, a deck or some cover.
        string Struck(Vector3 point,out Structure house,out bool roof)
        {
            var map=game.Map;
            var at=point.Ground();
            house=map.StructureAt(at,.6f);
            roof=house!=null && OnRoof(house,point.y);
            // Beyond the walls only the eaves are part of the house.
            if (!roof && house?.Contains(at)==false) house=null;
            if (house!=null)
            {
                if (Known(house)) return Stuff(house,roof);
                (house,roof)=(null,false);
                return null;
            }
            // The rules lift a landing onto a hull only for a side that sees it.
            if (point.y>map.ViewedFloor(at)+.3f && OnHull(at)) return "Plate";
            if (map.WaterHit(point)) return "Vent";
            var span=map.DeckAt(at);
            if (span!=null) return span.Temporary ? "Plate" : "Chip";
            var hit=ShotPath.Toss(map,point+Vector3.up*.5f,point-Vector3.up*.3f,default,map.ShotCandidates(at,at),skipServices:true,viewed:true);
            return Known(hit.Wall) ? Stuff(hit.Material) : null;

            // Works of theirs that nobody has found yet sound like the ground around them.
            bool Known(Structure b) => b==null || b.BuiltBy==0 || b.BuiltBy==game.Viewer || b.Service?.SeenBy(game.Viewer)==true;
        }

        bool OnHull(Vector2 at)
        {
            foreach (var enemy in seen)
                if (!enemy.Stats.Human && Under(enemy.Motion,Routes.WreckSize(enemy.Stats))) return true;
            foreach (var wreck in game.WitnessedWrecks)
                if (Under(wreck.Motion,Routes.WreckSize(wreck.Stats))) return true;
            foreach (var team in game.Teams(game.Viewer))
                if (team.Stats.Travel==Travel.Wheel && !team.Safe && Under(new Motion(team.Leader,1,game.Ticks),Routes.WreckSize(team))) return true;
            return false;

            bool Under(in Motion hull,Vector2 half)
            {
                var local=at-hull.Position;
                return Mathf.Abs(Vector2.Dot(local,hull.Facing))<half.x+.2f &&
                    Mathf.Abs(Vector2.Dot(local,Vector2.Perpendicular(hull.Facing)))<half.y+.2f;
            }
        }

        // A round from above meets the roof first. One that finds a hole goes off on a floor.
        internal static bool OnRoof(Structure house,float height) => house.CanAdapt &&
            height>house.Foundation+house.Floor+(house.Tower ? house.Overhead : house.TwoStorey ? Structure.Upstairs+3 : 3)-1.5f;

        // A whole front sliding down. One hole lets go its share of that.
        const float Sliding=2.09f;

        // One hit breaks its share of a wall or a roof. Tiles run down the pitch first, then all of it drops to the foot.
        void Shed(Vector3 hit,float tick,BlastCharge charge,Heard cue,Structure house,string stuff,Vector2? wall=null)
        {
            cue.Charge=null;
            cue.Lane=Landing;
            cue.Delay+=.055f;
            Hear(cue,wall!=null && stuff=="Chip" ? "Brick" : stuff,1.1f,-.09f);
            if (cue.Ground>=DebrisRange) return;
            float hole=charge.Scale;
            float share=Mathf.Sqrt(Mathf.Min(1,Mathf.PI*hole*hole/(4*house.Half.x*house.Half.y)));
            var local=house.ToLocal(hit.Ground());
            float side=local.y<0 ? -1 : 1, run=wall!=null || stuff=="Chip" ? 0 : Mathf.Max(.3f,house.Half.y-Mathf.Abs(local.y));
            // The common pitch is 24 degrees. What the blast lifted no longer grips it.
            float slide=Mathf.Sqrt(2*run/(Shell.Gravity*.407f));
            float land=slide+Mathf.Sqrt(2*Mathf.Max(0,hit.y-house.Foundation)/Shell.Gravity);
            string skin=Skin(stuff);
            var foot=wall is Vector2 face ? hit.Ground()+.5f*face : house.ToWorld(new(local.x,side*(house.Half.y+.5f)));
            if (run>0) Drop(skin+"Slide",hit.Ground(),.05f,1.18f/Mathf.Clamp(slide,.7f,2)-1);
            Drop(skin+"Scatter",foot,land,0);

            void Drop(string sound,Vector2 at,float delay,float pitch) =>
                debris.Add((tick+delay/Skirmish.Step,at,sound,Sliding*share,pitch,Landing,null,0));
        }

        // The recorded falls: tin, beams, or anything of stone and clay.
        static string Skin(string stuff) => stuff is "Plate" or "Sheet" ? "Sheet" : stuff=="Timber" ? "Beam" : "Masonry";

        internal void Landed(FieldCamera rig,in Shot shot,float age,float speed)
        {
            if (shot.Strike==Strike.Pass) return;
            var contact=shot.Impact;
            bool armor = shot.Strike == Strike.Armor, wall = shot.Strike == Strike.Wall;
            bool mounted=shot.Weapon==Weapon.MountedGun, heavy=FieldEffects.HeavyRound(shot) && !shot.Deflected;
            bool visible=Visible(shot,view);
            VehicleSpec target=null;
            if (armor && shot.StruckVehicle>=0 && view!=null)
            {
                var from=visible ? view.LaunchPoint(shot) : contact;
                var hull=view.HullContact(shot,from,out contact,out _);
                if ((mounted || shot.Deflected) && hull==null) return;
                target=hull?.Spec;
            }
            var end=contact.Ground();
            var cue=Locate(rig,end,heavy ? Heavy : Landing,contact.y);
            if (wall && heavy && visible) Ear?.WallContact(ref cue.Path,contact,shot.ImpactNormal);
            cue.Delay=ShotDelay(cue.Delay,age,speed);
            if (!visible && !shot.Dud)
            {
                var snap=cue;
                snap.Sound="Snap";
                snap.Lane=Pass;
                snap.Gain=cue.ListenerGain*.46f*PassGain(rig,end,14);
                heard.Add(snap);
            }
            if (visible && heavy) Ear?.Disturb(end);
            if (visible && heavy && shot.ArmorDamage>0) StandOut(end,cue.Delay);
            bool chip=heavy && wall && visible && shot.Weapon==Weapon.Autocannon;
            var struck=wall && (uint)shot.WallId<(uint)game.Map.Structures.Count ? game.Map.Structures[shot.WallId] : null;
            bool roof=shot.ImpactNormal.y>.5f;
            bool water=shot.Strike==Strike.Ground && game.Map.WaterHit(contact);
            string stuff=water ? "Vent" : struck!=null ? Stuff(struck,roof) : null;
            if (stuff!=null && roof) cue.Path.Leave();
            if (heavy && !chip)
            {
                if (stuff!=null) cue.Debris=stuff;
                else cue.Debris=armor ? "Plate" : Stuff(shot.Material);
                HeavyLanding(shot,cue,rig.SoundSpan,heard,view,target);
                if (armor && shot.Dud) BreakUp(shot,end,contact.y);
                if (armor || !wall && shot.Material==CoverMaterial.None) return;
                if (struck is { CanAdapt:true })
                {
                    if (!roof && cue.Ground<DebrisRange) Shoot(rig,struck,contact);
                    Shed(contact,shot.LaunchTime+shot.FlightTicks,Load(shot),cue,struck,stuff,roof ? null : shot.ImpactNormal.Ground().normalized);
                    return;
                }
                // Debris shares the contact path. Only the blast sends a reflection.
                cue.Lane=Landing;
                cue.Delay+=.055f;
            }

            // Small details recede sooner than reports. A witnessed glancing hit
            // sweeps out along the reflection, never back toward a hidden gun.
            var impact=StrikeSound(shot.Strike,shot.Material);
            if (water) impact.sound="Vent";
            // A hole punched in sheet clicks. Only a shell sets the whole panel ringing (Shed).
            if (struck is { CanAdapt:true }) impact.sound=stuff=="Sheet" ? "Plate" : stuff;
            if (struck is { CanAdapt:true, Collapsed:false } && !roof && cue.Ground<DebrisRange) Shoot(rig,struck,contact);
            bool bullet=!heavy && !armor && !shot.Deflected;
            float detail=bullet ? BulletImpact(cue.Ground) : cue.ListenerGain;
            if (bullet && detail==0) return;
            // The listener gain already includes inverse distance. Only the
            // final loss of detail differs between soft earth and masonry.
            if (bullet) detail*=Mathf.Lerp(wall ? 1.15f : .94f,wall ? .60f : .48f,Perspective(cue.Ground,rig.SoundSpan));
            if (!heavy && !armor && !wall)
            {
                float close=Mathf.InverseLerp(16,5,cue.Ground)*groundDetail;
                // Rounds skimming dirt throw less material than a steep strike.
                float bite=visible ? Mathf.InverseLerp(.015f,.22f,Mathf.Abs((contact-shot.Muzzle).normalized.y)) : 0;
                detail+=close*(.08f+.32f*bite);
                cue.PitchShift=.27f*close*(1-bite);
            }
            if (chip)
            {
                // Fracture first, then short chips from the same surface.
                cue.Lane=Landing;
                cue.Sound=impact.sound=="Chip" ? "Brick" : impact.sound;
                cue.PitchShift=-.14f;
                cue.Gain=cue.ListenerGain*.89f;
                heard.Add(cue);
                cue.Delay+=.06f+.12f*Roll();
                if (impact.sound is "Chip" or "Brick") impact.sound="Loose";
            }
            // A dart skidding off steel has one short contact and no explosive body.
            // Locate already applied range loss. Keep the reflected leg behind the picture's gate.
            // A missile that glances off stays whole: a knock on the plate, then its body scrapes along.
            bool missile=armor && visible && shot.Deflected && shot.Weapon==Weapon.Launcher;
            bool graze=missile || armor && visible && shot.Deflected && shot.Kinetic;
            if (graze)
            {
                detail=1;
                impact=missile ? ("Plate",-.34f,.91f) : ("Clank",shot.Weapon==Weapon.Cannon ? -.13f : .12f,.91f);
            }
            cue.Sound=impact.sound;
            cue.PitchShift+=impact.pitch;
            cue.Gain=cue.ListenerGain*detail*impact.gain*(bullet ? 1/BattleBus.FieldGain : 1)*Mathf.Lerp(1,OverlapLevel(speed),Perspective(cue.Ground,rig.SoundSpan));
            heard.Add(cue);
            if (FieldEffects.ShowsDeflection(shot,view))
            {
                bool rocket=shot.Weapon==Weapon.Launcher, slug=shot.Weapon==Weapon.Cannon;
                cue.Sound=missile ? "SheetSlide" : rocket ? "Chip" : "Ricochet";
                cue.PitchShift=missile ? .5f : rocket ? -.28f : slug ? -.21f : graze || impact.sound=="Chip" ? .1f : 0;
                cue.Gain=cue.ListenerGain*detail*(slug ? .68f : rocket ? .44f : graze || impact.sound=="Plate" ? .39f : .25f);
                cue.Delay+=.017f;
                cue.Segment=shot.Deflection.Ground();
                cue.Sweep(listenerRight,rig.SoundSpan,cue.CenterPan);
                heard.Add(cue);
            }
        }

        // Tube, motor and fins fly up from the hull at up to 3 m/s and clatter down beside it.
        void BreakUp(in Shot shot,Vector2 at,float height)
        {
            float drop=Mathf.Max(0,height-game.Map.Elevation(at));
            for (int k=0;k<3;k++)
            {
                float rise=1.5f*k, down=(rise+Mathf.Sqrt(rise*rise+2*Shell.Gravity*drop))/Shell.Gravity;
                debris.Add((shot.LaunchTime+shot.FlightTicks+down/Skirmish.Step,at,k==1 ? "Sheet" : "Clank",k==1 ? .57f : .42f,k==2 ? .1f : -.13f,Landing,null,0));
            }
        }

        // Called after the field is drawn. Speed is the actual simulation
        // multiplier, so the incoming clip keeps its real-time duration.
        public void Listen(FieldCamera rig,float speed,float fraction,IReadOnlyList<(Vector3 At,float Megawatts)> burning) =>
            Listen(rig,speed,fraction,burning,Now);

        // Offline mixing advances by rendered samples, independently of the device clock.
        internal void Listen(FieldCamera rig,float speed,float fraction,IReadOnlyList<(Vector3 At,float Megawatts)> burning,float time)
        {
            int now=game.Ticks;
            float tick=now+fraction;
            bool paused=AudioListener.pause;
            if (paused) mixer.Suspended=true;
            mixer.MuteReturns=CombatVolume<=0 || MasterVolume<=0;
            if (mixer.Suspended && playingSignal!=DeskUpdate.None) radio.volume=Warning(playingSignal,prefs).level;
            // A shared pause freezes playback. A local menu can outlast the
            // events still in the match log, so advance the listener with it.
            if (now<heardTo || paused && now!=heardTo) Skip(rig,now,tick);
            // A delayed shot at one man's microphone must not reach the next caller's set.
            var speaker=CombatVolume>0 && mixer.NetGain>0 ? mixer.Microphone : null;
            if (microphone!=speaker)
            {
                foreach (var c in overheard) if (c.Playing) mixer.StopVoice(c);
                microphone=speaker;
            }
            if (paused) return;
            try { Mix(rig,speed,fraction,burning,now,tick,time); }
            finally
            {
                // A failed update must not leave the whole mixer paused.
                mixer.Suspended=false;
            }
        }

        void Mix(FieldCamera rig,float speed,float fraction,IReadOnlyList<(Vector3 At,float Megawatts)> burning,int now,float tick,float time)
        {
            listenerRight=rig.SoundRight;
            float previousHeight=listenerY, ground=game.Map.Elevation(rig.SoundFocus);
            float height=rig.SoundHeight is float y ? y-ground : FieldAcoustics.Above(rig.SoundSpan);
            listenerY=ground+height;
            heightSq=height*height;
            panWidth=Mathf.Max(18,rig.SoundSpan*.75f);
            groundDetail=Mathf.InverseLerp(92,52,rig.SoundSpan);
            long emitted=mixer.SampleClock;
            bool cut=skipped || time<lastTime || Ear is { Cut:true };
            float elapsed=Mathf.Max(0,time-lastTime);
            float dt=Mathf.Min(elapsed,.1f);
            lastTime = time;
            duckPass = Mathf.MoveTowards(duckPass,0,dt*3);
            // Display sampled this same tick and fraction. InSight counts the
            // live prefix, before the view appends remembered wrecks. A reveal
            // can include hidden units, so always ask the simulation there.
            int inSight;
            if (view is { RevealEnemies:false })
            {
                seen=view.EnemyPoses;
                inSight=view.InSight.Count;
            }
            else
            {
                game.VisibleEnemies(fraction,filtered);
                seen=filtered;
                inSight=filtered.Count;
            }
            Frame.Part((a:this,rig,dt,seen,inSight),static x => x.a.Measure(x.rig,x.dt,x.seen,x.inSight));
            bool retired=Retire();
            Collect(rig,speed,fraction,now,tick,cut);
            var move=ListenerChange(rig,previousHeight,retired,time,dt,ref cut);
            wideMix.Read(game.OwnDesk,now,rig.SoundSpan);
            // Publish attacks before a camera move retraces the old reports.
            int continuing=playing.Count;
            foreach (var item in heard)
                if (Moment(item)) moment=(item.At,time+item.Delay+MomentHush);
            Frame.Each((a:this,time,span:rig.SoundSpan,emitted),heard.Count,static (x,i) =>
                x.a.Publish(x.a.heard[i],x.time,x.span,x.emitted),static (x,i) => (x.a.heard[i].Sound,x.a.heard[i].At));
            Ear?.UpdateBackground(time,CombatVolume,Contrast(time));
            PeakOverlap=Mathf.Max(PeakOverlap,playing.Count);
            Frame.Part((a:this,rig,fraction,seen,inSight,elapsed),static x =>
                x.a.Gather(x.rig,x.fraction,x.seen,x.inSight,x.elapsed));
            Frame.Part((a:this,rig,burning,dt,cut),static x =>
                x.a.Loops(x.rig,x.burning,static f => (f.At,FireLevel(f.Megawatts)),"Fire",x.a.fires,x.dt,x.cut));
            Frame.Part((a:this,rig,fraction,dt,cut),static x =>
            {
                // The hearing query returns aircraft positions only. A rotor must
                // never add a sighting or reveal the pilot, equipment or faction.
                var a=x.a;
                a.game.AudibleEnemyDrones(x.fraction,a.aircraft);
                foreach (var team in a.game.Drones)
                    if (a.game.DronePose(a.game.OwnGroups[team.Id],x.fraction,out var point)) a.aircraft.Add(point);
                a.Loops(x.rig,a.aircraft,static at => (at,RotorGain),"Rotor",a.rotors,x.dt,x.cut);
            });
            Frame.Part((a:this,rig,fraction,dt,cut),static x => x.a.Beat(x.rig,x.fraction,x.dt,x.cut));
            Frame.Part((a:this,rig),static x => x.a.Radio(x.rig));
            if (move.Changed)
            {
                long following=Timings.Now;
                if (move.VolumeChanged)
                    for (var p=anonymous.First;p!=null;p=p.Next) p.Voice.Gain=p.Level*CombatVolume*p.Share;
                if (direct.Count>0) Frame.Part((a:this,time,dt,cut,move),static x => x.a.FollowPaths(x.time,x.dt,x.cut,x.move));
                Timings.Lap(Timings.Part.AudioFollow,following);
            }
            // Attacks already use this listener. Join their paths only after the older layers move.
            Frame.Each((a:this,continuing),playing.Count-continuing,static (x,i) => x.a.Bind(x.a.playing[x.continuing+i]));
            Frame.Part((a:this,time,dt,cut),static x => x.a.StepBack(x.time,x.dt,x.cut));
            Frame.Part((a:this,dt,cut),static x => x.a.UpdateMachines(x.dt,x.cut));
            Frame.Part((a:this,rig,cut),static x => x.a.Street(x.rig,x.cut));
            Frame.Part((a:this,blocked:cut || speed>1 || rig.AirCenter.HasValue),static x =>
                x.a.Banter.Listen(x.a.Ear,x.a.lastTime,x.blocked,x.a.radio.isPlaying || x.a.Voices is not { Quiet:true },x.a.Voices));
        }

        bool Retire()
        {
            // Pending starts and propagation delays can outlast many view frames.
            // Only the mixer finishing a tail or Skip stopping it frees a channel.
            int completed=mixer.Finished;
            if (completed==finished && !skipped) return false;
            finished=completed;
            for (int i=playing.Count-1;i>=0;--i)
            {
                var p=playing[i];
                if (p.Voice.Playing) continue;
                var path=p.Path;
                path?.Remove(p);
                if (path!=null && path.First==null && path!=anonymous)
                {
                    direct.Remove(p.Cue.Origin);
                    sparePaths.Push(path);
                }
                free.Push(p);
                playing[i]=playing[^1];
                playing.RemoveAt(playing.Count-1);
            }
            return true;
        }

        void MarkHeard(int now,float tick)
        {
            heardTo=now;
            landedTo=tick;
            bursts=game.UnseenBursts;
            heavyBursts=game.UnseenHeavy;
            losses=game.UnseenLosses;
        }

        void Collect(FieldCamera rig,float speed,float fraction,int now,float tick,bool cut)
        {
            // Consume the same edges as the picture before handling a single event.
            int previous=heardTo,oldBursts=bursts,oldHeavy=heavyBursts,oldLosses=losses;
            var events=new FieldEffects.FrameEvents(previous,landedTo,now,tick);
            // Subtract whole ticks first to keep sub-frame precision late in a match.
            motionStep=cut || mixer.Suspended ? 0 : (now-previous+fraction-lastFraction)*Skirmish.Step;
            lastFraction=fraction;
            MarkHeard(now,tick);
            if (speed!=lastSpeed) Frame.Part((a:this,tick,speed),static x => x.a.RetimeWarnings(x.tick,x.speed));
            heard.Clear();
            if (events.Changed) Shots(rig,events,previous,now,fraction,speed);
            if (now>previous)
            {
                (flying,nextFlying)=(nextFlying,flying);
                nextFlying.Clear();
                SquadSounds(rig,events,now);
                SmokeSounds(rig,events,tick,speed);
                var grenades=game.Grenades;
                Frame.Each((a:this,rig,events,grenades),grenades.Count,static (x,i) =>
                {
                    var round=x.grenades[i];
                    if (x.events.Published(round.Explosion)) x.a.Detonate(x.rig,round);
                });
            }
            Frame.Each(this,bursts-oldBursts,static (a,i) => a.Anonymous("Grenade",1,Grenade));
            Frame.Each(this,heavyBursts-oldHeavy,static (a,i) => a.Anonymous("Burst",HeavyGain,Heavy));
            Frame.Each(this,losses-oldLosses,static (a,i) =>
            {
                a.Anonymous("MortarBlast",WreckLevel,WreckBoom);
                a.Anonymous("Armour",.5f,WreckMetal,AnonymousDelay+.046f);
            });
            if (skipped || now>previous || speed>lastSpeed)
            {
                var shells=game.Shells;
                Frame.Each((a:this,rig,shells,previous,now,speed,fraction),shells.Count,static (x,i) =>
                    x.a.Mortar(x.rig,x.shells[i],i,x.previous,x.now,x.speed,x.fraction));
            }
            skipped=false;
            lastSpeed=speed;
            Collapses(rig);
            if (now>previous)
            {
                VehicleLosses(previous,now);
                Frame.Part((a:this,previous,now),static x=>x.a.Flattened(x.previous,x.now));
            }
            for (int i=tips.Count-1;i>=0;i--)
            {
                var part=tips[i];
                if (part && part.gameObject.activeInHierarchy)
                {
                    var point=part.position;
                    var at=point.Ground();
                    // Fling rests the blade centre 5 cm above the terrain.
                    if (point.y>game.Map.Natural(at)+.05f+.001f) continue;
                    debris.Add((tick,at,"Clank",.42f,-.22f,Landing,null,0));
                }
                tips.RemoveAt(i);
            }
            if (turrets.Count>0) TurretContacts(tick);
            if (debris.Count>0) DebrisSounds(rig,tick,speed);
            Requested+=heard.Count;
        }

        void Shots(FieldCamera rig,FieldEffects.FrameEvents events,int previous,int now,float fraction,float speed)
        {
            var shots=game.Shots;
            // The ordinal within a launch tick identifies each flying round across frames.
            for (int last=shots.Count-1;last>=0;)
            {
                int stamp=shots[last].Tick;
                if (stamp+Shot.MaxFlight<=previous) break;
                int first=last;
                while (first>0 && shots[first-1].Tick==stamp) --first;
                Frame.Each((a:this,rig,shots,last,events,previous,now,fraction,speed),last-first+1,static (x,ordinal) =>
                {
                    var shot=x.shots[x.last-ordinal];
                    bool launch=x.events.Launch(shot.Tick);
                    float age=LaunchAge(shot,x.now,x.fraction);
                    if (launch) x.a.Fired(x.rig,shot,x.speed,age);
                    if (x.now>x.previous && shot.Travelling && !shot.DepartureOnly)
                        x.a.Flyby(x.rig,shot,x.previous,x.now,ordinal,launch,age,x.speed);
                    if (x.events.Impact(shot)) x.a.Landed(x.rig,shot,x.now-shot.LandingTick+x.fraction,x.speed);
                });
                last=first-1;
            }
        }

        struct ListenerMove
        {
            public bool Retrace, RangeChanged, Turned, ZoomOnly, VolumeChanged;
            public bool Changed => Retrace || Turned || VolumeChanged;
        }

        ListenerMove ListenerChange(FieldCamera rig,float previousHeight,bool retired,float time,float dt,ref bool cut)
        {
            bool moved=!lastListener.focus.Equals(rig.SoundFocus) || rig.LowView && previousHeight!=listenerY;
            bool geometry=cut || Ear is { PathsChanged:true } || moved;
            bool detailed=Ear is { Detailed:true };
            var move=new ListenerMove
            {
                RangeChanged=moved || lastListener.span!=rig.SoundSpan,
                ZoomOnly=!geometry && detailed && lastListener.detailed,
                Turned=!lastListener.right.Equals(listenerRight),
                VolumeChanged=CombatVolume!=lastVolume
            };
            move.Retrace=geometry || move.RangeChanged;
            // A pause without a move should also hold a crossfade halfway through.
            cut|=mixer.Suspended && (move.Retrace || move.Turned || lastEffects!=EffectsVolume);
            if (cut) mixer.ListenerCut();
            lastListener=(rig.SoundFocus,rig.SoundSpan,listenerRight,detailed);
            lastVolume=CombatVolume;
            lastEffects=EffectsVolume;
            if (move.Changed) fading=null;
            else if (fading!=null && (dt>0 || retired || cut))
            {
                // Drain before Play can reuse a retired entry. Only unfinished
                // sweeps and fades rejoin the list while the listener is still.
                long following=Timings.Now;
                var next=fading;
                fading=null;
                while (next!=null)
                {
                    var p=next;
                    next=p.NextFade;
                    if (p.Path==null) continue;
                    var voice=p.Voice.Source;
                    if (!voice.Started) Fade(p);
                    else FollowListener(p,voice,time,dt,cut,volumeChanged:false,started:true);
                }
                Timings.Lap(Timings.Part.AudioFollow,following);
            }
            return move;
        }

        void Publish(in Heard item,float time,float span,long emitted)
        {
            Play(item,time,span,emitted);
            // Dirt follows a witnessed ground burst, through the same cover.
            if (!item.Distant && item.Ground<DebrisRange && item.Lane!=WreckBoom &&
                item.Sound is "Burst" or "MortarBlast" or "RocketHit" or "Crush" or "Grenade")
            {
                var grit=item;
                grit.Wave=Wave.None;
                grit.Charge=null;
                grit.Sound=item.Debris switch
                {
                    "Plate"=>"Clank", null=>item.Path.Room!=null ? "Chip" : "Grit",
                    _=>item.Debris
                };
                grit.Lane=Landing;
                grit.PitchShift=-.09f+.16f*Roll();
                bool thrown=item.Large && item.Path.Room==null;
                grit.Gain*=(thrown ? .61f : .19f)*Mathf.InverseLerp(DebrisRange,7,item.Ground);
                grit.Delay+=thrown ? 1.65f+1.16f*Roll() : .18f+.49f*Roll();
                Play(grit,time,span,emitted);
                if (item.Debris!="Vent" && (item.Path.Room!=null || item.Debris!=null && item.Large))
                {
                    grit.Sound=item.Debris is "Plate" or "Sheet" ? "Sheet" : item.Debris=="Timber" ? "Timber" : "Loose";
                    grit.Delay+=.31f+.72f*Roll();
                    grit.Gain*=.58f;
                    Play(grit,time,span,emitted);
                }
            }
            if (item.Lane==Pass) duckPass=Mathf.Max(duckPass,Mathf.Min(1,item.Gain*item.Path.Gain*1.8f));
        }

        void Skip(FieldCamera rig,int now,float tick)
        {
            if (!skipped)
            {
                skipped=true;
                Banter.Stop();
                Banter.Shouts.Stop();
                foreach (var p in playing) mixer.StopVoice(p.Voice);
                warnings.Clear();
                flying.Clear();
                tubes.Clear();
                debris.Clear();
                tips.Clear();
                turrets.Clear();
                foreach (var bed in beds) if (bed.Key!=int.MinValue) Park(bed);
                foreach (var loop in fires) StopLayer(loop.Voice);
                foreach (var loop in rotors) StopLayer(loop.Voice);
                foreach (var b in blades) StopLayer(b.Voice);
                mixer.ResetMix();
                radio.Stop();
                intensity=duckPass=0;
                firedAt=-Group.FireQuietTicks;
                asideAt=lastReport=float.NegativeInfinity;
            }
            gliding.Clear();
            spills=game.Map.ClearedSpills+game.Map.Spills.Count;
            MarkHeard(now,tick);
            primed=false;
            alert=reply=result=default;
            Collapses(rig);
        }

        static float InPicture(float span) => Mathf.Max(30,span*.7f);

        // A shot in the picture makes it a fight, across the gaps between bursts, for as long as a fire report counts.
        int firedAt=-Group.FireQuietTicks;
        bool Fighting => game.Ticks-firedAt<Group.FireQuietTicks;

        // Shots there, our people strained around the middle of the view and enemies in sight there make the engines, the
        // wind and the street step back. It hardens within a second and eases off over a few.
        void Measure(FieldCamera rig,float dt,IReadOnlyList<VisibleEnemy> seen,int inSight)
        {
            float reach = InPicture(rig.SoundSpan), strain = 0, contact = 0;
            float radiusSq=reach*reach;
            var ours = game.Teams(game.Viewer);
            for (int i = 0; i < ours.Count && strain<3; ++i)
            {
                if (ours[i].Safe) continue;
                foreach (var p in ours[i].People)
                {
                    if (p.Strain<=0 || !p.Mobile) continue;
                    float d=(p.Position-rig.SoundFocus).sqrMagnitude;
                    if (d<radiusSq) strain+=p.Strain*(1-Mathf.Sqrt(d)/reach);
                }
            }
            // Contact cannot exceed 0.7, and both sums only increase.
            for (int i = 0; i < inSight && strain/3<.7f && contact<4; ++i)
            {
                float d=(seen[i].Motion.Position-rig.SoundFocus).sqrMagnitude;
                if (d<radiusSq) contact+=1-Mathf.Sqrt(d)/reach;
            }
            float target = Fighting ? 1 : Mathf.Max(Mathf.Clamp01(strain/3),.7f*Mathf.Clamp01(contact/4));
            intensity = Mathf.MoveTowards(intensity,target,dt*(target > intensity ? 1.5f : .25f));
        }

        // From here out every report sounds from the far microphone alone.
        internal const float FarSpan=100;
        internal static float Perspective(float ground,float span) =>
            ground>=78 || span>=FarSpan ? 1 :
                Mathf.SmoothStep(0,1,Mathf.Max(Mathf.InverseLerp(18,78,ground),Mathf.InverseLerp(32,FarSpan,span)));

        // Blend in the pressure from the distant mic before the near crack fades.
        // Return power fractions for the mixer's equal-power crossfade.
        internal static (float far,float level) BlastPerspective(float distance)
        {
            float range=Mathf.InverseLerp(50,300,distance);
            float near=Mathf.Lerp(1,.86f,range)*Mathf.InverseLerp(3400,300,distance);
            float far=.74f*range;
            return (far/(near+far),Mathf.Sqrt(near+far));
        }

        // Mix cue only. One extra visibility range between the listener and a report halves its treble cutoff.
        float AirCutoff(float distance)
        {
            float visibility=game.Map.WeatherAt(game.Ticks).Visibility;
            float extra=Person.FootScale*(1/visibility-1/game.Map.Layout.Land.Visibility);
            return air.Cutoff(distance)/(1+distance*extra);
        }

        float Tone(float distance,in FieldAcoustics.Path path)
        {
            float cutoff=AirCutoff(distance);
            return path.Cutoff>0 && path.Barrier>0 ? Mathf.Min(cutoff,path.Cutoff) : cutoff;
        }

        // Draw each index once without moving the paired close and far clips.
        internal sealed class TakeOrder
        {
            readonly int[] indices;
            readonly float[] ready;
            int remaining,protectedCount;

            internal TakeOrder(int count)
            {
                indices=new int[count];
                ready=new float[count];
                remaining=count;
                for (int i=0;i<count;i++) indices[i]=i;
            }

            internal int Next(float roll,float arrival=0,uint gun=0)
            {
                // Drawn indices end up at the front in reverse order.
                // Release one previous draw after each new one.
                if (remaining==0)
                {
                    remaining=indices.Length;
                    protectedCount=remaining>10 ? 10 : Mathf.Min(1,remaining-1);
                }
                int first=protectedCount;
                if (protectedCount>0) protectedCount--;
                int slot=first+(int)(roll*(remaining-first));
                if (gun!=0)
                {
                    // Each gun favours its own part of the tape, with enough
                    // latitude for one man to fire a long string on his own.
                    float centre=((gun&65535)/65536f+(roll-.5f)*.29f+1)%1*indices.Length;
                    float best=float.MaxValue;
                    for (int j=first;j<remaining;j++)
                    {
                        int candidate=indices[j];
                        float d=Mathf.Abs(candidate-centre);
                        float score=Mathf.Min(d,indices.Length-d)+(ready[candidate]>arrival ? indices.Length : 0);
                        if (score>=best) continue;
                        best=score;
                        slot=j;
                    }
                }
                else for (int j=first;j<remaining && ready[indices[slot]]>arrival;j++)
                    if (ready[indices[j]]<ready[indices[slot]]) slot=j;
                int take=indices[slot];
                ready[take]=arrival+10;
                indices[slot]=indices[--remaining];
                indices[remaining]=take;
                return take;
            }
        }

        int Pick(Takes bank,float arrival,uint gun=0) => bank.Order?.Next(Roll(),arrival,gun) ?? 0;

        // By ear. The first shot of a fight is this much louder than the ones that follow, 4 dB. And for this many seconds
        // everything else steps back for what the whole battle stops for: a vehicle lost, a house coming down, a town
        // changing hands.
        const float Startle=1.58f, MomentHush=.5f;
        // Where it happens and until when. What falls, burns and rings there is part of it and keeps its level.
        (Vector2 at,float until) moment=(default,float.NegativeInfinity);
        bool Belongs(in Heard item,float time) => !item.Distant && time<moment.until && (item.At-moment.at).sqrMagnitude<25*25;
        // Near enough for the eye to connect the two: a second's travel.
        static bool Moment(in Heard item) => !item.Distant && item.Distance<SoundSpeed &&
            (item.Lane==WreckMetal && item.Sound=="Armour" || item.Lane==Collapse && item.Sound=="Collapse");

        void Play(in Heard item,float time,float span,long emitted)
        {
            string sound=item.Sound;
            if (sound=="Burst" && item.Charge==BlastCharge.Autocannon) sound="BurstEarth";
            if (sound=="Burst" && item.Steel) sound="BurstArmour";
            if (sound=="MortarBlast" && item.Charge?.Scale<=BlastCharge.Mortar.Scale) sound="MortarLight";
            if (!takes.TryGetValue(sound,out var bank))
                throw new System.InvalidOperationException("No field sound: "+sound);
            var (perspective,level)=bank.PerspectiveFor(item,span);
            // Share take history across rooms and both microphone positions.
            int take=Pick(bank,time+item.Delay,item.Gun);
            // Asynchronous microphones would cancel bass if played together.
            if (item.Report && perspective>0 && perspective<1 && bank.Far!=null)
                perspective=Roll()<perspective ? 1 : 0;
            var local=bank.InSpace(item,perspective);
            var near=local.Clips[take];
            var far=perspective>0 ? bank.Far?.Clips[take] : null;
            var clip=perspective>=1 ? far ?? near : near;
            var layer=perspective>=1 ? null : far;
            var p=free.Count>0 ? free.Pop() : new Playing { Voice=mixer.Create() };
            var voice=p.Voice;
            bool warning=item.Lane==Incoming;
            float duration=0,bass=1;
            bool report=item.Report;
            float gain=item.Gain*Bus*level;
            bool shaped=item.Wave!=Wave.None || item.Charge!=null;
            if (shaped)
            {
                var pulse=item.Charge!=null ? Burst(item.Charge) : sources[(int)item.Wave];
                duration=pulse.duration;
                bass=pulse.bass;
                gain=item.Charge==null ? item.Gain : pulse.gain*item.ListenerGain*(item.Scale>0 ? item.Scale : 1);
            }
            else if (item.CrackTime>0)
            {
                duration=-item.CrackTime;
                gain=item.CrackLevel;
            }
            else if (item.Distant && item.Opening>0)
                gain=Mathf.Lerp(gain,sources[(int)Wave.Rifle].gain*RangeGain(ReferenceRange),item.Opening);
            // Only a muzzle opens a fight, never a pass, impact or sustainer.
            bool opening=gain>0 && CombatVolume>0 && MasterVolume>0 && Ear!=null && item.Lane is 0 or Heavy &&
                (item.Distant ? item.Ours : item.Wave!=Wave.None) &&
                Ear.FirstReport(item.Distant ? item.Target.Value : item.At,time+item.Delay);
            // Fresh ears hear the whole report, from wherever it comes, and it makes them jump.
            if (opening && item.Distant) gain=Mathf.Max(gain,sources[(int)Wave.Rifle].gain*RangeGain(item.Ground));
            if (opening) gain*=Startle;
            float hush=Moment(item) ? MomentHush : 0;
            if (hush>0) Ear?.Clear(time+item.Delay);

            p.Cue=item;
            p.Initial=p.Target=gain;
            p.Duration=item.Segment==default && item.Pan==item.EndPan ? 0 : warning ? IncomingSeconds-item.Offset :
                item.Sound=="Snap" ? .077f :
                item.Sound is "SniperPass" or "Ricochet" ? .19f : .119f;
            if (!item.Distant) p.Aim(item.ListenerGain,item.CenterPan,item.Path);
            p.Level=p.Target;
            p.Kept=p.Share=Kept(item);
            float scatter=shaped ? .018f : item.Lane is 0 or Heavy ? .035f : .12f;
            voice.Pitch=warning ? 1 : item.Sound=="Flare" ? 1+item.PitchShift : item.Lane==WreckBoom ? .72f+.06f*Roll() : 1+item.PitchShift+(Roll()-.5f)*scatter;
            if (report) voice.Pitch=1+.08f*(voice.Pitch-1);
            float delay=item.Delay, seek=item.Offset, lead=0;
            if (item.Lane==Pass)
            {
                // Art/sounds.py places the crossing inside each take. If a frame
                // arrives late, keep just enough lead for the mixer's seek fade.
                lead=item.Sound switch { "Snap"=>.023f, "SniperPass"=>.065f, "Rush"=>.038f, _=>.045f };
                seek=Mathf.Max(0,lead-Mathf.Max(.004f,delay)*voice.Pitch);
                delay=Mathf.Max(0,delay-lead/voice.Pitch);
            }
            p.Start=time+delay-(item.Lane==Pass ? seek/voice.Pitch : 0);
            voice.Pan=item.Pan;
            voice.Cutoff=Tone(item.Distance,item.Path);
            voice.Gain=p.Level*CombatVolume*p.Share;
            float send=0;
            if (!item.Distant && Reflects(item.Lane))
            {
                float walls=local!=bank || item.Path.OppositeFaces ? 1 : Mathf.Clamp01(item.Path.Diffuse*2);
                // Only the direct pressure wave gets the close blast boost.
                send=Mathf.Lerp(1.08f,1.38f,walls);
            }
            var path=item.Path;
            if (opening) bass*=1.5f;
            if (opening && send>0 || item.Large && send>0 && path.Room==null)
            {
                // The cover ray ends at head height. The outdoor roll and
                // the direct impulse travel to the same elevated listener.
                path.Distance=item.Distance;
                Ear?.Landscape(item.At,air.Speed,ref path,opening);
            }
            mixer.StartVoice(voice,clip,delay,seek,false,layer,perspective,path,send,emitted,
                item.Distant || item.Wave!=Wave.None ? BattleBus.Route.Battle : BattleBus.Route.Close,duration,bass,lead,report,item.Large || item.Steel || Belongs(item,time) || item.Sound=="Flare",hush:hush);
            playing.Add(p);
            if (item.Report && !item.Distant && item.Ground>100 && voice.Gain>0 && Ear!=null)
                Banter?.HeardGun(Ear.Focus);
            if (warning) warnings[item.Round]=(item,p);
            else if (microphone is Vector2 at && !item.Distant && item.Lane!=Pass)
                Overhear(item,at,near,voice.Pitch,gain,emitted);
            ++Scheduled;
        }

        // Only sounds already admitted for this viewer, heard from the caller's position.
        void Overhear(in Heard item,Vector2 at,BattleBus.Sound clip,float pitch,float gain,long emitted)
        {
            float distance=(item.At-at).magnitude;
            if (distance>250) return;
            BattleBus.Channel channel=null;
            foreach (var c in overheard) if (!c.Playing) { channel=c; break; }
            if (channel==null) overheard.Add(channel=mixer.Create());
            // Leave room for the voice before the handset boosts sounds between syllables.
            channel.Gain=MicrophoneGain*CombatVolume*gain/Mathf.Max(MinimumReference,item.ListenerGain)/(1+distance*.1f);
            channel.Pitch=pitch;
            channel.Cutoff=AirCutoff(distance);
            float delay=item.Delay+TravelDelay(distance-item.Distance,air.Speed)/lastSpeed;
            mixer.StartVoice(channel,clip,Mathf.Max(0,delay),0,false,emitted:emitted,route:BattleBus.Route.Microphone);
        }

        void Bind(Playing p)
        {
            ref readonly var item=ref p.Cue;
            if (item.Distant)
            {
                anonymous.Add(p);
                return;
            }
            var origin=item.Origin;
            if (!direct.TryGetValue(origin,out var path))
            {
                path=sparePaths.Count>0 ? sparePaths.Pop() : new Direct();
                path.Acoustic=item.Path;
                path.Elevation=item.Elevation ?? game.Map.Natural(item.At)+1;
                direct.Add(origin,path);
            }
            path.Add(p);
            if (p.Duration>0) Fade(p);
        }

        internal const float SoundSpeed=343;
        internal static float TravelDelay(float metres,float speed=SoundSpeed) => metres/speed;

        internal static int WarningTicks(float speed) => Mathf.RoundToInt(IncomingSeconds*speed/Skirmish.Step);

        // Keep the delay of the sound already playing. Let a camera cut
        // change the perspective, but not turn a close rush into silence.
        internal static (float gain,float delay) BlastMix(float currentGain,float distance,in Heard warning,bool hidden=false,float soundSpeed=SoundSpeed)
            => (Mathf.Max(currentGain,warning.Gain*.85f),
                hidden ? AnonymousDelay : warning.Gain>0 && !warning.Distant ? warning.Delay : TravelDelay(distance,soundSpeed));

        internal static (float cursor,float pitch) RushTiming(float length,float cursor,float remaining)
        {
            // Skip the quiet lead-in rather than pitching past Unity's limit.
            float pitch=Mathf.Clamp((length-cursor)/remaining,.05f,3);
            return (Mathf.Max(cursor,length-remaining*pitch),pitch);
        }

        void RetimeWarnings(float tick,float speed)
        {
            foreach (var entry in warnings)
            {
                // A finished whistle's channel may already belong to another round.
                var p=entry.Value.player;
                if (p==null) continue;
                ref readonly var cue=ref p.Cue;
                if (cue.Lane!=Incoming || cue.Round!=entry.Key || cue.Explosion<=game.Ticks || !p.Voice.Playing) continue;
                float remaining=cue.Delay+(cue.Explosion-tick)*Skirmish.Step/speed;
                if (remaining>0) mixer.Retime(p.Voice,remaining);
            }
        }

        // At fast forward several motors and tails overlap in real time.
        // Share their energy without cutting off a single voice.
        static float OverlapLevel(float overlap) => overlap>1 ? 1/Mathf.Sqrt(overlap) : 1;

        static float VolleyLevel(Role role,float speed)
        {
            if (!Profile.Battery(role)) return 1;
            return OverlapLevel(Profile.RocketBattery(role) ? speed : speed/3);
        }

        // Launch, impact and the whistle on the way in share one source identity.
        internal static ((string bank,Wave wave,float pitch) launch,(string bank,float force,float pitch) hit,
            (int high,int low,float air) dive) Artillery(Role role,Faction army)
        {
            bool china=army==Faction.China;
            switch (role)
            {
                case Role.Badger:
                    return (china ? ("Howitzer",Wave.Gun122,-.25f) : ("MortarLaunch",Wave.Gun122,-.16f),
                        ("MortarBlast",1.45f,-.08f),(1370,510,.25f));
                case Role.Sokol:
                    return (china ? ("Howitzer",Wave.Gun155,-.32f) : ("Howitzer",Wave.Gun122,-.19f),
                        ("MortarBlast",1.49f,-.23f),(765,185,.52f));
                case Role.Branik:
                    return (("Launcher",Wave.Rocket,.12f),("Crush",1.36f,-.18f),(1080,320,.93f));
                case Role.Katyusha:
                    return (("Rocket",Wave.Rocket,-.08f),("RocketHit",1.28f,-.09f),(1570,410,.74f));
                case var _ when Profile.RocketBattery(role):
                    return Profile.BatteryFaction(role)==Faction.Union
                        ? (("Rocket",Wave.Rocket,-.14f),("RocketHit",1.54f,-.17f),(1180,265,.83f))
                        : (("Rocket",Wave.Rocket,-.29f),("RocketHit",1.68f,-.32f),(640,145,1.08f));
                default:
                    float pitch=army switch { Faction.Union=>.19f, Faction.Frontier=>-.09f, Faction.China=>.04f, Faction.FreeTowns=>-.18f };
                    return (("MortarLaunch",Wave.Tube,pitch),("MortarBlast",1.34f,pitch*.65f),default);
            }
        }

        void TubeReport(FieldCamera rig,in Shell round,float speed)
        {
            var cue=Locate(rig,round.Muzzle.Ground(),Heavy,round.Muzzle.y);
            Ear?.FieldReturn(round.Muzzle,Vector3.zero,listenerY,cue.Distance,ref cue.Path);
            (cue.Sound,cue.Wave,cue.PitchShift)=Artillery(round.Source,game.Of(round.Side).Faction).launch;
            cue.Scale=VolleyLevel(round.Source,speed);
            cue.Gain=ReportGain(cue);
            heard.Add(cue);
        }

        bool SawLaunch(in Shell round) =>
            round.Launch && (view is not { AirFeed:true } || game.AirSeesPoint(round.Muzzle));

        void Mortar(FieldCamera rig,in Shell round,int index,int previous,int now,float speed,float fraction)
        {
            if (round.Flight>0 && round.Tick > previous && round.Tick <= now)
            {
                if (SawLaunch(round)) TubeReport(rig,round,speed);
                // ShellReports masks unseen sources as mortars. Suppress even
                // anonymous thumps that would identify a rack by its cadence.
                else if (!Profile.RocketBattery(game.AllShells[index].Source)) Anonymous("MortarLaunch",.78f,0,TravelDelay(districtDistance,air.Speed));
            }
            int warn = round.Explosion-WarningTicks(speed);
            bool incoming=round.Tick<=now && warn<=now && now<round.Explosion &&
                (skipped || round.Tick>previous || warn>previous || speed>lastSpeed && round.Explosion-WarningTicks(lastSpeed)>previous);
            bool hit=round.Explosion>previous && round.Explosion<=now;
            if (!incoming && !hit) return;
            if (incoming && !warnings.TryAdd(round.AudioId,default)) return;
            // An enemy's intended landing is not a visible event. Only a
            // witnessed impact may resolve it into a positional sound.
            bool hidden=round.Side!=game.Viewer && !(hit && round.Burst);
            var at=hidden ? Vector2.zero : round.Landing.Ground();
            float heardAt=hit && round.HeardClose ? Skirmish.MortarHearing : districtDistance;
            var (gain,pan,distance,ground)=hidden ?
                (RangeGain(heardAt),0f,heardAt,heardAt) : Place(rig.SoundFocus,at,round.Landing.y);
            float listenerGain=gain;
            // Never identify a concealed gun from the sound of a visible
            // landing. Enemy approaches stay on the anonymous whistle.
            bool known=!hidden && round.Flight>0 && SawLaunch(round);
            var source=known ? round.Source : Role.Mortar;
            var (bank,force,pitch)=known ? Artillery(source,game.Of(round.Side).Faction).hit : ("MortarBlast",1.2f,0f);
            if (round.Smoke) (bank,force,pitch)=("Thud",.85f,-.27f);
            if (incoming)
            {
                bank=Profile.Battery(source) ? FieldFoley.Dive(source).name : "MortarIncoming";
                force=Profile.RocketBattery(source) ? .76f : .9f;
            }
            float scale=VolleyLevel(source,speed);
            gain*=force*scale;
            float delay;
            if (hit)
            {
                warnings.Remove(round.AudioId,out var prior);
                (gain,delay)=BlastMix(gain,distance,prior.cue,hidden,air.Speed);
                // The whistle can finish and its voice be reused before the witnessed hit.
                var p=prior.player;
                if (!hidden && p!=null && prior.cue.Distant && delay<prior.cue.Delay &&
                    p.Cue.Lane==Incoming && p.Cue.Round==round.AudioId && p.Voice.Playing)
                    mixer.Retime(p.Voice,delay);
            }
            else delay=hidden ? AnonymousDelay : TravelDelay(distance,air.Speed);
            var sound=new Heard
            {
                Sound=bank, PitchShift=incoming ? 0 : pitch,
                Lane=incoming ? Incoming : Blast, Round=round.AudioId,
                Elevation=hit && !hidden ? round.Landing.y : null,
                Path=hit && !hidden ? Trace(at,round.Landing.y,reflect:true) : default,
                At=at, Distant=hidden, Explosion=round.Explosion, Gain=gain, Ground=ground, Distance=distance,
                Pan=pan, EndPan=pan, CenterPan=pan, ListenerGain=listenerGain, Delay=delay,
                Offset=incoming ? Mathf.Min(IncomingSeconds-.01f,(now-warn+fraction)*Skirmish.Step/speed) : 0
            };
            sound.Scale=scale;
            // The burst is as big as it looks, whether or not anyone saw the tube.
            if (hit && !hidden && !round.Smoke) sound.Charge=round.Charge;
            Structure house=null;
            bool roof=false;
            if (hit && !hidden && !round.Smoke) sound.Debris=Struck(round.Landing,out house,out roof);
            // On top of the roof is out of doors.
            if (roof) sound.Path.Leave();
            else if (house!=null && sound.Path.Room!=null) sound.Scale*=Indoors;
            if (hit && !hidden) Ear?.FieldReturn(round.Landing,Vector3.zero,listenerY,distance,ref sound.Path);
            // Only our own observed fire has a public trajectory before impact.
            // Start where the whistle actually joins the arc, including late entry.
            if (incoming && known)
            {
                var start=round.At(now+fraction).Ground();
                sound.Segment=at-start;
                sound.Pan=Pan(start-rig.SoundFocus);
            }
            heard.Add(sound);
            if (roof) Shed(round.Landing,round.Explosion,round.Charge,sound,house,sound.Debris);
            else if (sound.Path.Room!=null && sound.Charge!=null) Boom(sound);
            else if (sound.Debris!=null) Answer(sound);
            if (hit && round.Hellfire && round.Burst && round.Side==game.Viewer && rig.AirCenter.HasValue)
            {
                // Let the low body and falling grit arrive behind the crack.
                // Use the same bus, attenuation, clock and limiter as the field.
                var chip=Locate(rig,at,Landing,round.Landing.y);
                chip.Delay=delay+.055f;
                Hear(chip,"Thud",.84f,-.32f);
                chip.Delay=delay+.23f;
                Hear(chip,"Chip",.34f);
            }
        }

        // Steel, planks and stone answer at once, by the size of the burst. What flew up comes down later.
        void Answer(Heard cue)
        {
            float strength=1.1f*Burst(cue.Charge).gain/Burst(BlastCharge.Mortar).gain;
            cue.Charge=null;
            cue.Lane=Landing;
            cue.Delay+=.055f;
            Hear(cue,cue.Debris=="Plate" ? "Clank" : cue.Debris,strength,-.09f);
        }

        // A cloud can be seen from behind the wall that hides its launcher.
        // Once admitted, both ends follow the same tube stagger as the picture.
        void SmokeSounds(FieldCamera rig,FieldEffects.FrameEvents events,float tick,float speed)
        {
            var frame=(a:this,rig,events,tick,speed);
            Frame.Each(frame,game.SmokeThrows.Count,static (x,i) =>
            {
                var round=x.a.game.SmokeThrows[i].round;
                if (x.events.Published(round.Release) && FieldEffects.SeesCanister(x.a.view,x.a.game,round,round.From) &&
                    round.SmokeTube!=0)
                    x.a.Hear(x.a.TubeCue(x.rig,round.From,round.SmokeTube,x.tick-round.Release,x.speed),"Eject",.74f);
            });
            Frame.Each(frame,game.Map.Smoke.Count,static (x,i) =>
            {
                var a=x.a;
                var cloud=a.game.Map.Smoke[i];
                if (!x.events.Published(cloud.Tick) || !a.game.VisibleSmoke(cloud,a.view is { AirFeed:true })) return;
                if (cloud.SmokeTube==0)
                    a.Hear(a.Locate(x.rig,cloud.Origin.Ground(),Landing,cloud.Origin.y),"Vent",.085f);
                else
                {
                    var landing=a.TubeCue(x.rig,cloud.Origin,cloud.SmokeTube,x.tick-cloud.Tick,x.speed);
                    a.Hear(landing,"Thud",.29f,.12f);
                    a.Hear(landing,"Vent",.042f,-.25f);
                }
            });
        }

        Heard TubeCue(FieldCamera rig,Vector3 point,int tube,float age,float speed)
        {
            var cue=Locate(rig,point.Ground(),Landing,point.y);
            cue.Delay=ShotDelay(cue.Delay+FieldEffects.TubeDelay(tube),age,speed);
            return cue;
        }

        void Flattened(int previous,int now)
        {
            var map=game.Map;
            int first=Mathf.Max(0,spills-map.ClearedSpills);
            spills=map.ClearedSpills+map.Spills.Count;
            for (int i=first;i<map.Spills.Count;i++)
            {
                var gap=map.Spills[i];
                if (gap.type==Works.Sandbags) Break((gap.a+gap.b)*.5f,now,CoverMaterial.Sandbag,false);
            }
            for (int i=map.YardGaps.Count-1;i>=0 && map.YardGaps[i].Tick>previous;i--)
                Break((map.YardGaps[i].A+map.YardGaps[i].B)*.5f,map.YardGaps[i].Tick,CoverMaterial.Stone,false);
            for (int i=map.Cleared.Count-1;i>=0;i--)
            {
                var item=map.Cleared[i];
                if (item.tick<=previous) break;
                if (!item.flat || item.side!=0 && item.side!=game.Viewer) continue;
                bool wall=Architecture.Cover(item.prop)?.Broken!=null;
                Break(Battlefield.Run(item.prop).at,item.tick,wall ? CoverMaterial.Stone : CoverMaterial.Timber,
                    item.side==game.Viewer);
            }

            foreach (var span in map.Bridges)
            {
                if (span.FellAt<=previous || span.FellAt>now) continue;
                var deck=span.Center.World(span.Height(span.Center));
                if (!(view?.ShowsBlast(deck+Vector3.up) ?? game.SeenBlast(deck+Vector3.up,game.Viewer))) continue;
                // It falls as far as the picture drops it.
                bool splash=map.InRiver(span.Center);
                float land=Mathf.Sqrt(2*Mathf.Max(0,deck.y-(splash ? map.WaterLevel : map.Bed(span.Center)))/Shell.Gravity)/Skirmish.Step;
                debris.Add((span.FellAt+land,span.Center,"Collapse",1,0,Collapse,null,0));
                debris.Add((span.FellAt+land,span.Center,splash ? "Vent" : span.Temporary ? "SheetScatter" : "MasonryScatter",.69f,0,Landing,null,0));
            }

            void Break(Vector2 at,int tick,CoverMaterial material,bool own)
            {
                var point=at.World(map.Natural(at)+.5f);
                bool seen=own ? view?.InPicture(point) ?? true : view?.ShowsBlast(point) ?? game.SeenBlast(point,game.Viewer);
                if (!seen) return;
                var hit=StrikeSound(Strike.Wall,material);
                debris.Add((tick,at,hit.sound,hit.gain,hit.pitch,Landing,null,0));
                if (material==CoverMaterial.Stone)
                    debris.Add((tick,at,"Loose",hit.gain,0,Landing,null,0));
            }
        }

        internal static bool NewLoss(bool dead,int damageTick,int heardThrough,int now) =>
            dead && damageTick>=0 && damageTick>heardThrough && damageTick<=now;

        // Use the simulation clock, not creation of a visible rig. A pan can
        // change the mix of a tail but never start a second explosion.
        void VehicleLosses(int previous,int now)
        {
            var wrecks=game.WitnessedWrecks;
            Frame.Each((a:this,previous,now,wrecks),wrecks.Count,static (x,i) =>
            {
                var wreck=x.wrecks[i];
                ref readonly var p=ref wreck.Motion;
                if (wreck.Side!=x.a.game.Viewer && NewLoss(wreck.Witnessed,p.DamageTick,x.previous,x.now))
                    x.a.Loss(VehicleLibrary.For(wreck.Stats,x.a.game.EquipmentFaction(wreck.Key)),wreck.Key,
                        wreck.Role,p);
            });
            var teams=game.Teams(game.Viewer);
            Frame.Each((a:this,previous,now,teams),teams.Count,static (x,i) =>
            {
                var team=x.teams[i];
                if (team.Stats.Travel!=Travel.Wheel || team.Safe || team.Isolated) return;
                var p=team.Leader;
                if (p.Flight is { } flight)
                {
                    if (p.Airborne && flight.Rotor>0) x.a.gliding.Add(p.Key);
                    else if (x.a.gliding.Remove(p.Key) && !p.Airborne && p.Mobile && flight.VerticalSpeed<0)
                    {
                        float level=LandingGain(team.Vehicle,-flight.VerticalSpeed);
                        x.a.debris.Add((x.now,p.Position,"Thud",level,0,Landing,null,0));
                    }
                }
                if (NewLoss(p.Health==Condition.Dead,p.DamageTick,x.previous,x.now))
                    x.a.Loss(team.Vehicle,p.Key,team.Role,new Motion(p,1,x.now),team.Id);
            },static (x,i) => Frame.Of(x.teams[i]));
            // A delivery run has no burning loss model. Its impact is already audible.
        }

        static float LandingGain(VehicleSpec spec,float sink)
        {
            float speed=sink/Laws.GearLimit;
            return Mathf.Pow(spec.Airframe.MissionKg/Laws.UH60M.MissionKg*speed*speed,.5f*Slope);
        }

        // The projectile owns the hit. A falling aircraft can strike the ground even without a fire.
        // A vehicle dies near the middle of the picture. For a moment the guns farther off step back to half their loudness,
        // so the hit, what cooks off and the shouting stand out without anything getting louder.
        internal const float Aside=.316f, AsideSeconds=.9f;
        const float AsideAttack=.04f, AsideHold=.5f;
        float asideAt=float.NegativeInfinity;
        bool aside;

        void StandOut(Vector2 at,float delay)
        {
            var (focus,span,_,_)=lastListener;
            if (span<=0 || (at-focus).sqrMagnitude>span*span*.25f || lastTime<asideAt+AsideSeconds) return;
            asideAt=lastTime+delay;
        }

        internal static float Contrast(float age,float volume)
        {
            if (age<0 || age>=AsideSeconds) return 1;
            float depth=Mathf.SmoothStep(0,1,age/AsideAttack)*Mathf.SmoothStep(1,0,(age-AsideHold)/(AsideSeconds-AsideHold));
            return 1-(1-Aside)*depth*Mathf.Clamp01(volume);
        }
        float Contrast(float time) => Contrast(time-asideAt,CombatVolume);

        // Whatever warns the player, incoming rounds above all, keeps its level.
        static bool Warns(int lane) => lane is Incoming or Pass or WreckBoom or WreckMetal;

        readonly WideMix wideMix=new();
        // By ear. A fight that joins or leaves the three moves within a second instead of jumping.
        const float KeptSeconds=1;
        float Kept(in Heard item) => Warns(item.Lane) ? 1 : wideMix.Share(item.Distant ? null : item.At,item.Target);

        // After a hit what comes from outside the picture steps back. From a wide view so does what endangers nobody.
        void StepBack(float time,float dt,bool cut)
        {
            float level=Contrast(time);
            var (focus,span,_,_)=lastListener;
            if (level==1 && !aside && WideMix.Wide(span)<=0) return;
            aside=false;
            foreach (var p in playing)
            {
                if (Warns(p.Cue.Lane)) continue;
                float kept=Kept(p.Cue);
                p.Kept=cut || !p.Voice.Started ? kept : Mathf.MoveTowards(p.Kept,kept,dt/KeptSeconds);
                float share=p.Kept*(p.Cue.Distant || (p.Cue.At-focus).sqrMagnitude>span*span ? level : 1);
                aside|=share<1;
                if (share==p.Share) continue;
                p.Share=share;
                p.Voice.Gain=p.Level*CombatVolume*share;
            }
        }

        void Loss(VehicleSpec spec,int key,Role role,in Motion motion,int group=-1)
        {
            int tick=motion.DamageTick;
            var at=motion.Position;
            StandOut(at,0);
            var (model,seed,thrown)=FieldView.WreckOf(spec.Build,motion.ImpactWeapon,motion.LoadedSideLoss,key);
            var hull=view?.WreckHull(key,group);
            if (spec.Airframe.Radius>0 && motion.SinkRate>0)
            {
                // The simulation parks the wreck at the end of the skid on the contact tick.
                at-=motion.Slid;
                float level=LandingGain(spec,motion.SinkRate);
                Add(0,at,"Crash",level,-.2f);
                if (motion.SinkRate>Laws.GearLimit)
                {
                    Add(0,at,"Plate",level,-.28f);
                    if (hull!=null) view.LooseTips(hull,model,tips);
                }
                // Sample the picture's skid once per hull width of initial travel.
                if (motion.Skid>0 && motion.Slid!=default)
                {
                    var size=spec.Plates?.Hull.size ?? default;
                    float width=size==default ? motion.Slid.magnitude : Mathf.Min(size.x,size.z);
                    float interval=Mathf.Max(Skirmish.Step,width/motion.Skid);
                    for (float t=0;FieldView.SkidContact(motion,game.Map,t,out var point);t+=interval)
                    {
                        float left=(motion.Position-point).magnitude/motion.Slid.magnitude;
                        Add(t,point,game.Map.OnRoad(point) ? "Clank" : "Grit",level*Mathf.Sqrt(left),-.27f);
                    }
                }
            }
            if (model.EndsWith("Stopped",System.StringComparison.Ordinal))
            {
                // No fire. The hull rings with the round that ended it, and what was under pressure in it blows off.
                Add(PlateDelay,at,"Armour",.675f,0,WreckMetal,hull);
                Add(.3f,at,"Vent",.63f,-.36f);
                return;
            }
            // A witnessed vehicle already identifies its load, even while the wreck mesh is loading.
            var load=FieldEffects.Holds(spec,role,motion.LoadedSideLoss,thrown);
            float fuse=thrown ? FieldEffects.TossAt(seed) : view?.Lands(spec,motion) ?? 0;
            if (thrown)
            {
                // Kindle shows the first rounds burning before the magazine throws the turret.
                Fireball(0,FieldEffects.Aboard.Rounds);
                Add(FieldEffects.HatchJet(fuse,0),at,"Vent",.22f,-.49f);
                Add(FieldEffects.HatchJet(fuse,1),at,"Vent",.63f,-.36f);
                Add(.65f*fuse,at,"Vent",.95f,-.22f);
                turrets.Add((tick,key,group,model,seed,at,motion.Facing));
            }
            if (FieldEffects.Slow(load,seed))
            {
                // It only catches fire: something under pressure blows off, and no ball goes up.
                Add(.3f,at,"Vent",.63f,-.36f);
                Add(PlateDelay,at,"Armour",.5f,0,WreckMetal,hull);
                return;
            }
            float metres=Fireball(fuse,load);
            if (load>=FieldEffects.Aboard.Rounds)
            {
                // The panels vent the later rounds. The initial shock still reaches the street.
                // Scale one charge by the amount that burns together. The projectile has its own pulse.
                float charge=FieldEffects.FuelOf(load).kilograms/FieldEffects.FuelOf(FieldEffects.Aboard.Rounds).kilograms;
                Add(fuse,at,"MortarBlast",WreckLevel*Mathf.Pow(charge,.5f*Slope),0,WreckBoom);
                var (jet,width)=FieldEffects.FirstJet(model=="TankWreck",seed,metres);
                for (int i=0;i<3;i++)
                {
                    float size=FieldEffects.JetSize(width,seed,i);
                    // A narrow hiss over a much larger rush of gas. The picture's jet
                    // dies in two times sqrt(size) seconds, the recorded roar in three.
                    Add(fuse+jet,at,"Flare",2.4f*size,1.5f/Mathf.Sqrt(size)-1,WreckMetal);
                    Add(fuse+jet,at,"Vent",size,-.46f+.1f*i);
                    jet+=FieldEffects.NextJet(seed,i);
                }
            }
            else Add(fuse,at,"Pressure",2.6f,-.16f);
            Add(fuse+PlateDelay,at,"Armour",thrown ? .675f : .5f,0,WreckMetal,hull);
            if (hull==null) Scatter(tick+fuse/Skirmish.Step,at,null,seed);

            float Fireball(float when,FieldEffects.Aboard contents)
            {
                var fuel=FieldEffects.FuelOf(contents);
                var small=FieldEffects.FuelOf(FieldEffects.Aboard.Fuel);
                var ball=Laws.Fireball(fuel.kilograms);
                float rate=Laws.Fireball(small.kilograms).seconds/ball.seconds;
                float power=Mathf.Pow(fuel.megawatts/small.megawatts,.5f*Slope);
                Add(when,at,"Flare",2.25f*power,rate-1,WreckMetal);
                return ball.metres;
            }

            void Add(float seconds,Vector2 point,string sound,float level,float pitch,int lane=Landing,FieldView.VehicleRig hull=null) =>
                debris.Add((tick+seconds/Skirmish.Step,point,sound,level,pitch,lane,hull,seed));
        }

        // The wreck mesh and its corner contacts can arrive after the loss tick.
        void TurretContacts(float now)
        {
            for (int i=turrets.Count-1;i>=0;i--)
            {
                var t=turrets[i];
                float launch=t.tick+FieldEffects.TossAt(t.seed)/Skirmish.Step;
                var hull=view?.WreckHull(t.key,t.group);
                var way=hull!=null && hull.WreckTick==t.tick ? hull.TurretWay : null;
                float flight=way?.Flight ?? FieldEffects.TossFlight(t.seed);
                float down=launch+flight/Skirmish.Step;
                if (!way.HasValue && now<down) continue;
                turrets.RemoveAt(i);
                var at=way?.At(flight).Ground() ?? view?.TurretLanding(t.model,t.key,t.at,t.facing) ?? t.at;
                debris.Add((down,at,"Pressure",6.7f,-.19f,Landing,null,0));
                // Steel and fittings follow the turret as it rebounds across the deck.
                debris.Add((down+.018f/Skirmish.Step,way?.At(flight+.018f).Ground() ?? at,"Plate",2.2f,-.45f,Landing,null,0));
                debris.Add((down+.047f/Skirmish.Step,way?.At(flight+.047f).Ground() ?? at,"Crash",4.1f,-.19f,Landing,null,0));
            }
        }

        const float WreckLevel=1.85f, PlateDelay=.046f; // Reference tank load and steel arrival, by ear.

        // By the time the plate rings the renderer has solved the fragment arcs.
        // Use the first and last landings. A witnessed wreck outside the view
        // has no arcs, so its fragments fall close to the hull by ear.
        void Scatter(float blast,Vector2 at,FieldView.VehicleRig hull,float seed)
        {
            var pieces=hull?.Fragments;
            if (pieces==null)
            {
                Drop(1.75f+.58f*seed,at,true);
                Drop(2.85f-.35f*seed,at,false);
                return;
            }
            int first=-1,last=-1;
            for (int i=0;i<pieces.Length;i++)
            {
                float hit=pieces[i].Flight.Hit;
                if (hit<=0 || hit>=4) continue;
                if (first<0 || hit<pieces[first].Flight.Hit) first=i;
                if (last<0 || hit>pieces[last].Flight.Hit) last=i;
            }
            if (first<0) return;
            Drop(pieces[first].Flight.Hit,pieces[first].Flight.Contact.Ground(),true);
            if (last!=first) Drop(pieces[last].Flight.Hit,pieces[last].Flight.Contact.Ground(),false);

            void Drop(float delay,Vector2 point,bool sheet) =>
                debris.Add((blast+delay/Skirmish.Step,point,sheet ? "Sheet" : "Clank",
                    sheet ? .57f : .42f,sheet ? -.13f : -.22f,Landing,null,0));
        }

        // Wait in simulation time. Only when a jet, blast or landing happens
        // do we know where the listener is and which walls are still standing.
        void DebrisSounds(FieldCamera rig,float tick,float speed)
        {
            Frame.Each((a:this,rig,tick,speed,last:debris.Count-1),debris.Count,static (x,k) =>
            {
                int i=x.last-k;
                var sound=x.a.debris[i];
                if (x.tick<sound.tick) return;
                x.a.debris.RemoveAt(i);
                var cue=x.a.Locate(x.rig,sound.at,sound.lane,null);
                cue.Sound=sound.sound;
                cue.PitchShift=sound.pitch;
                cue.Gain=cue.ListenerGain*sound.level/BattleBus.FieldGain;
                if (sound.lane==WreckBoom)
                {
                    cue.Charge=BlastCharge.Tank;
                    cue.Scale=sound.level;
                }
                cue.Delay=ShotDelay(cue.Delay,x.tick-sound.tick,x.speed);
                x.a.heard.Add(cue);
                if (sound.hull!=null)
                    x.a.Scatter(sound.tick-PlateDelay/Skirmish.Step,sound.at,sound.hull,sound.seed);
            });
        }

        // The walls hold back the crack of a burst in a room and pass on its push.
        const float Indoors=.51f;
        void Boom(Heard cue)
        {
            cue.Charge=null;
            cue.Lane=Landing;
            Hear(cue,"Pressure",1.2f,.1f);
        }

        void Detonate(FieldCamera rig,in Grenade round)
        {
            var point=round.Landing;
            Ear?.Disturb(point.Ground());
            var cue=Locate(rig,point.Ground(),round.HeavyGround ? Heavy : Grenade,point.y);
            cue.Charge=FieldEffects.GroundBurst(round);
            if (round.HeavyGround)
            {
                GroundImpact(cue,Weapon.Cannon,true,heard);
                return;
            }
            var room=cue.Path.Room;
            cue.Scale=room==null ? 1 : Indoors;
            cue.Debris=Struck(point,out _,out bool roof);
            if (roof) cue.Path.Leave();
            Hear(cue,"Grenade",cue.Scale);
            if (cue.Debris!=null && room==null) Answer(cue);
            if (room==null) return;
            Boom(cue);
            float closest=float.MaxValue;
            int pane=-1;
            for (int i=0;room.HasPort(i);i++)
            {
                if (!room.HasSill(i) || room.WindowLost(i)) continue;
                var at=room.Port(i).World(room.Foundation+room.Floor+room.Storey(i)+room.PortHeight(i));
                float distance=(at-point).sqrMagnitude;
                if (distance>=closest || distance>BlastCharge.Grenade.PressureRadius*BlastCharge.Grenade.PressureRadius) continue;
                closest=distance;
                pane=i;
            }
            if (pane>=0) Glass(rig,room,pane,rattle:true);
        }

        // The glass a stray round has already gone through. The building itself only counts windows that a blast took.
        readonly HashSet<(int house,int post)> shotOut=new();
        // A round that strikes this near the middle of a window goes through its pane, metres.
        const float PaneReach=.8f;
        void Shoot(FieldCamera rig,Structure house,Vector3 point)
        {
            for (int i=0;house.HasPort(i);i++)
            {
                if (!house.HasSill(i) || house.WindowLost(i) || (house.Port(i)-point.Ground()).sqrMagnitude>PaneReach*PaneReach ||
                    Mathf.Abs(house.Foundation+house.Floor+house.Storey(i)+house.PortHeight(i)-point.y)>PaneReach) continue;
                if (shotOut.Add((house.Id,i))) Glass(rig,house,i);
                return;
            }
        }

        void Glass(FieldCamera rig,Structure house,int post,bool rattle=false)
        {
            var at=house.Port(post);
            float height=house.Floor+house.Storey(post)+house.PortHeight(post);
            // On a near blast loose glass strikes the sill, then the street.
            // A direct frame hit breaks the pane at once.
            Hear(Locate(rig,at,Landing,house.Foundation+height),"Pane",rattle ? .014f : .47f);
            var fall=Locate(rig,at,Landing,house.Foundation);
            fall.Delay+=Mathf.Sqrt(2*height/Shell.Gravity);
            Hear(fall,"Shatter",.12f);
        }

        // A building coming down is heard like a blast.
        void Collapses(FieldCamera rig)
        {
            var all = game.Map.Structures;
            if (damage.Length<all.Count) System.Array.Resize(ref damage,all.Count+16);
            // Surveyed walls bump SightRevision on collapse and repair. Appended
            // works can include outposts without a sight shell, so always poll them.
            int first=primed && collapseRevision==game.Map.SightRevision ? surveyedBuildings : 0;
            collapseRevision=game.Map.SightRevision;
            Debug.Assert(first<=all.Count);
            Frame.Each((a:this,rig,first,all),all.Count-first,static (x,k) =>
            {
                var a=x.a;
                int i=x.first+k;
                var house=x.all[i];
                if (house.BuiltBy!=0 && house.BuiltBy!=a.game.Viewer) return;
                var last=a.damage[i];
                // Follow public holes in the facade, including repairs. A shot through
                // an open window and a shot hitting the same frame twice break no glass.
                int panes=0;
                if (!house.Collapsed && house.CanAdapt && house.LostWindows)
                    for (int post=0;house.HasPort(post);post++)
                        if (house.HasSill(post) && house.WindowLost(post)) panes|=1<<post;
                // Wait for a friendly entrance report. Never replay an old
                // breach on first sight, a second squad's report or resume.
                int breach=!house.DoorForced ? 0 : !a.primed ? -1 : last.breach==0 ? a.game.Ticks : last.breach;
                // It sounds as it falls, once the view has worked out how.
                bool down=house.Collapsed && !(a.primed && !last.down && a.view?.Planning(house)==true);
                if (down!=house.Collapsed) a.collapseRevision=-1;
                bool damaged=house.Damaged;
                if (a.primed && damaged && !last.damaged && !house.Collapsed && a.view!=null)
                {
                    var (began,pieces,planning)=a.view.FirstBreak(house);
                    if (planning) { damaged=false; a.collapseRevision=-1; }
                    else if (began is float start && start>=0 && pieces is { Count:>0 })
                        a.Crumble(house,start,pieces);
                }
                a.damage[i]=(down,panes,breach,damaged);
                if (!a.primed) return;
                uint broken=(uint)(panes & ~last.panes);
                for (int post=0;broken!=0;post++,broken>>=1)
                    if ((broken&1)!=0)
                        Frame.Part((a,x.rig,house,post),static y => y.a.Glass(y.rig,y.house,y.post));
                if (down && !last.down) a.Fall(house);
            },static (x,k) => Frame.Of(x.all[x.first+k]));
            primed=true;
        }

        // One contact per falling storey, or the main wall and up to three
        // following slabs. Use the same times and positions as the dust.
        internal static int Landings(Structure house,IReadOnlyList<FieldEffects.Slab> slabs,
            System.Span<(float time,Vector2 at)> hits)
        {
            int count=house.Tower ? Mathf.Clamp(Mathf.RoundToInt(house.Height/Structure.Upstairs),1,hits.Length) : 4;
            if (slabs==null || slabs.Count==0)
            {
                float down=Mathf.Sqrt(2*house.Height/Shell.Gravity);
                for (int i=0;i<count;i++)
                    hits[i]=(house.Tower ? down*Mathf.Sqrt((i+1f)/count) : down+.21f*i+.05f*i*i,house.Center);
                return count;
            }
            float last=0;
            for (int i=0;i<slabs.Count;i++)
                last=Mathf.Max(last,slabs[i].Start+slabs[i].Fall);
            if (last<=0)
            {
                hits[0]=(0,slabs[0].To.Ground());
                return 1;
            }
            for (int i=0;i<count;i++) hits[i]=(-1,default);
            // Each bucket keeps its biggest slab. The visual list is largest
            // first. Equal heights get closer together in time as they fall.
            for (int i=0;i<slabs.Count;i++)
            {
                var piece=slabs[i];
                float t=piece.Start+piece.Fall;
                float u=t/last;
                if (!house.Tower && u<.54f) continue;
                int slot=Mathf.Clamp(Mathf.CeilToInt(house.Tower ? u*u*count : (u-.54f)*count/.46f)-1,0,count-1);
                if (hits[slot].time<0 || t==last) hits[slot]=(t,piece.To.Ground());
            }
            int used=0;
            for (int i=0;i<count;i++)
            {
                if (hits[i].time<0) continue;
                // Keep the last contact that raises the cloud, even for a close pair.
                if (used>0 && hits[i].time-hits[used-1].time<.075f) used--;
                hits[used++]=hits[i];
            }
            return used;
        }

        // A partial break drops real pieces without the roar of the whole building.
        void Crumble(Structure house,float start,IReadOnlyList<FieldEffects.Slab> pieces)
        {
            System.Span<(float time,Vector2 at)> hits=stackalloc (float,Vector2)[12];
            int count=Landings(house,pieces,hits);
            string wall=WallStuff.Of(house).Sound;
            for (int i=0;i<count;i++)
            {
                var hit=hits[i];
                string sound=wall is "Brick" or "Chip" ? (i==0 ? "Brick" : "Loose") : wall;
                debris.Add((start+hit.time/Skirmish.Step,hit.at,sound,.69f/Mathf.Sqrt(count),0,Landing,null,0));
            }
        }

        void Fall(Structure house)
        {
            var (began,slabs)=view?.CollapseTime(house) ?? default;
            if (began==float.NegativeInfinity) return;
            float start=began ?? game.Ticks;
            System.Span<(float time,Vector2 at)> hits=stackalloc (float,Vector2)[12];
            int count=Landings(house,slabs,hits);
            int main=house.Tower ? count-1 : 0;
            var (down,foot)=hits[main];
            string wall=WallStuff.Of(house).Sound;
            Drop(wall,house.Center,.73f,0);
            // CanAdapt ends at collapse. The original shell still determines what falls.
            if (house.Shell==null)
            {
                Drop("Collapse",foot,1,down,Collapse);
                return;
            }

            string skin=Skin(wall);
            // The authored slide crests 1.18 seconds into the take.
            if (down>.05f) Drop(skin+"Slide",house.Center,Sliding,.05f,Landing,Mathf.Clamp(1.18f/(down-.05f),.44f,1.7f)-1);
            for (int i=0;i<count;i++)
            {
                float progress=main>0 ? i/(float)main : 1;
                float weight=house.Tower ? Mathf.Lerp(.22f,1,progress) : Mathf.Pow(.365f,i);
                Drop("Pressure",hits[i].at,3.8f*weight,hits[i].time,Collapse,i>main ? -.1f : Mathf.Lerp(.38f,-.39f,progress));
            }
            Drop("Collapse",foot,2.1f,down,Collapse);
            Drop(skin+"Scatter",foot,.69f,down+.063f);

            void Drop(string sound,Vector2 at,float strength,float delay,int lane=Landing,float pitch=0) =>
                debris.Add((start+delay/Skirmish.Step,at,sound,strength,pitch,lane,null,0));
        }

        void Street(FieldCamera rig,bool cut)
        {
            if (cut || EffectsVolume<=0 || Ear is not { Detailed:true } || rig.AirCenter.HasValue)
            {
                if (street is { Playing:true }) mixer.StopVoice(street);
                nextStreet=lastTime+7;
                return;
            }
            // A quiet street should never reshuffle the next volley.
            bool start=lastTime>=nextStreet || Ear.Bark && street is not { Playing:true };
            if (start)
            {
                nextStreet=lastTime+9+Dice.Roll(ref streetDice)*13;
                if ((!Ear.Bark && (intensity>.5f || Ear.Startled)) || !Ear.StreetPoint(Dice.Roll(ref streetDice),out streetAt,clear:true)) return;
                float pick=Dice.Roll(ref streetDice);
                bool desert=game.Map.Layout.Land.Desert;
                bool dog=Ear.Bark || desert && pick<.49f*(1-Landscape.DaylightFactor);
                string sound=dog ? "Bark" : pick<(desert ? .78f : .47f) ? "Sheet" : "Shutter";
                if (!Ear.Bark && sound==lastStreet) sound=sound=="Sheet" ? "Shutter" : "Sheet";
                lastStreet=sound;
                streetLevel=sound=="Bark" ? .126f : .054f;
                street??=mixer.Create();
                street.Pitch=.91f+.16f*Dice.Roll(ref streetDice);
            }
            else if (street is not { Playing:true }) return;
            var path=Ear.Trace(streetAt);
            street.Gain=streetLevel*Ear.Detail*path.Gain*EffectsVolume;
            street.Pan=path.Pan;
            street.Cutoff=Mathf.Min(path.Cutoff,lastStreet=="Bark" ? 2300 : 7600);
            if (start)
            {
                var bank=takes[lastStreet];
                int take=bank.Order.Next(Dice.Roll(ref streetDice),lastTime);
                mixer.StartVoice(street,bank.Clips[take],0,0,false,route:BattleBus.Route.Battle);
            }
        }

        // The unit the player has picked. He listens for its vehicle, so engine and tyres stand where Slope puts them beside
        // the guns, in a fight too. Every other vehicle stays in the background, or five of them would drone.
        // An MRAP at full pull gives 70 dBA at the ear, a rifle's shot 99 dBA over a second: 29 dB, 9 after Slope.
        internal int Chosen { get; set; }=-1;
        const float Attention=3;

        // Persistent keys, independent of camera range or relative loudness.
        void Gather(FieldCamera rig,float fraction,IReadOnlyList<VisibleEnemy> seen,int inSight,float elapsed)
        {
            foreach (var bed in beds)
            {
                if (bed.Target>0)
                    bed.Phase.Advance(elapsed,bed.Motor.Speed,bed.Motor.GearPitch);
                bed.Target=0;
            }
            landed.Clear();
            float duck=quiet=Mathf.Lerp(1,WideMix.Back,Mathf.Max(intensity,duckPass)*CombatVolume);
            if (Ear!=null) Ear.Aside=quiet;
            mixer.Fighting=Fighting && CombatVolume>0;
            var groups = game.OwnDesk.Units;
            for (int i = 0; i < groups.Count; ++i)
            {
                var g = groups[i];
                if (g.ReportedAt < 0 || g.Safe || g.Stats.Human || g.Reports.IsEmpty) continue;
                var pose = game.FriendlyMotion(g,0,fraction);
                if (view!=null) pose=view.LocalMotion(g,pose);
                if (!pose.Dead && !pose.Recovered) Add(rig,g.Id,g.Stats,pose,duck,game.EquipmentFaction(g));
            }
            for (int i = 0; i < inSight; ++i)
            {
                var enemy=seen[i];
                if (!Profile.Roster[(int)enemy.Role].Human && !enemy.Motion.Dead)
                    Add(rig,-1-enemy.Key,enemy.Stats,enemy.Motion,duck,game.EquipmentFaction(enemy.Key));
            }

            // The visible delivery isn't a roster group.
            // Use the same interpolated movement and offline hold as FieldView.
            var arrival = game.Inbound;
            var truck=Profile.Roster[(int)Role.Hauler];
            if (arrival.Visible)
            {
                Add(rig,int.MaxValue,truck,arrival.Picture(game.Sites[0].Lost,fraction),duck);
            }
        }

        void Add(FieldCamera rig,int key,Profile profile,in Motion pose,float duck,Faction? faction=null)
        {
            if (pose.Health==Condition.Unable) return;
            var role=profile.Family;
            var machine=VehicleLibrary.For(profile,faction??game.Own.Faction);
            if (profile.Helicopter)
            {
                // The hearing rule covers a rotor in the air. One on its pad, or falling, is heard while it is seen.
                var hub=machine.Plates.Rotor;
                if (pose.FlightHeight<=0 || pose.Falling)
                    landed.Add(((pose.Position+pose.Facing*hub.x+Vector2.Perpendicular(pose.Facing)*hub.z)
                        .World(pose.FlightLevel+hub.y),machine.Airframe,pose.RotorPowered));
                // Autorotation keeps the blades turning on the air alone.
                if (!pose.RotorPowered || key>=0 && !game.Teams(game.Viewer)[key].Leader.EngineRunning) return;
            }
            // An aircraft sounds from its mast, over the walls that hide a truck.
            float? mast=profile.Helicopter ? pose.FlightLevel+machine.Plates.Rotor.y : null;
            var (gain,pan,distance,ground)=Place(rig.SoundFocus,pose.Position,mast);
            float detail=1-Perspective(ground,rig.SoundSpan);
            float volume=profile.Helicopter ? BladeGain(machine.Airframe.SourceDb+FlatDb,detail) : machine.Volume;
            float level=gain*volume*air.Engine(machine).Mix(distance,out float cutoff)*(key==Chosen ? Attention : duck);
            if (role==Role.Tank)
            {
                // The hull masks the exhaust until its rear faces the listener.
                float rear=.5f+.5f*Vector2.Dot(pose.Facing,pose.Position-rig.SoundFocus)/Mathf.Max(1,distance);
                cutoff=Mathf.Min(cutoff,Mathf.Lerp(400,1600,rear*rear));
            }
            var body=Trace(pose.Position,mast,height:Laws.EngineHeight);
            bool known=machines.TryGetValue(key,out var bed);
            if (!known)
            {
                if (parked.Count>0) bed=parked.Pop();
                else
                {
                    bed=new Bed { Engine=mixer.Create(), Gear=mixer.Create(), Work=mixer.Create() };
                    beds.Add(bed);
                }
                machines.Add(key,bed);
                bed.Key=key;
                bed.Spec=machine;
                bed.Level=bed.WorkLevel=0;
                bed.Motor=default;
                bed.Loaded=Clip(machine.LoadedEngine);
                bed.Shift=1;
                Start(bed.Engine,Clip(machine.Engine));
                bed.Phase=new FieldFoley.WheelPhase(bed.Engine.Source.Seek);
                Start(bed.Gear,Clip(machine.RunningGear));
                Start(bed.Work,role==Role.Mole ? Clip("Hydraulic") : bed.Turret ? Clip("Turret") : null);
            }
            // The belt lets go of a hull already in earshot, and its run drops from the wheels.
            bool broken=VehicleCrew.Track(pose.Drive);
            if (broken && known && !bed.Broken)
            {
                debris.Add((game.Ticks,pose.Position,"Clank",.91f,-.21f,Landing,null,0));
                debris.Add((game.Ticks+Mathf.Sqrt(2*Laws.EngineHeight/Shell.Gravity)/Skirmish.Step,pose.Position,"Clank",.62f,-.36f,Landing,null,0));
            }
            bed.Broken=broken;
            bed.Target=level*body.Gain;
            bed.Motor.Observe(machine,pose,motionStep,rig.SoundFocus,distance);
            bed.Now=new Rumble
            {
                Role=role,Pan=pan,Cutoff=Mathf.Min(cutoff,body.Cutoff),Presence=detail*(machine.Tracked ? TrackPresence : 1.45f),
                Digging=role==Role.Mole && pose.Pose==Duty.Working
            };
            if (bed.Motor.Speed<=0 || EffectsVolume<=0) return;

            // At district distance leave only the running gear loop. Blend
            // paths, never apply the engine and wheel occlusion in series.
            if (Ear is not { Silent:false }) detail=0;
            ref var wheels=ref bed.Now.Wheels;
            if (detail>0) wheels=Ear.Wheels(pose,machine,detail);
            ref var sound=ref wheels.Sound;
            sound.Gain=Mathf.Lerp(bed.Target,level*sound.Gain,detail);
            sound.Pan=Mathf.Lerp(pan,sound.Pan,detail);
            sound.Cutoff=Mathf.Lerp(bed.Now.Cutoff,Mathf.Min(cutoff,sound.Cutoff),detail);
        }

        void Start(BattleBus.Channel loop,BattleBus.Sound clip,float pan=0,float delay=0,float? offset=null)
        {
            if (clip==null) return;
            loop.Gain=0;
            loop.Pan=pan;
            if (!offset.HasValue)
            {
                loop.Pitch=1;
                float length=clip.Samples!=null ? clip.Length :
                    clip.Clip.loadState==AudioDataLoadState.Loaded ? clip.Clip.length : 0;
                offset=length>0 ? Roll()*length*.95f : 0;
            }
            mixer.StartVoice(loop,clip,delay,offset.Value,true,route:BattleBus.Route.Battle);
        }

        // A flame turns a steady share of its heat into sound, so its pressure goes with the root of its power: it starts as a
        // crackle and grows into a roar. Fires bigger than a car's keep Slope of the rest, as all loud things here do.
        internal static float FireLevel(float megawatts)
        {
            float cars=megawatts/FieldEffects.FuelOf(FieldEffects.Aboard.Fuel).megawatts;
            return .08f*Mathf.Pow(cars,cars<1 ? .5f : .5f*Slope);
        }

        // Each loop stays with the source nearest to where it last was, so none jumps across when another drops out.
        void Loops<T>(FieldCamera rig,IReadOnlyList<T> sources,System.Func<T,(Vector3 at,float level)> of,string clip,
            List<Loop> loops,float dt,bool cut)
        {
            foreach (var loop in loops) loop.Heard=false;
            int count=sources?.Count??0;
            for (int i=0;i<count;i++)
            {
                var (point,level)=of(sources[i]);
                Loop near=null,free=null;
                float best=RotorRoom*RotorRoom;
                foreach (var loop in loops)
                {
                    if (loop.Heard) continue;
                    if (!loop.Voice.Playing) { free??=loop; continue; }
                    float gap=(loop.Point-point).sqrMagnitude;
                    if (gap<best) { best=gap; near=loop; }
                }
                near??=free;
                if (near==null) loops.Add(near=new Loop { Voice=mixer.Create() });
                near.Point=point;
                near.Heard=true;
                var voice=near.Voice;
                if (!voice.Playing) Start(voice,Clip(clip));
                var at=point.Ground();
                var (gain,pan,distance,_) = Place(rig.SoundFocus,at,point.y);
                var path=Trace(at,point.y);
                float target=gain*path.Gain*level*quiet*EffectsVolume;
                voice.Pan=pan;
                voice.Cutoff=Mathf.Min(AirCutoff(distance),path.Cutoff);
                voice.Gain=cut || EffectsVolume<=0 ? target : Mathf.MoveTowards(voice.Gain,target,dt*.8f);
            }
            // A loop whose source is gone fades where it was.
            foreach (var loop in loops)
            {
                var voice=loop.Voice;
                if (loop.Heard || !voice.Playing) continue;
                voice.Gain=cut || EffectsVolume<=0 ? 0 : Mathf.MoveTowards(voice.Gain,0,dt*.8f);
                if (voice.Gain==0) mixer.StopVoice(voice);
            }
        }

        void Beat(FieldCamera rig,float fraction,float dt,bool cut)
        {
            game.Helicopters.Audible(fraction,aloft);
            foreach (var b in blades) b.Heard=false;
            foreach (var (point,hz,db) in aloft)
                if (Rotor(point,hz,db,true) is { } b) Turn(rig,b,point,db,1,dt,cut);
            foreach (var (point,craft,powered) in landed)
                if (Rotor(point,craft.BeatHz,craft.SourceDb+FlatDb,powered) is { } b)
                    Turn(rig,b,point,craft.SourceDb+FlatDb,craft.Spin(b.Spin,powered,motionStep),dt,cut);
            foreach (var b in blades)
            {
                if (b.Heard || !b.Voice.Playing) continue;
                b.Voice.Gain=cut ? 0 : Mathf.MoveTowards(b.Voice.Gain,0,dt*.8f);
                if (b.Voice.Gain==0) mixer.StopVoice(b.Voice);
            }
        }

        // Stay with the nearest rotor of the same beat, so a second aircraft never
        // bends the pitch of the first. A rotor nobody heard turning has no run-down.
        Blades Rotor(Vector3 point,float hz,float db,bool turning)
        {
            Blades near=null,free=null;
            float best=RotorRoom*RotorRoom;
            foreach (var b in blades)
            {
                if (b.Heard) continue;
                if (!b.Voice.Playing) { free??=b; continue; }
                float gap=(b.Point-point).sqrMagnitude;
                if (b.Hz==hz && gap<best) { best=gap; near=b; }
            }
            if (near==null && turning)
            {
                near=free;
                if (near==null) blades.Add(near=new Blades { Voice=mixer.Create() });
                bool slap=hz*hz<SlapHz*BladeHz;
                near.Point=point;
                near.Hz=hz;
                near.Db=db;
                near.Recorded=slap ? SlapHz : BladeHz;
                near.Shift=near.Spin=1;
                Start(near.Voice,Clip(slap ? "RotorSlap" : "RotorBlades"));
            }
            if (near!=null) near.Heard=true;
            return near;
        }

        void Turn(FieldCamera rig,Blades b,Vector3 point,float db,float spin,float dt,bool cut)
        {
            var at=point.Ground();
            var (gain,pan,distance,ground)=Place(rig.SoundFocus,at,point.y);
            var path=Trace(at,point.y);
            // Only its own way counts towards the pitch, never a camera pan.
            float closing=motionStep>0 && distance>0 ?
                Vector3.Dot(point-b.Point,rig.SoundFocus.World(listenerY)-point)/(distance*motionStep) : 0;
            if (motionStep>0) b.Shift=Mathf.Lerp(b.Shift,SoundSpeed/(SoundSpeed-Mathf.Clamp(closing,-50,50)),1-Mathf.Exp(-dt*9));
            b.Point=point;
            b.Spin=spin;
            b.Db=cut ? db : Mathf.MoveTowards(b.Db,db,dt*Collective);
            // The noise grows as the sixth power of the tip speed and its pitch as the speed (NASA TN D-7623).
            float transmission=air.Rotor.Mix(distance,out float cutoff);
            float target=spin>0 ? gain*transmission*path.Gain*quiet*EffectsVolume*
                BladeGain(b.Db+60*Mathf.Log10(spin),1-Perspective(ground,rig.SoundSpan)) : 0;
            var voice=b.Voice;
            voice.Pan=cut ? pan : Mathf.MoveTowards(voice.Pan,pan,dt*8);
            voice.Pitch=Mathf.Max(.05f,b.Hz*spin/b.Recorded)*b.Shift;
            voice.Cutoff=Mathf.Min(cutoff,path.Cutoff);
            voice.Gain=cut || EffectsVolume<=0 ? target : Mathf.MoveTowards(voice.Gain,target,dt*.8f);
            if (target==0 && voice.Gain==0) mixer.StopVoice(voice);
        }

        internal enum SignalGroup { None, Reply, Result, Alert, Loss }

        // Threats rise, losses fall. The longer, lower pair is headquarters.
        // The desk ranks the news. Here it only gets its sound.
        internal static (int rank,DeskUpdate tone,float pitch,Say? about,float level,SignalGroup group) Warning(DeskUpdate kind,Preferences prefs=null)
        {
            float alert=.7f*(prefs?.Alerts.Factor ?? 1);
            float result=prefs?.Results.Factor ?? 1;
            int rank=CommandPost.Severity(kind);
            return kind switch
            {
                DeskUpdate.UnderFire => (rank,kind,1,Say.TakingFire,alert,SignalGroup.Alert),
                DeskUpdate.Pinned => (rank,DeskUpdate.UnderFire,1.12f,Say.Pinned,alert,SignalGroup.Alert),
                DeskUpdate.Hull => (rank,DeskUpdate.UnderFire,.92f,Say.Hit,alert,SignalGroup.Alert),
                // The banks have no weather or aircraft words. Pair the notice with the existing warning signals.
                DeskUpdate.Intercepted or DeskUpdate.EnemyWork => (CommandPost.Severity(DeskUpdate.UnderFire),DeskUpdate.Received,1,null,alert,SignalGroup.Alert),
                DeskUpdate.DustWall => (CommandPost.Severity(DeskUpdate.UnderFire),DeskUpdate.Built,1,null,alert,SignalGroup.Alert),
                DeskUpdate.EnemyAircraft => (CommandPost.Severity(DeskUpdate.SiteOverrun),DeskUpdate.UnderFire,1,null,alert,SignalGroup.Alert),
                DeskUpdate.SiteOverrun => (rank,DeskUpdate.UnderFire,.84f,null,alert,SignalGroup.Alert),
                DeskUpdate.DroneLost => (CommandPost.Severity(DeskUpdate.SiteOverrun),DeskUpdate.ManDown,.8f,null,alert,SignalGroup.Alert),
                DeskUpdate.ManDown => (rank,kind,1,Say.ManDown,alert,SignalGroup.Alert),
                DeskUpdate.Missile or DeskUpdate.Duel => (rank,DeskUpdate.UnderFire,1.25f,Say.Duel,alert,SignalGroup.Alert),
                DeskUpdate.Destroyed or DeskUpdate.Abandoned or DeskUpdate.Disabled or DeskUpdate.SquadLost =>
                    (rank,DeskUpdate.ManDown,.8f,Say.Gone,alert,SignalGroup.Alert),
                DeskUpdate.SiteLost => (rank,DeskUpdate.TownLost,1.25f,null,alert,SignalGroup.Alert),
                DeskUpdate.TownLost => (rank,kind,1,null,alert,SignalGroup.Loss),
                DeskUpdate.HeadquartersLost => (rank,DeskUpdate.TownLost,.75f,null,alert,SignalGroup.Loss),
                DeskUpdate.EnemyDestroyed => (0,DeskUpdate.TownTaken,1.25f,null,.34f*result,SignalGroup.Result),
                DeskUpdate.EnemyDroneDown => (0,DeskUpdate.TownTaken,1.25f,null,.34f*result,SignalGroup.Result),
                DeskUpdate.EnemyAbandoned => (0,DeskUpdate.TownTaken,1.12f,null,.3f*result,SignalGroup.Result),
                DeskUpdate.EnemyDisabled => (0,DeskUpdate.Built,1.25f,null,.26f*result,SignalGroup.Result),
                DeskUpdate.Impact or DeskUpdate.EnemyDown => (0,DeskUpdate.Built,1.12f,null,.2f*result,SignalGroup.Result),
                DeskUpdate.Received => (0,kind,1,Say.Ack,.31f*(prefs?.Orders.Factor ?? 1),SignalGroup.Reply),
                DeskUpdate.Refused => (0,kind,1,Say.Unable,.5f*(prefs?.Errors.Factor ?? 1),SignalGroup.Reply),
                // Only a sound, nothing seen: it takes no warning's place and hushes none.
                DeskUpdate.EngineHeard => (0,DeskUpdate.Received,1,null,.28f*(prefs?.Alerts.Factor ?? 1),SignalGroup.Result),
                DeskUpdate.CrewHome => (0,DeskUpdate.Built,1,Say.Home,.4f*result,SignalGroup.Result),
                DeskUpdate.TownTaken => (0,kind,1,null,.4f*result,SignalGroup.Result),
                DeskUpdate.EnemySurrender => (0,DeskUpdate.TownTaken,1.12f,null,.34f*result,SignalGroup.Result),
                DeskUpdate.Built => (0,kind,1,null,.18f*result,SignalGroup.Result),
                _ => default
            };
        }

        // Many reports can land between frames at 4x. Retain the worst in
        // each group, without making a queue that can outlive the news.
        internal void Report(DeskUpdate kind,Vector2 at,int unit=-1)
        {
            var cue=(kind,at,unit,Now);
            var signal=Warning(kind);
            // The crew is on the net at this moment. The ring comes with its call, and a tone would only hold that up.
            if (signal.about==Say.Duel && Voices!=null && SquadVoices.Volume>0) Sound(kind,at,unit);
            else if (signal.rank>0)
            {
                if (signal.rank>=Warning(alert.kind).rank) alert=cue;
            }
            else if (signal.group==SignalGroup.Reply)
            {
                if (kind>=reply.kind) reply=cue;
            }
            else if (signal.group==SignalGroup.Result)
            {
                // The bigger the news, the fuller its tone. Nothing takes a waiting town's place.
                if (kind==DeskUpdate.TownTaken || result.kind!=DeskUpdate.TownTaken && signal.level>=Warning(result.kind).level) result=cue;
                if (kind==DeskUpdate.EnemyDestroyed) Voices?.Praise(unit,at);
            }
        }

        // The news of the fighting that has just sounded, or that the eye had already. The interface answers it with one ring.
        internal (DeskUpdate kind,Vector2 at,int unit)? Sounded { get; private set; }
        float soundedAt;
        internal float SinceSignal => Now-soundedAt;
        void Sound(DeskUpdate kind,Vector2 at,int unit)
        {
            if (CommandPost.Severity(kind)==0 && !FieldHud.GoodNews(kind)) return;
            Sounded=(kind,at,unit);
            soundedAt=Now;
        }

        internal static bool SignalExpired(DeskUpdate kind,float age) => Warning(kind).group switch
        {
            SignalGroup.Loss => false,
            SignalGroup.Reply => age>1,
            _ => age>3
        };

        // Keep the cards and history intact. In one fight a warning gives way only to worse news. News from elsewhere waits
        // for the tone to end and then sounds, as do the two nobody speaks of. Lost ground is always announced, even in view.
        bool HearAlert(FieldCamera rig)
        {
            var signal=Warning(alert.kind);
            if (signal.group==SignalGroup.Loss) return true;
            if (lastTime<lastAlert.until && signal.rank<=Warning(lastAlert.kind).rank &&
                alert.kind is not (DeskUpdate.EnemyAircraft or DeskUpdate.SiteOverrun) &&
                (alert.at-lastAlert.at).sqrMagnitude<CommandPost.FightReach*CommandPost.FightReach) return false;
            if (!signal.about.HasValue) return true;
            var point=rig.Lens.WorldToViewportPoint(alert.at.World(game.Map.Elevation(alert.at)));
            return point.z<=0 || point.x<0 || point.x>1 || point.y<0 || point.y>1;
        }

        void Radio(FieldCamera rig)
        {
            if (alert.kind!=DeskUpdate.None && (prefs?.Alerts.Enabled==false || !HearAlert(rig)))
            {
                Sound(alert.kind,alert.at,alert.unit);
                alert=default;
            }
            if (lastTime<nextReply && reply.kind==DeskUpdate.Received) reply=default;
            // A town is too big a moment to drop for a kill tone just played.
            if (lastTime<nextResult && result.kind!=DeskUpdate.TownTaken) result=default;
            if (radio.isPlaying) return;
            ref var cue=ref (alert.kind!=DeskUpdate.None ? ref alert : ref (reply.kind!=DeskUpdate.None ? ref reply : ref result));
            var (kind,at,unit,since)=cue;
            bool reminder=kind==DeskUpdate.None;
            if (reminder)
            {
                if (prefs?.Alerts.Enabled==false || Voices?.Unheard() is not { } team) return;
                (kind,at,unit,since)=(DeskUpdate.UnderFire,team.Position,team.Id,Now);
            }
            var (_,tone,pitch,about,level,group)=Warning(kind,prefs);
            if (level<=0 || SignalExpired(kind,lastTime-since)) { cue=default; return; }
            var clip=signals[tone];
            if (Voices!=null && !reminder)
            {
                float seconds=clip.length/pitch;
                var access=about is Say say ? Voices.Signal(unit,say,seconds) : Voices.Signal(at,group==SignalGroup.Loss,seconds);
                if (access==SquadVoices.Headset.Busy) return;
                if (access==SquadVoices.Headset.Told) { cue=default; return; }
            }
            cue=default;
            if (unit>=0 && group==SignalGroup.Alert) Voices?.Signalled(unit);
            if (reminder) level*=.5f;
            else if (group==SignalGroup.Reply) nextReply=lastTime+.5f;
            else if (group==SignalGroup.Result) nextResult=lastTime+1;
            // A lost scout drone is heard over fire reports, and holds no warning back after it.
            else if (kind!=DeskUpdate.DroneLost) lastAlert=(kind,at,lastTime+15);
            playingSignal=kind;
            Sound(kind,at,unit);
            radio.clip=clip;
            radio.pitch=pitch;
            radio.panStereo=Pan(at-rig.SoundFocus);
            radio.volume=level;
            radio.Play();
            if (kind is DeskUpdate.TownTaken or DeskUpdate.TownLost)
            {
                mixer.Hush(MomentHush);
                Ear?.Clear(lastTime);
            }
        }

        internal static float ListenerScale(float gain,float original,bool protectedCue)
        {
            float reference=Mathf.Max(MinimumReference,original);
            return gain>=reference ? 1 : Mathf.Max(protectedCue ? .8f : 0,gain/reference);
        }

        void Fade(Playing p)
        {
            Debug.Assert(p.Path!=null && p.Path!=anonymous && p!=fading);
            p.Path.Settled=false;
            p.NextFade=fading;
            fading=p;
        }

        void FollowPaths(float time,float dt,bool cut,in ListenerMove move)
        {
            var (focus,span,_,detailed)=lastListener;
            foreach (var entry in direct)
            {
                var path=entry.Value;
                var at=entry.Key.at;
                float pan=path.Pan;
                bool aim=false,retune=false,placeChanged=move.RangeChanged;
                if (move.Retrace)
                {
                    float through=path.Acoustic.Gain, barrier=path.Acoustic.Cutoff;
                    // Zoom changes the mix, but the ray still crosses the same banks and walls.
                    if (!entry.Key.incoming)
                    {
                        if (move.ZoomOnly) Ear.ApplyZoom(ref path.Acoustic);
                        else if (detailed) Ear.Retrace(at,path.Elevation,ref path.Acoustic);
                        else path.Acoustic=new FieldAcoustics.Path { Gain=1, Cutoff=22000 };
                    }
                    aim=through!=path.Acoustic.Gain;
                    // A wall edit still needs a ray, but usually leaves the listener mix intact.
                    placeChanged|=path.Cutoff==0 || barrier!=path.Acoustic.Cutoff;
                }
                if (placeChanged)
                {
                    var place=Place(focus,at,path.Elevation);
                    float cutoff=Tone(place.distance,path.Acoustic);
                    // ListenerScale is exactly one above every layer's reference gain.
                    float gain=Mathf.Min(place.gain,path.MaxReference);
                    aim|=path.Cutoff==0 || path.Gain!=gain;
                    retune=path.Cutoff!=cutoff;
                    path.Gain=gain;
                    path.Cutoff=cutoff;
                    pan=place.pan;
                }
                else if (move.Turned) pan=Pan(at-focus);

                // Unrelated wall edits and turns beyond the stereo edge can leave
                // the entire group unchanged. Sweeps and unfinished fades still tick.
                bool panHeld=path.Settled && pan==path.Pan;
                if (panHeld && !aim && !retune && !move.VolumeChanged)
                {
                    var first=path.First;
                    Debug.Assert(first.Duration==0 && first.Level==first.Target && first.Voice.Pan==pan && first.Voice.Cutoff==path.Cutoff);
                    continue;
                }
                path.Settled=path.Cutoff>0;
                path.Pan=pan;
                for (var p=path.First;p!=null;p=p.Next)
                {
                    var voice=p.Voice.Source;
                    if (retune) voice.Cutoff=path.Cutoff;
                    if (aim) p.Aim(path.Gain,pan,path.Acoustic);
                    else if (!panHeld && (move.Retrace || move.Turned)) p.Pan=pan;
                    // A wall or glide can change the tone without moving a settled layer.
                    if (panHeld && !move.VolumeChanged && p.Level==p.Target) continue;
                    if (p.Duration>0)
                    {
                        path.Settled=false;
                        if ((move.Retrace || move.Turned) && p.Cue.Lane!=Incoming && (p.Cue.Lane==Pass || p.Cue.Segment!=default))
                            p.Cue.Sweep(listenerRight,span,p.Pan);
                    }
                    FollowListener(p,voice,time,dt,cut,move.VolumeChanged,voice.Started);
                }
            }
        }

        void FollowListener(Playing p,BattleBus.Voice voice,float time,float dt,bool cut,bool volumeChanged,bool started)
        {
            bool snap=cut || !started;
            if (p.Level!=p.Target || volumeChanged)
            {
                p.Level=snap ? p.Target : Mathf.MoveTowards(p.Level,p.Target,p.Initial*dt*10);
                voice.Gain=p.Level*CombatVolume*p.Share;
            }
            if (p.Duration==0 && snap)
            {
                // Stationary sources have an already bounded centre pan and no sweep to resume.
                voice.Pan=p.Pan;
                return;
            }
            float pan=p.Pan;
            bool swept=true;
            if (p.Duration>0 && p.Cue.Lane==Incoming)
            {
                // A speed change can seek forward through the recording. Its
                // played position still reaches the landing on the last sample.
                float elapsed=started ? (float)(voice.Cursor/voice.Sound.Rate)-p.Cue.Offset : 0;
                float left=1-Mathf.Clamp01(elapsed/p.Duration);
                pan=Pan(p.Cue.At-lastListener.focus-p.Cue.Segment*left);
                swept=left==0;
            }
            else if (p.Duration>0)
            {
                ref readonly var sound=ref p.Cue;
                float progress=started ? (time-p.Start)*voice.Pitch/p.Duration : 0;
                swept=progress>=1;
                float sweep=swept ? sound.EndPan : progress<=0 ? sound.Pan : Mathf.SmoothStep(sound.Pan,sound.EndPan,progress);
                pan+=sweep-sound.CenterPan;
                pan=Mathf.Clamp(pan,-.92f,.92f);
            }
            float old=voice.Pan;
            if (old!=pan) voice.Pan=old=snap ? pan : Mathf.MoveTowards(old,pan,dt*20);
            if (!swept || old!=pan || p.Level!=p.Target) Fade(p);
        }

        void StopLayer(BattleBus.Channel layer,float blend=1)
        {
            if (layer is not { Playing:true }) return;
            layer.Gain=Mathf.Lerp(layer.Gain,0,blend);
            if (layer.Gain<.0001f) mixer.StopVoice(layer);
        }

        void StopWheels(Bed bed,float blend=1)
        {
            bed.Gear.Gain=Mathf.Lerp(bed.Gear.Gain,0,blend);
            StopLayer(bed.Road,blend);
            StopLayer(bed.Stone,blend);
            StopLayer(bed.Reflection,blend);
        }

        void RollWheels(Bed bed,float blend,float reflectionBlend,float ring)
        {
            ref readonly var now=ref bed.Now;
            ref readonly var tread=ref now.Wheels;
            var path=tread.Sound;
            if (bed.Target==0 || path.Gain==0)
            {
                // A momentary halt should not restart every surface loop.
                StopWheels(bed,bed.Target>0 && EffectsVolume>0 ? ring : 1);
                return;
            }
            var gear=bed.Gear;
            float level=path.Gain*bed.Motor.Rolling*EffectsVolume;
            // Soft ground damps gravel clicks but the links still hit the sprocket.
            float amount=1-(bed.Spec.Tracked ? .13f : .32f)*tread.Soft;
            float grit=1-tread.Soft;
            float cutoff=Mathf.Min(path.Cutoff,Mathf.Lerp(bed.Spec.Tracked ? 4800 : 950,22000,grit*grit));
            gear.Pan=gear.Gain==0 ? path.Pan : Mathf.Lerp(gear.Pan,path.Pan,blend);
            gear.Cutoff=cutoff;
            gear.Gain=Mathf.Lerp(gear.Gain,level*amount,blend);
            gear.Pitch=Mathf.Lerp(gear.Pitch,bed.Motor.GearPitch*bed.Shift,blend);
            // Contact changes under each wheel or belt. Crossfade at a road edge.
            Layer(ref bed.Stone,Clip("RollingStone"),tread.Rubble*.83f,path.Pan,gear.Pitch,path.Cutoff);
            Layer(ref bed.Road,Clip("RollingRoad"),tread.Road*(bed.Spec.Tracked ? .36f : .8f),path.Pan,gear.Pitch,path.Cutoff);

            // A diffuse, darker copy of continuous tread noise from the
            // strongest wall. Keep it off the combat-only impulse return.
            Layer(ref bed.Reflection,gear.Source.Sound,path.Echo*amount,path.EchoPan,gear.Pitch,
                Mathf.Min(3600,cutoff*.72f),path.Delay,reflectionBlend);

            void Layer(ref BattleBus.Channel layer,BattleBus.Sound sound,float weight,float pan,float pitch,float tone,float delay=0,float? fade=null)
            {
                float gain=level*weight, step=fade ?? blend;
                if (gain==0) { StopLayer(layer,step); return; }
                if (sound==null) return;
                layer??=mixer.Create();
                if (!layer.Playing) Start(layer,sound,pan,delay,bed.Phase.Seek(sound.Length));
                layer.Gain=Mathf.Lerp(layer.Gain,gain,step);
                layer.Pan=Mathf.Lerp(layer.Pan,pan,blend);
                layer.Pitch=pitch;
                layer.Cutoff=tone;
            }
        }

        void Park(Bed bed)
        {
            machines.Remove(bed.Key);
            bed.Key=int.MinValue;
            StopWheels(bed);
            StopLayer(bed.Pull);
            StopLayer(bed.Brake);
            mixer.StopVoice(bed.Engine);
            mixer.StopVoice(bed.Gear);
            mixer.StopVoice(bed.Work);
            parked.Push(bed);
        }

        void UpdateMachines(float dt,bool cut)
        {
            // Shorter crossings at fast forward need a quicker crossfade,
            // but the motor and tyre recordings keep their natural pitches.
            float blend=cut ? 1 : 1-Mathf.Exp(-dt*22*Mathf.Max(1,lastSpeed));
            float reflectionBlend=cut ? 1 : 1-Mathf.Exp(-dt/.075f);
            foreach (var bed in beds)
            {
                if (bed.Key==int.MinValue) continue;
                // Never follow an enemy into fog, even for a fading tail.
                if (bed.Target==0 && (bed.Key<0 || bed.Level==0))
                {
                    Park(bed);
                    continue;
                }
                if (bed.Target==0) bed.Motor=default;
                float ring=bed.Motor.Settle(bed.Spec,dt,cut);
                var motor=bed.Motor;
                float presence=1+bed.Now.Presence*Mathf.Clamp01(motor.Rolling/.55f);
                bed.Target*=presence;
                bed.Now.Wheels.Sound.Gain*=presence;
                bed.Level = cut ? bed.Target : Mathf.MoveTowards(bed.Level,bed.Target,dt*(bed.Target > bed.Level ? 1.2f : 2.5f));
                bed.WorkLevel = bed.Now.Role==Role.Mole
                    ? Mathf.MoveTowards(bed.WorkLevel,bed.Now.Digging ? .7f : 0,dt*2)
                    : Mathf.Lerp(bed.WorkLevel,(bed.Spec.OpenGun ? .07f : .25f)*bed.Motor.Traverse,blend);
                float lift = bed.Level*EffectsVolume;
                bed.Shift=Mathf.Lerp(bed.Shift,motor.Shift>0 ? motor.Shift : 1,blend);
                float gas=motor.Throttle,load=motor.Pull;
                float pitch=Mathf.Lerp(bed.Spec.IdlePitch,bed.Spec.FullPitch,gas)*bed.Shift;
                float level=lift*(Ear?.Background ?? 1);
                Laws.EngineDb(bed.Spec,gas,load,motor.Rolling,out float engine,out float pull,level);
                if (bed.Spec.Airframe.Radius>0) engine=level;
                bed.Engine.Gain=engine;
                bed.Engine.Pitch=pitch;
                bed.Work.Gain = lift*bed.WorkLevel;
                if (bed.Turret) bed.Work.Pitch=Mathf.Lerp(.76f,1.13f,bed.Motor.Traverse);
                bed.Engine.Pan = bed.Work.Pan = cut ? bed.Now.Pan : Mathf.MoveTowards(bed.Engine.Pan,bed.Now.Pan,dt*8);
                bed.Engine.Cutoff=bed.Work.Cutoff=bed.Now.Cutoff;
                if (load*lift>.0001f)
                {
                    bed.Pull??=mixer.Create();
                    if (!bed.Pull.Playing) Start(bed.Pull,bed.Loaded);
                    bed.Pull.Gain=Mathf.Lerp(bed.Pull.Gain,pull,blend);
                    bed.Pull.Pitch=pitch;
                    bed.Pull.Pan=bed.Engine.Pan;
                    bed.Pull.Cutoff=bed.Engine.Cutoff;
                }
                else StopLayer(bed.Pull,blend);
                if (motor.Brake && !cut && lift>0)
                {
                    bed.Brake??=mixer.Create();
                    var brakes=takes["Brake"];
                    bed.Brake.Pitch=bed.Spec.Tracked ? .81f : 1.18f;
                    mixer.StartVoice(bed.Brake,brakes.Clips[Pick(brakes,lastTime)],0,0,false,route:BattleBus.Route.Battle);
                }
                if (bed.Brake is { Playing:true })
                {
                    bed.Brake.Gain=.26f*lift;
                    bed.Brake.Pan=bed.Engine.Pan;
                    bed.Brake.Cutoff=bed.Engine.Cutoff;
                }
                RollWheels(bed,blend,reflectionBlend,bed.Spec.Tracked ? ring : blend);
            }
        }
    }
}
