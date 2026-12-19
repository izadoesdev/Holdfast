using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // The first time Metal meets a shader variant it compiles it inside the frame
    // that needs it: 40-150 ms each when the system shader cache doesn't have it
    // yet (a new machine, or a shader or material changed since the last build).
    // Zooming out past the shadow range, the first trench, a fading figure, the
    // first wide view of the district: each asks for a few variants at once, so
    // one frame stalls for 50-700 ms.
    //
    // Field.graphicsstate lists every pipeline state camera tours used
    // (PlayerCheck -siltline-hitch -hitch-trace, in a window on Metal), plus the
    // twins of keywords that follow the moment rather than the material (see
    // PlayerCheck.Twins). They are all built before the first frame: about 2.5 s
    // when the cache is cold, under 50 ms once macOS has them.
    // A state the list misses is built on first use, as before. After a shader
    // or material change, trace again, merging the old list (-hitch-merge).
    // Headless runs and -no-warmup skip the graphics collection.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class FieldWarmup
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR
        const string File = "Field.graphicsstate";
        static GraphicsStateCollection states;
        internal static bool TraceMisses;
        internal static GraphicsStateCollection Misses =>
            states is { isWarmedUp:true, isTracingCacheMisses:true } ? states.cacheMissCollection : null;
#endif

#if ENABLE_MONO || UNITY_EDITOR
        // Resolve managed entry points once per assembly. Mono's PrepareMethod
        // is a no-op. Generic instantiations still need the scripted warm-up.
        static bool compiled;
        internal static void Compile()
        {
            if (compiled) return;
#if UNITY_EDITOR
            foreach (var type in typeof(Skirmish).Assembly.GetTypes())
                if (!type.ContainsGenericParameters) Compile(type);
#else
            // Prepare first reports, connected builds, combat and the overview
            // alongside the first move, before any of them interrupt a frame.
            Compile(typeof(Skirmish));
            Compile(typeof(TrenchHub));
            Compile(typeof(Commander));
            Compile(typeof(Radio));
            Compile(typeof(CommandPost));
            Compile(typeof(RadioNet));
            Compile(typeof(RoadUser));
            Compile(typeof(Routes));
            Compile(typeof(Landscape));
            Compile(typeof(Trenchworks));
            Compile(typeof(Motion));
            Compile(typeof(FieldPosePass));
            Compile(typeof(LandingSurface));
            Compile(typeof(Footing));
            Compile(typeof(FieldView));
            // The pose, step and casualty solvers are private nested types.
            foreach (var type in typeof(FieldView).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                if (!type.ContainsGenericParameters) Compile(type);
            Compile(typeof(FieldAudio));
            Compile(typeof(FieldFoley));
            Compile(typeof(FieldEffects));
            Compile(typeof(FieldHud));
            Compile(typeof(FieldMarks));
#endif
            compiled = true;
        }

        static void Compile(System.Type type)
        {
            const BindingFlags flags = BindingFlags.DeclaredOnly |
                BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.Static | BindingFlags.Instance;
            foreach (var method in type.GetMethods(flags)) Prepare(method);
            // Motion samples do their work in the constructors.
            foreach (var constructor in type.GetConstructors(flags)) Prepare(constructor);
        }

        static void Prepare(MethodBase method)
        {
            // Filter native and runtime entry points without materialising each IL body.
            const MethodImplAttributes skip=MethodImplAttributes.CodeTypeMask | MethodImplAttributes.ManagedMask |
                MethodImplAttributes.InternalCall | MethodImplAttributes.ForwardRef;
            if (method.IsAbstract || method.ContainsGenericParameters ||
                (method.Attributes & MethodAttributes.PinvokeImpl)!=0 || (method.GetMethodImplementationFlags() & skip)!=0) return;
            method.MethodHandle.GetFunctionPointer();
        }
#endif

        internal static System.Collections.Generic.IEnumerable<string> Run()
        {
#if ENABLE_MONO && !UNITY_EDITOR
            Compile();
#endif
#if UNITY_STANDALONE_OSX || UNITY_EDITOR
            if (states != null || Application.isEditor || Application.isBatchMode ||
                System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-no-warmup") >= 0)
                yield break;
            string path = System.IO.Path.Combine(Application.streamingAssetsPath,File);
            if (!System.IO.File.Exists(path))
            {
                Debug.Log($"Siltline warmup skipped: missing {File}");
                yield break;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var loaded = new GraphicsStateCollection();
            if (!loaded.LoadFromFile(path))
            {
                Debug.Log($"Siltline warmup skipped: could not load {File}");
                yield break;
            }
            if (loaded.graphicsDeviceType != SystemInfo.graphicsDeviceType)
            {
                Debug.Log($"Siltline warmup skipped: {File} is for {loaded.graphicsDeviceType}, not {SystemInfo.graphicsDeviceType}");
                yield break;
            }
            states = loaded;
            var warmup=states.WarmUp(default,traceCacheMisses:TraceMisses);
            // Hand the jobs to the worker threads now, not at the next sync point.
            Unity.Jobs.JobHandle.ScheduleBatchedJobs();
            while (!warmup.IsCompleted) yield return "Preparing shaders";
            warmup.Complete();
            Debug.Log($"Siltline warmup: {states.completedWarmupCount}/{states.totalGraphicsStateCount} pipeline states " +
                $"({states.variantCount} variants) built in {clock.Elapsed.TotalMilliseconds:F0} ms, {Time.realtimeSinceStartup:F1} s after launch");
#else
            // The traced collection is Metal-only. StreamingAssets on Web is a URL.
            yield break;
#endif
        }
    }
}
