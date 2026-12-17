using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    public static class MoteContactChecks
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Loose debris: "+reason);
        }

        static void SpriteLayers()
        {
            var mesh=new Mesh();
            var smoke=new Mesh();
            try
            {
                var indices=new List<ushort>();
                var points=new List<FieldEffects.TintVertex>();
                var clouds=new List<FieldEffects.CloudVertex>();
                var glow=new Color(3,.2f,.1f,.75f);
                FieldEffects.Upload(mesh,points,indices);
                FieldEffects.Upload(smoke,clouds,indices);
                Check(mesh.vertexCount==8192 && smoke.vertexCount==8192 &&
                    mesh.GetIndexCount(0)==0 && smoke.GetIndexCount(0)==0,"effect layers drew their reserve on load");
                // Grow across a buffer boundary, shrink to one quad, clear,
                // then repopulate on the opposite side of the field.
                foreach (int count in new[]{0,4,512,516,8192,8196,12288,32772,60000,4,0,0,8})
                {
                    points.Clear();
                    for (int i=0;i<count;i++)
                        points.Add(new(new Vector3(i%2,(i>>1)%2,count),glow));
                    int capacity=mesh.vertexCount;
                    FieldEffects.Upload(mesh,points,indices);
                    Check((count<=capacity ? mesh.vertexCount==capacity : mesh.vertexCount>=Math.Min(capacity*2,60000)) &&
                        mesh.vertexCount<=ushort.MaxValue && mesh.indexFormat==UnityEngine.Rendering.IndexFormat.UInt16 &&
                        mesh.GetIndexCount(0)==count/4*6,"wrong effect buffer growth, index format or active draw range");
                    if (count==0) continue;
                    var tris=mesh.triangles;
                    Check(tris[^1]==count-1 && mesh.colors[count-1]==glow && mesh.bounds.center==new Vector3(.5f,.5f,count)
                        && mesh.bounds.size==new Vector3(1,1,0),"stale sprite bounds, tint or topology");
                }
                foreach (var point in points) clouds.Add(new(point.Position,glow,new Vector4(1,0,4,.25f)));
                FieldEffects.Upload(smoke,clouds,indices);
                var uv=new List<Vector4>();
                smoke.GetUVs(0,uv);
                Check(smoke.bounds==mesh.bounds && smoke.colors[0]==glow && uv[7]==new Vector4(1,0,4,.25f),
                    "smoke lost its position, tint, radius or phase");
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); UnityEngine.Object.DestroyImmediate(smoke); }
        }

        static void WallOpacity()
        {
            var colors=new Color32[20];
            var runs=new List<(int start,int end)>();
            void Set(int q,byte alpha) => FieldEffects.WallAlpha(colors,q*4,alpha,runs);
            Set(1,0);
            Check(runs.Count==0,"an invisible scar queued another upload");
            Set(1,230); Set(2,150); Set(4,210); Set(0,90);
            Check(runs.Count==3 && runs[0]==(4,10) && runs[1]==(16,18) && runs[2]==(0,2) &&
                colors[4].a==230 && colors[5].a==230 && colors[6].a==0 && colors[8].a==150,
                "wall tint crossed a clean quad, wrapped through the ring or colored its rim");
            runs.Clear();
            Set(1,230); Set(2,0); Set(2,0);
            Check(runs.Count==1 && runs[0]==(8,10) && colors[8].a==0 && colors[9].a==0,
                "a changed wall hid an unrelated mark or resent an unchanged one");
            runs.Clear();
            FieldEffects.ScarRange(runs,8,4);
            FieldEffects.ScarRange(runs,12,4);
            Set(4,0); Set(0,0);
            Check(runs.Count==2 && runs[0]==(8,18) && runs[1]==(0,2),
                "an excavation lost the outer ground tint or wrapped a wall upload through clean marks");
        }

        static void FrameEvents()
        {
            const int end=500;
            var pending=new Shell(Vector3.up,Vector3.zero,1,end-40,40,true,false,false);
            var visible=pending.Seen(true);
            var instant=new Shell(Vector3.zero,Vector3.zero,1,end,0,false,true,false);
            var reported=new Grenade(Vector3.zero,Vector3.zero,0,end-Grenade.Fuse);
            static FieldEffects.FrameEvents Between(int previous,float from,int now,float to) =>
                new(previous,previous+from,now,now+to);

            var first=Between(-1,0,end,0);
            Check(first.Changed && first.Launch(end) && !first.Burst(visible,false) && !first.Landing(end),
                "first display replayed an impact or missed a new launch");
            var rewind=Between(end,0,end-1,.5f);
            Check(rewind.Changed && !rewind.Published(end-1) && !rewind.Landing(end-1),"rewind replayed an impact");
            var edge=Between(end-1,.5f,end-1,1);
            Check(edge.Changed && edge.Landing(end) && !edge.Burst(pending,true) && !edge.Published(reported.Explosion) &&
                FieldEffects.BurstAge(reported.Explosion,end-1,end)<0,
                "interpolation must finish a known flight without consuming the next tick's bursts");
            var handoff=Between(end-1,1,end,0);
            Check(handoff.Changed && handoff.Launch(end) && !handoff.Landing(end) &&
                handoff.Burst(visible,false) && handoff.Burst(instant,false) && handoff.Published(reported.Explosion) &&
                !handoff.Burst(pending,false) && handoff.Burst(pending,true) &&
                FieldEffects.ImpactHeat(FieldEffects.BurstAge(reported.Explosion,end,end))>0,
                "equal display time lost a newly visible event, repeated a landing or bypassed visibility");
            var pause=Between(end,0,end,0);
            var resume=Between(end,0,end,.5f);
            Check(!pause.Changed && !resume.Changed && !Between(end,.5f,end,.99f).Changed &&
                !pause.Burst(visible,false) && !resume.Burst(visible,true) && !resume.Landing(end),
                "pause, resume or reveal repeated an effect");
            var replay=Between(end-1,.5f,end,.25f);
            Check(replay.Landing(end) && replay.Burst(visible,false) && !Between(end,.25f,end+1,0).Burst(visible,false),
                "ordinary playback after rewinding must emit exactly once");
            var skipped=Between(end-1,1,end+1,.25f);
            Check(skipped.Burst(visible,false) && !skipped.Landing(end) && !skipped.Published(end+2),
                "catch-up lost the published burst, repeated a landing or emitted a future event");
        }

        static void CollapseReuse(in FieldEffects.TumblingPiece piece)
        {
            var slots=new FieldEffects.CollapseSlots();
            for (int i=0;i<16;i++) slots.Add(Vector3.right*i,i,2);
            var first=slots[0].pieces;
            var middle=slots[7].pieces;
            first[0]=middle[9]=piece;
            slots.RemoveAt(7);
            slots.Add(Vector3.left,16,3);
            Check(slots[7].tick==8 && slots[15].pieces==middle && middle[9].Flight.Hit==0 &&
                first[0].Flight.Hit>0,"expiry retained a fragment or cleared a surviving collapse");
            slots.Add(Vector3.up,17,4);
            Check(slots.Count==16 && slots[0].tick==1 && slots[14].pieces==middle &&
                slots[15].pieces==first && first[0].Flight.Hit==0 && slots[15].origin==Vector3.up,
                "eviction lost the newest collapse or reused an old flight");
        }

        static void SmokeOrder()
        {
            // Compare every emitted quad's place in the draw against a
            // back-to-front reference, reusing buffers across camera turns.
            var order=new FieldEffects.Depth[2049];
            var scratch=new FieldEffects.Depth[order.Length];
            var offsets=new int[256];
            var distances=new float[order.Length];
            var expected=new int[order.Length];
            var compare=Comparer<int>.Create((a,b) =>
            {
                int depth=distances[b].CompareTo(distances[a]);
                return depth!=0 ? depth : a-b;
            });
            foreach (int count in new[]{1389,1,255,256,2048,2049,513,0,1389})
            foreach (float sign in new[]{1f,-1f})
            {
                for (int i=0;i<count;i++)
                {
                    float distance=i%11<2 ? (i%2==0 ? 0f : -0f) : i%3==0 ? 11 : Mathf.Sin(i)*430;
                    distances[i]=sign*distance;
                    expected[i]=i;
                    order[i]=new FieldEffects.Depth(distances[i],i);
                }
                Array.Sort(expected,0,count,compare);
                FieldEffects.Depth.Sort(order,count,scratch,offsets);
                for (int i=0;i<count;i++)
                    Check(order[i].Index==expected[i],"smoke or debris changed depth order during a turn");
            }
        }

        static void BurstMotion()
        {
            float grenade=BlastCharge.Grenade.PressureRadius, mortar=BlastCharge.Mortar.PressureRadius;
            float close=FieldEffects.ShakeStrength(.25f,grenade,1,grenade);
            Check(close>0 && close<FieldEffects.ShakeStrength(.25f,grenade,1,mortar) &&
                FieldEffects.ShakeStrength(.25f,grenade*2,1,grenade)==0 &&
                FieldEffects.ShakeStrength(.25f,mortar*2,1,mortar)==0 &&
                FieldEffects.ShakeStrength(0,mortar*2,1,grenade)==1,
                "camera shake escaped the pressure front or lost its centre kick at map zoom");
            var at=new Vector3(28,2,144);
            var earth=new FieldEffects.Wave(at,500,1,FieldEffects.BurstMedium.Soil);
            var road=new FieldEffects.Wave(at,500,1,FieldEffects.BurstMedium.Hard);
            var snow=new FieldEffects.Wave(at,500,1.4f,FieldEffects.BurstMedium.Powder);
            var roof=new FieldEffects.Wave(at,500,1,FieldEffects.BurstMedium.Elevated);
            var wake=new FieldEffects.Wave(at,500,1);
            Check(earth.Loose && snow.Loose && !road.Loose && !roof.Loose &&
                !roof.Sample(503,out _,out _) && roof.ColumnLife>0 &&
                wake.Sample(503,out _,out _) && wake.ColumnLife==0,
                "an elevated burst displaced the ground or a vehicle wake doubled its smoke");

            var fan=earth.Fan(0);
            var next=earth.Fan(1);
            Check(fan.y!=next.y && fan.Ground().sqrMagnitude!=next.Ground().sqrMagnitude,
                "all the earth reached the same height or radius");
            Check(!snow.Sample(564,out _,out _) && snow.ColumnLife>64*Skirmish.Step,
                "the pressure front should settle while its smoke still drifts");
            Vector3 Head(int tick,out float fade)
            {
                float seconds=(tick-earth.Born)*Skirmish.Step;
                earth.Column(seconds,out float rise,out fade);
                return earth.Head(fan,seconds,rise);
            }
            var early=Head(502,out _);
            var high=Head(509,out float dense);
            var drift=Head(545,out float thinning);
            var tail=Head(590,out float faint);
            float Heat(int tick) => FieldEffects.ImpactHeat((tick-earth.Born)*Skirmish.Step);
            float ember=Heat(504);
            Check(Heat(499)==0 && Heat(500)>Heat(502) && Heat(502)>ember && ember>0 &&
                Heat(506)==0 && Heat(504)==ember && early.y>at.y,
                "the flash must start at contact, cool as the spray rises and leave the column unlit on replay");
            Check(high.y>early.y && dense>thinning && thinning>faint && faint>0 &&
                Vector3.Dot(tail-drift,Battlefield.Breeze)>0 && !earth.Sample(545,out _,out _),
                "smoke must rise, separate from the ground and thin downwind");
            float age=9*Skirmish.Step;
            earth.Column(age,out float lift,out _);
            float radius=earth.FlashRadius(lift);
            Check(snow.FlashRadius(lift)>radius && snow.FlashRadius(lift)<radius*snow.Scale &&
                earth.GroundDust(age)>earth.GroundDust(2) && earth.GroundDust(2)>0 &&
                earth.GroundDust(3)==0 && earth.ColumnLife>3,
                "oversized flash or low dust persisted with the rising column");
            Check(road.Head(fan,age,lift).y<high.y && snow.Head(fan,age,lift).y>high.y &&
                Head(509,out float replay)==high && replay==dense,
                "material, scale or replay changed the motion unexpectedly");
        }

        static void ContactShade(Battlefield map)
        {
            // The chassis is still level as the leading wheel reaches the
            // grade. Turning across it must bring contact back under the hub.
            var at=new Vector2(37,144);
            float floor=map.Natural(at);
            var hub=at.World(floor+.6f);
            var climb=Footing.TyreContact(map,hub,Vector3.back,Vector3.up,.6f,out var run);
            var across=Footing.TyreContact(map,hub,Vector3.right,Vector3.up,.6f,out _);
            Check(climb.x>hub.x && Mathf.Abs(run.y/run.x-.25f)<.001f &&
                Mathf.Abs((hub-climb).magnitude-.6f)<.001f && across==at.World(floor) &&
                Footing.TyreContact(map,hub,Vector3.back,Vector3.up,.6f,out _)==climb,
                "tyre contact missed the grade or drifted after steering back");

            var up=Vector3.Cross(run,Vector3.back);
            float stroke=Footing.SeatTyre(map,hub,Vector3.back,Vector3.up,up,.6f,out var sole,out _);
            Check(stroke>0 && Mathf.Abs(sole.y-map.Natural(sole.Ground()))<.001f &&
                Mathf.Abs((hub+up*stroke-sole).magnitude-.6f)<.001f,"suspension lost the tyre tangent on a grade");
            var bridge=new Vector2(map.Layout.middle[108],108);
            float Seat(Vector2 p,float height) => Footing.SeatTyre(map,p.World(Battlefield.DeckHeight+.6f+height),
                Vector3.back,Vector3.up,Vector3.up,.6f,out _,out _);
            var board=bridge+Vector2.up*AxleLayout.Truck.HalfTrack;
            Check(Seat(board,0)>.08f && Seat(board,.5f) is <0 and >-.5f && Mathf.Abs(Seat(bridge,0))<.001f,
                "tyre missed the wheel boards, overstretched or kept the raised deck height between them");

            // Only the sidecar climbs the bank. Its wheel is aft of centre,
            // so a symmetric fit would pitch both bike wheels off the flat.
            var edge=new Vector2(33,144);
            Vector3[] bike={new(-.4f,0,-.7f),new(-.4f,0,.7f),new(.5f,0,.2f)};
            float level=map.Natural(edge);
            var bed=new FieldView.WheelBed(bike).Fit(map,edge,Quaternion.identity,level);
            foreach (var wheel in bike)
            {
                var patch=edge.World(level+bed.z)+Quaternion.Euler(bed.x,0,bed.y)*wheel;
                Check(Mathf.Abs(patch.y-map.Natural(patch.Ground()))<.003f,"sidecar lifted a wheel at the bank");
            }

            var heel=at.World(floor);
            var front=at+Vector2.right*.2f;
            var toe=front.World(map.Natural(front));
            float top=toe.y;
            Check(FieldView.SoleContact(ref heel,ref toe,floor,top,1)==1 && heel!=toe,
                "a boot planted along the slope lost one end");
            Check(FieldView.SoleContact(ref heel,ref toe,floor,top+.23f,1)==1 && toe==heel,
                "a higher tread took weight through the toe before it landed");
            heel.y+=.06f;
            toe.y=heel.y;
            float lift=FieldView.SoleContact(ref heel,ref toe,floor,floor,1);
            heel.y=toe.y=floor+.15f;
            Check(lift>0 && lift<1 && FieldView.SoleContact(ref heel,ref toe,floor,floor,1)==0,
                "a lifting boot kept a full shadow or failed to release");
        }

        static void VehicleContact(Battlefield map)
        {
            var model=Profile.Roster[(int)Role.Mole];
            var copy=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Field/Models/"+model.FreeModel));
            try
            {
                var rig=new FieldView.VehicleRig(copy.transform,model.Model,model.FreeModel);
                var corner=rig.Axles[0];
                var turn=Quaternion.Euler(0,45,0);
                rig.FacingStep=(turn*Vector3.back-Vector3.back).Ground();
                Check(rig.Rolling && (corner.Ground()+rig.PatchStep(corner.x,corner.z)-(turn*corner).Ground()).sqrMagnitude<.000001f,
                    "a pivot left the contact at the previous corner");
                rig.FacingStep=Vector2.zero;
                Check(!rig.Rolling && rig.PatchStep(corner.x,corner.z)==Vector2.zero,"a stopped track still swept the ground");

                var at=new Vector2(26,144);
                var unit=new Section(0,1,model,"Rig",at,-1,map,0).Leader;
                unit.Position=unit.Previous=at;
                unit.Duty=Duty.Working;
                rig.Body.position=at.World(map.Natural(at));
                rig.Deploy(Role.Mole,new Motion(unit,1,0),0,0,false,map);
                var pad=rig.Cab.localRotation;
                float slew=rig.Spec.Slew*Skirmish.Step;
                Check(slew>0,"excavator has no cab slew rate");
                unit.Team.Work=new Assignment { Type=Works.Trench, Start=at+Vector2.right*6 };
                var cut=new Motion(unit,1,1);
                rig.Deploy(Role.Mole,cut,Skirmish.Step,0,true,map);
                var first=rig.Cab.localRotation;
                rig.Deploy(Role.Mole,cut,0,0,true,map);
                float turnStep=Quaternion.Angle(pad,first);
                Check(turnStep>0 && turnStep<=slew+.001f && first==rig.Cab.localRotation,
                    "cab snapped to a new cut or kept turning on pause");
                // Sample the wrist as soon as the cab finishes its quarter turn, before the spoil swing.
                for (int i=1;i<Mathf.CeilToInt(90/slew) && rig.Work<1;i++)
                    rig.Deploy(Role.Mole,cut,Skirmish.Step,0,true,map);
                Check(rig.Work==1 && (rig.Bucket.position.Ground()-unit.Team.Work.Start).magnitude<.1f,
                    "excavator did not reach the new cut after leaving the pad");
                var right=rig.Cab.localRotation;
                unit.Team.Work=new Assignment { Type=Works.Trench, Start=at+Vector2.left*6 };
                var opposite=new Motion(unit,1,2);
                rig.Deploy(Role.Mole,opposite,Skirmish.Step,0,true,map);
                turnStep=Quaternion.Angle(right,rig.Cab.localRotation);
                Check(turnStep>0 && turnStep<=slew+.001f,
                    "changing trench sides spun the cab in one sample");
                for (int i=1;i<Mathf.CeilToInt(180/slew);i++) rig.Deploy(Role.Mole,opposite,Skirmish.Step,0,true,map);
                Check(rig.Bucket.position.x<at.x,"cab never reached the opposite side");

                // Cancel the return to the pad after just one sample. Work
                // has almost faded, but the cab is still facing the trench.
                unit.Team.Work=null;
                rig.Deploy(Role.Mole,new Motion(unit,1,3),Skirmish.Step,0,true,map);
                var sideways=rig.Cab.localRotation;
                unit.Duty=Duty.Moving;
                var move=new Motion(unit,1,4);
                rig.Deploy(Role.Mole,move,Skirmish.Step,0,true,map);
                Check(Quaternion.Angle(sideways,rig.Cab.localRotation) is >0 and <10,
                    "cancelling a new job snapped the extended cab to transit");
                for (int i=0;i<8;i++) rig.Deploy(Role.Mole,move,Skirmish.Step,0,true,map);
                Check(rig.Cab.localRotation==Quaternion.identity && rig.Spill==0,
                    "interrupted excavator did not finish stowing");
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }

        static void InterruptedFreight()
        {
            FieldView.FreightPose Return(float age) => new(1,false,false,age,retained:1);
            Check(Return(0).Weight==0 && Return(.3f).Weight is >0 and <1 && Return(1).Weight==1 &&
                Return(1).BackAcross==1,"a retained skid loaded the suspension before returning or counted the delivered skid");
            var split=new FieldView.FreightStop { Pose=Return(.3f) };
            Check(split.Coupled,"a returning skid could be culled between lift and bed");
            split.Pose=Return(1);
            Check(!split.Coupled,"a stowed skid kept the truck attached to the lift");

            var game=new Skirmish(Vale.Load());
            game.Sites[0].Ammo=720;
            var site=game.Prebuild(Works.ForwardBase);
            Check(site!=null,"no yard pickup for the paused road");
            var run=site.Run;
            for (int i=0;i<6*Production.TicksPerSecond && (run.Cargo==0 || run.HandlingLeft>1.5f);i++) game.Tick();
            var pickup=new FieldView.FreightStop();
            pickup.Sample(game,run,1);
            float weight=pickup.Pose.Weight;
            game.SetPriority(site,Urgency.Paused);
            var revisit=new FieldView.FreightStop();
            revisit.Sample(game,run,1);
            Check(!run.Decided && weight is >0 and <1 && revisit.Handling && revisit.Pose.Weight==weight,
                "road priority change dropped a reserved skid on camera re-entry");
            game.Tick();
            revisit.Sample(game,run,1);
            Check(run.Cargo==0 && !revisit.Active,"cancelled pickup left a phantom cart");

            var stop=new FieldView.FreightStop();
            for (int i=game.Ticks;i<DeliverySchedule.First*Production.TicksPerSecond-10;i++) game.Tick();
            stop.Sample(game,null,1);
            var held=stop.Pose;
            game.Sites[0].Lost=true;
            game.Tick();
            stop.Sample(game,null,.5f);
            Check(!stop.Handling && !stop.Received && stop.Active && held.FrontAcross is >0 and <1 &&
                held.FrontAcross==stop.Pose.FrontAcross && held.Weight==stop.Pose.Weight,
                "blocked handover reloaded the truck or dropped the lift");
            game.Sites[0].Lost=false;
            game.Tick();
            stop.Sample(game,null,0);
            Check(stop.Handling && held.FrontAcross==stop.Pose.FrontAcross,"resumed handover skipped a skid position");
            stop.Sample(game,null,1);
            Check(stop.Pose.FrontAcross>held.FrontAcross,"resumed handover never advanced");
        }

        public static void Run()
        {
            WallOpacity();
            FrameEvents();
            BurstMotion();
            SmokeOrder();
            SpriteLayers();
            var wave=new FieldEffects.Wave(Vector3.zero,500,1);
            Check(!wave.Sample(499,out _,out _) && wave.Sample(500,out _,out float origin) &&
                wave.Sample(503,out _,out float first) && wave.Sample(506,out _,out float last) &&
                wave.Sample(506,out _,out float paused) && paused==last && last>first &&
                last-first<first-origin && wave.Sample(523,out _,out float lingering) && lingering>last &&
                !wave.Sample(534,out _,out _),
                "shock front must begin at impact, slow, pause and disperse");
            var near=Vector2.right;
            Check(Landscape.Deflection(near,.13f,5).x>0 && Landscape.Deflection(near*4,.13f,5)==Vector2.zero &&
                Landscape.Deflection(near,.44f,5).x<0 && Landscape.Deflection(near,.7f,5)==Vector2.zero,
                "foliage must bend outwards, travel, spring back and settle");
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            layout.bridges=new[]{108};
            layout.roads=null;
            // A flat apron, an uphill grade and a second flat for a fresh cut.
            for (int z=137;z<=151;z++)
            for (int x=20;x<=53;x++)
                layout.levels[z*(FieldSize.Standard.Width+1)+x]=150+25*Mathf.Clamp(x-33,0,8);
            var map=new Battlefield(layout);
            ContactShade(map);
            VehicleContact(map);
            InterruptedFreight();
            var surface=new LandingSurface();
            const float g=9.8f,r=.05f;
            FieldEffects.Debris Drop(Vector3 at,Vector3 velocity,float life=5) =>
                new(map,surface,at,velocity,g,r,life);

            var start=new Vector3(23,3.55f,144);
            var speed=Vector3.right*3;
            var dry=Drop(start,speed);
            Vector3 Dry(float age) => dry.Where(start,speed,g,age);
            float t=Mathf.Sqrt(4/g);
            Check(Mathf.Abs(dry.Hit-t)<.002f && dry.Stop>dry.Hit && !dry.Wet,
                "missed the apron or failed to rebound");
            var settled=Dry(dry.Stop);
            var midpoint=Dry((dry.Hit+dry.Stop)*.5f);
            float drift=settled.x-Dry(dry.Hit).x;
            Check(midpoint.y>settled.y+.03f && drift>0 && drift<speed.x*(dry.Stop-dry.Hit) &&
                  Mathf.Abs(settled.y-1.55f)<.001f,"bounce lost lift, friction, or radius");
            Check(Dry(dry.Stop+1)==settled && Dry((dry.Hit+dry.Stop)*.5f)==midpoint &&
                  Dry(.1f)==start+speed*.1f-Vector3.up*(.005f*g),"settled chip moved or rewinding changed the arc");
            var shortFlight=Drop(start,speed,.08f);
            Check(float.IsPositiveInfinity(shortFlight.Hit) && shortFlight.Normal==Vector3.up,
                "a short spark hit or tilted toward a surface after expiry");

            var metal=new FieldEffects.TumblingPiece(map,surface,start,speed,.64f);
            var rubber=new FieldEffects.TumblingPiece(map,surface,start,speed,1.8f);
            CollapseReuse(metal);
            float touch=metal.Flight.Hit;
            Check(metal.At(touch)==rubber.At(touch) && metal.At(touch)==metal.Flight.Contact &&
                rubber.At(metal.Flight.Stop).y>metal.At(metal.Flight.Stop).y+.1f &&
                rubber.At(2)==rubber.At(rubber.Flight.Stop),"fragment changed its first contact or lost material response");

            start=new Vector3(37,4.6f,144);
            var slope=Drop(start,Vector3.zero);
            var end=slope.Where(start,Vector3.zero,g,4);
            Check(end.x<start.x-.04f && Mathf.Abs(end.y-map.Bed(end.Ground())-r*Mathf.Sqrt(1.0625f))<.002f,
                "slope did not turn the bounce downhill and support its radius");
            var rebound=Drop(start,Vector3.zero,(slope.Hit+slope.Stop)*.5f);
            surface.Support(rebound.Contact,r,out var normal);
            Check(rebound.Hit<slope.Stop && float.IsPositiveInfinity(rebound.Stop) && rebound.Normal==normal,
                "expiring in mid-bounce lost the slope of the first contact");
            start=new Vector3(32,2.15f,144);
            var uphill=Drop(start,Vector3.right*6);
            Check(uphill.Hit<Mathf.Sqrt(1.2f/g)-.016f,"carried the launch floor through rising ground");

            var deck=new Vector3(layout.middle[108],Battlefield.DeckHeight+2+r,108);
            var bridge=Drop(deck,Vector3.zero);
            Check(!bridge.Wet && bridge.Stop-bridge.Hit>dry.Stop-dry.Hit &&
                  Mathf.Abs(bridge.Where(deck,Vector3.zero,g,4).y-Battlefield.DeckHeight-r)<.002f,
                "bridge failed to support the chip above the river");
            var river=new Vector3(layout.middle[80],1,80);
            var splash=Drop(river,Vector3.zero);
            Check(splash.Wet && splash.Stop==splash.Hit && Mathf.Abs(splash.Where(river,Vector3.zero,g,1).y-r)<.001f,
                "chip bounced on water or sank through the free surface");

            var over=new Vector3(46,4,144);
            var before=Drop(over,Vector3.zero);
            map.Excavate(new Vector2(43,144),new Vector2(50,144));
            var after=Drop(over,Vector3.zero);
            Check(after.Hit>before.Hit && Mathf.Abs(after.Where(over,Vector3.zero,g,4).y-
                  (map.Natural(over.Ground())+LandingSurface.Boards+r))<.002f,
                "freshly excavated ground did not land debris on the boardwalk");

            // Compare the fragment's entire search bracket to the full pose
            // patch across a slope, undisturbed ground, the lip and the floor.
            var pose=new LandingSurface();
            // The centre misses the brush, but the contact patch crosses its raised lip.
            var edge=new Vector2(46,146.5f);
            var lip=edge-Vector2.up*.25f;
            pose.Sample(map,edge.World(0),false,map.CutWeight(edge),true);
            surface.SampleImpact(map,edge,map.CutWeight(edge));
            float expected=Landscape.DugHeight(map,lip);
            Check(map.CutWeight(edge)==0 && Mathf.Abs(pose.Floor(lip.World(0))-expected)<.0001f &&
                Mathf.Abs(surface.Floor(lip.World(0))-expected)<.0001f,"contact patch lost the outer trench bank");
            foreach (float x in new[]{37f,41f,43f,46f})
            for (int j=-24;j<=24;j++)
            {
                var q=new Vector2(x,j*.125f+144);
                float weight=map.CutWeight(q);
                pose.Sample(map,q.World(0),false,weight,true);
                surface.SampleImpact(map,q,weight);
                for (int k=0;k<8;k++)
                {
                    float angle=k*Mathf.PI/4;
                    var p=(q+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*.29f).World(0);
                    float height=pose.Support(p,r,out var poseNormal);
                    float chip=surface.Support(p,r,out var actual);
                    Check(Mathf.Abs(height-chip)<.00001f && poseNormal==actual,"fragment support differs from occupied ground");
                }
            }

            var scene=new FieldView.ContactScenery();
            var at=start.Ground();
            map.Fence(Works.Sandbags,at,at);
            scene.Sync(map);
            Check(scene.Near(at,false,1).Radius==0 && scene.Near(at,true,1).Radius==0,
                "an empty wall segment became scenery");
            var face=(at-Vector2.right*Battlefield.BagHalfWidth).World(map.Natural(at)+.12f);
            var dust=new FieldEffects.Wave(face,500,1);
            Check(dust.DustReaches(map,face+Vector3.right),"empty sandbags stopped the ground wave");
            map.Fence(Works.Sandbags,at-Vector2.up,at+Vector2.up);
            scene.Sync(map);
            Check(scene.Near(at,true,1).Radius>0 && scene.Near(at,false,1).Radius==0,
                "a real wall after an empty segment should support a vault without making people duck");
            Check(dust.DustReaches(map,face-Vector3.right) && !dust.DustReaches(map,face+Vector3.right) &&
                !dust.DustReaches(map,Vector3.left),"the ground wave crossed the bags, vanished on impact or left the map");
        }
    }
}
