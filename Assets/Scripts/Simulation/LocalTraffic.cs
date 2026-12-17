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

        void Reset(int count,int maxLinks)
        {
            System.Array.Clear(heads,0,heads.Length);
            used=0;
            // All old links are dead. Grow without copying them.
            if (links.Length<=count*maxLinks) links=new (int,int)[Mathf.Max(links.Length*2,count*maxLinks+1)];
        }

        void Insert(int i,Vector2 at,int r)
        {
            int x=(int)at.x, y=(int)at.y;
            int x0=Mathf.Max(0,x-r)/Range,x1=Mathf.Min(size.Width,x+r)/Range;
            int y0=Mathf.Max(0,y-r)/Range,y1=Mathf.Min(size.Height,y+r)/Range;
            for (int row=y0;row<=y1;row++)
            for (int col=x0;col<=x1;col++)
            {
                ref int head=ref heads[row*Columns+col];
                links[++used]=(i,head);
                head=used;
            }
        }

        internal void Build(List<RoadUser> traffic)
        {
            Reset(traffic.Count,9);
            for (int i=traffic.Count-1;i>=0;i--)
                Insert(i,traffic[i].At,traffic[i].Parked ? ParkedRange : Range);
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

        internal void Meet(Routes roads,int tick)
        {
            var traffic=roads.Traffic;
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
            for (int i=0;i<traffic.Count;i++)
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
            Reset(vehicles.Count,4);
            for (int i=vehicles.Count-1;i>=0;i--)
            {
                var b=vehicles[i];
                if (b.Team.Safe || b.Recovered || b.Team.Stats.Travel!=Travel.Wheel || b.WreckExpired(tick)) continue;
                if (dense) { links[used+1]=(i,used); ++used; }
                else Insert(i,b.Position,7);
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
        internal readonly Vector2 At, Axis;
        internal readonly float Speed, HalfLength;

        internal RoadSample(RoadUser driver)
        {
            At=driver.At;
            Axis=driver.TravelAxis;
            Speed=driver.Speed;
            HalfLength=driver.HalfLength;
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
}
