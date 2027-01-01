using System;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // The number of a mode in saves and in the lobby. Its place in the table below.
    public enum BattleMode { Conquest, Holdout, Breakthrough, TownControl, Playground }

    public sealed partial class Skirmish
    {
        // What sets one kind of battle apart from the others: how it is set up, scored and won, and what it says of itself.
        // Each kind stands in a file of its own. This is the only list of them.
        internal abstract class Contest
        {
            static readonly Contest[] all=Complete(new Conquest(),new Holdout(),new Breakthrough(),new TownControl(),new Playground());
            static Contest[] Complete(params Contest[] rows) => rows.Length==Enum.GetValues(typeof(BattleMode)).Length ? rows :
                throw new InvalidOperationException("Mode without a row");
            // A number from a packet may be no mode at all.
            internal static Contest Of(BattleMode mode) => (uint)mode<all.Length ? all[(int)mode] : null;

            internal abstract string Title { get; }
            internal virtual int DefaultMinutes => 15;
            // Fought against the clock, by one attacker and one defender.
            internal virtual bool Timed => false;
            // The first base of an army can't be taken.
            internal virtual bool ProtectedYards => true;
            // Won by the points that towns give.
            internal virtual bool Towns => false;
            // No change of hands tells where it was lost: nothing changes hands but the end. The dearest fight does.
            internal virtual bool TurnsOnFight => false;
            // Played alone, without an end, a price or a hidden enemy.
            internal virtual bool Sandbox => false;

            internal virtual int OpeningSquads(in MatchRules rules,int side) => rules.Share(side,2);

            // The towns of the land that count, and whether the last of them is the way out.
            internal virtual int FirstTown => 0;
            internal virtual int TownCount(int inLand) => inLand-FirstTown;
            internal virtual bool EndsAtGate => false;
            // Groups wait in a town to be fetched by truck.
            internal virtual bool Pickup => false;

            // In a sentence each: what to do, how that works, what to order first, and a number worth knowing.
            internal abstract string Objective(in MatchRules rules,int side,Vale layout);
            internal abstract string Detail(in MatchRules rules,int side,Vale layout);
            internal abstract string FirstOrder(int side,Vale layout);
            internal abstract string Tip(int side);
            // How a battle for points is won. At the first goal the towns count too, at the last one the points alone.
            internal virtual (string first,string last) Goals(int target) => (null,null);
            internal virtual string OpeningReport(in MatchRules rules,int side,Vale layout) => Objective(rules,side,layout);

            // Where an army goes first, if the battle is for ground.
            internal virtual Vector2? Approach(Skirmish game,int side) => null;
            // Whether two full armies open with a gun vehicle, and with a launcher team against the other one's.
            internal virtual bool Carrier(Vale layout) => false;
            internal virtual bool Launcher(Vale layout) => false;

            // Everybody starts at the army's own base. Where they go first is up to whoever leads it.
            internal virtual void Deploy(Skirmish game,Force f,int lines)
                => DeployYard(game,f,lines,null);

            internal static System.Collections.Generic.IEnumerable<Role> OpeningYard(MatchRules rules,Vale layout,int side,int lines)
            {
                for (int i=0;i<lines;i++) yield return Role.Line;
                yield return Role.Hauler;
                yield return Role.Mole;
                if (rules.OpeningCarrier(layout,side)) yield return Role.IFV;
                if (rules.OpeningLauncher(layout,side)) yield return Role.AntiArmor;
            }

            // The army each commander's habit asks for, under its name. Ready armies and the computer's openings draw on it.
            internal static (string name,Profile[] units) HabitYard(Commander.Habit habit,Role lightTransport)
            {
                var line=Profile.Find(Role.Line);
                var guard=Profile.Find(Role.Guard);
                var truck=Profile.Find(Role.Hauler);
                var transport=Profile.Find(lightTransport);
                return habit switch
                {
                    Commander.Habit.Voss=>("Armour",new[]{line,Profile.Find(Role.Tank),Profile.Find(Role.IFV),guard,truck,Profile.Find(Role.Engineer)}),
                    Commander.Habit.Haddad=>("Flank",new[]{line,Profile.Find(Role.Scout),transport,Profile.LinePair,truck,Profile.Find(Role.IFV),Profile.Find(Role.AntiArmor)}),
                    Commander.Habit.Nadir=>("Raid",new[]{Profile.Find(Role.Specialist),Profile.Find(Role.Scout),transport,Profile.GuardSingle,truck,Profile.Find(Role.Sniper)}),
                    _=>("Dig in",new[]{guard,Profile.Find(Role.Mole),Profile.Find(Role.Engineer),Profile.LinePair,Profile.Find(Role.Mortar),Profile.Find(Role.AntiArmor),truck})
                };
            }

            internal static void DeployYard(Skirmish game,Force f,int lines,Town held)
                => DeployYard(game,f,OpeningYard(game.Rules,game.Map.Layout,f.Side,lines).Select(Profile.Find),held);
            internal static void DeployYard(Skirmish game,Force f,System.Collections.Generic.IEnumerable<Profile> units,Town held)
            {
                Vector2? bay=game.FindBay(f,Role.Hauler,out var first,front:game.Front(f)) ? first : null;
                int block=0;
                foreach (var unit in units)
                    game.Muster(f,unit,unit.Family==Role.Line ? held?.BlockCenter(block++) : null,
                        bay:unit.Family is Role.Line or Role.Mole ? bay : null,returning:false);
            }

            // The computer's review for an army. A mode that asks more of it than towns or bases says so here.
            internal virtual void Plan(Skirmish game,Commander planner,Force force,CommandPost desk,bool periodic) =>
                planner.Think(desk,game.Ticks,periodic);

            // Everybody stands where the battle starts.
            internal virtual void Begin(Skirmish game) {}
            // Once a second: counts what was won and says whether the battle is over.
            internal abstract Ending Settle(Skirmish game);
            // What an army has to show for the battle. Nothing for one that only has to stop the other.
            internal abstract string ScoreName { get; }
            internal abstract int? Score(Skirmish game,int side);
            // Where a number says little.
            internal virtual string ScoreWord(int score) => null;
            // Afterwards: which town of the land it was decided at, and whether this change decided it.
            internal virtual int DecidedAt(Skirmish game) => 0;
            internal virtual bool Decided(Skirmish game,in Change change) => false;
            // And in two lines what decided it and what came of it. The page says who a side is to its reader and how it writes a time.
            internal abstract (string,string) Story(Skirmish game,BattleReport report,Func<int,string> who,Func<int,string> at);
            internal static string Open(string who) => char.ToUpperInvariant(who[0])+who.Substring(1);

            // What only this kind of battle keeps, for the comparison over the network.
            internal virtual void Compare(Skirmish game,ref LanHash h) {}
        }

        // The third truck brings a tank's crew and stores to an army that opened with the carrier.
        void Reinforce(Force f)
        {
#if UNITY_EDITOR
            if (stagedEncounter) return;
#endif
            if (f.Inbound.Deliveries!=3 || !Rules.OpeningCarrier(Map.Layout,f.Side)) return;
            const Role role=Role.Tank;
            var unit=Profile.Roster[(int)role];
            // The attached crew and stores stay available if the yard has no room for the order.
            f.Supplies+=f.UnitCost(role);
            f.Personnel+=f.UnitPersonnel(role);
            var order=Purchase(f,unit);
            if (order.Success) f.Queue[^1].Reinforcement=true;
            else Desk(f.Side).LogAt(Ticks,DeskUpdate.Info,
                $"Supplies for a {f.UnitName(unit)} have arrived / {order.Error}");
        }

        // Vehicles start facing the front, and the squads leave the truck its
        // bay, so neither side's first trip begins with a turn round the depot.
        Vector2 Front(Force f) => (Map.Layout.Middle-f.Yard).normalized;

        void Deploy(Force f,Role role,Vector2? muster=null,Vector2? screenFrom=null,Vector2? bay=null)
        {
            Muster(f,Profile.Find(role),muster,screenFrom,bay,false);
        }

        internal Section Muster(Force f,Profile stats,Vector2? muster=null,Vector2? screenFrom=null,Vector2? bay=null,bool returning=true,
            int vacant=0,int wounded=0)
        {
            var role=stats.Family;
            var front=Front(f);
            // A forward muster can be in the river or inside a block. Work back towards
            // the depot by one search radius at a time, keeping the patrol as far out as possible.
            Vector2 at;
            while (!FindBay(f,role,out at,muster,front,bay,screenFrom,returning && !muster.HasValue))
            {
                if (muster==null || muster.Value==f.Depot.Position)
                    throw new InvalidOperationException($"No clear starting space for {role} at {f.Sites[0].Name}");
                muster=Vector2.MoveTowards(muster.Value,f.Depot.Position,BayRadius(BaySamples-1));
            }
            return Add(f.Side,stats,NextCall(f,role,stats),at,yardFront:muster.HasValue && stats.Human ? default : front,vacant:vacant,wounded:wounded);
        }

        // Regroup gives the rival time to move the opening patrol into the nearest town and dig across its approach.
        void DigIn(Force f,Action<Skirmish,Force,Town> deploy)
        {
            var town=towns[0];
            foreach (var next in towns)
                if (DistanceSquared(next.Center,f.Yard)<DistanceSquared(town.Center,f.Yard)) town=next;
            if (deploy==null) Contest.DeployYard(this,f,Rules.OpeningSquads(f.Side),town);
            else deploy(this,f,town);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            for (int block=0;block<Town.BlockCount;block++)
            {
                var at=town.BlockCenter(block);
                var wing=Vector2.Perpendicular((Company.Yard-at).normalized)*(Commander.TrenchSpan*.5f);
                if (PathError(f,Works.Trench,new(){at-wing,at+wing})!=null) continue;
                Map.Dig(at-wing,at+wing,side:f.Side);
                return;
            }
            throw new InvalidOperationException("No clear trench in "+town.Name);
        }

        // The player gives the battle up. The army against him that stands best has won it.
        internal void Concede(int side)
        {
            winningSide=Enumerable.Range(0,Rules.Parties).Select(MatchRules.SideAt).Where(other=>Hostile(other,side))
                .OrderByDescending(other=>Rules.Contest.Score(this,other) ?? 0).First();
            Result=Ending.GaveUp;
            Over();
        }

        // The battle is won by this side, or by nobody yet.
        Ending Won(int side,Ending byCompany,Ending byOthers)
        {
            winningSide=side;
            return side==0 ? Ending.None : side==1 ? byCompany : byOthers;
        }
    }
}
