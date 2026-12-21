using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The camera hears reports, close passes and landings separately. It reads the
    // same records as the tracers and dust, so a sound never tells more than the
    // picture: an unseen rifle is heard only where its rounds land, and its
    // report comes from no particular side. Loudness and side follow the view:
    // near the middle of the screen and zoomed in is loud, the far side of the
    // district a murmur. FieldFoley supplements the Art/sounds.py recordings.
    //
    // Each report blends a close take into its distant counterpart as
    // the camera pulls away. Both share a single delayed event on the
    // -6 dBFS combat bus, and both tails can finish.
    //
    // Engines and tracks are a bed under all of it. Visible machines each
    // get a set of loops whose pitch and
    // level follow their speed, faded in and out as they come and go, and
    // quieter zoomed out and under heavy fighting. Buildings that fall
    // rumble, wrecks crackle, and the radio squelches on new messages.
    public sealed class FieldAudio
    {
        // Mix classes, not slot ranges. No class owns or preempts a voice.
        const int Pass=1, Landing=2, Heavy=3, Grenade=4, Collapse=5,
            Incoming=6, Blast=7, WreckBoom=8, WreckMetal=9;
        internal const float IncomingSeconds = 1.6f;
        const float AnonymousDelay=.6f;
        readonly double epoch=AudioSettings.dspTime;
        float lastSpeed=1;
        float landedTo, lastFraction, motionStep;
        const float Bus = .36f;
        readonly float districtDistance;
        // Levels the player chose, 0 to 1: weapons and blasts, and machines,
        // fires and the radio. The settings screen puts "Combat volume" and
        // "Effects volume" sliders next to master volume and writes them here.
        public static float CombatVolume = 1, EffectsVolume = 1;
        // Keep the full mix running when checks silence the output device.
        internal static float MasterVolume = 1;
        readonly Skirmish game;
        readonly FieldView view;
        readonly BattleBus mixer;
        // A glide moves the listener, never a report's origin. Bind its layers
        // once and refresh only the shared direct path on each listener change.
        sealed class Direct
        {
            public Playing First;
            public FieldAcoustics.Path Acoustic;
            public float Elevation;
            public float Gain, Pan, Cutoff;
            public bool Settled;

            public void Add(Playing p)
            {
                Debug.Assert(p.Path==null && p.Previous==null && p.Next==null);
                // A fresh layer still has its own launch mix until the next retrace.
                Settled=false;
                Cutoff=0;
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
            public Heard Cue;

            public void Aim(float gain,float pan,float through)
            {
                // Cap distance gain at the original range, independently of
                // walls the listener can move behind or out from under.
                Target=Initial*ListenerScale(gain,Cue.ListenerGain,Cue.Lane is Incoming or Blast);
                if (Cue.Lane is not (Incoming or Blast or WreckBoom or WreckMetal)) Target*=through;
                Pan=pan;
            }
        }
        (Vector2 focus,float span,Vector2 right,bool detailed) lastListener;
        Vector2 listenerRight;
        float heightSq, panWidth, lastVolume;
        readonly List<Playing> playing=new();
        Playing fading;
        readonly Stack<Playing> free=new();
        readonly Dictionary<(Vector2 at,float? elevation,bool incoming),Direct> direct=new(128);
        readonly Stack<Direct> sparePaths=new();
        readonly Direct anonymous=new();
        readonly Dictionary<int,(Heard cue,Playing player)> warnings=new();
        // Contact can change in place and whole ticks expire together. Only a
        // witnessed round that has yet to pass carries its last tip forward.
        Dictionary<(int tick,int ordinal),Vector3> flying=new(), nextFlying=new();
        readonly List<Bed> beds=new();
        internal int Requested { get; private set; }
        internal int Scheduled { get; private set; }
        internal int PeakOverlap { get; private set; }
        internal int Rendered => mixer.Rendered;
        internal int ActiveMachines => machines.Count;
        internal int ActiveWarnings => warnings.Count;
        internal int ActivePaths => direct.Count;
        internal IEnumerable<BattleBus.Voice> PlayingSounds
        {
            get { foreach (var p in playing) if (p.Voice.Playing && p.Voice.Started) yield return p.Voice.Source; }
        }
        readonly AudioSource radio,drafting;
        readonly Preferences prefs;
        double nextDetent,nextTurn;
        readonly List<BattleBus.Channel> fires=new();
        int activeFires;
        // One lookup per event, including both decoded layers and their shuffles.
        sealed class Takes
        {
            public BattleBus.Sound[] Clips;
            public TakeOrder Order;
            public Takes Far;
        }
        readonly Dictionary<string,Takes> takes=new();
        readonly List<Heard> heard = new List<Heard>(128);
        internal FieldAcoustics Ear;
        readonly Dictionary<int,Bed> machines=new();
        readonly Stack<Bed> parked=new();
        readonly List<VisibleEnemy> filtered = new(64);
        bool[] fallen;
        readonly int surveyedBuildings;
        int collapseRevision;
        uint dice = 0x9e3779b9;
        int heardTo, radioSerial, losses, bursts, finished;
        bool primed, radioPrimed, skipped;
        float lastTime, intensity, quiet = 1, duckPass, squelch, lastEffects;

        // How hard the fighting is around the middle of the view, 0 to 1.
        public float Intensity => intensity;

        internal struct Heard
        {
            public string Sound;
            public bool Distant;
            public int Lane, Explosion, Round;
            public float Gain, Pan, EndPan, Distance, Ground, Delay, Offset, ListenerGain, CenterPan, PitchShift;
            public FieldAcoustics.Path Path;
            public Vector2 At;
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
            public float Pan, Cutoff, Speed;
            public bool Digging, Wheeled;
            public FieldAcoustics.WheelContact Wheels;
        }

        internal struct Motor
        {
            bool sampled;
            float hull, ring, pace;
            internal float Traverse, SpeedFraction, Load;
            internal float GearPitch => Mathf.Lerp(.55f,1.25f,SpeedFraction);

            internal void Observe(VehicleSpec profile,in Motion pose,float seconds)
            {
                float gauge=profile.Tracked ? profile.HalfTrack : 0;
                float top=Mathf.Max(.5f,profile.Speed);
                bool turret=profile.Gun!=null;
                if (gauge==0)
                {
                    SpeedFraction=Mathf.Clamp01(pose.Speed/top);
                    Load=Mathf.Clamp01(SpeedFraction+Mathf.Abs(pose.Turn)*.2f);
                    if (!turret) return;
                }

                bool continuous=sampled && seconds>0;
                sampled=true;
                float heading=Mathf.Atan2(pose.Facing.x,pose.Facing.y)*Mathf.Rad2Deg;
                if (turret)
                {
                    // A gun holding its world bearing still turns on a pivoting hull.
                    float yaw=Mathf.Atan2(pose.TurretFacing.x,pose.TurretFacing.y)*Mathf.Rad2Deg-heading;
                    float slew=continuous ? Mathf.Abs(Mathf.DeltaAngle(ring,yaw))/seconds : 0;
                    Traverse=Mathf.InverseLerp(.5f,profile.Gun.Traverse,slew);
                    ring=yaw;
                }
                if (gauge==0) return;

                // Mean absolute belt speed, including opposite runs during a pivot.
                float pivot=continuous ? Mathf.Abs(Mathf.DeltaAngle(hull,heading))*Mathf.Deg2Rad*gauge/seconds : 0;
                hull=heading;
                SpeedFraction=Mathf.Clamp01(Mathf.Max(pose.Speed,pivot)/top);
                // Smooth over the stepped speed reports so pickup lasts between ticks.
                pace=continuous ? Mathf.Lerp(pace,pose.Speed,1-Mathf.Exp(-seconds*4)) : pose.Speed;
                float push=Mathf.Max(0,pose.Speed-pace);
                Load=Mathf.Clamp01((pose.Speed+pivot+push*3)/top);
            }
        }

        // One vehicle's loops. Wheel contacts sit lower than the engine
        // and the work it does, so they can have a different acoustic path.
        sealed class Bed
        {
            public BattleBus.Channel Engine, Gear, Work, Spray, Reflection;
            public int Key = int.MinValue;
            public Rumble Now;
            public FieldFoley.WheelPhase Phase;
            public Motor Motor;
            public VehicleSpec Spec;
            public float Level, Target, Throttle, WorkLevel;
        }

        public FieldAudio(Skirmish game,Transform parent)
        {
            this.game = game;
            var buildings=game.Map.Structures;
            fallen=new bool[buildings.Count+16];
            while (surveyedBuildings<buildings.Count && buildings[surveyedBuildings].SightMap==game.Map)
                ++surveyedBuildings;
            districtDistance=game.Map.Size.Center.magnitude;
            view = parent.GetComponent<FieldPosePass>()?.View;
            var host = new GameObject("Field sounds");
            host.transform.SetParent(parent,false);
            mixer=host.AddComponent<BattleBus>();
            if (Application.isPlaying) mixer.Open();
            var groups = new Dictionary<string,List<BattleBus.Sound>>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Field/Sounds"))
            {
                string sound = clip.name.TrimEnd('0','1','2','3','4','5','6','7','8','9');
                if (!groups.TryGetValue(sound,out var list)) groups.Add(sound,list = new());
                list.Add(BattleBus.Decode(clip));
#if UNITY_STANDALONE && !UNITY_EDITOR
                // The mixer owns the samples now. Only the radio plays via AudioSource.
                if (sound!="Radio" && clip.loadState==AudioDataLoadState.Loaded) clip.UnloadAudioData();
#endif
            }
            groups.Add("Katyusha",new() { BattleBus.Decode(FieldFoley.RocketRush()) });
            groups.Add("Pressure",new() { BattleBus.Decode(FieldFoley.Pressure()) });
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
                var bank=new Takes { Clips=pair.Value.ToArray() };
                if (bank.Clips.Length>1) bank.Order=new TakeOrder(bank.Clips.Length);
                takes.Add(pair.Key,bank);
            }
            foreach (var pair in takes)
                if (pair.Key.EndsWith("Far") && takes.TryGetValue(pair.Key.Substring(0,pair.Key.Length-3),out var near))
                    near.Far=pair.Value;
            var holder = new GameObject("Radio");
            holder.transform.SetParent(host.transform,false);
            radio = holder.AddComponent<AudioSource>();
            radio.playOnAwake=false;
            prefs=parent.GetComponentInParent<FieldGame>()?.Prefs;
            drafting=holder.AddComponent<AudioSource>();
            drafting.playOnAwake=false;
            drafting.ignoreListenerPause=true;
            landedTo = heardTo = game.Ticks;
            losses=game.UnseenLosses;
            bursts=game.UnseenBursts;
        }

        void Draft(FoleyTone tone,Preference level,float gain)
        {
            if (level==null || level.Factor<=0 || prefs.Mute.Enabled || MasterVolume<=0 || Application.isBatchMode ||
                view?.Foley==null) return;
            drafting.PlayOneShot(view.Foley.Clip(tone),gain*level.Factor);
        }

        public void BlueprintPick() => Draft(FoleyTone.Tab,prefs?.Selection,.52f);
        public void PlacementUndo() => Draft(FoleyTone.Lift,prefs?.Selection,.42f);
        public void PlacementBlocked() => Draft(FoleyTone.Blocked,prefs?.Errors,.48f);

        internal static bool Detent(double now,ref double next)
        {
            if (now<next) return false;
            next=now+.115;
            return true;
        }

        public void PlacementSnap(bool rotation)
        {
            // A deliberate quarter turn can follow a magnetic lock immediately.
            ref double next=ref (rotation ? ref nextTurn : ref nextDetent);
            if (Detent(Time.unscaledTimeAsDouble,ref next))
                Draft(rotation ? FoleyTone.Turn : FoleyTone.Detent,prefs?.Selection,rotation ? .39f : .27f);
        }

        public void PlacementCommit(Works type)
        {
            if (Blueprint.Of(type).Line) Draft(FoleyTone.Stake,prefs?.Orders,.54f);
            else if (type is Works.ForwardBase or Works.Bunker) Draft(FoleyTone.Earth,prefs?.Orders,.7f);
            else Draft(FoleyTone.Timber,prefs?.Orders,.58f);
        }

        public void ConstructionComplete(Vector3 at,Works type) => view?.Foley?.ConstructionComplete(at,type);

        BattleBus.Sound Clip(string name) => takes.TryGetValue(name,out var bank) ? bank.Clips[0] : null;

        float Roll()
        {
            dice ^= dice<<13; dice ^= dice>>17; dice ^= dice<<5;
            return (dice&0xffffff)/16777216f;
        }

        // The air feed can narrow the picture. Reveal must never widen the mix.
        static bool Visible(in Shot shot,FieldView view) => shot.Seen && (view==null || view.ShowsLaunch(shot));

        internal static string Report(in Shot shot,Faction faction,FieldView view=null) =>
            Report(shot,faction,Visible(shot,view));

        static string Report(in Shot shot,Faction faction,bool visible) => !visible ? "Rifle" : shot.Weapon switch
        {
            Weapon.Rifle when faction==Faction.Frontier => "RifleAK",
            Weapon.Marksman when shot.Sniper => "Sniper",
            Weapon.Marksman => "Marksman", Weapon.Machinegun or Weapon.MountedGun => "Machinegun", Weapon.Cannon => "Cannon",
            Weapon.Autocannon => "Autocannon", Weapon.Launcher => "Launcher", _ => "Rifle"
        };

        static float Strength(Weapon weapon) => weapon switch
        {
            Weapon.Marksman => .61f, Weapon.Machinegun => .44f, Weapon.MountedGun => .63f, Weapon.Cannon => 1.65f,
            Weapon.Autocannon => 1.2f, Weapon.Launcher => .84f, _ => .4f
        };

        // Gain, side and distance of a sound at `at`. The ear sits above the
        // middle of the view, higher the further out the view is, and zoomed far
        // out the battle drops to a murmur under the map.
        (float gain,float pan,float distance,float ground) Place(FieldCamera rig,Vector2 at)
        {
            var offset = at-rig.SoundFocus;
            float ground = offset.magnitude;
            float distance = Mathf.Sqrt(ground*ground+heightSq);
            return (RangeGain(distance),Pan(offset),distance,ground);
        }

        float Pan(Vector2 offset) => Mathf.Clamp(Vector2.Dot(offset,listenerRight)/panWidth,-1,1)*.7f;

        // Air takes the top off distant sound.
        const float DistantCutoff=22000*(1500/22000f);
        static float Muffle(float distance) => distance>=230 ? DistantCutoff :
            distance<=30 ? 22000 : 22000*Mathf.Pow(1500/22000f,Mathf.InverseLerp(30,230,distance));

        // Soft near field, about 4 dB down per doubling in the distance.
        // Height already accounts for zoom; never attenuate for zoom twice.
        internal static float RangeGain(float distance) => Mathf.Pow(1+distance*distance/(30*30),-1f/3);

        // No coordinates, source class, direction or camera-dependent delay
        // for an unobserved source. Keep even a delayed tail anonymous.
        void Anonymous(string sound,float strength,int lane,float delay=0)
        {
            heard.Add(new Heard { Sound=sound, Distant=true, Lane=lane,
                Gain=RangeGain(districtDistance)*strength, Distance=districtDistance,
                Delay=AnonymousDelay+delay });
        }

        // Keep stereo width for visible transients. Passes have their own
        // stereo sweep, and an incoming warning must not reveal its source.
        static bool Reflects(int lane) => lane is 0 or Heavy or Grenade or Blast or WreckBoom;

        // Place already supplies pan. At wide zoom the ear adds no filtering or reflections.
        FieldAcoustics.Path Trace(Vector2 at,float? elevation=null,bool reflect=false,float height=1) =>
            Ear is { Detailed:true } ? Ear.Trace(at.World(elevation ?? game.Map.Natural(at)+height),reflect,directPan:false)
                : new FieldAcoustics.Path { Gain=1, Cutoff=22000 };

        Heard Locate(FieldCamera rig,Vector2 at,int lane,float? elevation)
        {
            var (gain,pan,distance,ground) = Place(rig,at);
            return new Heard
            {
                Distance = distance, Ground = ground, At = at,
                ListenerGain=gain, CenterPan=pan, Elevation=elevation, Path=Trace(at,elevation,Reflects(lane)),
                Lane=lane, Pan=pan, EndPan=pan,
                Delay=lane is Heavy or Grenade or Collapse ? TravelDelay(ground) : DetailDelay(ground)
            };
        }

        void Hear(FieldCamera rig,Vector2 at,string sound,float strength,int lane = 0,
            float delay = 0,Vector2 segment=default,float along=0,float? elevation=null,float pitch=0)
        {
            var cue=Locate(rig,at,lane,elevation);
            cue.Sound=sound;
            cue.PitchShift=pitch;
            cue.Gain=cue.ListenerGain*strength;
            cue.Delay+=delay;
            if (lane==Pass)
            {
                cue.Segment=segment;
                cue.Along=along;
                cue.Sweep(listenerRight,rig.SoundSpan,cue.CenterPan);
            }
            heard.Add(cue);
        }

        // Project the ear onto the visible segment. A shot fired from outside
        // sight has no segment at all: no direction, delay or gain from its origin.
        void Fired(FieldCamera rig,in Shot shot,float speed,float tick)
        {
            var end = shot.Impact.Ground();
            bool visible=Visible(shot,view);
            var weapon = visible ? shot.Weapon : Weapon.Rifle;
            string report=Report(shot,game.Of(shot.Side).Faction,visible);
            Vector2 closest = end;
            Vector2 path=default;
            float along=1, separation=1;
            if (visible)
            {
                var source=view != null ? view.LaunchPoint(shot) : shot.Muzzle;
                var start=source.Ground();
                bool mounted=weapon==Weapon.MountedGun;
                float strength=Strength(weapon)*(mounted ? OverlapLevel(speed) : 1);
                Hear(rig,start,report,strength,FieldEffects.HeavyRound(shot) ? Heavy : 0,
                    elevation:source.y,pitch:mounted ? -.14f : 0);
                if (shot.Travelling || shot.DepartureOnly) return;
                path=end-start;
                if (path.sqrMagnitude==0) return;
                along = Mathf.Clamp01(Vector2.Dot(rig.SoundFocus-start,path)/path.sqrMagnitude);
                if (along==0) return; // no passing segment behind the source
                closest = start+along*path;
                separation=PassSeparation(start,closest);
            }
            else
            {
                Anonymous(report,Strength(Weapon.Rifle),0);
                // The endpoint of an unseen travelling round is still provisional.
                if (shot.Travelling || shot.Strike==Strike.Pass) return;
            }

            // Choose the moving layer from the public cue. An unseen source
            // still has only the ordinary anonymous snap at its landing.
            bool sniper=report=="Sniper";
            float near=PassGain(rig,closest,sniper ? 21 : 14);
            float onset=sniper ? .065f : .023f;
            // A frame can already contain several ticks of flight. Only the
            // visible segment has a crossing before its public landing.
            float crossing=visible ? shot.Tick+Mathf.Min(along,.78f)*shot.FlightTicks : shot.LandingTick;
            float delay=Mathf.Max(0,(crossing-tick)*Skirmish.Step/speed-onset);
            Hear(rig,closest,sniper ? "SniperPass" : "Snap",near*separation*(sniper ? .76f : .46f),Pass,delay,path,along);
        }

        internal static bool Crossing(in Shot shot,int now,Vector3 previous,Vector2 focus,
            out Vector3 tip,out float along,out float height)
        {
            float t=shot.Fraction(now-shot.Tick);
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

        void Flyby(FieldCamera rig,in Shot shot,int now,int ordinal,bool launch)
        {
            var key=(shot.Tick,ordinal);
            var previous=shot.Muzzle;
            if ((!launch && !flying.TryGetValue(key,out previous)) || !Visible(shot,view)) return;
            var from=view!=null ? view.LaunchPoint(shot) : shot.Muzzle;
            var flight=new Shot(shot,from,shot.Impact);
            if (Crossing(flight,now,launch ? from : previous,rig.SoundFocus,out var tip,out float along,out float height))
            {
                var path=(tip-from).Ground();
                var closest=from.Ground()+along*path;
                bool trail=shot.Weapon==Weapon.Launcher, belt=shot.Weapon==Weapon.MountedGun;
                float gain=belt ? .53f*PassSeparation(from.Ground(),closest) : trail ? .55f : .67f;
                Hear(rig,closest,belt ? "Snap" : trail ? "Trail" : "Rush",PassGain(rig,closest,belt ? 14 : 28)*gain,
                    Pass,segment:path,along:along,elevation:height);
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
        internal static void HeavyLanding(in Shot shot,Heard cue,float span,List<Heard> output,FieldView view=null)
        {
            var weapon=Visible(shot,view) ? shot.Weapon : Weapon.Cannon;
            if (shot.Hit && shot.Strike==Strike.Armor)
            {
                // Share one position, occlusion trace and propagation delay.
                // Only the body feeds the room return.
                bool rapid=weapon==Weapon.Autocannon;
                float detail=Mathf.Lerp(1,.3f,Perspective(cue.Ground,span));
                cue.PitchShift=rapid ? .09f : -.14f;
                cue.Sound="Plate";
                cue.Lane=Landing;
                cue.Gain=cue.ListenerGain*(rapid ? .69f : .86f)*detail;
                output.Add(cue);
                cue.Sound="Crush";
                cue.Delay+=rapid ? .005f : .011f;
                cue.Gain=cue.ListenerGain*(rapid ? 1.35f : 1.8f);
            }
            else
            {
                cue.Sound="Burst";
                cue.Gain=cue.ListenerGain*Strength(weapon);
            }
            cue.Lane=Heavy;
            output.Add(cue);
        }

        void Landed(FieldCamera rig,in Shot shot)
        {
            if (shot.Strike==Strike.Pass) return;
            var contact=shot.Impact;
            bool armor = shot.Strike == Strike.Armor, wall = shot.Strike == Strike.Wall;
            bool mounted=shot.Weapon==Weapon.MountedGun, heavy=FieldEffects.HeavyRound(shot);
            bool visible=shot.Travelling && Visible(shot,view);
            if (shot.Travelling && armor && view!=null && (visible || mounted))
            {
                var from=visible ? view.LaunchPoint(shot) : contact;
                var hull=view.HullContact(shot,from,out contact,out _);
                if (mounted && shot.StruckVehicle>=0 && hull==null) return;
            }
            var end=contact.Ground();
            if (shot.Travelling && !visible)
                Hear(rig,end,"Snap",.46f*PassGain(rig,end,14),Pass,along:1,elevation:contact.y);
            var cue=Locate(rig,end,heavy ? Heavy : Landing,contact.y);
            if (heavy)
            {
                HeavyLanding(shot,cue,rig.SoundSpan,heard,view);
                if (!wall) return;
                // The chip shares the wall path. Only the heavy report sends a reflection.
                cue.Lane=Landing;
                cue.Delay+=.055f;
            }

            // Small details recede sooner than reports. A witnessed glancing hit
            // sweeps out along the reflection, never back toward a hidden gun.
            bool metal=armor || mounted && shot.Material==CoverMaterial.Metal;
            bool chip=wall || mounted && shot.Material is (CoverMaterial.Stone or CoverMaterial.Timber);
            float detail=RangeGain(cue.Ground);
            cue.Sound=metal ? "Plate" : chip ? "Chip" : "Thud";
            cue.Gain=cue.ListenerGain*(detail*(metal ? .47f : chip ? .38f : .29f));
            heard.Add(cue);
            if (!heavy && (metal || wall) && (!mounted || visible && FieldEffects.Glances(shot)))
            {
                cue.Sound="Ricochet";
                cue.Gain=cue.ListenerGain*(.34f*detail);
                cue.Delay+=.017f;
                if (mounted)
                {
                    cue.Segment=Vector3.Reflect(shot.ImpactTangent.normalized,shot.ImpactNormal).Ground()*9;
                    cue.Sweep(listenerRight,rig.SoundSpan,cue.CenterPan);
                }
                else cue.EndPan=Mathf.Clamp(cue.Pan+(Roll()<.5f ? -.63f : .63f),-.92f,.92f);
                heard.Add(cue);
            }
        }

        // Called after the field is drawn. Speed is the actual simulation
        // multiplier, so the incoming clip keeps its real-time duration.
        public void Listen(FieldCamera rig,float speed,float fraction,IReadOnlyList<Vector3> burning)
        {
            int now=game.Ticks;
            float tick=now+fraction;
            bool paused=AudioListener.pause;
            if (paused) mixer.Suspended=true;
            mixer.MuteReturns=CombatVolume<=0 || MasterVolume<=0;
            // Suspended includes the first resumed frame. Volume may have changed back while paused.
            if (mixer.Suspended || lastEffects!=EffectsVolume) radio.volume=squelch*EffectsVolume;
            // A shared pause freezes playback. A local menu can outlast the
            // events still in the match log, so advance the listener with it.
            if (now<heardTo || paused && now!=heardTo) Skip(rig,now,tick);
            if (paused) return;
            listenerRight=rig.SoundRight;
            float height=rig.SoundSpan*.9f;
            heightSq=height*height;
            panWidth=Mathf.Max(18,rig.SoundSpan*.75f);
            long emitted=mixer.SampleClock;
            float time = (float)(AudioSettings.dspTime-epoch);
            bool cut=skipped || time<lastTime || Ear is { Cut:true };
            float elapsed=Mathf.Max(0,time-lastTime);
            float dt=Mathf.Min(elapsed,.1f);
            lastTime = time;
            duckPass = Mathf.MoveTowards(duckPass,0,dt*3);
            // Display sampled this same tick and fraction. InSight counts the
            // live prefix, before the view appends remembered wrecks. A reveal
            // can include hidden units, so always ask the simulation there.
            IReadOnlyList<VisibleEnemy> seen;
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
            Measure(rig,dt,seen,inSight);
            // Pending starts and propagation delays can outlast many view frames.
            // Only the mixer finishing a tail or Skip stopping it frees a channel.
            int completed=mixer.Finished;
            bool retired=completed!=finished || skipped;
            if (retired)
            {
                finished=completed;
                for (int i=playing.Count-1;i>=0;--i)
                {
                    var p=playing[i];
                    if (p.Voice.Playing) continue;
                    var path=p.Path;
                    path.Remove(p);
                    if (path.First==null && path!=anonymous)
                    {
                        direct.Remove(p.Cue.Origin);
                        sparePaths.Push(path);
                    }
                    free.Push(p);
                    playing[i]=playing[^1];
                    playing.RemoveAt(playing.Count-1);
                }
            }
            if (speed!=lastSpeed) RetimeWarnings(tick,speed);
            heard.Clear();
            // Launches and landings all occur at integer ticks. Fractional
            // motion alone cannot cross one until the next whole tick.
            if (now>heardTo || Mathf.FloorToInt(tick)>Mathf.FloorToInt(landedTo))
            {
                var events=new FieldEffects.FrameEvents(heardTo,landedTo,now,tick);
                var shots = game.Shots;
                int ordinal=-1,laterTick=0;
                for (int i = shots.Count-1; i >= 0; --i)
                {
                    var shot = shots[i];
                    if (shot.Tick+Shot.MaxFlight <= heardTo) break;
                    ordinal=laterTick==shot.Tick ? ordinal+1 : 0;
                    laterTick=shot.Tick;
                    bool launch=events.Launch(shot.Tick);
                    if (launch) Fired(rig,shot,speed,tick);
                    if (now>heardTo && shot.Travelling && !shot.DepartureOnly) Flyby(rig,shot,now,ordinal,launch);
                    if (events.Impact(shot)) Landed(rig,shot);
                }
                if (now>heardTo)
                {
                    (flying,nextFlying)=(nextFlying,flying);
                    nextFlying.Clear();
                }
            }
            // Subtract whole ticks first to keep sub-frame precision late in a match.
            motionStep=cut || mixer.Suspended ? 0 : (now-heardTo+fraction-lastFraction)*Skirmish.Step;
            lastFraction=fraction;
            landedTo=tick;
            // Both public lists are viewer-filtered. Index them to avoid
            // boxing their enumerators on every frame.
            var grenades=game.Grenades;
            for (int i=0;now>heardTo && i<grenades.Count;++i)
            {
                var round=grenades[i];
                if (round.Explosion > heardTo && round.Explosion <= now)
                    Hear(rig,round.Landing.Ground(),"Grenade",1,Grenade,elevation:round.Landing.y);
            }
            for (;bursts<game.UnseenBursts;bursts++) Anonymous("Grenade",1,Grenade);
            for (;losses<game.UnseenLosses;losses++)
            {
                Anonymous("MortarBlast",1.85f,WreckBoom);
                Anonymous("Crush",.95f,WreckMetal,.046f);
            }
            if (skipped || now>heardTo || speed>lastSpeed)
            {
                var shells=game.Shells;
                for (int i=0;i<shells.Count;++i) Mortar(rig,shells[i],i,now,speed,fraction);
            }
            lastSpeed=speed;
            Collapses(rig);
            if (now>heardTo) VehicleLosses(rig,now);
            heardTo = now;
            Requested+=heard.Count;
            bool geometry=cut || Ear is { PathsChanged:true } || !lastListener.focus.Equals(rig.SoundFocus);
            bool retrace=geometry || lastListener.span!=rig.SoundSpan;
            bool detailed=Ear is { Detailed:true };
            bool zoomOnly=!geometry && detailed && lastListener.detailed;
            bool turned=!lastListener.right.Equals(listenerRight);
            // A pause without a move should also hold a crossfade halfway through.
            cut|=mixer.Suspended && (retrace || turned || lastEffects!=EffectsVolume);
            if (cut) mixer.ListenerCut();
            bool volumeChanged=CombatVolume!=lastVolume;
            lastListener=(rig.SoundFocus,rig.SoundSpan,listenerRight,detailed);
            lastVolume=CombatVolume;
            lastEffects=EffectsVolume;
            bool changed=retrace || turned || volumeChanged;
            if (changed) fading=null;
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
            // Publish attacks before a camera move retraces the old reports.
            int continuing=playing.Count;
            foreach (var item in heard)
            {
                Play(item,time,rig.SoundSpan,emitted);
                if (item.Lane==Pass) duckPass=Mathf.Max(duckPass,Mathf.Min(1,item.Gain*item.Path.Gain*1.8f));
            }
            PeakOverlap=Mathf.Max(PeakOverlap,playing.Count);
            Gather(rig,fraction,seen,inSight,elapsed);
            Fire(rig,burning,dt,cut);
            Radio();
            if (changed)
            {
                long following=Timings.Now;
                if (volumeChanged)
                    for (var p=anonymous.First;p!=null;p=p.Next) p.Voice.Gain=p.Level*CombatVolume;
                if (direct.Count>0) FollowPaths(rig,time,dt,retrace,turned,cut,zoomOnly,volumeChanged);
                Timings.Lap(Timings.Part.AudioFollow,following);
            }
            // Attacks already use this listener. Join their paths only after the older layers move.
            for (int i=continuing;i<playing.Count;i++) Bind(playing[i]);
            UpdateMachines(dt,cut);
            skipped=false;
            // Publish the new listener and queued stops before the first resumed block.
            mixer.Suspended=false;
        }

        void Skip(FieldCamera rig,int now,float tick)
        {
            if (!skipped)
            {
                skipped=true;
                foreach (var p in playing) mixer.StopVoice(p.Voice);
                warnings.Clear();
                flying.Clear();
                foreach (var bed in beds) if (bed.Key!=int.MinValue) Park(bed);
                for (int i=0;i<activeFires;i++) StopLayer(fires[i]);
                activeFires=0;
                mixer.ResetMix();
                radio.Stop();
                intensity=duckPass=0;
            }
            heardTo=now;
            landedTo=tick;
            losses=game.UnseenLosses;
            bursts=game.UnseenBursts;
            primed=radioPrimed=false;
            Collapses(rig);
            Radio();
        }

        // Our people strained around the middle of the view, and enemies in
        // sight there, make the fight louder. It hardens within a second and
        // eases off over a few.
        void Measure(FieldCamera rig,float dt,IReadOnlyList<VisibleEnemy> seen,int inSight)
        {
            float reach = Mathf.Max(30,rig.SoundSpan*.7f), strain = 0, contact = 0;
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
            float target = Mathf.Max(Mathf.Clamp01(strain/3),.7f*Mathf.Clamp01(contact/4));
            intensity = Mathf.MoveTowards(intensity,target,dt*(target > intensity ? 1.5f : .25f));
        }

        internal static float Perspective(float ground,float span) =>
            ground>=78 || span>=100 ? 1 :
                Mathf.SmoothStep(0,1,Mathf.Max(Mathf.InverseLerp(18,78,ground),Mathf.InverseLerp(32,100,span)));

        static float Tone(float distance,float perspective,float pathCutoff)
        {
            // A wall below the lowest air cutoff already determines the result.
            if (pathCutoff>0 && pathCutoff<=DistantCutoff) return pathCutoff;
            float air=Mathf.Min(Muffle(distance),Mathf.Lerp(19500,5200,perspective));
            return pathCutoff>0 ? Mathf.Min(air,pathCutoff) : air;
        }

        // Draw each index once without moving the paired close and far clips.
        internal sealed class TakeOrder
        {
            readonly int[] indices;
            int remaining;

            internal TakeOrder(int count)
            {
                indices=new int[count];
                remaining=count;
                for (int i=0;i<count;i++) indices[i]=i;
            }

            internal int Next(float roll)
            {
                // At refill the last draw is in slot zero. Skip it once.
                int first=remaining==0 && indices.Length>1 ? 1 : 0;
                if (remaining==0) remaining=indices.Length;
                int slot=first+(int)(roll*(remaining-first));
                int take=indices[slot];
                indices[slot]=indices[--remaining];
                indices[remaining]=take;
                return take;
            }
        }

        int Pick(Takes bank) => bank.Order?.Next(Roll()) ?? 0;

        void Play(in Heard item,float time,float span,long emitted)
        {
            if (!takes.TryGetValue(item.Sound,out var bank))
                throw new System.InvalidOperationException("No field sound: "+item.Sound);
            float perspective=item.Distant ? 1 : Perspective(item.Ground,span);
            int take=Pick(bank);
            var clip=bank.Clips[take];
            BattleBus.Sound layer=null;
            if (perspective>0 && bank.Far is Takes remote)
            {
                // Older effects with fewer distant takes rotate independently.
                var distant=remote.Clips[remote.Clips.Length==bank.Clips.Length ? take : Pick(remote)];
                if (perspective>=1) clip=distant;
                else layer=distant;
            }
            var p=free.Count>0 ? free.Pop() : new Playing { Voice=mixer.Create() };
            var voice=p.Voice;
            bool warning=item.Lane==Incoming;
            // Heavy events no longer go through calm, fast-forward and far
            // trims on top of range attenuation. Limit the actual sum instead.
            float gain=item.Gain*Bus;
            p.Cue=item;
            p.Start=time+item.Delay;
            p.Initial=p.Target=gain;
            p.Duration=item.Segment==default && item.Pan==item.EndPan ? 0 : item.Sound=="Snap" ? .077f :
                item.Sound is "SniperPass" or "Ricochet" ? .19f : .119f;
            if (!item.Distant) p.Aim(item.ListenerGain,item.CenterPan,item.Path.Gain);
            p.Level=p.Target;
            voice.Pitch=warning ? 1 : item.Lane==WreckBoom ? .72f+.06f*Roll() : .94f+item.PitchShift+Roll()*.12f;
            voice.Pan=item.Pan;
            voice.Cutoff=Tone(item.Distance,perspective,item.Path.Cutoff);
            voice.Gain=p.Level*CombatVolume;
            float send=!item.Distant && Reflects(item.Lane) ? Mathf.Lerp(1,.48f,perspective) : 0;
            mixer.StartVoice(voice,clip,item.Delay,item.Offset,false,layer,perspective,item.Path,send,emitted,
                duck:!warning && item.Lane!=Pass);
            playing.Add(p);
            if (warning) warnings[item.Round]=(item,p);
            ++Scheduled;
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

        internal static float TravelDelay(float ground) => ground/343f;

        // Preserve close-pass timing and the immediate response of small arms.
        static float DetailDelay(float ground) => Mathf.Min(.6f,TravelDelay(Mathf.Max(0,ground-25)));

        internal static int WarningTicks(float speed) => Mathf.RoundToInt(IncomingSeconds*speed/Skirmish.Step);

        // Keep the delay of the sound already playing. Let a camera cut
        // change the perspective, but not turn a close rush into silence.
        internal static (float gain,float delay) BlastMix(float currentGain,float ground,in Heard warning,bool hidden=false)
            => (Mathf.Max(currentGain,warning.Gain*.85f),
                hidden ? AnonymousDelay : warning.Gain>0 && !warning.Distant ? warning.Delay : TravelDelay(ground));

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

        // Reuse the report's origin, occlusion trace and propagation delay.
        // Only the main report excites the valley return.
        void Pressure(Heard cue,float amount)
        {
            cue.Sound="Pressure";
            cue.Lane=Landing;
            cue.Delay+=.055f;
            cue.Gain*=amount;
            heard.Add(cue);
        }

        void TubeReport(FieldCamera rig,in Shell round,float speed)
        {
            var (bank,gain,pitch)=round.Source switch
            {
                Role.Badger=>("MortarLaunch",1.03f,-.17f),
                Role.Sokol=>("Cannon",1.3f,-.21f),
                Role.Branik=>("Launcher",1.26f,-.14f),
                Role.Katyusha=>("Katyusha",1.3f,0f),
                _=>("MortarLaunch",.96f,0f)
            };
            var cue=Locate(rig,round.Muzzle.Ground(),Heavy,round.Muzzle.y);
            cue.Sound=bank;
            cue.PitchShift=pitch;
            cue.Gain=cue.ListenerGain*gain*VolleyLevel(round.Source,speed);
            heard.Add(cue);
            if (round.Source is Role.Badger or Role.Sokol or Role.Branik) Pressure(cue,.34f);
        }

        bool SawLaunch(in Shell round) =>
            round.Launch && (view is not { AirFeed:true } || game.AirSeesPoint(round.Muzzle));

        void Mortar(FieldCamera rig,in Shell round,int index,int now,float speed,float fraction)
        {
            if (round.Flight>0 && round.Tick > heardTo && round.Tick <= now)
            {
                if (SawLaunch(round)) TubeReport(rig,round,speed);
                // ShellReports masks unseen sources as mortars. Suppress even
                // anonymous thumps that would identify a rack by its cadence.
                else if (!Profile.RocketBattery(game.AllShells[index].Source)) Anonymous("MortarLaunch",.78f,0);
            }
            int warn = round.Explosion-WarningTicks(speed);
            bool incoming=round.Tick<=now && warn<=now && now<round.Explosion &&
                (skipped || round.Tick>heardTo || warn>heardTo || speed>lastSpeed && round.Explosion-WarningTicks(lastSpeed)>heardTo);
            bool hit=round.Explosion>heardTo && round.Explosion<=now;
            if (!incoming && !hit) return;
            if (incoming && !warnings.TryAdd(round.AudioId,default)) return;
            // An enemy's intended landing is not a visible event. Only a
            // witnessed impact may resolve it into a positional sound.
            bool hidden=round.Side!=game.Viewer && !(hit && round.Burst);
            var at=hidden ? Vector2.zero : round.Landing.Ground();
            float heardAt=hit && round.HeardClose ? Skirmish.MortarHearing : districtDistance;
            var (gain,pan,distance,ground)=hidden ?
                (RangeGain(heardAt),0f,heardAt,heardAt) : Place(rig,at);
            float listenerGain=gain;
            // Never identify a concealed gun from the sound of a visible
            // landing. Enemy approaches stay on the anonymous whistle.
            bool known=!hidden && round.Flight>0 && SawLaunch(round);
            var source=known ? round.Source : Role.Mortar;
            var (bank,force,pitch)=source switch
            {
                Role.Badger=>("MortarBlast",1.45f,-.08f),
                Role.Sokol=>("MortarBlast",1.49f,-.23f),
                Role.Branik=>("Crush",1.36f,-.18f),
                Role.Katyusha=>("Burst",1.28f,-.09f),
                _=>("MortarBlast",known ? 1.34f : 1.2f,0f)
            };
            if (round.Smoke) (bank,force,pitch)=("Thud",1.2f,0f);
            if (incoming)
            {
                bank=Profile.Battery(source) ? FieldFoley.Dive(source).name : "MortarIncoming";
                force=Profile.RocketBattery(source) ? .76f : .9f;
            }
            gain*=force*VolleyLevel(source,speed);
            float delay;
            if (hit)
            {
                warnings.Remove(round.AudioId,out var prior);
                (gain,delay)=BlastMix(gain,ground,prior.cue,hidden);
                // The whistle can finish and its voice be reused before the witnessed hit.
                var p=prior.player;
                if (!hidden && p!=null && prior.cue.Distant && delay<prior.cue.Delay &&
                    p.Cue.Lane==Incoming && p.Cue.Round==round.AudioId && p.Voice.Playing)
                    mixer.Retime(p.Voice,delay);
            }
            else delay=hidden ? AnonymousDelay : TravelDelay(ground);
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
            heard.Add(sound);
            if (hit && !round.Smoke && Profile.Battery(source))
                Pressure(sound,source==Role.Sokol ? .43f : .37f);
            if (hit && round.Hellfire && round.Burst && round.Side==game.Viewer && rig.AirCenter.HasValue)
            {
                // Let the low body and falling grit arrive behind the crack.
                // Use the same bus, attenuation, clock and limiter as the field.
                var body=Locate(rig,at,Landing,round.Landing.y);
                body.Sound="Thud";
                body.Gain=body.ListenerGain*.84f;
                body.Delay=delay+.055f;
                body.PitchShift=-.32f;
                heard.Add(body);
                var chip=Locate(rig,at,Landing,round.Landing.y);
                chip.Sound="Chip";
                chip.Gain=chip.ListenerGain*.34f;
                chip.Delay=delay+.23f;
                heard.Add(chip);
            }
        }

        internal static bool NewLoss(bool dead,int damageTick,int heardThrough,int now) =>
            dead && damageTick>=0 && damageTick>heardThrough && damageTick<=now;

        // Use the simulation clock, not creation of a visible rig. A pan can
        // change the mix of a tail but never start a second explosion.
        void VehicleLosses(FieldCamera rig,int now)
        {
            foreach (var wreck in game.WitnessedWrecks)
                if (NewLoss(true,wreck.Motion.DamageTick,heardTo,now)) Detonate(rig,wreck.Motion.Position);
            foreach (var team in game.Teams(game.Viewer))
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
            // Two layers, one propagation delay, then a short mechanical tail.
            var cue=new Heard { Sound="MortarBlast", Lane=WreckBoom, At=at, Gain=gain*1.85f, Path=Trace(at,reflect:true),
                ListenerGain=gain, CenterPan=pan, Pan=pan, EndPan=pan, Distance=distance, Ground=ground,
                Delay=TravelDelay(ground) };
            heard.Add(cue);
            cue.Sound="Crush";
            cue.Lane=WreckMetal;
            cue.Gain=gain*.95f;
            cue.Delay+=.046f;
            heard.Add(cue);
        }

        // A building coming down is heard like a blast.
        void Collapses(FieldCamera rig)
        {
            var all = game.Map.Structures;
            if (fallen.Length < all.Count) System.Array.Resize(ref fallen,all.Count+16);
            // Surveyed walls bump SightRevision on collapse and repair. Appended
            // works can include outposts without a sight shell, so always poll them.
            int first=primed && collapseRevision==game.Map.SightRevision ? surveyedBuildings : 0;
            collapseRevision=game.Map.SightRevision;
            Debug.Assert(first<=all.Count);
            for (int i=first;i<all.Count;++i)
            {
                bool down = all[i].Collapsed;
                if (down == fallen[i]) continue;
                fallen[i] = down;
                // Ruins from before the battle are not news.
                if (down && primed) Hear(rig,all[i].Center,"Collapse",1,Collapse);
            }
            primed = true;
        }

        // Persistent keys, independent of camera range or relative loudness.
        void Gather(FieldCamera rig,float fraction,IReadOnlyList<VisibleEnemy> seen,int inSight,float elapsed)
        {
            foreach (var bed in beds)
            {
                if (bed.Target>0 && bed.Now.Wheeled)
                    bed.Phase.Advance(elapsed,bed.Now.Speed,bed.Motor.GearPitch);
                bed.Target=0;
            }
            float duck=quiet=Mathf.Lerp(1,.82f,Mathf.Max(intensity,duckPass)*CombatVolume);
            var groups = game.OwnDesk.Units;
            for (int i = 0; i < groups.Count; ++i)
            {
                var g = groups[i];
                if (g.ReportedAt < 0 || g.Safe || g.Stats.Human || g.Reports.IsEmpty) continue;
                var pose = game.FriendlyMotion(g,0,fraction);
                if (!pose.Dead && !pose.Recovered) Add(rig,g.Id,g.Stats,pose,duck);
            }
            for (int i = 0; i < inSight; ++i)
            {
                var enemy=seen[i];
                if (!Profile.Roster[(int)enemy.Role].Human && !enemy.Motion.Dead)
                    Add(rig,-1-enemy.Key,enemy.Stats,enemy.Motion,duck);
            }

            // The visible delivery and our depot trucks aren't roster groups.
            // Use the same interpolated movement and offline hold as FieldView.
            var arrival = game.Inbound;
            var truck=Profile.Roster[(int)Role.Hauler];
            if (arrival.Visible)
            {
                bool offline=game.Sites[0].Lost;
                var at = offline ? arrival.Position : Vector2.Lerp(arrival.Previous,arrival.Position,fraction);
                var delivery=new Motion(at,arrival.Direction,arrival.Speed,arrival.State,arrival.Loaded,idle:offline);
                Add(rig,int.MaxValue,truck,delivery,duck);
            }
            bool supplied=game.Own.SupplyRoot!=null;
            for (int i = 0; i < game.Sites.Count; ++i)
            {
                var site = game.Sites[i];
                var run = site.Run;
                if (site.Lost || run == null || run.Wrecked) continue;
                bool idle=!supplied || run.Idle;
                var at = idle ? run.Position : Vector2.Lerp(run.Previous,run.Position,fraction);
                var facing=idle ? run.Facing : Vector2.Lerp(run.PreviousFacing,run.Facing,fraction).normalized;
                Add(rig,int.MaxValue-1-i,truck,new Motion(at,facing,run.Speed,run.State,run.Loaded,idle:idle),duck);
            }
        }

        void Add(FieldCamera rig,int key,Profile profile,in Motion pose,float duck)
        {
            if (pose.Health==Condition.Unable) return;
            var role=profile.Family;
            var machine=VehicleLibrary.For(profile,key<0 ? game.Of(game.ContactSide(-key-1)).Faction : game.Own.Faction);
            var (gain,pan,distance,ground)=Place(rig,pose.Position);
            float air=Muffle(distance), level=gain*machine.Volume*duck;
            var body=Trace(pose.Position,height:1.1f);
            if (!machines.TryGetValue(key,out var bed))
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
                bed.Level=bed.WorkLevel=bed.Throttle=0;
                bed.Motor=default;
                Start(bed.Engine,Clip(machine.Engine));
                bed.Phase=new FieldFoley.WheelPhase(bed.Engine.Source.Seek);
                Start(bed.Gear,Clip(machine.RunningGear));
                Start(bed.Work,role==Role.Mole ? Clip("Hydraulic") : Profile.Armored(role) ? Clip("Turret") : null);
            }
            bed.Target=level*body.Gain;
            var axles=machine.Axles;
            bed.Motor.Observe(machine,pose,motionStep);
            bed.Now=new Rumble
            {
                Role=role,Pan=pan,Cutoff=Mathf.Min(air,body.Cutoff),
                Wheeled=axles.Wheelbase>0, Speed=pose.Speed,
                Digging=role==Role.Mole && pose.Pose==Duty.Working
            };
            if (!bed.Now.Wheeled || pose.Speed<=0 || EffectsVolume<=0) return;

            // At district distance leave only the existing tyre bed. Blend
            // paths, never apply the engine and wheel occlusion in series.
            float detail=Ear is { Silent:false } ? 1-Perspective(ground,rig.SoundSpan) : 0;
            ref var wheels=ref bed.Now.Wheels;
            if (detail>0) wheels=Ear.Wheels(pose,axles,detail);
            ref var sound=ref wheels.Sound;
            sound.Gain=Mathf.Lerp(bed.Target,level*sound.Gain,detail);
            sound.Pan=Mathf.Lerp(pan,sound.Pan,detail);
            sound.Cutoff=Mathf.Lerp(bed.Now.Cutoff,Mathf.Min(air,sound.Cutoff),detail);
        }

        void Start(BattleBus.Channel loop,BattleBus.Sound clip)
        {
            if (clip==null) return;
            loop.Gain=loop.Pan=0;
            loop.Pitch=1;
            float length=clip.Samples!=null ? clip.Length :
                clip.Clip.loadState==AudioDataLoadState.Loaded ? clip.Clip.length : 0;
            float seek=length>0 ? Roll()*length*.95f : 0;
            mixer.StartVoice(loop,clip,0,seek,true);
        }

        // One loop per visible fire, including simultaneous wrecks.
        void Fire(FieldCamera rig,IReadOnlyList<Vector3> burning,float dt,bool cut)
        {
            int count=burning?.Count??0;
            while (fires.Count<count) fires.Add(mixer.Create());
            activeFires=Mathf.Max(activeFires,count);
            for (int i=0;i<activeFires;i++)
            {
                var voice=fires[i];
                float target=0;
                if (i<count)
                {
                    if (!voice.Playing) Start(voice,Clip("Fire"));
                    var point=burning[i];
                    var (gain,pan,distance,_) = Place(rig,point.Ground());
                    var path=Trace(point.Ground(),point.y);
                    target=gain*path.Gain*.08f*quiet*EffectsVolume;
                    voice.Pan=pan;
                    voice.Cutoff=Mathf.Min(Muffle(distance),path.Cutoff);
                }
                voice.Gain=cut || EffectsVolume<=0 ? target : Mathf.MoveTowards(voice.Gain,target,dt*.8f);
                if (i>=count && voice.Playing && voice.Gain==0) mixer.StopVoice(voice);
            }
            // Keep channels pooled, but leave only audible tails in the update loop.
            while (activeFires>count && !fires[activeFires-1].Playing) --activeFires;
        }

        // Ignore old entries and coalesce a burst of calls into a single squelch.
        void Radio()
        {
            var log = game.OwnDesk.Log;
            bool fresh = radioPrimed;
            radioPrimed = true;
            if (log.Count == 0) return;
            var top = log[0];
            if (top.Serial==radioSerial) return;
            radioSerial=top.Serial;
            // Spoken calls key their own handset. Routine log updates stay quiet on a reduced net.
            if (!fresh || !top.Urgent && SquadVoices.Chatter!=Chatter.Full ||
                !takes.TryGetValue("Radio",out var bank) || radio.isPlaying) return;
            radio.clip = bank.Clips[Pick(bank)].Clip;
            radio.pitch = .97f+Roll()*.06f;
            squelch=top.Urgent ? .095f : .055f;
            radio.volume=squelch*EffectsVolume;
            radio.Play();
        }

        internal static float ListenerScale(float gain,float original,bool protectedCue)
        {
            float reference=Mathf.Max(.001f,original);
            return gain>=reference ? 1 : Mathf.Max(protectedCue ? .8f : 0,gain/reference);
        }

        void Fade(Playing p)
        {
            Debug.Assert(p.Path!=null && p.Path!=anonymous && p!=fading);
            p.Path.Settled=false;
            p.NextFade=fading;
            fading=p;
        }

        void FollowPaths(FieldCamera rig,float time,float dt,bool retrace,bool turned,bool cut,bool zoomOnly,bool volumeChanged)
        {
            float span=rig.SoundSpan;
            bool detailed=Ear is { Detailed:true };
            foreach (var entry in direct)
            {
                var path=entry.Value;
                var at=entry.Key.at;
                float pan=path.Pan;
                bool aim=false,retune=false;
                if (retrace)
                {
                    var place=Place(rig,at);
                    float through=path.Acoustic.Gain;
                    // Zoom changes the mix, but the ray still crosses the same banks and walls.
                    if (!entry.Key.incoming)
                    {
                        if (zoomOnly) Ear.ApplyZoom(ref path.Acoustic);
                        else if (detailed) Ear.Retrace(at,path.Elevation,ref path.Acoustic);
                        else path.Acoustic=new FieldAcoustics.Path { Gain=1, Cutoff=22000 };
                    }
                    float cutoff=Tone(place.distance,Perspective(place.ground,span),path.Acoustic.Cutoff);
                    aim=path.Cutoff==0 || path.Gain!=place.gain || through!=path.Acoustic.Gain;
                    retune=path.Cutoff!=cutoff;
                    path.Gain=place.gain;
                    path.Cutoff=cutoff;
                    pan=place.pan;
                }
                else if (turned) pan=Pan(at-rig.SoundFocus);

                // Unrelated wall edits and turns beyond the stereo edge can leave
                // the entire group unchanged. Sweeps and unfinished fades still tick.
                bool panHeld=path.Settled && pan==path.Pan;
                if (panHeld && !aim && !retune && !volumeChanged)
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
                    if (aim) p.Aim(path.Gain,pan,path.Acoustic.Gain);
                    else if (!panHeld && (retrace || turned)) p.Pan=pan;
                    // A wall or glide can change the tone without moving a settled layer.
                    if (panHeld && !volumeChanged && p.Level==p.Target) continue;
                    if (p.Duration>0)
                    {
                        path.Settled=false;
                        if ((retrace || turned) && (p.Cue.Lane==Pass || p.Cue.Segment!=default))
                            p.Cue.Sweep(listenerRight,span,p.Pan);
                    }
                    FollowListener(p,voice,time,dt,cut,volumeChanged,voice.Started);
                }
            }
        }

        void FollowListener(Playing p,BattleBus.Voice voice,float time,float dt,bool cut,bool volumeChanged,bool started)
        {
            bool snap=cut || !started;
            if (p.Level!=p.Target || volumeChanged)
            {
                p.Level=snap ? p.Target : Mathf.MoveTowards(p.Level,p.Target,p.Initial*dt*10);
                voice.Gain=p.Level*CombatVolume;
            }
            if (p.Duration==0 && snap)
            {
                // Stationary sources have an already bounded centre pan and no sweep to resume.
                voice.Pan=p.Pan;
                return;
            }
            float pan=p.Pan;
            bool swept=true;
            if (p.Duration>0)
            {
                ref readonly var sound=ref p.Cue;
                float progress=started ? (time-p.Start)*voice.Pitch/p.Duration : 0;
                swept=progress>=1;
                pan+=Mathf.SmoothStep(sound.Pan,sound.EndPan,progress)-sound.CenterPan;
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
            StopLayer(bed.Spray,blend);
            StopLayer(bed.Reflection,blend);
        }

        void RollWheels(Bed bed,float blend,float reflectionBlend)
        {
            ref readonly var now=ref bed.Now;
            ref readonly var tread=ref now.Wheels;
            var path=tread.Sound;
            if (bed.Target==0 || path.Gain==0)
            {
                // A momentary halt should not restart every surface loop.
                StopWheels(bed,bed.Target>0 && EffectsVolume>0 ? blend : 1);
                return;
            }
            var tyre=bed.Gear;
            float level=path.Gain*bed.Motor.SpeedFraction*EffectsVolume;
            // Soft ground damps gravel clicks without restarting the tyre loop.
            float amount=1-.32f*tread.Soft;
            float grit=1-tread.Soft;
            float cutoff=Mathf.Min(path.Cutoff,950+grit*grit*21050);
            tyre.Pan=tyre.Gain==0 ? path.Pan : Mathf.Lerp(tyre.Pan,path.Pan,blend);
            tyre.Cutoff=cutoff;
            tyre.Gain=Mathf.Lerp(tyre.Gain,level*amount,blend);
            tyre.Pitch=bed.Motor.GearPitch;

            // The tyre still rolls at a crawl, but throws little water.
            Layer(ref bed.Spray,view?.Foley?.Spray,tread.Spray*.85f*bed.Motor.SpeedFraction,tread.SprayPan,tyre.Pitch,path.Cutoff);
            // A diffuse, darker copy of continuous tread noise from the
            // strongest wall. Keep it off the combat-only impulse return.
            Layer(ref bed.Reflection,tyre.Source.Sound,path.Echo*amount,path.EchoPan,tyre.Pitch,
                Mathf.Min(3600,cutoff*.72f),path.Delay,reflectionBlend);

            void Layer(ref BattleBus.Channel layer,BattleBus.Sound sound,float weight,float pan,float pitch,float tone,float delay=0,float? fade=null)
            {
                float gain=level*weight, step=fade ?? blend;
                if (gain==0) { StopLayer(layer,step); return; }
                if (sound==null) return;
                layer??=mixer.Create();
                if (!layer.Playing)
                {
                    float seek=bed.Phase.Seek(sound.Length);
                    layer.Gain=0;
                    layer.Pan=pan;
                    mixer.StartVoice(layer,sound,delay,seek,true);
                }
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
                bed.Level = cut ? bed.Target : Mathf.MoveTowards(bed.Level,bed.Target,dt*(bed.Target > bed.Level ? 1.2f : 2.5f));
                if (bed.Target==0) bed.Motor=default;
                // Only the engine spools down. The bus smooths short motor and belt stops.
                float spool=bed.Now.Wheeled ? dt : Mathf.Max(0,motionStep);
                bed.Throttle = Mathf.MoveTowards(bed.Throttle,bed.Motor.Load,spool*.9f);
                bed.WorkLevel = bed.Now.Role==Role.Mole
                    ? Mathf.MoveTowards(bed.WorkLevel,bed.Now.Digging ? .7f : 0,dt*2)
                    : .25f*bed.Motor.Traverse;
                float lift = bed.Level*EffectsVolume;
                // An idling engine is a murmur; under load it comes up.
                bed.Engine.Gain = lift*(.3f+.7f*bed.Throttle);
                bed.Engine.Pitch = Mathf.Lerp(bed.Spec.IdlePitch,bed.Spec.FullPitch,bed.Throttle);
                bed.Work.Gain = lift*bed.WorkLevel;
                if (Profile.Armored(bed.Now.Role)) bed.Work.Pitch=Mathf.Lerp(.76f,1.13f,bed.Motor.Traverse);
                bed.Engine.Pan = bed.Work.Pan = cut ? bed.Now.Pan : Mathf.MoveTowards(bed.Engine.Pan,bed.Now.Pan,dt*8);
                bed.Engine.Cutoff=bed.Work.Cutoff=bed.Now.Cutoff;
                if (bed.Now.Wheeled) RollWheels(bed,blend,reflectionBlend);
                else
                {
                    bed.Gear.Gain = lift*bed.Motor.SpeedFraction;
                    bed.Gear.Pitch = bed.Motor.GearPitch;
                    bed.Gear.Pan=bed.Engine.Pan;
                    bed.Gear.Cutoff=bed.Now.Cutoff;
                }
            }
        }
    }
}
