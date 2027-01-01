using UnityEngine;

namespace Siltline
{
    internal sealed partial class Section
    {
        // A refused move leaves the watch in place. A new assignment ends it on receipt.
        internal (int order,int ready,Vector2 bearing) Recon;
        internal Vector2 ReconBearing => Recon.order==LastOrder ? Recon.bearing : default;
    }

    internal sealed partial class Person
    {
        internal static float ReconRange => InfantryKit.Binoculars.Clear;
        internal const float ReconHalfArc=25;
        internal static readonly float ReconCos=BattleMath.Cos(ReconHalfArc*Mathf.Deg2Rad);

        internal bool CanObserve(int tick) => Mobile && HasTeamOrder && !Team.Isolated && !Team.Wiped &&
            Team.Work==null && Building==null && Duty==Duty.Waiting && !TravelPending && Velocity.sqrMagnitude<.01f && !InCare &&
            !UnderFire(tick) && !Ducked && Target==null && !Team.ForcedTarget.HasValue &&
            tick>=DiveUntil && tick>=ThrowUntil && tick>=FireUntil && tick>=Team.TransferUntil;

        bool ReconWatch(int tick) => Team.ReconBearing!=Vector2.zero && this==Team.Leader && CanObserve(tick);

        internal Vector2 ReconDirection(int tick) => tick>=Team.Recon.ready && ReconWatch(tick) &&
            Vector2.Dot(Facing,Team.ReconBearing)>=ReconCos ? Team.ReconBearing : default;

        // Check each end of the sector, lingering on the last personal sighting.
        Vector2 ScanBearing(int tick)
        {
            var axis=Team.ReconBearing;
            if (Seen is Sighting last && tick-last.At<ContactMemory)
            {
                var toward=(last.Position-Position).normalized;
                if (Vector2.Dot(axis,toward)>=ReconCos) return toward;
            }
            float seconds=Mathf.Max(0,tick-Team.Recon.ready)*Skirmish.Step;
            return Rotate(axis,BattleMath.Sin(seconds*1.2f)*ReconHalfArc*.72f);
        }
    }

    public sealed partial class Skirmish
    {
        internal string ReconOrder(Group unit,Vector2 at,bool apply)
        {
            if (unit?.Role!=Role.Scout || !Orderable(unit)) return "Select a recon team";
            return ObserveSector(unit,at,apply);
        }

        // A posted scout watches outwards until the desk reports a contact
        // beyond unaided sight. Keep the optic settled as a marker drifts.
        internal void WatchApproaches(CommandPost desk,Vector2 home)
        {
            foreach (var unit in desk.Units)
            {
                if (unit.Role!=Role.Scout || !unit.Ready || unit.ActiveOrder || unit.Posted || unit.Reserved ||
                    unit.Party>=0 || unit.Order!=Intent.Move || unit.Purpose!=MovePurpose.Other) continue;
                var team=Team(unit);
                var axis=team.ReconBearing;
                if (axis!=Vector2.zero && Ticks<team.Recon.ready) continue;
                var origin=unit.Position;
                var aid=unit.NightSight;
                float light=Map.SightShare(Ticks);
                float unaided=Laws.Eye.Reach(light,aid), glass=InfantryKit.Binoculars.Reach(light,aid);
                Sighting? best=null;
                foreach (var report in desk.Contacts.Values)
                {
                    if (!desk.IsContact(report,Ticks)) continue;
                    float d=(report.Position-origin).sqrMagnitude;
                    if (d<=unaided*unaided || d>glass*glass) continue;
                    if (best is not Sighting prior || report.At>prior.At || report.At==prior.At && report.Key<prior.Key)
                        best=report;
                }
                if (!best.HasValue && axis!=Vector2.zero) continue;
                var at=best?.Position ?? Map.Size.Clamp(origin+(origin-home).normalized*Person.ReconRange);
                if (Vector2.Dot(axis,(at-origin).normalized)<Person.ReconCos) ObserveSector(unit,at,true);
            }
        }

        string ObserveSector(Group unit,Vector2 at,bool apply)
        {
            if (!Map.Size.Inside(at)) return "Off the map";
            var offset=at-unit.Position;
            if (offset.sqrMagnitude<1) return "Click farther from the team to show them where to look";
            return WatchSector(unit,offset.normalized,apply);
        }

        string WatchSector(Group unit,Vector2 bearing,bool apply)
        {
            var team=Team(unit);
            if (unit.Boarding!=null || team.AwaitingOrder(unit) || team.MembersInTransit || team.InboundOrder) return Occupied;
            if (team.Garrison is { } house)
            {
                // From a house they watch that side from its windows, as a house order with a drag says.
                if (!house.Holdable || !System.Array.Exists(team.People,p=>p.Inside && p.Building==house)) return Occupied;
                if (apply && bearing!=team.Accepted.Toward)
                {
                    team.Accepted.Toward=bearing;
                    foreach (var p in team.People)
                        if (p.Inside && p.Building==house) p.Hold(Map,house,team.LastOrder,turned:true);
                }
                return null;
            }
            if (!team.Leader.CanObserve(Ticks)) return team.Leader.TravelPending || team.Work!=null ? Occupied : UnderFire;
            if (apply && bearing!=team.ReconBearing)
                team.Recon=(team.LastOrder,Ticks+Production.TicksPerSecond,bearing);
            return null;
        }

        internal void HashRecon(ref LanHash h)
        {
            foreach (var roster in rosters)
            foreach (var team in roster)
            {
                if (team.Role!=Role.Scout || team.ReconBearing==Vector2.zero) continue;
                h.Add(team.Side); h.Add(team.Id); h.Add(team.Recon.ready); h.Exact(team.Recon.bearing);
            }
        }
    }
}
