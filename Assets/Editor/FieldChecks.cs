using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Siltline.Editor
{
    // Soak warm-up belongs to the loaded assembly, even across Play sessions.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class FieldChecks
    {
        [MenuItem("Holdfast/Test FOB Alder")]
        // -check <Name> runs one field check, e.g. -check Battle.
        public static void Run() => RunChecks(Environment.GetCommandLineArgs(),prepared:false);

        // A foreground "watch" command owns this batch editor and its compiler.
        // Input closes with the runner. Each run gets fresh game and test statics.
        public static void Watch()
        {
            var args=Environment.GetCommandLineArgs();
            int at=Array.IndexOf(args,"-watchCompiler");
            if (!Application.isBatchMode || at<0) throw new InvalidOperationException("Use Tools/siltline.py watch");
            string folder=args[at+1], sdk=args[at+2], roslyn=args[at+3];
            var start=new System.Diagnostics.ProcessStartInfo(sdk,
                $"exec --depsfile \"{roslyn}/csc.deps.json\" \"{folder}/WatchCompiler.dll\" \"{folder}\"")
                { UseShellExecute=false, RedirectStandardInput=true, RedirectStandardOutput=true };
            using var compiler=System.Diagnostics.Process.Start(start);
            using var input=new System.IO.StreamReader(Console.OpenStandardInput());
            // Importers and their serializable types belong to the host editor.
            FieldArt.Prepare();
            Debug.Log("Watch ready");
            while (input.ReadLine() is string id)
            {
                compiler.StandardInput.WriteLine(id);
                string status;
                while ((status=compiler.StandardOutput.ReadLine())!="ready" && status!="failed")
                {
                    if (status==null) throw new InvalidOperationException("Watch compiler stopped");
                    Debug.Log(status);
                }
                if (status=="ready")
                {
                    try
                    {
                        UnityEngine.Assemblies.CurrentAssemblies.LoadFromBytes(System.IO.File.ReadAllBytes(folder+"/game.dll"));
                        var checks=UnityEngine.Assemblies.CurrentAssemblies.LoadFromBytes(System.IO.File.ReadAllBytes(folder+"/editor.dll"));
                        var target=checks.GetType(typeof(FieldChecks).FullName,true);
                        target.GetMethod(nameof(RunChecks),System.Reflection.BindingFlags.NonPublic|
                            System.Reflection.BindingFlags.Static).Invoke(null,new object[]{args,true});
                    }
                    catch (Exception e)
                    {
                        Debug.Log("Watch failed: "+e.GetBaseException());
                        status="failed";
                    }
                }
                Debug.Log("Watch finished "+id+" "+status);
            }
            compiler.StandardInput.Close();
            compiler.WaitForExit();
        }

        // One fault must not hide the next: every part runs, and the check fails at the end with all of them named.
        internal static void All(params System.Action[] parts)
        {
            var faults=new List<Exception>();
            foreach (var part in parts)
                try { part(); }
                catch (Exception e)
                {
                    faults.Add(e);
                    Debug.Log(e);
                }
            if (faults.Count>0) throw new InvalidOperationException(string.Join("; ",faults.ConvertAll(e=>e.Message)),faults[0]);
        }

        static void RunChecks(string[] args,bool prepared)
        {
            if (Application.isBatchMode)
            {
                AudioListener.volume=0;
                // The editor's Mono keeps wider values between two steps than the game does, so the checks fought
                // other battles than the ones people play. Switch before the first rule is compiled.
                BattleMath.SinglePrecision();
                if (!BattleMath.RoundsToFloat(16777216,4097))
                    throw new InvalidOperationException("The checks calculate with wider values than the game");
            }
            // The menu asks for the rules' version before anything is drawn. A check that draws first would ask for it from
            // inside a component's constructor, where Unity loads nothing, and so could only pass behind another check.
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(LanLink).TypeHandle);
            int at=Array.IndexOf(args,"-check");
            bool full=at<0 || at+1>=args.Length || args[at+1]=="all";
            var names=full ? Array.Empty<string>() : args[at+1].Split(',');
            // Build has already prepared the player art. Standalone simulation
            // checks can use the imported layout without walking every model.
            if (!prepared && (full || Array.Exists(names,n=>n is "Art" or "Vehicles" or "ConstructionStages" or
                "Crewing" or "Buildings" or "DistrictModels" or "Infantry" or "Livery"))) FieldArt.Prepare();
            // What a frame leaves out is only named in the log. Here it fails the check.
            Exception failure=null;
            void Heard(string line,string trace,LogType kind)
            {
                if (line.StartsWith(Frame.LeftOut)) failure??=new InvalidOperationException(line);
            }
            Application.logMessageReceived+=Heard;
            // Several names run in turn and all report: -check Soak,Edges.
            if (full) Debug.Log(CheckArt()+" "+Verify());
            foreach (var name in names)
            {
                var check=typeof(FieldChecks).GetMethod(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
                var parameters=check?.GetParameters();
                if (parameters==null || parameters.Length>1 || parameters.Length==1 && parameters[0].ParameterType!=typeof(Vale))
                    throw new InvalidOperationException("No field check named "+name);
                var clock=System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var result=check.Invoke(null,parameters.Length>0 ? new object[]{ Vale.Load() } : null);
                    Debug.Log($"{name} passed in {clock.Elapsed.TotalSeconds:F0} s: {result}");
                }
                catch (System.Reflection.TargetInvocationException e)
                {
                    Debug.Log($"{name} FAILED: {e.InnerException.Message}\n{e.InnerException.StackTrace}");
                    failure??=e.InnerException;
                }
            }
            Application.logMessageReceived-=Heard;
            if (failure!=null) throw failure;
        }

        // unity run <project> -- -executeMethod Siltline.Editor.FieldChecks.Build
        //     -buildOutput <path.app> [-il2cpp [-master] | -coreclr] [-development] [-packed] [-preview] [-player-checks] [-sizes <file>] [-gpu-timing] [-log-shaders]
        public static void Build()
        {
            BattleMathChecks.Check(typeof(Skirmish).Assembly.Location);
            var args=Environment.GetCommandLineArgs();
            GuideCheck.Run(args);
            FieldArt.Prepare();
            if (Array.IndexOf(args,"-check")>=0) RunChecks(args,prepared:true);
            int at=Array.IndexOf(args,"-buildOutput");
            string output=at>=0 && at+1<args.Length ? args[at+1] : "Builds/Holdfast.app";
            // Unity must import and compile for this target before the method
            // runs. Switching targets inside a batch method is too late.
            var target=EditorUserBuildSettings.activeBuildTarget;
            bool web=target==BuildTarget.WebGL;
            bool mac=target==BuildTarget.StandaloneOSX;
            // Linux is for checks only: the cloud verification box builds and films it.
            if (!web && !mac && target!=BuildTarget.StandaloneWindows64 && target!=BuildTarget.StandaloneLinux64)
                throw new InvalidOperationException("Unsupported target: "+target);
            // Linux takes every script engine, so that the cloud machines can compare them.
            bool il2cpp=web || target!=BuildTarget.StandaloneWindows64 && Array.IndexOf(args,"-il2cpp")>=0;
            var (engine,called)=il2cpp ? (ScriptingImplementation.IL2CPP,"IL2CPP") : !web && Array.IndexOf(args,"-coreclr")>=0 ? (ScriptingImplementation.CoreCLR,"CoreCLR") : (ScriptingImplementation.Mono2x,"Mono");
            if (web)
            {
                // Ordinary HTTP hosting: no special encoding headers or worker isolation.
                PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Disabled;
                PlayerSettings.WebGL.threadsSupport=false;
                PlayerSettings.WebGL.initialMemorySize=256;
                PlayerSettings.WebGL.maximumMemorySize=2048;
            }
            else
            {
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,engine);
                // -master: the C++ compiler takes longer and does more.
                if (il2cpp) PlayerSettings.SetIl2CppCompilerConfiguration(UnityEditor.Build.NamedBuildTarget.Standalone,
                    Array.IndexOf(args,"-master")>=0 ? Il2CppCompilerConfiguration.Master : Il2CppCompilerConfiguration.Release);
                if (mac) EditorUserBuildSettings.SetPlatformSettings("Standalone","OSXUniversal","Architecture",
                    Array.IndexOf(args,"-universal")>=0 ? "x64ARM64" : "ARM64");
            }
            // -player-checks: the copy that carries the check scenarios. Linux has no other.
            bool checks=target==BuildTarget.StandaloneLinux64 || !web && Array.IndexOf(args,"-player-checks")>=0;
            // A check player off the Mac draws with Vulkan only. Left alone, Unity compiles every shader once more for each other way to draw.
            if (checks && !mac)
            {
                PlayerSettings.SetUseDefaultGraphicsAPIs(target,false);
                PlayerSettings.SetGraphicsAPIs(target,new[]{ UnityEngine.Rendering.GraphicsDeviceType.Vulkan });
            }
            PlayerSettings.enableFrameTimingStats=!web || Array.IndexOf(args,"-gpu-timing")>=0;
            // -log-shaders: a development player logs every shader variant it first uses.
            UnityEngine.Rendering.GraphicsSettings.logWhenShaderIsCompiled=Array.IndexOf(args,"-log-shaders")>=0;
            var scenes=Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes,s => s.enabled),s => s.path);
            Debug.Log($"Siltline build target {target} -> {output}");
            var standalone=UnityEditor.Build.NamedBuildTarget.Standalone;
            var game=(PlayerSettings.companyName,PlayerSettings.productName,PlayerSettings.GetApplicationIdentifier(standalone));
            // -preview: a copy that stands beside the installed game, with settings, saves and logs of its own.
            if (Array.IndexOf(args,"-preview")>=0) Name(("Holdfast Preview","Holdfast Preview",game.Item3[..game.Item3.LastIndexOf('.')]+".preview"));
            if (mac) Debug.Log("Siltline whole numbers: "+WholeNumbers());
            RulesVersion.Write();
            UnityEditor.Build.Reporting.BuildReport report;
            try
            {
                report=BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes=scenes, locationPathName=output, target=target,
                    // -packed: the game's data in small packed blocks, which take a third less room on the player's disk.
                    options=(Array.IndexOf(args,"-development")>=0 ? BuildOptions.Development : BuildOptions.None)|
                        (Array.IndexOf(args,"-packed")>=0 ? BuildOptions.CompressWithLz4HC : BuildOptions.None),
                    extraScriptingDefines=checks ? new[]{"SILTLINE_CHECKS"} : Array.Empty<string>()
                });
            }
            finally { Name(game); RulesVersion.Remove(); }
            void Name((string company,string product,string identifier) called)
            {
                (PlayerSettings.companyName,PlayerSettings.productName)=(called.company,called.product);
                PlayerSettings.SetApplicationIdentifier(standalone,called.identifier);
            }
            var summary=report.summary;
            Debug.Log($"Siltline build {summary.result} {called}{(il2cpp && Array.IndexOf(args,"-master")>=0 ? " Master" : "")} {summary.totalSize/1048576f:F0} MB in {summary.totalTime}");
            if (summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
            // Unity calls it a success although a shader did not compile, and the player then draws nothing with it.
            var broken=AssetDatabase.FindAssets("t:Shader",new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath).SelectMany(path =>
                ShaderUtil.GetShaderMessages(AssetDatabase.LoadAssetAtPath<Shader>(path)).Where(m => m.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    .Select(m => $"{Path.GetFileName(path)}({m.line}): {m.message}")).Distinct().ToArray();
            if (broken.Length>0) throw new InvalidOperationException("Siltline build refused, broken shaders: "+string.Join("; ",broken));
            // The renderer draws a solid surface only where the depth pass has put it first (PC_Renderer, m_DepthPrimingMode).
            var light=new UnityEngine.Rendering.ShaderTagId("LightMode");
            var shaders=Resources.LoadAll<Shader>("Field");
            var cold=shaders.Except(FieldWarmup.FieldShaders()).Select(shader=>shader.name).ToArray();
            if (cold.Length>0) throw new InvalidOperationException("FieldWarmup misses "+string.Join(", ",cold));
            var unseen=shaders.Where(shader =>
            {
                var passes=Enumerable.Range(0,shader.passCount).Select(i => shader.FindPassTagValue(i,light).name).ToArray();
                return shader.renderQueue<=(int)UnityEngine.Rendering.RenderQueue.GeometryLast && passes.Contains("UniversalForwardOnly") &&
                    !(passes.Contains("DepthOnly") && passes.Contains("DepthNormals"));
            }).Select(shader => shader.name).ToArray();
            if (unseen.Length>0) throw new InvalidOperationException("Siltline build refused, solid shaders without depth passes stay invisible: "+string.Join(", ",unseen));
            // It also calls it a success when the disk filled up while it wrote the data, and every later build takes the gap over from its cache.
            const string cache="Library/PlayerDataCache";
            // The heights of flat land are all zero, so what a shipped file has itself is no gap.
            var flat=Directory.EnumerateFiles("Assets/Resources","*.bytes",SearchOption.AllDirectories).SelectMany(EmptyStretches).Select(stretch => stretch.bytes).ToArray();
            string Gap(string folder) => !Directory.Exists(folder) ? null :
                Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Where(f => Path.GetExtension(f) is ".assets" or ".resS" or ".resource")
                    .SelectMany(file => EmptyStretches(file).Where(s => !flat.Any(own => s.bytes>=own && s.bytes<own+64)).Select(s => $"{file} has nothing in it for {s.bytes>>20} MB from {s.start>>20} MB on")).FirstOrDefault();
            if ((Gap(cache) ?? Gap(Directory.Exists(output) ? output : Path.GetDirectoryName(output))) is string gap)
            {
                foreach (string kept in Directory.GetDirectories(cache)) Directory.Delete(kept,true);
                throw new InvalidOperationException($"Siltline build refused, was the disk full? {gap}. Unity's data cache is cleared: make room and build again");
            }
            // -sizes <file>: the room each source file takes in the player, largest first.
            int list=Array.IndexOf(args,"-sizes");
            if (list>=0) File.WriteAllLines(args[list+1],report.packedAssets.SelectMany(pack => pack.contents).GroupBy(part => part.sourceAssetPath)
                .Select(file => (path:file.Key,bytes:file.Sum(part => (long)part.packedSize))).OrderByDescending(file => file.bytes)
                .Select(file => $"{file.bytes}\t{file.path}"));
            if (mac && Application.platform==RuntimePlatform.OSXEditor) DeclareMacKeys(output);
            else if (mac) Debug.Log("Siltline build still needs the two Game Mode keys, the local network text and its signature on a Mac");
            // The executable reports the Unity engine version on Windows.
            if (target==BuildTarget.StandaloneWindows64)
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(output),
                    Path.GetFileNameWithoutExtension(output)+"_Data","StreamingAssets","version.txt"),PlayerSettings.bundleVersion);
        }

        // Where a file has more than three megabytes of zeros in a row. Real textures, meshes and sounds never do.
        static IEnumerable<(long start,long bytes)> EmptyStretches(string file)
        {
            const int least=3<<20;
            var block=new byte[1<<20];
            using var stream=File.OpenRead(file);
            long start=0,at=0;
            for (int got;(got=stream.Read(block,0,block.Length))>0;at+=got)
            {
                int first=Array.FindIndex(block,0,got,b => b!=0);
                if (first<0) continue;
                if (at+first-start>least) yield return (start,at+first-start);
                start=at+Array.FindLastIndex(block,got-1,got,b => b!=0)+1;
            }
            if (at-start>least) yield return (start,at-start);
        }

        // macOS gives a game top CPU and GPU priority and holds back background
        // work (Game Mode) when it runs in full screen, if its Info.plist says it
        // supports Game Mode: LSSupportsGameMode on macOS 26, GCSupportsGameMode
        // before that. It asks the player about the local network with the text in
        // NSLocalNetworkUsageDescription. Unity writes none of these, so add them and sign the bundle again.
        static void DeclareMacKeys(string app)
        {
            string plist=System.IO.Path.Combine(app,"Contents","Info.plist");
            foreach (var (key,value) in new[]{ ("LSSupportsGameMode","bool true"),("GCSupportsGameMode","bool true"),
                ("NSLocalNetworkUsageDescription","string Holdfast uses your local network to find and host games with friends.") })
            {
                Run("/usr/libexec/PlistBuddy",$"-c \"Delete :{key}\" \"{plist}\"",false);
                Run("/usr/libexec/PlistBuddy",$"-c \"Add :{key} {value}\" \"{plist}\"");
            }
            Run("/usr/bin/codesign",$"--force --deep --sign - \"{app}\"");
            Run("/usr/bin/codesign",$"--verify --strict \"{app}\"");
            Debug.Log("Siltline build declares Game Mode support and its use of the local network, and is signed");
        }

        static void Run(string tool,string arguments,bool required=true)
        {
            using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(tool,arguments)
                { UseShellExecute=false, RedirectStandardError=true, RedirectStandardOutput=true });
            string error=process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (required && process.ExitCode!=0) throw new InvalidOperationException($"{System.IO.Path.GetFileName(tool)} failed: {error}");
        }

        // Headless tick cost of the benchmark's mid-game company and of a crowded
        // front of twelve squads per side. Not part of Verify: wall-clock numbers only.
        static string Bench(Vale vale)
        {
            var game=new Skirmish(vale);
            game.StageBench();
            string mid=game.Measure(1200);
            var stress=new Skirmish(vale);
            int crowd=stress.StageStress(12);
            string front=stress.Measure(2400);
            string split=stress.Breakdown(600);
            Debug.Log("BENCH sim "+mid);
            Debug.Log($"BENCH stress people={crowd} "+front);
            Debug.Log("BENCH stress stages "+split);
            return $"sim {mid}; stress {crowd} people {front}; {split}";
        }

        static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Field check failed: "+detail);
        }

        static void Steering() => CameraChecks.Run();

        // Render scale on Auto, with invented graphics times: what a picture would cost at full scale at each second.
        // Three tenths of it cost the same at any scale.
        static string Sharpness()
        {
            const float Limit=FieldScale.Budget;
            var log=new System.Text.StringBuilder();
            // Waiting is what the chip's clock counts beyond the work. Rhythm is the shortest time from one picture to the next.
            FieldScale Play(string name,float seconds,Func<float,float> full,int found=100,float waiting=0,float rhythm=Limit)
            {
                var scale=new FieldScale(found);
                var changes=new List<float>();
                var late=new Queue<float>();
                float over=0, longest=0, sum=0;
                for (float now=0; now<seconds;)
                {
                    float gpu=full(now)*(.3f+.7f*scale.Value*scale.Value);
                    // The lowest step has nothing left to give.
                    over=gpu>Limit && scale.Percent>60 ? over+Mathf.Max(gpu,Limit)*.001f : 0;
                    longest=Mathf.Max(longest,over);
                    float passed=Mathf.Max(gpu,rhythm)*.001f;
                    now+=passed;
                    sum+=passed*scale.Value;
                    // A graphics time arrives three pictures late.
                    late.Enqueue(gpu+waiting);
                    if (scale.Changed(late.Count>3 ? late.Dequeue() : -1,passed)) changes.Add(now);
                }
                int most=changes.Count==0 ? 0 : changes.Max(c=>changes.Count(o=>o>=c && o<c+60));
                log.Append($" {name}: {sum/seconds:P0} on average, ends at {scale.Percent}, {changes.Count} changes, "+
                    $"{most} in a minute, {longest:F2} s over;");
                Require(most<=2 && longest<=1,"Render scale:"+log);
                return scale;
            }
            Require(Play("strong",600,t=>6+2*Mathf.Sin(t)).Percent==100,"A strong machine lost sharpness:"+log);
            Require(Play("just enough",600,t=>15.8f+.7f*Mathf.Sin(t)).Percent==100,"Sixty pictures a second were not enough:"+log);
            Require(Play("one stall",60,t=>t%20<.05f ? 90 : 9).Percent==100,"A stall cost sharpness:"+log);
            var weak=Play("weak",600,t=>25+1.5f*Mathf.Sin(t*.7f));
            Require(weak.Percent is 60 or 70 && Play("weak again",600,t=>25+1.5f*Mathf.Sin(t*.7f),weak.Percent).Percent==weak.Percent,
                "A weak laptop does not keep its step:"+log);
            Require(Play("one fight",400,t=>t is >60 and <120 ? 24 : 9).Percent==100,"Sharpness did not come back after a fight:"+log);
            Play("growing fight",240,t=>Mathf.Lerp(10,26,t/60));
            Play("spikes",1800,t=>t%45<12 ? 23 : 10);
            Play("slow swell",1800,t=>17+6*Mathf.Sin(t*.05f));
            Play("on the edge",1800,t=>16.6f+3*Mathf.Sin(t*.21f)*Mathf.Sin(t*.013f));
            // Play log 0a04aa66: 95 pictures a second while the chip's clock said 17 ms, and Auto gave up sharpness for it.
            Require(Play("clock counts waiting",600,t=>9+Mathf.Sin(t),waiting:10,rhythm:1000f/120).Percent==100,"Waiting cost sharpness:"+log);
            Require(Play("sixty held, clock counts waiting",600,t=>12,waiting:8,rhythm:1000/59.94f).Percent==100,"A screen's own rhythm cost sharpness:"+log);
            Require(Play("found low, clock counts waiting",600,t=>9+Mathf.Sin(t),60,10,1000f/120).Percent==100,"Lost sharpness did not come back:"+log);
            Require(Play("found low, sixty held",900,t=>12,60,12).Percent==100,"Lost sharpness did not come back at sixty a second:"+log);

            var mac=new FieldScale(100);
            int Frames(int count,float gpu,float wall,float cpu=0,float span=43)
            {
                int changes=0;
                for (int i=0;i<count;i++) if (mac.Changed(gpu,wall*.001f,cpu,span,24)) ++changes;
                return changes;
            }
            // Red Salt, paused at 139 s, 3024 x 1834. The chip times overlap two pictures.
            mac.Pause();
            Require(Frames(20,76.95f,40.2f,2.3f,2.5f)>0 && mac.Percent<100,
                "A sustained slow close look got no relief");
            mac=new FieldScale(100);
            // Fallujah at 3024 x 1834. Neither compiling a shader nor a busy processor is a pixel cost.
            Require(Frames(4000,9.3f,Limit)+Frames(1,16.9f,250)+Frames(120,24,24,23)+
                Frames(120,47.4f,22.7f)+Frames(120,8,32)==0,"A stall, CPU load or a wait blurred the field");
            for (int i=0;i<5;i++)
            {
                mac.Pause();
                Require(Frames(4,33.3f,33.3f)+Frames(10,24,24)==0,"Slow frames survived a menu or focus change");
            }
            Require(Frames(120,24,24)==2 && mac.Percent==100,"Paying for fewer pixels without a speedup");
            Require(Frames(240,24,24)==0,"Auto kept probing the same fixed cost");
            Frames(50,24,24,span:140);
            Frames(4000,10,Limit,span:140);
            Require(mac.Percent<100 && mac.Proven==100,"A late slowdown replaced the best sustained scale");

            foreach (int start in new[]{60,70})
            {
                mac=new FieldScale(start);
                int probes=0;
                for (int i=0;i<18000;i++)
                {
                    bool trial=mac.Percent>start;
                    float gpu=trial ? start==60 ? 32.1f : 33.3f : i%2==0 ? 6.8f : 9.3f;
                    if (mac.Changed(gpu,Mathf.Max(gpu,Limit)*.001f,0,43,24)) ++probes;
                }
                Require(probes==2 && mac.Percent==start,"Auto kept repeating a failed step from "+start);
                Require(Frames(4000,8,Limit,span:140)==1 && mac.Percent==start+10,"New view never regained detail");
            }
            // Play log a187f928. Thirty pictures a second with two of them on the chip all the time, sixty a second with a hair more
            // on its clock, and a player who zooms every few seconds, for whom lost sharpness never came back.
            (int changes,int percent) Battle(int found,float seconds,float full,float clock,Func<float,float> view)
            {
                var scale=new FieldScale(found);
                int changes=0;
                for (float now=0; now<seconds;)
                {
                    float work=full*(.3f+.7f*scale.Value*scale.Value), passed=Mathf.Max(work,1000f/120)*.001f;
                    now+=passed;
                    if (scale.Changed(work*clock,passed,3,view(now),24)) ++changes;
                }
                return (changes,scale.Percent);
            }
            Require(Battle(100,10,33,1.9f,t=>82).percent==60,"A chip that is busy without a break got no relief");
            Require(Battle(100,600,16.7f,1.012f,t=>43)==(0,100),"Sixty pictures a second were not enough by the chip's own clock");
            Require(Battle(60,400,11,1.15f,t=>t%10<5 ? 40 : 150)==(4,100),"Lost sharpness did not come back to a player who zooms");
            Require(Battle(70,400,22,1.15f,t=>t%10<5 ? 40 : 150)==(0,70),"Auto tried a step that could not hold");
            return log.ToString();
        }
        static void Congestion() => CrowdChecks.Run();
        static void Cohesion() => CohesionChecks.Run();
        static void Replace() => ReplacementChecks.Run();
        static void Decisions() => DecisionChecks.Run();
        static string RedSalt(Vale vale) => TownChecks.District(vale);
        static string Foundry() => TownChecks.City(Vale.Load(District.Foundry));
        // Red Salt, the six-man march past the stack and logs. Check the walk itself, not just the plan.
        static void SolidYard()
        {
            var rules=new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Faction.Union);
            var game=new Skirmish(Vale.Load(),rules,0);
            // The survey names the stack. The map may set it down a little aside, out of a way it keeps clear.
            int surveyed=Array.FindIndex(Vale.Load().props,p=>p.variety=="YardStack" &&
                (p.Point-new Vector2(308.934f,261.169f)).sqrMagnitude<.01f);
            var stack=game.Map.Layout.props[surveyed];
            Require(stack.variety=="YardStack","the yard stack is gone from the map");
            var box=Battlefield.GoodsPrint(stack,Architecture.Cover(stack));
            var start=new Vector2(284,244);
            var goal=new Vector2(312,264);
            var team=game.StageCheck(1,Role.Line,start);
            March(game,team,goal);
            for (int t=0;t<24*Production.TicksPerSecond;t++)
            {
                game.Tick();
                foreach (var man in team.People) Require(box.Away(man.Position)>0,"walked through the stack");
            }
            Require(team.People.All(p=>p.Position.x>stack.x),"stack stranded a rifleman");

            foreach (var role in new[]{Role.Tank,Role.Hauler})
            {
                var land=Vale.Load();
                var at=new Vector2(512,420);
                stack.x=at.x;
                stack.z=at.y;
                stack.yaw=0;
                var paper=stack;
                paper.variety="YardPaper";
                paper.x-=10;
                land.props=land.props.Where(p=>(p.Point-at).sqrMagnitude>60*60).Append(stack).Append(paper).ToArray();
                var drive=new Skirmish(land,rules,0);
                var vehicle=drive.StageCheck(1,role,at-Vector2.right*25);
                var map=drive.Map;
                var hull=vehicle.Leader;
                bool tracks=hull.Tracked;
                Require(map.Routes.Free(paper.Point,Travel.Foot) && !map.Routes.Free(at,Travel.Foot),"paper or stack footprint");
                float y=map.RootHeight(at)+Laws.RubbleStep;
                ShotPath Through() => ShotPath.First(map,(at-Vector2.up*2).World(y),(at+Vector2.up*2).World(y));
                Require(Through().Material!=CoverMaterial.None,"stack gave no cover");
                var end=at+Vector2.right*25;
                March(drive,vehicle,end);
                var obstacle=Battlefield.GoodsPrint(stack,Architecture.Cover(stack));
                for (int t=0;t<35*Production.TicksPerSecond;t++)
                {
                    drive.Tick();
                    if (!tracks) Require(!obstacle.Touches(hull.Position,hull.Facing,hull.Driver.Half),"a truck went through solid cargo");
                }
                Require((end-hull.Position).sqrMagnitude<1 && map.Cleared.Count(c=>c.flat && c.prop.Point==at)==(tracks ? 1 : 0)
                    && map.Routes.Free(at,Travel.Foot)==tracks && Through().Passed==tracks,"wrong ground after "+role+" passed");
            }

            static void March(Skirmish battle,Section unit,Vector2 to)
            {
                foreach (var p in unit.People) p.PreviousFacing=p.Facing=(to-unit.Position).normalized;
                battle.Tick();
                Require(battle.Move(battle.Groups[unit.Id],to),"march refused");
            }
        }
        static void Rimewater()
        {
            var game=new Skirmish(Vale.Load(District.Rimewater),new MatchRules(BattleMode.TownControl,teamCount:4),17);
            var map=game.Map;
            var winter=map.Layout.Land;
            float sunset=Vale.SecondOf(winter.Id,winter.Sunset);
            Require(Mathf.Abs(Mathf.Repeat(sunset-Vale.SecondOf(winter.Id,winter.Dawn),Vale.Day)-480)<.01f &&
                Mathf.Abs(Vale.Sun(winter.Id,Vale.Hour(winter.Id,sunset)).y)<.001f &&
                !Skirmish.Illumination.LightHours(winter.Id,(int)(sunset/Skirmish.Step)-1) &&
                Skirmish.Illumination.LightHours(winter.Id,(int)(sunset/Skirmish.Step)+1),"Winter light and flare clock disagree");
            // A land whose sun never stands as high as the title asks has its title at noon. No answer at all made that light not a number.
            foreach (var land in new[]{District.RedSalt,District.Foundry,District.Rimewater,District.Fallujah})
            {
                float noon=Vale.Sun(land,12).y;
                foreach (float height in new[]{21.7f,11})
                {
                    float asked=Mathf.Sin(height*Mathf.Deg2Rad), stands=Vale.Sun(land,Vale.HourAt(land,height)).y;
                    Require(Mathf.Abs(stands-Mathf.Min(asked,noon))<.002f,$"{land} asks for a sun at {height} degrees and gets {stands}");
                }
            }
            foreach (var army in game.Armies)
            {
                TownChecks.Column(game,army);
                foreach (var town in game.Towns)
                    Require(map.Routes.Reachable(map.Apron(army.Side),town.Center,Travel.Wheel),
                        $"No road from {army.Yard} to {town.Name}");
            }
            foreach (var house in map.Structures)
                Require(map.Routes.Reachable(map.Yard,house.Door,Travel.Foot),house.Name+" door cut off at "+house.Center);
            var path=map.Layout.props.First(p=>Battlefield.Tree(p.model)).Point;
            var ground=map.Grade((int)path.x,(int)path.y);
            float walk=map.Routes.FootGrade(path,Vector2.right);
            Require(walk<map.Routes.FootGrade(path,Vector2.right,walking:false) &&
                default(Laws.GroundPace).Price(ground,Vector2.right,false)==Mathf.RoundToInt(100/walk),
                "Snow underfoot disagrees with the route estimate");
            var route=new List<Vector2>();
            foreach (var deck in map.Layout.river.decks)
            {
                var from=deck.course[0];
                var to=deck.course[^1];
                Require(map.Routes.Plan(from,to,Travel.Foot,route) && route.All(p=>Mathf.Abs(p.y-from.y)<deck.width),
                    "Walkers detour off the deck at "+from);
                Require(map.Routes.FootGrade((from+to)*.5f,Vector2.right)==1,"Snow penalty on a cleared crossing");
                Require(map.Routes.Free((from+to)*.5f,Travel.Wheel)==(deck.width>3),
                    "Vehicle clearance disagrees with the crossing at "+from);
                Require(!map.Routes.Free((from+to)*.5f+Vector2.up*deck.width,Travel.Foot),"Walkers on the ice at "+from);
            }
            // Tracks resume after a crossing without drawing a chord through the river.
            var marks=new List<Vector3>();
            foreach (var role in new[]{Role.Line,Role.Hauler})
            {
                var p=new Section(0,1,role,"Prints",path,-1,map,0).Leader;
                p.Facing=Vector2.right;
                SnowTracks.Trail trail=default;
                void Visit(Vector2 at)
                {
                    p.Position=at;
                    trail=SnowTracks.Trace(trail,p,map,1,.125f,marks);
                }
                marks.Clear();
                Visit(path);
                Visit(path+Vector2.right);
                Require(marks.Count==(role==Role.Line ? 4 : 8),role+" left the wrong number of prints");
                int count=marks.Count;
                Visit(path+Vector2.right);
                Visit(map.Layout.river.decks[0].course[0]);
                Visit(path);
                Require(marks.Count==count,role+" left a trail while stopped or off the snow");
                Visit(path+Vector2.right);
                Require(marks.Count==2*count,role+" lost the trail on returning to snow");
            }
            var duel=new Skirmish(Vale.Load(District.Rimewater),new MatchRules(BattleMode.TownControl,versus:true,aiMask:2),17);
            duel.EnableDuel();
            for (int t=0;t<1200;t++) duel.Tick();
            foreach (var army in duel.Armies)
                Require(duel.Sections(army.Side).Any(s=>s.Leader!=null && (s.Leader.Position-army.Yard).magnitude>60),
                    "No unit left the opening yard "+army.Yard);
        }

        static void Fallujah()
        {
            var game=new Skirmish(Vale.Load(District.Fallujah),new MatchRules(BattleMode.TownControl),17);
            var map=game.Map;
            var ear=new FieldAcoustics();
            ear.Reset(map);
            Require(ear.PartitionCount==0,"Sound opened distant rooms at startup");
            var block=map.Structures.First(b=>b.City!=null && b.TwoStorey && b.Shell.rooms.Length>0).Center;
            ear.Listen(map,block,Vector2.right,8,false);
            int partitions=ear.PartitionCount;
            ear.Listen(map,block+Vector2.up*100,Vector2.right,150,false);
            ear.Listen(map,block,Vector2.right,8,false);
            Require(partitions>0 && ear.PartitionCount==partitions,"Missing or duplicated partitions on return");
            // Whoever points at a house nobody has been to gets its plan at once, and the stairs when the ways are worked out.
            var strange=map.Structures.FindLast(b=>b.HasTerrace && b.City is { Known:false });
            Require(strange.Floors.All(f=>f.Walls.Count>0 && f.Stairs.Count==0) && !strange.City.Known,"The picture waited for the ways through a house");
            strange.City.Joined();
            Require(strange.Floors.Any(f=>f.Stairs.Count>0),"The plan of a house never got its stairs");
            var current=FieldView.RiverCurrent(map);
            for (int z=0;z<current.Length;z++)
            foreach (var arm in current[z])
                Require(arm.velocity.y<0 && (arm.south==null || Vector2.Dot(arm.south.velocity,arm.velocity)>0),
                    "River reverses across a metre at "+z);
            foreach (var (east,north) in new[]{(442,605),(322,884)})
            {
                var arm=FieldView.ChannelAt(current[north],east);
                float Centre(int z)
                {
                    var reach=FieldView.ChannelAt(current[z],east);
                    return (reach.west+reach.east)*.5f;
                }
                int half=Mathf.RoundToInt((arm.east-arm.west)*.5f);
                var tangent=new Vector2(Centre(north-half)-Centre(north+half),-2*half);
                Require(Vector2.Angle(arm.velocity,tangent)<15,"Current crosses bank at "+north);
            }
            var courses=FieldView.RiverRows(map,out int width,out int rows);
            Require(rows>0 && courses.Length==width*rows,"Missing bridge reflections");
            foreach (var span in map.Bridges)
            {
                bool found=false;
                for (int i=0;i<courses.Length;i+=width)
                {
                    var frame=courses[i];
                    var delta=span.Center-new Vector2(frame.r,frame.g);
                    var axis=new Vector2(frame.b,frame.a);
                    float x=Vector2.Dot(delta,axis);
                    if (x<0 || x>=courses[i+1].r || Mathf.Abs(Vector2.Dot(delta,Vector2.Perpendicular(axis)))>.01f) continue;
                    var record=courses[i+2+(int)x];
                    found=record.r<=x && x<=record.g && record.b>0;
                    if (found) break;
                }
                Require(found,"No reflection for bridge span "+span.Id);
            }
            var street=Enumerable.Range(0,map.Width*map.Height).Select(i=>new Vector2(i%map.Width+.5f,i/map.Width+.5f))
                .First(p=>map.Paved(p) && !map.Bridge(p));
            Require(Laws.SoilAt(map,street).Equals(Laws.Street),"Paved street treated as desert ground");
            foreach (var f in game.Armies)
            {
                TownChecks.Column(game,f);
                var truck=game.Sections(f.Side).Single(s=>s.Role==Role.Hauler);
                Require(map.Routes.Plan(truck.Position,game.ForwardObjective(f.Side).Value,Travel.Wheel,new List<Vector2>()),
                    "No road from the first truck to the first town");
                foreach (var town in game.Towns)
                    Require(game.Map.Routes.Reachable(game.Map.Apron(f.Side),town.Center,Travel.Wheel),
                        $"No road from {f.Yard} to {town.Name}");
            }
            var four=new Skirmish(Vale.Load(District.Fallujah),new MatchRules(BattleMode.TownControl,teamCount:4),17);
            foreach (var f in four.Armies) TownChecks.Column(four,f);
            // The west bank is below the survey datum, still metres above the river.
            var pad=four.Company.Yard+new Vector2(-6,30);
            Require(four.Map.Bed(pad)<0 && !four.Map.InRiver(pad) &&
                four.Placement(four.Company,Works.Helipad,pad,135)==null,"Dry bank refused a landing pad at "+pad);

            var deck=map.Layout.river.decks.OrderByDescending(d=>d.width).First().course;
            var axisOfRoad=(deck[^1]-deck[0]).normalized;
            var middle=map.Bridges.OrderBy(b=>(b.Center-(deck[0]+deck[^1])*.5f).sqrMagnitude).First().Center;
            var file=game.StageCheck(1,Role.Line,middle-axisOfRoad*Skirmish.LocalReach*2);
            game.Tick();
            Require(game.Move(game.Groups[file.Id],middle+axisOfRoad*Skirmish.LocalReach*2) &&
                game.AdvanceUntil(180,()=>file.People.All(p=>p.MarchingToGoal)),"file did not march across the bridge");
            var first=file.People[1];
            first.Previous=first.Position=middle;
            file.ChooseTurns(game);
            Require(map.Bridge(first.Position) && first.LineTurn!=MarchTurn.Cover,"stopped on the bridge to regroup");

            // The Old Bridge's west bank bends away from the straight route to the road.
            var bank=new Vector2(228.5f,870.5f);
            var walker=game.StageCheck(1,Role.Scout,bank);
            var lead=walker.Leader;
            lead.Previous=lead.Position=bank;
            lead.BelowDeck=true;
            Require(map.DeckAt(bank) is { } roof && map.Underpass(roof,bank) &&
                game.Move(game.Groups[walker.Id],new Vector2(219.59f,858.95f)) &&
                game.AdvanceUntil(20*Production.TicksPerSecond,()=>!lead.BelowDeck && lead.Position.y<866),
                "could not walk out from under the bridge at "+lead.Position);
            // On the east bank the road bends through the abutment above the relief column.
            var eastBank=new Vector2(434.5f,902.5f);
            var relief=game.StageCheck(1,Role.Guard,eastBank);
            var guide=relief.Leader;
            guide.Previous=guide.Position=eastBank;
            guide.BelowDeck=true;
            Require(map.DeckAt(eastBank) is { } slab && map.Underpass(slab,eastBank) &&
                game.Move(game.Groups[relief.Id],new Vector2(458,931)) &&
                game.AdvanceUntil(20*Production.TicksPerSecond,()=>!guide.BelowDeck && guide.Position.y>910),
                "relief stopped below the eastern abutment at "+guide.Position);
            Require(!map.Altered.Exists(b=>b.Stage==0 && b.FractureCount==0 && b.Fire==null && b.Integrity==1 && b.Fortification==0),
                "Houses nobody has touched are on the list of those that changed");
        }

        [MenuItem("Holdfast/Bake city survey")]
        public static void BakeCity()
        {
            const District id=District.Fallujah;
            string path="Assets/Resources/"+Vale.SurveyPath(id)+".json";
            var district=Vale.ReadSurvey(id,File.ReadAllText(path));
            district.facades=district.BakeFacades();
            // Parked vehicles and street furniture must leave every rear approach clear.
            var lanes=Array.ConvertAll(district.homes,home=>new DeliverySchedule(home,district.Size));
            district.props=Array.FindAll(district.props,p=>p.model!="Landmark" ||
                !Array.Exists(lanes,lane=>lane.Reserved(p.Point,p.radius)));
            // Save the places found by the same clearance and delivery checks the match uses.
            var map=new Battlefield(district);
            foreach (var lane in lanes) lane.CheckLane(map,checkProps:true);
            File.WriteAllText(path,JsonUtility.ToJson(map.Layout));
            AssetDatabase.ImportAsset(path);
        }

        // A round opens the roof it lands on, the next one the deck below it, and every outer wall can be breached, in a recess too.
        static void CityHoles()
        {
            var layout=Vale.Load(District.Fallujah);
            Require(layout.facades==layout.BakeFacades(),"City survey is out of date. Run Holdfast/Bake city survey");
            var map=new Battlefield(layout);
            Require(map.Layout==layout,"Street goods still need moving. Run Holdfast/Bake city survey");
            int roofs=0, second=0, walls=0, recessed=0;
            for (int i=0;i<map.Structures.Count;i+=Math.Max(1,map.Structures.Count/70))
            {
                var house=map.Structures[i];
                if (house.City==null) continue;
                var plan=house.City.Plan();
                Vector3 World(Vector3 p) => house.ToWorld(p.Ground()).World(house.Foundation+p.y);
                bool Solid(float[] blocks,Vector3 p)
                {
                    for (int k=0;k<blocks.Length;k+=6)
                        if (p.x>blocks[k] && p.y>blocks[k+1] && p.z>blocks[k+2] && p.x<blocks[k+3] && p.y<blocks[k+4] && p.z<blocks[k+5]) return true;
                    return false;
                }
                foreach (var wall in plan.Walls)
                {
                    if (wall.Part!=HousePlan.Part.Outside) continue;
                    foreach (var box in wall.Boxes())
                    {
                        if (box.size.y<2.5f || Mathf.Max(box.size.x,box.size.z)<1.5f) continue;
                        var hurt=new Structure(house.Id,house.City,map.Size);
                        int across=box.size.x<box.size.z ? 0 : 2;
                        var at=box.center;
                        var skin=at;
                        skin[across]=box.max[across];
                        hurt.StrikeWall(hurt.ToWorld(skin.Ground()).World(hurt.Foundation+skin.y),BlastCharge.Mortar.Breach,1);
                        Require(hurt.FractureCount==1 && hurt.Fracture(0).Opened && !hurt.Fracture(0).OnRoof && !Solid(hurt.WallBlocks,at),
                            $"No hole in the outer wall of house {i} at {at}");
                        walls++;
                        if (Mathf.Min(house.Half.x-Mathf.Abs(at.x),house.Half.y-Mathf.Abs(at.z))>.6f) recessed++;
                    }
                }
                var place=plan.Rooms[0].Area.center.World(HousePlan.Deck(plan.Floors));
                var above=World(place+Vector3.up*6);
                for (int storey=plan.Floors;storey>0;storey--)
                {
                    var hit=ShotPath.First(map,above,World(place.Ground().World(0)));
                    float y=above.y+(World(place.Ground().World(0)).y-above.y)*hit.Time-house.Foundation;
                    // A stair, a cupboard or a breast wall can stand under the hole.
                    if (hit.Passed || Mathf.Abs(y-HousePlan.Deck(storey))>.03f) break;
                    int before=house.FractureCount;
                    house.StrikeWall(World(place.Ground().World(y)),BlastCharge.Mortar.Breach,1);
                    Require(house.FractureCount==before+1 && house.Fracture(before).OnRoof && house.Fracture(before).Opened,
                        $"No hole in deck {storey} of house {i}");
                    var through=ShotPath.First(map,above,World(place.Ground().World(y-.6f)));
                    Require(through.Passed || above.y+(World(place.Ground().World(y-.6f)).y-above.y)*through.Time-house.Foundation<y-.15f,
                        $"The hole in deck {storey} of house {i} is still shut");
                    if (storey==plan.Floors) roofs++; else second++;
                }
            }
            // Where the picture has lost the roof, nothing holds a shot there either.
            var low=map.Structures.Find(b => b.City is { Stairs:false } && b.FractureCount==0);
            var middle=low.City.Plan().Rooms[0].Area.center;
            Vector3 Over(float y) => low.ToWorld(middle).World(low.Foundation+low.Eaves+y);
            Require(!ShotPath.First(map,Over(4),Over(-.4f)).Passed,"No roof on a sound house");
            low.Integrity=.2f;
            Require(ShotPath.First(map,Over(4),Over(-.4f)).Passed,"A roof that is gone still stops a shot");
            low.Integrity=.4f;
            Require(!ShotPath.First(map,Over(4),Over(-.4f)).Passed,"Half a repair left the roof open");
            low.Integrity=1;
            Require(!ShotPath.First(map,Over(4),Over(-.4f)).Passed,"A mended house has no roof");
            // The picture asks only the houses on this list what has become of them.
            var sound=map.Structures.FindLast(b => b.City!=null && b.CanAdapt && !map.Altered.Contains(b));
            var struck=sound.ToWorld(sound.City.Plan().Rooms[0].Area.center).World(sound.Foundation+1);
            sound.AfterHit(sound.ToWorld(new(sound.Half.x,0)).World(sound.Foundation+1.5f),BlastCharge.Mortar.Breach);
            Require(!map.Altered.Contains(sound),"A hit that was only weighed is on the list of the city's houses");
            Skirmish.Kindle(sound,1,struck);
            Require(sound.Fire!=null,"The house didn't catch fire");
            Require(map.Altered.Count==new HashSet<Structure>(map.Altered).Count,"A house is on the list of the city's houses twice");
            foreach (var b in map.Structures)
                Require(b.City==null || b.Stage==0 && b.FractureCount==0 && b.Fire==null || map.Altered.Contains(b),$"House {b.Id} is hurt and not on the list");
            Require(roofs>20 && second>5 && walls>100 && recessed>5,$"Too few holes to judge: {roofs} roofs, {second} decks below, {walls} walls, {recessed} recessed");
        }

        // The walls round the yards of the city. Whoever lives behind one has a way out, a gate lets through what the wall
        // beside it stops, and a shell opens the wall for good.
        static void YardWalls()
        {
            var bare=Vale.Load(District.Fallujah);
            bare.yards=new YardSurvey[0];
            var open=new Battlefield(bare);
            var layout=Vale.Load(District.Fallujah);
            var map=new Battlefield(layout,out var survey);
            for (int i=0;i<map.Structures.Count;i++)
                if (map.Structures[i].City!=null && open.Routes.Reachable(open.Structures[i].Door,open.Yard,Travel.Foot))
                    Require(map.Routes.Reachable(map.Structures[i].Door,map.Yard,Travel.Foot),
                        $"Walls shut in house {i}. Bake the yards again (Art/fallujah.py, FallujahClosed.png)");
            for (int i=0;i<layout.Armies;i++)
                Require(map.Routes.Reachable(map.Yard,i==0 ? map.Yard : map.Opposite,Travel.Wheel),"A yard wall across the only road");
            var wear=new FieldView.GroundWear(map.Size);
            foreach (var _ in wear.Survey(map)) {}
            foreach (var yard in layout.yards)
                if (yard.Gate.leg>=0) Require(wear.Gate(yard,map.Routes),"No worn path through the gate of yard "+yard.house);
            foreach (var (a,b,radius,_) in wear.Marks)
                if (radius==FieldView.GroundWear.FootPath && map.Routes.Free(a,Travel.Foot) && map.Routes.Free(b,Travel.Foot))
                    Require(map.Routes.OpenSegment(a,b,Travel.Foot),$"A path from {a} to {b} cuts through the wall");
            int gates=0, walls=0;
            for (int i=0;i<layout.yards.Length && walls<40;i++)
            {
                var yard=layout.yards[i];
                if (yard.Gate.leg<0) continue;
                var (a,b)=yard.Leg(yard.Gate.leg);
                var way=(b-a).normalized;
                var across=Vector2.Perpendicular(way);
                bool Clear(Vector2 at) => open.Routes.OpenSegment(at-across*1.5f,at+across*1.5f,Travel.Foot) &&
                    ShotPath.First(open,(at-across*1.5f).World(open.Natural(at)+1.2f),(at+across*1.5f).World(open.Natural(at)+1.2f)).Passed;
                bool Passes(Vector2 at) => ShotPath.First(map,(at-across*1.5f).World(map.Natural(at)+1.2f),(at+across*1.5f).World(map.Natural(at)+1.2f)).Passed;
                bool Sees(Vector2 at) => map.ClearSight(at-across*1.5f,1.2f,at+across*1.5f,1.2f);
                bool Walks(Vector2 at) => map.Routes.OpenSegment(at-across*1.5f,at+across*1.5f,Travel.Foot);
                var gate=a+way*yard.Gate.along;
                // Another wall may run close behind the gate.
                if (Clear(gate) && Walks(gate))
                {
                    gates++;
                    Require(Passes(gate) && Sees(gate),$"Gate {i} is drawn open and stops a shot");
                }
                var wall=gate+way*5;
                if (yard.Gate.along+7>Vector2.Distance(a,b) || !Clear(wall)) continue;
                walls++;
                Require(!Passes(wall) && !Sees(wall) && !Walks(wall),$"Yard wall {i} lets through a shot, a look or a man");
                if (walls>8) continue;
                int before=map.YardGaps.Count;
                Require(!map.BreachWalls(wall+across*.2f,BlastCharge.Drone) && map.YardGaps.Count==before,"A small burst took down a yard wall");
                Require(map.BreachWalls(wall+across*.2f,BlastCharge.Howitzer) && map.YardGaps.Count>before,"A howitzer shell left a yard wall standing");
                Require(Passes(wall) && Sees(wall) && Walks(wall),$"The gap in yard wall {i} is still shut");
                bool SurveyOpen() => survey.Routes.OpenSegment(wall-across*1.5f,wall+across*1.5f,Travel.Foot);
                Require(!SurveyOpen(),$"Unreported gap in yard wall {i} reached the planner");
                Require(survey.BreachWalls(wall+across*.2f,BlastCharge.Howitzer) && SurveyOpen(),
                    $"The planner could not open yard wall {i} on its own map");
            }
            Require(gates>20 && walls>20,"Too few gates and walls to judge");
        }

        static string SurveyIsolation()
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var original=Vale.Load();
            double first=clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            var changed=Vale.Load(District.RedSalt);
            changed.levels[0]++;
            changed.props[0].x+=1;
            var next=Vale.Load((District)(-1));
            double repeat=clock.Elapsed.TotalMilliseconds/2;
            foreach (var map in new[]{original,changed,next})
                Require(map.Id==District.RedSalt && map.Size.Width==1280 && map.Size.Height==1024 &&
                    map.towns.Length==5,"Wrong Red Salt survey for default, explicit or invalid selection");
            for (var id=(District)0;id<=District.RedSalt;id++)
                Require(Vale.Load(id).Id==District.RedSalt && Vale.Title(id)==original.Name,"stale district selection: "+id);
            var city=Vale.Load(District.Foundry);
            var river=Vale.Load(District.Fallujah);
            Require(river.Id==District.Fallujah && river.houses.Length>0 && river.yards.Length>0 &&
                river.river?.water?.Length>0 && river.river.decks.Length>=2 &&
                river.levels.Length==(river.Size.Width+1)*(river.Size.Height+1),"Incomplete river survey");
            foreach (var field in new[]{original.Size,river.Size,new FieldSize(2560,2048)})
            {
                var corner=new Vector2(field.Width-.125f,field.Height-.125f);
                int key=field.StrikePointKey(corner);
                Require(field.TryStrikePoint(key,out var spot) && spot==corner && field.StrikePointKey(spot)==key &&
                    field.StrikePointKey(corner+Vector2.right)<0,"Ground cursor wrapped at the survey edge");
            }
            var desert=Vale.Load(District.RedSalt);
            Require(city.Id==District.Foundry && city.home!=original.home && !city.levels.SequenceEqual(original.levels)
                && desert.Id==District.RedSalt && desert.levels.SequenceEqual(original.levels),"Survey switch reused the wrong terrain");
            Require(next.levels[0]==original.levels[0] && next.levels[0]!=changed.levels[0] &&
                    next.props[0].x==original.props[0].x && next.props[0].x!=changed.props[0].x,
                "Terrain edits leaked between checks");
            foreach (var field in typeof(Vale).GetFields(System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public))
                if (field.FieldType.IsArray)
                    Require(field.GetValue(next)!=field.GetValue(changed),"Shared survey array "+field.Name);
            return $"First load {first:F2} ms, repeat {repeat:F2} ms per load";
        }
        static void Tow(Vale vale) => TowChecks.Run(vale);
        static void Capture(Vale vale) => CaptureChecks.Run(vale);
        static void InfantrySmoke(Vale vale) => InfantrySmokeChecks.Run(vale);
        static void Ew(Vale vale) => EwChecks.Run(vale);
        static void Phone(Vale vale) => PhoneChecks.Run(vale);
        static void Recon(Vale vale) => ReconChecks.Run(vale);
        static void Stealth(Vale vale) => StealthChecks.Run(vale);
        static void Fire(Vale vale) => FireChecks.Run(vale);
        static void Bridge(Vale vale) => BridgeChecks.Run(vale);
        static void Temporary(Vale vale) => TemporaryChecks.Run(vale);
        static void Salvage(Vale vale) => SalvageChecks.Run(vale);
        static string FlightOrders(Vale vale) => FlightOrderChecks.Run(vale);
        static void Suppress(Vale vale) => SuppressChecks.Run(vale);
        static void Craters(Vale vale) => CratersChecks.Run(vale);
        static void Veterans(Vale vale) => VeteransChecks.Run(vale);
        static void Light(Vale vale) => LightChecks.Run(vale);
        static void Engineering(Vale vale) => EngineeringChecks.Run(vale);
        static void Equipment(Vale vale) => EquipmentChecks.Run(vale);
        static void VehicleCrew(Vale vale) => CrewChecks.Run(vale);
        static string Weather() => WeatherChecks.Run();
        static void LastOut() => LastOutChecks.Run();
        static string LanState(Vale vale) => LanStateChecks.Run(vale);
        static string Databuddy() => MatchSharing.Verify(false);
        static string DatabuddyLive() => MatchSharing.Verify(true);
        static string Balance(Vale vale) => BalanceChecks.Run(vale);
        static string Counters(Vale vale) => BalanceChecks.Counters(vale);
        static string InfantryContact(Vale vale) => BalanceChecks.InfantryContact(vale);
        static string OwnCover(Vale vale) => BalanceChecks.OwnCover(vale);
        static string GunCoverWest(Vale vale) => BalanceChecks.GunCover(vale,1);
        static string GunCoverEast(Vale vale) => BalanceChecks.GunCover(vale,-1);
        static string LongRangeCover(Vale vale) => BalanceChecks.LongRangeCover(vale);
        static string Batteries(Vale vale) => BalanceChecks.Batteries(vale);
        static string BatteryPressure(Vale vale) => BalanceChecks.BatteryPressure(vale);
        static string Targeting(Vale vale) => BalanceChecks.Targeting(vale);
        static string Pacing() => BalanceChecks.Pacing();
        static string Towns(Vale vale) => TownChecks.Run(vale);
        static string CommanderHabits() => CommanderHabitChecks.Run();
        static string Lessons() => TownChecks.Lessons();
        static string LastStand() => TownChecks.LastStand();
        static void Response() => ResponseChecks.Run();
        static void Traffic() => RoadChecks.Run();
        static void MixedTraffic() => RoadChecks.MixedTraffic();
        static void OpeningRace() => RoadChecks.OpeningRace();
        static void Driving() => DrivingChecks.Run();
        static void DirectControl() => DirectControlChecks.Run();
        static void Shelter() => ShelterChecks.Run();
        static void Roster() => RosterChecks.Run();
        static string Load() => LoadChecks.Run();
        static string LoadRedSalt() => Load();
        static string Duel() => DuelChecks.Run();
        static string Matchups() => DuelChecks.Matchups();
        static string JevStock() => DuelChecks.Match(false,false);
        static string Jev() => DuelChecks.Match(true,false);
        static string JevReplay() => DuelChecks.Match(true,true);
        // The resident commander's attacks as a player holding FOB Alder meets
        // them (see RivalWatch): warning, waves, adaptation, tanks.
        // The verdict is on a company without an outpost; the rest is logged.
        static string Rival(Vale vale)
        {
            var seeds=new[]{17,43,89,137};
            var hold=RivalWatch.Defence(vale,seeds,20,outpost:false);
            Debug.Log("RIVAL no outpost "+hold+";"+hold.Detail);
            var watched=RivalWatch.Defence(vale,seeds,20);
            Debug.Log("RIVAL defence "+watched+";"+watched.Detail);
            foreach (var difficulty in new[]{Difficulty.Regular,Difficulty.Easy})
                Debug.Log($"RIVAL {difficulty} no outpost "+RivalWatch.Defence(vale,seeds,20,difficulty,false));
            var siege=RivalWatch.Defence(vale,seeds,40,outpost:false,ring:8);
            Debug.Log("RIVAL siege "+siege+";"+siege.Detail);
            var wall=RivalWatch.TankWall(vale,seeds);
            Debug.Log("RIVAL tank wall "+wall);
            string verdict=RivalWatch.Verdict(hold,siege,wall);
            Require(verdict==null,"rival commander: "+verdict);
            Require(hold.Kinds[(int)Approach.Flank]>0,"No unforced flank in the rival panel: "+hold.Mix());
            return $"no outpost: {hold}; siege: {siege}; tank wall: {wall}";
        }
        static string Seed20967(Vale vale) => StressRun(vale,50,20967);
        static string Seed317(Vale vale) => StressRun(vale,10,317);
        static string Seed911(Vale vale) => StressRun(vale,10,911);
        static void Vehicles() => VehicleChecks.Run();
        static void Behavior() => BehaviorChecks.Run();
        static string Encounters() => BehaviorChecks.Encounters();
        static void StepContact() => StepContactChecks.Run();
        static void MoteContact() => MoteContactChecks.Run();
        static void Smoke() => SmokeChecks.Run();
        internal static void WriteAudio(string name,IList<float> samples,int rate)
        {
            var path=Path.Combine(Directory.GetCurrentDirectory(),"Logs","siltline",name+".wav");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var file=new BinaryWriter(File.Create(path));
            int bytes=samples.Count*2;
            file.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); file.Write(36+bytes); file.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            file.Write(16); file.Write((short)1); file.Write((short)1); file.Write(rate); file.Write(rate*2);
            file.Write((short)2); file.Write((short)16); file.Write(System.Text.Encoding.ASCII.GetBytes("data")); file.Write(bytes);
            foreach (float s in samples) file.Write((short)Mathf.Clamp(Mathf.RoundToInt(s*32767),-32768,32767));
        }

        // Optional export for the listening pack. Use the same generator as
        // the contact mixer, without adding a second copy to player resources.
        static void Foley()
        {
            foreach (FoleyTone tone in Enum.GetValues(typeof(FoleyTone)))
            {
                var clip=FieldFoley.Make(tone);
                try
                {
                    var samples=new float[clip.samples];
                    Require(clip.GetData(samples,0) && Array.Exists(samples,x=>Mathf.Abs(x)>.005f),tone+" silent");
                    WriteAudio(Path.Combine("Foley",tone.ToString()),samples,clip.frequency);
                }
                finally { if (!UnityEditor.EditorUtility.IsPersistent(clip)) UnityEngine.Object.DestroyImmediate(clip); }
            }
        }

        static void SpatialAudio() => SpatialAudioChecks.Run();
        static string RadioNet(Vale vale) => RadioChecks.Run(vale);
        static string Diagnostics(Vale vale) => DiagnosticsChecks.Run(vale);
        static void FieldWear() => FieldWearChecks.Run();
        static void ConstructionStages() => ConstructionChecks.Run();
        static void Infantry() => InfantryChecks.Run();
        static void Supply() => SupplyChecks.Run();
        static void SupplyMap() => SupplyMapChecks.Run();
        static string Crewing() => BuildingChecks.Run();

        public static string Verify()
        {
            Signs();
            Steering();
            Sharpness();
            Shelter();
            Hedges();
            Roster();
            Cohesion();
            Congestion();
            Replace();
            Decisions();
            Response();
            Traffic();
            MixedTraffic();
            OpeningRace();
            Driving();
            Vehicles();
            Supply();
            SupplyMap();
            Crewing();
            Behavior();
            Encounters();
            Infantry();
            StepContact();
            Surrender();
            MoteContact();
            Smoke();
            SpatialAudio();
            FieldWear();
            ConstructionStages();
            Vale vale=Vale.Load();
            SurveyIsolation();
            SolidYard();
            Weather();
            LanState(vale);
            DirectControlChecks.Run();
            PlaygroundChecks.Run();
            Tow(Vale.Load());
            Capture(Vale.Load());
            InfantrySmoke(Vale.Load());
            Ew(Vale.Load());
            Phone(Vale.Load());
            Recon(Vale.Load());
            Stealth(Vale.Load());
            Fire(Vale.Load());
            Bridge(Vale.Load());
            Temporary(Vale.Load());
            Salvage(Vale.Load());
            FlightOrders(Vale.Load());
            Suppress(Vale.Load());
            Craters(Vale.Load());
            Veterans(Vale.Load());
            Light(Vale.Load());
            Engineering(Vale.Load());
            Equipment(Vale.Load());
            VehicleCrew(Vale.Load());
            LastOut();
            Livery(vale);
            Factions(vale);
            Raid(vale);
            Diagnostics(vale);
            Targeting(vale);
            InfantryContact(vale);
            OwnCover(vale);
            GunCoverWest(vale);
            GunCoverEast(vale);
            LongRangeCover(vale);
            Pacing();
            Databuddy();
            Endurance(vale);
            Logistics(vale);
            Adaptations(vale);
            UnitOrders(vale);
            ShelterOrders(vale);
            CasualtyLatency(vale);
            RadioCaptions();
            RadioNet(vale);
            TankGun();
            Mortars(vale);
            HullsApart();
            MotorTraffic(vale);
            Composition(vale);
            string camera=Camera(vale);
            Opening(vale);
            Economy(vale);
            Orders(vale);
            Clearing();
            DrawnTrench(vale);
            Intel(vale);
            Rescue(vale);
            string combat=Combat();
            Construction(vale);
            TrenchLinks(vale);
            TrenchMeshes();
            LocalCrews();
            GroupPositions();
            TrenchThrough();
            TrenchOrders(vale);
            AutoAccess(vale);
            string works=Labour(vale);
            string defences=Defences(vale);
            string buildings=Buildings(vale);
            string movement=Movement(vale);
            string battle=Battle(vale);
            Modes(vale);
            Towns(vale);
            CommanderHabits();
            Lessons();
            LastStand();
            RedSalt(vale);
            Foundry();
            Fallujah();
            Rimewater();
            YardWalls();
            CityHoles();
            Difficulties(vale);
            string edges=Edges(vale);
            string formation=Formation(vale);
            string bounding=Bounding();
            string determinism=Determinism(vale);
            string conquest=Conquest();
            string fortress=Fortress();
            string offensive=Offensive(vale);
            string recovery=Recovery(vale);
            string soak=Soak(vale);
            string load=Load();
            return $"Alder passed: {camera}, quiet opening, excavator construction, purchases, comms, independent orders, rescue, {combat}, earthworks, {works}, {defences}, {buildings}, {movement}, {battle}; "+
                $"edges: {edges}; {formation}; {bounding}; determinism {determinism}; {conquest}; {fortress}; {offensive}; {recovery}; {soak}; {load}.";
        }

        static string Factions(Vale vale) => FactionChecks.Run(vale);
        static string Raid(Vale vale) => RaidChecks.Run();

        // Unity's translation for the Mac may keep a whole number in half a float and read it back as another. A loop that counts with
        // it never ends, and macOS takes the chip away from the game. FullPrecision.hlsl keeps the halves out. Asked of the
        // shaders as the game draws them: with every set of keywords of their materials, alone and in a batch.
        static readonly Regex garbledNumber=new(@"as_type<u?int\d?>\(float\d?\([^)]*xlat16_",RegexOptions.Compiled);
        static string WholeNumbers()
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            string[] lit={ "_CLUSTER_LIGHT_LOOP","_FOG_ANALYTIC","_LIGHT_COOKIES","_MAIN_LIGHT_SHADOWS","_SHADOWS_SOFT" };
            var paints=AssetDatabase.FindAssets("t:Material",new[]{"Assets/Resources"}).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Material>)
                .Where(paint => paint && AssetDatabase.GetAssetPath(paint.shader).StartsWith("Assets/")).ToLookup(paint => paint.shader,paint => paint.shaderKeywords);
            var garbled=new List<string>();
            int asked=0;
            foreach (var shader in AssetDatabase.FindAssets("t:Shader",new[]{"Assets"}).Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<Shader>))
            {
                // The map gives its ground the keyword of its land, and by day the one without lamps.
                var lands=shader.name=="Siltline/Amber ground" ? Landscape.Lands.Values.SelectMany(land => new[]{ new[]{ land },new[]{ land,FieldWarmup.Unlit } }) : Enumerable.Empty<string[]>();
                var faces=paints[shader].Concat(lands).Append(Array.Empty<string>()).Select(own => own.OrderBy(word => word).ToArray()).GroupBy(own => string.Join(" ",own)).Select(same => same.First());
                var level=ShaderUtil.GetShaderData(shader).GetSubshader(0);
                for (int i=0;i<level.PassCount;i++)
                {
                    var pass=level.GetPass(i);
                    if (!pass.HasShaderStage(UnityEditor.Rendering.ShaderType.Fragment)) continue;
                    foreach (var own in faces)
                    foreach (var batch in new[]{ Array.Empty<string>(),new[]{ "INSTANCING_ON" } })
                    {
                        var words=lit.Concat(own).Concat(batch).ToArray();
                        var made=pass.CompileVariant(UnityEditor.Rendering.ShaderType.Fragment,words,UnityEditor.Rendering.ShaderCompilerPlatform.Metal,BuildTarget.StandaloneOSX);
                        if (!made.Success) continue;
                        string text=System.Text.Encoding.UTF8.GetString(made.ShaderData);
                        if (!text.Contains("metal_stdlib")) throw new InvalidOperationException($"{shader.name}, {pass.Name}: the Mac's program can't be read");
                        asked++;
                        if (garbledNumber.Match(text) is { Success: true } found)
                            garbled.Add($"{shader.name}, {pass.Name} with {string.Join(" ",own.Concat(batch))}: {found.Value}");
                    }
                }
            }
            if (garbled.Count>0) throw new InvalidOperationException($"{garbled.Count} of {asked} programs for the Mac lose whole numbers in half floats, see FullPrecision.hlsl: "+string.Join("; ",garbled.Take(12)));
            return $"{asked} programs for the Mac read in {clock.Elapsed.TotalSeconds:F0} s, none garbled";
        }

        static void Livery(Vale vale)
        {
            foreach (var unit in Profile.SharedOrders.Where(u=>!Profile.Retired(u.Family)))
                Require(Resources.Load<GameObject>("Field/Models/"+unit.RivalModel),"missing Frontier art: "+unit.RivalModel);

            foreach (var (alder,unionSide) in new[]{ (Faction.Union,1),(Faction.Frontier,-1) })
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:alder));
                foreach (int viewer in new[]{ 1,-1 })
                {
                    game.Viewer=viewer;
                    var (union,frontier)=viewer==unionSide ? (game.Own.Faction,game.Foe.Faction) : (game.Foe.Faction,game.Own.Faction);
                    Require(union==Faction.Union && frontier==Faction.Frontier,$"factions reversed for Alder {alder}, viewer {viewer}");
                    foreach (var unit in Profile.SharedOrders.Where(u=>!Profile.Retired(u.Family)))
                    {
                        Require(unit.ModelFor(union)==unit.Model && !unit.SwapsUniform(union) && unit.NameFor(union)==unit.Name,
                            $"wrong Union livery for {unit.Family}, viewer {viewer}");
                        Require(unit.ModelFor(frontier)==(unit.Human ? unit.Model : unit.RivalModel) &&
                            unit.SwapsUniform(frontier)==unit.Human && unit.NameFor(frontier)==unit.RivalName,
                            $"wrong Frontier livery for {unit.Family}, viewer {viewer}");
                    }
                }
            }
        }

        static void SupplyLevels()
        {
            Require(!MatchRules.Supports((BattleMode)200,2) && !MatchRules.Supports((BattleMode)200,4),
                "an unknown mode from a packet was accepted");
            var setup=new MatchRules(BattleMode.TownControl).With(mode:BattleMode.Holdout);
            Require(setup.Minutes==MatchRules.DefaultMinutes(BattleMode.Holdout) &&
                setup.With(mode:BattleMode.Breakthrough).Minutes==new MatchRules(BattleMode.Breakthrough).Minutes &&
                setup.With(minutes:30).With(mode:BattleMode.Breakthrough).Minutes==30,
                "changing mode must follow its default clock or keep the chosen limit");
            foreach (BattleMode mode in Enum.GetValues(typeof(BattleMode)))
            {
                int gap=int.MaxValue, squads=0;
                foreach (Difficulty level in Enum.GetValues(typeof(Difficulty)))
                {
                    var rules=new MatchRules(mode,rival:level);
                    int interval=new DeliverySchedule(default,difficulty:rules.DifficultyFor(-1)).Interval;
                    int stock=rules.Supplies, lines=rules.OpeningSquads(-1);
                    if (rules.Contest.Sandbox)
                    {
                        Require(lines==0 && !MatchRules.Supports(mode,3),"playground opens empty with two sides");
                        continue;
                    }
                    bool timed=mode is BattleMode.Holdout or BattleMode.Breakthrough;
                    Require(interval<gap && interval>=DeliverySchedule.Period && lines>=squads && lines>=1 &&
                        stock==DeliverySchedule.YardBeds*DeliverySchedule.Stores/DeliverySchedule.Recruits &&
                        lines==(timed ? rules.Share(-1,2) : rules.Towns && level==Difficulty.Easy ? 1 : 2) &&
                        (level!=Difficulty.Veteran || interval==DeliverySchedule.Period && stock==rules.Supplies && lines==2),
                        $"{mode} {level} gives {stock} stores, {lines} squads and convoys every {interval}s");
                    (gap,squads)=(interval,lines);
                }
            }
        }

        static void Difficulties(Vale vale)
        {
            SupplyLevels();
            foreach (Difficulty difficulty in Enum.GetValues(typeof(Difficulty)))
            {
                void Opening(Skirmish match,int side,int lines,int stock,int staff=0)
                {
                    var army=match.Of(side);
                    var units=match.Sections(side);
                    match.CheckOpeningRoster();
                    Require(units.Count==army.Count && units.Count(u=>u.Role==Role.Line)==lines,
                        $"starting company on side {side}, {difficulty}");
                    // A computer army in Town Control brings its commander's support. What that leaves of the standard price is in the stores.
                    int stores=stock, people=staff;
                    if (match.Rules.Mode==BattleMode.TownControl && match.Planner(army)!=null)
                        foreach (var (unit,sign) in Skirmish.Contest.OpeningYard(match.Rules,match.Map.Layout,side,0).Select(role=>(Profile.Find(role),1))
                            .Concat(units.Where(u=>u.Stats!=Profile.Find(Role.Line)).Select(u=>(u.Stats,-1))))
                        {
                            var (cost,crew,_)=army.RecruitOffer(unit);
                            (stores,people)=(stores+sign*cost,people+sign*crew);
                        }
                    Require(army.Supplies==stores && army.Personnel==people,$"opening stock on side {side}, {difficulty}");
                }

                int interval=new DeliverySchedule(default,difficulty:difficulty).Interval;
                var rules=new MatchRules(BattleMode.Holdout,1,100,difficulty);
                var a=new Skirmish(vale,rules);
                var b=new Skirmish(vale,rules);
                int defenders=difficulty==Difficulty.Veteran ? 2 : 1;
                int supplies=rules.Supplies;
                Opening(a,1,2,100);
                Opening(a,-1,defenders,supplies);
                var crossing=new Skirmish(vale,rules.With(mode:BattleMode.Breakthrough));
                Opening(crossing,1,3,100);
                Opening(crossing,-1,defenders,supplies);
                foreach (var mode in new[]{BattleMode.Holdout,BattleMode.Breakthrough})
                {
                    var attacker=new MatchRules(mode,supplies:300,rival:difficulty,aiMask:1);
                    var custom=new Skirmish(vale,attacker);
                    Opening(custom,1,attacker.Share(1,mode==BattleMode.Breakthrough ? 3 : 2),300,DeliverySchedule.FirstRecruits);
                    Opening(custom,-1,2,300,DeliverySchedule.FirstRecruits);
                }
                Opening(new Skirmish(vale,rules.With(mode:BattleMode.Conquest)),-1,2,100);
                foreach (var mode in new[]{BattleMode.TownControl,BattleMode.Conquest})
                {
                    var solo=new MatchRules(mode,rival:difficulty);
                    Require(solo.OpeningCarrier(vale,1) && solo.OpeningCarrier(vale,-1)==(difficulty!=Difficulty.Easy),
                        $"{difficulty} {mode}: the carrier of the wrong side was taken");
                }
                var lesson=Training.Rules(Faction.Union);
                Require(!lesson.OpeningCarrier(vale,1) && !lesson.OpeningCarrier(vale,-1),"a carrier in the guided battle");
                for (int tick=1;tick<=rules.Deadline;tick++)
                {
                    float money=a.Rival.Supplies;
                    int staff=a.Rival.Personnel;
                    if (tick==2)
                    {
                        var sighting=new Sighting(1000,tick,"Scout",a.Company.Yard,Vector2.right,Role.Line);
                        a.ResidentDesk.Receive(sighting,tick);
                        b.ResidentDesk.Receive(sighting,tick);
                    }
                    a.Tick();
                    b.Tick();
                    if (tick<=2) Require(a.LastCommandTick==tick,"late opening or report "+difficulty);
                    if (tick==DeliverySchedule.First*20)
                        Require(a.Rival.Inbound.Deliveries==1 && a.Rival.Inbound.Interval==interval &&
                            a.Company.Inbound.Interval==DeliverySchedule.Period &&
                            a.Rival.Supplies-money==DeliverySchedule.Stores && a.Rival.Personnel-staff==DeliverySchedule.FirstRecruits,
                            "delivery advantage "+difficulty);
                    if (tick%100==0) Require(a.StateHash()==b.StateHash(),"divergent battle "+difficulty);
                }
                Require(a.Result==Ending.AlderLost && b.Result==a.Result && a.Evacuated==0,"battle result "+difficulty);

                // Put the computer in Alder and Birch. Upgrading never moves a load already due.
                var mixed=new Skirmish(vale,new MatchRules(BattleMode.TownControl,rival:difficulty,teamCount:4,aiMask:5));
                var humanRoad=mixed.Rival.Inbound;
                int human=humanRoad.IntervalFor(humanRoad.Fleet+1);
                foreach (var army in mixed.Armies)
                {
                    Opening(mixed,army.Side,army.Side>0 ? defenders : 2,MatchRules.DefaultSupplies(mixed.Rules.Mode),DeliverySchedule.YardBeds);
                    int opening=army.Draft;
                    var housing=new Site { Type=Works.Bunkhouse, Side=army.Side };
                    army.Sites.Add(housing);
                    Require(opening==DeliverySchedule.Recruits && army.Beds==DeliverySchedule.YardBeds+housing.Plan.Beds && army.Draft>opening,
                        $"a bunkhouse brings no more recruits on side {army.Side}, {difficulty}");
                    housing.Lost=true;
                    Require(army.Draft==opening && army.Beds==DeliverySchedule.YardBeds,"lost bunkhouse kept its beds");
                    var road=army.Inbound;
                    bool slower=army.Side>0 && difficulty!=Difficulty.Veteran;
                    int upgraded=road.IntervalFor(road.Fleet+1);
                    Require(upgraded<road.Interval && (slower ? upgraded>human : upgraded==human),
                        $"upgraded convoy pace on side {army.Side}, {difficulty}");
                    const int first=DeliverySchedule.First*Production.TicksPerSecond;
                    int clearance=humanRoad.IntervalFor(100);
                    int second=first+clearance*Production.TicksPerSecond;
                    int third=second+Mathf.Min(2*clearance,upgraded)*Production.TicksPerSecond;
                    for (int t=1;t<=third;t++)
                    {
                        if (t==first+1) ++road.Fleet;
                        if (road.Advance()!=(t==first || t==second || t==third))
                            throw new InvalidOperationException($"Wrong convoy on side {army.Side}, {difficulty} at {t}");
                        if (t==second)
                            Require(road.Deliveries==2 && road.Interval==upgraded && road.Remaining==Mathf.Min(2*clearance,upgraded),
                                "The upgraded fleet lost its opening dispatch or normal pace");
                    }
                }

                // Compare identical orders at the starting FOB, independent of
                // what each commander would choose to spend its supplies on.
                var game=new Skirmish(vale,rules);
                var rival=game.Rival;
                rival.Personnel=12;
                rival.Supplies=rival.UnitCost(Role.Line);
                Require(game.OrderUnit(rival,Role.Line)==null,"production fixture "+difficulty);
                var order=rival.Queue[0];
                Require(order.Left==Skirmish.Duration(Role.Line)*Production.TicksPerSecond &&
                    order.Cost==rival.UnitCost(Role.Line) && order.Staff==Profile.Roster[(int)Role.Line].Personnel,
                    "production terms "+difficulty);
                for (int remaining=order.Left-1;remaining>=0;remaining--)
                {
                    game.Tick();
                    Require(order.Left==remaining,"production rate "+difficulty);
                }
                Require(!rival.Queue.Contains(order),"production completion "+difficulty);
            }
        }

        static string Modes(Vale vale)
        {
            var yard=new Site { Type=Works.ForwardBase };
            var post=new Site { Type=Works.Outpost };
            for (int s=0;s<Site.CaptureSeconds;s++)
            {
                yard.Capture=Skirmish.AdvanceClaim(yard,7,4);
                post.Capture=Skirmish.AdvanceClaim(post,8,1);
            }
            Require(yard.Capture==0 && post.Capture==0,"A small majority took the base or bypassed an outpost defender");
            for (int s=0;s<3*Site.CaptureSeconds;s++)
            {
                Require(yard.Capture<1,"A contested yard fell too early");
                yard.Capture=Skirmish.AdvanceClaim(yard,8,4);
            }
            Require(yard.Capture==1,"Two-to-one control never took the yard");
            yard.Lost=true;
            for (int s=0;s<3*Site.CaptureSeconds;s++)
            {
                Require(yard.Capture>0,"A contested yard was retaken too early");
                yard.Capture=Skirmish.AdvanceClaim(yard,4,8);
            }
            Require(yard.Capture==0,"The original owner could not retake the yard under the same conditions");
            var game=new Skirmish(vale,new MatchRules(BattleMode.Holdout,1,200,versus:true));
            Require(game.Company.Supplies==200 && game.Rival.Supplies==200,"opening supplies");
            var rush=new MatchRules(BattleMode.Breakthrough,1,versus:true);
            var attack=new Skirmish(vale,rush);
            var defense=attack.Sections(-1);
            var escort=defense.Single(u=>u.Role==Role.AntiArmor);
            Require(Vector2.Distance(escort.Position,defense[0].Position)<Town.SearchRadius &&
                Vector2.Distance(defense[1].Position,attack.Rival.Yard)<Town.SearchRadius,
                "Breakthrough needs an AT team with the gate patrol and a reserve at the yard");
            for (int i=0;i<rush.Deadline;i++)
            {
                Require((i>=800 || game.Winner==0) && attack.Winner==0,"premature deadline");
                game.Tick();
                attack.Tick();
            }
            Require(game.Winner==-1 && game.Result==Ending.AlderLost && game.Ticks==800,"idle evacuation");
            Require(attack.Winner==-1 && attack.Result==Ending.Expired,"breakthrough deadline");
            attack.Tick();
            Require(attack.Ticks==rush.Deadline,"clock advanced after result");

            // One exit has to be held the way a town street is taken. A truck there holds nothing.
            var crossing=new MatchRules(BattleMode.Breakthrough,2,versus:true);
            foreach (var ground in new[]{ Vale.Load(District.Foundry), Vale.Load(District.RedSalt) })
            {
                Skirmish Cross(Role role,bool defended,bool route)
                {
                    var pass=new Skirmish(ground,crossing);
                    foreach (var team in pass.Sections(-1)) team.Safe=true;
                    var exit=pass.EastGate.BlockCenter(1);
                    pass.StageCheck(1,role,exit).HoldFire=true;
                    if (defended) pass.StageCheck(-1,Role.Line,exit+Vector2.right*6).HoldFire=true;
                    if (route) pass.StageCheck(1,Role.Line,pass.Towns[0].BlockCenter(0)).HoldFire=true;
                    while (pass.Ticks<crossing.Deadline-Town.Seconds*20 && pass.Winner==0) pass.Tick();
                    return pass;
                }
                var open=Cross(Role.Line,false,true);
                string at=open.EastGate.Name+": ";
                Require(open.Result==Ending.ThornTaken && open.Ticks>=Town.Seconds*20,$"{at}a squad held an exit: {open.Result} at {open.Seconds:F1}s");
                var told=System.Linq.Enumerable.Last(open.Changes);
                Require((told.What,told.Index,told.Owner,told.Tick)==(Skirmish.Stake.Exit,1,1,open.Ticks),
                    $"{at}The debrief does not know which exit won it: {told.What} {told.Index} {told.Owner} at {told.Tick}");
                var report=new BattleReport(open);
                Require(report.Armies.Single(a=>a.Side==1).Score==1 && report.Turn>=0 && report.Handovers[report.Turn] is var won &&
                    won.What==Skirmish.Stake.Exit && won.Index==told.Index && won.At==told.At && won.Tick==open.Ticks,
                    at+"The report missed the occupied exit or points to the wrong street");
                var parked=Cross(Role.Hauler,false,true);
                Require(parked.Winner==0 && !parked.EastGate.ExitHeld(1),$"{at}a truck held an exit: {parked.Result}");
                var shut=Cross(Role.Line,true,true);
                Require(shut.Winner==0 && shut.RouteOpen && shut.EastGate.Block(1).Contested && !shut.EastGate.ExitHeld(1),
                    $"{at}defenders in the exit did not stop the crossing: {shut.Result}");
                while (shut.Ticks<crossing.Deadline && shut.Winner==0) shut.Tick();
                report=new BattleReport(shut);
                Require(shut.Winner==-1 && shut.Result==Ending.Expired && report.Armies.Single(a=>a.Side==1).Score==0 && report.Turn<0,
                    $"{at}defenders in the exit until the end did not win: {shut.Result}");
                var cut=Cross(Role.Line,false,false);
                Require(cut.EastGate.ExitHeld(1) && cut.Winner==0,at+"the gate bypassed the route");
                cut.StageCheck(1,Role.Line,cut.Towns[0].BlockCenter(0));
                while (cut.Ticks<crossing.Deadline && cut.Winner==0) cut.Tick();
                Require(cut.Ticks==crossing.Deadline && cut.RouteOpen && cut.Result==Ending.ThornTaken,
                    $"{at}last-second crossing {cut.Ticks}, {cut.Result}");
                told=System.Linq.Enumerable.Last(cut.Changes);
                Require((told.What,told.Index,told.Owner,told.Tick)==(Skirmish.Stake.Town,0,1,cut.Ticks),
                    $"{at}The debrief does not know that the route decided it: {told.What} {told.Index} {told.Owner} at {told.Tick}");
                report=new BattleReport(cut);
                Require(report.Turn>=0 && report.Handovers[report.Turn] is var opened && (opened.What,opened.Index)==(told.What,told.Index) &&
                    report.Town==crossing.FirstTown+told.Index,at+"The report doesn't lead to the route that decided it");
            }

            // The short battle must be winnable using the opening platoon and
            // the same street destinations as a right-click on each objective.
            var push=new Skirmish(vale,new MatchRules(BattleMode.Breakthrough,5,versus:true));
            foreach (var team in push.Sections(-1)) team.Safe=true;
            int assigned=0;
            foreach (var unit in push.Groups)
            {
                if (!unit.Stats.Human) continue;
                var town=unit.Id==0 ? push.Towns[1] : push.EastGate;
                int block=town.Approach(unit,assigned);
                if (push.IsGate(town)) assigned|=1<<block;
                Require(push.Move(unit,town.BlockCenter(block),run:true),"Opening route refused at "+town.Name);
            }
            while (push.Winner==0 && push.Ticks<push.Rules.Deadline) push.Tick();
            Require(push.Result==Ending.ThornTaken && push.RouteOpen,
                $"Short crossing at {push.Seconds:F1}s, route {push.RouteOpen}, exit held {push.EastGate.ExitHeld(1)}, "+
                string.Join(" / ",System.Linq.Enumerable.Select(push.Sections(1),s=>$"{s.Id} "+string.Join(", ",
                    System.Array.ConvertAll(s.People,p=>$"{p.Position} b{push.EastGate.BlockAt(p.Position)} {p.Duty} {p.Health}")))));

            var campaign=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true));
            var us=campaign.Company;
            var main=us.Sites[0];
            foreach (var team in campaign.Sections(1)) team.Safe=true;
            us.Personnel=12;
            us.Supplies=us.UnitCost(Role.Line);
            Require(campaign.OrderUnit(us,Role.Line)==null,"raid recruitment setup");
            var recruit=us.Queue[0];
            var entry=campaign.YardApproach(campaign.ResidentDesk.Units[0],main);
            campaign.StageCheck(-1,Role.Hauler,entry);
            campaign.AdvanceSeconds(1);
            Require(main.Capture==0 && !recruit.UnderAttack,"an unarmed truck interrupted recruitment");
            var raiders=campaign.StageCheck(-1,Role.Line,entry);
            campaign.AdvanceSeconds(1);
            Require(main.Capture>0 && recruit.UnderAttack,"infantry did not interrupt recruitment at the yard");
            int held=recruit.Left;
            raiders.Safe=true;
            campaign.AdvanceSeconds(1);
            Require(main.Capture==0 && !recruit.UnderAttack && recruit.Left==held,"medics sustained a raid after infantry left");
            campaign.Tick();
            Require(recruit.Left==held-1,"clearing the yard did not resume the paid order");

            main.Lost=true;
            Require(!us.InCommand(20),"no reserve kept headquarters alive");
            us.Sites.Add(new Site { Type=Works.ForwardBase });
            int until=20+20*Force.RallySeconds;
            Require(us.InCommand(until-20) && !us.InCommand(until),"forward base did not buy exactly 90 seconds");
            main.Lost=false;
            Require(us.InCommand(until+20) && us.OverrunAt<0,"retaken headquarters kept its deadline");
            main.Lost=true;
            Require(us.InCommand(until+40),"a second siege inherited the old deadline");
            us.Sites[1].Lost=true;
            Require(!us.InCommand(until+60),"last forward base fell but grace remained");
            LostArmy(vale,reserve:false);
            LostArmy(vale,reserve:true);
            return $"lost and retaken headquarters, missed pickups, last-second crossing and short march in {push.Seconds:F1}s";
        }

        // One army of three loses its headquarters for good. Nothing of it stays behind, the others
        // hear of it and fight on until one is left.
        static void LostArmy(Vale vale,bool reserve)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,teamCount:3,aiMask:0,supplies:900));
            var beaten=game.Company;
            beaten.Personnel=24;
            var squad=game.Desk(1).Units.Find(g=>g.Stats.CanCapture);
            Structure house=null;
            foreach (var b in game.Map.Structures)
                if (b.CanAdapt && (house==null || (b.Center-beaten.Yard).sqrMagnitude<(house.Center-beaten.Yard).sqrMagnitude)) house=b;
            var plot=game.FindSite(beaten,Works.Bunker,beaten.Yard,0,8) ?? default;
            string refused=game.Commission(Works.Bunker,plot,plot) ?? game.OrderUnit(beaten,Role.Line);
            Require(refused==null && game.Garrison(squad,house),$"beaten army setup at {plot}: {refused}");
            if (reserve) beaten.Sites.Add(new Site { Type=Works.ForwardBase, Side=1, Name="Reserve", Position=beaten.Yard+Vector2.right*60 });
            var truck=game.StageCheck(1,Role.Hauler,beaten.Yard+Vector2.up*40);
            var riders=game.StageCheck(1,Role.Line,truck.Position);
            riders.Riding=truck;
            foreach (var p in riders.People) p.SeatPassenger(truck,p.Slot,game.Ticks);
            bool Holds() => System.Array.Exists(house.Holders,p=>p!=null && p.Team.Side==1);
            bool Known(int side)
            {
                foreach (var post in game.Desk(side).KnownBases.Values) if (post.at==beaten.Yard) return true;
                return false;
            }
            game.AdvanceSeconds(10);
            Require(Holds() && beaten.Works.Count>0 && beaten.Queue.Count>0 && Known(-1) && Known(2),"nothing was left to end");
            var marker=new Sighting(game.Teams(1)[0].Leader.Key,game.Ticks,"Check",beaten.Yard,Vector2.left,Role.Line);
            bool Marked(int side)
            {
                game.Desk(side).Receive(marker,game.Ticks);
                return game.Desk(side).Contacts.ContainsKey(marker.Key);
            }
            Require(Marked(-1) && Marked(2),"no marker of the army to beat");
            beaten.Sites[0].Lost=true;
            beaten.Sites[0].Capture=1;
            if (reserve)
            {
                // Its own squads stand at the gate. Keep the yard in enemy hands until the time is up.
                for (int i=0;i<Force.RallySeconds;++i) { game.AdvanceSeconds(1); beaten.Sites[0].Capture=1; }
                Require(!beaten.Beaten && Known(-1),"a forward base did not keep the army in the battle");
            }
            game.AdvanceSeconds(1);
            Require(beaten.Beaten && game.Winner==0,"an army without a headquarters fought on or ended the match");
            Require(beaten.Bases==0 && beaten.Count==0 && beaten.Works.Count==0 && beaten.Queue.Count==0 && !Holds(),"a beaten army left something behind");
            foreach (var team in game.Sections(1)) Require(team.Safe && !team.Wiped && team.Riding==null,team.Call+" did not go home");
            foreach (int side in new[]{-1,2})
                Require(!Known(side) && !Marked(side) && game.Desk(side).Log.Exists(d=>d.Urgent && d.Text.Contains(game.Rules.ArmyName(beaten.Side))),"the others did not hear of it");
            var agreed=game.StateHash();
            beaten.Beaten=false;
            Require(game.StateHash()!=agreed,"two hosts could disagree about a beaten army");
            beaten.Beaten=true;
            var rally=new BattleOrder(Request.Rally) { Side=2, Point=game.Teams(2)[0].Position };
            Require(rally.Apply(game).Ok,"an army still in the battle could not give an order");
            rally.Side=1;
            Require(!rally.Apply(game).Ok && beaten.Rally==null,"a beaten army gave an order");
            float supplies=beaten.Supplies;
            int personnel=beaten.Personnel;
            game.AdvanceSeconds(120);
            Require(game.Winner==0 && beaten.Bases==0 && beaten.Count==0 && beaten.Supplies==supplies && beaten.Personnel==personnel,
                "a beaten army was supplied or came back");
            game.Rival.Sites[0].Lost=true;
            game.Rival.Sites[0].Capture=1;
            game.AdvanceSeconds(1);
            Require(game.Winner==2,"the last army in command did not win");
        }

        // The camera moves only when steered, zooms a fixed step per notch about
        // the cursor, keeps a dragged point under the cursor, never jolts over the
        // terrain and never sticks at the edge of the district.
        static string Camera(Vale vale)
        {
            var map=new Battlefield(vale);
            var fog=(RenderSettings.fog,RenderSettings.fogMode,RenderSettings.fogColor,
                RenderSettings.fogStartDistance,RenderSettings.fogEndDistance);
            var lens=new GameObject("Check lens").AddComponent<UnityEngine.Camera>();
            FieldCamera rig=null;
            try
            {
                lens.aspect=1.6f;
                rig=new FieldCamera(lens,map);
                const float dt=1/60f;
                var center=new Vector2(lens.pixelWidth,lens.pixelHeight)*.5f;
                void Run(int frames,CameraInput input) { for (int i=0;i<frames;i++) rig.Steer(dt,input); }

                Run(120,new CameraInput{Pointer=center});
                var still=(rig.Focus,rig.Span,rig.Bearing,lens.transform.position);
                Run(600,new CameraInput{Pointer=center});
                Require(still==(rig.Focus,rig.Span,rig.Bearing,lens.transform.position),"camera moved with no input");

                float before=rig.Span;
                rig.Steer(dt,new CameraInput{Pointer=center,Wheel=1});
                Run(90,new CameraInput{Pointer=center});
                Require(Mathf.Abs(rig.Span/before-Mathf.Exp(-.18f))<.01f,$"one notch zoomed {rig.Span/before:F3}");
                float settled=rig.Span;
                Run(300,new CameraInput{Pointer=center});
                Require(rig.Span==settled,"zoom kept going after the wheel stopped");

                // The ground itself, at its own height: a point of another height on the same ray moves on its own under a lens with depth.
                Vector3 Hold(Vector2 screen) => rig.PointerPoint(screen,out _);
                var screen=new Vector2(lens.pixelWidth,lens.pixelHeight);
                var corner=Vector2.Scale(screen,new Vector2(.82f,.78f));
                var held=Hold(corner);
                for (int i=0;i<4;i++) rig.Steer(dt,new CameraInput{Pointer=corner,Wheel=-1});
                Run(240,new CameraInput{Pointer=corner});
                float slip=((Vector2)lens.WorldToScreenPoint(held)-corner).magnitude;
                Require(slip<6,$"zoom slid the ground under the cursor by {slip:F1} px");

                var grab=Vector2.Scale(screen,new Vector2(.35f,.45f));
                var pull=Vector2.Scale(screen,new Vector2(.19f,.13f));
                var gripped=Hold(grab);
                rig.Steer(dt,new CameraInput{Pointer=grab,Grab=true});
                for (int i=1;i<=30;i++) rig.Steer(dt,new CameraInput{Pointer=grab+pull*(i/30f),Grab=true});
                float drag=((Vector2)lens.WorldToScreenPoint(gripped)-(grab+pull)).magnitude;
                Require(drag<3,$"dragged ground slipped {drag:F1} px from the cursor");
                Require(rig.Steered,"drag not reported as steering");
                Run(240,new CameraInput{Pointer=grab+pull});
                float after=((Vector2)lens.WorldToScreenPoint(gripped)-(grab+pull)).magnitude;
                Require(after<3,$"view drifted {after:F1} px after the drag ended");

                // A steady pan across the market should not follow changes in elevation.
                rig.Center(vale.Size.Center-Vector2.right*60);
                var east=new Vector2(rig.Right.x,rig.North.x);
                Vector3 Picture() => lens.transform.position-lens.transform.forward*Vector3.Dot(lens.transform.position,lens.transform.forward);
                var last=Picture();
                float slowest=float.MaxValue, fastest=0;
                for (int i=0;i<150;i++)
                {
                    rig.Steer(dt,new CameraInput{Pointer=center,Pan=east});
                    var now=Picture();
                    float step=(now-last).magnitude;
                    last=now;
                    if (i<40) continue;
                    slowest=Mathf.Min(slowest,step);
                    fastest=Mathf.Max(fastest,step);
                }
                float lift=fastest/slowest-1;
                Require(lift<.05f,$"picture jolted {lift:P0} crossing Salt Market");

                Run(900,new CameraInput{Pointer=center,Pan=east,Fast=true});
                var edge=rig.Focus;
                Run(20,new CameraInput{Pointer=center,Pan=-east});
                Require((rig.Focus-edge).magnitude>2,"stuck at the district edge");

                // A slow trackpad scroll on a 120 Hz display zooms: it isn't noise.
                rig.Center(new Vector2(FieldSize.Standard.Width,FieldSize.Standard.Height)*.5f);
                float wide=rig.Span;
                for (int i=0;i<60;i++) rig.Steer(1/120f,new CameraInput{Pointer=center,Wheel=.03f});
                Require(Mathf.Abs(rig.Span/wide-Mathf.Exp(-.18f*1.8f))<.01f,$"slow trackpad scroll zoomed {rig.Span/wide:F3}");
                // A window with no picture (minimised, mid full-screen) holds and
                // moves nothing, and the first frame with a picture steers again.
                var kept=(rig.Focus,rig.Span);
                lens.rect=new Rect(0,0,0,0);
                rig.Steer(dt,new CameraInput{Pointer=center,Grab=true,Wheel=1});
                rig.Steer(dt,new CameraInput{Pointer=center*1.2f,Grab=true});
                Require(kept==(rig.Focus,rig.Span) && !rig.Grabbing,"a window without a picture moved the view");
                lens.rect=new Rect(0,0,1,1);
                rig.Steer(dt,new CameraInput{Pointer=center,Wheel=1});
                Require(rig.Span<kept.Span,"zoom did not resume once the picture came back");
                // A cursor reported as not-a-number zooms about the middle.
                rig.Steer(dt,new CameraInput{Pointer=new Vector2(float.NaN,float.NaN),Wheel=-1});
                Require(float.IsFinite(rig.Focus.x) && float.IsFinite(rig.Focus.y) && float.IsFinite(rig.Span),"a broken cursor broke the view");
                // The watchdog stays quiet through a command's glide and an idle view.
                rig.Frame(new Vector2(60,60));
                for (int i=0;i<300;i++) { rig.Steer(dt,new CameraInput{Pointer=center}); rig.Watch(dt,true,false); }
                Require(rig.Alarm==null,"watchdog alarm: "+rig.Alarm);
                return $"camera steady, {1-Mathf.Exp(-.18f):P0} zoom per notch, cursor held to {slip:F1} px, pan even to {lift:P0}";
            }
            finally
            {
                rig?.Detach();
                (RenderSettings.fog,RenderSettings.fogMode,RenderSettings.fogColor,
                    RenderSettings.fogStartDistance,RenderSettings.fogEndDistance)=fog;
                UnityEngine.Object.DestroyImmediate(lens.gameObject);
            }
        }

        static string Art() => CheckArt();

        static void MortarPaint(Material works)
        {
            foreach (var suffix in new[]{"_Rival","_Free","_China"})
            {
                var name=works.name+suffix;
                Require(!Resources.Load<Texture2D>("Field/Models/"+name) && !Resources.Load<Material>("Field/Materials/"+name),
                    name+" duplicates the shared works atlas in the player");
            }
            // Each national kit must still be distinct both on the ground and
            // on the two carriers. One bit per cell of the 8 x 8 works atlas.
            foreach (var piece in new[]{"Tube","Barrel","Plate"})
            {
                var finishes=new HashSet<ulong>();
                foreach (Faction army in Enum.GetValues(typeof(Faction)))
                {
                    string name=Emplacement.Model(army)+piece;
                    var model=Resources.Load<GameObject>("Field/Models/"+name);
                    Require(model && model.GetComponentInChildren<MeshRenderer>()?.sharedMaterial==works,
                        name+" missing its shared works paint");
                    var mesh=model.GetComponentInChildren<MeshFilter>().sharedMesh;
                    using var data=MeshUtility.AcquireReadOnlyMeshData(mesh);
                    using var uv=new Unity.Collections.NativeArray<Vector2>(mesh.vertexCount,Unity.Collections.Allocator.Temp);
                    data[0].GetUVs(0,uv);
                    ulong tiles=0;
                    foreach (var p in uv) tiles|=1UL<<((int)(8*p.x)+8*(int)(8*(1-p.y)));
                    Require(finishes.Add(tiles),name+" lost its distinct finish");
                }
            }
        }

        // A gun team's man is the squad gunner with another weapon in his hands. He borrows the shared
        // rig at run time, so both of his meshes need its joints in the same order.
        static void HeavyGunner(Faction faction)
        {
            var guard=Profile.Roster[(int)Role.Guard];
            string name=guard.SkinFor(faction,true);
            var squad=Resources.Load<GameObject>("Field/Models/"+guard.SkinFor(faction));
            var heavy=Resources.Load<GameObject>("Field/Models/"+name);
            Require(squad && heavy && Resources.Load<GameObject>("Field/Models/"+name+"Magazine"),"missing gun team figure "+name);
            Require(Resources.LoadAll<AnimationClip>("Field/Models/"+name).Length==0,name+" imported duplicate clips");
            var skins=heavy.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (var skin in squad.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var other=Array.Find(skins,s=>s.name.EndsWith("_LOD1")==skin.name.EndsWith("_LOD1"));
                Require(other && other.sharedMaterial==skin.sharedMaterial,$"{name} missing {skin.name} or its uniform paint");
                Mesh mesh=other.sharedMesh, known=skin.sharedMesh;
                Require(mesh.vertexCount!=known.vertexCount,name+" still holds the squad gun");
                Require(other.bones.Select(b=>b.name).SequenceEqual(skin.bones.Select(b=>b.name)) &&
                    mesh.bindposes.SequenceEqual(known.bindposes),name+" cannot wear the shared rig");
                foreach (var (kind,count) in new[]{("Face",12),("Dress",6),("Pack",6),("Load",4),("Special",6)})
                    for (int i=1;i<count;i++)
                        Require(FieldView.Individual.Shape(mesh,kind+i)>=0,$"{name} missing {kind}{i}");
            }
        }

        // A vehicle's crewman has clothes and a sheet of his own on the riflemen's skeleton.
        static void Crewman(Faction faction)
        {
            string name=FieldView.CrewSkin(faction);
            var model=Resources.Load<GameObject>("Field/Models/"+name);
            Require(model,"missing crewman: "+name);
            var paint=Resources.Load<Material>("Field/Materials/FinishCrew"+faction switch
            {
                Faction.Frontier=>"_Rival", Faction.FreeTowns=>"_Free", Faction.China=>"_China", _=>""
            });
            var shared=Resources.Load<GameObject>("Field/Models/"+FieldView.SoldierRig).GetComponentsInChildren<SkinnedMeshRenderer>();
            var skins=model.GetComponentsInChildren<SkinnedMeshRenderer>();
            Require(skins.Length==2 && Array.TrueForAll(skins,s=>s.sharedMaterials.Length==1 && s.sharedMaterial==paint),
                name+" lost its paint");
            foreach (var skin in skins)
            {
                var source=Array.Find(shared,s=>s.name.EndsWith("_LOD1")==skin.name.EndsWith("_LOD1"));
                Require(source && source.bones.Select(b=>b.name).SequenceEqual(skin.bones.Select(b=>b.name)) &&
                    source.sharedMesh.bindposes.SequenceEqual(skin.sharedMesh.bindposes),skin.name+" cannot wear the shared rig");
                Require(FieldView.Individual.Shape(skin.sharedMesh,"Face1")>=0,skin.name+" has only one face");
            }
        }

        public static string CheckArt()
        {
            MarkLayers();
            static void HudSource(string name) =>
                Require(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Editor/"+name+".png"),"missing HUD source: "+name);

            var portraits=new HashSet<int>(Profile.SharedOrders.Select(FieldHud.Picture));
            var pickup=Profile.Roster[(int)Role.Warden];
            HudSource("Portraits/"+pickup.Model);
            Require(portraits.Add(FieldHud.Picture(pickup)),"Technical shares a portrait");
            foreach (Faction owner in Enum.GetValues(typeof(Faction)))
            {
                var rig=VehicleLibrary.For(pickup,owner);
                Require(rig.Model=="FreeWarden" && rig.Build==rig.Model && pickup.ModelFor(owner)==rig.Model &&
                    Resources.Load<GameObject>("Field/Models/"+rig.Model) && pickup.OrderName(owner)=="Technical",
                    "The captured technical lost its equipment for "+owner);
            }
            foreach (var hunter in Profile.Roster.Where(p=>Profile.TankHunter(p.Family)))
            {
                HudSource("Portraits/"+hunter.Model);
                Require(portraits.Add(FieldHud.Picture(hunter)),hunter.Name+" shares another unit's portrait");
            }
            foreach (var battery in Profile.Batteries)
            {
                HudSource("Portraits/"+battery.BuildFor(Profile.BatteryFaction(battery.Family)));
                if (battery.Family is Role.Badger or Role.Sokol)
                    HudSource("Portraits/"+battery.BuildFor(Faction.China));
                Require(portraits.Add(FieldHud.Picture(battery)),battery.Name+" shares another unit's portrait");
            }
            // At map zoom the symbol can be the only way to tell two sites apart.
            var symbols=new Dictionary<string,string>();
            foreach (var plan in Blueprint.Catalog)
            {
                if (!plan.Placeable) continue;
                string icon=plan.Icon;
                Require(!symbols.TryGetValue(icon,out var other),$"{plan.Name} and {other} share the same map symbol");
                symbols.Add(icon,plan.Name);
            }
            foreach (var name in new[]{"FinishInfantry","FinishInfantry_Rival","FinishInfantry_Free","FinishInfantry_China",
                "FinishCrew","FinishCrew_Rival","FinishCrew_Free","FinishCrew_China",
                "FinishTeam","FinishTeam_Rival","FinishTeam_Free","FinishTeam_China","Village","Bazaar","VehicleWorks"})
            {
                var paint=Resources.Load<Material>("Field/Materials/"+name);
                var colour=Resources.Load<Texture2D>("Field/Models/"+name);
                var normal=Resources.Load<Texture2D>("Field/Models/"+name+"_Normal");
                Require(paint && colour && normal && paint.mainTexture==colour &&
                    paint.GetTexture("_BumpMap")==normal && paint.IsKeywordEnabled("_NORMALMAP"),
                    "missing or stale paint: "+name);
                var mask=Resources.Load<Texture2D>("Field/Models/"+name+"_Mask");
                Require(mask && !mask.isDataSRGB && mask.width==colour.width && mask.height==colour.height &&
                    paint.IsKeywordEnabled(FieldArt.FinishKeyword(name)) && paint.GetTexture("_FinishMap")==mask &&
                    (name!="Bazaar" || colour.width==4096 && colour.height==2048) &&
                    normal.width==colour.width && normal.height==colour.height,
                    "missing or stretched colour, relief or surface finish: "+name);
                if (name.StartsWith("Finish", StringComparison.Ordinal))
                    Require(mask.format==TextureFormat.DXT1, "unpacked soldier finish: "+name);
            }
            foreach (var (name,width,height,layers,format) in new[]{
                ("WallColour",1024,1024,8,TextureFormat.DXT1), ("WallNormal",512,512,8,TextureFormat.BC7),
                ("WallFinish",512,512,8,TextureFormat.BC5), ("WallWear",1024,256,3,TextureFormat.BC4),
                ("CityColour",1024,1024,16,TextureFormat.DXT1), ("CityRelief",512,512,16,TextureFormat.BC7)})
            {
                var map=Resources.Load<Texture2DArray>("Field/"+name);
                Require(map && map.width==width && map.height==height && map.depth==layers &&
                    map.isDataSRGB==(name=="WallColour") && !map.isReadable && map.mipmapCount==1+Mathf.RoundToInt(Mathf.Log(width,2)) &&
                    map.filterMode==FilterMode.Trilinear && map.anisoLevel==8 && map.wrapModeU==TextureWrapMode.Repeat &&
                    map.wrapModeV==(name=="WallWear" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat) &&
                    (EditorUserBuildSettings.activeBuildTarget==BuildTarget.WebGL || map.format==format),
                    "wrong wall layers, colour space, filtering or compression: "+name);
            }
            // Another dye of the Rebels' clothes is only another colour over the same relief.
            var cloth=Resources.Load<Material>("Field/Materials/FinishInfantry_Free");
            var dyes=FieldView.LoadUniform("FreeLine").dyes;
            Require(dyes.Length==3 && dyes[0]==cloth,"missing a dye of the Rebels' clothes");
            foreach (var dye in dyes.Skip(1))
                Require(dye.mainTexture==Resources.Load<Texture2D>("Field/Models/"+dye.name) && dye.mainTexture!=cloth.mainTexture &&
                    dye.mainTexture.width==cloth.mainTexture.width && dye.shader==cloth.shader &&
                    dye.shaderKeywords.OrderBy(k=>k).SequenceEqual(cloth.shaderKeywords.OrderBy(k=>k)) &&
                    dye.GetTexture("_BumpMap")==cloth.GetTexture("_BumpMap") && dye.GetTexture("_FinishMap")==cloth.GetTexture("_FinishMap"),
                    dye.name+" is not the army's sheet in another dye");
            foreach (var unit in Profile.SharedOrders.Where(u=>!Profile.Retired(u.Family)))
            foreach (var faction in new[]{Faction.Frontier,Faction.FreeTowns,Faction.China})
            {
                var role=unit.Family;
                bool free=faction==Faction.FreeTowns;
                if (faction==Faction.China && !unit.SwapsUniform(faction)) continue;
                if (free && !unit.Human && !Profile.HasDistrictModel(role))
                {
                    Require(unit.ModelFor(Faction.FreeTowns)==unit.Model && !unit.SwapsUniform(Faction.FreeTowns),
                        "Free Towns requested missing art for "+role);
                    Require(VehicleLibrary.For(unit,Faction.FreeTowns).Model==unit.Model,"wrong rebel chassis for "+role);
                    continue;
                }
                var variant=unit.SkinFor(faction);
                var model=Resources.Load<GameObject>("Field/Models/"+unit.Model);
                var rival=Resources.Load<GameObject>("Field/Models/"+variant);
                Require(model,"missing art: "+unit.Model);
                Require(rival && rival!=model,"missing opposing art: "+variant);
                // Every army shows its own soldiers on their cards.
                string portrait=unit.Human || free && Profile.HasDistrictModel(role) ? variant : unit.Model;
                HudSource("Portraits/"+unit.Model);
                HudSource("Portraits/"+portrait);
                if (!unit.Human)
                {
                    void Pivot(string part)
                    {
                        Require(model.transform.Find(unit.Model+"_"+part),unit.Model+" missing "+part);
                        Require(rival.transform.Find(variant+"_"+part),variant+" missing "+part);
                    }
                    var hull=model.transform.Find(unit.Model).GetComponent<MeshFilter>().sharedMesh;
                    var other=rival.transform.Find(variant).GetComponent<MeshFilter>().sharedMesh;
                    // Trucks, ambulances and diggers use service calls. Every other vehicle has its own call,
                    // and each country fields its own real machine.
                    var own=VehicleLibrary.Reference(unit.BuildFor(Faction.Union));
                    var theirs=VehicleLibrary.Reference(unit.BuildFor(faction));
                    Require(other.vertexCount!=hull.vertexCount && own.Analogue!=theirs.Analogue &&
                        (role is Role.Hauler or Role.Ambulance || unit.CardName(faction)!=unit.CardName(Faction.Union)),
                        unit.Model+" has no distinct opposing body or name");
                    Pivot("Debris");
                    Pivot("Breach");
                    if (Profile.Roster[(int)role].DirectArmor) { Pivot("Turret"); Pivot("Turret_Detail"); Pivot("Cradle"); Pivot("Emitter"); }
                    if (role is Role.Tank or Role.IFV)
                    {
                        Pivot("Roll0_Detail"); Pivot("BeltL_Detail"); Pivot("BeltR_Detail");
                    }
                    else if (unit.Travel==Travel.Wheel) Pivot("Wheel00");
                    if (role==Role.AFV)
                    {
                        Pivot("Wheel01"); Pivot("Wheel10"); Pivot("Wheel11");
                        Pivot("CabDoorL"); Pivot("CabDoorR"); Pivot("Gate");
                        Require(rival.transform.Find(variant+"_DoorL") && rival.transform.Find(variant+"_SideDoorL") &&
                            rival.transform.Find(variant+"_SideDoorR"),variant+" missing troop doors");
                    }
                    if (role==Role.IFV)
                    {
                        Require(model.transform.Find(unit.Model+"_Gate"),"Bradley missing ramp");
                        Require(rival.transform.Find(variant+"_DoorL") && rival.transform.Find(variant+"_DoorR"),
                            variant+" missing rear doors");
                    }
                    if (role==Role.Mole)
                    {
                        Pivot("Cab"); Pivot("Boom"); Pivot("Stick"); Pivot("Bucket");
                        foreach (string joint in new[]{"Lift","Reach","Curl"})
                        {
                            Pivot(joint+"Ram_Detail");
                            Pivot(joint+"Rod_Detail");
                        }
                    }
                    // The Hiace loads through a sliding door and a liftgate.
                    if (role==Role.Ambulance && free)
                        Require(rival.transform.Find(variant+"_Slider") && rival.transform.Find(variant+"_Gate"),variant+" missing its doors");
                    else if (role==Role.Ambulance) { Pivot("DoorL"); Pivot("DoorR"); Pivot("Step_Detail"); }
                    if (role==Role.Hauler) { Pivot("Gate"); Pivot("Freight"); Pivot("Canopy"); Pivot("Bow_Detail"); }
                    continue;
                }
                HudSource("Portraits/Bust"+unit.Model);
                HudSource("Portraits/Bust"+portrait);
                var skins=model.GetComponentsInChildren<SkinnedMeshRenderer>();
                var uniforms=FieldView.LoadUniform(variant);
                var opposing=rival.GetComponentsInChildren<SkinnedMeshRenderer>();
                Require(Resources.LoadAll<AnimationClip>("Field/Models/"+variant).Length==0,
                    variant+" imported duplicate clips");
                // A soldier wears the sheet of his own army, near and far.
                foreach (var (set,army) in new[]{(skins,""),(opposing,free ? "_Free" : faction==Faction.China ? "_China" : "_Rival")})
                {
                    var paint=Resources.Load<Material>("Field/Materials/FinishInfantry"+army);
                    Require(Array.TrueForAll(set,s=>s.sharedMaterials.Length==1 && s.sharedMaterial==paint),
                        set[0].name+" lost its uniform paint");
                }
                Require(Array.Exists(skins,s=>s.name.EndsWith("_LOD1") && s.bones.Length>=13) &&
                    Array.Exists(skins,s=>!s.name.EndsWith("_LOD1") && s.bones.Length>=13),role+" near/far skins");
                foreach (var skin in skins)
                {
                    var mesh=skin.name.EndsWith("_LOD1") ? uniforms.far : uniforms.near;
                    var alternate=Array.Find(opposing,s=>s.sharedMesh==mesh);
                    Require(mesh && alternate,$"{variant} missing {skin.name} among {opposing.Length} imported skins");
                    Require(mesh.vertexCount!=skin.sharedMesh.vertexCount,skin.name+" reused the same uniform");
                    // The imported order matters when sharing a rig. A skin
                    // with the right joint names in the wrong slots tears.
                    var bones=skin.bones;
                    var otherBones=alternate.bones;
                    var bind=skin.sharedMesh.bindposes;
                    var otherBind=mesh.bindposes;
                    Require(otherBones.Length==bones.Length && otherBind.Length==bind.Length,skin.name+" skeleton mismatch");
                    for (int i=0;i<bones.Length;i++)
                        Require(bones[i].name==otherBones[i].name && bind[i]==otherBind[i],
                            skin.name+" different alternate binding at "+bones[i].name);
                    foreach (string side in new[]{"L","R"})
                        foreach (string joint in new[]{"Pad","Thumb","Index","IndexTip","Fingers","FingerTips"})
                            Require(Array.Exists(skin.bones,b=>b && b.name==joint+side),skin.name+" missing "+joint+side);
                    foreach (var (kind,count) in new[]{("Face",12),("Dress",6),("Pack",6),("Load",4),("Special",6)})
                        for (int i=1;i<count;i++)
                            Require(FieldView.Individual.Shape(skin.sharedMesh,kind+i)>=0 && FieldView.Individual.Shape(mesh,kind+i)>=0,
                                skin.name+" missing "+kind+i);
                }
                var reference=Resources.Load<GameObject>("Field/Models/"+FieldView.SoldierRig);
                if (unit.Model!=FieldView.SoldierRig)
                {
                    Require(Resources.LoadAll<AnimationClip>("Field/Models/"+unit.Model).Length==0,
                        unit.Model+" imported duplicate reference poses");
                    var shared=reference.GetComponentsInChildren<SkinnedMeshRenderer>();
                    foreach (var skin in skins)
                    {
                        var source=Array.Find(shared,s=>s.name.EndsWith("_LOD1")==skin.name.EndsWith("_LOD1"));
                        Require(source && source.bones.Select(b=>b.name).SequenceEqual(skin.bones.Select(b=>b.name)) &&
                            source.sharedMesh.bindposes.SequenceEqual(skin.sharedMesh.bindposes),skin.name+" cannot wear the shared rig");
                    }
                    continue;
                }
                var animation=reference.GetComponentInChildren<Animation>();
                Require(animation && animation.GetClipCount()==3,role+" should import only reference poses");
                foreach (string clip in new[]{"Stand","Aim","Drag"})
                    Require(animation[clip]!=null && animation[clip].length<=.05f,role+" missing or untrimmed "+clip);
            }
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                HeavyGunner(faction);
                Crewman(faction);
            }
            var bus=Resources.Load<GameObject>("Field/Models/"+Profile.FieldBus.FreeModel);
            Require(bus,"missing Vicinity command bus");
            HudSource("Portraits/"+Profile.FieldBus.FreeModel);
            foreach (string part in new[]{"Wheel00","Wheel01","Wheel10","Wheel11","Mast","Debris","Breach"})
                Require(bus.transform.Find(Profile.FieldBus.FreeModel+"_"+part),"Vicinity bus missing "+part);
            foreach (var model in new[]{"FreeCommand","FreeBunkhouse","FreeClinic","FreeRelay","FreeDepot","Farm","Mill","Stores","Birch0","Command","WorksKit","Clinic","Hauler","Frame","Hangar","Barn","DistantPerson"})
                Require(Resources.Load<GameObject>("Field/Models/"+model),"missing "+model);
            var works=Resources.Load<Material>("Field/Materials/VehicleWorks");
            MortarPaint(works);
            var ambulance=Resources.Load<GameObject>("Field/Models/Ambulance");
            Require(ambulance && ambulance.GetComponentInChildren<MeshRenderer>()?.sharedMaterial,
                "Ambulance has no paint");
            // Each imported smoke anchor must sit in its own octagonal pipe rim.
            foreach (var (model,count) in new[]{("Command",1),("Clinic",1)})
            {
                var asset=Resources.Load<GameObject>("Field/Models/"+model);
                Require(asset,model+" missing flue model");
                var body=asset.transform;
                var shell=body.Find(model);
                var mesh=shell.GetComponent<MeshFilter>().sharedMesh;
                using var data=MeshUtility.AcquireReadOnlyMeshData(mesh);
                using var points=new Unity.Collections.NativeArray<Vector3>(mesh.vertexCount,Unity.Collections.Allocator.Temp);
                data[0].GetVertices(points);
                var rims=new HashSet<Vector3>();
                for (int i=0;i<count;i++)
                {
                    var flue=FieldView.Flue(body,i);
                    Require(flue,model+" missing flue "+i);
                    var mouth=shell.InverseTransformPoint(flue.position);
                    foreach (var p in points)
                        if (Mathf.Abs(p.y-mouth.y)<.001f && Mathf.Abs((p-mouth).magnitude-.081f)<.001f) rims.Add(p);
                    Require(rims.Count==8*(i+1),model+" smoke missed its stovepipe "+i);
                }
                Require(!FieldView.Flue(body,count),model+" surplus stove smoke");
            }
            var overview=Resources.Load<GameObject>("Field/Models/DistantPerson").GetComponentsInChildren<MeshFilter>();
            Require(overview.Length==2 && Array.Exists(overview,m=>m.name.EndsWith("_Pack")),
                "overview must be able to omit the rucksack");
            foreach(var shader in FieldWarmup.FieldShaders())
                Require(!ShaderUtil.ShaderHasError(shader),shader.name+" errors");
            var meadow=Resources.Load<Material>("Field/Meadow");
            Require(meadow,"missing ground material");
            foreach (string slot in meadow.GetTexturePropertyNames())
                Require(!meadow.GetTexture(slot),"every match would load the shared ground's "+slot);
            foreach (var id in Land.All.Select(land=>land.Id))
            {
                Require(Resources.Load<Texture2D>(Vale.SurveyPath(id)+"Ground"),$"missing ground: {id}");
                foreach (var (layer,format) in new[]{("Cover",TextureFormat.R8),("Canopy",TextureFormat.BC4)})
                {
                    var mask=Resources.Load<Texture2D>(Vale.SurveyPath(id)+layer);
                    Require(mask && mask.format==format && !mask.isDataSRGB && mask.mipmapCount>1,
                        $"{id} {layer} must be one linear channel ({format}) with mipmaps");
                }
                var streets=Resources.Load<Texture2D>(Vale.SurveyPath(id)+"Streets");
                Require(streets && streets.width==streets.height && !streets.isDataSRGB && streets.mipmapCount==1 &&
                    streets.format==TextureFormat.RGBA32 && streets.filterMode==FilterMode.Bilinear,
                    id+" street coordinates need uncompressed linear RGBA and bilinear filtering");
                if (id!=District.RedSalt)
                {
                    var traffic=Resources.Load<Texture2D>(Vale.SurveyPath(id)+"Traffic");
                    Require(traffic && traffic.format==TextureFormat.BC4 && !traffic.isDataSRGB && traffic.mipmapCount>1,
                        id+" traffic must be one linear channel (BC4) with mipmaps");
                    var size=Vale.Load(id).Size;
                    var importer=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(traffic));
                    importer.GetSourceTextureWidthAndHeight(out int width,out int height);
                    Require(width==Mathf.NextPowerOfTwo(2*size.Width) && height==Mathf.NextPowerOfTwo(2*size.Height) &&
                        traffic.width==width && traffic.height==height && importer.npotScale==TextureImporterNPOTScale.None,
                        id+" traffic needs a padded half-metre survey with no import resizing");
                }
                var land=Resources.Load<Texture2D>(Vale.SurveyPath(id)+"Land");
                Require(land && land.width==4096 && land.height==2048 && land.mipmapCount==13 && !land.isDataSRGB &&
                    !land.isReadable && land.wrapMode==TextureWrapMode.Clamp && land.format is TextureFormat.BC7 or TextureFormat.DXT5,
                    id+" map needs its painted land at every size, compressed and off the main memory");
                Require(Resources.Load<Texture2D>(Vale.SurveyPath(id)+"Beyond"),"missing land past the border: "+id);
            }
            var asphalt=Resources.Load<Texture2D>(Vale.SurveyPath(District.Foundry)+"Asphalt");
            Require(asphalt && !asphalt.isDataSRGB && asphalt.mipmapCount>1 && asphalt.wrapMode==TextureWrapMode.Repeat,
                "missing or incorrectly tiled street wear");
            var market=Resources.Load<Texture2D>(Vale.SurveyPath(District.RedSalt)+"Market");
            Require(market && !market.isDataSRGB &&
                market.width==market.height && market.mipmapCount>1 && market.wrapMode==TextureWrapMode.Clamp &&
                market.format is TextureFormat.BC7 or TextureFormat.DXT5,
                "market stone, relief and sand must share a linear, compressed survey with clamped mipmaps");
            var sheet=Resources.Load<Texture2D>("Field/Print");
            var glyphs=Resources.Load<Texture2D>("Field/Glyphs");
            Require(sheet && sheet.width==2048 && sheet.height==4096 && sheet.mipmapCount>1,"missing shared HUD art");
            Require(glyphs && glyphs.width==2048 && glyphs.height==576 && glyphs.mipmapCount==1 &&
                glyphs.format==TextureFormat.R8,"HUD lettering must be a single R8 mask");
            return "Skin, clips, chart and Red Salt terrain present.";
        }

        [Serializable] sealed class SignSheet { public string[] signs; }

        // Include indirect names (button lists, switches) as well as literals passed to Sign.
        // Sentence fragments can also be single lower-case words, but never excuse a direct Sign call.
        static string Signs()
        {
            var sheet=JsonUtility.FromJson<SignSheet>(Resources.Load<TextAsset>("Field/Widths").text);
            // AircraftMark draws the helipad, and a landing is the transport over a line of ground.
            var drawn=new HashSet<string>(sheet.signs) { "helipad", "land" };
            var words=new[]{"against","aircraft","armour","buildings","damaged","enemy","faster","gun","infantry","medbay","rear","repaired","unknown","vs","you","yours"};
            // Comments, characters and whole sentences are passed over, with the words that a sentence fills in.
            var texts=new Regex(@"//[^\n]*|'(?:[^'\\]|\\.)*'|\$""(?:[^""\\{]|\\.|\{\{|\{(?:[^{}""]|""(?:[^""\\]|\\.)*"")*\})*""|"+
                @"@""(?:[^""]|"""")*""|(?<direct>\bSign\s*\(\s*)?""(?<name>[a-z][A-Za-z0-9]*)""|""(?:[^""\\]|\\.)*""");
            var missing=new List<string>();
            int named=0;
            foreach (var file in Directory.EnumerateFiles("Assets/Scripts","*.cs",SearchOption.AllDirectories))
            {
                var source=File.ReadAllText(file);
                foreach (Match part in Regex.Matches(source,@"^    [\w ]*partial class FieldHud\b.*?^    \}",RegexOptions.Multiline|RegexOptions.Singleline))
                for (var text=texts.Match(source,part.Index,part.Length);text.Success;text=text.NextMatch())
                {
                    string name=text.Groups["name"].Value;
                    if (name=="" || !text.Groups["direct"].Success && words.Contains(name)) continue;
                    named++;
                    if (!drawn.Contains(name)) missing.Add($"\"{name}\" in {Path.GetFileName(file)}:{source.Take(text.Index).Count(c=>c=='\n')+1}");
                }
            }
            Require(named>0,"no interface code found to read the signs from");
            Require(missing.Count==0,"no drawing in Art/Signals.svg for "+string.Join(", ",missing)+
                ". If it is a word of a sentence, add it to the words here");
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                var force=new Force(1,Vector2.zero,"HQ",0,army);
                var jobs=new Dictionary<string,Role>();
                foreach (var unit in Profile.Orders)
                {
                    if (!force.Offers(unit)) continue;
                    string name=$"{army} {unit.NameFor(army)}";
                    Require(sheet.signs.Contains(unit.Sign),$"{name} has no sign \"{unit.Sign}\" in Art/UnitKinds.svg");
                    Require(jobs.TryAdd(unit.Sign,unit.Family) || jobs[unit.Sign]==unit.Family,
                        $"{name} wears the sign \"{unit.Sign}\" of the {jobs[unit.Sign]}. Draw its own in Art/UnitKinds.svg");
                }
            }
            return $"{named} signs named in the interface, every one drawn";
        }

        static void MarkLayers()
        {
            var marks=Resources.Load<Shader>("Field/Orders");
            var weather=Resources.Load<Shader>("Field/Weather");
            Require(marks && !ShaderUtil.ShaderHasError(marks) && weather,"missing or invalid field shader");
            var commands=FieldMarks.CommandMaterial();
            try
            {
                Require(marks.renderQueue<weather.renderQueue && weather.renderQueue<commands.renderQueue,
                    "smoke must cover world marks and leave commands visible");
            }
            finally { UnityEngine.Object.DestroyImmediate(commands); }
        }

        static void Opening(Vale vale)
        {
            foreach (BattleMode mode in Enum.GetValues(typeof(BattleMode)))
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                var match=new Skirmish(vale,new MatchRules(mode,alderFaction:army,thornFaction:army,rival:Difficulty.Regular));
                var own=match.Company;
                // A computer army in Town Control brings its commander's support and keeps the change (Difficulties counts it).
                var mine=(own.Supplies,own.Personnel);
                var theirs=(match.Rival.Supplies,match.Rival.Personnel);
                Require((mode==BattleMode.TownControl ? match.Rival.Supplies>=own.Supplies : theirs==mine) &&
                    own.Personnel==own.Beds && own.NextRecruits==0 && own.NextSupplies==DeliverySchedule.SuppliesFor(0),
                    $"unequal or overfilled opening stock for {army} in {mode}");
                foreach (var role in new[]{Role.Line,Role.Hauler,Role.Medic})
                {
                    float stores=own.Supplies;
                    int staff=own.Personnel;
                    Require(match.Enqueue(role)==null && own.Queue[^1].Paid && match.Rival.Queue.Count==0 &&
                        own.Supplies==stores-own.UnitCost(role) && own.Personnel==staff-own.UnitPersonnel(role),
                        $"opening purchase of {role} for {army} in {mode}");
                }
                // Three purchases use up the opening kit. The playground never runs out of anything.
                Require(match.Rules.Contest.Sandbox==Profile.Roster.Any(p=>own.Offers(p) && match.RecruitError(p.Family)==null),
                    $"{(match.Rules.Contest.Sandbox ? "empty playground" : "unspent opening kit")} for {army} in {mode}");
                while (own.Queue.Count>0) match.CancelProduction(0);
                Require((own.Supplies,own.Personnel)==mine && (match.Rival.Supplies,match.Rival.Personnel)==theirs,"opening refund for "+army);
                match.Tick();
                if (match.Rules.Contest.Sandbox)
                {
                    Require(match.Rival.Queue.Count==0 && match.Rival.Count==0 && own.Count==0 &&
                        match.Rival.Supplies==own.Supplies && match.Rival.Personnel==own.Personnel,
                        "playground recruited before placement for "+army);
                    continue;
                }
                Require(match.Rival.Queue.Exists(o=>o.Paid) && match.Rival.Supplies<theirs.Supplies &&
                    match.Rival.Personnel<theirs.Personnel && own.Supplies==match.Rules.Supplies && own.Personnel==own.Beds,
                    $"computer did not use its own opening stock for {army} in {mode}");
            }
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var units=game.Teams(1);
            Require(game.Own.Bases==1 && game.Groups.Count==4 && units[3].Role==Role.Mole && units[0].Role==Role.Line && units[1].Role==Role.Line &&
                units[2].Role==Role.Hauler && units[2].Reserve==units[2].Capacity && units[2].Capacity>0,
                "opening needs two rifle squads and a loaded field truck");
            Require(game.Map.Cuts.Count==0 && game.Personnel==0,"no prebuilt trenches or recruits");
            int initial=game.Rules.Supplies;
            Require(game.Enqueue(Role.Line)==null && !game.Own.Queue[0].Paid && game.Supplies==initial,"personnel gate");
            game.CancelProduction(0);
            var positions=new List<Vector2>();
            foreach(var g in game.Groups) foreach(var p in g.People) positions.Add(p.Position);
            const int first=DeliverySchedule.First*Production.TicksPerSecond;
            for(int i=1;i<=first+game.Inbound.GapAfter(1)*Production.TicksPerSecond;i++)
            {
                game.Tick();
                int index=0;
                foreach(var g in game.Groups)
                {
                    Require(!g.ActiveOrder && g.Issued==0,"unsolicited dispatch");
                    for(int m=0;m<g.People.Length;m++)
                        Require(game.FriendlyMotion(g,m,1).Position==positions[index++],"uncommanded movement");
                }
                if(i==first-1) Require(game.Personnel==0,"freight credited before unloading");
                if(i==first) Require(game.Supplies==initial+DeliverySchedule.Stores && game.Personnel==DeliverySchedule.FirstRecruits,"first arrival");
            }
            int available=DeliverySchedule.FirstRecruits+DeliverySchedule.Recruits;
            int opening=initial+2*DeliverySchedule.Stores;
            Require(game.Personnel==available && game.Supplies==opening,"next arrival");
            foreach (Role role in Enum.GetValues(typeof(Role)))
            {
                var check=game.CheckRecruit(game.Company,role,false,null,out _);
                bool offered=game.Company.Offers(role);
                if (offered && Profile.Roster[(int)role].Helicopter)
                    Require(!check.Success && game.Enqueue(role)==check.Error && check.Error=="Choose an operational helipad",
                        "aircraft ordered without a helipad");
                else if (!offered)
                    Require(!check.Success && game.Enqueue(role)==check.Error,"opening roster gate: "+role);
                else
                {
                    bool funded=game.RecruitError(role)==null;
                    Require(check.Success && game.Enqueue(role)==null && game.Company.Queue[0].Paid==funded,
                        "opening roster refused "+role+": "+check.Error);
                    game.CancelProduction(0);
                }
            }
            Require(game.Company.Queue.Count==0 && game.Company.Reserved==0 && game.Personnel==available && game.Supplies==opening,
                "refused unit reserved space or spent resources");
            var housing=Blueprint.Of(Works.Bunkhouse);
            int draft=game.Own.Draft;
            var site=ClearSite(game,housing.Type,vale.home+new Vector2(-4,26));
            Require(game.Commission(housing.Type,site,site)==null,"bunkhouse order");
            Require(game.Supplies==opening-housing.Cost && game.Personnel==available-housing.Staff,"bunkhouse price");
            for (int t=0;t<20*120 && game.Producer(housing.Type)==null;t++) game.Tick();
            Require(game.Producer(housing.Type)!=null && game.Own.Draft>draft,"bunkhouse never opened");
            Require(game.Groups.All(g=>g.Role==Role.Mole || !g.ActiveOrder && g.Issued==0),"construction dispatched a squad or supply truck");
            float supplies=game.Supplies;
            int people=game.Personnel;
            var infantry=Profile.Roster[(int)Role.Line];
            Require(game.Deploy(Role.Line,out var recruits)==null && recruits.People.Length==infantry.Members,"line section size");
            Require(game.Personnel==people-infantry.Personnel && game.Supplies==supplies-game.Company.UnitCost(Role.Line),"line section price charged");
            Require((recruits.Position-game.Own.Depot.Position).magnitude<30,"squad mustered away from the FOB");
            var transport=game.Company.LightTransport;
            int carrierCost=game.Company.UnitCost(transport);
            // One delivery more than its price takes, for the crew.
            int deliveries=1+Mathf.CeilToInt(Mathf.Max(0,carrierCost-game.Supplies)/DeliverySchedule.Stores);
            for (int t=0;t<deliveries*DeliverySchedule.Period*Production.TicksPerSecond && game.RecruitError(transport)!=null;t++) game.Tick();
            supplies=game.Supplies;
            people=game.Personnel;
            int carrierIndex=game.Groups.Count;
            string bought=game.Enqueue(transport);
            Require(bought==null,"vehicle purchase: "+bought+$" ({game.Supplies} supplies, {game.Personnel} people)");
            Require(game.Personnel==people-Profile.Roster[(int)transport].Personnel && game.Supplies==supplies-carrierCost,"vehicle price charged");
            game.AdvanceSeconds(Skirmish.Duration(transport));
            Require(game.Groups.Count==carrierIndex+1 && game.Groups[carrierIndex].Role==transport &&
                game.Groups[carrierIndex].EnRoute,"carrier did not roll out");
            var carrier=game.Groups[carrierIndex];
            // Include travel from the map edge. Watch actual motion as well
            // as the final report so a blocked vehicle cannot pass by timing out.
            var journey=new LoadChecks.Progress("Opening carrier");
            for (int t=0;t<60*Production.TicksPerSecond && carrier.EnRoute;t++)
            {
                game.Tick();
                journey.Watch(game);
            }
            journey.Require();
            Require(!recruits.ActiveOrder && !carrier.ActiveOrder && (carrier.Position-game.Own.Depot.Position).magnitude<30,
                $"Recruits did not settle at the FOB: {recruits.Activity}, carrier {carrier.Activity} at {carrier.Position}");
            Require(game.Supplies>=game.Company.UnitCost(Role.Tank) || game.Deploy(Role.Tank,out _)!=null,"no overspending");
            const int company=24;
            game.Company.Supplies+=company*game.Company.UnitCost(Role.Line);
            game.Company.Personnel+=200;
            while (game.Own.Count<company)
            {
                string error=game.Deploy(Role.Line,out var squad);
                Require(error==null,"fill roster with idle units: "+error);
                Require(squad.Number==game.Own.Count.ToString() && !squad.ActiveOrder,"stable company number or idle order");
            }
        }

        // One player orders as soon as affordable, the other banks deliveries.
        static string Economy(Vale vale)
        {
            Role[] orders={Role.Line,Role.AntiArmor,Role.Medic,Role.Mortar,Role.Sniper,Role.Hauler,Role.Drone,Role.IFV};
            var results=new List<string>();
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                // The refund test needs a tank funded by the fourth delivery, with a full reserve.
                var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,supplies:100,versus:true,
                    alderFaction:faction,thornFaction:Faction.Frontier));
                // Every delivery is money to spend: no truck brings a tank of its own.
                game.StageEncounter(0);
                var buyer=game.Company;
                var saver=game.Rival;
                int opening=buyer.Count;
                float parked=0;
                int banked=DeliverySchedule.SuppliesFor(0), partial=DeliverySchedule.SuppliesFor(2);
                int ordered=0;
                var timeline=new List<string>();
                for (int i=0;ordered<orders.Length;i++)
                {
                    Require(i<15,$"{faction} still waiting for {orders[ordered]} after 15 deliveries");
                    int seconds=buyer.Inbound.Remaining;
                    if (i==3)
                    {
                        Require(saver.Personnel==saver.Beds && saver.NextRecruits==0,
                            "idle army kept accumulating recruits");
                        Require(Staging.Unpaid(saver,Role.Tank).Missing==MissingResource.Supplies,
                            "tank arrived before four deliveries");
                        // Set a medic and the crew for an abandoned truck aside just before loading, then refund
                        // both once the convoy departs.
                        int trip=(DeliverySchedule.TravelTicks+DeliverySchedule.UnloadTicks)/Production.TicksPerSecond;
                        game.AdvanceSeconds(seconds-trip-1);
                        float cash=saver.Supplies;
                        var truck=game.StageCheck(saver.Side,Role.Hauler,game.OpenField(Vector2.right,
                            p=>(p-saver.Yard).sqrMagnitude<150*150,district:true));
                        var squad=game.StageCheck(saver.Side,Role.Line,truck.Position+Vector2.right*9);
                        var unit=game.ResidentDesk.Units[squad.Id];
                        // Its crew has left long ago. On their way home now they would count as staff again.
                        truck.CrewOut=true;
                        game.AbandonVehicle(truck.Leader);
                        game.Tick();
                        Require(game.OrderUnit(saver,Role.Medic)==null && game.CaptureOrder(unit,truck.Position,true)==null &&
                            saver.Personnel<saver.Beds-1 && saver.NextRecruits==0,
                            "queuing a refundable order freed convoy seats");
                        game.AdvanceSeconds(2);
                        game.CancelProduction(0,saver.Side);
                        game.Stop(unit);
                        // The squad gives its job up once the word has reached it.
                        int stopped=game.Ticks;
                        while (squad.AwaitingOrder(unit)) game.Tick();
                        game.Tick();
                        Require(saver.Inbound.Loaded && saver.Personnel==saver.Beds &&
                            saver.NextRecruits==0 && saver.Supplies==cash,"refund enlarged the reserve or lost supplies");
                        while (game.Ticks<=stopped+(trip-2)*Production.TicksPerSecond) game.Tick();
                        seconds=1;
                        Require(cash+saver.NextSupplies>=saver.UnitCost(Role.Tank),"four deliveries cannot fund a tank");
                        Require(saver.Inbound.State==Freight.Unloading && game.OrderUnit(saver,Role.Sniper)==null,
                            "could not recruit during unloading");
                        parked=saver.Supplies;
                        Require(saver.NextRecruits==0 && saver.NextSupplies==banked,"spending repacked a truck in transit");
                    }
                    // The delivery clock pauses for a vehicle crossing the spur.
                    // Count actual loads and fail if the next slot is missed.
                    Require(game.Wait(()=>buyer.Inbound.Deliveries==i+1,seconds+buyer.Inbound.Interval),
                        $"{faction} convoy stuck before delivery {i+1} at {buyer.Inbound.Position}");
                    if (i==3)
                        Require(saver.Supplies==parked+banked && saver.NextRecruits==0,
                            "unmustered marksmen stopped occupying reserve seats");
                    // The 34s marksman order finishes after the next truck has loaded.
                    if (i==4)
                        Require(saver.Personnel==saver.Beds-2 && saver.Supplies==parked+2*banked &&
                            saver.NextRecruits==2 && saver.NextSupplies==partial,"pending order changed a packed load");
                    if (i==5)
                        Require(saver.Personnel==saver.Beds && saver.Supplies==parked+2*banked+partial,
                            "partial load did not refill the reserve");
                    if (i==0)
                    {
                        foreach (var role in new[]{Role.Line,Role.Guard,Role.AntiArmor})
                            Require(game.RecruitError(role)==null,$"{faction} first response missing {role}");
                        Require(buyer.Supplies<buyer.UnitCost(Role.AntiArmor)+buyer.UnitCost(Role.Medic) &&
                            2*buyer.UnitCost(Role.AntiArmor)<buyer.UnitCost(Role.Tank),"missing counter budget tradeoff");
                    }
                    var next=orders[ordered];
                    var check=game.CheckRecruit(buyer,next,false,null,out _);
                    if (Staging.Unpaid(buyer,next).Shortage) continue;
                    Require(game.OrderUnit(buyer,next)==null,$"{faction} order {next} failed: {check.Error}");
                    timeline.Add($"{next}@{game.Ticks/Production.TicksPerSecond}s");
                    ordered++;
                }
                game.AdvanceSeconds(Skirmish.Duration(orders[^1]));
                Require(buyer.Count==opening+orders.Length && buyer.Reserved==0 && buyer.Queue.Count==0,
                    $"{faction} mustered {buyer.Count-opening} of {orders.Length}");
                Require(saver.Personnel==saver.Beds && saver.NextRecruits==0,"idle recruits kept growing");
                results.Add($"{faction} {buyer.Count} units, {buyer.Supplies} supplies, {buyer.Personnel} people, {string.Join(" ",timeline)}");

                // The commander doesn't replace a machine the yard repairs, and replaces a lost one.
                var planner=new Commander(buyer,game.Resident.PlanningMap);
                bool Replacing()
                {
                    planner.Think(game.Headquarters,game.Ticks);
                    return planner.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.Mole);
                }
                var excavator=game.Sections(1)[3].Leader;
                game.AdvanceSeconds(DeliverySchedule.Period);
                var cab=excavator.Position.World(1);
                for (int i=0;i<6;i++)
                    game.Impact(new Shot(cab+Vector3.right*40,cab,-1,game.Ticks,true,true,Weapon.Rifle,Strike.Armor),excavator,null,false);
                game.AdvanceSeconds(3);
                Require(game.Groups[3].Disabled,"excavator never reported disabled");
                Require(!Replacing(),"bought a second excavator beside one under repair");
                // Keep the original repair deadline after allowing for the crew to set up.
                game.AdvanceTicks(Laws.RepairSetup);
                Require(excavator.Prepared>0 && !Replacing(),"yard did not start the repair or ordered a replacement during setup");
                game.AdvanceSeconds(10);
                Require(excavator.RepairPoints==0 && !game.Groups[3].Disabled,$"{faction} excavator still disabled after repair");
                Require(!Replacing(),"bought a second excavator beside a repaired one");

                // The next one comes out once whoever did it has probably left.
                var loss=new Sighting(-1,game.Ticks,"Loss",excavator.Position,Vector2.zero,Role.IFV);
                excavator.Health=Condition.Dead;
                game.AdvanceSeconds(2*DeliverySchedule.Period);
                for (int i=0;i<3 && (buyer.Supplies<2*buyer.UnitCost(Role.Mole) || loss.CloseTo(buyer.Yard,game.Ticks));i++)
                    game.AdvanceSeconds(DeliverySchedule.Period);
                Require(!game.HasExcavator(buyer) && Replacing(),"commander left the army without a builder");
                Require(game.Enqueue(Role.Mole)==null && !Replacing(),"commander ordered a duplicate replacement");
                game.AdvanceSeconds(Skirmish.Duration(Role.Mole));
                Require(buyer.Queue.Count==0 && game.HasExcavator(buyer),"the replacement never came");
            }
            return string.Join(" / ",results);
        }

        // Open ground for a building near a point, the way a player would pick it.
        static Vector2 ClearSite(Skirmish game,Works type,Vector2 near,Vector2 run=default,Func<Vector2,bool> also=null)
        {
            for (int i=0;i<600;i++)
            {
                float angle=i*2.39996f, reach=14+i*.2f;
                var p=near+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                if (game.CheckWork(type,p,p+run)==null && (also==null || also(p))) return p;
            }
            throw new InvalidOperationException("Field check failed: no site for "+type+": "+game.BuildError(type));
        }

        static Structure BuiltAt(Skirmish game,Vector2 at,string model)
        {
            foreach (var s in game.Structures) if (s.Model==model && (s.Center-at).sqrMagnitude<1) return s;
            return null;
        }

        // Sandbags give cover and stop vehicles; wire stops people on foot;
        // a squad then mans the bunker's five firing posts.
        static string Defences(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            game.AdvanceSeconds(100);
            var a=ClearSite(game,Works.Sandbags,vale.home+new Vector2(0,24),new Vector2(8,0));
            var b=a+new Vector2(8,0);
            Require(game.Commission(Works.Sandbags,a,b)==null,"sandbag order");
            int Ours() => game.Map.Defences.Count(line=>line.side>0);
            bool sawPartialWall=false;
            // The drive out, and then as long as the work takes whoever is there.
            int Allowed() => 20*(90+game.WorksInProgress.Sum(w=>game.WorkSeconds(w)));
            for (int t=Allowed();t>0 && Ours()==0;t--)
            {
                game.Tick();
                if (sawPartialWall) continue;
                foreach (var work in game.WorksInProgress)
                    if (work.Type==Works.Sandbags && work.VisibleMetres>=2 && work.VisibleMetres<5)
                    {
                        sawPartialWall=true;
                        Require(!game.Map.Routes.Free(a+Vector2.right,Travel.Foot) &&
                            game.Map.Routes.Free(b-Vector2.right,Travel.Foot),"unfinished wall blocked the wrong span");
                    }
            }
            Require(sawPartialWall,"no partial wall observed");
            Require(Ours()>=1,"sandbag wall built");
            var middle=(a+b)*.5f;
            var beside=middle+Vector2.up*.9f;
            Require(game.Map.Sheltered(beside) && game.Map.Routes.Free(beside,Travel.Foot),"cover behind the wall");
            Require(!game.Map.Routes.Free(middle,Travel.Foot) && !game.Map.Routes.Free(middle,Travel.Wheel),
                "people and vehicles stopped by sandbags");
            for (int t=0;t<20*40 && game.BuildShort(Works.Wire)!=null;t++) game.Tick();
            var c=ClearSite(game,Works.Wire,vale.home+new Vector2(-6,-26),new Vector2(0,10),p => game.Map.Routes.Free(p+new Vector2(0,5),Travel.Wheel));
            var d=c+new Vector2(0,10);
            Require(game.Commission(Works.Wire,c,d)==null,"wire order");
            for (int t=Allowed();t>0 && Ours()<2;t--) game.Tick();
            Require(Ours()>=2 && !game.Map.Routes.Free((c+d)*.5f,Travel.Foot) && game.Map.Routes.Free((c+d)*.5f,Travel.Wheel),
                $"wire stops people, not vehicles: {Ours()} lines, foot {game.Map.Routes.Free((c+d)*.5f,Travel.Foot)}, wheel {game.Map.Routes.Free((c+d)*.5f,Travel.Wheel)}, crew {game.Groups[0].Task} {game.Groups[0].Activity}, jobs {game.WorksInProgress.Count}");
            var spot=ClearSite(game,Works.Bunker,vale.home+new Vector2(10,20));
            Require(game.Commission(Works.Bunker,spot,spot)==null && game.Help(game.WorksInProgress[^1],new[]{game.Groups[0]})==null,"bunker order");
            game.AdvanceUntil(Allowed(),()=>BuiltAt(game,spot,"Bunker")!=null);
            var bunker=BuiltAt(game,spot,"Bunker");
            Require(bunker!=null,"bunker built");
            Require(bunker.Capacity==5 && bunker.Fortification==Structure.Fortified,"bunker posts and protection");
            game.AdvanceSeconds(50);
            Require(game.Deploy(Role.Line,out var line)==null,"squad for the bunker");
            Require(game.Garrison(line,bunker),"man the bunker");
            for (int t=0;t<20*90 && bunker.Inside<5;t++) game.Tick();
            Require(bunker.Inside==5 && bunker.Side==1,$"bunker manned by {bunker.Inside}");
            return $"sandbags, wire, {bunker.Name} manned by {bunker.Inside}";
        }

        static void Orders(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var group=game.Groups[0];
            var initial=group.Position;
            var destination=vale.home+new Vector2(54,8);
            Require(game.Move(group,destination),"move east of camp");
            game.Tick();
            Require(group.Pending && initial==group.Position,"instant order or reply");
            game.AdvanceSeconds(5);
            Require(!group.Pending && group.Position!=initial,"missing acknowledgement");
            Require(game.Groups[1].Issued==0,"unselected squad dispatched");
            game.UpdateCourse(group);
            Require(group.Course.Count>0 && group.Place==game.Location(destination),"destination or planned route missing");
            var end=group.Course[group.Course.Count-1];
            var site=ClearSite(game,Works.Sandbags,vale.home+Vector2.up*30,Vector2.right*8);
            int issued=group.Issued;
            Require(game.Commission(Works.Sandbags,site,site+Vector2.right*8)==null,"wall during movement");
            game.UpdateCourse(group);
            Require(group.Course.Count>0 && group.Course[^1]==end && group.Issued==issued,"building replaced a move");
            game.Cancel(game.WorksInProgress[0]);
            game.AdvanceSeconds(5);
            game.UpdateCourse(group);
            Require(!group.Pending && group.Place==game.Location(destination) && group.Course.Count>0 &&
                group.Course[^1]==end,"cancelled wall changed the squad's route");
            game.AdvanceSeconds(50);
            Require((group.Position-destination).sqrMagnitude<36,"squad failed to reach its destination");
            Require(!game.SetRally(Vector2.left) && game.RallyError(Vector2.left) is string denied &&
                new BattleOrder(Request.Rally){Point=Vector2.left}.Apply(game).Error==denied && !game.HasRally,"rally outside the survey");
            Require(game.SetRally(vale.home+new Vector2(10,24)),"rally near camp");
            Require(game.Deploy(Role.Medic,out var team)==null && team.Pending,"explicit rally order");
            game.ClearRally();
            Require(game.Deploy(Role.Medic,out var idle)==null && !idle.Pending && team.Pending,"clearing rally affected existing orders");
        }

        static void Intel(Vale vale)
        {
            var map=new Battlefield(vale);
            Vector2 home=vale.home, at=home+new Vector2(11,7);
            map.AddService(new Site { Type=Works.ForwardBase,Position=home },Faction.Union,main:true);
            Require(!map.ClearView(home-Vector2.right*9,1.5f,home+Vector2.right*9,1.5f),"occluded personal view");
            Require(map.ClearView(at,1.5f,at+Vector2.right*2,1.5f),"open personal view");
            var source=new Section(0,-1,Role.Line,"Observer",at,-1,map,1);
            var first=new CommandPost();
            var second=new CommandPost();
            first.Register(source);
            second.Register(source);
            var report=new RollCall(source,0);
            first.Receive(report,0);
            second.Receive(report,0);
            // Compare the same observer and channel before any recipient hears
            // the message. Later looks cannot change an earlier transmission.
            Radio Send(Sighting seen)
            {
                var channel=new Radio(first,home);
                source.Leader.See(seen);
                channel.Share(source.Leader,source.Leader.DirectReport,false);
                return channel;
            }
            var sighting=new Sighting(3,1,"Observer",at+Vector2.right*7,Vector2.right,Role.Line);
            var radio=Send(sighting);
            uint pending=radio.PendingFingerprint();
            var renamed=Send(new Sighting(3,1,"Other",sighting.Position,Vector2.right,Role.Line));
            var shifted=Send(new Sighting(3,1,"Observer",sighting.Position+Vector2.right*3,Vector2.right,Role.Line));
            Require(renamed.PendingFingerprint()==pending && shifted.PendingFingerprint()!=pending &&
                radio.PendingFingerprint()==pending,"queued sighting ignored its position or included the speaker label");
            Require(!source.People[1].Heard.HasValue && first.Contacts.Count==0,"instant omniscience");
            // A fresh observer talks for four ticks, plus eight on a voice set.
            int call=4+(2-source.Radio)*4;
            radio.Advance(call-1);
            Require(!source.People[1].Heard.HasValue && first.Contacts.Count==0,"squad heard a report still being sent");
            radio.Advance(call);
            Require(source.People[1].Heard.HasValue && !source.People[1].Seen.HasValue && first.Contacts.Count==0,"local reports");
            Require(source.People[1].Heard.Value.Position==sighting.Position && radio.Backlog==1,
                "relay used a later observation or lost the pending report");
            // The observer stands at a base up front. The yard has its own guard.
            var yard=Vector2.MoveTowards(home,map.Size.Center,300);
            var own=new Force(-1,yard,"Test",0);
            own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=home });
            var guard=new Section(1,-1,Role.Line,"Guard",yard,-1,map,100);
            foreach (var desk in new[]{first,second}) { desk.Register(guard); desk.Receive(new RollCall(guard,0),0); }
            string Plan(Commander c) { var text=""; foreach (var d in c.Orders) text+=d.Kind+" "+d.Point+" "+d.Reason+";"; return text; }
            var general=map.Planner(own);
            general.Think(first,call);
            var quiet=Plan(general);
            source.Leader.Position+=new Vector2(32,-24);
            var same=map.Planner(own);
            same.Think(second,call);
            Require(Plan(same)==quiet && first.Units[0].Position==at,"live position leak");
            radio.Advance(80);
            Require(first.Contacts.Count==1 && second.Contacts.Count==0,"shared command pictures");
            first.Receive(new Sighting(3,0,"late",Vector2.zero,Vector2.left,Role.Line),85);
            Require(first.Contacts[3].Position==sighting.Position,"out-of-order report");
            general.Think(first,170);
            Require(Plan(general).Contains("Defend"),"commander ignored a report near its FOB: "+Plan(general));
            first.Expire(800);
            Require(first.Contacts.Count==0,"expired contact");
            var routine=new RollCall(source,801);
            source.Safe=true;
            first.Receive(new RollCall(source,801),807);
            first.Receive(routine,809);
            Require(first.Units[0].Safe,"same-tick report reversed a confirmed arrival");
        }

        static void InjuryCues(Battlefield map)
        {
            var p=new Section(0,1,Role.Line,"Cue",new Vector2(53,106),-1,map,0).Leader;
            Require(new Motion(p,1,0).InjuryTick==-1,"fresh actor had an injury cue");
            int headTick=-1;
            bool body=false;
            for (int tick=1;tick<=32;tick++)
            {
                var end=Vector3.one;
                var replay=end;
                bool head=p.DirectHitCue(tick,ref end);
                Require(head==p.DirectHitCue(tick,ref replay) && end==replay &&
                    end.Ground()==Vector3.one.Ground() && (head ? end.y>1 : end.y==1),"inconsistent hit cue");
                if (head) headTick=tick;
                else body=true;
            }
            Require(body && headTick>0,"missing direct hit variation");
            p.ResolveInjury(map,true,0,headTick,new Vector2(3,4),true);
            var pose=new Motion(p,1,headTick+1);
            Require(pose.Dead && pose.HeadImpact && pose.InjuryTick==headTick &&
                pose.ImpactDirection==new Vector2(.6f,.8f),"fatal hit lost its cue");
        }

        // Only medics run a casualty back to a ward. A squad mate drags them into
        // cover within reach and treats them there, or treats them on the spot.
        static void BuddyAid(bool cover)
        {
            // Bare ground, so that the only cover within reach is what this scene digs.
            var map=new Battlefield(CheckTerrain.Flat());
            var at=map.Size.Center;
            var team=new Section(0,1,Role.Line,"Lantern",at+new Vector2(-1,3),-1,map,0);
            if (cover) map.Excavate(at+new Vector2(-8,-6),at+new Vector2(-8,6));
            var casualty=team.People[3];
            casualty.Health=Condition.Unable;
            casualty.Position=at;
            var buddy=team.People[4];
            buddy.Position=at+Vector2.right;
            buddy.Assist(map,casualty);
            int experience=buddy.Experience;
            bool carried=false, exposed=false;
            string trace="";
            // The care his wound takes, and the way under cover before it.
            int limit=CheckLuck.CareTicks(casualty,false)+200;
            for (int i=0;i<limit;i++)
            {
                // The game does this before each person's turn.
                map.Routes.NewTick(i);
                buddy.Previous=buddy.Position;
                casualty.Previous=casualty.Position;
                buddy.Step(map,i);
                carried|=casualty.Duty==Duty.Evacuated;
                if (casualty.Aid>0) exposed|=cover ? map.CutWeight(casualty.Position)<Battlefield.TrenchFloor : casualty.Position!=at;
                if (i%25==0) trace+=$" {i}:{buddy.Duty}/{buddy.Walking}/{buddy.Position}/{casualty.Health}/{casualty.Aid:F2}";
            }
            Require(carried==cover && !exposed && casualty.Health==Condition.Fit && buddy.Experience>experience,$"buddy rescue with cover {cover}: carried {carried}, treated in the wrong place {exposed}, casualty {casualty.Health} {casualty.Duty} aid {casualty.Aid:F2}, buddy {buddy.Duty} walking {buddy.Walking} at {(buddy.Position-casualty.Position).magnitude:F1} m, experience {buddy.Experience-experience}"+trace);
        }

        // The player sends a squad, medics, engineers or an ambulance to a wounded man of another squad.
        static void SentToHim()
        {
            (Skirmish game,Person hurt,Section help,BattleOrder order) Scene(Role role,float gap,bool hold=false)
            {
                var game=CheckTerrain.Flat().Duel();
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var theirs=game.StageCheck(1,Role.Line,at);
                var hurt=theirs.People[1];
                hurt.Position=hurt.Previous=at;
                var help=game.StageCheck(1,role,at+Vector2.down*gap);
                if (hold) Require(new BattleOrder(Request.Hold,game.Groups[help.Id]).Apply(game).Ok && game.Wait(()=>help.Leader.HoldingStation,30),"no Hold");
                foreach (var p in theirs.People) if (p!=hurt) p.ResolveInjury(game.Map,true,0,game.Ticks);
                hurt.ResolveInjury(game.Map,true,1,game.Ticks,Vector2.right);
                Require(hurt.Health==Condition.Unable,"the hit left him on his feet");
                return (game,hurt,help,new(Request.Fetch,value:hurt.Slot){ Teams=new(){ game.Groups[help.Id] },Target=game.Groups[theirs.Id] });
            }
            float Gap(Person a,Person b) => (a.Position-b.Position).magnitude;
            foreach (var role in new[]{ Role.Line,Role.Medic,Role.Engineer })
            {
                // Within calling distance one goes and nobody else moves, even on Hold.
                var (game,hurt,help,order)=Scene(role,20,hold:true);
                Require(!game.Wait(()=>hurt.Helper!=null,15),role+" left a Hold for a stranger by themselves");
                var stood=Array.ConvertAll(help.People,p=>p.Position);
                Require(order.Apply(game) is { Ok:true,Directed:1 } && game.Wait(()=>hurt.Helper!=null,1),role+" let the order lie");
                var sent=hurt.Helper;
                Require(sent!=help.Leader,role+" sent the leader");
                Require(game.Wait(()=>hurt.Health==Condition.Injured,120),role+" never treated him");
                for (int i=0;i<help.People.Length;i++)
                    Require(help.People[i]==sent || (help.People[i].Position-stood[i]).magnitude<3,role+" left with everybody");

                // From further off they close up, and still only one goes to him.
                (game,hurt,help,order)=Scene(role,70);
                Require(order.Apply(game).Ok && game.Wait(()=>hurt.Helper!=null,90),role+" never came near");
                sent=hurt.Helper;
                Require(game.Wait(()=>{
                    Require(hurt.Helper==null || hurt.Helper==sent,role+" took turns");
                    foreach (var p in help.People) Require(p==sent || Gap(p,hurt)>5,role+" crowded around him");
                    return hurt.Health==Condition.Injured;
                },120),role+" never treated him from afar");

                // A march the walk to him broke off goes on afterwards, also when they were sent to him twice.
                (game,hurt,help,order)=Scene(role,70);
                var squad=game.Groups[help.Id];
                var on=help.Leader.Position+Vector2.left*80;
                Require(game.Move(squad,on) && order.Apply(game).Ok && squad.Destination!=on && !game.Wait(()=>false,2) &&
                    order.Apply(game).Ok,role+" refused on the march");
                Require(game.Wait(()=>squad.Destination==on,240) && (hurt.Health is Condition.Fit or Condition.Injured),role+" forgot where they were marching");

                // The way that is too dear to go by himself he goes when he is sent. The next order ends that.
                (game,hurt,help,order)=Scene(role,20);
                var tank=game.StageCheck(-1,Role.Tank,hurt.Position+Vector2.up*110);
                tank.HoldFire=true;
                foreach (var p in help.People) p.See(new Sighting(tank.Leader.Key,game.Ticks,"Tank",tank.Leader.Position,Vector2.down,Role.Tank));
                help.HelpOwn(game.Ticks);
                Require(hurt.Helper==null,role+" walked into a tank's sights by themselves");
                Require(order.Apply(game).Ok,role+" refused to go under fire");
                help.HelpOwn(game.Ticks);
                Require(hurt.Helper?.Team==help,role+" weighed the order");
                Require(new BattleOrder(Request.Hold,game.Groups[help.Id]).Apply(game).Ok && help.Fetch==null,role+" went on after the next order");

                // Where nothing hides him from those who shoot at them, one goes, and another only once that one is hit. He goes down
                // over him and stays down until he is done.
                (game,hurt,help,order)=Scene(role,12);
                game.StageCheck(-1,Role.Line,hurt.Position+Vector2.up*120);
                Require(game.Wait(()=>Array.Exists(help.People,p=>p.UnderFire(game.Ticks)),20) && order.Apply(game).Ok,role+" refused to go out in the open");
                sent=null;
                bool flat=false, under=false;
                Require(game.Wait(()=>{
                    var now=hurt.Helper;
                    if (now!=sent)
                    {
                        Require(sent==null || now==null || sent.Health!=Condition.Fit,role+" turned back in the open and sent the next one");
                        if (now!=null) (sent,flat)=(now,false);
                    }
                    if (now?.Helping==true)
                    {
                        under|=now.UnderFire(game.Ticks);
                        Require(!flat || now.Stance==Stance.Prone,role+" bobbed up and down over him");
                        flat=now.Stance==Stance.Prone;
                    }
                    return hurt.Health==Condition.Injured;
                },90) && under,role+" never treated him in the open");
            }
            {
                var (game,hurt,help,order)=Scene(Role.Ambulance,60);
                Require(order.Apply(game) is { Ok:true,Directed:1 } && game.Wait(()=>hurt.Health==Condition.Injured,120),"the ambulance never treated him");
                float off=Gap(help.Leader,hurt);
                Require(off is >4 and <=Skirmish.AmbulanceReach,$"the ambulance stopped {off:F1} m from him");
                var parked=help.Leader.Position;
                hurt.ResolveInjury(game.Map,true,1,game.Ticks,Vector2.right);
                Require(order.Apply(game).Ok && !game.Wait(()=>(help.Leader.Position-parked).magnitude>.5f,10),"an ambulance beside him drove about");
                // Of a truck and two squads, the truck and the nearer squad go.
                (game,hurt,help,order)=Scene(Role.Ambulance,60);
                var near=game.StageCheck(1,Role.Medic,hurt.Position+Vector2.left*25);
                var far=game.StageCheck(1,Role.Medic,hurt.Position+Vector2.left*90);
                order.Teams.Add(game.Groups[far.Id]);
                order.Teams.Add(game.Groups[near.Id]);
                Require(order.Apply(game) is { Ok:true,Directed:2 } && near.Fetch==hurt && far.Fetch==null && game.Groups[far.Id].Issued==0,"the wrong ones went");
                while (hurt.Health!=Condition.Fit) hurt.ReceiveAid(1,null,game.Ticks);
                Require(order.Apply(game) is { Ok:false,Directed:0 },"somebody was sent to a sound man");
                game.Wait(()=>false,1);
                Require(near.Fetch==null,"still under way to a sound man");
            }
        }

        // Before the player sends anybody the sign says whether they would go there by themselves, by what his side has on its map and nothing else.
        static void WarnedOfHim()
        {
            var nobody=new List<Group>();
            foreach (var role in new[]{ Role.Line,Role.Medic,Role.Engineer,Role.Ambulance })
            {
                (Skirmish game,Person hurt,List<Group> teams,Section tank) Scene()
                {
                    var game=CheckTerrain.Flat().Duel();
                    game.StageEncounter(0);
                    var at=game.Map.Size.Center;
                    var theirs=game.StageCheck(1,Role.Line,at);
                    var hurt=theirs.People[1];
                    hurt.Position=hurt.Previous=at;
                    var help=game.StageCheck(1,role,at+Vector2.down*40);
                    var tank=game.StageCheck(-1,Role.Tank,at+Vector2.up*110);
                    tank.HoldFire=true;
                    foreach (var p in theirs.People) if (p!=hurt) p.ResolveInjury(game.Map,true,0,game.Ticks);
                    hurt.ResolveInjury(game.Map,true,1,game.Ticks,Vector2.down);
                    return (game,hurt,new(){ game.Groups[help.Id] },tank);
                }
                var (game,hurt,teams,tank)=Scene();
                bool Asked(Group at,int member)
                {
                    game.AidDanger(teams,null,-1);
                    for (int i=0;i<100;i++)
                    {
                        if (game.AidDanger(teams,at,member)) return true;
                        game.UpdateCourses(nobody);
                    }
                    return false;
                }
                bool Warns() => Asked(game.Groups[hurt.Team.Id],hurt.Slot);
                Require(!Warns(),role+" gave away a tank nobody has seen");
                hurt.NoteShot(tank.Leader.Position.World(2.2f),game.Ticks);
                Require(!Warns(),role+" gave away who shot him");
                game.Desk(1).Receive(new Sighting(tank.Leader.Key,game.Ticks,"Tank",tank.Leader.Position,Vector2.down,Role.Tank),game.Ticks);
                uint before=game.LanFingerprint();
                Require(Warns(),role+" said nothing of a reported tank");
                Require(!Asked(teams[0],teams[0].LeaderSlot),role+" warned about a sound man");
                Require(game.LanFingerprint()==before,role+": looking changed the battle");

                // Two battles, and in one of them a player points at him the whole time.
                var one=Scene();
                var two=Scene();
                foreach (var (g,h,t,foe) in new[]{ one,two })
                {
                    g.Desk(1).Receive(new Sighting(foe.Leader.Key,g.Ticks,"Tank",foe.Leader.Position,Vector2.down,Role.Tank),g.Ticks);
                    Require(new BattleOrder(Request.Fetch,value:h.Slot){ Teams=t,Target=g.Groups[h.Team.Id] }.Apply(g).Ok,role+" refused");
                }
                for (int i=0;i<30*Production.TicksPerSecond;i++)
                {
                    one.game.AidDanger(one.teams,one.game.Groups[one.hurt.Team.Id],one.hurt.Slot);
                    one.game.UpdateCourses(nobody);
                    one.game.Tick();
                    two.game.Tick();
                    if (i%20==0) Require(one.game.LanFingerprint()==two.game.LanFingerprint(),$"{role}: pointing at him changed the battle after {i} ticks");
                }
            }
        }

        static void Rescue(Vale vale)
        {
            SentToHim();
            WarnedOfHim();
            var map=new Battlefield(vale);
            InjuryCues(map);
            var team=new Section(0,1,Role.Line,"Lantern",new Vector2(53,106),-1,map,0);
            var member=team.People[2];
            member.Health=Condition.Injured;
            member.Strain=.58f;
            for(int i=0;i<40;i++) member.Step(map,i);
            Require(member.Duty==Duty.SeekingShelter || member.Duty==Duty.Resting || member.Sheltered ||
                member.Stance==Stance.Prone,"individual shelter");
            var medic=new Section(1,1,Role.Medic,"Field",member.Position,-1,map,20).Leader;
            medic.Assist(map,member);
            int care=Mathf.CeilToInt(Laws.AidSeconds(member.WoundSite,Condition.Injured,true)/Skirmish.Step)+30;
            for(int i=0;i<care;i++) medic.Step(map,i);
            Require(member.Health==Condition.Fit && team.People[1].Duty==Duty.Waiting,"aid without moving everyone");
            BuddyAid(false);
            BuddyAid(true);

            var alone=team.People[5];
            alone.ResolveInjury(map,true,1,0,Vector2.right,true);
            var helped=team.People[1];
            helped.ResolveInjury(map,true,1,0,Vector2.left,true);
            medic.Position=helped.Position;
            int deadline=alone.AidDeadline;
            float expected=70*70*.5f*60*Production.TicksPerSecond/(Laws.Flow(alone.WoundSite)*Laws.WoundClock);
            Require(deadline>=expected && deadline-expected<1,"first untreated injury timing");
            for (int i=1;i<=deadline;i++)
            {
                // Under rounds that go on striking round them neither gets to stop his own bleeding.
                alone.LastImpact=i;
                if (helped.Helper?.Helping!=true && helped.Health==Condition.Unable) helped.LastImpact=i;
                if (i==helped.AidDeadline-100) medic.Assist(map,helped);
                medic.Step(map,i);
                alone.Step(map,i);
                helped.Step(map,i);
                if (i==deadline-1) Require(alone.Health==Condition.Unable,"premature bleed-out");
            }
            Require(alone.Health==Condition.Dead && !alone.Mobile,"unattended casualty survived");
            Require(alone.InjuryTick==deadline && !alone.HeadImpact && alone.ImpactDirection==Vector2.zero,
                "expiry replayed the original hit");
            // His own wound can bleed more slowly than the other man's.
            for (int i=deadline+1,last=Mathf.Max(deadline,helped.AidDeadline)+CheckLuck.CareTicks(helped,true);i<=last;i++)
            {
                if (helped.Helper?.Helping!=true && helped.Health==Condition.Unable) helped.LastImpact=i;
                if (i==helped.AidDeadline-100) medic.Assist(map,helped);
                medic.Step(map,i);
                helped.Step(map,i);
            }
            Require(helped.Health==Condition.Fit,"late medic failed to save casualty");
            Require(helped.InjuryTick==-1 && !helped.HeadImpact && helped.ImpactDirection==Vector2.zero,
                "recovery retained an injury cue");
            medic.Assist(map,alone);
            Require(alone.Helper==null,"rescue assigned to the dead");
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var unit=Crew(game,game.Groups[0]);
            foreach (var p in unit.People)
            {
                p.ResolveInjury(game.Map,true,0);
                p.ReceiveAid(100);
                Require(!p.Mobile && p.Health==Condition.Dead,"a fatal outcome was revived");
            }
            game.AdvanceSeconds(8);
            Require(game.Own.Count==game.OpeningCount-1 && game.Groups[0].Dead==unit.People.Length && game.Groups[0].Activity=="No survivors" &&
                game.Headquarters.Fatalities==unit.People.Length,"permanent losses not reported correctly");
            int finalReport=game.Groups[0].ReportedAt;
            game.AdvanceSeconds(12);
            Require(game.Groups[0].ReportedAt==finalReport,"wiped crew still broadcasting");
            Require(!unit.Leader.Hold(game.Map,game.Structures[0],18) &&
                Array.TrueForAll(game.Structures[0].Holders,p=>p==null),"lost member reserved a post");
            var escort=new Section(0,-1,Role.Medic,"Recovery",alone.Position,-1,map,120).Leader;
            escort.Assist(map,alone,map.Opposite);
            bool returning=false;
            // This carry crosses the whole valley. Allow the same travel time
            // per metre as the original 320 m wide map.
            int returnTicks=6000*FieldSize.Standard.Width/320;
            for (int i=0;i<returnTicks && !alone.Recovered;i++)
            {
                map.Routes.NewTick(i);
                escort.Step(map,i);
                returning|=escort.Duty==Duty.Carrying;
            }
            Require(returning && alone.Recovered && alone.Health==Condition.Dead &&
                (alone.Position-map.Opposite).sqrMagnitude<25,$"resident recovery did not bring the fallen home: carrying {returning}, {escort.Position} {escort.Duty} walking {escort.Walking}, patient {alone.Position}, goal {map.Opposite}, searches {map.Routes.Searches}");
            var flat=CheckTerrain.Open();
            var isolated=new Battlefield(flat);
            var place=new Vector2(20,160);
            var casualty2=new Section(0,1,Role.Line,"Patient",place,-1,isolated,20).Leader;
            casualty2.Wound(true);
            var blocked=new Section(1,1,Role.Medic,"Blocked",place+Vector2.right*9,-1,isolated,40).Leader;
            for (int y=0;y<FieldSize.Standard.Height;y++) isolated.Routes.Block(new Vector2(24.5f,y+.5f),.6f,Travel.Foot);
            blocked.Assist(isolated,casualty2);
            Require(casualty2.Helper==null,"unreachable helper reserved the patient");
            var local=new Section(2,1,Role.Medic,"Local",place+Vector2.left,-1,isolated,60).Leader;
            var destination=place+Vector2.up*8;
            local.Assist(isolated,casualty2,destination);
            bool arrived=false;
            int limit=CheckLuck.CareTicks(casualty2,true)+200;
            for (int t=1;t<limit;t++)
            {
                local.Step(isolated,t);
                casualty2.Step(isolated,t);
                if ((casualty2.Position-destination).sqrMagnitude<2) arrived=true;
                if (arrived) Require((casualty2.Position-destination).sqrMagnitude<4,"carried patient away from care");
                if (casualty2.Health==Condition.Fit) break;
            }
            Require(arrived && casualty2.Health==Condition.Fit,"local medic failed to complete recovery");
        }

        sealed class IncomingFire
        {
            internal int Wounds;
            int rounds,interceptions;
            double expected,variance;

            internal void Record(Laws.Pattern pattern,bool intercepted)
            {
                double p=pattern.Chance;
                rounds++;
                expected+=p;
                variance+=p*(1-p);
                // The pattern describes the intended man. A miss can still hit his neighbour.
                if (intercepted) interceptions++;
            }

            internal double Risk => expected/rounds;
            internal bool Fits => Math.Abs(Wounds-interceptions-expected)<=3*Math.Sqrt(variance);
            public override string ToString() =>
                $"{Wounds} wounds ({interceptions} intercepted), expected {expected:F1} direct in {rounds} rounds";
        }

        static string Combat()
        {
            // A flat strip at the west edge isolates the comparison from terrain,
            // buildings, base healing and unrelated operation forces.
            var vale=CheckTerrain.Flat();
            var at=new Vector2(25,213);
            Skirmish Encounter(float gap,out Section open,out Section dug,bool excavate=true,int seed=0,bool defend=false)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),seed);
                // Otherwise the commander can recall the defenders to their yard during the comparison.
                if (defend) game.StageEncounter(0);
                open=game.StageCheck(1,Role.Line,at);
                dug=game.StageCheck(-1,Role.Line,at+Vector2.right*gap);
                if (excavate) game.Map.Excavate(dug.Destination-Vector2.up*10,dug.Destination+Vector2.up*10,defend ? dug.Side : 0);
                for (int i=0;i<open.People.Length;i++)
                {
                    var offset=Vector2.up*((i-(open.People.Length-1)*.5f)*1.45f);
                    foreach (var s in new[]{open,dug})
                    {
                        var p=s.People[i];
                        p.Position=p.Goal=p.Previous=s.Destination+offset;
                    }
                }
                return game;
            }
            var fight=Encounter(30,out var exposed,out var trench,defend:true);
            var samples=new List<VisibleEnemy>();
            // Keep the starting yard out of sight. Six closer witnesses are
            // screened from the outset, then the observers lose their view too.
            var screened=new Skirmish(vale);
            var center=new Vector2(55,264); // The formation straddles a sector row boundary.
            var opponents=screened.StageCheck(-1,Role.Line,center);
            screened.StageCheck(1,Role.Line,center+Vector2.left*30);
            screened.Map.BlockSite(center+Vector2.left*15,6,8);
            var observers=screened.StageCheck(1,Role.Line,center+Vector2.up*45);
            // Put the edge of the first observer's sight through the opposing formation.
            var splitObserver=observers.People[0];
            splitObserver.Position=center+new Vector2(.6f,.8f)*splitObserver.Sight;
            screened.VisibleEnemies(1,samples);
            Require(samples.Count==opponents.People.Length && Array.TrueForAll(opponents.People,
                p=>p.SightAt(0).Witness?.Team==observers),"a blocked squad masked an observer's clear view");
            Person FirstObserver(Person subject) => screened.Teams(1).Where(team=>!team.Safe && !team.Isolated)
                .SelectMany(team=>team.People).FirstOrDefault(p=>p.Mobile &&
                    new Look(p,screened.Ticks,true).Sees(screened.Map,subject,retainWitness:false));
            foreach (var subject in opponents.People)
                Require(subject.SightAt(0).Witness==FirstObserver(subject) && subject.SightAt(0).LiveWitness==null,
                    "the preview reordered ground witnesses or retained a new contact");
            int witnessed=opponents.People.Count(p=>p.SightAt(0).Witness==splitObserver);
            Require(witnessed>0 && witnessed<opponents.People.Length,"split observer did not divide the formation");
            splitObserver.Position=splitObserver.Previous;
            foreach (var team in screened.Teams(1)) team.HoldFire=true;
            opponents.HoldFire=true;
            screened.Tick();
            Require(Array.TrueForAll(opponents.People,p=>p.SightAt(0).LiveWitness?.Team==observers),
                "the first live sample lost the observers' clear view");
            screened.Map.BlockSite(center+Vector2.up*22,6,8);
            screened.Tick();
            screened.VisibleEnemies(1,samples);
            Require(samples.Count==0 && Array.TrueForAll(opponents.People,p=>p.SightAt(0).LiveWitness==null),
                "lost witness kept contacts visible through a new obstacle");
            // Keep even prone targets in the earlier squad's view, four sectors away.
            var flank=screened.StageCheck(1,Role.Line,center+Vector2.down*96);
            var nearbyObservers=screened.StageCheck(1,Role.Line,center+Vector2.down*35);
            flank.HoldFire=nearbyObservers.HoldFire=true;
            screened.Tick();
            screened.VisibleEnemies(1,samples);
            Require(samples.Count==opponents.People.Length,$"Restored {samples.Count} contacts for {opponents.People.Length} opponents");
            foreach (var subject in opponents.People)
            {
                var first=FirstObserver(subject);
                Require(first?.Team==flank && subject.SightAt(0).LiveWitness==first && subject.SightAt(0).Witness==first,
                    $"Sight at {subject.Position} ({subject.Stance}) expected flank {flank.Id}, direct {first?.Team.Id}, live {subject.SightAt(0).LiveWitness?.Team.Id}, preview {subject.SightAt(0).Witness?.Team.Id}");
            }
            // Use fresh encounters so a remembered sighting cannot extend the next one's range.
            void CheckReach(Role role,float gap,bool visible,bool selected)
            {
                var game=new Skirmish(vale);
                var team=game.StageCheck(1,role,at);
                var other=game.StageCheck(-1,Role.Line,at+Vector2.right*gap);
                other.People.HoldShots();
                bool seen=false,acquired=false;
                for (int i=0;i<2*Production.TicksPerSecond;i++)
                {
                    game.Tick();
                    seen|=team.People[0].Seen.HasValue;
                    acquired|=team.People[0].Target?.Team==other;
                    if (role==Role.Sniper)
                        Require(team.People[1].Target==null && !team.People[1].Seen.HasValue,
                            "marksman's companion gained specialist reach or personal sight");
                }
                Require(seen==visible && acquired==selected,
                    $"{role} at {gap} m: observed {seen}, selected {acquired}");
            }
            foreach (var role in new[]{Role.Line,Role.Scout,Role.Medic,Role.Mortar,Role.Drone}) CheckReach(role,Person.RifleRange-5,true,true);
            CheckReach(Role.Guard,Person.GunRange-5,true,true);
            CheckReach(Role.Sniper,Person.SniperRange-5,true,true);
            foreach (var role in new[]{Role.AFV,Role.Warden,Role.IFV,Role.Tank})
            {
                float reach=Profile.Roster[(int)role].DirectRange;
                CheckReach(role,reach-5,true,true);
                CheckReach(role,reach+7,true,false);
            }
            CheckReach(Role.Sniper,205,true,false);
            CheckReach(Role.Sniper,235,false,false);
            CheckReach(Role.Line,180,false,false);
            fight.VisibleEnemies(1,samples);
            Require(samples.Count==trench.People.Length && fight.Headquarters.Contacts.Count==0,"direct sight depends on radio");
            fight.AdvanceSeconds(40);
            int Hits(Section team)
            {
                int n=0;
                foreach (var p in team.People) n+=p.Injuries;
                return n;
            }
            int losses=Hits(exposed),protectedLosses=Hits(trench);
            // The opening burst decides a single fight. Judge the ground over several.
            const int fights=32;
            for (int seed=1;seed<fights;seed++)
            {
                var again=Encounter(30,out var bare,out var sunk,seed:seed*7919,defend:true);
                again.AdvanceSeconds(40);
                losses+=Hits(bare);
                protectedLosses+=Hits(sunk);
            }
            Require(losses*2>=fights*exposed.People.Length && losses>=2*protectedLosses,
                $"trench comparison {losses} vs {protectedLosses} wounds in {fights} fights");
            var farOpen=new IncomingFire();
            var farDug=new IncomingFire();
            for (int seed=0;seed<fights;seed++)
            {
                var lane=Encounter(60,out var bare,out var sunk,seed:seed*7919,defend:true);
                lane.SmallArmsSample+=(target,pattern,intercepted)=>
                {
                    if (target==bare) farOpen.Record(pattern,intercepted);
                    if (target==sunk) farDug.Record(pattern,intercepted);
                };
                lane.AdvanceSeconds(40);
                Require(sunk.LastOrder==0,"the trench defenders were ordered away from the firing line");
                farOpen.Wounds+=Hits(bare);
                farDug.Wounds+=Hits(sunk);
            }
            // The open line goes prone and the two sides fire different numbers of rounds.
            Require(farOpen.Wounds*2>=fights*exposed.People.Length && farOpen.Wounds>farDug.Wounds &&
                farOpen.Risk>farDug.Risk && farOpen.Fits && farDug.Fits,
                $"60 m trench comparison in {fights} fights: open {farOpen}, dug {farDug}");
            foreach (var p in exposed.People) p.Wound(true);
            fight.Tick();
            fight.VisibleEnemies(1,samples);
            Require(samples.Count==0 && fight.Headquarters.Contacts.Count>0,"reported enemies visible after loss of sight");
            fight.AdvanceSeconds(100);
            Require(!fight.Groups[exposed.Id].Ready && fight.Groups[exposed.Id].Present==0,"dead members counted as available");
            // Five seconds don't decide it: more than half of all the men are still unhurt. After that it goes on.
            int struck=0,opening=0,sustained=0,men=0;
            for (int seed=0;seed<fights;seed++)
            {
                var equal=Encounter(30,out var a,out var b,false,seed*7919);
                equal.AdvanceSeconds(5);
                opening+=Hits(a)+Hits(b);
                struck+=a.People.Count(p=>p.Injuries>0)+b.People.Count(p=>p.Injuries>0);
                equal.AdvanceSeconds(35);
                sustained+=Hits(a)+Hits(b);
                men+=a.People.Length;
            }
            Require(struck<men && (sustained-opening)*2>=men,
                $"equal sections: {struck} of {2*men} men hit and {opening} wounds at 5s, {sustained} at 40s in {fights} fights");
            // Let both squads identify the cluster before the opening burst
            // can pin or kill every thrower. The combat loop chooses the throw.
            var close=Encounter(18,out var attackers,out var defenders);
            // Without an order they would run for the nearest cover first.
            attackers.Accepted.Kind=Intent.Hold;
            foreach (var p in attackers.People) p.NextRound=100;
            foreach (var p in defenders.People) p.NextRound=100;
            bool thrown=false,offCenter=false;
            int last=-1;
            for (int i=0;i<240;i++)
            {
                close.Tick();
                foreach (var g in close.Grenades)
                    if (g.Side>0 && g.Tick!=last)
                    {
                        Require(last<0,"area effect repeated during the team cooldown");
                        last=g.Tick;
                        thrown=true;
                        float nearest=float.MaxValue;
                        foreach (var p in defenders.People) nearest=Mathf.Min(nearest,(p.Position-g.Landing.Ground()).magnitude);
                        offCenter=nearest>.01f;
                    }
            }
            // A scattered throw can land behind the bank or be interrupted.
            // Send one down the open trench to test the reaction on the landing tick.
            var warning=Encounter(18,out var throwers,out var packed);
            throwers.People.HoldShots();
            packed.People.HoldShots();
            warning.LaunchGrenade(throwers.Leader,packed.Leader,packed.Destination);
            while (warning.Ticks<warning.AllGrenades[^1].Lands) warning.Tick();
            bool reacted=packed.People.Any(p=>p.DiveUntil>warning.Ticks || p.FlinchTick==warning.Ticks);
            // A packed trench can have no safe landing. Exercise the full
            // dive separately where neither shoulder is against a wall.
            var clear=Encounter(18,out throwers,out var outside,false);
            throwers.People.HoldShots();
            outside.People.HoldShots();
            clear.LaunchGrenade(throwers.Leader,outside.Leader,outside.Destination);
            bool dived=false;
            for (int i=0;i<=Grenade.Fuse && !dived;i++)
            {
                clear.Tick();
                foreach (var p in outside.People) dived|=p.DiveUntil>clear.Ticks;
            }
            Require(thrown && reacted && dived && offCenter && defenders.Spacing>0,$"area event={thrown}, response={reacted}, dive={dived}, scatter={offCenter}, spacing={defenders.Spacing}");
            var map=new Battlefield(vale);
            var scout=new Section(0,1,Role.Line,"Test",at,-1,map,0).Leader;
            scout.Suppress(at+Vector2.right*25,.58f,0);
            scout.Step(map,1);
            Require(scout.Stance==Stance.Prone && scout.Health==Condition.Fit,"no cover: prone without injury");
            scout.Suppress(at+Vector2.right*25,1,2);
            scout.Accept(map,at+Vector2.right*10,1);
            scout.Step(map,2);
            Require(scout.Position==at && scout.Pinned,"advanced while pinned");
            scout.Accept(map,at-Vector2.right*10,2);
            scout.Step(map,3);
            Require(scout.Position.x<at.x,"pinned scout ignored a withdrawal");
            var carrier=new Section(0,1,Role.AFV,"Carrier",at,-1,map,5).Leader;
            for (int i=1;i<carrier.Team.Durability;i++) carrier.Wound(false);
            Require(carrier.Mobile,"carrier disabled before its last hull point");
            carrier.Wound(false);
            Require(!carrier.Mobile,"carrier survived losing its last hull point");
            var wall=at+Vector2.right*5;
            map.Fence(Works.Sandbags,wall-Vector2.up*5,wall+Vector2.up*5);
            var guard=new Section(0,1,Role.Guard,"Test",at,-1,map,0).Leader;
            guard.Suppress(at+Vector2.right*25,.58f,0);
            for (int i=1;i<65;i++) guard.Step(map,i);
            Require(map.Sheltered(guard.Position) && guard.Stance==Stance.Crouch,"did not take cover behind sandbags");
            VehicleReaction(vale,at);
            return $"open/trench wounds {losses}/{protectedLosses}, equal at 5/40s {opening}/{sustained}, cover, grenade dive, bleed-out";
        }

        static void VehicleReaction(Vale vale,Vector2 at)
        {
            var ahead=at+Vector2.right*32;
            var goal=at+Vector2.right*20;
            var game=new Skirmish(vale);
            var watcher=game.StageCheck(1,Role.Line,at).Leader;
            game.StageCheck(1,Role.IFV,ahead);
            game.StageCheck(-1,Role.Tank,at-Vector2.right*16);
            watcher.NextCheck=0;
            game.Tick();
            Require(!watcher.ArmorAlert(game.Ticks),"friendly or unseen armor caused alarm");
            watcher.Facing=Vector2.left;
            watcher.NextCheck=0;
            game.Tick();
            Require(watcher.ArmorAlert(game.Ticks),"visible hostile armor ignored");

            var map=new Battlefield(vale);
            var p=new Section(0,1,Role.Line,"Test",at,-1,map,0).Leader;
            Sighting Contact(int tick) => new Sighting(99,tick,"Test",ahead,Vector2.left,Role.IFV);
            p.Hear(Contact(0));
            Require(!p.ArmorAlert(60),"late radio report renewed a stale vehicle");
            p.Accept(map,goal,1);
            p.See(Contact(60));
            // Sight-only reactions are staggered across six ticks.
            int next=60;
            while (next<66 && p.Duty!=Duty.SeekingShelter) p.Step(map,next++);
            Require(p.Duty==Duty.SeekingShelter && p.Destination.x<at.x && p.Goal==goal,
                "open advance did not backtrack or lost its order");
            bool resumed=false;
            for (int tick=next;tick<=300;tick++)
            {
                if (tick%12==0) p.See(Contact(tick));
                p.Step(map,tick);
                resumed|=p.Duty==Duty.Moving && p.Destination==goal && p.Position.x>at.x;
            }
            Require(resumed && p.Destination==goal && (p.Duty==Duty.Moving || p.Position==goal),
                "repeated sightings indefinitely interrupted the same move");
            for (int tick=301;tick<=420;tick++)
            {
                if (tick==301 || tick==351)
                {
                    if (tick==351) Require(!p.ArmorAlert(tick),"lost vehicle tracked through fog");
                    p.Suppress(ahead,.12f,tick);
                }
                p.Step(map,tick);
                if (tick<=416) Require(p.Stance==Stance.Prone,"rose between pressure pulses");
            }
            Require(!p.ArmorAlert(420) && p.Stance==Stance.Stand,"vehicle pressure never expired");

            var walker=new Section(2,1,Role.Line,"March",at,-1,map,40).Leader;
            Require(walker.Accept(map,goal,1),"open walk refused");
            walker.Suppress(ahead,.15f,1);
            walker.Step(map,1);
            Require(walker.Stance==Stance.Prone && walker.Goal==goal,"walked upright through fire or lost the move");
            for (int t=2;t<=400;t++) walker.Step(map,t);
            Require((walker.Position-goal).sqrMagnitude<Person.AtPostSquared,"did not resume the walk after fire");

            var medic=new Section(3,1,Role.Medic,"Help",at,-1,map,60).Leader;
            walker.Health=Condition.Injured;
            medic.Assist(map,walker,tick:401);
            medic.Suppress(ahead,.15f,401);
            medic.Step(map,401);
            Require(medic.Stance==Stance.Prone && medic.Walking && walker.Helper==medic,
                "medic failed to crawl towards the casualty under fire");
            for (int t=402;t<=1000 && walker.Health!=Condition.Fit;t++) medic.Step(map,t);
            Require(walker.Health==Condition.Fit,"medic never reached and treated the casualty");

            map=new Battlefield(vale);
            var wall=at+Vector2.right*5;
            map.Fence(Works.Sandbags,wall-Vector2.up*5,wall+Vector2.up*5);
            p=new Section(0,1,Role.Line,"Test",at,-1,map,0).Leader;
            p.Accept(map,at+new Vector2(4,14),1);
            p.Hear(Contact(6));
            next=6;
            while (next<12 && p.Duty!=Duty.SeekingShelter) p.Step(map,next++);
            Require(p.Duty==Duty.SeekingShelter && map.Sheltered(p.Destination) &&
                p.CoveredHere(map,p.Destination,next-1),"ignored usable shelter on a shared sighting");
            p.Team.OrderedStance=Stance.Stand;
            p.Accept(map,at-Vector2.right*10,2);
            p.Suppress(ahead,.1f,next);
            p.Step(map,next);
            Require(p.Duty==Duty.Moving && p.Destination.x<at.x && p.Stance==Stance.Stand,
                "vehicle reaction overrode a withdrawal or manual posture");

            map=new Battlefield(vale);
            var ditch=at+Vector2.right*5;
            map.Excavate(ditch-Vector2.up*6,ditch+Vector2.up*6);
            var flight=new Sighting(101,1,"Lookout",at+Vector2.right*70,Vector2.left,
                Profile.Find(Role.Apache),flightHeight:Laws.LowHeight);
            var squad=new Section(1,1,Role.Line,"Watch",at,-1,map,20);
            foreach (var man in squad.People)
            {
                man.See(flight);
                man.Step(map,1);
            }
            var first=squad.People[0];
            var second=squad.People[1];
            Require(first.Duty==Duty.SeekingShelter && second.Duty==Duty.SeekingShelter &&
                first.Destination!=second.Destination && map.CutWeight(first.Destination)>=Battlefield.TrenchFloor &&
                first.CoveredHere(map,first.Destination,1),"men failed to scatter to screened trench posts under a gunship");
        }

        static string Buildings(Vale vale)
        {
            DistrictModels(vale);
            WindowWatch(vale);
            CloseWatch();
            DoorContest();
            TerraceWatch();
            return HeldHouses(vale);
        }

        // A squad walks in through the door to the window posts, the rest take
        // cover outside while the building is fortified. Hostile
        // fire wears it down and a collapse throws the garrison out hurt;
        // the other side's commander takes buildings near its posts.
        static string HeldHouses(Vale vale)
        {
            // Both ends are open, but the segment clips the far corner beyond
            // the circular scenery obstacle. Check the swept path, not just stops.
            var routes=new Routes();
            var barn=new Structure(0,"Barn","Corner",new Vector2(40,40),31,4,routes,Vector2.one);
            var corner=Vector2.Lerp(barn.Corner(0),barn.Center,.04f);
            var tangent=Vector2.Perpendicular((corner-barn.Center).normalized)*5;
            foreach (var mode in new[]{Travel.Foot,Travel.Wheel})
            {
                Require(routes.Free(corner-tangent,mode) && routes.Free(corner+tangent,mode),"corner fixture endpoints blocked");
                Require(!routes.OpenSegment(corner-tangent,corner+tangent,mode),mode+" crossed a rotated wall");
            }
            var game=new Skirmish(vale);
            Require(game.Structures.Count>=25,"enterable buildings on the map: "+game.Structures.Count);
            foreach (var b in game.Structures)
            {
                Require(game.Map.Routes.Reachable(b.Door,game.Structures[0].Door,Travel.Foot),b.Name+" door cut off");
                for (int i=0;i<4;i++)
                {
                    var point=Vector2.Lerp(b.Corner(i),b.Center,.001f);
                    Require(!game.Map.Routes.Free(point,Travel.Foot) && !game.Map.Routes.Free(point,Travel.Wheel),
                        b.Name+" walkable corner "+i);
                }
                for (int i=0;i<b.Capacity;i++)
                    Require(b.Contains(b.Post(i)) && !b.Contains(b.Window(i)),b.Name+" post "+i+" not inside a window");
            }
            game.AdvanceSeconds(60);
            Require(game.Deploy(Role.Line,out var squad)==null,"squad");
            Structure house=null;
            float best=float.MaxValue;
            foreach (var b in game.Structures)
            {
                float d=(b.Door-squad.Position).sqrMagnitude;
                if (!b.Collapsed && d<best) { best=d; house=b; }
            }
            Require(game.Garrison(squad,house),"hold order");
            Require(squad.Target==house.Id && squad.Pending,"order pending, roof target");
            game.AdvanceSeconds(70);
            Require(house.Side==1 && house.Inside==Mathf.Min(house.Capacity,squad.People.Length),$"{house.Name} holds {house.Inside}/{house.Capacity}");
            Require(squad.Garrison==house.Id && squad.Held>0 && squad.Activity.Contains(house.Name),"garrison reported: "+squad.Activity);
            int outside=0;
            for (int i=0;i<squad.People.Length;i++)
            {
                var p=game.FriendlyMotion(squad,i,1);
                if (house.Contains(p.Position)) Require(p.Pose==Duty.Holding,"posted person not holding: "+p.Pose);
                else { ++outside; Require(game.Map.Routes.Free(p.Position,Travel.Foot),"overflow stuck in a wall"); }
            }
            Require(outside==squad.People.Length-house.Inside,"overflow took cover outside");
            float supplies=game.Supplies;
            Require(game.Refit(house,Works.Fortify).Error==null && game.Supplies==supplies-Structure.Price,"fortify order and price");
            // The garrison fills the windows itself, and nobody carries bags while he shoots.
            void Sandbag()
            {
                var job=game.WorkAt(house.Center);
                for (int t=2*game.WorkSeconds(job)*Production.TicksPerSecond;t>0 && job.Progress<1;t--) game.Tick();
            }
            Sandbag();
            Require(house.Fortification==1,"sandbagged after one visit: "+house.Fortification);
            Require(game.Refit(house,Works.Fortify).Error==null,"second visit");
            Sandbag();
            Require(house.Fortification==Structure.Fortified,"bunkered after two visits: "+house.Fortification);
            // A third visit is only ever a repair. The resident scouts may have
            // traded shots with the garrison by now, so judge it on whole walls.
            float wear=house.Integrity;
            house.Integrity=1;
            Require(game.RefitError(house,Works.Fortify)!=null,"fortification not capped");
            house.Integrity=wear;

            game.Move(squad,house.Door+(house.Door-house.Center).normalized*12);
            game.AdvanceSeconds(30);
            Require(house.Inside==0 && squad.Garrison<0,"squad walked back out");
            foreach (var g in game.Groups)
                for (int i=0;i<g.People.Length;i++)
                    // Another squad may hold a house of its own by now.
                    Require(g!=squad && game.Sections(g.Side)[g.Id] is { Garrison:{ Collapsed:false } } holds && holds.People[i].Inside ||
                        game.Map.Routes.Free(game.FriendlyMotion(g,i,1).Position,Travel.Foot),"someone left inside the walls");

            // Conquest protects the empty 60 m around the yard until the first
            // checkpoint. Town Control sends the resident to hold an actual block.
            var siege=new Skirmish(vale,new MatchRules(BattleMode.TownControl));
            Structure held=null;
            for (int t=0;t<20*360 && held==null;t++)
            {
                siege.Tick();
                foreach (var b in siege.Structures)
                    if (Structure.Enterable(b.Model) && b.Side<0 && b.Inside>=3) held=b;
            }
            if (held==null) Require(false,"resident commander occupied no building: "+
                string.Join(", ",siege.ResidentDesk.Units.Select(g=>$"{g.Call} {g.Activity} at {g.Position}, held {g.Held}")));
            bool Seen()
            {
                foreach (var c in siege.Headquarters.Contacts.Values)
                    if (held.Contains(c.Position,.5f)) return true;
                return false;
            }
            Require(!Seen(),"enemy garrison known without a sighting");
            // Keep the observed garrison in place while the attacking squads approach.
            Require(siege.Refit(held,Works.Fortify).Error!=null && !Seen(),"construction revealed an unseen garrison");
            foreach (var holder in held.Holders)
                if (holder!=null)
                {
                    var team=holder.Team;
                    if (team.NextReport!=int.MaxValue)
                    {
                        // Catch up first so an older roll call still in transit
                        // cannot clear the reservation and send them elsewhere.
                        siege.ResidentDesk.Receive(new RollCall(team,siege.Ticks),siege.Ticks);
                        team.NextReport=int.MaxValue;
                        siege.ResidentDesk.Units[team.Id].Busy=true;
                    }
                    holder.NextRound=siege.Ticks+160;
                }
            int inside=held.Inside;
            for (int i=0;i<2;i++)
            {
                var window=held.Window(i);
                var line=siege.StageCheck(1,Role.Line,window+held.Facing(i)*14);
                foreach (var p in line.People) p.Facing=(window-p.Position).normalized;
            }
            bool spotted=false;
            for (int t=0;t<20*240 && !(spotted && held.Integrity<1);t++)
            {
                siege.Tick();
                spotted|=Seen();
            }
            Require(spotted,"enemy at the windows never reported");
            Require(held.Integrity<1 && held.Inside>0,$"{held.Name} took no fire while held ({held.Inside} inside)");
            // Replay the observed structural damage at the collapse threshold.
            // Changing the stage before damage is pending evicts the holders
            // first, leaving the attackers with no contact to pursue.
            var garrison=new List<Person>();
            foreach (var h in held.Holders)
                if (h!=null && h.Inside) garrison.Add(h);
            held.Integrity=held.PendingDamage=.002f;
            for (int t=0;t<20*20 && !held.Collapsed;t++) siege.Tick();
            Require(held.Collapsed && held.Inside==0,$"{held.Name} standing, {held.Inside} inside");
            BuildingChecks.RuinPlaces(siege.Map,held);
            foreach (var holder in held.Holders) Require(holder==null,"reservation survived collapse");
            foreach (var person in garrison)
                Require(!person.Inside && person.Building!=held && person.Post<0 && person.Lift==0 &&
                    !held.Contains(person.Position) && siege.Map.Routes.Free(person.Position,Travel.Foot),
                    $"{person.Name} at collapse: {person.Position}, inside={person.Inside}, post={person.Post}, building={person.Building?.Name}");
            siege.AdvanceSeconds(5);
            int hurt=0;
            foreach (var person in garrison)
            {
                Require(!person.Inside && person.Building!=held && !held.Contains(person.Position),
                    $"{person.Name} left inside the rubble: {person.Position}, inside={person.Inside}, building={person.Building?.Name}, duty={person.Duty}");
                Require(siege.Map.Routes.Free(person.Position,Travel.Foot),person.Name+" thrown into a wall");
                if (person.Health!=Condition.Fit) ++hurt;
            }
            Require(garrison.Count>0,"collapse fixture never occupied");

            // Close both exits after entry. Recovery must not fall back to
            // the cached doorstep when that cell is no longer walkable.
            var evacuee=game.StageCheck(1,Role.Line,house.Door).Leader;
            evacuee.Previous=evacuee.Position=house.Door;
            Require(evacuee.Hold(game.Map,house,1),"recovery fixture hold");
            evacuee.Step(game.Map,game.Ticks+1);
            Require(evacuee.Inside,"recovery fixture entry");
            var edge=house.Window(evacuee.Post)+house.Facing(evacuee.Post)*1.8f;
            game.Map.Routes.Block(edge,9,Travel.Foot);
            game.Map.Routes.Block(house.Door,2,Travel.Foot);
            evacuee.Eject(game.Map);
            Require(!evacuee.Inside && evacuee.Building==null && evacuee.Post<0 &&
                game.Map.Routes.Free(evacuee.Position,Travel.Foot) && !house.Contains(evacuee.Position),
                "blocked doorstep left evacuee in a wall");
            return $"{house.Name} {house.Capacity} posts, {outside} in cover, bunkered in 2 visits, resident held {held.Name} with {inside}, collapse hurt {hurt}";

        }

        static string DistrictModels(Vale vale)
        {
            var map=new Battlefield(vale);
            int total=0, windows=0, terraces=0;
            foreach (var building in map.Structures)
            {
                if (building.Plan==null) continue;
                Require(map.Routes.Reachable(building.Door,map.Yard,Travel.Foot),building.Name+" door cut off");
                ++total;
            }
            Require(total>0,"Red Salt has no district buildings");
            // Exercise every authored plan, including designs without a lot in this survey.
            var routes=new Routes(vale.Size);
            var names=new List<(string plan,string model)>();
            foreach (string name in new[]{"Farm","Mill","Barn","Hangar"})
            {
                names.Add((name,name));
                if (Structure.DesertHouses.Contains(name)) names.Add((name,"Salt"+name));
            }
            foreach (var plan in Architecture.Plans.buildings)
            {
                Check(plan,plan.name);
                if (Structure.DesertHouses.Contains(plan.name)) Check(plan,"Salt"+plan.name);
            }
            void Check(BuildingPlan plan,string model)
            {
                names.Add((plan.name,model));
                var house=new Structure(names.Count,plan.name,null,new Vector2(20*names.Count,40),0,4,routes);
                var prefab=Resources.Load<GameObject>("Field/Models/"+model);
                Require(prefab && house.CanAdapt && house.Capacity<=32,"invalid district model "+model);
                var parts=new Dictionary<string,MeshFilter>();
                foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
                    parts.Add(filter.name,filter);
                MeshFilter Part(string part)
                {
                    Require(parts.TryGetValue(model+"_"+part,out var f) && f.sharedMesh.vertexCount>0,
                        model+" missing "+part);
                    return f;
                }
                Vector3[] Points(string part)
                {
                    var f=Part(part);
                    var local=prefab.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
                    var v=f.sharedMesh.vertices;
                    for (int k=0;k<v.Length;k++) v[k]=local.MultiplyPoint3x4(v[k]);
                    return v;
                }
                foreach (var part in new[]{"Rooms0","ShellDamaged","Rubble","RoofDamaged","Sandbags","Bunker"})
                    Part(part);
                if (house.TwoStorey) { Part("Upper_Rooms0"); Part("Upper_ShellDamaged"); }
                var glass=Points("Glass");
                var upper=house.TwoStorey ? Points("Upper_Glass") : null;
                int styles=model is "SaltArcade" or "MerchantHouse" ? 3 : 1;
                for (int style=0;style<styles;style++)
                {
                    string prefix=style==0 ? "" : $"Style{style}_";
                    if (model=="SaltArcade") Part(prefix+"Facade");
                    var roof=Points(prefix+"Roof");
                    var triangles=Part(prefix+"Roof").sharedMesh.triangles;
                    if (house.RoofAccess) ConstructionChecks.CheckDeckSupport(house,roof,triangles);
                    float peak=0;
                    foreach (var v in roof) peak=Mathf.Max(peak,v.y);
                    if (plan.flue!=Vector2.zero)
                        Require(ConstructionChecks.Supports(roof,triangles,plan.flue,peak,.2f),
                            model+" smoke missed its chimney");
                    Require(Mathf.Abs(peak-house.Height)<.04f,$"{model} roof {style} peak {peak} vs {house.Height}");
                }
                if (house.RoofAccess)
                    ConstructionChecks.CheckDeckSupport(house,Points("RoofDamaged"),Part("RoofDamaged").sharedMesh.triangles);
                int rooftop=0;
                for (int i=0;i<house.Capacity;i++)
                {
                    int last=house.Steps(i)-1;
                    Require(house.Step(i,0)==house.Doorway && house.Step(i,last)==house.Post(i) &&
                        house.Rise(i,last)==house.Storey(i),plan.name+" disconnected post "+i);
                    if (house.IsRoof(i)) { ++rooftop; continue; }
                    var post=house.ToLocal(house.Post(i));
                    if (plan.sliding && Mathf.Abs(post.x)<house.DoorHalfWidth) continue;
                    // Each real sash has a vertical mullion on its centre line.
                    // Inspect the imported mesh, including FBX axis conversion.
                    var pane=house.ToLocal(house.Post(i)+house.Facing(i)*.51f);
                    var vertices=house.Storey(i)>0 ? upper : glass;
                    bool found=false;
                    foreach (var v in vertices)
                        if (Mathf.Abs(v.x+pane.x)<.09f && Mathf.Abs(v.z-pane.y)<.09f &&
                            v.y>house.Floor+house.Storey(i)+.8f) { found=true; break; }
                    Require(found,$"{model} post {i} faces a blank wall at {pane}");
                    ++windows;
                }
                Require(rooftop==(house.RoofAccess ? 4 : 0),plan.name+" roof access mismatch");
                if (rooftop>0) ++terraces;
            }
            InteriorCuts(names);
            return $"{total} lots, {windows} glazed openings, {terraces} new walkable roof designs";
        }

        static void InteriorCuts(List<(string plan,string model)> names)
        {
            foreach (var (name,asset) in names)
            {
                var model=Resources.Load<GameObject>("Field/Models/"+asset);
                bool two=name=="Farm" || name=="Mill" || Architecture.Find(name)?.upper==true;
                int shells=0;
                // The open houses are built low already. Their stairs and partitions belong to the floor.
                bool open=model.transform.Find(asset+"_Floor");
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                {
                    bool upper=filter.name.Contains("_Upper");
                    bool room=open ? filter.name.EndsWith("_Floor") : filter.name.Contains("_Rooms");
                    if (!room && !(two ? filter.name.EndsWith("_Ground") || filter.name.EndsWith("_Upper") :
                        filter.name==asset)) continue;
                    var source=filter.sharedMesh;
                    Require(source.isReadable && source.subMeshCount==1,"unusable cutaway: "+filter.name);
                    var local=model.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                    var cut=open && room ? UnityEngine.Object.Instantiate(source) : FieldView.CutInterior(source,local,name,upper,room);
                    try
                    {
                        float floor=Structure.FloorFor(name)+(upper ? Structure.Upstairs : 0);
                        float highest=float.NegativeInfinity;
                        var well=Architecture.Stairwell;
                        bool flight=two && room && !upper;
                        var corners=new HashSet<(int,bool,bool)>();
                        var vertices=cut.vertices;
                        foreach (int index in cut.triangles)
                        {
                            var p=local.MultiplyPoint3x4(vertices[index]);
                            if (flight && -p.x>=well.xMin-.012f && -p.x<=well.xMax+.062f &&
                                p.z>=well.yMin-.03f && p.z<=well.yMax+.042f) // The handrail ends two centimetres past the top step.
                            {
                                float rise=Structure.Upstairs/Architecture.Steps;
                                int step=Mathf.RoundToInt((p.y-floor-.0245f)/rise);
                                float mid=well.yMax-(step-.5f)*well.height/Architecture.Steps;
                                if (step>0 && step<=Architecture.Steps && Mathf.Abs(p.y-floor-step*rise-.0245f)<.002f &&
                                    Mathf.Abs(p.z-mid)<.17f) corners.Add((step,-p.x<well.center.x,p.z<mid));
                            }
                            else highest=Mathf.Max(highest,p.y);
                        }
                        Require(!flight || corners.Count==4*Architecture.Steps,$"{filter.name} retained {corners.Count} tread corners");
                        Require(cut.GetIndexCount(0)>0 && highest<=floor+(room?1.06f:.59f) && highest>floor,
                            $"{filter.name} cut height {highest:F2} over floor {floor:F2}");
                        if (!room) ++shells;
                    }
                    finally { UnityEngine.Object.DestroyImmediate(cut); }
                }
                Require(shells==(two?2:1),$"{name}: found {shells} cutaway shells");
            }
        }

        static Vale FarmLayout(int x=210,int z=211)
        {
            var flat=CheckTerrain.Flat();
            flat.props=new[]{new Vale.Prop {model="Farm",x=x,z=z,size=1,radius=3.6f}};
            return flat;
        }

        static void CloseWatch()
        {
            WindowFight(1);
            WindowFight(-1);
        }

        static void WindowFight(int side)
        {
            var flat=FarmLayout();
            var game=new Skirmish(flat);
            var house=game.Map.Structures.Find(b=>b.Model=="Farm");
            var team=game.StageCheck(1,Role.Line,house.Door);
            foreach (var p in team.People)
            {
                p.Position=p.Previous=house.Door;
                Require(p.Hold(game.Map,house,1),"close watch reservation");
            }
            game.AdvanceTicks(210);
            var guard=Array.Find(team.People,p=>p.AtPost && house.Level(p.Post)==0);
            Require(guard!=null,"no close watch at a street window");
            var normal=house.Facing(guard.Post);
            var point=guard.Aperture-normal*.06f;
            Require(!house.Contains(point),"close watch contact was indoors");
            var visitor=game.StageCheck(-1,Role.Line,point);
            var guest=visitor.Leader;
            guest.Position=guest.Previous=point;
            guest.Facing=normal;
            Require(new Look(guard,game.Ticks).Sees(game.Map,guest) &&
                new Look(guest,game.Ticks).Sees(game.Map,guard),"blind strip at wall");
            // Recovery must return a defender to the window. An on-site
            // assignment may still observe the visitor before work pauses.
            guard.Wound(false,game.Ticks);
            guard.ReceiveAid(1);
            Require(guard.Duty==Duty.Holding && guard.CanSetPosture==false,"recovered defender lost the post");
            guard.Duty=Duty.Working;
            Require(new Look(guard,game.Ticks).Sees(game.Map,guest) && !guard.CanShoot,
                "work blocked observation or allowed firing during work");
            guard.Duty=Duty.Holding;
            guard.Acquire(guest,game.Ticks);
            Require(Vector2.Dot(guard.LookFacing,normal)>.95f,"close contact turned the defender into the room");
            guard.Acquire(null,game.Ticks);
            // One against one, and only this one fires, or the other can be hit before he gets to it.
            var shooter=side>0 ? guard : guest;
            foreach (var squad in new[]{ team,visitor })
                squad.People.HoldShots(shooter);
            bool fired=false;
            for (int i=0;i<80 && !fired;++i)
            {
                game.Tick();
                foreach (var shot in game.Shots) fired|=shot.Side==side;
            }
            Require(fired,$"close window encounter: nobody fired from {(side>0 ? "inside" : "outside")}");
        }

        static void Surrender()
        {
            var flat=FarmLayout();
            var game=new Skirmish(flat);
            var town=new Town(game.Map,0);
            Section Place(int side,Vector2 at)
            {
                var team=game.StageCheck(side,Role.Line,at);
                // Isolate the decision and radio round trip from fresh injuries.
                team.People.HoldShots();
                return team;
            }
            var red=Place(-1,town.BlockCenter(0));
            var leader=red.Leader;
            foreach (var p in red.People)
            {
                // Two fit but shaken defenders still contest their street.
                if (p.Slot is 0 or >=3) p.Wound(p.Slot>=3,game.Ticks);
                p.Strain=1;
            }
            game.AdvanceSeconds(3);
            Require(!red.Surrendered && red.BreakingSince<0,"surrender without a witness");
            var blue=Place(1,leader.Position-Vector2.right*8);
            var sample=new List<Person>(blue.People);
            sample.AddRange(red.People);
            town.Sample(sample);
            Require(town.Contested,"surrender fixture outside town");
            foreach (var p in red.People) p.Strain=1;
            for (int i=0;i<15 && red.BreakingSince<0;i++) game.Tick();
            Require(red.BreakingSince>=0 && !red.Safe,"no hesitation before surrender");
            var far=red.People[1];
            far.Position=far.Previous=leader.Position+Vector2.up*30;
            game.AdvanceTicks(6);
            Require(red.BreakingSince<0 && !red.Safe,"distant teammate surrendered remotely");
            far.Position=far.Previous=leader.Position+Vector2.up*2;
            foreach (var p in red.People) p.Strain=1;
            blue.DirectFire(game.Ticks,new Sighting(leader,game.Ticks,"Fire order"));
            int before=0;
            for (int i=0;i<90 && !red.Safe;i++)
            {
                before=game.Rival.Count;
                game.Tick();
            }
            Require(red.Surrendered && red.Safe && !red.Wiped && game.Rival.Count==before-1 &&
                game.Headquarters.WhiteFlags.Count==0,"surrender skipped radio delay or counted a wipe");
            Require(Array.TrueForAll(red.People,p=>!p.Mobile && !p.TravelPending && p.Target==null &&
                p.Health!=Condition.Dead) && Array.TrueForAll(blue.People,p=>p.Target?.Team!=red),
                "surrender left an active participant or caused death");
            town.Sample(sample);
            Require(!town.Contested && town.Claim>0,"surrendered team kept contesting the town");
            Require(blue.ForcedTarget?.Key==leader.Key,"an unseen surrender cancelled a fire order before confirmation");
            int stoodDown=game.Ticks;
            var old=new Sighting(leader.Key,game.Ticks-1,"Delayed",leader.Position,leader.Facing,Role.Line);
            var report=game.ResidentDesk.Units[red.Id];
            for (int i=0;i<150 && (!report.Surrendered || game.Headquarters.WhiteFlags.Count==0);i++) game.Tick();
            Require(report.Surrendered && !report.Ready && report.Activity=="Surrendered" && report.Dead==0 &&
                game.ResidentDesk.Fatalities==0,$"unexpected final report {report.Activity}, {report.Dead} dead");
            Require(game.Headquarters.WhiteFlags.Count==1 && !blue.ForcedTarget.HasValue,
                "confirmed white flag did not release a fire order");
            var flag=game.Headquarters.WhiteFlags[0];
            Require(game.Headquarters.Log.Exists(d=>d.Position==flag.point && d.Urgent &&
                d.At>d.ObservedAt && Math.Abs(d.ObservedAt-stoodDown)<=1),
                "White flag missing its original location or observation time in the radio log");
            game.Headquarters.Receive(old,game.Ticks);
            Require(!game.Headquarters.Contacts.ContainsKey(leader.Key),"delayed sighting restored a surrendered contact");
            var visible=new List<VisibleEnemy>();
            game.VisibleEnemies(1,visible);
            Require(!visible.Exists(v=>v.Key==leader.Key),"surrendered person still visible as a rival");
            game.AdvanceSeconds(9);
            Require(game.Headquarters.WhiteFlags.Count==0 && game.Headquarters.Surrendered(leader.Key),
                "expiring the marker reset surrender");

            // A lost entry also affects a battered but still mobile squad.
            game=new Skirmish(flat);
            var house=game.Map.Structures.Find(b=>b.Model=="Farm");
            var away=(house.Door-house.Center).normalized;
            var guests=Place(-1,house.Door+away*2);
            var hosts=Place(1,house.Door+away*8);
            foreach (var p in hosts.People) p.Facing=-away;
            foreach (var p in guests.People) p.Wound(false,game.Ticks);
            game.AdvanceSeconds(2);
            Require(!guests.Surrendered && !hosts.Surrendered,"ordinary contact triggered surrender");
            guests.Garrison=house;
            foreach (var p in guests.People) Require(p.Hold(game.Map,house,guests.LastOrder),"entry refused");
            guests.FallBack(house,game.Map,game.Ticks);
            guests.LoseEntry(house,game.Ticks);
            game.AdvanceSeconds(3);
            Require(guests.Surrendered && guests.Garrison==null && !hosts.Surrendered &&
                Array.TrueForAll(house.Holders,p=>p==null || p.Team!=guests),"lost entry left hostile reservations");
        }

        static void BreachCredit(Vale flat)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            var house=game.Map.Structures.Find(b=>b.Model=="Farm");
            var home=game.StageCheck(-1,Role.Line,house.Door);
            home.DirectFire(0,hold:true);
            foreach (var p in home.People)
            {
                p.Position=p.Previous=house.Door;
                Require(p.Hold(game.Map,house,1),"resident entry for breach");
            }
            game.AdvanceSeconds(12);
            var guests=game.StageCheck(1,Role.Line,house.Door);
            foreach (var p in guests.People) p.Grenades=0;
            Require(game.Garrison(game.Groups[guests.Id],house),"breach order refused");
            for (int i=0;i<500 && game.BattleEvents.Count==0;i++)
            {
                foreach (var p in home.People) p.Strain=1;
                game.Tick();
            }
            Require(game.BattleEvents.Any(e=>e.Actor.Side==1 && e.Actor.Unit==guests.Id && e.Victim.Side==-1 &&
                e.Victim.Unit==home.Id && e.Building==house.Id && e.Weapon is Weapon.Rifle or Weapon.Machinegun),
                $"door fight lost the shooter or room, forced {house.DoorForced}, {game.BattleEvents.Count} events");
        }

        // A house changes hands when none of those inside can fight any more, and not before. Until then an attack on it can
        // be called off and begun again, and each side hears of it only by radio and only its own part.
        static void DoorContest()
        {
            var flat=FarmLayout();
            BreachCredit(flat);
            DoorFight(flat,0);
            // Reports from successive windows used to send the same squad round the house for three minutes.
            foreach (int seed in new[]{100,107,108,113}) DoorFight(flat,seed);
            // The first man was through the door and his radio still said that nobody was. Another edged along a comrade who
            // stood by the wall for a minute, because so close to the door he only looked out for the fallen.
            foreach (int seed in new[]{29,54}) DoorFight(flat,seed);
        }

        static void DoorFight(Vale flat,int seed)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true),seed);
            var map=game.Map;
            var house=map.Structures.Find(b=>b.Model=="Farm");
            var street=(house.Door-house.Center).normalized;
            // Nobody here has a round to fire. Who falls and when is up to the check, and what it asks holds with any luck.
            // What each squad has left stays in the pack: with nothing at all it would wait for supplies before it goes in.
            var staged=new List<Section>();
            var halted=new Dictionary<Person,int>();
            void Disarm() { foreach (var team in staged) { team.Reserve=1; foreach (var p in team.People) p.Ammo=p.BlastAmmo=p.Grenades=0; } }
            Group Unit(Section team) => game.Desk(team.Side).Units[team.Id];
            void Enter(Section team)
            {
                var unit=Unit(team);
                unit.Busy=false;
                team.NextReport=game.Ticks+1;
                Require(game.Garrison(unit,house),"order for the house refused");
            }
            Section Team(int side,float distance)
            {
                var team=game.StageCheck(side,Role.Line,house.Door+street*distance);
                team.DirectFire(game.Ticks,hold:true);
                staged.Add(team);
                Enter(team);
                return team;
            }
            void Until(Func<bool> done,int seconds,string failure)
            {
                for (int i=0;i<seconds*Production.TicksPerSecond && !done();i++)
                {
                    Disarm();
                    game.Tick();
                    Require(!house.DoorRemains || !Array.Exists(house.Holders,p=>p is { Inside:true } && p.Team.Side!=house.Side && house.Side!=0),
                        "came in through a closed door");
                    // Nobody stops halfway through a room because he sees an enemy he has no round for.
                    foreach (var p in staged.SelectMany(team=>team.People))
                        if (!house.Contested || !p.Inside || !p.Mobile || p.Pinned || !p.OnTheMove || p.Position!=p.Previous) halted.Remove(p);
                        else
                            Require((halted[p]=halted.GetValueOrDefault(p)+1)<10*Production.TicksPerSecond,$"{p.Slot} of side {p.Team.Side} stood in the way for 10 s at {house.ToLocal(p.Position)}, {p.Duty}");
                }
                Require(done(),failure+$" at {game.Ticks}: side {house.Side}, contested {house.Contested}, inside {string.Join(" ",Array.ConvertAll(house.Holders,p=>p==null ? "-" : $"{p.Team.Side}:{p.Post}:{p.Duty}:{(p.Inside ? "in" : "out")}{(p.AtPost ? "+" : "")}{p.IndoorPosition}"))}");
            }
            bool Settled(Section team) => Array.TrueForAll(team.People,p=>!p.Mobile || p.AtPost);
            bool Out(Section team) => Array.TrueForAll(team.People,p=>!p.Inside && p.Building==null);
            void Fell(Person p) { while (p.Mobile) p.Wound(true,game.Ticks); }

            // Who has booked a window from far away does not hold the house. The others get there first.
            var guests=Team(1,120);
            var hosts=Team(-1,4);
            Until(()=>house.Side==-1,20,"a booking from far away kept the others out");
            Require(!house.Contested && Array.TrueForAll(guests.People,p=>p.Post<0),"kept a window in a house that others hold");
            game.Stop(Unit(guests));
            Until(()=>Settled(hosts) && house.Inside==hosts.People.Length,60,"the nearer squad never manned the house");

            // They come to the door, by the way round where they know of the guns in the windows.
            var unit=Unit(guests);
            Enter(guests);
            Until(()=>house.Contested,180,"never came to the door");
            Require(!unit.Entry.Active && house.DoorRemains,"heard of the fight at the door before the radio call");
            guests.NextReport=game.Ticks+1;
            Until(()=>unit.Entry.Active,20,"no word from the closed door");
            Require(unit.Held==0 && unit.Target==house.Id && unit.Entry.At<game.Ticks && unit.Entry is { Joined:false, Holding:false, Open:false },
                "wrong report from the closed door");

            // Called off. The order reaches them by radio, whether they are still at the door or already through it.
            game.Stop(unit);
            Until(()=>!house.Contested && !unit.Entry.Active && Out(guests),40,"the order to stop left a fight in the house");
            Until(()=>Settled(hosts),30,"the guards never went back to their windows");
            Until(()=>unit.Holding,30,"no word that the squad had stopped");
            Require(house.Side==-1 && Array.Exists(hosts.People,p=>p.Mobile),"an attack that was called off took the house");

            // Another squad, against the four who are left. Both sides report the same fight from their own end, and an old
            // report says what was known then.
            for (int able=0,i=0;i<hosts.People.Length;i++) if (hosts.People[i].Mobile && ++able>4) Fell(hosts.People[i]);
            guests=Team(1,30);
            unit=Unit(guests);
            // What each side could say at every moment, and who was in the house. A report is held against its own moment, which
            // lies between two ticks.
            var told=new Dictionary<int,(EntryReport ours,EntryReport theirs)>();
            var within=new HashSet<(int tick,int key)>();
            int heard=game.Ticks;
            EntryReport Say(Section team)
            {
                foreach (var p in team.People) if (new PersonReport(p,game.Ticks).Entry is { Active:true } entry) return entry;
                return default;
            }
            bool Then(int tick,Func<int,bool> so) => told.ContainsKey(tick) && so(tick) || told.ContainsKey(tick-1) && so(tick-1);
            bool True(Section team,EntryReport r) => Then(r.At,tick=>(team==guests ? told[tick].ours : told[tick].theirs) is { Active:true } was &&
                r.Joined==was.Joined && r.Holding==was.Holding && r.Open==was.Open && r.Progress==was.Progress && r.Floor==was.Floor);
            void Listen()
            {
                var (ours,theirs)=told[game.Ticks]=(Say(guests),Say(hosts));
                foreach (var p in guests.People.Concat(hosts.People)) if (p.Inside) within.Add((game.Ticks,p.Key));
                Require(!ours.Active || !theirs.Active || !ours.Holding && theirs.Holding && ours.Joined==theirs.Joined && ours.Open==theirs.Open &&
                    ours.Progress==-theirs.Progress,$"the two sides tell different stories for the same moment: {Words(ours)} and {Words(theirs)}");
                Require(!house.Contested || !Array.Exists(guests.People,p=>p.Post>=0),"an attacker holds a window while the house is fought over");
                foreach (var team in new[]{guests,hosts})
                {
                    var call=new RollCall(team,game.Ticks);
                    // The guards may still have a word left from the attack before.
                    Require(!call.Entry.Active || team==hosts && call.Entry.At<heard || True(team,call.Entry),
                        $"a report from {call.Entry.At} does not say what was so then: {Words(call.Entry)}");
                    Require(call.Held==call.People.Count(r=>r.Building>=0) &&
                        call.People.All(r=>r.At<heard || Then(r.At,tick=>r.Building>=0==within.Contains((tick,r.Key)))),"somebody reported himself inside who was not");
                    Require(team!=guests || !house.Contested || call.People.All(r=>r.Post<0),"an attacker reported a window of his own");
                }
            }
            string Words(EntryReport r) => $"active {r.Active} joined {r.Joined} holding {r.Holding} open {r.Open} progress {r.Progress}";
            Until(()=>
            {
                Listen();
                Require(house.Contested || !Array.Exists(hosts.People,p=>p.Fighting),"a guard left his window with nobody at the door");
                return house.Contested && !house.DoorRemains;
            },60,"the second squad never reached the door");
            // The first man may be through it in the same moment, and then they say so.
            Require(Say(guests) is { Active:true, Holding:false, Open:true } first && first.Joined==Array.Exists(guests.People,p=>p.Inside && p.Mobile),
                "the squad at the open door says: "+Words(Say(guests)));
            int opened=game.Ticks;
            Until(()=>{ Listen(); return unit.Entry.Active && unit.Entry.At>=opened; },20,"no word from the open door");
            Require((unit.Held==0 || unit.Entry.Joined) && unit.Target==house.Id && unit.Entry.At<game.Ticks && True(guests,unit.Entry) &&
                unit.Entry is { Holding:false, Open:true },"wrong report from the open door: "+Words(unit.Entry));
            Until(()=>{ Listen(); return new RollCall(guests,game.Ticks).Entry.Joined && new RollCall(hosts,game.Ticks).Entry.Joined; },30,"nobody met them inside the open door");
            Require(new RollCall(guests,game.Ticks).Entry is { Active:true, Holding:false, Open:true } && new RollCall(hosts,game.Ticks).Entry is { Active:true, Holding:true, Open:true },
                "the reports have the wrong side in the house");
            Until(()=>{ Listen(); return unit.Entry.Joined && unit.Entry.Progress>0; },60,"no word of any way made inside");
            Require(unit.Entry.At<game.Ticks && True(guests,unit.Entry) && unit.Activity==unit.Entry.Status,
                "a late report gave away how things stand now");

            // With nobody left who can fight the house is theirs, each at a window of his own. Whoever was in there and is
            // wounded lies outside within reach, or has tied off his own wound there. The dead stay where they fell.
            foreach (var p in hosts.People) Fell(p);
            Until(()=>!house.Contested && house.Side==1 && Settled(guests),60,"never took over the house");
            Require(Array.TrueForAll(guests.People,p=>p.Inside==p.Mobile) && Array.TrueForAll(hosts.People,p=>p.Health==Condition.Dead ?
                    p.Inside && p.Post<0 : !p.Inside && p.Building==null && map.Routes.Free(p.Position,Travel.Foot)),
                $"lost somebody when the house changed hands: guests {string.Join(" ",Array.ConvertAll(guests.People,p=>$"{p.Health} {(p.Inside ? "in" : "out")}"))}, " +
                $"hosts {string.Join(" ",Array.ConvertAll(hosts.People,p=>$"{p.Health} {house.ToLocal(p.Position)}"))}");

            // The next squad gets in against the three who are left. Half of them down, and the rest go back out together. The
            // order is gone with that, and they do not try again by themselves.
            for (int able=0,i=0;i<guests.People.Length;i++) if (guests.People[i].Mobile && ++able>3) Fell(guests.People[i]);
            var late=Team(-1,30);
            Until(()=>
            {
                // The guards keep their heads down so long.
                foreach (var p in guests.People) p.Suppress(p.Aperture+street*36,.42f,game.Ticks);
                return Array.Exists(late.People,p=>p.Inside) && house.Raid.Men.Count>=3;
            },180,"the next squad never got in");
            foreach (var p in house.Raid.Men.OrderBy(p=>p.Inside).Take(3).ToArray()) Fell(p);
            Until(()=>!house.Contested && Out(late),30,"a beaten squad stayed in the house or on its doorstep");
            Require(late.Garrison==null && late.Reply==OrderReply.Refused && house.Side==1,
                $"a beaten squad kept its order: {late.Garrison?.Name}, {late.Reply}, house of {house.Side}");
            for (int i=0;i<200;i++) { Disarm(); game.Tick(); Require(!house.Contested,"a beaten squad came back by itself"); }
            // On the way one of them may stop for a comrade who fell there.
            Require(Array.TrueForAll(late.People,p=>!p.Mobile || !house.BesideDoor(p.Goal)),$"a beaten squad stayed on the doorstep: {string.Join(" ",Array.ConvertAll(late.People,p=>$"{house.ToLocal(p.Position)}{p.Duty}{p.Health}"))}");

            // A new order brings them back.
            Enter(late);
            Until(()=>house.Contested,60,"a new order did not bring them back");
            game.Stop(Unit(late));
            Until(()=>!house.Contested && Out(late),40,"the order to stop left a fight in the house");

            // The house falls down in the middle of the next fight, with a whole squad at the door.
            var last=Team(-1,30);
            Until(()=>Unit(last).Entry.Active,60,"no word from the door before the collapse");
            Require(house.Contested,"the fight was over before the collapse");
            house.Integrity=0;
            for (int i=0;i<120;i++) { Disarm(); game.Tick(); }
            Require(!house.Contested && house.Inside==0 && !unit.Entry.Active && unit.Target<0 && Out(guests) && Out(last),
                "a fallen house kept its fight");
        }

        static void TerraceWatch()
        {
            var flat=FarmLayout(312,313);
            var map=new Battlefield(flat);
            var house=map.Structures.Find(b=>b.HasTerrace);
            Require(house!=null && house.RoofAccess,"no accessible terrace");
            var p=new Section(0,1,Role.Sniper,"Lookout",house.Door,-1,map,10).Leader;
            Require(p.Hold(map,house,1) && house.IsRoof(p.Post),"lookout missed the open roof");
            var outward=house.Facing(p.Post);
            var far=house.Window(p.Post)+outward*(p.Sight+22);
            var visitor=new Section(1,-1,Role.Line,"Visitor",house.Door+outward*20,-1,map,30).Leader;
            visitor.Facing=-outward;
            int tick=0;
            var door=new FieldView.DoorMotion();
            bool crossed=false, climbed=false;
            void Entrance()
            {
                door.Pass(house,new Motion(p,1,tick));
                door.Step(tick*Skirmish.Step,Skirmish.Step);
                float open=door.Open;
                crossed|=open>.95f;
                door.Step(tick*Skirmish.Step,0);
                Require(door.Open==open,"door moved while paused");
                if (p.CrossingDoor && !house.Contains(p.Position))
                    Require(new Look(visitor,tick,true).Sees(map,p),"lost a visitor still outside the door");
                else if (p.Inside && !p.AtPost && !p.OnDeck)
                    Require(!new Look(visitor,tick,true).Sees(map,p),"spotted a walker at an unoccupied window");
            }
            while (++tick<500 && !p.AtPost)
            {
                var lift=p.Lift;
                var start=p.Position;
                p.Step(map,tick);
                if (p.Inside) Require((p.Position-start).sqrMagnitude+Mathf.Pow(p.Lift-lift,2)<=
                    Mathf.Pow(p.Team.Stats.Speed*.62f*Skirmish.Step+.0001f,2),"stair movement exceeded one stride");
                Require(Mathf.Abs(p.Lift-lift)<.2f,"jump between floors");
                Entrance();
                climbed|=p.Lift>Structure.Upstairs && p.Lift<p.Building.RoofLevel;
                if (p.Lift>Structure.Upstairs && p.Lift<p.Building.RoofLevel)
                    Require(FieldHud.Status(new PersonReport(p,tick))=="Stairs","reported the roof before reaching it");
            }
            Require(crossed && door.Open==0 && climbed && p.AtPost && !p.CrossingDoor && p.Lift==p.Building.RoofLevel,
                "lookout failed to use door and both flights");
            for (int i=0;i<16;i++) p.Step(map,++tick);
            var look=new Look(p,tick);
            Require(look.Sees(map,far,1.6f) && !look.Sees(map,house.Center-outward*30,1.6f),
                "lookout missed the clear approach or saw behind the building");
            // On one knee behind the parapet he fires at whoever is out there. For a man below the wall he has to stand.
            void Mark(float away,Stance stance)
            {
                visitor.Position=visitor.Previous=house.PortOrigin(p.Post)+outward*away;
                (p.Target,p.LookUntil)=(visitor,tick+10);
                p.Step(map,++tick);
                var muzzle=p.Aperture.World(house.DeckHeight(map)+house.PortHeight(p.Post,p.Stance));
                var chest=visitor.Position.World(map.Natural(visitor.Position)+Skirmish.TorsoHeight(true,visitor.Stance));
                Require(p.Stance==stance && !ShotPath.Crosses(map,house,muzzle,chest),
                    $"{p.Stance} on the roof for a man at {away} m");
            }
            Mark(40,Stance.Crouch);
            Mark(6,Stance.Stand);
            Mark(40,Stance.Crouch);
            p.DropContact(tick);
            visitor.Position=visitor.Previous=house.Door+outward*20;
            map.BlockSite(Vector2.Lerp(p.Aperture,far,.5f),2,12);
            Require(!look.Sees(map,far,1.6f),"elevated watch ignored a new obstruction");
            // A near miss puts him down once. He comes up when it no longer presses him and stays up.
            p.Strain=.4f;
            p.Suppress(far,Laws.Startle,tick);
            int rose=0, turns=0;
            bool low=true;
            for (int i=1;i<=80;i++)
            {
                p.Strain=Laws.RecoverStrain(p.Strain,Skirmish.Step);
                p.Cover(++tick);
                if (i==1) Require(p.Ducked && !p.Exposed,"a near miss left the lookout up");
                if (low && !p.Ducked) rose=i;
                if (low!=p.Ducked) ++turns;
                low=p.Ducked;
            }
            Require(turns==1 && !p.Ducked && rose*Skirmish.Step>=Laws.PressedSeconds(.4f),
                $"the lookout went up and down {turns} times after one near miss, up after {rose} ticks");
            p.Strain=.85f;
            p.Cover(++tick);
            Require(p.Ducked && !p.Exposed,"pinned lookout exposed");
            p.Strain=0;
            var behind=house.Center-outward*32;
            int old=p.Post;
            for (int i=0;i<200 && (!p.AtPost || p.Post==old);i++)
            {
                p.Hear(new Sighting(visitor.Key,++tick,"Visitor",behind,outward,Role.Line));
                p.Step(map,tick);
                Entrance();
                Require(door.Open==0 && !p.CrossingDoor && p.Inside && house.Holders[p.Post]==p,"relief opened the door or lost its room");
            }
            Require(p.AtPost && Vector2.Dot(house.Facing(p.Post),outward)<-.9f,"ignored sustained reports from the blind side");
            Require(p.Accept(map,house.Door+Vector2.down*4,2),"exit order refused");
            crossed=false;
            while (p.Inside && ++tick<1300)
            {
                p.Step(map,tick);
                Entrance();
            }
            for (int i=0;i<30;i++) { ++tick; Entrance(); }
            Require(crossed && door.Open==0 && !p.Inside && !p.CrossingDoor && p.Lift==0,"roof exit missed the door or left it open");
            house.Integrity=.2f;
            int count=0;
            for (int i=0;i<house.Holders.Length;i++)
                if (house.Available(i))
                {
                    ++count;
                    Require(!house.IsRoof(i),"ruined terrace still offers posts");
                }
            Require(count==house.Capacity && !house.RoofAccess,"damaged capacity disagrees with openings");

            // Send two squads together. Walk their routes without body separation
            // so a shared destination can't be disguised by a last-second push.
            var arrivals=new List<Person>();
            for (int i=0;i<2;i++)
            {
                var squad=new Section(2+i,1,Role.Line,"Relief",house.Door+Vector2.down*(10+i*6),-1,map,40+i*10)
                    { Garrison=house, LastOrder=1 };
                arrivals.AddRange(squad.People);
                foreach (var member in squad.People) Require(member.Hold(map,house,squad.LastOrder),"relief refused");
            }
            var waiting=arrivals.FindAll(m=>m.Post<0);
            Require(waiting.Count==arrivals.Count-count && waiting.Count>1 && waiting[0].Team!=waiting[^1].Team &&
                waiting.TrueForAll(m=>m.Walking),
                "missing overflow from both squads");
            void WalkWhile(Predicate<Person> pending)
            {
                for (int i=0;i<30*Production.TicksPerSecond && waiting.Exists(pending);i++)
                {
                    map.Routes.NewTick(++tick);
                    foreach (var member in arrivals) member.Step(map,tick);
                }
            }
            WalkWhile(m=>m.Walking);
            foreach (var member in waiting)
            {
                var spot=member.Position;
                Require(!member.TravelPending && spot==member.Destination && !member.WaitingAtDoor(map) && map.Routes.Free(spot,Travel.Foot),
                    "overflow blocked the entrance or stopped short");
                foreach (var other in waiting)
                    if (member.Key<other.Key)
                        Require((spot-other.Position).sqrMagnitude>=Battlefield.SlotGapSquared,
                            $"overflow converged at {spot} and {other.Position}");
            }
            house.Integrity=1;
            Require(house.RoofAccess && house.Available(old),"repair failed to restore the terrace");
            WalkWhile(m=>!m.Inside);
            Require(waiting.TrueForAll(m=>m.Inside && house.Holders[m.Post]==m),"repair left relief outside");

            // Both sides of the facade fall in one sight cell. Check each ray both ways.
            var face=house.ToWorld(new Vector2(0,-house.Half.y));
            var front=(face-house.Center).normalized;
            var step=face+front*.05f;
            bool SightBothWays(Vector2 a,Vector2 b,bool clear) =>
                map.ClearSight(a,1.6f,b,1.6f)==clear && map.ClearSight(b,1.6f,a,1.6f)==clear;
            Require(SightBothWays(house.Door,step,true) && SightBothWays(house.Door,face-front*.05f,false) &&
                SightBothWays(house.Center-front*32,step,false),"incorrect sight across the door threshold");
            var corner=house.Corner(0);
            var across=new Vector2(.075f,.075f);
            var beside=corner+new Vector2(.025f,-.025f);
            var through=corner-new Vector2(.025f,-.025f);
            Require(SightBothWays(beside-across,beside+across,true) && SightBothWays(through-across,through+across,false),
                "the corner blocked a passing glance or exposed the room");
            map.BlockSite(step,.2f,2);
            Require(SightBothWays(house.Door,step,false),"the doorway hid a solid obstruction in its cell");
        }

        static void WindowWatch(Vale vale)
        {
            var map=new Battlefield(vale);
            var house=map.Structures.Find(b=>b.Model=="Farm" || b.Model=="Mill");
            Require(house!=null,"watch fixture needs a two-storey building");
            var squad=new Section(0,1,Role.Line,"Watch",house.Door,-1,map,10);
            int tick=0;
            foreach (var p in squad.People)
            {
                p.Position=p.Previous=house.Door;
                Require(p.Hold(map,house,1),"window reservation");
                // Those who are already in walk on while the next one comes to the door.
                for (int i=0;i<11;i++)
                {
                    ++tick;
                    foreach (var q in squad.People) if (q.Building==house) q.Step(map,tick);
                }
            }
            int sides=0;
            foreach (var p in squad.People)
            {
                bool first=true;
                foreach (var q in squad.People)
                    if (q.Key<p.Key && Vector2.Dot(house.Facing(p.Post),house.Facing(q.Post))>.95f) first=false;
                if (first) ++sides;
            }
            Require(sides==4,"squad left a side unwatched");
            while (!Array.TrueForAll(squad.People,p=>p.AtPost))
            {
                Require(++tick<400,"squad did not get to its windows");
                foreach (var p in squad.People) p.Step(map,tick);
            }
            var scout=squad.Leader;
            int changed=0, start=++tick;
            float left=0,right=0;
            Vector2 settled=default;
            for (;tick<start+1050;tick++)
            {
                if (tick==start)
                {
                    var wall=house.Facing(scout.Post);
                    var contact=house.Window(scout.Post)+(wall+Vector2.Perpendicular(wall))*12;
                    scout.See(new Sighting(500,tick,"Watch",contact,-wall,Role.Line));
                }
                int walking=0;
                foreach (var p in squad.People)
                {
                    int old=p.Post;
                    var from=p.Position;
                    p.Step(map,tick);
                    Require(p.Inside && house.Holders[p.Post]==p,"lost window reservation");
                    Require((p.Position-from).sqrMagnitude<.04f,"jump between posts");
                    if (!p.AtPost) ++walking;
                    if (old!=p.Post && Vector2.Dot(house.Facing(old),house.Facing(p.Post))<.5f) ++changed;
                }
                Require(walking<=1,"several sentries patrolling together");
                if (tick==start+30)
                {
                    Require(walking==0,"left a window during a fresh sighting");
                    Require(Mathf.Abs(Vector2.SignedAngle(house.Facing(scout.Post),scout.Facing)-45)<1,
                        $"observer ignored a recent sighting: {Vector2.SignedAngle(house.Facing(scout.Post),scout.Facing)}");
                }
                if (scout.AtPost)
                {
                    // In the quiet his eyes go from corner to corner and his body keeps still.
                    var look=new Motion(scout,1,tick,forView:true).StreetLook.Ground();
                    float angle=look==Vector2.zero ? 0 : Vector2.SignedAngle(house.Facing(scout.Post),look);
                    left=Mathf.Min(left,angle);
                    right=Mathf.Max(right,angle);
                    if (tick>start+400 && settled!=Vector2.zero) Require(scout.Facing==settled,"a quiet lookout swung his body");
                    settled=tick>start+400 ? scout.Facing : Vector2.zero;
                }
            }
            Require(changed==0 && left< -15 && right>15,"left a covered approach or stopped looking out");
            // A hard impact interrupts an exposed guard even before steady pressure pins them.
            var sentry=squad.People.First(p=>house.HasSill(p.Post));
            var attack=house.Window(sentry.Post)+house.Facing(sentry.Post)*30;
            int struck=sentry.Post;
            sentry.Suppress(attack,.42f,tick);
            sentry.Cover(tick);
            Require(sentry.Ducked && !sentry.Exposed && !sentry.Pinned && sentry.Post==struck,
                "near miss did not put the sentry below the sill");
            for (int i=0;i<120;i++)
            {
                ++tick;
                foreach (var p in squad.People)
                {
                    p.Step(map,tick);
                    p.Cover(tick);
                    Require(p.Target==null && !p.HasNews(tick) && house.Holders[p.Post]==p,
                        "warning revealed a target or dropped the window claim");
                }
            }
        }

        static string Movement(Vale vale)
        {
            var game=new Skirmish(vale);
            game.AdvanceSeconds(15);
            Require(game.Deploy(Role.Line,out var team)==null,"squad recruitment");
            var roads=game.Map.Routes;
            var target=vale.home+new Vector2(86,6);
            Require(roads.NearestReachable(game.Map.Yard,target,Travel.Foot,out var goal,8) &&
                game.Move(team,goal),"no march out of camp");
            var path=new List<Vector2>();
            var truck=game.Groups[2].Position;
            Require(roads.NearestReachable(truck,target,Travel.Wheel,out var road,8) &&
                roads.Plan(truck,road,Travel.Wheel,path),"no vehicle route east of camp");
            var prev=truck;
            foreach (var point in path)
            {
                Require(roads.OpenSegment(prev,point,Travel.Wheel),"route through an obstacle");
                prev=point;
            }
            int stops=0;
            string stalls="";
            float variation=0;
            var started=new HashSet<int>();
            var moving=new bool[team.People.Length];
            for(int n=0;n<180;++n)
            {
                game.Tick();
                for(int i=0;i<moving.Length;++i)
                    if (!moving[i] && game.FriendlyMotion(team,i,1).Speed>.1f)
                    {
                        started.Add(n);
                        moving[i]=true;
                    }
                if(n<40) continue;
                var a=game.FriendlyMotion(team,0,0);
                var b=game.FriendlyMotion(team,0,1);
                if((a.Position-b.Position).sqrMagnitude<.00001f)
                {
                    ++stops;
                    var lead=game.Teams(1)[team.Id].Leader;
                    stalls+=$" {n}:{lead.Duty}/{lead.Walking}/{lead.Stance}";
                }
                Require((game.FriendlyMotion(team,0,.5f).Position-(a.Position+b.Position)*.5f).sqrMagnitude<.00001f,"interpolation");
                SamplePace(b.Speed);
            }
            // Follow the formation across the desert. Count differences in
            // walking pace, never a straggler catching a stopped teammate.
            void SamplePace(float lead)
            {
                float slow=lead,fast=lead;
                for(int i=1;i<team.Stats.Members;i++)
                {
                    float pace=game.FriendlyMotion(team,i,1).Speed;
                    slow=Mathf.Min(slow,pace);
                    fast=Mathf.Max(fast,pace);
                }
                if (slow>1) variation=Mathf.Max(variation,fast-slow);
            }
            for (int n=0;n<1500;++n)
            {
                game.Tick();
                var lead=game.FriendlyMotion(team,0,1);
                if ((lead.Position-goal).sqrMagnitude>100) SamplePace(lead.Speed);
                for(int i=0;i<moving.Length;++i)
                {
                    var p=game.FriendlyMotion(team,i,1).Position;
                    Require(game.Map.Routes.Free(p,Travel.Foot),"member left the walkable surface");
                }
            }
            Require(Array.TrueForAll(moving,m=>m) && started.Count*2>=moving.Length && variation>.85f && stops<4,$"lockstep pace or stalls: {started.Count} / {variation} / {stops}{stalls}");
            for(int i=0;i<moving.Length;++i)
            {
                var p=game.FriendlyMotion(team,i,1).Position;
                Require((p-goal).sqrMagnitude<9*9,"member stranded: "+i+" at "+p);
            }
            roads=new Routes();
            roads.Block(new Vector2(4.5f,5.5f),.8f,Travel.Foot);
            Require(!roads.OpenSegment(new Vector2(3,5),new Vector2(6,5),Travel.Foot),"thin obstacle");
            Require(!roads.OpenSegment(new Vector2(3.5f,5.5f),new Vector2(4.5f,6.5f),Travel.Foot),"closed corner");
            // Split one previously open block into 16 isolated islands. The
            // eastern edge still joins the road in the neighbouring block.
            var edge=new Vector2(15.5f,15.5f);
            var adjacent=edge+Vector2.right;
            Require(roads.Reachable(edge,adjacent,Travel.Foot),"open block disconnected");
            for (int z=8;z<16;++z)
            for (int x=8;x<16;++x)
                if ((x&z&1)==0) roads.Block(new Vector2(x+.5f,z+.5f),.1f,Travel.Foot);
            Require(roads.Reachable(edge,adjacent,Travel.Foot) &&
                !roads.Reachable(edge-Vector2.one*2,adjacent,Travel.Foot),"split block lost a link or joined isolated pieces");
            return $"desert route {path.Count} legs, {moving.Length} walkers / {started.Count} separate starts, {stops}/140 stationary ticks";
        }

        static void Clearing()
        {
            var vale=Vale.Load();
            var at=vale.home+new Vector2(12.5f,-1.5f);
            var props=new List<Vale.Prop>(vale.props);
            foreach (var model in new[]{"Birch0","Tuft","Hawthorn0","Hedge0","SplitRail"})
                props.Add(new Vale.Prop { model=model,x=at.x,z=at.y,size=1 });
            vale.props=props.ToArray();
            var game=new Skirmish(vale);
            var map=game.Map;
            var a=at-Vector2.right*3;
            var b=at+Vector2.right*3;
            bool Visible() => map.ClearView(a,1.5f,b,1.5f);
            Require(!Visible() && map.Rail(at) && !map.Routes.Free(at,Travel.Foot),"missing scenery obstacles");
            Require(game.CheckWork(Works.Trench,a,b)==null && map.Cleared.Count==0,"preview cleared or rejected trees");
            Require(game.Commission(Works.Trench,a,b)==null,"commission through vegetation");
            game.Cancel(game.WorksInProgress[0]);
            Require(!Visible() && map.Cleared.Count==0,"cancelled order changed the landscape");
            game.AdvanceSeconds(3);
            Require(game.Commission(Works.Trench,a,b)==null,"reissue clearing order");
            for (int i=0;i<1200 && map.Cleared.Count==0;i++) game.Tick();
            Require(map.Cleared.FindAll(e=>e.prop.Point==at).Count==5 && !map.Rail(at) && Visible() &&
                map.Routes.Free(at,Travel.Foot),"clearing failed to update scenery, visibility or foot access");
            var survey=game.Resident.PlanningMap;
            Require(survey.Rail(at) && survey.Routes.Buildable(at) && !survey.ClearView(a,1.5f,b,1.5f) &&
                !survey.Routes.Free(at,Travel.Foot),"clearing leaked into the planning survey");
            var other=new Battlefield(vale);
            Require(other.Rail(at) && !other.Routes.Free(at,Travel.Foot),"clearing leaked into a new match");
            other.BlockSite(at,1);
            var building=new Assignment { Type=Works.Bunkhouse,Start=at,Yaw=37 };
            other.ClearGrowth(building,1);
            int cleared=other.Cleared.Count;
            other.ClearGrowth(building,1);
            Require(other.Cleared.Count==cleared,"same growth cleared twice in one tick");
            foreach (var e in other.Cleared)
            {
                Require(Mathf.Abs(e.direction.sqrMagnitude-1)<.001f,"invalid scenery fall direction");
                if (e.prop.model=="SplitRail" && e.prop.Point==at)
                    Require(Mathf.Abs(e.direction.x)<.001f,"rail fell along its length");
            }
            Require(!other.Routes.Buildable(at) && !other.Routes.Free(at,Travel.Wheel),"clearing erased permanent obstacles");
            Flattening(vale,at);
        }

        // A tank opens the way and leaves debris. Works still have to clear that debris once.
        static void Flattening(Vale vale,Vector2 at)
        {
            var map=new Battlefield(vale);
            var site=new Assignment { Type=Works.Bunkhouse,Start=at,Yaw=37 };
            var here=System.Array.FindAll(vale.props,p=>p.Point==at);
            foreach (var prop in here)
                Require(map.Flatten(prop,Vector2.up,0,1)==(prop.model is "Hawthorn0" or "Hedge0" or "SplitRail") &&
                    !map.Flatten(prop,Vector2.up,0,2),$"{prop.model} did not go flat exactly once");
            Require(map.Cleared.Count==3 && !map.Rail(at),"a flattened fence still stands");
            map.ClearGrowth(site,3);
            Require(map.Cleared.FindAll(c=>c.prop.Point==at && !c.flat).Count==5,"works left debris behind");

            foreach (var model in new[]{"CourtWall","YardWall"})
            {
                var wall=System.Array.Find(vale.props,p=>p.variety==model);
                var (middle,half)=Battlefield.Run(wall);
                var along=half.normalized;
                var across=Vector2.Perpendicular(along);
                // Across the low run and across the high part, one metre up.
                bool Open(Vector2 p) => map.ClearWalls((p-across).World(map.Natural(p)+.8f),(p+across).World(map.Natural(p)+.8f));
                var high=middle-half-along*.8f;
                Require(half.magnitude>.6f && !Open(middle) && !Open(high),$"{model} has no low run to break");
                Require(map.Flatten(wall,across,0,4) && !map.Flatten(wall,across,0,5),$"{model} did not break exactly once");
                Require(Open(middle) && !Open(high),$"{model} broke in the wrong place");
                Require(map.Routes.Free(middle+along*(half.magnitude-.2f),Travel.Foot),$"{model} still blocks the way on foot");
            }

            var a=at+Vector2.right*20;
            var b=a+Vector2.right*12;
            map.Fence(Works.Sandbags,a,b);
            map.FlattenWall(map.Defences.Count-1,(a+b)*.5f,1.8f,Vector2.up);
            Require(map.Spills.Count==1 && map.Defences.Count==2 && map.Defences[0].b==map.Spills[0].a && map.Defences[1].a==map.Spills[0].b,
                "burst bags do not fill the gap in the wall");
            map.ClearGrowth(new Assignment { Type=Works.Bunkhouse,Start=(a+b)*.5f,Yaw=0 },6);
            Require(map.Spills.Count==0 && map.ClearedSpills==1,"works left burst bags behind");
        }

        // Leaves hide a man from whoever stands away from them. They stop nothing.
        static string Hedges()
        {
            var vale=CheckTerrain.Flat();
            var middle=new Vector2(150.5f,166f);
            Vale.Prop Hedge(float x) => new() { model="Hedge0",x=x,z=middle.y,size=1 };
            // Two sections of one row, end to end along the ground.
            vale.props=new[]{ Hedge(middle.x),Hedge(middle.x+4) };
            var game=vale.Duel();
            var map=game.Map;
            var back=Vector2.up*1.5f;
            var far=middle+Vector2.down*40;
            var watcher=game.StageCheck(1,Role.Line,far).Leader;
            var hidden=game.StageCheck(-1,Role.Line,middle+back).Leader;
            float eye=Laws.StandingEye, knee=Laws.KneelingEye+Laws.EyeToCrown, open=Laws.Eye.Clear*Laws.OnKnee;
            watcher.Position=watcher.Previous=far;
            watcher.Change=new(watcher.Stance=Stance.Stand);
            hidden.Change=new(hidden.Stance=Stance.Crouch);
            bool Seen(float x)
            {
                hidden.Position=hidden.Previous=new Vector2(x,middle.y)+back;
                return new Look(watcher,game.Ticks,true).Sees(map,hidden,false);
            }
            bool Planned(float x) => map.ClearSight(far,eye,new Vector2(x,middle.y)+back,knee,
                survey:new Battlefield.SurveyMask(map),smoke:false,reach:open);
            float ahead=middle.x, seam=middle.x+2, next=middle.x+3;
            Require(!Seen(ahead) && !Seen(next) && !Planned(ahead),"a squad crouched behind a hedge is seen across 40 m");
            Require(new Look(hidden,game.Ticks,true).Sees(map,watcher,false),"the man at the hedge cannot see out through it");
            Require(map.ClearView(far,eye,new Vector2(ahead,middle.y)+back,knee),"leaves stop what a wall stops");
            Require(map.LeafShare(far,eye,new Vector2(ahead,middle.y)+back,knee)<.5f,"a man behind leaves is found as soon as one in the open");
            Require(map.Flatten(vale.props[0],Vector2.up,0,1),"the hedge did not go flat");
            Require(Seen(ahead) && Planned(ahead),"a flattened hedge still hides");
            Require(!Seen(seam) && !Seen(next),"flattening one section opened the one beside it");

            // A long row, and a squad ordered to attack men well behind it goes nearer until it can make them out.
            vale.props=Enumerable.Range(-7,15).Select(i => Hedge(middle.x+4*i)).ToArray();
            game=vale.Duel();
            foreach (var other in game.Teams(1)) other.HoldFire=true;
            var (team,unit)=game.Stage(1,Role.Line,middle+Vector2.down*90);
            var enemy=game.StageQuiet(-1,Role.Line,middle+Vector2.up*6);
            game.StageQuiet(1,Role.Line,middle+new Vector2(35,20));
            var mark=enemy.Leader;
            Require(game.AdvanceUntil(20*Production.TicksPerSecond,() => game.Desk(1).Contacts.ContainsKey(mark.Key)),"nobody reported the men behind the row");
            var order=new BattleOrder(Request.ForceTarget,value:mark.Key){Teams=new(){unit},Flag=true};
            var answer=order.Apply(game);
            Require(answer.Directed==1,"an attack over a hedge was refused: "+answer.Error);
            Require(game.AdvanceUntil(60*Production.TicksPerSecond,() => team.People.Any(p => p.Target?.Team==enemy && p.FireUntil>game.Ticks)),
                "ordered to attack men behind a hedge, they never found a place to fire from");
            return "crouched behind a hedge at 40 m: unseen, sees out; an attack goes nearer";
        }

        static string LocalCrews()
        {
            var game=CheckTerrain.Flat().Duel();
            game.StageEncounter(0);
            var map=game.Map;
            var center=new Vector2(400,320);
            var idle=game.Stage(1,Role.Line,center-Vector2.right*12).group;
            var small=game.Stage(1,Role.Engineer,center-Vector2.right*45).group;
            var site=new Site{Type=Works.ForwardBase,Side=1,Position=center};
            var front=map.Outward(1,center);
            Require(Vector2.Dot(game.YardApproach(idle,site)-center,front)>0,"approached the rear of the base");
            var at=center-Vector2.up*35;
            game.Desk(1).Receive(new Sighting(-1,game.Ticks,"Check",at,default,Role.Line),game.Ticks);
            Require(Vector2.Dot(game.YardApproach(idle,site)-center,at-center)>0,"ignored reported fire at the base");
            int queued=game.Company.Queue.Count;
            float supplies=game.Company.Supplies;
            game.Complete(new Assignment{Type=Works.Outpost,Side=1,Start=center,End=center});
            Require(idle.Target==map.Structures[^1].Id && small.Target<0 && game.Company.Queue.Count==queued &&
                game.Company.Supplies==supplies,"outpost missed nearest idle squad or paid for a crew");
            game.Move(idle,center-Vector2.right*80);
            game.AdvanceTicks(60);
            Require(idle.Target<0 && small.Target<0,"outpost reclaimed a redirected team");

            var post=map.Structures[^1];
            var truck=game.Stage(1,Role.Hauler,center+Vector2.right*50).group;
            var (riders,crew)=game.Stage(1,Role.Guard,truck.Position+Vector2.right*9);
            Require(game.Board(crew,truck)==null && game.Wait(()=>crew.Riding==truck,60),"post crew never boarded");
            Require(game.Unload(truck)==null && game.Garrison(crew,post) &&
                game.Wait(()=>riders.Dismounting && riders.Leader.Aboard,30),"post crew never started unloading");
            Require(game.Man(post)!=null && small.Target<0,"a second crew was sent while the first was stepping down");
            Require(game.Wait(()=>crew.Held>0,90),"the dismounting crew never took the post");

            foreach (var type in new[]{Works.MGNest,Works.Bunker})
            {
                game=CheckTerrain.Flat().Duel();
                game.StageEncounter(0);
                map=game.Map;
                var port=new TrenchHub(Blueprint.Of(type),center,0,1).Port(0);
                map.Excavate(port-Vector2.right*10,port+Vector2.right*10,1);
                small=game.Stage(1,Role.Engineer,port-Vector2.up*10).group;
                var selected=new List<Group>{small};
                var posts=new List<Vector2>();
                game.PlanOccupation(selected,port,posts);
                Require(game.OccupyTrench(selected,posts,false) && game.Wait(()=>small.Trench.posted==small.Present &&
                    !small.ActiveOrder,60),"crew never settled on the trench floor");
                var large=game.Stage(1,Role.Line,port-Vector2.up*3).group;
                var distant=game.Stage(1,Role.Engineer,port-Vector2.right*90).group;
                game.Complete(new Assignment{Type=type,Side=1,Start=center,End=center});
                var work=map.Structures[^1];
                Require(game.Wait(()=>small.Target==work.Id,5) && large.Target<0 && distant.Target<0,
                    $"{type}: wrong crew, distance {Vector2.Distance(small.Position,work.Door)}, posted {small.Trench.posted}");
                Require(game.Wait(()=>small.Held==small.Present,60),type+" crew did not enter");

                // The gun can already be there when a larger squad comes to man the line.
                game=CheckTerrain.Flat().Duel();
                game.StageEncounter(0);
                map=game.Map;
                map.Excavate(port-Vector2.right*10,port+Vector2.right*10,1);
                game.Complete(new Assignment{Type=type,Side=1,Start=center,End=center});
                work=map.Structures[^1];
                var (team,line)=game.Stage(1,Role.Line,port-Vector2.up*10);
                selected[0]=line;
                game.PlanOccupation(selected,port,posts);
                Require(game.OccupyTrench(selected,posts,false) && game.Wait(()=>team.People.Any(p=>p.OnGun),60),
                    type+" trench squad never took the gun");
                bool InPlace() => team.People.Count(p=>p.AtPost)==work.Holders.Length &&
                    team.People.All(p=>p.AtPost || !p.Walking && p.InTrench &&
                        (p.Position-p.MarchGoal).sqrMagnitude<Person.AtPostSquared);
                Require(game.Wait(InPlace,30),type+" reserves abandoned the trench line for a full gun");
                game.AdvanceTicks(30*Production.TicksPerSecond);
                Require(InPlace(),type+" reserves drifted to the entrance");
                var relief=team.People.Where(p=>!p.Inside).ToArray();
                // Everyone up on watch has a bearing and has turned to it. The first pair of eyes looks out to the front.
                var outward=map.Outward(1,port);
                bool Turned(Person p) => p.Outlook!=Vector2.zero && Vector2.Angle(p.Facing,p.Outlook)<1;
                Require(game.Wait(()=>relief.Any(p=>p.Vigil==Vigil.Watching && Vector2.Dot(p.Outlook,outward)>0) &&
                    relief.All(p=>p.Vigil!=Vigil.Watching || Turned(p)),5),type+" reserves watch no direction: "+
                    string.Join(", ",relief.Select(p=>$"{p.Vigil} {p.Facing}/{p.Outlook}")));
                var gunner=team.People.First(p=>p.OnGun);
                gunner.ResolveInjury(map,true,0,game.Ticks);
                Require(game.Wait(()=>relief.Any(p=>p.AtPost) && team.People.Any(p=>p.OnGun),30),
                    type+" reserve never filled the empty place");
            }
            return "yard front, free outpost crew, redirect, adjacent nest and bunker teams, trench reserves and relief";
        }

        static string GroupPositions()
        {
            var game=CheckTerrain.Flat().Duel();
            game.StageEncounter(0);
            var center=new Vector2(400,320);
            var map=game.Map;
            map.Excavate(center-Vector2.right*30,center+Vector2.right*30,1);
            var a=game.Stage(1,Role.Line,center+new Vector2(-12,-15)).group;
            var b=game.Stage(1,Role.Line,center+new Vector2(12,-15)).group;
            var tank=game.Stage(1,Role.Tank,center-Vector2.up*45).group;
            var all=new List<Group>{a,b,tank};
            var posts=new List<Vector2>();
            Require(game.PlanOccupation(all,center,posts)==a.Present+b.Present && game.OccupyTrench(all,posts,false),
                "60 m trench refused");
            Require(a.TrenchPosts.Max(p=>p.x)<b.TrenchPosts.Min(p=>p.x) || b.TrenchPosts.Max(p=>p.x)<a.TrenchPosts.Min(p=>p.x),
                "one squad straddled the other");
            Require(tank.Order==Intent.Move && !map.Routes.InTrench(tank.Destination),"tank left behind");
            Require(game.Wait(()=>a.Trench.posted==a.Present && b.Trench.posted==b.Present,90),
                "the squads did not reach their stretches");
            int serial=tank.Issued;
            all.Add(game.Stage(1,Role.Line,center-Vector2.up*30).group);
            var block=center+Vector2.up*60;
            var house=map.Raise(block,map.Yard);
            map.Raise(block+Vector2.right*24,map.Yard);
            map.Raise(block-Vector2.right*24,map.Yard);
            var orders=game.PlanGarrison(all,house,out int outside);
            foreach (var order in orders) Require(order.Apply(game).Ok,"house order refused");
            Require(orders.Count==all.Count && outside==0 && a.Target==house.Id &&
                all.Where(g=>g.Stats.Human).GroupBy(g=>g.Target).All(set=>set.Key>=0 &&
                    set.Sum(g=>g.Present)<=map.Structures[set.Key].Capacity),
                $"surplus at house of {house.Capacity}: {outside} outside");
            Require(tank.Issued>serial && tank.Order==Intent.Move && !house.Contains(tank.Destination),"no tank support");
            Require(game.Wait(()=>all.TrueForAll(g=>!g.Stats.Human || g.Held==g.Present && g.Held>0),120),
                "did not get inside: "+string.Join(", ",all.Where(g=>g.Stats.Human).Select(g=>$"{g.Held}/{g.Present}")));
            return "two contiguous squads, three housed squads, armour supporting both positions";
        }

        static string TrenchThrough()
        {
            var walk=Through(false);
            var run=Through(true);
            Require(run.covered<walk.covered && run.total<walk.total,"Shift-run followed the covered detour");
            return $"{walk.covered:F2} of {walk.total:F2} m on the floor ({100*walk.covered/walk.total:F2}%), {walk.time:F2} s, run {run.total:F2} m";
        }

        static (float covered,float total,float time) Through(bool run)
        {
            var game=new Skirmish(CheckTerrain.Flat());
            game.StageEncounter(0);
            var start=new Vector2(400,320);
            var turn=start+Vector2.right*24;
            var far=turn+Vector2.up*6;
            var end=far+Vector2.right*30;
            var goal=end+Vector2.right*14;
            var map=game.Map;
            map.Excavate(start-Vector2.right*12,turn,1);
            map.Excavate(turn,far,1);
            map.Excavate(far,end,1);
            var route=new TrenchWalk();
            var path=new List<Vector2>();
            Require(route.RunnerPath(map,start-Vector2.up,goal,path,out var link,1) && link.exit==end &&
                !route.RunnerPath(map,start,goal,path,out _,-1),"wrong ownership or entry from bank");
            var (team,group)=game.Stage(1,Role.Line,start);
            foreach (var p in team.People) p.Position=p.Previous=start-Vector2.right*(p.Slot*2);
            Require(game.Move(group,goal,run),"through move refused");
            var leader=team.Leader;
            float total=0,covered=0;
            while (game.Ticks<120*Production.TicksPerSecond && leader.Position.x<goal.x-2)
            {
                var was=leader.Position;
                game.Tick();
                float step=Vector2.Distance(was,leader.Position);
                total+=step;
                if (map.CutWeight((was+leader.Position)*.5f)>=Battlefield.TrenchFloor) covered+=step;
            }
            Require(leader.Position.x>=goal.x-2,"walk stopped at "+leader.Position);
            if (!run) Require(covered>end.x-start.x,"left the trench before the far bend");
            return (covered,total,game.Ticks*Skirmish.Step);
        }

        static string TrenchOrders(Vale vale)
        {
            TrenchApproach(vale);
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var map=game.Map;
            var center=OpenGround(game,vale.home+new Vector2(25,-27),13);
            var a=game.StageCheck(1,Role.Line,center-Vector2.up*8);
            var b=game.StageCheck(1,Role.Line,center+Vector2.up*8);
            var first=game.Groups[a.Id];
            var second=game.Groups[b.Id];
            var selected=new List<Group>{ first };
            var places=new List<Vector2>();
            bool Order(Vector2 click)
            {
                int preview=game.PlanOccupation(selected,click,places);
                Require(preview>0 && preview==places.Count,"trench preview counted unavailable posts");
                return game.OccupyTrench(selected,places,false);
            }
            void Check(Section s)
            {
                foreach (var p in s.People)
                    Require(p.AtTrench && !p.Walking && p.Sheltered && map.Natural(p.Position)-map.Elevation(p.Position)>1.22f,
                        $"{s.Id}/{p.Slot} on bank at {p.Position-center}, wanted {p.Goal-center}, {p.Duty}, stalled={p.Stalled}");
            }

            Require(game.PlanOccupation(selected,center,places)==0,"bare ground offered a trench");
            map.Excavate(center-Vector2.right,center+Vector2.right);
            map.Excavate(center+Vector2.up*4-Vector2.right*6,center+Vector2.up*4+Vector2.right*6);
            Require(Order(center) && places.Count>0 && places.Count<a.People.Length &&
                first.TrenchPosts.Length==places.Count,"short trench did not take the available posts");
            foreach (var post in places)
                Require(first.TrenchPosts.Contains(post) && Mathf.Abs(post.y-center.y)<1,
                    "short trench moved a previewed post or jumped banks");
            game.AdvanceTicks(600);
            int posted=0;
            foreach (var person in a.People)
            {
                if (person.AtTrench) ++posted;
                else Require(!person.TrenchDuty && !person.InTrench,"overflow counted as trench duty");
            }
            Require(posted==places.Count && first.Trench.posted==posted && first.Trench.unassigned==a.People.Length-posted,
                "partial trench roll call disagreed with the preview");
            for (int i=1;i<4;i++)
            {
                map.Excavate(center+Vector2.right*i,center+Vector2.right*(i+1));
                map.Excavate(center-Vector2.right*i,center-Vector2.right*(i+1));
            }
            Require(Order(center) && places.Count==a.People.Length,"extended trench still left soldiers out");
            selected[0]=second;
            Require(!game.OccupyTrench(selected,places,false) && !second.Pending,"delayed order double booked");
            var tip=center+Vector2.right*4;
            for (int i=0;i<11;i++)
            {
                var next=tip+new Vector2(i%2==0 ? .5f : -.5f,-.87f);
                map.Excavate(tip,next);
                tip=next;
            }
            Require(Order(center) && places.Count==b.People.Length,"joined trench did not accept the second squad");
            game.AdvanceTicks(600);
            Check(a);
            Check(b);
            Require(first.Activity=="Holding trench" && second.Activity=="Holding trench","trench roll call");
            // One watch for both squads on the joined run. The rest stay down,
            // and a relief is up before the old watch gets down.
            int watched=0,kept=0;
            bool overlap=false;
            for (int i=0;i<1300;i++)
            {
                game.Tick();
                int up=0;
                for (int j=0;j<12;j++)
                {
                    var p=(j<6 ? a : b).People[j%6];
                    var pose=game.FriendlyMotion(j<6 ? first : second,j%6,1);
                    Require(p.Vigil!=Vigil.Alert && pose.Vigil==p.Vigil,$"quiet trench: {p.Name} {p.Vigil}, shown {pose.Vigil}");
                    if (!pose.Exposed) continue;
                    ++up;
                    watched|=1<<j;
                    Require(p.Vigil==Vigil.Watching && Vector2.Dot(pose.DisplayFacing,p.Outlook)>.99f,
                        $"{p.Name} is up while {p.Vigil}, or not facing their outlook");
                }
                Require(up<=2,$"{up} up at once in a quiet trench");
                if (up>0) ++kept;
                overlap|=up==2;
            }
            int shifts=0;
            for (int j=0;j<12;j++) shifts+=watched>>j&1;
            Require(kept>=1250 && shifts>=3 && overlap,
                $"watch kept for {kept} of 1300 ticks by {shifts} people, overlap={overlap}");
            Require(System.Array.Exists(first.People,p=>p.Vigil==Vigil.Resting),"roll call lost the resting occupants");

            // Word of contact spreads from whoever raised it, then the line
            // settles one at a time back to a single watch.
            var far=b.People[5];
            foreach (var p in b.People)
                if ((p.Position-a.Leader.Position).sqrMagnitude>(far.Position-a.Leader.Position).sqrMagnitude) far=p;
            a.Leader.Suppress(a.Leader.Position+Vector2.up*30,.005f,game.Ticks);
            int roused=0,most=0,farAt=-1,nearAt=-1,changes=0,jumps=0;
            for (int i=0;i<420;i++)
            {
                game.Tick();
                int now=0;
                foreach (var s in new[]{a,b})
                foreach (var p in s.People)
                    if (p.Vigil==Vigil.Alert) ++now;
                if (nearAt<0 && a.Leader.Vigil==Vigil.Alert) nearAt=i;
                if (farAt<0 && far.Vigil==Vigil.Alert) farAt=i;
                if (now!=roused) ++changes;
                jumps=Mathf.Max(jumps,Mathf.Abs(now-roused));
                roused=now;
                most=Mathf.Max(most,now);
            }
            Require(most==12 && nearAt>=0 && farAt>nearAt,$"alarm reached {most} of 12, near {nearAt}, far {farAt}");
            Require(roused==0 && changes>=8 && jumps<=6,$"line rose or settled together: {changes} changes, largest {jumps}, {roused} left");
            // A brief call has ended by the time the far end animates.
            var sent=game.Ticks;
            a.Leader.LookFacing=Vector2.left;
            Require(!far.Heed(a.Leader,sent+1,sent),"distant alert skipped the delay");
            a.Leader.LookFacing=Vector2.right;
            Require(far.Heed(null,0,sent+110) && Vector2.Dot(far.Outlook,Vector2.left)>.99f,
                "delayed animation lost the original direction");
            far.LeaveTrench(sent+110);
            Require(!far.Heed(null,0,sent+111),"re-entering a trench replayed an old alert");
            a.Leader.Strain=.95f;
            for (int i=0;i<24;i++)
            {
                game.Tick();
                Require(a.Leader.AtTrench && !game.FriendlyMotion(first,0,1).Exposed,"resting lookout lost its post");
            }
            game.AdvanceTicks(160);
            game.SetPosture(first,Stance.Prone);
            game.AdvanceTicks(40);
            Require(!game.FriendlyMotion(first,0,1).Exposed,"prone lookout");
            game.SetPosture(first,null);
            a.Leader.Position+=Vector2.up*2;
            game.AdvanceTicks(240);
            Check(a);
            game.Move(first,center+Vector2.up*9);
            game.Stop(second);
            game.AdvanceTicks(360);
            Require(first.TrenchPosts==null && second.TrenchPosts==null && !a.Leader.TrenchDuty &&
                !b.Leader.TrenchDuty && (a.Position-center).sqrMagnitude>36,"new orders failed to release the trench");
            // Check an 8 m diagonal stroke from end to end.
            game=new Skirmish(vale,CheckStage.InTheYard());
            map=game.Map;
            var crew=game.StageCheck(1,Role.Line,center+Vector2.up*6);
            var unit=game.Groups[crew.Id];
            selected[0]=unit;
            var offset=new Vector2(.8f,.6f)*4;
            var dig=new List<Vector2>{center-offset,center+offset};
            string problem=game.Commission(Works.Trench,dig[0],dig,0,null,false);
            Require(problem==null,"dig in: "+problem);
            Require(game.PlanOccupation(selected,center,places)==0,"plan mistaken for a dug trench");
            for (int t=0;t<20*120 && game.WorksInProgress.Count>0;t++) game.Tick();
            Require(game.WorksInProgress.Count==0 && map.Cuts.Count>=8,"unfinished dig-in trench");
            foreach (var cut in map.Cuts)
                Require(game.PlanOccupation(selected,cut.a,places)==6 && places.Count==6,
                    $"rotated Dig in only fits {places.Count} near {cut.a-center}");
            selected.Add(game.Groups[2]);
            int prior=selected[1].Issued;
            Require(game.OccupyTrench(selected,places,true) && selected[1].Issued>prior &&
                selected[1].Order==Intent.Move && !map.Routes.InTrench(selected[1].Destination),"mixed occupation left its vehicle behind");
            game.AdvanceTicks(1000);
            Check(crew);
            Require(unit.Activity=="Holding trench","squad lost its station");
            var posts=unit.TrenchPosts;
            int orderedAt=unit.OrderedAt;
            string task=unit.Task, place=unit.Place;
            var span=Vector2.right*8;
            var site=ClearSite(game,Works.Sandbags,vale.home+Vector2.up*30,span);
            Require(game.Commission(Works.Sandbags,site,site+span)==null,"wall beside occupied trench");
            game.Cancel(game.WorksInProgress[0]);
            game.AdvanceTicks(120);
            Require(!unit.Pending && unit.TrenchPosts==posts && unit.Activity=="Holding trench" &&
                unit.OrderedAt==orderedAt && unit.Task==task && unit.Place==place,
                "cancelling a wall interrupted trench duty");
            var rival=game.ResidentDesk.Units.First(g=>g.Stats.Human && g.Ready);
            var take=new BattleOrder(Request.Occupy){Teams=new(){rival},Path=places};
            Require(!take.Apply(game).Ok,"player sent a rival squad to the trench");
            take.Side=rival.Side;
            Require(!take.Apply(game).Ok,"player issued an order as the computer");

            // A cut through a loading bay closes that bay. The others stay in use.
            var yard=new Skirmish(CheckTerrain.Flat(),CheckStage.InTheYard());
            var bays=new List<Vector2>();
            yard.Bays(yard.Company,yard.Sites[0],bays);
            var (across,open)=(bays[0],bays.Count);
            var stroke=new BattleOrder(Request.Commission,value:(int)Works.Trench)
                { Point=across-Vector2.right*4,Path=new(){across-Vector2.right*4,across+Vector2.right*4} };
            Require(stroke.Apply(yard).Ok,"a trench past the headquarters was rejected: "+yard.CheckPath(Works.Trench,stroke.Path));
            yard.Map.Excavate(stroke.Path[0],stroke.Path[1]);
            yard.Bays(yard.Company,yard.Sites[0],bays);
            Require(!bays.Contains(across) && bays.Count>=open/2 && bays.TrueForAll(bay=>!yard.Map.Routes.InTrench(bay)),"trucks are still sent into the cut");
            return "12 distinct positions, short and linked cuts, watch, recovery, departure and rotated Dig in";
        }

        static void TrenchApproach(Vale vale)
        {
            var game=new Skirmish(vale);
            var center=OpenGround(game,vale.home+new Vector2(25,-27),13);
            game.Map.Excavate(center-Vector2.right*6,center+Vector2.right*6);
            var team=game.StageCheck(1,Role.Line,center-Vector2.up*6);
            var selected=new List<Group>{game.Groups[team.Id]};
            var posts=new List<Vector2>();
            int count=game.PlanOccupation(selected,center,posts);
            Require(count==team.People.Length && posts.Count==count,"no room for the approach");

            // The same preview, approached in the opposite order. Everyone
            // starts directly opposite an open post. No one needs to cross.
            foreach (var p in team.People)
            {
                var post=posts[p==team.Leader ? 0 : count-p.Slot];
                p.Position=p.Previous=p.Goal=post-Vector2.up*6;
            }
            Require(game.OccupyTrench(selected,posts,false),"approach was refused");
            var first=selected[0];
            game.UpdateCourse(first);
            Require(first.Course.Count>0 && first.Course[^1]==posts[0],"missing open trench approach");
            game.Map.Routes.Scenery(posts[0],.8f,Travel.Foot,false);
            game.UpdateCourse(first);
            Require(first.Course.Count==0,"route moved a closed trench post onto nearby ground");
            game.Map.Routes.Scenery(posts[0],.8f,Travel.Foot,true);
            game.UpdateCourse(first);
            Require(first.Course.Count>0 && first.Course[^1]==posts[0],"reopened approach lost its marked post");
            for (int i=0;i<120 && team.TrenchOrder<0;i++) game.Tick();
            Require(team.TrenchOrder>=0,"approach was never received");
            foreach (var p in team.People)
            {
                var post=posts[p==team.Leader ? 0 : count-p.Slot];
                Require(p.MarchGoal==post,$"trench approach crossed at slot {p.Slot}: {p.MarchGoal} instead of {post}");
            }
            // The guide has the order, but headquarters has not heard back yet.
            var relief=game.StageCheck(1,Role.Line,center+Vector2.up*8);
            var second=new List<Group>{game.Groups[relief.Id]};
            var span=Vector2.right*8;
            var site=ClearSite(game,Works.Sandbags,vale.home+Vector2.up*30,span);
            Require(first.Pending && game.Commission(Works.Sandbags,site,site+span)==null && first.Pending,
                "wall interrupted the outstanding occupation order");
            game.Cancel(game.WorksInProgress[0]);
            var preview=new List<Vector2>();
            var retry=LanStateChecks.Transfer(game,game,new BattleOrder(Request.Occupy){Teams=second,Path=posts});
            int available=game.PlanOccupation(second,center,preview);
            Require(preview.Count<count && available==(preview.Count>0 ? preview.Count : relief.People.Length) &&
                !retry.Apply(game).Ok && !second[0].Pending,
                "a cancelled job released the first squad's posts before its reply");
            for (int i=0;i<400 && (first.Pending || !team.People.All(p=>p.AtTrench));i++) game.Tick();
            Require(team.People.All(p=>p.AtTrench),"approach failed to settle in the trench");
            Require(!first.Pending && first.TrenchPosts!=null && !retry.Apply(game).Ok,
                "the refused job lost the original posts");
            // Far enough that the trench is no longer the nearest cover for anyone.
            Require(game.Move(first,center-Vector2.up*20),"could not leave the trench");
            for (int i=0;i<400 && (first.Pending || first.EnRoute);i++) game.Tick();
            Require(retry.Apply(game).Ok,"the confirmed departure kept the line reserved");
            // A correction on the same tick cannot leave a walker bound for those posts.
            game.Stop(second[0]);
            Require(game.OccupyTrench(selected,posts,false),"same-tick correction left a phantom reservation");

            // Close a reserved post while its owner is still outside, before the radio arrives.
            var closed=posts.OrderBy(p=>p.x).Last();
            game.Map.Routes.Scenery(closed,.8f,Travel.Foot,false);
            for (int i=0;i<120 && team.People.Any(p=>p.LastOrder!=first.Issued);i++) game.Tick();
            var waiting=Array.Find(team.People,p=>p.LastOrder==first.Issued && p.Goal==closed);
            Require(waiting!=null && waiting.HeldUp && !waiting.Short && waiting.Destination==closed &&
                game.Map.CutWeight(waiting.Position)<Battlefield.TrenchFloor,
                "approach diverted to open ground beside a blocked post");
            game.Map.Routes.Scenery(closed,.8f,Travel.Foot,true);
            for (int i=0;i<400 && !waiting.AtTrench;i++) game.Tick();
            Require(waiting.AtTrench && !waiting.Stalled && waiting.Goal==closed,
                "approach did not resume at the reopened post");
        }

        // Read back the meshes, including connections dug by a finished post.
        static string TrenchMeshes()
        {
            var game=new Skirmish(Vale.Load());
            var map=game.Map;

            (Vector3[] points,Vector3[] normals,int[] triangles,Color32[] colors,Vector2[] uv)[] Draw(System.Action later=null)
            {
                var root=new GameObject("Trench mesh check");
                try
                {
                    var works=new Trenchworks(map,root.transform);
                    works.Update();
                    if (later!=null) { later(); works.Update(); }

                    var filters=root.GetComponentsInChildren<MeshFilter>();
                    Require(filters.Length>0,"no trench meshes");
                    return Array.ConvertAll(filters,f=>
                    {
                        var m=f.sharedMesh;
                        var data=(m.vertices,m.normals,m.triangles,m.colors32,m.uv);
                        Require(data.triangles.Length>0 && data.normals.Length==data.vertices.Length &&
                            data.colors32.Length==data.vertices.Length && data.uv.Length==data.vertices.Length,
                            "incomplete trench mesh");
                        return data;
                    });
                }
                finally
                {
                    // Dispose needs a player frame. Here each chunk owns one mesh
                    // and all chunks share the same material.
                    var paint=root.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
                    foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
                        if (filter.sharedMesh) UnityEngine.Object.DestroyImmediate(filter.sharedMesh);
                    if (paint) UnityEngine.Object.DestroyImmediate(paint);
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            void Line(Vector2 a,Vector2 step,int metres)
            {
                for (int i=0;i<metres;i++) map.Excavate(a+step*i,a+step*(i+1));
            }

            // This origin gives a 14 cm rise and seeded timber on both sides of the 30 degree turn.
            var start=new Vector2(227,168);
            var slope=start+Vector2.right;
            var bend=start+Vector2.right*3;
            Line(start,Vector2.right,3);
            map.Excavate(bend,Footprint.ToWorld(Vector2.right,bend,-30));
            var run=Draw();

            // Only indexed timber ends (Trenchworks.FinishFace numbers wood below nought) facing along the run, within half a metre
            // of this joint. Opposing normals distinguish the two adjoining cuts.
            IEnumerable<(Vector3 point,float along,float across,bool forward)> Ends(Vector2 at,Vector2 axis)
            {
                foreach (var mesh in run)
                foreach (var i in mesh.triangles)
                {
                    var p=mesh.points[i];
                    var d=p.Ground()-at;
                    float along=Vector2.Dot(d,axis), facing=Vector2.Dot(mesh.normals[i].Ground(),axis);
                    if (mesh.uv[i].y<0 && Mathf.Abs(along)<.5f && Mathf.Abs(facing)>.9f)
                        yield return (p,along,Vector2.Dot(d,-Vector2.Perpendicular(axis)),facing>0);
                }
            }

            // A centimetre allows a rough joint but is less than a slat's thickness.
            const float fit=.01f;
            float rise=map.Natural(slope+Vector2.right*.5f)-map.Natural(slope-Vector2.right*.5f);
            Require(rise>.1f,"trench fixture lost its survey slope");
            foreach (int side in new[]{-1,1})
            {
                var bank=(from mesh in run from i in mesh.triangles
                    let p=mesh.points[i]
                    where mesh.uv[i].y==(float)Grain.Packed && p.x>=start.x && p.x<=slope.x &&
                        (p.z-start.y)*side>TrenchBanks.LipHalf
                    select (point:p,toe:mesh.colors[i].a==255)).Distinct().ToLookup(v=>v.toe,v=>v.point);
                var toes=bank[true];
                Require(toes.Count(p=>Mathf.Abs(p.x-slope.x)<fit)==1 &&
                    toes.All(p=>Mathf.Abs(p.y-map.DugHeight(p.Ground()))<.001f),
                    $"loose earth on side {side} misses the joint or the ground at its toe");
                Require(bank.Contains(false) && bank[false].All(p=>p.y>map.DugHeight(p.Ground())),
                    $"ground breaks through the loose earth on side {side}");
                Require(toes.Max(p=>p.z)-toes.Min(p=>p.z)>fit,$"straight spoil edge on side {side}");

                // The runners are inside the central metre, clear of slat ends and posts.
                var runner=Ends(slope,Vector2.right).Where(e=>e.across*side>0 && e.across*side<.5f)
                    .ToLookup(e=>e.forward,e=>e.point.y);
                Require(runner.Contains(true) && runner.Contains(false),"missing runner end on slope");
                float step=Mathf.Abs(runner[true].Max()-runner[false].Max());
                Require(step<=fit,$"sloping trench runner {side} steps {step*100:F1} cm");
            }

            // Measure the open span across the outside of the turn, halfway up
            // the wall so the heads and feet of posts cannot bridge the gap.
            var tangent=Footprint.ToWorld(Vector2.right,Vector2.zero,-15);
            var wall=Ends(bend,tangent).Where(e=>e.across>Battlefield.TrenchFloorRadius &&
                map.Natural(e.point.Ground())-e.point.y is >.2f and <1f).ToLookup(e=>e.forward,e=>e.along);
            Require(wall.Contains(true) && wall.Contains(false),"missing timber wall end at bend");
            float gap=wall[false].Min()-wall[true].Max();
            Require(gap<=fit,$"outer trench wall at bend has a {gap*100:F1} cm gap");

            IEnumerable<Vector3> Compare(string where,System.Action initial,System.Action later)
            {
                initial();
                var live=Draw(later);
                var fresh=Draw();
                Require(live.Length==fresh.Length,where+" changed trench mesh count");
                for (int i=0;i<live.Length;i++)
                {
                    var a=live[i]; var b=fresh[i];
                    Require(a.points.SequenceEqual(b.points) && a.triangles.SequenceEqual(b.triangles) &&
                        a.normals.SequenceEqual(b.normals) && a.colors.SequenceEqual(b.colors) && a.uv.SequenceEqual(b.uv),
                        $"{where} left stale geometry or finish in trench mesh {i}");
                }
                return live.SelectMany(m=>m.triangles.Select(i=>m.points[i]));
            }

            // Extending the tip changes the previous cut's mitre, even when
            // the next cut starts a new mesh.
            foreach (int length in new[]{8,10})
            {
                var a=new Vector2(185,100+length*2);
                var tip=a+Vector2.right*length;
                Compare("extending a bend at "+length,()=>Line(a,Vector2.right,length),
                    ()=>Line(tip,new Vector2(.8f,.6f),2));
            }

            var parallel=new Vector2(210,210);
            Compare("loose earth above a later parallel cut",()=>Line(parallel,Vector2.right,6),
                ()=>Line(parallel+Vector2.up*4,Vector2.right,6));

            // Face 2 straddles the seam between the last and first meshes of the ring.
            var plan=Blueprint.Of(Works.Outpost);
            game.Company.Supplies=Skirmish.Price(plan.Type);
            var site=ClearSite(game,Works.Outpost,game.Company.Yard,
                also:p=>game.PortOpen(new TrenchHub(plan,p,0,game.Company.Side),2));
            Compare("late outpost spur",()=>game.Complete(new Assignment
                { Type=Works.Outpost,Side=game.Company.Side,Start=site,End=site }),()=>
            {
                var hub=map.TrenchHubs.Find(h=>h.Center==site);
                var port=hub.Port(2);
                map.Excavate(port+hub.Normal(2),port);
                Require(map.Cuts[^1].b==hub.Sill(2),"outpost spur did not reach the ring");
                foreach (var batch in map.Banks.Batches)
                    foreach (var cut in batch.Cuts)
                        Require(!cut.Pending,"connecting a trench to an existing outpost left unfinished cover");
            });

            foreach (bool branchFirst in new[]{false,true})
            {
                var fork=new Vector2(185,branchFirst ? 128 : 136);
                void Trunk() => Line(fork-Vector2.right*4,Vector2.right,8);
                void Branch() => Line(fork,Vector2.up,4);
                var points=branchFirst ? Compare("T branch first",Branch,Trunk) : Compare("T trunk first",Trunk,Branch);

                // Matching builds could both leave a wall across the through path.
                // Allow a step of clearance for boards down the middle of the floor.
                float high=0;
                foreach (var p in points)
                {
                    var d=p.Ground()-fork;
                    if (Mathf.Abs(d.x)<1.5f && Mathf.Abs(d.y)<Battlefield.TrenchFloorRadius*.5f)
                        high=Mathf.Max(high,p.y-map.Elevation(p.Ground()));
                }
                Require(high>0 && high<.2f,$"T at {fork} has {high*100:F1} cm above the through floor");
            }
            game.Company.Supplies=Skirmish.Price(Works.Bunker);
            var nest=Blueprint.Of(Works.MGNest);
            var center=ClearSite(game,Works.MGNest,game.Company.Yard,
                also:p=>game.PortOpen(new TrenchHub(nest,p,0,game.Company.Side),0));
            Compare("hardening a linked nest",()=>
            {
                game.Complete(new Assignment { Type=Works.MGNest,Side=game.Company.Side,Start=center,End=center });
                var rear=map.TrenchHubs[^1].Port(0);
                map.Excavate(rear+Vector2.down,rear);
                Require(game.Structures[^1].LinkedEntrance,"gun passage did not reach its landing");
            },()=>game.Complete(new Assignment { Type=Works.Bunker,Side=game.Company.Side,
                Start=center,End=center,Building=game.Structures[^1] }));
            return "sloped runners, outer bend, extended tips, late outpost spur, both T digging orders and bunker stairs";
        }

        static string TrenchLinks(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            f.Supplies+=2500;
            f.Personnel+=60;
            var map=game.Map;
            // A pair of rotated, ordinary foundations on open ground in the yard.
            const float yaw=30;
            var north=Footprint.ToWorld(Vector2.up,Vector2.zero,yaw);
            var east=Vector2.Perpendicular(-north);
            Vector2 a=default,b=default;
            for (int i=0;i<1600;i++)
            {
                var mid=f.Yard+new Vector2(Mathf.Cos(i*2.39996f),Mathf.Sin(i*2.39996f))*(16+i*.011f);
                var p=mid-north*13;
                var q=mid+north*13;
                if (game.Placement(f,Works.ForwardBase,p,yaw,false)!=null ||
                    game.Placement(f,Works.Outpost,q,yaw,false)!=null ||
                    !map.Routes.OpenSegment(p,q,Travel.Foot)) continue;
                a=p; b=q; break;
            }
            Require(a!=default,"room for rotated FOB and outpost");
            Require(game.Commission(Works.ForwardBase,a,null,yaw,null,false)==null,"FOB plan");
            Require(game.Commission(Works.Outpost,b,null,yaw,null,false)==null,"outpost plan");
            var raw=new List<Vector2>{a,b};
            var error=game.PlanLine(f,Works.Trench,raw,out var path,out var start,out var end,shape:TrenchShape.Zigzag);
            Require(error==null && start.Planned && end.Planned && path.Count>2,"link queued buildings: "+error);
            Require((start.Point-(a+north*(Blueprint.Of(Works.ForwardBase).Depth*.5f+TrenchHub.Apron))).magnitude<.01f &&
                (end.Point-(b-north*(Blueprint.Of(Works.Outpost).Depth*.5f+TrenchHub.Apron))).magnitude<.01f,"wrong faces");
            var drag=new List<Vector2>();
            for (int i=10;i>=0;i--) drag.Add(Vector2.Lerp(a,b,i*.1f));
            error=game.PlanLine(f,Works.Trench,drag,out var backwards,out _,out _);
            Require(error==null && backwards[0]==end.Point && backwards[backwards.Count-1]==start.Point,
                "reverse drag through both roofs: "+error);
            var reverse=new List<Vector2>{b,a};
            game.PlanLine(f,Works.Trench,reverse,out var reversed,out _,out _,shape:TrenchShape.Zigzag);
            Require(reversed.Count==path.Count,"reversing clicks changed the link");
            for (int i=0;i<path.Count;i++)
                Require(reversed[i]==path[path.Count-1-i],"reversed clicks moved a bend or started at the wrong end");
            int metres=Mathf.CeilToInt(Assignment.PathLength(path));
            f.Supplies=0;
            Require(Skirmish.Price(Works.Trench,metres)==0 && game.CheckPath(Works.Trench,raw)==null &&
                f.Works.Count==2,"a free trench was refused at zero supplies or preview booked a job");
            var obstruction=new Assignment { Type=Works.MGNest,Start=(start.Point+end.Point)*.5f,Yaw=yaw };
            f.Works.Add(obstruction);
            error=game.PlanLine(f,Works.Trench,raw,out var around,out _,out _,shape:TrenchShape.Zigzag);
            Require(error==null && around.Count==4 && Battlefield.DistanceToLine(obstruction.Start,around[1],around[2])>3,
                "two-click link did not route around a planned footprint: "+error);
            f.Works.Remove(obstruction);
            error=game.Commission(Works.Trench,a,raw,0,null,false,shape:TrenchShape.Zigzag);
            Require(error==null && f.Supplies==0 && map.Cuts.Count==0,"trench charged stock or dug instantly: "+error);
            var line=f.Works[2];
            Require(line.Path.Count==path.Count && line.Paid==0 && game.WorkSeconds(line)>0 && line.Start==start.Point && line.End==end.Point,"different work order");
            for (int i=0;i<path.Count;i++) Require(path[i]==line.Path[i],"preview changed on commit");
            Require(game.PlanLine(f,Works.Trench,raw,out _,out _,out _,shape:TrenchShape.Zigzag)=="Already connected","accepted a duplicate planned route");
            var branch=path[1];
            game.PlanLine(f,Works.Trench,new List<Vector2>{branch,branch+east*10},out _,out var fork,out _);
            Require(fork.Planned && fork.Point==branch,"branch missed planned run");
            // Each job's own time, and for the one machine to drive round to it the same guard as for a conversion.
            int building=f.Works.Sum(w=>game.WorkSeconds(w)+90)*Production.TicksPerSecond;
            for (int t=0;t<building && f.Works.Count>0;t++) game.Tick();
            int hubs=map.TrenchHubs.FindAll(h=>h.Side==f.Side).Count;
            Require(f.Works.Count==0 && hubs==3 && line.Dug==metres,
                $"queued layout at {a} / {b}: {f.Works.Count} unfinished, {hubs} friendly hubs, {line.Dug}/{metres} dug");
            Require(map.Defences.Exists(d=>d.type==Works.Sandbags && (d.a-start.Point).magnitude<Skirmish.ExcavatorReach),
                "the base's front walls never followed the trench");
            var post=f.Sites.Find(s=>s.Type==Works.Outpost);
            Require(post?.Host!=null && post.Parent!=null && map.Routes.OpenSegment(post.Host.Door,end.Point,Travel.Foot),
                "outpost doorway cut off or road supply lost");
            Require(map.Routes.Free(start.Point,Travel.Foot) && map.Routes.Reachable(start.Point,end.Point,Travel.Foot) &&
                map.CutWeight(start.Point)>1.5f && map.CutWeight(end.Point)>1.5f,"incomplete or blocked landings");
            error=game.PlanLine(f,Works.Trench,raw,out _,out var builtFrom,out var builtTo,shape:TrenchShape.Zigzag);
            Require(error=="Already connected","accepted a duplicate finished route: "+error);
            Require(game.PlanLine(f,Works.Trench,reverse,out _,out _,out _,shape:TrenchShape.Zigzag)=="Already connected","reversed clicks accepted a duplicate link");
            Require(builtFrom.Attached && builtTo.Attached && !builtFrom.Planned && !builtTo.Planned &&
                builtFrom.Point==start.Point && builtTo.Point==end.Point,"built sockets moved");
            post.Lost=true;
            game.PlanLine(f,Works.Trench,raw,out _,out _,out var lost);
            Require(!lost.Attached,"lost outpost still offered a building link");

            // Reverse the order: snap an outpost and FOB onto a trench first,
            // including manual orientation, a short splice and a rejected repeat.
            var other=new Skirmish(vale);
            var owner=other.Company;
            owner.Supplies+=500;
            var trunk=new Assignment { Type=Works.Trench,Path={start.Point,end.Point} };
            trunk.Measure();
            owner.Works.Add(trunk);
            var fit=other.Settle(Works.Outpost,b+north,0,null,false,out var angle,out var snap);
            Require(snap.Planned && (fit-b).magnitude<.02f && Mathf.Abs(Mathf.DeltaAngle(yaw,angle))<.02f,"trench-first post");
            var free=other.Settle(Works.Outpost,b+north,0,65,true,out var held,out var detached);
            Require(free==b+north && held==65 && !detached.Attached,"manual placement moved");
            owner.Works.Clear();
            var midPoint=(start.Point+end.Point)*.5f;
            other.Map.Excavate(start.Point,midPoint-north);
            other.Map.Excavate(midPoint+north,end.Point);
            fit=other.Settle(Works.ForwardBase,a-north,0,yaw,false,out angle,out snap);
            Require(snap.Attached && !snap.Planned && (fit-a).magnitude<.02f && angle==yaw,"manual FOB landing");
            var x=midPoint-north;
            var y=midPoint+north;
            Require(other.CheckWork(Works.Trench,x,y)==null && other.Commission(Works.Trench,x,y)==null,"close 2 m gap");
            Require(other.CheckWork(Works.Trench,x,y)!=null,"duplicate splice");
            Require(other.CheckWork(Works.Trench,x+east*6,y+east*6)!=null,"short detached trench");
            other.Cancel(owner.Works[0]);
            Require(other.CheckWork(Works.Trench,x,y)==null,"cancelled span blocked a new link");
            other.Rival.Works.Add(new Assignment { Type=Works.Outpost,Side=-1,Start=b,Yaw=yaw });
            other.PlanLine(owner,Works.Trench,raw,out _,out _,out var hidden);
            Require(!hidden.Attached,"snapped to a hidden outpost plan");
            return $"FOB to outpost: {line.Length:F1} m, no supply cost, {game.Seconds:F1}s to complete both structures and trench";
        }

        static string AutoAccess(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            var home=game.Map.TrenchHubs.Find(h=>h.Side==f.Side);
            var route=new List<Vector2>();
            const Works type=Works.Outpost;
            Vector2 spot=default;
            float yaw=0;
            // Ordinary first outpost, paid for by the opening stock and the first
            // delivery. No manual trench, hand-picked crew, or extra stock to
            // make the order fit.
            for (int t=0;t<DeliverySchedule.First*Production.TicksPerSecond && game.BuildShort(type)!=null;t++) game.Tick();
            Require(game.BuildShort(type)==null,"the first delivery did not pay for an outpost: "+game.BuildShort(type));
            for (int i=0;i<72;i++)
            {
                var p=home.Center+Footprint.ToWorld(Vector2.up*22,Vector2.zero,i*5);
                if (game.CheckWork(type,p,p,i*5)!=null) continue;
                spot=p;
                yaw=i*5;
                break;
            }
            Require(spot!=default,"first outpost footprint");
            float stock=f.Supplies;
            var across=Footprint.ToWorld(Vector2.right,Vector2.zero,yaw);
            var branchAt=spot-Footprint.ToWorld(Vector2.up*10,Vector2.zero,yaw);
            var trunk=new Assignment { Type=Works.Trench,Path={branchAt-across*4,branchAt+across*4} };
            trunk.Measure();
            f.Works.Add(trunk);
            f.Supplies=Skirmish.Price(Works.ForwardBase);
            int spur=game.PreviewAccess(Works.ForwardBase,spot,yaw,route,out _,out var fork);
            // The rotated spur projects back onto the trunk. At this map scale
            // a single float step can exceed Unity's Vector2 equality tolerance.
            float miss=Vector2.Distance(fork.Point,branchAt);
            Require(spur>0 && fork.Planned && fork.Name=="Trench" && miss<.001f,
                $"FOB missed planned junction by {miss:F6} m, {spur} m spur to {fork.Name}");
            f.Works.Remove(trunk);
            f.Supplies=stock;
            int length=game.PreviewAccess(type,spot,yaw,route,out var source,out var target);
            Require(length>0 && length<=24 && source.Planned && target.Name==home.Name &&
                f.Works.Count==0 && f.Supplies==stock,"outpost did not preview a free-standing link to the main yard");
            int total=Skirmish.Price(type);
            Require(game.PlaceConnected(f,type,spot,yaw,null,false,route,out var linked).Success && linked &&
                f.Works.Count==2 && f.Supplies==stock-total,"one-click quote and charge differ");
            var building=f.Works[0];
            var link=f.Works[1];
            Require(building.Access==link && link.Start==source.Point && link.End==target.Point &&
                building.CancellationRefund==total,"missing link or wrong combined refund");
            game.Cancel(building);
            Require(f.Works.Count==0 && f.Supplies==stock,"cancel site left an orphan spur");
            game.PlaceConnected(f,type,spot,yaw,null,false,route,out linked);
            Require(linked,"partial refund fixture");
            var partialLink=f.Works[1];
            partialLink.Done=f.Works[0].Done=.5f;
            Require(partialLink.Paid==0 && partialLink.CancellationRefund==0,"partial trench created a refund");
            game.Cancel(f.Works[0]);
            Require(f.Works.Count==0 && f.Supplies==stock-total+total/2,"partial site refund included the free trench");
            f.Supplies=stock;
            game.PlaceConnected(f,type,spot,yaw,null,false,route,out linked);
            Require(linked,"could not replace cancelled site");
            game.Cancel(f.Works[1]);
            Require(f.Works.Count==1 && f.Works[0].CancellationRefund==Skirmish.Price(type) &&
                f.Supplies==stock-Skirmish.Price(type),"cancel spur affected building");
            game.Cancel(f.Works[0]);
            f.Supplies=total-1;
            Require(game.PreviewAccess(type,spot,yaw,route,out _,out _)==length,"a site it can't pay for yet lost its link in the preview");
            Require(game.PlaceConnected(f,type,spot,yaw,null,false,route,out linked).Success && linked &&
                f.Works.Count==2 && f.Works.TrueForAll(w=>!w.Funded || w.Paid==0) && f.Supplies==total-1,"a site short of supplies overspent or lost its trench");
            game.Cancel(f.Works[0]);
            Require(f.Works.Count==0 && f.Supplies==total-1,"cancelling an unpaid site paid something or left an orphan spur");
            f.Supplies=total;
            game.PreviewAccess(type,spot,yaw,route,out _,out _);
            Require(game.PlaceConnected(f,type,spot,yaw,null,false,route,out linked).Success && linked &&
                f.Supplies==0,"exact building funds did not cover access");
            for (int i=0;i<2400 && f.Works.Count>0;i++) game.Tick();
            Require(f.Works.Count==0 && f.Sites.Exists(s=>s.Type==type) && game.Map.CutWeight(source.Point)>1.5f &&
                game.Map.CutWeight(target.Point)>1.5f,$"one-click placement did not finish both jobs: {WorkTrace(game,f)}");
            return $"{length} m access to {home.Name}, {total} supplies including outpost, finished at {game.Seconds:F1}s";
        }

        internal static string WorkTrace(Skirmish game, Force f)
        {
            string trace=$"{f.Supplies} stores, {f.Personnel} recruits";
            foreach (var m in game.Sections(f.Side))
            {
                if (m.Role!=Role.Mole) continue;
                var g=game.Desk(f.Side).Units[m.Id];
                trace+=$" {m.Call} {g.Activity} sent {g.Issued}/{m.LastOrder} work {m.Work?.Ticket}/{g.PendingWork?.Ticket} ready {g.Ready} pending {g.Pending} facing {m.Leader.Facing}, {m.Leader.Trace(game.Map.Routes)}";
            }
            foreach (var w in f.Works)
                trace+=$" {w.Ticket} {w.Type} at {w.Focus} {w.Progress:P0} {game.ExcavatorStatus(w)} stalled {w.Stalled}";
            return trace;
        }

        static void Construction(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            // Keep both cuts on the clear side of the yard, away from the opening ranks.
            Vector2 start=vale.home+new Vector2(9,-7),end=start+Vector2.right*7;
            var site=game.FindSite(game.Company,Works.ForwardBase,vale.home+new Vector2(-12,-38),0,0).Value;
            Require(game.Commission(Works.ForwardBase,site,site)==null && !game.WorksInProgress[0].Funded,"base without staff: "+game.CheckWork(Works.ForwardBase,site,site));
            game.Cancel(game.WorksInProgress[0]);
            Require(game.Commission(Works.Trench,start,start)!=null,"zero length");
            Require(game.Commission(Works.Trench,start,end)==null,"dig request");
            Require(game.Groups.All(g=>g.Role==Role.Mole || !g.Pending),"digging issued squad orders");
            game.Cancel(game.WorksInProgress[0]);
            game.AdvanceSeconds(3);
            Require(game.Supplies==100 && game.Map.Cuts.Count==0 && game.WorksInProgress.Count==0,"cancel and refund");
            var crossing=(start+end)*.5f;
            bool CanDriveAcross() => game.Map.Routes.OpenSegment(crossing-Vector2.up*3,crossing+Vector2.up*8,Travel.Wheel);
            Require(CanDriveAcross(),"trench crossing fixture obstructed before excavation");
            Require(game.Commission(Works.Trench,start,end)==null,"new cut");
            Require(game.Commission(Works.Trench,start+Vector2.up*5,end+Vector2.up*5)==null,"parallel cut");
            // For each cut the driver goes round once and turns on wheels: 40 seconds beside the work itself.
            int digging=game.WorksInProgress.Sum(w=>game.WorkSeconds(w)+40)*Production.TicksPerSecond;
            for (int t=0;t<digging && game.WorksInProgress.Count>0;t++) game.Tick();
            Require(game.WorksInProgress.Count==0 && game.Map.Cuts.Count>=14,"parallel cuts unfinished "+WorkTrace(game,game.Company));
            var mid=(game.Map.Cuts[3].a+game.Map.Cuts[3].b)*.5f;
            Require(game.Map.Sheltered(mid) && game.Map.Routes.Free(mid,Travel.Wheel) && game.Map.Routes.Free(mid,Travel.Foot),"trench traversal");
            Require(CanDriveAcross(),"vehicles must cross both unfilled trenches without a detour");
            Require(game.CheckWork(Works.ForwardBase,mid,mid)!=null,"reject an excavated site");
            // Excavation can finish before the first truck: wait for the FOB's price.
            for (int t=0;t<20*60 && game.BuildShort(Works.ForwardBase)!=null;t++) game.Tick();
            Require(game.BuildShort(Works.ForwardBase)==null,"FOB stock: "+game.BuildShort(Works.ForwardBase));
            float best=42*42;
            for(int z=-42;z<=42;z+=3)
            for(int x=-42;x<=42;x+=3)
            {
                var candidate=vale.home+new Vector2(x,z);
                float d=(candidate-vale.home).sqrMagnitude;
                // Preserve the open-ground, short-haul fixture. Clearing() tests
                // the distinct case where work starts among trees.
                if(d<best && d>20*20 && game.Placement(game.Company,Works.ForwardBase,candidate,0,clearGrowth:false)==null)
                {
                    site=candidate;
                    best=d;
                }
            }
            Require(best<42*42,"no clear FOB site within 42 metres of home");
            float stock=game.Supplies;
            int staff=game.Personnel;
            string error=game.Commission(Works.ForwardBase,site,site);
            Require(error==null,"FOB placement: "+error);
            Require(game.Personnel==staff-Blueprint.Of(Works.ForwardBase).Staff && game.Supplies==stock-Skirmish.Price(Works.ForwardBase),"FOB cost");
            int building=(game.WorkSeconds(game.WorksInProgress[0])+60)*Production.TicksPerSecond;
            for (int t=0;t<building && game.Own.Bases<2;t++) game.Tick();
            string jobs=WorkTrace(game,game.Company);
            Require(game.Own.Bases==2 && game.NetworkTier==1,
                $"base progression: {game.Own.Bases} bases, tier {game.NetworkTier}, crew '{game.Groups[0].Task}' {game.Groups[0].Activity}, jobs {jobs}");
            foreach(var g in game.Groups) Require(g.Radio==1,"company service");
            Require(game.Commission(Works.Clinic,site,site)!=null,"duplicate site");
            var forward=game.Sites[^1];
            var truck=game.OwnTruck(forward);
            // Check the reversing tail as well as the approach.
            for (int t=0;t<240*20 && forward.Ammo==0;++t)
            {
                game.Tick();
                foreach (var worker in Crew(game,game.Groups[0]).People)
                {
                    var delta=worker.Position-truck.Position;
                    Require(!truck.Leader.Driver.Contains(Vector2.Dot(delta,truck.Leader.Facing),
                        Vector2.Dot(delta,Vector2.Perpendicular(truck.Leader.Facing))),"delivery overlapped a rifleman");
                }
            }
            Require(forward.Ammo>0 && forward.Linked,$"base shipment at {site}: {truck.Leader.Trip()}");
            game.SetBase(1);
            Require(game.Deploy(Role.Medic,out var recruits)==null && recruits.Radio==1 && !recruits.ActiveOrder,"forward muster");
        }

        static void DrawnTrench(Vale vale)
        {
            var game=new Skirmish(vale);
            var a=vale.home+new Vector2(18,14);
            var path=new List<Vector2>{a,a+Vector2.right*10,a+new Vector2(10,10)};
            Require(game.Commission(Works.Trench,a,path,0,null,false)==null,"drawn trench refused");
            var job=game.WorksInProgress[0];
            Require(job.Path.SequenceEqual(path),"default trench moved a drawn corner");
            for (int t=0;t<20*45 && job.Dug<3;t++) game.Tick();
            Require(job.Dug>=3 && job.Progress<1 && job.LastWorkTick==game.Ticks,"excavator made no partial cut");
            int cuts=game.Map.Cuts.Count;
            game.Cancel(job);
            game.AdvanceSeconds(3);
            Require(cuts>0 && game.Map.Cuts.Count==cuts && game.Map.Sheltered(a+Vector2.right) &&
                !game.Map.Sheltered(path[2]),"cancelling a trench changed the completed cut or dug past it");

            // A click shifts its cut clear of what lies across it, still facing the same way.
            var click=ClearSite(game,Works.Sandbags,a+new Vector2(4,40),new Vector2(8,0))+Vector2.right*4;
            game.Map.Fence(Works.Sandbags,click+new Vector2(1,-1),click+new Vector2(1,1));
            var asked=new List<Vector2>{ click-Vector2.right*4,click+Vector2.right*4 };
            Require(game.PlanLine(game.Company,Works.Trench,asked,out _,out _,out _)!=null,"the wall does not lie across the cut");
            var fit=game.DigLine(game.Company,click,Vector2.right,TrenchShape.Drawn,new List<Vector2>(2));
            Require(game.PlanLine(game.Company,Works.Trench,fit,out _,out _,out _)==null && Mathf.Abs(fit[1].y-fit[0].y)<.01f &&
                Vector2.Distance((fit[0]+fit[1])*.5f,click)<=6.01f,$"a click beside a wall was not fitted: {fit[0]} {fit[1]}");
        }

        static string Labour(Vale vale)
        {
            var game=new Skirmish(vale);
            game.Company.Supplies+=2500;
            game.Company.Personnel+=80;
            Require(game.Deploy(Role.Line,out var squad)==null,"squad");
            game.AdvanceSeconds(6);
            int Ours() => game.Map.Defences.Count(line=>line.side>0);
            var a=ClearSite(game,Siltline.Works.Sandbags,squad.Position+new Vector2(3,6),new Vector2(8,0));
            var b=a+new Vector2(8,0);
            var stock=game.Company.Supplies;
            int plansBefore=game.Company.Works.Count;
            var linePath=new List<Vector2>{a,b};
            var noBuilders=new List<Group>();
            var wall=Siltline.Works.Sandbags;
            game.Company.Supplies=Skirmish.Price(wall,Vector2.Distance(a,b))-1;
            var shortfall=game.Commission(game.Company,wall,a,linePath,0,noBuilders,false);
            var waiting=game.Company.Works[^1];
            Require(shortfall.Success && game.Company.Works.Count==plansBefore+1 &&
                !waiting.Funded && waiting.CancellationRefund==0 && game.Company.PaidIn(waiting)==game.Company.Inbound.Remaining,"a full-length plan short of supplies did not wait for them");
            game.Cancel(waiting);
            Require(game.Company.Supplies==waiting.Paid-1,"cancelling an unpaid plan paid something back");
            game.Company.Supplies=stock;
            var invalid=game.Commission(game.Company,wall,a,new List<Vector2>{a},0,noBuilders,false);
            Require(!invalid.Success && !invalid.Shortage && game.Company.Works.Count==plansBefore &&
                game.Company.Supplies==stock,"a missing endpoint was treated as a shortage or charged");
            Require(game.Commission(wall,a,linePath,0,null,false)==null,"sandbag order");
            int Allowed() => 20*(70+game.Company.Works.Sum(w=>game.WorkSeconds(w)));
            for (int t=Allowed();t>0 && Ours()==0;t--) game.Tick();
            Require(Ours()>0,"sandbags never appeared");
            for (int t=0;t<20*60 && game.Company.Works.Count>0;t++) game.Tick();
            Require(game.Company.Works.Count==0,"sandbags not finished");

            var nest=ClearSite(game,Works.MGNest,vale.home+new Vector2(-2,30));
            Require(game.Commission(Works.MGNest,nest,nest)==null,"first job");
            var bunker=ClearSite(game,Works.Bunker,nest+new Vector2(8,4));
            Require(game.Commission(Works.Bunker,bunker,bunker)==null,"second job");
            for (int t=0;t<20*60 && game.Company.Works[0].Done==0;t++) game.Tick();
            Require(game.Company.Works.Count==2 && game.Company.Works[0].Done>0 && game.Company.Works[1].Done==0,
                "one machine must work on exactly one site");
            Require(game.Help(game.Company.Works[0],new[]{game.Groups[0]})==null && game.Help(game.Company.Works[1],new[]{squad})==null,"squads could not help");
            Structure Built(Vector2 at,string model) => BuiltAt(game,at,model);
            for (int t=Allowed();t>0 && game.Company.Works.Count>0;t--) game.Tick();
            Require(Built(nest,"MGNest")!=null && Built(bunker,"Bunker")!=null,"queued jobs incomplete");

            var clinic=ClearSite(game,Works.Clinic,vale.home+new Vector2(-14,-20));
            Require(game.Commission(Works.Clinic,clinic,clinic)==null,"clinic order");
            for (int t=Allowed();t>0 && game.Company.Works.Count>0;t--) game.Tick();
            Require(game.Sites.Exists(site=>site.Type==Works.Clinic),"clinic never opened "+WorkTrace(game,game.Company));

            List<Vector2> Branch(Vector2 start) { var from=start+new Vector2(10,2.5f); return new List<Vector2>{ from, from+new Vector2(6,12), from+new Vector2(2,22) }; }
            Vector2 straight=default;
            for (int i=0;i<600;i++)
            {
                var p=vale.home+new Vector2(Mathf.Cos(i*2.39996f),Mathf.Sin(i*2.39996f))*(14+i*.2f);
                // Keep the end used by Branch clear of automatic connections
                // to the completed buildings.
                var line=new List<Vector2>{p,p+Vector2.right*10};
                if (game.PlanLine(game.Company,Works.Trench,line,out _,out _,out var end)==null &&
                    !end.Attached && game.CheckPath(Works.Trench,Branch(p))==null) { straight=p; break; }
            }
            Require(straight!=default,"no clear ground for the trench pair");
            string error=game.Commission(Siltline.Works.Trench,straight,straight+new Vector2(10,0));
            Require(error==null,"first trench: "+error);
            var first=game.WorksInProgress[game.WorksInProgress.Count-1];
            for (int t=0;t<20*60 && game.WorksInProgress.Contains(first);t++) game.Tick();
            Require(first.Dug>=10,"first trench incomplete");
            var branch=Branch(straight);
            error=game.Commission(Works.Trench,branch[0],branch,0,null,false,shape:TrenchShape.Zigzag);
            Require(error==null,"branch trench: "+error);
            var job=game.WorksInProgress[game.WorksInProgress.Count-1];
            float gap=float.MaxValue;
            foreach (var cut in game.Map.Cuts) gap=Mathf.Min(gap,Battlefield.DistanceToLine(job.Path[0],cut.a,cut.b));
            Require(gap<.05f && job.Path.Count>4,$"branch joined ({gap:F2} m) and zigzags ({job.Path.Count} points) at {straight}, first {first.Start} to {first.End}, branch {branch[0]} snapped to {job.Path[0]}");

            // Units standing on a new site step aside.
            var yard=ClearSite(game,Siltline.Works.Bunkhouse,squad.Position+new Vector2(0,-4));
            game.Move(squad,yard);
            game.AdvanceSeconds(25);
            Require(game.Commission(Siltline.Works.Bunkhouse,yard,null,0,null,false)==null,"bunkhouse site on the squad");
            var project=game.WorksInProgress.Find(w => w.Type==Siltline.Works.Bunkhouse);
            // The machine finishes the branch trench first, and how long that takes is its own bucket's business.
            for (int t=Allowed();t>0 && project?.Done==0;t--) game.Tick();
            Require(project!=null && project.Progress>0,"bunkhouse failed to start "+WorkTrace(game,game.Company));
            int inside=0;
            string who="";
            for (int i=0;i<squad.People.Length;i++)
                if (project.Away(game.FriendlyMotion(squad,i,1).Position)<.01f)
                {
                    ++inside;
                    var person=game.Teams(1)[squad.Id].People[i];
                    who+=$" {person.Duty} walking {person.Walking} goal {project.Away(person.Goal):F1} m out {person.Health};";
                }
            Require(inside==0,$"{inside} still standing on the site:{who} at {game.Ticks*Skirmish.Step:F0} s");
            for (int t=Allowed();t>0 && game.WorksInProgress.Contains(project);t--) game.Tick();
            Require(game.Sites.Exists(site=>site.Type==Works.Bunkhouse),"bunkhouse never opened");
            return $"sandbags, queued nest and bunker, clinic, bunkhouse and a {job.Path.Count}-point zigzag branch";
        }

        // The resident force builds and recruits from its own trucks and comes for
        // the company; an FOB nobody defends falls to whoever stands in it.
        static string Battle(Vale vale)
        {
            var game=new Skirmish(vale);
            var alder=game.Company.Yard;
            int units=0;
            float nearest=float.MaxValue;
            // Twelve minutes on the 320 m district: its three checkpoints and the
            // walk to the FOB stretch with the map, and so does the time allowed.
            int ticks=20*720*FieldSize.Standard.Width/320;
            // Recruits can replace the dead, and both treatment and repairs erase visible wounds.
            // Somebody pulled out of a cab brings along the wound he got in his seat.
            var fielded=new Dictionary<Person,int>();
            var crew=new Dictionary<Person,int>();
            int seats=0;
            void SampleLosses()
            {
                foreach (var p in game.People)
                {
                    fielded.TryAdd(p,p.Injuries);
                    if (p.Team.Stats.Human) continue;
                    crew.TryGetValue(p,out int prior);
                    seats+=Math.Max(0,p.Crew.Wounded-prior);
                    crew[p]=p.Crew.Wounded;
                }
            }
            int reached=-1;
            for (int t=0;t<ticks && game.Winner==0;t++)
            {
                game.Tick();
                SampleLosses();
                if (t%20!=0) continue;
                units=Mathf.Max(units,game.ResidentDesk.Units.Count);
                // Whoever can take it comes for it, not only riflemen.
                foreach (var g in game.ResidentDesk.Units)
                    if (g.Stats.CanCapture && g.Ready && (g.Position-alder).magnitude<nearest)
                    {
                        nearest=(g.Position-alder).magnitude;
                        reached=game.Ticks;
                    }
            }
            string state=$"winner {game.Winner} at {game.Ticks*Skirmish.Step:F0} s, supplies {game.Rival.Supplies:F0}, sites";
            foreach (var site in game.Rival.Sites) state+=" "+site.Type;
            state+=", works";
            foreach (var w in game.Rival.Works) state+=$" {w.Type} {w.Progress:P0} stalled {w.Stalled}";
            foreach (var t in game.Teams(-1)) state+=$" {t.Role} '{t.Response}';";
            state+=" log:";
            for (int i=Mathf.Max(0,game.ResidentDesk.Log.Count-12);i<game.ResidentDesk.Log.Count;i++) state+=" | "+game.ResidentDesk.Log[i].Text;
            Require(units>=8,"resident force fielded only "+units+" units");
            Require(nearest<100,$"no attack came nearer than {nearest:F0} m to FOB Alder: {state}");

            int killed=0,wounded=seats,destroyed=0;
            foreach (var (p,before) in fielded)
            {
                bool dead=p.Health==Condition.Dead;
                if (p.Team.Stats.Human)
                {
                    if (dead) ++killed;
                    // An instant kill has no separate wound. Bleeding follows a prior injury.
                    wounded+=p.Injuries-before-(dead && p.Bleeding<p.AidDeadline ? 1 : 0);
                }
                else if (dead) ++destroyed;
            }
            var history=game.BattleEvents;
            int Count(BattleOutcome kind) => history.Count(e=>e.Kind==kind);
            Require(Count(BattleOutcome.Killed)==killed && Count(BattleOutcome.Wounded)==wounded &&
                Count(BattleOutcome.VehicleDestroyed)==destroyed &&
                history.All(e=>e.Actor.Side!=0 && e.Tick>0 && e.Tick<=game.Ticks) &&
                history.Select(e=>e.Tick).SequenceEqual(history.Select(e=>e.Tick).OrderBy(t=>t)),
                $"losses {killed}/{wounded}/{destroyed}, recorded {Count(BattleOutcome.Killed)}/"+
                $"{Count(BattleOutcome.Wounded)}/{Count(BattleOutcome.VehicleDestroyed)}");

            // Keep the raiders on the yard for the whole capture, without a planner calling them away.
            var raid=vale.Duel();
            foreach (var g in raid.Groups) raid.Move(g,raid.Company.Yard+new Vector2(0,40));
            raid.AdvanceSeconds(25);
            // The defenders have left the capture area but are still within rifle range.
            Require(raid.DirectFire(raid.Headquarters.Units,null,true,out _,out _)==null,"defenders could not cease fire");
            var raiders=raid.Stage(-1,Role.Line,raid.Company.Yard+new Vector2(9,0));
            raid.Stop(raiders.group);
            for (int t=0;t<Production.TicksPerSecond*Site.CaptureSeconds && raid.Winner==0;t++) raid.Tick();
            Require(raid.Company.Sites[0].Lost && raid.Winner==-1,"an undefended FOB held out");
            return $"resident force fielded {units} units and came within {nearest:F0} m at {reached*Skirmish.Step:F0} s; undefended FOB taken; {killed} killed, {wounded} wounds, vehicle losses {destroyed}";
        }

        // ---- Adversarial checks: a long scripted battle, determinism and edge cases. ----

        // A scripted player for the soak and determinism checks. It builds, recruits,
        // attacks and falls back through the same public calls the HUD uses, with
        // its own seeded dice, and mixes in careless orders: off the
        // map, into buildings, stops, holds and cancelled work.
        sealed class Player
        {
            readonly Skirmish game;
            uint seed;
            int phase;
            public int Orders;

            public Player(Skirmish game,uint seed) { this.game=game; this.seed=seed|1; }

            float Roll() { seed^=seed<<13; seed^=seed>>17; seed^=seed<<5; return (seed&0xffffff)/16777216f; }
            int Pick(int n) => Mathf.Min(n-1,(int)(Roll()*n));
            Vector2 Anywhere() => new Vector2(Roll()*(FieldSize.Standard.Width+40)-20,Roll()*(FieldSize.Standard.Height+40)-20);

            bool Planned(Works type)
            {
                foreach (var w in game.WorksInProgress) if (w.Type==type) return true;
                return false;
            }

            void Build(Works type,Vector2 near)
            {
                for (int i=0;i<160;i++)
                {
                    float angle=i*2.39996f, reach=6+i*.35f;
                    var p=near+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                    if (game.CheckWork(type,p,p)!=null) continue;
                    if (game.Commission(type,p,p)==null) ++Orders;
                    return;
                }
            }

            void Line(Works type,Vector2 at)
            {
                var along=new Vector2(Roll()-.5f,Roll()-.5f).normalized*(6+Roll()*16);
                if (game.Commission(type,at,at+along)==null) ++Orders;
            }

            void Order(Group g,Vector2 at)
            {
                if (game.Move(g,at)) ++Orders;
            }

            public void Act()
            {
                var home=game.Company.Yard;
                var enemy=game.Rival.Sites[0].Position;
                var groups=game.Groups;
                if (game.Personnel==0 && game.Own.Draft==DeliverySchedule.Recruits && !Planned(Works.Bunkhouse))
                    Build(Works.Bunkhouse,home+new Vector2(-4,26));
                else if (Roll()<.4f)
                {
                    var roles=new[]{ Role.Line,Role.Line,Role.Line,Role.Guard,Role.Medic,game.Company.LightTransport,
                        Role.Hauler,Role.Ambulance,Role.IFV,Role.AntiArmor,Role.Sniper,Role.Drone };
                    if (game.Enqueue(roles[Pick(roles.Length)])==null) ++Orders;
                }
                if (Roll()<.12f)
                {
                    var kinds=new[]{ Works.Trench,Works.Trench,Works.Sandbags,Works.Wire,Works.TankTraps };
                    Line(kinds[Pick(kinds.Length)],home+new Vector2(18+Roll()*40,(Roll()-.5f)*70));
                }
                if (Roll()<.06f && game.Supplies>180)
                {
                    var kinds=new[]{ Works.ForwardBase,Works.Bunkhouse,Works.Bunker,Works.MGNest,Works.Clinic,Works.Outpost,Works.Depot,
                        Works.Relay };
                    Build(kinds[Pick(kinds.Length)],home+new Vector2(24+Roll()*70,(Roll()-.5f)*90));
                }
                if (Roll()<.04f && game.WorksInProgress.Count>0) game.Cancel(game.WorksInProgress[Pick(game.WorksInProgress.Count)]);
                // Every minute the fighting units attack FOB Thorn or fall back to
                // a line in front of FOB Alder; badly hurt units always go home.
                ++phase;
                if (phase%6==0)
                {
                    bool attack=phase%12==0;
                    foreach (var g in groups)
                    {
                        if (!game.CanOrder(g) || !g.Stats.Human) continue;
                        var spread=new Vector2((g.Id%4-1.5f)*9,(g.Id/4%3-1)*9);
                        Order(g,g.Wounded*2>=g.People.Length ? home+spread*.5f : attack ? enemy+spread : home+new Vector2(35,0)+spread);
                    }
                }
                // Careless orders to a random unit.
                if (groups.Count>0 && Roll()<.6f)
                {
                    var g=groups[Pick(groups.Count)];
                    switch (Pick(6))
                    {
                        case 0: Order(g,Anywhere()); break;
                        case 1: game.Stop(g); ++Orders; break;
                        case 2: var b=game.Structures[Pick(game.Structures.Count)]; if (game.Garrison(g,b)) ++Orders; break;
                        case 3: var towns=game.Map.Layout.towns; Order(g,towns[Pick(towns.Length)].point); break;
                        case 4: if (game.WorksInProgress.Count>0) Order(g,game.WorksInProgress[Pick(game.WorksInProgress.Count)].Focus); break;
                        default: Order(g,game.Structures[Pick(game.Structures.Count)].Center); break;
                    }
                }
            }
        }

        // Fifty simulated minutes of both sides building, recruiting, attacking
        // and retreating, with the scripted player's careless orders mixed in.
        // Battles that end early are replaced by a fresh one with a new seed.
        static string Soak(Vale vale)
        {
            var longRun=StressRun(vale,50,0x51e7u);
            Debug.Log(longRun);
            Debug.Log(StressRun(vale,10,317u));
            Debug.Log(StressRun(vale,10,911u));
            return longRun;
        }

        static bool soakWarmed;

        static string StressRun(Vale vale,int minutes,uint seed)
        {
            const int minute=60*Production.TicksPerSecond;
            const int baseline=2*minute;
            int Total=minutes*minute;
            Require(Total>baseline,"soak needs a heap window after the first two minutes");
            // Warm the editor's first-use compilation on a separate battle before measuring.
            if (!soakWarmed)
            {
                soakWarmed=true;
                var warm=new Skirmish(vale);
                var script=new Player(warm,seed);
                for (int t=0;t<8*minute && warm.Winner==0;t++)
                {
                    if (warm.Ticks%200==0) script.Act();
                    warm.Tick();
                }
            }
            using var measurements=new LoadChecks.Measurements($"soak seed {seed}");
            Skirmish last=null;
            long heapStart=0;
            double worst=0, spent=0;
            int battles=0, wins=0, losses=0, played=0, orders=0, peak=0, peakShots=0, peakGrenades=0, peakRadio=0, maxStuck=0, maxBlocked=0;
            long peakCells=0;
            long movingTicks=0, delayedTicks=0, heldTicks=0;
            int longestFoot=0, longestWheel=0, peakLog=0;

            // Mono can treat stale stack words as heap pointers. Return from
            // each battle before sampling the final heap so that its temporary
            // references expire while the last game and measurements stay live.
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            void PlayBattle()
            {
                var game=last=new Skirmish(vale);
                uint playerSeed=seed+(uint)battles*7919u;
                var player=new Player(game,playerSeed);
                ++battles;
                var goal=new List<Vector2>();
                var best=new List<float>();
                var route=new List<float>();
                var since=new List<int>();
                var blocked=new List<int>();
                var wrecks=new Dictionary<Person,(Vector2 at,float speed)>();
                while (played<Total && game.Winner==0)
                {
                    if (game.Ticks%200==0) player.Act();
                    long cells=game.Map.Routes.Expanded;
                    measurements.Tick(game);
                    double cost=Timings.Last(Timings.Part.Tick);
                    // Take the baseline after two simulated minutes across all battles.
                    if (played+1==baseline) heapStart=GC.GetTotalMemory(true);
                    peakCells=Math.Max(peakCells,game.Map.Routes.Expanded-cells);
                    spent+=cost;
                    worst=Math.Max(worst,cost);
                    ++played;
                    var people=game.People;
                    while (goal.Count<people.Count) { goal.Add(default); best.Add(0); route.Add(0); since.Add(game.Ticks); blocked.Add(0); }
                    for (int i=0;i<people.Count;i++)
                    {
                        var p=people[i];
                        if (!float.IsFinite(p.Position.x) || !float.IsFinite(p.Position.y) || !float.IsFinite(p.Facing.x) ||
                            !float.IsFinite(p.Facing.y) || !float.IsFinite(p.Velocity.x) || !float.IsFinite(p.Velocity.y))
                            Require(false,$"{p.ReportName} has an invalid position at {game.Seconds:F0} s");
                        var travel=p.Team.Stats.Travel;
                        if (travel!=Travel.Foot && p.Health==Condition.Dead)
                        {
                            if (!wrecks.TryGetValue(p,out var lay)) wrecks.Add(p,(p.Position,p.Velocity.magnitude));
                            else if (lay.at!=p.Position || p.Velocity!=Vector2.zero)
                            {
                                // Hit on the move it rolls out, slower with every step. After that only a tracked vehicle right against it moves a wreck.
                                float speed=p.Velocity.magnitude;
                                bool rolls=lay.speed>0 && speed<lay.speed && (lay.at-p.Position).magnitude<=lay.speed*Skirmish.Step+.01f;
                                Require(rolls || p.Velocity==Vector2.zero && (lay.at-p.Position).sqrMagnitude<.5f*.5f &&
                                    people.Any(o=>o.Mobile && o.Driver is { Tracked:true } by &&
                                        Routes.Gap(by.Half,o.Facing,p.Driver.Half,p.Facing,o.Position-p.Position)<.2f),
                                    $"{p.ReportName} drove after destruction at {game.Seconds:F0} s");
                            }
                            wrecks[p]=(p.Position,p.Velocity.magnitude);
                        }
                        if (!p.Inside && !p.Team.Safe && !p.Team.Isolated &&
                            !p.Cleared && (p.Driver==null ? !game.Map.Routes.Free(p.Position,travel) :
                                game.Map.Routes.Hits(p.Position,p.Facing,p.Driver.Half-Vector2.one*.05f))) ++blocked[i];
                        else blocked[i]=0;
                        maxBlocked=Mathf.Max(maxBlocked,blocked[i]);
                        if (blocked[i]>60) Require(false,$"{p.ReportName} ({p.Team.Role}, {p.Health}, {p.Duty}) stood in blocked ground at {p.Position} for 3 s, at {game.Seconds:F0} s of battle {battles}");
                        bool moving=p.Mobile && p.Walking && !p.Pinned && !p.Inside &&
                            (p.Duty is Duty.Moving or Duty.Returning or Duty.SeekingShelter or Duty.Carrying or Duty.Assisting);
                        // Progress: nearer the destination, or less of the route
                        // left to drive (a detour round a building is progress too).
                        float d=(p.Position-p.Destination).magnitude, left=p.RouteLeft;
                        // A stop has no route left: whatever route the walker sets off on
                        // again counts from its own length, not from that zero.
                        if (!moving || (goal[i]-p.Destination).sqrMagnitude>1) { goal[i]=p.Destination; best[i]=d; route[i]=moving ? left : float.MaxValue; since[i]=game.Ticks; }
                        else if (d<best[i]-1 || left<route[i]-1) { best[i]=Mathf.Min(best[i],d); route[i]=Mathf.Min(route[i],left); since[i]=game.Ticks; }
                        maxStuck=Mathf.Max(maxStuck,game.Ticks-since[i]);
                        // Count people-ticks, not whole-game ticks. An agreed
                        // yield still costs time, but isn't a stationary walker.
                        if (moving)
                        {
                            int gap=game.Ticks-since[i];
                            ++movingTicks;
                            if (travel==Travel.Foot) longestFoot=Mathf.Max(longestFoot,gap);
                            else longestWheel=Mathf.Max(longestWheel,gap);
                            if (gap>=200)
                            {
                                ++delayedTicks;
                                if (p.Driver?.Waiting==true) ++heldTicks;
                            }
                        }
                        if (game.Ticks-since[i]==560)
                        {
                            string near="";
                            if (travel==Travel.Foot)
                            {
                                near=$", {p.Team.Accepted.Kind} order {p.LastOrder}/{p.Team.LastOrder} to {p.Goal}, building {p.Building?.Model} {p.Building?.Door}, trench {p.InTrench}, dive {p.DiveUntil}, {p.Health} {p.Stance}, armor {p.ArmorAlert(game.Ticks)}, aim {p.Target?.Position}, fire {p.FireUntil}, steer {p.Steering}, duty {p.Team.Work?.Type}";
                                foreach (var q in people)
                                    if (q!=p && (q.Position-p.Position).sqrMagnitude<16)
                                        near+=$"; {q.ReportName} at {q.Position} {q.Health} {q.Duty}";
                            }
                            Debug.Log($"Congestion: {p.ReportName} at {game.Seconds:F1}s: {p.Trace(game.Map.Routes)}{near}");
                        }
                        if (game.Ticks-since[i]==60*Production.TicksPerSecond) Debug.Log($"{p.ReportName} ({p.Team.Role}) made no progress for 60 s, at {game.Seconds:F0} s of battle {battles}: {p.Trace(game.Map.Routes)}");
                    }
                    if (game.Ticks%100!=0) continue;
                    peak=Mathf.Max(peak,people.Count);
                    peakShots=Mathf.Max(peakShots,game.Shots.Count);
                    peakRadio=Mathf.Max(peakRadio,game.radios.Sum(radio=>radio.Backlog));
                    peakGrenades=Mathf.Max(peakGrenades,game.Grenades.Count);
                    Require(game.Headquarters.Contacts.Count<=people.Count && game.ResidentDesk.Contacts.Count<=people.Count,"contacts outgrew the battlefield");
                    peakLog=Math.Max(peakLog,Math.Max(game.Headquarters.Log.Count,game.ResidentDesk.Log.Count));
                    foreach (var f in new[]{ game.Company,game.Rival })
                    {
                        Require(f.Supplies>=0 && f.Personnel>=0,$"side {f.Side} overspent: {f.Supplies} supplies, {f.Personnel} personnel");
                        int reservations=0;
                        foreach (var item in f.Queue)
                        {
                            reservations+=item.Units;
                            Require(item.BlockedSince<0 || item.Waiting || item.UnderAttack ||
                                game.Ticks-item.BlockedSince<=(Production.RefundSeconds+1)*Production.TicksPerSecond,"blocked order never refunded");
                        }
                        Require(reservations+f.Claims.Count==f.Reserved,"units on order miscounted");
                    }
                }
                measurements.ReportBattle(game,playerSeed);
                orders+=player.Orders;
                if (game.Winner>0) ++wins;
                else if (game.Winner<0) ++losses;
            }

            while (played<Total) PlayBattle();
            double average=spent/played;
            long grown=GC.GetTotalMemory(true)-heapStart;
            measurements.Report(last);
            return $"soak seed {seed}: {minutes} min over {battles} battles ({wins} won, {losses} lost, {battles-wins-losses} unresolved), {orders} player orders, peak {peak} people, {peakShots} tracers, {peakGrenades} grenades, radio backlog {peakRadio}, log {peakLog}, "+
                $"longest stall {maxStuck*Skirmish.Step:F0} s (foot {longestFoot*Skirmish.Step:F1}, wheel {longestWheel*Skirmish.Step:F1}), "+
                $"10s+ delay {delayedTicks}/{movingTicks} moving unit-ticks ({heldTicks} yielding), longest in blocked ground {maxBlocked} ticks, "+
                $"{average:F3} ms per tick (worst {worst:F1}), at most {peakCells} route cells in a tick; "+
                $"{measurements.Summary}, heap {grown/1048576.0:+0.0;-0.0} MB";
        }

        // Two battles given the same orders at the same ticks stay identical.
        static string Determinism(Vale vale)
        {
            var a=new Skirmish(vale);
            var b=new Skirmish(vale);
            var first=new Player(a,77);
            var second=new Player(b,77);
            int compared=0;
            for (int t=0;t<20*60*8;t++)
            {
                if (a.Ticks%200==0) { first.Act(); second.Act(); }
                a.Tick();
                b.Tick();
                if (t%100!=0) continue;
                Require(a.StateHash()==b.StateHash(),$"runs diverged by {a.Seconds:F0} s");
                ++compared;
            }
            Require(a.People.Count>20,"the determinism run did nothing");
            return $"identical over {compared} samples, {a.People.Count} people";
        }

        static Vector2 OpenGround(Skirmish game,Vector2 near,float radius)
        {
            for (int i=0;i<900;i++)
            {
                float angle=i*2.39996f, reach=i*.25f;
                var p=near+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*reach;
                if (!game.Map.Size.Inside(p,radius+2) || !game.Map.Routes.Reachable(p,game.Map.Yard,Travel.Foot)) continue;
                bool open=true;
                for (int y=-(int)radius;y<=radius && open;y++)
                for (int x=-(int)radius;x<=radius && open;x++)
                    if (x*x+y*y<=radius*radius && (!game.Map.Routes.Free(p+new Vector2(x,y),Travel.Wheel) || game.Map.Rail(p+new Vector2(x,y)))) open=false;
                if (open) return p;
            }
            throw new InvalidOperationException("Field check failed: no open ground near "+near);
        }

        static void Ring(Skirmish game,Works type,Vector2 center,float radius,int side=1)
        {
            for (int i=0;i<24;i++)
            {
                float a=i*Mathf.PI*2/24, b=(i+1)*Mathf.PI*2/24;
                game.Map.Fence(type,center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius,center+new Vector2(Mathf.Cos(b),Mathf.Sin(b))*radius,side);
            }
        }

        static Section Crew(Skirmish game,Group g) => game.Sections(1)[g.Id];

        // Edge cases, each from a fresh battle.
        static string Edges(Vale vale)
        {
            var results=new List<string>
            {
                SquadLoss(vale), CancelConstruction(vale), LostMuster(vale), SiteOnEnemies(vale),
                StrayOrders(vale), WalledOff(vale), BlockedTruck(vale), CrowdedPoint(vale), SharedCorridor(vale),
                CollapseWithOverflow(vale), Bankrupt(vale), CapturedHousing(vale)
            };
            return string.Join(", ",results);
        }

        static string SquadLoss(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            game.AdvanceSeconds(20);
            var site=ClearSite(game,Works.Bunkhouse,vale.home+new Vector2(-4,26));
            Require(game.Commission(Works.Bunkhouse,site,site)==null,"bunkhouse order");
            var job=game.WorksInProgress[0];
            // Wait for the machine to reach the work face before killing the squad.
            for (int i=0;i<70*Production.TicksPerSecond && job.Progress==0;i++) game.Tick();
            Require(job.Progress>0 && job.LastWorkTick==game.Ticks,"bunkhouse never started / "+game.ExcavatorStatus(job));
            foreach (var p in Crew(game,game.Groups[0]).People) p.Health=Condition.Dead;
            for (int t=20*(10+game.WorkSeconds(job));t>0 && game.WorksInProgress.Contains(job);t--) game.Tick();
            Require(game.Sites.Exists(s=>s.Type==Works.Bunkhouse),"losing a squad stopped work at base");
            Require(game.Own.Count==game.OpeningCount-1,$"lost squad still counted ({game.Own.Count} units)");
            return "base construction survived squad loss";
        }

        static string CancelConstruction(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            game.AdvanceSeconds(20);
            var site=ClearSite(game,Works.Clinic,vale.home+new Vector2(10,22));
            float supplies=game.Supplies;
            int people=game.Personnel;
            Require(game.Commission(Works.Clinic,site,site)==null,"clinic order");
            game.Cancel(game.WorksInProgress[0]);
            Require(game.Supplies==supplies && game.Personnel==people,"immediate cancel refund");
            Require(game.Commission(Works.Clinic,site,site)==null,"cancelled site unavailable");
            var job=game.WorksInProgress[0];
            // The law asked here starts with the first bucket, however long the machine takes to drive there.
            // The same guard against a machine that never comes as for a conversion.
            for (int t=0;t<90*Production.TicksPerSecond && job.Done==0;t++) game.Tick();
            Require(job.Done>0,"no excavator reached the clinic "+WorkTrace(game,game.Company));
            float before=game.Supplies;
            // Recruits arrive while the machine drives there, so the people are counted now.
            int free=game.Personnel;
            int refund=job.CancellationRefund;
            Require(refund>0 && refund<job.Paid,"expected partial refund "+WorkTrace(game,game.Company));
            game.Cancel(job);
            game.Cancel(job);
            Require(game.Supplies==before+refund && game.Personnel==free+job.StaffNeeded && game.WorksInProgress.Count==0,
                "partial cancellation refunded the wrong amount");
            return "immediate and partial cancellation";
        }

        // A forward base where units muster falls: recruits muster at a base still held.
        static string LostMuster(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            game.AdvanceSeconds(20);
            game.Company.Supplies+=600;
            game.Company.Personnel+=60;
            var spot=ClearSite(game,Works.ForwardBase,vale.home+new Vector2(60,10));
            game.Complete(new Assignment{ Type=Works.ForwardBase,Side=1,Start=spot,End=spot });
            game.SetBase(1);
            Require(game.Deploy(Role.Medic,out var first)==null && (first.Position-spot).magnitude<30,"muster at the new base");
            foreach (var g in game.Groups) game.Move(g,vale.home+new Vector2(-6,0));
            game.AdvanceSeconds(30);
            game.StageCheck(-1,Role.Line,spot+new Vector2(4,0));
            for (int t=0;t<20*40 && !game.Sites[1].Lost;t++) game.Tick();
            Require(game.Sites[1].Lost && game.Winner==0,"forward base not taken");
            Require(game.Deploy(Role.Medic,out var later)==null,"recruit after the loss");
            Require((later.Position-game.Sites[0].Position).magnitude<30,$"recruits mustered at the lost base: {later.Position}");
            return "muster moved off a lost base";
        }

        // A building finished on top of enemy soldiers, standing and wounded,
        // leaves nobody inside its walls.
        static string SiteOnEnemies(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var spot=OpenGround(game,vale.home+new Vector2(14,36),8);
            var enemy=game.StageCheck(-1,Role.Line,spot);
            enemy.People[3].Wound(true);
            enemy.People[4].Health=Condition.Dead;
            game.Complete(new Assignment{ Type=Works.Bunkhouse,Side=1,Start=spot,End=spot });
            foreach (var p in enemy.People)
                Require(game.Map.Routes.Free(p.Position,Travel.Foot),$"{p.Name} ({p.Health}) left inside the new bunkhouse");
            return "enemies under a new building stepped off";
        }

        // Orders off the map and into a building.
        static string StrayOrders(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var crew=game.Groups[0];
            Require(game.Move(crew,new Vector2(-40,vale.home.y)),"an order off the map edge was refused");
            // The yard can be farther from the edge than a minute on foot.
            // Allow the straight walk plus time for the route around scenery.
            int walk=Mathf.CeilToInt(crew.Position.x/crew.Stats.Speed);
            game.AdvanceSeconds(10);
            for (int t=0;t<20*(walk+30) && (crew.Pending || crew.EnRoute);t++) game.Tick();
            Require(crew.Position.x<6 && !crew.EnRoute,$"crew did not reach the map edge: {crew.Position} {crew.Activity}");
            Structure house=null;
            foreach (var b in game.Structures) if (b.Model=="Farm" && (house==null || (b.Center-vale.home).sqrMagnitude<(house.Center-vale.home).sqrMagnitude)) house=b;
            Require(game.Move(crew,house.Center),"an order into a farmhouse was refused");
            walk=Mathf.CeilToInt(Vector2.Distance(crew.Position,house.Center)/crew.Stats.Speed);
            for (int t=0;t<20*(walk+60) && (crew.Pending || crew.EnRoute);t++) game.Tick();
            foreach (var p in Crew(game,crew).People)
                Require(game.Map.Routes.Free(p.Position,Travel.Foot) && (p.Position-house.Center).magnitude<14,$"{p.Name} stopped at {p.Position}, {(p.Position-house.Center).magnitude:F0} m from the farmhouse");
            return "edge and farmhouse orders";
        }

        // A point walled off by wire, and one ringed by tank traps for a carrier:
        // the unit stops at the nearest point it can reach and says so.
        static string WalledOff(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            game.Company.Supplies+=600;
            game.Company.Personnel+=60;
            game.AdvanceSeconds(20);
            var pen=OpenGround(game,vale.home+new Vector2(30,-30),9);
            Ring(game,Works.Wire,pen,7);
            Require(game.Deploy(Role.Line,out var squad)==null,"squad");
            Require(game.Deploy(game.Company.LightTransport,out var carrier)==null,"light transport");
            var walls=OpenGround(game,vale.home+new Vector2(26,40),12);
            Ring(game,Works.TankTraps,walls,10);
            game.AdvanceSeconds(3);
            int searches=game.Map.Routes.Searches;
            Require(game.Move(squad,pen),"order into the wire");
            Require(game.Move(carrier,walls),"order into the tank traps");
            game.AdvanceSeconds(90);
            int used=game.Map.Routes.Searches-searches;
            foreach (var p in Crew(game,squad).People)
                Require(!p.Walking && (p.Position-pen).magnitude>6.5f && (p.Position-pen).magnitude<16,$"{p.Name} at {(p.Position-pen).magnitude:F1} m, walking {p.Walking}");
            var truck=Crew(game,carrier).Leader;
            Require(!truck.Walking && (truck.Position-walls).magnitude<18,$"carrier at {(truck.Position-walls).magnitude:F1} m, walking {truck.Walking}");
            Require(squad.Reply==OrderReply.Short && squad.Feedback?.Contains("short")==true,"no word of the wire: "+squad.Feedback);
            Require(carrier.Reply==OrderReply.Short && carrier.Feedback?.Contains("short")==true,"no word of the tank traps: "+carrier.Feedback);
            Require(used<120,$"{used} route searches while walled off");
            return $"walled off, stopped short with {used} searches";
        }

        // A forward base's road cut by tank traps: the truck waits without
        // replanning every tick, and the command post hears the road is cut.
        static string BlockedTruck(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            game.Company.Supplies+=500;
            game.Company.Personnel+=20;
            var spot=ClearSite(game,Works.ForwardBase,vale.home+new Vector2(40,30));
            game.Complete(new Assignment{ Type=Works.ForwardBase,Side=1,Start=spot,End=spot });
            var site=game.Sites[1];
            var truck=game.OwnTruck(site);
            bool Leaving() => truck.Supply.Stage==SupplyStage.Delivering && truck.Leader.Walking && truck.Reserve>0;
            Require(game.Wait(Leaving,120),"truck never left");
            Ring(game,Works.TankTraps,spot,15);
            int searches=game.Map.Routes.Searches, load=truck.Reserve, stock=site.Ammo;
            game.AdvanceSeconds(60);
            Require(!site.Linked && truck.Supply.Status=="Road blocked" && site.Ammo==stock && truck.Reserve==load,"truck drove through tank traps: "+truck.Leader.Trip());
            Require(game.Map.Routes.Searches-searches<40,$"the blocked truck kept replanning, {game.Map.Routes.Searches-searches} searches");
            Require(game.Headquarters.Log.Exists(d=>d.Kind==DeskUpdate.RoadBlocked && d.Text.Contains(site.Name)),"road cut not reported");
            Require(!float.IsNaN(truck.Position.x) && game.Map.Routes.Free(truck.Position,Travel.Wheel),"truck lost");
            return "blocked truck waits";
        }

        // Thirty units sent to one point spread out instead of standing on each other.
        static string CrowdedPoint(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var point=OpenGround(game,vale.home+new Vector2(-14,46),12);
            var crowd=new List<Section>();
            // Two rifle squads, one medic and two anti-armor teams per row, 126 walkers.
            for (int i=0;i<30;i++)
            {
                var start=OpenGround(game,vale.home+new Vector2(-30+(i%5)*6,-20-(i/5)*8),2);
                crowd.Add(game.StageCheck(1,i%5<2 ? Role.Line : i%5==2 ? Role.Medic : Role.AntiArmor,start));
            }
            game.Tick();
            foreach (var s in crowd) game.Move(game.Groups[s.Id],point);
            game.AdvanceSeconds(100);
            var everyone=new List<Person>();
            foreach (var s in crowd) everyone.AddRange(s.People);
            float closest=float.MaxValue, far=0;
            int walking=0;
            string who="";
            foreach (var p in everyone)
            {
                if (p.Walking) { ++walking; who+=$" {p.Team.Role} {p.Duty} at {p.Position} next {p.Destination} {(p.Position-p.Destination).magnitude:F1} m left, {p.StepsLeft} legs, stall {p.Stall}, {p.Velocity.magnitude:F2} m/s, pinned {p.Pinned} dive {p.DiveUntil-game.Ticks} helper {p.Helper!=null} {p.Health} {p.Stance};"; }
                Require(game.Map.Routes.Free(p.Position,Travel.Foot),p.Name+" in blocked ground");
                if ((p.Position-point).magnitude>far) { far=(p.Position-point).magnitude; who=$" farthest {p.Team.Call} {p.Duty} short {p.Short} stalled {p.Stalled} at {p.Position}"; }
                foreach (var q in everyone) if (q!=p) closest=Mathf.Min(closest,(p.Position-q.Position).magnitude);
            }
            foreach (var v in game.People) if (v.Team.Stats.Travel==Travel.Wheel) who+=$" vehicle {v.Team.Call} at {v.Position} facing {v.Facing};";
            var spot=new Vector2(59,97.6f);
            string grid="";
            for (int y=2;y>=-2;y--) { grid+=" |"; for (int x=-3;x<=3;x++) grid+=game.Map.Routes.Free(spot+new Vector2(x,y),Travel.Foot)?".":"#"; }
            who+=grid;
            Require(walking==0,$"{walking} of {everyone.Count} still walking after 100 s:"+who);
            Require(closest>.55f,$"two people {closest:F2} m apart at the crowded point");
            Require(far<30,$"crowd spread {far:F0} m from the point:"+who);
            return $"{everyone.Count} at one point, closest {closest:F2} m, within {far:F0} m";
        }

        // Constrain opposing traffic to a single lane.
        static string SharedCorridor(Vale vale)
        {
            var layout=CheckTerrain.Open();
            var game=new Skirmish(layout,CheckStage.InTheYard());
            var center=vale.home+Vector2.up*52;
            for (int x=-14;x<=14;x++)
            for (int side=-1;side<=1;side+=2)
                game.Map.Routes.Block(center+new Vector2(x,side*3),.51f,Travel.Foot|Travel.Wheel);
            var west=center-new Vector2(22,0);
            var east=center+new Vector2(22,0);
            game.Map.Routes.Nearest(west,Travel.Wheel,out west,6);
            game.Map.Routes.Nearest(east,Travel.Wheel,out east,6);
            var carrier=game.StageCheck(1,Role.Warden,east);
            var squad=game.StageCheck(1,Role.Line,west);
            var rear=game.StageCheck(1,Role.Line,west-Vector2.right*6);
            var walkers=new List<Person>(squad.People);
            walkers.AddRange(rear.People);
            game.Tick();
            game.Move(game.Groups[carrier.Id],west-new Vector2(10,0));
            game.Move(game.Groups[squad.Id],east+new Vector2(10,0));
            game.Move(game.Groups[rear.Id],east+new Vector2(5,0));
            float closest=float.MaxValue;
            int overlaps=0;
            string log="";
            var truck=carrier.Leader;
            for (int t=0;t<20*90;t++)
            {
                game.Tick();
                foreach (var p in walkers)
                {
                    var d=p.Position-truck.Position;
                    float along=Vector2.Dot(d,truck.Facing), side=Mathf.Abs(Vector2.Dot(d,Vector2.Perpendicular(truck.Facing)));
                    closest=Mathf.Min(closest,d.magnitude);
                    if (Mathf.Abs(along)<2.6f && side<1.25f && ++overlaps<6)
                        log+=$" t{t} {p.Name} {p.Duty} walk {p.Walking} v {p.Velocity.magnitude:F1} steer {p.Steering.magnitude:F1} hw {p.Headway:F2} along {along:F1} side {side:F1} truck v {truck.Velocity.magnitude:F1} hw {truck.Headway:F2} walk {truck.Walking} at {truck.Position};";
                }
            }
            Require(overlaps==0,$"people inside the carrier's hull for {overlaps} person-ticks (closest {closest:F2} m):"+log);
            Require((truck.Position-west).magnitude<16,$"carrier stuck at {truck.Position}");
            int over=0;
            foreach (var p in walkers) if ((p.Position-east).magnitude<20) ++over;
            Require(over>=10,$"only {over} of {walkers.Count} crossed the lane");
            return $"lane shared, closest {closest:F1} m";
        }

        // A building collapses while some of its garrison are walking in and the
        // overflow waits outside: nobody keeps trying to get in.
        static string CollapseWithOverflow(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            game.AdvanceSeconds(60);
            // Fund all four sections at the current roster price. This check
            // exercises overflow and collapse, not the opening economy.
            var line=Profile.Roster[(int)Role.Line];
            game.Company.Supplies=Mathf.Max(game.Company.Supplies,4*game.Company.UnitCost(Role.Line));
            game.Company.Personnel=Mathf.Max(game.Company.Personnel,4*line.Personnel);
            Require(game.Deploy(Role.Line,out var squad)==null,"squad");
            var sections=new List<Group>{squad};
            var occupants=new List<Person>(Crew(game,squad).People);
            for (int i=1;i<4;i++)
            {
                Require(game.Deploy(Role.Line,out var extra)==null,"overflow section");
                sections.Add(extra);
                occupants.AddRange(Crew(game,extra).People);
            }
            Structure house=null;
            foreach (var b in game.Structures)
                if (b.Model=="Farm" && b.TwoStorey && b.Capacity<occupants.Count && (house==null || (b.Door-squad.Position).sqrMagnitude<(house.Door-squad.Position).sqrMagnitude)) house=b;
            foreach (var section in sections) Require(house!=null && game.Garrison(section,house),"hold order");
            for (int t=0;t<20*120 && house.Inside<house.Capacity;t++) game.Tick();
            Require(house.Inside==house.Capacity,$"only {house.Inside}/{house.Capacity} reached the house");
            game.AdvanceSeconds(8);
            Require(occupants.Exists(p=>p.Inside && p.Lift>1),"no upstairs occupants");
            Require(occupants.FindAll(p=>!p.Inside && game.Map.Routes.Free(p.Position,Travel.Foot)).Count==occupants.Count-house.Capacity,
                "overflow did not stay on walkable ground outside");
            int injuries=0;
            foreach (var p in occupants) injuries+=p.Injuries;
            int capacity=house.Capacity;
            house.PendingDamage=1;
            game.AdvanceSeconds(4);
            Require(house.Capacity<capacity && house.Capacity>0 && !house.Collapsed,"missing intermediate structural damage");
            game.AdvanceSeconds(10);
            Require(house.Collapsed,"damage progression stopped");
            var report=game.Headquarters.Log.Find(d=>d.Urgent && d.Position==house.Center);
            Require(report.Text!=null && report.Text.Contains("collapsed"),"old capacity report survived the collapse");
            foreach (var p in occupants) injuries-=p.Injuries;
            Require(injuries==0,"empty surroundings: collapse inflicted uniform injury");
            game.AdvanceSeconds(3);
            int searches=game.Map.Routes.Searches;
            game.AdvanceSeconds(30);
            foreach (var p in occupants)
            {
                Require(!p.Inside && p.Building==null,$"{p.Name} still tied to the rubble ({p.Duty})");
                Require(game.Map.Routes.Free(p.Position,Travel.Foot),$"{p.Name} in the rubble");
            }
            Require(game.Map.Routes.Searches-searches<30,"people kept walking to the rubble");
            Require(squad.Feedback!=null && squad.Feedback.Contains("collapsed"),"collapse not reported: "+squad.Feedback);
            foreach (var section in sections)
                Require(!section.Posted,"a collapsed building kept the crew reserved");
            return "collapse with overflow";
        }

        // A tank fires one heavy round at a time: never a burst, at least six
        // seconds between rounds, and only after its turret has had time to
        // swing onto the target.
        static string TankGun()
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat);
            // Mid-map, out of range of both yards' opening squads.
            var at=game.Map.Size.Center;
            var tank=game.StageCheck(1,Role.Tank,at);
            // The target stands off the tank's side: the turret has to swing.
            Section target;
            // Keep targets available for successive reloads even when the first HE round hits.
            void Line()
            {
                target=game.StageCheck(-1,Role.Line,at+new Vector2(0,40));
                foreach (var member in target.People)
                    member.Position=member.Previous=member.Goal=target.Destination+Vector2.up*(member.Slot*12);
            }
            Line();
            foreach (var p in tank.People) p.Facing=Vector2.right;
            int start=game.Ticks, first=-1, last=-1, rounds=0, belts=0, shortest=int.MaxValue;
            for (int i=0;i<20*60;i++)
            {
                // A minute of fire needs a minute of targets, however well the first rounds land.
                if (!Array.Exists(target.People,p=>p.Mobile)) Line();
                game.Tick();
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side<0) continue;
                    Require(shot.Vehicle==tank.Id,"visible round not linked to the firing vehicle");
                    // Every gun fires its own ammunition. The machine guns cover
                    // the reload, so only the main gun is timed below.
                    bool main=shot.Mount==VehicleMount.Main;
                    var fitted=main ? Weapon.Cannon : Array.Find(tank.Vehicle.Secondary,m=>m.Id==shot.Mount).Weapon;
                    Require(shot.Weapon==fitted,$"the tank's {shot.Mount} gun fired {shot.Weapon}");
                    if (!main) { ++belts; continue; }
                    if (first<0) first=shot.Tick;
                    if (last>=0) shortest=Mathf.Min(shortest,shot.Tick-last);
                    last=shot.Tick;
                    ++rounds;
                }
            }
            Require(rounds>=3 && belts>0,$"the tank fired {rounds} rounds and {belts} from its machine guns in a minute");
            Require(shortest>=120,$"two tank rounds only {shortest} ticks apart");
            Require(first-start>=40,$"the tank fired {first-start} ticks after the target appeared, before its turret could swing 90 degrees");
            return $"{rounds} rounds in a minute, first after {(first-start)*Skirmish.Step:F1} s, at least {shortest*Skirmish.Step:F1} s apart, {belts} from its machine guns";
        }

        // Check the 60 mm tube's limits and flight, then measure all six impacts
        // for effect with and without an observer. Fragments hurt people standing
        // in the open far more than people lying flat.
        static void MobileFire(Vale flat,Faction faction,Role role,bool smoke)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:faction));
            var stats=Profile.Roster[(int)role];
            var crew=game.StageCheck(1,role,new Vector2(260,300));
            var group=game.Groups[crew.Id];
            var gun=crew.Leader;
            var origin=gun.Position;
            var target=origin+Vector2.right*(role==Role.TOS1A ? 160 : 320);
            if (smoke) game.StageCheck(1,Role.Line,target);
            game.AdvanceTicks(4);
            var limits=stats.RangeFor(faction);
            Require(game.OffRange(group,group.Position+Vector2.right*(limits.min-1)) &&
                game.OffRange(group,group.Position+Vector2.right*(limits.max+1)),
                role+" accepted a shot beyond its envelope");
            if (!stats.CanScreen)
                Require(game.FireMission(group,target,true)!=null && !group.Pending,role+" accepted smoke");
            Require(!smoke || game.MissionDanger(group,target),"screen fixture lost the nearby friendly squad");
            var order=new BattleOrder(Request.Mission,group,flag:smoke) { Point=target };
            int start=game.Ticks;
            Require(LanStateChecks.Transfer(game,game,order).Apply(game).Ok,role+" radio order failed");
            int expected=role==Role.Mortar ? 3 : stats.MissionRounds;
            int fired=0,impacts=0,first=-1,last=-1;
            float sweep=0;
            var initial=gun.Ammo;
            for (int t=0;t<1800 && impacts<expected;t++)
            {
                game.Tick();
                if (game.Ticks<crew.PackUntil) Require(gun.Position==origin,role+" moved before packing finished");
                foreach (var shot in game.Shells)
                {
                    if (shot.Source!=role || shot.Side!=1) continue;
                    if (shot.Tick==game.Ticks)
                    {
                        Require(shot.Smoke==smoke && shot.Launch && !shot.Adjusting,role+" wrong payload");
                        if (first<0) first=game.Ticks;
                        else if (role==Role.Badger)
                            Require(game.Ticks-last==(faction==Faction.China ? 120 : 75),faction+" mortar carrier cadence");
                        else if (role==Role.Sokol)
                            Require(game.Ticks-last==240,faction+" howitzer cadence");
                        else if (role==Role.Mortar)
                            Require(game.Ticks-last>=Skirmish.EffectInterval,"Foot crew used the mounted smoke drill");
                        if (role is Role.Himars or Role.TOS1A)
                        {
                            bool guided=role==Role.Himars;
                            Require(initial==(guided ? 6 : 24) && shot.TubeIndex==fired && shot.Seen(true).TubeIndex==fired &&
                                shot.Charge==(guided ? BlastCharge.HeavyRocket : BlastCharge.Thermobaric) &&
                                (fired==0 || game.Ticks-last==(guided ? 150 : 10)) &&
                                (shot.Landing.Ground()-target).magnitude<(guided ? 5 : 14),
                                role+" lost its tube, payload, firing interval or aim");
                        }
                        if (role==Role.Branik)
                        {
                            Require(initial==12 && shot.TubeIndex==fired && shot.Seen(true).TubeIndex==fired,
                                "Type 63 launch or burst lost its physical tube");
                            float lane=fired switch { 0=>-12,1=>4,2=>-4,_=>12 };
                            Require(Mathf.Abs(shot.Landing.Ground().y-target.y-lane)<8,
                                "Rocket pair left the marked road crossing");
                        }
                        if (role==Role.Katyusha)
                        {
                            Require(initial==40 && shot.TubeIndex==fired && shot.Seen(true).TubeIndex==fired,
                                "Grad launch or burst lost its physical tube");
                            var hit=shot.Landing.Ground()-target;
                            bool near=fired<expected/2;
                            Require(shot.Charge==BlastCharge.Rocket && (near ? hit.x<0 : hit.x>0) &&
                                (fired==0 || game.Ticks-last==10) &&
                                (fired%(expected/2)==0 || (near ? hit.y>sweep : hit.y<sweep)),
                                $"Katyusha missed its sweep on rocket {fired+1} at {hit}");
                            sweep=hit.y;
                        }
                        last=game.Ticks;
                        ++fired;
                        if (role==Role.Badger && smoke && fired==expected)
                            Require(crew.LaidAt<0 && crew.PackUntil==last+stats.PackTicks &&
                                game.Move(group,origin+Vector2.right*30),"Badger did not pack on the last smoke shot");
                    }
                    if (shot.Explosion==game.Ticks && shot.Burst) ++impacts;
                }
            }
            Require(first-start>=stats.SetTicks && fired==expected && impacts==expected,
                $"{role} fired {fired}, landed {impacts}, first at {first-start}");
            if (smoke)
                // A squad in a fight elsewhere on the map may throw smoke of its own.
                Require(game.Map.Smoke.Count(c=>(c.Origin.Ground()-target).magnitude<Skirmish.IncomingRadius)==expected && !game.Map.ClearSmoke(
                    (target-Vector2.right*12).World(1),(target+Vector2.right*12).World(1)),
                    role+" failed to cut sight through the crossing");
            if (!Profile.Battery(role)) return;
            var close=Skirmish.Barrage(role,faction,limits.min,true,0);
            var far=Skirmish.Barrage(role,faction,limits.max,true,0);
            Require((role==Role.Himars ? close.Along==far.Along : close.Along<far.Along) &&
                far.Axis90.x>=far.Axis90.y && far.Across>0,role+" invalid dispersion");
            for (int i=0;i<stats.MissionRounds;i++)
            {
                float lane=far.Lane(i,stats.MissionRounds).magnitude;
                Require(lane<=far.SweepRadius && lane+far.Axis90.x<=far.Radius,
                    role+" aimed lane or warning falls outside its envelope");
            }
            if (role is Role.Badger or Role.Sokol)
            {
                var observed=Skirmish.Barrage(role,faction,limits.max,true,1);
                Require(observed.Offset<far.Offset && observed.Along<far.Along && observed.Miss<far.Miss,
                    role+" did not retain the correction");
            }
            Require(!Town.CanHold(gun) && !game.CanDirectFire(group) && gun.Ammo==initial-fired &&
                crew.NextMortar>game.Ticks && crew.Mission==null,role+" bypassed its firing cycle");
            // After receiving the order, the light rack should finish its two pairs before the tracked mortar is ready.
            if (role==Role.Branik)
                Require(last-crew.LaidAt+stats.SetTicks<Profile.Roster[(int)Role.Badger].SetTicks,
                    "Rocket truck lost its quick strike advantage");
            int cost=fired*stats.RoundCost, stock=cost-1;
            if (role==Role.Badger)
                Require(fired==4 && cost==40 && crew.NextMortar==last+35*Production.TicksPerSecond &&
                    (smoke ? crew.PackUntil==last+stats.PackTicks && (gun.Position-origin).sqrMagnitude>4 :
                        crew.LaidAt==first && crew.PackUntil==0),
                    "Badger lost its reload, packed after HE or failed to move under smoke");
            if (role==Role.Katyusha)
                Require(fired==16 && last-first==150 && cost==320 &&
                    crew.NextMortar==last+150*Production.TicksPerSecond,"Katyusha firing or supply cycle");
            if (role==Role.Himars)
                Require(fired==2 && cost==150 && crew.NextMortar==last+110*Production.TicksPerSecond,"HIMARS firing or supply cycle");
            if (role==Role.TOS1A)
                Require(fired==8 && cost==240 && crew.NextMortar==last+100*Production.TicksPerSecond,"TOS-1A firing or supply cycle");
            Require(gun.ReloadVehicle(ref stock,cost)==cost-stats.RoundCost && gun.Ammo==initial-1 &&
                stock==stats.RoundCost-1,role+" paid for a partial round");
            ++stock;
            Require(gun.ReloadVehicle(ref stock,cost)==stats.RoundCost && stock==0 && gun.Ammo==initial,
                role+" failed to restore its last round");
            if (smoke) return;
            int ready=crew.NextMortar;
            Require(game.FireMission(group,target)==null,role+" could not queue next mission");
            game.AdvanceTicks(100);
            Require(gun.Ammo==initial && crew.NextMortar==ready && crew.Mission!=null,role+" reset cooldown by retargeting");
            Require(game.Move(group,gun.Position+Vector2.right*30),role+" could not break off");
            for (int t=0;t<200 && crew.PackUntil<=game.Ticks;t++) game.Tick();
            Require(crew.Mission==null && crew.PackUntil>game.Ticks,role+" skipped packing");
            var position=gun.Position;
            while (game.Ticks+1<crew.PackUntil) game.Tick();
            Require(gun.Position==position,role+" drove with the mount deployed");
            game.AdvanceTicks(160);
            Require((gun.Position-position).sqrMagnitude>4,role+" never left the firing position");
            Debug.Log($"{role} fired {fired} in {(last-first)*Skirmish.Step:F1} s, {cost} stores to replace, packed and moved");
        }

        static void SwitchBadgerRounds(Vale flat)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.TownControl,versus:true));
            var crew=game.StageCheck(1,Role.Badger,game.Company.Yard+Vector2.right*30);
            var group=game.Groups[crew.Id];
            var mark=crew.Position+Vector2.right*240;
            Require(game.FireMission(group,mark,true)==null,"Badger refused smoke");
            for (int i=0;i<400 && crew.VolleySpent==0;i++) game.Tick();
            int first=game.Ticks;
            Require(crew.VolleySpent==1 && game.FireMission(group,mark)==null,"Badger could not switch to HE");
            for (int i=0;i<100 && crew.VolleySpent==1;i++) game.Tick();
            Require(crew.VolleySpent==2 && !game.Shells[^1].Smoke && game.Ticks-first==75 &&
                crew.Mission?.Rounds==2,"Switching payload reset the firing interval or salvo");

            var line=game.StageCheck(1,Role.Line,crew.Position+Vector2.up*20);
            var mission=crew.Mission;
            int impact=game.Shells[^1].Explosion, stock=crew.Leader.Ammo;
            var toggle=new BattleOrder(Request.HoldFire,flag:true) { Teams=new(){game.Groups[line.Id],group} };
            var pause=LanStateChecks.Transfer(game,game,toggle).Apply(game);
            Require(pause.HoldingFire && pause.Directed==2 && line.HoldFire && crew.HoldFire,
                "mixed hold fire left the battery firing");
            while (game.Ticks<impact) game.Tick();
            Require(game.Shells[^1].Burst && crew.Leader.Ammo==stock && crew.Mission==mission && mission.Rounds==2,
                "hold fire recalled an airborne shell or spent the next round");
            var resume=toggle.Apply(game);
            Require(resume.Ok && !line.HoldFire && !crew.HoldFire,"mixed fire order did not resume");
            game.Tick();
            Require(crew.Mission==mission && mission.Rounds==1 && crew.Leader.Ammo==stock-1,
                "resuming the battery lost its place in the salvo");
        }

        static void BreakSalvo(Vale flat,Role role)
        {
            var game=new Skirmish(flat,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:Profile.BatteryFaction(role)));
            var at=new Vector2(260,300);
            var crew=game.StageCheck(1,role,at);
            int capacity=crew.Stats.StoresFor(crew.Equipment);
            var group=game.Groups[crew.Id];
            var target=at+Vector2.right*320;
            void Report(int key,Vector2 point) =>
                game.Headquarters.Receive(new Sighting(key,game.Ticks,"Scout",point,Vector2.down,Role.Line),game.Ticks);
            Report(9001,target);
            Report(9002,target+Vector2.right*2);
            Report(9003,target+Vector2.up*2);
            for (int i=0;i<600 && crew.VolleySpent==0;i++) game.Tick();
            Require(crew.Mission is { Ordered:false } && crew.VolleySpent==1,"no automatic rocket salvo on cluster");

            // Only the far end of the rack pattern puts this squad in danger.
            game.StageCheck(1,Role.Line,target+Vector2.up*(role==Role.Katyusha ? 73 : 55));
            game.AdvanceTicks(20);
            Require(crew.Mission==null && crew.Leader.Ammo==capacity-1 && game.MissionDanger(group,target),
                "second automatic rocket endangered newly arrived infantry");
            int next=crew.NextMortar;
            Require(game.FireMission(group,target)==null,"warned manual rocket order refused");
            while (game.Ticks<next-1) game.Tick();
            Require(crew.Leader.Ammo==capacity-1 && crew.Mission is { Ordered:true },"order bypassed the firing interval");
            for (int i=0;i<200 && crew.Mission!=null;i++) game.Tick();
            int fired=crew.Stats.MissionRounds;
            Require(crew.Leader.Ammo==capacity-fired && crew.VolleySpent==fired &&
                crew.Mission==null && crew.NextMortar==crew.VolleyReset,
                "retargeting reset the firing sequence or skipped the rack cooldown");

            // Two small turns together exceed the original mounting arc.
            Vector2 Turn(float degrees) => at+new Vector2(Mathf.Cos(degrees*Mathf.Deg2Rad),Mathf.Sin(degrees*Mathf.Deg2Rad))*320;
            int load=fired*crew.Stats.RoundCost, stock=load;
            Require(crew.Leader.ReloadVehicle(ref stock,stock)==load,"rocket rack did not refill");
            Require(game.FireMission(group,Turn(18))==null,"small correction refused");
            for (int i=0;i<120 && crew.Mission==null;i++) game.Tick();
            Require(crew.Mission!=null && crew.PackUntil<=game.Ticks,"small correction packed up the launcher");
            Require(game.FireMission(group,Turn(36))==null,"large correction refused");
            for (int i=0;i<120 && crew.PackUntil<=game.Ticks;i++) game.Tick();
            Require(crew.PackUntil>game.Ticks && crew.LaidAt<0 && crew.Leader.Ammo==capacity,
                "small corrections walked the firing arc around the launcher");
        }

        static void RocketOpening(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,supplies:100,versus:true,
                alderFaction:Faction.Frontier,thornFaction:Faction.Frontier));
            var sides=new[]{game.Company,game.Rival};
            for (int trip=0;trip<4;trip++) game.AdvanceSeconds(game.Inbound.Remaining);
            foreach (var side in sides)
                Require(game.CheckRecruit(side,Role.Sokol,false,null,out _) is { Success:true, Shortage:false } &&
                    game.CheckRecruit(side,Role.Katyusha,false,null,out _).Missing==MissingResource.Supplies,
                    "Fourth delivery should afford the howitzer alone");
            game.AdvanceSeconds(DeliverySchedule.Period);
            foreach (var side in sides)
                Require(game.OrderUnit(side,Role.Katyusha)==null && side.Supplies==0 &&
                    side.Personnel==DeliverySchedule.YardBeds-3,"Fifth delivery did not fund a full rocket crew at "+side.Yard);
            game.AdvanceSeconds(Skirmish.Duration(Role.Katyusha));
            foreach (var side in sides)
                Require(game.Sections(side.Side)[side.Count-1].Role==Role.Katyusha,"Rocket truck missing at "+side.Yard);
        }

        static Vector2 OpenFooting(Skirmish game,Vector2 near)
        {
            Require(game.Map.Routes.Nearest(near,Travel.Foot,out var open,12),"no open ground near "+near);
            return open;
        }

        static string Mortars(Vale vale)
        {
            foreach (var (army,min,max) in new[]{(Faction.Union,17,872),(Faction.Frontier,20,1068),
                (Faction.China,70,1175),(Faction.FreeTowns,25,775)})
            {
                bool Reach(int range) => Skirmish.Ballistics(army,range,out _,out _,out _);
                Require(!Reach(min-1) && Reach(min) && Reach(max) && !Reach(max+1),army+" mortar range");
            }
            Require(Skirmish.Ballistics(Faction.Union,100,out _,out float steep,out float near) && steep>78*Mathf.Deg2Rad && near>10 && near<15,
                $"100 m: {steep*Mathf.Rad2Deg:F0} degrees, {near:F1} s");
            Require(Skirmish.Ballistics(Faction.Union,560,out _,out float elevation,out float far) && far>14 && far<21 && elevation>=45*Mathf.Deg2Rad,
                $"560 m: {elevation*Mathf.Rad2Deg:F0} degrees, {far:F1} s");
            Require(Skirmish.Ballistics(Faction.Union,750,out _,out float angleAtLimit,out float flightAtLimit) &&
                flightAtLimit>15 && flightAtLimit<18 && angleAtLimit<85.2f*Mathf.Deg2Rad,
                $"750 m: {angleAtLimit*Mathf.Rad2Deg:F0} degrees, {flightAtLimit:F1} s");
            var flat=CheckTerrain.Flat();
            RocketOpening(vale);
            MobileFire(flat,Faction.Union,Role.Badger,true);
            MobileFire(flat,Faction.Union,Role.Badger,false);
            MobileFire(flat,Faction.China,Role.Badger,false);
            MobileFire(flat,Faction.Frontier,Role.Sokol,false);
            MobileFire(flat,Faction.China,Role.Sokol,false);
            MobileFire(flat,Faction.Frontier,Role.Katyusha,false);
            MobileFire(flat,Faction.Frontier,Role.TOS1A,false);
            MobileFire(flat,Faction.Union,Role.Himars,false);
            MobileFire(flat,Faction.FreeTowns,Role.Branik,false);
            MobileFire(flat,Faction.Union,Role.Mortar,true);
            SwitchBadgerRounds(flat);
            BreakSalvo(flat,Role.Branik);
            BreakSalvo(flat,Role.Katyusha);
            (int adjusting,int effect,float worst,float mean,int first,float impact,float volley,int close,float drift,float nearest) Mission(
                Vale layout,Vector2 from,Vector2 to,bool observed=false,Faction faction=Faction.Union,bool deployed=false)
            {
                var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:faction));
                var at=OpenFooting(game,from);
                var target=OpenFooting(game,to);
                var crew=game.StageCheck(1,Role.Mortar,at);
                if (observed) game.StageCheck(1,Role.Line,OpenFooting(game,target+new Vector2(0,-85)));
                var team=game.Groups[crew.Id];
                int wait=deployed ? Skirmish.LayTicks+4 : 4;
                game.AdvanceTicks(wait);
                Require(crew.AvailableRounds==18 && crew.AvailableRounds==crew.Stats.RoundCapacityFor(crew.Equipment),"inconsistent foot mortar load");
                Require(game.OffRange(team,team.Position+Vector2.up*(crew.Stats.RangeFor(crew.Equipment).min-1)),"a mission inside the minimum range counts as in range");
                Require(game.FireMission(team,target)==null,"fire mission refused");
                int start=game.Ticks, firstRound=-1, adjust=0, ffe=0, close=0;
                float impact=0,volley=0;
                float worst=0,total=0,nearest=float.PositiveInfinity;
                Vector2 offset=default;
                var counted=new HashSet<int>();
                for (int t=0;t<20*240 && ffe<Skirmish.EffectRounds;t++)
                {
                    game.Tick();
                    foreach (var round in game.Shells)
                    {
                        if (round.Side!=crew.Side || round.Explosion!=game.Ticks || !counted.Add(round.Tick)) continue;
                        float elapsed=(game.Ticks-start)*Skirmish.Step;
                        if (firstRound<0) { firstRound=round.Tick; impact=elapsed; }
                        float flight=round.Flight*Skirmish.Step;
                        Require(flight>10 && flight<20,$"a {Vector2.Distance(at,target):F0} m round flew {flight:F1} s");
                        if (round.Adjusting) { ++adjust; continue; }
                        if (ffe==0) volley=elapsed;
                        ++ffe;
                        var delta=round.Landing.Ground()-target;
                        offset+=delta;
                        float miss=delta.magnitude;
                        nearest=Mathf.Min(nearest,miss);
                        if (miss<=12) ++close;
                        total+=miss;
                        worst=Mathf.Max(worst,miss);
                    }
                }
                return (adjust,ffe,worst,total/Skirmish.EffectRounds,firstRound-start,impact,volley,close,
                    offset.magnitude/Skirmish.EffectRounds,nearest);
            }
            var startPoint=new Vector2(80.5f,50.5f);
            var endPoint=new Vector2(80.5f,264.5f);
            var seen=Mission(flat,startPoint,endPoint,observed:true);
            Require(seen.first>=Skirmish.LayTicks,$"the first round left {seen.first} ticks after the order, before the tube was laid");
            Require(seen.effect==Skirmish.EffectRounds,$"{seen.effect} rounds fired for effect");
            Require(seen.adjusting>=1 && seen.adjusting<=6,$"{seen.adjusting} adjusting rounds with an observer");
            Require(seen.worst<=Skirmish.MortarAccuracy && seen.mean<8,
                $"observed salvo missed by {seen.mean:F1} m on average, worst {seen.worst:F1} m");
            var blind=Mission(flat,startPoint,endPoint);
            Require(blind.adjusting==1 && blind.effect==Skirmish.EffectRounds,
                $"unobserved: {blind.adjusting} adjusting, {blind.effect} for effect");
            Require(blind.worst<=Skirmish.MortarAccuracy && blind.mean<14,
                $"blind salvo missed by {blind.mean:F1} m on average, worst {blind.worst:F1} m");

            // Use the actual roads, buildings and sight lines. The two adjacent
            // towns straddle the old flight-time jump. The FOB is farther back.
            var towns=vale.towns;
            var market=towns.Single(t=>t.name=="Salt Market").point;
            string Across(Vector2 origin,Faction faction)
            {
                var run=Mission(vale,origin,market,faction:faction,deployed:true);
                string report=$"{faction} {Vector2.Distance(origin,market):F0} m: first {run.impact:F1}s, volley {run.volley:F1}s, "+
                    $"mean/worst {run.mean:F1}/{run.worst:F1} m, {run.close}/{run.effect} within 12 m, "+
                    $"centre {run.drift:F1} m, nearest {run.nearest:F1} m";
                // Six hits inside a broad circle can all miss the same street.
                Require(run.adjusting==1 && run.effect==Skirmish.EffectRounds && run.close>run.effect/2 &&
                    run.drift<=BlastCharge.Mortar.Core && run.nearest<=BlastCharge.Mortar.Core &&
                    run.worst<=Skirmish.MortarAccuracy && run.impact<=25 && run.volley-run.impact<=20,report);
                return report;
            }
            string quarry=Across(towns.Single(t=>t.name=="Quarry").point,Faction.Frontier);
            string wells=Across(towns.Single(t=>t.name=="West Wells").point,Faction.Union);
            string baseFire=Across(vale.home+Vector2.right*16,Faction.FreeTowns);

            // Put the baseplate just beyond the reported team's range limit.
            // Hold setup until the order arrives, then force an outward miss.
            var edges=new Skirmish(flat);
            void Limit(Vector2 at,float distance,float shift)
            {
                var crew=edges.StageCheck(1,Role.Mortar,at);
                var group=edges.Groups[crew.Id];
                var target=group.Position+Vector2.right*distance;
                var outward=Vector2.right*Mathf.Sign(shift);
                crew.Baseplate=group.Position-outward*.9f;
                crew.Lay=Vector2.right;
                crew.LaidAt=edges.Ticks+Skirmish.LayTicks;
                Require(edges.OffRange(group,target+outward) && !group.Pending,
                    $"accepted a mission beyond the {distance} m limit");
                Require(edges.FireMission(group,target)==null,$"{distance} m mission refused");
                for (int i=0;i<120 && crew.Mission==null;i++) edges.Tick();
                Require(crew.Mission?.Target==target,$"{distance} m mission lost on delivery");
                crew.Mission.Offset=Vector2.right*shift;
                crew.LaidAt=edges.Ticks;
                int before=edges.Shells.Count;
                edges.Tick();
                Require(edges.Shells.Count==before+1,$"{distance} m mission did not fire after an outward correction");
                var shell=edges.Shells[before];
                float flight=shell.Flight*Skirmish.Step;
                Require(flight>10 && flight<20,$"{distance} m mission flew for {flight:F1} s");
                Require(Vector2.Dot(shell.Landing.Ground()-target,outward)>0,$"{distance} m miss clipped to the range ring");
            }
            var reach=Profile.Roster[(int)Role.Mortar].RangeFor(edges.Company.Faction);
            Limit(new Vector2(820.5f,540.5f),reach.min,-8);
            Limit(new Vector2(45.5f,50.5f),reach.max,40);

            // A second shell at the same point bursts below the rim. Measure open
            // ground on a fresh plot each time, keeping both postures at 12 m.
            var range=new Skirmish(flat);
            const int trials=150;
            var subjects=new List<Person>();
            int standHits=0, proneHits=0, tested=0;
            for (int y=40;y<FieldSize.Standard.Height-40 && tested<trials;y+=32)
            for (int x=40;x<FieldSize.Standard.Width-40 && tested<trials;x+=32)
            {
                var point=new Vector2(x+.5f,y+.5f);
                if (!range.Map.ClearPlot(point,15) || range.Map.Bridge(point)) continue;
                if (subjects.Count==0)
                    for (int i=0;i<4;i++) subjects.AddRange(range.StageCheck(-1,Role.Line,point).People);
                for (int k=0;k<subjects.Count;k++)
                {
                    var p=subjects[k];
                    float angle=k*2*Mathf.PI/subjects.Count;
                    p.Position=point+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*12;
                    p.Health=Condition.Fit;
                    p.Injuries=0;
                    p.Sheltered=false;
                    p.Stance=k%2==0 ? Stance.Stand : Stance.Prone;
                }
                range.IndexPeople();
                var surface=range.Detonate(point);
                if (tested==0)
                    Require(range.ShellLanding(point,out _).y<surface.y-.1f,"follow-up round missed the new crater floor");
                for (int k=0;k<subjects.Count;k+=2)
                {
                    if (subjects[k].Injuries>0) ++standHits;
                    if (subjects[k+1].Injuries>0) ++proneHits;
                }
                ++tested;
            }
            Require(tested==trials,"insufficient clear ground for independent fragment tests");
            float samples=trials*subjects.Count*.5f;
            float standRate=standHits/samples, proneRate=proneHits/samples;
            Require(standRate>.33f && standRate<.53f,$"{standRate:P0} of people standing 12 m away were hit");
            Require(proneRate*2.2f<standRate,$"lying flat: {proneRate:P0} hit against {standRate:P0} standing");
            return $"observed: {seen.adjusting} adjusting, mean/worst miss {seen.mean:F1}/{seen.worst:F1} m; "+
                $"unobserved {blind.adjusting}+{blind.effect}, mean/worst miss {blind.mean:F1}/{blind.worst:F1} m; "+
                $"{quarry}; {wells}; {baseFire}; "+
                $"hit at 12 m {standRate:P0} standing, {proneRate:P0} prone";
        }

        // Vehicles of either side never end up inside each other, and nobody is
        // left standing inside a parked hull.
        static string HullsApart()
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat);
            var at=new Vector2(60.5f,160.5f);
            var ours=game.StageCheck(1,Role.Tank,at);
            var theirs=game.StageCheck(-1,Role.Tank,at+new Vector2(.6f,.4f));
            var squad=game.StageCheck(1,Role.Line,at+new Vector2(14,0));
            var parked=game.StageCheck(1,Role.Hauler,at+new Vector2(14,12));
            // Reproduce interlocking centres with a second pair on the same axis.
            var center=new Vector2(FieldSize.Standard.Width/2+.5f,FieldSize.Standard.Height/2+.5f);
            var front=game.StageCheck(1,Role.Tank,center);
            var rear=game.StageCheck(1,Role.Tank,center-Vector2.right*2);
            Require(front.Leader.Position==center && rear.Leader.Position==center-Vector2.right*2,
                "expected aligned hulls on open ground");
            var stander=squad.People[0];
            stander.Position=stander.Previous=parked.Leader.Position+parked.Leader.Facing*.4f;
            game.AdvanceTicks(20*20);
            float apart=Vector2.Distance(ours.Leader.Position,theirs.Leader.Position);
            var local=stander.Position-parked.Leader.Position;
            float along=Mathf.Abs(Vector2.Dot(local,parked.Leader.Facing));
            float side=Mathf.Abs(Vector2.Dot(local,Vector2.Perpendicular(parked.Leader.Facing)));
            Require(apart>=2.9f,$"two tanks still overlap {apart:F2} m apart");
            float aligned=Vector2.Distance(front.Leader.Position,rear.Leader.Position);
            Require(aligned>=2.9f,$"aligned tanks still overlap {aligned:F2} m apart");
            Require(along>=2.9f || side>=1.45f,$"a soldier stayed inside a parked truck ({along:F2} m along, {side:F2} m across)");
            return $"tanks {apart:F1} m apart, soldier {Mathf.Max(along-2.9f,side-1.45f):F2} m clear of the truck";
        }

        // A unit's own lines on the radio: its answer to an order, "In
        // position" once it gets there, "Taking fire" once when it comes under
        // fire, and otherwise never more than one line every eight seconds.
        static string RadioCaptions()
        {
            // Open, level ground, so the two squads see each other.
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat);
            var start=OpenFooting(game,new Vector2(40.5f,120.5f));
            var squad=game.StageCheck(1,Role.Line,start);
            var group=game.Groups[squad.Id];
            var lines=new List<(int at,string text)>();
            string own=group.Call+" / ";
            void Run(int ticks)
            {
                for (int i=0;i<ticks;i++)
                {
                    game.Tick();
                    foreach (var d in game.Headquarters.Log)
                        if (d.At==game.Ticks && d.Text.StartsWith(own)) lines.Insert(0,(d.At,d.Text.Substring(own.Length)));
                }
            }
            int Find(string text) => lines.FindIndex(l => l.text.StartsWith(text));
            Run(20);
            var goal=OpenFooting(game,start+new Vector2(0,24));
            int ordered=game.Ticks;
            Require(game.Move(group,goal),"move refused");
            for (int i=0;i<90 && Find("In position")<0;i++) Run(20);
            int answer=Find("Copy"), arrived=Find("In position");
            Require(answer>=0,"no answer to the move order: "+string.Join(" | ",lines.ConvertAll(l => l.text)));
            Require(arrived>=0 && lines[arrived].at>lines[answer].at,"no In position after the answer: "+string.Join(" | ",lines.ConvertAll(l => l.text)));
            int calm=lines.Count;
            // An enemy squad opens up from 45 m.
            var enemy=game.StageCheck(-1,Role.Line,OpenFooting(game,goal+new Vector2(45,0)));
            foreach (var p in enemy.People) p.Facing=Vector2.left;
            float strain=0;
            int incoming=0, opened=game.Ticks;
            // When the enemy fired, with every pause of three seconds or more left out.
            var bursts=new List<(float from,float to)>();
            for (int i=0;i<60;i++)
            {
                Run(20);
                foreach (var p in squad.People) strain=Mathf.Max(strain,p.Strain);
                foreach (var shot in game.Shots)
                {
                    if (shot.Side>=0 || shot.Tick<=game.Ticks-20) continue;
                    ++incoming;
                    float at=(shot.Tick-opened)*Skirmish.Step;
                    if (bursts.Count>0 && at-bursts[^1].to<3) bursts[^1]=(bursts[^1].from,Mathf.Max(at,bursts[^1].to));
                    else bursts.Add((at,at));
                }
            }
            var heard=lines.GetRange(0,lines.Count-calm);
            int fire=heard.FindAll(l => l.text=="Taking fire").Count, pinned=heard.FindAll(l => l.text=="Pinned down").Count;
            Require(fire+pinned>=1,$"never reported coming under fire (strain up to {strain:F2}, about {incoming} rounds at it): "+
                string.Join(" | ",heard.ConvertAll(l => l.text)));
            Require(fire<=1 && pinned<=1,"reported the same fight twice: "+string.Join(" | ",heard.ConvertAll(l => $"{l.text} {(l.at-opened)*Skirmish.Step:F1} s"))+
                $"; rounds at it from {string.Join(" ",bursts.ConvertAll(b => $"{b.from:F1}-{b.to:F1}"))} s");
            var chatter=heard.FindAll(l => l.text is "Taking fire" or "Pinned down" or "In position");
            for (int i=1;i<chatter.Count;i++)
                Require(chatter[i-1].at-chatter[i].at>=160,$"two lines {chatter[i-1].at-chatter[i].at} ticks apart: {chatter[i].text}, {chatter[i-1].text}");
            return $"answer {lines[answer].at-ordered} ticks after the order, in position, then {fire} taking fire and {pinned} pinned down in a minute under fire";
        }

        static string CasualtyLatency(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var group=game.Groups[0];
            var team=Crew(game,group);
            game.AdvanceSeconds(2);
            const int slot=2;
            var member=team.People[slot];
            int start=game.Ticks;
            member.Wound(false);
            Require(game.FriendlyMotion(group,slot,1).Health==Condition.Injured,"injury missing from the live pose");
            Require(group.People[slot].Condition==Condition.Fit,"injury leaked to the desk without a report");
            int local=-1,received=-1;
            for (int i=0;i<90;i++)
            {
                game.Tick();
                if (local<0 && team.LocalReports[slot].Condition==Condition.Injured) local=game.Ticks;
                if (group.People[slot].Condition!=Condition.Injured) continue;
                received=game.Ticks;
                Require(group.People[slot].At>=start && group.People[slot].At<=group.ReportedAt &&
                    group.ReportedAt<=group.ReceivedAt,"casualty timestamps out of order");
                break;
            }
            Require(local>start && received>=local && group.Wounded==1,"casualty missing or duplicated");
            // The dressing is by the wound law, without a medic's kit at worst. The report then has the same allowance as before.
            game.AdvanceSeconds(Mathf.CeilToInt(Laws.AidSeconds(member.WoundSite,Condition.Injured,false))+10);
            Require(group.People[slot].Condition==Condition.Fit && group.Wounded==0,"recovery never reached roster");
            return $"local +{local-start}, headquarters +{received-start} ticks; recovery delivered";
        }

        static void SupersededOrders(Vale vale)
        {
            foreach (var model in Profile.Roster)
            {
                var role=model.Family;
                if (Profile.Retired(role) || Profile.Battery(role)) continue;
                var game=new Skirmish(vale);
                var team=game.StageCheck(1,model,vale.home+Vector2.right*25);
                var unit=game.Groups[team.Id];
                Require(game.Map.Routes.Nearest(team.Position+Vector2.right*24,team.Stats.Travel,out var goal,12) &&
                    game.Move(unit,goal),"move setup "+role);
                game.Stop(unit);
                for (int i=0;i<180+(role==Role.Drone ? CheckStage.DroneUp : 0);i++)
                {
                    game.Tick();
                    Require(team.LastOrder==0 || team.LastOrder==unit.Issued,"superseded move started "+role);
                }
                Require(unit.Holding && team.Holding && team.LastOrder==unit.Issued &&
                    Array.TrueForAll(team.People,p=>!p.Mobile || p.LastOrder==team.LastOrder),"hold never reached "+role);
                if (role==Role.Drone) Require(unit.Scouting,"holding stopped the local patrol");
                Require(game.Move(unit,goal),"could not replace hold "+role);
                int sent=unit.Issued;
                game.Tick();
                int channel=team.FreeChannel;
                Require(game.Move(unit,goal) && unit.Issued==sent && team.FreeChannel==channel,
                    "a repeated click postponed the move "+role);
                game.AdvanceSeconds(5);
                var leader=team.Leader;
                bool flying=leader.Airborne && leader.TravelPending && Vector2.Dot(leader.Velocity,goal-leader.Position)>0;
                Require(!unit.Pending && !unit.Holding && !team.Holding && team.LastOrder==unit.Issued &&
                    (leader.Walking || flying || (team.Position-goal).sqrMagnitude<4),"move did not release "+model.Name);
                Require(game.Move(unit,goal) && unit.Issued==sent+1,"a delivered move swallowed a retry "+role);
                if (role!=Role.Line) continue;
                Require(game.Move(unit,goal,true) && unit.Issued==sent+2,"a run was swallowed as a repeat");
                Require(game.Move(unit,goal,true,Vector2.left) && unit.Issued==sent+3,"new facing was ignored");
                Require(game.Move(unit,vale.home,true,Vector2.left) && unit.Issued==sent+4,"new ground was ignored");
            }
        }

        static void UnitOrders(Vale vale)
        {
            SupersededOrders(vale);
            var halt=new Skirmish(vale);
            var walkers=halt.StageCheck(1,Role.Line,vale.home+Vector2.right*25);
            var moving=halt.Groups[walkers.Id];
            var destination=halt.Structures[0];
            Require(halt.Garrison(moving,destination),"building order refused");
            for (int i=0;i<240 && walkers.Garrison==null;i++) halt.Tick();
            Require(walkers.Garrison==destination && walkers.Leader.Walking && !walkers.Leader.Inside,
                "did not start walking to a post");
            halt.Stop(moving);
            halt.AdvanceSeconds(10);
            Require(!moving.Pending && walkers.Garrison==null && moving.Target<0 &&
                Array.TrueForAll(walkers.People,p=>p.Building==null && !p.Walking),
                "halt on approach kept the old assignment");
            var removed=halt.Structures[1];
            Require(halt.Garrison(moving,removed),"replacement building order refused");
            removed.Integrity=0;
            halt.AdvanceSeconds(5);
            Require(moving.Holding && walkers.Holding && moving.Target<0 && walkers.Garrison==null &&
                moving.Reply==OrderReply.Refused && moving.Feedback.Contains("collapsed"),"lost building released Hold before the order could start");
            var sentries=halt.StageCheck(1,Role.Line,destination.Door);
            var held=halt.Groups[sentries.Id];
            Require(halt.Garrison(held,destination),"second building order refused");
            for (int i=0;i<500 && !sentries.Leader.AtPost;i++) halt.Tick();
            Require(sentries.Leader.AtPost,"never reached a working post");
            halt.Stop(held);
            halt.AdvanceSeconds(10);
            Require(!held.Pending && sentries.Garrison==destination && held.Garrison==destination.Id &&
                sentries.Leader.AtPost,"halt evicted an existing occupant");

            foreach (var role in new[]{Role.Line,Role.Hauler})
            {
                var orders=new Skirmish(vale);
                var section=orders.StageCheck(1,role,new Vector2(38,91));
                var leader=section.Leader;
                var group=orders.Groups[section.Id];
                orders.Tick();
                var heading=Vector2.Perpendicular(leader.Facing);
                Require(orders.Move(group,leader.Position,arrival:heading),"facing refused "+role);
                for (int i=0;i<250;i++)
                {
                    var priorFacing=leader.Facing;
                    orders.Tick();
                    Require(Vector2.Angle(priorFacing,leader.Facing)<(role==Role.Hauler ? 3.1f : Posture.Pace(Stance.Stand)+.1f),"instant turn "+role);
                    if (!group.Pending && Vector2.Dot(leader.Facing,heading)>.999f) break;
                }
                Require(Vector2.Dot(leader.Facing,heading)>.999f,"arrival facing "+role+" "+leader.Facing+" vs "+heading);
                Require(orders.Move(group,leader.Position),"normal order refused");
                orders.AdvanceSeconds(5);
                Require(section.ArrivalOrder==-1,"stale facing "+role);
            }
            var game=new Skirmish(vale);
            var team=game.StageCheck(1,Role.Line,vale.home+Vector2.right*25);
            var g=game.Groups[team.Id];
            Require(!game.SetPosture(game.Groups[2],Stance.Prone) &&
                new BattleOrder(Request.Posture,game.Groups[2],(int)Stance.Prone).Apply(game).Error=="Select infantry first",
                "Vehicle accepted infantry posture or gave the wrong refusal");
            Require(new BattleOrder(Request.Garrison,g).Apply(game).Error=="This building can't be used" && !g.Pending,
                "An unavailable house issued a move or blamed the route");
            foreach (var stance in new[]{ Stance.Crouch, Stance.Stand, Stance.Prone })
            {
                Require(game.SetPosture(g,stance),"Posture rejected");
                Require(game.Posture(g)==stance,"Posture order was lost");
                game.AdvanceSeconds(Mathf.Max(1,team.Leader.Change.End-game.Ticks));
                Require(System.Array.Exists(team.People,p=>p.Stance==stance),"Posture did not hold: "+stance);
            }
            Require(game.Map.Routes.Nearest(team.Position+Vector2.right*12,Travel.Foot,out var goal,10) &&
                game.Move(g,goal),"Move refused");
            game.AdvanceSeconds(2);
            Require(team.Leader.Walking && game.Posture(g)==Stance.Prone,"Move cleared prone order");
            Require(game.SetPosture(g,null),"Could not release stance");
            game.AdvanceSeconds(Mathf.Max(1,team.Leader.Change.End-game.Ticks));
            Require(game.Posture(g)==null && team.Leader.Stance!=Stance.Prone,"Auto did not release stance");
            float before=game.Supplies;
            Require(game.Commission(Works.Trench,goal,goal)!=null && game.Supplies==before,
                "invalid trench charged supplies");
            var start=ClearSite(game,Works.Trench,vale.home+Vector2.up*25,Vector2.right*8);
            int issued=g.Issued;
            Require(game.Commission(Works.Trench,start,start+Vector2.right*8)==null,"dig refused");
            game.AdvanceSeconds(3);
            Require(g.Issued==issued,"digging replaced a squad order");
        }

        static void ShelterOrders(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var house=game.Structures.Where(b=>b.Model=="Farm").OrderBy(b=>(b.Door-vale.home).sqrMagnitude).First();
                        var squad=game.StageCheck(1,Role.Line,house.Door);
            var group=game.Groups[squad.Id];
            Require(game.Garrison(group,house) && game.WorksInProgress.Count==0 && game.Supplies==100,"hold spent supplies");
            game.AdvanceSeconds(20);
            int inside=Mathf.Min(house.Capacity,squad.People.Length);
            Require(house.Inside==inside && house.Fortification==0,"squad did not take up posts");
            float stock=game.Supplies;
            int issued=group.Issued;
            Require(game.Refit(house,Works.Fortify).Error==null && game.Refit(house,Works.Fortify).Error!=null &&
                game.Supplies==stock-Structure.Price,"duplicate fortification charged twice");
            var job=game.WorksInProgress[0];
            // They need no excavator. The garrison keeps its order and its
            // posts on every step of the wait and the work.
            void Hold()
            {
                game.Tick();
                Require(group.Issued==issued && house.Inside==inside,"fortification displaced the garrison");
            }
            Hold();
            Require(job.Done>0 && game.Groups.All(g=>g.PendingWork!=job),"the garrison waited for an excavator "+WorkTrace(game,game.Company));
            for (int t=game.WorkSeconds(job)*Production.TicksPerSecond;t>0;t--) Hold();
            Require(house.Fortification==1 && game.WorksInProgress.Count==0,"direct fortification interrupted a hold");

            var fresh=new Skirmish(vale,CheckStage.InTheYard());
            var team=Crew(fresh,fresh.Groups[0]);
            fresh.Company.Personnel=5;
            fresh.Company.Supplies=Skirmish.Price(Works.Clinic);
            var target=ClearSite(fresh,Works.Clinic,vale.home+Vector2.up*22);
            Require(fresh.Commission(Works.Clinic,target,target)==null,"cancel setup");
            var resting=team.People[1];
            resting.Health=Condition.Injured;
            resting.ReceiveAid(1);
            var pause=resting.Position;
            fresh.Cancel(fresh.WorksInProgress[0]);
            Require(resting.Duty==Duty.Resting,"cancellation interrupted recovery");
            fresh.AdvanceSeconds(3);
            Require(!resting.Walking && resting.Position==pause && resting.AvailableForAid(fresh.Ticks),
                "recovery resumed a cancelled assignment");

            var recovering=fresh.Groups[team.Id];
            var post=fresh.Structures[0];
            Require(fresh.Garrison(recovering,post),"post after cancellation refused");
            for (int t=0;t<120 && team.Garrison==null;t++) fresh.Tick();
            Require(team.Garrison==post && Array.Exists(team.People,p=>p.LastOrder!=team.LastOrder),
                "missed post delivery delay");
            post.Integrity=0;
            fresh.AdvanceSeconds(5);
            Require(team.Garrison==null && recovering.Target<0,
                $"lost post still assigned to crew {team.Garrison?.Name}, map {recovering.Target}, {recovering.Feedback}");
            foreach (var p in team.People)
                Require(p.Building==null && !p.Walking && p.LastOrder==team.LastOrder,
                    $"lost post left {p.Name} on {p.LastOrder}/{team.LastOrder}, {p.Duty} to {p.Building?.Name} {p.Goal}");
        }

        static void Adaptations(Vale vale)
        {
            foreach (var type in new[]{Works.Clinic,Works.Bunkhouse,Works.Depot,Works.Relay})
            {
                var g=new Skirmish(vale);
                Structure house=null;
                foreach (var b in g.Structures)
                    if (b.Model=="Farm" && (house==null || (b.Door-vale.home).sqrMagnitude<(house.Door-vale.home).sqrMagnitude)) house=b;
                Require(house!=null,"no farm to adapt");
                g.AdvanceSeconds(DeliverySchedule.First);
                var plan=Blueprint.Of(type);
                int beds=g.Own.Beds;
                float cash=g.Supplies;
                int staff=g.Personnel;
                Require(g.Refit(house,type).Error==null && g.Supplies==cash-plan.ConversionCost &&
                    g.Personnel==staff-plan.ConversionStaff,"conversion price");
                Require(g.Refit(house,type).Error!=null && g.RefitError(house,Works.Fortify)!=null,"simultaneous work on same shell");
                g.Cancel(g.WorksInProgress[0]);
                g.AdvanceSeconds(3);
                Require(g.Personnel==staff && g.Supplies==cash && house.Service==null,"conversion refund");
                if (type==Works.Clinic) house.Integrity=.2f;
                Require(g.Refit(house,type).Error==null && house.Service==null,"conversion must take time");
                var job=g.WorksInProgress[0];
                for (int t=0;t<90*Production.TicksPerSecond && job.Done==0;t++) g.Tick();
                Require(job.Done>0,"no excavator reached "+house.Name+" "+WorkTrace(g,g.Company));
                for (int t=20*(10+g.WorkSeconds(job));t>0 && house.Service==null;t--) g.Tick();
                Require(house.Service!=null && house.Service.Type==type && house.Service.Host==house,$"failed to fit {type} in {house.Name} {WorkTrace(g,g.Company)}");
                Require(house.Integrity==1 && house.LastStage==0 && g.Map.Routes.Free(house.Door,Travel.Foot) &&
                    house.Capacity>0,"conversion left damage or a blocked entrance");
                Require(g.Own.Beds==beds+plan.Beds,$"incorrect beds after {type} conversion");
                Require(g.Refit(house,type).Error!=null,"duplicated service");
                if (type==Works.Depot)
                {
                    Require(g.Wait(()=>house.Service.Ammo>0,90),"depot never received stock: "+house.Service.Truck?.Leader.Trip());
                }
                if (type==Works.Clinic)
                {
                    var patient=g.StageCheck(1,Role.Line,house.Door).Leader;
                    patient.Wound(false);
                    // A clinic has a prepared kit, so the dressing takes what the wound law gives a medic.
                    int dressing=Mathf.CeilToInt(Laws.AidSeconds(patient.WoundSite,Condition.Injured,true)*Production.TicksPerSecond);
                    Require(g.AdvanceUntil(dressing+1,()=>patient.Health==Condition.Fit),"medbay failed to heal a visitor");
                }
                house.Integrity=0;
                g.Tick();
                Require(house.Service.Lost && g.Own.Beds==beds && g.Producer(type)==null,"destroyed service remained active");
                var built=g.Prebuild(type);
                Require(built!=null && built.Host==null && !built.Lost,"standalone "+type);
            }
        }

        static void Composition(Vale vale)
        {
            var g=new Skirmish(vale,CheckStage.InTheYard());
            var ai=g.Map.Planner(g.Rival,g.Structures);
            g.Rival.Supplies=400;
            g.Rival.Personnel=30;
            var reports=g.ResidentDesk;
            bool Wants(Role r) => ai.Orders.Exists(o=>o.Kind==Directive.Recruit && o.Role==r);
            ai.Think(reports,100);
            Require(!Wants(Role.AntiArmor),"unreported counter");
            reports.Receive(new Sighting(701,110,"Test",vale.home,Vector2.left,Role.AFV),120);
            ai.Think(reports,125);
            Require(Wants(Role.AntiArmor),"ignored reported armor");
            Require(g.OrderUnit(g.Rival,Role.AntiArmor)==null,"counter order rejected");
            ai.Think(reports,900);
            Require(!Wants(Role.AntiArmor),"stale reports controlled production");
            reports.BaseReport(2,vale.home,false,1000);
            reports.BaseReport(2,vale.home,true,900);
            Require(!reports.KnownBases.ContainsKey(2),"late report resurrected a captured objective");
            g.AdvanceSeconds(40);
            Require(reports.Units.Exists(u=>u.Role==Role.AntiArmor),
                "accepted specialist orders never completed");
            var drag=new List<Vector2>{new Vector2(26,163),new Vector2(36,163)};
            g.PlanLine(g.Own,Works.Trench,drag,out var original,out _,out _);
            var secret=new Assignment{ Type=Works.Trench, Side=-1, Path={new Vector2(24,164),new Vector2(37,164)} };
            g.Rival.Works.Add(secret);
            g.PlanLine(g.Own,Works.Trench,drag,out var result,out _,out _);
            Require(original.Count==result.Count,"unseen trench changed path length");
            for (int i=0;i<result.Count;i++) Require(original[i]==result[i],"snapped to opposing plan");
        }

        static string MotorTraffic(Vale vale)
        {
            int arrived=0;
            foreach (var role in new[]{Role.Hauler,Role.Ambulance,Role.Warden,Role.Tank,Role.IFV,Role.AFV})
            {
                var g=new Skirmish(vale);
                var start=new Vector2(38,91);
                var goal=new Vector2(119,108);
                g.Map.Routes.Nearest(start,Travel.Wheel,out start);
                g.Map.Routes.Nearest(goal,Travel.Wheel,out goal);
                var unit=g.StageCheck(1,role,start);
                g.Tick();
                Require(g.Move(g.Groups[unit.Id],goal),"road order refused");
                var p=unit.Leader;
                int reversals=0;
                float last=0;
                for (int t=0;t<1800 && (p.Position-goal).sqrMagnitude>4;t++)
                {
                    var old=p.Position;
                    var facing=p.Facing;
                    g.Tick();
                    Require(g.Map.Routes.OpenSegment(old,p.Position,Travel.Wheel),role+" clipped obstacle at "+p.Position);
                    float turn=Vector2.SignedAngle(facing,p.Facing);
                    Require(Mathf.Abs(turn)<4.1f,role+" snapped heading "+turn);
                    if (turn*last < -4) ++reversals;
                    last=turn;
                }
                Require((p.Position-goal).sqrMagnitude<=4,$"{role} stuck at {p.Position}, {p.Duty}, {p.StepsLeft} legs, {p.Headway} throttle");
                Require(reversals<6,role+" oscillated "+reversals+" times");
                ++arrived;
            }
            return $"{arrived} vehicles traversed the yard";
        }

        // Exercise the game clock, individual expenditure and shared refills
        // without a target dying or losing sight partway through a sample.
        static string Endurance(Vale vale)
        {
            const int trials=128;
            var rng=new System.Random(748);
            var results=new List<string>();
            foreach (var role in new[]{Role.Line,Role.Guard,Role.Sniper})
            {
                var game=new Skirmish(vale);
                var s=game.StageCheck(1,role,vale.home+Vector2.right*90);
                var group=game.Groups[s.Id];
                int load=s.Stats.StoresFor(s.Equipment);
                int total=s.Capacity;
                foreach (var p in s.People) total+=p.LoadLimit;
                Require(group.ReportedSupply==(total,total),$"{role}: incomplete load at muster {group.ReportedSupply}");
                // A delayed soldier's snapshot still carries yesterday's
                // shared stock. Only the newest report owns that quantity.
                var reports=(PersonReport[])group.People.Clone();
                s.Reserve=0;
                reports[^1]=new PersonReport(s.People[^1],1);
                Require(group.SupplyIn(reports)==(total-s.Capacity,total) && group.ReportedSupply.stock==total,
                    $"{role}: shared reserve counted twice or live stock leaked into reports");
                s.Reserve=s.Capacity;
                foreach (var p in s.People)
                    for (int i=0;i<p.LoadLimit;i++) Require(p.SpendRound(),"ran out before personal load");
                Require(!s.Leader.SpendRound(),"spent a round below zero");
                game.Distribute(game.Company);
                int remaining=s.Reserve;
                foreach (var p in s.People)
                {
                    Require(p.Ammo>0 && p.Ammo<=p.LoadLimit,"refill missed a member");
                    remaining+=p.Ammo;
                }
                Require(remaining==s.Capacity,"shared refill created or lost stores");

                // Sample uninterrupted personal endurance separately so no
                // particular sharing order, carrier or roadside depot masks it.
                var shooter=Array.Find(s.People,p=>p.MemberRole==role && p.Temper!=Disposition.Impulsive) ?? s.Leader;
                var target=game.StageCheck(-1,Role.Line,s.Position+Vector2.right*20).Leader;
                foreach (int range in new[]{20,60,90})
                {
                    var times=new float[trials];
                    for (int i=0;i<times.Length;i++)
                    {
                        int tick=0;
                        shooter.Ammo=load;
                        shooter.PersonalFeed=default;
                        shooter.NextRound=shooter.Burst=0;
                        while (shooter.Ammo>0)
                        {
                            tick=shooter.NextRound;
                            shooter.AdvanceReload(tick);
                            Require(shooter.Ready(tick) && shooter.SpendRound(),"personal load stalled");
                            shooter.Cycle(tick,range,(float)rng.NextDouble(),target,false,out _);
                        }
                        times[i]=tick*Skirmish.Step;
                    }
                    Array.Sort(times);
                    float median=times[trials/2];
                    Require(times[trials/10]>150 && (range>20 || median<210),
                        $"{role}: continuous use outside the intended window at {range}, median {median:F1}");
                    results.Add($"{role} {load} at {range}: {times[trials/10]:F0}/{median:F0}/{times[9*trials/10]:F0}s");
                }
            }
            return $"Personal load, {trials} trials each, p10/50/90: "+string.Join(", ",results);
        }

        static void Logistics(Vale vale)
        {
            var g=new Skirmish(vale,CheckStage.InTheYard());
            g.Company.Supplies=1500;
            g.Company.Personnel=100;
            int count=g.Own.Count;
            Require(g.Enqueue(Role.Line)==null && g.Enqueue(Role.Hauler)==null && g.Enqueue(Role.Medic)==null,"production orders");
            Require(g.Own.Count==count && g.Company.Reserved==3,"instant units or missing reservations");
            var cancelled=g.Company.Queue[2];
            float cash=g.Supplies;
            int people=g.Personnel;
            g.CancelProduction(2);
            Require(g.Supplies==cash+cancelled.Cost && g.Personnel==people+cancelled.Staff && g.Company.Reserved==2,"queue refund");
            Require(g.Enqueue(Role.Hauler,true)==null,"convoy upgrade");
            var upgrade=g.Company.Queue[^1];
            var balance=(g.Supplies,g.Personnel,g.Company.Reserved);
            int quote=g.Own.FleetPrice;
            Require(g.Enqueue(Role.Hauler,true)==null && g.Company.Queue[^1].Cost==quote &&
                g.Company.Queue[^1].Waiting && g.Supplies==balance.Supplies-quote,"second convoy upgrade");
            g.CancelProduction(g.Company.Queue.Count-1);
            Require(g.Company.Queue[^1]==upgrade && (g.Supplies,g.Personnel,g.Company.Reserved)==balance,
                "cancelling the second upgrade changed the first order or lost its refund");
            g.AdvanceSeconds(Skirmish.Duration(Role.Line)-1);
            Require(g.Own.Count==count,"early completion");
            g.AdvanceSeconds(1);
            Require(g.Own.Count==count+1 && g.Groups[count].Role==Role.Line && g.Company.Reserved==1,"rifle squad musters before truck");
            Require(g.Company.Queue.Count==2 && !g.Company.Queue[0].Waiting && upgrade.Waiting &&
                g.Company.Queue[0].Left==g.Company.Queue[0].DurationTicks,"two orders advanced together at one FOB");
            g.AdvanceSeconds(Skirmish.Duration(Role.Hauler));
            Require(g.Own.Count==count+2 && g.Company.Queue.Count==1 && g.Company.Queue[0]==upgrade && !upgrade.Waiting,
                "truck did not follow the squad");
            var line=Crew(g,g.Groups[count]);
            var truck=Crew(g,g.Groups[count+1]);
            Require(line.Role==Role.Line && truck.Role==Role.Hauler,"birth order");
            line.Reserve=0;
            line.Leader.Ammo=0;
            g.Sites[0].Ammo=0;
            Crew(g,g.Groups[2]).Reserve=0; // isolate the new truck's transfer
            // Park the truck at the handoff point. A newly mustered truck
            // still has its exit leg; moving freight cannot distribute.
            truck.Leader.Position=truck.Leader.Previous=line.Position+Vector2.right*7;
            truck.Leader.Accept(g.Map,truck.Leader.Position,truck.Leader.LastOrder);
            Require(!truck.Leader.Walking,"stock transfer fixture still rolling");
            int load=truck.Reserve;
            g.Distribute(g.Company);
            Require(line.Leader.Ammo>0 && line.Leader.Ammo+line.Reserve+truck.Reserve==load,"stock conservation");
            int fleet=g.Inbound.Fleet, interval=g.Inbound.IntervalFor(fleet+1);
            // Our own trucks help by themselves now. One that crosses the lane holds the delivery up.
            foreach (var unit in g.Groups) if (unit.Role==Role.Hauler) g.Stop(unit);
            g.AdvanceSeconds(Production.ConvoySeconds-1);
            int deliveries=g.Inbound.Deliveries, due=g.Inbound.Remaining;
            Require(g.Inbound.Fleet==fleet,"fleet changed before dispatch");
            g.AdvanceSeconds(1);
            Require(g.Inbound.Fleet==fleet+1 && g.Inbound.Interval==interval && g.Inbound.Deliveries==deliveries &&
                g.Inbound.Remaining==due-1,$"fleet replaced a delivery in progress: {fleet} trucks, now {g.Inbound.Fleet}, every {interval} ticks, now {g.Inbound.Interval}, "+
                $"{deliveries} deliveries, now {g.Inbound.Deliveries}, next in {due}, now {g.Inbound.Remaining}");
            g.AdvanceSeconds(g.Inbound.Remaining+interval);
            Require(g.Inbound.Deliveries==deliveries+2,"upgraded convoy schedule");
            Require(g.Prebuild(Works.ForwardBase)!=null,"second FOB");
            g.SetBase(1);
            Require(g.Enqueue(Role.Guard)==null,"forward order");
            g.SetBase(0);
            Require(g.Enqueue(Role.AntiArmor)==null,"main order");
            var a=g.Company.Queue[0];
            var b=g.Company.Queue[1];
            Require(a.Source!=b.Source && !a.Waiting && !b.Waiting,"idle second FOB");
            float paid=g.Supplies;
            int staff=g.Personnel;
            a.Source.Lost=true;
            g.Tick();
            Require(g.Company.Queue.Count==1 && b.Left==b.DurationTicks-1 &&
                g.Supplies==paid+a.Cost && g.Personnel==staff+a.Staff && g.Company.Reserved==1,
                "FOB loss did not refund exactly one order");
            var isolated=new Skirmish(vale,CheckStage.InTheYard());
            var side=isolated.Rival;
            side.Supplies=2000;
            side.Personnel=100;
            int price=side.FleetPrice;
            Require(isolated.OrderUnit(side,Role.Hauler,true)==null && side.Supplies==2000-price &&
                side.Personnel==100-Production.ConvoyStaff,
                "rival fleet cost mismatch");
            var runners=isolated.StageCheck(1,Role.Line,new Vector2(150,125));
            var straggler=runners.People[1];
            straggler.Position=new Vector2(80,70);
            straggler.Ammo=0;
            isolated.Distribute(isolated.Company);
            Require(straggler.Ammo==0,"separated soldier refilled remotely");
        }

        // No supplies on either side: nothing is bought or built on credit.
        static string Bankrupt(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            game.Company.Supplies=0;
            game.Rival.Supplies=0;
            game.Company.Personnel=40;
            game.Rival.Personnel=40;
            var site=vale.home+new Vector2(0,30);
            Require(game.Commission(Works.Clinic,site,site)==null && game.Enqueue(Role.Line)==null && !game.WorksInProgress[0].Funded &&
                !game.Own.Queue[0].Paid,"bought on credit");
            for (int t=0;t<20*14;t++)
            {
                game.Tick();
                Require(game.Rival.Supplies>=0 && game.Company.Supplies>=0,"spent below zero");
            }
            Require(!game.Rival.Works.Exists(w=>w.Type!=Works.Trench) && game.Rival.Count==game.OpeningCount &&
                game.Rival.Queue.Count==0 && game.Rival.Sites.Count==1,"resident force built or recruited on credit");
            return "no credit";
        }

        // Capturing housing removes its beds without closing the main FOB.
        static string CapturedHousing(Vale vale)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var f=game.Company;
            int beds=f.Beds;
            var housing=game.Prebuild(Works.Bunkhouse);
            Require(housing!=null && f.Beds==beds+housing.Plan.Beds,"missing bunkhouse beds");
            f.Supplies=500;
            f.Personnel=Profile.Roster[(int)Role.Sniper].Personnel+Profile.Roster[(int)Role.Line].Personnel;
            var away=(housing.Position-game.Map.Yard).normalized;
            // Well behind the yard. Closer squads would join in and contest it.
            foreach (var g in game.Groups) game.Move(g,game.Map.Yard-away*60);
            game.AdvanceSeconds(45);
            var raiders=game.StageCheck(-1,Role.Line,housing.Position+away*9);
            // With nobody to stop them it takes the capture time, no longer.
            for (int t=0;t<=Site.CaptureSeconds*Production.TicksPerSecond && !housing.Lost;t++) game.Tick();
            int near=0;
            foreach (var p in game.People) if (p.Team.Side>0 && (p.Position-housing.Position).magnitude<17) ++near;
            Require(housing.Lost && game.Winner==0,$"bunkhouse not taken: capture {housing.Capture:P0}, {near} company people within 17 m");
            Require(f.Beds==beds && game.Enqueue(Role.Sniper)==null && game.Enqueue(Role.Line)==null,
                "lost housing kept its beds or blocked the FOB");
            Require(game.Prebuild(Works.Bunkhouse)!=null && f.Beds>beds,"new housing brought no beds");
            raiders.Safe=true;
            var entry=game.YardApproach(game.Groups[0],housing);
            game.StageCheck(1,Role.Hauler,entry);
            game.AdvanceSeconds(1);
            Require(housing.Capture==1,"an unarmed truck began retaking a lost site");
            game.StageCheck(1,Role.Drone,entry);
            game.AdvanceSeconds(1);
            Require(housing.Capture<1,"a drone crew failed to start retaking a lost site");
            return "bunkhouse capacity lost and restored";
        }

        // A squad marching across open ground keeps together without treading
        // on itself, walks a smooth line, and settles spaced out, facing the way it went.
        static string Formation(Vale vale)
        {
            var game=new Skirmish(vale);
            var start=OpenGround(game,new Vector2(150,62),9);
            var goal=OpenGround(game,new Vector2(150,190),9);
            var team=game.StageCheck(1,Role.Line,start);
            foreach (var p in team.People) p.Facing=Vector2.down;
            game.Tick();
            Require(game.Move(game.Groups[team.Id],goal),"march order");
            var leader=team.Leader;
            float string_=0, wide=0, travelled=0, turning=0, depthSum=0, widthSum=0;
            int touching=0, ticks=0;
            var last=leader.Position;
            var heading=(goal-start).normalized;
            for (int t=0;t<20*120;t++)
            {
                game.Tick();
                travelled+=(leader.Position-last).magnitude;
                if (leader.Velocity.sqrMagnitude>.5f && (leader.Position-last).sqrMagnitude>.0001f && t>0)
                    turning+=Mathf.Abs(Vector2.SignedAngle(leader.Velocity,leader.Position-last));
                last=leader.Position;
                if (t<20*8 || (leader.Position-goal).magnitude<20) continue;
                ++ticks;
                float front=float.MinValue, back=float.MaxValue, left=0, right=0;
                foreach (var p in team.People)
                {
                    float beside=Vector2.Dot(p.Position-leader.Position,Vector2.Perpendicular(heading));
                    left=Mathf.Min(left,beside);
                    right=Mathf.Max(right,beside);
                    float along=Vector2.Dot(p.Position-leader.Position,heading);
                    front=Mathf.Max(front,along);
                    back=Mathf.Min(back,along);
                    foreach (var q in team.People) if (q!=p && (p.Position-q.Position).sqrMagnitude<.25f) ++touching;
                }
                string_=Mathf.Max(string_,front-back);
                wide=Mathf.Max(wide,right-left);
                depthSum+=front-back;
                widthSum+=right-left;
            }
            int facing=0, walking=0;
            float closest=float.MaxValue, spread=0;
            foreach (var p in team.People)
            {
                if (p.Walking) ++walking;
                // On arrival the leader looks ahead, one rear guard looks back
                // the way they came and nobody else turns round.
                float outlook=Vector2.Dot(p.Facing,heading);
                if (p==leader ? outlook>.5f : p==team.RearWatch ? outlook<-.5f : outlook>-.4f) ++facing;
                spread=Mathf.Max(spread,(p.Position-goal).magnitude);
                foreach (var q in team.People) if (q!=p) closest=Mathf.Min(closest,(p.Position-q.Position).magnitude);
            }
            float straight=(goal-start).magnitude;
            float depth=depthSum/Mathf.Max(1,ticks), width=widthSum/Mathf.Max(1,ticks);
            string summary=$"on the march {depth:F1} m deep (at most {string_:F0}) by {width:F1} m wide, {touching/2} touching pairs over {ticks} ticks, path {travelled/straight:F2}x straight, leader turned {turning:F0} deg, "+
                $"{facing}/{team.People.Length} watching their side, rear guard {team.RearWatch?.Slot}, closest {closest:F2} m, spread {spread:F1} m, {walking} still walking";
            Require(walking==0 && spread<9 && closest>.8f && team.RearWatch!=null && facing==team.People.Length && touching==0 && depth<10 && string_<14,summary);
            return summary;
        }

        // Both ends of both maps, named after where the computer starts.
        static IEnumerable<(Vale vale,string field)> Fields()
        {
            foreach (var district in new[]{District.RedSalt,District.Foundry})
                for (int end=0;end<2;end++)
                {
                    var vale=Vale.Load(district);
                    if (end==1) (vale.homes[0],vale.homes[1])=(vale.homes[1],vale.homes[0]);
                    yield return (vale,$"{district}, computer {(end==0 ? "northeast" : "southwest")}");
                }
        }

        // The resident force takes the headquarters of a company that does nothing
        // before minute 35. If the first assault is beaten off, the survivors go
        // back, fill up and come again, and the second one takes it. This holds
        // from both ends of both maps, and by fire and flank rather than a rush
        // down the middle: one group holds at rifle range, the other swings round outside the close ring and comes in from 75 to 110
        // degrees round, and only then do both go in.
        // The longest a won battle should last, in minutes. Two squads and an IFV of that company meet the attackers in the town
        // halfway and its tank guards the yard. The 25 minutes this once was are from an opening with everybody in the yard.
        const int Decided=35;
        static string Conquest()
        {
            int battles=0, taken=0;
            float last=0;
            string missed="";
            // Even a good assault can be shot to pieces, one time in 32 at most. All 128 starts are always played: stopping
            // after 16 good ones let an attack that fails one time in 24 through more often than not.
            const int perMiss=32;
            for (int seed=0;seed<32;seed++)
                foreach (var (vale,field) in Fields())
                {
                    var (minutes,wrong)=Overrun(vale,seed);
                    ++battles;
                    last=Mathf.Max(last,minutes);
                    if (wrong==null && minutes<=Decided) ++taken;
                    else missed+=$" {field}, seed {seed}: {wrong ?? $"overrun after {minutes:F1} min"}";
                }
            Require((battles-taken)*perMiss<=battles,$"a passive company was overrun by fire and flank within {Decided} min in only {taken}/{battles} battles:{missed}");
            return $"passive company overrun by fire and flank within {Decided} min in {taken}/{battles} battles, the last at {last:F1} min";
        }

        // When the yard fell, and what was wrong with the way it did, if anything.
        static (float minutes,string wrong) Overrun(Vale vale,int seed)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),seed);
            var progress=new DuelChecks.BaseProgress();
            string story="";
            int attacks=0, flanks=0, assaults=0, lastPhase=0;
            float turn=0, swing=float.MaxValue, hold=float.MaxValue;
            bool flanking=false;
            var alder=game.Company.Sites[0].Position;
            const int allowed=Decided*60*Production.TicksPerSecond;
            int beaten=0;
            for (int end=allowed;game.Ticks<end && game.Winner==0;)
            {
                game.Tick();
                if (game.Ticks%20==0)
                {
                    progress.Observe(game.Company,game.Ticks/20);
                    int failed=0;
                    foreach (var op in game.Resident.Operations) if (op.Failed && (op.Objective-alder).sqrMagnitude<100) ++failed;
                    if (beaten==0 && failed==1) end=game.Ticks+allowed;
                    beaten=failed;
                    if (beaten>1) break;
                }
                var plan=game.Resident;
                if (plan.attack.Flanking && (plan.attack.Mark-alder).sqrMagnitude<100)
                {
                    Require(!flanking || attacks!=plan.Attacks || plan.attack.Phase>=lastPhase,
                        "Replacing a squad restarted the same flank and recalled its support");
                    lastPhase=plan.attack.Phase;
                    var holder=game.Sections(-1)[plan.attack.Holding];
                    var mover=game.Sections(-1)[plan.attack.Turning];
                    if (!flanking)
                    {
                        ++flanks;
                        turn=Vector2.Angle(plan.attack.FirePost-plan.attack.Mark,plan.attack.FlankPost-plan.attack.Mark);
                    }
                    if (plan.attack.Phase==0) swing=Mathf.Min(swing,(mover.Position-plan.attack.Mark).magnitude);
                    if (plan.attack.Phase<2) hold=Mathf.Min(hold,(holder.Position-plan.attack.Mark).magnitude);
                    else if (flanking && plan.attack.Phase==2) assaults=Mathf.Max(assaults,flanks);
                }
                flanking=plan.attack.Flanking && (plan.attack.Mark-alder).sqrMagnitude<100;
                if (game.Resident.Attacks!=attacks)
                {
                    attacks=game.Resident.Attacks;
                    int crew=0;
                    foreach (var p in game.People) if (p.Team.Side>0 && p.Mobile && p.Team.Stats.Human) ++crew;
                    story+=$" attack {attacks} at {game.Seconds/60:F1} min ({crew} defenders, capture {game.Company.Sites[0].Capture:P0});";
                }
            }
            bool fell=game.Winner==-1;
            Require(!fell || progress.ObservedCapture,"Duel observer missed base progress or ownership change");
            float minutes=game.Seconds/60;
            if (fell && flanks>0 && assaults>0 && turn>=70 && turn<=115 && swing>=35 && hold>=30) return (minutes,null);
            foreach (var op in game.Resident.Operations)
                story+=$" [{op.Start*Skirmish.Step:F0}–{op.End*Skirmish.Step:F0}s {op.Kind} at {op.Objective} {(op.Failed ? "failed" : "")}]";
            foreach (var g in game.ResidentDesk.Units)
                story+=$" [{g.Call} {g.Task} '{g.Feedback}' {(g.Position-game.Company.Yard).magnitude:F0} m from Alder, {g.Present} up {g.Wounded} hurt, pending {g.Pending} busy {g.Busy}]";
            foreach (var p in game.People) if (p.Team.Side>0) story+=$" ({p.Name} {p.Health} {p.Duty} {(p.Position-game.Company.Yard).magnitude:F0} m)";
            return (minutes,$"{(fell ? "overrun" : $"still held, {game.Company.Sites[0].Capture:P0} captured,")} after {minutes:F1} min ({game.Rival.Count} enemy units). "+
                $"{flanks} flanks planned, {assaults} carried in, flank {turn:F0} deg round, flank group within {swing:F0} m on its way round, "+
                $"fire group within {hold:F0} m before the assault;"+story);
        }

        // A dug-in company holds its yard for 25 minutes under fire, even when the attackers close on it.
        static string Fortress()
        {
            int battles=0, lost=0, close=0, stormed=0;
            string fell="";
            // About one start in a hundred overruns even trenches, and an assault can stop a few metres short several times
            // in a row. If the first eight battles leave a doubt, up to 24 more tell whether it was bad luck.
            bool Doubtful() => lost*16>battles || close*2<battles || stormed*2<battles;
            for (int seed=0;seed<2 || seed<8 && Doubtful();seed++)
                foreach (var (vale,field) in Fields())
                {
                    var (fall,assault,rifles)=HoldYard(vale,field,seed);
                    ++battles;
                    if (fall.HasValue) { ++lost; fell+=$" {field}, seed {seed}, after {fall:F1} min;"; }
                    if (assault) ++close;
                    if (rifles) ++stormed;
                }
            Require(lost*16<=battles,$"a dug-in company lost its yard before minute 25 in {lost}/{battles} battles:{fell}");
            Require(close*2>=battles,$"close assault on the fortified yard in only {close}/{battles} battles");
            // A vehicle up close is no assault yet.
            Require(stormed*2>=battles,$"riflemen fought their way close to the fortified yard in only {stormed}/{battles} battles");
            return $"dug-in company held 25 min under fire in {battles-lost}/{battles} battles, {close}/{battles} at close range, riflemen in {stormed}/{battles}";
        }

        // When the yard fell, if it did within 25 minutes, whether anybody attacked up close by then, and whether men on foot did within 45.
        static (float? fall,bool close,bool rifles) HoldYard(Vale vale,string field,int seed)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),seed);
            var alder=game.Company.Yard;
            var ahead=(new Vector2(FieldSize.Standard.Width,FieldSize.Standard.Height)*.5f-alder).normalized;
            var across=Vector2.Perpendicular(ahead);
            var line=alder+ahead*18;
            for (int i=-3;i<3;i++) game.Map.Excavate(line+across*(i*4),line+across*((i+1)*4));
            game.Map.Fence(Works.Sandbags,line+ahead*5+across*-14,line+ahead*5+across*14);
            game.Map.Fence(Works.Wire,line+ahead*14+across*-18,line+ahead*14+across*18);
            Require(game.Prebuild(Works.MGNest)!=null,"no room for the machine gun nest at FOB Alder");
            const int close=70, minute=Production.TicksPerSecond*60;
            float closest=float.PositiveInfinity, fire=float.PositiveInfinity;
            float rifles=float.PositiveInfinity, rounds=float.PositiveInfinity;
            var units=new List<Section>();
            for (int i=0;i<4;i++) units.Add(game.StageCheck(1,i==3 ? Role.Guard : Role.Line,line+across*((i-1.5f)*7)));
            units.Add(game.StageCheck(1,Role.Medic,alder+ahead*6));
            game.Tick();
            foreach (var s in units) game.Stop(game.Groups[s.Id]);
            void Play(int until)
            {
                while (game.Ticks<until && game.Winner==0)
                {
                    game.Tick();
                    // The lead rifle can arrive ahead of the section's reported position.
                    foreach (var s in game.Sections(-1))
                    {
                        if (s.Safe) continue;
                        foreach (var p in s.People)
                        {
                            if (!p.Mobile) continue;
                            float at=(p.Position-alder).sqrMagnitude;
                            closest=Mathf.Min(closest,at);
                            if (s.Stats.Human) rifles=Mathf.Min(rifles,at);
                        }
                    }
                    foreach (var shot in game.AllShots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=-1 || (shot.Impact.Ground()-alder).sqrMagnitude>=close*close) continue;
                        float from=(shot.Muzzle.Ground()-alder).sqrMagnitude;
                        fire=Mathf.Min(fire,from);
                        if (shot.Weapon is not (Weapon.Cannon or Weapon.Autocannon or Weapon.MountedGun)) rounds=Mathf.Min(rounds,from);
                    }
                }
            }
            Play(25*minute);
            Require(game.Winner!=0 || !game.Company.Sites[0].Lost,$"{field}, seed {seed}: the battle went on after the yard fell");
            float? fall=game.Winner==0 ? null : game.Seconds/60;
            // At least half the defences face attackers and incoming fire up close by then. Every one faces both inside rifle range
            // by the time a won battle should be over: on the way there the attackers fight for the ground between.
            bool pressed=Mathf.Max(closest,fire)<close*close;
            float Reach() => Mathf.Max(closest,fire);
            for (int m=26;m<=Decided && Reach()>=Person.RifleRange*Person.RifleRange;m++) Play(m*minute);
            Require(Reach()<Person.RifleRange*Person.RifleRange,$"{field}, seed {seed}: no assault under fire within rifle range of the yard in {Decided} min");
            bool Stormed() => Mathf.Max(rifles,rounds)<close*close;
            for (int m=26;m<=45 && !Stormed();m++) Play(m*minute);
            return (fall,pressed,Stormed());
        }

        // A squad advancing on an enemy in sight moves by halves: one half
        // stops and covers the enemy while the other moves, then they swap.
        // The covering rifles have to earn their keep: over the same fights a
        // squad with empty rifles, which halts just the same, loses more men.
        static string Bounding()
        {
            var flat=CheckTerrain.Flat();
            // Paired starts. Chance moves the gap in losses by about a seventh of a man.
            const int fights=96;
            int moving=0, both=0, turns=0, bounded=0;
            int Lost(int fight,bool loaded)
            {
                var game=new Skirmish(flat);
                game.StageEncounter(fight*1021);
                var at=new Vector2(25,150);
                var enemy=game.StageCheck(-1,Role.Line,at+Vector2.up*58);
                var team=game.StageCheck(1,Role.Line,at);
                foreach (var p in enemy.People) p.Facing=Vector2.down;
                foreach (var p in team.People)
                {
                    p.Facing=Vector2.up;
                    if (!loaded) p.Ammo=0;
                }
                game.Tick();
                Require(game.Move(game.Groups[team.Id],at+Vector2.up*30),"advance order");
                int half=-1, before=both;
                for (int t=0;t<20*60;t++)
                {
                    game.Tick();
                    if (!team.Overwatch || !loaded) continue;
                    if (half>=0 && half!=team.Bound) ++turns;
                    half=team.Bound;
                    int still=0, going=0;
                    foreach (var p in team.People)
                    {
                        if (!p.Mobile || !p.Walking) continue;
                        if (p.Velocity.sqrMagnitude<.04f) ++still; else ++going;
                    }
                    if (going==0) continue;
                    ++moving;
                    if (still>0) ++both;
                }
                if (both>before) ++bounded;
                int lost=0;
                foreach (var p in team.People) if (!p.Mobile) ++lost;
                return lost;
            }
            int covered=0, uncovered=0;
            for (int fight=0;fight<fights;fight++)
            {
                covered+=Lost(fight,true);
                uncovered+=Lost(fight,false);
            }
            Require(2*bounded>fights,$"the squad moved by halves in only {bounded} of {fights} fights");
            // Between two bounds the halves are on their feet together for a few ticks.
            Require(20*both>=19*moving,$"nobody covered in {moving-both} of {moving} ticks with men on the move");
            Require(turns>0,$"the halves never changed over in {fights} fights");
            Require(covered<uncovered,$"covering fire saved nobody: {covered} men down with it, {uncovered} with empty rifles, in the same {fights} fights");
            return $"bounding advance in {bounded} of {fights} fights: one half covering in {both} of {moving} ticks with the other on the move, {turns} changes of halves, {covered} men down with covering fire and {uncovered} without";
        }

        // The commander finds the forward base, attacks on two approaches and brings armour with the infantry.
        static string Offensive(Vale vale)
        {
            // Armour is out in front for 8.5 to 9 % of its time. Six battles of 24 came out anywhere from 7.6 to 12 %, so they say little about 10 %.
            const int battles=24;
            int found=0, escorted=0, besideHunting=0, hunting=0, ahead=0, samples=0, rides=0;
            bool released=false, boarded=false;
            // Pool vehicle-seconds, including the battles won before a scout found the base.
            for (int seed=0;seed<battles;seed++)
            {
                var attack=AttackYard(vale,false,seed);
                if (attack.found) ++found;
                escorted+=attack.escorted;
                besideHunting+=attack.besideHunting;
                hunting+=attack.hunting;
                ahead+=attack.ahead;
                samples+=attack.samples;
                rides+=attack.rides;
            }
            // Their own battles, so that these teams don't count as infantry beside the armour.
            // Few attacks set out while a truck is still on its way to such a team, so they play until one did.
            for (int seed=0;seed<4 || seed<12 && !(released && boarded);seed++)
            {
                var pickup=AttackYard(vale,true,seed);
                released|=pickup.released;
                boarded|=pickup.boarded;
            }
            Require(released && boarded,$"anti-armour pickups: released for a hunt {released}, kept through boarding {boarded}");
            Require(rides>0,$"no squad got a ride to the front in {battles} battles");
            Require(found>0,$"the commander missed the forward base in all {battles} battles");
            string result=$"forward base found in {found}/{battles} attacks, armour near infantry {escorted}/{samples-hunting} s, with the {hunting} s on an enemy tank at the objective {escorted+besideHunting}/{samples} s, ahead {ahead}/{samples} s, {rides} squads driven forward";
            // A vehicle sent against the tank that holds up the attack stays on it while the squads go round.
            Require(samples>hunting && escorted*3>=(samples-hunting)*2 && ahead*10<=samples,result);
            return result;
        }

        static (bool found,int escorted,int besideHunting,int hunting,int ahead,int samples,int rides,bool released,bool boarded) AttackYard(Vale vale,bool teams,int seed)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),seed);
            game.Company.Supplies+=300;
            game.Company.Personnel+=20;
            var near=Vector2.Lerp(vale.home,game.Rival.Yard,.16f);
            // A base away from the yard needs its crew on the spot.
            game.StageCheck(1,Role.Mole,near);
            var spot=ClearSite(game,Works.ForwardBase,near);
            // Built as a crew would: its ground cleared of trees first, whose
            // canopy otherwise hides it from every side.
            var build=new Assignment{ Type=Works.ForwardBase,Side=1,Start=spot,End=spot };
            game.Map.ClearGrowth(build,game.Ticks);
            game.Complete(build);
            var outpost=game.Sites[game.Sites.Count-1];
            const int yard=70, escortRange=30;
            bool pincer=false, pairs=false, arrived=false;
            int escorted=0, besideHunting=0, hunting=0, alone=0, samples=0;
            var joined=new HashSet<int>();
            var walked=new HashSet<int>();
            var rode=new HashSet<int>();
            var pickups=new Dictionary<int,int>();
            bool released=false, boarded=false;
            var due=new Dictionary<int,int>();
            var road=new List<Vector2>();
            var resident=game.Resident;
            for (int t=0;t<Production.TicksPerSecond*60*25 && game.Winner==0;t++)
            {
                game.Tick();
                if (t%Production.TicksPerSecond!=0) continue;
                // Nobody drives against him, so he buys no launchers. A new team stands far behind his front every minute:
                // it takes a truck, and drops it when an attack sets out without it.
                if (teams && t%(Production.TicksPerSecond*60)==0 && t>=Production.TicksPerSecond*360)
                {
                    var front=game.Sections(-1).Where(s=>s.Stats.CanCapture).OrderByDescending(s=>(s.Position-game.Rival.Yard).sqrMagnitude).First().Position;
                    var behind=Vector2.MoveTowards(front,game.Rival.Yard,240);
                    if (game.Map.Routes.NearestReachable(game.Rival.Yard,behind,Travel.Foot,out var stand,16)) behind=stand;
                    var team=game.StageCheck(-1,Role.AntiArmor,behind);
                    team.NextReport=game.Ticks;
                    game.ResidentDesk.Units[team.Id].Busy=false;
                }
                if (resident.attack.Approaches.Count>1 && resident.Attacks>0) pincer=true;
                pairs|=resident.attack.Launched>=0 && !resident.attack.Stop && resident.attack.Squads.Count>1;
                int thrownBack=resident.Operations.Count(static op=>op.Failed && op.Kind==Approach.Stop);
                Require(resident.stopRetries<=thrownBack,$"seed {seed}: thrown back {resident.stopRetries} times in {thrownBack} attacks at {game.Seconds:F0}s");
                foreach (var g in game.ResidentDesk.Units)
                {
                    if (!g.Ready) continue;
                    Require(!g.Stats.DirectArmor || g.Task!="Carry troops forward",$"seed {seed}: {g.Role} drove a squad to the front at {game.Seconds:F0}s");
                    if (g.Role==Role.AntiArmor)
                    {
                        bool booked=resident.RidingTo(g.Id,-1);
                        if (pickups.TryGetValue(g.Id,out int march))
                        {
                            if (g.Riding!=null) boarded|=booked;
                            else if (!g.Pending && g.Acknowledged>march && g.Reply==OrderReply.Acknowledged &&
                                g.Task?.StartsWith("Hunt armour",StringComparison.Ordinal)==true)
                            {
                                // Only a hunt where the truck is going anyway keeps its ride.
                                Require(!booked || Skirmish.At(g.Destination,resident.Gathering),$"seed {seed}: truck still fetching {g.Call} after it accepted {g.Task}");
                                released|=!booked;
                            }
                        }
                        if (!booked || g.Riding!=null) pickups.Remove(g.Id);
                        else if (g.Boarding==null) pickups.TryAdd(g.Id,g.Acknowledged);
                    }
                    if (!g.Stats.CanCapture) continue;
                    if (g.Riding==null) walked.Add(g.Id);
                    else if (walked.Contains(g.Id)) rode.Add(g.Id);
                }
                // Give an escort the time to catch up with its nearest squad, which marches on, plus half a minute.
                // Getting ahead of every squad counts even while it is catching up.
                foreach (var c in game.Sections(-1))
                {
                    // The commander sends direct-fire vehicles as escorts. An armoured battery has its own posting.
                    // A gunship flies to its pad or to another job at any time. That is no armour turning back from the infantry.
                    if (!c.Stats.DirectArmor || c.Stats.Helicopter || !c.Leader.Mobile) continue;
                    var g=game.ResidentDesk.Units[c.Id];
                    // The first leg from the map edge precedes any order from the commander.
                    if (g.Issued==0 && c.MembersInTransit) continue;
                    float fromHome=(c.Position-game.Rival.Yard).magnitude;
                    if (fromHome<yard) continue;
                    float gap=float.MaxValue, lead=float.MaxValue;
                    bool attack=false, meeting=false;
                    Section nearest=null;
                    foreach (var s in game.Sections(-1))
                    {
                        if (!s.Stats.Human || s.Role==Role.Medic || !s.Leader.Mobile) continue;
                        if (resident.Committed(s.Id))
                        {
                            attack=true;
                            meeting|=(g.Destination-Commander.Abreast(game.ResidentDesk.Units[s.Id])).sqrMagnitude<escortRange*escortRange;
                        }
                        float d=(s.Position-c.Position).magnitude;
                        if (d<gap) { gap=d; nearest=s; }
                        lead=Mathf.Min(lead,(s.Position-game.Company.Yard).magnitude);
                    }
                    // A driver who reports a jam keeps his order while the commander drops the errand.
                    bool errand=resident.OnRun(c.Id) || g.Task is "Collect stores" or "Deliver stores";
                    if (errand) { joined.Remove(c.Id); due.Remove(c.Id); }
                    else if (nearest!=null && !due.ContainsKey(c.Id))
                    {
                        float way=gap;
                        if (game.Map.Routes.Plan(c.Position,nearest.Position,Travel.Wheel,road))
                        {
                            way=0;
                            var at=c.Position;
                            foreach (var p in road) { way+=(p-at).magnitude; at=p; }
                        }
                        due[c.Id]=t+(int)((way/(c.Vehicle.OffRoadSpeed-Commander.MarchPace(nearest.Stats))+30)*Production.TicksPerSecond);
                    }
                    bool ahead=(c.Position-game.Company.Yard).magnitude<lead-5;
                    if (gap<escortRange && !errand) { joined.Add(c.Id); arrived=true; }
                    bool caughtUp=joined.Contains(c.Id);
                    float toHome=(g.Destination-game.Rival.Yard).magnitude;
                    // Turning to meet the assault after a supply run can take a vehicle back towards home, and one ahead
                    // of all the infantry falls back on it. A move all the way home still counts, even after it has joined.
                    // Once the attack is over, everybody goes back.
                    bool recall=toHome+50<fromHome && (toHome<yard || attack && !caughtUp && !meeting && !ahead);
                    // Nobody has to stand in front of a tank he can't hurt. From everybody else he doesn't run.
                    recall&=!(g.Task=="Break contact" && game.Rival.Heavy.All.Exists(t=>t.Report is Sighting seen && Commander.Outmatched(g,seen) &&
                        (seen.Position-c.Position).magnitude<t.Reach+Town.SearchRadius));
                    if (recall && g.EnRoute && !errand && !g.Damaged && !g.LowAmmo && !game.Company.Sites[0].Lost &&
                        g.Task is not ("Support the defence" or "Recover and resupply" or "Return for repairs" or "Return to helipad"))
                        Require(false,$"seed {seed}: armour turned back at {game.Seconds:F0}s: {c.Role} {c.Position} to {g.Destination}, {g.Task}");
                    if (!ahead && (errand || !caughtUp && t<due[c.Id])) continue;
                    bool onTank=resident.OnTank(g);
                    if (onTank) ++hunting;
                    if (gap<escortRange) { if (onTank) ++besideHunting; else ++escorted; }
                    if (ahead) ++alone;
                    ++samples;
                }
            }
            // The forward base can itself hold up the advance to Alder.
            Require(resident.Operations.Any(op=>op.Objective==game.Company.Yard || op.Objective==outpost.Position),
                $"seed {seed}: no attack on either base in {resident.Attacks} operations");
            // Whenever he has the squads for it. A battle in which he is still on the way to the last stop says nothing.
            Require(pincer || !pairs,$"seed {seed}: never attacked on two approaches");
            Require(arrived && samples>0,$"seed {seed}: no armour joined the infantry in {samples} samples");
            return (outpost.SeenBy(-1),escorted,besideHunting,hunting,alone,samples,rode.Count,released,boarded);
        }

        // The order names the yard. It stands when a gun is reported on the way, and the road leads round that gun.
        static void RecoveryRoute()
        {
            var flat=CheckTerrain.Flat();
            var field=new Battlefield(flat);
            var gun=field.Size.Center;
            var own=new Force(-1,gun+Vector2.right*300,"Yard",0);
            var ai=field.Planner(own,towns:new[]{new Town(field,0)});
            var desk=new CommandPost();
            var team=new Section(0,-1,Role.Line,"Rifles",gun+new Vector2(-240,20),-1,field,0);
            foreach (var p in team.People)
            {
                if (p.Slot>=team.People.Length/2) p.Health=Condition.Injured;
                team.LocalReports[p.Slot]=new PersonReport(p,1);
            }
            desk.Register(team);
            desk.ReportNow(1,team);
            own.Known=new KnownFire(field,own,desk);
            var g=desk.Units[0];
            void Review(int tick,Vector2 from)
            {
                g.Position=from;
                g.ReportedAt=tick;
                ai.Think(desk,tick,false);
            }
            Vector2 Follow(int tick)
            {
                var move=ai.Orders.Find(d=>d.Group==g.Id);
                Require(move.Reason=="Recover and resupply",$"missing recovery order at {tick}");
                g.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=tick },move.Point);
                g.Acknowledged=++g.Issued;
                g.Reply=OrderReply.Acknowledged;
                g.EnRoute=true;
                return move.Point;
            }
            Review(1,g.Position);
            var door=Follow(1);
            Require(Vector2.Distance(door,own.Yard)<own.CareReach(own.Depot),"recovery stopped short of the yard");
            desk.Receive(new Sighting(431,201,"Gun",gun,Vector2.right,Role.Guard),201);
            Require(DecisionChecks.RoundIt(field,own,Role.Line,g.Position,door,new Sighting(431,1,"Gun",gun,Vector2.right,Role.Guard))<=.5f,
                "recovery crossed the gun");
            Review(401,Vector2.MoveTowards(g.Position,door,50));
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"recovery was ordered again on the way");
            Review(5001,own.Yard+Vector2.up*180);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"station entrance moved with the squad");
            own.Sites.Add(new Site { Type=Works.ForwardBase,Side=own.Side,Position=g.Position+Vector2.right*260 });
            Review(5301,g.Position);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"a farther yard turned the squad around");
            var clinic=new Site { Type=Works.Clinic,Side=own.Side,Position=g.Position+Vector2.up*80 };
            own.Sites.Add(clinic);
            desk.Receive(new Sighting(432,5401,"Gun",door,Vector2.down,Role.Guard),5401);
            Review(5401,g.Position);
            Require(Vector2.Distance(Follow(5401),clinic.Position)<own.CareReach(clinic),
                "an exposed entrance kept the squad from a safe clinic");
        }

        static string Recovery(Vale vale)
        {
            RecoveryRoute();
            var game=new Skirmish(vale);
            game.Rival.Supplies+=300;
            game.Rival.Personnel+=20;
            var ahead=(new Vector2(game.Map.Size.Width,game.Map.Size.Height)*.5f-game.Rival.Yard).normalized;
            Vector2? found=null;
            for (int i=0;i<400 && found==null;i++)
            {
                var p=game.Rival.Yard+ahead*45+new Vector2(Mathf.Cos(i*2.4f),Mathf.Sin(i*2.4f))*(i*.15f);
                if (game.Placement(game.Rival,Works.ForwardBase,p,0)==null) found=p;
            }
            Require(found.HasValue,"no ground for a resident forward base");
            game.Complete(new Assignment{ Type=Works.ForwardBase,Side=-1,Start=found.Value,End=found.Value });
            var outpost=game.Rival.Sites[game.Rival.Sites.Count-1];
            outpost.Lost=true;
            outpost.Capture=1;
            for (int t=0;t<20*60*8 && outpost.Lost && game.Winner==0;t++) game.Tick();
            Require(!outpost.Lost,"the lost forward base was never retaken");
            return $"forward base retaken in {game.Ticks*Skirmish.Step/60:F1} min";
        }
    }
}
