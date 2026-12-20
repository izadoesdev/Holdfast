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
        internal const float ReconRange=240, ReconBonus=ReconRange-NormalSight, ReconHalfArc=25;
        internal static readonly float ReconCos=Mathf.Cos(ReconHalfArc*Mathf.Deg2Rad);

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
            return Rotate(axis,Mathf.Sin(seconds*1.2f)*ReconHalfArc*.72f);
        }
    }

    public sealed partial class Skirmish
    {
        internal string ReconOrder(Group unit,Vector2 at,bool apply)
        {
            if (unit?.Role!=Role.Scout || !Orderable(unit)) return "Select a recon team";
            if (!Map.Size.Inside(at)) return "Outside district";
            var team=Team(unit);
            if (team.Garrison!=null) return "Observe from open ground";
            if (unit.Boarding!=null || team.AwaitingOrder(unit) || team.MembersInTransit || team.InboundOrder)
                return "Stop the recon team first";
            if (!team.Leader.CanObserve(Ticks)) return "Wait for the observer to be free";
            var offset=at-unit.Position;
            if (offset.sqrMagnitude<1) return "Choose a direction away from the team";
            var bearing=offset.normalized;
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

    public sealed partial class FieldHud
    {
        void HudRecon(bool map)
        {
            var unit=play.First;
            if (unit?.Role!=Role.Scout || play.Selection.Count!=1 || play.SelectedPerson>=0 ||
                !Game.CanOrder(unit) || !play.PlacingRecon && play.Mode!=Tool.Select) return;
            var team=Game.Sections(unit.Side)[unit.Id];
            bool preview=play.PlacingRecon && (!play.OverHud || chart.Contains(mouse));
            var origin=unit.Position;
            var point=preview ? play.MissionPoint : default;
            var axis=preview ? (point-origin).normalized : team.ReconBearing;
            if (axis==Vector2.zero) return;
            var tint=Game.Ticks<team.Recon.ready || unit.UnderFire ? amber : ice;
            if (preview) tint=Game.ReconOrder(unit,point,false)==null ? white : accent;
            var bounds=map ? chart : Grow(FieldArea,-6);
            var district=new Rect(0,0,Game.Map.Width,Game.Map.Height);
            bool mini=map && !ExpandedMap;
            const int steps=20;
            // Bracket the optical limit only. Fog and ordinary contact marks show actual sight.
            var last=Vector2.zero;
            for (int i=0;i<=steps;i++)
            {
                var ray=Footprint.ToWorld(axis,Vector2.zero,Person.ReconHalfArc*(2f*i/steps-1));
                var end=origin+ray*Person.ReconRange;
                if (i>0) Mark(last,end,tint);
                if (i==0 || i==steps)
                {
                    var edge=Fade(tint,.64f);
                    if (mini) Mark(origin,end,edge);
                    else for (float d=2;d<Person.ReconRange;d+=12)
                        Mark(origin+ray*d,origin+ray*(d+7),edge);
                }
                if (!mini && i%5==0) Mark(end,end-ray*(i==steps/2 ? 9 : 5),tint);
                last=end;
            }

            void Mark(Vector2 from,Vector2 to,Color32 color)
            {
                if (SpanIn(district,from,to,out var a,out var b) &&
                    SpanIn(bounds,SupportScreen(a,map),SupportScreen(b,map),out var start,out var finish))
                    Trace(start,finish,color,mini ? 1 : 1.6f);
            }
        }
    }
}
