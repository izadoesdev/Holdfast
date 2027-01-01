using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class LastOutChecks
    {
        static Vector2 Field(Skirmish game,int side) =>
            Vector2.MoveTowards(game.Of(side).Yard,game.Map.Size.Center,180);

        static Person Down(Skirmish game,int side,bool helicopter=false,float height=1)
        {
            var hull=game.StageCheck(side,helicopter ? Role.BlackHawk : Role.IFV,Field(game,side)).Leader;
            hull.Experience=ServiceRecord.VeteranXP;
            for (int i=1;i<hull.Team.CrewSize;i++) hull.WoundCrew(i,game.Ticks,default);
            if (helicopter) hull.Flight.SetLevel(height,0);
            hull.Wound(false,game.Ticks,hull.Team.Durability);
            return hull;
        }

        static Section Survivor(Skirmish game,Person hull)
        {
            var crew=game.Teams(hull.Team.Side).Single(t=>t.Leader.LeftHull==hull);
            Require(crew.Leader.Mobile && crew.Leader.CrewSeat==0 && crew.Leader.Experience==hull.Experience &&
                !crew.Leader.TravelPending && (crew.Position-hull.Position).magnitude<Skirmish.WitnessReach,
                $"survivor at {crew.Position} left hull at {hull.Position}, goal {crew.Leader.Goal}");
            Require(game.Desk(crew.Side).Log.Count(d=>d.Unit==crew.Id && d.Text.Contains(LastOut.Call))==1,"missing or repeated call");
            return crew;
        }

        static void Race()
        {
            var a=CheckTerrain.Flat().Duel();
            var b=CheckTerrain.Flat().Duel();
            b.Viewer=-1;
            var pilot=Down(a,1,true);
            var driver=Down(a,-1);
            Down(b,1,true);
            Down(b,-1);
            void Same()
            {
                Require(a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),"crew diverged at "+a.Ticks);
            }
            void Step() { b.Tick(); Same(); }
            void Send(BattleOrder order)
            {
                var copy=LanStateChecks.Transfer(a,b,order);
                Require(order.Apply(a).Ok && copy.Apply(b).Ok,"crew order rejected");
                Same();
            }
            a.AdvanceTicks(8*Production.TicksPerSecond,Step);
            var ours=Survivor(a,pilot);
            var theirs=Survivor(a,driver);
            int staff=a.Company.Personnel;
            foreach (var crew in new[]{ours,theirs})
            {
                var at=crew.Position+Vector2.up*40;
                var squad=a.StageCheck(1,Role.Line,at);
                b.StageCheck(1,Role.Line,at);
                Send(new BattleOrder(Request.Move,a.Groups[squad.Id]){Point=crew.Position});
            }
            Require(a.AdvanceUntil(150*Production.TicksPerSecond,()=>ours.Safe && theirs.Safe && a.Desk(1).Surrendered(theirs.Leader.Key),Step),
                $"crew home {ours.Safe} at {ours.Position}, captured {theirs.Surrendered} at {theirs.Position}");
            a.AdvanceTicks(3*Production.TicksPerSecond,Step);
            Require(!ours.Surrendered && theirs.Surrendered && a.Company.Personnel>=staff+1 &&
                a.Company.ReturnedCrew.Single()==ours.Leader && !a.Rival.ReturnedCrew.Contains(theirs.Leader) &&
                a.Groups[ours.Id].Service[0].Latest.What==Milestone.Home,"lost veteran or counted prisoner as a recruit");
            Require(a.Enqueue(Role.Line)==null && b.Enqueue(Role.Line)==null,"recruitment refused");
            Require(a.AdvanceUntil(120*Production.TicksPerSecond,()=>a.Company.ReturnedCrew.Count==0,Step) &&
                a.Teams(1)[^1].Leader.Name==ours.Leader.Name && a.Teams(1)[^1].Leader.Experience==pilot.Experience,"rank lost at muster");
        }

        static void Pickup(Role role)
        {
            var game=CheckTerrain.Flat().Duel();
            var hull=Down(game,1);
            game.AdvanceSeconds(8);
            var man=Survivor(game,hull);
            var (vehicle,unit)=game.Stage(1,role,man.Position+Vector2.up*24);
            var board=new BattleOrder(Request.Board,game.Groups[man.Id]){Target=unit};
            Require(LanStateChecks.Transfer(game,game,board).Apply(game).Ok && game.Wait(()=>man.Riding==vehicle,100),
                $"{role} pickup failed at {man.Position}, {man.Response}, {vehicle.Response}");
            var home=game.Company.Yard;
            var move=unit.Stats.Helicopter ? BattleOrder.Fly(game.ChooseFlight(unit,home,act:FlightAct.Land)) :
                new BattleOrder(Request.Move,unit){Point=home};
            Require(LanStateChecks.Transfer(game,game,move).Apply(game).Ok && game.Wait(()=>man.Safe,120) &&
                !vehicle.Leader.Airborne && !man.Leader.Aboard && game.Company.ReturnedCrew.Single()==man.Leader,
                $"{role} never returned the crew, {vehicle.Position} for {home}, {vehicle.Response}");
        }

        static void Initiative(bool rescue,bool danger=false)
        {
            var game=CheckTerrain.Flat().Duel();
            var hull=Down(game,rescue ? 1 : -1);
            game.AdvanceSeconds(8);
            var crew=Survivor(game,hull);
            var desk=game.Desk(1);
            var squad=game.StageCheck(1,Role.Line,crew.Position+Vector2.up*48);
            // Alone he walks home by himself. The one to be taken has been told to stay.
            if (!rescue) Require(game.HoldOrder(game.Desk(-1).Units[crew.Id])==null,"no Hold for the crew");
            var ai=game.Map.Planner(game.Company);
            if (!rescue)
            {
                ai.Think(desk,game.Ticks,false);
                Require(!ai.Orders.Exists(d=>d.Reason==LastOut.Capture),"captured a hidden crew");
                Require(game.Wait(()=>desk.Contacts.ContainsKey(crew.Leader.Key),12),"no sighting");
                ai=game.Map.Planner(game.Company);
            }
            if (danger)
            {
                desk.Receive(new Sighting(501,game.Ticks,"Tank",crew.Position+Vector2.right*30,Vector2.left,Role.Tank),game.Ticks);
                ai.Think(desk,game.Ticks,false);
                Require(!ai.Orders.Exists(d=>d.Reason==LastOut.Rescue || d.Reason==LastOut.Capture),"dispatched under reported guns");
                return;
            }
            ai.Think(desk,game.Ticks,false);
            Require(ai.Orders.Count(d=>d.Group==squad.Id)==1 &&
                ai.Orders.Exists(d=>d.Group==squad.Id && d.Reason==(rescue ? LastOut.Rescue : LastOut.Capture)),
                $"no dispatch for {crew.Call}: "+string.Join(", ",ai.Orders.Select(d=>d.Group+" "+d.Reason)));
            game.EnableDuel();
            Require(game.Wait(()=>crew.Safe,150) && crew.Surrendered!=rescue &&
                (rescue ? game.Company.ReturnedCrew.Contains(crew.Leader) || game.Groups[crew.Id].Safe : game.Wait(()=>desk.Surrendered(crew.Leader.Key),10)),
                $"computer never completed {squad.Response} at {squad.Position} for {crew.Call} at {crew.Position}");
        }

        static void Interception()
        {
            foreach (bool close in new[]{true,false})
            {
                var game=CheckTerrain.Flat().Duel();
                var hull=Down(game,-1);
                var distance=Skirmish.RadioReach+(close ? -10 : 10);
                var squad=game.StageCheck(1,Role.Line,hull.Position+Vector2.up*distance);
                foreach (var p in squad.People) p.NextCheck=int.MaxValue;
                game.AdvanceSeconds(10);
                Require(game.Desk(1).Log.Exists(d=>d.Text.Contains(LastOut.Heard))==close,$"radio reach ignored at {distance}, {squad.Position} vs {hull.Position}: "+string.Join(", ",game.Desk(1).Log.Select(d=>d.Text)));
                Require(!game.Teams(-1).Single(s=>s.Leader.LeftHull==hull).Safe,"a call took a prisoner");
            }
        }

        // A lost truck whose second man can't get out by himself.
        static Person HurtInCab(Skirmish game,int side)
        {
            var hull=game.StageCheck(side,Role.Hauler,Field(game,side)).Leader;
            hull.WoundCrew(1,game.Ticks,default);
            return hull;
        }

        static Person Crew(Skirmish game,Person hull,int seat) =>
            game.Teams(hull.Team.Side).Select(t=>t.Leader).SingleOrDefault(p=>p.LeftHull==hull && p.CrewSeat==seat);

        // Whatever he is doing with his mate, he lets go when the order arrives, and does what it says. `after` counts from the
        // moment he takes hold; below zero he is still in the cab.
        static void OrderFirst(Request kind,float after)
        {
            var game=CheckTerrain.Flat().Duel();
            var hull=HurtInCab(game,1);
            hull.Wound(false,game.Ticks,hull.Team.Durability);
            Require(game.Wait(()=>Crew(game,hull,0)!=null,3),"nobody got out");
            var driver=Crew(game,hull,0);
            if (after>=0)
            {
                Require(game.Wait(()=>driver.Passenger!=null,8),"nobody took hold");
                game.AdvanceTicks(Mathf.RoundToInt(after*Production.TicksPerSecond));
            }
            var team=driver.Team;
            var goal=hull.Position+hull.Facing*50;
            var order=new BattleOrder(kind,game.Groups[team.Id]);
            if (kind==Request.Move) order.Point=goal;
            int before=team.LastOrder;
            Require(order.Apply(game).Ok && game.Wait(()=>team.LastOrder>before && !driver.Aboard,12),$"{kind} after {after} s never arrived");
            game.AdvanceTicks(2);
            var at=driver.Position;
            string Now() => $"{kind} after {after} s: {driver.Duty} at {driver.Position}, was at {at}, goal {driver.Goal}, mate at {Crew(game,hull,1)?.Position}, {team.Response}";
            // On Hold he may see to a mate within reach, without a step.
            for (int i=0;i<(kind==Request.Hold ? 15 : 40)*Production.TicksPerSecond && (kind==Request.Hold || (driver.Position-goal).magnitude>2);i++)
            {
                Require(!driver.Rescues && driver.Duty!=Duty.Carrying && (kind==Request.Hold || driver.Duty!=Duty.Assisting),"still at his mate, "+Now());
                game.Tick();
            }
            Require(kind==Request.Hold ? (driver.Position-at).magnitude<1 : (driver.Position-goal).magnitude<=2,"order not carried out, "+Now());
        }

        // Nobody stays at a cab that burns or is shot at, and he runs before he has hold of him.
        static void LeftInTheCab(bool fire)
        {
            var game=CheckTerrain.Flat().Duel();
            var hull=HurtInCab(game,1);
            hull.Wound(false,game.Ticks,hull.Team.Durability);
            hull.ImpactWeapon=Weapon.Autocannon;
            game.AdvanceSeconds(1);
            Require(hull.Rescuer!=null,"nobody meant to get him out");
            var driver=hull.Rescuer;
            // The next round sets it alight while he climbs out.
            if (!fire) hull.ImpactWeapon=Weapon.Launcher;
            Require(game.Wait(()=>!driver.Aboard,8),"nobody got out");
            var foot=driver.Position;
            for (int i=0;i<8*Production.TicksPerSecond;i++)
            {
                if (fire && i>=5 && i<60) driver.Suppress(hull.Position+hull.Facing*90,.3f,game.Ticks);
                game.Tick();
                Require(i<6 || driver.Duty!=Duty.Carrying,$"{(fire ? "under fire" : "in the flames")} he went on");
            }
            Require((fire || Crew(game,hull,1)==null) && hull.Rescuer==null && (driver.Position-foot).magnitude>2,
                $"{(fire ? "under fire" : "in the flames")}: {driver.Duty} {(driver.Position-foot).magnitude} m from the door");
            // Nobody to hide from and nothing to hide behind: he still gets well clear of the fire.
            if (!fire) Require(game.Wait(()=>(driver.Position-hull.Position).magnitude>10,30),
                $"stopped {(driver.Position-hull.Position).magnitude} m from the burning hull, {driver.Duty}");
        }

        // Sent away from his mate he comes back to him by himself, but not before a gun he knows of.
        static void ComesBack(bool gun)
        {
            var game=CheckTerrain.Flat().Duel();
            var hull=HurtInCab(game,1);
            hull.Wound(false,game.Ticks,hull.Team.Durability);
            Require(game.Wait(()=>hull.Rescuer?.Passenger!=null,10),"nobody took hold");
            var driver=hull.Rescuer;
            var goal=hull.Position-hull.Facing*20;
            Require(new BattleOrder(Request.Move,game.Groups[driver.Team.Id]){Point=goal}.Apply(game).Ok &&
                game.Wait(()=>(driver.Position-goal).magnitude<1,40),$"never got there, {driver.Duty} at {driver.Position}");
            var tank=Crew(game,hull,1).Position+Vector2.Perpendicular(hull.Facing)*(Vector2.Dot(Crew(game,hull,1).Position-hull.Position,
                Vector2.Perpendicular(hull.Facing))<0 ? -90 : 90);
            bool back=game.AdvanceUntil(10*Production.TicksPerSecond,()=>driver.Duty==Duty.Assisting,() =>
            {
                if (gun && game.Ticks%20==0) game.Desk(1).Receive(new Sighting(501,game.Ticks,"Tank",tank,(hull.Position-tank).normalized,Role.Tank),game.Ticks);
            });
            Require(back!=gun,gun ? "back to his mate in front of a gun" : $"left his mate lying, {driver.Duty} at {driver.Position}");
        }

        // Far from home with nobody by, he sets out once it has been quiet, unless a weapon he knows of commands the way.
        static void WalksHome(bool gun)
        {
            var game=CheckTerrain.Flat().Duel();
            var hull=Down(game,1);
            game.AdvanceSeconds(8);
            var crew=Survivor(game,hull);
            var home=game.Company.Sites[0].Position;
            var tank=Vector2.MoveTowards(crew.Position,home,90)+Vector2.Perpendicular((home-crew.Position).normalized)*40;
            float far=(home-crew.Position).magnitude;
            game.AdvanceUntil(40*Production.TicksPerSecond,()=>false,()=>
            {
                if (gun && game.Ticks%20==0) game.Desk(1).Receive(new Sighting(501,game.Ticks,"Tank",tank,(crew.Position-tank).normalized,Role.Tank),game.Ticks);
            });
            float walked=far-(home-crew.Position).magnitude;
            Require(gun ? walked<5 : walked>15,(gun ? "set out in front of a gun" : "stood in the quiet")+$", {walked:F0} m nearer home");
        }

        // The driver of a truck that doesn't burn gets his mate out, drags him off and sees to him. Out of the flames nobody is pulled.
        static void FromTheCab(int side,bool burns)
        {
            var a=CheckTerrain.Flat().Duel();
            var b=CheckTerrain.Flat().Duel();
            b.Viewer=-1;
            Person Lose(Skirmish game)
            {
                var hull=HurtInCab(game,side);
                hull.Wound(false,game.Ticks,hull.Team.Durability);
                hull.ImpactWeapon=burns ? Weapon.Launcher : Weapon.Autocannon;
                return hull;
            }
            var wreck=Lose(a);
            Lose(b);
            Person Crew(int seat) => LastOutChecks.Crew(a,wreck,seat);
            var last=default(Vector2);
            float step=0;
            void Same()
            {
                b.Tick();
                Require(a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),"rescue diverged at "+a.Ticks);
                if (Crew(1) is not { Mobile:false } mate) return;
                if (last!=default) step=Mathf.Max(step,(mate.Position-last).magnitude);
                last=mate.Position;
            }
            bool brought=a.AdvanceUntil(12*Production.TicksPerSecond,()=>Crew(1)!=null,Same);
            Require(brought!=burns,$"mate {(burns ? "pulled out of the flames" : "left in the cab")}, driver at {Crew(0)?.Position}");
            if (burns) return;
            var (driver,man)=(Crew(0),Crew(1));
            Require(man.Health==Condition.Unable && driver.Passenger==man && driver.Dragging,$"{man.Health}, {driver.Duty}");
            Require(a.AdvanceUntil(120*Production.TicksPerSecond,()=>man.Health!=Condition.Unable,Same) && man.Health==Condition.Injured,
                $"{man.Health} at {man.Position}, driver {driver.Health} {driver.Duty} at {driver.Position}");
            Require(wreck.Rescuer==null && step<=5*Skirmish.Step && (man.Position-wreck.Position).magnitude>4,
                $"{step/Skirmish.Step} m/s, {(man.Position-wreck.Position).magnitude} m from the wreck");
            a.AdvanceTicks(20*Production.TicksPerSecond,Same);
            Require((man.Position-wreck.Position).magnitude>4 && (driver.Position-wreck.Position).magnitude>4,"back to the wreck");
        }

        internal static string Run()
        {
            FromTheCab(1,false);
            FromTheCab(-1,false);
            FromTheCab(1,true);
            foreach (float after in new[]{-1,.2f,1.2f,3})
            {
                OrderFirst(Request.Move,after);
                OrderFirst(Request.Hold,after);
            }
            LeftInTheCab(fire:true);
            LeftInTheCab(fire:false);
            ComesBack(gun:false);
            ComesBack(gun:true);
            WalksHome(gun:false);
            WalksHome(gun:true);
            Interception();
            Race();
            Pickup(Role.Hauler);
            Pickup(Role.BlackHawk);
            Initiative(true);
            Initiative(false);
            Initiative(true,danger:true);
            Initiative(false,danger:true);
            var game=CheckTerrain.Flat().Duel();
            var wreck=Down(game,1,true,Laws.LowHeight);
            game.AdvanceSeconds(15);
            Require(wreck.Health==Condition.Dead && !game.Teams(1).Exists(t=>t.Leader.LeftHull==wreck),"fatal impact yielded survivors");
            return "wreck calls, a mate pulled from the cab, never against an order, under fire or in flames, squad, truck and helicopter rescue, veteran muster, prisoner, both dispatches and exact LAN";
        }
    }
}
