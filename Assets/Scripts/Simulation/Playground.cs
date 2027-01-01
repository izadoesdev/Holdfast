using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum BattleStart { Standard, Storm, Helicopters, Artillery, LastStand }

    public sealed partial class Skirmish
    {
        // Nobody wins here and nothing costs anything. The player puts down units of any army for both sides, whenever they like.
        internal sealed class Playground : Contest
        {
            // The largest stock a battle can be set up with. Whatever somebody builds in between comes out of it.
            const int Stock=10000;

            internal override string Title => "Playground";
            internal override bool Sandbox => true;
            internal override int OpeningSquads(in MatchRules rules,int side) => 0;
            internal override int TownCount(int inLand) => 0;
            internal override void Deploy(Skirmish game,Force f,int lines) => Fill(f);

            // The computer leads what it was given. It never orders more.
            internal override void Plan(Skirmish game,Commander planner,Force force,CommandPost desk,bool periodic)
            {
                base.Plan(game,planner,force,desk,periodic);
                planner.Orders.RemoveAll(static order=>order.Kind is Directive.Recruit or Directive.ExpandFleet or Directive.CallAir);
            }

            internal override string Objective(in MatchRules rules,int side,Vale layout) => "Put anybody anywhere, then press Go.";
            internal override string Detail(in MatchRules rules,int side,Vale layout) =>
                "Any army on either side, for free. Pause to add, move or remove units. Reset brings back your first setup.";
            internal override string FirstOrder(int side,Vale layout) => "Pick a flag and a unit, then click the ground.";
            internal override string Tip(int side) => "The computer leads the enemy units you put down.";

            internal override Ending Settle(Skirmish game)
            {
                foreach (var f in game.sides) Fill(f);
                return Ending.None;
            }

            static void Fill(Force f)
            {
                f.Supplies=Math.Max(f.Supplies,Stock);
                f.Personnel=Math.Max(f.Personnel,f.Beds);
            }

            internal override string ScoreName => "Units left";
            internal override int? Score(Skirmish game,int side) => game.Of(side).Count;
            internal override (string,string) Story(Skirmish game,BattleReport report,Func<int,string> who,Func<int,string> at) => default;
        }

        // What StartArmies was last given. A continued battle gets it back from its replay, for Restart.
        internal BattleStart Started { get; private set; }

        // A solo opening is recorded before the first step, so a film or a reset gets the same units.
        internal void StartArmies(BattleStart start)
        {
            Started=start;
            if (start==BattleStart.Storm) SetWeather();
            foreach (var f in sides)
            {
                if (start==BattleStart.Helicopters) Deploy(f,Role.Apache);
                else if (start==BattleStart.Artillery)
                {
                    var battery=Array.Find(Profile.Batteries,p=>p.Serves(f.Faction));
                    Deploy(f,battery.Family);
                    Deploy(f,battery.Family);
                }
                else if (start==BattleStart.LastStand)
                {
                    if (Rules.Contest.Sandbox) Deploy(f,Role.Line);
                    f.Supplies=f.Personnel=0;
                }
            }
        }

        internal const string NoRoom="No room here. Pick open ground";

        // Where a unit set down by hand can stand: the chosen spot, or the nearest clear one around it.
        internal bool StandingRoom(int side,Profile unit,Faction army,Vector2 at,out Vector2 spot)
        {
            var facing=Front(Of(side));
            // Two hundred places in a sunflower, one for every pi square metres, reach fourteen metres out. That is one lane and its pavements.
            const int places=200;
            var half=unit.Human ? Vector2.zero : Routes.WreckSize(unit,unit.VehicleFor(army));
            float room=Mathf.Max(1,half.magnitude);
            for (int i=0;i<places;i++)
            {
                float angle=i*2.39996f;
                spot=at+new Vector2(BattleMath.Cos(angle),BattleMath.Sin(angle))*Mathf.Sqrt(i);
                if (!Map.Routes.Free(spot,unit.Travel)) continue;
                if (!unit.Human && (Map.Routes.Hits(spot,facing,half) || HullBlocked(half,spot,spot,facing))) continue;
                bool taken=false;
                foreach (var p in people)
                    if (p.Mobile && p.Grounded && DistanceSquared(p.Position,spot)<room*room) { taken=true; break; }
                if (!taken) return true;
            }
            spot=at;
            return false;
        }

        internal string Place(int side,Faction army,Profile unit,Vector2 at)
        {
            var f=Of(side);
            if (!StandingRoom(side,unit,army,at,out var spot)) return NoRoom;
            Add(side,unit,NextCall(f,unit.Family,unit,army),spot,yardFront:Front(f),equipment:army);
            return null;
        }

        // Put the new formation down first. A rejected spot must leave the original intact.
        internal string Restage(Section unit,Vector2 at)
        {
            if (unit.Safe || unit.Wiped || unit.Stats.Attached || unit.Riding!=null) return BattleOrder.Stale;
            if (Teams(unit.Side).Exists(rider=>rider.Riding==unit)) return "Unload the passengers first";
            return Place(unit.Side,unit.Equipment,unit.Stats,at) ?? TakeAway(unit);
        }

        // Taken off the field as if they had never been there. Whoever rides in it goes along.
        internal string TakeAway(Section unit)
        {
            if (unit.Safe || unit.Wiped) return BattleOrder.Stale;
            foreach (var rider in Teams(unit.Side))
                if (rider.Riding==unit && !rider.Safe && !rider.Wiped) TakeAway(rider);
            LeaveField(unit);
            Desk(unit.Side).Receive(new RollCall(unit,Ticks,false),Ticks);
            var gone=new List<int>();
            foreach (var p in unit.People) gone.Add(p.Key);
            foreach (var f in sides)
            {
                if (!Hostile(f.Side,unit.Side)) continue;
                Desk(f.Side).Discount(gone,Ticks);
                CeaseFire(f.Side);
            }
            return null;
        }

        // Whoever stands closest to this point, of any army.
        internal Section StandingAt(Vector2 at,float reach)
        {
            Section found=null;
            float best=reach;
            foreach (var p in people)
            {
                if (p.Team.Safe || p.Team.Wiped || p.Aboard || p.Health==Condition.Dead) continue;
                float gap=Vector2.Distance(p.Position,at)-(p.Team.Stats.Human ? 0 : Routes.WreckSize(p.Team).x);
                if (gap<best) (best,found)=(gap,p.Team);
            }
            return found;
        }
    }
}
