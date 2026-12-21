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

    // A presentation sample for a friendly or directly visible actor. It carries no
    // observations, target positions, order state, contact identities or route data.
    // ActionFacing is a unit heading only during a visible gesture.
    public readonly struct Motion
    {
        public readonly Vector2 Position, Facing;
        internal readonly Vector2 DisplayFacing;
        internal readonly float WatchSeconds, Rack, Payload;
        internal readonly Vector2 ActionFacing;
        internal readonly Vector2 TurretFacing;
        internal readonly float GunSlope;
        internal readonly int ActionUntil;
        internal readonly bool Aiming;
        internal readonly float Wear;
        internal readonly int DamageTick;
        internal readonly bool Loaded, Transferring, BusDeployed;
        internal readonly int InjuryTick;
        internal readonly bool HeadImpact, InjuryIndoors;
        public readonly LostLimb LimbLoss;
        internal readonly Vector2 ImpactDirection;
        internal readonly BlastImpulse Blast;
        internal readonly Weapon ImpactWeapon;
        internal readonly bool Digging, BuildingWork, HandWork, Helping, Shouldered, BeingDragged;
        internal readonly Vector2? BucketOffset;
        public readonly float Speed, Turn, Effort, Lift;
        public readonly Duty Pose;
        public readonly Condition Health;
        internal readonly Disposition Temper;
        internal readonly PersonalKit Kit;
        public readonly bool Alert, Low;
        public readonly Stance Stance;
        internal readonly float SmokeSeconds, FlinchAge;
        public readonly bool Firing, Throwing, Diving, Dragging, Dead, Recovered, Indoors;
        public readonly int Building, Post;
        public readonly float Storey;
        public readonly bool Ducked, Exposed, QuietSteps;
        internal readonly Vigil Vigil;
        internal readonly bool CrossingDoor, Aboard;

        internal Motion(Person actor, float fraction, int tick, bool forView=false,bool hidden=false)
        {
            Alert = actor.Seen.HasValue && tick-actor.Seen.Value.At < 40;
            Low = actor.Inside && actor.Building != null && (actor.Building.Model == "Bunker" || actor.Building.Model == "MGNest");
            Position = Vector2.LerpUnclamped(actor.Previous,actor.Position,fraction);
            Facing = actor.PreviousFacing.sqrMagnitude>.5f && Vector2.Dot(actor.PreviousFacing,actor.Facing)>0
                ? Vector2.Lerp(actor.PreviousFacing,actor.Facing,fraction).normalized : actor.Facing;
            TurretFacing = actor.TurretFacing==Vector2.zero ? Facing :
                Vector2.Lerp(actor.PreviousTurret,actor.TurretFacing,fraction).normalized;
            GunSlope=actor.GunSlope;
            Speed = Vector2.Distance(actor.Previous,actor.Position)/Skirmish.Step;
            QuietSteps=Speed>0 && actor.Sneaking(tick);
            Effort = actor.Fatigue;
            Temper = actor.Temper;
            Kit=actor.Kit;
            Turn = actor.Turn;
            Rack=actor.Rack;
            Pose = actor.Duty;
            BusDeployed=actor.BusDeployed;
            BucketOffset=Pose==Duty.Working && actor.Team.Role==Role.Mole &&
                actor.Team.Work is { Type:Works.Trench } trench ? trench.Along(trench.Metres)-Position : null;
            Health = actor.Health;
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
            Payload=Dead ? 0 : actor.Payload;
            Loaded=Payload>0;
            Transferring=tick<actor.Team.TransferUntil && !Dead && !actor.Walking;
            bool human=actor.Team.Stats.Human;
            DamageTick = human ? -1 : actor.DamageTick;
            Wear = human ? 0 : Dead ? 1 : Mathf.Clamp01((float)actor.Injuries/Profile.Durability(actor.Team.Role));
            Recovered=hidden || actor.Recovered || actor.WreckExpired(tick);
            Aboard=actor.Aboard;
            Indoors=actor.Inside;
            CrossingDoor=actor.CrossingDoor;
            bool mobile = actor.Mobile;
            FlinchAge=mobile && human ? (tick-actor.FlinchTick+fraction)*Skirmish.Step : -1;
            Diving = mobile && tick < actor.DiveUntil;
            Blast = Diving || Dead || Health==Condition.Unable ? actor.Blast : default;
            bool armed=mobile && !Diving && (!Indoors || actor.AtPost);
            Throwing = actor.ThrowingAt(tick);
            Firing = armed && !Throwing && tick < actor.FireUntil && (!forView || actor.FireUntil!=actor.EjectedFireUntil);
            // Keep the knee planted through the first turn out of the gesture.
            // A longer crawl, dive or explicit order still takes its own pose.
            if (mobile && Stance==Stance.Prone && Pose==Duty.SeekingShelter && !Diving &&
                actor.Team.OrderedStance==null && actor.Launcher && actor.FireUntil>0 &&
                (tick-actor.FireUntil)*Skirmish.Step<.9f) Stance=Stance.Crouch;
            // A sustained sighting needn't hold everyone at full height.
            // Settle between actions after a nearby impact, leaving enough
            // time for the animated rise. Preserve explicit stance orders.
            bool brace=Stance==Stance.Crouch && actor.Sheltered && actor.Team.OrderedStance==null &&
                (tick-actor.LastImpact+fraction)*Skirmish.Step<1.5f+(actor.Key&3)*.23f && actor.NextRound-tick>8;
            // A pinned rifleman stays tucked even after the initial flinch has
            // passed. Otherwise the idle prone lookout starts scanning again.
            Ducked=actor.Ducked || mobile && human && !Indoors && !actor.Walking &&
                !Firing && !Diving && !Throwing && (brace || Stance==Stance.Prone && actor.Pinned);
            if (mobile && human && actor.StartleTick>actor.FlinchTick)
                FlinchAge=(tick-actor.StartleTick+fraction)*Skirmish.Step;
            // A sighting starts the turn before the action. No target, future
            // event time or continuously tracked position crosses into the view.
            Aiming=Firing || !Diving && !Throwing && tick<actor.LookUntil &&
                actor.CanShoot && !Ducked && !actor.Pinned && (!human || Speed<.22f);
            ActionUntil = Throwing ? actor.ThrowUntil : Firing ? actor.FireUntil : Aiming ? actor.LookUntil : 0;
            // Keep tracking through recoil, but preserve the last shot gesture
            // when the contact disappears. Throws stay committed to their arc.
            ActionFacing = Throwing ? actor.ShotFacing :
                Aiming && tick<actor.LookUntil && actor.Target!=null ? actor.LookFacing :
                Firing ? actor.ShotFacing : Vector2.zero;
            // A marching guard glances over a shoulder. Once stopped, the
            // body itself turns to cover the assigned ground.
            DisplayFacing=Facing;
            WatchSeconds=0;
            var team=actor.Team;
            if (human && team.RearWatch==actor && !Alert && !Ducked && !Diving &&
                ActionUntil==0 && actor.FreeToWatch(tick))
                WatchSeconds=(tick-team.WatchStart+fraction)*Skirmish.Step;
            Helping=actor.Helping;
            Dragging = actor.Dragging && Pose == Duty.Carrying;
            // Only the gesture, never the helper, job or its location.
            bool transported=Pose==Duty.Evacuated && actor.Helper?.Duty==Duty.Carrying;
            BeingDragged=transported && actor.Helper.Dragging;
            Shouldered=transported && !BeingDragged;
            var work=human && Pose==Duty.Working ? actor.Team.Work : null;
            Digging=work?.Type==Works.Trench;
            BuildingWork=work!=null && !Digging;
            HandWork=work?.Type is Works.Sandbags or Works.Wire;
            Lift = actor.Inside && actor.Building != null ? actor.Building.Floor : 0;
            Building = Indoors ? actor.Building.Id : -1;
            Post = actor.AtPost && actor.Building != null ? actor.Post : -1;
            Storey = Indoors ? actor.Lift : 0;
            // A quiet trench keeps a shared watch and stands to on an alarm.
            Vigil=mobile && human ? actor.Vigil : Vigil.None;
            bool lookout=Vigil>=Vigil.Watching && !Ducked && actor.AtParapet(tick);
            if (lookout && ActionUntil==0 && actor.Outlook!=Vector2.zero &&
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

        // Scheduled deliveries and forward routes use the same visual driver as
        // a player-owned hauler, without inventing an actor, order or observation.
        internal Motion(Vector2 position,Vector2 facing,float speed,Freight state,bool loaded,int damageTick=-1,bool idle=false,float rack=0,float payload=1)
        {
            this=default;
            Position=position;
            Facing=DisplayFacing=facing;
            Speed=idle ? 0 : speed;
            Rack=rack;
            Dead=state==Freight.Wrecked;
            Health=Dead ? Condition.Dead : Condition.Fit;
            Wear=Dead ? 1 : 0;
            DamageTick=damageTick;
            InjuryTick=Building=Post=-1;
            Loaded=loaded && !Dead;
            Payload=Dead ? 0 : payload;
            // Loading also represents a truck waiting at a pad for a job.
            Transferring=!idle && (state is Freight.Loading or Freight.Unloading);
            Pose=idle ? Duty.Waiting : Transferring ? Duty.Working :
                state is Freight.Outbound or Freight.Homebound ? Duty.Moving : Duty.Waiting;
        }
    }

    // A shared snapshot for both kinds of driver. Decisions use the intended
    // leg, which can differ from the hull heading while backing up.
    internal sealed partial class RoadUser
    {
        internal Vector2 At, Forward, Facing, Target;
        internal bool Moving;
        internal readonly Role Chassis;
        internal bool Wreck => vehicle!=null ? !vehicle.Mobile : truck.Wrecked;
        Battlefield map;
        internal float? TruckLoad => truck!=null ? truck.Payload :
            vehicle.Team.Role==Role.Hauler ? vehicle.Payload : (float?)null;
        internal Vector2? DeliveryBay => vehicle?.Team.Supply is { BaySite:not null } line ? line.Bay : truck?.Bay;
        bool Backing => Moving && (vehicle?.Backing ?? truck.Backing);
        internal Vector2 TravelAxis => Backing ? -Facing : Facing;
        internal float Pace, Speed;
        float crossingLimit=float.PositiveInfinity;
        internal RoadUser YieldingTo;
        internal const int MeetingRange=25;
        internal int PairHead, TrafficIndex;
        const int QueuedTicks=60;
        RoadUser failedYield,justPassed;
        Vector2 shoulder, lane, turn;
        int retry, yieldUntil, passAfter, divergingSince, askedAt=-1000;
        internal bool Waiting;
        internal bool WaitingForBank;
        internal Vector2? ReverseStop;
        bool streetYield;
        internal int Still;
        // What stopped this driver last tick, for the checks: someone in the
        // lane ahead, or the road user it is braking behind.
        internal Person HeldBy;
        int obstructedAt=-1;
        Person laneBody;
        internal Person OtherBody { get; private set; }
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
                laneBody=OtherBody=null;
            }
            if (!body.Mobile && body!=laneBody)
            {
                OtherBody=laneBody;
                laneBody=body;
            }
            return tick-obstructedAt>=20*Production.TicksPerSecond;
        }
        internal RoadUser Behind;
        internal string Name => vehicle != null ? $"{vehicle.ReportName} ({vehicle.Team.Role})" : "supply truck";
        Vector2 anchor;
        readonly Person vehicle;
        readonly SupplyRun truck;
        internal Vector2 CurrentPosition => vehicle?.Position ?? truck.Position;

        internal RoadUser(Person person,SupplyRun run)
        {
            vehicle=person;
            truck=run;
            Side=person?.Team.Side ?? 0;
            PersistentId=person?.Key ?? -1;
            Chassis=person?.Team.Role switch
            {
                Role.Branik or Role.Katyusha or Role.Sokol or null=>Role.Hauler, Role.Badger=>Role.IFV, _=>person.Team.Role
            };
            Half=Routes.WreckSize(Chassis);
        }

        internal int Side;
        internal readonly Vector2 Half;
        internal float HalfLength => Half.x;
        internal float BrakingWidth => Mathf.Max(1.55f,Half.y+.1f);
        // Generic lane allowance when the approaching chassis is unknown.
        internal const float HalfWidth=1.45f;
        internal bool Parked => !Moving || Still>=QueuedTicks;

        // Clearance runs before the driver picks a stroke. Cover one step
        // at road speed, including a launch from rest.
        internal float TruckTravelBound => Skirmish.Step*Mathf.Max(Speed,
            Profile.Roster[(int)Role.Hauler].Speed*(vehicle?.PersonalPace ?? 1));

        internal bool CanSweepBody(float along,float side,Vector2 half,float travel)
        {
            var axles=AxleLayout.Truck;
            // The outside corner advances faster than the axle on a bend.
            if (along < -half.x || along > half.x+travel*(1+half.y/axles.Radius)) return false;
            float gap=Mathf.Abs(side)-half.y;
            // A driver already alongside someone must be able to pull away.
            if (gap<=0) return along>0;

            // Measure from the fixed axle in the direction of travel. The
            // cab and tail swing to opposite sides, including in reverse.
            float gear=Backing ? -1 : 1;
            float lever=along+gear*axles.Rear;
            float toward=gear*Mathf.Sign(side)*(vehicle?.Rack ?? truck.Rack);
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
            Routes.Overlap(Chassis,goal,(goal-At).normalized,blocker.Chassis,blocker.At,blocker.Facing);
        float eyeAt;
        internal float EyeAt(Battlefield map)
        {
            if (float.IsNaN(eyeAt))
                eyeAt=vehicle!=null ? vehicle.SightGround(map,At)+vehicle.Team.Stats.Eye :
                    map.PhysicalHeight(At)+Profile.Roster[(int)Role.Hauler].Eye;
            return eyeAt;
        }

        internal bool Contains(float along,float side) =>
            Mathf.Abs(along)<Half.x && Mathf.Abs(side)<Half.y;

        internal bool Contains(Vector2 point)
        {
            var local=point-At;
            return local.sqrMagnitude<25 && Contains(Vector2.Dot(local,Facing),Vector2.Dot(local,Vector2.Perpendicular(Facing)));
        }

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
            // A turning vehicle can catch a walker. Always let them step out.
            if (Contains(x,y)) return false;
            float dx=endX-x, dy=endY-y;
            return Mathf.Abs(x*dy-y*dx)<length*Mathf.Abs(dy)+width*Mathf.Abs(dx);
        }

        // Look through short bends before committing to a narrow lane.
        float LookAhead => vehicle?.Team.Vehicle?.RoadSight ?? Person.NormalSight;
        bool Crosses(RoadUser wreck) => vehicle!=null ? vehicle.Crosses(wreck) : truck.Crosses(wreck);

        internal void WatchRoad(Routes roads,int tick)
        {
            if (!Moving || Waiting || YieldingTo!=null || tick<retry || !roads.DetourSpare) return;
            // Scheduled deliveries reverse down a fixed spur. A cab waiting
            // on our nose cannot take a detour of its own.
            if (Still>=40 && !Backing)
                foreach (var cab in roads.Deliveries)
                {
                    var delta=cab.Position-At;
                    if (!cab.Blocked || delta.sqrMagnitude>100 || Vector2.Dot(delta,Forward)<=0 ||
                        Routes.Gap(Half,Facing,Routes.WreckSize(Role.Hauler),cab.Direction,delta)>.25f) continue;
                    retry=tick+40;
                    if (vehicle!=null) vehicle.PassVehicle(roads,cab.Position,cab.Direction,tick,delivery:true);
                    else truck.PassVehicle(roads,cab.Position,cab.Direction);
                    return;
                }
            RoadUser nearest=null;
            float best=LookAhead*LookAhead;
            foreach (var wreck in roads.Wrecks)
            {
                var delta=wreck.At-At;
                float range=delta.sqrMagnitude;
                if (range<=MeetingRange*MeetingRange || range>best ||
                    Vector2.Dot(delta,Forward)<=0 ||
                    !Crosses(wreck) ||
                    !map.ClearViewAt(At,EyeAt(map),wreck.At,wreck.EyeAt(map))) continue;
                nearest=wreck;
                best=range;
            }
            if (nearest==null) return;
            retry=tick+40;
            if (vehicle!=null) vehicle.PassVehicle(roads,nearest.At,nearest.Facing,tick);
            else truck.PassVehicle(roads,nearest.At,nearest.Facing);
        }

        internal bool AcrossLane(Vector2 from,System.Collections.Generic.List<Vector2> path,int cursor,float left)
        {
            for (int i=cursor;i<path.Count && left>0;i++)
            {
                if (BlocksStep(from,path[i],HalfWidth+.25f)) return true;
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
            if (justPassed!=null && (!moving || (at-justPassed.At).sqrMagnitude>MeetingRange*MeetingRange)) justPassed=null;
            if (obstructedAt>=0 && (at-waitingAt).sqrMagnitude>1)
            {
                obstructedAt=-1;
                laneBody=OtherBody=null;
            }
            // A failed route or a change of gear can drop Moving for one or
            // more ticks. Only actual progress or ending the job clears its age.
            bool pending=moving || (vehicle!=null ? vehicle.Stalled : truck.State is Freight.Blocked or Freight.Outbound or Freight.Homebound);
            if (!pending && OwnsStreet) parkedInStreet=true;
            if (!pending || wreck || (at-anchor).sqrMagnitude>1) { anchor=at; Still=0; failedYield=null; }
            else if (moving) ++Still;
            At=at;
            eyeAt=float.NaN;
            Facing=facing;
            Target=next;
            if (next!=ReverseStop) ReverseStop=null;
            Moving=moving;
            Speed=!moving ? 0 : vehicle!=null ? vehicle.Velocity.magnitude : truck.Speed;
            crossingLimit=float.PositiveInfinity;
            Forward=LaneDirection(next);
            Pace=pace;
            Waiting=false;
            PairHead=0;
            HeldBy=null;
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
            if (vehicle!=null) vehicle.Headway=Pace;
            else truck.Throttle=Pace;
        }

        // Spread the slowdown over the approach. Leave emergency braking to
        // Clearance, which still checks the actual strip even during a yield.
        internal void AllowCrossing(float along,float seconds)
        {
            float limit=(along-5.5f)/(seconds+.45f);
            crossingLimit=Mathf.Min(crossingLimit,Mathf.Max(1.2f,limit));
        }

        // Ease the clutch in from rest and release the throttle as the
        // requested speed approaches. Brakes retain their full authority.
        internal static float ChangeSpeed(float speed,float limit,float drive,float brake)
        {
            if (speed>=limit) return Mathf.Max(limit,speed-brake*Skirmish.Step);
            // Available power limits acceleration once up to road speed.
            if (speed>5) drive*=5/speed;
            float thrust=drive*Mathf.SmoothStep(.4f,1,speed);
            float rate=Mathf.Min(thrust,.1f+3*(limit-speed));
            return Mathf.Min(limit,speed+rate*Skirmish.Step);
        }

        // The forecast alone must never demand an emergency stop. Apply
        // it to the normal result so a harder constraint always wins.
        internal float CheckSpeed(float current,float next,float brake)
        {
            // Use a firmer service stop when a slow walker needs the lane.
            // Waiting for the hull clearance check forces a last-second stop.
            float crossingBrake=Mathf.Min(brake*1.25f,brake+1);
            return Mathf.Min(next,Mathf.Max(crossingLimit,current-crossingBrake*Skirmish.Step));
        }

        // A grid detour can begin sideways. Give a wheeled driver enough
        // space to steer onto it when the lane ahead has been blocked.
        internal Vector2 DetourStart(Routes roads,Vector2 center,bool pedestrian,float radius)
        {
            var start=truck!=null ? truck.Position : vehicle.Position;
            var delta=center-start;
            if (Still<40 || delta.sqrMagnitude>=(pedestrian ? 36 : 100)) return start;
            // At a loading pad the obstruction is often behind a reversing
            // truck. Pull forward to clear it before steering around it.
            bool backing=Vector2.Dot(delta,Facing)<0;
            if (backing && (pedestrian || Vector2.Dot(Forward,Facing)>=0)) return start;
            var escape=Facing*(backing ? radius : -radius);
            if (CanReverse(roads,start,start+escape)) return start+escape;
            // A narrow yard can still fit a short stroke.
            var shortStep=start+escape*.5f;
            return CanReverse(roads,start,shortStep) ? shortStep : start;
        }

        internal bool CanReverse(Routes roads,Vector2 from,Vector2 to,RoadUser behind=null)
        {
            if (!roads.Cruise(from,to,Travel.Wheel)) return false;
            var half=Routes.Sweep(Chassis,Facing,to-from);
            var middle=(from+to)*.5f;
            foreach (var other in roads.Traffic)
                if (other!=this && other!=behind && Routes.Gap(half,Facing,other.Half,other.Facing,
                    middle-other.At)<=0) return false;
            foreach (var owner in roads.Streets)
                if (owner!=this && owner.StreetBlocks(middle,Facing,half)) return false;
            return true;
        }

        internal bool AvoidBody(Routes roads,Vector2 at,int tick)
        {
            if (YieldingTo!=null || tick<retry || !roads.Spare) return false;
            retry=tick+40;
            if (vehicle!=null) vehicle.PassVehicle(roads,at,Facing,tick,true);
            else truck.PassVehicle(roads,at,Facing,true);
            Forward=LaneDirection(vehicle!=null ? vehicle.RoadTarget : truck.RoadTarget);
            return Parked && vehicle!=null && vehicle.DetourFailed(tick);
        }

        bool Yield(Routes roads,RoadUser other,int tick)
        {
            // A bend just beyond the shoulder can make the driver we let
            // through look oncoming again while we are still rejoining.
            if (justPassed==other || failedYield==other && tick<yieldUntil) return false;
            if (!roads.PullOver(At,Forward,out turn,out shoulder)) return false;
            var rejoin=turn;
            // Keep the other driver's delivery bay clear.
            if (other.DeliveryBay is Vector2 bay &&
                Routes.Overlap(Chassis,shoulder,Vector2.Perpendicular(Forward),other.Chassis,bay,other.Forward))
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
            else if (truck!=null || vehicle.Team.Role==Role.Hauler)
            {
                var approach=turn-Forward*WheelSteer.TruckRadius;
                if (roads.OpenSegment(turn,approach,Travel.Wheel,true) &&
                    roads.OpenSegment(approach,shoulder,Travel.Wheel,true)) turn=approach;
            }
            if (turn!=At && Vector2.Dot(turn-At,Facing)<0 && !CanReverse(roads,At,turn)) return false;
            failedYield=justPassed=null;
            lane=Forward;
            streetYield=false;
            YieldingTo=other;
            yieldUntil=tick+400;
            divergingSince=0;
            if (vehicle!=null) vehicle.PullOver(turn,shoulder,rejoin);
            else truck.PullOver(turn,shoulder,rejoin);
            return true;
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
                    !waiting.streetYield && (passing.At-waiting.At).sqrMagnitude>2500)
                {
                    waiting.YieldingTo=null;
                    if (waiting.truck!=null) waiting.justPassed=passing;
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
                    // Follow a truck backing down a long lane at a safe gap.
                    // Stop short of the space it needs to swing off the lane.
                    if (held==passing && waiting.truck!=null)
                    {
                        float gap=Vector2.Dot(waiting.At-passing.At,passing.Forward);
                        // Once the turning truck leaves the lane the
                        // gap to its rear corner grows with the turn.
                        float lateral=Mathf.Abs(Vector2.Dot(waiting.At-passing.At,Vector2.Perpendicular(passing.Forward)));
                        float room=waiting.HalfLength+passing.HalfLength+Mathf.Max(0,waiting.Half.y+passing.Half.y-lateral);
                        if (gap>room)
                        {
                            passing.Brake(gap,room);
                            return;
                        }
                    }
                    held.Waiting=true;
                    held.Pace=0;
                }
                return;
            }
            if (!Moving && !other.Moving) return;
            var d=other.At-At;
            float distance=d.sqrMagnitude;
            if (distance>MeetingRange*MeetingRange) return;
            // A lane change needs room for the tail as well as the nose.
            // When two long bodies pass abreast let the straight one clear
            // before the other starts swinging across the lane divider.
            if (Moving && other.Moving && distance<121 && Mathf.Abs(Vector2.Dot(Facing,other.Facing))>.97f)
            {
                float lateral=Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(Facing)));
                if (lateral>2.8f && lateral<5.9f)
                {
                    float mine=Vector2.Dot(Forward,Facing), theirs=Vector2.Dot(other.Forward,other.Facing);
                    if (mine<.95f && theirs>.99f && truck!=null) { Waiting=true; Pace=0; return; }
                    if (theirs<.95f && mine>.99f && other.truck!=null) { other.Waiting=true; other.Pace=0; return; }
                }
            }
            float a=Vector2.Dot(d,Forward), b=Vector2.Dot(-d,other.Forward);
            float alignment=Vector2.Dot(Forward,other.Forward);
            if (Moving && other.Moving && a>0 && b>0 && YieldingTo==null && other.YieldingTo==null)
            {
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
                        if (first<=second) { other.Brake(second,7); if (other.Pace<.05f) other.Behind=this; }
                        else { Brake(first,7); if (Pace<.05f) Behind=other; }
                        return;
                    }
                }
            }
            Follow(other,d,a,roads,tick);
            other.Follow(this,-d,b,roads,tick);
        }

        void Brake(float distance,float stop) =>
            Pace=Mathf.Min(Pace,Mathf.Clamp01((distance-stop)/6));

        void Follow(RoadUser other,Vector2 delta,float along,Routes roads,int tick)
        {
            if (!Moving || along<=0) return;
            // Start a long truck's turn one radius before the following zone.
            // Waiting until braking leaves too little road to clear a parked cab.
            const float following=15;
            bool wreck=other.Wreck;
            bool lookAhead=along>following && !wreck;
            if (lookAhead && (other.Moving || Chassis!=Role.Hauler || along>following+WheelSteer.TruckRadius)) return;
            var side=Vector2.Perpendicular(Forward);
            float across=Mathf.Abs(Vector2.Dot(delta,side));
            // A parked lorry at an angle projects its overhang into the lane,
            // including when the approaching driver is backing off a shoulder.
            float alignment=Mathf.Abs(Vector2.Dot(Forward,other.Facing));
            float slant=Mathf.Abs(Vector2.Dot(side,other.Facing));
            var obstacle=other.Half;
            float width=Half.y+.25f+(other.Moving ? obstacle.y+1.4f*(1-alignment) :
                obstacle.y*alignment+obstacle.x*slant);
            if (across>=width) return;
            if (other.Moving && Vector2.Dot(delta,other.Forward)>0 &&
                Vector2.Dot(Forward,other.Forward)<.5f && across>Half.y+obstacle.y) return;
            // Assigned haulers are as long as scheduled freight. Measure
            // both bodies, including the overhang of an angled vehicle.
            float reach=obstacle.x*alignment+obstacle.y*slant;
            float room=Half.x+reach+.5f;
            if (wreck || lookAhead)
            {
                // Ignore an obstruction beyond the bend or ordered stop.
                if ((lookAhead || along>Vector2.Dot(Target-At,Forward)+room) && !Crosses(other)) return;
                if (along>room && map!=null &&
                    !map.ClearViewAt(At,EyeAt(map),other.At,other.EyeAt(map))) return;
            }
            if (!lookAhead)
            {
                Brake(along,Mathf.Max(6.8f,room));
                if (Pace<.05f) Behind=other;
                // After ten seconds held behind a parked vehicle, ask it to pull over.
                if (!other.Moving && !wreck && Still>=200 && tick>=other.askedAt+100) { other.askedAt=tick; other.vehicle?.MakeWay(Forward,tick); }
            }
            // Intent to move is not motion. A driver stuck in a queue may
            // be just as much of an obstacle as a parked one, and so is one
            // creeping along at work (a dozer cutting a trench down the road)
            // once this driver has been held behind it for ten seconds.
            // One waiting for a driver to pass, or pulled over for one, is passed
            // too once this driver has been held ten seconds behind it: a queue
            // behind a yield that never clears would otherwise never move.
            if (other.Moving && (Still<40 || Still<200 && (!other.Parked || other.Waiting || other.YieldingTo!=null)) ||
                YieldingTo!=null || Waiting || tick<retry || !roads.DetourSpare) return;
            retry=tick+40;
            if (vehicle!=null) vehicle.PassVehicle(roads,other.At,other.Facing,tick);
            else truck.PassVehicle(roads,other.At,other.Facing);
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
            // Once the crew leaves, losing sight must also hide a subsequent enemy capture.
            bool hidden=AbandonedHull(p) && !HullInSight(p,Viewer);
            return new Motion(p,Mathf.Clamp01(fraction),Ticks,forView:true,hidden:hidden);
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
            foreach (var f in sides)
                if (f.Inbound.Visible) deliveries.Add(f.Inbound);
            var wrecks=Map.Routes.Wrecks;
            wrecks.Clear();
            bool displaced=false;
            foreach (var vehicle in vehicles)
            {
                bool mobile=vehicle.Mobile;
                if (!mobile)
                {
                    if (!vehicle.HullPresent(Ticks)) continue;
                    // Retire a wreck claimed by new works before indexing it.
                    if ((terrainChanged || vehicle.DamageTick==Ticks-1) && !Map.Routes.Free(vehicle.Position,Travel.Wheel))
                    {
                        vehicle.Scrapped=true;
                        continue;
                    }
                }
                var driver=vehicle.Driver ??= new RoadUser(vehicle,null);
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
            foreach (var f in sides)
            {
                bool supplied=f.SupplyRoot!=null;
                foreach (var site in f.Sites)
                    if (site.Run is { } run && !site.Lost && (!run.Wrecked || Map.Routes.Free(run.Position,Travel.Wheel)))
                    {
                        // SupplyRun retries displacement after movement. Release the lane until it succeeds.
                        if (terrainChanged || run.Driver.WaitingForBank)
                            run.Driver.WaitingForBank=Map.Routes.NeedsBank(run.Position);
                        run.Driver.Side=f.Side;
                        run.Driver.Begin(run.Position,run.Facing,run.Moving && supplied,run.RoadTarget,1,Map);
                        traffic.Add(run.Driver);
                        if (run.Wrecked) wrecks.Add(run.Driver);
                    }
            }
            // Traffic can clear a ruined bank without changing the terrain revision.
            // Publish the recovered pose before anyone chooses a lane or a detour.
            if (displaced)
                foreach (var vehicle in vehicles)
                {
                    if (!vehicle.Mobile || vehicle.Driver is not { WaitingForBank:true } driver) continue;
                    if ((terrainChanged || (Ticks+vehicle.Key)%5==0) &&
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
                driver.Begin(vehicle.Position,vehicle.Facing,vehicle.Walking || parking,
                    parking ? vehicle.Position+vehicle.Facing*(vehicle.Backing ? -driver.HalfLength : driver.HalfLength) : vehicle.RoadTarget,1,Map);
            }

            // Stagger distant checks. Nearby traffic and physical clearance
            // are still checked on every step, including in reverse.
            if (wrecks.Count>0 || deliveries.Count>0)
                for (int i=Ticks%10;i<traffic.Count;i+=10) traffic[i].WatchRoad(Map.Routes,Ticks);
            Map.Routes.Walkers.Build(traffic);
            for (int i=0; i<people.Count; ++i)
            {
                var a = people[i];
                if (a.Aboard) continue;
                // A new footprint can also catch a walker halfway along an
                // existing path. Resolve penetration before interpolation.
                if (terrainChanged && (a.Team.Stats.Human || a.Mobile) && !a.Inside && !a.Recovered && !a.Team.Safe &&
                    a.Driver is not { WaitingForBank:true } && !Map.Routes.Free(a.Position,a.Team.Stats.Travel) &&
                    Map.Routes.Recover(a.Position,a.Team.Stats.Travel,out var free,a.Driver,a.Facing,16))
                {
                    a.Position=free;
                    a.Velocity=Vector2.zero;
                }
                a.Previous = a.Position;
                a.PreviousFacing=a.Facing;
                a.Steering = Vector2.zero;
                a.Blocker = null;
                a.Headway = 1;
                if (a.Team.Safe || a.Team.Isolated || !a.Team.Stats.Human || a.Inside || a.Recovered) continue;
                bool walking=a.CheckPassage(Map.Routes), mobile=a.Mobile;
                int key = (1+(int)a.Position.y/3)*CellWidth+1+(int)a.Position.x/3;
                for (int row=-CellWidth;row<=CellWidth;row+=CellWidth)
                for (int x=-1;x<=1;x++)
                for (var b=cells[key+row+x];b!=null;b=b.Neighbor)
                {
                    Vector2 d = a.Position-b.Position;
                    float near = d.sqrMagnitude;
                    // People standing still only shuffle apart when they stand
                    // on top of each other; anyone walking keeps their distance.
                    const float range=2.3f;
                    if (near >= range*range || a.Helper==b || b.Helper==a) continue;
                    bool otherWalking=b.Walking;
                    if (!walking && !otherWalking && near >= .64f) continue;
                    float dist = Mathf.Sqrt(near);
                    var axis = dist > .01f ? d/dist : (i%2 == 0 ? Vector2.right : Vector2.up);
                    if (walking && mobile && a.Delayed) a.NoteBlocker(b,near);
                    if (otherWalking && b.Delayed && b.Mobile) b.NoteBlocker(a,near);
                    // The follower checks their pace in a bottleneck. Don't
                    // displace a standing unit just because someone walks by.
                    bool bothWalking=walking && otherWalking;
                    bool queue=bothWalking && (a.InPassage || b.InPassage);
                    float alignment=bothWalking ? Vector2.Dot(a.Leg,b.Leg) : 0;
                    if (alignment>.55f)
                    {
                        float room=queue ? Mathf.Clamp(dist-.8f,.15f,1) : Mathf.Clamp((dist-.25f)*.55f,.18f,1);
                        if (Vector2.Dot(a.Leg,-axis)>.78f) a.Headway=Mathf.Min(a.Headway,room);
                        if (Vector2.Dot(b.Leg,axis)>.78f) b.Headway=Mathf.Min(b.Headway,room);
                    }
                    bool inTrench=a.FollowingTrench || b.FollowingTrench;
                    if (walking!=otherWalking && (inTrench || a.Team==b.Team && mobile && b.Mobile))
                    {
                        if (walking) a.PassStationary(-d,range-dist);
                        else b.PassStationary(d,range-dist);
                    }
                    float gap = !walking && !otherWalking ? .8f : inTrench ? BodyGap : queue || a.Team!=b.Team ? 1.24f :
                        1.38f+.12f*(int)a.Temper+a.Team.Spacing*.52f;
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
            }
            foreach (var driver in traffic)
                if (driver.Moving) Clearance(driver,driver.Target);
            roadGrid.Meet(Map.Routes,Ticks);
            foreach (var driver in traffic) driver.Apply();
        }

        int lastTerrain=-1;

        // Resolve on the least penetrating face of the same chassis used for routing.
        void ResolveHulls()
        {
            if (vehicles.Count<2) return;
            bool dense=false;
            roadGrid.BuildHulls(vehicles,Ticks);
            for (int i=0;i<vehicles.Count;i++)
            {
                var a=vehicles[i];
                if (!a.Mobile || a.Team.Safe || a.Team.Stats.Travel!=Travel.Wheel) continue;
                a.WreckContact=null;
                var half=Routes.WreckSize(a.Team.Role);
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
                    float gap=Routes.Gap(half,a.Facing,Routes.WreckSize(b.Team.Role),b.Facing,delta,out var normal);
                    if (gap>=0) continue;
                    // In a centred queue keep backing straight out. A shared
                    // spawn point has no bearing, so break that tie by key.
                    float side=Vector2.Dot(delta,normal);
                    if (side==0 && delta!=Vector2.zero) normal=delta.normalized;
                    else if (side<0 || side==0 && a.Key<b.Key) normal=-normal;
                    bool mobile=b.Mobile;
                    if (!mobile) a.WreckContact=b;
                    // The second visit sees only the remaining overlap.
                    float share=mobile && j>i ? .5f : 1;
                    // A wreck cannot yield on a second pass. Leave half a
                    // millimetre so rounding a flush contact cannot trap a slide.
                    float clearance=mobile ? 0 : .0005f;
                    var next=a.Position+normal*Mathf.Min(.1f,(clearance-gap)*share);
                    if (Map.Routes.OpenSegment(a.Position,next,Travel.Wheel) &&
                        (a.Position.Equals(a.Previous) || Map.Routes.OpenSegment(a.Previous,next,Travel.Wheel)) &&
                        Map.Routes.WreckStep(a.Driver,a.Position,a.Facing,next,a.Facing)) a.Position=next;
                    // Refresh an extreme pile-up without applying a push twice.
                    if (!dense && (a.Position-origin).sqrMagnitude>.25f)
                    {
                        dense=true;
                        roadGrid.BuildHulls(vehicles,Ticks,dense);
                        link=roadGrid.First(origin);
                        while (link!=0 && roadGrid.Index(link)<=j) link=roadGrid.Next(link);
                    }
                }
            }
        }

        internal const float BodyGap=.69f, ProneRear=1.12f, ProneFront=.56f;

        // A standing walker can pass beside the legs without being pushed
        // away from the chest. Two prone bodies can also cross at the middle.
        static float BodyOverlap(Person a,Person b,Vector2 delta,bool low,bool extended,out Vector2 normal)
        {
            const float radius=BodyGap*.5f;
            if (low && extended)
            {
                var half=new Vector2((ProneRear+ProneFront)*.5f,radius);
                delta+=(a.Facing-b.Facing)*((ProneFront-ProneRear)*.5f);
                float gap=Routes.Gap(half,a.Facing,half,b.Facing,delta,out normal);
                float side=Vector2.Dot(delta,normal);
                if (side<0 || side==0 && a.Key<b.Key) normal=-normal;
                return -gap;
            }
            if (low || extended)
            {
                var axis=low ? -a.Facing : b.Facing;
                delta-=axis*Mathf.Clamp(Vector2.Dot(delta,axis),radius-ProneRear,ProneFront-radius);
            }
            float distance=delta.magnitude;
            if (distance>.001f) normal=delta/distance;
            else
            {
                normal=low || extended ? Vector2.Perpendicular(low ? a.Facing : b.Facing) : Vector2.right;
                if (a.Key<b.Key) normal=-normal;
            }
            return BodyGap-distance;
        }

        // Resolve body overlap after motion, including dives and units that
        // have stopped steering. The broad phase uses the same 3 m cells.
        void ResolveBodies()
        {
            foreach (var a in people)
            {
                if (!a.Team.Stats.Human || a.Inside || !a.Mobile || a.Team.Isolated || a.Helper!=null) continue;
                if (a.Stance==Stance.Prone && (!Map.Routes.OpenSegment(a.Position,a.Position-a.Facing*ProneRear,Travel.Foot) ||
                    !Map.Routes.OpenSegment(a.Position,a.Position+a.Facing*ProneFront,Travel.Foot))) a.Stance=Stance.Crouch;
                int key=(1+(int)a.Previous.y/3)*CellWidth+1+(int)a.Previous.x/3;
                for (int row=-CellWidth;row<=CellWidth;row+=CellWidth)
                for (int x=-1;x<=1;x++)
                for (var b=cells[key+row+x];b!=null;b=b.Neighbor)
                {
                    if (a==b) continue;
                    Vector2 delta=a.Position-b.Position;
                    float d2=delta.sqrMagnitude;
                    if (d2>4*ProneRear*ProneRear+BodyGap*BodyGap) continue;
                    if (b.Inside || b.Aboard || b.Helper==a || b.Duty==Duty.Evacuated) continue;
                    bool mobile=b.Mobile;
                    bool low=a.Stance==Stance.Prone;
                    bool extended=b.Stance==Stance.Prone || !mobile;
                    if (!low && !extended && d2>=BodyGap*BodyGap) continue;
                    float depth=BodyOverlap(a,b,delta,low,extended,out var dir);
                    // Make space without lifting a patient, pinned soldier or ordered crawl.
                    if (low && depth>.12f && a.DiveUntil<=Ticks && a.CanSetPosture && a.Team.OrderedStance!=Stance.Prone)
                    {
                        a.Stance=Stance.Crouch;
                        depth=BodyOverlap(a,b,delta,false,extended,out dir);
                    }
                    if (depth<=0) continue;
                    float limit=d2<.55f*.55f ? .18f : .075f;
                    var next=a.Position+dir*Mathf.Min(limit,depth*(mobile ? .52f : 1));
                    if (a.Passenger is { } passenger && !Person.InAidReach(Map,next,passenger.Position)) continue;
                    // Interpolation draws a straight segment across the entire
                    // tick, including every separation correction at this corner.
                    if (a.KeepsTrench(Map,next) && a.ClearStep(a.Position,next,Map.Routes) &&
                        (a.Position.Equals(a.Previous) || a.ClearStep(a.Previous,next,Map.Routes))) a.Position=next;
                }
            }
        }

        // How fast a vehicle may go, as a fraction of its speed: zero within a
        // car length of someone ahead of it, rising to full speed by ten metres.
        void Clearance(RoadUser driver,Vector2 target)
        {
            var at=driver.At;
            var facing=driver.TravelAxis;
            var across=Vector2.Perpendicular(facing);
            Person obstacle=null;
            float nearest=121;
            // Include the trailing corners even when the cab is backing
            // away from a person outside the straight braking lane.
            bool truck=driver.Chassis==Role.Hauler;
            var half=driver.Half;
            float travel=truck ? driver.TruckTravelBound : 0;
            float approach=driver.BrakingWidth;
            float reach=truck ? Mathf.Max(approach,half.y+(half.x+AxleLayout.Truck.Rear+travel)*travel/WheelSteer.TruckRadius) : approach;
            var rear=at-facing*half.x;
            var front=at+facing*10;
            var padding=Vector2.one*reach;
            var lo=Vector2.Min(rear,front)-padding;
            var hi=Vector2.Max(rear,front)+padding;
            int x0=Mathf.Max(0,(int)lo.x/3), x1=Mathf.Min(Map.Width/3,(int)hi.x/3);
            int y0=Mathf.Max(0,(int)lo.y/3), y1=Mathf.Min(Map.Height/3,(int)hi.y/3);
            for (int y=y0;y<=y1;y++)
            for (int x=x0;x<=x1;x++)
            for (var b=cells[(y+1)*CellWidth+x+1];b!=null;b=b.Neighbor)
            {
                if (b.Recovered || b.Duty==Duty.Evacuated) continue;
                var d = b.Position-at;
                float along=Vector2.Dot(d,facing), side=Vector2.Dot(d,across);
                // Keep the straight braking lane for walkers. A person who
                // cannot step clear also needs room for the turning truck.
                bool mobile=b.Mobile;
                bool inLane=along>=-half.x && along<=10 && (mobile || along>0) &&
                    Mathf.Abs(side)<=(along<half.x ? half.y : approach);
                bool swept=truck && !mobile && driver.CanSweepBody(along,side,half,travel);
                if (!inLane && !swept) continue;
                if (swept || !mobile && Battlefield.DistanceToLine(b.Position,at,target)<4.4f)
                {
                    if (d.sqrMagnitude<nearest) { nearest=d.sqrMagnitude; obstacle=b; }
                    driver.Pace=Mathf.Min(driver.Pace,Mathf.Clamp01((along-6)/4));
                }
                else
                {
                    // Include the next stride when someone is cutting across
                    // the nose; neither body sees the other's step until next tick.
                    float margin=b.CrossingFront==driver ? .85f : .5f;
                    driver.Pace=Mathf.Min(driver.Pace,Mathf.Clamp01((along-driver.HalfLength-margin)/5));
                    // Someone who has not stepped clear in five seconds (at a
                    // firing position, at work) is driven round like a body.
                    if (driver.Still>=100 && along>0 && d.sqrMagnitude<nearest) { nearest=d.sqrMagnitude; obstacle=b; }
                }
                if (driver.Pace<.05f && driver.HeldBy==null) driver.HeldBy=b;
            }
            bool held=driver.LaneBlocked(obstacle,Ticks);
            if (obstacle==null) return;
            // A stalled order resets Still on retry. If a stopped crew has just
            // confirmed there is no route around this casualty, clear the lane
            // before that reset. Keep the timeout for drivers without a result.
            bool blocked=driver.AvoidBody(Map.Routes,obstacle.Position,Ticks);
            if (!obstacle.Mobile && obstacle.Helper==null && !obstacle.Inside &&
                (held || driver.Still>=400 || blocked && driver.HeldBy==obstacle))
                ClearRoad(obstacle,at,target);
        }

        void ClearRoad(Person body,Vector2 at,Vector2 target)
        {
            var across=Vector2.Perpendicular((target-at).sqrMagnitude>.01f ? (target-at).normalized : Vector2.right);
            // In a narrow lane the direct path to either shoulder can be
            // closed by a wall. Look along each verge for a reachable gap.
            for (int pass=0;pass<4;pass++)
            {
                var direction=pass==0 ? across : pass==1 ? (across+Vector2.Perpendicular(across)).normalized :
                    pass==2 ? (across-Vector2.Perpendicular(across)).normalized : Vector2.Perpendicular(across);
                for (float reach=2.5f;reach<=7;reach+=.75f)
                    for (int side=-1;side<=1;side+=2)
                    {
                        var spot=body.Position+direction*(side*reach);
                        if (!Map.Routes.Free(spot,Travel.Foot) || Battlefield.DistanceToLine(spot,at,target)<4.6f ||
                            !Map.Routes.OpenSegment(body.Position,spot,Travel.Foot)) continue;
                        body.Position=body.Previous=spot;
                        return;
                    }
            }
        }
    }

    internal sealed partial class Section
    {
        internal bool Stealth;
        int marchTick=-1;

        // Snapshot once after radio delivery but before the first walker
        // advances. A turn of the guide's head must not swing the whole group.
        internal void PrepareMarch(Routes nav,int tick)
        {
            if (marchTick==tick) return;
            marchTick=tick;
            Person guide=null;
            float rear=0, guideLeft=0;
            foreach (var p in People)
            {
                p.Marching=p.Walking && p.Duty==Duty.Moving && p.OnMarch &&
                    !p.Short && !p.Pinned && tick>=p.DiveUntil && !p.Delayed;
                if (!p.Marching) continue;
                p.MarchSide=Vector2.zero;
                if (guide==null)
                {
                    guide=p;
                    guideLeft=p.RouteLeft;
                    p.Lag=0;
                    continue;
                }
                var delta=guide.Position-p.Position;
                bool projected=false;
                if (TrenchOrder!=LastOrder && !p.InPassage && !guide.InPassage && delta.sqrMagnitude<576 &&
                    Vector2.Dot(guide.Leg,p.Leg)>.72f)
                {
                    var offset=p.MarchOffset-guide.MarchOffset;
                    var across=Vector2.Perpendicular(guide.Leg);
                    float error=Vector2.Dot(delta,across)+offset.x;
                    // Release the wing before it hits the mouth of a gap.
                    // A longer detour should follow its route, not the guide
                    // on the opposite side of a wall.
                    var ahead=p.Position+guide.Leg*5+across*Mathf.Clamp(error,-2,2);
                    if (nav.OpenSegment(p.Position,ahead,Travel.Foot))
                    {
                        p.Lag=Vector2.Dot(delta,guide.Leg)-offset.y;
                        p.MarchSide=across*Mathf.Clamp(error*.66f,-1.35f,1.35f);
                        projected=true;
                    }
                }
                if (!projected) p.Lag=p.RouteLeft-guideLeft;
                rear=Mathf.Max(rear,p.Lag);
            }
            if (guide==null) return;
            foreach (var p in People)
            {
                if (!p.Marching) continue;
                // Never stop for a separated member. Give the front a pace
                // floor and let the tail make up ground along its own path.
                float check=Mathf.Clamp((rear-p.Lag-1.5f)*.085f,0,.44f);
                p.MarchPace=1-check+Mathf.Clamp(p.Lag*.13f,-.32f,.32f);
            }
        }
    }

    internal sealed partial class Person
    {
        internal static Vector2 MusterFacing(Profile stats,int id,int key)
        {
            float angle=stats.Human ? key*2.37f : id*1.81f;
            return new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
        }

        internal const int WreckTicks = 75*20;
        internal bool Scrapped;
        internal bool WreckExpired(int tick) => !Team.Stats.Human && Health is (Condition.Dead or Condition.Unable) &&
            (Scrapped || DamageTick>=0 && tick-DamageTick>=WreckTicks);
        internal bool HullPresent(int tick) => Team.Stats.Travel==Travel.Wheel && !Team.Safe && !Recovered && !WreckExpired(tick);

        public Vector2 Previous, Velocity, Steering;
        internal Vector2 PreviousFacing;
        public Person Neighbor;
        public float Turn, Headway=1;
        public readonly float PersonalPace;
        int jammed;
        // Short indicates unreachable ground; Stalled is a temporary hold.
        internal bool Short, Stalled;
        // An empty path between retries or during final parking is not arrival.
        internal bool TravelPending => Walking || Stalled || Aligning;
        internal bool BusDeployed => Team.Stats==Profile.FieldBus && Mobile && !Team.Isolated &&
            Team.Supply==null && !TravelPending && Duty!=Duty.Moving;
        internal bool HeldUp => Stalled && !Walking && Mobile;
        internal bool CanStepAside(int tick) => Mobile && !TravelPending && Building==null &&
            (Duty is Duty.Waiting or Duty.Holding) && HasTeamOrder &&
            !Team.Holding && !Team.InboundOrder && Team.Work==null && !Team.Bridging && Team.Supply==null &&
            tick>=Team.TransferUntil && !TrenchDuty && tick>=Team.PackUntil &&
            !(Team.LaidAt>=0 && Profile.Battery(Team.Role));
        int stall, tailCursor = -1, stalledAt, retries;
        Duty heldDuty;
        Vector2 progressGoal;
        float closestGoal, shortestRoute;
        int confined, independentUntil, nextReplan, nextBypass;
        internal Person Blocker;
        internal Person WreckContact;
        float bestGap = float.MaxValue, tail;

        internal int Stall => stall;
        internal int Jammed => jammed;
        // What a check reports about a traveller that has stopped making progress.
        internal string Trace(Routes nav) =>
            $"{Duty} at {Position} to {destination}, step {cursor}/{steps.Count}{(Walking ? $" next {steps[cursor]}" : "")}, "+
            $"route left {(Walking ? Remaining() : 0):F0} m, speed {Velocity.magnitude:F2}, headway {Headway:F2}, stall {stall}, confined {confined}, jam {jammed}, "+
            $"stalled {Stalled} (retries {retries}), free {nav.Free(Position,Team.Stats.Travel)}, planned {plannedAt}/{nav.RevisionOf(Team.Stats.Travel)}"+
            (detourTried >= 0 ? $", way round {(detourFound ? "found" : "not found")} at tick {detourTried}" : "")+
            (Driver == null ? "" : $", driver waiting {Driver.Waiting}, yielding to {Driver.YieldingTo?.Name ?? "nobody"}, still {Driver.Still}, pace {Driver.Pace:F2}"+
                (Driver.HeldBy != null ? $", held by {Driver.HeldBy.ReportName} ({Driver.HeldBy.Team.Role}, {Driver.HeldBy.Duty}{(Driver.HeldBy.Mobile ? "" : ", down")}) {(Driver.HeldBy.Position-Position).magnitude:F1} m away" : "")+
                (Driver.Behind != null ? $", behind {Driver.Behind.Name}{(Driver.Behind.Moving ? "" : " (parked)")} {(Driver.Behind.At-Position).magnitude:F1} m away" : ""));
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

        internal bool Delayed => confined>=30;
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
            var side=Vector2.Perpendicular(Leg)*1.65f;
            // Reuse the unit leg for the two-metre probe, stopping at the waypoint.
            var ahead=delta.sqrMagnitude<=4 ? next : Position+Leg*2;
            InPassage=!nav.Free(Position+side,Travel.Foot) || !nav.Free(Position-side,Travel.Foot) ||
                !nav.Free(ahead+side,Travel.Foot) || !nav.Free(ahead-side,Travel.Foot);
            return true;
        }

        internal void NoteBlocker(Person other,float distanceSquared)
        {
            if (distanceSquared>4 || (Blocker!=null &&
                (Blocker.Position-Position).sqrMagnitude<=distanceSquared)) return;
            var leg=steps[cursor]-Position;
            if (other.Walking && other.Mobile && Vector2.Dot(leg,other.steps[other.cursor]-other.Position)>=0 &&
                (!other.Delayed || confined<60)) return;
            if (Vector2.Dot(other.Position-Position,leg)>0 &&
                Battlefield.DistanceToLine(other.Position,Position,steps[cursor])<.85f) Blocker=other;
        }

        // When a teammate has already arrived, start curving past their
        // shoulder before the normal separation push would stop us head-on.
        internal void PassStationary(Vector2 ahead,float proximity)
        {
            bool trench=FollowingTrench;
            if (!trench && (InPassage || Duty!=Duty.Moving || !OnMarch)) return;
            float along=Vector2.Dot(ahead,Leg);
            if (along<=0 || (!trench || cursor==steps.Count-1) && (steps[cursor]-Position).sqrMagnitude<=along*along) return;
            var side=Vector2.Perpendicular(Leg);
            float offset=Vector2.Dot(ahead,side);
            float clearance=(trench ? Skirmish.BodyGap : 1.25f)-Mathf.Abs(offset);
            if (clearance>0)
                Steering-=side*(Mathf.Sign(offset)*clearance*Mathf.Min(1.7f,proximity*3));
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
                if (PassInTrench(map,body:Blocker.Previous))
                {
                    FollowTrench();
                    detourAt=nextBypass;
                }
                return;
            }
            var nav=map.Routes;
            var next=steps[cursor];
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
                steps.Insert(cursor,via);
                tailCursor=-1;
                detourAt=tick+32;
                independentUntil=tick+60;
                return;
            }
        }
        // The direction to turn to once arrived: where the order pointed.
        Vector2 face;

        internal Vector2 MarchGoal, MarchOffset, MarchSide;
        internal float Lag, MarchPace;
        internal bool Marching;
        internal bool OnMarch => Team.MarchOrder==Team.LastOrder && HasTeamOrder &&
            Mobile && Team.Work==null && Team.Garrison==null && Building==null && !Inside &&
            patient==null && Helper==null && Goal==MarchGoal;

        // A local dash and an ordered run cost the same effort. Only the
        // latter lasts for the whole march.
        const float RunBonus=1.94f;
        bool rushing;
        bool OrderedRun => Team.RunOrder==LastOrder && Duty==Duty.Moving && OnMarch;
        bool CommittedRun => Walking && OrderedRun && !Pinned && !Shaken;
        float RunEffort => Walking && Health==Condition.Fit && Stance==Stance.Stand && !Pinned &&
            (rushing || OrderedRun)
                ? Mathf.InverseLerp(.81f,.4f,Fatigue) : 0;
        internal bool Running => RunEffort>.05f && Velocity.sqrMagnitude>3.4f*3.4f;

        // A distant sighting can put a squad on alert without spoiling a flank.
        internal bool Sneaking(int tick) => Team.Stealth && Team.OrderedStance!=Stance.Stand &&
            (CanSetPosture || Inside && Mobile && !Meeting) && Team.Work==null && !Serving &&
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
            if (Duty!=Duty.Waiting || Stalled || (TrenchDuty ? AtTrench : gap<=25) || !nav.Spare ||
                !nav.Free(Position,Travel.Foot)) return;
            nextRegroup=tick+100+Key%17;
            if (nav.OpenSegment(Position,Goal,Travel.Foot) || nav.Reachable(Position,Goal,Travel.Foot) ||
                TrenchDuty && Team.TrenchPaths.Plan(map,Position,Goal,null))
            {
                Route(map,Goal,Duty.Moving);
                return;
            }

            // An inaccessible station is not a reason to chase a moving
            // teammate. Pick one clear spot beside a settled peer, once per
            // order. Keep Goal intact in case the original path opens.
            if (TrenchDuty || regrouped) return;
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

        internal bool ClearStep(Vector2 from,Vector2 to,Routes nav) =>
            BlockingHull(from,to,nav)==null && nav.OpenSegment(from,to,Travel.Foot);

        RoadUser BlockingHull(Vector2 from,Vector2 to,Routes nav,RoadUser ignore=null)
        {
            if (HullGap>=36) return null;
            if (!severalHulls) return hull.BlocksStep(from,to) ? hull : null;
            var grid=nav.Walkers;
            for (int link=grid.First(from);link!=0;link=grid.Next(link))
            {
                var driver=nav.Traffic[grid.Index(link)];
                if (driver!=ignore && driver.BlocksStep(from,to)) return driver;
            }
            return null;
        }

        internal Vector2 OutsideHull(Vector2 candidate,Routes nav)
        {
            var obstacle=BlockingHull(Position,candidate,nav);
            if (obstacle==null) return candidate;
            hull=obstacle;
            var clear=Slide(candidate,nav);
            // At a passing place don't slide off one vehicle and into the next.
            if (!severalHulls) return clear;
            var other=BlockingHull(Position,clear,nav,hull);
            if (other==null) return clear;
            // A pair of turning corners can pinch a walker. Each face
            // alone pushes into the other. Step out through the open angle
            // in small strides. Never step deeper into either hull or into
            // a third vehicle. Narrow gaps may take more than one step.
            if (!hull.Contains(Position) || !other.Contains(Position)) return Position;
            var outward=hull.NearestNormal(Position)+other.NearestNormal(Position);
            var exit=Position+outward.normalized*Mathf.Max(.08f,(candidate-Position).magnitude);
            var grid=nav.Walkers;
            for (int link=grid.First(Position);link!=0;link=grid.Next(link))
            {
                var driver=nav.Traffic[grid.Index(link)];
                if (driver!=hull && driver!=other && driver.BlocksStep(Position,exit)) return Position;
            }
            return nav.OpenSegment(Position,exit,Travel.Foot) ? exit : Position;
        }

        Vector2 Slide(Vector2 candidate,Routes nav)
        {
            var hullFacing=hull.Facing;
            var hullAt=hull.At;
            var right = Vector2.Perpendicular(hullFacing);
            var start=Position-hullAt;
            float entry=Vector2.Dot(start,hullFacing), bank=Vector2.Dot(start,right);
            bool trapped=hull.Contains(entry,bank);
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
                float extent=face<2 ? hull.Half.y : hull.Half.x;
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
                        if (i==0 || !nav.OpenSegment(Position,corner,Travel.Foot) ||
                            !nav.OpenSegment(corner,point,Travel.Foot)) continue;
                        point=corner;
                    }
                    if (trapped && severalHulls && BlockingHull(Position,point,nav,hull) is { } other &&
                        !other.Contains(Position)) continue;
                    nearest=d;
                    best=point;
                    if (i==0) break;
                }
            }
            var step=Vector2.MoveTowards(Position,best,Mathf.Max(.08f,(candidate-Position).magnitude));
            return !trapped && hull.Contains(step) ? Position : step;
        }

        int detourAt;

        // Two waypoints round the side of the hull this person is on: past the
        // near corner, then the far one if the way on lies beyond the vehicle.
        bool RoundHull(Routes nav,RoadUser driver)
        {
            if (cursor >= steps.Count) return false;
            var hullFacing=driver.Facing;
            var hullAt=driver.At;
            var right = Vector2.Perpendicular(hullFacing);
            var local = Position-hullAt;
            float side = Mathf.Sign(Vector2.Dot(local,right)-.001f), end = Mathf.Sign(Vector2.Dot(local,hullFacing)+.001f);
            float beyond = Mathf.Sign(Vector2.Dot(steps[cursor]-hullAt,hullFacing)+.001f);
            float width=Mathf.Max(2.2f,driver.Half.y+.4f);
            for (int pass = 0; pass < 2; ++pass)
            {
                float s = pass == 0 ? side : -side;
                var near = hullAt+right*(s*width)+hullFacing*(end*(driver.HalfLength+.4f));
                var far = hullAt+right*(s*width)+hullFacing*(-end*(driver.HalfLength+.4f));
                if (!nav.OpenSegment(Position,near,Travel.Foot) ||
                    (beyond != end && !nav.OpenSegment(near,far,Travel.Foot)) ||
                    !nav.OpenSegment(beyond != end ? far : near,steps[cursor],Travel.Foot)) continue;
                if (beyond != end) steps.Insert(cursor,far);
                steps.Insert(cursor,near);
                tailCursor = -1;
                return true;
            }
            return false;
        }

        RoadUser passing;
        internal RoadUser CrossingFront;
        Vector2 shoulder, passAxis;
        float shoulderError, shoulderTime, stopShort=float.PositiveInfinity;
        int dismissedCall=-1;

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
            // A stationary person only reacts to a parked hull in contact.
            const float contactRange2=25;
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
                if (parked && driver.Moving && !walking && driver.Side==Team.Side && near<36 && Team.Work==null &&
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
                bool contact=near<contactRange2 && driver.Contains(along,side);
                bool continuing=driver==previous && Vector2.Dot(previousAxis,Leg)>.65f;
                float closing=driver.Speed-Vector2.Dot(Velocity,axis);
                if (parked)
                    relevant=relevant && (walking ? continuing || driver.BlocksStep(Position,steps[cursor],.55f) : contact);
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

                // Filter by geometry before tracing the sight line. Only actual
                // contact and the driver's hard clearance strip bypass vision.
                if (!relevant && !update) continue;
                if (!contact)
                {
                    if (float.IsNaN(eyeAt)) eyeAt=SightGround(map,Position)+Team.Stats.Eye;
                    if (!map.ClearViewAt(Position,eyeAt,driver.At,driver.EyeAt(map))) continue;
                }
                if (update)
                {
                    heard=false;
                    dismissedCall=call.Sent;
                    if (!relevant) continue;
                }
                if (parked && walking)
                {
                    if (FollowingTrench)
                    {
                        // A parked vehicle can block a connected floor temporarily.
                        // Keep the route and its progress deadline if no bypass fits.
                        if (!driver.BlocksStep(Position,steps[cursor])) continue;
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
                if (warn==null && driver.Side==Team.Side && driver.Speed>1.2f && along>0 && near>16)
                    warn=driver;
                if (crossing)
                {
                    CrossLane(new RoadSample(driver),driver,along,side,lateral);
                    continue;
                }
                // A tilted truck can look a fraction past a corner. An idle
                // teammate still checks for a walkable way out of its lane.
                if (near>16 && (walking || driver.Side!=Team.Side) && !nav.OpenSegment(Position,driver.At,Travel.Foot)) continue;
                float sign=previous==driver ? Mathf.Sign(Vector2.Dot(previousShoulder,across)) :
                    walking && width<.05f ? Mathf.Sign(Vector2.Dot(Leg,axis)) : Mathf.Sign(side);
                if (!ChooseShoulder(map,driver,along,side,walking,sign,eyeAt)) continue;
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
                if (!continuing || i!=0 || (tick+Key)%6==0)
                {
                    var edge=driver.At+outward*width;
                    var entry=edge-forward*Mathf.Min(ahead,span);
                    var exit=edge+forward*span;
                    if (!nav.OpenSegment(Position,entry,Travel.Foot) || !nav.OpenSegment(entry,exit,Travel.Foot) ||
                        !nav.OpenSegment(exit,end,Travel.Foot) || Occupied(map,driver,entry,exit,eyeAt)) continue;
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
        bool Occupied(Battlefield map,RoadUser driver,Vector2 entry,Vector2 exit,float eyeAt)
        {
            var nav=map.Routes;
            var grid=nav.Walkers;
            for (int link=grid.First(Position);link!=0;link=grid.Next(link))
            {
                var other=nav.Traffic[grid.Index(link)];
                if (other==driver || !other.Parked ||
                    (Position-other.At).sqrMagnitude>=RoadGrid.ParkedRange*RoadGrid.ParkedRange ||
                    (!other.BlocksStep(Position,entry,.35f) && !other.BlocksStep(entry,exit,.35f))) continue;
                if (float.IsNaN(eyeAt)) eyeAt=SightGround(map,Position)+Team.Stats.Eye;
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
            else PassVehicle(nav,driver.At,driver.Facing,tick);
        }

        // Compare the interval needed to cross with the time until the nose
        // arrives. Never send a committed walker back to the bank they left.
        void CrossLane(in RoadSample sample,RoadUser driver,float along,float side,float lateral)
        {
            float inward=-side*Mathf.Sign(lateral);
            float clear=Mathf.Max(2,sample.Half.y+Skirmish.BodyGap*.5f);
            float wait=Mathf.Max(2.45f,sample.Half.y+Skirmish.BodyGap);
            if (inward < -clear || inward>8) return;
            // A walker beside the lane waits for the tail, even if the
            // nose has already passed. No pace estimate is needed here.
            if (inward>1.75f && along<=0 && along>=-sample.Half.x-.35f && sample.Speed>1.2f)
            {
                stopShort=Mathf.Min(stopShort,Mathf.Max(0,inward-wait));
                return;
            }
            float closing=sample.Speed-Vector2.Dot(Velocity,sample.Axis);
            if (driver!=null && inward<=2.1f && along>=sample.Half.x && along<sample.Half.x+2.5f)
                CrossingFront=driver;
            if (inward>2.1f)
            {
                if (sample.Speed<=1.2f || closing<=.5f || along>=4.8f+closing*2.2f) return;
            }
            else if (driver==null || along<=0 || Delayed || along>=5+Mathf.Max(2,closing)*2.4f) return;

            float stride=Mathf.Abs(Vector2.Dot(Velocity,Vector2.Perpendicular(sample.Axis)));
            float pace=Team.Speed*PersonalPace;
            if (Health==Condition.Injured) pace*=.48f;
            if (Duty==Duty.Carrying) pace*=.53f;
            float speed=Mathf.Max(.65f*pace*Mathf.Abs(lateral),stride);
            float seconds=(inward+clear)/speed;
            if (inward>2.1f)
            {
                if (along<4.8f+closing*(seconds+.3f))
                    stopShort=Mathf.Min(stopShort,Mathf.Max(0,inward-wait));
            }
            // Opposing walkers cannot signal intent; require a visible stride.
            else if (driver.Side==Team.Side || stride>.3f) driver.AllowCrossing(along,seconds);
        }

        bool ChooseShoulder(Battlefield map,RoadUser driver,float along,float side,bool walking,float sign,float eyeAt)
        {
            var nav=map.Routes;
            var axis=driver.TravelAxis;
            var across=Vector2.Perpendicular(axis);
            // A stopped friendly driver can wait while an idle teammate
            // clears the nose. Probe a diagonal exit too when a wall or
            // another vehicle blocks the perpendicular step.
            bool held=!walking && driver.Moving && driver.Parked && driver.Speed<.05f &&
                driver.Side==Team.Side && along>0 && Mathf.Abs(side)<driver.BrakingWidth;
            // A unit can end up beside a new wall. When
            // there is still space ahead of the bumper, step diagonally
            // out of the recess before the driver closes that gap.
            bool recess=!walking && driver.Moving && driver.Side==Team.Side &&
                along>driver.HalfLength+1.5f && Mathf.Abs(side)<driver.BrakingWidth;
            for (int attempt=0;attempt<(held || recess ? 8 : 4);attempt++,sign=-sign)
            {
                float gap=side*sign;
                if (gap<0 && !held && (Mathf.Abs(along)<4.8f || Mathf.Abs(side)>1.5f)) continue;
                float error=Mathf.Max(attempt%4<2 ? 2.45f : 1.8f,driver.Half.y+Skirmish.BodyGap*.5f)-gap;
                var outward=across*sign;
                var edge=Position+outward*Mathf.Max(0,error);
                if (recess && attempt>=4)
                {
                    edge-=axis;
                    if (BlockingHull(Position,edge,nav)!=null) continue;
                    outward=(edge-Position).normalized;
                }
                else if (held)
                {
                    // Stay ahead of the actual hull when crossing its front.
                    float forward=attempt>=4 ? 1 : 0;
                    if (gap<0) forward=Mathf.Max(forward,driver.HalfLength+.35f-along);
                    edge+=axis*forward;
                    if (BlockingHull(Position,edge,nav)!=null) continue;
                    outward=(edge-Position).normalized;
                }
                if (!nav.OpenSegment(Position,edge,Travel.Foot)) continue;
                if (walking)
                {
                    var exit=edge+axis*(Vector2.Dot(Leg,axis)>0 ? 2 : -2);
                    if (!nav.OpenSegment(edge,exit,Travel.Foot) || Occupied(map,driver,edge,exit,eyeAt)) continue;
                }
                shoulder=outward;
                shoulderError=error;
                return true;
            }
            return false;
        }

        int laneTick, laneRevision;
        Vector2 laneAim, laneEnd;
        MarchGround laneGround;

        // Bias a short stretch of an already passable leg. Keep the original
        // corners, endpoint, congestion bypasses and formation assignments.
        Vector2 MarchHeading(Battlefield map,int tick,Vector2 end,Vector2 forward,float distance,MarchGround ground)
        {
            // Following one continuous wall trips the side probes too. Keep
            // following its clear edge while the other side is still open.
            if (ground==MarchGround.Direct || distance<4 || InPassage && ground!=MarchGround.Cover || tick<detourAt ||
                confined>35 || Headway<.65f || Steering.sqrMagnitude>1) return forward;
            int revision=map.Routes.RevisionOf(Travel.Foot);
            if (tick>=laneTick || end!=laneEnd || ground!=laneGround || revision!=laneRevision)
            {
                laneRevision=revision;
                laneTick=tick+7+Key%3;
                laneEnd=end;
                laneGround=ground;
                float lead=Mathf.Min(6,distance*.55f);
                var straight=Position+forward*lead;
                var across=Vector2.Perpendicular(forward);
                laneAim=straight;
                if (InPassage && !map.Routes.Free(Position+across*1.65f,Travel.Foot) &&
                    !map.Routes.Free(Position-across*1.65f,Travel.Foot)) return forward;
                float best=0;
                float ceiling=ground==MarchGround.Road ? 1.85f : 1.35f*1.85f;
                bool directional=ground==MarchGround.Cover && tick<alarmUntil;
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
                    if (directional && !CoveredHere(map,point,tick,onFloor)) continue;
                    score+=GroundScore(map,point+probe,ground,out _)*.5f;
                    score+=GroundScore(map,point-probe,ground,out _)*.35f;
                    score-=penalty;
                    if (score<=best || (i!=0 && (!map.Routes.OpenSegment(Position,point,Travel.Foot) ||
                        !map.Routes.OpenSegment(point,end,Travel.Foot)))) continue;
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
                        if (extra>run*(1-1/1.12f) ||
                            !map.Routes.OpenSegment(Position,join,Travel.Foot) ||
                            !map.Routes.OpenSegment(join,join+forward*run,Travel.Foot) ||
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
            if (ground==MarchGround.Road)
            {
                onFloor=false;
                return map.OnRoad(p) ? 1 : 0;
            }
            if (map.Sheltered(p,out onFloor,Team.Side)) return 1.35f;
            return map.NearBarrier(p) ? 1 : 0;
        }

        // Take a short, reversible first step while A* still owns its original
        // start cell. Never round a blind corner before we know the first leg.
        void StartFootOrder(Routes nav)
        {
            var direction=(footEnd-Position).normalized;
            Facing=Rotate(Facing,Mathf.Clamp(Vector2.SignedAngle(Facing,direction),-9,9));
            // Replans often mean the direct way is already jammed.
            if (!startingOrder) return;
            float speed=Mathf.Min(1,Team.Speed)*Headway;
            Velocity=Vector2.MoveTowards(Velocity,direction*speed,9*Skirmish.Step);
            var step=Vector2.MoveTowards(Position,footEnd,Velocity.magnitude*Skirmish.Step);
            if ((step-footStart).sqrMagnitude>1 || OutsideHull(step,nav)!=step ||
                !nav.OpenSegment(Position,step,Travel.Foot) || !nav.OpenSegment(step,footStart,Travel.Foot))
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
            int phase=tick+Key%31;
            int interval=24+Key%13;
            float Sample(int index)
            {
                uint bits=unchecked((uint)(index*73856093+Key*19349663));
                bits=unchecked((bits^(bits>>16))*0x45d9f3bu);
                return ((bits>>16)&255)/127.5f-1;
            }
            int i=phase/interval;
            return Mathf.SmoothStep(Sample(i),Sample(i+1),(phase%interval)/(float)interval);
        }

        internal bool FaceWork(Battlefield map,Vector2 toward)
        {
            float angle=Vector2.SignedAngle(Facing,toward);
            float step=Team.Vehicle.PivotRate*Skirmish.Step;
            if (Mathf.Abs(angle)<step) return true;
            float yaw=Mathf.Clamp(angle,-step,step);
            var next=Rotate(Facing,yaw);
            if (map.Routes.WreckStep(Driver,Position,Facing,Position,next))
            {
                Facing=next;
                Turn=yaw/step;
            }
            return false;
        }

        internal void TurnOnFoot(Vector2 forward)
        {
            if (forward.sqrMagnitude<.001f) return;
            if (Facing.sqrMagnitude<.5f) { Facing=forward.normalized; return; }
            float change=Vector2.SignedAngle(Facing,forward);
            float limit=Skirmish.Step*(Stance==Stance.Prone ? 145 : 285);
            Turn=Mathf.Lerp(Turn,Mathf.Clamp(change/55,-1,1),.29f);
            Facing=Rotate(Facing,Mathf.Clamp(change,-limit,limit));
        }

        internal bool CanBound => LastOrder==Team.LastOrder && Duty==Duty.Moving && Walking &&
            !pendingFoot && !Inside && Health==Condition.Fit && !Pinned;
        bool Covering => Team.Overwatch && (Slot%2==Team.Bound || Team.Relief==this) && CanBound;

        bool Coast(Battlefield map)
        {
            var coast=Position+Velocity*Skirmish.Step;
            if (!map.Routes.OpenSegment(Position,coast,Travel.Foot)) return false;
            coast=OutsideHull(coast,map.Routes);
            if (!KeepsTrench(map,coast)) return false;
            Position=coast;
            return true;
        }

        void Brace(Battlefield map,Vector2 toward)
        {
            var nav=map.Routes;
            if (Team.OrderedStance==null && Stance==Stance.Stand) Stance=Stance.Crouch;
            TurnOnFoot(toward);
            if (Velocity==Vector2.zero) return;
            Velocity=Vector2.MoveTowards(Velocity,Vector2.zero,9*Skirmish.Step);
            var step=OutsideHull(Position+Velocity*Skirmish.Step,nav);
            if (KeepsTrench(map,step) && nav.OpenSegment(Position,step,Travel.Foot)) Position=step;
            else Velocity=Vector2.zero;
        }

        // Keep a clear leg round a recently spotted vehicle, even after
        // recovering from the initial alarm. Never replace the ordered goal.
        bool BlockedByArmor(Routes nav,int tick)
        {
            var toward=armorAt-Position;
            var next=steps[cursor];
            if (toward.sqrMagnitude>18*18 || Vector2.Dot(next-Position,toward)<=0 ||
                Battlefield.DistanceToLine(armorAt,Position,next)>=9) return false;
            // A vehicle can occupy an intermediate corner. Rejoin one leg
            // later only if both sides of the replacement are walkable.
            bool skip=(next-armorAt).sqrMagnitude<=12*12 && cursor+1<steps.Count;
            if (skip) next=steps[cursor+1];
            if (!FollowingTrench && tick>=detourAt && (next-armorAt).sqrMagnitude>12*12)
            {
                var side=Vector2.Perpendicular(toward.normalized)*14;
                if (Vector2.Dot(next-armorAt,side)<0) side=-side;
                detourAt=tick+12;
                for (int i=0;i<2;i++,side=-side)
                {
                    var via=armorAt+side;
                    if (Battlefield.DistanceToLine(armorAt,via,next)<9 ||
                        !nav.OpenSegment(Position,via,Travel.Foot) || !nav.OpenSegment(via,next,Travel.Foot)) continue;
                    if (skip) steps[cursor]=via;
                    else steps.Insert(cursor,via);
                    tailCursor=-1;
                    detourAt=tick+100;
                    return false;
                }
            }
            // No safe way round yet. Keep observing without running a path
            // search every tick or marking a deliberate pause as a jam.
            return toward.sqrMagnitude<12*12;
        }

        void Shuffle(Battlefield map,Vector2 prior,Vector2 steering)
        {
            var nav=map.Routes;
            var step=Vector2.MoveTowards(Vector2.ClampMagnitude(prior,.7f),
                Vector2.ClampMagnitude(steering*.5f,.7f),5*Skirmish.Step);
            var shuffle=OutsideHull(Position+step*Skirmish.Step,nav);
            Velocity=Vector2.zero;
            if (!KeepsTrench(map,shuffle) || !nav.OpenSegment(Position,shuffle,Travel.Foot)) return;
            Velocity=Vector2.ClampMagnitude((shuffle-Position)/Skirmish.Step,.7f);
            Position=shuffle;
        }

        void TravelStep(Battlefield map,int tick)
        {
            if (tick<Team.PackUntil || Driver is { WaitingForBank:true }) { Velocity=Vector2.zero; return; }
            var nav = map.Routes;
            var mode = Team.Stats.Travel;
            if (!trenchRoute && Walking && (Duty==Duty.Moving && OwnPost ||
                Duty is Duty.Assisting or Duty.Carrying)) RejoinTrench(map);
            if (AwaitingFootRoute())
            {
                if (!AwaitingPostRoute) StartFootOrder(nav);
                return;
            }
            if (Walking && Duty==Duty.Moving && RunningErrand && (tick+Key)%Production.TicksPerSecond==0 && nav.Spare &&
                triedTrench!=(map.Cuts.Count,nav.RevisionOf(mode)) && RunnerRoute(map,destination))
                plannedAt=triedTrench.foot;
            bool walking = Walking;
            int revision = walking ? nav.RevisionOf(mode) : plannedAt;
            if (plannedAt != revision && nav.Spare)
            {
                plannedAt = revision;
                Vector2 from = Position;
                for (int i=cursor; i<steps.Count; ++i)
                {
                    if (!nav.OpenSegment(from,steps[i],mode))
                    {
                        Route(map,destination,Duty);
                        if (pendingFoot) return;
                        walking = Walking;
                        break;
                    }
                    from = steps[i];
                }
            }
            if (!walking)
            {
                confined=0;
                var prior=Velocity;
                Velocity = Vector2.zero;
                Turn *= .79f;
                if (Duty == Duty.SeekingShelter)
                {
                    // A free-standing unit has no order to return to its spawn
                    // point. Even an initial deployment can be interrupted, so
                    // preserve its goal until the journey has actually finished.
                    if (LastOrder==0 && interruptedOrder!=LastOrder && Team.Work==null &&
                        Team.Garrison==null && !Serving && Errand==0) Goal=Position;
                    Duty = Duty.Resting;
                    RestUntil = Mathf.Max(RestUntil,tick+94);
                }
                else if (Duty == Duty.Moving || Duty == Duty.Returning)
                {
                    if (mode==Travel.Foot && tick<alarmUntil) face=(danger-Position).normalized;
                    else if (!Stalled && (mode==Travel.Foot ||
                        (LastOrder==Team.LastOrder && LastOrder==Team.ArrivalOrder &&
                         Duty==Duty.Moving && (Goal-Position).sqrMagnitude<1))) face=Team.Heading;
                    Duty = Duty.Waiting;
                }
                if (Duty == Duty.Working || Inside || Team.Work!=null) face = Vector2.zero;
                // Traffic was sampled before radio delivery. Recheck permission
                // here and never carry a request across a new journey.
                if (wayAt==tick && mode==Travel.Wheel && CanStepAside(tick))
                {
                    wayAt = -1;
                    // It parks on the shoulder, backing towards the other driver
                    // if it must, else going on ahead of them, and stays there.
                    if ((nav.PullOver(Position,wayFor,out _,out var shoulder) || nav.PullOver(Position,-wayFor,out _,out shoulder)) &&
                        (shoulder-Position).sqrMagnitude > 1)
                    {
                        Goal = shoulder;
                        Route(map,shoulder,Duty.Moving);
                        return;
                    }
                }
                // Keep the order through a temporary obstruction. Stagger
                // retries and back off, even when the next search fails.
                if (Stalled && (heldDuty==Duty.Moving || heldDuty==Duty.Returning) &&
                    tick-stalledAt > 40+40*retries+Key%17 && nav.Spare && Duty == Duty.Waiting)
                {
                    retries=Mathf.Min(5,retries+1);
                    stalledAt=tick;
                    if (!Route(map,destination,heldDuty)) Stalled=true;
                    return;
                }
                if (mode==Travel.Foot && tick<glanceUntil && Target==null)
                    TurnOnFoot(danger-Position);
                else if (mode==Travel.Wheel && !Tracked)
                {
                    // Already at the stop. Keep the bearing through a crossing
                    // or an agreed pass, but settle here if the turn is boxed in.
                    if (Headway<=0 && Driver is { Parked:true, Waiting:false } &&
                        (Driver.Behind is { Parked:true } || Driver.HeldBy is { Walking:false })) face=Vector2.zero;
                    if (face==Vector2.zero) wheels=default;
                    else if (Headway>0 && Driver?.Waiting!=true)
                    {
                        var from=Position;
                        float current=prior.magnitude;
                        if (!wheels.Park(nav,Driver,ref Position,ref Facing,ref current,face,Axles,ServiceBrake,out float yaw))
                            face=Vector2.zero;
                        Velocity=(Position-from)/Skirmish.Step;
                        Turn=Mathf.Lerp(Turn,yaw/(56*Skirmish.Step),.3f);
                    }
                }
                else if (face != Vector2.zero)
                {
                    // Turn, in a few steps, to face the way the order pointed.
                    float turn = Vector2.SignedAngle(Facing,face);
                    float limit=mode==Travel.Wheel ? 48*Skirmish.Step : 9;
                    float stepTurn=Mathf.Clamp(turn,-limit,limit);
                    var turned=Rotate(Facing,stepTurn);
                    if (mode==Travel.Wheel && !nav.WreckStep(Driver,Position,Facing,Position,turned)) return;
                    Facing=turned;
                    if (mode==Travel.Wheel) Turn=Mathf.Lerp(Turn,stepTurn/limit,.3f);
                    if (Mathf.Abs(turn)<limit) face=Vector2.zero;
                }
                // Shuffle off anyone standing on the same spot, and clear of a
                // vehicle's path.
                // A turning corner can catch a stationary person before
                // there's room for a full sidestep. Slide also handles a
                // zero-length step and finds the closest open edge.
                if (mode==Travel.Foot && Duty!=Duty.Recovering &&
                    (Steering.sqrMagnitude>.0004f || HullGap<25 && BlockingHull(Position,Position,nav)!=null))
                    Shuffle(map,prior,Steering);
                return;
            }

            // A file stalled in front of a queued teammate must clear
            // together. Sidestepping just the first walker lets the next
            // one fill the gap before the driver can move. After an extended
            // stop, keep the shoulder clear between successive walkers.
            bool queued=HullGap<36 && hull.Still>=160;
            if (mode==Travel.Foot && Duty==Duty.Moving && !Team.Holding && Team.Work==null &&
                HullGap<36 && hull.Moving && hull.Speed<.25f && hull.Side==Team.Side &&
                (queued || hull.HeldBy!=null && (Delayed || Velocity.sqrMagnitude<=.5f)))
            {
                var offset=Position-hull.At;
                var axis=hull.TravelAxis;
                float along=Vector2.Dot(offset,axis), side=Vector2.Dot(offset,Vector2.Perpendicular(axis));
                if (along>0 && Mathf.Abs(side)<(queued ? Mathf.Max(2.1f,hull.BrakingWidth) : hull.BrakingWidth) &&
                    map.ClearViewAt(Position,SightGround(map,Position)+Team.Stats.Eye,hull.At,hull.EyeAt(map)) &&
                    ChooseShoulder(map,hull,along,side,false,Mathf.Sign(side),float.NaN))
                {
                    Shuffle(map,Velocity,shoulder*(shoulderError*2.3f));
                    if (Velocity!=Vector2.zero) return;
                }
            }

            if (WaitingAtField(tick)) return;
            // An agreed stop is not a failed route. Keep the wheel still and
            // don't discard the shoulder leg while waiting for a long pass.
            if (mode==Travel.Wheel && Driver?.Waiting==true && Driver.Still<400)
            {
                Velocity=Vector2.zero;
                Turn*=.79f;
                return;
            }
            if (mode==Travel.Foot && PauseToAim(tick))
            {
                Brace(map,Target==null ? ShotFacing : LookFacing);
                return;
            }
            if (mode==Travel.Foot && Duty==Duty.Moving && ArmorAlert(tick) && BlockedByArmor(nav,tick))
            {
                Brace(map,armorAt-Position);
                return;
            }
            float remaining=Remaining(out var measuredLeg,out float legLength);
            // A handover is deliberate. Freeze both congestion clocks while
            // covering, without losing any real delay from the previous leg.
            if (Covering && !Withdrawing(tick) && remaining>6)
            {
                var watch=tick<alarmUntil ? danger : RecentReport(tick)?.Position ?? steps[cursor];
                Brace(map,watch-Position);
                return;
            }
            // Count progress around bends as well as towards the goal. Shuffling
            // back and forth or reissuing the same order must not restart the clock.
            var toGoal=destination-Position;
            float direct=toGoal.Equals(measuredLeg) ? legLength : toGoal.magnitude;
            float goalShift=(destination-progressGoal).sqrMagnitude;
            if (confined==0 || goalShift>225)
            {
                progressGoal=destination;
                closestGoal=direct;
                shortestRoute=remaining;
                confined=0;
            }
            // A goal nudged a few metres (a commander refining a flank or a
            // staging point) is the same errand: measure progress from the new
            // point but keep the clock, or a stuck vehicle never reports.
            else if (goalShift>1)
            {
                progressGoal=destination;
                closestGoal=direct;
                shortestRoute=remaining;
            }
            else if (direct<closestGoal-1 || remaining<shortestRoute-1)
            {
                closestGoal=Mathf.Min(closestGoal,direct);
                shortestRoute=Mathf.Min(shortestRoute,remaining);
                confined=0;
            }
            ++confined;
            if (mode==Travel.Foot && confined>=30 && Blocker!=null && tick>=nextBypass && tick>=detourAt &&
                (FollowingTrench || (Duty==Duty.Moving || Duty==Duty.Returning) &&
                    (steps[cursor]-Position).sqrMagnitude>2.25f))
                StepAround(map,tick);
            if (confined>=100) independentUntil=tick+140;
            // A blocked formation typically hits its retry threshold together.
            // Spread discretionary foot retries across four ticks (<=150 ms).
            if ((confined>=100 || stall>=80) && tick>=nextReplan && tick>=detourAt && nav.Spare &&
                (mode!=Travel.Foot || ((tick+Key)&3)==0))
            {
                nextReplan=tick+80+Key%13;
                // Held by someone down in the road or a vehicle that doesn't
                // move: a fresh plan would lead straight back into it.
                if (mode==Travel.Wheel && Driver?.HeldBy is { } body) PassVehicle(nav,body.Position,Facing,tick,true);
                // Shallow contact can be beside or behind the driver, outside its forward lane.
                else if (mode==Travel.Wheel && WreckContact!=null && !WreckContact.WreckExpired(tick))
                    PassVehicle(nav,WreckContact.Position,WreckContact.Facing,tick);
                // A vehicle under way but queued as long holds the road as a
                // parked one: pass it too, rather than replan back behind it.
                else if (mode==Travel.Wheel && Driver?.Behind is { Parked:true } parked)
                    PassVehicle(nav,parked.At,parked.Facing,tick);
                else if (mode!=Travel.Wheel || !detourFound || tick>=detourAt+100 || Driver is not { Still:<40 })
                {
                    // Replanning mid-pivot can put the cell centre just passed
                    // back at the front of the route, forcing a second U-turn.
                    bool pivot=mode==Travel.Wheel && Tracked && cursor>0 &&
                        (Position-steps[cursor-1]).sqrMagnitude<1 && nav.OpenSegment(Position,steps[cursor],mode);
                    if (!pivot && !CorrectingBayTurn) Replan(map);
                }
                if (!Walking || pendingFoot) return;
            }
            if (confined>=200 && Duty==Duty.SeekingShelter)
            {
                steps.Clear();
                Velocity=Vector2.zero;
                Duty=Duty.Resting;
                RestUntil=Mathf.Max(RestUntil,tick+50);
                return;
            }
            if ((confined>=400 || mode==Travel.Wheel && Driver is { Still:400 }) &&
                (Duty==Duty.Moving || Duty==Duty.Returning))
            {
                steps.Clear();
                heldDuty=Duty;
                Stalled=true;
                stalledAt=tick;
                Velocity=Vector2.zero;
                Duty=Duty.Waiting;
                return;
            }
            // Progress is the route left getting shorter than it has been. With
            // none for 4 s plan again; near a crowded end point call it arrived;
            // after 20 s pause and report the obstruction.
            // StepAround and Replan invalidate tailCursor when they change the path.
            float left = tailCursor == cursor ? remaining : Remaining();
            if (left < bestGap-.6f) { bestGap = left; stall = 0; }
            // Walkers in a queue get twice as long before giving up.
            else if ((mode != Travel.Foot || (Headway >= .6f && Steering.sqrMagnitude <= 1) ||
                     (tick+Key)%2 == 0) && ++stall >= 60)
            {
                // Within a few lengths of the spot and held by something that
                // isn't moving off it (a vehicle parked or stuck there, someone
                // down in the road): park here, short of it.
                // A failed detour can leave a long bend to a nearby stop.
                // Retrying the same route cannot open an occupied stop.
                if (mode == Travel.Wheel && (Duty == Duty.Moving || Duty == Duty.Returning) &&
                    (Driver?.Behind is { Parked:true } || Driver?.HeldBy is { Mobile:false }) &&
                    (left<20 || direct<20 && !detourFound && detourTried>=0 &&
                        (direct<2*Driver.HalfLength || Driver.BlockedStop(destination))))
                {
                    steps.Clear();
                    Velocity = Vector2.zero;
                    Duty = Duty.Waiting;
                    // Arrived short of the spot: an outcome the order reports.
                    Short = true;
                    if (HasTeamOrder && Team.Leader==this && Team.Reply==OrderReply.Acknowledged &&
                        Team.Accepted.Kind is Intent.Move or Intent.Supply)
                    {
                        Team.Respond($"Stopped {(Goal-Position).magnitude:F0} m short: road blocked",OrderReply.Short);
                        Team.NextReport=tick;
                    }
                    return;
                }
                // A multi-point turn can take several seconds without
                // shortening the route. Let it finish on a clear approach.
                if ((mode!=Travel.Wheel || Tracked || Headway<.05f) &&
                    !FollowingTrench && !(Duty==Duty.Moving && TrenchDuty) && (Duty!=Duty.SeekingShelter || Sheltered) &&
                    (left < 1.6f || (cursor==steps.Count-1 && stall >= 100 && left < 4.5f)) &&
                    nav.OpenSegment(Position,steps[steps.Count-1],mode))
                {
                    steps.Clear();
                    Velocity = Vector2.zero;
                    if (Duty == Duty.Moving || Duty == Duty.Returning) Duty = Duty.Waiting;
                    return;
                }
                if (stall >= 400)
                {
                    steps.Clear();
                    Velocity = Vector2.zero;
                    heldDuty=Duty;
                    Stalled = true;
                    stalledAt = tick;
                    if (Duty == Duty.Moving || Duty == Duty.Returning) Duty = Duty.Waiting;
                    return;
                }
            }

            // Held a metre short of the spot: that is arriving.
            if (mode == Travel.Wheel && Headway < .05f && left < 1.6f && nav.OpenSegment(Position,steps[steps.Count-1],mode))
            {
                steps.Clear();
                Velocity = Vector2.zero;
                if (Duty == Duty.Moving || Duty == Duty.Returning) Duty = Duty.Waiting;
                return;
            }
            // Cut corners whenever the waypoint after next is in clear sight, so
            // a borrowed or grid-shaped path straightens out as people walk it.
            if (mode==Travel.Foot && !FollowingTrench && runnerCut==null && tick>=detourAt && cursor+1<steps.Count &&
                ((steps[cursor]-Position).sqrMagnitude<6 || (tick+Key)%5==0) &&
                nav.Cruise(Position,steps[cursor+1],mode) &&
                (detourAt==0 || nav.ParkedClear(Position,steps[cursor+1],mode))) ++cursor;
            Vector2 next = steps[cursor], delta = next-Position;
            // A detour can replace the leg without advancing the cursor.
            float distance=delta.Equals(measuredLeg) ? legLength : delta.magnitude;
            bool final = cursor == steps.Count-1;
            bool sneaking=Sneaking(tick);
            if (mode==Travel.Foot && Health==Condition.Fit && !Pinned && !Sheltered && !InPassage &&
                patient==null && Helper==null && Duty is Duty.Moving or Duty.SeekingShelter or Duty.Returning &&
                (Stance!=Stance.Prone || Duty==Duty.SeekingShelter || Withdrawing(tick)))
            {
                if (!sneaking && (!Team.OrderedStance.HasValue || !CanSetPosture)) Stance=Stance.Stand;
                // A distant squad report can schedule handovers without
                // forcing every moving member into a sprint.
                rushing=!sneaking && left>2 && (tick<pressureUntil ||
                    tick<alarmUntil && (Team.Overwatch && CanBound || Duty==Duty.SeekingShelter));
            }
            float run=RunEffort;
            float speed = (Team.Speed+RunBonus*run)*PersonalPace*(1-Fatigue*.3f);
            if (tick<SlowedUntil) speed*=.4f;
            if (sneaking || Team.OrderedStance==Stance && CanSetPosture)
                speed *= Stance==Stance.Prone ? .27f : Stance==Stance.Crouch ? .63f : 1;
            else if (Stance==Stance.Prone && tick<lowUntil && !Pinned)
                speed *= .27f;
            if (Health == Condition.Injured) speed *= .48f;
            if (Duty == Duty.Carrying) speed *= .53f;
            if (Duty == Duty.SeekingShelter && Health == Condition.Fit && run==0) speed *= 1.24f;
            if (Pinned && !Withdrawing(tick)) speed *= .35f;
            if (mode == Travel.Wheel)
            {
                Drive(map,next,distance,final,Crew.DriverHurt ? speed*.55f : speed,tick);
                return;
            }
            var heading = distance > .0001f ? delta/distance : Facing;
            bool marching=Duty==Duty.Moving && OnMarch;
            if (marching && !FollowingTrench)
            {
                var ground=sneaking || UnderFire(tick) || HasNews(tick) || Target!=null || Team.Overwatch
                    ? MarchGround.Cover : Team.PreferredGround;
                heading=MarchHeading(map,tick,next,heading,distance,ground);
                if (ground==MarchGround.Road && map.OnRoad(Position)) speed*=1.12f;
            }
            // Keep the lane choice current while waiting. Braking uses only the incoming stride.
            if (WaitingForTraffic || Headway<.3f && Steering.sqrMagnitude<.12f && distance>1)
            {
                Velocity=Vector2.MoveTowards(Velocity,Vector2.zero,12*Skirmish.Step);
                Coast(map);
                return;
            }
            // Let the feet catch up to a turn before opening the stride.
            // A rear glance or a contact behind can mean a few back steps.
            var facing=Target!=null && Duty!=Duty.SeekingShelter ? LookFacing : Facing;
            if (Vector2.Dot(heading,facing)<0) speed=Mathf.Min(speed,2.35f);
            float slope=Mathf.Abs(map.PhysicalHeight(Position+heading*.62f)-map.PhysicalHeight(Position));
            speed*=Mathf.Lerp(1,.46f,Mathf.InverseLerp(.12f,.82f,slope));
            Vector2 desired = heading*speed;
            if (Marching && marching &&
                !InPassage && distance>2 && tick>=independentUntil && tick>=detourAt)
            {
                float blend=Mathf.InverseLerp(2,7,distance);
                // The formation already corrects distance along the route.
                // Preserve some of each walker's stride even on a clear road.
                float pace=MarchPace/Mathf.Lerp(1,PersonalPace,.6f)+.12f*PaceVariation(tick);
                if (tick<catchUpUntil && Health==Condition.Fit && Fatigue<.75f &&
                    Headway>.9f && Steering.sqrMagnitude<.1f && left>7)
                    pace=Mathf.Max(pace,1.25f);
                desired*=Mathf.Lerp(1,Mathf.Clamp(pace,.42f,1.4f),blend);
                if (Steering.sqrMagnitude<1 && Headway>.7f)
                    desired+=MarchSide*blend;
            }
            if (!final && distance<2.6f)
            {
                var outgoing=(steps[cursor+1]-next).normalized;
                float bend=1-Vector2.Dot(heading,outgoing);
                desired*=1-Mathf.Min(.53f,bend*.43f)*(1-distance/2.6f);
            }
            if (Duty==Duty.Moving) desired*=Headway;
            desired += Steering*Mathf.Clamp01(distance);
            // Square off a diagonal crossing at the bonnet. Preserve the
            // stride across the road without walking into the stopped vehicle.
            if (CrossingFront!=null)
            {
                var axis=CrossingFront.Facing;
                desired-=axis*Mathf.Min(0,Vector2.Dot(desired,axis));
            }
            if (passing!=null)
            {
                // Correct just the inward component, including formation
                // pull. Keep walking along the route while moving aside.
                float outward=Mathf.Min(2.6f,shoulderError/Mathf.Max(1/2.8f,shoulderTime));
                desired+=shoulder*Mathf.Max(0,outward-Vector2.Dot(desired,shoulder));
            }
            if (stopShort<float.PositiveInfinity)
                desired=Vector2.ClampMagnitude(desired,Mathf.Sqrt(2*7*stopShort));
            // Don't stack the road and catch-up bonuses into an
            // unplayably fast sprint. Bound the fallback step as well.
            if (run>0) speed=Mathf.Min(speed,6.4f);
            desired = Vector2.ClampMagnitude(desired,run>0 ? Mathf.Min(speed*1.4f,6.4f) : speed*1.4f);
            var incoming=Velocity;
            // Take shorter steps while pivoting into an ordinary move.
            // Intentional backsteps while watching a contact keep their pace.
            bool relaxed=marching && Target==null && tick>=glanceUntil && !UnderFire(tick);
            if (relaxed && !InPassage)
            {
                float turn=Vector2.Dot(heading,Facing);
                if (turn<.6f) desired=Vector2.ClampMagnitude(desired,Mathf.Lerp(.48f,speed,Mathf.InverseLerp(-.8f,.6f,turn)));
            }
            float acceleration=relaxed && run==0 && !InPassage && incoming.sqrMagnitude<desired.sqrMagnitude ? 6 : 9;
            if (final)
            {
                // Start braking a stride out. Allow for the whole tick spent
                // at the new speed, so the last step lands without a snap.
                float brake=relaxed ? 5 : acceleration;
                float halfStep=brake*Skirmish.Step*.5f;
                desired=Vector2.ClampMagnitude(desired,Mathf.Sqrt(2*brake*distance+halfStep*halfStep)-halfStep);
            }
            Velocity = Vector2.MoveTowards(Velocity,desired,acceleration*Skirmish.Step);
            var candidate = Position+Velocity*Skirmish.Step;
            bool reached=distance < Mathf.Max(final ? .013f : .055f,Velocity.magnitude*Skirmish.Step) &&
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
                float budget=acceleration*Skirmish.Step-(incoming-axis*along).magnitude;
                if (budget<=0)
                {
                    Velocity=Vector2.MoveTowards(incoming,Vector2.zero,acceleration*Skirmish.Step);
                    if (!Coast(map)) Velocity=Vector2.zero;
                    return;
                }
                float stride=Mathf.MoveTowards(along,speed*(InPassage ? Headway : 1),budget);
                candidate = Vector2.MoveTowards(Position,next,stride*Skirmish.Step);
                if (!nav.OpenSegment(Position,candidate,mode) || !KeepsTrench(map,candidate))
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
            if (HullGap<36)
            {
                var clear=OutsideHull(candidate,nav);
                if (clear!=candidate && !KeepsTrench(map,clear)) clear=Position;
                // Pressed against a parked vehicle in the way: walk round it.
                if (!FollowingTrench && clear!=candidate && (clear-Position).sqrMagnitude<.0004f && tick>=detourAt)
                {
                    detourAt=tick+40;
                    RoundHull(nav,hull);
                }
                candidate=clear;
            }
            if (reached && candidate==next)
            {
                ++cursor;
                if (runnerCut is {} link)
                {
                    if (next==link.entry) trenchRoute=true;
                    if (next==link.exit) { trenchRoute=false; runnerCut=null; }
                }
            }
            Velocity = (candidate-Position)/Skirmish.Step;
            // A push out of a vehicle's way is not a stride: kept as velocity
            // it would slide the walker on at that speed for several ticks.
            Velocity = Vector2.ClampMagnitude(Velocity,speed*1.4f);
            Position = candidate;
            if (Velocity.sqrMagnitude < .001f) return;
            TurnOnFoot(tick<glanceUntil && Target==null && patient==null ? danger-Position : Velocity);
        }

        static Vector2 Rotate(Vector2 v,float degrees)
        {
            float r = degrees*Mathf.Deg2Rad;
            return (v*Mathf.Cos(r)+Vector2.Perpendicular(v)*Mathf.Sin(r)).normalized;
        }

        // A driver held up behind this parked vehicle asked it to pull over,
        // out of the lane they are driving along.
        Vector2 wayFor;
        int wayAt=-1;
        internal void MakeWay(Vector2 lane,int tick)
        {
            wayFor=lane;
            wayAt=tick;
        }

        System.Collections.Generic.List<Vector2> bypass;
        int detourTried=-1;
        bool detourFound;
        Vector2 detourCenter;
        internal bool DetourFailed(int tick) => detourTried==tick && !detourFound;
        internal RoadUser Driver;
        // Where the driver is heading: past a waypoint less than a metre off,
        // which says nothing about the way on.
        internal bool Crosses(RoadUser wreck) => Walking && wreck.AcrossLane(Position,steps,cursor,Sight);
        internal Vector2 RoadTarget => !Walking ? Position : reversePoint==steps[cursor] || Driver?.ReverseStop==steps[cursor] ? steps[cursor] :
            RoadUser.LaneTarget(Position,steps,cursor);
        internal void BackOut(Vector2 back)
        {
            if (Tracked) reversePoint=back;
            Driver.ReverseStop=back;
            steps.Insert(cursor,back);
            tailCursor=-1;
        }

        internal void PullOver(Vector2 turn,Vector2 shoulder,Vector2 rejoin)
        {
            steps.Insert(cursor,rejoin);
            steps.Insert(cursor,shoulder);
            if ((Position-turn).sqrMagnitude>.01f) steps.Insert(cursor,turn);
            tailCursor=-1;
        }
        internal void PassVehicle(Routes nav,Vector2 center,Vector2 axis,int tick,bool pedestrian=false,bool delivery=false)
        {
            // A new body still stops the driver immediately, but don't
            // replace a successful bypass mid-pivot every two seconds.
            if (!Walking || pendingFoot || !nav.DetourSpare || (tick<detourAt && (!pedestrian || detourFound))) return;
            if (Team.Stats.Human && Battlefield.DistanceToLine(center,Position,steps[cursor])>3.25f) return;
            detourAt=tick+40;
            detourTried=tick;
            detourFound=false;
            var approach=Team.Stats.Travel==Travel.Wheel && !Tracked && Driver!=null
                ? Driver.DetourStart(nav,center,pedestrian,TurnRadius) : Position;
            bool docking=Docking;
            if (docking && cursor+1>=steps.Count) return;
            int rejoin=steps.Count-(docking ? 2 : 1);
            if (!pedestrian && !Backing && Driver is { Still:>=40, Behind:not { Parked:false } } &&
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
            bool found=nav.Around(approach,steps[rejoin],center,axis,Team.Stats.Travel,bypass,pedestrian,Driver);
            if (!found && delivery && !Tracked && approach!=Position)
            {
                // A boxed-in destination must not trap the delivery too. Back off
                // and clear its fixed lane, keeping the original route for later.
                var across=Vector2.Perpendicular(axis);
                var offset=across*Mathf.Sign(Vector2.Dot(steps[cursor]-center,across))*
                    (Routes.WreckSize(Role.Hauler).y+Routes.WreckSize(Team.Role).magnitude+1);
                var end=center+axis*(Mathf.Sign(Vector2.Dot(Position-center,axis))*TurnRadius);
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
                for (int i=resume;i<steps.Count;i++) bypass.Add(steps[i]);
                if (approach!=Position) bypass.Insert(0,approach);
                // Avoid long detours around teammates already stepping aside.
                if (Team.Stats.Human && confined<160 ||
                    pedestrian && Driver?.HeldBy is { Mobile:true, Walking:true } walker && walker.Team.Side==Team.Side)
                {
                    var from=Position;
                    float length=0;
                    foreach (var leg in bypass) { length+=(leg-from).magnitude; from=leg; }
                    if (length>Remaining()+18) return;
                }
                detourFound=true;
                detourCenter=center;
                if (Tracked && approach!=Position) reversePoint=approach;
                if (delivery && !Tracked && approach!=Position) Driver.ReverseStop=approach;
                steps.Clear();
                steps.AddRange(bypass);
                cursor=0;
                tailCursor=-1;
                detourAt=tick+100;
                // Progress now counts along the way round, which is longer;
                // finding it again and again without moving is no progress.
                bestGap=Remaining();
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

        bool Docking => steps.Count!=0 && Team.Supply is { BaySite:not null, Bay:Vector2 bay } && steps[steps.Count-1]==bay;
        bool CorrectingBayTurn => wheels.BackingForTurn && Velocity!=Vector2.zero && Docking;
        WheelSteer wheels;
        Vector2? reversePoint;
        internal bool Backing => wheels.Reversing || reversePoint.HasValue && Walking && steps[cursor]==reversePoint;
        internal bool Aligning => Team.Stats.Travel==Travel.Wheel && !Walking && !Tracked && face!=Vector2.zero;
        AxleLayout Axles => Team.Vehicle.Axles;
        float TurnRadius => Tracked ? VehicleLibrary.TrackDetourRadius : Axles.Radius;
        internal float Rack => wheels.Rack;
        bool Tracked => Team.Vehicle?.Tracked==true;
        internal float Payload => Team.Role==Role.Hauler ? Mathf.Clamp01((float)Team.Reserve/Team.Capacity) : 0;
        internal (System.Collections.Generic.List<Vector2> path,int start) StreetPath => (steps,cursor);
        internal float ServiceBrake => Tracked ? VehicleLibrary.TrackBrake : Team.Role==Role.Hauler ? VehicleLibrary.TruckBrake(Payload) : VehicleLibrary.WheelBrake;

        internal Vector2 BrakePoint(Routes nav)
        {
            if (Team.Stats.Travel!=Travel.Wheel || !Walking || Velocity.sqrMagnitude<.16f) return Position;
            float distance=Mathf.Min(Remaining(),Routes.StoppingDistance(Velocity.magnitude,ServiceBrake));
            for (;distance>.1f;distance-=.25f)
            {
                var end=Position+Facing*(Backing ? -distance : distance);
                if (nav.OpenSegment(Position,end,Travel.Wheel)) return end;
            }
            return Position;
        }

        // Keep the next waypoint until a swept shortcut is actually clear.
        void Drive(Battlefield map,Vector2 next,float distance,bool final,float speed,int tick)
        {
            var nav = map.Routes;
            float current = Velocity.magnitude;
            float braking=ServiceBrake;
            // The traffic snapshot has now checked the rear lane. Back
            // straight off a blocked pivot before turning onto the detour.
            if (reversePoint.HasValue)
            {
                if (next==reversePoint && Vector2.Dot(next-Position,Facing)<0)
                {
                    if (Driver.Target!=next) { Velocity=Vector2.zero; return; }
                    float remaining=Vector2.Dot(Position-next,Facing);
                    float backPace=Headway==0 ? 0 : map.CrossingSpeed(Position,-Facing,Headway,true);
                    float limitBack=Routes.StopSpeed(remaining,braking,VehicleLibrary.TrackReverseSpeed*backPace);
                    float reverseSpeed=RoadUser.ChangeSpeed(current,limitBack,VehicleLibrary.TrackThrust,braking);
                    float reverse=Headway>0 ? Mathf.Min(remaining,reverseSpeed*Skirmish.Step) : 0;
                    var back=Position-Facing*reverse;
                    if (nav.OpenSegment(Position,back,Travel.Wheel) && nav.WreckStep(Driver,Position,Facing,back,Facing))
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
            // A wheeled driver needs room for the turning circle. Look
            // through clear samples, never through an agreed pull-over.
            bool tracked=Tracked;
            float lookAhead=tracked ? .75f : Axles.Radius;
            bool docking=Docking;
            while (!final && (!docking || cursor+2<steps.Count && !CorrectingBayTurn) && Driver?.YieldingTo==null && Driver?.ReverseStop!=next && distance<lookAhead &&
                (distance<.75f || !detourFound || tick>=detourAt || Battlefield.DistanceToLine(detourCenter,Position,steps[cursor+1])>=TurnRadius) &&
                wheels.CanSkip(nav,Position,Facing,next,steps[cursor+1]))
            {
                next=steps[++cursor];
                distance=(next-Position).magnitude;
                final=cursor==steps.Count-1;
            }
            if (docking && cursor+2==steps.Count && wheels.PullUp(nav,Driver,Position,Facing,current,next,steps[cursor+1],braking))
            {
                next=steps[++cursor];
                distance=(next-Position).magnitude;
                final=true;
            }
            if (distance<.045f && nav.OpenSegment(Position,next,Travel.Wheel))
            {
                ++cursor;
                if (final) Velocity=Vector2.zero;
                return;
            }
            // Headway caps both kinds of driver at zero in a stopped queue.
            // They can still turn or change gear without checking every bend.
            float pace=Headway==0 ? 1 : map.CrossingSpeed(Position,Backing ? -Facing : Facing,1,tracked);
            speed*=pace;
            float limit=Headway<=0 ? 0 : nav.RoadSpeed(steps,cursor,Position,speed,braking,tracked?1.9f:2.7f,
                docking && cursor+2==steps.Count,distance);
            if (!tracked)
            {
                var from=Position;
                float rateScale=Mathf.Lerp(56,26,current/8);
                var result=wheels.Step(nav,Driver,ref Position,ref Facing,ref current,next,final,Driver?.YieldingTo!=null,
                    Axles,Mathf.Min(limit,speed*Headway),Headway*pace,braking,out float yaw,bayRoute:docking);
                // Rolling through a three-point turn moves away from the bay
                // on purpose. A stationary truck still uses the stall timer.
                if (wheels.LiningUp && current>0)
                {
                    stall=confined=0;
                    bestGap=float.MaxValue;
                }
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
            float bend = Vector2.SignedAngle(Facing,next-Position);
            float steeringLimit=speed*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(6,56,Mathf.Abs(bend))));
            limit=Mathf.Min(limit,Mathf.Min(steeringLimit,speed*Headway));
            float decel=Headway<.6f ? VehicleLibrary.EmergencyBrake : braking;
            float nextSpeed=RoadUser.ChangeSpeed(current,limit,VehicleLibrary.TrackThrust,decel);
            current=Driver!=null ? Driver.CheckSpeed(current,nextSpeed,braking) : nextSpeed;
            float rate = Mathf.Lerp(Team.Vehicle.PivotRate,Team.Vehicle.MovingTurnRate,current/Team.Speed);
            // Brake along the current track before pivoting for a new order.
            float turn = Mathf.Abs(bend)>60 && current>.3f ? 0 : Mathf.Clamp(bend,-rate*Skirmish.Step,rate*Skirmish.Step);
            var heading=Rotate(Facing,turn);
            float travel=Headway==0 ? 0 : Mathf.Min(distance,current*Skirmish.Step);
            var candidate=Position+heading*travel;
            if (!nav.WreckStep(Driver,Position,Facing,candidate,heading))
            {
                Velocity=Vector2.zero;
                if (Driver.Behind is not { } wreck) return;
                // A rear corner can catch a wreck even with an open route ahead.
                // The sweep includes our starting pose. Only the wreck already touching
                // the tail can be in that sweep. WreckStep checks separation every tick.
                if (wreck.Wreck && Driver.Still>=40 && Driver.Speed<.05f && !Backing &&
                    Vector2.Dot(wreck.At-Position,Facing)<0)
                {
                    var ahead=Position+Facing*(Routes.WreckSize(Team.Role).magnitude+1);
                    if (Driver.CanReverse(nav,Position,ahead,wreck) && nav.WreckClear(Driver,ahead,Facing) &&
                        nav.OpenSegment(ahead,next,Travel.Wheel))
                    {
                        steps.Insert(cursor,ahead);
                        tailCursor=-1;
                        return;
                    }
                }
                PassVehicle(nav,wreck.At,wreck.Facing,tick);
                // A close wreck can catch the outer corner even on an
                // otherwise clear path. Do not pivot through it or move
                // backwards until the next traffic pass sees the new leg.
                if (current<.05f && Mathf.Abs(bend)>90 && Vector2.Dot(wreck.At-Position,Facing)>0 &&
                    Walking && !Backing)
                {
                    var clear=Position-Facing*Driver.HalfLength;
                    if (Driver.CanReverse(nav,Position,clear) && nav.WreckClear(Driver,clear,Facing))
                    {
                        reversePoint=clear;
                        steps.Insert(cursor,clear);
                        tailCursor=-1;
                    }
                }
                return;
            }
            Facing=heading;
            Turn = Mathf.Lerp(Turn,Mathf.Clamp(turn/(rate*Skirmish.Step),-1,1),.3f);
            if (!nav.OpenSegment(Position,candidate,Travel.Wheel) || !nav.OpenSegment(candidate,next,Travel.Wheel))
            {
                if (++jammed>4 && nav.Spare && !nav.OpenSegment(Position,next,Travel.Wheel)) { Replan(map); jammed=0; }
                Velocity=Vector2.zero;
                return;
            }
            jammed = 0;
            Velocity = (candidate-Position)/Skirmish.Step;
            Position = candidate;
            if (Position==next) ++cursor;
        }
    }
}
