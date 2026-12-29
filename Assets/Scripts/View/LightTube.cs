using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The crew keeps its issued launcher on the original bone, including the
        // removable round and folded legs. Only the rifle needs another joint.
        internal sealed class GunnerKit
        {
            public readonly MagazineKit Launcher,Rifle;
            public Transform Back { get; private set; }
            public Transform Front { get; private set; }
            const float Duration=LauncherSpec.UnslingTicks*Skirmish.Step;
            public float Seconds { get; private set; }=Duration;
            public bool Switching => Seconds>0 && Seconds<Duration;
            readonly Transform chest,webbing,file;
            readonly LightTube.Hanger rear,front;
            readonly MeshRenderer strap;
            readonly float rifleKick;
            bool spent;

            public GunnerKit(FieldView view,Figure f,int side,string model)
            {
                Launcher=f.Magazine;
                chest=Launcher.prop.parent;
                file=Launcher.Seat.parent.parent;
                var joint=new GameObject("Carbine").transform;
                joint.SetParent(chest,false);
                Rifle=MagazineKit.Bind(f,model,view.ArmWith(f,model,side,joint));
                rifleKick=Kick(InfantryKit.For(f.Army),Role.Line,Role.Line,0);
                // Both sling halves and their swivels belong to this army's line rifle.
                webbing=view.Prefab(LightTube.Model(f.Army,false,false)).transform;
                rear=new LightTube.Hanger(chest,webbing,"Rear");
                front=new LightTube.Hanger(chest,webbing,"Front");
                rear.Strap.sharedMaterial=front.Strap.sharedMaterial=Rifle.near.sharedMaterial;
                f.Add(rear.Strap,front.Strap);
                strap=Object.Instantiate(file.Find("Prop/Strap0"),Launcher.prop,false).GetComponent<MeshRenderer>();
                strap.sharedMaterial=Launcher.near.sharedMaterial;
                f.Add(strap);
            }

            public void Fit(in Individual man) =>
                (Back,Front)=LightTube.FitSlings(file,webbing,strap,rear,front,man.Load,man.Pack);

            public bool Observe(Figure f,in Motion pose)
            {
                spent=Launcher.Slung ? pose.EmptyTube : !pose.TubeLoaded;
                Seconds=pose.TubeDraw*Duration;
                var next=Seconds>Performer.SlingTime ? Launcher : Rifle;
                if (f.Magazine==next) return false;
                f.Magazine.Deploy(0);
                f.Magazine.Detach(false);
                next.Equip(f);
                f.Kick=next==Launcher ? LauncherKick : rifleKick;
                f.Act?.ChangeGrip();
                return true;
            }

            public void Write(Figure f)
            {
                bool rifle=f.Magazine==Rifle;
                var other=rifle ? Launcher : Rifle;
                var rest=rifle ? Back : Front;
                other.prop.SetLocalPositionAndRotation(rest.localPosition,rest.localRotation);
                if (rifle) Launcher.Detach(false,spent);
                strap.enabled=Seconds<=Performer.TakeAt;
                rear.Follow(chest,Rifle.prop,Seconds>0);
                front.Follow(chest,Rifle.prop,Seconds>0);
            }
        }

        // A second weapon worn over the rifleman's pack (Art/rockets.py).
        // It hangs on his back, comes to his shoulder for
        // its one shot and falls to the ground empty. The RPG-7 goes back up.
        internal sealed class LightTube
        {
            // In the axes of the tube's own Prop joint.
            public readonly Transform Muzzle,Tail,EyeCup,Cheek,Shoulder,Grip,Support;
            // That joint seen from his chest while it lies on his back. It follows the pack he wears.
            public Transform Slung { get; private set; }
            // Where his rifle hangs across his front meanwhile, seen from his chest too.
            public Transform Rifle { get; private set; }
            // It is loaded again, so he never throws it away.
            public readonly bool Kept;
            // He wants it at his shoulder now, and its round has left while he had it there.
            public bool Up { get; private set; }
            // How much of taking it off his back and up is done.
            public float Draw { get; private set; }
            public bool Fired { get; private set; }
            public bool Loaded { get; private set; }
            // Whether his hand has it.
            public bool Held { get; private set; }

            // How far the tube has to be off his back before open sights clear every pack.
            // The worst, 56 mm, is the RPG-26 on the Russian Pack5.
            const float SightRoom=.056f;

            readonly Transform item,file,chest;
            readonly Hanger rear,front;
            // Until when his rifle still hangs from its sling, and the RPG-7 has no new grenade in it.
            float hangs,bare;
            bool firing,discharged;
            readonly Renderer carried,ready,round,far,strap;
            // From its axis to the edge it lies on.
            readonly float side;
            Vector3 at;
            Quaternion turn;
            bool inHand,seen,lost,whole;
            (FieldLoad load,int pack) worn;
            Transform empty;
            Fall fall;

            LightTube(Transform chest,Transform file)
            {
                (this.file,this.chest)=(file,chest);
                var prop=file.Find("Prop");
                Transform Spot(string name) => prop.Find(name) ??
                    throw new System.InvalidOperationException(file.name+" has no "+name);
                (Muzzle,Tail,EyeCup,Cheek)=(Spot("Muzzle"),Spot("Tail"),Spot("EyeCup"),Spot("Cheek"));
                (Shoulder,Grip,Support)=(Spot("Shoulder"),Spot("Grip"),Spot("Support"));
                item=new GameObject("LightTube").transform;
                item.SetParent(chest,false);
                Renderer Part(string name,int layer)
                {
                    var source=prop.Find(name);
                    if (!source) return null;
                    var part=Object.Instantiate(source,item,false);
                    part.name="Light"+name;
                    part.gameObject.layer=layer;
                    return part.GetComponent<Renderer>();
                }
                carried=Part("Carried",NearLayer);
                ready=Part("Ready",NearLayer);
                round=Part("Round",NearLayer);
                far=Part("Far",FarLayer);
                strap=Part("Strap0",0);
                strap.name="LightStrap";
                (rear,front)=(new Hanger(chest,file,"Rear"),new Hanger(chest,file,"Front"));
                Kept=round;
                var box=ready.localBounds;
                for (int i=0;i<8;i++)
                    side=Mathf.Max(side,-(ready.transform.localRotation*Vector3.Scale(box.Corner(i),ready.transform.localScale)+ready.transform.localPosition).x);
                Fit();
            }

            // His own pack decides where it lies and which way the sling takes round him.
            void Fit()
            {
                (Slung,Rifle)=FitSlings(file,file,strap,rear,front,worn.load,worn.pack);
                Stow();
            }

            internal static (Transform back,Transform rifle) FitSlings(Transform file,Transform webbing,Renderer strap,
                Hanger rear,Hanger front,FieldLoad load,int number)
            {
                string pack=load==FieldLoad.NoPack ? "Bare" : number.ToString();
                string vest=load==FieldLoad.NoVest ? "Shirt" : "";
                var back=file.Find("Chest/Slung"+pack);
                var rifle=webbing.Find("Chest/Rifle"+vest);
                var sling=file.Find("Prop/Strap"+pack+vest);
                if (!back || !rifle || !sling) throw new System.InvalidOperationException(file.name+" has no place on pack "+pack);
                strap.GetComponent<MeshFilter>().sharedMesh=sling.GetComponent<MeshFilter>().sharedMesh;
                rear.Fit(webbing,rifle,"Rear",vest);
                front.Fit(webbing,rifle,"Front",vest);
                return (back,rifle);
            }

            internal static string Model(Faction army,bool raid,bool air) =>
                Profile.National(air ? "AirDefenseLight" : raid ? "SpecialistAntiArmorLight" : "AntiArmorLight",army);

            public static void Bind(FieldView view,Figure f,int side,bool air)
            {
                var chest=System.Array.Find(((SkinnedMeshRenderer)f.Renderers[0]).bones,bone=>bone.name=="Chest");
                var tube=new LightTube(chest,view.Prefab(Model(f.Army,f.RaidSlot>=0,air)).transform);
                var parts=new System.Collections.Generic.List<Renderer>(tube.item.GetComponentsInChildren<Renderer>(true)) { tube.rear.Strap,tube.front.Strap }.ToArray();
                var paint=view.Team(view.Uniform(Profile.Roster[(int)Role.Line].SkinFor(f.Army)).dyes[0],side);
                foreach (var part in parts)
                {
                    part.sharedMaterial=paint;
                    part.forceRenderingOff=!f.Shown;
                }
                f.Add(parts);
                f.Colour();
                if (f.Opacity<1) foreach (var part in parts) view.Skin(part,view.Thin(paint));
                f.Wear.Dirty=true;
                f.Tube=tube;
            }

            public void Observe(in Individual man,in Motion pose,bool fallen)
            {
                if (worn!=(man.Load,man.Pack))
                {
                    worn=(man.Load,man.Pack);
                    Fit();
                }
                discharged|=seen && Kept && pose.TubeUp && pose.Firing && !firing;
                firing=pose.Firing;
                bool shot=seen && Loaded && !pose.TubeLoaded && pose.Firing;
                seen=true;
                Loaded=pose.TubeLoaded;
                if (lost && !fallen && (Loaded || Kept))
                {
                    // Up again, he takes along what fell with him. A fresh one leaves the empty where it is.
                    lost=false;
                    if (whole) Clear();
                }
                Fired=!Loaded && (shot || Fired && Held);
                Up=!fallen && (pose.TubeUp || Fired && pose.Firing);
                Draw=pose.TubeDraw;
            }

            // Where his hand has it in this pose. Call it in every pose he holds it in.
            public void Hold(Vector3 place,in Quaternion way) => (at,turn,Held)=(place,way,true);
            // Before each new pose. A pose that is only shown again keeps its grip.
            public void Release() => Held=false;

            public bool Tip(out Vector3 muzzle)
            {
                muzzle=Held ? item.TransformPoint(Muzzle.localPosition) : default;
                return Held;
            }

            // Where it ends behind him while his hand has it.
            public Vector3 Rear => item.TransformPoint(Tail.localPosition);

            // After his bones are in place.
            public void Write(FieldView view,Figure f,bool fallen)
            {
                float now=(view.game.Ticks+view.tickFraction)*Skirmish.Step;
                if (Held)
                {
                    item.SetPositionAndRotation(at,turn);
                    inHand=true;
                }
                else if (inHand)
                {
                    inHand=false;
                    // Down with it in his hands, it lies beside him. Nobody slings it on the way.
                    if (fallen || !Loaded && !Kept) Drop(view,f,now);
                    Stow();
                }
                bool his=!lost && (Loaded || Kept);
                // Its sights come up once they are clear of his pack, and go down again before he slings it.
                bool open=Held && (item.localPosition-Slung.localPosition).sqrMagnitude>SightRoom*SightRoom;
                strap.enabled=his && !Held;
                carried.enabled=!open && (his || Held);
                ready.enabled=open;
                far.enabled=his || Held;
                if (discharged) bare=now+InfantryKit.For(f.Army).LightLauncher.ReloadTicks*Skirmish.Step;
                discharged=false;
                if (round) round.enabled=Loaded && now>=bare && (his || Held);
                if (empty) fall.Pose(empty,now);
                // From the moment he lets go of his rifle until he has it in his hands again.
                if (Up || Held) hangs=now+Performer.SlingTime;
                var gun=f.Act?.Gun;
                bool slung=!fallen && gun && now<hangs;
                rear.Follow(chest,gun,slung);
                front.Follow(chest,gun,slung);
            }

            // One half of the sling his rifle hangs from meanwhile, from the nape to a swivel.
            // It is cut for the rifle at rest. On the way there and back it turns and stretches.
            internal sealed class Hanger
            {
                public readonly Renderer Strap;
                readonly Transform seat;
                Vector3 swivel,rest;
                Quaternion lies;

                public Hanger(Transform chest,Transform file,string end)
                {
                    var source=file.Find("Chest/Sling"+end);
                    if (!source) throw new System.InvalidOperationException(file.name+" has no sling "+end);
                    seat=Object.Instantiate(source,chest,false);
                    seat.name="RifleSling"+end;
                    Strap=seat.GetComponentInChildren<Renderer>(true);
                    Strap.gameObject.layer=0;
                }

                public void Fit(Transform file,Transform rifle,string end,string vest)
                {
                    var source=file.Find("Chest/Sling"+end+vest);
                    var hook=rifle.Find(end+vest);
                    if (!source || !hook) throw new System.InvalidOperationException(file.name+" has no sling "+end+vest);
                    Strap.GetComponent<MeshFilter>().sharedMesh=source.GetComponentInChildren<MeshFilter>(true).sharedMesh;
                    swivel=hook.localPosition;
                    seat.localPosition=source.localPosition;
                    lies=source.localRotation;
                    rest=rifle.localPosition+rifle.localRotation*swivel-source.localPosition;
                }

                public void Follow(Transform chest,Transform gun,bool shown)
                {
                    Strap.enabled=shown;
                    if (!shown) return;
                    var to=chest.InverseTransformPoint(gun.TransformPoint(swivel))-seat.localPosition;
                    seat.localRotation=Quaternion.FromToRotation(rest,to)*lies;
                    seat.localScale=new Vector3(1,1,to.magnitude/rest.magnitude);
                }
            }

            void Stow() => item.SetLocalPositionAndRotation(Slung.localPosition,Slung.localRotation);

            void Drop(FieldView view,Figure f,float now)
            {
                lost=true;
                whole=Loaded || Kept;
                Clear();
                empty=Object.Instantiate(item,view.root,false);
                empty.name="SpentTube";
                empty.localScale=item.lossyScale;
                empty.SetPositionAndRotation(at,turn);
                // The raid coat and the tube are painted from different sheets.
                var paint=f.Original==null ? ready.sharedMaterial : f.Original[System.Array.IndexOf(f.Renderers,ready)];
                foreach (var part in empty.GetComponentsInChildren<Renderer>(true))
                {
                    part.enabled=part.name is not ("LightCarried" or "LightStrap") && (part.name!="LightRound" || Loaded && now>=bare);
                    part.forceRenderingOff=false;
                    part.sharedMaterials=new[]{paint};
                }
                fall=new Fall(f,at,turn,new Vector3(0,Muzzle.localPosition.y,(Muzzle.localPosition.z+Tail.localPosition.z)*.5f),Grip.localPosition.z,side,
                    (Tail.localPosition.z-Muzzle.localPosition.z)*.5f,now);
            }

            // What he lets go of stays where it fell, for as long as he is on the field.
            public void Clear()
            {
                if (!empty) return;
                if (Application.isPlaying) Object.Destroy(empty.gameObject);
                else Object.DestroyImmediate(empty.gameObject);
                empty=null;
            }

            // Down from his hand onto the ground beside his knee. The hand holds it off its middle, so
            // the long end is away first. It strikes, and the rest comes down round it.
            readonly struct Fall
            {
                // How long the hand takes to open, by eye. Its weight turns it round the hand that long.
                const float Opens=.1f;

                readonly Vector3 from,to,middle,across;
                readonly Quaternion start,end;
                readonly float released,strikes,half,spin,steep,slap,pull;

                public Fall(Figure f,Vector3 at,in Quaternion turn,Vector3 middle,float grip,float radius,float half,float now)
                {
                    this.middle=middle*f.Stature;
                    this.half=half*=f.Stature;
                    from=at+turn*this.middle;
                    start=turn;
                    var floor=f.Fall.Surface;
                    var normal=floor.Normal(from,half);
                    var axis=Vector3.ProjectOnPlane(turn*Vector3.forward,normal);
                    if (axis.sqrMagnitude<=1e-5f) axis=f.Bearing*Vector3.forward;
                    // It comes to rest on its right side. Raised sights, optic and pistol grip all stand clear of the ground that way.
                    end=Quaternion.LookRotation(axis,normal)*Quaternion.Euler(0,0,90);
                    across=Vector3.Cross(normal,axis).normalized;
                    float beside=Vector3.Dot(across,from-f.DisplayPoint),room=(Takes.Thigh+Takes.Heel+radius)*f.Stature;
                    to=from+across*(Mathf.Sign(beside)*Mathf.Max(0,room-Mathf.Abs(beside)));
                    to.y=floor.ContactHeight(to,radius*f.Stature);
                    released=now;
                    // A thin rod: k² is half² / 3. Round the hand it turns by g c / (k² + c²).
                    float gyration=half*half/3,arm=(middle.z-grip)*f.Stature,drop=Mathf.Max(0,from.y-to.y);
                    spin=Shell.Gravity*arm/(gyration+arm*arm)*Opens;
                    // The low end strikes once the middle is only its own reach above the ground.
                    float early=0,late=Mathf.Sqrt(2*drop/Shell.Gravity);
                    for (int i=0;i<16;i++)
                    {
                        float t=(early+late)*.5f;
                        if (drop-.5f*Shell.Gravity*t*t>half*Mathf.Sin(Mathf.Abs(spin)*t)) early=t; else late=t;
                    }
                    strikes=late;
                    steep=Mathf.Abs(spin)*strikes;
                    // What it has of angular momentum about that end stays: k² + half² is 4 half² / 3.
                    slap=Mathf.Max(0,(half*Mathf.Cos(steep)*Shell.Gravity*strikes-gyration*Mathf.Abs(spin))/(gyration+half*half));
                    pull=.75f*Shell.Gravity*Mathf.Cos(steep)/half;
                }

                public void Pose(Transform part,float now)
                {
                    float t=Mathf.Max(0,now-released),after=t-strikes,share=after<0 ? t/strikes : 1;
                    float tilt=after<0 ? Mathf.Abs(spin)*t : Mathf.Max(0,steep-after*(slap+.5f*pull*after));
                    var point=Vector3.Lerp(from,to,share);
                    point.y=after<0 ? from.y-.5f*Shell.Gravity*t*t : to.y+half*Mathf.Sin(tilt);
                    var way=Quaternion.AngleAxis(Mathf.Sign(spin)*tilt*Mathf.Rad2Deg,across)*Quaternion.Slerp(start,end,share);
                    part.SetPositionAndRotation(point-way*middle,way);
                }
            }
        }
    }
}
