using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Only a pressure knockdown has an impulse. A warning dive, fragments
    // and a later bleed-out can all share the same stance or hit direction.
    internal readonly struct BlastImpulse
    {
        internal readonly int Tick;
        internal readonly float Push, Travel;

        internal BlastImpulse(int tick,float push,float travel)
        {
            Tick=tick;
            Push=push;
            Travel=travel;
        }
    }

    // What a man has his hands on while he works.
    internal enum Labour : byte { None, Dig, Bags, Wire, Build, Repair, Clear, Mine, Probe, Feed }

    // A presentation sample for a friendly or directly visible actor. It carries no
    // observations, target positions, order state, contact identities or route data.
    // ActionFacing is a unit heading only during a visible gesture.
    public readonly struct Motion
    {
        public readonly Vector2 Position, Facing;
        internal readonly Vector2 DisplayFacing;
        internal readonly Vector3 StreetLook;
        internal readonly float WatchSeconds, Rack, LoadTonnes;
        internal readonly Vector2 ActionFacing;
        internal readonly Vector2 TurretFacing;
        internal readonly float GunSlope;
        readonly ulong previousCrew,crew;
        readonly float crewFraction;
        internal float CrewRise(int seat) => (uint)seat<8 ?
            Mathf.Lerp(Person.ReadRise(previousCrew,seat),Person.ReadRise(crew,seat),crewFraction) : 0;
        readonly MountPose[] stations;
        internal bool TryMount(VehicleMount id,out Vector2 facing,out float slope,out int firedAt)
        {
            if (stations!=null)
                foreach (var station in stations)
                    if (station.Id==id)
                    {
                        facing=station.Facing;
                        slope=station.Slope;
                        firedAt=station.FiredAt;
                        return true;
                    }
            facing=TurretFacing;
            slope=GunSlope;
            firedAt=-1;
            return false;
        }
        internal readonly int ActionUntil;
        internal readonly bool Aiming, EmptyTube, AssistedReload, CarriesTube;
        internal readonly float? Handover; // Seconds until the loader releases this round.
        // The launcher on his back or just fired, whichever kind.
        internal readonly LauncherSpec Shoulder;
        internal readonly bool TubeLoaded, TubeUp;
        internal readonly float TubeDraw;
        internal readonly float Wear;
        internal readonly int SalvageStage;
        internal readonly int DamageTick, InterceptTick;
        internal readonly Vector2 InterceptFrom; // From the plate towards the incoming missile.
        internal readonly bool Loaded, PassengersAboard, Transferring, BusDeployed;
        internal readonly HullPart Drive;
        internal bool Disabled => Drive!=HullPart.None;
        internal readonly int InjuryTick;
        internal readonly bool HeadImpact, InjuryIndoors, Unconscious;
        // Down, and on his own arms or beside his wound with them, until he passes out or somebody has hold of him.
        internal readonly bool Crawling, Tended;
        internal readonly float Aid;
        internal readonly Laws.Wound WoundSite;
        public readonly LostLimb LimbLoss;
        internal readonly Vector2 ImpactDirection;
        internal readonly BlastImpulse Blast;
        internal readonly Weapon ImpactWeapon;
        internal readonly bool LoadedSideLoss;
        internal readonly bool Helping, Shouldered, BeingDragged;
        internal readonly Labour Labour;
        internal readonly float Pickup;
        // The lost vehicle a mate pulls him out of, or he pulls a mate out of. -1 for everybody else.
        internal readonly int Cab;
        internal readonly Vector2? BucketOffset;
        // Which way the bucket levels a pad.
        internal readonly Vector2 RakeAxis;
        internal readonly Vector2? RepairPoint;
        public readonly float Speed, Turn, Effort, Lift;
        internal readonly float FlightLevel,FlightHeight,Coning,Wash,SinkRate;
        internal readonly Vector2 FlightTilt,FlightVelocity,Slid;
        internal readonly float Skid;
        internal readonly bool Falling,RotorPowered;
        internal int Stores(VehicleMount id)
        {
            if (stations!=null)
                foreach (var station in stations)
                    if (station.Id==id) return station.Stores;
            return 0;
        }
        public readonly Duty Pose;
        public readonly Condition Health;
        internal readonly Disposition Temper;
        internal readonly PersonalKit Kit;
        public readonly bool Alert, Low;
        internal readonly bool BelowDeck;
        public readonly Stance Stance;
        internal readonly bool HoldStance;
        // The posture he leaves and the ticks since he set out, or -1 once he has settled.
        internal readonly Stance FromStance;
        internal readonly float ChangeAge;
        internal readonly Posture.Pivot Pivot;
        internal readonly float PivotAge;
        internal readonly float SmokeSeconds, FlinchAge;
        // Seconds into a magazine or belt change, and how long this one takes.
        internal readonly float ReloadAge, ReloadSpan;
        internal readonly bool Belt;
        // His weapon can be fired again within a moment.
        internal readonly bool Primed;
        // For whoever covers the other half of the squad: until the two change places, -1 while that is open.
        internal readonly float SwapSeconds;
        internal readonly Vector2 Means;
        public readonly bool Firing, Throwing, Diving, Dragging, Dead, Recovered, Indoors;
        // Going down or rolling away from a burst: from which posture, ticks since it began and in all, and the way over the
        // ground until he lies. Default for anybody else.
        internal readonly struct Evasion
        {
            internal readonly Stance From;
            internal readonly float Elapsed;
            internal readonly int Total;
            internal readonly Vector2 Way;
            internal Evasion(in Person.Evasion going,float elapsed)
            {
                From=going.From; Elapsed=elapsed; Total=going.Total; Way=going.Way;
            }
        }
        internal readonly Evasion Evade;
        public readonly int Building, Post;
        public readonly float Storey;
        public readonly bool Ducked, Exposed, QuietSteps;
        internal readonly Vigil Vigil;
        internal readonly bool CrossingDoor, Aboard;
        // Positive going in, negative coming out. Only admitted riders carry a rig key.
        internal readonly float DoorOpen, Transit;
        internal readonly float Climb, ClimbHeight, ClimbWidth;
        internal readonly bool Roping;
        internal readonly Vector2 RopeAt;
        // Height over the parapet, above the drop itself.
        internal readonly float Vault;
        internal readonly int ClimbTicks;
        // How high he stands on the rubble he is climbing out of.
        internal readonly float Mound;
        internal readonly Vector2 ClimbEdge;
        internal readonly int Seat, CarrierKey;
        internal readonly Vector2 Doorway, SeatFacing;

        internal Motion(in Motion source,Vector2 position,Vector2 facing,float speed)
        {
            this=source;
            Position=position;
            Facing=DisplayFacing=TurretFacing=facing;
            Speed=speed;
            Pose=Duty.Moving;
        }

        internal Motion(in Motion source,Vector2 bearing)
        {
            this=source;
            TurretFacing=bearing;
        }

        internal Motion(Person actor, float fraction, int tick, bool forView=false,bool passengers=false,bool friendly=false)
        {
            BelowDeck=actor.BelowDeck;
            Alert = actor.Seen.HasValue && tick-actor.Seen.Value.At < 40;
            Low = actor.Inside && actor.Building?.HasFixedGun==true;
            Position = Vector2.LerpUnclamped(actor.Previous,actor.Position,fraction);
            Facing = actor.PreviousFacing.sqrMagnitude>.5f && Vector2.Dot(actor.PreviousFacing,actor.Facing)>0
                ? Vector2.Lerp(actor.PreviousFacing,actor.Facing,fraction).normalized : actor.Facing;
            TurretFacing = actor.TurretFacing==Vector2.zero ? Facing :
                Vector2.Lerp(actor.PreviousTurret,actor.TurretFacing,fraction).normalized;
            if (actor.Flight is { } flight)
            {
                FlightLevel=Mathf.Lerp(flight.PreviousLevel,flight.Level,fraction);
                FlightHeight=flight.Height;
                // Once it is down the last attitude stands. There is no next tick to blend towards.
                FlightTilt=Vector2.Lerp(flight.PreviousTilt,flight.Tilt,actor.Mobile ? fraction : 1);
                SinkRate=Mathf.Max(0,-flight.VerticalSpeed);
                FlightVelocity=actor.Velocity;
                (Slid,Skid)=(flight.Slid,flight.Skid);
                Coning=flight.Cone;
                Falling=flight.Falling;
                RotorPowered=actor.Mobile && (flight.Falling ? flight.Fuel>0 && flight.Torque!=0 : actor.RotorTurning && !actor.Crew.Disabled && !actor.CrewLost);
                Wash=flight.Wash; // The rig scales the last loaded wake through rotor coast-down.
            }
            else
            {
                FlightLevel=FlightHeight=Coning=Wash=SinkRate=Skid=0;
                FlightTilt=FlightVelocity=Slid=default;
                Falling=RotorPowered=false;
            }
            GunSlope=actor.GunSlope;
            previousCrew=actor.PreviousCrewPositions;
            crew=actor.CrewPositions;
            crewFraction=fraction;
            stations=actor.Mobile ? actor.DisplayMounts(fraction,TurretFacing,GunSlope) : null;
            Speed = Vector2.Distance(actor.Previous,actor.Position)/Skirmish.Step;
            QuietSteps=Speed>0 && actor.Sneaking(tick);
            Effort = actor.Fatigue;
            Temper = actor.Temper;
            Kit=actor.Kit;
            if (forView && actor.Team.Role==Role.Specialist && Profile.RaidSkin(actor.Team.Equipment,actor.Slot)!=null)
                Kit=new PersonalKit(actor.Team.ChargeBearer==actor ? FieldLoad.Full : FieldLoad.NoPack,
                    Kit.Issued,Kit.Spent,Kit.CrewPackGroup);
            Turn = actor.Turn;
            Rack=actor.Rack;
            Pickup=actor.Pickup(tick,fraction);
            Pose = actor.Duty;
            if (Pickup<0 && actor.Passenger!=null) Pose=Duty.Assisting;
            if (Pickup<0 && Pose==Duty.Evacuated && actor.Helper is { Rescues:false }) Pose=Duty.Recovering;
            BusDeployed=actor.BusDeployed;
            BucketOffset=null;
            RakeAxis=default;
            if (Pose==Duty.Working && actor.Team.Role==Role.Mole)
            {
                var job=actor.Team.Work;
                if (job is { Line:true }) BucketOffset=job.Along(job.Metres)-Position;
                RakeAxis=job is { Line:false } ? (job.Start-Position).normalized :
                    actor.Team.Vehicle.DigsAft ? -actor.Facing : actor.Facing;
            }
            Health = actor.Health;
            Unconscious=actor.Unconscious;
            Crawling=actor.Crawled && !Unconscious && Health==Condition.Unable && actor.Helper?.Helping!=true;
            Tended=Health==Condition.Injured && actor.Helper?.Helping==true;
            Aid=actor.Team.Stats.Human || actor.Crew.TrackBroken ? actor.Aid : 0;
            WoundSite=forView && actor.Team.Stats.Human && Health is Condition.Injured or Condition.Unable
                ? actor.WoundSite : Laws.Wound.Junction;
            InjuryTick = actor.InjuryTick;
            HeadImpact = actor.HeadImpact;
            InjuryIndoors = actor.InjuryIndoors;
            LimbLoss = actor.LimbLoss;
            ImpactDirection = actor.ImpactDirection;
            ImpactWeapon = actor.ImpactWeapon;
            Stance = actor.Stance;
            SmokeSeconds=actor.OnBreak(tick)
                ? (tick-actor.Team.SmokeStart+fraction)*Skirmish.Step : 0;
            Dead = Health == Condition.Dead;
            LoadedSideLoss = Dead && actor.LoadedSideLoss;
            LoadTonnes=Dead ? 0 : actor.GroundLoad;
            Loaded=!Dead && actor.Payload>0;
            EmptyTube=forView && friendly && actor.MemberRole==Role.AirDefense && !actor.HasTube;
            AssistedReload=CarriesTube=false;
            Handover=null;
            bool feeds=false;
            if (forView && friendly && Profile.IsLauncher(actor.Team.Role))
            {
                var gun=actor.Team.People[0];
                bool loader=actor==gun.Loader;
                CarriesTube=loader && gun.Sling>0;
                AssistedReload=(loader || actor==gun) && gun.Paired && gun.Loader.BringingTube && gun.AtShoulder(gun.Loader.Position);
                if (AssistedReload && actor.Team.Role==Role.AntiArmor)
                {
                    feeds=loader;
                    if (gun.Loading==Person.Tube.Paired) Handover=(gun.TransferTick-tick-fraction)*Skirmish.Step;
                }
            }
            PassengersAboard=passengers && !Dead;
            Transferring=tick<actor.Team.TransferUntil && !Dead && !actor.Walking;
            bool human=actor.Team.Stats.Human;
            DamageTick = human ? -1 : actor.DamageTick;
            InterceptTick=actor.InterceptTick;
            InterceptFrom=actor.InterceptFrom;
            SalvageStage=actor.SalvageStage;
            Wear = human ? 0 : Dead ? 1 : Mathf.Clamp01((float)actor.Injuries/actor.Team.Durability);
            Drive = Dead ? HullPart.None : actor.Crew.Drive;
            Recovered=actor.Recovered || actor.Cleared || actor.Team.Stats.Human && actor.Scrapped;
            Aboard=actor.Aboard;
            Seat=CarrierKey=-1;
            DoorOpen=actor.Team.Aperture(fraction);
            ClimbTicks=actor.WallLink.Wall!=null ? actor.ClimbTicks : 0;
            Climb=ClimbTicks==0 ? 0 : Mathf.Clamp01((tick-actor.ClimbStart-1+fraction)/ClimbTicks);
            ClimbHeight=ClimbTicks==0 ? 0 : actor.WallLink.Wall.Height;
            ClimbWidth=ClimbTicks==0 ? 0 : actor.WallLink.Wall.Thickness;
            // Takeoff and landing can be different distances from the crest.
            ClimbEdge=forView && ClimbTicks>0 && actor.WallLink.Wall is { } wall
                ? Battlefield.NearestOnLine(actor.WallLink.From,wall.a,wall.b) : default;
            Mound=human && actor.Heap is { } heap ? heap.HeapUnder(Position,(tick-actor.ClimbStart-1+fraction)*Skirmish.Step) : 0;
            Roping=actor.Descent!=null;
            RopeAt=default;
            Vault=0;
            if (actor.Descent is { } slide)
            {
                ClimbTicks=slide.Duration;
                Climb=slide.Progress(tick,fraction);
                ClimbHeight=slide.Drop;
                ClimbWidth=slide.Beam;
                Vault=slide.Vault(tick-1+fraction);
                RopeAt=(slide.OffRoof ? slide.Foot : Position)+Facing*Laws.RopeGrip;
            }
            Transit=0;
            Doorway=SeatFacing=default;
            if (!Roping && friendly && !Dead && actor.Carrier is { } carrier)
            {
                CarrierKey=carrier.Leader.Key;
                Seat=actor.Seat;
                Doorway=actor.Doorway;
                SeatFacing=carrier.SeatFacing(Seat);
                Transit=actor.Passage(tick,fraction);
            }
            Indoors=actor.Inside;
            CrossingDoor=actor.CrossingDoor;
            bool mobile = actor.Mobile;
            FlinchAge=mobile && human ? (tick-actor.FlinchTick+fraction)*Skirmish.Step : -1;
            // Lying flat until it bursts is neither.
            bool evading=mobile && tick<actor.DiveUntil;
            float down=tick-actor.Evade.Since+fraction;
            Evade=evading && actor.DropBy==0 && actor.Evade.Since>0 && down<actor.Evade.Total ? new(actor.Evade,down) : default;
            Diving = evading && (actor.Blast.Push>0 || Evade.Total>0);
            Blast = Diving || Dead || Health==Condition.Unable ? actor.Blast : default;
            bool armed=mobile && !actor.Climbing && !Diving && (!Indoors || actor.AtPost || actor.Fighting && Speed<.22f);
            Throwing = actor.ThrowingAt(tick);
            Firing = armed && !Throwing && tick < actor.FireUntil && (!forView || actor.FireUntil!=actor.EjectedFireUntil);
            // Keep the knee planted through the first turn out of the gesture.
            // Pressure, a dive or an explicit order takes priority.
            if (mobile && Stance==Stance.Prone && Pose==Duty.SeekingShelter && !Diving && !actor.Pinned &&
                actor.Team.OrderedStance==null && actor.Launcher && actor.FireUntil>0 &&
                (tick-actor.FireUntil)*Skirmish.Step<.9f) Stance=Stance.Crouch;
            FromStance=actor.Change.From;
            bool changing=human && Stance==actor.Change.To && !actor.Change.Over(tick);
            Pivot=forView && changing ? actor.Change.Pivot : default;
            PivotAge=Pivot.Total>0 ? tick-actor.Change.Since+fraction : -1;
            ChangeAge=changing && actor.Change.Pivot.Total==0 ? tick-actor.Change.Since+fraction : -1;
            // A pinned rifleman stays tucked even after the initial flinch has
            // passed. Otherwise the idle prone lookout starts scanning again.
            // For the one shot he dares he takes aim like anyone else.
            bool tucked=actor.Hidden || evading && !Diving;
            Ducked=actor.Ducked || mobile && human && !Indoors && !actor.Walking &&
                !Firing && !Diving && !Throwing && (actor.Braced(tick,fraction) || Stance==Stance.Prone && tucked);
            bool visible=forView && mobile && human && ClimbTicks==0;
            // A man ordered to stand cannot settle on a knee like a resting sentry.
            HoldStance=visible && actor.Team.OrderedStance.HasValue;
            (ReloadAge,ReloadSpan,Belt)=visible ? actor.Reloading(tick+fraction,EmptyTube) : default;
            // He can raise a rifle towards a report while still looking for the target, and between two shots it stays up.
            Primed=visible && !tucked && !actor.BringingTube && actor.HandsReady(tick+8);
            // A bearing to raise the weapon during braking or over a lip, without revealing a target.
            Means=Primed && !actor.Dragging ? actor.Points(tick) : Vector2.zero;
            SwapSeconds=visible && actor.CanBound && actor.Team.Overwatch && actor.Slot%2==actor.Team.Bound && actor.Team.NextBound>tick
                ? (actor.Team.NextBound-tick-fraction)*Skirmish.Step : -1;
            if (mobile && human && actor.StartleTick>actor.FlinchTick)
                FlinchAge=(tick-actor.StartleTick+fraction)*Skirmish.Step;
            // A sighting starts the turn before the action. No target, future
            // event time or continuously tracked position crosses into the view.
            bool tracking=tick<actor.LookUntil && actor.CanShoot;
            // Losing a target ends the shot, not the watch over its last reported position.
            bool watching=Means!=default && !actor.Walking && tick>=actor.UpAt && tick>=actor.EjectedFireUntil &&
                (!actor.Sheltered || actor.Exposed);
            Aiming=Firing || !Diving && !Throwing && !Ducked && !tucked && (!human || Speed<.22f && !actor.Striding(tick)) && (tracking || watching);
            Shoulder=forView ? actor.OnBack ?? (tick<actor.FallBackAt ? actor.Team.Stats.ShoulderFor(actor.Team.Equipment,actor.Slot) : null) : null;
            TubeLoaded=forView && actor.HasTube;
            // Whoever serves the launcher keeps it on his shoulder after the last missile, until he slings it.
            TubeUp=actor.Member.CarriesLauncher ? forView && actor.DrawTicks>0 : TubeLoaded && (actor.DrawTicks>0 || tick<actor.FallBackAt);
            TubeDraw=forView && !TubeUp ? Mathf.Clamp01((actor.SlungAt-tick-fraction)/LauncherSpec.UnslingTicks) : 0;
            if (TubeUp)
            {
                float advance=actor.DrawTicks==LauncherSpec.InHandTicks && actor.LoweringTube(tick) ? 0 : fraction;
                TubeDraw=tick<actor.FallBackAt ? 1 : Mathf.Clamp01((actor.DrawTicks+advance)/LauncherSpec.UnslingTicks);
            }
            ActionUntil = Throwing ? actor.ThrowUntil : Firing ? actor.FireUntil : !Aiming ? 0 : tracking ? actor.LookUntil : tick+1;
            // Keep tracking through recoil, but preserve the last shot gesture
            // when the contact disappears. Throws stay committed to their arc.
            ActionFacing = Throwing ? actor.ShotFacing :
                Aiming && tick<actor.LookUntil && (actor.Target!=null || actor.Raking.HasValue) ? actor.LookFacing :
                Firing ? actor.ShotFacing : Aiming ? Means : Vector2.zero;
            // A marching guard glances over a shoulder. Once stopped, the
            // body itself turns to cover the assigned ground.
            DisplayFacing=Facing;
            StreetLook=forView && armed && human && !Ducked && !Aiming && !Throwing && !actor.Pinned
                ? actor.Team.Glance(actor,tick) : default;
            WatchSeconds=0;
            var team=actor.Team;
            if (human && team.RearWatch==actor && !Alert && !Ducked && !Diving &&
                ActionUntil==0 && actor.FreeToWatch(tick))
                WatchSeconds=(tick-team.WatchStart+fraction)*Skirmish.Step;
            Helping=actor.Helping && (actor.Passenger==null || Pickup>=0);
            Dragging = actor.Dragging && Pose == Duty.Carrying;
            if (Dragging)
            {
                // Who drags a man has his face to him from the first hold on and walks backwards.
                var load=Vector2.LerpUnclamped(actor.Passenger.Previous,actor.Passenger.Position,fraction)-Position;
                DisplayFacing=load.sqrMagnitude>.04f ? load.normalized : -Facing;
            }
            // Only the gesture, never the helper, job or its location.
            bool transported=Pose==Duty.Evacuated && actor.Helper?.Duty==Duty.Carrying;
            BeingDragged=transported && actor.Helper.Dragging;
            Shouldered=transported && !BeingDragged;
            var puller=transported ? actor.Helper : actor;
            Cab=puller.Rescues && puller.Passenger!=null ? puller.LeftHull.Key : -1;
            Labour=feeds ? Labour.Feed : !human || Pose!=Duty.Working ? Labour.None : actor.Mine!=null ? actor.FieldLabour :
                actor.Team.Work is { } work ? work.Plan.Labour : actor.RepairPoint.HasValue ? Labour.Repair :
                actor.Team.Bridging ? Labour.Build : Labour.Clear;
            RepairPoint=forView && Pose==Duty.Working ? actor.RepairPoint : null;
            if (forView && Labour==Labour.Bags && !actor.TravelPending && actor.Team.Work is { Line:true } line)
            {
                line.Away(Position,out var contact);
                RepairPoint=contact;
            }
            Lift = Roping ? actor.Descent.Floor+ClimbHeight*(1-Climb)+Vault : actor.Inside && actor.Building != null ? actor.Building.Floor : 0;
            Building = Indoors ? actor.Building.Id : -1;
            Post = actor.AtPost && actor.Building != null ? actor.Post : -1;
            Storey = Indoors ? actor.Lift : 0;
            // A quiet trench keeps a shared watch and stands to on an alarm.
            Vigil=mobile && human ? actor.Vigil : Vigil.None;
            bool lookout=Vigil>=Vigil.Watching && !Ducked && actor.AtParapet(tick);
            if (AssistedReload && !actor.Launcher) DisplayFacing=team.People[0].LoaderFacing;
            else if (!AssistedReload && lookout && ActionUntil==0 && actor.Outlook!=Vector2.zero &&
                !actor.HasNews(tick) && !actor.DirectedTarget.HasValue) DisplayFacing=actor.Outlook;
            Exposed = actor.Exposed || lookout;
            // Follow the scout's physical turn without publishing a target or firing gesture.
            if (actor.MemberRole==Role.Scout && !Ducked && Speed<.22f && actor.ReconDirection(tick)!=Vector2.zero)
            {
                Aiming=true;
                ActionFacing=Facing;
                ActionUntil=tick+1;
                WatchSeconds=SmokeSeconds=0;
            }
        }

        // The scheduled delivery uses the same visual driver as a player's
        // hauler, without inventing an actor, order or observation.
        internal Motion(Vector2 position,Vector2 facing,float speed,Freight state,bool loaded,bool idle=false,int stores=0,int riders=0)
        {
            this=default;
            Seat=CarrierKey=DamageTick=InterceptTick=InjuryTick=Building=Post=-1;
            Position=position;
            Facing=DisplayFacing=TurretFacing=facing;
            Speed=idle ? 0 : speed;
            Health=Condition.Fit;
            Loaded=loaded;
            LoadTonnes=Loaded ? Laws.LoadTonnes(stores,riders) : 0;
            Transferring=!idle && state==Freight.Unloading;
            Pose=Transferring ? Duty.Working : idle || state==Freight.Loading ? Duty.Waiting : Duty.Moving;
        }
    }

    // Whoever wants past a parked hull, on foot or driving: where he is going, and whether one standing there would be in his way.
    internal interface IPasser
    {
        Vector2 Heading { get; }
        bool Meets(Vector2 at,Vector2 facing,Vector2 half);
    }

    // A shared snapshot of everybody who drives. Decisions use the intended
    // leg, which can differ from the hull heading while backing up.
    internal sealed partial class RoadUser : IPasser
    {
        internal Vector2 At, Forward, Facing, Target;
        // Where the hull is by now. The rest was read before anybody moved this tick.
        internal Vector2 Here => vehicle.Position;
        internal Vector2 Pointing => vehicle.Facing;
        internal bool InReverse => vehicle.wheels.Reversing;
        internal bool Docks => vehicle.Docking;
        internal bool Moving;
        internal bool TruckSweep => Hull.TruckSweep;
        // A scheduled spur is reserved for any truck that may use it.
        internal Vector2 DeliveryClearance => Routes.WreckSize(vehicle.Team.Stats);
        internal bool Wreck => !vehicle.Mobile;
        // Nobody drives it away: burnt out, or waiting for repair.
        internal bool Immobile => Wreck || vehicle.Crew.Disabled;
        internal bool Coasting => Immobile && vehicle.Velocity!=default;
        // How fast he pushes wrecks that drag like this out of his way. Zero on wheels, and where they are too heavy.
        internal float Shoves(float drag,Battlefield map)
        {
            if (!Tracked) return 0;
            var under=Laws.SoilAt(map,vehicle.Position);
            float tonnes=Hull.Mass(Load);
            return Laws.ShoveSpeed(Hull.Book.Kilowatts,tonnes,Laws.Grip(under,Hull.ContactAtMass(under,tonnes).Pressure),drag);
        }
        internal float Shoves(Routes roads,Vector2 at)
        {
            foreach (var wreck in roads.Wrecks) if (wreck.At==at && wreck!=Wedged) return Shoves(wreck.Drag(map),map);
            return 0;
        }
        internal float Drag(Battlefield map) => Hull.Mass(Load)*Laws.HullGrip(Laws.SoilAt(map,vehicle.Position));
        internal void Shoved(Vector2 at,Vector2 facing)
        {
            vehicle.Position=At=at;
            vehicle.Facing=Facing=facing;
        }
        internal void RollWreck(Battlefield map)
        {
            vehicle.RunOut(map);
            // The next hull checks the wreck index, even when both are sliding.
            At=vehicle.Position;
            Facing=vehicle.Facing;
        }
        Battlefield map;
        internal float Load => vehicle.GroundLoad;
        internal Vector2? DeliveryBay => vehicle.Team.Supply is { BaySite:not null } line ? line.Bay : null;
        bool Backing => Moving && vehicle.Backing;
        // The room he needs to turn in front of his bay, and how far he has yet to go to it. It is his unless he gets nowhere.
        [field: LanLocal("Derived by Begin from the route.")]
        internal (Routes.Strip room,float way)? Dock { get; private set; }
        internal Vector2 TravelAxis => Backing ? -Facing : Facing;
        internal float Pace, Speed;
        float crossingLimit=float.PositiveInfinity;
        [LanLocal("Rebuilt for each drive from pedestrians and the hull sweep.")] float obstacleLimit=float.PositiveInfinity;
        internal RoadUser YieldingTo;
        internal const int MeetingRange=34;
        internal int PairHead, TrafficIndex;
        const int QueuedTicks=60;
        RoadUser failedYield;
        // The wreck he found no way round, or only a far longer one. He pushes it.
        RoadUser shoving;
        internal bool Pushes(RoadUser wreck) => shoving==wreck && wreck!=Wedged;
        // The last wreck that something solid held against his push. That way is shut for him.
        internal RoadUser Wedged;
        Vector2 shoulder, lane, turn;
        int retry, yieldUntil, passAfter, divergingSince, askedAt=-1000;
        internal bool Waiting;
        internal bool WaitingForBank;
        internal Vector2? ReverseStop;
        internal int Still;
        // What stopped this driver last tick, for the checks: someone in the
        // lane ahead, or the road user it is braking behind.
        internal Person HeldBy, WaitedFor;
        // For how many ticks it has been the same person.
        internal int HeldFor;
        // Whoever has not left his nose after five seconds stays there. He looks for a way back out.
        internal bool Crowded => HeldBy!=null && Still>=100;
        // People close by.
        internal readonly System.Collections.Generic.List<Person> Bystanders=new();
        internal bool Tracked => vehicle is { Tracked:true };
        // What he leaves between his hull and anybody, and what he makes do with once he is stuck among them.
        internal const float Berth=.3f, Squeeze=.26f;
        // A hull turns only as fast as whoever stands beside it steps clear.
        internal bool Catches(Vector2 to,Vector2 heading) => Caught(new Routes.Swing(to,heading),true)!=null;
        // The first one it would come too near to there, or swing past on the way there. Whoever is on his feet can step clear,
        // the fallen can't.
        internal Person Caught(in Routes.Swing way,bool anybody) => Caught(way,anybody,this);
        // Or a wreck that he pushes there.
        internal Person Caught(in Routes.Swing way,bool anybody,RoadUser hull)
        {
            float reach=hull.Half.magnitude+Berth+Skirmish.ProneRear;
            foreach (var person in Bystanders)
            {
                if (person.Mobile && !anybody || (person.Position-way.To).sqrMagnitude>=reach*reach) continue;
                // On the way round a corner of his hull can come a little nearer than the plan saw.
                float near=Threading || Turning && !person.Mobile ? Squeeze-.01f : Still>=100 ? Squeeze : Berth, gap=Beside(person,way,hull.Half);
                if (gap<near && gap<Beside(person,new Routes.Swing(hull.Here,hull.Pointing),hull.Half)-.0002f) return person;
            }
            return null;
        }
        // How near his hull comes to somebody, from head to feet if he lies there.
        internal static float Beside(Person person,in Routes.Swing way,Vector2 half)
        {
            var (head,feet)=person.Line;
            head+=person.Position;
            feet+=person.Position;
            float gap=way.Past(head,half);
            for (int i=1;i<5 && feet!=head;i++) gap=Mathf.Min(gap,way.Past(Vector2.LerpUnclamped(head,feet,.25f*i),half));
            return gap;
        }
        // Where the dead have left him no way on. Nobody comes for them, so within a hull's length of there he drives over them.
        Vector2? over;
        // One who fell against the hull doesn't hold the crew there either.
        internal bool Against(Person person) => person.Health==Condition.Dead &&
            (over is Vector2 at && (person.Position-at).sqrMagnitude<4*HalfLength*HalfLength || Beside(person,new Routes.Swing(At,Facing),Half)<=0);
        // False where no dead man is in his way.
        internal bool DriveOver()
        {
            if (!Bystanders.Exists(p=>p.Health==Condition.Dead && !Against(p) && (p.Position-At).sqrMagnitude<4*HalfLength*HalfLength)) return false;
            over=At;
            return true;
        }
        // He is on a turn he has worked out knowing who stays where he is.
        internal bool Threading => vehicle.Threading;
        bool Turning => vehicle.Turning;
        // The way he came, the latest mark last.
        internal ((Vector2 at,Vector2 facing)[] marks,int count) WayBack => vehicle.WayBack;
        // He takes back the way he came.
        internal bool Returning => vehicle is { Retracing:true };
        // A crew parked in the way of somebody from its own side makes room, or is on its way out of it.
        internal bool LetPast(IPasser passer,int alliance,int tick)
        {
            if (map==null || Alliance!=alliance) return false;
            if (vehicle.Walking && Still<QueuedTicks) return true;
            if (tick<askedAt+100 || !vehicle.CanStepAside(tick)) return false;
            askedAt=tick;
            return vehicle.MakeWay(map,passer);
        }
        Vector2 IPasser.Heading => Forward;
        public bool Meets(Vector2 at,Vector2 facing,Vector2 half)
        {
            var (path,index)=Way;
            return Routes.InWay(At,path,index,Half.y+.25f,Half.x+20,at,facing,half);
        }
        // From the middle of his lane to somebody he drives past: half the hull, the other's own half width and as much room
        // as he keeps beside anybody.
        internal float Passing => Half.y+Shoulder+Berth;
        // Whether a way leads him past somebody who lies there with too little room.
        internal bool ShutByFallen(Vector2 from,System.Collections.Generic.List<Vector2> way)
        {
            foreach (var next in way)
            {
                foreach (var person in Bystanders)
                    if (!person.Mobile && !person.Recovered && Skirmish.LaneGap(person,from,next)<Passing-.1f) return true;
                from=next;
            }
            return false;
        }
        internal bool AboutToTurn;
        int obstructedAt=-1;
        Vector2 waitingAt;
        // A new path can reset Still without freeing the same trapped axle.
        internal bool LaneBlocked(Person body,int tick)
        {
            // A gear change briefly looks away from the obstruction. The
            // delay belongs to the blocked stretch, not the current heading.
            if (body==null) return false;
            // The nearest person can alternate between two neighbours
            // during a turn. Count one wait until this driver gets clear.
            if (obstructedAt<0 || (At-waitingAt).sqrMagnitude>1)
            {
                waitingAt=At;
                obstructedAt=tick;
            }
            return tick-obstructedAt>=20*Production.TicksPerSecond;
        }
        internal void LaneState(ref Skirmish.LanHash h)
        {
            if (obstructedAt>=0) { h.Add(obstructedAt); h.Exact(waitingAt); }
            if (askedAt+100>h.Tick) h.Add(askedAt);
        }
        internal RoadUser Behind;
        internal bool SentWith(Section other) => vehicle.Team.SentWith(other);
        internal int? Departing;
        internal string Name => $"{vehicle.ReportName} ({vehicle.Team.Role})";
        Vector2 anchor;
        readonly Person vehicle;

        internal RoadUser(Person person)
        {
            vehicle=person;
            Side=person.Team.Side;
            Alliance=person.Team.Alliance;
            Turn=person.Team.Company?.Turn ?? 0;
            PersistentId=person.Team.Id;
            Half=Routes.WreckSize(person.Team);
        }

        internal int Side, Alliance, Turn;
        internal readonly Vector2 Half;
        internal float HalfLength => Half.x;
        internal float BrakingWidth => Half.y+.3f;
        // Generic lane allowance when the approaching chassis is unknown.
        internal const float HalfWidth=1.45f;
        internal bool Parked => !Moving || Still>=QueuedTicks;
        // Still under way somewhere, even while he looks for a road or waits to try again.
        internal bool Pending => Moving || vehicle.Stalled;
        // Whether he stays in the way of whoever is behind him. Where two wait for each other, the one nearer to his place stops there.
        internal bool Stays(RoadUser rear) => !Pending || Behind==rear && vehicle.RouteLeft>=rear.vehicle.RouteLeft;

        // Clearance runs before the driver picks a stroke. Cover one step
        // at road speed, including a launch from rest.
        internal float TruckTravelBound => Skirmish.Step*Mathf.Max(Speed,
            Hull.Speed*vehicle.PersonalPace);

        internal VehicleSpec Hull => vehicle.Hull;
        internal float Pull => PullAt(0);
        internal float PullAt(float speed) => Hull.Pull(Load,speed);

        internal AxleLayout Axles => vehicle.Axles;

        // How sharply it turns in the direction it is going, and how far behind its middle the fixed axle is.
        internal float Curve => Axles.Wheelbase==0 ? 0 : BattleMath.Tan(vehicle.Rack*Mathf.Deg2Rad)/Axles.Wheelbase*(Backing ? -1 : 1);
        internal float Lever => Axles.Rear*(Backing ? -1 : 1);

        internal bool CanSweepBody(float along,float side,Vector2 half,float travel)
        {
            var axles=Axles;
            // The outside corner advances faster than the axle on a bend.
            if (along < -half.x || along > half.x+travel*(1+half.y/axles.Radius)) return false;
            float gap=Mathf.Abs(side)-half.y;
            // A driver already alongside someone must be able to pull away.
            if (gap<=0) return along>0;

            // Measure from the fixed axle in the direction of travel. The
            // cab and tail swing to opposite sides, including in reverse.
            float gear=Backing ? -1 : 1;
            float lever=along+gear*axles.Rear;
            float toward=gear*Mathf.Sign(side)*vehicle.Rack;
            float change=WheelSteer.RackRate*Skirmish.Step;
            // tan(rack) is convex up to full lock, so the fraction of
            // available lock bounds curvature relative to 1 / radius.
            float front=Mathf.Clamp01((change+toward)/axles.MaxRack)*lever;
            float rear=Mathf.Clamp01((change-toward)/axles.MaxRack)*(travel-lever);
            return gap<=Mathf.Max(front,rear)*travel/axles.Radius;
        }

        // The first grid cell of a new route can be underneath the cab.
        // Use the next leg for traffic, keeping the exact stop for steering.
        internal static Vector2 LaneTarget(Vector2 at,System.Collections.Generic.List<Vector2> steps,int cursor) =>
            cursor+1<steps.Count && (steps[cursor]-at).sqrMagnitude<1 ? steps[cursor+1] : steps[cursor];

        // The driver owns arrival. Even the last few centimetres of an
        // active leg can be in reverse. Only a coincident target has no bearing.
        Vector2 LaneDirection(Vector2 next) => Moving && next!=At ? (next-At).normalized : TravelAxis;

        internal bool BlockedStop(Vector2 goal) => Behind is { Moving:false } blocker &&
            Routes.Overlap(Half,goal,(goal-At).normalized,blocker.Half,blocker.At,blocker.Facing);
        float eyeAt;
        internal float EyeAt(Battlefield map)
        {
            if (float.IsNaN(eyeAt))
                eyeAt=vehicle.SightGround(map,At)+vehicle.Team.Stats.Eye;
            return eyeAt;
        }

        internal bool Contains(float along,float side,float margin=0) =>
            Mathf.Abs(along)<Half.x+margin && Mathf.Abs(side)<Half.y+margin;

        internal bool Contains(Vector2 point,float margin=0)
        {
            var local=point-At;
            return Contains(Vector2.Dot(local,Facing),Vector2.Dot(local,Vector2.Perpendicular(Facing)),margin);
        }

        // Somebody on foot has shoulders too. Keep half a body between them and the bodywork.
        internal const float Shoulder=Skirmish.BodyGap*.5f;
        internal bool Touches(Vector2 person) => Contains(person,Shoulder);

        // A turning vehicle can catch a walker. Always let them step out.
        internal bool BlocksWalk(Vector2 from,Vector2 to) =>
            Touches(from) ? Touches(to) : BlocksStep(from,to,Shoulder);

        internal Vector2 NearestNormal(Vector2 point)
        {
            var across=Vector2.Perpendicular(Facing);
            float along=Vector2.Dot(point-At,Facing), side=Vector2.Dot(point-At,across);
            return Half.x-Mathf.Abs(along)<Half.y-Mathf.Abs(side)
                ? Facing*Mathf.Sign(along) : across*Mathf.Sign(side);
        }

        // A diagonal step can cut a corner with both feet outside the hull.
        // Separate on the two hull axes, then on the normal to the step.
        internal bool BlocksStep(Vector2 from,Vector2 to,float margin=0)
        {
            float length=Half.x+margin, width=Half.y+margin;
            var start=from-At;
            var end=to-At;
            float x=Vector2.Dot(start,Facing), endX=Vector2.Dot(end,Facing);
            if (x>=length && endX>=length || x<=-length && endX<=-length) return false;
            var across=Vector2.Perpendicular(Facing);
            float y=Vector2.Dot(start,across), endY=Vector2.Dot(end,across);
            if (y>=width && endY>=width || y<=-width && endY<=-width) return false;
            if (Mathf.Abs(endX)<length && Mathf.Abs(endY)<width) return true;
            if (Contains(x,y)) return false;
            float dx=endX-x, dy=endY-y;
            return Mathf.Abs(x*dy-y*dx)<length*Mathf.Abs(dy)+width*Mathf.Abs(dx);
        }

        // Look through short bends before committing to a narrow lane.
        float LookAhead => Hull?.RoadSight ?? VehicleSpec.RoadHorizon;
        bool Crosses(RoadUser wreck) => vehicle.UnderWay && wreck.AcrossLane(this,Here,Way.path,Way.next,vehicle.Sight);

        // Looks for a way round something. False if there is none.
        bool GoRound(Routes roads,Vector2 at,Vector2 facing,int tick,bool pedestrian=false,bool delivery=false,float longest=float.PositiveInfinity)
        {
            vehicle.PassVehicle(roads,at,facing,tick,pedestrian,delivery,longest:longest);
            return !vehicle.DetourFailed(tick);
        }

        // Round it, or straight through a wreck that leaves no way round.
        bool GetPast(RoadUser other,Routes roads,int tick)
        {
            retry=tick+40;
            return GoRound(roads,other.At,other.Facing,tick) || PushAside(other,roads);
        }

        internal bool PushAside(RoadUser wreck,Routes roads)
        {
            if (Shoves(roads,wreck.At)<=0) return false;
            shoving=wreck;
            return true;
        }

        bool PassDelivery(Routes roads,int tick)
        {
            // Scheduled deliveries reverse down a fixed spur. A cab waiting
            // on our nose cannot take a detour of its own.
            if (!Backing)
                foreach (var cab in roads.Deliveries)
                {
                    var delta=cab.Position-At;
                    if (!cab.Blocked || delta.sqrMagnitude>Routes.HullRange*Routes.HullRange || Vector2.Dot(delta,Forward)<=0) continue;
                    // A driver in the path of a reversing delivery can steer clear before the bumpers meet.
                    if (!(cab.State==Freight.Homebound && cab.Reserved(At,Facing,DeliveryClearance)) &&
                        (Still<40 || Routes.Gap(DeliveryClearance,Facing,Routes.WreckSize(Role.Hauler),cab.Direction,delta)>.25f)) continue;
                    retry=tick+40;
                    GoRound(roads,cab.Position,cab.Direction,tick,delivery:true);
                    return true;
                }
            return false;
        }

        // Radio deliveries are staggered. Respect the bumper while the rest of this column receives the same order, but don't pass it.
        bool LeavesWith(RoadUser other) => other.Departing is int issued && Side==other.Side &&
            vehicle.Team.Accepted.OrderedAt==issued && Still<80;

        internal void WatchRoad(Routes roads,int tick)
        {
            if (vehicle.Driving || vehicle.ScanTurn%10!=tick%10) return;
            if (!Moving || Waiting || YieldingTo!=null || tick<retry || !roads.DetourSpare) return;
            if (PassDelivery(roads,tick)) return;
            RoadUser nearest=null;
            float best=LookAhead*LookAhead;
            foreach (var other in roads.Traffic)
            {
                if (other.Moving || other==this || LeavesWith(other)) continue;
                var delta=other.At-At;
                float range=delta.sqrMagnitude;
                if (range>(other.Wreck ? best : Mathf.Min(best,MeetingRange*MeetingRange)) ||
                    !Crosses(other) ||
                    !map.ClearViewAt(At,EyeAt(map),other.At,other.EyeAt(map))) continue;
                nearest=other;
                best=range;
            }
            if (nearest==null) return;
            GetPast(nearest,roads,tick);
        }

        internal bool AcrossLane(RoadUser driver,Vector2 from,System.Collections.Generic.List<Vector2> path,int cursor,float left)
        {
            for (int i=cursor;i<path.Count && left>0;i++)
            {
                if (BlocksStep(from,path[i],driver.Half.y+.25f)) return true;
                left-=(path[i]-from).magnitude;
                from=path[i];
            }
            return false;
        }

        internal void Begin(Vector2 at,Vector2 facing,bool moving,Vector2 next,float pace,Battlefield battlefield=null)
        {
            map=battlefield;
            if (WaitingForBank) moving=false;
            bool wreck=Wreck;
            if (wreck)
            {
                moving=false;
                next=at;
                pace=0;
            }
            if (obstructedAt>=0 && (at-waitingAt).sqrMagnitude>1) obstructedAt=-1;
            // A failed route or a change of gear can drop Moving for one or
            // more ticks. Only actual progress or ending the job clears its age.
            Moving=moving;
            bool pending=Pending;
            if (!pending && OwnsStreet) parkedInStreet=true;
            if (!pending || wreck || (at-anchor).sqrMagnitude>1) { anchor=at; Still=0; failedYield=null; }
            else if (moving) ++Still;
            At=at;
            Dock=moving && Still<100 ? vehicle.Dock : null;
            eyeAt=float.NaN;
            Facing=facing;
            Target=next;
            if (next!=ReverseStop) ReverseStop=null;
            Speed=!moving ? 0 : vehicle.Velocity.magnitude;
            crossingLimit=obstacleLimit=float.PositiveInfinity;
            CornerStop=false;
            warning=null;
            SideLook=default;
            Forward=LaneDirection(next);
            Pace=pace;
            Waiting=false;
            PairHead=0;
            HeldFor=HeldBy!=null && HeldBy==WaitedFor ? HeldFor+1 : 0;
            WaitedFor=HeldBy;
            HeldBy=null;
            queued=Behind;
            Behind=null;
            // Replanning can erase a blocked pull-over before its timeout.
            // Give the other driver a chance instead of renewing it in place.
            if (YieldingTo==null) return;
            bool offRoute=next!=turn && next!=shoulder;
            if (Still>=QueuedTicks && offRoute) failedYield=YieldingTo;
            if (!moving || offRoute || YieldingTo.Wreck) YieldingTo=null;
        }

        internal void Apply()
        {
            vehicle.Headway=Pace;
            if (vehicle.Team.SideThreat==warning) return;
            vehicle.Team.SideThreat=warning;
            vehicle.Team.NextReport=0;
        }

        internal void SlowTo(float limit) { if (limit>0) crossingLimit=Mathf.Min(crossingLimit,limit); }

        // Spread the slowdown over the approach. Leave emergency braking to
        // Clearance, which still checks the actual strip even during a yield.
        internal void AllowCrossing(float along,float seconds)
        {
            float limit=(along-5.5f)/(seconds+.45f);
            SlowTo(Mathf.Max(1.2f,limit));
        }

        // Ease the clutch in from rest and release the throttle as the
        // requested speed approaches. Brakes retain their full authority.
        internal static float ChangeSpeed(float speed,float limit,float drive,float brake)
        {
            if (speed>=limit) return Mathf.Max(limit,speed-brake*Skirmish.Step);
            float thrust=drive*Mathf.SmoothStep(.4f,1,speed);
            float rate=Mathf.Min(thrust,.1f+3*(limit-speed));
            return Mathf.Min(limit,speed+rate*Skirmish.Step);
        }

        internal void BrakeForObstacle(float room) =>
            obstacleLimit=Mathf.Min(obstacleLimit,Routes.StopSpeed(room,VehicleLibrary.ServiceBrake,float.MaxValue));

        // A person already in the lane can require harder braking than a predicted crossing.
        internal void BrakeForPerson(float room,float creep)
        {
            Pace=Mathf.Min(Pace,Mathf.Clamp01(room/creep));
            if (room<=0) obstacleLimit=0;
            else BrakeForObstacle(room);
        }

        // The forecast alone must never demand an emergency stop. Apply
        // it to the normal result so a harder constraint always wins.
        internal float CheckSpeed(float current,float next,float brake)
        {
            // Use a firmer service stop when a slow walker needs the lane.
            // Waiting for the hull clearance check forces a last-second stop.
            float crossingBrake=Mathf.Min(brake*1.25f,brake+1);
            next=Mathf.Min(next,Mathf.Max(crossingLimit,current-crossingBrake*Skirmish.Step));
            return Mathf.Min(next,Mathf.Max(obstacleLimit,current-VehicleLibrary.EmergencyBrake*Skirmish.Step));
        }

        // A grid detour can begin sideways. Give a wheeled driver enough
        // space to steer onto it when the lane ahead has been blocked.
        internal Vector2 DetourStart(Routes roads,Vector2 center,bool pedestrian,float radius)
        {
            var start=Here;
            var delta=center-start;
            // A casualty cannot step aside. After a sustained wait allow the same
            // pull-up as for a parked hull, keeping the body in the route search.
            bool close=pedestrian && (HeldBy is not { Mobile:false } || !LaneBlocked(HeldBy,roads.Tick));
            if (Still<40 || delta.sqrMagnitude>=(close ? 36 : Routes.HullRange*Routes.HullRange)) return start;
            // At a loading pad the obstruction is often behind a reversing
            // truck. Pull forward to clear it before steering around it.
            bool backing=Vector2.Dot(delta,Facing)<0;
            if (backing && (close || Vector2.Dot(Forward,Facing)>=0)) return start;
            var escape=Facing*(backing ? radius : -radius);
            if (CanReverse(roads,start,start+escape)) return start+escape;
            // A narrow yard can still fit a short stroke.
            var shortStep=start+escape*.5f;
            return CanReverse(roads,start,shortStep) ? shortStep : start;
        }

        internal bool CanReverse(Routes roads,Vector2 from,Vector2 to,RoadUser behind=null)
        {
            if (!roads.Cruise(from,to,Travel.Wheel)) return false;
            var half=Routes.Sweep(Half,Facing,to-from);
            var middle=(from+to)*.5f;
            foreach (var other in roads.Traffic)
                if (other!=this && other!=behind && Routes.Gap(half,Facing,other.Half,other.Facing,
                    middle-other.At)<=0) return false;
            foreach (var owner in roads.Streets)
                if (owner!=this && owner.StreetBlocks(middle,Facing,half)) return false;
            return true;
        }

        internal void AvoidBody(Routes roads,Person body,int tick)
        {
            // The turn he is on was worked out round whoever lies there.
            if (YieldingTo!=null || Turning || Returning || tick<retry || !roads.Spare) return;
            retry=tick+40;
            // Round the dead he goes as far as round a wreck he could push.
            bool dead=body.Health==Condition.Dead;
            if (!GoRound(roads,body.Position,Facing,tick,pedestrian:true,longest:dead ? Routes.DetourRange : float.PositiveInfinity) && dead && Crowded)
                DriveOver();
            Forward=LaneDirection(vehicle.RoadTarget);
        }

        internal bool Yield(Routes roads,RoadUser other,int tick,bool inPinch=false)
        {
            // A bend just beyond the shoulder can make the driver we let
            // through look oncoming again while we are still rejoining.
            if (failedYield==other && tick<yieldUntil) return false;
            // Turning to its bearing at the stop, it has no route to leave and rejoin.
            // Under the player's hand it may still have one, but nobody steers it there.
            if (!vehicle.Walking || vehicle.Driving) return false;
            // A side street can be beside the cab, ahead of the centre of the hull.
            float gap=Vector2.Dot(other.At-At,Forward)-HalfLength-other.HalfLength;
            int ahead=inPinch ? Mathf.FloorToInt(Mathf.Clamp(gap,0,HalfLength)) : 0;
            if (!roads.PullOver(At,Forward,out turn,out shoulder,ahead)) return false;
            var rejoin=turn;
            // Keep the other driver's delivery bay clear.
            if (other.DeliveryBay is Vector2 bay &&
                Routes.Overlap(Half,shoulder,Vector2.Perpendicular(Forward),other.Half,bay,other.Forward))
            {
                // A driver already turning into the bay can clear our lane
                // under normal following rules. On the approach, back down
                // the lane far enough for both overhangs and the turn.
                if (other.Target==bay) return false;
                float room=HalfLength+other.HalfLength+WheelSteer.TruckRadius;
                shoulder=turn-Forward*(room+Vector2.Dot(turn-bay,Forward));
                if (!roads.OpenSegment(At,shoulder,Travel.Wheel,true) || roads.BayTaken(shoulder,null)) return false;
                turn=At;
            }
            // Back past the opening so the cab can roll forward onto the
            // shoulder in one sweep. Rejoin at the mouth of the opening.
            else if (vehicle.Team.Role==Role.Hauler)
            {
                var approach=turn-Forward*WheelSteer.TruckRadius;
                if (roads.OpenSegment(turn,approach,Travel.Wheel,true) &&
                    roads.OpenSegment(approach,shoulder,Travel.Wheel,true)) turn=approach;
            }
            if (turn!=At && Vector2.Dot(turn-At,Facing)<0 && !CanReverse(roads,At,turn)) return false;
            failedYield=null;
            lane=Forward;
            YieldingTo=other;
            yieldUntil=tick+400;
            divergingSince=0;
            vehicle.PullOver(turn,shoulder,rejoin);
            return true;
        }

        // The road is free again: he drives on from where he stands, not back to where he left it.
        void Rejoin(Routes roads)
        {
            var (path,index)=Way;
            int on=index;
            for (int i=index+1;i<path.Count-1 && (path[i]-At).sqrMagnitude<30*30;i++)
                if (roads.OpenSegment(At,path[i],Travel.Wheel,true) && roads.Pinch(At,path[i],Half.y+.1f,.75f)==null &&
                    roads.ParkedClear(At,path[i],Travel.Wheel,this)) on=i;
            if (on==index) return;
            path.RemoveRange(index,on-index);
            vehicle.Rerouted();
        }

        internal (System.Collections.Generic.List<Vector2> path,int next) Way => vehicle.Way;

        // A place further along his way, and the direction it has there.
        Vector2 Ahead(float distance,out Vector2 way)
        {
            var (path,index)=Way;
            var from=At;
            way=Facing;
            if (distance<.3f) return At;
            for (;index<path.Count;index++)
            {
                var leg=path[index]-from;
                float length=leg.magnitude;
                if (length>.01f) way=leg/length;
                if (length>=distance) return from+way*distance;
                distance-=length;
                from=path[index];
            }
            return from;
        }

        // Who he stood behind last tick, and when he last held back for somebody coming the other way.
        RoadUser queued;
        int letAt=-1000;
        internal bool Queues(int tick) => Waiting || YieldingTo!=null || tick-letAt<=2 || queued is { Moving:true };

        // Two who meet look for the place where both fit, nearest to where they would meet as they drive now.
        // Whoever would be there first slows down for the other, and stays with it until he is past.
        bool Pass(RoadUser other,Routes roads,float apart,int tick)
        {
            float mine=Mathf.Max(1,Speed), theirs=Mathf.Max(1,other.Speed);
            float meeting=apart*mine/(mine+theirs), reach=meeting;
            bool squeeze=false;
            for (int i=1;!Fits(other,roads,reach,apart-reach,squeeze);i++)
            {
                if (i>8)
                {
                    if (squeeze)
                    {
                        if (Mathf.Abs(Vector2.Dot(other.At-At,(Facing-other.Facing).normalized))>=HalfLength+other.HalfLength) return false;
                        // Side by side already: both roll on and keep off each other.
                        SlowBy(other);
                        return true;
                    }
                    squeeze=true;
                    i=0;
                }
                float shift=(i+1)/2*3;
                reach=Mathf.Clamp(meeting+((i%2==1)==(mine<theirs) ? -shift : shift),0,apart);
            }
            if (reach==meeting) return true;
            float his=apart-reach;
            if (reach*theirs<his*mine) Let(reach,his/theirs,tick);
            else other.Let(his,reach/mine,tick);
            return true;
        }

        void SlowBy(RoadUser other)
        {
            Pace=Mathf.Min(Pace,.5f);
            other.Pace=Mathf.Min(other.Pace,.5f);
        }

        void Let(float reach,float time,int tick)
        {
            crossingLimit=Mathf.Min(crossingLimit,reach<.3f ? 0 : reach/time);
            if (crossingLimit<1) letAt=tick;
        }

        // Whether both fit past each other after so much of their ways, from nose to nose until tail to tail. If they would come
        // too close, each keeps further over to his own side, half of what is missing, or whoever has the room for it.
        bool Fits(RoadUser other,Routes roads,float reach,float his,bool squeeze)
        {
            const float enough=.5f, least=.1f;
            float share=reach/(reach+his), missing=0;
            Vector2 right=default;
            foreach (int i in stackalloc[] { 0,-2,-1,1,2 })
            {
                var here=Ahead(Mathf.Max(0,reach+i*Abreast*share),out var way);
                var there=other.Ahead(Mathf.Max(0,his+i*Abreast*(1-share)),out var back);
                if (i==0)
                {
                    right=Vector2.Perpendicular(back-way).normalized;
                    if (Vector2.Dot(there-here,right)>.3f*(Half.y+other.Half.y)) right=-right;
                }
                var line=Vector2.Perpendicular(right);
                if (Mathf.Abs(Vector2.Dot(there-here,line))<Across(way,line)+other.Across(back,line))
                    missing=Mathf.Max(missing,enough+Vector2.Dot(there-here,right)+Across(way,right)+other.Across(back,right));
            }
            if (missing<.1f) return true;
            float mine=Room(roads,reach,right,missing), theirs=other.Room(roads,his,-right,missing);
            if (mine+theirs<missing)
            {
                if (!squeeze || mine+theirs<missing-enough+least) return false;
                missing=mine+theirs;
                SlowBy(other);
            }
            float give=Mathf.Clamp(missing*.5f,missing-theirs,mine);
            KeepOver(roads,reach,right*give);
            other.KeepOver(roads,his,right*(give-missing));
            return true;
        }

        // How far the hull reaches to either side of a line it follows.
        float Across(Vector2 way,Vector2 side) =>
            Mathf.Abs(Vector2.Dot(way,side))*Half.x+Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(way),side))*Half.y;

        // The stretch on which two hulls are side by side.
        const float Abreast=5;
        static readonly System.Collections.Generic.List<Vector2> bent=new(64);

        // How much further over he can keep on the stretch around a place on his way.
        float Room(Routes roads,float reach,Vector2 side,float want)
        {
            if (!vehicle.Free || reach<=0) return 0;
            float ramp=Mathf.Max(2,reach-Abreast);
            for (want=Mathf.Min(want,ramp*ramp*.0333f);want>.05f;want-=.25f)
                if (Bend(roads,reach,side*want,out _)) return want;
            return 0;
        }

        // His way, moved over on that stretch. It leaves the old line gently and comes back to it the same way.
        bool Bend(Routes roads,float reach,Vector2 move,out int replaced)
        {
            var (path,index)=Way;
            float enter=Mathf.Max(0,reach-Abreast), leave=reach+Abreast, gone=0;
            bent.Clear();
            var from=At;
            replaced=0;
            for (int i=index;i<path.Count;i++)
            {
                float length=Vector2.Distance(from,path[i]);
                if (gone<enter-1 && gone+length>enter+1) bent.Add(Vector2.Lerp(from,path[i],(enter-gone)/length)+move);
                if (gone<leave-1 && gone+length>leave+1) bent.Add(Vector2.Lerp(from,path[i],(leave-gone)/length)+move);
                gone+=length;
                float part=gone<enter ? gone/enter : gone>leave ? 1-(gone-leave)*.125f : 1;
                if (part<=0) break;
                bent.Add(path[i]+(i==path.Count-1 ? default : move*(part*part*(3-2*part))));
                from=path[i];
                ++replaced;
            }
            from=At;
            for (int i=0;i<bent.Count;i++)
            {
                if (!roads.OpenSegment(from,bent[i],Travel.Wheel,true) || roads.Pinch(from,bent[i],Half.y+.1f,i==0 ? .75f : 0)!=null) return false;
                from=bent[i];
            }
            return replaced==path.Count-index || roads.OpenSegment(from,path[index+replaced],Travel.Wheel,true);
        }

        void KeepOver(Routes roads,float reach,Vector2 move)
        {
            if (move.sqrMagnitude<.0001f) return;
            Bend(roads,reach,move,out int replaced);
            var (path,index)=Way;
            path.RemoveRange(index,replaced);
            path.InsertRange(index,bent);
            vehicle.Rerouted();
        }

        internal void Meet(RoadUser other,Routes roads,int tick)
        {
            if (YieldingTo==other || other.YieldingTo==this)
            {
                var waiting=YieldingTo==other ? this : other;
                var passing=waiting.YieldingTo;
                // A new destination can take the other driver away without
                // ever crossing our shoulder. Require sustained separation
                // from the return lane, not just a turn at one waypoint.
                var offset=passing.At-waiting.turn;
                bool clear=offset.sqrMagnitude>12*12 &&
                    (passing.At-waiting.At).sqrMagnitude>12*12 &&
                    Vector2.Dot(offset,passing.Forward)>0 &&
                    Vector2.Dot(passing.Forward,waiting.lane)>-.5f;
                if (!clear) waiting.divergingSince=0;
                else if (waiting.divergingSince==0) waiting.divergingSince=tick;
                if (!passing.Moving || tick>=waiting.yieldUntil || Vector2.Dot(passing.At-waiting.shoulder,waiting.lane)<-7 ||
                    (clear && tick-waiting.divergingSince>=20) ||
                    (passing.At-waiting.At).sqrMagnitude>2500)
                {
                    waiting.YieldingTo=null;
                    waiting.Rejoin(roads);
                    if (tick>=waiting.yieldUntil)
                    {
                        // An expired agreement must not renew every tick when
                        // another driver is blocking the shoulder.
                        passing.passAfter=waiting.passAfter=tick+180;
                    }
                }
                else
                {
                    var held=(waiting.At-waiting.shoulder).sqrMagnitude>.16f ? passing : waiting;
                    // Both can roll once the hull clears the passing lane. A parking turn has no lane to test.
                    if (held==passing && passing.vehicle.Walking && !passing.Meets(waiting.At,waiting.Facing,waiting.Half)) return;
                    held.Waiting=true;
                    held.Pace=0;
                }
                return;
            }
            if (!Moving && !other.Moving) return;
            var d=other.At-At;
            float distance=d.sqrMagnitude;
            if (distance>MeetingRange*MeetingRange) return;
            WaitForDock(other);
            other.WaitForDock(this);
            float a=Vector2.Dot(d,Forward), b=Vector2.Dot(-d,other.Forward);
            float alignment=Vector2.Dot(Forward,other.Forward);
            // At a bend the next waypoint can lie beside the cab. Keep
            // following the tail until it has actually cleared our lane.
            if (distance<19*19 && Moving && other.Moving && !Backing && !other.Backing &&
                Vector2.Dot(Facing,other.Facing)>0)
            {
                var lane=(Facing+other.Facing).normalized;
                float across=Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(lane)));
                if (across<Half.y+other.Half.y+.5f)
                {
                    var lead=Vector2.Dot(d,lane)>0 ? other : this;
                    var rear=lead==this ? other : this;
                    float gap=Mathf.Sqrt(distance)-HalfLength-other.HalfLength;
                    float desired=lead.Speed+(gap-1.25f-.35f*rear.Speed)*.85f;
                    rear.crossingLimit=Mathf.Min(rear.crossingLimit,Mathf.Max(0,desired));
                }
            }
            if (Moving && other.Moving && a>0 && b>0 && YieldingTo==null && other.YieldingTo==null)
            {
                if (alignment<-.78f && !Backing && !other.Backing && Pass(other,roads,Mathf.Sqrt(distance),tick)) return;
                if (tick>=passAfter && tick>=other.passAfter && alignment<-.78f && distance<289 &&
                    Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(Forward)))<Mathf.Max(3.6f,Half.y+other.Half.y+.25f))
                {
                    if (!other.OwnsStreet && other.Yield(roads,this,tick)) { Pace=0; return; }
                    if (!OwnsStreet && Yield(roads,other,tick)) { other.Pace=0; return; }
                }
                // At a junction the first driver in the conflict zone clears
                // it. Ties use the stable vehicle/site iteration order.
                if (Mathf.Abs(alignment)<.78f)
                {
                    float divisor=1-alignment*alignment;
                    float first=(a+alignment*b)/divisor, second=(b+alignment*a)/divisor;
                    if (first>=0 && second>=0 && first<18 && second<18)
                    {
                        if (first<=second) { other.Brake(second,other.ShortOf(this,alignment)); if (other.Pace<.05f) other.Behind=this; }
                        else { Brake(first,ShortOf(other,alignment)); if (Pace<.05f) Behind=other; }
                        return;
                    }
                }
            }
            Follow(other,d,a,roads,tick);
            other.Follow(this,-d,b,roads,tick);
        }

        // He stops in front of the room somebody else needs to back into a bay, unless he is through before the other gets there.
        // Of two who both need one, the nearer to his goes first. Once inside he drives on out of it.
        void WaitForDock(RoadUser other)
        {
            if (!Moving || Alliance!=other.Alliance || other.Dock is not var (room,due) || Dock?.way<=due || room.Touches(At,Facing,Half)) return;
            float look=Routes.StoppingDistance(Speed,VehicleLibrary.ServiceBrake)+6;
            for (float way=1;way<=look;way++)
            {
                var at=Ahead(way,out var heading);
                if (!room.Touches(at,heading,Half)) continue;
                float stop=way-1;
                while (way<due && room.Touches(at,heading,Half)) at=Ahead(++way,out heading);
                if (way<due) return;
                Brake(stop,0);
                if (Pace<.05f) Behind=other;
                return;
            }
        }

        // How far before the point where two ways cross he stops, so that the other's hull gets through at that angle.
        float ShortOf(RoadUser other,float alignment) =>
            Half.x+(other.Half.y+Half.y*Mathf.Abs(alignment))/Mathf.Sqrt(1-alignment*alignment)+.5f;

        void Brake(float distance,float stop) =>
            Pace=Mathf.Min(Pace,Mathf.Clamp01((distance-stop)/6));

        // How far he can roll on until his hull comes within a hand's breadth or two of one that stands there.
        float Run(RoadUser other,Vector2 delta)
        {
            float run=0;
            for (int i=0;i<6;i++)
            {
                float gap=Routes.Gap(Half,Forward,other.Half,other.Facing,delta-Forward*run)-.3f;
                if (gap<.05f) break;
                run+=gap;
            }
            return run;
        }

        void Follow(RoadUser other,Vector2 delta,float along,Routes roads,int tick)
        {
            // A way round can begin off to the side. Tracks roll straight on until they have stopped for the
            // pivot, so a hull in front of them still counts. Stand on the brakes if an easy stop would end in it.
            if (Moving && !Backing && vehicle is { Tracked:true } && Speed>.3f && other.Speed<.3f && Vector2.Dot(Forward,Facing)<.5f &&
                Routes.Gap(Half,Facing,other.Half,other.Facing,Facing*Routes.StoppingDistance(Speed,VehicleLibrary.ServiceBrake)-delta)<.5f)
                Pace=Mathf.Min(Pace,.5f);
            // A turn is planned past everybody who stands there.
            if (!Moving || along<=0 || !other.Moving && Turning) return;
            bool wreck=other.Wreck;
            if (along>15 && !wreck) return;
            var side=Vector2.Perpendicular(Forward);
            float across=Mathf.Abs(Vector2.Dot(delta,side));
            // A parked lorry at an angle projects its overhang into the lane,
            // including when the approaching driver is backing off a shoulder.
            float alignment=Mathf.Abs(Vector2.Dot(Forward,other.Facing));
            float slant=Mathf.Abs(Vector2.Dot(side,other.Facing));
            var obstacle=other.Half;
            // Follow the tail round a bend. The cab can already be in
            // the next street with the rear axle still crossing our lane.
            bool followingCurve=other.Moving && Vector2.Dot(Forward,other.TravelAxis)>.4f;
            float width=Half.y+.25f+(other.Moving && !followingCurve ? obstacle.y+1.4f*(1-alignment) :
                obstacle.y*alignment+obstacle.x*slant);
            if (across>=width) return;
            if (other==shoving)
            {
                // He rolls up to it no faster than he will push it.
                float shove=Shoves(roads,other.At);
                if (shove>0) Brake(Run(other,delta),-6*shove/Hull.OffRoadSpeed);
                else shoving=null;
                return;
            }
            if (other.Moving && Vector2.Dot(delta,other.Forward)>0 &&
                Vector2.Dot(Forward,other.Forward)<.5f && across>Half.y+obstacle.y) return;
            // Assigned haulers are as long as scheduled freight. Measure
            // both bodies, including the overhang of an angled vehicle.
            float reach=obstacle.x*alignment+obstacle.y*slant;
            float room=Half.x+reach+.5f;
            // Ignore an obstruction beyond the bend or ordered stop.
            float left=Vector2.Dot(Target-At,Forward), run=other.Moving ? 0 : Run(other,delta);
            if (run>left && !Crosses(other)) return;
            if (wreck && along>room && map!=null &&
                !map.ClearViewAt(At,EyeAt(map),other.At,other.EyeAt(map))) return;
            if (wreck && Driving)
            {
                // Brake on approach. At contact the hull can still turn and slide.
                if (run>0) BrakeForObstacle(run);
                return;
            }
            if (followingCurve) Brake(delta.magnitude,Mathf.Max(6.8f,room+.35f));
            // Whoever stops beside a parked hull draws up to it as near as the place was given. Going on past it takes room to steer out.
            else if (!other.Moving && left<along && !Crosses(other)) Brake(run,0);
            else Brake(along,Mathf.Max(6.8f,room));
            if (Pace<.05f) Behind=other;
            if (LeavesWith(other)) return;
            // Intent to move is not motion. A driver stuck in a queue may
            // be just as much of an obstacle as a parked one, and so is one
            // creeping along at work (a dozer cutting a trench down the road)
            // once this driver has been held behind it for ten seconds.
            // One waiting for a driver to pass, or pulled over for one, is passed
            // too once this driver has been held ten seconds behind it: a queue
            // behind a yield that never clears would otherwise never move.
            if (other.Moving && (Still<40 || Still<200 && !other.Parked || Still<400 && other.Queues(tick)) ||
                YieldingTo!=null || Waiting || tick<retry || !roads.DetourSpare) return;
            if (PassDelivery(roads,tick)) return;
            bool stuck=!GetPast(other,roads,tick);
            // With no way round it he asks the parked crew to make room.
            if (!other.Moving && (stuck || Still>=200)) other.LetPast(this,Alliance,tick);
        }
    }

    public sealed partial class Skirmish
    {
        readonly int CellWidth;
        readonly Person[] cells;
        readonly System.Collections.Generic.List<int> occupiedCells = new(256);
        readonly System.Collections.Generic.List<Person> vehicles = new System.Collections.Generic.List<Person>();
        readonly RoadGrid roadGrid;
        public Motion FriendlyMotion(Group group, int index, float fraction)
        {
            if (group.ReportedAt < 0 || group.Side!=Viewer || !Registered(group))
                throw new System.ArgumentException("An active friendly report is required.");
            var p=Team(group).People[index];
            // An empty hull taken or cleared away out of sight still stands where its army last saw it.
            if (p.Scrapped && Picture(Viewer) is { } picture && picture.WreckIndex(p.Key) is var i && i>=0)
                return picture.Wrecks[i].Motion;
            // Folding benches follow riders independently of freight, reservations and radio reports.
            bool passengers=transporting && group.Role is Role.Warden or Role.Hauler && HasRiders(p.Team);
            return new Motion(p,Mathf.Clamp01(fraction),Ticks,forView:true,passengers:passengers,friendly:true);
        }

        // What the player's own squad is about before its first shot at somebody who knows nothing of it.
        internal Section.Stalking OwnStalk(Group group) => group.Stats.Human && Registered(group) ? Team(group).Stalks : Section.Stalking.None;

        // How most of the player's own men go now, as the picture shows them.
        internal Going OwnGoing(Group group)
        {
            System.Span<int> ways=stackalloc int[4];
            if (group.Stats.Human && Registered(group))
                foreach (var p in Team(group).People) if (p.Mobile) ++ways[(int)p.Going];
            return Group.Most(ways);
        }

        // A pair is a link between two drawable samples, not a property of a
        // Motion. In particular, a visible casualty cannot identify a hidden
        // helper, nor can a replacement take over a former occupant's pose.
        internal bool FriendlyHelper(Group group,int slot,out int team,out int member)
        {
            team=member=-1;
            if (group.ReportedAt<0 || group.Safe || group.Side!=Viewer || !Registered(group)) return false;
            var p=Team(group).People[slot];
            var helper=p.Helper;
            if (p.Recovered || group.Reports[slot].Key!=p.Key || helper==null ||
                helper.Duty is not (Duty.Assisting or Duty.Carrying)) return false;
            int id=helper.Team.Id;
            if ((uint)id>=OwnGroups.Count || Teams(Viewer)[id]!=helper.Team || !OwnGroups[id].Ready ||
                OwnGroups[id].Reports[helper.Slot].Key!=helper.Key || helper.Team.People[helper.Slot]!=helper) return false;
            team=id;
            member=helper.Slot;
            return true;
        }

        internal int VisibleHelper(int sample)
        {
            if (visibleAt!=Ticks || visibleSide!=Viewer || (uint)sample>=visible.Count) return -1;
            var helper=visible[sample].Helper;
            return helper!=null && helper.Duty is Duty.Assisting or Duty.Carrying ? visible.IndexOf(helper) : -1;
        }

        bool RoomToSpread(Person p) => !p.Sheltered && !p.InPassage && !p.InTrench && !p.Climbing &&
            !p.AtTransport && !p.InCare && !p.Serving && p.Building==null && p.Team.Work==null &&
            Map.Routes.ClearStrideArea(p.Position);

        void PrepareMotion()
        {
            bool terrainChanged=lastTerrain!=Map.Routes.Revision;
            lastTerrain=Map.Routes.Revision;
            // The grid stays live through ResolveBodies. Clear only last tick's occupied heads.
            foreach (int index in occupiedCells) cells[index]=null;
            occupiedCells.Clear();
            // Snapshot both kinds of driver before anybody advances. A truck
            // with its throttle open may still be stationary at a bend.
            var traffic=Map.Routes.Traffic;
            traffic.Clear();
            var deliveries=Map.Routes.Deliveries;
            deliveries.Clear();
            foreach (var f in drawn)
                if (f.Inbound.Visible) deliveries.Add(f.Inbound);
            var wrecks=Map.Routes.Wrecks;
            wrecks.Clear();
            bool displaced=false;
            foreach (var vehicle in vehicles)
            {
                if (vehicle.AtGunControls && (Ticks>=vehicle.ControlUntil || !vehicle.CanOperate))
                    vehicle.ReleaseControls(Map);
                if (vehicle.Airborne) continue;
                bool mobile=vehicle.Mobile;
                if (!mobile)
                {
                    if (!vehicle.HullPresent) continue;
                    // Retire a wreck claimed by new works before indexing it.
                    if ((terrainChanged || vehicle.DamageTick==Ticks-1) && !Map.Routes.Free(vehicle.Position,Travel.Wheel) &&
                        !Map.Buried(vehicle.Position))
                    {
                        vehicle.Scrapped=true;
                        continue;
                    }
                }
                var driver=vehicle.Driver ??= new RoadUser(vehicle);
                traffic.Add(driver);
                if (terrainChanged || !mobile)
                    driver.WaitingForBank=mobile && !vehicle.Inside && !vehicle.Recovered && Map.Routes.NeedsBank(vehicle.Position);
                if (driver.WaitingForBank)
                {
                    // Recovery needs every other hull, including later arrivals in the list.
                    driver.Facing=vehicle.Facing;
                    displaced=true;
                    continue;
                }
                BeginDriver(vehicle);
                if (!mobile) wrecks.Add(driver);
            }
            // Traffic can clear a ruined bank without changing the terrain revision.
            // Publish the recovered pose before anyone chooses a lane or a detour.
            if (displaced)
                foreach (var vehicle in vehicles)
                {
                    if (!vehicle.Mobile || vehicle.Driver is not { WaitingForBank:true } driver) continue;
                    if ((terrainChanged || (Ticks+vehicle.ScanTurn)%5==0) &&
                        Map.Routes.Recover(vehicle.Position,Travel.Wheel,out var free,driver,vehicle.Facing,16))
                    {
                        vehicle.Position=free;
                        driver.WaitingForBank=false;
                    }
                    vehicle.Velocity=Vector2.zero;
                    BeginDriver(vehicle);
                }

            void BeginDriver(Person vehicle)
            {
                var driver=vehicle.Driver;
                bool parking=vehicle.Aligning;
                bool moving=vehicle.Driving ? vehicle.Controls!=default || vehicle.Velocity!=default :
                    vehicle.Walking || parking || vehicle.Climbing;
                driver.Begin(vehicle.Position,vehicle.Facing,moving,
                    parking ? vehicle.Position+vehicle.Facing*(vehicle.Backing ? -driver.HalfLength : driver.HalfLength) : vehicle.RoadTarget,1,Map);
                driver.AboutToTurn=vehicle.AboutToTurn(Ticks);
                var team=vehicle.Team;
                var units=Desk(team.Side).Units;
                driver.Departing=!driver.Moving && vehicle.Mobile && (uint)team.Id<units.Count &&
                    team.AwaitingOrder(units[team.Id]) && units[team.Id].PendingMove.HasValue
                    ? units[team.Id].OrderedAt : null;
            }

            // Stagger distant checks. Nearby traffic and physical clearance
            // are still checked on every step, including in reverse.
            for (int i=0;i<traffic.Count;i++) traffic[i].WatchRoad(Map.Routes,Ticks);
            foreach (var force in sides)
                foreach (var team in Teams(force.Side))
                {
                    if (team.Wiped || team.Isolated || team.Safe) continue;
                    team.KeepTogether(this);
                    team.Leader.Driver?.KeepWith(team);
                }
            Map.Routes.Walkers.Build(traffic);
            for (int i=0; i<people.Count; ++i)
            {
                var a = people[i];
                a.FootStride=0;
                if (a.Aboard || a.Descent!=null || a.Scrapped && a.Team.Stats.Human) continue;
                // A new footprint can also catch a walker halfway along an
                // existing path. Resolve penetration before interpolation.
                if (terrainChanged && !a.Airborne && !a.Climbing && (a.Team.Stats.Human || a.Mobile) && !a.Inside && !a.Recovered && !a.Team.Safe &&
                    a.Driver is not { WaitingForBank:true } && !Map.Routes.Free(a.Position,a.Team.Stats.Travel) &&
                    !(a.Health==Condition.Dead && Map.Buried(a.Position)) &&
                    Map.Routes.Recover(a.Position,a.Team.Stats.Travel,out var free,a.Driver,a.Facing,16))
                {
                    a.Position=free;
                    a.Velocity=Vector2.zero;
                }
                a.Previous = a.Position;
                a.PreviousFacing=a.Facing;
                // A fatal hit ends the actor's own step. Finish the fall to clear the crest.
                if (a.Climbing && (a.Health==Condition.Dead || a.Team.Wiped || !a.Team.Stats.Human && !a.Mobile)) a.ClimbStep(Map,Ticks);
                // Shut in after he set off, a driver looks for another way out of the rubble.
                if (a.Climbing && a.Driver is { Still:>=100 } && Ticks%Production.TicksPerSecond==0) DriveOut(a,a.Heap,Beside(a.Heap));
                a.Steering = Vector2.zero;
                a.Blocker = null;
                a.FallenNearby?.Clear();
                if (a.ClearingDoor is { } door && (a.Inside || !a.Mobile || !a.TravelPending || !door.BesideDoor(a.Position)))
                    a.ClearingDoor=null;
                a.Headway = 1;
                if (a.Team.Safe || a.Team.Isolated || !a.Team.Stats.Human || a.Inside || a.Recovered) continue;
                bool walking=a.CheckPassage(Map.Routes), mobile=a.Mobile;
                const float range=2.3f;
                int cx=(int)a.Position.x/3, cy=(int)a.Position.y/3;
                int key=(1+cy)*CellWidth+1+cx;
                // This grid still holds current positions. Visit only the rows and
                // columns within steering range, in the same order as the full scan.
                float localX=a.Position.x-3*cx, localY=a.Position.y-3*cy;
                int left=localX<range ? -1 : 0, right=localX+range>=3 ? 1 : 0;
                int first=localY<range ? -CellWidth : 0, last=localY+range>=3 ? CellWidth : 0;
                for (int row=first;row<=last;row+=CellWidth)
                for (int x=left;x<=right;x++)
                for (var b=cells[key+row+x];b!=null;b=b.Neighbor)
                {
                    Vector2 d = a.Position-b.Position;
                    float near = d.sqrMagnitude;
                    if (near >= range*range || a.BelowDeck!=b.BelowDeck || a.Helper==b || b.Helper==a || a.LoadingWith(b)) continue;
                    bool otherWalking=b.Walking;
                    // Leave a small margin for the shuffle to settle at 1.5 m.
                    const float interval=1.51f;
                    bool bothWalking=walking && otherWalking;
                    bool spread=near<interval*interval && mobile && b.Mobile && !a.Team.Hostile(b.Team) &&
                        (bothWalking || a.UnderFire(Ticks) || b.UnderFire(Ticks)) &&
                        RoomToSpread(a) && RoomToSpread(b);
                    if (!walking && !otherWalking && near >= .64f && !spread) continue;
                    float dist = Mathf.Sqrt(near);
                    var axis = dist > .01f ? d/dist : (Precedes(a,b) ? Vector2.left : Vector2.right);
                    if (walking && mobile && (a.Delayed || !b.Mobile)) a.NoteBlocker(b,near,Ticks);
                    if (otherWalking && b.Mobile && (b.Delayed || !mobile)) b.NoteBlocker(a,near,Ticks);
                    // The follower checks their pace in a bottleneck. Don't
                    // displace a standing unit just because someone walks by.
                    bool queue=bothWalking && (a.InPassage || b.InPassage);
                    float alignment=bothWalking ? Vector2.Dot(a.Leg,b.Leg) : 0;
                    bool inTrench=a.FollowingTrench || b.FollowingTrench;
                    bool teammates=a.Team==b.Team && mobile && b.Mobile;
                    bool squad=teammates && !inTrench && a.OnMarch && b.OnMarch;
                    if (alignment>.55f)
                    {
                        float room=queue ? Mathf.Clamp(dist-.8f,.15f,1) : Mathf.Clamp((dist-.25f)*.55f,.18f,1);
                        if (squad)
                        {
                            float closing=Mathf.Max(0,Vector2.Dot(b.Velocity-a.Velocity,axis));
                            room=Mathf.Clamp01((dist-1-.25f*closing)/1.15f);
                        }
                        if (a.Follows(b,-axis,squad && !queue)) a.Headway=Mathf.Min(a.Headway,room);
                        if (b.Follows(a,axis,squad && !queue)) b.Headway=Mathf.Min(b.Headway,room);
                    }
                    if (walking!=otherWalking && (inTrench || mobile && b.Mobile && !a.Team.Hostile(b.Team)))
                        (walking ? a : b).PassStationary(Map,walking ? b : a,range-dist);
                    float gap = !walking && !otherWalking ? .8f : inTrench ? BodyGap :
                        squad ? 1.9f : queue || a.Team!=b.Team ? 1.24f :
                        1.38f+.12f*(int)a.Temper+a.Team.Spacing*.52f;
                    // A walking pace cannot push through a neighbour's march interval.
                    // Keep body clearance but let the last arrival fill the reserved gap.
                    if (squad && walking!=otherWalking && (walking ? a : b).TakingPost(Ticks))
                        gap=Mathf.Clamp((a.MarchGoal-b.MarchGoal).magnitude,1,gap);
                    if (spread) gap=Mathf.Max(gap,interval);
                    if (mobile!=b.Mobile)
                    {
                        var walker=mobile ? a : b;
                        if (walker.StepsOver(Ticks)) continue;
                        // On a way round the fallen he passes them as closely as it was planned, along the length of the body.
                        if (walker.Skirts)
                        {
                            var off=mobile ? FromBody(d,b.Facing) : -FromBody(-d,a.Facing);
                            gap=BodyGap;
                            dist=off.magnitude;
                            if (dist>.01f) axis=off/dist;
                        }
                    }
                    if (alignment<-.3f && Vector2.Dot(a.Leg,-axis)>0 &&
                        (queue || (a.Team!=b.Team && dist<gap)))
                    {
                        a.Steering-=Vector2.Perpendicular(a.Leg)*1.2f;
                        b.Steering-=Vector2.Perpendicular(b.Leg)*1.2f;
                    }
                    float force = Mathf.Max(0,gap-dist);
                    if (force <= 0) continue;
                    Vector2 separation = axis*(force*2.6f);
                    if ((walking || !otherWalking) && mobile) a.Steering += separation;
                    if ((otherWalking || !walking) && b.Mobile) b.Steering -= separation;
                }
                a.Neighbor=cells[key];
                if (a.Neighbor==null) occupiedCells.Add(key);
                cells[key]=a;
                if (mobile) a.ShareRoad(Map,Ticks,walking);
                if (a.Team.Accepted.Escort>0 && a==a.Team.Leader)
                {
                    var team=a.Team;
                    team.Shield=null;
                    var vehicle=Teams(team.Side)[team.Accepted.Escort-1].Leader;
                    if (vehicle.Mobile) vehicle.Driver?.CoverFiles(team,Ticks);
                }
            }
            foreach (var driver in traffic)
            {
                if (driver.Coasting || !driver.Wreck && (driver.Tracked || driver.Moving))
                    LookRound(driver,driver.AboutToTurn ? 13 : driver.Half.magnitude+1.5f);
                if (!driver.Moving) continue;
                Clearance(driver,driver.Target);
                driver.LetsOut=PeopleComeOut(driver);
            }
            roadGrid.Meet(Map.Routes,Ticks);
            foreach (var driver in traffic) driver.Apply();
            // Retired crews no longer get a section step. Keep the wreck in traffic until it stops.
            foreach (var wreck in wrecks) if (wreck.Coasting) wreck.RollWreck(Map);
        }

        int lastTerrain=-1;

        // Resolve on the least penetrating face of the same chassis used for routing.
        void ResolveHulls()
        {
            foreach (var a in vehicles)
                if (a.Mobile && !a.Airborne && a.Driver is { Tracked:true } driver &&
                    (a.Position!=a.Previous || a.Facing!=a.PreviousFacing))
                    Map.Crush(a.Position,a.Facing,driver.Half,a.Velocity,Ticks,goodsOnly:true);
            if (vehicles.Count<2) return;
            bool dense=false;
            roadGrid.BuildHulls(vehicles);
            for (int i=0;i<vehicles.Count;i++)
            {
                var a=vehicles[i];
                if (!a.Mobile || a.Airborne || a.Team.Safe || a.Team.Stats.Travel!=Travel.Wheel) continue;
                a.WreckContact=null;
                var half=a.Driver?.Half ?? Routes.WreckSize(a.Team);
                var origin=a.Position;
                int link=roadGrid.First(origin);
                while (link!=0)
                {
                    int j=roadGrid.Index(link);
                    link=roadGrid.Next(link);
                    if (j==i) continue;
                    var b=vehicles[j];
                    var delta=a.Position-b.Position;
                    if (delta.sqrMagnitude>=Routes.HullRange*Routes.HullRange) continue;
                    float gap=Routes.Gap(half,a.Facing,b.Driver?.Half ?? Routes.WreckSize(b.Team),b.Facing,delta,out var normal);
                    if (gap>=0) continue;
                    // In a centred queue keep backing straight out. A shared
                    // spawn point has no bearing, so break that tie by roster order.
                    float side=Vector2.Dot(delta,normal);
                    if (side==0 && delta!=Vector2.zero) normal=delta.normalized;
                    else if (side<0 || side==0 && Precedes(a,b)) normal=-normal;
                    bool mobile=b.Mobile;
                    if (!mobile) a.WreckContact=b;
                    // The second visit sees only the remaining overlap.
                    float share=mobile && j>i ? .5f : 1;
                    // A wreck cannot yield on a second pass. Leave half a
                    // millimetre so rounding a flush contact cannot trap a slide.
                    float clearance=mobile ? 0 : .0005f;
                    var next=a.Position+normal*Mathf.Min(.1f,(clearance-gap)*share);
                    if (Map.Routes.WreckStep(a.Driver,a.Position,a.Facing,ref next,a.Facing)) a.Position=next;
                    // Refresh an extreme pile-up without applying a push twice.
                    if (!dense && (a.Position-origin).sqrMagnitude>.25f)
                    {
                        dense=true;
                        roadGrid.BuildHulls(vehicles,dense);
                        link=roadGrid.First(origin);
                        while (link!=0 && roadGrid.Index(link)<=j) link=roadGrid.Next(link);
                    }
                }
            }
        }

        internal const float BodyGap=.69f, BodyGapSquared=BodyGap*BodyGap, ProneRear=1.12f, ProneFront=.56f;

        // Distance vector from the nearest part of a prone man's centre line.
        internal static Vector2 FromBody(Vector2 delta,Vector2 axis) =>
            delta-axis*Mathf.Clamp(Vector2.Dot(delta,axis),RoadUser.Shoulder-ProneRear,ProneFront-RoadUser.Shoulder);

        // A standing walker can pass beside the legs without being pushed
        // away from the chest. Two prone bodies can also cross at the middle.
        internal static bool Precedes(Person a,Person b) => a.Team.Id!=b.Team.Id ? a.Team.Id<b.Team.Id :
            a.Slot!=b.Slot ? a.Slot<b.Slot : a.Key<b.Key;

        static float BodyOverlap(Person a,Person b,Vector2 delta,bool low,bool extended,out Vector2 normal)
        {
            if (low && extended)
            {
                var half=new Vector2((ProneRear+ProneFront)*.5f,RoadUser.Shoulder);
                delta+=(a.Facing-b.Facing)*((ProneFront-ProneRear)*.5f);
                float gap=Routes.Gap(half,a.Facing,half,b.Facing,delta,out normal);
                float side=Vector2.Dot(delta,normal);
                if (side<0 || side==0 && Precedes(a,b)) normal=-normal;
                return -gap;
            }
            if (low || extended)
            {
                var axis=low ? -a.Facing : b.Facing;
                delta=FromBody(delta,axis);
            }
            float distance=delta.magnitude;
            if (distance>.001f) normal=delta/distance;
            else
            {
                normal=low || extended ? Vector2.Perpendicular(low ? a.Facing : b.Facing) : Vector2.right;
                if (Precedes(a,b)) normal=-normal;
            }
            return BodyGap-distance;
        }

        readonly System.Collections.Generic.List<(Person walker,Vector2 at,Stance posture)> separations=new();

        // Resolve body overlap after motion, including dives and units that
        // have stopped steering. The broad phase uses the same 3 m cells.
        void ResolveBodies()
        {
            // One more pass absorbs the squeeze from a third walker in a doorway.
            if (SeparateBodies()) SeparateBodies();
        }

        // Measure every neighbour from the same pose. Adding the small offsets
        // before rounding back to map coordinates keeps a crowd independent of spawn order.
        Vector2 BodyCorrection(Person a)
        {
            double dx=0,dy=0;
            int key=(1+(int)a.Previous.y/3)*CellWidth+1+(int)a.Previous.x/3;
            for (int row=-CellWidth;row<=CellWidth;row+=CellWidth)
            for (int x=-1;x<=1;x++)
            for (var b=cells[key+row+x];b!=null;b=b.Neighbor)
            {
                if (a==b || a.BelowDeck!=b.BelowDeck) continue;
                Vector2 delta=a.Position-b.Position;
                float d2=delta.sqrMagnitude;
                if (d2>4*ProneRear*ProneRear+BodyGapSquared) continue;
                if (b.Inside || b.Aboard || b.Descent!=null || b.Helper==a || b.Duty==Duty.Evacuated) continue;
                // The two measured loading poses interlock at the shoulders.
                // Preserve core clearance without pushing their rectangular footboxes apart.
                if (d2>=BodyGapSquared && a.LoadingWith(b)) continue;
                bool mobile=b.Mobile;
                if (!mobile && a.StepsOver(Ticks)) continue;
                // The passer owns the whole correction, including the room for a prone man's legs.
                bool passing=mobile && a.Walking!=b.Walking && !a.Team.Hostile(b.Team);
                if (passing && !a.Walking) continue;
                bool low=a.Stance==Stance.Prone;
                bool extended=b.Stance==Stance.Prone || !mobile;
                if (!low && !extended && d2>=BodyGapSquared) continue;
                float depth=BodyOverlap(a,b,delta,low,extended,out var dir);
                // Make space without lifting a patient, pinned soldier or ordered crawl.
                if (low && depth>.12f && a.DiveUntil<=Ticks && a.CanSetPosture && a.Team.OrderedStance!=Stance.Prone)
                {
                    a.Stance=Stance.Crouch;
                    return BodyCorrection(a);
                }
                if (depth<=0) continue;
                float limit=d2<.55f*.55f ? .18f : .075f;
                var push=dir*Mathf.Min(limit,depth*(mobile && !passing ? .5f : 1));
                dx+=push.x;
                dy+=push.y;
            }
            return new Vector2((float)dx,(float)dy);
        }

        bool SeparateBodies()
        {
            foreach (var a in people)
            {
                if (!a.Team.Stats.Human || a.Inside || !a.Mobile || a.Descent!=null || a.Climbing || a.OnVehicleStep(Ticks) || a.Team.Isolated || a.Helper!=null) continue;
                var start=a.Position;
                var stance=a.Stance;
                // Go prone when blocked, subject to the same room checks as a dive.
                bool exposed=a.Stance==Stance.Stand && !a.Fleeing && !a.Sheltered && !a.InTrench && a.Team.OrderedStance==null &&
                    (a.Duty is Duty.Moving or Duty.SeekingShelter or Duty.Returning || a.Duty==Duty.Waiting && a.OnMarch) &&
                    (a.UnderFire(Ticks) || a.Team.Overwatch || !a.Walking && Ticks<a.FireUntil);
                if (exposed && (a.Headway<.3f || a.Steering.sqrMagnitude>1 || !a.Walking) &&
                    (a.Position-a.Previous).sqrMagnitude<Step*Step) a.Take(Stance.Prone,Ticks);
                if (a.Stance==Stance.Prone && !a.RoomToLie(Map.Routes,a.Position)) a.Stance=Stance.Crouch;
                var next=start+BodyCorrection(a);
                // Both passes share the walking stride. At rest, changing pose
                // can itself cause an overlap, which BodyCorrection must clear.
                float stride=a.FootStride;
                if (stride==0 && (a.LandedAt==Ticks || a.Passenger!=null)) stride=.3498f;
                if (stride>0 && (next-a.Previous).sqrMagnitude>stride*stride)
                    next=Vector2.MoveTowards(a.Previous,next,stride);
                if (!next.Equals(start) && (a.Passenger is not { } passenger || Person.InAidReach(Map,next,passenger.Position)) &&
                    a.KeepsTrench(Map,next) && a.ClearStep(start,next,Map.Routes) &&
                    (start.Equals(a.Previous) || a.ClearStep(a.Previous,next,Map.Routes))) a.Position=next;
                // A neighbour can shorten even a running stride to a shuffle.
                if (exposed && a.Stance==Stance.Stand && (a.Position-a.Previous).sqrMagnitude<Step*Step &&
                    (a.Position-a.Previous).sqrMagnitude<(start-a.Previous).sqrMagnitude)
                    a.Take(Stance.Crouch,Ticks);
                // Both walkers must measure the same overlap before either gives way.
                if (a.Position.Equals(start) && a.Stance==stance) continue;
                separations.Add((a,a.Position,a.Stance));
                a.Position=start;
                a.Stance=stance;
            }
            if (separations.Count==0) return false;
            foreach (var (walker,at,posture) in separations)
            {
                if (walker.Passenger!=null) walker.YieldAtPickup(at);
                walker.Position=at;
                walker.Stance=posture;
            }
            separations.Clear();
            return true;
        }

        // How near a stretch of road passes to a body lying at a place.
        internal static float LaneGap(Person body,Vector2 from,Vector2 to)
        {
            var (head,feet)=body.Line;
            return Mathf.Min(Battlefield.DistanceToLine(body.Position+head,from,to),
                Battlefield.DistanceToLine(body.Position+feet,from,to));
        }

        // Look a service stop and one step beyond the clearance needed to turn around a casualty.
        void Clearance(RoadUser driver,Vector2 target)
        {
            var at=driver.At;
            var facing=driver.TravelAxis;
            var across=Vector2.Perpendicular(facing);
            Person obstacle=null;
            float nearest=float.PositiveInfinity;
            // Include the trailing corners even when the cab is backing
            // away from a person outside the straight braking lane.
            bool truck=driver.TruckSweep;
            var half=driver.Half;
            float travel=truck ? driver.TruckTravelBound : 0;
            float approach=driver.BrakingWidth;
            const float beside=1.5f;
            float reach=truck ? Mathf.Max(approach,half.y+(half.x+driver.Axles.Rear+travel)*travel/driver.Axles.Radius) : approach;
            var rear=at-facing*half.x;
            float berth=half.magnitude+ProneRear;
            float horizon=Mathf.Max(10,berth+Routes.StoppingDistance(driver.Speed,VehicleLibrary.ServiceBrake)+driver.Speed*Step);
            var front=at+facing*horizon;
            float curve=driver.Curve;
            var padding=Vector2.one*(curve==0 ? reach : reach+beside);
            var lo=Vector2.Min(rear,front)-padding;
            var hi=Vector2.Max(rear,front)+padding;
            int x0=Mathf.Max(0,(int)lo.x/3), x1=Mathf.Min(Map.Width/3,(int)hi.x/3);
            int y0=Mathf.Max(0,(int)lo.y/3), y1=Mathf.Min(Map.Height/3,(int)hi.y/3);
            for (int y=y0;y<=y1;y++)
            for (int x=x0;x<=x1;x++)
            for (var b=cells[(y+1)*CellWidth+x+1];b!=null;b=b.Neighbor)
            {
                if (b.Recovered || b.Duty==Duty.Evacuated || driver.Against(b)) continue;
                var d = b.Position-at;
                float along=Vector2.Dot(d,facing), side=Vector2.Dot(d,across);
                // Keep the straight braking lane for walkers. A person who
                // cannot step clear also needs room for the turning truck.
                bool mobile=b.Mobile;
                // Round a bend the flank closes in on whoever stands beside it, no faster than he can step clear.
                float gap=Mathf.Abs(side)-half.y;
                if (curve*side>0 && gap<beside && along>-1 && along<=half.x+.3f && mobile && b.Team.Stats.Human)
                    driver.SlowTo((1.2f+2*Mathf.Max(0,gap-.3f))/(Mathf.Abs(curve)*(along+driver.Lever)));
                // Someone rounding the nose steps in and out of the lane at its
                // edge. Edging up each time would pin them to the bumper.
                float room=b==driver.WaitedFor && b.Walking && b.Velocity.sqrMagnitude>.04f && along>half.x-1 ? 1 : 0;
                bool inLane=along>=-half.x && along<=horizon && (mobile || along>0) &&
                    Mathf.Abs(side)<=(along<half.x ? half.y : approach)+room;
                bool swept=truck && !mobile && driver.CanSweepBody(along,side,half,travel);
                if (!inLane && !swept) continue;
                // His turn leads past whoever stays there. He feels his way round them at a walk, and each step keeps off them.
                if (driver.Threading && b.Velocity.sqrMagnitude<.04f) { driver.SlowTo(1.2f); continue; }
                if (swept || !mobile && LaneGap(b,at,target)<driver.Passing-.1f)
                {
                    driver.BrakeForPerson(along-berth,4);
                    // Plan the bypass only once close enough to see the turn around the body.
                    if (along<=10 && d.sqrMagnitude<nearest) { nearest=d.sqrMagnitude; obstacle=b; }
                }
                else
                {
                    // Include the next stride when someone is cutting across
                    // the nose; neither body sees the other's step until next tick.
                    float margin=b.CrossingFront==driver ? .85f : .5f;
                    driver.BrakeForPerson(along-driver.HalfLength-margin,5);
                    // Someone who has not stepped clear in five seconds (at a
                    // firing position, at work) is driven round like a body.
                    if ((driver.HeldFor>=100 || !mobile && driver.Still>=100 && driver.Pace<.05f) && along>0 && d.sqrMagnitude<nearest)
                    { nearest=d.sqrMagnitude; obstacle=b; }
                }
                if (driver.Pace<.05f && driver.HeldBy==null) driver.HeldBy=b;
            }
            if (obstacle==null) return;
            LookRound(driver,13);
            driver.AvoidBody(Map.Routes,obstacle,Ticks);
        }

        bool PeopleComeOut(RoadUser driver)
        {
            if (!driver.Awaits(out var at,out float range)) return false;
            int x0=Mathf.Max(0,(int)(at.x-range)/3), x1=Mathf.Min(Map.Width/3,(int)(at.x+range)/3);
            int y0=Mathf.Max(0,(int)(at.y-range)/3), y1=Mathf.Min(Map.Height/3,(int)(at.y+range)/3);
            for (int y=y0;y<=y1;y++)
            for (int x=x0;x<=x1;x++)
            for (var b=cells[(y+1)*CellWidth+x+1];b!=null;b=b.Neighbor)
                if (driver.WalksOut(b)) return true;
            return false;
        }

        // A turn sweeps ground on every side, not just the lane ahead.
        void LookRound(RoadUser driver,float range)
        {
            driver.Bystanders.Clear();
            var at=driver.At;
            int x0=Mathf.Max(0,(int)(at.x-range)/3), x1=Mathf.Min(Map.Width/3,(int)(at.x+range)/3);
            int y0=Mathf.Max(0,(int)(at.y-range)/3), y1=Mathf.Min(Map.Height/3,(int)(at.y+range)/3);
            for (int y=y0;y<=y1;y++)
            for (int x=x0;x<=x1;x++)
            for (var b=cells[(y+1)*CellWidth+x+1];b!=null;b=b.Neighbor)
                if (!b.Recovered && b.Duty!=Duty.Evacuated && b.Team.Stats.Human && !driver.Against(b)) driver.Bystanders.Add(b);
        }
    }

    // How a squad goes about its orders, chosen by the player. In Auto the men decide.
    internal enum Tempo : byte { Auto, Fast, Quiet }

    internal sealed partial class Section
    {
        internal Tempo Tempo;
        internal bool Stealth => Tempo==Tempo.Quiet;
        // Chosen while they are on their way, it holds for the rest of it.
        internal void SetTempo(Tempo tempo)
        {
            Tempo=tempo;
            if (MarchOrder==LastOrder && Accepted.Purpose is MovePurpose.Direct or MovePurpose.Other or MovePurpose.Attack)
                RunOrder=tempo==Tempo.Fast ? LastOrder : -1;
        }
        internal bool OpenWedge;
        internal Vector2? BrokenApproach;
        internal Vector2 StepOff;
        int marchTick=-1;

        internal enum ScreenPhase { None, Growing, Crossing }
        internal ScreenPhase Screen;
        // They run by their own choice until no more than this is left of the way. Negative if they don't.
        internal float DashLeft=-1;
        // The order to a house on which they have come under fire, and whether from armour they can do nothing to.
        internal int RunInOrder=-1;
        internal bool RunInAll;
        internal bool RunsFromArmour => RunInAll && RunInOrder==LastOrder;
        internal bool Advancing => (RunOrder==LastOrder || DashLeft>=0) &&
            Accepted.Purpose is MovePurpose.Direct or MovePurpose.Other or MovePurpose.Attack;
        internal bool RunningTogether => Advancing && !Overwatch && Screen==ScreenPhase.None &&
            PreferredGround!=MarchGround.Cover && Street.Half==0 && TrenchOrder!=LastOrder && !Accepted.Approach;

        internal bool AcrossRun(Vector2 center,float radius) =>
            (center-Position).sqrMagnitude<32*32 && Battlefield.DistanceToLine(center,StepOff,Destination)<radius+3;

        // Wait only at the sheltered start of a run. A late order can use
        // an existing screen immediately, and a failed throw cannot stall it.
        internal void CheckScreen(Skirmish game,int tick)
        {
            Screen=ScreenPhase.None;
            bool waiting=Leader.Sheltered && (Position-StepOff).sqrMagnitude<1;
            foreach (var cloud in game.Map.Smoke)
            {
                if (Hostile(cloud.Side)) continue;
                var at=cloud.Center(tick,out float radius).Ground();
                if (waiting && radius<SmokeCloud.MaxRadius && AcrossRun(at,SmokeCloud.MaxRadius))
                    Screen=ScreenPhase.Growing;
                else if (cloud.Opacity(tick)>=.25f && AcrossRun(at,radius))
                {
                    Screen=ScreenPhase.Crossing;
                    return;
                }
            }
            // Canisters land after the squad steps. From the next tick the cloud owns the wait.
            if (!waiting || Screen!=ScreenPhase.None) return;
            foreach (var (_,round) in game.SmokeThrows)
                if (tick<=round.Lands && !Hostile(round.Side) && AcrossRun(round.Landing.Ground(),SmokeCloud.MaxRadius))
                {
                    Screen=ScreenPhase.Growing;
                    return;
                }
        }

        // Snapshot once after radio delivery but before the first walker
        // advances. A turn of the guide's head must not swing the whole group.
        internal void PrepareMarch(Battlefield map,int tick)
        {
            if (marchTick==tick) return;
            marchTick=tick;
            var nav=map.Routes;
            Person guide=null, lead=null;
            float rear=0, guideLeft=0, spread=1;
            bool together=RunningTogether;
            float pace=float.PositiveInfinity;
            Vector2 across=default;
            bool narrow=false, survey=!Street.Junction && tick>=Street.Next;
            foreach (var p in People)
            {
                // Break contact at each man's own pace. The wounded still have their escort.
                p.Marching=p.InFile(tick) && !p.BreakingContact;
                if (!p.Marching) continue;
                if (together) pace=Mathf.Min(pace,p.FreePace);
                if (survey && p.Leg!=Vector2.zero &&
                    (lead==null || Vector2.Dot(p.Position-lead.Position,Heading)>0)) lead=p;
                p.MarchSide=Vector2.zero;
                if (guide==null)
                {
                    guide=p;
                    guideLeft=p.RouteLeft;
                    p.Lag=0;
                    // Both files use the same width until the next guide snapshot.
                    across=Vector2.Perpendicular(p.Leg);
                    var front=p.Position+p.Leg*4;
                    bool clear=nav.ClearStrideArea(front);
                    if (!clear)
                        narrow=!nav.Free(front+across*4,Travel.Foot) || !nav.Free(front-across*4,Travel.Foot);
                    if (!OpenWedge && (together && !narrow || clear && PreferredGround==MarchGround.Cover &&
                        TrenchOrder!=LastOrder && !p.InPassage && guideLeft>9 &&
                        nav.ClearStrideArea(front-across*6) && nav.ClearStrideArea(front+across*6)))
                        spread+=.72f*Mathf.InverseLerp(9,20,guideLeft);
                    continue;
                }
                var delta=guide.Position-p.Position;
                bool projected=false;
                if (TrenchOrder!=LastOrder && !p.InPassage && !guide.InPassage && delta.sqrMagnitude<576 &&
                    Vector2.Dot(guide.Leg,p.Leg)>.72f)
                {
                    var offset=p.MarchOffset-guide.MarchOffset;
                    if (!together) offset.x*=spread;
                    offset.y*=spread;
                    if (narrow)
                    {
                        offset.x=Mathf.Clamp(offset.x,-Person.FileOffset,Person.FileOffset);
                        offset.y+=offset.x>0 ? .9f : 0;
                    }
                    float error=Vector2.Dot(delta,across)+offset.x;
                    // Follow the assigned route when the guide is beyond a wall.
                    var side=across*Mathf.Clamp(error,-2,2);
                    var ahead=p.Position+guide.Leg*5+side;
                    if (nav.OpenSegment(p.Position,ahead,Travel.Foot))
                    {
                        p.Lag=Vector2.Dot(delta,guide.Leg)-offset.y;
                        p.MarchSide=together ? side : across*Mathf.Clamp(error*.66f,-1.35f,1.35f);
                        projected=true;
                    }
                }
                // A detour on another leg is not a gap in the file.
                if (!projected) p.Lag=together ? 0 : p.RouteLeft-guideLeft;
                rear=Mathf.Max(rear,p.Lag);
            }
            // A man setting the escort's course cannot also steer off the escort.
            if (escortStride.Companion is { } companion && companion!=guide) companion.MarchSide=Vector2.zero;
            ReleaseFiles(map,tick,lead);
            foreach (var p in People)
            {
                if (!p.Marching) continue;
                float check=Mathf.Clamp((rear-p.Lag-1.5f)*.085f,0,.44f);
                // The front sets a pace everyone can hold. A straggler can use his own full stride.
                p.MarchLimit=p==RestMate ? 0 : marchLimit*(1-check)+Mathf.Max(0,p.Lag)*.66f;
                p.MarchPace=together ? (pace*(1-check)+p.Lag*.66f)/p.FreePace :
                    1-check+Mathf.Clamp(p.Lag*.13f,-.32f,.32f);
            }
        }
    }

    // Whoever follows a way across the ground: a soldier, or a vehicle with its crew.
    internal sealed partial class Person : IPasser
    {
        public Vector2 Position, Previous, Facing;
        internal Vector2 PreviousFacing;
        // What the traffic around him leaves of his speed.
        public float Headway=1;
        internal RoadUser Driver;
        // His way, and the next point on it.
        readonly List<Vector2> steps=new();
        int cursor;
        internal WheelSteer wheels;
        PlannedTurn turn;

        internal (List<Vector2> path,int next) Way => (steps,cursor);
        internal float Rack => wheels.Rack;
        internal bool Turning => turn.Active;
        internal bool Threading => turn.Settled;

        // A straight road can lead to the turn-in point all the way from the pickup.
        bool AtBay => Docking && (cursor+1==steps.Count || cursor+2==steps.Count && (Position-steps[cursor]).sqrMagnitude<=4*TurnRadius*TurnRadius);
        // The room he turns in and the way to it, until he only has to back into the bay.
        internal (Routes.Strip room,float way)? Dock => Docking && steps.Count>1 && (cursor+1<steps.Count || wheels.LiningUp) ?
            (WheelSteer.DockSweep(steps[steps.Count-1],steps[steps.Count-2]),
                wheels.LiningUp ? 0 : Mathf.Max(0,RouteLeft-(steps[steps.Count-1]-steps[steps.Count-2]).magnitude)) : null;

        // Neither his bay, nor somebody he lets past, nor a place he backs to decides where he rolls.
        bool Unbound => !AtBay && Driver.YieldingTo==null && !Driver.ReverseStop.HasValue;
        // His road leads back past him, and 25 m or more of it are left to turn round for.
        bool LeadsBack => Vector2.Dot(Facing,(steps[cursor]-Position).normalized)<.26f && RouteLeft>=25;
        // Points on the way drop out once the road past them is clear, so he follows a fitted curve without stopping at each of
        // them. Never one agreed for letting somebody past, nor the last before a bay until he pulls up there. The ground beside
        // something he goes round may have cleared, but the inside of that bend is still taken.
        void CutAcross(Routes nav,float speed,float ahead,float brake,bool correcting=false,Vector2? round=null)
        {
            bool docking=Docking;
            if (leadIn>0 && Answers(nav.Tick)) leadIn=0;
            while (cursor+1<steps.Count-leadIn && (!docking || cursor+2<steps.Count && !correcting) && Driver?.YieldingTo==null &&
                Driver?.ReverseStop!=steps[cursor] && !(Rearward && rearward==steps[cursor]) && (steps[cursor]-Position).magnitude<ahead &&
                (round is not { } bend || Battlefield.DistanceToLine(bend,Position,steps[cursor+1])>=ahead) &&
                wheels.CanSkip(nav,Position,Tracked && Backing ? -Facing : Facing,steps[cursor],steps[cursor+1],Driver?.Half.y ?? 0,Driver)) ++cursor;
            if (docking && cursor+2==steps.Count && wheels.PullUp(nav,Driver,Position,Facing,speed,steps[cursor],steps[cursor+1],Axles,brake)) ++cursor;
        }

        // A driver looks at the road he will be on in a moment, not at the metre before his bumper.
        const float LookSeconds=1.5f;
        float LookDistance(float speed) => Driver is { YieldingTo:null, ReverseStop:null } && !Docking
            ? Mathf.Clamp(speed*LookSeconds,2*Driver.HalfLength,12) : 0;

        // The point on his road that he steers at: that far ahead, as long as the hull can go straight to it.
        Vector2 LookAhead(Routes nav,float speed)
        {
            var point=steps[cursor];
            float ahead=LookDistance(speed);
            if (ahead==0) return point;
            float seen=(point-Position).magnitude, left=ahead-seen, turned=0;
            var way=point-Position;
            for (int i=cursor;left>0 && i+1<steps.Count && steps[i]!=rearward;i++)
            {
                // On the curve he comes to stand by, a cut would bring him in askew.
                if (i+1>=steps.Count-leadIn) left=Mathf.Min(left,Driver.HalfLength-(point-Position).magnitude);
                if (left<=0) break;
                var leg=steps[i+1]-steps[i];
                float length=leg.magnitude;
                // Straight across a bend he would leave his road by the way there times the angle, over eight (a chord's height).
                // He looks round it only as far as that stays in the room his road keeps.
                if (Tracked) turned+=BattleMath.Angle(way,leg)*Mathf.Deg2Rad;
                way=leg;
                if (turned>0) left=Mathf.Min(left,8*Routes.Leeway/turned-seen);
                if (left<=0) break;
                var on=length<=left ? steps[i+1] : steps[i]+leg*(left/length);
                // As far along it as he can go straight, so that his aim moves on with him and never jumps back to the bend.
                while (!Clear(on))
                {
                    if ((on-point).sqrMagnitude<.3f*.3f) return point;
                    on=(point+on)*.5f;
                    left=0;
                }
                point=on;
                left-=length;
                seen+=length;
            }
            // The bend itself lies behind him now.
            while (cursor+1<steps.Count && steps[cursor]!=point && steps[cursor]!=rearward &&
                Vector2.Dot(Position-steps[cursor],steps[cursor+1]-steps[cursor])>0 && Clear(steps[cursor+1])) ++cursor;
            return point;

            bool Clear(Vector2 to) => nav.OpenSegment(Position,to,Travel.Wheel,avoidTrench:true) &&
                nav.Pinch(Position,to,Driver.Half.y+.05f,.75f)==null && nav.ParkedClear(Position,to,Travel.Wheel,Driver);
        }

        internal void PullOver(Vector2 turn,Vector2 shoulder,Vector2 rejoin)
        {
            EndTurn();
            steps.Insert(cursor,rejoin);
            steps.Insert(cursor,shoulder);
            if ((Position-turn).sqrMagnitude>.01f) steps.Insert(cursor,turn);
            Rerouted();
        }

        internal static Vector2 MusterFacing(Profile stats,int id,int turn)
        {
            float angle=stats.Human ? turn*2.37f : id*1.81f;
            return new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle));
        }

        internal bool Scrapped;
        // A lost hull lies there until somebody salvages it, takes it over or builds on the place.
        internal bool Cleared => Scrapped && !Team.Stats.Human && Health is (Condition.Dead or Condition.Unable);
        internal bool HullPresent => Team.Stats.Travel==Travel.Wheel && !Team.Safe && !Recovered && !Cleared;

        public Vector2 Velocity, Steering;
        internal float FootStride;
        public Person Neighbor;
        public float Turn;
        public readonly float PersonalPace;
        int jammed;
        // Short indicates unreachable ground; Stalled is a temporary hold.
        internal bool Short, Stalled;
        // A rest may empty the path while the original order still has ground to cover.
        internal bool MarchPaused => Duty is Duty.Resting or Duty.SeekingShelter &&
            OnMarch && settleOrder!=LastOrder && (Position-Goal).sqrMagnitude>AtPostSquared;
        internal bool TravelPending => Flight!=null && Duty==Duty.Moving || Walking || Stalled || Aligning || MarchPaused;
        internal bool BusDeployed => Team.Stats==Profile.FieldBus && Mobile && !Crew.Disabled && !Team.Isolated &&
            Team.Supply==null && !TravelPending && Duty!=Duty.Moving;
        internal bool HeldUp => Stalled && !Walking && Mobile;
        internal bool CanStepAside(int tick) => !TravelPending && (Duty is Duty.Waiting or Duty.Holding) && GivesGround(tick);
        // Once for every order, so that he never goes to and fro in front of the same enemy.
        internal bool CanBackOff(int tick) => Walking && Duty==Duty.Moving && Free && Reaction.BrokeOrder!=LastOrder && GivesGround(tick);
        bool GivesGround(int tick) => !AtGunControls && Flight==null && Mobile && !Crew.Disabled && Building==null && HasTeamOrder &&
            !Team.Holding && !Team.InboundOrder && Team.Work==null && !Team.Bridging && Team.Supply==null &&
            tick>=Team.TransferUntil && !TrenchDuty && tick>=Team.PackUntil &&
            !(Team.LaidAt>=0 && Profile.Battery(Team.Role));
        int tailCursor = -1, stalledAt, retries;
        Duty heldDuty;
        Vector2 progressGoal;
        Vector2 closedStep;
        int closedUntil, overUntil;
        // Leaving releases the window before he clears the same doorstep he crossed on the way in.
        internal Structure ClearingDoor;
        internal bool StepsOver(int tick) => tick<overUntil || ClearingDoor!=null ||
            SeekingEntry && !Inside && Building?.BesideDoor(Position)==true;
        internal bool Skirts => detourFound;
        bool BlockedHere(int tick) => Short && tick<closedUntil && (Position-closedStep).sqrMagnitude<=9;

        // Looks again himself. A comrade who stood in the way may have moved on.
        internal bool StillBlocked(Battlefield map,int tick)
        {
            if (BlockedHere(tick) && StepOpen(map)) closedUntil=0;
            return BlockedHere(tick);
        }
        bool StepOpen(Battlefield map) => map.StepClear(this,closedStep) && ClearStep(Position,closedStep,map.Routes);
        float closestGoal, shortestRoute;
        int independentUntil, nextReplan, nextBypass;
        internal Person Blocker;
        internal System.Collections.Generic.List<Person> FallenNearby;
        internal Person WreckContact;
        float tail;

        internal int Stall { get; private set; }
        void Progressed() => Stall=0;
        // What a check reports about a traveller that has stopped making progress.
        internal string Trace(Routes nav) =>
            $"{Duty} at {Position} to {destination}, step {cursor}/{steps.Count}{(Walking ? $" next {steps[cursor]}" : "")}, "+
            $"route left {(Walking ? Remaining() : 0):F0} m, speed {Velocity.magnitude:F2}, headway {Headway:F2}, no progress {Stall}, jam {jammed}, "+
            $"stalled {Stalled} (retries {retries}), free {nav.Free(Position,Team.Stats.Travel)}, planned {plannedAt}/{nav.RevisionOf(Team.Stats.Travel)}"+
            (detourTried >= 0 ? $", way round {(detourFound ? "found" : "not found")} at tick {detourTried}" : "")+
            (Driver == null ? "" : $", driver waiting {Driver.Waiting}, yielding to {Driver.YieldingTo?.Name ?? "nobody"}, still {Driver.Still}, pace {Driver.Pace:F2}"+
                (Driver.HeldBy != null ? $", held by {Driver.HeldBy.ReportName} ({Driver.HeldBy.Team.Role}, {Driver.HeldBy.Duty}{(Driver.HeldBy.Mobile ? "" : ", down")}) {(Driver.HeldBy.Position-Position).magnitude:F1} m away" : "")+
                (Driver.Behind != null ? $", behind {Driver.Behind.Name}{(Driver.Behind.Moving ? "" : " (parked)")} {(Driver.Behind.At-Position).magnitude:F1} m away" : ""));
        // How much of his way is left once the stretch under fire that begins here is behind him, or -1 if none does or it is only a few steps. A gap in it
        // counts where the whole file has room in it.
        internal float LeftBehind(KnownFire fire)
        {
            float way=Remaining(), left=way, last=way, end=-1;
            var at=Position;
            for (int i=cursor;!pendingFoot && i<steps.Count && last-left<(end<0 ? Skirmish.LocalReach : Section.SupportReach);)
            {
                var next=Vector2.MoveTowards(at,steps[i],Skirmish.LocalReach);
                left-=(next-at).magnitude;
                if (!fire.Quiet(at,next)) last=end=Mathf.Max(0,left);
                at=next;
                if (at==steps[i]) ++i;
            }
            return way-end<Skirmish.LocalReach ? -1 : end;
        }

        internal float RouteLeft => Walking ? Remaining() : 0;

        // Metres of route left: to the next waypoint, then along the rest.
        float Remaining() => Remaining(out _,out _);

        float Remaining(out Vector2 leg,out float distance)
        {
            leg=(pendingFoot ? destination : steps[cursor])-Position;
            distance=leg.magnitude;
            if (pendingFoot) return distance;
            if (tailCursor != cursor)
            {
                tailCursor = cursor;
                tail = 0;
                for (int i = cursor+1; i < steps.Count; ++i) tail += (steps[i]-steps[i-1]).magnitude;
            }
            return distance+tail;
        }

        void Replan(Battlefield map) => Route(map,destination,Duty,replanning:true);

        internal bool Delayed => Stall>=30;
        internal const float FileOffset=1.65f;
        internal bool InPassage;
        internal Vector2 Leg;
        // Return the walking state used for this tick's neighbour checks.
        internal bool CheckPassage(Routes nav)
        {
            // The guide can replace MarchGoal before the local order
            // arrives. Preserve the last accepted post across rest or aid.
            if (HasTeamOrder) postOrder=Team.TrenchOrder==LastOrder && Goal==MarchGoal ? LastOrder : -1;
            if (!Walking) { InPassage=false; return false; }
            var next=steps[cursor];
            var delta=next-Position;
            Leg=delta.normalized;
            InPassage=Delayed || FollowingTrench;
            if (InPassage || nav.ClearStrideArea(Position)) return true;
            var side=Vector2.Perpendicular(Leg)*FileOffset;
            // Reuse the unit leg for the two-metre probe, stopping at the waypoint.
            var ahead=delta.sqrMagnitude<=4 ? next : Position+Leg*2;
            InPassage=!nav.Free(Position+side,Travel.Foot) || !nav.Free(Position-side,Travel.Foot) ||
                !nav.Free(ahead+side,Travel.Foot) || !nav.Free(ahead-side,Travel.Foot);
            return true;
        }

        // Nobody can stand where he has fallen, dead or wounded, along the whole length of his body.
        internal bool Lying => !Mobile && Team.Stats.Human && !Team.Safe && !Inside && !Recovered && !Aboard && Duty!=Duty.Evacuated;
        internal bool LiesOn(Vector2 point) => Lying &&
            Skirmish.FromBody(point-Position,Facing).sqrMagnitude<Skirmish.BodyGapSquared;

        internal void NoteBlocker(Person other,float distanceSquared,int tick)
        {
            if (distanceSquared>4 || !other.Mobile && StepsOver(tick)) return;
            if (!other.Mobile && other.Duty!=Duty.Evacuated) (FallenNearby ??= new(2)).Add(other);
            // A casualty on the waypoint cannot step aside. Turn before reaching its legs.
            if (!Delayed && Skirmish.FromBody(steps[cursor]-other.Position,other.Facing).sqrMagnitude>
                Skirmish.BodyGapSquared) return;
            var leg=steps[cursor]-Position;
            if (other.Walking && other.Mobile && Vector2.Dot(leg,other.steps[other.cursor]-other.Position)>=0 &&
                (!other.Delayed || Stall<60)) return;
            Vector2 To(Person p) => p.Mobile ? p.Position-Position : -Skirmish.FromBody(Position-p.Position,p.Facing);
            var ahead=To(other);
            if (Vector2.Dot(ahead,leg)<=0 || Battlefield.DistanceToLine(ahead,Vector2.zero,leg)>=.85f) return;
            if (Blocker==null || ahead.sqrMagnitude<To(Blocker).sqrMagnitude) Blocker=other;
        }

        Vector2? stepBack;

        // Pass the nearer shoulder. In a pinch check both sides before asking
        // the man at his post to share the width of the passage.
        internal void PassStationary(Battlefield map,Person guard,float proximity)
        {
            bool trench=FollowingTrench;
            if (!trench && Duty is not (Duty.Moving or Duty.Returning or Duty.SeekingShelter)) return;
            var ahead=guard.Position-Position;
            // A linked entrance is narrower than two bodies. A guard on the
            // threshold must clear the step itself, even on the final leg.
            if (Building is { LinkedEntrance:true } && SeekingEntry && Post>=0 &&
                guard.Mobile && !guard.SeekingEntry && !Team.Hostile(guard.Team) &&
                ((guard.stepBack ?? guard.Position)-Entrance).sqrMagnitude<Skirmish.BodyGapSquared &&
                (Position-Entrance).sqrMagnitude<Skirmish.BodyGapSquared*4)
            {
                var across=Vector2.Perpendicular((Entrance-Building.Center).normalized)*Skirmish.BodyGap;
                if (Vector2.Dot(across,ahead)<0) across=-across;
                if (!guard.MakeRoom(map,Entrance+across)) guard.MakeRoom(map,Entrance-across);
                return;
            }
            float along=Vector2.Dot(ahead,Leg);
            if (along<=0 || (!trench || cursor==steps.Count-1) && (steps[cursor]-Position).sqrMagnitude<=along*along) return;
            var side=Vector2.Perpendicular(Leg);
            float offset=Vector2.Dot(ahead,side);
            // Formation spacing belongs to the marching file, not to the next squad.
            float clearance=!InPassage && guard.Team==Team && OnMarch ? 1.25f : Skirmish.BodyGap;
            if (Mathf.Abs(offset)>=clearance) return;
            if (offset>=0) { side=-side; offset=-offset; }
            if (InPassage && guard.Mobile && !Team.Hostile(guard.Team) &&
                OtherShoulder(map,guard,side*clearance))
            {
                side=-side;
                offset=-offset;
            }
            Steering+=side*((clearance+offset)*Mathf.Min(1.7f,proximity*3));
        }

        bool OtherShoulder(Battlefield map,Person guard,Vector2 across)
        {
            var post=guard.stepBack ?? guard.Position;
            bool Fits(Vector2 at) => KeepsTrench(map,at) && ClearStep(Position,at,map.Routes);
            if (Fits(post+across)) return false;
            if (Fits(post-across)) return true;

            // Wait until the walker reaches him. A bend farther up the passage
            // can make the apparent side change with every stride.
            var gap=post-Position;
            if (guard.Stance==Stance.Prone) gap=Skirmish.FromBody(gap,-guard.Facing);
            if (Stance==Stance.Prone) gap=Skirmish.FromBody(gap,Facing);
            if (!guard.stepBack.HasValue && Vector2.Dot(gap,Leg)>Skirmish.BodyGap) return false;
            if (Fits(post+across*.5f)) guard.MakeRoom(map,post-across*.5f);
            return false;
        }

        bool MakeRoom(Battlefield map,Vector2 beside)
        {
            if (Duty!=Duty.Waiting || InCare || !KeepsTrench(map,beside) ||
                !ClearStep(Position,beside,map.Routes) || !map.StepClear(this,beside)) return false;
            stepBack??=Position;
            // Shuffle takes half the steering speed and brakes within a walking step.
            Steering+=(beside-Position)*(2/Skirmish.Step);
            return true;
        }

        // Separation alone cannot escape a head-on stop because the
        // forward-progress fallback cancels sideways steps.
        void StepAround(Battlefield map,int tick)
        {
            nextBypass=tick+40;
            // A casualty can occupy the bend itself. Reuse the floor
            // search so the bypass can go either way around that turn.
            if (FollowingTrench)
            {
                if (ShoveUp(map,tick)) return;
                if (PassInTrench(map,body:Blocker))
                {
                    FollowTrench();
                    detourAt=nextBypass;
                }
                else if (Blocker.Lying && !Blocker.LiesOn(destination)) StepOver(tick);
                return;
            }
            var nav=map.Routes;
            var next=steps[cursor];
            // A shoulder step cannot lead back to an occupied bend. Reserve the
            // casualty in the same search used to get around a parked vehicle.
            if (!Blocker.Mobile && WallLink.Wall==null && runnerCut==null && nav.DetourSpare)
            {
                PassVehicle(nav,Blocker.Previous,Blocker.PreviousFacing,tick,avoidStep:true);
                if (detourFound) return;
                if (SeekingEntry && DetourFailed(tick))
                {
                    StepOver(tick);
                    return;
                }
            }
            if ((next-Position).sqrMagnitude<=2.25f) return;
            var forward=(next-Position).normalized;
            var across=Vector2.Perpendicular(forward);
            var center=Blocker.Previous;
            // Opposing walkers both keep right. A stopped queue may have
            // only a slim strip of clear ground along one side.
            if (Blocker.Walking || Vector2.Dot(center-Position,across)>=0) across=-across;
            for (int side=0;side<4;side++,across=-across)
            {
                var via=center+across*(side<2 ? 1.65f : .95f);
                if (!nav.Cruise(Position,via,Travel.Foot) || !nav.Cruise(via,next,Travel.Foot)) continue;
                // A sidestep must beat the old best distance before it counts as progress.
                steps.Insert(cursor,via);
                tailCursor=-1;
                detourAt=tick+32;
                independentUntil=tick+60;
                return;
            }
        }
        // The direction to turn to once arrived: where the order pointed.
        Vector2 face;
        // Standing, it comes round on the spot until its front points that way.
        internal void FaceFront(Vector2 way) => face=way;

        internal Vector2 MarchGoal, MarchOffset, MarchSide;
        internal Vector2? Alarm(int tick) => tick<alarmUntil && (Team.Stats.Human || tick<pressureUntil) ? danger : Team.Guard;
        internal Vector2? MarchThreat(int tick) => Alarm(tick) ?? RecentReport(tick)?.Position;

        internal float Lag, MarchPace, MarchLimit;
        internal bool Marching;
        internal bool Approaching => Walking && Duty==Duty.Moving && !Pinned && !Delayed;
        internal bool InFile(int tick) => Approaching && OnMarch && !Short && tick>=DiveUntil;
        internal bool OnMarch => HasMarch && Goal==MarchGoal;
        bool HasMarch => Team.MarchOrder==Team.LastOrder && HasTeamOrder &&
            Mobile && Team.Work==null && Team.Garrison==null && Building==null && !Inside &&
            patient==null && Helper==null;

        // A local dash and an ordered run cost the same effort. Only the
        // latter lasts for the whole march.
        const float RunBonus=1.94f, RoadPace=1.12f;
        float GroundSpeed => Team.Vehicle?.GroundSpeed(Team.Field?.Surfaced(Position)!=false,Velocity.magnitude,GroundLoad) ?? Team.Speed;
        internal static float Pace(float speed,float run,float personal,float tired) =>
            (speed+RunBonus*run)*personal*(1-tired*Laws.TiredLoss)*(run>0 ? 1.05f : 1);
        float Pace(float run) => Pace(GroundSpeed,run,PersonalPace,Fatigue);
        internal static float RunShare(float tired) => Mathf.InverseLerp(.81f,.4f,tired);
        internal float ReliefPace(Condition health,float tired) => Pace(Team.Speed,health==Condition.Fit ? RunShare(tired) : 0,
            PersonalPace,0)*(health==Condition.Injured ? Laws.WoundedPace : 1);
        internal float FreePace => Pace(RunEffort);
        float FootSpeed(Routes nav,Vector2 heading,float speed) => Mathf.Min(speed*nav.FootGrade(Position,heading,RunEffort==0 && Stance!=Stance.Prone),6.4f);
        internal float Stride(Routes nav,int tick) => FootSpeed(nav,Leg,TravelSpeed(tick,RunEffort,Sneaking(tick)));
        // Lying flat is no help against a gun that drives up to them, nor in front of the house they were told to go into. However
        // hard they are pressed, they run until it can't see them.
        internal bool Fleeing => ((Team.PausedFor==OrderPause.Breaking || Team.AwaitsRounds && Team.RunOrder==LastOrder) && Walking && Duty==Duty.Moving || RunsIn) && HasTeamOrder && !Inside && patient==null && Helper==null;
        // Fired at on the way they run all of it and nothing pins them. Only whoever still owes the enemy a burst stops for it, but not
        // on the last rush, nor for a gun they have no answer to.
        // A house that is held against them they fight their way into.
        bool RunsToHouse => Team.RunInOrder==LastOrder && SeekingEntry && Post>=0 && Duty is Duty.Moving or Duty.Waiting;
        bool RunsIn => RunsToHouse && (Team.RunsFromArmour || !AnswersFire && !Guards || RouteLeft<=Pace(1)*RushTicks(ScanTurn)*Skirmish.Step);
        bool NailedDown => Pinned && !Fleeing;
        bool MarchStride => Health==Condition.Fit && !NailedDown && patient==null && Helper==null &&
            Duty is Duty.Moving or Duty.SeekingShelter or Duty.Returning;
        bool rushing;
        bool OrderedRun => Team.RunOrder==LastOrder && Duty==Duty.Moving && OnMarch || Dashes || RunsToHouse || Fleeing ||
            Team.Tempo==Tempo.Fast && SeekingEntry && Duty==Duty.Moving;
        internal bool Dashes => Team.DashLeft>=0 && Approaching && OnMarch && Remaining()>Team.DashLeft;
        // Loss of nerve may keep a runner behind cover. In the open a
        // real pin still triggers the normal search for a refuge.
        bool CommittedRun => Walking && !NailedDown && Health!=Condition.Exhausted &&
            (OrderedRun && (!Sheltered || !Shaken || Fleeing) || Team.Overwatch && CanBound && OnMarch && !Sheltered);
        bool Hurries => Walking && Health==Condition.Fit && !NailedDown && (rushing || OrderedRun);
        float RunEffort => Hurries && Stance==Stance.Stand ? RunShare(Fatigue) : 0;
        internal bool Running => RunEffort>.05f && Vector2.Dot(Velocity,Facing)>Laws.RunTransition;
        // Still on his way up from the ground to run.
        bool SetsOffRunning => Hurries && Stance!=Stance.Stand;
        internal Going Going => Running || SetsOffRunning ? Going.Runs :
            Duty!=Duty.Moving || Inside || Velocity==Vector2.zero ? Going.Stands : Stance==Stance.Prone ? Going.Crawls : Going.Walks;

        // A distant sighting can put a squad on alert without spoiling a flank.
        internal bool Sneaking(int tick) => Team.Quietly && Team.OrderedStance!=Stance.Stand &&
            (CanSetPosture || Inside && Mobile && !Fighting) && Team.Work==null && !Serving &&
            !OrderedRun && !rushing && !UnderPressure && tick>=pressureUntil &&
            (tick>=alarmUntil || (danger-Position).sqrMagnitude>Look.CloseSquared) &&
            tick>=DiveUntil && tick>=ThrowUntil && !RecentlyFired(tick);

        internal bool TrenchDuty => Team.TrenchOrder==LastOrder && OnMarch;
        // The queue placeholder keeps the order active but gives no safe first step over a bank.
        bool AwaitingPostRoute => pendingFoot && Duty==Duty.Moving && OwnPost;
        internal const float AtPostSquared=.25f;
        internal bool AtTrench => TrenchDuty && InTrench && !TravelPending && (Position-Goal).sqrMagnitude<AtPostSquared;

        // A sideways step must leave a clear return to the next bend. The
        // last body correction can happen after the route has finished.
        internal bool KeepsTrench(Battlefield map,Vector2 point)
        {
            bool moving=Walking && !AwaitingPostRoute;
            if (!trenchRoute && (moving || !InTrench && !OwnPost)) return true;
            if (!moving && map.CutWeight(Position)<Battlefield.TrenchFloor) return true;
            return TrenchWalk.OnFloor(map,Position,point) &&
                (Previous==Position || TrenchWalk.OnFloor(map,Previous,point)) &&
                (!moving || TrenchWalk.Open(map,point,steps[cursor]));
        }

        int nextRegroup, catchUpUntil;
        bool regrouped;

        bool TryApproach(Battlefield map,Vector2 at,Section vehicle=null) => TryApproach(map,at,vehicle,float.PositiveInfinity,out _);
        bool TryApproach(Battlefield map,Vector2 at,Section vehicle,float longest,out bool far)
        {
            far=false;
            bypass??=new(12);
            bool blocked=vehicle==null || map.Routes.Tick<closedUntil;
            if (!map.Routes.Around(Position,at,blocked ? closedStep : vehicle.Position,vehicle?.Leader.Facing ?? Facing,
                Travel.Foot,bypass,blockedWalker:blocked ? this : null)) return false;
            if (far=Routes.WalkLength(Position,bypass)>longest) return false;
            // A new approach around the closed step gets its own attempt.
            if (!Walking && at!=destination) Progressed();
            Goal=at;
            if (!Route(map,at,Duty.Moving,prepared:bypass)) return false;
            SetOff(map);
            return true;
        }

        // How much further round is no longer a step aside, in metres.
        const float LongWay=18;
        // How long he remembers a step as closed.
        const int ClosedTicks=400;
        // Nothing but men can be in the way there.
        bool GapOpen(Routes nav,Vector2 at) => nav.OpenSegment(Position,at,Travel.Foot) && nav.ParkedClear(Position,at,Travel.Foot);

        void Regroup(Battlefield map,int tick)
        {
            var nav=map.Routes;
            float gap=(Goal-Position).sqrMagnitude;
            if (Walking)
            {
                // Once the guide stops, the last walker becomes their own
                // pace reference. Close a large gap along the existing path.
                var guide=Team.Leader;
                if (Duty==Duty.Moving && !Short && gap>144 && guide!=this &&
                    guide.OnMarch && !guide.Walking && guide.Duty==Duty.Waiting &&
                    (guide.Position-Goal).sqrMagnitude<100)
                    catchUpUntil=tick+40;
                return;
            }
            // Stalled routes already have a backoff timer in TravelStep.
            bool inReach=gap<=25 && !Sheltered && map.Sheltered(Goal);
            if (Duty!=Duty.Waiting || Stalled || (TrenchDuty ? AtTrench : gap<=25 && !inReach) || !nav.Spare ||
                !nav.Free(Position,Travel.Foot)) return;
            // Only with cover a few steps away.
            bool closed=inReach ? StillBlocked(map,tick) : BlockedHere(tick);
            if (closed && (regrouped || !nav.DetourSpare)) return;
            nextRegroup=tick+(Short ? 2*Production.TicksPerSecond : 100+ScanTurn%17);
            if (closed)
            {
                // A solo route already tried the bypass. Rejoin only if another member
                // still has this march, keeping the blocked step out of the new path.
                bool join=Building!=null || Team.Pickup!=null;
                foreach (var peer in Team.People)
                    if (peer!=this && peer.OnMarch) { join=true; break; }
                // He doesn't go far round before he has waited as long as that would take. Where only comrades fill the gap he
                // tries the same way again.
                float waited=(tick-closedUntil+ClosedTicks)*Skirmish.Step*FreePace;
                if (!join || TryApproach(map,Goal,null,Vector2.Distance(Position,Goal)+Mathf.Max(LongWay,waited),out bool far)) return;
                if (far)
                {
                    if (!GapOpen(nav,closedStep)) return;
                    closedUntil=0;
                    Route(map,Goal,Duty.Moving);
                    return;
                }
            }
            else if (nav.OpenSegment(Position,Goal,Travel.Foot) || nav.Reachable(Position,Goal,Travel.Foot) ||
                TrenchDuty && Team.TrenchPaths.Plan(map,Position,Goal,null))
            {
                Route(map,Goal,Duty.Moving);
                return;
            }

            // An inaccessible station is not a reason to chase a moving
            // teammate. Pick one clear spot beside a settled peer, once per
            // order. Keep the assigned Goal if the original path opens again.
            if (TrenchDuty || regrouped || Team.Pickup!=null || Building!=null) return;
            Vector2 best=Position;
            float score=float.PositiveInfinity;
            foreach (var peer in Team.People)
            {
                if (peer==this || !peer.OnMarch || peer.Walking || peer.Duty!=Duty.Waiting ||
                    (peer.Position-Goal).sqrMagnitude>256) continue;
                if ((peer.Position-Position).sqrMagnitude<64) return;
                if (!nav.Reachable(Position,peer.Position,Travel.Foot)) continue;
                var offset=Vector2.right*2;
                for (int i=0;i<4;i++,offset=Vector2.Perpendicular(offset))
                {
                    var spot=peer.Position+offset;
                    float error=(spot-Goal).sqrMagnitude;
                    float cost=error+.12f*(spot-Position).sqrMagnitude;
                    if (error>gap+16 || cost>=score || !nav.OpenSegment(peer.Position,spot,Travel.Foot) ||
                        !map.RoomFor(this,spot)) continue;
                    best=spot;
                    score=cost;
                }
            }
            if (best==Position) return;
            regrouped=true;
            Route(map,best,Duty.Moving);
        }

        // Include parked vehicles even when no detour search was available.
        internal float HullGap = 36;
        RoadUser hull;
        bool severalHulls;

        bool OpenVia(Routes nav,Vector2 via,Vector2 end) =>
            nav.OpenSegment(Position,via,Travel.Foot) && nav.OpenSegment(via,end,Travel.Foot);

        internal bool ClearStep(Vector2 from,Vector2 to,Routes nav) =>
            BlockingHull(from,to,nav)==null && nav.OpenSegment(from,to,Travel.Foot);

        RoadUser BlockingHull(Vector2 from,Vector2 to,Routes nav,RoadUser ignore=null,RoadUser second=null)
        {
            if (HullGap>=36) return null;
            if (!severalHulls) return hull.BlocksWalk(from,to) ? hull : null;
            var grid=nav.Walkers;
            for (int link=grid.First(from);link!=0;link=grid.Next(link))
            {
                var driver=nav.Traffic[grid.Index(link)];
                if (driver!=ignore && driver!=second && driver.BlocksWalk(from,to)) return driver;
            }
            return null;
        }

        internal Vector2 OutsideHull(Vector2 candidate,Routes nav)
        {
            var obstacle=BlockingHull(Position,candidate,nav);
            if (obstacle==null) return candidate;
            hull=obstacle;
            float stride=Mathf.Max(.08f,(candidate-Position).magnitude);
            if (FootStride>0) stride=Mathf.Min(stride,FootStride);
            var clear=Slide(candidate,nav,stride);
            // At a passing place don't slide off one vehicle and into the next.
            if (!severalHulls) return clear;
            var other=BlockingHull(Position,clear,nav,hull);
            if (other==null) return clear;
            // A pair of turning corners can pinch a walker. Each face
            // alone pushes into the other. Step out through the open angle
            // in small strides. Never step deeper into either hull or into
            // a third vehicle. Narrow gaps may take more than one step.
            if (!hull.Touches(Position) || !other.Touches(Position)) return Position;
            var outward=hull.NearestNormal(Position)+other.NearestNormal(Position);
            var exit=Position+outward.normalized*stride;
            if (BlockingHull(Position,exit,nav,hull,other)!=null) return Position;
            return nav.OpenSegment(Position,exit,Travel.Foot) ? exit : Position;
        }

        Vector2 Slide(Vector2 candidate,Routes nav,float stride)
        {
            var hullFacing=hull.Facing;
            var hullAt=hull.At;
            var right = Vector2.Perpendicular(hullFacing);
            var start=Position-hullAt;
            float entry=Vector2.Dot(start,hullFacing), bank=Vector2.Dot(start,right);
            bool trapped=hull.Contains(entry,bank,RoadUser.Shoulder);
            var local = trapped ? start : candidate-hullAt;
            float along = Vector2.Dot(local,hullFacing), side = Vector2.Dot(local,right);
            // Slide along the nearest open face of the hull instead, on this
            // side of it: a closed near face never sends anyone out through
            // the vehicle to the far one. They hold their step instead.
            var best = Position;
            float nearest = float.MaxValue;
            for (int face = 0; face < 4; ++face)
            {
                // Retain tangential motion on a face visible from the start.
                // Projecting onto the next face cuts through the corner.
                float sign=(face&1)==0 ? 1 : -1;
                float extent=(face<2 ? hull.Half.y : hull.Half.x)+RoadUser.Shoulder;
                if ((face<2 ? bank : entry)*sign<(trapped ? 0 : extent)) continue;
                float edge=sign*(extent+.01f);
                var exit = face<2 ? hullAt+hullFacing*along+right*edge : hullAt+hullFacing*edge+right*side;
                // A pivot can catch a walker in a recess. Probe along the
                // same face for a way out, rounding one grid corner if needed.
                for (int i=0;i<=(trapped ? 9 : 0);i++)
                {
                    // Anchor alternate exits to the vehicle. Sampling the same
                    // distance either side of each new foot position can send a
                    // trapped walker back and forth between two clear corners.
                    float shift=0;
                    if (i>0)
                    {
                        float tangent=face<2 ? along : side;
                        float sample=Mathf.Round(tangent/.75f)+(i/2)*(i%2==0 ? 1 : -1);
                        shift=sample*.75f-tangent;
                    }
                    var offset=(face<2 ? hullFacing : right)*shift;
                    var point=exit+offset;
                    float d=(point-(trapped ? Position : candidate)).sqrMagnitude;
                    if (d>=nearest) continue;
                    if (!nav.OpenSegment(Position,point,Travel.Foot))
                    {
                        var corner=Position+offset;
                        if (i==0 || !OpenVia(nav,corner,point)) continue;
                        point=corner;
                    }
                    if (trapped && severalHulls && BlockingHull(Position,point,nav,hull) is { } other &&
                        !other.Touches(Position)) continue;
                    nearest=d;
                    best=point;
                    if (i==0) break;
                }
            }
            var step=Vector2.MoveTowards(Position,best,stride);
            return !trapped && hull.Touches(step) ? Position : step;
        }

        int detourAt;

        // Two waypoints round the side of the hull this person is on: past the
        // near corner, then the far one if the way on lies beyond the vehicle.
        bool RoundHull(Routes nav,RoadUser driver)
        {
            if (cursor >= steps.Count || driver.Touches(steps[cursor])) return false;
            bypass ??= new(12);
            if (!nav.PastHulls(Position,steps,cursor,cursor,driver,bypass,out _)) return false;
            steps.InsertRange(cursor,bypass);
            tailCursor = -1;
            return true;
        }

        RoadUser passing;
        internal RoadUser CrossingFront;
        Vector2 shoulder, passAxis;
        float shoulderError, shoulderTime, stopShort=float.PositiveInfinity;
        int dismissedCall=-1;

        bool PostOccupiedBy(RoadUser driver) => driver.Alliance==Team.Alliance && !driver.Immobile &&
            driver.Contains(Goal) && OnMarch && !Team.Holding;

        internal bool WaitingForTraffic => stopShort<.05f;

        internal void ShareRoad(Battlefield map,int tick,bool walking)
        {
            var nav=map.Routes;
            var grid=nav.Walkers;
            var previous=passing;
            var previousShoulder=shoulder;
            var previousAxis=passAxis;
            passAxis=Vector2.zero;
            passing=null;
            CrossingFront=null;
            stopShort=float.PositiveInfinity;
            HullGap=36;
            severalHulls=false;
            int first=grid.First(Position);
            bool onRoute=walking && !pendingFoot;
            // A walker can still hear a warning after the driver has left the grid cell.
            if (first==0 && !onRoute) return;
            float closest=float.PositiveInfinity;
            float eyeAt=float.NaN;
            ref readonly var call=ref Team.CallAt(tick);
            // A parked hull can also cover the post he was walking to.
            const float contactRange2=36;
            float parkedRange2=walking ? RoadGrid.Approach*RoadGrid.Approach : contactRange2;
            bool heard=onRoute && call.Sent>dismissedCall && call.HeardBy(this,tick);
            RoadUser warn=null;
            for (int link=first;link!=0;link=grid.Next(link))
            {
                var driver=nav.Traffic[grid.Index(link)];
                var offset=Position-driver.At;
                float near=offset.sqrMagnitude;
                if (near>=RoadGrid.Range*RoadGrid.Range) continue;
                if (near<36)
                {
                    severalHulls|=HullGap<36;
                    if (near<HullGap) { HullGap=near; hull=driver; }
                }
                // A held walker still resolves actual hull overlap, but the
                // driver must go around instead of requesting a lane change.
                if (!walking && Team.Holding) continue;
                // A queue is a parked obstacle to walkers going around it,
                // but an idle teammate just in front can still give it room.
                bool parked=driver.Parked;
                if (parked && driver.Moving && !walking && driver.Alliance==Team.Alliance && near<36 && Team.Work==null &&
                    (Duty is Duty.Waiting or Duty.Holding || Duty==Duty.Resting && !InCare)) parked=false;
                bool update=heard && call.Driver==driver;
                bool relevant=!parked || near<parkedRange2 && near<closest && (!walking || onRoute && tick>=detourAt);
                if (!relevant && !update) continue;
                var axis=driver.TravelAxis;
                var across=Vector2.Perpendicular(axis);
                float along=Vector2.Dot(offset,axis), side=Vector2.Dot(offset,across);
                float width=Mathf.Abs(side);
                float lateral=onRoute ? Vector2.Dot(Leg,across) : 0;
                bool crossing=Mathf.Abs(lateral)>.55f;
                bool contact=near<contactRange2 && driver.Touches(Position);
                bool continuing=driver==previous && Vector2.Dot(previousAxis,Leg)>.65f;
                float closing=driver.Speed-Vector2.Dot(Velocity,axis);
                if (parked)
                    relevant=relevant && (walking ? continuing || driver.BlocksStep(Position,steps[cursor],.55f) :
                        contact || Duty==Duty.Waiting && PostOccupiedBy(driver));
                else if (crossing)
                    relevant=along>=-4.8f && width<=8;
                else
                {
                    relevant=near<closest && along>=-4.8f &&
                        along<=Mathf.Max(8,4.8f+closing*(walking ? 2.2f : 1.65f));
                    if (relevant && width>3.1f)
                    {
                        // A shallow diagonal can converge with a moving
                        // vehicle even when both are well apart right now.
                        float seconds=(along-driver.HalfLength)/Mathf.Max(1,closing);
                        relevant=onRoute && closing>0 && seconds>0 &&
                            Mathf.Abs(side+Vector2.Dot(Velocity,across)*seconds)<2.45f &&
                            (steps[cursor]-Position).sqrMagnitude>Velocity.sqrMagnitude*seconds*seconds;
                    }
                }

                // Let a nearer truck swing into its bay. Keep moving if already inside or in its lane.
                float dockGap=float.PositiveInfinity;
                if (onRoute && driver.Alliance==Team.Alliance && driver.Dock is var (room,due) &&
                    due*due<(steps[cursor]-Position).sqrMagnitude && room.Away(steps[cursor])==0 && !UnderFire(tick))
                {
                    float gap=room.Away(Position,out var outward);
                    if (gap>0 && Vector2.Dot(Leg,outward)<0 && !driver.Meets(Position,Facing,Vector2.one*RoadUser.Shoulder))
                        dockGap=Mathf.Max(0,gap-RoadUser.Shoulder);
                }
                // Filter by geometry before tracing the sight line. Only actual
                // contact and the driver's hard clearance strip bypass vision.
                if (!relevant && !update && dockGap>=stopShort) continue;
                if (!contact)
                {
                    if (float.IsNaN(eyeAt)) eyeAt=SightGround(map,Position)+EyeHeight(map,tick);
                    if (!map.ClearViewAt(Position,eyeAt,driver.At,driver.EyeAt(map))) continue;
                }
                stopShort=Mathf.Min(stopShort,dockGap);
                if (update)
                {
                    heard=false;
                    dismissedCall=call.Sent;
                }
                if (!relevant) continue;
                if (parked && walking)
                {
                    if (FollowingTrench)
                    {
                        // A parked vehicle can block a connected floor temporarily.
                        // Keep the route and its progress deadline if no bypass fits.
                        if (!driver.BlocksWalk(Position,steps[cursor])) continue;
                        if (PassInTrench(map,driver)) FollowTrench();
                        detourAt=tick+40;
                        continue;
                    }
                    if (ApproachParked(map,driver,continuing ? previousAxis : Leg,previousShoulder,continuing,eyeAt,tick))
                    {
                        passing=driver;
                        closest=near;
                    }
                    else if (near<81) PassParked(nav,driver,along,side,tick);
                    continue;
                }
                if (warn==null && driver.Alliance==Team.Alliance && driver.Speed>1.2f && along>0 && near>16)
                    warn=driver;
                if (crossing)
                {
                    CrossLane(new RoadSample(driver),driver,along,side,lateral);
                    continue;
                }
                // A tilted truck can look a fraction past a corner. An idle
                // teammate still checks for a walkable way out of its lane.
                if (near>16 && (walking || driver.Alliance!=Team.Alliance) && !nav.OpenSegment(Position,driver.At,Travel.Foot)) continue;
                float sign=previous==driver ? Mathf.Sign(Vector2.Dot(previousShoulder,across)) :
                    walking && width<.05f ? Mathf.Sign(Vector2.Dot(Leg,axis)) : Mathf.Sign(side);
                if (!ChooseShoulder(map,driver,along,side,walking,sign,eyeAt,tick)) continue;
                // Spread the lane change over the time left before the nose
                // arrives. Keep the immediate sidestep for close encounters.
                shoulderTime=(along-driver.HalfLength-2)/Mathf.Max(1,closing);
                passAxis=Vector2.zero;
                passing=driver;
                closest=near;
            }
            if (heard)
            {
                ref readonly var sample=ref call.Sample;
                var offset=Position-sample.At;
                var across=Vector2.Perpendicular(sample.Axis);
                float along=Vector2.Dot(offset,sample.Axis)-sample.Speed*((tick-call.Sent)*Skirmish.Step);
                float lateral=Vector2.Dot(Leg,across);
                if (Mathf.Abs(lateral)>.55f && along>=-4.8f)
                    CrossLane(sample,null,along,Vector2.Dot(offset,across),lateral);
            }
            // Publish after consuming the sample: a new call rotates the
            // section's two slots and would invalidate the reference above.
            if (warn!=null) Team.WarnTraffic(this,warn,tick);
            if (!walking && passing!=null)
                Steering+=shoulder*Mathf.Max(0,shoulderError*2.3f);
        }

        // Project the parked body onto the approach, including a truck
        // parked across the walk. Hold that frame until the tail clears.
        // No waypoints are inserted, so a departing truck frees the path.
        bool ApproachParked(Battlefield map,RoadUser driver,Vector2 forward,Vector2 previous,bool continuing,float eyeAt,int tick)
        {
            var across=Vector2.Perpendicular(forward);
            var offset=Position-driver.At;
            float ahead=-Vector2.Dot(offset,forward);
            float cosine=Mathf.Abs(Vector2.Dot(driver.Facing,forward));
            float sine=Mathf.Abs(Vector2.Dot(driver.Facing,across));
            float span=driver.Half.x*cosine+driver.Half.y*sine+.7f;
            var end=steps[cursor];
            if (ahead<=-span || Vector2.Dot(end-driver.At,forward)<=span || !continuing && ahead<=span)
                return false;
            float width=driver.Half.x*sine+driver.Half.y*cosine+.75f;
            float side=Vector2.Dot(offset,across);
            float sign=continuing ? Mathf.Sign(Vector2.Dot(previous,across)) : side<-.05f ? -1 : 1;
            var nav=map.Routes;
            for (int i=0;i<2;i++,sign=-sign)
            {
                if (side*sign<0 && ahead<=span) break;
                var outward=across*sign;
                // Stagger repeated route probes. The actual stride still
                // checks terrain and nearby bodies every tick.
                if (!continuing || i!=0 || (tick+ScanTurn)%6==0)
                {
                    var edge=driver.At+outward*width;
                    var entry=edge-forward*Mathf.Min(ahead,span);
                    var exit=edge+forward*span;
                    if (!OpenVia(nav,entry,exit) || !nav.OpenSegment(exit,end,Travel.Foot) ||
                        Occupied(map,driver,entry,exit,eyeAt,tick)) continue;
                }
                passAxis=forward;
                shoulder=outward;
                shoulderError=width-side*sign;
                shoulderTime=(ahead-span)/Mathf.Max(1,Vector2.Dot(Velocity,forward));
                return true;
            }
            return false;
        }

        // A gap on the terrain can be occupied by a second, visible truck.
        bool Occupied(Battlefield map,RoadUser driver,Vector2 entry,Vector2 exit,float eyeAt,int tick)
        {
            var nav=map.Routes;
            var grid=nav.Walkers;
            for (int link=grid.First(Position);link!=0;link=grid.Next(link))
            {
                var other=nav.Traffic[grid.Index(link)];
                if (other==driver || !other.Parked ||
                    (Position-other.At).sqrMagnitude>=RoadGrid.ParkedRange*RoadGrid.ParkedRange ||
                    (!other.BlocksStep(Position,entry,.35f) && !other.BlocksStep(entry,exit,.35f))) continue;
                if (float.IsNaN(eyeAt)) eyeAt=SightGround(map,Position)+EyeHeight(map,tick);
                if (map.ClearViewAt(Position,eyeAt,other.At,other.EyeAt(map))) return true;
            }
            return false;
        }

        void PassParked(Routes nav,RoadUser driver,float along,float side,int tick)
        {
            var to=steps[cursor]-driver.At;
            float end=driver.HalfLength+.4f;
            float width=Mathf.Max(2,driver.Half.y+.4f);
            // A leg running past the side, or away from the end, is already clear.
            float beyond=Vector2.Dot(to,driver.TravelAxis)*Mathf.Sign(along);
            if (Mathf.Abs(along)>=end && beyond>=end || Mathf.Abs(side)>=width &&
                Vector2.Dot(to,Vector2.Perpendicular(driver.TravelAxis))*Mathf.Sign(side)>=width) return;
            // Open lane: take the visible corners without replacing the route.
            if (Mathf.Abs(side)<width && Mathf.Abs(along)>end && beyond<-end &&
                Battlefield.DistanceToLine(driver.At,Position,steps[cursor])<width && RoundHull(nav,driver))
                detourAt=tick+100;
            else if (driver.BlocksStep(Position,steps[cursor],.55f)) PassVehicle(nav,driver.At,driver.Facing,tick);
        }

        // Compare the interval needed to cross with the time until the nose
        // arrives. Never send a committed walker back to the bank they left.
        void CrossLane(in RoadSample sample,RoadUser driver,float along,float side,float lateral)
        {
            float inward=-side*Mathf.Sign(lateral);
            float clear=Mathf.Max(2,sample.Half.y+RoadUser.Shoulder);
            if (inward < -clear || inward>8) return;
            float wait=Mathf.Max(2.45f,sample.Half.y+Skirmish.BodyGap);
            void WaitForLane() => stopShort=Mathf.Min(stopShort,Mathf.Max(0,inward-wait));
            // A walker beside the lane waits for the tail, even if the
            // nose has already passed. No pace estimate is needed here.
            if (inward>1.75f && along<=0 && along>=-sample.Half.x-.35f && sample.Speed>1.2f)
            {
                WaitForLane();
                return;
            }
            float closing=sample.Speed-Vector2.Dot(Velocity,sample.Axis);
            bool committed=inward<=2.1f;
            if (committed)
            {
                if (driver==null) return;
                if (along>=sample.Half.x && along<sample.Half.x+2.5f) CrossingFront=driver;
                if (along<=0 || Delayed || along>=5+Mathf.Max(2,closing)*2.4f) return;
            }
            else if (sample.Speed<=1.2f || closing<=.5f) return;

            float stride=Mathf.Abs(Vector2.Dot(Velocity,Vector2.Perpendicular(sample.Axis)));
            float pace=CasualtyPace(Team.Speed*PersonalPace);
            float speed=Mathf.Max(.65f*pace*Mathf.Abs(lateral),stride);
            float seconds=(inward+clear)/speed;
            if (!committed)
            {
                if (along<4.8f+closing*(seconds+.3f)) WaitForLane();
            }
            // Opposing walkers cannot signal intent; require a visible stride.
            else if (driver.Alliance==Team.Alliance || stride>.3f) driver.AllowCrossing(along,seconds);
        }

        // How far his head or legs reach that way when he lies. A driver keeps off all of him, so all of him has to be out of the lane.
        float LiesToward(Vector2 way)
        {
            var (head,feet)=Line;
            return Mathf.Max(0,Mathf.Max(Vector2.Dot(head,way),Vector2.Dot(feet,way)));
        }

        bool ChooseShoulder(Battlefield map,RoadUser driver,float along,float side,bool walking,float sign,float eyeAt,int tick)
        {
            var nav=map.Routes;
            var axis=driver.TravelAxis;
            var across=Vector2.Perpendicular(axis);
            // An idle teammate can use the space ahead of a friendly bumper to step out of a recess.
            bool inLane=!walking && driver.Moving && driver.Alliance==Team.Alliance && Mathf.Abs(side)<driver.BrakingWidth;
            bool held=inLane && driver.Parked && driver.Speed<.05f && along>0;
            bool recess=inLane && along>driver.HalfLength+1.5f;
            for (int attempt=0;attempt<(held || recess ? 8 : 4);attempt++,sign=-sign)
            {
                float gap=side*sign;
                if (gap<0 && !held && (Mathf.Abs(along)<4.8f || Mathf.Abs(side)>1.5f)) continue;
                float error=Mathf.Max(attempt%4<2 ? 2.45f : 1.8f,driver.Half.y+RoadUser.Shoulder)-gap+(walking ? 0 : LiesToward(across*-sign));
                var outward=across*sign;
                var edge=Position+outward*Mathf.Max(0,error);
                bool diagonal=recess && attempt>=4;
                if (diagonal || held)
                {
                    if (diagonal) edge-=axis;
                    else
                    {
                        // Stay ahead of the actual hull when crossing its front.
                        float forward=attempt>=4 ? 1 : 0;
                        if (gap<0) forward=Mathf.Max(forward,driver.HalfLength+.35f-along);
                        edge+=axis*forward;
                    }
                    if (BlockingHull(Position,edge,nav)!=null) continue;
                    outward=(edge-Position).normalized;
                }
                if (!nav.OpenSegment(Position,edge,Travel.Foot)) continue;
                if (walking)
                {
                    var exit=edge+axis*(Vector2.Dot(Leg,axis)>0 ? 2 : -2);
                    if (!nav.OpenSegment(edge,exit,Travel.Foot) || Occupied(map,driver,edge,exit,eyeAt,tick)) continue;
                }
                shoulder=outward;
                shoulderError=error;
                return true;
            }
            return false;
        }

        const float ShelterScore=1.35f, AheadWeight=.5f, BehindWeight=.35f;
        int laneTick, laneRevision;
        Vector2 laneAim, laneEnd;
        MarchGround laneGround;

        // Swing back behind the smoke after rounding cover. Keep each runner
        // on his side of the screen, with a clear way back to the same corner.
        Vector2? ThroughSmoke(Battlefield map,int tick,Vector2 end,float distance,Vector2 heading)
        {
            var across=Vector2.Perpendicular(heading);
            float best=float.PositiveInfinity;
            Vector2? course=null;
            foreach (var cloud in map.Smoke)
            {
                if (Team.Hostile(cloud.Side) || cloud.Opacity(tick)<.25f) continue;
                var center=cloud.Center(tick,out float radius).Ground();
                if (!Team.AcrossRun(center,radius)) continue;
                float ahead=Vector2.Dot(center-Position,heading);
                if (ahead<2 || ahead>distance || ahead>32) continue;
                float offset=Vector2.Dot(center-Position,across);
                if (Mathf.Abs(offset)>10 || Mathf.Abs(offset)>=best) continue;
                // Enter the dense part on the near side before the wind carries it past.
                float bend=offset-Mathf.Clamp(offset,-1.4f,1.4f);
                if (Mathf.Abs(bend)>ahead*.7f) continue;
                var via=Position+heading*Mathf.Max(ahead*.75f,ahead-3)+across*bend;
                if (!OpenVia(map.Routes,via,end) ||
                    !map.Routes.ParkedClear(Position,end,Travel.Foot,via:via)) continue;
                course=(via-Position).normalized;
                best=Mathf.Abs(offset);
            }
            return course;
        }

        // Bias a short stretch of an already passable leg. Keep the original
        // corners, endpoint, congestion bypasses and formation assignments.
        const float MarchLookAhead=6;
        Vector2 MarchHeading(Battlefield map,int tick,Vector2 end,Vector2 forward,float distance,MarchGround ground)
        {
            // Following one continuous wall trips the side probes too. Keep
            // following its clear edge while the other side is still open.
            if (ground==MarchGround.Direct && !InStreet || distance<4 || InPassage && ground!=MarchGround.Cover || tick<detourAt ||
                Stall>35 || Headway<.65f || Steering.sqrMagnitude>1) return forward;
            int revision=map.Routes.RevisionOf(Travel.Foot);
            if (tick>=laneTick || end!=laneEnd || ground!=laneGround || revision!=laneRevision)
            {
                laneRevision=revision;
                laneTick=tick+7+ScanTurn%3;
                laneEnd=end;
                laneGround=ground;
                float lead=Mathf.Min(MarchLookAhead,distance*.55f);
                var straight=Position+forward*lead;
                var across=Vector2.Perpendicular(forward);
                laneAim=straight;
                if (StreetLane(map,tick,end,forward,lead)) return (laneAim-Position).normalized;
                if (InPassage && !map.Routes.Free(Position+across*FileOffset,Travel.Foot) &&
                    !map.Routes.Free(Position-across*FileOffset,Travel.Foot)) return forward;
                float best=0;
                float maxScore=ground==MarchGround.Road ? 1 : ShelterScore;
                float ceiling=maxScore*(1+AheadWeight+BehindWeight);
                var threat=ground==MarchGround.Cover ? MarchThreat(tick) : null;
                var probe=forward*1.75f;
                for (int i=0;i<=12;i++)
                {
                    // Ordered by increasing deviation. No wider lane can
                    // improve on a continuous strip of the best terrain.
                    float deviation=((i+1)/2)*.85f;
                    float penalty=.105f*deviation;
                    if (deviation>lead*.9f || ceiling-penalty<=best) break;
                    float offset=i%2==0 ? deviation : -deviation;
                    var point=straight+across*offset;
                    float score=GroundScore(map,point,ground,out bool onFloor);
                    if (score==0) continue;
                    if (!onFloor && threat.HasValue && !Screens(map,point,threat.Value,Team.Side)) continue;
                    score+=GroundScore(map,point+probe,ground,out _)*AheadWeight;
                    if (score+maxScore*BehindWeight-penalty<=best) continue;
                    score+=GroundScore(map,point-probe,ground,out _)*BehindWeight;
                    score-=penalty;
                    if (score<=best || i!=0 && !OpenVia(map.Routes,point,end)) continue;
                    best=score;
                    laneAim=point;
                }
                // On a long open leg, join a parallel road only if it persists
                // far enough for the speed gain to repay both diagonal joins.
                if (best==0 && ground==MarchGround.Road && distance>=48)
                {
                    float reach=Mathf.Min(84,distance-12);
                    var ahead=Position+forward*12;
                    for (int i=0;i<8;i++)
                    {
                        float offset=(4+i/2*2)*(i%2==0 ? 1 : -1);
                        var join=ahead+across*offset;
                        if (!map.OnRoad(join)) continue;
                        float run=0;
                        while (run+6<=reach-12 && map.OnRoad(join+forward*(run+6))) run+=6;
                        if (run<18) continue;
                        float extra=2*(Mathf.Sqrt(144+offset*offset)-12);
                        if (extra>run*(1-1/RoadPace) ||
                            !OpenVia(map.Routes,join,join+forward*run) ||
                            !map.Routes.OpenSegment(join,end,Travel.Foot)) continue;
                        laneAim=join;
                        laneTick=tick+20;
                        break;
                    }
                }
            }
            var aim=laneAim-Position;
            return Vector2.Dot(aim,forward)>1 ? aim.normalized : forward;
        }

        float GroundScore(Battlefield map,Vector2 p,MarchGround ground,out bool onFloor)
        {
            onFloor=false;
            if (ground==MarchGround.Road) return map.OnRoad(p) ? 1 : 0;
            if (map.Sheltered(p,out onFloor,Team.Side)) return ShelterScore;
            return map.NearBarrier(p) ? 1 : 0;
        }

        // Take a short, reversible first step while A* still owns its original
        // start cell. Never round a blind corner before we know the first leg.
        void StartFootOrder(Routes nav)
        {
            var direction=(footEnd-Position).normalized;
            TurnOnFoot(direction);
            // Replans often mean the direct way is already jammed.
            if (!startingOrder) return;
            StartStride(nav,direction);
            var step=Vector2.MoveTowards(Position,footEnd,Velocity.magnitude*Skirmish.Step);
            if ((step-footStart).sqrMagnitude>1 || OutsideHull(step,nav)!=step ||
                !OpenVia(nav,step,footStart))
            {
                Velocity=Vector2.zero;
                return;
            }
            Position=step;
        }

        // Blend independent stride changes without a fixed sideways weave
        // or consuming the shared simulation random stream.
        float PaceVariation(int tick)
        {
            int phase=tick+ScanTurn%31;
            int interval=24+ScanTurn%13;
            float Sample(int index)
            {
                uint bits=unchecked((uint)(index*73856093+ScanTurn*19349663));
                bits=unchecked((bits^(bits>>16))*0x45d9f3bu);
                return ((bits>>16)&255)/127.5f-1;
            }
            int i=phase/interval;
            return Mathf.SmoothStep(Sample(i),Sample(i+1),(phase%interval)/(float)interval);
        }

        // An arm on the tail turns behind the hull and reaches nothing beside it. Room is how far short of the point the bucket may land.
        internal bool ArmReaches(Vector2 toward,float room) => !Team.Vehicle.DigsAft || Vector2.Dot(toward,-Facing)>=Team.Vehicle.Backhoe-room;

        // How the hull lies to begin a line. Under an arm that turns all the way round either end may go first, whichever is nearer,
        // unless the line bends by more than 45 degrees: nobody backs round that without changing gear (BackIn).
        internal Vector2 AlongLine(Assignment line,Vector2 heading)
        {
            var along=(line.Along(1)-line.Along(0)).normalized;
            return !Team.Vehicle.DigsAft && Vector2.Dot(along,heading)<0 &&
                (line.Along(line.Length)-line.Along(0)).magnitude>=line.Length*BattleMath.Cos(22.5f*Mathf.Deg2Rad) ? -along : along;
        }

        // An arm that turns all the way round works from where the machine stopped. One on the tail reaches a quarter turn to
        // either side from behind the axle, so the driver backs round until the work lies within that. Before a line he has
        // to roll along they both face the way it goes, unless a wall keeps them from it and the arm reaches as they are.
        internal bool FaceWork(Vector2 toward,out bool stuck,Vector2 along=default,float swing=90)
        {
            stuck=pressed>60;
            bool line=along!=Vector2.zero;
            float off=Team.Vehicle.DigsAft ? BattleMath.SignedAngle(-Facing,toward) : 0;
            float turn=line ? BattleMath.SignedAngle(Facing,along) : off-45*Mathf.Sign(off);
            bool there=line && Mathf.Abs(turn)<=10 || (!line || stuck) && Mathf.Abs(off)<=swing;
            if (there || stuck) pressed=0;
            face=there || stuck ? Vector2.zero : Rotate(Facing,turn);
            return there;
        }

        // One tick of a turn on the spot, and how far it went. Beside a wall a hull comes round only as fast as it gets clear
        // of it. People and traffic have three seconds to make room; a place that is too narrow won't.
        float ComeRound(Routes nav,float yaw,out bool stuck)
        {
            stuck=false;
            var turned=Facing;
            for (int i=0;i<4;i++,yaw*=.5f)
            {
                turned=Rotate(Facing,yaw);
                var at=Position;
                if (!nav.WreckStep(Driver,Position,Facing,ref at,turned)) continue;
                // By hairs he won't get there.
                if (Mathf.Abs(yaw)>.1f) pressed=0;
                else stuck=++pressed>60;
                Position=at;
                Facing=turned;
                return yaw;
            }
            stuck=Driver?.Catches(Position,turned)!=true && Driver?.Behind is not { Parked:false } || ++pressed>60;
            return 0;
        }

        // Comes round one step and tells how many ticks he had left until his rifle is there and still.
        internal int TurnOnFoot(Vector2 forward,int tick=-1)
        {
            if (forward.sqrMagnitude<.001f) return 0;
            if (Facing.sqrMagnitude<.5f) { Facing=forward.normalized; return 0; }
            if (tick>=0 && Change.Pivot.Total>0 && !Change.Over(tick)) return 0;
            float change=BattleMath.SignedAngle(Facing,forward), pace=Posture.Pace(Stance);
            // Lying, he comes round until his legs reach a wall. `React` knows whether it is worth getting up for the rest.
            bool room=Stance!=Stance.Prone || Inside || !Walking && RoomToTurn(Team.Field.Routes,forward);
            if (tick>=0 && room && Stance==Stance.Prone && Change.To==Stance && Change.Over(tick) &&
                !Walking && !Inside && !Climbing && !Pinned && !Ducked && tick>=DiveUntil)
            {
                var pivot=Posture.ProneTurn(this,change,UnderFire(tick) ? ReactionTicks : 0);
                if (pivot.Total>0)
                {
                    Change=new Shift { From=pivot.Rise>0 ? Stance.Crouch : Stance.Prone, To=Stance.Prone, Since=tick, Pivot=pivot };
                    return 0; // Settle advances the turn once even when several actions ask for it.
                }
            }
            Turn=Mathf.Lerp(Turn,Mathf.Clamp(change/55,-1,1),.29f);
            var next=Rotate(Facing,Mathf.Clamp(change,-pace,pace));
            if (room || RoomToLie(Team.Field.Routes,Position,next)) Facing=next;
            return Posture.TurnTicks(Stance,change);
        }

        // Where he looks while he neither aims nor throws, nor comes round to do so. Slowing down, he already comes round to his mark.
        void LookTo(Vector2 toward,int tick)
        {
            if (!Aims(tick) && tick>=ThrowUntil && tick>BearsAt) TurnOnFoot(CanShoot && tick<LookUntil ? LookFacing : toward,tick);
        }

        // Once a runner bends around the covering half, his next route point
        // no longer describes which direction he is actually closing in.
        internal bool Follows(Person other,Vector2 toward,bool roomToPass) =>
            Vector2.Dot(roomToPass && other.Guards && Velocity.sqrMagnitude>1
                ? Velocity.normalized : Leg,toward)>.78f;

        // A covering man still has a route. Pass the shoulder on our side
        // of his rifle, then run parallel until clear of the muzzle.
        Vector2 PassWatch(Battlefield map,int tick,Vector2 stride,float distance)
        {
            var nav=map.Routes;
            float speed=stride.magnitude;
            if (speed<1) return stride;
            var forward=stride/speed;
            float nearest=10;
            var course=stride;
            foreach (var guard in Team.People)
            {
                if (guard==this || !guard.Guards) continue;
                var ahead=guard.Previous-Position;
                if (ahead.sqrMagnitude>100 || guard.TurnAt(map,tick,guard.RouteLeft)!=MarchTurn.Cover) continue;
                float pace=guard.Velocity.magnitude;
                if (pace>Laws.BrakeStep) ahead+=guard.Velocity*(Laws.FootStopDistance(pace)/pace);
                var aim=tick<guard.LookUntil ? guard.LookFacing : guard.Facing;
                float along=Vector2.Dot(ahead,aim), approach=Vector2.Dot(forward,aim);
                if (approach<.65f || along>distance*approach || Mathf.Abs(along)>=nearest) continue;
                var side=Vector2.Perpendicular(aim);
                float offset=-Vector2.Dot(ahead,side);
                if (Mathf.Abs(offset)>3) continue;
                if (offset<0) side=-side;
                float slope=(1.7f-Mathf.Abs(offset))/Mathf.Max(1.8f,along-1);
                if (Vector2.Dot(forward,side)>=slope*approach) continue;
                var bend=(aim+side*Mathf.Min(.75f,slope)).normalized;
                var via=Position+bend*Mathf.Min(distance,Mathf.Max(2,along));
                if (!OpenVia(nav,via,steps[cursor])) continue;
                nearest=Mathf.Abs(along);
                course=bend*speed;
            }
            return course;
        }

        bool Coast(Battlefield map,Vector2 incoming,float speed)
        {
            Velocity=Laws.FootVelocity(incoming,Vector2.zero,speed);
            var coast=Position+Velocity*Skirmish.Step;
            if (!map.Routes.OpenSegment(Position,coast,Travel.Foot)) return false;
            coast=OutsideHull(coast,map.Routes);
            if (!KeepsTrench(map,coast)) return false;
            Position=coast;
            return true;
        }

        // He brushes the edge of something beside his road: half a pace or a pace past it, forward if he can, and the
        // road goes on. A new one would begin in the middle of a cell, often behind him.
        Vector2 roundEdge;
        Vector2? RoundEdge(Routes nav,Vector2 next,Vector2 axis)
        {
            for (float pace=.5f;pace<=1;pace+=.5f)
                for (int ahead=1;ahead>=0;ahead--)
                    for (int side=-1;side<=1;side+=2)
                    {
                        var at=Position+(Vector2.Perpendicular(axis)*side+axis*ahead)*pace;
                        if (nav.OpenSegment(Position,at,Travel.Foot) && nav.OpenSegment(at,next,Travel.Foot)) return at;
                    }
            return null;
        }

        // Down the road he is on, walking or halted, even under fire. A sidestep only turns the body for a look or a shot.
        internal Vector2 WayOn
        {
            get
            {
                if (!Walking) return Velocity;
                // The pace past an edge says nothing about the way on.
                var leg=steps[steps[cursor]==roundEdge && cursor+1<steps.Count ? cursor+1 : cursor]-Position;
                var road=TurnSearch.Ahead(Position,steps,cursor,MarchLookAhead)-Position;
                // He can take a half-step back to a tight bend without turning his back on the road ahead.
                return Vector2.Dot(road,leg)>0 || leg.sqrMagnitude<AtPostSquared && road!=Vector2.zero ? road : leg;
            }
        }

        void Brace(Battlefield map,Vector2 toward,int tick,bool kneel=true)
        {
            var nav=map.Routes;
            if (kneel && Team.OrderedStance==null && Stance!=Stance.Prone && !Sheltered && !Sneaking(tick))
                // Dropping to a knee just for a sighting can hide the very target that made him kneel. Whoever has him in view from there stays there.
                Take(Stance==Stance.Crouch && CanShoot && tick<LookUntil || UnderFire(tick) || Launcher && HasAim || ArmorAlert(tick) ? Stance.Crouch : Stance.Stand,tick);
            LookTo(toward,tick);
            if (Velocity==Vector2.zero) return;
            StartStride(nav,Vector2.zero);
            var step=OutsideHull(Position+Velocity*Skirmish.Step,nav);
            if (KeepsTrench(map,step) && nav.OpenSegment(Position,step,Travel.Foot)) Position=step;
            else Velocity=Vector2.zero;
        }

        const float ArmorStop=12;
        bool ArmorAcrossLeg(Vector2 toward) => ArmorAcross(steps[cursor],toward);
        bool ArmorAcross(Vector2 next,Vector2 toward) => Vector2.Dot(next-Position,toward)>0 &&
            Battlefield.DistanceToLine(armorAt,Position,next)<9;

        internal bool ArmorAhead(int tick) => MarchingToGoal && ArmorAlert(tick) &&
            (armorAt-Position).sqrMagnitude<ArmorStop*ArmorStop && ArmorAcrossLeg(armorAt-Position);

        // Keep a clear leg round a recently spotted vehicle, even after
        // recovering from the initial alarm. Never replace the ordered goal.
        bool BlockedByArmor(Routes nav,int tick)
        {
            var toward=armorAt-Position;
            var next=steps[cursor];
            if (toward.sqrMagnitude>18*18 || !ArmorAcrossLeg(toward)) return false;
            // A vehicle can occupy an intermediate corner. Rejoin one leg
            // later only if both sides of the replacement are walkable.
            bool skip=(next-armorAt).sqrMagnitude<=ArmorStop*ArmorStop && cursor+1<steps.Count;
            if (skip) next=steps[cursor+1];
            if (!FollowingTrench && tick>=detourAt && (next-armorAt).sqrMagnitude>ArmorStop*ArmorStop)
            {
                var side=Vector2.Perpendicular(toward.normalized)*14;
                if (Vector2.Dot(next-armorAt,side)<0) side=-side;
                detourAt=tick+12;
                for (int i=0;i<2;i++,side=-side)
                {
                    var via=armorAt+side;
                    if (Battlefield.DistanceToLine(armorAt,via,next)<9 || !OpenVia(nav,via,next)) continue;
                    if (skip) steps[cursor]=via;
                    else steps.Insert(cursor,via);
                    tailCursor=-1;
                    detourAt=tick+100;
                    return false;
                }
            }
            // No safe way round yet. Keep observing without running a path
            // search every tick or marking a deliberate pause as a jam.
            return toward.sqrMagnitude<ArmorStop*ArmorStop;
        }

        // One of our own vehicles is about to drive where he stands.
        bool InTheWay => passing is { Moving:true } driver && driver.Alliance==Team.Alliance &&
            Mathf.Abs(Vector2.Dot(Position-driver.At,Vector2.Perpendicular(driver.TravelAxis)))<=driver.BrakingWidth;

        void Shuffle(Battlefield map,Vector2 prior,Vector2 steering,Vector2? footing=null)
        {
            var nav=map.Routes;
            float pace=WalkSpeed(nav);
            FootStride=pace*Skirmish.Step;
            float speed=Mathf.Min(.7f,pace);
            var step=footing is Vector2 stop
                ? Laws.FootVelocity(prior,(stop-Position).normalized*speed,speed,Vector2.Distance(Position,stop))
                : Vector2.MoveTowards(Vector2.ClampMagnitude(prior,speed),
                    Vector2.ClampMagnitude(steering*.5f,speed),5*Skirmish.Step);
            var shuffle=OutsideHull(Position+step*Skirmish.Step,nav);
            Velocity=Vector2.zero;
            // Pressed against the trench wall he would hold it up for good, so he climbs out.
            if (!InTheWay && !KeepsTrench(map,shuffle) || !nav.OpenSegment(Position,shuffle,Travel.Foot)) return;
            Velocity=Vector2.ClampMagnitude((shuffle-Position)/Skirmish.Step,speed);
            Position=shuffle;
        }

        bool QuietArrival(int tick) => Duty==Duty.Moving && Team.Stats.Human && Team.Accepted.Purpose==MovePurpose.Direct &&
            Team.RunOrder!=LastOrder && OnMarch && !Short && !TrenchDuty && !InTrench &&
            Health==Condition.Fit && Stance==Stance.Stand && !DirectedTarget.HasValue &&
            tick>=glanceUntil && tick>=pressureUntil && Undisturbed(tick);

        internal bool TakingPost(int tick) => StepsLeft==1 && (Goal-Position).sqrMagnitude<9 && QuietArrival(tick);

        internal Routes.FootLink WallLink;
        internal int ClimbStart, ClimbTicks;
        internal int LandedAt; // Only the separation passes in this tick use it.
        internal bool Climbing => ClimbTicks!=0;
        internal float ClimbRise
        {
            get
            {
                if (Descent!=null) return Descent.DeckRise+Descent.Rise+Descent.Rim;
                if (!Climbing) return 0;
                if (WallLink.Wall==null) return onRubble;
                var step=WallLink.To-WallLink.From;
                float t=Mathf.Clamp01(Vector2.Dot(Position-WallLink.From,step)/step.sqrMagnitude);
                return 4*t*(1-t)*WallLink.Wall.Height;
            }
        }

        internal bool CanClimb => Mobile && Health==Condition.Fit && !Pinned && !Inside && patient==null &&
            Helper==null && !Gunner && Team.LaidAt<0 && PassageStart==0 && !FollowingTrench;

        internal bool Assaulting(Routes.FootLink link,int tick) =>
            RecentReport(tick) is Sighting enemy && (enemy.Position-link.To).sqrMagnitude<9 &&
            Vector2.Dot(enemy.Position-link.From,link.To-link.From)>0;

        internal int ClimbTime(CoverMaterial wall,bool running) => wall==CoverMaterial.Timber ? 20 :
            running && !Launcher && MemberRole is not (Role.Mortar or Role.Guard) ? 24 : 40;

        bool TakeOff(Battlefield map,int tick)
        {
            if (WallLink.Wall==null || steps[cursor]!=WallLink.To) return false;
            if (!CanClimb || !map.Routes.ClearLink(WallLink) || !map.StepClear(this,WallLink.To) ||
                (Position-WallLink.From).sqrMagnitude>.04f)
            {
                // A full landing or a shove at the lip needs a new lane.
                WallLink=CanClimb ? map.Routes.FootCrossing(this,Position,destination,map) : default;
                cursor=0;
                tailCursor=-1;
                FootRoute(map,destination,Duty);
                return true;
            }
            if (tick<ThrowUntil || tick<FireUntil || tick<DiveUntil) { Velocity=default; return true; }
            ClimbTicks=ClimbTime(WallLink.Wall.Material,Velocity.sqrMagnitude>4);
            ClimbStart=tick;
            Facing=(WallLink.To-WallLink.From).normalized;
            Stance=Stance.Stand;
            Ducked=Sheltered=false;
            Exposed=true;
            Velocity=default;
            return true;
        }

        // The heap he comes out of, and how high he stands on it.
        internal Structure Heap;
        float onRubble;

        // Straight out over the rubble that has come down on him or around him.
        internal void Clamber(Structure from,Vector2 to,float pace,int tick)
        {
            Heap=from;
            // A walk still being worked out starts again where he lands.
            pendingFoot=false;
            onRubble=0; // The heap has yet to grow.
            WallLink=new(null,Position,to);
            ClimbStart=tick;
            ClimbTicks=Mathf.CeilToInt((to-Position).magnitude/(pace*Skirmish.Step));
        }

        internal void StopClimbing()
        {
            ClimbTicks=0;
            WallLink=default;
            Velocity=default;
        }

        internal void ClimbStep(Battlefield map,int tick)
        {
            bool hull=!Team.Stats.Human;
            // Whoever dies in the rubble stays in it, and so does a vehicle that can't drive on.
            if (WallLink.Wall==null && (Health==Condition.Dead || hull && !Mobile))
            {
                StopClimbing();
                return;
            }
            if (WallLink.Wall==null && Tracked)
            {
                var along=WallLink.To-WallLink.From;
                float bend=BattleMath.SignedAngle(Facing,Vector2.Dot(along,Facing)<0 ? -along : along);
                float step=Team.Vehicle.PivotRate*Skirmish.Step;
                Turn=Mathf.Clamp(bend/step,-1,1);
                if (Mathf.Abs(bend)>.1f)
                {
                    Facing=Rotate(Facing,Turn*step);
                    Velocity=default;
                    ClimbStart=tick;
                    return;
                }
            }
            // The driver looks ahead as on any road and waits for whoever comes into his way. He can't go round anyone here:
            // a man who hasn't stepped clear in five seconds he nudges aside, a dead one he drives over.
            if (hull && Headway<=0 && Driver is not ({ HeldFor:>=100 } or { HeldBy:{ Health:Condition.Dead } }))
            {
                Velocity=default;
                return;
            }
            float t=Mathf.Clamp01((tick-ClimbStart)/(float)ClimbTicks);
            // Another hull may have pushed his a little, or held it up.
            var next=hull && WallLink.Wall==null ? Vector2.MoveTowards(Position,WallLink.To,(WallLink.To-WallLink.From).magnitude/ClimbTicks) :
                Vector2.Lerp(WallLink.From,WallLink.To,t);
            Velocity=(next-Position)/Skirmish.Step;
            Position=next;
            if (WallLink.Wall!=null) Facing=(WallLink.To-WallLink.From).normalized;
            else if (Team.Stats.Human)
            {
                onRubble=Heap.HeapUnder(Position,(tick-ClimbStart)*Skirmish.Step);
                if (Mobile) TurnOnFoot(WallLink.To-WallLink.From);
            }
            if (next!=WallLink.To) return;
            Heap=null;
            LandedAt=tick;
            ClimbStart=ClimbTicks=0;
            bool continued=Walking && steps[cursor]==WallLink.To;
            WallLink=default;
            if (continued) ++cursor;
            // The far leg can contain another wall. Price it from the landing.
            if (Mobile && Duty is Duty.Moving or Duty.Returning && (!continued || StepsLeft>1)) Replan(map);
        }

        // Only ticks spent trying to advance count. A metre along a bend is
        // progress even if it takes us away from the final destination.
        void MeasureProgress(float direct,float remaining)
        {
            // Letting a moving hull pass is not a failed attempt at the next step.
            if (WaitingForTraffic) return;
            // A new road is measured by its own length, not by the one he has left. How long he has been held up still counts.
            if (shortestRoute<0) shortestRoute=remaining;
            float shift=(destination-progressGoal).sqrMagnitude;
            if (Stall==0 || shift>1)
            {
                // Refining a post or repeating an order must not free a blocked column.
                if (shift>225) Progressed();
                progressGoal=destination;
                closestGoal=direct;
                shortestRoute=remaining;
            }
            else if (direct<closestGoal-1 || remaining<shortestRoute-1)
            {
                closestGoal=Mathf.Min(closestGoal,direct);
                shortestRoute=Mathf.Min(shortestRoute,remaining);
                Progressed();
                // Under way again. The next hold-up is a new one.
                retries=0;
            }
            ++Stall;
        }

        void StopHere()
        {
            steps.Clear();
            cursor=0;
            Velocity=Vector2.zero;
            if (Duty is Duty.Moving or Duty.Returning) Duty=Duty.Waiting;
        }

        bool TriesAgain(int tick) => Stalled && heldDuty is Duty.Moving or Duty.Returning && Duty==Duty.Waiting &&
            tick-stalledAt>40+40*retries+ScanTurn%17;

        // A driver who starts again with the next tick has his road looked for before it.
        internal void Foresee(Routes nav)
        {
            if (Driver!=null && TriesAgain(nav.Tick+1)) nav.Ask(Driver,Position,destination,Routes.WreckSize(Team));
        }

        // Keeps the order and starts again after a while.
        void TryLater(int tick)
        {
            heldDuty=Duty;
            Stalled=true;
            stalledAt=tick;
            // The next start gets its own time. Otherwise he gives it up again before he has rolled a yard.
            if (Driver!=null) Driver.Still=0;
            StopHere();
        }

        void StopShort(string why,int tick)
        {
            StopHere();
            Short=true;
            if (Team.Stats.Human) nextRegroup=tick+2*Production.TicksPerSecond;
            ReportShort(why,tick);
        }

        // His hull covers the ordered place, or he stands a stride or two from it.
        bool AtAsked => (Asked-Position).magnitude<=(Driver==null ? 2 : Driver.HalfLength);

        // Goal can already be the nearest reachable spot. Asked is the original order.
        void ReportShort(string why,int tick)
        {
            if (!HasTeamOrder || Team.Leader!=this || OnLocalStep || Team.Accepted.Kind==Intent.Move && AtAsked || Team.PausedFor!=OrderPause.None ||
                Team.Reply is not (OrderReply.Acknowledged or OrderReply.Short) ||
                Team.Accepted.Kind is not (Intent.Move or Intent.Supply or Intent.Garrison) || Team.GoingIn) return;
            var wanted=Team.Accepted.Kind==Intent.Move ? Asked : Goal;
            float by=(wanted-Position).magnitude;
            Team.RespondShort(by,$"Stopped {by:F0} m short: {why}");
            Team.NextReport=tick;
        }

        void AdvanceDoorQueue(Battlefield map,int tick)
        {
            // A successful entry proves that this step is clearing, even for a man nudged off it.
            for (int i=0;i<Building.Places;i++)
            {
                if (Building.Occupant(i) is not { Inside:false } next || next==this || next.Building!=Building || next.Goal!=Goal) continue;
                if (next.AtDoor(map)) next.Progressed();
                if (tick<next.closedUntil && OnStep((next.closedStep-Goal).sqrMagnitude)) next.closedUntil=0;
            }
        }

        const float OverSeconds=2;
        void StepOver(int tick)
        {
            detourFound=false;
            overUntil=tick+(int)(OverSeconds*Production.TicksPerSecond);
        }

        void WalkAround(Battlefield map,int tick)
        {
            if (WaitingForTraffic || FollowingTrench || runnerCut!=null || WallLink.Wall!=null ||
                Duty is not (Duty.Moving or Duty.Returning) && !FootErrand(Duty) ||
                Headway<.6f && Blocker is not { Mobile:false } || StepsOver(tick) && Blocker is not { Mobile:true }) return;

            bool fresh=tick>=closedUntil || (Position-closedStep).sqrMagnitude>4;
            if (fresh)
            {
                // Don't close the shoulder step while he is rounding a comrade.
                if (Stall<60 || tick<nextBypass && tick<detourAt && Vector2.Dot(Velocity,steps[cursor]-Position)>0) return;
                closedStep=Vector2.MoveTowards(Position,steps[cursor],1);
                closedUntil=tick+ClosedTicks;
            }
            // Keep the bad step closed on a replacement route in the same direction.
            else if (Stall<60 && (Short || Vector2.Dot(steps[cursor]-Position,closedStep-Position)<=0 ||
                Battlefield.DistanceToLine(closedStep,Position,steps[cursor])>=.5f)) return;

            // A way round has its own time to show progress, however long he had stood before he found it.
            if (fresh || !detourFound)
            {
                PassVehicle(map.Routes,closedStep,Facing,tick,avoidStep:true);
                if (detourFound) return;
            }
            else if (tick<detourAt) return;

            if (FootErrand(Duty))
            {
                // Let the helper release the claim or finish here.
                StopHere();
                Short=true;
                return;
            }
            // A pile can close the only way out as well as a doorway.
            if ((fresh || detourFound) && FallenNearby is { Count:>0 } &&
                (SeekingEntry || Team.PausedFor==OrderPause.Regrouping && OnMarch &&
                    Blocker is { Lying:true } && !Blocker.LiesOn(Goal)))
            {
                StepOver(tick);
                return;
            }
            // A crew parked in the only way makes room for its own side. He keeps his order and tries again once they have.
            if (BlockingHull(Position,closedStep,map.Routes)?.LetPast(this,Team.Alliance,tick)==true)
            {
                closedUntil=0;
                TryLater(tick);
                return;
            }
            // Whoever stood there may have moved on. Then he keeps walking.
            if (!fresh && StepOpen(map)) { closedUntil=0; return; }
            if (ChangePost(map)) return;
            var free=map.Routes.ClearShoulder(this,map,closedStep);
            var duty=Duty;
            StopShort("way blocked",tick);
            if (free==Position) return;
            Progressed();
            cursor=0;
            tailCursor=-1;
            Duty=duty;
            destination=free;
            steps.Add(free);
        }

        // Replanning through a body or a parked hull would lead straight back into it.
        void FindWayRound(Battlefield map,int tick)
        {
            var nav=map.Routes;
            nextReplan=tick+80+ScanTurn%13;
            if (Driver?.HeldBy is { } body) PassVehicle(nav,body.Position,Facing,tick,true);
            else if (WreckContact!=null && !WreckContact.Cleared)
                PassVehicle(nav,WreckContact.Position,WreckContact.Facing,tick);
            else if (Driver?.Behind is { Parked:true } parked)
            {
                // The way round him that he had found brought him back to his bumper. It takes a turn to get onto it, or it is too tight.
                if (detourFound && !boxed) boxed=true;
                else PassVehicle(nav,parked.At,parked.Facing,tick);
            }
            else if (boxed)
            {
                // Somebody in the way is no reason for another road. Only one whose hull is stuck starts again from there.
                if (detourFound && tick<detourAt+100 && Driver is { Still:<40 }) return;
                // Keep the current leg through a pivot. A fresh route may start behind us.
                if (Tracked && cursor>0 && (Position-steps[cursor-1]).sqrMagnitude<1 &&
                    nav.OpenSegment(Position,steps[cursor],Travel.Wheel)) return;
                if (CorrectingBayTurn) return;
                // The bay has its own turn, but the same test for progress.
                // Count a failed approach once, when the driver tries a new way in.
                if (Docking && cursor==steps.Count-1)
                {
                    if (turn.NoWay(Remaining())) { StopShort("no room to line up",tick); return; }
                    turn.Failed();
                }
                Replan(map);
            }
        }

        // With no more to go than this, whoever can't get any nearer is there.
        const float FinalApproach=1.6f, LastLeg=4.5f;

        // A post can be taken after the order. Don't keep circling a fallen
        // man or a settled neighbour to get back to the very same place.
        bool ChangePost(Battlefield map)
        {
            if (Duty!=Duty.Moving || !OnMarch || TrenchDuty || FollowingTrench || Team.Accepted.Purpose==MovePurpose.Board ||
                (Goal-Position).sqrMagnitude>=LastLeg*LastLeg) return false;
            map.Survey(this,Goal,LastLeg+Skirmish.BodyGap);
            if (map.Vacant(Goal,Skirmish.BodyGapSquared) && FallenNearby is not { Count:>0 }) return false;
            bool Free(Vector2 at) => at!=Goal && (at-Goal).sqrMagnitude<LastLeg*LastLeg &&
                Battlefield.DistanceToLine(closedStep,Position,at)>=.5f &&
                map.Vacant(at,Battlefield.SlotGapSquared) && map.Routes.OpenSegment(Position,at,Travel.Foot);
            var place=map.Shelter(Goal,available:Free,open:!map.Sheltered(Goal));
            if (place==Goal) place=Position;
            MarchGoal=place;
            Accept(map,place,LastOrder);
            return true;
        }

        bool RecoverRoute(Battlefield map,int tick,float direct)
        {
            var nav=map.Routes;
            var mode=Team.Stats.Travel;
            bool foot=mode==Travel.Foot;
            if (foot && Blocker!=null && tick>=nextBypass && tick>=detourAt &&
                (FollowingTrench || Duty is Duty.Moving or Duty.Returning))
                StepAround(map,tick);
            if (Stall>=100) independentUntil=tick+140;
            // Stagger searches by up to three ticks when a whole formation is held.
            if (foot && (Stall>=60 || tick<closedUntil) && nav.DetourSpare && ((tick+ScanTurn)&3)==0)
            {
                WalkAround(map,tick);
                if (!Walking) return true;
            }
            else if (!foot && Stall>=80 && tick>=nextReplan && tick>=detourAt && nav.Spare)
            {
                FindWayRound(map,tick);
                if (!Walking || pendingFoot) return true;
            }
            if (Stall>=400 || !foot && Driver is { Still:400 } && !Turning && Duty is Duty.Moving or Duty.Returning)
            {
                TryLater(tick);
                return true;
            }

            // Whoever can still step over the fallen is not there yet, however near.
            if (StepsOver(tick)) return false;
            // A queue gets twice as long to clear a crowded destination.
            bool queued=foot && (Headway<.6f || Steering.sqrMagnitude>1);
            int wait=queued ? Stall/2 : Stall;
            if (wait<60) return false;
            float left=Remaining();
            // Whoever lies at his bumper is not in the way of a goal behind him. He backs off.
            if (!foot && Driver?.HeldBy is { Mobile:false } fallen && Vector2.Dot(fallen.Position-Position,destination-Position)<0)
            {
                boxed=true;
                return false;
            }
            // Behind somebody who will drive on he waits his turn, or goes round him. Nor does he give up on a way round
            // he has only just found.
            if (!foot && Duty is Duty.Moving or Duty.Returning && !(detourFound && tick<detourAt) &&
                (Driver?.Behind is { } ahead && ahead.Stays(Driver) || Driver?.HeldBy is { Mobile:false }) &&
                (left<20 || direct<20 && !detourFound && detourTried>=0 &&
                    (direct<2*Driver.HalfLength || Driver.BlockedStop(destination))))
            {
                if (Driver.Behind?.LetPast(Driver,Team.Alliance,tick)==true) return false;
                EndTrip(nav,"road blocked",tick);
                return true;
            }
            if ((!foot && !Tracked && Headway>=.05f) || FollowingTrench || Duty==Duty.Moving && TrenchDuty ||
                Duty==Duty.SeekingShelter && !Sheltered) return false;
            if (left>=FinalApproach && (cursor!=steps.Count-1 || wait<100 || left>=LastLeg)) return false;
            if (!nav.OpenSegment(Position,steps[steps.Count-1],mode)) return false;
            StopHere();
            return true;
        }

        float WalkSpeed(Routes nav) => TravelSpeed(nav.Tick,0,Sneaking(nav.Tick));

        void StartStride(Routes nav,Vector2 direction)
        {
            float speed=WalkSpeed(nav);
            var aim=direction*(Mathf.Min(1,speed)*Headway);
            Velocity=Laws.FootVelocity(Velocity,aim,speed);
            // A man dropping prone can still be braking from a run. Hull clearance and
            // both separation passes must allow that stride until he reaches crawl speed.
            FootStride=Mathf.Max(speed,Velocity.magnitude)*Skirmish.Step;
        }

        // Apply the same penalties to the crossing estimate and the actual stride, in order.
        float CasualtyPace(float speed)
        {
            if (Health==Condition.Injured) speed*=Laws.WoundedPace;
            return Duty==Duty.Carrying || !Mobile ? speed*CarryPace : speed;
        }

        const float CarryPace=.53f;

        internal const float CrawlPace=.27f;

        float TravelSpeed(int tick,float run,bool sneaking,bool onFeet=false)
        {
            // Settle commits a drop after this step. Only a rise needs its old
            // footing on the very first stride, before Settle runs.
            bool committed=!onFeet && !Change.Over(tick);
            bool shifting=committed || !onFeet && Change.To>Stance;
            var low=committed && Change.From>Change.To ? Change.From : shifting ? Change.To : Stance;
            if (shifting) run=0;
            float speed=Pace(run);
            if (tick<SlowedUntil) speed*=.4f;
            if (shifting || sneaking || Team.OrderedStance==Stance && CanSetPosture ||
                low==Stance.Prone && !onFeet && tick<lowUntil && !Pinned)
                speed *= low==Stance.Prone ? CrawlPace : low==Stance.Crouch ? .63f : 1;
            speed=CasualtyPace(speed);
            if (Duty == Duty.SeekingShelter && Health == Condition.Fit && run==0) speed *= 1.24f;
            if (NailedDown && !Withdrawing(tick)) speed *= .35f;
            return speed;
        }

        // The rest of it as somebody weighs it who fears nothing: a driver is slower off the road.
        float Ride() => Team.Field!=null ? Team.Field.Routes.Ride(Position,steps,cursor,Team.Vehicle,GroundLoad) : Remaining();

        void TravelStep(Battlefield map,int tick)
        {
            if (Walking || Duty!=Duty.Waiting) stepBack=null;
            if (tick<Team.PackUntil || Driver is { WaitingForBank:true }) { Velocity=Vector2.zero; return; }
            var nav = map.Routes;
            var mode = Team.Stats.Travel;
            if (Driver!=null && !retracing) LeaveTracks();
            if (Driving)
            {
                if (Controls==default && Velocity==default && Turn==0 && Rack==0) return;
                if (Driver.Waiting || Driver.CornerStop && Velocity.sqrMagnitude<.01f) { Velocity=default; Turn=0; return; }
                var ahead=DriveAhead;
                Roll(map,ahead,(ahead-Position).magnitude,DriverSpeed(WalkSpeed(nav)),tick);
                return;
            }
            // Step holds a pinned runner in place when no refuge is reachable.
            // Once free, resume the interrupted crossing without a second rest.
            if (Duty==Duty.Resting && UnderFire(tick) && (Team.RunOrder==LastOrder || Team.Overwatch) && OnMarch && interruptedOrder==LastOrder &&
                !Sheltered && !Pinned && !needsInjuryRest && Health!=Condition.Exhausted && Fatigue<=.91f &&
                (Goal-Position).sqrMagnitude>=.02f)
                Route(map,Goal,Duty.Moving);
            if (!trenchRoute && Walking && (Duty==Duty.Moving && OwnPost ||
                FootErrand(Duty))) RejoinTrench(map);
            if (AwaitingFootRoute())
            {
                if (!AwaitingPostRoute) StartFootOrder(nav);
                return;
            }
            if (Walking && Duty==Duty.Moving && RunningErrand && (tick+ScanTurn)%Production.TicksPerSecond==0 && nav.Spare &&
                triedTrench!=(map.Cuts.Count,nav.RevisionOf(mode)) && RunnerRoute(map,destination))
                plannedAt=triedTrench.foot;
            bool walking = Walking;
            int revision = walking ? nav.RevisionOf(mode) : plannedAt;
            if (plannedAt != revision && nav.Spare)
            {
                plannedAt = revision;
                Vector2 from = Position;
                bool open=true;
                for (int i=cursor; i<steps.Count && open; ++i)
                {
                    open=nav.OpenSegment(from,steps[i],mode,tracked:Tracked);
                    from = steps[i];
                }
                if (!open)
                {
                    Route(map,destination,Duty);
                    if (pendingFoot) return;
                    walking = Walking;
                }
                // Somebody may have built on his place, or a door beside it.
                else if (mode==Travel.Wheel && Free)
                {
                    steps.RemoveRange(0,cursor);
                    cursor=0;
                    tailCursor=-1;
                    FitPlace(nav);
                }
            }
            // Even on a borrowed route each man has his own approach to the next corner.
            if (walking && (tick+Team.Id)%((mode==Travel.Foot ? 4 : 2)*Production.TicksPerSecond)==0 &&
                nav.Spare && !Turning && !retracing) Heed(map);
            if (!walking)
            {
                Progressed();
                // He got there after all.
                if (Team.Reply==OrderReply.Short && Team.Leader==this && LastOrder==Team.LastOrder && !Stalled && !OnLocalStep &&
                    Team.Accepted.Kind==Intent.Move && AtAsked) Team.Respond("In position",OrderReply.Acknowledged);
                var prior=Velocity;
                Velocity = Vector2.zero;
                Turn *= .79f;
                if (Duty == Duty.SeekingShelter)
                {
                    // An unassigned soldier who reached a trench can keep manning it.
                    if (LastOrder==0 && interruptedOrder!=LastOrder && Team.Work==null && !OnLocalStep &&
                        Team.Garrison==null && !Serving && Errand==0 && map.CutWeight(Position)>=Battlefield.TrenchFloor)
                        Goal=Position;
                    Duty = Duty.Resting;
                }
                else if (Duty == Duty.Moving || Duty == Duty.Returning)
                {
                    if (Short && !Stalled) ReportShort("no way through",tick);
                    if (mode==Travel.Foot && tick<alarmUntil) face=(danger-Position).normalized;
                    // Wheels sent to attack who have him in the sight stay as they are: backing round could cost them the view.
                    else if (!Stalled && (mode==Travel.Foot ||
                        (LastOrder==Team.LastOrder && LastOrder==Team.ArrivalOrder &&
                         Duty==Duty.Moving && (Goal-Position).sqrMagnitude<1 &&
                         (Tracked || Target==null || Team.Accepted.Purpose!=MovePurpose.Attack))))
                        face=mode==Travel.Foot && LastOrder==Team.MarchOrder && Team.Lookout!=Vector2.zero ? Team.Lookout : Team.Heading;
                    Duty = Duty.Waiting;
                }
                if (Inside || (Duty == Duty.Working || Team.Work!=null) && Team.Vehicle is not { Bucket:>0 }) face = Vector2.zero;
                if (mode==Travel.Wheel && (tick+ScanTurn)%100==0 && CanStepAside(tick) &&
                    nav.AtDoor(Position,Facing,Driver.Half) && MakeWay(map)) return;
                if (WayOpens(map)) return;
                // Keep the order through a temporary obstruction. Stagger
                // retries and back off, even when the next search fails.
                if (TriesAgain(tick) && nav.Spare &&
                    (mode!=Travel.Foot || HullGap>=36 || !PostOccupiedBy(hull)))
                {
                    retries=Mathf.Min(5,retries+1);
                    stalledAt=tick;
                    if (!Route(map,destination,heldDuty)) Stalled=true;
                    return;
                }
                if (mode!=Travel.Foot && !Tracked)
                {
                    // Already at the stop. Keep the bearing through a crossing
                    // or an agreed pass, but settle here if the turn is boxed in.
                    // An excavator can't work without it, so it first tries the other way round.
                    if (Headway<=0 && Driver is { Parked:true, Waiting:false } &&
                        (Driver.Behind is { Parked:true } || Driver.HeldBy is { Walking:false } || Driver.Crowded) &&
                        !(Team.Vehicle.Bucket>0 && face!=Vector2.zero && wheels.ParkOtherWay(Facing,face,Axles)))
                    {
                        face=Vector2.zero;
                        if (Team.Vehicle.Bucket>0) pressed=61;
                    }
                    if (face==Vector2.zero) wheels=default;
                    else if (Headway>0 && Driver?.Waiting!=true)
                    {
                        var from=Position;
                        float current=prior.magnitude;
                        if (!wheels.Park(nav,Driver,ref Position,ref Facing,ref current,face,Axles,VehicleLibrary.ServiceBrake,out float yaw))
                        {
                            // Given up, not come round.
                            if (Team.Vehicle.Bucket>0 && Vector2.Dot(Facing,face)<.99f) pressed=61;
                            face=Vector2.zero;
                        }
                        Velocity=(Position-from)/Skirmish.Step;
                        Turn=Mathf.Lerp(Turn,yaw/(56*Skirmish.Step),.3f);
                    }
                }
                else if (Tracked && face!=Vector2.zero)
                {
                    // Turn, in a few steps, to face the way the order pointed.
                    float turn = BattleMath.SignedAngle(Facing,face);
                    const float limit=48*Skirmish.Step;
                    var stood=Position;
                    float yaw=ComeRound(nav,Mathf.Clamp(turn,-limit,limit),out bool stuck);
                    // Walls push a hull aside that turns between them. Half a metre from his place he leaves it at that: farther on
                    // he would wedge himself in.
                    if (Position!=stood && (Position-Goal).sqrMagnitude>.25f)
                    {
                        stuck=true;
                        if (Team.Vehicle.Bucket>0) pressed=61;
                    }
                    // Doors and repairs wait for the turn.
                    if (stuck) face=Vector2.zero;
                    if (yaw==0) return;
                    Turn=Mathf.Lerp(Turn,yaw/limit,.3f);
                    if (Mathf.Abs(turn)<limit) face=Vector2.zero;
                }
                // Shuffle off anyone standing on the same spot, and clear of a
                // vehicle's path.
                // A turning corner can catch a stationary person before
                // there's room for a full sidestep. Slide also handles a
                // zero-length step and finds the closest open edge.
                if (mode==Travel.Foot && Duty!=Duty.Recovering &&
                    (Steering.sqrMagnitude>.0004f || BlockingHull(Position,Position,nav)!=null))
                    Shuffle(map,prior,Steering);
                else if (stepBack is Vector2 post)
                {
                    if (map.StepClear(this,post)) Shuffle(map,prior,Vector2.zero,post);
                    if (Position==post) stepBack=null;
                }
                else if (InTrench && TrenchRun>=0 && Duty==Duty.Waiting && !Stalled && Team.Work==null)
                {
                    var footing=ParapetFooting(map);
                    if (footing!=Position && map.StepClear(this,footing))
                        Shuffle(map,prior,Vector2.zero,footing);
                }
                if (mode==Travel.Foot)
                {
                    // Only now is it settled whether he stands and aims. On a short step his feet bring him round to his man.
                    LookTo(tick<glanceUntil && Target==null ? danger-Position : face,tick);
                    if (Vector2.Dot(Facing,face)>.9999f) face=Vector2.zero;
                }
                return;
            }

            // A file stalled in front of a queued teammate must clear
            // together. Sidestepping just the first walker lets the next
            // one fill the gap before the driver can move. After an extended
            // stop, keep the shoulder clear between successive walkers.
            bool queued=HullGap<36 && hull.Still>=160;
            if (mode==Travel.Foot && Duty==Duty.Moving && !Team.Holding && Team.Work==null &&
                HullGap<36 && hull.Moving && hull.Speed<.25f && hull.Alliance==Team.Alliance &&
                (queued || hull.HeldBy!=null && (Delayed || Velocity.sqrMagnitude<=.5f)))
            {
                var offset=Position-hull.At;
                var axis=hull.TravelAxis;
                float along=Vector2.Dot(offset,axis), side=Vector2.Dot(offset,Vector2.Perpendicular(axis));
                if (along>0 && Mathf.Abs(side)<(queued ? Mathf.Max(2.1f,hull.BrakingWidth) : hull.BrakingWidth) &&
                    map.ClearViewAt(Position,SightGround(map,Position)+EyeHeight(map,tick),hull.At,hull.EyeAt(map)) &&
                    ChooseShoulder(map,hull,along,side,false,Mathf.Sign(side),float.NaN,tick))
                {
                    Shuffle(map,Velocity,shoulder*(shoulderError*2.3f));
                    if (Velocity!=Vector2.zero) return;
                }
            }

            if (WaitingAtField(tick) || LyingLow(tick)) return;
            // An agreed stop is not a failed route. Keep the wheel still and
            // don't discard the shoulder leg while waiting for a long pass.
            if (mode==Travel.Wheel && (Driver?.Waiting==true && Driver.Still<400 ||
                Driver is { CornerStop:true } && Velocity.sqrMagnitude<.01f))
            {
                Velocity=Vector2.zero;
                Turn*=.79f;
                return;
            }
            if (mode==Travel.Foot && TakeOff(map,tick)) return;
            float remaining=Remaining(out var measuredLeg,out float legLength);
            bool dash=false;
            if (mode==Travel.Foot && WaitTurn(map,tick,remaining,out dash)) return;
            var toGoal=destination-Position;
            float direct=toGoal.Equals(measuredLeg) ? legLength : toGoal.magnitude;
            MeasureProgress(direct,remaining);
            float left=remaining;
            if (Delayed || Blocker!=null || Driver is { Still:400 } || tick<closedUntil)
            {
                if (RecoverRoute(map,tick,direct)) return;
                // A bypass can replace the leg without advancing the cursor.
                left=Remaining();
            }
            // Give way at the post, while a man still rounding the hull keeps his route.
            if (left<FinalApproach && mode==Travel.Foot && Duty==Duty.Moving && destination==Goal &&
                HullGap<36 && hull.Parked && PostOccupiedBy(hull))
            {
                TryLater(tick);
                return;
            }
            if (mode==Travel.Wheel && Headway<.05f && left<FinalApproach && nav.OpenSegment(Position,steps[steps.Count-1],mode))
            {
                StopHere();
                return;
            }

            // Cut corners whenever the waypoint after next is in clear sight, so
            // a borrowed or grid-shaped path straightens out as people walk it.
            // On a road round a gun every bend is there for a reason. He only cuts the one he has come to.
            // And never back across the front of armour he is on his way round.
            bool freeRoute=mode==Travel.Foot && !FollowingTrench && runnerCut==null && !BringingTube;
            bool crossing=freeRoute && OrderedRun;
            // A failed shortcut needs the bend that the replacement path restored.
            if (freeRoute && jammed==0 && tick>=detourAt && cursor+1<steps.Count &&
                ((steps[cursor]-Position).sqrMagnitude<6 || !wary && (tick+ScanTurn)%5==0) &&
                (crossing ? nav.OpenSegment(Position,steps[cursor+1],mode) : nav.Cruise(Position,steps[cursor+1],mode)) &&
                !map.HotAhead(Position,steps[cursor+1],out _) &&
                !(ArmorAlert(tick) && ArmorAcross(steps[cursor+1],armorAt-Position)) &&
                (detourAt==0 || nav.ParkedClear(Position,steps[cursor+1],mode))) ++cursor;
            if (freeRoute && tick>=detourAt && (tick+ScanTurn)%6==0 && nav.DetourSpare &&
                map.HotAhead(Position,steps[cursor],out var hotSpot))
                PassVehicle(nav,hotSpot,Vector2.zero,tick,heat:map);
            if (BelowDeck && map.DeckAt(Position) is { } bridge) FollowBank(map,bridge);
            Vector2 next = steps[cursor], delta = next-Position;
            // A detour can replace the leg without advancing the cursor.
            float distance=delta.Equals(measuredLeg) ? legLength : delta.magnitude;
            bool final = cursor == steps.Count-1;
            bool sneaking=Sneaking(tick);
            rushing=mode==Travel.Foot && MarchStride && Stance==Stance.Stand && !sneaking && left>2 &&
                (PassageStart<0 || tick<washedUntil || tick<pressureUntil || dash ||
                    tick<alarmUntil && (Duty==Duty.SeekingShelter || Charging(left)));
            // A walker can jog to recover his place. Only grant the extra
            // stride his formation asks for, subject to his own fatigue.
            bool regain=Marching && !OrderedRun && !rushing && !sneaking &&
                !InPassage && !UnderFire(tick) && distance>2 && Lag>1.5f && MarchPace>1;
            if (regain) rushing=true;
            float run=RunEffort;
            if (regain) run=Mathf.Min(run,Team.Speed*(MarchPace-1)/RunBonus);
            float speed=TravelSpeed(tick,run,sneaking);
            if (mode == Travel.Wheel)
            {
                var was=Facing;
                Drive(map,next,distance,DriverSpeed(speed),tick);
                if (Turning) return;
                bool on=Mathf.Abs(Vector2.Dot(Velocity,Facing))>.1f;
                pressed=on || Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(was),Facing))>.0017f || Headway<.05f ? 0 : pressed+1;
                // Somebody who hasn't left his nose for five seconds holds him just as a wall does.
                boxed=!on && (boxed || pressed>(Tracked ? 10 : 40) || Driver is { HeldFor:>=100 });
                return;
            }
            var heading = distance > .0001f ? delta/distance : Facing;
            bool marching=Duty==Duty.Moving && OnMarch;
            bool together=false;
            Vector2? screen=null;
            if (marching && !FollowingTrench)
            {
                var ground=sneaking || UnderFire(tick) || HasNews(tick) || Target!=null || Team.Overwatch
                    ? MarchGround.Cover : Team.PreferredGround;
                together=crossing && Marching && Team.RunningTogether && ground!=MarchGround.Cover && !dash;
                if (together) ground=MarchGround.Direct;
                if (Team.Advancing && Team.Screen==Section.ScreenPhase.Crossing && !InPassage && tick>=detourAt)
                    screen=ThroughSmoke(map,tick,next,distance,heading);
                heading=screen ?? MarchHeading(map,tick,next,heading,distance,ground);
                if (ground==MarchGround.Road && map.OnRoad(Position)) speed*=RoadPace;
            }
            speed=FootSpeed(nav,heading,speed);
            FootStride=speed*Skirmish.Step;
            Velocity=Vector2.ClampMagnitude(Velocity,speed);
            // Keep the lane choice current while waiting. Braking uses only the incoming stride.
            if (WaitingForTraffic || Headway<.3f && Steering.sqrMagnitude<.12f && distance>1)
            {
                Coast(map,Velocity,speed);
                return;
            }
            strodeAt=tick;
            // Let the feet catch up to a turn before opening the stride.
            // A rear glance or a contact behind can mean a few back steps.
            var facing=Target!=null && Duty!=Duty.SeekingShelter && !Fleeing ? LookFacing : Facing;
            if (Vector2.Dot(heading,facing)<0) speed=Mathf.Min(speed,2.35f);
            // Ease out of the jog over the route's last few metres, never
            // at intermediate corners. Keep slower terrain and traffic limits.
            bool arriving=left<6 && QuietArrival(tick);
            if (arriving)
            {
                float stride=ScanTurn*3%7/6f;
                float walk=Mathf.Min(speed,1.4f+.2f*stride);
                speed=Mathf.SmoothStep(walk,speed,Mathf.InverseLerp(2,6-stride,left));
            }
            // Start the tail guard's longer turn a little earlier than a
            // wing's quarter turn. An explicit bearing always wins.
            var sector=LastOrder==Team.ArrivalOrder ? Team.Heading : Outlook;
            bool takingPost=arriving && final && sector!=Vector2.zero &&
                distance<.46f-.34f*Vector2.Dot(heading,sector);
            Vector2 desired = heading*speed;
            if (Marching && marching &&
                !InPassage && distance>2 && tick>=independentUntil && tick>=detourAt)
            {
                float blend=Mathf.InverseLerp(2,7,distance);
                // The formation already corrects distance along the route.
                // Preserve some of each walker's stride even on a clear road.
                float pace=together ? MarchPace : MarchPace/Mathf.Lerp(1,PersonalPace,.6f)+.12f*PaceVariation(tick);
                // The front of an ordered run clears the exit at its own pace.
                // Headway still limits the file, and the rear can still close up.
                if (crossing && run>0 && !together) pace=Mathf.Max(1,pace);
                if (left>7 && Health==Condition.Fit && Fatigue<.75f && Headway>.9f && Steering.sqrMagnitude<.1f)
                {
                    if (tick<catchUpUntil) pace=Mathf.Max(pace,1.25f);
                    else if (Team.Shield is { } driver && !InStreet)
                    {
                        float gap=Vector2.Dot(driver.At-Position,driver.Facing)-driver.HalfLength;
                        pace=Mathf.Max(pace,1+.25f*Mathf.InverseLerp(4,10,gap));
                    }
                }
                desired*=Mathf.Lerp(1,Mathf.Clamp(pace,.42f,1.4f),blend);
                if (!screen.HasValue && !InStreet && Headway>.7f)
                {
                    // Give up formation correction as a neighbour presses in. Switching it
                    // off at a fixed gap steers the next stride straight back into him.
                    // On a bend the guide's sideways step can send a slower man backwards.
                    var sideStep=MarchSide*(blend*Mathf.Clamp01(1-Steering.sqrMagnitude));
                    if (Vector2.Dot(desired+sideStep,heading)<=0) sideStep-=heading*Vector2.Dot(sideStep,heading);
                    desired+=sideStep;
                    if (together) desired=Vector2.ClampMagnitude(desired,speed*Mathf.Lerp(1,Mathf.Clamp01(pace),blend));
                }
            }
            if (!final && distance<2.6f)
            {
                var outgoing=(steps[cursor+1]-next).normalized;
                var approach=heading;
                if (crossing && tick>=detourAt)
                {
                    // Carry the stride around a clear bend. Keep the inside
                    // corner until the arc itself clears the obstacle.
                    var lead=Vector2.MoveTowards(next,steps[cursor+1],2.6f-distance);
                    if (nav.OpenSegment(Position,lead,mode) &&
                        (detourAt==0 || nav.ParkedClear(Position,lead,mode)))
                    {
                        approach=(lead-Position).normalized;
                        desired=approach*desired.magnitude;
                    }
                }
                float bend=1-Vector2.Dot(approach,outgoing);
                desired*=1-Mathf.Min(.53f,bend*.43f)*(1-distance/2.6f);
            }
            if (Team.Overwatch && (marching || AtApproach) && !InPassage && distance>2 && HullGap>=36)
                desired=PassWatch(map,tick,desired,distance);
            if (marching && LineTurn==MarchTurn.Move && distance>2 && Team.Alongside(this) is Vector2 flank)
                desired=flank;
            if (Duty==Duty.Moving) desired*=Headway;
            if (Marching && marching && MarchLimit<speed)
                desired=Vector2.ClampMagnitude(desired,MarchLimit);
            desired += Steering*Mathf.Clamp01(distance);
            if (Team.Shield is { } shield && OnMarch) desired=ClearEscort(nav,desired,shield);
            // Square off a diagonal crossing at the bonnet. Preserve the
            // stride across the road without walking into the stopped vehicle.
            if (CrossingFront!=null)
            {
                var axis=CrossingFront.Facing;
                desired-=axis*Mathf.Min(0,Vector2.Dot(desired,axis));
            }
            var incoming=Velocity;
            // Take shorter steps while pivoting into an ordinary move, not for a pace aside with the eyes on the road.
            // Intentional backsteps while watching a contact keep their pace.
            bool relaxed=marching && Target==null && tick>=glanceUntil && !UnderFire(tick);
            if (relaxed && !InPassage && !takingPost)
            {
                float turn=Vector2.Dot(WayOn.normalized,Facing);
                if (turn<.6f) desired=Vector2.ClampMagnitude(desired,Mathf.Lerp(.48f,speed,Mathf.InverseLerp(-.8f,.6f,turn)));
            }
            // A short step limits speed but a man on his feet can still push
            // off with his full stride. A rise from prone begins as a crawl.
            bool rising=Change.From==Stance.Prone && Stance!=Stance.Prone && !Change.Over(tick);
            float peak=rising || sneaking ? speed : Mathf.Max(speed,Pace(Target!=null ? run : 1));
            if (passing!=null)
            {
                float available=Laws.MovingTime(shoulderTime,incoming.magnitude,peak);
                float outward=Mathf.Min(2.6f,shoulderError/Mathf.Max(1/2.8f,available));
                desired+=shoulder*Mathf.Max(0,outward-Vector2.Dot(desired,shoulder));
            }
            desired=Vector2.ClampMagnitude(desired,speed);
            // A sidestep can carry him back under a window even on a cool leg.
            if (freeRoute && map.HotWindows.Count!=0 && Steering!=Vector2.zero)
            {
                var stop=Position+desired*Skirmish.Step+incoming.normalized*Laws.FootStopDistance(incoming.magnitude);
                if (map.HotAhead(Position,stop,out _)) desired=delta.normalized*desired.magnitude;
            }
            Velocity=Laws.FootVelocity(incoming,desired,peak,final ? Mathf.Min(stopShort,distance) : stopShort);
            var candidate = Position+Velocity*Skirmish.Step;
            // Finish the stride along the last few millimetres of the leg.
            // A lateral push here otherwise makes the next step go backwards.
            const float landing=.013f;
            float strideLength=Velocity.magnitude*Skirmish.Step;
            if (final && (candidate-next).sqrMagnitude<landing*landing)
                candidate=Vector2.MoveTowards(Position,next,strideLength);
            bool reached=distance<=FootStride && distance < Mathf.Max(final ? landing : .055f,strideLength) &&
                nav.OpenSegment(Position,next,mode) && (!FollowingTrench || TrenchWalk.OnFloor(map,Position,next));
            if (reached)
            {
                candidate = next;
            }
            else if ((candidate-next).sqrMagnitude >= distance*distance-.0001f ||
                     !KeepsTrench(map,candidate) || !nav.OpenSegment(Position,candidate,mode) ||
                     (InPassage && !nav.OpenSegment(candidate,Vector2.MoveTowards(Position,next,2),mode)))
            {
                // Take the known clear segment if local steering would leave it.
                // Brake through a reversal before stepping onto the clear leg.
                // Don't snap from a sideways stride to full speed around a corner.
                var axis=delta.normalized;
                float along=Mathf.Max(0,Vector2.Dot(incoming,axis));
                float budget=Laws.BrakeStep-(incoming-axis*along).magnitude;
                if (budget<=0)
                {
                    if (!Coast(map,incoming,speed)) Velocity=Vector2.zero;
                    return;
                }
                float stride=Mathf.MoveTowards(along,Velocity.magnitude,budget);
                candidate = Vector2.MoveTowards(Position,next,stride*Skirmish.Step);
                bool blocked=!nav.OpenSegment(Position,candidate,mode);
                if (blocked && !FollowingTrench && RoundEdge(nav,next,axis) is { } edge)
                {
                    steps.Insert(cursor,roundEdge=edge);
                    tailCursor=-1;
                    candidate=Vector2.MoveTowards(Position,edge,stride*Skirmish.Step);
                }
                else if (blocked || !KeepsTrench(map,candidate))
                {
                    // Clipped a corner: plan again from here at once, then give a
                    // fresh plan a few steps before planning again.
                    ++jammed;
                    if ((jammed==1 || jammed%12==0) && nav.Spare) Replan(map);
                    Velocity = Vector2.zero;
                    return;
                }
            }
            jammed = 0;
            if (!detourFound && tick<detourAt && !StepsOver(tick) && Blocker is { Mobile:false } fallen)
            {
                var gap=Skirmish.FromBody(candidate-fallen.Previous,fallen.PreviousFacing);
                if (gap.sqrMagnitude<Skirmish.BodyGapSquared &&
                    gap.sqrMagnitude<Skirmish.FromBody(Position-fallen.Previous,fallen.PreviousFacing).sqrMagnitude)
                {
                    Velocity=Vector2.zero;
                    return;
                }
            }
            if (HullGap<36)
            {
                var clear=OutsideHull(candidate,nav);
                if (clear!=candidate && !KeepsTrench(map,clear)) clear=Position;
                // Pressed against a parked vehicle in the way: walk round it.
                if (!FollowingTrench && clear!=candidate && (clear-Position).sqrMagnitude<.0004f && tick>=detourAt)
                {
                    if (Delayed && hull.Parked && WallLink.Wall==null && runnerCut==null)
                        PassVehicle(nav,hull.At,hull.Facing,tick);
                    else
                    {
                        detourAt=tick+40;
                        RoundHull(nav,hull);
                    }
                }
                candidate=clear;
            }
            if (BelowDeck) candidate=BankStep(map,candidate);
            // Only the excess over progress to the destination was spent on the detour.
            if (wary) detourWalk+=Mathf.Max(0,Vector2.Distance(Position,candidate)+Vector2.Distance(candidate,destination)-direct);
            if (reached && candidate==next)
            {
                ++cursor;
                // Measure the run-up before the last stride is clipped to the lip.
                if (WallLink.Wall!=null && next==WallLink.From && Walking)
                {
                    Position=candidate;
                    if (TakeOff(map,tick)) return;
                }
                // Keep the tail guard on watch across the moving-to-idle tick.
                if (takingPost)
                {
                    Duty=Duty.Waiting;
                    FaceWatch(sector);
                }
                if (runnerCut is {} link)
                {
                    if (next==link.entry) trenchRoute=true;
                    if (next==link.exit) { trenchRoute=false; runnerCut=null; }
                }
            }
            Velocity=Vector2.ClampMagnitude((candidate-Position)/Skirmish.Step,speed);
            Position = candidate;
            if (Velocity.sqrMagnitude < .001f) return;
            if (takingPost) TurnOnFoot(sector);
            else TurnOnFoot(tick<glanceUntil && Target==null && patient==null ? danger-Position : WayOn);
        }

        internal static Vector2 Rotate(Vector2 v,float degrees)
        {
            float r = degrees*Mathf.Deg2Rad;
            return (v*BattleMath.Cos(r)+Vector2.Perpendicular(v)*BattleMath.Sin(r)).normalized;
        }

        System.Collections.Generic.List<Vector2> bypass;
        int detourTried=-1;
        bool detourFound;
        internal bool DetourFailed(int tick) => detourTried==tick && !detourFound;
        internal bool UnderWay => Walking;
        // Past a waypoint less than a metre off, which says nothing about the way on.
        internal Vector2 RoadTarget => Driving ? DriveAhead : Climbing ? WallLink.To : !Walking ? Position : retracing ? Position+Facing*(TracksBehind ? -4 : 4) : Turning ? Position+Facing*(turn.Now.Back ? -4 : 4) : reversePoint==steps[cursor] || Driver?.ReverseStop==steps[cursor] ? steps[cursor] :
            RoadUser.LaneTarget(Position,steps,cursor);
        // Near his place he sees how he will come to stand. If that is on a doorstep he rolls on until it is free, or stops before it.
        bool PassDoor(Routes nav,Vector2 end,float left,float stop)
        {
            if (left>stop+12) return false;
            var axis=left<1 ? Facing : Tracked ? (end-Position)/left : Rotate(Facing,2*BattleMath.SignedAngle(Facing,end-Position));
            if (!nav.AtDoor(end,axis,Driver.Half)) return false;
            float roll=nav.LeaveDoor(Driver.Half,end,axis,true);
            if (roll==0 || left+roll<stop*.9f) return false;
            Goal=steps[cursor]=end+axis*roll;
            if (Team.Destination==destination) Team.Destination=Goal;
            destination=Goal;
            tailCursor=-1;
            return true;
        }

        // Straight on or back until the door or the way he blocks is free.
        bool RollOff(Routes nav,IPasser passer=null)
        {
            float roll=nav.AtDoor(Position,Facing,Driver.Half,passer) ? nav.LeaveDoor(Driver.Half,Position,Facing,false,passer) : 0;
            if (roll==0) return false;
            destination=Goal=Position+Facing*roll;
            Duty=Duty.Moving;
            cursor=0;
            steps.Clear();
            if (roll<0) BackOut(Goal);
            else steps.Add(Goal);
            tailCursor=-1;
            return true;
        }

        Vector2 IPasser.Heading => (steps[cursor]-Position).normalized;
        bool IPasser.Meets(Vector2 at,Vector2 facing,Vector2 half) => Routes.InWay(Position,steps,cursor,RoadUser.Shoulder,20,at,facing,half);

        // Nobody told him to stand on a doorstep, or in the only way of somebody who wants past. He simply rolls off it, or finds
        // a place close by, or drives to the next shoulder of that lane. While a squad is on its way to board he stays.
        internal bool MakeWay(Battlefield map,IPasser passer=null)
        {
            var nav=map.Routes;
            if (Team.Expects(nav.Tick)) return false;
            if (RollOff(nav,passer)) return true;
            bypass ??= new(12);
            bypass.Clear();
            bypass.Add(Position);
            var place=nav.Fit(Driver.Half,Axles,Position,Facing,bypass,Position,default,out _,near:2,passer:passer,unit:Team);
            if (place==Position && (passer==null ||
                !nav.PullOver(Position,-passer.Heading,out _,out place) && !nav.PullOver(Position,passer.Heading,out _,out place))) return false;
            Goal=place;
            return Route(map,place,Duty.Moving);
        }

        internal void BackOut(Vector2 back)
        {
            if (Tracked) reversePoint=back;
            EndTurn();
            Driver.ReverseStop=back;
            steps.Insert(cursor,back);
            Rerouted();
        }

        // Whether the line ahead is his to choose.
        internal bool Free => !Turning && !retracing && !AtBay && !Backing && !pendingFoot;
        internal void Rerouted() => tailCursor=-1;
        // Tight: not round somebody, but off a road his hull doesn't get onto.
        internal void PassVehicle(Routes nav,Vector2 center,Vector2 axis,int tick,bool pedestrian=false,bool delivery=false,
            bool avoidStep=false,bool tight=false,Battlefield heat=null,float longest=float.PositiveInfinity)
        {
            // A new body still stops the driver immediately, but don't
            // replace a successful bypass mid-pivot every two seconds.
            if (!Walking || pendingFoot || !nav.DetourSpare || !avoidStep && tick<detourAt && (!pedestrian || detourFound)) return;
            detourAt=tick+40;
            detourTried=tick;
            detourFound=false;
            var approach=Team.Stats.Travel==Travel.Wheel && !Tracked && Driver!=null
                ? Driver.DetourStart(nav,center,pedestrian,TurnRadius) : Position;
            bool docking=Docking;
            if (docking && cursor+1>=steps.Count) return;
            int rejoin=steps.Count-(docking ? 2 : 1);
            // A distant destination may need another search block. Keep the
            // rest of the walk and only replace the obstructed turns.
            if (Team.Stats.Human && Delayed && axis!=Vector2.zero)
                for (int i=cursor+1;i<rejoin;i++)
                    if ((steps[i]-center).sqrMagnitude>Routes.DetourRange*Routes.DetourRange) { rejoin=i; break; }
            if (!pedestrian && !tight && !Backing && Driver is { Still:>=40, Behind:not { Parked:false } } &&
                Velocity.sqrMagnitude<.0025f && Vector2.Dot(center-Position,Facing)>0)
            {
                if (Tracked)
                {
                    var back=Driver.DetourStart(nav,center,false,Driver.HalfLength);
                    if (back!=Position && nav.WreckClear(Driver,back,Facing) && nav.ParkedClear(Position,back,Travel.Wheel,Driver))
                        approach=back;
                }
                // Rejoin the known route beyond the queue. A local bypass
                // shouldn't spend its search budget crossing the whole map.
                for (int i=cursor;i<rejoin;i++)
                {
                    if (Vector2.Dot(steps[i]-center,Facing)<10) continue;
                    if (delivery && !nav.ParkedClear(steps[i],steps[i],Travel.Wheel,Driver)) continue;
                    rejoin=i;
                    break;
                }
            }
            bool Clear(Vector2 a,Vector2 b) => nav.Cruise(a,b) && nav.ParkedClear(a,b,Travel.Wheel,Driver);
            int resume=rejoin+1;
            bypass ??= new(12);
            // The full sweep of his corners can shut a street that he still fits through along his flanks. Rather than go a
            // long way round he takes that. It is looked for first, a long way uses up the tick's search.
            List<Vector2> close=null;
            if (!tight && !pedestrian && !avoidStep && heat==null && Driver!=null &&
                !nav.Around(approach,steps[rejoin],center,axis,Travel.Wheel,close=new(12),driver:Driver,closed:turn.Closed,snug:true)) close=null;
            // Half a minute's walk from his place he doesn't turn back for a road that is too tight for him as well.
            int next=0;
            bool past=Team.Stats.Human && !pedestrian && heat==null && nav.PastHulls(Position,steps,cursor,rejoin,null,bypass,out next);
            bool found=past || (tight ? nav.OtherRoad(Driver,approach,steps[rejoin],turn.Shut(nav,Driver),bypass,Remaining()>=ShortWalk) :
                nav.Around(approach,steps[rejoin],center,axis,Team.Stats.Travel,bypass,pedestrian,Driver,avoidStep ? this : null,turn.Closed,heat));
            // Backing up before he can start round costs him more than the longer side, as long as he can take that one rolling.
            if (found && !tight && !pedestrian && Driver!=null && !Tracked && !Backing && approach==Position && Behind(bypass[0]))
            {
                var ahead=new List<Vector2>(12);
                if (nav.Around(approach,steps[rejoin],center,axis,Travel.Wheel,ahead,driver:Driver,closed:new() { (bypass[0],axis) }) &&
                    !Behind(ahead[0]) && Routes.WalkLength(Position,ahead)<Routes.WalkLength(Position,bypass)+2*Mathf.PI*TurnRadius)
                    (bypass,ahead)=(ahead,bypass);
            }
            bool Behind(Vector2 at) => WheelSteer.OffLock(Position,Facing,at,Axles);
            if (close!=null && (!found || Routes.WalkLength(Position,close)+Routes.DetourRange<Routes.WalkLength(Position,bypass)))
                (bypass,found)=(close,true);
            if (!found && delivery && approach!=Position)
            {
                // A boxed-in destination must not trap the delivery too. Back off
                // and clear its fixed lane, keeping the original route for later.
                var across=Vector2.Perpendicular(axis);
                var offset=across*Mathf.Sign(Vector2.Dot(steps[cursor]-center,across))*
                    (Routes.WreckSize(Role.Hauler).y+Driver.Half.magnitude+1);
                // Wheels swing out on their turning circle. Tracks pivot where they backed to.
                var end=center+axis*(Tracked ? Vector2.Dot(approach-center,axis) :
                    Mathf.Sign(Vector2.Dot(Position-center,axis))*TurnRadius);
                for (int side=0;side<2;side++,offset=-offset)
                {
                    var shoulder=end+offset;
                    if (!Clear(approach,shoulder) || !nav.OpenSegment(shoulder,steps[cursor],Travel.Wheel)) continue;
                    bypass.Add(shoulder);
                    resume=cursor;
                    found=true;
                    break;
                }
            }
            if (found)
            {
                for (int i=past ? next : resume;i<steps.Count;i++) bypass.Add(steps[i]);
                if (Team.Stats.Travel==Travel.Wheel) nav.Widen(approach,bypass,Driver?.Half.y ?? 0,Tracked);
                if (approach!=Position) bypass.Insert(0,approach);
                // Making room at a wall can put the flank back over the casualty.
                if (pedestrian && Driver?.ShutByFallen(Position,bypass)==true) return;
                float extra=Routes.WalkLength(Position,bypass)-Remaining();
                if (extra>longest) return;
                // Nor far round one sent with us who is only waiting his turn: he is gone before the way round is driven. Unless he
                // has stood half a minute, or has no road at all.
                if (!pedestrian && !tight && heat==null && extra>Routes.DetourRange &&
                    Driver?.Behind is { Moving:true, Immobile:false, Still:<30*Production.TicksPerSecond } friend && friend.Alliance==Driver.Alliance && friend.SentWith(Team)) return;
                // Only comrades fill the gap ahead, and they go on. He waits there for as long as the way round would take him
                // before he takes that: at worst twice the time of whoever knew how long they need.
                if (Team.Stats.Human && !pedestrian && avoidStep && extra>LongWay && Blocker is not { Mobile:false } &&
                    Stall*Skirmish.Step*FreePace<extra && GapOpen(nav,center)) return;
                // On his way into a house he goes round the fallen only while that is quicker than stepping over them.
                if (SeekingEntry && avoidStep && FallenNearby is { Count:>0 } && extra>Stride(nav,tick)*OverSeconds) return;
                // He pushes a wreck away sooner than go far round it. Past this range the street would have let him by.
                if (!pedestrian && Driver?.Shoves(nav,center) is > 0 and var shove && extra/Team.Vehicle.OffRoadSpeed>Routes.DetourRange/shove) return;
                // Avoid long detours around teammates already stepping aside.
                if (extra>LongWay && (Team.Stats.Human && Stall<160 && !avoidStep ||
                     pedestrian && Driver?.HeldBy is { Mobile:true, Walking:true } walker && !walker.Team.Hostile(Team))) return;
                detourFound=true;
                EndTurn();
                if (Tracked && approach!=Position) reversePoint=approach;
                if (delivery && !Tracked && approach!=Position) Driver.ReverseStop=approach;
                steps.Clear();
                steps.AddRange(bypass);
                cursor=0;
                if (Team.Stats.Travel==Travel.Wheel) FitPlace(nav);
                tailCursor=-1;
                detourAt=tick+100;
                // Progress now counts along the way round, which is longer;
                // finding it again and again without moving is no progress.
                shortestRoute=Remaining();
                return;
            }
            if (Team.Stats.Human || pedestrian) return;
            var lateral=Vector2.Perpendicular(Facing)*4.6f;
            for (int pass=0;pass<2;pass++,lateral=-lateral)
            {
                var near=center+lateral-Facing*5;
                var far=center+lateral+Facing*5;
                if (Vector2.Dot(steps[cursor]-center,Facing)<0 || !Clear(Position,near) ||
                    !Clear(near,far) || !Clear(far,steps[cursor])) continue;
                steps.Insert(cursor,far);
                steps.Insert(cursor,near);
                tailCursor=-1;
                return;
            }
        }

        int turnRetry;
        // Solid things leave him no way on as he stands, or for a while he has come neither on nor round. It takes a
        // planned turn to get out of there, and a new order in the middle of it doesn't change that.
        bool boxed;
        // How far walls have pushed him aside since he last rolled. More than a worked out turn keeps from things is no slipping past.
        const float Slip=.15f;
        float slipped;
        int pressed;
        internal bool Retracing => retracing;
        // A new order does not free a driver who is still backing out.
        void EndTurn() { turn.End(); retracing&=Walking; }

        // The way he came, up to where he stood a tick ago. A driver who finds no way on takes it back: all of that ground is
        // known to fit the vehicle. There is a mark wherever he changed between going on, going back and coming round, so that
        // each stretch between two of them can be driven just as it was.
        const float TrackSpacing=.6f, TrackSlip=.03f;
        (Vector2 at,Vector2 facing)[] tracks;
        int trackCount;
        (Vector2 at,Vector2 facing) trackEnd;
        int trackStroke;
        bool retracing;
        // Metres taken back since he last looked for room to turn.
        float retraced;
        // The mark his worked out turn starts from.
        int retreat;

        void LeaveTracks()
        {
            var step=Position-trackEnd.at;
            // Carried here: the old tracks lead somewhere else.
            if (tracks==null || step.sqrMagnitude>1)
            {
                tracks ??= new (Vector2,Vector2)[TurnSearch.Marks];
                trackCount=trackStroke=0;
                trackEnd=(Position,Facing);
                return;
            }
            float along=Vector2.Dot(step,Facing), swing=Driver.HalfLength*BattleMath.Angle(Facing,trackEnd.facing)*Mathf.Deg2Rad;
            bool round=Tracked && swing>Mathf.Abs(along);
            if ((round ? swing : Mathf.Abs(along))<.01f) return;
            int stroke=round ? 2 : along>0 ? 1 : -1;
            if (stroke!=trackStroke || trackCount==0) Mark(trackEnd);
            trackStroke=stroke;
            trackEnd=(Position,Facing);
            var last=tracks[trackCount-1];
            // Pushed aside by a wall, he left the line from mark to mark.
            var way=Position-last.at;
            float aside=round ? way.magnitude : Mathf.Abs(Vector2.Dot(way,Vector2.Perpendicular((Facing+last.facing).normalized)));
            if (way.sqrMagnitude>=TrackSpacing*TrackSpacing || Vector2.Dot(Facing,last.facing)<.99f || aside>TrackSlip) Mark(trackEnd);

            void Mark((Vector2 at,Vector2 facing) pose)
            {
                // Rocking to and fro on one spot adds nothing. Go on from where he first stood there.
                for (int i=0;i<trackCount;i++)
                    if ((pose.at-tracks[i].at).sqrMagnitude<.01f && Vector2.Dot(pose.facing,tracks[i].facing)>.9994f) { trackCount=i+1; return; }
                if (trackCount==tracks.Length) System.Array.Copy(tracks,1,tracks,0,--trackCount);
                tracks[trackCount++]=pose;
            }
        }

        internal ((Vector2 at,Vector2 facing)[] marks,int count) WayBack => (tracks,trackCount);

        // Whether the next stretch of his tracks lies behind him.
        bool TracksBehind => trackCount!=0 && Vector2.Dot(tracks[trackCount-1].at-Position,Facing)<0;

        // One tick of taking the way back. True where it is worth looking for room to turn again. Where somebody is in the way
        // he stops, and tries again later. Past something solid he makes for the mark before.
        bool Retrace(Routes nav,float braking,int tick)
        {
            if (trackCount==0) { Velocity=Vector2.zero; return true; }
            var from=Position;
            var (at,facing)=tracks[trackCount-1];
            bool back=TracksBehind;
            float left=(at-from).magnitude, bend=BattleMath.SignedAngle(Facing,facing), run=left, share=1;
            if (left>.02f || Mathf.Abs(bend)>1)
            {
                // He stops where the stretch ends in a change of gear or a turn on the spot.
                for (int i=trackCount-1;i>0;i--)
                {
                    var leg=tracks[i-1].at-tracks[i].at;
                    if (leg.sqrMagnitude<.0025f || Vector2.Dot(leg,tracks[i].facing)<0!=back) break;
                    run+=leg.magnitude;
                }
                float current=Vector2.Dot(Velocity,Facing)<0==back ? Velocity.magnitude : 0;
                float limit=Headway<=0 ? 0 : Routes.StopSpeed(run,braking,Tracked ? Team.Vehicle.ReverseSpeed : 2.4f)*Headway;
                current=Driver.CheckSpeed(current,RoadUser.ChangeSpeed(current,limit,Driver.PullAt(current),braking),braking);
                if (left>.001f) share=Mathf.Min(1,current*Skirmish.Step/left);
                if (Tracked) share=Mathf.Min(share,Headway<=0 && (left>.001f || Driver.HeldBy==null) ? 0 : Team.Vehicle.PivotRate*Skirmish.Step/Mathf.Max(.01f,Mathf.Abs(bend)));
                var to=Vector2.Lerp(from,at,share);
                var heading=Rotate(Facing,bend*share);
                bool held=Driver.Crowded;
                // A wall that pushes him aside as fast as he backs up and comes round holds him just as well.
                float swing=Driver.HalfLength*Mathf.Abs(bend)*Mathf.Deg2Rad, go=left+swing;
                if (held || !nav.WreckStep(Driver,from,Facing,ref to,heading) ||
                    left>.02f && (at-to).magnitude+swing*(1-share)>go*(1-.5f*share)+.0005f)
                {
                    // Whoever is on his feet steps clear. One who has fallen there has closed that bit of the way back.
                    if ((held ? Driver.HeldBy : Driver.Caught(new Routes.Swing(to,heading),true)) is not { Mobile:true }) --trackCount;
                    Velocity=Vector2.zero;
                    retracing=false;
                    turn.End();
                    turnRetry=tick+20;
                    return false;
                }
                if (!Tracked) wheels.Follow(Axles,back,bend,left);
                Position=to;
                Facing=heading;
                trackEnd=(to,heading);
                // Easing off a wall on the way costs no headway.
                Velocity=left>.001f ? (at-from)*(current/left) : Vector2.zero;
                Turn*=.79f;
                if (current>.05f) Progressed();
                retraced+=left*share;
                if (share<1) return false;
            }
            --trackCount;
            trackStroke=0;
            if (Turning ? trackCount>retreat : retraced<1.2f && trackCount!=0) return false;
            retraced=0;
            return true;
        }

        internal bool AboutToTurn(int tick) => Walking && !Turning && Unbound && tick>=turnRetry && (boxed || wheels.Reversing || Velocity.sqrMagnitude<.25f) &&
            (boxed ? !reversePoint.HasValue :
                !Tracked && (wheels.Boxed || LeadsBack && !Rearward));

        // Facing away from the road, or boxed in beside it: turn first, then set
        // off. False leaves this leg to the ordinary motor.
        bool TurnToRoad(Routes nav,Vector2 next,float speed,float braking,int tick)
        {
            // Something solid stands on the way to the place he was backing to. From here on he looks for a way of his own.
            if (Driver is { YieldingTo:null, ReverseStop:not null } && wheels.Boxed) Driver.ReverseStop=null;
            if (Driver==null || !Unbound)
            {
                EndTurn();
                retracing=false;
                return false;
            }
            if (retracing && !turn.Thinking && !Retrace(nav,braking,tick)) return true;
            if (retracing && Turning)
            {
                retracing=false;
                rolled=0;
                wheels.BeginTurn();
            }
            float current=Velocity.magnitude;
            if (turn.Held(Driver)) { EndTurn(); boxed=true; }
            if (!Turning)
            {
                if (turn.Thinking && !nav.Spare) { Velocity=Vector2.zero; return true; }
                // Behind somebody who will drive on he waits. Up against one who has parked he turns away.
                bool waits=Headway<=0 && !Driver.Crowded && !(boxed && Driver.Behind is { Parked:true });
                if (!nav.Spare || !retracing && (waits || !AboutToTurn(tick))) return retracing;
                float road=Remaining();
                bool noWay=turn.NoWay(road);
                if (!retracing && noWay)
                {
                    NoRoom(nav,road,tick);
                    return true;
                }
                rolled=0;
                boxed|=wheels.Boxed;
                bool rolling=current>.5f;
                int lead=turn.Plan(nav,Driver,boxed,rolling,road);
                if (turn.Thinking) { Velocity=Vector2.zero; return true; }
                // On the move he only glances round, and does so again a second later.
                if (rolling && lead<0) { turnRetry=tick+20; return retracing; }
                // The next try counts on people stepping clear.
                if (turn.Hemmed) return retracing;
                // Where only walls refused him, or his hull doesn't fit through the road whoever steps clear, the answer stays the same.
                bool elsewhere=boxed && turn.Choice && (turn.Walled || lead<0 && !nav.Turns.Drives(nav,Driver,Position,steps,cursor));
                if (elsewhere || !retracing && (lead<0 || Turning)) turn.Failed(elsewhere);
                if (lead<0)
                {
                    turnRetry=tick+(elsewhere ? 1 : 60);
                    retracing=!elsewhere && trackCount!=0 && (Tracked || retracing || Driver.Still>=100);
                    return retracing;
                }
                cursor=lead;
                tailCursor=-1;
                retreat=turn.From;
                retracing=Turning && retreat<trackCount;
                if (retracing) { Velocity=Vector2.zero; return true; }
                wheels.BeginTurn();
                if (!Turning) { boxed=false; return false; }
            }
            if (Tracked) return TrackStroke(nav,turn.Now,speed,braking,tick);
            var from=Position;
            var result=turn.Roll(nav,this,ref current,speed,braking,out float yaw);
            Turn=Mathf.Lerp(Turn,yaw/(Mathf.Lerp(56,26,current/8)*Skirmish.Step),.3f);
            Velocity=(Position-from)/Skirmish.Step;
            if (current>.05f) Progressed();
            if (result==WheelSteer.Result.Blocked) turnRetry=tick+(turn.Walled ? 1 : 20);
            else if (!Turning) boxed=false;
            return true;
        }

        // Half a minute at a loaded squad's marching pace.
        const float ShortWalk=60;

        // The hull doesn't get on from here. There may be another road. If not, or with less than his own length to go, his road
        // ends here.
        void NoRoom(Routes nav,float road,int tick)
        {
            bool there=road<2*Driver.HalfLength;
            if (!there && turn.Choice)
            {
                PassVehicle(nav,Position+Facing*Driver.HalfLength,Facing,tick,tight:true);
                // He has only just found one, or the others have used up the time for planning.
                if (detourTried!=tick) { turnRetry=tick+5; return; }
            }
            turn.Afresh();
            if (!there && (detourTried==tick && detourFound || Driver.DriveOver())) return;
            // People move on sooner or later.
            if (!there && Driver.Crowded) { TryLater(tick); return; }
            EndTrip(nav,"no room for this vehicle",tick);
        }

        // One ending for every drive that gets no farther: on to the nearest place to the ordered one that he can see and that is
        // free, and from there again. Where there is none he has come as near as anybody can, and stays. Still far off he keeps his
        // order and tries again later.
        void EndTrip(Routes nav,string why,int tick)
        {
            // On the way into cover or to a firing place he stops where he is, and then goes on with his order from there.
            if (Team.Accepted.Kind!=Intent.Move || Team.Leader!=this || OnLocalStep || Team.PausedFor!=OrderPause.None)
            {
                StopShort(why,tick);
                return;
            }
            if (turn.EndsAt(Position,Driver.HalfLength))
            {
                bypass ??= new(12);
                bypass.Clear();
                bypass.Add(Asked);
                var place=nav.Fit(Driver.Half,Axles,Position,Facing,bypass,Asked,Team.ArrivalOrder==LastOrder ? Team.Heading : default,
                    out var arrival,unit:Team,inView:Driver);
                if (place!=Position)
                {
                    EndTurn();
                    steps.Clear();
                    steps.Add(place);
                    cursor=0;
                    tailCursor=-1;
                    detourFound=false;
                    destination=Goal=Team.Destination=place;
                    if (Team.ArrivalOrder!=LastOrder) Team.Heading=arrival;
                    turn.Afresh();
                    Progressed();
                    return;
                }
            }
            if (!Skirmish.NearPlace(Asked,Position))
            {
                ReportShort(why,tick);
                TryLater(tick);
                return;
            }
            StopHere();
            destination=Goal=Team.Destination=Position;
            Short=!AtAsked;
            ReportShort(why,tick);
            if (Team.ArrivalOrder==LastOrder) face=Team.Heading;
        }

        // One tick of a planned turn on tracks: straight on, straight back, or round on the spot.
        float rolled;
        bool TrackStroke(Routes nav,TurnStroke stroke,float speed,float braking,int tick)
        {
            float left=stroke.Length-rolled, near;
            bool blocked;
            var from=Position;
            if (stroke.Lock!=0)
            {
                // Somebody at his nose keeps him from driving on, not from coming round.
                float want=TrackTurn(left*stroke.Lock,Headway<=0 && Driver.HeldBy==null ? 0 : Team.Vehicle.PivotRate);
                float turned=ComeRound(nav,want,out bool stuck);
                blocked=stuck || turned==0 && want!=0 && Driver.Still>=100;
                Velocity=Vector2.zero;
                Turn=turned/(Team.Vehicle.PivotRate*Skirmish.Step);
                rolled+=turned*stroke.Lock;
                if (Mathf.Abs(turned)>.1f) Progressed();
                near=.5f;
            }
            else
            {
                // Nothing stops him where the turn ends in his way.
                bool on=turn.Last && !stroke.Back;
                float current=Mathf.Abs(Vector2.Dot(Velocity,Facing));
                float limit=Routes.StopSpeed(on ? float.MaxValue : left,braking,stroke.Back ? Team.Vehicle.ReverseSpeed : speed)*Headway;
                current=Driver.CheckSpeed(current,RoadUser.ChangeSpeed(current,limit,Team.Vehicle.Pull(GroundLoad,current),Headway<.6f ? VehicleLibrary.EmergencyBrake : braking),braking);
                float travel=Mathf.Min(left,current*Skirmish.Step);
                var to=from+Facing*(stroke.Back ? -travel : travel);
                blocked=!nav.WreckStep(Driver,from,Facing,ref to,Facing);
                if (!blocked) { Position=to; rolled+=travel; }
                Velocity=(Position-from)/Skirmish.Step;
                Turn*=.79f;
                if (!blocked && current>.05f) Progressed();
                near=.04f;
            }
            if (blocked)
            {
                Turn=0;
                turn.Stopped(nav,Driver,rolled);
                EndTurn();
                turnRetry=tick+(turn.Walled ? 1 : 20);
            }
            else if (rolled>=stroke.Length-near)
            {
                rolled=0;
                turn.Next();
                boxed=Turning;
            }
            return true;
        }

        internal bool Docking => steps.Count!=0 && Team.Supply is { BaySite:not null, Bay:Vector2 bay } && steps[steps.Count-1]==bay;
        bool CorrectingBayTurn => wheels.BackingForTurn && Velocity!=Vector2.zero && Docking;
        Vector2? reversePoint;
        internal bool Backing => Driving ? InReverseGear : wheels.Reversing || Tracked && (retracing ? TracksBehind : Turning && turn.Now.Back) ||
            reversePoint.HasValue && Walking && steps[cursor]==reversePoint || Tracked && Rearward && !Turning && !retracing ||
            Climbing && Vector2.Dot(WallLink.To-WallLink.From,Facing)<0;
        internal bool Aligning => Team.Stats.Travel==Travel.Wheel && !Walking && !Tracked && face!=Vector2.zero;
        internal VehicleSpec Hull => Team.Vehicle;
        internal AxleLayout Axles => Team.Vehicle.Axles;
        float TurnRadius => Tracked ? VehicleLibrary.TrackDetourRadius : Axles.Radius;
        internal bool Tracked => Team.Vehicle?.Tracked==true;
        internal float GroundLoad
        {
            get
            {
                if (Team.Vehicle==null || !Team.Vehicle.Ride.Kerb) return 0;
                int riders=0;
                if (Bench!=null)
                    foreach (var p in Bench) if (p is { Aboard:true }) ++riders;
                return Laws.LoadTonnes(Team.Reserve,riders);
            }
        }

        internal float Payload => Team.Role==Role.Hauler ? Mathf.Clamp01((float)Team.Reserve/Team.Capacity) : 0;

        internal Vector2 BrakePoint(Routes nav)
        {
            if (Team.Stats.Travel!=Travel.Wheel || !Walking || Velocity.sqrMagnitude<.16f) return Position;
            float distance=Mathf.Min(Remaining(),Routes.StoppingDistance(Velocity.magnitude,VehicleLibrary.ServiceBrake));
            for (;distance>.1f;distance-=.25f)
            {
                var end=Position+Facing*(Backing ? -distance : distance);
                if (nav.OpenSegment(Position,end,Travel.Wheel)) return end;
            }
            return Position;
        }

        // On the last leg of an order to a place, with nothing that asks for the exact spot.
        bool Settling => cursor==steps.Count-1 && !Docking && face==Vector2.zero && Duty==Duty.Moving && Driver is { YieldingTo:null, ReverseStop:null };

        // Whoever can't get any nearer over open ground is there. A wall or a wreck in between has to be gone round.
        bool Near(Routes nav,float left) => Settling && left<FinalApproach && Driver.Behind is not { Wreck:true } &&
            nav.OpenSegment(Position,steps[cursor],Travel.Wheel);

        void Arrive(Routes nav)
        {
            bool parks=!Docking && face==Vector2.zero && Duty==Duty.Moving && Driver!=null;
            ++cursor;
            if (Walking) return;
            Velocity=Vector2.zero;
            if (parks) RollOff(nav);
        }

        internal void RunOut(Battlefield map) => Slide(map,Velocity,Hull.Mass(GroundLoad));

        // A wreck slides on locked running gear. The ground limits braking under this load.
        internal void Slide(Battlefield map,Vector2 velocity,float tonnes)
        {
            var soil=Laws.SoilAt(map,Position);
            float grip=Laws.Grip(soil,Hull.ContactAtMass(soil,tonnes).Pressure);
            float brake=Mathf.Min(VehicleLibrary.EmergencyBrake,grip*Shell.Gravity);
            float speed=RoadUser.ChangeSpeed(velocity.magnitude,0,0,brake);
            bool reverse=Vector2.Dot(velocity,Facing)<0;
            float turn=0;
            if (speed>0 && Crew.TrackBroken)
            {
                // An inside track dragging to rest limits yaw to speed divided by half the gauge.
                var plates=Hull.Plates;
                int side=Crew.Drive==HullPart.LeftTrack ? 0 : 1;
                float sign=Mathf.Sign(plates.Fixed[plates.FirstTrack+side].center.z);
                float rate=Mathf.Min(Hull.MovingTurnRate,Mathf.Rad2Deg*speed/Hull.HalfTrack);
                turn=TrackRate(reverse ? -sign*rate : sign*rate);
            }
            var heading=turn==0 ? Facing : Rotate(Facing,turn);
            var along=Health==Condition.Dead && turn==0 ? velocity.normalized : reverse ? -heading : heading;
            var next=Position+along*(speed*Skirmish.Step);
            // The ditch grid blocks the centre. Check the leading edge before it hangs over the cut.
            var nose=next+along*Driver.Half.x;
            var edge=Vector2.Perpendicular(along)*Driver.Half.y;
            var nav=map.Routes;
            if (speed==0 || nav.InTrench(nose) || nav.InTrench(nose+edge) || nav.InTrench(nose-edge) ||
                !nav.WreckStep(Driver,Position,Facing,ref next,heading) ||
                !nav.OpenSegment(Position,next,Travel.Wheel,avoidTrench:true))
            {
                Velocity=default;
                Turn=0;
                return;
            }
            Velocity=along*speed;
            Facing=heading;
            Turn=Tracked ? turn/(Hull.PivotRate*Skirmish.Step) : 0;
            Position=destination=Goal=Team.Destination=next;
        }

        // The centre line may clear the bend while the nose is still swinging through it.
        // Sweep the rolling hull to its stopping point, releasing the brake as the corner opens.
        void BrakeForCorner(Routes nav,float current,float brake)
        {
            float look=Routes.StoppingDistance(current,brake)+current*Skirmish.Step;
            var half=Driver.Half;
            float curve=Tracked ? Turn*Hull.PivotRate*Mathf.Deg2Rad/current : Driver.Curve;
            var at=Position;
            var facing=Facing;
            for (float left=look;left>0;)
            {
                float length=Mathf.Min(left,half.y);
                var to=WheelSteer.Arc(Tracked ? default : Axles,at,facing,length,curve,out var heading,out _);
                if (nav.SweepsWall(at,facing,to,heading,half,Tracked))
                {
                    if (Driving && left==look) return;
                    Driver.BrakeForObstacle(look-left);
                    // At the last braking step plan a turn instead of inching into the same wall.
                    if (current<=VehicleLibrary.EmergencyBrake*Skirmish.Step) boxed=true;
                    return;
                }
                at=to;
                facing=heading;
                left-=length;
            }
        }

        // He drives backwards up to this point of his road.
        Vector2? rearward;
        int weighGear;
        bool Rearward => rearward is Vector2 end && Walking && steps.IndexOf(end,cursor)>=0;

        // With the road behind him: where does he come round, here, on the way or not at all? Every second of backing, turning and
        // driving on counts for as much as the reported weapons that see him then make it cost, by the side of the hull he shows
        // them (KnownFire.Pace). Where none does, it is the time alone.
        void ChooseEnd(int tick)
        {
            if (tick<weighGear) return;
            // A new road clears weighGear, even if he was still turning on the old one.
            bool comingRound=weighGear!=0 && (Turning || Tracked && Turn!=0);
            weighGear=tick+Production.TicksPerSecond;
            if (boxed || Driver.Still>=100) { rearward=null; weighGear+=Laws.OpeningSeconds*Production.TicksPerSecond; return; }
            var toward=(RoadUser.LaneTarget(Position,steps,cursor)-Position).normalized;
            bool backing=Rearward;
            if (Docking || !backing && Vector2.Dot(toward,Facing)>=0) return;
            if (Team.RunOrder==LastOrder && !OnLocalStep) { rearward=steps[^1]; return; }
            var hull=Team.Vehicle;
            var fire=Fears(destination,road:true,wary:hull.Armored);
            // A driver on wheels backs away from an enemy who sees him or fires at him, not in peace.
            if (!Tracked && !backing && !UnderFire(tick) && Cost(Position,Facing)<=1) return;
            float ahead=Cost(Position,-toward), behind=Cost(Position,toward);
            // Finish the chosen manoeuvre unless it shows a reported gun the more vulnerable end.
            if (backing ? ahead<=behind : comingRound && behind<=ahead) return;
            // What it costs him more to have backed so far than to have driven it.
            float more=Round(Position,-Facing,toward), least=Round(Position,Facing,toward);
            int leg=-1;
            Vector2 at=Position, axis=toward, stop=default;
            for (int i=cursor;i<steps.Count && (fire!=null || more<least);i++)
            {
                float left=(steps[i]-at).magnitude;
                if (left>0) axis=(steps[i]-at)/left;
                while (left>0)
                {
                    float piece=Mathf.Min(Driver.HalfLength,left);
                    var middle=at+axis*(piece*.5f);
                    left-=piece;
                    at=left>0 ? at+axis*piece : steps[i];
                    more+=piece*(Cost(middle,-axis)/ReverseSpeed-Cost(middle,axis)/hull.OffRoadSpeed);
                    // His nose is the last to get out of sight.
                    float there=more+Mathf.Max(Round(at,-axis,axis),Round(at-axis*Driver.HalfLength,-axis,axis));
                    if (there<least) (least,leg,stop)=(there,i,at);
                }
            }
            Vector2 bearing=OnLocalStep ? Facing : Team.ArrivalOrder==LastOrder ? Team.Heading : default;
            if (bearing!=default) { more+=Round(at,-axis,bearing); least+=Round(at,axis,bearing); }
            if (more<least) BackTo((steps.Count-1,steps[^1]));
            else if (leg<0) rearward=null;
            else BackTo((leg,stop));

            void BackTo((int leg,Vector2 at) end)
            {
                if (end.at!=steps[end.leg])
                {
                    steps.Insert(end.leg,end.at);
                    Rerouted();
                }
                rearward=end.at;
                // On wheels he may be half-way round already.
                if (!Tracked && Turning) EndTurn();
            }

            float Cost(Vector2 place,Vector2 front) => fire==null ? 1 : fire.Pace((int)place.x,(int)place.y,front.x,front.y)*.01f;

            float Round(Vector2 place,Vector2 from,Vector2 to)
            {
                var half=from+to;
                if (half.sqrMagnitude<.01f) half=Vector2.Perpendicular(from);
                return TurnSeconds(BattleMath.Angle(from,to),place,from)*Cost(place,half);
            }
        }

        // Keep the next waypoint until a swept shortcut is actually clear.
        float DriverSpeed(float speed) => Crew.DriverHurt ? speed*.55f : speed;

        void Drive(Battlefield map,Vector2 next,float distance,float speed,int tick)
        {
            var nav = map.Routes;
            // Tracks slip a little to the side beside a wall. That is no headway.
            float current = Tracked ? Mathf.Abs(Vector2.Dot(Velocity,Facing)) : Velocity.magnitude;
            const float braking=VehicleLibrary.ServiceBrake;
            // The traffic snapshot has now checked the rear lane. Back
            // straight off a blocked pivot before turning onto the detour.
            if (reversePoint.HasValue)
            {
                if (next==reversePoint && Vector2.Dot(next-Position,Facing)<0)
                {
                    if (Driver.Target!=next) { Velocity=Vector2.zero; return; }
                    float remaining=Vector2.Dot(Position-next,Facing);
                    float backPace=Headway==0 ? 0 : map.CrossingSpeed(Position,-Facing,Headway,true);
                    float limitBack=Routes.StopSpeed(remaining,braking,Team.Vehicle.ReverseSpeed*backPace);
                    float reverseSpeed=RoadUser.ChangeSpeed(current,limitBack,Team.Vehicle.Pull(GroundLoad,current),braking);
                    float reverse=Headway>0 ? Mathf.Min(remaining,reverseSpeed*Skirmish.Step) : 0;
                    var back=Position-Facing*reverse;
                    if (nav.OpenSegment(Position,back,Travel.Wheel) && nav.WreckStep(Driver,Position,Facing,ref back,Facing))
                    {
                        Velocity=(back-Position)/Skirmish.Step;
                        Position=back;
                        Turn*=.79f;
                        if (remaining-reverse<.04f) { ++cursor; reversePoint=null; Velocity=Vector2.zero; }
                        return;
                    }
                }
                if (next==reversePoint)
                {
                    ++cursor;
                    reversePoint=null;
                    Velocity=Vector2.zero;
                    return;
                }
                reversePoint=null;
            }
            bool tracked=Tracked;
            // At a usable stop nobody turns round for the last metre, neither for a blocked nose nor for a place beside or behind him.
            if (!Turning && (tracked || !Backing) && current<=.5f &&
                (boxed || (tracked ? Vector2.Dot(Rearward ? -Facing : Facing,next-Position)<distance*.7f :
                    WheelSteer.OffLock(Position,Facing,next,Axles))) && Near(nav,distance))
            {
                Arrive(nav);
                return;
            }
            if (Walking && Driver!=null && Unbound)
            {
                ChooseEnd(tick);
                next=steps[cursor];
            }
            if (TurnToRoad(nav,next,speed,braking,tick)) return;
            // Retire a clear bend when the driver looks past it, so braking does not pull his aim back to it.
            float ahead=tracked ? Mathf.Clamp(current*1.15f,3.6f,6.5f) : Axles.Radius;
            if (!tracked && wheels.Rolling && !Rearward)
                ahead=Mathf.Max(ahead,LookDistance(current));
            CutAcross(nav,current,ahead,braking,CorrectingBayTurn);
            next=steps[cursor];
            distance=(next-Position).magnitude;
            bool final=cursor==steps.Count-1, docking=Docking;
            // Nobody shuffles to and fro for the last few metres. A truck rolling up
            // beside its spot stops there, unless a bay or a bearing asks for the exact place.
            bool settling=Settling;
            if (settling && !tracked && !Backing && current>.5f && distance<Driver.HalfLength && WheelSteer.OffLock(Position,Facing,next,Axles))
            {
                next=steps[cursor]=BrakePoint(nav);
                tailCursor=-1;
                distance=(next-Position).magnitude;
            }
            if (settling && !Backing && PassDoor(nav,next,distance,Routes.StoppingDistance(current,braking)))
            {
                next=Goal;
                distance=(next-Position).magnitude;
            }
            Roll(map,next,distance,speed,tick,final,docking,settling);
        }

        void Roll(Battlefield map,Vector2 next,float distance,float speed,int tick,bool final=false,bool docking=false,bool settling=false)
        {
            var nav=map.Routes;
            bool tracked=Tracked;
            const float braking=VehicleLibrary.ServiceBrake;
            float current=tracked && !Driving ? Mathf.Abs(Vector2.Dot(Velocity,Facing)) : Velocity.magnitude;
            // Tracks change direction only from a stand.
            float gear=(Driving ? Controls.y<0 : tracked && Rearward) ? -1 : 1;
            bool shift=tracked && Shifting(gear);
            if (shift) gear=-gear;
            var axis=Facing*gear;
            // Once a tracked hull is astride its stop, unwind the two tracks
            // together instead of pivoting to chase the last centimetres.
            bool settle=tracked && final && !docking && Duty==Duty.Moving && distance<(settling ? FinalApproach : .6f) &&
                Driver is { YieldingTo:null, ReverseStop:null } &&
                Vector2.Dot(axis,next-Position)<distance*(distance<.3f ? .99f : .7f);
            if (!Driving && (settle ? Turn==0 && current<.1f : distance<.045f) && nav.OpenSegment(Position,next,Travel.Wheel))
            {
                Arrive(nav);
                return;
            }
            // Headway caps a driver at zero in a stopped queue.
            // They can still turn or change gear without checking every bend.
            float pace=Headway==0 ? 1 : map.CrossingSpeed(Position,Backing ? -Facing : Facing,1,tracked);
            speed=(gear<0 ? Mathf.Min(speed,Team.Vehicle.ReverseSpeed) : speed)*pace;
            float limit=Headway<=0 ? 0 : nav.RoadSpeed(steps,cursor,Position,speed,braking,tracked?Routes.TrackGrip:2.7f,
                new Laws.GroundPace(Hull,GroundLoad),docking && cursor+2==steps.Count,distance,Driving ? next : null);
            if (Driver!=null && !Backing && current>braking*Skirmish.Step && limit>0)
                BrakeForCorner(nav,current,braking);
            if (!tracked)
            {
                var from=Position;
                float rateScale=Mathf.Lerp(56,26,current/8);
                if (Driving)
                {
                    // W/S choose a gear, A/D a steering lock. Use the driver's ordinary turn stroke.
                    var stroke=new TurnStroke(distance,-(int)Controls.x,Controls.y==0 ? wheels.Reversing : Controls.y<0);
                    wheels.Stroke(nav,Driver,ref Position,ref Facing,ref current,stroke,null,distance,Axles,
                        Controls.y==0 ? 0 : limit,Headway,braking,out float angle);
                    Turn=current==0 ? 0 : Mathf.Lerp(Turn,angle/(rateScale*Skirmish.Step),.3f);
                    Velocity=(Position-from)/Skirmish.Step;
                    return;
                }
                var eye=wheels.Rolling && !Rearward ? LookAhead(nav,current) : next;
                if (eye!=next && WheelSteer.OffLock(Position,Facing,eye,Axles)) eye=next;
                var result=wheels.Step(nav,Driver,ref Position,ref Facing,ref current,eye,final,Driver?.YieldingTo!=null,
                    Axles,Mathf.Min(limit,speed*Headway),Headway*pace,braking,out float yaw,bayRoute:docking,near:Near(nav,distance),rear:Rearward,digs:Duty==Duty.Working);
                if (result==WheelSteer.Result.There) { Arrive(nav); return; }
                // Rolling through a three-point turn moves away from the bay
                // on purpose. A stationary truck still uses the stall timer.
                if (wheels.LiningUp && current>0) Progressed();
                Turn=Mathf.Lerp(Turn,yaw/(rateScale*Skirmish.Step),.3f);
                Velocity=(Position-from)/Skirmish.Step;
                if (result==WheelSteer.Result.Held && Driver?.Behind is { Wreck:true } wreck)
                    PassVehicle(nav,wreck.At,wreck.Facing,tick);
                if (result==WheelSteer.Result.Blocked)
                {
                    if (++jammed>4 && nav.Spare) { Replan(map); jammed=0; }
                    return;
                }
                jammed=0;
                if (Position==next) ++cursor;
                return;
            }
            var eyes=settle || Driving ? next : LookAhead(nav,current);
            var aim=eyes-Position;
            float bend=shift ? 0 : BattleMath.Atan2(Vector2.Dot(Vector2.Perpendicular(axis),aim),Vector2.Dot(axis,aim))*Mathf.Rad2Deg;
            if (Driving)
            {
                bend=shift ? 0 : -Controls.x*Hull.PivotRate/SteeringGain;
                if (Controls.y==0) limit=0;
            }
            float steeringLimit=speed*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(6,56,Mathf.Abs(bend))));
            limit=settle || shift ? 0 : Mathf.Min(limit,Mathf.Min(steeringLimit,speed*Headway));
            float decel=Headway<.6f ? VehicleLibrary.EmergencyBrake : braking;
            float nextSpeed=RoadUser.ChangeSpeed(current,limit,Team.Vehicle.Pull(GroundLoad,current),decel);
            current=Driver!=null ? Driver.CheckSpeed(current,nextSpeed,braking) : nextSpeed;
            float rate = Mathf.Lerp(Team.Vehicle.PivotRate,Team.Vehicle.MovingTurnRate,current/Team.Speed);
            // On a shallow bend steer as the tracks roll. Reserve counter-rotation
            // for large changes of direction after braking, and for a hull that can't
            // roll because its next step would leave the lane.
            if ((!Driving || Controls.y!=0) && jammed==0 && Mathf.Abs(bend)<40 && aim.sqrMagnitude>TurnRadius*TurnRadius) rate=Mathf.Min(rate,current*8);
            // Start steering through the braking distance, within the tracks' lateral grip.
            if (Mathf.Abs(bend)>60 && current>.3f)
                rate=Driving ? 0 : Mathf.Min(rate,Routes.TrackGrip*Mathf.Rad2Deg/current);
            float turn=TrackTurn(bend,settle ? 0 : rate);
            float travel=Headway==0 && Driver.HeldBy==null ? 0 : Mathf.Min(distance,current*Skirmish.Step), ran=0;
            Vector2 heading=default, candidate=default;
            float steady=Turn*Team.Vehicle.PivotRate*Skirmish.Step;
            bool clear=Moves(turn,travel);
            // Beside a wall it comes round only as fast as it gets clear of it.
            if (!clear && Mathf.Abs(steady)>.02f && Mathf.Abs(steady)<Mathf.Abs(turn) && steady*turn>0) clear=Moves(steady,travel);
            for (int i=0;i<3 && !clear && Driver.Behind is not { Wreck:true };i++) clear=Moves(turn*.5f,travel);
            // With its nose against one it comes round on the spot.
            if (!clear && Driver.Behind is not { Wreck:true } && Mathf.Abs(bend)>2) clear=Moves(TrackTurn(bend,Team.Vehicle.PivotRate),0);
            if (Driving && !clear) { Velocity=default; Turn=0; return; }
            // Nose to nose with somebody who is driving it comes round to the free side.
            if (!clear && Driver.Behind is { Wreck:false } body)
                clear=Moves(Vector2.Dot(body.Here-Position,Vector2.Perpendicular(Facing))>0 ? -1 : 1,0);
            if (!clear)
            {
                if (Near(nav,distance)) { Arrive(nav); return; }
                Velocity=Vector2.zero;
                if (Driver.Behind is not { } wreck)
                {
                    // Men beside it step clear. Something solid takes a turn.
                    boxed|=Driver.Still>=60 || !Driver.Catches(candidate,heading);
                    return;
                }
                if (!wreck.Wreck && wreck.Moving) return;
                // A rear corner can catch a wreck even with an open route ahead.
                // The sweep includes our starting pose. Only the wreck already touching
                // the tail can be in that sweep. WreckStep checks separation every tick.
                if (wreck.Wreck && Driver.Still>=40 && Driver.Speed<.05f && !Backing &&
                    Vector2.Dot(wreck.At-Position,Facing)<0)
                {
                    var ahead=Position+Facing*(Driver.Half.magnitude+1);
                    if (Driver.CanReverse(nav,Position,ahead,wreck) && nav.WreckClear(Driver,ahead,Facing) &&
                        nav.OpenSegment(ahead,next,Travel.Wheel))
                    {
                        steps.Insert(cursor,ahead);
                        tailCursor=-1;
                        return;
                    }
                }
                // He can't even come round on to the way he found past it: his own corner pushes it aside.
                if (wreck.Wreck && detourFound && Driver.Still>=100) Driver.PushAside(wreck,nav);
                else PassVehicle(nav,wreck.At,wreck.Facing,tick);
                // A close wreck can catch the outer corner even on an
                // otherwise clear path. Do not pivot through it or move
                // backwards until the next traffic pass sees the new leg.
                if (current<.05f && Mathf.Abs(bend)>90 && Vector2.Dot(wreck.At-Position,Facing)>0 &&
                    Walking && !Backing)
                {
                    var back=Position-Facing*Driver.HalfLength;
                    if (Driver.CanReverse(nav,Position,back) && nav.WreckClear(Driver,back,Facing))
                    {
                        reversePoint=back;
                        steps.Insert(cursor,back);
                        tailCursor=-1;
                    }
                }
                return;
            }
            if (Driving || nav.Fits(candidate,next,Driver?.Half.y ?? 0,tracked) || eyes!=next && nav.Fits(candidate,eyes,Driver?.Half.y ?? 0,tracked)) jammed=0;
            else
            {
                bool leg=nav.Fits(Position,next,Driver?.Half.y ?? 0,tracked);
                // Off its line it comes round where it stands and looks for another.
                if (++jammed>4 && nav.Spare && !leg)
                {
                    Replan(map);
                    jammed=0;
                    // Swinging between two roads on one spot gets him onto neither.
                    boxed|=Driver.Still>=60;
                }
                // A leg can graze the corner of closed ground: open from here, closed from every step along it, however well
                // the hull faces its waypoint. Take the step and plan again from there.
                if ((!leg || Mathf.Abs(bend)>1) && !Moves(turn,0)) { Velocity=Vector2.zero; return; }
            }
            // Coming round on the spot a hull slips past a corner. Where walls push it further aside there is no room for that here,
            // and it ends up wedged. While he can still roll clear he works out a turn.
            float push=(candidate-Position).magnitude-ran;
            slipped=Mathf.Max(0,slipped+push-ran);
            if (slipped>Slip && !boxed)
            {
                boxed=true;
                slipped=0;
                Velocity=Vector2.zero;
                return;
            }
            Facing=heading;
            Turn=turn/(Team.Vehicle.PivotRate*Skirmish.Step);
            // Slipping along a wall while it comes round is no speed.
            Velocity = ran==0 ? Vector2.zero : (candidate-Position)/Skirmish.Step;
            Position = candidate;
            if (Driving) return;
            // Coming round on the spot is no failed attempt to get on.
            if (travel==0 && Mathf.Abs(turn)>.1f) --Stall;
            if (Position==next) ++cursor;

            bool Moves(float by,float roll)
            {
                turn=by;
                ran=roll;
                heading=Rotate(Facing,turn);
                candidate=Position+heading*(roll*gear);
                return Driver?.ClearStroke(nav,ref candidate,ref heading,ref turn)!=false && nav.WreckStep(Driver,Position,Facing,ref candidate,heading);
            }
        }

        // Differential steering builds over half a second. Begin releasing
        // the brakes early enough to coast onto the next bearing.
        const float SteeringGain=3.8f;
        float TrackTurn(float bend,float limit) => TrackRate(Mathf.Clamp(bend*SteeringGain,-limit,limit));

        float TrackRate(float want)
        {
            float pivot=Team.Vehicle.PivotRate;
            float accel=2*Team.Vehicle.MovingTurnRate;
            return Mathf.MoveTowards(Turn*pivot,want,accel*Skirmish.Step)*Skirmish.Step;
        }
    }
}
