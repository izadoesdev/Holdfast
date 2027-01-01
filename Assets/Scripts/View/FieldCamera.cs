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
        public Vector2 Look;     // how far the mouse itself moved, in pixels
        public bool Grab;        // the ground under the cursor is held (middle drag, or left in a low view)
        public bool Fast;
        // The wheel is a trackpad or Magic Mouse momentum tail winding down after
        // the fingers lifted (see FieldCamera.Classify): it zooms about the point
        // its gesture began on and never counts as the player steering.
        public bool Tail;
        // The start of a scroll gesture, or the pointer for a zoom key on open ground.
        // Keys over controls and keyboard-only play leave it unset for centre zoom.
        public Vector2? WheelAt;
    }

    public enum WheelKind : byte { None, Deliberate, Tail, Swallowed }

    public sealed partial class FieldView
    {
        // Read the occupied posts, including helicopter benches, from the last drawn friendly hull.
        internal bool SeatPoint(Group group,int slot,ref int seat,bool next,out Vector3 point)
        {
            var hull=groups[group.Id][slot];
            point=default;
            int count=hull.Crew.Length+hull.Riders.Length;
            int attempts=next ? count : 1;
            for (int i=0;i<attempts;i++)
            {
                if (next) seat=(seat+1)%count;
                if ((uint)seat>=count) break;
                var man=seat<hull.Crew.Length ? hull.Crew[seat].AtPost : hull.Riders[seat-hull.Crew.Length]?.Figure;
                if (man is not { Shown:true, Act:not null }) continue;
                point=man.Act.Bone(Takes.Chest).position;
                return true;
            }
            seat=-1;
            return false;
        }

        // The place a man of a squad has on this hull, counted as SeatPoint counts them.
        internal int RiderSeat(Group carrier,int key)
        {
            var hull=groups[carrier.Id][0];
            for (int i=0;i<hull.Riders.Length;i++)
                if (hull.Riders[i]?.Figure is { Shown:true } man && man.Person.Key==key) return hull.Crew.Length+i;
            return -1;
        }

        internal Quaternion? RideTurn(Group group,int slot)
        {
            var hull=groups[group.Id][slot];
            return hull.Placed ? hull.Vehicle.SuspensionTurn(hull.GroundTilt*hull.Bearing) : null;
        }
    }

    internal static class VehicleSuspension
    {
        // The rendered chassis already includes recoil and hits. Remove only its loaded rest on this grade.
        internal static Quaternion? SuspensionTurn(this FieldView.VehicleRig rig,Quaternion road)
        {
            if (rig is not { Rotor:null, RideRate:>0 }) return null;
            var rest=rig.Bed+rig.Lean(0,0);
            return rig.ChassisRotation*Quaternion.Inverse(road*Quaternion.Euler(rest.x,0,rest.y));
        }
    }

    // The camera only moves when the player moves it or a command asks it to.
    // Commands glide; any player input takes over at once. The pivot eases to
    // the local ground height, and each change slides the look-at point along
    // the line of sight, so the picture itself never moves on its own.
    public sealed partial class FieldCamera
    {
        public Camera Lens { get; }
        public Vector2 Focus { get; private set; }
        public float Span { get; private set; }
        public float PanSpeed = 1, ZoomSpeed = 1, TurnSpeed = 1, ShiftBoost = Preferences.DefaultPanBoost*.01f;
        internal bool EdgePan;
        // On its way to a button in the corner the pointer may brush the edge.
        const float EdgeWait=.12f;
        float atEdge;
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
        internal float FocusRise => pivot-GroundHeight(Focus);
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

        // The supply chart borrows the lens without moving the battle or its sound.
        internal Vector2? AirCenter { get; private set; }
        float airSpan;
        internal Vector2 SoundFocus => AirCenter ?? (LowView || filming ? ear.Ground() : Focus);
        internal float SoundSpan => AirCenter.HasValue ? airSpan : LowView || filming ? earSpan : Span;
        internal Vector2 SoundRight => AirCenter.HasValue || LowView || filming ? Lens.transform.right.Ground() : Right;
        internal float? SoundHeight => LowView || filming ? ear.y : null;

        internal const float Opening = 42; // Field framing for orders and selection.
        internal const float Closest=2.5f, EdgeSlack=Battlefield.Border*.25f;
        static float Slack(float span) => Mathf.Min(EdgeSlack,span*.25f);
        internal float FocusSlack => Slack(Span);
        readonly Battlefield map;
        readonly float groundTop, groundBottom;
        readonly Vector2 home;
        Vector2 goal, lastPointer;
        Vector3 held;
        float spanGoal, bearingGoal, pivot, aloft;
        Vector2? zoomAt;
        bool gliding, turning, leftDrag, overview, visiting;
        // A trackpad keeps scrolling after the fingers lift. That tail is swallowed
        // for a moment after a window switch or a scroll over a panel, never longer,
        // so zooming on the field can't go dead while a gesture winds down.
        float quietUntil;
        // The last usable width-to-height ratio: a minimised window or a
        // full-screen transition reports none for a few frames.
        float lastAspect = 1.6f;
        (Vector2 focus,float pivot,float bearing,float span) applied, watched;
        (Vector2 focus,float pivot,float bearing,float span) Pose
        {
            get => (Focus,pivot,Bearing,Span);
            set => (Focus,pivot,Bearing,Span)=value;
        }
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
        bool fieldShot;
        internal static bool Above(Camera lens) => lens.orthographic || current is { fieldShot:true } && current.Lens==lens;
        internal bool OnField => fieldShot && !LowView && !Lens.orthographic;
        // Axial depth where the top ray meets the lowest ground. Also bounds shadows and ground marks.
        internal static float FieldDepth(Camera lens) => current is { fieldShot:true } && current.Lens==lens ?
            current.farGround : Away(2*lens.orthographicSize)+.8f*lens.orthographicSize;
        float farGround;

        internal void Detach()
        {
            LeaveEyes();
            if (current==this) current=null;
        }

        // Open over the local army’s yard, facing into the district.
        public FieldCamera(Camera lens, Battlefield map, int side = 1)
        {
            Lens = lens;
            this.map = map;
            (groundBottom,groundTop) = GroundRange(map);
            home = Skirmish.Home(map.Layout,side);
            current = this;
            if (!hooked)
            {
                hooked = true;
                RenderPipelineManager.beginCameraRendering += Jolted;
                RenderPipelineManager.endCameraRendering += Steadied;
            }
            lens.nearClipPlane = .18f;
            lens.allowMSAA = true;
            Landscape.Sky(lens);
            SetOpening();
            Apply();
            watched = Pose;
        }

        void SetOpening()
        {
            var forward=map.Size.Mirror(home)-home;
            Bearing = Yaw(forward);
            Focus = map.Size.Clamp(home+forward.normalized*9);
            // Show one yard reach from bottom to top on level ground at field pitch.
            float pitch=Pitch(Opening)*Mathf.Deg2Rad;
            // The two half-reaches have denominators 1 ± foreshortening.
            float taper=Opening/(2*DistanceAt(Opening)*Mathf.Tan(pitch));
            Span = ControlHistory.YardReach*Mathf.Sin(pitch)*(1-taper*taper);
            pivot = GroundHeight(Focus);
            StopMotion();
        }

        // At once: dragging the minimap, scripted camera cuts, and the way back from a map, where the ground
        // under this point of the screen stays there.
        void Cut(Vector2 at,float span,float bearing,Vector2? screen=null,float up=0)
        {
            (Span,Bearing)=(span,bearing);
            Focus = Bound(at);
            pivot = GroundHeight(Focus)+up;
            if (screen is { } point)
            {
                held = at.World(map.GroundHeight(at));
                HoldPoint(point);
            }
            StopMotion();
            zoomAt = screen;
            sinceCommand = 0;
            Apply();
        }

        public void Center(Vector2 at,bool fieldZoom=false) => Cut(at,fieldZoom ? Opening : Span,Bearing);
        // A replay supplies the interpolated pose, including zoom, in one
        // step. The listener and particle detail follow this same lens.
        internal void Frame(Vector2 at,float span) => Restore(at,span,Bearing);
        internal void Restore(Vector2 at,float span,float bearing,Vector2? screen=null) =>
            Cut(at,Mathf.Clamp(span,Closest,Farthest(bearing)),bearing,screen);

        public void Inspect(Vector2 at, bool person) => Glide(at,person ? 6.7f : 18);
        // Glide to a point at the present zoom.
        public void Look(Vector2 at,float up=0) => Glide(at,spanGoal,up);
        // Zoom about the focus instead of the cursor (while following someone).
        public bool ZoomOnFocus;
        public void Frame(Vector2 at) => Glide(at,Opening);

        // Into the free part of the screen, at this zoom. Without one it comes closer and never moves away.
        // Something in the air is looked at where it is, and the camera stays as far from it as from a man on the ground.
        internal void Locate(Vector2 point,Rect view,bool immediate=false,float? zoom=null,float up=0)
        {
            float span=immediate ? Span : zoom ?? Mathf.Min(Opening,Span);
            // The field lens looks ahead of its pivot. Aim the subject at the free
            // centre, then account for the slope between it and the new pivot.
            float height=GroundHeight(point);
            var target=FocusFor(point,view.center,span,0);
            target=FocusFor(point,view.center,span,height-GroundHeight(Bound(target)));
            if (immediate) Cut(target,Span,Bearing,up:up);
            else Glide(target,span,up);
        }

        // Try the present bearing first, then the smallest turn either way, at most a
        // quarter turn so the view never reverses. Test
        // the final eye, including the HUD offset, without moving the live lens.
        internal void Visit(Vector2 point,Rect view,FieldHud hud,float up)
        {
            const float span=Opening;
            var subject=point.World(map.Elevation(point)+up+1);
            float pitch=Pitch(span)*Mathf.Deg2Rad;
            Vector2 original=default;
            for (int i=0;i<7;i++)
            {
                float angle=Bearing+((i+1)/2)*(i%2==0 ? -30 : 30);
                var north=new Vector2(Mathf.Sin(angle*Mathf.Deg2Rad),Mathf.Cos(angle*Mathf.Deg2Rad));
                var right=new Vector2(north.y,-north.x);
                var at=FocusFor(point,view.center,span,0,right,north);
                at=FocusFor(point,view.center,span,subject.y-up-GroundHeight(Bound(at)),right,north);
                at=map.Size.Clamp(at,-Slack(span));
                if (i==0) original=at;
                var eye=(at+north*(Lift(span)/Mathf.Sin(pitch)-DistanceAt(span)*Mathf.Cos(pitch)))
                    .World(GroundHeight(at)+up+DistanceAt(span)*Mathf.Sin(pitch));
                if (hud.BehindHouse(subject,eye)) continue;
                Glide(at,span,up,angle);
                return;
            }
            Glide(original,span,up,Bearing);
        }

        internal void FrameRoute(Vector2 start,Vector2 end,Rect view,float margin) =>
            Fit(new[]{start.World(map.Elevation(start)),end.World(map.Elevation(end))},view,margin,null,Widest);

        // From as near as all its blocks fit, with the houses round each of them (12 m, a house and its yard).
        internal void FrameTown(Town town,Rect view)
        {
            var points=new Vector3[Town.BlockCount];
            for (int i=0;i<points.Length;i++) points[i]=town.BlockCenter(i).World(map.Elevation(town.BlockCenter(i)));
            Fit(points,view,12,null,Widest);
        }

        internal void FrameSelection(System.Collections.Generic.List<Group> groups,Rect view,Vector2? entrance)
        {
            var points=new Vector3[groups.Count];
            float rise=groups.Count==1 ? FieldGame.UnitRise(groups[0]) : 0;
            for (int i=0;i<groups.Count;i++)
            {
                var unit=groups[i].Riding??groups[i];
                points[i]=unit.Position.World(map.Elevation(unit.Position)+FieldGame.UnitRise(unit));
            }
            Fit(points,view,entrance.HasValue ? 4 : 8,entrance,entrance.HasValue || groups.Count==1 ? Span : Widest,rise);
        }

        // Fit the actual frustum into the free rectangle. The top and bottom rays
        // bound the aim along the street. At that aim each depth has its own width.
        void Fit(Vector3[] points,Rect view,float margin,Vector2? door,float limit,float rise=0)
        {
            var right=Right;
            var north=North;
            float aspect=Aspect();
            float height=GroundHeight(points[0].Ground())+rise;
            Vector2 target=default;
            float low=door.HasValue ? limit : Mathf.Min(limit,Opening), high=limit;
            while (high-low>.01f)
            {
                float mid=(high+low)*.5f;
                if (Fits(mid)) high=mid;
                else low=mid;
            }
            Fits(high);
            Glide(target,high,rise);

            bool Fits(float span)
            {
                float pitch=Pitch(span)*Mathf.Deg2Rad, sin=Mathf.Sin(pitch), cos=Mathf.Cos(pitch);
                float d=DistanceAt(span), lift=Lift(span)/sin;
                float left=(view.xMin-.5f)*span*aspect, rightEdge=(view.xMax-.5f)*span*aspect;
                float Choose(float min,float max,Vector2 axis)
                {
                    float middle=(min+max)*.5f;
                    if (door is not Vector2 at || min>max) return middle;
                    return Mathf.Clamp((middle+Vector2.Dot(at,axis))*.5f,min,max);
                }
                // Refine the elevation at the new pivot on sloping ground.
                for (int pass=0;;pass++)
                {
                    float bottom=float.NegativeInfinity,top=float.PositiveInfinity;
                    foreach (var p in points)
                    {
                        float along=Vector2.Dot(p.Ground(),north), up=p.y-height;
                        float At(float y)
                        {
                            float offset=(y-.5f)*span;
                            return along-(offset-up*(cos+offset*sin/d))/(sin-offset*cos/d);
                        }
                        bottom=Mathf.Max(bottom,At(view.yMax)+margin);
                        top=Mathf.Min(top,At(view.yMin)-margin);
                    }
                    float z=Choose(bottom,top,north);
                    float west=float.NegativeInfinity,east=float.PositiveInfinity;
                    foreach (var p in points)
                    {
                        float x=Vector2.Dot(p.Ground(),right);
                        float width=1+((Vector2.Dot(p.Ground(),north)-z-margin)*cos-(p.y-height)*sin)/d;
                        west=Mathf.Max(west,x+margin-rightEdge*width);
                        east=Mathf.Min(east,x-margin-left*width);
                    }
                    var aim=right*Choose(west,east,right)+north*(z-lift);
                    target=map.Size.Clamp(aim,-Slack(span));
                    float next=GroundHeight(target)+rise;
                    if (pass==2 || Mathf.Abs(height-next)<.001f)
                    {
                        float a=Vector2.Dot(target,north)+lift,b=Vector2.Dot(target,right);
                        return a>=bottom && a<=top && b>=west && b<=east;
                    }
                    height=next;
                }
            }
        }

        public void Overview()
        {
            Glide(map.Size.Center,Span);
            overview = turning = true;
            bearingGoal = 0;
        }

        // The arrow on the small map: the view turns after the hand.
        internal void Face(float bearing)
        {
            StopMotion();
            bearingGoal = Mathf.Repeat(bearing,360);
            turning = true;
        }

        // Go on with what was visited, a small step each frame. It is no new command: a glide, a turn or a zoom
        // under way carries on, a trackpad's momentum too, which a glide of its own would cut off.
        internal void Carry(Vector2 by)
        {
            var from=Focus;
            Focus=Bound(Focus+by);
            pivot+=GroundHeight(Focus)-GroundHeight(from);
            if (gliding) goal=BoundGoal(goal+by);
            sinceCommand=0;
        }

        internal void Glide(Vector2 at, float span, float up=0, float? bearing=null)
        {
            aloft = up;
            StopMotion();
            sinceCommand = 0;
            if (bearing.HasValue)
            {
                visiting=true;
                bearingGoal=bearing.Value;
                turning=bearingGoal!=Bearing;
            }
            spanGoal = Mathf.Clamp(span,Closest,Farthest(bearingGoal));
            goal = BoundGoal(at);
            gliding = true;
        }

        // Keep the approach in view through the first few zoom steps. The
        // subject sits just below centre in the field, centred again for
        // close inspection and the district map.
        internal const float DistrictSpan = 300;
        static float MapBlend(float span) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(78,DistrictSpan,span));
        static float CommandBlend(float span) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(60,140,span));
        internal static float Pitch(float span) =>
            33 + 21*CommandBlend(span) + 17*Mathf.SmoothStep(0,1,Mathf.InverseLerp(140,DistrictSpan,span));
        static float Lift(float span) =>
            span*.05f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(18,Opening,span))*(1-MapBlend(span));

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
            float pitch=Pitch(DistrictSpan)*Mathf.Deg2Rad;
            float taper=DistrictSpan/(2*DistanceAt(DistrictSpan));
            float span=(Mathf.Max(across/aspect,depth*Mathf.Sin(pitch))+depth*Mathf.Cos(pitch)*taper)*1.2f;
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
            if (LowView) return;
            // A broken number anywhere would freeze the view for good: go back to
            // the last picture that was fine, so the view doesn't jump.
            if (!(float.IsFinite(Focus.x) && float.IsFinite(Focus.y) && float.IsFinite(Span) && Span > 0 &&
                  float.IsFinite(pivot) && float.IsFinite(Bearing)))
            {
                Debug.LogWarning($"Camera recovered from an invalid state: focus {Focus}, span {Span}, pivot {pivot}, bearing {Bearing}");
                if (applied.span>0) Pose = applied;
                else SetOpening();
                StopMotion();
            }
            if (applied.Equals(Pose)) return;
            var rotation=Quaternion.Euler(Pitch(Span),Bearing,0);
            fieldShot=true;
            float distance=CameraDistance;
            var from=FieldCentre-rotation*Vector3.forward*distance;
            LookDown(from,rotation,Span,Span!=applied.span || Bearing!=applied.bearing);
            applied=Pose;
        }

        // The supply chart and the aerial survey always borrow a parallel projection.
        void LookDown(Vector3 from,Quaternion rotation,float span,bool haze=true)
        {
            float distance=fieldShot ? DistanceAt(span) : Away(span);
            Lens.orthographic=!fieldShot;
            Lens.orthographicSize=span*.5f;
            if (fieldShot)
            {
                Lens.fieldOfView=FieldAngle(span,distance);
                var topRay=rotation*new Vector3(0,.5f*span/distance,1);
                farGround=(from.y-groundBottom)/-topRay.y;
            }
            Lens.farClipPlane=Mathf.Max(470,(fieldShot ? farGround : distance+span*.5f)+32);
            Lens.transform.SetPositionAndRotation(from,rotation);
            if (haze) Landscape.Haze(Lens,rotation,distance,span);
        }

        static float Away(float span) => 53+span*.62f;
        internal Vector3 FieldCentre => (Focus+North*(Lift(Span)/Mathf.Sin(Pitch(Span)*Mathf.Deg2Rad))).World(pivot);
        // Keep the same lens through the street pan. Below 25 m ease the dolly to a
        // stop above the roofs, matching distance and slope at the join.
        internal static float DistanceAt(float span)
        {
            const float street=25;
            float t=span/street;
            float travel=span<street ? street*(3+t*t*t*t)/4 : span;
            return .5f*travel/Open(Mathf.Lerp(30,20,CommandBlend(span)));
        }
        internal static float FieldAngle(float span,float distance) => 2*Mathf.Atan(.5f*span/distance)*Mathf.Rad2Deg;
        float CameraDistance => DistanceAt(Span);
        internal float SpanAt(Vector3 point)
        {
            if (Lens.orthographic) return 2*Lens.orthographicSize;
            var eye=Lens.transform;
            return 2*Open(Lens.fieldOfView)*Mathf.Max(Lens.nearClipPlane,Vector3.Dot(point-eye.position,eye.forward));
        }

        // Shared layer pairs must have enough detail for the near edge of the ground.
        internal static float NearSize(Camera lens)
        {
            float size=lens.orthographicSize;
            if (lens.orthographic || !Above(lens)) return size;
            var t=lens.transform;
            return t.forward.y<0 ? size/(1+Open(lens.fieldOfView)*t.up.y/-t.forward.y) : size;
        }

        internal void RefreshHaze() => Landscape.Haze(Lens,Lens.transform.rotation,CameraDistance,Span);

        // Borrow the field lens for the logistics map. Normal visibility,
        // buildings and animated freight are rendered in the same pass.
        internal void SurveyShot(Vector2 center,float span,Quaternion? angle=null,float elevation=0)
        {
            if (LowView) EndCampShot();
            surveying=true;
            fieldShot=false;
            AirCenter=angle.HasValue ? center : null;
            airSpan=span;
            LookDown(angle is { } tilt ? center.World(elevation)-tilt*Vector3.forward*Away(span) : center.World(Away(span)),
                angle ?? Quaternion.Euler(90,0,0),span);
        }

        // Through a drone's own lens: from where it is, on what it holds, with its angle. Straight above, its nose is up.
        internal void LensShot(Vector3 eye,Vector3 at,float angle,float nose)
        {
            if (LowView) EndCampShot();
            surveying=fieldShot=true;
            var way=at-eye;
            float level=way.Ground().magnitude, distance=way.magnitude;
            var rotation=Quaternion.Euler(Mathf.Atan2(-way.y,level)*Mathf.Rad2Deg,level>1 ? Yaw(way.Ground()) : nose,0);
            AirCenter=at.Ground();
            airSpan=2*Open(angle)*distance;
            Lens.orthographic=false;
            Lens.fieldOfView=angle;
            Lens.orthographicSize=airSpan*.5f;
            // Flown out from far off it looks almost level, and the top of the picture meets no ground.
            farGround=(eye.y-groundBottom)/Mathf.Max(.1f,-(rotation*new Vector3(0,Open(angle),1)).y);
            Lens.farClipPlane=Mathf.Max(470,farGround+32);
            Lens.transform.SetPositionAndRotation(eye,rotation);
            Landscape.Haze(Lens,rotation,distance,airSpan);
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

        // A 35 mm lens on a 24 mm high gate. Fit the long side across two thirds of
        // a landscape frame, so even broadside there is space to see where the unit goes.
        const float Gate=24, Focal=35, InTime=.65f, OutTime=.45f, Trail=InTime/6;
        // At the gun he sees as far as it shoots.
        const float Horizon=256, GunHorizon=384;
        float Sees => Laying ? GunHorizon : Horizon;
        // Near the ground the air stays clear over this share of what he sees, and only the far rim goes into the
        // haze. By eye. The end stays where the picture ends.
        const float ClearShare=.6f;
        internal static readonly int AirCleared=Shader.PropertyToID("_AirCleared");

        // Where the haze begins on the way down to the ground, from where it began above. Only the low views are cleared,
        // not the camps of the menus. Cleared is the share of the old way to its end that the new start took off,
        // for the morning mist and the dust wall, which keep their own look.
        internal static (float start,float cleared) Air(float from,float end,float sees,float down,bool low)
        {
            float before=Mathf.Lerp(from,Camp.Clear,down), start=low ? Mathf.Lerp(from,ClearShare*sees,down) : before;
            return (start,(start-before)/(end-before));
        }
        static readonly float NormalView=2*Mathf.Atan(Gate/(2*Focal))*Mathf.Rad2Deg;
        static float Yaw(Vector2 direction) => Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg;
        public bool LowView => approach>0;
        internal bool Arrived => approach==1;
#if SILTLINE_CHECKS && !UNITY_EDITOR
        internal (float bearing,float range,float height)? FixedShot;
        internal bool TurningEyes { get; private set; }
#endif
        float approach, orbit, zoomFactor, course, heading, range, rise, earSpan, clearance, arm;
        Vector3 aim, ear;
        int riderKey, seat=-1;
        float outsideOrbit;
        Quaternion? rideTurn;

#if UNITY_EDITOR
        internal void CheckLowView(float span,Quaternion? suspension)
        {
            approach=1;
            earSpan=span;
            rideTurn=suspension;
        }
#endif

        float blockedFor, extraHeight;
        Battlefield.SurveyMask survey;
        FieldView scene;
        readonly System.Collections.Generic.List<(Vector3 at,Vector2 forward,Bounds box)> hulls=new();

        const float ShoulderStop=.7f, EyeNear=.03f, YawLimit=131f/2, PitchLimit=125f/2;
        internal const float HeadPeak=285;
        const float HeadAcceleration=HeadPeak/.25f, SlipRate=4;
        Group wearer;
        int wearerSlot;
        bool enterEyes;
        float savedNear, atStop, stillFor, exitAngle=NormalView;
        Vector2 glance, previousHead, looking, headSpeed;
        Vector3 crossingFrom, crossingLook;

        // At the wheel the mouse turns the view and nothing else does: not the hull, not a wall beside it, not the springs.
        // The middle of the picture is where the gun is to point. Further in than the shoulder he looks through the sight.
        const float MostUp=10, MostDown=50, PivotShare=.12f, FirstGlass=2.5f, LastGlass=8, GlassLift=.6f, ToSight=.25f, FirstDip=4, AirDip=20, SmokeClear=30;
        static readonly int SightClear=Shader.PropertyToID("_SightClear");
        Vector2 look;
        // How far the player looks down from a helicopter, riding with it or at its gun, and whether he follows one now.
        float dip=AirDip;
        bool tiltable;
        float standoff, glass=1, glassGoal=1, settled, mount, ahead, holding;
        bool atMount;
        internal bool Laying { get; private set; }
        // Set each frame: a paused battle or an open page gives the mouse back.
        internal bool HandOn;
        // Whatever stands between the camera and the vehicle is no mark.
        internal Vector3 PastRider(Ray ray) => ray.GetPoint(Mathf.Max(0,Vector3.Dot(aim-ray.origin,ray.direction)));

        // Outside he looks past the vehicle from above its roof. Through the sight, and always from a helicopter, whose own body would
        // hang in the middle, the eye is at the vehicle itself.
        void Lay(Vector3 body,float back,Bounds hull,float centre,bool flying,float facing,float follow,float dt)
        {
            if (!Laying)
            {
                Laying=true;
                settled=0;
                standoff=Mathf.Sqrt(range*range+rise*rise);
                look=new(heading,flying ? dip : Mathf.Clamp(Mathf.Atan2(rise,range)*Mathf.Rad2Deg,0,FirstDip));
                glass=glassGoal=1;
                mount=rise;
                ahead=0;
            }
            atMount=flying;
            settled=Mathf.MoveTowards(settled,1,dt/ToSight);
            bool close=flying || glassGoal>1;
            glass=Mathf.Lerp(glass,glassGoal,follow);
            var way=Quaternion.Euler(look.y,look.x,0)*Vector3.forward;
            float lift=flying ? hull.min.y-centre-2*clearance :
                hull.max.y-centre+(close ? GlassLift+clearance : 2*clearance+PivotShare*back);
            standoff=Mathf.Lerp(standoff,close ? 1 : back*zoomFactor,follow);
            // The eye itself sits at the mount. What it looks at is a metre ahead of it.
            mount=Mathf.Lerp(mount,lift,follow);
            ahead=Mathf.Lerp(ahead,close ? 1 : 0,follow);
            var pivot=body+Vector3.up*mount+way*ahead;
            // The turn is the player's own and never lags. Only the step from where he rode takes a moment.
            aim=Vector3.Lerp(aim,pivot,Mathf.Lerp(follow,1,settled));
            course=heading=look.x;
            if (flying) dip=look.y;
            range=standoff*Mathf.Cos(look.y*Mathf.Deg2Rad);
            rise=standoff*Mathf.Sin(look.y*Mathf.Deg2Rad);
            exitAngle=2*Mathf.Atan(Open(NormalView)/glass)*Mathf.Rad2Deg;
            // So that he rides on with the view he has when he gives it back.
            orbit=Mathf.DeltaAngle(facing,look.x);
        }

        void EndLay(float facing)
        {
            if (!Laying) return;
            Laying=false;
            course=facing;
            orbit=Mathf.DeltaAngle(facing,heading);
            glass=glassGoal=1;
        }

        void Turn(in CameraInput input,float dt)
        {
            // The same way of the hand turns less through a stronger glass, so that it stays as fine on the target.
            float share=180*TurnSpeed/(Lens.pixelWidth*glass);
            // Taking hold of the pointer can move it, which is no movement of the hand.
            holding=HandOn ? holding+dt : 0;
            var hand=holding>.05f ? input.Look : default;
            look.x+=hand.x*share+input.Spin*76*TurnSpeed*dt/glass;
            look.y=Mathf.Clamp(look.y-hand.y*share,-MostUp,MostDown);
            if (input.Wheel==0 && input.KeyZoom==0) { atStop+=dt; return; }
            float by=Mathf.Exp((.18f*input.Wheel+2.4f*input.KeyZoom*dt)*ZoomSpeed);
            if (glassGoal>1)
            {
                glassGoal=Mathf.Min(LastGlass,glassGoal*by);
                if (glassGoal<FirstGlass) glassGoal=1;
            }
            // One gesture brings him to the shoulder, the next one to the sight.
            else if (by>1 && (atMount || zoomFactor==ShoulderStop))
            {
                if (!input.Tail && atStop>=GestureGap) glassGoal=FirstGlass;
            }
            else zoomFactor=Mathf.Clamp(zoomFactor/by,ShoulderStop,2);
            atStop=0;
        }
        float crossing, crossingView;
        internal bool InEyes => savedNear>0;

        void CrossShoulder()
        {
            crossingFrom=Lens.transform.position;
            crossingLook=Lens.transform.forward;
            crossingView=Lens.fieldOfView;
            crossing=1;
        }

        void LeaveEyes(bool beside=false)
        {
            crossing=0;
            enterEyes=false;
            wearer=null;
            glance=default;
            atStop=0;
            if (!InEyes) return;
            if (beside) CrossShoulder();
            scene.RestoreHead();
            if (Lens) Lens.nearClipPlane=savedNear;
            savedNear=0;
        }

        // Read the finished joints, before departures, smoke and sound use this picture.
        internal void PoseEyes(float dt)
        {
            if (wearer==null) return;
            float angle=2*Mathf.Atan(1/Aspect())*Mathf.Rad2Deg;
            float shoulderClearance=clearance;
            clearance=Clearance(EyeNear,angle);
            if (!scene.SoldierEye(wearer,wearerSlot,out var pupil,out var head,out var gaze,out var chest) ||
                !Clear(pupil) || !Sight(pupil,aim) || !InEyes && !scene.HideHead(wearer,wearerSlot))
            {
                LeaveEyes();
                clearance=shoulderClearance;
                Beside();
                return;
            }
            float bearing=Yaw(chest);
            if (!InEyes)
            {
                CrossShoulder();
                savedNear=Lens.nearClipPlane;
                Lens.nearClipPlane=EyeNear;
                shake=0;
                tremor=default;
                headSpeed=default;
                looking=WithinNeck(Angles(gaze));
                previousHead=Angles(head);
            }
            // Compensate angular motion about the fixation, never the position of the pupil.
            // The eye leads the turn. The existing pose then brings the head and weapon around.
            var nextHead=Angles(head);
            var slip=new Vector2(.23f*Mathf.DeltaAngle(previousHead.x,nextHead.x),.25f*(nextHead.y-previousHead.y));
            previousHead=nextHead;
            if (!Grabbing) glance*=Mathf.Exp(-dt/Trail);
            var goal=Angles(gaze)+glance;
            // A remembered contact can be behind his pack. His eyes can only lead as far as his neck turns.
            var gap=WithinNeck(goal+Vector2.ClampMagnitude(slip,SlipRate*dt))-looking;
            gap.x=Mathf.DeltaAngle(0,gap.x);
#if SILTLINE_CHECKS && !UNITY_EDITOR
            TurningEyes=gap.magnitude>2*SlipRate*dt;
#endif
            // Brake once the angle left is the stopping distance at this speed.
            float speed=Mathf.Min(HeadPeak,Mathf.Sqrt(2*HeadAcceleration*gap.magnitude));
            headSpeed=Vector2.MoveTowards(headSpeed,gap.normalized*speed,HeadAcceleration*dt);
            var step=headSpeed*dt;
            if (step.sqrMagnitude>=gap.sqrMagnitude && Vector2.Dot(step,gap)>=0)
            {
                step=gap;
                headSpeed=default;
            }
            looking=WithinNeck(looking+step);
            var forward=Quaternion.Euler(looking.y,looking.x,0)*Vector3.forward;
            arm=1;
            bool entering=crossing>0;
            GroundShot(pupil+forward,Yaw(forward.Ground()),forward.Ground().magnitude,-forward.y,angle,1,0,0,dt);
            if (entering) scene.HideHelmetNear(Lens.transform.position,pupil);
            if (crossing==0) scene.LookThrough(pupil,dt);

            Vector2 WithinNeck(Vector2 v)
            {
                float yaw=bearing+Mathf.Clamp(Mathf.DeltaAngle(bearing,v.x),-YawLimit,YawLimit);
                return new(yaw,Mathf.Clamp(v.y,-PitchLimit,PitchLimit));
            }
            static Vector2 Angles(Vector3 v) => new(Yaw(v.Ground()),Mathf.Atan2(-v.y,v.Ground().magnitude)*Mathf.Rad2Deg);
        }

        float Clearance(float near,float angle) => near*Mathf.Sqrt(1+Mathf.Pow(Open(angle),2)*(1+Aspect()*Aspect()));

        void Beside(float dt=0) => GroundShot(aim,heading,range,rise,exitAngle,approach,-.2f*Mathf.Sin((heading-course)*Mathf.Deg2Rad),0,dt);

        // The field pose stays put throughout, including when the player turns back halfway.
        // With a passenger the unit is what carries him. The view stays his: zoom and turn are kept while he gets in and out.
        internal void Follow(FieldGame play,Group unit,int slot,in Motion motion,float fraction,float dt,int? passenger=null)
        {
            rideTurn=null;
            if (unit==null && !LowView) return;
            if (wearer!=null && (unit!=wearer || slot!=wearerSlot || !play.ShowsMember(wearerSlot,riderKey)))
            {
                if (unit==null && InEyes)
                {
                    if (motion.Dead || (uint)wearerSlot<wearer.Reports.Length && wearer.Reports[wearerSlot].Key==riderKey &&
                        wearer.Reports[wearerSlot].Condition==Condition.Dead) stillFor=2*Trail;
                    // The flight home starts at the last thing he saw.
                    var forward=Lens.transform.forward;
                    aim=Lens.transform.position+forward;
                    heading=course=Yaw(forward.Ground());
                    range=forward.Ground().magnitude;
                    rise=-forward.y;
                    exitAngle=Lens.fieldOfView;
                }
                LeaveEyes();
            }
            if (unit!=null) stillFor=0;
            if (stillFor>0) { stillFor-=dt; return; }
            if (unit==null) { enterEyes=Laying=false; crossing=0; }
            bool entering=!LowView;
            if (unit==null && Arrived) heading=Bearing+Mathf.DeltaAngle(Bearing,heading);
            approach=Mathf.MoveTowards(approach,unit==null ? 0 : 1,dt/(unit==null ? OutTime : InTime));
            if (!LowView) { EndCampShot(); return; }
            sinceCommand=0;
            float follow=entering ? 1 : 1-Mathf.Exp(-dt/Trail);
            arm=Mathf.Lerp(arm,1,follow);
            var game=play.Game;
            scene=play.View;
            survey??=new Battlefield.SurveyMask(map);
            survey.Refresh(game.Armies,game.Viewer);
            float near=InEyes ? savedNear : Lens.nearClipPlane;
            clearance=Clearance(near,NormalView);
            hulls.Clear();
            for (int i=0;i<game.OwnGroups.Count;i++)
            {
                var g=game.OwnGroups[i];
                if (!g.Stats.Human && g.ReportedAt>=0 && !g.Safe)
                    Hull(g.Vehicle,game.FriendlyMotion(g,0,fraction));
            }
            // Only the last picture the player actually saw may obstruct a camera.
            if (!scene.RevealEnemies && !scene.AirFeed)
                for (int i=0;i<scene.EnemyPoses.Count;i++)
                {
                    var enemy=scene.EnemyPoses[i];
                    if (!enemy.Stats.Human) Hull(enemy.Vehicle,enemy.Motion);
                }
            if (unit!=null)
            {
                exitAngle=NormalView;
                bool nextSeat=enterEyes && unit.Vehicle!=null;
                if (nextSeat) enterEyes=false;
                if (enterEyes || wearer!=null)
                {
                    enterEyes=false;
                    if (Arrived && unit.Stats.Human && motion.Health is Condition.Fit or Condition.Exhausted &&
                        !motion.Indoors && !motion.CrossingDoor && !motion.Aboard && !motion.Roping && motion.Transit==0 &&
                        !motion.BeingDragged && !motion.Unconscious && motion.Pose!=Duty.Evacuated &&
                        motion.ClimbTicks==0)
                    {
                        wearer=unit;
                        wearerSlot=slot;
                        if (InEyes)
                        {
                            aim=scene.FollowPoint(unit,slot,motion,Skirmish.TorsoHeight(true,motion.Stance));
                            return;
                        }
                    }
                    else LeaveEyes(beside:!motion.Indoors && !motion.CrossingDoor && !motion.Aboard && !motion.Roping);
                }
                var machine=unit.Vehicle;
                bool flying=unit.Stats.Helicopter;
                var body=machine?.Plates?.Envelope ?? default;
                float length=machine==null ? 2*unit.Stats.Eye : flying ?
                    Mathf.Max(machine.Airframe.Length,2*machine.Airframe.Radius) :
                    body.size.x>0 ? body.size.x : 2*Routes.WreckSize(unit).x;
                float back=Framing(length,Aspect());
                float height=machine==null ? Skirmish.TorsoHeight(true,motion.Stance) : body.center.y;
                float up=flying ? 0 : machine==null ? unit.Stats.Eye-Skirmish.TorsoHeight(true,Stance.Stand)+2*near :
                    body.max.y+2*near-height;
                var target=scene.FollowPoint(unit,slot,motion,height);
                float facing=Yaw(motion.Facing);
#if SILTLINE_CHECKS && !UNITY_EDITOR
                // Film a matched pair of hulls or strides. Leave room for boots below the chest.
                if (!motion.Indoors && FixedShot is { } shot)
                {
                    float centre=machine==null ? unit.Stats.Eye*.5f : height;
                    aim=target+Vector3.up*(centre-height);
                    heading=course=shot.bearing;
                    range=shot.range;
                    rise=shot.height-centre;
                    GroundShot(aim,heading,range,rise,NormalView,approach,0,0);
                    return;
                }
#endif
                if (motion.Indoors && game.Structures[motion.Building] is { Collapsed:false } house && motion.Storey<house.RoofLevel)
                {
                    bool window=house.HasPort(motion.Post);
                    var outwards=window ? house.Facing(motion.Post) : (house.Door-house.Doorway).normalized;
                    var opening=window ? house.Window(motion.Post) : house.Door;
                    float sill=window ? house.Storey(motion.Post)+house.PortHeight(motion.Post) : house.DoorHeight*.5f;
                    target=(opening+outwards*clearance).World(house.Foundation+house.Floor+sill);
                    facing=Yaw(-outwards);
                }
                int followed=passenger ?? unit.Reports[slot].Key;
                if (entering || riderKey!=followed)
                {
                    seat=-1;
                    riderKey=followed;
                    blockedFor=extraHeight=atStop=0;
                    zoomFactor=1;
                    dip=AirDip;
                }
                if (entering)
                {
                    orbit=-30;
                    course=facing;
                }
                if (machine!=null && Arrived && play.AtControls)
                {
                    seat=-1;
                    Lay(target,back,body,height,flying,facing,follow,dt);
                    Beside(dt);
                    return;
                }
                EndLay(facing);
                if (machine!=null)
                {
                    rideTurn=scene.RideTurn(unit,slot);
                    bool seated=seat>=0;
                    // A shoulder that moved to clear the view was the one on foot.
                    blockedFor=extraHeight=0;
                    // Close in on somebody who rides is close in on his seat.
                    if (!seated && zoomFactor==ShoulderStop && passenger is { } man && scene.RiderSeat(unit,man) is var place and >=0)
                        (seat,nextSeat)=(place-1,true);
                    if (zoomFactor==ShoulderStop && (nextSeat || seated) &&
                        scene.SeatPoint(unit,slot,ref seat,nextSeat,out var chest))
                    {
                        if (nextSeat)
                        {
                            if (!seated) outsideOrbit=orbit;
                            // Look in from the occupied side, then leave the orbit to the player.
                            float side=Vector2.Dot((chest-target).Ground(),Vector2.Perpendicular(motion.Facing));
                            orbit=side>=0 ? 90 : -90;
                        }
                        target=chest;
                        up=ShotPath.ChestToCrown;
                        back=(body.extents.z+Skirmish.TorsoHeight(true,Stance.Stand)/Open(NormalView))/ShoulderStop;
                    }
                    else if (seated)
                    {
                        seat=-1;
                        orbit=outsideOrbit;
                    }
                }
                // He is out again and the view is off his seat.
                else if (seat>=0)
                {
                    seat=-1;
                    orbit=outsideOrbit;
                }
                // After six time constants less than one part in 400 of a step remains.
                course=Mathf.LerpAngle(course,facing,1-Mathf.Exp(-dt/(3*Trail)));
                // From the air he looks down, as far as he drags it. A seat is looked into level, under the roof.
                tiltable=flying && seat<0;
                float reach=back*zoomFactor, tilt=tiltable ? dip*Mathf.Deg2Rad : 0;
                range=Mathf.Lerp(range,reach*Mathf.Cos(tilt),follow);
                rise=Mathf.Lerp(rise,up+extraHeight+reach*Mathf.Sin(tilt),follow);
                aim=Vector3.Lerp(aim,target,follow);
                float desired=course+orbit;
                if (entering) heading=Bearing+Mathf.DeltaAngle(Bearing,desired);
                // Test the requested side first, then alternate sides of the same orbit.
                float best=float.PositiveInfinity, free=heading;
                for (int i=0;i<16;i++)
                {
                    float yaw=desired+((i+1)/2)*(i%2==0 ? 22.5f : -22.5f);
                    float cost=Mathf.Abs(Mathf.DeltaAngle(yaw,desired))+.5f*Mathf.Abs(Mathf.DeltaAngle(heading,yaw));
                    if (cost>=best) continue;
                    var eye=From(yaw);
                    if (!Clear(eye) || !Sight(eye,aim)) continue;
                    best=cost;
                    free=yaw;
                    if (i==0) break;
                }
                heading=Mathf.LerpAngle(heading,free,follow);
                // Let a passing shoulder go by. Make just one small correction per rider.
                if (Arrived && machine==null && !motion.Indoors && blockedFor>=0 && !Grabbing)
                {
                    var eye=From(heading);
                    blockedFor=scene.BehindSoldier(unit,slot,eye,target) ? blockedFor+dt : 0;
                    if (blockedFor>2*Trail)
                    {
                        blockedFor=-1;
                        float turn=Mathf.Atan2(Skirmish.BodyGap,range)*Mathf.Rad2Deg;
                        for (int i=0;i<3;i++)
                        {
                            float shift=i==0 ? turn : i==1 ? -turn : 0;
                            var moved=aim+Quaternion.Euler(0,shift,0)*(eye-aim);
                            if (i==2) moved.y+=Skirmish.BodyGap;
                            if (!Clear(moved) || !Sight(moved,target) || scene.BehindSoldier(unit,slot,moved,target)) continue;
                            orbit+=shift;
                            extraHeight=moved.y-eye.y;
                            break;
                        }
                    }
                }
            }
            Beside(dt);

            Vector3 From(float yaw) => aim-Quaternion.Euler(0,yaw,0)*Vector3.forward*range+Vector3.up*rise;

            void Hull(VehicleSpec vehicle,in Motion pose)
            {
                if (pose.Recovered || vehicle?.Plates==null) return;
                float floor=vehicle.Airframe.Radius>0 ? pose.FlightLevel : map.ViewedFloor(pose.Position);
                hulls.Add((pose.Position.World(floor),pose.Facing,vehicle.Plates.Envelope));
            }
        }

        bool Sight(Vector3 a,Vector3 b)
        {
            if (!map.Size.Inside(a.Ground()) || !map.Size.Inside(b.Ground())) return true;
            return map.SurveyGeometry(a.Ground(),a.y,b.Ground(),b.y,survey);
        }

        float Floor(Vector2 at)
        {
            float floor=scene.CameraFloor(at);
            foreach (var room in map.ShotCandidates(at,at))
                if (!room.Cleared && !room.Collapsed && (room.Service==null || !survey.Unpublished(room.Service)) &&
                    room.Contains(at,clearance)) floor=Mathf.Max(floor,room.Foundation+room.Height);
            return floor+clearance;
        }

        bool Clear(Vector3 eye)
        {
            if (eye.y<Floor(eye.Ground())) return false;
            foreach (var hull in hulls)
            {
                var d=eye-hull.at;
                var local=new Vector3(Vector2.Dot(d.Ground(),hull.forward),d.y,Vector2.Dot(d.Ground(),Vector2.Perpendicular(hull.forward)));
                if (hull.box.SqrDistance(local)<clearance*clearance) return false;
            }
            // Narrow walls, ruins and scenery share the player's surveyed geometry.
            var side=Vector3.right*clearance;
            var front=Vector3.forward*clearance;
            return Sight(eye-side,eye+side) && Sight(eye-front,eye+front);
        }

        void Protect(ref Vector3 eye,Vector3 target)
        {
            // Ease back out after passing a wall. Approach a new obstruction only as far as is safe.
            if (arm<1) eye=Vector3.Lerp(target,eye,Mathf.Lerp(1,arm,Ease(approach)));
            if (Clear(eye)) return;
            // During a turn sweep in towards the subject. Refine the last clear interval to a few cm.
            for (int step=1;step<8;step++)
            {
                float hit=step/8f;
                var closer=Vector3.Lerp(eye,target,hit);
                if (!Clear(closer) || !Sight(closer,target)) continue;
                float blocked=hit-1/8f;
                for (int i=0;i<5;i++)
                {
                    float test=(blocked+hit)*.5f;
                    var point=Vector3.Lerp(eye,target,test);
                    if (Clear(point) && Sight(point,target)) hit=test;
                    else blocked=test;
                }
                eye=Vector3.Lerp(eye,target,hit);
                arm*=1-hit;
                return;
            }
            // An enclosed court can leave no clear shoulder. Get above its roof.
            eye.y=Mathf.Max(eye.y,Floor(eye.Ground()));
            for (float step=clearance;step<Horizon && !Clear(eye);step*=2) eye.y+=step;
        }

        // Distance to the plane in focus, in metres.
        internal float Reach { get; private set; }

        // The camp lies before a real lens near the ground. It borrows the camera only, never the player's
        // steering state. After a battle the lens comes from the field, with a share of the way behind it: over
        // the land first, then down where nothing stands, with an eye on the camp all the while.
        internal void CampShot(Camp camp,float time,float way=1,bool departing=false)
        {
            float drift=Mathf.Sin(time*.095f)*(departing ? way : 1);
            float rise=Camp.Sharp*Mathf.Tan(camp.Tilt*Mathf.Deg2Rad);
            var to=(camp.At(new(0,Camp.Sharp))+camp.Toward(90)*(.15f*drift)).World(map.Natural(camp.Eye)+camp.Height-rise);
            GroundShot(to,camp.Bearing,Camp.Sharp,rise,camp.View,way,.42f,-.4f*drift,departing:departing);
        }

        static float Open(float view) => Mathf.Tan(.5f*view*Mathf.Deg2Rad);
        static float Ease(float t)
        {
            t=Mathf.Clamp01(t);
            return t*t*t*(t*(6*t-15)+10);
        }

        // Travel over roofs first, then descend. Match the field's projected height at the pivot.
        void GroundShot(Vector3 to,float bearing,float range,float rise,float angle,float way,float offset,float drift,float dt=0,bool departing=false)
        {
            const float roofs=40;
            float over=Ease(way/.7f), down=Ease((way-.42f)/.58f), pitch=Pitch(Span)*Mathf.Deg2Rad;
            if (departing) over=down=Ease(way);
            var from=FieldCentre;
            float narrow=FieldAngle(Span,CameraDistance);
            float view=Mathf.Lerp(narrow,angle,over), open=Open(view);
            float off=CameraDistance;
            float travel=LowView ? Ease(way) : over;
            float back=Zoom(off*Mathf.Cos(pitch),range), high=Zoom(off*Mathf.Sin(pitch),roofs);
            if (LowView)
            {
                high=back*Mathf.Tan(Mathf.Lerp(pitch,Mathf.Atan2(rise,range),down));
                open=Zoom(.5f*Span,Mathf.Sqrt(range*range+rise*rise)*Open(angle))/Mathf.Sqrt(back*back+high*high);
                view=2*Mathf.Atan(open)*Mathf.Rad2Deg;
            }
            // Half way the picture is most of the way wide, and a long journey still reads as one.
            float half=.8f*Vector2.Distance(from.Ground(),to.Ground())/(2*Aspect()*Open(.5f*(narrow+angle)));
            high+=4*over*(1-over)*Mathf.Max(0,Mathf.Sqrt(Mathf.Max(0,half*half-off*Mathf.Cos(pitch)*range))-
                Mathf.Sqrt(off*Mathf.Sin(pitch)*roofs));
            if (!LowView) high=Mathf.Lerp(high,rise,down);
            // The closing shot travels only within the town. No climb to a
            // survey height and no change of heading halfway through the move.
            if (departing)
            {
                back=Mathf.Lerp(off*Mathf.Cos(pitch),range,over);
                high=Mathf.Lerp(off*Mathf.Sin(pitch),rise,over);
            }
            float aside=down*Mathf.Atan(offset*open*Aspect())*Mathf.Rad2Deg;
            // Stay on the same arc even if a moving subject turns through the opposite bearing.
            float heading=LowView ? Mathf.Lerp(Bearing,bearing,over) : Mathf.LerpAngle(Bearing,bearing,over);
            var target=Vector3.Lerp(from,to,over);
            var eye=target-Quaternion.Euler(0,heading,0)*Vector3.forward*back+Vector3.up*high;
            if (LowView)
            {
                if (crossing>0)
                {
                    // Pass over the pack along the same arc in either direction.
                    crossing=Mathf.Max(0,crossing-dt/(1.5f*Trail));
                    float t=Ease(1-crossing);
                    var look=Vector3.Slerp(crossingLook,(target-eye).normalized,t);
                    eye=Vector3.Lerp(crossingFrom,eye,t)+Vector3.up*(4*t*(1-t)*Skirmish.BodyGap);
                    target=eye+look*Mathf.Lerp(1,Vector3.Distance(eye,to),t);
                    aside*=t;
                    view=Mathf.Lerp(crossingView,view,t);
                    open=Open(view);
                }
                Protect(ref eye,target);
                high=eye.y-target.y;
                var along=(target-eye).Ground();
                back=along.magnitude;
                if (back>.001f) heading=Yaw(along);
                // The listener approaches the action, never the distant virtual eye of the narrow lens.
                var fieldEar=Focus.World(map.Elevation(Focus)+Span*.9f);
                ear=Vector3.Lerp(fieldEar,Vector3.Lerp(to,eye,down),over);
                earSpan=Mathf.Lerp(Span,2*range*Open(angle),over);
            }
            Reach=Mathf.Sqrt(back*back+high*high);
            var rotation=Quaternion.Euler(Mathf.Atan2(high,back)*Mathf.Rad2Deg,heading+aside+drift,0);
            if (LowView && rideTurn is { } turn) rotation=Quaternion.Slerp(Quaternion.identity,turn,down)*rotation;
            fieldShot=false;
            Lens.orthographic=false;
            Lens.fieldOfView=view;
            Shader.SetGlobalFloat(SightClear,Laying ? SmokeClear*Mathf.InverseLerp(1,FirstGlass,glass) : 0);
            Lens.clearFlags=CameraClearFlags.Skybox;
            // What is drawn how finely still goes by the size of a flat view.
            // A glass brings things nearer, not the camera.
            Lens.orthographicSize=LowView ? Reach*(Laying ? Mathf.Max(open,Open(NormalView)) : open) : Mathf.Max(Camp.Fineness,Reach*open);
            Lens.farClipPlane=LowView ? Reach+Sees : Mathf.Max(Camp.Horizon,2*Reach);
            Lens.transform.SetPositionAndRotation(eye,rotation);
            Landscape.Haze(Lens,rotation,Reach,2*Lens.orthographicSize);
            // Along the ground the air is brighter than from above.
            RenderSettings.fogColor=Mathf.Lerp(1,1.14f,down)*Lens.backgroundColor;
            float end=Mathf.Lerp(RenderSettings.fogEndDistance,LowView ? Sees : Camp.Hazy,down);
            var air=Air(RenderSettings.fogStartDistance,end,Sees,down,LowView);
            RenderSettings.fogStartDistance=air.start;
            RenderSettings.fogEndDistance=end;
            Shader.SetGlobalFloat(AirCleared,air.cleared);

            float Zoom(float a,float b) => a*Mathf.Pow(b/a,travel);
        }

        public void EndCampShot()
        {
            LeaveEyes();
            Laying=false;
            Shader.SetGlobalFloat(SightClear,0);
            stillFor=0;
            if (LowView || scene!=null) Grabbing=leftDrag=false;
            approach=0;
            scene=null;
            Landscape.Sky(Lens);
            // Both shots borrow the lens without changing the steering pose.
            applied = default;
            Apply();
        }

        // In Follow the saved map span says nothing about how close the lens is.
        bool SuppressShake => filming || (LowView ? rideTurn.HasValue || Laying : Wide);

        public void Shake(float strength)
        {
            // One impulse per frame. A burst cannot add up to a runaway pan.
            if (SuppressShake || strength<=shake) return;
            shake=Mathf.Min(1,strength);
            shakeClock=0;
            Settle(0);
        }

        // A sharp lift and a softer rebound. The render hook removes the
        // offset before any order, label or cursor projection is evaluated.
        public void Settle(float dt)
        {
            if (SuppressShake) shake=0;
            if (shake<=0) { tremor=Vector3.zero; return; }
            shakeClock+=dt;
            shake=Mathf.Max(0,shake-2.3f*dt);
            var lens=Lens.transform;
            float reach=shake*(.42f+.58f*shake)*.016f*(LowView ? Mathf.Min(earSpan,Opening) : Span*(1-Wideness));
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
            if (rig.LowView && !rig.Clear(camera.transform.position+rig.tremor)) return;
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

        // Invert the projection at the picked height. This keeps
        // the same bank under a drag or zoom across pitch changes without
        // moving the lens and updating haze twice in the same frame.
        internal Vector2 FocusFor(Vector2 point,Vector2 uv,float span,float elevation) =>
            FocusFor(point,uv,span,elevation,Right,North);

        Vector2 FocusFor(Vector2 point,Vector2 uv,float span,float elevation,Vector2 right,Vector2 north)
        {
            float pitch = Pitch(span)*Mathf.Deg2Rad;
            // Intersect this pixel's ray with the horizontal plane through the held point.
            float rise=DistanceAt(span)*Mathf.Sin(pitch);
            float height=span*(rise-elevation)/(rise-(uv.y-.5f)*span*Mathf.Cos(pitch));
            float across = (uv.x-.5f)*height*Aspect();
            float along = ((uv.y-.5f)*height+Lift(span)-elevation*Mathf.Cos(pitch))/Mathf.Sin(pitch);
            return point-right*across-north*along;
        }

        void HoldPoint(Vector2 screen)
        {
            var desired = FocusFor(held.Ground(),Lens.ScreenToViewportPoint(screen),Span,held.y-pivot);
            Focus = Bound(desired);
            // Reversing at an edge should never have to undo overshoot.
            held += (Focus-desired).World(0);
        }

        // The survey is north-up. Reapply the field bearing, pitch and height
        // around the same ground point, before projecting the first frame back.
        internal void FromDistrict(Vector2 point,float span,Vector2? screen) => Restore(point,span,Bearing,screen);

        // Cuts change the earth and a lost or replaced deck changes the first hit.
        (Vector3 origin,Vector3 direction,int revision,Vector3 hit) pointer;
        readonly (Vector3,Vector3,int,Vector3)[] corners = new (Vector3,Vector3,int,Vector3)[4];

        Vector3 Sample(Ray ray, ref (Vector3 origin,Vector3 direction,int revision,Vector3 hit) probe)
        {
            if (probe.revision!=map.GroundVersion || !probe.origin.Equals(ray.origin) || !probe.direction.Equals(ray.direction))
                probe = (ray.origin,ray.direction,map.GroundVersion,GroundPoint(ray));
            return probe.hit;
        }

        // Build the direction before translating into world space. Subtracting two
        // positions on a short near plane loses precision at the far side of town.
        internal Ray ViewRay(Vector2 uv)
        {
            if (!OnField) return Lens.ViewportPointToRay(uv);
            float open=Open(Lens.fieldOfView);
            var eye=Lens.transform;
            var direction=eye.rotation*new Vector3((2*uv.x-1)*open*Aspect(),(2*uv.y-1)*open,1);
            return new Ray(eye.position+direction*Lens.nearClipPlane,direction);
        }

        internal Ray ScreenRay(Vector2 screen) => ViewRay(Lens.ScreenToViewportPoint(screen));

        internal Vector3 PointerPoint(Vector2 screen,out Ray ray)
        {
            ray=ScreenRay(screen);
            return Sample(ray,ref pointer);
        }

        public Vector2 Intersect(Vector2 screen) => PointerPoint(screen,out _).Ground();
        public Vector2 ViewCorner(Vector2 uv)
        {
            int index = (uv.x > .5f ? 1 : 0) + (uv.y > .5f ? 2 : 0);
            return Sample(ViewRay(uv),ref corners[index]).Ground();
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
            if (dir.y>=0 && !LowView || ray.origin.y<=groundBottom) return ray.origin;
            // A rising ray can still hit a roof, a soldier or higher ground before the haze.
            float near = dir.y>=0 ? 0 : Mathf.Max(0,(groundTop-ray.origin.y)/dir.y);
            float far = (Lens.farClipPlane-Lens.nearClipPlane)/Vector3.Dot(ray.direction,Lens.transform.forward);
            if (dir.y<0) far=Mathf.Min((groundBottom-ray.origin.y)/dir.y,far);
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
            quietUntil = FilmTime.Now+.25f;
        }

        // Keys that read held now count again only once released or pressed anew.
        void Quarantine(Keyboard keyboard, bool modifiers)
        {
            if (keyboard == null) return;
            foreach (var key in Bindings.Navigation)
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
            gliding = turning = overview = visiting = false;
            spanGoal = Span;
            bearingGoal = Bearing;
            zoomAt = null;
        }

        static readonly BattleKeys defaults=new(false);
        internal BattleKeys Bindings=defaults;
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
                    quietUntil = FilmTime.Now+GestureGap;
                    kind = WheelKind.Swallowed;
                }
                else if (wheel != 0 && (FilmTime.Now >= quietUntil || Mathf.Abs(wheel) >= 1))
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
        public CameraInput Update(float dt, bool overPanel, bool pointerBusy, bool survey=false,bool drive=false)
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
                var clockwise=Bindings.Physical(Action.TurnRight);
                var counter=Bindings.Physical(Action.TurnLeft);
                int Pan(Action order,Key arrow)
                {
                    var binding=Bindings.Physical(order);
                    int primary=Held(key,binding), other=Held(key,arrow);
                    return LowView && !survey ? (binding==arrow ? 0 : primary) : primary|other;
                }
                int right=Pan(Action.PanRight,Key.RightArrow), left=Pan(Action.PanLeft,Key.LeftArrow);
                int up=Pan(Action.PanUp,Key.UpArrow), down=Pan(Action.PanDown,Key.DownArrow);
                if (SpinLocked)
                {
                    if (key[clockwise].isPressed) heldAtHalt.Add(clockwise); else heldAtHalt.Remove(clockwise);
                    if (key[counter].isPressed) heldAtHalt.Add(counter); else heldAtHalt.Remove(counter);
                }
                else input.Spin = Held(key,clockwise)-Held(key,counter);
                int closer = Held(key,Bindings.Physical(Action.ZoomIn)) | Held(key,Key.NumpadPlus);
                int farther = Held(key,Bindings.Physical(Action.ZoomOut)) | Held(key,Key.NumpadMinus);
                input.Pan = new Vector2(right-left,up-down);
                input.KeyZoom = closer-farther;
                if (input.KeyZoom!=0 && input.Wheel==0 && !overPanel && mouse!=null && Lens.pixelRect.Contains(input.Pointer))
                    input.WheelAt = input.Pointer;
                input.Fast = (Held(key,Key.LeftShift) | Held(key,Key.RightShift)) != 0;
            }
            else heldAtHalt.Clear();
            if (mouse != null)
            {
                if (!Grabbing) leftDrag=LowView && mouse.leftButton.wasPressedThisFrame;
                var button = leftDrag ? mouse.leftButton : mouse.middleButton;
                input.Grab = !overPanel && button.isPressed &&
                    (Grabbing || (!pointerBusy && button.wasPressedThisFrame));
                var edge=EdgePan && !survey && !drive && !pointerBusy && !input.Grab ? AtEdge(input.Pointer) : default;
                atEdge=edge==default ? 0 : atEdge+dt;
                if (input.Pan==default && atEdge>EdgeWait) input.Pan=edge;
                // A stuck mouse button cannot block keyboard takeover.
                if (input.Pan!=Vector2.zero || input.Spin!=0) input.Grab=false;
            }
            if (survey)
            {
                // The overhead map owns navigation until it closes.
                CancelNavigation();
            }
            else if (drive)
            {
                var camera=input;
                sawInput|=input.Pan!=default;
                camera.Pan=default;
                camera.Look=mouse?.delta.ReadValue() ?? default;
                Steer(dt,camera);
            }
            else Steer(dt,input);
            return input;
        }

        // The outermost pixels, where a pointer that is pushed on comes to rest. Outside the window it does nothing.
        static Vector2 AtEdge(Vector2 at)
        {
            const float Reach=2;
            float wide=Screen.width, tall=Screen.height;
            if (at.x<0 || at.y<0 || at.x>wide || at.y>tall) return default;
            return new Vector2(at.x<Reach ? -1 : at.x>=wide-Reach ? 1 : 0,at.y<Reach ? -1 : at.y>=tall-Reach ? 1 : 0);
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
            if (LowView)
            {
                // A drag or turn orbits. A pan releases the rider before the field can move.
                Steered=input.Pan!=Vector2.zero;
                if (Laying)
                {
                    Grabbing=false;
                    Turn(input,dt);
                    return;
                }
                var drag=input.Grab && Grabbing ? (input.Pointer-lastPointer)*(180*TurnSpeed/Lens.pixelWidth) : Vector2.zero;
                Grabbing=input.Grab;
                lastPointer=input.Pointer;
                if (InEyes)
                {
                    glance.x=Mathf.Clamp(glance.x+drag.x,-YawLimit,YawLimit);
                    glance.y=Mathf.Clamp(glance.y-drag.y,-PitchLimit,PitchLimit);
                    if (input.Wheel<0 && !input.Tail || input.KeyZoom<0) LeaveEyes(beside:true);
                    return;
                }
                orbit+=drag.x+input.Spin*76*TurnSpeed*dt;
                if (tiltable) dip=Mathf.Clamp(dip-drag.y,-MostUp,MostDown);
                float before=zoomFactor;
                // Reaching the shoulder, including an inertial tail, consumes that gesture.
                if (Arrived && before==ShoulderStop && input.Wheel>0 && !input.Tail && atStop>=GestureGap) enterEyes=true;
                atStop=before==ShoulderStop && !zoom ? atStop+dt : 0;
                zoomFactor=Mathf.Clamp(before*Mathf.Exp((-.18f*input.Wheel-2.4f*input.KeyZoom*dt)*ZoomSpeed),ShoulderStop,2);
                ManuallyZoomed=manualZoom && before!=zoomFactor;
                return;
            }
            if ((Steered || (zoom && (visiting || !ZoomOnFocus))) && (gliding || turning))
                StopMotion();
            if (Steered || zoom) overview = false;
            bool anchor = input.Wheel != 0 || input.WheelAt.HasValue;
            if (Steered || ZoomOnFocus || (zoom && !anchor)) zoomAt = null;
            if (input.Grab && !Grabbing)
                held = PointerPoint(input.Pointer,out _);
            var wheelAt = input.WheelAt ?? input.Pointer;
            if (!float.IsFinite(wheelAt.x) || !float.IsFinite(wheelAt.y)) wheelAt = input.Pointer;
            if (zoom && anchor && !Steered && !ZoomOnFocus && zoomAt != wheelAt)
            {
                zoomAt = wheelAt;
                held = PointerPoint(wheelAt,out _);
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
                float t = 1-Mathf.Exp(-23*dt), height = GroundHeight(goal)+aloft;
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
                HoldPoint(input.Grab ? input.Pointer : zoomAt.Value);
            }
            // Consecutive samples about one pixel must hold the same world
            // point, even if moving the lens reveals a nearer hillside.
            if (Span == spanGoal && !zoom) zoomAt = null;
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
        public string Alarm { get; private set; }

        public void Watch(float dt, bool ready, bool overPanel)
        {
            // One long frame (loading, a stall) never counts as a second on its own.
            dt = Mathf.Min(dt,.1f);
            bool moved = !Pose.Equals(watched);
            watched = Pose;
            sinceCommand += dt;
            // A command glides for well under a second; following repeats its command every frame.
            drift = moved && !sawInput && sinceCommand > 1.5f ? drift+dt : 0;
            if (sawInput || !ready) ignored = 0;
            else if (Intent(overPanel)) { ignored += dt; sinceIgnored = 0; }
            else if ((sinceIgnored += dt) > .5f) ignored = 0;
            sawInput = false;
            Report(drift,ref reportedDrift,"moved for 1 s with no input or command");
            Report(ignored,ref reportedIgnored,"ignored 1 s of keys or wheel in a focused window");
        }

        // What the devices say the player is doing, before any gating.
        bool Intent(bool overPanel)
        {
            var key = Keyboard.current;
            if (key != null)
                foreach (var name in Bindings.Navigation)
                    if (name is not (Key.LeftShift or Key.RightShift) && !(SpinLocked && (name==Bindings.Physical(Action.TurnLeft) || name==Bindings.Physical(Action.TurnRight))) && key[name].isPressed)
                        return true;
            var mouse = Mouse.current;
            return mouse != null && !overPanel && Mathf.Abs(mouse.scroll.ReadValue().y) >= .005f;
        }

        void Report(float seconds, ref bool reported, string what)
        {
            if (seconds <= 1 || reported) return;
            reported = true;
            var pressed = System.Array.FindAll(Bindings.Navigation,name => Keyboard.current is { } key && key[name].isPressed);
            Alarm = what;
            Debug.LogWarning($"Camera watchdog: {what} at {Time.realtimeSinceStartup:F1} s; focus {Focus}, span {Span:F2}, " +
                $"bearing {Bearing:F1}, pivot {pivot:F2}, gliding {gliding}, turning {turning}, grabbing {Grabbing}, " +
                $"zoom anchor {zoomAt}, spin locked {SpinLocked}, zoom on focus {ZoomOnFocus}, " +
                $"quiet {Mathf.Max(0,quietUntil-FilmTime.Now):F2} s, keys down [{string.Join(",",pressed)}], " +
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
