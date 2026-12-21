using UnityEngine;
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using System.Runtime.InteropServices;
using Key=UnityEngine.InputSystem.Key;
using Profiler=UnityEngine.Profiling.Profiler;
using Unity.Profiling;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal int CheckSill(Section squad,Structure tower)
        {
            int sampled=0;
            foreach (var p in squad.People)
            {
                var f=groups[squad.Id][p.Slot];
                int i=f.LastPost;
                if (f.LastRoom!=tower.Id || !tower.HasSill(i) || !f.Shown || !p.AtPost ||
                    !f.WindowBlend || f.TuckWeight<.999f || !InfantryMuzzle(f,out var tip)) continue;
                float height=tip.y-tower.Foundation-tower.Floor-tower.Storey(i);
                if (height>=.86f) continue;
                float through=Vector2.Dot(tip.Ground()-tower.Port(i),tower.Facing(i));
                if (through>0) throw new InvalidOperationException($"Low rifle crossed post {i} by {through:F3} m at {height:F3} m");
                ++sampled;
            }
            return sampled;
        }

        internal bool SurveySettled => sight.Settled;

        // A staged truck can be filmed before its first display pass.
        internal Vector2 FilmPosition(Person person)
        {
            int id=person.Team.Id;
            if (person.Team.Side!=game.Viewer || (uint)id>=(uint)groups.Count) return person.Position;
            var group=game.OwnGroups[id];
            return group.ReportedAt>=0 ? Member(group,person.Slot).Ground() : person.Position;
        }

        internal Vector2 FilmPosition(SupplyRun run) =>
            freight.TryGetValue(run,out var truck) && truck.Placed ? truck.Marker.Ground() : run.Position;

        internal Vector2 FilmCenter(Group group)
        {
            int count=group.Reports.Length;
            var sum=Vector2.zero;
            for (int i=0;i<count;i++) sum+=Member(group,i).Ground();
            return sum/count;
        }

        internal Mesh[] CheckRematchGround(Mesh[] previous)
        {
            land.CheckGround();
            var current=land.GroundMeshesForCheck();
            if (previous==null) return current;
            int reused=0;
            foreach (var mesh in current.Intersect(previous))
            {
                if (mesh.isReadable) throw new InvalidOperationException("Carried an excavated tile into a rematch");
                ++reused;
            }
            if (reused==0) throw new InvalidOperationException("Rebuilt the entire survey on a rematch");
            Debug.Log($"SURVEY reused {reused} of {current.Length} ground meshes");
            return current;
        }

        internal void VerifySurvey(bool on)
        {
            if (!on)
            {
                if (sight.Verified==0) throw new InvalidOperationException("No stationary observations exercised");
                Debug.Log($"Checked {sight.Verified} cached observations against fresh sight lines");
            }
            sight.VerifyRays(on);
        }

        // Read the submitted material override, including a wreck whose
        // suspension and debris have already stopped animating.
        internal float HullTintForCheck(int key)
        {
            var f=sightings[key];
            int hull=Array.IndexOf(f.Panels,WearPart.Hull);
            var block=new MaterialPropertyBlock();
            f.Renderers[hull].GetPropertyBlock(block);
            return block.GetVector(WearColor).x;
        }

        internal void ReplayEntry(Structure house,Motion crossing)
        {
            var door=buildings[house.Id].Entry;
            door.Pass(crossing);
            door.Move(doorTime,.4f);
        }
        internal bool MarkForCheck(Shot shot,float size) => effects.WallMark(this,shot,size,out _,out _);
        internal int VisibleWallSectors(int id) => effects.VisibleWallSectors(id);
        internal bool HasPressureFront(int tick) => effects.HasPressureFront(tick);
        internal int ActiveWaves => effects.ActiveWaves;
        internal bool HasGroundMark(Vector2 at) => effects.HasGroundMark(at);
        internal bool ShowsRescue(Person patient,Person helper)
        {
            var body=groups[patient.Team.Id][patient.Slot];
            var carrier=groups[helper.Team.Id][helper.Slot];
            return body.Shown && !body.CarryHidden && assistance.Contains((body,carrier)) &&
                (carrier.ClipName=="Drag" || carrier.ClipName=="Carry" && body.Transfer==1);
        }
    }

    public sealed partial class FieldEffects
    {
        internal int ActiveWaves => waves.Count;
        internal bool HasPressureFront(int tick) => waves.Exists(w=>w.Born==tick);
        internal bool HasGroundMark(Vector2 at)
        {
            for (int i=0;i<ScarCount;i++)
                if (wallStamps[i].Owner==0 && scarTint[4*i].a!=0 && scarAt[4*i].Ground()==at) return true;
            return false;
        }

        internal int VisibleWallSectors(int id)
        {
            int count=0;
            for (int i=0;i<ScarCount;i++)
                if (wallStamps[i].Owner==id+1 && scarTint[4*i].a!=0) ++count;
            return count;
        }
    }

    enum ReachSurface { Card, Legend, Field, Map, Tooltip }

    public sealed partial class FieldHud
    {
        internal void ReadBattleReports()
        {
            ReadProduction();
            ReadNetwork();
        }

        internal int UnitShortcuts => hits.Count(hit=>hit.action==Action.Group && quickRoster.Contains(hit.rect.center));
        internal int ChartQuads => vertexCount/4;
        internal string ChartHint => hint;
        internal Vector2 InsetSize => mapInset.size*Scale;
        internal Vector2 ChartPixel(Vector2 world)
        {
            var center=ControlCenter(Action.Map);
            var middle=ToMap(center);
            return center+(world-middle)*16/(ToMap(center+Vector2.one*16)-middle);
        }
        internal bool HasContactMark(int key) => hits.Any(hit=>hit.action==Action.AirContact && hit.id==key);
        internal bool CounterGround(Vector2 screen) => OnField(ToHud(screen));
        internal bool ReportProtected(Vector2 world) => !Clear(new Rect(SupportScreen(world,false),Vector2.one));
        internal Vector2 StationCenter => new Vector2(stationPanel.center.x,h-stationPanel.center.y)*Scale;

        internal bool ShowsPauseHighlights(Action pointed)
        {
            bool Face(Action action,Color32 tint)
            {
                var box=hits.First(hit=>hit.action==action).rect;
                var a=new Vector3(box.x*Scale,-box.y*Scale);
                var b=new Vector3(box.xMax*Scale,-box.yMax*Scale);
                for (int i=0;i<vertexCount;i+=4)
                    if (positions[i]==a && positions[i+2]==b && tints[i].Equals(tint)) return true;
                return false;
            }
            return Face(Action.Back,amber) && Face(pointed,raised);
        }

        internal void CheckCounterSeparation()
        {
            for (int a=0;a<shownCount;a++)
            for (int b=a+1;b<shownCount;b++)
            {
                int i=shown[a],j=shown[b];
                if (parent[i]==parent[j]) continue;
                ref var p=ref tracks[i];
                ref var q=ref tracks[j];
                if (clusterGrace>0 && p.Previous>=0 && p.Previous==q.Previous)
                    throw new InvalidOperationException($"Zoom split counters {i} and {j} during pullback");
                var gap=(p.Anchor+p.Target)-(q.Anchor+q.Target);
                if (Mathf.Abs(gap.x)<counterHitSize.x && Mathf.Abs(gap.y)<CounterHeight)
                    throw new InvalidOperationException($"Counter grids overlap at {i} and {j}");
            }
        }

        internal void CheckLabelClearance()
        {
            var drawn=reserved.ToArray();
            foreach (int y in new[]{78,238})
            {
                ClearReservations();
                for (int i=0;i<26;i++)
                {
                    var box=new Rect(i*80-2,y,12,12);
                    reserved.Add(box);
                    if (Clear(new Rect(box.x+11,y+11,12,12)) || !Clear(new Rect(box.xMax,y,12,12)))
                        throw new InvalidOperationException("Label collision changed across a cell boundary");
                }
            }
            if (!Clear(new Rect(78,78,12,12))) throw new InvalidOperationException("Stale reservation after switching maps");
            ClearReservations();
            reserved.AddRange(drawn);
        }

        Color32[] captureTints;
        internal Camera CaptureOverlay => isActiveAndEnabled && canvas && canvas.isActiveAndEnabled &&
            !canvasRenderer.cull && sheetMesh && sheetMesh.vertexCount>0 ? canvas.worldCamera : null;

        internal void DrawCapture(RenderTexture still)
        {
            var texture=printMaterial.mainTexture;
            bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear && !canvas.vertexColorAlwaysGammaSpace;
            GL.PushMatrix();
            try
            {
                GL.LoadPixelMatrix(0,still.width,-still.height,0);
                // CanvasRenderer normally supplies both the atlas and linear vertex tints.
                if (linear)
                {
                    captureTints??=new Color32[MaxVertices];
                    for (int i=0;i<vertexCount;i++) captureTints[i]=((Color)tints[i]).linear;
                    sheetMesh.SetColors(captureTints,0,vertexCount);
                }
                printMaterial.mainTexture=sheet;
                if (!printMaterial.SetPass(0)) throw new InvalidOperationException("Cannot draw the HUD print sheet");
                Graphics.DrawMeshNow(sheetMesh,Matrix4x4.identity);
            }
            finally
            {
                GL.PopMatrix();
                printMaterial.mainTexture=texture;
                if (linear) sheetMesh.SetColors(tints,0,vertexCount);
            }
        }

        // The HUD is one mesh. Match the glyphs it actually submitted, using
        // Text to lay out the reference in the unused tail of the same buffers.
        internal bool ShowsReach(string text,ReachSurface surface)
        {
            if (surface==ReachSurface.Tooltip) return hint?.Contains(text)==true;
            int drawn=vertexCount,letters=glyphs;
            Text(text,0,0,16,white,Type.Heavy);
            int length=vertexCount-drawn;
            vertexCount=drawn;
            glyphs=letters;
            if (length==0 || drawn+length>=MaxVertices) return false;
            var area=surface switch
            {
                ReachSurface.Card => card,
                ReachSurface.Legend => new Rect(w-Side,DrawerTop,Side,h-DrawerTop),
                ReachSurface.Map => chart,
                _ => new Rect(0,0,w-Side,h)
            };
            var expected=coordinates.AsSpan(drawn,length);
            for (int i=0;i+length<=drawn;i+=4)
            {
                if (coordinates[i]!=expected[0] || !coordinates.AsSpan(i,length).SequenceEqual(expected)) continue;
                var a=positions[i]/Scale;
                var b=positions[i+length-2]/Scale;
                var label=Rect.MinMaxRect(a.x,-a.y,b.x,-b.y);
                if (surface==ReachSurface.Field && (label.Overlaps(card) || label.Overlaps(ticker) ||
                    label.Overlaps(roster) || label.Overlaps(fieldControls) || label.Overlaps(alertRail) ||
                    label.Overlaps(chart))) continue;
                if (area.Contains(label.min) && area.Contains(label.max)) return true;
            }
            return false;
        }
    }

    // Build checks run only when launched with an explicit flag: -batchmode
    // -siltline-smoke for headless captures, -siltline-bench for a timed window.
    // A normal play session never starts either of them.
    [DefaultExecutionOrder(100)]
    public sealed partial class PlayerCheck : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (!SavedOptions.Check) return;
            AudioListener.volume=0;
            Debug.Log("Test audio output muted");
            if (Flag("-check-flow") || Flag("-check-towns")) return;
            if (!(Application.isBatchMode && Flag("-siltline-smoke")) && !Flag("-siltline-bench") && !Flag("-siltline-hitch")) return;
            var probe = new GameObject("Player check");
            DontDestroyOnLoad(probe);
            probe.AddComponent<PlayerCheck>();
            BeginTrace();
        }

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;
        void OnLog(string text,string stack,LogType type)
        {
            if (type==LogType.Error || type==LogType.Exception || type==LogType.Assert) Application.Quit(1);
        }

        static string current;
        static bool matched;
        float? startingPhase;
        // Live replays run alongside FieldGame.Update, which restores last
        // frame's joints. Wait for animation and FieldPosePass.LateUpdate
        // before photographing them. These checks run in a standalone player.
        static readonly WaitForEndOfFrame posed=new();
        // Batch cameras need an explicit render after FieldPosePass but before one-frame draws expire.
        static DetailFilm pendingFilm;
        static System.Action pendingStill;
        void LateUpdate()
        {
            var film=pendingFilm;
            pendingFilm=null;
            film?.Write();
            pendingStill?.Invoke();
            pendingStill=null;
        }

        static bool Flag(string name)
        {
            if (current==null || !name.StartsWith("-check-",StringComparison.Ordinal))
                return Array.IndexOf(Environment.GetCommandLineArgs(),name)>=0;
            if (name!=current) return false;
            matched=true;
            return true;
        }

        IEnumerator Start()
        {
            var batch=Application.isBatchMode ? Value("-siltline-scenarios") : null;
            if (batch==null)
            {
                yield return RunScenario();
                yield break;
            }

            // Only this probe survives the reload. Keep the engine and imported
            // assets warm, but give each fixture its own camera, HUD and game.
            var scene=SceneManager.GetActiveScene().buildIndex;
            foreach (var name in batch.Split(','))
            {
                Debug.Log("Siltline scenario begin "+name);
                if (current!=null)
                {
                    var mouse=UnityEngine.InputSystem.Mouse.current;
                    var keys=UnityEngine.InputSystem.Keyboard.current;
                    if (mouse!=null) UnityEngine.InputSystem.InputSystem.ResetDevice(mouse,true);
                    if (keys!=null) UnityEngine.InputSystem.InputSystem.ResetDevice(keys,true);
                    yield return SceneManager.LoadSceneAsync(scene,LoadSceneMode.Single);
                    FieldGame.Boot();
                }
                current="-check-"+name;
                matched=name=="smoke";
                yield return RunScenario();
                if (!matched) throw new InvalidOperationException("Unknown field scenario "+name);
                Debug.Log("Siltline scenario passed "+name);
            }
            Application.Quit();
        }

        // Check both directions at an off-centre pixel. A lens offset can move
        // the picture and the picked ground without touching Focus or Span.
        internal static System.Action<string> SteadyField(FieldGame field)
        {
            var rig=field.Rig;
            var lens=rig.Lens;
            Vector2 cursor=lens.ViewportToScreenPoint(new Vector3(.37f,.54f));
            var ground=rig.Intersect(cursor);
            var mark=ground.World(field.Game.Map.Elevation(ground));
            var pixel=lens.WorldToScreenPoint(mark);
            var pose=(rig.Focus,rig.Bearing,rig.Pivot,rig.Span);
            return window => {
                var drift=Vector2.Distance(pixel,lens.WorldToScreenPoint(mark));
                var miss=Vector2.Distance(ground,rig.Intersect(cursor));
                Require(pose==(rig.Focus,rig.Bearing,rig.Pivot,rig.Span) && drift<1 && miss<rig.Span/lens.pixelHeight ?
                    null : $"{window} moved the field {drift:F4}px and cursor target {miss:F4}m");
            };
        }

        static void CheckOpening(FieldGame field)
        {
            var game=field.Game;
            var heading=field.Rig.Lens.transform.forward.Ground().normalized;
            var enemy=(game.Rival.Sites[0].Position-game.Company.Sites[0].Position).normalized;
            Require(Vector2.Dot(heading,enemy)>.99999f ? null :
                $"{game.Map.Layout.Name} opening camera faces {heading}, expected {enemy}");
            game.CheckOpeningRoster();
        }

        IEnumerator RunScenario()
        {
            Application.runInBackground=true;
            Time.captureFramerate=60;
            yield return null;
            var field=FindAnyObjectByType<FieldGame>();
            bool checkUpdates=Flag("-check-updates");
            if (checkUpdates) FieldGame.FocusOverride=false;
            while (field.Menu==Panel.Loading) yield return null;
            bool foundry=Flag("-check-foundry");
            IEnumerator DistrictDrive(FieldHud hud,Camera lens,RenderTexture target)
            {
                var selection=foundry ? District.Foundry : District.RedSalt;
                string name=selection.ToString();
                field.Act(Action.Setup);
                yield return null;
                var pick=hud.ControlCenter(Action.District,(int)selection);
                var hit=hud.Hit(pick,out _);
                Require(hit==(Action.District,(int)selection) ? null : "District selector blocked");
                field.Act(hit.action,hit.value);
                field.Act(Action.ChangeMode,(int)BattleMode.TownControl);
                yield return null;
                Save(lens,target,name+"Setup");
                var small=CaptureBuffer(844,390);
                CaptureTarget(lens,small);
                for (int i=0;i<4;i++) yield return null;
                var deploy=hud.ControlCenter(Action.Deploy);
                Require(hud.Hit(deploy,out bool label).action==Action.Deploy && !label ? null : "Compact deployment blocked");
                Save(lens,small,name+"Compact");
                CaptureTarget(lens,target);
                field.Act(Action.Deploy);
                while (field.Menu==Panel.Loading) yield return null;
                for (int i=0;i<12;i++) yield return null;
                var loaded=field.Game.Map.Layout;
                int capacity=field.Game.Slots;
                Require(loaded.Id==selection && field.Game.Towns.Count==5 && capacity-field.Game.OpeningCount==8
                    ? null : $"{loaded.Id}, {field.Game.Towns.Count} towns, {field.Game.OpeningCount}/{capacity} units at deployment");
                CheckOpening(field);
                Save(lens,target,name+"Opening");
                field.Rig.Overview();
                for (int i=0;i<110;i++) yield return null;
                Save(lens,target,name+"Overview");
                field.Rig.Center(field.Game.Towns[2].Center,true);
                for (int i=0;i<12;i++) yield return null;
                Save(lens,target,name+"Centre");
                var gate=field.Game.Towns[4].Center;
                field.Rig.Center(gate,true);
                for (int i=0;i<12;i++) yield return null;
                Require((field.Rig.Focus-gate).sqrMagnitude<1 ? null : "Final district outside camera bounds");
                Save(lens,target,foundry ? "FoundryHeights" : "RedSaltEastGate");
                field.Act(Action.Menu);
                field.Act(Action.Restart);
                field.Act(Action.Confirm);
                while (field.Menu==Panel.Loading) yield return null;
                CaptureTarget(lens,small);
                for (int i=0;i<4;i++) yield return null;
                CheckOpening(field);
                Save(lens,small,name+"Restart");
                CaptureTarget(lens,target);
                small.Release();
                Destroy(small);
                Require(field.Game.Map.Layout.Id==loaded.Id && field.Game.Slots==capacity ? null : "Restart changed district or capacity");
                if (foundry)
                {
                    yield return FoundryStreets(field,lens,target);
                    yield return FoundryAftermath(field,lens,target);
                    yield return CraterCrossing(field,lens,target);
                    var deck=field.Game.Bridges.First(b=>b.Open && !b.Temporary);
                    var pair=field.Game.StageCheck(field.Game.Viewer,Role.Sniper,deck.Center);
                    if (field.Minimal) yield return PressKey(UnityEngine.InputSystem.Key.F2);
                    field.Act(Action.Group,pair.Id);
                    field.Rig.Frame(deck.Center,18);
                    yield return SettleSurvey(field);
                    Require(!field.Minimal && field.First?.Id==pair.Id && deck.Contains(pair.Position,deck.HalfWidth)
                        ? null : "No selected team on the bridge deck");
                    pendingStill=()=>Save(lens,target,"BridgeSelection");
                    yield return posed;
                    Passed("Headless check passed: Foundry setup, restart, demolition, structural fire, bridge and crater crossings");
                    Application.Quit();
                    yield break;
                }
                using var market=DetailFilm.Open(lens,target,"SaltMarket");
                if (market!=null)
                {
                    yield return CleanView(field);
                    if (field.Paused) field.Act(Action.Pause);
                    var battle=field.Game;
                    var crossing=battle.Towns[2].Center;
                    var bazaar=crossing+new Vector2(-20,9);
                    field.Rig.Frame(bazaar,18);
                    // The freight road passes the hall. Infantry approach through the south gate.
                    var truck=battle.StageCheck(1,Role.Hauler,crossing+new Vector2(-22,-1));
                    var foot=battle.StageCheck(1,Role.Line,crossing+new Vector2(2,-11));
                    int staged=battle.Ticks;
                    for (int i=0;i<60 && battle.Ticks==staged;i++) yield return null;
                    Require(battle.Ticks>staged ? null : "Salt Market clock did not start");
                    var start=truck.Position;
                    Require(battle.Move(battle.Groups[truck.Id],crossing+new Vector2(24,1)) ? null : "Freight road blocked");
                    // Start the tracking shot on actual movement, after the driver's radio delay.
                    for (int i=0;i<360 && truck.Position.x<start.x+.5f;i++) yield return null;
                    Require(truck.Position.x>=start.x+.5f ? null : $"Market truck never departed {start}");
                    // The driver's first report can arrive after the opening survey.
                    field.Act(Action.Pause);
                    yield return SettleSurvey(field);
                    field.Act(Action.Pause);
                    Require(battle.Move(battle.Groups[foot.Id],crossing+new Vector2(-3,17),true) ? null : "South gate blocked");
                    Time.captureFramerate=30;
                    market.StartSound();
                    for (int i=0;i<360;i++)
                    {
                        float t=Mathf.SmoothStep(0,1,i/239f);
                        var road=Vector2.Lerp(bazaar,crossing+Vector2.right*5,t)-field.Rig.North*(.75f+10*t*(1-t));
                        // Pull out from the crossing to show all four market quarters.
                        float pull=Mathf.SmoothStep(0,1,(i-210)/134f);
                        field.Rig.Frame(Vector2.Lerp(road,crossing,pull),(18+7*t)*Mathf.Pow(5.6f,pull));
                        yield return null;
                        yield return market.Record(true);
                        if (i==0) market.Still("SaltMarketHall");
                        if (i==120) market.Still("SaltMarketCrossing");
                        if (i==359) market.Still("SaltMarketDistrict");
                        if (i==239) Require(truck.Position.x>crossing.x && foot.Position.y>crossing.y ?
                            null : $"Market traffic stalled at {truck.Position} and {foot.Position}");
                    }
                    Time.captureFramerate=60;
                }
                Passed("Headless check passed: Red Salt setup and restart");
                Application.Quit();
            }
            if (Flag("-check-menus") || foundry || Flag("-check-redsalt") || Flag("-check-lan") || checkUpdates)
            {
                Require(field.Menu==Panel.Main && field.Game.Ticks==0 ? null : "Expected a frozen main menu");
                field.Act(Action.Setup);
                field.Act(Action.Back);
                Require(field.Menu==Panel.Main ? null : "Setup did not return to the main menu");
            }
            else Require(field.Menu==Panel.Field ? null : "Scenario blocked by menu");
            // Measure each part of the mix with the others turned down.
            var number=System.Globalization.CultureInfo.InvariantCulture;
            if (float.TryParse(Value("-combat-volume"),System.Globalization.NumberStyles.Float,number,out float combat)) FieldAudio.CombatVolume=combat;
            if (float.TryParse(Value("-effects-volume"),System.Globalization.NumberStyles.Float,number,out float effects)) FieldAudio.EffectsVolume=effects;
            if (float.TryParse(Value("-voice-volume"),System.Globalization.NumberStyles.Float,number,out float voice)) SquadVoices.Volume=voice;
            SquadVoices.Chatter=Value("-radio-chatter") switch
            {
                "full" => Chatter.Full,
                "reduced" => Chatter.Reduced,
                "urgent" => Chatter.Urgent,
                _ => SquadVoices.Chatter
            };
            if (Flag("-siltline-bench"))
            {
                // Real window and swap chain, so the GPU and render thread count.
                InstallStamps();
                for (int i=0;i<25;i++) yield return null;
                yield return Bench(field);
                Debug.Log("Bench complete");
                Application.Quit();
                yield break;
            }
            if (Flag("-siltline-hitch"))
            {
                yield return Hitches(field);
                Application.Quit();
                yield break;
            }
            bool redSaltLoad=Flag("-check-load-redsalt");
            if (redSaltLoad)
            {
                field.Restart(field.Setup);
                Require(field.Game.Map.Layout.Id==District.RedSalt ? null : "Load scenario did not deploy on Red Salt");
            }
            var hud=FindAnyObjectByType<FieldHud>();
            var lens=field.Rig.Lens;
            var target=Flag("-cinematic") ? CaptureBuffer(1920,1080) : CaptureBuffer(1440,900);
            SetupCapture(lens,hud,target);
            // A reload can resume on either side of Update. Start at the same
            // simulation instant as a fresh process, including sub-tick motion.
            if (current!=null && startingPhase.HasValue)
            {
                while (field.Phase<startingPhase.Value) yield return null;
                Require(Mathf.Approximately(field.Phase,startingPhase.Value) ? null :
                    $"Scene started out of step: {field.Phase} vs {startingPhase.Value}");
            }
            else
            {
                for (int i=0;i<25;i++) yield return null;
                startingPhase=field.Phase;
            }

            // Forward each yield so Unity sees the same frames and exceptions unwind the runner.
            if (checkUpdates)
            {
                foreach (var step in CheckUpdates()) yield return step;
                Application.Quit();
                yield break;
            }
            if (Flag("-check-free"))
            {
                yield return FreeTownsChecks(field,hud,lens,target);
                Passed("Headless check passed: Free Towns support, convoy, town income and replacements");
                Application.Quit();
                yield break;
            }
            if (Flag("-check-lan"))
            {
                var session=CheckLan(field,hud,lens,target,Flag("-lan-host"));
                while (session.MoveNext())
                {
                    if (field.Lan.Stage!=LanStage.Idle)
                        Require(!field.Training.Available && !field.Training.Active ? null : "Training enabled during LAN");
                    yield return session.Current;
                }
                Passed("Headless check passed: LAN");
                Application.Quit();
                yield break;
            }
            if (foundry || Flag("-check-redsalt"))
            {
                if (Flag("-memory")) yield return Memory(field,lens,target);
                else yield return DistrictDrive(hud,lens,target);
                yield break;
            }
            if (Flag("-check-menus"))
            {
                foreach (var step in CheckMenus()) yield return step;
                Passed("Headless check passed: menus");
                Application.Quit();
                yield break;
            }
            var game=field.Game;
            CheckOpening(field);
            if (game.Count!=game.Groups.Count || game.Personnel!=0 || game.Groups.Any(g=>g.Issued!=0))
                throw new Exception("Incorrect starting force or an unsolicited order");

            bool Dispatched(Group unit) => unit.Issued>0 && !unit.Pending && unit.EnRoute &&
                game.Sections(unit.Side)[unit.Id].Leader.Walking;

            IEnumerator FirstLeg(Group unit,UnityEngine.InputSystem.Mouse mouse,string shot)
            {
                Point(mouse,new Vector2(8,24));
                yield return null;
                Require(Dispatched(unit) && unit.Course.Count>0 && unit.CourseRevision==game.Map.Routes.Revision
                    ? null : $"No moving course for {unit.Call} / {unit.Activity}, ack {unit.Acknowledged}/{unit.Issued}, "+
                        $"points {unit.Course.Count}, revision {unit.CourseRevision}/{game.Map.Routes.Revision}");
                var from=field.View.Anchor(unit).Ground();
                var ahead=Vector2.MoveTowards(from,unit.Course[0],10);
                field.Rig.Frame((from+ahead)*.5f,24);
                for (int i=0;i<4;i++) yield return null;
                bool Visible(Vector2 p) => hud.FieldViewport.Contains(lens.WorldToViewportPoint(p.World(game.Map.Elevation(p))));
                Require(!field.Selection.Contains(unit) && field.Hovered!=unit && from!=ahead &&
                    Visible(unit.Position) && Visible(from) && Visible(ahead)
                    ? null : $"Cannot see the unfocused first leg for {unit.Call}");
                Save(lens,target,shot);
            }

            bool units=Flag("-check-units"), fleet=Flag("-check-fleet");
            bool rivalArt=units && Flag("-rival-units") || fleet && Flag("-rival-fleet");
            Save(lens,target,units && rivalArt ? "LowWaterRival" : "LowWater");
            if (Flag("-check-poses"))
                yield return Poses(field,hud,lens,target);
            else if (Flag("-check-terrain"))
            {
                field.View.CheckGround();
                TerrainPace(game.Map.Layout);
                yield return Poses(field,hud,lens,target,trench:true);
                field.View.CheckGround();
                yield return Casualties(field,hud,lens,target,hillside:true);
            }
            else if (Flag("-check-casualties"))
                yield return Casualties(field,hud,lens,target);
            else if (units || fleet)
                yield return ModelChecks(field,hud,lens,target,fleet,rivalArt);
            else if (Flag("-check-session"))
                yield return PlaySession(field,hud,lens,target);
            else if (Flag("-check-fortification"))
                foreach (var step in CheckFortification()) yield return step;
            else if (Flag("-check-contacts"))
                foreach (var step in CheckContacts()) yield return step;
            else if (Flag("-check-adapt"))
                foreach (var step in CheckAdaptation()) yield return step;
            else if (Flag("-check-dispatch"))
                foreach (var step in CheckDispatch()) yield return step;
            else if (Flag("-check-service"))
                foreach (var step in CheckService()) yield return step;
            else if (Flag("-check-buildings"))
                yield return Buildings(field,lens,target);
            else if (Flag("-check-houses"))
                yield return Houses(field,lens,target);
            else if (Flag("-check-base"))
                yield return Base(field,hud,lens,target);
            else if (Flag("-check-placement"))
                yield return Placing(field,lens,target);
            else if (Flag("-check-wreck"))
                yield return WitnessedWreck(field,lens,target);
            else if (Flag("-check-fire"))
                yield return Firefight(field,lens,target);
            else if (Flag("-check-enemy"))
                yield return Enemy(field,lens,target);
            else if (Flag("-check-flank"))
                yield return Flank(field,lens,target);
            else if (Flag("-check-rival"))
                yield return Value("-observe-match") is string mode ? ObserveMatch(field,lens,target,mode) : Rival(field);
            else if (Flag("-check-convoy"))
            {
                if (Flag("-wreck-lane")) yield return Detour(field,lens,target);
                else
                {
                    yield return Departure(field,lens,target);
                    yield return Convoy(field,lens,target);
                }
            }
            else if (Flag("-check-drone"))
                foreach (var step in CheckDrone()) yield return step;
            else if (Flag("-check-mixed"))
                yield return Mixed(field,lens,target);
            else if (Flag("-check-docks"))
                yield return DockReview(field,lens,target);
            else if (Flag("-check-depot"))
                yield return Depot(field,lens,target);
            else if (Flag("-check-mortar"))
                yield return Mortar(field,hud,lens,target);
            else if (Flag("-check-daylight"))
                yield return Daylight(field,lens,target);
            else if (Flag("-check-radio"))
                yield return RadioExchange(field,lens,target);
            else if (Flag("-check-distant"))
                yield return Distant(field,lens,target);
            else if (Flag("-check-soak"))
                yield return Soak(field,lens,target);
            else if (Flag("-check-destruction"))
                yield return Destruction(field,lens);
            else if (redSaltLoad || Flag("-check-load"))
                yield return Load(field,lens,target);
            else if (Flag("-check-closeup"))
                yield return CloseUp(field,lens,target);
            else if (Flag("-check-motion"))
                yield return Crossing(field,target);
            else if (Flag("-check-trench"))
                yield return TrenchWatch(field,hud,lens,target);
            else if (Flag("-check-squad"))
                yield return Squad(field,lens,target);
            else if (Flag("-check-zoom"))
                yield return Zoom(field,lens,target);
            else if (Flag("-check-camera"))
                yield return CameraBreak(field,hud,lens,target);
            else if (Flag("-check-overview"))
                foreach (var step in CheckOverview()) yield return step;
            CaptureTarget(lens,null);
            target.Release();
            Destroy(target);
            Passed("Headless check passed");
            if (current==null) Application.Quit();

            IEnumerable CheckUpdates()
            {
                var check=field.Updates;
                Require(field.Menu==Panel.Main && check.NewsPending ? null : "Background launch consumed the notes");
                FieldGame.FocusOverride=null;
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(field.Menu==Panel.Main && check.NewsPending && hud.HasPanelControl(Action.WhatsNew,0)
                    && hud.HasPanelControl(Action.Deploy,0) ? null : "Unread notes interrupted Play");
                var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                var unread=hud.ControlCenter(Action.WhatsNew);
                Point(mouse,unread);
                yield return null;
                Point(mouse,unread,left:true);
                yield return null;
                Require(field.Menu==Panel.WhatsNew && check.NewsPending ? null : "Notes acknowledged before first layout");
                Point(mouse,unread);
                Canvas.ForceUpdateCanvases();
                yield return null;
                Require(field.Menu==Panel.WhatsNew && !check.NewsPending ? null : "Displayed notes still pending");
                Save(lens,target,"UpdateNews");
                yield return Click(mouse,hud.ControlCenter(Action.Back));
                Require(field.Menu==Panel.Main && !check.NewsPending ? null : "Notes did not return to Play");
                while (check.State==DesktopUpdate.Phase.Checking) yield return null;
                Require(check.State==DesktopUpdate.Phase.Ready ? null : "Desktop release "+check.State+" / "+check.Error);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(check.OfferPending && hud.HasPanelControl(Action.Later,0) ? null : "Missing update notice on the title");
                Save(lens,target,"UpdateNotice");
                field.Act(Action.Updates);
                yield return null;
                Canvas.ForceUpdateCanvases();
                yield return null;
                Require(field.Menu==Panel.Updates && !check.OfferPending &&
                    hud.HasPanelControl(Action.GetUpdate,(int)DesktopUpdate.Phase.Ready) ? null : "Missing or unacknowledged update action");
                Save(lens,target,"UpdatesReady");
                field.Act(Action.Back);
                Require(field.Menu==Panel.Main ? null : "Updates did not return to the title");
                var helper=new DesktopInstall();
                string folder=helper.Probe(check);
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

            IEnumerable CheckMenus()
            {
                Save(lens,target,"MainMenu");
                var titlePosition=lens.transform.position;
                for (int i=0;i<30;i++) yield return null;
                Require((lens.transform.position!=titlePosition)==field.MenuMotion ? null : "Title camera motion");
                var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                yield return Click(mouse,hud.ControlCenter(Action.WhatsNew));
                Require(field.Menu==Panel.WhatsNew && hud.NewsIndex==0 ? null : "Missing title notes");
                Save(lens,target,"WhatsNew");
                var titleSheet=hud.mainTexture;
                yield return Click(mouse,hud.ControlCenter(Action.NewsTopic,2));
                Require(hud.NewsIndex==2 && hud.mainTexture==titleSheet && hud.NewsPicture==FieldHud.Picture(Profile.FieldBus) ?
                    null : "Free Towns notes lost the command bus on the shared sheet");
                Save(lens,target,"WhatsNewFreeTowns");
                yield return Click(mouse,hud.ControlCenter(Action.NewsTopic,3));
                Require(hud.NewsIndex==3 && hud.mainTexture==titleSheet ? null : "Base notes lost the title portraits");
                Save(lens,target,"WhatsNewBases");
                yield return Click(mouse,hud.ControlCenter(Action.NewsTopic,6));
                Require(hud.NewsIndex==6 ? null : "Cannot select construction notes");
                yield return PressKey(UnityEngine.InputSystem.Key.DownArrow);
                Require(hud.NewsIndex==7 ? null : "Cannot advance to recruitment notes");
                Save(lens,target,"WhatsNewRecruitment");
                yield return PressKey(UnityEngine.InputSystem.Key.DownArrow);
                Require(hud.NewsIndex==8 ? null : "Cannot advance to update notes");
                yield return PressKey(UnityEngine.InputSystem.Key.RightArrow);
                Require(hud.NewsIndex==9 ? null : "Cannot advance to transport notes");
                yield return PressKey(UnityEngine.InputSystem.Key.RightArrow);
                Require(hud.NewsIndex==0 ? null : "Notes did not wrap to highlights");
                yield return Escape();
                Require(field.Menu==Panel.Main ? null : "Notes lost the title menu");
                yield return Click(mouse,hud.ControlCenter(Action.Updates));
                Require(hud.HasPanelControl(Action.WhatsNew,0) ? null : "Missing notes in Updates");
                yield return PressKey(UnityEngine.InputSystem.Key.N);
                Require(field.Menu==Panel.WhatsNew ? null : "Updates shortcut did not open notes");
                yield return Click(mouse,hud.ControlCenter(Action.NewsTopic,2));
                yield return Click(mouse,hud.ControlCenter(Action.Back));
                Require(field.Menu==Panel.Updates && hud.mainTexture==titleSheet && hud.HasPanelControl(Action.ReleasePage,0) ?
                    null : "Notes lost Updates or its original portraits");
                yield return Escape();
                Require(field.Menu==Panel.Main ? null : "Updates lost the title after notes");
                field.Act(Action.Guide);
                yield return null;
                Require(field.Menu==Panel.Guide && field.GuidePage==0 ? null : "Expected guide essentials");
                Save(lens,target,"FieldGuide");
                yield return CompactStation(lens,"FieldGuideSmall",Action.GuidePage,1,585,338);
                yield return PressKey(UnityEngine.InputSystem.Key.RightArrow);
                Require(field.GuidePage==1 ? null : "Guide did not advance to controls");
                Save(lens,target,"FieldGuideControls");
                yield return CompactStation(lens,"FieldGuideControlsSmall",Action.GuidePage,2,585,338,GuideTopics());

                IEnumerator GuideTopics()
                {
                    yield return Click(mouse,hud.ControlCenter(Action.GuideTopic,4));
                    Require(hud.GuideTopic==4 ? null : "Compact guide missed the orders topic");
                    Save(lens,lens.targetTexture,"FieldGuideOrdersSmall");
                    yield return PressKey(Key.DownArrow);
                    Require(hud.GuideTopic==5 ? null : "Down did not move to the next control topic");
                    yield return Click(mouse,hud.ControlCenter(Action.GuideTopic,8));
                    yield return PressKey(Key.DownArrow);
                    Require(hud.GuideTopic==0 ? null : "Last control topic did not wrap");
                    yield return PressKey(Key.UpArrow);
                    Require(hud.GuideTopic==8 ? null : "First control topic did not wrap");
                }

                yield return Click(mouse,hud.ControlCenter(Action.GuidePage,2));
                Canvas.ForceUpdateCanvases();
                Require(field.GuidePage==2 && hud.HasPanelControl(Action.Training,0) ? null : "Missing training in guide");
                Save(lens,target,"FieldGuideTraining");
                yield return CompactStation(lens,"FieldGuideTrainingSmall",Action.Training,0,585,338);
                yield return PressKey(UnityEngine.InputSystem.Key.RightArrow);
                Require(field.GuidePage==0 ? null : "Guide did not wrap to essentials");
                yield return PressKey(UnityEngine.InputSystem.Key.LeftArrow);
                yield return PressKey(UnityEngine.InputSystem.Key.F1);
                Require(field.Menu==Panel.Main ? null : "F1 did not close the guide");
                yield return CheckTraining(field,hud,lens,target);
                foreach (var step in CheckSettings(mouse)) yield return step;
                foreach (var step in CheckBattleMenus(mouse)) yield return step;
                foreach (var mode in new[]{BattleMode.Holdout,BattleMode.Breakthrough})
                {
                    field.Restart(new MatchRules(mode,5));
                    yield return null;
                    yield return null;
                    var mission=field.Game;
                    bool InView(Vector2 at) => hud.FieldViewport.Contains(lens.WorldToViewportPoint(at.World(mission.Map.Elevation(at))));
                    Require(InView(mission.OwnGroups[0].Position) && (mode==BattleMode.Holdout ?
                        InView(mission.Wells.Center) && InView(mission.OwnGroups[2].Position) :
                        InView(mission.Towns[1].Center)) ? null : "First objective or starting units offscreen in "+mode);
                    Save(lens,target,mode+"Opening");
                    field.Act(Action.ToggleScore);
                    yield return null;
                    yield return null;
                    Require(hud.HasPanelControl(Action.Town,0) && hud.HasPanelControl(mode==BattleMode.Holdout ?
                        Action.LocateBase : Action.Town,mode==BattleMode.Holdout ? 0 : 3) ? null : "Missing "+mode+" objectives");
                    Save(lens,target,mode+"Orders");
                    field.Act(Action.Back);
                    field.Act(Action.Chart);
                    yield return null;
                    yield return null;
                    Require(hud.ExpandedMap ? null : "Missing "+mode+" map");
                    Save(lens,target,mode+"Map");
                    field.Act(Action.Chart);
                    while (field.Game.Winner==0 && field.Game.Ticks<field.Game.Rules.Deadline) field.Game.Tick();
                    yield return null;
                    yield return null;
                    Require(field.Menu==Panel.Report && field.Game.Winner==-1 ? null : "Idle player won "+mode+" or missed report");
                    Save(lens,target,mode+"Defeat");
                    field.Act(Action.Confirm);
                    yield return null;
                    if (field.Menu==Panel.Loading) Save(lens,target,"Loading");
                    while (field.Menu==Panel.Loading) yield return null;
                    Require(field.Menu==Panel.Field && field.Game.Rules.Mode==mode && field.Game.Ticks==0 ? null : "Rematch");
                    CheckOpening(field);
                    // Send a real order from the objective strip after the rematch.
                    bool pickup=mode==BattleMode.Holdout;
                    var group=field.Game.OwnGroups[pickup ? 2 : 0];
                    field.Act(Action.Group,group.Id);
                    field.Act(Action.ToggleScore);
                    yield return null;
                    yield return null;
                    var button=hud.ControlCenter(Action.Town,pickup ? 0 : field.Game.Towns.Count-1);
                    PressRight(mouse,button);
                    yield return null;
                    Point(mouse,button);
                    yield return null;
                    Require(group.Issued==1 && (pickup ? field.Game.Wells.Contains(group.Destination) :
                        field.Game.EastGate.BeyondGate(group.Destination)) ? null :
                        $"{mode} right-click issued {group.Issued} orders to {group.Destination}");
                }
            }

            IEnumerable CheckSettings(UnityEngine.InputSystem.Mouse mouse)
            {
                Canvas.ForceUpdateCanvases();
                yield return Click(mouse,hud.ControlCenter(Action.SettingsPage,field.Prefs.DiagnosticsPage));
                Require(field.Menu==Panel.Options && field.Prefs.Page==field.Prefs.DiagnosticsPage &&
                    field.Prefs.ShareMatches && !field.Diagnostics.CanShare ? null :
                    "Databuddy shortcut, fresh default or automated session isolation failed");
                yield return PressKey(UnityEngine.InputSystem.Key.Escape);
                Require(field.Menu==Panel.Main ? null : "Cannot leave diagnostics");
                field.Act(Action.Options);
                field.Act(Action.SettingsPage,0);
                yield return null;
                Save(lens,target,"Settings");
                var prefs=field.Prefs;
                for (int page=0;page<prefs.Pages.Length;page++)
                {
                    yield return Click(mouse,hud.ControlCenter(Action.SettingsPage,page));
                    Require(prefs.Page==page && field.Menu==Panel.Options?null:"Cannot reach "+prefs.Pages[page].name);
                    Save(lens,target,"Settings"+prefs.Pages[page].name);
                    if (prefs.Pages[page].name is "Graphics" or "Interface")
                        yield return CompactStation(lens,"Settings"+prefs.Pages[page].name+"Small",Action.SettingsPage,page,585,338);
                    if (prefs.Rows.Contains(prefs.Modifier))
                    {
                        yield return Click(mouse,hud.ControlCenter(Action.Guide));
                        Require(field.Menu==Panel.Guide && field.GuidePage==1 ? null : "Controls did not open shortcuts");
                        yield return PressKey(UnityEngine.InputSystem.Key.F1);
                        Require(field.Menu==Panel.Options && prefs.Page==page ? null : "Lost control settings on return");
                    }
                    int[] defaults=Array.ConvertAll(prefs.Rows,row=>row.Value);
                    if (prefs.Rows.Contains(prefs.Combat))
                    {
                        Vector2 Level(Preference slider,int choice) =>
                            hud.ControlCenter(Action.SetPreference,Array.IndexOf(prefs.Rows,slider)*10+choice);
                        int effectsChoice=prefs.Effects.Selected;
                        Point(mouse,Level(prefs.Combat,0),left:true);
                        yield return null;
                        Point(mouse,Level(prefs.Effects,effectsChoice==0?1:0),left:true);
                        yield return null;
                        Require(prefs.Combat.Selected==0 && prefs.Effects.Selected==effectsChoice ?
                            null : "Mixer drag changed a different channel");
                        Point(mouse,Level(prefs.Combat,1),left:true);
                        yield return null;
                        Require(prefs.Combat.Selected==1 ? null : "Drag lost its original mixer channel");
                        Point(mouse,field.Pointer);
                        yield return null;
                    }
                    if (prefs.Rows==prefs.Graphics)
                    {
                        var pipeline=(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)
                            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
                        for (int preset=0;preset<Preferences.PresetNames.Length;preset++)
                        {
                            field.Act(Action.Preset,preset);
                            yield return null;
                            Require(prefs.CurrentPreset==preset &&
                                pipeline.mainLightShadowmapResolution==prefs.ShadowMap.Value &&
                                pipeline.shadowDistance==prefs.Distance.Value &&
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
                        Require(field.Rig.ReverseWheel && field.Rig.TurnSpeed==1.5f ? null : "Camera options not applied");
                    if (prefs.Rows.Contains(prefs.Mute)) Require(field.Muted?null:"Mute not applied");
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
                        yield return null;
                        Save(lens,target,"EffectsApplied");
                        var stack=UnityEngine.Rendering.VolumeManager.instance.stack;
                        var color=stack.GetComponent<UnityEngine.Rendering.Universal.ColorAdjustments>();
                        Require(Mathf.Approximately(color.contrast.value,prefs.Contrast.Value) ?
                            null : $"Volume settings not applied: contrast {color.contrast.value}");
                    }
                    field.Act(Action.Defaults);
                    Require(defaults.SequenceEqual(prefs.Rows.Select(row=>row.Value))?null:"Tab reset failed");
                }
                field.Act(Action.SettingsPage,Array.FindIndex(prefs.Pages,p=>p.rows.Contains(prefs.StartPaused)));
                field.Act(Action.SetPreference,Array.IndexOf(prefs.Rows,prefs.StartPaused)*10+1);
                yield return Click(mouse,hud.ControlCenter(Action.Back));
                Require(field.Menu==Panel.Main?null:"Settings did not return to the main menu");
            }

            IEnumerable CheckBattleMenus(UnityEngine.InputSystem.Mouse mouse)
            {
                field.Act(Action.Setup);
                yield return null;
                Save(lens,target,"BattleSetup");
                foreach (var faction in new[]{Faction.FreeTowns,Faction.China})
                {
                    yield return Click(mouse,hud.ControlCenter(Action.ChooseFaction,(int)faction));
                    Require(field.Setup.AlderFaction==faction && field.Setup.FactionFor(-1)==Faction.Union ?
                        null : "Faction selection lost the solo opponent");
                }
                Save(lens,target,"ChinaSetup");
                yield return CompactStation(lens,"ChinaSetupSmall",Action.ChooseFaction,(int)Faction.China,585,338);
                yield return Click(mouse,hud.ControlCenter(Action.ChooseFaction,(int)Faction.Frontier));
                field.Act(Action.Stock,field.Setup.Supplies);
                Require(field.Setup.AlderFaction==Faction.Frontier ? null : "Stock change reset Frontier selection");
                Save(lens,target,"FrontierSetup");
                yield return Click(mouse,hud.ControlCenter(Action.ChooseFaction,(int)Faction.Union));
                Require(field.Setup.AlderFaction==Faction.Union ? null : "Cannot switch back to Union");
                yield return Click(mouse,hud.ControlCenter(Action.ChooseFaction,(int)Faction.Frontier));
                Require(field.Game.Ticks==0 ? null : "Menus advanced time");
                field.Act(Action.Deploy);
                while (field.Menu==Panel.Loading) yield return null;
                Require(Mathf.Approximately(lens.orthographicSize,field.Rig.Span*.5f) &&
                    RenderSettings.fogColor==lens.backgroundColor ? null : "Title shot leaked into battle");
                yield return null;
                CheckOpening(field);
                Require(field.Game.Own.Faction==Faction.Frontier && field.Game.Foe.Faction==Faction.Union ?
                    null : "New battle reused the title screen factions");
                Require(field.Paused && field.Game.Ticks==0 && !field.Training.Active ? null : "Expected a paused, unguided battle");
                // Headless play may still have the loading sheet's hit boxes
                // until the canvas is flushed for the first field frame.
                Canvas.ForceUpdateCanvases();
                Require(hud.Inset==0 && hud.HasPanelControl(Action.Map,0) &&
                    hud.HasPanelControl(Action.Group,0) && !hud.Keys && !hud.HasPanelControl(Action.Blueprint,(int)Works.ForwardBase) &&
                    !hud.HasPanelControl(Action.RosterPage,1)
                    ? null : "Opening field lost its unit shortcuts or opened a drawer");
                field.View.CheckGround();
                Save(lens,target,"FieldStart");
                var stock=hud.ControlCenter(Action.Delivery);
                var inset=hud.ControlCenter(Action.Map);
                int issued=field.First?.Issued??0;
                PressRight(mouse,stock);
                yield return null;
                Point(mouse,stock);
                yield return null;
                Require((field.First?.Issued??0)==issued && !field.Aiming ? null : "Delivery sent an order");
                var steady=SteadyField(field);
                yield return Click(mouse,hud.ControlCenter(Action.Tab,0));
                steady("Build");
                Save(lens,target,"BuildPanel");
                float fullInset=hud.Inset;
                var mapCenter=hud.ControlCenter(Action.Map);
                Require(mapCenter==inset ? null : "Opening orders moved the minimap");
                yield return Click(mouse,hud.ControlCenter(Action.Tab,1));
                steady("Switch Build tabs");
                Require(hud.Tab==1 && hud.ControlCenter(Action.Map)==mapCenter ? null : "Build tab moved the minimap");
                yield return Click(mouse,hud.ControlCenter(Action.Tab,1));
                steady("Close Defence");
                Require(fullInset>0 && hud.Inset==0 && hud.ControlCenter(Action.Map)==inset &&
                    !hud.Keys && !hud.HasPanelControl(Action.Blueprint,(int)Works.Trench)?null:"Closed panel kept hidden controls");
                yield return PressKey(UnityEngine.InputSystem.Key.R);
                steady("Recruit key");
                Require(hud.Keys && hud.Tab==2 && hud.HasPanelControl(Action.Buy,(int)Role.Line) &&
                    hud.Inset==fullInset?null:"Recruit did not reopen the order grid");
                yield return Escape();
                steady("Close Recruit");
                Require(!hud.Keys && hud.Inset<fullInset?null:"Esc did not return to field");
                yield return Click(mouse,hud.ControlCenter(Action.Chart));
                steady("District map");
                Require(hud.ExpandedMap && hud.Inset==fullInset && hud.ControlCenter(Action.Delivery)==stock ? null : "Map moved delivery or clipped the field");
                yield return Escape();
                yield return Click(mouse,hud.ControlCenter(Action.Tab,0));
                Canvas.ForceUpdateCanvases();
                steady("Reopen Build");
                Require(hud.Inset==fullInset && hud.HasPanelControl(Action.Map,0) &&
                    hud.ControlCenter(Action.Map)==mapCenter &&
                    field.Paused && field.Game.Ticks==0?null:"Drawer round trip moved the map or advanced play");
                yield return Click(mouse,hud.ControlCenter(Action.Tab,0));
                Require(!hud.Keys && hud.Inset==0 ? null : "Second Base click left the drawer open");
                field.Act(Action.Pause);
                for (int i=0;i<10;i++) yield return null;
                var fieldTruck=field.Game.OwnGroups.First(g=>g.Role==Role.Hauler);
                int truckOrders=fieldTruck.Issued;
                yield return Click(mouse,hud.ControlCenter(Action.Group,fieldTruck.Id));
                Require(field.First==fieldTruck && fieldTruck.Issued==truckOrders && hud.Inset==0 ?
                    null : "Quick selection issued an order or opened a drawer");
                field.Act(Action.ToggleUnit);
                yield return null;
                Require(field.First==fieldTruck && hud.UnitDetails ? null : "Could not inspect Frontier truck");
                Save(lens,target,"FrontierTruck");
                field.Act(Action.ToggleUnit);
                field.Act(Action.Group,0);
                Require(field.First!=null?null:"Missing test selection");
                steady=SteadyField(field);
                field.Act(Action.Support);
                yield return null;
                steady("Support");
                yield return Escape();
                Require(hud.OpenPanel==Action.Ground && field.First!=null && field.Menu==Panel.Field ? null : "Escape lost selection behind Support");
                yield return Escape();
                Require(field.First==null && field.Menu==Panel.Field?null:"Escape should deselect");
                field.Act(Action.Chart);
                field.Issue(field.Game.Company.Yard);
                yield return null;
                Require(hud.ExpandedMap && field.Message=="Select a group first"?null:"Rejected map order lost its notice");
                Save(lens,target,"MapNotice");
                yield return Escape();
                Require(!hud.ExpandedMap && field.Menu==Panel.Field?null:"Escape did not close the map");
                yield return Escape();
                Require(field.Menu==Panel.Pause?null:"Escape should open the pause menu");
                steady("Pause");
                int tick=field.Game.Ticks;
                Save(lens,target,"Pause");
                Point(mouse,Vector2.zero);
                yield return null;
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
                    yield return PressKey(UnityEngine.InputSystem.Key.DownArrow);
                    Require(dirty && hud.FocusedMenuAction==Action.Options ? null : "Pause focus did not redraw");
                    dirty=false;
                    Point(mouse,hud.ControlCenter(Action.Options));
                    yield return null;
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
                yield return Click(mouse,hud.ControlCenter(Action.Options));
                Require(field.Menu==Panel.Options?null:"Settings should open from pause");
                steady("Settings");
                yield return ReturnToPause(Action.Options);
                yield return Click(mouse,hud.ControlCenter(Action.Restart));
                Require(field.Menu==Panel.Confirm?null:"Restart should require confirmation");
                steady("Restart confirmation");
                yield return ReturnToPause(Action.Restart);
                Require(field.Menu==Panel.Pause && tick>0 && field.Game.Ticks==tick?null:"Pause navigation advanced the match");
                yield return PressKey(UnityEngine.InputSystem.Key.DownArrow);
                Require(hud.FocusedMenuAction==Action.Options ? null : "Stationary hover took keyboard focus");
                yield return Escape();
                Require(field.Menu==Panel.Field && !field.Paused?null:"Escape should resume the battle");
                steady("Resume");
                field.Act(Action.Pause);
                yield return ReturnToPause(Action.Restart);
                yield return Escape();
                steady("Reopen pause");
                yield return Click(mouse,hud.ControlCenter(Action.Recruit));
                Require(hud.Keys && hud.Tab==2?null:"Recruit heading did not show numbered orders");
                var company=field.Game.Company;
                float before=company.Supplies;
                int queued=company.Queue.Count;
                yield return PressKey(UnityEngine.InputSystem.Key.F2);
                Require(field.Minimal && !hud.Keys?null:"Numbered orders stayed active without a sidebar");
                yield return PressKey(UnityEngine.InputSystem.Key.Digit1);
                Require(field.First!=null && company.Supplies==before && company.Queue.Count==queued?
                    null:"A hidden order intercepted roster selection");
                yield return PressKey(UnityEngine.InputSystem.Key.R);
                Require(!field.Minimal && hud.Keys && hud.Tab==2?null:"Recruit keys opened off screen");
                yield return PressKey(UnityEngine.InputSystem.Key.F2);
                yield return PressKey(UnityEngine.InputSystem.Key.Z);
                Require(!field.Minimal && hud.Keys && hud.Tab==0?null:"Build keys opened off screen");
                field.Act(Action.Blueprint,(int)Works.Trench);
                yield return null;
                Require(field.Mode==Tool.Build && !hud.Keys && hud.OpenPanel==Action.Ground ? null : "Trench tool left the build cards open");
                yield return Click(mouse,hud.ControlCenter(Action.Tab,3));
                Require(field.Mode==Tool.Select && hud.Keys && hud.Tab==3?null:"Vehicles kept a build tool or lost its shortcuts");
                field.Act(Action.Chart);
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.Menu));
                Require(field.Menu==Panel.Pause?null:"Sidebar menu unavailable over map");
                yield return Click(mouse,hud.ControlCenter(Action.Leave));
                Require(field.Menu==Panel.Leave?null:"Leave should require confirmation");
                yield return ReturnToPause(Action.Leave);
                yield return Click(mouse,hud.ControlCenter(Action.Back));
                Require(field.Menu==Panel.Field && hud.ExpandedMap && field.Paused?null:"Lost map or manual pause");
                field.Act(Action.Chart);
                field.Act(Action.Pause);
            }

            IEnumerable CheckFortification()
            {
                var house=game.Structures.Where(b=>b.Model=="Farm").OrderBy(b=>(b.Door-game.Depot).sqrMagnitude).First();
                var team=game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*6);
                var crew=game.Groups[team.Id];
                field.Act(Action.Group,crew.Id);
                field.Rig.Inspect(house.Center,false);
                for (int i=0;i<60;i++) yield return null;
                var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                mouse.MakeCurrent();
                var keyboard=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
                IEnumerator HouseOrder(bool option)
                {
                    var at=(Vector2)lens.WorldToScreenPoint(house.Center.World(game.Map.Natural(house.Center)+2));
                    Point(mouse,at);
                    yield return null;
                    yield return null;
                    if (option) UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,
                        new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.LeftAlt));
                    var state=new UnityEngine.InputSystem.LowLevel.MouseState { position=at };
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right));
                    yield return null;
                    UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState());
                    Point(mouse,new Vector2(1090,50));
                    yield return null;
                }
                float before=game.Supplies;
                yield return HouseOrder(false);
                Require(field.House==null && crew.Target==house.Id && game.WorksInProgress.Count==0 && game.Supplies==before
                    ? null : "Right-click did not send the crew directly into free cover");
                for (int i=0;i<950 && house.Inside<team.People.Length;i++) game.Tick();
                Require(house.Inside==team.People.Length ? null : "Squad failed to enter");
                before=game.Supplies;
                int issued=crew.Issued;
                yield return HouseOrder(true);
                Require(game.WorksInProgress.Count==1 && game.Supplies==before-Structure.Price ? null : "Explicit fortification did not start one job");
                var job=game.WorksInProgress[0];
                for (int i=0;i<180*Production.TicksPerSecond && !job.Excavating;i++) game.Tick();
                yield return null;
                Require(job.Building==house && job.Excavating && job.Progress>0 && crew.Issued==issued ? null :
                    $"Fortification displaced the garrison or never started / {game.ExcavatorStatus(job)}");
                Save(lens,target,"CrewShelter");
                for (int i=0;i<600 && house.Fortification==0;i++) game.Tick();
                Require(house.Fortification==1 && house.Inside==team.People.Length && crew.Issued==issued ? null : "Garrison lost during fortification");
            }

            IEnumerable CheckContacts()
            {
                if (!field.Paused) field.Act(Action.Pause);
                var friend=game.Groups[0].Position;
                var actor=game.StageCheck(-1,Role.Line,friend+new Vector2(3,1)).Leader;
                game.Tick();
                var home=actor.Position;
                for (int i=0;i<9;i++) yield return null;
                Require(field.View.DisplayedAlpha(actor.Key,out var last)==1 ? null : "No visible actor");
                var old=new Sighting(actor.Key,0,"Earlier",home+Vector2.right*15,actor.Facing,Role.Line);
                Require(field.View.ContactPoint(old,out var point,out bool live) && live &&
                    (point-home).sqrMagnitude<1 ? null : "Live marker stayed at an old report");
                actor.Previous=actor.Position=new Vector2(290,225);
                game.Tick();
                for (int i=0;i<9;i++) yield return null;
                float heldAlpha=field.View.DisplayedAlpha(actor.Key,out var hold);
                Require(field.View.ContactPoint(old,out point,out live) && point==old.Position && !live && heldAlpha==1 &&
                    (last-hold).sqrMagnitude<.01f ? null : $"Brief gap: {heldAlpha}, {last} -> {hold}");
                actor.Previous=actor.Position=home;
                game.Tick();
                for (int i=0;i<6;i++) yield return null;
                Require(field.View.InSight.Contains(actor.Key) && field.View.DisplayedAlpha(actor.Key,out _)==1 ?
                    null : "Brief gap did not resume cleanly");
                actor.Previous=actor.Position=new Vector2(290,225);
                game.Tick();
                int halfway=Mathf.RoundToInt(.5f*(FieldView.ContactHold+FieldView.FadeEnd)/Skirmish.Step);
                for (int i=1;i<halfway;i++) game.Tick();
                yield return null;
                float alpha=field.View.DisplayedAlpha(actor.Key,out _);
                Require(alpha>0 && alpha<1 ? null : $"No intermediate fade: {alpha}");
                for (int i=0;i<6;i++) yield return null;
                Require(field.View.DisplayedAlpha(actor.Key,out _)==alpha ? null : "Paused pose kept fading");
                for (int i=halfway;i<=Mathf.CeilToInt(FieldView.FadeEnd/Skirmish.Step);i++) game.Tick();
                yield return null;
                Require(field.View.DisplayedAlpha(actor.Key,out _)==0 ? null : "Expired pose remained");
                Debug.Log("Last-pose check passed: brief loss, return, gradual fade and expiry");
                yield return FogOfWar(field,hud,lens,target,actor);
            }

            IEnumerable CheckAdaptation()
            {
                while (game.Inbound.Deliveries==0) game.Tick();
                Structure house=null;
                foreach (var b in game.Structures)
                    if (b.Model=="Farm" && (house==null || (b.Door-game.Depot).sqrMagnitude<(house.Door-game.Depot).sqrMagnitude)) house=b;
                game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*8);
                var input=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                input.MakeCurrent();
                field.Rig.Inspect(house.Center,false);
                for (int i=0;i<60;i++) yield return null;
                var housePoint=lens.WorldToScreenPoint(house.Center.World(game.Map.Natural(house.Center)+4));
                Point(input,housePoint);
                yield return null;
                var houseView=SteadyField(field);
                field.Act(Action.Structure,house.Id);
                yield return null;
                houseView("Open house orders");
                yield return Click(input,hud.ControlCenter(Action.DismissHouse));
                Require(field.House==null ? null : "Close left house orders open");
                houseView("Dismiss house orders");
                Point(input,housePoint);
                yield return null;
                field.Act(Action.Structure,house.Id);
                for (int i=0;i<4;i++) yield return null;
                houseView("Reopen house orders");
                foreach (var option in new[]{Works.Clinic,Works.Bunkhouse,Works.Depot,Works.Relay})
                    Require(hud.HasPanelControl(Action.Adapt,(int)option)?null:"Missing conversion "+option);
                Save(lens,target,"HouseServices");
                yield return Click(input,hud.ControlCenter(Action.Adapt,(int)Works.Depot));
                Require(game.WorksInProgress.Count==1 && game.WorksInProgress[0].Type==Works.Depot &&
                    game.WorksInProgress[0].Building==house ? null : "Depot conversion click missed");
                game.Cancel(game.WorksInProgress[0]);
                field.Act(Action.Tab,0);
                field.Act(Action.Blueprint,(int)Works.Clinic);
                yield return null;
                Require(field.Mode==Tool.Build ? null : "Could not start conversion");
                yield return Escape();
                houseView("Cancel conversion");
                Require(field.Mode==Tool.Select && hud.OpenPanel==Action.Ground ? null : "Conversion did not close");
                field.Act(Action.Tab,0);
                field.Act(Action.Blueprint,(int)Works.Clinic);
                var at=(Vector2)lens.WorldToScreenPoint(house.Center.World(game.Map.Natural(house.Center)+4));
                Point(input,at);
                for (int i=0;i<10;i++) yield return null;
                Require(field.Conversion==house && field.Invalid==null?null:"No conversion preview "+field.Invalid);
                Save(lens,target,"Convert");
                yield return Click(input,at);
                Require(game.WorksInProgress.Count==1 && game.WorksInProgress[0].Conversion?null:"House click missed");
                Point(input,new Vector2(1100,50));
                for (int i=0;i<1400 && house.Service==null;i++) game.Tick();
                Require(house.Service?.Type==Works.Clinic?null:"Medbay not completed");
                for (int i=0;i<50;i++) yield return null;
                Save(lens,target,"Medbay");
                if (!field.Paused) field.Act(Action.Pause);
                var clinic=house.Service;
                var clinicView=SteadyField(field);
                yield return Click(input,hud.ControlCenter(Action.Care,game.Sites.IndexOf(clinic)));
                clinicView("Medbay");
                Require(hud.Clinic==clinic && hud.HasPanelControl(Action.CareTeam,0)?null:"Missing medbay controls");
                game.Company.Supplies=500;
                game.Company.Personnel=0;
                yield return Click(input,hud.ControlCenter(Action.CareTeam));
                var ward=game.Medbay(clinic);
                Require(ward.Requested && ward.Order==null?null:"No waiting request for medic team / "+ward.Status);
                Point(input,new Vector2(8,24));
                yield return null;
                Save(lens,target,"CareWaiting");
                game.Company.Personnel=30;
                for (int i=0;i<25;i++) game.Tick();
                Require(ward.Order!=null?null:"Medic team did not enter the FOB queue");
                yield return Click(input,hud.ControlCenter(Action.CareTeam));
                Require(!ward.Requested && game.Company.Supplies==500 && game.Company.Personnel==30?
                    null:"Medical cover cancellation failed to restore resources");
                var outside=game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*27,"Willow");
                outside.Leader.Wound(false);
                for (int i=0;i<70 && game.Groups[outside.Id].Wounded==0;i++) game.Tick();
                var patient=game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*2).Leader;
                patient.Wound(false);
                for (int i=0;i<18;i++) game.Tick();
                yield return Click(input,hud.ControlCenter(Action.CareTeam));
                Point(input,new Vector2(8,24));
                for (int i=0;i<8;i++) yield return null;
                Require(ward.Treating>0 && ward.Patient==patient.Name && ward.Progress>0 && ward.Order!=null?
                    null:"Medbay patient missing / "+ward.Patient+" / "+ward.Status);
                Save(lens,target,"CareTeam");
                yield return CompactStation(lens,"CareNarrow",Action.SendToCare,outside.Id);
                yield return Click(input,hud.ControlCenter(Action.SendToCare,outside.Id));
                Require(game.Groups[outside.Id].Pending && Vector2.Distance(game.Groups[outside.Id].Destination,clinic.Position)<game.Company.CareReach(clinic)?
                    null:"Send here missed the medbay");
                var woundedSquad=game.Groups[outside.Id];
                int sentFromWard=woundedSquad.Issued;
                field.Act(Action.Back);
                field.Act(Action.Group,outside.Id);
                yield return null;
                Require(hud.Clinic==null && hud.DisplayedCare==clinic ? null : "Wounded squad did not offer the nearest medbay");
                yield return Click(input,hud.ControlCenter(Action.SendToCare,outside.Id));
                Require(hud.Clinic==null && field.First==woundedSquad && woundedSquad.Issued==sentFromWard+1 &&
                    Skirmish.InCareRange(game.Company,clinic,woundedSquad.Destination,out _) ? null : "Squad care shortcut missed the medbay");
                field.Act(Action.Care,game.Sites.IndexOf(clinic));
                for (int i=0;i<1200 && ward.Team==null;i++) game.Tick();
                Require(ward.Recovered>0 && ward.Team!=null?null:"Medbay did not recover patient and muster team");
                for (int i=0;i<8;i++) yield return null;
                Save(lens,target,"CareReady");
                // The medics must reach the base before the ward can issue a move.
                var medics=ward.Team;
                for (int i=0;i<120*Production.TicksPerSecond && ward.Team==medics && medics.Issued==0;i++) game.Tick();
                Require(ward.Team==medics && medics.Staffing==ward.Request && medics.Issued>0 &&
                    medics.Order==Intent.Move && Skirmish.InCareRange(game.Company,clinic,medics.Destination,out _)
                    ? null : $"No medbay dispatch / {ward.Status} / {medics.Position} to {medics.Destination}");
                for (int i=0;i<1200 && ward.Team==medics && !Dispatched(medics);i++) game.Tick();
                Require(hud.Clinic==clinic && ward.Team==medics ? null : "Lost the open medbay's team");
                yield return FirstLeg(medics,input,"CareFirstLeg");
                Point(input,lens.WorldToScreenPoint(field.View.Anchor(medics)));
                for (int i=0;i<3;i++) yield return null;
                Require(field.Hovered==medics && hud.Clinic==clinic ? null : "Medics not hovered with the medbay open");
                Save(lens,target,"CareFirstLegHover");
                Point(input,new Vector2(8,24));
                field.Act(Action.Back);
                foreach (var type in new[]{Works.Bunkhouse,Works.Depot,Works.Relay})
                {
                    var site=game.Prebuild(type);
                    field.Rig.Inspect(site.Position,false);
                    for (int i=0;i<60;i++) yield return null;
                    Save(lens,target,type.ToString());
                }
            }

            IEnumerable CheckRecruitment(UnityEngine.InputSystem.Mouse mouse,Force f)
            {
                bool resume=!field.Paused;
                if (resume) field.Act(Action.Pause);
                Require(game.Prebuild(Works.Bunkhouse)!=null ? null : "Missing room for dispatch");
                var small=CaptureBuffer(1024,590);
                CaptureTarget(lens,small);
                for (int i=0;i<5;i++) yield return null;
                IEnumerator CheckBuildOrders(RenderTexture buffer,string suffix)
                {
                    int previousTab=hud.Tab;
                    var pointer=mouse.position.ReadValue();
                    var centers=Enumerable.Range(0,FieldHud.SupportTab+1).Select(i=>hud.ControlCenter(Action.Tab,i)).ToArray();
                    var bounds=new Rect(0,0,buffer.width,buffer.height);
                    foreach (var (tab,name,plans) in new[] {
                        (0,"Base",new[]{Works.ForwardBase,Works.Outpost,Works.Bunkhouse,Works.Clinic,Works.Depot,Works.Relay}),
                        (1,"Defence",new[]{Works.Trench,Works.Sandbags,Works.Wire,Works.TankTraps,Works.MGNest,Works.Bunker}) })
                    {
                        yield return Click(mouse,centers[tab]);
                        Point(mouse,new Vector2(8,24));
                        yield return null;
                        Require(hud.OpenPanel==Action.Build && hud.Tab==tab && !hud.HasPanelControl(Action.Buy,(int)Role.Line)
                            ? null : "Wrong orders in "+name+suffix);
                        for (int i=0;i<centers.Length;i++)
                            Require(hud.ControlCenter(Action.Tab,i)==centers[i] && hud.Hit(centers[i],out _)==(Action.Tab,i)
                                ? null : "Order tab moved or covered on "+name+suffix);
                        foreach (var plan in plans)
                        {
                            var cell=hud.ControlCenter(Action.Blueprint,(int)plan);
                            var hit=hud.Hit(cell,out bool label);
                            Require(bounds.Contains(cell) && !label && hit==(Action.Blueprint,(int)plan)
                                ? null : "Unreachable blueprint "+plan+" on "+name+suffix);
                        }
                        Save(lens,buffer,name+suffix);
                    }
                    yield return Click(mouse,centers[previousTab]);
                    Require(hud.Keys && hud.Tab==previousTab ? null : "Direct return from Defence failed");
                    Point(mouse,pointer);
                    yield return null;
                }
                yield return Click(mouse,hud.ControlCenter(Action.Tab,0));
                var chartCenter=hud.ControlCenter(Action.Map);
                yield return Click(mouse,hud.ControlCenter(Action.Tab,2));
                Require(hud.Keys && hud.Tab==2 && !hud.HasPanelControl(Action.Blueprint,(int)Works.ForwardBase)
                    ? null : "Infantry kept a build card or lost its shortcuts");
                Require(hud.ControlCenter(Action.Map)==chartCenter ? null : "Map moved on changing tabs");
                foreach (var role in new[]{Role.Line,Role.Medic,Role.Guard,Role.AntiArmor,
                    Role.Mortar,Role.Sniper,Role.Drone,Role.Engineer,Role.Scout})
                {
                    var hit=hud.Hit(hud.ControlCenter(Action.Buy,(int)role),out bool label);
                    Require(!label && hit==(Action.Buy,(int)role) ? null : "Covered infantry order "+role);
                }
                Save(lens,small,"InfantryCompact");
                yield return CheckBuildOrders(small,"Compact");
                Point(mouse,hud.ControlCenter(Action.Buy,(int)Role.Drone));
                yield return null;
                yield return null;
                int price=f.UnitCost(Role.Drone);
                f.Supplies=price-1;
                yield return null;
                Save(lens,small,"RecruitShortfall");
                yield return Click(mouse,hud.ControlCenter(Action.Buy,(int)Role.Drone));
                Require(f.Queue.Count==0 && f.Supplies==price-1 && f.Personnel==60 ?
                    null : "An unaffordable drone reserved resources");
                f.Supplies=price;
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.Buy,(int)Role.Drone));
                Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Drone && f.Supplies==0 ?
                    null : "The first drone did not cost its listed price");
                field.Act(Action.CancelProduction,f.Queue[0].Ticket);
                Require(f.Queue.Count==0 && f.Supplies==price && f.Personnel==60 ?
                    null : "Cancelling the drone failed to return the crew and supplies");
                f.Supplies=1000;
                foreach (var (role,key) in new[]{(Role.Engineer,Key.Digit8),(Role.Scout,Key.Digit9)})
                {
                    var before=(f.Supplies,f.Personnel,f.Reserved);
                    yield return PressKey(key);
                    Require(f.Queue.Count==1 && f.Queue[0].Role==role && f.Supplies==before.Supplies-f.UnitCost(role) &&
                        f.Personnel==before.Personnel-Profile.Roster[(int)role].Personnel && f.Reserved==before.Reserved+1
                        ? null : $"{key} failed to reserve {role} on the infantry tab");
                    field.Act(Action.CancelProduction,f.Queue[0].Ticket);
                    Require(f.Queue.Count==0 && (f.Supplies,f.Personnel,f.Reserved)==before ?
                        null : $"Refund did not restore {role} supplies, personnel and slot");
                }
                var narrow=CaptureBuffer(844,390);
                CaptureTarget(lens,narrow);
                for (int i=0;i<5;i++) yield return null;
                var narrowMap=hud.ControlCenter(Action.Map);
                var narrowRecruit=hud.ControlCenter(Action.Tab,2);
                foreach (var (tab,vehicles) in new[] {
                    (4,new[]{Role.Hauler,Role.Ambulance}),
                    (3,new[]{Role.Tank,Role.IFV,f.LightTransport,Role.Mole}
                        .Concat(Profile.Batteries.Where(p=>f.Offers(p)).Select(p=>p.Family)).ToArray()) })
                {
                    yield return Click(mouse,hud.ControlCenter(Action.Tab,tab));
                    Require(hud.ControlCenter(Action.Map)==narrowMap && hud.ControlCenter(Action.Tab,2)==narrowRecruit &&
                        hud.Keys && hud.Tab==tab && hud.HasPanelControl(Action.AirView,0)==(tab==FieldHud.SupportTab)
                        ? null : "Wrong category, map or shortcut after switching order pages");
                    foreach (var vehicle in vehicles)
                    {
                        var hit=hud.Hit(hud.ControlCenter(Action.Buy,(int)vehicle),out bool label);
                        Require(!label && hit==(Action.Buy,(int)vehicle) && f.Queue.Count==0 ? null : "Covered vehicle order "+vehicle);
                    }
                    Save(lens,narrow,tab==FieldHud.SupportTab?"SupportModels":"GroundModels");
                    if (tab==FieldHud.SupportTab)
                    {
                        const int truck=(int)Role.Hauler;
                        Require(!hud.HasPanelControl(Action.Fleet,truck) &&
                            hud.HasPanelControl(Action.Buy,Profile.FieldBus.OrderId)==f.FreeTowns ?
                            null : "Support mixed convoy and field orders");
                        if (!f.FreeTowns) yield return PressKey(UnityEngine.InputSystem.Key.Digit3);
                        Require(f.Queue.Count==0 ? null : "Support 3 still ordered a convoy");
                        yield return Click(mouse,hud.ControlCenter(Action.Delivery));
                        var upgrade=hud.ControlCenter(Action.Fleet,truck);
                        Require(hud.Station==f.Sites[0] && hud.Hit(upgrade,out bool label)==(Action.Fleet,truck) && !label ?
                            null : "Delivery did not open the HQ upgrade");
                        var funds=f.Supplies;
                        f.Supplies=game.FleetPrice-1;
                        Point(mouse,upgrade);
                        yield return null;
                        yield return null;
                        Save(lens,narrow,"ConvoyShortfall");
                        yield return Click(mouse,upgrade);
                        Require(f.Queue.Count==0 && f.Supplies==game.FleetPrice-1 && f.Personnel==60 &&
                            field.Message==game.FleetError() ? null : "HQ charged for a short load or hid the shortage");
                        var refusal=field.Message;
                        f.Supplies=funds;
                        Point(mouse,new Vector2(8,24));
                        yield return null;
                        Require(refusal!=null && field.Message!=refusal ? null : "Convoy shortfall did not clear after resupply");
                    }
                }
                yield return CheckBuildOrders(narrow,"Narrow");
                if (resume) field.Act(Action.Pause);
                CaptureTarget(lens,target);
                narrow.Release();
                Destroy(narrow);
                small.Release();
                Destroy(small);
                for (int i=0;i<4;i++) yield return null;
                Require(hud.OpenPanel==Action.Recruit && hud.Tab==3 && hud.Keys && f.Queue.Count==0
                    ? null : "Build did not restore vehicle orders");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"GroundOrders");
                yield return Click(mouse,hud.ControlCenter(Action.Tab,2));
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"InfantryOrders");
                yield return CheckBuildOrders(target,"Orders");
            }

            IEnumerable CheckTruckOrders(UnityEngine.InputSystem.Mouse mouse,Force f,Group starter)
            {
                Require(game.AvailableTruck(starter) ? null : "No free starting truck");
                field.Act(Action.Group,0);
                for (int i=0;i<3;i++) yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.ToggleUnit));
                Save(lens,target,"SupplyShortcut");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyGroup,0));
                var follow=game.SupplyFor(starter);
                Require(follow?.Target==game.Groups[0] && !hud.ExpandedMap ? null : "Unit shortcut did not start a shuttle");
                field.Act(Action.Group,starter.Id);
                for (int i=0;i<3;i++) yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.ToggleRoster));
                var row=hud.ControlCenter(Action.Group,0);
                var command=new UnityEngine.InputSystem.LowLevel.MouseState { position=row };
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,command.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right));
                yield return null;
                Point(mouse,row);
                yield return null;
                Require(game.SupplyFor(starter)==follow && field.First==starter ? null :
                    "Right-clicking a served team restarted the route or ordered a move");
                game.CancelSupply(starter);
                field.Act(Action.Group,0);
                for (int i=0;i<60 && !game.AvailableTruck(starter);i++) game.Tick();
                // The truck card and the map tab both open Supply. Wait for
                // the previous selection's card to leave the HUD hit list.
                for (int i=0;i<3;i++) yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.Chart));
                yield return Click(mouse,hud.ControlCenter(Action.MapLayer,(int)MapLayer.Supply));
                Require(hud.SupplyOpen ? null : "Supply tab did not open the overhead map");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyStart");
                game.Stop(starter);
                for (int i=0;i<120 && !starter.Holding;i++) game.Tick();
                // The panel rebuilds its hit targets on the next HUD pass.
                for (int i=0;i<5 && !hud.HasPanelControl(Action.SupplyOrder,0);i++) yield return null;
                Save(lens,target,"SupplyHeld");
                Require(starter.Holding && !game.AvailableTruck(starter) ? null : "Held starter still available");
                float beforeTruck=f.Supplies;
                int beforeStaff=f.Personnel;
                f.Personnel=0;
                yield return Click(mouse,hud.ControlCenter(Action.SupplyOrder));
                Require(f.Queue.Count==0 && f.Supplies==beforeTruck?null:"Failed truck order spent supplies");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyNoStaff");
                f.Personnel=beforeStaff;
                yield return Click(mouse,hud.ControlCenter(Action.SupplyOrder));
                Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Hauler && !f.Queue[0].Fleet && f.Supplies<beforeTruck?
                    null:"Supply did not order a field truck");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyQueued");
                int truckTicket=f.Queue[0].Ticket;
                hud.RouteAction(Action.SupplyOrder,0);
                Require(f.Queue.Count==1 && f.Queue[0].Ticket==truckTicket?null:"Old Order truck click cancelled a purchase");
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.SupplyOrder,truckTicket));
                Require(f.Queue.Count==0 && f.Supplies==beforeTruck && f.Personnel==beforeStaff?null:"Supply truck refund failed");
                Require(hud.HasPanelControl(Action.SupplyOrder,0)?null:"Supply did not reopen the truck offer");
                hud.RouteAction(Action.SupplyOrder,truckTicket);
                Require(f.Queue.Count==0 && f.Supplies==beforeTruck && f.Personnel==beforeStaff?null:"Old Cancel click ordered a truck");
                yield return Click(mouse,hud.ControlCenter(Action.SupplySite,0));
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyYard");
                field.Act(Action.Chart);
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.Recruit));
                yield return Click(mouse,hud.ControlCenter(Action.Buy,(int)Role.Sniper));
                yield return Click(mouse,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
                yield return Click(mouse,hud.ControlCenter(Action.Buy,(int)Role.Hauler));
                Require(f.Queue.Count==2 && f.Queue[1].Waiting ? null : "FOB orders missing");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupportQueue");
                var waiting=f.Queue[1];
                float reservedSupplies=f.Supplies;
                int reservedPeople=f.Personnel;
                yield return Click(mouse,hud.ControlCenter(Action.CancelProduction,waiting.Ticket));
                Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Sniper && f.Supplies==reservedSupplies+waiting.Cost &&
                    f.Personnel==reservedPeople+waiting.Staff ? null : "Could not refund the waiting truck separately");
                yield return Click(mouse,hud.ControlCenter(Action.Buy,(int)Role.Hauler));
                Require(f.Queue.Count==2 && f.Queue[1].Waiting ? null : "Could not requeue the truck");
                var replacement=f.Queue[1];
                field.Act(Action.CancelProduction,waiting.Ticket);
                Require(f.Queue.Count==2 && f.Queue[1]==replacement && f.Supplies==reservedSupplies &&
                    f.Personnel==reservedPeople ? null : "A stale cancel button refunded the replacement order");
            }

            IEnumerable CheckOutpost(UnityEngine.InputSystem.Mouse mouse,Force f,Site post)
            {
                int infantry=game.Groups.Count;
                field.Rig.Inspect(post.Position,false);
                for (int i=0;i<45;i++) yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.Outpost,f.Sites.IndexOf(post)));
                Require(hud.Outpost==post && hud.Inset==0 ? null : "Outpost label did not open orders in the field");
                Require(!game.PostRequested(post,Role.Line) && f.Queue.Count==0 ? null : "Unrequested infantry order");
                foreach (var role in new[]{Role.Engineer,Role.Scout})
                {
                    var before=(f.Supplies,f.Personnel,f.Reserved);
                    yield return Click(mouse,hud.ControlCenter(Action.PostTeam,(int)role));
                    Require(game.PostRequested(post,role) ? null : $"Could not request {role} at the outpost");
                    yield return Click(mouse,hud.ControlCenter(Action.PostTeam,(int)role));
                    Require(!game.PostRequested(post,role) && f.Queue.Count==0 && (f.Supplies,f.Personnel,f.Reserved)==before ?
                        null : $"Cancelling the {role} watch left a request or reservation");
                }
                var infantryOrder=hud.ControlCenter(Action.PostTeam,(int)Role.Line);
                Point(mouse,infantryOrder);
                yield return null;
                Save(lens,target,"SiteOutpost");
                yield return Click(mouse,hud.ControlCenter(Action.PostTeam,(int)Role.Line));
                Require(game.PostRequested(post,Role.Line) && hud.HasPanelControl(Action.PostTeam,(int)Role.Mortar) &&
                    hud.HasPanelControl(Action.PostTeam,(int)Role.Guard) ? null : "Missing standing crew controls");
                for (int i=0;i<200 && f.Queue.Count==0;i++) game.Tick();
                Require(f.Queue.Count==1 && f.Queue[0].Outpost==post ? null : "No automatic infantry / "+game.PostStatus(post,Role.Line));
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"OutpostOrders");
                bool Arrived() => game.Groups.Count>infantry && game.Sections(1)[infantry].Role==Role.Line &&
                    System.Array.Exists(post.Host.Holders,p=>p!=null && p.Inside && p.Team==game.Sections(1)[infantry]);
                for (int i=0;i<2200 && !Arrived();i++) game.Tick();
                Require(Arrived() && f.Queue.Count==0 ? null : "The requested infantry never entered the outpost");
                Point(mouse,new Vector2(10,50));
                for (int i=0;i<300 && game.PostStatus(post,Role.Line)!="On duty";i++) game.Tick();
                Require(game.PostStatus(post,Role.Line)=="On duty"?null:"Infantry arrival never reported");
                for (int i=0;i<8;i++) yield return null;
                Require(hud.ControlCenter(Action.PostTeam,(int)Role.Line)==infantryOrder ?
                    null : "Adding the team locator shifted its order button");
                Save(lens,target,"OutpostStaffed");
                Require(post.Courier==null && game.Posted(post,PostDuty.Runner)==0 ? null : "A defender was sent for supplies");
                int active=f.Count;
                yield return Click(mouse,hud.ControlCenter(Action.HireRunner,0));
                Require(post.Courier!=null && f.Count==active && game.Posted(post,PostDuty.Runner)==1 ? null :
                    "Runner hire used a squad slot or failed to recruit a courier");
                for (int i=0;i<60*Production.TicksPerSecond && post.Runners.fetching==0;i++) game.Tick();
                Require(post.Runners.fetching>0 && f.Queue.Count==0 ? null :
                    $"Staffed outpost never sent a runner: stock {post.Ammo}/{post.Goal}, problem {post.Runners.problem}");
                for (int i=0;i<4;i++) yield return null;
                Require(hud.HasPanelControl(Action.LocateTeam,post.Courier.Team.Id) ? null : "No way to locate the runner");
                Save(lens,target,"OutpostRunners");
                for (int i=0;i<90*Production.TicksPerSecond && post.RunnerCarry==0;i++) game.Tick();
                int pack=post.RunnerCarry;
                Require(pack==Skirmish.RunnerLoad && post.RunnerStores==0 ? null :
                    $"Runner pickup {pack}, delivered {post.RunnerStores}, stock {post.Ammo}, state {post.Runners}");
                for (int i=0;i<4;i++) yield return null;
                Save(lens,target,"RunnerLoaded");
                for (int i=0;i<90*Production.TicksPerSecond && post.RunnerStores==0;i++) game.Tick();
                Require(post.RunnerStores==pack && post.RunnerCarry==0 && f.Count==active ? null :
                    $"Runner delivered {post.RunnerStores}/{pack}, carrying {post.RunnerCarry}, units {f.Count}/{active}");
                int received=game.Ticks, balance=post.Ammo;
                for (int i=0;i<3*Production.TicksPerSecond && post.ReportedAt<received;i++) game.Tick();
                Require(post.ReportedAt>=received && post.Reported==balance ? null :
                    $"Runner delivery {balance} at {received}, stock report {post.Reported} at {post.ReportedAt}");
                for (int i=0;i<4;i++) yield return null;
                Save(lens,target,"RunnerDelivered");
                foreach (var role in new[]{Role.Medic,Role.Mortar})
                {
                    yield return Click(mouse,hud.ControlCenter(Action.PostTeam,(int)role));
                    Require(game.PostRequested(post,role) && f.Queue.Exists(order=>order.Outpost==post && order.Role==role)
                        ? null : "Standing order failed / "+game.PostStatus(post,role));
                }
                Point(mouse,new Vector2(8,24));
                for (int i=0;i<4;i++) yield return null;
                Save(lens,target,"OutpostTeams");
                yield return CompactStation(lens,"WatchNarrow",Action.PostTeam,(int)Role.Guard);
                foreach (var role in new[]{Role.Mortar,Role.Medic})
                    yield return Click(mouse,hud.ControlCenter(Action.PostTeam,(int)role));
                Require(f.Queue.Count==0 ? null : "Turning off the watch left a purchase in the queue");
            }

            Vector2 Overhead(Vector2 p) => lens.WorldToScreenPoint(p.World(0));

            IEnumerable CheckDispatch()
            {
                var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                mouse.MakeCurrent();
                var f=game.Company;
                f.Supplies=1000;
                f.Personnel=60;
                foreach (var step in CheckRecruitment(mouse,f)) yield return step;
                var starter=game.Groups[2];
                foreach (var step in CheckTruckOrders(mouse,f,starter)) yield return step;
                int firstArrival=game.Groups.Count;
                foreach (var role in new[]{Role.Sniper,Role.Hauler})
                {
                    int before=game.Groups.Count;
                    var arrival=f.Queue[0];
                    for (int i=0;i<1200 && game.Groups.Count==before;i++) game.Tick();
                    Require(game.Groups.Count==before+1 ? null : "No arrival for "+role);
                    var team=game.Sections(1)[before];
                    var start=team.Position;
                    Require(team.Role==role && arrival.Main && start==arrival.Start(0) && team.Leader.Walking ? null :
                        $"{team.Role} at {start}, expected {role} entering at {arrival.Start(0)}, walking {team.Leader.Walking}");
                    for (int i=0;i<70;i++) game.Tick();
                    Require(Vector2.Dot(team.Position-start,arrival.Front)>2 ? null : "No entry movement for "+role);
                    field.Rig.Inspect(team.Position,false);
                    for (int i=0;i<45;i++) yield return null;
                    Save(lens,target,role==Role.Sniper?"MarchIn":"DriveIn");
                }
                // No recruitment click. The watch must order its own infantry and
                // keep the sniper pair available for a manual posting.
                if (!field.Paused) field.Act(Action.Pause);
                var post=game.Prebuild(Works.Outpost);
                foreach (var step in CheckOutpost(mouse,f,post)) yield return step;
                var sniper=game.Groups[firstArrival];
                var hauler=game.Groups[firstArrival+1];
                yield return Click(mouse,hud.ControlCenter(Action.MapLayer,(int)MapLayer.Control));
                Require(hud.ExpandedMap ? null : "Control map did not open");
                Save(lens,target,"ControlMap");
                var returnFromSupply=SteadyField(field);
                yield return Click(mouse,hud.ControlCenter(Action.MapLayer,(int)MapLayer.Supply));
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyOverview");
                var survey=SteadyField(field);
                yield return Click(mouse,hud.ControlCenter(Action.Menu));
                survey("Pause over Supply");
                yield return Click(mouse,hud.ControlCenter(Action.Options));
                survey("Settings over Supply");
                yield return Escape();
                yield return Escape();
                survey("Return to Supply");
                Require(hud.SupplyOpen && !field.Modal ? null : "Menu closed the supply chart");
                var center=hud.ControlCenter(Action.Map);
                var sample=center+new Vector2(131,0);
                float extent=Vector2.Distance(hud.ToMap(center),hud.ToMap(sample));
                Point(mouse,center,.1f);
                yield return null;
                survey("Scroll carried out of the Supply menu");
                Point(mouse,center,field.Rig.ReverseWheel ? 1 : -1);
                yield return null;
                Require(Vector2.Distance(hud.ToMap(center),hud.ToMap(sample))>extent ? null : "Fresh wheel missed Supply");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,0));
                Require(Vector2.Distance(hud.ToMap(Overhead(post.Position)),post.Position)<.05f?
                    null:"Supply map and field positions disagree");
                var mapKeys=UnityEngine.InputSystem.Keyboard.current;
                var fieldFocus=field.Rig.Focus;
                var mapCenter=hud.ToMap(center);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mapKeys,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
                for (int i=0;i<6;i++) yield return null;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mapKeys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return null;
                Require(hud.ToMap(center).x>mapCenter.x && field.Rig.Focus==fieldFocus?null:"Map pan moved the field camera");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,0));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyView,0));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyView,1));
                Save(lens,target,"SupplyLabels");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyView,0));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyView,1));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,-1));
                Require(Vector2.Distance(hud.ToMap(center),hud.ToMap(sample))>extent?null:"Supply zoom did not move the map");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,3));
                Require(Vector2.Distance(hud.ToMap(center),hud.ToMap(sample))>extent*2?null:"District locator did not zoom out");
                Save(lens,target,"SupplyDistrict");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,0));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,-1));
                var ground=hud.ToMap(center);
                var pan=center+new Vector2(245,-232);
                yield return Drag(mouse,pan,pan+new Vector2(-60,0));
                Require((ground-hud.ToMap(center)).sqrMagnitude>1?null:"Supply drag did not pan");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,0));
                Require(Mathf.Abs(Vector2.Distance(hud.ToMap(center),hud.ToMap(sample))-extent)<.01f?null:"Fit network failed");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyUnit,hauler.Id));
                yield return Click(mouse,hud.ControlCenter(Action.SupplySite,f.Sites.IndexOf(post)));
                Require(game.SupplyFor(hauler)==null?null:"Inspecting an outpost dispatched a truck");
                int postId=f.Sites.IndexOf(post);
                yield return Click(mouse,hud.ControlCenter(Action.Route,postId));
                Require(post.Priority==Urgency.Paused && !hud.HasPanelControl(Action.QuickSupply,0)?null:"Paused road still offered dispatch");
                yield return Click(mouse,hud.ControlCenter(Action.Route,postId));
                Require(post.Priority==Urgency.Normal?null:"Cannot resume road deliveries");
                yield return Click(mouse,hud.ControlCenter(Action.QuickSupply));
                Require(game.SupplyFor(hauler)?.Destination==post ? null : "Failed to assign truck to ring");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyMap");
                var assigned=game.SupplyFor(hauler);
                int assignedTicket=hauler.SupplyTicket;
                yield return Click(mouse,hud.ControlCenter(Action.EditSupply));
                Require(!hud.HasPanelControl(Action.QuickSupply,0)?null:"Replacing an unchanged route would lose delivery history");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyUnit,sniper.Id));
                Require(game.SupplyFor(hauler)==assigned?null:"Inspecting a route replaced its current assignment");
                yield return Click(mouse,hud.ControlCenter(Action.CancelSupply));
                Require(game.SupplyFor(hauler)==assigned?null:"Cancelling a draft detached the truck");
                yield return Click(mouse,hud.ControlCenter(Action.EditSupply));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyUnit,sniper.Id));
                yield return Click(mouse,hud.ControlCenter(Action.MapLayer,(int)MapLayer.Supply));
                Require(hud.HasPanelControl(Action.QuickSupply,0)?null:"Active Supply tab reset the draft");
                var empty=pan;
                while (empty.x>center.x && hud.Hit(empty,out _).action!=Action.Map) empty.x-=16;
                Point(mouse,empty,left:true);
                yield return null;
                Point(mouse,empty-Vector2.right*32,left:true);
                yield return null;
                Require(field.DraggingMap ? null : "Supply pan did not capture the draft map");
                yield return Escape();
                Point(mouse,empty);
                yield return null;
                Require(!field.DraggingMap && hud.SupplyOpen && hud.HasPanelControl(Action.QuickSupply,0) &&
                    game.SupplyFor(hauler)==assigned && field.Rig.Focus==fieldFocus ?
                    null : "Escaping a Supply pan discarded the reroute draft or moved the field");
                yield return Escape();
                Require(hud.SupplyOpen && game.SupplyFor(hauler)==assigned && hud.HasPanelControl(Action.EditSupply,0)
                    ?null:"Escape should discard only the route preview");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyView,2));
                Require(Vector2.Distance(hud.ToMap(center),hauler.Position)<.2f?null:"Follow missed the selected truck");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,0));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,-1));
                yield return Drag(mouse,Overhead(hauler.Position),pan);
                Require(game.SupplyFor(hauler)==assigned && !hud.HasPanelControl(Action.QuickSupply,0)?
                    null:"A missed drop changed the truck route");
                Point(mouse,hud.ControlCenter(Action.SupplyUnit,hauler.Id),0,true);
                yield return null;
                // Overlapping pins are displaced and linked back to their ground position.
                var recipient=hud.ControlCenter(Action.SupplyUnit,sniper.Id);
                Point(mouse,recipient,0,true);
                yield return null;
                yield return null;
                Save(lens,target,"SupplyDrag");
                Point(mouse,recipient);
                yield return null;
                yield return null;
                Require(game.SupplyFor(hauler)==assigned && hud.HasPanelControl(Action.QuickSupply,0)?
                    null:"A truck drop should preview its new assignment");
                Save(lens,target,"SupplyReroute");
                yield return Click(mouse,hud.ControlCenter(Action.QuickSupply));
                Require(game.SupplyFor(hauler)?.Target==sniper ? null : "Failed to resupply moving group");
                yield return ResizeSurvey(field,hud,mouse);
                var compactMap=CaptureBuffer(844,390);
                CaptureTarget(lens,compactMap);
                for (int i=0;i<5;i++) yield return null;
                Save(lens,compactMap,"SupplyNarrow");
                Require(Vector2.Distance(hud.ToMap(Overhead(post.Position)),post.Position)<.05f?
                    null:"Supply map shifted on resize");
                hud.RouteAction(Action.CancelSupply,assignedTicket);
                Require(game.SupplyFor(hauler)?.Target==sniper ? null : "Old Detach cancelled the replacement trip");
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.CancelSupply,hauler.SupplyTicket));
                Require(game.SupplyFor(hauler)==null ? null : "Failed to detach truck");
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mapKeys,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
                yield return null;
                CaptureTarget(lens,target);
                compactMap.Release();
                Destroy(compactMap);
                field.Act(Action.Chart);
                for (int i=0;i<5;i++) yield return null;
                returnFromSupply("Exit Supply while resizing with a held pan key");
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mapKeys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
                yield return null;

                foreach (var step in CheckPostDelivery(mouse,f,post,sniper,hauler,starter)) yield return step;
                foreach (var step in CheckSupplyFleet(mouse,f,post,sniper,hauler,center)) yield return step;
                Require(game.ResidentLog==null ? null : "Enemy dispatches exposed during play");
                game.DeclareWinner(1);
                for (int i=0;i<4;++i) yield return null;
                Require(field.Menu==Panel.Report && game.ResidentLog!=null ? null : "Missing after-action report");
                Save(lens,target,"DispatchReport");
            }

            IEnumerable CheckPostDelivery(UnityEngine.InputSystem.Mouse mouse,Force f,Site post,
                Group sniper,Group hauler,Group starter)
            {
                yield return Click(mouse,hud.ControlCenter(Action.Outpost,f.Sites.IndexOf(post)));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyPost,f.Sites.IndexOf(post)));
                var trip=game.SupplyFor(hauler);
                Require(!hud.ExpandedMap && trip?.Destination==post && game.SupplyFor(starter)==null ?
                    null : "One-click dispatch missed the post or took the held truck");
                Save(lens,target,"SupplySent");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyPost,f.Sites.IndexOf(post)));
                Require(hud.ExpandedMap && game.SupplyFor(hauler)==trip ?
                    null : "Inspecting the active route changed it");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyPreview");
                // A vehicle now has to drive around the ring to the unloading bay.
                for (int i=0;i<60*Production.TicksPerSecond && trip.Delivered==0;i++) game.Tick();
                Require(trip.Delivered>0 && post.Ammo>0?null:$"Assigned field truck did not supply the selected outpost: {trip.Status} at {game.Sections(1)[hauler.Id].Position} to {trip.Bay}, destination {post.Position}, pickup {trip.Source.Position}, stock {post.Ammo}/{post.Goal}, aboard {game.Sections(1)[hauler.Id].Reserve}");
                for (int i=0;i<100 && game.ReportedStores(post)<post.Goal;i++) game.Tick();
                Require(game.ReportedStores(post)>=post.Goal && trip.Delivered>0?null:"Stock report never reached Supply");
                for (int i=0;i<4;i++) yield return null;
                Save(lens,target,"SupplyDelivery");
                yield return Click(mouse,hud.ControlCenter(Action.PinLayer,(int)MapLayer.Supply));
                Require(!hud.ExpandedMap && hud.FieldLayer==MapLayer.Supply?null:"Failed to overlay supply on the field");
                Require(Mathf.Abs(lens.orthographicSize*2-field.Rig.Span)<.01f && lens.transform.forward.y>-.99f?
                    null:"Closing Supply left the camera overhead");
                Point(mouse,new Vector2(8,24));
                for (int i=0;i<8;i++) yield return null;
                var pinnedMap=hud.ControlCenter(Action.Map);
                Save(lens,target,"SupplyField");
                yield return Click(mouse,hud.ControlCenter(Action.PinLayer));
                Require(hud.FieldLayer==MapLayer.Field && hud.ControlCenter(Action.Map)==pinnedMap ?
                    null : "Unpinning supply failed or shifted the minimap");
                game.CancelSupply(hauler);
                yield return null;
                int issued=sniper.Issued;
                field.Act(Action.Group,sniper.Id);
                var point=hud.ControlCenter(Action.Outpost,f.Sites.IndexOf(post));
                Point(mouse,point);
                yield return null;
                yield return null;
                var right=new UnityEngine.InputSystem.LowLevel.MouseState { position=point };
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,right.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right));
                yield return null;
                Point(mouse,point);
                yield return null;
                Require(sniper.Issued>issued && sniper.Target==post.Host.Id ? null : "Right-click did not send the selected team to the post");
            }

            IEnumerable CheckSupplyFleet(UnityEngine.InputSystem.Mouse mouse,Force f,Site post,
                Group sniper,Group hauler,Vector2 center)
            {
                // A forward base contributes an automatic truck independently of the player fleet.
                var forward=game.Prebuild(Works.ForwardBase);
                Require(forward?.Run!=null?null:"No automatic supply truck at forward base");
                for (int i=0;i<500 && forward.Run.State!=Freight.Outbound;i++) game.Tick();
                Require(forward.Run.Destination==forward && forward.Run.Cargo>0 && forward.Run.State==Freight.Outbound?
                    null:"No automatic load left the yard");
                field.Act(Action.MapLayer,(int)MapLayer.Supply);
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.SupplySite,f.Sites.IndexOf(forward)));
                Require(game.SupplyFor(hauler)==null && game.ReportedStores(forward)==0?null:"Inspecting inbound freight credited it early");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyInbound");

                // Two trucks can have the same destination. The roster and
                // controls must still refer to the particular vehicle clicked.
                int secondId=game.Groups.Count;
                Require(game.Enqueue(Role.Hauler));
                for (int i=0;i<1300 && (game.Groups.Count==secondId || !game.CanHaul(game.Groups[secondId]));i++) game.Tick();
                Require(game.Groups.Count>secondId && game.CanHaul(game.Groups[secondId])?null:"Second truck did not arrive");
                var secondTruck=game.Groups[secondId];
                Require(game.AssignSupply(hauler,f.Sites[0],post));
                Require(game.AssignSupply(secondTruck,f.Sites[0],post));
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.SupplyStep,0));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyUnit,hauler.Id));
                Require(hud.HasPanelControl(Action.CancelSupply,hauler.SupplyTicket)?null:"First truck did not open");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyUnit,secondTruck.Id),sameFrame:true);
                Require(hud.HasPanelControl(Action.CancelSupply,secondTruck.SupplyTicket) &&
                    game.SupplyFor(hauler)?.Destination==post && game.SupplyFor(secondTruck)?.Destination==post
                    ? null : "Fast tap missed the second truck or changed a delivery");
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyFleet");
                yield return Click(mouse,hud.ControlCenter(Action.CancelSupply,secondTruck.SupplyTicket));
                Require(game.SupplyFor(secondTruck)==null && game.SupplyFor(hauler)?.Destination==post?
                    null:"Detaching one truck changed another line");
                // A truck only drives to a team that has reported a need. Any
                // team within reach of a stocked site refills itself every
                // half second, so walk the team clear of every site first,
                // then empty it: the truck gets a real drive to track.
                var shooters=game.Sections(1)[sniper.Id];
                var driver=game.Sections(1)[secondTruck.Id];
                int clear=game.Company.ResupplyReach+game.Company.TruckReach;
                bool Clear(Vector2 at)
                {
                    if (at.x<8 || at.y<8 || at.x>game.Map.Size.Width-8 || at.y>game.Map.Size.Height-8) return false;
                    foreach (var site in f.Sites) if (!site.Lost && (site.Position-at).magnitude<clear) return false;
                    return true;
                }
                var away=(post.Position-f.Sites[0].Position).normalized;
                Vector2? camp=null;
                for (int turn=0;turn<8 && camp==null;turn++)
                {
                    var dir=(Vector2)(Quaternion.Euler(0,0,turn*45)*away);
                    var at=post.Position+dir*(clear+30);
                    if (Clear(at) && game.Move(sniper,at)) camp=at;
                }
                Require(camp!=null?null:$"No open ground {clear+30} m from {post.Name} clear of every site");
                for (int i=0;i<120*Production.TicksPerSecond && (sniper.EnRoute || (shooters.Position-camp.Value).magnitude>12);i++) game.Tick();
                string Trip()
                {
                    var l=game.SupplyFor(secondTruck);
                    var (stock,capacity)=sniper.ReportedSupply;
                    return $"truck {l?.Stage}/{l?.Why} at {driver.Position} cargo {driver.Reserve}/{driver.Capacity}, pickup {l?.Source?.Name} {l?.Source?.Ammo}, "+
                        $"team at {shooters.Position} (camp {camp}) reported {stock}/{capacity} reserve {shooters.Reserve} en route {sniper.EnRoute}, "+
                        $"gap {(driver.Position-shooters.Position).magnitude:F1} m, tick {game.Ticks}";
                }
                Require(Clear(shooters.Position)?null:"Team never reached open ground: "+Trip());
                shooters.Reserve=0;
                foreach (var p in shooters.People) if (p!=null) p.Ammo=0;
                for (int i=0;i<30*Production.TicksPerSecond && !Group.LowSupply(sniper.ReportedSupply.stock,sniper.ReportedSupply.capacity);i++) game.Tick();
                Require(Group.LowSupply(sniper.ReportedSupply.stock,sniper.ReportedSupply.capacity)?null:"Emptied team never reported low stores: "+Trip());
                Require(game.AssignSupply(secondTruck,f.Sites[0],null,sniper));
                var setOff=driver.Position;
                for (int i=0;i<60*Production.TicksPerSecond && (driver.Position-setOff).magnitude<8;i++) game.Tick();
                Require((driver.Position-setOff).magnitude>=8?null:"Truck never set off for the emptied team: "+Trip());
                // Tracking needs at least the next 24 ticks of driving left.
                Require((driver.Position-shooters.Position).magnitude>game.Company.TruckReach+8?null:"Truck already beside the team before tracking: "+Trip());
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.SupplyUnit,secondTruck.Id));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyView,2));
                var tracked=hud.ToMap(center);
                var started=driver.Position;
                for (int i=0;i<24;i++) game.Tick();
                for (int i=0;i<3;i++) yield return null;
                float panned=Vector2.Distance(hud.ToMap(center),tracked),off=Vector2.Distance(hud.ToMap(center),field.View.Member(secondTruck,0).Ground());
                Require(panned>1 && off<.35f?
                    null:$"Tracking did not follow a moving field truck: view moved {panned:F2} m, {off:F2} m off the truck, truck drove {(driver.Position-started).magnitude:F1} m; "+Trip());
                Point(mouse,new Vector2(8,24));
                yield return null;
                Save(lens,target,"SupplyTracking");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyZoom,2));
                Require(hud.OverChart(Overhead(sniper.Position)) && hud.OverChart(Overhead(secondTruck.Position))?
                    null:"Trip framing left the truck or recipient outside the map");
                field.Act(Action.Chart);
                yield return null;
                Require(!hud.ExpandedMap ? null : "Supply map still open at match end");
                field.Act(Action.MapLayer,(int)MapLayer.Supply);
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.PinLayer,(int)MapLayer.Supply));
                var delivery=game.SupplyFor(secondTruck);
                Require(hud.FieldLayer==MapLayer.Supply && delivery?.Target==sniper &&
                    delivery.Stage==SupplyStage.Delivering && delivery.Delivered==0
                    ? null : "No active delivery on the field: "+Trip());
                yield return FirstLeg(secondTruck,mouse,"SupplyFirstLeg");
                field.Act(Action.Group,secondTruck.Id);
                for (int i=0;i<3;i++) yield return null;
                Require(field.First==secondTruck && hud.FieldLayer==MapLayer.Supply ? null : "Truck selection lost the overlay");
                Save(lens,target,"SupplyFirstLegSelected");
                field.Act(Action.PinLayer);
                // X belongs to the visible truck card, even with its recipient selected underneath.
                field.Act(Action.Group,sniper.Id);
                field.Act(Action.MapLayer,(int)MapLayer.Supply);
                yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.SupplyStep,0));
                yield return Click(mouse,hud.ControlCenter(Action.SupplyUnit,secondTruck.Id));
                int teamIssued=sniper.Issued,truckIssued=secondTruck.Issued,heldCargo=driver.Reserve;
                var otherRoute=game.SupplyFor(hauler);
                yield return Click(mouse,hud.ControlCenter(Action.SupplyStep,2));
                yield return PressKey(UnityEngine.InputSystem.Key.X);
                Require(hud.SupplyOpen && field.First==sniper && sniper.Issued==teamIssued && game.SupplyFor(secondTruck)==delivery
                    ? null : "Hold on a destination changed the field selection or its delivery");
                yield return Click(mouse,hud.ControlCenter(Action.SupplyStep,0));
                yield return PressKey(UnityEngine.InputSystem.Key.X);
                Require(hud.SupplyOpen && hud.HasPanelControl(Action.SupplyView,2) && field.First==sniper && sniper.Issued==teamIssued &&
                    secondTruck.Issued==truckIssued+1 && secondTruck.Order==Intent.Hold && game.SupplyFor(secondTruck)==null &&
                    driver.Reserve==heldCargo && game.SupplyFor(hauler)==otherRoute ? null : "Hold did not isolate the inspected truck");
                yield return Escape();
                yield return PressKey(UnityEngine.InputSystem.Key.X);
                Require(!hud.ExpandedMap && sniper.Issued==teamIssued+1 && sniper.Order==Intent.Hold && secondTruck.Issued==truckIssued+1
                    ? null : "Field Hold did not recover after closing Supply");
            }

            IEnumerable CheckService()
            {
                game.Company.Supplies=1000;
                game.Company.Personnel=60;
                int initialCount=game.Count;
                var input=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                yield return Click(input,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
                yield return PressKey(UnityEngine.InputSystem.Key.Digit2);
                yield return PressKey(UnityEngine.InputSystem.Key.Digit1);
                var orders=game.Company.Queue;
                field.Act(Action.Fleet,(int)Role.Hauler);
                Require(orders.Count==2 && orders[0].Role==Role.Ambulance && orders[1].Role==Role.Hauler &&
                    !orders[1].Fleet && !hud.HasPanelControl(Action.Fleet,(int)Role.Hauler) ?
                    null : "Support shortcuts or a stale convoy click changed the two field orders");
                yield return Click(input,hud.ControlCenter(Action.Delivery));
                yield return Click(input,hud.ControlCenter(Action.Fleet,(int)Role.Hauler));
                Require(orders.Count==3 && orders[2].Fleet && orders[2].Waiting && orders[2].Source==game.Sites[0] &&
                    game.Company.Reserved==2 ? null : "HQ upgrade displaced a field order or used a unit slot");
                yield return Click(input,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
                for (int i=0;i<20*56 && game.Count<initialCount+2;i++) game.Tick();
                if (game.Count!=initialCount+2 || game.Company.Queue.Count!=1)
                    throw new Exception($"FOB did not dispatch orders: {game.Count} groups, {string.Join(", ",game.Company.Queue.Select(item=>$"{item.Role}: left {item.Left} blocked {item.BlockedSince}"))}");
                field.Rig.Frame(game.Depot);
                for (int i=0;i<30;i++) yield return null;
                Save(lens,target,"SupportOrders");
                PressRight(input,hud.ControlCenter(Action.Buy,(int)Role.Hauler));
                yield return null;
                Point(input,new Vector2(690,430));
                yield return null;
                Require(orders.Count==1 && orders[0].Fleet ? null : "Truck card refunded the HQ upgrade");
                field.Act(Action.Tab,1);
                field.Act(Action.Blueprint,(int)Works.MGNest);
                yield return null;
                var keyboard=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
                float yaw=field.BuildYaw;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.R));
                yield return null;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState());
                for (int i=0;i<5;++i) yield return null;
                Require(field.Mode==Tool.Build && Mathf.Abs(Mathf.DeltaAngle(yaw,field.BuildYaw)-90)<.1f ? null : "Nest preview did not rotate");
                Save(lens,target,"Facing");
                field.Act(Action.Back);
                field.Act(Action.Tab,2);
                yield return null;
                Save(lens,target,"Specialists");
                yield return SiteOrders(field,hud,lens,target,input);
            }

            IEnumerable CheckDrone()
            {
                var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                // Keep the report and aircraft still while we compare the same
                // selection on the field, inset map and district map.
                IEnumerator Reach(Group selected,Vector2 center,float radius)
                {
                    var rig=field.Rig;
                    var role=selected.Role;
                    var button=role==Role.Mortar ? Action.AimMission : role==Role.Drone ? Action.FindDrone : Action.FindReport;
                    string outer=$"{radius:0} m";
                    string distance=role==Role.Mortar ? $"{Skirmish.MortarMinimum:0}–{outer}" : outer;
                    bool resume=!field.Paused;
                    if (resume) field.Act(Action.Pause);
                    // Measure the rig's own limit at this bearing and aspect.
                    rig.Frame(center,float.MaxValue);
                    float limit=rig.Span;
                    rig.Center(center,true);
                    field.Act(Action.Recruit);
                    yield return null;
                    Save(lens,target,role+"RangeEdge");
                    Require(field.First==selected && rig.Span<radius && hud.ShowsReach(distance,ReachSurface.Field) ?
                        null : $"{role} missing off-screen marker for {distance}");
                    Require(hud.HasPanelControl(Action.Map,0) && hud.ShowsReach(outer,ReachSurface.Map) ?
                        null : $"{role} minimap missing {outer}");
                    yield return CompactSupport(hud,lens,target,button,role+"RangeCompact",outer);
                    field.Act(Action.Chart);
                    yield return null;
                    Save(lens,target,role+"RangeChart");
                    Require(hud.ExpandedMap && hud.ShowsReach(distance,ReachSurface.Legend) ?
                        null : $"{role} map legend missing {distance}");
                    Require(hud.ShowsReach(distance,ReachSurface.Map) ? null : $"{role} district map missing {distance}");
                    field.Act(Action.Chart);
                    rig.Center(game.Map.Size.Mirror(center),true);
                    yield return null;
                    // Only Find drone fits the view in play. Use the same fit
                    // for the other field captures without changing F's meaning.
                    if (role==Role.Drone) field.Act(Action.FindDrone);
                    else rig.Frame(center,hud.SupportSpan(radius));
                    yield return null;
                    for (int i=0;i<90 && rig.Gliding;i++) yield return null;
                    Save(lens,target,role+"Range");
                    Require(!hud.ExpandedMap && hud.ShowsReach(distance,ReachSurface.Card) ? null : $"{role} card missing {distance}");
                    Require(hud.ShowsReach(distance,ReachSurface.Field) ? null : $"{role} field missing {distance}");
                    Require(Vector2.Distance(rig.Focus,center)<1 ? null : $"{role} focus {rig.Focus} missed {center}");
                    float minimum=Mathf.Min(2*radius,limit);
                    Require(!rig.Gliding && rig.Span>=minimum-.01f && rig.Span<=limit+.01f ?
                        null : $"{role} focus span {rig.Span} outside {minimum}–{limit} for {distance}");
                    Point(mouse,hud.ControlCenter(button));
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Require(hud.ShowsReach(distance,ReachSurface.Tooltip) ? null : $"{role} {button} tooltip missing {distance}");
                    Point(mouse,new Vector2(target.width,target.height)*.5f);
                    if (resume) field.Act(Action.Pause);
                }

                var origin=game.Map.Layout.home+Vector2.right*25;
                var team=game.StageCheck(1,Role.Drone,origin);
                var group=game.Groups[team.Id];
                field.Rig.Frame(origin);
                for (int i=0;i<300 && !group.Scouting;i++) yield return null;
                Require(group.Scouting && game.DronePose(group,1,out _) ? null : "Drone did not launch");
                game.StageCheck(-1,Role.Hauler,team.DronePoint);
                for (int i=0;i<140 && !team.LastDroneReport.HasValue;i++) game.Tick();
                Require(team.LastDroneReport is Sighting seen && seen.Shape==Role.Hauler ? null : "Missing drone report");
                field.Act(Action.Group,team.Id);
                field.Act(Action.Chart);
                for (int i=0;i<12;i++) yield return null;
                Require(hud.ExpandedMap ? null : "Drone chart stayed closed");
                Save(lens,target,"DroneChart");
                field.Act(Action.Chart);
                for (int i=0;i<4;i++) yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.FindDrone));
                for (int i=0;i<12;i++) yield return null;
                Require(game.DronePose(group,1,out var air) ? null : "Lost flight while opening chart");
                Save(lens,target,"DroneStatus");
                yield return CompactSupport(hud,lens,target,Action.FindDrone,"DroneCompact");
                Require(hud.SupportPoint(group)==team.LastDroneReport?.Position ? null : "Drone report moved");
                Point(mouse,new Vector2(780,380));
                for (int i=0;i<45;i++) yield return null;
                Require(field.Rig.Span>VehicleLibrary.DroneRadius && game.DronePose(group,1,out air) &&
                    Vector2.Distance(air.Ground(),field.Rig.Focus)<30 ? null : "Find drone lost the patrol");
                Save(lens,target,"DronePatrol");
                var cameraHome=lens.transform.position;
                float span=lens.orthographicSize;
                lens.transform.position=air-lens.transform.forward*40;
                lens.orthographicSize=5;
                Save(lens,target,"DroneFlight");
                lens.orthographicSize=span;
                lens.transform.position=cameraHome;
                yield return Reach(group,air.Ground(),VehicleLibrary.DroneRadius);
                var pilot=team.Position;
                var command=group.Issued;
                var watch=pilot+Vector2.right*125;
                yield return Click(mouse,hud.ControlCenter(Action.Patrol));
                yield return Click(mouse,OnChart(pilot+Vector2.right*240));
                Require(field.Mode==Tool.Patrol && team.DroneTask==Patrol.Local ? null : "Invalid patrol consumed the order");
                yield return PressKey(UnityEngine.InputSystem.Key.M);
                Point(mouse,OnChart(watch));
                yield return null;
                Require(hud.ExpandedMap && field.Mode==Tool.Patrol ? null : "Map cancelled patrol");
                Save(lens,target,"DroneOrbitOrder");
                yield return Click(mouse,OnChart(watch));
                Require(field.Mode==Tool.Select && team.DroneTask==Patrol.Orbit &&
                    Vector2.Distance(team.PatrolCenter,watch)<4 ? null : "Orbit missed the marked point");
                yield return PressKey(UnityEngine.InputSystem.Key.U);
                yield return TapWithKeys(OnChart(watch),UnityEngine.InputSystem.Key.LeftShift);
                Require(team.DroneTask==Patrol.Hover && group.Issued==command && team.Position==pilot ?
                    null : "Hover failed or moved the crew");
                for (int i=0;i<260 && team.DronePoint!=team.PatrolCenter;i++) game.Tick();
                Require(team.DronePoint==team.PatrolCenter && group.Scouting ? null : "Drone missed hover");
                yield return null;
                Save(lens,target,"DroneWatch");
                Require(game.Move(group,game.Map.Yard) ? null : "Drone team refused movement");
                for (int i=0;i<60 && group.Scouting;i++) yield return null;
                Require(!group.Scouting ? null : "Drone kept scouting after recall");

                var crew=game.StageCheck(1,Role.Mortar,origin+Vector2.up*20);
                var battery=game.Groups[crew.Id];
                var point=crew.Position+Vector2.right*190;
                for (int i=0;i<50 && battery.ReportedAt<0;i++) game.Tick();
                field.Act(Action.Group,crew.Id);
                field.Rig.Frame(crew.Position,120);
                for (int i=0;i<5;i++) yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.MapLayer));
                Require(hud.ExpandedMap ? null : "Show range did not open map");
                field.Act(Action.Chart);
                for (int i=0;i<5;i++) yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.AimMission));
                Require(field.Mode==Tool.AimMission ? null : "Target control failed");
                Vector2 Ground(Vector2 p) => lens.WorldToScreenPoint(p.World(game.Map.Natural(p)));
                yield return Click(mouse,Ground(crew.Position+Vector2.right*18));
                Require(!hud.SupportPoint(battery).HasValue ? null : "Invalid point accepted");
                Require(field.Mode==Tool.AimMission ? null : "Invalid point forced a restart");
                Vector2 OnChart(Vector2 worldPoint) => hud.ChartPixel(worldPoint);
                var aiming=SteadyField(field);
                yield return Click(mouse,OnChart(crew.Position));
                Require(field.Mode==Tool.AimMission && !hud.SupportPoint(battery).HasValue && !field.DraggingMap ?
                    null : "A close minimap target consumed the mission or started a map drag");
                yield return PressKey(UnityEngine.InputSystem.Key.M);
                Require(hud.ExpandedMap && field.Mode==Tool.AimMission ? null : "M cancelled mortar targeting");
                yield return PressKey(UnityEngine.InputSystem.Key.M);
                Require(!hud.ExpandedMap && field.Mode==Tool.AimMission ? null : "Closing the map lost mortar targeting");
                aiming("Mortar minimap and district map");
                field.Rig.Frame((crew.Position+point)*.5f,218);
                Point(mouse,Ground(point));
                for (int i=0;i<6;i++) yield return null;
                Save(lens,target,"SupportRange");
                yield return PressKey(UnityEngine.InputSystem.Key.M);
                // Aim off the scroll anchor and click while the zoom is still moving.
                Point(mouse,OnChart(point+Vector2.right*90),field.Rig.ReverseWheel ? -2 : 2);
                yield return null;
                Require(hud.ZoomedDistrict ? null : "Targeting blocked chart zoom");
                var atPoint=OnChart(point);
                Point(mouse,atPoint,left:true);
                yield return null;
                Point(mouse,atPoint);
                yield return null;
                Require(!hud.ExpandedMap && field.Mode==Tool.Select ? null : "Successful map order left targeting open");
                for (int i=0;i<5;i++) yield return null;
                Require(hud.SupportPoint(battery) is Vector2 assigned && Vector2.Distance(assigned,point)<4 ?
                    null : "Missing ordered point");
                yield return CompactSupport(hud,lens,target,Action.FindReport,"SupportCompact");
                field.Act(Action.Chart);
                for (int i=0;i<5;i++) yield return null;
                Save(lens,target,"SupportChart");
                field.Act(Action.Chart);
                for (int i=0;i<5;i++) yield return null;
                yield return Click(mouse,hud.ControlCenter(Action.FindReport));
                Point(mouse,new Vector2(780,380));
                for (int i=0;i<80;i++) yield return null;
                Require(Vector2.Distance(field.Rig.Focus,point)<10 ? null : "Find target missed its point");
                Save(lens,target,"SupportTarget");
                yield return Reach(battery,battery.Position,Skirmish.MortarMaximum);
                foreach (var role in new[]{Role.Sniper,Role.AntiArmor})
                {
                    // Use separate clearings so the previous contact cannot
                    // interrupt the next team's first report.
                    Vector2 Clearing()
                    {
                        for (int r=36;r<180;r+=4)
                        for (int i=0;i<48;i++)
                        {
                            float a=i*Mathf.PI/24;
                            var q=origin+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r;
                            var other=q+Vector2.right*22;
                            if (!game.Map.ClearPlot(q,4) || !game.Map.ClearPlot(other,4) ||
                                !game.Map.ClearView(q,1.2f,other,1.2f)) continue;
                            bool busy=false;
                            foreach (var p in game.People)
                                if ((p.Position-q).sqrMagnitude<36*36 || (p.Position-other).sqrMagnitude<36*36)
                                { busy=true; break; }
                            if (!busy) return q;
                        }
                        throw new Exception("No clear position for "+role);
                    }
                    var pair=game.StageCheck(1,role,Clearing());
                    var contact=game.StageCheck(-1,role==Role.Sniper?Role.Guard:game.Rival.LightTransport,pair.Position+Vector2.right*22);
                    foreach (var member in contact.People) member.NextRound=int.MaxValue;
                    // Selection and the report link arrive on separate updates.
                    // Exercise both states without assuming a particular arrival frame.
                    var unit=game.Groups[pair.Id];
                    for (int i=0;i<120 && unit.ReportedAt<0;i++) game.Tick();
                    field.Act(Action.Group,pair.Id);
                    Require(field.First==unit ? null : "Could not select "+role);
                    field.Rig.Frame(pair.Position,role==Role.Sniper?306:186);
                    for (int i=0;i<300;i++)
                    {
                        yield return null;
                        if (i>=4 && hud.SupportPoint(unit).HasValue) break;
                    }
                    Canvas.ForceUpdateCanvases();
                    Require(hud.SupportPoint(unit).HasValue ? null : "No current report for "+role);
                    Require(hud.HasPanelControl(Action.FindReport,0) ? null : "No report control for "+role);
                    Require(hud.ReportProtected(hud.SupportPoint(unit).Value) ? null :
                        "Minimap left the "+role+" report open to field tooltips");
                    Save(lens,target,role+"Support");
                    if (role==Role.Sniper) yield return Reach(unit,unit.Reports[0].Position,pair.People[0].Range);
                    else
                    {
                        // Change priority between reports, before the next personal scan.
                        var truck=game.StageCheck(-1,Role.Hauler,pair.Position+Vector2.right*11).Leader;
                        game.Tick();
                        var previous=hud.SupportPoint(unit);
                        Require(previous.HasValue && unit.Reports[0].Direct?.Key==contact.Leader.Key
                            ? null : "Last launcher report missing before retargeting");
                        // At 145 m only the gunner can engage infantry. Keep the live team untouched.
                        var gun=pair.People[1];
                        var foot=new Sighting(-1,game.Ticks,"Patrol",gun.Position+Vector2.right*145,Vector2.left,Role.Line);
                        var observer=new Person(gun.Name,pair,gun.Position,gun.Key,gun.Slot) {
                            Heard=foot, Seen=new Sighting(foot.Key,game.Ticks-5*Production.TicksPerSecond,"Earlier",foot.Position,foot.Facing,Role.Line)
                        };
                        var sample=new Group(unit.Id,unit.Call,role,unit.Party,0) { People=unit.Reports.ToArray() };
                        string InfantryStatus()
                        {
                            sample.People[1]=new PersonReport(observer,game.Ticks);
                            return hud.FireStatus(sample,foot.Key,foot.Stats,foot.Position);
                        }
                        Require(InfantryStatus()=="Escorts only  /  No direct sighting reported" ?
                            null : "Shared contact refreshed the gunner's expired sighting");
                        observer.Seen=foot;
                        Require(InfantryStatus()=="Escorts only  /  Awaiting aim" ?
                            null : "Gunner's own sighting missed or credited to the launcher");
                        Require(field.Order(new(Request.ForceTarget,value:truck.Key){Teams=new(){unit}}).Error);
                        Require(!hud.SupportPoint(unit).HasValue ? null : "Marked truck linked to the previous vehicle");
                        Require(hud.FireStatus(unit,truck.Key,truck.Team.Stats,truck.Position)=="No direct sighting reported" ?
                            null : "Previous vehicle's aim carried over to the truck");
                        game.Stop(unit);
                        Require(pair.ForcedTarget?.Key==truck.Key && !hud.SupportPoint(unit).HasValue ?
                            null : "Halting movement cleared the marked truck");
                        Require(field.Order(new(Request.FireAtWill){Teams=new(){unit}}).Error);
                        Require(hud.SupportPoint(unit)==previous &&
                            hud.FireStatus(unit,contact.Leader.Key,contact.Stats,previous.Value)=="Tracking" ?
                            null : "Clearing priority lost the launcher report");
                    }
                }
                var armor=game.StageCheck(1,Role.Tank,origin+new Vector2(0,18));
                var tankCard=game.Groups[armor.Id];
                field.Act(Action.Group,armor.Id);
                field.Act(Action.ToggleUnit);
                field.Rig.Frame(armor.Position,96);
                for (int i=0;i<10;i++) yield return null;
                Require(field.First==tankCard && tankCard.People[0].BlastAmmo>0 &&
                    tankCard.People[0].Ammo>tankCard.People[0].BlastAmmo &&
                    hud.HasPanelControl(Action.SupplyGroup,tankCard.Id) ? null : "No reported rounds or tank service control");
                Save(lens,target,"ArmorLoad");
                yield return CompactSupport(hud,lens,target,Action.ToggleUnit,"ArmorCompact");
                if (!field.Paused) field.Act(Action.Pause);
                foreach (var role in new[]{Role.Hauler,Role.Line})
                {
                    bool truck=role==Role.Hauler;
                    var axis=field.Rig.Right;
                    // Keep both pilots outside the previous firefight. Taking cover interrupts guidance.
                    var site=game.OpenField(axis,q=>q.y<160 && !game.ProtectedYard(game.Own,q) &&
                        game.Map.ClearPlot(q-axis*32,6) && game.Map.ClearView(q-axis*32,2,q,2) &&
                        game.People.All(p=>(q-p.Position).sqrMagnitude>240*240),district:true);
                    var operators=game.StageCheck(1,Role.Drone,site-axis*32);
                    operators.HoldFire=true;
                    var pilots=game.Groups[operators.Id];
                    for (int i=0;i<120 && !pilots.Scouting;i++) game.Tick();
                    Require(game.SetPatrol(pilots,operators.Position,true));
                    for (int i=0;i<80 && operators.DronePoint!=operators.PatrolCenter;i++) game.Tick();
                    var victim=game.StageCheck(-1,role,site);
                    victim.HoldFire=true;
                    if (truck) game.StageCheck(1,Role.Hauler,site+axis*16);
                    for (int i=0;i<5;i++) game.Tick();
                    field.Act(Action.Group,operators.Id);
                    field.Rig.Frame(site-axis*6,55);
                    game.Own.Supplies=Skirmish.DivePrice;
                    for (int i=0;i<6;i++) yield return null;
                    if (truck) yield return CompactSupport(hud,lens,target,Action.DroneStrike,"DroneDiveCompact");
                    var start=operators.Position;
                    int order=pilots.Issued;
                    yield return Click(mouse,hud.ControlCenter(Action.DroneStrike));
                    yield return Click(mouse,OnChart(game.Map.Size.Center));
                    Require(field.Mode==Tool.DroneStrike && pilots.Scouting && game.Own.Supplies==Skirmish.DivePrice ?
                        null : "Empty map tap spent the drone or ended targeting");
                    yield return PressKey(UnityEngine.InputSystem.Key.Escape);
                    Require(field.Mode==Tool.Select && pilots.Scouting ? null : "Could not cancel dive");
                    yield return Click(mouse,hud.ControlCenter(Action.DroneStrike));
                    if (truck) yield return PressKey(UnityEngine.InputSystem.Key.M);
                    var pick=truck ? OnChart(victim.Leader.Position) : Ground(victim.Leader.Position);
                    Point(mouse,pick);
                    yield return null;
                    int chosen=hud.DiveTarget(out _);
                    Require(victim.People.Any(p=>p.Key==chosen) && game.DiveError(pilots,chosen,out bool near)==null &&
                        near==truck ? null : $"Dive failed to pick {role} or show proximity warning, picked {chosen}");
                    Save(lens,target,truck ? "DroneDiveMap" : "DroneDiveTarget");
                    yield return Click(mouse,pick);
                    Require(operators.DroneTarget==chosen && pilots.FlightState==DroneState.Diving &&
                        pilots.Issued==order && game.Own.Supplies==0 ? null : "Dive did not commit to selected contact");
                    if (hud.ExpandedMap) field.Act(Action.Chart);
                    Point(mouse,lens.pixelRect.center+Vector2.right*240);
                    var selected=victim.People.First(p=>p.Key==chosen);
                    var aim=selected.Position;
                    for (int i=0;i<100 && pilots.FlightState==DroneState.Diving;i++)
                    {
                        aim=selected.Position;
                        game.Tick();
                        yield return null;
                        Require(pilots.FlightState!=DroneState.Diving || operators.DroneTarget==chosen ?
                            null : $"Lost {role} in open ground, operator {operators.Position}, available {operators.CanScout(game.Ticks)}");
                        if (i==24 && truck) Save(lens,target,"DroneDive");
                        if (i==25) field.Rig.Frame(site,truck ? 36 : 26);
                    }
                    // This target is stationary until impact. Knockdown can move a soldier even if fragments miss.
                    bool landed=game.Shells.Any(s=>s.Source==Role.Drone && s.Side==operators.Side &&
                        s.Burst && s.Tick==game.Ticks && s.Landing.Ground()==aim);
                    bool hit=truck ? selected.Injuries>0 : selected.Blast.Tick==game.Ticks && selected.Blast.Push>0;
                    string result=$"Dive on {role} at {game.Ticks}: aim {aim}, burst {operators.DronePoint}, " +
                        $"contact {landed}, damage {selected.Injuries}, impulse {selected.Blast.Push} at {selected.Blast.Tick}";
                    Debug.Log(result);
                    Require(landed && hit ? null : result);
                    for (int i=0;i<4;i++) { game.Tick(); yield return null; }
                    Save(lens,target,truck ? "DroneDiveImpact" : "DroneDiveInfantry");
                    Require(pilots.FlightState==DroneState.Refitting && !game.DronePose(pilots,1,out _) ?
                        null : $"After diving on {role}, drone was {pilots.FlightState} at {operators.DronePoint}");
                    Require(operators.Position==start && pilots.Issued==order ?
                        null : $"Diving on {role} displaced pilots from {start} to {operators.Position}, order {order}/{pilots.Issued}");
                }
                yield return AirReview(field,hud,lens,target,mouse);
            }

            IEnumerable CheckOverview()
            {
                while (game.Inbound.Deliveries<5) game.Tick();
                game.Prebuild(Works.Bunkhouse);
                // The full display roster exceeds the convoy's two-squad reserve.
                var roster=new[]{Role.Line,Role.Line,Role.Medic,game.Company.LightTransport};
                game.Company.Personnel=roster.Sum(role=>Profile.Roster[(int)role].Personnel);
                foreach (Role type in roster)
                {
                    string problem=game.Deploy(type,out var group);
                    if(problem!=null) throw new Exception(problem);
                    game.Move(group,new Vector2(107+group.Id*10,125+group.Id*6));
                }
                field.Rig.Overview();
                for(int i=0;i<120;i++) game.Tick();
                for(int i=0;i<20;i++) yield return null;
                Save(lens,target,"Overview");
                yield return Sample("Overview",game.Count);
                Save(lens,target,"OverviewSettled");
                field.Act(Action.Chart);
                yield return null;
                if (Flag("-map-cost")) yield return MapCost(field,hud,"open");
                Save(lens,target,"DispatchMap");
                var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                var moving=game.Groups.First(g=>g.ActiveOrder && g.Course.Count>0 && g!=field.First);
                var selected=field.First;
                int issued=moving.Issued;
                var entry=hud.ControlCenter(Action.Group,moving.Id);
                Require(!hud.OverChart(entry) && hud.Hit(entry,out _)==(Action.Group,moving.Id) ? null : "No map roster shortcut for moving squad");
                Point(mouse,entry);
                yield return null;
                yield return null;
                Save(lens,target,"MapRoute");
                Require(field.First==selected && moving.Issued==issued ? null : "Hovering a route changed the selection or orders");
                yield return Click(mouse,entry);
                Point(mouse,hud.ControlCenter(Action.Map));
                yield return null;
                yield return null;
                Save(lens,target,"MapRange");
                Require(hud.ExpandedMap && field.First==moving && moving.Issued==issued ? null : "Map selection closed the chart or issued an order");
                yield return DistrictZoom(field,hud,lens,target,mouse);
                Require(field.First==moving && moving.Issued==issued ? null : "Navigating the map changed squad orders");
                field.Act(Action.Chart);
                field.Act(Action.Group,game.Groups.First(g=>g.Role==Role.Line).Id);
                field.Rig.Frame(game.Map.Size.Center);
                for(int i=0;i<15;i++) yield return null;
                Require(!field.Rig.Covered && lens.cullingMask!=0 ? null : "Closing the district hid the field camera");
                yield return Sample("Market",game.Count);
                Save(lens,target,"FullHUD");
                var line=field.First;
                var other=game.OwnGroups.Where(g=>g!=line && game.CanOrder(g))
                    .OrderByDescending(g=>(g.Position-line.Position).sqrMagnitude).First();
                var orders=(line.Issued,other.Issued);
                var original=(field.Rig.Focus,field.Rig.Span);
                yield return PressKey(Key.LeftCtrl,Key.Digit9);
                field.Act(Action.Group,other.Id);
                yield return PressKey(Key.LeftMeta,Key.LeftShift,Key.Digit9);
                yield return PressKey(Key.Digit9);
                Require(field.Selection.SequenceEqual(new[]{line,other}) ? null : "Saved group lost its original or appended squad");
                yield return PressKey(Key.Digit9);
                for (int i=0;i<30 && field.Rig.Gliding;i++) field.Rig.Steer(.05f,default);
                yield return null;
                foreach (var g in new[]{line,other})
                {
                    var screen=lens.WorldToViewportPoint(g.Position.World(game.Map.Elevation(g.Position)));
                    Require(screen.z>0 && screen.x>0 && screen.x<1 && screen.y>0 && screen.y<1 ?
                        null : $"Double-tap left {g.Call} out of view at {screen}");
                }
                Require(orders==(line.Issued,other.Issued) ? null : "Group shortcuts issued orders");
                Save(lens,target,"ControlGroup");
                field.Act(Action.Group,line.Id);
                field.Rig.Frame(original.Focus,original.Span);
                yield return null;
                yield return CompactRoster(field,hud,lens,target);
            }
        }

        internal static IEnumerator ZoomStreet(FieldGame field,UnityEngine.InputSystem.Mouse mouse,Vector2 cursor)
        {
            for (int i=0;i<5;i++)
            {
                Point(mouse,cursor,field.Rig.ReverseWheel ? -3 : 3);
                yield return null;
            }
            Point(mouse,cursor);
            for (int i=0;i<30;i++) yield return null;
        }

        static IEnumerator DistrictZoom(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,UnityEngine.InputSystem.Mouse mouse)
        {
            var center=hud.ControlCenter(Action.Map);
            var cursor=center+new Vector2(26,-12);
            var anchor=hud.ToMap(cursor);
            float width=Vector2.Distance(anchor,hud.ToMap(center));
            var focus=field.Rig.Focus;
            float span=field.Rig.Span;
            yield return ZoomStreet(field,mouse,cursor);
            Require(hud.ZoomedDistrict && Vector2.Distance(hud.ToMap(cursor),hud.ToMap(center))<width*.3f ?
                null : "Wheel did not reach street detail");
            Require(field.Prefs.Anchor.Enabled || Vector2.Distance(hud.ToMap(cursor),anchor)<.1f ?
                null : $"Zoom moved the district point at {cursor} from {anchor} to {hud.ToMap(cursor)}");
            var point=hud.ToMap(center);
            var market=field.Game.Map.Structures.First(b=>b.Model=="GrandBazaar");
            var roof=hud.ChartPixel(market.Center);
            Point(mouse,roof);
            yield return null;
            yield return null;
            Require(market.Contains(hud.ToMap(roof)) && hud.ChartHint?.Contains(market.Name)==true ?
                null : $"Hover at {roof} missed {market.Name}, showed {hud.ChartHint}");
            Save(lens,target,"MapStreet");
            if (Flag("-map-cost")) yield return MapCost(field,hud,"street");
            var delta=new Vector2(110,40);
            yield return Drag(mouse,center,center+delta);
            Require(Vector2.Distance(hud.ToMap(center+delta),point)<.15f ? null : "Map drag lost its street");
            point=hud.ToMap(center);
            yield return Click(mouse,hud.ControlCenter(Action.MapLayer,(int)MapLayer.Control));
            Require(Vector2.Distance(hud.ToMap(center),point)<.15f ? null : "Control lost the zoomed map");
            Save(lens,target,"ControlStreet");
            if (Flag("-map-cost"))
            {
                yield return MapCost(field,hud,"control");
                yield return MapCost(field,hud,"pan",mouse);
                Require(Vector2.Distance(hud.ToMap(center),point)<.15f ? null : "Round trip pan moved the district");
            }
            var jump=hud.ControlCenter(Action.MapInset)-hud.InsetSize*.25f;
            var streetScale=Vector2.Distance(hud.ToMap(cursor),hud.ToMap(center));
            yield return Click(mouse,jump);
            Require(hud.ZoomedDistrict && Vector2.Distance(hud.ToMap(center),field.Game.Map.Size.Center*.5f)<4 &&
                Mathf.Abs(Vector2.Distance(hud.ToMap(cursor),hud.ToMap(center))-streetScale)<.05f ?
                null : $"District inset landed at {hud.ToMap(center)} or lost zoom");
            Save(lens,target,"MapJump");
            yield return PressKey(UnityEngine.InputSystem.Key.Minus);
            Require(Vector2.Distance(hud.ToMap(cursor),hud.ToMap(center))>width*.125f && field.Rig.Focus==focus && field.Rig.Span==span ?
                null : "Map keys missed the chart or moved the battlefield underneath");
            yield return Click(mouse,hud.ControlCenter(Action.Overview));
            Require(hud.ExpandedMap && !hud.ZoomedDistrict && !hud.HasPanelControl(Action.MapInset,0) &&
                Vector2.Distance(hud.ToMap(cursor),anchor)<.1f ?
                null : "Fit district did not recover the full map");
        }

        // The field keeps running behind the map. Count its work separately from the canvas.
        static IEnumerator MapCost(FieldGame field,FieldHud hud,string name,UnityEngine.InputSystem.Mouse mouse=null)
        {
            const int count=120;
            var draw=new double[count];
            var world=new double[count];
            var wall=new double[count];
            var center=hud.ControlCenter(Action.Map);
            int peak=0;
            double first=hud.BuildMs;
            for (int i=0;i<count;i++)
            {
                if (mouse!=null) Point(mouse,center+Vector2.right*(2*Mathf.Min(i,count-1-i)),middle:true);
                double start=Time.realtimeSinceStartupAsDouble;
                yield return null;
                wall[i]=(Time.realtimeSinceStartupAsDouble-start)*1000;
                draw[i]=hud.BuildMs;
                world[i]=field.FieldMs+field.MarksMs;
                peak=Math.Max(peak,hud.ChartQuads);
            }
            if (mouse!=null) { Point(mouse,center); yield return null; }
            string Stats(double[] data)
            {
                Array.Sort(data);
                return $"{data[count/2]:F3}/{data[count*95/100]:F3}";
            }
            Debug.Log($"CHART {name} first {first:F3} ms, p50/p95 HUD {Stats(draw)}, field {Stats(world)}, wall {Stats(wall)}, peak {peak} quads, paused {field.Paused}");
        }

        static IEnumerator Sample(string view,int units)
        {
            var frames=new double[240];
            for(int i=0;i<frames.Length;++i)
            {
                double start=Time.realtimeSinceStartupAsDouble;
                yield return null;
                frames[i]=(Time.realtimeSinceStartupAsDouble-start)*1000;
            }
            Array.Sort(frames);
            Debug.Log($"{view}: {units} units, wall time p50 {frames[120]:F2}ms p95 {frames[228]:F2}ms p99 {frames[237]:F2}ms");
        }

        // A mid-game company built through the same calls the player makes,
        // then four camera passes over a live operation. Identical across builds.
        static IEnumerator Bench(FieldGame field)
        {
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            var game=field.Game;
            var home=game.Map.Layout.home;
            var company=game.StageBench();
            int people=0;
            foreach (var g in game.Groups) people+=g.People.Length;
            Debug.Log($"BENCH company groups={game.Groups.Count} people={people} cuts={game.Map.Cuts.Count} sim={game.Seconds:F0}s");
            Debug.Log("BENCH sim "+game.Measure(1200));
            var stress=new Skirmish(game.Map.Layout);
            int crowd=stress.StageStress(12);
            Debug.Log($"BENCH stress people={crowd} "+stress.Measure(2400));

            var lead=company[0];
            field.Act(Action.Group,lead.Id);
            Vector2 Lead() => game.FriendlyMotion(lead,0,1).Position;
            var market=game.Map.Size.Center;
            string variant=Value("-bench-variant");
            if (variant!=null)
            {
                Variant(variant);
                yield return Phase("field:"+variant,field,() => field.Rig.Frame(home),t => field.Rig.Center(Vector2.Lerp(home,market+new Vector2(30,10),t)));
                yield break;
            }
            yield return Phase("ground",field,() => field.Rig.Inspect(Lead(),false),t => field.Rig.Center(Lead()));
            yield return Phase("field",field,() => field.Rig.Frame(home),t => field.Rig.Center(Vector2.Lerp(home,market+new Vector2(30,10),t)));
            yield return Phase("district",field,() => field.Rig.Overview(),t => { });
            field.Act(Action.Speed);
            yield return Phase("field4x",field,() => field.Rig.Frame(Lead()),t => field.Rig.Center(Lead()));
        }

        // -siltline-hitch: the camera tour a player makes in the first minutes,
        // in a window at real frame pacing (-batchmode draws nothing real, so it
        // only proves the tour runs). Every frame over
        // 25 ms is logged with the engine markers that ran in it (development
        // builds), and each leg reports its count and worst frame. The tour
        // crosses every level-of-detail threshold, opens the whole district,
        // then brings every unit kind of both sides, the bases and a firefight
        // into view for the first time. -hitch-trace <file> also records every
        // graphics pipeline state used, for FieldWarmup's collection.
        // Use -hitch-misses <file> on a separate tour to record only unprepared states.
        static UnityEngine.Rendering.GraphicsStateCollection trace;

        static void BeginTrace()
        {
            if (Flag("-hitch-misses"))
            {
                string path=Value("-hitch-misses");
                Require(!string.IsNullOrWhiteSpace(path) && !path.StartsWith("-",StringComparison.Ordinal)
                    ? null : "-hitch-misses needs an output path");
                Require(Flag("-siltline-hitch") && !Application.isBatchMode && !Flag("-no-warmup")
                    ? null : "-hitch-misses needs a windowed hitch tour with warmup enabled");
                Require(!Flag("-hitch-trace") ? null : "Unity cannot trace all states and cache misses together");
                FieldWarmup.TraceMisses=true;
                return;
            }
            if (Value("-hitch-trace")==null) return;
            trace=new UnityEngine.Rendering.GraphicsStateCollection();
            Debug.Log("HITCH trace started: "+trace.BeginTrace());
        }

        static readonly System.Collections.Generic.List<(string name,ProfilerRecorder rec,bool wait)> markers=new();

        static void StartMarkers()
        {
            if (!Debug.isDebugBuild) return;
            var handles=new System.Collections.Generic.List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
            string[] keys={"GPUProgram","Pipeline","PSO","Shader.","Upload","Loading.","Compile","Gfx.WaitFor","Present","Culling",
                "Skinn","Texture.","Mesh.","Camera.Render","Inl_","GC.Collect","Instantiate","Animation"};
            string[] waits={"Semaphore","WaitForCompleted","WaitForJobGroup","Idle"};
            string[] skip={"FileSystem","RayTracing","Editor"};
            foreach (var h in handles)
            {
                var d=Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h);
                if (d.UnitType!=Unity.Profiling.ProfilerMarkerDataUnit.TimeNanoseconds) continue;
                bool wait=waits.Any(k => d.Name.Contains(k));
                if ((!wait && !keys.Any(k => d.Name.Contains(k))) || skip.Any(k => d.Name.Contains(k))) continue;
                // Summed worker idle time can dwarf an entire frame.
                var options=ProfilerRecorderOptions.Default;
                if (wait) options|=ProfilerRecorderOptions.CollectOnlyOnCurrentThread;
                markers.Add((d.Name,new ProfilerRecorder(h,1,options),wait));
            }
            foreach (var m in markers) m.rec.Start();
            Debug.Log($"HITCH markers {markers.Count}: "+string.Join(", ",markers.Select(m => m.name)));
        }

        static IEnumerator Hitches(FieldGame field)
        {
            if (FieldWarmup.TraceMisses)
                Require(FieldWarmup.Misses!=null ? null : "No active cache-miss trace after graphics warmup");
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            var game=field.Game;
            var rig=field.Rig;
            RenderTexture target=null;
            if (Application.isBatchMode)
            {
                target=CaptureBuffer(1440,900);
                rig.Lens.targetTexture=target;
            }
            StartMarkers();
            var home=game.Map.Layout.home;
            var market=game.Map.Size.Center;
            var all=new System.Collections.Generic.List<double>();
            var slow=new System.Text.StringBuilder();
            double previous=Time.realtimeSinceStartupAsDouble;
            IEnumerator Leg(string name,int frames,System.Action setup,System.Action step=null)
            {
                setup?.Invoke();
                previous=Time.realtimeSinceStartupAsDouble;
                int over=0;
                double worst=0, sum=0;
                for (int i=0;i<frames;i++)
                {
                    step?.Invoke();
                    Drive();
                    yield return null;
                    // Batch mode has no display loop to submit the camera tour.
                    if (target && trace!=null) rig.Lens.Render();
                    double now=Time.realtimeSinceStartupAsDouble, wall=(now-previous)*1000;
                    previous=now;
                    all.Add(wall);
                    sum+=wall;
                    worst=Math.Max(worst,wall);
                    if (wall<=25) continue;
                    ++over;
                    var line=new System.Text.StringBuilder($"HITCH {name} frame {i} {wall:F1} ms span {rig.Span:F0} m");
                    foreach (var m in markers)
                        if (m.wait && m.rec.LastValue>1_000_000) line.Append($" | main {m.name} {m.rec.LastValue/1e6:F1}");
                    foreach (var m in markers.Where(m => !m.wait && m.rec.LastValue>1_000_000).OrderByDescending(m => m.rec.LastValue).Take(8))
                        line.Append($" | {m.name} {m.rec.LastValue/1e6:F1}");
                    Debug.Log(line.ToString());
                }
                slow.Append($" {name}:{over}/{worst:F0}");
                Debug.Log($"HITCH leg {name}: {frames} frames, mean {sum/frames:F1} ms, {over} over 25 ms, worst {worst:F1} ms");
            }
            Vector2 Lead(Group g) => game.FriendlyMotion(g,0,1).Position;
            // FieldGame stops the battle and the camera while its window is in
            // the background; drive both here then, so the tour can run unfocused.
            float zoom=0, owed=0;
            void Drive()
            {
                bool focused=Application.isFocused;
                if (zoom!=0 || !focused) rig.Steer(Mathf.Min(Time.deltaTime,1f/30),new CameraInput{ KeyZoom=zoom });
                if (focused) return;
                owed+=Time.deltaTime*field.MatchSpeed;
                for (;owed>=Skirmish.Step;owed-=Skirmish.Step) game.Tick();
            }

            yield return Leg("open",90,null);
            // A slow wheel-like zoom out to the whole district and back, then jumps.
            yield return Leg("zoom out",150,() => zoom=-1);
            yield return Leg("zoom in",150,() => zoom=1);
            zoom=0;
            yield return Leg("outward",120,() => rig.Frame(home));
            yield return Leg("district",150,() => rig.Overview());
            yield return Leg("market",150,() => rig.Frame(market));
            yield return Leg("home",120,() => rig.Frame(home));
            // The rest of the district, close up: one look at each kind of
            // scenery, crop and building (glasshouses, mills, landings, the new
            // villages), near enough for shadows, so each is drawn once.
            var kinds=new System.Collections.Generic.HashSet<string>();
            foreach (var prop in game.Map.Layout.props)
            {
                var at=prop.Point;
                if (!game.Map.Size.Inside(at) || !kinds.Add(prop.model+" "+prop.variety)) continue;
                yield return Leg("see "+(prop.model+" "+prop.variety).Trim(),40,() => { rig.Center(at); rig.Inspect(at,false); });
            }
            var house=game.Structures.First(b=>b.Model=="Farm" && !b.Collapsed);
            yield return Leg("broken roof",45,() => {
                rig.Center(house.Center);
                rig.Inspect(house.Center,false);
                house.Integrity=.34f;
            });
            yield return Leg("collapse",90,() => house.Integrity=0);
            yield return Leg("home again",90,() => rig.Frame(home));

            // Mid-game: a forward base, bunkhouse and depot, seven
            // units across the district, then every kind of unit of both sides.
            var company=game.StageBench();
            game.Prebuild(Works.Depot);
            game.Prebuild(Works.Clinic);
            var parade=Vector2.Lerp(home,market,.45f);
            var roles=(Role[])Enum.GetValues(typeof(Role));
            for (int i=0;i<roles.Length;i++)
            foreach (int side in new[]{1,-1})
            {
                if (!game.Of(side).Offers(roles[i])) continue;
                var at=parade+new Vector2((i%7-3)*6,(i/7)*8+(side<0?24:0));
                try { game.StageCheck(side,roles[i],at); }
                catch (Exception e) { Debug.Log($"HITCH could not stage {roles[i]} {side}: {e.Message}"); }
            }
            for (int i=0;i<20;i++) game.Tick();
            Debug.Log($"HITCH staged {game.Groups.Count} groups at {game.Seconds:F0} s");
            yield return Leg("company",150,() => rig.Frame(Lead(company[0])),() => rig.Center(Lead(company[0])));
            yield return Leg("parade",200,() => rig.Frame(parade));
            yield return Leg("parade close",200,() => rig.Inspect(parade,true));
            yield return Leg("parade wide",200,() => rig.Overview());
            yield return Leg("parade again",200,() => rig.Inspect(parade+new Vector2(0,12),false));
            if (trace!=null || FieldWarmup.TraceMisses)
            {
                game.Own.Supplies+=Sortie.Price;
                Require(field.Order(new(Request.CallAir){Point=parade, Ticket=game.Own.Air.Ticket}).Error);
                for (int i=0;i<Sortie.Travel;i++) game.Tick();
                yield return Leg("infrared",36,() => field.Act(Action.AirView));
                yield return Leg("optical",36,() => field.Act(Action.Infrared));
                field.Act(Action.RecallAir);
            }
            yield return Leg("chart",90,() => field.Act(Action.Chart));
            field.Act(Action.Chart);
            yield return Leg("placing",90,() => { field.Act(Action.Group,0); field.Act(Action.Blueprint,(int)Works.Bunkhouse); });
            field.Act(Action.Back);
            yield return Leg("parade zoom out",150,() => zoom=-1);
            yield return Leg("parade zoom in",150,() => zoom=1);
            zoom=0;
            field.Act(Action.Speed);
            yield return Leg("4x",360,() => rig.Frame(parade));
            yield return Leg("4x out",240,() => rig.Overview());
            yield return Leg("4x in",240,() => rig.Frame(Lead(company[2])));
            field.Act(Action.Speed);
            // A Retina screen renders below full scale and upscales at the end.
            var pipeline=(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            float scale=pipeline.renderScale;
            pipeline.renderScale=.67f;
            yield return Leg("scaled out",150,() => zoom=-1);
            yield return Leg("scaled in",150,() => zoom=1);
            zoom=0;
            pipeline.renderScale=scale;

            if (FieldWarmup.TraceMisses)
            {
                var misses=FieldWarmup.Misses;
                Require(misses!=null ? null : "Cache-miss trace stopped during the hitch tour");
                misses.EndTrace();
                string path=Path.GetFullPath(Value("-hitch-misses"));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Require(misses.SaveToFile(path) ? null : "Could not save cache misses to "+path);
                Debug.Log($"HITCH misses saved to {path}: {misses.variantCount} variants, {misses.totalGraphicsStateCount} states");
            }
            all.Sort();
            int n=all.Count, count=all.Count(t => t>25);
            Debug.Log($"HITCH total {n} frames: p50 {all[n/2]:F1} ms p99 {all[n*99/100]:F1} max {all[n-1]:F1}; {count} over 25 ms, {all.Count(t => t>50)} over 50 ms;{slow}");
            if (trace!=null)
            {
                trace.EndTrace();
                string path=Value("-hitch-trace");
                int traced=trace.variantCount;
                Require(traced>0 ? null : "No shader variants recorded on the camera tour");
                // -hitch-merge a,b: earlier traces, so states one tour happened to miss stay.
                foreach (var earlier in (Value("-hitch-merge") ?? "").Split(',',StringSplitOptions.RemoveEmptyEntries))
                    Debug.Log($"HITCH merged {earlier}: {trace.Append(new UnityEngine.Rendering.GraphicsStateCollection(earlier))}");
                int merged=trace.variantCount;
                // Twice, so a twin of a twin (hard shadows and instanced) is there too.
                Twins(trace);
                Twins(trace);
                Debug.Log($"HITCH trace saved {trace.SaveToFile(path)} to {path}: {traced} variants traced, {merged} merged, " +
                    $"{trace.variantCount} with twins, {trace.totalGraphicsStateCount} states");
            }
            if (target) { rig.Lens.targetTexture=null; target.Release(); }
            foreach (var m in markers) m.rec.Dispose();
        }

        // Some keywords follow the moment, not the material: the sun's shadows
        // turn hard whenever no caster is in range (zoomed out), and a fading
        // figure is drawn instanced or not by how many share its mesh. Add each
        // traced variant's twin with the keyword switched, with the same states.
        static void Twins(UnityEngine.Rendering.GraphicsStateCollection states)
        {
            var variants=new System.Collections.Generic.List<UnityEngine.Rendering.GraphicsStateCollection.ShaderVariant>();
            states.GetVariants(variants);
            foreach (var v in variants)
            {
                var names=v.keywords.Select(k => k.name).ToArray();
                void Twin(string name)
                {
                    var key=v.shader.keywordSpace.FindKeyword(name);
                    if (!key.isValid) return;
                    var keys=names.Contains(name) ? v.keywords.Where(k => k.name!=name).ToArray() : v.keywords.Append(key).ToArray();
                    if (states.ContainsVariant(v.shader,v.passId,keys)) return;
                    states.AddVariant(v.shader,v.passId,keys);
                    states.CopyGraphicsStatesForVariant(v.shader,v.passId,v.keywords,v.shader,v.passId,keys);
                }
                if (names.Contains("_MAIN_LIGHT_SHADOWS")) Twin("_SHADOWS_SOFT");
                if (names.Contains("_SURFACE_TYPE_TRANSPARENT")) Twin("INSTANCING_ON");
            }
        }

        internal static string Value(string name)
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,name);
            return at>=0 && at+1<args.Length ? args[at+1] : null;
        }

        // One rendering setting changed at a time, to attribute GPU cost.
        static void Variant(string name)
        {
            var urp=(UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            var sun=RenderSettings.sun.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>() ??
                    RenderSettings.sun.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
            switch (name)
            {
                case "ssao":
                    foreach (var data in urp.rendererDataList)
                        foreach (var feature in data.rendererFeatures) feature.SetActive(false);
                    break;
                case "cascades2": urp.shadowCascadeCount=2; break;
                case "cascades1": urp.shadowCascadeCount=1; break;
                case "softlow": sun.softShadowQuality=UnityEngine.Rendering.Universal.SoftShadowQuality.Low; break;
                case "noshadow": RenderSettings.sun.shadows=LightShadows.None; break;
                case "msaa": urp.msaaSampleCount=1; break;
                case "bloom":
                    foreach (var volume in FindObjectsByType<UnityEngine.Rendering.Volume>())
                        if (volume.profile.TryGet<UnityEngine.Rendering.Universal.Bloom>(out var bloom)) bloom.intensity.Override(0);
                    break;
                case "hdr": urp.supportsHDR=false; break;
                case "depth": urp.supportsCameraDepthTexture=false; break;
                case "base": break;
                default: throw new Exception("Unknown bench variant "+name);
            }
        }

        static void Require(string error)
        {
            if (error!=null) throw new Exception("Bench setup: "+error);
        }

        // Timestamps at the start of each engine stage. When the next frame
        // begins, the finished frame is recorded whole: input, scripts,
        // animation, UI, rendering with present, and time outside the loop.
        static readonly string[] stages={"Initialization","Update","PreLateUpdate","PostLateUpdate"};
        static readonly long[] stamps=new long[7];
        static readonly System.Collections.Generic.List<double[]> frames=new System.Collections.Generic.List<double[]>();
        static FieldGame measured;
        static FieldHud measuredHud;
        static bool recording;
        static readonly string[] columns={"frame","early","scripts","anim","late","ui","render","idle","sim","field","marks","hud","steps","gc"};
        static int collected;

        static double Ms(long from,long to) => (to-from)*1000.0/System.Diagnostics.Stopwatch.Frequency;

        static void Stamp(int slot)
        {
            long now=System.Diagnostics.Stopwatch.GetTimestamp();
            if (slot==0 && recording && stamps[0]!=0)
            {
                int gc=GC.CollectionCount(0);
                frames.Add(new[]{ Ms(stamps[0],now), Ms(stamps[0],stamps[1]), Ms(stamps[1],stamps[2]), Ms(stamps[2],stamps[3]),
                    Ms(stamps[3],stamps[4]), Ms(stamps[4],stamps[5]), Ms(stamps[5],stamps[6]), Ms(stamps[6],now),
                    measured.SimulationMs, measured.FieldMs, measured.MarksMs, measuredHud.BuildMs, measured.StepsThisFrame, gc-collected });
                collected=gc;
            }
            stamps[slot]=now;
        }

        static void InstallStamps()
        {
            var loop=UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
            for (int i=0;i<loop.subSystemList.Length;i++)
            {
                int slot=Array.IndexOf(stages,loop.subSystemList[i].type.Name);
                if (slot<0) continue;
                var list=new System.Collections.Generic.List<UnityEngine.LowLevel.PlayerLoopSystem>(loop.subSystemList[i].subSystemList);
                int at=slot;
                list.Insert(0,Probe(() => Stamp(at)));
                if (slot==3)
                {
                    int render=list.FindIndex(s => s.type.Name=="FinishFrameRendering");
                    if (render>=0) list.Insert(render,Probe(() => Stamp(5)));
                    int canvases=list.FindIndex(s => s.type.Name=="PlayerUpdateCanvases");
                    if (canvases>=0) list.Insert(canvases,Probe(() => Stamp(4)));
                    list.Add(Probe(() => Stamp(6)));
                }
                loop.subSystemList[i].subSystemList=list.ToArray();
            }
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(loop);
        }

        static UnityEngine.LowLevel.PlayerLoopSystem Probe(UnityEngine.LowLevel.PlayerLoopSystem.UpdateFunction stamp) =>
            new UnityEngine.LowLevel.PlayerLoopSystem{type=typeof(PlayerCheck),updateDelegate=stamp};

        static IEnumerator Phase(string name,FieldGame field,System.Action setup,System.Action<float> step)
        {
            const int warm=30, count=240;
            var gpu=new double[count];
            var timing=new FrameTiming[1];
            measured=field;
            measuredHud=FindAnyObjectByType<FieldHud>();
            setup();
            for (int i=-warm;i<count;i++)
            {
                if (i==0) { frames.Clear(); collected=GC.CollectionCount(0); recording=true; }
                step((i+warm)/(float)(count+warm));
                yield return null;
                FrameTimingManager.CaptureFrameTimings();
                if (i>=0 && FrameTimingManager.GetLatestTimings(1,timing)>0) gpu[i]=timing[0].gpuFrameTime;
            }
            recording=false;
            var summary=new System.Text.StringBuilder($"BENCH {name} n={frames.Count}");
            for (int c=0;c<columns.Length-2;c++)
                summary.Append($" | {columns[c]} {Stats(frames.ConvertAll(f => f[c]).ToArray())}");
            summary.Append($" | gpu {Stats(gpu)} | gc {frames.ConvertAll(f => f[13]).Sum()}");
            Debug.Log(summary.ToString());
            frames.Sort((a,b) => b[0].CompareTo(a[0]));
            for (int i=0;i<4 && i<frames.Count;i++)
            {
                var line=new System.Text.StringBuilder($"BENCH {name} slow #{i+1}");
                for (int c=0;c<columns.Length;c++) line.Append($" {columns[c]} {frames[i][c]:F1}");
                Debug.Log(line.ToString());
            }
        }

        static string Stats(double[] values)
        {
            var sorted=(double[])values.Clone();
            Array.Sort(sorted);
            int n=sorted.Length;
            return n==0 ? "-" : $"p50 {sorted[n/2]:F2} p95 {sorted[n*95/100]:F2} p99 {sorted[n*99/100]:F2} max {sorted[n-1]:F2}";
        }

        // Crossing the door precedes reaching a post.
        static void WaitForPosts(Skirmish game,Structure building,int expected,Section arriving=null)
        {
            for (int i=0;i<120*Production.TicksPerSecond && game.Winner==0;i++)
            {
                game.Tick();
                if (building.Inside!=expected || building.Holders.Count(p=>p is { AtPost:true })!=expected) continue;
                Debug.Log($"HOUSES {building.Name}: {expected} at posts after {(i+1)*Skirmish.Step:F1}s");
                return;
            }
            foreach (var p in building.Holders)
                if (p is { AtPost:false })
                    Debug.Log($"HOUSES waiting for {p.Team.Id}/{p.Slot} at {p.Position}, {p.Duty}, {p.IndoorPosition}");
            if (arriving!=null)
            {
                var report=game.Groups[arriving.Id];
                var routes=game.Map.Routes;
                Debug.Log($"HOUSES {report.Activity} / {report.Feedback} ordered {report.Issued}, received {arriving.LastReceived}, door {building.Door} open {routes.Free(building.Door,Travel.Foot)}");
                foreach (var p in arriving.People)
                    Debug.Log($"HOUSES {p.Slot}: {p.Position} to {p.Goal}, {p.Health} {p.Duty}, post {p.Post}, connected {routes.Reachable(p.Position,building.Door,Travel.Foot)}");
            }
            Require($"{building.Name} holds {building.Inside}/{expected}, {building.Holders.Count(p=>p is { AtPost:true })} at posts, winner {game.Winner}");
        }

        static IEnumerator FoundryStreets(FieldGame field,Camera lens,RenderTexture target)
        {
            if (!field.Paused) field.Act(Action.Pause);
            yield return CleanView(field);
            var game=field.Game;
            var square=game.Towns[2].Center;
            var tower=game.Structures.Where(b=>b.Model=="Slab").OrderBy(b=>(b.Center-square).sqrMagnitude).First();
            var guards=game.StageCheck(1,Role.Line,tower.Door+(tower.Door-tower.Center).normalized*6);
            Require(game.Garrison(game.Groups[guards.Id],tower) ? null : "Apartment rejected squad");
            using var film=DetailFilm.Open(lens,target,"Foundry");
            int tucked=0;
            IEnumerator Roll(int frames,Vector2 a,float start,Vector2 b,float finish)
            {
                if (film==null) yield break;
                field.Act(Action.Pause);
                for (int i=0;i<frames;i++)
                {
                    float t=Mathf.SmoothStep(0,1,i/(frames-1f));
                    field.Rig.Frame(Vector2.Lerp(a,b,t),Mathf.Lerp(start,finish,t));
                    yield return null;
                    yield return film.Record(true);
                    if (start<=13 && finish<=13) tucked+=field.View.CheckSill(guards,tower);
                }
                field.Act(Action.Pause);
            }
            WaitForPosts(game,tower,guards.People.Length,guards);
            Require(guards.People.All(p=>p.AtPost && p.Building==tower) ? null : "Guards never reached their windows");
            IEnumerator Still(string name,Vector2 at,float span)
            {
                field.Rig.Frame(at,span);
                for (int i=0;i<12;i++) yield return null;
                pendingStill=()=>Save(lens,target,name);
                yield return posed;
            }
            yield return SettleSurvey(field);
            yield return Still("UnionSquare",square,138);
            var frame=tower.Center+field.Rig.North*9;
            if (film!=null)
            {
                Time.captureFramerate=30;
                film.StartSound();
                yield return Roll(96,square,125,frame,51);
            }
            yield return Still("Apartments",frame,53);
            field.Act(Action.Group,guards.Id);
            yield return Still("TowerPosts",tower.Center,22);
            Require(field.OpenRoofs.Contains(tower.Id) ? null : "Tower did not cut away above the garrison");
            yield return Roll(54,tower.Center,22,tower.Center,18);
            bool lower=field.View.LookingDownstairs(tower);
            field.View.SwitchFloor(tower);
            yield return Still(lower ? "TowerUpper" : "TowerGround",tower.Center,22);
            Require(field.View.LookingDownstairs(tower)!=lower ? null : "Tower floor switch failed");
            yield return Roll(48,tower.Center,19,tower.Center,21);
            field.Selection.Clear();

            // Follow a real struck jamb through the simulation and the cut facade.
            int post=Vector2.Dot(tower.Facing(0),field.Rig.North)<0 ? 0 : 1;
            var normal=tower.Facing(post);
            var tangent=Vector2.Perpendicular(normal);
            var port=tower.Port(post);
            port+=tangent*(Mathf.Sign(Vector2.Dot(tower.Center-port,tangent))*(tower.PortHalfWidth(post)+.24f));
            var at=port.World(tower.Foundation+tower.Floor+1.38f);
            var from=at+normal.World(0)*1.8f;
            var to=at-normal.World(0)*.36f;
            var hit=ShotPath.First(game.Map,from,to);
            Require(hit.Wall==tower ? null : $"No jamb at {port}");
            yield return Still("WallIntact",port,12);
            tucked+=field.View.CheckSill(guards,tower);
            yield return Roll(24,port,13,port,12);
            game.StageBreach(from,hit,tower);
            Require(!ShotPath.First(game.Map,from,to).Blocked && tower.FractureCount>0 ?
                null : "The breach still stopped a shot");
            void Advance(int count) { for (int i=0;i<count;i++) game.Tick(); }
            if (film==null) Advance(12);
            else yield return Roll(18,port,12,port,12);
            yield return Still("WallOpen",port,12);
            if (film==null) Advance(5*Production.TicksPerSecond);
            else yield return Roll(150,port,12,port,10);
            Require(ShotPath.First(game.Map,from,to).Passed ? null : "The opening sealed before repair");
            yield return Still("WallCleared",port,10);
            tucked+=field.View.CheckSill(guards,tower);
            Require(film==null || tucked>0 ? null : "The apartment film never showed a low guard");
            yield return Roll(66,port,10,frame,53);
            // Let the view see each damage stage before following the fall.
            field.Rig.Frame(frame,53);
            tower.PendingDamage=tower.Integrity;
            for (int i=0;i<15*Production.TicksPerSecond && !tower.Collapsed;i++)
            {
                int before=tower.Stage;
                game.Tick();
                if (tower.Stage!=before) yield return null;
            }
            Require(tower.Collapsed && tower.Inside==0 && !game.Garrison(game.Groups[guards.Id],tower)
                ? null : "Collapsed apartments remained occupied or accepted orders");
            yield return null;
            if (film==null) Advance(Production.TicksPerSecond*3/2);
            else yield return Roll(45,frame,53,frame,53);
            yield return Still("TowerFall",frame,53);
            yield return Roll(105,frame,53,tower.Center,34);
            Advance(12*Production.TicksPerSecond);
            yield return Still("TowerRubble",tower.Center,34);
            yield return Roll(54,tower.Center,34,tower.Center,31);
            Time.captureFramerate=60;
            Debug.Log($"FOUNDRY {tower.Model} at {tower.Center}, {tower.Holders.Length} posts, {tucked} low rifle samples, breach at {hit.Point}");
        }

        // The demolition reel and its audio have closed. Follow a separate occupied street
        // with the normal observer rules, including the smoke obscuring its own source.
        static IEnumerator FoundryAftermath(FieldGame field,Camera lens,RenderTexture target)
        {
            if (Flag("-low-detail"))
            {
                field.Act(Action.Preset,0);
                Require(field.Prefs.CurrentPreset==0 && lens.GetUniversalAdditionalCameraData().requiresDepthTexture
                    ? null : "Low smoke lost scene depth");
            }
            var game=field.Game;
            var north=field.Rig.North;
            var (house,post,street)=(from b in game.Structures
                where b.TwoStorey && b.Integrity==1 && b.Inside==0 && b.Fire==null
                orderby (b.Center-game.Towns[2].Center).sqrMagnitude
                from i in Enumerable.Range(0,b.Holders.Length)
                where b.HasSill(i) && b.Storey(i)>0 && Vector2.Dot(b.Facing(i),north)<-.6f
                let port=StructureFire.Mouth(b,i)+b.Facing(i).World(0)*.24f
                let watch=port.Ground()-north*12
                where game.Map.ClearPlot(watch,4) && game.Map.ClearSight(watch,1.4f,port.Ground(),port.y-game.Map.Elevation(port.Ground()))
                select (b,i,watch)).FirstOrDefault();
            Require(house!=null ? null : "No visible upper window along a clear street");
            int impact=game.Ticks;
            game.Detonate(house.Post(post));
            Require(house.Fire!=null ? null : $"Mortar did not ignite {house.Model} at {house.Center}");
            game.StageCheck(game.Viewer,Role.Line,street,"Flint");
            var mouth=StructureFire.Mouth(house,house.Fire.Vents[0].post);
            var focus=mouth.Ground()+north*5;
            field.Rig.Frame(focus,14);
            for (int i=0;i<35;i++) game.Tick();
            yield return SettleSurvey(field);
            Require(field.View.Burning.Any(p=>(p-mouth).sqrMagnitude<1) ?
                null : $"No visible flames at {house.Model} window {mouth}");
            pendingStill=()=>Save(lens,target,"WindowFire");
            yield return posed;

            var wide=focus+north*1.5f;
            using (var film=DetailFilm.Open(lens,target,"FoundryFire"))
            {
                if (film!=null)
                {
                    field.Act(Action.Pause);
                    film.StartSound();
                    for (int i=0;i<8*60;i++)
                    {
                        float t=Mathf.SmoothStep(0,1,i/(8*60-1f));
                        field.Rig.Frame(Vector2.Lerp(focus,wide,t),Mathf.Lerp(12,16,t));
                        yield return null;
                        yield return film.Record();
                    }
                    field.Act(Action.Pause);
                }
                else for (int i=0;i<8*Production.TicksPerSecond;i++) game.Tick();
            }
            Require(!house.Collapsed && house.Integrity<1 && house.Fire?.Vents.Count>1 &&
                game.Map.Smoke.Any(c=>c.Side==0 && c.Tick>impact && (c.Origin-mouth).sqrMagnitude<1 && game.VisibleSmoke(c)) ?
                null : $"No visible smoke or spread in standing {house.Model} at {house.Center}");
            field.Rig.Frame(wide,16);
            yield return null;
            pendingStill=()=>Save(lens,target,"FireSpread");
            yield return posed;
            field.Rig.Frame(wide,44);
            yield return SettleSurvey(field);
            pendingStill=()=>Save(lens,target,"FireSpreadField");
            yield return posed;

            var road=game.Bridges.First(b=>b.Open && !b.Temporary);
            int vents=house.Fire.Vents.Count;
            var truck=game.StageCheck(game.Viewer,Role.Hauler,road.A-road.Axis*6);
            truck.Leader.Facing=road.Axis;
            float Along() => road.Along(truck.Position);
            Require(Along()<-BridgeSpan.HalfLength && game.Move(game.Groups[truck.Id],road.B+road.Axis*12)
                ? null : "Truck could not start the Foundry crossing");
            int deadline=game.Ticks+30*Production.TicksPerSecond;
            while (Along()<-BridgeSpan.HalfLength-4 && game.Ticks<deadline) game.Tick();
            field.Rig.Frame(road.Center-road.Axis*5,20);
            yield return SettleSurvey(field);
            bool deck=false;
            using (var film=DetailFilm.Open(lens,target,"FoundryBridge"))
            {
                if (film!=null) { field.Act(Action.Pause); film.StartSound(); }
                while (game.Ticks<deadline && Along()<BridgeSpan.HalfLength+5)
                {
                    if (film!=null) yield return null;
                    float along=film==null ? Along() : road.Along(field.View.FilmPosition(truck.Leader));
                    field.Rig.Frame(road.Center+road.Axis*(along*.4f),18);
                    if (film!=null) yield return film.Record();
                    else game.Tick();
                    if (deck || Along()<0) continue;
                    Require(Along()<1 && road.Contains(truck.Position,road.HalfWidth)
                        ? null : $"Truck missed the deck at {truck.Position}");
                    deck=true;
                    pendingStill=()=>Save(lens,target,"FoundryBridge");
                    yield return posed;
                }
                if (film!=null) field.Act(Action.Pause);
            }
            Require(deck && Along()>=BridgeSpan.HalfLength+5 && truck.Leader.Mobile && road.Open
                ? null : $"Truck stopped at {truck.Position}, bridge {road.Center}");
            Debug.Log($"FOUNDRY {house.Model} fire at {mouth}, {vents} burning windows, truck crossed {road.Center}");
        }

        // Cross off-centre so the axles climb the lip at different times.
        static IEnumerator CraterCrossing(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var map=game.Map;
            var axis=field.Rig.Right;
            var side=Vector2.Perpendicular(axis);
            var lane=game.OpenField(axis,p=>map.Routes.Cruise(p-axis*16,p+axis*16,avoidTrench:true) &&
                !map.Bridge(p) && !map.NearExcavation(p,12),district:true);
            var hit=lane-side*.8f;
            game.Detonate(hit,BlastCharge.Howitzer);
            var truck=game.StageCheck(game.Viewer,Role.Hauler,lane-axis*15);
            var driver=truck.Leader;
            driver.Facing=axis;
            float Along() => Vector2.Dot(driver.Position-lane,axis);
            for (int i=0;i<Production.TicksPerSecond*2;i++) game.Tick();
            Require(game.ObservedCraters.Shelters(hit) && game.Move(game.Groups[truck.Id],lane+axis*15)
                ? null : $"No surveyed shell hole or approach at {hit}");
            int deadline=game.Ticks+20*Production.TicksPerSecond;
            while (Along()<-9 && game.Ticks<deadline) game.Tick();
            field.Rig.Frame(lane-axis*5,12);
            yield return SettleSurvey(field);
            float drop=0,bank=0,inlet=driver.Velocity.magnitude,slow=inlet,exit=0;
            bool inside=false;
            using var film=DetailFilm.Open(lens,target,"CraterCrossing");
            if (film!=null) { field.Act(Action.Pause); film.StartSound(); }
            while (Along()<9 && game.Ticks<deadline)
            {
                if (film!=null) yield return null;
                float along=film==null ? Along() : Vector2.Dot(field.View.FilmPosition(driver)-lane,axis);
                field.Rig.Frame(lane+axis*(along*.56f),12);
                if (film!=null) yield return film.Record();
                else game.Tick();
                var bed=driver.PhysicalBed(map);
                drop=Mathf.Max(drop,map.Natural(driver.Position)-bed.Height);
                bank=Mathf.Max(bank,Mathf.Abs(Vector2.Dot(side,bed.Slope)));
                if (Mathf.Abs(Along())<3) slow=Mathf.Min(slow,driver.Velocity.magnitude);
                if (Along()>5) exit=Mathf.Max(exit,driver.Velocity.magnitude);
                if (inside || Along()<0) continue;
                inside=true;
                pendingStill=()=>Save(lens,target,"CraterAxles");
                yield return posed;
            }
            if (film!=null) field.Act(Action.Pause);
            string result=$"crater {hit}, dip {drop:F3} m, bank {Mathf.Atan(bank)*Mathf.Rad2Deg:F2} deg, speed {inlet:F2}/{slow:F2}/{exit:F2} m/s";
            Require(inside && Along()>=9 && driver.Mobile && drop>.025f && bank>.01f && slow<inlet && exit>slow
                ? null : $"Truck failed crossing at {driver.Position}, {result}");
            Debug.Log("FOUNDRY truck crossed "+result);
        }

        static IEnumerator SettleSurvey(FieldGame field)
        {
            // The survey fades in unscaled time. A headless capture can run hundreds of
            // frames before even one fade completes. Wait past any gap between reports.
            double deadline=Time.realtimeSinceStartupAsDouble+6;
            float steady=0;
            while (steady<.25f && Time.realtimeSinceStartupAsDouble<deadline)
            {
                yield return null;
                steady=field.View.SurveySettled ? steady+Time.unscaledDeltaTime : 0;
            }
            Require(steady>=.25f ? null : $"Ground survey did not settle at tick {field.Game.Ticks}, paused={field.Paused}");
        }

        static IEnumerator FogOfWar(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,Person contact)
        {
            var game=field.Game;
            if (!field.Paused) field.Act(Action.Pause);
            hud.SetCollapsed(false); // Exercise fog changes on the minimap.
            // The known enemy HQ would keep a nearby plot contested throughout the test.
            var plot=game.OpenField(Vector2.right,p=>p.x>game.Map.Size.Center.x && !game.Map.OnRoad(p),district:true);
            int index=game.Rival.Sites.Count;
            game.Complete(new Assignment { Type=Works.ForwardBase, Side=game.Rival.Side, Start=plot, End=plot, Yaw=180 });
            var site=game.Rival.Sites[index];
            Require(!site.Seen ? null : "Expected an undiscovered second base");
            var scout=game.StageCheck(-1,Role.Line,site.Position+Vector2.right*10).Leader;
            field.Rig.Frame((site.Position+scout.Position)*.5f,18);
            var state=game.StateHash();
            var prefs=field.Prefs;
            int page=Array.FindIndex(prefs.Pages,p=>Array.IndexOf(p.rows,prefs.FogOfWar)>=0);
            void SetFog(bool enabled)
            {
                field.Act(Action.Options);
                field.Act(Action.SettingsPage,page);
                field.Act(Action.SetPreference,Array.IndexOf(prefs.Rows,prefs.FogOfWar)*10+(enabled?1:0));
                field.Act(Action.Back);
            }
            // Match Sight.hlsl's linear-clamp sampler at mip zero. RG16 stores
            // current and previous light as two bytes centred on each 4 m cell.
            static Vector2 Sample(Texture2D map,Vector4 scale,Vector2 at)
            {
                int w=map.width,h=map.height;
                var pixels=map.GetPixelData<byte>(0);
                Vector2 Texel(int x,int y)
                {
                    int p=2*(y*w+x);
                    return new Vector2(pixels[p],pixels[p+1]) / 255f;
                }
                float u=Mathf.Clamp(at.x*scale.x*w-.5f,0,w-1),v=Mathf.Clamp(at.y*scale.y*h-.5f,0,h-1);
                int x0=(int)u,y0=(int)v,x1=Math.Min(x0+1,w-1),y1=Math.Min(y0+1,h-1);
                return Vector2.Lerp(Vector2.Lerp(Texel(x0,y0),Texel(x1,y0),u-x0),
                    Vector2.Lerp(Texel(x0,y1),Texel(x1,y1),u-x0),v-y0);
            }
            float Light(Texture2D pixels)
            {
                // The enemy base appears only with fog off. Compare the same
                // bare ground below and right of it at every aspect ratio.
                float ground=0;
                for (int x=2;x<=4;x++)
                for (int y=5;y<=7;y++)
                    ground+=pixels.GetPixel(pixels.width/2+pixels.height*x/20,pixels.height*y/20).grayscale/9;
                return ground;
            }
            float clear=0;
            for (int pass=0;pass<3;pass++)
            {
                bool reveal=pass==1;
                if (pass!=0) SetFog(!reveal);
                yield return SettleSurvey(field);
                if (pass==0)
                {
                    field.View.VerifySurvey(true);
                    yield return SettleSurvey(field);
                }
                var survey=(Texture2D)Shader.GetGlobalTexture("_SightMap");
                var settings=Shader.GetGlobalVector("_SightState");
                var near=game.Teams(game.Viewer)[0].Leader.Position;
                Require(survey!=null && survey.format==TextureFormat.RG16 &&
                    survey.width*4==game.Map.Width && survey.height*4==game.Map.Height ?
                    null : $"Fog pass {pass} survey {survey?.format} {survey?.width}x{survey?.height}");
                var patch=Sample(survey,settings,near);
                var hidden=Sample(survey,settings,site.Position);
                Require(field.View.SurveySettled && settings.z==1 && settings.w==(reveal?0:1) &&
                    (reveal ? patch.x==0 && patch.y==0 : patch.x>.05f) && hidden.x==0 ?
                    null : $"Wrong ground survey after fog change {pass} settled={field.View.SurveySettled} state={settings:F6} " +
                    $"leader {near} RG={patch:F6} site {site.Position} RG={hidden:F6}");
                Canvas.ForceUpdateCanvases();
                float alpha=field.View.DisplayedAlpha(scout.Key,out _);
                bool dot=field.Picture.TryGetValue(scout.Key,out var sighting);
                bool marker=hud.HasPanelControl(Action.Enemy,index);
                Require(field.Paused && state==game.StateHash() && !site.Seen &&
                    !game.Headquarters.KnownBases.ContainsKey(index) && !game.Headquarters.Contacts.ContainsKey(scout.Key) ?
                    null : "Changing fog changed the simulation or shared intelligence");
                Require(field.View.InSight.Contains(scout.Key)==reveal && alpha==(reveal?1:0) &&
                    marker==reveal && dot==reveal && (!dot || sighting.At==game.Ticks && sighting.Position==scout.Position) ?
                    null : $"Fog pass {pass} alpha={alpha} dot={dot} base={marker}");
                if (reveal) Save(lens,target,"FogOff",inspect:pixels=>clear=Light(pixels));
                else if (pass!=0) Save(lens,target,"FogOn");
            }
            // Move only the reports. No friendly eyes can see the scout or the base.
            var patrol=game.Groups[0];
            var home=patrol.Position;
            float darkestHeld=1, brightestHeld=0, brightestFog=0;
            foreach (var (name,ours,theirs,expected) in new[] {
                ("FogHeld",true,false,1), ("FogDeparted",false,false,1),
                ("FogContested",true,true,3), ("FogLost",false,true,2), ("FogRecovered",true,false,1)
            })
            {
                game.Tick();
                patrol.Position=ours ? site.Position : home;
                patrol.ReportedAt=game.Ticks;
                if (theirs) game.Headquarters.Contacts[contact.Key]=
                    new Sighting(contact.Key,game.Ticks,"Patrol",site.Position,contact.Facing,Role.Line);
                else game.Headquarters.Contacts.Remove(contact.Key);
                yield return SettleSurvey(field);
                byte zone=hud.ZoneAt(scout.Position);
                Require(hud.GroundOpacity==0 && zone==expected &&
                    !field.View.InSight.Contains(scout.Key) && !field.Picture.ContainsKey(scout.Key) &&
                    !game.Headquarters.KnownBases.ContainsKey(index) && !game.Headquarters.Contacts.ContainsKey(scout.Key) &&
                    !site.Seen && !hud.HasPanelControl(Action.Enemy,index) && field.View.DisplayedAlpha(scout.Key,out _)==0 ?
                    null : $"{name} zone {zone} exposed an unseen patrol or lost the frontier");
                Save(lens,target,name,inspect:pixels=>
                {
                    float ground=Light(pixels);
                    if (zone==1)
                    {
                        darkestHeld=Mathf.Min(darkestHeld,ground);
                        brightestHeld=Mathf.Max(brightestHeld,ground);
                    }
                    else brightestFog=Mathf.Max(brightestFog,ground);
                });
            }
            Require(darkestHeld>brightestFog+.025f && clear>brightestHeld+.025f ? null :
                $"Ground light clear {clear:F3}, held {darkestHeld:F3}–{brightestHeld:F3}, contested or lost {brightestFog:F3}");
            // At its own loading bay the rival truck must use the rival's
            // schedule and model, then leave the view when fog returns.
            var delivery=game.Rival.Inbound;
            while (game.Ticks<DeliverySchedule.First*20 && delivery.State!=Freight.Unloading) game.Tick();
            Require(delivery.OnMap && delivery.State==Freight.Unloading ? null : "No delivery to rival yard");
            field.Rig.Frame(delivery.Position,14);
            for (int fog=0;fog<=1;fog++)
            {
                SetFog(fog!=0);
                yield return null;
                yield return null;
                Require(field.View.RivalDeliveryShown==(fog==0) ? null : "Wrong visibility for scheduled delivery");
                if (fog==0) Save(lens,target,"FogDelivery");
            }
            field.View.VerifySurvey(false);
            Debug.Log($"Fog of war passed: clear {clear:F3}, held ground {darkestHeld:F3} after departure and recovery vs disputed or lost {brightestFog:F3}, unchanged intelligence and rival freight");
        }

        static IEnumerator Buildings(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            while (game.Inbound.Deliveries<3) game.Tick();
            Require(game.Deploy(Role.Line,out var squad));
            Require(game.Deploy(Role.Line,out var extra));
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && (house==null || (b.Door-squad.Position).sqrMagnitude<(house.Door-squad.Position).sqrMagnitude)) house=b;
            if (!game.Garrison(squad,house) || !game.Garrison(extra,house)) throw new Exception("Hold order refused");
            int expected=Mathf.Min(house.Capacity,squad.People.Length+extra.People.Length);
            for (int i=0;i<20*90 && house.Inside<expected;i++) game.Tick();
            for (int i=0;i<20*20;i++) game.Tick();
            Require(house.Inside==expected ? null : $"Only {house.Inside}/{expected} reached {house.Name}");
            field.Act(Action.Group,squad.Id);
            field.Rig.Inspect(house.Center,false);
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"Garrison");

            field.Selection.Clear();
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            for (int i=0;i<40;i++) yield return null;
            var roof=lens.WorldToScreenPoint(house.Center.World(game.Map.Natural(house.Center)+3.6f));
            UnityEngine.InputSystem.LowLevel.InputState.Change(mouse.position,(Vector2)roof);
            for (int i=0;i<30;i++) yield return null;
            Save(lens,target,"Hover");

            for (int visit=0;visit<2;visit++)
            {
                Require(game.Fortify(house));
                for (int i=0;i<20*90 && house.Fortification<=visit;i++) game.Tick();
                for (int i=0;i<20*4;i++) game.Tick();
            }
            UnityEngine.InputSystem.LowLevel.InputState.Change(mouse.position,new Vector2(1100,250));
            for (int i=0;i<30;i++) yield return null;
            Save(lens,target,"Fortified");

            house.Integrity=.34f;
            for (int i=0;i<10;i++) yield return null;
            Save(lens,target,"Damaged");

            field.Rig.Overview();
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"Holdings");

            // The other side takes a building; it shows only once seen.
            Structure held=null;
            for (int i=0;i<20*420 && held==null;i++)
            {
                game.Tick();
                foreach (var b in game.Structures) if (b.Side<0 && b.Inside>=3) held=b;
            }
            if (held==null) throw new Exception("Resident commander held no building");
            game.Move(squad,held.Door+(held.Door-held.Center).normalized*18);
            bool seen=false;
            for (int i=0;i<20*240 && !seen;i++)
            {
                game.Tick();
                foreach (var c in game.Headquarters.Contacts.Values) seen|=held.Contains(c.Position,.5f);
            }
            field.Rig.Frame(held.Center);
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"Enemy");
            field.Rig.Overview();
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"EnemyHeldBuildingOverview");

            // Freeze both empty posts before the first crew review. As in BuildingChecks,
            // stage the report and capture without waiting for another battle.
            if (!field.Paused) field.Act(Action.Pause);
            var rival=game.Prebuild(game.Foe,Works.Outpost);
            var lost=game.Prebuild(Works.Outpost);
            Require(rival?.Host!=null && lost?.Host!=null ? null : "No ground for both outposts");
            rival.Seen=true;
            lost.Lost=true;
            lost.Capture=1;
            var hud=FindAnyObjectByType<FieldHud>();
            Point(mouse,new Vector2(8,24));

            void CheckBadge(Site site,bool detail=true)
            {
                var mesh=hud.canvasRenderer.GetMesh();
                var uv=mesh.uv;
                var vertices=mesh.vertices;
                // Match submitted glyphs, including a duplicate with no hitbox. Art/hud.py
                // packs three rows per face starting at space, which draws no quad.
                const int book=0,heavy=3,stride=56,columns=2048/stride;
                int After(int i,string text,int row)
                {
                    foreach (char c in text)
                    {
                        if (c==' ') continue;
                        int n=c-' ';
                        var glyph=new Vector2(n%columns*stride/2048f,1-(row+n/columns)*64/4096f);
                        if (i>=uv.Length || uv[i]!=glyph) return -1;
                        i+=4;
                    }
                    return i;
                }
                string claim=site==rival?"Enemy":"Lost";
                string title=detail ? $"{site.Name} / {claim}" : site.Name;
                string report=detail ? $"No report / {site.Host.Capacity} posts, bunker" : claim;
                int first=-1,count=0;
                for (int i=0;i<uv.Length;i+=4)
                    if (After(i,site.Name,heavy)>=0) { first=i; ++count; }
                Require(count==1 ? null : $"{title} at {lens.pixelWidth}: {count} nameplates");
                int second=After(first,title,heavy);
                Require(second>=0 && After(second,report,book)>=0 && vertices[first].y>vertices[second].y ?
                    null : $"Expected {title} above {report} at {lens.pixelWidth}");
                var colors=mesh.colors32;
                Require(colors[first].a==colors[second].a ? null : $"{report} faded separately from {title}");

                void CheckRow(int i,(Action,int) expected)
                {
                    var center=(vertices[i]+vertices[i+2])*.5f;
                    Vector2 point=hud.canvas.worldCamera.WorldToScreenPoint(hud.rectTransform.TransformPoint(center));
                    var hit=hud.Hit(point,out bool label);
                    string row=$"{lens.pixelWidth} {title} {(i==first?"title":"report")} at {point}";
                    Require(label && hit==expected ? null : $"{row} expected field {expected}, got {hit} (field={label})");
                    Debug.Log($"{row} hits {hit}");
                }
                var host=(Action.Structure,site.Host.Id);
                var nameHit=site==rival ? (Action.Enemy,game.Foe.Sites.IndexOf(site)) : host;
                CheckRow(first,nameHit);
                CheckRow(second,detail ? host : nameHit);
            }

            // At this scale a 14-unit report is about 8.9 screen pixels high.
            var compact=CaptureBuffer(844,430);
            try
            {
                foreach (var buffer in new[]{target,compact})
                {
                    CaptureTarget(lens,buffer);
                    foreach (var site in new[]{lost,rival})
                    {
                        field.Rig.Frame(site.Position,30);
                        for (int i=0;i<5;i++) yield return null;
                        if (buffer==compact) Save(lens,buffer,site==rival?"RivalPostCompact":"LostPostCompact");
                        else Canvas.ForceUpdateCanvases();
                        var size=hud.rectTransform.rect.size;
                        Require((size-new Vector2(buffer.width,buffer.height)).sqrMagnitude<1 ? null : $"Unexpected post HUD size {size}");
                        CheckBadge(site);
                    }
                }
                foreach (int span in new[]{54,60,62})
                {
                    field.Rig.Frame(rival.Position,span);
                    for (int i=0;i<5;i++) yield return null;
                    Save(lens,compact,"RivalPostSpan"+span);
                    CheckBadge(rival,detail:false);
                }
            }
            finally
            {
                CaptureTarget(lens,target);
                compact.Release();
                Destroy(compact);
            }
        }

        // Four squads hold one two-storey farmhouse: the first pair takes windows on both
        // floors, the second fills the rest and spills outside. The roof lifts on the garrison with
        // the upper floor, then the ground floor under a hovered window. The house gets
        // sandbags and boards, two resident sections open fire and the garrison ducks
        // below the sills between rounds. Empty houses show their furnishings.
        static IEnumerator Houses(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            var away=new Vector2(1110,14);
            Point(mouse,away);
            while (game.Inbound.Deliveries<2) game.Tick();
            var squads=new Group[4];
            for (int n=0;n<squads.Length;n++)
            {
                for (int i=0;i<20*600 && game.RecruitError(Role.Line)!=null && game.RecruitError(Role.Line).StartsWith("Need");i++) game.Tick();
                Require(game.Deploy(Role.Line,out squads[n]));
            }
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && (house==null || (b.Door-squads[0].Position).sqrMagnitude<(house.Door-squads[0].Position).sqrMagnitude)) house=b;
            Motion crossing=default;
            for (int n=0;n<squads.Length;n++)
            {
                Require(game.Garrison(squads[n],house) ? null : $"Squad {n} hold order refused");
                if (n!=1) continue;
                for (int i=0;i<20*120 && house.Inside<squads[0].People.Length+squads[1].People.Length;i++)
                {
                    game.Tick();
                    if (crossing.CrossingDoor) continue;
                    var pose=game.FriendlyMotion(squads[0],0,1);
                    if (pose.CrossingDoor && (pose.Position-house.Doorway).sqrMagnitude<1) crossing=pose;
                }
            }
            WaitForPosts(game,house,house.Capacity);
            int upstairs=0;
            for (int i=0;i<house.Capacity;i++) if (house.Holders[i]!=null && house.Holders[i].Inside && house.Storey(i)>1) ++upstairs;
            Require(house.Inside==house.Capacity && upstairs>=4 ? null : $"{house.Name} holds {house.Inside}/{house.Capacity}, {upstairs} upstairs");
            float early=FieldView.ContactAlpha(Mathf.Lerp(FieldView.ContactHold,FieldView.FadeEnd,.25f));
            float late=FieldView.ContactAlpha(Mathf.Lerp(FieldView.ContactHold,FieldView.FadeEnd,.75f));
            Require(FieldView.ContactAlpha(.1f)==1 && FieldView.ContactAlpha(FieldView.ContactHold)==1 &&
                early<1 && early>late && late>0 && FieldView.ContactAlpha(FieldView.FadeEnd)==0
                ? null : "Last-pose fade not bounded");
            Debug.Log($"HOUSES {house.Name}: {house.Inside}/{house.Capacity} inside, {upstairs} upstairs");

            Vector2 Window(int post) => lens.WorldToScreenPoint(house.Window(post).World(game.Map.Natural(house.Center)+house.Floor+house.Storey(post)+1.2f));
            int Find(bool upper) { for (int i=0;i<house.Capacity;i++) if ((house.Storey(i)>1)==upper) return i; return 0; }
            IEnumerator Shot(string name,Vector2 cursor,int frames=40)
            {
                Point(mouse,cursor);
                for (int i=0;i<frames;i++) yield return null;
                Save(lens,target,name);
            }
            field.Act(Action.Group,squads[0].Id);
            field.Rig.Inspect(house.Center,false);
            for (int i=0;i<60;i++) yield return null;
            yield return Shot("HouseUpper",Window(Find(true)));
            yield return Shot("HouseGround",Window(Find(false)));
            var outsideSquad=squads.First(s=>s.Present>s.Held);
            field.Act(Action.Group,outsideSquad.Id);
            Point(mouse,Window(Find(false)));
            yield return null;
            field.Act(Action.Structure,house.Id);
            yield return null;
            var room=field.Display.ReportedRoom(house);
            int available=Mathf.Max(0,house.Capacity-squads.Where(g=>g.Garrison==house.Id).Sum(g=>g.Held));
            Require(room.HasValue && room.Value.free==available &&
                room.Value.outside==Mathf.Max(0,outsideSquad.Present-outsideSquad.Held-available) ?
                null : "Entry forecast disagreed with the garrison reports");
            Save(lens,target,"HouseCapacity");
            field.Act(Action.DismissHouse);
            field.Act(Action.Group,squads[0].Id);
            // Close up, the camera looks at the upper floor, then the ground floor.
            var up=field.Rig.North*6.5f;
            field.Rig.Inspect(house.Center+up,true);
            for (int i=0;i<60;i++) yield return null;
            yield return Shot("HouseUpperClose",Window(Find(true)));
            field.Rig.Inspect(house.Center,true);
            for (int i=0;i<60;i++) yield return null;
            yield return Shot("HouseGroundClose",Window(Find(false)));
            var keys=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            keys.MakeCurrent();
            int levels=house.RoofAccess ? 3 : 2;
            int Level() => field.View.LookingDownstairs(house) ? 0 : field.View.LookingAtRoof(house) ? 2 : 1;
            for (int toggle=0;toggle<levels;toggle++)
            {
                int level=Level();
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.V));
                yield return null;
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
                for (int i=0;i<20;i++) yield return null;
                Require(Level()==(level+1)%levels && field.Mode==Tool.Select ? null : "V did not switch occupied floors");
                if (Level()==2) Save(lens,target,"HouseRoofClose");
            }
            int lower=field.View.GlassIndices(house,false), upperCount=field.View.GlassIndices(house,true);
            Debug.Log($"SASH remaining indices ground={lower} upstairs={upperCount}");
            Require(lower==0 && upperCount==0 ? null : "Occupied window still has glazing");
            foreach (var other in game.Structures)
                if (other!=house && other.Model=="Farm" && other.Inside==0)
                    Require(field.View.GlassIndices(other,false)>0 ? null : "Shared glass changed on another house");
            var anchors=new System.Collections.Generic.List<(Group group,int index,Vector2 at)>();
            foreach (var group in squads)
                for (int i=0;i<group.People.Length;i++)
                    if (game.FriendlyMotion(group,i,1).Building==house.Id)
                        anchors.Add((group,i,field.View.Member(group,i).Ground()));
            Require(anchors.Count==house.Capacity ? null : $"Only {anchors.Count} window anchors");
            float movement=0;
            for (int n=0;n<180;++n)
            {
                yield return null;
                foreach (var anchor in anchors)
                    movement=Mathf.Max(movement,(field.View.Member(anchor.group,anchor.index).Ground()-anchor.at).magnitude);
            }
            Debug.Log($"SASH maximum planted movement {movement:F3} m");
            Require(movement<=.16f ? null : "Foot sliding at window");
            int overflow=0;
            foreach (var group in squads)
            for (int i=0;i<group.People.Length;i++)
            {
                var m=game.FriendlyMotion(group,i,1);
                if (m.Building>=0) continue;
                ++overflow;
                Debug.Log($"HOUSES overflow {group.Id}/{i}: {m.Pose} {m.Stance} {(m.Position-house.Center).magnitude:F1} m from the centre");
            }
            Require(overflow>0 && overflow+house.Inside==squads.Sum(g=>g.People.Length) ? null : $"Unexpected overflow: {overflow}");
            field.Selection.Clear();
            field.Rig.Frame(house.Center);
            yield return Shot("HouseOverflow",away,60);

            // Exercise the same projected marks on an occupied, rotated facade.
            var outward=(house.Door-house.Center).normalized.World(0);
            float ground=game.Map.Natural(house.Center);
            Vector3 Front(float x,float y) => house.ToWorld(new Vector2(x,-house.Half.y)).World(ground+y);
            var normal=(house.ToWorld(Vector2.down)-house.Center).World(0).normalized;
            bool Supported(float depth) => field.View.WallClearance(house.Id,Front(1,1.8f)+normal*depth,normal)>0;
            Require(!Supported(.0025f) && Supported(.0015f) && !Supported(-.0025f) && Supported(-.0015f)
                ? null : "Rotated plaster lost the 2 mm impact tolerance on one side");
            bool Stamp(float x,float y,float size=0,float depth=.5f)
            {
                var p=Front(x,y);
                var shot=new Shot(p+outward*4,p-outward*depth,1,game.Ticks,false,true,Weapon.Rifle,Strike.Wall,wallId:house.Id);
                return field.View.MarkForCheck(shot,size);
            }
            Require(!Stamp(0,1.7f) && !Stamp(-1.947f,1.8f) && !Stamp(1.947f,1.8f,.7f)
                ? null : "Mark attached to door or window");
            Require(!Stamp(1,10) && !Stamp(1,1.8f,0,-.15f) ? null : "Mark extrapolated or clamped onto facade");
            Require(!Stamp(1.6f,4.7f) && Stamp(0,4.7f) ? null : "Upper wall or sash misidentified");
            Require(Stamp(-1,1.8f) && Stamp(1,1.8f) && Stamp(-1.947f,.92f,.7f) && Stamp(.59f,1.65f,.7f)
                ? null : "Solid plaster missing on occupied house");
            field.SetPhase(field.Phase+.1f);
            yield return null;
            yield return null;
            int marks=field.View.VisibleWallSectors(house.Id);
            Require(marks>=48 ? null : $"Only {marks} visible wall sectors");
            var oldPosition=lens.transform.position;
            var oldRotation=lens.transform.rotation;
            float oldSize=lens.orthographicSize;
            var look=(Vector3.down*.25f-outward).normalized;
            lens.transform.SetPositionAndRotation(Front(0,2.2f)-look*8,Quaternion.LookRotation(look));
            lens.orthographicSize=3.9f;
            Save(lens,target,"WallMarks");
            Require(crossing.CrossingDoor ? null : "Missing entrance crossing");
            field.View.ReplayEntry(house,crossing);
            Require(!Stamp(0,1.7f,.7f) && field.View.VisibleWallSectors(house.Id)==marks ? null : "Mark on open door");
            Save(lens,target,"WallOpen");
            lens.transform.SetPositionAndRotation(oldPosition,oldRotation);
            lens.orthographicSize=oldSize;

            for (int visit=0;visit<2;visit++)
            {
                Require(game.Fortify(house));
                var job=game.WorksInProgress.Find(w=>w.Building==house);
                for (int i=0;i<20*90 && house.Fortification<=visit;i++) game.Tick();
                Require(house.Fortification==visit+1 ? null :
                    $"House work stalled on visit {visit+1} at {job.Progress:P0}");
                for (int i=0;i<20*4;i++) game.Tick();
                field.Act(Action.Group,squads[0].Id);
                field.Rig.Inspect(house.Center,true);
                for (int i=0;i<50;i++) yield return null;
                yield return Shot(visit==0 ? "HouseSandbags" : "HouseBunkered",Window(Find(false)));
                Require(field.View.VisibleWallSectors(house.Id)==0 ? null : "Wall marks floating in cutaway");
            }

            bool Showing(int level) => field.OpenRoofs.Contains(house.Id) && Level()==level;
            Require(Showing(0) ? null : "Expected the ground floor before the house encounter");
            // The downstairs cut hides the upper figures and stops sampling their poses.
            // Open both storeys before the encounter, then cut downstairs on pause.
            IEnumerator ShowFloor(bool upper)
            {
                field.Rig.Center(upper ? house.Center+up : house.Center);
                Point(mouse,Window(Find(upper)));
                for (int i=0;i<40;i++) yield return null;
                yield return posed;
            }
            field.Act(Action.Pause);
            yield return ShowFloor(true);
            Require(Showing(1) ? null : "Expected the upper floor before the house encounter");
            field.Act(Action.Pause);

            // Press opposite corners so the two pairs of walls have independent
            // contacts. One patrol can be down before the other wings react.
            for (int i=1;i<4;i+=2)
            {
                var corner=house.Corner(i);
                var front=(corner-house.Center).normalized;
                var enemy=game.StageCheck(-1,Role.Line,corner+front*11);
                foreach (var p in enemy.People) p.Facing=-front;
            }
            int most=0, fired=0, together=0, firstFrame=-1;
            for (int frame=0;frame<2400;frame++)
            {
                yield return null;
                yield return posed;
                int tick=game.Ticks;
                int ducked=0, firing=0;
                float strain=0;
                foreach (var h in house.Holders)
                {
                    if (h is not { AtPost:true, Mobile:true } || h.Team.Side!=game.Viewer || house.IsRoof(h.Post)) continue;
                    var pose=game.FriendlyMotion(game.OwnGroups[h.Team.Id],h.Slot,1);
                    if (pose.Pose!=Duty.Holding || pose.Diving || pose.Throwing) continue;
                    if (pose.Ducked) ++ducked;
                    else if (pose.Firing) ++firing;
                    strain=Mathf.Max(strain,h.Strain);
                }
                most=Mathf.Max(most,ducked);
                fired=Mathf.Max(fired,firing);
                if (firing>0) together=Mathf.Max(together,ducked);
                if (ducked>=3 && firing>=1 && Showing(firstFrame<0 ? 1 : 0))
                {
                    if (firstFrame>=0)
                    {
                        if (frame-firstFrame<150) continue;
                        Save(lens,target,"HouseFirefightLate");
                        break;
                    }
                    field.Act(Action.Pause);
                    // This pause lands after the canvas drew. Refresh it without advancing the pose.
                    field.Display.SetVerticesDirty();
                    Save(lens,target,"HouseFirefightUpper");
                    yield return ShowFloor(false);
                    Require(field.Paused && Showing(0) && game.Ticks==tick ? null :
                        $"House cutaway at level {Level()}, tick {game.Ticks}, expected downstairs at {tick}");
                    Save(lens,target,"HouseFirefight");
                    firstFrame=frame;
                    Debug.Log($"HOUSES firefight both floors at tick {tick}: {ducked} down below the sills, {firing} firing, most strain {strain:F2}");
                    field.Act(Action.Pause);
                }
            }
            Require(firstFrame>=0 ? null : $"no firefight from cover: at most {most} ducked, {fired} firing, {together} ducked during firing, floor {Level()}, house {house.Inside}, winner {game.Winner}, span {field.Rig.Span}, time {game.Seconds}");
            // The staged visitors are near the yard. Freeze the simulation for
            // the architecture tour so a match-end panel cannot hide the rooms.
            Require(game.Winner==0 ? null : "House scenario ended before inspection");
            if (!field.Paused) field.Act(Action.Pause);
            field.Rig.Inspect(house.Window(Find(false)),true);
            for (int i=0;i<40;i++) yield return null;
            yield return Shot("HouseWindow",Window(Find(false)),20);

            // Sample the new street, village, industrial and commercial models
            // alongside the original district buildings on the same trip.
            field.Selection.Clear();
            foreach (var model in new[]{"Farm","Mill","Barn","GoodsHall","Tenement","Schoolhouse","LoomWorks","PostOffice"})
            {
                Structure empty=null;
                foreach (var b in game.Structures)
                    if (b.Model==model && b!=house && b.Inside==0 && !b.Collapsed) { empty=b; break; }
                if (empty==null) continue;
                field.Rig.Inspect(empty.Center,false);
                if (empty.Plan!=null) yield return Shot(model+"Exterior",away,60);
                else for (int i=0;i<60;i++) yield return null;
                // Hover an upstairs window for the upper floor, a ground one for below.
                for (int floor=empty.TwoStorey ? 1 : 0;floor>=0;floor--)
                {
                    // A window can project under the sidebar or another roof.
                    // Verify the actual hover before saving an interior view.
                    bool opened=false;
                    for (int post=0;post<empty.Capacity;++post)
                    {
                        if (empty.Level(post)!=floor || !empty.Available(post)) continue;
                        var at=lens.WorldToScreenPoint(empty.Window(post).World(game.Map.Natural(empty.Center)+empty.Floor+empty.Storey(post)+1.2f));
                        Point(mouse,(Vector2)at);
                        for (int i=0;i<4;i++) yield return null;
                        if (field.HoveredStructure!=empty) continue;
                        if (empty.TwoStorey && field.View.LookingDownstairs(empty)!=(floor==0)) continue;
                        opened=true;
                        yield return Shot(model+(floor==1 ? "RoomsUpper" : "Rooms"),(Vector2)at);
                        break;
                    }
                    Require(opened ? null : $"Could not inspect {empty.Name}, floor {floor}");
                }
            }
            foreach (var terrace in game.Structures)
            {
                if (!terrace.RoofAccess || terrace.Inside!=0) continue;
                field.Rig.Inspect(terrace.Center+field.Rig.North*6.5f,true);
                yield return Shot("TerraceExterior",away,60);
                break;
            }
            field.Rig.Overview();
            Point(mouse,away);
            for (int i=0;i<60;i++) yield return null;
            Require(field.Rig.Wide ? null : "House capture never reached district zoom");
            int interiors=0;
            foreach (var r in FindObjectsByType<MeshRenderer>())
                if (r.enabled && r.name.Contains("_Rooms")) ++interiors;
            Debug.Log($"HOUSES district view draws {interiors} interiors");
            Require(interiors==0 ? null : $"{interiors} interiors drawn at district zoom");

            // At district zoom the panes themselves are too small to see.
            // Check the light actually sampled by the ground through a repair.
            var farm=game.Structures.First(b=>b.Model=="Farm" && b.Integrity==1 && b.Fortification==0 && b.Inside==0);
            var spill=(Texture2D)Shader.GetGlobalTexture("_LampSpill");
            var intact=spill.GetRawTextureData();
            foreach (float health in new[]{.65f,.4f,.15f,1f})
            {
                farm.Integrity=health;
                yield return null;
                yield return posed;
                bool unchanged=intact.SequenceEqual(spill.GetRawTextureData());
                Require(unchanged==!farm.Damaged ? null : $"Incorrect window light at integrity {health}");
            }
            Debug.Log("HOUSES window light survived minor damage, went out with the glass and returned on repair");

            // Both facades lose their front upper corner in the same frame.
            // Repair makes the plaster usable again without reviving old holes.
            var walls=game.Structures.Where(b=>(b.Model is "Farm" or "Mill") &&
                b.Integrity==1 && b.Fortification==0 && b.Inside==0).Take(2).ToArray();
            bool UpperMark(Structure b)
            {
                var p=b.ToWorld(new Vector2(2.5f,-b.Half.y)).World(game.Map.Natural(b.Center)+4.6f);
                var axis=(b.ToWorld(Vector2.down)-b.Center).World(0);
                return field.View.MarkForCheck(new Shot(p+axis,p-axis,1,game.Ticks,false,true,Weapon.Rifle,
                    Strike.Wall,wallId:b.Id),0);
            }
            foreach (var b in walls) Require(UpperMark(b) ? null : $"Missing upper plaster on {b.Name}");
            var counts=walls.Select(b=>field.View.VisibleWallSectors(b.Id)).ToArray();
            foreach (var b in walls) b.Integrity=.4f;
            yield return null;
            yield return posed;
            for (int i=0;i<walls.Length;i++)
            {
                var b=walls[i];
                Require(!UpperMark(b) && field.View.VisibleWallSectors(b.Id)<counts[i] ? null : $"Mark over breach on {b.Name}");
                counts[i]=field.View.VisibleWallSectors(b.Id);
                b.Integrity=1;
            }
            yield return null;
            yield return posed;
            for (int i=0;i<walls.Length;i++)
                Require(field.View.VisibleWallSectors(walls[i].Id)==counts[i] && UpperMark(walls[i])
                    ? null : $"Repair retained old wall marks or lost support on {walls[i].Name}");

            // After the farmhouse fight the rival can already cover the market.
            // Test entry and collapse on a fresh street with no other orders.
            field.Restart(new MatchRules(BattleMode.Conquest,versus:true));
            if (!field.Paused) field.Act(Action.Pause);
            yield return null;
            game=field.Game;
            var bazaar=game.Structures.Single(b=>b.Model=="GrandBazaar");
            var guards=game.StageCheck(1,Role.Line,bazaar.Door+new Vector2(10,-2));
            var unit=game.Groups[guards.Id];
            Require(game.Garrison(unit,bazaar) ? null : "Grand bazaar hold order refused");
            WaitForPosts(game,bazaar,guards.People.Length,guards);
            field.Act(Action.Group,guards.Id);
            field.Rig.Inspect(bazaar.Center,false);
            yield return Shot("GrandBazaarGarrison",away,60);
            Require(field.OpenRoofs.Contains(bazaar.Id) && guards.People.All(p=>p.Building==bazaar && p.AtPost)
                ? null : "Could not inspect the Grand bazaar garrison");

            field.Selection.Clear();
            bazaar.BreakOrigin=bazaar.Doorway;
            bazaar.PendingDamage=1;
            for (int i=0;i<15*Production.TicksPerSecond && !bazaar.Collapsed;i++) game.Tick();
            Require(bazaar.Collapsed && bazaar.Inside==0 && guards.Garrison==null && !game.Garrison(unit,bazaar)
                ? null : "Collapsed Grand bazaar still holds a garrison or accepts orders");
            foreach (var p in guards.People)
                Require(!p.Inside && p.Building==null && game.Map.Routes.Reachable(p.Position,bazaar.Door,Travel.Foot)
                    ? null : $"Guard {p.Slot} stranded at {p.Position} after the Grand bazaar collapsed");
            yield return Shot("GrandBazaarCollapsed",away);
            // Wait for the last wave of dust to clear the far side of the building.
            for (int i=0;i<7*Production.TicksPerSecond;i++) game.Tick();
            yield return Shot("GrandBazaarSettled",away);
            var debris=FindObjectsByType<MeshRenderer>().FirstOrDefault(r=>r.enabled && r.name.EndsWith("_Rubble") &&
                (r.bounds.center.Ground()-bazaar.Center).sqrMagnitude<.01f);
            bool Blocked(float y) => ShotPath.Crosses(game.Map,bazaar,bazaar.Door.World(y),bazaar.Center.World(y));
            Require(debris && (debris.localBounds.extents.Ground()-bazaar.Half).sqrMagnitude<.01f &&
                Blocked(debris.bounds.max.y-.05f) && !Blocked(debris.bounds.max.y+.05f)
                ? null : "Settled Grand bazaar debris disagrees with the footprint or firing height");
        }

        // Excavator construction, from a blocked plot through the finished shell.
        static IEnumerator Placing(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            while (game.Inbound.Deliveries<2) game.Tick();
            game.Company.Supplies+=600;
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            var home=game.Map.Layout.home;
            var site=game.FindSite(game.Company,Works.Bunkhouse,home,field.Rig.Bearing,18) ?? throw new Exception("No bunkhouse plot");
            Vector2 Screen(Vector2 at) => lens.WorldToScreenPoint(at.World(game.Map.Natural(at)));
            field.Rig.Inspect(site,false);
            for (int i=0;i<60;i++) yield return null;
            field.Act(Action.Build);
            field.Act(Action.Blueprint,(int)Works.Bunkhouse);
            var far=Vector2.Lerp(home,game.Map.Size.Mirror(home),.36f);
            field.Rig.Center(far);
            for (int i=0;i<6;i++) { Point(mouse,Screen(far)); yield return null; }
            var buildHud=FindAnyObjectByType<FieldHud>();
            Require(field.Invalid==Skirmish.OutsideArea && !buildHud.Keys && buildHud.OpenPanel==Action.Ground &&
                !string.IsNullOrEmpty(buildHud.PlacementGuide(0).action) ?
                null : "No distance to available ground / "+field.Invalid);
            Save(lens,target,"OutsideArea");
            Point(mouse,buildHud.ControlCenter(Action.FindGround));
            yield return null;
            Require(field.OverHud && field.Invalid==null && field.AccessLength==0 &&
                !field.transform.Find("Match").Cast<Transform>().Any(t=>t.name==field.Plan.Model && t.gameObject.activeInHierarchy) ?
                null : "Building preview stayed on the field under the panel");
            Point(mouse,Screen(far));
            yield return null;
            Require(!field.OverHud && field.Invalid==Skirmish.OutsideArea ?
                null : "Returning to the field missed the first placement refusal");
            yield return Click(mouse,buildHud.ControlCenter(Action.FindGround));
            for (int i=0;i<55;i++) yield return null;
            Require(game.InBaseArea(game.Company,field.Rig.Focus) ? null : "Find open ground failed");
            field.Rig.Center(game.Sites[0].Position);
            for (int i=0;i<44;i++) { Point(mouse,Screen(game.Sites[0].Position)); yield return null; }
            var suggested=field.NearbyPlot;
            Require(suggested.HasValue && field.Invalid!=null &&
                game.CheckWork(Works.Bunkhouse,suggested.Value,suggested.Value,null,field.BuildYaw)==null?
                null:"No legal alternative for occupied ground / "+field.Invalid);
            Save(lens,target,"NearbySite");
            var fitKeys=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(fitKeys,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.C));
            yield return null;
            Require(field.UsingPlot && field.Invalid==null && field.BuildPoint==suggested.Value?null:"C did not snap to the green site");
            Save(lens,target,"SnappedSite");
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(fitKeys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
            Require(!field.UsingPlot && field.Invalid!=null?null:"C release moved the original site");
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(fitKeys,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.C));
            yield return null;
            var accepted=field.BuildPoint;
            int pending=game.WorksInProgress.Count;
            Point(mouse,field.Pointer,0,true);
            yield return null;
            Point(mouse,field.Pointer);
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(fitKeys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            Require(game.WorksInProgress.Count==pending+1 && game.WorksInProgress[pending].Start==accepted &&
                accepted==suggested.Value?null:"Green plot changed on click");
            game.Cancel(game.WorksInProgress[pending]);
            field.Act(Action.Blueprint,(int)Works.Bunkhouse);
            field.Rig.Center(site);
            Point(mouse,Screen(site));
            for (int i=0;i<40;i++) { Point(mouse,Screen(site)); yield return null; }
            Require(field.Invalid==null ? null : "Bunkhouse preview refused: "+field.Invalid);
            // Follow the orthographic rays back to the viewer.
            Vector2 Viewer() => -lens.transform.forward.Ground().normalized;
            float CheckEntrance(Works type)
            {
                Require(field.Mode==Tool.Build && field.Construction==type && field.Invalid==null && field.Conversion==null &&
                    !field.UsingPlot && !field.FreePlacement && field.BuildPoint==field.WorldMouse &&
                    (!field.From.Attached || field.AccessLength>0) ? null :
                    $"Expected an open {type} plot at {field.WorldMouse}, got {field.BuildPoint} / {field.Invalid}");
                // A finished base has the same model name. Only the ghost is at this open plot.
                var ghost=field.transform.Find("Match").Cast<Transform>().SingleOrDefault(t=>
                    t.gameObject.activeInHierarchy && t.name==field.Plan.Model && t.position.Ground()==field.BuildPoint);
                Require(ghost && ghost.GetComponentsInChildren<Renderer>().Any(r=>r.enabled) ? null : $"Missing {type} ghost");
                // Art/works.py puts the tent openings and the bunkhouse door on local -Z.
                var door=ghost.TransformVector(Vector3.back).Ground().normalized;
                Require(Vector2.Dot(door,Viewer())>.99999f ? null : $"{type} entrance faces {door}, viewer is {Viewer()}");
                return ghost.eulerAngles.y;
            }
            CheckEntrance(Works.Bunkhouse);
            Save(lens,target,"PlaceBunkhouse");
            var keys=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            keys.MakeCurrent();
            float initial=field.BuildYaw;
            float heldSeconds=0;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState(
                UnityEngine.InputSystem.Key.E,UnityEngine.InputSystem.Key.V));
            for (int i=0;i<6;i++)
            {
                Point(mouse,Screen(site+field.Rig.Right*(i*.13f)));
                yield return null;
                // Capture sets the simulation dt, not the real-time input clock.
                heldSeconds+=Mathf.Min(Time.unscaledDeltaTime,.05f);
                float rotation=Mathf.DeltaAngle(initial,field.BuildYaw);
                Require(rotation>0 && Mathf.Abs(rotation-75*heldSeconds)<.05f ? null :
                    $"Continuous turn: {rotation} degrees in {heldSeconds}s");
                Require((field.BuildPoint-field.WorldMouse).sqrMagnitude<.00001f ? null : "Free placement moved cursor");
            }
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
            field.Act(Action.Back);

            // Leave build mode for a frame so the rig owns rotation again.
            bool paused=field.Paused;
            if (!paused) field.Act(Action.Pause);
            yield return null;
            void TurnView(float spin)
            {
                for (int i=0;i<6;i++) field.Rig.Steer(.05f,new CameraInput { Spin=spin });
            }
            var original=Viewer();
            TurnView(-1);
            var turned=Viewer();
            Require(Vector2.Angle(original,turned)>10 && Mathf.Abs(turned.x)>.1f && Mathf.Abs(turned.y)>.1f ?
                null : $"Expected an oblique view after turning from {original} to {turned}");
            foreach (var (type,shot) in new[]{ (Works.Clinic,"PlaceClinic"), (Works.ForwardBase,"PlaceForwardBase"),
                (Works.Bunkhouse,"PlaceBunkhouseTurned") })
            {
                field.Act(Action.Blueprint,(int)type);
                yield return null;
                var plot=game.FindSite(game.Company,type,home,field.BuildYaw,18);
                Require(plot.HasValue ? null : $"No open ground for {type}");
                field.Rig.Center(plot.Value);
                for (int i=0;i<4;i++) { Point(mouse,Screen(plot.Value)); yield return null; }
                float preview=CheckEntrance(type);
                Save(lens,target,shot);
                var point=field.BuildPoint;
                var orders=game.OwnGroups.Where(g=>g.Role!=Role.Mole).Select(g=>g.Issued).ToArray();
                yield return Click(mouse,field.Pointer);
                Require(game.OwnGroups.Where(g=>g.Role!=Role.Mole).Select(g=>g.Issued).SequenceEqual(orders) ? null : $"{type} reassigned a squad");
                var job=game.WorkAt(point);
                Require(job!=null && job.Type==type && job.Start==point && Mathf.Abs(Mathf.DeltaAngle(preview,job.Yaw))<.01f ?
                    null : $"{type} click at {point}: ghost yaw {preview}, work yaw {job?.Yaw}");
                if (type!=Works.Bunkhouse)
                {
                    game.Cancel(job);
                    Require(game.WorksInProgress.Count==pending ? null : $"{type} left work after cancellation");
                    continue;
                }
                Point(mouse,new Vector2(8,24));
                yield return null;
                var body=field.transform.Find("Match").Cast<Transform>().Single(t=>
                    t.gameObject.activeInHierarchy && t.name==job.Plan.Model && t.position.Ground()==point);
                var parts=body.GetComponentsInChildren<Renderer>();
                bool Visible(string suffix) => parts.Any(r=>r.enabled && r.name.EndsWith(suffix,StringComparison.Ordinal));
                Require(field.Paused && job.Progress==0 && Visible("_Site") && !Visible("_Frame") ? null : "Site skipped mark-out");
                Save(lens,target,"PlaceStakes");
                // Keep the pressure test about presence. Shots would leave a
                // separate suppression timer after the vehicle withdraws.
                foreach (var section in game.Sections(game.Viewer)) section.HoldFire=true;
                for (int i=0;i<90*Production.TicksPerSecond && !job.Excavating;i++) game.Tick();
                Require(job.Excavating ? null : $"Bunkhouse waiting / {game.ExcavatorStatus(job)}");
                float started=job.Done;
                var intruder=game.StageCheck(-1,Role.Hauler,point+Vector2.up*10);
                game.Tick();
                yield return null;
                Require(started>0 && job.Stalled && job.Contested && job.Done==started ? null : "Enemy presence did not stop work");
                Save(lens,target,"PlaceContested");
                intruder.Safe=true;
                game.Tick();
                yield return null;
                Require(!job.Stalled && !job.Contested && job.Done>started ? null : "Work did not resume after withdrawal");
                Save(lens,target,"PlaceResumed");
                foreach (var section in game.Sections(game.Viewer)) section.HoldFire=false;
                int speed=FieldGame.SpeedChoice(field.SpeedStep);
                field.Act(Action.Speed,FieldGame.MaxSpeed);
                field.Act(Action.Pause);
                foreach (var (progress,name) in new[]{ (.60f,"PlaceFrame"),(.88f,"PlaceCladding"),(1f,"PlaceComplete") })
                {
                    for (int frame=0;frame<60*30 && job.Progress<progress;frame++) yield return null;
                    Require(job.Progress>=progress && (progress<1
                        ? !Visible("_Site") && Visible("_Frame") && Visible("Work in place")
                        : !game.WorksInProgress.Contains(job) && game.Sites.Any(s=>s.Type==type && s.Position==point &&
                            Mathf.Abs(Mathf.DeltaAngle(preview,s.Yaw))<.01f)) ? null : $"Missing {name} at {job.Progress:P0}");
                    Save(lens,target,name);
                }
                field.Act(Action.Pause);
                field.Act(Action.Speed,speed);
            }
            TurnView(1);
            field.Rig.Center(site);
            Require(Vector2.Dot(original,Viewer())>.99999f ? null : "Placement camera did not return");
            if (!paused) field.Act(Action.Pause);

            field.Act(Action.Tab,0);
            field.Act(Action.Blueprint,(int)Works.Outpost);
            yield return null;
            yield return Click(mouse,buildHud.ControlCenter(Action.WatchPreset,0));
            yield return Click(mouse,buildHud.ControlCenter(Action.PostTeam,(int)Role.Medic));
            Require(field.Watch.Has(Role.Medic) && !field.Watch.Has(Role.Line)?null:"Custom watch did not stick");
            var hub=game.Map.TrenchHubs[0].Center;
            // Choose an available footprint before moving the camera; at
            // inspection scale most of the perimeter is outside the frame.
            var forecast=new System.Collections.Generic.List<Vector2>();
            float heading=field.Rig.Bearing+180;
            for (int i=0;i<72;i++)
            {
                var candidate=hub+Footprint.ToWorld(Vector2.up*22,Vector2.zero,i*5);
                var at=game.Settle(Works.Outpost,candidate,heading,out float angle);
                if (game.CheckWork(Works.Outpost,at,at,null,angle)!=null ||
                    game.PreviewAccess(Works.Outpost,at,angle,forecast,out _,out _)==0) continue;
                field.Rig.Inspect(candidate,false);
                for (int frame=0;frame<40;frame++) { Point(mouse,Screen(candidate)); yield return null; }
                if (field.AccessLength>0) break;
            }
            Require(field.AccessLength>0 ? null : $"No outpost access preview: {field.Mode} at {field.BuildPoint}, {field.Invalid}, HUD {field.OverHud}");
            int total=Skirmish.Price(Works.Outpost)+Skirmish.Price(Works.Trench,field.AccessLength);
            Save(lens,target,"PlaceAccess");
            Require(buildHud.PlacementPrice(field.PreviewLength).Contains(total.ToString())
                ? null : "Connected outpost price missing");
            var keyboard=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            keyboard.MakeCurrent();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.V));
            yield return null;
            Require(field.Mode==Tool.Build && field.AccessLength==0 ? null : "V kept the access trench");
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
            Require(field.AccessLength>0 ? null : "Access preview did not return after V");
            var pointer=field.Pointer;
            Point(mouse,pointer,0,true);
            yield return null;
            var footprint=field.BuildPoint;
            float yaw=field.BuildYaw, supplies=game.Supplies;
            int count=game.WorksInProgress.Count;
            int quoted=Skirmish.Price(Works.Outpost)+Skirmish.Price(Works.Trench,field.AccessLength);
            Point(mouse,pointer);
            yield return null;
            var works=game.WorksInProgress;
            Require(works.Count==count+2 && works[count].Start==footprint && works[count].Yaw==yaw &&
                works[count+1].Type==Works.Trench && Mathf.Abs(supplies-game.Supplies-quoted)<.01f ?
                null : $"Outpost release differs from preview: {works.Count-count} jobs, {supplies-game.Supplies} vs {quoted}");

            Require(works[count].Watch.Has(Role.Medic) && !works[count].Watch.Has(Role.Line)?null:"Order dropped the planned watch");
            for (int frame=0;frame<6;frame++) yield return null;
            yield return Click(mouse,buildHud.ControlCenter(Action.PlanWatch,works[count].Ticket));
            Require(buildHud.WatchJob==works[count]?null:"Could not edit an unfinished outpost");
            yield return Click(mouse,buildHud.ControlCenter(Action.PostTeam,(int)Role.Line));
            Require(works[count].Watch.Has(Role.Line) && works[count].Watch.Has(Role.Medic)?null:"In-progress watch edit failed");
            // A teammate removes infantry while our button still says Remove.
            Require(game.SetWatch(works[count],works[count].Watch.With(Role.Line,false)));
            field.Act(Action.PostTeam,(int)Role.Line);
            Require(!works[count].Watch.Has(Role.Line) && works[count].Watch.Has(Role.Medic)?null:"Remove re-added a teammate's cancelled team");
            yield return Click(mouse,buildHud.ControlCenter(Action.PostTeam,(int)Role.Line));
            Require(works[count].Watch.Has(Role.Line)?null:"Could not add the team again after the plan refreshed");
            Point(mouse,new Vector2(8,24));
            yield return null;
            Save(lens,target,"WatchPlan");
            field.Act(Action.Back);
            game.Cancel(works[count]);
            Require(works.Count==count ? null : "Cancelled plan left its access trench in the queue");
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && (house==null || (b.Center-home).sqrMagnitude<(house.Center-home).sqrMagnitude)) house=b;
            var squad=game.StageCheck(1,Role.Line,house.Door+(house.Door-house.Center).normalized*4);
            for (int i=0;i<20*3;i++) game.Tick();
            field.Rig.Inspect(house.Center,false);
            for (int i=0;i<60;i++) yield return null;
            field.Act(Action.Build);
            field.Act(Action.Tab,1);
            field.Act(Action.Blueprint,(int)Works.MGNest);
            for (int i=0;i<40;i++) { Point(mouse,Screen(house.Center)); yield return null; }
            Require(field.Invalid!=null && field.Invalid!=Skirmish.OutsideArea ? null : "Nest on a farmhouse: "+field.Invalid);
            Save(lens,target,"PlaceRefused");
            var match=field.transform.Find("Match");
            var marks=match.Find("Orders").GetComponent<MeshFilter>().sharedMesh;
            Require(!marks.colors.Contains(FieldMarks.GunWash) ? null : "Refused nest showed a firing fan");

            void CheckNest(bool slope)
            {
                var at=field.BuildPoint;
                var nest=match.Cast<Transform>().Single(t=>t.gameObject.activeInHierarchy &&
                    t.name==field.Plan.Model && t.position.Ground()==at);
                var muzzle=nest.TransformPoint(new Vector3(0,1.295f,1.85f));
                var mount=new TrenchHub(field.Plan,at,field.BuildYaw,game.Viewer);
                Require(field.Invalid==null && FieldMarks.TryGunOrigin(game.Map,mount,out var origin) &&
                    Vector3.Distance(muzzle,origin)<.001f ? null : $"Nest moved off its firing port at {at} / {field.Invalid}");
                if (slope)
                {
                    var fill=nest.Find("Packed earth").GetComponent<Renderer>();
                    float low=game.Map.RootHeight(at-field.Rig.North*1.2f);
                    Require(fill.enabled && fill.bounds.min.y<=low && low<nest.position.y-.06f &&
                        Mathf.Abs(fill.bounds.max.y-nest.position.y)<.001f ? null : "Nest lost its downhill footing");
                }
                var colors=marks.colors;
                var vertices=marks.vertices;
                var bounds=match.Find("Orders").GetComponent<MeshRenderer>().bounds;
                bounds.Expand(.002f);
                bool fan=false;
                for (int i=0;i<colors.Length;i++)
                {
                    if (colors[i]!=FieldMarks.GunWash) continue;
                    var p=vertices[i];
                    Require(bounds.Contains(p) ? null : $"Firing sector culled at {p}, bounds {bounds}");
                    fan|=Vector2.Distance(p.Ground(),muzzle.Ground())<.002f;
                    Require(Vector2.Dot(p.Ground()-muzzle.Ground(),nest.forward.Ground())>=-.001f &&
                        p.y>=game.Map.DugHeight(p.Ground()) ? null : $"Fan left the barrel or ground at {p}");
                }
                Require(fan ? null : "No firing sector at the visible barrel");
            }

            var yard=game.Map.TrenchHubs[0];
            for (int face=0;face<yard.Faces;face++)
            {
                var raw=yard.Port(face)+yard.Normal(face)*(field.Plan.Depth*.5f+TrenchHub.Apron+.4f);
                field.Rig.Center(raw);
                Point(mouse,Screen(raw));
                yield return null;
                if (field.From.Attached && field.Invalid==null) break;
            }
            Require(field.From.Attached && field.Fitted ? null : "No rear socket snap on the base");
            CheckNest(false);
            Save(lens,target,"PlaceNestSnap");

            // The yard is graded flat. Find a real rise near the farmhouse,
            // with the downhill face towards the lens and both bearings legal.
            Vector2? hill=null;
            for (int r=14;r<=28 && !hill.HasValue;r+=2)
            for (int i=0;i<96;i++)
            {
                var p=Footprint.ToWorld(Vector2.up*r,house.Center,i*3.75f);
                var across=field.Rig.North*1.2f;
                float bed=game.Map.Natural(p);
                if (game.Map.RootHeight(p-across)>bed-.09f || game.Map.RootHeight(p+across)<bed+.09f ||
                    game.CheckWork(Works.MGNest,p,p,yaw:heading)!=null ||
                    game.CheckWork(Works.MGNest,p,p,yaw:heading+90)!=null) continue;
                hill=p;
                break;
            }
            Require(hill.HasValue ? null : "No sloping gun plot");
            field.Rig.Center(hill.Value);
            Point(mouse,Screen(hill.Value));
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.V));
            yield return null;
            CheckNest(true);
            Save(lens,target,"PlaceNestSlope");
            float beforeTurn=field.BuildYaw;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(
                UnityEngine.InputSystem.Key.V,UnityEngine.InputSystem.Key.R));
            yield return null;
            Require(Mathf.Abs(Mathf.DeltaAngle(beforeTurn,field.BuildYaw)-90)<.01f ? null : "Missed the gun turn");
            CheckNest(true);
            Save(lens,target,"PlaceNestTurn");
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            field.Act(Action.Back);

            var a=game.FindSite(game.Company,Works.Bunker,squad.Position,0,6) ?? squad.Position;
            field.Rig.Inspect(a,false);
            for (int i=0;i<60;i++) yield return null;
            // A 9 m wall that fits and stays well inside the field of view.
            var run=Vector2.right*9;
            for (int k=0;k<16;k++)
            {
                var d=new Vector2(Mathf.Cos(k*Mathf.PI/8),Mathf.Sin(k*Mathf.PI/8))*9;
                Vector2 from=Screen(a), to=Screen(a+d);
                if (to.x>120 && to.x<1000 && to.y>140 && to.y<760 && game.CheckWork(Works.Sandbags,a,a+d)==null) { run=d; break; }
            }
            field.Act(Action.Build);
            field.Act(Action.Tab,1);
            field.Act(Action.Blueprint,(int)Works.Sandbags);
            for (int i=0;i<10;i++) { Point(mouse,Screen(a)); yield return null; }
            string State() => $"mode {field.Mode} over {field.OverHud} modal {field.Modal} dragging {field.Dragging} pointer {field.Pointer} aim {Screen(a)} invalid '{field.Invalid}'";
            Debug.Log("Line drag before: "+State());
            for (int i=0;i<=24;i++)
            {
                Point(mouse,Screen(a+run*(i/24f)),0,true);
                yield return null;
            }
            for (int i=0;i<10;i++) { Point(mouse,Screen(a+run),0,true); yield return null; }
            Debug.Log("Line drag during: "+State());
            Require(field.Dragging && field.Mode==Tool.Build && !field.OverHud && field.Invalid==null &&
                field.PreviewLength>=8 ? null : "Sandbag drag did not register: "+State());
            Save(lens,target,"PlaceLine");
            field.Act(Action.Back);
            Point(mouse,new Vector2(80,80));
            for (int i=0;i<5;i++) yield return null;
            Require(!field.Dragging && !works.Any(w=>w.Type==Works.Sandbags) ? null : "Cancelled wall placed on release");
            if (field.Mode==Tool.Build) field.Act(Action.Back);

            var anchor=squad.Position;
            var nearby=game.Groups[squad.Id];
            int issued=nearby.Issued;
            var defences=new System.Collections.Generic.List<Assignment>();
            foreach (var type in new[]{ Works.MGNest, Works.Bunker, Works.Outpost })
            {
                var spot=game.FindSite(game.Company,type==Works.MGNest ? Works.Bunker : type,anchor,heading,5);
                Require(spot.HasValue ? null : "No room for "+type);
                Require(game.Commission(type,spot.Value,spot.Value,null,heading));
                var job=game.WorkAt(spot.Value);
                Require(job!=null && job.Type==type && job.Start==spot.Value ? null : "Wrong site booked for "+type);
                defences.Add(job);
            }
            game.Tick();
            Require(nearby.Issued==issued && defences.All(w=>w.Done==0) ? null : "Booking a defence moved troops or built without the excavator");
            // Join the first site through its actual field marker. The squad can
            // arrive before the machine, but must wait for it to start building.
            field.Act(Action.Group,nearby.Id);
            field.Rig.Inspect(defences[0].Start,false);
            for (int i=0;i<60;i++) yield return null;
            var marker=buildHud.ControlCenter(Action.WorkSite,defences[0].Ticket);
            Point(mouse,marker);
            yield return null;
            PressRight(mouse,marker);
            yield return null;
            Point(mouse,new Vector2(8,24));
            yield return null;
            Require(nearby.Issued==issued+1 && nearby.Order==Intent.Work ? null : $"Site did not accept helpers / {field.Message}");
            bool helped=false;
            for (int i=0;i<240*Production.TicksPerSecond && defences.Any(w=>w.Progress<1);i++)
            {
                game.Tick();
                Require(defences.Count(w=>w.Excavating && w.Progress<1)<=1 ? null : "One machine worked at multiple sites");
                if (helped || defences[0].Helpers==0) continue;
                Require(defences[0].Excavating ? null : "Helpers built without the machine");
                helped=true;
                for (int frame=0;frame<8;frame++) yield return null;
                Save(lens,target,"WorkCrew");
            }
            Require(helped ? null : $"No infantry helped at the gun pit / {nearby.Activity} / {game.ExcavatorStatus(defences[0])}");
            foreach (var w in defences)
                Require(w.Progress==1 && !works.Contains(w) && game.Structures.Any(b=>b.BuiltBy==game.Viewer &&
                    b.Center==w.Start && b.Model==w.Plan.Model && !b.Collapsed) ? null :
                    $"{w.Type} at {w.Start} unfinished at {w.Progress:P0}, stalled {w.Stalled}, contested {w.Contested}");
            field.Rig.Inspect(anchor,false);
            for (int i=0;i<90;i++) yield return null;
            Save(lens,target,"WorkSizes");

            // Upgrade the pit we actually built. Leave only the price difference
            // in the yard so buying a second, independent gun cannot pass.
            var pit=game.Structures.Single(b=>b.Center==defences[0].Start && b.Model=="MGNest");
            var bunker=Blueprint.Of(Works.Bunker);
            if (!field.Paused) field.Act(Action.Pause);
            game.Company.Supplies=bunker.ConversionCost;
            Require(game.AdaptError(pit,Works.Bunker));
            field.Rig.Inspect(pit.Center,false);
            for (int i=0;i<60;i++) yield return null;
            Point(mouse,Screen(pit.Center));
            yield return null;
            field.Act(Action.Structure,pit.Id);
            for (int i=0;i<4;i++) yield return null;
            Require(marks.colors.Contains(FieldMarks.GunWash) ? null : "No firing arc for the existing nest");
            Save(lens,target,"NestArc");
            var upgrade=buildHud.ControlCenter(Action.Adapt,(int)Works.Bunker);
            Point(mouse,upgrade);
            for (int i=0;i<4;i++) yield return null;
            Require(field.PreviewUpgrade && marks.colors.Contains(FieldMarks.GunWash) && game.Supplies==bunker.ConversionCost ?
                null : "Roof preview missing or charged on hover");
            Save(lens,target,"NestUpgrade");
            yield return Click(mouse,upgrade);
            var roof=game.WorkAt(pit.Center);
            Require(roof is { Hardening:true } && roof.Building==pit && game.Supplies==0 ?
                null : "Bunker upgrade did not book against the pit / "+field.Message);
            yield return Click(mouse,buildHud.ControlCenter(Action.WorkSite,roof.Ticket));
            Require(buildHud.InspectedJob==roof && buildHud.HasPanelControl(Action.CancelWork,roof.Ticket) &&
                roof.CancellationRefund==bunker.ConversionCost ? null : "Site did not expose the unworked refund");
            Save(lens,target,"BunkerJob");
            yield return CompactStation(lens,"BunkerJobShort",Action.CancelWork,roof.Ticket,585,338);
            yield return Click(mouse,buildHud.ControlCenter(Action.CancelWork,roof.Ticket));
            Require(game.WorkAt(pit.Center)==null && game.Supplies==bunker.ConversionCost && pit.Model=="MGNest" &&
                buildHud.InspectedJob==null ? null : "Cancelling the job lost the nest or its refund");

            field.Act(Action.Tab,1);
            field.Act(Action.Blueprint,(int)Works.Bunker);
            for (int i=0;i<5;i++) { Point(mouse,Screen(pit.Center)); yield return null; }
            Require(field.Conversion==pit && field.Invalid==null ? null : "Blueprint missed the existing nest / "+field.Invalid);
            Save(lens,target,"NestPlan");
            yield return Click(mouse,Screen(pit.Center));
            roof=game.WorkAt(pit.Center);
            Require(roof is { Hardening:true } && roof.Building==pit && game.Supplies==0 ?
                null : "Bunker blueprint did not use the refunded supplies / "+field.Message);
            Point(mouse,new Vector2(8,24));
            for (int i=0;i<120*Production.TicksPerSecond && roof.Progress<.76f;i++) game.Tick();
            Require(roof.Excavating && pit.Model=="MGNest" && game.WorkSeconds(roof)>0 ?
                null : "Roof stalled / "+game.ExcavatorStatus(roof));
            for (int i=0;i<6;i++) yield return null;
            yield return Click(mouse,buildHud.ControlCenter(Action.WorkSite,roof.Ticket));
            Require(buildHud.InspectedJob==roof && game.AssignedExcavator(roof) is Group crew &&
                buildHud.HasPanelControl(Action.LocateTeam,crew.Id) && roof.CancellationRefund<bunker.ConversionCost ?
                null : "Active upgrade missing worker or partial refund");
            Save(lens,target,"BunkerWorks");
            for (int i=0;i<30*Production.TicksPerSecond && works.Contains(roof);i++) game.Tick();
            yield return null;
            yield return posed;
            Require(!works.Contains(roof) && buildHud.InspectedJob==null && pit.Model=="Bunker" && pit.Capacity==5 && pit.Yaw==defences[0].Yaw &&
                game.Structures[pit.Id]==pit && match.Cast<Transform>().Any(t=>t.name==bunker.Model &&
                    t.position.Ground()==pit.Center && t.gameObject.activeInHierarchy) ? null : "Bunker did not replace the pit in place");
            var guards=pit.Holders.Where(p=>p is { Inside:true }).ToArray();
            Require(guards.Length==3 ? null : $"Roof displaced the original crew ({guards.Length}/3)");
            foreach (var guard in guards)
            {
                float floor=game.Map.Natural(pit.Center)+pit.Floor+guard.Lift;
                float drawn=field.View.Member(game.Groups[guard.Team.Id],guard.Slot).y;
                Require(Mathf.Abs(drawn-floor)<.01f ? null : $"Guard {guard.Slot} stood at {drawn:F2}, bunker floor {floor:F2}");
            }
            Save(lens,target,"BunkerHandover");
            // Let both the local roll call and its radio message reach HQ.
            bool Reported() => nearby.Garrison==pit.Id && nearby.GarrisonName==pit.Name && nearby.Held==pit.Capacity && !nearby.EnRoute;
            for (int i=0;i<20*Production.TicksPerSecond && !Reported();i++) game.Tick();
            for (int i=0;i<6;i++) yield return null;
            Require(pit.Inside==5 && Reported() && guards.All(p=>p.Building==pit && p.AtPost) ?
                null : $"Crew failed to fill bunker / {nearby.Activity}, {pit.Inside} inside, {nearby.Held} reported");
            Save(lens,target,"BunkerReady");
            if (!paused) field.Act(Action.Pause);
        }

        static IEnumerator Base(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            while (game.Inbound.Deliveries<2) game.Tick();
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            var home=game.Map.Layout.home;
            var site=game.FindSite(game.Company,Works.Bunkhouse,home,field.Rig.Bearing,16) ?? throw new Exception("No bunkhouse plot");
            field.Rig.Center(site+new Vector2(4,-2));
            field.Act(Action.Build);
            for (int i=0;i<20;i++) yield return null;
            field.Act(Action.Blueprint,(int)Works.Bunkhouse);
            var spot=lens.WorldToScreenPoint(site.World(game.Map.Natural(site)));
            UnityEngine.InputSystem.LowLevel.InputState.Change(mouse.position,(Vector2)spot);
            for (int i=0;i<30;i++) yield return null;
            Save(lens,target,"Placing");
            float yaw=field.BuildYaw;
            field.Act(Action.Back);
            UnityEngine.InputSystem.LowLevel.InputState.Change(mouse.position,new Vector2(80,80));
            Require(game.Commission(Works.Bunkhouse,site,site,null,yaw));
            Assignment job=game.WorksInProgress[game.WorksInProgress.Count-1];
            for (int i=0;i<20*120 && job.Progress<.2f;i++) game.Tick();
            for (int i=0;i<20;i++) yield return null;
            Save(lens,target,"Site");
            for (int i=0;i<20*120 && job.Progress<.65f;i++) game.Tick();
            for (int i=0;i<20;i++) yield return null;
            Save(lens,target,"Frame");
            for (int i=0;i<20*120 && game.Producer(Works.Bunkhouse)==null;i++) game.Tick();
            Require(game.Producer(Works.Bunkhouse)==null ? "Bunkhouse never finished" : null);
            for (int i=0;i<20*30 && game.BuildError(Works.Sandbags)!=null;i++) game.Tick();
            var a=site+new Vector2(-7,-9);
            var b=a+new Vector2(12,0);
            for (int i=0;i<40 && game.CheckWork(Works.Sandbags,a,b)!=null;i++) { a+=new Vector2(1,-1); b=a+new Vector2(12,0); }
            Require(game.Commission(Works.Sandbags,a,b));
            for (int i=0;i<20*90 && game.Map.Defences.Count==0;i++) game.Tick();
            field.Act(Action.Buy,(int)Role.Line);
            for (int i=0;i<20*(Skirmish.Duration(Role.Line)+1);i++) game.Tick();
            for (int i=0;i<30;i++) yield return null;
            Save(lens,target,"BunkhouseFinished");
            field.Act(Action.Tab,1);
            for (int i=0;i<10;i++) yield return null;
            Save(lens,target,"Defences");
            field.Act(Action.Back);

            // One excavator follows two orders sharing a trench junction.
            System.Collections.Generic.List<Vector2> line=null, branch=null;
            for (int i=0;i<400 && branch==null;i++)
            {
                float angle=i*2.39996f, reach=20+i*.25f;
                var p=site+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                var l=new System.Collections.Generic.List<Vector2>{ p, p+new Vector2(10,3), p+new Vector2(22,0) };
                var br=new System.Collections.Generic.List<Vector2>{ p+new Vector2(11,5.5f), p+new Vector2(14,15) };
                if (game.CheckPath(Works.Trench,l)==null && game.CheckPath(Works.Trench,br)==null)
                    { line=l; branch=br; }
            }
            Require(line==null ? "No ground for the trench line" : null);
            Require(game.Commission(Works.Trench,line[0],line,0,null,false));
            var trench=game.WorksInProgress[^1];
            Require(game.Commission(Works.Trench,branch[0],branch,0,null,false));
            var spur=game.WorksInProgress[^1];
            Require(trench.Away(spur.Start)<.01f ? null : "Branch missed planned trench");
            float bend=Vector2.Distance(trench.Path[0],trench.Path[1]);
            for (int i=0;i<20*150 && trench.Dug<bend;i++) game.Tick();
            Require(trench.Dug>=bend ? null : "Direct cut never reached the bend");
            field.Rig.Inspect(trench.Path[1],true);
            for (int i=0;i<40;i++) yield return null;
            Save(lens,target,"TrenchBend");
            for (int i=0;i<20*150 && game.WorksInProgress.Exists(w => w.Type==Works.Trench);i++) game.Tick();
            for (int i=0;i<20*3;i++) game.Tick();
            field.Rig.Inspect(line[0]+new Vector2(11,5),false);
            for (int i=0;i<40;i++) yield return null;
            Save(lens,target,"Trenches");
            field.Rig.Inspect(branch[0]+new Vector2(0,1.5f),true);
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"TrenchJunction");

            // The last excavator is lost and another squad takes its slot.
            if (!field.Paused) field.Act(Action.Pause);
            var f=game.Company;
            game.Sections(1).First(s=>s.Role==Role.Mole).Leader.Health=Condition.Dead;
            for (int i=0;i<4*Production.TicksPerSecond;i++) game.Tick();
            for (int i=f.Slots-f.Count;i>0;i--)
                game.StageCheck(1,Role.Line,home+new Vector2(60+12*i,60),"Reserve "+i);
            field.Act(Action.Tab,3);
            for (int i=0;i<4;i++) yield return null;
            var excavator=hud.ControlCenter(Action.Buy,(int)Role.Mole);
            Point(mouse,excavator);
            yield return null;
            yield return null;
            Save(lens,target,"ExcavatorReplacement");
            var funds=f.Supplies;
            yield return Click(mouse,excavator);
            yield return Click(mouse,excavator);
            Require(f.Count==f.Slots && f.Reserved==1 && f.Queue.Count==1 && f.Queue[0].Role==Role.Mole &&
                f.Supplies==funds-f.UnitCost(Role.Mole) ? null : $"Replacement at capacity / {field.Message}");
            Save(lens,target,"ExcavatorReserved");
        }

        // Model detail at the closest zooms: a squad and a carrier at the
        // forward base, the command post, and a farmhouse.
        static IEnumerator CloseUp(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            for (int i=0;i<3100;i++) game.Tick();
            game.Prebuild(Works.Bunkhouse);
            var home=game.Map.Layout.home;
            Group squad=null, carrier=null;
            foreach (Role type in new[]{ Role.Line,game.Company.LightTransport })
            {
                Require(game.Deploy(type,out var group));
                game.Move(group,home+new Vector2(type==Role.Line ? 6 : 12,-8));
                if (type==Role.Line) squad=group; else carrier=group;
            }
            var parked=home+new Vector2(12,-8);
            for (int i=0;i<20*150 && (carrier.Position-parked).magnitude>3;i++) game.Tick();
            var shots=new (string,Vector2,bool)[]{ ("CloseSoldiers",squad.Position,true), ("CloseCarrier",carrier.Position,true),
                ("CloseBase",home,false) };
            foreach (var (name,at,person) in shots)
            {
                field.Rig.Inspect(at,person);
                for (int i=0;i<60;i++) yield return null;
                Save(lens,target,name);
            }
            foreach (var house in game.Structures)
            {
                if (house.Model!="Farm") continue;
                field.Rig.Inspect(house.Center,false);
                for (int i=0;i<60;i++) yield return null;
                Save(lens,target,"CloseFarm");
                break;
            }
        }

        // A long session the way a player has one: a well-stocked company builds
        // up, digs in and pushes east while the resident force builds and
        // attacks; the camera roams between ground, field and district views at
        // 4x. Every slow frame is logged with where its time went, and the game
        // minute by minute, so a stall or a slow creep shows up with its cause.
        static IEnumerator Soak(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var hud=FindAnyObjectByType<FieldHud>();
            var home=game.Company.Yard;
            var thorn=game.Rival.Sites[0].Position;
            var middle=Vector2.Lerp(home,thorn,.45f);
            Timings.Reset();
            int recruits=game.Groups.Count;
            game.Company.Supplies+=4000;
            game.Company.Personnel+=500;
            game.Prebuild(Works.Bunkhouse);
            field.Act(Action.Speed);
            var roles=new[]{ Role.Line,Role.Line,Role.Guard,Role.Medic,Role.Line,game.Company.LightTransport,Role.Line,Role.Medic,Role.Line,Role.Guard,Role.Line,Role.Medic };
            int next=0, dug=0, gc=GC.CollectionCount(0);
            float acted=-99, moved=-99, camera=-99;
            int shot=0;
            var frames=new System.Collections.Generic.List<double>(20000);
            var minutes=new System.Collections.Generic.List<double>[60];
            var slow=new System.Collections.Generic.List<(double ms,string what)>();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            double last=clock.Elapsed.TotalMilliseconds;
            for (int frame=0;frame<14000 && game.Winner==0 && game.Seconds<16*60;frame++)
            {
                float t=game.Seconds;
                if (t-acted>5)
                {
                    acted=t;
                    if (next<roles.Length && game.Deploy(roles[next],out var unit)==null)
                    {
                        ++next;
                        game.Move(unit,home+new Vector2(18+next*2,(next%5-2)*7));
                    }
                    // Lay a trench line a little further out each time.
                    if (dug<6 && t>40)
                    {
                        var at=home+new Vector2(26+dug*9,-24+(dug%2)*48);
                        var line=new System.Collections.Generic.List<Vector2>{ at,at+new Vector2(4,14),at+new Vector2(-2,30) };
                        if (game.CheckPath(Works.Trench,line)==null)
                            game.Commission(Works.Trench,at,line,0,null,false);
                        ++dug;
                    }
                }
                if (t-moved>40)
                {
                    moved=t;
                    // Push to the middle, then on to FOB Thorn after six minutes.
                    var goal=t<360 ? middle : thorn;
                    for (int i=recruits;i<game.Groups.Count;i++)
                        if (game.Groups[i].Ready && !game.Groups[i].Safe)
                            game.Move(game.Groups[i],goal+new Vector2((i%4-1.5f)*9,(i/4-1)*9));
                }
                if (frame-camera>150)
                {
                    camera=frame;
                    // Ground, field and district views over home, the front and the enemy.
                    switch ((frame/150)%6)
                    {
                        case 0: field.Rig.Frame(home); break;
                        case 1: if (game.Groups.Count>recruits) field.Rig.Inspect(game.FriendlyMotion(game.Groups[game.Groups.Count-1],0,1).Position,true); break;
                        case 2: field.Rig.Overview(); break;
                        case 3: field.Rig.Frame(middle); break;
                        case 4: field.Rig.Frame(thorn); break;
                        default: if (game.Groups.Count>recruits+1) field.Rig.Inspect(game.FriendlyMotion(game.Groups[recruits+1],0,1).Position,false); break;
                    }
                }
                yield return null;
                double now=clock.Elapsed.TotalMilliseconds;
                double ms=now-last;
                last=now;
                int collections=GC.CollectionCount(0);
                frames.Add(ms);
                int minute=Mathf.Clamp((int)(game.Seconds/60),0,59);
                (minutes[minute]??=new System.Collections.Generic.List<double>()).Add(ms);
                if (ms>20)
                {
                    int people=0;
                    foreach (var g in game.Groups) people+=g.People.Length;
                    slow.Add((ms,$"frame {frame} at {game.Seconds:F0}s: {ms:F1} ms = sim {field.SimulationMs:F1} ({field.StepsThisFrame} ticks) "+
                        $"field {field.FieldMs:F1} marks {field.MarksMs:F1} hud {hud.BuildMs:F1}, gc {collections-gc}; span {field.Rig.Span:F0} m, "+
                        $"{game.Groups.Count} groups {people} people, {game.Map.Cuts.Count} cuts, {game.Shots.Count} shots, {game.WorksInProgress.Count} jobs"));
                }
                gc=collections;
                if (shot<3 && frame>0 && frame%4000==0) { Save(lens,target,"Soak"+(++shot)); last=clock.Elapsed.TotalMilliseconds; }
            }
            frames.Sort();
            int n=frames.Count;
            Debug.Log($"SOAK {n} frames to {game.Seconds/60:F1} game minutes, winner {game.Winner}: frame p50 {frames[n/2]:F2} p95 {frames[n*95/100]:F2} p99 {frames[n*99/100]:F2} max {frames[n-1]:F1} ms, "+
                $"{slow.Count} over 20 ms");
            for (int m=0;m<minutes.Length;m++)
            {
                if (minutes[m]==null) continue;
                minutes[m].Sort();
                int k=minutes[m].Count;
                Debug.Log($"SOAK minute {m}: p50 {minutes[m][k/2]:F2} p95 {minutes[m][k*95/100]:F2} max {minutes[m][k-1]:F1} ms over {k} frames");
            }
            slow.Sort((a,b) => b.ms.CompareTo(a.ms));
            for (int i=0;i<Mathf.Min(25,slow.Count);i++) Debug.Log("SOAK slow "+slow[i].what);
            if (Timings.On)
            {
                Debug.Log("SOAK simulation per tick "+Timings.Report(Timings.Part.Tick,Timings.Part.Routes));
                Debug.Log("SOAK view per frame "+Timings.Report(Timings.FirstView,Timings.Part.Counters));
            }
        }

        // The heaviest moment the checks know (Skirmish.StageWorst) at 4x, the
        // camera moving between the fight at the market, the digging and the
        // whole district. Logs what every simulation and view system cost.
        // Fixed 60 Hz capture at 4x. Apply scripted impacts to the ordinary
        // siege path; no dependency on opposing orders or frame wall time.
        static IEnumerator WitnessedWreck(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var observer=game.Teams(1)[0].Leader;
            Require(game.Map.Routes.Nearest(observer.Position+Vector2.right*7,Travel.Wheel,out var at)
                ? null : "No ground for the visible truck");
            field.Rig.Inspect(at,false);
            for (int i=0;i<60;i++) yield return null;
            field.Act(Action.Speed,FieldGame.HalfSpeed);
            // Keep the truck alive until the scripted loss. Live simulation
            // can otherwise resolve the encounter during the recording lead-in.
            if (!field.Paused) field.Act(Action.Pause);
            var truck=game.StageCheck(-1,Role.Hauler,at).Leader;
            game.AdvancePoseClock();
            for (int i=0;i<6;i++) yield return null;
            Require(field.View.DisplayedAlpha(truck.Key,out _)>0 ? null : "No visible enemy truck");
            Save(lens,target,"WreckBefore");
            bool boom=false,metal=false,fire=false;
            int frame=0;
            void Observe()
            {
                if (++frame==6)
                {
                    Require(truck.Mobile && field.Paused ? null : "The staged truck was lost before the recording");
                    field.Act(Action.Pause);
                    game.AdvancePoseClock();
                    truck.Wound(false,game.Ticks);
                    game.RecordWrecks();
                    Require(game.WitnessedLoss(truck.Key,game.Ticks)?null:"Visible loss was not recorded");
                }
                if (frame<=6) return;
                if (frame==7) Require(!AudioListener.pause ? null : "Wreck listener did not resume");
                foreach (var voice in field.Sounds.PlayingSounds)
                {
                    if (voice.Gain<=0) continue;
                    boom|=voice.Sound.Clip.name.StartsWith("MortarBlast",StringComparison.Ordinal);
                    metal|=voice.Sound.Clip.name.StartsWith("Crush",StringComparison.Ordinal);
                }
                fire|=field.View.Burning.Count>0;
                if (frame==11) Save(lens,target,"WreckFlash");
            }
            // Resume takes effect next Update. Let the paused listener finish before advancing the loss tick.
            using var film=DetailFilm.Open(lens,target,"Wreck");
            yield return Recording("Wreck",90,0,lens,target,Observe,film,afterPose:true);
            Save(lens,target,"WreckAfter");
            float alpha=field.View.DisplayedAlpha(truck.Key,out _);
            Debug.Log($"Witnessed wreck: hull {alpha}, fire {fire}, boom {boom}, metal {metal}");
            Require(alpha>.99f && fire && boom && metal ? null : "Incomplete visible loss or missing audio");
        }

        static IEnumerator Destruction(FieldGame field,Camera lens)
        {
            var game=field.Game;
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            field.Rig.Overview();
            for (int i=0;i<120;i++) yield return null;
            var targets=game.Structures.Where(b=>Structure.Enterable(b.Model) && b.Integrity==1)
                .OrderBy(b=>(b.Center-field.Rig.Focus).sqrMagnitude).Take(10).ToArray();
            if (targets.Length!=10) throw new Exception("Need ten intact buildings");
            if (!field.Fast) field.Act(Action.Speed);
            int frames=Flag("-destruction-soak") ? 9000 : 450;
            using var counter=AllocationCheck.TryCreateForPlayer();
            var samples=new (double wall,double view,double effects,double mesh,long? events,int sprites,int parts)[frames];
            int start=game.Ticks,next=0;
            Timings.On=true;
            Timings.Reset();
            for (int f=0;f<frames;f++)
            {
                // Last impact at frame 240 leaves 280 ticks for the 250-tick collapse.
                if (next<targets.Length && f==next*25+15)
                {
                    var b=targets[next++];
                    var p=lens.WorldToViewportPoint(b.Center.World(game.Map.Natural(b.Center)));
                    if (p.z<=0 || p.x<0 || p.x>1 || p.y<0 || p.y>1) throw new Exception("Offscreen collapse");
                    b.BreakOrigin=b.Corner(b.Id%4);
                    b.PendingDamage=1;
                }
                counter?.Start();
                double at=Time.realtimeSinceStartupAsDouble;
                yield return null;
                samples[f]=((Time.realtimeSinceStartupAsDouble-at)*1000,0,0,0,
                    counter?.StopFrame(),field.View.EffectSprites,field.View.FractureMeshes);
                // FieldGame closes the previous frame's timings at the start of Update.
                if (f>0) Record(f-1);
            }
            int elapsed=game.Ticks-start;
            yield return null;
            Record(frames-1);
            void Record(int i)
            {
                samples[i].view=Timings.Last(Timings.Part.View);
                samples[i].effects=Timings.Last(Timings.Part.Effects);
                samples[i].mesh=Timings.Last(Timings.Part.Fracturing);
            }
            static string Events(long? count) => count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unavailable";
            long? totalEvents=0;
            var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Destruction.csv"));
            using (var output=new StreamWriter(path))
            {
                output.WriteLine("frame,wall_ms,view_ms,effects_ms,mesh_ms,main_thread_gc_alloc_events,sprites,mesh_copies");
                for (int i=0;i<frames;i++)
                {
                    var s=samples[i];
                    totalEvents+=s.events;
                    output.WriteLine(FormattableString.Invariant($"{i},{s.wall:F4},{s.view:F4},{s.effects:F4},{s.mesh:F4},{Events(s.events)},{s.sprites},{s.parts}"));
                }
            }
            int slow=samples.Skip(60).Count(s=>s.wall>25);
            double view=samples.Max(s=>s.view);
            Debug.Log($"DESTRUCTION frames={frames} ticks={elapsed} collapsed={targets.Count(b=>b.Collapsed)} view={view:F3} "+
                $"effects={samples.Max(s=>s.effects):F3} mesh={samples.Max(s=>s.mesh):F3} wall={samples.Skip(60).Max(s=>s.wall):F3} "+
                $"slow={slow} main_thread_gc_alloc_events={Events(totalEvents)} sprites={samples.Max(s=>s.sprites)} "+
                $"copies={samples.Max(s=>s.parts)} final={samples.Last().parts}");
            Debug.Log("DESTRUCTION view "+Timings.Report(Timings.FirstView,Timings.Part.Counters));
            Require(view>0 && Timings.Max(Timings.Part.Tick)>0 ? null : "Missing destruction timings");
            if (targets.Any(b=>!b.Collapsed) || Math.Abs(elapsed-frames*4/3)>2)
                throw new Exception("Destruction scenario missed a collapse or simulation step");
        }

        // macOS sys/resource.h, rusage_info_v4. Physical footprint includes Metal
        // and compressed memory. A managed heap or RSS reading alone misses both.
        [StructLayout(LayoutKind.Explicit,Size=296)]
        struct Usage
        {
            [FieldOffset(72)] public ulong Footprint;
            [FieldOffset(240)] public ulong Peak;
        }

        [DllImport("libSystem.B.dylib")] static extern int getpid();
        [DllImport("libSystem.B.dylib")] static extern int proc_pid_rusage(int pid,int version,out Usage usage);

        // Run redsalt -- -memory on both player backends. No extra collection
        // or screenshot encoding between samples. Measure normal menu restarts.
        static IEnumerator Memory(FieldGame field,Camera lens,RenderTexture target)
        {
            const double mib=1024*1024;
            void Sample(string stage)
            {
                Require(proc_pid_rusage(getpid(),4,out var info)==0 && info.Footprint>0 && info.Peak>=info.Footprint ?
                    null : "macOS physical footprint unavailable");
                Debug.Log($"MEMORY {stage} MiB physical {info.Footprint/mib:F1} peak {info.Peak/mib:F1} " +
                    $"managed {Profiler.GetMonoUsedSizeLong()/mib:F1}/{Profiler.GetMonoHeapSizeLong()/mib:F1} " +
                    $"Unity {Profiler.GetTotalAllocatedMemoryLong()/mib:F1}/{Profiler.GetTotalReservedMemoryLong()/mib:F1} actors {field.Game.People.Count}");
                if (!Flag("-memory-assets")) return;
                Debug.Log($"DRIVER {stage} {Profiler.GetAllocatedMemoryForGraphicsDriver()/mib:F1} MiB");
                void Assets<T>() where T:UnityEngine.Object
                {
                    var all=Resources.FindObjectsOfTypeAll<T>();
                    var sizes=all.Select(a=>(item:a,bytes:Profiler.GetRuntimeMemorySizeLong(a))).ToArray();
                    Debug.Log($"RESIDENT {stage} {typeof(T).Name} {all.Length} objects {sizes.Sum(x=>x.bytes)/mib:F1} MiB / "+
                        string.Join(", ",sizes.GroupBy(x=>x.item.name).Select(g=>(g.Key,size:g.Sum(x=>x.bytes),count:g.Count()))
                            .OrderByDescending(x=>x.size).Take(8).Select(x=>$"{x.Key} x{x.count} {x.size/mib:F1}")));
                }
                Assets<Texture2D>();
                Assets<RenderTexture>();
                Assets<Mesh>();
                Assets<AudioClip>();
            }
            Capture(lens,target);
            for (int i=0;i<60;i++) yield return null;
            Sample("menu");
            bool detail=Flag("-memory-assets");
            WeakReference previous=null, terrain=null;
            Mesh[] survey=null;
            for (int run=1;run<=3;run++)
            {
                if (run==1)
                {
                    field.Act(Action.Setup);
                    field.Act(Action.ChangeMode,(int)BattleMode.TownControl);
                    field.Act(Action.Deploy);
                }
                else
                {
                    field.Act(Action.Menu);
                    field.Act(Action.Restart);
                    field.Act(Action.Confirm);
                }
                while (field.Menu==Panel.Loading) yield return null;
                Require(field.Menu==Panel.Field && field.Game.Ticks<10 ? null : "Expected a fresh battle");
                for (int i=0;i<90;i++) yield return null;
                Sample($"opening-{run}");
                if (detail)
                {
                    survey=field.View.CheckRematchGround(survey);
                    if (previous!=null) Debug.Log($"RETAINED previous match {previous.IsAlive}, terrain {terrain.IsAlive}");
                    previous=new WeakReference(field.Game);
                    terrain=new WeakReference(field.Game.Map);
                }
                field.Rig.Frame(field.Game.StageWorst(12));
                for (int i=0;i<300;i++)
                {
                    if (detail && run==1 && i is 0 or 49 or 149 or 160) Sample($"frame-{i}");
                    if (i==150) field.Rig.Overview();
                    if (i%50==0) Capture(lens,target);
                    yield return null;
                }
                Sample($"battle-{run}");
                for (int i=0;i<120;i++) yield return null;
                Sample($"steady-{run}");
                if (detail) field.Display.ReadBattleReports();
            }
            Passed("Headless check passed: memory");
            Application.Quit();
        }

        static IEnumerator Load(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var front=game.StageWorst(12);
            field.Act(Action.Speed);
            Require(field.MatchSpeed==FieldGame.MaxSpeed ? null : "Load scenario missed full speed");
            var home=game.Company.Yard;
            var thorn=game.Rival.Sites[0].Position;
            // Staging puts both armies down at once, which play never does: let
            // a second pass for every figure to be made before measuring.
            field.Rig.Frame(front);
            for (int i=0;i<60;i++) yield return null;
            Timings.On=true;
            Timings.Reset();
            var start=game.RollCallCounts;
            var frames=new System.Collections.Generic.List<double>(4000);
            var peak=new double[(int)Timings.Part.Counters+1];
            int over=0;
            // Align the slowest gameplay interval with the host sample, even when
            // the normal slow-frame logger is throttled. Format only after the run.
            (int frame,int from,int to,double start,double wall,double cpu,int collections) slow=default;
            int tick=game.Ticks, gc=GC.CollectionCount(0);
            long cpu=Timings.Cpu;
            var origin=DateTime.UtcNow;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            double last=0, captureMs=0;
            const int captureFrame=1800;
            for (int frame=0;frame<3600 && game.Winner==0;frame++)
            {
                if (frame%300==0)
                    switch (frame/300%5)
                    {
                        case 0: field.Rig.Frame(front); break;
                        case 1: field.Rig.Inspect(Vector2.Lerp(home,front,.3f),false); break;
                        case 2: field.Rig.Overview(); break;
                        case 3: field.Rig.Frame(Vector2.Lerp(thorn,front,.3f)); break;
                        default: field.Rig.Inspect(front,false); break;
                    }
                yield return null;
                double now=clock.Elapsed.TotalMilliseconds;
                long cpuNow=Timings.Cpu;
                int collected=GC.CollectionCount(0);
                double wall=now-last;
                frames.Add(wall);
                if (frame!=captureFrame+1 && wall>slow.wall)
                    slow=(frame,tick,game.Ticks,last,wall,(cpuNow-cpu)*Timings.ToMs,collected-gc);
                tick=game.Ticks;
                gc=collected;
                cpu=cpuNow;
                last=now;
                // The per-system maxima usually belong to different frames.
                double drawn=Timings.Last(Timings.Part.View);
                if (drawn>4) ++over;
                if (drawn>peak[(int)Timings.Part.View])
                    for (var p=Timings.Part.View;p<=Timings.Part.Counters;p++) peak[(int)p]=Timings.Last(p);
                if (frame==captureFrame)
                {
                    // Save forces a second render and a synchronous pixel readback.
                    // Its wall time appears in the next sample. Report it without
                    // dropping the sample.
                    double before=clock.Elapsed.TotalMilliseconds;
                    Save(lens,target,game.Map.Layout.Id==District.RedSalt ? "LoadRedSalt" : "Load");
                    captureMs=clock.Elapsed.TotalMilliseconds-before;
                }
            }
            Require(slow.wall>0 && slow.wall==frames[slow.frame] && slow.to>=slow.from &&
                Timings.Max(Timings.Part.Tick)>0 && Timings.Max(Timings.Part.View)>0
                ? null : "Load scenario ended without frame, simulation or view samples");
            if (frames.Count>captureFrame+1)
                Debug.Log($"LOAD screenshot took {captureMs:F2} ms of the {frames[captureFrame+1]:F2} ms interval including capture");
            frames.Sort();
            int n=frames.Count;
            Debug.Log($"LOAD {n} frames to {game.Seconds:F0} s, {game.People.Count} people: frame p50 {frames[n/2]:F2} p99 {frames[n*99/100]:F2} max {frames[n-1]:F1} ms");
            Debug.Log($"LOAD slowest outside capture frame={slow.frame} start={origin.AddMilliseconds(slow.start):O} "+
                $"ticks={slow.from}..{slow.to} wall={slow.wall:F3} ms "+
                (Timings.MeasuresCpu ? $"main CPU={slow.cpu:F3} ms " : "")+
                $"collections={slow.collections} final hash={game.StateHash():X16}");
            var end=game.RollCallCounts;
            Debug.Log($"LOAD radio buffers with live view: {end.fresh-start.fresh} fresh arrays for {end.sent-start.sent} roll calls");
            Debug.Log("LOAD simulation per tick "+Timings.Report(Timings.Part.Tick,Timings.Part.Routes));
            Require(Timings.AtPeakTick(Timings.Part.Tick)==Timings.Max(Timings.Part.Tick) ? null : "Lost peak tick measurements");
            Debug.Log($"LOAD peak tick {Timings.MaxAt(Timings.Part.Tick)} ms including nested costs: "+
                string.Join(", ",Enum.GetValues(typeof(Timings.Part)).Cast<Timings.Part>()
                    .Where(p=>p<Timings.FirstView && Timings.AtPeakTick(p)>0).Select(p=>$"{p} {Timings.AtPeakTick(p):F3}")));
            Debug.Log($"LOAD sounds {field.Sounds.Requested} requested, {field.Sounds.Scheduled} scheduled, " +
                $"{field.Sounds.Rendered} rendered, {field.Sounds.PeakOverlap} peak overlap, {field.Sounds.ActivePaths} live paths");
            Debug.Log("LOAD view per frame "+Timings.Report(Timings.FirstView,Timings.Part.Counters));
            Debug.Log($"LOAD view over 4 ms: {over}/{frames.Count}. Peak frame ms: "+
                string.Join(", ",Enum.GetValues(typeof(Timings.Part)).Cast<Timings.Part>()
                    .Where(p=>peak[(int)p]>0).Select(p=>$"{p} {peak[(int)p]:F3}")));
            // Wall time includes waits outside the measured main-thread work.
            int frozen=0;
            foreach (double f in frames) if (f>150) ++frozen;
            Debug.Log($"LOAD wall-clock stalls (freeze candidates; clock {(Timings.MeasuresCpu ? "thread CPU" : "wall, no CPU clock")}): " +
                $"{frozen} frames over 150 ms; {Timings.StallReport() ?? "no tick waited over "+Timings.StallMs+" ms beyond its CPU time"}");
        }

        // A sighting near Thorn must not strand a checkpoint pair when the
        // local response ends. Preserve the deadline and reject an early rush.
        static IEnumerator Enemy(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var home=game.Company.Yard;
            var thorn=game.Rival.Sites[0].Position;
            for (int i=0;i<20*270;i++) game.Tick();
            var post=thorn+(home-thorn).normalized*40;
            if (game.Map.Routes.Nearest(post,Travel.Foot,out var open,10)) post=open;
            game.StageCheck(1,Role.Line,post);
            for (int i=0;i<20*3;i++) game.Tick();
            field.Rig.Frame(Vector2.Lerp(thorn,post,.45f));
            for (int i=0;i<40;i++) yield return null;
            Save(lens,target,"EnemyBase");
            Section raider=null;
            float closest=float.PositiveInfinity;
            for (int i=0;i<20*600 && raider==null && game.Winner==0;i++)
            {
                game.Tick();
                if (i%20!=0) continue;
                foreach (var s in game.Teams(-1))
                {
                    if (s.Role!=Role.Line || s.Wiped || !s.Leader.Mobile) continue;
                    float distance=Vector2.Distance(s.Position,home);
                    closest=Mathf.Min(closest,distance);
                    if (distance<48) { raider=s; break; }
                }
            }
            int posts=game.Structures.Count(b=>b.BuiltBy<0 && !b.Collapsed && Vector2.Distance(b.Center,thorn)>50);
            string progress=$"{game.Seconds:F0} s, {game.Resident.Secured} checkpoints, {posts} forward posts, "+
                $"{game.Resident.Attacks} attacks, nearest mobile squad {closest:F1} m";
            Debug.Log("ENEMY after scout distraction: "+progress);
            Require(raider!=null && game.Resident.Secured==3 && posts>=2
                ? null : "Thorn failed to consolidate and reach Alder: "+progress);
            for (int i=0;i<20*4;i++) game.Tick();
            field.Rig.Frame(Vector2.Lerp(home,raider.Position,.55f));
            for (int i=0;i<40;i++) yield return null;
            Save(lens,target,"EnemyAttack");
            yield return DetailFilm.Observe(field,target,"Enemy");
            field.Act(Action.Chart);
            yield return null;
            Save(lens,target,"EnemyChart");
            field.Act(Action.Chart);
        }

        // -check-rival -observe-match Holdout [-idle-company] [-capture-detail]. No staged units,
        // bonus resources or interruptions. The spectator reads both sides, the
        // commanders still have only their own orders and incoming reports.
        static IEnumerator ObserveMatch(FieldGame field,Camera lens,RenderTexture target,string mode)
        {
            var rules=new MatchRules(Enum.Parse<BattleMode>(mode));
            bool record=Flag("-capture-detail"), idle=Flag("-idle-company");
            string take=idle ? mode+"Idle" : mode;
            field.Prefs.FogOfWar.Choose(0);
            field.Prefs.Clock.Choose(1);
            field.Restart(rules);
            var game=field.Game;
            CheckOpening(field);
            if (!idle) game.EnableDuel();
            field.Act(Action.Speed,4);
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Footage"));
            Directory.CreateDirectory(folder);
            using var log=new StreamWriter(Path.Combine(folder,take+".tsv"));
            using var movie=DetailFilm.Open(lens,target,take);
            var watch=new RivalWatch(game);
            const int fps=20;
            int frame=0, pace=Time.captureFramerate;
            var samples=new System.Collections.Generic.List<float>();
            bool hearing=false;
            try
            {
                if (record)
                {
                    Time.captureFramerate=fps;
                    field.Act(Action.Pause);
                    field.Rig.Frame(game.Rival.Yard,27);
                    yield return null;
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
                        if (end<0) watch.Follow(field.Rig,frame,fps);
                        yield return null;
                        Require(end>=0 || game.Ticks==frame*4 || game.Winner!=0 ? null : $"Capture drift at {frame} / {game.Ticks}");
                    }
                    else
                    {
                        for (int i=0;i<4 && game.Winner==0;i++) game.Tick();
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

        // The resident commander as a player holding FOB Alder meets it, in the
        // shipped player's code: the same seeded games and rule as -check Rival.
        static IEnumerator Rival(FieldGame field)
        {
            var vale=field.Game.Map.Layout;
            var seeds=new[]{17,43,89,137};
            var hold=RivalWatch.Defence(vale,seeds,20,outpost:false);
            yield return null;
            var wall=RivalWatch.TankWall(vale,seeds);
            Debug.Log($"RIVAL hold {hold}; tank wall {wall}");
            Debug.Log("RIVAL per seed:"+hold.Detail);
            Require(RivalWatch.Verdict(hold,wall));
        }

        // The resident force's fire and flank on a company holding FOB Alder,
        // seen and heard as a player would at 1x: a frame every six seconds
        // (Flank0.png...) and everything the speakers played (Flank.wav).
        static IEnumerator Flank(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var alder=game.Company.Sites[0].Position;
            var ahead=(game.Map.Size.Center-alder).normalized;
            var across=Vector2.Perpendicular(ahead);
            var guns=game.StageCheck(1,Role.Guard,alder+ahead*16+across*6);
            var rifles=game.StageCheck(1,Role.Line,alder+ahead*12-across*9);
            game.Tick();
            game.Stop(game.Groups[guns.Id]);
            game.Stop(game.Groups[rifles.Id]);
            var plan=game.Resident;
            bool Near() => plan.Flanking && (plan.Mark-alder).sqrMagnitude<120*120;
            for (int t=0;t<20*60*25 && game.Winner==0 && !Near();t++) game.Tick();
            Require(Near() ? null : $"No fire and flank near FOB Alder by {game.Seconds/60:F1} min");
            Debug.Log($"FLANK planned at {game.Seconds/60:F1} min: mark {plan.Mark}, fire {plan.FirePost}, wide {plan.FlankWay}, close {plan.FlankPost}");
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
                if (plan.Flanking) { Add(red[plan.Holding].Position); Add(red[plan.Turning].Position); }
                field.Rig.Center((low+high)*.5f,true);
                float span=Mathf.Clamp(Mathf.Max(high.y-low.y,(high.x-low.x)/1.4f)*1.3f,39,61);
                int notches=Mathf.RoundToInt(Mathf.Log(span/field.Rig.Span)/Mathf.Log(1.16f));
                if (notches!=0) field.Rig.Steer(1/60f,new CameraInput{ Wheel=-notches, Pointer=middle });
            }
            Aim();
            int channels=AudioSettings.speakerMode switch
            {
                AudioSpeakerMode.Mono => 1, AudioSpeakerMode.Quad => 4, AudioSpeakerMode.Surround => 5,
                AudioSpeakerMode.Mode5point1 => 6, AudioSpeakerMode.Mode7point1 => 8, _ => 2
            };
            bool recording=AudioRenderer.Start();
            var sound=new System.Collections.Generic.List<float>(AudioSettings.outputSampleRate*channels*100);
            int shots=0, unseen=0, phase=-1, frames=0, saved=0, startTick=game.Ticks, counted=game.Ticks;
            void Hear()
            {
                if (recording) CaptureAudioFrame(sound,channels);
            }
            // Track the field's own work each frame (figures, effects, labels).
            var view=new System.Collections.Generic.List<double>(6000);
            int slowest=0;
            float heat=0, hottest=0;
            for (;frames<60*100 && game.Winner==0 && (plan.Flanking || frames<60*20);++frames)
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
                if (plan.Phase!=phase)
                {
                    phase=plan.Phase;
                    Debug.Log($"FLANK phase {phase} at {game.Seconds/60:F2} min");
                }
                if (frames%360==0)
                {
                    Aim();
                    yield return null;
                    Hear();
                    Save(lens,target,"Flank"+saved++);
                }
            }
            if (recording) AudioRenderer.Stop();
            Save(lens,target,"Flank"+saved++);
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

        static void CaptureAudioFrame(System.Collections.Generic.List<float> samples,int channels)
        {
            using var buffer=new NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame()*channels,Allocator.Temp);
            // Render only into the offline recorder. Live output stays muted between frames.
            Require(AudioListener.volume==0 ? null : "Test audio reached the listener");
            try
            {
                AudioListener.volume=FieldAudio.MasterVolume;
                Require(AudioRenderer.Render(buffer) ? null : "Lost offline audio capture");
            }
            finally { AudioListener.volume=0; }
            samples.AddRange(buffer);
        }

        static void Wave(string path,System.Collections.Generic.List<float> samples,int rate,int channels)
        {
            using var file=new BinaryWriter(File.Create(path));
            file.Write("RIFF".ToCharArray()); file.Write(36+samples.Count*2); file.Write("WAVE".ToCharArray());
            file.Write("fmt ".ToCharArray()); file.Write(16); file.Write((short)1); file.Write((short)channels);
            file.Write(rate); file.Write(rate*channels*2); file.Write((short)(channels*2)); file.Write((short)16);
            file.Write("data".ToCharArray()); file.Write(samples.Count*2);
            foreach (float v in samples) file.Write((short)Mathf.RoundToInt(Mathf.Clamp(v,-1,1)*32767));
        }

        static IEnumerator Escape() => PressKey(UnityEngine.InputSystem.Key.Escape);

        static IEnumerator CheckTraining(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            var training=field.Training;
            var setup=field.Setup;
            var layout=field.Game.Map.Layout;
            void Choose(MatchRules rules)
            {
                field.Act(Action.Setup);
                field.Act(Action.ChooseFaction,(int)rules.AlderFaction);
                field.Act(Action.ChangeMode,(int)rules.Mode);
                field.Act(Action.Stock,rules.Supplies);
                field.Act(Action.Back);
            }

            Require(training.Available && !training.Active && hud.HasPanelControl(Action.Training,0) ?
                null : "Missing optional solo training");
            var selected=setup.With(alderFaction:Faction.Frontier,mode:BattleMode.Conquest,supplies:200);
            Choose(selected);
            field.Act(Action.Training,0);
            while (field.Menu==Panel.Loading) yield return null;
            var game=field.Game;
            Require(field.Menu==Panel.Field && training.Active && training.Current==0 && game.Rules.Towns &&
                game.Rules.Rival==Difficulty.Easy && game.Map.Layout==layout && field.Setup.Equals(selected) &&
                game.Own.Faction==selected.AlderFaction && game.Supplies==selected.Supplies && !game.Rules.Versus &&
                game.OwnGroups.All(g=>g.Issued==0) ? null : "Incorrect training deployment");
            yield return CompactStation(lens,"TrainingStart",Action.Training,2,1420,828);
            // A tooltip under the pointer would take priority over the opening tip.
            var hints=field.Prefs.Hints;
            int savedHints=hints.Selected;
            hints.Choose(0);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(!hud.ShowsReach(hud.OpeningTip,ReachSurface.Field) ? null : "Opening tip competed with training");
            field.Act(Action.Training,3);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(hud.ShowsReach(hud.OpeningTip,ReachSurface.Field) ? null : "Ending training suppressed the opening tip");
            hints.Choose(savedHints);
            field.Act(Action.Guide);
            field.Act(Action.GuidePage,2);
            var keys=UnityEngine.InputSystem.Keyboard.current ??
                UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
            yield return null;
            var focus=field.Rig.Focus;
            field.Act(Action.Training,0);
            yield return null;
            Require(field.Menu==Panel.Field && training.Active && field.Rig.Focus==focus && !field.Rig.Steered ?
                null : "Held guide direction moved the field on resuming training");
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
            yield return PressKey(UnityEngine.InputSystem.Key.D);
            Require(field.Rig.Focus!=focus ? null : "Fresh pan stayed blocked after resuming training");
            Require(training.Current==0 ? null : "Pan counted as zoom");
            float span=field.Rig.Span;
            field.Rig.Inspect(game.Depot,false);
            yield return null;
            Require(field.Rig.Span!=span && training.Current==0 ? null : "Camera command counted as manual zoom");
            yield return PressKey(UnityEngine.InputSystem.Key.Minus);
            Require(training.Current==1 && training.Panned && training.Zoomed ? null : "Missed camera movement");
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            yield return CompactStation(lens,"TrainingSquad",Action.Training,Training.FindSquad,1170,676);
            yield return Click(mouse,hud.ControlCenter(Action.Training,Training.FindSquad));
            Require(training.Current==1 && field.First==null && game.OwnGroups.All(g=>g.Issued==0) ?
                null : "Finding a squad selected it or sent orders");
            field.Act(Action.All);
            yield return null;
            Require(training.Current==2 && field.First!=null ? null : "Missed selection");
            var squad=game.OwnGroups.First(g=>g.Role==Role.Line);
            var flag=game.Towns[0];
            field.Act(Action.Group,squad.Id);
            yield return PressKey(UnityEngine.InputSystem.Key.M);
            Canvas.ForceUpdateCanvases();
            Require(hud.ExpandedMap && hud.ShowsTraining && training.Flag().index==0 && squad.Issued==0 ?
                null : "Opening the training map lost the first flag or sent an order");
            Save(lens,target,"TrainingMap");
            PressRight(mouse,hud.ControlCenter(Action.Training,Training.ViewObjective));
            yield return null;
            Point(mouse,hud.ControlCenter(Action.TownLabel,0));
            yield return null;
            Require(training.Current==2 && squad.Issued==0 ? null : "Right-click on View flag issued a move");
            PressRight(mouse,hud.ControlCenter(Action.TownLabel,0));
            yield return null;
            Point(mouse,field.Pointer);
            yield return null;
            Require(training.Current==3 && squad.Issued>0 && flag.Contains(squad.Destination) ? null : "Missed flag move order");
            yield return PressKey(UnityEngine.InputSystem.Key.M);
            yield return PressKey(UnityEngine.InputSystem.Key.R);
            yield return PressKey(UnityEngine.InputSystem.Key.Digit1);
            var refusal=game.RecruitError(Role.Line);
            Require(training.Current==3 && game.Own.Queue.Count==0 && refusal!=null && training.Progress(3).Contains(refusal) ?
                null : "Refused recruit advanced training or lost the reason");
            while (game.Inbound.Deliveries==0 && game.Ticks<400) game.Tick();
            // Read the guide before the drawer has drawn the new delivery.
            field.Act(Action.Guide);
            var numbered=training.Progress(3);
            Require(!hud.ShowsTraining && game.RecruitError(Role.Line)==null && !numbered.Contains(refusal) ?
                null : "Guide kept a stale recruit refusal");
            field.Act(Action.Back);
            yield return PressKey(UnityEngine.InputSystem.Key.R);
            var otherTab=training.Progress(3);
            Require(hud.OpenPanel==Action.Recruit && hud.Tab!=2 && otherTab!=numbered ?
                null : "Training still offered the first card on another recruit tab");
            yield return Click(mouse,hud.ControlCenter(Action.Tab,2));
            Require(hud.Keys && training.Progress(3)==numbered ? null : "Clicking Infantry changed its shortcut");
            yield return PressKey(UnityEngine.InputSystem.Key.Digit1);
            Require(training.Current==4 && game.Own.Queue.Count==1 && game.Own.Queue[0].Stats.Family==Role.Line ?
                null : "Missed recruit order");
            // The HUD's compact limit scales this to a 1170 by 676 canvas.
            yield return CompactStation(lens,"TrainingRecruit",Action.Training,3,585,338);
            yield return PressKey(UnityEngine.InputSystem.Key.T);
            Require(training.Current==4 && field.Mode==Tool.Build ? null : "An unplaced plan advanced training");
            field.Rig.Center(game.Depot,true);
            yield return null;
            yield return null;
            Save(lens,target,"TrainingTrench");
            field.Act(Action.Guide);
            field.Act(Action.GuidePage,2);
            field.Act(Action.Training,0);
            Require(field.Menu==Panel.Field && field.Mode==Tool.Build && field.Construction==Works.Trench &&
                training.Current==4 ? null : "Resuming from the guide cancelled the selected plan");
            var line=BaseTrench(game);
            Require(field.Order(new(Request.Commission,value:(int)Works.Trench)
                {Point=line[0],Path=line,Shape=TrenchShape.Drawn}).Error);
            Require(training.Current==5 && game.WorksInProgress.Count>0 ? null : "Missed construction order");
            yield return PressKey(UnityEngine.InputSystem.Key.L);
            Require(hud.Dispatches && training.Current==6 ? null : "Missed radio log");
            Save(lens,target,"TrainingRadio");
            yield return PressKey(UnityEngine.InputSystem.Key.M);
            Require(hud.ExpandedMap && hud.ShowsTraining ? null : "Capture lesson missing on the map");
            var second=training.SuggestedSquad();
            Require(second!=null && second!=squad && flag.Owner==0 ? null : "One squad claimed the whole town or no relief suggested");
            field.Act(Action.Group,second.Id);
            yield return null;
            Point(mouse,hud.ControlCenter(Action.TownLabel,0));
            yield return null;
            PressRight(mouse,hud.ControlCenter(Action.TownLabel,0));
            yield return null;
            Point(mouse,field.Pointer);
            yield return null;
            Require(second.Issued>0 && flag.Contains(second.Destination) &&
                flag.BlockAt(second.Destination)!=flag.BlockAt(squad.Destination) ? null : "Follow-up order missed the second block");
            field.Act(Action.Guide);
            field.Act(Action.Training,0);
            Require(hud.ExpandedMap && hud.ShowsTraining ? null : "Resuming the capture lesson closed the map");
            field.Act(Action.MapLayer,(int)MapLayer.Supply);
            Require(!hud.ShowsTraining ? null : "Training covered supply controls");
            field.Act(Action.Traffic);
            while (flag.Owner!=game.Viewer && game.Ticks<2400) game.Tick();
            yield return null;
            Canvas.ForceUpdateCanvases();
            var completed=training.Confirmation;
            Require(flag.Owner==game.Viewer && training.Completed==training.Count && !training.Active && training.Finished &&
                hud.ShowsReach(completed,ReachSurface.Field) ? null : "Capturing the flag did not show training completion");
            Save(lens,target,"TrainingComplete");

            game.DeclareWinner(game.Viewer);
            yield return null;
            var result=training.BattleResult;
            Require(field.Menu==Panel.Report && !training.Finished && result!=null && result!=completed ?
                null : "Victory lost training completion or asked the player to keep playing");
            Save(lens,target,"TrainingVictory");
            field.Act(Action.Confirm);
            while (field.Menu==Panel.Loading) yield return null;
            Require(field.Game!=game && !training.Active && training.Completed==training.Count && training.BattleResult==null ?
                null : "Rematch lost saved progress or repeated the training result");
            game=field.Game;
            flag=game.Towns[0];
            field.Act(Action.All);
            field.Act(Action.Guide);
            Require(field.GuidePage==2 ? null : "Forgot training page");
            field.Act(Action.Training,1);
            Require(field.Game==game && training.Active && training.Current==0 && training.Completed==0 ?
                null : "Replay did not reset training in place");
            field.Act(Action.Training,2);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(field.First!=null && training.Current==1 && training.Skipped(0) && hud.HasPanelControl(Action.Training,3) ?
                null : "Skip credited a pre-existing selection");
            yield return PressKey(UnityEngine.InputSystem.Key.F2);
            Require(!hud.HasPanelControl(Action.Training,3) ? null : "Training stayed on the hidden HUD");
            yield return PressKey(UnityEngine.InputSystem.Key.F2);
            field.Act(Action.Training,3);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(!training.Active && !hud.HasPanelControl(Action.Training,3) ? null : "End left a training card");
            field.Act(Action.Menu);
            field.Act(Action.Guide);
            field.Act(Action.Training,0);
            yield return null;
            Require(training.Active && training.Current==1 && field.Menu==Panel.Field && field.Game==game ?
                null : "Resume lost the battle or the current step");
            field.Act(Action.Pause);
            var withdrawn=field.Selection[0];
            withdrawn.Safe=true;
            yield return null;
            yield return null;
            withdrawn.Safe=false;
            Require(!field.Selection.Contains(withdrawn) && field.Selection.Count>1 && training.Current==1 ?
                null : "Automatic roster removal advanced the selection lesson");
            field.Act(Action.Group,field.First.Id);
            yield return null;
            Require(field.Selection.Count==1 && training.Current==2 && !training.Skipped(1) ?
                null : "Picking one member of a preselected group did not count");
            var selectedSquad=field.First;
            field.Act(Action.Training,1);
            field.Act(Action.Training,2);
            field.Act(Action.Training,Training.FindSquad);
            yield return null;
            Require(training.Current==1 && training.Skipped(0) && field.First==selectedSquad ?
                null : "Locating the preselected squad counted as picking it");
            field.Act(Action.Person,0);
            yield return null;
            Require(training.Current==1 && field.First==selectedSquad && field.SelectedPerson==0 ?
                null : "Inspecting a portrait advanced the selection lesson");
            field.Act(Action.Group,selectedSquad.Id);
            yield return null;
            Require(training.Current==2 && !training.Skipped(1) && field.Selection.Count==1 && field.First==selectedSquad ?
                null : "Clicking the same squad once did not advance to Move");
            field.Act(Action.Pause);
            int last=training.Count-1;
            for (int i=0;i<Town.Seconds;i++) flag.Advance(true,false);
            for (int i=training.Current;i<last;i++) field.Act(Action.Training,2);
            Require(training.Current==last && flag.Owner==game.Viewer ? null : "Expected a flag held before the final lesson");
            game.DeclareWinner(-game.Viewer);
            training.Update();
            Require(!training.Complete(last) && !training.Finished && training.BattleResult==null ?
                null : "Losing tick credited a held flag");
            game.DeclareWinner(0);
            field.Act(Action.Chart);
            yield return null;
            Require(training.Finished && hud.ShowsTraining && training.Skipped(0) && !training.Skipped(last) &&
                training.Confirmation!=completed ? null : "Held flag or skipped lessons lost on completion");
            var skipped=training.BattleResult;
            field.Act(Action.Guide);
            field.Act(Action.GuidePage,2);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Save(lens,target,"TrainingRetry");
            yield return Click(mouse,hud.ControlCenter(Action.Training,Training.RetrySkipped));
            Require(training.Active && training.Current==0 && training.Completed==2 && training.Complete(1) &&
                training.Complete(last) && !training.HasSkipped && field.Game==game ?
                null : "Retry skipped lost earned steps or restarted the battle");
            field.Act(Action.Training,1);
            for (int i=0;i<last;i++) field.Act(Action.Training,2);
            game.DeclareWinner(game.Viewer);
            yield return null;
            Require(field.Menu==Panel.Report && training.Complete(last) && !training.Skipped(last) &&
                training.BattleResult==skipped && training.BattleResult!=result ?
                null : "Winning capture lost or misreported skipped steps");
            field.Act(Action.Main);
            while (field.Menu==Panel.Loading) yield return null;
            Canvas.ForceUpdateCanvases();
            Require(training.BattleResult==null && field.Game.Rules.Equals(selected) && hud.HasPanelControl(Action.Training,1) ?
                null : "Returning to the title kept a result or lost the setup or replay link");

            Choose(setup);
            field.Act(Action.Training,1);
            while (field.Menu==Panel.Loading) yield return null;
            game=field.Game;
            Require(game.Own.Faction==setup.AlderFaction && training.Active && training.Completed==0 &&
                !Enumerable.Range(0,training.Count).Any(training.Skipped) ?
                null : "Title replay kept the previous faction or skipped steps");
            yield return PressKey(UnityEngine.InputSystem.Key.L);
            Require(hud.Dispatches && training.Complete(5) && training.Current==0 && training.Completed==1 ?
                null : "Opening radio early displaced the current lesson");
            yield return PressKey(UnityEngine.InputSystem.Key.L);
            field.Act(Action.Training,2);
            field.Act(Action.Menu);
            field.Act(Action.Restart);
            field.Act(Action.Confirm);
            while (field.Menu==Panel.Loading) yield return null;
            Require(field.Game!=game && field.Game.Rules.Equals(game.Rules) && training.Active &&
                training.Current==1 && training.Skipped(0) && training.Complete(5) && training.Completed==2 ?
                null : "Restart lost the training battle or completed lessons");
            field.Game.DeclareWinner(field.Game.Viewer);
            yield return null;
            Require(field.Menu==Panel.Report && !training.Active && training.BattleResult==null ?
                null : "Victory credited unfinished training");
            field.Act(Action.Main);
            while (field.Menu==Panel.Loading) yield return null;
            Require(!training.Active && training.Current==1 && field.Game.Rules.Equals(setup) ?
                null : "Training affected the next battle setup");
        }

        static IEnumerator PressKey(params UnityEngine.InputSystem.Key[] chord)
        {
            var keys=UnityEngine.InputSystem.Keyboard.current ??
                UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(chord));
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
        }

        static IEnumerator TapWithKeys(Vector2 at,params UnityEngine.InputSystem.Key[] chord)
        {
            var mouse=UnityEngine.InputSystem.Mouse.current;
            Point(mouse,at,left:true);
            Point(mouse,at);
            yield return PressKey(chord);
        }

        static IEnumerator TrenchWatch(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var axis=field.Rig.Right;
            var center=game.OpenField(axis);
            for (int i=-6;i<6;i++) game.Map.Excavate(center+axis*i,center+axis*(i+1));
            var team=game.StageCheck(1,Role.Line,center+field.Rig.North*8);
            var group=game.Groups[team.Id];
            field.Act(Action.Group,group.Id);
            field.Rig.Inspect(center,true);
            for (int i=0;i<90;i++) yield return null;
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            var at=(Vector2)lens.WorldToScreenPoint(center.World(game.Map.Elevation(center)));
            using var film=DetailFilm.Open(lens,target,"TrenchWatch");
            Point(mouse,at);
            for (int i=0;i<(film==null ? 4 : 72);i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
            }
            Require(field.TrenchNeeded==6 && field.TrenchFits ? null :
                $"Trench preview {field.TrenchPlaces.Count}/{field.TrenchNeeded} at {field.WorldMouse-center}, HUD {field.OverHud}");
            Save(lens,target,"OccupyTrench");
            if (film==null)
            {
                field.Act(Action.Pause);
                yield return null;
                var posts=field.TrenchPlaces.ToArray();
                var cursor=field.WorldMouse;
                int tick=game.Ticks;
                yield return null;
                Require(field.Paused && field.TrenchFits && field.TrenchPlaces.SequenceEqual(posts) ?
                    null : "Stationary trench preview moved on pause");
                game.Map.Routes.Scenery(cursor,3,Travel.Foot,false);
                yield return null;
                Require(field.TrenchNeeded==6 && field.TrenchPlaces.Count==0 ? null : "Blocked posts stayed available on pause");
                game.Map.Routes.Scenery(cursor,3,Travel.Foot,true);
                yield return null;
                Require(game.Ticks==tick && field.TrenchFits && field.TrenchPlaces.SequenceEqual(posts) ?
                    null : "Reopened posts missing before the next tick");
                field.Act(Action.Pause);
            }
            var state=new UnityEngine.InputSystem.LowLevel.MouseState { position=at };
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right));
            yield return null;
            Point(mouse,at);
            yield return null;
            Require(group.TrenchPosts!=null ? null : "Right-click missed the trench");
            Point(mouse,new Vector2(1090,50));
            if (film==null) for (int i=0;i<500;i++) game.Tick();
            float crest=0;
            for (int i=0;i<1500 && group.Activity!="Holding trench";i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
                if (film!=null)
                    for (int j=0;j<team.People.Length;j++)
                    {
                        var foot=field.View.Member(group,j);
                        crest=Mathf.Max(crest,foot.y-game.Map.Natural(foot.Ground()));
                    }
            }
            if (film!=null) Require(crest>.26f ? null : $"No step over the parapet, peak rise {crest:F3} m");
            for (int i=0;i<80;i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
            }
            foreach (var p in team.People) Require(p.AtTrench && p.Sheltered ? null : $"Off the floor: {p.Name} at {p.Position-center}");
            Require(group.Activity=="Holding trench" ? null : group.Activity);
            Save(lens,target,"HoldingTrench");

            // Test the animated head against the bank, not just the pose request.
            // The squad keeps one watch. Follow whoever has it, through to
            // their relief, which a filmed run waits for in real time.
            int watch=Array.FindIndex(team.People,p=>p.Vigil==Vigil.Watching);
            Require(watch>=0 ? null : "Nobody on watch in a held trench");
            var body=GameObject.Find($"{group.Call} {watch+1}").transform;
            var head=body.GetComponentsInChildren<Transform>().Single(t=>t.name=="Head");
            float low=float.PositiveInfinity,high=float.NegativeInfinity;
            bool raised=false,lowered=false;
            for (int frame=0;frame<1800;frame++)
            {
                if (film==null && raised && team.People[watch].Vigil==Vigil.Watching)
                    for (int i=0;i<4;i++) game.Tick();
                yield return null;
                yield return film?.Record() ?? posed;
                // Changing the opening roster changes the first recruit's
                // stature. Compare the pose at authored scale, from the boards.
                float clearance=head.position.y-game.Map.Natural(body.position.Ground());
                float height=LandingSurface.Boards+(clearance-LandingSurface.Boards)/body.localScale.y;
                high=Mathf.Max(high,height);
                low=Mathf.Min(low,height);
                if (!raised && clearance>0 && height>.32f)
                {
                    Save(lens,target,"TrenchLookout");
                    raised=true;
                }
                if (raised && !lowered && height<.07f)
                {
                    Save(lens,target,"TrenchCover");
                    lowered=true;
                }
                if (lowered && (film==null || frame>=360)) break;
            }
            Require(raised && lowered ? null : $"Lookout head at authored scale {low:F2} to {high:F2} m above ground");
            yield return CompactStation(lens,"TrenchWatchSmall",Action.ToggleUnit,0,585,338);
            yield return Click(mouse,hud.ControlCenter(Action.ToggleUnit));
            float inset=hud.Inset;
            yield return Click(mouse,hud.ControlCenter(Action.OccupyTrench));
            Require(hud.Inset==inset ? null : "Field order moved the camera by opening the company panel");
            Require(field.Mode==Tool.Occupy ? null : "No Occupy tool on squad card");
            yield return Escape();
            Require(field.Mode==Tool.Select && field.First==group ? null : "Escape lost squad behind Occupy");
            yield return Click(mouse,hud.ControlCenter(Action.OccupyTrench));
            int order=group.Issued;
            var turf=center+field.Rig.North*2.8f;
            var grass=(Vector2)lens.WorldToScreenPoint(turf.World(game.Map.Elevation(turf)));
            Require(hud.Hit(grass,out _).action==Action.Ground && game.Map.CutWeight(field.Rig.Intersect(grass))==0 ?
                null : $"Invalid test ground at {grass} near {field.Rig.Intersect(grass)-center}");
            yield return Click(mouse,grass);
            Require(field.Mode==Tool.Occupy && group.Issued==order ? null : $"Occupy on bare ground: {field.Mode} / {group.Task} at {field.WorldMouse-center}");
            Point(mouse,at);
            for (int i=0;i<4;i++) yield return null;
            Save(lens,target,"TrenchOrder");
            yield return Click(mouse,at);
            Require(field.Mode==Tool.Select && group.Issued==order+1 && group.TrenchPosts!=null ?
                null : "Could not reassign via Occupy");
            // Releasing over the bar cancels even a trench order already aimed.
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right));
            yield return null;
            Require(field.Aiming && field.ShowTrench ? null : "Trench drag did not start");
            Point(mouse,hud.ControlCenter(Action.Menu));
            yield return null;
            Require(!field.Aiming && group.Issued==order+1 ? null : "A release over the menu issued a trench order");
            Point(mouse,at);
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right));
            yield return null;
            state.position=at+Vector2.up*130;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right));
            yield return null;
            var facing=field.AimHeading;
            Require(field.ShowTrench && field.TrenchFits && facing.sqrMagnitude>.99f && field.View.ArrivalCount==0 ?
                null : "Facing drag lost the trench preview");
            Point(mouse,state.position);
            yield return null;
            Require(group.Issued==order+2 && group.TrenchPosts?.Length==team.People.Length ?
                null : "Facing drag replaced trench posts with a field move");
            for (int i=0;i<400 && team.LastOrder!=group.Issued;i++) game.Tick();
            Require(team.TrenchOrder==group.Issued && team.ArrivalOrder==group.Issued && Vector2.Dot(team.Heading,facing)>.99f ?
                null : "Trench assignment lost its arrival direction");
            field.Issue(center+field.Rig.North*8);
            for (int i=0;i<400;i++) game.Tick();
            Require(team.People.All(p=>!p.InTrench && !p.TrenchDuty) ? null : "Squad refused to leave trench");
            Debug.Log($"TRENCH right-click, six in cover, head above ground {low:F2} to {high:F2} m");

            // Both ends clear the old trench. Keep the press as an exact corner,
            // then follow the pointer through the rest of the freehand stroke.
            if (hud.UnitDetails) yield return Escape();
            order=group.Issued;
            yield return PressKey(UnityEngine.InputSystem.Key.T);
            Require(field.Mode==Tool.Build && field.Construction==Works.Trench && field.Shape==TrenchShape.Drawn &&
                !hud.Keys ? null : "T did not open direct freehand drawing");
            var north=field.Rig.North;
            field.Rig.Frame(center-north*5,21);
            Vector2 ScreenPoint(Vector2 p) => lens.WorldToScreenPoint(p.World(game.Map.Elevation(p)));
            var start=ScreenPoint(center-axis*10-north*2);
            var bend=center-north*10;
            var finish=center+axis*10-north*2;
            var corner=ScreenPoint(bend);
            var end=ScreenPoint(finish);
            Require(hud.Hit(start,out _).action==Action.Ground && hud.Hit(corner,out _).action==Action.Ground &&
                hud.Hit(end,out _).action==Action.Ground ? null : $"Trench gesture outside field: {start} / {corner} / {end}");
            using var stroke=DetailFilm.Open(lens,target,"TrenchStroke");
            stroke?.StartSound();
            IEnumerator HoldStroke(int frames)
            {
                if (stroke==null) yield break;
                for (int i=0;i<frames;i++)
                {
                    yield return null;
                    yield return stroke.Record();
                }
            }
            yield return Click(mouse,start);
            var anchor=field.WorldMouse;
            var along=new System.Collections.Generic.List<float>();
            var banks=new System.Collections.Generic.List<Vector2>();
            bool shortDraft=false;
            void CheckBanks(System.Collections.Generic.List<Vector2> path)
            {
                float half=Blueprint.Of(Works.Trench).Radius;
                FieldMarks.Banks(path,half,along,banks);
                for (int i=1;i<path.Count;i++)
                {
                    var run=path[i]-path[i-1];
                    if (run.sqrMagnitude<.000001f) continue;
                    // Neither rail may fold back or pinch into the stroke at a turn.
                    float shift=Vector2.Dot(banks[i]-banks[i-1],run);
                    Require(Mathf.Abs(shift)<run.sqrMagnitude && banks[i].magnitude>=half-.001f ?
                        null : $"Trench bank folded at {along[i]:F2} m of {along[^1]:F2} m");
                }
            }
            IEnumerator Draw(Vector2 from,Vector2 to,bool held)
            {
                const int frames=46;
                for (int i=1;i<=frames;i++)
                {
                    Point(mouse,Vector2.Lerp(from,to,i/(float)frames),left:held);
                    yield return null;
                    if (!held && field.PreviewLength==3 && field.PreviewMetres<3 && field.Invalid!=null)
                        shortDraft=true;
                    if (held && field.PreviewRoute is { Count: >1 } route) CheckBanks(route);
                    if (stroke!=null) yield return stroke.Record();
                }
            }
            yield return Draw(start,corner,false);
            Require(shortDraft && field.Linking && group.Issued==order && field.PreviewMetres>=3 && field.Invalid==null &&
                field.From.Point==anchor && !field.From.Attached && game.Map.CutWeight(anchor)==0 ?
                null : $"Trench anchor {anchor}, short draft rejected={shortDraft}, {field.PreviewMetres:F2} m: {field.Invalid}");
            Save(lens,target,"TrenchAnchor");
            Point(mouse,corner,left:true);
            yield return null;
            var press=field.DigFrom;
            var turn=ScreenPoint(bend+axis*5);
            var rise=ScreenPoint(bend+axis*5+north*5);
            yield return Draw(corner,turn,true);
            yield return Draw(turn,rise,true);
            yield return Draw(rise,end,true);
            var preview=field.PreviewRoute?.ToArray();
            Require(field.Dragging && group.Issued==order && field.Invalid==null && preview is { Length: >3 } &&
                preview[0]==anchor && preview[^1]==field.WorldMouse && preview.Contains(press) ?
                null : $"Freehand preview missed {press}: end {field.WorldMouse}, points {preview?.Length}, {field.Invalid}");
            Save(lens,target,"TrenchBendPreview");

            // Another player reserves the corner while the pointer stands still.
            // Only the blocked legs should turn red, even on pause.
            field.Act(Action.Pause);
            var works=game.WorksInProgress;
            var blocker=new Assignment { Type=Works.MGNest,Side=game.Viewer,Start=press,End=press };
            game.Own.AddWork(blocker);
            yield return null;
            int blocked=Array.IndexOf(preview,press);
            Require(field.Invalid!=null && !field.View.LegValid(blocked,false) &&
                field.View.LegValid(preview.Length-1,false) ? null : "Blocked corner did not preserve the clear tail");
            CheckBanks(field.PreviewRoute);
            Save(lens,target,"TrenchBlockedBend");
            yield return HoldStroke(36);
            game.Cancel(blocker);
            yield return null;
            Require(field.Invalid==null && field.PreviewRoute.SequenceEqual(preview) ?
                null : $"Corner failed to reopen on pause: {field.Invalid}");
            yield return HoldStroke(24);

            int cuts=game.Map.Cuts.Count, pending=works.Count;
            Point(mouse,end);
            yield return null;
            Require(works.Count==pending+1 && group.Issued==order && works[pending].Type==Works.Trench &&
                works[pending].Path.SequenceEqual(preview) ? null : $"Chained trench changed on release: {field.Message}");
            var trench=works[pending];
            CheckBanks(trench.Path);
            Point(mouse,new Vector2(8,24));
            yield return null;
            yield return HoldStroke(36);
            Require(field.Paused && trench.Done==0 && game.Map.Cuts.Count==cuts ? null : "Unstarted order advanced on pause");
            Save(lens,target,"TrenchBendOrder");
            field.Act(Action.Pause);
            int speed=FieldGame.SpeedChoice(field.SpeedStep);
            field.Act(Action.Speed,FieldGame.MaxSpeed);
            bool halfway=false;
            for (int i=0;i<60*30 && trench.Progress<1;i++)
            {
                yield return null;
                if (stroke!=null) yield return stroke.Record();
                if (halfway || trench.Progress<.5f) continue;
                Require(trench.Dug>0 && trench.Dug<trench.Length && game.Map.Cuts.Skip(cuts).Any(c=>
                    (c.b-trench.Along(trench.Dug)).sqrMagnitude<.0001f) ? null : "Cut and order frontier diverged");
                var badge=hud.ControlCenter(Action.WorkSite,trench.Ticket);
                Require(hud.Hit(badge,out _)==(Action.WorkSite,trench.Ticket) ? null : "Trench progress badge is covered");
                Save(lens,target,"TrenchBendHalf");
                halfway=true;
            }
            field.Act(Action.Speed,speed);
            Require(halfway && trench.Progress==1 && !works.Contains(trench) && group.Issued==order &&
                preview.All(p=>game.Map.Cuts.Skip(cuts).Any(c=>Battlefield.DistanceToLine(p,c.a,c.b)<.01f)) ?
                null : $"Freehand cut missed a vertex at {trench.Metres:F1}/{trench.Length:F1} m");
            Save(lens,target,"TrenchBendComplete");
            yield return HoldStroke(30);

            // Bridge the two cuts and stop partway. The open end must remain usable.
            yield return PressKey(UnityEngine.InputSystem.Key.T);
            yield return Click(mouse,ScreenPoint(press));
            var join=ScreenPoint(center);
            Point(mouse,join);
            yield return null;
            Require(field.From.Attached && field.To.Attached && field.Invalid==null ?
                null : $"Extension did not snap to both cuts: {field.Invalid}");
            Save(lens,target,"TrenchJoined");
            yield return HoldStroke(30);
            yield return Click(mouse,join);
            Require(works.Count==pending+1 && works[pending].Type==Works.Trench ? null : "Joined stroke refused");
            var spur=works[pending];
            Point(mouse,new Vector2(8,24));
            // The excavator has to travel back from the far end of the previous cut.
            field.Act(Action.Speed,FieldGame.MaxSpeed);
            for (int i=0;i<60*30 && spur.Dug<3;i++)
            {
                yield return null;
                if (stroke!=null) yield return stroke.Record();
            }
            field.Act(Action.Speed,speed);
            int partial=spur.Dug;
            Require(partial>=3 && partial<spur.Length ? null :
                $"No intermediate cut to cancel at {partial}/{spur.Length} m, {game.ExcavatorStatus(spur)}");
            game.Cancel(spur);
            for (int i=0;i<40;i++) game.Tick();
            yield return null;
            Require(!works.Contains(spur) && spur.Dug==partial && game.Map.Sheltered(spur.Along(partial-1)) &&
                !game.Map.Sheltered(spur.Along(partial+3)) && group.Issued==order ? null : "Stop lost the cut or continued digging");
            Save(lens,target,"TrenchPartialCancel");
            yield return HoldStroke(30);
            Debug.Log($"TRENCH exact {preview.Length}-point drag, {trench.Length:F1} m complete, {partial} m of extension retained");
        }

        static IEnumerator Squad(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var axis=field.Rig.Right;
            var center=game.OpenField(axis);
            var goal=center+axis*8;
            var team=game.StageCheck(1,Role.Line,center-axis*8);
            var group=game.Groups[team.Id];
            Require(group.People.Length==6 ? null : $"Expected six squad members, got {group.People.Length}");
            if (Flag("-barrier"))
            {
                yield return CleanView(field);
                field.Rig.Frame(center,15);
                var across=field.Rig.North*3.5f;
                var a=center-across;
                var b=center+across;
                game.Map.Fence(Works.Sandbags,a,b);
                Require(game.Move(group,goal) ? null : "Barrier move refused");
                using var detour=DetailFilm.Open(lens,target,"Detour");
                float closest=float.MaxValue, gap=float.MaxValue;
                int tick=game.Ticks, rest=0, approach=0;
                for (int frame=0;frame<60*30;frame++)
                {
                    yield return null;
                    if (detour!=null) yield return team.LastOrder==group.Issued ? detour.Record() : posed;
                    if (detour!=null && rest>0)
                        PullBack(field.Rig,approach++,center,goal-axis*2.5f,15,7.6f);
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
            field.Rig.Inspect(center,false);
            for (int i=0;i<60;i++) yield return null;
            var start=new Vector2[group.People.Length];
            for (int i=0;i<start.Length;i++) start[i]=game.FriendlyMotion(group,i,1).Position;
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
                Require(widest>=3 && widest<=14 ? null : $"{name}: squad spread {widest:F2} m");
                Debug.Log($"{name}: span {field.Rig.Span:F1}, pair distances {closest:F2}–{widest:F2} m");
                Save(lens,target,name);
                var hud=field.Display;
                Require(hud.UnitLabel(group.Id,out _,out _,out _) ? null : $"{name}: missing squad label");
                for (int i=0;i<start.Length;i++)
                {
                    Vector2 chest=lens.WorldToScreenPoint(field.View.Member(group,i)+Vector3.up*1.1f);
                    Require(hud.Hit(chest,out _)!=(Action.Unit,group.Id) ? null :
                        $"{name}: squad label covers member {i+1} at {chest}");
                }
            }

            using var film=DetailFilm.Open(lens,target,"Squad");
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
                    arrived &= m.Speed<.15f && Vector2.Distance(m.Position,goal)<9;
                }
                mean/=start.Length;
                field.Rig.Center(field.View.FilmCenter(group));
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
                // Displace the leader to the clear starting point. Both commands
                // should use the bulk of the squad rather than its first member.
                var stray=team.People[0];
                stray.Position=stray.Previous=center-axis*8;
                field.Rig.Frame(center);
                for (int i=0;i<24;i++) yield return null;
                Save(lens,target,"SquadSeparated");
                field.Act(Action.LocateStray);
                Require(field.SelectedPerson==0 ? null : "Did not locate the separated leader");
                int serial=group.Issued;
                field.Act(Action.Regroup);
                Require(group.Issued>serial && Vector2.Distance(group.Destination,goal)<8 ?
                    null : "Regroup failed to select the main body");
                for (int i=0;i<600;i++) game.Tick();
                foreach (var p in team.People)
                    Require(Vector2.Distance(p.Position,group.Destination)<9 ? null : "Regroup left a member behind");
                Debug.Log("Squad: located displaced leader and regrouped all six");
                yield return FieldOrders(field,lens,target,team,group);
                yield break;
            }
            throw new Exception($"Squad failed to settle at {goal}: {group.Activity}");
        }

        static IEnumerator FieldOrders(FieldGame field,Camera lens,RenderTexture target,Section team,Group group)
        {
            var game=field.Game;
            var hud=field.Display;
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            if (!field.Paused) field.Act(Action.Pause);
            field.Act(Action.Group,group.Id);
            var marker=team.Position-field.Rig.Right*11;
            var screen=team.Position-field.Rig.Right*6+field.Rig.North*3;
            Vector2 Pixel(Vector2 p) => lens.WorldToScreenPoint(p.World(game.Map.Elevation(p)));
            field.Rig.Frame((team.Position+marker)*.5f,16);
            yield return null;
            yield return null;
            var carrier=team.People.Single(p=>p.Kit.Carried==Special.Smoke);
            var map=hud.ControlCenter(Action.Map);
            var portrait=hud.ControlCenter(Action.Person,0);
            var smoke=hud.ControlCenter(Action.FieldPick,(int)FieldOp.Smoke);
            var fallback=hud.ControlCenter(Action.Withdraw);
            Require(hud.Hit(fallback,out _).action==Action.Withdraw && hud.Hit(smoke,out _)==(Action.FieldPick,(int)FieldOp.Smoke)
                && hud.HasPanelControl(Action.Stealth,0) && hud.HasPanelControl(Action.FieldPick,(int)FieldOp.SuppressArea) ?
                null : "Selected infantry lost its immediate orders");
            Save(lens,target,"SquadActions");
            yield return Click(mouse,hud.ControlCenter(Action.FieldOrders));
            Require(hud.ControlCenter(Action.Map)==map && hud.OverChart(map) && hud.ControlCenter(Action.Person,0)==portrait &&
                hud.Hit(portrait,out _)==(Action.Person,0) && hud.ControlCenter(Action.Withdraw)==fallback ?
                null : "Opening orders displaced the map, the portraits or Fall back");
            Require(hud.OpenPanel==Action.FieldOrders && hud.HasPanelControl(Action.FieldPick,(int)FieldOp.Illuminate) &&
                hud.ControlCenter(Action.FieldPick,(int)FieldOp.Smoke)==smoke ?
                null : "Opening field orders hid the flare or moved the smoke control");
            Save(lens,target,"FieldOrders");
            yield return CompactStation(lens,"FieldOrdersSmall",Action.FieldPick,(int)FieldOp.Trigger,1024,590);
            yield return Click(mouse,hud.ControlCenter(Action.Stealth));
            Require(team.Stealth && field.First==group ? null : "Stealth lost the selection or failed to engage");
            yield return PressKey(Key.K);
            Save(lens,target,"StealthOrders");
            yield return PressKey(Key.LeftShift,Key.K);
            Require(!team.Stealth && field.Mode==Tool.Select ? null : "Stealth shortcut did not restore normal orders");
            yield return Click(mouse,smoke);
            Require(field.Mode==Tool.FieldPoint && field.FieldChoice==FieldOp.Smoke ? null : "Smoke did not start a ground pick");
            yield return Click(mouse,hud.ControlCenter(Action.FieldPick,(int)FieldOp.SuppressArea));
            Require(field.Mode==Tool.FieldPoint && field.FieldChoice==FieldOp.SuppressArea ? null : "Failed to change point orders");
            yield return Click(mouse,smoke);
            var far=map+Vector2.right*(hud.ToMap(map).x>team.Position.x ? 60 : -60);
            Require(hud.OverChart(far) && Vector2.Distance(hud.ToMap(far),team.Position)>60 ? null : "Expected distant map target");
            yield return Click(mouse,far);
            Require(field.Mode==Tool.FieldPoint && field.Message==game.SmokeOrder(group,hud.ToMap(far),false) &&
                field.Message!=null && !carrier.Kit.Spent && game.SmokeThrows.Count==0 ?
                null : "Out-of-range smoke accepted or prevented retargeting");
            Save(lens,target,"SmokeRejected");
            yield return PressKey(Key.Escape);
            Require(field.Mode==Tool.Select && field.First==group && !carrier.Kit.Spent && game.SmokeThrows.Count==0 ?
                null : "Cancelling smoke lost the squad or spent its grenade");

            yield return PressKey(Key.K);
            yield return Click(mouse,hud.ControlCenter(Action.FieldPick,(int)FieldOp.AP));
            var before=game.Own.Supplies;
            yield return Click(mouse,Pixel(marker));
            Require(field.Mode==Tool.Select && game.WorkingMine(group) &&
                game.Own.Supplies==before-Skirmish.MineCost(game.Own.Faction,MineOrder.AP) ?
                null : $"Defence placement failed at {marker} / {field.Message}");
            for (int i=0;i<5*Production.TicksPerSecond && game.WorkingMine(group);i++) game.Tick();
            Require(game.Minefields.Any(m=>m.Armed && m.Kind==MineOrder.AP && m.Side==group.Side &&
                m.SeenBy(game.Viewer) && m.Contains(marker)) ? null : "Squad failed to mark the completed field");
            Point(mouse,new Vector2(8,24));
            yield return null;
            yield return null;
            Save(lens,target,"FieldDefence");

            yield return Click(mouse,hud.ControlCenter(Action.FieldPick,(int)FieldOp.Smoke));
            int release=game.Ticks;
            yield return Click(mouse,Pixel(screen));
            Require(game.SmokeThrows.Any(t=>t.carrier==carrier) && !carrier.Kit.Spent ?
                null : $"Smoke did not start from the kit carrier / {field.Message}");
            Point(mouse,new Vector2(8,24));
            field.Act(Action.Pause);
            using var film=DetailFilm.Open(lens,target,"SmokeRetreat");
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
            Save(lens,target,"InfantrySmoke");
            yield return PressKey(Key.LeftShift,Key.X);
            Require(group.Purpose==MovePurpose.Withdraw && (field.Message==FieldGame.WithdrawalSent)==group.Pending ?
                null : $"Fall back missed the squad or claimed an early reply / {field.Message}");
            if (group.Pending)
            {
                Require(hud.TaskLine(group,500,out bool waiting)!="Breaking contact" && waiting ?
                    null : "A pending withdrawal was presented as a sprint");
                Save(lens,target,"WithdrawalSent");
            }
            for (int i=0;i<360 && !team.Leader.Running;i++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
            }
            Require(team.Leader.Running && team.Leader.BreakingContact ? null : "Withdrawal never broke into a run");
            // Ease off the smoke during the first second, before the sprint still.
            int accepted=game.Ticks;
            var opening=field.Rig.Focus;
            float elapsed=0;
            for (int i=0;i<180 && game.Ticks<accepted+Production.TicksPerSecond;i++)
            {
                yield return null;
                var leader=field.View.Member(group,team.Leader.Slot).Ground();
                field.Rig.Frame(Vector2.Lerp(opening,leader,Mathf.SmoothStep(0,1,elapsed/.75f)),16);
                if (i==0) Require(field.Rig.Focus==opening ? null : "Camera jumped when the withdrawal began");
                elapsed+=Time.deltaTime;
                if (film!=null) yield return film.Record();
            }
            if (film==null) yield return posed;
            Require(!group.Pending && field.Message!=FieldGame.WithdrawalSent &&
                hud.TaskLine(group,500,out _)=="Breaking contact" ? null : "Withdrawal did not replace the sent notice with the reported task");
            Save(lens,target,"BreakContact");
            if (film!=null)
                for (int i=0;i<120;i++)
                {
                    yield return null;
                    field.Rig.Frame(field.View.Member(group,team.Leader.Slot).Ground(),16);
                    yield return film.Record();
                }
            if (verify) field.View.VerifySurvey(false);
        }

        // Ease in log zoom so the close end of the move doesn't rush past.
        static void PullBack(FieldCamera rig,int frame,Vector2 from,Vector2 to,float near,float far)
        {
            const int duration=64;
            if (frame<0 || frame>duration) return;
            float t=Mathf.SmoothStep(0,1,frame/(float)duration);
            rig.Frame(Vector2.Lerp(from,to,t),near*Mathf.Pow(far/near,t));
        }

        // The excavator digs while the squad stays available to occupy the line.
        static IEnumerator DigAndOccupy(FieldGame field,RenderTexture target,Section team,Vector2 at)
        {
            var game=field.Game;
            var lens=field.Rig.Lens;
            var group=game.Groups[team.Id];
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            Vector2 ScreenPoint(Vector2 p) => lens.WorldToScreenPoint(p.World(game.Map.Elevation(p)));
            Point(mouse,lens.pixelRect.center);
            field.Act(Action.Group,group.Id);
            yield return PressKey(UnityEngine.InputSystem.Key.T);
            var half=field.Rig.North*5;
            int before=game.WorksInProgress.Count, issued=group.Issued;
            yield return Drag(mouse,ScreenPoint(at-half),ScreenPoint(at+half));
            Require(game.WorksInProgress.Count==before+1 && game.WorksInProgress[before].Type==Works.Trench &&
                group.Issued==issued ? null : $"Direct trench drag refused at {at}: {field.Message}");
            var trench=game.WorksInProgress[before];

            int speed=FieldGame.SpeedChoice(field.SpeedStep);
            field.Act(Action.Speed,FieldGame.MaxSpeed);
            bool digging=false;
            for (int i=0;i<60*30 && trench.Progress<1;i++)
            {
                yield return null;
                if (digging || trench.Progress<.5f) continue;
                yield return posed;
                Require(group.Issued==issued && trench.Dug>0 ? null : "Trench failed to progress independently");
                Save(lens,target,"FirefightDig");
                digging=true;
            }
            field.Act(Action.Speed,speed);
            Require(digging && trench.Progress==1 ? null : $"Trench stopped at {trench.Metres:F1}/{trench.Length:F1} m");
            var post=ScreenPoint(trench.Along(trench.Length*.5f));
            field.Act(Action.OccupyTrench);
            Point(mouse,post);
            yield return null;
            yield return posed;
            Require(field.TrenchFits && field.TrenchNeeded==team.People.Length ? null :
                $"Finished trench fits {field.TrenchPlaces.Count}/{team.People.Length} at {field.WorldMouse}");
            Save(lens,target,"FirefightOrder");
            int order=group.Issued;
            yield return Click(mouse,post);
            Require(group.Issued==order+1 && group.TrenchPosts!=null ? null : "Occupy click missed the finished trench");
            yield return Click(mouse,lens.pixelRect.center);
            bool moving=false;
            for (int i=0;i<60*25 && !team.People.All(p=>p.AtTrench);i++)
            {
                yield return null;
                if (moving || !team.People.Any(p=>p.TrenchDuty && p.Walking && p.Position!=p.Previous)) continue;
                yield return posed;
                Save(lens,target,"FirefightMoving");
                moving=true;
            }
            Require(moving ? null : "No movement into the new trench");
            Require(team.People.All(p=>p.AtTrench && p.Sheltered) ? null : "Trench squad still on the bank");
            yield return posed;
            Save(lens,target,"FirefightReady");
        }

        static IEnumerator Firefight(FieldGame field,Camera lens,RenderTexture target)
        {
            if (Flag("-profile-vfx"))
            {
                yield return ProfileVfx(field,target);
                yield break;
            }
            bool close=Flag("-cinematic");
            if (close) yield return CleanView(field);
            if (Flag("-mounted-guns"))
            {
                foreach (var role in new[]{Role.AFV,Role.Warden})
                foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
                    if (role==Role.Warden || faction!=Faction.FreeTowns)
                        yield return MountedGuns(field,lens,target,role,faction);
                yield break;
            }
            if (Flag("-blast-replay"))
            {
                yield return BlastReplay(field,lens,target);
                yield break;
            }
            if (Flag("-hull-hits"))
            {
                yield return HullHits(field,lens,target);
                yield break;
            }
            if (Flag("-ricochet"))
            {
                yield return Ricochets(field,lens,target);
                yield break;
            }
            var game=field.Game;
            var rig=field.Rig;
            var axis=rig.Right;
            var across=rig.North;
            var center=game.OpenField(axis);
            var left=center-axis*7;
            var right=center+axis*7;
            game.Map.Fence(Works.Sandbags,right-axis-across*5,right-axis+across*4);
            rig.Frame(center,18);
            var framing=(rig.Focus,rig.Bearing,rig.Span,lens.transform.position);
            var first=game.StageCheck(1,Role.Line,left-axis*3);
            yield return DigAndOccupy(field,target,first,left);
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
            var frames=new (int age,string name,bool? wave)[] {
                (Grenade.Flight/2-Grenade.Fuse,"FirefightThrow",false),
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
                        if (round.Tick!=game.Ticks) continue;
                        observed=round;
                        break;
                    }
                if (observed is not Grenade subject) return;
                int age=game.Ticks-subject.Explosion;
                var moment=frames[next];
                if (age<moment.age) return;
                Require(age==moment.age ? null : $"Skipped {moment.name} at {age} ticks");
                var point=lens.WorldToScreenPoint(subject.Landing);
                bool wave=field.View.HasPressureFront(subject.Explosion);
                bool marked=field.View.HasGroundMark(subject.Landing.Ground());
                if (!close)
                {
                    Require(framing==(rig.Focus,rig.Bearing,rig.Span,lens.transform.position) && point.z>0 && lens.pixelRect.Contains(point)
                        ? null : $"{moment.name} lost the impact at {point}");
                    Require(marked==(age>=0) && (!moment.wave.HasValue || wave==moment.wave)
                        ? null : $"{moment.name} at {subject.Landing}: wave={wave}, ground mark={marked}");
                }
                Save(lens,target,moment.name);
                Debug.Log($"{moment.name} {target.width}x{target.height} tick {game.Ticks}, impact {subject.Explosion} at {point}, wave={wave}, ground mark={marked}");
                ++next;
            }

            Section flank=null;
            // -clip: the exchange as a 12 s film at 30 frames a second, picture
            // and sound (Clip000.jpg... and Clip.wav next to the app).
            const int ClipFrames=360;
            bool filming=close || Flag("-clip"), hearing=false;
            int filmed=0, pace=Time.captureFramerate, channels=AudioSettings.speakerMode==AudioSpeakerMode.Mono ? 1 : 2;
            var sound=new System.Collections.Generic.List<float>();
            int sampled=game.Ticks, moving=0, standing=0;
            for (int frame=0;frame<1800;frame++)
            {
                yield return null;
                yield return posed;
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
                    Save(lens,target,$"Clip{filmed:000}",true);
                    if (close)
                    {
                        PullBack(rig,filmed-51,focus,center,portrait,15);
                        PullBack(rig,filmed-215,center,right-axis*.85f,15,portrait);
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
                    if (blue && red) { Save(lens,target,"Firefight"); exchange=true; }
                }
                if (!dive)
                    foreach (var p in first.People)
                        if (p.DiveUntil-game.Ticks==7) { Save(lens,target,"FirefightDive"); dive=true; break; }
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
                    Save(lens,target,"FirefightRescueWide");
                }
                rig.Inspect(field.View.FilmPosition(helper),true);
                for (int i=0;i<25;i++) yield return null;
                rig.Center(field.View.FilmPosition(helper));
                yield return posed;
                Save(lens,target,"FirefightRescue");
                rescue=true;
                using var rescueFilm=DetailFilm.Open(lens,target,"Rescue");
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
            yield return Armor(field,lens,target,filming);
        }

        // Record the actual player mix. The squad and medic must hear about
        // the losses through their reports, never a direct playback request.
        static IEnumerator RadioExchange(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var net=field.Voices;
            var axis=field.Rig.Right;
            var center=game.OpenField(axis);
            var squad=game.StageCheck(1,Role.Line,center-axis*6,"Squad 01");
            var medic=game.StageCheck(1,Role.Medic,center-axis*10,"Medic 01");
            var group=game.Groups[squad.Id];
            field.Rig.Inspect(center,false);
            for (int i=0;i<90;++i) yield return null;
            Require(net.Ready ? null : "Missing squad voices");
            var small=CaptureBuffer(844,390);
            int frame=0,spoken=net.Spoken,compact=0;
            bool order=false,ack=false,urgent=false,reply=false;
            void Observe()
            {
                ++frame;
                if (frame==6) Require(game.Move(group,center+axis*3) ? null : "Squad move refused");
                if (frame==300)
                    for (int i=1;i<=2;i++) squad.People[i].ResolveInjury(game.Map,true,.8f,game.Ticks);
                if (frame==600) game.StageCheck(-1,Role.Line,center+axis*10);
                if (compact>0 && --compact==0)
                {
                    Save(lens,small,"RadioCompact");
                    CaptureTarget(lens,target);
                }
                if (spoken==net.Spoken || net.Caption==null) return;
                spoken=net.Spoken;
                Debug.Log($"RADIO {frame/30f:F1}s {net.Speaker}: {net.Caption}");
                if (frame<300)
                {
                    if (net.Speaker=="Command") order=true;
                    if (net.Speaker==group.Call && order) ack=true;
                }
                else if (net.Urgent && net.Speaker==group.Call && !urgent)
                {
                    urgent=true;
                    Save(lens,target,"RadioCall");
                    CaptureTarget(lens,small);
                    compact=5;
                }
                else if (urgent && net.Speaker==game.Groups[medic.Id].Call)
                {
                    if (!reply) Save(lens,target,"RadioAnswer");
                    reply=true;
                }
            }
            int initial=net.Spoken,local=net.Recorded;
            yield return Recording("RadioExchange",30*34,0,lens,target,Observe);
            Debug.Log($"Radio playback: {net.Spoken-initial} transmissions, {net.Recorded-local} from local recordings. Data directory: {Application.persistentDataPath}");
            CaptureTarget(lens,target);
            small.Release();
            Destroy(small);
            Require(order && ack && urgent && reply ? null :
                $"Incomplete radio exchange: order={order} answer={ack} distress={urgent} response={reply}");
        }

        // Our tank and IFV against theirs 44 m apart on open ground, with our
        // anti-tank team on their flank, at mid zoom: every vehicle weapon has
        // to fire. Armor.wav, and with -clip a film (Armor000.jpg...).
        static IEnumerator Distant(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var rig=field.Rig;
            var audio=field.Sounds;
            rig.Inspect(game.Company.Yard,false);
            for (int i=0;i<75;i++) yield return null;
            // Isolate combat from ambience, interface and vehicle beds.
            foreach (var source in Resources.FindObjectsOfTypeAll<AudioSource>())
                if (source && !source.GetComponent<BattleBus>()) source.mute=true;
            FieldAudio.EffectsVolume=0;
            Vector2 near=rig.Focus, far=game.Rival.Yard;
            Require((far-near).magnitude>300 ? null : "Listener not across the district");
            int frame=0, before=audio.Requested;
            void Shot(Vector2 at,Weapon sound)
            {
                var side=(at==far?Vector2.Perpendicular((far-near).normalized):rig.Right)*8;
                game.AudioCheckShot((at-side).World(1),(at+side).World(1),sound);
            }
            int dense=0, held=0;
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
                        break;
                    case 630:
                        dense=audio.Scheduled;
                        for (int i=0;i<20;i++) Shot(i%2==0?near:far,Weapon.Rifle);
                        Shot(near,Weapon.Cannon);
                        Shot(far,Weapon.Autocannon);
                        break;
                    case 640:
                        Require(audio.Scheduled-dense==66 ? null : $"Dense mix {audio.Scheduled-dense}/66");
                        field.Act(Action.Pause);
                        break;
                    case 642: held=audio.Rendered; break;
                    case 655:
                        Require(field.Paused && held==audio.Rendered ? null : "Paused mix advanced");
                        field.Act(Action.Pause);
                        break;
                }
            }
            yield return Recording("Distant",840+Mathf.CeilToInt(30*FieldAudio.TravelDelay((far-near).magnitude+8)),0,lens,target,Score);
            Debug.Log($"DISTANT {(far-near).magnitude:F0} m: requested {audio.Requested-before}, scheduled {audio.Scheduled}, rendered {audio.Rendered}, peak overlap {audio.PeakOverlap}");
            // 26 shots each with a report, passing sound and impact, plus
            // two coincident launches, two warnings and two matching bursts.
            Require(audio.Requested-before==84 && audio.Requested==audio.Scheduled && audio.Scheduled==audio.Rendered &&
                audio.PeakOverlap>=66 && !audio.PlayingSounds.Any() ? null : "Missing, truncated or repeated events");
            var fleet=new Section[6];
            for (int i=0;i<fleet.Length;i++)
                fleet[i]=game.StageCheck(1,i%2==0?Role.Tank:Role.IFV,near+rig.Right*(i-2.5f)*6+rig.North*12);
            game.Tick();
            FieldAudio.EffectsVolume=1;
            yield return Recording("Machines",90,0,lens,target);
            Require(audio.ActiveMachines>=6 ? null : "Missing vehicle beds");
            FieldAudio.EffectsVolume=0;
            void Loss(int i)
            {
                var s=fleet[i];
                game.AdvancePoseClock();
                for (int j=0;j<Profile.Durability(s.Role);j++) s.Leader.Wound(false,game.Ticks);
            }
            frame=0;
            int start=audio.Scheduled;
            yield return Recording("ArmorLoss",450,0,lens,target,() =>
            {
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
            Require(audio.Scheduled-start==17 ? null : "Missing armor loss layers: "+(audio.Scheduled-start));
            FieldAudio.EffectsVolume=1;
            yield return Armor(field,lens,target,false,true);
        }

        // scenario fire -- -profile-vfx. Warm each lens with the same sequence.
        // Ten seconds includes the last column's drift and fade before the next pass.
        static IEnumerator ProfileVfx(FieldGame field,RenderTexture target)
        {
            const int fps=60, seconds=10, frames=seconds*fps, spacing=fps/4, grid=3;
            Require(target.width==1440 && target.height==900 && Time.captureFramerate==fps && field.MatchSpeed==1
                ? null : "VFX profile needs the standard 1440x900, 60 Hz, 1x fire scenario");
            var game=field.Game;
            var rig=field.Rig;
            var right=rig.Right;
            var center=game.OpenField(right);
            var subject=game.StageCheck(1,Role.Line,center+right*5).People[0];
            bool captures=Flag("-vfx-captures");
            writing.GetAwaiter().GetResult(); // Finish the scenario's opening PNG.
            var samples=new (int tick,float phase,int age,double wall,double view,double effects,
                long? events,int collections,int sprites,int waves)[2*frames];
            var runs=new (int start,ulong before,ulong after,float span)[2];
            using var counter=AllocationCheck.TryCreateForPlayer();
            int sync=QualitySettings.vSyncCount,limit=Application.targetFrameRate;
            bool timed=Timings.On;
            try
            {
                QualitySettings.vSyncCount=0;
                Application.targetFrameRate=-1;
                Timings.On=true;
                Timings.Reset();
                for (int run=0;run<runs.Length;run++)
                {
                    if (run==0) rig.Frame(center+right*1.8f,12);
                    else rig.Center(center,fieldZoom:true);
                    yield return null;
                    yield return posed;
                    int first=run*frames, landing=0, initialFrame=0, lastCapture=-1;
                    for (int i=-frames;i<frames;i++)
                    {
                        int f=i<0 ? i+frames : i;
                        if (i==0)
                        {
                            initialFrame=Time.frameCount;
                            runs[run]=(game.Ticks,game.StateHash(),0,rig.Span);
                        }
                        // One close impact or three rows a quarter second apart.
                        int side=run==0 ? 1 : grid;
                        if (f%spacing==0 && f/spacing<side)
                        {
                            var row=center+rig.North*((f/spacing-side/2)*5);
                            for (int j=0;j<side;j++)
                            {
                                var shot=StageBurst(game,subject,row+right*((j-side/2)*6),right);
                                if (f==0 && j==0) landing=shot.LandingTick;
                            }
                        }
                        int gc=GC.CollectionCount(0);
                        counter?.Start();
                        double at=Time.realtimeSinceStartupAsDouble;
                        yield return null;
                        yield return posed;
                        double wall=(Time.realtimeSinceStartupAsDouble-at)*1000;
                        long? events=counter?.StopFrame();
                        int age=game.Ticks-landing;
                        if (i<0)
                        {
                            if (captures && (age is 0 or 5 or 20 or 60) && age!=lastCapture)
                            {
                                lastCapture=age;
                                Save(rig.Lens,target,$"Vfx{run}-{age}",jpg:true);
                            }
                            continue;
                        }
                        // FinishFrame publishes the sprites in LateUpdate. NoteFrame
                        // closes that same frame's CPU intervals in the NEXT Update.
                        samples[first+i]=(game.Ticks,field.Phase,age,wall,0,0,events,GC.CollectionCount(0)-gc,
                            field.View.EffectSprites,field.View.ActiveWaves);
                        if (i>0) Record(first+i-1);
                    }
                    runs[run].after=game.StateHash();
                    Require(Time.frameCount-initialFrame==frames && game.Ticks-runs[run].start==seconds*Production.TicksPerSecond
                        ? null : "VFX profile lost frame or tick parity");
                    yield return null;
                    Record(first+frames-1);
                }
            }
            finally
            {
                Timings.On=timed;
                QualitySettings.vSyncCount=sync;
                Application.targetFrameRate=limit;
            }

            void Record(int index)
            {
                samples[index].view=Timings.Last(Timings.Part.View);
                samples[index].effects=Timings.Last(Timings.Part.Effects);
            }

            static string Events(long? n) => n?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unavailable";
            var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Vfx.csv"));
            using var output=new StreamWriter(path);
            output.WriteLine("workload,frame,tick,phase_s,age_ticks,wall_ms,view_ms,effects_ms,main_thread_gc_alloc_events,collections,sprites,waves,thread_cpu,span,start_hash,end_hash");
            bool valid=true;
            for (int run=0;run<runs.Length;run++)
            {
                string name=run==0 ? "close" : "field";
                var info=runs[run];
                long? events=0;
                for (int f=0;f<frames;f++)
                {
                    var s=samples[run*frames+f];
                    events+=s.events;
                    output.WriteLine(FormattableString.Invariant($"{name},{f},{s.tick},{s.phase:R},{s.age},{s.wall:F6},{s.view:F6},{s.effects:F6},{Events(s.events)},{s.collections},{s.sprites},{s.waves},{Timings.MeasuresCpu},{info.span:R},{info.before:X16},{info.after:X16}"));
                }
                var rows=samples.Skip(run*frames).Take(frames);
                int waves=rows.Max(s=>s.waves);
                Debug.Log($"VFX {name} span={info.span} frames={frames} ticks={info.start}..{rows.Last().tick} hash={info.before:X16}..{info.after:X16} "+
                    $"thread_cpu={Timings.MeasuresCpu} peak_ms effects={rows.Max(s=>s.effects):F4} view={rows.Max(s=>s.view):F4} wall={rows.Max(s=>s.wall):F4} "+
                    $"view_over_4ms={rows.Count(s=>s.view>4)} waves={waves} sprites={rows.Max(s=>s.sprites)} "+
                    $"main_thread_gc_alloc_events={Events(events)} collections={rows.Sum(s=>s.collections)} csv={path}");
                valid &= waves==(run==0 ? 1 : grid*grid) && rows.Any(s=>s.sprites>0) && rows.All(s=>s.view>0 && s.effects>0);
            }
            Require(valid ? null : "Unexpected VFX wave count, missing sprites or incomplete frame timings");
        }

        static Shot StageBurst(Skirmish game,Person subject,Vector2 at,Vector2 right)
        {
            var point=at.World(game.Map.Elevation(at));
            var shot=new Shot(point-right.World(0)*26+Vector3.up*2,point,-1,game.Ticks+1,
                false,true,Weapon.Cannon,Strike.Ground,blastRound:true);
            game.StageFlight(shot,subject);
            return shot;
        }

        // A ground impact beside the selected actor, through the same flight,
        // motion and effect queues as a live match. No staged injuries.
        static IEnumerator BlastReplay(FieldGame field,Camera lens,RenderTexture target)
        {
            yield return CleanView(field);
            var game=field.Game;
            var right=field.Rig.Right;
            var north=field.Rig.North;
            bool close=Flag("-cinematic");
            using var film=DetailFilm.Open(lens,target,close ? "BurstClose" : "BurstField");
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
            if (film!=null && !close) field.Rig.Center(focus,true);
            else field.Rig.Frame(focus,12);
            void Still(string name)
            {
                if (film!=null) film.Still(name);
                else Save(lens,target,name);
            }
            if (film!=null)
            {
                Time.captureFramerate=30;
                yield return SettleSurvey(field);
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
            var shot=StageBurst(game,subject,subject.Position-right,street ? Vector2.right : right);
            int age=-1;
            for (int frame=0;frame<360 && age<64;frame++)
            {
                yield return null;
                yield return film?.Record(true) ?? posed;
                int now=game.Ticks-shot.LandingTick;
                bool visible=field.View.HasPressureFront(shot.LandingTick);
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
                        $"Near miss at {shot.Impact} due {shot.LandingTick}, wave {visible}, injury {subject.InjuryTick} at {subject.Position}");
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
                    Require(visible ? null : "Wave vanished in the first second");
                    Still("BurstDust");
                }
            }
            Require(age>=64 ? null : "Blast replay did not advance");
            Require(!field.View.HasPressureFront(shot.LandingTick) ? null : "Pressure front never settled");
            Still("BurstAfter");
            // The smoke keeps moving after the pressure front has settled.
            if (film!=null)
                for (int i=0;i<6*Time.captureFramerate;i++)
                {
                    yield return null;
                    yield return film.Record(true);
                }
            Time.captureFramerate=60;
        }

        static IEnumerator Ricochets(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var axis=(-field.Rig.Right+field.Rig.North*.32f).normalized;
            var direct=-field.Rig.North+field.Rig.Right*.43f;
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
            field.SetPhase(444);
            field.Rig.Frame(tank.Position-field.Rig.North*1.7f,11);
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
            yield return Recording("Ricochet",210,Flag("-clip") ? 1 : 0,lens,target,Capture,afterPose:true);
            Require(impacts==8 && skips==7 && tank.Injuries>0 && tank.PendingArmorDamage==0 ? null :
                $"Expected seven glances and one direct hit, got {skips}/{impacts}, injuries {tank.Injuries}");
        }

        // Isolate the receiving vehicle from firing flashes. Stage the
        // inbound shots only. Flight, damage, suspension, light and sound all
        // pass through the ordinary player loop.
        static IEnumerator HullHits(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var right=field.Rig.Right;
            var north=field.Rig.North;
            var cannon=-right-north*.61f;
            var burst=right-north*.39f;
            var rocket=right+north*1.4f;
            // The three firing positions extend beyond OpenField's clear plot.
            bool Clear(Vector2 at,Vector2 offset,bool arc=false)
            {
                var (from,to)=game.HullLane(at,offset);
                return ShotPath.First(game.Map,from,to,arc).Passed;
            }
            var center=game.OpenField(right,p=>game.Map.Routes.Free(p,Travel.Wheel) &&
                Clear(p,cannon) && Clear(p,burst) && Clear(p,rocket,true));
            var tank=game.StageCheck(1,Role.Tank,center).Leader;
            tank.Facing=(north+right*.46f).normalized;
            tank.NextRound=int.MaxValue;
            field.SetPhase(444);
            field.Rig.Frame(center,10.8f);
            int frame=0,landings=0;
            float peak=0;
            Shot pending=default;
            FieldView.VehicleRig response=null;
            Vector2 rest=default;
            Vector2 Angles() => new Vector2(response.Sway,response.Pitching);
            Shot Resolved() => game.Shots.Last(s=>s.Tick==pending.Tick && s.Muzzle==pending.Muzzle);
            void Capture()
            {
                if (response!=null)
                    peak=Mathf.Max(peak,Vector2.Distance(rest,Angles()));
                if (pending.Hit)
                {
                    if (game.Ticks<pending.LandingTick)
                        Require(tank.DamageTick!=pending.LandingTick && !field.View.HasPressureFront(pending.LandingTick)
                            ? null : "Early vehicle reaction");
                    else
                    {
                        var hit=Resolved();
                        var rig=field.View.HullContact(hit,hit.Muzzle,out var point,out var face);
                        bool wave=field.View.HasPressureFront(hit.LandingTick);
                        Require(hit.Strike==Strike.Armor && hit.StruckVehicle==tank.Team.Id && hit.LandingTick==pending.LandingTick &&
                            rig!=null && rig.ImpactTick==hit.LandingTick && rig.ContactTick==rig.ImpactTick &&
                            tank.DamageTick==hit.LandingTick && wave && point==hit.Impact &&
                            Vector3.Dot(face,hit.ImpactTangent)<0 && Vector3.Distance(point,pending.Impact)>.5f
                            ? null : $"{hit.Weapon} expected tank at {pending.LandingTick}, got {hit.Strike} at {hit.LandingTick} " +
                                $"{point:F3} normal {face:F3}, damage {tank.DamageTick}, rig {rig?.ImpactTick}/{rig?.ContactTick}, wave {wave}");
                        landings++;
                        pending=default;
                    }
                }
                switch (frame++)
                {
                    case 22:
                        pending=game.StageHullHit(tank,Weapon.Cannon,cannon);
                        response=field.View.HullContact(pending,pending.Muzzle,out _,out _);
                        Require(response!=null ? null : "Missing hull before the first shot");
                        // The parked tank rests at the slope under its tracks.
                        rest=Angles();
                        break;
                    case 97: case 105: case 113: pending=game.StageHullHit(tank,Weapon.Autocannon,burst); break;
                    case 170: pending=game.StageHullHit(tank,Weapon.Launcher,rocket); break;
                }
            }
            yield return Recording("Hits",252,1,lens,target,Capture);
            Require(landings==5 && tank.Mobile ? null : "Missing vehicle reactions: "+landings);
            float residual=Vector2.Distance(rest,Angles());
            Require(peak>.5f && residual<peak*.1f && !field.View.HasPressureFront(response.ImpactTick) ? null :
                $"Hull response did not settle, rest {rest}, peak {peak:F2}, residual {residual:F3}");
            Debug.Log($"HULL {landings} contacts and shockwaves, rest {rest}, peak {peak:F2}°, residual {residual:F3}°");

            // Keep the same aim point. The first incoming lane crosses a steel
            // beam, the second passes between the two obstacles into the tank.
            using var film=DetailFilm.Open(lens,target,"SteelCover");
            if (film==null) yield break;
            yield return CleanView(field);
            var barrier=tank.Position-right*6;
            const Works steel=Works.TankTraps;
            float length=Battlefield.SegmentLength(steel);
            var end=north*(length*.5f);
            game.Map.Fence(steel,barrier-end,barrier+end);
            var pad=game.Map.SegmentPose(barrier,north,length,length);
            var aim=tank.Position.World(game.Map.Natural(tank.Position)+1.12f);
            field.Rig.Frame(barrier+right*2.6f,8.5f);
            int injuries=tank.Injuries;
            frame=0;
            void Incoming()
            {
                if (frame==15 || frame==90)
                {
                    var cross=pad.at+pad.turn*new Vector3(0,.754f,frame==15 ? pad.stretch : 0);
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
            yield return Recording("SteelCover",156,0,lens,target,Incoming,film);
            Require(!pending.Hit && tank.Injuries==injuries+1 ? null : "Missing shot through steel");

            // Look through the lane beside the tent, then hit canvas and the metal office.
            using var baseFilm=DetailFilm.Open(lens,target,"BaseCover");
            var camp=game.Company.Sites[0];
            var turn=Quaternion.Euler(0,camp.Yaw,0);
            Vector3 Yard(float x,float z) => camp.Position.World(game.Map.Natural(camp.Position)+2.2f)+
                turn*new Vector3(-x,0,z)*camp.Plan.Scale;
            field.SetPhase(200);
            field.Rig.Frame(camp.Position,10);
            yield return SettleSurvey(field);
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
            yield return Recording("BaseCover",108,0,lens,target,YardFire,baseFilm);
        }

        static IEnumerator Armor(FieldGame field,Camera lens,RenderTexture target,bool film,bool distant=false)
        {
            var game=field.Game;
            var axis=field.Rig.Right;
            var across=field.Rig.North;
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
                field.Rig.Frame(focus,portrait);
            }
            else
            {
                field.Rig.Center(mid,true);
                int notches=Mathf.RoundToInt(Mathf.Log(46/field.Rig.Span)/Mathf.Log(1.16f));
                var middle=lens.pixelRect.center;
                if (notches!=0) field.Rig.Steer(1/60f,new CameraInput{ Wheel=-notches, Pointer=middle });
            }
            int counted=game.Ticks, cannon=0, autocannon=0, launcher=0;
            int frame=0;
            void Count()
            {
                if (close && subject==null) PullBack(field.Rig,frame++-82,focus,mid,portrait,35);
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
                field.Rig.Center(listen,true);
                field.Rig.Inspect(listen,false);
                for (int i=0;i<45;i++) { yield return null; Count(); }
                float distance=(field.Rig.Focus-mid).magnitude;
                int prior=field.Sounds.Scheduled;
                Require(distance>200 ? null : "Conflict not distant: "+distance);
                yield return Recording("AcrossTowns",210,0,lens,target,Count);
                Require(field.Sounds.Scheduled>prior ? null : "No real distant exchange");
                Debug.Log($"ACROSS {distance:F0} m: {field.Sounds.Scheduled-prior} new sounds");
                // Keep the opening exchange audible across town. Bring the last
                // vehicle into the overview as a separate sound cue.
                AddCarrier();
                field.Rig.Overview();
                yield return Recording("OverviewMix",90,0,lens,target,Count);
                field.Rig.Center(mid,true);
                field.Rig.Inspect(mid,false);
                yield return Recording("BusyArmor",270,0,lens,target,Count);
                Require(field.Sounds.ActiveMachines>=4 ? null : "Lost vehicle loops");
            }
            else yield return Recording("Armor",360,film ? 1 : 120,lens,target,Count);
            Debug.Log($"ARMOR {cannon} cannon, {autocannon} autocannon and {launcher} launcher rounds at {mid}");
            Require(cannon>0 && autocannon>0 && launcher>0 ? null :
                $"armour duel at {mid}: cannon {cannon}, autocannon {autocannon}, launcher {launcher}");
        }

        // Finish the drone scenario with a separate, paid flight. Use real
        // pointer hits at both scales and compare the borrowed lens on return.
        static IEnumerator AirReview(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,
            UnityEngine.InputSystem.Mouse mouse)
        {
            var game=field.Game;
            if (!field.Paused) field.Act(Action.Pause);
            hud.Fold();
            yield return null;
            Require(!hud.HasPanelControl(Action.AirView,0) ? null : "Flight escaped the Support menu");
            yield return Click(mouse,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
            Require(hud.OpenPanel==Action.Support && hud.Keys && hud.Tab==FieldHud.SupportTab && hud.HasPanelControl(Action.AirView,0)
                && hud.HasPanelControl(Action.Buy,(int)Role.Hauler) && hud.HasPanelControl(Action.Buy,(int)Role.Ambulance)
                && !hud.HasPanelControl(Action.Fleet,(int)Role.Hauler)
                ? null : "Support did not present flights and field vehicles together");
            yield return Click(mouse,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
            field.Rig.CancelNavigation();
            IEnumerator AirKey(Vector2 at,float wheel=0,bool middle=false)
            {
                var steady=SteadyField(field);
                Point(mouse,at,wheel,middle:middle);
                var key=PressKey(UnityEngine.InputSystem.Key.Y);
                while (key.MoveNext())
                {
                    yield return key.Current;
                    steady(middle ? "Drag across Reaper placement" : "Wheel on the Reaper shortcut");
                }
            }
            var rig=field.Rig;
            var station=game.OpenField(rig.Right,q=>(q-game.Map.Size.Center).sqrMagnitude<64*64 &&
                !game.ProtectedYard(game.Own,q) &&
                game.Map.ClearView(q,1.5f,q+rig.North*18,1.5f) &&
                game.People.All(p=>(q-p.Position).sqrMagnitude>80*80),district:true);
            rig.Frame(station,72);
            game.Own.Supplies=Sortie.Price-1;
            yield return null;
            yield return AirKey(lens.pixelRect.center,1);
            Require(field.Mode==Tool.Select && !game.Own.Air.Active && game.Own.Supplies==Sortie.Price-1 ?
                null : "Unaffordable shortcut entered placement or spent supplies");
            yield return Click(mouse,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
            yield return Click(mouse,hud.ControlCenter(Action.AirView));
            Require(hud.OpenPanel==Action.Support && field.Mode==Tool.Select && !game.Own.Air.Active && game.Own.Supplies==Sortie.Price-1 ?
                null : "Unaffordable flight entered placement or debited supplies");
            Save(lens,target,"ReaperShortfall");
            var shortage=field.Message;
            game.Own.Supplies=Sortie.Price;
            yield return null;
            Require(shortage!=null && field.Message!=shortage ? null : "Reaper shortfall did not clear after resupply");
            Save(lens,target,"SupportReady");
            yield return CompactStation(lens,"AirOffer",Action.AirView,0,585,338);
            yield return Click(mouse,hud.ControlCenter(Action.AirView));
            Require(field.Mode==Tool.AirStation ? null : "Reaper Drone did not arm placement");
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            Require(field.Mode==Tool.Select && game.Own.Supplies==Sortie.Price ? null : "Cancelling placement spent supplies");
            Point(mouse,lens.pixelRect.center,middle:true);
            yield return null;
            Require(rig.Grabbing ? null : "No camera grab before Reaper placement");
            yield return AirKey(lens.pixelRect.center+Vector2.right*60,middle:true);
            Require(!rig.Grabbing && field.Mode==Tool.AirStation ? null : "Reaper shortcut retained the camera grab");
            yield return Click(mouse,lens.WorldToScreenPoint(station.World(game.Map.Elevation(station))));
            Require(!field.InAir && game.Own.Supplies==0 && game.Own.Air.Active &&
                game.Own.Air.UntilReady(game.Ticks)==Sortie.Travel ? null : "Flight skipped transit or charged incorrectly");
            yield return Click(mouse,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
            Save(lens,target,"SupportEnRoute");
            yield return CompactStation(lens,"ReaperEnRoute",Action.RecallAir,game.Own.Air.Ticket,585,338);
            int priorSpeed=FieldGame.SpeedChoice(field.SpeedStep);
            int changedSpeed=priorSpeed==1 ? 2 : 1;
            yield return TapWithKeys(hud.ControlCenter(Action.Speed,changedSpeed),UnityEngine.InputSystem.Key.Y);
            Require(!field.InAir && field.SpeedStep==changedSpeed && hud.OpenPanel==Action.Support ?
                null : "Flight shortcut bypassed transit or swallowed the speed change");
            yield return Click(mouse,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
            Require(hud.OpenPanel==Action.Ground && game.Own.Air.Active ? null : "Closing Support recalled the flight");
            yield return Click(mouse,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
            yield return TapWithKeys(hud.ControlCenter(Action.Speed,priorSpeed),UnityEngine.InputSystem.Key.Escape);
            Require(hud.OpenPanel==Action.Ground && FieldGame.SpeedChoice(field.SpeedStep)==priorSpeed && field.Paused ?
                null : "Closing Support with Escape swallowed the speed change");
            var ground=(Vector2)lens.WorldToScreenPoint(station.World(game.Map.Elevation(station)));
            PressRight(mouse,ground);
            yield return null;
            Require(field.Aiming ? null : "Missing ground aim during Reaper transit");
            int issued=field.First.Issued;
            var speedButton=hud.ControlCenter(Action.Speed,changedSpeed);
            Point(mouse,speedButton);
            Point(mouse,speedButton,left:true,right:true);
            yield return PressKey(UnityEngine.InputSystem.Key.Y);
            Require(!field.Aiming && !field.InAir && FieldGame.SpeedChoice(field.SpeedStep)==priorSpeed ?
                null : "A new right press kept the old aim or activated the clock");
            Point(mouse,ground);
            yield return null;
            Require(field.First.Issued==issued ? null : "Releasing the new press issued the old order");
            PressRight(mouse,ground);
            yield return null;
            Require(field.Aiming ? null : "A fresh aim failed after pressing again over the clock");
            Point(mouse,speedButton,left:true,right:true);
            yield return PressKey(UnityEngine.InputSystem.Key.Y);
            Require(!field.Aiming && !field.InAir && field.SpeedStep==changedSpeed ? null : "Held aim consumed the speed click");
            Point(mouse,ground);
            yield return null;
            yield return Click(mouse,hud.ControlCenter(Action.Speed,priorSpeed));
            Require(field.First.Issued==issued && FieldGame.SpeedChoice(field.SpeedStep)==priorSpeed && field.Paused ?
                null : "Releasing the cancelled aim issued a move or blocked the next speed click");
            for (int i=0;i<Sortie.Travel;i++) game.Tick();
            var truck=game.StageCheck(-1,Role.Hauler,station).Leader;
            var wreck=game.StageCheck(-1,Role.Hauler,station-rig.Right*9).Leader;
            wreck.Wound(false,game.Ticks,damage:Profile.Durability(wreck.Team.Role));
            game.StageCheck(-1,Role.Line,station+rig.Right*8);
            yield return null;
            var position=lens.transform.position;
            var rotation=lens.transform.rotation;
            float size=lens.orthographicSize;
            float fieldAlpha=field.View.DisplayedAlpha(truck.Key,out _);
            var fieldView=SteadyField(field);
            int start=game.Ticks;
            yield return Click(mouse,hud.ControlCenter(Action.Tab,FieldHud.SupportTab));
            fieldView("Support");
            Save(lens,target,"SupportOnStation");
            var onStationBalance=game.Own.Supplies;
            yield return Click(mouse,hud.ControlCenter(Action.AirView));
            Require(field.InAir && hud.Inset==0 && game.Own.Supplies==onStationBalance &&
                field.View.DisplayedAlpha(truck.Key,out _)==1 ?
                null : "Opening Support flight changed funds, retained the drawer or missed a paused contact");
            Require(field.View.DisplayedAlpha(wreck.Key,out _)==1 && !field.View.InSight.Contains(wreck.Key) &&
                !hud.HasContactMark(wreck.Key) ? null : "Wreck missing or selectable");
            Require(field.Infrared && field.View.Thermal ? null : "Reaper did not open in infrared");
            Save(lens,target,"AirWide");
            yield return CompactStation(lens,"AirWideCompact",Action.AirZoom,80,585,338);
            // Drag in empty space while paused. Both the frame and its mix
            // move, but the borrowed field pose and simulation stay still.
            var startPoint=lens.pixelRect.center+Vector2.left*(lens.pixelHeight*.18f);
            var before=rig.SoundFocus;
            var endPoint=startPoint+Vector2.right*(lens.pixelHeight*.13f);
            var feed=SteadyField(field);
            Point(mouse,startPoint,middle:true);
            yield return null;
            Point(mouse,hud.ControlCenter(Action.Menu),1,middle:true);
            yield return null;
            feed("Air drag over menu");
            Point(mouse,startPoint);
            yield return null;
            Point(mouse,startPoint,middle:true);
            yield return null;
            Point(mouse,endPoint,middle:true);
            yield return null;
            Point(mouse,endPoint);
            yield return null;
            Require(Vector2.Dot(before-rig.SoundFocus,rig.SoundRight)>6 && rig.SoundSpan==field.AirSpan &&
                game.Ticks==start ? null : "Air pan left the listener behind");
            yield return Click(mouse,hud.ControlCenter(Action.AirCenter));
            for (int i=0;i<32;i++) yield return null;
            Require((before-rig.SoundFocus).sqrMagnitude<.01f ? null : "Center missed the station");
            float initialSpan=field.AirSpan;
            Point(mouse,startPoint,rig.ReverseWheel ? -1 : 1);
            yield return null;
            Point(mouse,endPoint);
            for (int i=0;i<30;i++) yield return null;
            var shift=Vector2.Dot(before-rig.SoundFocus,rig.SoundRight);
            Require(field.AirSpan<initialSpan && (field.Prefs.Anchor.Enabled ? Mathf.Abs(shift)<.01f : shift>.1f) ?
                null : "Air zoom lost the wheel anchor");
            yield return PressKey(UnityEngine.InputSystem.Key.Home);
            for (int i=0;i<32;i++) yield return null;
            Require((before-rig.SoundFocus).sqrMagnitude<.01f && field.AirSpan==initialSpan && game.Ticks==start ?
                null : "Home did not restore the paused shot");
            yield return Click(mouse,hud.ControlCenter(Action.AirContact,truck.Key));
            Require(field.AirSelection==truck.Key ? null : "Contact click missed");
            yield return PressKey(UnityEngine.InputSystem.Key.I);
            Require(!field.View.Thermal ? null : "Reaper did not switch to optical");
            float cold=field.View.HullTintForCheck(wreck.Key);
            yield return PressKey(UnityEngine.InputSystem.Key.I);
            Require(field.View.Thermal && field.View.HullTintForCheck(wreck.Key)>cold ?
                null : "Infrared missed a recently destroyed vehicle");
            var post=lens.GetUniversalAdditionalCameraData();
            var overlay=hud.canvas.worldCamera;
            Require(post.cameraStack.Contains(overlay) && !overlay.GetUniversalAdditionalCameraData().renderPostProcessing &&
                (lens.cullingMask & overlay.cullingMask)==0 ? null : "Infrared also grades the HUD");
            feed=SteadyField(field);
            field.Act(Action.Menu);
            field.Act(Action.Options);
            field.Act(Action.SettingsPage,Array.FindIndex(field.Prefs.Pages,p=>p.rows.Contains(field.Prefs.Post)));
            int setting=Array.IndexOf(field.Prefs.Rows,field.Prefs.Post)*10;
            field.Act(Action.SetPreference,setting);
            Require(!field.Prefs.Post.Enabled && post.renderPostProcessing ? null : "Options disabled the feed profile");
            yield return null;
            feed("Air options");
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            yield return PressKey(UnityEngine.InputSystem.Key.Escape);
            feed("Return to air view");
            yield return ResizeSurvey(field,hud,mouse);
            feed("Return from resized air options");
            Save(lens,target,"AirInfrared");
            yield return CompactStation(lens,"AirInfraredCompact",Action.AirStrike,truck.Key,585,338);
            for (int i=0;i<10;i++) yield return Click(mouse,hud.ControlCenter(Action.AirZoom,80));
            for (int i=0;i<48 && field.AirZoomFraction<1;i++) yield return null;
            Require(field.AirZoomFraction==1 && lens.orthographicSize<6 && game.Ticks==start ?
                null : "Paused zoom missed close inspection or changed the clock");
            Require(rig.SoundSpan==2*lens.orthographicSize && rig.SoundSpan<rig.Span ? null : "Mix stayed wide at close zoom");
            Save(lens,target,"AirInfraredClose");
            yield return CompactStation(lens,"AirInfraredCloseCompact",Action.RecallAir,0,585,338);
            yield return Click(mouse,hud.ControlCenter(Action.Infrared));
            Require(!field.View.Thermal && Mathf.Approximately(field.View.HullTintForCheck(wreck.Key),cold) ?
                null : "Wreck retained the infrared material in optical view");
            Save(lens,target,"AirClose");
            yield return CompactStation(lens,"AirCloseCompact",Action.AirView,0,585,338);
            var at=truck.Position;
            truck.Previous=truck.Position=station+rig.North*18;
            yield return null;
            yield return PressKey(UnityEngine.InputSystem.Key.Enter);
            Require(field.AirSelection==truck.Key && !hud.HasPanelControl(Action.AirStrike,truck.Key) &&
                game.Own.Air.Strike==AirStrike.Ready ? null : "Enter accepted an off-screen contact");
            truck.Previous=truck.Position=station+Vector2.right*(Sortie.Radius+10);
            yield return null;
            Require(field.AirSelection<0 && field.View.DisplayedAlpha(truck.Key,out _)==0 ?
                null : "Lost contact lingered while paused");
            truck.Previous=truck.Position=game.Own.Air.Station+Vector2.left*(Sortie.Radius-1);
            yield return null;
            Require(field.AirSelection<0 && game.HasAirContact(truck.Key) &&
                !(field.PriorityMessage && field.Message!=null) ? null : "Returning truck kept a stale air selection or notice");
            for (int i=0;i<22;i++) field.Act(Action.AirZoom,125);
            for (int i=0;i<60 && field.AirMagnification>1;i++) yield return null;
            Require(field.AirMagnification==1 && rig.SoundSpan>=3*Sortie.Radius &&
                hud.HasContactMark(truck.Key) && (rig.SoundFocus-game.Own.Air.Station).sqrMagnitude<.01f ?
                null : "Full Reaper view missed a contact at the edge of the station");
            Save(lens,target,"AirStation");
            yield return Click(mouse,hud.ControlCenter(Action.AirCycle,1));
            Require(field.AirSelection==truck.Key && field.AirFollowing ? null :
                $"Vehicle cycle selected {field.AirSelection}, wanted {truck.Key}, following {field.AirFollowing}");
            for (int i=0;i<60 && field.AirMagnification<=9;i++) yield return null;
            Require(field.AirMagnification>9 ? null : $"Vehicle cycle left the lens at {field.AirMagnification}×");
            Require((rig.SoundFocus-truck.Position).sqrMagnitude<=1 ? null :
                $"Tracking centered on {rig.SoundFocus}, edge truck at {truck.Position}");
            truck.Previous=truck.Position=truck.Position+Vector2.right*10;
            yield return null;
            Require((rig.SoundFocus-truck.Position).sqrMagnitude<=.1f && game.Ticks==start ?
                null : "Tracking did not follow the truck while paused");
            Save(lens,target,"AirTrack");
            yield return PressKey(UnityEngine.InputSystem.Key.Tab);
            Require(field.AirSelection!=truck.Key && field.AirFollowing && game.HasAirContact(field.AirSelection) ?
                null : "Next contact failed to acquire infantry outside the picture");
            yield return PressKey(UnityEngine.InputSystem.Key.LeftShift,UnityEngine.InputSystem.Key.Tab);
            Require(field.AirSelection==truck.Key && field.AirFollowing ? null : "Previous contact failed to return to truck");
            yield return PressKey(UnityEngine.InputSystem.Key.F);
            Require(!field.AirFollowing && field.AirSelection==truck.Key ? null : "Untracking cleared the selection");
            yield return Click(mouse,hud.ControlCenter(Action.AirScope));
            Require((rig.SoundFocus-game.Own.Air.Station).sqrMagnitude<.1f &&
                !hud.HasPanelControl(Action.AirStrike,truck.Key) ? null : "Scope left an offscreen strike available");
            truck.Previous=truck.Position=at;
            yield return null;
            Require(field.View.DisplayedAlpha(truck.Key,out _)==1 ? null : "Paused contact did not return");
            var keys=UnityEngine.InputSystem.Keyboard.current;
            var scale=field.Prefs.HudScale;
            int previousScale=scale.Selected;
            Point(mouse,lens.pixelRect.center,middle:true);
            yield return null;
            scale.Choose(previousScale==0 ? scale.Labels.Length-1 : 0);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState(
                UnityEngine.InputSystem.Key.D,UnityEngine.InputSystem.Key.Escape));
            yield return null;
            fieldView("First frame after Escape from Air during HUD resize");
            Point(mouse,lens.pixelRect.center+Vector2.right*60,middle:true);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
            yield return null;
            fieldView("Held pan and drag after Air");
            Require(!rig.Grabbing && !rig.Steered && !field.OverHud ? null : "Air drag survived on exposed ground");
            Point(mouse,lens.pixelRect.center);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            scale.Choose(previousScale);
            yield return null;
            fieldView("Exit Air View");
            Require(!field.InAir && hud.OpenPanel==Action.Ground && hud.Inset==0 &&
                !field.View.AirFeed && !field.View.Thermal && game.Own.Air.Active &&
                lens.transform.position==position && lens.transform.rotation==rotation && lens.orthographicSize==size &&
                !rig.AirCenter.HasValue && rig.SoundFocus==rig.Focus && rig.SoundSpan==rig.Span ?
                null : "Reaper Drone did not return the field lens");
            Require(field.View.DisplayedAlpha(truck.Key,out _)==fieldAlpha ? null : "Air contact bled into the field");
            Require(!post.renderPostProcessing ? null : "Field post-processing preference lost");
            Save(lens,target,"AirReturn");
            field.Act(Action.SetPreference,setting+1);
            yield return TapWithKeys(hud.ControlCenter(Action.Pause),UnityEngine.InputSystem.Key.Y);
            Require(field.InAir && field.Paused ? null : "Entering Air replayed a field clock press");
            yield return PressKey(UnityEngine.InputSystem.Key.F1);
            Require(field.Menu==Panel.Guide ? null : "Reaper Drone guide unavailable");
            yield return PressKey(UnityEngine.InputSystem.Key.F1);
            Require(field.Infrared && field.View.Thermal ? null : "Reopening the Reaper kept the old optical view");
            game.StageCheck(1,Role.Hauler,station-rig.North*25);
            yield return Click(mouse,hud.ControlCenter(Action.AirContact,truck.Key));
            Require(game.StrikeError(game.Own,truck.Key,out bool warning)==null && warning &&
                hud.HasPanelControl(Action.AirStrike,truck.Key) ? null : "Friendly proximity blocked the strike control");
            Save(lens,target,"AirDangerClose");
            yield return CompactStation(lens,"AirDangerCloseCompact",Action.AirStrike,truck.Key,585,338);
            yield return PressKey(UnityEngine.InputSystem.Key.Enter);
            Require(game.Own.Air.Strike==AirStrike.Inbound ? null : "Strike key did not confirm");
            // Record the active mix as well as the paused control tour.
            // With -clip the same pass also records a continuous film.
            int impact=game.Own.Air.Impact;
            bool inbound=false,burst=false,settled=false;
            void Observe()
            {
                if (!inbound && game.Ticks>=impact-8) { Save(lens,target,"AirInbound"); inbound=true; }
                if (!burst && game.Ticks>=impact) { Save(lens,target,"AirImpact"); burst=true; }
                if (!settled && game.Ticks>=impact+16)
                {
                    Save(lens,target,"AirAftermath");
                    field.Act(Action.Infrared);
                    settled=true;
                }
            }
            field.Act(Action.Speed,1);
            field.Act(Action.Pause);
            yield return Recording("AirView",150,Flag("-clip") ? 1 : 0,lens,target,Observe);
            Require(settled && !field.View.Thermal && game.Own.Air.Strike==AirStrike.Complete ?
                null : "Missing air impact or recovery");
            Require(truck.Health==Condition.Dead ? null : "Truck survived a direct Hellfire hit");
            yield return Click(mouse,hud.ControlCenter(Action.RecallAir));
            Require(!field.InAir && !game.Own.Air.Active && !field.View.Thermal && game.Own.Air.UntilReady(game.Ticks)>0 ?
                null : "Recall left the feed open or skipped refit");
            Save(lens,target,"ReaperRefit");
        }

        // Four of our tanks driving in column past the middle of a mid-zoom
        // view, as a player hears them: Convoy.wav and three stills.
        static IEnumerator CompactSupport(FieldHud hud,Camera lens,RenderTexture target,Action action,string name,string reach=null)
        {
            var small=CaptureBuffer(844,390);
            CaptureTarget(lens,small);
            for (int i=0;i<5;i++) yield return null;
            var hit=hud.Hit(hud.ControlCenter(action),out bool label);
            Require(!label && hit.Item1==action ? null : "Covered support control: "+name);
            Save(lens,small,name);
            if (reach!=null)
                Require(hud.ShowsReach(reach,ReachSurface.Map) && hud.ShowsReach(reach,ReachSurface.Field) ?
                    null : $"{name} missing {reach} on the minimap or field");
            CaptureTarget(lens,target);
            small.Release();
            Destroy(small);
            for (int i=0;i<4;i++) yield return null;
        }

        static IEnumerator Departure(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var truck=game.Inbound;
            string map=game.Map.Layout.Id.ToString();
            for (int i=0;i<1400 && (truck.State!=Freight.Homebound || !truck.OnMap);i++) game.Tick();
            Require(truck.State==Freight.Homebound && truck.OnMap ? null : "No departure");
            for (int i=0;i<220 && game.Map.Size.Inside(truck.Position,6);++i) game.Tick();
            field.Rig.Center(truck.Position,true);
            for (int i=0;i<5;i++) yield return null;
            Save(lens,target,map+"Departure");
            for (int i=0;i<220 && truck.OnMap;i++) game.Tick();
            for (int i=0;i<12;i++) yield return null;
            Require(truck.Visible && !truck.OnMap && truck.Speed>0 ? null : "Vehicle vanished at the edge");
            Save(lens,target,map+"Beyond");
        }

        static IEnumerator Detour(FieldGame field,Camera lens,RenderTexture target)
        {
            yield return CleanView(field);
            var game=field.Game;
            var rig=field.Rig;
            var axis=rig.Right;
            var reach=axis*25;
            var center=game.DetourSite(axis);
            var truck=game.StageCheck(1,Role.Hauler,center).Leader;
            var driver=game.StageCheck(1,Role.Hauler,center-reach).Leader;
            truck.Facing=driver.Facing=axis;
            var goal=center+reach;
            var focus=center-reach*.5f;
            rig.Frame(focus,23);
            for (int i=0;i<6;i++) yield return null;
            Require(driver.Accept(game.Map,goal,1) ? null : "Detour order refused");

            const int frames=30*18;
            int frame=0;
            float offset=0;
            void Observe()
            {
                if (++frame==30)
                {
                    Require(truck.Mobile && truck.Position==center && driver.Velocity.sqrMagnitude>0
                        ? null : "Detour needs a stationary truck and a moving follower");
                    truck.Wound(false,game.Ticks);
                }
                var delta=driver.Position-center;
                // Tighten on the pass, keeping both trucks in frame on approach and exit.
                focus=Vector2.Lerp(focus,(center+field.View.FilmPosition(driver))*.5f,.16f);
                rig.Frame(focus,15+Mathf.Abs(Vector2.Dot(focus-center,axis))*.64f);
                if (frame<30) return;
                Require(!Routes.Overlap(Role.Hauler,driver.Position,driver.Facing,Role.Hauler,truck.Position,truck.Facing)
                    ? null : $"Detour clipped the wreck at frame {frame}, {driver.Position}");
                if (Mathf.Abs(Vector2.Dot(delta,axis))<1)
                    offset=Mathf.Max(offset,Mathf.Abs(Vector2.Dot(delta,rig.North)));
            }
            yield return Recording("Detour",frames,1,lens,target,Observe);
            Debug.Log($"Detour: {frame} frames at 30 fps, offset {offset:F2} m, finish {driver.Position}, goal {goal}");
            Require(offset>=2.98f && !driver.Walking && (driver.Position-goal).sqrMagnitude<.25f &&
                truck.Position==center && !truck.Mobile ? null : "Hauler did not clear the wreck and arrive");
        }

        static IEnumerator Convoy(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var axis=field.Rig.Right;
            var center=game.OpenField(axis);
            var column=new Section[4];
            for (int i=0;i<4;i++) column[i]=game.StageCheck(1,Role.Tank,center-axis*(48+i*11));
            // Orders go to units the command post has heard from.
            for (int i=0;i<60;i++) game.Tick();
            for (int i=0;i<4;i++)
            {
                if (!game.Map.Routes.Nearest(center+axis*(62-i*11),Travel.Wheel,out var goal,12)) goal=center+axis*(62-i*11);
                Require(game.Move(game.Groups[column[i].Id],goal) ? null : $"convoy order to {goal} refused");
            }
            field.Rig.Center(center,true);
            int notches=Mathf.RoundToInt(Mathf.Log(52/field.Rig.Span)/Mathf.Log(1.16f));
            var middle=lens.pixelRect.center;
            if (notches!=0) field.Rig.Steer(1/60f,new CameraInput{ Wheel=-notches, Pointer=middle });
            var start=column[0].Position;
            yield return Recording("Convoy",30*24,240,lens,target);
            Require(Vector2.Distance(column[0].Position,start)>30 ? null : $"the convoy did not drive past {center}");
        }

        static IEnumerator CleanView(FieldGame field)
        {
            if (field.Minimal) yield break;
            var keys=UnityEngine.InputSystem.Keyboard.current ??
                UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.F2));
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            Require(field.Minimal ? null : "Failed to hide the HUD");
        }

        // -check-docks [-capture-detail] [-dock-cases Base,Post,...].
        // Each run starts a fresh match. The frame number in the trace is
        // the corresponding 20 fps video frame, at twice game speed.
        static IEnumerator DockReview(FieldGame field,Camera lens,RenderTexture target)
        {
            const string cases="Base,Rotated,Depot,Partial,Parked,Late,Closed,Post,Relay,Assigned,Pickup,Pause,Busy,Pair,Nearby,Flat,Short,Long";
            var selected=(Value("-dock-cases") ?? cases).Split(',');
            Require(selected.All(cases.Split(',').Contains) ? null : "Unknown dock case");
            int pace=Time.captureFramerate;
            Time.captureFramerate=20;
            foreach (var name in selected)
            {
                field.Restart(new MatchRules(BattleMode.Conquest));
                field.Act(Action.Pause);
                yield return null;
                yield return CleanView(field);
                yield return DockTrip(field,lens,target,name);
            }
            Time.captureFramerate=pace;
        }

        static IEnumerator DockTrip(FieldGame field,Camera lens,RenderTexture target,string name)
        {
            var game=field.Game;
            var f=game.Company;
            var roads=game.Map.Routes;
            var yard=f.Sites[0];
            yard.Ammo=name=="Partial" ? 45 : 720;
            bool drive=name is "Flat" or "Short" or "Long";
            bool ordered=name is "Assigned" or "Pickup" or "Pause" or "Busy" or "Pair" or "Nearby";
            Site Build(Works type,Vector2 offset,float yaw=0)
            {
                var at=game.FindSite(f,type,f.Yard+offset,yaw,4);
                Require(at.HasValue ? null : name+" has no plot for "+type);
                var job=new Assignment { Type=type,Side=f.Side,Start=at.Value,End=at.Value,Yaw=yaw };
                game.Map.ClearGrowth(job,game.Ticks);
                game.Complete(job);
                return f.Sites.Last();
            }

            Site site=null,baseSite=null;
            SupplyRun run=null;
            Section truck=null,other=null,parked=null;
            Vector2 goal,preferred;
            if (drive)
            {
                var leg=Vector2.right*16;
                var center=game.OpenField(Vector2.right,q=>roads.Cruise(q-leg,q+leg));
                goal=center+leg;
                preferred=center;
                var cut=Vector2.up*(name=="Short" ? 4 : 40);
                if (name!="Flat") game.Map.Excavate(center-cut,center+cut);
                truck=game.StageCheck(1,Role.Hauler,center-leg);
                Require(game.Move(game.Groups[truck.Id],goal) ? null : name+" refused move");
            }
            else
            {
                if (name is "Post" or "Relay")
                {
                    baseSite=game.Prebuild(Works.ForwardBase);
                    run=baseSite.Run;
                    site=Build(Works.Outpost,new Vector2(50,8));
                    game.SetPriority(site,name=="Post" ? Urgency.Normal : Urgency.Paused);
                }
                else
                {
                    var type=ordered ? Works.Outpost : name=="Depot" ? Works.Depot : Works.ForwardBase;
                    site=Build(type,new Vector2(50,8),name=="Rotated" ? 45 : 0);
                    run=site.Run;
                }
                goal=site.Position;
                Require(game.DropPoint(site,out preferred) ? null : name+" has no free bay");
                if (name is "Parked" or "Busy")
                {
                    parked=game.StageCheck(1,Role.Hauler,preferred,"Parked");
                    parked.Reserve=parked.Capacity;
                }
                if (ordered)
                {
                    Section Assign(Vector2 origin,string call)
                    {
                        Require(roads.Nearest(origin,Travel.Wheel,out var start) ? null : "No starting space");
                        var team=game.StageCheck(1,Role.Hauler,start,call);
                        team.Reserve=name=="Pickup" ? 0 : team.Capacity;
                        Require(game.AssignSupply(game.Groups[team.Id],yard,site));
                        return team;
                    }
                    var start=name=="Nearby" ? goal+Vector2.up*16 :
                        f.Yard+(name=="Pickup" ? new Vector2(28,-15) : new Vector2(16,10));
                    truck=Assign(start,"First");
                    if (name=="Pair") other=Assign(f.Yard+new Vector2(16,-6),"Second");
                }
            }

            var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../Footage"));
            Directory.CreateDirectory(folder);
            using var log=new StreamWriter(Path.Combine(folder,"Dock"+name+".tsv"));
            using var film=DetailFilm.Open(lens,target,"Dock"+name);
            log.WriteLine("frame\ttick\ttruck\tx\ty\tstate\tcargo\tstock\tbayX\tbayY\tgoalX\tgoalY\tpreferredX\tpreferredY\ttrench\tdistance\tparkX\tparkY\tsource\tdelivered\tbaseStock\tdestination\thomeX\thomeY\tchanged\tfaceX\tfaceY\tbacking");
            bool changed=false;
            Vector2 Position() => truck?.Position ?? run.Position;
            // Count actual changes of travel direction, including brief corrections.
            var motion=new (Vector2 at,int direction,int changes)[2];
            void Sample(int frame,Section team)
            {
                var line=team?.Supply;
                var pos=team?.Position ?? run.Position;
                var bay=team!=null ? line?.Bay : run.Bay;
                var state=team==null ? run.State.ToString() : line?.Status ?? (ordered ? "Detached" : "Move");
                var cargo=team?.Reserve ?? run.Cargo;
                var face=team?.Leader.Facing ?? run.Facing;
                bool backing=team?.Leader.Backing ?? run.Backing;
                if (name is "Pair" or "Nearby")
                {
                    int i=team==truck ? 0 : 1;
                    var last=motion[i];
                    float travel=Vector2.Dot(pos-last.at,face);
                    int direction=frame==0 || Mathf.Abs(travel)<.002f ? last.direction : Math.Sign(travel);
                    int changes=last.changes+(last.direction*direction<0 ? 1 : 0);
                    if (changes>(name=="Pair" ? 1 : 3))
                        throw new InvalidOperationException($"{name} {team.Call} needed {changes} direction changes at tick {game.Ticks}");
                    motion[i]=(pos,direction,changes);
                }
                var stock=site?.Ammo ?? 0;
                var distance=Vector2.Distance(pos,goal);
                log.WriteLine(FormattableString.Invariant($"{frame}\t{game.Ticks}\t{team?.Call ?? "Auto"}\t{pos.x:F3}\t{pos.y:F3}\t{state}\t{cargo}\t{stock}\t{bay?.x:F3}\t{bay?.y:F3}\t{goal.x:F3}\t{goal.y:F3}\t{preferred.x:F3}\t{preferred.y:F3}\t{roads.InTrench(pos)}\t{distance:F3}\t{parked?.Position.x:F3}\t{parked?.Position.y:F3}\t{run?.Source?.Name ?? yard.Name}\t{line?.Delivered ?? run?.Deliveries ?? 0}\t{baseSite?.Ammo}\t{run?.Destination?.Name ?? line?.Destination?.Name}\t{run?.Home.x:F3}\t{run?.Home.y:F3}\t{changed}\t{face.x:F4}\t{face.y:F4}\t{backing}"));
            }
            field.Act(Action.Speed,2);
            field.Act(Action.Pause);
            int finish=1200,frame=0;
            bool arrived=false;
            Vector2? preferredBase=null;
            for (;frame<=finish;frame++)
            {
                var at=Position();
                if (!changed && name is ("Late" or "Closed") && run.Bay is Vector2 chosen && (at-chosen).magnitude<27)
                {
                    if (name=="Late") parked=game.StageCheck(1,Role.Hauler,chosen,"Parked");
                    else roads.Block(chosen,3,Travel.Wheel);
                    if (parked!=null) parked.Reserve=parked.Capacity;
                    changed=true;
                }
                if (name=="Relay" && run.Deliveries==0 && run.Bay.HasValue) preferredBase=run.Bay;
                // Two ticks elapse per frame. By the first Loading sample the
                // dispatcher may already have committed the next load.
                if (name=="Relay" && !changed && preferredBase.HasValue && run.Deliveries>0 &&
                    run.State==Freight.Homebound && (at-run.Home).sqrMagnitude<1)
                {
                    roads.Block(preferredBase.Value,3,Travel.Wheel);
                    game.SetPriority(site,Urgency.Normal);
                    changed=true;
                }
                // Stopping a route is a detach; sending it again resumes the trip.
                if (name=="Pause")
                {
                    if (frame==40) game.CancelSupply(game.Groups[truck.Id]);
                    if (frame>=40 && frame<110)
                        Require(truck.Supply==null && truck.Reserve==truck.Capacity && site.Ammo==0
                            ? null : $"Detached truck kept a route or transferred cargo at frame {frame}");
                    if (frame==110) Require(game.AssignSupply(game.Groups[truck.Id],yard,site));
                }
                Sample(frame,truck);
                if (other!=null)
                {
                    Sample(frame,other);
                    // A successful stock transfer can hide a collision halfway through the turn.
                    float Yaw(Section s) => Mathf.Atan2(s.Leader.Facing.x,s.Leader.Facing.y)*Mathf.Rad2Deg;
                    if (Footprint.Overlap(at,Yaw(truck),2.6f,8.4f,other.Position,Yaw(other),2.6f,8.4f,.05f))
                        throw new InvalidOperationException($"Trucks overlapped while docking at tick {game.Ticks}");
                }
                var shown=truck!=null ? field.View.FilmPosition(truck.Leader) : field.View.FilmPosition(run);
                if (other!=null) field.Rig.Frame(Vector2.MoveTowards((shown+field.View.FilmPosition(other.Leader))*.5f,goal,2.5f),22);
                else field.Rig.Frame(Vector2.MoveTowards(shown,goal,Mathf.Min(6,Vector2.Distance(shown,goal)*.5f)),14);
                film?.Write();
                if (frame%100==0) log.Flush();
                if (!arrived)
                {
                    arrived=drive ? (at-goal).magnitude<1 :
                        ordered ? truck.Supply?.Delivered>0 && (other==null || other.Supply?.Delivered>0) :
                        site.Ammo>0 && run.AtHome;
                    if (arrived) finish=Mathf.Min(finish,frame+(ordered ? 60 : 20));
                }
                yield return null;
            }
            Require(arrived ? null : $"Dock {name} did not complete at {Position()}, stock {site?.Ammo}, state {run?.State}, {truck?.Supply?.Status}");
            if (name is "Pair" or "Nearby")
                for (int i=0;i<(other==null ? 1 : 2);i++)
                    if (motion[i].direction!=-1 || (i==0 ? truck : other).Supply.Delivered==0)
                        throw new InvalidOperationException($"{name} truck {i+1} did not reverse in and unload");
            if (name=="Relay" && (!changed || run.Deliveries!=2 || baseSite.Ammo<=0 || site.Ammo<=0 || run.State!=Freight.Loading))
                throw new InvalidOperationException($"Relay missed a delivery or return after the bay closed at tick {game.Ticks}");
            Debug.Log($"DOCK {name} frames={frame} ticks={game.Ticks} stock={site?.Ammo} state={run?.State} changed={changed}");
        }

        // Two simultaneous move orders, one fixed shot. -capture-detail writes Footage/Mixed.mjpeg.
        static IEnumerator Mixed(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var road=Vector2.right*12;
            var walk=Vector2.up*8;
            var center=game.OpenField(Vector2.right,p=>game.Map.Routes.OpenSegment(p-road,p+road,Travel.Wheel) &&
                game.Map.Routes.OpenSegment(p-walk,p+walk,Travel.Foot));
            var truck=game.StageCheck(1,Role.Hauler,center-road,"Freight");
            var squad=game.StageCheck(1,Role.Line,center-walk,"Brook");
            var driver=truck.Leader;
            field.Rig.Inspect(center,false);
            yield return CleanView(field);
            for (int i=0;i<60;i++) yield return null;
            // Leave room for the full truck at both ends of the crossing.
            field.Rig.Steer(1/60f,new CameraInput { Wheel=-1, Pointer=new Vector2(target.width,target.height)*.5f });
            Require(field.Minimal && driver.Position.x<center.x-10 && squad.People.All(p=>p.Position.y<center.y-3)
                ? null : "mixed: bad framing or starting positions");
            Require(game.Move(game.Groups[truck.Id],center+road) && game.Move(game.Groups[squad.Id],center+walk)
                ? null : "mixed: move refused");

            bool OnCamera(Section team,int index)
            {
                var body=GameObject.Find($"{team.Call} {index+1}");
                return body && Drawn(body.transform,lens);
            }
            using var film=DetailFilm.Open(lens,target,"Mixed");
            int tick=game.Ticks, together=0;
            bool drove=false, crossed=false, visible=false;
            float clearance=float.MaxValue;
            for (int frame=0;frame<60*12;frame++)
            {
                yield return null;
                if (film!=null) yield return film.Record();
                if (game.Ticks==tick) continue;
                Require(game.Ticks==tick+1 ? null : "mixed: skipped a movement tick");
                tick=game.Ticks;
                drove|=driver.Previous.x<center.x && driver.Position.x>=center.x && Mathf.Abs(driver.Position.y-center.y)<2;
                bool moving=false;
                for (int i=0;i<squad.People.Length;i++)
                {
                    var p=squad.People[i];
                    crossed|=p.Previous.y<center.y && p.Position.y>=center.y && Mathf.Abs(p.Position.x-center.x)<4;
                    var d=p.Position-driver.Position;
                    // Use the hauler's full runtime length at the end-of-tick pose, not the pre-move snapshot.
                    float along=Mathf.Abs(Vector2.Dot(d,driver.Facing));
                    float side=Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(driver.Facing)));
                    clearance=Mathf.Min(clearance,Mathf.Max(along-driver.Driver.HalfLength,side-1.45f));
                    if (d.sqrMagnitude>49 || driver.Position.x-driver.Previous.x<.5f*Skirmish.Step ||
                        p.Position.y-p.Previous.y<.5f*Skirmish.Step) continue;
                    moving=true;
                    if (!visible) visible=OnCamera(truck,0) && OnCamera(squad,i);
                }
                if (moving) ++together;
            }
            int through=squad.People.Count(p=>p.Position.y>center.y+2);
            Debug.Log($"MIXED {center}: {together} ticks moving together, min hull clearance {clearance:F3} m, truck {driver.Position}, {through}/{squad.People.Length} across");
            Require(drove && crossed && together>=10 && visible ? null : "mixed: no visible simultaneous crossing");
            Require(clearance>=0 ? null : $"mixed: walker entered truck by {-clearance:F3} m");
            Require(driver.Position.x>center.x+8 && through==squad.People.Length ? null : "mixed: traffic did not clear");
        }

        static System.Collections.Generic.List<Vector2> BaseTrench(Skirmish game)
        {
            var home=game.Map.Layout.home;
            for (int i=0;i<400;i++)
            {
                float angle=i*2.39996f, reach=16+i*.2f;
                var p=home+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                var l=new System.Collections.Generic.List<Vector2>{ p, p+new Vector2(12,2) };
                if (game.CheckPath(Works.Trench,l)==null) return l;
            }
            throw new InvalidOperationException("No ground for a trench at the base");
        }

        // Three vehicles passing a new trench in the opening view.
        static IEnumerator Depot(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var home=game.Map.Layout.home;
            var line=BaseTrench(game);
            Require(game.Commission(Works.Trench,line[0],line,0,null,false));
            var trench=game.WorksInProgress[^1];
            var trucks=new[]{ game.StageCheck(1,Role.Hauler,home+new Vector2(14,-10)), game.StageCheck(1,Role.Ambulance,home+new Vector2(-12,8)),
                game.StageCheck(1,Role.Hauler,home+new Vector2(10,12)) };
            for (int i=0;i<20*120 && trench.Dug==0;i++) game.Tick();
            Require(trench.Dug>0 ? null : "Direct trench order did not start");
            var stops=new[]{ home+new Vector2(24,-12), home+new Vector2(-18,14), home+new Vector2(14,20), home+new Vector2(-12,-18) };
            int leg=0, nextLeg=game.Ticks;
            void Shuttle()
            {
                if (game.Ticks<nextLeg) return;
                for (int i=0;i<trucks.Length;i++) game.Move(game.Groups[trucks[i].Id],stops[(leg+i)%stops.Length]);
                ++leg;
                nextLeg=game.Ticks+160;
            }
            field.Rig.Frame(Vector2.Lerp(home,line[0],.5f));
            yield return Recording("Depot",30*24,240,lens,target,Shuttle);
        }

        // Film a player order from West Wells to Salt Market without a forward observer.
        static IEnumerator Mortar(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var axis=field.Rig.Right;
            var towns=Town.District(game.Map.Layout);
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
            for (int i=0;i<Skirmish.LayTicks+40;i++) game.Tick();
            Require(crew.LaidAt>=0 && game.Ticks>=crew.LaidAt ? null : "the mortar was not laid");
            // Leave a short traverse so the camera catches the first launch.
            crew.Lay=(toward+Vector2.Perpendicular(toward)*.2f).normalized;
            field.Act(Action.Group,crew.Id);
            field.Rig.Center(tube,true);
            for (int i=0;i<4;i++) yield return null;
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            var aimView=SteadyField(field);
            yield return Click(mouse,hud.ControlCenter(Action.AimMission));
            yield return Escape();
            aimView("Cancel fire mission");
            Require(field.Mode==Tool.Select && field.First==game.Groups[crew.Id] ? null : "Cancelling aim lost the mortar");
            yield return Click(mouse,hud.ControlCenter(Action.AimMission));
            Require(field.Mode==Tool.AimMission ? null : "Missing mission control");
            int issued=group.Issued;
            yield return Click(mouse,lens.WorldToScreenPoint(tube.World(game.Map.Elevation(tube))));
            Require(field.Mode==Tool.AimMission && group.Issued==issued ? null : "Invalid target consumed the order");
            field.Rig.Center(point,true);
            Point(mouse,lens.WorldToScreenPoint(point.World(game.Map.Elevation(point))));
            for (int i=0;i<4;i++) yield return null;
            Save(lens,target,"MissionPreview");
            yield return Click(mouse,lens.WorldToScreenPoint(point.World(game.Map.Elevation(point))));
            Require(field.Mode==Tool.Select && group.Task=="Fire mission" ? null : "Mission refused");
            field.Rig.Center(crew.Baseplate,true);
            field.Rig.Inspect(crew.Baseplate,false);
            bool Ready() => crew.Mission!=null && crew.Mission.Spotting<0 && crew.NextMortar-game.Ticks<=24 &&
                Vector2.Angle(crew.Lay,crew.Mission.Target+crew.Mission.Offset-crew.Baseplate)<=3;
            for (int i=0;i<1500 && !Ready();i++) yield return null;
            Require(Ready() ? null : "the fire mission never reached the tube");
            Require(crew.Mission.Ordered ? null : "Manual order did not take priority");
            int order=group.Issued;
            var requested=crew.Mission.Target;
            Debug.Log($"MORTAR West Wells to Salt Market: {Vector2.Distance(tube,requested):F1} m");
            Save(lens,target,"MortarStatus");
            Require(hud.ShowsReach($"{Skirmish.MortarMinimum:0}–{Skirmish.MortarMaximum:0} m",ReachSurface.Card) ?
                null : "Mortar status card lost its range during the mission");
            yield return CompactSupport(hud,lens,target,Action.AimMission,"MortarCompact");
            bool listener=Flag("-check-listener");
            int start=game.Ticks;
            bool Ours(Shell round) => round.Side==crew.Side && round.Tick>start && round.Flight>0;
            yield return Recording("MortarLaunch",150,listener?0:1,lens,target);
            Require(game.Shells.Any(r=>Ours(r) && r.Adjusting) ? null : "the adjusting round did not launch on camera");
            // Close enough to see a burst and the people around it, wide
            // enough to keep the whole sheaf of rounds in frame.
            field.Rig.Center(point);
            field.Rig.Inspect(point,false);
            for (int i=0;i<45;i++) yield return null;
            var middle=lens.pixelRect.center;
            field.Rig.Steer(1/60f,new CameraInput{ Wheel=-2, Pointer=middle });
            for (int i=0;i<30;i++) yield return null;
            Debug.Log($"MORTAR impact view span {field.Rig.Span:F0} m");
            bool Due() => game.Shells.Any(r=>Ours(r) && !r.Adjusting && r.Explosion-game.Ticks is >0 and <=30);
            for (int i=0;i<4000 && !Due();i++) yield return null;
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
            if (!listener) yield return Recording("MortarImpact",540,1,lens,target,Count);
            else
            {
                // Exercise the live listener, not just the timing equations.
                // Move out of frame during the cue and return from the other side.
                var rig=field.Rig;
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
                        bool blast=name.StartsWith("MortarBlast",StringComparison.Ordinal);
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
                yield return Recording("Listener",540,30,lens,target,Listen);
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
                    yield return BatteryOrders(field,hud,lens,target,stats);
        }

        static IEnumerator BatteryOrders(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,Profile stats)
        {
            var role=stats.Family;
            var faction=Profile.BatteryFaction(role);
            field.Restart(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:faction));
            if (!field.Paused) field.Act(Action.Pause);
            yield return null;
            var game=field.Game;
            var force=game.Company;
            force.Supplies=stats.Cost;
            force.Personnel=stats.Personnel;
            var mouse=UnityEngine.InputSystem.Mouse.current;
            yield return Click(mouse,hud.ControlCenter(Action.Tab,3));
            foreach (var other in Profile.Batteries)
                Require(hud.HasPanelControl(Action.Buy,other.OrderId)==(Profile.BatteryFaction(other.Family)==faction) ?
                    null : faction+" wrong roster for "+other.Name);
            if (role==Role.Badger)
            {
                Point(mouse,hud.ControlCenter(Action.Buy,(int)role));
                yield return null;
                yield return null;
            }
            Save(lens,target,role+"Order");
            foreach (var (number,expected) in new[]{(3,force.LightTransport),(4,Role.Mole),(role==Role.Katyusha ? 6 : 5,role)})
            {
                yield return PressKey(UnityEngine.InputSystem.Key.Digit1+(number-1));
                Require(force.Queue.Count==1 && force.Queue[0].Role==expected ?
                    null : $"{faction} Vehicles {number} did not order {expected}");
                field.Act(Action.CancelProduction,force.Queue[0].Ticket);
            }
            yield return Click(mouse,hud.ControlCenter(Action.Buy,(int)role));
            Require(force.Queue.Count==1 && force.Queue[0].Role==role && force.Supplies==0 && force.Personnel==0 ?
                null : role+" was not purchased at its advertised price");
            field.Act(Action.CancelProduction,force.Queue[0].Ticket);
            Require(force.Queue.Count==0 && force.Supplies==stats.Cost && force.Personnel==stats.Personnel ?
                null : role+" refund");
            if (hud.Keys) yield return Escape();

            var mark=game.Towns[2].Center;
            var road=Vector2.MoveTowards(mark,force.Yard,320);
            Require(game.Map.Routes.Nearest(road,Travel.Wheel,out var open,24) ? null : "No battery position");
            var team=game.StageCheck(1,role,open,stats.Name);
            team.Leader.Facing=(open-mark).normalized;
            for (int i=0;i<8;i++) game.Tick();
            field.Act(Action.Group,team.Id);
            field.Rig.Frame(open,18);
            for (int i=0;i<5;i++) yield return null;
            yield return Click(mouse,hud.ControlCenter(Action.AimMission));
            Require(field.Mode==Tool.AimMission ? null : role+" missing pick target");
            field.Rig.Frame(mark,88);
            var point=lens.WorldToScreenPoint(mark.World(game.Map.Elevation(mark)));
            Point(mouse,point);
            for (int i=0;i<3;i++) yield return null;
            Save(lens,target,role+"Target");
            yield return Click(mouse,point,shift:stats.CanScreen);
            Require(field.Mode==Tool.Select ? null : role+" refused the target");
            for (int i=0;i<600 && team.Leader.Ammo==stats.PersonalStores;i++) game.Tick();
            Require(team.Mission!=null && team.Mission.Ordered && team.Mission.Smoke==stats.CanScreen &&
                team.Leader.Ammo==stats.PersonalStores-1 ? null : role+" did not fire the chosen payload");
            var (focus,span)=FrameBattery(field,team,open);
            for (int i=0;i<5;i++) yield return null;
            Require(hud.SelectedSupply(game.Groups[team.Id])==(team.Leader.Ammo,stats.PersonalStores) ?
                null : role+" supply card missed the first shot");
            Save(lens,target,role+"Firing");
            Require(!hud.HasPanelControl(Action.ForceTarget,0) ? null : role+" offered direct fire");
            yield return PressKey(UnityEngine.InputSystem.Key.Slash);
            Require(team.HoldFire ? null : role+" ignored hold fire");
            yield return CompactSupport(hud,lens,target,Action.AimMission,role+"Compact");
            yield return Click(mouse,hud.ControlCenter(Action.FireAtWill));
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
                    if (!half && team.Leader.Ammo==stats.PersonalStores/2)
                    {
                        half=true;
                        Save(lens,target,"KatyushaRipple");
                    }
                    if (empty<0 && team.Leader.Ammo==0) empty=game.Ticks;
                    if (empty<0) return;
                    if (!overTown && game.Ticks>=empty+Production.TicksPerSecond)
                    {
                        overTown=true;
                        field.Rig.Frame(mark,54);
                    }
                    if (!impacts && game.Ticks>=empty+2*Production.TicksPerSecond)
                    {
                        impacts=true;
                        Save(lens,target,"KatyushaImpacts");
                    }
                }
                field.Act(Action.Pause);
                yield return Recording("KatyushaView",17*30,0,lens,target,Observe);
                field.Act(Action.Pause);
                Require(half && impacts ? null : "Katyusha stopped before completing both sweeps");
                field.Rig.Frame(focus,span);
            }
            for (int i=0;i<500 && team.Mission!=null;i++) game.Tick();
            Require(team.Leader.Ammo==stats.PersonalStores-stats.MissionRounds ? null : role+" salvo size");
            if (Profile.RocketBattery(role))
            {
                for (int i=0;i<4;i++) yield return null;
                Require(hud.SelectedSupply(game.Groups[team.Id])==(0,stats.PersonalStores) ?
                    null : "Empty rocket rack showed rounds on the supply card");
                Save(lens,target,role+"Empty");
            }
            if (stats.CanScreen)
            {
                Require(team.LaidAt<0 && team.PackUntil==game.Ticks+stats.PackTicks && game.MissionPoint(game.Groups[team.Id]).HasValue ?
                    null : "Badger did not start packing with smoke still in flight");
                for (int i=0;i<stats.PackTicks/2;i++) game.Tick();
                yield return null;
                yield return posed;
                Save(lens,target,"BadgerPacking");
                for (int i=0;i<500 && game.Map.Smoke.Count<stats.MissionRounds;i++) game.Tick();
                Require(game.Map.Smoke.Count>=stats.MissionRounds ? null : "No smoke over the crossing");
                field.Rig.Frame(mark,42);
                for (int i=0;i<48;i++) { game.Tick(); yield return null; }
                Save(lens,target,"MarketScreen");
            }
            if (Flag("-clip"))
            {
                // The longer salvos are still firing when their first rounds hit.
                // Keep a second angle on those vehicles for the full ripple.
                if (role is Role.Sokol or Role.Katyusha)
                    yield return BatteryFilm(field,lens,target,stats,open,mark,true);
                yield return BatteryFilm(field,lens,target,stats,open,mark,false);
            }
        }

        static (Vector2 focus,float span) FrameBattery(FieldGame field,Section team,Vector2 open)
        {
            // Look across the bore. Leave room in front for the round and behind for the backblast.
            var rig=field.Rig;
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
        static IEnumerator BatteryFilm(FieldGame field,Camera lens,RenderTexture target,Profile stats,Vector2 open,Vector2 mark,bool launchOnly)
        {
            var role=stats.Family;
            field.Restart(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Profile.BatteryFaction(role)));
            if (!field.Paused) field.Act(Action.Pause);
            yield return null;
            var game=field.Game;
            var team=game.StageCheck(1,role,open,stats.Name);
            team.Leader.Facing=(open-mark).normalized;
            for (int i=0;i<8;i++) game.Tick();
            Require(game.FireMission(game.Groups[team.Id],mark));
            const int second=Production.TicksPerSecond;
            for (int i=0;i<600 && (team.LaidAt<0 || game.Ticks<team.LaidAt-second/2);i++) game.Tick();
            Require(team.Mission is { Ordered:true,Smoke:false } && team.LaidAt>game.Ticks && field.MatchSpeed==1 ?
                null : role+" not ready to film");
            yield return CleanView(field);
            var rig=field.Rig;
            var (focus,span)=FrameBattery(field,team,open);
            for (int i=0;i<4;i++) yield return null;

            var frame=new Rect(.03f,.05f,.94f,.9f);
            bool Framed(Vector3 position)
            {
                var p=lens.WorldToViewportPoint(position);
                return p.z>0 && frame.Contains(p);
            }
            int previous=game.Ticks,launched=0,landed=0,seen=0;
            string take=role+(launchOnly ? "Launch" : "View");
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
                Save(lens,target,$"{take}{frames++:000}",true,quality:85);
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
                    rig.Frame(mark+across*(Skirmish.RocketPattern(role).x*.26f*sweep),34);
                }
                else rig.Frame(mark,Mathf.SmoothStep(34,28,(t+2)/10));
            }
            int seconds=launchOnly ? 11 : role switch { Role.Badger=>22, Role.Branik=>13, _=>18 };
            field.Act(Action.Pause);
            yield return Recording(take,seconds*30,0,lens,target,Observe,afterPose:true);
            field.Act(Action.Pause);
            yield return PressKey(UnityEngine.InputSystem.Key.F2);
            Debug.Log($"BATTERY {take}: {launched} launches, cut frame {cut}, {seen}/{landed} impacts in frame");
            Require(!field.Minimal && launched==stats.MissionRounds && (launchOnly || landed==launched && seen==landed) ?
                null : take+" incomplete salvo footage");
        }

        // What the speakers play for `frames` frames at 30 a second, written as
        // name.wav next to the app, and a picture every `every` frames
        // (name000.jpg...; 1 films it). `each` runs once a frame.
        static IEnumerator Recording(string name,int frames,int every,Camera lens,RenderTexture target,
            System.Action each=null,DetailFilm film=null,bool afterPose=false)
        {
            int channels=AudioSettings.speakerMode==AudioSpeakerMode.Mono ? 1 : 2;
            var sound=new System.Collections.Generic.List<float>(AudioSettings.outputSampleRate*channels*(frames/30+1));
            int pace=Time.captureFramerate;
            Time.captureFramerate=30;
            bool hearing=AudioRenderer.Start();
            try
            {
                for (int i=0;i<frames;i++)
                {
                    yield return null;
                    if (film!=null) yield return film.Record(everyFrame:true);
                    else if (every>0 || afterPose) yield return posed;
                    each?.Invoke();
                    if (hearing) CaptureAudioFrame(sound,channels);
                    if (every>0 && i%every==0) Save(lens,target,$"{name}{i/every:000}",true);
                }
            }
            finally
            {
                Time.captureFramerate=pace;
                if (hearing) AudioRenderer.Stop();
            }
            if (hearing)
                Wave(Path.GetFullPath(Path.Combine(Application.dataPath,$"../../{name}.wav")),sound,AudioSettings.outputSampleRate,channels);
            float peak=0;
            foreach (float v in sound) peak=Mathf.Max(peak,Mathf.Abs(v));
            Debug.Log($"RECORDED {name}: {frames/30f:F0} s, audio {(hearing ? $"{sound.Count/channels/(float)AudioSettings.outputSampleRate:F1} s, peak {peak:F3}" : "unavailable")}");
            if (film!=null || Flag("-check-distant") || Flag("-check-radio") || Flag("-check-mortar") && Flag("-clip"))
                Require(hearing && channels==2 && peak>0 && peak<1 ? null : "Invalid stereo output: "+name);
        }

        // Ten units of the company walking, two enemy groups ahead of them.
        // Measures how steadily unit labels and counters follow their units
        // with the camera still and while the wheel zooms out, records the
        // zoom-out, saves the three zooms and picks units by their counters.
        static IEnumerator PlaySession(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            var keyboard=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            keyboard.MakeCurrent();
            mouse.MakeCurrent();
            var point=new Vector2(520,400);
            Point(mouse,point);
            void Keys(params UnityEngine.InputSystem.Key[] keys) =>
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
            IEnumerator Tap(UnityEngine.InputSystem.Key key)
            {
                Keys(key);
                yield return null;
                Keys();
                yield return null;
            }
            var game=field.Game;
            var rig=field.Rig;
            for(int i=0;i<10;i++) yield return null;
            Keys(UnityEngine.InputSystem.Key.D);
            for(int i=0;i<12;i++) yield return null;
            var start=rig.Focus;
            Keys(UnityEngine.InputSystem.Key.D,UnityEngine.InputSystem.Key.Home);
            yield return null;
            Keys(UnityEngine.InputSystem.Key.D);
            for(int i=0;i<22;i++) yield return null;
            Require(Vector2.Dot(rig.Focus-start,rig.Right)>4?null:"Recenter disabled a held pan key");
            Keys();
            yield return null;
            for(int i=0;i<7;i++) { Point(mouse,point,-1); yield return null; }
            Keys(UnityEngine.InputSystem.Key.W);
            for(int i=0;i<12;i++) yield return null;
            Keys();
            yield return null;
            var before=rig.Focus;
            var span=rig.Span;
            for(int i=0;i<90;i++) yield return null;
            Require((before-rig.Focus).magnitude<.01f && Mathf.Abs(span-rig.Span)<.01f ? null : "Zoom tail moved the camera after pan stopped");
            Debug.Log($"SESSION: held pan survived Home, post-release drift {(before-rig.Focus).magnitude:F4} m");
            field.Selection.Clear();
            Keys(UnityEngine.InputSystem.Key.LeftMeta,UnityEngine.InputSystem.Key.Tab,UnityEngine.InputSystem.Key.D);
            for (int i=0;i<8;i++) yield return null;
            Require(field.Selection.Count==0 && rig.Focus==before ? null : "Cmd+Tab leaked into selection or camera");
            FieldGame.FocusOverride=false;
            int pausedTick=game.Ticks;
            Keys();
            for (int i=0;i<12;i++) yield return null;
            Require(game.Ticks==pausedTick && rig.Focus==before ? null : "Unfocused game advanced");
            FieldGame.FocusOverride=null;
            for (int i=0;i<4;i++) yield return null;
            Require(field.Selection.Count==0 && rig.Focus==before ? null : "Tab release replayed on return");
            Keys(UnityEngine.InputSystem.Key.Tab);
            for (int i=0;i<10;i++) yield return null;
            Require(field.Selection.Count==0 ? null : "Tab committed before release");
            Keys();
            for (int i=0;i<3;i++) yield return null;
            Require(field.Selection.Count==game.Groups.Count && game.Groups.All(field.Selection.Contains)
                ? null : "Plain Tab no longer selects all");
            field.Selection.Clear();
            Keys(UnityEngine.InputSystem.Key.A);
            yield return null;
            yield return null;
            Keys();
            yield return null;
            Require((rig.Focus-before).magnitude>.01f ? null : "Fresh direction ignored after switch");
            Debug.Log("SESSION: Cmd+Tab isolated, unfocused simulation stopped, Tab release and fresh steering passed");
            yield return Tap(UnityEngine.InputSystem.Key.Home);
            for (int i=0;i<60;i++) yield return null;
            while(game.Inbound.Deliveries<2) game.Tick();
            yield return Tap(UnityEngine.InputSystem.Key.Z);
            yield return Tap(UnityEngine.InputSystem.Key.Digit3);
            Require(field.Mode==Tool.Build && field.Construction==Works.Bunkhouse?null:"Z 3 failed");
            var site=game.FindSite(game.Company,Works.Bunkhouse,game.Depot,field.BuildYaw,16);
            Require(site.HasValue?null:"No place for bunkhouse");
            rig.Center(site.Value);
            yield return null;
            var at=(Vector2)lens.WorldToScreenPoint(site.Value.World(game.Map.Natural(site.Value)));
            yield return Click(mouse,at);
            Require(game.WorksInProgress.Count>0?null:"Click missed the bunkhouse: "+field.Message);
            for (int i=0;i<2400 && game.Producer(Works.Bunkhouse)==null;i++) game.Tick();
            Require(game.Producer(Works.Bunkhouse)!=null?null:"Bunkhouse did not finish");
            var vehicles=new[]{Role.Tank,Role.IFV,game.Company.LightTransport};
            int armor=vehicles.Sum(game.Company.UnitCost);
            for (int i=0;i<9000 && game.Supplies<armor && game.Winner==0;i++) game.Tick();
            Require(game.Supplies>=armor?null:"Delivery schedule blocked before recruitment");
            yield return Tap(UnityEngine.InputSystem.Key.R);
            Require(hud.Tab==2?null:"Infantry tab");
            Save(lens,target,"SessionInfantry");
            yield return Tap(UnityEngine.InputSystem.Key.R);
            Require(hud.Tab==3?null:"Ground tab");
            Save(lens,target,"SessionArmor");
            float vehicleBudget=game.Company.Supplies;
            int firstVehicle=game.Groups.Count;
            foreach (var key in new[]{UnityEngine.InputSystem.Key.Digit1,UnityEngine.InputSystem.Key.Digit2,UnityEngine.InputSystem.Key.Digit3})
                yield return Tap(key);
            Require(game.Company.Queue.Count==3 && game.Company.Supplies==vehicleBudget-armor
                ? null : "Ground queue or vehicle cost incorrect: "+field.Message);
            Save(lens,target,"SessionOrders");
            yield return Tap(UnityEngine.InputSystem.Key.R);
            Require(hud.OpenPanel==Action.Support && hud.Keys && hud.HasPanelControl(Action.AirView,0)
                ? null : "Recruit shortcut missed Support");
            yield return Tap(UnityEngine.InputSystem.Key.R);
            Require(hud.OpenPanel==Action.Ground && !hud.Keys ? null : "Recruit cycle did not close Support");
            for (int i=0;i<2800 && game.Company.Queue.Count>0;i++) game.Tick();
            for (int i=0;i<25;i++) yield return null;
            Require(game.Groups.Skip(firstVehicle).Select(g=>g.Role).SequenceEqual(vehicles)
                ? null : "Production did not muster all vehicles");
            for (int id=firstVehicle;id<firstVehicle+vehicles.Length;id++)
            {
                yield return Tap(UnityEngine.InputSystem.Key.Digit1+id);
                yield return Tap(UnityEngine.InputSystem.Key.F);
                for (int i=0;i<50;i++) yield return null;
                Point(mouse,new Vector2(560,450),5);
                yield return null;
                for (int i=0;i<40;i++) yield return null;
                Save(lens,target,"Session"+game.Groups[id].Role);
            }
            Debug.Log("SESSION: constructed bunkhouse, paid for and selected all three ground vehicles");
        }

        static IEnumerator Daylight(FieldGame field,Camera lens,RenderTexture target)
        {
            var sun=RenderSettings.sun;
            var prefs=field.Prefs;
            Require(prefs.Lighting.Value==VideoSettings.Cycle && Mathf.Abs(VideoSettings.Hour(field.Phase)-7)<.05f
                ? null : "Expected morning at deployment");
            // The shared camera warmup has already consumed 25 frames.
            field.SetPhase(0);
            var start=sun.transform.forward;
            float before=field.Phase;
            field.Act(Action.Speed,4);
            for (int i=0;i<15;i++) yield return null;
            Require(Mathf.Abs(field.Phase-before-1)<.01f && Vector3.Angle(start,sun.transform.forward)>.2f
                ? null : "Sun failed to follow match speed");
            field.Act(Action.Pause);
            float frozen=field.Phase;
            var direction=sun.transform.forward;
            for (int i=0;i<8;i++) yield return null;
            Require(field.Phase==frozen && sun.transform.forward==direction ? null : "Light drifted while paused");
            field.Act(Action.Speed,1);
            field.Act(Action.Pause);
            field.SetPhase(560);
            yield return null;
            Save(lens,target,"NightOpening");
            var center=field.Game.Map.Size.Center;
            field.Rig.Center(center,true);
            for (int i=0;i<12;i++) yield return null;
            field.SetPhase(0);
            yield return null;
            var morning=sun.transform.forward;
            var dawn=lens.backgroundColor;
            Save(lens,target,"Morning");
            field.SetPhase(200);
            yield return null;
            float bright=sun.intensity;
            Require(sun.transform.forward.y<-.8f ? null : "Missing high noon light");
            Save(lens,target,"Noon");
            field.SetPhase(420);
            yield return null;
            Require(sun.transform.forward.x*morning.x<-.8f && sun.color.r>sun.color.b
                ? null : "Sunset did not reverse the shadows");
            Save(lens,target,"Sunset");
            field.SetPhase(450);
            yield return null;
            Save(lens,target,"Dusk");
            field.SetPhase(560);
            yield return null;
            Require(sun.color.r<sun.color.b && sun.intensity<bright && lens.backgroundColor.grayscale<dawn.grayscale &&
                Landscape.DaylightFactor==0 && Shader.GetGlobalVector("_FieldSky").w==1
                ? null : "Night did not reach the stationary camera or materials");
            Save(lens,target,"Night");
            field.SetPhase(VideoSettings.Period);
            yield return null;
            Require(sun.transform.forward==morning && lens.backgroundColor==dawn ? null : "Lighting did not loop");
            if (Environment.GetEnvironmentVariable("SILTLINE_DAYLIGHT_REEL")=="1")
            {
                // A full orbit in 12 seconds at 30 fps, for inspecting
                // shadow continuity at both horizons and at midnight.
                var folder=Directory.CreateDirectory(Path.Combine(Application.dataPath,"../../../.captures"));
                using var film=File.Create(Path.Combine(folder.FullName,field.Game.Map.Layout.Id+"Day.mjpeg"));
                var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                const int frames=360;
                for (int i=0;i<frames;i++)
                {
                    field.SetPhase(VideoSettings.Period*i/frames);
                    yield return null;
                    Capture(lens,target,pixels);
                    var frame=pixels.EncodeToJPG(94);
                    film.Write(frame,0,frame.Length);
                }
                Destroy(pixels);
            }
            field.Act(Action.SettingsPage,Array.FindIndex(prefs.Pages,p=>p.rows.Contains(prefs.Lighting)));
            int row=Array.IndexOf(prefs.Rows,prefs.Lighting);
            field.Act(Action.SetPreference,row*10+Array.IndexOf(prefs.Lighting.Labels,"Moonlight"));
            yield return null;
            field.SetPhase(200);
            yield return null;
            Require(Landscape.DaylightFactor==0 ? null : "Fixed moonlight changed with the clock");
            field.Rig.Center(center,true);
            yield return null;
            Save(lens,target,"MarketMoonlight");
        }

        static IEnumerator Zoom(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var hud=FindAnyObjectByType<FieldHud>();
            hud.CheckLabelClearance();
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            var rest=new Vector2(1110,14);
            Point(mouse,rest);
            // Two squads, the field truck and the excavator start in the yard.
            while (game.Inbound.Deliveries<2) game.Tick();
            while (game.Slots<10) Require(game.Prebuild(Works.Bunkhouse)!=null ? null : "No room to house ten units");
            // Fund the display fixture at once. Waiting for each recruit lets
            // the rival overrun the idle starting group before the box test.
            var roster=new[]{Role.Line,Role.Line,Role.Sniper,Role.Medic,Role.Guard,game.Company.LightTransport};
            foreach (var role in roster) game.Company.Personnel+=Profile.Roster[(int)role].Personnel;
            foreach (var role in roster)
            {
                for (int i=0;i<20*600 && game.RecruitError(role)!=null && game.RecruitError(role).StartsWith("Need");i++) game.Tick();
                Require(game.Deploy(role,out _));
            }
            Require(game.Groups.Count==10 ? null : $"{game.Groups.Count} units, wanted 10");
            // Keep the march and its counter-layout samples fixed.
            var goal=new Vector2(150,116);
            for (int i=0;i<game.Groups.Count;i++)
            {
                var g=game.Groups[i];
                var spot=goal+new Vector2((i%3-1)*9,(i/3-1.5f)*9);
                if (game.Map.Routes.Nearest(spot,g.Stats.Travel,out var free,12)) spot=free;
                if (!game.Move(g,spot)) Debug.Log($"ZOOM {g.Call} could not be sent to {spot}");
            }
            game.StageCheck(-1,Role.Line,goal+new Vector2(34,20));
            game.StageCheck(-1,Role.Sniper,goal+new Vector2(40,-16));
            for (int i=0;i<20*12;i++) game.Tick();
            for (int i=0;i<10;i++) yield return null;

            Vector2 Middle()
            {
                var sum=Vector2.zero;
                foreach (var g in game.Groups) sum+=g.Position;
                return sum/game.Groups.Count;
            }
            var first=game.Groups.First(g=>g.Role==Role.Line);
            field.Rig.Inspect(first.Position,false);
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"ZoomGround");
            field.Rig.Frame(Middle());
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"ZoomField");

            // Compare fixed looks at the same pose, then restore the player's choice.
            var prefs=field.Prefs;
            int page=prefs.Page;
            field.Act(Action.SettingsPage,Array.FindIndex(prefs.Pages,p=>p.rows.Contains(prefs.Lighting)));
            int lightingRow=Array.IndexOf(prefs.Rows,prefs.Lighting);
            int originalLighting=prefs.Lighting.Selected;
            field.Act(Action.SetPreference,lightingRow*10);
            yield return null;
            var sun=RenderSettings.sun;
            float strength=sun.shadowStrength;
            Color sunlight=sun.color;
            foreach (int choice in new[]{1,2,0})
            {
                field.Act(Action.SetPreference,lightingRow*10+choice);
                yield return null;
                Require(choice switch
                {
                    1 when sun.shadowStrength>=strength || sun.color.b<=sun.color.r => "Overcast light not applied",
                    2 when sun.color.b>=sunlight.b => "Golden light not applied",
                    0 when sun.color!=sunlight || sun.shadowStrength!=strength => "Lighting failed to reset",
                    _ => null
                });
                if (choice!=0) Save(lens,target,choice==1?"ZoomOvercast":"ZoomGolden");
            }
            field.Act(Action.SetPreference,lightingRow*10+originalLighting);
            field.Act(Action.SettingsPage,page);

            // Close labels with the camera still: every frame for three seconds.
            var labels=new Steadiness("labels at field zoom");
            for (int f=0;f<180;f++)
            {
                yield return null;
                for (int id=0;id<game.Groups.Count;id++)
                {
                    bool on=hud.UnitLabel(id,out var attach,out int hops,out bool gliding);
                    labels.Add(id,on,attach,hud.UnitCentre(id),hops,gliding);
                }
            }
            labels.Report(1.45f,2);

            // Zoom out a notch at a time, as the wheel does, filming each frame.
            Time.captureFramerate=30;
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.captures"));
            Directory.CreateDirectory(folder);
            var zoom=new Steadiness("counters against their layout place while zooming out");
            var zoomUnits=new Steadiness("counters against their units while zooming out (for reference)");
            var centre=new Vector2(lens.pixelWidth*.4f,lens.pixelHeight*.5f);
            float before=field.Rig.Span;
            using (var film=File.Create(Path.Combine(folder,"ZoomOut.mjpeg")))
            {
                for (int n=0;n<150;++n)
                {
                    Point(mouse,centre,n<120 && n%8==0 ? -1 : 0);
                    yield return null;
                    hud.CheckCounterSeparation();
                    for (int id=0;id<game.Groups.Count;id++)
                    {
                        bool tracked=hud.CounterTracked(id), gliding=hud.CounterGliding(id);
                        var counterCenter=hud.CounterCentre(id);
                        var place=hud.CounterPlace(id);
                        if (tracked && !gliding)
                            Require((counterCenter-place).sqrMagnitude<.0001f ? null : $"Settled counter {id} at {counterCenter} drifted from {place}");
                        zoom.Add(id,tracked,counterCenter,place,hud.CounterHops(id),gliding);
                        zoomUnits.Add(id,tracked,counterCenter,hud.UnitCentre(id),hud.CounterHops(id),gliding);
                    }
                    Capture(lens,target,pixels);
                    byte[] frame=pixels.EncodeToJPG(88);
                    film.Write(frame,0,frame.Length);
                    if (n==13) Save(lens,target,"ZoomBand");
                }
            }
            Debug.Log($"ZOOM wheel took the view from {before:F0} m to {field.Rig.Span:F0} m across");
            Require(field.Rig.Span>before*4 ? null : "the wheel did not zoom out");
            zoom.Report(1.45f,5);
            zoomUnits.Report(float.MaxValue,int.MaxValue);
            Time.captureFramerate=60;
            Point(mouse,rest);

            // Counters from afar with the camera still and the units walking.
            field.Rig.Frame(Middle());
            for (int i=0;i<90;i++) yield return null;
            for (int i=0;i<36;i++) { Point(mouse,centre,i%6==0 ? -1 : 0); yield return null; }
            Point(mouse,rest);
            for (int i=0;i<90;i++) yield return null;
            Debug.Log($"ZOOM counters measured at {field.Rig.Span:F0} m across");
            var counters=new Steadiness("counters from afar");
            for (int f=0;f<180;f++)
            {
                yield return null;
                for (int id=0;id<game.Groups.Count;id++)
                    counters.Add(id,hud.CounterTracked(id),hud.CounterCentre(id),hud.UnitCentre(id),hud.CounterHops(id),hud.CounterGliding(id));
            }
            counters.Report(1.45f,1);

            // Picking: a click on a counter, Shift-click, a double-click for
            // every unit of that kind, a box around counters, empty ground.
            static UnityEngine.InputSystem.Key NumberKey(Group g) => UnityEngine.InputSystem.Key.Digit1+(int.Parse(g.Number)-1);
            Vector2 At(Group g)
            {
                Require(hud.CounterScreen(g.Id,out var c) ? null :
                    $"{g.Call} has no counter at {g.Position}, anchor {field.View.Anchor(g)}, screen {hud.UnitCentre(g.Id)}, "+
                    $"report {g.ReportedAt}, safe {g.Safe}, archived {g.Archived(game.Ticks)}, span {field.Rig.Span}");
                return c;
            }
            IEnumerator TapCounter(Group g,bool shift=false,bool sameFrame=false)
            {
                var hover=At(g);
                // A lifted counter can cross a neighbour while the pointer is hovering.
                Vector2 PressPoint()
                {
                    Canvas.ForceUpdateCanvases();
                    var point=At(g);
                    var hit=hud.Hit(point,out bool fieldLabel);
                    Require(fieldLabel && hit==(Action.Unit,g.Id) ? null : $"Counter {g.Call} at {point} hits {hit}");
                    var previous=hud.Hit(hover,out _);
                    if (previous!=hit) Debug.Log($"ZOOM {g.Call} moved {hover} to {point} before press, old point now hits {previous}");
                    return point;
                }
                return Click(mouse,hover,shift,sameFrame,PressPoint);
            }
            yield return TapCounter(first);
            Require(field.Selection.Count==1 && field.First==first ? null : "a click on a counter did not pick its unit");
            var second=game.Groups.First(g=>g.Role==Role.Sniper);
            yield return TapCounter(second,true);
            Require(field.Selection.Count==2 && field.Selection.Contains(second) ? null : "Shift-click did not add a unit");
            yield return TapCounter(second,true);
            Require(field.Selection.Count==1 && field.First==first ? null :
                $"Shift-click on {second.Call} left {string.Join(", ",field.Selection.Select(g=>g.Call))}, expected only {first.Call}");
            yield return TapCounter(second,shift:true,sameFrame:true);
            Require(!field.Dragging && field.Selection.Count==2 && field.Selection.Contains(second) ? null : "Fast Shift-click did not add a unit");
            yield return TapCounter(first,shift:true,sameFrame:true);
            Require(field.Selection.Count==1 && field.First==second ? null : "Shift-click did not remove the first squad");
            yield return TapCounter(first,sameFrame:true);
            Require(!field.Dragging && field.Selection.Count==1 && field.First==first ? null : "Shift-toggle counted as a first tap");
            foreach (bool returnToStart in new[]{false,true})
            {
                var counter=At(first);
                var card=hud.ControlCenter(Action.Person,0);
                Point(mouse,counter,left:true);
                yield return null;
                Point(mouse,card,left:true);
                yield return null;
                Require(field.Boxing && field.OverHud ? null : "Box did not reach the squad card");
                Point(mouse,returnToStart ? counter : card);
                yield return null;
                Require(!field.Dragging && field.First==first && field.Selection.Count==1 && field.SelectedPerson<0 ?
                    null : "Cancelled box changed the selection or inspected a soldier");
                yield return TapCounter(first,sameFrame:true);
                Require(field.First==first && field.Selection.Count==1 ? null : "Cancelled box counted toward a double-click");
            }
            // Switching squads cancels the held press and breaks the previous click pair.
            var heldCounter=At(first);
            Point(mouse,heldCounter,left:true);
            yield return null;
            Require(field.Dragging ? null : "Counter press did not start a capture");
            yield return PressKey(NumberKey(second));
            Point(mouse,heldCounter);
            yield return null;
            Require(!field.Dragging && field.Selection.Count==1 && field.First==second ? null : "Cancelled counter release overrode the shortcut");
            yield return TapCounter(first,sameFrame:true);
            Require(field.Selection.Count==1 && field.First==first ? null : "First tap after a shortcut selected the whole role");
            yield return TapCounter(first,sameFrame:true);
            Require(field.Selection.Count>1 && field.Selection.All(g=>g.Role==first.Role) ? null : "Two fast taps missed the double-click");
            // End Follow before the camera leaves the wide view, then complete the pair on the counter.
            yield return TapCounter(first,sameFrame:true);
            Require(field.Selection.Count==1 && field.First==first ? null : "Completed double-click leaked into the next tap");
            field.Act(Action.Inspect,first.FollowSlot());
            Require(field.Following ? null : "Could not follow the first squad member");
            field.Act(Action.Unit,first.Id);
            Require(!field.Following && field.First==first && field.Selection.Count==1 ? null : "First tap did not leave Follow");
            yield return TapCounter(first,sameFrame:true);
            Require(field.Selection.Count>1 && field.Selection.All(g=>g.Role==first.Role) ? null : "Leaving Follow lost the first tap");
            for (int i=0;i<30;i++) yield return null;
            yield return TapCounter(first);
            yield return TapCounter(first);
            int lines=0;
            foreach (var g in game.Groups) if (g.Role==first.Role && game.CanOrder(g) && hud.CounterShown(g.Id)) ++lines;
            Require(field.Selection.Count==lines && lines>1 ? null : $"double-click picked {field.Selection.Count} of {lines} {first.Role}");
            Debug.Log($"ZOOM picking: click, Shift-click and a double-click for all {lines} {first.Role} units in view");
            // Fit the whole column for box selection. The leading vehicle can
            // be well beyond its last reported position on the larger map.
            Vector2 min=field.View.Anchor(first).Ground(), max=min;
            foreach (var g in game.Groups)
            {
                var at=field.View.Anchor(g).Ground();
                min=Vector2.Min(min,at);
                max=Vector2.Max(max,at);
            }
            float extent=(max-min).magnitude;
            while (field.Rig.Span<extent)
            {
                float span=field.Rig.Span;
                field.Rig.Steer(1/60f,new CameraInput{ Wheel=-1, Pointer=centre });
                Require(field.Rig.Span>span ? null : "Cannot frame the column for picking");
            }
            field.Rig.Center((min+max)*.5f);
            // Wait for the projected markers and HUD hits to catch up with
            // the new camera pose before checking for empty ground.
            for (int i=0;i<4;i++) yield return null;
            yield return TapCounter(first,sameFrame:true);
            Require(field.Selection.Count==1 && field.First==first ? null : "Could not pick the first squad before clearing selection");
            // Pick open ground in the field, clear of terrain labels and
            // the selected units' card. Confirm the actual hover before clicking.
            var open=Vector2.zero;
            float clearest=0;
            for (float x=lens.pixelWidth*.21f;x<lens.pixelWidth*.68f;x+=30)
            for (float y=lens.pixelHeight*.32f;y<lens.pixelHeight*.75f;y+=30)
            {
                float nearest=float.MaxValue;
                foreach (var g in game.Groups) nearest=Mathf.Min(nearest,(At(g)-new Vector2(x,y)).sqrMagnitude);
                var candidate=new Vector2(x,y);
                if (nearest<=clearest || hud.Hit(candidate,out _).action!=Action.Ground ||
                    field.StructureUnder(candidate)!=null) continue;
                clearest=nearest;
                open=candidate;
            }
            Require(clearest>0 ? null : "No empty ground in the column view");
            Point(mouse,open);
            yield return null;
            yield return null;
            Require(field.Hovered==null && field.HoveredStructure==null && hud.Hit(open,out _).action==Action.Ground ?
                null : $"Not open ground at {open}: {hud.Hit(open,out _)}, {field.HoveredStructure?.Name}, {field.Hovered?.Call}");
            yield return Click(mouse,open);
            Require(field.Selection.Count==0 ? null :
                $"Empty ground at {open} kept selection, hit {hud.Hit(open,out _)}, house {field.HoveredStructure?.Name}, unit {field.Hovered?.Call}");
            yield return TapCounter(first,sameFrame:true);
            Require(field.Selection.Count==1 && field.First==first ? null : "A tap after clearing selection picked the whole role");
            var corner=new Vector2(float.MaxValue,float.MaxValue);
            var far=new Vector2(float.MinValue,float.MinValue);
            foreach (var g in game.Groups) { var c=At(g); corner=Vector2.Min(corner,c); far=Vector2.Max(far,c); }
            // The convoy may be beside a base badge. Start the gesture on
            // the field, since pressing a base immediately frames that base.
            Vector2 ClearCorner(Vector2 at,int direction)
            {
                for (int pad=8;pad<lens.pixelHeight;pad+=8)
                {
                    Vector2 p=at+direction*pad*Vector2.one;
                    if (p.x<0 || p.x>=lens.pixelWidth || p.y<0 || p.y>=lens.pixelHeight) break;
                    if (hud.Hit(p,out _).action==Action.Ground) return p;
                }
                throw new InvalidOperationException($"Cannot box the company from {at} on this view");
            }
            yield return Drag(mouse,ClearCorner(corner,-1),ClearCorner(far,1));
            int orderable=0;
            foreach (var g in game.Groups) if (game.CanOrder(g)) ++orderable;
            foreach (var g in game.Groups)
                if (game.CanOrder(g)!=field.Selection.Contains(g))
                    Debug.Log($"Box {corner} to {far}: {g.Call} {g.Activity} at {hud.UnitCentre(g.Id)}, orderable {game.CanOrder(g)}");
            Require(field.Selection.Count==orderable ? null : $"a box around the counters picked {field.Selection.Count} of {orderable}");
            Debug.Log($"ZOOM box around the counters picked all {orderable} units");
            Save(lens,target,"ZoomGroup");

            // A vehicle alone loses the trench controls. Adding a squad restores them.
            var vehicle=game.Groups.First(g=>g.Role==game.Company.LightTransport);
            field.Selection.Clear();
            field.Selection.Add(vehicle);
            hud.SetVerticesDirty();
            Canvas.ForceUpdateCanvases();
            Require(!hud.HasPanelControl(Action.DigIn,0) && !hud.HasPanelControl(Action.OccupyTrench,0)
                ? null : "Vehicle kept the squad's trench controls");
            field.Selection.Add(first);
            hud.SetVerticesDirty();
            Canvas.ForceUpdateCanvases();
            Require(hud.HasPanelControl(Action.DigIn,0) && hud.HasPanelControl(Action.OccupyTrench,0)
                ? null : "Squad after a vehicle did not restore trench controls");
            Require(hud.CounterPicked(first.Id) && hud.CounterPicked(vehicle.Id) && !hud.CounterPicked(second.Id)
                ? null : "Counters kept the whole box selection");
            // Replace the vehicle without advancing a frame or changing the count.
            field.Selection[0]=second;
            hud.SetVerticesDirty();
            Canvas.ForceUpdateCanvases();
            Require(hud.CounterPicked(first.Id) && !hud.CounterPicked(vehicle.Id) && hud.CounterPicked(second.Id)
                ? null : "Redraw kept the vehicle selected");

            // The enemy comes into view; reports age once it is out of sight.
            for (int i=0;i<20*120 && game.Headquarters.Contacts.Count<2;i++) game.Tick();
            Debug.Log($"ZOOM {game.Headquarters.Contacts.Count} enemy reports at {game.Seconds:F0} s");
            Require(game.Headquarters.Contacts.Count>=2 ? null : "no enemy reports for the capture");
            for (int i=0;i<20*6;i++) game.Tick();
            field.Selection.Clear();
            field.Selection.Add(first);
            field.Selection.Add(game.Groups.First(g=>g.Role==Role.Line && g!=first));
            Point(mouse,rest);
            for (int i=0;i<30;i++) yield return null;
            var hovered=game.Groups.First(g=>g.Role==Role.Medic);
            // The fast-forward can take the column outside the old box-selection view.
            // A plate still tracked for animation off screen must not take input.
            var prior=hud.CounterCentre(hovered.Id);
            prior.y=lens.pixelHeight-prior.y;
            var priorHit=hud.Hit(prior,out _);
            Debug.Log($"ZOOM before framing {hovered.Call} at {prior} on {lens.pixelWidth}x{lens.pixelHeight}, tracked {hud.CounterTracked(hovered.Id)}, visible {hud.CounterShown(hovered.Id)}, hit {priorHit}");
            if (hud.CounterTracked(hovered.Id) && !hud.CounterShown(hovered.Id))
                Require(priorHit!=(Action.Unit,hovered.Id) ? null : "Off-screen counter retained its padded hit area");
            field.Rig.Center(field.View.Anchor(hovered).Ground());
            for (int i=0;i<30;i++) yield return null;
            var pointer=At(hovered);
            Require(lens.pixelRect.Contains(pointer) && hud.Hit(pointer,out var label) == (Action.Unit,hovered.Id) && label
                ? null : $"{hovered.Call} counter at {pointer} resolves to {hud.Hit(pointer,out _)}");
            // A tool can take the pointer between input and hover, before a redraw.
            field.Act(Action.OccupyTrench);
            Require(hud.Hit(pointer,out label).action==Action.Ground && !label ? null : "Tool kept a unit hit under the pointer");
            field.Act(Action.OccupyTrench);
            Require(hud.Hit(pointer,out label)==(Action.Unit,hovered.Id) && label ? null : "Counter did not recover on tool exit");
            // Follow the medic as neighbouring counters regroup. Save updates the
            // canvas, so check the hit and the caption from that same redraw.
            for (int i=0;i<20;i++)
            {
                Canvas.ForceUpdateCanvases();
                Point(mouse,At(hovered));
                yield return null;
            }
            Save(lens,target,"ZoomWide");
            // From afar the counters and enemy reports carry no words, picked
            // or not; the name and activity are on the unit under the pointer.
            Require(hud.Counted>=field.Selection.Count && hud.CounterGlyphs==0 ? null :
                $"{hud.CounterGlyphs} letters on {hud.Counted} distant counters");
            Require(hud.Hit(field.Pointer,out label)==(Action.Unit,hovered.Id) && label &&
                hud.CounterHint!=null && hud.CounterHint.StartsWith(hovered.Call) ? null :
                $"hovering {hovered.Call} at {field.Pointer} gave '{hud.CounterHint}', hit {hud.Hit(field.Pointer,out _)}, counter now at {At(hovered)}");
            Debug.Log($"ZOOM counters: {hud.Counted} icon counters without words, hover reads '{hud.CounterHint}' at {field.Pointer}, original point now hits {hud.Hit(pointer,out _)}");
            Point(mouse,rest);
            field.Rig.Overview();
            for (int i=0;i<90;i++) yield return null;
            Save(lens,target,"ZoomDistrict");
            Destroy(pixels);

            // Save drew the two-squad card. Let the single squad draw between key down and key up.
            if (hud.UnitDetails) field.Act(Action.ToggleUnit);
            yield return PressKey(NumberKey(first));
            Require(field.Selection.Count==1 && field.First==first ? null : "Number key did not select the squad for inspection");

            // A name on the card looks once and leaves the camera free; I rides
            // along, the wheel then zooms on that person, and panning ends it.
            int issued=first.Issued;
            var member=hud.ControlCenter(Action.Person,2);
            Point(mouse,member);
            yield return null;
            Require(field.SelectedPerson<0 && !hud.UnitDetails && field.First==first ? null : "Hover changed the squad view");
            // A shortcut and a tap can arrive together, before the selection card redraws.
            field.Rig.Center(field.Rig.Focus);
            yield return TapWithKeys(member,UnityEngine.InputSystem.Key.LeftShift,NumberKey(second));
            Require(field.Selection.Count==2 && field.First==first && field.Selection[1]==second &&
                field.SelectedPerson<0 && !field.Rig.Gliding ? null : "Adding a squad activated a hidden portrait");
            int medicOrder=hovered.Issued;
            yield return TapWithKeys(hud.ControlCenter(Action.Halt),UnityEngine.InputSystem.Key.LeftShift,NumberKey(second),NumberKey(hovered));
            Require(field.Selection.Count==2 && field.First==first && field.Selection[1]==hovered &&
                first.Issued==issued && hovered.Issued==medicOrder ? null : "Old Hold stopped a different pair of squads");
            field.Act(Action.ToggleUnit);
            yield return null;
            yield return TapWithKeys(hud.ControlCenter(Action.Group,hovered.Id),NumberKey(first));
            Require(field.Selection.Count==1 && field.First==first && !field.Rig.Gliding
                ? null : "A hidden squad row overrode the number key");
            field.Act(Action.ToggleUnit);
            yield return null;
            yield return Click(mouse,hud.ControlCenter(Action.Person,0),sameFrame:true);
            Require(field.SelectedPerson==0 && hud.ControlCenter(Action.Person,2)==member ? null : "Inspection moved the roster");
            Require(hud.HasPanelControl(Action.Inspect,0) && hud.HasPanelControl(Action.Frame,0) &&
                !hud.HasPanelControl(Action.Halt,0) && !hud.HasPanelControl(Action.Posture,-1) &&
                !hud.HasPanelControl(Action.ForceTarget,0) && !hud.HasPanelControl(Action.SupplyGroup,first.Id)
                ? null : "Inspection left squad orders on the soldier card");
            yield return Click(mouse,member);
            for (int i=0;i<40;i++) yield return null;
            Require(!field.Following && field.SelectedPerson==2 && field.First==first && first.Issued==issued
                ? null : "Switching soldiers changed the order, squad or follow mode");
            yield return TapWithKeys(hud.ControlCenter(Action.Inspect,2),UnityEngine.InputSystem.Key.F);
            Require(!field.Following && field.SelectedPerson<0 && field.First==first ? null : "A stale portrait overrode F");
            yield return Click(mouse,member,sameFrame:true);
            yield return TapWithKeys(hud.ControlCenter(Action.Person,0),UnityEngine.InputSystem.Key.I);
            Require(field.Following && field.SelectedPerson==2 && first.Issued==issued ? null : "A stale member tap overrode Follow");
            yield return Click(mouse,member,sameFrame:true);
            Require(!field.Following && field.SelectedPerson==2 ? null : "Fresh member tap did not leave Follow");
            int priorSpeed=FieldGame.SpeedChoice(field.SpeedStep);
            int changedSpeed=priorSpeed==1 ? 2 : 1;
            field.Act(Action.MapLayer,(int)MapLayer.Supply);
            yield return null;
            Require(hud.SupplyOpen ? null : "Missing supply map for simultaneous clock input");
            yield return TapWithKeys(hud.ControlCenter(Action.Speed,changedSpeed),UnityEngine.InputSystem.Key.F);
            Require(!hud.ExpandedMap && field.SpeedStep==changedSpeed && field.SelectedPerson<0 && first.Issued==issued
                ? null : "Returning to the squad from Supply swallowed a speed change");
            bool pausedBefore=field.Paused;
            yield return TapWithKeys(hud.ControlCenter(Action.Pause),UnityEngine.InputSystem.Key.LeftShift,NumberKey(second));
            Require(field.Paused!=pausedBefore && field.Selection.Count==2 && field.First==first
                ? null : "Adding a squad swallowed Pause");
            yield return TapWithKeys(hud.ControlCenter(Action.Pause),NumberKey(first));
            Require(field.Paused==pausedBefore && field.Selection.Count==1 && field.First==first
                ? null : "Selecting one squad swallowed the next clock press");
            field.Act(Action.Speed,priorSpeed);
            yield return Click(mouse,member,sameFrame:true);
            yield return PressKey(UnityEngine.InputSystem.Key.I);
            for (int i=0;i<60;i++) yield return null;
            Require(field.Following && field.SelectedPerson==2 && field.Rig.Span<8 ? null : $"I did not ride along (span {field.Rig.Span:F1})");
            var rider=game.FriendlyMotion(first,2,1).Position;
            field.Rig.Steer(1/60f,new CameraInput{ Wheel=-3, Pointer=new Vector2(40,40) });
            for (int i=0;i<40;i++) yield return null;
            float off=(field.Rig.Focus-game.FriendlyMotion(first,2,1).Position).magnitude;
            Require(field.Following && off<3 ? null : $"zooming while following lost the person ({off:F1} m off)");
            Require(field.Rig.Span>8 ? null : "the wheel did not zoom while following");
            var keyboard=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
            for (int i=0;i<6;i++) yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            for (int i=0;i<6;i++) yield return null;
            Require(!field.Following ? null : "panning did not end following");
            yield return Click(mouse,hud.ControlCenter(Action.Inspect,2),sameFrame:true);
            Require(field.Following && field.SelectedPerson==2 && field.First==first && first.Issued==issued ?
                null : "The portrait did not resume following the inspected soldier");
            Debug.Log($"ZOOM following: a name looks once, I rides along, the wheel zooms on the person ({off:F1} m off), panning ends it; started at {rider}");
            yield return Click(mouse,hud.ControlCenter(Action.Frame));
            Require(!field.Following && field.SelectedPerson<0 && field.First==first && first.Issued==issued &&
                hud.HasPanelControl(Action.Halt,0) && hud.HasPanelControl(Action.Posture,-1)
                ? null : "Back to squad changed the order or failed to restore the commands");

            // A key held across a change of window focus must not keep the view
            // moving: its release may have gone to another app.
            for (int i=0;i<60;i++) yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
            for (int i=0;i<12;i++) yield return null;
            var panning=field.Rig.Focus;
            for (int i=0;i<4;i++) yield return null;
            Require((field.Rig.Focus-panning).magnitude>.05f ? null : "D did not pan the view");
            field.SendMessage("OnApplicationFocus",false);
            field.SendMessage("OnApplicationFocus",true);
            for (int i=0;i<3;i++) yield return null;
            // What the player sees: a fixed point on the ground stays put on screen.
            var mark=field.Rig.Focus.World(game.Map.Natural(field.Rig.Focus));
            Vector2 seen=field.Rig.Lens.WorldToScreenPoint(mark);
            for (int i=0;i<30;i++) yield return null;
            float drift=((Vector2)field.Rig.Lens.WorldToScreenPoint(mark)-seen).magnitude;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            Require(drift<1.5f ? null : $"a key held across a focus change kept the view moving ({drift:F1} px)");
            Debug.Log($"ZOOM focus change: a held key stops panning ({drift:F2} px on screen in half a second)");
            // Reverse just inside each layer transition, then return through
            // the full margin. Freeze the march to isolate the mesh changes.
            using var reversals=DetailFilm.Open(lens,target,"ZoomReversals");
            if (reversals==null) yield break;
            field.Act(Action.Pause);
            var focus=field.View.Anchor(first).Ground();
            foreach (float span in new[]{48f,64f,90f})
            {
                for (int n=0;n<120;n++)
                {
                    float t=n/119f;
                    float offset=-1.5f-2*Mathf.Cos(2*Mathf.PI*t);
                    field.Rig.Frame(focus,span+offset);
                    yield return null;
                    yield return reversals.Record();
                }
            }
            field.Act(Action.Pause);
        }

        // Tries every way found to break the camera or its input, with real
        // Input System events and a stand-in for window focus. After each
        // attempt the view must hold still for 2 s with no input (0.5 px),
        // answer the next wheel notch and key on the very next frame, stay
        // finite and on the map, and take input while the window has focus.
        static IEnumerator CameraBreak(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            var keyboard=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            keyboard.MakeCurrent();
            var alarms=new System.Collections.Generic.List<string>();
            void Listen(string text,string stack,LogType type)
            {
                if (text.StartsWith("Camera watchdog") || text.StartsWith("Camera recovered")) alarms.Add(text);
            }
            Application.logMessageReceived+=Listen;
            FieldGame.FocusOverride=true;
            int passed=0;
            var game=field.Game;
            var middle=game.Map.Size.Center;

            void Need(bool ok,string what) { if (!ok) throw new Exception("Camera check: "+what); }
            void Keys(params UnityEngine.InputSystem.Key[] keys) =>
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(keys));
            void Mouse(Vector2 at,float wheel=0,bool left=false,bool middleButton=false)
            {
                var state=new UnityEngine.InputSystem.LowLevel.MouseState{ position=at, scroll=new Vector2(0,wheel) };
                if (left) state=state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
                if (middleButton) state=state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Middle);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,state);
            }
            // A point on open ground (no HUD under it) near the given one.
            Vector2 Open(Vector2 near)
            {
                for (int r=0;r<500;r+=16)
                for (int k=0;k<8;k++)
                {
                    var p=near+new Vector2(Mathf.Cos(k*Mathf.PI/4),Mathf.Sin(k*Mathf.PI/4))*r;
                    if (p.x<8 || p.y<8 || p.x>lens.pixelWidth-8 || p.y>lens.pixelHeight-8) continue;
                    if (hud.Hit(p,out _).action==Action.Ground) return p;
                }
                throw new Exception($"Camera check: no open ground near {near}: modal {field.Modal}, menu {field.Menu}, winner {field.Game.Winner}, " +
                    $"minimal {field.Minimal}, inset {hud.Inset}, hit {hud.Hit(near,out _).action}");
            }
            Vector2 Centre() => Open(lens.pixelRect.center);
            void Finite(string label)
            {
                var rig=field.Rig;
                var at=rig.Lens.transform.position;
                bool ok=float.IsFinite(rig.Focus.x) && float.IsFinite(rig.Focus.y) && float.IsFinite(rig.Span) &&
                    float.IsFinite(rig.Bearing) && float.IsFinite(at.x) && float.IsFinite(at.y) && float.IsFinite(at.z) &&
                    rig.Focus==game.Map.Size.Clamp(rig.Focus,-rig.FocusSlack) &&
                    rig.Span>=FieldCamera.Closest && rig.Span<=rig.Widest;
                Need(ok,$"{label}: the view broke or left the map (focus {rig.Focus}, span {rig.Span}, bearing {rig.Bearing}, lens {at})");
            }
            // The player's view of a fixed spot on the ground.
            Vector3 Mark(Vector2 screen) { var p=field.Rig.Intersect(screen); return p.World(field.Game.Map.Elevation(p)); }
            Vector2 Seen(Vector3 mark) => field.Rig.Lens.WorldToScreenPoint(mark);
            IEnumerator Frames(int n) { for (int i=0;i<n;i++) yield return null; }
            IEnumerator Away(int frames)
            {
                FieldGame.FocusOverride=false;
                for (int i=0;i<frames;i++) yield return null;
                Need(!field.Live,"controls stayed on without focus");
                Need(field.Away && UnityEngine.Rendering.OnDemandRendering.renderFrameInterval is >1 and <=4,
                    $"behind another app the window drew every {UnityEngine.Rendering.OnDemandRendering.renderFrameInterval} frames");
                FieldGame.FocusOverride=true;
                yield return null;
                Need(!field.Away && UnityEngine.Rendering.OnDemandRendering.renderFrameInterval==1,"focus came back but drawing stayed throttled");
            }
            // The pan key that heads toward the middle of the district.
            UnityEngine.InputSystem.Key Inward() =>
                Vector2.Dot(field.Rig.Right,middle-field.Rig.Focus)>=0 ? UnityEngine.InputSystem.Key.D : UnityEngine.InputSystem.Key.A;
            IEnumerator Calm(string label)
            {
                Keys();
                // The HUD redraws its hit areas a frame after a menu closes.
                yield return null;
                yield return null;
                var here=Centre();
                Mouse(here);
                yield return null;
                var rig=field.Rig;
                Need(field.Live,$"{label}: controls are off in a focused window");
                Need(!rig.Grabbing && !field.Dragging,$"{label}: a drag survived");
                Finite(label);
                var mark=Mark(here);
                var seen=Seen(mark);
                float worst=0;
                // Two seconds of frames, and at least the scroll quiet in real time
                // (frames here run far faster than the clock on the wall).
                float wall=Time.unscaledTime;
                for (int i=0;i<120 || Time.unscaledTime<wall+.3f;i++)
                {
                    yield return null;
                    Finite(label);
                    worst=Mathf.Max(worst,(Seen(mark)-seen).magnitude);
                }
                Need(worst<=.5f,$"{label}: the view drifted {worst:F2} px in 2 s with no input");
                float span=rig.Span;
                Mouse(here,span>20 ? 1 : -1);
                yield return null;
                Need(rig.Span!=span,$"{label}: a wheel notch did nothing on the next frame (span {span:F2})");
                Mouse(here);
                var focus=rig.Focus;
                Keys(Inward());
                yield return null;
                Need((rig.Focus-focus).magnitude>.01f,$"{label}: a pan key did nothing on the next frame");
                Keys();
                yield return null;
                ++passed;
                Debug.Log($"CAMERA {label}: held still to {worst:F2} px over 2 s, answered the next notch and key at once");
            }
            // After a window switch the trackpad tail is swallowed for a moment,
            // never longer: small scroll steps zoom again on every frame.
            IEnumerator TrackpadAlive(string label)
            {
                float since=Time.unscaledTime;
                while (Time.unscaledTime<since+.3f) yield return null;
                var here=Centre();
                for (int i=0;i<6;i++)
                {
                    float span=field.Rig.Span;
                    Mouse(here,-.08f);
                    yield return null;
                    Need(field.Rig.Span>span,$"{label}: a small trackpad step was dropped {Time.unscaledTime-since:F2} s after the switch");
                }
                Mouse(here);
                yield return null;
            }

            // Units to follow and lose.
            while (game.Inbound.Deliveries<2) game.Tick();
            var squads=new System.Collections.Generic.List<Group>();
            for (int n=0;n<3;n++)
            {
                for (int i=0;i<20*600 && game.RecruitError(Role.Line)!=null && game.RecruitError(Role.Line).StartsWith("Need");i++) game.Tick();
                Require(game.Deploy(Role.Line,out var squad));
                squads.Add(squad);
            }
            for (int i=0;i<20*20;i++) game.Tick();
            field.Rig.Center(game.Map.Layout.home,true);
            yield return Frames(10);
            // Put a real counter under the drawer, below the floating map.
            // Layout must keep tracking it without admitting a click or a box.
            bool resumeBattle=!field.Paused;
            if (resumeBattle) field.Act(Action.Pause);
            hud.Fold();
            var covered=squads[0];
            var coveredGround=field.View.Anchor(covered).Ground();
            field.Rig.Frame(coveredGround,80);
            Mouse(new Vector2(8,24));
            yield return Frames(4);
            var scale=field.Prefs.HudScale;
            int originalScale=scale.Selected;
            Vector2 side=default;
            for (int choice=0;choice<scale.Labels.Length;choice++)
            {
                scale.Choose(choice);
                // Only the cards block input. The open space below them is playable terrain.
                hud.ShowOrders(0);
                yield return null;
                Canvas.ForceUpdateCanvases();
                var card=hud.ControlCenter(Action.Blueprint,(int)Works.Depot);
                if (choice==originalScale) side=card;
                hud.Fold();
                field.Rig.Center(field.Rig.Focus+coveredGround-field.Rig.Intersect(card));
                yield return Frames(6);
                Canvas.ForceUpdateCanvases();
                var stable=SteadyField(field);
                Need(hud.CounterScreen(covered.Id,out var plate),"covered counter did not start exposed");
                hud.SetCollapsed(false);
                yield return null;
                Canvas.ForceUpdateCanvases();
                stable("Open drawer at "+scale.Value+"%");
                var under=hud.Hit(plate,out bool fieldLabel);
                Need(!fieldLabel && under.action==Action.Blueprint,
                    $"Counter at {plate} missed the order cards at {scale.Value}% (aim {card}, hit {under})");
                Mouse(Centre(),middleButton:true);
                yield return null;
                Need(field.Rig.Grabbing,"could not start a camera drag clear of the drawer");
                Mouse(plate,1,middleButton:true);
                yield return null;
                stable("Wheel and grab over drawer");
                Need(!field.Rig.Grabbing && hud.CounterTracked(covered.Id) && !hud.CounterShown(covered.Id) &&
                    !hud.CounterOverlaps(covered.Id,lens.pixelRect) && !hud.Exposed(lens.WorldToScreenPoint(field.View.Anchor(covered))),
                    "covered unit remained selectable at "+scale.Value+"%");
                Mouse(plate);
                hud.SetCollapsed(true);
                yield return null;
                Canvas.ForceUpdateCanvases();
                stable("Close drawer");
                Need(hud.CounterShown(covered.Id) && hud.Exposed(lens.WorldToScreenPoint(field.View.Anchor(covered))),
                    "counter stayed covered after close");
            }
            scale.Choose(originalScale);
            // A burst of routine reports cannot bury an alert or leave a stale hit when it expires.
            game.Tick();
            game.OwnDesk.LogAt(game.Ticks-111,"Contact",true,covered.Position);
            int radioSerial=game.OwnDesk.Log[0].Serial;
            for (int i=0;i<4;i++) game.OwnDesk.LogAt(game.Ticks,"Routine");
            yield return null;
            Canvas.ForceUpdateCanvases();
            var radioPoint=hud.ControlCenter(Action.VisitReport,radioSerial);
            Need(!hud.CounterGround(radioPoint) && hud.CounterGround(radioPoint+Vector2.down*(32*hud.Scale)),
                "radio popup covered ground beyond its plate");
            game.Tick();
            yield return null;
            Canvas.ForceUpdateCanvases();
            Need(hud.CounterGround(radioPoint) && !hud.HasPanelControl(Action.VisitReport,radioSerial),
                "silent radio left an invisible hit or hid counters");
            if (resumeBattle) field.Act(Action.Pause);
            field.Rig.Center(game.Map.Layout.home,true);
            yield return Frames(2);
            Debug.Log($"CAMERA frame times: deltaTime {Time.deltaTime:F4}, unscaled {Time.unscaledDeltaTime:F4}");
            yield return Calm("at rest");

            // 0. Momentum. macOS keeps sending scroll for up to a second after the
            // fingers leave a trackpad or Magic Mouse, decaying smoothly, and a
            // Magic Mouse is often slid while it runs. Played at 120 Hz like the
            // player's display. The tail may finish the zoom for a moment, never
            // run on for its whole length, and never slide the view: the ground
            // point under the cursor when the fingers lifted stays put.
            Time.captureFramerate=120;
            var slips=new System.Collections.Generic.List<string>();
            IEnumerator Momentum(string label,float[] fingers,float start,float decay,int every,Vector2 slide)
            {
                var rig=field.Rig;
                // From the opening view each time, well inside both zoom limits.
                rig.Center(game.Map.Layout.home,true);
                yield return Frames(15);
                var at=Open(Centre()+new Vector2(-160,80));
                foreach (float w in fingers) { Mouse(at,w); yield return null; }
                // The fingers lift.
                var mark=Mark(at);
                var lifted=Seen(mark);
                float span=rig.Span, pan=0;
                var pose=(rig.Focus,rig.Span);
                int frames=0, moving=0;
                for (float w=start;Mathf.Abs(w)>=.005f || frames%every!=0;frames++)
                {
                    bool send=frames%every==0;
                    Mouse(at+slide*Mathf.Min(1,frames/60f),send ? w : 0);
                    if (send) w*=decay;
                    yield return null;
                    if (!(rig.Focus,rig.Span).Equals(pose)) moving=frames+1;
                    pose=(rig.Focus,rig.Span);
                    pan=Mathf.Max(pan,(Seen(mark)-lifted).magnitude);
                }
                int tail=frames;
                Mouse(at+slide);
                for (int i=0;i<30;i++,frames++)
                {
                    yield return null;
                    if (!(rig.Focus,rig.Span).Equals(pose)) moving=frames+1;
                    pose=(rig.Focus,rig.Span);
                    pan=Mathf.Max(pan,(Seen(mark)-lifted).magnitude);
                }
                float more=100*(1-rig.Span/span);
                Debug.Log($"CAMERA momentum {label}: after the fingers lifted the view moved for {moving/120f:F2} s of a {tail/120f:F2} s tail, " +
                    $"zoomed {more:F1}% further and slid the lifted point {pan:F1} px ({lens.pixelWidth}x{lens.pixelHeight})");
                if (pan>2) slips.Add($"{label}: the tail slid the view {pan:F1} px");
                if (moving>36) slips.Add($"{label}: the tail kept the view moving for {moving/120f:F2} s");
            }
            yield return Momentum("trackpad flick, cursor still",new[]{.04f,.08f,.12f,.16f,.2f,.24f,.27f,.3f,.3f,.29f},.28f,.955f,1,Vector2.zero);
            yield return Momentum("Magic Mouse flick, mouse slid 420 px",new[]{.2f,.24f,.21f,.25f,.22f,.23f,.2f,.22f},.21f,.965f,1,new Vector2(400,-120));
            yield return Momentum("trackpad, tail events at 60 Hz, cursor slid 360 px",new[]{-.1f,-.15f,-.2f,-.18f,-.22f,-.2f},-.2f,.93f,2,new Vector2(-300,200));
            {
                // Slow deliberate scrolling at 120 Hz: uneven small steps with gaps.
                field.Rig.Center(game.Map.Layout.home,true);
                yield return Frames(15);
                var at=Centre();
                float[] slow={.012f,0,.008f,.015f,0,.01f,.006f,.018f,0,.009f,.011f,0};
                int slowDead=0, sent=0;
                for (int i=0;i<144;i++)
                {
                    float w=slow[i%slow.Length], span=field.Rig.Span;
                    Mouse(at,w);
                    yield return null;
                    if (w==0) continue;
                    ++sent;
                    if (field.Rig.Span==span) ++slowDead;
                }
                Debug.Log($"CAMERA momentum slow deliberate scroll at 120 Hz: {sent-slowDead} of {sent} small steps zoomed");
                if (slowDead>0) slips.Add($"{slowDead} of {sent} slow deliberate trackpad steps did not zoom");
            }
            Need(slips.Count==0,"momentum: "+string.Join(" | ",slips));
            Time.captureFramerate=60;
            yield return Calm("momentum tails");

            // 1. Focus lost mid-drag (middle button), then with Option and the left
            // button. The releases go to another app; Option must not stay held.
            var a=Centre();
            var b=Open(a+new Vector2(140,70));
            Mouse(a);
            yield return null;
            Mouse(a,0,false,true);
            yield return null;
            for (int i=1;i<=8;i++) { Mouse(Vector2.Lerp(a,b,i/8f),0,false,true); yield return null; }
            Need(field.Rig.Grabbing,"a middle drag did not grab the ground");
            FieldGame.FocusOverride=false;
            for (int i=0;i<10;i++) { Mouse(b+new Vector2(i*9,0),0,false,true); yield return null; }
            FieldGame.FocusOverride=true;
            yield return null;
            var heldView=SteadyField(field);
            Mouse(a,middleButton:true);
            yield return null;
            Mouse(b,middleButton:true);
            yield return null;
            Need(!field.Rig.Grabbing,"held middle button restarted a drag after refocus");
            heldView("Held middle button on refocus");
            Mouse(a);
            yield return null;
            Mouse(a,middleButton:true);
            yield return null;
            Need(field.Rig.Grabbing,"fresh middle press after refocus did not grab");
            // This time the button is released elsewhere without another mouse report.
            yield return Away(2);
            Need(!field.Rig.Grabbing && !mouse.middleButton.isPressed,"a drag survived a window switch");
            yield return Calm("focus lost mid-drag");
            Keys(UnityEngine.InputSystem.Key.LeftAlt);
            Mouse(a);
            yield return null;
            Mouse(a,0,true);
            yield return null;
            for (int i=1;i<=6;i++) { Mouse(Vector2.Lerp(a,b,i/6f),0,true); yield return null; }
            Need(field.Rig.Grabbing,"an Option drag did not grab the ground");
            yield return Away(8);
            Need(!keyboard.altKey.isPressed && !mouse.leftButton.isPressed,"Option or the button stayed held after a window switch");
            Mouse(a);
            yield return null;
            Mouse(a,0,true);
            yield return null;
            Need(!field.Rig.Grabbing && field.Dragging,"after a switch a plain click still dragged the camera");
            Mouse(a);
            yield return null;
            yield return Calm("focus lost mid Option drag");

            // 2. Focus lost mid-zoom: a trackpad stream runs on through the switch
            // and its momentum tail lands after it.
            var spot=Centre();
            float before=field.Rig.Span;
            for (int i=0;i<10;i++) { Mouse(spot,.3f); yield return null; }
            Need(field.Rig.Span<before,"a trackpad stream did not zoom");
            FieldGame.FocusOverride=false;
            for (int i=0;i<6;i++) { Mouse(spot,.3f); yield return null; }
            FieldGame.FocusOverride=true;
            for (float w=.25f;w>.004f;w*=.8f) { Mouse(spot,w); yield return null; }
            yield return TrackpadAlive("focus lost mid-zoom");
            yield return Calm("focus lost mid-zoom");

            // 3. Focus lost mid-glide.
            field.Act(Action.Enemy);
            yield return Frames(3);
            yield return Away(10);
            yield return Calm("focus lost mid-glide");

            // 4. Focus lost while following someone at 4x.
            var rider=squads[0];
            field.Selection.Clear();
            field.Selection.Add(rider);
            field.Act(Action.Speed);
            field.Act(Action.Inspect,0);
            game.Move(rider,rider.Position+new Vector2(30,10));
            yield return Frames(60);
            Need(field.Following && field.Fast,"I did not ride along at 4x");
            yield return Away(10);
            Need(!field.Following,"following survived a window switch");
            field.Act(Action.Speed);
            yield return Calm("focus lost mid-follow at 4x");

            // 5. A key let go while Command is down: macOS may never deliver the
            // release, so the key reads held. It must stop when Command comes up,
            // and the watchdog must notice the ignored key within a second or two.
            var d=UnityEngine.InputSystem.Key.D;
            Keys(Inward());
            yield return Frames(10);
            var pan=Inward()==d ? d : UnityEngine.InputSystem.Key.A;
            Keys(pan,UnityEngine.InputSystem.Key.LeftMeta);
            yield return Frames(5);
            Keys(pan);
            yield return null;
            var stuck=field.Rig.Focus;
            float clock=Time.realtimeSinceStartup;
            for (int i=0;i<150 || Time.realtimeSinceStartup<clock+2.2f;i++) yield return null;
            Need(field.Rig.Focus==stuck,"a key whose release was lost under Command kept panning");
            Need(field.Rig.Alarm!=null && field.Rig.Alarm.StartsWith("ignored"),"the watchdog missed a held key the camera ignored");
            yield return Calm("key release lost under Command");

            // 6. Command-Tab with keys and buttons held; the releases go to the switcher.
            Keys(UnityEngine.InputSystem.Key.W,Inward(),UnityEngine.InputSystem.Key.LeftShift);
            Mouse(a,0,true);
            yield return Frames(10);
            Keys(UnityEngine.InputSystem.Key.W,Inward(),UnityEngine.InputSystem.Key.LeftShift,UnityEngine.InputSystem.Key.LeftMeta);
            yield return null;
            Keys(UnityEngine.InputSystem.Key.W,Inward(),UnityEngine.InputSystem.Key.LeftShift,UnityEngine.InputSystem.Key.LeftMeta,UnityEngine.InputSystem.Key.Tab);
            yield return null;
            Need(!field.Dragging,"Command-Tab left a box drag running");
            yield return Away(20);
            Need(!keyboard.anyKey.isPressed && !mouse.leftButton.isPressed,"keys or buttons stayed held after Command-Tab");
            yield return Calm("Command-Tab with keys and a button held");
            // Control-Tab without leaving the window: the held key waits for a fresh press.
            pan=Inward();
            Keys(pan);
            yield return Frames(5);
            Keys(pan,UnityEngine.InputSystem.Key.LeftCtrl);
            yield return null;
            Keys(pan,UnityEngine.InputSystem.Key.LeftCtrl,UnityEngine.InputSystem.Key.Tab);
            yield return null;
            Keys(pan);
            yield return null;
            stuck=field.Rig.Focus;
            yield return Frames(30);
            Need(field.Rig.Focus==stuck,"a key held through Control-Tab kept panning");
            yield return Calm("Control-Tab with a key held");
            // A Tab that reads held (its release went elsewhere) must not switch the
            // controls off when Option is held for a camera drag.
            Keys(UnityEngine.InputSystem.Key.Tab);
            yield return null;
            Keys(UnityEngine.InputSystem.Key.Tab,UnityEngine.InputSystem.Key.LeftAlt);
            Mouse(a);
            yield return null;
            Mouse(a,0,true);
            yield return null;
            Mouse(b,0,true);
            yield return null;
            Need(field.Live && field.Rig.Grabbing,"a stuck Tab with Option held switched the camera off");
            Mouse(b);
            yield return Calm("Option drag with a stuck Tab");

            // 7. Trackpad streams: a fast stream, a momentum tail and a slow stream
            // all zoom on every frame over the field; over the panel none of it
            // zooms, and the tail carried onto the field is quiet only briefly.
            field.Rig.Center(game.Map.Layout.home,true);
            yield return null;
            spot=Centre();
            int dead=0, steps=0;
            IEnumerator Stream(float wheel)
            {
                float span=field.Rig.Span;
                Mouse(spot,wheel);
                yield return null;
                ++steps;
                if (field.Rig.Span==span) ++dead;
            }
            for (int i=0;i<40;i++) yield return Stream(.1f);
            // The momentum tail finishes the zoom briefly, then stops (see case 0).
            int before7=dead, tailSteps=0;
            for (float w=.1f;w>.006f;w*=.9f,tailSteps++) yield return Stream(w);
            int tailZoomed=tailSteps-(dead-before7);
            dead=before7;
            steps-=tailSteps;
            for (int i=0;i<60;i++) yield return Stream(-.02f);
            Need(dead==0,$"{dead} of {steps} deliberate trackpad steps over the field did not zoom");
            Need(tailZoomed<=6+13,$"a momentum tail zoomed on {tailZoomed} of {tailSteps} frames");
            yield return Calm("trackpad stream with a momentum tail");
            // Deliver the shortcut, drag movement and wheel notch together, before
            // the canvas has had a frame to put the new panel under the pointer.
            foreach (var (key,page) in new[] {
                (UnityEngine.InputSystem.Key.R,Action.Recruit),(UnityEngine.InputSystem.Key.Z,Action.Build),
                (UnityEngine.InputSystem.Key.L,Action.Traffic),
                (UnityEngine.InputSystem.Key.M,Action.Chart) })
            {
                var at=page==Action.Chart ? spot : side;
                Need(hud.Hit(at,out bool label).action==Action.Ground || label,$"{key} started over a panel");
                Mouse(spot,middleButton:true);
                yield return null;
                Need(field.Rig.Grabbing,$"could not grab the field before {key}");
                var focus=field.Rig.Focus;
                before=field.Rig.Span;
                Keys(key);
                Mouse(at,1,middleButton:true);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Need(hud.OpenPanel==page && hud.Hit(at,out label).action!=Action.Ground && !label &&
                    !field.Rig.Grabbing && field.Rig.Focus==focus && field.Rig.Span==before &&
                    field.Rig.Wheel==WheelKind.Swallowed,$"{key} let a drag or wheel through the opening panel");
                Keys();
                Mouse(spot);
                hud.Fold();
                yield return null;
            }
            Keys(UnityEngine.InputSystem.Key.Z);
            Mouse(spot,1);
            yield return null;
            Need(hud.OpenPanel==Action.Build && field.Rig.AppliedWheel!=0,"build shortcut blocked zoom beside the drawer");
            Keys();
            Mouse(spot);
            yield return null;
            var panel=hud.ControlCenter(Action.Blueprint,(int)Works.Depot);
            Need(hud.Hit(panel,out _).action!=Action.Ground,"no panel at the sidebar point");
            before=field.Rig.Span;
            for (int i=0;i<20;i++) { Mouse(panel,.2f); yield return null; }
            Need(field.Rig.Span==before,"scrolling over a panel zoomed the field");
            Mouse(spot,-.02f);
            yield return null;
            Need(field.Rig.Span>before,"reversing off a panel swallowed the first field zoom");
            Mouse(panel,.2f);
            yield return null;
            for (float w=.15f;w>.004f;w*=.8f) { Mouse(spot,w); yield return null; }
            yield return TrackpadAlive("tail carried off a panel");
            yield return Calm("trackpad tail carried off a panel");

            // 8. Scrolling during a glide stops the glide and zooms by one notch.
            field.Act(Action.Enemy);
            yield return Frames(3);
            before=field.Rig.Span;
            Mouse(spot,1);
            yield return null;
            Need(Mathf.Abs(field.Rig.Span/before-Mathf.Exp(-.18f))<.01f,$"a notch during a glide zoomed {field.Rig.Span/before:F3}");
            yield return Calm("scroll during a glide");

            // 9. Zoom to both limits at the corners of the district, and pan into an edge.
            foreach (var corner in new[]{ Vector2.zero,new Vector2(game.Map.Size.Width,game.Map.Size.Height),new Vector2(0,game.Map.Size.Height) })
            {
                field.Rig.Center(corner);
                yield return null;
                var at=Open(new Vector2(lens.pixelWidth*.15f,lens.pixelHeight*.2f));
                for (int i=0;i<30;i++) { Mouse(at,3); yield return null; Finite("zoom in at a corner"); }
                Need(field.Rig.Span==FieldCamera.Closest,$"zoom stopped short of the closest view ({field.Rig.Span:F2})");
                at=Open(new Vector2(lens.pixelWidth*.6f,lens.pixelHeight*.85f));
                for (int i=0;i<40;i++) { Mouse(at,-3); yield return null; Finite("zoom out at a corner"); }
                float widest=field.Rig.Span;
                Need(widest==field.Rig.Widest,$"zoom stopped short of the full district ({widest:F2} of {field.Rig.Widest:F2})");
                for (int i=0;i<5;i++) { Mouse(at,-3); yield return null; }
                Need(field.Rig.Span==widest,"zoom passed the widest view");
                Mouse(at);
                yield return Calm($"zoom limits at {corner}");
            }
            field.Rig.Center(new Vector2(game.Map.Size.Width,game.Map.Size.Height*.5f),true);
            var outward=Inward()==d ? UnityEngine.InputSystem.Key.A : d;
            Keys(outward,UnityEngine.InputSystem.Key.LeftShift);
            yield return Frames(90);
            Finite("pan into an edge");
            yield return Calm("pan into an edge");

            // 10. Rotation while zooming and dragging: the keys take over from the drag.
            field.Rig.Center(middle,true);
            yield return null;
            spot=Centre();
            float bearing=field.Rig.Bearing;
            before=field.Rig.Span;
            Mouse(spot,0,false,true);
            yield return null;
            for (int i=0;i<30;i++)
            {
                Keys(UnityEngine.InputSystem.Key.E);
                Mouse(spot+new Vector2(i*5,i*2),.3f,false,true);
                yield return null;
            }
            Need(field.Rig.Bearing!=bearing && field.Rig.Span<before,"rotation and zoom fought a drag");
            Keys(UnityEngine.InputSystem.Key.Q);
            for (int i=0;i<10;i++) { Mouse(spot,-.3f,false,true); yield return null; }
            Mouse(spot);
            yield return Calm("rotate while zooming and dragging");

            // 11. Minimap drags, one across a window switch, one ended by a pan key.
            var chart=Vector2.zero;
            for (float x=0;x<lens.pixelWidth && chart==Vector2.zero;x+=12)
            for (float y=0;y<lens.pixelHeight;y+=12)
            {
                var p=new Vector2(x,y);
                if (hud.OverChart(p) && hud.Hit(p,out _).action==Action.Map) { chart=p; break; }
            }
            Need(chart!=Vector2.zero,"no minimap found");
            Mouse(chart);
            yield return null;
            Mouse(chart,0,true);
            yield return null;
            var centred=field.Rig.Focus;
            for (int i=1;i<=5;i++) { Mouse(chart+new Vector2(i*3,i*2),0,true); yield return null; }
            Need(field.Rig.Focus!=centred,"a minimap drag did not move the view");
            yield return Away(6);
            yield return Calm("focus lost mid minimap drag");
            Mouse(chart);
            yield return null;
            Mouse(chart,0,true);
            yield return Frames(3);
            Keys(Inward());
            Mouse(chart+new Vector2(6,6),0,true);
            yield return Frames(2);
            Keys();
            yield return null;
            centred=field.Rig.Focus;
            for (int i=1;i<=5;i++) { Mouse(chart+new Vector2(6+i*3,6),0,true); yield return null; }
            Need(field.Rig.Focus==centred,"a minimap drag went on after a pan key ended it");
            Mouse(chart);
            yield return Calm("minimap drag ended by a pan key");
            Mouse(chart,0,true);
            yield return null;
            Need(field.DraggingMap,"minimap did not capture a fresh press");
            var mapView=SteadyField(field);
            Mouse(hud.ControlCenter(Action.Menu),0,true);
            yield return null;
            Mouse(chart+new Vector2(6,6),0,true);
            yield return null;
            Need(!field.DraggingMap,"returning over the minimap resumed a cancelled drag");
            mapView("Minimap drag crossed the menu");
            Mouse(chart);
            yield return null;

            // 12. Following someone who dies, then someone whose unit is wiped out.
            foreach (bool wholeUnit in new[]{ false,true })
            {
                var squad=squads[wholeUnit ? 2 : 1];
                field.Selection.Clear();
                field.Selection.Add(squad);
                field.Act(Action.Inspect,0);
                yield return Frames(40);
                Need(field.Following,"I did not ride along");
                field.Act(Action.Traffic);
                yield return null;
                Need(hud.Dispatches && field.Following,"opening the log interrupted the ride");
                Section unit=null;
                foreach (var s in game.Sections(1)) if (s.Id==squad.Id) unit=s;
                Need(unit!=null,"no section behind "+squad.Call);
                foreach (var person in wholeUnit ? unit.People : new[]{ unit.People[0] })
                    if (person.Health!=Condition.Dead) person.ResolveInjury(game.Map,true,0);
                // The player learns of it by report, as in play.
                for (int i=0;i<20*30 && squad.People[0].Condition!=Condition.Dead;i++) game.Tick();
                Need(squad.People[0].Condition==Condition.Dead,"the death was never reported");
                if (wholeUnit) for (int i=0;i<20*90 && !squad.Archived(game.Ticks);i++) game.Tick();
                if (wholeUnit) Need(squad.Archived(game.Ticks),"the wiped-out unit was never archived");
                yield return Frames(3);
                Need(!field.Following,wholeUnit ? "following survived the unit's loss" : "following survived the person's death");
                Need(hud.Dispatches,"loss of the followed person closed the log");
                field.Act(Action.Traffic);
                // Calm waits in wall time. A fast player can replace the fallen leader and hand
                // command back to the new recruit before we inspect the original vacancy.
                int leader=squad.LeaderSlot, vacancy=squad.Reports[0].Key;
                bool holdVacancy=!wholeUnit && !field.Paused;
                if (!wholeUnit)
                {
                    Need(leader!=0 && squad.Reports[leader].CanFollow && squad.Reports[0].Condition==Condition.Dead,
                        $"missing reported handover at {game.Ticks}, leader {leader}, member {vacancy} {squad.Reports[0].Condition}");
                    if (holdVacancy) field.Act(Action.Pause);
                }
                // Measure the stop before selecting the squad starts a new camera glide.
                yield return Calm(wholeUnit ? "followed unit destroyed" : "followed person died");
                if (!wholeUnit)
                {
                    Need(squad.LeaderSlot==leader && squad.Reports[0].Key==vacancy && !squad.Reports[0].CanFollow,
                        $"changed handover during pause at {game.Ticks}, leader {squad.LeaderSlot}, slot 0 {squad.Reports[0].Key}");
                    Need(!hud.HasPanelControl(Action.Inspect,0),"A fallen soldier's portrait still offered Follow");
                    field.Act(Action.Group,squad.Id);
                    if (!hud.UnitDetails) field.Act(Action.ToggleUnit);
                    yield return Frames(3);
                    yield return Click(mouse,hud.ControlCenter(Action.Inspect,leader));
                    Need(field.Following && field.SelectedPerson==leader,"Follow missed the new leader");
                    field.Act(Action.Group,squad.Id);
                    Keys(UnityEngine.InputSystem.Key.I);
                    yield return null;
                    Keys();
                    yield return null;
                    Need(field.Following && field.SelectedPerson==leader,"I missed the new leader");
                    int count=0;
                    for (int n=0;n<squad.Reports.Length;n++) if (squad.Reports[n].CanFollow) ++count;
                    for (int n=1;n<=count;n++)
                    {
                        Keys(UnityEngine.InputSystem.Key.I);
                        yield return null;
                        Keys();
                        yield return null;
                        Need(field.Following && field.SelectedPerson!=0 && (field.SelectedPerson==leader)==(n==count),
                            "I lost the squad or cycled through a vacancy");
                    }
                    Debug.Log($"CAMERA Follow and I picked slot {leader} after handover and cycled {count} people");
                    field.Act(Action.Group,squad.Id);
                    Need(!field.Following,"returning to the squad did not end Follow");
                    if (hud.UnitDetails) field.Act(Action.ToggleUnit);
                    if (holdVacancy) field.Act(Action.Pause);
                }
            }

            // 13. Menus opened mid-gesture.
            spot=Centre();
            Mouse(spot,0,false,true);
            yield return null;
            var beforeDragMenu=SteadyField(field);
            Mouse(spot+new Vector2(20,0),0,false,true);
            Keys(UnityEngine.InputSystem.Key.F1);
            yield return Frames(2);
            beforeDragMenu("Guide opened mid-drag");
            Need(field.Modal && !field.Live && !field.Rig.Grabbing,"the guide opened over a live drag");
            centred=field.Rig.Focus;
            for (int i=0;i<10;i++) { Mouse(spot+new Vector2(40+i*8,0),.4f,false,true); yield return null; }
            Need(field.Rig.Focus==centred,"the camera moved under a menu");
            Keys();
            yield return null;
            Keys(UnityEngine.InputSystem.Key.F1);
            yield return null;
            Mouse(spot);
            yield return Calm("guide opened mid-drag");
            pan=Inward();
            Keys(pan);
            yield return Frames(5);
            Keys(pan,UnityEngine.InputSystem.Key.F1);
            yield return Frames(2);
            Keys(pan);
            yield return Frames(2);
            Keys(pan,UnityEngine.InputSystem.Key.F1);
            yield return Frames(2);
            Keys(pan);
            Need(!field.Modal,"F1 did not close the guide");
            stuck=field.Rig.Focus;
            yield return Frames(20);
            Need(field.Rig.Focus==stuck,"a key held across the guide panned once it closed");
            yield return Calm("key held across the guide");
            var beforeGuide=SteadyField(field);
            yield return PressKey(UnityEngine.InputSystem.Key.F1);
            Keys(pan);
            yield return null;
            Keys(pan,UnityEngine.InputSystem.Key.Escape);
            yield return null;
            Keys(pan);
            yield return null;
            Need(!field.Modal,"Escape did not leave the guide");
            beforeGuide("Pan first pressed in the guide");
            Keys();
            yield return null;
            Keys(pan);
            yield return null;
            Need(field.Rig.Steered,"A fresh pan after the guide was ignored");
            Keys();
            yield return null;
            Mouse(spot);
            yield return null;
            Mouse(spot,0,true);
            yield return null;
            Mouse(spot+new Vector2(60,40),0,true);
            yield return null;
            Need(field.Dragging,"no box drag to interrupt");
            field.Act(Action.Restart);
            yield return Frames(2);
            field.Act(Action.Back);
            yield return null;
            Need(!field.Dragging,"a box drag survived the restart question");
            Mouse(spot+new Vector2(60,40));
            yield return Calm("restart question mid box drag");

            // 14. Window size changes and a full-screen switch while scrolling and dragging.
            var shapes=new[]{ CaptureBuffer(1000,900),CaptureBuffer(1920,1080) };
            foreach (var shape in shapes)
            {
                hud.SetCollapsed(false);
                CaptureTarget(lens,shape);
                yield return Frames(2);
                var resized=SteadyField(field);
                hud.SetCollapsed(true);
                yield return null;
                resized("Close after resize");
                hud.SetCollapsed(false);
                yield return Frames(2);
                resized("Reopen after resize");
                spot=Centre();
                Mouse(spot,0,false,true);
                yield return null;
                for (int i=0;i<6;i++) { Mouse(spot+new Vector2(i*7,i*3),.2f,false,true); yield return null; }
                Mouse(spot);
                yield return Calm($"window {shape.width}x{shape.height}");
            }
            spot=Centre();
            Mouse(spot,0,false,true);
            yield return null;
            lens.rect=new Rect(0,0,0,0);
            for (int i=0;i<5;i++) { Mouse(spot+new Vector2(i*9,0),.5f,false,true); yield return null; }
            field.SendMessage("OnApplicationFocus",true);
            lens.rect=new Rect(0,0,1,1);
            CaptureTarget(lens,target);
            Mouse(spot);
            yield return null;
            foreach (var shape in shapes) shape.Release();
            yield return Calm("full-screen switch");

            // 15. Very long and very short frames, and a stopped clock.
            pan=Inward();
            Keys(pan);
            Time.captureFramerate=2;
            for (int i=0;i<6;i++)
            {
                var from=field.Rig.Focus;
                Mouse(spot,.3f);
                yield return null;
                Finite("half-second frames");
                Need((field.Rig.Focus-from).magnitude<(field.Rig.Span*1.12f+5)*1.74f/20,"a long frame replayed the stall");
            }
            Time.captureFramerate=0;
            System.Threading.Thread.Sleep(500);
            yield return null;
            Finite("a real half-second stall");
            Time.captureFramerate=1000;
            for (int i=0;i<30;i++) { Mouse(spot,.05f); yield return null; Finite("millisecond frames"); }
            Time.captureFramerate=60;
            Keys();
            Mouse(spot);
            yield return Calm("long and short frames");

            // 16. The battle ends mid-drag with a key held; Enter starts again and
            // the held key waits for a fresh press on the new field.
            pan=Inward();
            Keys(pan);
            Mouse(spot,0,false,true);
            yield return null;
            Mouse(spot+new Vector2(30,0),0,false,true);
            var beforeReport=SteadyField(field);
            game.DeclareWinner(1);
            yield return Frames(3);
            beforeReport("Victory report while steering");
            Need(field.Modal && !field.Live && !field.Rig.Grabbing,"the end of the battle left a gesture live");
            Keys(pan,UnityEngine.InputSystem.Key.Enter);
            yield return Frames(2);
            Keys(pan);
            while (field.Menu==Panel.Loading) yield return null;
            Need(field.Game!=game && !field.Modal,"Enter did not start a new battle");
            stuck=field.Rig.Focus;
            yield return Frames(20);
            Need(field.Rig.Focus==stuck,"a key held through the end screen panned the new field");
            Mouse(spot);
            yield return Calm("end of battle mid-drag");

            Application.logMessageReceived-=Listen;
            FieldGame.FocusOverride=null;
            var wrong=alarms.FindAll(t => !t.Contains("ignored 1 s"));
            Need(wrong.Count==0,"unexpected camera alarms: "+string.Join(" | ",wrong));
            Debug.Log($"CAMERA all {passed} break attempts held; watchdog lines: {alarms.Count} (expected: the ignored key under Command)");
        }

        static void Point(UnityEngine.InputSystem.Mouse mouse,Vector2 at,float wheel = 0,bool left = false,bool middle = false,bool right = false)
        {
            var state=new UnityEngine.InputSystem.LowLevel.MouseState{ position=at, scroll=new Vector2(0,wheel) };
            if (left) state=state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
            if (middle) state=state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Middle);
            if (right) state=state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,state);
        }

        static void PressRight(UnityEngine.InputSystem.Mouse mouse,Vector2 at) => Point(mouse,at,right:true);

        internal static IEnumerator RefocusRight(FieldGame field,UnityEngine.InputSystem.Mouse mouse,Vector2 at)
        {
            var focus=FieldGame.FocusOverride;
            try
            {
                FieldGame.FocusOverride=false;
                yield return null;
                // The mouse reports the held button before the window reports focus.
                PressRight(mouse,at);
                yield return null;
            }
            finally { FieldGame.FocusOverride=focus; }
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(field.Pointer==at && !field.Aiming && mouse.rightButton.isPressed ?
                null : "Focus lost the held secondary button or its pointer");
        }

        static IEnumerator SiteOrders(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,
            UnityEngine.InputSystem.Mouse mouse)
        {
            var game=field.Game;
            var f=game.Own;
            if (!field.Paused) field.Act(Action.Pause);
            hud.Fold();
            var home=f.Sites[0];
            var forward=game.Prebuild(Works.ForwardBase);
            Require(forward?.Run!=null ? null : "Missing second supply base");
            const int truck=(int)Role.Hauler;
            IEnumerator Open(Site site,bool left=false)
            {
                field.Rig.Frame(site.Position-field.Rig.Right*(left?28*lens.aspect*.31f:0),28);
                Point(mouse,new Vector2(8,24));
                for (int i=0;i<8;i++) yield return null;
                var steady=SteadyField(field);
                int id=f.Sites.IndexOf(site);
                var depot=f.Depot;
                var rally=game.OpenField(Vector2.right,district:true);
                Require(game.SetRally(rally) ? null : "Could not set an arrival point");
                yield return Click(mouse,hud.ControlCenter(Action.Base,id));
                Require(hud.OpenPanel==Action.Base && hud.Station==site && f.Depot==depot &&
                    game.HasRally && game.Rally==rally && hud.Inset==0 ? null : "Base inspection changed deployment");
                if (site!=depot)
                {
                    if (site==forward)
                    {
                        var previous=f.Queue[^1];
                        int count=f.Queue.Count, people=f.Personnel;
                        float balance=f.Supplies;
                        yield return Click(mouse,hud.ControlCenter(Action.AddSupplyTruck,id));
                        Require(f.Queue.Count==count+1 && f.Queue[^1].Source==home && f.Queue[^1].Destination==forward &&
                            f.Depot==depot && game.HasRally && game.Rally==rally ? null : "Supplying a base changed deployment or missed its route");
                        yield return CancelRow(Action.AddSupplyTruck,id);
                        Require(f.Queue.Count==count && f.Queue[^1]==previous && f.Supplies==balance && f.Personnel==people ?
                            null : "Supply refund cancelled a manual truck or kept its cost");
                    }
                    yield return Click(mouse,hud.ControlCenter(Action.Muster,id));
                    Require(f.Depot==site && !game.HasRally ? null : "Explicit muster did not switch the base and clear rally");
                }
                else game.ClearRally();
                steady(site.Name);
                var row=hud.ControlCenter(Action.Buy,truck);
                Require((row.x<lens.pixelWidth*.5f)==left && !hud.Exposed(new Vector3(row.x,row.y,1)) ?
                    null : "Station orders did not block the expected edge");
                Require(hud.HasPanelControl(Action.Fleet,truck)==(site==home) ? null : "Convoy offered at the wrong base");
            }
            IEnumerator CancelRow(Action row,int id=truck)
            {
                var at=hud.ControlCenter(row,id);
                PressRight(mouse,at);
                yield return null;
                Point(mouse,at);
                yield return null;
            }
            yield return Open(home);
            var truckButton=hud.ControlCenter(Action.Buy,truck);
            field.Rig.Frame(home.Position+Vector2.right*9,19);
            yield return null;
            Require(hud.ControlCenter(Action.Buy,truck)==truckButton ? null : "Panning moved base purchases");
            field.Rig.Frame(home.Position,28);
            yield return null;
            var supplies=f.Supplies;
            int staff=f.Personnel, fleet=game.Inbound.Fleet, interval=game.Inbound.Interval;
            var convoy=f.Queue.Single();
            Require(convoy.Fleet ? null : "Expected the main convoy on order");
            yield return CancelRow(Action.Fleet);
            Require(f.Queue.Count==0 && f.Supplies==supplies+convoy.Cost && f.Personnel==staff+convoy.Staff ?
                null : "Convoy refund did not restore its cost");
            Save(lens,target,"SiteMuster");
            yield return Click(mouse,hud.ControlCenter(Action.Fleet,truck));
            Require(f.Queue.Count==1 && f.Queue[0].Fleet && f.Queue[0].Source==home &&
                f.Supplies==supplies && f.Personnel==staff ? null : "Convoy and field truck orders were mixed");
            Point(mouse,hud.ControlCenter(Action.Buy,truck));
            yield return null;
            Save(lens,target,"SiteMain");
            yield return CompactStation(lens,"SiteMainNarrow",Action.Buy,truck);
            // Refunding at home must leave the newer truck at another base intact.
            yield return Click(mouse,hud.ControlCenter(Action.Buy,truck));
            Require(f.Queue.Count==2 && f.Queue[^1].Source==home && !f.Queue[^1].Fleet &&
                f.Queue[^1].Role==Role.Hauler ? null : "Field truck was not queued at home");
            yield return Escape();
            Require(hud.OpenPanel!=Action.Base && field.Menu==Panel.Field ? null : "Escape did not dismiss the base");
            yield return Open(forward);
            int siteId=f.Sites.IndexOf(forward);
            yield return Click(mouse,hud.ControlCenter(Action.Route,siteId));
            Require(forward.Priority==Urgency.Paused ? null : "Road still active at the forward base");
            Point(mouse,new Vector2(8,24));
            yield return null;
            Save(lens,target,"SitePaused");
            Require(!hud.HasPanelControl(Action.SupplyPost,siteId) && !hud.HasPanelControl(Action.AddSupplyTruck,siteId) &&
                hud.HasPanelControl(Action.MapLayer,(int)MapLayer.Supply) ?
                null : "Paused road still offers dispatch or hides the supply map");
            yield return Click(mouse,hud.ControlCenter(Action.Route,siteId));
            Require(forward.Priority==Urgency.Normal && hud.HasPanelControl(Action.SupplyPost,siteId) &&
                hud.HasPanelControl(Action.AddSupplyTruck,siteId) ?
                null : "Resuming the road did not restore dispatch");
            yield return Click(mouse,hud.ControlCenter(Action.Buy,truck));
            var other=f.Queue[^1];
            Require(f.Queue.Count==3 && other.Source==forward && other.Role==Role.Hauler && !other.Fleet ?
                null : "Field truck went to the wrong base");
            Point(mouse,new Vector2(8,24));
            yield return null;
            Save(lens,target,"SiteForward");
            yield return CompactStation(lens,"SiteForwardNarrow",Action.SupplyPost,siteId,585,338);
            yield return Escape();
            yield return Open(home,left:true);
            yield return CancelRow(Action.Buy);
            Require(f.Queue.Count==2 && f.Queue.Contains(other) && f.Supplies==supplies-other.Cost &&
                f.Personnel==staff-other.Staff ? null : "Refund crossed bases or changed the wrong balance");
            // A co-op partner can switch muster without closing this player's panel.
            yield return Click(mouse,hud.ControlCenter(Action.Buy,truck));
            var local=f.Queue[^1];
            game.SetBase(siteId);
            yield return null;
            yield return posed;
            yield return Click(mouse,hud.ControlCenter(Action.RefundOnly,local.Ticket));
            Require(f.Depot==forward && f.Queue.Count==3 && f.Queue.Contains(local) ?
                null : "Left-click changed an order after muster moved");
            yield return CancelRow(Action.RefundOnly,local.Ticket);
            Require(f.Depot==forward && f.Queue.Count==2 && f.Queue.Contains(other) && f.Supplies==supplies-other.Cost &&
                f.Personnel==staff-other.Staff ? null : "Moved muster prevented a local refund or cancelled the other truck");
            game.SetBase(0);
            int ticks=f.Queue[0].Left;
            for (int i=0;i<ticks;i++) game.Tick();
            Require(game.Inbound.Fleet==fleet+1 && game.Inbound.Interval<interval ?
                null : "Convoy never entered service");
            Point(mouse,new Vector2(8,24));
            for (int i=0;i<5;i++) yield return null;
            Save(lens,target,"SiteConvoy");
            yield return Click(mouse,hud.ControlCenter(Action.MapLayer,(int)MapLayer.Supply));
            Require(hud.SupplyOpen ? null : "FOB did not open the supply map");
            Save(lens,target,"SiteSupply");

            // Only the shared recruit drawer shows all FOBs. Four busy bases
            // force paired rows on the shortest HUD.
            field.Act(Action.Tab,3);
            f.Supplies=3000;
            f.Personnel=60;
            for (int i=f.Bases;i<4;i++)
                Require(game.Prebuild(Works.ForwardBase)!=null ? null : "No room for paired production rows");
            int capacity=f.Bases*Production.QueueLimit;
            // One convoy upgrade takes a ticket but no field unit slot.
            while (f.Slots<f.Count+capacity-1)
                Require(game.Prebuild(Works.Bunkhouse)!=null ? null : "No room for production housing");
            var orders=new[]{Role.Ambulance,Role.Hauler,f.LightTransport,Role.Hauler};
            // Reserve the last three purchases for clicks in the compact drawer.
            f.Supplies=f.UnitCost(f.LightTransport)+f.UnitCost(Role.Hauler)+game.FleetPrice;
            f.Personnel=Profile.Roster[(int)f.LightTransport].Personnel+Profile.Roster[(int)Role.Hauler].Personnel+Production.ConvoyStaff;
            for (int i=0;i<f.Bases;i++)
            {
                field.Act(Action.CycleBase);
                int depth=f.Depot==home ? Production.QueueLimit-3 : Production.QueueLimit;
                for (int j=f.QueueDepth(f.Depot);j<depth;j++)
                {
                    var role=orders[j%orders.Length];
                    f.Supplies+=f.UnitCost(role);
                    f.Personnel+=Profile.Roster[(int)role].Personnel;
                    Require(game.Enqueue(role));
                }
            }

            var compact=CaptureBuffer(585,338);
            try
            {
                CaptureTarget(lens,compact);
                var bounds=new Rect(0,0,compact.width,compact.height);
                Vector2 Button(Action action,int id)
                {
                    var at=hud.ControlCenter(action,id);
                    Require(bounds.Contains(at) && hud.Hit(at,out bool label)==(action,id) && !label ?
                        null : $"Unreachable compact {action} {id} at {at}");
                    return at;
                }
                int waitingSlots=new FieldHud.ProductionRow(new Rect(0,0,322,78),f.Bases,0).WaitingSlots;
                IEnumerator CaptureQueue(string name)
                {
                    Point(mouse,new Vector2(8,24));
                    yield return null;
                    yield return posed;
                    foreach (var lane in f.Queue.GroupBy(job=>job.Source))
                    {
                        var jobs=lane.ToArray();
                        for (int i=0;i<jobs.Length;i++)
                        {
                            // The final visible control always refunds the newest ticket on that row.
                            if (i<waitingSlots || i==jobs.Length-1) Button(Action.CancelProduction,jobs[i].Ticket);
                            else Require(!hud.HasPanelControl(Action.CancelProduction,jobs[i].Ticket) ?
                                null : "Hidden production ticket still intercepted clicks");
                        }
                    }
                    Save(lens,compact,name);
                }
                yield return null;
                yield return posed;
                yield return Click(mouse,Button(Action.Buy,(int)f.LightTransport));
                int ticket=f.Queue[0].Ticket;
                var cancel=Button(Action.CancelProduction,ticket);
                yield return Click(mouse,Button(Action.Tab,FieldHud.SupportTab));
                yield return Click(mouse,Button(Action.Buy,truck));
                Require(!hud.HasPanelControl(Action.Fleet,truck) && Button(Action.CancelProduction,ticket)==cancel ?
                    null : "Support duplicated the HQ order or moved the queue");
                yield return Click(mouse,Button(Action.Delivery,0));
                yield return Click(mouse,Button(Action.Fleet,truck));
                yield return Click(mouse,Button(Action.Tab,FieldHud.SupportTab));
                Require(f.Supplies==0 && f.Queue.Count==capacity && f.Queue[^3].Role==f.LightTransport &&
                    f.Queue[^2].Role==Role.Hauler && !f.Queue[^2].Fleet && f.Queue[^1].Fleet &&
                    f.Queue[^1].Source==home ? null : $"Compact vehicle or convoy order failed: {field.Message}");
                Button(Action.Buy,truck);
                Require(!hud.HasPanelControl(Action.Fleet,truck) && Button(Action.CancelProduction,ticket)==cancel ?
                    null : "Ordering at HQ moved the queue or restored the convoy card");
                yield return CaptureQueue("SupportQueueShort");
                yield return Click(mouse,Button(Action.Tab,3));
                Button(Action.Buy,(int)f.LightTransport);
                yield return CaptureQueue("GroundQueueShort");

                // The overflow target must pop the last ticket, even with identical trucks ahead of it.
                var last=f.Sites.Last(s=>s.Type==Works.ForwardBase);
                var remove=f.Queue.Last(j=>j.Source==last);
                var earlier=f.Queue.First(j=>j.Source==last && j.Waiting && j.Role==remove.Role);
                var overflow=Button(Action.CancelProduction,remove.Ticket);
                Require(Button(Action.CancelProduction,earlier.Ticket)!=overflow ? null : "Duplicate orders share a refund target");
                var work=f.Queue.Select(j=>(j.Ticket,j.Source,j.Role,j.Fleet,j.Waiting,j.Left));
                var keep=work.Where(item=>item.Ticket!=remove.Ticket).ToArray();
                var before=(f.Supplies,f.Personnel,f.Reserved);
                yield return Click(mouse,overflow);
                Require(work.SequenceEqual(keep) && !hud.HasPanelControl(Action.CancelProduction,remove.Ticket) &&
                    f.Supplies==before.Supplies+remove.Cost && f.Personnel==before.Personnel+remove.Staff &&
                    f.Reserved==before.Reserved-remove.Slots ?
                    null : $"Compact refund changed another order at {last.Name}");
                Require(Button(Action.CancelProduction,ticket)==cancel ? null : "Refund moved another base's queue");
                yield return CaptureQueue("GroundQueueRefund");
                var newest=f.Queue.Last(j=>j.Source==last);
                Require(Button(Action.CancelProduction,newest.Ticket)==overflow ?
                    null : "Compact overflow did not switch to the next ticket");
                Debug.Log($"PRODUCTION 585x338 / {f.Bases} FOBs x {Production.QueueLimit} orders / refunded ticket {remove.Ticket} at {last.Name}");
            }
            finally
            {
                CaptureTarget(lens,target);
                compact.Release();
                Destroy(compact);
            }

            // Both ends of the box are exposed, but the truck in between is
            // behind the station. Releasing folds it before selection resolves.
            hud.Fold();
            var axis=field.Rig.Right;
            var patch=game.OpenField(axis,p=>p.x>95 && p.y>95,district:true);
            var hidden=game.Groups[game.StageCheck(1,Role.Hauler,patch).Id];
            IEnumerator Dock(int side,Vector2 point,float span,bool reveal=false)
            {
                // Put the base on the opposite side of each dock, including narrow captures.
                field.Rig.Frame(home.Position+axis*(side*28*lens.aspect*.31f),28);
                Point(mouse,new Vector2(8,24));
                yield return null;
                yield return posed;
                field.Act(Action.Base,0);
                yield return null;
                yield return posed;
                // The minimap returns over the right dock's centre. The footer
                // uncovers ground on both sides when the station closes.
                var center=reveal ? hud.ControlCenter(Action.MapLayer,(int)MapLayer.Control) : hud.StationCenter;
                Require(hud.Station==home && (center.x-lens.pixelWidth*.5f)*side>0 ? null : "Station opened on the wrong side");
                field.Rig.Frame(point,span);
                field.Rig.Frame(point+(point-field.Rig.Intersect(center)),span);
                yield return null;
                yield return posed;
            }
            foreach (int side in new[]{-1,1})
            {
                yield return Dock(side,patch,80);
                var at=lens.WorldToScreenPoint(field.View.Anchor(hidden));
                Require(hud.Station==home && !hud.Exposed(at) ? null :
                    $"Truck at {at} missed station edge {side}, station {hud.Station?.Name}, lens {lens.pixelRect}");
                var edge=new Vector2(side<0 ? 4 : lens.pixelWidth-4,at.y-48);
                var inside=new Vector2(lens.pixelWidth*.5f,at.y+48);
                yield return Drag(mouse,edge,inside);
                Require(hud.Station==null && !field.Selection.Contains(hidden) ? null : "Box selected through station "+side);
                yield return Drag(mouse,edge,inside);
                Require(field.Selection.Contains(hidden) ? null : "Box missed uncovered truck "+side);
            }

            var visible=game.StageCheck(1,Role.Hauler,field.Rig.Focus);
            foreach (bool open in new[]{true,false})
            {
                hud.SetCollapsed(!open);
                yield return null;
                yield return posed;
                Require(hud.CounterScreen(visible.Id,out var plate) ? null : "Missing exposed truck");
                yield return Click(mouse,plate);
                yield return Click(mouse,plate);
                Require(field.Selection.Contains(game.Groups[visible.Id]) && field.Selection.Contains(hidden)!=open ?
                    null : "Double-click ignored drawer occlusion or recovery");
            }

            var atTeam=game.StageCheck(1,Role.AntiArmor,patch-axis*7);
            var team=game.Groups[atTeam.Id];
            var vehicle=game.StageCheck(-1,Role.IFV,patch+axis*7).Leader;
            game.AdvancePoseClock();
            field.Act(Action.Group,team.Id);
            var beforeRelease=(team.Issued,field.Marker);
            Vector3 VehiclePixel()
            {
                Require(field.View.DisplayedAlpha(vehicle.Key,out var body)>0 && field.View.InSight.Contains(vehicle.Key) ?
                    null : "No visible vehicle behind the panel");
                return lens.WorldToScreenPoint(body+Vector3.up);
            }
            IEnumerator ReleaseOverVehicle()
            {
                var pixel=VehiclePixel();
                Require(hud.LayoutCurrent && hud.Exposed(pixel) && hud.Hit(pixel,out _).action==Action.Ground ?
                    null : $"Vehicle at {pixel} still covered on release by {hud.Hit(pixel,out _)}, current {hud.LayoutCurrent}, lens {lens.pixelRect}");
                Point(mouse,pixel);
                yield return null;
                Require(field.First==team && !field.Aiming && atTeam.ForcedTarget==null &&
                    (team.Issued,field.Marker)==beforeRelease ?
                    null : "Releasing over a vehicle after a layout change issued an order");
            }
            // The foreshortened ground behind the truck still picks its cab.
            // Aim beside the truck and in front of the IFV, including after resize.
            var grass=patch+axis*6-field.Rig.North*5;
            IEnumerator Aim()
            {
                var pixel=lens.WorldToScreenPoint(grass.World(game.Map.Elevation(grass)));
                Require(hud.LayoutCurrent && hud.Exposed(pixel) && hud.Hit(pixel,out _).action==Action.Ground ?
                    null : $"Ground press covered at {pixel} by {hud.Hit(pixel,out _)}");
                PressRight(mouse,pixel);
                yield return null;
                Require(field.Aiming && field.TrenchNeeded==0 && field.Hovered==null && hud.EnemyUnderPointer(out _) is null ?
                    null : $"Fresh ground press did not start a gesture at {pixel}, hover {field.Hovered?.Call}, {field.HoveredStructure?.Name}");
            }
            var scale=field.Prefs.HudScale;
            int previous=scale.Selected;
            var resized=CaptureBuffer(844,390);
            var oldFocus=FieldGame.FocusOverride;
            int oldPage=field.Prefs.Page;
            try
            {
                foreach (var size in new[]{target,resized})
                {
                    CaptureTarget(lens,size);
                    foreach (int side in new[]{-1,1})
                    {
                        yield return Dock(side,vehicle.Position,18,reveal:true);
                        Require(hud.Station==home && !hud.Exposed(VehiclePixel()) ? null : "Vehicle missed station edge "+side);
                        PressRight(mouse,hud.ControlCenter(Action.Back));
                        yield return null;
                        yield return Escape();
                        yield return ReleaseOverVehicle();
                    }
                }
                CaptureTarget(lens,target);
                field.Rig.Frame(patch+axis*4,20);
                yield return null;
                yield return posed;
                // Carry a real scale-button press back through Pause and onto a visible target.
                yield return PressKey(UnityEngine.InputSystem.Key.P);
                Require(field.Mode==Tool.ForceTarget ? null : "Vehicle picker did not open");
                var targeting=SteadyField(field);
                field.Act(Action.Menu);
                field.Act(Action.Options);
                field.Act(Action.SettingsPage,Array.FindIndex(field.Prefs.Pages,p=>p.rows.Contains(scale)));
                yield return null;
                yield return posed;
                int choice=previous==0 ? scale.Labels.Length-1 : 0;
                Point(mouse,hud.ControlCenter(Action.SetPreference,Array.IndexOf(field.Prefs.Rows,scale)*10+choice),left:true);
                yield return null;
                Require(scale.Selected==choice ? null : "Held press did not switch HUD size");
                yield return Escape();
                Require(field.Menu==Panel.Pause ? null : "Held press escaped past Pause");
                var restart=hud.ControlCenter(Action.Restart);
                FieldGame.FocusOverride=false;
                yield return null;
                FieldGame.FocusOverride=oldFocus;
                Point(mouse,restart,left:true);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(field.Menu==Panel.Pause && hud.FocusedMenuAction==Action.Back && hud.ShowsPauseHighlights(Action.Restart) ?
                    null : "Refocus missed or activated the hovered pause link");
                yield return Escape();
                Point(mouse,VehiclePixel(),left:true);
                yield return null;
                yield return ReleaseOverVehicle();
                Require(field.Mode==Tool.ForceTarget ? null : "A held Settings click picked a vehicle");
                targeting("Refocus while targeting");
                yield return Click(mouse,hud.ControlCenter(Action.ForceTarget));
                Require(field.Mode==Tool.Select ? null : "Fresh click after refocus did not close targeting");
                scale.Choose(previous);
                yield return null;
                yield return posed;
                foreach (var panel in new[]{Action.Build,Action.Recruit,Action.Traffic,Action.MapLayer,Action.Menu})
                {
                    var steady=SteadyField(field);
                    Vector2 at=VehiclePixel();
                    yield return Aim();
                    if (panel==Action.MapLayer) field.Act(panel,(int)MapLayer.Supply);
                    else field.Act(panel);
                    yield return null;
                    yield return posed;
                    yield return RefocusRight(field,mouse,panel==Action.Menu ? hud.ControlCenter(Action.Options) : at+Vector2.right);
                    bool open=panel switch
                    {
                        Action.Menu => field.Menu==Panel.Pause && hud.ShowsPauseHighlights(Action.Options),
                        Action.MapLayer => hud.SupplyOpen,
                        _ => hud.OpenPanel==panel
                    };
                    Require(open ? null : $"Refocus closed or activated {panel}");
                    yield return Escape();
                    PressRight(mouse,at);
                    yield return null;
                    Require(!field.Aiming && hud.EnemyUnderPointer(out _)?.Key==vehicle.Key ?
                        null : $"Lost vehicle hover or started an order after {panel}");
                    yield return ReleaseOverVehicle();
                    steady($"Secondary button across {panel}");
                }
                foreach (bool resize in new[]{false,true})
                {
                    yield return Aim();
                    if (resize) CaptureTarget(lens,resized);
                    else scale.Choose(previous==0 ? scale.Labels.Length-1 : 0);
                    // Finish the redraw before Update can see the size mismatch.
                    hud.SetVerticesDirty();
                    Canvas.ForceUpdateCanvases();
                    yield return ReleaseOverVehicle();
                }
                yield return Aim();
                field.Act(Action.Menu);
                yield return Escape();
                yield return ReleaseOverVehicle();
                yield return Aim();
                Point(mouse,field.Pointer);
                yield return null;
                Require(!field.Aiming && team.Issued==beforeRelease.Issued+1 ? null : "Fresh move failed after the menu");
                PressRight(mouse,VehiclePixel());
                yield return null;
                Point(mouse,field.Pointer);
                yield return null;
                Require(!field.Aiming && team.Issued==beforeRelease.Issued+1 &&
                    game.Sections(game.Viewer)[team.Id].ForcedTarget?.Key==vehicle.Key ?
                    null : "Fresh secondary click after refocus missed the IFV or changed the route");
            }
            finally
            {
                FieldGame.FocusOverride=oldFocus;
                field.Prefs.Page=oldPage;
                scale.Choose(previous);
                CaptureTarget(lens,target);
                resized.Release();
                Destroy(resized);
            }
        }

        static IEnumerator ResizeSurvey(FieldGame field,FieldHud hud,UnityEngine.InputSystem.Mouse mouse)
        {
            var lens=field.Rig.Lens;
            var original=lens.targetTexture;
            var compact=CaptureBuffer(844,390);
            var scale=field.Prefs.HudScale;
            int previous=scale.Selected;
            var keys=UnityEngine.InputSystem.Keyboard.current;
            bool air=field.InAir;
            var control=air ? Action.AirStrike : Action.Map;
            int id=air ? field.AirSelection : 0;
            try
            {
                field.Act(Action.Menu);
                field.Act(Action.Options);
                Point(mouse,lens.pixelRect.center,middle:true);
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
                yield return null;
                scale.Choose(air ? 0 : scale.Labels.Length-1);
                field.Act(Action.Back);
                yield return null;
                CaptureTarget(lens,compact);
                field.Act(Action.Back);
                Point(mouse,lens.pixelRect.center,middle:true);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(!field.Modal && (air ? field.InAir : hud.SupplyOpen) && hud.HasPanelControl(control,id) ?
                    null : "Lost the resized survey control");
                if (!air)
                {
                    var center=hud.ControlCenter(Action.Map);
                    Require(Vector2.Distance(center,lens.WorldToScreenPoint(hud.ToMap(center).World(0)))<.01f ?
                        null : "Supply picked a different point on the first resized frame");
                }
                var resized=SteadyField(field);
                Point(mouse,lens.pixelRect.center+Vector2.right*50,middle:true);
                yield return null;
                resized("Held drag and pan after closing resized options");
            }
            finally
            {
                UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
                Point(mouse,Vector2.zero);
                scale.Choose(previous);
                CaptureTarget(lens,original);
                compact.Release();
                Destroy(compact);
            }
            Require(!hud.HasPanelControl(control,id) ? null : "Compact survey control still active before redraw");
            yield return null;
            Canvas.ForceUpdateCanvases();
            Require(hud.HasPanelControl(control,id) ? null : "Survey control did not recover after redraw");
        }

        static IEnumerator CompactStation(Camera lens,string name,Action action,int id,int width=844,int height=390,IEnumerator exercise=null)
        {
            var original=lens.targetTexture;
            var compact=CaptureBuffer(width,height);
            CaptureTarget(lens,compact);
            for (int i=0;i<5;i++) yield return null;
            var panel=FindAnyObjectByType<FieldHud>();
            Require(panel.canvas.pixelRect.size==new Vector2(width,height) ? null : "HUD retained the previous resolution / "+name);
            var point=panel.ControlCenter(action,id);
            Require(panel.Hit(point,out _)==(action,id)?null:"Compact control unavailable / "+name);
            Save(lens,compact,name);
            if (exercise!=null) yield return exercise;
            CaptureTarget(lens,original);
            compact.Release();
            Destroy(compact);
            for (int i=0;i<5;i++) yield return null;
        }

        static IEnumerator Click(UnityEngine.InputSystem.Mouse mouse,Vector2 at,bool shift=false,bool sameFrame=false,Func<Vector2> pressPoint=null)
        {
            var keys=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            var held=new UnityEngine.InputSystem.LowLevel.KeyboardState(shift ? new[]{UnityEngine.InputSystem.Key.LeftShift} : new UnityEngine.InputSystem.Key[0]);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,held);
            Point(mouse,at);
            yield return null;
            yield return null;
            if (pressPoint!=null) at=pressPoint();
            Point(mouse,at,0,true);
            if (!sameFrame) yield return null;
            Point(mouse,at);
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
        }

        internal static IEnumerator Drag(UnityEngine.InputSystem.Mouse mouse,Vector2 from,Vector2 to)
        {
            Point(mouse,from);
            yield return null;
            Point(mouse,from,0,true);
            yield return null;
            for (int i=1;i<=10;i++) { Point(mouse,Vector2.Lerp(from,to,i/10f),0,true); yield return null; }
            Point(mouse,to);
            yield return null;
            yield return null;
        }

        // Frame-to-frame motion of each mark against the motion of the unit it
        // stands for. A hop is a change of place in the layout; the glide
        // after one is reported on its own.
        sealed class Steadiness
        {
            readonly string name;
            readonly System.Collections.Generic.Dictionary<int,(Vector2 mark,Vector2 unit,int hops,int since)> last=new();
            readonly System.Collections.Generic.List<float> steady=new(), glide=new();
            readonly System.Collections.Generic.Dictionary<int,int> hops=new();
            readonly System.Text.StringBuilder events=new();
            int frame=-1, worstId=-1, worstFrame=-1;
            float worst=float.MinValue, worstUnit;
            public Steadiness(string name) => this.name=name;

            public void Add(int id,bool on,Vector2 mark,Vector2 unit,int hopCount,bool gliding)
            {
                if (id==0) ++frame;
                if (!on) { last.Remove(id); return; }
                if (last.TryGetValue(id,out var was))
                {
                    int since=hopCount!=was.hops ? 0 : was.since+1;
                    if (hopCount!=was.hops)
                    {
                        hops[id]=(hops.TryGetValue(id,out int n) ? n : 0)+hopCount-was.hops;
                        if (events.Length<600) events.Append($" unit {id} at frame {frame};");
                    }
                    // How much farther the mark moved than its unit did.
                    float moved=(mark-was.mark).magnitude, own=(unit-was.unit).magnitude;
                    float excess=moved-own;
                    if (gliding || since<2) glide.Add(moved);
                    else
                    {
                        steady.Add(excess);
                        if (excess>worst) { worst=excess; worstId=id; worstFrame=frame; worstUnit=own; }
                    }
                    last[id]=(mark,unit,hopCount,since);
                }
                else last[id]=(mark,unit,hopCount,99);
            }

            public void Report(float limit,int hopLimit)
            {
                steady.Sort();
                glide.Sort();
                int worstHops=0, total=0;
                foreach (var n in hops.Values) { worstHops=Mathf.Max(worstHops,n); total+=n; }
                float p99=steady.Count>0 ? steady[steady.Count*99/100] : 0, max=steady.Count>0 ? steady[steady.Count-1] : 0;
                float glideMax=glide.Count>0 ? glide[glide.Count-1] : 0;
                Debug.Log($"ZOOM {name}: {steady.Count} steady samples; a mark moved beyond its unit's own motion by p99 {p99:F2} px, "+
                    $"max {max:F2} px (unit {worstId}, frame {worstFrame}, unit moved {worstUnit:F2} px); "+
                    $"{total} hops (most for one unit {worstHops}):{events} {glide.Count} gliding samples, largest step {glideMax:F2} px");
                Require(steady.Count>100 ? null : name+": too few samples");
                Require(max<=limit ? null : $"{name}: a mark jumped {max:F2} px beyond its unit");
                Require(worstHops<=hopLimit ? null : $"{name}: a mark hopped {worstHops} times");
            }
        }

        static IEnumerator Crossing(FieldGame field,RenderTexture target)
        {
            while (field.Game.Inbound.Deliveries==0) field.Game.Tick();
            field.Act(Action.Recruit);
            yield return null;
            Save(field.Rig.Lens,target,"Recruit");
            field.Act(Action.Buy,(int)Role.Line);
            if (field.Game.Company.Queue.Count!=1) throw new Exception("Missing production order");
            for (int i=0;i<20*Skirmish.Duration(Role.Line);++i) field.Game.Tick();
            field.Act(Action.Group,field.Game.Groups.Count-1);
            var group=field.First;
            if (group==null || group.Role!=Role.Line || !field.Game.Sections(1)[group.Id].Leader.Walking || group.People.Length!=6)
                throw new Exception("Recruitment should bring a six-person squad onto the field");
            Time.captureFramerate=30;
            field.Rig.CancelNavigation();
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.captures"));
            Directory.CreateDirectory(folder);
            using (var film=File.Create(Path.Combine(folder,"FieldMovement.mjpeg")))
            {
                for (int n=0;n<450;++n)
                {
                    if (n==30) field.Issue(new Vector2(122,109));
                    yield return null;
                    var look=field.View.FilmCenter(group)+new Vector2(1,1.5f);
                    field.Rig.Center(Vector2.Lerp(field.Rig.Focus,look,.19f));
                    Capture(field.Rig.Lens,target,pixels);
                    byte[] frame=pixels.EncodeToJPG(90);
                    film.Write(frame,0,frame.Length);
                }
            }
            Destroy(pixels);
        }

        static IEnumerator CompactRoster(FieldGame field,FieldHud hud,Camera lens,RenderTexture original)
        {
            var game=field.Game;
            var small=CaptureBuffer(1024,590);
            try
            {
                CaptureTarget(lens,small);
                for (int i=0;i<24;i++)
                    game.StageCheck(1,Role.Medic,game.Company.Yard+new Vector2(30+i%6*10,15+i/6*10),"Medic "+(i+1));
                for (int i=0;i<60;i++) game.Tick();
                for (int i=0;i<4;i++) yield return null;
                void CheckButton(Action action,int id)
                {
                    Canvas.ForceUpdateCanvases();
                    var center=hud.ControlCenter(action,id);
                    Require(hud.Hit(center,out _)==(action,id)?null:$"Covered {action} {id}");
                }
                void CheckStrip(Action first,params Action[] rest)
                {
                    CheckButton(first,0);
                    var last=hud.ControlCenter(first);
                    foreach (var action in rest)
                    {
                        CheckButton(action,0);
                        var next=hud.ControlCenter(action);
                        Require(next.x>last.x && Mathf.Abs(next.y-last.y)<1 ? null : $"Compact {action} left the command strip");
                        last=next;
                    }
                }
                CheckStrip(Action.Chart,Action.Traffic);
                for (int i=0;i<=FieldHud.SupportTab;i++)
                {
                    CheckButton(Action.Tab,i);
                    if (i==0) continue;
                    var prev=hud.ControlCenter(Action.Tab,i-1);
                    var next=hud.ControlCenter(Action.Tab,i);
                    Require(next.x>prev.x && Mathf.Abs(next.y-prev.y)<1 ? null : $"Misplaced order tab {i}");
                }
                CheckStrip(Action.ForceTarget,Action.HoldFire,Action.DigIn,Action.OccupyTrench,Action.Regroup,Action.LocateStray);
                CheckButton(Action.ToggleRoster,0);
                CheckButton(Action.ToggleUnit,0);
                CheckButton(Action.ToggleScore,0);
                CheckButton(Action.Halt,0);
                CheckButton(Action.Posture,-1);
                CheckButton(Action.Group,0);
                CheckButton(Action.Group,6);
                Require(hud.UnitShortcuts==11 ?
                    null : "Compact roster did not reserve its last cell for overflow");
                Require(hud.Inset==0 && !hud.HasPanelControl(Action.RosterPage,1) && hud.HasPanelControl(Action.Map,0)
                    ? null : "Quick roster covered the field or opened the full roster");
                Save(lens,small,"CompactField");
                field.Prefs.Roster.Choose(0);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(!hud.HasPanelControl(Action.Group,0) && !hud.HasPanelControl(Action.ToggleRoster,0)
                    ? null : "Hidden roster still intercepted clicks");
                field.Prefs.Roster.Choose(1);
                yield return null;
                CheckButton(Action.Group,0);
                var pointer=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
                var radioSquad=field.First;
                int radioOrder=radioSquad.Issued;
                bool originalRange=hud.RadioRange;
                CheckButton(Action.RadioRange,0);
                yield return Click(pointer,hud.ControlCenter(Action.RadioRange));
                field.Act(Action.MapLayer,(int)MapLayer.Field);
                yield return null;
                Require(hud.ExpandedMap && hud.RadioRange!=originalRange ? null : "Map lost the squad radio overlay");
                CheckButton(Action.RadioRange,0);
                yield return Click(pointer,hud.ControlCenter(Action.RadioRange));
                field.Act(Action.Chart);
                yield return null;
                Require(!hud.ExpandedMap && hud.RadioRange==originalRange && field.First==radioSquad && radioSquad.Issued==radioOrder
                    ? null : "Radio toggle changed orders or did not return to the field");
                var portraitView=SteadyField(field);
                field.Act(Action.ToggleUnit);
                yield return null;
                CheckButton(Action.Posture,-1);
                portraitView("Open unit portrait");
                Require(!hud.HasPanelControl(Action.Group,0) && hud.Inset==0 ? null : "Unit details opened unrelated panels");
                field.Act(Action.ToggleRoster);
                yield return null;
                CheckButton(Action.RosterPage,1);
                CheckButton(Action.Posture,-1);
                CheckButton(Action.OccupyTrench,0);
                CheckButton(Action.Pause,0);
                CheckButton(Action.Traffic,0);
                CheckButton(Action.Menu,0);
                CheckButton(Action.Speed,FieldGame.HalfSpeed);
                var slow=hud.Hit(hud.ControlCenter(Action.Speed,FieldGame.HalfSpeed),out _);
                field.Act(slow.action,slow.value);
                yield return null;
                Require(field.MatchSpeed==.5f?null:"Compact half speed not applied");
                Save(lens,small,"CompactHalfSpeed");
                foreach (int rate in new[]{1,3,4,2})
                {
                    CheckButton(Action.Speed,rate);
                    var hit=hud.Hit(hud.ControlCenter(Action.Speed,rate),out _);
                    field.Act(hit.action,hit.value);
                    yield return null;
                    Require(field.MatchSpeed==rate?null:$"Compact speed {rate}x not applied");
                }
                Save(lens,small,"CompactHUD");
                var selected=field.First;
                CheckButton(Action.Tab,0);
                yield return Click(pointer,hud.ControlCenter(Action.Tab,0));
                CheckButton(Action.Tab,0);
                CheckButton(Action.Pause,0);
                CheckButton(Action.Speed,1);
                Require(hud.Inset>0 && !hud.HasPanelControl(Action.RosterPage,1) && hud.HasPanelControl(Action.Blueprint,(int)Works.ForwardBase)
                    ? null : "Build and roster open together");
                CheckButton(Action.Posture,-1);
                CheckButton(Action.Chart,0);
                CheckButton(Action.Enemy,0);
                Save(lens,small,"CompactRail");
                field.Act(Action.Back);
                yield return null;
                CheckButton(Action.Speed,1);
                Require(hud.Inset==0 && field.First==selected && field.MatchSpeed==2?null:"Close changed selection or speed");
                field.Act(Action.ToggleRoster);
                yield return null;
                field.Act(Action.Speed,1);
                int last=game.Groups.Count-1;
                for (int page=0;page<game.Groups.Count && !hud.HasPanelControl(Action.Group,last);page++)
                {
                    CheckButton(Action.RosterPage,1);
                    field.Act(Action.RosterPage,1);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                }
                CheckButton(Action.Group,last);
                Require(!hud.HasPanelControl(Action.Group,0)?null:"Hidden roster entry remained clickable");
                field.Act(Action.Group,last);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(field.First==game.Groups[last]?null:"Last roster item did not select its group");
                Require(!hud.UnitDetails ? null : "Previous selection kept its details");
                CheckButton(Action.Posture,-1);
                field.Act(Action.ToggleUnit);
                field.Act(Action.Traffic);
                yield return null;
                CheckButton(Action.Posture,-1);
                Save(lens,small,"CompactDispatches");
                CheckButton(Action.ReportFilter,0);
                var tab=hud.ControlCenter(Action.ReportFilter,0);
                field.Act(Action.ToggleUnit);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(hud.ControlCenter(Action.ReportFilter,0)==tab ? null : "Folding the unit card moved report history");
                field.Act(Action.ToggleUnit);
                var desk=game.OwnDesk;
                for (int i=0;i<21;i++)
                    desk.LogAt(game.Ticks-142+i,"Stores received",false,game.Company.Yard);
                desk.LogAt(game.Ticks-120,"Convoy destroyed",true,game.Company.Yard);
                int loss=desk.Log[0].Serial;
                desk.LogAt(game.Ticks-120,"Scout / Copy: moving",false,game.Company.Yard);
                int copy=desk.Log[0].Serial;
                desk.LogAt(game.Ticks-120,"Contact",true,game.Company.Yard+Vector2.right);
                int alert=desk.Log[0].Serial;
                yield return Click(pointer,hud.ControlCenter(Action.ReportFilter,2));
                CheckButton(Action.VisitReport,loss);
                Require(!hud.HasPanelControl(Action.VisitReport,copy) && !hud.HasPanelControl(Action.VisitReport,alert)
                    ? null : "Losses showed unrelated events");
                yield return Click(pointer,hud.ControlCenter(Action.ReportFilter,1));
                CheckButton(Action.VisitReport,alert);
                yield return Click(pointer,tab);
                Require(!hud.HasPanelControl(Action.VisitReport,copy) ? null : "Routine echo in history");
                var oldest=desk.Log[desk.Log.Count-1];
                float span=field.Rig.Span;
                for (int i=0;i<desk.Log.Count;++i)
                {
                    Point(pointer,tab,wheel:field.Rig.ReverseWheel?1:-1);
                    yield return null;
                }
                Point(pointer,tab);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(field.Rig.Span==span && (oldest.Position==null || hud.HasPanelControl(Action.VisitReport,oldest.Serial))
                    && !hud.HasPanelControl(Action.VisitReport,alert) ? null : "History did not scroll independently to its oldest report");
                Save(lens,small,"CompactRadioHistory");
                field.Act(Action.Chart);
                yield return null;
                Save(lens,small,"CompactChart");
                CheckButton(Action.Group,0);
                CheckButton(Action.Group,last);
                Require(!hud.OverChart(hud.ControlCenter(Action.Group,last)) ?
                    null : "A stacked unit has no separate roster target on the district map");
                Require(hud.ExpandedMap && !hud.Dispatches && !hud.HasPanelControl(Action.Posture,-1) &&
                    !hud.HasPanelControl(Action.RosterPage,-1)?null:"Chart retained underlying controls");
                var mapCenter=hud.ControlCenter(Action.Map);
                yield return ZoomStreet(field,pointer,mapCenter);
                Save(lens,small,"CompactStreet");
                CheckButton(Action.Group,last);
                field.Act(Action.Chart);
                yield return null;
                Require(!hud.ZoomedDistrict && hud.Inset==0 ? null : "Map returned to a stale panel");
                field.Act(Action.ToggleRoster);
                yield return null;
                CheckButton(Action.Group,last);
                CheckButton(Action.RosterPage,-1);

                // Losing the last unit must leave a direct route back to recruitment.
                yield return PressKey(Key.LeftCtrl,Key.Digit8);
                var binding=field.Message;
                Require(binding!=null && binding.Contains(game.Groups[last].Call) ? null : "No group confirmation for the selected unit");
                field.Selection.Clear();
                foreach (var unit in game.Sections(game.Viewer))
                    foreach (var p in unit.People)
                        if (unit.Stats.Human) p.ResolveInjury(game.Map,true,0);
                        else p.Wound(false,game.Ticks,damage:Profile.Durability(unit.Role));
                for (int i=0;i<20*60 && game.OwnGroups.Any(g=>!g.Archived(game.Ticks));i++) game.Tick();
                yield return null;
                Canvas.ForceUpdateCanvases();
                Require(hud.OpenPanel==Action.ToggleRoster && game.OwnGroups.All(g=>g.Archived(game.Ticks)) &&
                    !hud.HasPanelControl(Action.RosterPage,-1) ? null : "Empty roster kept a page of lost units");
                Require(field.Message!=binding ? null : "Empty roster still advertised the lost control group");
                Save(lens,small,"CompactRosterEmpty");
                yield return Click(pointer,hud.ControlCenter(Action.Tab,2,skip:1));
                CheckButton(Action.Buy,(int)Role.Line);
            }
            finally
            {
                CaptureTarget(lens,original);
                small.Release();
                Destroy(small);
            }
        }

        static FieldHud captureHud;

        // URP inherits the target for lighting. Match its packed HDR blend support and fallback order.
        internal static RenderTexture CaptureBuffer(int width,int height)
        {
            var format=GraphicsFormat.B10G11R11_UFloatPack32;
            if (!SystemInfo.IsFormatSupported(format,GraphicsFormatUsage.Blend))
                format=SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat,GraphicsFormatUsage.Blend)
                    ? GraphicsFormat.R16G16B16A16_SFloat : SystemInfo.GetGraphicsFormat(DefaultFormat.HDR);
            return new RenderTexture(width,height,24,format) { antiAliasing=UniversalRenderPipeline.asset.msaaSampleCount };
        }

        // A render texture misses ScreenSpaceOverlay. Keep the HUD after the
        // field grade, otherwise infrared also recolors the timer and controls.
        internal static void SetupCapture(Camera lens,FieldHud hud,RenderTexture target)
        {
            var overlay=new GameObject("Capture HUD",typeof(Camera)).GetComponent<Camera>();
            overlay.transform.SetParent(lens.transform,false);
            overlay.orthographic=true;
            var data=overlay.GetUniversalAdditionalCameraData();
            data.renderType=CameraRenderType.Overlay;
            data.renderShadows=false;
            data.renderPostProcessing=false;
            int layer=LayerMask.NameToLayer("UI");
            hud.canvas.gameObject.layer=hud.gameObject.layer=layer;
            overlay.cullingMask=1<<layer;
            lens.cullingMask&=~overlay.cullingMask;
            lens.GetUniversalAdditionalCameraData().cameraStack.Add(overlay);
            CaptureTarget(lens,target);
            hud.canvas.renderMode=RenderMode.ScreenSpaceCamera;
            hud.canvas.worldCamera=overlay;
            hud.canvas.planeDistance=1;
            captureHud=hud;
        }

        internal static void CaptureTarget(Camera lens,RenderTexture target)
        {
            lens.targetTexture=target;
            // Canvas layout reads its own camera's pixel rect on compact shots.
            foreach (var overlay in lens.GetUniversalAdditionalCameraData().cameraStack)
                overlay.targetTexture=target;
        }

        internal static void Capture(Camera lens,RenderTexture target,Texture2D pixels=null)
        {
            Canvas.ForceUpdateCanvases();
            var stack=lens.GetUniversalAdditionalCameraData().cameraStack;
            var overlay=pixels && captureHud ? captureHud.CaptureOverlay : null;
            int mask=overlay ? overlay.cullingMask : 0;
            bool submitted=false;
            void SubmitHud(ScriptableRenderContext _,Camera camera)
            {
                if (camera.targetTexture!=target || !stack.Contains(camera)) return;
                if (overlay && camera!=overlay) return;
                if (!overlay) ScriptableRenderContext.EmitGeometryForCamera(camera);
                submitted=true;
            }
            var previous=RenderTexture.active;
            bool srgb=GL.sRGBWrite;
            RenderTexture still=null;
            RenderPipelineManager.beginCameraRendering+=SubmitHud;
            try
            {
                // Batch URP can visit the overlay without drawing its canvas.
                // Composite once after grading for both stills and film frames.
                if (overlay) overlay.cullingMask=0;
                RenderPipeline.SubmitRenderRequest(lens,new RenderPipeline.StandardRequest { destination=target });
                Require(submitted ? null : "HUD camera missed the capture target");
                if (!pixels) return;
                still=RenderTexture.GetTemporary(target.width,target.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                GL.sRGBWrite=still.sRGB;
                Graphics.Blit(target,still);
                RenderTexture.active=still;
                if (overlay) captureHud.DrawCapture(still);
                pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0,false);
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering-=SubmitHud;
                if (overlay) overlay.cullingMask=mask;
                GL.sRGBWrite=srgb;
                RenderTexture.active=previous;
                if (still) RenderTexture.ReleaseTemporary(still);
            }
        }

        // At most one PNG is in flight. Wait before reusing its bytes, and
        // propagate encoder and file errors before a check can claim success.
        static Task writing=Task.CompletedTask;
        static byte[] rgb;

        internal static void Passed(string message)
        {
            writing.GetAwaiter().GetResult();
            captureHud=null;
            rgb=null;
            Debug.Log(message);
        }

        internal static void Save(Camera camera,RenderTexture buffer,string name,bool jpg=false,System.Action<Texture2D> inspect=null,int quality=92)
        {
            var pixels=new Texture2D(buffer.width,buffer.height,TextureFormat.RGB24,false);
            try
            {
                Capture(camera,buffer,pixels);
                inspect?.Invoke(pixels);
                SavePixels(pixels,name,jpg,quality);
            }
            finally { Destroy(pixels); }
        }

        static void SavePixels(Texture2D pixels,string name,bool jpg=false,int quality=92)
        {
            string dest=Path.GetFullPath(Path.Combine(Application.dataPath,"../../"+name+(jpg ? ".jpg" : ".png")));
            if (jpg) { File.WriteAllBytes(dest,pixels.EncodeToJPG(quality)); return; }

            // Only native rendering and the readback need the Unity thread.
            var data=pixels.GetRawTextureData<byte>();
            var format=pixels.graphicsFormat;
            uint w=(uint)pixels.width,h=(uint)pixels.height;
            writing.GetAwaiter().GetResult();
            if (rgb==null || rgb.Length!=data.Length) rgb=new byte[data.Length];
            data.CopyTo(rgb);
            var bytes=rgb;
            writing=Task.Run(()=>File.WriteAllBytes(dest,ImageConversion.EncodeArrayToPNG(bytes,format,w,h)));
        }
    }
}
#endif

#if UNITY_EDITOR || UNITY_STANDALONE_OSX
namespace Siltline
{
    using System;
    using Unity.Profiling;

    // Unity's Mono and IL2CPP stub GetAllocatedBytesForCurrentThread.
    // Count GC.Alloc events on this thread as Unity Test Framework does.
    internal sealed class AllocationCheck : IDisposable
    {
        // A yield spans two aggregates (NewFrame and Stop). Leave a third
        // slot so an extra flush can never look like a complete interval.
        ProfilerRecorder recorder=new(ProfilerCategory.Memory,"GC.Alloc",3,
            ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.SumAllSamplesInFrame);

        internal static AllocationCheck TryCreateForPlayer()
        {
            // Non-development players omit the GC.Alloc producer. Looking up
            // the name can still create a valid marker that never fires.
            if (!Debug.isDebugBuild) return null;
            try { return new AllocationCheck(); }
            catch (Exception error) when (error is InvalidOperationException or NotSupportedException)
            {
                Debug.LogWarning(error.Message);
                return null;
            }
        }

        internal AllocationCheck()
        {
            try
            {
                if (!recorder.Valid) throw new InvalidOperationException("GC.Alloc recorder unavailable");
                // Warm the recording path before testing a real allocation and a clean interval.
                Start();
                Stop();
                Start();
                GC.KeepAlive(new object());
                long positive=Stop();
                Start();
                GC.KeepAlive(this);
                long recovery=Stop();
                if (positive<=0 || recovery!=0)
                    throw new InvalidOperationException($"GC.Alloc controls failed (new object {positive}, "+
                        $"existing object {recovery}, Profiler.enabled={UnityEngine.Profiling.Profiler.enabled})");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Start()
        {
            recorder.Reset();
            recorder.Start();
        }

        // Synchronous editor checks and both controls require a complete sample,
        // even when there were no events. The player can report a missing frame.
        internal long Stop() => Stop(1) ?? throw new InvalidOperationException("GC.Alloc recorder missing interval sample");
        internal long? StopFrame() => Stop(2);

        long? Stop(int expected)
        {
            recorder.Stop();
            if (recorder.Count!=expected) return null;
            long events=0;
            for (int i=0;i<expected;i++) events+=recorder.GetSample(i).Count;
            return events;
        }

        public void Dispose() => recorder.Dispose();
    }

    public sealed partial class Skirmish
    {
        internal void CheckOpeningRoster()
        {
            foreach (var army in Armies)
            {
                var units=Sections(army.Side);
                bool assault=Rules.Mode==BattleMode.Breakthrough && army.Side==1;
                if (units.Count!=(assault ? 5 : 4) || units[units.Count-1].Role!=Role.Mole ||
                    assault && units[3].Role!=Role.Line ||
                    units[0].Role!=Role.Line || units[1].Role!=Role.Line || units[2].Role!=Role.Hauler)
                    throw new InvalidOperationException($"Incorrect {Rules.Mode} opening for {army.Side} on {Map.Layout.Name}");
            }
        }

        internal (int fresh,int sent,int slots) RollCallCounts
        {
            get
            {
                int fresh=0,sent=0,slots=0;
                foreach (var radio in radios)
                {
                    fresh+=radio.FreshArrays;
                    sent+=radio.ReportsSent;
                    slots+=radio.FreshSlots;
                }
                return (fresh,sent,slots);
            }
        }
        internal const float OpenFieldRadius=12;
        internal Vector2 OpenField(Vector2 axis,System.Func<Vector2,bool> fits=null,bool district=false)
        {
            int top=district ? Map.Size.Height-32 : 216;
            int right=district ? Map.Size.Width-32 : 95;
            for (int z=47;z<top;z+=2)
            for (int x=32;x<right;x+=2)
            {
                var q=new Vector2(x,z);
                if ((q-Map.Layout.home).sqrMagnitude<45*45 || !Map.ClearPlot(q,OpenFieldRadius)) continue;
                if (!Map.ClearView(q-axis*10,1.5f,q+axis*10,1.5f)) continue;
                if (fits!=null && !fits(q)) continue;
                return q;
            }
            throw new System.InvalidOperationException("No open field for replay");
        }

        internal Vector2 DetourSite(Vector2 axis)
        {
            var reach=axis*25;
            var north=Vector2.Perpendicular(axis);
            return OpenField(axis,q =>
                Map.ClearPlot(q-reach,5) && Map.ClearPlot(q+reach,5) &&
                Map.Routes.Cruise(q-reach,q+reach) &&
                Map.ClearView(q-reach,2,q+reach,2) && Map.ClearPlot(q-north*9,6),district:true);
        }

        // The pose replay supplies its own positions and actions, not AI.
        internal void AdvancePoseClock() => ++Ticks;

        internal void StageBreach(Vector3 from,ShotPath hit,Structure wall)
        {
            var shot=new Shot(from,hit.Point,1,Ticks,false,true,Weapon.Cannon,Strike.Wall,
                wallId:wall.Id,blastRound:true,path:hit);
            shots.Add(shot);
            AllShots?.Add(shot);
            Impact(shot,null,wall,false);
        }

        internal void AudioCheckShot(Vector3 a,Vector3 b,Weapon sound,ShotPath? path=null)
        {
            var shot=new Shot(a,b,1,Ticks+1,false,true,sound,Strike.Ground,path:path);
            shots.Add(shot);
            AllShots?.Add(shot);
        }

        internal (Vector3 muzzle,Vector3 aim) HullLane(Vector2 at,Vector2 offset)
        {
            var point=at.World(Map.Elevation(at)+1.4f);
            return (point+offset.normalized.World(0)*26,point);
        }

        internal Shot StageHullHit(Person receiver,Weapon weapon,Vector2 offset)
        {
            var (muzzle,point)=HullLane(receiver.Position,offset);
            var shot=new Shot(muzzle,point,-1,Ticks+1,true,true,weapon,
                Strike.Armor,struckVehicle:receiver.Team.Id);
            StageFlight(shot,receiver);
            return shot;
        }

        // Aim just inside the outside track. The normal and the outcome are
        // resolved by the same moving hull test as a shot in battle.
        internal (Vector3 from,Vector3 to) GrazeLane(VehiclePlates plates,Vector2 at,Vector2 axis,float offset)
        {
            var face=plates.Hull;
            foreach (var part in plates.Fixed)
                if (part.max.z>face.max.z) face=part;
            var across=Vector2.Perpendicular(axis);
            var point=(at+axis*face.center.x+across*(face.max.z-.02f)).World(Map.Natural(at)+face.center.y);
            return (point+(across*offset-axis*22).World(.9f),point);
        }

        internal void StageGraze(Person tank,Weapon weapon,float offset)
        {
            var (muzzle,point)=GrazeLane(tank.Team.Vehicle.Plates,tank.Position,tank.Facing,offset);
            StageFlight(new Shot(muzzle,point,-tank.Team.Side,Ticks+1,true,true,weapon,Strike.Armor,
                struckVehicle:tank.Team.Id),tank);
        }

        internal void StageFlight(in Shot shot,Person receiver)
        {
            shots.Add(shot);
            AllShots?.Add(shot);
            thornView?.Shots.Add(shot);
            int id=shot.Vehicle;
            var shooter=id<0 ? null : shot.Side>0 ? blue[id].Leader : people[id];
            QueueFlight(shot,receiver,null,false,shot.Impact,shot.Strike,1,
                shot.Weapon switch
                {
                    Weapon.Launcher=>Person.AntiArmorRange, Weapon.MountedGun=>VehicleLibrary.MountedRange,
                    Weapon.Autocannon=>VehicleLibrary.AutocannonRange, _=>VehicleLibrary.ArmorRange
                },shooter:shooter);
        }

        internal void AudioCheckPair(Vector2 at)
        {
            for (int i=0;i<2;i++)
                shells.Add(new Shell(at.World(1),at.World(0),1,Ticks+1,40,true,true,false,++nextAudioId));
        }

        // The camera check ends the battle on the spot.
        internal void DeclareWinner(int side) => Result=side>0 ? Ending.BasesTaken : side<0 ? Ending.BasesLost : Ending.None;

        // Replay the truck's reports around the outer streets, leaving just
        // the garrison in town. Use the same survey as a live command post.
        internal void StageTownPatrol(int side,Town town)
        {
            var patrol=Desk(side).Units[2];
            var original=(patrol.Position,patrol.ReportedAt);
            var field=ground[MatchRules.IndexOf(side)];
            patrol.ReportedAt=Ticks;
            for (int i=0;i<Town.BlockCount;i++)
            {
                var (first,last)=town.OuterLots(i);
                var path=town.Outline(i);
                for (int j=first;j<last;j++)
                {
                    int count=Mathf.CeilToInt(Vector2.Distance(path[j],path[j+1])/15);
                    for (int k=0;k<count;k++)
                    {
                        var p=Vector2.Lerp(path[j],path[j+1],(float)k/count);
                        patrol.Position=p+(p-town.Center).normalized*8;
                        SurveyControl(field,side);
                    }
                }
            }
            (patrol.Position,patrol.ReportedAt)=original;
            SurveyControl(field,side);
        }

        internal Vector2 StageTownContest()
        {
            while (Ticks%20!=19 && Winner==0) Tick();
            var town=Towns[0];
            for (int i=0;i<Town.BlockCount;i++)
            {
                var block=town.Block(i);
                if (block.Scoring!=Viewer || block.Empty) continue;
                var at=town.BlockCenter(i);
                StageCheck(-1,Role.Line,at);
                Tick();
                return at;
            }
            throw new System.InvalidOperationException("Missing live defenders in "+town.Name);
        }

        internal void StageLastEvacuation()
        {
            Evacuated=1;
            EvacuationLoad=EvacuationRun=2;
            EvacuationTruck=StageCheck(1,Role.Hauler,Company.Yard).Id;
        }

        internal void FinishTownCheck()
        {
            // A full-length defense needs relief as well as the first wave.
            // Relieve the scouts at the contested first post as well as
            // staffing the next three. Keep capture and scoring live.
            for (int i=0;i<=3;++i)
            {
                StageCheck(1,Role.Line,Towns[i].BlockCenter(0),"Post "+i);
                StageCheck(1,Role.Guard,Towns[i].BlockCenter(2),"Relief "+i);
            }
            while (Winner==0 && Ticks<20*(Rules.TownTarget+120)) Tick();
        }

#if UNITY_EDITOR
        // Draw from the real, advancing game stream without replaying the same
        // opening roll each time a test resets the two actors' poses.
        internal Shot StageShot(Person actor,Person subject)
        {
            return Shoot(actor,subject,Vector2.Distance(actor.Aperture,subject.Aperture));
        }
#endif

        // Place the two sides of a controlled encounter without a cross-map
        // approach. Keep this opposing section out of the resident's orders.
        internal Section StageCheck(int side,Role role,Vector2 center,string call=null) =>
            StageCheck(side,Profile.Roster[(int)role],center,call);

        internal Section StageCheck(int side,Profile model,Vector2 center,string call=null)
        {
            var s=Add(side,model,call ?? (side>0 ? model.Family==Role.Medic ? "Field" : "Brook" : "Reed"),center);
            if (side<0)
            {
                s.NextReport=int.MaxValue;
                Desk(side).Units[s.Id].Busy=true;
            }
            foreach (var p in s.People) p.Facing=Vector2.right*side;
            return s;
        }

        // The benchmark's mid-game company, built through the same calls the
        // player makes: a forward base, bunkhouse, seven units sent
        // across the district and two trenches. Identical across builds.
        internal System.Collections.Generic.List<Group> StageBench()
        {
            void Need(string error) { if (error!=null) throw new System.Exception("Bench setup: "+error); }
            var home=Map.Layout.home;
            while (Inbound.Deliveries<2) Tick();
            Vector2 site=home;
            float best=42*42;
            for (int z=-42;z<=42;z+=3)
            for (int x=-42;x<=42;x+=3)
            {
                var p=home+new Vector2(x,z);
                float d=(p-home).sqrMagnitude;
                if (d<best && d>20*20 && CheckWork(Works.ForwardBase,p,p)==null) { site=p; best=d; }
            }
            Need(Commission(Works.ForwardBase,site,site));
            for (int i=0;i<20*120 && Bases<2;i++) Tick();
            Prebuild(Works.Bunkhouse);
            var company=new System.Collections.Generic.List<Group>();
            var relays=Map.Layout.relays;
            var goals=new[]{ relays[0]+new Vector2(-6,0), relays[Mathf.Min(1,relays.Length-1)]+new Vector2(-6,0),
                new Vector2(122,109), relays[0]+new Vector2(-9,3), new Vector2(160,120),
                new Vector2(200,100), new Vector2(149,115) };
            var roles=new[]{Role.Line,Role.Line,Role.Line,Role.Medic,Company.LightTransport,Role.Guard,Role.Medic};
            foreach (var role in roles) Company.Personnel+=Profile.Roster[(int)role].Personnel;
            for (int n=0;n<roles.Length;n++)
            {
                for (int i=0;i<20*600 && RecruitError(roles[n])!=null && RecruitError(roles[n]).StartsWith("Need");i++) Tick();
                Need(Deploy(roles[n],out var unit));
                Move(unit,goals[n]);
                company.Add(unit);
                for (int i=0;i<200;i++) Tick();
            }
            int cuts=0;
            for (int z=0;z<40 && cuts<2;z+=4)
            {
                var a=home+new Vector2(9,-14+z);
                if (Commission(Works.Trench,a,a+new Vector2(9,0))==null) ++cuts;
            }
            for (int i=0;i<company.Count;i++) Move(company[i],goals[(i+2)%goals.Length]);
            for (int i=0;i<200;i++) Tick();
            return company;
        }

        // A crowded front for the stress benchmark: squads of both sides staged
        // a few hundred metres apart, the company's marched into
        // the resident's, while both commanders' own forces keep playing.
        internal int StageStress(int squads)
        {
            var west=Map.Layout.home;
            var east=Map.Size.Mirror(west);
            var targets=new System.Collections.Generic.List<Vector2>();
            for (int i=0;i<squads;i++)
            {
                var offset=new Vector2(26+(i%3)*12,-55+(i/3)*28);
                var red=StageCheck(-1,Role.Line,east-new Vector2(offset.x,-offset.y));
                targets.Add(red.Destination);
            }
            var marchers=new System.Collections.Generic.List<Section>();
            for (int i=0;i<squads;i++)
            {
                var offset=new Vector2(26+(i%3)*12,-55+(i/3)*28);
                marchers.Add(StageCheck(1,Role.Line,west+offset));
            }
            Tick();
            for (int i=0;i<marchers.Count;i++) Move(Groups[marchers[i].Id],targets[(i*5)%targets.Count]);
            for (int i=0;i<200;i++) Tick();
            return people.Count;
        }

        // Both armies converge while their commanders keep building and digging.
        // Keep the camera on the same front as the two convoys.
        internal Vector2 StageWorst(int squads)
        {
            foreach (var f in sides) { f.Supplies+=8000; f.Personnel+=800; }
            Prebuild(Works.Bunkhouse);
            Prebuild(Rival,Works.Bunkhouse);
            var front=Map.Size.Center;
            var blueLine=new System.Collections.Generic.List<Section>();
            var redLine=new System.Collections.Generic.List<Section>();
            for (int i=0;i<squads;i++)
            {
                var offset=new Vector2(34+(i%3)*10,(i/3-(squads/3-1)*.5f)*22);
                blueLine.Add(StageCheck(1,i%4==3 ? Role.Guard : Role.Line,front-offset));
                redLine.Add(StageCheck(-1,i%4==3 ? Role.Guard : Role.Line,front+offset));
            }
            float rear=Mathf.Min(115,Mathf.Min(front.x,Map.Width-front.x)-6);
            var vehicles=new[]{ Role.Hauler,Role.Tank,Role.Hauler,Role.IFV,Role.Ambulance,Role.Hauler };
            for (int i=0;i<vehicles.Length;i++)
            {
                // Offset the files between infantry rows and keep 9 m headway.
                var back=new Vector2(rear-18+(i/2)*9,(i%2)*10-5);
                var west=StageCheck(1,vehicles[i],front-back);
                var east=StageCheck(-1,vehicles[i],front+back);
                if (west.Position.x>=front.x || east.Position.x<=front.x)
                    throw new System.InvalidOperationException("Load convoys must approach from opposite sides of the front");
                Transmit(west,Intent.Move,front+back,"Move");
                Transmit(east,Intent.Move,front-back,"Move");
            }
            // Keep simultaneous construction behind both fronts.
            foreach (var f in sides)
            {
                var home=f.Yard;
                var toward=(front-home).normalized;
                var across=Vector2.Perpendicular(toward);
                for (int i=0;i<3;i++)
                {
                    var a=home+toward*(46+i*12)+across*(i*14-28);
                    Commission(f,Works.Trench,a,new System.Collections.Generic.List<Vector2>{ a,a+across*18,a+across*30+toward*4 },0,
                        null,false);
                }
                foreach (var type in new[]{ Works.Bunker,Works.Clinic,Works.Outpost })
                {
                    var spot=FindSite(f,type,home+toward*40,f.Side>0 ? 0 : 180,6);
                    if (spot.HasValue) Commission(f,type,spot.Value,null,f.Side>0 ? 0 : 180,
                        null,false);
                }
            }
            Tick();
            for (int i=0;i<blueLine.Count;i++)
            {
                Transmit(blueLine[i],Intent.Move,redLine[(i*5)%redLine.Count].Position,"Move");
                Transmit(redLine[i],Intent.Move,blueLine[(i*7)%blueLine.Count].Position,"Move");
            }
            return front;
        }

        // Where the time goes, per system, over the next ticks.
        internal string Breakdown(int ticks)
        {
            bool was=Timings.On;
            Timings.On=true;
            Timings.Reset();
            for (int i=0;i<ticks;i++) Tick();
            string text=Timings.Report(Timings.Part.Tick,Timings.Part.Routes);
            Timings.Reset();
            Timings.On=was;
            return text;
        }

        // Average and worst wall-clock cost of the next ticks, for the benchmark only.
        internal string Measure(int ticks)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            double worst=0;
            var routes=Map.Routes;
            int searches=routes.Searches, failures=routes.Failures;
            long expanded=routes.Expanded;
            string worstAt="";
            // Mono's per-thread allocation API isn't reliable on all Unity
            // backends. Report net managed heap change, not allocated bytes.
            long heap=UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
            int start=Ticks;
            double total=0;
            for (int i=0;i<ticks && Winner==0;i++)
            {
                int s0=routes.Searches, f0=routes.Failures;
                long e0=routes.Expanded;
                double before=clock.Elapsed.TotalMilliseconds;
                Tick();
                double cost=clock.Elapsed.TotalMilliseconds-before;
                total+=cost;
                if (cost>worst) { worst=cost; worstAt=$"tick {Ticks}: {routes.Searches-s0} searches, {routes.Failures-f0} failed, {routes.Expanded-e0} cells"; }
            }
            long delta=UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()-heap;
            int ran=Ticks-start;
            if (ran!=ticks) throw new System.InvalidOperationException($"Benchmark stopped at {ran}/{ticks} ticks");
            return $"{ran} ticks total={total:F1}ms avg={total/ran:F3}ms worst tick={worst:F2}ms ({worstAt}); net heap {delta}B; route searches {routes.Searches-searches}, failed {routes.Failures-failures}, cells {routes.Expanded-expanded}";
        }
    }
}
#endif
