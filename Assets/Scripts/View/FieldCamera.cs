using UnityEngine;
using UnityEngine.InputSystem;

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
    }

    // The camera only moves when the player moves it or a command asks it to.
    // Commands glide; any player input takes over at once. The pivot eases to
    // the local ground height, and each change slides the look-at point along
    // the line of sight, so the picture itself never moves on its own.
    public sealed class FieldCamera
    {
        public Camera Lens { get; }
        public Vector2 Focus { get; private set; }
        public float Span { get; private set; } = Opening;
        // Share of the screen's width the HUD sidebar covers on the right: the
        // view centres on the open field to its left.
        public float Inset { get; set; }
        // Q and E belong to the build tool while a building is being placed.
        public bool SpinLocked { get; set; }
        float Shift => Inset*Span*Lens.aspect*.5f;
        public float Bearing { get; private set; } = 27;
        public bool Wide => Span >= 60;
        // 0 up close, 1 from the field view outwards: the HUD cross-fades
        // unit labels into counters over this band instead of switching at once.
        public float Wideness => Mathf.SmoothStep(0,1,Mathf.InverseLerp(46,62,Span));
        public bool Grabbing { get; private set; }
        // True on a frame in which the player panned, dragged or rotated the view.
        public bool Steered { get; private set; }
        public Vector2 Right => new Vector2(Mathf.Cos(Bearing*Mathf.Deg2Rad),-Mathf.Sin(Bearing*Mathf.Deg2Rad));
        public Vector2 North => new Vector2(Mathf.Sin(Bearing*Mathf.Deg2Rad),Mathf.Cos(Bearing*Mathf.Deg2Rad));

        const float Opening = 39, Closest = 4.3f;
        readonly Battlefield map;
        Vector2 goal, velocity, grabbed;
        float spanGoal = Opening, bearingGoal = 27, spin, pivot;
        Vector2? zoomAt;
        bool gliding;

        public FieldCamera(Camera lens, Battlefield map)
        {
            Lens = lens;
            this.map = map;
            lens.orthographic = true;
            lens.nearClipPlane = .18f;
            lens.farClipPlane = 470;
            lens.allowMSAA = true;
            Landscape.Sky(lens);
            Focus = goal = Battlefield.Clamp(map.Layout.home+new Vector2(9,-.75f));
            pivot = GroundHeight(Focus);
            Apply();
        }

        // Immediate: dragging the minimap, following a target, scripted checks.
        public void Center(Vector2 at)
        {
            Focus = goal = Bound(at);
            zoomAt = null;
            Apply();
        }

        // Smoothly keep a moving target in view until the player steers away.
        public void Follow(Vector2 at)
        {
            goal = Bound(at);
            gliding = true;
        }

        public void Inspect(Vector2 at, bool person) => Glide(at,person ? 6.7f : 18);
        // Glide to a point at the present zoom.
        public void Look(Vector2 at) => Glide(at,spanGoal);
        // Zoom about the focus instead of the cursor (while following someone).
        public bool ZoomOnFocus;
        public void Frame(Vector2 at) => Glide(at,Opening);

        public void Overview()
        {
            bearingGoal = 0;
            Glide(new Vector2(Battlefield.Width,Battlefield.Height)*.5f,Farthest(0));
        }

        void Glide(Vector2 at, float span)
        {
            goal = Bound(at);
            gliding = true;
            spanGoal = Mathf.Clamp(span,Closest,Farthest(bearingGoal));
            zoomAt = null;
        }

        // Pitch rises as the view widens, so the field reads as a chart from afar.
        static float Pitch(float span) =>
            50 - 14*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(6,26,span))) +
            Mathf.SmoothStep(0,21,Mathf.InverseLerp(57,186,span));

        // Wide enough to show the whole district at any bearing, with room for the HUD.
        float Farthest(float bearing)
        {
            float b = bearing*Mathf.Deg2Rad, c = Mathf.Abs(Mathf.Cos(b)), s = Mathf.Abs(Mathf.Sin(b));
            float across = Battlefield.Width*c+Battlefield.Height*s;
            float depth = Battlefield.Width*s+Battlefield.Height*c;
            return Mathf.Max(across/Mathf.Max(.6f,Lens.aspect*(1-Inset)),depth*Mathf.Sin(71*Mathf.Deg2Rad))*1.2f;
        }

        static Vector2 Bound(Vector2 p) =>
            new Vector2(Mathf.Clamp(p.x,0,Battlefield.Width),Mathf.Clamp(p.y,0,Battlefield.Height));

        // Average height around the focus, water surface included.
        float GroundHeight(Vector2 p)
        {
            float sum = 0;
            for (int i = 0; i < 5; ++i)
            {
                var q = p + (i == 0 ? Vector2.zero : new Vector2(i == 1 ? 7 : i == 2 ? -7 : 0,i == 3 ? 7 : i == 4 ? -7 : 0));
                sum += Mathf.Max(0,map.Natural(q));
            }
            return sum/5;
        }

        void Apply()
        {
            var rotation = Quaternion.Euler(Pitch(Span),Bearing,0);
            float distance = 53+Span*.62f;
            Lens.orthographicSize = Span*.5f;
            Lens.transform.SetPositionAndRotation(Focus.World(pivot)+rotation*Vector3.right*Shift-rotation*Vector3.forward*distance,rotation);
            RenderSettings.fogStartDistance = distance+Span*.29f;
            RenderSettings.fogEndDistance = distance+Span*3.25f;
        }

        // A screen point on the camera's pivot plane: exact, linear and free of
        // terrain noise, so zooming and dragging keep the ground under the cursor.
        Vector2 PlanePoint(Vector2 screen)
        {
            var ray = Lens.ScreenPointToRay(screen);
            float dy = Mathf.Min(-1e-4f,ray.direction.y);
            return ray.GetPoint((pivot-ray.origin.y)/dy).Ground();
        }

        public Vector2 Intersect(Vector2 screen) => GroundPoint(Lens.ScreenPointToRay(screen));
        public Vector2 ViewCorner(Vector2 uv) => GroundPoint(Lens.ViewportPointToRay(uv));

        // March the ray from above the highest ground to below the lowest, then
        // bisect the crossing. Fixed-point iteration oscillated on steep banks.
        Vector2 GroundPoint(Ray ray)
        {
            const float top = 10.5f, bottom = -3.5f;
            float dy = Mathf.Min(-1e-4f,ray.direction.y);
            float near = (top-ray.origin.y)/dy, far = (bottom-ray.origin.y)/dy;
            float before = near;
            for (int i = 1; i <= 24; ++i)
            {
                float t = Mathf.Lerp(near,far,i/24f);
                if (Above(ray,t)) { before = t; continue; }
                for (int k = 0; k < 8; ++k)
                {
                    float mid = (before+t)*.5f;
                    if (Above(ray,mid)) before = mid; else t = mid;
                }
                return ray.GetPoint(t).Ground();
            }
            return ray.GetPoint(far).Ground();
        }

        bool Above(Ray ray, float t)
        {
            var p = ray.GetPoint(t);
            return p.y > map.Elevation(p.Ground());
        }

        // Focus moved to another window and back: drop any momentum, drag or
        // glide, and ignore keys held across the switch until they are pressed
        // again, so the view never sets off on its own.
        public void Halt()
        {
            velocity = Vector2.zero;
            spin = 0;
            Grabbing = false;
            goal = Focus;
            gliding = false;
            spanGoal = Span;
            bearingGoal = Bearing;
            zoomAt = null;
            armed.Clear();
        }

        readonly System.Collections.Generic.HashSet<Key> armed = new System.Collections.Generic.HashSet<Key>();

        // A key counts as held only after a press this game has seen.
        int Held(Keyboard key, Key name)
        {
            var control = key[name];
            if (control.wasPressedThisFrame) armed.Add(name);
            else if (!control.isPressed) armed.Remove(name);
            return control.isPressed && armed.Contains(name) ? 1 : 0;
        }

        public void Update(float dt, bool overUI)
        {
            var key = Keyboard.current;
            var mouse = Mouse.current;
            var input = new CameraInput { Pointer = mouse?.position.ReadValue() ?? Vector2.zero };
            if (key != null)
            {
                // Every key is read every frame, so none misses its press.
                int right = Held(key,Key.D) | Held(key,Key.RightArrow), left = Held(key,Key.A) | Held(key,Key.LeftArrow);
                int up = Held(key,Key.W) | Held(key,Key.UpArrow), down = Held(key,Key.S) | Held(key,Key.DownArrow);
                int clockwise = Held(key,Key.E), anticlockwise = Held(key,Key.Q);
                int closer = Held(key,Key.Equals), farther = Held(key,Key.Minus);
                input.Pan = new Vector2(right-left,up-down);
                if (!SpinLocked) input.Spin = clockwise-anticlockwise;
                input.KeyZoom = closer-farther;
                input.Fast = key.shiftKey.isPressed;
            }
            if (mouse != null)
            {
                // The input system reports one notch as 1. Tiny trailing values
                // from trackpad momentum are ignored so the view settles.
                float wheel = overUI ? 0 : mouse.scroll.ReadValue().y;
                input.Wheel = Mathf.Abs(wheel) < .03f ? 0 : Mathf.Clamp(wheel,-3,3);
                bool alt = key != null && key.altKey.isPressed;
                bool start = !overUI && (mouse.middleButton.wasPressedThisFrame || (alt && mouse.leftButton.wasPressedThisFrame));
                input.Grab = start || (Grabbing && (mouse.middleButton.isPressed || mouse.leftButton.isPressed));
            }
            Steer(dt,input);
        }

        public void Steer(float dt, CameraInput input)
        {
            Steered = input.Pan != Vector2.zero || input.Spin != 0 || input.Grab;
            if (Steered)
            {
                goal = Focus;
                gliding = false;
            }

            bearingGoal += (spin = Mathf.Lerp(spin,input.Spin*76,1-Mathf.Exp(-18*dt)))*dt;
            Bearing = Mathf.Abs(Mathf.DeltaAngle(Bearing,bearingGoal)) < .01f ? bearingGoal :
                Mathf.LerpAngle(Bearing,bearingGoal,1-Mathf.Exp(-12*dt));

            if (input.Wheel != 0 || input.KeyZoom != 0)
            {
                spanGoal *= Mathf.Exp(-.18f*input.Wheel-1.66f*input.KeyZoom*dt);
                zoomAt = ZoomOnFocus ? null : input.Wheel != 0 ? input.Pointer : new Vector2(Lens.pixelWidth,Lens.pixelHeight)*.5f;
            }
            spanGoal = Mathf.Clamp(spanGoal,Closest,Farthest(Bearing));
            if (Mathf.Abs(spanGoal-Span) > .002f)
            {
                Vector2? anchor = zoomAt.HasValue ? PlanePoint(zoomAt.Value) : null;
                Span = Mathf.Lerp(Span,spanGoal,1-Mathf.Exp(-16*dt));
                if (Mathf.Abs(spanGoal-Span) <= .002f) Span = spanGoal;
                Apply();
                if (anchor.HasValue)
                {
                    var shift = anchor.Value-PlanePoint(zoomAt.Value);
                    Focus += shift;
                    goal += shift;
                }
            }
            else zoomAt = null;

            var heading = Vector2.ClampMagnitude(Right*input.Pan.x+North*input.Pan.y,1);
            velocity = Vector2.Lerp(velocity,heading*((Span*.95f+5)*(input.Fast ? 1.74f : 1)),1-Mathf.Exp(-21*dt));
            if (velocity.sqrMagnitude < 1e-4f) velocity = Vector2.zero;
            Focus += velocity*dt;
            goal += velocity*dt;

            if (input.Grab)
            {
                if (!Grabbing) grabbed = PlanePoint(input.Pointer);
                else
                {
                    Focus += grabbed-PlanePoint(input.Pointer);
                    goal = Focus;
                }
            }
            Grabbing = input.Grab;

            goal = Bound(goal);
            Focus = (Focus-goal).sqrMagnitude < 1e-4f ? goal : Vector2.Lerp(Focus,goal,1-Mathf.Exp(-10*dt));
            Focus = Bound(Focus);
            if (gliding && Focus == goal && Span == spanGoal) gliding = false;
            float height = GroundHeight(Focus);
            float next = Mathf.Abs(height-pivot) < .002f ? height : Mathf.Lerp(pivot,height,1-Mathf.Exp(-3*dt));
            if (next != pivot)
            {
                // Moving the look-at point along the line of sight leaves an
                // orthographic picture exactly where it was.
                var slide = North*((next-pivot)/Mathf.Tan(Pitch(Span)*Mathf.Deg2Rad));
                Focus -= slide;
                if (!gliding) goal -= slide;
                pivot = next;
            }
            Apply();
        }
    }
}
