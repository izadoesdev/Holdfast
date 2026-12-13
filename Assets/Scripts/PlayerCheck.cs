using UnityEngine;
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;

namespace Siltline
{
    // Build checks run only when launched with an explicit flag: -batchmode
    // -siltline-smoke for headless captures, -siltline-bench for a timed window.
    // A normal play session never starts either of them.
    public sealed class PlayerCheck : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (!(Application.isBatchMode && Flag("-siltline-smoke")) && !Flag("-siltline-bench")) return;
            var probe = new GameObject("Player check");
            DontDestroyOnLoad(probe);
            probe.AddComponent<PlayerCheck>();
        }

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;
        void OnLog(string text,string stack,LogType type)
        {
            if (type==LogType.Error || type==LogType.Exception || type==LogType.Assert) Application.Quit(1);
        }

        static bool Flag(string name) => Array.IndexOf(Environment.GetCommandLineArgs(),name)>=0;

        IEnumerator Start()
        {
            Application.runInBackground=true;
            Time.captureFramerate=60;
            yield return null;
            var field=FindAnyObjectByType<FieldGame>();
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
            var hud=FindAnyObjectByType<FieldHud>();
            var lens=field.Rig.Lens;
            var target=new RenderTexture(1440,900,24,RenderTextureFormat.ARGB32);
            target.antiAliasing=2;
            lens.targetTexture=target;
            hud.canvas.renderMode=RenderMode.ScreenSpaceCamera;
            hud.canvas.worldCamera=lens;
            hud.canvas.planeDistance=1;
            for (int i=0;i<25;i++) yield return null;
            var game=field.Game;
            if (game.Count!=3 || game.Personnel!=0 ||
                game.Groups[0].Issued+game.Groups[1].Issued+game.Groups[2].Issued!=0)
                throw new Exception("Incorrect starting force or an unsolicited order");
            Save(lens,target,"LowWater");
            if (Flag("-check-buildings"))
                yield return Buildings(field,lens,target);
            else if (Flag("-check-base"))
                yield return Base(field,lens,target);
            else if (Flag("-check-fire"))
                yield return Firefight(field,lens,target);
            else if (Flag("-check-enemy"))
                yield return Enemy(field,lens,target);
            else if (Flag("-check-soak"))
                yield return Soak(field,lens,target);
            else if (Flag("-check-closeup"))
                yield return CloseUp(field,lens,target);
            else if (Flag("-check-motion"))
                yield return Crossing(field,target);
            else if (Flag("-check-zoom"))
                yield return Zoom(field,lens,target);
            else if (Flag("-check-overview"))
            {
                for (int i=0;i<3100;i++) game.Tick();
                game.Prebuild(Works.Barracks);
                game.Prebuild(Works.MotorPool);
                foreach (Role type in new[]{ Role.Line,Role.Line,Role.Medic,Role.Warden })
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
                Save(lens,target,"DispatchMap");
                field.Act(Action.Chart);
                field.Act(Action.Group,3);
                field.Rig.Frame(new Vector2(game.Map.Layout.middle[108],108));
                for(int i=0;i<15;i++) yield return null;
                yield return Sample("Bridge",game.Count);
            }
            lens.targetTexture=null;
            target.Release();
            Debug.Log("Headless check passed");
            Application.Quit();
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
            while (game.Inbound.Deliveries<2) game.Tick();
            Vector2 site=home;
            float best=42*42;
            for (int z=63;z<147;z+=3)
            for (int x=9;x<84;x+=3)
            {
                var p=new Vector2(x,z);
                float d=(p-home).sqrMagnitude;
                if (d<best && d>20*20 && game.CheckWork(Works.ForwardBase,p,p)==null) { site=p; best=d; }
            }
            Require(game.Commission(Works.ForwardBase,site,site));
            for (int i=0;i<20*120 && game.Bases<2;i++) game.Tick();
            game.Prebuild(Works.Barracks);
            game.Prebuild(Works.MotorPool);
            var company=new System.Collections.Generic.List<Group>();
            var relays=game.Map.Layout.relays;
            var goals=new[]{ relays[0]+new Vector2(-6,0), relays[Mathf.Min(1,relays.Length-1)]+new Vector2(-6,0),
                new Vector2(122,109), relays[0]+new Vector2(-9,3), new Vector2(160,120),
                new Vector2(200,100), new Vector2(149,115) };
            var roles=new[]{Role.Line,Role.Line,Role.Line,Role.Medic,Role.Warden,Role.Guard,Role.Scout};
            for (int n=0;n<roles.Length;n++)
            {
                for (int i=0;i<20*600 && game.RecruitError(roles[n])!=null && game.RecruitError(roles[n]).StartsWith("Need");i++) game.Tick();
                string problem=game.Deploy(roles[n],out var unit);
                if (problem!=null)
                {
                    var where=new System.Text.StringBuilder($"{roles[n]} #{n} at {game.Depot} t={game.Seconds:F0}: ");
                    foreach (var g in game.Groups) where.Append($"{g.Call} {g.Position} {g.Activity}; ");
                    Require(problem+" / "+where);
                }
                game.Move(unit,goals[n]);
                company.Add(unit);
                for (int i=0;i<200;i++) game.Tick();
            }
            int cuts=0;
            for (int z=0;z<40 && cuts<2;z+=4)
            {
                var a=home+new Vector2(9,-14+z);
                if (game.Commission(Works.Trench,a,a+new Vector2(9,0))==null) ++cuts;
            }
            for (int i=0;i<company.Count;i++) game.Move(company[i],goals[(i+2)%goals.Length]);
            for (int i=0;i<200;i++) game.Tick();
            int people=0;
            foreach (var g in game.Groups) people+=g.People.Length;
            Debug.Log($"BENCH company groups={game.Groups.Count} people={people} cuts={game.Map.Cuts.Count} sim={game.Seconds:F0}s");

            var clock=System.Diagnostics.Stopwatch.StartNew();
            double worst=0;
            var routes=game.Map.Routes;
            int searches=routes.Searches, failures=routes.Failures;
            long expanded=routes.Expanded;
            string worstAt="";
            for (int i=0;i<1200;i++)
            {
                double before=clock.Elapsed.TotalMilliseconds;
                int s0=routes.Searches, f0=routes.Failures;
                long e0=routes.Expanded;
                game.Tick();
                double cost=clock.Elapsed.TotalMilliseconds-before;
                if (cost>worst) { worst=cost; worstAt=$"tick {game.Ticks}: {routes.Searches-s0} searches, {routes.Failures-f0} failed, {routes.Expanded-e0} cells"; }
            }
            Debug.Log($"BENCH sim 1200 ticks total={clock.Elapsed.TotalMilliseconds:F1}ms worst tick={worst:F2}ms ({worstAt}); route searches {routes.Searches-searches}, failed {routes.Failures-failures}, cells {routes.Expanded-expanded}");

            var lead=company[0];
            field.Act(Action.Group,lead.Id);
            Vector2 Lead() => game.FriendlyMotion(lead,0,1).Position;
            var river=new Vector2(game.Map.Layout.middle[108],108);
            string variant=Value("-bench-variant");
            if (variant!=null)
            {
                Variant(variant);
                yield return Phase("field:"+variant,field,() => field.Rig.Frame(home),t => field.Rig.Center(Vector2.Lerp(home,river+new Vector2(30,10),t)));
                yield break;
            }
            yield return Phase("ground",field,() => field.Rig.Inspect(Lead(),false),t => field.Rig.Center(Lead()));
            yield return Phase("field",field,() => field.Rig.Frame(home),t => field.Rig.Center(Vector2.Lerp(home,river+new Vector2(30,10),t)));
            yield return Phase("district",field,() => field.Rig.Overview(),t => { });
            field.Act(Action.Speed);
            yield return Phase("field4x",field,() => field.Rig.Frame(Lead()),t => field.Rig.Center(Lead()));
        }

        static string Value(string name)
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
                    var volume=FindAnyObjectByType<UnityEngine.Rendering.Volume>();
                    if (volume && volume.sharedProfile.TryGet<UnityEngine.Rendering.Universal.Bloom>(out var bloom)) bloom.active=false;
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

        // A platoon holds the nearest farmhouse: roof lifted while selected,
        // hover outline and hint, two engineer visits, damage, then the chart.
        static IEnumerator Buildings(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            while (game.Inbound.Deliveries<2) game.Tick();
            game.Prebuild(Works.Barracks);
            Require(game.Deploy(Role.Line,out var platoon));
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && (house==null || (b.Door-platoon.Position).sqrMagnitude<(house.Door-platoon.Position).sqrMagnitude)) house=b;
            if (!game.Garrison(platoon,house)) throw new Exception("Hold order refused");
            for (int i=0;i<20*90 && house.Inside<Mathf.Min(house.Capacity,12);i++) game.Tick();
            for (int i=0;i<20*20;i++) game.Tick();
            field.Act(Action.Group,platoon.Id);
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

            var crew=game.Groups[0];
            for (int visit=0;visit<2;visit++)
            {
                Require(game.Fortify(house,crew));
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
            game.Move(platoon,held.Door+(held.Door-held.Center).normalized*18);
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
            Save(lens,target,"EnemyChart");
        }

        // Build a base by hand the way a player does: the menu, the ghost under
        // the cursor, the site, the frame, the finished barracks, a sandbag line
        // and the first platoon mustering there.
        static IEnumerator Base(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            while (game.Inbound.Deliveries<2) game.Tick();
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            var home=game.Map.Layout.home;
            Vector2 site=home;
            for (int i=0;i<600;i++)
            {
                float angle=i*2.39996f, reach=16+i*.2f;
                var p=home+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                if (game.CheckWork(Works.Barracks,p,p)==null) { site=p; break; }
            }
            field.Rig.Center(site+new Vector2(4,-2));
            field.Act(Action.Build);
            for (int i=0;i<20;i++) yield return null;
            field.Act(Action.Blueprint,(int)Works.Barracks);
            var spot=lens.WorldToScreenPoint(site.World(game.Map.Natural(site)));
            UnityEngine.InputSystem.LowLevel.InputState.Change(mouse.position,(Vector2)spot);
            for (int i=0;i<30;i++) yield return null;
            Save(lens,target,"Placing");
            float yaw=field.BuildYaw;
            field.Act(Action.Back);
            UnityEngine.InputSystem.LowLevel.InputState.Change(mouse.position,new Vector2(80,80));
            Require(game.Commission(Works.Barracks,site,site,game.Groups[0],yaw));
            Assignment job=game.WorksInProgress[game.WorksInProgress.Count-1];
            for (int i=0;i<20*120 && job.Progress<.2f;i++) game.Tick();
            for (int i=0;i<20;i++) yield return null;
            Save(lens,target,"Site");
            for (int i=0;i<20*120 && job.Progress<.65f;i++) game.Tick();
            for (int i=0;i<20;i++) yield return null;
            Save(lens,target,"Frame");
            for (int i=0;i<20*120 && game.Producer(Works.Barracks)==null;i++) game.Tick();
            Require(game.Producer(Works.Barracks)==null ? "Barracks never finished" : null);
            for (int i=0;i<20*30 && game.BuildError(Works.Sandbags)!=null;i++) game.Tick();
            var a=site+new Vector2(-7,-9);
            var b=a+new Vector2(12,0);
            for (int i=0;i<40 && game.CheckWork(Works.Sandbags,a,b)!=null;i++) { a+=new Vector2(1,-1); b=a+new Vector2(12,0); }
            Require(game.Commission(Works.Sandbags,a,b));
            for (int i=0;i<20*90 && game.Map.Defences.Count==0;i++) game.Tick();
            field.Act(Action.Buy,(int)Role.Line);
            for (int i=0;i<20*4;i++) game.Tick();
            for (int i=0;i<30;i++) yield return null;
            Save(lens,target,"Barracks");
            field.Act(Action.Tab,1);
            field.Act(Action.Build);
            field.Act(Action.Build);
            for (int i=0;i<10;i++) yield return null;
            Save(lens,target,"Defences");
            field.Act(Action.Back);

            // The two excavators dig a dragged line, then a branch dragged from
            // beside it: the branch joins the line and both zigzag.
            System.Collections.Generic.List<Vector2> line=null, branch=null;
            for (int i=0;i<400 && branch==null;i++)
            {
                float angle=i*2.39996f, reach=20+i*.25f;
                var p=site+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                var l=new System.Collections.Generic.List<Vector2>{ p, p+new Vector2(10,3), p+new Vector2(22,0) };
                var br=new System.Collections.Generic.List<Vector2>{ p+new Vector2(11,5.5f), p+new Vector2(14,15) };
                if (game.CheckPath(Works.Trench,l)==null && game.CheckPath(Works.Trench,br)==null) { line=l; branch=br; }
            }
            Require(line==null ? "No ground for the trench line" : null);
            Require(game.Commission(Works.Trench,line[0],line,0,new[]{ game.Groups[1] },false));
            Require(game.Commission(Works.Trench,branch[0],branch,0,new[]{ game.Groups[2] },false));
            for (int i=0;i<20*150 && game.WorksInProgress.Exists(w => w.Type==Works.Trench);i++) game.Tick();
            for (int i=0;i<20*3;i++) game.Tick();
            field.Rig.Inspect(line[0]+new Vector2(11,5),false);
            for (int i=0;i<40;i++) yield return null;
            Save(lens,target,"Trenches");
            field.Rig.Inspect(branch[0]+new Vector2(0,1.5f),true);
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"TrenchJunction");
        }

        // Model detail at the closest zooms: a platoon and a carrier at the
        // forward base, the command post, and a farmhouse.
        static IEnumerator CloseUp(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            for (int i=0;i<3100;i++) game.Tick();
            game.Prebuild(Works.Barracks);
            game.Prebuild(Works.MotorPool);
            var home=game.Map.Layout.home;
            Group platoon=null, carrier=null;
            foreach (Role type in new[]{ Role.Line,Role.Warden })
            {
                Require(game.Deploy(type,out var group));
                game.Move(group,home+new Vector2(type==Role.Line ? 6 : 12,-8));
                if (type==Role.Line) platoon=group; else carrier=group;
            }
            var parked=home+new Vector2(12,-8);
            for (int i=0;i<20*150 && (carrier.Position-parked).magnitude>3;i++) game.Tick();
            var shots=new (string,Vector2,bool)[]{ ("CloseSoldiers",platoon.Position,true), ("CloseCarrier",carrier.Position,true),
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
            game.Company.Supplies+=4000;
            game.Company.Personnel+=500;
            game.Prebuild(Works.Barracks);
            game.Prebuild(Works.MotorPool);
            field.Act(Action.Speed);
            var roles=new[]{ Role.Line,Role.Line,Role.Guard,Role.Medic,Role.Line,Role.Warden,Role.Line,Role.Scout,Role.Line,Role.Guard,Role.Line,Role.Medic };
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
                    // The diggers lay a trench line a little further out each time.
                    if (dug<6 && t>40)
                    {
                        var at=home+new Vector2(26+dug*9,-24+(dug%2)*48);
                        var line=new System.Collections.Generic.List<Vector2>{ at,at+new Vector2(4,14),at+new Vector2(-2,30) };
                        if (game.CheckPath(Works.Trench,line)==null &&
                            game.Commission(Works.Trench,at,line,0,new[]{ game.Groups[1+dug%2] },true)==null) ++dug;
                        else ++dug;
                    }
                }
                if (t-moved>40)
                {
                    moved=t;
                    // Push to the middle, then on to FOB Thorn after six minutes.
                    var goal=t<360 ? middle : thorn;
                    for (int i=3;i<game.Groups.Count;i++)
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
                        case 1: if (game.Groups.Count>3) field.Rig.Inspect(game.FriendlyMotion(game.Groups[game.Groups.Count-1],0,1).Position,true); break;
                        case 2: field.Rig.Overview(); break;
                        case 3: field.Rig.Frame(middle); break;
                        case 4: field.Rig.Frame(thorn); break;
                        default: if (game.Groups.Count>4) field.Rig.Inspect(game.FriendlyMotion(game.Groups[4],0,1).Position,false); break;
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
        }

        // The resident force raises its own base and walks out from it. A scout
        // watches FOB Thorn grow; then the first attack comes at FOB Alder.
        static IEnumerator Enemy(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var home=game.Company.Yard;
            var thorn=game.Rival.Sites[0].Position;
            for (int i=0;i<20*270;i++) game.Tick();
            var post=thorn+(home-thorn).normalized*40;
            if (game.Map.Routes.Nearest(post,Travel.Foot,out var open,10)) post=open;
            game.StageCheck(1,Role.Scout,post);
            for (int i=0;i<20*3;i++) game.Tick();
            field.Rig.Frame(Vector2.Lerp(thorn,post,.45f));
            for (int i=0;i<40;i++) yield return null;
            Save(lens,target,"EnemyBase");
            Section raider=null;
            for (int i=0;i<20*600 && raider==null && game.Winner==0;i++)
            {
                game.Tick();
                if (i%20!=0) continue;
                foreach (var s in game.Teams(-1))
                    if (s.Role==Role.Line && !s.Safe && (s.Position-home).sqrMagnitude<48*48) { raider=s; break; }
            }
            Require(raider==null ? $"No attack reached FOB Alder by {game.Seconds:F0} s" : null);
            for (int i=0;i<20*4;i++) game.Tick();
            field.Rig.Frame(Vector2.Lerp(home,raider.Position,.55f));
            for (int i=0;i<40;i++) yield return null;
            Save(lens,target,"EnemyAttack");
            field.Act(Action.Chart);
            yield return null;
            Save(lens,target,"EnemyChart");
            field.Act(Action.Chart);
        }

        // Start in contact so captures can follow actual event times, rather
        // than guessing when distant reinforcements will reach a building.
        static IEnumerator Firefight(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var axis=field.Rig.Right;
            var across=field.Rig.North;
            Vector2 center=default;
            for (int z=47;z<216 && center==default;z+=2)
            for (int x=32;x<95;x+=2)
            {
                var q=new Vector2(x,z);
                if ((q-game.Map.Layout.home).sqrMagnitude<45*45 || !game.Map.ClearPlot(q,12)) continue;
                if (!game.Map.ClearView(q-axis*10,1.5f,q+axis*10,1.5f)) continue;
                center=q;
                break;
            }
            Require(center==default ? "No open field for combat check" : null);
            var left=center-axis*7;
            var right=center+axis*7;
            game.Map.Fence(Works.Sandbags,right-axis-across*5,right-axis+across*4);
            for (int i=-4;i<2;i++) game.Map.Excavate(left-axis+i*across,left-axis+(i+1)*across);
            var first=game.StageCheck(1,Role.Line,left);
            var second=game.StageCheck(-1,Role.Line,right);
            foreach (var p in second.People) p.Facing=-axis;
            foreach (var p in first.People) p.Facing=axis;
            field.Rig.Center(center-axis*1.3f);
            field.Rig.Inspect(center-axis*1.3f,false);
            bool exchange=false,flight=false,dive=false,blast=false,smoke=false,rescue=false;
            Section flank=null;
            for (int frame=0;frame<1800;frame++)
            {
                yield return null;
                if (!exchange && frame>=55)
                {
                    bool blue=false,red=false;
                    foreach (var shot in game.Shots)
                        if (game.Ticks-shot.Tick<=2)
                        { blue|=shot.Side>0; red|=shot.Side<0; }
                    if (blue && red) { Save(lens,target,"Firefight"); exchange=true; }
                }
                foreach (var round in game.Grenades)
                {
                    if (!flight && game.Ticks-round.Tick==10) { Save(lens,target,"FirefightThrow"); flight=true; }
                    if (!blast && game.Ticks-round.Explosion==2) { Save(lens,target,"FirefightBlast"); blast=true; }
                    if (!smoke && game.Ticks-round.Explosion==9) { Save(lens,target,"FirefightSmoke"); smoke=true; }
                }
                if (!dive)
                    foreach (var p in first.People)
                        if (p.DiveUntil-game.Ticks==7) { Save(lens,target,"FirefightDive"); dive=true; break; }
                if (!exchange || !smoke || !flight) continue;
                // A casualty on the open flank. The section must notice,
                // assign a helper and find its own route back to cover.
                if (frame>=390 && flank==null)
                {
                    flank=game.StageCheck(1,Role.Medic,left+across*7);
                    flank.People[1].Wound(true);
                }
                foreach (var p in (flank ?? first).People)
                    if (!rescue && p.Duty==Duty.Carrying)
                    {
                        field.Rig.Inspect(p.Position,true);
                        for (int i=0;i<25;i++) yield return null;
                        field.Rig.Center(p.Position);
                        Save(lens,target,"FirefightRescue");
                        rescue=true;
                    }
                if (rescue) break;
            }
            Require(exchange && flight && blast && rescue ? null :
                $"combat at {center}: exchange={exchange} flight={flight} blast={blast} rescue={rescue}");
        }

        // Ten units of the company walking, two enemy groups ahead of them.
        // Measures how steadily unit labels and counters follow their units
        // with the camera still and while the wheel zooms out, records the
        // zoom-out, saves the three zooms and picks units by their counters.
        static IEnumerator Zoom(FieldGame field,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var hud=FindAnyObjectByType<FieldHud>();
            var mouse=UnityEngine.InputSystem.Mouse.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
            mouse.MakeCurrent();
            var rest=new Vector2(1110,14);
            Point(mouse,rest);
            while (game.Inbound.Deliveries<2) game.Tick();
            game.Prebuild(Works.Barracks);
            game.Prebuild(Works.MotorPool);
            foreach (var role in new[]{Role.Line,Role.Line,Role.Scout,Role.Medic,Role.Guard,Role.Warden,Role.Line})
            {
                for (int i=0;i<20*600 && game.RecruitError(role)!=null && game.RecruitError(role).StartsWith("Need");i++) game.Tick();
                Require(game.Deploy(role,out _));
            }
            Require(game.Groups.Count==10 ? null : $"{game.Groups.Count} units, wanted 10");
            // A loose column heading east; the enemy waits beyond its end.
            var home=game.Map.Layout.home;
            var goal=new Vector2(150,116);
            for (int i=0;i<game.Groups.Count;i++)
            {
                var g=game.Groups[i];
                var spot=goal+new Vector2((i%3-1)*9,(i/3-1.5f)*9);
                if (game.Map.Routes.Nearest(spot,g.Stats.Travel,out var free,12)) spot=free;
                if (!game.Move(g,spot)) Debug.Log($"ZOOM {g.Call} could not be sent to {spot}");
            }
            game.StageCheck(-1,Role.Line,goal+new Vector2(34,20));
            game.StageCheck(-1,Role.Scout,goal+new Vector2(40,-16));
            for (int i=0;i<20*12;i++) game.Tick();
            for (int i=0;i<10;i++) yield return null;

            Vector2 Middle()
            {
                var sum=Vector2.zero;
                foreach (var g in game.Groups) sum+=g.Position;
                return sum/game.Groups.Count;
            }
            field.Rig.Inspect(game.Groups[3].Position,false);
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"ZoomGround");
            field.Rig.Frame(Middle());
            for (int i=0;i<60;i++) yield return null;
            Save(lens,target,"ZoomField");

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
                    for (int id=0;id<game.Groups.Count;id++)
                    {
                        zoom.Add(id,hud.CounterShown(id),hud.CounterCentre(id),hud.CounterPlace(id),hud.CounterHops(id),hud.CounterGliding(id));
                        zoomUnits.Add(id,hud.CounterShown(id),hud.CounterCentre(id),hud.UnitCentre(id),hud.CounterHops(id),hud.CounterGliding(id));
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
                    counters.Add(id,hud.CounterShown(id),hud.CounterCentre(id),hud.UnitCentre(id),hud.CounterHops(id),hud.CounterGliding(id));
            }
            counters.Report(1.45f,1);

            // Picking: a click on a counter, Shift-click, a double-click for
            // every unit of that kind, a box around counters, empty ground.
            Vector2 At(Group g) { Require(hud.CounterScreen(g.Id,out var c) ? null : g.Call+" has no counter"); return c; }
            var first=game.Groups[3];
            yield return Click(mouse,At(first));
            Require(field.Selection.Count==1 && field.First==first ? null : "a click on a counter did not pick its unit");
            var second=game.Groups[5];
            yield return Click(mouse,At(second),true);
            Require(field.Selection.Count==2 && field.Selection.Contains(second) ? null : "Shift-click did not add a unit");
            yield return Click(mouse,At(second),true);
            Require(field.Selection.Count==1 && !field.Selection.Contains(second) ? null : "Shift-click did not take a unit away");
            for (int i=0;i<30;i++) yield return null;
            yield return Click(mouse,At(first));
            yield return Click(mouse,At(first));
            int lines=0;
            foreach (var g in game.Groups) if (g.Role==first.Role && game.CanOrder(g) && hud.CounterShown(g.Id)) ++lines;
            Require(field.Selection.Count==lines && lines>1 ? null : $"double-click picked {field.Selection.Count} of {lines} {first.Role}");
            Debug.Log($"ZOOM picking: click, Shift-click and a double-click for all {lines} {first.Role} units in view");
            // Empty ground: the spot in the open field farthest from every counter.
            var open=Vector2.zero;
            float clearest=0;
            for (float x=360;x<1050;x+=30)
            for (float y=260;y<700;y+=30)
            {
                float nearest=float.MaxValue;
                foreach (var g in game.Groups) nearest=Mathf.Min(nearest,(At(g)-new Vector2(x,y)).sqrMagnitude);
                if (nearest>clearest) { clearest=nearest; open=new Vector2(x,y); }
            }
            yield return Click(mouse,open);
            Require(field.Selection.Count==0 ? null : "clicking empty ground kept the selection");
            var corner=new Vector2(float.MaxValue,float.MaxValue);
            var far=new Vector2(float.MinValue,float.MinValue);
            foreach (var g in game.Groups) { var c=At(g); corner=Vector2.Min(corner,c); far=Vector2.Max(far,c); }
            yield return Drag(mouse,corner-new Vector2(8,8),far+new Vector2(8,8));
            int orderable=0;
            foreach (var g in game.Groups) if (game.CanOrder(g)) ++orderable;
            Require(field.Selection.Count==orderable ? null : $"a box around the counters picked {field.Selection.Count} of {orderable}");
            Debug.Log($"ZOOM box around the counters picked all {orderable} units");


            // The enemy comes into view; reports age once it is out of sight.
            for (int i=0;i<20*120 && game.Headquarters.Contacts.Count<2;i++) game.Tick();
            Debug.Log($"ZOOM {game.Headquarters.Contacts.Count} enemy reports at {game.Seconds:F0} s");
            Require(game.Headquarters.Contacts.Count>=2 ? null : "no enemy reports for the capture");
            for (int i=0;i<20*6;i++) game.Tick();
            field.Selection.Clear();
            field.Selection.Add(game.Groups[3]);
            field.Selection.Add(game.Groups[4]);
            Point(mouse,rest);
            for (int i=0;i<30;i++) yield return null;
            Point(mouse,At(game.Groups[6]));
            for (int i=0;i<20;i++) yield return null;
            Save(lens,target,"ZoomWide");
            Point(mouse,rest);
            field.Rig.Overview();
            for (int i=0;i<90;i++) yield return null;
            Save(lens,target,"ZoomDistrict");
            Destroy(pixels);

            // A name on the card looks once and leaves the camera free; I rides
            // along, the wheel then zooms on that person, and panning ends it.
            field.Selection.Clear();
            field.Selection.Add(game.Groups[3]);
            field.Act(Action.Person,2);
            for (int i=0;i<40;i++) yield return null;
            Require(!field.Following && field.SelectedPerson==2 ? null : "a name on the card started following");
            field.Act(Action.Inspect,2);
            for (int i=0;i<60;i++) yield return null;
            Require(field.Following && field.Rig.Span<8 ? null : $"I did not ride along (span {field.Rig.Span:F1})");
            var rider=game.FriendlyMotion(game.Groups[3],2,1).Position;
            field.Rig.Steer(1/60f,new CameraInput{ Wheel=-3, Pointer=new Vector2(40,40) });
            for (int i=0;i<40;i++) yield return null;
            float off=(field.Rig.Focus-game.FriendlyMotion(game.Groups[3],2,1).Position).magnitude;
            Require(field.Following && off<3 ? null : $"zooming while following lost the person ({off:F1} m off)");
            Require(field.Rig.Span>8 ? null : "the wheel did not zoom while following");
            var keyboard=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState(UnityEngine.InputSystem.Key.D));
            for (int i=0;i<6;i++) yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keyboard,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            for (int i=0;i<6;i++) yield return null;
            Require(!field.Following ? null : "panning did not end following");
            Debug.Log($"ZOOM following: a name looks once, I rides along, the wheel zooms on the person ({off:F1} m off), panning ends it; started at {rider}");
            field.Act(Action.Frame);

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
        }

        static void Point(UnityEngine.InputSystem.Mouse mouse,Vector2 at,float wheel = 0,bool left = false)
        {
            var state=new UnityEngine.InputSystem.LowLevel.MouseState{ position=at, scroll=new Vector2(0,wheel) };
            if (left) state=state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse,state);
        }

        static IEnumerator Click(UnityEngine.InputSystem.Mouse mouse,Vector2 at,bool shift = false)
        {
            var keys=UnityEngine.InputSystem.Keyboard.current ?? UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Keyboard>();
            var held=new UnityEngine.InputSystem.LowLevel.KeyboardState(shift ? new[]{UnityEngine.InputSystem.Key.LeftShift} : new UnityEngine.InputSystem.Key[0]);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,held);
            Point(mouse,at);
            yield return null;
            yield return null;
            Point(mouse,at,0,true);
            yield return null;
            Point(mouse,at);
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(keys,new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return null;
        }

        static IEnumerator Drag(UnityEngine.InputSystem.Mouse mouse,Vector2 from,Vector2 to)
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
            var group=field.First;
            if (group==null || group.ActiveOrder || group.People.Length!=12)
                throw new Exception("Recruitment should muster an idle platoon");
            Time.captureFramerate=30;
            field.Rig.Inspect(group.Position,false);
            var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../../../.captures"));
            Directory.CreateDirectory(folder);
            using (var film=File.Create(Path.Combine(folder,"FieldMovement.mjpeg")))
            {
                for (int n=0;n<450;++n)
                {
                    if (n==30) field.Issue(new Vector2(122,109));
                    var center=Vector2.zero;
                    for (int i=0;i<group.People.Length;++i) center+=field.Game.FriendlyMotion(group,i,1).Position;
                    var look=center/group.People.Length+new Vector2(1,1.5f);
                    field.Rig.Center(Vector2.Lerp(field.Rig.Focus,look,.19f));
                    yield return null;
                    Capture(field.Rig.Lens,target,pixels);
                    byte[] frame=pixels.EncodeToJPG(90);
                    film.Write(frame,0,frame.Length);
                }
            }
            Destroy(pixels);
        }

        static void Capture(Camera camera,RenderTexture buffer,Texture2D pixels)
        {
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var previous=RenderTexture.active;
            RenderTexture.active=buffer;
            pixels.ReadPixels(new Rect(0,0,buffer.width,buffer.height),0,0);
            RenderTexture.active=previous;
        }

        static void Save(Camera camera,RenderTexture buffer,string name)
        {
            var pixels=new Texture2D(buffer.width,buffer.height,TextureFormat.RGB24,false);
            Capture(camera,buffer,pixels);
            string dest=Path.GetFullPath(Path.Combine(Application.dataPath,"../../"+name+".png"));
            File.WriteAllBytes(dest,pixels.EncodeToPNG());
            Destroy(pixels);
        }
    }
}
#endif

#if UNITY_EDITOR || UNITY_STANDALONE_OSX
namespace Siltline
{
    public sealed partial class Skirmish
    {
        // Place the two sides of a controlled encounter without a cross-map
        // approach. Keep this opposing section out of the resident's orders.
        internal Section StageCheck(int side,Role role,Vector2 center)
        {
            var s=Add(side,role,side>0 ? role==Role.Medic ? "Field" : "Brook" : "Reed",center);
            if (side<0)
            {
                s.NextReport=int.MaxValue;
                ResidentDesk.Units[s.Id].Busy=true;
            }
            foreach (var p in s.People) p.Facing=Vector2.right*side;
            return s;
        }
    }
}
#endif
