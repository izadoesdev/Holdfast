using System;
using System.Collections.Generic;
using System.IO;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;

namespace Siltline.Editor
{
    // The Duel observer reads both sides. Jev only receives public flags.
    static class DuelChecks
    {
        sealed class Track
        {
            internal int Serial, Start, Pressed=-1000;
            internal Vector2 Origin;
        }

        // The report shows any minute again from what the units left behind. That has to be what the minute was.
        sealed class Witness
        {
            readonly List<(Section team,int tick,Vector2 at,int fit,bool reported)> seen=new();

            internal void Observe(Skirmish game)
            {
                foreach (var force in game.Armies)
                foreach (var team in game.Teams(force.Side))
                {
                    if ((game.Ticks+team.Id)%Skirmish.TraceTicks!=0) continue;
                    if (game.Winner==0 && game.TraceAt(team,game.Ticks,out _))
                        throw new InvalidOperationException($"{team.Call} gave itself away during the battle");
                    int fit=team.Isolated ? 0 : Array.FindAll(team.People,p=>p.Mobile).Length;
                    var reports=game.Desk(-force.Side).Contacts;
                    seen.Add((team,game.Ticks,team.Position,fit,Array.Exists(team.People,p=>reports.ContainsKey(p.Key))));
                }
            }

            internal void Compare(Skirmish game)
            {
                if (game.Winner==0) game.DeclareWinner(1);
                int known=0;
                foreach (var (team,tick,at,fit,reported) in seen)
                {
                    bool stood=game.TraceAt(team,tick,out var trace),told=trace.KnownTo(-team.Side);
                    if (stood!=(fit>0) || stood && (trace.At!=at || trace.Fit!=fit) || told && !reported)
                        throw new InvalidOperationException($"The report has {team.Call} at {trace.At} with {trace.Fit} men at tick {tick}, "+
                            $"known {told}. It was at {at} with {fit}, reported {reported}");
                    if (told) ++known;
                }
                if (known==0) throw new InvalidOperationException("Nobody was ever on the other side's map");
            }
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

        // Older recordings labelled the last point paid. Replay their exact
        // observations and preference lifetimes, including the capture second.
        static int BoardIncome(Town town,bool legacy) => legacy ? town.Scoring : town.Income;

