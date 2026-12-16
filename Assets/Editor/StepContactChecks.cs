using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class StepContactChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Step contact: "+message);
        }

        static void House(Structure room)
        {
            FieldView.StepRun At(float x,float z,float lift=0) =>
                new(room,room.ToWorld(new Vector2(x,z)),lift,0,0);
            FieldView.StepRun Flight(float d) => At(-.26f,2.275f-d,
                Structure.Upstairs*Mathf.Clamp01((d+.145f)/3.22f));
            Check(At(0,-4).Height==0 && Mathf.Abs(At(0,-3.13f).Height-.23f)<.001f &&
                Mathf.Abs(At(0,-2.73f).Height-.46f)<.001f,"yard, step or sill at the wrong height");
            Check(At(.36f,1).Weight==0 && At(0,-3.13f,Structure.Upstairs).Weight==0,
                "hall or upper landing inherited ground-floor contacts");
            Flight(0).Floor(-.1f,out bool landing);
            Check(landing,"the bottom of an indoor flight became yard");
            const float pitch=2.8f/11;
            var lower=Flight(1.5f*pitch-.02f);
            var upper=Flight(1.5f*pitch+.02f);
            Check(upper.Strike(lower.Distance,false)==FieldView.Beat.Right &&
                lower.Strike(upper.Distance,false)==FieldView.Beat.Left &&
                upper.Strike(lower.Distance,true)==FieldView.Beat.Left &&
                upper.Strike(upper.Distance,false)==FieldView.Beat.None &&
                upper.Strike(upper.Distance-1,false)==FieldView.Beat.None,
                "stair sounds lost the support foot or replayed on pause or a jump");
            for (int i=0;i<11;i++)
            {
                float d=(i+.5f)*pitch;
                var run=Flight(d);
                float top=.46f+.0245f+(i+1)*Structure.Upstairs/11;
                Check(run.Weight>.99f && Mathf.Abs(run.Floor(d)-top)<.001f,"missed stair cap "+i);
                if ((i&1)!=0) continue;
                bool odd=(i&2)!=0;
                var foot=run.Foot(odd);
                Check(Mathf.Abs(foot.x-d)<.001f && Mathf.Abs(foot.y-top)<.001f &&
                    foot==Flight(d-.08f).Foot(odd) && foot==Flight(d+.08f).Foot(odd),
                    "support slid on ascent or descent at "+i);
            }
            for (int i=0;i<=280;i++)
            {
                var run=Flight(i*.01f);
                var left=run.Foot(false);
                var right=run.Foot(true);
                Check(left.y>=run.Floor(left.x)-.001f && right.y>=run.Floor(right.x)-.001f,
                    "swing through a riser at "+i);
            }
            var still=Flight(1.4f);
            Check(still.Foot(true)==Flight(1.4f).Foot(true) && still.Foot(false)==Flight(1.4f).Foot(false) &&
                Mathf.Abs(still.Foot(true).y-still.Foot(false).y)>.2f,"feet not separated on pause");
        }

        static void Doorway(Battlefield map,Structure room)
        {
            var sill=new FieldView.StepRun(room,room.Doorway,0,0,0);
            var edge=room.Doorway-sill.Along*sill.Distance;
            var yard=map.Layout.Winter ? FoleyTone.Snow : FoleyTone.Turf;
            sill.Floor(0,out bool firstStep);
            Check(firstStep,room.Model+" treated the leading edge as yard");

            FieldView.StepRun Sample(float offset,FoleyTone left,FoleyTone right)
            {
                var at=edge+sill.Along*offset;
                var run=new FieldView.StepRun(room,at,0,0,0);
                void Boot(bool odd,FoleyTone expected)
                {
                    var sole=run.Foot(odd);
                    var foot=at+run.Along*(sole.x-run.Distance);
                    run.Floor(sole.x,out bool raised);
                    bool distant=FieldView.StepRun.OnStructure(map,foot,room.Id,0);
                    Check(FieldView.Tread(map,foot,raised)==expected && FieldView.Tread(map,foot,distant)==expected,
                        room.Model+" lost the "+(odd ? "right" : "left")+" boot surface at "+offset);
                }
                Boot(false,left);
                Boot(true,right);
                return run;
            }

            // Straddling the edge, entry puts weight on the forward boot.
            // Reverse across the same pair of footholds onto the yard boot.
            Sample(-.45f,yard,yard);
            var outside=Sample(-.02f,FoleyTone.Boards,yard);
            var inside=Sample(.02f,FoleyTone.Boards,yard);
            Sample(.45f,FoleyTone.Boards,FoleyTone.Boards);
            Check(inside.Strike(outside.Distance,false)==FieldView.Beat.Left &&
                outside.Strike(inside.Distance,false)==FieldView.Beat.Right &&
                inside.Strike(outside.Distance,true)==FieldView.Beat.Right &&
                outside.Strike(inside.Distance,true)==FieldView.Beat.Left &&
                outside.Strike(outside.Distance,false)==FieldView.Beat.None,
                room.Model+" missed the threshold on entry, reversal or pause");
        }

        static void Pivot()
        {
            Check(FieldView.PivotShift(-1,true,0,0,0)==Vector3.zero &&
                FieldView.PivotShift(1,false,0,1,0)==Vector3.zero,"pivot held weight outside the step");
            var front=FieldView.PivotShift(-1,true,0,.5f,90);
            var mirror=FieldView.PivotShift(1,true,0,.5f,90);
            var rear=FieldView.PivotShift(-1,false,0,.5f,90);
            Check(front.x<0 && mirror.x>0 && front.z<0 && mirror.z<0 && rear.z>0 && rear.x<0,
                "hips missed the planted boot on a staggered or mirrored stance");
            var turned=FieldView.PivotShift(-1,true,90,.5f,90);
            Check(turned==new Vector3(front.z,front.y,-front.x),"hips lost the planted boot's yaw");
            var slow=FieldView.PivotShift(-1,true,0,.5f,0);
            var fast=FieldView.PivotShift(-1,true,0,.5f,-360);
            Check(slow.y<0 && slow.y>front.y && front.y>fast.y && fast.y>=-.068f &&
                front==FieldView.PivotShift(-1,true,0,.5f,-90),"pivot compression lost turn speed or exceeded knee travel");
            var both=FieldView.PivotShift(0,false,30,.5f,180);
            Check(both.x==0 && both.z==0 && both.y<0 && both.y>=-.05f,"turn pulled off centre with both feet down");
            Check(FieldView.PivotShift(0,false,0,0,5).magnitude<.001f,"small turn visibly sank the hips");
        }

        static void Pasture(bool wheel)
        {
            var patch=new FieldEffects.Patch { Pasture=true };
            int cell=wheel ? 3 : 2;
            var root=new Vector2(.5f,.5f);
            patch.Press(cell,root,Vector2.right,wheel,0);
            float first=patch.Flattening(root,0);
            Check(first>0 && patch.Opacity(patch.Pressure(0),false)==0 &&
                patch.Flattening(root+Vector2.up*.8f,0)==0,"a single passage missed the grass or wore a broad lane");

            patch.Press(cell,root,Vector2.right,wheel,1);
            patch.Press(cell,root,Vector2.right,wheel,2);
            patch.Printed=patch.Opacity(patch.Pressure(2),false);
            patch.Press(cell,root+Vector2.up*.1f,Vector2.left,wheel,3);
            float bent=patch.Flattening(root,3);
            byte worn=patch.Opacity(patch.Pressure(3),false);
            Check(patch.Printed>0 && worn>patch.Printed && bent>first && patch.Travel==Vector2.left &&
                patch.Axis==Vector2.right && patch.Point==root,"return passage moved the lane or left grass facing forwards");
            Check(patch.Lay(3)==Vector2.right && patch.Lay(3.08f).sqrMagnitude<.1f && patch.Lay(3.2f)==Vector2.left,
                "a return pass snapped the stems or never completed the turn");

            byte fading=patch.Opacity(patch.Pressure(43),false);
            float rising=patch.Flattening(root,43);
            Check(fading>0 && fading<worn && rising>0 && rising<bent,"grass stayed pinned as the lane faded");
            patch.Pressure(0);
            Check(patch.Flattening(root,0)==rising && patch.Flattening(root,600)==0,
                "clock reset deepened the bend or prevented regrowth");
        }

        static void GrassSeam()
        {
            var root=new Vector2(4,.5f);
            var a=new FieldEffects.Patch { Pasture=true };
            var b=new FieldEffects.Patch { Pasture=true };
            a.Press(9,root-Vector2.right*.5f,Vector2.right,true,1);
            b.Press(11,root+Vector2.right*.5f,Vector2.left,true,1);
            FieldEffects.GrassBend bend=default;
            bend.Add(a,root,1);
            float single=bend.Pressure;
            bend.Add(b,root,1);
            Check(single>0 && bend.Pressure>single && bend.Pressure<=1 && bend.Lay==Vector2.zero,
                "opposing wheel passes chose one direction or opened a gap across the cell edge");
            var near=root+Vector2.right*.05f;
            bend=default;
            bend.Add(b,near,1);
            bend.Add(a,near,1);
            Check(bend.Lay.x<0 && bend.Lay.x>-.5f,"grass snapped sideways beside the overlap");

            b.Press(11,b.Point,Vector2.up,true,2);
            b.Pressure(2.06f);
            var turning=b.Lay(2.06f);
            b.Pressure(0);
            Check(turning.x<0 && turning.y>0 && b.Lay(0)==turning,"clock reset replayed a turn");
            b.Press(11,b.Point,Vector2.right,true,0);
            Check(b.Lay(0)==turning && b.Lay(1)==Vector2.right,"another pass interrupted the bend with a jump");
        }

        public static void Run()
        {
            Pivot();
            Pasture(false);
            Pasture(true);
            GrassSeam();
            var layout=Vale.Load();
            var rail=new Vale.Prop { model="SplitRail", variety="Paddock", size=1, x=31.98f, z=139.5f, yaw=90 };
            var bush=new Vale.Prop { model="Brush", size=1, x=36, z=140 };
            layout.props=new[]{rail,bush,Array.Find(layout.props,p=>p.model=="Barn")};
            var map=new Battlefield(layout);
            House(map.Structures[0]);
            House(map.Structures[1]);
            Doorway(map,map.Structures[0]);
            Doorway(map,map.Structures[2]);
            int bridge=layout.bridges[0];
            var trench=map.Structures[0].Door;
            map.Excavate(trench-Vector2.right,trench+Vector2.right);
            Check(FieldView.Tread(map,new Vector2(layout.middle[bridge],bridge),false)==FoleyTone.Boards &&
                FieldView.Tread(map,trench,false)==FoleyTone.Boards,"bridge or trench lost its boards");
            var terrace=new Structure(map.Structures.Count,"Mill","Terrace",new Vector2(210,211),32,3.6f,map.Routes);
            var mid=terrace.ToWorld(new Vector2(-.26f,.875f));
            var lower=new FieldView.StepRun(terrace,mid,Structure.Upstairs*.5f,0,0);
            var upper=new FieldView.StepRun(terrace,mid,Structure.Upstairs*1.5f,0,0);
            Check(upper.Weight>.99f && Mathf.Abs(upper.Height-lower.Height-Structure.Upstairs)<.001f,
                "upper flight dropped to the first staircase");
            var scene=new FieldView.ContactScenery();
            scene.Sync(map);
            var piece=scene.Near(rail.Point+Vector2.right*.3f,true,1);
            Check(Mathf.Abs(piece.Top-map.Natural(rail.Point)-.9895f)<.001f &&
                Mathf.Abs(piece.Closest(rail.Point).x-rail.x+.094f)<.001f,"missed a rotated top rail across cells");
            Check(scene.Near(bush.Point,false,1).Radius>0 && scene.Near(bush.Point,false,0).Radius==0,
                "contact disagrees with foliage setting");
            map.Cleared.Add((rail,1,1,Vector2.right));
            map.Cleared.Add((bush,1,1,Vector2.up));
            scene.Sync(map);
            Check(scene.Near(rail.Point,true,1).Radius==0 && scene.Near(bush.Point,false,1).Radius==0,
                "cleared scenery still supports a limb");
            map.Fence(Works.Sandbags,rail.Point-Vector2.up,rail.Point+Vector2.up);
            scene.Sync(map);
            Check(Mathf.Abs(scene.Near(rail.Point,true,1).Top-map.Natural(rail.Point)-1.17f)<.001f,
                "replacement wall did not follow its own pad");
        }
    }
}
