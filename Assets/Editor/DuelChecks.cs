using System;
using System.Collections.Generic;
using System.IO;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;

namespace Siltline.Editor
{
    // The Duel observer reads both sides. Jev only receives public flags or the rival’s economy.
    static class DuelChecks
    {
        sealed class Track
        {
            internal int Serial, Start, Pressed=-1000;
            internal Vector2 Origin;
        }

        sealed class Ledger
        {
            readonly List<Track> tracks=new();
            readonly Dictionary<Site,int> captures=new();
            readonly HashSet<int> casualties=new();
            public int Orders, Started, Delay, Idle, Contact=-1, Falls, Pressed, Taken, Held;
            public int Checkpoints;

            internal void Observe(Skirmish game,int side,CommandPost reports,Force opponent)
            {
                int now=game.Ticks;
                if (Contact<0 && reports.Contacts.Count>0) Contact=now;
                var teams=game.Sections(side);
                while (tracks.Count<teams.Count) tracks.Add(new Track());
                foreach (var s in teams)
                {
                    if (!s.Stats.Human) continue;
                    var t=tracks[s.Id];
                    foreach (var member in s.People)
                    {
                        if (member.Health is Condition.Unable or Condition.Dead) casualties.Add(member.Key);
                        if (member.Mobile && member.UnderFire(now)) t.Pressed=now;
                    }
                    if (s.Party>=0 || s.Wiped || s.Safe) continue;
                    var g=reports.Units[s.Id];
                    var p=s.Leader;
                    if (t.Start!=0 && s.LastOrder==t.Serial && p.Walking && (p.Position-t.Origin).sqrMagnitude>=.25f)
                    {
                        Delay+=now-t.Start;
                        Started++;
                        t.Start=0;
                    }
                    if (g.Issued!=t.Serial)
                    {
                        t.Serial=g.Issued;
                        t.Start=0;
                        if (g.Task=="Fall back")
                        {
                            Falls++;
                            if (now-t.Pressed<=100) Pressed++;
                        }
                        if ((g.Destination-p.Position).sqrMagnitude>4 && g.Target<0 && s.Work==null)
                        {
                            Orders++;
                            t.Start=now;
                            t.Origin=p.Position;
                        }
                    }
                    // An available but unassigned line group, not a sentry,
                    // engineer, patient, garrison or squad awaiting radio.
                    if (s.Role is not (Role.Line or Role.Guard) || reports.KnownBases.Count==0 ||
                        s.Work!=null || s.Garrison!=null || g.Pending || !g.Ready || g.Busy ||
                        g.Task is "Hold the line" or "Hold the crossroads" or "Defend the base" ||
                        !p.Mobile || p.Duty!=Duty.Waiting || p.Walking || now-t.Pressed<=100) continue;
                    Idle++;
                }
                if (now%20!=0) return;
                foreach (var site in opponent.Sites)
                {
                    if (!site.Lost) { captures.Remove(site); continue; }
                    if (!captures.TryGetValue(site,out int at)) { captures.Add(site,now); Taken++; }
                    else if (now-at==600) Held++;
                }
            }

            public string Summary(Ledger other) =>
                $"starts={Started}/{Orders} latencyTicks={Delay} idleTicks={Idle} contactTick={Contact} "+
                $"exchange={other.casualties.Count}/{casualties.Count} taken={Taken} held30s={Held} checkpoints={Checkpoints} pressure={Pressed}/{Falls}";
        }

        // Editor-only, turn-based model experiment. SILTLINE_JEV_DIR is a fresh
        // absolute folder for one match. Respond to each <seconds>.state with
        // <seconds>.pick containing an option number (0 = stock), space and goal.
        // Write picks by atomic rename. Replay refuses changed observations.
        static readonly Tech[] Studies={Tech.Scheduling,Tech.Logistics,Tech.Freight,Tech.Reserves};

