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
            // A 34 m query can span four 24 m cells on either axis.
            Reset(Mathf.Max(0,traffic.Count-1),16);
            for (int i=traffic.Count-1;i>=0;i--)
            {
                var driver=traffic[i];
                driver.TrafficIndex=i;
                // Each row sees only later drivers. Driver zero still needs
                // its row, but no earlier row can look it up.
                var at=driver.At;
                driver.PairHead=First(at);
                if (i>0) Insert(i,at,RoadUser.MeetingRange);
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
            foreach (var driver in roads.Traffic) driver.WaitOutside();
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
            // A driver can leave the road between snapshots.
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

        internal void BuildHulls(List<Person> vehicles,bool dense=false)
        {
            Reset(vehicles.Count,4,dense);
            for (int i=vehicles.Count-1;i>=0;i--)
            {
                var b=vehicles[i];
                if (b.Airborne || !b.HullPresent) continue;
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
        // His road up to its mouth.
        readonly List<Routes.Strip> approach=new(4);
        const float LaneWidth=2.1f, ExitRoom=10;

        internal bool Precedes(RoadUser other)
        {
            if (requested!=other.requested) return requested<other.requested;
            if (Turn!=other.Turn) return Turn<other.Turn;
            return PersistentId<other.PersistentId;
        }

        internal bool StreetBlocks(Vector2 at,Vector2 axis,Vector2 half)
        {
            // The narrow stretch is measured on his last street. With none traced now he blocks nothing.
            if (street.Count==0) return false;
            // A finished trip occupies just the hull, not the unused bends and exit.
            if (parkedInStreet) return Routes.Gap(Half,Facing,half,axis,At-at)<=0;
            // A queue far up a long bridge still owns the narrow lane. Cross traffic can use its distant exit.
            if (Parked && (At-at).sqrMagnitude>MeetingRange*MeetingRange) return InPinch(at,axis,half);
            foreach (var strip in street)
                if (strip.Touches(at,axis,half)) return true;
            return false;
        }

        bool InStreet(RoadUser driver) =>
            StreetBlocks(driver.At,driver.Facing,driver.Half);

        // Somebody on foot is about to walk out of the narrow stretch he wants to drive into.
        internal bool LetsOut;
        const float WalkOut=25;

        internal bool Awaits(out Vector2 at,out float range)
        {
            at=mouth;
            range=WalkOut;
            return !entered && street.Count>0;
        }

        internal bool WalksOut(Person man)
        {
            if (man.Team.Alliance!=Alliance || !man.Mobile || !man.Walking || (man.Position-mouth).sqrMagnitude>WalkOut*WalkOut) return false;
            foreach (var strip in street)
                if (Vector2.Dot(man.Leg,strip.Axis)<0 && strip.Away(man.Position)<=0) return true;
            return false;
        }

        // In the mouth he would lock in everybody who wants to come out past him, so he waits in front of it.
        internal void WaitOutside()
        {
            float room=Vector2.Distance(At,mouth)-HalfLength;
            if (LetsOut && !entered && Still<200 && room>1) Brake(room-3,0);
        }

        // Protect the exit in the grant, but parking beyond the narrow
        // stretch must free it once the last corner leaves the pinch.
        bool InPinch(Vector2 at,Vector2 axis,Vector2 half)
        {
            for (int i=0;i<pinchLeg;i++)
                if (street[i].Touches(at,axis,half)) return true;
            return pinchEnd.Touches(at,axis,half);
        }

        bool OnApproach(RoadUser other)
        {
            foreach (var leg in approach)
                if (leg.Touches(other.At,other.Facing,other.Half)) return true;
            return false;
        }

        bool OverlapsStreet(RoadUser other)
        {
            foreach (var a in street)
                if (other.StreetBlocks(a.Center,a.Axis,a.Half)) return true;
            return false;
        }

        internal bool RequestStreet(Routes roads,int tick)
        {
            if (!Moving && !OwnsStreet && requested<0 && street.Count==0) return false;
            int revision=roads.RevisionOf(Travel.Wheel);
            bool disabled=Wreck || WaitingForBank;
            if (OwnsStreet && !disabled && !(parkedInStreet && Moving))
            {
                // Retain every bend until the trailing corner clears, even
                // through a stop, gear change or an interrupted route.
                if (InPinch(At,Facing,Half) && (revision==streetRevision || roads.SingleTrack(At) || roads.SingleTrack(mouth)))
                {
                    entered=true;
                    streetRevision=revision;
                    return false;
                }
                if (!entered && Moving && revision==streetRevision && Vector2.Dot(mouth-At,Forward)>0 &&
                    Battlefield.DistanceToLine(mouth,At,Target)<2 && Still<40) return false;
            }
            if (entered || disabled || !Moving && Still==0) requested=-1;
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
            const float brake=VehicleLibrary.ServiceBrake;
            float look=Routes.StoppingDistance(Speed,brake)+HalfLength+ExitRoom+1;
            var (path,index)=Way;
            var from=At;
            float distance=0, clear=0;
            bool found=false;
            approach.Clear();
            while (true)
            {
                var to=index<path.Count ? path[index] : Target;
                var waypoint=to;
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
                        clear=along+2*Routes.WreckSize(Role.Hauler).x;
                    }
                    previous=p;
                    // The strip adds its own end clearance. Rounding the exit to the
                    // next metre can catch the waiting cab and deny both requests.
                    if (found && along>=clear) { to=p-axis*(along-clear); break; }
                }
                if (street.Count==0) approach.Add(new Routes.Strip(from,found ? mouth : to,Half.y));
                if (found)
                {
                    if (pinchLeg==street.Count) pinchEnd=new Routes.Strip(start,lastPinch,LaneWidth,.55f);
                    // A short order can end in the lane. Reserve clearance
                    // beyond the stop without adding a waypoint to the order.
                    if (index+1>=path.Count && distance+length<clear)
                        to+=axis*(clear-distance-length);
                    street.Add(new Routes.Strip(start,to,LaneWidth,.55f));
                }
                if (++index>=path.Count) break;
                distance+=found && !to.Equals(waypoint) ? Vector2.Distance(from,to) : length;
                from=to;
                if (found && distance>=clear) break;
            }
            return found;
        }

        internal void ReserveStreet(Routes roads,int tick)
        {
            // An earlier request in this same round may have sent us to a shoulder.
            // The player goes in when he likes. The others see him in the street and wait.
            if (YieldingTo!=null || vehicle is { Driving:true }) return;
            RoadUser blocker=null;
            foreach (var other in roads.Traffic)
            {
                if (other==this || other==shoving || blocker!=null && !other.Precedes(blocker)) continue;
                if (other.OwnsStreet && OverlapsStreet(other) || InStreet(other) ||
                    OnApproach(other))
                    blocker=other;
            }
            if (blocker==null)
            {
                OwnsStreet=true;
                entered=InPinch(At,Facing,Half);
                roads.Streets.Add(this);
                return;
            }
            // Both hulls are already in the other's way. Settle priority before
            // both drivers brake outside a mouth they can no longer clear.
            if (blocker.YieldingTo==this) return;
            if (blocker.Moving && !blocker.OwnsStreet && blocker.YieldingTo==null && Precedes(blocker) &&
                tick>=passAfter && tick>=blocker.passAfter && Vector2.Dot(Forward,blocker.Forward)<-.78f &&
                Vector2.Dot(blocker.At-At,Forward)>0 && Vector2.Dot(At-blocker.At,blocker.Forward)>0 &&
                InStreet(blocker) && blocker.InStreet(this) &&
                (blocker.Yield(roads,this,tick,true) || Yield(roads,blocker,tick,true))) return;
            Behind=blocker;
            // Leave room for the winner to pull right out. Opposing drivers
            // must clear its exit before a reservation can be awarded.
            float room=entrance-HalfLength-ExitRoom-1;
            Brake(room,0);
            // The tail of a moving column and whoever is coming through are worth waiting for.
            // Another way would first take him back across the next truck, or across the exit.
            float along=Vector2.Dot(Forward,blocker.Forward);
            if (blocker.Moving && (along>.3f ? blocker.Still<100 && Vector2.Dot(Forward,blocker.At-At)>0 : along<-.5f && Still<300))
            {
                Waiting=Pace<.05f && Speed<.1f;
                return;
            }
            if (Still>=40 && !blocker.Moving) blocker.LetPast(this,Alliance,tick);
            if (Still>=200 && Still%100==0 && Vector2.Dot(Forward,Facing)>.8f && !Returning &&
                vehicle.UnderWay && !Driving) // Direct control keeps the route for later but steers the hull itself.
            {
                var back=At-Facing*HalfLength;
                bool clear=CanReverse(roads,At,back);
                if (!clear && blocker is { Moving:true, OwnsStreet:false, ReverseStop:null, YieldingTo:null } &&
                    blocker.Precedes(this) && blocker.InStreet(this))
                {
                    // Clear a competing request before it is granted. A queued driver
                    // behind us can force a stop even when the hulls would fit.
                    back=At-Facing*(HalfLength*.5f);
                    clear=!blocker.StreetBlocks(back,Facing,Half) && CanReverse(roads,At,back) && RearLaneFree(roads,back);
                }
                if (clear)
                {
                    vehicle.BackOut(back);
                    Debug.Assert(ReverseStop==back && vehicle.RoadTarget==back);
                    return;
                }
            }
            if (Still<100 || tick<retry || !roads.DetourSpare) return;
            retry=tick+40;
            GoRound(roads,Still>=300 ? mouth : blocker.At,blocker.Facing,tick);
        }

        bool RearLaneFree(Routes roads,Vector2 back)
        {
            var lane=new Routes.Strip(At,back-Facing*ExitRoom,LaneWidth+HalfWidth);
            foreach (var other in roads.Traffic)
                if (other!=this && lane.Touches(other.At,other.Facing,other.Half)) return false;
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
        internal readonly bool OnNet;

        internal TrafficCall(Person caller,RoadUser driver,int tick)
        {
            Sender=caller.Key;
            Origin=caller.Position;
            OnNet=caller.Team.Radio>0;
            Sent=tick;
            Due=tick+Word;
            Driver=driver;
            Sample=new RoadSample(driver);
        }

        // One word, and it holds until the next one could have been heard.
        static readonly int Word=Laws.MessageTicks(1);
        internal bool Over(int tick) => Driver==null || tick>=Due+Word;

        internal bool HeardBy(Person listener,int tick) => Sender!=listener.Key && tick>=Due && !Over(tick) &&
            (OnNet || Radio.HearsCall(listener,Origin,tick));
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
            if (nextCall.Driver!=null && tick<nextCall.Due || caller.Pinned || tick<caller.DiveUntil ||
                caller.Duty is Duty.Evacuated or Duty.Recovering) return;
            previousCall=nextCall;
            nextCall=new TrafficCall(caller,driver,tick);
        }
    }
}
