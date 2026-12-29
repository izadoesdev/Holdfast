using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        internal Vector2 lastScout;
        internal int scoutAt=-1;
        internal Sighting? traffic;

        internal bool HasScoutReport(int tick) => scoutAt>=0 && tick-scoutAt<CommandPost.Expiry;

        internal void WatchTraffic()
        {
            foreach (var c in desk.Contacts.Values)
                if (c.At>(traffic?.At ?? -1) && !c.ByEar && !c.Airborne && c.Vehicle!=null &&
                    c.Facing!=Vector2.zero && map.OnRoad(c.Position) && Covered(c.Position,null)) traffic=c;
        }

        internal bool AtStop(Group g) => g.AllowsDispatch && !g.ActiveOrder && !g.HasPassengers &&
            !g.RecentFire(now) && !g.OnMission && Heard(g);

        internal bool FreeForWork(Group g,Vector2 at) => AtStop(g) && CanRelieve(g,now) && !Committed(g.Id) && !OnRun(g.Id) &&
            !LeavesPost(g,at) && (g.Garrison<0 || !buildings[g.Garrison].CrewWork);

        internal float TimeToBank(Group g,Vector2 bank) =>
            g.Vehicle==null ? Walk(g,g.Position,bank) : DriveTime(g,g.Position,bank);

        internal bool CanEquip(FieldOp job)
        {
            int stores=Skirmish.FieldJob.Of(job).Price(own.Faction);
            // A shorter drive is optional. Keep the next squad affordable.
            if (job==FieldOp.Bridge && own.Offers(Role.Line))
            {
                var squad=own.RecruitOffer(Role.Line);
                if (own.Personnel>=squad.staff) stores+=squad.cost;
            }
            return own.Supplies-Promised()>=stores;
        }

        // Do not send the crew into the traffic. Hold the last road report until there is a gap under friendly eyes.
        internal bool Covered(Vector2 at,Group crew)
        {
            foreach (var g in desk.Units)
            {
                if (g==crew || !g.Ready || !Heard(g) || !g.Stats.Human || g.LowAmmo || g.Riding!=null) continue;
                foreach (ref readonly var p in g.Reports)
                {
                    if (!p.CanReport || p.EnRoute || p.Ammo<=0 || p.WeaponRange<=0 ||
                        !Look.InReach((p.Position-at).sqrMagnitude,map.SightLimit(now,p.WeaponRange))) continue;
                    if (p.Building>=0 ? p.Post>=0 && Look.Through(map,buildings[p.Building],p.Post,at,1.6f,planning:Planning)
                        : picture.InView(p.Position,at,p.WeaponRange)) return true;
                }
            }
            return false;
        }
    }

    public sealed partial class Skirmish
    {
        // As on the player's screen, only the aircraft is disclosed, never its crew or patrol point.
        internal float? WatchSky(Commander planner,int side)
        {
            if (SeenScout(side) is not Vector3 point) return null;
            planner.lastScout=point.Ground();
            planner.scoutAt=Ticks;
            return point.y-Map.Elevation(planner.lastScout);
        }

        Vector3? SeenScout(int side)
        {
            foreach (var army in sides)
            {
                if (!Hostile(army.Side,side)) continue;
                foreach (var drone in Picture(army.Side)?.Drones ?? Teams(army.Side))
                    if (drone.Role==Role.Drone && drone.Flight>0 &&
                        DronePose(Desk(army.Side).Units[drone.Id],1,out var point,drift:false) && SeenBlast(point,side))
                        return point;
            }
            return null;
        }

        // Keep the centre inside both circles, including when the radio report is rounded.
        static Vector2 JamPoint(Group driver,Vector2 scout)
        {
            float reach=Mathf.Max(JamReach*.9f,(Vector2.Distance(driver.Position,scout)+JamReach-JamRadius)*.5f);
            return Vector2.MoveTowards(driver.Position,scout,reach);
        }

        internal void ScreenScout(Commander planner,CommandPost desk,Force force)
        {
            if (!planner.HasScoutReport(Ticks) || force.Wants(JamPrice)!=null) return;
            var scout=planner.lastScout;
            Group driver=null;
            float best=float.PositiveInfinity;
            foreach (var g in desk.Units)
            {
                if (g.Trip is { Op:FieldOp.Jam } trip && DistanceSquared(trip.At,scout)<=JamRadius*JamRadius) return;
                if (!OffersField(g,FieldOp.Jam) || !g.Ready || !planner.Heard(g)) continue;
                if (JammerOf(Team(g)) is Jammer jam)
                {
                    if (Ticks<jam.End && DistanceSquared(jam.Center,scout)<=JamRadius*JamRadius) return;
                    continue;
                }
                if (g.Trip!=null || g.Issued!=0 && PickupStop(g)) continue;
                float d=DistanceSquared(g.Position,scout);
                bool available=g.Issued==0 && !g.HasPassengers && g.AllowsDispatch || planner.FreeForWork(g,scout);
                if (d<best && (d<=Laws.Square(JamReach+JamRadius) || available))
                    (driver,best)=(g,d);
            }
            if (driver==null) return;
            // A parked car can jam while it waits for passengers. Only an unassigned one goes closer.
            if (best<=Laws.Square(JamReach+JamRadius))
            {
                if (!Sighting.Recent(planner.scoutAt,-1,Ticks)) return;
                var at=JamPoint(driver,scout);
                if (Interference.Order(driver,at,false)==null) FieldCommand(driver,FieldOp.Jam,at,true,driver.Issued);
                return;
            }
            var center=Vector2.MoveTowards(scout,driver.Position,JamRadius-VehicleLibrary.DroneOrbit);
            if (!planner.picture.UnderGuns(Vector2.MoveTowards(center,driver.Position,JamReach)))
                FieldCommand(driver,FieldOp.Jam,center,true,driver.Issued);
        }

        // Take only crews left free after the attack, relief and supply orders have gone out.
        internal void DefendApproaches(Commander planner,CommandPost desk,Force force)
        {
            planner.WatchTraffic();
            if (planner.traffic is not Sighting report || !planner.CanEquip(FieldOp.Roadblock)) return;
            foreach (var b in Deployed.All)
                if (b.Side==force.Side && b.Kind==FieldOp.Roadblock && (b.Ready || b.Builder!=null) &&
                    DistanceSquared(report.Position,b.At)<=Laws.Square(Town.SearchRadius)) return;
            Group crew=null;
            Vector2 site=default;
            float range=float.PositiveInfinity;
            foreach (var g in desk.Units)
            {
                if (g.Trip is { Op:FieldOp.Roadblock } trip &&
                    DistanceSquared(report.Position,trip.At)<=Laws.Square(Town.SearchRadius)) return;
                if (!OffersField(g,FieldOp.Roadblock) || !planner.FreeForWork(g,report.Position)) continue;
                if (RoadSite(g,report,ref range,ref site,planner)) crew=g;
            }
            if (crew!=null) FieldCommand(crew,FieldOp.Roadblock,site,true,crew.Issued);
        }

        // Follow the reported lane towards the crew, stopping at a bend. Leave the last hull position clear.
        bool RoadSite(Group g,Sighting report,ref float range,ref Vector2 site,Commander planner=null)
        {
            float width=2*FieldEquipment.Reach;
            Vector2 step=report.Facing.normalized;
            if (Vector2.Dot(step,g.Position-report.Position)<0) step=-step;
            bool found=false;
            for (float along=width;along<=Town.SearchRadius;along+=width)
            {
                var at=report.Position+step*along;
                if (!Map.OnRoad(at)) break;
                float d=DistanceSquared(g.Position,at);
                if (d>=range || g.Role!=Role.Engineer && d>Laws.Square(Town.SearchRadius)) continue;
                if (planner!=null ? planner.picture.UnderGuns(at) || !planner.Covered(at,g) :
                    Lookout(g.Side,at,guarding:Team(g))==null) continue;
                (site,range,found)=(at,d,true);
            }
            return found;
        }

        // Aim the net at the gunner. In a rifle squad he need not be the leader.
        Person StationaryGun(Group gun)
        {
            if (!gun.Commandable || gun.Pending || gun.EnRoute || gun.Riding!=null || gun.Garrison>=0 || gun.Stats.Helicopter) return null;
            var team=Team(gun);
            if (gun.Vehicle!=null || Profile.Indirect(gun.Role)) return team.Leader;
            foreach (var p in team.People)
                if (p.Mobile && !p.Inside && !p.TravelPending && p.UsesMachineGun) return p;
            return null;
        }

        static Vector2 NetPoint(Vector2 target,int i) =>
            i<0 ? target : target+Group.Bearing(i)*(FieldEquipment.Reach-1);

        bool StillParked(int side,Vector2 at)
        {
            foreach (var gun in Desk(side).Units)
                if (StationaryGun(gun) is Person p && DistanceSquared(p.Position,at)<=Laws.Square(FieldEquipment.Reach) &&
                    !Deployed.Covers(p)) return true;
            return false;
        }

        // Only the aircraft we see and our own positions. We cannot read the other player's feed.
        internal void HideEquipment(Commander planner,CommandPost desk,float altitude)
        {
            if (!planner.CanEquip(FieldOp.Camouflage)) return;
            var eye=planner.lastScout;
            foreach (var gun in desk.Units)
            {
                if (!planner.Heard(gun) || StationaryGun(gun) is not Person target) continue;
                if (!InDroneView(eye,target) || !AerialSight(eye,target,altitude)) continue;
                Group crew=null;
                float best=Town.SearchRadius*Town.SearchRadius;
                foreach (var g in desk.Units)
                {
                    if (g.Trip is { Op:FieldOp.Camouflage } trip && DistanceSquared(trip.At,target.Position)<=FieldEquipment.Reach*FieldEquipment.Reach)
                    {
                        crew=null;
                        break;
                    }
                    float d=DistanceSquared(g.Position,target.Position);
                    if (d>=best || !OffersField(g,FieldOp.Camouflage) || !planner.AtStop(g)) continue;
                    // People already under the net need not give up their post to put it up.
                    if (Deployed.Order(g,target.Position,FieldOp.Camouflage,false)!=null &&
                        (g==gun || planner.picture.UnderGuns(target.Position) || !planner.FreeForWork(g,target.Position))) continue;
                    (crew,best)=(g,d);
                }
                if (crew==null) continue;
                // The centre can be against a wall. Try the clear sides, still covering the gun.
                for (int i=-1;i<Group.Octants;i++)
                {
                    var at=NetPoint(target.Position,i);
                    if (FieldCommand(crew,FieldOp.Camouflage,at,true,crew.Issued)==null) return;
                }
            }
        }

        float DetourSaved(Group truck,BridgeSpan span,float timeLeft,out Vector2 near,out Vector2 far)
        {
            near=span.Along(truck.Position)<0 ? span.A : span.B;
            far=near==span.A ? span.B : span.A;
            if (!truck.EnRoute || truck.Pending || truck.Vehicle==null || truck.Stats.Helicopter ||
                span.Along(truck.Position)*span.Along(truck.Destination)>=0) return 0;
            float via=Map.Routes.Least(truck.Position,near,truck.Vehicle)+Vector2.Distance(near,far)+
                Map.Routes.Least(far,truck.Destination,truck.Vehicle);
            return Mathf.Min(timeLeft,truck.Vehicle.DriveTime(Team(truck).Leader.RouteLeft))-truck.Vehicle.DriveTime(via);
        }

        // A crossing pays for itself if the work and the shorter drive take less time than today's detour.
        internal void ShortenDetour(Commander planner,CommandPost desk,Force force)
        {
            if (!planner.CanEquip(FieldOp.Bridge)) return;
            foreach (var span in Bridges)
            {
                if (span.Open || Decks.At(span,force.Side)?.Crew!=null) continue;
                foreach (var truck in desk.Units)
                {
                    float saved=DetourSaved(truck,span,planner.ForecastLeft,out var near,out var far);
                    if (saved<=0 || !planner.Heard(truck) || planner.picture.UnderGuns(near) || planner.picture.UnderGuns(far)) continue;
                    Group builder=null;
                    foreach (var g in desk.Units)
                    {
                        if (!OffersField(g,FieldOp.Bridge) || !planner.FreeForWork(g,near) ||
                            span.Along(g.Position)*span.Along(near)<0) continue;
                        float ready=planner.TimeToBank(g,near)+Decks.Seconds(Team(g),arrived:false);
                        if (ready<saved) (builder,saved)=(g,ready);
                    }
                    if (builder!=null && FieldCommand(builder,FieldOp.Bridge,span.Center,true,builder.Issued)==null) return;
                }
            }
        }

        // A suggestion belongs to the selected crew and the place drawn for it. It never issues an order.
        internal readonly struct FieldOffer
        {
            internal readonly Group Crew;
            internal readonly int Issued,Price;
            internal readonly FieldOp Op;
            internal readonly Vector2 At;

            internal FieldOffer(Group crew,FieldOp op,Vector2 at,int price) =>
                (Crew,Issued,Op,At,Price)=(crew,crew.Issued,op,at,price);
        }

        internal bool CanSuggest(Group g) => g!=null && (g.Stats.LaysMines || g.Stats.PhoneCrew ||
            g.Stats.FieldRepairs || OffersField(g,FieldOp.Jam));

        internal bool FreeForOffer(Group g) => g!=null && !g.ActiveOrder && !g.UnderFire && g.Trip==null &&
            FieldCrew(g)!=null && !Mines.Working(g) && !Engineering.Working(g) && !Deployed.Working(g) &&
            !Phones.Working(g) && !Salvage.Working(g) && !Team(g).Bridging;

        internal int OfferPrice(Group g,FieldOp op,Vector2 at)
        {
            if (op==FieldOp.Salvage) return -(Salvage.Quote(g,at)?.supplies ?? 0);
            if (op==FieldOp.Phone) return Phones.Quote(g,at)?.price ?? PhonePrice;
            if (op==FieldOp.Bridge && Decks.Site(at) is BridgeSpan span && Decks.At(span,g.Side)!=null ||
                op is FieldOp.Camouflage or FieldOp.Roadblock && Deployed.Begun(g.Side,at)?.Kind==op) return 0;
            return FieldJob.Of(op).Price(Of(g.Side).Faction);
        }

        // Never recommend working under a reported gun. A direct order is still the player's call.
        bool SafeOffer(Group g,FieldOp op,Vector2 at)
        {
            var leader=Team(g).Leader;
            if (leader.WatchedAt(at)) return false;
            // Bridge builders choose their bank themselves instead of taking a field trip.
            if (op==FieldOp.Bridge) return Decks.Order(g,at,false,out var bank)==null && !leader.WatchedAt(bank);
            return FieldCommand(g,op,at,false,g.Issued,out var approach)==null &&
                !leader.WatchedAt(approach ?? leader.Position);
        }

        internal bool StillOffered(in FieldOffer job) =>
            job.Crew.Issued==job.Issued && FreeForOffer(job.Crew) &&
            OfferPrice(job.Crew,job.Op,job.At)==job.Price && job.Price<=Of(job.Crew.Side).Supplies &&
            Registered(job.Crew) && SafeOffer(job.Crew,job.Op,job.At);

        // Compare time to the first useful result, including the approach. Manual orders can still go farther or wait.
        internal FieldOffer? SuggestField(Group g)
        {
            if (!CanSuggest(g) || !FreeForOffer(g)) return null;
            var force=Of(g.Side);
            var desk=Desk(g.Side);
            FieldOffer? best=null;
            float soonest=float.PositiveInfinity;
            float TravelTime(Vector2 at,float reach=0) => g.Vehicle==null ?
                Laws.MarchTime(g.Stats.Speed,Mathf.Max(0,Vector2.Distance(g.Position,at)-reach),g.Tired) :
                g.Vehicle.DriveTime(Mathf.Max(0,Map.Routes.Least(g.Position,at,g.Vehicle)-reach));

            bool Consider(FieldOp op,Vector2 at,float seconds)
            {
                if (seconds>=soonest) return false;
                if (op is FieldOp.Roadblock or FieldOp.Camouflage && Deployed.Begun(g.Side,at) is { } begun && begun.Kind==op)
                    at=begun.At;
                int price=OfferPrice(g,op,at);
                if (price>force.Supplies || !SafeOffer(g,op,at)) return false;
                best=new FieldOffer(g,op,at,price);
                soonest=seconds;
                return true;
            }

            if (OffersField(g,FieldOp.Phone))
                foreach (var site in force.Sites)
                    if (!site.Lost && RadioCut(site) && Phones.Order(g,site.Position,false)==null)
                        Consider(FieldOp.Phone,site.Position,FieldTime(g,FieldOp.Phone,site.Position));

            if ((OffersField(g,FieldOp.Jam) || OffersField(g,FieldOp.Camouflage)) && SeenScout(g.Side) is Vector3 scout)
            {
                var eye=scout.Ground();
                if (OffersField(g,FieldOp.Jam))
                {
                    var point=JamPoint(g,eye);
                    bool covered=false;
                    foreach (var jam in Jammers)
                        if (jam.Carrier.Side==g.Side && Ticks<jam.End && DistanceSquared(jam.Center,eye)<=JamRadius*JamRadius)
                            covered=true;
                    if (!covered && Interference.Order(g,point,false)==null)
                        Consider(FieldOp.Jam,point,JamDeploy*Step);
                }
                if (OffersField(g,FieldOp.Camouflage))
                    foreach (var gun in desk.Units)
                    {
                        if (StationaryGun(gun) is not Person target || DistanceSquared(g.Position,target.Position)>Laws.Square(Town.SearchRadius) ||
                            !InDroneView(eye,target) || !AerialSight(eye,target,scout.y-Map.Elevation(eye))) continue;
                        for (int i=-1;i<Group.Octants;i++)
                        {
                            var at=NetPoint(target.Position,i);
                            if (Consider(FieldOp.Camouflage,at,WorkTime(FieldOp.Camouflage,at))) break;
                        }
                    }
            }

            if (OffersField(g,FieldOp.Salvage) && Picture(g.Side) is BattlePicture view)
                foreach (var wreck in view.Wrecks)
                {
                    var at=wreck.Motion.Position;
                    if (wreck.Motion.Dead && DistanceSquared(g.Position,at)<=Laws.Square(Town.SearchRadius) &&
                        Observed(g.Side,at,aerial:false) && Salvage.Quote(g,at) is { } quote)
                        Consider(FieldOp.Salvage,at,TravelTime(at)+quote.seconds);
                }

            if (OffersField(g,FieldOp.Roadblock))
            {
                Sighting? last=null;
                foreach (var c in desk.Contacts.Values)
                    if (c.At>(last?.At ?? -1) && !c.ByEar && !c.Airborne && c.Vehicle!=null &&
                        c.Facing!=Vector2.zero && Map.OnRoad(c.Position) && desk.IsContact(c,Ticks)) last=c;
                float range=Laws.Square(Town.SearchRadius);
                Vector2 site=default;
                if (last is Sighting road && RoadSite(g,road,ref range,ref site))
                    Consider(FieldOp.Roadblock,site,WorkTime(FieldOp.Roadblock,site));
            }

            if (OffersField(g,FieldOp.Bridge))
                foreach (var span in Bridges)
                {
                    if (span.Open || Decks.At(span,g.Side)?.Crew!=null) continue;
                    foreach (var truck in desk.Units)
                    {
                        float left=Rules.Deadline>0 ? (Rules.Deadline-Ticks)*Step : float.PositiveInfinity;
                        float saved=DetourSaved(truck,span,left,out var near,out _);
                        if (saved<=0 || span.Along(g.Position)*span.Along(near)<0) continue;
                        float ready=TravelTime(near)+FieldTime(g,FieldOp.Bridge,span.Center);
                        if (ready<saved) Consider(FieldOp.Bridge,span.Center,ready);
                    }
                }
            return best;

            float WorkTime(FieldOp op,Vector2 at) =>
                TravelTime(at,Deployments.CrewReach(op))+FieldTime(g,op,at);
        }

        // Neither job calls anybody away. Try the same preview the player sees, at the crew's own stop.
        internal void LocalWork(Commander planner,CommandPost desk,Force force)
        {
            foreach (var g in desk.Units)
            {
                bool phone=OffersField(g,FieldOp.Phone) && !Phones.Wired(g.Side,g.Position);
                bool salvage=OffersField(g,FieldOp.Salvage);
                if ((!phone && !salvage) || !planner.AtStop(g)) continue;
                if (phone && planner.CanEquip(FieldOp.Phone))
                    foreach (var site in force.Sites)
                        if (!site.Lost && (RadioCut(site) || Interference.Jammed(g.Side,g.Position)) &&
                            Phones.Order(g,site.Position,false)==null &&
                            FieldCommand(g,FieldOp.Phone,site.Position,true,g.Issued)==null) break;
                if (salvage && planner.FreeForWork(g,g.Position) && Salvage.AtHand(g) is Person hull)
                    FieldCommand(g,FieldOp.Salvage,hull.Position,true,g.Issued);
            }
        }
    }
}