        static string EconomyBoard(Skirmish game)
        {
            var own=game.Rival;
            var info=new System.Text.StringBuilder();
            info.Append($"t={game.Ticks/20} mode={game.Rules.Mode} deadline={game.Rules.Deadline/20} ");
            info.Append($"supplies={(int)own.Supplies} people={own.Personnel} slots={own.Count+own.Reserved}/{own.Slots} ");
            info.Append($"queue={own.Queue.Count} lab={own.HasLab} points={own.ResearchPoints} ");
            info.Append($"studying={own.ActiveStudy?.Id.ToString()??"none"} completed={own.CompletedStudies}");
            for (int i=0;i<Studies.Length;i++)
            {
                var goal=Studies[i];
                var study=ResearchNode.For(goal);
                info.Append($" | {i+1} {study.Name}: {study.Benefit} ");
                if (own.Learned(goal)) info.Append("complete");
                else
                {
                    var plan=own.StudyPlan(goal);
                    info.Append($"cost={plan.Cost} time={plan.Elapsed}s");
                }
            }
            return info.ToString();
        }

        static string PublicBoard(Skirmish game)
        {
            if (!game.Rules.Towns) return EconomyBoard(game);
            var board=new System.Text.StringBuilder();
            board.Append($"t={game.Ticks/20} us={game.RivalScore} them={game.CompanyScore} goal={game.Rules.TownTarget}");
            for (int i=0;i<game.Towns.Count;++i)
            {
                var town=game.Towns[i];
                string owner=town.Owner<0?"ours":town.Owner>0?"theirs":"neutral";
                string state=town.Contested?"contested":town.Scoring==0?"idle":"scoring";
                board.Append($" | {i+1} {town.Name} {owner} {state}");
            }
            return board.ToString();
        }

        enum Review { Periodic, Change, Lull }

        static int Pick(string path,int count,bool replay,out bool untilChange,out Review review)
        {
            var clock=Stopwatch.StartNew();
            while (!File.Exists(path))
            {
                if (replay || clock.Elapsed.TotalSeconds>90) throw new InvalidOperationException("Missing decision "+path);
                System.Threading.Thread.Sleep(50);
            }
            string line=File.ReadAllText(path).Trim();
            review=line.StartsWith("reactive ",StringComparison.Ordinal) ? Review.Change :
                line.StartsWith("lull ",StringComparison.Ordinal) ? Review.Lull : Review.Periodic;
            if (review!=Review.Periodic) line=line.Substring(line.IndexOf(' ')+1);
            // Store the lifetime with the pick so offline replays use the same rule.
            const string prefix="until-change ";
            untilChange=line.StartsWith(prefix,StringComparison.Ordinal);
            if (untilChange) line=line.Substring(prefix.Length);
            int split=line.IndexOf(' ');
            if (split<1 || !int.TryParse(line.Substring(0,split),out int choice) ||
                choice<0 || choice>count || line.Contains("\n") || line.Length>240)
                throw new InvalidOperationException("Invalid decision "+path);
            Debug.Log("JEV pick "+line);
            return choice-1;
        }

        // Match playback data only. Decisions never see team movement.
        sealed class Activity
        {
            readonly System.Text.StringBuilder log=new("second,walking,teams,owners,contested,scoring,departures,redirects,turnbacks,vacated\n");
            readonly int[] owners;
            readonly List<(int serial,int target,int previous,int since)> trips=new();
            internal int QuietSeconds { get; private set; }
            internal Activity(int count) => owners=new int[count];

