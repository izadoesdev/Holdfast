using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The flag and score are public. Who holds a street is known only to those who have seen it.
    public sealed partial class Town
    {
        // Broad-phase search bound only. BlockAt defines the playable territory.
        public const int SearchRadius=75;
        internal bool OnOuterStreet(int block,Vector2 at) =>
            (at-OuterPost(block)).sqrMagnitude<(at-BlockCenter(block)).sqrMagnitude;
        public const int Seconds=20, Grace=45;
        internal const int FrontBlocks=2;
        internal const string CaptureRule="Hold 2 blocks to take a town. Behind your lines 1 is enough.";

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
        public int VacantSeconds => Live.VacantSeconds;
        internal bool Abandoned { get; private set; }
        internal bool Empty => Live.Empty;
        internal bool SecureFor(int side) => Live.SecureFor(side);

        BlockState Phase => Live.Claim;
        internal int Claimant => Phase?.Claimant ?? 0;
        public int Claim => Phase?.Claim ?? 0;
        internal bool Receding => Phase?.Receding ?? false;
        internal int PhaseLeft => Phase?.PhaseLeft ?? Seconds;

        internal bool RouteHeld => Array.Exists(control,static block=>block.Income==1);

        internal int Held(int side) => Live.Held(side);

        internal int FriendlyGround { get; private set; }
        internal int EnemyGround { get; private set; }

        // Why one block is no longer enough, for the call and the label: the enemy, or else a way in nobody covers.
        internal string SecondBlockReason(int side) =>
            ((FriendlyGround|EnemyGround)&(1<<MatchRules.IndexOf(side)))==0 ? "open approach" : "enemy near";

        internal void Survey(ControlHistory[] armies)
        {
            FriendlyGround=EnemyGround=0;
            for (int i=0;i<armies.Length;i++)
            {
                int bit=1<<MatchRules.IndexOf(layout.Alliance(MatchRules.SideAt(i)));
                if (Surrounded(armies[i])) FriendlyGround|=bit;
                if (Disputed(armies[i])) EnemyGround|=bit;
            }
        }

        internal int RequiredBlocks(int side,int forecast=-1) => Live.Required(side,forecast);

        int Leader(ReadOnlySpan<int> blocks,out int most,int forecast=-1)
        {
            int side=Winner(blocks,1,out most);
            return most>=FrontBlocks || side!=0 && RequiredBlocks(side,forecast)==1 ? side : 0;
        }

        internal static int Winner(ReadOnlySpan<int> scores,int goal,out int high) =>
            MatchRules.SideAt(LeadingIndex(scores,goal,out high));

        static int LeadingIndex(ReadOnlySpan<int> scores,int goal,out int high)
        {
            high=-1;
            int leader=-1;
            for (int i=0;i<scores.Length;i++)
            {
                if (scores[i]<high) continue;
                leader=scores[i]==high ? -1 : i;
                high=scores[i];
            }
            return high>=goal ? leader : -1;
        }

        readonly Vale layout;

        internal Town(Battlefield map,int index,bool gate=false)
        {
            layout=map.Layout;
            goals=gate ? 0b0110 : AllBlocks;
            var place=map.Layout.towns[index];
            Index=index;
            Name=place.name;
            if (!map.Routes.NearestReachable(map.Yard,place.point,Travel.Foot,out Center,6))
                throw new InvalidOperationException("No shared town approach at "+Name);
            InitBlocks(map,index);
            if (gate) Exits=ExitGround();
            for (int i=0;i<BlockCount;i++) control[i]=new BlockState();
            for (int i=1;i<map.Layout.Armies;i++)
            {
                int side=MatchRules.SideAt(i);
                if (!map.Routes.Reachable(map.Apron(side),Center,Travel.Foot))
                    throw new InvalidOperationException("No approach from "+side+" to "+Name);
            }
        }

        internal struct Presence
        {
            internal int Side;
            internal bool Contested, Defended, Pressing;

            internal void Add(int side,BlockState block)
            {
                Contested|=Side!=0 && Side!=side;
                Side=side;
                Defended|=side==block.Owner;
                Pressing|=side==block.Claimant;
            }
        }

        static bool CanHold(Profile stats,int party) => stats.Human && !stats.Unarmed && party<0;

        internal static bool CanHold(Person p) => p.Mobile && p.Grounded && p.Health==Condition.Fit &&
            CanHold(p.Team.Stats,p.Team.Party) && p.Team.Side!=0 && !p.Team.Isolated &&
            p.Duty!=Duty.Evacuated && !p.Recovered;

        // How many he counts for on the ground: one fit soldier on foot, or a vehicle's able crew while one of its weapons
        // can still fire. A truck without a weapon holds nothing.
        internal static int Guards(Person p) => p.Team.Stats.Human ? CanHold(p) ? 1 : 0 :
            p.Mobile && p.Grounded && p.Team.Side!=0 && !p.Team.Isolated ? AbleCrew(p.Team.Vehicle,p.Range,p.Ammo,p.Crew,p.Team.CrewSize) : 0;

        static int Guards(Group g,in PersonReport p,int tick) => tick-p.At is <0 or >=CommandPost.Expiry ? 0 :
            g.Stats.Human ? CanHold(p) ? 1 : 0 :
            p.OnField && p.Capable && p.FlightHeight==0 ? AbleCrew(g.Vehicle,p.WeaponRange,p.Ammo,p.Crew,g.CrewSize) : 0;

        // Whether it can take and hold ground at all, wherever it is now.
        internal static bool Holds(Group g,int tick)
        {
            if (!g.Commandable || g.Stats.Unarmed || g.Party>=0) return false;
            foreach (ref readonly var p in g.Reports) if (Guards(g,p,tick)>0) return true;
            return false;
        }

        static int AbleCrew(VehicleSpec hull,float range,int rounds,VehicleCrew crew,int seats) =>
            hull==null || range<=0 || rounds==0 && hull.Secondary.Length==0 ? 0 : seats-crew.Wounded;

        internal const int MinimumGuard=2;
        // Two fit soldiers can take the assigned street before the rest cross. Until then the sign stays with the leader.
        // Should he stand outside or alone, it stays where most of the others are. An even split counts nowhere.
        int HeldBlock(ReadOnlySpan<int> counts,Intent? order,Vector2 destination,Vector2 leader)
        {
            int post=order is Intent.Move or Intent.Garrison ? BlockAt(destination) : -1;
            if (post>=0 && counts[post]>=MinimumGuard) return post;
            post=BlockAt(leader);
            if (post>=0 && counts[post]>=MinimumGuard) return post;
            return LeadingIndex(counts,MinimumGuard,out _);
        }

        internal static bool CanHold(in PersonReport p) => p.OnField && p.FlightHeight==0 && p.Condition==Condition.Fit;

        internal static bool CanHold(Group g,in PersonReport p,int tick) => CanHold(g.Stats,g.Party) &&
            g.Ready && tick-p.At is >=0 and <CommandPost.Expiry && CanHold(p);

        // The commander and player can only place the section from fresh roll calls.
        internal int HeldBlock(Group g,int tick,out bool marching)
        {
            marching=false;
            var reports=g.Reports;
            if (g.Party>=0 || reports.Length==0) return -1;
            ref readonly var leader=ref reports[g.LeaderSlot];
            if (!leader.CanReport || tick-leader.At is <0 or >=CommandPost.Expiry) return -1;
            Span<int> counts=stackalloc int[BlockCount];
            counts.Clear();
            foreach (ref readonly var p in reports)
            {
                int guards=Guards(g,p,tick);
                if (guards==0) continue;
                // Whoever runs for cover or to a comrade here isn't leaving.
                if (p.EnRoute && p.Duty is not (Duty.Carrying or Duty.Assisting or Duty.SeekingShelter)) marching=true;
                int block=BlockAt(p.Position);
                if (block>=0) counts[block]+=guards;
            }
            return HeldBlock(counts,g.Pending ? null : g.Order,g.Destination,leader.Position);
        }

        internal void Sample(List<Person> roster)
        {
            Span<Presence> votes=stackalloc Presence[BlockCount];
            Span<int> counts=stackalloc int[BlockCount];
            votes.Clear();
            foreach (var member in roster)
            {
                // Every section has one slot zero in the roster, even after a death or handover.
                if (member.Slot!=0) continue;
                var team=member.Team;
                counts.Clear();
                int present=0;
                foreach (var p in team.People)
                {
                    int block=BlockAt(p.Position);
                    if (!IsGoal(block)) continue;
                    int guards=Guards(p);
                    counts[block]+=guards;
                    present+=guards;
                }
                if (present<MinimumGuard) continue;
                int post=HeldBlock(counts,team.Accepted.Kind,team.Destination,team.Position);
                if (post>=0) votes[post].Add(team.Alliance,control[post]);
            }
            Advance(votes);
        }

        // Existing two-army scenarios put one section in each of two blocks.
        internal void Advance(bool blue,bool red)
        {
            Span<Presence> votes=stackalloc Presence[BlockCount];
            votes.Clear();
            for (int i=0;i<FrontBlocks;i++)
            {
                if (blue) votes[i].Add(1,control[i]);
                if (red) votes[i].Add(-1,control[i]);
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
        }

        int previousClaimant, previousHolder, contestAt=-1;

        // Use only public changes. Brief interruptions need no second radio call.
        internal (DeskUpdate kind,string text) Report(int tick,(int Owner,bool Contested,int Scoring) previous,MatchRules rules)
        {
            if (Contested)
            {
                if (previous.Contested) return default;
                contestAt=tick;
                return (DeskUpdate.Contested,Name+" contested");
            }
            string Holder() => rules.AllianceName(Owner);
            if (Owner!=previous.Owner)
            {
                contestAt=-1;
                if (Owner==0)
                {
                    previousHolder=previous.Owner;
                    if (Held(previous.Owner)==1 && RequiredBlocks(previous.Owner)>1)
                        return (DeskUpdate.NeedBlock,Name+" needs a second block");
                    return (Abandoned ? DeskUpdate.Unoccupied : DeskUpdate.Neutral,Name+(Abandoned ? " left unoccupied" : " neutralized"));
                }
                if (previousHolder==Owner) return (DeskUpdate.Retaken,Name+" reclaimed by "+Holder());
                return (DeskUpdate.Taken,Name+" held by "+Holder());
            }
            // Warn on the first challenge, even just after capture, and again
            // if scoring resumed before the earlier claim fully receded.
            if (Owner!=0 && Claimant!=0 && Scoring==0 && (previousClaimant==0 || previous.Scoring!=0))
                return (DeskUpdate.Losing,Name+" / "+Holder()+" losing control");
            if (contestAt<0 || Scoring==0) return default;
            int duration=tick-contestAt;
            contestAt=-1;
            if (duration<Town.Seconds*Production.TicksPerSecond/2) return default;
            return (DeskUpdate.Info,Holder()+" held "+Name+" / scoring again");
        }

        internal sealed record BlockState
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
            internal int ExpiresIn(int elapsed) => VacantSeconds>0 ? Grace-VacantSeconds-elapsed : int.MaxValue;
            internal bool Abandoned { get; private set; }
            internal bool Receding { get; private set; }
            internal int PhaseLeft => Receding ? claimSeconds : Seconds-claimSeconds;
            internal bool Empty => VacantSeconds>0 && Scoring!=0;

            // Scoring was paid this second. Income includes a new capture
            // and excludes an empty block that just paid its last point.
            internal int Income => ExpiresIn(0)<=0 ? 0 : Scoring!=0 ? Scoring :
                !Contested && Claimant==0 ? Owner : 0;

            internal void Advance(Presence vote)
            {
                // Relief stops the countdown immediately. Each full second
                // between uncontested guard samples earns one second back.
                if (guarded && !Contested && vote.Defended && !vote.Contested && GraceUsed>0) --GraceUsed;
                guarded=vote.Defended;
                Abandoned=Receding=false;
                Contested=vote.Contested;
                Scoring=0;
                // Rival attackers can hold each other up. Defenders push a
                // claim back, and a fight never preserves an absent army's claim.
                if (Contested && vote.Pressing && !guarded) return;
                int side=vote.Side;
                bool challenging=!Contested && side!=0 && side!=Owner;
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

        // A blocked post can move within its street, never onto a different objective.
        internal Vector2 StreetPost(Group g,Town town,int block,bool outer)
        {
            var post=outer ? town.OuterPost(block) : town.BlockCenter(block);
            if (Map.Routes.Reachable(g.Position,post,g.Stats.Travel)) return post;
            return Map.Routes.NearestReachable(g.Position,post,g.Stats.Travel,out var at,2*Town.SearchRadius,
                p=>town.BlockAt(p)==block && (!outer || town.OnOuterStreet(block,p))) ? at : default;
        }
        // What a battle can be about: a town or the route through it, an exit of the gate, a group on its way home, a base.
        internal enum Stake : byte { Town, Exit, Group, Base }

        // For the debrief only. From this tick on the owner has it, or nobody. A town's scoring may pause without a change of owner.
        // It happened at a town, at a base, in an exit, or wherever a truck with its group was at that moment.
        internal readonly struct Change
        {
            internal readonly Stake What;
            internal readonly int Tick, Side, Index, Owner, Scoring, Previous;
            internal readonly Vector2 At;
            internal readonly IReadOnlyList<int> Scores;

            // Each army numbers its own bases. Everything else is there once.
            internal Change(int tick,Stake what,int index,int owner,Vector2 at,int side=0) : this() =>
                (Tick,What,Index,Owner,At,Side)=(tick,what,index,owner,at,side);

            internal Change(int tick,Town town,int[] scores,int previous=0) : this(tick,Stake.Town,town.Index,town.Owner,town.Center) =>
                (Scoring,Scores,Previous)=(town.Scoring,scores,previous);
        }

        readonly List<Change> changes=new();
        internal IReadOnlyList<Change> Changes => Winner==0 ? Array.Empty<Change>() : changes;
        void Changed(Stake what,int index,int owner,Vector2 at,int side=0) => changes.Add(new Change(Ticks,what,index,owner,at,side));

        // Every army looks at every post once a second, one army at one town per tick.
        void WatchStreets()
        {
            const int beat=Production.TicksPerSecond;
            for (int i=Ticks%beat;i<towns.Length*drawn.Length;i+=beat) Watch(towns[i/drawn.Length],drawn[i%drawn.Length].Side);
        }

        internal void Watch(Town town,int side)
        {
            var known=town.Known(side);
            known.Hear(this);
            for (int i=0;i<Town.BlockCount;i++)
            {
                var post=town.BlockCenter(i);
                var lookout=Lookout(side,post,known.Lookouts[i]);
                if (lookout!=null || AirObserves(side,post,Map.Elevation(post)+ObservationHeight,out lookout))
                    known.See(i,town.Block(i),lookout,Ticks);
            }
        }

        internal const float ObservationHeight=2;
        // Somebody of that army with the point in view. Whoever had it last is asked first.
        Person Lookout(int side,Vector2 at,Person last=null,Section guarding=null)
        {
            if (last!=null && Watches(last)) return last;
            foreach (var team in Allies(side))
            {
                if (team.Isolated || team.Safe) continue;
                foreach (var p in team.People) if (Watches(p)) return p;
            }
            return null;

            bool Watches(Person p) => p.Mobile && !p.Team.Isolated &&
                (guarding==null || p.Team!=guarding && p.Team.Stats.Human && !p.TravelPending && p.Ammo>0) &&
                new Look(p,Ticks,true).Sees(Map,at,ObservationHeight);
        }
    }
}
