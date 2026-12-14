using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Freight { Loading, Outbound, Unloading, Homebound, Blocked, Wrecked }

    // Cargo is credited at unloading. A broken route keeps the same truck and cargo
    // in the world until the road is traversable again.
    public sealed class SupplyRun
    {
        public const int Shipment = 32;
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
        float speed;
        public float Speed => Vector2.Distance(Position,Previous)/Skirmish.Step;
        public bool Linked => deliveredSinceLoss && State != Freight.Blocked;
        // A failed delivery physically returns its stores to the pickup.
        public bool Loaded => !Wrecked && (outbound && State!=Freight.Loading || TurnedBack && Cargo>0);
        // Retarget can set Homebound before this truck gets its planning slot.
        public bool Moving => (State == Freight.Outbound || State == Freight.Homebound) && cursor < route.Count;
        internal readonly RoadUser Driver;
        internal Vector2 RoadTarget => Moving && cursor < route.Count ? route[cursor] : Position;
        // For the progress watchdog: where this leg ends and how far is left.
        internal Vector2 LegEnd => route.Count > 0 ? route[route.Count-1] : Position;
        internal float RouteLeft
        {
            get
            {
                if (!Moving || cursor >= route.Count) return 0;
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
        public Vector2 Home => home;
        // The pad at the main yard this truck was first given.
        internal readonly Vector2 Base;
        internal bool Decided;
        internal int WaitKind=-1;
        // Turned back from a road it could not get along; the dispatcher keeps
        // it off that road for a while.
        internal bool TurnedBack;
        // The network spreads route planning: at most one truck a tick, and
        // not on the tick the ground changed. Trucks on their own always may.
        internal bool MayPlan = true, Planned;
        internal int Seen = -1;
        internal Site Avoid;
        internal int AvoidUntil;
        internal Site WaitAbout;
        readonly List<Vector2> route = new List<Vector2>();
        bool outbound = true, deliveredSinceLoss;
        int cursor, revision = -1;
        float wait = 3;
        internal float HandlingLeft => Mathf.Max(0,wait);

        public SupplyRun(Battlefield map,Vector2 site,Vector2 yard)
        {
            Driver=new RoadUser(null,this);
            home = map.Routes.LoadingPad(yard + new Vector2(3*Mathf.Sign(site.x-yard.x+.001f),-12));
            baseCenter=site;
            Position = Previous = Base = home;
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
            DamageTick=tick;
            ReplacementRemaining=ReplacementTicks;
            deliveredSinceLoss=false;
            Cargo=0;
            Previous=Position;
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
            if (!roads.Nearest(home,Travel.Wheel,out var pad,8)) return;
            foreach (var user in roads.Traffic)
                if (user!=Driver && (user.At-pad).sqrMagnitude<36) return;
            Position=Previous=pad;
            Facing=Vector2.right;
            State=Freight.Loading;
            DamageTick=-1;
            outbound=true;
            wait=3;
            Throttle=1;
        }

        // Give a parked truck a new job. If the pickup is another pad it drives
        // there empty first, then loads.
        internal void Retarget(Vector2 pad,Vector2 site)
        {
            baseCenter=site;
            Idle=false;
            if ((pad-home).sqrMagnitude<.01f) return;
            home=pad;
            if (State!=Freight.Loading || Wrecked) return;
            outbound=false;
            State=Freight.Homebound;
            wait=0;
            revision=-1;
        }

        // Parked to load at its pad, or short of it where the yard's approach is
        // held (PassVehicle parks it within 45 m).
        internal bool AtHome => State==Freight.Loading && (Position-home).sqrMagnitude<45*45;

        internal void PullOver(Vector2 turn,Vector2 shoulder)
        {
            route.Insert(cursor,turn);
            route.Insert(cursor,shoulder);
            if ((Position-turn).sqrMagnitude>.01f) route.Insert(cursor,turn);
            UpdateRoad();
        }

        readonly List<Vector2> bypass=new();
        Vector2 diversionStart;
        int committedTicks;
        bool ParkAtYard(Vector2 obstruction)
        {
            if (outbound || State!=Freight.Homebound || (Position-home).sqrMagnitude>=45*45 ||
                (obstruction-home).sqrMagnitude>=45*45) return false;
            State=Freight.Loading;
            wait=17;
            outbound=true;
            revision=-1;
            speed=0;
            route.Clear();
            cursor=0;
            Road.Clear();
            return true;
        }

        internal void PassVehicle(Routes roads,Vector2 at,Vector2 facing,bool pedestrian=false)
        {
            // Nearly home with vehicles parked across the way in (armour holding
            // the yard): park and load here. Detouring to the other approach,
            // held too, sent a truck round the yard for fourteen minutes.
            if (ParkAtYard(at)) return;
            // Don't immediately abandon a diversion for the original blocked
            // lane. Try again if we actually get held here, or leave the queue.
            const int patience=12*20;
            if (committedTicks>0 && (Position-diversionStart).sqrMagnitude<15*15) return;
            if (route.Count == 0 || !roads.Around(Position,route[route.Count-1],at,facing,Travel.Wheel,bypass,pedestrian)) return;
            // Near either end, two occupied approaches can send a truck back
            // and forth around the valley. Before reversing for a long bypass,
            // give a temporary blockage time to clear (MakeWay asks at 10 s).
            // Include the last 15 m of following distance outside the yard.
            float approach=outbound ? 45 : 60;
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

        bool Plan(Routes roads)
        {
            committedTicks=0;
            if (!outbound) return roads.YardRoute(Position,home,route);
            // Start with the nearest bay. If a wall forces a big detour, sample
            // its neighbours while there is search budget, keeping a valid
            // route even when no optional search completes.
            const float radius=9.5f;
            var offset=Position-baseCenter;
            var axis=offset.sqrMagnitude>.01f ? offset.normalized : Vector2.left;
            var side=Vector2.Perpendicular(axis);
            float direct=Mathf.Abs(offset.magnitude-radius);
            float best=float.PositiveInfinity;
            // Each viable bay costs a full wheel search and corner fit.
            // Try one improvement, never cap attempts to find a first route.
            int alternatives=1;
            // A bay where another vehicle stands is taken: use one only when
            // every bay is.
            for (int pass=0;pass<2 && best==float.PositiveInfinity;pass++)
            for (int i=0;i<12;i++)
            {
                float angle=(i%2==0?1:-1)*((i+1)/2)*Mathf.PI/6;
                var bay=baseCenter+(axis*Mathf.Cos(angle)+side*Mathf.Sin(angle))*radius;
                if (!roads.Free(bay,Travel.Wheel) || pass==0 && Taken(roads,bay)) continue;
                bool optional=best<float.PositiveInfinity;
                if (optional && (!roads.Spare || alternatives--==0)) break;
                var path=optional ? bypass : route;
                if (!roads.YardRoute(Position,bay,path)) continue;
                float length=0;
                var from=Position;
                foreach (var point in path)
                {
                    length+=Vector2.Distance(from,point);
                    from=point;
                }
                if (length>=best) continue;
                best=length;
                if (optional)
                {
                    route.Clear();
                    route.AddRange(path);
                }
                if (best<=direct*1.15f+6) break;
            }
            return best<float.PositiveInfinity;
        }

        bool Taken(Routes roads,Vector2 bay)
        {
            foreach (var user in roads.Traffic)
                if (user!=Driver && !user.Moving && (user.At-bay).sqrMagnitude<7*7) return true;
            return false;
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

        const float CruiseSpeed=6.77f;
        const int TurnBackTicks=600;

        public int Tick(Battlefield map)
        {
            if (Wrecked) { Replace(map.Routes); return 0; }
            if (revision!=map.Routes.RevisionOf(Travel.Wheel) && !map.Routes.Free(Position,Travel.Wheel))
            {
                speed=0;
                if (!map.Routes.Nearest(Position,Travel.Wheel,out var free)) return 0;
                Position=free;
                revision=-1;
            }
            if (committedTicks>0) --committedTicks;
            Previous = Position;
            // Clearance brakes for a walker beside the rear half of the hull,
            // but only requests a bypass for obstacles ahead. After the same
            // five-second grace, use the normal blocked-yard stop here too.
            if (Driver.Still>=100 && Throttle==0 && Driver.HeldBy is { Mobile:true } walker &&
                Vector2.Dot(walker.Position-Position,Facing)<=0 && ParkAtYard(walker.Position))
                return 0;
            // Held still by someone down in the road with no way round, or by
            // anything for half a minute: turn back rather than wait for ever
            // and hold up everyone behind.
            if (outbound && State==Freight.Outbound &&
                (Driver.Still>=240 && Driver.HeldBy is { Mobile: false } || Driver.Still>=TurnBackTicks))
            {
                outbound=false;
                State=Freight.Homebound;
                TurnedBack=true;
                revision=-1;
                speed=0;
            }
            int roadRevision=map.Routes.RevisionOf(Travel.Wheel);
            if (State == Freight.Blocked && revision == roadRevision) return 0;
            if (Idle && State==Freight.Loading) return 0;
            if (wait > 0)
            {
                wait -= Skirmish.Step;
                if (wait > 0) return 0;
                if (State == Freight.Unloading)
                {
                    ++Deliveries;
                    deliveredSinceLoss=true;
                    outbound = false;
                    revision = -1;
                    return Shipment;
                }
            }
            if (revision != roadRevision && revision >= 0 && State != Freight.Blocked && StillOpen(map.Routes))
                revision = roadRevision;
            if (revision != roadRevision)
            {
                if (!MayPlan) return 0;
                Planned = true;
                revision = roadRevision;
                cursor = 0;
                if (!Plan(map.Routes))
                {
                    State = Freight.Blocked;
                    return 0;
                }
                State = outbound ? Freight.Outbound : Freight.Homebound;
                UpdateRoad();
                speed=0;
                return 0;
            }
            if (Driver.Waiting) { speed=0; return 0; }
            // A plan or detour can leave nothing to drive: the truck is already
            // where it was going.
            if (cursor >= route.Count) return Arrive();
            Vector2 to = route[cursor];
            float bend=Vector2.SignedAngle(Facing,to-Position);
            float remaining=Vector2.Distance(Position,to);
            if (remaining>.03f)
            {
                float maxTurn=Mathf.Lerp(56,28,speed/CruiseSpeed)*Skirmish.Step;
                Facing=(Quaternion.AngleAxis(Mathf.Clamp(bend,-maxTurn,maxTurn),Vector3.forward)*Facing).normalized;
                float turnLimit=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(7,40,Mathf.Abs(bend)));
                float target=Mathf.Min(CruiseSpeed*Throttle*turnLimit,Routes.RoadSpeed(route,cursor,Position,CruiseSpeed,2.6f,2.2f));
                float nextSpeed=Mathf.MoveTowards(speed,target,(speed<target?2.15f:Throttle<.6f?9:3.2f)*Skirmish.Step);
                speed=Driver.CheckSpeed(speed,nextSpeed,3.2f);
                if (Mathf.Abs(bend)>=40 || Throttle<=0) speed=0;
                var next=Vector2.MoveTowards(Position,to,Skirmish.Step*speed);
                if ((next-to).sqrMagnitude<=.001f) next=to;
                // The centre must reach the bend before starting the next
                // segment. Even a small early turn can cut a blocked corner.
                if (!map.Routes.OpenSegment(Position,next,Travel.Wheel))
                {
                    speed=0;
                    revision=-1;
                    return 0;
                }
                Position=next;
            }
            else if (map.Routes.OpenSegment(Position,to,Travel.Wheel)) Position=to;
            else { revision=-1; return 0; }
            if (Position!=to || ++cursor < route.Count) return 0;
            return Arrive();
        }

        int Arrive()
        {
            State = outbound ? Freight.Unloading : Freight.Loading;
            wait = outbound ? 4 : 17;
            outbound = true;
            revision = -1;
            return 0;
        }
    }
}
