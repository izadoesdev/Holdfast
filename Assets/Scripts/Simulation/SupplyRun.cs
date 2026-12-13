using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public enum Freight { Loading, Outbound, Unloading, Homebound, Blocked }

    // Cargo is credited at unloading. A broken route keeps the same truck and cargo
    // in the world until the road is traversable again.
    public sealed class SupplyRun
    {
        public const int Shipment = 32;
        public Freight State { get; private set; }
        public Vector2 Position { get; private set; }
        public Vector2 Previous { get; private set; }
        public Vector2 Facing { get; private set; } = Vector2.right;
        public int Deliveries { get; private set; }
        public bool Linked => Deliveries > 0 && State != Freight.Blocked;
        public bool Loaded => outbound && State != Freight.Loading;
        public bool Moving => State == Freight.Outbound || State == Freight.Homebound;
        public readonly List<Vector2> Road = new List<Vector2>();
        readonly Vector2 home, baseCenter;
        readonly List<Vector2> route = new List<Vector2>();
        bool outbound = true;
        int cursor, revision = -1;
        float wait = 3;

        public SupplyRun(Battlefield map,Vector2 site,Vector2 yard)
        {
            home = yard + new Vector2(3*Mathf.Sign(site.x-yard.x+.001f),-12);
            baseCenter=site;
            map.Routes.Nearest(home,Travel.Wheel,out var entry);
            Position = Previous = entry;
        }

        bool Plan(Routes roads)
        {
            if (!outbound) return roads.Plan(Position,home,Travel.Wheel,route);
            // A new FOB needs one reachable unloading bay, not necessarily the
            // one facing home. A barn may already occupy that side of the base.
            var axis=(home-baseCenter).normalized;
            var side=Vector2.Perpendicular(axis);
            for (int i=0;i<12;i++)
            {
                float angle=(i%2==0?1:-1)*((i+1)/2)*Mathf.PI/6;
                var bay=baseCenter+(axis*Mathf.Cos(angle)+side*Mathf.Sin(angle))*9.5f;
                if (!roads.Free(bay,Travel.Wheel)) continue;
                if (roads.Plan(Position,bay,Travel.Wheel,route)) return true;
            }
            return false;
        }

        // A trench elsewhere bumps the map revision; keep driving if this road is untouched.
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

        public int Tick(Battlefield map)
        {
            Previous = Position;
            if (State == Freight.Blocked && revision == map.Routes.Revision) return 0;
            if (wait > 0)
            {
                wait -= Skirmish.Step;
                if (wait > 0) return 0;
                if (State == Freight.Unloading)
                {
                    ++Deliveries;
                    outbound = false;
                    revision = -1;
                    return Shipment;
                }
            }
            if (revision != map.Routes.Revision && revision >= 0 && State != Freight.Blocked && StillOpen(map.Routes))
                revision = map.Routes.Revision;
            if (revision != map.Routes.Revision)
            {
                revision = map.Routes.Revision;
                cursor = 0;
                if (!Plan(map.Routes))
                {
                    State = Freight.Blocked;
                    return 0;
                }
                State = outbound ? Freight.Outbound : Freight.Homebound;
                Road.Clear();
                Road.Add(Position);
                Road.AddRange(route);
            }
            Vector2 to = route[cursor];
            if ((to-Position).sqrMagnitude > .001f) Facing = (to-Position).normalized;
            Position = Vector2.MoveTowards(Position,to,Skirmish.Step*6.77f);
            if ((Position-to).sqrMagnitude > .001f || ++cursor < route.Count) return 0;
            State = outbound ? Freight.Unloading : Freight.Loading;
            wait = outbound ? 4 : 17;
            outbound = true;
            revision = -1;
            return 0;
        }
    }
}
