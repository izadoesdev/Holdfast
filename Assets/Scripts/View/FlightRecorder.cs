using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Siltline
{
    // The last five seconds of what the player did and what the camera did, one
    // sample a frame, kept in a fixed ring so recording never allocates. It is
    // written to the player log when something looks wrong:
    // - F8: the player marks "this just went wrong";
    // - the view moved for half a second with no key or button held and no
    //   deliberate scroll (a momentum tail, a follow, a glide that won't end);
    // - a frame took over 100 ms, or the GPU or present did, including the first
    //   frames after the window gets focus back (a 118 ms frame at launch was
    //   seen with the game's own work under 1 ms: the CPU column tells waiting
    //   from computing).
    // Read the dump bottom-up: the last line is the frame that triggered it.
    public sealed class FlightRecorder
    {
        const int Capacity = 1024;
        const double Window = 5, Stall = .1;

        [System.Flags]
        enum State : ushort
        {
            Focused = 1, Live = 2, Following = 4, Gliding = 8, Turning = 16, Grabbing = 32, Anchored = 64,
            Modal = 128, Resumed = 256, Loading = 512
        }

        struct Sample
        {
            public double At;
            public float Wall, Cpu, Raw, Applied, Span, Bearing, Pivot, Gpu, Wait;
            public Vector2 Pointer, Focus;
            public uint Keys;
            public byte Buttons;
            public WheelKind Wheel;
            public State State;
        }

        static readonly Key[] keys = {Key.W,Key.A,Key.S,Key.D,Key.UpArrow,Key.DownArrow,Key.LeftArrow,Key.RightArrow,
            Key.Q,Key.E,Key.Equals,Key.Minus,Key.LeftShift,Key.RightShift,Key.LeftAlt,Key.RightAlt,
            Key.LeftMeta,Key.RightMeta,Key.LeftCtrl,Key.RightCtrl,Key.Tab,Key.Escape,Key.Space,Key.I,Key.F};
        static readonly string[] keyNames = {"W","A","S","D","Up","Down","Left","Right","Q","E","=","-",
            "Shift","Shift","Opt","Opt","Cmd","Cmd","Ctrl","Ctrl","Tab","Esc","Space","I","F"};

        readonly Sample[] ring = new Sample[Capacity];
        readonly FrameTiming[] timing = new FrameTiming[1];
        int next, count;
        double previous, lastDump, lastMotionDump, lastStallDump;
        long previousCpu;
        ulong lastTiming;
        double returnedAt;
        int returnFrames;
        System.Text.StringBuilder text;

        // GPU time of a newly completed frame, -1 when unavailable or repeated.
        public float Gpu { get; private set; }
        // The last completed picture as the drawing thread saw it, -1 when unavailable or repeated.
        internal float Whole { get; private set; }
        internal float Main { get; private set; }
        internal float Drawing { get; private set; }
        float wait=-1;
        internal float Wait => wait;
        // The way of that picture through the machine, in ms since its start. A gap between the first work sent and the end
        // that the chip's own time doesn't fill is the chip waiting for something.
        internal string Way
        {
            get
            {
                var t=timing[0];
                double ms=1000d/Math.Max(1,FrameTimingManager.GetCpuTimerFrequency());
                string At(ulong when) => when<t.frameStartTimestamp ? "?" : ((when-t.frameStartTimestamp)*ms).ToString("F1");
                return $"first work sent at {At(t.firstSubmitTimestamp)}, handed over at {At(t.cpuTimePresentCalled)}, chip done at {At(t.cpuTimeFrameComplete)}";
            }
        }

        public FlightRecorder() => Clear();

        internal void Clear()
        {
            Array.Clear(ring,0,ring.Length);
            next=count=returnFrames=0;
            previous=previousCpu=0;
            lastTiming=0;
            lastDump=lastMotionDump=lastStallDump=double.NegativeInfinity;
            Gpu=-1;
            returnedAt=-1;
            text=null;
        }

        // Once a frame, whether or not anything is recorded: the render scale follows the GPU time too.
        internal void Measure()
        {
            Gpu = wait = Whole = Main = Drawing = -1;
            if (!FrameTimingManager.IsFeatureEnabled()) return;
            FrameTimingManager.CaptureFrameTimings();
            // The latest completed frame may lag behind or be returned
            // repeatedly. Only count a new timestamp once.
            if (FrameTimingManager.GetLatestTimings(1,timing) == 0 || timing[0].frameStartTimestamp <= lastTiming) return;
            lastTiming = timing[0].frameStartTimestamp;
            if (timing[0].gpuFrameTime > 0) Gpu = (float)timing[0].gpuFrameTime;
            wait = (float)timing[0].cpuMainThreadPresentWaitTime;
            Whole = (float)timing[0].cpuFrameTime;
            Main = (float)timing[0].cpuMainThreadFrameTime;
            Drawing = (float)timing[0].cpuRenderThreadFrameTime;
        }

        public void Record(FieldCamera rig, bool focused, bool live, bool following, bool modal, bool resumed, bool loading)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float wall = count > 0 ? (float)(now-previous) : 0;
            previous = now;
            // Main-thread CPU over the same interval: a long frame with little
            // CPU waited (GPU, present, shader compile, the OS), not computed.
            long cpuNow = Timings.MeasuresCpu ? Timings.Cpu : 0;
            float cpu = previousCpu != 0 ? (cpuNow-previousCpu)*1e-6f : -1;
            previousCpu = cpuNow;
            float gpu = Gpu;
            var keyboard = Keyboard.current;
            uint held = 0;
            if (keyboard != null)
                for (int i = 0; i < keys.Length; i++)
                    if (keyboard[keys[i]].isPressed) held |= 1u << i;
            var mouse = Mouse.current;
            byte buttons = 0;
            if (mouse != null)
            {
                if (mouse.leftButton.isPressed) buttons |= 1;
                if (mouse.rightButton.isPressed) buttons |= 2;
                if (mouse.middleButton.isPressed) buttons |= 4;
            }
            var state = (focused ? State.Focused : 0) | (live ? State.Live : 0) | (following ? State.Following : 0) |
                (rig.Gliding ? State.Gliding : 0) | (rig.Turning ? State.Turning : 0) | (rig.Grabbing ? State.Grabbing : 0) |
                (rig.Anchored ? State.Anchored : 0) | (modal ? State.Modal : 0) | (resumed ? State.Resumed : 0) |
                (loading ? State.Loading : 0);
            ring[next] = new Sample
            {
                At = now, Wall = wall*1000, Cpu = cpu, Raw = mouse != null ? mouse.scroll.ReadValue().y : 0, Applied = rig.AppliedWheel,
                Wheel = rig.Wheel, Pointer = mouse != null ? mouse.position.ReadValue() : default, Keys = held, Buttons = buttons,
                State = state, Focus = rig.Focus, Span = rig.Span, Bearing = rig.Bearing, Pivot = rig.Pivot, Gpu = gpu, Wait = wait
            };
            next = (next+1)%Capacity;
            count = Mathf.Min(count+1,Capacity);

            // How long the player waits for a picture after focus comes back:
            // from the frame that noticed it to the first frame drawn at full
            // rate (rendering was throttled behind the other app).
            if (resumed && focused) { returnedAt = now; returnFrames = 0; }
            else if (returnedAt >= 0 && focused)
            {
                ++returnFrames;
                if (UnityEngine.Rendering.OnDemandRendering.willCurrentFrameRender || returnFrames > 60)
                {
                    Debug.Log($"Siltline focus back: first drawn frame {(now-returnedAt)*1000:F1} ms after focus returned " +
                        $"({returnFrames} frames); that frame took {wall*1000:F1} ms wall, main-thread CPU {Duration(cpu)}, gpu {Duration(gpu)}");
                    returnedAt = -1;
                }
            }
            else if (!focused) returnedAt = -1;

            if (keyboard != null && keyboard.f8Key.wasPressedThisFrame && now-lastDump > 1)
                Dump("marked by the player (F8)");
            else if (rig.Drift > .5f && held == 0 && buttons == 0 && now-lastMotionDump > 10)
            {
                lastMotionDump = now;
                Dump($"the view moved for {rig.Drift:F1} s with no key, button or deliberate scroll (wheel {rig.Wheel})");
            }
            // FieldGame skips Record while building a battle and passes loading
            // on arrival. That sample spans the entire load. Keep it in the log
            // like a focus gap, without spending the stall cooldown on it.
            else if (focused && !resumed && !loading && !Application.isBatchMode && now-lastStallDump > 10 &&
                     (wall > Stall || gpu > Stall*1000 || wait > Stall*1000))
            {
                lastStallDump = now;
                Dump($"stall: frame {wall*1000:F0} ms wall, main-thread CPU {Duration(cpu)}, gpu {Duration(gpu)}, present wait {Duration(wait)}");
            }
        }

        static string Duration(float ms) => ms < 0 ? "unavailable" : $"{ms:F1} ms";

        void Dump(string reason)
        {
            lastDump = Time.realtimeSinceStartupAsDouble;
            text ??= new System.Text.StringBuilder(96*1024);
            text.Clear();
            ref readonly var last = ref ring[(next+Capacity-1)%Capacity];
            text.Append("Flight recorder: ").Append(reason).Append(" at ").Append(last.At.ToString("F2"))
                .Append(" s. Columns: seconds before, frame ms wall/CPU, wheel raw>applied kind (D deliberate, T tail, S swallowed), ")
                .Append("keys, buttons (L R M), pointer, state (F focused, L live, f following, g gliding, t turning, ")
                .Append("G grabbing, a zoom anchor, M menu, R focus resumed, W loading the field), focus, span, bearing, pivot, gpu ms, present wait ms (-1 unavailable)\n");
            Span<char> digits = stackalloc char[64];
            for (int k = count; k >= 1; k--)
            {
                ref readonly var s = ref ring[(next+Capacity-k)%Capacity];
                if (last.At-s.At > Window) continue;
                double elapsed = s.At-last.At;
                if (elapsed.TryFormat(digits,out int written,"F3")) text.Append(digits[..written]);
                else text.Append(elapsed.ToString("F3"));
                text.Append(' ').Append(Format(s.Wall,"F1",digits)).Append('/').Append(Format(s.Cpu,"F1",digits))
                    .Append(" w").Append(Format(s.Raw,"+0.000;-0.000; 0",digits)).Append('>').Append(Format(s.Applied,"+0.000;-0.000; 0",digits))
                    .Append(s.Wheel switch { WheelKind.Deliberate => 'D', WheelKind.Tail => 'T', WheelKind.Swallowed => 'S', _ => '.' })
                    .Append(" k[");
                bool first = true;
                for (int i = 0; i < keys.Length; i++)
                    if ((s.Keys & (1u << i)) != 0)
                    {
                        if (!first) text.Append(',');
                        text.Append(keyNames[i]);
                        first = false;
                    }
                text.Append("] b").Append((s.Buttons & 1) != 0 ? 'L' : '-').Append((s.Buttons & 2) != 0 ? 'R' : '-')
                    .Append((s.Buttons & 4) != 0 ? 'M' : '-')
                    .Append(" p").Append(Format(s.Pointer.x,"F0",digits)).Append(',').Append(Format(s.Pointer.y,"F0",digits)).Append(' ');
                Flag(s.State,State.Focused,'F'); Flag(s.State,State.Live,'L'); Flag(s.State,State.Following,'f');
                Flag(s.State,State.Gliding,'g'); Flag(s.State,State.Turning,'t'); Flag(s.State,State.Grabbing,'G');
                Flag(s.State,State.Anchored,'a'); Flag(s.State,State.Modal,'M'); Flag(s.State,State.Resumed,'R');
                Flag(s.State,State.Loading,'W');
                text.Append(" f").Append(Format(s.Focus.x,"F2",digits)).Append(',').Append(Format(s.Focus.y,"F2",digits))
                    .Append(" s").Append(Format(s.Span,"F2",digits)).Append(" b").Append(Format(s.Bearing,"F1",digits))
                    .Append(" v").Append(Format(s.Pivot,"F2",digits)).Append(" gpu").Append(Format(s.Gpu,"F1",digits))
                    .Append(" pw").Append(Format(s.Wait,"F1",digits)).Append('\n');
            }
            Debug.Log(text.ToString());
        }

        static ReadOnlySpan<char> Format(float value,string format,Span<char> digits) =>
            value.TryFormat(digits,out int written,format) ? digits[..written] : value.ToString(format).AsSpan();

        void Flag(State state, State bit, char c) => text.Append((state & bit) != 0 ? c : '-');
    }
}
