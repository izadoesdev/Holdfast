using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // One side opens a route through the towns and holds an exit of the last one, the other keeps it shut.
        internal sealed class Breakthrough : Contest
        {
            internal override string Title => "Breakthrough";
            internal override bool Timed => true;
            internal override int OpeningSquads(in MatchRules rules,int side) => rules.Share(side,side==1 ? 3 : 2);
            internal override int FirstTown => 1;
            internal override bool EndsAtGate => true;

            internal override string Objective(in MatchRules rules,int side,Vale layout) =>
                side==1 ? $"Keep a route open and hold one exit at {layout.towns[4].name}." :
                    $"Guard both exits at {layout.towns[4].name} or cut all routes.";
            internal override string Detail(in MatchRules rules,int side,Vale layout) =>
                (side==1 ? "Hold a block in " : "Close the road through ")+layout.Land.Route+".";
            internal override string FirstOrder(int side,Vale layout) =>
                side==1 ? $"Leave a squad on your route to {layout.towns[4].name}." :
                    $"Defend both exits at {layout.towns[4].name}.";
            internal override string Tip(int side) =>
                side==1 ? $"Keep two healthy soldiers on the exit for {TimeLabel.Seconds(Town.Seconds)}." : "Put soldiers on an exit and the enemy can't take it.";

            internal override void Deploy(Skirmish game,Force f,int lines)
            {
                bool attacks=f==game.Company;
                var muster=attacks ? game.towns[1].Center+new Vector2(-72,-32) : game.EastGate.Center+new Vector2(60,68);
                // The gate patrol has its own launcher. The reserve starts with the truck.
                game.Deploy(f,Role.Line,muster);
                if (lines>1) game.Deploy(f,Role.Line,attacks ? muster : null);
                game.Deploy(f,Role.Hauler,attacks ? muster : null);
                if (lines>2) game.Deploy(f,Role.Line,muster);
                if (!attacks && lines>1) game.Deploy(f,Role.AntiArmor,muster);
                game.Deploy(f,Role.Mole);
            }

            internal override void Plan(Skirmish game,Commander planner,Force force,CommandPost desk,bool periodic) =>
                planner.Think(desk,game.Ticks,periodic,crossing:game.towns);

            internal override Ending Settle(Skirmish game) => game.CountExits();

            internal override string ScoreName => "Exit held";
            internal override int? Score(Skirmish game,int side) => side<0 ? null : game.EastGate.ExitHeld(side) ? 1 : 0;
            internal override string ScoreWord(int score) => score==1 ? "Yes" : "No";
            internal override int DecidedAt(Skirmish game) => game.Map.Layout.towns.Length-1;
            // The attackers are through once they hold an exit and a route is open, whichever came last.
            internal override bool Decided(Skirmish game,in Change change) =>
                game.Winner==1 && change.Owner==1 && change.Tick==game.Ticks;

            internal override (string,string) Story(Skirmish game,BattleReport report,Func<int,string> who,Func<int,string> at)
            {
                string gate=game.EastGate.Name,route=game.towns.FirstOrDefault(town=>!town.Gate && town.RouteHeld)?.Name;
                if (game.Winner!=1) return ("Time ran out.",route==null ? $"No route to {gate} was open." : $"The attackers held neither exit at {gate}.");
                // A squad that only comes back into an exit of its own changes nothing on the map.
                string first=Open(who(1)),held=$"{first} held an exit at {gate}.",open=$"The route through {route} was open.";
                if (report.Turn<0) return (held,open);
                var last=report.Handovers[report.Turn];
                return last.What==Stake.Exit ? ($"{first} took the {game.EastGate.BlockName(last.Index)} exit at {at(game.Ticks)}.",open) :
                    ($"The route through {game.towns[last.Index].Name} opened at {at(game.Ticks)}.",held);
            }
        }

        internal Town EastGate => towns[towns.Length-1];
        internal bool IsGate(Town town) => town?.Gate==true;
        internal int CaptureTowns => Rules.Contest.EndsAtGate ? towns.Length-1 : towns.Length;
        internal bool RouteOpen => Array.Exists(towns,static town=>!town.Gate && town.RouteHeld);

        // The attackers are through once they hold one exit of the gate, by the law that takes a street of any
        // town, while a route is open.
        Ending CountExits()
        {
            Span<int> owners=stackalloc int[Town.BlockCount];
            for (int b=0;b<Town.BlockCount;b++) owners[b]=EastGate.Block(b).Owner;
            for (int i=0;i<towns.Length;i++)
            {
                bool held=towns[i].RouteHeld;
                int before=towns[i].Owner;
                towns[i].Sample(people);
                TellLoss(towns[i],before);
                if (!towns[i].Gate && towns[i].RouteHeld!=held) Changed(Stake.Town,i,held ? 0 : 1,towns[i].Center);
            }
            for (int b=0;b<Town.BlockCount;b++)
            {
                int owner=EastGate.Block(b).Owner;
                if (owner==owners[b]) continue;
                Changed(Stake.Exit,b,owner,EastGate.BlockCenter(b));
                string exit=EastGate.Name+" / "+EastGate.BlockName(b);
                foreach (var force in sides)
                {
                    Desk(force.Side).LogAt(Ticks,owner==0 ? DeskUpdate.Neutral : DeskUpdate.Taken,
                        owner==0 ? exit+" neutralized" : exit+" held by "+Rules.AllianceName(owner),true,EastGate.BlockCenter(b),
                        subject:owner==0 ? null : EastGate.BlockName(b));
                    if (owner!=0) Desk(force.Side).Reported?.Invoke(force.Alliance==owner ? DeskUpdate.TownTaken : DeskUpdate.TownLost,EastGate.BlockCenter(b));
                }
            }
            if (EastGate.ExitHeld(1) && RouteOpen) return Ending.ThornTaken;
            return Ticks>=Rules.Deadline ? Ending.Expired : Ending.None;
        }
    }

    public sealed partial class Commander
    {
        (Town town,Vector2 axis) GuardRoute(IReadOnlyList<Town> route)
        {
            var gate=towns[0];
            bool crossing=own.Side==1;
            // Respond to a publicly claimed route. Without one the central road is shortest.
            var town=route[1];
            // The defender draws its corner of that town for the battle, so nobody knows it from the last one.
            int block=crossing ? 3 : (int)(luck%(uint)Town.BlockCount);
            for (int i=0;i<route.Count-1;i++)
            {
                var known=route[i].Reported(own.Side,now);
                int seen=-1;
                for (int j=0;j<Town.BlockCount;j++)
                    if (known.Block(j) is { Scoring:1 } or { Claimant:1 }) { seen=j; break; }
                if (seen<0 && !route[i].RouteHeld) continue;
                town=route[i];
                if (seen>=0) block=seen;
                break;
            }
            var axis=(gate.Center-town.Center).normalized;
            var post=town.BlockCenter(block);
            // Include orders on the radio so the next section does not abandon the gate.
            bool Leaving(Group g) => gate.BeyondGate(Goal(g));
            var squads=desk.Units.FindAll(g=>g.Stats.CanCapture && !g.Safe && g.Party<0 && !g.Reserved && !g.Busy &&
                !PlayerOrder(g) && !Riding(g) && CanCross(g));
            // Relieve the route from behind. Don't pull a runner or a sentry out of the crossing.
            var anchor=squads.Where(g=>!Leaving(g) || !Formed(g,axis))
                .OrderBy(g=>((Leaving(g) ? g.Position : Goal(g))-post).sqrMagnitude).FirstOrDefault();
            if ((crossing || squads.Count>=2) && available.Remove(anchor))
                Task(anchor,new Direction(anchor.Id,post,crossing ? "Secure the route" : "Cut the route"),200);
            return (town,axis);
        }

        bool Formed(Group g,Vector2 axis) => Formed(g.Position,axis);
        bool Formed(Vector2 point,Vector2 axis) => Vector2.Dot(towns[0].Center-point,axis)<=Town.SearchRadius;

        [LanLocal("Fixed by the match rules")] readonly int deadline;

        bool WaitForPartner(Group striker,int street,Vector2 axis)
        {
            int since=Notes(striker).Halted??=now;
            int left=since+Patience-now;
            if (deadline>0)
            {
                float crossing=Walk(striker,Departure(striker),towns[0].BlockCenter(street))+Town.Seconds;
                left=Mathf.Min(left,deadline-now-Mathf.CeilToInt(crossing/Skirmish.Step));
            }
            // Give the other squads one radio review to answer, then require an actual approach.
            if (left<=Skirmish.CommandInterval) return false;
            if (now-since<Skirmish.CommandInterval) return true;
            foreach (var partner in available)
            {
                if (partner==striker || !partner.EnRoute || Notes(partner).LightDuty || NeedsRest(partner) ||
                    partner.Reports[partner.LeaderSlot].HeldUp || FailedMove(partner).HasValue ||
                    !Formed(partner.Destination,axis)) continue;
                if (Walk(partner,partner.Position,partner.Destination)<left*Skirmish.Step &&
                    map.Routes.Reachable(partner.Position,partner.Destination,Travel.Foot)) return true;
            }
            return false;
        }

        void FightForGate(IReadOnlyList<Town> route)
        {
            var gate=towns[0];
            if (own.Side!=1)
            {
                GuardApproach(gate,gate.Gate ? GuardRoute(route).town.Center : EnemyYard(gate.Center));
                TownOrders();
                return;
            }
            var (town,axis)=GuardRoute(route);
            RunLifts();
            int reserved=0;
            foreach (var g in desk.Units)
            {
                if (!MountedArrival(g)) continue;
                int block=gate.Approach(g,reserved,views[0].Report);
                if (block>=0 && Ride(g,0,block)) reserved|=1<<block;
            }
            for (int i=available.Count-1;i>=0;i--)
            {
                var g=available[i];
                if (Riding(g) || !CanCross(g)) { available.RemoveAt(i); continue; }
                if (g.EnRoute && DivertFromFire(g)) { available.RemoveAt(i); continue; }
                int held=OnPost(g,gate,now);
                // A replacement marching from the yard is not yet beside the other squad.
                if (g.EnRoute && Formed(g,axis) && !FailedMove(g).HasValue) held=gate.BlockAt(g.Destination);
                if (gate.IsGoal(held))
                {
                    reserved|=1<<held;
                    available.RemoveAt(i);
                }
            }
            // Approach from the side of the two exits, clear of the fight over the road.
            var wing=Vector2.Perpendicular(axis);
            var exits=Vector2.zero;
            for (int i=0;i<Town.BlockCount;i++) if (gate.IsGoal(i)) exits+=gate.BlockCenter(i)-gate.Center;
            if (Vector2.Dot(wing,exits)<0) wing=-wing;
            // Free squads, nearest first.
            var strikers=available.FindAll(g=>!Notes(g).LightDuty && !NeedsRest(g) && CanTask(g,100,false));
            (float,int) Rank(Group g) => (Vector2.Distance(g.Position,gate.Center),g.Id);
            strikers.Sort((a,b)=>Rank(a).CompareTo(Rank(b)));
            int ready=strikers.FindAll(g=>Formed(g,axis) && !g.EnRoute).Count, lanes=0;
            bool begun=Enumerable.Range(0,Town.BlockCount).Any(i=>gate.IsGoal(i) && views[0].Report.Block(i) is { } exit &&
                (exit.Contested || exit.Owner==own.Side || exit.Claimant==own.Side));
            foreach (var g in strikers)
            {
                if (g.EnRoute && !Arriving(g) && !FailedMove(g).HasValue) continue;
                bool formed=Formed(g,axis);
                // Two go in together. After that whoever is ready joins them, because one exit is enough.
                int street=gate.Approach(g,formed ? 0 : lanes,views[0].Report);
                if (formed && ready<2 && !begun && reserved==0 && WaitForPartner(g,street,axis)) continue;
                Notes(g).Halted=null;
                if (formed)
                {
                    for (int i=0;reserved!=0;i++) if ((reserved & 1<<i)!=0) { street=i; break; }
                    reserved|=1<<street;
                    SendToTown(g,0,street);
                    continue;
                }
                var goal=gate.BlockCenter(street);
                bool leaving=Vector2.Dot(g.Position-town.Center,axis)<Town.SearchRadius &&
                    Vector2.Dot(g.Position-town.Center,wing)<Person.RifleRange;
                var leg=goal+wing*(Person.RifleRange+35);
                if (leaving) leg+=town.Center-gate.Center;
                if (map.Routes.NearestReachable(g.Position,leg,Travel.Foot,out var at,24))
                {
                    goal=at;
                    lanes|=1<<street;
                }
                else reserved|=1<<street;
                if (Arriving(g) || CrossesFire(Departure(g),goal,out _)) SendToTown(g,0,street);
                else if (!Ride(g,0,street)) QueueTask(g,Direction.Run(g.Id,goal),town:0,block:street);
            }
            DeployVehicles(gate.Center,NamedTask("Cover ",gate.Name));
        }
    }
}
