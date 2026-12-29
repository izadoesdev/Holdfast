using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;
using UnityEngine.Rendering.Universal;
#if !UNITY_EDITOR
using UnityEngine.Shaders;
#endif

namespace Siltline
{
    // Where the main thread's time goes in a frame, by the clock on the wall. The other timings count processor time,
    // which stands still while the thread waits for a file, a page or another thread. Between is from the end of one round
    // of Unity's loop to the next: macOS calls each round when the screen has a free picture. Screen is Unity's own wait for
    // the picture before, Draw is handing the picture to the drawing thread, and Show is asking for it to be shown.
    internal enum Stretch { Loads, Engine, Orders, Battle, Field, Marks, Interface, Between, Screen, Draw, Show }

    // What a picture needed for the first time. A stall with little work of the game's own is the drawing thread
    // building a shader, sending meshes or making new picture memory, and the clock alone can't say which.
    // Unity records whole pipeline states only in development players, so this counts what a release player can tell.
    // Reading it costs a few counters a frame. Everything stays in the play log on this machine.
    internal sealed class FirstUse : IDisposable
    {
        struct Need
        {
            internal int Shaders;
            internal double ShaderMs;
            internal long Sent, Meshes, Targets, Textures;
            internal float Scale;
            internal long Fetched, Unpacked;
        }

        const double MB = 1024*1024;
        readonly ProfilerRecorder vertices = Counter("Vertex Buffer Upload In Frame Bytes"), indices = Counter("Index Buffer Upload In Frame Bytes"),
            meshes = Counter("Used Buffers Bytes"), targets = Counter("Render Textures Bytes"),
            triangles = Counter("Triangles Count");
        // The drawing thread is a picture behind the game, so what held up a frame may have been counted in the one before.
        Need before, last, now;
        readonly StringBuilder text = new();
        static readonly int stretches = Enum.GetValues(typeof(Stretch)).Length;
        long[] spent = new long[stretches], done = new long[stretches];
        long reached = Timings.Wall;

        internal FirstUse()
        {
            Pages.Read(out now.Fetched,out now.Unpacked);
            Watch(this);
            Debug.Log(Waits.Begin());
        }

        // All since the last call belongs to this stretch.
        internal void Reached(Stretch stretch)
        {
            long at=Timings.Wall;
            spent[(int)stretch]+=at-reached;
            reached=at;
        }

        // Unity hands finished files to the main thread here. A sound that doesn't load in the background is read in this step.
        static FirstUse watching;
        static void Watch(FirstUse now)
        {
            bool placed=watching!=null;
            watching=now;
            if (placed || now==null) return;
            var loop=PlayerLoop.GetCurrentPlayerLoop();
            for (int i=0;i<loop.subSystemList.Length;i++)
                if (loop.subSystemList[i].subSystemList is { } steps)
                    loop.subSystemList[i].subSystemList=Array.FindAll(steps,static s=>s.type!=typeof(FirstUse));
            Around<EarlyUpdate>(typeof(EarlyUpdate.UpdatePreloading),Stretch.Loads);
            Around<TimeUpdate>(typeof(TimeUpdate.WaitForLastPresentationAndUpdateTime),Stretch.Screen);
            Around<PostLateUpdate>(typeof(PostLateUpdate.FinishFrameRendering),Stretch.Draw);
            Around<PostLateUpdate>(typeof(PostLateUpdate.PresentAfterDraw),Stretch.Show);
            var stages=new List<PlayerLoopSystem>(loop.subSystemList);
            stages.RemoveAll(static s=>s.type==typeof(FirstUse));
            stages.Insert(0,Stop(static ()=>watching?.Reached(Stretch.Between)));
            stages.Add(Stop(static ()=>watching?.Reached(Stretch.Engine)));
            loop.subSystemList=stages.ToArray();
            PlayerLoop.SetPlayerLoop(loop);

            static PlayerLoopSystem Stop(PlayerLoopSystem.UpdateFunction reached) => new() { type=typeof(FirstUse),updateDelegate=reached };

            void Around<T>(Type step,Stretch stretch)
            {
                int stage=Array.FindIndex(loop.subSystemList,static s=>s.type==typeof(T));
                if (stage<0) return;
                var steps=new List<PlayerLoopSystem>(loop.subSystemList[stage].subSystemList);
                int at=steps.FindIndex(s=>s.type==step);
                if (at<0) return;
                steps.Insert(at+1,Stop(()=>watching?.Reached(stretch)));
                steps.Insert(at,Stop(static ()=>watching?.Reached(Stretch.Engine)));
                loop.subSystemList[stage].subSystemList=steps.ToArray();
            }
        }

