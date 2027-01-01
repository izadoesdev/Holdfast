#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Profiler=UnityEngine.Profiling.Profiler;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static IEnumerator WindowBench()
        {
            // Real window and swap chain, so the GPU and render thread count.
            InstallStamps();
            yield return Frames(25);
            yield return Bench();
            Debug.Log("Bench complete");
        }

        // The field keeps running behind the map. Count its work separately from the canvas.
        static IEnumerator MapCost(string name,bool drag=false)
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
                if (drag) Point(center+Vector2.right*(2*Mathf.Min(i,count-1-i)),middle:true);
                double start=Time.realtimeSinceStartupAsDouble;
                yield return null;
                wall[i]=(Time.realtimeSinceStartupAsDouble-start)*1000;
                draw[i]=hud.BuildMs;
                world[i]=field.FieldMs+field.MarksMs;
                peak=Math.Max(peak,hud.ChartQuads());
            }
            if (mouse!=null) { yield return PointFor(center); }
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
        static IEnumerator Bench()
        {
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            if (Application.isBatchMode)
            {
                // A locked or sleeping screen never shows a frame. Draw this Mac's full screen into a picture.
                offscreen=CaptureBuffer(3024,1964);
                SetupCapture(offscreen);
            }
            if (Value("-bench-fleet") is string unit)
            {
                yield return FleetBench((Role)Enum.Parse(typeof(Role),unit));
                yield break;
            }
            if (Flag("-bench-map"))
            {
                yield return MapBench();
                yield break;
            }
            if (Flag("-bench-houses"))
            {
                yield return HousesBench();
                yield break;
            }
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
                yield return Phase("field:"+variant,() => rig.Frame(home),t => rig.Center(Vector2.Lerp(home,market+new Vector2(30,10),t)));
                yield break;
            }
            yield return Phase("ground",() => rig.Inspect(Lead(),false),t => rig.Center(Lead()));
            yield return Phase("field",() => rig.Frame(home),t => rig.Center(Vector2.Lerp(home,market+new Vector2(30,10),t)));
            yield return Phase("district",() => rig.Overview(),t => { });
            field.Act(Action.Speed);
            yield return Phase("field4x",() => rig.Frame(Lead()),t => rig.Center(Lead()));
        }

        // -bench-houses: what four open houses with a squad in each cost a frame, against the same four shut.
        static IEnumerator HousesBench()
        {
            var fitted=game.Structures.Where(b => b.Capacity>0 && b.Shell?.cover1.Length>0).ToArray();
            Require(fitted.Length>=4 ? null : $"only {fitted.Length} houses have their inside");
            Structure[] Around(Structure b) => fitted.OrderBy(o => (o.Center-b.Center).sqrMagnitude).Take(4).ToArray();
            float Reach(Structure b) => (Around(b)[3].Center-b.Center).magnitude;
            var middle=fitted.OrderBy(Reach).First();
            var houses=Around(middle);
            var squads=new List<Section>();
            foreach (var house in houses)
            {
                var squad=game.StageCheck(1,Role.Line,house.Door);
                Require(game.Garrison(game.Groups.First(g => g.Id==squad.Id),house) ? null : "No squad could hold "+house.Name);
                squads.Add(squad);
            }
            game.AdvanceUntil(90*Production.TicksPerSecond,()=>!squads.Any(s => s.People.Any(p => p.Mobile && !p.AtPost)));
            if (!field.Paused) field.Act(Action.Pause);
            float span=Mathf.Max(60,2.4f*Reach(middle)+20);
            Debug.Log($"BENCH houses {string.Join(", ",houses.Select(b => $"{b.Model} {b.Inside}"))}, span {span:F0} m");
            foreach (var pass in new[]{ 1,2 })
            foreach (bool open in new[]{ false,true })
            {
                field.Selection.Clear();
                if (open) foreach (var squad in squads) field.Selection.Add(game.Groups.First(g => g.Id==squad.Id));
                yield return Phase($"houses-{(open ? "open" : "shut")}-{pass}",() => rig.Frame(middle.Center,span),t => { });
                Require(houses.All(b => field.OpenRoofs.Contains(b.Id)==open) ? null : $"houses were not {(open ? "open" : "shut")}");
            }
        }

        // -bench-map, with -batchmode: what the painted land costs a frame. One drawing of it is over too quickly to time, so what the
        // corner, the whole district and a town show is drawn two hundred times over. The haze is what the same still frame saves
        // without it. Then both sides fight at four times the speed, for the frames in which the front moves.
        static IEnumerator MapBench()
        {
            Require(offscreen ? null : "-bench-map needs -batchmode");
            field.Restart(new MatchRules(BattleMode.TownControl,versus:true));
            game.EnableDuel();
            game.AdvanceSeconds(4*60);
            var town=game.Towns.OrderBy(t => (t.Center-game.Map.Size.Center).sqrMagnitude).First();
            double spent=0;
            IEnumerator Draw(int count)
            {
                for (int i=-4;i<count;i++)
                {
                    if (i==0) spent=-GpuMs();
                    pendingStill=() => Capture(offscreen);
                    yield return null;
                    queued.Enqueue(AsyncGPUReadback.Request(offscreen,0,0,1,0,1,0,1));
                    if (queued.Count>2) queued.Dequeue().WaitForCompletion();
                }
                spent=(spent+GpuMs())/count;
            }
            string Middle(double[] costs)
            {
                Array.Sort(costs);
                return $"{costs[costs.Length/2]:F3} ms of the GPU a frame ({costs[0]:F3} to {costs[^1]:F3})";
            }
            IEnumerator Land(string name)
            {
                yield return Draw(60);
                var (land,ink)=hud.DrawnLand();
                double Repeat(int times)
                {
                    using var commands=new CommandBuffer();
                    commands.SetRenderTarget(offscreen);
                    commands.SetViewProjectionMatrices(Matrix4x4.identity,Matrix4x4.Ortho(0,offscreen.width,-offscreen.height,0,-1,1));
                    commands.SetGlobalFloat("unity_GUIZTestMode",(float)CompareFunction.Always);
                    for (int i=0;i<times;i++) commands.DrawMesh(land,Matrix4x4.identity,ink);
                    double before=GpuMs();
                    Graphics.ExecuteCommandBuffer(commands);
                    queued.Enqueue(AsyncGPUReadback.Request(offscreen,0,0,1,0,1,0,1));
                    return GpuMs()-before;
                }
                var costs=new double[5];
                for (int i=0;i<costs.Length;i++) costs[i]=(Repeat(201)-Repeat(1))/200;
                Debug.Log($"BENCH map {name}: land {Middle(costs)}, all of the frame {spent:F2} ms, interface built in {hud.BuildMs:F2} ms");
                Destroy(land);
            }
            field.Act(Action.Pause);
            rig.Frame(town.Center,130);
            yield return Land("corner");
            field.Act(Action.Chart);
            yield return Land("whole");
            hud.ShowDistrict(town.Center,520);
            yield return Land("town");
            field.Act(Action.Chart);

            rig.Frame(town.Center,200);
            int sight=Shader.PropertyToID("_SightState");
            void Lift(ScriptableRenderContext context,Camera camera) => Shader.SetGlobalVector(sight,default);
            var haze=new double[5];
            for (int i=0;i<haze.Length;i++)
            {
                yield return Draw(60);
                haze[i]=spent;
                var state=Shader.GetGlobalVector(sight);
                RenderPipelineManager.beginCameraRendering+=Lift;
                yield return Draw(60);
                RenderPipelineManager.beginCameraRendering-=Lift;
                Shader.SetGlobalVector(sight,state);
                haze[i]-=spent;
            }
            Debug.Log($"BENCH map haze: {Middle(haze)}, all of the frame without it {spent:F2} ms");

            field.Act(Action.Pause);
            field.Act(Action.Speed);
            Timings.On=true;
            yield return Phase("front",Timings.Reset,t => { },900);
            Debug.Log("BENCH map front on the main thread, "+Timings.Report(Timings.Part.Front,Timings.Part.Front));
        }

        static double ProcessMiB()
        {
            Require(Held(out var info) ? null : "Physical footprint unavailable");
            return info.Footprint/(1024.0*1024);
        }

        // Runs before the scene, while nothing else holds the model, its paint or its meshes.
        static void FleetLoad(string unit)
        {
            string model=Profile.Roster[(int)(Role)Enum.Parse(typeof(Role),unit)].Model;
            // Every vehicle shares this shader, so it isn't part of one model's price.
            Require(Resources.Load<Shader>("Field/Glazing") ? null : "Missing vehicle shader");
            for (int run=1;run<=2;run++)
            {
                double before=ProcessMiB();
                var clock=System.Diagnostics.Stopwatch.StartNew();
                var skins=Resources.Load<GameObject>("Field/Models/"+model).GetComponentsInChildren<Renderer>(true);
                var paints=skins.SelectMany(r => r.sharedMaterials).Distinct().ToArray();
                var meshes=skins.Select(r => r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh)
                    .Where(m => m).Distinct().ToArray();
                var maps=paints.SelectMany(m => m.GetTexturePropertyNameIDs().Select(m.GetTexture)).Where(t => t).Distinct().ToArray();
                double load=clock.Elapsed.TotalMilliseconds;
                double added=ProcessMiB()-before;
                double geometry=meshes.Sum(m => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m))/(1024.0*1024);
                double paint=maps.Sum(t => (double)GraphicsFormatUtility.ComputeMipChainSize(t.width,t.height,t.graphicsFormat,t.mipmapCount))/(1024*1024);
                long triangles=meshes.Sum(m => Enumerable.Range(0,m.subMeshCount).Sum(i => (long)m.GetIndexCount(i)/3));
                Debug.Log($"BENCH fleet load {run}: {model} {load:F1} ms, {skins.Length} parts, {meshes.Length} meshes, {triangles} triangles in every detail level "+
                    $"{geometry:F1} MiB, {paints.Length} materials, {maps.Length} textures {paint:F1} MiB, process {added:F1} MiB");
                if (run==2) break;
                // Materials go too: one left behind keeps pointing at paint that is gone.
                foreach (var part in paints.Cast<UnityEngine.Object>().Concat(meshes).Concat(maps)) Resources.UnloadAsset(part);
            }
        }

        // -bench-fleet Tank: what one vehicle model costs. Load it twice, then measure
        // open desert and 1, 10 and 30 of them driving and firing at close and opening
        // zoom. To compare two models, alternate runs of two players built from each.
        // -bench-fleet Line marches and fires whole squads: thirty of them are two hundred soldiers.
        static IEnumerator FleetBench(Role role)
        {
            field.Restart(new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.Union));
            yield return null;
            yield return CleanView();
            yield return Frames(90);
            Debug.Log($"BENCH fleet {Profile.Roster[(int)role].Model} {lens.pixelWidth}x{lens.pixelHeight}, field ready at {Time.realtimeSinceStartup:F2} s, {ProcessMiB():F1} MiB");

            const int abreast=5;
            var ahead=(rig.Right-rig.North*.52f).normalized;
            var across=Vector2.Perpendicular(ahead);
            // The last crew fires 70 m beyond the end of its drive. Keep that on the map.
            var origin=game.OpenField(ahead,q => q.y+ahead.y*150>24 && q.x+ahead.x*150<game.Map.Width-24 &&
                game.Map.ClearPlot(q,24) && game.Map.ClearPlot(q+ahead*46,24),district:true);
            var fleet=new List<Person>();
            var target=new Section(0,-1,Role.Line,"Cue",origin,-1,game.Map,0).Leader;
            int order=0, fired=0;
            // Two rows of the first ten stand in the middle of the block of thirty.
            Vector2 Slot(int i,float along) => origin+across*((i%abreast-(abreast-1)*.5f)*8.6f)+ahead*(((i/abreast+1)/2*(i/abreast%2==0 ? 1 : -1))*13f+along);
            Vector2 Middle()
            {
                if (fleet.Count==0) return origin;
                var sum=Vector2.zero;
                foreach (var p in fleet) sum+=p.Position;
                return sum/fleet.Count;
            }
            // A squad keeps its own spacing round the leader. A crew is just the driver.
            Person[] Crew(Person p) => p.Team.Stats.Human ? p.Team.People : new[]{p};
            void Send(Person lead,Vector2 to)
            {
                foreach (var p in Crew(lead)) p.Accept(game.Map,to+(p.Slot==0 ? default : new Vector2((p.Slot%3-1)*2.1f,-(p.Slot/3+.6f)*2.3f)),order);
            }
            void Fire()
            {
                // Each crew fires every three seconds, one after another.
                for (int i=0;i<fleet.Count;i++)
                {
                    if ((game.Ticks+i*7)%(3*Production.TicksPerSecond)!=0 || fired==game.Ticks*64+i) continue;
                    fired=game.Ticks*64+i;
                    foreach (var p in Crew(fleet[i]))
                    {
                        target.Position=p.Position+ahead*70;
                        game.ReplayShot(p,target);
                    }
                }
            }
            // A headless player draws only what it is told to, so load and memory need it drawn.
            IEnumerator Drawn(int frames,System.Action<int,double> each=null)
            {
                for (int i=0;i<frames;i++)
                {
                    double at=Time.realtimeSinceStartupAsDouble;
                    if (offscreen) pendingStill=() => Capture(offscreen);
                    yield return null;
                    if (offscreen) UnityEngine.Rendering.AsyncGPUReadback.Request(offscreen,0,0,1,0,1,0,1).WaitForCompletion();
                    each?.Invoke(i,(Time.realtimeSinceStartupAsDouble-at)*1000);
                }
            }
            // -bench-memory: what the fleet holds on to. Seen from far with the light running gear,
            // then at opening zoom with the bending tracks, then from far again.
            if (Flag("-bench-memory"))
            {
                // Every byte counter this player offers. Each pass prints what moved by a megabyte or more.
                var handles=new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
                Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
                var held=new List<(string name,ProfilerRecorder rec)>();
                foreach (var h in handles)
                {
                    var d=Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h);
                    if (d.UnitType==ProfilerMarkerDataUnit.Bytes) held.Add((d.Name,ProfilerRecorder.StartNew(d.Category,d.Name)));
                }
                var last=new double[held.Count];
                IEnumerator Hold(string name,float span,float seconds=0)
                {
                    var levels=new List<double>();
                    double until=Time.realtimeSinceStartupAsDouble+seconds;
                    rig.Frame(Middle(),span);
                    do
                    {
                        levels.Clear();
                        yield return Drawn(180,(i,_) =>
                        {
                            rig.Frame(Middle(),span);
                            if (i>=120) levels.Add(ProcessMiB());
                        });
                    }
                    while (Time.realtimeSinceStartupAsDouble<until);
                    var bent=FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)
                        .Where(skin => skin.enabled && skin.sharedMesh && skin.name.StartsWith(Profile.Roster[(int)role].Model+"_",StringComparison.Ordinal)).ToArray();
                    Debug.Log($"BENCH memory {name}: {levels.Average():F0} MiB, graphics {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver()/(1024.0*1024):F0} MiB, "+
                        $"{fleet.Count} vehicles, {bent.Length} bending parts on, {bent.Sum(skin => (long)skin.sharedMesh.vertexCount)} vertices");
                    var moved=new System.Text.StringBuilder();
                    for (int i=0;i<held.Count;i++)
                    {
                        double now=Math.Max(held[i].rec.CurrentValue,held[i].rec.LastValue)/(1024.0*1024);
                        if (Math.Abs(now-last[i])>=1) moved.Append($" | {held[i].name} {last[i]:F0} > {now:F0}");
                        last[i]=now;
                    }
                    Debug.Log($"BENCH memory {name}, {held.Count} counters:{moved}");
                }
                yield return Hold("no vehicles, far",240);
                yield return Hold("no vehicles, close",42);
                while (fleet.Count<30)
                {
                    var p=game.StageCheck(1,role,Slot(fleet.Count,0)).Leader;
                    p.Facing=p.PreviousFacing=ahead;
                    fleet.Add(p);
                    if (fleet.Count is not (10 or 30)) continue;
                    // The view puts the bending tracks away ten real seconds after the last close look.
                    yield return Hold($"{fleet.Count} far",240);
                    yield return Hold($"{fleet.Count} close",42);
                    yield return Hold($"{fleet.Count} far for a moment",240);
                    yield return Hold($"{fleet.Count} close again",42);
                    yield return Hold($"{fleet.Count} far for fifteen seconds",240,15);
                    yield return Hold($"{fleet.Count} close after that",42);
                }
                yield break;
            }
            foreach (int count in new[]{0,1,10,30})
            {
                double before=ProcessMiB();
                while (fleet.Count<count)
                {
                    var p=game.StageCheck(1,role,Slot(fleet.Count==0 ? 2 : fleet.Count==2 ? 0 : fleet.Count,0)).Leader;
                    p.Facing=p.PreviousFacing=ahead;
                    // Rounds land on the tanks in front. Nobody may burn, or two models draw different scenes.
                    p.Injuries=int.MinValue/2;
                    fleet.Add(p);
                    if (count>1) continue;
                    // The first appearance uploads the model and builds its pipelines.
                    rig.Frame(origin,18);
                    double worst=0;
                    yield return Drawn(40,(_,ms) => worst=Math.Max(worst,ms));
                    Debug.Log($"BENCH fleet first appearance: worst frame {worst:F1} ms");
                }
                yield return Drawn(60);
                foreach (float span in new[]{18f,42f})
                foreach (bool firing in count>0 ? new[]{false,true} : new[]{false})
                {
                    ++order;
                    for (int i=0;i<fleet.Count;i++)
                        Send(fleet[i],Slot(i==0 ? 2 : i==2 ? 0 : i,order%2==0 ? 0 : 46));
                    yield return Phase($"fleet {count}@{span:F0} {(firing ? "firing" : "driving")}",() => rig.Frame(Middle(),span),_ =>
                    {
                        rig.Center(Middle());
                        foreach (var p in fleet) p.Crew=default;
                        if (firing) Fire();
                    },600);
                    if (offscreen) Save($"Fleet{count}At{span:F0}{(firing ? "Firing" : "")}",offscreen,true);
                }
                if (count>0) Debug.Log($"BENCH fleet {count} seen close: {ProcessMiB()-before:F1} MiB more, {ProcessMiB():F1} in all");
            }
        }

        // -siltline-hitch: the camera tour a player makes in the first minutes,
        // in a window at real frame pacing (-batchmode draws nothing real, so it
        // only proves the tour runs). Every frame over
        // 25 ms is logged with the engine markers that ran in it (development
        // builds), and each leg reports its count and worst frame. The tour
        // crosses every level-of-detail threshold, opens the whole district,
        // then brings every unit kind of both sides, the bases and a firefight
        // into view for the first time, and ends with the battle's report, the
        // look back from it and the way back. -hitch-trace <file> also records every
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

        static readonly List<(string name,ProfilerRecorder rec,bool wait)> markers=new();

        static void StartMarkers()
        {
            if (!Debug.isDebugBuild) return;
            var handles=new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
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

        static IEnumerator Hitches()
        {
            if (FieldWarmup.TraceMisses)
                Require(FieldWarmup.Misses!=null ? null : "No active cache-miss trace after graphics warmup");
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            RenderTexture target=null;
            if (Application.isBatchMode)
            {
                target=CaptureBuffer(1440,900);
                lens.targetTexture=target;
            }
            StartMarkers();
            var home=game.Map.Layout.home;
            var market=game.Map.Size.Center;
            var all=new List<double>();
            var slow=new System.Text.StringBuilder();
            double previous=Time.realtimeSinceStartupAsDouble;
            IEnumerator Leg(string name,int frames,System.Action setup,System.Action step=null,Func<bool> there=null)
            {
                setup?.Invoke();
                previous=Time.realtimeSinceStartupAsDouble;
                int over=0, i=0;
                double worst=0, sum=0;
                for (;i<frames && there?.Invoke()!=true;i++)
                {
                    step?.Invoke();
                    Drive();
                    yield return null;
                    // Batch mode has no display loop to submit the camera tour.
                    if (target && trace!=null) lens.Render();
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
                Debug.Log($"HITCH leg {name}: {i} frames in {sum/1000:F1} s, mean {sum/Math.Max(1,i):F1} ms, {over} over 25 ms, worst {worst:F1} ms");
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
            var kinds=new HashSet<string>();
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
            game.AdvanceTicks(20);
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
                game.AdvanceTicks(Sortie.Travel);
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
            // Slower graphics render below full scale and enlarge the picture at the end.
            int scale=field.Prefs.Scale.Selected;
            field.Prefs.Scale.Choose(1);
            yield return Leg("scaled out",150,() => zoom=-1);
            yield return Leg("scaled in",150,() => zoom=1);
            zoom=0;
            field.Prefs.Scale.Choose(scale);
            // The lens is under way from the first picture of the report to the last, so the worst one is the longest anybody waits.
            float down=Time.time+4;
            yield return Leg("report",3000,() => game.DeclareWinner(1),there:() => Time.time>down);
            yield return Leg("look back",3000,() => field.Act(Action.Review,field.Report.TurnId),there:() => field.Reviewing);
            yield return Leg("back to the report",3000,() => field.Act(Action.Back),there:() => field.Review==null);

            if (FieldWarmup.TraceMisses)
            {
                var misses=FieldWarmup.Misses;
                Require(misses!=null ? null : "Cache-miss trace stopped during the hitch tour");
                misses.EndTrace();
                string path=Path.GetFullPath(Value("-hitch-misses"));
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                Require(misses.SaveToFile(path) ? null : "Could not save cache misses to "+path);
                Debug.Log($"HITCH misses saved to {path}: {misses.variantCount} variants, {misses.totalGraphicsStateCount} states");
                Require(HasAgX(misses) ? "AgX compiled during the tour after warmup" : null);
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
                Require(HasAgX(trace) ? null : "Camera tour missed AgX before merging older traces");
                // -hitch-merge a,b: earlier traces, so states one tour happened to miss stay.
                foreach (var earlier in (Value("-hitch-merge") ?? "").Split(',',StringSplitOptions.RemoveEmptyEntries))
                    Debug.Log($"HITCH merged {earlier}: {trace.Append(new UnityEngine.Rendering.GraphicsStateCollection(earlier))}");
                int merged=trace.variantCount;
                Twins(trace);
                Debug.Log($"HITCH trace saved {trace.SaveToFile(path)} to {path}: {traced} variants traced, {merged} merged, " +
                    $"{trace.variantCount} with twins, {trace.totalGraphicsStateCount} states");
            }
            if (target) { lens.targetTexture=null; target.Release(); }
            foreach (var m in markers) m.rec.Dispose();
        }

        static bool HasAgX(UnityEngine.Rendering.GraphicsStateCollection states)
        {
            var variants=new List<UnityEngine.Rendering.GraphicsStateCollection.ShaderVariant>();
            states.GetVariants(variants);
            return variants.Any(v => v.shader.name=="Hidden/Universal Render Pipeline/UberPost" &&
                v.keywords.Any(k => k.name==ShaderKeywordStrings.TonemapAgX));
        }

        // Some keywords follow the moment, not the material: a fading
        // figure is drawn instanced or not by how many share its mesh. Add each
        // traced variant's twin with the keyword switched, with the same states.
        static void Twins(UnityEngine.Rendering.GraphicsStateCollection states)
        {
            var variants=new List<UnityEngine.Rendering.GraphicsStateCollection.ShaderVariant>();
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
                if (names.Contains("_SURFACE_TYPE_TRANSPARENT")) Twin("INSTANCING_ON");
                // The field can turn bloom off while both drone feeds still use it.
                if (names.Contains(ShaderKeywordStrings.TonemapAgX)) Twin(ShaderKeywordStrings.BloomLQ);
            }
        }

        // Timestamps at the start of each engine stage. When the next frame
        // begins, the finished frame is recorded whole: input, scripts,
        // animation, UI, rendering with present, and time outside the loop.
        static readonly string[] stages={"Initialization","Update","PreLateUpdate","PostLateUpdate"};
        static readonly long[] stamps=new long[7];
        static readonly List<double[]> frames=new List<double[]>();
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
                var list=new List<UnityEngine.LowLevel.PlayerLoopSystem>(loop.subSystemList[i].subSystemList);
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

        static RenderTexture offscreen;
        static readonly Queue<UnityEngine.Rendering.AsyncGPUReadbackRequest> queued=new();

        [DllImport("libSystem.B.dylib")] static extern int system(string command);

        // Unity times the GPU only behind a window. macOS counts it for every process.
        static double GpuMs()
        {
            while (queued.Count>0) queued.Dequeue().WaitForCompletion();
            string path=Path.Combine(Application.temporaryCachePath,"gpu-"+getpid());
            Require(system($"/usr/sbin/ioreg -r -d 1 -w 0 -c AGXDeviceUserClient > '{path}'")==0 ? null : "GPU clock unavailable");
            double total=0;
            foreach (var client in File.ReadAllText(path).Split("+-o "))
                if (client.Contains($"\"pid {getpid()},"))
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(client,"\"accumulatedGPUTime\"=(\\d+)"))
                        total+=double.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture)/1e6;
            File.Delete(path);
            return total;
        }

        static IEnumerator Phase(string name,System.Action setup,System.Action<float> step,int count=240)
        {
            const int warm=30;
            var gpu=new double[count];
            var cpu=new double[count];
            double spent=0;
            long resumed=System.Diagnostics.Stopwatch.GetTimestamp();
            var timing=new FrameTiming[1];
            measured=field;
            measuredHud=FindAnyObjectByType<FieldHud>();
            setup();
            for (int i=-warm;i<count;i++)
            {
                if (i==-1 && offscreen) spent=GpuMs();
                if (i==0) { frames.Clear(); collected=GC.CollectionCount(0); recording=true; }
                step((i+warm)/(float)(count+warm));
                // A headless player draws only what it is told to, once this frame's poses are set.
                if (offscreen) pendingStill=() => Capture(offscreen);
                yield return null;
                if (i>=0) cpu[i]=Ms(resumed,System.Diagnostics.Stopwatch.GetTimestamp());
                if (offscreen)
                {
                    // Hold back as a window does, with two frames waiting on the GPU.
                    queued.Enqueue(UnityEngine.Rendering.AsyncGPUReadback.Request(offscreen,0,0,1,0,1,0,1));
                    if (queued.Count>2) queued.Dequeue().WaitForCompletion();
                }
                FrameTimingManager.CaptureFrameTimings();
                if (i>=0 && FrameTimingManager.GetLatestTimings(1,timing)>0) gpu[i]=timing[0].gpuFrameTime;
                resumed=System.Diagnostics.Stopwatch.GetTimestamp();
            }
            recording=false;
            var summary=new System.Text.StringBuilder($"BENCH {name} n={frames.Count}");
            for (int c=0;c<columns.Length-2;c++)
                summary.Append($" | {columns[c]} {Stats(frames.ConvertAll(f => f[c]).ToArray())}");
            string clock=offscreen ? $"mean {(GpuMs()-spent)/(count+1):F2}" : Stats(gpu);
            summary.Append($" | cpu {Stats(cpu)} | gpu {clock} | gc {frames.ConvertAll(f => f[13]).Sum()}");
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

        // A whole day of battle, 12 minutes, in which no shader may be built after the loading page. Both sides fight by themselves
        // while the view goes from the ground to the whole land, over towns, shots and own units. In between the player pauses,
        // opens the menu and the map, places a building, rides along and has a house attacked. Where sun and moon change places
        // one picture is taken at the very moment both are equally strong, which play meets only by chance.
        static IEnumerator LateShaders()
        {
            const int between=20, apart=900;
            yield return Deploy(District.Fallujah,Town.Long);
            game.EnableDuel();
            var sheet=BeginCapture(640,400);
            void Shoot() => pendingStill=() => Capture(sheet);
            // A headless player shows no loading page. What it draws is drawn here, and the interface with it.
            FieldWarmup.LookAgain();
            foreach (var _ in FieldWarmup.Look(field,field.Video,null))
            {
                Capture(sheet);
                yield return null;
            }
            IEnumerator Watch(string what,int frames=1)
            {
                for (int i=0;i<=frames;i++)
                {
                    if (i<frames) Shoot();
                    yield return null;
                    Note(what);
                }
            }
            var late=new List<string>();
            bool counting=false;
            void Note(string what)
            {
                if (!counting) return;
                for (uint i=0;i<UnityEngine.Shaders.VariantsUploadedToGpuLastFrame.count;i++)
                    if (UnityEngine.Shaders.VariantsUploadedToGpuLastFrame.TryGetUploadData(i,out var built))
                        late.Add($"{field.Phase:F0} s, {what}, {rig.Span:F0} m: {(built.shader ? built.shader.name : "?")} pass {built.passIdentifier.PassIndex} [{string.Join(" ",built.keywords.Select(k => k.name))}]");
            }
            yield return Watch("the loading page",3);
            counting=true;

            var pauses=new (string what,System.Action begin,System.Action end)[]
            {
                ("pause",() => field.Act(Action.Pause),() => field.Act(Action.Pause)),
                ("the menu",() => { field.Act(Action.Menu); field.Act(Action.Options); },() => { field.Act(Action.Back); field.Act(Action.Back); }),
                ("the map",() => field.Act(Action.Chart),() => field.Act(Action.Chart)),
                ("the supply chart",() => field.Act(Action.MapLayer,(int)MapLayer.Supply),
                    () => { field.Act(Action.MapLayer,(int)MapLayer.Control); field.Act(Action.Chart); }),
                ("placing",() => field.Act(Action.Blueprint,(int)Works.Bunkhouse),() => field.Act(Action.Back)),
                ("riding along",() => { field.Act(Action.All); if (field.First is { } g) { field.Act(Action.Unit,g.Id); field.Act(Action.Inspect,g.FollowSlot()); } },
                    () => { if (field.First is { } g) field.Act(Action.Unit,g.Id); })
            };
            var sun=RenderSettings.sun;
            var ray=sun.transform.forward;
            float phase=field.Phase;
            int turns=0, pictures=0, attacks=0;
            field.Act(Action.Speed,FieldGame.MaxSpeed);
            for (int frame=0;game.Seconds<Vale.Day && game.Winner==0;frame++)
            {
                if (frame%between==0)
                {
                    ++pictures;
                    var own=game.OwnGroups;
                    var at=(pictures%3) switch
                    {
                        0 when game.Shots.Count>0 => game.Shots[^1].Muzzle.Ground(),
                        1 when own.Count>0 => game.FriendlyMotion(own[pictures/3%own.Count],0,1).Position,
                        _ => game.Towns[pictures/3%game.Towns.Count].Center
                    };
                    rig.Frame(at,5*Mathf.Pow(2,pictures%9));
                    Shoot();
                }
                yield return null;
                Note("the battle");
                if (frame%apart==apart/2)
                {
                    var (what,begin,end)=pauses[frame/apart%pauses.Length];
                    begin();
                    yield return Watch(what,12);
                    end();
                    yield return Watch("after "+what);
                    if (attacks==0 && game.Structures.FirstOrDefault(b => b.Side<0 && b.Holdable) is { } house &&
                        game.AssaultOrder(game.OwnGroups.Where(g => g.Stats.Human && game.CanOrder(g)).ToList(),house)==null) ++attacks;
                }
                if (Vector3.Angle(ray,sun.transform.forward)>60)
                {
                    float from=phase, to=field.Phase, now=to;
                    for (int i=0;i<40;i++)
                    {
                        float middle=.5f*(from+to);
                        field.SetPhase(middle);
                        if (Vector3.Angle(ray,sun.transform.forward)>60) to=middle; else from=middle;
                    }
                    field.SetPhase(to);
                    ++turns;
                    Debug.Log($"SHADERS sun and moon change places at {to:F3} s, light {sun.intensity:E1}");
                    Capture(sheet);
                    field.SetPhase(now);
                    yield return Watch("sun and moon equally strong");
                }
                ray=sun.transform.forward;
                phase=field.Phase;
            }
            EndCapture(sheet);
            Debug.Log($"SHADERS {pictures} pictures in {game.Seconds:F0} s of battle, {attacks} attacks ordered on a house, {late.Count} shaders built late");
            foreach (string one in late.Distinct()) Debug.Log("SHADERS late at "+one);
            Require(game.Seconds>=Vale.Day ? null : $"The battle ended after {game.Seconds:F0} s, before the day did");
            Require(turns==2 ? null : $"Sun and moon changed places {turns} times in a day");
            Require(late.Count==0 ? null : $"{late.Count} shaders were built after the loading page, first at {late[0]}");
        }

        // A long session the way a player has one: a well-stocked company builds
        // up, digs in and pushes east while the resident force builds and
        // attacks; the camera roams between ground, field and district views at
        // 4x. Every slow frame is logged with where its time went, and the game
        // minute by minute, so a stall or a slow creep shows up with its cause.
        static IEnumerator Soak()
        {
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
            var frames=new List<double>(20000);
            var minutes=new List<double>[60];
            var slow=new List<(double ms,string what)>();
            var clock=System.Diagnostics.Stopwatch.StartNew();
            double last=clock.Elapsed.TotalMilliseconds;
            // One picture the size of this Mac's screen, allocated before the first reading.
            var screen=CaptureBuffer(3024,1964);
            var readings=new[]{60,240,480,720,900};
            int read=0;
            IEnumerator Footprint()
            {
                // A headless player draws nothing by itself, and memory only counts once it is drawn.
                SetupCapture(screen);
                foreach (var place in new[]{home,middle,thorn})
                {
                    rig.Frame(place);
                    for (int i=0;i<40;i++)
                    {
                        pendingStill=() => Capture(screen);
                        yield return null;
                        UnityEngine.Rendering.AsyncGPUReadback.Request(screen,0,0,1,0,1,0,1).WaitForCompletion();
                    }
                }
                SetupCapture(target);
                Debug.Log($"SOAK memory at {game.Seconds/60:F1} min: {ProcessMiB():F0} MiB, graphics "+
                    $"{UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver()/(1024.0*1024):F0} MiB, {game.Groups.Count} groups, "+
                    $"{game.Groups.Sum(g => g.People.Length)} people, {game.Map.Cuts.Count} cuts");
            }
            for (int frame=0;frame<14000 && game.Winner==0 && game.Seconds<16*60;frame++)
            {
                float t=game.Seconds;
                if (read<readings.Length && t>=readings[read])
                {
                    ++read;
                    yield return Footprint();
                    last=clock.Elapsed.TotalMilliseconds;
                }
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
                        var line=new List<Vector2>{ at,at+new Vector2(4,14),at+new Vector2(-2,30) };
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
                        case 0: rig.Frame(home); break;
                        case 1: if (game.Groups.Count>recruits) rig.Inspect(game.FriendlyMotion(game.Groups[game.Groups.Count-1],0,1).Position,true); break;
                        case 2: rig.Overview(); break;
                        case 3: rig.Frame(middle); break;
                        case 4: rig.Frame(thorn); break;
                        default: if (game.Groups.Count>recruits+1) rig.Inspect(game.FriendlyMotion(game.Groups[recruits+1],0,1).Position,false); break;
                    }
                }
                yield return null;
                double now=clock.Elapsed.TotalMilliseconds;
                double ms=now-last;
                last=now;
                int collections=GC.CollectionCount(0);
                frames.Add(ms);
                int minute=Mathf.Clamp((int)(game.Seconds/60),0,59);
                (minutes[minute]??=new List<double>()).Add(ms);
                if (ms>20)
                {
                    int people=0;
                    foreach (var g in game.Groups) people+=g.People.Length;
                    slow.Add((ms,$"frame {frame} at {game.Seconds:F0}s: {ms:F1} ms = sim {field.SimulationMs:F1} ({field.StepsThisFrame} ticks) "+
                        $"field {field.FieldMs:F1} marks {field.MarksMs:F1} hud {hud.BuildMs:F1}, gc {collections-gc}; span {rig.Span:F0} m, "+
                        $"{game.Groups.Count} groups {people} people, {game.Map.Cuts.Count} cuts, {game.Shots.Count} shots, {game.WorksInProgress.Count} jobs"));
                }
                gc=collections;
                if (shot<3 && frame>0 && frame%4000==0) { Save("Soak"+(++shot)); last=clock.Elapsed.TotalMilliseconds; }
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

        static IEnumerator Destruction()
        {
            QualitySettings.vSyncCount=0;
            Application.targetFrameRate=-1;
            rig.Overview();
            yield return Frames(120);
            var targets=game.Structures.Where(b=>Structure.Enterable(b.Model) && b.Integrity==1)
                .OrderBy(b=>(b.Center-rig.Focus).sqrMagnitude).Take(10).ToArray();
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

        // The Linux check player draws in software, so the process itself holds
        // its graphics memory and resident memory counts it.
        static bool Held(out Usage usage)
        {
            if (Application.platform==RuntimePlatform.OSXPlayer) return proc_pid_rusage(getpid(),4,out usage)==0;
            usage=default;
            foreach (var line in File.ReadLines("/proc/self/status"))
            {
                ulong Bytes() => 1024*ulong.Parse(string.Concat(line.Where(char.IsDigit)));
                if (line.StartsWith("VmRSS:")) usage.Footprint=Bytes();
                else if (line.StartsWith("VmHWM:")) usage.Peak=Bytes();
            }
            return usage.Footprint>0;
        }

        // Run redsalt -- -memory on both player backends. No extra collection
        // or screenshot encoding between samples. Measure normal menu restarts.
        static IEnumerator Memory()
        {
            const double mib=1024*1024;
            void Sample(string stage)
            {
                Require(Held(out var info) && info.Footprint>0 && info.Peak>=info.Footprint ?
                    null : "Physical footprint unavailable");
                Debug.Log($"MEMORY {stage} MiB physical {info.Footprint/mib:F1} peak {info.Peak/mib:F1} " +
                    $"managed {Profiler.GetMonoUsedSizeLong()/mib:F1}/{Profiler.GetMonoHeapSizeLong()/mib:F1} " +
                    $"Unity {Profiler.GetTotalAllocatedMemoryLong()/mib:F1}/{Profiler.GetTotalReservedMemoryLong()/mib:F1} actors {game.People.Count}");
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
            Capture(target);
            yield return Frames(60);
            Sample("menu");
            if (Flag("-memory-film")) { yield return Showings(Sample); yield break; }
            // One district per fresh player. Keep inventory allocations out of the rematch benchmark.
            if (Value("-weigh") is string district)
            {
                var map=Enum.Parse<District>(district);
                Weigh(map+"Title");
                yield return Deploy(map);
                yield return Frames(90);
                Require(field.Menu==Panel.Field ? null : "Expected the battle before weighing it");
                Sample(map.ToString());
                Weigh(map+"Battle");
                var textures=Resources.FindObjectsOfTypeAll<Texture2D>().Select(t=>t.name).ToHashSet();
                foreach (var land in Siltline.Land.All)
                    Require(textures.Contains(land.Id+"Land")==(land.Id==map) ? null : $"Wrong survey in {map}: {land.Id}");
                field.Act(Action.Menu);
                if (!hud.HasPanelControl(Action.Main,0)) field.Act(Action.Leave);
                field.Act(Action.Main);
                while (field.Menu==Panel.Loading || field.CampWaits) yield return null;
                yield return Frames(60);
                Require(field.Menu==Panel.Main && game.Ticks==0 ? null : "Expected the title after leaving battle");
                Sample("return");
                Weigh(map+"Return");
                Passed("Headless check passed: memory");
                yield break;
            }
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
                Require(field.Menu==Panel.Field && game.Ticks<10 ? null : "Expected a fresh battle");
                yield return Frames(90);
                Sample($"opening-{run}");
                if (detail)
                {
                    survey=field.View.CheckRematchGround(survey);
                    if (previous!=null) Debug.Log($"RETAINED previous match {previous.IsAlive}, terrain {terrain.IsAlive}");
                    previous=new WeakReference(game);
                    terrain=new WeakReference(game.Map);
                }
                rig.Frame(game.StageWorst(12));
                for (int i=0;i<300;i++)
                {
                    if (detail && run==1 && i is 0 or 49 or 149 or 160) Sample($"frame-{i}");
                    if (i==150) rig.Overview();
                    if (i%50==0) Capture(target);
                    yield return null;
                }
                Sample($"battle-{run}");
                yield return Frames(120);
                Sample($"steady-{run}");
                if (detail) hud.ReadBattleReports();
            }
            Passed("Headless check passed: memory");
        }

        static IEnumerator Load()
        {
            var front=game.StageWorst(12);
            field.Act(Action.Speed);
            Require(field.MatchSpeed==FieldGame.MaxSpeed ? null : "Load scenario missed full speed");
            var home=game.Company.Yard;
            var thorn=game.Rival.Sites[0].Position;
            // Staging puts both armies down at once, which play never does: let
            // a second pass for every figure to be made before measuring.
            rig.Frame(front);
            yield return Frames(60);
            Timings.On=true;
            Timings.Reset();
            var start=game.RollCallCounts();
            var frames=new List<double>(4000);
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
                        case 0: rig.Frame(front); break;
                        case 1: rig.Inspect(Vector2.Lerp(home,front,.3f),false); break;
                        case 2: rig.Overview(); break;
                        case 3: rig.Frame(Vector2.Lerp(thorn,front,.3f)); break;
                        default: rig.Inspect(front,false); break;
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
                    Save(game.Map.Layout.Id==District.RedSalt ? "LoadRedSalt" : "Load");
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
            var end=game.RollCallCounts();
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

        // scenario fire -- -profile-vfx. Warm each lens with the same sequence.
        // Ten seconds includes the last column's drift and fade before the next pass.
        static IEnumerator ProfileVfx()
        {
            const int fps=60, seconds=10, frames=seconds*fps, spacing=fps/4, grid=3;
            Require(target.width==1440 && target.height==900 && Time.captureFramerate==fps && field.MatchSpeed==1
                ? null : "VFX profile needs the standard 1440x900, 60 Hz, 1x fire scenario");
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
                    yield return Drawn();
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
                                var shot=StageBurst(subject,row+right*((j-side/2)*6),right);
                                if (f==0 && j==0) landing=shot.LandingTick;
                            }
                        }
                        int gc=GC.CollectionCount(0);
                        counter?.Start();
                        double at=Time.realtimeSinceStartupAsDouble;
                        yield return Drawn();
                        double wall=(Time.realtimeSinceStartupAsDouble-at)*1000;
                        long? events=counter?.StopFrame();
                        int age=game.Ticks-landing;
                        if (i<0)
                        {
                            if (captures && (age is 0 or 5 or 20 or 60) && age!=lastCapture)
                            {
                                lastCapture=age;
                                Save($"Vfx{run}-{age}",jpg:true);
                            }
                            continue;
                        }
                        // FinishFrame publishes the sprites in LateUpdate. NoteFrame
                        // closes that same frame's CPU intervals in the NEXT Update.
                        samples[first+i]=(game.Ticks,field.Phase,age,wall,0,0,events,GC.CollectionCount(0)-gc,
                            field.View.EffectSprites,field.View.ActiveBursts());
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
    }
}
#endif