        static string PublicBoard(Skirmish game,bool legacy)
        {
            if (!game.Rules.Towns) return $"t={game.Ticks/20} mode={game.Rules.Mode} deadline={game.Rules.Deadline/20}";
            var board=new System.Text.StringBuilder();
            board.Append($"t={game.Ticks/20} us={game.RivalScore} them={game.CompanyScore} goal={game.Rules.TownTarget}");
            if (!legacy)
            {
                var (blue,red,winner,seconds)=Town.Forecast(game.Towns,game.Rules.TownTarget,game.CompanyScore,game.RivalScore);
                string forecast=winner<0?"us":winner>0?"them":seconds>0?"tie":"none";
                board.Append($" usRate={red} themRate={blue} forecast={forecast} forecastSeconds={seconds}");
            }
            for (int i=0;i<game.Towns.Count;++i)
            {
                var town=game.Towns[i];
                string owner=town.Owner<0?"ours":town.Owner>0?"theirs":"neutral";
                string state=town.Contested?"contested":BoardIncome(town,legacy)==0?"idle":"scoring";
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
            readonly int[] owners,first,stretch,longest;
            readonly Side rival,company;
            int neutral;
            long total,worst;
            internal int QuietSeconds { get; private set; }

            internal Activity(Skirmish game)
            {
                int n=game.Towns.Count;
                owners=new int[n];
                first=new int[n];
                stretch=new int[n];
                longest=new int[n];
                rival=new Side(game.Rival,n);
                company=new Side(game.Company,n);
            }

            sealed class Side
            {
                struct Trip
                {
                    internal int Serial,Target,Previous,Since,Pressed,Bench;
                }
                readonly List<Trip> trips=new(32);
                readonly List<int> fielded=new(121); // opening and each minute through the two-hour limit
                readonly int[] standing,free;
                readonly Force force;
                double bank;
                float peak,received;
                int sections,orders,idle,benched,longest;
                internal int Walking,Teams,Departures,Redirects,Turnbacks,Lapses;

                internal Side(Force owner,int count)
                {
                    force=owner;
                    received=peak=owner.Supplies;
                    standing=new int[count];
                    free=new int[count];
                    fielded.Add(owner.Count);
                }

                internal void Observe(Skirmish game,CommandPost desk)
                {
                    int now=game.Ticks;
                    bank+=force.Supplies;
                    peak=Mathf.Max(peak,force.Supplies);
                    // Include purchases made on the same tick as either kind of delivery.
                    foreach (var d in desk.Log)
                    {
                        if (d.At!=now) break;
                        int plus=d.Text.IndexOf("  +",StringComparison.Ordinal);
                        if (plus<0) continue;
                        int end=d.Text.IndexOf(" supplies",plus+3,StringComparison.Ordinal);
                        if (end>plus+3 && int.TryParse(d.Text.AsSpan(plus+3,end-plus-3),out int credit)) received+=credit;
                    }
                    bool sample=now%20==0,open=false;
                    if (sample)
                    {
                        Walking=Teams=0;
                        if (now%1200==0) fielded.Add(force.Count);
                        for (int i=0;i<standing.Length;++i)
                        {
                            standing[i]=free[i]=0;
                            var t=game.Towns[i];
                            open|=t.Owner!=force.Side && !t.Contested;
                        }
                    }
                    var teams=game.Sections(force.Side);
                    for (int j=0;j<teams.Count;++j)
                    {
                        var team=teams[j];
                        if (!team.Stats.Human || team.Party>=0 || team.Wiped || team.Safe) continue;
                        while (trips.Count<=j) trips.Add(new Trip { Target=-1,Previous=-1,Pressed=-1000 });
                        var trip=trips[j];
                        bool fighter=team.Role is Role.Line or Role.Guard or Role.AntiArmor or Role.Sniper;
                        if (fighter)
                            foreach (var p in team.People)
                                if (p.Mobile && p.UnderFire(now)) { trip.Pressed=now; break; }
                        if (!sample) { trips[j]=trip; continue; }
                        ++Teams;
                        bool walking=team.Leader.Walking;
                        if (walking) ++Walking;
                        var group=desk.Units[j];
                        bool Arrived(int index) => index>=0 &&
                            game.Towns[index].Contains(team.Position);
                        if (fighter)
                        {
                            ++sections;
                            trip.Bench=!walking && group.Task=="Recover and resupply" ? trip.Bench+1 : 0;
                            if (trip.Bench>0) { ++benched; longest=Mathf.Max(longest,trip.Bench); }
                            if (open && !walking)
                            {
                                int at=0;
                                while (at<standing.Length && !Arrived(at)) ++at;
                                if (at<standing.Length) ++standing[at];
                                if (now-trip.Pressed>5*Production.TicksPerSecond)
                                {
                                    if (at==standing.Length) ++idle;
                                    else ++free[at];
                                }
                            }
                        }
                        // Count a reversal only if neither destination was reached
                        // and no other work interrupted the two town orders.
                        if (Arrived(trip.Target)) trip.Target=trip.Previous=-1;
                        if (group.Issued!=trip.Serial)
                        {
                            trip.Serial=group.Issued;
                            int goal=-1;
                            if (group.Task is "Secure town" or "Retake town" or "Reinforce town")
                                for (int i=0;i<standing.Length;i++)
                                    if (game.Towns[i].Contains(group.Destination)) { goal=i; break; }
                            if (goal>=0 && fighter) ++orders;
                            if (goal<0 || Arrived(goal)) trip.Target=trip.Previous=-1;
                            else if (goal!=trip.Target)
                            {
                                ++Departures;
                                if (trip.Target>=0) ++Redirects;
                                if (goal==trip.Previous && now-trip.Since<=Town.Grace*Production.TicksPerSecond)
                                    ++Turnbacks;
                                trip.Previous=trip.Target;
                                trip.Target=goal;
                                trip.Since=now;
                            }
                        }
                        trips[j]=trip;
                    }
                    if (!open) return;
                    // A sole sentry is doing useful work, even if not moving.
                    for (int i=0;i<standing.Length;++i)
                        if (standing[i]>1) idle+=free[i];
                }

                internal string Summary(string side,int ticks) =>
                    $"{side}Lapses={Lapses} {side}IdleEmpty={idle} {side}Benched={benched} {side}LongestBench={longest} "+
                    $"{side}SectionSeconds={sections} {side}Orders={orders} {side}OrdersPerMin={orders*60.0/Math.Max(1,sections):F3} "+
                    $"{side}Departures={Departures} {side}Redirects={Redirects} {side}Turnbacks={Turnbacks} "+
                    $"{side}MeanSupply={bank/ticks:F1} {side}PeakSupply={peak} {side}Spent={received-force.Supplies} "+
                    $"{side}FieldedByMinute={string.Join(",",fielded)} {side}FieldedEnd={force.Count}";
            }

            internal bool Observe(Skirmish game,long tickNs)
            {
                total+=tickNs;
                worst=Math.Max(worst,tickNs);
                int departures=rival.Departures,redirects=rival.Redirects,turnbacks=rival.Turnbacks;
                rival.Observe(game,game.ResidentDesk);
                company.Observe(game,game.Headquarters);
                if (game.Ticks%20!=0) return false;
                int second=game.Ticks/20,vacated=0;
                log.Append(second).Append(',').Append(rival.Walking).Append(',').Append(rival.Teams).Append(',');
                bool changed=false,contested=false;
                for (int i=0;i<owners.Length;i++)
                {
                    var t=game.Towns[i];
                    if (t.Abandoned)
                    {
                        ++vacated;
                        if (owners[i]<0) ++rival.Lapses; else ++company.Lapses;
                    }
                    if (t.Owner!=0 && first[i]==0) first[i]=second;
                    if (second>180 && t.Owner==0)
                    {
                        ++neutral;
                        longest[i]=Mathf.Max(longest[i],++stretch[i]);
                    }
                    else stretch[i]=0;
                    changed|=owners[i]!=t.Owner;
                    contested|=t.Contested;
                    owners[i]=t.Owner;
                    log.Append(t.Owner+1);
                }
                QuietSeconds=changed || contested ? 0 : QuietSeconds+1;
                log.Append(',');
                for (int i=0;i<owners.Length;i++) log.Append(game.Towns[i].Contested?'1':'0');
                log.Append(',');
                for (int i=0;i<owners.Length;i++) log.Append(game.Towns[i].Scoring+1);
                log.Append(',').Append(rival.Departures-departures).Append(',').Append(rival.Redirects-redirects)
                    .Append(',').Append(rival.Turnbacks-turnbacks).Append(',').Append(vacated).AppendLine();
                return changed;
            }

            internal string Summary(Skirmish game) =>
                $"minutes={game.Ticks/1200.0:F3} rivalScore={game.RivalScore} companyScore={game.CompanyScore} "+
                $"neutralPct={100.0*neutral/Math.Max(1,(game.Ticks/20-180)*owners.Length):F2} "+
                $"firstClaim={string.Join(",",first)} longestNeutral={string.Join(",",longest)} "+
                $"meanTickMs={total*1e-6/game.Ticks:F4} worstTickMs={worst*1e-6:F3} "+
                rival.Summary("rival",game.Ticks)+" "+company.Summary("company",game.Ticks);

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
            var map=Setting("MAP",District.RedSalt);
            if (map!=Vale.Normalize(map)) throw new InvalidOperationException("Invalid Jev setting MAP");
            var modeSetting=Setting("MODE",BattleMode.TownControl);
            var levelSetting=Setting("LEVEL",Difficulty.Veteran);
            if (suite==null || suite=="0") return Play(root,guided,replay,map,modeSetting,levelSetting,out _);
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

        // Capture actual resources before either commander can spend them.
        static string Opening(Skirmish game,int limit) =>
            $"map={game.Map.Layout.Id} mode={game.Rules.Mode} difficulty={game.Rules.Rival} faction={game.Rules.AlderFaction} "+
            $"target={game.Rules.TownTarget} deadline={game.Rules.Deadline} hz={Production.TicksPerSecond} limit={limit} "+
            $"supplies={game.Company.Supplies} staff={game.Company.Personnel} rivalSupplies={game.Rival.Supplies} rivalStaff={game.Rival.Personnel}";

        internal static string Outcome(Skirmish game) =>
            $"ticks={game.Ticks} winner={game.Winner} ending={game.Result} hash={game.StateHash():X16}";

        static string RunInfo(string runner) =>
            $"runner={runner} revision={Environment.GetEnvironmentVariable("SILTLINE_REVISION")??"unknown"}";

        static string Play(string folder,bool guided,bool replay,District map,BattleMode mode,Difficulty level,out int winner)
        {
            string end=Path.Combine(folder,"result.txt");
            string recorded=replay ? File.ReadAllText(end) : null;
            bool legacy=recorded?.StartsWith($"{map} seed=",StringComparison.Ordinal)==true;
            if (!replay)
            {
                Directory.CreateDirectory(folder);
                if (Directory.GetFileSystemEntries(folder).Length!=0)
                    throw new InvalidOperationException("Use a fresh match directory");
            }
            // Only an explicitly recorded stock game can replay without picks.
            else if (recorded.StartsWith("controller=stock ",StringComparison.Ordinal)) guided=false;
            if (guided && mode!=BattleMode.TownControl)
                throw new InvalidOperationException("Jev guidance requires Town Control");
            int offset=int.Parse(Environment.GetEnvironmentVariable("SILTLINE_JEV_SEED_OFFSET")??"0");
            int seed=checked(17+offset);
            int supplies=int.Parse(Environment.GetEnvironmentVariable("SILTLINE_JEV_SUPPLIES")??"100");
            int target=int.Parse(Environment.GetEnvironmentVariable("SILTLINE_JEV_TARGET")??Town.Short.ToString());
            var rules=new MatchRules(mode,supplies:supplies,rival:level,townTarget:target);
            if (rules.TownTarget!=target) throw new InvalidOperationException("Invalid Town Control target");
            var game=new Skirmish(Vale.Load(map),rules,seed);
            if (game.Company.Supplies!=supplies || game.Rival.Supplies!=supplies)
                throw new InvalidOperationException($"Expected {supplies} starting supplies per side, got {game.Company.Supplies} and {game.Rival.Supplies}");
            var company=new BaseProgress();
            var rival=new BaseProgress();
            game.EnableDuel();
            const int limit=Production.TicksPerSecond*7200;
            string opening=$"controller={(guided?"jev":"stock")} {Opening(game,limit)} seed={seed}";
            if (replay && !legacy && !recorded.StartsWith(opening+" ",StringComparison.Ordinal))
                throw new InvalidOperationException("Replay opening differs: "+opening);
            var activity=rules.Towns ? new Activity(game) : null;
            var simulation=new Stopwatch();
            var decisions=new Stopwatch();
            int rounds=0, expired=0;
            while (game.Winner==0 && game.Ticks<limit)
            {
                string file=Path.Combine(folder,(game.Ticks/20).ToString());
                string board=PublicBoard(game,legacy);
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
                (int owner,bool contested,int income) snapshot=default;
                if (guided)
                {
                    decisions.Start();
                    int choice=Pick(file+".pick",game.Towns.Count,replay,out bool untilChange,out review);
                    game.Resident.PreferredTown=choice;
                    if (choice>=0 && untilChange)
                    {
                        watched=game.Towns[choice];
                        snapshot=(watched.Owner,watched.Contested,BoardIncome(watched,legacy));
                    }
                    decisions.Stop();
                }
                ++rounds;
                simulation.Start();
                for (int i=0;i<20*180 && game.Winner==0 && game.Ticks<limit;++i)
                {
                    long start=activity==null ? 0 : Timings.Cpu;
                    game.Tick();
                    bool changed=activity?.Observe(game,Timings.Cpu-start)??false;
                    if (game.Ticks%20!=0) continue;
                    if (watched!=null && snapshot!=(watched.Owner,watched.Contested,BoardIncome(watched,legacy)))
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
            string match=$"{opening} rounds={rounds} {Outcome(game)}";
            string finalBoard=PublicBoard(game,legacy);
            string result=legacy ? $"{map} seed={seed} rounds={rounds} {game.Result} {finalBoard} hash={game.StateHash():X16}" :
                $"{match} | {finalBoard}";
            if (replay)
            {
                if (recorded!=result) throw new InvalidOperationException("Replay result differs: "+result);
            }
            else
            {
                activity?.Save(folder);
                File.WriteAllText(end,result);
            }
            winner=game.Winner;
            string runner=RunInfo(replay?"JevReplay":guided?"Jev":"JevStock");
            if (guided && !replay) runner+=$" version={Environment.GetEnvironmentVariable("SILTLINE_JEV_VERSION")??"unknown"}";
            var stats=$"{runner} {match} expired={expired} "+
                $"simMs={simulation.ElapsedMilliseconds} waitMs={decisions.ElapsedMilliseconds}";
            if (mode==BattleMode.Conquest)
                stats+=" "+company.Summary("company",game.Company)+" "+rival.Summary("rival",game.Rival);
            if (activity!=null)
            {
                string objectives=activity.Summary(game);
                stats+=" "+objectives;
                Debug.Log($"OBJECTIVES {runner} {match} {objectives}");
            }
            File.WriteAllText(Path.Combine(folder,replay?"replay.txt":"timing.txt"),stats);
            return $"{stats} | {finalBoard}";
        }

        // Swap the starts without changing the map, seed or opening budget.
        // A lead at the observation cutoff is not a victory.
        internal static string Matchups()
        {
            const int limit=20*60*Production.TicksPerSecond;
            int games=0,unfinished=0;
            const int seed=17;
            var salt=Vale.Load(District.RedSalt);
            var foundry=Vale.Load(District.Foundry);
            foreach (var (vale,a,b) in new[]{
                (salt,Faction.Union,Faction.Frontier), (salt,Faction.FreeTowns,Faction.China),
                (foundry,Faction.Union,Faction.China), (foundry,Faction.FreeTowns,Faction.Frontier)})
            foreach (var (west,east) in new[]{(a,b),(b,a)})
            {
                var rules=new MatchRules(BattleMode.TownControl,townTarget:Town.Short,alderFaction:west,thornFaction:east);
                var game=new Skirmish(vale,rules,seed);
                game.EnableDuel();
                var activity=new Activity(game);
                string start=Opening(game,limit);
                while (game.Winner==0 && game.Ticks<limit)
                {
                    long before=Timings.Cpu;
                    game.Tick();
                    activity.Observe(game,Timings.Cpu-before);
                }
                Debug.Log($"MATCHUP {start} rival={east} seed={seed} {Outcome(game)} {activity.Summary(game)}");
                if (game.CompanyScore==0 && game.RivalScore==0)
                    throw new InvalidOperationException($"Neither {west} nor {east} scored on {vale.Id}");
                if (game.Winner==0) ++unfinished;
                ++games;
            }
            return $"{games} games with reversed starts, {unfinished} still in play at 20 minutes";
        }

        public static string Run()
        {
            const int rivalSeed=0, limit=20*60*Production.TicksPerSecond;
            var vale=Vale.Load();
            foreach (int seed in new[]{17,43,89,137,317,911})
            {
                // Perturb opening resources symmetrically. Fixed seed and
                // draw order; no global RNG or dependence on wall time.
                var random=new System.Random(seed);
                int supplies=random.Next(0,121), staff=random.Next(0,13);
                var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),rivalSeed);
                game.EnableDuel();
                foreach (var force in new[]{game.Company,game.Rival})
                {
                    force.Supplies+=supplies;
                    force.Personnel+=staff;
                }
                string opening=Opening(game,limit);
                var west=new Ledger();
                var east=new Ledger();
                var witness=new Witness();
                var overPace=new Dictionary<Person,int>();
                while (game.Ticks<limit && game.Winner==0)
                {
                    game.Tick();
                    witness.Observe(game);
                    foreach (var p in game.People)
                    {
                        float allowed=p.FootStride*1.02f;
                        if (allowed==0 || (p.Position-p.Previous).sqrMagnitude<=allowed*allowed)
                        {
                            overPace.Remove(p);
                            continue;
                        }
                        overPace.TryGetValue(p,out int ticks);
                        if (ticks>=2) throw new InvalidOperationException(
                            $"At tick {game.Ticks} soldier {p.Key} exceeded his stride for three ticks ({Vector2.Distance(p.Previous,p.Position):F3} m, allowed {p.FootStride:F3})");
                        overPace[p]=ticks+1;
                    }
                    west.Observe(game,1,game.Headquarters,game.Rival);
                    east.Observe(game,-1,game.ResidentDesk,game.Company);
                }
                if (west.Orders==0 || east.Orders==0)
                    throw new InvalidOperationException($"Inactive commander in duel {seed}");
                west.Checkpoints=game.CompanyAI?.Secured ?? 0;
                east.Checkpoints=game.Resident.Secured;
                Debug.Log($"DUEL {seed} game {RunInfo("Duel")} rivalSeed={rivalSeed} {opening} {Outcome(game)}");
                Debug.Log($"DUEL {seed} west {west.Summary(east)}");
                Debug.Log($"DUEL {seed} east {east.Summary(west)}");
                witness.Compare(game);
            }
            return "6 seeded games, both sides, 20 simulated minutes or victory";
        }
    }
}
