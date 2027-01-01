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
        static IEnumerator CheckUpdates()
        {
            var check=field.Updates;
            Require(field.Menu==Panel.Main && check.NewsPending ? null : "Background launch consumed the notes");
            FieldGame.FocusOverride=null;
            yield return Laid();
            Require(field.Menu==Panel.Main && check.NewsPending && hud.HasPanelControl(Action.Deploy,0) ? null : "Unread notes interrupted Play");
            // An update found this early has the place of the notes already. They are its other tab.
            if (!hud.HasPanelControl(Action.WhatsNew,0)) yield return Click(Action.Updates);
            var unread=hud.ControlCenter(Action.WhatsNew);
            yield return PointFor(unread);
            yield return PointFor(unread,left:true);
            Require(field.Menu==Panel.WhatsNew && check.NewsPending ? null : "Notes acknowledged before first layout");
            Point(unread);
            Canvas.ForceUpdateCanvases();
            yield return null;
            Require(field.Menu==Panel.WhatsNew && !check.NewsPending ? null : "Displayed notes still pending");
            Save("UpdateNews");
            yield return Click(Action.Back);
            Require(field.Menu==Panel.Main && !check.NewsPending ? null : "Notes did not return to Play");
            while (check.State==DesktopUpdate.Phase.Checking) yield return null;
            Require(check.State==DesktopUpdate.Phase.Ready ? null : "Desktop release "+check.State+" / "+check.Error);
            yield return Laid();
            Require(hud.HasPanelControl(Action.Updates,0) && !hud.HasPanelControl(Action.WhatsNew,0) ? null : "Missing update notice on the title");
            Save("UpdateNotice");
            yield return Click(Action.Updates);
            Require(field.Menu==Panel.Updates && hud.HasPanelControl(Action.GetUpdate,(int)DesktopUpdate.Phase.Ready) ?
                null : "Missing update action");
            Save("UpdatesReady");
            field.Act(Action.Back);
            Require(field.Menu==Panel.Main ? null : "Updates did not return to the title");
            var helper=new DesktopInstall();
#if UNITY_STANDALONE_OSX
            string folder=helper.Probe(check);
#else
            string folder=null;
            Require("The installer check needs the Mac player");
#endif
            string stage=Path.Combine(folder,"stage");
            double limit=Time.realtimeSinceStartupAsDouble+90;
            while (!File.Exists(Path.Combine(stage,"ready")) && !File.Exists(Path.Combine(stage,"failed")) &&
                Time.realtimeSinceStartupAsDouble<limit) yield return null;
            bool prepared=File.Exists(Path.Combine(stage,"ready"));
            helper.Abort();
            while (Directory.Exists(stage) && Time.realtimeSinceStartupAsDouble<limit)
                yield return null;
            Require(prepared && !Directory.Exists(stage) &&
                Directory.Exists(Path.Combine(folder,"Probe.app","Contents")) ?
                null : "Installer preparation failed: "+folder);
            Directory.Delete(folder,true);
            string source=Flag("-update-metadata") ? "saved release" : "public";
            Passed($"Headless check passed: verified {source} v{check.Version}, {check.Size} bytes, staged and cancelled");
        }

        static IEnumerator CheckMenus()
        {
            Save("MainMenu");
            var titlePosition=lens.transform.position;
            yield return Frames(30);
            Require((lens.transform.position!=titlePosition)==field.MenuMotion ? null : "Title camera motion");
            yield return Click(Action.WhatsNew);
            Require(field.Menu==Panel.WhatsNew && hud.NewsIndex==0 ? null : "Missing title notes");
            Save("WhatsNew");
            var titleSheet=hud.mainTexture;
            yield return Click(Action.NewsTopic,2);
            Require(hud.NewsIndex==2 && hud.mainTexture==titleSheet && hud.NewsPicture==FieldHud.Picture(Profile.FieldBus) ?
                null : "Free Towns notes lost the command bus on the shared sheet");
            Save("WhatsNewFreeTowns");
            yield return Click(Action.NewsTopic,3);
            Require(hud.NewsIndex==3 && hud.mainTexture==titleSheet ? null : "Base notes lost the title portraits");
            Save("WhatsNewBases");
            yield return Click(Action.NewsTopic,6);
            Require(hud.NewsIndex==6 ? null : "Cannot select construction notes");
            yield return PressKey(Key.RightArrow);
            Require(hud.NewsIndex==7 ? null : "Cannot advance to recruitment notes");
            Save("WhatsNewRecruitment");
            yield return PressKey(Key.UpArrow);
            yield return PressKey(Key.LeftArrow);
            yield return PressKey(Key.DownArrow);
            yield return PressKey(Key.DownArrow);
            Require(hud.NewsIndex==8 ? null : "The arrows don't follow the two columns of topics");
            yield return PressKey(Key.RightArrow);
            Require(hud.NewsIndex==9 ? null : "Cannot advance to transport notes");
            yield return PressKey(Key.RightArrow);
            Require(hud.NewsIndex==0 ? null : "Notes did not wrap to highlights");
            yield return Escape();
            Require(field.Menu==Panel.Main ? null : "Notes lost the title menu");
            yield return Click(Action.WhatsNew);
            yield return Click(Action.Updates);
            Require(field.Menu==Panel.Updates && hud.HasPanelControl(Action.ReleasePage,0) ? null : "Notes did not turn over to Updates");
            Save("Updates");
            yield return PressKey(Key.N);
            Require(field.Menu==Panel.WhatsNew ? null : "Updates shortcut did not open notes");
            yield return Click(Action.NewsTopic,2);
            yield return PressKey(Key.Tab);
            Require(field.Menu==Panel.Updates && hud.mainTexture==titleSheet ? null : "Notes lost Updates or its original portraits");
            yield return Click(Action.Back);
            Require(field.Menu==Panel.Main ? null : "Turning between notes and Updates lost the way back to the title");
            yield return ActFor(Action.Guide);
            Require(field.Menu==Panel.Guide && field.GuidePage==0 ? null : "The guide did not open at its page");
            Save("FieldGuide");
            int controls=field.Prefs.ControlsPage;
            yield return CompactStation("FieldGuideSmall",Action.SettingsPage,controls,585,338);
            yield return Click(Action.SettingsPage,controls);
            Require(field.Menu==Panel.Options && field.Prefs.Page==controls && hud.HasPanelControl(Action.EditKeys,0) ? null : "The guide did not lead to the keys");
            yield return Escape();
            Require(field.Menu==Panel.Guide && field.GuidePage==0 ? null : "The keys did not lead back to the guide");
            yield return PressKey(Key.RightArrow);
            Canvas.ForceUpdateCanvases();
            Require(field.GuidePage==1 && hud.HasPanelControl(Action.Training,0) ? null : "Missing training in guide");
            Save("FieldGuideTraining");
            yield return CompactStation("FieldGuideTrainingSmall",Action.Training,0,585,338);
            yield return PressKey(Key.Tab);
            Require(field.GuidePage==0 ? null : "The guide did not turn back to its first page");
            yield return PressKey(Key.LeftArrow);
            yield return PressKey(Key.F1);
            Require(field.Menu==Panel.Main ? null : "F1 did not close the guide");
            yield return CheckTraining();
            foreach (var step in CheckSettings()) yield return step;
            foreach (var step in CheckBattleMenus()) yield return step;
            yield return CheckWatching();
            yield return CheckRefusals();
            foreach (var mode in new[]{BattleMode.Holdout,BattleMode.Breakthrough})
            {
                field.Restart(new MatchRules(mode,5));
                if (mode==BattleMode.Breakthrough)
                    field.KeepBattles(Path.Combine(Application.temporaryCachePath,"MenuBattle.silt"));
                yield return Frames(2);
                CheckOpening();
                yield return OpeningRoute(mode==BattleMode.Holdout ? game.Wells : game.Towns[1],mode.ToString());
                yield return ActFor(Action.ToggleScore,frames:2);
                Require(hud.HasPanelControl(Action.Town,0) && hud.HasPanelControl(mode==BattleMode.Holdout ?
                    Action.LocateBase : Action.Town,mode==BattleMode.Holdout ? 0 : 3) ? null : "Missing "+mode+" objectives");
                Save(mode+"Orders");
                field.Act(Action.Back);
                yield return ActFor(Action.Chart,frames:2);
                Require(hud.ExpandedMap ? null : "Missing "+mode+" map");
                Save(mode+"Map");
                field.Act(Action.Chart);
                while (game.Winner==0 && game.Ticks<game.Rules.Deadline) game.Tick();
                yield return Frames(2);
                while (field.Holding) yield return null;
                Require(field.Menu==Panel.Report && game.Winner==-1 ? null : "Idle player won "+mode+" or missed report");
                Save(mode+"Defeat");
                if (mode==BattleMode.Breakthrough)
                {
                    while (field.HandsOff>0) yield return null;
                    while (field.Film==null) yield return null;
                    yield return Laid();
                    Require(hud.HasPanelControl(Action.WatchFilm,0) ? null : "The report has no film");
                    yield return Click(Action.WatchFilm);
                    while (field.Seeking || field.Menu==Panel.Loading) yield return null;
                    Require(field.Filming && field.OnCourse ? null : "Watch the film did not start playback");
                    yield return Laid();
                    yield return Click(Action.Back);
                    Require(!field.Filming && !field.OnCourse && field.Menu==Panel.Report ? null : "The film did not stop");
                    int last=field.Film.Clips.Count-1;
                    var clip=field.Film.Clips[last];
                    yield return Click(Action.FilmClip,last);
                    Require(field.Review is { Playing:false } review && review.Tick==clip.Tick && review.At==clip.At &&
                        review.Battle.Winner!=0 && !field.Seeking ? null : "Clicking a clip after stopping missed its moment");
                    yield return Laid();
                    yield return Click(Action.Back);
                    while (field.Review!=null) yield return null;
                    field.Act(Action.WatchBattle);
                    while (field.Seeking || field.Menu==Panel.Loading) yield return null;
                    Require(field.OnCourse && game.Winner==0 ? null : "Could not watch the opening");
                    field.Act(Action.Moment,field.Report.End);
                    Require(field.Seeking ? null : "Missing jump to the end");
                    yield return PressKey(Key.Escape);
                    Require(field.OnCourse && !field.Seeking ? null : "Escape did not drop the jump");
                    field.Act(Action.Back);
                    int left=game.Ticks;
                    field.Act(Action.Block);
                    for (int i=0;i<600 && field.Aloft>0;i++) yield return null;
                    Require(field.Aloft==0 ? null : "Replay did not return to camp");
                    yield return Frames(3);
                    Require(field.Menu==Panel.Report && game.Ticks==left ? null : "The camp advanced the replay");
                }
                yield return ActFor(Action.Confirm);
                if (field.Menu==Panel.Loading) Save("Loading");
                while (field.Menu==Panel.Loading) yield return null;
                Require(field.Menu==Panel.Field && game.Rules.Mode==mode && game.Ticks==0 ? null : "Rematch");
                CheckOpening();
                // The page after a battle ignores its first half second, and the rematch here began before that was over.
                while (field.HandsOff>0) yield return null;
                // Send a real order from the objective strip after the rematch.
                bool pickup=mode==BattleMode.Holdout;
                var group=game.OwnGroups[pickup ? 2 : 0];
                field.Act(Action.Group,group.Id);
                yield return ActFor(Action.ToggleScore,frames:2);
                var button=hud.ControlCenter(Action.Town,pickup ? 0 : game.Towns.Count-1);
                yield return RightClick(button);
                Require(group.Issued==1 && (pickup ? game.Wells.Contains(group.Destination) :
                    game.EastGate.BeyondGate(group.Destination)) ? null :
                    $"{mode} right-click issued {group.Issued} orders to {group.Destination}");
            }
        }

        static IEnumerator CheckWatching()
        {
            var game=Fresh(new MatchRules(BattleMode.Conquest,teamCount:4,aiMask:0));
            yield return null;
            var focus=rig.Focus;
            float span=rig.Span;
            yield return LocateRoute(game.Own.Yard,game.Foe.Yard,"Conquest");
            yield return Settle(focus,span);
            field.Act(Action.Group,0);
            field.Act(Action.Blueprint,(int)Works.Sandbags);
            Require(!field.View.RevealEnemies && field.Mode==Tool.Build ? null : "Conquest did not start under fog with a building selected");

            void LoseHeadquarters(Force army)
            {
                army.Sites[0].Lost=true;
                army.Sites[0].Capture=1;
                do game.Tick(); while (game.Winner==0 && game.Ticks%Production.TicksPerSecond!=0);
            }
            LoseHeadquarters(game.Own);
            yield return Frames(2);
            Require(field.Menu==Panel.Eliminated && hud.HasPanelControl(Action.Main,0) && game.Winner==0 &&
                field.First==null && field.Mode==Tool.Select ? null : "Elimination retained a tool or skipped the choice to watch");
            Save("HeadquartersLost");
            var state=game.StateHash();
            yield return Click(Action.Back);
            yield return PressKey(Key.B);
            Require(field.Menu==Panel.Field && field.View.RevealEnemies && field.Picture.Count>0 &&
                field.Mode==Tool.Select && !hud.HasPanelControl(Action.Tab,0) && !hud.HasPanelControl(Action.Tab,2) ?
                null : "A watching player lost sight of the field or could still build");
            Save("Watching");
            int rival=field.NextRival;
            yield return PressKey(Key.O);
            int shown=field.NextRival;
            yield return ActFor(Action.Enemy,rival);
            Require(shown!=rival && field.NextRival==shown ? null : "Key and click show a watcher different enemy bases");
            yield return Click(Action.Chart);
            yield return Click(hud.ScoreButton());
            Require(hud.ExpandedMap && hud.ScoreOpen && game.StateHash()==state ?
                null : "Watching the surviving armies changed the match or lost the map");
            Save("WatchingMap");
            LoseHeadquarters(game.Rival);
            yield return Frames(2);
            Require(field.Menu==Panel.Field && game.Rival.Beaten ? null : "Another army leaving repeated the loss dialog");
            field.Act(Action.Menu);
            LoseHeadquarters(game.Of(2));
            yield return Frames(2);
            Require(field.Menu==Panel.Report && game.Winner!=0 ? null : "Final result did not replace the observer menu");
        }

        // A key, a button and a click ask the same row of the order table. What it refuses leaves everything as it was.
        static IEnumerator CheckRefusals()
        {
            var game=Fresh(new MatchRules(BattleMode.Conquest));
            // The battle before this one has just ended, and its page takes no key or click for half a second.
            do yield return null; while (field.HandsOff>0);
            var home=game.Sites[0].Position;
            Group Send(Role role,float up)
            {
                var g=game.Groups[game.StageCheck(1,role,home+new Vector2(30,up)).Id];
                game.AdvanceUntil(50,()=>g.ReportedAt>=0);
                field.Act(Action.Group,g.Id);
                return g;
            }

            var crew=Send(Role.Mortar,0);
            var people=game.Sections(1)[crew.Id].People;
            var rounds=Array.ConvertAll(people,p=>p.Ammo);
            foreach (var p in people) p.Ammo=0;
            // Read the notice on the press frame. A slow release frame can outlast it.
            SendKeys(Key.F);
            yield return null;
            var refusal=field.Message;
            yield return HoldKeys(1);
            Require(field.Mode==Tool.Select && refusal!=null && refusal==field.NoRounds && !hud.HasPanelControl(Action.AimMission,0) ?
                null : "An empty mortar took aim by key, or kept its reason to itself");
            for (int i=0;i<people.Length;i++) people[i].Ammo=rounds[i];
            yield return PressKey(Key.F);
            Require(field.Mode==Tool.AimMission ? null : "A loaded mortar took no aim by key");

            foreach (var (role,offered) in new[]{(Role.Hauler,false),(Role.Line,true)})
            {
                Send(role,12);
                hud.LayersOpen=true;
                yield return PressKey(Key.F);
                Require((field.Mode==Tool.ForceTarget)==offered && hud.LayersOpen!=offered ? null : $"{role} took the key for Attack wrongly: {field.Mode}, Layers {(hud.LayersOpen ? "open" : "closed")}, said {field.Message}");
            }

            var pad=game.Prebuild(Works.Helipad);
            var truck=Send(Role.Hauler,24);
            yield return FrameFor(pad.Position,80,5);
            yield return RightClick(hud.ControlCenter(Action.LocateBase,game.Sites.IndexOf(pad)));
            Require(game.SupplyFor(truck)?.Destination==pad ? null : "The sign of a helipad sent the truck there without a delivery");
            yield return FrameFor(home,80,5);
            yield return RightClick(hud.ControlCenter(Action.Base));
            Require(game.SupplyFor(truck)==null && Vector2.Distance(truck.Destination,home)<1 ? null : "The sign of the headquarters did not call the truck home");
        }

        static IEnumerable CheckSettings()
        {
            // The page after a battle ignores its first half second, and the training before this ended with one.
            while (field.HandsOff>0) yield return null;
            Canvas.ForceUpdateCanvases();
            yield return Click(Action.Options);
            yield return Click(Action.SettingsPage,field.Prefs.DiagnosticsPage);
            Require(field.Menu==Panel.Options && field.Prefs.Page==field.Prefs.DiagnosticsPage &&
                field.Prefs.ShareMatches && !field.Diagnostics.CanShare ? null :
                "Diagnostics page, fresh default or automated session isolation failed");
            yield return PressKey(Key.Escape);
            Require(field.Menu==Panel.Main ? null : "Cannot leave diagnostics");
            field.Act(Action.Options);
            yield return ActFor(Action.SettingsPage,0);
            Save("Settings");
            var prefs=field.Prefs;
            yield return PressKey(Key.LeftArrow);
            Require(prefs.Page==prefs.Pages.Length-1 ? null : "Settings did not wrap to the last tab");
            yield return PressKey(Key.RightArrow);
            Require(prefs.Rows==prefs.Video ? null : "Settings did not wrap to Video");
            yield return PressKey(Key.Tab);
            Require(prefs.Rows==prefs.Graphics ? null : "Tab did not advance to Graphics");
            yield return PressKey(Key.DownArrow);
            int presetIndex=prefs.CurrentPreset;
            yield return PressKey(Key.RightArrow);
            Require(prefs.Rows==prefs.Graphics && prefs.CurrentPreset==(presetIndex+1)%Preferences.PresetNames.Length ?
                null : "The first row did not change the graphics preset");
            field.Act(Action.Defaults);
            for (int page=0;page<prefs.Pages.Length;page++)
            {
                yield return Click(Action.SettingsPage,page);
                Require(prefs.Page==page && field.Menu==Panel.Options?null:"Cannot reach "+prefs.Pages[page].name);
                Save("Settings"+prefs.Pages[page].name);
                if (prefs.Pages[page].name is "Graphics" or "Interface" or "Audio")
                    yield return CompactStation("Settings"+prefs.Pages[page].name+"Small",Action.SettingsPage,page,585,338);
                if (page==prefs.ControlsPage)
                {
                    yield return PressKey(Key.F1);
                    Require(field.Menu==Panel.Guide && field.GuidePage==0 ? null : "Settings did not open the guide");
                    yield return PressKey(Key.F1);
                    Require(field.Menu==Panel.Options && prefs.Page==page ? null : "Lost control settings on return");
                }
                int[] defaults=Array.ConvertAll(prefs.Rows,row=>row.Value);
                if (prefs.Rows==prefs.Audio)
                {
                    Vector2 Level(Preference slider,int choice) =>
                        hud.ControlCenter(Action.SetPreference,Array.IndexOf(prefs.Rows,slider)*10+choice);
                    Require(hud.HasPanelControl(Action.PlaySample,0) ? null : "Missing selection sound sample");
                    int effectsChoice=prefs.Effects.Selected;
                    yield return PointFor(Level(prefs.Combat,0),left:true);
                    yield return PointFor(Level(prefs.Effects,effectsChoice==0?1:0),left:true);
                    Require(prefs.Combat.Selected==0 && prefs.Effects.Selected==effectsChoice ?
                        null : "Mixer drag changed a different channel");
                    yield return PointFor(Level(prefs.Combat,1),left:true);
                    Require(prefs.Combat.Selected==1 ? null : "Drag lost its original mixer channel");
                    yield return PointFor(Level(prefs.Combat,2));
                    Require(FieldAudio.CombatVolume==.5f ? null : "Mixer missed the release position");
                    yield return PointFor(Level(prefs.Combat,3));
                    Require(FieldAudio.CombatVolume==.5f ? null : "Mixer kept dragging after release");
                    foreach (var slider in new[]{prefs.Volume,prefs.Selection})
                    {
                        yield return PointFor(Level(slider,0),left:true);
                        Require(!prefs.CanPlaySample ? null : "Silent channel still offers a sample");
                        yield return PointFor(Level(slider,2));
                        Require(prefs.CanPlaySample && slider.Value==50 && FieldAudio.MasterVolume==.5f ?
                            null : "Mixer did not restore the sample after dragging "+slider.Name);
                    }
                }
                if (prefs.Rows==prefs.Graphics)
                {
                    var pipeline=(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)
                        UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                    for (int preset=0;preset<Preferences.PresetNames.Length;preset++)
                    {
                        yield return ActFor(Action.Preset,preset);
                        Require(prefs.CurrentPreset==preset &&
                            pipeline.mainLightShadowmapResolution==prefs.ShadowMap.Value &&
                            pipeline.shadowDistance==field.Video.ShadowReach &&
                            QualitySettings.globalTextureMipmapLimit==prefs.Textures.Value ? null : "Graphics preset failed");
                    }
                }
                for (int row=0;row<prefs.Rows.Length;row++)
                {
                    var pref=prefs.Rows[row];
                    if (pref==prefs.Size || pref==prefs.Refresh)
                    {
                        var cycle=pref==prefs.Size?Action.CycleResolution:Action.CycleRefresh;
                        field.Act(cycle,-1);
                        Require(pref.Selected==pref.Labels.Length-1?null:"Display list failed to wrap");
                        field.Act(cycle,1);
                        continue;
                    }
                    for (int choice=0;choice<pref.Labels.Length;choice++)
                    {
                        field.Act(Action.SetPreference,row*10+choice);
                        Require(pref.Selected==choice?null:"Choice failed: "+pref.Name);
                        if (pref==prefs.Voices)
                            Require(Mathf.Approximately(SquadVoices.Volume,pref.Factor)?null:"Radio volume not applied");
                        if (pref==prefs.Chatter)
                            Require(SquadVoices.Chatter==(Chatter)pref.Value?null:"Radio chatter not applied");
                        if (pref==prefs.Combat)
                            Require(Mathf.Approximately(FieldAudio.CombatVolume,pref.Factor)?null:"Combat volume not applied");
                        if (pref==prefs.Effects)
                            Require(Mathf.Approximately(FieldAudio.EffectsVolume,pref.Factor)?null:"Effects volume not applied");
                    }
                }
                if (prefs.Rows.Contains(prefs.Pan))
                    Require(rig.ReverseWheel && rig.TurnSpeed==1.5f ? null : "Camera options not applied");
                if (prefs.Rows==prefs.Audio) Require(field.Muted && !prefs.CanPlaySample ? null : "Mute not applied");
                Require(AudioListener.volume==0 ? null : "Options enabled test audio output");
                if (prefs.Rows.Contains(prefs.Stats))
                {
                    // captureFramerate controls game time, not the real frame timer.
                    float deadline=Time.realtimeSinceStartup+2;
                    while (field.Performance==null && Time.realtimeSinceStartup<deadline) yield return null;
                    Require(field.Performance?.Contains("SIM")==true?null:"Missing detailed performance sample");
                }
                if (prefs.Rows.Contains(prefs.Contrast))
                {
                    yield return SaveAfter(1,"EffectsApplied");
                    var stack=UnityEngine.Rendering.VolumeManager.instance.stack;
                    var color=stack.GetComponent<UnityEngine.Rendering.Universal.ColorAdjustments>();
                    Require(Landscape.DaylightFactor==0 ? null : "The camp ignored the Moonlight choice in Settings");
                    Require(Mathf.Approximately(color.contrast.value,prefs.Contrast.Value) ?
                        null : $"Volume settings not applied: contrast {color.contrast.value}");
                }
                field.Act(Action.Defaults);
                Require(defaults.SequenceEqual(prefs.Rows.Select(row=>row.Value))?null:"Tab reset failed");
            }
            field.Act(Action.SettingsPage,Array.FindIndex(prefs.Pages,p=>p.rows.Contains(prefs.StartPaused)));
            field.Act(Action.SetPreference,Array.IndexOf(prefs.Rows,prefs.StartPaused)*10+1);
            yield return Click(Action.Back);
            Require(field.Menu==Panel.Main?null:"Settings did not return to the main menu");
        }

        static IEnumerable CheckBattleMenus()
        {
            yield return ActFor(Action.Setup);
            Save("BattleSetup");
            var original=field.Setup;
            Require(original.TeamCount==2 && original.AiMask==2 ? null : "Solo did not start with one computer");
            yield return Click(Action.SoloArmies,3);
            Require(field.Setup.TeamCount==3 && field.Setup.AiMask==6 && field.Setup.Hostile(1,2) ? null : "Missing third army");
            yield return Click(Action.SoloArmies,FieldGame.TwoPairs);
            yield return Click(Action.ChooseOpponent,FieldGame.ComputerFlag(2,(int)Faction.China));
            yield return Click(Action.ChooseOpponent,FieldGame.ComputerFlag(3,(int)Faction.FreeTowns));
            var pairs=field.Setup;
            Require(pairs.Pairs && pairs.AiMask==14 && !pairs.Hostile(1,2) && pairs.Hostile(1,-2) &&
                pairs.FactionFor(2)==Faction.China && pairs.FactionFor(-2)==Faction.FreeTowns ?
                null : "Solo ally and enemy flags did not address their own seats");
            Save("SoloPairs");
            yield return Click(Action.SoloArmies,4);
            Require(field.Setup.Parties==4 && field.Setup.Hostile(1,2) && field.Setup.AiMask==14 ?
                null : "Solo four-way battle kept its alliances");
            yield return Click(Action.SoloArmies,2);
            Require(field.Setup.SameArmies(original) && field.Setup.AiMask==2 ? null : "Solo duel was not restored");
            foreach (var mode in new[]{BattleMode.Holdout,BattleMode.Breakthrough})
            {
                yield return Click(Action.ChangeMode,(int)mode);
                int preset=MatchRules.DefaultMinutes(mode);
                Require(field.Setup.Minutes==preset && hud.HasPanelControl(Action.Duration,preset) &&
                    FieldGame.DurationChoice(mode,15)==preset && FieldGame.DurationChoice(mode,30)==30 ?
                    null : $"Missing preset or lost custom time for {mode}");
                Save(mode+"Setup");
            }
            yield return Click(Action.Stock,500);
            Require(field.Setup.Supplies==500 ? null : "Breakthrough used the attacker's adjusted stock as the order value");
            field.Act(Action.Stock,original.Supplies);
            yield return Click(Action.ChangeMode,(int)original.Mode);
            foreach (var faction in new[]{Faction.FreeTowns,Faction.China})
            {
                yield return Click(Action.ChooseFaction,(int)faction);
                Require(field.Setup.AlderFaction==faction && field.Setup.FactionFor(-1)==Faction.Union ?
                    null : "Faction selection lost the solo opponent");
                // The last camp stays in view until the next one is complete, and no frame waits for it.
                double chosen=Time.realtimeSinceStartupAsDouble,last=chosen,longest=0;
                while (field.View.Camped!=faction && last-chosen<60)
                {
                    Require(field.View.Camped!=null ? null : "The title stood empty while an army came in");
                    yield return null;
                    double now=Time.realtimeSinceStartupAsDouble;
                    (longest,last)=(Math.Max(longest,now-last),now);
                }
                Require(field.View.Camped==faction ? null : faction+" never made camp");
                Debug.Log($"CAMP {faction} after {(last-chosen)*1000:0} ms, longest frame {longest*1000:0} ms");
            }
            Save("ChinaSetup");
            yield return CompactStation("ChinaSetupSmall",Action.ChooseFaction,(int)Faction.China,585,338);
            yield return Click(Action.ChooseFaction,(int)Faction.Frontier);
            field.Act(Action.Stock,field.Setup.Supplies);
            Require(field.Setup.AlderFaction==Faction.Frontier ? null : "Stock change reset Frontier selection");
            Save("FrontierSetup");
            yield return Click(Action.ChooseOpponent,(int)Faction.Frontier);
            Require(field.Setup.FactionFor(-1)==Faction.Frontier ? null : "A mirror match did not take");
            yield return Click(Action.ChooseOpponent,FieldGame.AnyOpponent);
            Require(field.Opponent==FieldGame.AnyOpponent ? null : "Random opponent did not take");
            yield return Click(Action.ChooseOpponent,(int)Faction.Union);
            yield return Click(Action.ChooseFaction,(int)Faction.Union);
            Require(field.Setup.AlderFaction==Faction.Union && field.Setup.FactionFor(-1)==Faction.Union ? null : "Changing army lost an explicit opponent");
            yield return Click(Action.ChooseFaction,(int)Faction.Frontier);
            Require(game.Ticks==0 ? null : "Menus advanced time");
            field.Act(Action.Deploy);
            while (field.Menu==Panel.Loading) yield return null;
            Require(Mathf.Approximately(lens.orthographicSize,rig.Span*.5f) &&
                RenderSettings.fogColor==lens.backgroundColor && rig.OnField && !RenderSettings.skybox &&
                field.View.Camped==null ? null : "Title shot leaked into battle");
            yield return null;
            CheckOpening();
            Require(game.Own.Faction==Faction.Frontier && game.Foe.Faction==Faction.Union ?
                null : "New battle reused the title screen factions");
            Require(field.Paused && game.Ticks==0 && !field.Training.Active ? null : "Expected a paused, unguided battle");
            // Headless play may still have the loading sheet's hit boxes
            // until the canvas is flushed for the first field frame.
            Canvas.ForceUpdateCanvases();
            Require(hud.Inset==0 && hud.HasPanelControl(Action.Map,0) && hud.HasPanelControl(Action.ToggleRoster,0) &&
                hud.UnitShortcuts()>0 && !hud.Keys && !hud.HasPanelControl(Action.Blueprint,(int)Works.ForwardBase) &&
                !hud.HasPanelControl(Action.RosterPage,1)
                ? null : "Opening field lost army strip or opened a drawer");
            field.View.CheckGround();
            Save("FieldStart");
            yield return HoverUnits();
            Require(hud.Hit(hud.ShortcutPoint(0),out _)==(Action.Group,0) ? null : "First unit missing from quick roster");
            var stock=hud.ControlCenter(Action.Delivery);
            var inset=hud.ControlCenter(Action.Map);
            int issued=field.First?.Issued??0;
            yield return RightClick(stock);
            Require((field.First?.Issued??0)==issued && !field.Aiming ? null : "Delivery sent an order");
            var steady=SteadyField();
            // In a low window the tiles lie over the minimap while a page is open, and its sign beside the numbers
            // stands for it. Otherwise it never leaves its place.
            void CheckMinimap(string step)
            {
                bool covered=hud.column.Folds && hud.OrdersOpen;
                Require(hud.HasPanelControl(Action.Map,0)!=covered && (!covered || hud.HasPanelControl(Action.Back,0)) ?
                    null : step+(covered ? " left the minimap under the tiles" : " lost the minimap"));
                Require(covered || hud.ControlCenter(Action.Map)==inset ? null : step+" moved the minimap");
            }
            yield return Click(Action.Tab,0);
            steady("Build");
            Save("BuildPanel");
            hud.CheckOrderView();
            CheckMinimap("Opening orders");
            // Layers hang on the minimap, so where the tiles cover it Build closes first.
            bool folds=hud.column.Folds;
            if (folds)
            {
                yield return Click(Action.Back);
                steady("Back to the minimap");
                Require(!hud.OrdersOpen ? null : "The minimap's sign left Build open");
                CheckMinimap("Its sign");
            }
            yield return Click(Action.MapOptions);
            Require(hud.LayersOpen && hud.OrdersOpen!=folds ? null : "Layers did not open, or closed Build");
            yield return Escape();
            Require(!hud.LayersOpen && hud.OrdersOpen!=folds && field.Menu==Panel.Field ? null : "Dismissing Layers closed Build or the field");
            if (folds) yield return Click(Action.Tab,0);
            yield return Click(Action.Tab,1);
            steady("Switch Build tabs");
            Require(hud.OrdersOpen && hud.Tab==1 ? null : "Build tab did not turn to Defence");
            CheckMinimap("Build tab");
            yield return Click(Action.Tab,1);
            steady("Close Defence");
            CheckMinimap("Closing Defence");
            Require(hud.Inset==0 &&
                !hud.Keys && !hud.HasPanelControl(Action.Blueprint,(int)Works.Trench)?null:"Closed panel kept hidden controls");
            yield return PressKey(Key.B);
            steady("Recruit key");
            Require(hud.Keys && hud.Tab==2 && hud.HasPanelControl(Action.Buy,(int)Role.Line)?null:"Recruit did not reopen the order grid");
            hud.CheckOrderView();
            yield return Escape();
            steady("Close Recruit");
            Require(!hud.Keys && hud.Inset==0?null:"Esc did not return to field");
            // Only Details takes the drawer's width. The survey uses the whole view.
            void CheckDistrict(string step,bool details)
            {
                steady(step);
                Require(hud.ExpandedMap ? null : $"{step}: map closed, panel {hud.OpenPanel}");
                Require(hud.DistrictDetails==details && hud.Survey!=details ? null :
                    $"{step}: Details {hud.DistrictDetails}, survey {hud.Survey}");
                float expected=details?hud.DrawerInset():0;
                Require(hud.Inset==expected ? null : $"{step}: inset {hud.Inset}, expected {expected}");
                var delivery=hud.ControlCenter(Action.Delivery);
                Require(delivery==stock ? null : $"{step}: delivery moved from {stock} to {delivery}");
                var hit=hud.Hit(stock,out _);
                Require(hit==(Action.Delivery,0) ? null : $"{step}: {hit} covers delivery at {stock}");
            }
            yield return Click(Action.Chart);
            CheckDistrict("Map",false);
            yield return Click(Action.ChartInfo);
            CheckDistrict("Open Details",true);
            yield return Click(Action.ChartInfo);
            CheckDistrict("Close Details",false);
            yield return Escape();
            yield return Click(Action.Tab,0);
            Canvas.ForceUpdateCanvases();
            steady("Reopen Build");
            hud.CheckOrderView();
            CheckMinimap("Drawer round trip");
            Require(field.Paused && game.Ticks==0?null:"Drawer round trip advanced play");
            yield return Click(Action.Tab,0);
            Require(!hud.Keys && hud.Inset==0 ? null : "Second Base click left the drawer open");
            CheckMinimap("Closing Build");
            yield return ActFor(Action.Pause,frames:10);
            var fieldTruck=game.OwnGroups.First(g=>g.Role==Role.Hauler);
            int truckOrders=fieldTruck.Issued;
            yield return HoverUnits();
            yield return Click(hud.ShortcutPoint(fieldTruck.Id));
            Require(field.First==fieldTruck && fieldTruck.Issued==truckOrders && hud.Inset==0 ?
                null : "Quick selection issued an order or opened a drawer");
            yield return ActFor(Action.ToggleUnit);
            Require(field.First==fieldTruck && hud.UnitDetails ? null : "Could not inspect Frontier truck");
            Save("FrontierTruck");
            field.Act(Action.ToggleUnit);
            field.Act(Action.Group,0);
            Require(field.First!=null?null:"Missing test selection");
            steady=SteadyField();
            yield return ActFor(Action.Support);
            steady("Support");
            yield return Escape();
            Require(hud.OpenPanel==Action.Ground && field.First!=null && field.Menu==Panel.Field ? null : "Escape lost selection behind Support");
            yield return Escape();
            Require(field.First==null && field.Menu==Panel.Field?null:"Escape should deselect");
            field.Act(Action.Chart);
            field.Issue(game.Company.Yard);
            var notice=field.Message;
            yield return null;
            Require(hud.ExpandedMap && notice=="Select a unit first"?null:"Rejected map order lost its notice");
            Save("MapNotice");
            yield return Escape();
            Require(!hud.ExpandedMap && field.Menu==Panel.Field?null:"Escape did not close the map");
            yield return Escape();
            Require(field.Menu==Panel.Pause?null:"Escape should open the pause menu");
            steady("Pause");
            int tick=game.Ticks;
            Save("Pause");
            yield return PointFor(Vector2.zero);
            Canvas.ForceUpdateCanvases();
            bool dirty=false;
            void Redraw() => dirty=true;
            hud.RegisterDirtyVerticesCallback(Redraw);
            try
            {
                string stats=field.Performance;
                yield return null;
                Require((!dirty || stats!=field.Performance) && hud.HasPanelControl(Action.Options,0) ?
                    null : "Unchanged solo pause rebuilt or lost its buttons");
                dirty=false;
                yield return PressKey(Key.DownArrow);
                Require(dirty && hud.FocusedMenuAction==Action.Options ? null : "Pause focus did not redraw");
                dirty=false;
                yield return PointFor(hud.ControlCenter(Action.Options));
                Require(dirty ? null : "Pause hover did not redraw");
            }
            finally { hud.UnregisterDirtyVerticesCallback(Redraw); }
            IEnumerator ReturnToPause(Action pointed)
            {
                var still=field.Pointer;
                var escape=Escape();
                // Inspect both the opening draw and the retained one on key release.
                while (escape.MoveNext())
                {
                    yield return escape.Current;
                    Canvas.ForceUpdateCanvases();
                    Require(field.Menu==Panel.Pause && field.Pointer==still && hud.Hit(still,out _)==(pointed,0) &&
                        hud.FocusedMenuAction==Action.Back && hud.ShowsPauseHighlights(pointed) ?
                        null : $"Pause lost keyboard focus or stationary hover over {pointed}");
                }
            }
            yield return Click(Action.Options);
            Require(field.Menu==Panel.Options?null:"Settings should open from pause");
            steady("Settings");
            yield return ReturnToPause(Action.Options);
            yield return Click(Action.Restart);
            Require(field.Menu==Panel.Confirm?null:"Restart should require confirmation");
            steady("Restart confirmation");
            yield return ReturnToPause(Action.Restart);
            yield return Click(Action.Restart);
            yield return PressKey(Key.Tab);
            yield return PressKey(Key.Enter);
            Require(field.Menu==Panel.Pause ? null : "The restart question ignored Tab and Enter");
            Require(field.Menu==Panel.Pause && tick>0 && game.Ticks==tick?null:"Pause navigation advanced the match");
            yield return PressKey(Key.DownArrow);
            Require(hud.FocusedMenuAction==Action.Options ? null : "Stationary hover took keyboard focus");
            yield return Escape();
            Require(field.Menu==Panel.Field && !field.Paused?null:"Escape should resume the battle");
            steady("Resume");
            field.Act(Action.Pause);
            yield return ReturnToPause(Action.Restart);
            yield return Escape();
            steady("Reopen pause");
            yield return Click(hud.RecruitButton());
            Require(hud.Keys && hud.Tab==2?null:"Recruit heading did not show numbered orders");
            var company=game.Company;
            float before=company.Supplies;
            int queued=company.Queue.Count;
            yield return PressKey(Key.F2);
            Require(field.Minimal && !hud.Keys?null:"Numbered orders stayed active without a sidebar");
            yield return PressKey(Key.Digit1);
            Require(field.First!=null && company.Supplies==before && company.Queue.Count==queued?
                null:"A hidden order intercepted roster selection");
            yield return PressKey(Key.B);
            Require(!field.Minimal && hud.Keys && hud.Tab==2?null:"Recruit keys opened off screen");
            yield return PressKey(Key.F2);
            yield return PressKey(Key.Z);
            Require(!field.Minimal && hud.Keys && hud.Tab==0?null:"Build keys opened off screen");
            yield return ActFor(Action.Blueprint,(int)Works.Trench);
            Require(field.Mode==Tool.Build && !hud.Keys && hud.OpenPanel==Action.Ground ? null : "Trench tool left the build cards open");
            yield return Click(hud.RecruitButton());
            yield return Click(Action.Tab,3);
            Require(field.Mode==Tool.Select && hud.Keys && hud.Tab==3?null:"Vehicles kept a build tool or lost its shortcuts");
            yield return ActFor(Action.Chart);
            yield return Click(Action.Menu);
            Require(field.Menu==Panel.Pause?null:"Sidebar menu unavailable over map");
            yield return Click(Action.Leave);
            Require(field.Menu==Panel.Leave?null:"Leave should require confirmation");
            yield return ReturnToPause(Action.Leave);
            yield return Click(Action.Back);
            Require(field.Menu==Panel.Field && hud.ExpandedMap && field.Paused?null:"Lost map or manual pause");
            field.Act(Action.Chart);
            field.Act(Action.Pause);
        }

        // How the lessons start, end and go on. What they teach is played through in the training scenario.
        static IEnumerator CheckTraining()
        {
            var training=field.Training;
            var setup=field.Setup;
            IEnumerator Loaded()
            {
                while (field.Menu==Panel.Loading) yield return null;
                yield return Laid();
            }
            void Choose(MatchRules rules)
            {
                field.Act(Action.Setup);
                field.Act(Action.ChooseFaction,(int)rules.AlderFaction);
                field.Act(Action.ChangeMode,(int)rules.Mode);
                field.Act(Action.Stock,rules.Supplies);
                field.Act(Action.Back);
            }

            Require(training.Available && !training.Active && hud.HasPanelControl(Action.Training,Training.Resume) ?
                null : "Missing guided battle on the title");
            Choose(setup.With(alderFaction:Faction.Frontier,mode:BattleMode.Conquest,supplies:200));
            var chosen=field.Setup;
            field.Act(Action.Training);
            yield return Loaded();
            var game=field.Game;
            Require(field.Menu==Panel.Field && training.Active && training.Lesson==Training.Step.Look && field.Setup.Equals(chosen) &&
                game.Rules.Equals(Training.Rules(chosen.AlderFaction)) && game.OwnGroups.All(g=>g.Issued==0) ?
                null : "The guided battle took the player's setup or changed it");
            yield return CompactStation("TrainingStart",Action.Training,Training.Skip,585,338);
            // A tooltip under the pointer would take priority over the opening tip.
            var hints=field.Prefs.Hints;
            int savedHints=hints.Selected;
            hints.Choose(0);
            yield return Laid();
            Require(!hud.ShowsReach(hud.OpeningTip,ReachSurface.Field) ? null : "Opening tip competed with training");
            yield return ActFor(Action.Training,Training.Leave);
            Canvas.ForceUpdateCanvases();
            Require(hud.ShowsReach(hud.OpeningTip,ReachSurface.Field) ? null : "Ending training suppressed the opening tip");
            hints.Choose(savedHints);

            field.Act(Action.Guide);
            field.Act(Action.GuidePage,1);
            yield return HoldKeys(1,Key.D);
            var focus=rig.Focus;
            yield return ActFor(Action.Training);
            Require(field.Menu==Panel.Field && field.Game==game && training.Active && rig.Focus==focus && !rig.Steered ?
                null : "Resuming lost the battle, or a direction held in the guide moved the field");
            yield return HoldKeys(1);
            yield return PressKey(Key.D);
            Require(rig.Focus!=focus && training.Panned && !training.Zoomed ? null : "Pan missed or counted as zoom");
            float span=rig.Span;
            yield return InspectFor(game.Own.Depot.Position,false,1);
            Require(rig.Span!=span && !training.Zoomed ? null : "Camera command counted as manual zoom");
            yield return PressKey(Key.Minus);
            Require(training.Lesson==Training.Step.Select && training.Praising ? null : "Missed camera movement");

            // A skipped lesson takes along those that need it, and the last one ends by itself.
            foreach (var next in new[]{Training.Step.Recruit,Training.Step.Score,Training.Step.Tank,Training.Step.Supply,Training.Step.Done})
            {
                field.Act(Action.Training,Training.Skip);
                Require(training.Lesson==next ? null : $"Skip went to {training.Lesson} instead of {next}");
            }
            yield return Frames(900,()=>!training.Active);
            Require(!training.Active && training.Guided && field.Game==game && field.Menu==Panel.Field ? null : "The last lesson never ended");

            int score=Training.First+(int)Training.Step.Score;
            field.Act(Action.Guide);
            yield return ActFor(Action.GuidePage,1);
            Canvas.ForceUpdateCanvases();
            Save("TrainingGuide");
            yield return Click(Action.Training,score);
            Require(field.Menu==Panel.Field && field.Game==game && training.Active && training.Lesson==Training.Step.Score &&
                hud.HasPanelControl(Action.Training,Training.Leave) ? null : "The guide did not go back to a lesson");
            yield return PressKey(Key.F2);
            Require(!hud.HasPanelControl(Action.Training,Training.Leave) ? null : "Training stayed on the hidden HUD");
            yield return PressKey(Key.F2);

            field.Act(Action.Menu);
            field.Act(Action.Restart);
            field.Act(Action.Confirm);
            yield return Loaded();
            Require(field.Game!=game && field.Game.Rules.Equals(game.Rules) && training.Active && training.Lesson==Training.Step.Score ?
                null : "Restart lost the guided battle or its lesson");
            field.Game.DeclareWinner(field.Game.Viewer);
            yield return null;
            Require(field.Menu==Panel.Report && !training.Active && !training.Guided ? null : "Training outlived its battle");
            // The page doesn't listen for its first half second, so nobody can ask for the next battle sooner.
            while (field.HandsOff>0) yield return null;
            field.Act(Action.Confirm);
            yield return Loaded();
            game=field.Game;
            field.Act(Action.Guide);
            yield return ActFor(Action.GuidePage,1);
            Canvas.ForceUpdateCanvases();
            Require(!hud.HasPanelControl(Action.Training,score) && !hud.HasPanelControl(Action.Training,Training.Resume) ?
                null : "The guide offered lessons in a battle that was not made for them");
            field.Act(Action.Training);
            Require(!training.Active && field.Game==game ? null : "Training started in a battle that was not made for it");
            field.Act(Action.Main);
            yield return Loaded();
            Require(field.Game.Rules.Equals(chosen) && training.Lesson==Training.Step.Score &&
                hud.HasPanelControl(Action.Training,Training.Resume) ? null : "The title lost the setup or the lesson to go on with");
            field.Act(Action.Training,Training.First);
            yield return Loaded();
            Require(training.Active && training.Lesson==Training.Step.Look ? null : "The title did not start at the chosen lesson");
            yield return ActFor(Action.Training,Training.Leave);
            yield return CheckOpeningLine();
            field.Act(Action.Main);
            yield return Loaded();
            Choose(setup);
        }

        // The line over a battle without lessons: it goes on with what the player has done, and stays away once both are done.
        static IEnumerator CheckOpeningLine()
        {
            var game=field.Game;
            var tips=field.Prefs.Tips;
            int saved=tips.Selected;
            tips.Choose(1);
            yield return Frames(60);
            Require(field.Training.Opening==Training.Cue.Town && hud.ShowsReach(hud.OpeningTip,ReachSurface.Field) ? null : "The opening line didn't start with the first town");
            var opening=new Training(field);
            var patrol=game.OwnGroups[0];
            bool fire=patrol.UnderFire;
            patrol.UnderFire=true;
            var contact=opening.Opening;
            patrol.UnderFire=fire;
            Require(contact==Training.Cue.None && opening.Opening==Training.Cue.None && tips.Enabled ?
                null : "First contact didn't end just this battle's opening tip");
            yield return Click(Action.Training,Training.Dismiss);
            yield return Frames(60);
            Require(!tips.Enabled && !hud.ShowsReach(hud.OpeningTip,ReachSurface.Field) ? null : "The cross didn't put the opening line away");
            tips.Choose(1);
            var town=game.Towns[0];
            int taken=0;
            foreach (var squad in game.OwnGroups.Where(g=>g.Role==Role.Line).Take(2))
            {
                Require(field.Training.Opening==Training.Cue.Town ? null : "One squad was enough for a town that takes two");
                int street=town.Approach(squad,taken);
                taken|=1<<street;
                Require(game.Move(squad,town.BlockCenter(street)) ? null : squad.Call+" found no way into the town");
                yield return Frames(60);
            }
            Require(field.Training.Opening==Training.Cue.Recruit && !hud.ShowsReach(hud.OpeningTip,ReachSurface.Field) ? null : "The opening line stayed with the first town");
            Save("OpeningRecruit");
            var line=Profile.Orders[(int)Role.Line];
            game.AdvanceUntil(120*Production.TicksPerSecond,()=>hud.RecruitQuote(line).result.Success);
            field.Act(Action.Buy,line.OrderId);
            Require(game.Own.Queue.Count>0 ? null : "The squad was not ordered: "+field.Message);
            yield return Frames(60);
            Require(!tips.Enabled && field.Training.Opening==Training.Cue.None ? null : "The opening line outlived the first reinforcement");
            tips.Choose(saved);
        }

        // training. A new player who knows only the card: read it, go to its corners, click there. Every lesson has to
        // end that way in each battle of -training-cases <map>:<army>[:<width>x<height>],… with one picture for each
        // request. The second of the two it plays by itself has the smallest window that still shows the whole HUD.
        // A lesson that can't be finished is skipped, so one run names all of them.
        static IEnumerator PlayTraining()
        {
            const int second=Production.TicksPerSecond,patience=300;
            const float wordsPerMinute=238;
            // The battle takes one step with each frame, four while the card lets time run.
            Time.captureFramerate=second;
            var training=field.Training;
            var view=target;
            var faults=new List<string>();
            IEnumerator Photo(string name)
            {
                lens.enabled=true;
                yield return Frames(4);
                pendingStill=()=>Save(name,view,true);
                yield return null;
                lens.enabled=false;
            }
            foreach (var battle in (Value("-training-cases") ?? "Foundry:Union,RedSalt:FreeTowns:1088x629").Split(','))
            {
                var words=battle.Split(':');
                var (map,army,shot)=(words[0],words[1],"Training"+string.Concat(words));
                if (words.Length>2)
                {
                    var size=words[2].Split('x');
                    view=CaptureBuffer(int.Parse(size[0]),int.Parse(size[1]));
                    CaptureTarget(view);
                    yield return Frames(5);
                }
                // Open ground beside the panels, at every size.
                var rest=new Vector2(view.width*.86f,view.height*.45f);
                field.Act(Action.Setup);
                field.Act(Action.District,(int)Enum.Parse<District>(map));
                field.Act(Action.ChooseFaction,(int)Enum.Parse<Faction>(army));
                field.Act(Action.Back);
                while (field.CampWaits) yield return null;
                yield return null;
                yield return Click(Action.Training,training.Completed==training.Count ? Training.Replay : Training.Resume);
                while (field.Menu==Panel.Loading || hud.Veiled) yield return null;
                var game=field.Game;
                Require(training.Active && training.Lesson==Training.Step.Look && game.Own.Faction.ToString()==army &&
                    game.Map.Layout.Id.ToString()==map ? null : "No guided battle for "+battle);
                lens.enabled=false;
                var seen=new HashSet<string>();
                var times=new List<string>();
                var lesson=training.Lesson;
                int began=game.Ticks,tries=0;
                string asked=null;
                IEnumerator ShowMe()
                {
                    yield return Click(Action.Training,Training.Show);
                    while (rig.Gliding) yield return null;
                    Point(rest);
                    yield return Photo($"{shot}_{seen.Count:D2}{lesson}Shown");
                }
                while (training.Active)
                {
                    yield return Laid();
                    if (training.Lesson!=lesson)
                    {
                        times.Add($"{lesson} {(game.Ticks-began)/second}");
                        (lesson,began)=(training.Lesson,game.Ticks);
                        // No lesson may count on what is selected since the one before.
                        if (lesson>Training.Step.Move) field.Selection.Clear();
                    }
                    if (hud.LessonTask is not string line) continue;
                    string fault=game.Winner!=0 ? "lost the battle" : game.Ticks-began>patience*second ? "never ended" :
                        tries>3 ? "asks for clicks that change nothing" : hud.LessonCovered ? "shares its place with a panel" : null;
                    if (fault!=null)
                    {
                        string named=$"{battle} {lesson} {fault}: {line}";
                        if (!faults.Contains(named))
                        {
                            faults.Add(named);
                            Debug.Log("TRAINING "+named);
                            yield return Photo($"{shot}_Stuck{lesson}");
                        }
                        if (game.Winner!=0) break;
                        if (lesson<Training.Step.Done) training.Pass();
                        continue;
                    }
                    // The same line with another number in it asks for the same thing.
                    string request=System.Text.RegularExpressions.Regex.Replace(line,"[0-9]+","#");
                    if (request!=asked)
                    {
                        (asked,tries)=(request,0);
                        Debug.Log($"TRAINING {battle} {game.Seconds,4:F0} s {lesson}: {line}");
                        if (seen.Add(request)) yield return Photo($"{shot}_{seen.Count:D2}{lesson}");
                        yield return Frames(line.Split(' ').Length*60*second/wordsPerMinute);
                        continue;
                    }
                    if (lesson==Training.Step.Look && line.StartsWith("Move"))
                    {
                        if (training.Panned) { yield return PointFor(rest,-1); Point(rest); continue; }
                        SendKeys(Key.D);
                        yield return Frames(second/2);
                        SendKeys();
                    }
                    else if (line.StartsWith("Click") || line.StartsWith("Open") || line.StartsWith("Close") || line.StartsWith("Right-click") ||
                        line.StartsWith("Point"))
                    {
                        if (hud.LessonMark is not (_,Vector2 mark))
                        {
                            Require(hud.LessonPlace!=null ? null : $"{battle} {lesson} marks nothing and shows nothing: {line}");
                            yield return ShowMe();
                            continue;
                        }
                        ++tries;
                        // What opens under the pointer stays open only while it rests there.
                        if (line.StartsWith("Point"))
                        {
                            yield return PointFor(mark,frames:second/2);
                            continue;
                        }
                        if (line.StartsWith("Right-click"))
                        {
                            yield return PointFor(mark,frames:2);
                            yield return PointFor(mark,right:true);
                            Point(mark);
                        }
                        else yield return Click(mark);
                        yield return Frames(second/2);
                        Point(rest);
                    }
                    else if (hud.HasPanelControl(Action.Training,Training.Show)) yield return ShowMe();
                    else if (hud.HasPanelControl(Action.Training,Training.Hurry))
                    {
                        yield return Click(Action.Training,Training.Hurry);
                        Point(rest);
                    }
                }
                if (training.Lesson!=Training.Step.Done || field.MatchSpeed!=1 || game.Towns[0].Owner!=game.Viewer)
                    faults.Add(battle+" ended without the lessons, at another speed or without its town");
                Debug.Log($"TRAINING {battle} over in {game.Seconds:F0} s: {string.Join(", ",times)}");
                lens.enabled=true;
                if (view!=target)
                {
                    EndCapture(view);
                    view=target;
                }
                field.Act(Action.Main);
                while (field.Menu==Panel.Loading) yield return null;
            }
            Require(faults.Count==0 ? null : string.Join("; ",faults));
        }

        // Ten units of the company walking, two enemy groups ahead of them.
        // Measures how steadily unit labels and counters follow their units
        // with the camera still and while the wheel zooms out, records the
        // zoom-out, saves the three zooms and picks units by their counters.
        static IEnumerator PlaySession()
        {
            keyboard.MakeCurrent();
            mouse.MakeCurrent();
            var point=new Vector2(520,400);
            yield return PointFor(point,frames:10);
            SendKeys(Key.D);
            yield return Frames(12);
            var start=rig.Focus;
            yield return HoldKeys(1,Key.D,Key.Home);
            SendKeys(Key.D);
            yield return Frames(22);
            Require(Vector2.Dot(rig.Focus-start,rig.Right)>4?null:"Recenter disabled a held pan key");
            yield return HoldKeys(1);
            for(int i=0;i<7;i++) { yield return PointFor(point,-1); }
            SendKeys(Key.W);
            yield return Frames(12);
            yield return HoldKeys(1);
            var before=rig.Focus;
            var span=rig.Span;
            yield return Frames(90);
            Require((before-rig.Focus).magnitude<.01f && Mathf.Abs(span-rig.Span)<.01f ? null : "Zoom tail moved the camera after pan stopped");
            Debug.Log($"SESSION: held pan survived Home, post-release drift {(before-rig.Focus).magnitude:F4} m");
            field.Selection.Clear();
            yield return HoldKeys(8,Key.LeftMeta,Key.Tab,Key.D);
            Require(field.Selection.Count==0 && rig.Focus==before ? null : "Cmd+Tab leaked into selection or camera");
            FieldGame.FocusOverride=false;
            int pausedTick=game.Ticks;
            yield return HoldKeys(12);
            Require(game.Ticks==pausedTick && rig.Focus==before ? null : "Unfocused game advanced");
            FieldGame.FocusOverride=null;
            yield return Frames(4);
            Require(field.Selection.Count==0 && rig.Focus==before ? null : "Tab release replayed on return");
            yield return HoldKeys(10,Key.Tab);
            Require(field.Selection.Count==0 ? null : "Tab committed before release");
            yield return HoldKeys(3);
            Require(field.Selection.Count==game.Groups.Count && game.Groups.All(field.Selection.Contains)
                ? null : "Plain Tab no longer selects all");
            field.Selection.Clear();
            yield return HoldKeys(2,Key.A);
            yield return HoldKeys(1);
            Require((rig.Focus-before).magnitude>.01f ? null : "Fresh direction ignored after switch");
            Debug.Log("SESSION: Cmd+Tab isolated, unfocused simulation stopped, Tab release and fresh steering passed");
            yield return PressKey(Key.Home);
            yield return Frames(60);
            FirstDeliveries();
            yield return PressKey(Key.Z);
            yield return PressKey(Key.Digit3);
            Require(field.Mode==Tool.Build && field.Construction==Works.Bunkhouse?null:"Z 3 failed");
            var site=game.FindSite(game.Company,Works.Bunkhouse,game.Own.Depot.Position,field.BuildYaw,16);
            Require(site.HasValue?null:"No place for bunkhouse");
            yield return CenterFor(site.Value,1);
            var at=(Vector2)lens.WorldToScreenPoint(site.Value.World(game.Map.Natural(site.Value)));
            yield return Click(at);
            Require(game.WorksInProgress.Count>0?null:"Click missed the bunkhouse: "+field.Message);
            game.AdvanceUntil(2400,()=>game.Producer(Works.Bunkhouse)!=null);
            Require(game.Producer(Works.Bunkhouse)!=null?null:"Bunkhouse did not finish");
            var vehicles=new[]{Role.Tank,Role.IFV,game.Company.LightTransport};
            int armor=vehicles.Sum(game.Company.UnitCost);
            game.AdvanceUntil(9000,()=>game.Supplies>=armor || game.Winner!=0);
            Require(game.Supplies>=armor?null:"Delivery schedule blocked before recruitment");
            yield return PressKey(Key.B);
            Require(hud.Tab==2?null:"Infantry tab");
            Save("SessionInfantry");
            yield return PressKey(Key.B);
            Require(hud.Tab==3?null:"Ground tab");
            Save("SessionArmor");
            float vehicleBudget=game.Company.Supplies;
            int firstVehicle=game.Groups.Count;
            foreach (var key in new[]{Key.Digit1,Key.Digit2,Key.Digit3})
                yield return PressKey(key);
            Require(game.Company.Queue.Count==3 && game.Company.Supplies==vehicleBudget-armor
                ? null : "Ground queue or vehicle cost incorrect: "+field.Message);
            Save("SessionOrders");
            yield return PressKey(Key.B);
            Require(hud.OpenPanel==Action.Support && hud.Keys && hud.HasPanelControl(Action.AirView,0)
                ? null : "Recruit shortcut missed Support");
            yield return PressKey(Key.B);
            Require(hud.OpenPanel==Action.Ground && !hud.Keys ? null : "Recruit cycle did not close Support");
            game.AdvanceUntil(2800,()=>game.Company.Queue.Count==0);
            yield return Frames(25);
            Require(game.Groups.Skip(firstVehicle).Select(g=>g.Role).SequenceEqual(vehicles)
                ? null : "Production did not muster all vehicles");
            for (int id=firstVehicle;id<firstVehicle+vehicles.Length;id++)
            {
                yield return PressKey(Key.Digit1+id);
                yield return PressKey(Key.J);
                yield return Frames(50);
                yield return PointFor(new Vector2(560,450),5);
                yield return SaveAfter(40,"Session"+game.Groups[id].Role);
            }
            Debug.Log("SESSION: constructed bunkhouse, paid for and selected all three ground vehicles");
        }
    }
}
#endif