            internal bool Sample(Skirmish game)
            {
                int walking=0,teams=0,departures=0,redirects=0,turnbacks=0,vacated=0;
                foreach (var team in game.Sections(-1))
                {
                    if (!team.Stats.Human || team.Party>=0 || team.Wiped || team.Safe) continue;
                    ++teams;
                    if (team.Leader.Walking) ++walking;
                    // Count a reversal only if neither destination was reached
                    // and no other work interrupted the two town orders.
                    while (trips.Count<=team.Id) trips.Add((0,-1,-1,0));
                    var trip=trips[team.Id];
                    bool Arrived(int index) => index>=0 &&
                        (team.Position-game.Towns[index].Center).sqrMagnitude<=Town.Radius*Town.Radius;
                    if (Arrived(trip.target)) trip.target=trip.previous=-1;
                    var group=game.ResidentDesk.Units[team.Id];
                    if (group.Issued!=trip.serial)
                    {
                        trip.serial=group.Issued;
                        int goal=-1;
                        if (group.Task is "Secure town" or "Retake town" or "Reinforce town")
                            for (int i=0;i<owners.Length;i++)
                                if (group.Destination==game.Towns[i].Center) { goal=i; break; }
                        if (goal<0 || Arrived(goal)) trip.target=trip.previous=-1;
                        else if (goal!=trip.target)
                        {
                            ++departures;
                            if (trip.target>=0) ++redirects;
                            if (goal==trip.previous && game.Ticks-trip.since<=Town.Grace*Production.TicksPerSecond)
                                ++turnbacks;
                            trip=(group.Issued,goal,trip.target,game.Ticks);
                        }
                    }
                    trips[team.Id]=trip;
                }
                log.Append(game.Ticks/20).Append(',').Append(walking).Append(',').Append(teams).Append(',');
                bool changed=false;
                for (int i=0;i<owners.Length;i++)
                {
                    int owner=game.Towns[i].Owner;
                    if (game.Towns[i].Abandoned) ++vacated;
                    changed|=owners[i]!=owner;
                    owners[i]=owner;
                    log.Append(owner+1);
                }
                log.Append(',');
                bool contested=false;
                foreach (var t in game.Towns)
                {
                    contested|=t.Contested;
                    log.Append(t.Contested?'1':'0');
                }
                QuietSeconds=changed || contested ? 0 : QuietSeconds+1;
                log.Append(',');
                foreach (var t in game.Towns) log.Append(t.Scoring+1);
                log.Append(',').Append(departures).Append(',').Append(redirects).Append(',').Append(turnbacks).Append(',').Append(vacated).AppendLine();
                return changed;
            }

            internal void Save(string folder) => File.WriteAllText(Path.Combine(folder,"activity.csv"),log.ToString());
        }

        // Diagnostic only. Sample after the scoring tick, never in Jev's input.
        internal sealed class BaseProgress
        {
            readonly HashSet<Site> lost=new();
            int first=-1, last=-1, changes, activeSeconds;
            float peak;
            internal bool ObservedCapture => activeSeconds>0 && changes>0 && peak>=1;

            internal void Observe(Force owner,int second)
            {
                bool active=false;
                foreach (var site in owner.Sites)
                {
                    if (site.Type!=Works.ForwardBase) continue;
                    peak=Mathf.Max(peak,site.Capture);
                    if (site.Lost ? lost.Add(site) : lost.Remove(site)) ++changes;
                    if (site.Capture>0 && site.Capture<1) active=true;
                }
                if (!active) return;
                if (first<0) first=second;
                last=second;
                ++activeSeconds;
            }

            internal string Summary(string side,Force owner) =>
                $"{side}Bases={owner.Bases} {side}PeakPct={Mathf.RoundToInt(peak*100)} {side}Changes={changes} "+
                $"{side}PartialSeconds={activeSeconds} {side}First={first} {side}Last={last}";
        }

        static T Setting<T>(string key,T fallback) where T:struct,Enum
        {
            string text=Environment.GetEnvironmentVariable("SILTLINE_JEV_"+key);
            if (text==null) return fallback;
            if (!Enum.TryParse(text,out T value) || !Enum.IsDefined(typeof(T),value))
                throw new InvalidOperationException("Invalid Jev setting "+key);
            return value;
        }

