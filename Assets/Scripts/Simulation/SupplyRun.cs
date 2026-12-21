using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Freight { Loading, Outbound, Unloading, Homebound, Blocked, Wrecked }

    // Cargo is credited at unloading. A broken route keeps the same truck and cargo
    // in the world until the road is traversable again.
    public sealed class SupplyRun
    {
        public const int Shipment = 20;
        public const int ReplacementTicks = 30*20;
        public int DamageTick { get; private set; } = -1;
        public bool Wrecked => State == Freight.Wrecked;
        public int ReplacementRemaining { get; private set; }
        public Freight State { get; private set; }
        public Vector2 Position { get; private set; }
        public Vector2 Previous { get; private set; }
        public Vector2 Facing { get; private set; } = Vector2.right;
        public int Deliveries { get; private set; }
        public int Cargo;
        internal bool InboundCargo => Cargo>0 && !TurnedBack &&
            (State is Freight.Outbound or Freight.Unloading || State==Freight.Loading && Decided);
        internal bool PendingLoad => State==Freight.Loading && !Decided && !TurnedBack && Source is { Lost:false };
        internal float Payload => Mathf.Clamp01((float)Cargo/Skirmish.Load);
        float speed;
        WheelSteer wheels;
        internal bool Backing => wheels.Reversing;
        internal float Rack => wheels.Rack;
        internal Vector2 PreviousFacing { get; private set; }
        public float Speed => Vector2.Distance(Position,Previous)/Skirmish.Step;
        public bool Linked => deliveredSinceLoss && State != Freight.Blocked;
        // A failed delivery physically returns its stores to the pickup.
        public bool Loaded => !Wrecked && State!=Freight.Loading && (outbound || Cargo>0);
        // Retarget can set Homebound before this truck gets its planning slot.
        public bool Moving => (State == Freight.Outbound || State == Freight.Homebound) && cursor < route.Count;
        internal readonly RoadUser Driver;
        internal bool Crosses(RoadUser wreck) => Moving && wreck.AcrossLane(Position,route,cursor,Person.NormalSight);
        // Yielding drivers must reach the exact shoulder before traffic
        // can resume. Looking through that waypoint would release both trucks.
        internal Vector2 RoadTarget => !Moving ? Position : Driver.YieldingTo!=null || Driver.ReverseStop==route[cursor]
            ? route[cursor] : RoadUser.LaneTarget(Position,route,cursor);
        // For the progress watchdog: where this leg ends and how far is left.
        internal Vector2 LegEnd => route.Count > 0 ? route[route.Count-1] : Position;
        internal float RouteLeft
        {
            get
            {
                if (!Moving) return 0;
                float left = (route[cursor]-Position).magnitude;
                for (int i = cursor+1; i < route.Count; ++i) left += (route[i]-route[i-1]).magnitude;
                return left;
            }
        }
        internal float Throttle = 1;
        public readonly List<Vector2> Road = new List<Vector2>();
        Vector2 home, baseCenter;
        // The network's current job: where the cargo comes from and goes to.
        // Null for a run built on its own (checks and fixtures).
        public Site Source { get; internal set; }
        public Site Destination { get; internal set; }
        // Parked at a pad with no job, and why: shown on the truck's label.
        public bool Idle { get; internal set; }
        public string Reason { get; internal set; }
        internal bool WaitingForClearance { get; private set; }
        public Vector2 Home => home;
        // Trucks dispatched during a yard loss start at the surviving FOB.
        internal Site Origin { get; private set; }
        internal Vector2 Base { get; private set; }
        internal bool Decided;
        internal SupplyWait WaitKind;
        // Turned back from a road it could not get along; the dispatcher keeps
        // it off that road for a while.
        internal bool TurnedBack, Fighting;
        // The network spreads route planning: at most one truck a tick, and
        // not on the tick the ground changed. Trucks on their own always may.
        internal bool MayPlan = true, Planned;
        internal int Seen = -1;
        internal Site Avoid;
        internal int AvoidUntil;
        internal Site WaitAbout;
        // The network supplies the site's bays in safety order to break ties.
        internal readonly List<Vector2> Bays = new(12);
        // The bay this delivery is driving to or unloading at.
        public Vector2? Bay { get; private set; }
        Vector2? failedBay;
        int rebays, triedBays;
        bool waitingForBay;
        Vector2? apron;
        readonly List<Vector2> route = new List<Vector2>();
        bool Docking => outbound && Destination!=null && route.Count!=0 && Bay==route[route.Count-1];
        // A straight road can target the turn-in point all the way from the pickup.
        bool AtTurn => Docking && (cursor+1==route.Count || cursor+2==route.Count &&
            (Position-route[cursor]).sqrMagnitude<=4*WheelSteer.TruckRadius*WheelSteer.TruckRadius);
        bool outbound = true, deliveredSinceLoss;
        int cursor, revision = -1;
        RoadUser blockingWreck;
        float wait = 3;
        internal float HandlingLeft => Mathf.Max(0,wait);

        internal static Vector2 YardPad(Vector2 site,Vector2 yard) =>
            yard + new Vector2(3*Mathf.Sign(site.x-yard.x+.001f),-12);

        readonly Skirmish game;

        internal static SupplyRun Dispatch(Skirmish game,Vector2 site,Vector2 yard,Site origin=null) =>
            game.Map.Routes.LoadingPad(YardPad(site,yard),game) is Vector2 pad ?
                new SupplyRun(pad,site,yard,game,game.Map.Routes) { Origin=origin } : null;

        public SupplyRun(Battlefield map,Vector2 site,Vector2 yard) :
            this(map.Routes.LoadingPad(YardPad(site,yard)) ??
                throw new System.InvalidOperationException("No free loading pad"),site,yard,null,map.Routes) { }

        SupplyRun(Vector2 pad,Vector2 site,Vector2 yard,Skirmish game,Routes roads) : this(pad)
        {
            this.game=game;
            Driver.PersistentId=roads.AssignTruckId();
            baseCenter=site;
            PreviousFacing=Facing=site.x<yard.x ? Vector2.left : Vector2.right;
        }

        // A truck that belongs to no map: for warming up the network's code only.
        internal SupplyRun(Vector2 pad)
        {
            Driver=new RoadUser(null,this);
            Position=Previous=Base=home=baseCenter=pad;
        }

        internal void Lose(int tick)
        {
            if (Wrecked) return;
            State=Freight.Wrecked;
            blockingWreck=null;
            DamageTick=tick;
            ReplacementRemaining=ReplacementTicks;
            deliveredSinceLoss=false;
            Cargo=0;
            game?.Map.Routes.LeaveBay(this);
            apron=Bay=null;
            rebays=triedBays=0;
            Previous=Position;
            PreviousFacing=Facing;
            speed=0;
            Road.Clear();
            route.Clear();
            cursor=0;
            revision=-1;
            Driver.Begin(Position,Facing,false,Position,0);
        }

        void Replace(Routes roads)
        {
            if (ReplacementRemaining>0 && --ReplacementRemaining>0) return;
            // Never materialize through a parked vehicle or a newly built wall.
            var pad=home;
            if (!roads.Free(pad,Travel.Wheel) || roads.InTrench(pad)) return;
            var facing=baseCenter.x<pad.x ? Vector2.left : Vector2.right;
            if (game!=null && game.HullBlocked(Role.Hauler,pad,pad,facing,this)) return;
            foreach (var user in roads.Traffic)
                if (user!=Driver && Routes.Overlap(Role.Hauler,pad,facing,user.Chassis,user.At,user.Facing)) return;
            if (!roads.WreckClear(Driver,pad,facing)) return;
            Position=Previous=pad;
            PreviousFacing=Facing=facing;
            wheels=default;
            State=Freight.Loading;
            DamageTick=-1;
            outbound=true;
            wait=3;
            Throttle=1;
        }

        const float ReturnApproach=60;
        internal bool NeedsNewPad(Routes roads)
        {
            if (Wrecked) return ReplacementRemaining==0 && game!=null && (game.Ticks-DamageTick)%20==1;
            // A disconnected pickup can still be free. Try another immediately,
            // then at the usual interval if all alternatives were occupied.
            if (State==Freight.Blocked)
                return !outbound && blockingWreck==null && revision==roads.RevisionOf(Travel.Wheel) && delayed%retryAfter==0;
            if (State!=Freight.Homebound || OnPad || Driver.Waiting || Driver.YieldingTo!=null ||
                Driver.Still<2*retryAfter || Driver.Still%retryAfter!=0 ||
                (Position-home).sqrMagnitude>=ReturnApproach*ReturnApproach) return false;
            // A clear pad can still have a blocked entrance. Allow the other
            // driver time to pass before reserving a different pickup lane.
            return Driver.Behind is { Moving:false } && roads.BayTaken(home,this,Driver) ||
                Driver.Still>=3*retryAfter;
        }

        internal void ReplacePad(Vector2 next)
        {
            if (State==Freight.Blocked && next==home) return;
            if (home==Base) Base=next;
            Retarget(next,baseCenter);
        }

        // Give a parked truck a new job. If the pickup is another pad it drives
        // there empty first, then loads.
        internal void Retarget(Vector2 pad,Vector2 site)
        {
            baseCenter=site;
            Idle=false;
            if ((pad-home).sqrMagnitude<.01f) return;
            home=pad;
            if (!outbound) revision=-1;
            if (State!=Freight.Loading || Wrecked) return;
            outbound=false;
            State=Freight.Homebound;
            wait=0;
            revision=-1;
        }

        internal const float DockReach=1.5f;
        bool OnPad => (Position-home).sqrMagnitude<=DockReach*DockReach;
        internal bool AtHome => State==Freight.Loading && OnPad;

        internal void BackOut(Vector2 back)
        {
            Driver.ReverseStop=back;
            route.Insert(cursor,back);
            UpdateRoad();
        }

        internal void PullOver(Vector2 turn,Vector2 shoulder,Vector2 rejoin)
        {
            route.Insert(cursor,rejoin);
            route.Insert(cursor,shoulder);
            if ((Position-turn).sqrMagnitude>.01f) route.Insert(cursor,turn);
            UpdateRoad();
        }

        readonly List<Vector2> bypass=new();
        Vector2 diversionStart;
        Vector2? bypassCenter;
        int committedTicks;

        // Arrival leaves the old bend in storage. Plan clears it before the next leg.
        internal (Vector2? center,int ticks,Vector2 start) Detour =>
            Moving ? (bypassCenter,committedTicks,diversionStart) : default;

        internal void PassVehicle(Routes roads,Vector2 at,Vector2 facing,bool pedestrian=false)
        {
            // A traffic hold counts as arrival only within the loading pad.
            if (!outbound && State==Freight.Homebound && OnPad)
            {
                ParkAtPad();
                return;
            }
            // Don't immediately abandon a diversion for the original blocked
            // lane. Try again if we actually get held here, or leave the queue.
            const int patience=12*20;
            if (committedTicks>0 && (Position-diversionStart).sqrMagnitude<15*15) return;
            if (route.Count==0) return;
            bool docking=Docking;
            if (docking && cursor+1>=route.Count) return;
            var start=Driver.DetourStart(roads,at,pedestrian,WheelSteer.TruckRadius);
            if (!roads.Around(start,route[route.Count-(docking ? 2 : 1)],at,facing,Travel.Wheel,bypass,pedestrian,Driver)) return;
            if (start!=Position) bypass.Insert(0,start);
            if (docking) bypass.Add(route[route.Count-1]);
            // Near either end, two occupied approaches can send a truck back
            // and forth around the valley. Before reversing for a long bypass,
            // give a temporary blockage time to clear (MakeWay asks at 10 s).
            // Include the last 15 m of following distance outside the yard.
            float approach=outbound ? 45 : ReturnApproach;
            if ((Position-LegEnd).sqrMagnitude<approach*approach)
            {
                float extra=ExtraDrive();
                if (outbound && extra>CruiseSpeed*TurnBackTicks*Skirmish.Step) return;
                if (extra>CruiseSpeed*6)
                {
                    // Let the existing 20 s road-clearing rule run before
                    // turning back from a casualty on the return approach.
                    bool clearing=!outbound && pedestrian && Driver.HeldBy is { Mobile:false, Helper:null };
                    if (Driver.Still<(clearing ? 20*20+1 : patience)) return;
                    diversionStart=Position;
                    committedTicks=patience;
                }
            }
            route.Clear();
            route.AddRange(bypass);
            bypassCenter=at;
            cursor=0;
            UpdateRoad();
        }

        float ExtraDrive()
        {
            float distance=0;
            var from=Position;
            foreach (var point in bypass)
            {
                distance+=Vector2.Distance(from,point);
                from=point;
            }
            return distance-RouteLeft;
        }

        void UpdateRoad()
        {
            Road.Clear();
            Road.Add(Position);
            for (int i=cursor;i<route.Count;i++) Road.Add(route[i]);
        }

        internal const float ApproachDistance=8;

        // Keep the same turn-in geometry when the radio order reaches a field truck.
        internal static bool BayRoute(Routes roads,Vector2 from,Site site,Vector2 bay,List<Vector2> path)
        {
            if (site==null) return roads.YardRoute(from,bay,path);
            if (!roads.TurnFor(bay,out var turn) && !Approach(roads,from,site,bay,out turn)) return false;
            if (!roads.Cruise(turn,bay,avoidTrench:true) || !roads.YardRoute(from,turn,path)) return false;
            path.Add(bay);
            return true;
        }

        static bool Approach(Routes roads,Vector2 from,Site site,Vector2 bay,out Vector2 turn)
        {
            if (!roads.Face(bay,out var outward))
            {
                // Explicit stops supplied without an authored face.
                var local=Footprint.ToLocal(bay,site.Position,site.Yaw);
                var axis=Mathf.Abs(local.x)>Mathf.Abs(local.y) ? Vector2.right*Mathf.Sign(local.x) : Vector2.up*Mathf.Sign(local.y);
                outward=Footprint.ToWorld(axis,Vector2.zero,site.Yaw);
            }
            // Stagger adjacent turns so the two trucks don't sweep their
            // tails through the same space. Keep the short approach as a fallback.
            var middle=site.Position+outward*Vector2.Dot(bay-site.Position,outward);
            bool stagger=(bay-middle).sqrMagnitude>1 && roads.BayTaken(middle,null);
            for (int i=stagger ? -1 : 0;i<5;i++)
            {
                float sign=i%2==0 ? 1 : -1;
                var axisOut=i<=0 ? outward : (outward+Vector2.Perpendicular(outward)*(sign*(i<=2 ? .75f : 1.5f))).normalized;
                turn=bay+axisOut*(i<0 ? ApproachDistance+WheelSteer.TruckRadius : ApproachDistance);
                if (!roads.Cruise(turn,bay,avoidTrench:true)) continue;
                // Pull out wider if a parked cab cuts across the drive into an otherwise open bay.
                if (!roads.ParkedClear(from,turn,Travel.Wheel))
                {
                    var wide=turn+axisOut*ApproachDistance;
                    if (roads.ParkedClear(from,wide,Travel.Wheel) && roads.ParkedClear(wide,turn,Travel.Wheel) &&
                        roads.Cruise(from,wide,avoidTrench:true) && roads.Cruise(wide,turn,avoidTrench:true)) turn=wide;
                }
                return true;
            }
            turn=default;
            return false;
        }

        internal static Vector2? BestBay(Routes roads,Vector2 from,Site site,List<Vector2> bays,
            object owner,RoadUser driver,Vector2? missed,List<Vector2> path,out bool busy,int tried=0)
        {
            Vector2? chosen=null;
            busy=false;
            // Sort the twelve possible stops by a lower bound on the whole drive, including backing in.
            System.Span<(Vector2 bay,Vector2 turn,float bound)> options=stackalloc (Vector2,Vector2,float)[bays.Count];
            int count=0;
            for (int slot=0;slot<bays.Count;slot++)
            {
                var bay=bays[slot];
                var turn=bay;
                if (!roads.Free(bay,Travel.Wheel) || site!=null && !Approach(roads,from,site,bay,out turn)) continue;
                if (roads.BayTaken(bay,owner,driver) || !roads.ParkedClear(bay,turn,Travel.Wheel,driver) ||
                    site!=null && roads.ApproachTaken(WheelSteer.DockSweep(bay,turn),owner))
                {
                    busy=true;
                    continue;
                }
                float bound=Vector2.Distance(from,turn)+Vector2.Distance(turn,bay);
                // A driver who stopped short can retry that spot only if every alternative fails.
                if ((tried&(1<<slot))!=0 || missed is Vector2 last && (bay-last).sqrMagnitude<1) bound=float.MaxValue;
                int i=count++;
                while (i>0 && options[i-1].bound>bound) { options[i]=options[i-1]; --i; }
                options[i]=(bay,turn,bound);
            }

            float best=float.PositiveInfinity;
            Vector2 approach=default;
            for (int i=0;i<count && options[i].bound<best;i++)
            {
                var (bay,turn,_)=options[i];
                // After the first usable route, optional searches share the tick's route budget.
                if (!roads.YardRoute(from,turn,path,out float cost,optional:best<float.PositiveInfinity)) continue;
                cost+=Vector2.Distance(turn,bay);
                if (cost>=best) continue;
                // A narrow lane can take a straight truck but leave no room to swing the cab into reverse.
                var side=Vector2.Perpendicular((turn-bay).normalized)*RoadUser.HalfWidth;
                if (!roads.ParkedClear(from,path[0],Travel.Wheel,driver) ||
                    !roads.OpenSegment(turn+side,bay+side,Travel.Wheel,true) ||
                    !roads.OpenSegment(turn-side,bay-side,Travel.Wheel,true)) cost+=2*WheelSteer.TruckRadius;
                if (cost>=best) continue;
                best=cost;
                chosen=bay;
                approach=turn;
            }
            if (chosen is Vector2 pad && site!=null)
                roads.HoldBay(owner,pad,WheelSteer.DockSweep(pad,approach),approach);
            return chosen;
        }

        bool Plan(Routes roads)
        {
            committedTicks=0;
            bypassCenter=null;
            if (!outbound)
            {
                progressBay=home;
                delayed=0;
                // A new pickup pad can share the same blocked entrance. Plan
                // around the vehicle that forced the change, with room to
                // reverse first, instead of driving straight back into its lane.
                if (Driver.Still>=2*retryAfter && Driver.Behind is { } parked)
                {
                    var start=Driver.DetourStart(roads,parked.At,false,WheelSteer.TruckRadius);
                    if (roads.Around(start,home,parked.At,parked.Facing,Travel.Wheel,route,driver:Driver))
                    {
                        if (start!=Position) route.Insert(0,start);
                        bypassCenter=parked.At;
                        return true;
                    }
                }
                return roads.YardRoute(Position,home,route);
            }
            if (Destination==null)
            {
                // Standalone runs have no building footprint.
                Bays.Clear();
                var offset=Position-baseCenter;
                var axis=offset.sqrMagnitude>.01f ? offset.normalized : Vector2.left;
                var side=Vector2.Perpendicular(axis);
                for (int i=0;i<12;i++)
                {
                    float angle=(i%2==0?1:-1)*((i+1)/2)*Mathf.PI/6;
                    Bays.Add(baseCenter+(axis*Mathf.Cos(angle)+side*Mathf.Sin(angle))*9.5f);
                }
            }
            var stop=BestBay(roads,Position,Destination,Bays,this,Driver,Destination==Avoid ? failedBay : null,
                bypass,out waitingForBay,triedBays);
            apron=null;
            if (stop is not Vector2 chosen)
            {
                if (!waitingForBay || Destination==null ||
                    !roads.WaitApron(this,Driver,Position,Destination.Position,out var point,game)) return false;
                Bay=null;
                if (point!=Position && !roads.YardRoute(Position,point,route)) return false;
                apron=point;
                return point!=Position;
            }
            if (!BayRoute(roads,Position,Destination,chosen,route)) return false;
            Bay=chosen;
            roads.HoldBay(this,chosen);
            return true;
        }

        // A barrier elsewhere bumps the map revision; keep driving if this road is untouched.
        bool StillOpen(Routes roads)
        {
            var from = Position;
            for (int i = cursor; i < route.Count; ++i)
            {
                if (!roads.OpenSegment(from,route[i],Travel.Wheel)) return false;
                from = route[i];
            }
            return route.Count > 0;
        }

        const float CruiseSpeed=VehicleLibrary.ConvoySpeed;
        internal (List<Vector2> path,int start) StreetPath => (route,cursor);
        internal float ServiceBrake => VehicleLibrary.TruckBrake(Payload);
        const int TurnBackTicks=20*Production.TicksPerSecond;
        const int retryAfter=5*Production.TicksPerSecond;
        float bestRemaining;
        Vector2 progressBay;
        int delayed;

        // A blocked truck can drive successive detours and never get closer.
        // Count progress to the same bay across replans, including reversals.
        bool DeliveryDelayed()
        {
            float remaining=RouteLeft;
            if (!Moving || (progressBay-LegEnd).sqrMagnitude>1 || remaining<bestRemaining-1)
            {
                progressBay=LegEnd;
                bestRemaining=remaining;
                delayed=0;
            }
            else ++delayed;
            return delayed>=TurnBackTicks;
        }

        bool LaneClear => Throttle>0 && !Driver.Waiting && Driver.YieldingTo==null && Driver.Behind==null && Driver.HeldBy==null;

        void RetryBay(Vector2 bay)
        {
            // The twelve slots stay fixed for this job. Don't alternate between two failed turns.
            int slot=Bays.IndexOf(bay);
            if (slot>=0 && Destination!=null) triedBays|=1<<slot;
            ++rebays;
            revision=-1;
        }

        internal void TurnBack(Routes roads,bool fighting=false)
        {
            // Keep the failed approach through the return trip, even if another site is served first.
            if (!fighting) failedBay=Docking && cursor+2>=route.Count ? Bay : null;
            outbound=false;
            State=Freight.Homebound;
            TurnedBack=true;
            Fighting=fighting;
            Release(roads);
            route.Clear();
            Road.Clear();
            cursor=0;
            revision=-1;
            speed=wait=0;
            // A blocked departure can turn back without ever leaving its pickup.
            if (OnPad && roads.OpenSegment(Position,home,Travel.Wheel)) Arrive();
        }

        bool HoldForMines(Routes roads)
        {
            if (game==null || !Moving || Driver.Side==0) return false;
            foreach (var field in game.Of(Driver.Side).MarkedFields)
            {
                if (!field.Armed || field.Kind!=MineOrder.AT || !field.Approaching(Position,RoadTarget,20)) continue;
                if (MayPlan && (game.Ticks+Driver.PersistentId)%Production.TicksPerSecond==0 && roads.DetourSpare)
                {
                    // Around's round obstacle covers the whole ring and leaves the final bay intact.
                    PassVehicle(roads,field.Point,Facing,pedestrian:true);
                    Planned=true;
                }
                if (field.Approaching(Position,RoadTarget,Driver.HalfLength)) return true;
            }
            return false;
        }

        public int Tick(Battlefield map)
        {
            if (Wrecked) { Replace(map.Routes); return 0; }
            if (revision!=map.Routes.RevisionOf(Travel.Wheel) && !map.Routes.Free(Position,Travel.Wheel))
            {
                speed=0;
                if (!map.Routes.Recover(Position,Travel.Wheel,out var free,Driver,Facing)) return 0;
                Position=free;
                revision=-1;
            }
            if (committedTicks>0) --committedTicks;
            // Still measures travel within a metre. Traffic may have just
            // found a detour, or the truck may be inching into its turn.
            // Check the last step before rolling the position sample forward.
            if (State==Freight.Homebound && !OnPad && Driver.Still>0 && Driver.Still%retryAfter==0 && LaneClear)
            {
                var target=RoadTarget;
                if (!Detour.center.HasValue || target==Driver.Target &&
                    (target-Position).sqrMagnitude>=(target-Previous).sqrMagnitude)
                    revision=-1;
            }
            Previous = Position;
            PreviousFacing=Facing;
            WaitingForClearance=HoldForMines(map.Routes);
            if (WaitingForClearance)
            {
                // Clearance can take longer than the traffic turn-back timer.
                if (Bay is Vector2 bay) map.Routes.HoldBay(this,bay);
                speed=0;
                Driver.Still=delayed=0;
                return 0;
            }
            bool exhausted=false;
            if (apron is Vector2 waiting) map.Routes.HoldBay(this,waiting);
            if (Bay is Vector2 claimed)
            {
                map.Routes.HoldBay(this,claimed);
                // A free bay can still have too little room for the turn.
                // A wreck can also close the final turn, where a bypass
                // would miss the bay. Try another bay before waiting.
                bool wreckAhead=Driver.Behind is { Wreck:true };
                // A parked vehicle can block the turn-in point while the
                // unloading pad itself stays empty. Try another approach.
                bool retry=Driver.Still>=retryAfter && Driver.Still%retryAfter==0;
                bool blockedTurn=false;
                if (retry && Docking && route.Count>=2 && Driver.Behind is { Moving:false } parked)
                {
                    blockedTurn=AtTurn || parked.BlocksStep(claimed,route[route.Count-2],RoadUser.HalfWidth);
                    // Refit a blocked departure without spending a docking retry.
                    if (!blockedTurn && cursor+2==route.Count) revision=-1;
                }
                bool stopped=retry &&
                    (wreckAhead ? rebays<2 : blockedTurn || map.Routes.BayTaken(claimed,this,Driver) || AtTurn && LaneClear);
                // A truck can keep moving back and forth without reaching the turn-in point.
                // Once it starts the reverse manoeuvre, let it finish.
                bool circling=delayed>=retryAfter && delayed%retryAfter==0 && progressBay==claimed &&
                    AtTurn && cursor+2==route.Count && LaneClear && Bays.Count>1 && rebays<2;
                if (outbound && State==Freight.Outbound && (Position-claimed).sqrMagnitude<30*30 && (stopped || circling))
                {
                    exhausted=rebays>=2;
                    if (!exhausted) RetryBay(claimed);
                    if (stopped) speed=0;
                }
            }
            // Held still by someone down in the road with no way round, or by
            // anything for twenty seconds: turn back before holding up
            // everyone behind.
            if (outbound && State==Freight.Outbound &&
                (exhausted || Driver.Still>=240 && Driver.HeldBy is { Mobile: false } || Driver.Still>=TurnBackTicks || DeliveryDelayed()))
                TurnBack(map.Routes);
            int roadRevision=map.Routes.RevisionOf(Travel.Wheel);
            // Removing a wreck doesn't change the terrain revision. Resume
            // the same leg when it expires or its replacement takes over.
            if (State == Freight.Blocked && revision == roadRevision)
            {
                // Retry a blocked destination even when the ground has not changed.
                if (!outbound) ++delayed;
                if (blockingWreck==null)
                {
                    // Reservations and parked trucks can clear without a terrain revision.
                    if (!outbound || !waitingForBay || ++delayed<retryAfter) return 0;
                    delayed=0;
                }
                else if (blockingWreck.Wreck && map.Routes.Traffic.Contains(blockingWreck)) return 0;
                revision=-1;
            }
            if (Idle && State==Freight.Loading) return 0;
            if (wait > 0)
            {
                wait -= Skirmish.Step;
                if (wait > 0) return 0;
                if (State == Freight.Unloading)
                {
                    // An empty trip can open a road, but a lost site cannot receive it.
                    if (Destination?.Lost!=true)
                    {
                        ++Deliveries;
                        deliveredSinceLoss=true;
                    }
                    State=Freight.Homebound;
                    outbound = false;
                    Release(map.Routes);
                    revision = -1;
                    return Shipment;
                }
            }
            if (revision != roadRevision && revision >= 0 && State != Freight.Blocked && StillOpen(map.Routes))
                revision = roadRevision;
            if (revision != roadRevision)
            {
                if (!MayPlan)
                {
                    if (Driver.Waiting || Throttle<=0) speed=0;
                    if (Moving && speed>0)
                    {
                        Position=wheels.BrakeForRoute(map.Routes,Position,Facing,ref speed,ServiceBrake,out var heading,Driver);
                        Facing=heading;
                    }
                    return 0;
                }
                Planned = true;
                revision = roadRevision;
                cursor = 0;
                if (!Plan(map.Routes))
                {
                    Block(map.Routes);
                    return 0;
                }
                if (State==Freight.Blocked && Driver.Still>=TurnBackTicks) Driver.Still=0;
                blockingWreck=null;
                State = outbound ? Freight.Outbound : Freight.Homebound;
                UpdateRoad();
                if (speed==0) return 0;
            }
            // A tight final turn may leave the rear axle oscillating on the
            // pad. Stop there once stationary, just as for a traffic hold.
            if (!outbound && OnPad && Driver.Still>=Production.TicksPerSecond && speed<.2f)
            {
                ParkAtPad();
                return 0;
            }
            if (Driver.Waiting) { speed=0; return 0; }
            // A plan or detour can leave nothing to drive: the truck is already
            // where it was going.
            if (cursor >= route.Count) return Arrive();
            var nav=map.Routes;
            var to=route[cursor];
            bool final=cursor==route.Count-1;
            // Follow fitted curves without stopping at every sample. A
            // pull-over and a blind corner still require the actual waypoint.
            bool docking=Docking;
            while (!final && (!docking || cursor+2<route.Count) && Driver.YieldingTo==null && Driver.ReverseStop!=to && (to-Position).sqrMagnitude<WheelSteer.TruckRadius*WheelSteer.TruckRadius &&
                // The temporary obstacle has gone from the road grid, but
                // the inside of the bend is still occupied.
                (!bypassCenter.HasValue || Battlefield.DistanceToLine(bypassCenter.Value,Position,route[cursor+1])>=WheelSteer.TruckRadius) &&
                wheels.CanSkip(nav,Position,Facing,to,route[cursor+1]))
            {
                to=route[++cursor];
                final=cursor==route.Count-1;
            }
            float brake=ServiceBrake;
            if (docking && cursor+2==route.Count && wheels.PullUp(nav,Driver,Position,Facing,speed,to,route[cursor+1],brake))
            {
                to=route[++cursor];
                final=true;
            }
            if ((to-Position).sqrMagnitude>.001f)
            {
                var at=Position;
                var facing=Facing;
                float target=Mathf.Min(CruiseSpeed*Throttle,nav.RoadSpeed(route,cursor,at,CruiseSpeed,brake,2.2f,docking && cursor+2==route.Count));
                float pace=map.CrossingSpeed(at,Backing ? -facing : facing,1,false);
                var following=Driver.Behind;
                var result=wheels.Step(nav,Driver,ref at,ref facing,ref speed,to,final,Driver.YieldingTo!=null,
                    AxleLayout.Truck,target*pace,Throttle*pace,brake,out _,bayRoute:docking);
                if (result==WheelSteer.Result.Held && Driver.Behind is { Wreck:true } wreck)
                {
                    // Follow handles the lane ahead. A turning corner can
                    // also catch a wreck outside that lane.
                    if (Driver.Still>=4*retryAfter) Block(nav,wreck);
                    else if (following!=wreck && Driver.Still%40==0 && nav.Spare)
                        PassVehicle(nav,wreck.At,wreck.Facing);
                }
                if (result==WheelSteer.Result.Blocked)
                {
                    if (AtTurn && Bays.Count>1 && rebays<2) RetryBay(LegEnd);
                    else revision=-1;
                }
                if (result!=WheelSteer.Result.Rolled) return 0;
                Position=at;
                Facing=facing;
                if ((to-at).sqrMagnitude>.001f) return 0;
            }
            if (!nav.OpenSegment(Position,to,Travel.Wheel)) { revision=-1; return 0; }
            if (++cursor < route.Count) return 0;
            return Arrive();
        }

        void Block(Routes roads,RoadUser wreck=null)
        {
            speed=0;
            State=Freight.Blocked;
            blockingWreck=wreck;
            if (!apron.HasValue || wreck!=null) Release(roads);
        }

        void Release(Routes roads)
        {
            apron=Bay=null;
            roads.LeaveBay(this);
        }

        void ParkAtPad()
        {
            route.Clear();
            Road.Clear();
            cursor=0;
            Arrive();
        }

        int Arrive()
        {
            if (outbound && Destination==Avoid) failedBay=null;
            rebays=triedBays=0;
            speed=0;
            wheels=default;
            if (outbound && apron.HasValue)
            {
                State=Freight.Blocked;
                delayed=0;
                return 0;
            }
            State = outbound ? Freight.Unloading : Freight.Loading;
            wait = outbound ? 4 : 6;
            outbound = true;
            revision = -1;
            return 0;
        }
    }

    internal enum SupplyStage : byte { Loading, Delivering, Unloading, Waiting, Blocked }
    internal enum SupplyWait : byte { None, Stocked, Paused, Inbound, Contact, Rendezvous, NoStores, RoadRetry }

    // A player line uses a field unit and its own inventory. The automatic
    // freight fleet above keeps its independent drivers and dispatch policy.
    public sealed class SupplyLine
    {
        public readonly Group Truck, Target;
        public readonly Site Destination;
        public Site Source { get; internal set; }
        internal SupplyStage Stage;
        internal string Why;
        internal Site WaitSite;
        internal Group WaitGroup;
        internal SupplyWait Wait { get; private set; }
        public string Status => Stage switch
        {
            SupplyStage.Loading => "Loading",
            SupplyStage.Delivering => "Delivering",
            SupplyStage.Unloading => "Unloading",
            SupplyStage.Blocked => "Road blocked",
            _ => "Waiting"
        };
        public int Delivered { get; internal set; }
        // The bay the truck was last sent to on this leg: where it will stop.
        public Vector2? Bay { get; internal set; }
        internal Site BaySite => Stage==SupplyStage.Waiting ? null : Loading ? Source : Destination;
        internal Vector2? Anchor, Apron;
        internal int ClearAt;
        internal string Recipient => Destination!=null ? Destination.Name : Target.Call;
        internal bool Loading;
        internal bool Blocked => Stage==SupplyStage.Blocked;
        internal int RetryAt, BayAt;
        // A bay it was sent to and never reached, tried last from then on.
        internal Vector2? Balked;
        internal SupplyStage BayLeg;

        // Map tags are short. Build the explanation once, on a change of state.
        static string Tag(string prefix,string name,string suffix="")
        {
            if (string.IsNullOrEmpty(name)) return null;
            int room=32-prefix.Length-suffix.Length;
            return prefix+(name.Length<=room ? name : name.Substring(0,room-1)+"…")+suffix;
        }

        internal bool Set(SupplyStage stage,Site site=null,Group group=null,SupplyWait wait=SupplyWait.None)
        {
            if (Stage==stage && WaitSite==site && WaitGroup==group && Wait==wait) return false;
            Stage=stage;
            WaitSite=site;
            WaitGroup=group;
            Wait=wait;
            string name=site?.Name ?? group?.Call;
            Why=stage switch
            {
                SupplyStage.Waiting => wait switch
                {
                    SupplyWait.Stocked => Tag("",name," stocked"),
                    SupplyWait.Paused => Tag("Road paused to ",name),
                    SupplyWait.Inbound => Tag("Stores due at ",name),
                    SupplyWait.Contact => Tag(site==null ? "Contact near " : "Fighting at ",name),
                    SupplyWait.Rendezvous => Tag("Waiting for ",name),
                    SupplyWait.NoStores => "No spare stores nearby",
                    _ => null
                },
                SupplyStage.Delivering when group!=null => Tag("Meeting ",name," at halt"),
                SupplyStage.Blocked => Tag("No route to ",name),
                _ => null
            };
            return true;
        }

        internal void TakeOver(string call) => Why??=Tag("Took over from ",call);

        internal SupplyLine(Group truck,Site source,Site destination,Group target,bool loading)
        {
            Truck=truck;
            Source=source;
            Destination=destination;
            Target=target;
            Loading=loading;
            Stage=loading ? SupplyStage.Loading : SupplyStage.Delivering;
        }
    }

    internal sealed partial class Section
    {
        internal SupplyLine Supply;
    }

    public sealed partial class Skirmish
    {
        const int FreightRate=36, TruckRate=15;
        public const int ContestRadius=70;
        internal const int ContactWindow=300, ResumeTicks=200;

        internal static bool Contested(CommandPost desk,Vector2 at,int tick)
        {
            if (desk.Contacts.Count==0) return false;
            foreach (var contact in desk.Contacts.Values)
                if (tick-contact.At<ContactWindow && DistanceSquared(contact.Position,at)<ContestRadius*ContestRadius)
                    return true;
            return false;
        }

        static bool Contested(CommandPost desk,Site site,int tick) =>
            site.Capture>0 || Contested(desk,site.Position,tick);

        internal static bool Contested(CommandPost desk,Group group,int tick) =>
            group.UnderFire || group.Contact || Contested(desk,group.Position,tick);

        public bool Contested(Site site) => Contested(Desk(site.Side),site,Ticks);
        public bool Contested(Group group) => Contested(Desk(group.Side),group,Ticks);

        // Sample the way back to friendly ground, using wheel connectivity
        // rather than planning a route to each candidate.
        internal static Vector2 Standoff(Force force,CommandPost desk,Battlefield map,int tick,
            Vector2 anchor,Vector2 truck,Vector2 pickup)
        {
            Vector2 rear=force.Yard;
            float best=float.PositiveInfinity;
            foreach (var site in force.Sites)
            {
                if (!site.Node || site.Lost || site.Side!=force.Side) continue;
                float distance=DistanceSquared(anchor,site.Position);
                if (distance>=best || Contested(desk,site,tick)) continue;
                best=distance;
                rear=site.Position;
            }
            // If even the yard is under capture, look back along the
            // truck's approach. The yard itself is no longer a refuge.
            bool refuge=best<float.PositiveInfinity;
            var back=((refuge ? rear : truck)-anchor).normalized;
            if (back==Vector2.zero) back=Vector2.left*System.Math.Sign(force.Side);
            float length=Mathf.Sqrt(best);
            for (int i=0;i<5;i++)
            {
                float offset=refuge && i==4 ? length : Mathf.Min(length,ContestRadius+6+i*24);
                var point=anchor+back*offset;
                if ((map==null || map.Routes.NearestReachable(truck,point,Travel.Wheel,out point,6)) &&
                    (refuge || DistanceSquared(point,anchor)>=ContestRadius*ContestRadius) &&
                    !Contested(desk,point,tick)) return point;
                if (offset>=length) break;
                if (!refuge) back=Vector2.Perpendicular(back);
            }
            return !Contested(desk,truck,tick) ? truck : pickup;
        }

        public SupplyLine SupplyFor(Group truck) =>
            Registered(truck) ? truck.Supply : null;

        internal bool Evacuating(Group truck) => Rules.Mode==BattleMode.Holdout &&
            truck is { Side:1, Role:Role.Hauler } && truck.Id==EvacuationTruck;

        bool SupplyDriverReady(Group truck) => truck is { Role:Role.Hauler } && Orderable(truck) && !Evacuating(truck) &&
            truck.Stats.Cargo>0 && Team(truck) is { Wiped:false, Safe:false, Leader:{ Mobile:true } };

        bool AwaitingPassengers(Group truck) => transporting && SeatsReserved(truck)>0;

        public bool CanHaul(Group truck) => SupplyDriverReady(truck) && !AwaitingPassengers(truck);

        bool DispatchableTruck(Group truck,bool selected)
        {
            if (!SupplyDriverReady(truck) || truck.ActiveOrder || truck.Supply!=null) return false;
            // A dismount can still be on the radio after the last reservation clears.
            return selected ? !AwaitingPassengers(truck) : truck.AllowsDispatch && SeatsTaken(truck,reserved:transporting)==0;
        }

        // Only an explicit assignment may divert a held truck or its passengers.
        internal bool AvailableTruck(Group truck,bool selected=false)
        {
            if (!DispatchableTruck(truck,selected)) return false;
            if (selected || Rules.Mode!=BattleMode.Holdout || truck.Side!=1 || EvacuationTruck>=0 ||
                truck.Stats!=Profile.Roster[(int)Role.Hauler]) return true;
            // Keep a truck for the next pickup even when the depot requests supplies.
            foreach (var other in Headquarters.Units)
                if (other!=truck && other.Stats==truck.Stats && DispatchableTruck(other,false))
                    return true;
            return false;
        }

        public bool CanSupplyGroup(Group target)
        {
            if (!Orderable(target) || target.Role==Role.Hauler) return false;
            var team=Team(target);
            return (team.Capacity>0 || target.Stats.PersonalStores>0) && !team.Wiped && !team.Safe;
        }

        public bool CanSupplyFrom(Site site) => CanSupply(site,pickup:true);

        public bool CanSupplyTo(Site site) => CanSupply(site,pickup:false);

        internal bool CanSupplyTo(int index) => (uint)index<(uint)Sites.Count &&
            CanSupply(Sites[index],pickup:false,listedBy:Own);

        // Pickup and map passes walk the owner's list. Orders still need a membership check.
        bool CanSupply(Site site,bool pickup,Force listedBy=null) => site!=null && site.Node &&
            PlayerSide(site.Side) && !site.Lost && site.Host?.Collapsed!=true &&
            (!pickup || site.Type!=Works.Outpost || ReportedStores(site)>Floor(Of(site.Side),site)) &&
            (Of(site.Side)==listedBy || Of(site.Side).Sites.Contains(site));

        // A partly loaded truck already in reach tops up before starting the trip.
        // A truck can transfer single stores to a shared reserve. A vehicle
        // without freight space can only accept complete rounds.
        internal static int MinimumLoad(Group target) => target!=null && !target.Stats.Human && target.Stats.Cargo==0
            ? target.Stats.RoundCost : 1;

        internal bool PickupFirst(int cargo,int capacity,Vector2 at,Site source,Group target) =>
            cargo<MinimumLoad(target) || cargo<capacity && DistanceSquared(at,source.Position)<=Of(source.Side).ResupplyReach*Of(source.Side).ResupplyReach;

        // Only a driver within reach can correct an old stock report.
        int SpareStores(Site site,Section driver)
        {
            var owner=Of(site.Side);
            int stock=driver!=null && DistanceSquared(driver.Position,site.Position)<=owner.ResupplyReach*owner.ResupplyReach
                ? site.Ammo : ReportedStores(site);
            return Mathf.Max(0,stock-Floor(owner,site));
        }

        bool CanLoad(Site site,Group target,Section driver)
        {
            int spare=SpareStores(site,driver);
            return spare>0 && spare+(driver?.Reserve ?? 0)>=MinimumLoad(target) && !Contested(site);
        }

        // Meet a marching group at its reported halt, from the first quote through dispatch.
        internal static Vector2 SupplyHalt(Site site,Group target) =>
            site?.Position ?? (target.EnRoute ? target.Destination : target.Position);

        internal Site SupplyPickup(Site destination,Group target,Section driver=null)
        {
            var to=SupplyHalt(destination,target);
            Site closest=null;
            float best=float.PositiveInfinity;
            var owner=Of(destination?.Side ?? target?.Side ?? Viewer);
            foreach (var site in owner.Sites)
            {
                if (site==destination || !CanSupply(site,pickup:true,listedBy:owner)) continue;
                float distance=(site.Position-to).magnitude;
                if (distance>=best) continue;
                if (!CanLoad(site,target,driver))
                {
                    // A loaded truck can start a job even before a pickup opens.
                    if (driver!=null) continue;
                    distance+=Map.Width+Map.Height;
                }
                if (distance<best) { best=distance; closest=site; }
            }
            return closest;
        }

        internal Group SupplyTruck(Site source,Site destination,Group target)
        {
            if (source==null) return null;
            var to=SupplyHalt(destination,target);
            Group closest=null;
            float best=float.PositiveInfinity;
            float leg=(source.Position-to).magnitude;
            int minimum=MinimumLoad(target);
            int? surplus=null;
            foreach (var g in Desk(source.Side).Units)
            {
                if (!AvailableTruck(g)) continue;
                var (stock,capacity)=g.ReportedSupply;
                float distance=PickupFirst(stock,capacity,g.Position,source,target)?
                    (g.Position-source.Position).magnitude+leg:(g.Position-to).magnitude;
                if (stock<minimum)
                {
                    surplus??=ReportedSurplus(source);
                    if (stock+surplus.Value<minimum) distance+=Map.Width+Map.Height;
                }
                if (distance<best) { best=distance; closest=g; }
            }
            return closest;
        }

        internal SupplyLine Serving(Site site,Group target)
        {
            foreach (var g in Desk(site?.Side ?? target?.Side ?? Viewer).Units)
                if (g.Supply is SupplyLine line && line.Destination==site && line.Target==target && SupplyDriverReady(g))
                    return line;
            return null;
        }

        // Road trucks can serve a different site from the one that owns them.
        internal SupplyRun IncomingRoad(Site site,out int stores)
        {
            stores=site.RunnerCarry;
            var f=Of(site.Side);
            if (f.SupplyRoot==null) return null;
            SupplyRun assigned=null;
            foreach (var owner in f.Sites)
            {
                var run=owner.Run;
                if (run==null || run.Destination!=site || owner.Lost || run.Idle || run.Wrecked) continue;
                if (assigned==null || run.PendingLoad && !assigned.InboundCargo) assigned=run;
                if (!run.InboundCargo) continue;
                stores+=run.Cargo;
                assigned=run;
            }
            return assigned;
        }

        // A suggested delivery can become redundant while waiting for the host.
        // Explicit Follow and Replace orders can still serve a stocked stop.
        internal bool CurrentDelivery(Site source,Site site,Group target)
        {
            if (site!=null)
            {
                if (!CanSupplyTo(site) || site==Of(site.Side).Sites[0] || site.Priority==Urgency.Paused) return false;
                int stock=ReportedStores(site);
                if (stock<0 || stock>=site.Goal) return false;
                if (IncomingRoad(site,out int coming)?.PendingLoad==true || coming>0) return false;
            }
            else if (!CanSupplyGroup(target) || target.Reports.IsEmpty || target.ReportedAt<0 || target.LostAt>=0 ||
                target.ReportedSupply.stock<0 || !NeedsStores(target)) return false;
            return Serving(site,target)==null && SupplyPickup(site,target)==source;
        }

        internal const string NoFreeTruckHelp="No free truck. Choose Support → Supply truck or reassign one in Supply.";

        // Repeated requests inspect the original route. Only a deliberately
        // selected truck may leave another job or break Hold.
        internal string SendTruck(Site site,Group target,Group selected,out SupplyLine route)
        {
            route=null;
            if ((site==null)==(target==null) || (site!=null ? !CanSupplyTo(site) : !CanSupplyGroup(target)))
                return "Choose a friendly supply site or group";
            if (site?.Priority==Urgency.Paused) return "Resume this road before sending a truck";
            route=selected==null?Serving(site,target):SupplyFor(selected);
            if (route!=null && route.Destination==site && route.Target==target) return null;
            route=null;
            var source=SupplyPickup(site,target);
            if (source==null) return "A different FOB or depot is needed for pickup";
            var truck=selected??SupplyTruck(source,site,target);
            if (truck==null) return NoFreeTruckHelp;
            string error=AssignSupply(truck,source,site,target);
            if (error==null) route=SupplyFor(truck);
            return error;
        }

        // Preview and assignment use only what has reached headquarters.
        internal SupplyWait DispatchWait(Site destination,Group target,bool loading)
        {
            if (destination?.Priority==Urgency.Paused) return SupplyWait.Paused;
            bool stocked=destination!=null ? ReportedStores(destination)>=destination.Goal : !loading && !NeedsStores(target);
            return stocked ? SupplyWait.Stocked : SupplyWait.None;
        }

        public string AssignSupply(Group truck,Site source,Site destination=null,Group target=null)
        {
            if (!CanHaul(truck)) return "Select an available supply truck";
            if (!CanSupplyFrom(source) || source.Side!=truck.Side) return "Choose a friendly base, depot or stocked outpost";
            if ((destination==null)==(target==null)) return "Choose one site or group to supply";
            if (destination!=null && (!CanSupplyTo(destination) || destination.Side!=truck.Side || destination==source))
                return "Choose a different friendly FOB, depot or outpost";
            if (target!=null && (target.Side!=truck.Side || !CanSupplyGroup(target)))
                return "Choose a friendly group that carries stores";

            StartSupply(truck,source,destination,target);
            StopSupplyTravel(Team(truck),"Supply wait");
            return null;
        }

        void StartSupply(Group truck,Site source,Site destination,Group target)
        {
            var s=Team(truck);
            SetSupply(s,new SupplyLine(truck,source,destination,target,
                PickupFirst(s.Reserve,s.Capacity,s.Position,source,target)));
            // The board is also usable while paused. Show a known wait
            // immediately, without sending the driver or advancing the clock.
            var line=s.Supply;
            var wait=DispatchWait(destination,target,line.Loading);
            if (wait!=SupplyWait.None) line.Set(SupplyStage.Waiting,destination,target,wait);
        }

        // A parked truck needs no radio round trip. Cancel outstanding travel,
        // including a retry or an order that has not reached the driver yet.
        void StopSupplyTravel(Section team,string reason)
        {
            var truck=Desk(team.Side).Units[team.Id];
            if (truck.Order==Intent.SupplyWait && team.AwaitingOrder(truck)) return;
            if (team.Holding || team.Leader.TravelPending || team.InboundOrder || team.AwaitingOrder(truck))
                Transmit(team,Intent.SupplyWait,team.Position,reason);
        }

        // A truck can be assigned and freed again on the same paused tick.
        void SetSupply(Section s,SupplyLine line)
        {
            if (s.Supply==line) return;
            if (s.Supply!=null) Map.Routes.LeaveBay(s.Supply);
            if (s.Supply?.Destination!=line?.Destination)
            {
                if (s.Supply?.Destination is Site old) siteDrivers[old].Remove(s);
                if (line?.Destination is Site to)
                {
                    if (!siteDrivers.TryGetValue(to,out var drivers)) siteDrivers.Add(to,drivers=new(2));
                    drivers.Add(s);
                }
            }
            var truck=(line??s.Supply).Truck;
            truck.SupplyTicket=++Of(s.Side).LastTicket;
            truck.Supply=s.Supply=line;
        }

        // Route previews must use the same reserve floor as a real pickup,
        // but only the stock that has reached headquarters.
        internal int ReportedSurplus(Site source) =>
            CanSupplyFrom(source) ? SpareStores(source,null) : 0;

        public void CancelSupply(Group truck)
        {
            if (SupplyFor(truck)==null) return;
            var team=Team(truck);
            SetSupply(team,null);
            StopSupplyTravel(team,"End supply");
        }

        void ReportStock(Force f,Site site,int minimum=2)
        {
            int due=Ticks+StockDelay(f,site,minimum);
            stockReports.Add((due,site,site.Ammo,Ticks));
            nextStockReport=Mathf.Min(nextStockReport,due);
        }

        void ReleaseStop(SupplyLine line)
        {
            line.Apron=line.Anchor=line.Bay=null;
            line.RetryAt=Ticks;
            Map.Routes.LeaveBay(line);
        }

        void StandBy(Section s,SupplyLine line,SupplyWait wait,Site site=null,Group group=null)
        {
            if (!line.Set(SupplyStage.Waiting,site,group,wait)) return;
            ReleaseStop(line);
            StopSupplyTravel(s,"Supply wait");
        }

        internal static bool NeedsStores(Group group)
        {
            var (stock,capacity)=group.ReportedSupply;
            if (stock>=0 && stock<capacity) return true;
            if (group.Stats.Human) return false;
            var rounds=group.ReportedAmmo;
            return rounds.stock>=0 && rounds.stock<rounds.capacity;
        }

        internal bool ContactAtStop(Site site,Group target,Site pickup,Vector2 anchor,out Site danger)
        {
            danger=pickup!=null && Contested(pickup) ? pickup : site!=null && Contested(site) ? site : null;
            return danger!=null || target!=null && pickup==null &&
                (Contested(target) || target.EnRoute && Contested(Desk(target.Side),anchor,Ticks));
        }

        bool WaitForSupply(Section s,SupplyLine line,Vector2 anchor)
        {
            var target=line.Target;
            var site=line.Destination;
            bool unloading=site!=null && line.Stage==SupplyStage.Unloading && !s.Leader.TravelPending &&
                line.Bay is Vector2 bay && DistanceSquared(s.Position,bay)<=SupplyRun.DockReach*SupplyRun.DockReach;
            // An empty truck still loads at a quiet pickup, so it is ready
            // when the group needs stores or the fighting ends.
            bool fighting=ContactAtStop(unloading?null:site,target,line.Loading?line.Source:null,anchor,out var unsafeSite);
            // Keep the quiet period even if a stocked report intervenes.
            bool holding=line.ClearAt!=0 && line.Stage==SupplyStage.Waiting && line.Bay.HasValue;
            if (fighting) line.ClearAt=-1;
            else if (line.ClearAt<0) line.ClearAt=Ticks+ResumeTicks;
            else if (Ticks>=line.ClearAt) line.ClearAt=0;
            if (target!=null && !line.Loading && !NeedsStores(target))
            {
                StandBy(s,line,SupplyWait.Stocked,group:target);
                return true;
            }
            if (line.ClearAt==0)
            {
                if (!holding) return false;
                ReleaseStop(line);
                Desk(s.Side).LogAt(Ticks,$"{s.Call} / resuming supply to {line.Recipient}",false,line.Truck.Position);
                return false;
            }

            if (holding && (!fighting || line.WaitSite==unsafeSite)) return true;
            ReleaseStop(line);
            // Resuming a paused site route can land in its quiet period.
            var danger=unsafeSite ?? site;
            line.Set(SupplyStage.Waiting,danger,danger==null ? target : null,SupplyWait.Contact);
            var point=s.Position;
            if (unsafeSite==null && fighting || Contested(Desk(s.Side),point,Ticks) ||
                unsafeSite is { Capture:>0 } && DistanceSquared(point,unsafeSite.Position)<ContestRadius*ContestRadius)
                point=Standoff(s.Company,Desk(s.Side),Map,Ticks,unsafeSite?.Position ?? anchor,s.Position,line.Source.Position);
            line.Bay=point;
            if (DistanceSquared(point,s.Position)<=SupplyRun.DockReach*SupplyRun.DockReach)
                StopSupplyTravel(s,"Supply wait");
            else Transmit(s,Intent.Supply,point,"Supply");
            if (!holding) Desk(s.Side).LogAt(Ticks,$"{s.Call} / holding back from {line.Recipient}",true,line.Truck.Position);
            return true;
        }

        void LostTruck(Section s,SupplyLine line)
        {
            SetSupply(s,null);
            Desk(s.Side).LogAt(Ticks,$"{s.Call} lost / supply to {line.Recipient} stopped",true,line.Truck.Position);
            var site=line.Destination;
            var target=line.Target;
            if (site!=null ? !CanSupplyTo(site) : !CanSupplyGroup(target)) return;
            var source=SupplyPickup(site,target);
            var truck=SupplyTruck(source,site,target);
            if (truck==null || AssignSupply(truck,source,site,target)!=null) return;

            var next=truck.Supply;
            next.TakeOver(s.Call);
            // A later section can get its distribution turn in this same tick.
            next.RetryAt=Ticks+10;
            Desk(s.Side).LogAt(Ticks,$"{truck.Call} / took over supply to {line.Recipient} from {s.Call}",false,truck.Position);
        }

        void AdvanceSupply(Section s,SupplyLine line)
        {
            if (s.Wiped || !s.Leader.Mobile) { LostTruck(s,line); return; }
            if (s.Safe) { SetSupply(s,null); return; }
            if (line.Bay==null && !line.Blocked && Ticks<line.RetryAt) return;
            var site=line.Destination;
            var target=line.Target;
            var recipient=target==null ? null : Team(target);
            if (site!=null ? !CanSupplyTo(site) : recipient.Wiped || recipient.Safe)
            {
                CancelSupply(line.Truck);
                Desk(s.Side).LogAt(Ticks,$"{s.Call} / Supply line lost",true,
                    line.Truck.ReportedAt>=0 ? line.Truck.Position : null,line.Truck.ReportedAt>=0 ? line.Truck.ReportedAt : Ticks);
                return;
            }
            // A new truck owns its route immediately, but must clear the entry lane first.
            if (line.Truck.Issued==0 && s.MembersInTransit) return;
            if (site!=null && (site.Priority==Urgency.Paused || site.Ammo>=site.Goal))
            {
                StandBy(s,line,site.Priority==Urgency.Paused ? SupplyWait.Paused : SupplyWait.Stocked,site);
                return;
            }

            var anchor=SupplyHalt(site,target);
            // Keep a working pickup for this leg only. Recheck it on a loss,
            // an empty shelf or a warning, even while the truck is driving.
            var source=line.Source;
            if (line.Loading && (line.Stage!=SupplyStage.Loading || !CanSupplyFrom(source) || !CanLoad(source,target,s)))
            {
                source=SupplyPickup(site,target,s);
                if (source!=line.Source && s.Reserve>=MinimumLoad(target)) line.Loading=false;
                else if (source!=null && line.Source!=source)
                {
                    ReleaseStop(line);
                    line.Balked=null;
                    line.Source=source;
                }
            }
            bool waiting=WaitForSupply(s,line,anchor);
            // Safety can supersede a message still on the radio. Ordinary
            // legs must wait until the previous order reaches the driver.
            if (s.AwaitingOrder(line.Truck) || waiting && (site!=null || s.Leader.TravelPending || s.Reserve==0)) return;
            // Keep the pickup until everyone boards. WaitForSupply can still order a retreat.
            if (!waiting && AwaitingPassengers(line.Truck)) return;

            if (line.Loading && !waiting)
            {
                int want=site==null ? s.Capacity : Mathf.Min(s.Capacity,site.Goal-site.Ammo-Pending(s.Company,site,requester:line));
                if (want<=0) { StandBy(s,line,SupplyWait.Inbound,site); return; }
                if (source==null) { StandBy(s,line,SupplyWait.NoStores); return; }
                if (!SupplyStop(s,line,source,source.Position,s.Company.ResupplyReach,SupplyStage.Loading)) return;
                int minimum=Floor(s.Company,source);
                int available=source.Ammo-minimum;
                if (s.Reserve<want)
                {
                    Transfer(ref source.Ammo,ref s.Reserve,want,Mathf.Min(available,FreightRate));
                    s.BeginTransfer(Ticks);
                    ReportStock(s.Company,source);
                }
                line.Set(SupplyStage.Loading);
                line.Loading=s.Reserve<want && source.Ammo>minimum;
                line.Anchor=null;
                return;
            }

            // Reports decide travel. A parked truck can still hand over stores
            // to the actual recipient alongside it, even on standby.
            int before=s.Reserve;
            if (site!=null)
            {
                if (!SupplyStop(s,line,site,site.Position,s.Company.ResupplyReach,SupplyStage.Delivering)) return;
                // Keep room for loads which have already left an automatic
                // pickup or are being carried back by the post's own runners.
                int goal=site.Goal-Pending(s.Company,site,unloading:true);
                if (site.Ammo>=goal) { StandBy(s,line,SupplyWait.Inbound,site); return; }
                Transfer(ref s.Reserve,ref site.Ammo,goal,FreightRate);
                ReportStock(s.Company,site);
            }
            else
            {
                int reach=s.Company.TruckReach;
                if (!waiting && !SupplyStop(s,line,null,anchor,reach,SupplyStage.Delivering)) return;
                bool vehicle=!recipient.Stats.Human;
                if (DistanceSquared(s.Position,recipient.Position)>reach*reach || !recipient.Leader.Mobile ||
                    vehicle && recipient.Leader.TravelPending)
                {
                    if (!waiting) line.Set(SupplyStage.Waiting,group:target,wait:SupplyWait.Rendezvous);
                    return;
                }
                if (ReceiveStores(recipient,ref s.Reserve,TruckRate,true)==0)
                {
                    if (waiting) return;
                    line.Loading=vehicle && recipient.Leader.NeedsVehicleAmmo && s.Reserve<recipient.Stats.RoundCost;
                    if (!line.Loading) StandBy(s,line,SupplyWait.Stocked,group:target);
                    return;
                }
                if (vehicle) recipient.BeginTransfer(Ticks);
            }
            line.Delivered+=before-s.Reserve;
            s.BeginTransfer(Ticks);
            if (!waiting) line.Set(SupplyStage.Unloading);
            line.Loading=s.Reserve==0;
        }

        const float BayStandoff=4.5f, BaySpacing=7;
        readonly List<Vector2> dock=new(12), dockRoute=new(16);

        // Three bays on each face, rear first to break ties between routes.
        // The rear is the side towards the home yard, turned
        // away from the nearest hostile base headquarters has had reported.
        // Bays in a trench or across the door are left out; whether one is
        // free and reachable right now is for the truck to find out.
        internal void Bays(Force f,Site site,List<Vector2> bays)
        {
            bays.Clear();
            var safe=f.Sites[0].Position-site.Position;
            safe=safe.sqrMagnitude>1 ? safe.normalized : Vector2.zero;
            float nearest=float.PositiveInfinity;
            var threat=site.Position;
            foreach (var known in Desk(f.Side).KnownBases)
            {
                float d=(known.Value-site.Position).sqrMagnitude;
                if (d<nearest) { nearest=d; threat=known.Value; }
            }
            if (nearest>1 && nearest<float.PositiveInfinity) safe+=(site.Position-threat).normalized*.75f;
            if (safe.sqrMagnitude<.01f) safe=Vector2.left*System.Math.Sign(f.Side);
            var back=Footprint.ToWorld(Vector2.down,Vector2.zero,site.Yaw);
            var right=Vector2.Perpendicular(back);
            var plan=site.Plan;
            bool main=site==f.Sites[0];
            int used=0;
            for (int rank=0;rank<4;rank++)
            {
                int face=-1;
                float top=float.NegativeInfinity;
                for (int k=0;k<4;k++)
                {
                    if ((used&(1<<k))!=0) continue;
                    float score=Vector2.Dot(Normal(k),safe);
                    if (score>top) { top=score; face=k; }
                }
                used|=1<<face;
                // The starting yard keeps a round area clear, not a footprint.
                float edge=main ? 7.65f : (face&1)==0 ? plan.Depth*.5f : plan.Width*.5f;
                var normal=Normal(face);
                var along=Vector2.Perpendicular(normal);
                for (int slot=0;slot<3;slot++)
                {
                    var bay=site.Position+normal*(edge+BayStandoff)+along*((slot==2 ? -1 : slot)*BaySpacing);
                    if (!Map.Size.Inside(bay,2) || Map.Routes.InTrench(bay) ||
                        site.Host!=null && DistanceSquared(bay,site.Host.Door)<25) continue;
                    Map.Routes.MarkFace(bay,normal);
                    bays.Add(bay);
                }
            }
            Vector2 Normal(int k) => k switch { 0=>back, 1=>right, 2=>-back, _=>-right };
        }

        // Without a truck origin, show an available bay in safety order.
        // A truck on the job reports its own choice in SupplyRun.Bay or SupplyLine.Bay.
        public bool DropPoint(Site site,out Vector2 bay)
        {
            bay=default;
            if (site==null || site.Side!=Viewer || !Of(site.Side).Sites.Contains(site)) return false;
            Bays(Of(site.Side),site,dock);
            foreach (var candidate in dock)
            {
                if (!Map.Routes.Free(candidate,Travel.Wheel) || Map.Routes.BayTaken(candidate,null)) continue;
                bay=candidate;
                return true;
            }
            return false;
        }

        bool SupplyStop(Section s,SupplyLine line,Site stop,Vector2 at,int reach,SupplyStage leg)
        {
            // A stationary truck can serve a moving group alongside it.
            // A building accepts a delivery only from an actual docking spot.
            const float tolerance=SupplyRun.DockReach;
            bool baysReady=false;
            if (line.Apron is Vector2 apron && line.BayLeg==leg)
            {
                if (s.Leader.Walking && s.Destination!=apron)
                {
                    // A radio delay may have let a teammate take the stop.
                    ReleaseStop(line);
                }
                else
                {
                    Map.Routes.HoldBay(line,apron);
                    if (s.Leader.Walking) return false;
                }
            }
            if (stop==null)
            {
                if (!s.Leader.TravelPending)
                {
                    if (DistanceSquared(s.Position,line.Target.Position)<=reach*reach)
                    {
                        Map.Routes.LeaveBay(line);
                        return true;
                    }
                    if (DistanceSquared(s.Position,at)<=reach*reach)
                    {
                        line.Set(SupplyStage.Waiting,group:line.Target,wait:SupplyWait.Rendezvous);
                        return false;
                    }
                }
                // Ignore small report changes only while driving. A parked truck must be within reach.
                else if (line.Anchor is Vector2 sent && DistanceSquared(sent,at)<=20*20)
                {
                    line.Set(leg,group:line.Target.EnRoute ? line.Target : null);
                    if (line.Bay is Vector2 held) Map.Routes.HoldBay(line,held);
                    return false;
                }
            }
            else if (!s.Leader.TravelPending && DistanceSquared(s.Position,at)<=reach*reach)
            {
                if (line.BayLeg!=leg || !line.Bay.HasValue)
                {
                    Bays(s.Company,stop,dock);
                    baysReady=true;
                    foreach (var point in dock)
                    {
                        if (DistanceSquared(s.Position,point)>tolerance*tolerance ||
                            Map.Routes.BayTaken(point,line,s.Leader.Driver)) continue;
                        line.Apron=null;
                        line.Bay=point;
                        line.BayLeg=leg;
                        break;
                    }
                }
                if (line.BayLeg==leg && line.Bay is Vector2 pad &&
                    DistanceSquared(s.Position,pad)<=tolerance*tolerance)
                {
                    Map.Routes.HoldBay(line,pad);
                    return true;
                }
            }
            if (stop!=null && s.Leader.Walking && DistanceSquared(s.Destination,at)<=reach*reach)
            {
                if (line.Bay is Vector2 held && line.BayLeg==leg) Map.Routes.HoldBay(line,held);
                return false;
            }
            if (Ticks<line.RetryAt) return false;
            line.RetryAt=Ticks+40;
            if (line.BayLeg!=leg) { line.BayLeg=leg; line.Bay=line.Balked=null; }
            // Sent to a bay five seconds ago or more and stopped short of it.
            else if (line.Bay is Vector2 missed && Ticks-line.BayAt>=100) line.Balked=missed;
            if (stop!=null)
            {
                if (!baysReady) Bays(s.Company,stop,dock);
                for (int i=dock.Count-1;i>=0;--i)
                    if (!OpenBay(s,dock[i],at,reach)) dock.RemoveAt(i);
                if (SupplyRun.BestBay(Map.Routes,s.Position,stop,dock,line,s.Leader.Driver,line.Balked,dockRoute,out bool busy) is Vector2 bay)
                {
                    SendToBay(s,line,bay,leg);
                    return false;
                }
                if (busy && Map.Routes.WaitApron(line,s.Leader.Driver,s.Position,stop.Position,out var point,this,s))
                {
                    line.Bay=null;
                    line.Apron=point;
                    line.Set(SupplyStage.Blocked,stop);
                    if (DistanceSquared(point,s.Position)>tolerance*tolerance)
                        Transmit(s,Intent.Supply,point,"Supply");
                    return false;
                }
            }
            // Only a moving group lacks fixed receiving points.
            if (stop==null)
            {
                float start=Mathf.Atan2(s.Position.y-at.y,s.Position.x-at.x);
                for (int i=0;i<16;++i)
                {
                    float angle=start+((i+1)/2)*(i%2==0 ? 1 : -1)*Mathf.PI/8;
                    var near=at+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*(reach-4);
                    if (!Map.Routes.NearestReachable(s.Position,near,Travel.Wheel,out var bay,3) ||
                        Contested(Desk(s.Side),bay,Ticks) || Map.Routes.BayTaken(bay,line,s.Leader.Driver) ||
                        !OpenBay(s,bay,at,reach)) continue;
                    line.Anchor=at;
                    SendToBay(s,line,bay,leg);
                    return false;
                }
            }
            line.Apron=line.Bay=null;
            Map.Routes.LeaveBay(line);
            line.Set(SupplyStage.Blocked,stop,stop==null ? line.Target : null);
            return false;
        }

        internal bool ApronClear(Section assigned,Vector2 at) =>
            !DeliveryLane(at,Routes.WreckSize(Role.Hauler).magnitude) &&
            (assigned==null || Alongside(assigned,at)==at);

        bool OpenBay(Section s,Vector2 bay,Vector2 at,int reach)
        {
            if (DistanceSquared(bay,at)>reach*reach || s.Company.Inbound.Reserved(bay,4) || Alongside(s,bay)!=bay) return false;
            foreach (var site in s.Company.Sites)
                if (site.Run is SupplyRun run && (DistanceSquared(bay,run.Base)<64 || DistanceSquared(bay,run.Home)<64))
                    return false;
            return true;
        }

        void SendToBay(Section s,SupplyLine line,Vector2 bay,SupplyStage leg)
        {
            line.Set(leg,group:leg==SupplyStage.Delivering && line.Target?.EnRoute==true ? line.Target : null);
            line.Apron=null;
            if (line.Bay!=bay) line.BayAt=Ticks;
            line.Bay=bay;
            Map.Routes.HoldBay(line,bay);
            Transmit(s,Intent.Supply,bay,"Supply");
        }
    }
}
