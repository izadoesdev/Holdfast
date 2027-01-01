using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal static class CheckStage
    {
        // Until a drone that starts now is up there and looks round, with a second to spare.
        internal static readonly int DroneUp=Mathf.CeilToInt((VehicleLibrary.DroneClimbSeconds+1)*Production.TicksPerSecond);

#if UNITY_EDITOR
        // What he serves his weapon with: a launcher's gunner his missiles, everybody else his rounds.
        internal static ref int Rounds(this Person p)
        {
            if (p.Member.CarriesLauncher) return ref p.BlastAmmo;
            return ref p.Ammo;
        }

        // Plan on the initial survey. Live obstacles still need to be reported.
        internal static Commander Planner(this Battlefield field,Force own,IReadOnlyList<Structure> buildings=null,
            int seed=0,IReadOnlyList<Town> towns=null) => new(own,field.Survey(),buildings,seed,towns);

        internal static List<Vector2> FootRoute(Battlefield field,Vector2 from,Vector2 to,KnownFire fire=null)
        {
            var route=new List<Vector2>();
            bool? found=null;
            for (int tick=1;tick<1000 && !found.HasValue;tick++)
            {
                field.Routes.NewTick(tick);
                found=field.Routes.PlanFoot(from,to,route,queued:true,resume:tick>1,fire:fire);
            }
            Require(found==true,$"No foot route from {from} to {to}");
            return route;
        }

        // Play out the march between desk reviews, including any approach through cover.
        internal static bool ReachesFlag(Commander ai,CommandPost desk,Battlefield field,Section team,Town flag,int tick)
        {
            var g=desk.Units[team.Id];
            int Ticks(float way) => Mathf.CeilToInt(Laws.MarchTime(g.Stats.Speed,way)*Production.TicksPerSecond);
            int limit=tick+Ticks(Vector2.Distance(g.Position,flag.Center)+2*Town.SearchRadius);
            while (tick<limit)
            {
                var order=ai.Orders.Find(d=>d.Group==g.Id && d.Kind==Directive.Move);
                if (order.Reason==null) return false;
                var route=FootRoute(field,g.Position,order.Point);
                int elapsed=Ticks(field.Routes.Ride(g.Position,route,0,null));
                if (elapsed<=0 || tick+elapsed>limit) return false;
                g.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=tick },order.Point);
                ++g.Issued;
                tick+=elapsed;
                ReportAt(desk,team,order.Point,tick);
                if (flag.Contains(g.Position)) return true;
                ai.ReviewWithFreshReports(desk,tick,false);
            }
            return false;
        }

        // Run only the staged orders. The commander's regular review would replace them, and nobody rides out before them.
        internal static Skirmish Encounter(this Vale field,bool versus=false)
        {
            var game=versus ? field.Duel() : new Skirmish(field,InTheYard());
            game.StageEncounter(0);
            return game;
        }
