#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using InputSystem=UnityEngine.InputSystem.InputSystem;
using Key=UnityEngine.InputSystem.Key;
using Mouse=UnityEngine.InputSystem.Mouse;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // Film a player order from West Wells to Salt Market without a forward observer.
        // -battery Himars,TOS1A goes straight to those guns. With -clip, -take Launch films only that angle.
        static IEnumerator Mortar()
        {
            LowDetail();
            if (Value("-battery") is string chosen)
            {
                if (Mouse.current==null) InputSystem.AddDevice<Mouse>();
                foreach (var stats in Profile.Batteries)
                    if (chosen.Split(',').Contains(stats.Family.ToString())) yield return BatteryOrders(stats);
                yield break;
            }
            var game=field.Game;
            var axis=rig.Right;
            var towns=game.Map.Layout.towns;
            Vector2 Street(string name)
            {
                var center=towns.Single(t=>t.name==name).point;
                Require(game.Map.Routes.Nearest(center,Travel.Foot,out var open) ? null : "No open ground at "+name);
                return open;
            }
            var tube=Street("West Wells");
            var point=Street("Salt Market");
            var toward=(point-tube).normalized;
            var crew=game.StageCheck(1,Role.Mortar,tube);
            var group=game.Groups[crew.Id];
            foreach (var p in crew.People) p.Facing=toward;
            game.StageCheck(-1,Role.Line,point);
            int pace=Time.captureFramerate;
            Time.captureFramerate=30;
            game.AdvanceTicks(Skirmish.LayTicks+40);
            Require(crew.LaidAt>=0 && game.Ticks>=crew.LaidAt ? null : "the mortar was not laid");
            // Leave a short traverse so the camera catches the first launch.
            crew.Lay=(toward+Vector2.Perpendicular(toward)*.2f).normalized;
            field.Act(Action.Group,crew.Id);
            yield return CenterFor(tube,4,true);
            var aimView=SteadyField();
            yield return Click(Action.AimMission);
            yield return Escape();
            aimView("Cancel fire mission");
            Require(field.Mode==Tool.Select && field.First==game.Groups[crew.Id] ? null : "Cancelling aim lost the mortar");
            yield return Click(Action.AimMission);
            Require(field.Mode==Tool.AimMission ? null : "Missing mission control");
            int issued=group.Issued;
            yield return Click(lens.WorldToScreenPoint(tube.World(game.Map.Elevation(tube))));
            Require(field.Mode==Tool.AimMission && group.Issued==issued ? null : "Invalid target consumed the order");
            rig.Center(point,true);
            Point(lens.WorldToScreenPoint(point.World(game.Map.Elevation(point))));
            yield return SaveAfter(4,"MissionPreview");
            yield return Click(lens.WorldToScreenPoint(point.World(game.Map.Elevation(point))));
            Require(field.Mode==Tool.Select && group.Task=="Fire mission" ? null : "Mission refused");
            rig.Center(crew.Baseplate,true);
            rig.Inspect(crew.Baseplate,false);
            bool Ready() => crew.Mission!=null && crew.Mission.Spotting<0 && crew.NextMortar-game.Ticks<=24 &&
                Vector2.Angle(crew.Lay,crew.Mission.Target+crew.Mission.Offset-crew.Baseplate)<=3;
            yield return Frames(1500,()=>Ready());
            Require(Ready() ? null : "the fire mission never reached the tube");
            Require(crew.Mission.Ordered ? null : "Manual order did not take priority");
            int order=group.Issued;
            var requested=crew.Mission.Target;
            Debug.Log($"MORTAR West Wells to Salt Market: {Vector2.Distance(tube,requested):F1} m");
            Save("MortarStatus");
            var limits=group.Stats.RangeFor(group.Equipment);
            Require(hud.ShowsReach($"{limits.min:0}–{limits.max:0} m",ReachSurface.Card) ?
                null : "Mortar status card lost its range during the mission");
            yield return CompactSupport(Action.AimMission,"MortarCompact");
            bool listener=Flag("-check-listener");
            int start=game.Ticks;
            bool Ours(Shell round) => round.Side==crew.Side && round.Tick>start && round.Flight>0;
            yield return Recording("MortarLaunch",150,listener?0:1);
            Require(game.Shells.Any(r=>Ours(r) && r.Adjusting) ? null : "the adjusting round did not launch on camera");
            // Close enough to see a burst and the people around it, wide
            // enough to keep the whole sheaf of rounds in frame.
            rig.Center(point);
            yield return InspectFor(point,false,45);
            var middle=lens.pixelRect.center;
            rig.Steer(1/60f,new CameraInput{ Wheel=-2, Pointer=middle });
            yield return Frames(30);
            Debug.Log($"MORTAR impact view span {rig.Span:F0} m");
            bool Due() => game.Shells.Any(r=>Ours(r) && !r.Adjusting && r.Explosion-game.Ticks is >0 and <=30);
            yield return Frames(4000,()=>Due());
            Require(Due() ? null : "no round fired for effect");
            int previous=game.Ticks,bursts=0,onTarget=0;
            bool tracked=false;
            void Count()
            {
                foreach (var round in game.Shells)
                {
                    if (!Ours(round) || round.Adjusting || !round.Burst || round.Explosion<=previous || round.Explosion>game.Ticks) continue;
                    ++bursts;
                    var screen=lens.WorldToViewportPoint(round.Landing);
                    bool seen=screen.z>0 && hud.FieldViewport.Contains(screen);
                    float miss=Vector2.Distance(requested,round.Landing.Ground());
                    if (seen && miss<=Skirmish.MortarAccuracy) ++onTarget;
                    Debug.Log($"MORTAR effect {bursts}: miss {miss:F1} m, in view {seen}");
                }
                previous=game.Ticks;
                if (listener || group.Issued!=order || crew.Mission!=null) return;
                if (bursts<Skirmish.EffectRounds)
                {
                    Require(game.MissionPoint(group)==requested ? null : "Mortar target lost before final impact");
                    tracked=true;
                }
                else Require(game.MissionPoint(group)==null ? null : "Mortar target remained after final impact");
            }
            if (!listener) yield return Recording("MortarImpact",540,1,Count);
            else
            {
                // Exercise the live listener, not just the timing equations.
                // Move out of frame during the cue and return from the other side.
                float initialSpan=rig.Span;
                int frame=0;
                bool faster=false,slower=false,half=false,offscreen=false;
                void Listen()
                {
                    Count();
                    ++frame;
                    foreach (var voice in field.Sounds.PlayingSounds)
                    {
                        if (voice.Gain<=0) continue;
                        string name=voice.Sound.Clip.name;
                        bool rush=name.StartsWith("MortarIncoming",StringComparison.Ordinal);
                        bool blast=name.StartsWith("MortarBlast",StringComparison.Ordinal) || name.StartsWith("MortarLight",StringComparison.Ordinal);
                        if (!rush && !blast) continue;
                        if (rush && field.Fast && voice.Pitch>1) faster=true;
                        if (rush && faster && !field.Fast && voice.Pitch<1) slower=true;
                        if (rush && field.MatchSpeed==.5f && voice.Pitch<.5f) half=true;
                        if (blast && (rig.Focus-point).magnitude>rig.Span) offscreen=true;
                        if (frame<=40 && frame%3==0 || frame%30==0)
                            Debug.Log($"LISTENER frame {frame} {name} pitch {voice.Pitch:F2} pan {voice.Pan:F2} level {voice.Gain:F3} span {rig.Span:F1} offset {(rig.Focus-point).magnitude:F1}");
                    }
                    switch (frame)
                    {
                        case 1: rig.Inspect(point+toward*48,false); break;
                        case 12: case 16: field.Act(Action.Speed); break;
                        case 20: field.Act(Action.Speed,FieldGame.HalfSpeed); break;
                        case 30: field.Act(Action.Speed); break;
                        case 60: rig.Frame(point-axis*24); break;
                        case 180: rig.Inspect(point+axis*24,false); break;
                        case 300: rig.Frame(point); break;
                    }
                    if (frame==32) Require(Mathf.Abs(initialSpan-rig.Span)>1 ? null : "Listener zoom did not move");
                }
                yield return Recording("Listener",540,30,Listen);
                Require(faster && slower && half && offscreen && field.MatchSpeed==1 ? null :
                    $"Listener transition: accelerated {faster}, slowed {slower}, half {half}, offscreen blast {offscreen}");
            }
            Time.captureFramerate=pace;
            Require(listener || tracked ? null : "Never saw the last mortar round in flight");
            Debug.Log($"MORTAR {bursts} bursts, {onTarget} in view within {Skirmish.MortarAccuracy} m of {requested}, tube at {tube}");
            bool complete=listener ? bursts>=3 : bursts==Skirmish.EffectRounds && onTarget>bursts/2;
            Require(complete ? null : $"Mortar volley: {bursts} impacts, {onTarget} on target in view");
            if (!listener)
                foreach (var stats in Profile.Batteries)
                    yield return BatteryOrders(stats);
        }

        static IEnumerator BatteryOrders(Profile stats)
        {
            var role=stats.Family;
            var faction=Profile.BatteryFaction(role);
            Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:faction));
            yield return null;
            var game=field.Game;
            var force=game.Company;
            force.Supplies=stats.Cost;
            force.Personnel=stats.Personnel;
            yield return Click(hud.RecruitButton());
            yield return Click(Action.Tab,3);
            foreach (var other in Profile.Batteries)
                Require(hud.HasPanelControl(Action.Buy,other.OrderId)==force.Offers(other) ?
                    null : faction+" wrong roster for "+other.Name);
            if (role==Role.Badger)
            {
                yield return PointFor(hud.ControlCenter(Action.Buy,(int)role),frames:2);
            }
            Save(role+"Order");
            foreach (var (number,expected) in new[]{(3,force.LightTransport),(4,Role.Mole),(role switch { Role.Katyusha or Role.Himars=>6, Role.TOS1A=>7, _=>5 },role)})
            {
                yield return PressKey(Key.Digit1+(number-1));
                Require(force.Queue.Count==1 && force.Queue[0].Role==expected ?
                    null : $"{faction} Vehicles {number} did not order {expected}");
                field.Act(Action.CancelProduction,force.Queue[0].Ticket);
            }
            yield return Click(Action.Buy,(int)role);
            Require(force.Queue.Count==1 && force.Queue[0].Role==role && force.Supplies==0 && force.Personnel==0 ?
                null : role+" was not purchased at its advertised price");
            field.Act(Action.CancelProduction,force.Queue[0].Ticket);
            Require(force.Queue.Count==0 && force.Supplies==stats.Cost && force.Personnel==stats.Personnel ?
                null : role+" refund");
            if (hud.Keys) yield return Escape();

            var mark=game.Towns[2].Center;
            var road=Vector2.MoveTowards(mark,force.Yard,role==Role.TOS1A ? 160 : 320);
            Require(game.Map.Routes.Nearest(road,Travel.Wheel,out var open,24) ? null : "No battery position");
            var team=game.StageCheck(1,role,open,stats.Name);
            // Exercise the last complete salvo, including the empty supply card.
            int loaded=Profile.RocketBattery(role) ? stats.MissionRounds : stats.StoresFor(team.Equipment);
            team.Leader.Ammo=loaded;
            team.Leader.Facing=(open-mark).normalized;
            game.AdvanceTicks(8);
            field.Act(Action.Group,team.Id);
            yield return FrameFor(open,18,5);
            yield return Click(Action.AimMission,stats.CanScreen?1:0);
            Require(field.Mode==Tool.AimMission && field.MissionSmoke==stats.CanScreen ? null : role+" missing pick target");
            rig.Frame(mark,88);
            var point=lens.WorldToScreenPoint(mark.World(game.Map.Elevation(mark)));
            yield return PointFor(point,frames:3);
            Save(role+"Target");
            yield return Click(point);
            Require(field.Mode==Tool.Select ? null : role+" refused the target");
            game.AdvanceUntil(600,()=>team.Leader.Ammo!=loaded);
            Require(team.Mission!=null && team.Mission.Ordered && team.Mission.Smoke==stats.CanScreen &&
                team.Leader.Ammo==loaded-1 ? null : role+" did not fire the chosen payload");
            var (focus,span)=FrameBattery(team,open);
            yield return Frames(5);
            Require(hud.SelectedSupply(game.Groups[team.Id])==(team.Leader.Ammo,stats.StoresFor(team.Equipment)) ?
                null : role+" supply card missed the first shot");
            Save(role+"Firing");
            Require(!hud.HasPanelControl(Action.ForceTarget,0) ? null : role+" offered direct fire");
            yield return OrderShortcut(Action.HoldFire);
            Require(team.HoldFire ? null : role+" ignored hold fire");
            yield return CompactSupport(Action.AimMission,role+"Compact");
            yield return Click(Action.FireAtWill);
            Require(!team.HoldFire && team.Mission?.Ordered==true ? null : role+" lost the paused mission");
            if (role==Role.Katyusha)
            {
                var launch=game.Shells.First(s=>s.Source==role && s.Launch);
                var clear=new Rect(.08f,.22f,.74f,.64f);
                Require(clear.Contains(lens.WorldToViewportPoint(launch.Muzzle)) &&
                    clear.Contains(lens.WorldToViewportPoint(launch.At(launch.Tick+3))) ?
                    null : "Rocket launch hidden by the map or score strip");
                // Run at normal speed so the launch rush and its tail overlap the next shot.
                int empty=-1;
                bool half=false,overTown=false,impacts=false;
                void Observe()
                {
                    if (!half && team.Leader.Ammo==loaded/2)
                    {
                        half=true;
                        Save("KatyushaRipple");
                    }
                    if (empty<0 && team.Leader.Ammo==0) empty=game.Ticks;
                    if (empty<0) return;
                    if (!overTown && game.Ticks>=empty+Production.TicksPerSecond)
                    {
                        overTown=true;
                        rig.Frame(mark,54);
                    }
                    if (!impacts && game.Ticks>=empty+2*Production.TicksPerSecond)
                    {
                        impacts=true;
                        Save("KatyushaImpacts");
                    }
                }
                field.Act(Action.Pause);
                yield return Recording("KatyushaView",17*30,0,Observe);
                field.Act(Action.Pause);
                Require(half && impacts ? null : "Katyusha stopped before completing both sweeps");
                rig.Frame(focus,span);
            }
            game.AdvanceUntil(500,()=>team.Mission==null);
            Require(team.Leader.Ammo==loaded-stats.MissionRounds ? null : role+" salvo size");
            if (Profile.RocketBattery(role))
            {
                yield return Frames(4);
                Require(hud.SelectedSupply(game.Groups[team.Id])==(0,stats.StoresFor(team.Equipment)) ?
                    null : "Empty rocket rack showed rounds on the supply card");
                Save(role+"Empty");
            }
            if (stats.CanScreen)
            {
                Require(team.LaidAt<0 && team.PackUntil==game.Ticks+stats.PackTicks && game.MissionPoint(game.Groups[team.Id]).HasValue ?
                    null : "Badger did not start packing with smoke still in flight");
                game.AdvanceTicks(stats.PackTicks/2);
                yield return Drawn();
                Save("BadgerPacking");
                game.AdvanceUntil(500,()=>game.Map.Smoke.Count>=stats.MissionRounds);
                Require(game.Map.Smoke.Count>=stats.MissionRounds ? null : "No smoke over the crossing");
                rig.Frame(mark,42);
                for (int i=0;i<48;i++) { game.Tick(); yield return null; }
                Save("MarketScreen");
            }
            if (Flag("-clip"))
            {
                // The longer salvos are still firing when their first rounds hit.
                // Keep a second angle on those vehicles for the full ripple.
                string take=Value("-take");
                if (take!=null) yield return BatteryFilm(stats,open,mark,take);
                else
                {
                    if (role is Role.Sokol or Role.Katyusha)
                        yield return BatteryFilm(stats,open,mark,"Launch");
                    yield return BatteryFilm(stats,open,mark,"View");
                    yield return BatteryFilm(stats,open,mark,"Far");
                }
            }
        }

        static (Vector2 focus,float span) FrameBattery(Section team,Vector2 open)
        {
            // Look across the bore. Leave room in front for the round and behind for the backblast.
            for (int i=0;i<80 && Vector2.Dot(team.Lay,rig.North)>-.42f;i++)
                rig.Steer(.05f,new CameraInput { Spin=-1 });
            bool rocket=Profile.RocketBattery(team.Role);
            var focus=open+rig.Right*(rocket ? 3.5f : 1.5f)+rig.North*2;
            float span=field.Minimal ? (rocket ? 17 : 15) : (rocket ? 22 : 18);
            rig.Frame(focus,span);
            return (focus,span);
        }

        // Shoot a fresh HE mission with the ordinary F2 view. The paused first-round
        // HUD checks above would otherwise consume the launch sound before recording.
        // "View" cuts to the impacts. "Launch" stays on the vehicle, and "Far" does so
        // from the zoom a match opens at.
        static IEnumerator BatteryFilm(Profile stats,Vector2 open,Vector2 mark,string angle)
        {
            var role=stats.Family;
            bool launchOnly=angle!="View";
            Fresh(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Profile.BatteryFaction(role)));
            yield return null;
            var team=game.StageCheck(1,role,open,stats.Name);
            team.Leader.Facing=(open-mark).normalized;
            game.AdvanceTicks(8);
            Require(game.FireMission(game.Groups[team.Id],mark));
            const int second=Production.TicksPerSecond;
            game.AdvanceUntil(600,()=>team.LaidAt>=0 && game.Ticks>=team.LaidAt-second/2);
            Require(team.Mission is { Ordered:true,Smoke:false } && team.LaidAt>game.Ticks && field.MatchSpeed==1 ?
                null : role+" not ready to film");
            yield return CleanView();
            var (focus,span)=FrameBattery(team,open);
            if (angle=="Far")
            {
                rig.Center(focus,fieldZoom:true);
                span=rig.Span;
            }
            yield return Frames(4);

            var frame=new Rect(.03f,.05f,.94f,.9f);
            bool Framed(Vector3 position)
            {
                var p=lens.WorldToViewportPoint(position);
                return p.z>0 && frame.Contains(p);
            }
            int previous=game.Ticks,launched=0,landed=0,seen=0;
            string take=role+angle;
            int frames=0,cut=-1,firstHit=0,interval=0;
            void Observe()
            {
                foreach (var shot in game.Shells)
                {
                    if (shot.Side!=team.Side || shot.Source!=role || shot.Smoke) continue;
                    if (shot.Launch && shot.Tick>previous && shot.Tick<=game.Ticks)
                    {
                        if (cut<0) Require(Framed(shot.Muzzle) && Framed(shot.At(shot.Tick+2)) ?
                            null : role+" launch out of frame");
                        if (++launched==1) firstHit=shot.Explosion;
                        if (launched==2) interval=shot.Explosion-firstHit;
                    }
                    if (!shot.Burst || shot.Explosion<=previous || shot.Explosion>game.Ticks) continue;
                    ++landed;
                    if (cut>=0 && Framed(shot.Landing)) ++seen;
                }
                previous=game.Ticks;
                // Finish the current frame before the cut. The next pose and listener
                // then both start over town. Bound the size of the four long sequences.
                Save($"{take}{frames++:000}",jpg:true,quality:85);
                // Move the listener before the incoming sound is scheduled.
                if (launchOnly || firstHit==0 || game.Ticks<firstHit-2*second)
                {
                    rig.Steer(1f/30,new CameraInput { Spin=launchOnly ? -.036f : .033f });
                    rig.Frame(focus,span+Mathf.SmoothStep(0,2,frames/210f));
                    return;
                }
                if (cut<0)
                {
                    cut=frames;
                    if (Profile.RocketBattery(role))
                        for (int i=0;i<80 && Vector2.Dot(team.Lay,rig.North)<.995f;i++)
                            rig.Steer(.05f,new CameraInput { Spin=1 });
                }
                float t=(frames-cut)/30f-2;
                if (role==Role.Katyusha)
                {
                    // Track the two rows by cadence without chasing individual misses.
                    float pass=t/(Skirmish.Step*interval*(stats.MissionRounds-1));
                    float sweep=-Mathf.Cos(Mathf.Clamp01(pass)*2*Mathf.PI);
                    var across=Vector2.Perpendicular(team.Lay);
                    var spread=Skirmish.Barrage(role,team.Equipment,Vector2.Distance(open,mark),true,0);
                    rig.Frame(mark+across*(spread.Sweep.x*.26f*sweep),34);
                }
                else rig.Frame(mark,Mathf.SmoothStep(34,28,(t+2)/10));
            }
            int seconds=launchOnly ? 11 : role switch { Role.Badger=>22, Role.Branik=>13, _=>18 };
            field.Act(Action.Pause);
            yield return Recording(take,seconds*30,0,Observe,afterPose:true);
            field.Act(Action.Pause);
            yield return PressKey(Key.F2);
            Debug.Log($"BATTERY {take}: {launched} launches, cut frame {cut}, {seen}/{landed} impacts in frame");
            Require(!field.Minimal && launched==stats.MissionRounds && (launchOnly || landed==launched && seen==landed) ?
                null : take+" incomplete salvo footage");
        }
    }
}
#endif
