using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public readonly struct Direction
    {
        public readonly int Group, Building;
        public readonly Vector2 Point;
        public readonly string Reason;

        public Direction(int group, Vector2 point, string reason, int building = -1)
        {
            Group = group;
            Point = point;
            Reason = reason;
            Building = building;
        }
    }

    // Planning consumes a mission brief, the district's buildings and one inbox.
    // There is no enemy roster, physics, route query or callback into the simulation.
    public sealed class Commander
    {
        readonly Vector2 west, east, station, camp;
        readonly IReadOnlyList<Structure> buildings;
        readonly Dictionary<int,int> lastTask = new Dictionary<int,int>();
        readonly HashSet<int> claimed = new HashSet<int>();
        public readonly List<Direction> Orders = new List<Direction>();

        public Commander(Vector2 camp, Vector2 west, Vector2 east, Vector2 station, IReadOnlyList<Structure> buildings = null)
        {
            this.camp = camp;
            this.west = west;
            this.east = east;
            this.station = station;
            this.buildings = buildings ?? System.Array.Empty<Structure>();
        }

        public void Think(CommandPost reports, int tick)
        {
            Orders.Clear();
            claimed.Clear();
            foreach (var group in reports.Units)
                if (group.Garrison >= 0) claimed.Add(group.Garrison);
            foreach (var group in reports.Units)
            {
                if (group.Party >= 0 || !group.Ready || group.Pending || group.Busy || group.Role == Role.Mole)
                    continue;
                if (tick - group.ReportedAt > 260) continue;
                if (lastTask.TryGetValue(group.Id,out int last) && tick-last < 147) continue;
                Direction d = Resident(group, reports, tick);
                if ((d.Building >= 0 && group.Garrison == d.Building) || (group.Position-d.Point).sqrMagnitude < 12 ||
                    (group.EnRoute && (group.Destination-d.Point).sqrMagnitude < 40)) continue;
                if (d.Building >= 0) claimed.Add(d.Building);
                Orders.Add(d);
                lastTask[group.Id] = tick;
            }
        }

        Direction Resident(Group g, CommandPost reports, int tick)
        {
            if (g.Wounded*2 >= g.People.Length) return new Direction(g.Id,camp,"Relieve section");
            if (g.Role == Role.Medic)
                foreach (var team in reports.Units)
                    if (team.Wounded > 0 && tick-team.ReportedAt < 180)
                        return new Direction(g.Id,team.Position,"Assist section");

            Vector2 post = g.Id%3 == 0 ? east : g.Id%3 == 1 ? station : west;
            var offset = new Vector2(Mathf.Sin(g.Id*2.417f), Mathf.Cos(g.Id*2.417f))*8;
            bool mobile = g.Role == Role.Scout || g.Role == Role.Warden || g.Role == Role.Kite;
            Sighting? lead = null;
            foreach (var report in reports.Contacts.Values)
            {
                if (tick-report.At > 450 || Profile.Roster[(int)report.Shape].Travel == Travel.Air) continue;
                if (!mobile && (report.Position-post).sqrMagnitude > 33*33) continue;
                if (!lead.HasValue || report.At > lead.Value.At) lead = report;
            }
            if (lead.HasValue)
            {
                // A garrison defends its building instead of walking out to look.
                if (g.Garrison >= 0 && !buildings[g.Garrison].Collapsed &&
                    (buildings[g.Garrison].Center-lead.Value.Position).sqrMagnitude < 45*45)
                    return new Direction(g.Id,buildings[g.Garrison].Door,"Hold "+buildings[g.Garrison].Name,g.Garrison);
                return new Direction(g.Id,lead.Value.Position + offset*.51f,"Check last report");
            }
            if (mobile && g.Role != Role.Warden)
            {
                int visit = (tick/760 + g.Id)%3;
                post = visit == 0 ? west : visit == 1 ? east : station;
            }
            else if (!mobile && g.Role != Role.Medic && Strongpoint(g,post,reports,tick) is Structure hold)
                return new Direction(g.Id,hold.Door,"Hold "+hold.Name,hold.Id);
            return new Direction(g.Id,post+offset,mobile ? "Visit assigned district" : "Maintain post");
        }

        // The nearest standing building to a post that no other section has taken
        // and no report places hostile people inside.
        Structure Strongpoint(Group g, Vector2 post, CommandPost reports, int tick)
        {
            Structure best = null;
            float nearest = 46*46;
            foreach (var b in buildings)
            {
                if (b.Collapsed || (claimed.Contains(b.Id) && g.Garrison != b.Id)) continue;
                float d = (b.Center-post).sqrMagnitude;
                if (d >= nearest || Hostile(b,reports,tick)) continue;
                nearest = d;
                best = b;
            }
            return best;
        }

        static bool Hostile(Structure b, CommandPost reports, int tick)
        {
            foreach (var report in reports.Contacts.Values)
                if (tick-report.At < 450 && b.Contains(report.Position,.5f)) return true;
            return false;
        }
    }
}
