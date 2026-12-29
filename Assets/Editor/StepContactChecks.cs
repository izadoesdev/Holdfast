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
            var upper=Flight(1.5f*pitch+.02f);
            Check(upper.Surface==FieldView.StepRun.SurfaceOf(room,1,true) && At(0,-3.13f).Surface==FoleyTone.Tile,
                room.Model+" lost the upstairs floor on its flight or the hard threshold at the door");
            for (int i=0;i<11;i++)
            {
                float d=(i+.5f)*pitch;
                var run=Flight(d);
                float top=.46f+.0245f+(i+1)*Structure.Upstairs/11;
                Check(run.Weight>.99f && Mathf.Abs(run.Floor(d)-top)<.001f,"missed stair cap "+i);
                Check(run.Floor(d-.08f)==run.Floor(d+.08f) && run.Floor(d-.15f)<run.Floor(d),
                    "stair cap did not hold between edges at "+i);
                float edge=i*pitch,lower=run.Floor(edge-.05f),toe=lower+.018f;
                Check(Mathf.Abs(run.SoleGap(edge+.001f,toe)-.018f)<.001f &&
                    Mathf.Abs(run.SoleGap(edge+.001f,top))<.001f &&
                    run.SoleGap(edge+.026f,toe)<0,
                    "sole confused the underside of the stair cap with its top or riser at "+i);
            }
        }

        static void Doorway(Battlefield map,Structure room)
        {
            var sill=new FieldView.StepRun(room,room.Doorway,0,0,0);
            var edge=room.Doorway-sill.Along*sill.Distance;
            var yard=FoleyTone.Turf;
            var ground=new LandingSurface();
            sill.Floor(0,out bool firstStep);
            Check(firstStep,room.Model+" treated the leading edge as yard");

            foreach (var offset in new[]{-.45f,-.02f,.02f,.45f})
            {
                var foot=edge+sill.Along*offset;
                var run=new FieldView.StepRun(room,foot,0,0,0);
                float top=run.Floor(run.Distance,out bool raised);
                var body=foot.World(run.Height);
                ground.Sample(map,body,true,0,true);
                ground.Stairs(run,foot);
                float sole=ground.WalkFloor(body,out bool onStep);
                Check(onStep==raised && Mathf.Abs(sole-top)<.002f,room.Model+" misplaced a foot at the sill");
                if (onStep) Check(ground.Underfoot(room,0)==FoleyTone.Tile,room.Model+" lost the hard threshold");
                ground.Stairs(default,foot);
                Check(ground.WalkFloor(body,out _)==run.Height,"left a tread active on a level floor");
                Check(ground.Underfoot(room,0)==FieldView.StepRun.SurfaceOf(room,0),"kept the threshold sound inside");
                var expected=offset<0 ? yard : FoleyTone.Boards;
                bool distant=FieldView.StepRun.OnStructure(map,foot,room.Id,0);
                Check(FieldView.Tread(map,foot,raised)==expected && FieldView.Tread(map,foot,distant)==expected,
                    room.Model+" lost the threshold at "+offset);
            }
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

        static void LowDoor()
        {
            foreach (var up in new[]{Vector3.up,new Vector3(.6f,.8f,0)})
            {
                var outward=Vector3.forward;
                var edge=new Vector3(1,2,3);
                var roof=new FieldView.Lintel(edge,up,outward);
                var pivot=edge-up*.4f-outward*.6f;
                var head=pivot+up*.6f;
                var bend=roof.Bend(pivot,head,.15f);
                var bowed=pivot+Turn.Rot(bend,head-pivot);
                Check(Vector3.Dot(bowed-head,outward)>0 && Mathf.Abs(Vector3.Dot(bowed-edge,up)+.15f)<.001f,
                    "helmet did not duck under the lintel");
                Check(roof.Excess(head+outward*2,.15f)==0 && roof.Excess(head,0)>0,
                    "the pack and helmet cleared the roof together");
                Check(roof.Bend(pivot+outward*2,head+outward*2,.15f)==Turn.None,"stayed bent outside the hull");
            }
        }

        static void Fallen()
        {
            var sole=new FieldView.BootSole(0,1);
            var limbs=new FieldView.Limb[1];
            foreach (float floor in new[]{-1f,0f,1f})
            {
                var arm=new FieldView.Limb(new Vector3(0,floor+.1f,0),new Vector3(.4f,floor+.2f,0),.08f);
                limbs[0]=arm;
                var from=new Vector2(-.3f,.2f);
                var to=new Vector2(.7f,.2f);
                Check(sole.Free(limbs,from) && sole.Free(limbs,to) && sole.Crosses(limbs,from,to),
                    "the toe crossed an arm between two clear landings");
                Check(!sole.Crosses(limbs,from+Vector2.up,to+Vector2.up),"a clear swing lifted over a distant arm");
                var over=new Vector2(.2f,.2f);
                float blocked=sole.BlockedRadius(arm,over);
                Check(blocked>0 && !sole.Free(limbs,over+Vector2.up*(blocked-.001f)) &&
                    sole.Free(limbs,over+Vector2.up*(blocked+.001f)),"the search skipped the nearest clear landing");
                Check(Mathf.Abs(sole.Above(limbs,over)-floor-.23f)<.0001f,"the leading toe missed the arm");
                float top=arm.Top(new Vector2(.2f,.04f),.05f);
                Check(Mathf.Abs(top-floor-.23f)<.0001f,"a sole over a sloping arm missed its height");
                Check(float.IsNegativeInfinity(arm.Top(new Vector2(.54f,0),.05f)),"a boot beyond the wrist still lifts");
                var shin=new FieldView.Limb(Vector3.up*(floor+.4f),Vector3.up*floor,.08f);
                Check(Mathf.Abs(shin.Top(Vector2.zero,.05f)-floor-.48f)<.0001f,"a vertical shin lost the knee");
                // Neighbouring cells can return the same limbs in either order. Always clear the higher one.
                var both=new[]{arm,shin};
                for (int order=0;order<2;order++)
                {
                    Check(!sole.Free(both,Vector2.zero) && Mathf.Abs(sole.Above(both,Vector2.zero)-floor-.48f)<.0001f,
                        "the first limb hid the higher one");
                    Array.Reverse(both);
                }
            }
        }

        public static void Run()
        {
            LowDoor();
            Fallen();
            Pasture(false);
            Pasture(true);
            GrassSeam();
            var layout=Vale.Load();
            var rail=new Vale.Prop { model="SplitRail", variety="Paddock", size=1, x=31.98f, z=139.5f, yaw=90 };
            var bush=new Vale.Prop { model="Hawthorn0", size=1, x=36, z=140 };
            layout.props=new[]{rail,bush,Array.Find(layout.props,p=>p.model=="Barn")};
            var map=new Battlefield(layout);
            House(map.Structures[0]);
            House(map.Structures[1]);
            foreach (bool desert in new[]{false,true})
            {
                var room=new Structure(0,"Tenement",null,map.Size.Center,0,4,map.Routes,desert);
                var step=room.ToWorld(new Vector2(-.26f,.875f));
                var flight=new FieldView.StepRun(room,step,Structure.Upstairs*.5f,0,0);
                Check(FieldView.StepRun.SurfaceOf(room,0)==FoleyTone.Tile &&
                    FieldView.StepRun.SurfaceOf(room,1)==(desert ? FoleyTone.Concrete : FoleyTone.Boards) &&
                    flight.Surface==(desert ? FoleyTone.Concrete : FoleyTone.Stair),
                    "the floor or the stairs lost the building's surface");
            }
            Doorway(map,map.Structures[0]);
            Doorway(map,map.Structures[2]);
            var trench=map.Structures[0].Door;
            map.Excavate(trench-Vector2.right,trench+Vector2.right);
            Check(FieldView.Tread(map,trench,false)==FoleyTone.Boards,"trench lost its boards");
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
            map.Cleared.Add((rail,1,1,Vector2.right,false));
            map.Cleared.Add((bush,1,1,Vector2.up,false));
            scene.Sync(map);
            Check(scene.Near(rail.Point,true,1).Radius==0 && scene.Near(bush.Point,false,1).Radius==0,
                "cleared scenery still supports a limb");
            map.Fence(Works.Sandbags,rail.Point-Vector2.up,rail.Point+Vector2.up);
            scene.Sync(map);
            Check(Mathf.Abs(scene.Near(rail.Point,true,1).Top-map.Natural(rail.Point)-Battlefield.BagHeight)<.001f,
                "replacement wall did not follow its own pad");
        }
    }
}
