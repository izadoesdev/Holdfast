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
            else if (Flag("-check-motion"))
                yield return Crossing(field,target);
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
