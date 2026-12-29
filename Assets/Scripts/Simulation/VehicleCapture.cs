using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Force
    {
        // Each side keeps its own work when the squad at the hatch is called away.
        internal readonly Dictionary<int,int> ClaimedTicks=new();
    }

    internal sealed partial class Section
    {
        internal Faction Equipment;
        // Whoever could leave the lost vehicle has.
        internal bool CrewOut;
        internal int CrewSize => Stats.PersonnelFor(Equipment);
        // The vehicle it was sent to take, until it has it or gives it up.
        internal VehicleClaim Claim
        {
            get
            {
                foreach (var claim in Company.Claims)
                    if (claim.Squad.Id==Id && claim.Order==LastOrder) return claim;
                return null;
            }
        }

        // The order is to approach this hull. Fire from it still stops the squad.
        internal bool Threatening(int key,bool firing) =>
            firing || Accepted.Purpose!=MovePurpose.Board || Claim?.Hull.Key!=key;

        internal bool Threatening(in Sighting sight) =>
            Threatening(sight.Key,sight.Action==Sighting.Activity.Firing);

        // What is still aboard of a load taken from the enemy, and what of it has been handed over at home.
        internal int Loot, LootHome;

        internal void InheritVehicle(Section source)
        {
            Vehicle=source.Vehicle;
            Equipment=source.Equipment;
            EquipmentSide=source.EquipmentSide;
        }
    }

    // The slot, the price and the crew are set aside when a squad is sent for a vehicle, as for a unit in
    // training. The vehicle uses them up. A squad that never gets that far gives them back.
    internal sealed class VehicleClaim
    {
        internal Group Squad;
        internal Person Hull;
        // Where the vehicle stood when the squad was sent.
        internal Vector2 At;
        internal int Order, Progress, Cost, Staff;

        internal void Reserve(Force f)
        {
            if (f.ClaimedTicks.Remove(Hull.Key,out int prior)) Progress=prior;
            f.Claims.Add(this);
            f.Supplies-=Cost;
            f.Personnel-=Staff;
        }

        internal void End(Force f,bool taken=false)
        {
            f.Claims.Remove(this);
            if (taken) return;
            if (Progress>0) f.ClaimedTicks[Hull.Key]=Progress;
            f.Supplies+=Cost;
            f.Personnel+=Staff;
        }
    }

    public sealed partial class Skirmish
    {
        // A captured vehicle keeps its build through further captures. Reports and orders belong to the crew.
        internal int EquipmentSide(Group group) => group.Stats.Human ? group.Side : Team(group).EquipmentSide;
        internal int EquipmentSide(int key) => (uint)key<people.Count ? people[key].Team.EquipmentSide : ContactSide(key);
        internal Faction EquipmentFaction(Group group) => group.Equipment;
        internal Faction EquipmentFaction(int key) => (uint)key<people.Count ? people[key].Team.Equipment : Of(ContactSide(key)).Faction;

        internal static int CaptureTicks(VehicleSpec vehicle) => Production.TicksPerSecond*
            (vehicle.Armor switch { VehicleArmor.Tank=>30, VehicleArmor.Light=>20, _=>12 });
        const float CaptureReach=6;
        internal static int CaptureCost(Profile vehicle,Faction equipment) => (vehicle.CostFor(equipment)+3)/4;

        internal void AbandonVehicle(Person hull)
        {
            if (hull==null || !hull.Mobile || hull.Airborne || hull.Team.Stats.Human || hull.Team.Wiped || hull.Team.Isolated ||
                (uint)hull.Key>=people.Count || people[hull.Key]!=hull ||
                hull.Injuries>=hull.Team.Durability) return;

            var team=hull.Team;
            StopWork(team);
            if (Profile.Battery(team.Role) && team.LaidAt>=0) team.PackBattery(Ticks);
            team.Mission=null;
            team.ForcedTarget=null;
            team.Accepted=default;
            team.Destination=hull.Position;
            team.LastReceived=Desk(team.Side).Units[team.Id].Issued;
            hull.StandDown(Ticks);
            hull.Health=Condition.Unable;
            // An aircraft left on the ground glides no more.
            if (hull.Flight!=null && !hull.Airborne) hull.Flight.Rotor=hull.Flight.VerticalSpeed=0;
            hull.DamageTick=Ticks;
            Retire(team,RadioFor(team.Side));
            // The crew reports where it left the vehicle once. Later updates need a witness.
            foreach (var (side,picture) in pictures)
                if (!Hostile(team.Side,side)) picture.Remember(hull,Ticks);
            // The normal emergency exit retries until every passenger has a safe landing.
            if (team.Stats.Seats>0) transporting=true;
        }

        // Whoever secures a vehicle or gets into one stays at it, and looks and fires from where he stands.
        internal bool StaysAtVehicle(Section squad) => squad.Claim!=null || Desk(squad.Side).Units[squad.Id].Boarding!=null;

        internal static bool AbandonedHull(Person hull) => hull.Health==Condition.Unable && hull.Team.Wiped;
        bool Capturable(Person hull,int side) => AbandonedHull(hull) ? hull.HullPresent :
            Hostile(hull.Team.Side,side) && !hull.Airborne && hull.Crew.Disabled && hull.Mobile && !hull.Team.Isolated && !hull.Team.Wiped;

        // Whoever got in couldn't drive to a repair and would have to get straight out again (MindFire), with the price gone.
        bool TooHotToTake(Person hull,Force f) => hull.Flight==null && hull.Crew.Disabled && hull.Team.Vehicle.Burning(hull.Injuries) &&
            !Mends(f,hull.Position);

        // The aircraft's separate camera feed cannot publish targets to the ground view.
        bool HullInSight(Person hull,int side) => hull.Team.Side==side ?
            Observed(side,hull.Position,aerial:false) : Visible(hull,side,record:false);

        // A squad can be sent to an empty hull that nobody has in sight. Whether somebody has taken it since shows
        // when they get there, never in the answer to the order. That answer has to be the same on every machine,
        // so it asks the hull. Only the preview on the player's own screen asks what this army remembers.
        bool CaptureTarget(Person hull,int side,bool apply)
        {
            if (!AbandonedHull(hull)) return Capturable(hull,side) && HullInSight(hull,side);
            return (hull.HullPresent || !Observed(side,hull.Position)) &&
                (apply || Picture(side)?.WreckIndex(hull.Key)>=0 || HullInSight(hull,side));
        }

        internal static string CaptureExpense(Force f,Profile vehicle,Faction equipment) =>
            CaptureExpense(f,vehicle,equipment,null,out _,out _);

        static string CaptureExpense(Force f,Profile vehicle,Faction equipment,VehicleClaim returning,out int cost,out int staff)
        {
            cost=staff=0;
            if (!f.Offers(vehicle)) return "No trained crew for this vehicle";
            cost=CaptureCost(vehicle,equipment);
            staff=vehicle.PersonnelFor(equipment);
            return f.Wants(cost-(returning?.Cost ?? 0),staff-(returning?.Staff ?? 0));
        }

        bool CaptureHands(Section squad,out int fit,bool working=false)
        {
            fit=0;
            int ready=0;
            foreach (var p in squad.People)
            {
                // On the job, someone out of breath only needs a rest.
                bool winded=working && p.Health==Condition.Exhausted && p.Grounded;
                if (!winded && !Town.CanHold(p) || p.Inside || p.Pinned || p.InCare) continue;
                ++fit;
                if (working && (winded || !p.HasTeamOrder || p.TravelPending || p.UnderFire(Ticks) ||
                    Ticks<p.DiveUntil || !AtDoor(p,squad.Destination))) continue;
                if (++ready==2) return true;
            }
            return false;
        }

        internal string CaptureOrder(Group unit,Vector2 at,bool apply)
        {
            if (!Able(unit) || !unit.Stats.TakesVehicle)
                return "Select infantry, gunners or engineers";
            if (!Map.Size.Inside(at)) return "Choose a point on the map";
            var squad=Team(unit);
            if (unit.Boarding!=null || unit.Posted || unit.PendingWork!=null || squad.Work!=null ||
                squad.InboundOrder || squad.Garrison!=null || squad.Wiped || !CaptureHands(squad,out _))
                return "Needs two healthy soldiers on foot";

            var hull=ClaimTarget(unit,at,apply);
            if (hull==null) return "Choose an abandoned or disabled enemy vehicle";
            return Claim(unit,squad,hull,apply);
        }

        internal (Profile stats,Faction equipment,int seconds)? CaptureQuote(Group unit,Vector2 at)
        {
            var hull=ClaimTarget(unit,at,false);
            if (hull==null) return null;
            int left=CaptureTicks(hull.Team.Vehicle)-Of(unit.Side).ClaimedTicks.GetValueOrDefault(hull.Key);
            return (hull.Team.Stats.Issue,hull.Team.Equipment,Mathf.CeilToInt(left*Step));
        }

        Person ClaimTarget(Group unit,Vector2 at,bool apply)
        {
            Person hull=null;
            float best=CaptureReach*CaptureReach;
            foreach (var candidate in vehicles)
            {
                float gap=DistanceSquared(candidate.Position,at);
                if (gap>=best || !CaptureTarget(candidate,unit.Side,apply)) continue;
                best=gap;
                hull=candidate;
            }
            return hull;
        }

        string Claim(Group unit,Section squad,Person hull,bool apply)
        {
            // A squad sent on to a second vehicle gives up what the first had set aside.
            var f=squad.Company;
            var stats=hull.Team.Stats.Issue;
            var equipment=hull.Team.Equipment;
            VehicleClaim first=null;
            foreach (var claim in f.Claims)
            {
                if (claim.Hull==hull && claim.Order==claim.Squad.Issued) return "Already securing this vehicle";
                if (claim.Squad==unit) first=claim;
            }
            if (CaptureExpense(f,stats,equipment,first,out int cost,out int staff) is string error) return error;

            if (HullInSight(hull,unit.Side) && TooHotToTake(hull,f)) return "On fire. Tow it to a base or bring a supply truck";

            // Check terrain only. An unseen vehicle must never change the order preview.
            Vector2 door=default;
            float best=float.PositiveInfinity;
            for (int face=0;face<3;face++)
            {
                var point=TransportPoint(hull.Team,face,0);
                float gap=DistanceSquared(point,squad.Position);
                if (gap>=best || !Map.Routes.OpenSegment(point,hull.Position,Travel.Foot) ||
                    !Map.Routes.Reachable(squad.Position,point,Travel.Foot)) continue;
                best=gap;
                door=point;
            }
            if (float.IsPositiveInfinity(best)) return "No clear approach to the vehicle";
            if (apply)
            {
                first?.End(f);
                Transmit(squad,Intent.Move,door,"Secure "+stats.OrderName(EquipmentFaction(hull.Key)),purpose:MovePurpose.Board);
                new VehicleClaim { Squad=unit, Hull=hull, At=hull.Position, Order=unit.Issued,
                    Cost=cost, Staff=staff }.Reserve(f);
            }
            return null;
        }

        internal void StepCapture()
        {
            // A fresh hit leaving one point of armour can force even a surviving crew out.
            foreach (var p in vehicles)
                if (p.DamageTick==Ticks-1 && p.Mobile && p.Injuries>0 && !p.LethalHitPending &&
                    p.Injuries+1==p.Team.Durability) AbandonVehicle(p);

            foreach (var f in turns)
                for (int i=f.Claims.Count-1;i>=0;--i)
                {
                    var claim=f.Claims[i];
                    if (SecureVehicle(f,claim)) continue;
                    var crew=Team(claim.Squad);
                    if (crew.LastOrder==claim.Order) crew.ResumeOrder(OrderPause.Watched,Ticks);
                    claim.End(f);
                }
        }

        // False once the squad has to give the vehicle up.
        bool SecureVehicle(Force f,VehicleClaim claim)
        {
            var g=claim.Squad;
            var squad=Team(g);
            var hull=claim.Hull;
            if (squad.LastReceived>claim.Order || squad.Safe || squad.Wiped || squad.Riding!=null) return false;
            // The squad only learns that somebody took, towed or repaired it once their army has the place in view.
            bool there=Capturable(hull,g.Side) && DistanceSquared(hull.Position,claim.At)<CaptureReach*CaptureReach;
            if (!there && Observed(g.Side,claim.At)) return Stop("Vehicle gone or manned again");
            if (there && HullInSight(hull,g.Side) && TooHotToTake(hull,f)) return Stop("Vehicle on fire");
            if (squad.LastReceived<claim.Order) return true;
            if (squad.LastOrder!=claim.Order || squad.Reply is OrderReply.Refused or OrderReply.Unreachable)
                return false;

            bool ready=CaptureHands(squad,out int fit,working:true) && there && hull.Velocity.sqrMagnitude<.01f &&
                !HasRiders(hull.Team) && HullInSight(hull,g.Side);
            if (ready)
                foreach (var other in people)
                    if (Hostile(other.Team.Side,g.Side) && Town.CanHold(other) && AtDoor(other,squad.Destination))
                    {
                        ready=false;
                        break;
                    }
            if (!ready)
            {
                if (fit<2) return Stop("Needs two healthy soldiers");
                // Somebody wounded can lie on the very spot. A squad that stands beside it waits out the fire.
                return squad.Reply!=OrderReply.Short || squad.MembersInTransit || AtDoor(squad.Leader,squad.Destination);
            }
            // At the hatch they see the crew firing before the next sighting reaches the map.
            if (hull.InAction(Ticks) || squad.Leader.WatchedAt(squad.Destination))
            {
                squad.PauseOrder(OrderPause.Watched,Ticks);
                return true;
            }
            if (squad.PausedFor==OrderPause.Watched && !squad.ResumeOrder(OrderPause.Watched,Ticks)) return true;
            if (++claim.Progress<CaptureTicks(hull.Team.Vehicle)) return true;

            var stats=hull.Team.Stats.Issue;
            if (hull.Mobile) AbandonVehicle(hull);
            if (!hull.Team.Wiped) return false;
            claim.End(f,taken:true);
            var vehicle=Add(g.Side,stats,NextCall(f,stats.Family,stats,hull.Team.Equipment),hull.Position,captured:hull);
            Desk(g.Side).LogAt(Ticks,DeskUpdate.Info,$"{g.Call} secured {vehicle.Call}",position:hull.Position,unit:g.Id);
            return true;

            bool Stop(string why)
            {
                Desk(g.Side).LogAt(Ticks,DeskUpdate.Info,$"{g.Call} / Capture stopped / {why}",position:g.Position,unit:g.Id);
                return false;
            }
        }

        // The driver of a truck taken with its load brings it to the nearest base, unless he is told otherwise. The army at home
        // answers it with supplies like a load of our own. What he hands to our own squads on the way is spent there.
        void BringLoot(Force f,Section s)
        {
            if (s.Loot==0) return;
            var driver=s.Leader;
            s.Loot=Mathf.Min(s.Loot,s.Reserve);
            if (s.Wiped || !driver.Mobile || driver.Crew.Disabled || driver.TravelPending) return;
            var truck=Desk(s.Side).Units[s.Id];
            Site home=null;
            float best=float.PositiveInfinity;
            foreach (var site in f.Sites)
            {
                if (site!=f.Sites[0] && site.Type!=Works.ForwardBase || !CanSupplyTo(site)) continue;
                float gap=DistanceSquared(s.Position,site.SupplyPoint);
                if (gap<best) (home,best)=(site,gap);
            }
            if (home!=null && best<=f.ResupplyReach*f.ResupplyReach)
            {
                int part=Mathf.Min(FreightRate,s.Loot);
                s.Reserve-=part;
                s.Loot-=part;
                s.LootHome+=part;
                home.Ammo+=part;
                s.BeginTransfer(Ticks);
                ReportStock(f,home);
            }
            // Nobody has given this driver an order yet.
            else if (home!=null && truck.Issued==0 && Map.Routes.NearestReachable(s.Position,
                Vector2.MoveTowards(home.SupplyPoint,s.Position,f.ResupplyReach*.5f),Travel.Wheel,out var stop,f.ResupplyReach*2/5))
                Transmit(s,Intent.Move,stop,"Bring the load home");
            if (s.Loot>0 || s.LootHome==0) return;
            int supplies=Shipment*s.LootHome/Load;
            s.LootHome=0;
            f.Supplies+=supplies;
            Desk(s.Side).LogAt(Ticks,DeskUpdate.Delivery,$"{s.Call} / captured load home  +{supplies} supplies",position:s.Position,unit:s.Id,
                load:((home ?? f.Sites[0]).Name,supplies,0));
        }

        // A new roster entry keeps old orders and radio packets on the retired identity.
        // Move the stores before the first roll call, including a partly spent volley.
        void TransferHull(Section team,Person source)
        {
            team.InheritVehicle(source.Team);
            var hull=team.Leader;
            hull.TakeStations(source);
            if (source.Flight is { } flight)
            {
                hull.Flight.Fuel=flight.Fuel;
                hull.Flight.Dispensed=flight.Dispensed;
                flight.Fuel=flight.Dispensed=0;
            }
            team.Destination=source.Position;
            hull.TravelWith(source.Position,source.Facing);
            hull.TurretFacing=hull.PreviousTurret=source.TurretFacing;
            hull.GunSlope=source.GunSlope;
            hull.Injuries=source.Injuries;
            hull.Crew.CabHits=source.Crew.CabHits;
            hull.Crew.Drive=source.Crew.Drive;
            hull.Crew.SmokeSpent=source.Crew.SmokeSpent;
            hull.Crew.NextSmoke=source.Crew.NextSmoke;
            hull.Crew.InterceptorsSpent=source.Crew.InterceptorsSpent;
            hull.Crew.FlaresSpent=source.Crew.FlaresSpent;
            hull.Crew.NextIntercept=source.Crew.NextIntercept;
            hull.Ammo=source.Ammo;
            hull.BlastAmmo=source.BlastAmmo;
            hull.PersonalFeed=source.PersonalFeed;
            hull.NextRound=source.NextRound;
            team.Reserve=source.Team.Reserve;
            if (team.Stats.Cargo>0) team.Loot=team.Reserve;
            team.NextMortar=source.Team.NextMortar;
            team.VolleySpent=source.Team.VolleySpent;
            team.VolleyReset=source.Team.VolleyReset;
            team.PackUntil=source.Team.PackUntil;
            source.Scrapped=true;
            source.Ammo=source.BlastAmmo=source.Team.Reserve=0;
            source.PersonalFeed=default;
            team.LocalReports[0]=new PersonReport(hull,Ticks);
            indexed=-1;
        }

        internal void HashCapture(ref LanHash h)
        {
            foreach (var f in sides)
            {
                h.Add(f.ClaimedTicks.Count);
                if (f.ClaimedTicks.Count!=0)
                    foreach (var hull in vehicles)
                        if (f.ClaimedTicks.TryGetValue(hull.Key,out int ticks)) { h.Add(hull.Key); h.Add(ticks); }
                h.Add(f.Claims.Count);
                foreach (var claim in f.Claims)
                {
                    h.Add(claim.Squad.Id); h.Add(claim.Order); h.Add(claim.Hull.Key); h.Add(claim.At);
                    h.Add(claim.Progress); h.Add(claim.Cost); h.Add(claim.Staff);
                }
            }
        }

        // The map keeps an empty hull where it was last seen, with the tick of that look, or 0 while somebody sees it.
        // The squad's order stays at the place it was sent, even if the hull turns up elsewhere.
        // Only the local map includes remembered wrecks. A planner asks for its own side explicitly.
        internal void CaptureMarks(List<(Vector2 at,Profile stats,Faction equipment,bool disabled,int progress,int seenAt)> marks,
            int? plannerSide=null)
        {
            int side=plannerSide ?? Viewer;
            var known=plannerSide.HasValue ? null : Picture(side);
            marks.Clear();
            var claims=Of(side).Claims;
            foreach (var hull in vehicles)
            {
                VehicleClaim job=null;
                foreach (var claim in claims)
                    if (claim.Hull==hull) job=claim;
                int kept=known!=null && hull.Health==Condition.Unable ? known.WreckIndex(hull.Key) : -1;
                bool visible=kept<0 && Capturable(hull,side) && HullInSight(hull,side);
                if (job==null && kept<0 && !visible || plannerSide.HasValue && job==null && TooHotToTake(hull,Of(side))) continue;
                var at=job?.At ?? (kept>=0 ? known.Wrecks[kept].Motion.Position : hull.Position);
                bool disabled=kept>=0 ? known.Wrecks[kept].Motion.Disabled : visible && hull.Crew.Disabled;
                int seenAt=kept>=0 ? known.Wrecks[kept].SeenAt : 0;
                marks.Add((at,hull.Team.Stats,EquipmentFaction(hull.Key),disabled,job?.Progress ?? -1,seenAt==Ticks ? 0 : seenAt));
            }
        }
    }
}
