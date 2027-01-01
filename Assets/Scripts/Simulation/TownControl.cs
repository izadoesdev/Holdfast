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

        // Seconds until the lead changes hands at these rates. Zero when it doesn't, or when a rival has won before that.
        internal static (bool ahead,int seconds) Swing(System.ReadOnlySpan<int> scores,System.ReadOnlySpan<int> rates,int mine,int goal)
        {
            int pass=0, passed=int.MaxValue, beaten=int.MaxValue;
            bool behind=false;
            for (int i=0;i<scores.Length;i++)
            {
                if (i==mine) continue;
                int gap=scores[i]-scores[mine], gain=rates[mine]-rates[i];
                if (rates[i]>0) beaten=Mathf.Min(beaten,Mathf.Max(0,goal-scores[i]+rates[i]-1)/rates[i]);
                if (gap>=0)
                {
                    behind=true;
                    pass=gain>0 ? Mathf.Max(pass,gap/gain+1) : int.MaxValue;
                    if (gain<=0) break;
                }
                else if (gain<0) passed=Mathf.Min(passed,(gap+gain+1)/gain); // Level is no longer ahead.
            }
            if (behind) return pass<=beaten && pass<passed ? (true,pass) : (false,0);
            return passed==int.MaxValue ? (true,0) : (false,passed);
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
            internal override string OpeningReport(in MatchRules rules,int side,Vale layout) => rules.OpeningCarrier(layout,side) ?
                Town.CaptureRule+(rules.OpeningLauncher(layout,side) ? " You start with an AT team and an IFV." : " You start with an IFV.")+
                " The third truck pays for a tank. Cancel the tank if you want something else." : Town.CaptureRule;

            internal override int OpeningSquads(in MatchRules rules,int side) =>
                rules.FullOpening(side) ? Town.FrontBlocks : base.OpeningSquads(rules,side);

            // A computer army keeps the standard opening's squads, which hold the towns, and brings its commander's own
            // support: the truck, then what his habit asks for, then whatever of the standard pieces still fits. Together
            // they are priced no higher than the standard ones. What is left stays in the stores, and the people a larger
            // crew needs come from the reserve.
            internal override void Deploy(Skirmish game,Force f,int lines)
            {
                if (game.Rules.Guided || game.Campaign || game.Planner(f) is not { } ai) { base.Deploy(game,f,lines); return; }
                var squad=Profile.Find(Role.Line);
                var truck=Profile.Find(Role.Hauler);
                var standard=OpeningYard(game.Rules,game.Map.Layout,f.Side,0).Select(Profile.Find).ToArray();
                var habit=HabitYard(ai.Style,f.LightTransport).units;
                int supplies=standard.Sum(unit=>f.RecruitOffer(unit).cost), people=standard.Sum(unit=>f.RecruitOffer(unit).staff);
                var units=Enumerable.Repeat(squad,lines).ToList();
                foreach (var unit in habit.Concat(standard).Prepend(truck))
                {
                    var (cost,staff,_)=f.RecruitOffer(unit);
                    if (unit==squad || units.Contains(unit) || !f.Offers(unit) || cost>supplies || staff>people+f.Personnel) continue;
                    units.Add(unit);
                    (supplies,people)=(supplies-cost,people-staff);
                }
                f.Supplies+=supplies;
                f.Personnel+=people;
                f.WithoutCarrier=!units.Exists(unit=>unit.Family==Role.IFV);
                DeployYard(game,f,units,null);
            }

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
                if (head==null && game.Rules.FullOpening(side)) return game.towns[game.towns.Length/2].Center;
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
                foreach (var town in game.towns) { h.Add(town.FriendlyGround); h.Add(town.EnemyGround); }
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

        // Who leads once this town is taken by these, so many seconds from now, at what the flags pay.
        internal (bool ahead,int seconds) TownSwing(Town town,int alliance,int after,bool projectExpiry=true)
        {
            int count=Rules.TeamCount, mine=MatchRules.IndexOf(alliance);
            Span<int> rates=stackalloc int[count], scores=stackalloc int[count];
            TownForecast(rates,projectExpiry);
            // A pair keeps one score between them, under the first of the two.
            for (int i=0;i<count;i++) scores[i]=MatchRules.SideAt(i) is var side && Rules.Alliance(side)==side ? Score(side)+rates[i]*after : -1;
            if (town.Income!=0) --rates[MatchRules.IndexOf(town.Income)];
            ++rates[mine];
            return Town.Swing(scores,rates,mine,Rules.TownTarget);
        }

        // Headquarters calls a change of who is on course to win, once that has held, and the last moment to turn it.
        const int Held=CommandPost.FightQuiet;
        [LanLocal("Calls to the players")] (int winner,int since) course;
        [LanLocal("Calls to the players")] readonly (int winner,bool last)[] called=new (int,bool)[4];

        void CallCourse(int winner,int seconds)
        {
            if (winner!=course.winner) course=(winner,Ticks);
            if (winner==0 || Winner!=0) return;
            foreach (var force in sides)
            {
                int i=MatchRules.IndexOf(force.Side);
                bool theirs=winner!=force.Alliance;
                if (called[i].winner!=winner && Ticks-course.since>=Held)
                {
                    // Whoever leads first is no turn of the battle.
                    bool turned=called[i].winner!=0;
                    var turning=theirs && turned ? TurningTown(force,0) : null;
                    // Told so late that it can't wait, this is the last call as well.
                    called[i]=(winner,turning!=null && TurningTown(force,Held/Production.TicksPerSecond)==null);
                    if (turned) Call(force,winner,seconds,turning,theirs);
                }
                if (!theirs || called[i].winner==winner && called[i].last) continue;
                if (TurningTown(force,0) is not { } town || TurningTown(force,Held/Production.TicksPerSecond)!=null) continue;
                called[i]=(winner,true);
                Call(force,winner,seconds,town,true);
            }
        }

        // The town that would still turn it if the nearest squad set out for it so many seconds from now: the march, the
        // taking, and then the lead at what the flags pay. Of several the one reached first.
        Town TurningTown(Force force,int wait)
        {
            Town best=null;
            float nearest=float.MaxValue;
            foreach (var town in towns)
            {
                if (town.Gate || town.Owner==force.Alliance) continue;
                float march=float.MaxValue;
                foreach (var squad in Desk(force.Side).Units)
                    if (squad.Stats.Human && squad.ReportedAt>=0 && squad.LostAt<0 && !squad.Safe)
                        march=Mathf.Min(march,Vector2.Distance(squad.Position,town.Center)/squad.Stats.Speed);
                if (march>=nearest || !TownSwing(town,force.Alliance,wait+Mathf.CeilToInt(march)+Town.Seconds,false).ahead) continue;
                (best,nearest)=(town,march);
            }
            return best;
        }

        void Call(Force force,int winner,int seconds,Town town,bool theirs)
        {
            string who=theirs ? Rules.AllianceName(winner) : "You";
            string line=$"{who} {(theirs ? "wins" : "win")} in {seconds/60}:{seconds%60:00}";
            var at=town?.Center ?? Array.Find(towns,t => t.Owner==winner)?.Center ?? force.Yard;
            var desk=Desk(force.Side);
            desk.LogAt(Ticks,DeskUpdate.Course,town==null ? line : $"{line} / Take {town.Name}",theirs,at,subject:who);
            desk.Reported?.Invoke(theirs ? DeskUpdate.TownLost : DeskUpdate.TownTaken,at);
        }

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
                // Why it needs a second block is for the side that lost it: the others don't see its streets.
                string how=report?[town.Name.Length..];
                TellLoss(town,previous.Owner,kind==DeskUpdate.NeedBlock ? how+": "+town.SecondBlockReason(previous.Owner) : how);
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
            CallCourse(winner,left);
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
