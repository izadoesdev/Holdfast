using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Reverse insertion keeps the original tie order, even on tile boundaries.
    internal sealed class RoadGrid
    {
        // Include the next parked vehicle beside the one we first notice,
        // so its occupied shoulder isn't mistaken for an open lane.
        internal const int Range=24, Approach=14, ParkedRange=Approach+2;
        readonly FieldSize size;
        readonly int Columns;
        readonly int[] heads;

        internal RoadGrid(FieldSize size)
        {
            this.size=size;
            Columns=size.Width/Range+1;
            heads=new int[Columns*(size.Height/Range+1)];
        }

        (int index,int next)[] links=new (int,int)[512];
        int used;

        void Reset(int count,int maxLinks,bool dense=false)
        {
            if (!dense) System.Array.Clear(heads,0,heads.Length);
            used=0;
            // All old links are dead. Grow without copying them.
            if (links.Length<=count*maxLinks) links=new (int,int)[Mathf.Max(links.Length*2,count*maxLinks+1)];
        }

        void Insert(int i,Vector2 at,int r)
        {
            int x=(int)at.x, y=(int)at.y;
            int x0=Mathf.Max(0,x-r)/Range,x1=Mathf.Min(size.Width,x+r)/Range;
            int y0=Mathf.Max(0,y-r)/Range,y1=Mathf.Min(size.Height,y+r)/Range;
            for (int row=y0*Columns;row<=y1*Columns;row+=Columns)
            for (int cell=row+x0;cell<=row+x1;cell++)
            {
                ref int head=ref heads[cell];
                links[++used]=(i,head);
                head=used;
            }
        }

        internal void Build(List<RoadUser> traffic)
        {
            Reset(traffic.Count,9);
            for (int i=traffic.Count-1;i>=0;i--)
            {
                var driver=traffic[i];
                Insert(i,driver.At,driver.Parked ? ParkedRange : Range);
            }
        }

        internal void BuildPairs(List<RoadUser> traffic)
        {
            // A 25 m query can just span four 24 m cells on either axis.
            Reset(Mathf.Max(0,traffic.Count-1),16);
            for (int i=traffic.Count-1;i>=0;i--)
            {
                var driver=traffic[i];
                driver.TrafficIndex=i;
                // Each row sees only later drivers. Driver zero still needs
                // its row, but no earlier row can look it up.
                driver.PairHead=First(driver.At);
                if (i>0) Insert(i,driver.At,RoadUser.MeetingRange);
            }
        }

        readonly List<RoadUser> requests=new(32);

        internal bool ReserveStreets(Routes roads,int tick)
        {
            requests.Clear();
            roads.Streets.Clear();
            bool active=false;
            foreach (var driver in roads.Traffic)
            {
                active=active || driver.Moving || driver.YieldingTo!=null;
                if (!driver.RequestStreet(roads,tick))
                {
                    if (driver.OwnsStreet) roads.Streets.Add(driver);
                    continue;
                }
                int i=requests.Count;
                while (i>0 && driver.Precedes(requests[i-1])) --i;
                requests.Insert(i,driver);
            }
            foreach (var driver in requests) driver.ReserveStreet(roads,tick);
            return active;
        }

        internal void Meet(Routes roads,int tick)
        {
            var traffic=roads.Traffic;
            // Parked hulls still update street ownership, but have no pairs to resolve.
            if (!ReserveStreets(roads,tick)) return;
            // For tiny convoys there are fewer pairs than grid insertions.
            bool indexed=traffic.Count>=8;
            if (indexed) BuildPairs(traffic);
            // Losing a supply site can remove its truck between snapshots.
            // Check its slot in this snapshot before visiting any pairs.
            foreach (var driver in traffic)
            {
                if (driver.YieldingTo is not { } passing) continue;
                int index=passing.TrafficIndex;
                if (indexed ? (uint)index>=traffic.Count || traffic[index]!=passing : !traffic.Contains(passing))
                    driver.YieldingTo=null;
                else if (indexed && (driver.At-passing.At).sqrMagnitude>RoadUser.MeetingRange*RoadUser.MeetingRange)
                    // Distant agreements still expire. Only the earlier
                    // driver's row can contain the pair.
                    traffic[Mathf.Min(driver.TrafficIndex,index)].PairHead=-1;
            }
            for (int i=0;i<traffic.Count-1;i++)
            {
                var driver=traffic[i];
                if (!indexed || driver.PairHead<0)
                {
                    for (int j=i+1;j<traffic.Count;j++) driver.Meet(traffic[j],roads,tick);
                    continue;
                }
                for (int link=driver.PairHead;link!=0;link=Next(link))
                    driver.Meet(traffic[Index(link)],roads,tick);
            }
        }

        internal void BuildHulls(List<Person> vehicles,int tick,bool dense=false)
        {
            Reset(vehicles.Count,4,dense);
            for (int i=vehicles.Count-1;i>=0;i--)
            {
                var b=vehicles[i];
                if (b.Team.Safe || b.Recovered || b.Team.Stats.Travel!=Travel.Wheel || b.WreckExpired(tick)) continue;
                if (dense) { links[used+1]=(i,used); ++used; }
                else Insert(i,b.Position,Routes.HullRange+1); // Up to half a metre of correction per vehicle.
            }
            // One shared list for an exceptional pile-up. Further pushes
            // can't invalidate it, so at most one refresh is needed per tick.
            if (dense) System.Array.Fill(heads,used);
        }

        internal int First(Vector2 p) => heads[(int)p.y/Range*Columns+(int)p.x/Range];
        internal int Next(int link) => links[link].next;
        internal int Index(int link) => links[link].index;
    }

    internal readonly struct RoadSample
    {
        internal readonly Vector2 At, Axis, Half;
        internal readonly float Speed;

        internal RoadSample(RoadUser driver)
        {
            At=driver.At;
            Axis=driver.TravelAxis;
            Speed=driver.Speed;
            Half=driver.Half;
        }
    }

    internal sealed partial class RoadUser
    {
        internal int PersistentId;
        internal bool OwnsStreet { get; private set; }
        int requested=-1, streetRevision;
        bool entered, parkedInStreet;
        int pinchLeg;
        Routes.Strip pinchEnd;
        float entrance;
        Vector2 mouth, entrySample;
        readonly List<Routes.Strip> street=new(8);
        const float LaneWidth=2.1f, ExitRoom=10;

        internal bool Precedes(RoadUser other)
        {
            if (requested!=other.requested) return requested<other.requested;
            if (Side!=other.Side) return Side<other.Side;
            if ((vehicle==null)!=(other.vehicle==null)) return vehicle!=null;
            return PersistentId<other.PersistentId;
        }

        internal bool StreetBlocks(Vector2 at,Vector2 axis,Vector2 half)
        {
            // A finished trip occupies just the hull, not the unused bends and exit.
            if (parkedInStreet) return Routes.Gap(Routes.WreckSize(Chassis),Facing,half,axis,At-at)<=0;
            foreach (var strip in street)
                if (strip.Touches(at,axis,half)) return true;
            return false;
        }

        bool InStreet(RoadUser driver) =>
            StreetBlocks(driver.At,driver.Facing,Routes.WreckSize(driver.Chassis));

        // Protect the exit in the grant, but parking beyond the narrow
        // stretch must free it once the last corner leaves the pinch.
        bool InPinch()
        {
            var half=Routes.WreckSize(Chassis);
            for (int i=0;i<pinchLeg;i++)
                if (street[i].Touches(At,Facing,half)) return true;
            return pinchEnd.Touches(At,Facing,half);
        }

        bool OverlapsStreet(RoadUser other)
        {
            foreach (var a in street)
                if (other.StreetBlocks(a.Center,a.Axis,a.Half)) return true;
            return false;
        }

        internal bool RequestStreet(Routes roads,int tick)
        {
            int revision=roads.RevisionOf(Travel.Wheel);
            if (OwnsStreet && !Wreck && !(parkedInStreet && Moving))
            {
                // Retain every bend until the trailing corner clears, even
                // through a stop, gear change or an interrupted route.
                if (InPinch() && (revision==streetRevision || roads.SingleTrack(At) || roads.SingleTrack(mouth)))
                {
                    entered=true;
                    streetRevision=revision;
                    return false;
                }
                if (!entered && Moving && revision==streetRevision && Vector2.Dot(mouth-At,Forward)>0 &&
                    Battlefield.DistanceToLine(mouth,At,Target)<2 && Still<40) return false;
            }
            if (entered || Wreck || !Moving && Still==0) requested=-1;
            OwnsStreet=entered=parkedInStreet=false;
            street.Clear();
            if (!Moving || YieldingTo!=null || ReverseStop.HasValue || !TraceStreet(roads)) return false;
            streetRevision=revision;
            if (requested<0 || (mouth-entrySample).sqrMagnitude>16) { requested=tick; entrySample=mouth; }
            return true;
        }

        // Look through bends until a full truck fits beyond the pinch.
        // The open run beyond it belongs to the same atomic request.
        bool TraceStreet(Routes roads)
        {
            float brake=vehicle!=null ? vehicle.ServiceBrake : truck.ServiceBrake;
            float look=Routes.StoppingDistance(Speed,brake)+Routes.WreckSize(Chassis).x+ExitRoom+1;
            var (path,index)=vehicle!=null ? vehicle.StreetPath : truck.StreetPath;
            var from=At;
            float distance=0, clear=0;
            bool found=false;
            do
            {
                var to=index<path.Count ? path[index] : Target;
                float length=Vector2.Distance(from,to);
                var axis=length>.001f ? (to-from)/length : Forward;
                var start=from;
                var previous=from;
                var lastPinch=from;
                int samples=Mathf.CeilToInt(length);
                for (int sample=0;sample<=samples;sample++)
                {
                    float step=Mathf.Min(sample,length);
                    float along=distance+step;
                    if (!found && along>look) return false;
                    var p=from+axis*step;
                    if (roads.CrossesPinch(previous,p))
                    {
                        if (!found)
                        {
                            entrance=along;
                            start=mouth=p;
                            found=true;
                        }
                        pinchLeg=street.Count;
                        lastPinch=p;
                        clear=along+ExitRoom;
                    }
                    previous=p;
                    if (found && along>=clear) { to=p; break; }
                }
                if (found)
                {
                    if (pinchLeg==street.Count) pinchEnd=new Routes.Strip(start,lastPinch,LaneWidth,.55f);
                    // A short order can end in the lane. Reserve clearance
                    // beyond the stop without adding a waypoint to the order.
                    if (index+1>=path.Count && distance+length<clear)
                        to+=axis*(clear-distance-length);
                    street.Add(new Routes.Strip(start,to,LaneWidth,.55f));
                }
                distance+=found ? Vector2.Distance(from,to) : length;
                from=to;
                if (found && distance>=clear) break;
            }
            while (++index<path.Count);
            return found;
        }

        internal void ReserveStreet(Routes roads,int tick)
        {
            RoadUser blocker=null;
            var half=Routes.WreckSize(Chassis);
            var approach=new Routes.Strip(At,mouth,half.y);
            foreach (var other in roads.Traffic)
            {
                if (other==this || blocker!=null && !other.Precedes(blocker)) continue;
                if (other.OwnsStreet && OverlapsStreet(other) || InStreet(other) ||
                    approach.Touches(other.At,other.Facing,Routes.WreckSize(other.Chassis)))
                    blocker=other;
            }
            if (blocker==null)
            {
                OwnsStreet=true;
                entered=InPinch();
                roads.Streets.Add(this);
                return;
            }
            Behind=blocker;
            // Leave room for the winner to pull right out. Opposing drivers
            // must clear its exit before a reservation can be awarded.
            float room=entrance-half.x-ExitRoom-1;
            Brake(room,0);
            if (Still>=100 && tick>=retry && Vector2.Dot(Forward,blocker.Forward)<-.5f &&
                blocker.Moving && (blocker.OwnsStreet || blocker.Precedes(this)) &&
                Yield(roads,blocker,tick))
            {
                streetYield=true;
                return;
            }
            // Give the losing driver one chance to turn out before the
            // winner spends a route search on the same oncoming cab.
            if (Still<200 && blocker.Moving && Precedes(blocker) && Vector2.Dot(Forward,blocker.Forward)<-.5f) return;
            if (Still>=200 && !blocker.Moving && !blocker.Wreck && tick>=blocker.askedAt+100)
            {
                blocker.askedAt=tick;
                blocker.vehicle?.MakeWay(Forward,tick);
            }
            if (Still>=200 && Still%100==0 && Vector2.Dot(Forward,Facing)>.8f &&
                (vehicle!=null ? vehicle.Walking : truck.Moving))
            {
                var back=At-Facing*half.x;
                bool clear=CanReverse(roads,At,back);
                if (!clear && blocker is { Moving:true, OwnsStreet:false, ReverseStop:null, YieldingTo:null } &&
                    blocker.Precedes(this) && blocker.InStreet(this))
                {
                    // Clear a competing request before it is granted. A queued driver
                    // behind us can force a stop even when the hulls would fit.
                    back=At-Facing*(half.x*.5f);
                    clear=!blocker.StreetBlocks(back,Facing,half) && CanReverse(roads,At,back) && RearLaneFree(roads,back);
                }
                if (clear)
                {
                    if (vehicle!=null) vehicle.BackOut(back);
                    else truck.BackOut(back);
                    Debug.Assert(ReverseStop==back && (vehicle!=null ? vehicle.RoadTarget : truck.RoadTarget)==back);
                    return;
                }
            }
            if (Still<100 || tick<retry || !roads.DetourSpare) return;
            retry=tick+40;
            var avoid=Still>=300 ? mouth : blocker.At;
            if (vehicle!=null) vehicle.PassVehicle(roads,avoid,blocker.Facing,tick);
            else truck.PassVehicle(roads,avoid,blocker.Facing);
        }

        bool RearLaneFree(Routes roads,Vector2 back)
        {
            var lane=new Routes.Strip(At,back-Facing*ExitRoom,LaneWidth+HalfWidth);
            foreach (var other in roads.Traffic)
                if (other!=this && lane.Touches(other.At,other.Facing,Routes.WreckSize(other.Chassis))) return false;
            return true;
        }
    }

    // One short local warning at a time per section. The driver reference is
    // for matching a fresh sighting only: listeners extrapolate the *sample*,
    // never read a hidden driver's current position, speed or destination.
    internal readonly struct TrafficCall
    {
        internal readonly RoadUser Driver;
        internal readonly Vector2 Origin;
        internal readonly RoadSample Sample;
        internal readonly int Sent, Due, Sender;
        readonly float range;

        internal TrafficCall(Person caller,RoadUser driver,int tick)
        {
            Sender=caller.Key;
            Origin=caller.Position;
            int radio=caller.Team.Radio;
            range=radio>0 ? 20 : 9;
            Sent=tick;
            Due=tick+(radio>0 ? 4-Mathf.Min(2,radio) : 5);
            Driver=driver;
            Sample=new RoadSample(driver);
        }

        internal bool HeardBy(Person listener,int tick) => Driver!=null && Sender!=listener.Key &&
            tick>=Due && tick-Sent<=14 && (listener.Position-Origin).sqrMagnitude<=range*range;
    }

    internal sealed partial class Section
    {
        TrafficCall previousCall, nextCall;

        internal ref readonly TrafficCall CallAt(int tick)
        {
            if (tick>=nextCall.Due) return ref nextCall;
            return ref previousCall;
        }

        internal void WarnTraffic(Person caller,RoadUser driver,int tick)
        {
            if (nextCall.Driver!=null && tick-nextCall.Sent<6 || caller.Pinned || tick<caller.DiveUntil ||
                caller.Duty is Duty.Evacuated or Duty.Recovering) return;
            previousCall=nextCall;
            nextCall=new TrafficCall(caller,driver,tick);
        }
    }

    public sealed partial class Skirmish
    {
        // Three files off the rear or either flank. Keep the rows outside
        // the actual chassis, including the overhang on a long truck.
        static Vector2 TransportPoint(Section vehicle,int face,int file,int row)
        {
            var hull=vehicle.Leader;
            var half=Routes.WreckSize(vehicle.Role);
            var normal=face==0 ? -hull.Facing : Vector2.Perpendicular(hull.Facing)*(face==1 ? 1 : -1);
            float edge=face==0 ? half.x : half.y;
            return hull.Position+normal*(edge+1.1f+row*1.5f)+Vector2.Perpendicular(normal)*(Production.Spread(file)*1.5f);
        }

        bool TransportClear(Section vehicle,Vector2 point,bool escape=false,Vector2? approach=null)
        {
            var start=approach??vehicle.Position;
            var roads=Map.Routes;
            if (!Map.PassableGoal(point,Travel.Foot) || !roads.OpenSegment(start,point,Travel.Foot)) return false;
            float radius=BodyGap*.5f;
            var walk=new Routes.Strip(start,point,radius,radius);
            if (!escape)
            {
                if (roads.BadLanding(point) || Map.CutWeight(point)>.45f || roads.ApproachTaken(walk,null)) return false;
                foreach (var street in roads.Streets)
                    if (street!=vehicle.Leader.Driver && street.StreetBlocks(walk.Center,walk.Axis,walk.Half)) return false;
            }

            // Freight moves after passengers. Include the braking run and a
            // launch from rest, using the live gear even on reversing strokes.
            bool Blocks(Role role,Vector2 at,Vector2 facing,bool moving,bool reverse,float speed,float brake,
                RoadUser driver=null)
            {
                if (escape || !moving) return walk.Touches(at,facing,Routes.WreckSize(role));
                float travel=Routes.StoppingDistance(speed,brake)+Mathf.Max(speed,Profile.Roster[(int)role].Speed)*Step;
                var leg=facing*(reverse ? -travel : travel);
                if (walk.Touches(at+leg*.5f,facing,Routes.Sweep(role,facing,leg))) return true;
                if (role!=Role.Hauler || driver==null) return false;
                var delta=Battlefield.NearestOnLine(at,start,point)-at;
                var axis=reverse ? -facing : facing;
                return driver.CanSweepBody(Vector2.Dot(delta,axis),Vector2.Dot(delta,Vector2.Perpendicular(axis)),
                    Routes.WreckSize(role)+Vector2.one*radius,driver.TruckTravelBound);
            }
            foreach (var other in vehicles)
                if (other.Team!=vehicle && other.HullPresent(Ticks) &&
                    Blocks(other.Team.Role,other.Position,other.Facing,other.Mobile && other.TravelPending,
                        other.Backing,other.Velocity.magnitude,other.ServiceBrake,other.Driver)) return false;
            foreach (var side in sides)
            {
                var truck=side.Inbound;
                if (!escape && truck.Reserved(walk.Center,walk.Axis,walk.Half)) return false;
                if (truck.Visible && Blocks(Role.Hauler,truck.Position,truck.Direction,true,
                    truck.State==Freight.Homebound,truck.Speed,VehicleLibrary.TruckBrake(1))) return false;
                foreach (var site in side.Sites)
                    if (!site.Lost && site.Run is { } run && (!run.Wrecked || roads.Free(run.Position,Travel.Wheel)) &&
                        Blocks(Role.Hauler,run.Position,run.Facing,run.Moving,run.Backing,run.Speed,run.ServiceBrake,run.Driver)) return false;
            }
            return true;
        }

        internal bool TransportDoor(Section vehicle,Vector2 from,out Vector2 door)
        {
            door=default;
            float best=float.PositiveInfinity;
            for (int face=0;face<3;face++)
            for (int file=0;file<3;file++)
            {
                var point=TransportPoint(vehicle,face,file,0);
                float distance=(point-from).sqrMagnitude;
                if (distance>=best || !TransportClear(vehicle,point) || !Map.Routes.Reachable(from,point,Travel.Foot)) continue;
                door=point;
                best=distance;
            }
            return best<float.PositiveInfinity;
        }

        internal bool ExitSpots(Section vehicle,Section squad,System.Span<Vector2> spots,bool emergency)
        {
            int count=0;
            foreach (var p in squad.People)
                if (p.Health!=Condition.Dead) ++count;
            if (count==0) return false;

            // The preceding squad may have stepped out since the last crowd grid was built.
            bool Taken(Vector2 point)
            {
                foreach (var p in people)
                    if (p.Team.Stats.Human && !p.Aboard && !p.Inside && !p.Team.Safe && !p.Recovered &&
                        (p.Position-point).sqrMagnitude<Battlefield.SlotGapSquared) return true;
                return false;
            }

            // Try every close exit before looking farther from a wreck.
            System.Span<Vector2> free=stackalloc Vector2[count];
            int placed=0;
            for (int pass=0;pass<(emergency ? 2 : 1);pass++)
            for (int band=0;band<(emergency ? 2 : 1);band++)
            for (int face=0;face<3;face++)
            for (int row=0;row<3;row++)
            for (int file=0;file<3;file++)
            {
                var point=TransportPoint(vehicle,face,file,band*3+row);
                // A wreck's last resort may cross a forecast lane or broken
                // ground. Never put survivors in a current hull or on each other.
                if (!TransportClear(vehicle,point,escape:pass!=0) || Taken(point)) continue;
                bool occupied=false;
                for (int i=0;i<placed;++i)
                    if ((free[i]-point).sqrMagnitude<Battlefield.SlotGapSquared) { occupied=true; break; }
                if (occupied) continue;
                free[placed++]=point;
                if (placed<count) continue;
                int next=0;
                foreach (var p in squad.People)
                    if (p.Health!=Condition.Dead) spots[p.Slot]=free[next++];
                return true;
            }
            return false;
        }
    }
}
