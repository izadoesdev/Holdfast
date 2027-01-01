using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // What the battle came to, for every army alike. Built once, after the result is final.
    internal sealed class BattleReport
    {
        // What one soldier or the crew of one vehicle did.
        internal sealed class Record
        {
            internal readonly BattleActor Actor;
            internal readonly int Kills, Saved, Destroyed;
            // One phrase for each kind of deed, all of them in one line, and what the vehicles were.
            internal readonly string[] Deeds;
            internal readonly string Targets;
            internal int Total => Kills+Saved+Destroyed;

            internal Record(IEnumerable<BattleEvent> entries)
            {
                Actor=entries.First().Actor;
                var wrecks=new Dictionary<string,int>();
                foreach (var entry in entries)
                {
                    switch (entry.Kind)
                    {
                        case BattleOutcome.Killed: ++Kills; break;
                        case BattleOutcome.Saved: ++Saved; break;
                        case BattleOutcome.VehicleDestroyed:
                            ++Destroyed;
                            string model=entry.Victim.Model;
                            wrecks.TryGetValue(model,out int count);
                            wrecks[model]=count+1;
                            break;
                    }
                }
                static string Count(int n,string one,string many) => n==0 ? null : $"{n} {(n==1 ? one : many)}";
                Deeds=new[] { Count(Kills,"kill","kills"),Count(Saved,"saved","saved"),Count(Destroyed,"vehicle","vehicles") }
                    .Where(deed=>deed!=null).ToArray();
                Targets=string.Join(" · ",wrecks.Select(p=>p.Value==1 ? p.Key : $"{p.Key} ×{p.Value}"));
            }
        }

        internal sealed class Army
        {
            // What the mode is won by: points, bases, groups brought home or an occupied exit.
            // Null for the army that only had to stop the other one.
            internal readonly int? Score;
            // A pair has its points and its towns together.
            internal readonly int Side, Party, Towns, Lost, Vehicles, Trucks;
            // Hostile hulls this army finished through the side or the rear.
            internal readonly int Flanked;
            internal readonly Record Soldier, Vehicle;
            internal readonly string Leader, Plan;

            internal Army(Skirmish game,int side,BattleEvent[] deeds)
            {
                Side=side;
                Party=game.Rules.Alliance(side);
                Score=game.Rules.Contest.Score(game,side);
                var (ai,name)=game.NamedCommander(game.Of(side));
                if (ai!=null)
                {
                    Leader=name;
                    string habit=!Commander.Shows(ai.Style,game.Rules.Mode) ? null : ai.Style switch
                    {
                        Commander.Habit.Voss => "Favours armoured escorts",
                        Commander.Habit.Haddad => "Favours wide flanks",
                        Commander.Habit.Nadir => "Favours raids on outposts",
                        _ => "Favours the central crossing"
                    };
                    // A preference is no evidence of an attack. Only describe a recorded plan.
                    string attempt=null;
                    if (game.Rules.Towns && game.Ticks>0 && ai.OpeningTown>=0)
                        attempt="Targeted "+game.Towns[ai.OpeningTown].Name+" first";
                    else if (ai.Operations.FindLast(op=>op.Groups>0) is Operation op)
                        attempt=op.Kind switch
                        {
                            Approach.Flank => "Planned a flank",
                            Approach.Advance => "Planned an advance",
                            Approach.Stop => "Aimed for a staging point",
                            _ => "Planned to engage en route"
                        };
                    Plan=name+(Party==game.Winner ? " won" : " lost")+(attempt==null ? "" : " · "+attempt)+
                        (habit==null ? "" : " · "+habit);
                }
                foreach (var town in game.Towns) if (town.Owner==Party) ++Towns;
                // What happened, not what had been reported by then: the last losses are never radioed in.
                foreach (var e in game.BattleEvents)
                {
                    if (e.Victim.Side!=side) continue;
                    if (e.Kind==BattleOutcome.Killed) ++Lost;
                    else if (e.Kind==BattleOutcome.VehicleDestroyed) ++Vehicles;
                }
                Trucks=game.Of(side).Inbound.Deliveries;
                foreach (var e in deeds)
                    if (e.Actor.Side==side && e.Kind==BattleOutcome.VehicleDestroyed && e.Face is not (null or "front")) ++Flanked;

                var own=deeds.Where(e=>e.Actor.Side==side).ToLookup(e=>Profile.Roster[(int)e.Actor.Role.Value].Human);
                Soldier=Best(own[true].GroupBy(e=>e.Actor.Key));
                Vehicle=Best(own[false].GroupBy(e=>e.Actor.Unit));
            }

            // Equal totals keep the order of the first recorded action on every computer.
            static Record Best(IEnumerable<IEnumerable<BattleEvent>> each) =>
                each.Select(entries=>new Record(entries)).OrderByDescending(r=>r.Total).FirstOrDefault();
        }

        // Something the battle was about went from one army to another. Without a new owner nobody has it.
        internal readonly struct Handover
        {
            internal readonly Skirmish.Change Change;
            internal readonly int Before;
            internal Skirmish.Stake What => Change.What;
            internal int Tick => Change.Tick;
            internal int Side => Change.Side;
            internal int Index => Change.Index;
            internal int Owner => Change.Owner;
            internal Vector2 At => Change.At;
            internal IReadOnlyList<int> Scores => Change.Scores;

            internal Handover(in Skirmish.Change change,int before) => (Change,Before)=(change,before);
        }

        // A unit that hit a man or a hull of another one, and whether that was the end of the hull. An aircraft is no unit.
        internal readonly struct Hit
        {
            internal readonly int Tick;
            internal readonly (int side,int unit) By, On;
            internal readonly bool Hull;

            internal Hit(in BattleEvent e) => (Tick,By,On,Hull)=
                (e.Tick,(e.Actor.Side,e.Actor.Unit),(e.Victim.Side,e.Victim.Unit),e.Kind==BattleOutcome.VehicleDestroyed);
        }

        const int Second=Production.TicksPerSecond;

        // Everybody who could win, each army for itself or a pair together, and the armies in the same order.
        internal readonly int Winner,End;
        internal readonly List<(int tick,Vector2 at,int side,string name,bool lost,string cause)> Marks=new();
        // The viewer's dead, in the order they fell. Whoever bled out keeps the one who hit him.
        internal readonly (BattleEvent entry,string cause)[] Fallen;
        internal readonly int[] Parties;
        internal readonly Army[] Armies;
        internal readonly List<Handover> Handovers;
        internal readonly List<Hit> Hits=new();
        // The points of all parties whenever they began to come faster or slower, from nothing to the end.
        internal readonly List<(int tick,IReadOnlyList<int> scores)> Curve=new();
        // The handover that decided the battle, and whether every other party scored less from then on.
        internal readonly int Turn=-1;
        internal readonly bool Fastest=true;
        // It ended the battle at once: the winner was in front with enough points and lacked only the most towns.
        internal readonly bool Sealed;
        // The minute that cost the loser the most against the winner, where the mode turns on a fight: its last loss,
        // and the dearest thing the loser lost in it.
        internal readonly (int tick,BattleEvent dearest)? Fight;
        // When and where the battle turned, and what the buttons that lead there ask for.
        internal (int tick,Vector2 at)? Turned => Fight is { } fight ? (fight.tick,fight.dearest.At) :
            Turn>=0 ? (Handovers[Turn].Tick,Handovers[Turn].At) : null;
        internal int TurnId => Fight!=null ? ByFight : Turn;
        internal const int ByFight=-2;
        // The town where it was decided. A headquarters lies outside the towns, so there it is the nearest one.
        internal readonly int Town;

        internal static bool Deed(Skirmish game,BattleEvent e) => e.Actor.Unit>=0 && e.Actor.Key>=0 &&
            e.Actor.Role.HasValue && e.Kind!=BattleOutcome.Wounded &&
            (e.Kind==BattleOutcome.Saved)!=game.Rules.Hostile(e.Actor.Side,e.Victim.Side);

        internal BattleReport(Skirmish game)
        {
            if (game.Winner==0) throw new System.InvalidOperationException("The battle is still in progress.");
            (Winner,End)=(game.Winner,game.Ticks);
            // The score graph filters short changes. The replay keeps even a street fight
            // that turned the town for only a second, and the hit before a late roll call.
            foreach (var change in Kept(game.Changes,0))
                if (change.What==Skirmish.Stake.Town)
                    Marks.Add((change.Tick,change.At,change.Owner,game.Map.Layout.towns[change.Index].name,false,null));
            // Whoever bleeds to death was hit before, perhaps by somebody who has long moved on.
            var wounded=new HashSet<int>();
            var struck=new Dictionary<(int man,int side,int unit),BattleEvent>();
            var losses=new Dictionary<(int,int),(int tick,Vector2 at,string cause)>();
            var fallen=new List<(BattleEvent,string)>();
            foreach (var e in game.BattleEvents)
            {
                if (e.Kind==BattleOutcome.Saved) { wounded.Remove(e.Victim.Key); continue; }
                var by=(e.Victim.Key,e.Actor.Side,e.Actor.Unit);
                if (e.Kind==BattleOutcome.VehicleDestroyed || wounded.Add(e.Victim.Key) || e.Kind==BattleOutcome.Wounded)
                {
                    Hits.Add(new Hit(e));
                    struck[by]=e;
                }
                if (e.Kind==BattleOutcome.Wounded) continue;
                string cause=Cause(game,e,struck.TryGetValue(by,out var hit) ? hit : e);
                losses[(e.Victim.Side,e.Victim.Unit)]=(e.Tick,e.At,cause);
                if (e.Kind==BattleOutcome.Killed && e.Victim.Side==game.Viewer) fallen.Add((e,cause));
            }
            Fallen=fallen.ToArray();
            foreach (var army in game.Armies)
                foreach (var unit in game.Desk(army.Side).Units)
                {
                    if (!losses.TryGetValue((army.Side,unit.Id),out var loss)) loss=(unit.LostAt,unit.Position,null);
                    if (loss.tick<0 || unit.LostAt<0 && !game.Teams(army.Side)[unit.Id].Wiped) continue;
                    Marks.Add((loss.tick,loss.at,army.Side,unit.Call,true,loss.cause));
                }
            Marks.Sort((a,b)=>a.tick.CompareTo(b.tick));
            var deeds=game.BattleEvents.Where(e=>Deed(game,e)).ToArray();
            Parties=Enumerable.Range(0,game.Rules.Parties).Select(MatchRules.SideAt).ToArray();
            Armies=game.Armies.Select(force=>new Army(game,force.Side,deeds)).OrderBy(army=>MatchRules.IndexOf(army.Party)).ToArray();
            // Where points decide, a town counts that was held for a minute. An exit or a base is a matter of seconds.
            bool points=game.Rules.Towns;
            var changes=game.Changes.Where(change=>!points || change.What==Skirmish.Stake.Town).ToArray();
            Handovers=Row(changes,(points ? 60 : Siltline.Town.Seconds)*Second,game.Ticks);
            if (!points)
            {
                if (game.Rules.Contest.TurnsOnFight) Fight=Dearest(game);
                Town=game.Rules.Contest.DecidedAt(game);
                Turn=Handovers.FindLastIndex(change=>game.Rules.Contest.Decided(game,change.Change));
                // A route that opened last decided it in its own town, not at the gate.
                if (Turn>=0 && Handovers[Turn].What==Skirmish.Stake.Town) Town=game.Rules.FirstTown+Handovers[Turn].Index;
                return;
            }

            Curve.Add((0,new int[Parties.Length]));
            foreach (var change in changes)
                if (change.Tick!=Curve[^1].tick) Curve.Add((change.Tick,change.Scores));
            var final=Parties.Select(game.Score).ToArray();
            Curve.Add((game.Ticks,final));

            // The battle turned with the last of the winner's gains that found it as far behind as it ever was.
            // Within a twentieth of the goal the parties are about even. The curves run side by side there.
            // A town taken in the last second ended the battle.
            int goal=game.Rules.TownTarget,beside=goal/20;
            int winner=MatchRules.IndexOf(game.Winner),lowest=int.MaxValue-beside;
            int end=game.Ticks-Second;
            for (int i=0;i<Handovers.Count;i++)
            {
                var gain=Handovers[i];
                if (gain.Owner!=game.Winner && (gain.Owner!=0 || gain.Before==game.Winner)) continue;
                int lead=Lead(gain.Scores,winner);
                bool last=gain.Tick>end;
                if (!last && lead>lowest+beside) continue;
                lowest=Mathf.Min(lowest,lead);
                (Turn,Sealed)=(i,last);
            }
            if (Turn<0) return;
            var turn=Handovers[Turn];
            Town=turn.Index;
            for (int i=0;i<final.Length;i++)
                if (i!=winner && final[i]-turn.Scores[i]>=final[winner]-turn.Scores[winner]) Fastest=false;
        }

        // What cost us a man or a hull. The battle is over, so it may tell what the ones who were hit could not see:
        // where the shooter stood when he fired, and whether anybody had him on the map then. Said as the radio says it.
        static string Cause(Skirmish game,in BattleEvent loss,in BattleEvent hit)
        {
            if (loss.LossWeapon is not { } weapon) return null;
            var (by,victim)=(loss.Actor,loss.Victim.Side);
            if (by.Side!=0 && !game.Rules.Hostile(by.Side,victim)) return "Own "+weapon;
            // Aircraft and off-map guns have no place on the field, and a mine or a drone did not come from where its owner stood.
            if (by.Unit<0 || loss.Cause is not (BattleCause.Gunfire or BattleCause.Grenade or BattleCause.Mortar or BattleCause.Artillery))
                return weapon;
            var team=game.Teams(by.Side)[by.Unit];
            if (!game.TraceAt(team,hit.Tick,out var from) && !game.TraceAt(team,hit.Tick-1,out from)) return weapon;
            var way=from.At-hit.At;
            return $"{weapon} from the {Group.Compass[Group.Octant(way)]}, {Mathf.RoundToInt(way.magnitude)} m"+
                (victim!=game.Viewer ? "" : from.KnownTo(victim) ? ", on your map" : ", not on your map");
        }

        // What a man or a hull is worth in supplies. A hull goes with its crew's cost, so its men are not counted again.
        static float Worth(in BattleEvent e)
        {
            if (e.Kind is not (BattleOutcome.Killed or BattleOutcome.VehicleDestroyed)) return 0;
            var unit=Profile.Roster[(int)e.Victim.Role.Value];
            float cost=unit.CostFor(e.Victim.Equipment);
            return e.Kind==BattleOutcome.VehicleDestroyed ? cost : unit.Human ? cost/unit.PersonnelFor(e.Victim.Equipment) : 0;
        }

        static (int,BattleEvent)? Dearest(Skirmish game)
        {
            var events=game.BattleEvents;
            float Swing(in BattleEvent e) => game.Rules.Hostile(e.Victim.Side,game.Winner) ? Worth(e) : -Worth(e);
            float swing=0,most=0;
            int first=0,from=0,to=-1;
            for (int i=0;i<events.Count;i++)
            {
                swing+=Swing(events[i]);
                while (events[i].Tick-events[first].Tick>60*Second) swing-=Swing(events[first++]);
                if (swing>most) (most,from,to)=(swing,first,i);
            }
            var lost=Enumerable.Range(from,to-from+1).Select(i=>events[i])
                .Where(e=>game.Rules.Hostile(e.Victim.Side,game.Winner) && Worth(e)>0).ToArray();
            // Also where adding and taking away left a crumb of a swing without one loss of his.
            if (lost.Length==0) return null;
            return (lost[^1].Tick,lost.OrderByDescending(e=>Worth(e)).First());
        }

        // Since when one party was in front of all others, to the end.
        internal int Ahead(int party)
        {
            for (int k=Curve.Count-1;k>0;k--)
            {
                var (from,to)=(Curve[k-1],Curve[k]);
                float share=-1;
                for (int i=0;i<Parties.Length;i++)
                {
                    int before=from.scores[party]-from.scores[i],after=to.scores[party]-to.scores[i];
                    if (i!=party && before<=0 && after>before) share=Mathf.Max(share,before/(float)(before-after));
                }
                if (share>=0) return Mathf.RoundToInt(Mathf.Lerp(from.tick,to.tick,share));
            }
            return 0;
        }

        // How far one party was ahead of the best of the others.
        internal static int Lead(IReadOnlyList<int> scores,int party)
        {
            int best=0;
            for (int i=0;i<scores.Count;i++) if (i!=party) best=Mathf.Max(best,scores[i]);
            return scores[party]-best;
        }

        // Where more changed hands than one row can show, it has to hold longer. But what is lost for good counts however
        // late it fell, and there is no limit to the forward bases an army can lose. Those leave the row then.
        internal static List<Handover> Row(IReadOnlyList<Skirmish.Change> changes,int lasting,int end)
        {
            const int most=14;
            var kept=Kept(changes,lasting);
            while (kept.Count>most && lasting<end) kept=Kept(changes,lasting+=30*Second);
            if (kept.Count>most) kept.RemoveAll(change=>change.What==Skirmish.Stake.Base && change.Index!=0);
            return kept;
        }

        // Streets swing to and fro in a fight. A town changed hands when it stayed that way for so long, or to the end.
        internal static List<Handover> Kept(IEnumerable<Skirmish.Change> changes,int lasting)
        {
            var kept=new List<Handover>();
            foreach (var stake in changes.GroupBy(change=>(change.What,change.Side,change.Index)))
            {
                // In a regrouped war the first point can belong to a town already held at deployment.
                int holder=stake.Key.What==Skirmish.Stake.Town ? stake.First().Previous : stake.Key.Side;
                Skirmish.Change? last=null;
                void Settle(int until)
                {
                    if (last is not { } held || held.Owner==holder || until-held.Tick<lasting) return;
                    kept.Add(new Handover(held,holder));
                    holder=held.Owner;
                }
                foreach (var change in stake)
                {
                    // Scoring also starts and stops without a new owner.
                    if (change.Owner==(last?.Owner ?? holder)) continue;
                    Settle(change.Tick);
                    last=change;
                }
                Settle(int.MaxValue);
            }
            kept.Sort((a,b)=>(a.Tick,a.What,a.Index).CompareTo((b.Tick,b.What,b.Index)));
            return kept;
        }
    }
}
