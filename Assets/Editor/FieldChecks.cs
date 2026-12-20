using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        static void RunChecks(string[] args,bool prepared)
        {
            if (Application.isBatchMode) AudioListener.volume=0;
            int at=Array.IndexOf(args,"-check");
            bool full=at<0 || at+1>=args.Length || args[at+1]=="all";
            var names=full ? Array.Empty<string>() : args[at+1].Split(',');
            // Build has already prepared the player art. Standalone simulation
            // checks can use the imported layout without walking every model.
            if (!prepared && (full || Array.Exists(names,n=>n is "Art" or "Vehicles" or "ConstructionStages" or
                "Crewing" or "Buildings" or "DistrictModels" or "Infantry" or "Livery"))) FieldArt.Prepare();
            if (full) { Debug.Log(CheckArt()+" "+Verify()); return; }
            // Several names run in turn and all report: -check Soak,Edges.
            Exception failure=null;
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
            if (failure!=null) throw failure;
        }

        // unity run <project> -- -executeMethod Siltline.Editor.FieldChecks.Build
        //     -buildOutput <path.app> [-il2cpp] [-development] [-gpu-timing] [-log-shaders]
        public static void Build()
        {
            var args=Environment.GetCommandLineArgs();
            FieldArt.Prepare();
            if (Array.IndexOf(args,"-check")>=0) RunChecks(args,prepared:true);
            int at=Array.IndexOf(args,"-buildOutput");
            string output=at>=0 && at+1<args.Length ? args[at+1] : "Builds/Holdfast.app";
            // Unity must import and compile for this target before the method
            // runs. Switching targets inside a batch method is too late.
            var target=EditorUserBuildSettings.activeBuildTarget;
            bool web=target==BuildTarget.WebGL;
            bool mac=target==BuildTarget.StandaloneOSX;
            if (!web && !mac && target!=BuildTarget.StandaloneWindows64)
                throw new InvalidOperationException("Unsupported target: "+target);
            bool il2cpp=web || mac && Array.IndexOf(args,"-il2cpp")>=0;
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
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,
                    il2cpp ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x);
                if (mac) EditorUserBuildSettings.SetPlatformSettings("Standalone","OSXUniversal","Architecture",
                    Array.IndexOf(args,"-universal")>=0 ? "x64ARM64" : "ARM64");
            }
            PlayerSettings.enableFrameTimingStats=!web || Array.IndexOf(args,"-gpu-timing")>=0;
            // -log-shaders: a development player logs every shader variant it first uses.
            UnityEngine.Rendering.GraphicsSettings.logWhenShaderIsCompiled=Array.IndexOf(args,"-log-shaders")>=0;
            var scenes=Array.ConvertAll(Array.FindAll(EditorBuildSettings.scenes,s => s.enabled),s => s.path);
            Debug.Log($"Siltline build target {target} -> {output}");
            var report=BuildPipeline.BuildPlayer(scenes,output,target,
                Array.IndexOf(args,"-development")>=0 ? BuildOptions.Development : BuildOptions.None);
            var summary=report.summary;
            Debug.Log($"Siltline build {summary.result} {(il2cpp?"IL2CPP":"Mono")} {summary.totalSize/1048576f:F0} MB in {summary.totalTime}");
            if (summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded) EditorApplication.Exit(1);
            if (mac) DeclareGameMode(output);
            // The executable reports the Unity engine version on Windows.
            if (target==BuildTarget.StandaloneWindows64)
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(output),
                    Path.GetFileNameWithoutExtension(output)+"_Data","StreamingAssets","version.txt"),PlayerSettings.bundleVersion);
        }

        // macOS gives a game top CPU and GPU priority and holds back background
        // work (Game Mode) when it runs in full screen, if its Info.plist says it
        // supports Game Mode: LSSupportsGameMode on macOS 26, GCSupportsGameMode
        // before that. Unity writes neither, so add both and sign the bundle again.
        static void DeclareGameMode(string app)
        {
            string plist=System.IO.Path.Combine(app,"Contents","Info.plist");
            foreach (var key in new[]{ "LSSupportsGameMode","GCSupportsGameMode" })
            {
                Run("/usr/libexec/PlistBuddy",$"-c \"Delete :{key}\" \"{plist}\"",false);
                Run("/usr/libexec/PlistBuddy",$"-c \"Add :{key} bool true\" \"{plist}\"");
            }
            Run("/usr/bin/codesign",$"--force --deep --sign - \"{app}\"");
            Run("/usr/bin/codesign",$"--verify --strict \"{app}\"");
            Debug.Log("Siltline build declares Game Mode support and is signed");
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

        static void Advance(Skirmish game,int seconds)
        {
            for(int i=0;i<seconds*20;++i) game.Tick();
        }

        static void Steering() => CameraChecks.Run();
        static void Congestion() => CrowdChecks.Run();
        static void Cohesion() => CohesionChecks.Run();
        static void Replace() => ReplacementChecks.Run();
        static void Decisions() => DecisionChecks.Run();
        static string RedSalt(Vale vale) => TownChecks.District(vale);
        static string Foundry() => TownChecks.City(Vale.Load(District.Foundry));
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
                    Town.District(map).Length==5,"Wrong Red Salt survey for default, explicit or invalid selection");
            foreach (District id in Enum.GetValues(typeof(District)))
                if (id!=District.Foundry) Require(Vale.Normalize(id)==District.RedSalt && Vale.Title(id)==original.Name &&
                    new FieldSize(id).Center==original.Size.Center,"stale district selection: "+id);
            var city=Vale.Load(District.Foundry);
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
        static void Suppress(Vale vale) => SuppressChecks.Run(vale);
        static void Craters(Vale vale) => CratersChecks.Run(vale);
        static void Veterans(Vale vale) => VeteransChecks.Run(vale);
        static void Light(Vale vale) => LightChecks.Run(vale);
        static void Engineering(Vale vale) => EngineeringChecks.Run(vale);
        static void Equipment(Vale vale) => EquipmentChecks.Run(vale);
        static void VehicleCrew(Vale vale) => CrewChecks.Run(vale);
        static string LanState(Vale vale) => LanStateChecks.Run(vale);
        static string Databuddy() => MatchSharing.Verify(false);
        static string DatabuddyLive() => MatchSharing.Verify(true);
        static string Balance(Vale vale) => BalanceChecks.Run(vale);
        static string Counters(Vale vale) => BalanceChecks.Counters(vale);
        static string InfantryContact(Vale vale) => BalanceChecks.InfantryContact(vale);
        static string Batteries(Vale vale) => BalanceChecks.Batteries(vale);
        static string BatteryPressure(Vale vale) => BalanceChecks.BatteryPressure(vale);
        static string Targeting(Vale vale) => BalanceChecks.Targeting(vale);
        static string Pacing() => BalanceChecks.Pacing();
        static string Towns(Vale vale) => TownChecks.Run(vale);
        static void Response() => ResponseChecks.Run();
        static void Traffic() => RoadChecks.Run();
        static void MixedTraffic() => RoadChecks.MixedTraffic();
        static void Driving() => DrivingChecks.Run();
        static void Shelter() => ShelterChecks.Run();
        static void Roster() => RosterChecks.Run();
        static string Load() => LoadChecks.Run();
        static string LoadRedSalt() => Load();
        static string Duel() => DuelChecks.Run();
        static string JevStock() => DuelChecks.Match(false,false);
        static string Jev() => DuelChecks.Match(true,false);
        static string JevReplay() => DuelChecks.Match(true,true);
        // The resident commander's attacks as a player holding FOB Alder meets
        // them (see RivalWatch): warning, waves, variety, adaptation, tanks.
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
            var wall=RivalWatch.TankWall(vale,seeds);
            Debug.Log("RIVAL tank wall "+wall);
            string verdict=RivalWatch.Verdict(hold,wall);
            Require(verdict==null,"rival commander: "+verdict);
            Require(hold.Kinds[(int)Approach.Flank]>0,"No unforced flank in the rival panel: "+hold.Mix());
            return $"no outpost: {hold}; tank wall: {wall}";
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
                finally { UnityEngine.Object.DestroyImmediate(clip); }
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
            Steering();
            Shelter();
            Roster();
            Cohesion();
            Congestion();
            Replace();
            Decisions();
            Response();
            Traffic();
            MixedTraffic();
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
            LanState(vale);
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
            Suppress(Vale.Load());
            Craters(Vale.Load());
            Veterans(Vale.Load());
            Light(Vale.Load());
            Engineering(Vale.Load());
            Equipment(Vale.Load());
            VehicleCrew(Vale.Load());
            Livery(vale);
            Factions(vale);
            Diagnostics(vale);
            Targeting(vale);
            Databuddy();
            Endurance(vale);
            Logistics(vale);
            Adaptations(vale);
            UnitOrders(vale);
            ShelterOrders(vale);
            CasualtyLatency(vale);
            RadioCaptions(vale);
            RadioNet(vale);
            TankGun(vale);
            Mortars(vale);
            HullsApart(vale);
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
            TrenchOrders(vale);
            AutoAccess(vale);
            string works=Labour(vale);
            string defences=Defences(vale);
            string buildings=Buildings(vale);
            string movement=Movement(vale);
            string battle=Battle(vale);
            Modes(vale);
            Towns(vale);
            RedSalt(vale);
            Foundry();
            Difficulties(vale);
            string edges=Edges(vale);
            string formation=Formation(vale);
            string bounding=Bounding(vale);
            string determinism=Determinism(vale);
            string conquest=Conquest(vale);
            string fortress=Fortress(vale);
            string offensive=Offensive(vale);
            string recovery=Recovery(vale);
            string soak=Soak(vale);
            string load=Load();
            return $"Alder passed: {camera}, quiet opening, excavator construction, purchases, comms, independent orders, rescue, {combat}, earthworks, {works}, {defences}, {buildings}, {movement}, {battle}; "+
                $"edges: {edges}; {formation}; {bounding}; determinism {determinism}; {conquest}; {fortress}; {offensive}; {recovery}; {soak}; {load}.";
        }

        static string Factions(Vale vale) => FactionChecks.Run(vale);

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

        static void Difficulties(Vale vale)
        {
            foreach (Difficulty difficulty in Enum.GetValues(typeof(Difficulty)))
            {
                var rules=new MatchRules(BattleMode.Holdout,1,100,difficulty);
                var a=new Skirmish(vale,rules);
                var b=new Skirmish(vale,rules);
                foreach (var side in new[]{a.Company,a.Rival})
                {
                    var units=a.Sections(side.Side);
                    Require(side.Count==4 && units.Count==4 && units[3].Role==Role.Mole && units[0].Role==Role.Line &&
                        units[1].Role==Role.Line && units[2].Role==Role.Hauler,
                        $"starting company on side {side.Side}, {difficulty}");
                }
                Require(a.Rival.Supplies==100 && a.Rival.Personnel==0,"opening stock "+difficulty);
                for (int tick=1;tick<=rules.Deadline;tick++)
                {
                    float money=a.Rival.Supplies;
                    int staff=a.Rival.Personnel;
                    a.Tick();
                    b.Tick();
                    if (tick<=rules.StaffDelay) Require(a.LastCommandTick==0,"early response "+difficulty);
                    if (tick==rules.StaffDelay+1) Require(a.LastCommandTick==tick,"missing response "+difficulty);
                    if (tick==DeliverySchedule.First*20)
                        Require(a.Rival.Inbound.Deliveries==1 && a.Rival.Inbound.Interval==DeliverySchedule.Period &&
                            a.Rival.Supplies-money==DeliverySchedule.Stores && a.Rival.Personnel-staff==DeliverySchedule.FirstRecruits,
                            "delivery advantage "+difficulty);
                    if (tick%100==0) Require(a.StateHash()==b.StateHash(),"divergent battle "+difficulty);
                }
                Require(a.Result==Ending.AlderLost && b.Result==a.Result && a.Evacuated==0,"battle result "+difficulty);

                // Compare identical orders at the starting FOB, independent of
                // what each commander would choose to spend its supplies on.
                var game=new Skirmish(vale,rules);
                var rival=game.Rival;
                rival.Personnel=12;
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

            // Two teams at the far side need a real foothold. A truck cannot substitute.
            var pass=new Skirmish(vale,rush);
            foreach (var team in pass.Sections(-1)) team.Safe=true;
            pass.StageCheck(1,Role.Line,pass.EastGate.BlockCenter(1));
            pass.StageCheck(1,Role.Hauler,pass.EastGate.BlockCenter(2));
            for (int i=0;i<20;i++) pass.Tick();
            Require(pass.AcrossGate==1 && !pass.RouteOpen,"driver counted at East Gate");
            pass.StageCheck(1,Role.Line,pass.EastGate.BlockCenter(2)+Vector2.right*6);
            while (pass.Ticks<rush.Deadline-Town.Seconds*20 && pass.Winner==0) pass.Tick();
            Require(pass.AcrossGate==2 && pass.Winner==0,"East Gate bypassed the route");
            pass.StageCheck(1,Role.Line,pass.Towns[0].BlockCenter(0));
            while (pass.Ticks<rush.Deadline && pass.Winner==0) pass.Tick();
            Require(pass.Ticks==rush.Deadline && pass.RouteOpen && pass.Result==Ending.ThornTaken,
                $"last-second crossing {pass.Ticks}, {pass.AcrossGate} squads, {pass.Result}");

            // The short battle must be winnable using the opening platoon and
            // the same street destinations as a right-click on each objective.
            var push=new Skirmish(vale,new MatchRules(BattleMode.Breakthrough,5,versus:true));
            foreach (var team in push.Sections(-1)) team.Safe=true;
            int assigned=0;
            foreach (var unit in push.Groups)
            {
                if (!unit.Stats.Human) continue;
                var town=unit.Id==0 ? push.Towns[1] : push.EastGate;
                int block=town.Approach(unit,assigned,push.IsGate(town));
                if (push.IsGate(town)) assigned|=1<<block;
                Require(push.Move(unit,town.BlockCenter(block),run:true),"Opening route refused at "+town.Name);
            }
            while (push.Winner==0 && push.Ticks<push.Rules.Deadline) push.Tick();
            Require(push.Result==Ending.ThornTaken && push.AcrossGate==2 && push.RouteOpen,
                $"Short crossing at {push.Seconds:F1}s, route {push.RouteOpen}, through {push.AcrossGate}, "+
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
            campaign.StageCheck(-1,Role.Medic,entry);
            Advance(campaign,1);
            Require(main.Capture==0 && !recruit.UnderAttack,"medics alone interrupted recruitment");
            var raiders=campaign.StageCheck(-1,Role.Line,entry);
            Advance(campaign,1);
            Require(main.Capture>0 && recruit.UnderAttack,"infantry did not interrupt recruitment at the yard");
            int held=recruit.Left;
            raiders.Safe=true;
            Advance(campaign,1);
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
            return $"lost and retaken headquarters, missed pickups, last-second crossing and short march in {push.Seconds:F1}s";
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

                Vector3 Hold(Vector2 screen) => Ground(lens,screen,rig).World(PivotHeight(lens,rig));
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

        // The level of the point the lens is centred on, and where a screen
        // point meets that level.
        static float PivotHeight(UnityEngine.Camera lens,FieldCamera rig)
        {
            var axis=lens.transform.forward;
            var origin=lens.transform.position;
            float along=Mathf.Abs(axis.x)>Mathf.Abs(axis.z) ? (rig.Focus.x-origin.x)/axis.x : (rig.Focus.y-origin.z)/axis.z;
            return origin.y+axis.y*along;
        }

        static Vector2 Ground(UnityEngine.Camera lens,Vector2 screen,FieldCamera rig)
        {
            float pivot=PivotHeight(lens,rig);
            var ray=lens.ScreenPointToRay(screen);
            return ray.GetPoint((pivot-ray.origin.y)/ray.direction.y).Ground();
        }

        static string Art() => CheckArt();

        public static string CheckArt()
        {
            MarkLayers();
            static void HudSource(string name) =>
                Require(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Editor/"+name+".png"),"missing HUD source: "+name);

            HudSource("Icons");
            var portraits=new HashSet<int>(Profile.SharedOrders.Select(FieldHud.Picture));
            foreach (var battery in Profile.Batteries)
            {
                HudSource("Portraits/"+battery.Family);
                Require(portraits.Add(FieldHud.Picture(battery)),battery.Name+" shares another unit's portrait");
            }
            // At map zoom the symbol can be the only way to tell two sites apart.
            var symbols=new Dictionary<int,string>();
            foreach (var plan in Blueprint.Catalog)
            {
                if (!plan.Placeable) continue;
                int icon=FieldHud.Glyph(plan.Type);
                Require(!symbols.TryGetValue(icon,out var other),$"{plan.Name} and {other} share the same map symbol");
                symbols.Add(icon,plan.Name);
            }
            // Team swaps the colour sheet, keeping one normal map per family.
            foreach (var name in new[]{"Uniform","Uniform_Rival","Uniform_Free","Uniform_China","Village",
                "VehicleWorks","VehicleWorks_Rival","VehicleWorks_Free","VehicleWorks_China","VehicleWorks_Neutral"})
            {
                var paint=Resources.Load<Material>("Field/Materials/"+name);
                var colour=Resources.Load<Texture2D>("Field/Models/"+name);
                var normal=Resources.Load<Texture2D>("Field/Models/"+name.Split('_')[0]+"_Normal");
                Require(paint && colour && normal && paint.mainTexture==colour &&
                    paint.GetTexture("_BumpMap")==normal && paint.IsKeywordEnabled("_NORMALMAP"),
                    "missing or stale paint: "+name);
            }
            var uniform=Resources.Load<Material>("Field/Materials/Uniform");
            foreach (var unit in Profile.SharedOrders.Where(u=>!Profile.Retired(u.Family)))
            foreach (var free in new[]{false,true})
            {
                var role=unit.Family;
                if (free && !Profile.HasDistrictModel(role))
                {
                    Require(unit.ModelFor(Faction.FreeTowns)==unit.Model && !unit.SwapsUniform(Faction.FreeTowns),
                        "Free Towns requested missing art for "+role);
                    if (!unit.Human)
                        Require(VehicleLibrary.For(unit,Faction.FreeTowns).Model==unit.Model,"wrong rebel chassis for "+role);
                    continue;
                }
                var variant=free ? unit.FreeModel : unit.RivalModel;
                var model=Resources.Load<GameObject>("Field/Models/"+unit.Model);
                var rival=Resources.Load<GameObject>("Field/Models/"+variant);
                Require(model,"missing art: "+unit.Model);
                Require(rival && rival!=model,"missing opposing art: "+variant);
                string portrait=free ? variant : unit.Model;
                HudSource("Portraits/"+portrait);
                if (!unit.Human)
                {
                    void Pivot(string part)
                    {
                        Require(model.transform.Find(unit.Model+"_"+part),unit.Model+" missing "+part);
                        Require(rival.transform.Find(variant+"_"+part),variant+" missing "+part);
                    }
                    var shell=role==Role.Mole ? "_Cab" : "";
                    var hull=model.transform.Find(unit.Model+shell).GetComponent<MeshFilter>().sharedMesh;
                    var other=rival.transform.Find(variant+shell).GetComponent<MeshFilter>().sharedMesh;
                    Require(other.vertexCount!=hull.vertexCount && (free ? unit.NameFor(Faction.FreeTowns) : unit.RivalName)!=unit.Name,
                        unit.Model+" has no distinct opposing body or name");
                    Pivot("Debris");
                    Pivot("Breach");
                    if (Profile.Armored(role)) { Pivot("Turret"); Pivot("Turret_Detail"); Pivot("Cradle"); Pivot("Emitter"); }
                    if (role is Role.Tank or Role.IFV or Role.Mole)
                    {
                        Pivot("Roll0_Detail"); Pivot("BeltL_Detail"); Pivot("BeltR_Detail");
                    }
                    else if (unit.Travel==Travel.Wheel) Pivot("Wheel00");
                    if (role==Role.AFV)
                    {
                        Pivot("Wheel01"); Pivot("Wheel10"); Pivot("Wheel11");
                        Pivot("Wheel02"); Pivot("Wheel12"); Pivot("Mast");
                    }
                    if (role==Role.IFV) Pivot("Gate_Detail");
                    if (role==Role.Mole)
                    {
                        Pivot("Cab"); Pivot("Boom"); Pivot("Stick"); Pivot("Bucket");
                        foreach (string joint in new[]{"Lift","Reach","Curl"})
                        {
                            Pivot(joint+"Ram_Detail");
                            Pivot(joint+"Rod_Detail");
                        }
                    }
                    if (role==Role.Ambulance) { Pivot("DoorL"); Pivot("DoorR"); Pivot("Step_Detail"); }
                    if (role is Role.Hauler or Role.IFV) Pivot("Gate");
                    if (role==Role.Hauler) { Pivot("Freight"); Pivot("Canopy"); Pivot("Bow_Detail"); }
                    continue;
                }
                HudSource("Portraits/Bust"+portrait);
                var skins=model.GetComponentsInChildren<SkinnedMeshRenderer>();
                var uniforms=FieldView.LoadUniform(variant);
                var opposing=rival.GetComponentsInChildren<SkinnedMeshRenderer>();
                Require(Resources.LoadAll<AnimationClip>("Field/Models/"+variant).Length==0,
                    variant+" imported duplicate clips");
                foreach (var skin in skins.Concat(opposing))
                    Require(skin.sharedMaterials.Length==1 && skin.sharedMaterial==uniform,
                        skin.name+" lost the shared uniform material");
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
                var animation=model.GetComponentInChildren<Animation>();
                foreach (string clip in new[]{"Stand","Walk","Run","Sprint","Limp","Crouch","Down","Help","Work","Build","Dig","Carry","Signal","Scramble","Vault",
                    "Throw","Dive","Drag","Dead","Prone","Crawl","Aim","KneelAim","ProneAim","CrouchWalk","Lower","Rise"})
                    Require(animation && animation[clip]!=null && animation[clip].length>.3f,role+" missing "+clip);
            }
            var bus=Resources.Load<GameObject>("Field/Models/"+Profile.FieldBus.FreeModel);
            Require(bus,"missing Branik command bus");
            HudSource("Portraits/"+Profile.FieldBus.FreeModel);
            foreach (string part in new[]{"Wheel00","Wheel01","Wheel10","Wheel11","Mast","Debris","Breach"})
                Require(bus.transform.Find(Profile.FieldBus.FreeModel+"_"+part),"Branik bus missing "+part);
            foreach (var model in new[]{"FreeCommand","FreeBunkhouse","FreeClinic","FreeRelay","FreeDepot","Farm","Mill","Stores","Aspen0","Command","Cut","Clinic","Hauler","Frame","Hangar","Barn","DistantPerson"})
                Require(Resources.Load<GameObject>("Field/Models/"+model),"missing "+model);
            static GameObject EditorModel(string model) =>
                AssetDatabase.LoadAssetAtPath<GameObject>($"{FieldArt.EditorModels}/{model}.fbx");
            var works=Resources.Load<Material>("Field/Materials/VehicleWorks");
            var ambulance=Resources.Load<GameObject>("Field/Models/Ambulance");
            Require(ambulance && works && ambulance.GetComponentInChildren<MeshRenderer>()?.sharedMaterial==works,
                "Ambulance did not use its shared vehicle paint");
            foreach (var name in new[]{"Barracks","MotorPool","Watchtower"})
            {
                Require(!Array.Exists(Blueprint.Catalog,p=>p.Model==name),name+" needs a player model");
                foreach (var model in new[]{name,"Free"+name})
                {
                    var site=EditorModel(model);
                    Require(site && works && site.GetComponentInChildren<MeshRenderer>()?.sharedMaterial==works,
                        model+" missing editor model or works paint");
                }
            }
            // Each imported smoke anchor must sit in its own octagonal pipe rim.
            foreach (var (model,count) in new[]{("Command",1),("Clinic",1),("Barracks",2)})
            {
                var asset=model=="Barracks" ? EditorModel(model) : Resources.Load<GameObject>("Field/Models/"+model);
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
            foreach(var shader in new[]{"AmberGround","Ink","Weather","Glazing"})
                Require(!ShaderUtil.ShaderHasError(Resources.Load<Shader>("Field/"+shader)),shader+" errors");
            var meadow=Resources.Load<Material>("Field/Meadow");
            foreach (var (slot,name) in new[]{("_BaseMap","RedSaltGround"),("_Cover","RedSaltCover"),
                ("_Canopy","RedSaltCanopy"),("_Grit","Grit"),("_Pasture","Pasture"),("_Straw","Straw"),
                ("_Loam","Loam"),("_Shingle","Shingle")})
            {
                var image=Resources.Load<Texture2D>("Field/"+name);
                Require(meadow && image && meadow.GetTexture(slot)==image,"missing or stale terrain layer: "+name);
            }
            var sheet=Resources.Load<Texture2D>("Field/Print");
            var district=Resources.Load<Texture2D>("Field/RedSaltDistrict");
            Require(district && district.width>=2560 && district.height>=2048 && district.mipmapCount>1 &&
                district.wrapMode==TextureWrapMode.Clamp,"district map needs two texels per metre and clamped mipmaps");
            var glyphs=Resources.Load<Texture2D>("Field/Glyphs");
            Require(sheet && sheet.width==2048 && sheet.height==4096 && sheet.mipmapCount>1,"missing shared HUD art");
            Require(glyphs && glyphs.width==2048 && glyphs.height==576 && glyphs.mipmapCount==1 &&
                glyphs.format==TextureFormat.R8,"HUD lettering must be a single R8 mask");
            var company=Resources.Load<Material>("Field/Company");
            foreach (var model in new[]{"FreeDistrictBus","FreeLogger","FreePassenger","FreeFreight","FreeShunter"})
            {
                var vehicle=EditorModel(model);
                Require(vehicle && vehicle.GetComponentInChildren<MeshFilter>(),"missing district transport "+model);
                var parts=vehicle.GetComponentsInChildren<MeshRenderer>();
                if (model=="FreeDistrictBus")
                    Require(company && parts.Length>0 && parts[0].sharedMaterial==company,"district bus lost its shared paint");
                Require(parts.Count(m=>m.name.Contains("_Wheel") && m.transform.localPosition.y>0)>=4,
                    "missing wheel pivots on "+model);
                foreach (var mesh in parts)
                    Require(mesh.sharedMaterial && mesh.sharedMaterial.mainTexture,"unpainted "+mesh.name);
            }
            return "Skin, clips, chart and Red Salt terrain present.";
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
            var game=new Skirmish(vale);
            var units=game.Teams(1);
            Require(game.Bases==1 && game.Groups.Count==4 && units[3].Role==Role.Mole && units[0].Role==Role.Line && units[1].Role==Role.Line &&
                units[2].Role==Role.Hauler && units[2].Reserve==units[2].Capacity && units[2].Capacity>0,
                "opening needs two rifle squads and a loaded field truck");
            Require(game.Map.Cuts.Count==0 && game.Personnel==0,"no prebuilt trenches or recruits");
            int initial=game.Rules.Supplies;
            Require(game.Deploy(Role.Line,out _)!=null && game.Supplies==initial,"personnel gate");
            var positions=new List<Vector2>();
            foreach(var g in game.Groups) foreach(var p in g.People) positions.Add(p.Position);
            const int first=DeliverySchedule.First*Production.TicksPerSecond;
            for(int i=1;i<=first+DeliverySchedule.Period*Production.TicksPerSecond;i++)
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
                if (offered && game.Company.UnitCost(role)<=game.Supplies)
                    Require(check.Success,"opening roster refused "+role+": "+check.Error);
                else
                    Require(!check.Success && game.Enqueue(role)==check.Error &&
                        (!offered || check.Missing==MissingResource.Supplies),"opening roster gate: "+role);
            }
            Require(game.Company.Queue.Count==0 && game.Company.Reserved==0 && game.Personnel==available && game.Supplies==opening,
                "refused unit reserved space or spent resources");
            var housing=Blueprint.Of(Works.Bunkhouse);
            int slots=game.Slots;
            var site=ClearSite(game,housing.Type,vale.home+new Vector2(-4,26));
            Require(game.Commission(housing.Type,site,site)==null,"bunkhouse order");
            Require(game.Supplies==opening-housing.Cost && game.Personnel==available-housing.Staff,"bunkhouse price");
            for (int t=0;t<20*120 && game.Producer(housing.Type)==null;t++) game.Tick();
            Require(game.Producer(housing.Type)!=null && game.Slots==slots+housing.Slots,"bunkhouse never opened");
            Require(game.Groups.All(g=>g.Role==Role.Mole || !g.ActiveOrder && g.Issued==0),"construction dispatched a squad or supply truck");
            float supplies=game.Supplies;
            int people=game.Personnel;
            var infantry=Profile.Roster[(int)Role.Line];
            Require(game.Deploy(Role.Line,out var recruits)==null && recruits.People.Length==infantry.Members,"line section size");
            Require(game.Personnel==people-infantry.Personnel && game.Supplies==supplies-game.Company.UnitCost(Role.Line),"line section price charged");
            Require((recruits.Position-game.Depot).magnitude<30,"squad mustered away from the FOB");
            var transport=game.Company.LightTransport;
            int carrierCost=game.Company.UnitCost(transport);
            for (int t=0;t<2*DeliverySchedule.Period*Production.TicksPerSecond && game.RecruitError(transport)!=null;t++) game.Tick();
            supplies=game.Supplies;
            people=game.Personnel;
            int carrierIndex=game.Groups.Count;
            string bought=game.Enqueue(transport);
            Require(bought==null,"vehicle purchase: "+bought+$" ({game.Supplies} supplies, {game.Personnel} people)");
            Require(game.Personnel==people-Profile.Roster[(int)transport].Personnel && game.Supplies==supplies-carrierCost,"vehicle price charged");
            Advance(game,Skirmish.Duration(transport));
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
            Require(!recruits.ActiveOrder && !carrier.ActiveOrder && (carrier.Position-game.Depot).magnitude<30,
                $"Recruits did not settle at the FOB: {recruits.Activity}, carrier {carrier.Activity} at {carrier.Position}");
            Require(game.Supplies>=game.Company.UnitCost(Role.Tank) || game.Deploy(Role.Tank,out _)!=null,"no overspending");
            game.Company.Supplies+=2000;
            game.Company.Personnel+=200;
            while (game.Count<game.Slots)
            {
                string error=game.Deploy(Role.Line,out var squad);
                Require(error==null,"fill roster with idle units: "+error);
                Require(squad.Number==game.Count.ToString() && !squad.ActiveOrder,"stable company number or idle order");
            }
            int personnel=game.Personnel;
            Require(game.Deploy(Role.Medic,out _)!=null && game.Personnel==personnel,"over-cap purchase");
        }

        // One player orders as soon as affordable, the other banks deliveries.
        static string Economy(Vale vale)
        {
            Role[] orders={Role.Line,Role.AntiArmor,Role.Medic,Role.Mortar,Role.Sniper,Role.Hauler,Role.Drone,Role.IFV};
            var results=new List<string>();
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:faction));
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
                    int seconds=i==0 ? DeliverySchedule.First : DeliverySchedule.Period;
                    if (i==3)
                    {
                        Require(saver.Personnel==DeliverySchedule.Reserve && saver.NextRecruits==0,
                            "idle army kept accumulating recruits");
                        Require(game.CheckRecruit(saver,Role.Tank,false,null,out _).Missing==MissingResource.Supplies,
                            "tank arrived before four deliveries");
                        // Reserve three just before loading, then refund once the truck departs.
                        int trip=(DeliverySchedule.TravelTicks+DeliverySchedule.UnloadTicks)/Production.TicksPerSecond;
                        Advance(game,seconds-trip-1);
                        float cash=saver.Supplies;
                        Require(game.OrderUnit(saver,Role.Medic)==null && saver.NextRecruits==0,
                            "queuing a refundable order freed convoy seats");
                        Advance(game,2);
                        game.CancelProduction(0,saver.Side);
                        Require(saver.Inbound.Loaded && saver.Personnel==DeliverySchedule.Reserve &&
                            saver.NextRecruits==0 && saver.Supplies==cash,"refund enlarged the reserve or lost supplies");
                        Advance(game,trip-2);
                        seconds=1;
                        Require(cash+saver.NextSupplies>=saver.UnitCost(Role.Tank),"four deliveries cannot fund a tank");
                        Require(saver.Inbound.State==Freight.Unloading && game.OrderUnit(saver,Role.Sniper)==null,
                            "could not recruit during unloading");
                        parked=saver.Supplies;
                        Require(saver.NextRecruits==0 && saver.NextSupplies==banked,"spending repacked a truck in transit");
                    }
                    Advance(game,seconds);
                    if (i==3)
                        Require(saver.Supplies==parked+banked && saver.NextRecruits==0,
                            "unmustered marksmen stopped occupying reserve seats");
                    // The 34s marksman order finishes after the next truck has loaded.
                    if (i==4)
                        Require(saver.Personnel==DeliverySchedule.Reserve-2 && saver.Supplies==parked+2*banked &&
                            saver.NextRecruits==2 && saver.NextSupplies==partial,"pending order changed a packed load");
                    if (i==5)
                        Require(saver.Personnel==DeliverySchedule.Reserve && saver.Supplies==parked+2*banked+partial,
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
                    if (check.Shortage) continue;
                    Require(game.OrderUnit(buyer,next)==null,$"{faction} order {next} failed: {check.Error}");
                    timeline.Add($"{next}@{game.Ticks/Production.TicksPerSecond}s");
                    ordered++;
                }
                Advance(game,Skirmish.Duration(orders[^1]));
                Require(buyer.Count==opening+orders.Length && buyer.Reserved==0 && buyer.Queue.Count==0,
                    $"{faction} mustered {buyer.Count-opening} of {orders.Length} with {buyer.Slots} slots");
                Require(saver.Personnel==DeliverySchedule.Reserve && saver.NextRecruits==0,"idle recruits kept growing");
                results.Add($"{faction} {buyer.Count}/{buyer.Slots}, {buyer.Supplies} supplies, {buyer.Personnel} people, {string.Join(" ",timeline)}");

                // A medic takes the last slot after the only excavator is destroyed.
                game.Sections(1)[3].Leader.Health=Condition.Dead;
                Advance(game,DeliverySchedule.Period);
                Require(buyer.Count==buyer.Slots-1 && game.Enqueue(Role.Medic)==null,"lost excavator did not free its slot");
                Advance(game,DeliverySchedule.Period);
                for (int i=0;i<3 && buyer.Supplies<2*buyer.UnitCost(Role.Mole);i++) Advance(game,DeliverySchedule.Period);
                float money=buyer.Supplies;
                int people=buyer.Personnel, cost=buyer.UnitCost(Role.Mole);
                Require(buyer.Count==buyer.Slots && money>=2*cost && people>=2 && game.BuildError(Works.Bunkhouse)!=null,
                    $"{faction} recovery setup: {buyer.Count}/{buyer.Slots}, {money} supplies, {people} people");
                var planner=new Commander(buyer,vale.relays);
                planner.Think(game.Headquarters,game.Ticks);
                Require(planner.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.Mole),
                    "commander left the army without a builder at capacity");
                Require(game.Enqueue(Role.Mole)==null && buyer.Supplies==money-cost && buyer.Personnel==people-1 &&
                    game.Enqueue(Role.Mole)!=null && buyer.Reserved==1,"replacement price or duplicate order");
                game.CancelProduction(0);
                Require(buyer.Supplies==money && buyer.Personnel==people && buyer.Reserved==0 && game.Enqueue(Role.Mole)==null,
                    "cancelled replacement was not refunded or could not be ordered again");
                Advance(game,Skirmish.Duration(Role.Mole));
                Require(buyer.Count==buyer.Slots+1 && buyer.Queue.Count==0 && game.BuildError(Works.Bunkhouse)==null &&
                    game.Enqueue(Role.Mole)!=null && game.Enqueue(Role.Medic)!=null,"emergency dispatch failed or bypassed the limit twice");
                Require(game.Prebuild(Works.Bunkhouse)!=null && game.Enqueue(Role.Medic)==null,
                    "housing did not reopen recruitment after a full-roster recovery");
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

        // Sandbags give cover and stop vehicles; wire stops people on foot;
        // a squad then mans the bunker's five firing posts.
        static string Defences(Vale vale)
        {
            var game=new Skirmish(vale);
            Advance(game,100);
            var a=ClearSite(game,Works.Sandbags,vale.home+new Vector2(0,24),new Vector2(8,0));
            var b=a+new Vector2(8,0);
            Require(game.Commission(Works.Sandbags,a,b)==null,"sandbag order");
            int Ours() { int n=0; foreach (var line in game.Map.Defences) if (line.side>0) ++n; return n; }
            bool partial=false;
            for (int t=0;t<20*90 && Ours()==0;t++)
            {
                game.Tick();
                if (partial) continue;
                foreach (var work in game.WorksInProgress)
                    if (work.Type==Works.Sandbags && work.VisibleMetres>=2 && work.VisibleMetres<5)
                    {
                        partial=true;
                        Require(!game.Map.Routes.Free(a+Vector2.right,Travel.Foot) &&
                            game.Map.Routes.Free(b-Vector2.right,Travel.Foot),"unfinished wall blocked the wrong span");
                    }
            }
            Require(partial,"no partial wall observed");
            Require(Ours()>=1,"sandbag wall built");
            var middle=(a+b)*.5f;
            var beside=middle+Vector2.up*.9f;
            Require(game.Map.Sheltered(beside) && game.Map.Routes.Free(beside,Travel.Foot),"cover behind the wall");
            Require(!game.Map.Routes.Free(middle,Travel.Foot) && !game.Map.Routes.Free(middle,Travel.Wheel),
                "people and vehicles stopped by sandbags");
            for (int t=0;t<20*40 && game.BuildError(Works.Wire)!=null;t++) game.Tick();
            var c=ClearSite(game,Works.Wire,vale.home+new Vector2(-6,-26),new Vector2(0,10),p => game.Map.Routes.Free(p+new Vector2(0,5),Travel.Wheel));
            var d=c+new Vector2(0,10);
            Require(game.Commission(Works.Wire,c,d)==null,"wire order");
            for (int t=0;t<20*90 && Ours()<2;t++) game.Tick();
            Require(Ours()>=2 && !game.Map.Routes.Free((c+d)*.5f,Travel.Foot) && game.Map.Routes.Free((c+d)*.5f,Travel.Wheel),
                $"wire stops people, not vehicles: {Ours()} lines, foot {game.Map.Routes.Free((c+d)*.5f,Travel.Foot)}, wheel {game.Map.Routes.Free((c+d)*.5f,Travel.Wheel)}, crew {game.Groups[0].Task} {game.Groups[0].Activity}, jobs {game.WorksInProgress.Count}");
            var spot=ClearSite(game,Works.Bunker,vale.home+new Vector2(10,20));
            Require(game.Commission(Works.Bunker,spot,spot)==null,"bunker order");
            Structure Built(Vector2 at,string model)
            {
                foreach (var b in game.Structures) if (b.Model==model && (b.Center-at).sqrMagnitude<1) return b;
                return null;
            }
            for (int t=0;t<20*150 && Built(spot,"Bunker")==null;t++) game.Tick();
            var bunker=Built(spot,"Bunker");
            Require(bunker!=null,"bunker built");
            Require(bunker.Capacity==5 && bunker.Fortification==Structure.Fortified,"bunker posts and protection");
            Advance(game,50);
            Require(game.Deploy(Role.Line,out var line)==null,"squad for the bunker");
            Require(game.Garrison(line,bunker),"man the bunker");
            for (int t=0;t<20*90 && bunker.Inside<5;t++) game.Tick();
            Require(bunker.Inside==5 && bunker.Side==1,$"bunker manned by {bunker.Inside}");
            return $"sandbags, wire, {bunker.Name} manned by {bunker.Inside}";
        }

        static void Orders(Vale vale)
        {
            var game=new Skirmish(vale);
            var group=game.Groups[0];
            var initial=group.Position;
            var destination=vale.home+new Vector2(54,8);
            Require(game.Move(group,destination),"move east of camp");
            game.Tick();
            Require(group.Pending && initial==group.Position,"instant order or reply");
            Advance(game,5);
            Require(!group.Pending && group.Position!=initial,"missing acknowledgement");
            Require(game.Groups[1].Issued==0,"unselected squad dispatched");
            game.UpdateCourse(group);
            Require(group.Course.Count>0 && group.Place==vale.Size.Grid(destination),"destination or planned route missing");
            var end=group.Course[group.Course.Count-1];
            var site=ClearSite(game,Works.Sandbags,vale.home+Vector2.up*30,Vector2.right*8);
            int issued=group.Issued;
            Require(game.Commission(Works.Sandbags,site,site+Vector2.right*8)==null,"wall during movement");
            game.UpdateCourse(group);
            Require(group.Course.Count>0 && group.Course[^1]==end && group.Issued==issued,"building replaced a move");
            game.Cancel(game.WorksInProgress[0]);
            Advance(game,5);
            game.UpdateCourse(group);
            Require(!group.Pending && group.Place==vale.Size.Grid(destination) && group.Course.Count>0 &&
                group.Course[^1]==end,"cancelled wall changed the squad's route");
            Advance(game,50);
            Require((group.Position-destination).sqrMagnitude<36,"squad failed to reach its destination");
            Require(!game.SetRally(Vector2.left) && !game.HasRally,"rally outside the survey");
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
                channel.Share(source.Leader,false);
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
            radio.Advance(11);
            Require(source.People[1].Heard.HasValue && !source.People[1].Seen.HasValue && first.Contacts.Count==0,"local reports");
            Require(source.People[1].Heard.Value.Position==sighting.Position && radio.Backlog==1,
                "relay used a later observation or lost the pending report");
            var own=new Force(-1,home,"Test",0);
            string Plan(Commander c) { var text=""; foreach (var d in c.Orders) text+=d.Kind+" "+d.Point+" "+d.Reason+";"; return text; }
            var general=new Commander(own,vale.relays);
            general.Think(first,11);
            var quiet=Plan(general);
            source.Leader.Position+=new Vector2(32,-24);
            var same=new Commander(own,vale.relays);
            same.Think(second,11);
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

        static void Rescue(Vale vale)
        {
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
            for(int i=0;i<112;i++) medic.Step(map,i);
            Require(member.Health==Condition.Fit && team.People[1].Duty==Duty.Waiting,"aid without moving everyone");
            var casualty=team.People[3];
            casualty.Health=Condition.Unable;
            casualty.Position=new Vector2(54,103);
            var buddy=team.People[4];
            buddy.Position=casualty.Position+Vector2.right;
            buddy.Assist(map,casualty);
            int experience=buddy.Experience;
            bool carried=false;
            string trace="";
            for(int i=0;i<625;i++) { buddy.Step(map,i); carried|=casualty.Duty==Duty.Evacuated; if (i%25==0) trace+=$" {i}:{buddy.Duty}/{buddy.Walking}/{buddy.Position}/{casualty.Health}/{casualty.Aid:F2}"; }
            Require(carried && casualty.Health==Condition.Fit && buddy.Experience>experience,$"buddy rescue: carried {carried}, casualty {casualty.Health} {casualty.Duty} aid {casualty.Aid:F2}, buddy {buddy.Duty} walking {buddy.Walking} at {(buddy.Position-casualty.Position).magnitude:F1} m, experience {buddy.Experience-experience}"+trace);

            var alone=team.People[5];
            alone.ResolveInjury(map,true,1,0,Vector2.right,true);
            var helped=team.People[1];
            helped.ResolveInjury(map,true,1,0,Vector2.left,true);
            medic.Position=helped.Position;
            int deadline=alone.AidDeadline;
            Require(deadline>=800 && deadline<950,"first untreated injury timing");
            for (int i=1;i<=deadline;i++)
            {
                if (i==helped.AidDeadline-100) medic.Assist(map,helped);
                medic.Step(map,i);
                alone.Step(map,i);
                helped.Step(map,i);
                if (i==deadline-1) Require(alone.Health==Condition.Unable,"premature bleed-out");
            }
            Require(alone.Health==Condition.Dead && !alone.Mobile,"unattended casualty survived");
            Require(alone.InjuryTick==deadline && !alone.HeadImpact && alone.ImpactDirection==Vector2.zero,
                "expiry replayed the original hit");
            for (int i=deadline+1;i<=deadline+500;i++) { medic.Step(map,i); helped.Step(map,i); }
            Require(helped.Health==Condition.Fit,"late medic failed to save casualty");
            Require(helped.InjuryTick==-1 && !helped.HeadImpact && helped.ImpactDirection==Vector2.zero,
                "recovery retained an injury cue");
            medic.Assist(map,alone);
            Require(alone.Helper==null,"rescue assigned to the dead");
            var game=new Skirmish(vale);
            var unit=Crew(game,game.Groups[0]);
            foreach (var p in unit.People)
            {
                p.ResolveInjury(game.Map,true,0);
                p.ReceiveAid(100);
                Require(!p.Mobile && p.Health==Condition.Dead,"a fatal outcome was revived");
            }
            Advance(game,8);
            Require(game.Count==game.OpeningCount-1 && game.Groups[0].Dead==unit.People.Length && game.Groups[0].Activity=="No survivors" &&
                game.Headquarters.Fatalities==unit.People.Length,"permanent losses not reported correctly");
            int finalReport=game.Groups[0].ReportedAt;
            Advance(game,12);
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
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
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
            for (int t=1;t<600;t++)
            {
                local.Step(isolated,t);
                casualty2.Step(isolated,t);
                if ((casualty2.Position-destination).sqrMagnitude<2) arrived=true;
                if (arrived) Require((casualty2.Position-destination).sqrMagnitude<4,"carried patient away from care");
                if (casualty2.Health==Condition.Fit) break;
            }
            Require(arrived && casualty2.Health==Condition.Fit,"local medic failed to complete recovery");
        }

        static string Combat()
        {
            // A flat strip at the west edge isolates the comparison from terrain,
            // buildings, base healing and unrelated operation forces.
            var vale=Vale.Load();
            vale.props=Array.Empty<Vale.Prop>();
            Array.Clear(vale.levels,0,vale.levels.Length);
            var at=new Vector2(25,213);
            Skirmish Encounter(float gap,out Section open,out Section dug,bool excavate=true)
            {
                var game=new Skirmish(vale);
                open=game.StageCheck(1,Role.Line,at);
                dug=game.StageCheck(-1,Role.Line,at+Vector2.right*gap);
                if (excavate) game.Map.Excavate(dug.Destination-Vector2.up*10,dug.Destination+Vector2.up*10);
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
            var fight=Encounter(30,out var exposed,out var trench);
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
                p=>p.Witness?.Team==observers),"a blocked squad masked an observer's clear view");
            Person FirstObserver(Person subject) => screened.Teams(1).Where(team=>!team.Safe && !team.Isolated)
                .SelectMany(team=>team.People).FirstOrDefault(p=>p.Mobile &&
                    new Look(p,screened.Ticks,true).Sees(screened.Map,subject,retainWitness:false));
            foreach (var subject in opponents.People)
                Require(subject.Witness==FirstObserver(subject) && subject.LiveWitness==null,
                    "the preview reordered ground witnesses or retained a new contact");
            int witnessed=opponents.People.Count(p=>p.Witness==splitObserver);
            Require(witnessed>0 && witnessed<opponents.People.Length,"split observer did not divide the formation");
            splitObserver.Position=splitObserver.Previous;
            foreach (var team in screened.Teams(1)) team.HoldFire=true;
            opponents.HoldFire=true;
            screened.Tick();
            Require(Array.TrueForAll(opponents.People,p=>p.LiveWitness?.Team==observers),
                "the first live sample lost the observers' clear view");
            screened.Map.BlockSite(center+Vector2.up*22,6,8);
            screened.Tick();
            screened.VisibleEnemies(1,samples);
            Require(samples.Count==0 && Array.TrueForAll(opponents.People,p=>p.LiveWitness==null),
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
                Require(first?.Team==flank && subject.LiveWitness==first && subject.Witness==first,
                    $"Sight at {subject.Position} ({subject.Stance}) expected flank {flank.Id}, direct {first?.Team.Id}, live {subject.LiveWitness?.Team.Id}, preview {subject.Witness?.Team.Id}");
            }
            // Use fresh encounters so a remembered sighting cannot extend the next one's range.
            void CheckReach(Role role,float gap,bool visible,bool selected)
            {
                var game=new Skirmish(vale);
                var team=game.StageCheck(1,role,at);
                var other=game.StageCheck(-1,Role.Line,at+Vector2.right*gap);
                foreach (var p in other.People) p.NextRound=int.MaxValue;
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
            CheckReach(Role.Line,Person.RifleRange-5,true,true);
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
            Advance(fight,40);
            int Hits(Section team)
            {
                int n=0;
                foreach (var p in team.People) n+=p.Injuries;
                return n;
            }
            int losses=Hits(exposed),protectedLosses=Hits(trench);
            Require(losses*2>=exposed.People.Length && losses>=2*protectedLosses,$"trench comparison {losses} vs {protectedLosses} wounds");
            foreach (var p in exposed.People) p.Wound(true);
            fight.Tick();
            fight.VisibleEnemies(1,samples);
            Require(samples.Count==0 && fight.Headquarters.Contacts.Count>0,"reported enemies visible after loss of sight");
            Advance(fight,100);
            Require(!fight.Groups[exposed.Id].Ready && fight.Groups[exposed.Id].Present==0,"dead members counted as available");
            var equal=Encounter(30,out var a,out var b,false);
            Advance(equal,5);
            int opening=Hits(a)+Hits(b);
            Advance(equal,35);
            int sustained=Hits(a)+Hits(b);
            Require(opening<a.People.Length && (sustained-opening)*2>=a.People.Length,$"equal sections: {opening} wounds at 5s, {sustained} at 40s");
            // Let both squads identify the cluster before the opening burst
            // can pin or kill every thrower. The combat loop chooses the throw.
            Skirmish GrenadeEncounter(bool excavate,out Section targets)
            {
                var game=Encounter(18,out var attackers,out targets,excavate);
                foreach (var p in attackers.People) p.NextRound=100;
                foreach (var p in targets.People) p.NextRound=100;
                return game;
            }
            var close=GrenadeEncounter(true,out var defenders);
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
            foreach (var p in throwers.People) p.NextRound=int.MaxValue;
            foreach (var p in packed.People) p.NextRound=int.MaxValue;
            warning.LaunchGrenade(throwers.Leader,packed.Leader,packed.Destination);
            for (int i=0;i<Grenade.Flight;i++) warning.Tick();
            bool reacted=packed.People.Any(p=>p.DiveUntil>warning.Ticks || p.FlinchTick==warning.Ticks);
            // A packed trench can have no safe landing. Exercise the full
            // dive separately where neither shoulder is against a wall.
            var clear=GrenadeEncounter(false,out var outside);
            bool dived=false;
            for (int i=0;i<240 && !dived;i++)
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
            var carrier=new Section(0,1,Role.Warden,"Carrier",at,-1,map,5).Leader;
            for (int i=1;i<Profile.Durability(carrier.Team.Role);i++) carrier.Wound(false);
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
            p.Step(map,60);
            Require(p.Duty==Duty.SeekingShelter && p.Destination.x<at.x && p.Goal==goal,
                "open advance did not backtrack or lost its order");
            for (int tick=61;tick<=300;tick++)
            {
                if (tick%12==0) p.See(Contact(tick));
                p.Step(map,tick);
            }
            Require(p.Duty==Duty.Moving && p.Destination==goal && p.Position.x>at.x,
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

            map=new Battlefield(vale);
            var wall=at+Vector2.right*5;
            map.Fence(Works.Sandbags,wall-Vector2.up*5,wall+Vector2.up*5);
            p=new Section(0,1,Role.Line,"Test",at,-1,map,0).Leader;
            p.Accept(map,at+new Vector2(4,14),1);
            p.Hear(Contact(6));
            p.Step(map,6);
            Require(p.Duty==Duty.SeekingShelter && map.Sheltered(p.Destination) &&
                p.CoveredHere(map,p.Destination,6),"ignored usable shelter on a shared sighting");
            p.Team.OrderedStance=Stance.Stand;
            p.Accept(map,at-Vector2.right*10,2);
            p.Suppress(ahead,.1f,7);
            p.Step(map,7);
            Require(p.Duty==Duty.Moving && p.Destination.x<at.x && p.Stance==Stance.Stand,
                "vehicle reaction overrode a withdrawal or manual posture");
        }

        // A squad walks in through the door to the window posts, the rest take
        // cover outside while the building is fortified. Hostile
        // fire wears it down and a collapse throws the garrison out hurt;
        // the other side's commander takes buildings near its posts.
        static string Buildings(Vale vale)
        {
            DistrictModels(vale);
            WindowWatch(vale);
            CloseWatch();
            DoorContest();
            TerraceWatch();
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
            Advance(game,60);
            Require(game.Deploy(Role.Line,out var squad)==null,"squad");
            Structure house=null;
            float best=float.MaxValue;
            foreach (var b in game.Structures)
            {
                float d=(b.Door-squad.Position).sqrMagnitude;
                if (b.Model!="Ruin" && d<best) { best=d; house=b; }
            }
            Require(game.Garrison(squad,house),"hold order");
            Require(squad.Target==house.Id && squad.Pending,"order pending, roof target");
            Advance(game,70);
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
            Require(game.Fortify(house)==null && game.Supplies==supplies-Structure.Price,"fortify order and price");
            Advance(game,60);
            Require(house.Fortification==1,"sandbagged after one visit: "+house.Fortification);
            Require(game.Fortify(house)==null,"second visit");
            Advance(game,60);
            Require(house.Fortification==Structure.Fortified,"bunkered after two visits: "+house.Fortification);
            // A third visit is only ever a repair. The resident scouts may have
            // traded shots with the garrison by now, so judge it on whole walls.
            float wear=house.Integrity;
            house.Integrity=1;
            Require(game.FortifyError(house)!=null,"fortification not capped");
            house.Integrity=wear;

            game.Move(squad,house.Door+(house.Door-house.Center).normalized*12);
            Advance(game,30);
            Require(house.Inside==0 && squad.Garrison<0,"squad walked back out");
            foreach (var g in game.Groups)
                for (int i=0;i<g.People.Length;i++)
                    Require(game.Map.Routes.Free(game.FriendlyMotion(g,i,1).Position,Travel.Foot),"someone left inside the walls");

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
            Require(siege.Fortify(held)!=null && !Seen(),"remote construction revealed an unseen garrison");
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
            Require(held.Collapsed && held.Inside==0 && held.Capacity==0,$"{held.Name} standing, {held.Inside} inside");
            foreach (var holder in held.Holders) Require(holder==null,"reservation survived collapse");
            foreach (var person in garrison)
                Require(!person.Inside && person.Building!=held && person.Post<0 && person.Lift==0 &&
                    !held.Contains(person.Position) && siege.Map.Routes.Free(person.Position,Travel.Foot),
                    $"{person.Name} at collapse: {person.Position}, inside={person.Inside}, post={person.Post}, building={person.Building?.Name}");
            Advance(siege,5);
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
            var names=new List<string>{"Farm","Mill","Barn","Hangar"};
            foreach (var plan in Architecture.Plans.buildings)
            {
                names.Add(plan.name);
                var house=new Structure(names.Count,plan.name,null,new Vector2(20*names.Count,40),0,4,routes);
                var prefab=Resources.Load<GameObject>("Field/Models/"+plan.name);
                Require(prefab && house.CanAdapt && house.Capacity<=32,"invalid district model "+plan.name);
                var parts=new Dictionary<string,MeshFilter>();
                foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
                    parts.Add(filter.name,filter);
                MeshFilter Part(string part)
                {
                    Require(parts.TryGetValue(plan.name+"_"+part,out var f) && f.sharedMesh.vertexCount>0,
                        plan.name+" missing "+part);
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
                var roof=Points("Roof");
                if (house.RoofAccess)
                {
                    ConstructionChecks.CheckDeckSupport(house,roof,Part("Roof").sharedMesh.triangles);
                    ConstructionChecks.CheckDeckSupport(house,Points("RoofDamaged"),Part("RoofDamaged").sharedMesh.triangles);
                }
                float peak=0;
                foreach (var v in roof) peak=Mathf.Max(peak,v.y);
                if (plan.flue!=Vector2.zero)
                    Require(ConstructionChecks.Supports(roof,Part("Roof").sharedMesh.triangles,plan.flue,peak,.2f),
                        plan.name+" smoke missed its chimney");
                Require(Mathf.Abs(peak-house.Height)<.04f,$"{plan.name} peak {peak} vs {house.Height}");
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
                    Require(found,$"{plan.name} post {i} faces a blank wall at {pane}");
                    ++windows;
                }
                Require(rooftop==(house.RoofAccess ? 4 : 0),plan.name+" roof access mismatch");
                if (rooftop>0) ++terraces;
            }
            InteriorCuts(names);
            return $"{total} lots, {windows} glazed openings, {terraces} new walkable roof designs";
        }

        static void InteriorCuts(List<string> names)
        {
            foreach (var name in names)
            {
                var model=Resources.Load<GameObject>("Field/Models/"+name);
                bool two=name=="Farm" || name=="Mill" || Architecture.Find(name)?.upper==true;
                int shells=0;
                foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
                {
                    bool upper=filter.name.Contains("_Upper");
                    bool room=filter.name.Contains("_Rooms");
                    if (!room && !(two ? filter.name.EndsWith("_Ground") || filter.name.EndsWith("_Upper") :
                        filter.name==name)) continue;
                    var source=filter.sharedMesh;
                    Require(source.isReadable && source.subMeshCount==1,"unusable cutaway: "+filter.name);
                    var local=model.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                    var cut=FieldView.CutInterior(source,local,name,upper,room);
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
                                p.z>=well.yMin-.007f && p.z<=well.yMax+.042f)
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

        static void CloseWatch()
        {
            var flat=Vale.Load();
            Array.Clear(flat.levels,0,flat.levels.Length);
            flat.props=new[]{new Vale.Prop {model="Farm",x=210,z=211,size=1,radius=3.6f}};
            var game=new Skirmish(flat);
            var house=game.Map.Structures.Find(b=>b.Model=="Farm");
            var team=game.StageCheck(1,Role.Line,house.Door);
            foreach (var p in team.People)
            {
                p.Position=p.Previous=house.Door;
                Require(p.Hold(game.Map,house,1),"close watch reservation");
            }
            for (int i=0;i<210;i++) game.Tick();
            var guard=Array.Find(team.People,p=>p.AtPost && !house.IsRoof(p.Post));
            Require(guard!=null,"no close watch at a window");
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
            bool inside=false,outside=false;
            for (int i=0;i<80 && !(inside && outside);++i)
            {
                game.Tick();
                foreach (var shot in game.Shots)
                {
                    inside|=shot.Side>0;
                    outside|=shot.Side<0;
                }
            }
            Require(inside && outside,$"close window encounter: inside {inside}, outside {outside}");
        }

        static void Surrender()
        {
            var flat=Vale.Load();
            Array.Clear(flat.levels,0,flat.levels.Length);
            flat.props=new[]{new Vale.Prop {model="Farm",x=210,z=211,size=1,radius=3.6f}};
            var game=new Skirmish(flat);
            var town=new Town(game.Map,0);
            Section Place(int side,Vector2 at)
            {
                var team=game.StageCheck(side,Role.Line,at);
                // Isolate the decision and radio round trip from fresh injuries.
                foreach (var p in team.People) p.NextRound=int.MaxValue;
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
            Advance(game,3);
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
            for (int i=0;i<6;i++) game.Tick();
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
            Advance(game,9);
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
            Advance(game,2);
            Require(!guests.Surrendered && !hosts.Surrendered,"ordinary contact triggered surrender");
            guests.Garrison=house;
            foreach (var p in guests.People) Require(p.Hold(game.Map,house,guests.LastOrder),"entry refused");
            foreach (var p in guests.People) p.GiveGround(game.Map,game.Ticks);
            Advance(game,3);
            Require(guests.Surrendered && guests.Garrison==null && !hosts.Surrendered &&
                Array.TrueForAll(house.Holders,p=>p==null || p.Team!=guests),"lost entry left hostile reservations");
        }

        static void DoorContest()
        {
            var flat=Vale.Load();
            Array.Clear(flat.levels,0,flat.levels.Length);
            flat.props=new[]{new Vale.Prop {model="Farm",x=210,z=211,size=1,radius=3.6f}};
            var map=new Battlefield(flat);
            var house=map.Structures.Find(b=>b.Model=="Farm");
            Section Team(int side,int key)
            {
                var s=new Section(0,side,Role.Line,"Door",house.Door,-1,map,key);
                s.Accepted=new OrderDetails { Kind=Intent.Garrison,Building=house.Id };
                s.Garrison=house;
                s.LastOrder=s.LastReceived=1;
                foreach (var p in s.People) p.LastOrder=1;
                return s;
            }
            int tick=0;
            var visitors=Team(1,10);
            var residents=Team(-1,30);
            var visitor=visitors.Leader;
            var guard=residents.Leader;
            var desk=new CommandPost();
            desk.Register(visitors);
            var record=desk.Units[0];
            void Arrive(Person p)
            {
                p.Position=p.Previous=house.Door;
                Require(p.Hold(map,house,p.Team.LastOrder),"door order rejected");
            }
            void Step()
            {
                ++tick;
                foreach (var s in map.Residents)
                    foreach (var p in s.People)
                        if (p.Building!=null) p.Step(map,tick);
                house.Census();
                house.ResolveEntry(map,tick);
            }
            // A distant reservation must not own the house. Leave the visitor
            // off the movement clock until the nearer team has crossed.
            visitor.Position=visitor.Previous=house.Door+(house.Door-house.Center).normalized*35;
            Require(visitor.Hold(map,house,1) && visitor.Post>=0,"remote reservation");
            Arrive(guard);
            for (int i=0;i<300 && !guard.AtPost;i++) guard.Step(map,++tick);
            house.Census();
            Require(guard.AtPost && house.Side==-1 && visitor.Post<0 && !house.Contested,"remote reservation excluded arrival");
            int window=guard.Post;
            Arrive(visitor);
            for (int i=0;i<100 && !guard.Meeting;i++) Step();
            Require(guard.Meeting && !guard.AtPost && !visitor.Inside && !record.Entry.Active,"entry bypassed door or radio");
            Step();
            // Interrupt the descent, then reissue. No lost window or progress
            // from the first approach, even halfway between junctions.
            visitors.Accepted.Kind=Intent.Hold;
            visitors.Garrison=null;
            visitor.Accept(map,visitor.Position,++visitors.LastOrder);
            for (int i=0;i<300 && !guard.AtPost;i++) Step();
            Require(!house.Contested && guard.AtPost && guard.Post==window && guard.Position==house.Post(window) &&
                visitor.Building==null,"interrupted challenge lost a post or kept running");
            visitors.Accepted.Kind=Intent.Garrison;
            visitors.Garrison=house;
            visitors.LastReceived=++visitors.LastOrder;
            foreach (var p in visitors.People) p.LastOrder=visitors.LastOrder;
            Arrive(visitor);
            for (int i=0;i<400 && !guard.AtDoorway;i++) Step();
            Require(guard.AtDoorway && guard.Position==house.Doorway && guard.Lift==0 && !guard.AtPost,"door skipped the indoor route");
            Require(FieldHud.Status(new PersonReport(guard,tick))=="At door" &&
                !new Look(visitor,tick,true).Sees(map,guard),"door lost its report or exposed a hidden occupant");
            for (int i=0;i<25;i++) Step();
            var packet=new RollCall(visitors,tick);
            var other=new RollCall(residents,tick);
            Require(packet.Entry.Active && packet.Entry.Progress<0 && packet.Entry.Progress==-other.Entry.Progress &&
                packet.Held==0 && other.Held==1 && !record.Entry.Active,"door balance or early report");
            guard.Hold(map,house,guard.LastOrder);
            Step();
            Require(guard.AtDoorway && new PersonReport(guard,tick).Entry.Progress>=other.Entry.Progress,
                "repeated building order reset progress");
            Arrive(visitors.People[1]);
            Arrive(visitors.People[2]);
            for (int i=0;i<100 && new PersonReport(visitor,tick).Entry.Progress<=0;i++) Step();
            desk.Receive(packet,tick);
            Require(record.Entry.Progress<0 && record.Activity==packet.Entry.Status && desk.Contacts.Count==0,
                "late report disclosed current progress or unseen occupants");
            desk.Receive(new RollCall(visitors,tick),tick);
            Require(record.Entry.Progress>0 && house.Side==-1 && !visitor.Inside,"arrivals did not reverse the encounter");
            for (int i=0;i<450 && !visitor.AtPost;i++)
            {
                Step();
                Require(!guard.Inside || !visitor.Inside,"two sides shared a window");
            }
            Require(visitor.AtPost && house.Side==1 && guard.Building==null && residents.Garrison==null &&
                !house.Contested && guard.Mobile,"handover lost a person or retained an assignment");

            // Reverse sides. One visitor against the settled group must be
            // turned away once, with no free retries after losing the order.
            residents.Garrison=house;
            residents.Accepted.Building=house.Id;
            Arrive(guard);
            for (int i=0;i<600 && guard.Building!=null;i++) Step();
            Require(guard.Building==null && residents.Garrison==null && residents.Reply==OrderReply.Refused &&
                house.Side==1 && !house.Contested && guard.Mobile,"defence never resolved or silently restarted");
            residents.Garrison=house;
            residents.Accepted.Building=house.Id;
            Arrive(guard);
            for (int i=0;i<300 && !house.Contested;i++) Step();
            Require(house.Contested,"fresh entry order could not retry");
            foreach (var p in visitors.People)
                if (p.Inside) p.Wound(true,tick);
            for (int i=0;i<350 && !guard.AtPost;i++) Step();
            Require(guard.AtPost && house.Side==-1 && !house.Contested && !visitor.Inside &&
                visitor.Health==Condition.Unable && map.Routes.Free(visitor.Position,Travel.Foot),
                "incapacitated occupants blocked entry or were lost");

            // Exercise actual order delivery, crowd movement and the round trip
            // to the command post, then stop a live challenge via the player API.
            // Isolate the door challenge. The visitors must survive the nine seconds
            // outside after Stop so the same squad can contest the entrance again.
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true));
            house=game.Map.Structures.Find(b=>b.Model=="Farm");
            var home=game.StageCheck(-1,Role.Line,house.Door);
            home.DirectFire(game.Ticks,hold:true);
            foreach (var p in home.People)
            {
                p.Position=p.Previous=house.Door;
                Require(p.Hold(game.Map,house,1),"resident entry");
            }
            for (int i=0;i<240;i++) game.Tick();
            var guests=game.StageCheck(1,Role.Line,house.Door);
            guests.DirectFire(game.Ticks,hold:true);
            var group=game.Groups[guests.Id];
            Require(game.Garrison(group,house),"occupied building order refused");
            for (int i=0;i<300 && !group.Entry.Active;i++) game.Tick();
            Require(group.Entry.Active && group.Held==0 && group.Target==house.Id,"no radio challenge from player order");
            game.Stop(group);
            for (int i=0;i<180;i++) game.Tick();
            Require(group.Holding && !group.Entry.Active && !house.Contested && house.Side==-1 &&
                Array.TrueForAll(guests.People,p=>p.Building==null),"Hold left an active door challenge");
            Require(game.Garrison(group,house),"could not reissue entry after Hold");
            for (int i=0;i<300 && !group.Entry.Active;i++) game.Tick();
            if (!group.Entry.Active)
                Require(false,$"reissued entry at {house.Door}: side {house.Side}, inside {house.Inside}, "+
                    $"contested {house.Contested}, integrity {house.Integrity}, order {group.Issued}/{guests.LastOrder}, "+
                    $"hold {group.Holding}, target {group.Target}, guests "+
                    string.Join(", ",guests.People.Select(p=>$"{p.Duty} {p.Health} at {p.Position}, post {p.Post}")));
            house.Integrity=0;
            for (int i=0;i<120;i++) game.Tick();
            Require(!house.Contested && house.Inside==0 && !group.Entry.Active && group.Target<0 &&
                Array.TrueForAll(home.People,p=>!p.Meeting && p.Building==null),"collapsed door kept its contest");
        }

        static void TerraceWatch()
        {
            var flat=Vale.Load();
            Array.Clear(flat.levels,0,flat.levels.Length);
            flat.props=new[]{ new Vale.Prop { model="Farm",x=312,z=313,size=1,radius=3.6f } };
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
                else if (p.Inside && !p.AtPost)
                    Require(!new Look(visitor,tick,true).Sees(map,p),"spotted a walker at an unoccupied window");
            }
            while (++tick<350 && !p.AtPost)
            {
                var lift=p.Lift;
                var start=p.Position;
                p.Step(map,tick);
                if (p.Inside) Require((p.Position-start).sqrMagnitude+Mathf.Pow(p.Lift-lift,2)<=
                    Mathf.Pow(p.Team.Stats.Speed*.62f*Skirmish.Step+.0001f,2),"stair movement exceeded one stride");
                Require(Mathf.Abs(p.Lift-lift)<.2f,"jump between floors");
                Entrance();
                climbed|=p.Lift>Structure.Upstairs && p.Lift<Structure.RoofLevel;
                if (p.Lift>Structure.Upstairs && p.Lift<Structure.RoofLevel)
                    Require(FieldHud.Status(new PersonReport(p,tick))=="Stairs","reported the roof before reaching it");
            }
            Require(crossed && door.Open==0 && climbed && p.AtPost && !p.CrossingDoor && p.Lift==Structure.RoofLevel,
                "lookout failed to use door and both flights");
            for (int i=0;i<16;i++) p.Step(map,++tick);
            var look=new Look(p,tick);
            Require(look.Sees(map,far,1.6f) && !look.Sees(map,house.Center-outward*30,1.6f),
                "lookout missed the clear approach or saw behind the building");
            map.BlockSite(Vector2.Lerp(p.Aperture,far,.5f),2,12);
            Require(!look.Sees(map,far,1.6f),"elevated watch ignored a new obstruction");
            p.Strain=.4f;
            bool up=false, down=false;
            for (int i=0;i<80;i++) { p.Cover(++tick); up|=p.Exposed; down|=p.Ducked; }
            Require(up && down,"pressure stopped all glances or left a lookout exposed");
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
            while (p.Inside && ++tick<1000)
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
            var step=face+outward*.05f;
            bool SightBothWays(Vector2 a,Vector2 b,bool clear) =>
                map.ClearSight(a,1.6f,b,1.6f)==clear && map.ClearSight(b,1.6f,a,1.6f)==clear;
            Require(SightBothWays(house.Door,step,true) && SightBothWays(house.Door,face-outward*.05f,false) &&
                SightBothWays(behind,step,false),"incorrect sight across the door threshold");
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
                p.Step(map,++tick);
                tick+=10;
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
            var scout=squad.Leader;
            int changed=0;
            float left=0,right=0;
            for (;tick<1300;tick++)
            {
                if (tick==250)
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
                if (tick>250) Require(walking<=1,"several sentries patrolling together");
                if (tick==280)
                {
                    Require(walking==0,"left a window during a fresh sighting");
                    Require(Mathf.Abs(Vector2.SignedAngle(house.Facing(scout.Post),scout.Facing)-45)<1,
                        "observer ignored a recent sighting");
                }
                if (scout.AtPost)
                {
                    float angle=Vector2.SignedAngle(house.Facing(scout.Post),scout.Facing);
                    left=Mathf.Min(left,angle);
                    right=Mathf.Max(right,angle);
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
            Advance(game,15);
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
            foreach (var model in new[]{"Aspen0","Tuft","Brush","SplitRail"})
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
            Advance(game,3);
            Require(game.Commission(Works.Trench,a,b)==null,"reissue clearing order");
            for (int i=0;i<1200 && map.Cleared.Count==0;i++) game.Tick();
            Require(map.Cleared.FindAll(e=>e.prop.Point==at).Count==4 && !map.Rail(at) && Visible() &&
                map.Routes.Free(at,Travel.Foot),"clearing failed to update scenery, visibility or foot access");
            var survey=game.Resident.PlanningMap;
            Require(survey.Rail(at) && !survey.ClearView(a,1.5f,b,1.5f) &&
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
        }

        static string TrenchOrders(Vale vale)
        {
            TrenchApproach(vale);
            var game=new Skirmish(vale);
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
            void Advance(int ticks) { for (int i=0;i<ticks;i++) game.Tick(); }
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
            Advance(600);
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
            Advance(600);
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
            Advance(160);
            game.SetPosture(first,Stance.Prone);
            Advance(40);
            Require(!game.FriendlyMotion(first,0,1).Exposed,"prone lookout");
            game.SetPosture(first,null);
            a.Leader.Position+=Vector2.up*2;
            Advance(240);
            Check(a);
            game.Move(first,center+Vector2.up*9);
            game.Stop(second);
            Advance(360);
            Require(first.TrenchPosts==null && second.TrenchPosts==null && !a.Leader.TrenchDuty &&
                !b.Leader.TrenchDuty && (a.Position-center).sqrMagnitude>36,"new orders failed to release the trench");
            // Check an 8 m diagonal stroke from end to end.
            game=new Skirmish(vale);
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
            Require(game.OccupyTrench(selected,places,true) && selected[1].Issued==prior,"mixed occupation moved a vehicle");
            Advance(1000);
            Check(crew);
            Require(unit.Activity=="Holding trench","squad lost its station");
            var posts=unit.TrenchPosts;
            int orderedAt=unit.OrderedAt;
            string task=unit.Task, place=unit.Place;
            var span=Vector2.right*8;
            var site=ClearSite(game,Works.Sandbags,vale.home+Vector2.up*30,span);
            Require(game.Commission(Works.Sandbags,site,site+span)==null,"wall beside occupied trench");
            game.Cancel(game.WorksInProgress[0]);
            Advance(120);
            Require(!unit.Pending && unit.TrenchPosts==posts && unit.Activity=="Holding trench" &&
                unit.OrderedAt==orderedAt && unit.Task==task && unit.Place==place,
                "cancelling a wall interrupted trench duty");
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
            Require(game.Move(first,center-Vector2.up*8),"could not leave the trench");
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

        // Read back the same cuts as Landscape, including connections dug by a finished post.
        static string TrenchMeshes()
        {
            var game=new Skirmish(Vale.Load());
            var map=game.Map;

            (Vector3[] points,Vector3[] normals,int[] triangles,Color32[] colors,Vector2[] uv)[] Draw(int first,System.Action later=null)
            {
                Require(first<map.Cuts.Count,"no trench cuts to draw");
                var root=new GameObject("Trench mesh check");
                try
                {
                    var works=new Trenchworks(map,root.transform);
                    void Flush()
                    {
                        while (first<map.Cuts.Count)
                        {
                            var cut=map.Cuts[first++];
                            works.Add(cut.a,cut.b,cut.front);
                        }
                        works.Update();
                    }
                    Flush();
                    if (later!=null) { later(); Flush(); }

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
            var run=Draw(0);

            // Only indexed timber ends facing along the run, within half a metre
            // of this joint. Opposing normals distinguish the two adjoining cuts.
            IEnumerable<(Vector3 point,float along,float across,bool forward)> Ends(Vector2 at,Vector2 axis)
            {
                foreach (var mesh in run)
                foreach (var i in mesh.triangles)
                {
                    var p=mesh.points[i];
                    var d=p.Ground()-at;
                    float along=Vector2.Dot(d,axis), facing=Vector2.Dot(mesh.normals[i].Ground(),axis);
                    if (mesh.uv[i].y==0 && Mathf.Abs(along)<.5f && Mathf.Abs(facing)>.9f)
                        yield return (p,along,Vector2.Dot(d,-Vector2.Perpendicular(axis)),facing>0);
                }
            }

            // A centimetre allows a rough joint but is less than a slat's thickness.
            const float fit=.01f;
            float rise=map.Natural(slope+Vector2.right*.5f)-map.Natural(slope-Vector2.right*.5f);
            Require(rise>.1f,"trench fixture lost its survey slope");
            foreach (int side in new[]{-1,1})
            {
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
                int first=map.Cuts.Count;
                initial();
                var live=Draw(first,later);
                var fresh=Draw(first);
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
            Require(line.Path.Count==path.Count && line.Paid==0 && line.Total>0 && line.Start==start.Point && line.End==end.Point,"different work order");
            for (int i=0;i<path.Count;i++) Require(path[i]==line.Path[i],"preview changed on commit");
            Require(game.PlanLine(f,Works.Trench,raw,out _,out _,out _,shape:TrenchShape.Zigzag)=="Already connected","accepted a duplicate planned route");
            var branch=path[1];
            game.PlanLine(f,Works.Trench,new List<Vector2>{branch,branch+east*10},out _,out var fork,out _);
            Require(fork.Planned && fork.Point==branch,"branch missed planned run");
            for (int t=0;t<3600 && f.Works.Count>0;t++) game.Tick();
            int hubs=map.TrenchHubs.FindAll(h=>h.Side==f.Side).Count;
            Require(f.Works.Count==0 && hubs==3 && line.Dug==metres,
                $"queued layout at {a} / {b}: {f.Works.Count} unfinished, {hubs} friendly hubs, {line.Dug}/{metres} dug");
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
            var home=game.Map.TrenchHubs[0];
            var route=new List<Vector2>();
            const Works type=Works.Outpost;
            Vector2 spot=default;
            float yaw=0;
            // Ordinary first outpost, using only starting supplies. No manual
            // trench, hand-picked crew, or extra stock to make the order fit.
            for (int i=0;i<72;i++)
            {
                var p=home.Center+Footprint.ToWorld(Vector2.up*22,Vector2.zero,i*5);
                if (game.CheckWork(type,p,p,null,i*5)!=null) continue;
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
            f.Supplies+=200;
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
            Require(game.PlaceConnected(type,spot,yaw,null,false,route,out var linked)==null && linked &&
                f.Works.Count==2 && f.Supplies==stock-total,"one-click quote and charge differ");
            var building=f.Works[0];
            var link=f.Works[1];
            Require(building.Access==link && link.Start==source.Point && link.End==target.Point &&
                building.CancellationRefund==total,"missing link or wrong combined refund");
            game.Cancel(building);
            Require(f.Works.Count==0 && f.Supplies==stock,"cancel site left an orphan spur");
            game.PlaceConnected(type,spot,yaw,null,false,route,out linked);
            Require(linked,"partial refund fixture");
            var partial=f.Works[1];
            partial.Done=partial.Total*.5f;
            f.Works[0].Done=f.Works[0].Total*.5f;
            Require(partial.Paid==0 && partial.CancellationRefund==0,"partial trench created a refund");
            game.Cancel(f.Works[0]);
            Require(f.Works.Count==0 && f.Supplies==stock-total+total/2,"partial site refund included the free trench");
            f.Supplies=stock;
            game.PlaceConnected(type,spot,yaw,null,false,route,out linked);
            Require(linked,"could not replace cancelled site");
            game.Cancel(f.Works[1]);
            Require(f.Works.Count==1 && f.Works[0].CancellationRefund==Skirmish.Price(type) &&
                f.Supplies==stock-Skirmish.Price(type),"cancel spur affected building");
            game.Cancel(f.Works[0]);
            f.Supplies=total-1;
            Require(game.PlaceConnected(type,spot,yaw,null,false,route,out linked)!=null && !linked &&
                f.Works.Count==0 && f.Supplies==total-1,"stale quote overspent or created an orphan trench");
            Require(game.PreviewAccess(type,spot,yaw,route,out _,out _)==0 && route.Count==0,"unaffordable preview");
            f.Supplies=total;
            game.PreviewAccess(type,spot,yaw,route,out _,out _);
            Require(game.PlaceConnected(type,spot,yaw,null,false,route,out linked)==null && linked &&
                f.Supplies==0,"exact building funds did not cover access");
            for (int i=0;i<2400 && f.Works.Count>0;i++) game.Tick();
            Require(f.Works.Count==0 && f.Sites.Exists(s=>s.Type==type) && game.Map.CutWeight(source.Point)>1.5f &&
                game.Map.CutWeight(target.Point)>1.5f,"one-click placement did not finish both jobs");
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
            var game=new Skirmish(vale);
            Vector2 start=vale.home+new Vector2(9,-2),end=start+Vector2.right*7;
            var site=vale.home+new Vector2(-12,-38);
            Require(game.Commission(Works.ForwardBase,site,site)!=null,"base without staff");
            Require(game.Commission(Works.Trench,start,start)!=null,"zero length");
            Require(game.Commission(Works.Trench,start,end)==null,"dig request");
            Require(game.Groups.All(g=>g.Role==Role.Mole || !g.Pending),"digging issued squad orders");
            game.Cancel(game.WorksInProgress[0]);
            Advance(game,3);
            Require(game.Supplies==100 && game.Map.Cuts.Count==0 && game.WorksInProgress.Count==0,"cancel and refund");
            var crossing=(start+end)*.5f;
            bool CanDriveAcross() => game.Map.Routes.OpenSegment(crossing-Vector2.up*3,crossing+Vector2.up*8,Travel.Wheel);
            Require(CanDriveAcross(),"trench crossing fixture obstructed before excavation");
            Require(game.Commission(Works.Trench,start,end)==null,"new cut");
            Require(game.Commission(Works.Trench,start+Vector2.up*5,end+Vector2.up*5)==null,"parallel cut");
            for (int t=0;t<20*40 && game.WorksInProgress.Count>0;t++) game.Tick();
            Require(game.WorksInProgress.Count==0 && game.Map.Cuts.Count>=14,"parallel cuts unfinished "+WorkTrace(game,game.Company));
            var mid=(game.Map.Cuts[3].a+game.Map.Cuts[3].b)*.5f;
            Require(game.Map.Sheltered(mid) && game.Map.Routes.Free(mid,Travel.Wheel) && game.Map.Routes.Free(mid,Travel.Foot),"trench traversal");
            Require(CanDriveAcross(),"vehicles must cross both unfilled trenches without a detour");
            Require(game.CheckWork(Works.ForwardBase,mid,mid)!=null,"reject an excavated site");
            // Excavation can finish before the first truck: wait for the FOB's price.
            for (int t=0;t<20*60 && game.BuildError(Works.ForwardBase)!=null;t++) game.Tick();
            Require(game.BuildError(Works.ForwardBase)==null,"FOB stock: "+game.BuildError(Works.ForwardBase));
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
            int slots=game.Slots;
            string error=game.Commission(Works.ForwardBase,site,site);
            Require(error==null,"FOB placement: "+error);
            Require(game.Personnel==staff-Blueprint.Of(Works.ForwardBase).Staff && game.Supplies==stock-Skirmish.Price(Works.ForwardBase),"FOB cost");
            for (int t=0;t<20*80 && game.Bases<2;t++) game.Tick();
            string jobs=WorkTrace(game,game.Company);
            Require(game.Bases==2 && game.NetworkTier==1 && game.Slots==slots+game.Company.SiteSlots(Works.ForwardBase),
                $"base progression: {game.Bases} bases, tier {game.NetworkTier}, {game.Slots} slots, crew '{game.Groups[0].Task}' {game.Groups[0].Activity}, jobs {jobs}");
            foreach(var g in game.Groups) Require(g.Radio==1,"company service");
            Require(game.Commission(Works.Clinic,site,site)!=null,"duplicate site");
            var truck=game.Sites[game.Sites.Count-1].Run;
            // Check the reversing tail as well as the approach.
            for (int t=0;t<25*20;++t)
            {
                game.Tick();
                foreach (var worker in Crew(game,game.Groups[0]).People)
                {
                    var delta=worker.Position-truck.Position;
                    Require(!truck.Driver.Contains(Vector2.Dot(delta,truck.Facing),
                        Vector2.Dot(delta,Vector2.Perpendicular(truck.Facing))),"delivery overlapped a rifleman");
                }
            }
            // Cargo is credited at the end of unloading, after the approach is complete.
            if (truck.Deliveries==0 && truck.State==Freight.Unloading)
                Advance(game,Mathf.CeilToInt(truck.HandlingLeft+Skirmish.Step));
            Require(truck.Deliveries>0 && truck.Linked,$"base shipment at {site}: {truck.State} at {truck.Position}, speed {truck.Speed:F2}, road {string.Join(" / ",truck.Road)}");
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
            Advance(game,3);
            Require(cuts>0 && game.Map.Cuts.Count==cuts && game.Map.Sheltered(a+Vector2.right) &&
                !game.Map.Sheltered(path[2]),"cancelling a trench changed the completed cut or dug past it");
        }

        static string Labour(Vale vale)
        {
            var game=new Skirmish(vale);
            game.Company.Supplies+=2500;
            game.Company.Personnel+=80;
            Require(game.Deploy(Role.Line,out var squad)==null,"squad");
            Advance(game,6);
            int Ours() { int n=0; foreach (var line in game.Map.Defences) if (line.side>0) ++n; return n; }
            var a=ClearSite(game,Siltline.Works.Sandbags,squad.Position+new Vector2(3,6),new Vector2(8,0));
            var b=a+new Vector2(8,0);
            var stock=game.Company.Supplies;
            int plansBefore=game.Company.Works.Count;
            var linePath=new List<Vector2>{a,b};
            var noBuilders=new List<Group>();
            var wall=Siltline.Works.Sandbags;
            game.Company.Supplies=Skirmish.Price(wall,Vector2.Distance(a,b))-1;
            var shortfall=game.Commission(game.Company,wall,a,linePath,0,noBuilders,false);
            Require(!shortfall.Success && shortfall.Missing==MissingResource.Supplies && shortfall.Error==game.CheckPath(wall,linePath) &&
                game.Company.Works.Count==plansBefore,"a full-length plan short of supplies was treated as bad ground");
            game.Company.Supplies=stock;
            var invalid=game.Commission(game.Company,wall,a,new List<Vector2>{a},0,noBuilders,false);
            Require(!invalid.Success && !invalid.Shortage && game.Company.Works.Count==plansBefore &&
                game.Company.Supplies==stock,"a missing endpoint was treated as a shortage or charged");
            Require(game.Commission(wall,a,linePath,0,null,false)==null,"sandbag order");
            for (int t=0;t<20*70 && Ours()==0;t++) game.Tick();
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
            Structure Built(Vector2 at,string model)
            {
                foreach (var s in game.Structures) if (s.Model==model && (s.Center-at).sqrMagnitude<1) return s;
                return null;
            }
            for (int t=0;t<20*200 && game.Company.Works.Count>0;t++) game.Tick();
            Require(Built(nest,"MGNest")!=null && Built(bunker,"Bunker")!=null,"queued jobs incomplete");

            var clinic=ClearSite(game,Works.Clinic,vale.home+new Vector2(-14,-20));
            Require(game.Commission(Works.Clinic,clinic,clinic)==null,"clinic order");
            for (int t=0;t<20*60 && game.Company.Works.Count>0;t++) game.Tick();
            Require(game.Sites.Exists(site=>site.Type==Works.Clinic),"clinic never opened");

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
            Advance(game,25);
            Require(game.Commission(Siltline.Works.Bunkhouse,yard,null,0,null,false)==null,"bunkhouse site on the squad");
            var project=game.WorksInProgress.Find(w => w.Type==Siltline.Works.Bunkhouse);
            for (int t=0;t<20*120 && project?.Done==0;t++) game.Tick();
            Require(project!=null && project.Progress>0,"bunkhouse failed to start");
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
            for (int t=0;t<20*60 && game.WorksInProgress.Contains(project);t++) game.Tick();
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
            int reached=-1;
            for (int t=0;t<ticks && game.Winner==0;t++)
            {
                game.Tick();
                if (t%20!=0) continue;
                units=Mathf.Max(units,game.ResidentDesk.Units.Count);
                foreach (var g in game.ResidentDesk.Units)
                    if (g.Role==Role.Line && g.Ready && (g.Position-alder).magnitude<nearest)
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

            var raid=new Skirmish(vale);
            foreach (var g in raid.Groups) raid.Move(g,raid.Company.Yard+new Vector2(0,40));
            Advance(raid,25);
            raid.StageCheck(-1,Role.Line,raid.Company.Yard+new Vector2(9,0));
            for (int t=0;t<20*40 && raid.Winner==0;t++) raid.Tick();
            Require(raid.Company.Sites[0].Lost && raid.Winner==-1,"an undefended FOB held out");
            return $"resident force fielded {units} units and came within {nearest:F0} m at {reached*Skirmish.Step:F0} s; undefended FOB taken";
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
                if (game.Count+game.Company.Reserved>=game.Slots && !Planned(Works.Bunkhouse))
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
                        case 3: var towns=Town.District(game.Map.Layout); Order(g,towns[Pick(towns.Length)].point); break;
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
                var wrecks=new Dictionary<Person,Vector2>();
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
                            if (!wrecks.TryGetValue(p,out var location)) wrecks.Add(p,p.Position);
                            else if (location!=p.Position || p.Velocity!=Vector2.zero)
                                Require(false,$"{p.ReportName} drove after destruction at {game.Seconds:F0} s");
                        }
                        if (!p.Inside && !p.Team.Safe && !p.Team.Isolated &&
                            !p.WreckExpired(game.Ticks) && !game.Map.Routes.Free(p.Position,travel)) ++blocked[i];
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
                    peakRadio=Mathf.Max(peakRadio,game.Backlog);
                    peakGrenades=Mathf.Max(peakGrenades,game.Grenades.Count);
                    Require(game.Headquarters.Contacts.Count<=people.Count && game.ResidentDesk.Contacts.Count<=people.Count,"contacts outgrew the battlefield");
                    peakLog=Math.Max(peakLog,Math.Max(game.Headquarters.Log.Count,game.ResidentDesk.Log.Count));
                    foreach (var f in new[]{ game.Company,game.Rival })
                    {
                        Require(f.Supplies>=0 && f.Personnel>=0,$"side {f.Side} overspent: {f.Supplies} supplies, {f.Personnel} personnel");
                        int reservations=0;
                        foreach (var item in f.Queue)
                        {
                            reservations+=item.Slots;
                            Require(item.BlockedSince<0 || item.Waiting || item.UnderAttack ||
                                game.Ticks-item.BlockedSince<=(Production.RefundSeconds+1)*Production.TicksPerSecond,"blocked order never refunded");
                        }
                        Require(reservations==f.Reserved,"production capacity leaked");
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
            var game=new Skirmish(vale);
            Advance(game,20);
            var site=ClearSite(game,Works.Bunkhouse,vale.home+new Vector2(-4,26));
            Require(game.Commission(Works.Bunkhouse,site,site)==null,"bunkhouse order");
            var job=game.WorksInProgress[0];
            // Wait for the machine to reach the work face before killing the squad.
            for (int i=0;i<20*Production.TicksPerSecond && job.Progress==0;i++) game.Tick();
            Require(job.Progress>0 && job.LastWorkTick==game.Ticks,"bunkhouse never started / "+game.ExcavatorStatus(job));
            foreach (var p in Crew(game,game.Groups[0]).People) p.Health=Condition.Dead;
            for (int t=0;t<20*60 && game.WorksInProgress.Contains(job);t++) game.Tick();
            Require(game.Sites.Exists(s=>s.Type==Works.Bunkhouse),"losing a squad stopped work at base");
            Require(game.Count==game.OpeningCount-1,$"lost squad still counted ({game.Count} units)");
            return "base construction survived squad loss";
        }

        static string CancelConstruction(Vale vale)
        {
            var game=new Skirmish(vale);
            Advance(game,20);
            var site=ClearSite(game,Works.Clinic,vale.home+new Vector2(10,22));
            float supplies=game.Supplies;
            int people=game.Personnel;
            Require(game.Commission(Works.Clinic,site,site)==null,"clinic order");
            game.Cancel(game.WorksInProgress[0]);
            Require(game.Supplies==supplies && game.Personnel==people,"immediate cancel refund");
            Require(game.Commission(Works.Clinic,site,site)==null,"cancelled site unavailable");
            var job=game.WorksInProgress[0];
            for (int t=0;t<30*Production.TicksPerSecond && job.Done==0;t++) game.Tick();
            float before=game.Supplies;
            int refund=job.CancellationRefund;
            Require(refund>0 && refund<job.Paid,"expected partial refund "+WorkTrace(game,game.Company));
            game.Cancel(job);
            game.Cancel(job);
            Require(game.Supplies==before+refund && game.Personnel==people && game.WorksInProgress.Count==0,
                "partial cancellation refunded the wrong amount");
            return "immediate and partial cancellation";
        }

        // A forward base where units muster falls: recruits muster at a base still held.
        static string LostMuster(Vale vale)
        {
            var game=new Skirmish(vale);
            Advance(game,20);
            game.Company.Supplies+=600;
            game.Company.Personnel+=60;
            var spot=ClearSite(game,Works.ForwardBase,vale.home+new Vector2(60,10));
            game.Complete(new Assignment{ Type=Works.ForwardBase,Side=1,Start=spot,End=spot });
            game.SetBase(1);
            Require(game.Deploy(Role.Medic,out var first)==null && (first.Position-spot).magnitude<30,"muster at the new base");
            foreach (var g in game.Groups) game.Move(g,vale.home+new Vector2(-6,0));
            Advance(game,30);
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
            var game=new Skirmish(vale);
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
            var game=new Skirmish(vale);
            var crew=game.Groups[0];
            Require(game.Move(crew,new Vector2(-40,vale.home.y)),"an order off the map edge was refused");
            // The yard can be farther from the edge than a minute on foot.
            // Allow the straight walk plus time for the route around scenery.
            int walk=Mathf.CeilToInt(crew.Position.x/crew.Stats.Speed);
            Advance(game,10);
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
            var game=new Skirmish(vale);
            game.Company.Supplies+=600;
            game.Company.Personnel+=60;
            Advance(game,20);
            var pen=OpenGround(game,vale.home+new Vector2(30,-30),9);
            Ring(game,Works.Wire,pen,7);
            Require(game.Deploy(Role.Line,out var squad)==null,"squad");
            Require(game.Deploy(game.Company.LightTransport,out var carrier)==null,"light transport");
            var walls=OpenGround(game,vale.home+new Vector2(26,40),12);
            Ring(game,Works.TankTraps,walls,10);
            Advance(game,3);
            int searches=game.Map.Routes.Searches;
            Require(game.Move(squad,pen),"order into the wire");
            Require(game.Move(carrier,walls),"order into the tank traps");
            Advance(game,90);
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
            var game=new Skirmish(vale);
            game.Company.Supplies+=500;
            game.Company.Personnel+=20;
            var spot=ClearSite(game,Works.ForwardBase,vale.home+new Vector2(40,30));
            game.Complete(new Assignment{ Type=Works.ForwardBase,Side=1,Start=spot,End=spot });
            var run=game.Sites[1].Run;
            for (int t=0;t<20*60 && run.State!=Freight.Outbound;t++) game.Tick();
            Require(run.State==Freight.Outbound,"truck never left");
            Ring(game,Works.TankTraps,spot,15);
            int searches=game.Map.Routes.Searches, deliveries=run.Deliveries;
            Advance(game,60);
            Require(run.State==Freight.Blocked && run.Deliveries==deliveries,"truck drove through tank traps: "+run.State);
            Require(game.Map.Routes.Searches-searches<40,"the blocked truck kept replanning");
            bool told=false;
            foreach (var d in game.Headquarters.Log) told|=d.Text.Contains("road interrupted");
            Require(told,"road cut not reported");
            Require(!float.IsNaN(run.Position.x) && game.Map.Routes.Free(run.Position,Travel.Wheel) || run.State==Freight.Blocked,"truck lost");
            return "blocked truck waits";
        }

        // Thirty units sent to one point spread out instead of standing on each other.
        static string CrowdedPoint(Vale vale)
        {
            var game=new Skirmish(vale);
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
            Advance(game,100);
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
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            var game=new Skirmish(layout);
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
            var game=new Skirmish(vale);
            Advance(game,60);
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
            Advance(game,8);
            Require(occupants.Exists(p=>p.Inside && p.Lift>1),"no upstairs occupants");
            Require(occupants.FindAll(p=>!p.Inside && game.Map.Routes.Free(p.Position,Travel.Foot)).Count==occupants.Count-house.Capacity,
                "overflow did not stay on walkable ground outside");
            int injuries=0;
            foreach (var p in occupants) injuries+=p.Injuries;
            int capacity=house.Capacity;
            house.PendingDamage=1;
            Advance(game,4);
            Require(house.Capacity<capacity && house.Capacity>0 && !house.Collapsed,"missing intermediate structural damage");
            Advance(game,10);
            Require(house.Collapsed,"damage progression stopped");
            var report=game.Headquarters.Log.Find(d=>d.Urgent && d.Position==house.Center);
            Require(report.Text!=null && report.Text.Contains("collapsed"),"old capacity report survived the collapse");
            foreach (var p in occupants) injuries-=p.Injuries;
            Require(injuries==0,"empty surroundings: collapse inflicted uniform injury");
            Advance(game,3);
            int searches=game.Map.Routes.Searches;
            Advance(game,30);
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
        static string TankGun(Vale vale)
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat);
            var at=new Vector2(60.5f,120.5f);
            var tank=game.StageCheck(1,Role.Tank,at);
            // The target stands off the tank's side: the turret has to swing.
            var target=game.StageCheck(-1,Role.Line,at+new Vector2(0,40));
            // Keep targets available for successive reloads even when the first HE round hits.
            foreach (var member in target.People)
                member.Position=member.Previous=member.Goal=target.Destination+Vector2.up*(member.Slot*12);
            foreach (var p in tank.People) p.Facing=Vector2.right;
            int start=game.Ticks, first=-1, last=-1, rounds=0, shortest=int.MaxValue;
            for (int i=0;i<20*60;i++)
            {
                game.Tick();
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side<0) continue;
                    Require(shot.Weapon==Weapon.Cannon,"a tank fired "+shot.Weapon);
                    Require(shot.Vehicle==tank.Id,"visible round not linked to the firing vehicle");
                    if (first<0) first=shot.Tick;
                    if (last>=0) shortest=Mathf.Min(shortest,shot.Tick-last);
                    last=shot.Tick;
                    ++rounds;
                }
            }
            Require(rounds>=3,$"the tank fired {rounds} rounds in a minute");
            Require(shortest>=120,$"two tank rounds only {shortest} ticks apart");
            Require(first-start>=40,$"the tank fired {first-start} ticks after the target appeared, before its turret could swing 90 degrees");
            return $"{rounds} rounds in a minute, first after {(first-start)*Skirmish.Step:F1} s, at least {shortest*Skirmish.Step:F1} s apart";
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
            var target=origin+Vector2.right*320;
            if (smoke) game.StageCheck(1,Role.Line,target);
            for (int i=0;i<4;i++) game.Tick();
            Require(game.MissionError(group,group.Position+Vector2.right*(stats.MinRange-1))!=null &&
                game.MissionError(group,group.Position+Vector2.right*(stats.MaxRange+1))!=null,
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
                            Require(game.Ticks-last==(smoke ? 24 : 48),"Badger smoke and HE firing intervals");
                        else if (role==Role.Mortar)
                            Require(game.Ticks-last>=Skirmish.EffectInterval,"Foot crew used the mounted smoke drill");
                        if (role==Role.Branik)
                        {
                            float lane=fired switch { 0=>-12,1=>4,2=>-4,_=>12 };
                            Require(Mathf.Abs(shot.Landing.Ground().y-target.y-lane)<8,
                                "Rocket pair left the marked road crossing");
                        }
                        if (role==Role.Katyusha)
                        {
                            var hit=shot.Landing.Ground()-target;
                            bool near=fired<expected/2;
                            Require(shot.Charge==BlastCharge.Rocket && (near ? hit.x<0 : hit.x>0) &&
                                (fired==0 || game.Ticks-last==12) &&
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
                Require(game.Map.Smoke.Count==expected && !game.Map.ClearSmoke(
                    (target-Vector2.right*12).World(1),(target+Vector2.right*12).World(1)),
                    role+" failed to cut sight through the crossing");
            if (!Profile.Battery(role)) return;
            Require(Skirmish.BatterySpread(1,stats.MinRange)<1 && Skirmish.BatterySpread(1,stats.MaxRange)>1,
                role+" did not spread beyond the calibration distance");
            Require(!Town.CanHold(gun) && !game.CanDirectFire(group) && gun.Ammo==initial-fired &&
                crew.NextMortar>game.Ticks && crew.Mission==null,role+" bypassed its firing cycle");
            // After receiving the order, the light rack should be empty before the tracked mortar is ready.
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
                Require(fired==16 && last-first==9*Production.TicksPerSecond && cost==320 &&
                    crew.NextMortar==last+150*Production.TicksPerSecond,"Katyusha firing or supply cycle");
            Require(gun.ReloadVehicle(ref stock,cost)==cost-stats.RoundCost && gun.Ammo==initial-1 &&
                stock==stats.RoundCost-1,role+" paid for a partial round");
            ++stock;
            Require(gun.ReloadVehicle(ref stock,cost)==stats.RoundCost && stock==0 && gun.Ammo==initial,
                role+" failed to restore its last round");
            if (smoke) return;
            int ready=crew.NextMortar;
            Require(game.FireMission(group,target)==null,role+" could not queue next mission");
            for (int t=0;t<100;t++) game.Tick();
            Require(gun.Ammo==initial && crew.NextMortar==ready && crew.Mission!=null,role+" reset cooldown by retargeting");
            Require(game.Move(group,gun.Position+Vector2.right*30),role+" could not break off");
            for (int t=0;t<200 && crew.PackUntil<=game.Ticks;t++) game.Tick();
            Require(crew.Mission==null && crew.PackUntil>game.Ticks,role+" skipped packing");
            var position=gun.Position;
            while (game.Ticks+1<crew.PackUntil) game.Tick();
            Require(gun.Position==position,role+" drove with the mount deployed");
            for (int t=0;t<160;t++) game.Tick();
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
            Require(crew.VolleySpent==2 && !game.Shells[^1].Smoke && game.Ticks-first==48 &&
                crew.Mission?.Rounds==2,"Switching payload inherited rapid fire or reset the salvo");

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
            int capacity=crew.Stats.PersonalStores;
            var group=game.Groups[crew.Id];
            var target=at+Vector2.right*320;
            void Report(int key,Vector2 point) =>
                game.Headquarters.Receive(new Sighting(key,game.Ticks,"Scout",point,Vector2.down,Role.Line),game.Ticks);
            Report(9001,target);
            for (int i=0;i<60;i++) game.Tick();
            Require(crew.Mission==null && !crew.PendingAssignment.HasValue,"rockets wasted on one sighting");
            Report(9002,target+Vector2.right*2);
            if (role==Role.Katyusha)
            {
                for (int i=0;i<60;i++) game.Tick();
                Require(crew.Mission==null && !crew.PendingAssignment.HasValue,"heavy barrage wasted on two sightings");
                Report(9003,target+Vector2.up*2);
            }
            for (int i=0;i<600 && crew.VolleySpent==0;i++) game.Tick();
            Require(crew.Mission is { Ordered:false } && crew.VolleySpent==1,"no automatic rocket salvo on cluster");

            // Only the far end of the rack pattern puts this squad in danger.
            game.StageCheck(1,Role.Line,target+Vector2.up*(role==Role.Katyusha ? 73 : 55));
            for (int i=0;i<20;i++) game.Tick();
            Require(crew.Mission==null && crew.Leader.Ammo==capacity-1 && game.MissionDanger(group,target),
                "second automatic rocket endangered newly arrived infantry");
            int next=crew.NextMortar;
            Require(game.FireMission(group,target)==null,"warned manual rocket order refused");
            while (game.Ticks<next-1) game.Tick();
            Require(crew.Leader.Ammo==capacity-1 && crew.Mission is { Ordered:true },"order bypassed the firing interval");
            for (int i=0;i<200 && crew.Mission!=null;i++) game.Tick();
            Require(crew.Leader.Ammo==0 && crew.Mission==null && crew.NextMortar==crew.VolleyReset,
                "retargeting reset the firing sequence or skipped the rack cooldown");

            // Two small turns together exceed the original mounting arc.
            Vector2 Turn(float degrees) => at+new Vector2(Mathf.Cos(degrees*Mathf.Deg2Rad),Mathf.Sin(degrees*Mathf.Deg2Rad))*320;
            int load=capacity*crew.Stats.RoundCost, stock=load;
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
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true,
                alderFaction:Faction.Frontier,thornFaction:Faction.Frontier));
            var sides=new[]{game.Company,game.Rival};
            Advance(game,DeliverySchedule.First+3*DeliverySchedule.Period);
            foreach (var side in sides)
                Require(game.CheckRecruit(side,Role.Sokol,false,null,out _).Error==null &&
                    game.CheckRecruit(side,Role.Katyusha,false,null,out _).Missing==MissingResource.Supplies,
                    "Fourth delivery should afford the howitzer alone");
            Advance(game,DeliverySchedule.Period);
            foreach (var side in sides)
                Require(game.OrderUnit(side,Role.Katyusha)==null && side.Supplies==0 &&
                    side.Personnel==DeliverySchedule.Reserve-6,"Fifth delivery did not fund a full rocket crew at "+side.Yard);
            Advance(game,Skirmish.Duration(Role.Katyusha));
            foreach (var side in sides)
                Require(game.Sections(side.Side)[side.Count-1].Role==Role.Katyusha,"Rocket truck missing at "+side.Yard);
        }

        static string Mortars(Vale vale)
        {
            Require(!Skirmish.Ballistics(60,out _,out _,out _),"a 60 mm round fired inside its 70 m minimum");
            Require(Skirmish.Ballistics(100,out _,out float steep,out float near) && steep>78*Mathf.Deg2Rad && near>10 && near<15,
                $"100 m: {steep*Mathf.Rad2Deg:F0} degrees, {near:F1} s");
            Require(Skirmish.Ballistics(560,out _,out float elevation,out float far) && far>14 && far<21 && elevation>=45*Mathf.Deg2Rad,
                $"560 m: {elevation*Mathf.Rad2Deg:F0} degrees, {far:F1} s");
            Require(Skirmish.Ballistics(750,out _,out float angleAtLimit,out float flightAtLimit) &&
                flightAtLimit>15 && flightAtLimit<18 && angleAtLimit<85.2f*Mathf.Deg2Rad,
                $"750 m: {angleAtLimit*Mathf.Rad2Deg:F0} degrees, {flightAtLimit:F1} s");
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            RocketOpening(vale);
            MobileFire(flat,Faction.Union,Role.Badger,true);
            MobileFire(flat,Faction.Union,Role.Badger,false);
            MobileFire(flat,Faction.Frontier,Role.Sokol,false);
            MobileFire(flat,Faction.Frontier,Role.Katyusha,false);
            MobileFire(flat,Faction.FreeTowns,Role.Branik,false);
            MobileFire(flat,Faction.Union,Role.Mortar,true);
            SwitchBadgerRounds(flat);
            BreakSalvo(flat,Role.Branik);
            BreakSalvo(flat,Role.Katyusha);
            (int adjusting,int effect,float worst,float mean,int first,float impact,float volley,int close,float drift,float nearest) Mission(
                Vale layout,Vector2 from,Vector2 to,bool observed=false,Faction faction=Faction.Union,bool deployed=false)
            {
                var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:faction));
                Vector2 Open(Vector2 near)
                {
                    Require(game.Map.Routes.Nearest(near,Travel.Foot,out var open,12),"no open ground near "+near);
                    return open;
                }
                var at=Open(from);
                var target=Open(to);
                var crew=game.StageCheck(1,Role.Mortar,at);
                if (observed) game.StageCheck(1,Role.Line,Open(target+new Vector2(0,-85)));
                var team=game.Groups[crew.Id];
                int wait=deployed ? Skirmish.LayTicks+4 : 4;
                for (int i=0;i<wait;i++) game.Tick();
                Require(game.FireMission(team,at+new Vector2(0,45))!=null,"a mission inside the minimum range was accepted");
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
            var towns=Town.District(vale);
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
                string error=edges.FireMission(group,target+outward);
                Require((shift<0 ? error!=null : error=="Out of range") && !group.Pending,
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
            Limit(new Vector2(820.5f,540.5f),70,-20);
            Limit(new Vector2(80.5f,50.5f),750,40);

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
        static string HullsApart(Vale vale)
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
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
            for (int i=0;i<20*20;i++) game.Tick();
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
        static string RadioCaptions(Vale vale)
        {
            // Open, level ground, so the two squads see each other.
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat);
            Vector2 Open(Vector2 near)
            {
                Require(game.Map.Routes.Nearest(near,Travel.Foot,out var open,12),"no open ground near "+near);
                return open;
            }
            var start=Open(new Vector2(40.5f,120.5f));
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
            var goal=Open(start+new Vector2(0,24));
            int ordered=game.Ticks;
            Require(game.Move(group,goal),"move refused");
            for (int i=0;i<90 && Find("In position")<0;i++) Run(20);
            int answer=Find("Copy"), arrived=Find("In position");
            Require(answer>=0,"no answer to the move order: "+string.Join(" | ",lines.ConvertAll(l => l.text)));
            Require(arrived>=0 && lines[arrived].at>lines[answer].at,"no In position after the answer: "+string.Join(" | ",lines.ConvertAll(l => l.text)));
            int calm=lines.Count;
            // An enemy squad opens up from 45 m.
            var enemy=game.StageCheck(-1,Role.Line,Open(goal+new Vector2(45,0)));
            foreach (var p in enemy.People) p.Facing=Vector2.left;
            float strain=0;
            int incoming=0;
            for (int i=0;i<60;i++)
            {
                Run(20);
                foreach (var p in squad.People) strain=Mathf.Max(strain,p.Strain);
                foreach (var shot in game.Shots) if (shot.Side<0 && shot.Tick>game.Ticks-20) ++incoming;
            }
            var heard=lines.GetRange(0,lines.Count-calm);
            int fire=heard.FindAll(l => l.text=="Taking fire").Count, pinned=heard.FindAll(l => l.text=="Pinned down").Count;
            Require(fire+pinned>=1,$"never reported coming under fire (strain up to {strain:F2}, about {incoming} rounds at it): "+
                string.Join(" | ",heard.ConvertAll(l => l.text)));
            Require(fire<=1 && pinned<=1,"reported the same fight twice: "+string.Join(" | ",heard.ConvertAll(l => l.text)));
            var chatter=heard.FindAll(l => l.text is "Taking fire" or "Pinned down" or "In position");
            for (int i=1;i<chatter.Count;i++)
                Require(chatter[i-1].at-chatter[i].at>=160,$"two lines {chatter[i-1].at-chatter[i].at} ticks apart: {chatter[i].text}, {chatter[i-1].text}");
            return $"answer {lines[answer].at-ordered} ticks after the order, in position, then {fire} taking fire and {pinned} pinned down in a minute under fire";
        }

        static string CasualtyLatency(Vale vale)
        {
            var game=new Skirmish(vale);
            var group=game.Groups[0];
            var team=Crew(game,group);
            Advance(game,2);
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
            Advance(game,10);
            Require(group.People[slot].Condition==Condition.Fit && group.Wounded==0,"recovery never reached roster");
            return $"local +{local-start}, headquarters +{received-start} ticks; recovery delivered";
        }

        static void SupersededOrders(Vale vale)
        {
            foreach (var model in Profile.SharedOrders)
            {
                var role=model.Family;
                if (Profile.Retired(role)) continue;
                var game=new Skirmish(vale);
                var team=game.StageCheck(1,model,vale.home+Vector2.right*25);
                var unit=game.Groups[team.Id];
                Require(game.Map.Routes.Nearest(team.Position+Vector2.right*24,team.Stats.Travel,out var goal,12) &&
                    game.Move(unit,goal),"move setup "+role);
                game.Stop(unit);
                for (int i=0;i<180;i++)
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
                Advance(game,5);
                Require(!unit.Pending && !unit.Holding && !team.Holding && team.LastOrder==unit.Issued &&
                    (team.Leader.Walking || (team.Position-goal).sqrMagnitude<4),"move did not release "+model.Name);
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
            Advance(halt,10);
            Require(!moving.Pending && walkers.Garrison==null && moving.Target<0 &&
                Array.TrueForAll(walkers.People,p=>p.Building==null && !p.Walking),
                "halt on approach kept the old assignment");
            var removed=halt.Structures[1];
            Require(halt.Garrison(moving,removed),"replacement building order refused");
            removed.Integrity=0;
            Advance(halt,5);
            Require(moving.Holding && walkers.Holding && moving.Target<0 && walkers.Garrison==null &&
                moving.Reply==OrderReply.Refused && moving.Feedback.Contains("collapsed"),"lost building released Hold before the order could start");
            var sentries=halt.StageCheck(1,Role.Line,destination.Door);
            var held=halt.Groups[sentries.Id];
            Require(halt.Garrison(held,destination),"second building order refused");
            for (int i=0;i<500 && !sentries.Leader.AtPost;i++) halt.Tick();
            Require(sentries.Leader.AtPost,"never reached a working post");
            halt.Stop(held);
            Advance(halt,10);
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
                    Require(Vector2.Angle(priorFacing,leader.Facing)<(role==Role.Hauler?3.1f:9.1f),"instant turn "+role);
                    if (!group.Pending && Vector2.Dot(leader.Facing,heading)>.999f) break;
                }
                Require(Vector2.Dot(leader.Facing,heading)>.999f,"arrival facing "+role+" "+leader.Facing+" vs "+heading);
                Require(orders.Move(group,leader.Position),"normal order refused");
                Advance(orders,5);
                Require(section.ArrivalOrder==-1,"stale facing "+role);
            }
            var game=new Skirmish(vale);
            var team=game.StageCheck(1,Role.Line,vale.home+Vector2.right*25);
            var g=game.Groups[team.Id];
            Require(!game.SetPosture(game.Groups[2],Stance.Prone),"Vehicle accepted infantry posture");
            foreach (var stance in new[]{ Stance.Crouch, Stance.Stand, Stance.Prone })
            {
                Require(game.SetPosture(g,stance),"Posture rejected");
                Advance(game,1);
                Require(System.Array.Exists(team.People,p=>p.Stance==stance),"Posture did not hold: "+stance);
            }
            Require(game.Map.Routes.Nearest(team.Position+Vector2.right*12,Travel.Foot,out var goal,10) &&
                game.Move(g,goal),"Move refused");
            Advance(game,2);
            Require(team.Leader.Walking && game.Posture(g)==Stance.Prone,"Move cleared prone order");
            Require(game.SetPosture(g,null),"Could not release stance");
            Advance(game,1);
            Require(game.Posture(g)==null && team.Leader.Stance!=Stance.Prone,"Auto did not release stance");
            float before=game.Supplies;
            Require(game.Commission(Works.Trench,goal,goal)!=null && game.Supplies==before,
                "invalid trench charged supplies");
            var start=ClearSite(game,Works.Trench,vale.home+Vector2.up*25,Vector2.right*8);
            int issued=g.Issued;
            Require(game.Commission(Works.Trench,start,start+Vector2.right*8)==null,"dig refused");
            Advance(game,3);
            Require(g.Issued==issued,"digging replaced a squad order");
        }

        static void ShelterOrders(Vale vale)
        {
            var game=new Skirmish(vale);
            var house=game.Structures.Where(b=>b.Model=="Farm").OrderBy(b=>(b.Door-vale.home).sqrMagnitude).First();
            Require(game.Fortify(house)!=null && game.Supplies==100,"remote fortification accepted");
            var squad=game.StageCheck(1,Role.Line,house.Door);
            var group=game.Groups[squad.Id];
            Require(game.Garrison(group,house) && game.WorksInProgress.Count==0 && game.Supplies==100,"hold spent supplies");
            Advance(game,20);
            int inside=Mathf.Min(house.Capacity,squad.People.Length);
            Require(house.Inside==inside && house.Fortification==0,"squad did not take up posts");
            float stock=game.Supplies;
            int issued=group.Issued;
            Require(game.Fortify(house)==null && game.Fortify(house)!=null &&
                game.Supplies==stock-Structure.Price,"duplicate fortification charged twice");
            var job=game.WorksInProgress[0];
            Advance(game,2);
            Require(job.Done>0 && group.Issued==issued && house.Inside==inside,"fortification displaced the garrison");
            Advance(game,60);
            Require(group.Issued==issued && house.Inside==inside && house.Fortification==1 && game.WorksInProgress.Count==0,
                "direct fortification interrupted a hold");

            var fresh=new Skirmish(vale);
            var team=Crew(fresh,fresh.Groups[0]);
            fresh.Company.Personnel=5;
            var target=ClearSite(fresh,Works.Clinic,vale.home+Vector2.up*22);
            Require(fresh.Commission(Works.Clinic,target,target)==null,"cancel setup");
            var resting=team.People[1];
            resting.Health=Condition.Injured;
            resting.ReceiveAid(1);
            var pause=resting.Position;
            fresh.Cancel(fresh.WorksInProgress[0]);
            Require(resting.Duty==Duty.Resting,"cancellation interrupted recovery");
            Advance(fresh,3);
            Require(!resting.Walking && resting.Position==pause && resting.AvailableForAid(fresh.Ticks),
                "recovery resumed a cancelled assignment");

            var recovering=fresh.Groups[team.Id];
            var post=fresh.Structures[0];
            Require(fresh.Garrison(recovering,post),"post after cancellation refused");
            for (int t=0;t<120 && team.Garrison==null;t++) fresh.Tick();
            Require(team.Garrison==post && Array.Exists(team.People,p=>p.LastOrder!=team.LastOrder),
                "missed post delivery delay");
            post.Integrity=0;
            Advance(fresh,5);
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
                Require(house!=null && g.Adapt(house,type)!=null,"adapt without staff");
                Advance(g,DeliverySchedule.First);
                Require(g.Adapt(house,type)!=null,"remote conversion accepted");
                g.StageCheck(1,Role.Line,house.Door);
                var plan=Blueprint.Of(type);
                int slots=g.Slots;
                float cash=g.Supplies;
                int staff=g.Personnel;
                Require(g.Adapt(house,type)==null && g.Supplies==cash-plan.ConversionCost &&
                    g.Personnel==staff-plan.ConversionStaff,"conversion price");
                Require(g.Adapt(house,type)!=null && g.FortifyError(house)!=null,"simultaneous work on same shell");
                g.Cancel(g.WorksInProgress[0]);
                Advance(g,3);
                Require(g.Personnel==staff && g.Supplies==cash && house.Service==null,"conversion refund");
                if (type==Works.Clinic) house.Integrity=.2f;
                Require(g.Adapt(house,type)==null && house.Service==null,"conversion must take time");
                var job=g.WorksInProgress[0];
                for (int t=0;t<90*Production.TicksPerSecond && job.Done==0;t++) g.Tick();
                Require(job.Done>0,"no excavator reached "+house.Name+" "+WorkTrace(g,g.Company));
                for (int t=0;t<1200 && house.Service==null;t++) g.Tick();
                Require(house.Service!=null && house.Service.Type==type && house.Service.Host==house,$"failed to fit {type} in {house.Name} {WorkTrace(g,g.Company)}");
                Require(house.Integrity==1 && house.LastStage==0 && g.Map.Routes.Free(house.Door,Travel.Foot) &&
                    house.Capacity>0,"conversion left damage or a blocked entrance");
                Require(g.Slots==slots+g.Company.SiteSlots(type),$"incorrect slot capacity after {type} conversion");
                Require(g.Adapt(house,type)!=null,"duplicated service");
                if (type==Works.Depot)
                {
                    Advance(g,65);
                    Require(house.Service.Run.Deliveries>0 && house.Service.Ammo>0,"depot never received stock");
                }
                if (type==Works.Clinic)
                {
                    var patient=g.StageCheck(1,Role.Line,house.Door).Leader;
                    patient.Wound(false);
                    Advance(g,6);
                    Require(patient.Health==Condition.Fit,"medbay failed to heal a visitor");
                }
                house.Integrity=0;
                g.Tick();
                Require(house.Service.Lost && g.Slots==slots && g.Producer(type)==null,"destroyed service remained active");
                var built=g.Prebuild(type);
                Require(built!=null && built.Host==null && !built.Lost,"standalone "+type);
            }
        }

        static void Composition(Vale vale)
        {
            var g=new Skirmish(vale);
            var ai=new Commander(g.Rival,vale.relays,g.Structures,g.Map);
            g.Rival.Supplies=400;
            g.Rival.Personnel=30;
            var reports=g.ResidentDesk;
            bool Wants(Role r) => ai.Orders.Exists(o=>o.Kind==Directive.Recruit && o.Role==r);
            ai.Think(reports,100);
            Require(!Wants(Role.AntiArmor),"unreported counter");
            reports.Receive(new Sighting(701,110,"Test",vale.home,Vector2.left,Role.Warden),120);
            ai.Think(reports,125);
            Require(Wants(Role.AntiArmor),"ignored reported armor");
            Require(g.OrderUnit(g.Rival,Role.AntiArmor)==null,"counter order rejected");
            ai.Think(reports,900);
            Require(!Wants(Role.AntiArmor),"stale reports controlled production");
            reports.BaseReport(2,vale.home,false,1000);
            reports.BaseReport(2,vale.home,true,900);
            Require(!reports.KnownBases.ContainsKey(2),"late report resurrected a captured objective");
            Advance(g,40);
            Require(reports.Units.Exists(u=>u.Role==Role.AntiArmor),
                "accepted specialist orders never completed");
            var drag=new List<Vector2>{new Vector2(26,163),new Vector2(36,163)};
            var original=g.Route(Works.Trench,drag);
            var secret=new Assignment{ Type=Works.Trench, Side=-1, Path={new Vector2(24,164),new Vector2(37,164)} };
            g.Rival.Works.Add(secret);
            var result=g.Route(Works.Trench,drag);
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
                int load=s.Stats.PersonalStores;
                int total=s.Capacity;
                foreach (var p in s.People) total+=s.Stats.Member(p.Slot).PersonalStores;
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
                    for (int i=0;i<s.Stats.Member(p.Slot).PersonalStores;i++) Require(p.SpendRound(),"ran out before personal load");
                Require(!s.Leader.SpendRound(),"spent a round below zero");
                game.Distribute(game.Company);
                int remaining=s.Reserve;
                foreach (var p in s.People)
                {
                    Require(p.Ammo>0 && p.Ammo<=s.Stats.Member(p.Slot).PersonalStores,"refill missed a member");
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
                            shooter.Cycle(tick,range,(float)rng.NextDouble(),target);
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
            var g=new Skirmish(vale);
            g.Company.Supplies=1500;
            g.Company.Personnel=100;
            int count=g.Count;
            Require(g.Enqueue(Role.Line)==null && g.Enqueue(Role.Hauler)==null && g.Enqueue(Role.Medic)==null,"production orders");
            Require(g.Count==count && g.Company.Reserved==3,"instant units or missing reservations");
            var cancelled=g.Company.Queue[2];
            float cash=g.Supplies;
            int people=g.Personnel;
            g.CancelProduction(2);
            Require(g.Supplies==cash+cancelled.Cost && g.Personnel==people+cancelled.Staff && g.Company.Reserved==2,"queue refund");
            Require(g.Enqueue(Role.Hauler,true)==null,"convoy upgrade");
            var upgrade=g.Company.Queue[^1];
            var balance=(g.Supplies,g.Personnel,g.Company.Reserved);
            int quote=g.FleetPrice;
            Require(g.Enqueue(Role.Hauler,true)==null && g.Company.Queue[^1].Cost==quote &&
                g.Company.Queue[^1].Waiting && g.Supplies==balance.Supplies-quote,"second convoy upgrade");
            g.CancelProduction(g.Company.Queue.Count-1);
            Require(g.Company.Queue[^1]==upgrade && (g.Supplies,g.Personnel,g.Company.Reserved)==balance,
                "cancelling the second upgrade changed the first order or lost its refund");
            Advance(g,Skirmish.Duration(Role.Line)-1);
            Require(g.Count==count,"early completion");
            Advance(g,1);
            Require(g.Count==count+1 && g.Groups[count].Role==Role.Line && g.Company.Reserved==1,"rifle squad musters before truck");
            Require(g.Company.Queue.Count==2 && !g.Company.Queue[0].Waiting && upgrade.Waiting &&
                g.Company.Queue[0].Left==g.Company.Queue[0].DurationTicks,"two orders advanced together at one FOB");
            Advance(g,Skirmish.Duration(Role.Hauler));
            Require(g.Count==count+2 && g.Company.Queue.Count==1 && g.Company.Queue[0]==upgrade && !upgrade.Waiting,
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
            int fleet=g.Inbound.Fleet, interval=g.Inbound.UpgradedInterval;
            Advance(g,Production.ConvoySeconds-1);
            int deliveries=g.Inbound.Deliveries, due=g.Inbound.Remaining;
            Require(g.Inbound.Fleet==fleet,"fleet changed before dispatch");
            Advance(g,1);
            Require(g.Inbound.Fleet==fleet+1 && g.Inbound.Interval==interval && g.Inbound.Deliveries==deliveries &&
                g.Inbound.Remaining==due-1,"fleet replaced a delivery in progress");
            Advance(g,g.Inbound.Remaining+interval);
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
            var isolated=new Skirmish(vale);
            var side=isolated.Rival;
            side.Supplies=2000;
            side.Personnel=100;
            int price=Skirmish.TruckPrice(side);
            Require(isolated.OrderUnit(side,Role.Hauler,true)==null && side.Supplies==2000-price &&
                side.Personnel==100-Production.ConvoyStaff,
                "rival fleet cost mismatch");
            var runners=isolated.StageCheck(1,Role.Line,new Vector2(150,125));
            var straggler=runners.People[1];
            straggler.Position=new Vector2(80,70);
            straggler.Ammo=0;
            isolated.Distribute(isolated.Company);
            Require(straggler.Ammo==0,"separated soldier refilled remotely");
            var jam=new Skirmish(vale);
            int vacancies=jam.Slots-jam.Count;
            for (int i=0;i<vacancies;i++) jam.StageCheck(1,Role.Line,new Vector2(15,150+i*6));
            // Keep this bunkhouse outside the main crew's automatic retake radius.
            var capacity=new Site{ Type=Works.Bunkhouse,Side=1,Position=new Vector2(190,50),Name="Remote" };
            jam.Sites.Add(capacity);
            jam.Company.Supplies=1000;
            jam.Company.Personnel=100;
            Require(jam.Enqueue(Role.Medic)==null,"capacity fixture rejected");
            capacity.Lost=true;
            capacity.Capture=1;
            Advance(jam,Skirmish.Duration(Role.Medic));
            Require(jam.Company.Queue.Count==1 && jam.Company.Queue[0].BlockedSince>=0,"housing loss did not pause production");
            Advance(jam,Production.RefundSeconds);
            Require(jam.Company.Queue.Count==0 && jam.Company.Reserved==0 &&
                jam.Supplies==1000+DeliverySchedule.Stores && jam.Personnel==100+DeliverySchedule.FirstRecruits,$"blocked head: {jam.Company.Queue.Count} queued, {jam.Company.Reserved} reserved, {jam.Supplies} supplies, {jam.Personnel} people");
        }

        // No supplies on either side: nothing is bought or built on credit.
        static string Bankrupt(Vale vale)
        {
            var game=new Skirmish(vale);
            game.Company.Supplies=0;
            game.Rival.Supplies=0;
            game.Company.Personnel=40;
            game.Rival.Personnel=40;
            var site=vale.home+new Vector2(0,30);
            Require(game.Commission(Works.Clinic,site,site)!=null && game.Deploy(Role.Line,out _)!=null,"bought on credit");
            for (int t=0;t<20*14;t++)
            {
                game.Tick();
                Require(game.Rival.Supplies>=0 && game.Company.Supplies>=0,"spent below zero");
            }
            Require(!game.Rival.Works.Exists(w=>w.Type!=Works.Trench) && game.Rival.Count==game.OpeningCount &&
                game.Rival.Queue.Count==0 && game.Rival.Sites.Count==1,"resident force built or recruited on credit");
            return "no credit";
        }

        // Capturing housing removes its slots without closing the main FOB.
        static string CapturedHousing(Vale vale)
        {
            var game=new Skirmish(vale);
            var f=game.Company;
            int slots=f.Slots;
            var housing=game.Prebuild(Works.Bunkhouse);
            Require(housing!=null && f.Slots==slots+f.SiteSlots(Works.Bunkhouse),"missing bunkhouse capacity");
            f.Supplies=500;
            f.Personnel=Profile.Roster[(int)Role.Sniper].Personnel+Profile.Roster[(int)Role.Line].Personnel;
            var away=(housing.Position-game.Map.Yard).normalized;
            foreach (var g in game.Groups) game.Move(g,game.Map.Yard-away*10);
            Advance(game,30);
            var raiders=game.StageCheck(-1,Role.Line,housing.Position+away*9);
            for (int t=0;t<20*40 && !housing.Lost;t++) game.Tick();
            int near=0;
            foreach (var p in game.People) if (p.Team.Side>0 && (p.Position-housing.Position).magnitude<17) ++near;
            Require(housing.Lost && game.Winner==0,$"bunkhouse not taken: capture {housing.Capture:P0}, {near} company people within 17 m");
            Require(f.Slots==slots && game.Enqueue(Role.Sniper)==null && game.Enqueue(Role.Line)==null,
                "lost housing kept its slots or blocked the FOB");
            Require(game.Prebuild(Works.Bunkhouse)!=null && f.Slots==slots+f.SiteSlots(Works.Bunkhouse),"new housing did not restore capacity");
            raiders.Safe=true;
            var entry=game.YardApproach(game.Groups[0],housing);
            game.StageCheck(1,Role.Drone,entry);
            Advance(game,1);
            Require(housing.Capture==1,"drone crew began retaking a lost site");
            game.StageCheck(1,Role.Guard,entry);
            Advance(game,1);
            Require(housing.Capture<1,"gunners failed to start retaking a lost site");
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
                if (Vector2.Dot(p.Facing,heading)>.5f) ++facing;
                spread=Mathf.Max(spread,(p.Position-goal).magnitude);
                foreach (var q in team.People) if (q!=p) closest=Mathf.Min(closest,(p.Position-q.Position).magnitude);
            }
            float straight=(goal-start).magnitude;
            float depth=depthSum/Mathf.Max(1,ticks), width=widthSum/Mathf.Max(1,ticks);
            string summary=$"on the march {depth:F1} m deep (at most {string_:F0}) by {width:F1} m wide, {touching/2} touching pairs over {ticks} ticks, path {travelled/straight:F2}x straight, leader turned {turning:F0} deg, "+
                $"{facing}/{team.People.Length} facing ahead, closest {closest:F2} m, spread {spread:F1} m, {walking} still walking";
            Require(walking==0 && spread<9 && closest>.8f && facing==team.People.Length && touching==0 && depth<10 && string_<14,summary);
            return summary;
        }

        // Against a company that does nothing, the resident force takes FOB Alder,
        // by fire and flank rather than a rush down the middle: one group holds
        // at rifle range, the other swings round outside the close ring and comes
        // in from 75 to 110 degrees round, and only then do both go in.
        static string Conquest(Vale vale)
        {
            // The open approaches on the new plateau allow a direct win.
            // Exercise that opening and a separate turning movement. Both
            // commanders must still take the yard within the original time.
            return ConquestScenario(vale,0,false)+" / "+ConquestScenario(vale,2,true);
        }

        static string ConquestScenario(Vale vale,int seed,bool checkFlank)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),seed);
            var progress=new DuelChecks.BaseProgress();
            string story="";
            int attacks=0, flanks=0, assaults=0;
            float turn=0, swing=float.MaxValue, hold=float.MaxValue;
            bool flanking=false;
            var alder=game.Company.Sites[0].Position;
            for (int t=0;t<20*60*20 && game.Winner==0;t++)
            {
                game.Tick();
                if (game.Ticks%20==0) progress.Observe(game.Company,game.Ticks/20);
                var plan=game.Resident;
                if (plan.Flanking && (plan.Mark-alder).sqrMagnitude<100)
                {
                    var holder=game.Sections(-1)[plan.Holding];
                    var mover=game.Sections(-1)[plan.Turning];
                    if (!flanking)
                    {
                        ++flanks;
                        turn=Vector2.Angle(plan.FirePost-plan.Mark,plan.FlankPost-plan.Mark);
                    }
                    if (plan.Phase==0) swing=Mathf.Min(swing,(mover.Position-plan.Mark).magnitude);
                    if (plan.Phase<2) hold=Mathf.Min(hold,(holder.Position-plan.Mark).magnitude);
                    else if (flanking && plan.Phase==2) assaults=Mathf.Max(assaults,flanks);
                }
                flanking=plan.Flanking && (plan.Mark-alder).sqrMagnitude<100;
                if (game.Resident.Attacks!=attacks)
                {
                    attacks=game.Resident.Attacks;
                    int crew=0;
                    foreach (var p in game.People) if (p.Team.Side>0 && p.Mobile && p.Team.Stats.Human) ++crew;
                    story+=$" attack {attacks} at {game.Seconds/60:F1} min ({crew} defenders, capture {game.Company.Sites[0].Capture:P0});";
                }
            }
            foreach (var op in game.Resident.Operations)
                story+=$" [{op.Start*Skirmish.Step:F0}–{op.End*Skirmish.Step:F0}s {op.Kind} at {op.Objective} {(op.Failed ? "failed" : "")}]";
            foreach (var g in game.ResidentDesk.Units)
                story+=$" [{g.Call} {g.Task} '{g.Feedback}' {(g.Position-game.Company.Yard).magnitude:F0} m from Alder, {g.Present} up {g.Wounded} hurt, pending {g.Pending} busy {g.Busy}]";
            foreach (var p in game.People) if (p.Team.Side>0) story+=$" ({p.Name} {p.Health} {p.Duty} {(p.Position-game.Company.Yard).magnitude:F0} m)";
            Require(game.Winner==-1,$"seed {seed}: a passive company still held FOB Alder ({game.Company.Sites[0].Capture:P0} captured, {flanks} flanks, {assaults} carried in) after {game.Seconds/60:F0} min ({game.Rival.Count} enemy units):"+story);
            Require(progress.ObservedCapture,"Duel observer missed base progress or ownership change");
            if (!checkFlank && flanks==0)
                return $"passive company overrun at {game.Seconds/60:F1} min after {attacks} attacks";
            Require(flanks>0 && assaults>0 && turn>=70 && turn<=115 && swing>=35 && hold>=30,
                $"no fire and flank on FOB Alder: {flanks} planned, {assaults} carried in, flank {turn:F0} deg round, "+
                $"flank group within {swing:F0} m on its way round, fire group within {hold:F0} m before the assault;"+story);
            return $"passive company overrun at {game.Seconds/60:F1} min after {attacks} attacks, by fire from {hold:F0} m and a flank {turn:F0} deg round that kept {swing:F0} m out";
        }

        // A company dug in round FOB Alder (trenches, sandbags, a manned bunker,
        // four squads and a guard section) holds for fifteen minutes.
        static string Fortress(Vale vale)
        {
            var game=new Skirmish(vale);
            var alder=game.Company.Yard;
            var ahead=(new Vector2(FieldSize.Standard.Width,FieldSize.Standard.Height)*.5f-alder).normalized;
            var across=Vector2.Perpendicular(ahead);
            var line=alder+ahead*18;
            for (int i=-3;i<3;i++) game.Map.Excavate(line+across*(i*4),line+across*((i+1)*4));
            game.Map.Fence(Works.Sandbags,line+ahead*5+across*-14,line+ahead*5+across*14);
            game.Map.Fence(Works.Wire,line+ahead*14+across*-18,line+ahead*14+across*18);
            game.Prebuild(Works.MGNest);
            int closest=int.MaxValue;
            var units=new List<Section>();
            for (int i=0;i<4;i++) units.Add(game.StageCheck(1,i==3 ? Role.Guard : Role.Line,line+across*((i-1.5f)*7)));
            units.Add(game.StageCheck(1,Role.Medic,alder+ahead*6));
            game.Tick();
            foreach (var s in units) game.Stop(game.Groups[s.Id]);
            for (int t=0;t<20*60*15 && game.Winner==0;t++)
            {
                game.Tick();
                // The front of a group can arrive ahead of its leader. Check the
                // whole force on every step, including short approaches.
                foreach (var s in game.Sections(-1))
                    foreach (var p in s.People)
                        if (p.Mobile && !s.Safe) closest=Mathf.Min(closest,(int)(p.Position-alder).magnitude);
            }
            Require(game.Winner==0 && !game.Company.Sites[0].Lost,$"a dug-in company lost FOB Alder at {game.Seconds/60:F1} min");
            Require(closest<70,$"the resident force never came within {closest} m");
            int standing=0;
            foreach (var s in units) foreach (var p in s.People) if (p.Mobile) ++standing;
            return $"dug-in company held 15 min against attacks to {closest} m, {standing} defenders standing";
        }

        // A squad advancing on an enemy in sight moves by halves: one half
        // stops and covers the enemy while the other moves, then they swap.
        static string Bounding(Vale vale)
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat);
            var at=new Vector2(25,150);
            var enemy=game.StageCheck(-1,Role.Line,at+Vector2.up*58);
            var team=game.StageCheck(1,Role.Line,at);
            foreach (var p in enemy.People) p.Facing=Vector2.down;
            foreach (var p in team.People) p.Facing=Vector2.up;
            game.Tick();
            Require(game.Move(game.Groups[team.Id],at+Vector2.up*30),"advance order");
            int covering=0, moving=0, both=0;
            for (int t=0;t<20*60;t++)
            {
                game.Tick();
                if (!team.Overwatch) continue;
                int still=0, going=0;
                foreach (var p in team.People)
                {
                    if (!p.Mobile || !p.Walking) continue;
                    if (p.Velocity.sqrMagnitude<.04f) ++still; else ++going;
                }
                covering+=still;
                moving+=going;
                if (still>0 && going>0) ++both;
            }
            Require(both>40 && covering>0 && moving>0,$"no bounding under fire: {both} ticks with one half covering ({covering} covering, {moving} moving)");
            float advanced=(team.Leader.Position-at).magnitude;
            Require(advanced>12,$"the section only advanced {advanced:F0} m");
            return $"bounding advance: {both*Skirmish.Step:F0} s with one half covering, advanced {advanced:F0} m";
        }

        // The resident commander finds a company forward base with its scouts,
        // attacks along two covered approaches at once, and brings its armour
        // along with the infantry rather than ahead of it.
        static string Offensive(Vale vale)
        {
            var game=new Skirmish(vale);
            game.Company.Supplies+=300;
            game.Company.Personnel+=20;
            var spot=ClearSite(game,Works.ForwardBase,Vector2.Lerp(vale.home,game.Rival.Yard,.16f));
            // Built as a crew would: its ground cleared of trees first, whose
            // canopy otherwise hides it from every side.
            var build=new Assignment{ Type=Works.ForwardBase,Side=1,Start=spot,End=spot };
            game.Map.ClearGrowth(build,game.Ticks);
            game.Complete(build);
            var outpost=game.Sites[game.Sites.Count-1];
            int seenAt=-1, pincer=0, escorted=0, alone=0, samples=0;
            string lonely="";
            var resident=game.Resident;
            for (int t=0;t<20*60*16 && game.Winner==0;t++)
            {
                game.Tick();
                if (seenAt<0 && outpost.Seen) seenAt=game.Ticks;
                if (t%20!=0) continue;
                if (resident.Approaches.Count>1 && resident.Attacks>0) ++pincer;
                // Armour out in the field: with infantry near it, and never
                // nearer the company's FOB than every infantry section.
                foreach (var c in game.Sections(-1))
                {
                    if (!Profile.Armored(c.Role) || !c.Leader.Mobile || (c.Position-game.Rival.Yard).magnitude<70) continue;
                    float gap=float.MaxValue, lead=float.MaxValue;
                    foreach (var s in game.Sections(-1))
                    {
                        if (!s.Stats.Human || s.Role==Role.Medic || !s.Leader.Mobile) continue;
                        gap=Mathf.Min(gap,(s.Position-c.Position).magnitude);
                        lead=Mathf.Min(lead,(s.Position-game.Company.Yard).magnitude);
                    }
                    if (gap<30) ++escorted;
                    else if (t%200==0) lonely+=$" {game.Seconds:F0}s {c.Role} {c.Position} gap {gap:F0} {game.ResidentDesk.Units[c.Id].Task} {c.Leader.Stall};";
                    if ((c.Position-game.Company.Yard).magnitude<lead-5 && ++alone<8)
                        lonely+=$" {game.Seconds:F0}s {game.ResidentDesk.Units[c.Id].Task} {(c.Position-game.Company.Yard).magnitude:F0} m from Alder, infantry {lead:F0} m;";
                    ++samples;
                }
            }
            Require(seenAt>=0,"the resident force never found the company's forward base");
            Require(resident.Attacks>0 && pincer>0,$"{resident.Attacks} attacks, never on two approaches");
            if (samples==0)
            {
                foreach (var s in game.Rival.Sites) lonely+=$" {s.Name} {s.Position};";
                foreach (var g in game.ResidentDesk.Units) lonely+=$" {g.Call} {g.Activity} {g.Position} {g.Feedback};";
            }
            Require(samples>0 && escorted*3>=samples*2 && alone*10<=samples,$"armour in the field {samples} samples, near infantry {escorted}, ahead of it {alone}:"+lonely);
            return $"forward base found at {seenAt*Skirmish.Step/60:F1} min, {resident.Attacks} attacks with two approaches, armour near its infantry {escorted}/{samples} and ahead of it {alone}/{samples}";
        }

        static string Recovery(Vale vale)
        {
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
