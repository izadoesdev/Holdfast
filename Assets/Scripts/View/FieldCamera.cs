using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Siltline
{
    // One frame of player input for the camera, read from the devices in
    // FieldCamera.Update or written directly by checks.
    public struct CameraInput
    {
        public Vector2 Pan;      // keyboard direction, -1..1 on the screen axes
        public float Spin;       // -1..1 (Q / E)
        public float Wheel;      // scroll notches this frame, positive zooms in
        public float KeyZoom;    // -1..1 (+ / -)
        public Vector2 Pointer;  // screen position of the cursor
        public bool Grab;        // the ground under the cursor is held (middle or Option drag)
        public bool Fast;
        // The wheel is a trackpad or Magic Mouse momentum tail winding down after
        // the fingers lifted (see FieldCamera.Classify): it zooms about the point
        // its gesture began on and never counts as the player steering.
        public bool Tail;
        // Where the wheel zooms about; the pointer when not given.
        public Vector2? WheelAt;
    }

    public enum WheelKind : byte { None, Deliberate, Tail, Swallowed }

    // The camera only moves when the player moves it or a command asks it to.
    // Commands glide; any player input takes over at once. The pivot eases to
    // the local ground height, and each change slides the look-at point along
    // the line of sight, so the picture itself never moves on its own.
    public sealed class FieldCamera
    {
        public Camera Lens { get; }
        public Vector2 Focus { get; private set; }
        public float Span { get; private set; }
        public float PanSpeed = 1, ZoomSpeed = 1, TurnSpeed = 1, ShiftBoost = 1.74f;
        public bool ReverseWheel;
        // Q and E belong to the build tool while a building is being placed.
        public bool SpinLocked { get; set; }
        public float Bearing { get; private set; }
        public bool Wide => Span >= 60;
        // 0 up close, 1 from the field view outwards: the HUD cross-fades
        // unit labels into counters over this band instead of switching at once.
        public float Wideness => Mathf.SmoothStep(0,1,Mathf.InverseLerp(46,62,Span));
        public bool Grabbing { get; private set; }
        public bool Gliding => gliding;
        public bool Turning => turning;
        public bool Anchored => zoomAt.HasValue;
        public float Pivot => pivot;
        // This frame's zoom and how the wheel was read.
        public float AppliedWheel { get; private set; }
        public WheelKind Wheel { get; private set; }
        internal float PanelWheel { get; private set; }
        // Seconds the view has moved with no deliberate input and no recent command.
        public float Drift => drift;
        // True on a frame in which the player panned, dragged or rotated the view.
        public bool Steered { get; private set; }
        // A key or deliberate scroll changed the span this frame.
        public bool ManuallyZoomed { get; private set; }
        public Vector2 Right => new Vector2(Mathf.Cos(Bearing*Mathf.Deg2Rad),-Mathf.Sin(Bearing*Mathf.Deg2Rad));
        public Vector2 North => new Vector2(Mathf.Sin(Bearing*Mathf.Deg2Rad),Mathf.Cos(Bearing*Mathf.Deg2Rad));

        // Only Air View moves the listening position. The supply chart can
        // borrow the same lens without moving the battle or its sound.
        internal Vector2? AirCenter { get; private set; }
        float airSpan;
        internal Vector2 SoundFocus => AirCenter ?? Focus;
        internal float SoundSpan => AirCenter.HasValue ? airSpan : Span;
        internal Vector2 SoundRight => AirCenter.HasValue ? Lens.transform.right.Ground() : Right;

        const float Opening = 42;
        internal const float Closest=2.5f, EdgeSlack=Battlefield.Border*.25f;
        static float Slack(float span) => Mathf.Min(EdgeSlack,span*.25f);
        internal float FocusSlack => Slack(Span);
        readonly Battlefield map;
        readonly float groundTop, groundBottom;
        readonly Vector2 home;
        readonly Vector3 marketHall;
        readonly int side;
        Vector2 goal, lastPointer;
        Vector3 held;
        float spanGoal, bearingGoal, pivot;
        Vector2? zoomAt;
        bool gliding, turning, optionDrag, overview;
        // A trackpad keeps scrolling after the fingers lift. That tail is swallowed
        // for a moment after a window switch or a scroll over a panel, never longer,
        // so zooming on the field can't go dead while a gesture winds down.
        float quietUntil;
        // The last usable width-to-height ratio: a minimised window or a
        // full-screen transition reports none for a few frames.
        float lastAspect = 1.6f;
        (Vector2 focus, float pivot, float bearing, float span) applied;
        // A blast close to the middle of a close view jolts the picture for a
        // moment. Only the rendered picture moves: the lens is offset while the
        // camera draws and put straight back after, so Focus, Span, picking,
        // labels and the HUD's layout all keep the steady view.
        float shake, shakeClock;
        Vector3 tremor;
        internal Vector3 RenderOffset => tremor;
        bool shaken, surveying;
        internal bool Covered;
        int? fieldMask;
        static FieldCamera current;
        static bool hooked;

        internal void Detach()
        {
            if (current==this) current=null;
        }

        // Open over the local army’s yard, facing into the district.
        public FieldCamera(Camera lens, Battlefield map, int side = 1)
        {
            Lens = lens;
            this.map = map;
            (groundBottom,groundTop) = GroundRange(map);
            this.side = side > 0 ? 1 : -1;
            home = Skirmish.Home(map.Layout,side);
            bool urban=map.Layout.Id==District.Foundry;
            var hall=map.Structures.Find(s=>urban ? s.Tower && (s.Center-map.Size.Center).sqrMagnitude<65*65 :
                s.Model=="GrandBazaar")?.Center ?? map.Size.Center;
            marketHall=hall.World(map.Natural(hall)+(urban ? 11 : 2.4f));
            current = this;
            if (!hooked)
            {
                hooked = true;
                RenderPipelineManager.beginCameraRendering += Jolted;
                RenderPipelineManager.endCameraRendering += Steadied;
            }
            lens.orthographic = true;
            lens.nearClipPlane = .18f;
            lens.allowMSAA = true;
            Landscape.Sky(lens);
            SetOpening();
            Apply();
            watched = (Focus,pivot,Bearing,Span);
        }

        void SetOpening()
        {
            var forward=map.Size.Mirror(home)-home;
            Bearing = bearingGoal = Mathf.Atan2(forward.x,forward.y)*Mathf.Rad2Deg;
            Focus = goal = map.Size.Clamp(home+side*new Vector2(9,-.75f));
            Span = spanGoal = Opening;
            pivot = GroundHeight(Focus);
        }

        // Immediate: dragging the minimap and scripted camera cuts.
        public void Center(Vector2 at,bool fieldZoom=false)
        {
            StopMotion();
            sinceCommand = 0;
            if (fieldZoom) Span=spanGoal=Opening;
            Focus = goal = Bound(at);
            pivot = GroundHeight(Focus);
            Apply();
        }

        // A replay supplies the interpolated pose, including zoom, in one
        // step. The listener and particle detail follow this same lens.
        internal void Frame(Vector2 at,float span)
        {
            Span=Mathf.Clamp(span,Closest,Widest);
            Center(at);
        }

        // Follow the rendered marker. Steer eases focus and pivot together.
        public void Follow(Vector2 at)
        {
            overview = false;
            zoomAt = null;
            goal = BoundGoal(at);
            gliding = true;
            sinceCommand = 0;
        }

        public void Inspect(Vector2 at, bool person) => Glide(at,person ? 6.7f : 18);
        // Glide to a point at the present zoom.
        public void Look(Vector2 at) => Glide(at,spanGoal);
        // Zoom about the focus instead of the cursor (while following someone).
        public bool ZoomOnFocus;
        public void Frame(Vector2 at) => Glide(at,Opening);

        internal void FrameSelection(System.Collections.Generic.List<Group> groups)
        {
            // Fit the reported positions along the current screen axes, including at a rotated bearing.
            var right=Right;
            var north=North;
            var min=Vector2.positiveInfinity;
            var max=Vector2.negativeInfinity;
            foreach (var g in groups)
            {
                var point=new Vector2(Vector2.Dot(g.Position,right),Vector2.Dot(g.Position,north));
                min=Vector2.Min(min,point);
                max=Vector2.Max(max,point);
            }
            var center=(min+max)*.5f;
            var size=max-min;
            float span=Mathf.Max((size.x+16)/Aspect(),size.y+16);
            Glide(right*center.x+north*center.y,Mathf.Max(Opening,span*1.4f));
        }

        public void Overview()
        {
            StopMotion();
            overview = true;
            bearingGoal = 0;
            turning = true;
            goal = map.Size.Center;
            gliding = true;
            sinceCommand = 0;
        }

        internal void Glide(Vector2 at, float span)
        {
            StopMotion();
            sinceCommand = 0;
            spanGoal = Mathf.Clamp(span,Closest,Farthest(bearingGoal));
            goal = BoundGoal(at);
            gliding = true;
        }

        // Keep the approach in view through the first few zoom steps. The
        // subject sits just below centre in the field, centred again for
        // close inspection and the district map.
        static float MapBlend(float span) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(78,300,span));
        static float Pitch(float span) =>
            36 + Mathf.SmoothStep(0,3,Mathf.InverseLerp(6,28,span)) + 32*MapBlend(span);
        static float Lift(float span) =>
            span*.09f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(18,Opening,span))*(1-MapBlend(span));

        // The HUD covers the picture. Only the window can change its aspect.
        internal float Widest => Farthest(Bearing);
        (float bearing,float aspect,float span) fitted;

        float Farthest(float bearing)
        {
            float aspect=Aspect();
            if (fitted.bearing==bearing && fitted.aspect==aspect) return fitted.span;
            float b = bearing*Mathf.Deg2Rad, c = Mathf.Abs(Mathf.Cos(b)), s = Mathf.Abs(Mathf.Sin(b));
            // Fit the surveyed border as well, including in a narrow window.
            float width=map.Width+2*Battlefield.Border, height=map.Height+2*Battlefield.Border;
            float across = width*c+height*s;
            float depth = width*s+height*c;
            float span=Mathf.Max(across/aspect,depth*Mathf.Sin(71*Mathf.Deg2Rad))*1.2f;
            fitted=(bearing,aspect,span);
            return span;
        }

        float Aspect()
        {
            float aspect = Lens.aspect;
            if (aspect > .2f && aspect < 10) lastAspect = aspect;
            return lastAspect;
        }

        Vector2 Bound(Vector2 p) => map.Size.Clamp(p,-FocusSlack);
        Vector2 BoundGoal(Vector2 p) => map.Size.Clamp(p,-Slack(spanGoal));

        // A fixed glide goal or a stationary rider keeps the same five samples.
        // The natural grade keeps craters and footfalls from jolting the pivot.
        (Vector2 at,int revision,float height) groundSample=(default,-1,0);
        float GroundHeight(Vector2 p)
        {
            int revision=map.SurfaceRevision;
            if (groundSample.at.Equals(p) && groundSample.revision==revision) return groundSample.height;
            float Sample(float x,float y) => Mathf.Max(0,map.Natural(new Vector2(x,y)));
            float height=(Sample(p.x,p.y)+Sample(p.x+7,p.y)+Sample(p.x-7,p.y)+
                Sample(p.x,p.y+7)+Sample(p.x,p.y-7))/5;
            groundSample=(p,revision,height);
            return height;
        }

        void Apply()
        {
            // A broken number anywhere would freeze the view for good: go back to
            // the last picture that was fine, so the view doesn't jump.
            if (!(float.IsFinite(Focus.x) && float.IsFinite(Focus.y) && float.IsFinite(Span) && Span > 0 &&
                  float.IsFinite(pivot) && float.IsFinite(Bearing)))
            {
                Debug.LogWarning($"Camera recovered from an invalid state: focus {Focus}, span {Span}, pivot {pivot}, bearing {Bearing}");
                if (applied.span>0)
                {
                    Focus = goal = applied.focus;
                    Span = spanGoal = applied.span;
                    Bearing = bearingGoal = applied.bearing;
                    pivot = applied.pivot;
                }
                else SetOpening();
                StopMotion();
            }
            var pose = (Focus,pivot,Bearing,Span);
            if (applied.Equals(pose)) return;
            var rotation = Quaternion.Euler(Pitch(Span),Bearing,0);
            float distance = CameraDistance;
            if (Span != applied.span)
            {
                Lens.orthographicSize = Span*.5f;
                Lens.farClipPlane = Mathf.Max(470,distance+Span*.5f+32);
            }
            if (Span!=applied.span || Bearing!=applied.bearing)
                Landscape.Haze(Lens,rotation,distance,Span);
            Lens.transform.SetPositionAndRotation(Focus.World(pivot)+rotation*new Vector3(0,Lift(Span),-distance),rotation);
            applied = pose;
        }

        float CameraDistance => 53+Span*.62f;
        internal void RefreshHaze() => Landscape.Haze(Lens,Lens.transform.rotation,CameraDistance,Span);

        // Borrow the field lens for the logistics map. Normal visibility,
        // buildings and animated freight are rendered in the same pass.
        internal void SurveyShot(Vector2 center,float span,Quaternion? angle=null,float elevation=0)
        {
            surveying=true;
            AirCenter=angle.HasValue ? center : null;
            airSpan=span;
            var rotation=angle ?? Quaternion.Euler(90,0,0);
            float distance=53+span*.62f;
            Lens.orthographicSize=span*.5f;
            Lens.farClipPlane=Mathf.Max(470,distance+span*.5f+32);
            var position=angle.HasValue ? center.World(elevation)-rotation*Vector3.forward*distance : center.World(distance);
            Lens.transform.SetPositionAndRotation(position,rotation);
            Landscape.Haze(Lens,rotation,distance,span);
        }

        internal void EndSurveyShot()
        {
            if (!surveying) return;
            surveying=false;
            // A held map key must not steer the field or interrupt a Locate command.
            if (!AirCenter.HasValue) QuarantineInput();
            AirCenter=null;
            applied=default;
            RefitField();
        }

        // A wider window can reduce the maximum span while steering is suspended.
        internal void RefitField()
        {
            if (!gliding && Lens.aspect!=lastAspect && Lens.pixelWidth>=2 && Lens.pixelHeight>=2)
                Span=spanGoal=Mathf.Min(Span,Widest);
            Apply();
        }

        // The title shot borrows only the lens, never the player's steering state.
        public void TitleShot(float time)
        {
            float drift = Mathf.Sin(time*.095f);
            var rotation = Quaternion.Euler(30+2*drift,28+10*drift,0);
            Lens.orthographicSize = (map.Layout.Id==District.Foundry ? 24 : 13)+1.2f*Mathf.Sin(time*.12f);
            // Keep the district landmark beside the menu at any window width.
            var target = marketHall-rotation*Vector3.right*(Lens.orthographicSize*Lens.aspect*.34f);
            Lens.transform.SetPositionAndRotation(target-rotation*Vector3.forward*75,rotation);
            RenderSettings.fogColor = new Color(.85f,.77f,.61f);
            RenderSettings.fogStartDistance = 78;
            RenderSettings.fogEndDistance = 123;
        }

        public void EndTitleShot()
        {
            Landscape.Sky(Lens);
            // The title shot changed the lens without changing the steering pose.
            applied = default;
            Apply();
        }

        public void Shake(float strength)
        {
            // One impulse per frame. A burst cannot add up to a runaway pan.
            if (strength<=shake || Wide) return;
            shake=Mathf.Min(1,strength);
            shakeClock=0;
            Settle(0);
        }

        // A sharp lift and a softer rebound. The render hook removes the
        // offset before any order, label or cursor projection is evaluated.
        public void Settle(float dt)
        {
            if (Wide) shake=0;
            if (shake<=0) { tremor=Vector3.zero; return; }
            shakeClock+=dt;
            shake=Mathf.Max(0,shake-2.3f*dt);
            var lens=Lens.transform;
            float reach=shake*(.42f+.58f*shake)*Span*.016f*(1-Wideness);
            float t=shakeClock;
            tremor=(lens.up*Mathf.Cos(42*t)+lens.right*(.43f*Mathf.Sin(63*t+.7f)))*reach;
        }

        static void Jolted(ScriptableRenderContext context,Camera camera)
        {
            var rig = current;
            if (rig == null || camera != rig.Lens) return;
            // The district covers the lens. Keep reports and audio running, and
            // leave the HUD camera and the next frame's detail layers untouched.
            if (rig.Covered)
            {
                rig.fieldMask ??= camera.cullingMask;
                camera.cullingMask=0;
                return;
            }
            if (rig.surveying || rig.shaken || rig.tremor == Vector3.zero) return;
            camera.transform.position += rig.tremor;
            rig.shaken = true;
        }

        static void Steadied(ScriptableRenderContext context,Camera camera)
        {
            var rig = current;
            if (rig == null || camera != rig.Lens) return;
            if (rig.fieldMask is int mask)
            {
                camera.cullingMask=mask;
                rig.fieldMask=null;
            }
            if (!rig.shaken) return;
            camera.transform.position -= rig.tremor;
            rig.shaken = false;
        }

        // Invert the orthographic projection at the picked height. This keeps
        // the same bank under a drag or zoom across pitch changes without
        // moving the lens and updating haze twice in the same frame.
        Vector2 HeldFocus(Vector2 screen)
        {
            var uv = Lens.ScreenToViewportPoint(screen);
            float pitch = Pitch(Span)*Mathf.Deg2Rad;
            float across = (uv.x-.5f)*Span*Aspect();
            float along = ((uv.y-.5f)*Span+Lift(Span)-(held.y-pivot)*Mathf.Cos(pitch))/Mathf.Sin(pitch);
            return held.Ground()-Right*across-North*along;
        }

        // Cuts change the earth and a lost or replaced deck changes the first hit.
        struct Probe
        {
            public Vector3 Origin, Direction, Point;
            public int Revision;
        }
        Probe pointer;
        readonly Probe[] corners = new Probe[4];

        Vector3 Sample(Ray ray, ref Probe probe)
        {
            if (probe.Revision!=map.GroundVersion ||
                !probe.Origin.Equals(ray.origin) || !probe.Direction.Equals(ray.direction))
                probe = new Probe { Origin=ray.origin, Direction=ray.direction,
                    Revision=map.GroundVersion, Point=GroundPoint(ray) };
            return probe.Point;
        }

        Vector3 PointerPoint(Vector2 screen) => Sample(Lens.ScreenPointToRay(screen),ref pointer);
        public Vector2 Intersect(Vector2 screen) => PointerPoint(screen).Ground();
        public Vector2 ViewCorner(Vector2 uv)
        {
            int index = (uv.x > .5f ? 1 : 0) + (uv.y > .5f ? 2 : 0);
            return Sample(Lens.ViewportPointToRay(uv),ref corners[index]).Ground();
        }

        // Bed interpolates the loaded survey. Get the
        // extremes in world units from Bed itself. A full cut is deeper than
        // the spoil it raises, so one margin covers both, even after digging.
        static (float bottom,float top) GroundRange(Battlefield map)
        {
            var levels = map.Layout.levels;
            int low = 0, high = 0;
            for (int i=1;i<levels.Length;i++)
            {
                if (levels[i]<levels[low]) low=i;
                if (levels[i]>levels[high]) high=i;
            }
            int stride = map.Width+1;
            float Bed(int i) => map.Bed(new Vector2(i%stride,i/stride));
            float depth = -Battlefield.Deformation(Battlefield.TrenchFloor);
            return (Mathf.Min(Bed(low),Battlefield.DeckHeight)-depth,
                    Mathf.Max(Bed(high),Battlefield.DeckHeight)+depth);
        }

        // Visit the edges of each intersected survey cell in order. Even a
        // short uniform step can jump clean over the lip of a steep bank.
        Vector3 GroundPoint(Ray ray)
        {
            var dir = ray.direction;
            if (dir.y>=0 || ray.origin.y<=groundBottom) return ray.origin;
            float near = Mathf.Max(0,(groundTop-ray.origin.y)/dir.y);
            float far = Mathf.Min((groundBottom-ray.origin.y)/dir.y,Lens.farClipPlane-Lens.nearClipPlane);
            if (near>=far) return ray.GetPoint(far);
            float cell = map.GroundVersion==0 ? 1 : .5f;
            (float next,float step) Edge(float at,float speed)
            {
                if (speed==0) return (float.PositiveInfinity,float.PositiveInfinity);
                float grid = at/cell;
                float edge = speed>0 ? Mathf.Floor(grid)+1 : Mathf.Ceil(grid)-1;
                return (near+(edge-grid)*cell/speed,cell/Mathf.Abs(speed));
            }
            var start = ray.GetPoint(near);
            var x = Edge(start.x,dir.x);
            var z = Edge(start.z,dir.z);
            float before = near, gap = Clearance(ray,near);
            if (gap<=0) return start;
            while (before<far)
            {
                float t = Mathf.Min(far,Mathf.Min(x.next,z.next));
                if (t==x.next) x.next+=x.step;
                if (t==z.next) z.next+=z.step;
                float end = Clearance(ray,t);
                if (end>0)
                {
                    // Over a bilinear cell the gap is quadratic. A diagonal
                    // can touch ground between two clear edges. Test its
                    // minimum against the real surface, including any cuts.
                    float mid = (before+t)*.5f;
                    float middle = Clearance(ray,mid);
                    float bend = 2*(gap+end-2*middle);
                    if (middle>0 && bend>Mathf.Abs(gap-end))
                    {
                        mid+=(t-before)*.5f*(gap-end)/bend;
                        middle=Clearance(ray,mid);
                    }
                    if (middle>0) { before=t; gap=end; continue; }
                    t=mid;
                }
                // Stop when the two ray distances are adjacent floats.
                while (true)
                {
                    float mid = (before+t)*.5f;
                    if (!(before<mid && mid<t)) return ray.GetPoint(t);
                    if (Clearance(ray,mid)>0) before = mid; else t = mid;
                }
            }
            return ray.GetPoint(far);
        }

        float Clearance(Ray ray, float t)
        {
            var p = ray.GetPoint(t);
            return p.y-map.GroundHeight(p.Ground());
        }

        // Focus moved to another window and back: drop any momentum, drag or
        // glide, and ignore keys held across the switch until they are pressed
        // again, so the view never sets off on its own.
        public void Halt()
        {
            CancelNavigation();
            QuarantineInput();
        }

        void QuarantineInput()
        {
            heldAtHalt.Clear();
            Quarantine(Keyboard.current,true);
            gestureAnchored = false;
            quietUntil = Time.unscaledTime+.25f;
        }

        // Keys that read held now count again only once released or pressed anew.
        void Quarantine(Keyboard keyboard, bool modifiers)
        {
            if (keyboard == null) return;
            foreach (var key in navigationKeys)
                if ((modifiers || key is not (Key.LeftShift or Key.RightShift)) && keyboard[key].isPressed)
                    heldAtHalt.Add(key);
        }

        // A minimap click or recenter is not a focus loss. A held direction
        // must still take over on the next frame, without another key-down.
        public void CancelNavigation()
        {
            StopMotion();
            Steered = ManuallyZoomed = false;
        }

        void StopMotion()
        {
            Grabbing = false;
            goal = Focus;
            gliding = turning = overview = false;
            spanGoal = Span;
            bearingGoal = Bearing;
            zoomAt = null;
        }

        static readonly Key[] navigationKeys = {Key.W,Key.A,Key.S,Key.D,Key.UpArrow,Key.DownArrow,
            Key.LeftArrow,Key.RightArrow,Key.Q,Key.E,Key.Equals,Key.Minus,Key.NumpadPlus,
            Key.NumpadMinus,Key.LeftShift,Key.RightShift};
        readonly System.Collections.Generic.HashSet<Key> heldAtHalt = new();

        // Read the live level, not a remembered key-down. Only quarantine
        // buttons actually held across a modal or focus change.
        int Held(Keyboard key, Key name)
        {
            var control = key[name];
            bool pressed = control.isPressed;
            if (heldAtHalt.Count == 0) return pressed ? 1 : 0;
            if (!pressed || control.wasPressedThisFrame) heldAtHalt.Remove(name);
            return pressed && !heldAtHalt.Contains(name) ? 1 : 0;
        }

        // A shortcut can own the wheel even on a frame when steering is suspended.
        internal CameraInput ReadWheel(Mouse mouse,float dt,bool overPanel)
        {
            var input = new CameraInput { Pointer = mouse?.position.ReadValue() ?? Vector2.zero };
            AppliedWheel = 0;
            PanelWheel = 0;
            Wheel = WheelKind.None;
            if (mouse != null)
            {
                // The player's scroll direction setting applies before anything reads the wheel.
                float wheel = mouse.scroll.ReadValue().y * (ReverseWheel ? -1 : 1);
                // A new gesture: after a pause, a reversal, a wheel notch, or fingers
                // back on the pad while a tail still runs.
                bool wasTail = falling >= TailAfter;
                bool reversed = wheel*previousWheel < 0;
                if (previousWheel == 0 || Mathf.Abs(previousWheel) >= 1 || reversed)
                    gestureAnchored = false;
                // Every sample is classified, swallowed ones too, so a tail that
                // outlasts a window switch or a panel is known as one when it lands.
                var kind = Classify(ref wheel,dt);
                if (kind == WheelKind.Deliberate && (wasTail || reversed))
                {
                    gestureAnchored = false;
                    quietUntil = 0;
                }
                if (wheel != 0 && overPanel)
                {
                    PanelWheel=wheel;
                    gestureAnchored = false;
                    quietUntil = Time.unscaledTime+GestureGap;
                    kind = WheelKind.Swallowed;
                }
                else if (wheel != 0 && (Time.unscaledTime >= quietUntil || Mathf.Abs(wheel) >= 1))
                {
                    input.Wheel = wheel;
                    input.Tail = kind == WheelKind.Tail;
                    // One smooth scroll gesture, momentum included, zooms about the
                    // point where it first zoomed: a cursor moved mid-gesture (a Magic
                    // Mouse slid while its momentum runs) never turns the zoom into a
                    // pan. Each mouse wheel notch zooms about the cursor where it is.
                    if (!gestureAnchored || Mathf.Abs(wheel) >= 1) gestureAt = input.Pointer;
                    gestureAnchored = true;
                    input.WheelAt = gestureAt;
                }
                else if (wheel != 0) kind = WheelKind.Swallowed;
                Wheel = kind;
            }
            return input;
        }

        // overPanel: the cursor is on the HUD, where the wheel never zooms.
        // pointerBusy: the left button is drawing a box, a line or a minimap
        // drag, so no camera drag may start; the wheel still zooms.
        public CameraInput Update(float dt, bool overPanel, bool pointerBusy, bool survey=false)
        {
            if (!survey) EndSurveyShot();
            var key = Keyboard.current;
            var mouse = Mouse.current;
            var input = ReadWheel(mouse,dt,overPanel);
            if (key != null)
            {
                // macOS may not deliver a key's release while Command is down,
                // so a key let go during a Command chord could read as held for
                // good and pan forever. When Command comes up, keys that still
                // read held wait for a fresh press.
                if (key.leftMetaKey.wasReleasedThisFrame || key.rightMetaKey.wasReleasedThisFrame)
                    Quarantine(key,false);
                // Every key is read every frame, so none misses its press.
                int right = Held(key,Key.D) | Held(key,Key.RightArrow), left = Held(key,Key.A) | Held(key,Key.LeftArrow);
                int up = Held(key,Key.W) | Held(key,Key.UpArrow), down = Held(key,Key.S) | Held(key,Key.DownArrow);
                if (SpinLocked)
                {
                    if (key.eKey.isPressed) heldAtHalt.Add(Key.E); else heldAtHalt.Remove(Key.E);
                    if (key.qKey.isPressed) heldAtHalt.Add(Key.Q); else heldAtHalt.Remove(Key.Q);
                }
                else input.Spin = Held(key,Key.E)-Held(key,Key.Q);
                int closer = Held(key,Key.Equals) | Held(key,Key.NumpadPlus);
                int farther = Held(key,Key.Minus) | Held(key,Key.NumpadMinus);
                input.Pan = new Vector2(right-left,up-down);
                input.KeyZoom = closer-farther;
                input.Fast = (Held(key,Key.LeftShift) | Held(key,Key.RightShift)) != 0;
            }
            else heldAtHalt.Clear();
            if (mouse != null)
            {
                if (!Grabbing)
                    optionDrag = !mouse.middleButton.wasPressedThisFrame && key != null && key.altKey.isPressed;
                var button = optionDrag ? mouse.leftButton : mouse.middleButton;
                input.Grab = !overPanel && button.isPressed && (!optionDrag || key!=null && key.altKey.isPressed) &&
                    (Grabbing || (!pointerBusy && button.wasPressedThisFrame));
                // A stuck mouse button cannot block keyboard takeover.
                if (input.Pan!=Vector2.zero || input.Spin!=0) input.Grab=false;
            }
            if (survey)
            {
                // The overhead map owns navigation until it closes.
                CancelNavigation();
            }
            else Steer(dt,input);
            return input;
        }

        // macOS keeps sending scroll for up to a second or two after the fingers
        // leave a trackpad or Magic Mouse, and Unity's input carries no gesture
        // phase. That momentum decays smoothly; fingers never do. Six falling
        // samples in a row in one direction mark a tail. The tail finishes the
        // zoom it belongs to, fading out over 0.15 s, and never
        // starts or extends one: a rise, a reversal, a mouse notch or a pause in
        // the stream makes the next scroll deliberate again. Slow deliberate
        // scrolling (steady or uneven small steps) never reads as a tail.
        const int TailAfter = 6;
        const float TailFade = .15f, GestureGap = .12f;
        float previousWheel, wheelIdle, tailFor;
        int falling, steady;
        Vector2 gestureAt;
        bool gestureAnchored;

        public WheelKind Classify(ref float wheel, float dt)
        {
            float size = Mathf.Abs(wheel);
            if (size < .005f)
            {
                wheel = 0;
                // The fade runs on the clock: tail events may come every other frame.
                if (falling >= TailAfter) tailFor += dt;
                if ((wheelIdle += dt) > GestureGap) { falling = steady = 0; previousWheel = 0; }
                return WheelKind.None;
            }
            wheelIdle = 0;
            float before = Mathf.Abs(previousWheel);
            bool sameWay = previousWheel != 0 && Mathf.Sign(wheel) == Mathf.Sign(previousWheel);
            if (size >= 1 || !sameWay || size > before*1.02f) falling = steady = 0;
            else if (size < before*.995f)
            {
                steady = 0;
                if (falling < TailAfter) ++falling;
            }
            // A couple of equal samples can be rounding in the inertial
            // stream. Sustained even input is a fresh scroll, even if slow.
            else if (falling > 0 && ++steady >= 3) falling = steady = 0;
            previousWheel = wheel;
            if (falling < TailAfter) { tailFor = 0; return WheelKind.Deliberate; }
            tailFor += dt;
            wheel *= Mathf.Clamp01(1-tailFor/TailFade);
            return WheelKind.Tail;
        }

        public void Steer(float dt, CameraInput input)
        {
            Steered = ManuallyZoomed = false;
            AppliedWheel = 0;
            if (!(dt > 0)) return;
            // No picture (a minimised window, a full-screen transition): every
            // ray through the screen is undefined, so nothing can be held.
            if (Lens.pixelWidth < 2 || Lens.pixelHeight < 2)
            {
                Grabbing = false;
                zoomAt = null;
                return;
            }
            // A held key sampled after a stall says nothing about how long
            // it was down during the stall. Never replay that missing time.
            dt = Mathf.Min(dt,1f/20);
            // A trackpad sends small steps, smaller still on a 120 Hz display:
            // only a step too small to see is noise. A cut-off per frame
            // dropped slow scrolling entirely at high frame rates.
            input.Wheel = Mathf.Abs(input.Wheel) >= .005f ? Mathf.Clamp(input.Wheel,-3,3) : 0;
            if (!(float.IsFinite(input.Pointer.x) && float.IsFinite(input.Pointer.y)))
            {
                input.Pointer = Lens.pixelRect.center;
                input.Grab = false;
            }
            if (SpinLocked || input.Grab) input.Spin = 0;
            if (input.Grab) input.Pan = Vector2.zero;
            Steered = input.Pan != Vector2.zero || input.Spin != 0 || input.Grab;
            if (input.Tail && (gliding || turning || Steered || input.KeyZoom != 0))
            {
                tailFor = TailFade;
                input.Wheel = 0;
            }
            AppliedWheel = input.Wheel;
            bool zoom = input.Wheel != 0 || input.KeyZoom != 0;
            // A momentum tail is the end of a gesture already made, not new input.
            bool manualZoom = (input.Wheel != 0 && !input.Tail) || input.KeyZoom != 0;
            sawInput |= manualZoom || Steered;
            if ((Steered || (zoom && !ZoomOnFocus)) && (gliding || turning))
                StopMotion();
            if (Steered || zoom) overview = false;
            if (Steered || ZoomOnFocus || input.KeyZoom != 0) zoomAt = null;
            if (input.Grab && !Grabbing)
                held = PointerPoint(input.Pointer);
            var wheelAt = input.WheelAt ?? input.Pointer;
            if (!float.IsFinite(wheelAt.x) || !float.IsFinite(wheelAt.y)) wheelAt = input.Pointer;
            if (input.Wheel != 0 && !Steered && !ZoomOnFocus && zoomAt != wheelAt)
            {
                zoomAt = wheelAt;
                held = PointerPoint(wheelAt);
            }

            if (turning)
            {
                Bearing = Mathf.LerpAngle(Bearing,bearingGoal,1-Mathf.Exp(-12*dt));
                if (Mathf.Abs(Mathf.DeltaAngle(Bearing,bearingGoal)) < .01f)
                {
                    Bearing = bearingGoal;
                    turning = false;
                }
            }
            else if (input.Spin != 0)
                Bearing = bearingGoal = Mathf.Repeat(Bearing+input.Spin*76*TurnSpeed*dt,360);

            if (zoom) spanGoal = Span*Mathf.Exp((-.18f*input.Wheel-2.4f*input.KeyZoom*dt)*ZoomSpeed);
            // The window can resize even while steering is idle.
            float limit = Farthest(bearingGoal);
            spanGoal = overview ? limit : Mathf.Clamp(spanGoal,Closest,limit);
            bool resizing = Span != spanGoal;
            ManuallyZoomed = manualZoom && resizing;
            // Manual input is applied entirely this frame. Only deliberate
            // camera commands interpolate across frames.
            Span = zoom || !gliding ? spanGoal : Mathf.Lerp(Span,spanGoal,1-Mathf.Exp(-25*dt));
            if (Mathf.Abs(spanGoal-Span) <= .002f) Span = spanGoal;

            if (gliding)
            {
                // Return to the saved edge position even when starting at close zoom.
                if (resizing) goal=BoundGoal(goal);
                // Interpolate both coordinates toward one fixed destination.
                // Sampling relief at each intermediate point fed height changes
                // back into the path, even after a command had almost settled.
                float t = 1-Mathf.Exp(-23*dt), height = GroundHeight(goal);
                Focus = Vector2.Lerp(Focus,goal,t);
                pivot = Mathf.Lerp(pivot,height,t);
                if ((Focus-goal).sqrMagnitude < 1e-6f && Mathf.Abs(height-pivot) < .001f)
                {
                    Focus = goal;
                    pivot = height;
                    gliding = resizing || turning;
                }
            }
            else if (input.Pan != Vector2.zero)
                Pan(dt,input);
            if (resizing) Focus=Bound(Focus);

            bool dragging = input.Grab && Grabbing && input.Pointer != lastPointer;
            if (dragging || (resizing && (input.Grab || zoomAt.HasValue)))
            {
                pivot = Mathf.Lerp(pivot,GroundHeight(Focus),1-Mathf.Exp(-3*dt));
                var desired = HeldFocus(input.Grab ? input.Pointer : zoomAt.Value);
                Focus = Bound(desired);
                // Discard overshoot so reversing a drag at an edge responds
                // immediately, without dragging back through the dead travel.
                held += (Focus-desired).World(0);
            }
            // Consecutive samples about one pixel must hold the same world
            // point, even if moving the lens reveals a nearer hillside.
            if (Span == spanGoal && input.Wheel == 0) zoomAt = null;
            Grabbing = input.Grab;
            lastPointer = input.Pointer;
            Apply();
        }

        // Watchdog, run once a frame by the game. It writes one line to the
        // player's log, with the camera's state, the first time the view moves
        // for over a second with no input and no command, or the player steers
        // (keys or wheel) in a focused window for over a second and the camera
        // receives none of it. ready: the window has focus and no menu is up.
        bool sawInput, reportedDrift, reportedIgnored;
        float sinceCommand, drift, ignored, sinceIgnored;
        (Vector2, float, float, float) watched;
        public string Alarm { get; private set; }

        public void Watch(float dt, bool ready, bool overPanel)
        {
            // One long frame (loading, a stall) never counts as a second on its own.
            dt = Mathf.Min(dt,.1f);
            var pose = (Focus,pivot,Bearing,Span);
            bool moved = !pose.Equals(watched);
            watched = pose;
            sinceCommand += dt;
            // A command glides for well under a second; following repeats its command every frame.
            drift = moved && !sawInput && sinceCommand > 1.5f ? drift+dt : 0;
            if (sawInput || !ready) ignored = 0;
            else if (Intent(overPanel)) { ignored += dt; sinceIgnored = 0; }
            else if ((sinceIgnored += dt) > .5f) ignored = 0;
            sawInput = false;
            if (drift > 1 && !reportedDrift)
            {
                reportedDrift = true;
                Report("moved for 1 s with no input or command");
            }
            if (ignored > 1 && !reportedIgnored)
            {
                reportedIgnored = true;
                Report("ignored 1 s of keys or wheel in a focused window");
            }
        }

        // What the devices say the player is doing, before any gating.
        bool Intent(bool overPanel)
        {
            var key = Keyboard.current;
            if (key != null)
                foreach (var name in navigationKeys)
                    if (name is not (Key.LeftShift or Key.RightShift) && !(SpinLocked && name is Key.Q or Key.E) && key[name].isPressed)
                        return true;
            var mouse = Mouse.current;
            return mouse != null && !overPanel && Mathf.Abs(mouse.scroll.ReadValue().y) >= .005f;
        }

        void Report(string what)
        {
            var pressed = new System.Collections.Generic.List<Key>();
            var key = Keyboard.current;
            if (key != null)
                foreach (var name in navigationKeys)
                    if (key[name].isPressed) pressed.Add(name);
            Alarm = what;
            Debug.LogWarning($"Camera watchdog: {what} at {Time.realtimeSinceStartup:F1} s; focus {Focus}, span {Span:F2}, " +
                $"bearing {Bearing:F1}, pivot {pivot:F2}, gliding {gliding}, turning {turning}, grabbing {Grabbing}, " +
                $"zoom anchor {zoomAt}, spin locked {SpinLocked}, zoom on focus {ZoomOnFocus}, " +
                $"quiet {Mathf.Max(0,quietUntil-Time.unscaledTime):F2} s, keys down [{string.Join(",",pressed)}], " +
                $"waiting for a fresh press [{string.Join(",",heldAtHalt)}], lens {Lens.pixelWidth}x{Lens.pixelHeight}, " +
                $"window focused {Application.isFocused}");
        }

        void Pan(float dt, CameraInput input)
        {
            // Screen-space velocity stays the same sideways, forward and
            // diagonally even when viewing the ground at a shallow angle.
            float pitch = Pitch(Span)*Mathf.Deg2Rad;
            var pan = Vector2.ClampMagnitude(input.Pan,1);
            var heading = Right*pan.x+North*(pan.y/Mathf.Sin(pitch));
            var moved = Focus+heading*((Span*1.12f+5)*(input.Fast ? ShiftBoost : 1)*PanSpeed*dt);
            float next = Mathf.Lerp(pivot,GroundHeight(moved),1-Mathf.Exp(-3*dt));
            // Compensate lift along the line of sight only while moving.
            var desired = moved-North*((next-pivot)/Mathf.Tan(pitch));
            Focus = Bound(desired);
            pivot = next;
        }
    }
}