#endif

        internal static void ReportNow(this CommandPost desk,int tick,Section team) =>
            desk.Receive(new RollCall(team,tick),tick);

        internal static void ReportNow(this CommandPost desk,int tick,params Section[] teams)
        {
            foreach (var team in teams) desk.ReportNow(tick,team);
        }

        internal static void SampleFor(this Town town,List<Person> people,int seconds)
        {
            for (int i=0;i<seconds;i++) town.Sample(people);
        }

        internal static void ReviewWithFreshReports(this Commander ai,CommandPost desk,int tick,bool planEconomy)
        {
            foreach (var group in desk.Units) group.ReportedAt=tick;
            ai.Think(desk,tick,planEconomy);
        }

        internal static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal static void AdvanceTicks(this Skirmish game,int ticks,System.Action each=null)
        {
            for (int i=0;i<ticks;i++)
            {
                game.Tick();
                each?.Invoke();
            }
        }

        // Whether it came true within so many ticks.
        internal static bool AdvanceUntil(this Skirmish game,int ticks,Func<bool> done,System.Action each=null)
        {
            for (int i=0;i<ticks;i++)
            {
                if (done()) return true;
                game.Tick();
                each?.Invoke();
            }
            return done();
        }

        internal static void AdvanceSeconds(this Skirmish game,int seconds) =>
            game.AdvanceTicks(seconds*Production.TicksPerSecond);

        internal static void AdvanceWhileOpen(Skirmish game,int seconds)
        {
            for (int i=0;i<seconds*Production.TicksPerSecond && game.Winner==0;i++) game.Tick();
        }

        // Leave grenades and secondary stations alone. Silence also stops the other stations.
        internal static void HoldShots(this Person p) => p.NextRound=int.MaxValue;

        internal static void HoldShots(this IEnumerable<Person> people,Person except=null)
        {
            foreach (var p in people) if (p!=except) p.HoldShots();
        }

        // Later than any battle lasts, with room above it: whoever holds a launcher counts his wait up while he settles,
        // and one more than the largest number is the smallest, so he would fire at once.
        internal const int Never=int.MaxValue/2;

        // A passive target. A vehicle's machine guns and missiles keep their
        // own clocks, so holding only the main gun leaves them firing. Nor does
        // it put up smoke against whoever takes aim at it.
        internal static void Silence(Person p,bool main=true)
        {
            if (main) p.NextRound=Never;
            for (int i=0;i<p.Stations?.Length;i++) p.Stations[i].Ready=Never;
            if (p.Team.Vehicle is { SmokeBanks:>0 } hull) p.Crew.SmokeSpent=hull.SmokeBanks;
        }

        internal static Section Register(CommandPost desk,Battlefield field,Role role,Vector2 at,int tick,
            Condition condition=Condition.Fit,int reserve=-1)
        {
            int id=desk.Units.Count;
            var team=new Section(id,-1,role,"Test "+id,at,-1,field,id*100);
            if (reserve>=0) team.Reserve=reserve;
            team.People[0].Health=condition;
            team.LocalReports[0]=new PersonReport(team.People[0],tick);
            desk.Register(team);
            desk.ReportNow(tick,team);
            return team;
        }

        internal static void ReportAt(CommandPost desk,Section team,Vector2 at,int tick)
        {
            foreach (var member in team.People)
            {
                member.Position=at+Vector2.one*(member.Slot*.3f);
                team.LocalReports[member.Slot]=new PersonReport(member,tick);
            }
            var g=desk.Units[team.Id];
            team.LastOrder=team.LastReceived=g.Issued;
            team.Accepted=g.Details;
            team.Destination=at;
            desk.ReportNow(tick,team);
        }

        internal static Section Station(CommandPost desk,Battlefield field,Role role,Vector2 at,int tick,int reserve=-1)
        {
            var team=Register(desk,field,role,at,tick-1,reserve:reserve);
            ReportAt(desk,team,at,tick);
            return team;
        }

        internal static bool Wait(this Skirmish game,Func<bool> done,int seconds) =>
            game.AdvanceUntil(seconds*Production.TicksPerSecond,done);

        // The guided opening: nobody rides out at once, both squads and an idle truck stand in the yard.
        internal static MatchRules InTheYard(int supplies=100,Faction alder=Faction.Union) =>
            new(BattleMode.Conquest,supplies:supplies,rival:Difficulty.Easy,alderFaction:alder,guided:true);

        // Two players and no computer commander.
        internal static Skirmish Duel(this Vale land,Faction alder=Faction.Union,Faction? thorn=null,int seed=0) =>
            new(land,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:alder,thornFaction:thorn),seed);

        // A section together with what its headquarters knows about it.
        internal static (Section team,Group group) Stage(this Skirmish game,int side,Role role,Vector2 at,string call=null)
        {
            var team=game.StageCheck(side,role,at,call);
            return (team,game.Desk(side).Units[team.Id]);
        }

        // Somebody who is there and never fires.
        internal static Section StageQuiet(this Skirmish game,int side,Role role,Vector2 at)
        {
            var team=game.StageCheck(side,role,at);
            team.DirectFire(game.Ticks,hold:true);
            return team;
        }

        // Standing there, with no way behind him and none ahead.
        internal static void Put(this Person p,Vector2 at) => p.Position=p.Previous=p.Goal=at;

        // A house that can be entered, shot at and seen from now on.
        internal static Structure Raise(this Battlefield map,Vector2 at,Vector2 yard,float yaw=0)
        {
            var house=new Structure(map.Structures.Count,"Farm","House",at,yaw,4,map.Routes,yard);
            map.Structures.Add(house);
            map.Silhouette(house);
            return house;
        }
    }
}
