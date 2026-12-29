using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // How the resident commander's attacks look to a player holding FOB Alder:
    // how long before an attacking group fires it was on the player's map, how
    // many groups open fire at once, how it changes its approach,
    // and what it does about parked tanks. An observer: it reads both sides,
    // and nothing it measures reaches either commander. Shared by the editor
    // check (-check Rival) and the live recording (-observe-match).
    internal sealed class RivalWatch
    {
        // A group's first shot at the company after a minute without one is
        // an arrival; it was seen coming if the player's map or eyes had any
        // of its people since it was last out of sight for a minute.
        const int Quiet=1200, Window=200, MaxWave=2;
        readonly Skirmish game;
        readonly Dictionary<int,Person> byKey=new();
        readonly List<int> lastFire=new(), detected=new(), lastSeen=new();
        readonly List<VisibleEnemy> samples=new();
        int known;
        // Arrivals: tick, resident section, seconds of warning, and whether
        // the shot was at the company's main position (within 45 m of Alder).
        readonly List<(int tick,int section,float warning,bool main,string call,string task,Vector2 at)> Arrivals=new();
        // What each arriving group had been ordered to do, for the debrief.
        internal readonly Dictionary<string,int> Tasks=new();

        internal RivalWatch(Skirmish game) { this.game=game; }

        internal void Observe()
        {
            int now=game.Ticks;
            var red=game.Teams(-1);
            while (lastFire.Count<red.Count) { lastFire.Add(-Quiet-1); detected.Add(-1); lastSeen.Add(-Quiet-1); }
            foreach (var s in red)
            {
                // Attacking groups: fighting roles on an attack order, not
                // medics, crews, trucks, patrols or groups going home.
                if (s.Wiped || s.Safe || !Fighting(s)) continue;
                var order=game.ResidentDesk.Units[s.Id].Task;
                if (!Attacking(order)) continue;
                foreach (var p in s.People)
                {
                    if (p.FireUntil!=now+12 || p.Target==null || p.Target.Team.Side<0) continue;
                    if (now-lastFire[s.Id]>Quiet)
                    {
                        float warning=detected[s.Id]>=0 ? (now-detected[s.Id])*Skirmish.Step : 0;
                        string task=warning<15 ? order+" (sudden)" : order;
                        Arrivals.Add((now,s.Id,warning,(p.Target.Position-game.Company.Sites[0].Position).sqrMagnitude<45*45,s.Call,task,s.Position));
                        Tasks.TryGetValue(task,out int n);
                        Tasks[task]=n+1;
                    }
                    lastFire[s.Id]=now;
                    break;
                }
            }
            if (now%10!=0) return;
            var people=game.People;
            for (;known<people.Count;known++) byKey[people[known].Key]=people[known];
            foreach (var c in game.Headquarters.Contacts.Values)
                if (now-c.At<300) Detect(c.Key,now);
            game.VisibleEnemies(1,samples);
            foreach (var v in samples) Detect(v.Key,now);
            // A group moving with one the player has seen (within 30 m of it)
            // was seen coming with it: an escorting tank behind its infantry.
            foreach (var s in red)
            {
                if (s.Wiped || s.Safe || lastSeen[s.Id]==now) continue;
                foreach (var o in red)
                    if (o!=s && lastSeen[o.Id]==now && !o.Wiped && (o.Position-s.Position).sqrMagnitude<30*30)
                    {
                        Seen(s.Id,now);
                        break;
                    }
            }
        }

        static bool Attacking(string task) => task!=null &&
            (task is "Form up" or "Advance" or "Attack" or "Flank" or "Support by fire" or
             "Contest nearby ground" or "Consolidate" or "Screen the attack" ||
             task.StartsWith("Support ",System.StringComparison.Ordinal) || task.StartsWith("Hunt armour",System.StringComparison.Ordinal));

        static bool Fighting(Section unit) =>
            unit.Role is Role.Line or Role.Guard or Role.Sniper or Role.AntiArmor || unit.Stats.DirectArmor || unit.Armored;

        void Detect(int key,int now)
        {
            if (!byKey.TryGetValue(key,out var p) || p.Team.Side>0) return;
            Seen(p.Team.Id,now);
        }

        void Seen(int id,int now)
        {
            if (detected[id]<0 || now-lastSeen[id]>Quiet) detected[id]=now;
            lastSeen[id]=now;
        }

        // The most groups arriving within any ten seconds.
        int Wave(out int start)
        {
            start=0;
            int most=0;
            var seen=new HashSet<int>();
            for (int i=0;i<Arrivals.Count;i++)
            {
                seen.Clear();
                for (int j=i;j<Arrivals.Count && Arrivals[j].tick-Arrivals[i].tick<Window;j++) seen.Add(Arrivals[j].section);
                if (seen.Count>most) { most=seen.Count; start=i; }
            }
            return most;
        }

#if !UNITY_EDITOR
        // Hold the shot for eight seconds. Follow contact, then committed
        // groups, with a periodic wide view to show their neighbours.
        Section subject;
        internal void Follow(FieldCamera rig,int frame,int fps)
        {
            bool cut=(frame-1)%(fps*8)==0;
            int shot=(frame-1)/(fps*8);
            if (shot==0) return;
            if (cut)
            {
                subject=null;
                float best=float.NegativeInfinity;
                foreach (var s in game.Teams(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    var g=game.ResidentDesk.Units[s.Id];
                    float score=(g.Contact ? 6 : 0)+(game.Resident.Committed(s.Id)?3:0)+(s.Leader.Walking?2:0)
                        + (Fighting(s)?1:0) - (s.Position-game.Company.Yard).magnitude/game.Map.Width;
                    if (score<=best) continue;
                    best=score;
                    subject=s;
                }
            }
            if (subject==null || subject.Wiped || subject.Safe) return;
            var center=subject.Position;
            float span=shot%4==0 ? 82 : shot%2==0 ? 24 : 40;
            rig.Frame(cut ? center : Vector2.Lerp(rig.Focus,center,.22f),span);
        }

        // Snapshot runs every recorded frame. Stream invariant TSV fields without
        // boxing each number or constructing a formatted row per section.
        char[] digits;
        readonly Dictionary<Role,string> roleNames=new();

        // Clock and orders are sampled every four simulation ticks. Keep
        // requested destinations separate from the units' physical positions.
        internal void Snapshot(System.IO.TextWriter output,int frame)
        {
            var red=game.Rival;
            var ai=game.Resident;
            var a=red.Yard;
            var b=game.Company.Yard;
            digits??=new char[64];
            var culture=System.Globalization.CultureInfo.InvariantCulture;
            void Number(int value)
            {
                output.Write('\t');
                if (value.TryFormat(digits,out int length,default,culture)) output.Write(digits,0,length);
                else output.Write(value.ToString(culture));
            }
            void Real(float value,string format="F1")
            {
                output.Write('\t');
                if (value.TryFormat(digits,out int length,format,culture)) output.Write(digits,0,length);
                else output.Write(value.ToString(format,culture));
            }
            void Label(string value)
            {
                output.Write('\t');
                output.Write(value);
            }

            output.Write('M');
            Number(frame); Number(game.Ticks); Number(ai.Secured); Number(ai.Attacks);
            Real(red.Supplies,"F0"); Number(red.Personnel); Number(red.Queue.Count); Number(red.Sites.Count);
            Number(red.Beds); Number(game.RivalScore); Number(game.CompanyScore); Number(subject?.Id ?? -1);
            Real(a.x); Real(a.y); Real(b.x); Real(b.y);
            Label(game.Result==Ending.None ? nameof(Ending.None) : game.Result.ToString());
            output.WriteLine();
            for (int side=-1;side<=1;side+=2)
            {
                var desk=side<0 ? game.ResidentDesk : game.Headquarters;
                foreach (var s in game.Teams(side))
                {
                    var g=desk.Units[s.Id];
                    int mobile=0;
                    foreach (var p in s.People) if (p.Mobile) ++mobile;
                    var at=s.Position;
                    var to=g.Destination;
                    if (!roleNames.TryGetValue(s.Role,out var role)) roleNames[s.Role]=role=s.Role.ToString();
                    output.Write('U');
                    Number(frame); Number(side); Number(s.Id); Label(s.Call); Label(role); Number(mobile);
                    Real(at.x); Real(at.y); Number(g.Issued); Number(s.LastOrder); Label(g.Task);
                    Real(to.x); Real(to.y); Number(g.Contact?1:0); Number(s.Leader.Walking?1:0);
                    Number(s.Garrison!=null?1:0);
                    output.WriteLine();
                }
            }
        }

        internal void Debrief(System.IO.TextWriter output)
        {
            foreach (var op in game.Resident.Operations)
                output.WriteLine(System.FormattableString.Invariant(
                    $"O\t{op.Start}\t{op.End}\t{op.Kind}\t{op.Objective.x:F1}\t{op.Objective.y:F1}\t{op.Groups}\t{op.Committed}\t{op.Left}\t{op.Failed}"));
        }
#endif

        // ---- Measurements over seeded games ----

        internal sealed class Tally
        {
            internal readonly List<float> Warnings=new(), Main=new();
            internal readonly int[] Kinds=new int[System.Enum.GetValues(typeof(Approach)).Length];
            // From where the first group of each attack on the headquarters opened fire, seen from there.
            internal readonly List<Vector2> Sides=new();
            internal int Wave, Failures, Changed, Arrivals, Unseen, Sudden;
            internal string Detail="";

            internal float Median => Middle(Warnings);
            internal float MainMedian => Middle(Main);

            static float Middle(List<float> values)
            {
                if (values.Count==0) return 0;
                var sorted=new List<float>(values);
                sorted.Sort();
                return sorted[sorted.Count/2];
            }

            internal string Mix()
            {
                var parts=new List<string>();
                for (int i=0;i<Kinds.Length;i++) if (Kinds[i]>0) parts.Add($"{(Approach)i} {Kinds[i]}");
                return string.Join(", ",parts);
            }

            public override string ToString() =>
                $"warning median {Median:F0} s over {Arrivals} arrivals, {MainMedian:F0} s over {Main.Count} at the main position "+
                $"({Unseen} unseen before the first shot, {Sudden} under 15 s), wave {Wave} groups in 10 s, "+
                $"approaches [{Mix()}], adapted {Changed}/{Failures} after failures, {Sides.Count} attacks on the headquarters from "+
                string.Join(" ",Sides.ConvertAll(side => $"{Vector2.SignedAngle(Vector2.right,side):F0}°"))+$", {SameSide()} from one side";

            // The most attacks on the headquarters from one side of it, an eighth of the way round.
            internal int SameSide()
            {
                int most=0;
                foreach (var side in Sides) most=Mathf.Max(most,Sides.FindAll(other => Vector2.SignedAngle(side,other) is >=0 and <45).Count);
                return most;
            }
        }

        // What a player holding Alder without an outpost should meet: a
        // couple of groups at a time, a change after a failure, and infantry
        // kept out of the fire of tanks it has reported; and while it throws
        // attacks back, the next from another side, with no more than two in
        // three from the same one. Null when all hold.
        // Warning is logged, not judged: 0 to 5 of some 20 attacking groups are
        // seen under 15 s before they fire here, varying with the build.
        internal static string Verdict(Tally hold,Tally siege,Wall wall)
        {
            var problems=new List<string>();
            if (hold.Arrivals==0) problems.Add("no attack reached the company");
            if (hold.Wave>MaxWave) problems.Add($"{hold.Wave} groups opened fire within 10 s");
            if (siege.Sides.Count<6) problems.Add($"only {siege.Sides.Count} attacks on a yard that holds out");
            else if (siege.SameSide()*3>siege.Sides.Count*2) problems.Add($"{siege.SameSide()} of {siege.Sides.Count} attacks on the headquarters came from one side");
            foreach (var panel in new[]{hold,siege})
                if (panel.Changed*10<panel.Failures*7) problems.Add($"changed approach, route or force after only {panel.Changed} of {panel.Failures} failures");
            if (wall.Losses>MaxTankLosses) problems.Add($"{wall.Losses} infantry lost to parked tanks (at most {MaxTankLosses})");
            return problems.Count==0 ? null : string.Join("; ",problems);
        }

        // Half the infantry the commander lost to the same parked tanks
        // before it remembered and avoided reported armour (47). Time in
        // their fire is logged, not judged: most of it is medics at work.
        const int MaxTankLosses=24;

        static Skirmish Game(Vale vale,int seed,Difficulty difficulty)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,15,100,difficulty),seed);
            var random=new System.Random(seed);
            game.Rival.Supplies+=random.Next(0,121);
            game.Rival.Personnel+=random.Next(0,13);
            return game;
        }

        static void Hold(Skirmish game,params Section[] units)
        {
            game.Tick();
            foreach (var s in units) game.Stop(game.Groups[s.Id]);
        }

        static Vector2 Ground(Skirmish game,Vector2 at) =>
            game.Map.Routes.Nearest(at,Travel.Foot,out var open,10) ? open : at;

        // Attacks and how they changed after the commander's own reports
        // showed one had failed: driven back, or a group lost two fifths of
        // its strength. A change is another approach, another objective, an
        // axis 30 degrees or more round, or a different force.
        static void Score(Commander plan,Tally tally)
        {
            var ops=plan.Operations;
            for (int i=0;i<ops.Count;i++)
            {
                var op=ops[i];
                ++tally.Kinds[(int)op.Kind];
                if (op.End<0 || !(op.Failed || op.Left*10<op.Committed*6)) continue;
                // The next operation the commander planned: not a fight met on the way.
                int n=i+1;
                while (n<ops.Count && ops[n].Kind==Approach.Contest) n++;
                if (n>=ops.Count) continue;
                var next=ops[n];
                ++tally.Failures;
                float turn=Vector2.Angle(op.Axis-op.Objective,next.Axis-next.Objective);
                if (next.Kind!=op.Kind || (next.Objective-op.Objective).sqrMagnitude>=30*30 || turn>=30 ||
                    next.Groups!=op.Groups || next.Armour!=op.Armour || next.AntiArmor!=op.AntiArmor) ++tally.Changed;
                else tally.Detail+=$" repeated {op.Kind} at {op.Objective}, {op.Axis} to {next.Axis}, {op.End} to {next.Start}, {op.Left}/{op.Committed} left;";
            }
        }

        // A company holding FOB Alder as a player would: a machine-gun section
        // and two rifle squads dug in in front of it and a rifle squad out as
        // an observation post on the way from Thorn, all holding still. Or
        // `ring` sections all round the yard, enough to throw attacks back.
        internal static Tally Defence(Vale vale,int[] seeds,int minutes,Difficulty difficulty=Difficulty.Veteran,bool outpost=true,int ring=0)
        {
            var tally=new Tally();
            foreach (int seed in seeds)
            {
                var game=Game(vale,seed,difficulty);
                var alder=game.Company.Sites[0].Position;
                var ahead=(vale.Size.Center-alder).normalized;
                var across=Vector2.Perpendicular(ahead);
                var line=new List<Section>();
                for (int i=0;i<ring;i++)
                {
                    float turn=((float)i/(ring-1)-.5f)*200*Mathf.Deg2Rad;
                    line.Add(game.StageCheck(1,i%3==1 ? Role.Guard : Role.Line,
                        Ground(game,alder+(ahead*Mathf.Cos(turn)+across*Mathf.Sin(turn))*20)));
                }
                if (ring==0) line.AddRange(new[]
                {
                    game.StageCheck(1,Role.Guard,Ground(game,alder+ahead*18+across*5)),
                    game.StageCheck(1,Role.Line,Ground(game,alder+ahead*14-across*10)),
                    game.StageCheck(1,Role.Line,Ground(game,alder+ahead*10+across*18))
                });
                if (outpost) line.Add(game.StageCheck(1,Role.Line,Ground(game,alder+ahead*65)));
                Hold(game,line.ToArray());
                var watch=new RivalWatch(game);
                for (int t=0;t<minutes*1200 && game.Winner==0;t++)
                {
                    game.Tick();
                    watch.Observe();
                }
                foreach (var a in watch.Arrivals)
                {
                    tally.Warnings.Add(a.warning);
                    if (a.main) tally.Main.Add(a.warning);
                    if (a.warning<=0) ++tally.Unseen;
                    if (a.warning<15) ++tally.Sudden;
                }
                tally.Arrivals+=watch.Arrivals.Count;
                int wave=watch.Wave(out int start);
                tally.Wave=Mathf.Max(tally.Wave,wave);
                // Preserve the original assignment. At debrief the group may
                // already have new orders, or have left the field altogether.
                if (wave>MaxWave)
                {
                    int end=watch.Arrivals[start].tick+Window;
                    for (int i=start;i<watch.Arrivals.Count && watch.Arrivals[i].tick<end;i++)
                    {
                        var a=watch.Arrivals[i];
                        tally.Detail+=$" [tick {a.tick} {a.call} at {a.at}, {a.task}]";
                    }
                }
                int failures=tally.Failures, changed=tally.Changed;
                Score(game.Resident,tally);
                foreach (var op in game.Resident.Operations)
                {
                    if (op.Kind is not (Approach.Advance or Approach.Flank) || (op.Objective-alder).sqrMagnitude>=60*60) continue;
                    int first=watch.Arrivals.FindIndex(a => a.main && a.tick>=op.Start && (op.End<0 || a.tick<=op.End));
                    if (first>=0) tally.Sides.Add(watch.Arrivals[first].at-alder);
                }
                foreach (var pair in watch.Tasks) tally.Detail+=$" [{pair.Key} {pair.Value}]";
                tally.Detail+=$" seed {seed}: {watch.Arrivals.Count} arrivals, wave {wave}, {game.Resident.Operations.Count} operations, "+
                    $"adapted {tally.Changed-changed}/{tally.Failures-failures}, winner {game.Winner} at {game.Seconds/60:F1} min;";
            }
            return tally;
        }

        internal sealed class Wall
        {
            internal int Losses, Entries, Sections, Answers, Hits, Attacks, Avoided, Exposed, Close;
            internal readonly Dictionary<string,int> Tasks=new(), CloseTasks=new();
            public override string ToString() =>
                $"infantry lost to the tanks {Losses}, entries into their reported fire {Entries} by {Sections} sections ({Exposed} group-seconds in it, {Close} within 70 m), "+
                $"anti-armour brought {Answers} (hits on tanks {Hits}), attacks on Alder off the tanks' axis {Avoided}/{Attacks}; entered on: "+
                string.Join(", ",System.Linq.Enumerable.Select(Tasks,pair => $"{pair.Key} {pair.Value}"))+"; seconds within 70 m on: "+
                string.Join(", ",System.Linq.Enumerable.Select(CloseTasks,pair => $"{pair.Key} {pair.Value}"));
        }

        // Two tanks parked thirty metres out on the way from Thorn, a rifle
        // squad at the FOB. Ten minutes from the first resident group within
        // the tanks' sight: infantry the tanks shoot down, how often a group
        // walks into ground the tanks were reported to cover, whether armour or
        // anti-armour teams come for them, and whether attacks on Alder take
        // another axis.
        internal static Wall TankWall(Vale vale,int[] seeds)
        {
            var wall=new Wall();
            foreach (int seed in seeds)
            {
                var game=Game(vale,seed,Difficulty.Veteran);
                var alder=game.Company.Sites[0].Position;
                var ahead=(vale.Size.Center-alder).normalized;
                var across=Vector2.Perpendicular(ahead);
                var tanks=new[]
                {
                    game.StageCheck(1,Role.Tank,alder+ahead*30+across*7),
                    game.StageCheck(1,Role.Tank,alder+ahead*30-across*7)
                };
                var rifles=game.StageCheck(1,Role.Line,Ground(game,alder+ahead*8));
                Hold(game,tanks[0],tanks[1],rifles);
                var keys=new HashSet<int>{ tanks[0].Leader.Key,tanks[1].Leader.Key };
                var struck=new HashSet<Person>();
                // When each group was last in the tanks' fire: an entry is a
                // group coming into it after half a minute out of it.
                var inside=new Dictionary<int,int>();
                var entered=new HashSet<int>();
                var answered=new HashSet<int>();
                int start=-1, reported=-1;
                for (int t=0;t<25*1200 && game.Winner==0 && (start<0 || game.Ticks-start<10*1200);t++)
                {
                    game.Tick();
                    int now=game.Ticks;
                    var shots=game.Shots;
                    for (int i=shots.Count-1;i>=0 && shots[i].Tick==now;i--)
                    {
                        var shot=shots[i];
                        if (shot.Weapon!=Weapon.Cannon || !shot.Hit) continue;
                        foreach (var tank in tanks)
                        {
                            var gunner=tank.Leader;
                            if (shot.Side>0 && gunner.Target!=null && gunner.FireUntil==now+12 &&
                                (shot.Muzzle.Ground()-gunner.Position).sqrMagnitude<9 && gunner.Target.Team.Stats.Human)
                                struck.Add(gunner.Target);
                        }
                    }
                    if (now%20!=0) continue;
                    if (reported<0)
                        foreach (var c in game.ResidentDesk.Contacts.Values)
                            if (keys.Contains(c.Key)) { reported=now; break; }
                    foreach (var s in game.Teams(-1))
                    {
                        if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                        bool covered=false;
                        float nearest=float.MaxValue, seen=float.MaxValue;
                        foreach (var tank in tanks)
                        {
                            if (!tank.Leader.Mobile) continue;
                            float d=(tank.Position-s.Position).magnitude;
                            nearest=Mathf.Min(nearest,d);
                            if (d<100 && s.Stats.Human && game.Map.ClearView(tank.Position,tank.Stats.Eye,s.Position,s.Stats.Eye))
                            {
                                covered=true;
                                seen=Mathf.Min(seen,d);
                            }
                        }
                        if (start<0 && nearest<115) start=now;
                        if (start<0) continue;
                        if ((s.Role==Role.AntiArmor || s.Armored) && nearest<110) answered.Add(s.Id);
                        // The anti-armour teams' job is to go there.
                        if (!covered || reported<0 || s.Role==Role.AntiArmor) continue;
                        ++wall.Exposed;
                        if (seen<70)
                        {
                            ++wall.Close;
                            string order=game.ResidentDesk.Units[s.Id].Task ?? "none";
                            wall.CloseTasks.TryGetValue(order,out int m);
                            wall.CloseTasks[order]=m+1;
                        }
                        bool was=inside.TryGetValue(s.Id,out int last) && now-last<=600;
                        inside[s.Id]=now;
                        if (was) continue;
                        ++wall.Entries;
                        string task=game.ResidentDesk.Units[s.Id].Task ?? "none";
                        wall.Tasks.TryGetValue(task,out int n);
                        wall.Tasks[task]=n+1;
                        entered.Add(s.Id);
                    }
                }
                foreach (var p in struck)
                    if (p.Health is Condition.Unable or Condition.Dead) ++wall.Losses;
                foreach (var tank in tanks) wall.Hits+=tank.Leader.Injuries;
                wall.Sections+=entered.Count;
                wall.Answers+=answered.Count;
                foreach (var op in game.Resident.Operations)
                {
                    if (op.Kind==Approach.Stop || (op.Objective-alder).sqrMagnitude>=60*60 || start<0 || op.Start<start) continue;
                    ++wall.Attacks;
                    if (Vector2.Angle(op.Main-op.Objective,ahead)>=35) ++wall.Avoided;
                }
            }
            return wall;
        }
    }
}
