#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Key=UnityEngine.InputSystem.Key;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static IEnumerator Raids()
        {
            yield return Raid(false);
            yield return Raid(true);
        }

        // The heaviest moment the checks know (Skirmish.StageWorst) at 4x, the
        // camera moving between the fight at the market, the digging and the
        // whole district. Logs what every simulation and view system cost.
        // Fixed 60 Hz capture at 4x. Apply scripted impacts to the ordinary
        // siege path; no dependency on opposing orders or frame wall time.
        // The mark on a squad that stands alone, one click on it, and word when the relief is there.
        static IEnumerator SendRelief()
        {
            mouse.MakeCurrent();
            keyboard.MakeCurrent();
            Fresh(new MatchRules(BattleMode.TownControl));
            var (town,held,free,enemies)=game.StageLastStand();
            yield return InspectFor(held.Position,false,60);
            for (int i=0;i<120*Production.TicksPerSecond && field.Relief.Of(held.Id)==null;i++) { game.Tick(); field.Relief.Update(game); }
            Require(field.Relief.Of(held.Id)!=null ? null : "Nobody called for relief");
            foreach (var enemy in enemies) enemy.DirectFire(game.Ticks,hold:true);
            field.Selection.Clear();
            // The badges glide after the squads across the skipped minutes.
            yield return InspectFor(held.Position,false,120);
            Save("LastStand");
            int issued=free.Issued;
            yield return Click(Action.Relieve,held.Id);
            yield return Laid();
            Require(field.Relief.Of(held.Id)?.Helper==free && free.Issued==issued+1 && field.Selection.Count==0 ? null :
                $"The click sent {field.Relief.Of(held.Id)?.Helper?.Call ?? "nobody"} instead of {free.Call}, {free.Issued-issued} orders, {field.Selection.Count} selected: {field.Message}");
            Require((free.Destination-game.MoveGoal(town.BlockCenter(0))).magnitude<8 ? null : $"The relief goes to {free.Destination}");
            Save("ReliefComing");
            string word=free.Call+" has reached "+held.Call;
            for (int i=0;i<300 && !game.OwnDesk.Log.Any(item=>item.Text==word);i++)
            {
                if (field.Relief.Of(held.Id) is { } stand) stand.Until=game.Ticks+2*Production.TicksPerSecond;
                game.AdvanceTicks(Production.TicksPerSecond);
                yield return null;
            }
            yield return Laid();
            Require(game.OwnDesk.Log.Any(item=>item.Text==word) && field.Relief.Of(held.Id)==null ? null : "Nobody said that the relief was there");
        }

        static IEnumerator WitnessedWreck()
        {
            var observer=game.Teams(1)[0].Leader;
            Require(game.Map.Routes.Nearest(observer.Position+Vector2.right*7,Travel.Wheel,out var at)
                ? null : "No ground for the visible truck");
            yield return InspectFor(at,false,60);
            field.Act(Action.Speed,FieldGame.HalfSpeed);
            // Keep the truck alive until the scripted loss. Live simulation
            // can otherwise resolve the encounter during the recording lead-in.
            if (!field.Paused) field.Act(Action.Pause);
            var truck=game.StageCheck(-1,Role.Hauler,at).Leader;
            game.AdvancePoseClock();
            yield return Frames(6);
            Require(field.View.DisplayedAlpha(truck.Key,out _)>0 ? null : "No visible enemy truck");
            Save("WreckBefore");
            bool flare=false,metal=false,fire=false;
            int frame=0;
            void Observe()
            {
                if (++frame==6)
                {
                    Require(truck.Mobile && field.Paused ? null : "The staged truck was lost before the recording");
                    field.Act(Action.Pause);
                    game.AdvancePoseClock();
                    truck.Wound(false,game.Ticks,truck.Team.Durability,source:new HitSource(null,BattleCause.IED));
                    game.RecordWrecks();
                    Require(game.WitnessedLoss(truck.Key,game.Ticks)?null:"Visible loss was not recorded");
                }
                if (frame<=6) return;
                if (frame==7) Require(!AudioListener.pause ? null : "Wreck listener did not resume");
                foreach (var voice in field.Sounds.PlayingSounds)
                {
                    if (voice.Gain<=0) continue;
                    flare|=voice.Sound.Clip.name.StartsWith("Flare",StringComparison.Ordinal);
                    metal|=voice.Sound.Clip.name.StartsWith("Armour",StringComparison.Ordinal);
                }
                fire|=field.View.Burning.Count>0;
                if (frame==11) Save("WreckFlash");
            }
            // Resume takes effect next Update. Let the paused listener finish before advancing the loss tick.
            using var film=DetailFilm.Open("Wreck");
            yield return Recording("Wreck",150,0,Observe,film,afterPose:true);
            Save("WreckAfter");
            float alpha=field.View.DisplayedAlpha(truck.Key,out _);
            Debug.Log($"Witnessed wreck: hull {alpha}, fire {fire}, flare {flare}, metal {metal}");
            Require(alpha>.99f && fire && flare && metal ? null : "Incomplete visible loss or missing audio");
        }

        // A sighting near Thorn must not strand a checkpoint pair when the
        // local response ends. Preserve the deadline and reject an early rush.
        static IEnumerator Enemy()
        {
            var home=game.Company.Yard;
            var thorn=game.Rival.Sites[0].Position;
            game.AdvanceSeconds(270);
            var post=thorn+(home-thorn).normalized*40;
            if (game.Map.Routes.Nearest(post,Travel.Foot,out var open,10)) post=open;
            game.StageCheck(1,Role.Line,post);
            game.AdvanceSeconds(3);
            rig.Frame(Vector2.Lerp(thorn,post,.45f));
            yield return SaveAfter(40,"EnemyBase");
            Section raider=null;
            int secured=0,forward=0;
            float closest=float.PositiveInfinity;
            // One stop is taken. The others have the time the buyer reckons with for an advance from there to our yard.
            int due=game.Ticks+(int)(Commander.AdvanceTicks*Vector2.Distance(game.Resident.Operations[0].Objective,home)/250);
            bool consolidated=false;
            for (int i=0;game.Ticks<due && raider==null && game.Winner==0;i++)
            {
                game.Tick();
                if (!consolidated && game.Resident.Secured==3)
                {
                    consolidated=true;
                    var last=game.Resident.Operations.FindLast(o=>o.End>=0 && !o.Failed).Objective;
                    // The first march is for the men who still come up from Thorn, the second for the raid from there to our yard.
                    // Both go round what stands in the way.
                    float March(Vector2 from,Vector2 to)
                    {
                        var path=new List<Vector2>();
                        // In metres of level, firm ground, as the squads themselves reckon: a slope takes longer than it is long.
                        float way=game.Map.Routes.Plan(from,to,Travel.Foot,path) ? game.Map.Routes.Ride(from,path,0,null) : Vector2.Distance(from,to);
                        return Laws.MarchTime(Profile.Roster[(int)Role.Line].Speed,way);
                    }
                    due=game.Ticks+(int)((March(thorn,last)+March(last,home))*Production.TicksPerSecond);
                }
                if (i%20!=0) continue;
                int built=game.Structures.Count(b=>b.BuiltBy<0 && !b.Collapsed && Vector2.Distance(b.Center,thorn)>50);
                if (game.Resident.Secured!=secured || built!=forward)
                    Debug.Log($"ENEMY at {game.Seconds:F0} s: {secured=game.Resident.Secured} checkpoints, {forward=built} forward posts, {game.Resident.Attacks} attacks, nearest squad {closest:F0} m");
                foreach (var s in game.Teams(-1))
                {
                    // A gun squad on the attack is as much of a raid as riflemen.
                    if (!s.Stats.Human || s.Role!=Role.Line && s.Accepted.Purpose!=MovePurpose.Attack || s.Wiped || !s.Leader.Mobile) continue;
                    closest=Mathf.Min(closest,Vector2.Distance(s.Position,home));
                    // It has arrived once it stands on our base's ground, or its attack is in a fight with men who do.
                    if (game.AtBase(s.Position) || s.Accepted.Purpose==MovePurpose.Attack &&
                        s.People.Any(p=>p.Mobile && p.Target is { } seen && game.AtBase(seen.Position))) { raider=s; break; }
                }
            }
            int posts=game.Structures.Count(b=>b.BuiltBy<0 && !b.Collapsed && Vector2.Distance(b.Center,thorn)>50);
            string progress=$"{game.Seconds:F0} s, {game.Resident.Secured} checkpoints, {posts} forward posts, "+
                $"{game.Resident.Attacks} attacks, nearest mobile squad {closest:F1} m, "+
                $"{(consolidated ? "raid" : "third checkpoint")} due by {due*Skirmish.Step:F0} s";
            Debug.Log("ENEMY after scout distraction: "+progress);
            Require(raider!=null && game.Resident.Secured==3 && posts>=2
                ? null : "Thorn failed to consolidate and reach Alder: "+progress);
        }

        // -observe-match Holdout [-idle-company] [-capture-detail]. No staged units,
        // bonus resources or interruptions. The spectator reads both sides, the
        // commanders still have only their own orders and incoming reports.
        static IEnumerator ObserveMatch(string mode)
        {
            var rules=new MatchRules(Enum.Parse<BattleMode>(mode));
            bool record=Flag("-capture-detail"), idle=Flag("-idle-company");
            string take=idle ? mode+"Idle" : mode;
            field.Prefs.FogOfWar.Choose(0);
            field.Prefs.Clock.Choose(1);
            field.Restart(rules);
            CheckOpening();
            if (!idle) game.EnableDuel();
            field.Act(Action.Speed,4);
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Footage"));
            Directory.CreateDirectory(folder);
            using var log=new StreamWriter(Path.Combine(folder,take+".tsv"));
            using var movie=DetailFilm.Open(take);
            var watch=new RivalWatch(game);
            const int fps=20;
            int frame=0, pace=Time.captureFramerate;
            var samples=new List<float>();
            bool hearing=false;
            try
            {
                if (record)
                {
                    Time.captureFramerate=fps;
                    field.Act(Action.Pause);
                    yield return FrameFor(game.Rival.Yard,27,1);
                    Require(game.Ticks==0 && field.Paused && field.View.RevealEnemies ? null : "Observer missed opening");
                    hearing=AudioRenderer.Start();
                    Require(hearing && AudioSettings.speakerMode==AudioSpeakerMode.Stereo ? null : "No stereo listener");
                    field.Act(Action.Pause);
                }
                int end=-1;
                while (true)
                {
                    if (end<0 || end==frame) watch.Snapshot(log,frame);
                    if (game.Ticks%1200==0 && end<0)
                    {
                        Debug.Log($"OBSERVER {mode} tick={game.Ticks} frame={frame} groups={game.Sections(-1).Count} stops={game.Resident.Secured}");
                        log.Flush();
                    }
                    if (record)
                    {
                        movie.Write();
                        CaptureAudioFrame(samples,2);
                    }
                    if (game.Winner!=0)
                    {
                        if (end<0) end=frame;
                        if (!record || frame-end>=fps*4-1) break;
                    }
                    ++frame;
                    if (record)
                    {
                        if (end<0) watch.Follow(rig,frame,fps);
                        yield return null;
                        Require(end>=0 || game.Ticks==frame*4 || game.Winner!=0 ? null : $"Capture drift at {frame} / {game.Ticks}");
                    }
                    else
                    {
                        game.AdvanceUntil(4,()=>game.Winner!=0);
                    }
                }
                watch.Debrief(log);
                Require(!record || field.Menu==Panel.Report ? null : "No final report");
                Debug.Log($"OBSERVER completed {mode} {game.Result} tick={game.Ticks} frames={frame+1} hash={game.StateHash():x}");
            }
            finally
            {
                if (hearing) AudioRenderer.Stop();
                Time.captureFramerate=pace;
            }
            if (record) Wave(Path.Combine(folder,take+".wav"),samples,AudioSettings.outputSampleRate,2);
        }

        // -check-battle or -check-battle-redsalt [-capture-detail]. Two commanders fight for the towns on each map, seen
        // as a player sees it: the opening, the first truck dropping its squad and turning for
        // home, then the hottest fight after minute eight. Rifle fire then stops two trucks, one
        // for its owner to repair and one for a rival squad to take.
        static IEnumerator Battle(District map)
        {
            yield return Deploy(map,Town.Long);
            yield return SaveAfter(12,map+"Opening");
            game.EnableDuel();

            var rides=new Dictionary<int,Section>();
            Section carrier=null;
            for (int i=0;i<5*60*Production.TicksPerSecond && carrier==null;i++)
            {
                game.Tick();
                foreach (var s in game.Teams(1))
                    if (s.Riding!=null) rides[s.Id]=s.Riding;
                    else if (rides.TryGetValue(s.Id,out var ride))
                    {
                        rides.Remove(s.Id);
                        if (ride.Leader.Mobile) carrier=ride;
                    }
            }
            Require(carrier!=null ? null : $"{map}: no truck dropped a squad in five minutes");
            Debug.Log($"BATTLE {map}: {carrier.Call} dropped its squad at {game.Seconds:F0} s, {carrier.Position}");
            yield return ResumeAt(carrier.Position,26);
            using (var film=DetailFilm.Open(map+"Turn"))
            {
                int frame=0;
                yield return Recording(map+"Turn",26*30,0,()=>
                {
                    rig.Frame(Vector2.Lerp(rig.Focus,carrier.Position,.04f),26);
                    if (frame++%60==0) Save($"{map}Turn{frame/60:00}",jpg:true);
                },film,afterPose:true);
            }

            // Shots stay on the list for under two seconds, so a cluster of them is a live fight.
            int Heat(out Vector2 at,float reach=45)
            {
                int best=0;
                at=default;
                foreach (var a in game.Shots)
                {
                    int near=0;
                    var from=a.Muzzle.Ground();
                    foreach (var b in game.Shots) if (b.Seen && (b.Muzzle.Ground()-from).sqrMagnitude<reach*reach) ++near;
                    if (a.Seen && near>best) (best,at)=(near,from);
                }
                return best;
            }
            int start=8*60*Production.TicksPerSecond, heat=0;
            var hot=Vector2.zero;
            while (game.Ticks<start && game.Winner==0) game.Tick();
            while (game.Winner==0 && (heat=Heat(out hot))<Mathf.Lerp(16,3,(game.Ticks-start)/6000f)) game.Tick();
            Require(game.Winner==0 ? null : $"{map}: the match ended before minute eight's fight");
            Debug.Log($"BATTLE {map}: {heat} shots within 45 m of {hot} at {game.Seconds/60:F1} min, "+
                $"{game.Company.Count} company and {game.Rival.Count} rival units, score {game.CompanyScore}:{game.RivalScore}");
            yield return ResumeAt(hot,42);
            using (var film=DetailFilm.Open(map+"Fight"))
            {
                int frame=0, saved=0, last=0;
                yield return Recording(map+"Fight",24*30,0,()=>
                {
                    // Close in, cut to whoever is firing and hold still. A pan arrives after the shooting.
                    bool near=frame/180%2==1;
                    bool firing=game.Shots.Any(shot => shot.Seen && (shot.Muzzle.Ground()-hot).sqrMagnitude<9*9);
                    if (near ? frame%180==0 || frame%60==0 && !firing : frame%30==0)
                        if (Heat(out var next,near ? 9 : 45)>(near ? 0 : 2)) hot=next;
                    rig.Frame(near ? hot : Vector2.Lerp(rig.Focus,hot,.02f),near ? 20 : 42);
                    ++frame;
                    if (frame-last<45 || !firing && frame-last<90) return;
                    last=frame;
                    Save($"{map}Fight{++saved:00}",jpg:true);
                },film,afterPose:true);
            }

            // The player's own units under the cursor: a squad in the fight, then a vehicle.
            foreach (bool human in new[]{true,false})
            {
                Group pick=null;
                foreach (var g in game.Groups)
                    if (g.Ready && g.Stats.Human==human && (human || g.Role is Role.Tank or Role.IFV or Role.AFV or Role.Hauler) &&
                        (pick==null || (g.Position-hot).sqrMagnitude<(pick.Position-hot).sqrMagnitude)) pick=g;
                if (pick==null) continue;
                field.Act(Action.Group,pick.Id);
                yield return ResumeAt(pick.Position,30);
                yield return SaveAfter(20,$"{map}{(human ? "Squad" : "Vehicle")}Card");
            }

            yield return Stopped(map.ToString());
        }

        // The same hits a rifleman lands. Both commanders act on their own reports from there.
        static IEnumerator Stopped(string map)
        {
            int fog=field.Prefs.FogOfWar.Selected;
            field.Prefs.FogOfWar.Choose(0);
            field.Selection.Clear();
            var home=game.Company.Yard;
            var away=(game.Map.Size.Center-home).normalized;
            IEnumerator Shot(Vector2 at,float span,string name)
            {
                yield return ResumeAt(at,span);
                yield return SaveAfter(8,map+name);
            }

            // The player's squad takes one first. In the middle of a fight nobody may be free, so the battle goes on
            // until somebody is. Its commander may call a squad away and enemies may drive it off, then the next free one tries.
            // One that stays on the job and is not fired at for a minute and a half has to have the truck.
            Vector2 spot=default;
            Section gained=null;
            var ended=new List<string>();
            while (gained==null && ended.Count<3)
            {
                Section spoil=null;
                Group hands=null;
                bool fresh=false;
                int first=game.Ticks;
                for (;;)
                {
                    var truck=Profile.Roster[(int)Role.Hauler];
                    if (Skirmish.CaptureExpense(game.Company,truck,game.Rival.Faction)!=null && (game.Ticks-first)%(60*Production.TicksPerSecond)==0)
                    {
                        // Its commander may have spent every slot and store. Room and price are not what this checks.
                        game.Prebuild(Works.Bunkhouse);
                        game.Company.Supplies+=Skirmish.CaptureCost(truck,game.Rival.Faction);
                        game.Company.Personnel+=truck.PersonnelFor(game.Rival.Faction);
                    }
                    // Nor is how busy its squads are. After five minutes with nobody free a fresh one reports at the yard.
                    if (!fresh && game.Ticks-first>=300*Production.TicksPerSecond)
                    {
                        fresh=true;
                        game.StageCheck(1,Role.Line,home+away*30);
                    }
                    bool room=Skirmish.CaptureExpense(game.Company,truck,game.Rival.Faction)==null;
                    foreach (var g in game.Groups.OrderBy(g => (g.Position-home).sqrMagnitude).ToArray())
                    {
                        if (!room) break;
                        // The rule itself says who has two fit men free on foot. With no vehicle beside the squad it then asks for one.
                        if (!g.Ready || g.Role!=Role.Line || g.Contact || g.Garrison>=0 ||
                            game.CaptureOrder(g,g.Position,false)!="Choose an abandoned or disabled enemy vehicle") continue;
                        for (int i=0;i<8 && spoil==null;i++)
                        {
                            float turn=i*Mathf.PI/4;
                            var at=g.Position+new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*16;
                            if (!game.Map.ClearPlot(at,5) || !game.Map.ClearView(g.Position,1.5f,at,1.5f)) continue;
                            spoil=game.StageCheck(-1,Role.Hauler,at);
                        }
                        if (spoil==null) continue;
                        hands=g;
                        break;
                    }
                    if (spoil!=null || game.Winner!=0 || game.Ticks-first>=600*Production.TicksPerSecond) break;
                    game.AdvanceSeconds(2);
                }
                Debug.Log($"BATTLE {map}: a squad was free after {(game.Ticks-first)*Skirmish.Step:F0} s");
                Require(spoil!=null ? null : map+": no free company squad to take a truck in ten minutes");
                game.StageStop(spoil);
                string refusal=null;
                for (int i=0;i<4*Production.TicksPerSecond;i++)
                {
                    game.Tick();
                    // Its commander sends the nearest squad by himself, often this one.
                    refusal=game.Company.Claims.Exists(claim => claim.Squad==hands) ? null : game.CaptureOrder(hands,spoil.Position,true);
                    if (refusal==null) break;
                }
                Require(refusal==null ? null : $"{map}: {hands.Call} can't take the stopped truck: {refusal}");
                spot=spoil.Position;
                var squad=game.Teams(1)[hands.Id];
                int asked=game.Ticks,calm=90*Production.TicksPerSecond;
                while (calm>0 && gained==null && game.Winner==0)
                {
                    game.Tick();
                    foreach (var s in game.Teams(1)) if (s.EquipmentSide==-1 && (s.Position-spot).sqrMagnitude<12*12) gained=s;
                    if (gained==null && !game.Company.Claims.Exists(claim => claim.Squad==hands)) break;
                    if (!squad.People.Any(p => p.Pinned || p.UnderFire(game.Ticks))) calm--;
                    if (game.Ticks-asked==150) yield return Shot(spot,20,"Capturing");
                }
                Require(calm>0 || gained!=null ? null : $"{map}: {hands.Call} never took the stopped truck, and nobody fired at it for 90 s");
                Require(game.Winner==0 ? null : map+": the battle was over before a squad had the truck");
                if (gained==null) ended.Add($"{hands.Call} after {(game.Ticks-asked)*Skirmish.Step:F0} s, \"{hands.Task}\", {squad.People.Count(p => p.Mobile)} of {squad.People.Length} on their feet");
                Debug.Log($"BATTLE {map}: "+(gained!=null ? $"{hands.Call} took a rival truck at {game.Seconds:F0} s, {(game.Ticks-asked)*Skirmish.Step:F0} s after the order" : "left the truck again: "+ended[^1]));
            }
            Require(gained!=null ? null : $"{map}: three squads left the stopped truck again: {string.Join("; ",ended)}");
            yield return Shot(spot,20,"Captured");

            // A stopped truck of the company's own first, while the battle is young enough to outlast both. It has five minutes in which
            // no truck of ours is on its way to it or at work on it, and nobody who could mend it is busy with another vehicle.
            var own=game.StageCheck(1,Role.Hauler,home+away*70);
            game.StageStop(own);
            yield return Shot(own.Position,24,"Stopped");
            int left=300*Production.TicksPerSecond;
            bool Coming() => own.Leader.Aid>0 || game.Groups.Any(g => g.Role==Role.Hauler && g.Id!=own.Id && !g.Safe && !g.Disabled && g.EnRoute && (g.Destination-own.Position).sqrMagnitude<20*20);
            bool Elsewhere() => game.Groups.Any(g => g.Id!=own.Id && !g.Safe && g.Task!=null && (g.Task.StartsWith("Repair",StringComparison.Ordinal) || g.Task.StartsWith("Tow",StringComparison.Ordinal)));
            var errands=new Dictionary<int,string>();
            bool working=false;
            int heard=game.Desk(1).Log.Count>0 ? game.Desk(1).Log.Max(line => line.Serial) : -1;
            while (left>0 && own.Leader.Crew.Disabled && !own.Wiped && game.Winner==0)
            {
                game.Tick();
                if (!Coming() && !Elsewhere()) left--;
                foreach (var g in game.Groups)
                {
                    if (g.Safe || g.Task==null || !g.Task.StartsWith("Repair",StringComparison.Ordinal) && !g.Task.StartsWith("Tow",StringComparison.Ordinal)) continue;
                    var hurt=game.Groups.Where(h => h!=g && !h.Safe && h.Vehicle!=null && g.Task.EndsWith(h.Call,StringComparison.Ordinal)).FirstOrDefault();
                    var hull=hurt==null ? null : game.Teams(1)[hurt.Id];
                    var helper=game.Teams(1)[g.Id];
                    // The last metres, where a repair either begins or is given up.
                    if (hull!=null && game.Ticks%(4*Production.TicksPerSecond)==0 && (helper.Position-hull.Position).sqrMagnitude<60*60)
                        Debug.Log($"BATTLE {map}: {g.Call} is {Vector2.Distance(helper.Position,hull.Position):F1} m from {hurt.Call} at {game.Seconds:F0} s, at {helper.Position:F1}, {helper.Leader.Velocity.magnitude:F1} m/s, "+
                            $"{helper.Leader.Duty}, goal {helper.Leader.Goal:F1}, {(g.EnRoute ? "on the way" : "not on the way")} to {g.Destination:F1}, last word {g.Reply}, hull's repair {hull.Leader.Aid:F2}, supplies {game.Company.Supplies:F0}");
                    string errand=$"{g.Task} at {g.Destination:F0}";
                    if (errands.TryGetValue(g.Id,out var before) && before==errand) continue;
                    errands[g.Id]=errand;
                    Debug.Log($"BATTLE {map}: {g.Call} at {g.Position:F0} is sent at {game.Seconds:F0} s: {errand}"+(hull==null ? "" :
                        $"; it stands at {hull.Position:F0}, {hull.Leader.Velocity.magnitude:F1} m/s, {(hull.Leader.Crew.Disabled ? "disabled" : "able to drive")}, on its way to {hurt.Destination:F0}: {hurt.Task ?? "nothing"}"));
                }
                foreach (var line in game.Desk(1).Log)
                {
                    if (line.Serial<=heard) continue;
                    heard=line.Serial;
                    if (line.Text.Contains("Truck") || line.Text.Contains("epair")) Debug.Log($"BATTLE {map}: company log at {game.Seconds:F1} s: {line.Text}");
                }
                if (!working && own.Leader.Aid>0)
                {
                    working=true;
                    yield return Shot(own.Position,24,"Repairing");
                }
            }
            Debug.Log($"BATTLE {map}: own truck {(own.Wiped ? "lost" : own.Leader.Crew.Disabled ? "still stopped" : "repaired")} at {game.Seconds:F0} s, {game.Company.Supplies:F0} supplies");
            if (own.Leader.Crew.Disabled)
                foreach (var g in game.Groups)
                    if (g.Role==Role.Hauler && !g.Safe && g.Id!=own.Id)
                        Debug.Log($"BATTLE {map}: {g.Call} {(g.Position-own.Position).magnitude:F0} m away, {g.Order} to {(g.Destination-own.Position).magnitude:F0} m, "+
                            $"{game.Teams(1)[g.Id].Reserve} rounds aboard{(g.Disabled ? ", stopped too" : g.EnRoute ? ", driving" : ", parked")}");
            yield return Shot(own.Position,24,"Repaired");
            bool mended=!own.Wiped && !own.Leader.Crew.Disabled;

            // The rival can have a truck once a squad of his has nothing else on its hands.
            // By his own rule he sends somebody only then.
            Section thief=null;
            var truckStats=Profile.Roster[(int)Role.Hauler];
            string Expense() => Skirmish.CaptureExpense(game.Rival,truckStats,game.Company.Faction);
            bool Idle(Section s) => s.Role==Role.Line && !s.Wiped && !s.Safe && s.Riding==null && s.Garrison==null && !game.Desk(-1).Units[s.Id].Contact &&
                s.People.Count(p => Town.CanHold(p) && !p.Pinned && !p.UnderFire(game.Ticks))>=3;
            for (int i=0;i<900*Production.TicksPerSecond && thief==null && game.Winner==0;i++)
            {
                game.Tick();
                if (i%Production.TicksPerSecond==0 && Expense()==null)
                    foreach (var s in game.Teams(-1))
                        if (Idle(s) && (thief==null || (s.Position-home).sqrMagnitude>(thief.Position-home).sqrMagnitude)) thief=s;
            }
            Require(thief!=null ? null : $"{map}: for fifteen minutes no rival squad was free to take a truck: {Expense() ?? "a slot was free"}");
            Debug.Log($"BATTLE {map}: {thief.Call} is free to take a truck at {game.Seconds:F0} s");
            var prize=game.StageCheck(1,Role.Hauler,thief.Position+away*30);
            game.StageStop(prize);
            var from=prize.Position;
            Section taken=null;
            // The rival has four minutes in which he could have it for the asking and sends nobody. While a squad is on its way,
            // no slot is free or nobody within ninety metres has three men and his peace (Commander.SecureVehicles), the clock stands
            // still. After two such minutes the truck stops beside somebody else.
            left=240*Production.TicksPerSecond;
            int lonely=0;
            bool Someone() => game.Teams(-1).Any(s => Idle(s) && (s.Position-from).sqrMagnitude<90*90);
            int sent=0;
            VehicleClaim going=null;
            bool approach=false;
            string view=null;
            heard=game.Desk(-1).Log.Count>0 ? game.Desk(-1).Log.Max(line => line.Serial) : -1;
            // It is settled once the rival drives the truck, the fight over it has shot it to pieces or the company has manned it again.
            // One that still stands there at the end was left alone.
            bool Manned() => !prize.Wiped && !prize.Leader.Crew.Disabled;
            while (left>0 && taken==null && !prize.Wiped && !Manned() && game.Winner==0)
            {
                game.Tick();
                foreach (var s in game.Teams(-1)) if (s.EquipmentSide==1 && (s.Position-from).sqrMagnitude<30*30) taken=s;
                var now2=game.Rival.Claims.Find(claim => claim.Hull==prize.Leader);
                if (now2!=null && now2!=going) sent++;
                if (now2==null && going!=null && taken==null)
                    Debug.Log($"BATTLE {map}: {going.Squad.Call} gave the truck up at {game.Seconds:F1} s, {(game.Teams(-1)[going.Squad.Id].Position-from).magnitude:F0} m from it, "+
                        $"{game.Teams(-1)[going.Squad.Id].People.Count(p => Town.CanHold(p))} fit{(game.Teams(-1)[going.Squad.Id].People.Any(p => p.UnderFire(game.Ticks)) ? ", under fire" : "")}, last order {going.Squad.Task}");
                going=now2;
                if (going==null && Expense()==null)
                {
                    if (Someone()) (left,lonely)=(left-1,0);
                    else if (++lonely>120*Production.TicksPerSecond && game.Teams(-1).Where(Idle).OrderByDescending(s => (s.Position-home).sqrMagnitude).FirstOrDefault() is { } next)
                    {
                        thief=next;
                        lonely=0;
                        prize.Leader.ReplayAt(next.Position+away*30,away);
                        from=prize.Position;
                        approach=false;
                        Debug.Log($"BATTLE {map}: nobody near the truck for two minutes, now it stands beside {next.Call} at {game.Seconds:F0} s");
                    }
                }
                string now="out of sight";
                foreach (var hull in game.Resident.Hulls)
                    if ((hull.at-from).sqrMagnitude<9)
                        now=Skirmish.CaptureExpense(game.Rival,hull.stats,hull.equipment) ?? (hull.progress<0 ? "free to take" : hull.progress==0 ? "claimed" : "being taken");
                if (now!=view)
                    Debug.Log($"BATTLE {map}: rival's view of the stopped truck at {game.Seconds:F1} s: {view=now}, {thief.Call} {(thief.Position-from).magnitude:F0} m away, "+
                        $"{thief.People.Count(p => Town.CanHold(p))} fit{(thief.People.Any(p => p.UnderFire(game.Ticks)) ? ", under fire" : "")}, {game.Rival.Count} units, {game.Rival.Supplies} supplies");
                foreach (var line in game.Desk(-1).Log)
                {
                    if (line.Serial<=heard) continue;
                    heard=line.Serial;
                    if (!line.Text.Contains("Capture") && !line.Text.Contains("ecure")) continue;
                    var near=game.Teams(-1).Where(s => s.Stats.Human && !s.Wiped).OrderBy(s => (s.Position-from).sqrMagnitude).First();
                    Debug.Log($"BATTLE {map}: rival log at {game.Seconds:F1} s: {line.Text}; {near.Call} {(near.Position-from).magnitude:F0} m away: "+
                        string.Join(", ",near.People.Select(p => $"{p.Name} {p.Health}{(p.Pinned ? " pinned" : "")}{(p.InCare ? " in care" : "")}{(p.Inside ? " inside" : "")}{(p.UnderFire(game.Ticks) ? " under fire" : "")}")));
                }
                if (!approach && (thief.Position-from).sqrMagnitude<9*9)
                {
                    approach=true;
                    yield return Shot(from,20,"Taking");
                }
            }
            Debug.Log($"BATTLE {map}: rival {(taken!=null ? "took" : prize.Wiped ? "lost" : Manned() ? "came too late for" : "ignored")} the stopped truck at {game.Seconds:F0} s, sent a squad {sent} times, "+
                $"{thief.Call} {(thief.Position-from).magnitude:F0} m away; the truck is {(prize.Wiped ? "destroyed" : prize.Leader.Crew.Disabled ? "still stopped" : "manned")}, "+
                $"{(prize.Position-from).magnitude:F0} m from where it stopped, armour {prize.Leader.Health}");
            if (taken!=null) yield return Shot(from,20,"Taken");
            field.Prefs.FogOfWar.Choose(fog);
            bool settled=taken!=null || prize.Wiped || Manned();
            Require(settled && mended ? null :
                $"{map}: {(!settled ? "the rival left a stopped truck standing; " : "")}{(!mended ? "the company never repaired its own" : "")}");
        }

        // The resident force's fire and flank on a company holding FOB Alder,
        // seen and heard as a player would at 1x: a frame every six seconds
        // (Flank0.png...) and everything the speakers played (Flank.wav).
        static IEnumerator Flank()
        {
            var alder=game.Company.Sites[0].Position;
            var ahead=(game.Map.Size.Center-alder).normalized;
            var across=Vector2.Perpendicular(ahead);
            var guns=game.StageCheck(1,Role.Guard,alder+ahead*16+across*6);
            var rifles=game.StageCheck(1,Role.Line,alder+ahead*12-across*9);
            game.Tick();
            game.Stop(game.Groups[guns.Id]);
            game.Stop(game.Groups[rifles.Id]);
            var plan=game.Resident;
            bool Near() => plan.attack.Flanking && (plan.attack.Mark-alder).sqrMagnitude<120*120;
            game.AdvanceUntil(25*60*Production.TicksPerSecond,()=>game.Winner!=0 || Near());
            Require(Near() ? null : $"No fire and flank near FOB Alder by {game.Seconds/60:F1} min");
            Debug.Log($"FLANK planned at {game.Seconds/60:F1} min: mark {plan.attack.Mark}, fire {plan.attack.FirePost}, wide {plan.attack.FlankWay}, close {plan.attack.FlankPost}");
            // Keep the company's two sections and the resident pair in view, as
            // a player would, at no more than three notches out from field zoom.
            var middle=lens.pixelRect.center;
            var red=game.Sections(-1);
            void Aim()
            {
                Vector2 low=new Vector2(float.MaxValue,float.MaxValue), high=-low;
                void Add(Vector2 p) { low=Vector2.Min(low,p); high=Vector2.Max(high,p); }
                Add(guns.Position);
                Add(rifles.Position);
                if (plan.attack.Flanking) { Add(red[plan.attack.Holding].Position); Add(red[plan.attack.Turning].Position); }
                rig.Center((low+high)*.5f,true);
                float span=Mathf.Clamp(Mathf.Max(high.y-low.y,(high.x-low.x)/1.4f)*1.3f,39,61);
                int notches=Mathf.RoundToInt(Mathf.Log(span/rig.Span)/Mathf.Log(1.16f));
                if (notches!=0) rig.Steer(1/60f,new CameraInput{ Wheel=-notches, Pointer=middle });
            }
            Aim();
            int channels=AudioSettings.speakerMode switch
            {
                AudioSpeakerMode.Mono => 1, AudioSpeakerMode.Quad => 4, AudioSpeakerMode.Surround => 5,
                AudioSpeakerMode.Mode5point1 => 6, AudioSpeakerMode.Mode7point1 => 8, _ => 2
            };
            bool recording=AudioRenderer.Start();
            var sound=new List<float>(AudioSettings.outputSampleRate*channels*100);
            int shots=0, unseen=0, phase=-1, frames=0, saved=0, startTick=game.Ticks, counted=game.Ticks;
            void Hear()
            {
                if (recording) CaptureAudioFrame(sound,channels);
            }
            // Track the field's own work each frame (figures, effects, labels).
            var view=new List<double>(6000);
            int slowest=0;
            float heat=0, hottest=0;
            for (;frames<60*100 && game.Winner==0 && (plan.attack.Flanking || frames<60*20);++frames)
            {
                yield return null;
                Hear();
                if (view.Count==0 || field.FieldMs>view[slowest]) slowest=view.Count;
                view.Add(field.FieldMs);
                heat+=field.Sounds.Intensity;
                hottest=Mathf.Max(hottest,field.Sounds.Intensity);
                foreach (var shot in game.Shots)
                    if (shot.Tick>counted) { ++shots; if (!shot.Seen) ++unseen; }
                counted=game.Ticks;
                if (plan.attack.Phase!=phase)
                {
                    phase=plan.attack.Phase;
                    Debug.Log($"FLANK phase {phase} at {game.Seconds/60:F2} min");
                }
                if (frames%360==0)
                {
                    Aim();
                    yield return null;
                    Hear();
                    Save("Flank"+saved++);
                }
            }
            if (recording) AudioRenderer.Stop();
            Save("Flank"+saved++);
            string wav=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Flank.wav"));
            if (recording) Wave(wav,sound,AudioSettings.outputSampleRate,channels);
            float peak=0;
            foreach (float v in sound) peak=Mathf.Max(peak,Mathf.Abs(v));
            // Simultaneous losses can fade together. Check for stale bodies after the earlier fights.
            int bodies=field.View.DrawnBodies(out float oldest);
            Debug.Log($"FLANK {bodies} enemy bodies drawn, oldest dead {oldest:F0} s");
            Require(oldest<=111 ? null : $"{bodies} enemy bodies drawn, the oldest dead {oldest:F0} s");
            if (view.Count>0)
            {
                Debug.Log($"FLANK fight intensity at the view: mean {heat/view.Count:F2}, peak {hottest:F2}");
                double first=view[0];
                view.Sort();
                Debug.Log($"FLANK view work p50 {view[view.Count/2]:F2} ms, p99 {view[view.Count*99/100]:F2} ms, worst {view[view.Count-1]:F2} ms "+
                    $"at frame {slowest} of {view.Count} (first frame {first:F2} ms, next worst {view[view.Count-2]:F2} ms)");
            }
            Debug.Log($"FLANK recorded {frames/60f:F0} s ({(game.Ticks-startTick)*Skirmish.Step:F0} s of battle), {shots} shots ({unseen} from out of sight), "+
                $"audio {(recording ? $"{sound.Count/channels/(float)AudioSettings.outputSampleRate:F1} s, {channels} ch, peak {peak:F2}" : "unavailable")}, {saved} frames");
        }

        static IEnumerator Squad()
        {
            var axis=rig.Right;
            var center=game.OpenField(axis);
            var goal=center+axis*8;
            var team=game.StageCheck(1,Role.Line,center-axis*8);
            var group=game.Groups[team.Id];
            Require(group.People.Length==6 ? null : $"Expected six squad members, got {group.People.Length}");
            if (Flag("-barrier"))
            {
                yield return CleanView();
                rig.Frame(center,15);
                var across=rig.North*3.5f;
                var a=center-across;
                var b=center+across;
                game.Map.Fence(Works.Sandbags,a,b);
                Require(game.Move(group,goal) ? null : "Barrier move refused");
                using var detour=DetailFilm.Open("Detour");
                float closest=float.MaxValue, gap=float.MaxValue;
                int tick=game.Ticks, rest=0, approach=0;
                for (int frame=0;frame<60*30;frame++)
                {
                    yield return null;
                    if (detour!=null) yield return team.LastOrder==group.Issued ? detour.Record() : posed;
                    if (detour!=null && rest>0)
                        PullBack(approach++,center,goal-axis*2.5f,15,7.6f);
                    if (game.Ticks==tick) continue;
                    Require(game.Ticks==tick+1 ? null : "Barrier replay skipped a tick");
                    tick=game.Ticks;
                    bool done=true;
                    foreach (var p in team.People)
                    {
                        Require(game.Map.Routes.OpenSegment(p.Previous,p.Position,Travel.Foot) ? null :
                            $"Barrier crossing by {p.Name} at {p.Position}");
                        closest=Mathf.Min(closest,Battlefield.DistanceToLine(p.Position,a,b));
                        for (int j=0;j<p.Slot;j++)
                            gap=Mathf.Min(gap,Vector2.Distance(p.Position,team.People[j].Position));
                        done &= !p.Walking && Vector2.Dot(p.Position-center,axis)>2 && !p.Stalled;
                    }
                    rest=done ? rest+1 : 0;
                    if (rest<(detour==null ? 40 : 98)) continue;
                    Require(gap>=Skirmish.BodyGap ? null : $"Runners overlapped at {gap:F3} m");
                    var watch=team.RearWatch;
                    Require(watch!=null ? null : "No rear watch after settling");
                    var body=GameObject.Find($"{group.Call} {watch.Slot+1}").transform;
                    float turn=Vector2.Angle((body.rotation*Vector3.back).Ground(),axis);
                    Require(turn>125 ? null : $"Watcher still facing forward after arrival ({turn:F0} degrees)");
                    Debug.Log($"Watch: member {watch.Slot+1} turned {turn:F0} degrees after arrival");
                    Debug.Log($"Barrier: all six settled, minimum centreline distance {closest:F3} m, closest pair {gap:F3} m");
                    yield break;
                }
                throw new Exception("Squad failed to clear the wall");
            }
            field.Act(Action.Group,group.Id);
            yield return InspectFor(center,false,60);
            var start=new Vector2[group.People.Length];
            for (int i=0;i<start.Length;i++) start[i]=game.FriendlyMotion(group,i,1).Position;
            // Over open ground they fan out to the interval the law gives a march of this length. The outer man of either wing
            // stands two intervals from the tip.
            float wing=2*Skirmish.SquadInterval(Vector2.Distance(center-axis*8,goal)/2,posted:false);
            // The picture holds the whole wedge between its lower and upper bars.
            float reach=(wing*Mathf.Sqrt(3)+1)/.8f;
            field.Issue(goal);

            void Shot(string name)
            {
                float closest=float.MaxValue, widest=0;
                for (int i=0;i<start.Length;i++)
                {
                    var point=field.View.Member(group,i);
                    var screen=lens.WorldToViewportPoint(point);
                    Require(screen.z>0 && screen.x>.05f && screen.x<.95f && screen.y>.15f && screen.y<.95f ?
                        null : $"{name}: member {i} out of frame at {screen}");
                    for (int j=0;j<i;j++)
                    {
                        float gap=Vector2.Distance(point.Ground(),field.View.Member(group,j).Ground());
                        Require(gap>=.85f ? null : $"{name}: members {i}/{j} only {gap:F2} m apart");
                        closest=Mathf.Min(closest,gap);
                        widest=Mathf.Max(widest,gap);
                    }
                }
                Require(widest>=3 && widest<=wing*Mathf.Sqrt(3)+1 ? null : $"{name}: squad spread {widest:F2} m");
                Debug.Log($"{name}: span {rig.Span:F1}, pair distances {closest:F2}–{widest:F2} m");
                Save(name);
                Require(hud.UnitLabel(group.Id,out _,out _,out _) ? null : $"{name}: missing squad label");
                for (int i=0;i<start.Length;i++)
                {
                    Vector2 chest=lens.WorldToScreenPoint(field.View.Member(group,i)+Vector3.up*1.1f);
                    Require(hud.Hit(chest,out _)!=(Action.Unit,group.Id) ? null :
                        $"{name}: squad label covers member {i+1} at {chest}");
                }
            }

            using var film=DetailFilm.Open("Squad");
            bool captured=false;
            int settled=0, rolling=0;
            for (int frame=0;frame<60*45;frame++)
            {
                yield return null;
                var mean=Vector2.zero;
                int moving=0;
                bool arrived=!group.ActiveOrder;
                for (int i=0;i<start.Length;i++)
                {
                    var m=game.FriendlyMotion(group,i,1);
                    mean+=m.Position;
                    if (m.Speed>.5f && Vector2.Dot(m.Position-start[i],axis)>2) ++moving;
                    arrived &= m.Speed<.15f && Vector2.Distance(m.Position,team.People[i].MarchGoal)<1 && Vector2.Distance(m.Position,goal)<wing+1;
                }
                mean/=start.Length;
                rig.Frame(field.View.FilmCenter(group),reach);
                if (film!=null && (moving>=3 || rolling>0) && rolling<60*7)
                {
                    yield return film.Record();
                    ++rolling;
                }
                if (!captured && moving>=5 && Vector2.Dot(mean-center,axis)>=-2)
                {
                    Shot("SquadMoving");
                    captured=true;
                }
                settled=arrived ? settled+1 : 0;
                if (settled<30) continue;
                Require(captured ? null : "Squad arrived without a moving capture");
                Shot("SquadArrival");
                // Displace the leader to clear ground two wings away, further than any man of the wedge stands from another,
                // and out of earshot of the squad's middle, which moves with him by a sixth.
                // He comes back to the others by himself, and they stay where they are.
                var stray=team.People[0];
                Vector2 lost=default;
                for (int turn=0;turn<360 && lost==default;turn+=10)
                {
                    var spot=goal-(Vector2)(Quaternion.Euler(0,0,turn)*axis)*Mathf.Max(2*wing,1.3f*Radio.VoiceReach);
                    if (game.Map.ClearPlot(spot,2) && game.Map.PassableGoal(spot,Travel.Foot)) lost=spot;
                }
                Require(lost!=default ? null : "Squad found no clear ground for the stray");
                stray.Position=stray.Previous=lost;
                rig.Frame(center);
                yield return SaveAfter(24,"SquadSeparated");
                int serial=group.Issued;
                // The leader has the longest way, and they halt at the interval it gives.
                float apart=2*Skirmish.SquadInterval(Vector2.Distance(stray.Position,group.Destination)/2,posted:false)+1;
                for (int t=0;t<60*Production.TicksPerSecond && (t<60 || team.People.Any(p => p.Walking));t++) game.Tick();
                foreach (var p in team.People)
                {
                    float off=Vector2.Distance(p.Position,group.Destination);
                    Require(off<Mathf.Max(9,apart) ? null : $"Member {p.Slot+1} stayed behind, {off:F1} m off, {apart:F1} allowed");
                }
                Require(group.Issued==serial && Vector2.Distance(group.Destination,goal)<8 ? null : "The squad left its place for the stray");
                Debug.Log("Squad: the stray came back to the other five");
                yield return FieldOrders(team,group);
                yield break;
            }
            throw new Exception($"Squad failed to settle at {goal}: {group.Activity}");
        }

        static IEnumerator Raid(bool night)
        {
            string take=night ? "RaidNight" : "RaidDay";
            var army=Enum.Parse<Faction>(Value("-army") ?? nameof(Faction.Union));
            if (army!=Faction.Union) take+=army;
            Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:army,thornFaction:Faction.China));
            field.SetPhase(night ? 560 : 200);
            Require(game.Prebuild(Works.ForwardBase)!=null ? null : "Missing forward base for "+take);
            var at=new Vector2(70,520);
            var start=at-Vector2.right*26;
            var team=game.StageCheck(1,Role.Specialist,start,game.Own.UnitName(Profile.Roster[(int)Role.Specialist])+" 01");
            var gun=game.StageCheck(-1,Role.Sokol,at,game.Rival.UnitName(Profile.Roster[(int)Role.Sokol])+" 01");
            var group=game.Groups[team.Id];
            field.Act(Action.Group,group.Id);
            field.Act(Action.HoldFire);
            field.Issue(at-Vector2.right*4,arrival:Vector2.right);
            yield return Settle((at+start)*.5f,38);
            Require(field.First==group && (Landscape.DaylightFactor==0)==night ? null : take+" selection or light");
            field.View.WatchRaid(team,night);
            Save(take+"Approach");

            using var film=DetailFilm.Open(take);
            film?.StartSound();
            field.Act(Action.Pause);
            int planted=-1;
            const FieldOp order=FieldOp.Demolish;
            for (int frame=0;frame<30*60;frame++)
            {
                yield return null;
                var man=field.View.FilmPosition(team.People[1]);
                float pull=Mathf.InverseLerp(6,26,Vector2.Distance(man,at));
                rig.Frame((at+man)*.5f,Mathf.Lerp(15,38,pull));
                if (film!=null) yield return film.Record();
                if (planted>=0)
                {
                    if (game.Ticks-planted>=(Skirmish.DemolitionSeconds+6)*Production.TicksPerSecond) break;
                    continue;
                }
                if (game.FieldOrder(group,order,at,false)!=null) continue;
                field.Act(Action.Pause);
                yield return Click(Action.FieldOrders);
                yield return Click(Action.FieldPick,(int)order);
                Require(field.Mode==Tool.FieldPoint && field.FieldChoice==order ? null : take+" missing demolition control");
                Save(take+"Charge");
                yield return Click(lens.WorldToScreenPoint(at.World(game.Map.Elevation(at))));
                Require(team.ChargeSpent && field.Mode==Tool.Select ? null : take+" / "+field.Message);
                planted=game.Ticks;
                field.Issue(start,run:true);
                field.Act(Action.Pause);
            }
            Require(planted>=0 && gun.Wiped && team.People.All(p=>p.Health==Condition.Fit && Vector2.Distance(p.Position,start)<7)
                ? null : $"{take} failed to destroy the parked gun and bring all four soldiers back, planted at {planted}");
            field.View.WatchRaid(team,night);
            Save(take+"Exit");
        }

        static IEnumerator FieldOrders(Section team,Group group)
        {
            if (!field.Paused) field.Act(Action.Pause);
            field.Act(Action.Group,group.Id);
            // The wedge they halt in is wide, and one of them may stand there: the nearest ground on that side the order accepts.
            var marker=team.Position-rig.Right*11;
            for (int i=0;i<70 && game.FieldOrder(group,FieldOp.AP,marker,false)!=null;i++)
                marker=team.Position-(Vector2)(Quaternion.Euler(0,0,(i%10-5)*15)*rig.Right)*(11+i/10);
            var screen=team.Position-rig.Right*6+rig.North*3;
            Vector2 Pixel(Vector2 p) => lens.WorldToScreenPoint(p.World(game.Map.Elevation(p)));
            yield return FrameFor((team.Position+marker)*.5f,16,2);
            var carrier=team.People.Single(p=>p.Kit.Carried==Special.Smoke);
            var map=hud.ControlCenter(Action.Map);
            var portrait=hud.ControlCenter(Action.Person,0);
            var smoke=hud.ControlCenter(Action.FieldPick,(int)FieldOp.Smoke);
            var fallback=hud.ControlCenter(Action.Withdraw);
            for (int i=0;i<group.Reports.Length;i++)
            {
                var centre=hud.ControlCenter(Action.Person,i);
                Require(hud.Hit(centre,out _)==(Action.Person,i) &&
                    (i==0 || centre.x>hud.ControlCenter(Action.Person,i-1).x) ?
                    null : $"Portrait {i+1} is covered or selects the wrong soldier");
            }
            Require(hud.Hit(fallback,out _).action==Action.Withdraw && hud.Hit(smoke,out _)==(Action.FieldPick,(int)FieldOp.Smoke)
                && hud.HasPanelControl(Action.FieldOrders,0) && !hud.HasPanelControl(Action.Tempo,(int)Tempo.Quiet) ?
                null : "Selected infantry lost its immediate orders");
            var hold=hud.ControlCenter(Action.Halt);
            var focus=hud.ControlCenter(Action.ForceTarget);
            var cease=hud.ControlCenter(Action.HoldFire);
            Require(hold.x<focus.x && focus.x<smoke.x && smoke.x<fallback.x && fallback.x<cease.x &&
                Mathf.Max(Mathf.Abs(focus.y-hold.y),Mathf.Abs(smoke.y-hold.y),Mathf.Abs(fallback.y-hold.y),Mathf.Abs(cease.y-hold.y))<1 && hud.Hit(focus,out _).action==Action.ForceTarget ?
                null : "Hold, Attack, Smoke, Retreat and Hold fire must stand in one row in this order");
            Save("SquadActions");
            yield return Click(Action.FieldOrders);
            Require(hud.ControlCenter(Action.Map)==map && hud.OverChart(map) && hud.ControlCenter(Action.Person,0)==portrait &&
                hud.Hit(portrait,out _)==(Action.Person,0) && hud.ControlCenter(Action.Withdraw)==fallback ?
                null : "Opening orders displaced the map, the portraits or Fall back");
            Require(hud.OpenPanel==Action.FieldOrders && hud.HasPanelControl(Action.Tempo,(int)Tempo.Quiet) &&
                hud.HasPanelControl(Action.FieldPick,(int)FieldOp.Illuminate)==Skirmish.Illumination.LightHours(game.Map.Layout.Id,game.Ticks) &&
                hud.ControlCenter(Action.FieldPick,(int)FieldOp.Smoke)==smoke ?
                null : "More must offer the pace, the flare only in the dark, and leave the smoke control in place");
            Save("FieldOrders");
            yield return CompactStation("FieldOrdersSmall",Action.FieldPick,(int)FieldOp.Decoy,1024,590);
            yield return Click(Action.Tempo,(int)Tempo.Quiet);
            Require(team.Stealth && field.First==group ? null : "Quiet lost the selection or failed to engage");
            yield return PressKey(Key.K);
            Save("StealthOrders");
            yield return Click(Action.Tempo);
            Require(team.Tempo==Tempo.Auto && field.Mode==Tool.Select ? null : "Auto did not restore normal orders");
            yield return Click(smoke);
            Require(field.Mode==Tool.FieldPoint && field.FieldChoice==FieldOp.Smoke ? null : "Smoke did not start a ground pick");
            yield return Click(Action.ForceTarget);
            Require(field.Mode==Tool.ForceTarget ? null : "Failed to change point orders");
            yield return Click(smoke);
            var far=map+Vector2.right*(hud.ToMap(map).x>team.Position.x ? 60 : -60);
            Require(hud.OverChart(far) && Vector2.Distance(hud.ToMap(far),team.Position)>60 ? null : "Expected distant map target");
            yield return Click(far);
            Require(field.Mode==Tool.Select && group.Trip!=null && !carrier.Kit.Spent && game.SmokeThrows.Count==0 ?
                null : "Distant smoke did not send the squad there first / "+field.Message);
            Save("SmokeFromAfar");
            yield return Click(Action.Halt);
            Require(group.Trip==null && field.First==group && !carrier.Kit.Spent && game.SmokeThrows.Count==0 ?
                null : "Hold did not call off the distant smoke");

            yield return Click(Action.Tab,1);
            yield return Click(Action.FieldPick,(int)FieldOp.AP);
            var before=game.Own.Supplies;
            yield return Click(Pixel(marker));
            Require(field.Mode==Tool.Select && game.Mines.Working(group) &&
                game.Own.Supplies==before-Skirmish.FieldJob.Of(FieldOp.AP).Price(game.Own.Faction) ?
                null : $"Defence placement failed at {marker} / {field.Message}");
            while (game.Mines.Working(group) || team.Leader.TravelPending) game.Tick();
            Require(game.Mines.All.Any(m=>m.Armed && m.Kind==FieldOp.AP && m.Side==group.Side &&
                m.SeenBy(game.Viewer) && m.Contains(marker)) ? null : "Squad failed to mark the completed field");
            yield return PointFor(new Vector2(8,24),frames:2);
            Save("FieldDefence");

            yield return Click(Action.FieldPick,(int)FieldOp.Smoke);
            int release=game.Ticks;
            yield return Click(Pixel(screen));
            Require(game.SmokeThrows.Any(t=>t.carrier==carrier) && !carrier.Kit.Spent ?
                null : $"Smoke did not start from the kit carrier / {field.Message}");
            Point(new Vector2(8,24));
            field.Act(Action.Pause);
            using var film=DetailFilm.Open("SmokeRetreat");
            film?.StartSound();
            bool verify=!field.View.RevealEnemies;
            if (verify) field.View.VerifySurvey(true);
            for (int i=0;i<300 && game.Ticks<release+3*Production.TicksPerSecond;i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
            }
            Require(carrier.Kit.Spent && game.Map.Smoke.Any(c=>c.Side==team.Side && c.Tick>release &&
                Vector2.Distance(c.Origin.Ground(),screen)<1 && c.Opacity(game.Ticks)>.5f) ?
                null : $"No smoke over the ordered ground at {screen}");
            Save("InfantrySmoke");
            yield return PressKey(Key.R);
            Require(group.Purpose==MovePurpose.Withdraw && (field.Message==FieldGame.WithdrawalSent)==group.Pending ?
                null : $"Fall back missed the squad or claimed an early reply / {field.Message}");
            if (group.Pending)
            {
                Require(hud.TaskLine(group,500,out bool waiting)!="Breaking contact" && waiting ?
                    null : "A pending withdrawal was presented as a sprint");
                Save("WithdrawalSent");
            }
            for (int i=0;i<360 && !team.Leader.Running;i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
            }
            Require(team.Leader.Running && team.Leader.BreakingContact ? null : "Withdrawal never broke into a run");
            // Ease off the smoke during the first second, before the sprint still.
            int accepted=game.Ticks;
            var opening=rig.Focus;
            float elapsed=0;
            for (int i=0;i<180 && game.Ticks<accepted+Production.TicksPerSecond;i++)
            {
                yield return null;
                var leader=field.View.Member(group,team.Leader.Slot).Ground();
                rig.Frame(Vector2.Lerp(opening,leader,Mathf.SmoothStep(0,1,elapsed/.75f)),16);
                if (i==0) Require(rig.Focus==opening ? null : "Camera jumped when the withdrawal began");
                elapsed+=Time.deltaTime;
                if (film!=null) yield return film.Record();
            }
            if (film==null) yield return posed;
            Require(!group.Pending && field.Message!=FieldGame.WithdrawalSent &&
                hud.TaskLine(group,500,out _)=="Breaking contact" ? null : "Withdrawal did not replace the sent notice with the reported task");
            Save("BreakContact");
            if (film!=null)
                for (int i=0;i<120;i++)
                {
                    yield return null;
                    rig.Frame(field.View.Member(group,team.Leader.Slot).Ground(),16);
                    yield return film.Record();
                }
            if (verify) field.View.VerifySurvey(false);
            if (film!=null) yield break;
            // Check the remaining strip clicks after the filmed withdrawal, including
            // both states of the fire switch and recovery from a cancelled target.
            yield return ActFor(Action.Pause);
            int issued=group.Issued;
            yield return Click(Action.Halt);
            Require(group.Issued==issued+1 && group.Order==Intent.Hold ? null : "Hold did not stop the squad");
            yield return Click(Action.ForceTarget);
            Require(field.Mode==Tool.ForceTarget ? null : "Focus did not open targeting");
            yield return PressKey(Key.Escape);
            Require(field.Mode==Tool.Select && group.Issued==issued+1 ? null : "Cancelling Focus issued an order");
            yield return Click(Action.HoldFire);
            Require(team.HoldFire ? null : "Cease fire did not stop fire");
            yield return Click(Action.FireAtWill);
            Require(!team.HoldFire ? null : "Fire at will did not release fire");
            yield return Click(Action.Withdraw);
            Require(group.Purpose==MovePurpose.Withdraw && group.Issued>issued+1 ? null : "Retreat did not send a new order");
        }

        // A soldier on either side, a helicopter, a shot, an outpost and a bunkhouse can't be drawn. Each is left out and named once,
        // and everything else stands, moves, lands and answers. Later they are back, except the outpost: a house is raised only once.
        static IEnumerator Broken()
        {
            var view=field.View;
            var axis=rig.Right;
            var across=rig.North;
            var center=game.OpenField(axis,q => game.Map.ClearPlot(q-axis*20,8) && game.Map.ClearPlot(q+axis*20,8) &&
                game.Map.ClearPlot(q-across*20,8) && game.Map.ClearPlot(q+across*20,8),district:true);
            rig.Frame(center,24);
            var own=game.StageCheck(1,Role.Line,center-axis*5);
            var foe=game.StageCheck(-1,Role.Line,center+axis*5);
            // Two of ours hover above them.
            Section Hovering(Role role,Vector2 at)
            {
                var team=game.StageCheck(1,role,at);
                float bed=game.Map.Natural(at);
                team.Leader.Flight.SetLevel(bed+Laws.LowHeight,bed);
                return team;
            }
            var gunship=Hovering(Role.Apache,center-across*13);
            var transport=Hovering(Role.BlackHawk,center+across*13);
            own.HoldFire=foe.HoldFire=gunship.HoldFire=transport.HoldFire=true;
            bool Whole(Section squad,Person gap=null) => squad.People.All(p => view.Shows(p)==(p!=gap));
            bool Everybody() => Whole(own) && Whole(foe) && Whole(gunship) && Whole(transport);
            for (int i=0;i<600 && !Everybody();i++) yield return posed;
            Require(Everybody() ? null : "The two squads and the helicopters never came into view");
            Save("BrokenBefore");

            Vector2 outpost=center-axis*20, nest=center+axis*20, bunkhouse=center-across*20, clinic=center+across*20;
            Vector2 missing=center-across*9, landed=center+across*9;
            Person man=own.People[2], stranger=foe.People[2];
            Vector3 On(Vector2 at) => at.World(game.Map.Natural(at));
            void Build(Works type,Vector2 at) => game.Complete(new Assignment { Type=type, Start=at, End=at });
            void Fire(Weapon weapon,Vector2 at) => game.AudioCheckShot(On(at)-axis.World(-1)*6,On(at),weapon);
            bool Stands(Vector2 at) => field.transform.Find("Match").Cast<Transform>().Any(t =>
                t.gameObject.activeInHierarchy && (t.position.Ground()-at).sqrMagnitude<.01f);
            string[] broken={ Frame.Of(game.OwnGroups[own.Id],man.Slot).Item1, $"{foe.Role} {stranger.Key} of side -1",
                Frame.Of(game.OwnGroups[gunship.Id],0).Item1, "Launcher fire of side 1", $"Outpost {game.Structures.Count}",
                "Bunkhouse of side 1" };
            leftOut=new();
            Frame.Broken.UnionWith(broken);
            Build(Works.Outpost,outpost);
            Build(Works.MGNest,nest);
            Build(Works.Bunkhouse,bunkhouse);
            Build(Works.Clinic,clinic);
            Fire(Weapon.Launcher,missing);
            Fire(Weapon.Autocannon,landed);
            int started=game.Ticks;
            for (int i=0;i<90;i++)
            {
                // The gaps are asked about as well.
                Point(lens.WorldToScreenPoint(On(i<45 ? outpost : bunkhouse)));
                yield return posed;
                Require(Whole(own,man) && Whole(foe,stranger) && Whole(gunship,gunship.Leader) && Whole(transport)
                    ? null : $"Frame {i} doesn't show everybody but the three who can't be drawn");
            }
            Require(game.Ticks>=started+20 ? null : $"The battle came from {started} to {game.Ticks} in 90 frames");
            Require(Stands(nest) && Stands(clinic) && view.HasGroundMark(landed) ? null : "What can be drawn is missing as well");
            Require(!Stands(outpost) && !Stands(bunkhouse) && !view.HasGroundMark(missing) ? null : "Drew what can't be drawn");
            // Low enough to hit a man who lies down.
            yield return Click(lens.WorldToScreenPoint(view.Member(game.OwnGroups[own.Id],0)+Vector3.up*.3f));
            Require(field.First?.Id==own.Id ? null : "The squad doesn't answer the mouse");
            Require(leftOut.Count==broken.Length && broken.All(name => leftOut.Any(line => line.StartsWith($"{Frame.LeftOut}: {name} at ",StringComparison.Ordinal)))
                ? null : $"Left out {string.Join(", ",broken)}, but named: {string.Join(" | ",leftOut)}");
            Save("BrokenGaps");

            Frame.Broken.Clear();
            Fire(Weapon.Launcher,missing);
            for (int i=0;i<60;i++) yield return posed;
            Require(Everybody() && Stands(bunkhouse) && view.HasGroundMark(missing) ? null : "Something stayed away once it could be drawn again");
            Require(!Stands(outpost) && leftOut.Count==broken.Length ? null : $"The outpost was tried again: {string.Join(" | ",leftOut)}");
            Save("BrokenAfter");

            // The open map has the same guard. A squad that can't be drawn is missing there, and every other sign stays.
            field.Act(Action.Chart);
            for (int i=0;i<10;i++) yield return posed;
            var squad=game.OwnGroups[own.Id];
            var signs=game.OwnGroups.Where(hud.OnChart).ToArray();
            Require(signs.Length>1 && signs.Contains(squad) ? null : $"The map shows {signs.Length} units before one of them breaks");
            Frame.Broken.Add(Frame.Of(squad).Item1);
            for (int i=0;i<10;i++) yield return posed;
            Require(!hud.OnChart(squad) && signs.All(g => g==squad || hud.OnChart(g)) ? null : "A squad that can't be drawn took others off the map");
            Save("BrokenMap");
            Frame.Broken.Clear();
            for (int i=0;i<10;i++) yield return posed;
            Require(hud.OnChart(squad) ? null : "The squad stayed off the map once it could be drawn again");
            leftOut=null;

            // A nested failure must unwind its parent before the next scenario can start.
            var expected=new InvalidOperationException("Deliberate check failure");
            var errors=new List<Exception>();
            bool resumed=false, disposed=false;
            IEnumerator Child() { yield return null; throw expected; }
            IEnumerator Parent()
            {
                try { yield return Child(); resumed=true; }
                finally { disposed=true; }
            }
            yield return Guard(Parent(),errors);
            Require(errors.Count==1 && errors[0]==expected && disposed && !resumed ? null : "A failed step escaped or resumed its scenario");
        }

        static IEnumerator Firefight()
        {
            if (Flag("-profile-vfx"))
            {
                yield return ProfileVfx();
                yield break;
            }
            bool close=Flag("-cinematic");
            if (close) yield return CleanView();
            if (Flag("-mounted-guns"))
            {
                foreach (var role in new[]{Role.AFV,Role.Warden})
                foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
                    if ((role==Role.Warden)==(faction==Faction.FreeTowns))
                        yield return MountedGuns(role,faction);
                yield break;
            }
            if (Flag("-blast-replay"))
            {
                yield return BlastReplay();
                yield break;
            }
            if (Flag("-hull-hits"))
            {
                yield return HullHits();
                yield break;
            }
            if (Flag("-ricochet"))
            {
                yield return Ricochets();
                yield break;
            }
            var axis=rig.Right;
            var across=rig.North;
            var center=game.OpenField(axis);
            var left=center-axis*7;
            var right=center+axis*7;
            game.Map.Fence(Works.Sandbags,right-axis-across*5,right-axis+across*4);
            rig.Frame(center,18);
            var framing=(rig.Focus,rig.Bearing,rig.Span,lens.transform.position);
            var first=game.StageCheck(1,Role.Line,left-axis*3);
            yield return DigAndOccupy(first,left);
            var second=game.StageCheck(-1,Role.Line,right);
            foreach (var p in second.People) p.Facing=-axis;
            foreach (var p in first.People) p.Facing=axis;
            var focus=left+axis*1.35f;
            const float portrait=10.5f;
            if (close) rig.Frame(focus,portrait);
            bool exchange=false,dive=false,rescue=false;
            // Keep the first visible flight. Another can overlap it, and the
            // short-lived event list expires before the ground is clear.
            Grenade? observed=null;
            var frames=new (int age,string name,bool? burst)[] {
                (Production.TicksPerSecond/2-Grenade.Fuse,"FirefightThrow",false),
                (-1,"FirefightBefore",false), (0,"FirefightFlash",true),
                (2,"FirefightBlast",true), (9,"FirefightSmoke",null),
                (2*Production.TicksPerSecond,"FirefightTail",null),
                (6*Production.TicksPerSecond,"FirefightSettled",false)
            };
            int next=0;
            void CaptureImpact()
            {
                if (next==frames.Length) return;
                if (!observed.HasValue)
                    foreach (var round in game.Grenades)
                    {
                        // One that rolls out of the picture can't show its burst there. The next will do.
                        if (round.Tick!=game.Ticks || !close && !lens.pixelRect.Contains(lens.WorldToScreenPoint(round.Landing))) continue;
                        observed=round;
                        break;
                    }
                if (observed is not Grenade subject) return;
                int age=game.Ticks-subject.Explosion;
                var moment=frames[next];
                if (age<moment.age) return;
                Require(age==moment.age ? null : $"Skipped {moment.name} at {age} ticks");
                var point=lens.WorldToScreenPoint(subject.Landing);
                bool burst=field.View.HasBurst(subject.Explosion);
                bool marked=field.View.HasGroundMark(subject.Landing.Ground());
                if (!close)
                {
                    Require(framing==(rig.Focus,rig.Bearing,rig.Span,lens.transform.position) && point.z>0 && lens.pixelRect.Contains(point)
                        ? null : $"{moment.name} lost the impact at {point}");
                    Require(marked==(age>=0) && (!moment.burst.HasValue || burst==moment.burst)
                        ? null : $"{moment.name} at {subject.Landing}: burst={burst}, ground mark={marked}");
                }
                Save(moment.name);
                Debug.Log($"{moment.name} {target.width}x{target.height} tick {game.Ticks}, impact {subject.Explosion} at {point}, burst={burst}, ground mark={marked}");
                ++next;
            }

            Section flank=null;
            // -clip: the exchange as a 12 s film at 30 frames a second, picture
            // and sound (Clip000.jpg... and Clip.wav next to the app).
            const int ClipFrames=360;
            bool filming=close || Flag("-clip"), hearing=false;
            int filmed=0, pace=Time.captureFramerate, channels=AudioSettings.speakerMode==AudioSpeakerMode.Mono ? 1 : 2;
            var sound=new List<float>();
            int sampled=game.Ticks, moving=0, standing=0;
            for (int frame=0;frame<1800;frame++)
            {
                yield return Drawn();
                if (sampled!=game.Ticks)
                {
                    sampled=game.Ticks;
                    CaptureImpact();
                    foreach (var p in second.People)
                    {
                        Require(game.Map.Routes.OpenSegment(p.Previous,p.Position,Travel.Foot) ? null :
                            $"Wall crossing by {p.Name} at {p.Position} on tick {sampled}");
                        if (filmed<60 || filmed>=ClipFrames || !p.Mobile) continue;
                        if ((p.Position-p.Previous).sqrMagnitude>.0001f) moving++;
                        else standing++;
                    }
                }
                if (filming && filmed<ClipFrames)
                {
                    if (filmed==0) { Time.captureFramerate=30; hearing=AudioRenderer.Start(); }
                    if (hearing) CaptureAudioFrame(sound,channels);
                    Save($"Clip{filmed:000}",jpg:true);
                    if (close)
                    {
                        PullBack(filmed-51,focus,center,portrait,15);
                        PullBack(filmed-215,center,right-axis*.85f,15,portrait);
                    }
                    if (++filmed==ClipFrames)
                    {
                        Time.captureFramerate=pace;
                        if (hearing)
                        {
                            AudioRenderer.Stop();
                            Wave(Path.GetFullPath(Path.Combine(Application.dataPath,"../../Clip.wav")),sound,AudioSettings.outputSampleRate,channels);
                        }
                    }
                }
                if (!exchange)
                {
                    bool blue=false,red=false;
                    foreach (var shot in game.Shots)
                        if (field.View.ShowsLaunch(shot) && game.Ticks-shot.Tick<=2)
                        {
                            blue|=shot.Side>0 && shot.Shooter==first.Id;
                            red|=shot.Side<0 && second.People.Any(p=>p.Key==shot.Shooter);
                        }
                    if (blue && red) { Save("Firefight"); exchange=true; }
                }
                if (!dive)
                    foreach (var p in first.People)
                        if (p.Evade.Total>0 && game.Ticks-p.Evade.Since==7) { Save("FirefightDive"); dive=true; break; }
                if (!exchange || next<frames.Length || filming && filmed<ClipFrames) continue;
                // A separate casualty fixture. Keep the wide view until a
                // helper has actually picked this person up and started moving.
                if (flank==null)
                {
                    flank=game.StageCheck(1,Role.Medic,left+across*7);
                    flank.People[1].Wound(true);
                }
                var patient=flank.People[1];
                var helper=patient.Helper;
                if (helper?.Duty!=Duty.Carrying || patient.Duty!=Duty.Evacuated || helper.Position==helper.Previous) continue;
                if (!close)
                {
                    if (!field.View.ShowsRescue(patient,helper)) continue;
                    Save("FirefightRescueWide");
                }
                yield return InspectFor(field.View.FilmPosition(helper),true,25);
                rig.Center(field.View.FilmPosition(helper));
                yield return posed;
                Save("FirefightRescue");
                rescue=true;
                using var rescueFilm=DetailFilm.Open("Rescue");
                if (rescueFilm!=null)
                    for (int i=0;i<60*4;i++)
                    {
                        yield return null;
                        rig.Center(field.View.FilmPosition(helper));
                        yield return rescueFilm.Record();
                    }
                break;
            }
            Require(exchange && next==frames.Length && rescue ? null :
                $"combat at {center}: exchange={exchange} impact={observed?.Explosion} captures={next}/{frames.Length} rescue={rescue}");
            if (filming)
            {
                var report=game.ResidentDesk.Units[second.Id];
                Debug.Log($"Wall squad after opening two seconds: {moving} moving, {standing} stationary samples, orders {second.LastOrder}/{report.Issued} {report.Task}");
            }
            yield return Armor(filming);
        }

        // Record the actual player mix. The squad and medic must hear about
        // the losses through their reports, never a direct playback request.
        static IEnumerator RadioExchange()
        {
            var net=field.Voices;
            var axis=rig.Right;
            var center=game.OpenField(axis);
            var squad=game.StageCheck(1,Role.Line,center-axis*6,"Squad 01");
            var medic=game.StageCheck(1,Role.Medic,center-axis*10,"Medic 01");
            var group=game.Groups[squad.Id];
            yield return InspectFor(center,false,90);
            Require(net.Ready ? null : "Missing squad voices");
            var small=CaptureBuffer(844,390);
            int frame=0,spoken=net.Spoken,compact=0;
            bool ack=false,urgent=false,reply=false;
            void Observe()
            {
                ++frame;
                if (frame==6) Require(game.Move(group,center+axis*3) ? null : "Squad move refused");
                if (frame==300)
                    for (int i=1;i<=2;i++) squad.People[i].ResolveInjury(game.Map,true,.8f,game.Ticks);
                if (frame==600) game.StageCheck(-1,Role.Line,center+axis*10);
                if (compact>0 && --compact==0)
                {
                    Save("RadioCompact",small);
                    CaptureTarget(target);
                }
                if (spoken==net.Spoken || net.Caption==null) return;
                spoken=net.Spoken;
                Debug.Log($"RADIO {frame/30f:F1}s {net.Speaker}: {net.Caption}");
                // The player knows what he ordered. The squad alone answers.
                if (frame<300) ack|=net.Speaker==group.Call;
                else if (net.Urgent && net.Speaker==group.Call && !urgent)
                {
                    urgent=true;
                    Save("RadioCall");
                    CaptureTarget(small);
                    compact=5;
                }
                else if (urgent && net.Speaker==game.Groups[medic.Id].Call)
                {
                    if (!reply) Save("RadioAnswer");
                    reply=true;
                }
            }
            int initial=net.Spoken;
            yield return Recording("RadioExchange",30*34,0,Observe);
            Debug.Log($"Radio playback: {net.Spoken-initial} transmissions");
            EndCapture(small);
            Require(ack && urgent && reply ? null :
                $"Incomplete radio exchange: answer={ack} distress={urgent} response={reply}");
        }

        // Our tank and IFV against theirs 44 m apart on open ground, with our
        // anti-tank team on their flank, at mid zoom: every vehicle weapon has
        // to fire. Armor.wav, and with -clip a film (Armor000.jpg...).
        static IEnumerator Distant()
        {
            var audio=field.Sounds;
            yield return InspectFor(game.Company.Yard,false,75);
            // Isolate combat from ambience, interface and vehicle beds.
            foreach (var source in Resources.FindObjectsOfTypeAll<AudioSource>())
                if (source && !source.GetComponent<BattleBus>()) source.mute=true;
            FieldAudio.EffectsVolume=0;
            Vector2 near=rig.Focus, far=game.Rival.Yard;
            Require((far-near).magnitude>300 ? null : "Listener not across the district");
            int frame=0, before=audio.Requested, expected=0, debris=0;
            void Shot(Vector2 at,Weapon sound)
            {
                var side=(at==far?Vector2.Perpendicular((far-near).normalized):rig.Right)*8;
                var hit=at+side;
                game.AudioCheckShot((at-side).World(1),hit.World(1),sound);
                float range=(hit-rig.SoundFocus).magnitude;
                ++expected; // muzzle report
                if (sound==Weapon.Rifle)
                {
                    // The near shot crosses the focus. The far one passes broadside, outside its shock cone.
                    if (at==near || FieldAudio.BulletTrail((at-rig.SoundFocus).magnitude)>0) ++expected;
                    if (FieldAudio.BulletImpact(range)>0) ++expected;
                }
                else
                {
                    expected+=2; // passing shell and burst
                    if (range<FieldAudio.DebrisRange) ++debris; // Publish adds a voice to the burst
                }
            }
            int dense=0, overlap=0, held=0;
            void Score()
            {
                switch (++frame)
                {
                    case 15: Shot(near,Weapon.Cannon); break;
                    case 120: Shot(near,Weapon.Autocannon); break;
                    case 210: Shot(far,Weapon.Cannon); break;
                    case 345: Shot(far,Weapon.Autocannon); break;
                    case 450:
                        game.AudioCheckPair(far);
                        expected+=2*3; // two launches, whistles and bursts
                        break;
                    case 630:
                        dense=audio.Scheduled;
                        int prior=expected+debris;
                        for (int i=0;i<20;i++) Shot(i%2==0?near:far,Weapon.Rifle);
                        Shot(near,Weapon.Cannon);
                        Shot(far,Weapon.Autocannon);
                        overlap=expected+debris-prior;
                        break;
                    case 640:
                        Require(audio.Scheduled-dense==overlap ? null : $"Dense mix {audio.Scheduled-dense}/{overlap}");
                        field.Act(Action.Pause);
                        break;
                    case 642: held=audio.Rendered; break;
                    case 655:
                        Require(field.Paused && held==audio.Rendered ? null : "Paused mix advanced");
                        field.Act(Action.Pause);
                        break;
                }
            }
            yield return Recording("Distant",840+Mathf.CeilToInt(30*FieldAudio.TravelDelay((far-near).magnitude+8)),0,Score);
            Debug.Log($"DISTANT {(far-near).magnitude:F0} m: requested {audio.Requested-before}, scheduled {audio.Scheduled}, rendered {audio.Rendered}, peak overlap {audio.PeakOverlap}");
            Require(audio.Requested-before==expected && audio.Scheduled==audio.Requested+debris &&
                audio.Rendered==audio.Scheduled && audio.PeakOverlap>=overlap && !audio.PlayingSounds.Any() ? null :
                $"Expected {expected} cues plus {debris} debris voices, {overlap} overlapping. Missing, truncated or repeated events");
            var fleet=new Section[6];
            for (int i=0;i<fleet.Length;i++)
                fleet[i]=game.StageCheck(1,i%2==0?Role.Tank:Role.IFV,near+rig.Right*(i-2.5f)*6+rig.North*12);
            game.Tick();
            FieldAudio.EffectsVolume=1;
            yield return Recording("Machines",90,0);
            Require(audio.ActiveMachines>=6 ? null : "Missing vehicle beds");
            FieldAudio.EffectsVolume=0;
            void Loss(int i)
            {
                var s=fleet[i];
                game.AdvancePoseClock();
                s.Leader.Wound(false,game.Ticks,s.Durability,source:new HitSource(null,BattleCause.Artillery));
            }
            frame=0;
            var heard=new HashSet<(Vector2,string)>();
            yield return Recording("ArmorLoss",450,0,() =>
            {
                foreach (var cue in audio.AudibleCues) heard.Add((cue.At,cue.Sound));
                if (++frame==15) Loss(0);
                if (frame==150) Loss(1);
                if (frame==285)
                {
                    Loss(2);
                    Loss(3);
                    Shot(near,Weapon.Cannon);
                    Shot(near,Weapon.Autocannon);
                    Shot(far,Weapon.Autocannon);
                }
            });
            foreach (var hull in fleet.Take(4).Select(s=>s.Leader))
                Require(heard.Contains((hull.Position,"MortarBlast")) && heard.Contains((hull.Position,"Armour"))
                    ? null : $"Missing blast or plate strike at wreck {hull.Key}");
            FieldAudio.EffectsVolume=1;
            yield return Armor(false,true);
        }

        static Shot StageBurst(Person subject,Vector2 at,Vector2 right)
        {
            var point=at.World(game.Map.Elevation(at));
            var shot=new Shot(point-right.World(0)*26+Vector3.up*2,point,-1,game.Ticks+1,
                false,true,Weapon.Cannon,Strike.Ground,blastRound:true);
            game.StageFlight(shot,subject);
            return shot;
        }

        // A ground impact beside the selected actor, through the same flight,
        // motion and effect queues as a live match. No staged injuries.
        static IEnumerator BlastReplay()
        {
            yield return CleanView();
            var right=rig.Right;
            var north=rig.North;
            bool close=Flag("-cinematic");
            using var film=DetailFilm.Open(close ? "BurstClose" : "BurstField");
            // Show both zooms on the same street, with nearby roofs for scale and shadow.
            var market=game.Map.Size.Center;
            bool street=film!=null && game.Map.ClearPlot(market,4);
            var center=street ? market-Vector2.right*2 : game.OpenField(right);
            var squad=game.StageCheck(1,Role.Line,center);
            for (int i=0;i<squad.People.Length;i++)
            {
                var p=squad.People[i];
                p.Previous=p.Position=center+right*(1+i*.9f)+north*(i%2==0 ? 0 : 2);
                p.Facing=-right;
            }
            var focus=center+right*1.8f;
            if (film!=null && !close) rig.Center(focus,true);
            else rig.Frame(focus,12);
            void Still(string name)
            {
                if (film!=null) film.Still(name);
                else Save(name);
            }
            using var pace=film!=null ? new FilmPace() : null;
            if (film!=null)
            {
                yield return SettleSurvey();
                film.StartSound();
            }
            for (int i=0;i<(film==null ? 12 : 15);i++)
            {
                yield return null;
                if (film!=null) yield return film.Record(true);
            }
            Still("BurstBefore");
            var subject=squad.People[0];
            // The camera diagonal crosses the bazaar. Fire down the open freight road.
            var shot=StageBurst(subject,subject.Position-right,street ? Vector2.right : right);
            int age=-1;
            for (int frame=0;frame<600 && (age<64 || field.View.HasBurst(shot.LandingTick));frame++)
            {
                yield return null;
                yield return film?.Record(true) ?? posed;
                int now=game.Ticks-shot.LandingTick;
                bool visible=field.View.HasBurst(shot.LandingTick);
                if (now<0)
                {
                    Require(!visible && subject.Health==Condition.Fit ? null : "Early blast response");
                    continue;
                }
                if (now==age) continue;
                age=now;
                if (age==0)
                {
                    Require(visible && subject.InjuryTick==shot.LandingTick ? null :
                        $"Near miss at {shot.Impact} due {shot.LandingTick}, burst {visible}, injury {subject.InjuryTick} at {subject.Position}");
                    Still("BurstFlash");
                }
                if (age==2) Still("BurstFragments");
                if (age==5)
                {
                    foreach (var p in squad.People)
                        if (p.Mobile && p.DiveUntil>game.Ticks)
                            Require(p.Stance==Stance.Prone && !p.Ready(game.Ticks) ? null : "Active during knockdown");
                    Still("BurstWave");
                }
                if (age==20)
                {
                    Require(visible ? null : "The cloud vanished in the first second");
                    Still("BurstDust");
                }
            }
            Require(age>=64 ? null : "Blast replay did not advance");
            Require(!field.View.HasBurst(shot.LandingTick) ? null : "The cloud never cleared");
            Still("BurstAfter");
            // Hold on the crater and the haze.
            if (film!=null)
                for (int i=0;i<2*Time.captureFramerate;i++)
                {
                    yield return null;
                    yield return film.Record(true);
                }
        }

        static IEnumerator Ricochets()
        {
            var axis=(-rig.Right+rig.North*.32f).normalized;
            var direct=-rig.North+rig.Right*.43f;
            var spec=VehicleLibrary.For(Profile.Roster[(int)Role.Tank],game.Company.Faction);
            spec.LoadPlates();
            bool Clear(Vector2 at)
            {
                if (!game.Map.Routes.Free(at,Travel.Wheel)) return false;
                var (from,to)=game.HullLane(at,direct);
                if (!ShotPath.First(game.Map,from,to,true).Passed) return false;
                for (int i=1;i<=4;i++)
                {
                    var lane=game.GrazeLane(spec.Plates,at,axis,i);
                    if (!ShotPath.First(game.Map,lane.from,lane.to).Passed) return false;
                }
                return true;
            }
            var center=game.OpenField(axis,Clear,district:true);
            var tank=game.StageCheck(1,Role.Tank,center).Leader;
            tank.Facing=tank.TurretFacing=axis;
            tank.NextRound=int.MaxValue;
            // What the plate does with a rocket, so nothing may shoot it down first.
            tank.Crew.InterceptorsSpent=VehicleCrew.TrophyLoad;
            field.SetPhase(444);
            rig.Frame(tank.Position-rig.North*1.7f,11);
            int frame=0,impacts=0,skips=0,last=-1;
            void Capture()
            {
                switch (frame++)
                {
                    case 15: case 19: case 24: case 31: case 36:
                        game.StageGraze(tank,Weapon.MountedGun,1+frame%4); break;
                    case 61: game.StageGraze(tank,Weapon.Cannon,2); break;
                    case 101: game.StageGraze(tank,Weapon.Launcher,1); break;
                    case 154: game.StageHullHit(tank,Weapon.Launcher,direct); break;
                }
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick<=last || game.Ticks<shot.LandingTick) continue;
                    last=shot.Tick;
                    impacts++;
                    if (shot.Deflection!=default) skips++;
                    Debug.Log($"RICOCHET frame {frame} {shot.Weapon} {shot.Strike} at {shot.Impact:F2} normal {shot.ImpactNormal:F2}, leg {shot.Deflection:F2}, injuries {tank.Injuries}");
                }
            }
            yield return Recording("Ricochet",210,Flag("-clip") ? 1 : 0,Capture,afterPose:true);
            Require(impacts==8 && skips==7 && tank.Injuries>0 && tank.PendingArmorDamage==0 ? null :
                $"Expected seven glances and one direct hit, got {skips}/{impacts}, injuries {tank.Injuries}");
        }

        // Isolate the receiving vehicle from firing flashes. Stage the
        // inbound shots only. Flight, damage, suspension, light and sound all
        // pass through the ordinary player loop.
        static IEnumerator HullHits()
        {
            var right=rig.Right;
            var north=rig.North;
            var cannon=-right-north*.61f;
            // A 25 mm round only goes through the rear plate. The same burst against the side leaves its sparks and nothing else.
            var burst=-north-right*.1f;
            var glance=right-north*.39f;
            var rocket=right+north*1.4f;
            // The four firing positions extend beyond OpenField's clear plot.
            bool Clear(Vector2 at,Vector2 offset,bool arc=false)
            {
                var (from,to)=game.HullLane(at,offset);
                return ShotPath.First(game.Map,from,to,arc).Passed;
            }
            var center=game.OpenField(right,p=>game.Map.Routes.Free(p,Travel.Wheel) &&
                Clear(p,cannon) && Clear(p,burst) && Clear(p,glance) && Clear(p,rocket,true));
            var tank=game.StageCheck(1,Role.Tank,center).Leader;
            tank.Facing=(north+right*.46f).normalized;
            tank.NextRound=int.MaxValue;
            field.SetPhase(444);
            rig.Frame(center,10.8f);
            int frame=0,landings=0;
            float peak=0;
            Shot pending=default;
            FieldView.VehicleRig response=null;
            Vector2 rest=default;
            bool bounces=false,stopped=false;
            (int damage,int impact,int injuries) before=default;
            (int,int,int) State() => (tank.DamageTick,response.ImpactTick,tank.Injuries);
            Vector2 Angles() => new Vector2(response.Sway,response.Pitching);
            Shot Resolved() => game.Shots.Last(s=>s.Tick==pending.Tick && s.Muzzle==pending.Muzzle);
            void Capture()
            {
                if (response!=null)
                    peak=Mathf.Max(peak,Vector2.Distance(rest,Angles()));
                if (pending.Hit)
                {
                    if (game.Ticks<pending.LandingTick)
                        Require(tank.DamageTick!=pending.LandingTick && !field.View.HasBurst(pending.LandingTick)
                            ? null : "Early vehicle reaction");
                    else
                    {
                        var hit=Resolved();
                        var rig=field.View.HullContact(hit,hit.Muzzle,out var point,out var face);
                        bool burst=field.View.HasBurst(hit.LandingTick);
                        // The charge goes off two metres before the plate and leaves the tank as it was.
                        if (stopped)
                            Require(hit.Strike==Strike.Ground && hit.StruckVehicle<0 && State()==before && burst &&
                                tank.Crew.InterceptorsSpent==1 && Vector3.Distance(hit.Impact,pending.Impact)>2.5f
                                ? null : $"{hit.Weapon} expected to be shot down, got {hit.Strike} on {hit.StruckVehicle} at {hit.LandingTick}, " +
                                    $"{Vector3.Distance(hit.Impact,pending.Impact):F1} m from the aim point, burst {burst}, {tank.Crew.InterceptorsSpent} interceptors spent, state {State()}, before {before}");
                        bool told=bounces ? State()==before : rig!=null && rig.ImpactTick==hit.LandingTick &&
                            tank.DamageTick==hit.LandingTick && tank.Injuries>before.injuries;
                        Require(stopped || hit.Strike==Strike.Armor && hit.StruckVehicle==tank.Team.Id && hit.LandingTick==pending.LandingTick &&
                            rig!=null && rig.ContactTick==hit.LandingTick && told && burst && point==hit.Impact &&
                            Vector3.Dot(face,hit.ImpactTangent)<0 && Vector3.Distance(point,pending.Impact)>.5f
                            ? null : $"{hit.Weapon} expected tank at {pending.LandingTick}{(bounces ? " without damage" : "")}, got {hit.Strike} at {hit.LandingTick} " +
                                $"{point:F3} normal {face:F3}, damage {tank.DamageTick}, rig {rig?.ImpactTick}/{rig?.ContactTick}, burst {burst}, " +
                                $"injuries {tank.Injuries}, before {before}");
                        landings++;
                        pending=default;
                    }
                }
                void Fire(Weapon weapon,Vector2 from,bool harmless=false,int interceptors=0)
                {
                    tank.Crew.InterceptorsSpent=VehicleCrew.TrophyLoad-interceptors;
                    pending=game.StageHullHit(tank,weapon,from);
                    response??=field.View.HullContact(pending,pending.Muzzle,out _,out _);
                    Require(response!=null ? null : "Missing hull before the first shot");
                    (bounces,stopped,before)=(harmless,interceptors>0,State());
                }
                switch (frame++)
                {
                    case 22:
                        Fire(Weapon.Cannon,cannon);
                        // The parked tank rests at the slope under its tracks.
                        rest=Angles();
                        break;
                    case 97: case 105: case 113: Fire(Weapon.Autocannon,burst); break;
                    case 170: case 178: case 186: Fire(Weapon.Autocannon,glance,harmless:true); break;
                    case 214: Fire(Weapon.Launcher,rocket,interceptors:VehicleCrew.TrophyLoad); break;
                    case 240:
                        // The rounds before it add up. The film needs a tank that is still alive after the last one.
                        tank.Injuries=0;
                        Fire(Weapon.Launcher,rocket);
                        break;
                }
            }
            yield return Recording("Hits",322,1,Capture);
            Require(landings==9 && tank.Mobile ? null : "Missing vehicle reactions: "+landings);
            float residual=Vector2.Distance(rest,Angles());
            Require(peak>.5f && residual<peak*.1f ? null :
                $"Hull response did not settle, rest {rest}, peak {peak:F2}, residual {residual:F3}");
            Debug.Log($"HULL {landings} contacts and bursts, rest {rest}, peak {peak:F2}°, residual {residual:F3}°");

            // Keep the same aim point. The first incoming lane crosses the hub of
            // a hedgehog, the second passes beside it into the tank.
            using var film=DetailFilm.Open("SteelCover");
            if (film==null) yield break;
            yield return CleanView();
            var barrier=tank.Position-right*6;
            tank.Facing=tank.PreviousFacing=right;
            const Works steel=Works.TankTraps;
            float length=Battlefield.SegmentLength(steel);
            var end=north*(length*.5f);
            game.Map.Fence(steel,barrier-end,barrier+end);
            var pad=game.Map.Hedgehog(barrier,north);
            var aim=tank.Position.World(game.Map.Natural(tank.Position)+1.12f);
            rig.Frame(barrier+right*2.6f,8.5f);
            int injuries=tank.Injuries;
            frame=0;
            void Incoming()
            {
                if (frame==15 || frame==90)
                {
                    var cross=pad.at+Vector3.up*Battlefield.HedgehogHub+(frame==15 ? Vector3.zero : north.World(0)*1.3f);
                    var muzzle=cross+(cross-aim)*.82f;
                    var round=new Shot(muzzle,aim,-1,game.Ticks+1,true,true,Weapon.Autocannon,Strike.Armor,
                        struckVehicle:tank.Team.Id);
                    game.StageFlight(round,tank);
                    pending=round;
                }
                if (pending.Hit && game.Ticks>=pending.LandingTick)
                {
                    bool beam=frame<90;
                    var hit=Resolved();
                    bool expected=beam ? hit.Material==CoverMaterial.Metal && !hit.Hit && tank.Injuries==injuries :
                        hit.Strike==Strike.Armor && hit.Hit && tank.Injuries==injuries+1;
                    string result=$"HULL {(beam ? "beam" : "gap")} {hit.Material} {hit.Strike} at {hit.Impact}, tank damage {tank.Injuries-injuries}";
                    Require(expected ? null : result);
                    Debug.Log(result);
                    pending=default;
                }
                frame++;
            }
            yield return Recording("SteelCover",156,0,Incoming,film);
            Require(!pending.Hit && tank.Injuries==injuries+1 ? null : "Missing shot through steel");

            // Look through the lane beside the tent, then hit canvas and the metal office.
            using var baseFilm=DetailFilm.Open("BaseCover");
            var camp=game.Company.Sites[0];
            var turn=Quaternion.Euler(0,camp.Yaw,0);
            Vector3 Yard(float x,float z) => camp.Position.World(game.Map.Natural(camp.Position)+2.2f)+
                turn*new Vector3(-x,0,z);
            field.SetPhase(200);
            yield return Settle(camp.Position,10);
            Require(ShotPath.First(game.Map,Yard(2.5f,-5),Yard(2.5f,5)).Passed ? null : "Blocked office gap");
            frame=0;
            void YardFire()
            {
                int i=frame++;
                if (i is not (12 or 18 or 60 or 66)) return;
                bool metal=i>=60 || game.Company.Faction==Faction.FreeTowns;
                float x=metal ? 4.1f : 0;
                var from=Yard(x,-11);
                var hit=ShotPath.First(game.Map,from,Yard(x,5));
                Require(hit.Ground && hit.Material==(metal ? CoverMaterial.Metal : CoverMaterial.Fabric) ?
                    null : $"Yard shot hit {hit.Material} at {hit.Point} from {from}");
                game.AudioCheckShot(from,hit.Point,Weapon.Rifle,hit);
            }
            yield return Recording("BaseCover",108,0,YardFire,baseFilm);
        }

        static IEnumerator Armor(bool film,bool distant=false)
        {
            var axis=rig.Right;
            var across=rig.North;
            Vector2 mid=default;
            bool found=false;
            for (int z=60;z<230 && !found;z+=4)
            for (int x=30;x<150 && !found;x+=4)
            {
                var q=new Vector2(x,z);
                if ((q-game.Map.Layout.home).sqrMagnitude<55*55) continue;
                var a=q-axis*22;
                var b=q+axis*22;
                if (!game.Map.ClearPlot(a,6) || !game.Map.ClearPlot(b,6) || !game.Map.ClearView(a,2.2f,b,2.2f)) continue;
                mid=q;
                found=true;
            }
            Require(found ? null : "No open ground for an armour duel");
            bool close=film && Flag("-cinematic");
            var ours=new[]{ game.StageCheck(1,Role.Tank,mid-axis*22+across*4), game.StageCheck(1,Role.IFV,mid-axis*20-across*6),
                game.StageCheck(1,Role.AntiArmor,mid+axis*2+across*14) };
            var tank=game.StageCheck(-1,Role.Tank,mid+axis*22-across*4);
            void AddCarrier()
            {
                var other=game.StageCheck(-1,Role.IFV,mid+axis*20+across*6);
                foreach (var p in other.People) p.Facing=-axis;
                // Cover the opposite flank at the opening so the launcher can kneel before the IFV traverses.
                if (!distant) other.Leader.TurretFacing=-across;
            }
            if (!distant) AddCarrier();
            foreach (var s in ours) foreach (var p in s.People) p.Facing=axis;
            foreach (var p in tank.People) p.Facing=-axis;
            game.Tick();
            foreach (var s in ours) game.Stop(game.Groups[s.Id]);
            // A second take can stay with one unit throughout the same exchange.
            var subject=close ? Value("-impact-camera") switch
            {
                "tank" => ours[0], "ifv" => ours[1], "at" => ours[2], _ => null
            } : null;
            var focus=subject==null ? ours[0].Leader.Position+axis*2-across*3.7f :
                subject.Leader.Position+axis*2+across*1.4f;
            float portrait=subject==null ? 16 : subject==ours[2] ? 8 : 10;
            if (close)
            {
                field.SetPhase(444);
                rig.Frame(focus,portrait);
            }
            else
            {
                rig.Center(mid,true);
                int notches=Mathf.RoundToInt(Mathf.Log(46/rig.Span)/Mathf.Log(1.16f));
                var middle=lens.pixelRect.center;
                if (notches!=0) rig.Steer(1/60f,new CameraInput{ Wheel=-notches, Pointer=middle });
            }
            int counted=game.Ticks, cannon=0, autocannon=0, launcher=0;
            int frame=0;
            void Count()
            {
                if (close && subject==null) PullBack(frame++-82,focus,mid,portrait,35);
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick<=counted) continue;
                    if (shot.Weapon==Weapon.Cannon) ++cannon;
                    else if (shot.Weapon==Weapon.Autocannon) ++autocannon;
                    else if (shot.Weapon==Weapon.Launcher) ++launcher;
                }
                counted=game.Ticks;
            }
            if (!film)
                for (int i=0;i<900 && cannon+autocannon==0;i++) { yield return null; Count(); }
            if (distant)
            {
                var listen=game.Rival.Yard;
                rig.Center(listen,true);
                rig.Inspect(listen,false);
                for (int i=0;i<45;i++) { yield return null; Count(); }
                float distance=(rig.Focus-mid).magnitude;
                int prior=field.Sounds.Scheduled;
                Require(distance>200 ? null : "Conflict not distant: "+distance);
                yield return Recording("AcrossTowns",210,0,Count);
                Require(field.Sounds.Scheduled>prior ? null : "No real distant exchange");
                Debug.Log($"ACROSS {distance:F0} m: {field.Sounds.Scheduled-prior} new sounds");
                // Keep the opening exchange audible across town. Bring the last
                // vehicle into the overview as a separate sound cue.
                AddCarrier();
                rig.Overview();
                yield return Recording("OverviewMix",90,0,Count);
                rig.Center(mid,true);
                rig.Inspect(mid,false);
                yield return Recording("BusyArmor",270,0,Count);
                Require(field.Sounds.ActiveMachines>=4 ? null : "Lost vehicle loops");
            }
            else yield return Recording("Armor",360,film ? 1 : 120,Count);
            if (autocannon==0)
            {
                // The tank ended the duel before the carrier had a target of its own: give it one behind the smoke.
                ours[0].HoldFire=ours[2].HoldFire=true;
                var late=game.StageCheck(-1,Role.IFV,mid+axis*2-across*24);
                foreach (var p in late.People) p.Facing=axis;
            }
            for (int i=0;i<60*30 && (cannon==0 || autocannon==0 || launcher==0);i++) { yield return null; Count(); }
            Debug.Log($"ARMOR {cannon} cannon, {autocannon} autocannon and {launcher} launcher rounds at {mid}, tick {game.Ticks}");
            Require(cannon>0 && autocannon>0 && launcher>0 ? null :
                $"armour duel at {mid}: cannon {cannon}, autocannon {autocannon}, launcher {launcher}; "+string.Join(", ",game.Teams(1).Concat(game.Teams(-1)).Where(t => t.Vehicle!=null).Select(t =>
                    $"{t.Role} of {t.Side} {(t.Leader.Mobile ? "fit" : "lost")} at {t.Leader.Position}, aims at {(t.Leader.Target==null ? "nobody" : t.Leader.Target.Team.Role.ToString())}, {t.Leader.Ammo} rounds")));
        }
    }
}
#endif
