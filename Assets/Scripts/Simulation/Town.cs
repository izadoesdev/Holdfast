using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Public flags never expose headcounts or who is standing guard.
    public sealed class Town
    {
        public const int Radius=20, Seconds=20, Grace=45;
        public const int Short=2400, Medium=3600, Standard=4500, Long=5400;

        // Home, flank, shared ridge, flank, home. TownChecks measures the
        // paired walking routes on each map, including detours around obstacles.
        static readonly (string name,Vector2 point)[] Alder =
        {
            ("Ferry",new Vector2(114,266)),
            ("Bellmarket",new Vector2(158,102)),
            ("Crossroads",new Vector2(322,252)),
            ("Granary",new Vector2(482,394)),
            ("East Mill",new Vector2(514,230))
        };
        static readonly (string name,Vector2 point)[] Frostmill =
        {
            ("Station",new Vector2(156,162)),
            ("Quarry",new Vector2(448,88)),
            ("Ridge Pass",new Vector2(312,246)),
            ("Narrows",new Vector2(193.5f,381.5f)),
            ("Ironworks",new Vector2(479,339))
        };
        static readonly (string name,Vector2 point)[] DryHollow =
        {
            ("Hayfield",new(162,172)), ("South Bluff",new(362,89)), ("The Saddle",new(318,256)),
            ("North Bluff",new(280,419)), ("Windbreak",new(478,340))
        };
        static readonly (string name,Vector2 point)[] WhiteBasin =
        {
            ("High Shelf",new(225,330)), ("West Spur",new(108,156)), ("Ice Pan",new(320,256)),
            ("East Spur",new(530,356)), ("Low Shelf",new(415,182))
        };

        static readonly (string name,Vector2 point)[] RedSalt =
        {
            ("West Wells",new(284,266)), ("Quarry",new(395,794)), ("Salt Market",new(640,512)),
            ("Kilns",new(885,230)), ("East Gate",new(996,758))
        };

        internal static (string name,Vector2 point)[] District(Vale layout) => layout.Id switch
        {
            Siltline.District.DryHollow=>DryHollow,
            Siltline.District.WhiteBasin=>WhiteBasin,
            Siltline.District.RedSalt=>RedSalt,
            Siltline.District.Frostmill=>Frostmill,
            _=>Alder
        };

        public readonly string Name;
        public readonly Vector2 Center;
        public int Owner { get; private set; }
        public bool Contested { get; private set; }
        int claimSeconds, previousClaimant;
        internal int Claimant { get; private set; }
        public int Claim => Math.Sign(Claimant)*claimSeconds; // signed seconds for two-side replays
        public float Progress => claimSeconds/(float)Seconds;
        public int Scoring { get; private set; }
        public int VacantSeconds { get; private set; }
        // A lone challenger pauses the vacancy clock while taking control.
        internal bool Empty => VacantSeconds>0 && Scoring!=0;
        internal bool SecureFor(int side) => side!=0 && Owner==side && !Contested && Claimant==0 && VacantSeconds==0;
        internal bool Contains(Vector2 point) => (point-Center).sqrMagnitude<=Radius*Radius;
        internal bool Receding { get; private set; }
        internal int PhaseLeft => Receding ? claimSeconds : Seconds-claimSeconds;

        // Scoring is the last point paid. The next point includes a newly
        // captured flag, and excludes the last second before an empty flag lapses.
        internal int Income => VacantSeconds>=Grace ? 0 : Scoring!=0 ? Scoring :
            !Contested && Claimant==0 ? Owner : 0;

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

        // Project only public income. Recalculate at each empty flag's expiry
        // rather than assuming it will keep paying or predicting troop arrivals.
        internal static (int blue,int red,int winner,int seconds) Forecast(
            IReadOnlyList<Town> flags,int goal,int company,int rival)
        {
            Span<int> rates=stackalloc int[2];
            var (winner,seconds)=Forecast(flags,goal,stackalloc int[] {company,rival},rates);
            return (rates[0],rates[1],winner,seconds);
        }

        internal static (int winner,int seconds) Forecast(
            IReadOnlyList<Town> flags,int goal,ReadOnlySpan<int> scores,Span<int> income)
        {
            Span<int> points=stackalloc int[scores.Length], rates=stackalloc int[scores.Length];
            scores.CopyTo(points);
            int elapsed=0;
            while (true)
            {
                int span=int.MaxValue;
                rates.Clear();
                bool paying=false;
                for (int i=0;i<flags.Count;i++)
                {
                    var flag=flags[i];
                    int side=flag.Income;
                    if (side==0) continue;
                    if (flag.VacantSeconds>0)
                    {
                        int left=Grace-flag.VacantSeconds-elapsed;
                        if (left<=0) continue;
                        span=Mathf.Min(span,left);
                    }
                    ++rates[MatchRules.IndexOf(side)];
                    paying=true;
                }
                if (elapsed==0) rates.CopyTo(income);
                int winner=Winner(points,goal,out int high);
                if (winner!=0) return (winner,elapsed);
                if (!paying) return (0,0);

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

        // A parked district office can cover for the volunteers who leave.
        internal bool Called { get; private set; }
        internal bool CanRing => !Called && SecureFor(Owner);
        internal bool CanRingFor(int side) => Owner==side && CanRing;

        internal void CallVolunteers(bool keep)
        {
            Called=true;
            if (keep) return;
            previousHolder=Owner;
            Owner=Scoring=0;
            contestAt=-1;
        }

        internal bool Abandoned { get; private set; }

        internal Town(Battlefield map,int index)
        {
            var place=District(map.Layout)[index];
            Name=place.name;
            if (!map.Routes.NearestReachable(map.Yard,place.point,Travel.Foot,out Center,6))
                throw new InvalidOperationException("No shared town approach at "+Name);
            for (int i=1;i<map.Layout.Armies;i++)
            {
                int side=MatchRules.SideAt(i);
                if (!map.Routes.Reachable(map.Apron(side),Center,Travel.Foot))
                    throw new InvalidOperationException("No approach from "+MatchRules.TeamName(side)+" to "+Name);
            }
        }

        // One presence vote per side, even if a whole squad is inside a house.
        internal void Sample(List<Person> people)
        {
            int side=0;
            bool contested=false,defended=false;
            foreach (var p in people)
            {
                if (!p.Mobile || !p.Team.Stats.Human || p.Team.Side==0 || p.Team.Isolated || p.Team.Party>=0 ||
                    p.Duty==Duty.Evacuated || p.Recovered || !Contains(p.Position)) continue;
                contested|=side!=0 && p.Team.Side!=side;
                side=p.Team.Side;
                defended|=side==Owner;
                if (contested && (defended || VacantSeconds==0)) break;
            }
            Advance(side,contested,defended);
        }

        int previousHolder, contestAt=-1;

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
                    return Name+(Abandoned ? " left unoccupied" : " neutralized");
                }
                if (previousHolder==Owner) return holder+" reclaimed "+Name;
                return Name+" held by "+(teamNames ? holder : Owner==1 ? "company" : "residents");
            }
            // Warn on the first challenge, even just after capture, and again
            // if scoring resumed before the earlier claim fully receded.
            if (Owner!=0 && Scoring==0 && (previousClaimant==0 || previous.Scoring!=0))
                return Name+" / "+holder+" losing control";
            if (contestAt<0 || Scoring==0) return null;
            int duration=tick-contestAt;
            contestAt=-1;
            if (duration<Town.Seconds*Production.TicksPerSecond/2) return null;
            return holder+" held "+Name+" / scoring again";
        }

        internal void Advance(bool blue,bool red) =>
            Advance(blue ? 1 : red ? -1 : 0,blue && red,Owner==1 && blue || Owner==-1 && red);

        void Advance(int side,bool contested,bool defended)
        {
            previousClaimant=Claimant;
            Abandoned=Receding=false;
            Contested=contested;
            Scoring=0;
            // Only the flag's own side can renew it. A brief challenge pauses
            // scoring without buying the absent defenders another grace period.
            if (defended) VacantSeconds=0;
            if (Contested) return;
            bool challenging=side!=0 && side!=Owner;
            if (challenging && (claimSeconds==0 || Claimant==side))
            {
                Claimant=side;
                if (++claimSeconds<Seconds) return;
                Owner=Owner==0 ? side : 0;
                Claimant=claimSeconds=VacantSeconds=0;
                return; // first point comes after a full second of control
            }
            // A replacement attacker must erase the old claim. The owner
            // still cannot score or ring the bell while that attacker is here.
            if (claimSeconds>0) --claimSeconds;
            Receding=claimSeconds>0;
            if (claimSeconds==0) Claimant=challenging && Owner!=0 ? side : 0;
            if (challenging) return;
            if (Owner!=0 && side==0 && ++VacantSeconds>Grace)
            {
                Abandoned=true;
                Owner=Claimant=claimSeconds=VacantSeconds=0;
                Receding=false;
                return;
            }
            Scoring=Owner;
        }
    }

    public sealed partial class Skirmish
    {
        readonly Town[] towns=System.Array.Empty<Town>();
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
        internal (int winner,int seconds) TownForecast(Span<int> rates) =>
            Town.Forecast(towns,Rules.TownTarget,TownScores,rates);

        internal bool BusAt(Town town)
        {
            foreach (var vehicle in vehicles)
                if (vehicle.Team.Side==town.Owner && vehicle.BusDeployed && town.Contains(vehicle.Position)) return true;
            return false;
        }

        internal string RingBell(int index,bool requireBus=false,int side=1)
        {
            var force=Of(side);
            if (Winner!=0 || !force.FreeTowns || (uint)index>=towns.Length || !towns[index].CanRingFor(side))
                return "No volunteers available";
            var town=towns[index];
            bool keep=BusAt(town);
            // A delayed co-op order must never surrender a flag the player chose to keep.
            if (requireBus && !keep) return "Command bus has left the flag";
            town.CallVolunteers(keep);
            int count=DeliverySchedule.FirstRecruits;
            force.VolunteersDue+=count;
            string result=keep ? "held by the district office" : "released";
            Desk(side).LogAt(Ticks,$"{town.Name} {result} / {count} volunteers on the next delivery",position:town.Center);
            if (!keep)
                foreach (var other in sides)
                    if (other!=force) Desk(other.Side).LogAt(Ticks,town.Name+" neutralized",position:town.Center);
            return null;
        }

        void ScoreTowns()
        {
            foreach (var town in towns)
            {
                var previous=(town.Owner,town.Contested,town.Scoring);
                town.Sample(people);
                if (town.Scoring!=0) ++townScores[MatchRules.IndexOf(town.Scoring)];
                string report=town.Report(Ticks,previous,Rules.TeamCount>2);
                if (report==null) continue;
                foreach (var force in sides)
                    Desk(force.Side).LogAt(Ticks,report,town.Contested || previous.Owner==force.Side && town.Scoring==0,town.Center);
            }
            int winner=TownForecast(stackalloc int[Rules.TeamCount]).winner;
            foreach (var force in sides)
                if (Planner(force) is Commander planner) planner.ForecastWinner=winner;
        }
    }
}
