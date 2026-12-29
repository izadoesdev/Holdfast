using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Resolve only after both rosters have been drawn. A helper may be in
        // an earlier or later section. Proximity alone never pairs two people.
        internal readonly List<(Figure patient,Figure helper)> assistance=new(12);
        readonly List<(Figure patient,int sample)> contactPatients=new(12);
        readonly List<(Figure man,Performer.Cue cue)> helpers=new();

        static Vector3 DressingSpot(Figure f) =>
            f.Act.Root+Turn.Rot(f.Act.Facing,f.Act.KitSpot)*f.Stature;

        // The folded frame stands above the soft pack and keeps its height on every cut.
        internal static (float depth,Vector3 rim) Stretcher(Faction army)
        {
            float depth=army switch
            {
                Faction.Frontier=>.411f, Faction.China=>.400f, Faction.FreeTowns=>.403f, Faction.Union=>.399f
            };
            return (depth,new Vector3(.168f,.53f,depth));
        }

        // Prop is a child of Chest. Roll around the bore so the sight clears the back.
        internal static (Vector3 point,Quaternion turn) MedicSling(Faction army,Vector3 point,Quaternion turn,float weight)
        {
            float inset=army switch
            {
                Faction.Frontier=>.093f, Faction.China=>.113f, Faction.FreeTowns=>.140f, Faction.Union=>.094f
            };
            var bore=Vector3.up*.058f;
            var flat=turn*Quaternion.AngleAxis(-90*weight,Vector3.forward);
            return (point+turn*bore-flat*bore+Vector3.back*(inset*weight),flat);
        }

        internal sealed class MedicKit
        {
            public readonly MeshRenderer Bag;
            readonly Transform item;
            public float Sling { get; private set; }
            bool down;

            public static MedicKit Bind(Figure f,string model)
            {
                var file=Resources.Load<GameObject>("Field/Models/"+model+"Bag");
                return file ? new MedicKit(f,file) : null;
            }

            MedicKit(Figure f,GameObject file)
            {
                item=Object.Instantiate(file,f.Body,false).transform;
                Bag=item.GetComponentInChildren<MeshRenderer>();
                Bag.sharedMaterial=f.Renderers[0].sharedMaterial;
                Bag.enabled=false;
                f.Add(Bag);
            }

            void SetDown(Figure f,Individual person,bool value)
            {
                if (down==value || person.Load==FieldLoad.NoPack) return;
                down=value;
                foreach (var part in f.Renderers)
                    if (part is SkinnedMeshRenderer skin) person.SetPackDown(skin,down);
            }

            public void Reset(Figure f,Individual previous)
            {
                Sling=0;
                Bag.enabled=false;
                SetDown(f,previous,false);
            }

            public void Fit(Figure f,float amount,bool treating)
            {
                Sling=amount;
                SetDown(f,f.Person,Sling>=.5f);
                Bag.enabled=down && treating;
                if (!Bag.enabled) return;
                // The bag sits in world space, but Write moves its parent later this frame.
                var ground=f.Fall.Surface;
                var point=ground.Inside(DressingSpot(f),.25f*f.Stature);
                point.y=ground.Floor(point);
                var tilt=Turn.Between(Vector3.up,ground.Normal(point,.2f));
                var inverse=Turn.Inv(f.Act.Facing);
                item.SetLocalPositionAndRotation(Turn.Rot(inverse,point-f.Act.Root)/f.Stature,
                    Turn.Mul(inverse,Turn.Mul(tilt,f.Act.Facing)));
            }
        }

        static bool NeedsHelp(Figure f,in Motion pose) =>
            (pose.Health is Condition.Unable or Condition.Injured || pose.Pose==Duty.Evacuated ||
             f.CarryHidden || f.InTransfer) && f.Act!=null;

        void QueueRescue(Figure patient,Figure helper)
        {
            // Even a paused pickup at zero weight needs the visibility check.
            if (helper!=null || patient.InTransfer || patient.CarryHidden || patient.Hit.Carried)
                assistance.Add((patient,helper));
        }

        // The door his mate pulls him out of, on the wreck as it is drawn.
        void FindDoor(LandingSurface cab,in Motion pose)
        {
            if (Drawn(game.People[pose.Cab])?.Vehicle is not { Wreck: { } wreck } v) return;
            float least=float.PositiveInfinity;
            foreach (var lid in v.Lids)
            {
                float far=lid.Door ? (lid.Sill.Ground()-pose.Position).sqrMagnitude : float.PositiveInfinity;
                if (far>=least) continue;
                least=far;
                cab.Cab(lid.Sill,(Mathf.Sign(wreck.InverseTransformPoint(lid.Sill).x)*(wreck.rotation*Vector3.right)).Ground().normalized);
            }
        }

        void MatchRescues()
        {
            // Both rosters and their vehicles have now been sampled.
            foreach (var (patient,sample) in contactPatients)
            {
                Figure other=null;
                if (RevealEnemies)
                {
                    // Reveal has its own roster. A remembered rig alone cannot establish a pair.
                    if (revealedHelpers.TryGetValue(visible[sample].Key,out int key) && InSight.Contains(key))
                        sightings.TryGetValue(key,out other);
                }
                else if (!AirFeed)
                {
                    int index=game.VisibleHelper(sample);
                    if (index>=0) sightings.TryGetValue(visible[index].Key,out other);
                }
                QueueRescue(patient,other);
            }
            for (int i=0;i<assistance.Count;i++)
            {
                var (patient,helper)=assistance[i];
                // Never consult the pose of an offscreen, cut-away or remembered
                // helper. In particular a moving ghost must not give away a turn.
                if (helper!=null && (!helper.Shown || !helper.Placed || !helper.Helping ||
                    helper.Missing>0 || helper.Act==null ||
                    (patient.Point-helper.Point).sqrMagnitude>2.56f))
                {
                    helper=null;
                    assistance[i]=(patient,null);
                }
                // Only a visible helper in reach can make the patient relax the guarding arm.
                patient.Hit.Tended=helper!=null && !patient.InTransfer;
                if (patient.Hit.Tended && patient.Shown) patient.Act.TurnTo(helper.Act.At(Takes.Hips).Ground());
                if (helper?.Advanced==true) helper.Act.Patient=patient;
                bool hide=helper==null && (patient.Shouldered || patient.Fall.Surface.InCab && patient.Hit.Pull>0);
                if (hide==patient.CarryHidden) continue;
                patient.CarryHidden=hide;
                foreach (var part in patient.Renderers) part.forceRenderingOff=hide;
            }
            // Resolve helpers after their patients, so each gets a single stance
            // and leg solve even when the patient was drawn later in the roster.
            foreach (var (man,cue) in helpers) Solve(man,cue);

            // Fit both grips after both bodies have settled and before the arms reach.
            foreach (var (patient,helper) in assistance)
            {
                if (patient.CarryHidden || !patient.Shown || !patient.Advanced && helper?.Advanced!=true) continue;
                var man=patient.Act;
                var other=helper?.Act;
                if (patient.Hit.Carried && !patient.Shouldered)
                    man.Haul(helper?.ClipName=="Drag" ? other : null);
                if (patient.InTransfer) man.Lift(patient,other);
            }
            foreach (var (helper,cue) in helpers)
            {
                var patient=helper.Act.Patient;
                if (patient!=null) helper.Action.Care=patient.Hit.Aid;
                if (patient==null || !helper.Act.FinishAid(cue)) continue;
                if (patient.Hit.Fallen && !patient.Hit.Dead && !patient.Hit.Dressed && helper.LastRoom<0)
                {
                    patient.Hit.Dressed=true;
                    effects.Dressing(DressingSpot(helper).Ground(),(helper.Bearing*Vector3.back).Ground());
                }
            }
            helpers.Clear();
            if (gestureBlend>0 && performing.Count>0) effects.StartleInfantry(this,game,tickFraction);
            foreach (var f in performing) if (f.Fired) HearReport(f.DisplayPoint,0);
        }

        // The receiver can guide the bent knee as well as straighten an elbow.
        // Swing only as far as needed to put the grip inside the arm's reach.
        static Vector3 SupportThigh(Vector3 thigh,Vector3 shoulder,float reach)
        {
            if ((thigh-shoulder).sqrMagnitude<=reach*reach) return thigh;
            float lengths=thigh.magnitude*shoulder.magnitude;
            if (lengths<.000001f) return thigh;
            float cosine=(thigh.sqrMagnitude+shoulder.sqrMagnitude-reach*reach)/(2*lengths);
            float limit=Mathf.Acos(Mathf.Clamp(cosine,-1,1));
            float angle=Vector3.Angle(thigh,shoulder)*Mathf.Deg2Rad;
            return Vector3.RotateTowards(thigh,shoulder,Mathf.Clamp(angle-limit,0,Mathf.PI*.5f),0);
        }

        internal struct Evacuation
        {
            public Vector3 Centre,Grip,Trail;
            public Quaternion Frame;
            public float Floor,SlingAt;
            public bool Supported;
            public float Weight { get; private set; }
            float startWeight,joinAt,releaseStep;
            Vector3 start,markerStart;
            Vector3 Arc => Vector3.up*(.344f*Weight*(1-Weight));

            Vector3 Travel(bool lifting,Vector3 from,Vector3 to)
            {
                float goal=lifting ? 1 : 0;
                return Vector3.Lerp(from,to,Weight==goal ? 1 : Mathf.InverseLerp(startWeight,goal,Weight));
            }

            // Only after both poses are solved do we know if the carrier is still supporting him.
            public void Lower(Figure f,Vector3 shoulder,float? remaining)
            {
                if (remaining.HasValue) start=shoulder;
                f.Transfer=remaining.HasValue ? Mathf.Min(f.Transfer,remaining.Value) : Mathf.MoveTowards(f.Transfer,0,releaseStep/.48f);
                releaseStep=0;
                Weight=Mathf.SmoothStep(0,1,f.Transfer);
                if (!f.InTransfer) { Supported=false; SlingAt=0; }
            }
            public Vector3 Seat(bool lifting,Vector3 to) => Travel(lifting,start,to)+Arc;

            public Vector3 Marker(Figure f)
            {
                if (!Supported) return f.Shouldered && Weight<1 ? markerStart : f.DisplayPoint;
                return Travel(f.Shouldered,markerStart,f.Shouldered ? Centre.Ground().World(Floor) : f.DisplayPoint);
            }

            public void Sample(Figure f,in Motion pose,float phase,float dt,bool returning)
            {
                bool continuous=phase>=f.PosedPhase && (returning || f.Placed && !f.CarryHidden ||
                    f.InTransfer && phase==f.PosedPhase && f.Point==pose.Position);
                if (!continuous)
                {
                    this=default;
                    f.Shouldered=false;
                    f.Transfer=0;
                }
                // A new helper always lifts from the ground. If his approach overlaps
                // the set-down, finish lowering before joining the remaining lift.
                bool lift=pose.Shouldered && (f.Transfer==0 || f.Shouldered && pose.Pickup>=f.Transfer);
                if (lift!=f.Shouldered)
                {
                    markerStart=Marker(f);
                    startWeight=Weight;
                    start=continuous && !returning && f.Act!=null ? f.Act.At(Takes.Hips)-Arc :
                        f.DisplayPoint+Vector3.up*(.165f*f.Stature);
                    f.Shouldered=lift;
                }
                if (!pose.Shouldered) joinAt=0;
                else if (!lift) joinAt=pose.Pickup;
                releaseStep=dt;
                if (!lift && Supported) return;
                f.Transfer=lift ? (pose.Pickup>=1 ? 1 : Mathf.InverseLerp(joinAt,1,pose.Pickup)) : 0;
                Weight=Mathf.SmoothStep(0,1,f.Transfer);
            }
        }

        internal sealed partial class Performer
        {
            float aid,haul,step,standing;
            LandingSurface underfoot;
            public Figure Patient;
            Vector3 attendShift,attendBend;
            const float AidReachTime=.5f, RollTime=.9f;
            float attendRise;
            // The open bag lies at his right knee, or at his right elbow (mending and mending_low in work.py).
            internal Vector3 KitSpot => OnBelly ? new(-.47f,0,-.80f) : new(-.33f,0,-.32f);
            Vector3 seat,heelL,heelR,palmL,palmR,tow,berth;
            Quaternion loll=Turn.None;
            Vector3 lollSpeed;

            float Under(Vector3 p) => underfoot==null ? standing : underfoot.WalkFloor(p,out _);
            public Quaternion Facing => Turn.Yaw(yaw);
            public Vector3 At(int joint) => at[joint];
            public Vector3 Palm(int hand) => at[hand]+Turn.Rot(turn[hand],Vector3.up)*(PalmOffset*stature);

            // Reach solves for the wrist. Contacts are at the centre of the glove.
            void ReachPalm(int hand,Vector3 target,float amount,bool guarding=false)
            {
                if (amount<=0) return;
                // Approach the nearest reachable point while the helper is still a stride away.
                if (amount<1)
                {
                    var shoulder=at[hand-2];
                    float reach=(Takes.UpperArm+Takes.Forearm+ShoulderTravel+PalmOffset)*stature;
                    target=shoulder+Vector3.ClampMagnitude(target-shoulder,reach);
                }
                var from=Turn.Rot(turn[hand],Vector3.up);
                var to=(target-at[hand-1]).normalized;
                var align=Turn.Blend(Turn.None,Turn.Between(from,to),amount);
                var glove=Turn.Mul(align,turn[hand]);
                var wrist=Vector3.Lerp(Palm(hand),target,amount)-Turn.Rot(glove,Vector3.up)*(PalmOffset*stature);
                if (Patient!=null)
                {
                    at[hand]=wrist;
                    turn[hand]=glove;
                    return;
                }
                // Fold the guarding arm along the ribs as the hand settles.
                var guide=guarding ? new Vector3(hand==Takes.HandL ? .1f : -.1f,-1,.1f) :
                    hand==Takes.HandL ? new Vector3(.42f,-.85f,.12f) : new Vector3(-.6f,-.7f,.35f);
                Reach(hand-3,wrist,glove,guarding ? 1-amount : .65f,guide,step);
                // A new order releases the grip from its actual position.
                RememberGrip(hand);
            }

            void RememberGrip(int hand)
            {
                ref var held=ref hand==Takes.HandL ? ref handL.Held : ref handR.Held;
                var facing=Turn.Inv(turn[Chest]);
                held.Place(Turn.Rot(facing,at[hand]-at[Chest]),Turn.Mul(facing,turn[hand]));
            }

            // Lean over the wound or into the weight before the boots are solved.
            void Assist(in Cue cue)
            {
                if (cue.Fresh || down) { attendShift=attendBend=default; attendRise=0; }
                // On his way down his hands are for the ground.
                float active=Owner.Helping && !down && (Mends || !cue.Prone) ? 1 : 0;
                aid=cue.Fresh || down ? active : Mathf.MoveTowards(aid,active,step/AidReachTime);
                Owner.Medic?.Fit(Owner,aid,cue.Take=="Help" && Owner.Helping);
                if (Patient==null && attendShift==default && attendBend==default && attendRise==0) return;
                var shift=Vector3.zero;
                var bend=Vector3.zero;
                // Move only the gap the recorded reach leaves to the wound.
                Vector3 thigh=default;
                if (Mends && !OnBelly)
                {
                    bool isLeft=at[Takes.ShinL].y<at[Takes.ShinR].y;
                    thigh=at[isLeft ? Takes.LegL : Takes.LegR]-at[isLeft ? Takes.ShinL : Takes.ShinR];
                    var gap=(cue.Grip-root-Turn.Rot(Turn.Yaw(yaw),lies)*stature).Ground().World(0);
                    // His arms stretch first, then his hips go forward as far as the knee still carries them.
                    gap-=Vector3.ClampMagnitude(gap,.18f*stature);
                    var flat=thigh.Ground().World(0);
                    shift=Vector3.ClampMagnitude(Vector3.ClampMagnitude(flat+gap,Mathf.Max(flat.magnitude,.8f*thigh.magnitude))-flat,.25f);
                }
                else if (Patient!=null && cue.Take=="Help" && !cue.Prone && !Lowering)
                {
                    float weight=(1-Patient.Load.Weight)*aid;
                    var (a,axis,nearest)=ChestLine(Patient.Act);
                    var delta=a+axis*nearest-at[Spine];
                    var toward=Vector3.ProjectOnPlane(delta,Vector3.up).normalized;
                    float lean=Mathf.Clamp(-delta.y/stature+.7f,.1f,1.24f);
                    shift=toward*(Mathf.Clamp(delta.magnitude/stature-.88f,0,.32f)*weight*stature);
                    bend=Vector3.Cross(Vector3.up,toward)*(Mathf.Clamp(lean-Bent(),0,1.05f)*weight);
                }
                attendShift=cue.Fresh ? shift : Vector3.MoveTowards(attendShift,shift,step);
                attendBend=cue.Fresh ? bend : Vector3.MoveTowards(attendBend,bend,step*3);
                // His knee stays where it is: his hips come up as they go back over it, and down as they go forward.
                float rise=Mends && !OnBelly ? Mathf.Sqrt(Mathf.Max(0,thigh.sqrMagnitude-(thigh+attendShift).Ground().sqrMagnitude))-thigh.y : 0;
                attendRise=cue.Fresh ? rise : Mathf.MoveTowards(attendRise,rise,step);
                Shift(attendShift+Vector3.up*attendRise);
                Lean(Spine,Turn.Exp(attendBend));
            }

            (Vector3 start,Vector3 axis,float nearest) ChestLine(Performer patient)
            {
                var a=patient.at[Hips];
                var axis=patient.at[Neck]-a;
                return (a,axis,Mathf.Clamp(Vector3.Dot(at[Spine]-a,axis)/Mathf.Max(.01f,axis.sqrMagnitude),.22f,.78f));
            }

            public bool FinishAid(in Cue cue)
            {
                var patient=Patient.Act;
                if (Lowering) { MoveHands(cue); Patient=null; return false; }
                float weight=cue.Take=="Help" ? (1-Patient.Load.Weight)*aid : 0;
                var (a,axis,nearest)=ChestLine(patient);
                if (weight>0 && !Mends && !cue.Prone)
                {
                    // Each treatment stage starts and ends at the same release point.
                    float beat=-Mathf.Cos(2*Mathf.PI*Patient.Hit.Aid);
                    Press(Takes.HandL,nearest+.12f,weight);
                    Press(Takes.HandR,nearest-.11f+.05f*beat,weight*(.91f+.09f*beat));
                }
                MoveHands(cue);
                Patient=null;
                var target=DressingLimb ?? a+axis*(nearest+.12f);
                return weight>.5f && (Palm(Takes.HandL)-target).sqrMagnitude<.12f*patient.stature*patient.stature;

                void Press(int hand,float along,float strength)
                {
                    var joint=a+axis*along;
                    var skin=joint+(at[hand-2]-joint).normalized*(.21f*patient.stature);
                    ReachPalm(hand,skin,strength);
                }
            }

            // On the helper's chest, +Y runs up the spine and +X points to his left.
            static readonly Quaternion AcrossShoulders=Turn.Basis(Vector3.forward,Vector3.right,Vector3.up);

            public void Lift(Figure f,Performer helper)
            {
                ref var load=ref f.Load;
                var up=Vector3.up;
                if (helper!=null && (f.Shouldered || helper.Lowering))
                {
                    var anchor=helper.Load;
                    load.Centre=anchor.at;
                    load.Frame=Turn.Mul(anchor.turn,AcrossShoulders);
                    load.Floor=helper.root.y;
                    if (helper.lifts) load.SlingAt=helper.Closes;
                    load.Grip=helper.at[Takes.ArmL]+Turn.Rot(load.Frame,new Vector3(-.24f,.069f,-.36f))*helper.stature;
                    load.Trail=Vector3.ClampMagnitude(helper.heft/stature,.11f);
                    load.Supported=true;
                }
                var frame=load.Frame;
                var back=Turn.Rot(frame,Vector3.right);
                var across=Turn.Rot(frame,up);
                var rest=load.Centre+(up*.026f-across*.163f)*stature;
                if (!f.Shouldered)
                {
                    float? remaining=null;
                    if (helper?.Lowering==true)
                    {
                        ref readonly var take=ref takes.Acts[helper.act];
                        remaining=Mathf.InverseLerp(take.Mark,take.From,helper.time*Takes.Fps);
                    }
                    load.Lower(f,rest,remaining);
                    helper=null;
                }
                float w=load.Weight;
                if (!load.Supported || w<=0) return;
                if (w>=1 && step>0 && !Supine(pose)) TurnUp();
                at[Hips]=load.Seat(f.Shouldered,f.Shouldered ? rest : at[Hips]);
                turn[Hips]=Turn.Blend(turn[Hips],Turn.Mul(frame,Quaternion.Euler(18,0,0)),w);
                Drape(Spine,5,0);
                Drape(Chest,-19,0);
                Drape(Neck,-34,9);
                Drape(Head,-48,28+11*f.Person.Bias);
                Shoulders(w);
                // Unsupported limbs swing with the carrier's stride.
                var trail=load.Trail;
                ReachPalm(Takes.HandL,at[Takes.ArmL]+(back*.098f+trail-up*.606f+across*.087f)*stature,w);
                ReachPalm(Takes.HandR,load.Grip+across*(.059f*stature),w);
                Hang(Takes.LegL,trail+back*.14f);
                Hang(Takes.LegR,trail-back*.12f);
                ClearLimbs(f.Fall);
                if (helper?.Patient!=null)
                {
                    int wrist=f.Hit.Loss==LostLimb.RightArm ? Takes.ForearmR : Takes.HandR;
                    helper.ReachPalm(Takes.HandL,at[wrist]-up*(.045f*stature),w);
                    helper.ReachPalm(Takes.HandR,at[Takes.ShinR]-up*(.072f*stature),w);
                }
                // Secure the sling as the helper grips him, before his chest rolls over.
                var sling=SlungWeapon();
                float secured=load.SlingAt>0 ? Mathf.SmoothStep(0,1,f.Transfer/load.SlingAt) : w;
                gunPlace=Vector3.Lerp(gunPlace,sling.at,secured);
                gun=Turn.Blend(gun,sling.turn,secured);
                SupportWeapon(false,slung:true);

                void Drape(int i,float pitch,float twist) =>
                    BlendJoint(i,Turn.Mul(frame,Quaternion.Euler(pitch,twist,0)),w);

                void Hang(int hip,Vector3 swing)
                {
                    var thigh=(Vector3.down*.84f-across*.52f+swing).normalized*(Takes.Thigh*stature);
                    if (hip==Takes.LegR && helper!=null)
                        thigh=SupportThigh(thigh,helper.at[Takes.ArmR]+up*(.072f*stature)-at[hip],
                            (Takes.UpperArm+Takes.Forearm+.05f)*helper.stature);
                    Swing(hip,thigh);
                    Swing(hip+1,Vector3.down+across*.16f+swing*1.54f);
                    Join(hip+3);
                }

                void Swing(int i,Vector3 direction)
                {
                    var by=Turn.Between(Turn.Rot(turn[i],up),direction.normalized);
                    var q=Turn.Blend(Turn.None,by,w);
                    turn[i]=Turn.Mul(q,turn[i]);
                    Join(i+1);
                    if (i==Takes.ShinL || i==Takes.ShinR)
                    {
                        turn[i+1]=Turn.Mul(q,turn[i+1]);
                        turn[i+2]=Turn.Mul(q,turn[i+2]);
                    }
                }
            }

            void BlendJoint(int joint,Quaternion target,float weight)
            {
                turn[joint]=Turn.Blend(turn[joint],target,weight);
                Join(joint);
            }

            void Shoulders(float weight)
            {
                for (int i=Takes.ClavicleL;i<=Takes.ClavicleR;i+=4)
                {
                    BlendJoint(i,Turn.Mul(turn[Chest],shown[i]),weight);
                    Join(i+1);
                }
                Join(Takes.LegL);
                Join(Takes.LegR);
            }

            static bool Supine(Takes.Pose from) =>
                Turn.Rot(Turn.Mul(from.Local[Hips],Turn.Mul(from.Local[Spine],from.Local[Chest])),Vector3.back).y>.7f;

            // The end of a fall that left a man lying on his back, no copy of the one beside him.
            void TurnUp()
            {
                int chosen=-1;
                float best=float.MaxValue;
                foreach (int a in takes.Named("fall"))
                {
                    ref readonly var it=ref takes.Acts[a];
                    float cost=Own(it.Key)+3*crowd[it.Clip];
                    if (cost>=best) continue;
                    takes.Sample(it.Clip,it.To/(float)Takes.Fps,fresh);
                    if (Supine(fresh)) (best,chosen)=(cost,a);
                }
                if (chosen<0) return;
                StartAct(chosen,takes.Acts[chosen].To/(float)Takes.Fps,.3f);
                // The helper already carries his full weight. Blending the two floor
                // poses underneath would leave him balanced on his head on release.
                since=calm;
                takes.Sample(clip,time,pose);
            }

            // Which way his chest looks since his helper rolled him over.
            Vector2 front;
            // Which way his elbows and knees stick out of their limbs meanwhile.
            readonly Vector3[] bent=new Vector3[4];

            // The helper rolls him over towards himself, onto his side. His rucksack comes to lie behind him, so he no longer
            // hangs over it. He stays like that until he gets up or is carried.
            public void TurnTo(Vector2 helper)
            {
                if (!down || front!=default || haul>0 || !Owner.Hit.Fallen || Owner.Hit.Carried || Owner.Hit.Progress<1) return;
                var hips=at[Hips];
                float head=Turn.Bearing(Turn.Rot(turn[Chest],Vector3.up).Ground());
                var to=(helper-hips.Ground()).normalized;
                int chosen=-1;
                float best=float.MaxValue,face=yaw;
                foreach (int a in takes.Named("aside"))
                {
                    ref readonly var it=ref takes.Acts[a];
                    takes.Sample(it.Clip,it.To/(float)Takes.Fps,fresh);
                    var chest=Turn.Mul(fresh.Local[Hips],Turn.Mul(fresh.Local[Spine],fresh.Local[Chest]));
                    float turned=head-Turn.Bearing(Turn.Rot(chest,Vector3.up).Ground());
                    var ahead=Turn.Rot(Turn.Yaw(turned),Turn.Rot(chest,Vector3.back)).Ground().normalized;
                    float cost=-Vector2.Dot(ahead,to);
                    if (cost<best) (best,chosen,face,front)=(cost,a,turned,ahead);
                }
                if (chosen<0) return;
                float when=takes.Acts[chosen].To/(float)Takes.Fps;
                takes.Sample(takes.Acts[chosen].Clip,when,fresh);
                foreach (var (i,limb) in new[] { (0,Takes.ArmL),(1,Takes.ArmR),(2,Takes.LegL),(3,Takes.LegR) })
                    bent[i]=Vector3.ProjectOnPlane(at[limb+1]-at[limb],(at[limb+2]-at[limb]).normalized);
                // His hips and the way he lies stay where they are.
                var was=Turn.Yaw(yaw);
                var back=Turn.Yaw(-face);
                var seat=root+Turn.Rot(was,shownHips)*stature;
                var drift=Turn.Rot(back,Turn.Rot(was,shownHips-earlierHips));
                root=(seat-Turn.Rot(Turn.Yaw(face),fresh.Hips)*stature).Ground().World(root.y);
                shownHips=Turn.Rot(back,seat-root)/stature;
                earlierHips=shownHips-drift;
                back=Turn.Mul(back,was);
                (shown[Hips],earlier[Hips])=(Turn.Mul(back,shown[Hips]),Turn.Mul(back,earlier[Hips]));
                yaw=face;
                StartAct(chosen,when,RollTime);
                // Whoever comes into view when the dressing is under way has been turned already.
                if (Owner.Hit.Aid>.15f) since=calm;
            }

            // A pulling step starts at the helper's moving gloves. Let the seat,
            // heels and free wrists trail, and keep the last pull on release.
            public void Haul(Performer helper)
            {
                float s=stature;
                var cab=Owner.Fall.Surface;
                // Until his mate has turned round to him he sits there alone.
                bool waits=cab.InCab && Owner.Hit.Pull<=0, enters=haul<=0 && (waits || helper!=null);
                if (waits || helper!=null)
                {
                    if (enters)
                    {
                        seat=at[Hips];
                        (heelL,heelR,palmL,palmR)=(at[Takes.FootL],at[Takes.FootR],at[Takes.HandL],at[Takes.HandR]);
                        (loll,lollSpeed)=(turn[Head],default);
                    }
                    // Nobody comes up before both fists have him.
                    haul=cab.InCab ? 1 : Mathf.InverseLerp(helper.Closes,1,Owner.Hit.Pull);
                    if (helper!=null) tow=helper.Palm(Takes.HandL)-Strap()-Vector3.up*(.055f*s);
                    if (cab.InCab) OverSill();
                    else tow.y=Mathf.Clamp(tow.y,Under(tow)+.31f*s,Under(tow)+.53f*s);
                }
                else if (Owner.Hit.Carried && !Owner.Shouldered)
                    haul=Mathf.Max(0,haul-step*1.6f);
                if (haul<=0) { Grip(); return; }
                float w=Mathf.SmoothStep(0,1,haul);
                var spine=Turn.About(Vector3.right,-.16f);
                var chest=Turn.About(Vector3.right,-.3f);
                var chord=Takes.Offsets[Spine]+Turn.Rot(spine,Takes.Offsets[Chest])+Turn.Rot(chest,new Vector3(0,.165f,0));
                // He hangs from the fists as far as his trunk is long. Over an edge he is let down, not dropped.
                const float down=1.5f; // m/s
                seat=Trail(seat,tow,chord.magnitude*s,Mathf.Max(Under(seat)+Edge(seat)+.145f*s,Mathf.Max(tow.y-.97f*chord.magnitude*s,seat.y-down*step)));
                var up=(tow-seat).normalized;
                var left=Vector3.Cross(up,Vector3.down).normalized;
                var front=Vector3.Cross(up,left);
                var bed=Turn.Mul(Turn.Basis(left,up,-front),Turn.Between(chord.normalized,Vector3.up));
                if (w>=1 && step>0)
                {
                    // Dragged on his back, he stays on his back when he is let go.
                    if (helper!=null && !Supine(pose)) TurnUp();
                    // Keep the resting take underneath the load through a turn.
                    var off=seat-at[Hips];
                    root+=new Vector3(off.x,0,off.z);
                    yaw+=Turn.Wrap(Mathf.Atan2(-up.x,-up.z)-Heading(turn[Chest]));
                }
                at[Hips]=Vector3.Lerp(at[Hips],seat,w);
                turn[Hips]=Turn.Blend(turn[Hips],bed,w);
                BlendJoint(Spine,Turn.Mul(bed,spine),w);
                BlendJoint(Chest,Turn.Mul(bed,chest),w);
                BlendJoint(Neck,Turn.Mul(turn[Chest],Turn.About(Vector3.right,.2f)),w);
                var hang=Turn.Mul(turn[Chest],Turn.Exp(new Vector3(.62f,.3f*(Own(81)-.5f),.45f*(Own(82)>.5f ? 1 : -1))));
                if (enters && cab.InCab) loll=hang;
                Follow(ref loll,ref lollSpeed,hang,.085f,step);
                BlendJoint(Head,loll,w);
                Shoulders(w);
                Dangle(Takes.ArmL,ref palmL,left,.57f,.3f,.05f);
                Dangle(Takes.ArmR,ref palmR,-left,.57f,.3f,.05f);
                Dangle(Takes.LegL,ref heelL,left,.845f,.13f,.075f);
                Dangle(Takes.LegR,ref heelR,-left,.845f,.13f,.075f);
                SettleBody(Owner,0);
                ClearLimbs(Owner.Fall);
                Grip();
                gun=Turn.Blend(gun,Barrel((-up+left*.25f).normalized,1.4f),w);
                gunPlace=Vector3.Lerp(gunPlace,at[Chest]+(front*.175f-up*.12f)*s,w);
                SupportWeapon(false);

                // He sits slumped against the door until the fists have closed, and comes over the sill behind them.
                void OverSill()
                {
                    const float leans=1.3f, holds=.13f; // metres from the ground to his shoulders, and the share of the pull until they carry him
                    var inside=-cab.Exit.World(0);
                    if (enters)
                    {
                        berth=root+inside*(Vector2.Dot((root-cab.Sill).Ground(),cab.Exit)+.08f);
                        berth.y=Mathf.Max(Under(root)-cab.Step(root)+leans*s,cab.Sill.y+.31f*s);
                        seat=berth+inside*(.42f*s);
                        heelL=heelR=seat+inside*(.75f*s);
                        palmL=palmR=berth+inside*(.3f*s);
                    }
                    tow=waits ? berth : Vector3.Lerp(berth,tow,Mathf.SmoothStep(0,1,(Owner.Hit.Pull-helper.Closes)/holds));
                    tow.y=Mathf.Max(tow.y,Mathf.Max(Under(tow),Under(seat))+.31f*s);
                    if (Owner.Hit.Pull>=1 && cab.Step(seat)+cab.Step(heelL)+cab.Step(heelR)==0) cab.Cab(default,default);
                }

                // His thighs lie over the sill until his knees have passed it.
                float Edge(Vector3 p) => cab.Step(p,1)-cab.Step(p);

                Vector3 Strap() => Turn.Rot(Turn.Yaw(helper.yaw),Vector3.right)*(.168f*s);

                // By the straps at his shoulders.
                void Grip()
                {
                    if (helper?.Patient==null) return;
                    var centre=(at[Takes.ArmL]+at[Takes.ArmR])*.5f+Vector3.up*(.055f*s);
                    helper.Rail(centre,Strap(),Mathf.SmoothStep(0,1,helper.aid));
                }

                void Dangle(int top,ref Vector3 end,Vector3 outward,float length,float wide,float clear)
                {
                    end=Trail(end,at[top],length*s,Under(end)+clear*s);
                    float gap=Vector3.Dot(end-seat,outward);
                    if (gap<wide*s) end+=outward*((wide*s-gap)*(1-Mathf.Exp(-6*step)));
                    bool arm=top<Takes.LegL;
                    var goal=Vector3.Lerp(at[top+2],end,w);
                    if (arm)
                    {
                        Reach(top-1,goal,Turn.Blend(turn[top+2],turn[top+1],w),.5f,
                            new Vector3(top==Takes.ArmL ? 1 : -1,.5f,0),step);
                        return;
                    }
                    PlaceLeg(top,goal,outward+Vector3.up*1.6f);
                    var to=(at[top]-at[top+2]).normalized;
                    var toe=Vector3.up*.8f+outward*.62f-to*.55f;
                    toe=(toe-to*(Vector3.Dot(toe,to)+.5f)).normalized;
                    var sole=(to-toe*Vector3.Dot(to,toe)).normalized;
                    var foot=Turn.Basis(Vector3.Cross(sole,-toe),sole,-toe);
                    turn[top+2]=Turn.Blend(turn[top+2],Turn.Mul(foot,FootBind),w);
                    BlendJoint(top+3,Turn.Mul(turn[top+2],Turn.About(Vector3.right,Instep+.12f)),w);
                }
            }

            static Vector3 Trail(Vector3 at,Vector3 lead,float length,float floor)
            {
                float rise=lead.y-floor,flat=Mathf.Sqrt(Mathf.Max(.04f*length*length,length*length-rise*rise));
                var d=new Vector3(at.x-lead.x,0,at.z-lead.z);
                float n=d.magnitude;
                if (n>flat || n<.75f*flat) d=n>1e-4f ? d*((n>flat ? flat : .75f*flat)/n) : new Vector3(0,0,flat);
                return new Vector3(lead.x+d.x,floor,lead.z+d.z);
            }
        }
    }
}
