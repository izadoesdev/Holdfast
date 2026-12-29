using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Town
    {
        public const int Short=2400, Medium=3600, Standard=4500, Long=5400;
        public const int Default=Short;
        // Towns pay about 200 points/minute in all. Keep the preset's length as the winner's share falls.
        internal static int GoalFor(int preset,int armies)
        {
            const int twoArmyShare=60, lossPerArmy=14; // percentage points, measured in docs/FORMULAS.md
            return preset*(twoArmyShare-lossPerArmy*(armies-2))/twoArmyShare;
        }

        // At the goal whoever leads wins only while he also holds the most towns. Until then the battle goes on.
        // Ownership and points already use alliance seats in a paired match.
        internal static int TownWinner(IReadOnlyList<Town> flags,ReadOnlySpan<int> points,int goal,
            out int high,int forecast=-1)
        {
            int side=Winner(points,goal,out high);
            if (side==0) return 0;
            Span<int> held=stackalloc int[4];
            held.Clear();
            for (int i=0;i<flags.Count;i++)
            {
                int owner=forecast>0 ? flags[i].ProjectedOwner(forecast) : flags[i].Owner;
                if (owner!=0) ++held[MatchRules.IndexOf(owner)];
            }
            return Winner(held,1,out _)==side ? side : 0;
        }

        // The last paid second still belongs to the holder. The flag falls on the next one.
        int ProjectedOwner(int elapsed)
        {
            Span<int> owned=stackalloc int[4];
            owned.Clear();
            foreach (var b in control)
                if (b.Owner!=0 && b.ExpiresIn(elapsed-1)>0) ++owned[MatchRules.IndexOf(b.Owner)];
            int owner=Leader(owned,out _,elapsed-1);
            if (owner!=0) return owner;
            int span=int.MaxValue;
            return ProjectedIncome(elapsed,ref span);
        }

        // An expiry can break a 2-2 tie even when no town is currently paying.
        int ProjectedIncome(int elapsed,ref int span)
        {
            Span<int> held=stackalloc int[4];
            held.Clear();
            foreach (var block in control)
            {
                int left=block.ExpiresIn(elapsed);
                // Ownership may change a second after the last payment, even at zero income.
                if (block.Owner!=0 && left>=0 && left<int.MaxValue)
                    span=Mathf.Min(span,left+1);
                int side=block.Income;
                if (side==0 || left<=0) continue;
                span=Mathf.Min(span,left);
                ++held[MatchRules.IndexOf(side)];
            }
            return Leader(held,out _,elapsed);
        }

        // Project only public income, without predicting troop arrivals.
        internal static (int blue,int red,int winner,int seconds) Forecast(
            IReadOnlyList<Town> flags,int goal,int company,int rival)
        {
            Span<int> rates=stackalloc int[2];
            var (winner,seconds)=Forecast(flags,goal,stackalloc int[] {company,rival},rates);
            return (rates[0],rates[1],winner,seconds);
        }

        internal static (int winner,int seconds) Forecast(
            IReadOnlyList<Town> flags,int goal,ReadOnlySpan<int> scores,Span<int> income,bool projectExpiry=true)
        {
            Span<int> points=stackalloc int[scores.Length], rates=stackalloc int[scores.Length];
            scores.CopyTo(points);
            int elapsed=0;
            while (true)
            {
                int winner=TownWinner(flags,points,goal,out int high,projectExpiry ? elapsed : -1);
                // Only the opening rates are returned, even if the game has already ended.
                if (elapsed>0 && winner!=0) return (winner,elapsed);
                int span=int.MaxValue;
                rates.Clear();
                bool paying=false;
                for (int i=0;i<flags.Count;i++)
                {
                    // An unseen defender leaving must not change the public time estimate.
                    int side=projectExpiry ? flags[i].ProjectedIncome(elapsed,ref span) : flags[i].Income;
                    if (side==0) continue;
                    ++rates[MatchRules.IndexOf(side)];
                    paying=true;
                }
                if (elapsed==0)
                {
                    rates.CopyTo(income);
                    if (winner!=0) return (winner,0);
                }
                if (!paying && span==int.MaxValue) return (0,0);

                // Jump to the first goal or flag expiry. In overtime, a lead
                // can only change when someone passes the slowest tied leader.
                int threshold=goal-1, pace=0;
                if (high>=goal)
                {
                    threshold=high;
                    pace=int.MaxValue;
                    for (int i=0;i<points.Length;i++)
                        if (points[i]==high) pace=Mathf.Min(pace,rates[i]);
                }
                for (int i=0;i<points.Length;i++)
                    if (rates[i]>pace)
                        span=Mathf.Min(span,1+(threshold-points[i])/(rates[i]-pace));
                if (span==int.MaxValue) return (0,Mathf.Max(1,elapsed));
                for (int i=0;i<points.Length;i++) points[i]+=rates[i]*span;
                elapsed+=span;
            }
        }
    }

    public sealed partial class Skirmish
    {
        // Join the nearest patrol with an uncovered street. Only use our own reports and orders.
        Vector2? ReinforceStreet(Group unit)
        {
            var groups=Desk(unit.Side).Units;
            foreach (var town in towns.OrderBy(t=>(t.Center-unit.Position).sqrMagnitude))
            {
                int assigned=town.AssignedBlocks(groups,Ticks);
                if (assigned==0 || town.Reservations(assigned)==0) continue;
                int block=town.Approach(unit,assigned,town.Reported(unit.Side,Ticks));
                var post=StreetPost(unit,town,block,false);
                if (post!=default) return post;
            }
            return null;
        }

        // Every town gives a point a second to whoever holds it.
        internal sealed class TownControl : Contest
        {
            internal override string Title => "Town Control";
            internal override bool Towns => true;

            internal override string Objective(in MatchRules rules,int side,Vale layout) => rules.TownObjective;
            internal override (string first,string last) Goals(int target) =>
                ($"Win at {target:N0} with the most towns.","Without the most towns the battle goes on.");
            internal override string Detail(in MatchRules rules,int side,Vale layout) => "Towns give points. "+rules.LastGoal;
            internal override string FirstOrder(int side,Vale layout) => layout.Land.FirstOrder;
            internal override string Tip(int side) =>
                $"{Town.CaptureRule} Two soldiers take a block in {TimeLabel.Seconds(Town.Seconds)}.";
            internal override string OpeningReport(in MatchRules rules,int side,Vale layout) => rules.OpeningCarrier(layout) ?
                Town.CaptureRule+(rules.OpeningLauncher(layout) ? " You start with an AT team and an IFV." : " You start with an IFV.")+
                " The third truck pays for a tank. Cancel the tank if you want something else." : Town.CaptureRule;

            internal override int OpeningSquads(in MatchRules rules,int side) =>
                rules.FullOpening ? Town.FrontBlocks : base.OpeningSquads(rules,side);

            static (Vector2 bank,Vector2 opposite)? Crossing(Skirmish game,Force f)
            {
                if (game.Map.Layout.river?.decks is not { Length:>0 } decks) return null;
                return decks.SelectMany(d=>new[]{(d.course[0],d.course[^1]),(d.course[^1],d.course[0])})
                    .OrderBy(pair=>(pair.Item1-f.Yard).sqrMagnitude).First();
            }

            internal override bool Carrier(Vale layout) => true;
            internal override bool Launcher(Vale layout) => layout.Id==District.Foundry;

            internal override Vector2? Approach(Skirmish game,int side)
            {
                var f=game.Of(side);
                var head=Crossing(game,f)?.bank;
                if (head==null && game.Rules.FullOpening) return game.towns[game.towns.Length/2].Center;
                var yard=head ?? f.Yard;
                return game.towns.OrderBy(town=>(town.Center-yard).sqrMagnitude).First().Center;
            }

            internal override void Begin(Skirmish game) => game.InitTownGround();

            internal override Ending Settle(Skirmish game)
            {
                game.ScoreTowns();
                return game.Won(game.TownWinner(),Ending.TownsWon,Ending.TownsLost);
            }

            internal override string ScoreName => "Points";
            internal override int? Score(Skirmish game,int side) => game.Score(side);

            internal override (string,string) Story(Skirmish game,BattleReport report,Func<int,string> who,Func<int,string> at)
            {
                int winner=game.Winner;
                string first=Open(who(winner));
                if (report.Turn<0) return ($"{first} led from {at(report.Ahead(MatchRules.IndexOf(winner)))} on.",null);
                var turn=report.Handovers[report.Turn];
                string place=game.Towns[turn.Index].Name,time=at(turn.Tick),rate=game.Rules.Parties>2 ? "faster than anyone" : "faster";
                // Whoever scored more slowly to the end only just kept in front.
                int margin=BattleReport.Lead(report.Curve[^1].scores,MatchRules.IndexOf(winner));
                string close=$"won by {margin} {(margin==1 ? "point" : "points")}.";
                if (turn.Owner==winner && game.Relative(turn.Before)!=1)
                    return ($"{first} took {place} at {time}",
                        report.Sealed ? "and held the most towns." : report.Fastest ? $"and scored {rate} from then on." : $"and {close}");
                return ($"{Open(who(turn.Before))} lost {place} at {time}.",
                    report.Sealed ? $"{first} then held the most towns." :
                    report.Fastest ? $"From then on, {who(winner)} scored {rate}." : $"{first} {close}");
            }

            internal override void Compare(Skirmish game,ref LanHash h)
            {
                foreach (var force in game.sides) h.Add(game.Score(force.Side));
                foreach (var field in game.ground) h.Add(field.ClaimHash);
                foreach (var town in game.towns) h.Add(town.FriendlyGround);
            }
        }

        internal readonly int[] townScores=new int[4];
        ReadOnlySpan<int> TownScores => townScores.AsSpan(0,Rules.TeamCount);
        public int Score(int side) => side==0 ? 0 : townScores[MatchRules.IndexOf(Rules.Alliance(side))];
        public int CompanyScore => Score(1);
        public int RivalScore => Score(-1);
        internal int OwnScore => Score(Viewer);
        internal int FoeScore => BestOther(Viewer);
        int BestOther(int side)
        {
            int best=0;
            foreach (var force in sides)
                if (Hostile(force.Side,side)) best=Mathf.Max(best,Score(force.Side));
            return best;
        }

        public int TownWinner() => Town.TownWinner(towns,TownScores,Rules.TownTarget,out _);
        internal (int winner,int seconds) TownForecast(Span<int> rates,bool projectExpiry=true) =>
            Town.Forecast(towns,Rules.TownTarget,TownScores,rates,projectExpiry);

        // Whoever loses a town hears that first, then how.
        void TellLoss(Town town,int before,string how=null)
        {
            if (town.Owner==before) return;
            foreach (var force in sides)
                if (force.Alliance==before)
                    Desk(force.Side).LogAt(Ticks,DeskUpdate.TownLost,town.Name+" lost"+(how==null ? null : " /"+how),true,town.Center);
        }

        void ScoreTowns()
        {
            Span<int> before=stackalloc int[towns.Length];
            int changed=0;
            foreach (var town in towns)
            {
                before[town.Index]=town.Owner;
                var previous=(town.Owner,town.Contested,town.Scoring);
                town.Survey(ground);
                town.Sample(people);
                if (town.Scoring!=0) ++townScores[MatchRules.IndexOf(town.Scoring)];
                if (town.Owner!=previous.Owner || town.Scoring!=previous.Scoring) changed|=1<<town.Index;
                if (town.Owner!=previous.Owner)
                {
                    foreach (var force in sides)
                        if (force.Alliance==previous.Owner) Desk(force.Side).Reported?.Invoke(DeskUpdate.TownLost,town.Center);
                    foreach (var force in sides)
                        if (force.Alliance==town.Owner) Desk(force.Side).Reported?.Invoke(DeskUpdate.TownTaken,town.Center);
                }
                var (kind,report)=town.Report(Ticks,previous,Rules);
                TellLoss(town,previous.Owner,report?[town.Name.Length..]);
                if (report==null) continue;
                foreach (var force in sides)
                {
                    bool ours=previous.Owner==force.Alliance;
                    if (!ours || town.Owner==previous.Owner)
                        Desk(force.Side).LogAt(Ticks,kind,report,town.Contested || ours && town.Scoring==0,town.Center);
                }
            }
            if (changed!=0)
            {
                // Simultaneous captures all share the totals after the entire scoring step.
                var scores=TownScores.ToArray();
                foreach (var town in towns)
                    if ((changed&(1<<town.Index))!=0) changes.Add(new Change(Ticks,town,scores,before[town.Index]));
            }
            var (winner,left)=TownForecast(stackalloc int[Rules.TeamCount],projectExpiry:false);
            // Past the goal without the most towns it lasts until a flag falls.
            const int stand=(int)Commander.TownPlan.FlagLife;
            if (winner==0 && Mathf.Max(CompanyScore,BestOther(1))>=Rules.TownTarget) left=stand;
            foreach (var force in sides)
                if (Planner(force) is Commander planner)
                {
                    planner.Lead=Score(force.Side)-BestOther(force.Side);
                    // Whoever is behind can keep the battle going by holding as many towns, so he plans beyond the goal.
                    planner.ForecastLeft=left<=0 ? Rules.TownTarget : planner.Lead<0 ? Mathf.Max(left,stand) : left;
                }
        }
    }
}
