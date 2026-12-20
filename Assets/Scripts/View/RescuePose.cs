using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Resolve only after both rosters have been drawn. A helper may be in
        // an earlier or later section. Proximity alone never pairs two people.
        readonly List<(Figure patient,Figure helper)> assistance=new(12);

        static bool NeedsHelp(Figure f,in Motion pose) => f.Animation &&
            (pose.Health is Condition.Unable or Condition.Injured || pose.Pose==Duty.Evacuated ||
             f.CarryHidden || f.InTransfer);

        void QueueRescue(Figure patient,Figure helper)
        {
            // Even a paused pickup at zero weight needs the visibility check.
            if (helper!=null || patient.InTransfer || patient.CarryHidden)
                assistance.Add((patient,helper));
        }

        void MatchRescues()
        {
            // Both rosters and their vehicles have now been sampled.
            if (gestureBlend>0 && gesturing.Count>0) effects.StartleInfantry(this,game,tickFraction);
            for (int i=0;i<visible.Count;i++)
            {
                var sample=visible[i];
                if (!sightings.TryGetValue(sample.Key,out var f) || !f.Shown || !NeedsHelp(f,sample.Motion)) continue;
                Figure other=null;
                if (RevealEnemies)
                {
                    // Reveal has its own roster. A remembered rig alone cannot establish a pair.
                    if (revealedHelpers.TryGetValue(sample.Key,out int key) && InSight.Contains(key))
                        sightings.TryGetValue(key,out other);
                }
                else if (!AirFeed)
                {
                    int index=game.VisibleHelper(i);
                    if (index>=0) sightings.TryGetValue(visible[index].Key,out other);
                }
                QueueRescue(f,other);
            }
            for (int i=0;i<assistance.Count;i++)
            {
                var (patient,helper)=assistance[i];
                // Never consult the pose of an offscreen, cut-away or remembered
                // helper. In particular a moving ghost must not give away a turn.
                if (helper!=null && (!helper.Shown || !helper.Placed || !helper.Helping ||
                    helper.Missing>0 || helper.Upper==null || !helper.Upper.Valid ||
                    (patient.Point-helper.Point).sqrMagnitude>2.56f))
                {
                    helper=null;
                    assistance[i]=(patient,null);
                }
                // Only a visible helper in reach can make the patient relax the guarding arm.
                patient.Hit.Tended=helper!=null && !patient.InTransfer;
                if (helper!=null && (helper.Action.Pending&Beat.Press)!=0 && helper.LastRoom<0 &&
                    patient.Hit.Fallen && !patient.Hit.Dead && !patient.Hit.Dressed)
                {
                    patient.Hit.Dressed=true;
                    var at=helper.DisplayPoint+helper.Bearing*new Vector3(-.33f,0,-.32f)*helper.Stature;
                    effects.Dressing(at.Ground(),(helper.Bearing*Vector3.back).Ground());
                }
                bool hide=patient.Shouldered && helper==null;
                if (hide==patient.CarryHidden) continue;
                patient.CarryHidden=hide;
                foreach (var part in patient.Renderers) part.forceRenderingOff=hide;
            }
        }

        // Late pass: the patient's landing and both sets of feet are already
        // fitted. The same pre-sample restore owns all rotations changed here.
        void FitRescues()
        {
            foreach (var (patient,helper) in assistance)
            {
                if (patient.CarryHidden || !patient.Shown || !patient.Animation.isPlaying ||
                    patient.Upper==null || !patient.Upper.Valid) continue;
                float hold=0;
                if (patient.InTransfer && patient.Left.Valid && patient.Right.Valid)
                {
                    // The helper's carry take can arrive before the patient.
                    // Track the actual wrist and knee through that whole overlap.
                    hold=Mathf.Max(patient.Load.Weight,helper?.Carry?.weight ?? 0);
                    patient.Load.Fit(patient,helper,hold);
                    patient.Fall.Remember(patient);
                }
                if (helper!=null && groundBlend>0 && hold<1)
                    Attend(helper,patient,groundBlend*(1-hold));
            }
        }

        static Vector3 Palm(Transform[] bones,int arm) => Reach.Glove(bones[arm+1],bones[arm+2]);

        static void Grip(Transform[] bones,int arm,Vector3 target,float weight,Vector3? palm=null)
        {
            if (weight<=0) return;
            var hand=palm ?? Palm(bones,arm);
            if ((hand-target).sqrMagnitude>.000004f)
                FitChain(bones[arm],bones[arm+1],hand,Vector3.Lerp(hand,target,weight));
        }

        static void Attend(Figure helper,Figure patient,float detail)
        {
            if (helper.ClipName is not ("Help" or "Drag")) return;
            var hands=helper.Upper.Bones;
            var body=patient.Upper.Bones;
            float weight=detail*helper.Clip.weight;
            if (weight<=0) return;
            if (helper.ClipName=="Drag")
            {
                // Crossing from face up to face down reverses the shoulder
                // order. Pair on the helper's lateral axis, not by bone name.
                var left=body[5].position;
                var right=body[9].position;
                var turn=helper.Body.rotation;
                bool parallel=Vector3.Dot(left-right,turn*Vector3.right)>0;
                var offset=(turn*Vector3.forward*.05f+Vector3.up*.061f)*patient.Stature;
                // Pull already raises the patient's shoulders. Fade the reach
                // once, with the drag take, as the hands follow those joints.
                Grip(hands,5,(parallel ? left : right)+offset,weight);
                Grip(hands,9,(parallel ? right : left)+offset,weight);
                return;
            }
            // Let one palm brace while the other keeps the authored rhythm.
            // Use the near surface of the torso even after the patient rises.
            var a=body[0].parent.position;
            var axis=body[2].position-a;
            float length=Mathf.Max(.01f,axis.sqrMagnitude);
            float beat=Mathf.Sin(helper.Clip.normalizedTime*2*Mathf.PI);
            Touch(5,.21f,weight);
            Touch(9,-.09f,weight*(.73f+.27f*beat));

            void Touch(int arm,float along,float strength)
            {
                var hand=Palm(hands,arm);
                var at=a+axis*Mathf.Clamp(Vector3.Dot(hand-a,axis)/length+along,.13f,.93f);
                var shoulder=hands[arm].position;
                var towards=shoulder-at;
                var skin=at+towards.normalized*(.21f*patient.Stature);
                float reach=(skin-shoulder).magnitude/helper.Stature;
                Grip(hands,arm,skin,strength*(1-Mathf.SmoothStep(0,1,(reach-.65f)/.23f)),hand);
            }
        }

        // The receiver can guide the bent knee as well as straighten an elbow.
        // Swing only as far as needed to put the grip inside the arm's reach.
        internal static Vector3 SupportThigh(Vector3 thigh,Vector3 shoulder,float reach,float dip)
        {
            if (dip<=0 || (thigh-shoulder).sqrMagnitude<=reach*reach) return thigh;
            float lengths=thigh.magnitude*shoulder.magnitude;
            if (lengths<.000001f) return thigh;
            float cosine=(thigh.sqrMagnitude+shoulder.sqrMagnitude-reach*reach)/(2*lengths);
            float limit=Mathf.Acos(Mathf.Clamp(cosine,-1,1));
            float angle=Vector3.Angle(thigh,shoulder)*Mathf.Deg2Rad;
            return Vector3.RotateTowards(thigh,shoulder,Mathf.Clamp(angle-limit,0,dip*Mathf.PI*.5f),0);
        }

        // A reversal starts a new leg at the last displayed pose. Only the
        // destination moves, even if a different helper resumes the lift.
        struct Evacuation
        {
            const float LiftSeconds=.58f;
            const float SeatOffset=.163f, ShoulderOffset=.34f;
            Vector3 start,markerStart,centre,grip,handoffFrom;
            Quaternion frame;
            LoadPoint shoulder,hip;
            Vector3 wristLag,bootLag;
            int carrier;
            float elapsed,startWeight,carrierFloor,handoff;
            bool supported;
            public float Weight { get; private set; }
            float Bend => 4*Weight*(1-Weight);
            Vector3 Arc => Vector3.up*(.086f*Bend);

            Vector3 Travel(Figure f,Vector3 from,Vector3 shoulder,Vector3 ground)
            {
                float goal=f.Shouldered ? 1 : 0;
                float t=Weight==goal ? 1 : Mathf.InverseLerp(startWeight,goal,Weight);
                return Vector3.Lerp(from,f.Shouldered ? shoulder : ground,t);
            }

            public Vector3 Marker(Figure f)
            {
                // Selection can draw before the first late shoulder sample.
                if (!supported) return f.Shouldered && Weight<1 ? markerStart : f.DisplayPoint;
                return Travel(f,markerStart,centre.Ground().World(carrierFloor),f.DisplayPoint);
            }

            public void Sample(Figure f,in Motion pose,float phase,float dt,bool returning)
            {
                // A paused camera cut keeps the pose. After unseen travel
                // the old shoulder can be metres from the current landing.
                bool lift=pose.Shouldered;
                bool continuous=returning || f.Placed && !f.CarryHidden ||
                    f.InTransfer && phase==f.PosedPhase && f.Point==pose.Position;
                if (!continuous) this=default;
                else if (lift!=f.Shouldered)
                {
                    // Landing includes the previous arc. Store the point on
                    // its chord so reversing at a fixed weight adds it once.
                    markerStart=Marker(f);
                    startWeight=Weight;
                    // A visible overview sample is newer than the sleeping rig's last landing.
                    start=!returning && (supported || f.Hit.Fallen) && f.Fall.Landing is { } landing ?
                        landing-Arc : f.DisplayPoint+Vector3.up*(.165f*f.Stature);
                }
                float goal=lift ? 1 : 0;
                elapsed=phase<f.PosedPhase ? -1 : dt;
                f.Transfer=continuous && (lift || supported) ?
                    Mathf.MoveTowards(f.Transfer,goal,dt/(lift ? LiftSeconds : .48f)) : goal;
                Weight=Mathf.SmoothStep(0,1,f.Transfer);
                f.Shouldered=lift;
                if (!lift) handoff=0;
                if (!f.InTransfer) supported=false;
            }

            public void Fit(Figure f,Figure helper,float hold)
            {
                float w=Weight;
                float scale=f.Stature;
                var up=Vector3.up;
                float dip=0;
                if (helper!=null)
                {
                    var arms=helper.Upper.Bones;
                    if (!supported || elapsed<0) handoff=0;
                    else if (f.Shouldered && carrier!=helper.Person.Key)
                    {
                        handoffFrom=centre;
                        handoff=LiftSeconds;
                    }
                    float remaining=handoff>0 ? Mathf.Max(0,handoff-elapsed) : 0;
                    float progress=1-remaining/LiftSeconds;
                    dip=4*progress*(1-progress);
                    var turn=helper.Body.rotation;
                    arms[0].rotation=Quaternion.AngleAxis(-13*Mathf.Max(Bend,dip),turn*Vector3.right)*arms[0].rotation;
                    if (f.Shouldered)
                    {
                        var left=arms[5].position;
                        var right=arms[9].position;
                        var shoulders=(left+right)*.5f;
                        var lateral=left-right;
                        var basis=Quaternion.LookRotation(up,lateral.normalized);
                        var anchor=helper.Upper.Passenger;
                        var rest=shoulders+(turn*Vector3.forward*.19f+up*.12f)*helper.Stature;
                        var point=anchor && helper.Carry!=null ? Vector3.Lerp(rest,anchor.position,helper.Carry.weight) : rest;
                        var palm=Palm(arms,5);
                        float floor=helper.DisplayPoint.y;
                        if (handoff>0)
                        {
                            float t=elapsed/handoff;
                            basis=Quaternion.Slerp(frame,basis,t);
                            palm=Vector3.Lerp(grip,palm,t);
                            floor=Mathf.Lerp(carrierFloor,floor,t);
                            handoff=remaining;
                            // Pass over the receiving helmet before settling behind it.
                            // Use the original chord so a pause never adds the lift twice.
                            point=elapsed==0 ? centre : Vector3.Lerp(handoffFrom,point,Mathf.SmoothStep(0,1,progress));
                            if (elapsed>0 && handoff>0)
                            {
                                var head=SkullCenter(arms[3],helper.Stature);
                                var along=(basis*Vector3.up).Ground()*scale;
                                float gap=Battlefield.DistanceToLine(head.Ground(),
                                    point.Ground()-along*SeatOffset,point.Ground()+along*ShoulderOffset);
                                float clearance=SkullRadius*helper.Stature+ChestDepth(f.Person.Load)*scale;
                                float crossing=Mathf.SmoothStep(0,1,2-gap/clearance);
                                point.y+=Mathf.Max(0,head.y+clearance-point.y)*crossing*Mathf.SmoothStep(0,1,dip);
                            }
                        }
                        (centre,frame,grip,carrierFloor)=(point,basis,palm,floor);
                        // The two ends of a passenger sweep opposite arcs in a
                        // turn. Follow the actual support, even between strides.
                        if (!supported || elapsed>0 && !helper.Feet.Continuous)
                            shoulder=hip=default;
                        carrier=helper.Person.Key;
                        var span=frame*Vector3.up*scale;
                        var travel=helper.Feet.Course*helper.Speed;
                        wristLag=shoulder.Follow(centre+span*ShoulderOffset,travel,1.18f,elapsed);
                        bootLag=hip.Follow(centre-span*.16f,travel,.89f,elapsed);
                        elapsed=0;
                        supported=true;
                    }
                }
                var bones=f.Upper.Bones;
                var hips=bones[0].parent;
                var across=frame*Vector3.up;
                var rear=frame*Vector3.right;
                // Gravity keeps the limbs hanging. Limit the horizontal swing
                // independently of the two grips and the supported pelvis.
                var hand=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(wristLag,up)/scale,.11f);
                var trail=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(bootLag,up)/scale,.13f);
                var seat=centre+(up*.026f-across*SeatOffset)*scale;
                hips.GetPositionAndRotation(out var at,out var rotation);
                hips.SetPositionAndRotation(Travel(f,start,seat,at)+Arc,
                    Quaternion.Slerp(rotation,frame*Quaternion.Euler(18,0,0),w));
                Drape(bones[0],frame,5,0,w);
                Drape(bones[1],frame,-19,0,w);
                Drape(bones[2],frame,-34,9,w);
                Drape(bones[3],frame,-48+24*Vector3.Dot(hand,rear),28+11*f.Person.Bias,w);
                // A wrist and a bent thigh are supported. The opposite arm
                // and trailing shoes hang under their own weight.
                var loose=bones[5].position+(rear*.098f+hand-up*.606f+across*.087f)*scale;
                Grip(bones,5,loose,w);
                Grip(bones,9,grip+across*(.059f*scale),w);
                // A get-up can begin before set-down finishes, after the
                // fall solver has already handed the legs back to animation.
                f.Left.Save();
                f.Right.Save();
                var pad=up*(.072f*scale);
                Hang(f.Right,trail-rear*.12f);
                Hang(f.Left,trail+rear*.14f);
                // A handoff can cross a bank at full lift. Check the hanging
                // limbs against the same surface through the whole exchange.
                var surface=f.Fall.Surface;
                Clear(surface,bones[5],bones[6],Palm(bones,5),null,.075f*scale,scale);
                Clear(surface,bones[9],bones[10],Palm(bones,9),null,.075f*scale,scale);
                Clear(surface,f.Left.hip,f.Left.knee,f.Left.boot.position,f.Left,.11f*scale,scale);
                Clear(surface,f.Right.hip,f.Right.knee,f.Right.boot.position,f.Right,.11f*scale,scale);
                if (helper!=null)
                {
                    var arms=helper.Upper.Bones;
                    var arm=bones[f.Hit.Loss==LostLimb.RightArm ? 10 : 11];
                    Grip(arms,5,arm.position-up*(.045f*scale),hold);
                    Grip(arms,9,f.Right.knee.position-pad,hold);
                }
                // Stow the loose kit against the pack instead of towing it
                // along the ground or leaving a second copy at the pickup.
                var item=bones[12];
                item.GetPositionAndRotation(out at,out rotation);
                item.SetPositionAndRotation(Vector3.Lerp(at,centre+(up*.26f+rear*.22f)*scale,w),
                    Quaternion.Slerp(rotation,frame*Quaternion.Euler(90,0,0),w));

                void Hang(Leg leg,Vector3 swing)
                {
                    leg.hip.GetPositionAndRotation(out var pivot,out var hipTurn);
                    var thigh=leg.knee.position-pivot;
                    var direction=Vector3.down*.84f-across*.52f+swing;
                    if (leg==f.Right && dip>0)
                    {
                        var arms=helper.Upper.Bones;
                        var shoulder=arms[9].position;
                        var elbow=arms[10].position;
                        float reach=FullReach((elbow-shoulder).magnitude,(Palm(arms,9)-elbow).magnitude);
                        direction=SupportThigh(direction.normalized*thigh.magnitude,shoulder+pad-pivot,reach,dip);
                    }
                    leg.hip.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(thigh,direction),w)*hipTurn;
                    leg.knee.GetPositionAndRotation(out var knee,out var kneeTurn);
                    var shin=leg.boot.position-knee;
                    var down=Vector3.down+across*.16f+swing*1.54f;
                    leg.knee.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(shin,down),w)*kneeTurn;
                }
            }

            static void Drape(Transform bone,Quaternion basis,float pitch,float twist,float w) =>
                bone.rotation=Quaternion.Slerp(bone.rotation,basis*Quaternion.Euler(pitch,twist,0),w);

            static void Clear(LandingSurface surface,Transform root,Transform joint,Vector3 tip,Leg leg,float pad,float scale)
            {
                var bend=joint.position;
                float low=surface.Floor(bend)+pad;
                float ground=surface.Floor(tip);
                float near=1-Mathf.SmoothStep(0,1,(tip.y-ground-.21f*scale)/.25f);
                if (near==0 && bend.y>=low) return;
                var goal=Vector3.Lerp(tip,surface.Inside(tip,pad),near);
                var turn=leg!=null ? leg.boot.rotation : Quaternion.identity;
                float floor=leg!=null ? surface.Sole(leg.toe,turn,goal,scale) :
                    (goal.Equals(tip) ? ground : surface.Floor(goal))+.06f*scale;
                goal.y=Mathf.Max(goal.y,floor);
                if (goal==tip && bend.y>=low) return;
                if (FitChain(root,joint,tip,goal,Vector3.up,low,1,leg:leg!=null) && leg!=null) leg.boot.rotation=turn;
            }
        }
    }
}
