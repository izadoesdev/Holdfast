using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // These intervals are the load-bearing part of the take, not another
        // animation clock. Scrubbing a descent backwards releases the same hand.
        internal static float Stroke(float t,float start,float peak,float release,float end) =>
            Mathf.SmoothStep(0,1,(t-start)/(peak-start))*Mathf.SmoothStep(0,1,(end-t)/(end-release));

        internal static float PalmLoad(string take,float depth,float time) => take switch
        {
            "Lower" or "Rise" => Stroke(depth,KneeDepth,.564f,.758f,.978f),
            "Dive" => Stroke(time,.305f,.718f,.755f,.996f),
            // The left glove stays put for the first .38 of its pull.
            "Crawl" => Stroke(Mathf.Repeat(time+.56f,1),0,.06f,.44f,.6f),
            _ => 0
        };

        // A live pose and a fall never use the same rig together. Share the
        // cached triangular height patch, but never the solver or its history.
        partial struct LiveContact
        {
            public float SampledDetail, Detail, Knee, Palm, Grade;
            public bool Low;
            public bool Arms => Low || stepWeight>0 || vault>0;
            Vector3 anchor, bend;
            ContactShape rail;
            StepRun steps;
            bool pinned, held;
            float vault, stepWeight;

            static bool Walking(Figure f) => f.ClipName is
                "Walk" or "Run" or "Sprint" or "CrouchWalk" or "Scramble" or "Limp";

            public void Sample(Figure f,Battlefield map,float detail,Structure room)
            {
                if (f.Hit.Fallen || f.Hit.Contact>0 || f.Shouldered || detail<=0 && room==null)
                {
                    this=default;
                    return;
                }
                SampledDetail=Detail=detail;
                Low=f.Flat>0 || LevelTake(f.ClipName) || f.ClipName=="Dive";
                Grade=0;
                // Keep the same floor when zooming through the IK cutoff.
                Approach(f,map,room);
                if (detail<=0) { this=default; return; }
                var ground=f.Fall.Surface;
                ground.Sample(map,f.DisplayPoint,f.LastRoom>=0,f.SampleWeight,true);
                Knee=LevelTake(f.ClipName) ? Stroke(f.Depth,.16f,KneeDepth,.53f,.73f) :
                    f.WindowBlend ? 1-f.Standing : Depth(f.ClipName)==KneeDepth ? f.Clip.weight : 0;
                Palm=Low ? PalmLoad(f.ClipName,f.Depth,f.Clip.normalizedTime)*f.Clip.weight*(1-f.ReachWeight) : 0;
                if (!f.Placed || Palm<.68f || f.RejoinOffset!=Vector2.zero) pinned=false;
                vault=!Low && room==null && f.ClipName=="Vault" ?
                    detail*f.Clip.weight*Stroke(f.Clip.normalizedTime,.105f,.31f,.67f,.906f) : 0;
                if (!f.Placed || vault==0 || f.RejoinOffset!=Vector2.zero) held=false;
                if (f.Speed>.12f && f.LastRoom<0)
                {
                    var step=f.Feet.Course*.42f;
                    Grade=detail*Mathf.Clamp((ground.Floor(f.DisplayPoint+step)-ground.Floor(f.DisplayPoint-step))/.84f,-.34f,.34f);
                }
            }

            // Called after sampling and upper-body work, before either leg.
            public void Fit(Figure f,FieldView view)
            {
                if (Low) Brace(f,view);
                else if (stepWeight>0) Climb(f);
                else if (vault>0) Vault(f,view);
            }

            public void Balance(Figure f,FieldView view)
            {
                if (Arms || f.LastRoom>=0 || f.Speed<=.12f || f.ReachWeight>=1 || !Walking(f)) return;
                // Lean into the high bank, but turn the shoulder away from a
                // branch. Move the entire grip frame. A fading sighting keeps
                // its last bend even if the brush has since been cleared.
                if (f.Missing==0)
                {
                    var p=f.DisplayPoint;
                    var side=f.Bearing*Vector3.right;
                    var ground=f.Fall.Surface;
                    float cross=ground.Floor(p+side*.32f)-ground.Floor(p-side*.32f);
                    float roll=-Mathf.Clamp(cross*22,-6,6);
                    var at=(p+f.Feet.Course*(.26f*f.Stature)).Ground();
                    var bush=view.contactScenery.Near(at,false,view.land.Foliage);
                    float duck=0;
                    if (bush.Radius>0)
                    {
                        var offset=bush.At-at;
                        duck=Mathf.SmoothStep(0,1,(bush.Top-p.y-.52f*f.Stature)/.64f)*
                            Mathf.SmoothStep(0,1,(bush.Radius+.24f-offset.magnitude)/bush.Radius);
                        roll+=duck*9*Mathf.Clamp(Vector2.Dot(offset,side.Ground())/.35f,-1,1);
                    }
                    bend=new Vector3(-9*duck,0,roll)*(Detail*f.Clip.weight*(1-f.ReachWeight)*Mathf.Clamp01(f.Speed/1.4f));
                }
                if (bend.sqrMagnitude<.01f) return;
                var spine=f.Upper.Bones[0];
                spine.rotation=f.Bearing*Quaternion.Euler(bend)*Quaternion.Inverse(f.Bearing)*spine.rotation;
            }

            void Vault(Figure f,FieldView view)
            {
                if (f.Missing==0)
                {
                    var piece=view.contactScenery.Near(f.DisplayPoint.Ground(),true,1);
                    if (piece.At!=rail.At) held=false;
                    rail=piece;
                }
                if (rail.Radius==0) return;
                var plane=view.contactPlane;
                plane.Sample(view.game.Map,rail.At.World(rail.Top),true,0,true);
                Clear(f,f.Left,plane);
                Clear(f,f.Right,plane);

                // Art/rig.py frees only the left glove between the reach and
                // push-off. Pin along the timber, but let go before the arm
                // locks if the carrier is already past it or turns away.
                var bones=f.Upper.Bones;
                var glove=Reach.Glove(bones[6],bones[7]);
                float scale=f.Stature;
                if (!held)
                    anchor=rail.Closest(glove.Ground(),.052f*scale).World(rail.Top+.055f*scale);
                float reach=(anchor-bones[5].position).magnitude/scale;
                float gap=(anchor-glove).magnitude/scale;
                float load=vault*(1-f.ReachWeight)*Mathf.SmoothStep(0,1,(.77f-reach)/.125f)*
                    Mathf.SmoothStep(0,1,(.58f-gap)/.26f);
                if (load<=0) return;
                if (load>.56f) held=true;
                FitChain(bones[5],bones[6],glove,Vector3.Lerp(glove,anchor,load),
                    Vector3.up,rail.Top+.082f*scale,load);
            }

            void Clear(Figure f,Leg leg,LandingSurface plane)
            {
                var ankle=leg.boot.position;
                var sole=leg.toe ? (ankle+leg.toe.position)*.5f : ankle;
                float gap=(rail.Closest(sole.Ground())-sole.Ground()).magnitude-rail.Radius;
                float weight=vault*Mathf.SmoothStep(0,1,(.42f-gap)/.29f);
                if (weight<=0) return;
                var angle=leg.boot.rotation;
                float lift=plane.Sole(leg.toe,angle,ankle,f.Stature)+.026f-ankle.y;
                if (lift<=0) return;
                var goal=ankle+Vector3.up*(Mathf.Min(.38f*f.Stature,lift)*weight);
                float pad=Mathf.Min(rail.Top+.105f*f.Stature,leg.knee.position.y+.12f*f.Stature);
                leg.Save();
                if (FitChain(leg.hip,leg.knee,ankle,goal,Vector3.up,pad,weight,leg:true))
                    leg.boot.rotation=angle;
            }

            // Fit only the residual error left by the whole-body slope tilt.
            void Brace(Figure f,FieldView view)
            {
                var bones=f.Upper.Bones;
                var ground=f.Fall.Surface;
                var hips=bones[0].parent;
                if (f.Flat>0)
                {
                    var seat=hips.position;
                    var ribs=bones[1].position;
                    float residual=Mathf.Max(Offset(seat),Offset(ribs));
                    hips.position+=Vector3.up*(Mathf.Clamp(residual,-.055f,.09f)*Detail*f.Flat);

                    float Offset(Vector3 p) =>
                        ground.Floor(p)-p.y+Vector3.Dot(p-f.DisplayPoint,f.Body.up)/Mathf.Max(.8f,f.Body.up.y);
                }
                var rest=f.Upper.ArmRest;
                if (rest.Weight>0) SupportArms(f,bones,rest.Pivot,rest.Weight);
                if (Palm>0 && LevelTake(f.ClipName) && f.LastRoom<0) TuckBarrel(f,view);
                if (Palm>0) Plant(f,bones,ground);
                else Elbow(f,bones,ground,5);
                Elbow(f,bones,ground,9);
            }

            // The left hand is on the ground. Swing the barrel along the bags
            // around the trigger grip, releasing it with the same palm stroke.
            void TuckBarrel(Figure f,FieldView view)
            {
                var at=f.DisplayPoint.Ground();
                if (f.Missing==0) rail=view.contactScenery.Near(at,true,1);
                if (rail.Radius<Battlefield.BagHalfWidth) return;
                var prop=f.Upper.Bones[^1];
                var face=rail.Closest(at);
                var toward=(face-at).normalized;
                var tip=PropTip(f.ModelRole,prop);
                var barrel=(tip-prop.position).Ground();
                float depth=Vector2.Dot(tip.Ground()-face,toward)+rail.Radius;
                float overlap=Mathf.Min(Mathf.Min(depth,rail.Top-tip.y),Vector2.Dot(barrel,toward));
                if (overlap<=0) return;
                float load=Mathf.SmoothStep(0,1,overlap/(2*rail.Radius));
                float turn=Vector2.SignedAngle(-Vector2.Perpendicular(toward),barrel);
                prop.rotation=Quaternion.AngleAxis(turn*Palm*Detail*load,Vector3.up)*prop.rotation;
            }

            void Plant(Figure f,Transform[] bones,LandingSurface ground)
            {
                var wrist=bones[7];
                var arm=bones[5];
                var elbow=bones[6];
                bool crawl=f.ClipName=="Crawl";
                float scale=f.Stature;
                // The push-off is authored to the wrist, with a bent palm.
                // Crawl is solved through the centre of the glove instead.
                var tip=crawl ? Reach.Glove(elbow,wrist) : wrist.position;
                var glove=tip+(crawl ? Vector3.zero : wrist.up*(.072f*scale));
                if (!pinned && Palm>.93f)
                {
                    anchor=glove;
                    pinned=true;
                }
                var at=glove;
                if (pinned)
                    at+=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(anchor-glove,Vector3.up),.083f*scale);
                at=ground.Inside(at,.064f*scale);
                at.y=ground.Floor(at)+(crawl ? .064f : .056f)*scale;
                float load=Detail*Mathf.SmoothStep(0,1,(Palm-.45f)/.5f);
                if (load<=0) return;
                var delta=Vector3.ClampMagnitude(at-glove,.13f*scale)*load;
                var rotation=wrist.rotation;
                if (!crawl)
                {
                    var turn=Quaternion.FromToRotation(f.Body.up,ground.Normal(at,.098f));
                    turn=Quaternion.RotateTowards(Quaternion.identity,turn,18*load);
                    rotation=turn*rotation;
                    delta+=glove-tip-turn*(glove-tip);
                }
                if (FitChain(arm,elbow,tip,tip+delta,Vector3.up,ground.Floor(elbow.position)+.082f*scale,load) && !crawl)
                    wrist.rotation=rotation;
            }

            // Swivel the elbow about the shoulder-to-grip axis. Never pull a
            // held item through the hands just to get the sleeve onto the dirt.
            static void Elbow(Figure f,Transform[] bones,LandingSurface ground,int i)
            {
                if (f.Flat<=0) return;
                var elbow=bones[i+1];
                var point=elbow.position;
                float pad=ground.Floor(point)+.083f*f.Stature;
                if (point.y>=pad) return;
                var tip=Reach.Glove(elbow,bones[i+2]);
                FitChain(bones[i],elbow,tip,tip,Vector3.up,pad,f.Contact.Detail*f.Flat);
            }
        }

        // Scratch plane for a single horizontal tread or the top of a wall.
        // Never replace a figure's cached ground with a raised support.
        readonly LandingSurface contactPlane=new();

        // The two ends can straddle a riser. A tread above a swinging
        // boot can't take its weight, even if the other end is planted.
        internal static float SoleContact(ref Vector3 heel,ref Vector3 toe,float back,float tip,float scale)
        {
            float Pressure(float gap) => Mathf.SmoothStep(1,0,(Mathf.Abs(gap)/scale-.012f)/.09f);
            float heelLoad=Pressure(heel.y-back);
            float toeLoad=Pressure(toe.y-tip);
            float load=Mathf.Max(heelLoad,toeLoad);
            if (load<=0) return 0;
            if (heelLoad<toeLoad) heel=Vector3.Lerp(toe,heel,heelLoad/load);
            else toe=Vector3.Lerp(heel,toe,toeLoad/load);
            return load;
        }

        // Reuse the fall contact mesh. Height fades the contact at heel lift,
        // knee release and push-off; no dark oval follows a raised limb.
        void ShadeSupport(Figure f)
        {
            var surface=f.Fall.Surface;
            float amount=f.Opacity*f.Contact.Detail*footing.Contrast;
            float scale=f.Stature;
            Boot(f.Left);
            Boot(f.Right);
            if (!f.Contact.Low || f.Upper==null || !f.Upper.Valid) return;
            var b=f.Upper.Bones;
            if (f.Flat>0)
            {
                Shadow(b[0].parent.position,b[1].position,.34f,.235f,.62f*f.Flat);
                Shadow(b[1].position,b[2].position,.28f,.21f,.54f*f.Flat);
                Shadow(b[9].position,b[10].position,.15f,.092f,.42f*f.Flat);
                Shadow(b[10].position,b[11].position,.125f,.078f,.49f*f.Flat);
                Shadow(b[5].position,b[6].position,.15f,.092f,.42f*f.Flat);
                Shadow(b[6].position,b[7].position,.125f,.078f,.49f*f.Flat);
            }
            if (f.Contact.Palm>0)
                Shadow(b[7].position,b[7].position+b[7].up*(.091f*scale),.105f,.067f,.61f*f.Contact.Palm);

            void Boot(Leg leg)
            {
                var foot=leg.boot.position;
                Sole(leg,foot);
                // A clip can change while the knee is still lifting. Follow
                // the fitted pad through the whole transfer in either direction.
                var knee=leg.knee.position;
                // On stairs the pelvis follows a ramp between real boards.
                // Only the soles bear weight there.
                if (f.Contact.Tread(f,knee,out _)) return;
                float load=Mathf.SmoothStep(1,0,((knee.y-surface.Floor(knee))/scale-.13f)/.14f);
                if (load>0) Shadow(knee,Vector3.Lerp(knee,foot,.45f),.154f,.115f,.55f*load);
                if (f.Flat>0)
                    Shadow(leg.hip.position,knee,.183f,.114f,.49f*f.Flat);
            }

            void Sole(Leg leg,Vector3 ankle)
            {
                // Follow the two pads of the fitted sole, including toe flex.
                // The ankle joint sits well above the heel during push-off.
                var angle=leg.boot.rotation;
                var front=angle*new Vector3(0,.885f,.466f);
                var bottom=ankle-angle*new Vector3(0,-.466f,.885f)*(.092f*scale);
                var heel=bottom-front*(.06f*scale);
                var toe=leg.toe ? leg.toe.position+leg.toe.rotation*new Vector3(0,.052f,-.032f)*scale :
                    bottom+front*(.164f*scale);
                var mid=(heel+toe)*.5f;
                // Probe inside the ends of the shoe. The downhill overhang
                // should neither select the next step nor shade the riser.
                var rear=Vector3.Lerp(mid,heel,.4f);
                var fore=Vector3.Lerp(mid,toe,.4f);
                float back,tip;
                bool tread=f.Contact.Tread(f,rear,out var at);
                if (tread)
                {
                    f.Contact.Tread(f,fore,out var next);
                    back=at.y;
                    tip=next.y;
                    if (Mathf.Abs(fore.y-tip)<Mathf.Abs(rear.y-back)) at=next;
                }
                else
                {
                    float floor=surface.Floor(mid);
                    // The raised bridge planks affect projection only. The
                    // legs plant on the deck. Don't query new trench work
                    // while drawing a fading sighting.
                    float support=f.LastRoom<0 && f.Missing==0 ? surface.WalkFloor(mid) : floor;
                    at.y=support+(f.LastRoom<0 ? Footing.BoardLift(game.Map,mid.Ground()) : 0);
                    tread=at.y>floor+.01f;
                    if (!tread) { rear=heel; fore=toe; }
                    back=tread ? support : surface.Floor(rear);
                    tip=tread ? support : surface.Floor(fore);
                }
                float load=SoleContact(ref rear,ref fore,back,tip,scale);
                if (load<=0) return;
                var ground=surface;
                if (tread)
                {
                    contactPlane.Sample(game.Map,at,true,0,true);
                    ground=contactPlane;
                }
                effects.Contact(ground,rear,fore,(tread ? .078f : .112f)*scale,0,amount*.58f*load);
            }

            void Shadow(Vector3 a,Vector3 b,float radius,float depth,float alpha) =>
                effects.Contact(surface,a,b,radius*scale,depth*scale,amount*alpha);
        }
    }
}
