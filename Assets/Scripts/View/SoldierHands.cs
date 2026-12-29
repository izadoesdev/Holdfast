using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Grams of bullet, metres a second at the muzzle and kilograms of empty weapon. Sources in docs/FORMULAS.md, "Free recoil".
        static readonly Dictionary<string,(float bullet,float speed,float weight)> Ballistics=new()
        {
            ["M7"]=(7.32f,915,4.46f), ["M250"]=(7.32f,915,6.6f), ["M240B"]=(9.46f,853,12.5f), ["M110"]=(11.34f,783,6.27f), ["HK416"]=(4.02f,790,3.12f),
            ["AK-12"]=(3.43f,890,3.7f), ["RPK-74M"]=(3.43f,960,4.7f), ["PKP"]=(9.6f,825,8.7f), ["SVD"]=(9.8f,830,4.3f), ["AS Val"]=(16.1f,290,2.5f), ["VSS"]=(16.1f,290,3.4f),
            ["QBZ-191"]=(4.6f,915,3.1f), ["QJB-201"]=(4.6f,915,5), ["QJY-201"]=(9.46f,853,8), ["QBU-191"]=(5,870,4), ["QCW-05"]=(5,150,2.2f),
            ["AKM"]=(7.9f,715,3.3f), ["AKMS"]=(7.9f,715,3.5f), ["RPK"]=(7.9f,745,4.8f), ["RPD"]=(7.9f,735,7.4f), ["PKM"]=(9.6f,825,7.5f), ["Zastava M76"]=(12.8f,730,4.6f)
        };

        // How fast a free weapon jumps back: the momentum of bullet and powder gas over its own weight (SAAMI). A gram of powder gives the bullet 1.2 kJ.
        // A launcher's blast leaves at the back, so little of it reaches the shoulder. By eye.
        const float LauncherKick=.4f;
        static float Kick(InfantryKit kit,Role member,Role team,int slot)
        {
            if (Profile.IsLauncher(member)) return LauncherKick;
            var arm=kit.Weapon(team,member,slot) ?? kit.MachineGun;
            var (bullet,speed,weight)=Ballistics[arm.Name];
            float powder=.5f*bullet*speed*speed/1.2e6f;
            return (bullet+1.75f*powder)*.001f*speed/weight;
        }

        // Shoulder spring stiffness, damping and muzzle pitch per metre are estimates.
        const float PitchPerMetre=1.7f;
        static void ShoulderSpring(ref float kick,ref float speed,float dt)
        {
            const float stiff=1500,damp=44;
            for (float t=dt;t>0;t-=.004f)
            {
                float h=Mathf.Min(t,.004f);
                speed+=(-stiff*kick-damp*speed)*h;
                kick+=speed*h;
            }
            if (Mathf.Abs(kick)+Mathf.Abs(speed)<1e-7f) kick=speed=0;
        }

        internal static float FirstShotPitch(Person p,float dt)
        {
            float speed=Kick(InfantryKit.For(p.Team.Equipment),p.MemberRole,p.Team.Role,p.Slot),distance=0;
            ShoulderSpring(ref distance,ref speed,dt);
            return distance*PitchPerMetre;
        }

        // The take sets the shoulders. Solve the weapon next, then reach for its grips.
        internal sealed partial class Performer
        {
            // How this weapon is held, read once from its own authored takes.
            internal sealed class Hold
            {
                internal static readonly string[] Fingers={"IndexL","IndexTipL","FingersL","FingerTipsL","ThumbL","IndexR","IndexTipR","FingersR","FingerTipsR","ThumbR"};
                // Wrists and eyes as seen from the weapon, the butt and the slung weapon as seen from the chest.
                public Vector3 Left,Right,Butt,Sling;
                public Hold Controller;
                public Quaternion LeftTurn,RightTurn,Head,SlingTurn;
                // How far each wrist is wound on its forearm when it holds the weapon.
                public float LeftRoll,RightRoll;
                public readonly Quaternion[] Finger=new Quaternion[10];
                public Quaternion SafeIndex,SafeTip;
                // The same aim clip can serve a short handguard and a full-length rifle.
                static readonly Dictionary<(AnimationClip,Vector3,Transform),Hold> known=new();

                public static Hold From(Figure f,MagazineKit kit,AnimationClip aim,Transform[] bones,Transform[] fingers,Transform prop)
                {
                    if (aim==null) return null;
                    var shift=kit?.SupportShift ?? default;
                    var socket=kit?.Fist;
                    var key=(aim,shift,socket);
                    if (known.TryGetValue(key,out var h)) return h;
                    h=new Hold();
                    var rig=f.Animation.gameObject;
                    float scale=1/f.Stature;
                    void Grips(Hold item)
                    {
                        var inverse=Turn.Inv(prop.rotation);
                        item.Left=Turn.Rot(inverse,bones[Takes.HandL].position-prop.position)*scale;
                        item.Right=Turn.Rot(inverse,bones[Takes.HandR].position-prop.position)*scale;
                        item.LeftTurn=Turn.Mul(inverse,bones[Takes.HandL].rotation);
                        item.RightTurn=Turn.Mul(inverse,bones[Takes.HandR].rotation);
                    }
                    f.Animation.GetClip("Stand").SampleAnimation(rig,0);
                    h.SafeIndex=fingers[5] ? fingers[5].localRotation : Turn.None;
                    h.SafeTip=fingers[6] ? fingers[6].localRotation : Turn.None;
                    var screen=h.Controller=new Hold();
                    Grips(screen);
                    var torso=Turn.Inv(bones[Chest].rotation);
                    screen.Butt=Turn.Rot(torso,prop.position-bones[Chest].position)*scale;
                    screen.SlingTurn=Turn.Mul(torso,prop.rotation);
                    aim.SampleAnimation(rig,0);
                    Grips(h);
                    if (socket)
                    {
                        // Palm centres in the shared glove bind. Rotate the wrist about the fist.
                        var bend=socket.localRotation;
                        if (kit.Underhand) bend=Turn.Mul(bend,Quaternion.Euler(25,0,0));
                        h.RightTurn=Turn.Mul(bend,h.RightTurn);
                        h.Right=socket.localPosition-Turn.Rot(h.RightTurn,TriggerPalm);
                        h.Left=kit.Support.localPosition-Turn.Rot(h.LeftTurn,SupportPalm);
                    }
                    else h.Left+=shift;
                    var back=Turn.Inv(prop.rotation);
                    var at=prop.position;
                    h.Head=Turn.Mul(back,bones[Takes.Head].rotation);
                    var chest=Turn.Inv(bones[Chest].rotation);
                    h.Butt=(Turn.Rot(chest,at-bones[Chest].position)*scale)+Turn.Rot(Turn.Mul(chest,prop.rotation),Stock);
                    h.LeftRoll=Roll(Takes.ArmL);
                    h.RightRoll=Roll(Takes.ArmR);
                    float Roll(int arm)
                    {
                        var elbow=bones[arm+1].position;
                        var fore=(bones[arm+2].position-elbow).normalized;
                        return Wind(Vector3.Cross(elbow-bones[arm].position,fore).normalized,fore,bones[arm+2].rotation);
                    }
                    for (int i=0;i<10;i++) h.Finger[i]=fingers[i] ? fingers[i].localRotation : Turn.None;
                    f.Animation.GetClip("Drag").SampleAnimation(rig,0);
                    chest=Turn.Inv(bones[Chest].rotation);
                    h.Sling=Turn.Rot(chest,prop.position-bones[Chest].position)*scale;
                    h.SlingTurn=Turn.Mul(chest,prop.rotation);
                    f.Animation.Sample();
                    known.Add(key,h);
                    return h;
                }
            }

            const float WristSpeed=3,ArmHalf=.05f;
            const float ShoulderTravel=.09f,PalmOffset=.072f,LoadGripTime=.12f;
            internal static readonly float Folded=Mathf.Sqrt(Takes.UpperArm*Takes.UpperArm+Takes.Forearm*Takes.Forearm-
                2*Takes.UpperArm*Takes.Forearm*Mathf.Cos(30*Mathf.Deg2Rad));
            static readonly Vector3 TriggerPalm=new(.018635f,.069547f,0),SupportPalm=Vector3.up*.0455f;
            // From the weapon's joint back to its butt plate.
            internal static readonly Vector3 Stock=new Vector3(0,0,.23f);

            // Keep the last two poses. Their velocity matters only on a change of grip.
            struct Held
            {
                Vector3 at,previous,offset,speed,angle,spin,path;
                Quaternion way,prior;
                float step,age,span;
                bool known,free;
                public bool Reaching => age<span;
                public float Phase => Reaching ? age/span : 1;

                public void Release() => step=0;

                public void Place(Vector3 point,Quaternion facing)
                {
                    at=point;
                    way=facing;
                    // A partial rescue grip must not cancel the reach under it.
                    step=0;
                    known=true;
                }

                void Change(Vector3 point,in Quaternion facing,float time,bool carrying)
                {
                    if (!known) return;
                    age=0;
                    span=time;
                    // Follow a moving support, but start a free carry at the actual grip.
                    free=carrying;
                    offset=free ? at : at-point;
                    angle=Turn.Log(Turn.Mul(way,Turn.Inv(facing)));
                    speed=step>0 ? Vector3.ClampMagnitude((at-previous)/step,WristSpeed) : default;
                    spin=step>0 ? Vector3.ClampMagnitude(Turn.Log(Turn.Mul(way,Turn.Inv(prior)))/step,8) : default;
                }

                // Only an unfinished reach needs a trip back out of the moving frame.
                public void Step(ref Vector3 goal,ref Quaternion turn,in Vector3 origin,in Quaternion frame,float dt,float change,float lift=0,bool carrying=false,Vector3 around=default)
                {
                    var back=Turn.Inv(frame);
                    var point=Turn.Rot(back,goal-origin);
                    var facing=Turn.Mul(back,turn);
                    if (change>0)
                    {
                        Change(point,facing,change,carrying);
                        path=Turn.Rot(back,around);
                    }
                    if (Reaching)
                    {
                        age+=dt;
                        Fade(age,span,out float keep,out float carry);
                        var shift=(free ? offset-point : offset)*keep+speed*carry;
                        point+=shift;
                        if (path!=default) point+=path*(4*keep*(1-keep));
                        // Lift the muzzle over prone neighbours before levelling it.
                        var arc=angle*keep+spin*carry;
                        arc.y+=Mathf.Min(0,angle.x)*lift*keep*(1-keep);
                        facing=Turn.Mul(Turn.Exp(arc),facing);
                        goal=origin+Turn.Rot(frame,point);
                        turn=Turn.Mul(frame,facing);
                    }
                    previous=at;
                    prior=way;
                    step=known ? dt : 0;
                    at=point;
                    way=facing;
                    known=true;
                }
            }

            internal const float LowerTime=.42f;
            enum Carriage : byte { Low, Shoulder, Flat, Cradle, Change, High, Upright, Slung, Loose, Screen }
            enum On : byte { Weapon, Tube, Take, Load, Radio, Point, Shield, Smoke, Screen, Wound, Swing }

            struct Hand { public On On; public Held Held; public Touch? Contact; }

            public (Vector3 centre,float halfSpan)? Controls;
            Carriage carriage;
            Held weapon;
            bool unsling,atSill;
            Hand handL,handR;
            Vector3 gunPlace;
            Quaternion gun=Turn.None;
            float raise,raiseSpeed,gait,gaitSpeed;
            float twist,twistSpeed,pitch,pitchSpeed,duck,duckSpeed;
            float regard; int line; bool regards;
            float scan,overSight,look,lookSpeed,lookFrom,nod,nodSpeed,lookGoal,nodGoal,lookFor;
            float kick,kickSpeed,wag;
            // How far his left hand and both hands have let go of the weapon, and how far he is lost in what they do.
            float off,offSpeed,both,bothSpeed,absorbed,absorbedSpeed,lap,lapSpeed,rests,restsSpeed,readyCarry;
            Vector3 lastAim=new Vector3(0,0,1),swing;

            void Seize(in Cue cue)
            {
                BreathPhase=6*Own(7);
                atSill=false;
                gripShift=default;
                sashLean=default;
                if (throws && cue.Throw<0) { task=-1; cast=castSpeed=0; }
                weapon=default;
                unsling=false;
                handL=handR=default;
                raise=cue.Aiming ? 1 : 0;
                scan=cue.Watching ? 1 : 0;
                gait=cue.Velocity.magnitude;
                overSight=look=lookSpeed=nod=nodSpeed=lookFor=kick=kickSpeed=0;
                freeL=freeR=rateL=rateR=foldL=foldR=default;
                swingL=swingR=0;
                if (cue.Aim.sqrMagnitude>.5f) lastAim=cue.Aim.normalized;
            }

            void Recoil(in Cue cue,float dt)
            {
                if (cue.Shot)
                {
                    kickSpeed+=Owner.Tube is { Up:true } ? LauncherKick : Owner.Kick;
                    wag=(Own(61+(int)(cue.Clock*60))-.5f)*2;
                }
                if (kick==0 && kickSpeed==0) return;
                ShoulderSpring(ref kick,ref kickSpeed,dt);
            }

            // Turn one joint of the trunk in the world and carry everything above it.
            void Lean(int joint,in Quaternion by)
            {
                RotateAbove(joint,by,at[joint]);
                if (joint!=Hips) return;
                at[Takes.LegL]=ChildAt(Hips,Takes.LegL);
                at[Takes.LegR]=ChildAt(Hips,Takes.LegR);
            }

            // A chest turn follows the spine. Compose them before moving both arms and head.
            void LeanTrunk(in Quaternion lower,in Quaternion upper)
            {
                turn[Spine]=Turn.Mul(lower,turn[Spine]);
                var chest=at[Spine]+Turn.Rot(lower,at[Chest]-at[Spine]);
                RotateAbove(Chest,Turn.Mul(upper,lower),chest);
            }

            void RotateAbove(int joint,in Quaternion by,Vector3 to)
            {
                var from=at[joint];
                at[joint]=to;
                turn[joint]=Turn.Mul(by,turn[joint]);
                for (int i=joint+1;i<Takes.LegL;i++)
                {
                    turn[i]=Turn.Mul(by,turn[i]);
                    at[i]=to+Turn.Rot(by,at[i]-from);
                }
            }

            // Standing or on a knee he turns to somewhere: eyes first, then shoulders, then hips.
            const float HeadSpeed=420*Mathf.Deg2Rad; // See Posture timing in FORMULAS.md.
            float Ahead(in Cue cue) => Mathf.Clamp(Turn.Wrap((act>=0 && rounds && LookingAround(cue) ? turnTo : cue.Facing)-yaw),-HeadRoom,HeadRoom);
            bool ComesRound(float speed) => !pivots && speed<.3f && (act>=0 && rounds || turning>0);
            bool OnElbows => LevelOf(pose.Held)==Level.Flat && !pivots && gait<.3f;

            // Swing the trunk onto the target; the eyes and rifle finish the job.
            void Trunk(in Cue cue,float dt,in Vector3 side)
            {
                bool aims=(carriage==Carriage.Shoulder || tubeLift>0) && cue.Aiming;
                // Coming round, his shoulders go with his eyes, but never away from where he turns.
                // Turning on planted elbows, and going down after a turn on a knee, his shoulders come behind the rifle and only his head looks ahead.
                // The palms fix his heading on the crest. A glance must not twist him off them.
                float follow=vaults ? 0 : .42f*look*(1-absorbed);
                if (ComesRound(gait) && look*Ahead(cue)<0) follow=0;
                else if (LookingAround(cue)) follow*=Mathf.SmoothStep(0,1,Mathf.Abs(look)/HeadRoom);
                float toward=aims ? Turn.Wrap(Mathf.Atan2(-cue.Aim.x,-cue.Aim.z)-yaw) :
                    tubeLift>0 || pivots || runs>=round.Rise+round.Turn ? Turn.Wrap(cue.Facing-yaw) :
                    follow;
                // On his stomach, with both elbows down, his shoulders face the way his rifle does, near enough for his left hand to hold it with that arm bent.
                bool prone=OnElbows;
                if (prone)
                {
                    var spine=Turn.Rot(turn[Chest],Vector3.up);
                    float across=Turn.Wrap(Mathf.Atan2(-spine.x,-spine.z)-(aims ? Mathf.Atan2(-cue.Aim.x,-cue.Aim.z) : cue.Facing));
                    toward=Mathf.Clamp(across+toward,0,.45f)-across;
                }
                float up=aims ? Mathf.Atan2(cue.Aim.y,Mathf.Sqrt(cue.Aim.x*cue.Aim.x+cue.Aim.z*cue.Aim.z)) : Mathf.Max(0,nod);
                Follow(ref twist,ref twistSpeed,Mathf.Clamp(toward,-1,1),aims || prone || vaults || ComesRound(gait) ? .1f : .22f,dt);
                Follow(ref pitch,ref pitchSpeed,Mathf.Clamp(up,-.6f,.6f),.1f,dt);
                BreathPhase=Mathf.Repeat(BreathPhase+dt*(1.6f+2.6f*cue.Effort),2*Mathf.PI);
                // At a sill the barrel rests on the edge while the shoulders still breathe.
                float held=1-.8f*raise;
                float effort=.022f*cue.Effort;
                float breath=Owner.WindowBlend && !Launcher ? Mathf.Sin(BreathPhase)*(.007f+effort*held) :
                    Mathf.Sin(BreathPhase)*(.007f+effort)*held;
                float lean=pitch*.4f-.17f*duck+.5f*kick+breath+.8f*(1-raise)*heft.y;
                if (pose.Hips.y<.35f) lean=pitch*.4f+breath;
                var half=Turn.Mul(Turn.Yaw(twist*.5f),Turn.About(side,lean));
                // A burst knocks his shoulders away from it.
                float hard=knock.magnitude;
                if (hard>.002f) half=Turn.Mul(Turn.About(Vector3.Cross(Vector3.up,knock)*(1/hard),.5f*Mathf.Min(.6f,hard)),half);
                if (cue.Dust>0)
                {
                    // Put one shoulder into the wind. Shift the head one shoulder travel upwind, half on the march.
                    var wind=Weather.Wind.World(0);
                    float turnAside=Mathf.Atan2(ShoulderTravel,Takes.Offsets[Takes.ArmL].y)*
                        windSide*Vector3.Dot(Turn.Ahead(yaw),wind)*windBrace;
                    float leanInto=Mathf.Atan2(ShoulderTravel,Takes.Offsets[Chest].y+Takes.Offsets[Neck].y);
                    half=Turn.Mul(Turn.About(Vector3.Cross(wind,Vector3.up),leanInto*(cue.Dust+windBrace)*.25f),
                        Turn.Mul(Turn.Yaw(turnAside*.5f),half));
                }
                LeanTrunk(half,half);
            }

            // ------------------------------------------------------------ eyes

            // Alternate scanning the watch sector with checking the path and responding to sound.
            void Gaze(in Cue cue,float dt,float speed)
            {
                float share=(Own(9)-.5f)*1.9f;
                lookFor-=dt;
                if (lookFor<=0)
                {
                    int turnNow=(int)(cue.Clock*3.7f);
                    float a=Own(71+turnNow),b=Own(171+turnNow),c=Own(271+turnNow);
                    nodGoal=-.03f-.1f*Own(371+turnNow);
                    // Uninterrupted looks in the patrol and window footage, in seconds (FORMULAS.md).
                    lookFor=speed>.3f ? 2+2*b : 4+3*b;
                    if (behind>.5f && rise<.35f) { lookGoal=(a-.5f)*HeadRoom; nodGoal=-.1f-.35f*c; }
                    else if (speed>2) lookGoal=c<.55f ? 0 : c>.93f ? Mathf.Sign(share)*1.7f : (a-.5f)*1.7f;
                    else if (speed>.3f) lookGoal=c<.3f ? .15f*share : c>.9f ? Mathf.Sign(share)*2 : share+(a-.5f);
                    else lookGoal=(a-.5f)*HeadRoom;
                }
                // Pointing, he looks along his arm, then round at the men it is meant for.
                float at=pointing ? Owner.PointAt!=default || pointAge<.55f ? pointWay : Mathf.Sign(share)*1.5f : lookGoal;
                if (speed<.3f && !pointing && Scanning(cue))
                {
                    float front=Ahead(cue);
                    at=front+lookGoal*(1-Mathf.Abs(front)/HeadRoom);
                }
                // On his stomach he watches over his rifle, however he lies behind it.
                if (LevelOf(pose.Held)==Level.Flat && speed<.3f) at+=Turn.Wrap(cue.Facing-yaw);
                if (!cue.Aiming && !cue.Leads && Owner.Signal>0 && Owner.Leader.sqrMagnitude>.01f)
                {
                    float lookAt=Stroke(.78f-Owner.Signal-.14f*Owner.Phase,.02f,.24f,.36f,.58f);
                    at=Mathf.Lerp(at,Turn.Wrap(Turn.Bearing(Owner.Leader)-yaw),lookAt);
                }
                // Only the upper spine and head follow a facade. A shot takes priority.
                float elevation=nodGoal;
                var bearing=Controls.HasValue ? cue.Aim : Owner.StreetLook;
                // Look where the next stride goes, including the change of floor.
                if (cue.Entering && !Controls.HasValue && speed>0)
                {
                    var stride=cue.Velocity*Takes.Horizon(1);
                    float rise=steps.Flight ? steps.Ramp(steps.Distance+Vector2.Dot(stride,steps.Along))-steps.Ramp(steps.Distance) : 0;
                    bearing=stride.World(rise).normalized;
                }
                else if (Patient!=null && !Controls.HasValue)
                {
                    // Keep sight of the straps during the pull, then of the path under load.
                    if (cue.Take=="Drag" || cue.Take=="Carry" && lifts)
                        bearing=(Patient.Act.at[Neck]-this.at[Head]).normalized;
                    else if (cue.Take=="Carry" && speed>0) bearing=cue.Velocity.normalized.World(0);
                }
                if ((!cue.Aiming || Controls.HasValue) && !pointing && !hears && dread<=.2f && bearing.sqrMagnitude>.5f)
                {
                    at=Turn.Wrap(Turn.Bearing(bearing.Ground())-yaw);
                    elevation=Mathf.Asin(Mathf.Clamp(bearing.y,-.6f,.6f));
                }
                else if (!cue.Aiming && Owner.WatchYaw!=0) at=Owner.WatchYaw;
                if (Regards(cue,dt,speed)) (at,elevation)=(Mathf.Clamp(Turn.Wrap(Turn.Bearing(Owner.Partner.Ground())-yaw),-1.9f,1.9f),
                    Mathf.Clamp(Mathf.Atan2(Owner.Partner.y,Owner.Partner.Ground().magnitude),-.6f,.6f));
                if (hears) at=Turn.Wrap(heardWay-yaw);
                // Coming round on his stomach he looks where he is going.
                if (pivots) at=Mathf.Clamp(arc*(1-share),-1.1f,1.1f);
                bool comes=ComesRound(speed);
                if (comes || speed<.3f && LookingAround(cue) && Mathf.Abs(Turn.Wrap(cue.Facing-yaw))>HeadRoom) at=Ahead(cue);
                else if (sights && !cue.Watching && !Controls.HasValue) at=Turn.Wrap(Turn.Bearing(Eyes.Ground())-yaw);
                if (dread>.2f)
                {
                    // Away from the grenade, whichever side is nearer.
                    float to=Turn.Wrap(bombWay-yaw);
                    at=Mathf.Abs(to)>1.9f ? 0 : (Mathf.Abs(to)<.25f ? Own(91)<.5f : to>0) ? -.95f : .95f;
                }
                float before=look-Turn.Wrap(yaw-lookFrom);
                lookFrom=yaw;
                float half=dread>.2f ? .06f : speed>2 ? .13f : .1f;
                if (!comes && !hears && !regards && !pointing && !cue.Alert && !cue.Aiming && dread==0 && Mathf.Abs(at)<HeadRoom)
                    half*=2;
                Follow(ref look,ref lookSpeed,Mathf.Clamp(at,-2,2),half,dt);
                // His head turns on top of what his body turns, but only so fast in all.
                if (comes) look=Mathf.Clamp(look,before-HeadSpeed*dt,before+HeadSpeed*dt);
                Follow(ref nod,ref nodSpeed,Receiving ? -.26f : carriage==Carriage.Screen && speed<.3f && !hears ? -.53f : elevation,.12f,dt);
            }

            // A listener looks over first. A speaker starts looking away. See Conversation in FORMULAS.md.
            bool Regards(in Cue cue,float dt,float speed)
            {
                if (Owner.Partner==default || cue.Aiming || cue.Shot || cue.Alert || cue.Called || pointing ||
                    hears || pivots || dread>.2f || throws || down || Controls.HasValue)
                {
                    line=0;
                    return regards=false;
                }
                bool next=cue.Fresh || line!=Owner.Line;
                line=Owner.Line;
                regard-=dt;
                if (!next && regard>0) return regards;
                regards=next ? !Owner.Speaks : !regards;
                float share=Owner.Speaks ? .41f : .75f,chance=Own(471+(int)(cue.Clock*3.7f));
                regard=speed>.3f ? 1 : 2+2.6f*chance;
                if (!regards) regard*=(1-share)/share*(next ? chance : 1);
                return regards;
            }

            float UnderCover => behind*(1-Mathf.Clamp01(rise*1.6f));
            void Face(float ahead,float dust)
            {
                if (down) return;
                // Seen from the chest, so that a stooped man still holds his head up.
                var chest=turn[Chest];
                float side=Mathf.Clamp(Turn.Wrap(yaw+look-ahead),-1.25f,1.25f);
                float lowered=.35f*duck+.2f*folded+.28f*UnderCover;
                float lift=Mathf.Clamp01(nod*10);
                var want=Turn.Mul(Turn.Yaw(ahead+side),Turn.About(Vector3.right,nod+1.3f*heft.y-lowered*(1-lift)-.45f*dread));
                if (task>=0 && !throws) want=Turn.Blend(want,Turn.Mul(Turn.Yaw(yaw),eyes),absorbed);
                if (dust>0) want=Turn.Blend(want,Turn.Mul(Turn.Yaw(ahead),Turn.About(Vector3.right,-.28f)),dust);
                // A neck only goes so far, and a little of the take's own bobbing stays in.
                var bent=Turn.Log(Turn.Mul(Turn.Inv(chest),want));
                bent=new Vector3(Mathf.Clamp(bent.x,-.8f,.95f),Mathf.Clamp(bent.y,-1.2f,1.2f),Mathf.Clamp(bent.z,-.45f,.45f));
                turn[Head]=Turn.Blend(Turn.Mul(chest,Turn.Exp(bent)),turn[Head],task>=0 ? 0 : Mathf.Lerp(.18f*(1-lift),1,absorbed)*(1-dust));
                turn[Neck]=Turn.Blend(chest,turn[Head],.5f);
                at[Head]=ChildAt(Neck,Head);
            }

            // The way a trunk faces, whether it is upright or lies on its front.
            static float Heading(in Quaternion chest)
            {
                var f=Turn.Rot(chest,new Vector3(0,0,-1));
                var u=Turn.Rot(chest,Vector3.up);
                float w=1-u.y;
                return Mathf.Atan2(-(f.x+u.x*w),-(f.z+u.z*w));
            }

            // ------------------------------------------------------------ weapon

            // Shoulder-relative butt position, muzzle drop, sideways sweep and roll.
            readonly struct Grasp
            {
                public readonly Vector3 Butt;
                public readonly float Down,Across,Tip;
                public Grasp(float x,float y,float z,float down,float across,float tip) => (Butt,Down,Across,Tip)=(new Vector3(x,y,z),down,across,tip);
                public static Grasp Mix(in Grasp a,in Grasp b,float t)
                {
                    if (t==0) return a;
                    var p=Vector3.LerpUnclamped(a.Butt,b.Butt,t);
                    return new Grasp(p.x,p.y,p.z,Mathf.LerpUnclamped(a.Down,b.Down,t),Mathf.LerpUnclamped(a.Across,b.Across,t),Mathf.LerpUnclamped(a.Tip,b.Tip,t));
                }
            }

            // Men carry the same rifle differently, and each keeps his own way.
            Grasp Carry()
            {
                float way=Own(21),a=Own(22)-.5f,b=Own(23)-.5f;
                // Keep the same carry side across gait changes to avoid sweeping a neighbour.
                var high=new Grasp(-.07f,-.16f,-.03f,-.72f+.25f*a,.4f+.25f*b,.1f);
                Grasp walk=way<.45f ? new Grasp(-.03f,-.03f,.01f,.74f+.24f*a,.3f+.3f*b,.05f) :
                    way<.75f ? new Grasp(-.10f,-.10f,-.03f,.55f+.2f*a,.95f+.25f*b,.2f) :
                    way<.8f ? new Grasp(-.05f,-.06f,.02f,.22f+.16f*a,.3f+.3f*b,.05f) :
                    way<.88f ? high : new Grasp(-.10f,-.10f,-.05f,.55f+.2f*a,.55f+.2f*b,.1f);
                walk=Grasp.Mix(walk,new Grasp(-.03f,-.04f,.01f,.42f+.2f*a,.2f+.3f*b,.05f),.8f*Mathf.SmoothStep(0,1,(.78f-shownHips.y)/.18f));
                // Running he points it where he goes, muzzle well down. A few hold it level or up beside the face.
                var ready=new Grasp(-.05f,-.1f,.01f,.12f+.2f*a,.18f+.3f*b,.05f);
                Grasp run=way<.68f ? new Grasp(-.04f,-.08f,.0f,.66f+.26f*a,.16f+.3f*b,.05f) :
                    way<.8f ? ready :
                    way<.88f ? high :
                    new Grasp(-.02f,-.14f,.03f,.72f+.2f*a,.3f+.2f*b,.05f);
                var sprint=Grasp.Mix(run,new Grasp(-.07f,-.15f,-.02f,.5f+.3f*a,.5f+.3f*b,.1f),.5f);
                float r=Mathf.SmoothStep(0,1,(gait-1.7f)/1f),s=Mathf.SmoothStep(0,1,(gait-3.7f)/1f);
                var g=Grasp.Mix(Grasp.Mix(walk,run,r),sprint,s);
                // An unhurried patrol keeps the same low or cradled hold as a halt.
                if (rests>0)
                {
                    var relaxed=Dealt(25,true)<.6f ? new Grasp(-.04f,-.1f,0,.95f+.3f*a,.45f+.4f*b,.05f) :
                        new Grasp(-.09f,-.2f,-.03f,.68f+.2f*a,1.05f+.25f*b,.2f);
                    g=Grasp.Mix(g,relaxed,rests);
                }
                // Bent double it hangs under his chest.
                g=Grasp.Mix(g,new Grasp(-.06f,-.13f,-.02f,.5f+.35f*a,.2f+.35f*b,.05f),.75f*folded);
                if (readyCarry>0) g=Grasp.Mix(g,ready,readyCarry);
                if (behind>0)
                {
                    // Angle long weapons up along the wall to keep the muzzle off the ground.
                    bool longGun=Owner.Muzzle.z<-.79f || way is >=.8f and <.88f;
                    var tucked=longGun ? new Grasp(-.04f,-.21f,.02f,-.84f+.2f*a,.86f+.2f*b,.12f)
                                       : new Grasp(-.03f,-.04f,.02f,.62f+.1f*a,.27f+.18f*b,.05f);
                    g=Grasp.Mix(g,tucked,behind);
                }
                // Throwing, he keeps it in his left hand, low across his front.
                if (throws) g=Grasp.Mix(g,new Grasp(.02f,-.2f,-.02f,.55f,.75f,.1f),cast);
                g=Grasp.Mix(g,new Grasp(-.03f,-.17f,.02f,.8f,.35f,0),.7f*Mathf.Max(point,off));
                // With both hands off it, it hangs on its sling.
                return Grasp.Mix(g,new Grasp(-.01f,-.1f,-.03f,1.3f,.35f,0),both);
            }

            static Quaternion Barrel(Vector3 along,float tip)
            {
                var z=-along;
                var x=Vector3.Cross(Vector3.up,z);
                x=x.sqrMagnitude<1e-6f ? Vector3.right : x.normalized;
                var basis=Turn.Basis(x,Vector3.Cross(z,x),z);
                return tip==0 ? basis : Turn.Mul(Turn.About(along,tip),basis);
            }

            // Eye is head-local. Neck and cheek angles are relative to the sight.
            static readonly Vector3 Eye=new(-.0315f,.0815f,-.1098f);
            static readonly Quaternion Cheek=Quaternion.Euler(-13,3,15),LeanIn=Quaternion.Euler(-20,0,31);
            static readonly Quaternion Braced=Quaternion.Euler(5,4,14),TallNeck=Quaternion.Euler(-22,0,31);
            Profile Issued => Profile.Roster[(int)Owner.WeaponRole];
            bool Gunner => Issued.HandWeapon==Siltline.Weapon.Machinegun;
            float BagRest => Gunner && Owner.Bags.Radius>0 ? extension : 0;
            float OnSight => raise*raise*(3-2*raise)*Mathf.Lerp(1,Mathf.Clamp01(2*rise-1),Mathf.Clamp01(behind));
            bool Missile => Issued.AirLauncher;
            Quaternion SightHead => Missile ? magazine.Cheek.localRotation : Turn.Blend(Cheek,Braced,BagRest);
            static Quaternion LauncherNeck(bool underhand) => Quaternion.Euler(-14,0,underhand ? 28 : 8);
            Quaternion SightNeck => Missile ? LauncherNeck(magazine.Underhand) : Turn.Blend(LeanIn,TallNeck,BagRest);

            bool RifleSight => (!Launcher || Missile) && Owner.EyeCup!=default;

            const float EyeRelief=.077f;
            Vector3 SightOffset(Quaternion neck,Quaternion head,Vector3 cup)
            {
                var pupil=Turn.Rot(neck,Takes.Offsets[Head])+Turn.Rot(head,Eye);
                return (pupil-cup)*stature-Vector3.forward*EyeRelief;
            }

            void KickBack(ref Vector3 place,ref Quaternion way)
            {
                if (Mathf.Abs(kick)>1e-5f)
                {
                    place+=Turn.Rot(way,new Vector3(0,0,kick*stature));
                    way=Turn.Mul(way,Turn.Mul(Turn.About(Vector3.right,kick*PitchPerMetre),Turn.Yaw(kick*.5f*wag)));
                }
            }

            // Split the clearance for a high sight between tube cant and shoulder dip.
            Quaternion SeatTube(in Quaternion axis,Vector3 offset,float shoulder,bool underhand,float weight,float yawBack=0)
            {
                var right=Turn.Rot(Turn.Inv(axis),at[Takes.ArmR]-at[Neck])/stature;
                Quaternion bend;
                if (underhand) bend=Quaternion.Euler(0,0,23)*Quaternion.Euler(0,20,0);
                else
                {
                    // Top of the sleeve over the arm joint, from Art/soldier.py.
                    float over=right.y-offset.y+.079f*1.09f-shoulder;
                    bend=Turn.About(Vector3.forward,Mathf.Atan2(Mathf.Max(0,over),Mathf.Abs(right.x)));
                    if (yawBack!=0) bend=Turn.Mul(Turn.Yaw(yawBack*Mathf.Deg2Rad),bend);
                }
                Lean(Spine,Turn.Mul(Turn.Mul(axis,Turn.Blend(Turn.None,bend,weight)),Turn.Inv(axis)));
                return underhand ? Turn.Mul(axis,Quaternion.Euler(0,0,-20)) : axis;
            }

            internal static readonly Vector3 HelmetCentre=new(0,.174f,-.018f);
            // Keep the rifle rigid and solve for one translation of both grips.
            // A contact is a separating plane, expressed at the proposed grip, in world metres.
            ref struct GripSpace
            {
                readonly System.Span<Vector4> planes;
                int count;
                public GripSpace(System.Span<Vector4> room) { planes=room; count=0; }

                public void Bound(Vector3 normal,float distance)
                {
                    planes[count++]=new Vector4(normal.x,normal.y,normal.z,distance);
                }

                public Vector3 Fit(Vector3 left,Vector3 right,float reach)
                {
                    Vector3 by=default;
                    // Project again only if another contact moved us back through a plane.
                    for (int pass=0;pass<3;pass++)
                    {
                        var last=by;
                        for (int i=0;i<count;i++)
                        {
                            var p=planes[i];
                            Vector3 n=new(p.x,p.y,p.z);
                            float d=p.w-Vector3.Dot(n,by);
                            if (d>0) by+=n*d;
                        }
                        if (by!=default)
                        {
                            by=Vector3.ClampMagnitude(left+by,reach)-left;
                            by=Vector3.ClampMagnitude(right+by,reach)-right;
                        }
                        if ((last-by).sqrMagnitude<1e-10f) break;
                    }
                    return by;
                }
            }

            bool SightedRifle => RifleSight && !Missile;
            Vector3 gripShift;
            void FitHold(in Cue cue,bool vest,bool sight,bool rifle)
            {
                // Floor, wall, two knees, two gloves on one vest, four head contacts.
                var space=new GripSpace(stackalloc Vector4[9]);
                if (rifle)
                {
                    var butt=OnGun(Stock);
                    var tip=OnGun(Owner.Muzzle);
                    var barrel=tip-butt;
                    float radius=KitRadius(Owner.WeaponRole)*GunScale;
                    space.Bound(Vector3.up,Mathf.Max(Floor(cue,tip)-tip.y,Floor(cue,butt)-butt.y)+.05f*stature);
                    if (!Owner.WindowBlend && Owner.SashHalf>0)
                        space.Bound(-Owner.TuckNormal,Vector3.Dot(tip-Owner.Sash,Owner.TuckNormal)+Wall+radius);
                    for (int i=0;i<2 && BracedKnee;i++)
                    {
                        var knee=i==0 ? KneeAtGrip(Takes.LegL,left) : KneeAtGrip(Takes.LegR,right);
                        // Keep the same side of a knee while the barrel passes it.
                        var d=butt-knee+gripShift;
                        d+=barrel*Mathf.Clamp01(-Vector3.Dot(d,barrel)/barrel.sqrMagnitude);
                        float clearance=Takes.KneeRadius*stature+radius;
                        var side=d.normalized;
                        space.Bound(side,clearance-Vector3.Dot(side,d-gripShift));
                    }
                }
                if (sight)
                {
                    const float Hood=.183f;
                    var low=OnGun(GripBottom);
                    float share=cue.Wall!=default ? 1 : 1-Mathf.Clamp01((low.y-Floor(cue,low))/(Hood*stature)-.05f);
                    var back=Turn.Inv(gun);
                    var blocked=Turn.Rot(back,cue.Wall!=default ? cue.Wall.World(0) : Vector3.down);
                    var centre=Turn.Rot(back,at[Head]-gunPlace)-Owner.EyeCup*stature;
                    var head=Turn.Mul(back,turn[Head]);
                    Mask(ref space,HelmetCentre,.179f);
                    Mask(ref space,new Vector3(0,.208f,-.125f),.112f);
                    Mask(ref space,HelmetCentre,Hood,true);
                    Mask(ref space,new Vector3(0,.024f,-.017f),.156f);

                    void Mask(ref GripSpace room,Vector3 point,float radius,bool hood=false)
                    {
                        var d=centre+Turn.Rot(head,point)*stature;
                        if (hood) d.y-=.035f*stature;
                        d.z-=Mathf.Clamp(d.z,-.29f*stature,hood ? -.11f*stature : 0);
                        radius*=stature;
                        if (d.sqrMagnitude>=radius*radius)
                        {
                            if (rifle) room.Bound(Turn.Rot(gun,-d.normalized),radius-d.magnitude);
                            return;
                        }
                        var by=d-d.normalized*radius;
                        float into=Vector3.Dot(d,blocked);
                        if (into<0)
                        {
                            d-=blocked*into;
                            by=Vector3.Lerp(by,d-d.normalized*Mathf.Sqrt(Mathf.Max(0,radius*radius-into*into)),share);
                        }
                        if (rifle) room.Bound(Turn.Rot(gun,by.normalized),by.magnitude);
                        else
                        {
                            gunPlace+=Turn.Rot(gun,by);
                            centre-=by;
                        }
                    }
                }
                if (vest)
                {
                    float carry=carriage==Carriage.Shoulder ? Mathf.Max(1-OnSight,Owner.TuckWeight) : 1;
                    if (carry>0)
                    {
                        float depth=Mathf.Max(SleeveRoom(OnGun(hold.Left),1),SleeveRoom(OnGun(hold.Right),-1));
                        var front=Turn.Rot(turn[Chest],Vector3.back);
                        if (rifle) space.Bound(front,depth>0 ? depth*carry : depth);
                        else if (depth>0) gunPlace+=front*(depth*carry);
                    }
                }
                if (!rifle) return;
                gripShift=space.Fit(OnGun(hold.Left)-at[Takes.ArmL],OnGun(hold.Right)-at[Takes.ArmR],
                    (Takes.UpperArm+Takes.Forearm)*stature);
                gunPlace+=gripShift;
            }

            (Vector3 at,Quaternion turn) SlungWeapon()
            {
                var chest=turn[Chest];
                if (tubeLift>0 || Owner.Pair!=null)
                {
                    var slot=tubeLift>0 ? Owner.Tube.Rifle : Launcher ? Owner.Pair.Back : Owner.Pair.Front;
                    return (at[Chest]+Turn.Rot(chest,slot.localPosition)*stature,Turn.Mul(chest,slot.localRotation));
                }
                // The reference take was baked with the 92 mm controller.
                var sling=hold.Sling;
                if (!Issued.PilotsDrone) sling.z+=KitRadius(Owner.WeaponRole)-.092f;
                // It was recorded over a field pack 38 cm deep. Without one the rifle lies on his back.
                if (Owner.Medic==null && Owner.Person.Load==FieldLoad.NoPack) sling.z-=.384f-Owner.Fall.Depth;
                var hang=hold.SlingTurn;
                if (Owner.Medic!=null) (sling,hang)=MedicSling(Owner.Army,sling,hang,Owner.Medic.Sling);
                return (at[Chest]+Turn.Rot(chest,sling)*stature,Turn.Mul(chest,hang));
            }

            (Vector3 at,Quaternion turn) Weapon(bool watch,float heading,in Cue cue)
            {
                var chest=turn[Chest];
                Quaternion q;
                Vector3 butt=hold.Butt;
                switch (carriage)
                {
                    case Carriage.Screen:
                        return (at[Chest]+Turn.Rot(chest,hold.Controller.Butt)*stature,Turn.Mul(chest,hold.Controller.SlingTurn));
                    case Carriage.Slung: return SlungWeapon();
                    case Carriage.Upright:
                    {
                        // StepOff seats the hips and rifle together, including on a tilted bed.
                        ref readonly var seat=ref Owner.Exit;
                        float height=Vector3.Dot(seat.Anchor-seat.Place,seat.Up);
                        var foot=at[Hips]+Turn.Rot(turn[Hips],new Vector3(-.05f*stature,-height,-.47f*stature));
                        var z=new Vector3(-.17f,-1,-.17f).normalized;
                        var x=Vector3.Cross(Vector3.forward,z).normalized;
                        q=Turn.Mul(turn[Hips],Turn.Basis(x,Vector3.Cross(z,x),z));
                        return (foot-Turn.Rot(q,Stock)*GunScale,q);
                    }
                    case Carriage.Flat when !covered && Gunner && magazine?.BipodRest!=null:
                    case Carriage.Shoulder:
                        q=Barrel(carriage==Carriage.Flat && !watch ? Turn.Ahead(yaw) :
                            cue.Shot || Owner.Releasing ? lastAim : OverLip(chest,butt),0);
                        if (RifleSight)
                        {
                            var offset=SightOffset(SightNeck,SightHead,Owner.EyeCup);
                            if (Missile)
                                q=SeatTube(q,offset/stature,magazine.Shoulder.localPosition.y,magazine.Underhand,OnSight);
                            return (at[Neck]+Turn.Rot(q,offset),q);
                        }
                        break;
                    case Carriage.High:
                    {
                        // Hold the rifle opposite the planted palm, by the fore-end if the firing hand bears weight.
                        bool left=WallSpotR!=default;
                        var outside=Turn.Rot(Turn.Yaw(yaw),left ? Vector3.right : Vector3.left);
                        var shoulder=at[left ? Takes.ArmL : Takes.ArmR];
                        var ahead=Turn.Ahead(yaw);
                        var wrist=shoulder+(outside*.16f+ahead*.21f-Vector3.up*.12f)*stature;
                        q=Barrel((Vector3.up+outside*.32f+ahead*.34f).normalized,0);
                        return (wrist-Turn.Rot(q,left ? hold.Left : hold.Right)*GunScale,q);
                    }
                    case Carriage.Flat:
                    {
                        var along=watch ? lastAim : Turn.Ahead(yaw+.5f*twist);
                        // Lower it along the face of the bags before his shoulders pitch forward.
                        if (cue.Wall!=default) along=Turn.Ahead(Turn.Bearing(cue.Wall)-1f);
                        along.y=-.03f;
                        q=Barrel(along.normalized,.06f);
                        butt+=new Vector3(0,.0f,-.03f);
                        break;
                    }
                    case Carriage.Cradle:
                    {
                        // Crawling, it lies across both forearms and goes with the hands.
                        var l=at[Takes.HandL]+Turn.Rot(turn[Takes.HandL],new Vector3(0,.07f,0))*stature;
                        var r=at[Takes.HandR]+Turn.Rot(turn[Takes.HandR],new Vector3(0,.07f,0))*stature;
                        var along=l-r;
                        along=along.sqrMagnitude<.0025f ? Turn.Ahead(yaw) : along.normalized;
                        along=(along+Turn.Ahead(yaw)*.6f).normalized;
                        q=Barrel(along,.2f);
                        return ((l+r)*.5f-Turn.Rot(q,(hold.Left+hold.Right)*.5f)*stature+new Vector3(0,.03f,0),q);
                    }
                    case Carriage.Change:
                        return ChangeWeapon(cue);
                    default:
                    {
                        var g=Carry();
                        // A free rifle folds across the body. A bipod comes straight up to its rest.
                        if (cue.Wall!=default && magazine?.BipodRest==null)
                            heading+=Mathf.Min(0,Turn.Wrap(Turn.Bearing(cue.Wall)-heading))*UnderCover;
                        var frame=Turn.Blend(Turn.Yaw(heading),chest,.3f*(1-behind));
                        q=Turn.Mul(frame,Barrel(Way(g.Down,g.Across),g.Tip));
                        q=Turn.Mul(Turn.Mul(chest,Turn.Mul(Turn.Exp(shownSpin*.8f),Turn.Inv(chest))),q);
                        butt+=g.Butt+shownShift*.8f;
                        break;
                    }
                }
                var place=at[Chest]+(Turn.Rot(chest,butt)-Turn.Rot(q,Stock))*stature;
                if (lap>0 && carriage==Carriage.Low) OnLap(ref place,ref q);
                return (place,q);
            }

            // Rest the rifle on the higher thigh with the magazine between the knees.
            void OnLap(ref Vector3 place,ref Quaternion q)
            {
                const float Along=.2f,Thigh=.115f; // From the hip joint; from the bone to the middle of a weapon on top of it.
                var left=(at[Takes.ShinL]-at[Takes.LegL]).normalized;
                var right=(at[Takes.ShinR]-at[Takes.LegR]).normalized;
                var spot=at[Takes.LegR]+right*(Along*stature);
                var across=at[Takes.LegL]+left*(Along*stature)-spot;
                float wide=Mathf.Max(across.Ground().magnitude,.01f),slope=Mathf.Clamp(across.y/wide,-.2f,.2f);
                spot.y+=Mathf.Max(0,across.y-slope*wide)+Thigh*stature;
                var barrel=across.Ground().normalized.World(slope).normalized;
                var side=Vector3.Cross(barrel,Vector3.up).normalized;
                if (side==default) return;
                float t=Mathf.Clamp01(lap);
                place=Vector3.LerpUnclamped(place,spot,t);
                q=Turn.Blend(q,Turn.Basis(side,Vector3.Cross(side,barrel),-barrel),t);
            }

            // Come up on the elbows, pelvis on the ground, until this point of the trunk is so much higher.
            Vector3 Rise(Vector3 from,float by)
            {
                var back=from-at[Spine];
                float span=back.magnitude;
                float h=Mathf.Clamp(back.y+by,-span,span);
                var raised=(back.Ground().normalized*Mathf.Sqrt(Mathf.Max(0,span*span-h*h))).World(h);
                Lean(Spine,Turn.Between(back/span,raised/span));
                return raised-back+SpareBack();
            }

            internal Vector3 GripBottom => new Vector3(0,Mathf.Min(magazine?.Deep ?? 0,hold.Right.y-.045f),magazine?.Seat.localPosition.z ?? 0);
            float propped,propSpeed;
            // Clear both the magazine and the gripping fist when prone.
            void Prop(in Cue cue,bool watch,bool holds)
            {
                float need=0;
                bool sighted=false;
                Vector3 place=default;
                Quaternion way;
                if (holds)
                {
                    (place,way)=Weapon(watch,Heading(turn[Chest]),cue);
                    sighted=RifleSight && carriage==Carriage.Shoulder;
                    var low=place+Turn.Rot(way,GripBottom)*GunScale;
                    // Only the trench floor supports elbows. Resolve muzzle clearance separately.
                    if (cue.Ground!=null && cue.Ground.Wall!=Vector3.zero)
                        low=cue.Ground.Inside(low,KitRadius(Owner.WeaponRole)*GunScale);
                    need=Mathf.Max(0,Floor(cue,low)+.01f*stature-low.y);
                    if (!sighted) place+=Turn.Rot(way,Stock)*stature;
                }
                if (cue.Fresh) (propped,propSpeed)=(need,0);
                else Follow(ref propped,ref propSpeed,need,.1f,cue.Dt);
                if (propped<.0005f) { propped=propSpeed=0; return; }
                Rise(holds && !sighted ? place : at[Neck],propped);
            }

            static Vector3 Way(float down,float across) =>
                new Vector3(Mathf.Sin(across)*Mathf.Cos(down),-Mathf.Sin(down),-Mathf.Cos(across)*Mathf.Cos(down));

            // The axis through a closed fist, as in Art/motion/work.py.
            static readonly Vector3 Shaft=new Vector3(0,.4226f,.9063f);
            Quaternion rollGrip,leftGun;
            Vector3 leftPlace;

            void RollWeapon(in Cue cue,float dt)
            {
                // The arms draw in and extend over the first and last fifth of the take.
                float u=Turning ? Mathf.InverseLerp(takes.Acts[act].From,takes.Acts[act].To,time*Takes.Fps) : cue.Evade.Elapsed/cue.Evade.Total;
                float tuck=Mathf.SmoothStep(0,1,Turning ? 3.2f*(1-u) : 5*Mathf.Min(u,1-u));
                var face=Turn.Yaw(yaw);
                gun=Turn.Blend(face,Turn.Mul(turn[Chest],rollGrip),tuck);
                gunPlace=(at[Takes.HandL]+at[Takes.HandR]-Turn.Rot(gun,hold.Left+hold.Right)*GunScale)*.5f;
                if (Turning)
                {
                    // His hands go to it where it lies and bring it to his chest.
                    float has=Mathf.SmoothStep(0,1,(clock-begun[act]-.1f)/.6f);
                    gun=Turn.Blend(leftGun,gun,has);
                    // Lift it alongside him before drawing it across his vest.
                    float rise=Mathf.Max(0,at[Chest].y+ChestDepth(Owner.Person.Load)*stature-leftPlace.y);
                    gunPlace=Vector3.Lerp(leftPlace,gunPlace,has)+Vector3.up*(rise*has*(1-has)*2);
                }
                weapon.Step(ref gunPlace,ref gun,at[Head],face,dt,carriage==Carriage.Cradle ? 0 : calm);
                carriage=Carriage.Cradle;
                groundRest=extension=raise=raiseSpeed=0;
                magazine?.Deploy(0);
                var tip=OnGun(Owner.Muzzle);
                var butt=OnGun(Stock);
                float lift=Mathf.Max(Floor(cue,tip)-tip.y,Floor(cue,butt)-butt.y)+KitRadius(Owner.WeaponRole)*GunScale;
                var bottom=OnGun(GripBottom);
                gunPlace.y+=Mathf.Max(0,Mathf.Max(lift,Floor(cue,bottom)+.01f*stature-bottom.y));
                handL.On=handR.On=On.Weapon;
                MoveHands(cue);
            }

            void Arm(in Cue cue,float dt,float speed)
            {
                Passing=false;
                var tube=Owner.Tube;
                if (tube!=null) DrawLight(tube,cue,dt);
                bool changing=Loading(cue);
                Recoil(cue,dt);
                if (down) { Assist(cue); Slump(cue,dt); return; }
                loose=false;
                if (Rolling && !Owner.BareHands) { RollWeapon(cue,dt); return; }
                int let=!easy || cue.Dust>0 && act<0 && ease!=Takes.Use.Sit ? 0 : task>=0 && !throws && cast>.5f ? over.Held : pose.Held;
                bool busyL=(let&16)!=0,busyR=(let&32)!=0;
                Follow(ref off,ref offSpeed,busyL ? 1 : 0,.14f,dt);
                Follow(ref both,ref bothSpeed,busyL && busyR ? 1 : 0,.14f,dt);
                Follow(ref lap,ref lapSpeed,easy && (ease==Takes.Use.Sit && shownHips.y<.25f || busyL && busyR && shownHips.y<.45f) ? 1 : 0,.14f,dt);
                bool patrol=cue.Take is "Walk" or "Run" && !cue.Alert && !cue.Aiming && !cue.Called && wary<.15f;
                Follow(ref rests,ref restsSpeed,easy || patrol ? 1 : 0,.25f,dt);
                float ready=cue.Entering && !Launcher && !shies ? 1 : 0;
                readyCarry=cue.Fresh ? ready : Mathf.MoveTowards(readyCarry,ready,dt/ShoulderTime);
                Follow(ref absorbed,ref absorbedSpeed,labours || ropes || Lowering || easy && !hears && !regards && !rounds && (act>=0 || task>=0 && taskTime*Takes.Fps<takes.Acts[task].To) ? 1 : 0,.16f,dt);
                // A sentry can look away without taking the stock out of his shoulder.
                scan=cue.Shot ? 0 : Mathf.MoveTowards(scan,cue.Watching ? 1 : 0,dt/ShoulderTime);
                Gaze(cue,dt,speed);
                float glance=cue.OnReport && RifleSight && !Launcher ?
                    Stroke(lookFor,0,ShoulderTime,3*ShoulderTime,4*ShoulderTime) : 0;
                overSight=cue.Shot ? 0 : Mathf.MoveTowards(overSight,glance,dt/ShoulderTime);
                var level=LevelOf(pose.Held);
                // Scan from planted elbows and start the next shot on the watch bearing.
                bool watch=!cue.Aiming && (tubeLift>0 || cue.Prone && (cue.Alert || level==Level.Flat));
                if (watch || cue.Aiming && cue.Aim.sqrMagnitude>.5f)
                {
                    var aim=watch ? Turn.Ahead(cue.Facing) : cue.Aim.normalized;
                    // A slung weapon has no old sight line. Its draw already turns it to the new one.
                    if (carriage==Carriage.Slung && Missile) (lastAim,swing)=(aim,default);
                    var turned=Turn.Between(lastAim,aim);
                    var left=Turn.Log(turned);
                    Settle(ref left,ref swing,.045f,dt);
                    lastAim=Turn.Rot(Turn.Exp(-left),aim).normalized;
                }
                else swing=default;
                var (slung,hands)=Controls.HasValue ? (true,true) : Task(cue);
                // Throwing himself down he leads with the rifle, and lands behind it.
                bool falls=act>=0 && takes.Acts[act].Name is "prone" or "kneel-prone" && time*Takes.Fps<takes.Acts[act].Mark;
                // Finish the lift if the target disappears for a tick while he is rising.
                bool lifting=covered && carriage==Carriage.Shoulder && riseSpeed>0 && !changing && !throws;
                bool onTarget=cue.Aiming && (!covered || climbs && (carriage==Carriage.Shoulder || behind>.5f));
                // A cancelled dive can already be a run while he is still pushing off his elbows. A seated man is as low, but upright.
                bool flat=level==Level.Flat || !covered && !easy && at[Head].y-root.y < -Owner.Muzzle.z*GunScale;
                var want=slung || tubeLift>0 ? Carriage.Slung : vaults && hands ? Carriage.High : Owner.Operator is { Armed:false } ? Carriage.Screen :
                    changing && cue.Reload>.05f && cue.Reload<cue.ReloadSpan-.38f ? Carriage.Change :
                    !shies && (!falls || fires) && (onTarget || lifting) || changing && raise>.5f ? Carriage.Shoulder :
                    falls ? Carriage.Flat : cue.Take=="Ride" ? Carriage.Upright : !flat ? Carriage.Low : cue.Take=="Crawl" ? Carriage.Cradle : Carriage.Flat;
                if (Missile && Owner.EmptyTube && want==Carriage.Shoulder) want=Carriage.Low;
                if (Missile && !slung && cue.ReloadSpan<=0 && !cue.Shot && !Owner.EmptyTube &&
                    (flat || falls) && !throws && !vaults)
                {
                    want=Carriage.Slung;
                    hands=true;
                }
                bool switched=want!=carriage;
                float span=vaults && hands ? .15f : want switch
                {
                    Carriage.Shoulder or Carriage.Change or Carriage.Flat=>ShoulderTime,
                    Carriage.Low when covered=>.22f,
                    Carriage.Slung=>SlingTime,
                    _=>carriage==Carriage.Flat ? .6f : LowerTime
                };
                if (switched) unsling=Missile && (carriage==Carriage.Slung && want==Carriage.Shoulder ||
                    want==Carriage.Slung && !slung && carriage is (Carriage.Shoulder or Carriage.Low));
                carriage=want;
                Follow(ref raise,ref raiseSpeed,carriage is Carriage.Shoulder or Carriage.Change ? 1 : 0,.08f,dt);
                var face=Turn.Yaw(yaw);
                var side=Turn.Rot(face,Vector3.right);
                Trunk(cue,dt,side);
                if (BagRest>0)
                {
                    // Unfold behind the bipod instead of lifting the stock past his face.
                    var up=Turn.Mul(Turn.Yaw(.13f*extension),Turn.About(side,.26f*extension));
                    LeanTrunk(up,up);
                }
                // Use the grip solver for wound guarding so the next reach starts at the actual palm.
                ref readonly var hit=ref Owner.Hit;
                bool guarding=hit.Guard>0 && freeHand && !hands && !changing && carriage==Carriage.Low &&
                    !Owner.WindowBlend && !cue.Aiming && !throws && !shies && !Receiving && level!=Level.Flat;
                if (guarding)
                {
                    float w=hit.Guard*(1-raise)*(1-hit.Contact);
                    var roll=Turn.About(Turn.Ahead(yaw),w*hit.GuardSide*(.14f+.06f*hit.Twitch));
                    Lean(Spine,Turn.Mul(roll,Turn.About(side,-w*(.22f+.06f*hit.Breath))));
                }
                Assist(cue);
                if (Owner.WindowBlend) AtPort();
                if (Owner.MortarGrip!=default) ServeTube();
                if (!Missile && !Owner.BareHands && (level==Level.Flat || propped>0)) Prop(cue,watch,level==Level.Flat && !covered && carriage is Carriage.Shoulder or Carriage.Flat);
                SpareBack();
                float heading=Heading(turn[Chest]);
                Face(heading,cue.Dust);
                if (Owner.BareHands)
                {
                    gunPlace=at[Chest];
                    gun=turn[Chest];
                    handL.On=handR.On=On.Take;
                    // Let the recorded hands brace a fall or climb. On foot drive each arm with the opposite leg.
                    if (!hands && !vaults && !falls && !Rolling && !easy && level==Level.Up)
                    {
                        if (cue.Take=="Scramble") handL.On=handR.On=On.Swing;
                        else { Hang(true); Hang(false); }
                        if (shies && dread>.15f) handL.On=On.Shield;
                        else if (guarding) handL.On=On.Wound;
                    }
                    if (Patient==null) MoveHands(cue);
                    return;
                }
                if (tubeLift>0) ShoulderLight(tube,cue);

                // Keep the gun in head space during a drop or roll.
                (gunPlace,gun)=Weapon(watch,heading,cue);
                if (Owner.SashHalf>0)
                {
                    // Lean for the finished aim, never for a sideways barrel half way through the draw.
                    if (Owner.WindowBlend && carriage==Carriage.Shoulder) sashLean=WindowPivot();
                    else if (!Owner.WindowBlend && Owner.Rise<=0) sashLean=default;
                }
                else sashLean=default;
                float lift=carriage==Carriage.Shoulder ? Mathf.Clamp01(gait-1)*(1-behind) : 0;
                // Lift the diagonal tube clear of the pack over the firing shoulder.
                var around=unsling && switched ? Turn.Rot(turn[Chest],Vector3.left+Vector3.up)*(Takes.UpperArm*stature) : default;
                bool leaving=atSill && !Owner.WindowBlend && carriage==Carriage.Low;
                if (leaving && Vector3.Dot(Turn.Ahead(cue.Facing),Vector3.Cross(Owner.TuckNormal,Vector3.up))<0)
                    around=Turn.Ahead(cue.Facing)*((Takes.KneeRadius+KitRadius(Owner.WeaponRole))*stature);
                weapon.Step(ref gunPlace,ref gun,at[Head],face,dt,switched ? span : leaving ? LowerTime : 0,lift,
                    carrying:!covered && carriage is (Carriage.Low or Carriage.Flat),around:around);
                unsling&=weapon.Reaching;
                // In his hands it hangs back a little behind every jolt; in his shoulder it hardly does.
                float hangs=tubeLift>0 || carriage==Carriage.Upright ? 0 : (1-.85f*raise)*Mathf.Clamp01((shownHips.y-.4f)/.2f);
                gunPlace+=heft*hangs;
                gun=Turn.Mul(Turn.About(side,1.6f*hangs*heft.y),gun);
                if (tubeLift==0) KickBack(ref gunPlace,ref gun);
                // Whatever he does with it, he keeps the muzzle out of the dirt.
                if (carriage<Carriage.Slung)
                {
                    var butt=OnGun(Stock);
                    var barrel=Turn.Rot(gun,Owner.Muzzle-Stock)*GunScale;
                    float deep=Floor(cue,butt+barrel)+.05f*stature-butt.y-barrel.y;
                    if (deep>0)
                    {
                        var ahead=barrel+Turn.Ahead(yaw)*(.15f*stature);
                        ahead.y=0;
                        float long1=barrel.magnitude;
                        float y=Mathf.Clamp(barrel.y+deep,-long1,long1);
                        var up=ahead.normalized*Mathf.Sqrt(long1*long1-y*y)+Vector3.up*y;
                        var by=Turn.Between(barrel/long1,up/long1);
                        gun=Turn.Mul(by,gun);
                        gunPlace=butt+Turn.Rot(by,gunPlace-butt);
                    }
                }
                // Swinging round he lets it come no further from him than his left arm is long.
                if (carriage is Carriage.Low or Carriage.Flat && tubeLift==0 && !throws && off<.1f)
                {
                    var arm=OnGun(hold.Left)-at[Takes.ArmL];
                    gunPlace+=Vector3.ClampMagnitude(arm,(Takes.UpperArm+Takes.Forearm)*stature)-arm;
                }
                RestWeapon(cue,dt);
                if (tubeLift>0)
                {
                    // Steady the rifle until each hand is needed on the tube.
                    handL.On=DiscardLight && !tube.Up ? On.Swing : DrawTime>SlingTime ? On.Tube : On.Weapon;
                    handR.On=DrawTime>ReadyAt-GripTime || tube.Held && tube.Fired ? On.Tube : On.Weapon;
                    if (cue.Shot) handL.Held=handR.Held=default;
                    MoveHands(cue);
                    if (cue.Shot)
                    {
                        Debug.Assert(tube.Held && tubeLift==1);
                        Debug.Assert((gunPlace-at[Chest]-Turn.Rot(turn[Chest],tube.Rifle.localPosition)*stature).sqrMagnitude<=.0001f);
                        Debug.Assert(OnSocket(Takes.HandR,TriggerPalm,tube.Grip) && OnSocket(Takes.HandL,SupportPalm,tube.Support));
                    }
                    return;
                }
                if ((raise>.001f || groundRest>0) && (carriage==Carriage.Shoulder || RifleSight && carriage is Carriage.Flat or Carriage.Low))
                {
                    // Cheek to the stock.
                    float w=Mathf.Max(OnSight*(1-scan),.8f*groundRest);
                    var cheek=RifleSight ? SightHead : hold.Head;
                    // Look just over the sight at the end of the existing look. The stock stays put.
                    if (overSight>0) cheek=Turn.Blend(cheek,Quaternion.identity,overSight);
                    turn[Head]=Turn.Blend(turn[Head],Turn.Mul(gun,cheek),w);
                    var neck=RifleSight ? Turn.Mul(gun,SightNeck) : Turn.Blend(turn[Chest],turn[Head],.5f);
                    turn[Neck]=Turn.Blend(turn[Neck],neck,w);
                    at[Head]=ChildAt(Neck,Head);
                    if (cue.Prone && cue.Aiming && carriage==Carriage.Shoulder && RifleSight && !weapon.Reaching)
                    {
                        // After planting the elbows and bipod, seat the stock along the bore, retaining recoil.
                        var eye=NeckLimit(out var collar,out var gaze) ?
                            at[Neck]+Turn.Rot(turn[Chest],Turn.Rot(collar,Takes.Offsets[Head])+Turn.Rot(gaze,Eye))*stature : AimingEye;
                        var axis=Turn.Rot(gun,Vector3.forward);
                        float relief=Vector3.Dot(eye-OnGun(Owner.EyeCup),axis);
                        gunPlace+=axis*((relief-EyeRelief+kick*stature)*w);
                    }
                }
                // To throw from his stomach he comes up on his left arm and rolls the right shoulder free.
                float heave=throws ? cast*Mathf.Clamp01((.5f-shownHips.y)/.2f) : 0;
                if (heave>.003f)
                {
                    var free=Turn.Mul(Turn.About(Turn.Ahead(yaw),.4f*heave),Turn.About(side,.32f*heave));
                    LeanTrunk(free,free);
                }
                bool vest=!Rolling && !OnElbows && (carriage is (Carriage.Low or Carriage.Flat) ||
                    !unsling && !vaults && carriage is (Carriage.Change or Carriage.Shoulder));
                bool mask=SightedRifle && carriage<Carriage.Slung;
                bool rifle=vest && mask && carriage is (Carriage.Low or Carriage.Shoulder) &&
                    (Owner.SashHalf>0 || level==Level.Knee);
                bool exit=!Owner.WindowBlend && Owner.SashHalf>0 && carriage==Carriage.Low;
                if (!rifle) gripShift=default;
                if (exit) ClearWall();
                if (vaults) ClearCrest(cue);
                if (vest || mask) FitHold(cue,vest,mask,rifle);
                // The last tucked grip, in the same coordinates as Held.Step, starts the walk.
                atSill=Owner.WindowBlend && Owner.TuckWeight>0 && carriage==Carriage.Low;
                if (atSill)
                {
                    var back=Turn.Inv(face);
                    weapon.Place(Turn.Rot(back,gunPlace-at[Head]),Turn.Mul(back,gun));
                }
                if (!hands && !changing && Owner.Pair is { Switching:true } pair)
                {
                    SwitchWeapons(cue,pair);
                    handL.On=On.Weapon;
                    handR.On=Launcher && pair.Seconds<ReadyAt-GripTime ? On.Swing : On.Weapon;
                    MoveHands(cue);
                    return;
                }
                if (Controls is { } grip)
                {
                    Rail(grip.centre,Vector3.left*grip.halfSpan);
                    return;
                }

                // Both hands stay on the weapon. Only flat out do some let go with the left and drive with that arm.
                bool swings=carriage==Carriage.Low && Own(21)>=.88f && gait>(handL.On==On.Swing ? 4.2f : 4.7f);
                Follow(ref fist,ref fistSpeed,swings || pointing && Owner.Halt ? 1 : 0,.07f,dt);
                if (vaults)
                {
                    // Reach back as the palms leave the edge, before the feet land.
                    handL.On=hands && WallSpotL!=default ? On.Take : On.Weapon;
                    handR.On=hands && WallSpotR!=default ? On.Take : On.Weapon;
                }
                else if (shies && dread>.15f && !hands) (handL.On,handR.On)=(On.Shield,On.Weapon);
                else if (changing)
                {
                    if (Owner.PassingTube && Launcher) (handL.On,handR.On)=(On.Load,On.Weapon);
                    else Reload(cue);
                }
                else if (guarding) (handL.On,handR.On)=(On.Wound,On.Weapon);
                else if (Owner.SmokeWeight>0 && !hands && !throws) (handL.On,handR.On)=(On.Smoke,On.Weapon);
                else if (Receiving && !hands) (handL.On,handR.On)=(On.Radio,On.Weapon);
                else if (hands) handL.On=handR.On=On.Take;
                else if (carriage==Carriage.Upright) (handL.On,handR.On)=(On.Weapon,On.Take);
                else
                {
                    handL.On=pointing ? On.Point : swings ? On.Swing : busyL ? On.Take : On.Weapon;
                    handR.On=thrown<Release+FollowThrough || busyR ? On.Take : On.Weapon;
                }
                if (Missile && Owner.EmptyTube && handL.On==On.Weapon) handL.On=On.Swing;
                if (Missile && carriage==Carriage.Slung && !slung && !easy)
                {
                    handL.On=On.Swing;
                    // Release as the back of the glove reaches the shoulder.
                    handR.On=unsling && lastR==On.Weapon &&
                        Vector3.Dot(OnGun(hold.Right)-at[Takes.ArmR],Turn.Rot(turn[Chest],Vector3.back))>GloveHeel*stature ?
                        On.Weapon : On.Swing;
                }
                if (carriage==Carriage.Screen)
                {
                    if (handL.On==On.Weapon) handL.On=On.Screen;
                    if (handR.On==On.Weapon) handR.On=On.Screen;
                }
                if (cue.Dust>0 && cue.DustAge<3*GripTime && cue.Take=="Stand" && level==Level.Up &&
                    speed<.25f && carriage==Carriage.Low && handL.On==On.Weapon && handR.On==On.Weapon)
                    handL.On=On.Shield;
                // The patient supplies the last two grip targets after both bodies settle.
                if (Patient==null)
                {
                    Passing=Owner.PassingTube;
                    if (!Passing) MoveHands(cue);
                }
            }

            bool Receiving => Owner.Called && Owner.Leads && Owner.Retake<=0 && !down && !throws;
            public bool OnRadio => handL.On==On.Radio;
            public bool Signalling => pointing;
            float pointAge=9,pointWay,point,pointSpeed;
            bool pointing,freeHand;
            float releaseGrip;
            void Point(float way) => (pointAge,pointWay)=(0,way);

            void Direct(in Cue cue,float dt,float speed)
            {
                pointAge+=dt;
                // Allow a full tick after the hand regrips before the next signal.
                if (cue.Fresh) releaseGrip=0;
                if (cue.Aiming || cue.Shot) releaseGrip=.4f+Skirmish.Step;
                else releaseGrip=Mathf.Max(0,releaseGrip-dt);
                freeHand=releaseGrip==0;
                bool free=freeHand && cue.Evade.Total<=0 && cue.Leads && !Owner.Solo && !cue.Called && !cue.Fallen && !cue.Hauled && LevelOf(pose.Held)!=Level.Flat &&
                    Owner.Hit.Guard<=0 && cue.Reload>=cue.ReloadSpan && thrown>1 && cue.Take is not ("Drag" or "Help" or "Carry" or "Vault") && !Boards(cue) && !Leaps(cue);
                free &= !Owner.Pinned && Owner.Speed<=.22f && speed<=.25f;
                if (!free || Owner.Halt || Owner.PointAt!=default) pointAge=1.7f;
                else if (!pointing && cue.Take=="Signal") Point((Own(600+looks)-.5f)*.8f);

                bool direct=free && Owner.PointAt!=default && LevelOf(pose.Held)==Level.Knee;
                if (direct) pointWay=Turn.Wrap(Turn.Bearing(Owner.PointAt)-yaw);
                pointing=pointAge<1.7f || free && Owner.Halt || direct;
                Follow(ref point,ref pointSpeed,pointing && !Owner.Halt ? 1 : 0,pointing ? .08f : .06f,dt);
            }

            // Overlay hand tasks on the current stride and match grenade release to the simulation.
            const float Release=8*Skirmish.Step,FollowThrough=.3f;
            float thrown=9,cast,castSpeed,taskTime;
            int task=-1;
            bool throws => task>=0 && takes.Acts[task].Name=="throw";
            Takes.Pose over;
            Quaternion eyes=Turn.None,releasePlane=Turn.None;

            // The throw is recorded without a pack. If it crosses the body at release, tip its
            // swing plane over the throwing shoulder, keeping the recorded wrist speed up to release.
            Quaternion ReleasePlane(Takes.Act it)
            {
                Vector3 Arm(int frame)
                {
                    takes.Sample(it.Clip,frame/(float)Takes.Fps,over);
                    var upper=Turn.Mul(over.Local[Takes.ClavicleR],over.Local[Takes.ArmR]);
                    return Turn.Rot(upper,Takes.Offsets[Takes.ForearmR]+Turn.Rot(over.Local[Takes.ForearmR],Takes.Offsets[Takes.HandR]));
                }
                var radius=Arm(it.Mark);
                if (radius.x<=Takes.Offsets[Takes.ArmR].y) return Turn.None;
                var velocity=Arm(it.Mark+1)-Arm(it.Mark-1);
                var normal=Vector3.Cross(velocity,radius).normalized;
                return normal==default ? Turn.None : Turn.Inv(Turn.Limb(normal,radius.normalized));
            }

            void Handle(string name)
            {
                float best=float.MaxValue;
                foreach (int i in takes.Named(name))
                    if (Own(i+410+looks)<best) (best,task)=(Own(i+410+looks),i);
                looks++;
                if (task>=0) taskTime=takes.Acts[task].From/(float)Takes.Fps;
            }

            void Cast(in Cue cue,float dt)
            {
                // His throwing arm can first come into view after the grenade has left it.
                thrown=cue.Throw>=0 ? cue.Throw : float.PositiveInfinity;
                // Both hands grip at the door, even if an idle gesture was fading when he boarded.
                if (evading || ropes) { task=-1; cast=castSpeed=0; return; }
                if (thrown<Release+FollowThrough && !throws)
                {
                    Handle("throw");
                    over ??= new Takes.Pose();
                    if (throws) releasePlane=ReleasePlane(takes.Acts[task]);
                }
                if (task<0) return;
                ref readonly var it=ref takes.Acts[task];
                bool goes=!down && (throws ? thrown<Release+FollowThrough : easy && cue.Dust==0 && !hears && taskTime*Takes.Fps<it.To);
                if (throws && cue.Fresh) cast=castSpeed=0;
                Follow(ref cast,ref castSpeed,goes ? 1 : 0,!throws ? .2f : goes ? .05f : .13f,throws && cue.Fresh && goes ? thrown : dt);
                if (cast<=.003f && !goes) { task=-1; cast=castSpeed=0; return; }
                if (!throws) taskTime+=dt;
                else if (cue.Throw>=0) taskTime=it.Mark/(float)Takes.Fps+(thrown-Release)*(thrown<Release ? 1.3f : 1);
                over ??= new Takes.Pose();
                takes.Sample(it.Clip,taskTime,over);
                if (throws && releasePlane!=Turn.None && thrown<Release+FollowThrough)
                {
                    var clavicle=over.Local[Takes.ClavicleR];
                    var arm=Turn.Mul(clavicle,over.Local[Takes.ArmR]);
                    float finish=Mathf.SmoothStep(0,1,(thrown-Release)/FollowThrough);
                    var lift=Turn.Blend(releasePlane,Turn.None,finish);
                    over.Local[Takes.ArmR]=Turn.Mul(Turn.Inv(clavicle),Turn.Mul(lift,arm));
                }
                eyes=over.Local[Hips];
                for (int i=Spine;i<=Head;i++) eyes=Turn.Mul(eyes,over.Local[i]);
            }

            // A throw takes his right arm and, upright, his whole trunk; anything else his left arm and his eyes.
            Quaternion Laid(int bone)
            {
                bool trunk=bone is Takes.Spine or Takes.Chest or Takes.Neck;
                float share=throws ? bone is >=Takes.ClavicleR and <=Takes.HandR ? 1 : trunk ? Mathf.Clamp01((shownHips.y-.3f)/.15f) : 0 :
                    bone is >=Takes.ClavicleL and <=Takes.HandL or Takes.Neck or Takes.Head ? 1 : trunk ? .35f : 0;
                if (share<=0) return shown[bone];
                var to=over.Local[bone];
                if (throws && bone==Takes.Spine) to=Turn.Mul(Turn.Blend(Turn.None,Turn.Mul(Turn.Inv(shown[Hips]),over.Local[Hips]),.75f),to);
                return Turn.Blend(shown[bone],to,cast*share);
            }

            // Work that needs both hands and puts the weapon on its sling.
            (bool slung,bool free) Task(in Cue cue) => cue.Take switch
            {
                "Crouch" when Owner.MortarGrip!=default=>(true,true),
                "Drag" or "Carry" or "Help" or "Dig" or "Build" or "Work"=>(true,true),
                "Vault" when cue.Climb<marks.off=>(WallSpotL!=default && WallSpotR!=default,true),
                _ when stows || ropes || Lowering || Boards(cue)=>(true,true),
                _=>(false,cue.Take=="Crawl" && carriage==Carriage.Cradle)
            };

            // ------------------------------------------------------------ hands

            On lastL,lastR;
            float woundL,woundR,fist,fistSpeed;
            const float GloveHeel=.033f,GloveLength=.164f;

            // Lift a low muzzle about the occupied grip before it reaches the crest.
            void ClearCrest(in Cue cue)
            {
                var ahead=Turn.Ahead(cue.Facing);
                float half=cue.ClimbWidth*.5f,margin=KitRadius(Owner.WeaponRole)*GunScale;
                var top=cue.Grip;
                if (cue.Climb<marks.on)
                {
                    var tip=OnGun(Owner.Muzzle)-top;
                    float tuck=Mathf.Min(Vector3.Dot(tip,ahead)+half+margin,margin-tip.y);
                    if (tuck>0 && carriage==Carriage.High)
                    {
                        var grip=WallSpotR!=default ? hold.Left : hold.Right;
                        var pivot=OnGun(grip);
                        var barrel=OnGun(Owner.Muzzle)-pivot;
                        float rise=top.y+margin-pivot.y;
                        var flat=barrel-Vector3.up*barrel.y;
                        var clear=flat.normalized*Mathf.Sqrt(Mathf.Max(0,barrel.sqrMagnitude-rise*rise))+Vector3.up*rise;
                        gun=Turn.Mul(Turn.Between(barrel.normalized,clear.normalized),gun);
                        gunPlace=pivot-Turn.Rot(gun,grip)*GunScale;
                    }
                    else if (tuck>0) gunPlace+=(Vector3.up-ahead)*tuck;
                }
                float Lift(Vector3 part)
                {
                    var d=OnGun(part)-top;
                    float outside=Mathf.Max(0,Mathf.Abs(Vector3.Dot(d,ahead))-half-margin);
                    return margin-d.y-outside;
                }
                float lift=Mathf.Max(Lift(Stock),Lift(GripBottom));
                if (cue.Climb>=marks.off || cue.Climb<marks.on && carriage==Carriage.High)
                    lift=Mathf.Max(lift,Lift(Owner.Muzzle));
                gunPlace.y+=Mathf.Max(0,lift);
            }

            float SleeveLimit => Mathf.Min(.17f,ChestDepth(Owner.Person.Load))+Sleeve;

            const float RibOffset=.012f;
            static Vector3 FromRibs(Vector3 p)
            {
                p.z+=RibOffset;
                p.y-=Mathf.Clamp(p.y,-Takes.Offsets[Chest].y,Takes.Offsets[Takes.ClavicleL].y);
                return p;
            }

            float SleeveRoom(Vector3 wrist,int side=0)
            {
                var p=FromRibs(Turn.Rot(Turn.Inv(turn[Chest]),wrist-at[Chest])/stature);
                // A wrist carried across the body needs room for the forearm as well.
                if (p.x*side<0) p.x=0;
                float r=Mathf.Max(SleeveLimit,ChestDepth(Owner.Person.Load)+GloveHeel);
                float d=r*r-p.x*p.x-p.y*p.y;
                return (d<=0 ? -r : p.z+Mathf.Sqrt(d))*stature;
            }

            void MoveHands(in Cue cue)
            {
                // The one on the end of a tool comes last, for the other takes the tool along.
                bool rightFirst=tied && !Lefty;
                if (!rightFirst) Move(ref handL,Takes.ClavicleL,cue,new Vector3(.42f,-.85f,.12f));
                Move(ref handR,Takes.ClavicleR,cue,new Vector3(-.6f,-.7f,.35f));
                if (rightFirst) Move(ref handL,Takes.ClavicleL,cue,new Vector3(.42f,-.85f,.12f));
                regrips=false;
            }

            // The fist goes back and forth with the other leg, the elbow bent as he pleases.
            (Vector3 at,Quaternion turn) Pendulum(bool isLeft,float middle,float far,float bend,float reach,float inward)
            {
                Vector3 ahead=Turn.Ahead(yaw),aside=Turn.Rot(Turn.Yaw(yaw),Vector3.right);
                float side=isLeft ? 1 : -1,fore=side*Mathf.Clamp(Vector3.Dot(at[Takes.FootR]-at[Takes.FootL],ahead)/(.8f*stature),-1,1),a=middle+far*fore;
                return (at[isLeft ? Takes.ArmL : Takes.ArmR]+(ahead*Mathf.Sin(a)+Vector3.down*Mathf.Cos(a)-aside*(side*(inward+.12f*Mathf.Max(0,fore))))*(reach*stature),
                    Turn.Limb(aside,ahead*Mathf.Sin(a+bend)+Vector3.down*Mathf.Cos(a+bend)));
            }

            // An arm that has nothing to do.
            void Hang(bool isLeft)
            {
                int palm=isLeft ? Takes.HandL : Takes.HandR;
                (at[palm],turn[palm])=Pendulum(isLeft,.08f,.45f*Mathf.Clamp01(.5f*gait),.3f,.55f,-.1f);
            }

            void Move(ref Hand hand,int clavicle,in Cue cue,Vector3 pole)
            {
                float dt=cue.Dt;
                int palm=clavicle+3;
                bool isLeft=clavicle==Takes.ClavicleL;
                ref var last=ref isLeft ? ref lastL : ref lastR;
                Vector3 to;
                Quaternion way;
                float s=stature;
                switch (hand.On)
                {
                    case On.Tube:
                        var tube=Owner.Tube;
                        way=Turn.Mul(tubeTurn,isLeft ? hold.LeftTurn : Turn.Mul(tube.Grip.localRotation,hold.RightTurn));
                        var socket=isLeft ? tube.Support : tube.Grip;
                        var gripAt=socket.localPosition;
                        if (isLeft && !DiscardLight)
                        {
                            // Raise the sight with the free hand, then take the weight again.
                            float prepare=Stroke(DrawTime,ReadyAt,ReadyAt+GripTime,ReadyAt+GripTime,ShoulderAt);
                            float unhook=Mathf.SmoothStep(0,1,(DrawTime-TakeAt)/SlingTime);
                            gripAt=Vector3.Lerp(new Vector3(gripAt.x,gripAt.y,-Takes.Forearm),gripAt,unhook);
                            gripAt=Vector3.Lerp(gripAt,tube.EyeCup.localPosition,prepare);
                        }
                        to=tubePlace+(Turn.Rot(tubeTurn,gripAt)-Turn.Rot(way,isLeft ? SupportPalm : TriggerPalm))*s;
                        if (!isLeft && !DiscardLight && DrawTime<ReadyAt)
                        {
                            var wait=at[Takes.ArmR]+drawForward*(Takes.Forearm*s);
                            to=Vector3.Lerp(wait,to,Mathf.SmoothStep(0,1,2*(DrawTime-TakeAt)/SlingTime-1));
                        }
                        break;
                    case On.Screen:
                    case On.Weapon:
                        var grip=hand.On==On.Screen ? hold.Controller : hold;
                        to=OnGun(isLeft ? grip.Left : grip.Right);
                        way=Turn.Mul(gun,isLeft ? grip.LeftTurn : grip.RightTurn);
                        if (isLeft && Launcher && Owner.Pair is { Seconds:<ReadyAt } pair)
                        {
                            float lift=Mathf.SmoothStep(0,1,(pair.Seconds-TakeAt)/SlingTime);
                            to+=Turn.Rot(gun,Vector3.back)*(Takes.Forearm*(1-lift)*s);
                        }
                        if (isLeft && groundRest>0)
                        {
                            // Reach around the box to cradle the stock once the legs take the load.
                            var stock=OnGun(new Vector3(.018f+.48f*groundRest*(1-groundRest),-.014f,.14f));
                            var cradle=Vector3.Lerp(to,stock-Turn.Rot(way,Vector3.up)*(PalmOffset*s),groundRest);
                            // Slide forward along the fore-end as far as the jacket requires.
                            var shaft=to-cradle;
                            float length=Vector3.Dot(shaft,Turn.Rot(turn[Chest],Vector3.back));
                            to=length>0 ? Vector3.Lerp(cradle,to,SleeveRoom(cradle)/length) : cradle;
                        }
                        break;
                    case On.Load:
                        (to,way)=(loadAt,loadTurn);
                        break;
                    case On.Wound:
                        to=Injury(Owner,palm);
                        way=Turn.Mul(Turn.Between(Turn.Rot(turn[palm],Vector3.up),(to-at[palm-1]).normalized),turn[palm]);
                        to-=Turn.Rot(way,Vector3.up)*(PalmOffset*s);
                        break;
                    case On.Smoke:
                        way=Turn.Mul(turn[Head],Turn.About(Vector3.forward,-1.35f));
                        var lips=at[Head]+Turn.Rot(turn[Head],new Vector3(.038f,.012f,-.123f))*s;
                        var rest=at[Chest]+Turn.Rot(turn[Chest],new Vector3(.28f,-.21f,-.25f))*s;
                        to=Vector3.Lerp(rest,lips,Owner.SmokePull)-Turn.Rot(way,Vector3.up)*(PalmOffset*s);
                        break;
                    case On.Radio:
                        way=Turn.Mul(turn[Head],Turn.About(Vector3.forward,.32f));
                        to=at[Head]+(Turn.Rot(turn[Head],new Vector3(.112f,.117f,-.015f))-Turn.Rot(way,Vector3.up)*PalmOffset)*s;
                        break;
                    case On.Point:
                    {
                        if (Owner.Halt)
                        {
                            way=Turn.Yaw(yaw-.5f);
                            to=at[clavicle+1]+Turn.Rot(Turn.Yaw(yaw),new Vector3(.12f,.32f,-.18f))*s;
                            break;
                        }
                        var along=Turn.Rot(Turn.Yaw(yaw+pointWay),new Vector3(0,.16f+.05f*Mathf.Sin(pointAge*9),-1).normalized);
                        to=at[clavicle+1]+along*(.555f*s);
                        way=Turn.Mul(Turn.About(along,-1.9f),Turn.Limb(Turn.Rot(Turn.Yaw(yaw+pointWay),Vector3.right),along));
                        break;
                    }
                    case On.Shield:
                        // Palm on top of the helmet, forearm across the side of his face.
                        to=at[Head]+Turn.Rot(turn[Head],new Vector3(.12f,.19f,-.05f))*s;
                        way=Turn.Mul(turn[Head],Turn.Basis(new Vector3(.28f,.96f,0),new Vector3(-.9f,.262f,.35f).normalized,new Vector3(.336f,-.098f,.937f)));
                        break;
                    case On.Swing:
                        // From beside his hip to in front of his chest.
                        (to,way)=Pendulum(isLeft,.25f,.65f,.82f,.43f,.03f);
                        if (tubeLift>0) to=at[clavicle+1]+Turn.Rot(turn[Chest],Vector3.back*(Takes.Forearm+GloveLength))*s;
                        break;
                    default:
                        int lead=isLeft ? Takes.HandR : Takes.HandL;
                        (to,way)=tied && isLeft!=Lefty ? (at[lead]+Turn.Rot(turn[lead],tie)*s,Turn.Mul(turn[lead],tieTurn)) : (at[palm],turn[palm]);
                        // Whichever way his back sways, his fists stay round the rope.
                        if (cue.Take=="Rope") to+=(cue.Grip-to-Turn.Rot(way,Vector3.up)*(PalmOffset*s)).Ground().World(0);
                        if (isLeft ? WallL : WallR)
                            to=(isLeft ? WallSpotL : WallSpotR)-Turn.Rot(way,Vector3.up)*(PalmOffset*s);
                        else if (!isLeft && Owner.MortarWeight>0)
                            to=Vector3.Lerp(to,Owner.MortarGrip-Turn.Rot(way,Vector3.up)*(PalmOffset*s),Owner.MortarWeight);
                        break;
                }
                // Reach in vest space so the shoulder follows a turn or duck.
                float change=0;
                if (last!=hand.On || regrips && hand.On==On.Take)
                {
                    change=vaults && hand.On==On.Take ? .14f :
                        hand.On==On.Shield && cue.Dust>0 ? 2*GripTime :
                        last==On.Load || hand.On==On.Load ? LoadGripTime :
                        unsling && hand.On==On.Weapon ? ShoulderTime :
                        hand.On==On.Weapon && (last is On.Point or On.Radio || last==On.Take && throws) ? .3f :
                        hand.On switch { On.Wound=>.32f, On.Radio=>.24f, On.Point=>.36f, On.Shield=>.2f, On.Take when thrown<1=>.16f, _=>easy ? .75f : GripTime };
                    last=hand.On;
                }
                var goal=to;
                var gripTurn=way;
                var around=unsling && change>0 ? Turn.Rot(turn[Chest],
                    new Vector3((isLeft ? 1 : -1)*ChestDepth(Owner.Person.Load),0,-Sleeve))*s : default;
                // A palm left on the wall has no follow-through as it comes free.
                if (vaults && change>0 && hand.On==On.Weapon) hand.Held.Release();
                hand.Held.Step(ref to,ref way,at[Chest],turn[Chest],dt,change,carrying:unsling || hand.On==On.Weapon,around:around);
                // Pass in front of the vest and meet the moving grip without a step at either end.
                if (hand.Held.Reaching && hand.On==On.Weapon)
                {
                    var forward=Turn.Rot(turn[Chest],Vector3.back);
                    float depth=Vector3.Dot(to-at[Chest],forward);
                    // Leave room for the chord from elbow to wrist, not just the wrist.
                    float room=(Mathf.Sqrt(SleeveLimit*SleeveLimit+.25f*Takes.Forearm*Takes.Forearm)+RibOffset)*s;
                    float t=hand.Held.Phase;
                    if (Turning) t=Mathf.SmoothStep(0,1,t);
                    to+=forward*(4*t*(1-t)*Mathf.Max(0,room-depth));
                }

                if (isLeft && hand.On==On.Tube && DrawTime<TakeAt)
                {
                    float reach=(DrawTime-SlingTime)/GripTime;
                    to+=Turn.Rot(turn[Chest],Vector3.right)*(4*reach*(1-reach)*Takes.Forearm*s);
                }
                if (vaults && hand.On==On.Take)
                {
                    // Clear the near corner with the fingertips before lowering the heel onto it.
                    float edge=Vector3.Dot(to-cue.Grip,Turn.Ahead(cue.Facing))+.5f*cue.ClimbWidth;
                    to.y=Mathf.Max(to.y,cue.Grip.y+GloveHeel*s+Mathf.Min(0,edge+GloveLength*s));
                }
                // A blend between grips can take the glove or the wrench jaw through the plate.
                if (cue.Job!=0 && cue.Grip!=default && hand.On==On.Take && labours && !(cue.Collect && strokes==2))
                {
                    var forward=(cue.Grip.Ground()-cue.Point).normalized.World(0);
                    var gloveAt=to+Turn.Rot(way,Vector3.up)*(PalmOffset*s);
                    float through=Vector3.Dot(gloveAt-cue.Grip,forward);
                    if (craft=="wrench-low" && palm==ToolHand(pose.Held))
                    {
                        var jaw=pose.ToolAt+Turn.Rot(Turn.Exp(pose.ToolTurn),End(Kit.Wrench));
                        through=Mathf.Max(through,Vector3.Dot(to+Turn.Rot(way,jaw)*s-cue.Grip,forward));
                    }
                    to-=forward*Mathf.Max(0,through);
                }
                float own=Patient!=null ? .65f : hand.On==On.Take || pivots || Rolling ? 1 : .5f;
                if (hand.On==On.Load && Launcher)
                {
                    // Guide the sleeve around the pack to the rear breech or spare tube.
                    var reach=Turn.Rot(Turn.Inv(turn[Chest]),to-at[clavicle+1]);
                    float back=Mathf.SmoothStep(0,1,(reach.z+Sleeve*s)/(ChestDepth(Owner.Person.Load)*s));
                    own*=1-back;
                    var drop=Mathf.Clamp01(reach.x/(Takes.UpperArm*s));
                    pole=Vector3.Lerp(pole,new Vector3(1,-drop,-1),back);
                }
                // Working on his stomach he keeps both elbows on the ground.
                bool lying=Mends && OnBelly && hand.On==On.Take;
                if (lying) own=Mathf.Lerp(own,1,aid);
                Reach(clavicle,to,way,own,pole,dt,lying || hand.On==On.Weapon && (!covered || Rolling) ? cue.Ground : null,
                    fit:!Rolling,free:hand.On!=On.Weapon && (hand.Held.Reaching || hand.On==On.Take && !tied && !WallL && !WallR && !OnRope));
                Touch? contact=hand.On is On.Weapon or On.Tube ? Touch.Weapon : hand.On==On.Load ? loadContact : null;
                if (contact==hand.Contact) return;
                var glove=Palm(palm);
                if (hand.Contact is Touch old) Beats.Add(new Beat(old,isLeft,glove,0));
                hand.Contact=null;
                // The reach can stop short even after the hand has finished changing grips.
                if (contact is Touch next && (glove-goal-Turn.Rot(gripTurn,Vector3.up)*(PalmOffset*s)).sqrMagnitude<=2.5e-4f*s*s)
                {
                    hand.Contact=next;
                    Beats.Add(new Beat(next,isLeft,glove,1));
                }
            }

            Vector3 foldL,foldR,freeL,freeR,rateL,rateR;
            float swingL,swingR;

            // How far a hand is turned about its forearm from where the elbow's hinge would leave it.
            static float Wind(Vector3 hinge,Vector3 fore,in Quaternion hand)
            {
                var x=Turn.Rot(hand,Vector3.right);
                x-=fore*Vector3.Dot(x,fore);
                return Mathf.Atan2(Vector3.Dot(Vector3.Cross(hinge,x),fore),Vector3.Dot(hinge,x));
            }

            // Winter (2009), Falzarano et al. (2021). See "How a gunner's arms hang" in FORMULAS.md.
            const float ElbowWeight=80*Shell.Gravity*(.028f*.436f+.022f*(1-.682f)), Twist=1.4f, Firm=2000, Stop=100;
            const float Probe=.05f, Sleeve=.062f;
            internal const float ForearmTurn=80, ArmBack=60;
            static readonly float extensionLimit=Mathf.Sin(ArmBack*Mathf.Deg2Rad);

            static float ElbowWork(float height,float twist,float inside,float outside,float beyond) =>
                ElbowWeight*height+.5f*Twist*twist*twist+.5f*Firm*(inside*inside+outside*outside)+.5f*Stop*beyond*beyond;

            static float ElbowStep(float before,float here,float after,float stride)
            {
                float curve=before-2*here+after;
                return curve>1e-5f ? Mathf.Clamp(.5f*Probe*(before-after)/curve,-stride,stride) : stride*Mathf.Sign(before-after);
            }

            // Distances in the chest frame. The sleeves clear a rounded jacket from belt to armpit.
            internal static float Ribs(Vector3 a,Vector3 b)
            {
                var d=b-a;
                float t=Mathf.Clamp01(-(a.x*d.x+(a.z+RibOffset)*d.z)/Mathf.Max(1e-8f,d.x*d.x+d.z*d.z));
                return FromRibs(a+d*t).sqrMagnitude;
            }

            internal static float BareClearance => ChestDepth(FieldLoad.NoVest)+GloveHeel;

            internal static float PackDistance(FallDynamics pack,Vector3 elbow,Vector3 wrist)
            {
                float radius=pack.Rim.x;
                var offset=new Vector3(pack.Offset,pack.Rim.y-Takes.Offsets[Takes.ClavicleL].y,pack.Depth-radius+RibOffset);
                return Mathf.Sqrt(Ribs(elbow-offset,wrist-offset));
            }

            // Try the recorded bend first. Only a blocked arm needs a search on the elbow circle.
            Vector3 FreeElbow(int arm,Vector3 target,Quaternion hand,Vector3 n,Vector3 side)
            {
                var mid=Joint(at[arm],target,Takes.UpperArm*stature,Takes.Forearm*stature,side,out var end);
                var inv=Turn.Inv(turn[Chest]);
                Vector3 Local(Vector3 point) => Turn.Rot(inv,point-at[Chest])/stature;
                var shoulder=Local(at[arm]);
                var wrist=Local(end);
                var proposed=Local(mid);
                float limit=SleeveLimit;
                // The upper end is sewn into the jacket. Start at the first free sleeve ring.
                float Upper(Vector3 e) => Ribs(Vector3.LerpUnclamped(shoulder,e,2*Sleeve/Takes.UpperArm),e);
                // The back of the jacket meets the pack. Use the same rim as a fall.
                var pack=Owner.Fall;
                bool rear=Owner.Person.Load!=FieldLoad.NoPack && pack!=null &&
                    Mathf.Max(proposed.z,wrist.z)>ChestDepth(FieldLoad.NoVest)-Sleeve;
                if (rear) pack.EnsurePack(Owner);
                float Space(Vector3 e)
                {
                    float d=Mathf.Min(Ribs(e,wrist),Upper(e));
                    if (!rear) return d;
                    float gap=Mathf.Max(0,PackDistance(pack,e,wrist)+limit-pack.Rim.x-Sleeve);
                    return Mathf.Min(d,gap*gap);
                }
                float space=Space(proposed);
                if (space>=limit*limit && proposed.z-shoulder.z<=extensionLimit*Takes.UpperArm) return side;

                float radius=JointCircle(at[arm],mid,n,out var centre);
                if (radius<1e-5f) return side;
                side=(mid-centre)/radius;
                var toward=mid;
                for (int i=0;i<2;i++)
                {
                    float here=Cost(mid);
                    var delta=Vector3.Cross(n,side)*(Probe*radius);
                    float step=ElbowStep(Cost(mid-delta),here,Cost(mid+delta),.4f);
                    var trial=Turn.Rot(Turn.About(n,step),side);
                    var next=centre+trial*radius;
                    if (Cost(next)>=here || Space(Local(next))<Mathf.Min(space,limit*limit)) break;
                    side=trial;
                    mid=next;
                }
                return side;

                float Cost(Vector3 p)
                {
                    var e=Local(p);
                    float inside=Mathf.Max(0,limit-Mathf.Sqrt(rear ? Space(e) : Ribs(e,wrist)));
                    float upper=Mathf.Max(0,limit-Mathf.Sqrt(Upper(e)));
                    var above=p-at[arm];
                    var below=(end-p)/(Takes.Forearm*stature);
                    float twist=Wind(Vector3.Cross(above,below),below,hand);
                    float excess=Mathf.Max(0,(e.z-shoulder.z)/Takes.UpperArm-extensionLimit);
                    return ElbowWork(above.y,twist,inside,upper,excess)+.5f*Firm*(p-toward).sqrMagnitude;
                }
            }

            // Nearest point on the elbow circle within shoulder extension. Keep the loading
            // hand fixed and leave the swing spring free to recover as the tube comes forward.
            void LimitReach(Vector3 shoulder,Vector3 axis,float length,ref Vector3 mid,ref Vector3 bend)
            {
                var back=Turn.Rot(turn[Chest],Vector3.forward);
                float limit=length*extensionLimit;
                if (Vector3.Dot(mid-shoulder,back)<=limit) return;
                float radius=JointCircle(shoulder,mid,axis,out var centre);
                var across=Vector3.Cross(axis,back);
                float span=across.magnitude;
                if (span<=1e-5f || radius<=1e-5f) return;
                across/=span;
                float u=Mathf.Clamp((limit-Vector3.Dot(centre-shoulder,back))/(radius*span),-1,1);
                float v=Mathf.Sign(Vector3.Dot(across,bend))*Mathf.Sqrt(1-u*u);
                bend=Vector3.Cross(across,axis)*u+across*v;
                mid=centre+bend*radius;
            }

            // Preserve the recorded elbow direction as far as the wrist target allows.
            void Reach(int clavicle,Vector3 wrist,Quaternion hand,float own,Vector3 pole,float dt,LandingSurface rest=null,bool fit=false,bool free=false)
            {
                int arm=clavicle+1,elbow=clavicle+2,palm=clavicle+3;
                bool isLeft=clavicle==Takes.ClavicleL;
                float a=Takes.UpperArm*stature,b=Takes.Forearm*stature;
                ref var shift=ref isLeft ? ref freeL : ref freeR;
                ref var rate=ref isLeft ? ref rateL : ref rateR;
                if (free)
                {
                    // Ease only the displacement around the jacket. A fixed
                    // grip still uses the exact moving socket.
                    var path=FromRibs(Turn.Rot(Turn.Inv(turn[Chest]),wrist-at[Chest])/stature);
                    Vector3 room=path.sqrMagnitude<SleeveLimit*SleeveLimit ? path.normalized*SleeveLimit-path : default;
                    if (dt<=0) { shift=room; rate=default; }
                    else Follow(ref shift,ref rate,room,ArmHalf,dt);
                    wrist+=Turn.Rot(turn[Chest],shift)*stature;
                }
                else shift=rate=default;
                var shoulder=at[arm];
                // His elbows lift with the push off, even while the take still marks the trunk prone.
                bool planted=rest!=null && !Rolling && OnElbows && carriage is (Carriage.Flat or Carriage.Shoulder) &&
                    (act<0 || takes.Acts[act].Leaves==(int)Level.Flat);
                if (planted)
                {
                    // Shift the clavicle if the elbow cannot reach the floor with the wrist fixed.
                    float drop=Mathf.Clamp(wrist.y-rest.ContactHeight(at[elbow],Sleeve*stature),-b,b);
                    float radius=Mathf.Sqrt(Mathf.Max(0,b*b-drop*drop));
                    var edge=wrist+((at[arm]-wrist).Ground().normalized*radius).World(-drop);
                    if ((edge-at[arm]).sqrMagnitude>a*a)
                        shoulder=Joint(at[clavicle],edge,Takes.Offsets[arm].y*stature,a,at[arm]-at[clavicle],out _);
                }
                else
                {
                    var d=wrist-at[arm];
                    float far=d.magnitude-(a+b)*.93f;
                    float travel=ShoulderTravel*stature;
                    if (far>0) shoulder+=d.normalized*(travel*(1-Mathf.Exp(-far/travel)));
                    // An elbow folds to 150 degrees. For a hand still nearer the shoulder draws back.
                    float near=Folded*stature-d.magnitude;
                    if (near>0) shoulder-=d.normalized*Mathf.Min(near,travel);
                }
                // A shoulder can slide only along the arc of its collarbone. Check
                // the projected reach before asking the elbow to close on the grip.
                if (fit && !free && (planted || shoulder!=at[arm]))
                {
                    var collar=at[clavicle];
                    float length=Takes.Offsets[arm].y*stature;
                    float span=(wrist-collar-(shoulder-collar).normalized*length).sqrMagnitude;
                    if (span<Folded*Folded*stature*stature)
                        shoulder=Joint(collar,wrist,length,Folded*stature,shoulder-collar,out _);
                    else if (!planted && span>(a+b)*(a+b) && !(isLeft ? handL.Held.Reaching : handR.Held.Reaching))
                        shoulder=Joint(collar,wrist,length,a+b,shoulder-collar,out _);
                }
                if (shoulder!=at[arm])
                {
                    var from=(at[arm]-at[clavicle]).normalized;
                    var to=(shoulder-at[clavicle]).normalized;
                    turn[clavicle]=Turn.Mul(Turn.Between(from,to),turn[clavicle]);
                    at[arm]=ChildAt(clavicle,arm);
                }
                var held=wrist-at[arm];
                if (held.sqrMagnitude<Folded*Folded*stature*stature) wrist=at[arm]+held.normalized*(Folded*stature);
                var side=Vector3.Cross(Hinge(arm,at[palm],wrist,out var n),n)*-1;
                var guide=Turn.Rot(turn[Chest],pole.normalized);
                guide-=n*Vector3.Dot(guide,n);
                var want=side*own+guide*(1-own);
                if (tubeLift>0) want=Turn.Rot(turn[Chest],isLeft ? Vector3.right : Vector3.left);
                if (Missile && magazine.Underhand && handL.On==On.Weapon && carriage==Carriage.Shoulder)
                    want=Turn.Rot(Turn.About(n,(isLeft ? -38 : 40)*Mathf.Deg2Rad*OnSight),want);
                // Open the elbows before landing and load them in the order recorded.
                float landing=rest==null || pivots || Rolling ? 0 : planted ? 1 : Mends ? aid : Mathf.InverseLerp(.55f,.29f,(at[arm].y-root.y)/stature);
                if (landing>0)
                {
                    var outwards=Vector3.Cross(n,Vector3.up)*(isLeft ? 1 : -1);
                    want=Vector3.Lerp(want,outwards+Vector3.ProjectOnPlane(Vector3.down,n),landing);
                }
                want=want.sqrMagnitude<1e-4f ? side : want.normalized;
                if (fit && landing==0 && groundRest==0 && !pivots)
                    want=FreeElbow(arm,wrist,hand,n,want);
                ref var fold=ref isLeft ? ref foldL : ref foldR;
                ref float swing=ref isLeft ? ref swingL : ref swingR;
                var was=Turn.Rot(turn[Chest],fold);
                was-=n*Vector3.Dot(was,n);
                if (was.sqrMagnitude>.01f && dt>0)
                {
                    was=was.normalized;
                    float left=Mathf.Atan2(Vector3.Dot(Vector3.Cross(was,want),n),Vector3.Dot(was,want)),turned=0;
                    Follow(ref turned,ref swing,left,ArmHalf,dt);
                    // Even at full bend the elbow should not overtake the hand.
                    float arc=WristSpeed*dt/Takes.UpperArm;
                    if (fit) turned=Mathf.Clamp(turned,-arc,arc);
                    want=Turn.Rot(Turn.About(n,turned),was);
                }
                var mid=Joint(at[arm],wrist,a,b,want,out var end);
                if (rest!=null && (groundRest>0 || landing>0 || pivots || Rolling))
                {
                    // Plant outwards except during a roll, when the nearer elbow only needs clearance.
                    float low=rest.ContactHeight(mid,Sleeve*stature);
                    float plant=Rolling ? (mid.y<low ? 1 : 0) : Mathf.Max(Mathf.Max(groundRest,landing),Mathf.InverseLerp(low+.035f,low,mid.y));
                    // He sets his elbows down beside the wounded man as his hands go to him.
                    if (Mends) plant*=aid;
                    if (plant>0)
                    {
                        float radius=JointCircle(at[arm],mid,n,out var centre);
                        var outwards=Vector3.Cross(n,Vector3.up);
                        var down=Vector3.Cross(n,outwards);
                        // A straight arm cannot lower the elbow by twisting.
                        float depth=Mathf.Clamp((centre.y-low)/Mathf.Max(.035f,radius*down.magnitude),-1,1);
                        float sideOfArm=Rolling ? Mathf.Sign(Vector3.Dot(outwards,want)) : isLeft ? 1 : -1;
                        var poleAtRest=down.normalized*depth+outwards.normalized*(sideOfArm*Mathf.Sqrt(1-depth*depth));
                        if (outwards.sqrMagnitude>.0001f) want=Vector3.Lerp(want,poleAtRest,plant).normalized;
                        mid=centre+want*radius;
                    }
                }
                if (fit) LimitReach(at[arm],n,a,ref mid,ref want);
                fold=Turn.Rot(Turn.Inv(turn[Chest]),want);
                var fore=(end-mid)/b;
                var hinge=Vector3.Cross(want,n);
                turn[arm]=Turn.Limb(hinge,(mid-at[arm])/a);
                // Share twist with the forearm and unwrap it about the wrist's neutral angle.
                ref float wound=ref isLeft ? ref woundL : ref woundR;
                float middle=.5f*(isLeft ? hold.LeftRoll : hold.RightRoll);
                float roll=middle+Turn.Wrap(Wind(hinge,fore,hand)-middle);
                wound=dt<=0 || Mathf.Abs(roll-wound)<.6f ? roll : wound+Mathf.Clamp(roll-wound,-13*dt,13*dt);
                float share=Mathf.Clamp(wound*.5f,-ForearmTurn*Mathf.Deg2Rad,ForearmTurn*Mathf.Deg2Rad);
                turn[elbow]=Turn.Mul(Turn.About(fore,share),Turn.Limb(hinge,fore));
                turn[palm]=hand;
                at[elbow]=mid;
                at[palm]=end;
            }
        }
    }
}
