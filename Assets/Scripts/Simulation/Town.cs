using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The flag and score are public. Street control requires a current observation.
    public sealed partial class Town
    {
        // Broad-phase search bound only. BlockAt defines the playable territory.
        public const int SearchRadius=75;
        public const int Seconds=20, Grace=45;
        internal const int FrontBlocks=2;
        internal const string CaptureRule="Hold 1 block inside friendly territory, 2 elsewhere.";
        public const int Short=2400, Medium=3600, Standard=4500, Long=5400;

        static readonly (string name,Vector2 point)[] RedSalt =
        {
            ("West Wells",new(284,266)), ("Quarry",new(395,794)), ("Salt Market",new(640,512)),
            ("Kilns",new(885,230)), ("East Gate",new(996,758))
        };

        static readonly (string name,Vector2 point)[] Foundry =
        {
            ("South Works",new(370,300)), ("North Park",new(435,694)), ("Union Square",new(640,512)),
            ("Rail Yard",new(845,330)), ("Heights",new(910,724))
        };

        internal static (string name,Vector2 point)[] District(Vale layout) =>
            layout?.Id==Siltline.District.Foundry ? Foundry : RedSalt;

        internal static string RouteNames(Vale layout) => layout.Id==Siltline.District.Foundry ?
            "North Park, Union Square or Rail Yard" : "Quarry, Salt Market or Kilns";

        internal readonly int Index;
        public readonly string Name;
        public readonly Vector2 Center;
        readonly BlockState[] control=new BlockState[BlockCount];
        internal BlockState Block(int index) => control[index];
        internal bool Contains(Vector2 point) => BlockAt(point)>=0;

        public int Owner { get; private set; }
        public bool Contested { get; private set; }
        public int Scoring { get; private set; }
        internal int Income { get; private set; }
        public int VacantSeconds { get; private set; }
        internal bool Abandoned { get; private set; }
        internal bool Empty => VacantSeconds>0 && Scoring!=0;
        internal bool SecureFor(int side) => side!=0 && Owner==side && !Contested && Claimant==0 && VacantSeconds==0;

        BlockState phase;
        internal int Claimant => phase?.Claimant ?? 0;
        public int Claim => phase?.Claim ?? 0;
        public float Progress => Mathf.Abs(Claim)/(float)Seconds;
        internal bool Receding => phase?.Receding ?? false;
        internal int PhaseLeft => phase?.PhaseLeft ?? Seconds;

        internal bool RouteHeld
        {
            get
            {
                foreach (var block in control) if (block.Income==1) return true;
                return false;
            }
        }

        internal int Held(int side,int seen=AllBlocks)
        {
            if (side==0) return 0;
            int count=0;
            for (int i=0;i<BlockCount;i++)
                if ((seen & (1<<i))!=0 && control[i].Scoring==side) ++count;
            return count;
        }

        internal int FriendlyGround { get; private set; }

        internal void Survey(ControlHistory[] armies)
        {
            FriendlyGround=0;
            for (int i=0;i<armies.Length;i++)
                if (Surrounded(armies[i])) FriendlyGround|=1<<i;
        }

        // Scoring always uses all blocks. An order preview only knows the observed streets.
        internal int RequiredBlocks(int side,int forecast=-1,int seen=AllBlocks)
        {
            if (side==0 || (FriendlyGround & (1<<MatchRules.IndexOf(side)))==0) return FrontBlocks;
            for (int i=0;i<BlockCount;i++)
            {
                if ((seen & (1<<i))==0) continue;
                var b=control[i];
                if (b.Contested || b.Claimant!=0 && b.Claimant!=side && !b.Receding) return FrontBlocks;
                if (b.Owner==0 || b.Owner==side) continue;
                if (forecast>=0 && b.VacantSeconds>0 && b.VacantSeconds+forecast>=Grace) continue;
                return FrontBlocks;
            }
            return 1;
        }

        int Leader(ReadOnlySpan<int> blocks,out int most,int forecast=-1)
        {
            int side=Winner(blocks,1,out most);
            return most>=FrontBlocks || side!=0 && RequiredBlocks(side,forecast)==1 ? side : 0;
        }

        internal static int Winner(ReadOnlySpan<int> scores,int goal,out int high)
        {
            high=-1;
            int leader=0;
            for (int i=0;i<scores.Length;i++)
            {
                if (scores[i]<high) continue;
                leader=scores[i]==high ? 0 : MatchRules.SideAt(i);
                high=scores[i];
            }
            return high>=goal ? leader : 0;
        }

        // An expiry can break a 2-2 tie even when no town is currently paying.
        int ProjectedIncome(int elapsed,ref int span)
        {
            Span<int> held=stackalloc int[4];
            held.Clear();
            foreach (var block in control)
            {
                int side=block.Income;
                if (side==0) continue;
                if (block.VacantSeconds>0)
                {
                    int left=Grace-block.VacantSeconds-elapsed;
                    if (left<=0) continue;
                    span=Mathf.Min(span,left);
                }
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
                int winner=Winner(points,goal,out int high);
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

        internal Town(Battlefield map,int index)
        {
            var place=District(map.Layout)[index];
            Index=index;
            Name=place.name;
            if (!map.Routes.NearestReachable(map.Yard,place.point,Travel.Foot,out Center,6))
                throw new InvalidOperationException("No shared town approach at "+Name);
            InitBlocks(map,index);
            for (int i=0;i<BlockCount;i++) control[i]=new BlockState();
            for (int i=1;i<map.Layout.Armies;i++)
            {
                int side=MatchRules.SideAt(i);
                if (!map.Routes.Reachable(map.Apron(side),Center,Travel.Foot))
                    throw new InvalidOperationException("No approach from "+MatchRules.TeamName(side)+" to "+Name);
            }
        }

        internal struct Presence
        {
            internal int Side;
            internal bool Contested, Defended, Combat, Pressing;

            internal void Add(int side,BlockState block,bool canCapture)
            {
                Contested|=Side!=0 && Side!=side;
                Side=side;
                Defended|=side==block.Owner;
                Combat|=canCapture;
                Pressing|=canCapture && side==block.Claimant;
            }
        }

        // Reuse the scratch rows, but retain no contacts between samples.
        readonly Dictionary<Section,int[]> groups=new();
        readonly List<int[]> rows=new();

        internal static bool CanHold(Person p) => p.Mobile && p.Health==Condition.Fit &&
            p.Team.Stats.Human && p.Team.Stats!=Profile.Runner && p.Team.Side!=0 && !p.Team.Isolated && p.Team.Party<0 &&
            p.Duty!=Duty.Evacuated && !p.Recovered;

        // Capture and the commander's delayed reports break ties in the same street order.
        internal static int HeldBlock(ReadOnlySpan<int> counts)
        {
            int best=0;
            for (int i=1;i<BlockCount;i++)
                if (counts[i]>counts[best]) best=i;
            return counts[best]>=2 ? best : -1;
        }

        internal void Sample(List<Person> people)
        {
            Section last=null;
            int[] row=null;
            foreach (var p in people)
            {
                int index=BlockAt(p.Position);
                if (index<0 || !CanHold(p)) continue;
                var team=p.Team;
                if (team!=last && !groups.TryGetValue(team,out row))
                {
                    if (groups.Count==rows.Count) rows.Add(new int[BlockCount]);
                    row=rows[groups.Count];
                    groups.Add(team,row);
                }
                last=team;
                ++row[index];
            }

            Span<Presence> votes=stackalloc Presence[BlockCount];
            votes.Clear();
            foreach (var entry in groups)
            {
                var counts=entry.Value;
                int best=HeldBlock(counts);
                if (best>=0) votes[best].Add(entry.Key.Side,control[best],entry.Key.Stats.CanCapture);
                Array.Clear(counts,0,counts.Length);
            }
            groups.Clear();
            Advance(votes);
        }

        // Existing two-army scenarios put one section in each of two blocks.
        internal void Advance(bool blue,bool red)
        {
            Span<Presence> votes=stackalloc Presence[BlockCount];
            votes.Clear();
            for (int i=0;i<FrontBlocks;i++)
            {
                if (blue) votes[i].Add(1,control[i],true);
                if (red) votes[i].Add(-1,control[i],true);
            }
            Advance(votes);
        }

        void Advance(ReadOnlySpan<Presence> votes)
        {
            previousClaimant=Claimant;
            int previous=Owner;
            bool disputed=false,lapsed=false;
            Span<int> owned=stackalloc int[4], paid=stackalloc int[4], income=stackalloc int[4];
            owned.Clear();
            paid.Clear();
            income.Clear();
            for (int i=0;i<BlockCount;i++)
            {
                var block=control[i];
                bool heldBefore=block.Owner==previous;
                block.Advance(votes[i]);
                disputed|=block.Contested;
                lapsed|=heldBefore && block.Abandoned;
                if (block.Owner!=0) ++owned[MatchRules.IndexOf(block.Owner)];
                if (block.Scoring!=0) ++paid[MatchRules.IndexOf(block.Scoring)];
                int side=block.Income;
                if (side!=0) ++income[MatchRules.IndexOf(side)];
            }
            Scoring=Leader(paid,out _);
            Income=Leader(income,out _,0);
            // Retain the holder during neutralization. In a split town only
            // the side with a clear lead in paying blocks can take control.
            Owner=Leader(owned,out int most);
            if (Owner==0) Owner=Income;
            Contested=Owner==0 && most>=FrontBlocks || disputed && Income==0 && Scoring==0;
            Abandoned=lapsed && Owner==0;

            // Only count down when a block needed for control goes empty.
            phase=null;
            int youngest=int.MaxValue,second=int.MaxValue;
            foreach (var block in control)
            {
                if (Owner!=0 && block.Owner!=Owner) continue;
                if (block.Claimant!=0 && (phase==null || Mathf.Abs(block.Claim)>Mathf.Abs(phase.Claim)))
                    phase=block;
                if (Owner==0) continue;
                if (Income!=0 ? block.Income==0 : Scoring!=0 && block.Scoring==0) continue;
                int age=block.VacantSeconds;
                if (age<youngest) { second=youngest; youngest=age; }
                else if (age<second) second=age;
            }
            int ageAtRisk=RequiredBlocks(Owner)==1 ? youngest : second;
            VacantSeconds=ageAtRisk==int.MaxValue ? 0 : ageAtRisk;
        }

        int previousClaimant, previousHolder, contestAt=-1;

        // Use only public changes. Brief interruptions need no second radio call.
        internal string Report(int tick,(int Owner,bool Contested,int Scoring) previous,bool teamNames=false)
        {
            if (Contested)
            {
                if (previous.Contested) return null;
                contestAt=tick;
                return Name+" contested";
            }
            string holder=teamNames && Owner!=0 ? MatchRules.TeamName(Owner) : Owner==1 ? "Company" : "Residents";
            if (Owner!=previous.Owner)
            {
                contestAt=-1;
                if (Owner==0)
                {
                    previousHolder=previous.Owner;
                    if (Held(previous.Owner)==1 && RequiredBlocks(previous.Owner)>1)
                        return Name+" needs a second block";
                    return Name+(Abandoned ? " left unoccupied" : " neutralized");
                }
                if (previousHolder==Owner) return holder+" reclaimed "+Name;
                return Name+" held by "+(teamNames ? holder : Owner==1 ? "company" : "residents");
            }
            // Warn on the first challenge, even just after capture, and again
            // if scoring resumed before the earlier claim fully receded.
            if (Owner!=0 && Claimant!=0 && Scoring==0 && (previousClaimant==0 || previous.Scoring!=0))
                return Name+" / "+holder+" losing control";
            if (contestAt<0 || Scoring==0) return null;
            int duration=tick-contestAt;
            contestAt=-1;
            if (duration<Town.Seconds*Production.TicksPerSecond/2) return null;
            return holder+" held "+Name+" / scoring again";
        }

        internal sealed class BlockState
        {
            int claimSeconds;
            bool guarded;
            internal int Owner { get; private set; }
            internal int Claimant { get; private set; }
            internal int Claim => Math.Sign(Claimant)*claimSeconds;
            internal int Scoring { get; private set; }
            internal bool Contested { get; private set; }
            internal int GraceUsed { get; private set; }
            internal int VacantSeconds => guarded ? 0 : GraceUsed;
            internal bool Abandoned { get; private set; }
            internal bool Receding { get; private set; }
            internal int PhaseLeft => Receding ? claimSeconds : Seconds-claimSeconds;
            internal bool Empty => VacantSeconds>0 && Scoring!=0;

            // Scoring was paid this second. Income includes a new capture
            // and excludes an empty block that just paid its last point.
            internal int Income => VacantSeconds>=Grace ? 0 : Scoring!=0 ? Scoring :
                !Contested && Claimant==0 ? Owner : 0;

            internal void Advance(Presence vote)
            {
                // Relief stops the countdown immediately. Each full second
                // between uncontested guard samples earns one second back.
                if (guarded && !Contested && vote.Defended && !vote.Contested && GraceUsed>0) --GraceUsed;
                guarded=vote.Defended;
                Abandoned=Receding=false;
                // Support can deny a rival's block, but cannot clear it or keep an attack alive.
                Contested=vote.Contested || Owner!=0 && vote.Side!=0 && !guarded && !vote.Combat;
                Scoring=0;
                // Rival attackers can hold each other up. Defenders push a
                // claim back, and a fight never preserves an absent army's claim.
                if (Contested && vote.Pressing && !guarded) return;
                int side=vote.Side;
                bool challenging=!Contested && vote.Combat && side!=Owner;
                if (challenging && (claimSeconds==0 || Claimant==side))
                {
                    Claimant=side;
                    if (++claimSeconds<Seconds) return;
                    Owner=Owner==0 ? side : 0;
                    Claimant=claimSeconds=GraceUsed=0;
                    return; // first point comes after a full second of control
                }
                // A replacement attacker must erase the old claim before advancing.
                if (claimSeconds>0) --claimSeconds;
                Receding=claimSeconds>0;
                if (claimSeconds==0) Claimant=challenging && Owner!=0 ? side : 0;
                if (challenging || Contested) return;
                if (Owner!=0 && side==0 && ++GraceUsed>Grace)
                {
                    Abandoned=true;
                    Owner=Claimant=claimSeconds=GraceUsed=0;
                    Receding=false;
                    return;
                }
                Scoring=Owner;
            }
        }
    }

    public sealed partial class Skirmish
    {
        readonly Town[] towns;
        public IReadOnlyList<Town> Towns => towns;
        readonly int[] townScores=new int[4];
        ReadOnlySpan<int> TownScores => townScores.AsSpan(0,Rules.TeamCount);
        public int Score(int side) => side==0 ? 0 : townScores[MatchRules.IndexOf(side)];
        public int CompanyScore => Score(1);
        public int RivalScore => Score(-1);
        internal int OwnScore => Score(Viewer);
        internal int FoeScore
        {
            get
            {
                int best=0;
                foreach (var force in sides)
                    if (force.Side!=Viewer) best=Mathf.Max(best,Score(force.Side));
                return best;
            }
        }
        public int TownWinner() => Town.Winner(TownScores,Rules.TownTarget,out _);
        internal (int winner,int seconds) TownForecast(Span<int> rates,bool projectExpiry=true) =>
            Town.Forecast(towns,Rules.TownTarget,TownScores,rates,projectExpiry);

        void ScoreTowns()
        {
            foreach (var town in towns)
            {
                var previous=(town.Owner,town.Contested,town.Scoring);
                town.Survey(ground);
                town.Sample(people);
                if (town.Scoring!=0) ++townScores[MatchRules.IndexOf(town.Scoring)];
                string report=town.Report(Ticks,previous,Rules.TeamCount>2);
                if (report==null) continue;
                foreach (var force in sides)
                    Desk(force.Side).LogAt(Ticks,report,town.Contested || previous.Owner==force.Side && town.Scoring==0,town.Center);
            }
            int winner=TownForecast(stackalloc int[Rules.TeamCount],projectExpiry:false).winner;
            foreach (var force in sides)
                if (Planner(force) is Commander planner) planner.ForecastWinner=winner;
        }
    }
}
