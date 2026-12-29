using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        void FlySupport(Group g)
        {
            if (map.WeatherAt(now).Grounded || g.Vehicle.Gun==null || !CanTask(g,0,true) || g.Reports[0].Transferring) return;
            var pad=Landing.NearestPad(own,g.Position);
            if (pad!=null && g.EnRoute && g.Destination==pad.Position) return;
            Direction? flight=null;
            var best=(true,true,int.MaxValue,float.PositiveInfinity,int.MaxValue);
            // A missile was after it: it breaks off and comes back with new flares.
            bool fit=!g.LowAmmo && g.Reports[0].Crew.FlaresSpent==0 && !Laws.NextHitCrippling(g.Hull,g.Durability);
            bool approaching=fit && g.Order==Intent.Move && Advancing(g,-1);
            if (fit)
                foreach (var seen in picture.Contacts.Values)
                {
                    if (!Armed(seen) || seen.Stats.Helicopter || seen.Shape==Role.Medic) continue;
                    bool current=desk.IsContact(seen,now);
                    if (!current && pad!=null && g.Position==pad.Position) continue;
                    var rank=(!current,!seen.Armored,now-seen.At,(g.Position-seen.Position).sqrMagnitude,seen.Key);
                    // A later report needn't turn a pilot away from a post that still covers a known target.
                    bool better=rank.CompareTo(best)<0;
                    if (!better && !approaching || AirStation(g,seen,pad,onlyDestination:!better) is not Vector2 post) continue;
                    if (approaching && post==g.Destination && (current || seen.Located(now))) return;
                    if (!better) continue;
                    best=rank;
                    flight=new Direction(g.Id,post,"Cover ground forces",front:(seen.Position-post).normalized);
                }
            if (flight is Direction order) Task(g,order,0,true);
            // If the report lapses, finish the accepted approach and reassess on arrival.
            else if (approaching) return;
            // The usual arrival tolerance can leave a helicopter hovering just off its service point.
            else if (pad!=null && g.Position!=pad.Position)
                QueueTask(g,new Direction(g.Id,pad.Position,"Return to helipad"));
        }

        // Gunships somebody reported in flight and nobody has reported lost. They come back after they have flown out of sight.
        readonly Dictionary<int,Sighting> gunships=new();

        // The same for vehicles that fight with their gun. A gunship is paid for minutes before it flies, so it is worth what
        // they still have, not what happens to be in view.
        readonly Dictionary<int,Sighting> hulls=new();

        int Prey(bool armoured)
        {
            int known=0;
            foreach (var seen in hulls.Values) if (!desk.Lost(seen.Key) && !desk.Surrendered(seen.Key) && (seen.Armored || !armoured)) ++known;
            return known;
        }

        // What it is worth to put one more weapon against aircraft under this sky. A gunship puts at risk what a tank in
        // front of us does. Each team we have takes off the chance that it covers the place and hits. So a second and a third
        // are worth less than the first, and one that fell or was used up is worth as much again as before.
        // Nothing before somebody has reported one: teams bought on suspicion are missing from the attack. Cannon is what our
        // IFVs add, in missile teams.
        internal float SkyWork(int atRisk,float cannon)
        {
            float flights=0;
            foreach (var seen in gunships.Values)
                if (!desk.Lost(seen.Key)) ++flights;
            // A transport in the air brings a squad with it.
            foreach (var seen in picture.Contacts.Values)
                if (seen.Airborne && !seen.Stats.Gunship) ++flights;
            float reach=Profile.Roster[(int)Role.AirDefense].DirectRange, covered=towns.Count==0 ? 1 : 0;
            foreach (var from in towns)
                foreach (var to in towns)
                    if ((from.Center-to.Center).sqrMagnitude<=reach*reach) covered+=1f/(towns.Count*towns.Count);
            return atRisk*flights*BattleMath.Pow(1-covered*LauncherSpec.Reliability,Count(Role.AirDefense)+cannon);
        }

        // Every missile team we have goes under the sky where it is needed, each to a place of its own. Only a current
        // report can take a gun away from the column.
        void CoverAirspace(Sighting? airThreat)
        {
            bool covered=false;
            skyPosts.Clear();
            foreach (var g in desk.Units)
                if (g.Stats.AirLauncher && g.Ready && !g.EmptyAmmo) skyPosts[g.Id]=g.EnRoute ? g.Destination : g.Position;
            Sighting? current=airThreat is Sighting seen && desk.IsContact(seen,now) ? seen : null;
            for (int i=available.Count-1;i>=0;i--)
            {
                var team=available[i];
                if (!team.Stats.AirLauncher || !team.Reports[0].CanReport) continue;
                // A launcher protects the formation. Don't spend its two men storming a building.
                available.RemoveAt(i);
                if (team.EmptyAmmo || Riding(team) || !CanTask(team,0,true)) continue;
                covered|=GuardAirspace(team,current);
            }
            if (covered || current is not Sighting aircraft) return;
            // A raid team not far off has a missile with it.
            if (Nearest(available,aircraft.Position,g=>g.Shoulders(air:true) && (g.Position-aircraft.Position).sqrMagnitude<=HuntRange*HuntRange &&
                    !Riding(g) && CanTask(g,0,true)) is Group raid && AirStation(raid,aircraft) is Vector2 spot)
            {
                available.Remove(raid);
                Task(raid,new Direction(raid.Id,spot,"Cover against aircraft",front:(aircraft.Position-spot).normalized),0,true);
                return;
            }
            if (Nearest(armour,aircraft.Position,g=>g.Stats.GuardsAirspace && !g.EmptyAmmo && CanTask(g,0,true)) is not Group guard ||
                AirStation(guard,aircraft) is not Vector2 post) return;
            armour.Remove(guard);
            Task(guard,new Direction(guard.Id,post,"Cover against aircraft",front:(aircraft.Position-post).normalized),0,true);
        }

        // Hold a post overlooking friendly ground. The commander uses only its starting
        // survey, public town ownership and the latest roll call or contact.
        bool GuardAirspace(Group team,Sighting? contact)
        {
            var man=team.Reports[0];
            bool changing=man.Reloading && !team.EnRoute &&
                (Notes(team).Last is not { } order || man.At-order.tick>=team.ATWeapon.ReloadTicks);
            float reach=EngagementReach(team,man.WeaponRange,false,true);
            if (contact is Sighting air && !changing && !team.EnRoute &&
                Look.InReach((man.Position-air.Position).sqrMagnitude,reach) && AirStation(team,air)==team.Position) return true;
            // Whoever it last came for is where it comes back to. Before that the first of them stands with the attack and
            // each of the others over a town that has none yet.
            Vector2? anchor=null;
            var seen=contact ?? LastGunship();
            if (seen is Sighting threat)
            {
                float near=float.PositiveInfinity;
                foreach (var g in desk.Units)
                    if (!g.Stats.AirLauncher && !g.Stats.Helicopter && g.Ready && g.Riding==null &&
                        (g.Position-threat.Position).sqrMagnitude is var gap && gap<near) (near,anchor)=(gap,g.Position);
            }
            bool guarding=anchor.HasValue;
            if (anchor==null)
            {
                var nearest=(int.MaxValue,float.PositiveInfinity);
                foreach (var town in towns)
                {
                    if (town.Owner!=own.Alliance) continue;
                    int posted=0;
                    foreach (var (id,at) in skyPosts)
                        if (id!=team.Id && (at-town.Center).sqrMagnitude<=Town.SearchRadius*Town.SearchRadius) ++posted;
                    var rank=(posted,(town.Center-team.Position).sqrMagnitude);
                    if (rank.CompareTo(nearest)>=0) continue;
                    (nearest,anchor)=(rank,town.Center);
                }
            }
            var ward=anchor ?? home;
            var aim=contact?.Position ?? ward;
            // One decision, carried out: a post stays right while the men it is for are under its missiles.
            bool failed=FailedMove(team).HasValue, moving=team.EnRoute && !failed && !Arriving(team);
            var post=(Vector2?)null;
            bool serves=Look.InReach(((moving ? team.Destination : team.Position)-ward).sqrMagnitude,reach);
            if (moving && serves) return false;
            if (!changing && Notes(team).Post is { } last && (now<last.until ? moving || serves : serves && contact==null)) return false;

            float height=contact is Sighting c ? c.Stats.Eye+c.FlightHeight : Laws.LowHeight;
            map.CoverPlaces(ward,own.Side,contact.HasValue ? aim : null,Town.SearchRadius,watchPosts);
            float best=float.PositiveInfinity;
            foreach (var (point,_) in watchPosts)
            {
                float d=(point-team.Position).sqrMagnitude;
                if (d>=best || changing && AtOrHeadingTo(team,point) || Taken(point) ||
                    !Look.InReach((point-aim).sqrMagnitude,reach) ||
                    !map.ClearView(point,Skirmish.BodyHeight(map,point,true,Stance.Crouch),aim,height,Planning) ||
                    !map.Routes.Reachable(team.Position,point,Travel.Foot)) continue;
                best=d;
                post=point;
            }
            // No cover near them: a place to escort from.
            if (post==null && (guarding || anchor==null) && contact is Sighting report) post=AirStation(team,report);
            if (post is not Vector2 site) return false;
            int stop=Least<float>(towns.Count,i=>(towns[i].Center-site).sqrMagnitude);
            if (Ride(team,stop,stop<0 ? -1 : Mathf.Max(0,towns[stop].BlockAt(site)))) skyPosts[team.Id]=site;
            else if (Task(team,new Direction(team.Id,site,"Cover against aircraft",front:(aim-site).normalized),0,true))
            {
                Notes(team).Post=(site,now+Patience);
                skyPosts[team.Id]=site;
            }
            return false;

            // Not so close to another team that one burst gets both.
            bool Taken(Vector2 at)
            {
                foreach (var (id,other) in skyPosts)
                    if (id!=team.Id && (other-at).sqrMagnitude<Skirmish.DangerClose*Skirmish.DangerClose) return true;
                return false;
            }
        }
        readonly Dictionary<int,Vector2> skyPosts=new();

        Sighting? LastGunship()
        {
            Sighting? last=null;
            foreach (var seen in gunships.Values)
                if (!desk.Lost(seen.Key) && (last is not Sighting other || seen.At>other.At || seen.At==other.At && seen.Key<other.Key)) last=seen;
            return last;
        }

        float EngagementReach(Group g,float weapon,bool infantry,bool airborne) =>
            map.SightLimit(now,Mathf.Min(weapon,Look.ReportReach(Laws.SurveySight(g,g.Garrison>=0,map,now),infantry,null,-1,airborne)));

        // Approach from our side of the contact. A gun truck needs a road, a pilot needs
        // room for the rotor and a position off the pad. Both still need a line of sight.
        internal Vector2? AirStation(Group g,Sighting contact,Site pad=null,bool onlyDestination=false)
        {
            bool flying=g.Stats.Helicopter;
            var target=contact.Position;
            (Vector2 at,float guns)? quietest=null;
            float weapon=contact.Airborne && g.Shoulders(air:true) ? InfantryKit.For(g.Equipment).AirLauncher.Range : g.Stats.Human ? g.Reports[0].WeaponRange :
                flying && contact.Armored && g.Reports[0].Missiles>0 ? g.Vehicle.ArmedRange : g.Vehicle.Gun.Range;
            if (weapon<=0) return null;
            float reach=EngagementReach(g,weapon,contact.Stats.Human,contact.Airborne);
            bool Covers(Vector2 at) => (pad==null || at!=pad.Position) && Look.InReach((at-target).sqrMagnitude,reach) &&
                map.ClearView(at,flying ? Laws.CruiseHeight : g.Stats.Eye,target,contact.Stats.Eye+contact.FlightHeight,Planning);
            // A pilot works from where nothing we know of reaches him, or else from where the least does, and never within reach of
            // what is there against aircraft. That keeps him at his weapon's distance and off the rifles. He leaves his place only for one with half the risk. A gun truck takes the first.
            bool Holds(Vector2 at,bool his=false)
            {
                if (!Covers(at)) return false;
                float guns=flying ? GunsOn(at,Laws.CruiseHeight) : 0;
                // He hides from air defence behind the roofs by himself.
                if (float.IsPositiveInfinity(guns)) guns=GunsOn(at,Laws.LowHeight);
                if (guns==0) return true;
                if (his) guns*=.5f;
                if (guns<(quietest?.guns ?? float.PositiveInfinity)) quietest=(at,guns);
                return false;
            }
            if (g.EnRoute && Holds(g.Destination,true)) return g.Destination;
            if (onlyDestination) return null;
            if ((!g.EnRoute || quietest==null) && Holds(g.Position,true)) return g.Position;
            var back=(home-target).normalized;
            if (back==default) back=-ahead;
            foreach (float angle in soloAngles)
            {
                var at=target+Turn(back,angle)*(reach-6);
                if (flying) at=own.Size.Clamp(at,g.Vehicle.Airframe.Length*.5f);
                else if (!map.Routes.NearestReachable(g.Position,at,g.Stats.Travel,out at,6)) continue;
                if (Holds(at)) return at;
            }
            return quietest?.at;
        }

        // Those we know of who could fire on a helicopter at this height over a place: everybody with a rifle or a gun on the
        // roof, by how large he looks to them from there. Without end when one of them is there against aircraft.
        float GunsOn(Vector2 at,float height)
        {
            float guns=0;
            foreach (var seen in picture.Contacts.Values)
            {
                float away=(seen.Position-at).sqrMagnitude, reach=seen.SkyReach;
                if (!seen.Airborne && seen.Located(now) && !desk.Surrendered(seen.Key) && Look.InReach(away,reach) &&
                    map.ClearView(seen.Position,seen.Stats.Eye,at,height,Planning))
                    guns+=seen.Stats.GuardsAirspace ? float.PositiveInfinity : reach*reach/Mathf.Max(1,away);
            }
            return guns;
        }
    }
}
