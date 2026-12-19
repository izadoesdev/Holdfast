using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // First-order response using OpenSim's 10 / 40 ms time constants.
        // Reuse the same exponential for both rates and all three regions.
        internal readonly struct MuscleTiming
        {
            public readonly float Contract,Release;
            public MuscleTiming(float dt)
            {
                float retain=Mathf.Exp(-dt/.04f);
                Release=1-retain;
                Contract=1-retain*retain*retain*retain;
            }
        }

        // Excitation builds faster than it decays, so opposing groups
        // briefly resist one another when a turn reverses.
        internal struct MusclePair
        {
            float positive,negative;
            public float Tension => Mathf.Min(positive,negative);

            public float Drive(float demand,MuscleTiming timing)
            {
                float a=Mathf.Clamp01(demand),b=Mathf.Clamp01(-demand);
                positive+=(a-positive)*(a>positive ? timing.Contract : timing.Release);
                negative+=(b-negative)*(b>negative ? timing.Contract : timing.Release);
                return positive-negative;
            }
        }

        // A coupled range in rotation space. Full twist and full side bend
        // cannot be stacked independently. Use quaternion half angles so the
        // soft stop is continuous across wrapped angles and mirrored poses.
        internal readonly struct JointRange
        {
            readonly float flex,extend,twist,side;
            public JointRange(float flexion,float extension,float rotation,float lateral)
            {
                flex=Weight(flexion);
                extend=Weight(extension);
                twist=Weight(rotation);
                side=Weight(lateral);
            }

            static float Weight(float degrees)
            {
                float sine=Mathf.Sin(degrees*(.5f*Mathf.Deg2Rad));
                return 1/(sine*sine);
            }

            public float UsageSquared(Quaternion q) =>
                q.x*q.x*(q.x*q.w<0 ? flex : extend)+q.y*q.y*twist+q.z*q.z*side;

            public bool Limit(ref Quaternion q)
            {
                const float free=.84f;
                float usage=UsageSquared(q);
                if (usage<=free*free) return false;
                float radius=Mathf.Sqrt(usage);
                float extra=radius-free;
                float scale=(free+(1-free)*extra/(1-free+extra))/radius;
                var v=new Vector3(q.x,q.y,q.z)*scale;
                q=new Quaternion(v.x,v.y,v.z,Mathf.Sign(q.w)*Mathf.Sqrt(1-v.sqrMagnitude));
                return true;
            }
        }

        // Character envelopes in degrees, not individual clinical maxima.
        // The pelvis-to-chest span includes both lumbar and thoracic motion.
        // Keep most axial rotation above the waist (Fujii et al., 2007).
        internal static readonly JointRange Lumbar=new JointRange(57,28,10,26);
        internal static readonly JointRange Trunk=new JointRange(65,32,50,36);
        internal static readonly JointRange Cervical=new JointRange(56,72,75,42);

        // Hips, Spine, Chest and Head have vertical bind frames. Neck has
        // an offset socket: measure the two neck joints together. Distribute
        // the correction without translating joints or separating the hands.
        static void LimitPosture(Transform[] bones)
        {
            var waist=bones[0].localRotation;
            var chest=waist*bones[1].localRotation;
            bool adjusted=Lumbar.Limit(ref waist);
            if (adjusted) bones[0].localRotation=waist;
            if (Trunk.Limit(ref chest) || adjusted)
                bones[1].localRotation=Quaternion.Inverse(waist)*chest;

            var neck=bones[2].localRotation;
            var head=neck*bones[3].localRotation;
            var allowed=head;
            if (!Cervical.Limit(ref allowed)) return;
            var correction=allowed*Quaternion.Inverse(head);
            neck=Quaternion.Slerp(Quaternion.identity,correction,.5f)*neck;
            bones[2].localRotation=neck;
            bones[3].localRotation=Quaternion.Inverse(neck)*allowed;
        }

        // Use the actual segment lengths, including when solving through
        // the palm instead of the wrist. CDC adult joint ROM reference data.
        internal const float ElbowFlexion=150, KneeFlexion=145;
        static readonly float ElbowCos=Mathf.Cos(ElbowFlexion*Mathf.Deg2Rad);
        static readonly float KneeCos=Mathf.Cos(KneeFlexion*Mathf.Deg2Rad);
        static float FullReach(float upper,float lower) => upper+lower-.0001f;

        internal static float JointReach(float upper,float lower,float distanceSquared,bool leg)
        {
            float folded=upper*upper+lower*lower+2*upper*lower*(leg ? KneeCos : ElbowCos);
            return Mathf.Min(FullReach(upper,lower),Mathf.Sqrt(Mathf.Max(folded,distanceSquared)));
        }

        static Vector3 ElbowCentre(Transform[] bones) => (bones[6].position+bones[10].position)*.5f;

        // Match UpperBody.Hold's release band, in squared metres at bind scale.
        static float GripContact(float gapSquared) => 1-Mathf.SmoothStep(0,1,(gapSquared-.0025f)/.0039f);

        // Intersect the translation ray with full extension. Stay on this
        // side of the folded reach's tangent plane throughout the swivel.
        internal static float GripTravel(Vector3 reach,Vector3 direction,float near,float far)
        {
            float span=reach.magnitude;
            float along=Vector3.Dot(reach,direction);
            float room=Mathf.Sqrt(Mathf.Max(0,along*along+(far-span)*(far+span)))-along;
            return along<0 ? Mathf.Min(room,span*(span-near)/-along) : room;
        }

        // Only a closed pair can pivot the prop around the two sleeves. Keep
        // the actual glove offsets through the blend, including a partial release.
        static void SupportArms(Figure f,Transform[] bones,Vector3 pivot,float weight,bool grounded=true)
        {
            if (weight<=0) return;
            var prop=bones[^1];
            var left=Palm(bones,5);
            var right=Palm(bones,9);
            float scale2=f.Stature*f.Stature;
            float leftLoad=f.Upper.Tall==null ? 0 :
                weight*GripContact((left-prop.TransformPoint(f.Upper.Tall.LeftGrip)).sqrMagnitude/scale2);
            float rightLoad=weight*GripContact((right-prop.position).sqrMagnitude/scale2);
            if (leftLoad<=0 && rightLoad<=0) return;
            var leftElbow=bones[6].position;
            var rightElbow=bones[10].position;
            var offset=pivot-(leftElbow+rightElbow)*.5f;
            if (!grounded)
            {
                // At high slits draw the foregrip back just enough to keep the barrel level.
                var arm=bones[5].position;
                float far=FullReach((leftElbow-arm).magnitude,(left-leftElbow).magnitude);
                var raised=left+offset-arm;
                float span=Mathf.Sqrt(Mathf.Max(0,far*far-raised.y*raised.y));
                raised.y=0;
                offset+=Vector3.ClampMagnitude(raised,span)-raised;
            }
            var direction=offset.normalized;
            float distance=offset.magnitude;
            float travel=Mathf.Min(Travel(5,leftElbow,left,ref leftLoad),Travel(9,rightElbow,right,ref rightLoad));
            if (leftLoad<=0 && rightLoad<=0) return;
            var shift=direction*travel;

            var shoulder=bones[5].localRotation;
            var forearm=bones[6].localRotation;
            if (!Rest(5,leftElbow,left,leftLoad)) return;
            if (!Rest(9,rightElbow,right,rightLoad))
            {
                // A singular bend on the second side must not leave the first hand behind.
                bones[5].localRotation=shoulder;
                bones[6].localRotation=forearm;
                return;
            }
            if (travel>0) prop.position+=shift;

            float Travel(int i,Vector3 elbow,Vector3 grip,ref float load)
            {
                if (load<=0) return 0;
                var arm=bones[i].position;
                float upper=(elbow-arm).magnitude,lower=(grip-elbow).magnitude;
                float near=JointReach(upper,lower,0,false);
                float far=FullReach(upper,lower);
                var reach=grip-arm;
                float squared=reach.sqrMagnitude;
                // Even a zero-distance solve would move an out-of-range glove.
                if (squared<near*near || squared>far*far) { load=0; return 0; }
                return Mathf.Min(distance*load,GripTravel(reach,direction,near,far));
            }

            bool Rest(int i,Vector3 at,Vector3 grip,float load)
            {
                if (load<=0) return true;
                var arm=bones[i];
                var elbow=bones[i+1];
                var goal=grip+shift;
                if (!grounded) return FitChain(arm,elbow,grip,goal);
                var ground=f.Fall.Surface;
                float radius=.083f*f.Stature;
                var normal=ground.Normal(at,radius);
                at.y=ground.Floor(at);
                float pad=Vector3.Dot(at,normal)+radius;
                if (!FitChain(arm,elbow,grip,goal,normal,pad,load,rest:load)) return false;

                // A swivel can cross a triangle edge. Correct only the change
                // of surface under the fitted sleeve, so a fade isn't applied twice.
                var fitted=elbow.position;
                var up=ground.Normal(fitted,radius);
                float planned=Vector3.Dot(fitted-at,normal);
                float actual=(fitted.y-ground.Floor(fitted))*up.y;
                if (!Mathf.Approximately(planned,actual))
                    FitChain(arm,elbow,Reach.Glove(elbow,bones[i+2]),goal,up,
                        Vector3.Dot(fitted,up)+(planned-actual),load,rest:load);
                Debug.Assert((Reach.Glove(elbow,bones[i+2])-goal).sqrMagnitude<1e-6f*scale2);
                return true;
            }
        }
    }
}