        static ProfilerRecorder Counter(string name) => ProfilerRecorder.StartNew(ProfilerCategory.Render,name);

        public void Dispose()
        {
            vertices.Dispose();
            indices.Dispose();
            meshes.Dispose();
            targets.Dispose();
            triangles.Dispose();
            if (watching==this) Watch(null);
        }

        // Once a frame.
        internal void Note()
        {
            Reached(Stretch.Engine);
            (spent,done)=(done,spent);
            Array.Clear(spent,0,stretches);
            (before,last)=(last,now);
            now=new Need
            {
                Sent=vertices.LastValue+indices.LastValue, Meshes=meshes.LastValue, Targets=targets.LastValue,
                Textures=(long)Texture.currentTextureMemory,
                Scale=UniversalRenderPipeline.asset ? UniversalRenderPipeline.asset.renderScale : 1
            };
            Pages.Read(out now.Fetched,out now.Unpacked);
            Processor.Note();
            Waits.Note();
            Shaders();
        }

        // Each shader variant is built once, so each is named once.
        void Shaders()
        {
#if !UNITY_EDITOR
            uint count=VariantsUploadedToGpuLastFrame.count;
            if (count==0) return;
            text.Clear();
            for (uint i=0;i<count;++i)
            {
                if (!VariantsUploadedToGpuLastFrame.TryGetUploadData(i,out var built)) continue;
                double ms=built.uploadTimeInMilliseconds;
                ++now.Shaders;
                now.ShaderMs+=ms;
                text.Append("; ").Append(built.shader ? built.shader.name : "?").Append(" pass ").Append(built.passIdentifier.PassIndex).Append(" [");
                for (int k=0;k<built.keywords.Length;++k) text.Append(k>0 ? " " : "").Append(built.keywords[k].name);
                text.Append("] ").Append(ms.ToString("F1")).Append(" ms");
            }
            Debug.Log($"New shaders by frame {Time.frameCount}: {now.Shaders} in {now.ShaderMs:F1} ms{text}");
#endif
        }

        internal string Report() =>
            $"first use: {last.Shaders+now.Shaders} shaders {last.ShaderMs+now.ShaderMs:F1} ms, meshes {(last.Sent+now.Sent)/MB:F1} MB sent and {(now.Meshes-before.Meshes)/MB:+0.0;-0.0;0} MB kept, " +
            $"textures {(now.Textures-before.Textures)/MB:+0.0;-0.0;0} MB, picture memory {(now.Targets-before.Targets)/MB:+0.0;-0.0;0} MB at scale {before.Scale:F2}>{now.Scale:F2}; {Pages.Report(now.Fetched-before.Fetched,now.Unpacked-before.Unpacked)}{Waits.Report()}";

        // The frame just finished.
        internal string Clock()
        {
            text.Clear().Append("main thread by the clock:");
            for (int i=0;i<stretches;++i) text.Append(i>0 ? ", " : " ").Append((Stretch)i).Append(' ').Append((done[i]*1e-6).ToString("F0"));
            return text.Append(" ms").ToString();
        }

        // Pictures picked out over the last half minute, to tell how the graphics chip's time follows the height of the camera
        // and what stands in the picture. With several pictures under way its clock also counts the wait for one another, so
        // the time from picture to picture belongs to it (FieldScale.Changed).
        readonly StringBuilder chip = new();
        double picked;
        internal void Pick(float gpu,float between,float span,FieldView view)
        {
            double at=Time.realtimeSinceStartupAsDouble;
            if (gpu<0 || view==null || at<picked+2) return;
            picked=at;
            var (seen,cast)=view.CityCorners;
            chip.Append(chip.Length>0 ? "; " : "").Append(span.ToString("F0")).Append(' ').Append((now.Scale*100).ToString("F0")).Append(' ')
                .Append(gpu.ToString("F1")).Append(' ').Append(between.ToString("F1")).Append(' ')
                .Append(seen/1000).Append(' ').Append(cast/1000).Append(' ').Append(triangles.LastValue/1000);
        }

