namespace Siltline
{
    using System;
    using Unity.Profiling;
    using UnityEngine;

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
}
