using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldEffects
    {
        // Read the same edge as Spawn and Wreck, before Render consumes it.
        // Re-entering sight of smoke or a burning hull is not a fresh impact.
        internal void StartleInfantry(FieldView view,Skirmish game,float fraction)
        {
            if (!started || game.Ticks<firedThrough) return;
            float tick=game.Ticks+fraction;
            if (game.Ticks>firedThrough)
            {
                var events=new FrameEvents(firedThrough,lastTick,game.Ticks,tick);
                var shots=view.ShotPoses;
                for (int i=0;i<shots.Count;i++)
                {
                    var shot=shots[i];
                    if (!shot.DepartureOnly && HeavyRound(shot) && events.Impact(shot))
                        view.Startle(shot.Impact,ShellSize(shot),(tick-shot.LandingTick)*Skirmish.Step);
                }
                var grenades=view.GrenadePoses;
                for (int i=0;i<grenades.Count;i++)
                {
                    var grenade=grenades[i];
                    if (events.Published(grenade.Explosion))
                        view.Startle(grenade.Landing,BlastCharge.Grenade.Scale,(tick-grenade.Explosion)*Skirmish.Step);
                }
                var shells=view.RevealEnemies ? game.AllShells : game.Shells;
                for (int i=0;i<shells.Count;i++)
                {
                    var shell=shells[i];
                    if (!shell.Smoke && events.Burst(shell,view.RevealEnemies))
                        view.Startle(shell.Landing,shell.Charge.Scale,(tick-shell.Explosion)*Skirmish.Step);
                }
            }
            foreach (var v in fleet)
            {
                if (!v.Lost || v.Rig.DiscoveredWreck) continue;
                float delay=.38f+v.Seed*.24f;
                var (material,scale)=Breakup(v.Role);
                bool first=v.PreviousAge<0 && v.Age<.25f;
                bool second=material==Scrap.Plate && v.PreviousAge<delay &&
                    (tick-v.Rig.WreckTick)*Skirmish.Step>=delay;
                if ((first || second) && !InRiver(v.Point))
                    view.Startle(v.Rig.Breach.position,first ? scale : scale*.65f,first ? v.Age : v.Age-delay);
            }
        }
    }

    public sealed partial class FieldView
    {
        internal void Startle(Vector3 at,float scale,float age)
        {
            if (age<0 || age>=.25f) return;
            float reach=6+9*scale;
            bool witnessed=false;
            foreach (var f in gesturing)
            {
                if (!f.Shown || HeldContact(f) || !f.MotionDetail.Receptive || f.Opacity<=0) continue;
                var away=f.DisplayPoint+Vector3.up-at;
                if (away.sqrMagnitude>=reach*reach) continue;
                // A visible launch alone never discloses a hidden landing.
                if (!witnessed && !ShowsBlast(at)) return;
                witnessed=true;
                float force=Mathf.SmoothStep(1,0,Mathf.InverseLerp(.3f*reach,reach,away.magnitude));
                var direction=away.Ground().normalized;
                if (direction==Vector2.zero) direction=(f.Bearing*Vector3.forward).Ground();
                f.MotionDetail.Recoil(direction*(force*(f.OnBank ? .65f : 1)),age);
            }
        }

        // Fixed-point sequences keep neighbouring recruits apart even at
        // replacement keys above a million. No dependency on spawn order in
        // the view, frame count, a camera, or the simulation's random stream.
        static float SampleKey(int key,uint step,uint origin) =>
            (unchecked((uint)key*step+origin)>>8)*(1f/16777216);
        static float MotionPhase(int key) => SampleKey(key,0x6a09e667u,0x3e353f7du);

        // Same clearance around a held or dropped item (Art/people.py).
        internal static float KitRadius(Role role) => role switch
        {
            Role.Drone=>.05f, Role.Medic=>.044f, Role.Guard=>.068f,
            Role.AntiArmor=>.087f, Role.Sniper=>.048f, _=>.047f
        };

        // End-face centres on the FBX Prop bone, shared by both skin levels
        // and all three uniforms. The bone follows the glove through the pose.
        // InfantryChecks compares these sockets against posed mesh vertices.
        internal static Vector3 PropTip(Role model,Transform prop)
        {
            var socket=Profile.Rig(model) switch
            {
                Role.Line       => new Vector3(0,.074f,-.658f),
                Role.Guard      => new Vector3(0,.074f,-.734f),
                Role.Medic      => new Vector3(0,.065f,-.4525f),
                Role.AntiArmor  => new Vector3(0,.074f,-.710f),
                Role.Sniper     => new Vector3(0,.074f,-.842f),
                Role.Mortar     => new Vector3(0,.074f,-.616f),
                _ => default
            };
            return prop.TransformPoint(socket);
        }

        // At overview scale the instanced model carries one fixed, diagonal
        // prop. Its pose already includes the wearer's height and stance.
        internal static readonly Vector3 DistantTip=new(.269f,1.003f,-.703f);
        static void MarkDistantMuzzle(Figure f,in Matrix4x4 pose)
        {
            f.OverviewMuzzle=pose.MultiplyPoint3x4(DistantTip);
            f.OverviewFrame=Time.frameCount;
        }

        bool InfantryMuzzle(Figure f,out Vector3 muzzle)
        {
            muzzle=default;
            if (f==null || f.CarryHidden) return false;
            if (!f.Shown)
            {
                if (f.OverviewFrame!=Time.frameCount) return false;
                muzzle=f.OverviewMuzzle;
                return true;
            }
            if (!f.Animation || !f.Placed) return false;
            // The first shot can precede gestures. Do not resample the current pose.
            if (f.Upper==null) BindJoints(f);
            var prop=f.Upper.Bones[^1];
            if (!prop || prop.localScale.sqrMagnitude<1e-6f) return false;
            if (f.ModelRole==Role.Drone && !f.MotionDetail.Operator.Armed) return false;
            muzzle=PropTip(f.ModelRole==Role.Drone ? Role.Line : f.ModelRole,prop);
            return true;
        }

        void EquipOperator(Figure f,Faction faction) =>
            f.MotionDetail.Operator=new OperatorKit(ref f.Renderers,Prefab(Profile.Roster[(int)Role.Line].SkinFor(faction)));

        // The controller and the Line prop each have a rigid, disjoint set
        // of triangles on the same joint. Keep the operator's own skins and
        // animate only the compact Line prop on that joint during defence.
        internal sealed class OperatorKit
        {
            readonly Transform screen;
            internal readonly SkinnedMeshRenderer Held;
            internal bool Armed => Held.enabled;

            internal OperatorKit(ref Renderer[] parts,GameObject line)
            {
                var source=System.Array.Find(line.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                    skin=>skin.name.EndsWith("_LOD1"));
                var original=(SkinnedMeshRenderer)parts[0];
                var originalBones=original.bones;
                var prop=System.Array.Find(originalBones,joint=>joint.name=="Prop");
                screen=new GameObject("Controller").transform;
                screen.SetParent(prop,false);
                foreach (var part in parts)
                {
                    var skin=(SkinnedMeshRenderer)part;
                    var joints=skin==original ? originalBones : skin.bones;
                    joints[System.Array.IndexOf(joints,prop)]=screen;
                    skin.bones=joints;
                }
                Held=new GameObject("Operator kit").AddComponent<SkinnedMeshRenderer>();
                Held.transform.SetParent(original.transform,false);
                Held.enabled=false;
                Held.sharedMesh=source.sharedMesh;
                Held.sharedMaterial=original.sharedMaterial;
                Held.rootBone=original.rootBone;
                Held.localBounds=original.localBounds;
                // All non-prop vertices fold into the hidden controller.
                // No second animation graph or player-readable meshes.
                var bones=source.bones;
                for (int i=0;i<bones.Length;i++) bones[i]=bones[i].name=="Prop" ? prop : screen;
                Held.bones=bones;
                System.Array.Resize(ref parts,parts.Length+1);
                parts[^1]=Held;
            }

            internal void Present(bool armed)
            {
                if (armed==Armed) return;
                screen.localScale=Vector3.one*(armed ? .0001f : 1);
                Held.enabled=armed;
            }
        }

        internal readonly struct Individual
        {
            const int Faces=12, Cuts=6, Packs=2*PersonalKit.CrewPackGroups;
            public readonly int Key, Face, Dress, Pack;
            readonly PersonalKit kit;
            public FieldLoad Load => kit.Load;
            public Special Item => kit.Carried;
            public readonly float Height, Drive, Bias, Curiosity;

            // A first report can keep the provisional key but supply the crew slot.
            public bool Wearing(PersonalKit next) => Load==next.Load && Item==next.Carried &&
                kit.CrewPackGroup==next.CrewPackGroup;

            // 12 bins, .618 cycles per person. Even the closest pair in
            // any six consecutive identities is >1/12 of a cycle apart.
            public static int Head(int key) => (int)(Faces*SampleKey(key,0x9e3779b9u,0x3ac9565fu));

            public Individual(int key,PersonalKit kit=default)
            {
                Key=key;
                Face=Head(key);
                Dress=(int)(Cuts*SampleKey(key,0x2e39dc85u,0x10d39199u));
                this.kit=kit;
                // The key still chooses between the two cuts of a crew pack.
                int bag=(int)(Packs*SampleKey(key,0xbb67ae85u,0x82d98319u));
                if (kit.CrewPackGroup is byte group)
                    bag=bag<PersonalKit.CrewPackGroups ? group : group+PersonalKit.CrewPackGroups;
                // Pack3 and Pack5 need a vest. Load1 folds all stowage.
                if (kit.Load==FieldLoad.NoVest && bag is 3 or 5) bag=kit.CrewPackGroup ?? 0;
                Pack=kit.Load==FieldLoad.NoPack ? 0 : bag;
                Height=.939f+.122f*SampleKey(key,0x5e63152fu,0x76a5de43u);
                // Keep mannerisms independent of appearance. Recruits with
                // the same face needn't favour the same foot or look around
                // at the same time.
                uint bits=PersonalKit.MixKey(unchecked((uint)key));
                Drive=(bits&255)*(2f/255)-1;
                // A separate rotation puts two to four of each lead foot
                // in every six recruits without tying it to their uniform.
                Bias=2*SampleKey(key,0x47b5481du,0x10000000u)-1;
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
                // Stand has the left boot ahead and the right behind. Start
                // over the front foot or push through the *rear* foot's toe.
                return (right ? .5f : 0)+(right ? .69f : .22f)*StanceTime(take,right)+.046f*phase;
            }

            // Indices belong to each imported mesh, including the two LODs.
            // Keep only the lookup shared. Weights stay on each renderer.
            sealed class Channels
            {
                public readonly int[] Face,Dress,Pack,Load,Item;

                public Channels(Mesh mesh)
                {
                    int[] Indices(string kind,int count)
                    {
                        var indices=new int[count];
                        indices[0]=-1; // The role's default is the basis shape.
                        for (int i=1;i<count;i++) indices[i]=Shape(mesh,kind+i);
                        return indices;
                    }
                    Face=Indices("Face",Faces);
                    Dress=Indices("Dress",Cuts);
                    Pack=Indices("Pack",Packs);
                    Load=Indices("Load",(int)FieldLoad.NoVest+1);
                    Item=Indices("Special",(int)Special.Rope+1);
                }
            }

            static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Mesh,Channels> channels=new();
            static Channels For(Mesh mesh) => channels.GetValue(mesh,m=>new Channels(m));
            internal static void Prepare(Mesh mesh) => For(mesh);

            public void Wear(SkinnedMeshRenderer skin,Individual previous)
            {
                var c=For(skin.sharedMesh);
                Change(skin,c.Face,previous.Face,Face);
                Change(skin,c.Dress,previous.Dress,Dress);
                Change(skin,c.Pack,previous.Pack,Pack);
                Change(skin,c.Load,(int)previous.Load,(int)Load);
                Change(skin,c.Item,(int)previous.Item,(int)Item);
            }

            static void Change(SkinnedMeshRenderer skin,int[] indices,int old,int next)
            {
                if (old==next) return;
                if (indices[old]>=0) skin.SetBlendShapeWeight(indices[old],0);
                if (indices[next]>=0) skin.SetBlendShapeWeight(indices[next],100);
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

        static void FitUniform(Figure f,Individual previous)
        {
            if (previous.Height==0 || previous.Key!=f.Person.Key ||
                previous.Load!=f.Person.Load || previous.Pack!=f.Person.Pack)
                f.MotionDetail.ResetLoad();
            foreach (var renderer in f.Renderers)
                if (renderer is SkinnedMeshRenderer skin) f.Person.Wear(skin,previous);
            if (previous.Height!=f.Stature) f.Body.localScale=Vector3.one*f.Stature;
        }

        static void Dress(Figure f,int key,PersonalKit kit)
        {
            var previous=f.Person;
            f.Person=new Individual(key,kit);
            f.Stature=f.Person.Height;
            if (f.Renderers!=null) FitUniform(f,previous);
        }

        static void Outfit(Figure f,int key,PersonalKit kit)
        {
            Dress(f,key,kit);
            f.Phase=MotionPhase(key);
            f.Prints=default;
            f.Distant=default;
            f.OverviewFrame=-1;
            // Never carry the previous occupant's fall, task or gesture into
            // a new roll call. Ordinary culling never comes through here.
            f.Placed=f.WindowBlend=f.Striding=false;
            f.ClipName=f.PendingPose=null;
            f.Hit=default;
            f.Wound=default;
            f.Fall?.Reset();
            f.Feet=default;
            f.Contact=default;
            f.Action=default;
            f.MotionDetail.Operator?.Present(false);
            f.MotionDetail=new Carriage { Operator=f.MotionDetail.Operator };
            f.Load=default;
            f.Helping=f.Shouldered=false;
            f.Carry=null;
            f.ActionUntil=0;
            f.ActionFacing=f.RifleFacing=Vector2.zero;
            f.Pulse=f.ReachWeight=f.Transfer=f.Flat=f.Depth=f.Peek=f.VaultUntil=0;
        }

        static string WorkTake(Role role,in Motion pose,float seed)
        {
            if (pose.Digging) return "Dig";
            if (pose.HandWork) return "Work";
            if (pose.BuildingWork || pose.Indoors) return seed>.63f ? "Build" : "Work";
            // Loose tasks without a visible assignment use the role's usual gesture.
            return role is Role.Line or Role.Guard ? "Dig" : "Work";
        }

        // Art/rig.py: the knee is on its pad at 1/3, the palm takes the load
        // at .564. Scrub one take on the field clock, including reversals.
        const float KneeDepth=1f/3;
        static bool LevelTake(string name) => name is "Lower" or "Rise";
        static bool Propped(string name) => name is "Prone" or "ProneAim";
        static float Depth(string name) => name switch
        {
            "Crouch" or "KneelAim" or "Help" or "Work" or "Build" => KneeDepth,
            "CrouchWalk"=>.216f, "Scramble" or "Dig"=>.176f,
            "Prone" or "ProneAim" or "Crawl" => 1,
            _ => 0
        };

        // The ordinary stride dead band also contains a tired person's whole
        // crawl. Require travel on a moving duty so a nudge at rest stays idle.
        static bool SlowCrawl(in Motion pose,float speed) =>
            speed>0 && !pose.Aiming && pose.Pose is Duty.Moving or Duty.Returning or Duty.SeekingShelter;

        static bool Crawl(Figure f)
        {
            float gait=GaitSpeed("Crawl");
            if (!f.Placed || f.ClipName!="Crawl")
            {
                var crawl=f.Animation["Crawl"];
                if (crawl==null) return false;
                float cycle=f.Phase;
                if (f.Placed) cycle=crawl.enabled ? crawl.normalizedTime : f.Feet.Launch(f,"Crawl");
                else if (f.Distant.CrawlTravel is float distance)
                    cycle=Mathf.Repeat(f.Distant.Cycle+distance/(gait*crawl.length*f.Stature),1);
                string from=f.ClipName;
                f.Clip=crawl;
                f.ClipName="Crawl";
                f.Blend.Begin(f,LevelTake(from) ? .22f : Transition(from,"Crawl",false));
                crawl.normalizedTime=cycle;
            }
            f.PendingPose=null;
            f.Striding=true;
            f.Pace=StrideRate(f,gait);
            return true;
        }

        static bool ChangeLevel(Figure f,string next,in Motion pose,float dt,BearingStyle style)
        {
            if (next is "Vault" or "Throw" or "Dive" or "Carry" or "Drag") return false;
            string from=f.ClipName;
            bool resume=!f.Placed && f.Distant.Changing;
            bool active=!resume && LevelTake(from);
            float start=resume ? f.Distant.Level : active ? f.Depth : from=="Dive" ? f.Flat : Depth(from);
            float end=Depth(next);
            // Finish the descent first. Once down, even a very slow pull
            // uses the imported gait and the same distance clock as Walk.
            if ((next=="Crawl" || next=="Prone" && SlowCrawl(pose,f.Speed)) &&
                (!f.Placed && !resume || start==1)) return Crawl(f);
            if (!resume && (!f.Placed || from==null || from is "Down" or "Dead" or "Vault" or "Throw" or "Carry" or "Drag"))
                return false;
            if (start==end || !resume && from=="Dive" && end==1) return false;
            // A moving rise pushes straight into the first stride once the
            // hand has let go. Don't stand still on a translating root.
            if (active && start<=.26f && end<start && GaitSpeed(next)>0) return false;
            if (!active)
            {
                // A short step to/from a working pose already has its own
                // contact. Never play the upright lead-in on a kneeling body.
                if (!resume && Mathf.Max(start,end)<1 && (TaskPose(next) || TaskPose(from) ||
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
            f.Depth=NextLevel(f,pose,style,start,end,dt,next=="KneelAim");
            f.Clip.normalizedTime=f.ClipName=="Lower" ? f.Depth : 1-f.Depth;
            return true;
        }

        static float NextLevel(Figure f,in Motion pose,BearingStyle style,float start,float end,float dt,bool kneel)
        {
            float seconds=(end>start ? .825f : .906f)+.066f*style.Load+.046f*f.Phase;
            if (pose.Health is Condition.Exhausted or Condition.Injured) seconds+=.132f;
            seconds*=Mathf.Lerp(1,.71f,Mathf.Min(1,pose.Speed*.64f));
            // Finish the palm push early enough to settle on the knee before the gesture.
            if (kneel && start>KneeDepth) seconds*=.58f;
            return Mathf.MoveTowards(start,end,dt/seconds);
        }

        internal static float StanceTime(string name,bool right) => name switch
        {
            "Run"=>.34f, "Sprint"=>.27f, "Scramble"=>.32f, "CrouchWalk"=>.61f,
            "Carry"=>.63f, "Drag"=>.64f, "Limp"=>right ? .508f : .692f,
            _=>.58f
        };

        static bool FreeStride(string take) => take is "Walk" or "Run" or "Sprint" or "Scramble" or "CrouchWalk" or "Limp";
        static bool RestFeet(string take) => take is "Stand" or "Signal" or "Aim" or "Crouch" or "KneelAim";

        // In Art/rig.py the hips pass over the supporting leg 46% of
        // the way through stance. This point comes much earlier in a run.
        // The limp has uneven foot contacts but its pelvis uses their mean.
        static float Midstance(string gait) => .46f*(gait=="Limp" ? .6f : StanceTime(gait,false));
        internal static float MatchStride(string from,string to,float phase)
        {
            phase=Mathf.Repeat(phase,1);
            if (!FreeStride(from) || !FreeStride(to)) return phase;
            return Mathf.Repeat(phase+Midstance(to)-Midstance(from),1);
        }

        internal static float WeightSide(string gait,float phase) =>
            Mathf.Cos((phase-Midstance(gait))*(2*Mathf.PI));

        // Art/rig.py legs: the front boot is the named left on either rig.
        // Its stagger rotates with the planted sole, independently of the hips.
        internal static Vector3 PivotShift(int supportSide,bool front,float supportYaw,float swing,float rate)
        {
            float turn=Mathf.SmoothStep(0,1,Mathf.Abs(rate)/180);
            float transfer=supportSide==0 ? 0 : Stroke(swing,0,.34f,.58f,1);
            var boot=new Vector3(.157f*supportSide,0,front ? -.139f : .139f);
            var shift=Quaternion.AngleAxis(supportYaw,Vector3.up)*boot*(transfer*(.26f+.13f*turn));
            shift.y=-.05f*turn-.018f*transfer;
            return shift;
        }

        // Art/rig.py step: a low swinging boot can skim the dirt. Pin by
        // phase too, from heel strike through the flat sole to toe-off.
        static float SoleLoad(float t,float stance)
        {
            // A running heel arrives before the sole is flat. Take up the
            // horizontal slack during that roll, including across phase zero.
            if (stance<.5f)
            {
                if (t>.5f) t-=1;
                return Mathf.SmoothStep(0,1,Mathf.Min(1+t/.05f,(stance-t)/(.39f*stance)));
            }
            float v=t/stance;
            return Mathf.SmoothStep(0,1,Mathf.Min((v-.07f)/.16f,(1-v)/.39f));
        }

        // The short baked running clips can flatten the last part of
        // recovery, particularly on an uphill stride. Keep the heel clear
        // through extension and let it ease down to the terrain at contact.
        static float Recovery(float t,float stance) => stance<.5f ?
            .085f*Stroke(t,.68f,.81f,.87f,1) : 0;

        // Only the choice of take has inertia. The feet cover the distance
        // actually shown this frame, even across a simulation tick boundary.
        internal struct StepDrive
        {
            public float Speed, Gait;
            public Vector2 Push, Bend;
            public float Curve;
            Vector2 momentum;

            public void Sample(Vector2 travel,Vector2 initial,float load,float dt,bool continuous)
            {
                if (!continuous)
                {
                    momentum=initial;
                    Speed=Gait=initial.magnitude;
                    Push=Bend=Vector2.zero;
                    Curve=0;
                    return;
                }
                if (dt<=0) return;
                var velocity=Vector2.ClampMagnitude(travel/dt,7);
                Speed=velocity.magnitude;
                Gait=Mathf.MoveTowards(Gait,Speed,13*dt);
                momentum=Vector2.Lerp(momentum,velocity,1-Mathf.Exp(-dt*(8-3*load)));
                Push=Vector2.Lerp(Push,Vector2.ClampMagnitude(velocity-momentum,2.25f),1-Mathf.Exp(-22*dt));
                // Only the part of acceleration across the path banks the
                // body. A change of gaze or a straight stop contributes none.
                Bend=Vector2.zero;
                Curve=0;
                if (Speed>1.2f)
                {
                    var forward=velocity/Speed;
                    var across=Push-forward*Vector2.Dot(Push,forward);
                    // Ignore interpolation noise on straight paths. That
                    // also keeps distant walkers off the full leg solver.
                    if (across.sqrMagnitude>.0009f)
                    {
                        float strength=across.magnitude;
                        Curve=Mathf.InverseLerp(.03f,1,strength)*Mathf.InverseLerp(1.2f,4,Speed);
                        Bend=across*(Curve/strength);
                    }
                }
            }
        }

        // Finish the swing into the incoming stance. Only once that foot
        // has accepted the weight can the old support step in beside it.
        internal struct Gather
        {
            public bool Active;
            bool holdRight;
            float elapsed, duration, land, follow;
            public int Planted => land<1 ? 0 : holdRight ? -1 : 1;
            public float Transfer => (holdRight ? 1 : -1)*(Mathf.Sin(land*Mathf.PI)-Mathf.Sin(follow*Mathf.PI));

            public void Begin(string gait,float phase,bool kneel,float seconds)
            {
                // The rear knee goes down first on the way into a crouch.
                holdRight=!kneel && Mathf.Repeat(phase-.5f*StanceTime(gait,false)+.25f,1)>=.5f;
                Active=true;
                duration=seconds;
                elapsed=land=follow=0;
            }

            public Beat Advance(float load,float dt)
            {
                if (!Active || dt<=0) return Beat.None;
                float first=land,second=follow;
                elapsed+=dt;
                land=Mathf.SmoothStep(0,1,elapsed/duration);
                follow=Mathf.SmoothStep(0,1,(elapsed-duration)/(.164f+.06f*load));
                if (follow>=1) Active=false;
                return PlantBeat(first,land,!holdRight) | PlantBeat(second,follow,holdRight);
            }

            public void Place(bool right,float scale,Vector3 start,Quaternion facing,ref Vector3 goal,ref Quaternion rotation)
            {
                float u=right==holdRight ? follow : land;
                // A running halt can arrive in flight. Catch the weight
                // vertically even while the horizontal anchor is held.
                if (right==holdRight) start.y=Mathf.Lerp(start.y,goal.y,land);
                float span=Mathf.Min(1,(goal-start).magnitude/(.16f*scale));
                goal=Vector3.Lerp(start,goal,u);
                goal.y+=.064f*scale*span*Mathf.Sin(u*Mathf.PI);
                rotation=Quaternion.Slerp(facing,rotation,u);
            }
        }

        const float MaxStepSquared=1.44f;

        // The drag take walks backwards along the sampled path.
        static Vector2 BodyFacing(in Motion pose) => pose.Dragging ? -pose.Facing : pose.DisplayFacing;
        static bool Fallen(in Motion pose) => pose.Dead || pose.Health==Condition.Unable ||
            pose.Pose==Duty.Evacuated || pose.Diving && pose.Blast.Push>0;
        static bool GuardWound(in Motion pose) => pose.Health==Condition.Injured && !pose.Ducked &&
            !pose.Helping && !pose.Throwing && !pose.Aiming && !pose.Diving &&
            pose.Pose is not (Duty.Working or Duty.Carrying or Duty.Assisting or Duty.Evacuated);
        static float VerticalTravel(bool continuous,float dt,float speed) =>
            continuous ? dt*(2.1f+speed*.68f) : float.PositiveInfinity;

        // Keep turning the same way through the 180 degree seam at every zoom.
        static float TurnError(Vector3 facing,Vector3 desired,float rate,float seed)
        {
            float error=Vector3.SignedAngle(facing,desired,Vector3.up);
            if (Mathf.Abs(error)>171)
            {
                float sign=Mathf.Abs(rate)>12 ? Mathf.Sign(rate) : seed<.5f ? -1 : 1;
                if (error*sign<0) error+=360*sign;
            }
            return error;
        }

        // A planted figure can look across the forearms without sweeping the
        // boots over the ground. Turn the pelvis only for the excess angle.
        const float ProneArc=20, ProneTurnRate=104;
        static float ProneTurn(float error,ref float rate,float dt)
        {
            float excess=Mathf.MoveTowards(error,0,ProneArc);
            if (excess!=0) return Mathf.SmoothDamp(0,excess,ref rate,.24f,ProneTurnRate,dt);
            rate=0;
            return 0;
        }

        // Keep the rig's last sample intact for paused zoom reversals. Only
        // consecutive displayed samples can carry a step through overview.
        struct DistantMotion
        {
            public int NextPass;
            public Vector2 Position;
            public Vector2 TiltPoint;
            public int TiltCuts;
            public Quaternion Tilt;
            public float Clock, Cycle, Level, Sway, TurnRate;
            public float? CrawlTravel;
            public bool Resting, Changing;
            public bool Follows(int pass,float phase,float dt,Vector2 point) =>
                NextPass==pass && phase>=Clock && phase-Clock<=dt+Skirmish.Step &&
                (point-Position).sqrMagnitude<MaxStepSquared;
        }

        Matrix4x4 DistantPose(Figure f,in Motion pose,float floor,float phase,float dt)
        {
            const float crouch=.72f, prone=.17f;
            ref var last=ref f.Distant;
            if (f.Placed)
            {
                last.NextPass=wearPass;
                last.Clock=f.PosedPhase;
                last.Position=f.Point;
                last.Resting=f.ClipName=="Prone" && !f.Hit.Fallen && f.Hit.Contact==0;
                last.CrawlTravel=f.ClipName=="Crawl" ? 0f : null;
                last.Cycle=last.CrawlTravel.HasValue ? f.Clip.normalizedTime :
                    FreeStride(f.ClipName) ? f.Clip.normalizedTime-Midstance(f.ClipName) : f.Phase;
                last.TurnRate=f.Feet.Rate;
                last.Changing=LevelTake(f.ClipName);
                last.Level=last.Changing ? f.Depth : Mathf.Lerp(Mathf.Min(KneeDepth,Depth(f.ClipName)),1,f.Flat);
                last.Sway=f.Striding && !last.Changing && f.Flat==0 ? 1 : 0;
            }
            bool continuous=last.Follows(wearPass,phase,dt,pose.Position);
            bool fallen=Fallen(pose);
            if (fallen || f.Hit.Fallen) ObserveFall(f,pose,fallen,dt,continuous);
            bool low=fallen || pose.Stance==Stance.Prone || pose.Diving;
            bool supported=pose.Stance==Stance.Prone && !fallen && !pose.Diving && !pose.Throwing && pose.Pose!=Duty.Carrying;
            last.Resting&=continuous && supported && !pose.Aiming && pose.Speed==0;
            if (!continuous || dt>0)
            {
                if (!continuous) last.CrawlTravel=null;
                bool moving=pose.Speed>(last.CrawlTravel.HasValue ? .12f : .24f) || SlowCrawl(pose,pose.Speed);
                if (!supported || continuous && last.Level<1 || !moving) last.CrawlTravel=null;
                else if (!last.CrawlTravel.HasValue)
                {
                    last.Cycle=f.Person.PushOff("Crawl",f.Phase);
                    last.CrawlTravel=0;
                }
            }
            var point=pose.Position;
            var room=pose.Building>=0 ? game.Structures[pose.Building] : null;
            bool window=PlaceAtPost(f,pose,room,fallen,continuous,phase,dt,ref point);
            if (room is { CanAdapt:true } && pose.Post<0 && !low)
            {
                var steps=new StepRun(game.Map,room,point,pose.Storey);
                if (steps.Along!=Vector2.zero) floor=steps.Height;
            }
            float travel=VerticalTravel(continuous,dt,pose.Speed);
            // A close-up landing owns its saved contact patch through a zoom change.
            var surface=fallen ? contactPlane : (f.Fall?.Surface ?? contactPlane);
            if (room==null && f.SampleWeight>0)
                floor=surface.WalkHeight(game.Map,point.World(floor),f.SampleWeight,f.DisplayPoint.y,travel,land.Trenches);
            else floor=Mathf.MoveTowards(f.DisplayPoint.y,floor,travel);
            f.DisplayPoint=point.World(floor);

            var forward=BodyFacing(pose);
            if (pose.ActionFacing.sqrMagnitude>.5f && (pose.Throwing || pose.Aiming && pose.Speed<.22f))
                forward=pose.ActionFacing;
            bool peeking=Skirmish.Peeking(pose,!pose.Indoors && f.SampleWeight>1.09f,pose.Speed>.22f);
            bool resting=pose.Speed<=.22f && !pose.Aiming && (pose.Vigil==Vigil.Resting || pose.Health==Condition.Exhausted ||
                pose.Pose is Duty.Resting or Duty.Recovering or Duty.SeekingShelter);
            float level=low ? 1 : window ? KneeDepth*(1-f.Standing) : peeking ? 0 :
                pose.Low || pose.Indoors || pose.Stance==Stance.Crouch || resting || pose.Pose==Duty.Working ? KneeDepth : 0;
            // The post already blends its height, including across a paused zoom.
            if (window) last.Level=level;
            float sway=low ? 0 : Mathf.InverseLerp(.12f,1.36f,pose.Speed);
            if (!continuous)
            {
                if (!fallen) f.Bearing=forward.sqrMagnitude>.001f ? Quaternion.LookRotation(-forward.World(0)) : Quaternion.identity;
                last.TurnRate=0;
                last.Cycle=f.Phase;
                last.Level=level;
                last.Changing=false;
                last.Sway=sway;
            }
            else if (dt>0)
            {
                var facing=f.Bearing*Vector3.back;
                var desired=forward.World(0);
                if (!fallen && forward.sqrMagnitude>.001f && (facing-desired).sqrMagnitude>.000003f)
                {
                    float error=TurnError(facing,desired,last.TurnRate,f.Phase);
                    float turn=supported && !last.CrawlTravel.HasValue ?
                        ProneTurn(error,ref last.TurnRate,dt) :
                        Mathf.SmoothDamp(0,error,ref last.TurnRate,.15f,low ? ProneTurnRate : 300,dt);
                    f.Bearing=(Quaternion.AngleAxis(turn,Vector3.up)*f.Bearing).normalized;
                }
                else last.TurnRate=0;
                // Carry the same reversible descent across the mesh swap.
                // Only the depth is needed here, never a hidden rig sample.
                if ((last.Changing || supported || last.Level>KneeDepth) && last.Level!=level &&
                    !fallen && !pose.Diving && !pose.Throwing && !window && pose.Pose!=Duty.Carrying)
                {
                    var style=BearingStyle.For(f.ModelRole,f.Person,pose.Temper);
                    last.Level=NextLevel(f,pose,style,last.Level,level,dt,pose.Aiming && level==KneeDepth);
                    last.Changing=last.Level!=level;
                }
                else
                {
                    last.Level=Mathf.MoveTowards(last.Level,level,dt*(fallen ? 1.9f : 1.14f)/(1-prone));
                    last.Changing=false;
                }
                last.Sway=Mathf.MoveTowards(last.Sway,sway,dt*6);
                // A crawl can begin before the rig is bound. Convert the
                // distance with the actual clip length only on re-entry.
                if (last.CrawlTravel.HasValue || last.Sway>0)
                {
                    float distance=Vector2.Distance(pose.Position,last.Position);
                    if (last.CrawlTravel.HasValue) last.CrawlTravel+=distance;
                    else last.Cycle=Mathf.Repeat(last.Cycle+distance/(2*StepLength(pose,low,f.Stature)),1);
                }
            }
            last.Clock=phase;
            last.NextPass=wearPass+1;
            last.Position=pose.Position;
            var bearing=f.Bearing;
            var draw=f.DisplayPoint;
            ref var hit=ref f.Hit;
            if (fallen && hit.Lift>0)
            {
                // The instanced mesh has no bones. Use the same flight clock
                // and cleared lane, without advancing an invisible skeleton.
                float age=(game.Ticks-hit.FallTick+tickFraction)*Skirmish.Step;
                hit.Asleep|=!continuous || age>=hit.Duration;
                if (hit.Asleep)
                {
                    last.Level=1;
                    draw+=hit.Away*hit.Overrun;
                }
                else
                {
                    float t=Mathf.Clamp01(age/hit.Duration);
                    float from=hit.PendingFromProne==true ? 1 : hit.Low ? KneeDepth : 0;
                    last.Level=Mathf.Lerp(from,1,Mathf.SmoothStep(0,1,t));
                    draw=hit.Start+hit.Drift(t);
                    draw.y=Mathf.Lerp(hit.Start.y,floor,t)+hit.Lift*hit.Duration*t*(1-t);
                    bearing*=Quaternion.AngleAxis(hit.Roll(t),Vector3.forward);
                }
            }
            float down=Mathf.InverseLerp(KneeDepth,1,last.Level);
            float stature=Mathf.Lerp(Mathf.Lerp(1,crouch,last.Level/KneeDepth),prone,down);
            if (down>0 && room==null)
            {
                // Use the sampled bearing plane on the handoff, then follow
                // the same board-capped triangles as the detailed contacts.
                var tilt=f.GroundTilt;
                if (tilt.w==0 || f.Hit.TerrainStamp!=game.Map.Cuts.Count || !f.Hit.TerrainPoint.Equals(point))
                {
                    // Fallen figures share a scratch surface. Keep their slope off the close rig.
                    if (last.Tilt.w==0 || last.TiltCuts!=game.Map.Cuts.Count || !last.TiltPoint.Equals(point))
                    {
                        surface.Sample(game.Map,f.DisplayPoint,false,f.SampleWeight,true);
                        last.Tilt=Quaternion.RotateTowards(Quaternion.identity,
                            Quaternion.FromToRotation(Vector3.up,surface.Normal(f.DisplayPoint,.64f)),23);
                        last.TiltPoint=point;
                        last.TiltCuts=game.Map.Cuts.Count;
                    }
                    tilt=last.Tilt;
                }
                bearing=Quaternion.Slerp(Quaternion.identity,tilt,down)*bearing;
            }
            if (last.Sway>0)
            {
                // One weight transfer per stride, one compression per footfall.
                float side=Mathf.Cos(last.Cycle*(2*Mathf.PI));
                bearing*=Quaternion.AngleAxis(1.35f*side*last.Sway,Vector3.forward);
                stature+=.021f*(1-2*side*side)*last.Sway;
            }
            Debug.Assert(stature>0 && float.IsFinite(stature) && float.IsFinite(f.DisplayPoint.y));
            if (GuardWound(pose))
            {
                float load=.5f-.5f*Mathf.Cos(last.Cycle*2*Mathf.PI)*last.Sway;
                bearing*=Quaternion.Euler(-13*(1-down),0,Mathf.Sign(f.Person.Bias)*(7+7*load));
            }
            if (pose.Health==Condition.Unable && !pose.BeingDragged)
                stature+=down*(.085f+.041f*Mathf.Sin(phase*2.4f+f.Phase*6));
            var matrix=Matrix4x4.TRS(draw,bearing,new Vector3(f.Person.Width,stature,1.13f)*f.Stature);
            if (down>0)
            {
                // Pivot at the mesh's .94 m hip. The two landing clips in Art/rig.py face opposite ways.
                bool onBack=fallen && !f.Hit.FaceDown;
                Vector4 back=bearing*Vector3.forward*(f.Stature*down);
                float reach=onBack ? 1-prone : prone-1;
                matrix.SetColumn(1,matrix.GetColumn(1)+back*reach);
                matrix.SetColumn(3,matrix.GetColumn(3)+back*((onBack ? -.15f : .23f)-.94f*reach));
            }
            // At full contact the spine must extend farther along the ground than it rises.
            Debug.Assert(down<1 || matrix.MultiplyVector(Vector3.up).Ground().sqrMagnitude>matrix.m11*matrix.m11);
            return matrix;
        }

        // Travel, pelvis heading and attention are independent. Only use
        // consecutive visible positions; never read a route or a target here.
        struct Footwork
        {
            public Vector3 Course, Shift;
            public float Rate, Lead;
            public float TurnStep => delta;
            public float LookAhead { get; private set; }
            public StepDrive Drive;
            public Gather Stop;
            public Vector3? PausedPalm;
            public bool Continuous, Frozen;
            bool plantThrow;
            float delta, remaining, redirect, strideWeight;
            Vector3 pivotShift;
            Vector2 leadTime, flare, soleLoad, recovery;
            float leftYaw, rightYaw, startYaw, endYaw, swing, lift, leftSide, load, launch;
            int freeFoot, pushFoot;
            public bool Steering => strideWeight>.0001f;
            public bool Pivoting => freeFoot!=0 || leftYaw!=0 || rightYaw!=0;
            public bool Turning => strideWeight>.025f || freeFoot!=0 || Pivoting && Mathf.Abs(Rate)>12;
            // Like pushFoot, keep the named boot through changes of level.
            // Only a displacement in model space needs the rig's handedness.
            public bool Swinging(bool right) => freeFoot==(right ? 1 : -1);
            public float SoleRoll(Figure f) =>
                1-.78f*strideWeight*(1-Vector3.Dot(Course,f.Bearing*Vector3.back));
            public float SolePin(bool right) => soleLoad[right ? 1 : 0];
            public float RecoveryHeight(bool right) => recovery[right ? 1 : 0];

            public void Face(Figure f,in Motion pose,Vector2 forward,BearingStyle style,float phase,float dt,bool returning)
            {
                // Animate restores placement for a paused pan. Remember the
                // hand before the new zoom can discard the contact solver.
                if (f.Placed && dt<=0)
                {
                    if (f.PosedPhase!=phase || f.Point!=pose.Position) PausedPalm=null;
                    else if (!Frozen) PausedPalm=f.Contact.PalmAnchor;
                    Frozen=true;
                    return;
                }
                var travel=pose.Position-f.Point;
                bool seen=f.Placed && f.RejoinOffset==Vector2.zero && travel.sqrMagnitude<MaxStepSquared &&
                    f.Action.Frame==Time.frameCount-1;
                if (!seen)
                {
                    float lead=Lead;
                    this=default;
                    if (returning)
                    {
                        Rate=f.Distant.TurnRate;
                        if (f.Distant.Resting) Lead=lead;
                    }
                    else f.Distant=default;
                }
                Frozen=false;
                Continuous=seen;
                load=style.Load+(pose.Health==Condition.Exhausted ? .36f : 0);
                var velocity=returning && pose.Stance==Stance.Prone && f.Distant.CrawlTravel.HasValue && dt>0 ?
                    (pose.Position-f.Distant.Position)/dt : pose.Facing*pose.Speed;
                Drive.Sample(travel,velocity,load,dt,seen);
                var facing=f.Bearing*Vector3.back;
                var desired=forward.sqrMagnitude>.001f ? forward.World(0).normalized : facing;
                // Keep the last path through braking. A new standing facing
                // is not the direction of the step still being completed.
                if (Course.sqrMagnitude<.5f) Course=pose.Facing.sqrMagnitude>.5f ? pose.Facing.World(0) : desired;
                if (seen && Drive.Speed>.1f && travel.sqrMagnitude>.0000001f)
                    Course=travel.normalized.World(0);
                bool leaving=pose.Pose==Duty.SeekingShelter && Drive.Speed>.22f && pose.ActionUntil==0;
                if (leaving) desired=Course;
                // Follow the shove while the body is actually sliding. Keep
                // the planted heading when a wall arrested the motion.
                if (seen && pose.Diving && Vector2.Dot(travel,pose.ImpactDirection)>.0001f)
                    desired=pose.ImpactDirection.World(0);
                if (pose.ActionUntil!=0 && pose.Pose is not (Duty.Carrying or Duty.Assisting) &&
                    f.ActionFacing.sqrMagnitude>.5f)
                {
                    var look=f.ActionFacing.World(0);
                    float arc=Vector3.SignedAngle(desired,look,Vector3.up);
                    // Let the shoulders take small differences. Blend through
                    // the side step into a full back step at the 180° seam.
                    float limit=pose.Throwing ? 0 : Mathf.Lerp(43,ProneArc,f.Flat);
                    float twist=Mathf.Clamp(arc,-limit,limit)*(1-Mathf.SmoothStep(0,1,(Mathf.Abs(arc)-93)/73));
                    desired=Quaternion.AngleAxis(-twist,Vector3.up)*look;
                }
                if (!f.Placed && !returning)
                {
                    f.Bearing=Quaternion.LookRotation(-desired);
                    facing=desired;
                }
                float error=TurnError(facing,desired,Rate,f.Phase);
                float cap=pose.Pose==Duty.Carrying ? 207 : 318-44*load;
                cap=Mathf.Lerp(cap,ProneTurnRate,f.Flat);
                bool throwing=pose.Throwing && !pose.Indoors && !f.WindowBlend && !f.Hit.Active &&
                    pose.Stance!=Stance.Prone && f.Flat==0;
                plantThrow=throwing && Drive.Speed<=.12f;
                if (pose.Diving) cap=540;
                else if (LevelTake(f.ClipName)) cap=96-83*Envelope(f.Depth,.58f,1);
                else if (throwing) cap=485-35*load;
                else if (leaving) cap=Mathf.Lerp(468,ProneTurnRate,f.Flat);
                else if (pose.Stance==Stance.Crouch) cap*=.76f;
                bool still=Drive.Speed<=.12f && !pose.Diving && !pose.Throwing &&
                    !(pose.Stance==Stance.Prone && SlowCrawl(pose,Drive.Speed));
                // A final centimetre of steering is not a cue for a whole
                // body turn. Finish loading the foot, knee or palm first.
                bool planted=still && pose.Stance==Stance.Prone && Propped(f.ClipName);
                bool brace=LevelTake(f.ClipName) && (still || f.Depth>KneeDepth && !pose.Diving) ||
                    still && !pose.Aiming && !planted && (f.Striding || Stop.Active || pose.Stance==Stance.Prone || f.Flat>0);
                if (still && !pose.Aiming) cap=Mathf.Min(cap,211-37*load+21*style.Drive);
                if (f.Placed || returning && dt>0)
                {
                    if (brace || Mathf.Abs(error)<(still && !pose.Aiming ? 7 : .09f) && Mathf.Abs(Rate)<1)
                        delta=Rate=0;
                    else
                    {
                        // On a running bend the pelvis follows the path
                        // sooner so the legs do not have to step sideways.
                        float chase=Mathf.InverseLerp(1.6f,4.5f,Drive.Speed)*Mathf.InverseLerp(.7f,1,Vector3.Dot(Course,desired));
                        float response=throwing ? .09f : .168f+.034f*load+.066f*f.Flat-.074f*chase;
                        delta=planted ? ProneTurn(error,ref Rate,dt) : Mathf.SmoothDamp(0,error,ref Rate,response,cap,dt);
                        // Don't drag a loaded sole past the hip's twist limit
                        // while the other foot is still crossing the arc.
                        if (plantThrow || still && !f.WindowBlend && RestFeet(f.ClipName))
                            delta=Mathf.Clamp(delta,Mathf.Max(leftYaw,rightYaw)-55,Mathf.Min(leftYaw,rightYaw)+55);
                        f.Bearing=Quaternion.LookRotation(-(Quaternion.AngleAxis(delta,Vector3.up)*facing));
                    }
                }
                remaining=error-delta;
                // Leave room for the authored shoulder twist inside the trunk limit.
                // Only the ordinary pivot delta should wind up the planted boots.
                if (f.Releasing)
                {
                    float excess=Mathf.MoveTowards(remaining,0,ProneArc);
                    if (excess!=0)
                    {
                        f.Bearing=Quaternion.AngleAxis(excess,Vector3.up)*f.Bearing;
                        remaining-=excess;
                        Rate=0;
                    }
                }
                float anticipate=Rate*.09f*Drive.Curve;
                LookAhead=remaining*.92f+anticipate;
                Lead=Mathf.Lerp(Lead,Mathf.Clamp(remaining*.72f+anticipate,-35,35),1-Mathf.Exp(-20*dt));

                // Warp only when the actual path diverges from the authored
                // stride. Forward motion keeps the original heel and toe arcs.
                float dot=Vector3.Dot(Course,f.Bearing*(pose.Dragging ? Vector3.forward : Vector3.back));
                float across=Mathf.SmoothStep(0,1,(.988f-dot)*3);
                float turning=Mathf.SmoothStep(0,1,(Mathf.Abs(Rate)-42)/184);
                // Preserve the last direction until the outgoing step has
                // faded, especially when coming to rest from a back step.
                if (Drive.Speed>.1f || !Steering)
                {
                    float shortStep=Mathf.SmoothStep(0,1,(.94f-Drive.Speed)*2);
                    float weight=Drive.Speed>.1f ? Mathf.Max(shortStep,Mathf.Max(across,turning)) : 0;
                    redirect=f.Placed ? Mathf.MoveTowards(redirect,weight,dt*8) : weight;
                }
            }

            public float Cadence(Figure f,float pace)
            {
                if (redirect<=0 || pace<=0 || f.ClipName is "Crawl" or "Drag" or "Carry") return pace;
                float cycles=Mathf.Max(f.Speed/(.81f*f.Stature),Mathf.Abs(Rate)/174);
                return Mathf.Lerp(pace,Mathf.Max(pace,Mathf.Clamp(cycles,.72f,2.18f)*f.Clip.length),redirect);
            }

            public float Launch(Figure f,string take)
            {
                float phase=f.Person.PushOff(take,f.Phase);
                if (!Continuous || !RestFeet(f.ClipName) || !FreeStride(take)) return phase;
                // Push from the flat front boot when rising. For a side
                // step leave the opening leg free; backwards, reverse the
                // stagger. Limp always keeps its authored support.
                if (take!="Limp")
                {
                    float across=leftSide*Vector3.Dot(Course,f.Bearing*Vector3.right);
                    if (Depth(f.ClipName)==KneeDepth) phase=.08f;
                    else if (freeFoot!=0 && leftSide!=0)
                    {
                        // An order can arrive with one foot already off the
                        // ground. Finish that step on the same support.
                        bool rightPlanted=Swinging(false);
                        phase=(rightPlanted ? .5f : 0)+Midstance(take);
                    }
                    else if (Mathf.Abs(across)>.62f) phase=(across>0 ? .5f : 0)+Midstance(take);
                    else if (Vector3.Dot(Course,f.Bearing*Vector3.back)<0) phase=Mathf.Repeat(phase+.5f,1);
                }
                pushFoot=phase<.5f ? -1 : 1;
                return phase;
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
                    soleLoad[i]+=SoleLoad(t,stance)*weight;
                    recovery[i]+=Recovery(t,stance)*weight;
                }
            }

            // At rest the free foot opens into the turn, then the loaded foot
            // catches up. Subtract pelvis rotation from both world anchors,
            // including the ends of an in-flight step if the order changes.
            Beat Pivot(float dt,bool kneeling)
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
                    if (Mathf.Max(left,right)<11 || Mathf.Abs(lag)<11 && Mathf.Abs(Rate)<58) return Beat.None;
                    bool openLeft=(remaining-lag)*leftSide<0;
                    freeFoot=(Mathf.Abs(left-right)<.5f ? openLeft : left>right) ? -1 : 1;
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
                float before=swing;
                swing=Mathf.Min(1,swing+dt*(Mathf.Lerp(4.35f,5.8f,Mathf.Abs(Rate)/300)-.62f*load));
                // Load the opposite hip before the boot opens. A turn can
                // still be redirected while lifting, not during touchdown.
                if (swing<.48f)
                    endYaw=Mathf.MoveTowards(endYaw,Mathf.Clamp(remaining,startYaw-82,startYaw+82),dt*134);
                float yaw=Mathf.SmoothStep(startYaw,endYaw,(swing-.1f)/.8f);
                if (freeFoot<0) leftYaw=yaw;
                else rightYaw=yaw;
                leftYaw=Mathf.Clamp(leftYaw,-55,55);
                rightYaw=Mathf.Clamp(rightYaw,-55,55);
                float effort=Mathf.Lerp(.48f,1,Mathf.InverseLerp(10,78,Mathf.Abs(endYaw-startYaw)));
                lift=effort*Stroke(swing,.09f,.49f,.5f,.93f);
                // A small swivel on the sole is silent.
                var contact=leftSide==0 || Mathf.Abs(endYaw-startYaw)<12 ? Beat.None :
                    PlantBeat(before,swing,freeFoot>0);
                if (swing>=1) freeFoot=0;
                return contact;
            }

            public void Balance(Figure f,float detail,float dt)
            {
                Shift=Vector3.zero;
                strideWeight=launch=0;
                if (f.Hit.Fallen || f.Hit.Contact>0 || f.Flat>0)
                {
                    pivotShift=default;
                    leftYaw=rightYaw=lift=0;
                    freeFoot=pushFoot=0;
                    Stop=default;
                    return;
                }
                bool kneeling=f.ClipName is "Crouch" or "KneelAim";
                bool throwing=plantThrow && f.ClipName=="Throw";
                bool parked=!f.WindowBlend && (RestFeet(f.ClipName) || throwing);
                var landing=Beat.None;
                if (!parked || !Continuous) Stop=default;
                else
                {
                    landing=Stop.Advance(load,dt);
                    if (kneeling && (landing&Beat.Right)!=0) landing=(landing&~Beat.Right)|Beat.Knee;
                }
                if (pushFoot!=0)
                {
                    float weight=FreeStride(f.ClipName) ? f.Clip.weight : 1;
                    if (weight>=1) pushFoot=0;
                    else launch=detail*Mathf.Sin(weight*Mathf.PI);
                }
                if (dt>0) pivotShift=Vector3.MoveTowards(pivotShift,Vector3.zero,dt*.82f);
                // Both skinned meshes need the same step direction. Leave the
                // fine weight shifts and slope contacts to the close rig.
                // On a bend, aim the next footprint along the path before
                // the hips catch up. Keep the runner's full stride length.
                float steer=Mathf.Max(redirect,Drive.Curve*.77f);
                if (detail<=0 && steer==0 && !Pivoting && Mathf.Abs(Rate)<32) return;
                if (steer>0 && !Stop.Active)
                {
                    leadTime=flare=soleLoad=recovery=Vector2.zero;
                    f.Blend.Strides(f);
                    if (Steering)
                    {
                        leadTime/=strideWeight;
                        flare/=strideWeight;
                        soleLoad/=strideWeight;
                        Shift=Vector3.down*(.052f*f.Stature*strideWeight*redirect*detail);
                        strideWeight*=steer;
                    }
                }
                if (detail>0 && (parked || FreeStride(f.ClipName)))
                {
                    // Let the hips lag a push and carry through the brake.
                    // Place subtracts this same displacement from the boots.
                    var push=Drive.Push.World(0);
                    var sink=Vector3.down*(push.magnitude*(.016f+.007f*load));
                    var bank=Drive.Bend.World(0)*.039f;
                    Shift+=(sink-.024f*push+bank)*(detail*f.Stature*(kneeling ? .26f : 1));
                    if (!parked) Shift+=pivotShift*(detail*f.Stature);
                    if (Stop.Active || launch>0)
                    {
                        float cross=Stop.Active ? Stop.Transfer : pushFoot*launch;
                        Shift+=f.Bearing*new Vector3(-leftSide*.045f*cross,-.043f*Mathf.Abs(cross),0)*
                            (detail*f.Stature*(kneeling ? .36f : 1));
                    }
                }
                if (f.Placed && parked && !Stop.Active)
                {
                    if (dt>0) landing|=Pivot(throwing ? dt*1.42f : dt,kneeling);
                    if (!kneeling && detail>0 && (freeFoot!=0 || Rate!=0))
                    {
                        int support=(int)(freeFoot*leftSide);
                        bool front=freeFoot>0;
                        if (dt>0) pivotShift=f.Bearing*PivotShift(support,front,front ? leftYaw : rightYaw,swing,Rate);
                        Shift+=pivotShift*(f.Stature*detail);
                    }
                }
                else if (Stop.Active && !kneeling && Stop.Planted!=0 && dt>0)
                {
                    // Aim can turn the hips during the catch. Keep the first
                    // landing fixed as the trailing boot steps in, then let
                    // Pivot continue from the same world heading.
                    if (Stop.Planted<0) leftYaw-=delta;
                    else rightYaw-=delta;
                }
                else if (Pivoting)
                {
                    // An order can interrupt a step before the sole comes down.
                    // Lower lifts the front boot first (.0-.147), the rear
                    // one at .097. Rise unloads them in the opposite order.
                    float left=dt*361,right=left;
                    if (LevelTake(f.ClipName))
                    {
                        bool rising=f.ClipName=="Rise";
                        left=rising && f.Depth>.147f ? 0 : dt*720;
                        right=!rising && f.Depth<.097f ? 0 : dt*560;
                    }
                    leftYaw=Mathf.MoveTowards(leftYaw,0,left);
                    rightYaw=Mathf.MoveTowards(rightYaw,0,right);
                    lift=Mathf.MoveTowards(lift,0,dt*8);
                    if (lift==0) freeFoot=0;
                }
                if (landing!=Beat.None && Continuous && detail>0 && f.Opacity>.5f) f.Action.Pending|=landing;
            }

            public bool Place(Figure f,bool right,float side,ref Vector3 goal,ref Quaternion rotation,Vector3 origin)
            {
                if (!right) leftSide=side;
                goal-=Shift;
                if (launch>0 && (right ? 1 : -1)!=pushFoot) goal.y+=.045f*launch*f.Stature;
                if (Pivoting)
                {
                    bool kneeling=f.ClipName is "Crouch" or "KneelAim" or "Rise";
                    float offset=right ? rightYaw : leftYaw;
                    var turn=Quaternion.AngleAxis(offset,Vector3.up);
                    goal=origin+turn*(goal-origin);
                    if (Swinging(right))
                        goal+=f.Bearing*new Vector3(side*.038f,kneeling ? .055f : .085f,0)*(lift*lift*f.Stature);
                    rotation=turn*rotation;
                }
                if (Steering)
                {
                    int i=right ? 1 : 0;
                    float lead=leadTime[i];
                    var yaw=Quaternion.AngleAxis(Mathf.Clamp(Rate*lead*.62f,-18,18),Vector3.up);
                    var lateralAxis=f.Bearing*Vector3.right;
                    var outside=lateralAxis*side;
                    var across=yaw*lateralAxis;
                    float lateral=Vector3.Dot(across,Course);
                    float width=.106f+.118f*Mathf.Abs(lateral)+.046f*flare[i];
                    var point=origin+Course*(f.Speed*lead)+
                        (across*width+yaw*(f.Bearing*Vector3.back)*(.078f*lateral))*(side*f.Stature);
                    // Keep each knee in its own lane through a tight reversal.
                    float span=Vector3.Dot(point-origin,outside);
                    point+=outside*(Mathf.Clamp(span,.091f*f.Stature,.37f*f.Stature)-span);
                    point.y=goal.y;
                    goal=Vector3.Lerp(goal,point,strideWeight);
                    // The opening foot turns out; the closing one stays
                    // closer to the line of the pelvis.
                    yaw*=Quaternion.AngleAxis(-lateral*(side*lateral>0 ? 14 : 4),Vector3.up);
                    rotation=Quaternion.Slerp(Quaternion.identity,yaw,strideWeight)*rotation;
                }
                return Pivoting || Steering || Stop.Active || launch>0;
            }
        }

        // Weight changes the follow-through, not the distance covered by a
        // stride. Look angles are relative to the animated head, in degrees.
        internal readonly struct BearingStyle
        {
            public readonly float Load, Sweep, Lift, Interval, Drive;
            public readonly Role Job;
            BearingStyle(float load,float sweep,float lift,float interval,float drive=0,Role job=Role.Line)
            {
                Load=load;
                Sweep=sweep;
                Lift=lift;
                Interval=interval;
                Drive=drive;
                Job=job;
            }

            public static BearingStyle For(Role role,Individual person,Disposition temper)
            {
                var style=Base(role);
                float pack=person.Load==FieldLoad.NoPack ? -.33f : person.Pack switch { 1=>-.14f, 2=>-.055f, 3=>.1f, 4=>.16f, 5=>.075f, _=>0 };
                float drive=temper switch
                {
                    Disposition.Impulsive=>.64f, Disposition.Resolute=>.32f,
                    Disposition.Careful=>-.56f, Disposition.Kind=>-.18f, _=>0
                };
                drive+=.58f*person.Drive;
                float interval=temper switch
                {
                    Disposition.Impulsive=>.68f, Disposition.Careful=>.8f,
                    Disposition.Resolute=>1.35f, Disposition.Steady=>1.16f, _=>1
                };
                return new BearingStyle(Mathf.Clamp01(style.Load+pack-(person.Load==FieldLoad.NoVest ? .12f : 0)-.065f*person.Drive),
                    style.Sweep*(1+.22f*person.Curiosity),style.Lift+3.5f*person.Bias,
                    style.Interval*interval*(1-.18f*person.Curiosity+.06f*person.Bias),drive,role);
            }

            static BearingStyle Base(Role role) => role switch
            {
                Role.Medic      => new BearingStyle(.37f,21,-15,3.9f),
                Role.Guard      => new BearingStyle(.86f,15,  1,6.1f),
                Role.AntiArmor  => new BearingStyle(1,   11, -3,5.5f),
                Role.Sniper     => new BearingStyle(.29f, 9,  2,7.8f),
                // Tube, baseplate and rounds: the heaviest loads on foot.
                Role.Mortar     => new BearingStyle(.94f,12, -6,5.8f),
                _               => new BearingStyle(.32f,17,  1,4.6f)
            };
        }

        // Angles are relative to the pelvis. Follow the gaze in world
        // space, but give the torso and the carried weight their own timing.
        internal struct TurnResponse
        {
            public float Gaze, Twist, Bank;
            public Vector2 Arms;
            float eyeSpeed, chestSpeed, armSpeed;
            MusclePair neck,trunk,shoulders;

            public void Advance(float ahead,float lead,float step,float load,float dt,float fatigue=0)
            {
                if (dt<=0) return;
                if (step==0 && Mathf.Abs(lead)<.01f && Mathf.Abs(ahead)<.01f &&
                    Mathf.Abs(Gaze)+Mathf.Abs(Twist)+Mathf.Abs(Bank)<.01f && Arms.sqrMagnitude<.0001f)
                {
                    this=default;
                    return;
                }
                var timing=new MuscleTiming(dt);
                float look=neck.Drive(ahead/60,timing);
                float effort=trunk.Drive(lead/35,timing);
                // Subtract the turn the feet actually completed. The pelvis
                // can wait for a foot to land even with a large requested yaw.
                // Let a new glance lead the loaded shoulders on a pivot.
                float response=.076f+.012f*fatigue+.04f*neck.Tension;
                Gaze=Mathf.SmoothDamp(Gaze-step,60*look,ref eyeSpeed,response,500,dt);
                float rate=Mathf.Clamp(step/(dt*180),-1,1);
                float target=35*effort*(.94f-.21f*load)-rate*(5+2*load);
                float previous=Twist;
                float resistance=.112f+.062f*load+.03f*fatigue+.055f*trunk.Tension;
                Twist=Mathf.SmoothDamp(Twist,target,ref chestSpeed,resistance,270,dt);
                float follow=1-Mathf.Exp(-dt*12);
                Bank=Mathf.Lerp(Bank,rate*(5.5f-1.5f*load),follow);
                // The arms give a little under the moving chest, then
                // recover as it slows. A look alone has no such impulse.
                float speed=(step+Twist-previous)/dt;
                float sweep=Mathf.InverseLerp(18,215,Mathf.Abs(speed));
                float drive=shoulders.Drive(Mathf.Sign(speed)*sweep,timing);
                float recovery=.115f+.056f*load+.026f*fatigue;
                Arms.x=Mathf.SmoothDamp(Arms.x,-Mathf.Abs(drive)*(5+3*load),ref armSpeed,recovery,95,dt);
                Arms.y=Mathf.Lerp(Arms.y,-drive*(7+3*load),follow);
            }
        }

        // Store velocity in world space. During each sample solve relative to
        // the moving attachment, then carry the mass's velocity into the next
        // step. Steady travel leaves no drag, even when the wearer sidesteps.
        struct LoadPoint
        {
            Vector3 lastPoint, velocity, lag;
            bool placed;

            public Vector3 Follow(Vector3 point,Vector3 travel,float rate,float dt,Vector3 impulse=default)
            {
                var delta=point-lastPoint;
                if (!placed || dt<0 || delta.sqrMagnitude>=MaxStepSquared)
                {
                    velocity=travel;
                    lag=default;
                    placed=dt>0;
                }
                else if (dt>0)
                {
                    var anchorVelocity=delta/dt;
                    var relative=(velocity+impulse-anchorVelocity)/rate;
                    Spring(ref lag,ref relative,dt*rate);
                    velocity=anchorVelocity+relative*rate;
                }
                lastPoint=point;
                return lag;
            }
        }

        // The elbows hang in front of the body. They sweep the opposite arc
        // to the rucksack on a pivot, and keep moving after the feet stop.
        internal struct StrideLoad
        {
            LoadPoint front;
            public Vector3 Waist { get; private set; }
            public Vector2 Arms { get; private set; }

            public void Sample(Vector3 origin,Quaternion bearing,float stature,Vector3 travel,
                float load,Beat contact,float dt)
            {
                // Only the boot that actually lands sends a pulse up the
                // jacket. The gather and pivot use these same contact beats.
                var boots=contact&(Beat.Left|Beat.Right);
                var impulse=Vector3.zero;
                if (boots!=Beat.None)
                {
                    float side=boots==Beat.Left ? 1 : boots==Beat.Right ? -1 : 0;
                    float catchSpeed=.28f+.12f*Mathf.Min(5,travel.magnitude);
                    impulse=bearing*new Vector3(.46f*side,-1,0)*(catchSpeed*stature);
                }
                var point=origin+bearing*Vector3.back*(.35f*stature);
                var lag=front.Follow(point,travel,2.05f-.62f*load,dt,impulse);
                var pull=Quaternion.Inverse(bearing)*Vector3.ClampMagnitude(lag/stature,.079f);
                // Yield at the waist above the planted pelvis. Both clavicles
                // swing about the sternum with the hands still on one frame.
                Waist=new Vector3(38*pull.z+30*pull.y,0,-44*pull.x);
                Arms=new Vector2(96*pull.y-56*pull.z,-72*pull.x);
            }
        }

        // Both uniforms bind the pack, webbing and shoulder yoke to Chest.
        // Follow a point high on the load in world space, so a planted turn
        // sweeps it sideways and a change of stride also moves it vertically.
        struct ShoulderLoad
        {
            LoadPoint back;
            float mass, elapsed;

            public void Sample(Individual person,float load,float dt)
            {
                // Without a pack only the close-fitting vest pulls the shoulders.
                mass=person.Load==FieldLoad.NoPack ? .18f : .48f+.52f*load;
                elapsed=dt;
            }

            public void Apply(Figure f,Transform chest,Transform neck,float weight)
            {
                if (mass==0 || weight<=0) return;
                chest.GetPositionAndRotation(out var position,out var rotation);
                var lever=rotation*new Vector3(0,.18f,.11f+.15f*mass)*f.Stature;
                var lag=back.Follow(position+lever,f.Feet.Course*f.Speed,2.55f-.9f*mass,elapsed);
                elapsed=0; // A held sighting can reapply this pose without another sample.

                // The straps take up the slack. Rotate above the planted
                // pelvis, keeping both grips together and the gaze level.
                var pull=Vector3.ClampMagnitude(lag,.078f*f.Stature)*(.44f*mass*weight);
                if (pull.sqrMagnitude<1e-8f) return;
                var gaze=neck.rotation;
                chest.rotation=Quaternion.FromToRotation(lever,lever+pull)*rotation;
                neck.rotation=gaze;
            }
        }

        struct Carriage
        {
            public OperatorKit Operator;
            public float Effort, Attention, BreathPhase, Aid, Tow, Detail, AimYaw, AimBreath, AimRoll, Support;
            public Vector3 Torso, Look;
            Vector3 shoulders, impulse;
            Vector2 shock, recoil;
            float strideYaw, urgency, shockAge;
            StrideLoad strideLoad;
            Manner manner;
            TurnResponse turn;
            ShoulderLoad shoulderLoad;
            float wind, brace, settle, planted;
            bool following;
            public bool Receptive { get; private set; }
            public bool Signalling => manner.Current==Habit.Signal;
            public Vector2 ArmSwing { get; private set; }

            public void Recoil(Vector2 force,float age)
            {
                // Take the strongest simultaneous impact. A later cook-off
                // can catch the soldier halfway back up.
                if (shockAge<.25f && force.sqrMagnitude<=shock.sqrMagnitude) return;
                shock=force;
                shockAge=age;
            }

            void Throw(Figure f,ref Vector3 look)
            {
                // The hand lets go at 2/5 of the take. Transfer the load from
                // the rear boot first, then let the chest pass the front hip.
                float t=f.Clip.normalizedTime;
                float weight=f.Clip.weight*(1-f.ReachWeight);
                float windup=weight*Stroke(t,0,.2f,.245f,.4f);
                float drive=weight*Stroke(t,.23f,.405f,.46f,.75f);
                float follow=weight*Stroke(t,.4f,.56f,.63f,.98f);
                float shift=drive+follow*.64f;
                f.Feet.Shift+=f.Bearing*new Vector3(.064f*(shift-windup),-.102f*windup-.079f*follow,
                    .075f*windup-.091f*shift)*(f.Stature*Detail);
                impulse=new Vector3(6*windup-8*drive-13*follow,6*(windup-drive),6*(windup-shift));
                shoulders=new Vector3(-5*drive,9*windup-16*drive,5*(windup-drive));
                float turn=Mathf.Clamp(f.Feet.Rate/420,-1,1);
                ArmSwing=new Vector2(-19*windup+11*drive+7*follow,(-13-18*turn)*windup+14*follow)*Detail;
                look.y+=f.Feet.Lead-12*windup+15*drive;
            }

            public void ResetLoad()
            {
                strideLoad=default;
                shoulderLoad=default;
            }

            // Both takes start at the end of Lower. Their loops inherit Stand's
            // sideways hip shift on different clocks. Hold the landing through
            // both sides of the blend and breathe above the planted pelvis.
            static float Plant(AnimationState clip)
            {
                if (clip==null || !clip.enabled) return 0;
                clip.normalizedTime=0;
                return clip.weight;
            }

            public void Sample(Figure f,in Motion pose,BearingStyle style,float phase,float dt,float detail)
            {
                // A posted operator keeps the rifle through a scan or a duck. Scouting resumes outside.
                Operator?.Present(!f.Hit.Fallen && !f.Helping && (f.WindowBlend || pose.Aiming || f.ReachWeight>0));
                if (f.Feet.Frozen && f.RejoinOffset==Vector2.zero) f.Contact.PalmAnchor=f.Feet.PausedPalm;
                bool propped=!f.Hit.Fallen && Propped(f.ClipName);
                planted=0;
                if (f.Flat>0 && !f.Hit.Fallen)
                {
                    if (f.Clip.weight<1)
                        planted=Mathf.Clamp01(Plant(f.Animation["Prone"])+Plant(f.Animation["ProneAim"]));
                    else if (propped) planted=Plant(f.Clip);
                }
                // A relative yaw prevents a refreshed action from taking the
                // hands straight across the chest in one frame at the ±180 seam.
                float twist=Mathf.Lerp(48,24,f.Flat);
                float yaw=0;
                if (f.ReachWeight>0 && f.ActionFacing.sqrMagnitude>.5f)
                    yaw=TurnError(f.Bearing*Vector3.back,f.ActionFacing.World(0),f.Feet.Rate,f.Phase);
                yaw=Mathf.Clamp(yaw,-twist,twist);
                AimYaw=f.Releasing && f.ReachWeight>=1 || !f.Placed || f.ReachWeight<=0 ?
                    yaw : Mathf.MoveTowards(AimYaw,yaw,dt*360);

                bool rewound=phase<f.PosedPhase;
                bool resume=!f.Placed && f.Distant.Resting && f.ClipName=="Prone" && !f.Hit.Fallen && !rewound;
                if (resume) dt=phase-f.PosedPhase;
                bool keepPose=f.Feet.Continuous || f.Feet.Frozen || resume;
                bool continuous=following && keepPose && !rewound;
                if (!continuous)
                {
                    turn=default;
                    strideYaw=0;
                    ResetLoad();
                }
                ArmSwing=Vector2.zero;
                impulse=Vector3.zero;
                if (!keepPose || rewound) manner=default;
                // The standing injury guard lasts throughout recovery, but
                // ReactUpper gives it no weight once the torso is supported.
                bool settled=!f.Hit.Active || propped && f.Hit.Contact==0 && f.Hit.Shock==0 && f.Hit.Nod==0;
                bool available=settled && f.ReachWeight<=0 && !f.WindowBlend &&
                    (f.ClipName=="Prone" || f.Flat==0 && (f.ClipName is "Stand" or "Crouch" or "Walk" or
                        "Run" or "Sprint" or "Scramble" or "CrouchWalk" || f.ClipName=="Signal" && Signalling));
                float exertion=pose.Health==Condition.Exhausted ? 1 : Mathf.Max(pose.Effort,continuous ? Effort : 0);
                manner.Advance(pose,f.Person,style,exertion,available && pose.WatchSeconds<=0,dt);
                Detail=f.Hit.Fallen ? detail*(1-Mathf.SmoothStep(0,1,f.Hit.Progress*3)) : detail;
                brace=settle=0;
                Support=AimBreath=AimRoll=0;
                shoulders=Vector3.zero;
                // A skin change only fades the result. Keep the same breath
                // and head turn when the lens comes back, including on pause.
                bool hidden=Detail<=0 && f.Flat==0 && !LevelTake(f.ClipName);
                if (hidden || !f.Placed && !resume)
                {
                    Aid=Tow=0;
                    Torso=Look=Vector3.zero;
                }
                if (hidden || f.Hit.Fallen) { following=Receptive=false; return; }
                // The shoulders counter the same transfer as the hips.
                following=true;
                var inverse=Quaternion.Inverse(f.Bearing);
                var change=inverse*f.Feet.Drive.Push.World(0);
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
                    running*(1.07f+.2f*style.Drive)),2*Mathf.PI);
                float inhale=Mathf.Sin(BreathPhase);
                AimBreath=inhale*(.38f+.7f*Effort)*Detail*(1-.7f*f.Flat);
                float speed=Mathf.Clamp01(f.Speed/2.6f);
                float quiet=1-speed;
                float load=style.Load;
                bool busy=carrying || TaskPose(f.ClipName) || LevelTake(f.ClipName) ||
                    f.ClipName is "Throw" or "Signal" or "Vault" or "Dive";
                bool loose=!busy && !f.WindowBlend && !f.Hit.Active && f.Flat==0 && pose.SmokeSeconds==0;
                bool freeBody=!pose.Indoors && !f.WindowBlend && !f.Hit.Active && f.Flat==0 && pose.Stance!=Stance.Prone &&
                    !f.Helping && f.Carry==null && !f.InTransfer && !pose.Transferring && !pose.Diving &&
                    !pose.Firing && !pose.Aiming && !f.Releasing &&
                    pose.Pose is not (Duty.Carrying or Duty.Assisting or Duty.Working) &&
                    pose.Health is Condition.Fit or Condition.Exhausted;
                bool mobile=freeBody && loose && available && pose.WatchSeconds<=0;
                Receptive=continuous && mobile && f.RejoinOffset==Vector2.zero;
                if (!Receptive) shock=recoil=default;
                if (shock!=Vector2.zero)
                {
                    shockAge+=dt;
                    float time=shockAge-.062f-.034f*person.Curiosity;
                    float end=.79f-.13f*person.Drive;
                    if (time>0)
                    {
                        float weight=Mathf.SmoothStep(1,0,(time-.225f)/(end-.225f));
                        recoil=Vector2.MoveTowards(recoil,shock*weight,8*Mathf.Min(time,dt));
                        if (weight<=0 && recoil==Vector2.zero) shock=default;
                    }
                    var local=inverse*recoil.World(0);
                    impulse=new Vector3(13*local.z,-11*local.x,-17*local.x);
                    brace=recoil.magnitude*Detail;
                    f.Feet.Shift+=(recoil.World(0)*(.082f*Detail)-Vector3.up*(speed*.086f*brace))*f.Stature;
                    // Both clavicles and the prop share this rotation.
                    ArmSwing=new Vector2(52*brace,-14*local.x*Detail);
                }
                if (loose || planted>0 && settled)
                    turn.Advance(f.Feet.LookAhead,f.Feet.Lead,f.Feet.TurnStep,load,dt,Effort);
                else turn.Advance(0,0,0,load,dt,Effort);
                if (loose) ArmSwing+=turn.Arms*(Detail*(1-f.ReachWeight));
                if (!busy && settled)
                    brace=Mathf.Max(brace,Flinch(pose,person)*Detail*(.96f-.16f*style.Drive)*(1-.46f*speed));
                if (!busy && !f.Hit.Active && f.Flat==0)
                {
                    // A held pose replaces the authored spine. Keep a small
                    // weight transfer through it, easing out on each action.
                    settle=quiet*Detail*f.ReachWeight*(1-f.Pulse)*(.53f*inhale+.47f*person.Bias);
                    if (!f.WindowBlend && RestFeet(f.ClipName))
                    {
                        float drop=Depth(f.ClipName)==KneeDepth ? .056f : .13f;
                        f.Feet.Shift+=f.Bearing*new Vector3(.046f*brace*person.Bias+.033f*settle,
                            -drop*brace-.021f*Mathf.Abs(settle),.045f*brace)*f.Stature;
                    }
                }
                float free=busy ? 0 : 1-Attention*.76f;
                bool watch=OnWatch(pose);
                bool resting=pose.Pose is Duty.Resting or Duty.Recovering || pose.Vigil==Vigil.Resting;
                if (resting || pose.Ducked) free*=.34f;

                float pitch=-(load*5+Effort*7+Attention*3)+inhale*(.8f+Effort*2.1f);
                float rotation=Mathf.Clamp(f.Feet.Rate/245,-1,1);
                float roll=rotation*speed*(5-load*2);
                float yawBody=0;
                // WeightTransfer is positive on LegL (+X after FBX import).
                // In the body frame negative Z roll leans onto it, and
                // negative Y yaw brings the opposite shoulder forward.
                float support=-f.Blend.WeightTransfer(f)*Mathf.Min(1,speed*2);
                // Keep the feet on their distance clock. Vary compression and
                // arm recovery on the two steps rather than sliding a sole.
                float rush=mobile && manner.Hurrying ? speed*(.82f+.18f*person.Drive) : 0;
                urgency=continuous ? Mathf.MoveTowards(urgency,rush,dt*(rush>urgency ? 6 : 3)) : rush;
                var lateral=f.Feet.Drive.Bend.World(0);
                float turnLoad=Vector3.Dot(f.Bearing*Vector3.right,lateral);
                if (mobile && (urgency>0 || f.Feet.Drive.Push!=Vector2.zero))
                {
                    float low=f.ClipName is "Scramble" or "CrouchWalk" or "Crouch" ? .45f : 1;
                    float sink=urgency*(1+support*person.Bias*.36f);
                    float drive=Mathf.Clamp(change.z,-2,2);
                    f.Feet.Shift+=(lateral*.027f-Vector3.up*(.058f*sink+.017f*Mathf.Abs(drive)))*
                        (low*Detail*f.Stature);
                    pitch+=(5*drive-10*sink)*low;
                    roll-=5*low*turnLoad;
                    ArmSwing+=new Vector2(12*sink-3*drive,-6*rotation-4*support*person.Bias*urgency)*(Detail*low);
                }
                // Some run tall and economical, others drive forward and
                // swing harder. Don't change foot timing to obtain the effect.
                yawBody+=support*(9-3*load+style.Drive*(1+2*running));
                roll+=support*(2+3*load+2*Effort)+person.Bias*(2.8f-1.45f*speed);
                // The stride blend already knows which boot is supporting
                // the body. Let the arms trail that change, including stops.
                if (loose)
                {
                    float step=FreeStride(f.ClipName) ? support : 0;
                    strideYaw=Mathf.Lerp(strideYaw,-step*(5+load*2),1-Mathf.Exp(-dt*(12-3*load)));
                    ArmSwing+=Vector2.up*(strideYaw*Detail*(1-f.ReachWeight));
                }
                else strideYaw=0;
                // A seek can leave an apparent travel velocity for one sample.
                // Reacquire both attachments from the next forward pose.
                if (loose && !rewound && !f.Helping && f.Carry==null && !f.InTransfer &&
                    !pose.Transferring && f.ReachWeight<1)
                {
                    strideLoad.Sample(f.DisplayPoint+f.Feet.Shift,f.Bearing,f.Stature,f.Feet.Course*f.Speed,
                        load,f.Action.Pending,dt);
                    ArmSwing+=strideLoad.Arms*(Detail*(1-f.ReachWeight));
                    shoulderLoad.Sample(person,load,dt);
                }
                else ResetLoad();
                pitch-=Effort*(4+3*quiet)+style.Drive*(2.35f+running*3.5f);
                float nod=0, check=0;
                float pitchDrive=3.1f*change.z-21*f.Contact.Grade*speed;
                float bank=-2.2f*change.x-4*turnLoad;
                // Leave a little suspension in the shoulders even at full
                // reach. The arm pair and prop bank together over each foot.
                AimRoll=Detail*(1-f.Flat)*(support*(1.35f+.95f*load)+rotation*1.4f);
                if (carrying)
                {
                    // Apply load above the pelvis as a unit, including the
                    // passenger anchor and both arms. Never steer one grip alone.
                    pitch=(pose.Dragging ? -14 : -3)-3*Effort+inhale*.65f+pitchDrive*.48f;
                    roll=rotation*2+support*3+bank*.5f;
                    yawBody=support*2;
                    float cycle=phase/style.Interval+f.Phase*4;
                    float t=Mathf.Repeat(cycle,1);
                    float glance=Stroke(t,0,.105f,.3f+.072f*person.Curiosity,.49f+.072f*person.Curiosity);
                    float side=Mathf.Repeat(cycle,2)<1 ? -1 : 1;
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
                    else if (pose.Pose==Duty.Assisting) nod-=speed*9;
                    if (f.ClipName=="Limp") roll+=3.8f*(.5f+support);
                }
                // Only a supine recovery needs the procedural catch. Lower,
                // Rise and Dive already solve the palm in their own space.
                if (f.Hit.Contact>0 && !f.Hit.FaceDown && f.Flat>0 && f.Flat<1)
                    Support=Envelope(f.Flat,.61f,1)*(busy ? 1-f.Clip.weight : 1);
                var torso=new Vector3(pitch,yawBody,roll);
                var look=new Vector3(-pitch*.55f-Effort*10-Aid*8-Tow*15+nod,
                    person.Bias*quiet*free*5+check,-roll*(.5f+.26f*running));
                if (propped)
                {
                    float focus=watch ? 1 : Attention;
                    // Braced on the elbows, exertion quickens breathing without lifting the head out of cover.
                    float breath=inhale*(pose.Ducked && !pose.Aiming ? .65f : .8f+Effort*2.1f);
                    torso=new Vector3(Mathf.Lerp(-3,5,focus)+breath,0,person.Bias*3*(1-focus));
                    look=new Vector3(Mathf.Lerp(resting ? -12 : -6,4,focus),0,0);
                }
                float turning=Mathf.InverseLerp(9,32,Mathf.Abs(f.Feet.Lead));
                bool throwing=freeBody && pose.Throwing && f.ClipName=="Throw";
                if (mobile) look.y+=rotation*urgency*7;
                if (throwing) Throw(f,ref look);
                else if (available && !busy && pose.WatchSeconds>0)
                    Watch(pose,person,f.Feet.Lead,ref torso,ref look);
                else if (available && !busy && manner.Current!=Habit.None)
                    shoulders=manner.Express(style,manner.Hurrying ? turning : Mathf.Max(speed,turning),Effort,ref torso,ref look);
                float follow=continuous ? 1-Mathf.Exp(-dt*(12-load*6)) : 1;
                if (propped)
                {
                    float side=person.Bias<0 ? -1 : 1;
                    torso=Vector3.Lerp(torso,new Vector3(-3,8*side,-12*side),brace);
                    if (brace>.1f) follow=1-Mathf.Exp(-dt*21);
                }
                Torso=Vector3.Lerp(Torso,torso,follow);
                // Releasing a sideways glance at full speed adds to a pivot
                // in one direction and cancels the head lead in the other.
                float lookRate=throwing ? 18 : Mathf.Lerp(14,4,turning);
                Look=Vector3.Lerp(Look,look,continuous ? 1-Mathf.Exp(-dt*lookRate) : 1);
            }

            public void Apply(Figure f,Transform[] bones)
            {
                float active=Detail*(LevelTake(f.ClipName) || f.ClipName=="Dive" ? 1-f.Clip.weight : 1);
                float reachWeight=Mathf.Lerp(f.ReachWeight,Mathf.SmoothStep(0,1,f.ReachWeight),f.Flat);
                float free=active*(1-reachWeight);
                float weight=free*(1-f.Flat);
                float support=free*Support;
                float lead=active*f.Feet.Lead*(1-.65f*f.Flat)*(1-.63f*f.ReachWeight)*(1-planted);
                float low=f.Hit.Fallen ? 0 : free*f.Flat;
                // The idle clip's weight already includes its crossfade.
                float propped=Mathf.Min(low,Detail*(1-reachWeight)*planted);
                float contact=planted*f.Contact.Detail*(1-f.Contact.Palm);
                if (weight<=0 && support<=0 && lead==0 && low<=0 && brace==0 && settle==0 && contact<=0) return;
                // Keep the pivot before the turn. Brace settles the hips before fitting the arms.
                if (contact>0) f.Upper.ArmRest=(ElbowCentre(bones),contact);
                var frame=f.Body.rotation;
                var inv=Quaternion.Inverse(frame);
                // Distribute the turn up the spine. The neck takes the
                // difference so shoulder motion doesn't steer the head twice.
                float twist=turn.Twist*(weight+.5f*propped);
                float bank=turn.Bank*weight;
                var bend=(Torso+impulse)*weight+new Vector3(-Mathf.Abs(bank)*.65f,twist*.36f,bank*.4f);
                bend.y+=(low-propped)*f.Feet.Lead*.29f;
                var waist=strideLoad.Waist*weight;
                var shift=Torso*propped;
                bend+=shift*.72f+waist;
                float tuck=brace*(1-.6f*f.Pulse);
                // Upright figures can fold farther than a supported torso.
                float shouldersBack=tuck*(1-f.Flat);
                var flinch=new Vector3(-19*shouldersBack,0,8*shouldersBack*f.Person.Bias);
                var balance=new Vector3(-4*settle,0,5*settle);
                bend+=flinch+balance;
                if (support>0)
                {
                    bend.x-=support*(f.Hit.Contact>0 && !f.Hit.FaceDown ? 27 : 19);
                    bend.z+=support*9;
                }
                bones[0].rotation=frame*Quaternion.Euler(bend)*inv*bones[0].rotation;
                // At full aim the chest cancels the weight shift. A flinch still moves both hands and the rifle.
                if (f.ReachWeight>0 && (brace>0 || settle!=0))
                {
                    var counter=Quaternion.Euler((balance+flinch*.78f)*f.ReachWeight);
                    bones[1].rotation=frame*Quaternion.Inverse(counter)*inv*bones[1].rotation;
                }
                var ribs=shoulders*weight+new Vector3(0,twist*.64f,bank*.6f)+shift*.28f-waist*.55f;
                if (ribs.sqrMagnitude>.0001f)
                    bones[1].rotation=frame*Quaternion.Euler(ribs)*inv*bones[1].rotation;
                shoulderLoad.Apply(f,bones[1],bones[2],weight);
                float gaze=turn.Gaze*(weight+propped)-twist+.73f*(lead-f.Feet.Lead*weight);
                var glance=Look*(weight+propped)+new Vector3(9*support+Mathf.Abs(bank)*.4f,gaze,-5*support-bank*.83f)-shift*.36f;
                glance+=new Vector3(-16*tuck,9*tuck*f.Person.Bias+5*settle,-6*tuck*f.Person.Bias);
                if (low>propped) glance+=new Vector3(AimBreath*1.8f,Look.y*.62f,Look.z*.27f)*(low-propped);
                bones[2].rotation=frame*Quaternion.Euler(glance*.38f)*inv*bones[2].rotation;
                bones[3].rotation=frame*Quaternion.Euler(glance*.62f)*inv*bones[3].rotation;
                if (support<=0 && Tow<=0) return;
                var origin=f.Body.position;
                if (support>0)
                {
                    // Release one hand to catch the weight, then return it
                    // to the shared grip. Task hands already have baked anchors.
                    var reach=frame*new Vector3(-.195f,-.43f,.115f)*(support*f.Stature);
                    Constrain(bones[5],bones[7],reach*.55f,frame,origin,.074f*f.Stature,support,29);
                    Constrain(bones[6],bones[7],reach*.68f,frame,origin,.074f*f.Stature,support,47);
                }
                if (Tow>0)
                {
                    var pull=frame*new Vector3(0,-.14f,-.05f)*(Tow*weight);
                    Constrain(bones[6],bones[7],pull,frame,origin,.3f,Tow,21);
                    Constrain(bones[10],bones[11],pull,frame,origin,.3f,Tow,21);
                }
            }
        }

        // Two-link solve shared by boots and gloves. Preserve the animated
        // bend plane or follow a simulated elbow/knee. Swivel around the
        // reach axis to clear the ground, never stretch either bone.
        internal static bool FitChain(Transform root,Transform middle,Vector3 tip,Vector3 target,
            Vector3 up=default,float pad=0,float contact=0,Vector3 pole=default,float rest=0,bool leg=false)
        {
            root.GetPositionAndRotation(out var a,out var rootTurn);
            var b=middle.position;
            var upper=b-a;
            var lower=tip-b;
            var delta=target-a;
            var axis=delta.normalized;
            var bend=pole.sqrMagnitude>1e-6f ? pole : Vector3.ProjectOnPlane(upper,tip-a);
            bend=Vector3.ProjectOnPlane(bend,axis);
            if (bend.sqrMagnitude<.000001f || axis.sqrMagnitude<.5f) return false;
            float u=upper.magnitude,v=lower.magnitude;
            if (u<.01f || v<.01f) return false;
            float reach=JointReach(u,v,delta.sqrMagnitude,leg);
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
                    float length=normal.magnitude;
                    float h=Mathf.Clamp(Mathf.Lerp(current,height,weight)/length,-radius,radius);
                    radial=normal/length*h+tangent.normalized*Mathf.Sqrt(Mathf.Max(0,radius*radius-h*h));
                }
            }
            var joint=centre+radial;
            // Turn the whole limb into the new bend plane. Otherwise the
            // middle joint takes the sideways rotation as well as the flex.
            var priorAxis=Vector3.Cross(upper,lower);
            var hingeAxis=Vector3.Cross(radial,axis);
            var swivel=priorAxis.sqrMagnitude>1e-8f && hingeAxis.sqrMagnitude>1e-8f ?
                Quaternion.LookRotation(hingeAxis,joint)*Quaternion.Inverse(Quaternion.LookRotation(priorAxis,upper)) :
                Quaternion.FromToRotation(upper,joint);
            root.rotation=swivel*rootTurn;
            middle.rotation=Quaternion.FromToRotation(swivel*lower,axis*reach-joint)*middle.rotation;
            return true;
        }

        // Rotate, never translate, a joint. Project the desired end point
        // onto its reach sphere and the fitted slope plane, then cap the cone
        // to preserve the animated bend and prevent flips on steep cut edges.
        static void Constrain(Transform pivot,Transform tip,Vector3 delta,Quaternion frame,
            Vector3 root,float clearance,float contact,float maxAngle)
        {
            var start=pivot.position;
            var end=tip.position;
            var axis=end-start;
            float length=axis.magnitude;
            if (length<.001f) return;
            var target=(axis+delta).normalized*length;
            if (target.sqrMagnitude<.000001f) return;
            var up=frame*Vector3.up;
            float height=Vector3.Dot(target,up);
            float floor=clearance-Vector3.Dot(start-root,up);
            if (height<floor && contact>0)
            {
                float lift=Mathf.Min(length,Mathf.Lerp(height,floor,contact));
                var tangent=target-up*height;
                if (tangent.sqrMagnitude<.000001f) return;
                target=tangent.normalized*Mathf.Sqrt(Mathf.Max(0,length*length-lift*lift))+up*lift;
            }
            if ((target-axis).sqrMagnitude<.00000001f) return;
            var correction=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(axis,target),maxAngle);
            // A shoulder can swing freely. A wrist pull has to bring the
            // upper arm with it or it bends the elbow sideways.
            if (tip.parent==pivot) FitChain(pivot.parent,pivot,end,start+correction*axis);
            else pivot.rotation=correction*pivot.rotation;
        }
    }
}