        internal string Chip()
        {
            string all=chip.ToString();
            chip.Clear();
            return "Chip by picture (view m, scale %, chip ms, picture to picture ms, city corners k, casting k, all triangles k): "+all;
        }

        // Memory pages this program had to wait for. A few microseconds a frame.
        static class Pages
        {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
#if ENABLE_IL2CPP
            const string System="/usr/lib/libSystem.B.dylib";
#else
            const string System="libc";
#endif
            [DllImport(System)] static extern uint mach_task_self();
            [DllImport(System)] static extern int task_info(uint task,int flavor,[Out] int[] info,ref uint count);
            [DllImport(System)] static extern int sysctlbyname(string name,[Out] ulong[] value,ref UIntPtr size,IntPtr set,UIntPtr length);
            // <mach/task_info.h>: TASK_VM_INFO up to its fifth revision, whose last number counts the pages unpacked.
            const int VmInfo=22, Unpacked=88;
            static readonly int[] info=new int[Unpacked+1];
            // <sys/sysctl.h>, xsw_usage: total, available and used bytes, then a page size and a flag.
            static readonly ulong[] swap=new ulong[4];
#elif UNITY_STANDALONE_LINUX && !UNITY_EDITOR
            const string System="libc";
#endif
#if (UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX) && !UNITY_EDITOR
            [DllImport(System)] static extern int getrusage(int who,[Out] long[] usage);
            // <sys/resource.h>: two times of two numbers each, then fourteen counts. The sixth is faults that read a disk.
            const int DiskFaults=9;
            static readonly long[] usage=new long[18];
#endif

            internal static void Read(out long fetched,out long unpacked)
            {
                fetched=unpacked=0;
#if (UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX) && !UNITY_EDITOR
                if (getrusage(0,usage)==0) fetched=usage[DiskFaults];
#endif
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
                uint count=(uint)info.Length;
                if (task_info(mach_task_self(),VmInfo,info,ref count)==0 && count>Unpacked) unpacked=info[Unpacked];
#endif
            }

            internal static string Report(long fetched,long unpacked)
            {
                string pages=$"{fetched} pages fetched from disk";
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
                var size=(UIntPtr)(swap.Length*sizeof(ulong));
                pages+=$", {unpacked} from packed memory or swap";
                if (sysctlbyname("vm.swapusage",swap,ref size,IntPtr.Zero,UIntPtr.Zero)==0) pages+=$" (Mac swap {swap[2]/MB:F0} of {swap[0]/MB:F0} MB used)";
#endif
                return pages;
            }
        }
    }

    // What a picture that did little work waited for: a processor, the drawing thread, or graphics memory that macOS had
    // taken away and has to bring back. Under ten microseconds a frame.
    static class Waits
    {
        // Unity's own names for its waits. A release player may keep some of them to itself; the first line says which it gave.
        static readonly string[] names={ "Gfx.WaitForRenderThread","Gfx.WaitForPresentOnGfxThread","Gfx.WaitForGfxCommandWriteSpace","Gfx.WaitForGfxCommandsFromMainThread",
            "GfxDeviceMetal.WaitForLastPresent","Wait for nextDrawable (display link)","DisplayLink.FrameSemaphore","Semaphore.WaitForSignal","WaitForTargetFPS" };
        static List<(string name,ProfilerRecorder time)> marks;

        internal static string Begin()
        {
            if (marks==null)
            {
                marks=new();
                var offered=new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(offered);
                foreach (var handle in offered)
                {
                    var about=ProfilerRecorderHandle.GetDescription(handle);
                    if (about.UnitType!=ProfilerMarkerDataUnit.TimeNanoseconds || Array.IndexOf(names,about.Name)<0) continue;
                    var time=new ProfilerRecorder(handle,1,ProfilerRecorderOptions.Default);
                    time.Start();
                    marks.Add((about.Name,time));
                }
            }
            return $"Waits: Unity names {marks.Count} of {names.Length}{(marks.Count>0 ? " ("+string.Join(", ",marks.ConvertAll(static m=>m.name))+")" : "")}{Threads()}{Memory()}";
        }