        internal static string Match(bool guided,bool replay)
        {
            var root=Environment.GetEnvironmentVariable("SILTLINE_JEV_DIR");
            if (string.IsNullOrEmpty(root) || !Path.IsPathRooted(root))
                throw new InvalidOperationException("Set SILTLINE_JEV_DIR to an absolute match directory");
            string suite=Environment.GetEnvironmentVariable("SILTLINE_JEV_BATCH");
            var modeSetting=Setting("MODE",BattleMode.TownControl);
            var levelSetting=Setting("LEVEL",Difficulty.Veteran);
            if (suite==null || suite=="0") return Play(root,guided,replay,Setting("MAP",District.Alder),
                modeSetting,levelSetting,out _);
            var modes=suite switch
            {
                "timed"=>new[]{BattleMode.Holdout,BattleMode.Breakthrough},
                "1"=>new[]{BattleMode.TownControl,BattleMode.Holdout,BattleMode.Breakthrough,BattleMode.Conquest},
                "maps" or "sweep"=>new[]{modeSetting},
                _=>throw new InvalidOperationException("Unknown Jev suite "+suite)
            };
            var levels=suite=="maps" ? new[]{levelSetting} : new[]{Difficulty.Veteran,Difficulty.Regular,Difficulty.Easy};
            int count=0, wins=0, unfinished=0;
            foreach (var mode in modes)
            foreach (var level in levels)
            foreach (District map in Enum.GetValues(typeof(District)))
            {
                var folder=Path.Combine(root,$"{mode}-{level}-{map}");
                string line=Play(folder,guided,replay,map,mode,level,out int winner);
                Debug.Log("JEV result "+line);
                ++count;
                if (winner<0) ++wins;
                if (winner==0) ++unfinished;
            }
            return $"{count} trials, rival wins={wins}, unfinished={unfinished}";
        }

