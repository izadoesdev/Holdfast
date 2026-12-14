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
        struct LiveContact
        {
            public float Detail, Knee, Palm, Grade;
            public bool Low;
            Vector3 anchor;
            bool pinned;

            public void Sample(Figure f,Battlefield map,float detail)
            {
                if (detail<=0 || f.Hit.Fallen || f.Hit.Contact>0 || f.Shouldered)
                {
                    this=default;
                    return;
                }
                Detail=detail;
                var ground=f.Fall.Surface;
                ground.Sample(map,f.DisplayPoint,f.LastRoom>=0,f.SampleWeight,true);
                Low=f.Flat>0 || LevelTake(f.ClipName) || f.ClipName=="Dive";
                Knee=LevelTake(f.ClipName) ? Stroke(f.Depth,.16f,KneeDepth,.53f,.73f) :
                    f.WindowBlend ? 1-f.Standing : Depth(f.ClipName)==KneeDepth ? f.Clip.weight : 0;
                Palm=Low ? PalmLoad(f.ClipName,f.Depth,f.Clip.normalizedTime)*f.Clip.weight*(1-f.ReachWeight) : 0;
                if (!f.Placed || Palm<.68f || f.RejoinOffset!=Vector2.zero) pinned=false;
                Grade=0;
                if (f.Speed>.12f && f.LastRoom<0)
                {
                    var step=f.Feet.Course*.42f;
                    Grade=detail*Mathf.Clamp((ground.Floor(f.DisplayPoint+step)-ground.Floor(f.DisplayPoint-step))/.84f,-.34f,.34f);
                }
            }

            // Called after sampling and upper-body work, before either leg.
            // Fit only the residual error left by the whole-body slope tilt.
            public void Brace(Figure f)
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
                if (Palm>0) Plant(f,bones,ground);
                else Elbow(f,bones,ground,5);
                Elbow(f,bones,ground,9);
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

        // Reuse the fall contact mesh. Height fades the contact at heel lift,
        // knee release and push-off; no dark oval follows a raised limb.
        void ShadeSupport(Figure f)
        {
            var surface=f.Fall.Surface;
            float amount=f.Opacity*f.Contact.Detail;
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
                Shadow(foot,leg.toe ? leg.toe.position : foot,.136f,.09f,.58f);
                if (!f.Contact.Low && f.Contact.Knee<=0) return;
                var knee=leg.knee.position;
                Shadow(knee,Vector3.Lerp(knee,foot,.45f),.154f,.115f,.55f);
                if (f.Flat>0)
                    Shadow(leg.hip.position,knee,.183f,.114f,.49f*f.Flat);
            }

            void Shadow(Vector3 a,Vector3 b,float radius,float depth,float alpha) =>
                effects.Contact(surface,a,b,radius*scale,depth*scale,amount*alpha);
        }
    }
}
