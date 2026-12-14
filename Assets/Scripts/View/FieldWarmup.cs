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
    internal static class FieldWarmup
    {
#if UNITY_STANDALONE_OSX || UNITY_EDITOR
        const string File = "Field.graphicsstate";
        static GraphicsStateCollection states;
#endif

#if ENABLE_MONO && !UNITY_EDITOR
        // Mono otherwise compiles the first group move, traffic detour and
        // trench mesh on demand in the middle of a tick or frame. Resolve the
        // code once at startup without issuing orders or changing the map.
        static void Compile(System.Type type)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.DeclaredOnly |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
            foreach (var method in type.GetMethods(flags))
                if (!method.ContainsGenericParameters && !method.IsAbstract)
                    method.MethodHandle.GetFunctionPointer();
        }
#endif

        internal static System.Collections.Generic.IEnumerable<string> Run()
        {
#if ENABLE_MONO && !UNITY_EDITOR
            Compile(typeof(Commander));
            Compile(typeof(RoadUser));
            Compile(typeof(Routes));
            Compile(typeof(Landscape));
            Compile(typeof(Trenchworks));
#endif
#if UNITY_STANDALONE_OSX || UNITY_EDITOR
            if (states != null || Application.isEditor || Application.isBatchMode ||
                System.Array.IndexOf(System.Environment.GetCommandLineArgs(),"-no-warmup") >= 0)
                yield break;
            string path = System.IO.Path.Combine(Application.streamingAssetsPath,File);
            if (!System.IO.File.Exists(path)) yield break;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            states = new GraphicsStateCollection();
            if (!states.LoadFromFile(path) || states.graphicsDeviceType != SystemInfo.graphicsDeviceType)
            {
                Debug.Log($"Siltline warmup skipped: {File} is for {states.graphicsDeviceType}, not {SystemInfo.graphicsDeviceType}");
                yield break;
            }
            var warmup=states.WarmUp();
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