        static string Play(string folder,bool guided,bool replay,District map,BattleMode mode,Difficulty level,out int winner)
        {
            Directory.CreateDirectory(folder);
            if (!replay && Directory.GetFileSystemEntries(folder).Length!=0)
                throw new InvalidOperationException("Use a fresh match directory");
            int offset=int.Parse(Environment.GetEnvironmentVariable("SILTLINE_JEV_SEED_OFFSET")??"0");
            int seed=checked(new[]{17,43,89,137}[(int)map]+offset);
            int supplies=int.Parse(Environment.GetEnvironmentVariable("SILTLINE_JEV_SUPPLIES")??"100");
            if (supplies is not (100 or 200 or 300)) throw new InvalidOperationException("Invalid starting supplies");
            int target=int.Parse(Environment.GetEnvironmentVariable("SILTLINE_JEV_TARGET")??Town.Short.ToString());
            var rules=new MatchRules(mode,supplies:supplies,rival:level,townTarget:target);
            if (rules.TownTarget!=target) throw new InvalidOperationException("Invalid Town Control target");
            var game=new Skirmish(Vale.Load(map),rules,seed);
            var company=new BaseProgress();
            var rival=new BaseProgress();
            game.EnableDuel();
            var activity=rules.Towns ? new Activity(game.Towns.Count) : null;
            var simulation=new Stopwatch();
            var decisions=new Stopwatch();
            int rounds=0, expired=0;
            while (game.Winner==0 && game.Ticks<20*7200)
            {
                string file=Path.Combine(folder,(game.Ticks/20).ToString());
                string board=PublicBoard(game);
                Debug.Log("JEV "+board);
                if (replay)
                {
                    if (File.ReadAllText(file+".state")!=board) throw new InvalidOperationException("Replay drift at "+file);
                }
                else
                {
                    File.WriteAllText(file+".writing",board);
                    File.Move(file+".writing",file+".state");
                }
                Town watched=null;
                Review review=Review.Periodic;
                (int owner,bool contested,int scoring) snapshot=default;
                if (guided)
                {
                    decisions.Start();
                    int choice=Pick(file+".pick",game.Rules.Towns?game.Towns.Count:Studies.Length,replay,out bool untilChange,out review);
                    if (game.Rules.Towns)
                    {
                        game.Resident.PreferredTown=choice;
                        if (choice>=0 && untilChange)
                        {
                            watched=game.Towns[choice];
                            snapshot=(watched.Owner,watched.Contested,watched.Scoring);
                        }
                    }
                    else game.Resident.PreferredStudy=choice<0 ? (Tech?)null : Studies[choice];
                    decisions.Stop();
                }
                ++rounds;
                simulation.Start();
                for (int i=0;i<20*180 && game.Winner==0;++i)
                {
                    game.Tick();
                    if (game.Ticks%20!=0) continue;
                    bool changed=activity?.Sample(game)??false;
                    if (watched!=null && snapshot!=(watched.Owner,watched.Contested,watched.Scoring))
                    {
                        game.Resident.PreferredTown=-1;
                        watched=null;
                        changed=true;
                        ++expired;
                    }
                    // Give choices time to play out. Revisit on a new event, never on every tick.
                    if (i+1>=20*60 && (review==Review.Change && changed ||
                        review==Review.Lull && activity?.QuietSeconds>=60)) break;
                    if (mode!=BattleMode.Conquest) continue;
                    company.Observe(game.Company,game.Ticks/20);
                    rival.Observe(game.Rival,game.Ticks/20);
                }
                simulation.Stop();
            }
            // A Conquest game has no clock. Record uncompleted trials separately.
            if (game.Winner==0 && mode!=BattleMode.Conquest)
                throw new InvalidOperationException("No result after two game hours");
            string result=$"{map} seed={seed} rounds={rounds} {game.Result} {PublicBoard(game)} hash={game.StateHash():X16}";
            string end=Path.Combine(folder,"result.txt");
            if (replay)
            {
                if (File.ReadAllText(end)!=result) throw new InvalidOperationException("Replay result differs: "+result);
            }
            else File.WriteAllText(end,result);
            activity?.Save(folder);
            winner=game.Winner;
            var stats=$"winner={winner} mode={mode} difficulty={level} studies={game.Resident.PreferredStarts} "+
                $"simMs={simulation.ElapsedMilliseconds} waitMs={decisions.ElapsedMilliseconds}";
            stats+=$" supplies={supplies} expired={expired}";
            if (mode==BattleMode.Conquest)
                stats+=" "+company.Summary("company",game.Company)+" "+rival.Summary("rival",game.Rival);
            File.WriteAllText(Path.Combine(folder,replay?"replay.txt":"timing.txt"),stats);
            return $"{stats} {result}";
        }

        public static string Run()
        {
            var vale=Vale.Load();
            foreach (int seed in new[]{17,43,89,137,317,911})
            {
                // Perturb opening resources symmetrically. Fixed seed and
                // draw order; no global RNG or dependence on wall time.
                var random=new System.Random(seed);
                int supplies=random.Next(0,121), staff=random.Next(0,13);
                var game=new Skirmish(vale);
                game.EnableDuel();
                foreach (var force in new[]{game.Company,game.Rival})
                {
                    force.Supplies+=supplies;
                    force.Personnel+=staff;
                }
                var west=new Ledger();
                var east=new Ledger();
                // 20 Hz simulation at 4x: 80 steps per virtual second.
                for (int second=0;second<300 && game.Winner==0;second++)
                for (int i=0;i<80 && game.Winner==0;i++)
                {
                    game.Tick();
                    west.Observe(game,1,game.Headquarters,game.Rival);
                    east.Observe(game,-1,game.ResidentDesk,game.Company);
                }
                if (west.Orders==0 || east.Orders==0)
                    throw new InvalidOperationException($"Inactive commander in duel {seed}");
                west.Checkpoints=game.CompanyCheckpoints;
                east.Checkpoints=game.Resident.Secured;
                Debug.Log($"DUEL {seed} west {west.Summary(east)}");
                Debug.Log($"DUEL {seed} east {east.Summary(west)} ticks={game.Ticks} hash={game.StateHash():X16}");
            }
            return "6 seeded games, both sides, 20 simulated minutes or victory";
        }
    }
}
