using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class CameraChecks
    {
        const float Dt = 1f/60;
        static readonly Vector2 Middle = new Vector2(Battlefield.Width,Battlefield.Height)*.5f;

        public static void Run()
        {
            var map = new Battlefield(Vale.Load());
            var fog = RenderSettings.fog;
            var color = RenderSettings.fogColor;
            var mode = RenderSettings.fogMode;
            float start = RenderSettings.fogStartDistance, end = RenderSettings.fogEndDistance;
            var lens = new GameObject("Camera stability check").AddComponent<Camera>();
            var target = new RenderTexture(1280,800,0);
            try
            {
                lens.enabled = false;
                lens.targetTexture = target;
                lens.aspect = 1.6f;
                FieldCamera Rig() => new FieldCamera(lens,map) { Inset = .2f };
                foreach (District district in Enum.GetValues(typeof(District)))
                {
                    var field=district==District.Alder ? map : new Battlefield(Vale.Load(district));
                    var rig=new FieldCamera(lens,field);
                    var home=field.Layout.home;
                    var enemy=Battlefield.Mirror(home);
                    void CheckOpening()
                    {
                        var own=lens.WorldToViewportPoint(home.World(field.Elevation(home)));
                        var rival=lens.WorldToViewportPoint(enemy.World(field.Elevation(enemy)));
                        Require(own.x>0 && own.x<1 && own.y>0 && own.y<1 &&
                            Mathf.Abs(own.x-rival.x)<.001f && rival.y>own.y,
                            district+" should open over the home base looking toward its opponent");
                    }
                    CheckOpening();
                    rig.TitleShot(1);
                    rig.EndTitleShot();
                    RunFrames(rig,60);
                    CheckOpening();
                }
                Motion(Rig());
                Response(Rig());
                Commands(Rig());
                Relief(Rig(),map);
                Drag(Rig());
                StaticView(Rig(),map);
                Atmosphere(lens);
                Debug.Log("Camera stability checks passed");
            }
            finally
            {
                lens.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(lens.gameObject);
                RenderSettings.fog = fog;
                RenderSettings.fogColor = color;
                RenderSettings.fogMode = mode;
                RenderSettings.fogStartDistance = start;
                RenderSettings.fogEndDistance = end;
            }
        }

        static void Atmosphere(Camera lens)
        {
            var previous=RenderSettings.sun;
            var light=new GameObject("Haze check").AddComponent<Light>();
            try
            {
                light.type=LightType.Directional;
                light.transform.rotation=Quaternion.Euler(32,0,0);
                RenderSettings.sun=light;
                Landscape.Haze(lens,Quaternion.Euler(40,180,0),60,16);
                float facingSun=lens.backgroundColor.r;
                Require(RenderSettings.fogStartDistance>60,"haze obscured focus");
                Landscape.Haze(lens,Quaternion.Euler(40,0,0),60,16);
                Require(lens.backgroundColor.r<facingSun,"haze ignored sun direction");
                Landscape.Haze(lens,Quaternion.Euler(60,0,0),180,200);
                var wide=lens.backgroundColor;
                Landscape.Haze(lens,Quaternion.Euler(60,180,0),180,200);
                Require(lens.backgroundColor==wide,"overview changed tint on rotation");
            }
            finally
            {
                RenderSettings.sun=previous;
                UnityEngine.Object.DestroyImmediate(light.gameObject);
            }
        }

        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Camera: "+message);
        }

        static void RunFrames(FieldCamera rig,int frames,CameraInput input = default)
        {
            for (int i=0;i<frames;i++) rig.Steer(Dt,input);
        }

        static void Still(FieldCamera rig)
        {
            var before = (rig.Focus,rig.Bearing,rig.Span,rig.Lens.transform.position);
            RunFrames(rig,240,new CameraInput { Wheel = .004f });
            Require(before == (rig.Focus,rig.Bearing,rig.Span,rig.Lens.transform.position),
                "idle drift or residual scroll");
        }

        static void Response(FieldCamera rig)
        {
            const float frame=1f/120;
            rig.Center(Middle);
            Vector2 Project() => rig.Lens.WorldToScreenPoint(Middle.World(0));
            var origin=Project();
            var right=new CameraInput { Pan=Vector2.right };
            rig.Steer(frame,right);
            var first=Project();
            rig.Steer(frame,right);
            var second=Project();
            Require((first-origin).magnitude>6 && ((second-first)-(first-origin)).magnitude<.02f,
                "pan didn't reach full speed on its first frame");
            rig.Steer(frame,new CameraInput { Pan=Vector2.left });
            Require((Project()-first).magnitude<.02f,"reverse input inherited velocity");
            float span=rig.Span;
            rig.Steer(frame,new CameraInput { Wheel=1,Pointer=new Vector2(450,270) });
            Require(Mathf.Abs(rig.Span-span*Mathf.Exp(-.18f))<.001f,"wheel input left queued motion");
            Still(rig);
            rig.Overview();
            RunFrames(rig,100);
            rig.Center(Middle,true);
            Require(rig.Focus==Middle && rig.Span==span,"minimap failed to center immediately");
            Still(rig);
            Debug.Log($"Camera 120 Hz: first frame {(first-origin).magnitude:F2}px; next {(second-first).magnitude:F2}px; no pan or zoom tail");
        }

        static void Motion(FieldCamera rig)
        {
            // Project out depth so differences in terrain compensation don't
            // count as differences in the distance travelled on screen.
            var lens = rig.Lens;
            var pan = new CameraInput { Pan = Vector2.one, Fast = true };
            Vector2 Picture() => lens.WorldToScreenPoint(Middle.World(0));
            rig.Center(Middle);
            RunFrames(rig,60,pan);
            var regular = Picture();
            Still(rig);
            rig.Center(Middle);
            for (int i=0;i<30;i++)
            {
                rig.Steer(1f/120,pan);
                rig.Steer(1f/40,pan);
            }
            Require(Vector2.Distance(regular,Picture()) < .1f,"pan depends on frame cadence");
            rig.Center(Middle);
            rig.Steer(0,pan);
            Require(!rig.Steered && rig.Focus == Middle,"zero duration moved the lens");
            rig.Steer(4,pan);
            var stalled = Picture();
            rig.Center(Middle);
            rig.Steer(.05f,pan);
            Require(Vector2.Distance(stalled,Picture()) < .01f,"replayed a stalled frame");
            rig.Steer(Dt,new CameraInput { Spin = 1, KeyZoom = 1 });
            rig.Halt();
            Require(!rig.Grabbing && !rig.Steered,"halt left input active");
            Still(rig);
            rig.SpinLocked = true;
            float bearing = rig.Bearing;
            RunFrames(rig,30,new CameraInput { Spin = -1 });
            Require(!rig.Steered && rig.Bearing == bearing,"locked rotation leaked");
        }

        static void Commands(FieldCamera rig)
        {
            rig.Center(Middle);
            rig.Overview();
            RunFrames(rig,4);
            float bearing = rig.Bearing, span = rig.Span;
            rig.Steer(Dt,new CameraInput { Pan = Vector2.left });
            Require(rig.Steered && rig.Span == span && rig.Bearing == bearing,"overview fought steering");
            Still(rig);
            rig.Inspect(Middle,true);
            RunFrames(rig,180);
            Require(rig.Focus == Middle && rig.Span == 6.7f,"inspect did not settle");
            rig.ZoomOnFocus = true;
            rig.Follow(Middle);
            rig.Steer(Dt,new CameraInput { Wheel = -1, Pointer = new Vector2(960,700) });
            RunFrames(rig,120);
            Require(rig.Focus == Middle && Mathf.Abs(rig.Span-6.7f*Mathf.Exp(.18f)) < .001f,
                "follow zoom pulled off target");
            rig.ZoomOnFocus = false;
            RunFrames(rig,30,new CameraInput { KeyZoom = -1 });
            RunFrames(rig,120);
            Require(rig.Focus == Middle,"keyboard zoom drifted toward the sidebar");
            Still(rig);
        }

        static void Relief(FieldCamera rig,Battlefield map)
        {
            // Choose a point well off the pivot plane on the actual map.
            rig.Center(Middle);
            var lens = rig.Lens;
            var axis = lens.ViewportPointToRay(new Vector2((1-rig.Inset)*.5f,.5f));
            float height = axis.GetPoint((Middle.y-axis.origin.z)/axis.direction.z).y;
            float relief = 0;
            Vector3 point = default;
            Vector2 cursor = default;
            for (int y=100;y<=700;y+=50)
            for (int x=100;x<=950;x+=50)
            {
                var screen = new Vector2(x,y);
                var p = rig.Intersect(screen);
                var world = p.World(map.Elevation(p));
                if (Mathf.Abs(world.y-height) <= relief ||
                    Vector2.Distance(lens.WorldToScreenPoint(world),screen) > .03f) continue;
                relief = Mathf.Abs(world.y-height);
                point = world;
                cursor = screen;
            }
            Require(relief > .5f,"fixture lacks relief");
            for (int i=0;i<180;i++)
            {
                rig.Steer(Dt,new CameraInput { Pointer = cursor, Wheel = i<10 ? 1 : 0 });
                float slip = Vector2.Distance(lens.WorldToScreenPoint(point),cursor);
                Require(slip < .25f,$"relief slipped {slip:F3}px at frame {i}");
            }
            Require(rig.Span < 7,"did not traverse pitch transition");
            Still(rig);
            var pull = new Vector2(90,40);
            var p0 = rig.Intersect(cursor);
            var grip = p0.World(map.Elevation(p0));
            rig.Steer(Dt,new CameraInput { Pointer = cursor, Grab = true });
            rig.Steer(Dt,new CameraInput { Pointer = cursor+pull, Grab = true, Wheel = -3 });
            RunFrames(rig,120,new CameraInput { Pointer = cursor-pull });
            Require(Vector2.Distance(lens.WorldToScreenPoint(grip),cursor+pull) < .25f,
                "releasing a drag lost the active zoom anchor");
        }

        static void StaticView(FieldCamera rig,Battlefield map)
        {
            var lens = rig.Lens;
            rig.Center(map.Layout.home);
            var cursor = new Vector2(512,400);
            var before = rig.Intersect(cursor);
            lens.transform.hasChanged = false;
            RunFrames(rig,10);
            Require(!lens.transform.hasChanged && before.Equals(rig.Intersect(cursor)),
                "idle frames rewrote the lens or moved the pointer");

            map.Excavate(before-rig.North*4,before+rig.North*4);
            var after = rig.Intersect(cursor);
            Require(Vector2.Distance(before,after) > .1f,"stationary pointer missed an excavation");

            lens.aspect = 1.2f;
            rig.Steer(Dt,default);
            Vector2 center = lens.WorldToScreenPoint(rig.Focus.World(0));
            Require(Mathf.Abs(center.x-cursor.x) < .05f,"aspect change lost sidebar centering");
            RunFrames(rig,12,new CameraInput { Pan = Vector2.right, Spin = 1, KeyZoom = 1 });
            var hit = rig.Intersect(cursor);
            Require(Vector2.Distance(lens.WorldToScreenPoint(hit.World(map.Elevation(hit))),cursor) < .1f,
                "pointer retained the previous camera pose");
        }

        static void Drag(FieldCamera rig)
        {
            rig.Center(Middle);
            RunFrames(rig,12,new CameraInput { Pan = Vector2.right });
            var start = new Vector2(500,400);
            var grab = new CameraInput { Grab = true, Pointer = start, Pan = Vector2.one, Spin = 1 };
            var before = (rig.Focus,rig.Bearing);
            RunFrames(rig,15,grab);
            Require(rig.Grabbing && before == (rig.Focus,rig.Bearing),"stationary drag inherited motion");
            rig.Steer(Dt,default);
            Still(rig);
            rig.Center(Vector2.zero);
            rig.Steer(Dt,grab);
            float towardWest = Mathf.Sign(rig.Right.x);
            grab.Pointer.x += 300*towardWest;
            rig.Steer(Dt,grab);
            Require(rig.Focus.x == 0,"drag passed map boundary");
            grab.Pointer.x -= 10*towardWest;
            rig.Steer(Dt,grab);
            Require(rig.Focus.x > .1f,"drag stuck after reversing at edge");
            rig.Halt();
            Require(!rig.Grabbing && !rig.Steered,"grab survived focus loss");
            Still(rig);
        }
    }
}
