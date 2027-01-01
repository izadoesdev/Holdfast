#if !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using InputSystem=UnityEngine.InputSystem.InputSystem;
using Key=UnityEngine.InputSystem.Key;
using LowLevel=UnityEngine.InputSystem.LowLevel;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        // Check both directions at an off-centre pixel. A lens offset can move
        // the picture and the picked ground without touching Focus or Span.
        internal static System.Action<string> SteadyField()
        {
            Vector2 cursor=lens.ViewportToScreenPoint(new Vector3(.37f,.54f));
            var ground=rig.Intersect(cursor);
            var mark=ground.World(game.Map.Elevation(ground));
            var pixel=lens.WorldToScreenPoint(mark);
            var pose=(rig.Focus,rig.Bearing,rig.Pivot,rig.Span);
            return window => {
                var drift=Vector2.Distance(pixel,lens.WorldToScreenPoint(mark));
                var miss=Vector2.Distance(ground,rig.Intersect(cursor));
                Require(pose==(rig.Focus,rig.Bearing,rig.Pivot,rig.Span) && drift<1 && miss<rig.Span/lens.pixelHeight ?
                    null : $"{window} moved the field {drift:F4}px and cursor target {miss:F4}m");
            };
        }

        static IEnumerator InspectFor(Vector2 at,bool person,int frames)
        {
            rig.Inspect(at,person);
            return Frames(frames);
        }

        static IEnumerator FrameFor(Vector2 at,float span,int frames)
        {
            rig.Frame(at,span);
            return Frames(frames);
        }

        static IEnumerator CenterFor(Vector2 at,int frames,bool fieldZoom=false)
        {
            rig.Center(at,fieldZoom);
            return Frames(frames);
        }

        // Five notches reach the closest look. The plain map leads into the field after its second.
        internal static IEnumerator ZoomStreet(Vector2 cursor,int notches)
        {
            for (int i=0;i<notches;i++)
            {
                yield return PointFor(cursor,rig.ReverseWheel ? -3 : 3);
            }
            Point(cursor);
            yield return SettleChart();
        }

        // The map eases to its zoom in seconds, not in frames.
        static IEnumerator SettleChart()
        {
            double limit=Time.realtimeSinceStartupAsDouble+3;
            do yield return null; while (hud.ChartZooming() && Time.realtimeSinceStartupAsDouble<limit);
        }

        static IEnumerator ResumeAt(Vector2 at,float span)
        {
            if (!field.Paused) field.Act(Action.Pause);
            yield return Settle(at,span);
            field.Act(Action.Pause);
        }

        static IEnumerator Escape() => PressKey(Key.Escape);

        static IEnumerator OrderShortcut(Action action,int id=0)
        {
            var keys=field.Prefs.Keys;
            var key=keys.Physical(action,id);
            return keys.Shifted(action,id) ? PressKey(Key.LeftShift,key) : PressKey(key);
        }

        static IEnumerator PressKey(params Key[] chord)
        {
            yield return HoldKeys(1,chord);
            yield return HoldKeys(1);
        }

        static IEnumerator OpenSpeeds(bool aiming=false)
        {
            yield return PointFor(hud.SpeedDial(),right:aiming,frames:2);
        }

        internal static IEnumerator HoverUnits()
        {
            yield return PointFor(hud.UnitsButton(),frames:2);
            Require(hud.UnitShortcuts()>0 ? null : "Hovering Units did not expose the quick roster");
        }

        static IEnumerator OpenSupport()
        {
            yield return Click(hud.RecruitButton());
            Require(hud.Keys && hud.Tab==2 ? null : "Recruit missed the infantry page");
            yield return Click(Action.Tab,FieldHud.SupportTab);
            Require(hud.OpenPanel==Action.Support ? null : "Support tab did not open");
        }

        static IEnumerator ChooseLayer(Action action,int id=0)
        {
            yield return Click(Action.MapOptions);
            Require(hud.LayersOpen ? null : "Map layers did not open");
            yield return Click(hud.LayerPoint(action,id));
            Require(!hud.LayersOpen ? null : "Map layers did not close on selection");
        }

        static IEnumerator TapWithKeys(Vector2 at,params Key[] chord)
        {
            Point(at,left:true);
            Point(at);
            yield return PressKey(chord);
        }

        // Ease in log zoom so the close end of the move doesn't rush past.
        static void PullBack(int frame,Vector2 from,Vector2 to,float near,float far)
        {
            const int duration=64;
            if (frame<0 || frame>duration) return;
            float t=Mathf.SmoothStep(0,1,frame/(float)duration);
            rig.Frame(Vector2.Lerp(from,to,t),near*Mathf.Pow(far/near,t));
        }

        static void SendKeys(params Key[] keys) =>
            InputSystem.QueueStateEvent(keyboard,new LowLevel.KeyboardState(keys));

        static IEnumerator HoldKeys(int frames,params Key[] keys)
        {
            SendKeys(keys);
            return Frames(frames);
        }

        static IEnumerator ActFor(Action action,int id=0,int frames=1)
        {
            field.Act(action,id);
            return Frames(frames);
        }

        static IEnumerator Click(Action action,int id=0) => Click(hud.ControlCenter(action,id));

        // The men in a house answer first. Its own panel comes behind the last of them.
        static IEnumerator OpenHouse(Structure house)
        {
            for (int i=0;i<=game.OwnDesk.Units.Count && field.House!=house;i++) yield return ActFor(Action.Structure,house.Id,frames:4);
        }

        static IEnumerator RightClick(Vector2 at)
        {
            yield return PointFor(at,right:true);
            yield return PointFor(at);
        }

        static IEnumerator PointFor(Vector2 at,float wheel=0,bool left=false,bool middle=false,bool right=false,int frames=1)
        {
            Point(at,wheel,left,middle,right);
            return Frames(frames);
        }

        static void Point(Vector2 at,float wheel = 0,bool left = false,bool middle = false,bool right = false,Vector2 slide = default)
        {
            var state=new LowLevel.MouseState{ position=at, delta=slide, scroll=new Vector2(0,wheel) };
            if (left) state=state.WithButton(LowLevel.MouseButton.Left);
            if (middle) state=state.WithButton(LowLevel.MouseButton.Middle);
            if (right) state=state.WithButton(LowLevel.MouseButton.Right);
            InputSystem.QueueStateEvent(mouse,state);
        }

        // Only the way the hand goes, as a held pointer reports it.
        static IEnumerator MoveMouse(Vector2 by)
        {
            Point(mouse.position.ReadValue(),slide:by);
            return Frames(2);
        }

        static void PressRight(Vector2 at) => Point(at,right:true);

        internal static IEnumerator RefocusRight(Vector2 at)
        {
            var focus=FieldGame.FocusOverride;
            try
            {
                FieldGame.FocusOverride=false;
                yield return null;
                // The mouse reports the held button before the window reports focus.
                yield return PointFor(at,right:true);
            }
            finally { FieldGame.FocusOverride=focus; }
            yield return Laid();
            Require(field.Pointer==at && !field.Aiming && mouse.rightButton.isPressed ?
                null : "Focus lost the held secondary button or its pointer");
        }

        static IEnumerator Click(Vector2 at,bool shift=false,bool sameFrame=false,Func<Vector2> pressPoint=null)
        {
            var held=new LowLevel.KeyboardState(shift ? new[]{Key.LeftShift} : new Key[0]);
            InputSystem.QueueStateEvent(keyboard,held);
            yield return PointFor(at,frames:2);
            if (pressPoint!=null) at=pressPoint();
            Point(at,0,true);
            if (!sameFrame) yield return null;
            yield return PointFor(at);
            yield return HoldKeys(1);
        }

        internal static IEnumerator Drag(Vector2 from,Vector2 to)
        {
            yield return PointFor(from);
            yield return PointFor(from,0,true);
            for (int i=1;i<=10;i++) { yield return PointFor(Vector2.Lerp(from,to,i/10f),0,true); }
            yield return PointFor(to,frames:2);
        }

        // Frame-to-frame motion of each mark against the motion of the unit it
        // stands for. A hop is a change of place in the layout; the glide
        // after one is reported on its own.
        sealed class Steadiness
        {
            readonly string name;
            readonly Dictionary<int,(Vector2 mark,Vector2 unit,int hops,int since)> last=new();
            readonly List<float> steady=new(), glide=new();
            readonly Dictionary<int,int> hops=new();
            readonly System.Text.StringBuilder events=new();
            int frame=-1, worstId=-1, worstFrame=-1;
            float worst=float.MinValue, worstUnit;
            public Steadiness(string name) => this.name=name;

            public void Add(int id,bool on,Vector2 mark,Vector2 unit,int hopCount,bool gliding)
            {
                if (id==0) ++frame;
                if (!on) { last.Remove(id); return; }
                if (last.TryGetValue(id,out var was))
                {
                    int since=hopCount!=was.hops ? 0 : was.since+1;
                    if (hopCount!=was.hops)
                    {
                        hops[id]=(hops.TryGetValue(id,out int n) ? n : 0)+hopCount-was.hops;
                        if (events.Length<600) events.Append($" unit {id} at frame {frame};");
                    }
                    // How much farther the mark moved than its unit did.
                    float moved=(mark-was.mark).magnitude, own=(unit-was.unit).magnitude;
                    float excess=moved-own;
                    if (gliding || since<2) glide.Add(moved);
                    else
                    {
                        steady.Add(excess);
                        if (excess>worst) { worst=excess; worstId=id; worstFrame=frame; worstUnit=own; }
                    }
                    last[id]=(mark,unit,hopCount,since);
                }
                else last[id]=(mark,unit,hopCount,99);
            }

            public void Report(float limit,int hopLimit)
            {
                steady.Sort();
                glide.Sort();
                int worstHops=0, total=0;
                foreach (var n in hops.Values) { worstHops=Mathf.Max(worstHops,n); total+=n; }
                float p99=steady.Count>0 ? steady[steady.Count*99/100] : 0, max=steady.Count>0 ? steady[steady.Count-1] : 0;
                float glideMax=glide.Count>0 ? glide[glide.Count-1] : 0;
                Debug.Log($"ZOOM {name}: {steady.Count} steady samples; a mark moved beyond its unit's own motion by p99 {p99:F2} px, "+
                    $"max {max:F2} px (unit {worstId}, frame {worstFrame}, unit moved {worstUnit:F2} px); "+
                    $"{total} hops (most for one unit {worstHops}):{events} {glide.Count} gliding samples, largest step {glideMax:F2} px");
                Require(steady.Count>100 ? null : name+": too few samples");
                Require(max<=limit ? null : $"{name}: a mark jumped {max:F2} px beyond its unit");
                Require(worstHops<=hopLimit ? null : $"{name}: a mark hopped {worstHops} times");
            }
        }
    }
}
#endif
