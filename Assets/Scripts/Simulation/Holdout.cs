using System;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Force
    {
        internal int EvacuationTruck=-1;
        internal bool BesideTruck(Vector2 point,Vector2 truck) => (point-truck).sqrMagnitude<=TruckReach*TruckReach;
    }

    internal sealed partial class Section
    {
        internal bool Evacuating => Role==Role.Hauler && Company?.EvacuationTruck==Id;
    }

    public sealed partial class Skirmish
    {
        // One side brings two of three groups home by truck, the other stops them.
        internal sealed class Holdout : Contest
        {
            internal override string Title => "Holdout";
            internal override int DefaultMinutes => 20;
            internal override bool Timed => true;
            internal override int TownCount(int inLand) => 1;
            internal override bool Pickup => true;

            internal override string Objective(in MatchRules rules,int side,Vale layout) =>
                side==1 ? $"Bring two groups from {layout.towns[0].name} to HQ by truck." :
                    $"Stop two groups getting home from {layout.towns[0].name}.";
            internal override string Detail(in MatchRules rules,int side,Vale layout) =>
                "The truck gets three chances. Guard it with infantry.";
            internal override string FirstOrder(int side,Vale layout) =>
                side==1 ? $"Bring infantry and a supply truck into {layout.towns[0].name}." :
                    $"Block the road from {layout.towns[0].name} to enemy HQ.";
            internal override string Tip(int side) =>
                side==1 ? $"Stop within {Force.SupplyReach} m of HQ to deliver a group." : "Don't let two groups reach HQ.";

            internal override void Deploy(Skirmish game,Force f,int lines)
            {
                var wells=game.Wells.Center;
                bool escorts=f==game.Company;
                game.Deploy(f,Role.Line,wells+(escorts ? new Vector2(-33,-66) : new Vector2(87,66)));
                if (lines>1)
                {
                    var escort=Vector2.MoveTowards(wells,game.Company.Yard,105);
                    // The guard can draw first. Use the escort's bay in either deployment order.
                    Vector2? screen=null;
                    if (!escorts && game.Rules.OpeningSquads(1)>1)
                    {
                        if (game.blue.Count>1) screen=game.blue[1].Position;
                        else if (game.FindBay(game.Company,Role.Line,out var at,escort,-game.Front(f))) screen=at;
                    }
                    game.Deploy(f,Role.Line,escorts ? escort : wells+new Vector2(-98,45),screen);
                }
                game.Deploy(f,Role.Hauler);
                game.Deploy(f,Role.Mole);
            }

            internal override void Plan(Skirmish game,Commander planner,Force force,CommandPost desk,bool periodic) =>
                planner.ThinkHoldout(desk,game.Ticks,game.Wells,force==game.Company ? game.EvacuationTruck : -1,periodic,game.EvacuationDelivered);

            internal override Ending Settle(Skirmish game)
            {
                int owner=game.Wells.Owner;
                game.Wells.Sample(game.people);
                game.TellLoss(game.Wells,owner);
                return game.Evacuate();
            }

            internal override bool TurnsOnFight => true;
            internal override string ScoreName => "Groups home";
            internal override int? Score(Skirmish game,int side) => side<0 ? null : game.Evacuated;

            internal override (string,string) Story(Skirmish game,BattleReport report,Func<int,string> who,Func<int,string> at)
            {
                if (game.Winner==1) return ($"{Open(who(1))} brought both groups home.",$"The second one arrived at {at(game.Ticks)}.");
                string home=$"{game.Evacuated} of 2 {(game.Viewer==1 ? "groups" : "enemy groups")} home.";
                return game.Ticks>=game.Rules.Deadline ? ("Time ran out: "+home,null) :
                    ("Too many were lost: "+home,"Only one more was left to fetch.");
            }

            internal override void Compare(Skirmish game,ref LanHash h)
            {
                h.Add(game.EvacuationRun); h.Add(game.EvacuationTruck); h.Add(game.Evacuated);
                h.Add(game.EvacuationLoad); h.Add(game.EvacuationDelivered);
            }
        }

        internal Town Wells => towns[0];

        internal bool Evacuating(Group truck) => truck!=null && Team(truck).Evacuating;

        // One truck stays for the next pickup even when the depot requests supplies.
        bool KeptForPickup(Group truck)
        {
            if (!Rules.Contest.Pickup || truck.Side!=1 || EvacuationTruck>=0 || truck.Stats!=Profile.Roster[(int)Role.Hauler]) return false;
            return !Headquarters.Units.Exists(other=>other!=truck && other.Stats==truck.Stats && DispatchableTruck(other,false));
        }

        public int Evacuated { get; internal set; }
        public int EvacuationRun { get; internal set; }=1;
        public int EvacuationTruck { get => Company.EvacuationTruck; private set => Company.EvacuationTruck=value; }
        public int EvacuationLoad { get; internal set; }
        public bool EvacuationDelivered { get; private set; }
        // Nobody comes out to a truck while the enemy holds the town. Contested ground is no obstacle.
        internal bool PickupDenied => Wells.Owner==Rival.Side;
        int WindowEnd => Rules.Deadline*EvacuationRun/3;
        public int EvacuationLeft => Mathf.Max(0,(WindowEnd-Ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond);

        // Groups that can still get home once that pickup has come: those yet to be fetched and one on the road from an earlier one.
        int GroupsLeft(int pickup,bool delivered) => 3-pickup+(delivered ? 0 : 1)+(EvacuationLoad>0 && EvacuationLoad<pickup ? 1 : 0);
        // Two have to get home. Without this group too few are left.
        internal bool LastPickup => !EvacuationDelivered && Evacuated+GroupsLeft(EvacuationRun+1,false)<2;

        bool AtPickup(Vector2 point,Section stranded) => stranded==null ? Wells.Contains(point) :
            Company.BesideTruck(point,stranded.Position);

        bool GuardAtPickup(Section stranded) =>
            people.Exists(p=>p.Team.Side==1 && Town.CanHold(p) && !p.TravelPending && AtPickup(p.Position,stranded));

        bool EvacuationVehicle(Section truck)
        {
            if (truck.Stats!=Profile.Roster[(int)Role.Hauler] || truck.Wiped || !truck.Leader.Mobile ||
                truck.Isolated || truck.Supply!=null || truck.Work!=null || truck.InboundOrder) return false;
            // Boarding reserves the seats before the passengers' first roll call.
            var vehicle=Groups[truck.Id];
            return !Tows.Exists(tow=>tow.Winch==vehicle) &&
                !blue.Exists(team=>team.Riding==truck || Groups[team.Id].Boarding==vehicle);
        }

        // Once aboard, a group travels with its truck across pickup windows.
        // If disabled, that truck becomes the pickup point until repaired or relieved.
        internal Ending Evacuate()
        {
            Section stranded=null;
            if (EvacuationTruck>=0)
            {
                var truck=blue[EvacuationTruck];
                if (!EvacuationVehicle(truck))
                {
                    Headquarters.LogAt(Ticks,DeskUpdate.TruckLost,$"{truck.Call} lost / group {EvacuationLoad} not delivered",true,unit:truck.Id);
                    Changed(Stake.Group,EvacuationLoad,-1,truck.Position);
                    EvacuationTruck=-1;
                    EvacuationLoad=0;
                }
                else if (Parked(truck) && DistanceSquared(truck.Position,Company.Yard)<=Company.ResupplyReach*Company.ResupplyReach)
                {
                    ++Evacuated;
                    EvacuationDelivered=EvacuationLoad==EvacuationRun;
                    foreach (var desk in desks)
                        desk.LogAt(Ticks,DeskUpdate.Delivery,$"Group {EvacuationLoad} reached {Company.Sites[0].Name} · {Evacuated} of 2 home",position:Company.Yard,
                            subject:"Group "+EvacuationLoad);
                    foreach (var force in sides)
                        Desk(force.Side).Reported?.Invoke(force.Alliance==1 ? DeskUpdate.TownTaken : DeskUpdate.TownLost,Company.Yard);
                    Changed(Stake.Group,EvacuationLoad,1,Company.Yard);
                    EvacuationTruck=-1;
                    EvacuationLoad=0;
                    if (Evacuated==2) return Ending.Held;
                }
                else if (truck.Leader.Crew.Disabled && Parked(truck) && !Tows.Exists(tow=>tow.Load==Groups[truck.Id])) stranded=truck;
            }
            if (Ticks>=Rules.Deadline) return Ending.AlderLost;
            if ((stranded!=null || EvacuationTruck<0 && !EvacuationDelivered && !PickupDenied) && GuardAtPickup(stranded))
                foreach (var truck in blue)
                {
                    if (!AtPickup(truck.Position,stranded) || truck.Leader.Crew.Disabled || !Parked(truck) ||
                        truck.AwaitingOrder(Groups[truck.Id]) || !EvacuationVehicle(truck)) continue;
                    EvacuationTruck=truck.Id;
                    if (stranded==null) EvacuationLoad=EvacuationRun;
                    Headquarters.LogAt(Ticks,DeskUpdate.Evacuate,$"{truck.Call} / group {EvacuationLoad} aboard. Return to {Company.Sites[0].Name}",true,Company.Yard,unit:truck.Id);
                    break;
                }
            bool nextWindow=Ticks>=WindowEnd;
            if (nextWindow)
            {
                if (!EvacuationDelivered && EvacuationLoad!=EvacuationRun) Changed(Stake.Group,EvacuationRun,-1,Wells.Center);
                ++EvacuationRun;
                EvacuationDelivered=false;
            }
            if (Evacuated+GroupsLeft(EvacuationRun,EvacuationDelivered)<2) return Ending.AlderLost;
            if (nextWindow) Headquarters.LogAt(Ticks,DeskUpdate.Info,$"Group {EvacuationRun} ready at {Wells.Name}"+(LastPickup ? " / Without it the battle is lost" : null),LastPickup,Wells.Center);
            return Ending.None;
        }
    }

    public sealed partial class Commander
    {
        // Reserved only during this review. The loaded truck and its condition come from Alder's desk.
        Group evacuationDriver;
        Vector2? intercept;
        bool Evacuates(Group g) => g==evacuationDriver;

        Group EvacuationDriver(CommandPost reports,int tick,Group loaded) => loaded!=null && !loaded.Disabled ? loaded :
            reports.Units.Find(g=>g.Stats==Profile.Roster[(int)Role.Hauler] && g.Ready && !g.Disabled && !g.Busy && g.Supply==null &&
                g.ReportedAt>=0 && tick-g.ReportedAt<CommandPost.Expiry && LiftOf(g)==null && !PlayerOrder(g) &&
                !reports.Units.Exists(squad=>squad.Boarding==g || squad.Riding==g));

        Vector2 YardStop(Vector2 yard,Town pickup) => Vector2.MoveTowards(yard,pickup.Center,own.ResupplyReach*.5f);

        // The first usable stopping place on the public approach. Only the driver detours around reported guns.
        Vector2 PickupStop(Town wells,Vector2 yard,Group driver=null)
        {
            for (int d=Town.SearchRadius-own.TruckReach;d>0;d-=own.TruckReach)
            {
                var at=Vector2.MoveTowards(wells.Center,yard,d);
                if (map!=null && !map.Routes.NearestReachable(driver?.Position ?? yard,at,Travel.Wheel,out at,8) ||
                    !wells.Contains(at) || driver!=null && !picture.OutOfSight(at)) continue;
                return at;
            }
            return wells.Center;
        }

        // Boarding needs one fit soldier, even when the section cannot hold a whole block.
        bool CanMeetTruck(Town wells,float driveTime)
        {
            foreach (var g in desk.Units)
                foreach (ref readonly var p in g.Reports)
                {
                    if (!Town.CanHold(g,p,now)) continue;
                    if (!p.EnRoute && wells.Contains(p.Position)) return true;
                    if (p.EnRoute && !p.HeldUp && MarchOrder(g) && wells.Contains(g.Destination) &&
                        Walk(g,p.Position,g.Destination)<=driveTime) return true;
                }
            return false;
        }

        internal bool PickupStreet(Town town,int block,Vector2 from,out Vector2 stop) =>
            map.Routes.NearestReachable(from,town.OuterPost(block),Travel.Wheel,out stop,8) && town.Contains(stop);

        // The whole pickup counts. If the junction is covered, try the shortest
        // open drive to a side street, including any detour around reported fire.
        Vector2? SideStreetPickup(Town wells,Group driver)
        {
            Vector2? next=null;
            float best=float.PositiveInfinity;
            for (int i=0;i<Town.BlockCount;i++)
            {
                if (!PickupStreet(wells,i,driver.Position,out var stop) || !picture.OutOfSight(stop) ||
                    Road(driver,stop) is not Vector2 via) continue;
                float drive=DriveTime(driver,driver.Position,via)+DriveTime(driver,via,stop);
                if (drive>=best || !CanMeetTruck(wells,drive)) continue;
                best=drive;
                next=via;
            }
            return next;
        }

        // Reserve the escort before the town planner sends it back to Wells.
        void EscortRelief()
        {
            if (evacuationDriver==null || own.EvacuationTruck<0) return;
            var truck=desk.Units[own.EvacuationTruck];
            if (!truck.Disabled || !Heard(truck)) return;
            foreach (var g in desk.Units)
            {
                if (!g.Stats.Human || !Heard(g) || g.EnRoute && FailedMove(g).HasValue) continue;
                foreach (ref readonly var p in g.Reports)
                {
                    if (!Town.CanHold(g,p,now) || p.HeldUp) continue;
                    if (g.EnRoute || g.Pending)
                    {
                        if (!MarchOrder(g) || !own.BesideTruck(g.Destination,truck.Position)) continue;
                    }
                    else if (!own.BesideTruck(p.Position,truck.Position)) continue;
                    available.Remove(g);
                    return;
                }
            }
            Vector2 stop=default;
            var escort=Nearest(available,truck.Position,g=>
            {
                if (g.PinnedDown || OnDuty(g) || Engaged(g) || Riding(g) || NeedsRest(g) || g.Entry.Active ||
                    !CanTask(g,Skirmish.CommandInterval,true) || !ParkBeside(g,truck.Position,out var at)) return false;
                foreach (ref readonly var p in g.Reports)
                    if (Town.CanHold(g,p,now)) { stop=at; return true; }
                return false;
            });
            if (escort!=null && Task(escort,new Direction(escort.Id,stop,"Guard "+truck.Call),Skirmish.CommandInterval,true))
                available.Remove(escort);
        }

        internal void ThinkHoldout(CommandPost reports,int tick,Town wells,int loaded,bool periodic,bool delivered)
        {
            var aboard=loaded>=0 ? reports.Units[loaded] : null;
            var driver=evacuationDriver=own.Side==1 ? EvacuationDriver(reports,tick,aboard) : null;
            // Delivery is announced to both desks. The other side never receives the carrier's identity.
            if (own.Side!=1 && !delivered) intercept=PickupStop(wells,OpponentYard);
            Think(reports,tick,periodic,crossing:own.Side==1 ? null : towns);
            intercept=null;
            evacuationDriver=null;
            if (current<0 && views[0].Posts>0) current=Open(Approach.Contest,wells.Center,home);
            if (driver==null || delivered || !driver.AllowsDispatch || PlayerOrder(driver) ||
                driver.ReportedAt<0 || now-driver.ReportedAt>=CommandPost.Expiry || PullBack(driver)) return;

            // Nobody boards while they hold the town, so a driver on his way or waiting there clears out until it is free.
            bool returning=driver==aboard, denied=aboard==null && picture.Theirs(wells.Owner);
            if (denied && !wells.Contains(driver.EnRoute ? driver.Destination : driver.Position)) return;
            Vector2 goal;
            if (returning || denied) goal=YardStop(home,wells);
            else if (aboard!=null)
            {
                if (now-aboard.ReportedAt>=CommandPost.Expiry || !ParkBeside(driver,aboard.Position,out goal)) return;
            }
            else
            {
                if (wells.Contains(driver.Position) && !driver.EnRoute) return;
                goal=PickupStop(wells,home,driver);
                if (!CanMeetTruck(wells,DriveTime(driver,driver.Position,goal))) return;
            }
            var road=Road(driver,goal);
            if (!road.HasValue && aboard==null && !denied) road=SideStreetPickup(wells,driver);
            if (road is Vector2 way)
                Task(driver,new Direction(driver.Id,way,returning ? "Evacuate to HQ" : denied ? "Return to HQ" :
                    aboard!=null ? "Relieve "+aboard.Call : NamedTask("Collect at ",wells.Name)),100,true);
        }
    }
}