        static string Marked()
        {
            string all="";
            foreach (var (name,time) in marks) if (time.LastValue>1_000_000) all+=$", {name} {time.LastValue*1e-6:F0}";
            return all.Length>0 ? "; Unity waited (ms) "+all[2..] : "";
        }

#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
#if ENABLE_IL2CPP
        const string System="/usr/lib/libSystem.B.dylib";
#else
        const string System="libc";
#endif
        const string Runtime="/usr/lib/libobjc.A.dylib";
        [DllImport(System)] static extern uint mach_task_self();
        [DllImport(System)] static extern uint mach_host_self();
        [DllImport(System)] static extern int mach_port_deallocate(uint task,uint port);
        [DllImport(System)] static extern int mach_vm_deallocate(uint task,ulong at,ulong size);
        [DllImport(System)] static extern int mach_timebase_info([Out] uint[] ratio);
        [DllImport(System)] static extern int getpid();
        [DllImport(System)] static extern int proc_pid_rusage(int pid,int kind,[Out] ulong[] usage);
        [DllImport(System)] static extern int host_statistics64(uint host,int kind,[Out] uint[] counts,ref uint count);
        [DllImport(System)] static extern int task_threads(uint task,out IntPtr threads,out uint count);
        [DllImport(System)] static extern int thread_info(uint thread,int kind,[Out] byte[] info,ref uint count);
        [DllImport(System)] static extern uint qos_class_self();
        [DllImport(System)] static extern int sysctlbyname(string name,[Out] int[] value,ref UIntPtr size,IntPtr set,UIntPtr length);
        [DllImport("/System/Library/Frameworks/Metal.framework/Metal")] static extern IntPtr MTLCreateSystemDefaultDevice();
        [DllImport(Runtime)] static extern IntPtr sel_registerName(string name);
        [DllImport(Runtime)] static extern ulong objc_msgSend(IntPtr target,IntPtr message);

        const double MB=1024*1024;
        // <libproc.h>, rusage_info_v4 as numbers of eight bytes. The last one is how long threads of this program were
        // ready to run and had no processor, all of them together.
        const int UsageKind=4, UsageSize=37, Runnable=36;
        // <mach/vm_statistics.h>, vm_statistics64 as numbers of four bytes. The last five count eight bytes each.
        const int HostKind=4, HostSize=40, Wired=3, Unpacked=24, SwappedIn=28;
        const double Page=16384;
        // <mach/thread_info.h>, thread_extended_info: two times, eight numbers of four bytes and a name.
        const int ThreadKind=5, ThreadSize=112, Policy=20, Now=36, Asked=40, Name=48;
        static readonly ulong[] usage=new ulong[UsageSize];
        static readonly uint[] host=new uint[HostSize];
        static readonly byte[] thread=new byte[ThreadSize];
        static uint machine, drawing;
        static double tick;
        static IntPtr chip, allocated, most;

        struct Reading
        {
            internal double Ready, Drew;
            internal long Wired, Unpacked, SwappedIn, Chip;
        }
        static Reading before, last, now;

        internal static void Note()
        {
            (before,last)=(last,now);
            now=default;
            if (tick==0) return;
            if (proc_pid_rusage(getpid(),UsageKind,usage)==0) now.Ready=usage[Runnable]*tick;
            uint count=HostSize;
            if (host_statistics64(machine,HostKind,host,ref count)==0)
                (now.Wired,now.Unpacked,now.SwappedIn)=(host[Wired],host[Unpacked]|(long)host[Unpacked+1]<<32,host[SwappedIn]|(long)host[SwappedIn+1]<<32);
            if (drawing!=0 && Look(drawing)) now.Drew=(BitConverter.ToUInt64(thread,0)+BitConverter.ToUInt64(thread,8))*1e-6;
            if (chip!=IntPtr.Zero) now.Chip=(long)objc_msgSend(chip,allocated);
        }

        static bool Look(uint port)
        {
            uint count=ThreadSize/4;
            return thread_info(port,ThreadKind,thread,ref count)==0;
        }

