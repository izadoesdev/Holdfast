using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal readonly struct ParachuteFlare
    {
        internal const float Loft=2, Burn=20;
        internal static readonly Vector3 Bend=Vector3.up*(.5f*Shell.Gravity*Loft*Loft);
        internal readonly int Side, Tick;
        internal readonly Vector3 Launch, Open;

        internal ParachuteFlare(int side,int tick,Vector3 launch,Vector3 open)
        {
            Side=side;
            Tick=tick;
            Launch=launch;
            Open=open;
        }

        internal float Age(float tick) => (tick-Tick)*Skirmish.Step-Loft;
        internal static float Strength(float age) =>
            Mathf.SmoothStep(0,1,age/.28f)*Mathf.SmoothStep(0,1,(Burn-age)/4);

        // The canopy catches at the ordered point. The wind carries the light with the star.
        internal Vector3 At(float age,FieldSize size) => age<0
            ? ShotPath.At(Launch,Open,Bend,1+age/Loft)
            : size.Clamp(Open.Ground()+Battlefield.Breeze.Ground()*(age*.3f)).World(Open.y-age*.8f);
    }

    internal sealed partial class Person
    {
        internal float FlareLight;
    }

    public sealed partial class Force
    {
        internal int NextFlare;
    }

    public sealed partial class Skirmish
    {
        internal const int LightCost=20, LightRange=120, LightRadius=32;
        internal readonly List<ParachuteFlare> Flares=new(4);
        internal bool LightHours => VideoSettings.Hour(Seconds) is >=18 or <6;

        internal string IlluminateOrder(Group unit,Vector2 at,bool apply)
        {
            if (unit?.Role!=Role.Line || !Orderable(unit)) return "Select an infantry squad";
            if (!LightHours) return "Flares available from 18:00 to 06:00";
            if (!Map.Size.Inside(at)) return "Outside district";
            var team=Team(unit);
            var force=team.Company;
            if (Ticks<force.NextFlare) return "Waiting for the next flare";
            if (team.Wiped || team.Isolated || team.Work!=null || team.Garrison!=null ||
                unit.Boarding!=null || team.AwaitingOrder(unit)) return "Squad unavailable";
            if (DistanceSquared(team.Position,at)>LightRange*LightRange) return "Beyond flare range";
            if (ProtectedYard(force,at)) return YardNotice;
            if (OrderCheck.Cost(force,LightCost).Error is string error) return error;

            var open=at.World(Map.Natural(at)+32);
            bool available=false;
            foreach (var p in team.People)
            {
                if (!p.Mobile || !p.HasTeamOrder || p.Pinned || p.Ducked || p.InCare || p.InPassage ||
                    p.Building!=null || p.Gunner || Ticks<p.DiveUntil || Ticks<p.ThrowUntil || Ticks<p.FireUntil) continue;
                available=true;
                var launch=p.Position.World(Map.Elevation(p.Position)+BodyHeight(Map,p,Ticks));
                if (!ClearFlare(force,launch,open)) continue;
                if (!apply) return null;
                force.Supplies-=LightCost;
                force.NextFlare=Ticks+45*Production.TicksPerSecond;
                Flares.Add(new ParachuteFlare(team.Side,Ticks,launch,open));
                Desk(team.Side).LogAt(Ticks,unit.Call+" / Flare away",position:at);
                return null;
            }
            return available ? "Flare path blocked" : "Need a free, unpinned soldier outdoors";
        }

        // As in the gun preview, use only reported roofs and never probe hidden vehicles.
        bool ClearFlare(Force force,Vector3 launch,Vector3 open)
        {
            var path=ShotPath.Toss(Map,launch,open,ParachuteFlare.Bend,skipServices:true);
            if (!path.Passed) return false;
            var from=launch.Ground();
            var to=open.Ground();
            var desk=Desk(force.Side);
            foreach (var owner in sides)
            for (int i=0;i<owner.Sites.Count;i++)
            {
                var site=owner.Sites[i];
                if (site.Host!=null || !site.SeenBy(force.Side)) continue;
                bool lost=owner==force ? site.Lost : desk.SiteTaken(SiteKey(owner.Side,i));
                var roof=Map.ReportedService(site,owner.Faction,lost);
                if (Battlefield.DistanceToLine(site.Position,from,to)<=roof.Radius &&
                    path.Trace(roof,launch,open)) return false;
            }
            return true;
        }

        internal void StepLight()
        {
            if (Flares.Count==0) return;
            // Clear last tick's exposure on the first pass, even for people who moved out of range.
            bool reset=true;
            for (int i=Flares.Count-1;i>=0;i--)
            {
                var flare=Flares[i];
                float age=flare.Age(Ticks);
                if (age>=ParachuteFlare.Burn) { Flares.RemoveAt(i); continue; }
                if (age<=0) continue;
                var star=flare.At(age,Map.Size);
                var center=star.Ground();
                float height=star.y-Map.Elevation(center), light=ParachuteFlare.Strength(age);
                foreach (var p in people)
                {
                    if (reset) p.FlareLight=0;
                    float d=DistanceSquared(p.Position,center);
                    if (d>=LightRadius*LightRadius || !p.Team.Stats.Human || p.Inside || p.Aboard ||
                        p.Team.Safe || p.Recovered) continue;
                    float exposure=light*Mathf.SmoothStep(1,0,d/(LightRadius*LightRadius));
                    if (exposure>p.FlareLight && Map.ClearSight(center,height,p.Position,BodyHeight(Map,p,Ticks)))
                        p.FlareLight=exposure;
                }
                reset=false;
            }
            // Only unopened or expired flares remained.
            if (reset) foreach (var p in people) p.FlareLight=0;
        }

        internal void HashLight(ref LanHash h)
        {
            foreach (var force in sides)
                if (force.NextFlare>Ticks) { h.Add(force.Side); h.Add(force.NextFlare); }
            if (Flares.Count==0) return;
            h.Add(Flares.Count);
            foreach (var flare in Flares)
            {
                h.Add(flare.Side); h.Add(flare.Tick); h.Add(flare.Launch); h.Add(flare.Open);
            }
            // The next movement scan reads the previous combat sample.
            foreach (var p in people)
                if (p.FlareLight>0) { h.Add(p.Key); h.Add(p.FlareLight); }
        }
    }
}
