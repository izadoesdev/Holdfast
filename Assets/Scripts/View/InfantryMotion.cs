using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Fixed-point sequences keep neighbouring recruits apart even at
        // replacement keys above a million. No dependency on spawn order in
        // the view, frame count, a camera, or the simulation's random stream.
        static float SampleKey(int key,uint step,uint origin) =>
            (unchecked((uint)key*step+origin)>>8)*(1f/16777216);
        static float MotionPhase(int key) => SampleKey(key,0x6a09e667u,0x3e353f7du);

        internal readonly struct Individual
        {
            public readonly int Key, Face, Dress, Pack;
            public readonly float Height, Drive, Bias, Curiosity;

            // 12 bins, .618 cycles per person. Even the closest pair in
            // any six consecutive identities is >1/12 of a cycle apart.
            public static int Head(int key) => (int)(12*SampleKey(key,0x9e3779b9u,0x3ac9565fu));

            public Individual(int key)
            {
                Key=key;
                Face=Head(key);
                Dress=(int)(6*SampleKey(key,0x2e39dc85u,0x10d39199u));
                Pack=(int)(6*SampleKey(key,0xbb67ae85u,0x82d98319u));
                Height=.939f+.122f*SampleKey(key,0x5e63152fu,0x76a5de43u);
                // Keep mannerisms independent of appearance. Recruits with
                // the same face needn't favour the same foot or look around
                // at the same time.
                uint bits=unchecked((uint)key+0x9e3779b9u);
                bits=unchecked((bits^(bits>>16))*0x7feb352du);
                bits=unchecked((bits^(bits>>15))*0x846ca68bu);
                bits^=bits>>16;
                Drive=(bits&255)*(2f/255)-1;
                Bias=((bits>>8)&255)*(2f/255)-1;
                Curiosity=((bits>>16)&255)*(2f/255)-1;
            }

            // Carry the cut of the coat into the single overview mesh.
            public float Width => Dress switch
            {
                1 or 5 => 1.055f, 2 => 1.25f, 3 => 1.095f, 4 => 1.19f, _ => 1.13f
            };

            public float PushOff(string take,float phase)
            {
                // Limp and the two patient takes have a prescribed lead.
                bool right=Bias>0 && take is "Walk" or "Run" or "Sprint" or "CrouchWalk" or "Scramble";
                return (right ? .5f : 0)+.22f*StanceTime(take,right)+.046f*phase;
            }

            public void Wear(SkinnedMeshRenderer skin,Individual previous)
            {
                // Art/wardrobe.py: the role's default is the basis shape.
                // Only set weights at enlistment or when a vacancy is filled.
                Change(skin,"Face",previous.Face,Face);
                Change(skin,"Dress",previous.Dress,Dress);
                Change(skin,"Pack",previous.Pack,Pack);
            }

            static void Change(SkinnedMeshRenderer skin,string kind,int old,int next)
            {
                if (old==next) return;
                if (old!=0) Set(skin,kind+old,0);
                if (next!=0) Set(skin,kind+next,100);
            }

            static void Set(SkinnedMeshRenderer skin,string name,float weight)
            {
                int index=Shape(skin.sharedMesh,name);
                if (index>=0) skin.SetBlendShapeWeight(index,weight);
            }

            internal static int Shape(Mesh mesh,string name)
            {
                int index=mesh.GetBlendShapeIndex(name);
                if (index>=0) return index;
                // An importer may retain the FBX deformer prefix.
                string suffix="."+name;
                for (int i=0;i<mesh.blendShapeCount;i++)
                    if (mesh.GetBlendShapeName(i).EndsWith(suffix,System.StringComparison.Ordinal)) return i;
                return -1;
            }
        }

        static void Outfit(Figure f,int key)
        {
            var person=new Individual(key);
            foreach (var renderer in f.Renderers)
                if (renderer is SkinnedMeshRenderer skin) person.Wear(skin,f.Person);
            f.Person=person;
            f.Phase=MotionPhase(key);
            f.Stature=person.Height;
            f.Body.localScale=Vector3.one*f.Stature;
            // Never carry the previous occupant's fall, task or gesture into
            // a new roll call. Ordinary culling never comes through here.
            f.Placed=f.WindowBlend=f.Striding=false;
            f.ClipName=f.PendingPose=null;
            f.Hit=default;
            f.Fall ??= new FallDynamics();
            f.Fall.Reset();
            f.Feet=default;
            f.Contact=default;
            f.MotionDetail=default;
            f.ActionUntil=0;
            f.ActionFacing=Vector2.zero;
            f.Pulse=f.ReachWeight=f.Transfer=f.Flat=f.Depth=f.Peek=f.VaultUntil=0;
        }

        static string WorkTake(Role role,Motion pose,float seed)
        {
            if (pose.Digging) return "Dig";
            if (pose.HandWork) return "Work";
            if (pose.BuildingWork || pose.Indoors)
                return role is Role.Engineer or Role.Specialist || seed>.63f ? "Build" : "Work";
            // Loose tasks without a visible assignment use the role's usual gesture.
            return role switch
            {
                Role.Engineer or Role.Specialist => "Build",
                Role.Line or Role.Guard => "Dig",
                _ => "Work"
            };
        }

        // Art/rig.py: the knee is on its pad at 1/3, the palm takes the load
        // at .564. Scrub one take on the field clock, including reversals.
        const float KneeDepth=1f/3;
        static bool LevelTake(string name) => name is "Lower" or "Rise";
        static float Depth(string name) => name switch
        {
            "Crouch" or "KneelAim" or "Help" or "Work" or "Build" => KneeDepth,
            "CrouchWalk"=>.216f, "Scramble" or "Dig"=>.176f,
            "Prone" or "ProneAim" or "Crawl" => 1,
            _ => 0
        };

        static bool ChangeLevel(Figure f,string next,Motion pose,float dt,BearingStyle style)
        {
            string from=f.ClipName;
            if (!f.Placed || from==null || next is "Vault" or "Throw" or "Dive" or "Carry" or "Drag" ||
                from is "Down" or "Dead" or "Vault" or "Throw" or "Carry" or "Drag") return false;
            bool active=LevelTake(from);
            float start=active ? f.Depth : from=="Dive" ? f.Flat : Depth(from);
            float end=Depth(next);
            if (start==end || from=="Dive" && end==1) return false;
            // A moving rise pushes straight into the first stride once the
            // hand has let go. Don't stand still on a translating root.
            if (active && start<=.26f && end<start && GaitSpeed(next)>0) return false;
            if (!active)
            {
                // A short step to/from a working pose already has its own
                // contact. Never play the upright lead-in on a kneeling body.
                if (Mathf.Max(start,end)<1 && (TaskPose(next) || TaskPose(from) ||
                    GaitSpeed(next)>0 || GaitSpeed(from)>0)) return false;
                string name=end>start ? "Lower" : "Rise";
                var clip=f.Animation[name];
                if (clip==null) return false;
                f.ClipName=name;
                f.Clip=clip;
                f.Blend.Begin(f,GaitSpeed(from)>0 || TaskPose(from) ? .19f : .12f);
                f.Pace=0;
                f.PendingPose=null;
            }
            float seconds=(end>start ? .825f : .906f)+.066f*style.Load+.046f*f.Phase;
            if (pose.Health is Condition.Exhausted or Condition.Injured) seconds+=.132f;
            seconds*=Mathf.Lerp(1,.71f,Mathf.Min(1,pose.Speed*.64f));
            f.Depth=Mathf.MoveTowards(start,end,dt/seconds);
            f.Clip.normalizedTime=f.ClipName=="Lower" ? f.Depth : 1-f.Depth;
            return true;
        }

        static float StanceTime(string name,bool right) => name switch
        {
            "Run"=>.34f, "Sprint"=>.27f, "Scramble"=>.32f, "CrouchWalk"=>.61f,
            "Carry"=>.63f, "Drag"=>.64f, "Limp"=>right ? .508f : .692f,
            _=>.58f
        };

        // Travel, pelvis heading and attention are independent. Only use
        // consecutive visible positions; never read a route or a target here.
        struct Footwork
        {
            public Vector3 Course, Shift;
            public float Rate, Lead;
            float delta, remaining, redirect, strideWeight;
            Vector2 leadTime, flare, soleLoad;
            float leftYaw, rightYaw, startYaw, endYaw, swing, lift;
            int freeFoot;
            public bool Steering => strideWeight>.0001f;
            public bool Pivoting => freeFoot!=0 || leftYaw!=0 || rightYaw!=0;
            public bool Turning => strideWeight>.025f || freeFoot!=0 || Pivoting && Mathf.Abs(Rate)>12;
            public float SoleRoll(Figure f) =>
                1-.78f*strideWeight*(1-Vector3.Dot(Course,f.Bearing*Vector3.back));
            public float SolePin(bool right) => soleLoad[right ? 1 : 0];

            public void Face(Figure f,Motion pose,Vector2 forward,BearingStyle style,float dt)
            {
                if (f.Placed && dt<=0) return;
                if (!f.Placed) this=default;
                var facing=f.Bearing*Vector3.back;
                var desired=forward.sqrMagnitude>.001f ? forward.World(0).normalized : facing;
                var travel=pose.Position-f.Point;
                // Keep the last path through braking. A new standing facing
                // is not the direction of the step still being completed.
                if (!f.Placed || Course.sqrMagnitude<.5f) Course=pose.Facing.World(0);
                if (f.Placed && pose.Speed>.1f && travel.sqrMagnitude>.0000001f && travel.sqrMagnitude<1.44f)
                    Course=travel.normalized.World(0);
                if (pose.ActionUntil!=0 && pose.Pose is not (Duty.Carrying or Duty.Assisting) &&
                    f.ActionFacing.sqrMagnitude>.5f)
                {
                    var look=f.ActionFacing.World(0);
                    float arc=Vector3.SignedAngle(desired,look,Vector3.up);
                    // Let the shoulders take small differences. Blend through
                    // the side step into a full back step at the 180° seam.
                    float limit=pose.Throwing ? 0 : Mathf.Lerp(43,20,f.Flat);
                    float twist=Mathf.Clamp(arc,-limit,limit)*(1-Mathf.SmoothStep(0,1,(Mathf.Abs(arc)-93)/73));
                    desired=Quaternion.AngleAxis(-twist,Vector3.up)*look;
                }
                if (!f.Placed)
                {
                    f.Bearing=Quaternion.LookRotation(-desired);
                    facing=desired;
                }
                float error=Vector3.SignedAngle(facing,desired,Vector3.up);
                if (Mathf.Abs(error)>171)
                {
                    float sign=Mathf.Abs(Rate)>12 ? Mathf.Sign(Rate) : f.Phase<.5f ? -1 : 1;
                    if (error*sign<0) error+=360*sign;
                }
                float load=style.Load+(pose.Health==Condition.Exhausted ? .36f : 0);
                float cap=pose.Pose==Duty.Carrying ? 207 : 318-44*load;
                cap=Mathf.Lerp(cap,104,f.Flat);
                if (pose.Diving) cap=540;
                else if (LevelTake(f.ClipName)) cap=96-83*Envelope(f.Depth,.58f,1);
                else if (pose.Stance==Stance.Crouch) cap*=.76f;
                if (f.Placed)
                {
                    if (Mathf.Abs(error)<.09f && Mathf.Abs(Rate)<1) delta=Rate=0;
                    else
                    {
                        delta=Mathf.SmoothDamp(0,error,ref Rate,.168f+.034f*load+.066f*f.Flat,cap,dt);
                        f.Bearing=Quaternion.LookRotation(-(Quaternion.AngleAxis(delta,Vector3.up)*facing));
                    }
                }
                remaining=error-delta;
                Lead=Mathf.Lerp(Lead,Mathf.Clamp(remaining*.72f,-35,35),1-Mathf.Exp(-20*dt));

                // Warp only when the actual path diverges from the authored
                // stride. Forward motion keeps the original heel and toe arcs.
                float dot=Vector3.Dot(Course,f.Bearing*(pose.Dragging ? Vector3.forward : Vector3.back));
                float across=Mathf.SmoothStep(0,1,(.988f-dot)*3);
                float turning=Mathf.SmoothStep(0,1,(Mathf.Abs(Rate)-42)/184);
                // Preserve the last direction until the outgoing step has
                // faded, especially when coming to rest from a back step.
                if (pose.Speed>.1f || !Steering)
                {
                    float weight=pose.Speed>.1f ? Mathf.Max(across,turning) : 0;
                    redirect=f.Placed ? Mathf.MoveTowards(redirect,weight,dt*8) : weight;
                }
            }

            public float Cadence(Figure f,float pace)
            {
                if (redirect<=0 || pace<=0 || f.ClipName is "Crawl" or "Drag" or "Carry") return pace;
                float cycles=Mathf.Max(f.Speed/(.87f*f.Stature),Mathf.Abs(Rate)/174);
                return Mathf.Lerp(pace,Mathf.Max(pace,Mathf.Min(2.05f,cycles)*f.Clip.length),redirect);
            }

            // Sum the same Hermite arcs as Art/rig.py, including the outgoing
            // gait. A walk/run crossfade must not drop a planted back step.
            public void Stride(string name,float phase,float period,float weight)
            {
                strideWeight+=weight;
                for (int i=0;i<2;i++)
                {
                    float t=Mathf.Repeat(phase+.5f*i,1);
                    float stance=StanceTime(name,i!=0);
                    float u=Mathf.Clamp01((t-stance)/(1-stance));
                    leadTime[i]+=(stance*.5f-t+Mathf.SmoothStep(0,1,u))*period*weight;
                    flare[i]+=Mathf.Sin(u*Mathf.PI)*weight;
                    // A low side step can skim the ground in flight. Don't
                    // pin it there: load after heel strike, release on toe-off
                    // using the same fractions of stance as Art/rig.py step.
                    float v=t/stance;
                    soleLoad[i]+=Mathf.SmoothStep(0,1,Mathf.Min((v-.07f)/.16f,(1-v)/.39f))*weight;
                }
            }

            // At rest the free foot opens into the turn, then the loaded foot
            // catches up. Subtract pelvis rotation from both world anchors,
            // including the ends of an in-flight step if the order changes.
            void Pivot(float dt,bool kneeling)
            {
                leftYaw-=delta;
                rightYaw=kneeling ? 0 : rightYaw-delta;
                if (freeFoot==0)
                {
                    // Both soles can already be pointing at the destination
                    // while the pelvis is still catching up.
                    float left=Mathf.Abs(remaining-leftYaw);
                    float right=kneeling ? 0 : Mathf.Abs(remaining-rightYaw);
                    float lag=Mathf.Abs(leftYaw)>Mathf.Abs(rightYaw) ? leftYaw : rightYaw;
                    if (Mathf.Max(left,right)<11 || Mathf.Abs(lag)<11 && Mathf.Abs(Rate)<58) return;
                    freeFoot=Mathf.Abs(left-right)<.5f ? (remaining>lag ? -1 : 1) : left>right ? -1 : 1;
                    startYaw=freeFoot<0 ? leftYaw : rightYaw;
                    // Open into a quarter turn in one step. A loaded or
                    // already twisted leg needs a shorter follow-up step.
                    float limit=kneeling ? 39 : Mathf.Abs(lag)<8 && Mathf.Abs(remaining)<94 ? 94 : 53;
                    endYaw=Mathf.Clamp(remaining,-limit,limit);
                    swing=0;
                }
                else
                {
                    startYaw-=delta;
                    endYaw-=delta;
                }
                swing=Mathf.Min(1,swing+dt*Mathf.Lerp(4.1f,5.6f,Mathf.Abs(Rate)/300));
                float yaw=Mathf.SmoothStep(startYaw,endYaw,swing);
                if (freeFoot<0) leftYaw=yaw;
                else rightYaw=yaw;
                leftYaw=Mathf.Clamp(leftYaw,-55,55);
                rightYaw=Mathf.Clamp(rightYaw,-55,55);
                float effort=Mathf.Lerp(.48f,1,Mathf.InverseLerp(10,78,Mathf.Abs(endYaw-startYaw)));
                lift=swing>=1 ? 0 : effort*Mathf.Sin(swing*Mathf.PI);
                if (swing>=1) freeFoot=0;
            }

            public void Balance(Figure f,float detail,float dt)
            {
                Shift=Vector3.zero;
                strideWeight=0;
                if (f.Hit.Fallen || f.Flat>0)
                {
                    leftYaw=rightYaw=lift=0;
                    freeFoot=0;
                    return;
                }
                // Both skinned meshes need the same step direction. Leave the
                // fine weight shifts and slope contacts to the close rig.
                if (detail<=0 && redirect==0 && !Pivoting && Mathf.Abs(Rate)<32) return;
                if (redirect>0)
                {
                    leadTime=flare=soleLoad=Vector2.zero;
                    f.Blend.Strides(f);
                    if (Steering)
                    {
                        leadTime/=strideWeight;
                        flare/=strideWeight;
                        soleLoad/=strideWeight;
                        strideWeight*=redirect;
                        Shift=Vector3.down*(.052f*f.Stature*strideWeight*detail);
                    }
                }
                bool kneeling=f.ClipName is "Crouch" or "KneelAim";
                if (f.Placed && !f.WindowBlend && (kneeling || f.ClipName is "Stand" or "Signal" or "Aim"))
                {
                    if (dt>0) Pivot(dt,kneeling);
                    if (!kneeling)
                        Shift+=f.Bearing*new Vector3(-freeFoot*.04f,-.031f,0)*(lift*f.Stature*detail);
                }
                else if (Pivoting)
                {
                    // An order can interrupt a step before the sole comes down.
                    leftYaw=Mathf.MoveTowards(leftYaw,0,dt*361);
                    rightYaw=Mathf.MoveTowards(rightYaw,0,dt*361);
                    lift=Mathf.MoveTowards(lift,0,dt*8);
                    if (lift==0) freeFoot=0;
                }
            }

            public bool Place(Figure f,bool right,float side,ref Vector3 goal,ref Quaternion rotation)
            {
                var origin=f.Body.position;
                goal-=Shift;
                if (Pivoting)
                {
                    bool kneeling=f.ClipName is "Crouch" or "KneelAim";
                    float leg=kneeling ? (right ? 1 : -1) : side;
                    float offset=leg<0 ? leftYaw : rightYaw;
                    var turn=Quaternion.AngleAxis(offset,Vector3.up);
                    goal=origin+turn*(goal-origin);
                    if (leg==freeFoot)
                        goal+=f.Bearing*new Vector3(side*.038f,kneeling ? .055f : .085f,0)*(lift*lift*f.Stature);
                    rotation=turn*rotation;
                }
                if (Steering)
                {
                    int i=right ? 1 : 0;
                    float lead=leadTime[i];
                    var yaw=Quaternion.AngleAxis(Mathf.Clamp(Rate*lead*.62f,-18,18),Vector3.up);
                    var outside=f.Bearing*Vector3.right*side;
                    var across=yaw*(f.Bearing*Vector3.right);
                    float lateral=Vector3.Dot(across,Course);
                    float width=.106f+.081f*Mathf.Abs(lateral)+.046f*flare[i];
                    var point=origin+Course*(f.Speed*lead)+
                        (across*width+yaw*(f.Bearing*Vector3.back)*(.078f*lateral))*(side*f.Stature);
                    // Keep each knee in its own lane through a tight reversal.
                    float span=Vector3.Dot(point-origin,outside);
                    point+=outside*(Mathf.Clamp(span,.099f*f.Stature,.313f*f.Stature)-span);
                    point.y=goal.y;
                    goal=Vector3.Lerp(goal,point,strideWeight);
                    rotation=Quaternion.Slerp(Quaternion.identity,yaw,strideWeight)*rotation;
                }
                return Pivoting || Steering;
            }
        }

        // A step starts on each half-cycle of the authored gait. Use its
        // landing lead, not a single distance threshold for every stride.
        void AdvanceStride(Figure f,Motion pose,float dt,bool outside)
        {
            float gait=outside && dt>0 && f.Placed && pose.Speed>.1f && !f.Hit.Fallen &&
                f.ClipName!="Crawl" ? GaitSpeed(f.ClipName) : 0;
            int before=gait>0 ? Mathf.FloorToInt(f.Clip.normalizedTime*2) : 0;
            f.Blend.Advance(f,dt);
            if (gait<=0 || f.Clip.weight<.5f || f.Flat>.15f) return;
            float cycle=f.Clip.normalizedTime*2;
            int step=Mathf.FloorToInt(cycle);
            if (step==before) return;
            // Centre of the print at flat contact (Art/rig.py step). The
            // right foot carries less of a limp; a sprint has a flight phase.
            float stance=StanceTime(f.ClipName,(step&1)!=0);
            float lead=.5f*(stance-(cycle-step))*f.Speed*f.Clip.length/Mathf.Max(.01f,f.Pace);
            var print=f.Feet.Course*lead+f.Bearing*Vector3.back*(.052f*f.Stature);
            effects.Print(pose.Position+print.Ground(),f.Bearing,false);
        }

        // Weight changes the follow-through, not the distance covered by a
        // stride. Look angles are relative to the animated head, in degrees.
        readonly struct BearingStyle
        {
            public readonly float Load, Sweep, Lift, Interval;
            public BearingStyle(float load,float sweep,float lift,float interval)
            {
                Load=load;
                Sweep=sweep;
                Lift=lift;
                Interval=interval;
            }

            public static BearingStyle For(Role role,Individual person)
            {
                var style=Base(role);
                float pack=person.Pack switch { 1=>-.14f, 2=>-.055f, 3=>.1f, 4=>.16f, 5=>.075f, _=>0 };
                return new BearingStyle(Mathf.Clamp01(style.Load+pack-.065f*person.Drive),
                    style.Sweep*(1+.22f*person.Curiosity),style.Lift+3.5f*person.Bias,
                    style.Interval*(1-.18f*person.Curiosity+.06f*person.Bias));
            }

            static BearingStyle Base(Role role) => role switch
            {
                Role.Scout      => new BearingStyle(.08f,29,  3,3.2f),
                Role.Medic      => new BearingStyle(.37f,21,-15,3.9f),
                Role.Engineer   => new BearingStyle(.65f,13,-12,5.2f),
                Role.Guard      => new BearingStyle(.86f,15,  1,6.1f),
                Role.AntiArmor  => new BearingStyle(1,   11, -3,5.5f),
                Role.Sniper     => new BearingStyle(.29f, 9,  2,7.8f),
                Role.Specialist => new BearingStyle(.46f,18, -9,3.4f),
                _               => new BearingStyle(.32f,17,  1,4.6f)
            };
        }

        struct Carriage
        {
            public float Effort, Attention, BreathPhase, Aid, Tow, Detail, AimYaw, AimBreath, AimRoll, Support;
            public Vector3 Torso, Look;
            Vector3 velocity;
            float wind;
            bool following;

            public void Sample(Figure f,Motion pose,BearingStyle style,float phase,float dt,float detail)
            {
                // A relative yaw prevents a refreshed action from taking the
                // hands straight across the chest in one frame at the ±180 seam.
                float twist=Mathf.Lerp(48,24,f.Flat);
                float yaw=0;
                if (f.ReachWeight>0 && f.ActionFacing.sqrMagnitude>.5f)
                    yaw=Vector3.SignedAngle(f.Bearing*Vector3.back,f.ActionFacing.World(0),Vector3.up);
                if (Mathf.Abs(yaw)>165)
                {
                    if (Mathf.Abs(f.Feet.Rate)>12) yaw=Mathf.Sign(f.Feet.Rate)*180;
                    else if (Mathf.Abs(AimYaw)>1) yaw=Mathf.Sign(AimYaw)*180;
                }
                yaw=Mathf.Clamp(yaw,-twist,twist);
                AimYaw=!f.Placed || f.ReachWeight<=0 ? yaw : Mathf.MoveTowards(AimYaw,yaw,dt*360);

                Detail=f.Hit.Fallen ? detail*(1-Mathf.SmoothStep(0,1,f.Hit.Progress*3)) : detail;
                Support=AimBreath=AimRoll=0;
                if (Detail<=0 || !f.Placed)
                {
                    Aid=Tow=0;
                    Torso=Look=Vector3.zero;
                }
                if (Detail<=0 || f.Hit.Fallen) { following=false; return; }
                // Let the shoulders lead a push, lag a stop and lean into the
                // uphill foot. Filter visible travel, not the order or route.
                bool continuous=following && f.Placed && f.RejoinOffset==Vector2.zero;
                following=true;
                var travel=f.Feet.Course*f.Speed;
                velocity=continuous ? Vector3.Lerp(velocity,travel,1-Mathf.Exp(-dt*6)) : travel;
                var change=Quaternion.Inverse(f.Bearing)*Vector3.ClampMagnitude(travel-velocity,2.25f);
                float running=Mathf.InverseLerp(2.3f,5.2f,f.Speed);
                bool carrying=f.ClipName is "Carry" or "Drag";
                float demand=running*.78f+Mathf.Max(0,f.Contact.Grade)*1.35f+
                    (carrying ? .54f : f.ClipName=="Dig" ? .42f : 0);
                // Getting the breath back takes longer than stopping the feet.
                demand=Mathf.Clamp01(demand);
                wind=continuous ? Mathf.MoveTowards(wind,demand,dt*(demand>wind ? 1.3f : .22f)) : demand;
                float effort=pose.Health==Condition.Exhausted ? 1 : Mathf.Max(wind,Mathf.Clamp01(pose.Effort));
                float alert=pose.Alert ? 1 : 0;
                Aid=f.ClipName is "Help" or "Work" or "Build" ? f.Clip.weight : Mathf.MoveTowards(Aid,0,dt*4);
                Tow=f.ClipName=="Drag" ? f.Clip.weight : Mathf.MoveTowards(Tow,0,dt*4);
                if (!continuous)
                {
                    Attention=alert;
                    Effort=effort;
                    BreathPhase=f.Phase*6.283f;
                }
                Attention=Mathf.MoveTowards(Attention,alert,dt*(pose.Alert ? 5 : 1.2f));
                Effort=Mathf.MoveTowards(Effort,effort,dt*(effort>Effort ? 2 : .55f));
                var person=f.Person;
                BreathPhase=Mathf.Repeat(BreathPhase+dt*(1.76f+.38f*f.Phase+1.86f*Effort+
                    running*(1.07f+.2f*person.Drive)),2*Mathf.PI);
                float inhale=Mathf.Sin(BreathPhase);
                AimBreath=inhale*(.38f+.7f*Effort)*Detail*(1-.7f*f.Flat);
                float speed=Mathf.Clamp01(f.Speed/2.6f);
                float quiet=1-speed;
                float load=style.Load;
                bool busy=carrying || TaskPose(f.ClipName) || LevelTake(f.ClipName) ||
                    f.ClipName is "Throw" or "Signal" or "Vault" or "Dive";
                float free=busy ? 0 : 1-Attention*.76f;
                bool watch=pose.Pose==Duty.Holding || pose.Exposed;
                bool resting=pose.Pose is Duty.Resting or Duty.Recovering;
                if (resting || pose.Ducked) free*=.34f;

                // A quick turn, a held glance and a slower return to centre.
                // Different periods break up the line even when a group stops together.
                float cycle=phase/style.Interval*(watch ? 1.39f : 1)+f.Phase*4;
                float t=Mathf.Repeat(cycle,1);
                float glance=Mathf.SmoothStep(0,1,t/.105f)*(1-Mathf.SmoothStep(0,1,(t-.3f-.072f*person.Curiosity)/.19f));
                float side=Mathf.Repeat(cycle,2)<1 ? -1 : 1;
                float gaze=glance*free*(1-.72f*speed);
                float shift=Mathf.Sin(phase*(1.08f-.32f*load+.12f*person.Drive)+f.Phase*15)*quiet*free;
                float pitch=-(load*5+Effort*7+Attention*3)+inhale*(.8f+Effort*2.1f);
                float turn=Mathf.Clamp(f.Feet.Rate/245,-1,1);
                float roll=shift*(1.7f+load)+turn*speed*(5-load*2);
                float yawBody=side*gaze*style.Sweep*.18f+f.Feet.Lead*.41f;
                // A brief load adjustment between glances. Rotate the whole
                // shoulder frame, keeping both hands attached to their prop.
                float hitch=Envelope(t-.55f,.07f,.27f)*load*quiet*free;
                pitch+=hitch*4;
                roll+=side*hitch*5;
                // Shift weight onto the supporting leg. A light stride
                // counter-rotates freely; a loaded one rolls more but twists less.
                float stride=GaitSpeed(f.ClipName)>0 ? f.Clip.weight*Mathf.Min(1,speed*2) : 0;
                float support=stride>0 ? stride*Mathf.Sin(f.Clip.normalizedTime*2*Mathf.PI) : 0;
                // Some run tall and economical, others drive forward and
                // swing harder. Don't change foot timing to obtain the effect.
                yawBody+=support*(6-4*load+person.Drive*(1+2*running));
                roll+=support*(1+3*load+2*Effort)+person.Bias*(2.8f-1.45f*speed);
                pitch-=Effort*(4+3*quiet)+person.Drive*(2.35f+running*3.5f);
                float nod=0, check=0;
                float pitchDrive=3.1f*change.z-21*f.Contact.Grade*speed;
                float bank=-2.2f*change.x;
                // Leave a little suspension in the shoulders even at full
                // reach. The arm pair and prop bank together over each foot.
                AimRoll=Detail*(1-f.Flat)*(support*(1.35f+.95f*load)+turn*1.4f);
                if (carrying)
                {
                    // Apply load above the pelvis as a unit, including the
                    // passenger anchor and both arms. Never steer one grip alone.
                    pitch=(pose.Dragging ? -14 : -3)-3*Effort+inhale*.65f+pitchDrive*.48f;
                    roll=turn*2+support*3+bank*.5f;
                    yawBody=support*2;
                    check=side*glance*quiet*(pose.Dragging ? 9 : 17);
                }
                else if (TaskPose(f.ClipName))
                {
                    // Eyes arrive at the work before the hand. Keep the arms
                    // and any carried load on the authored closed chain.
                    float u=Mathf.Repeat(f.Clip.normalizedTime+.065f,1);
                    float loadUp=f.ClipName switch
                    {
                        "Build"=>Stroke(u,.04f,.48f,.54f,.746f),
                        "Dig"=>Stroke(u,.1f,.316f,.44f,.74f),
                        "Help"=>Stroke(u,.12f,.35f,.51f,.69f)+.49f*Stroke(u,.69f,.78f,.81f,.955f),
                        _=>Stroke(u,.07f,.48f,.6f,.95f)
                    };
                    bool raising=f.ClipName=="Build";
                    pitch=inhale*.55f;
                    roll=yawBody=0;
                    nod=(raising ? 8 : -6)*loadUp-(f.ClipName=="Dig" ? 7 : 0);
                    check=f.ClipName=="Help" ? 11*(loadUp-.54f) : 4*(1-loadUp)*person.Bias;
                }
                else if (busy) { pitch=inhale*.55f; roll=yawBody=0; }
                else
                {
                    pitch+=pitchDrive;
                    roll+=bank;
                    if (f.ClipName is "Crouch" or "KneelAim")
                    {
                        pitch-=4*quiet;
                        roll+=3*quiet;
                    }
                    if (resting)
                    {
                        pitch-=quiet*(5+3*Effort);
                        roll+=person.Bias*quiet*4;
                        nod-=quiet*(10+4*inhale);
                    }
                    else if (pose.Ducked) { pitch-=8; nod-=7; }
                    else if (watch) { pitch-=2*quiet; nod+=5; }
                    else if (pose.Pose==Duty.SeekingShelter) { pitch-=speed*6; nod-=4; }
                    else if (pose.Pose==Duty.Assisting) { nod-=speed*9; gaze*=.26f; }
                    else if (pose.Pose==Duty.Returning) check=side*glance*speed*10;
                    if (f.ClipName=="Limp") roll+=3.8f*(.5f-support);
                }
                // Only a supine recovery needs the procedural catch. Lower,
                // Rise and Dive already solve the palm in their own space.
                if (f.Hit.Contact>0 && !f.Hit.FaceDown && f.Flat>0 && f.Flat<1)
                    Support=Envelope(f.Flat,.61f,1)*(busy ? 1-f.Clip.weight : 1);
                var torso=new Vector3(pitch,yawBody,roll);
                var look=new Vector3(gaze*style.Lift-pitch*.55f-Effort*10-Aid*8-Tow*15+nod,
                    side*gaze*style.Sweep+person.Bias*quiet*free*5+check,-roll*.5f);
                float follow=continuous ? 1-Mathf.Exp(-dt*(12-load*6)) : 1;
                Torso=Vector3.Lerp(Torso,torso,follow);
                Look=Vector3.Lerp(Look,look,continuous ? 1-Mathf.Exp(-dt*14) : 1);
            }

            public void Apply(Figure f,Transform[] bones)
            {
                float active=Detail*(LevelTake(f.ClipName) || f.ClipName=="Dive" ? 1-f.Clip.weight : 1);
                float free=active*(1-f.ReachWeight);
                float weight=free*(1-f.Flat);
                float support=free*Support;
                float lead=active*f.Feet.Lead*(1-.65f*f.Flat)*(1-.63f*f.ReachWeight);
                float low=f.Hit.Fallen ? 0 : free*f.Flat;
                if (weight<=0 && support<=0 && lead==0 && low<=0) return;
                var frame=f.Body.rotation;
                var inv=Quaternion.Inverse(frame);
                var bend=Torso*weight;
                bend.y+=free*f.Flat*f.Feet.Lead*.29f;
                if (support>0)
                {
                    bend.x-=support*(f.Hit.Contact>0 && !f.Hit.FaceDown ? 27 : 19);
                    bend.z+=support*9;
                }
                bones[0].rotation=frame*Quaternion.Euler(bend)*inv*bones[0].rotation;
                var glance=Look*weight+new Vector3(9*support,.73f*lead,-5*support);
                // Stay watchful on the elbows without rocking either grip.
                if (low>0) glance+=new Vector3(AimBreath*1.8f,Look.y*.62f,Look.z*.27f)*low;
                bones[2].rotation=frame*Quaternion.Euler(glance*.38f)*inv*bones[2].rotation;
                bones[3].rotation=frame*Quaternion.Euler(glance*.62f)*inv*bones[3].rotation;
                if (support>0)
                {
                    // Release one hand to catch the weight, then return it
                    // to the shared grip. Task hands already have baked anchors.
                    var reach=frame*new Vector3(-.195f,-.43f,.115f)*(support*f.Stature);
                    Constrain(bones[5],bones[7],reach*.55f,frame,f.Body.position,.074f*f.Stature,support,29);
                    Constrain(bones[6],bones[7],reach*.68f,frame,f.Body.position,.074f*f.Stature,support,47);
                }
                if (Tow>0)
                {
                    var pull=frame*new Vector3(0,-.14f,-.05f)*(Tow*weight);
                    Constrain(bones[6],bones[7],pull,frame,f.Body.position,.3f,Tow,21);
                    Constrain(bones[10],bones[11],pull,frame,f.Body.position,.3f,Tow,21);
                }
            }
        }

        // Two-link solve shared by boots and gloves. Preserve the animated
        // bend plane or follow a simulated elbow/knee. Swivel around the
        // reach axis to clear the ground, never stretch either bone.
        static bool FitChain(Transform root,Transform middle,Vector3 tip,Vector3 target,
            Vector3 up=default,float pad=0,float contact=0,Vector3 pole=default,float rest=0)
        {
            var a=root.position;
            var b=middle.position;
            var upper=b-a;
            var lower=tip-b;
            var axis=(target-a).normalized;
            var bend=pole.sqrMagnitude>1e-6f ? pole : Vector3.ProjectOnPlane(upper,tip-a);
            bend=Vector3.ProjectOnPlane(bend,axis);
            if (bend.sqrMagnitude<.000001f || axis.sqrMagnitude<.5f) return false;
            float u=upper.magnitude,v=lower.magnitude;
            if (u<.01f || v<.01f) return false;
            float reach=Mathf.Clamp((target-a).magnitude,Mathf.Abs(u-v)+.001f,u+v-.0001f);
            float along=(u*u-v*v+reach*reach)/(2*reach);
            float radius=Mathf.Sqrt(Mathf.Max(0,u*u-along*along));
            var centre=axis*along;
            var radial=bend.normalized*radius;
            float height=pad-Vector3.Dot(a+centre,up);
            float current=Vector3.Dot(radial,up);
            if (contact>0 && height>current || rest>0)
            {
                var normal=Vector3.ProjectOnPlane(up,axis);
                var tangent=Vector3.ProjectOnPlane(radial,normal);
                if (normal.sqrMagnitude>.00001f && tangent.sqrMagnitude>.00001f)
                {
                    float weight=height>current ? contact : rest;
                    float h=Mathf.Clamp(Mathf.Lerp(current,height,weight)/normal.magnitude,-radius,radius);
                    radial=normal.normalized*h+tangent.normalized*Mathf.Sqrt(Mathf.Max(0,radius*radius-h*h));
                }
            }
            var joint=centre+radial;
            var swivel=Quaternion.FromToRotation(upper,joint);
            root.rotation=swivel*root.rotation;
            middle.rotation=Quaternion.FromToRotation(swivel*lower,axis*reach-joint)*middle.rotation;
            return true;
        }

        // Rotate, never translate, a joint. Project the desired end point
        // onto its reach sphere and the fitted slope plane, then cap the cone
        // to preserve the animated bend and prevent flips on steep cut edges.
        static void Constrain(Transform pivot,Transform tip,Vector3 delta,Quaternion frame,
            Vector3 root,float clearance,float contact,float maxAngle)
        {
            var axis=tip.position-pivot.position;
            float length=axis.magnitude;
            if (length<.001f) return;
            var target=(axis+delta).normalized*length;
            if (target.sqrMagnitude<.000001f) return;
            var up=frame*Vector3.up;
            float height=Vector3.Dot(target,up);
            float floor=clearance-Vector3.Dot(pivot.position-root,up);
            if (height<floor && contact>0)
            {
                float lift=Mathf.Min(length,Mathf.Lerp(height,floor,contact));
                var tangent=target-up*height;
                if (tangent.sqrMagnitude<.000001f) return;
                target=tangent.normalized*Mathf.Sqrt(Mathf.Max(0,length*length-lift*lift))+up*lift;
            }
            if ((target-axis).sqrMagnitude<.00000001f) return;
            var correction=Quaternion.FromToRotation(axis,target);
            pivot.rotation=Quaternion.RotateTowards(Quaternion.identity,correction,maxAngle)*pivot.rotation;
        }
    }
}