        // The main thread and the drawing thread by the priority they ask for and the one they have. A thread that sets a
        // priority of its own no longer has a class of service, by which macOS picks the fast cores.
        static string Threads()
        {
            if (tick==0)
            {
                var ratio=new uint[2];
                mach_timebase_info(ratio);
                tick=(double)ratio[0]/ratio[1]*1e-6;
                machine=mach_host_self();
                chip=MTLCreateSystemDefaultDevice();
                (allocated,most)=(sel_registerName("currentAllocatedSize"),sel_registerName("recommendedMaxWorkingSetSize"));
            }
            string said=$"; main thread class {qos_class_self():X2}";
            uint task=mach_task_self();
            if (task_threads(task,out var threads,out uint count)!=0) return said;
            for (int i=0;i<count;i++)
            {
                uint port=(uint)Marshal.ReadInt32(threads,4*i);
                bool keep=false;
                if (Look(port))
                {
                    string name=Encoding.UTF8.GetString(thread,Name,Math.Max(0,Array.IndexOf(thread,(byte)0,Name)-Name));
                    bool draws=name.Contains("Gfx");
                    if (i==0 || draws) said+=$", {(i==0 ? "main" : name)} priority {BitConverter.ToInt32(thread,Now)} of {BitConverter.ToInt32(thread,Asked)} policy {BitConverter.ToInt32(thread,Policy)}";
                    if (draws && drawing==0) (drawing,keep)=(port,true);
                }
                if (!keep) mach_port_deallocate(task,port);
            }
            mach_vm_deallocate(task,(ulong)threads,4UL*count);
            return said;
        }

        static string Memory()
        {
            if (chip==IntPtr.Zero) return "";
            var level=new int[1];
            var size=(UIntPtr)4;
            string pressure=sysctlbyname("kern.memorystatus_vm_pressure_level",level,ref size,IntPtr.Zero,UIntPtr.Zero)==0 ? $", memory pressure {level[0]}" : "";
            return $"; graphics memory {objc_msgSend(chip,allocated)/MB:F0} of {objc_msgSend(chip,most)/MB:F0} MB{pressure}";
        }

        // The frame just finished and, for the drawing thread and the memory, the one before it too.
        internal static string Report() => tick==0 ? Marked() :
            $"; waits: threads ready without a processor {now.Ready-last.Ready:F1} ms, drawing thread worked {now.Drew-before.Drew:F1} ms; " +
            $"whole Mac: {now.Wired*Page/MB:F0} MB held in place ({(now.Wired-before.Wired)*Page/MB:+0;-0;0}), {now.Unpacked-before.Unpacked} pages unpacked, {now.SwappedIn-before.SwappedIn} from swap" +
            $"{Memory()} ({(now.Chip-before.Chip)/MB:+0.0;-0.0;0}){Marked()}{(now.Ready-last.Ready>5 ? Threads() : "")}";
#else
        internal static void Note() { }
        internal static string Report() => Marked();
        static string Threads() => "";
        static string Memory() => "";
#endif
    }

    // Whether a slow picture had more to do, or the same work went slower: what the main thread worked through in the last
    // frame, how fast its processor ran, and how much of it was done on the Mac's small cores.
    static class Processor
    {
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
#if ENABLE_IL2CPP
        const string System="/usr/lib/libSystem.B.dylib";
#else
        const string System="libc";
#endif
        // Instructions and cycles of this thread, first on the fast cores, then on the small ones. A tenth of a microsecond.
        // Apple gives no promise that it stays, so without it the line is left out.
        [DllImport(System)] static extern int thread_selfcounts(int kind,[Out] ulong[] counts,UIntPtr size);
        const int ByCore=2;
        static ulong[] counts=new ulong[4], before=new ulong[4];
        static long worked, workedBefore;
        static bool missing;

        internal static void Note()
        {
            if (missing) return;
            (counts,before)=(before,counts);
            (workedBefore,worked)=(worked,Timings.Cpu);
            try { missing=thread_selfcounts(ByCore,counts,(UIntPtr)(4*sizeof(ulong)))!=0; }
            catch (EntryPointNotFoundException) { missing=true; }
        }

        internal static string Report()
        {
            if (missing || worked<=workedBefore) return "";
            double steps=counts[0]-before[0]+(counts[2]-before[2]), small=counts[3]-before[3], cycles=counts[1]-before[1]+small;
            return $"processor: {steps*1e-6:F0} million steps, {steps/Math.Max(1,cycles):F1} a cycle, at {cycles/(worked-workedBefore):F1} GHz, {100*small/Math.Max(1,cycles):F0} % on small cores; ";
        }
#else
        internal static void Note() { }
        internal static string Report() => "";
#endif
    }
}
