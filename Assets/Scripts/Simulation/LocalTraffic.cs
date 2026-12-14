using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Register each driver in the few tiles within earshot. Reverse insertion
    // keeps the same tie order as the traffic snapshot, even on tile boundaries.
    internal sealed class RoadGrid
    {
        internal const int Range=24;
        const int Columns=Battlefield.Width/Range+1;
        readonly int[] heads=new int[Columns*(Battlefield.Height/Range+1)];
        (int index,int next)[] links=new (int,int)[256];

        internal void Build(List<RoadUser> traffic)
        {
            System.Array.Clear(heads,0,heads.Length);
            int used=0;
            if (links.Length<=traffic.Count*9) System.Array.Resize(ref links,traffic.Count*12);
            for (int i=traffic.Count-1;i>=0;i--)
            {
                var driver=traffic[i];
                int r=driver.Parked ? 9 : Range;
                int x=(int)driver.At.x, y=(int)driver.At.y;
                int x0=Mathf.Max(0,x-r)/Range,x1=Mathf.Min(Battlefield.Width,x+r)/Range;
                int y0=Mathf.Max(0,y-r)/Range,y1=Mathf.Min(Battlefield.Height,y+r)/Range;
                for (int row=y0;row<=y1;row++)
                for (int col=x0;col<=x1;col++)
                {
                    ref int head=ref heads[row*Columns+col];
                    links[++used]=(i,head);
                    head=used;
                }
            }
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
            Axis=driver.Facing;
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

        internal TrafficCall CallAt(int tick) => tick>=nextCall.Due ? nextCall : previousCall;

        internal void WarnTraffic(Person caller,RoadUser driver,int tick)
        {
            if (nextCall.Driver!=null && tick-nextCall.Sent<6 || caller.Pinned || tick<caller.DiveUntil ||
                caller.Duty is Duty.Evacuated or Duty.Recovering) return;
            previousCall=nextCall;
            nextCall=new TrafficCall(caller,driver,tick);
        }
    }
}
