using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal static float Stroke(float t,float start,float peak,float release,float end) =>
            Mathf.SmoothStep(0,1,(t-start)/(peak-start))*Mathf.SmoothStep(0,1,(end-t)/(end-release));

        // Release the empty before the glove goes looking for the next tube.
        const float DropTube=.48f,TakeTube=.50f;

        void BindSpare(Figure f,Faction army,int side)
        {
            string model=Profile.Roster[(int)Role.AirDefense].UniformFor(army,Role.AirDefense,0).skin;
            var file=Prefab(model+"Magazine").transform;
            var slot=file.Find("Chest/SpareTube");
            var chest=System.Array.Find(f.Body.GetComponentsInChildren<Transform>(),t=>t.name=="Chest");
            var load=Object.Instantiate(file.Find("Prop/MagazineSeat"),chest,false);
            load.name="SpareTube";
            load.SetLocalPositionAndRotation(slot.localPosition,slot.localRotation);
            var parts=load.GetComponentsInChildren<MeshRenderer>();
            var paint=Team(Uniform(model).dyes[0],side);
            foreach (var part in parts)
            {
                part.name="Spare"+part.name;
                part.sharedMaterial=paint;
            }
            load.gameObject.SetActive(false);
            f.SpareTube=load;
            f.SpareHome=slot.localPosition;
            f.Add(parts);
        }

        static readonly Quaternion RoundAxis=Quaternion.Euler(0,-90,0);

        // The launcher's own round between the loader's fists: its middle where he holds it, its nose along +X.
        Transform LooseRound(Faction army,int side,out Renderer[] parts)
        {
            string model=Profile.Roster[(int)Role.AntiArmor].UniformFor(army,Role.AntiArmor,0).skin;
            var round=new GameObject("Round").transform;
            var load=Object.Instantiate(Prefab(model+"Magazine").transform.Find("Prop/MagazineSeat"),round,false);
            load.localRotation=RoundAxis*load.localRotation;
            var body=load.Find("Magazine");
            body.name="RoundBody";
            load.position+=round.position-body.TransformPoint(body.GetComponent<MeshFilter>().sharedMesh.bounds.center);
            parts=load.GetComponentsInChildren<MeshRenderer>();
            foreach (var part in parts) part.sharedMaterial=Team(Uniform(model).dyes[0],side);
            return round;
        }

        // Both shoulders must be in this frame before either arm is solved.
        (Performer man,Performer.Cue cue) offering,receiving;
        void FinishExchange()
        {
            receiving.man?.Exchange(receiving.cue,offering.man);
            if (offering.man?.Passing==true) offering.man.Exchange(offering.cue,null);
            receiving=offering=default;
        }

        // The loose load travels on the glove up close. Large tubes also
        // leave the distant silhouette when removed.
        internal sealed class MagazineKit
        {
            public readonly Transform Seat,Grip,Pouch,Bolt;
            public readonly Transform Slung,Spare,Shoulder,Cheek,Fist,Support;
            public bool Underhand => Support && Support.localPosition.y<0;
            bool open;
            public readonly Vector3? BipodRest,TripodHighRest,BeltTray,Hinge;
            public readonly Vector3 Pull,SupportShift,Tail;
            public readonly Quaternion Tilt;
            // How low the loaded magazine hangs, seen from the weapon's joint.
            public readonly float Deep;
            public bool RightFeed => BeltTray?.x<0;
            internal readonly SkinnedMeshRenderer near,far;
            internal readonly MeshRenderer loose;
            public readonly Vector3 Centre;
            internal readonly Transform prop;
            readonly Transform rim;
            readonly Vector3 eye,muzzle;

            public void Equip(Figure f)
            {
                f.Magazine=this;
                f.SightRim=rim;
                f.Muzzle=muzzle;
                f.EyeCup=eye;
            }
            readonly (int near,int far) removed,caps,bipod,tripod;
            bool raised,detached,empty;
            float extension;
            public float Scale { get; private set; }=1;

            public static MagazineKit Bind(Figure f,string model,Renderer[] parts)
            {
                foreach (var part in parts)
                {
                    if (part is not SkinnedMeshRenderer skin || part.gameObject.layer!=NearLayer) continue;
                    if (Individual.Shape(skin.sharedMesh,"MagazineOut")<0) return null;
                    var file=Resources.Load<GameObject>("Field/Models/"+model+"Magazine");
                    if (!file) throw new System.InvalidOperationException(model+" has no magazine companion");
                    return new MagazineKit(f,skin,file.transform,parts);
                }
                return null;
            }

            MagazineKit(Figure f,SkinnedMeshRenderer skin,Transform file,Renderer[] parts)
            {
                Seat=file.Find("Prop/MagazineSeat");
                var pull=file.Find("Prop/LoadPull");
                var hinge=file.Find("Prop/MagazineHinge");
                Bolt=file.Find("Prop/BoltHandle");
                var cup=file.Find("Prop/EyeCup");
                eye=cup ? cup.localPosition : default;
                near=skin;
                far=System.Array.Find(parts,r=>r is SkinnedMeshRenderer && r.gameObject.layer==FarLayer)
                    as SkinnedMeshRenderer;
                removed=Shape("MagazineOut");
                foreach (Transform spot in file.Find("Prop"))
                    if (spot.name.StartsWith("Sight")) rim=spot;
                muzzle=file.Find("Prop/Muzzle").localPosition;
                if (file.Find("Prop/Tail") is Transform rear) Tail=rear.localPosition;
                if (file.Find("Prop/SupportShift") is Transform support) SupportShift=support.localPosition;
                var tray=file.Find("Prop/BeltTray");
                if (tray) BeltTray=tray.localPosition;
                Grip=file.Find("HandL/MagazineGrip");
                Pouch=file.Find("Chest/MagazinePouch");
                var joints=skin.bones;
                var hand=System.Array.Find(joints,b=>b && b.name=="HandL");
                prop=System.Array.Find(joints,b=>b && b.name is "Prop" or "Carbine");
                var part=Seat ? Seat.Find("Magazine") : null;
                if (!prop || !hand || !Pouch || !Grip || !Bolt || !part || !pull ||
                    !part.TryGetComponent<MeshFilter>(out var mesh) || !mesh.sharedMesh)
                    throw new System.InvalidOperationException(file.name+" has incomplete reload sockets");
                Pull=pull.localRotation*Vector3.up;
                var box=mesh.sharedMesh.bounds;
                Centre=box.center;
                for (int i=0;i<8;i++) Deep=Mathf.Min(Deep,(Seat.localPosition+Seat.localRotation*box.Corner(i)).y);
                if (hinge)
                {
                    Hinge=hinge.localPosition;
                    Tilt=Quaternion.FromToRotation(Seat.localRotation*Vector3.down,Pull);
                }
                if (f.ModelRole==Role.AirDefense && prop.name=="Prop")
                {
                    Slung=file.Find("Chest/Slung");
                    Spare=file.Find("Chest/SpareTube");
                    Shoulder=file.Find("Prop/Shoulder");
                    Cheek=file.Find("Prop/Cheek");
                    Fist=file.Find("Prop/Grip");
                    Support=file.Find("Prop/Support");
                    caps=Shape("CapsOff");
                    if (!Slung || !Spare || !Shoulder || !Cheek || !Fist || !Support || !cup || !file.Find("Prop/Muzzle") ||
                        caps.near<0 || caps.far<0 || removed.far<0)
                        throw new System.InvalidOperationException(file.name+" has incomplete launcher fittings");
                }
                var rest=file.Find("Prop/BipodRest");
                if (rest)
                {
                    bipod=Shape("BipodOut");
                    if (bipod.near>=0 && bipod.far>=0) BipodRest=rest.localPosition;
                    var high=file.Find("Prop/TripodHighRest");
                    if (BipodRest.HasValue && high && cup)
                    {
                        tripod=Shape("TripodHigh");
                        if (tripod.near>=0 && tripod.far>=0) TripodHighRest=high.localPosition;
                    }
                }
                var item=new GameObject(prop.name=="Carbine" ? "CarbineMagazine" : "Magazine") { layer=Slung ? 0 : NearLayer };
                item.transform.SetParent(hand,false);
                item.transform.SetLocalPositionAndRotation(Grip.localPosition,Grip.localRotation);
                item.AddComponent<MeshFilter>().sharedMesh=mesh.sharedMesh;
                loose=item.AddComponent<MeshRenderer>();
                loose.sharedMaterial=skin.sharedMaterial;
                loose.enabled=false;
                f.Add(loose);
            }

            // The same fold on the skin up close and on the distant one.
            (int near,int far) Shape(string name) =>
                (Individual.Shape(near.sharedMesh,name),far ? Individual.Shape(far.sharedMesh,name) : -1);

            void Fold((int near,int far) shape,float weight)
            {
                near.SetBlendShapeWeight(shape.near,weight);
                if (shape.far>=0) far.SetBlendShapeWeight(shape.far,weight);
            }

            // One empty per launch. Keep the spent tubes in world space when
            // the team moves on and reuse the pair after resupply.
            Transform first,last,falling;
            Vector3 from,to;
            Quaternion start,end;
            float released,duration;
            bool removing;

            public void Discard(FieldView view,Figure f,float progress,bool carrying)
            {
                float now=(view.game.Ticks+view.tickFraction)*Skirmish.Step;
                if (removing && progress>=DropTube)
                {
                    ref var spent=ref f.EmptyTube ? ref last : ref first;
                    if (!spent)
                    {
                        spent=Object.Instantiate(loose.transform,view.root,false);
                        spent.name="SpentTube";
                        spent.GetComponent<MeshRenderer>().enabled=true;
                    }
                    falling=spent;
                    falling.localScale=loose.transform.lossyScale;
                    from=loose.transform.position;
                    start=loose.transform.rotation;
                    var floor=f.Fall.Surface;
                    var normal=floor.Normal(from,loose.GetComponent<MeshFilter>().sharedMesh.bounds.extents.z*f.Stature);
                    var axis=Vector3.ProjectOnPlane(start*Vector3.forward,normal);
                    end=Quaternion.LookRotation(axis.sqrMagnitude>1e-5f ? axis : f.Bearing*Vector3.forward,normal);
                    // Let the empty fall outside the space his knees occupy when he drops.
                    float radius=(Seat.localPosition.y-Shoulder.localPosition.y)*f.Stature;
                    var away=end*Vector3.right;
                    float across=Vector3.Dot(away,from-f.DisplayPoint);
                    float room=(Takes.Thigh+Takes.Heel)*f.Stature+radius;
                    to=from+away*(Mathf.Sign(across)*Mathf.Max(0,room-Mathf.Abs(across)));
                    to.y=floor.ContactHeight(to,radius);
                    released=now;
                    duration=Mathf.Sqrt(2*Mathf.Max(0,from.y-to.y)/Shell.Gravity);
                }
                removing=carrying && progress is >.25f and <DropTube;
                if (!falling) return;
                float t=duration>0 ? Mathf.Clamp01((now-released)/duration) : 1;
                var point=Vector3.Lerp(from,to,t);
                point.y=Mathf.Lerp(from.y,to.y,t*t);
                falling.SetPositionAndRotation(point,Quaternion.Slerp(start,end,t));
                if (t>=1) falling=null;
            }

            public void Deploy(float weight,bool high=false,float stature=1)
            {
                if (!BipodRest.HasValue) return;
                high&=TripodHighRest.HasValue;
                if (weight==extension && high==raised) return;
                // Both settings displace the same three folded legs.
                if (high!=raised && extension>0) Fold(raised ? tripod : bipod,0);
                raised=high;
                extension=weight;
                Fold(raised ? tripod : bipod,100*weight);
                if (TripodHighRest.HasValue)
                {
                    // The stand has one height, regardless of who carries it.
                    Scale=Mathf.Lerp(1,1/stature,weight);
                    prop.localScale=loose.transform.localScale=Vector3.one*Scale;
                }
            }

            public void Detach(bool take,bool spent=false,bool uncap=false)
            {
                // Both shapes move the same covers. Only one may act at a time.
                bool off=uncap && !take && !spent;
                if (Slung && open!=off)
                {
                    open=off;
                    Fold(caps,off ? 100 : 0);
                }
                if (detached==take && empty==spent) return;
                detached=take;
                empty=spent;
                Fold(removed,take || spent ? 100 : 0);
                loose.enabled=take && !spent;
            }
        }

        internal sealed partial class Performer
        {
            MagazineKit magazine => Owner.Magazine;
            float GunScale => stature*(magazine?.Scale ?? 1);
            bool Launcher => Issued.CarriesLauncher;
            internal bool Canister => Launcher && magazine?.Pull.y>.5f;
            float Insert => Owner.Belt ? .68f : .75f;
            float LoadStroke(float t) => Stroke(t,0,.14f,Launcher ? Insert : .89f,Launcher ? .94f : 1);
            internal float feed;
            bool awaitingRound;
            Vector3? offerAt;
            Quaternion offerTurn;
            public bool BetweenTubes => awaitingRound && feed>.25f || Missile && feed is >=DropTube and <TakeTube;
            internal bool interrupted;
            Touch? loadContact;
            Vector3 loadAt;
            Quaternion loadTurn;

            bool Loading(in Cue cue)
            {
                if (down || cue.Fresh)
                {
                    magazine?.Deploy(0);
                    extension=0;
                    supportShift=default;
                    fold=0;
                }
                float t=cue.ReloadSpan>0 ? cue.Reload/cue.ReloadSpan : -1;
                awaitingRound=Launcher && cue.Handover.HasValue;
                if (!Owner.PassingTube || cue.Fresh || t<feed) offerAt=null;
                // At the first tick of a tube change the clock already exists, with age zero.
                if (t<0 || t>=1 || t==0 && !Launcher)
                {
                    feed=0;
                    interrupted=false;
                    return false;
                }
                bool free=!down && !cue.Hauled && !cue.Shot && !shies && thrown>=Release+FollowThrough &&
                    Owner.Hit.Guard==0 && Owner.Hit.Shock==0 && Owner.Hit.Contact==0 &&
                    (!Owner.Belt || Owner.ModelRole==Role.Guard) &&
                    cue.Take is "Stand" or "Aim" or "Crouch" or "KneelAim" or "Prone" or "ProneAim" or "Walk" or "CrouchWalk";
                // A hand put down to brace a fall cannot recover a loose piece
                // halfway through that same exchange.
                if (cue.Fresh || t<feed) interrupted=false;
                else if (!free && handL.On==On.Load) interrupted=true;
                feed=t;
                return free && !interrupted;
            }

            // The shoulder tubes present opposite ends. The rifle pivots about
            // its butt, further out on its side when the man lies on his chest.
            (Vector3 at,Quaternion turn) ChangeWeapon(in Cue cue)
            {
                var frame=Turn.Yaw(yaw);
                bool flat=LevelOf(pose.Held)==Level.Flat;
                if (Launcher)
                {
                    // Keep the long tail outside the support shoulder while the tube comes off.
                    if (Missile)
                    {
                        float reach=(Takes.Forearm+KitRadius(Owner.WeaponRole))*stature;
                        var front=Turn.Ahead(yaw)*reach;
                        if (!flat)
                        {
                            // Work in front of the vest, then follow the loading hand back to the sight line.
                            var chest=Turn.Rot(turn[Chest],Vector3.back);
                            chest.y=0;
                            front=Vector3.Lerp(front,chest.normalized*reach,LoadStroke(feed));
                        }
                        var tail=at[Takes.ArmL]-at[Chest]+Turn.Rot(frame,Vector3.right)*KitRadius(Owner.WeaponRole)*stature;
                        tail.y=0;
                        var place=at[Chest]+front-Vector3.up*(magazine.Seat.localPosition.y*stature);
                        if (!flat) return (place,Quaternion.LookRotation(tail-front,Vector3.up));
                        var shoulder=at[Takes.ArmR];
                        var wrist=Turn.Rot(frame,hold.Right)*GunScale;
                        var arm=Vector3.ClampMagnitude(place+tail+wrist-shoulder,(Takes.UpperArm+Takes.Forearm)*stature);
                        return (shoulder+arm-wrist,frame);
                    }
                    var centre=at[Chest]+Turn.Rot(frame,new Vector3(-.15f,-.09f,flat ? -.36f : -.25f))*stature;
                    float angle=Canister ? -19 : magazine?.Pull.z>0 ? 65 : -65;
                    return (centre,Turn.Mul(frame,Quaternion.Euler(-4,angle,0)));
                }
                bool belt=Owner.Belt;
                // Tip the barrel up when drawing the magazine over the lap in cover.
                // Folding a level barrel round the edge sweeps the next man's chest.
                float pitch=Mathf.Lerp(belt ? 4 : 11,belt ? 32 : 44,behind);
                float roll=flat ? 72 : belt ? 20 : 42;
                if (!flat && magazine?.RightFeed==true) roll=-roll;
                var q=Turn.Mul(frame,Quaternion.Euler(pitch,-12,roll));
                // A stooped man needs room between the magazine well and his vest.
                var butt=at[Chest]+Turn.Rot(turn[Chest],hold.Butt-Stock*behind)*stature;
                // Prone, prop the butt on the forearm and roll the feed towards the free hand.
                if (flat) butt.y=Mathf.Max(butt.y,Floor(cue,butt)+.21f*stature);
                else if (magazine!=null)
                {
                    // On a rear feed the support wrist must fit between the well and the vest.
                    var grip=Turn.Mul(magazine.Seat.localRotation,Turn.Inv(magazine.Grip.localRotation));
                    var wrist=magazine.Seat.localPosition-Turn.Rot(grip,magazine.Grip.localPosition);
                    var ahead=Turn.Rot(turn[Chest],Vector3.back);
                    float depth=Vector3.Dot(ahead,butt-at[Chest]+Turn.Rot(q,wrist-Stock)*stature);
                    butt+=ahead*Mathf.Max(0,(ChestDepth(Owner.Person.Load)+GloveHeel)*stature-depth);
                }
                return (butt-Turn.Rot(q,Stock)*stature,q);
            }

            // The rifle keeps its own Prop and sling while both hands work the separate tube.
            // Split simulation progress by the ordinary sling, grip and shoulder blends.
            internal const float SlingTime=.55f;
            const float GripTime=.4f,ShoulderTime=LauncherSpec.ShoulderTicks*Skirmish.Step;
            internal const float TakeAt=SlingTime+GripTime,ReadyAt=TakeAt+SlingTime,ShoulderAt=ReadyAt+2*GripTime;
            float tubeLift;
            float DrawTime => tubeLift*(ShoulderAt+ShoulderTime);
            bool DiscardLight => Owner.Tube.Fired && !Owner.Tube.Kept;

            void DrawLight(LightTube tube,in Cue cue,float dt)
            {
                if (down || Rolling || throws || vaults || cue.Hauled) { tubeLift=0; return; }
                // On discharge the clock clears, but the spent tube stays up through recoil.
                float draw=!tube.Up ? 0 : tube.Fired ? 1 : tube.Draw;
                // Retrace the part of the draw he completed, at the same pace. Only a spent disposable drops.
                tubeLift=cue.Fresh || cue.Shot || draw>=tubeLift ? draw :
                    Mathf.MoveTowards(tubeLift,draw,dt/(DiscardLight ? ShoulderTime : LauncherSpec.UnslingTicks*Skirmish.Step));
                // Once the pack takes the weight, the ordinary grip and sling blends recover the rifle.
                if (!tube.Up && !DiscardLight && DrawTime<=TakeAt) tubeLift=0;
            }

            Vector3 tubePlace,drawForward;
            Quaternion tubeTurn;

            bool OnSocket(int hand,Vector3 palm,Transform socket) =>
                (at[hand]-tubePlace+(Turn.Rot(turn[hand],palm)-Turn.Rot(tubeTurn,socket.localPosition))*stature).sqrMagnitude<=.0001f;

            void ShoulderLight(LightTube tube,in Cue cue)
            {
                bool drop=DiscardLight;
                if (!drop && DrawTime<=SlingTime) return;
                float w=Mathf.SmoothStep(0,1,drop ? tubeLift : (DrawTime-ShoulderAt)/ShoulderTime);
                var axis=Barrel(lastAim,0);
                bool underhand=tube.Support.localPosition.y<0;
                var neck=LauncherNeck(underhand);
                var head=tube.Cheek.localRotation;
                var offset=SightOffset(neck,head,tube.EyeCup.localPosition);
                // Keep the tail clear of the shoulder strap even as he turns onto his own target.
                var along=Turn.Rot(Turn.Inv(turn[Chest]),Turn.Rot(axis,Vector3.forward));
                float shoulderTurn=Mathf.Atan2(-along.x,along.z)*Mathf.Rad2Deg;
                axis=SeatTube(axis,offset/stature,tube.Shoulder.localPosition.y,underhand,w,yawBack:Mathf.Clamp(28-shoulderTurn,10,15));
                var seat=at[Neck]+Turn.Rot(axis,offset);
                var shoulder=at[Takes.ArmR];
                if (drop)
                {
                    // Let a disposable fall outside his firing elbow instead of returning it to the pack.
                    var low=shoulder+Turn.Rot(axis,Vector3.left*(Takes.UpperArm+GloveLength)-Vector3.up*GloveLength)*stature;
                    tubePlace=Vector3.Lerp(low,seat,w);
                    tubeTurn=axis;
                }
                else
                {
                    tubePlace=seat;
                    tubeTurn=axis;
                    DrawFromPack(cue,tube.Slung,DrawTime,w,tube.Muzzle.localPosition,tube.Tail.localPosition,ref tubePlace,ref tubeTurn);
                    if (DrawTime<=TakeAt) return;
                }
                KickBack(ref tubePlace,ref tubeTurn);
                tube.Hold(tubePlace,tubeTurn);
                turn[Head]=Turn.Blend(turn[Head],Turn.Mul(tubeTurn,head),w);
                turn[Neck]=Turn.Blend(turn[Neck],Turn.Mul(tubeTurn,neck),w);
                at[Head]=at[Neck]+Turn.Rot(turn[Neck],Takes.Offsets[Head])*stature;
            }

            // The same path in both directions. Keep the rear outside the arm
            // until the tube is forward of the rifle hanging on his chest.
            void DrawFromPack(in Cue cue,Transform back,float seconds,float w,Vector3 muzzle,Vector3 end,
                ref Vector3 place,ref Quaternion rotation)
            {
                var shoulder=at[Takes.ArmR];
                var chest=turn[Chest];
                var from=at[Chest]+Turn.Rot(chest,back.localPosition)*stature;
                // As his chest goes down, reach ahead along the ground, not into it.
                float room=(shoulder.y-Floor(cue,shoulder))/stature;
                float prone=Mathf.SmoothStep(0,1,(Takes.UpperArm+Takes.Forearm-room)/Takes.UpperArm);
                var reach=Turn.Blend(chest,Turn.Yaw(yaw),prone);
                drawForward=Turn.Rot(reach,Vector3.back);
                // The sling crosses his left shoulder. Lift away from the pack on that
                // side, then bring the tail forward before turning the muzzle down.
                var side=at[Takes.ArmL]+Turn.Rot(chest,Vector3.right*(Takes.Forearm+GloveLength))*stature;
                var ready=shoulder+drawForward*((Takes.Forearm+GloveHeel)*stature);
                float swing=Mathf.Clamp01((seconds-TakeAt)/SlingTime);
                var clear=from+Turn.Rot(chest,new Vector3(Takes.UpperArm,0,Takes.Forearm))*stature;
                var front=side+drawForward*((Takes.Forearm+Takes.UpperArm)*stature);
                var low=swing<.5f ? Curve(from,clear,side,2*swing) : Curve(side,front,ready,2*swing-1);
                place=Vector3.Lerp(low,place,w);
                var upright=Turn.Mul(chest,Turn.About(Vector3.right,Mathf.PI*.5f));
                var path=Turn.Blend(Turn.Mul(chest,back.localRotation),upright,Mathf.SmoothStep(0,1,2*swing));
                var across=Turn.Mul(reach,Turn.Yaw(-Mathf.PI*.5f));
                // Roll the sights out as the tail passes the slung rifle.
                float twist=Mathf.SmoothStep(0,1,4*swing-1);
                path=Turn.Mul(path,Turn.About(Vector3.forward,twist*Mathf.PI*.75f));
                path=Turn.Blend(path,across,Mathf.SmoothStep(0,1,3*swing-2));
                rotation=Turn.Blend(path,rotation,w);
                if (seconds>TakeAt && w<1)
                {
                    var tip=place+Turn.Rot(rotation,muzzle)*stature;
                    var tail=place+Turn.Rot(rotation,end)*stature;
                    float lift=Mathf.Max(Floor(cue,tip)-tip.y,Floor(cue,tail)-tail.y)+KitRadius(Role.AntiArmor)*stature;
                    place.y+=Mathf.Max(0,lift);
                }

                static Vector3 Curve(Vector3 a,Vector3 b,Vector3 c,float t) =>
                    Vector3.Lerp(Vector3.Lerp(a,b,t),Vector3.Lerp(b,c,t),t);
            }

            internal void ChangeGrip()
            {
                weapon=default;
                lastL=lastR=On.Take;
                feed=extension=groundRest=0;
                supportShift=default;
                interrupted=unsling=false;
            }

            void SwitchWeapons(in Cue cue,GunnerKit pair)
            {
                if (!Launcher)
                {
                    var w=Mathf.SmoothStep(0,1,pair.Seconds/SlingTime);
                    gunPlace=Vector3.Lerp(gunPlace,at[Chest]+Turn.Rot(turn[Chest],pair.Front.localPosition)*stature,w);
                    gun=Turn.Blend(gun,Turn.Mul(turn[Chest],pair.Front.localRotation),w);
                    return;
                }
                float shoulder=Mathf.SmoothStep(0,1,(pair.Seconds-ReadyAt)/(ShoulderAt+ShoulderTime-ReadyAt));
                DrawFromPack(cue,pair.Back,pair.Seconds,shoulder,Owner.Muzzle,
                    magazine.Tail,ref gunPlace,ref gun);
            }

            Vector3 OnGun(Vector3 p) => gunPlace+Turn.Rot(gun,p)*GunScale;

            // Move consumes this wrist target through the same shoulder, elbow
            // and hand as a normal grip. The socket marks the centre of the work.
            void Reload(in Cue cue,Performer loader=null)
            {
                handR.On=On.Weapon;
                handL.On=On.Load;
                var kit=magazine;
                float t=feed;
                var frame=Turn.Yaw(yaw);
                var seat=OnGun(kit?.Seat.localPosition ?? new Vector3(0,-.072f,-.157f));
                var orient=Turn.Mul(gun,kit?.Seat.localRotation ?? Turn.None);
                Vector3 target;
                loadContact=null;
                if (Launcher)
                {
                    if (kit==null)
                    {
                        var shoulder=at[Takes.ArmL]+Turn.Rot(frame,new Vector3(.095f,.105f,.183f))*stature;
                        target=Vector3.Lerp(OnGun(new Vector3(.061f,.053f,-.098f)),shoulder,Stroke(t,.22f,.42f,.55f,.78f));
                    }
                    else
                    {
                        // Lift the full tube over the sight housing before carrying it aside.
                        float travel=Canister ? .19f : .12f;
                        var clear=seat+Turn.Rot(gun,kit.Pull)*(travel*GunScale*Stroke(t,.25f,.35f,Insert-.1f,Insert));
                        var side=at[Takes.ArmL]+Turn.Rot(frame,new Vector3(.19f,.035f,-.24f))*stature;
                        var up=Turn.Rot(gun,Vector3.up);
                        side+=up*Mathf.Max(0,.21f*GunScale-Vector3.Dot(side-seat,up));
                        target=Vector3.Lerp(clear,side,Stroke(t,.35f,.48f,.52f,Insert-.1f));
                        if (Missile && t>(loader==null ? DropTube : .25f) && t<Insert-.1f)
                        {
                            var (point,rotation)=Spare(kit,loader,t);
                            // Draw the tube out beside the arm before swinging its tail into line.
                            float take=Stroke(t,DropTube,TakeTube,.52f,Insert-.1f);
                            float around=loader==null ? 4*take*(1-take) : 0;
                            var outside=at[Takes.ArmL]+Turn.Rot(frame,Vector3.right)*(Takes.UpperArm*stature);
                            outside.y=Mathf.Max(outside.y,side.y);
                            // Lead with the forearm on the return so the wrist clears the shoulder.
                            float back=Takes.UpperArm*take-(t>TakeTube ? Takes.Forearm*(1-take) : 0);
                            outside+=Turn.Rot(turn[Chest],Vector3.forward)*(stature*back);
                            target=Vector3.Lerp(Vector3.Lerp(target,point,take),outside,around);
                            orient=Turn.Blend(Turn.Blend(orient,rotation,take),frame,around);
                        }
                        else if (!Missile && Owner.PassingTube && t<Insert-.1f)
                        {
                            // Keep the last offered pose as the loader lets go and the receiver pulls away.
                            if (loader?.Tool==Kit.Round)
                            {
                                offerTurn=Turn.Mul(loader.ToolTurn,Turn.Mul(RoundAxis,kit.Seat.localRotation));
                                offerAt=loader.ToolAt-Turn.Rot(offerTurn,kit.Centre)*GunScale;
                            }
                            if (offerAt is Vector3 point)
                            {
                                float take=cue.Handover is float left ? Mathf.SmoothStep(1,0,left/Offer) :
                                    Stroke(t,.35f,TakeTube,.52f,Insert-.1f);
                                target=Vector3.Lerp(target,point,take);
                                orient=Turn.Blend(orient,offerTurn,take);
                            }
                        }
                    }
                }
                else
                {
                    bool belt=Owner.Belt;
                    var pouch=at[Chest]+Turn.Rot(turn[Chest],kit?.Pouch.localPosition ?? new Vector3(.17f,-.135f,-.208f))*stature;
                    var stowed=Turn.Mul(turn[Chest],kit?.Pouch.localRotation ?? Turn.None);
                    if (LevelOf(pose.Held)==Level.Flat) pouch=seat+Turn.Rot(frame,new Vector3(.22f,.045f,.12f))*stature;
                    // Leave the front lug fixed until the magazine lines up with its way out.
                    float unhook=kit?.Hinge!=null ? .04f : .015f;
                    if (kit?.Hinge is Vector3 lip)
                    {
                        var rock=Turn.Blend(Turn.None,kit.Tilt,Stroke(t,.25f,.25f+unhook,Insert-unhook,Insert));
                        seat=OnGun(lip+Turn.Rot(rock,kit.Seat.localPosition-lip));
                        orient=Turn.Mul(gun,Turn.Mul(rock,kit.Seat.localRotation));
                    }
                    var axis=Turn.Rot(gun,kit?.Pull ?? Vector3.down)*GunScale;
                    var clear=seat+axis*((belt ? .106f : .155f)*Stroke(t,.25f+unhook,.35f,Insert-.09f,Insert-unhook));
                    var draw=Turn.Rot(stowed,Vector3.up)*(.11f*stature*(1-Stroke(t,.39f,.458f,Insert-.17f,Insert-.13f)));
                    float toPouch=Stroke(t,.35f,.458f,Insert-.17f,Insert-.09f);
                    target=Vector3.Lerp(clear,pouch+draw,toPouch);
                    // Swing under the trigger guard while turning the magazine or box towards the vest.
                    target+=axis*((belt ? .09f : .045f)*4*toPouch*(1-toPouch));
                    orient=Turn.Blend(orient,stowed,toPouch);
                    float reach=Stroke(t,.018f,.115f,.126f,.25f);
                    if (belt)
                    {
                        // Release the pouch, lay the belt on the tray, press it down.
                        var feedAt=kit?.BeltTray ?? new Vector3(.045f,.118f,-.133f);
                        var drawBelt=new Vector3(Mathf.Sign(feedAt.x)*.07f,-.06f,0);
                        var tray=OnGun(feedAt+drawBelt*Stroke(t,Insert,.707f,.719f,.766f));
                        target=Vector3.Lerp(target,tray,reach+Stroke(t,Insert,.737f,.791f,.86f));
                    }
                    else
                    {
                        target=Vector3.Lerp(target,pouch,reach);
                        orient=Turn.Blend(orient,stowed,reach);
                    }
                    float pull=belt ? Stroke(t,.862f,.913f,.92f,.947f) : Stroke(t,.836f,.885f,.89f,.93f);
                    var handle=OnGun((kit?.Bolt.localPosition ?? new Vector3(.03f,.061f,-.2f))+Vector3.forward*(.082f*pull));
                    float bolt=belt ? Stroke(t,.802f,.857f,.923f,.98f) : Stroke(t,.76f,.834f,.89f,.98f);
                    target=Vector3.Lerp(target,handle,bolt);
                    if (bolt>.94f) loadContact=Touch.Bolt;
                    else if (toPouch>.94f || !belt && reach>.94f) loadContact=Touch.Pouch;
                }
                var wrist=Turn.Mul(orient,Turn.Inv(kit?.Grip.localRotation ?? Turn.None));
                var held=Turn.Mul(gun,hold.LeftTurn);
                float work=LoadStroke(t);
                if (work>.94f && (target-seat).sqrMagnitude<.0009f*stature*stature)
                    loadContact=Touch.Magazine;
                loadTurn=Turn.Blend(held,wrist,work);
                var glove=Turn.Rot(loadTurn,kit?.Grip.localPosition ?? new Vector3(0,.054f,0))*stature;
                loadAt=Vector3.Lerp(OnGun(hold.Left),target-glove,work);
                if (LevelOf(pose.Held)==Level.Flat) loadAt.y=Mathf.Max(loadAt.y,Floor(cue,loadAt)+.055f*stature);
            }

            public bool Passing { get; private set; }
            public void Exchange(in Cue cue,Performer loader)
            {
                if (Launcher && handL.On==On.Load) Reload(cue,loader);
                MoveHands(cue);
            }

            (Vector3,Quaternion) Spare(MagazineKit kit,Performer loader,float t)
            {
                var carrier=loader ?? this;
                var slot=kit.Spare;
                var chest=carrier.turn[Chest];
                var place=carrier.at[Chest]+Turn.Rot(chest,slot.localPosition)*carrier.stature;
                var rotation=Turn.Mul(chest,slot.localRotation);
                var wrist=Turn.Mul(rotation,Turn.Inv(kit.Grip.localRotation));
                var grip=Turn.Rot(wrist,kit.Grip.localPosition);
                var reach=place-grip*stature-at[Takes.ArmL];
                var shift=Vector3.ClampMagnitude(reach,(Takes.UpperArm+Takes.Forearm)*stature)-reach;
                if (loader!=null)
                {
                    // The loader holds the tail, one palm on either side of the meeting point.
                    shift=Vector3.ClampMagnitude(shift,Takes.Forearm*loader.stature)*
                        Mathf.SmoothStep(0,1,(t-.35f)/(DropTube-.35f));
                    loader.Owner.SpareTube.localPosition=loader.Owner.SpareHome+Turn.Rot(Turn.Inv(chest),shift)/loader.stature;
                    if (t<.52f)
                    {
                        loader.handL.On=On.Load;
                        loader.loadTurn=wrist;
                        loader.loadContact=null;
                        loader.loadAt=place+shift-grip*loader.stature+
                            Turn.Rot(rotation,Vector3.forward)*(PalmOffset*(stature+loader.stature));
                    }
                }
                return (place+shift,rotation);
            }

            void ServeTube()
            {
                // Put weight on the front knee before reaching for the tube.
                var hand=Owner.MortarGrip;
                float over=Mathf.Clamp((at[Hips].y-hand.y)/stature+.9f,.4f,1.1f);
                Bow((over-Bent())*Owner.MortarWeight,.5f,.4f,.1f);
                var to=hand-at[Takes.ArmR];
                float reach=to.magnitude-(Takes.UpperArm+Takes.Forearm+.03f)*stature;
                if (reach>0) Shift(to.normalized*Mathf.Min(.22f,reach)*Owner.MortarWeight);
            }

            bool boundTools;
            public Vector3 ToolTip => Owner.Tool.part.TransformPoint(End(Tool));

            void WriteTool(FieldView view,ref (Kit kind,Transform part) held,Kit kind,Vector3 position,Quaternion rotation)
            {
                if (held.kind!=kind)
                {
                    if (held.part) ShowTool(held.part,held.kind,false);
                    held=(kind,null);
                    if (kind==Kit.None) return;
                    var chest=bones[Chest];
                    var name=kind.ToString();
                    held.part=chest.Find(name);
                    if (held.part) ShowTool(held.part,kind,true);
                    else held.part=view.AttachKit(Owner,chest,name);
                }
                if (kind!=Kit.None) held.part.SetPositionAndRotation(position,rotation);
            }

            // The spade and the mallet are part of the skin, so they shrink out of sight.
            static void ShowTool(Transform part,Kit kind,bool shown)
            {
                if (kind is Kit.Spade or Kit.Mallet) part.localScale=Vector3.one*(shown ? 1 : .0001f);
                else part.gameObject.SetActive(shown);
            }

            public void WriteKit(FieldView view)
            {
                if (!boundTools)
                {
                    // Sampling the grips resets their scale.
                    foreach (var kind in new[]{Kit.Spade,Kit.Mallet})
                        if (Tool!=kind && bones[Chest].Find(kind.ToString()) is { } part) ShowTool(part,kind,false);
                    boundTools=true;
                }
                WriteTool(view,ref Owner.Tool,Tool,ToolAt,ToolTurn);
                WriteTool(view,ref Owner.OtherTool,Other,OtherAt,OtherTurn);
                if (magazine==null) return;
                bool changing=handL.On==On.Load;
                if (Missile) magazine.Discard(view,Owner,Owner.EmptyTube ? 1 : feed,changing);
                magazine.Detach(changing && feed>.25f && feed<Insert,Missile && Owner.EmptyTube || BetweenTubes,carriage!=Carriage.Slung);
                if (!changing) return;
                float grip=Stroke(feed,.16f,.25f,Insert,Insert+.09f);
                if (grip<=0) return;
                for (int i=0;i<4;i++)
                {
                    if (!fingers[i]) continue;
                    float angle=(Owner.Belt || Canister ? 24 : i<2 ? 53 : 60)+4*(i%2);
                    fingers[i].localRotation=Turn.Blend(hold.Finger[i],Turn.About(Vector3.forward,angle*Mathf.Deg2Rad),grip);
                }
            }

            float extension,fold,sighted,groundRest;
            Vector3 supportShift,withdraw;
            bool tall;
            Vector2 tripodAxis;

            const float Wall=.22f; // Art/district.py, Shell.t
            Vector3 sashLean;
            // Keep the bearing. Move the shoulder only as far as the barrel needs through both faces of the frame.
            Vector3 WindowPivot()
            {
                const float Frame=.065f,Proud=.03f; // Art/district.py, FRAME and PROUD
                var n=Owner.TuckNormal;
                var muzzle=OnGun(Owner.Muzzle);
                var height=Vector3.up*((Owner.PortHeight-muzzle.y)*raise);
                var tip=muzzle-Owner.Sash;
                float radius=KitRadius(Owner.WeaponRole)*GunScale;
                float reach=Vector3.Dot(tip,n);
                if (reach<=-Wall-radius) return height;
                var barrel=tip-(gunPlace-Owner.Sash);
                float depth=Vector3.Dot(barrel,n);
                if (depth<=0) return height;
                var side=Vector3.Cross(n,Vector3.up);
                float end=Vector3.Dot(tip,side),span=Vector3.Dot(barrel,side);
                float inner=end-span*Mathf.Clamp01((reach+Wall+radius)/depth);
                // Include the end cap when a short barrel finishes inside the frame.
                float outer=end-span*Mathf.Clamp((reach-Proud-radius)/depth,-radius/barrel.magnitude,1);
                float room=Owner.SashHalf-Frame-radius;
                float centre=(inner+outer)*.5f;
                float play=Mathf.Max(0,room-Mathf.Abs(outer-inner)*.5f);
                return height+side*(Mathf.Clamp(centre,-play,play)-centre);
            }

            // Turning down the aisle, pivot the barrel about the hands until the tip is inside the room.
            void ClearWall()
            {
                var n=Owner.TuckNormal;
                var tip=OnGun(Owner.Muzzle);
                float through=Vector3.Dot(tip-Owner.Sash,n)+Wall+KitRadius(Owner.WeaponRole)*GunScale;
                if (through<=0) return;
                var grip=(hold.Left+hold.Right)*.5f;
                var centre=OnGun(grip);
                var shaft=tip-centre;
                float outwards=Vector3.Dot(shaft,n);
                if (outwards<=0) { gunPlace-=n*through; return; }
                float room=Mathf.Max(0,outwards-through);
                // Sweep down, retaining the component along the wall, even when crossing its normal.
                var clear=shaft+n*(room-outwards);
                clear.y=-Mathf.Sqrt(Mathf.Max(0,shaft.y*shaft.y+outwards*outwards-room*room));
                gun=Turn.Mul(Turn.Between(shaft.normalized,clear.normalized),gun);
                gunPlace=centre-Turn.Rot(gun,grip)*GunScale-n*Mathf.Max(0,through-outwards);
            }

            // Fit the weapon and move his weight with it before either grip
            // or leg is solved. Only the gunner has a stand on his own skin.
            void RestWeapon(in Cue cue,float dt)
            {
                groundRest=0;
                if ((Owner.WindowBlend || Owner.SashHalf>0 && Owner.Rise>0) &&
                    (carriage<Carriage.Slung || sashLean!=default))
                {
                    // Roll the long gun along the inside face while crouching.
                    var n=Owner.TuckNormal;
                    if (Owner.TuckWeight>0 && carriage<Carriage.Slung && !Missile)
                    {
                        // The fore-end belongs on his left. Centre the two wrists on the vest,
                        // not on his feet, which stay behind him when he leans over the sill.
                        var along=Vector3.Cross(n,Vector3.up);
                        var front=Turn.Rot(turn[Chest],Vector3.back);
                        var centre=at[Chest]+(n+along*Vector3.Dot(front,along))*((ChestDepth(Owner.Person.Load)+Sleeve)*stature);
                        var grip=(hold.Left+hold.Right)*.5f;
                        // Draw the shoulders back with the grips so the barrel lies along the wall.
                        float inset=Mathf.Max(0,Vector3.Dot(centre-root,n)-.22f*stature);
                        var retreat=n*(inset*Owner.TuckWeight);
                        Shift(-retreat);
                        gunPlace-=retreat;
                        centre-=retreat;
                        var across=Barrel(along,.25f);
                        var middle=Vector3.Lerp(OnGun(grip),centre,Owner.TuckWeight);
                        gun=Turn.Blend(gun,across,Owner.TuckWeight);
                        gunPlace=middle-Turn.Rot(gun,grip)*GunScale;
                    }
                    if (carriage==Carriage.Shoulder || sashLean!=default)
                    {
                        bool aiming=Owner.WindowBlend && carriage==Carriage.Shoulder;
                        float lift=Owner.PortHeight-OnGun(Owner.Muzzle).y;
                        float exposure=aiming ? Owner.Rise*raise : 0;
                        // Unload the last lean as he ducks, even if the tube is already on its sling.
                        if (aiming && (Owner.SashHalf<=0 || !SightedRifle)) sashLean.y=Mathf.Clamp(lift,-.22f,.22f)*raise;
                        float support=Owner.Rise*sashLean.y;
                        // A launcher fires beside the mounted gun. Shift the man's
                        // weight with the tube and leave both boots on the deck.
                        var across=sashLean*Mathf.SmoothStep(0,1,Owner.Rise);
                        across.y=0;
                        if (aiming && Owner.MountEdge!=default)
                        {
                            var side=Owner.MountEdge.normalized;
                            float gap=Vector3.Dot(gunPlace-Owner.DisplayPoint-Owner.MountEdge,side);
                            var palm=hold.Left+Turn.Rot(hold.LeftTurn,Vector3.up*PalmOffset);
                            gap+=Mathf.Min(0,Vector3.Dot(OnGun(palm)-gunPlace,side));
                            // Finish moving sideways before the rising tube overlaps
                            // the mount. The last radius of lift needs full clearance.
                            float radius=KitRadius(Owner.WeaponRole)*GunScale;
                            float clear=Mathf.SmoothStep(0,1,2-lift*(1-exposure)/radius);
                            across=side*(Mathf.Max(0,radius-gap)*Mathf.Max(exposure,clear));
                        }
                        var shift=across+Vector3.up*support;
                        if (Owner.SashHalf>0 && across!=default)
                        {
                            // Share the lean from the ankles to the chest. Keep the sight level.
                            var back=at[Chest]-at[Spine];
                            var bend=Turn.Between(Vector3.up,(Vector3.up*(at[Chest].y-root.y)+across).normalized);
                            LeanTrunk(bend,Turn.Inv(bend));
                            shift+=back-Turn.Rot(bend,back);
                        }
                        Shift(shift);
                        float rise=aiming ? lift*exposure : support;
                        if (Owner.WindowBlend && (support>0 || across!=default))
                        {
                            float reach=PortReach();
                            float lower=across==default ? Mathf.Min(support,reach) : reach;
                            Shift(Vector3.down*lower);
                            // At a high slit the arms finish the lift after the legs straighten.
                            if (Owner.SashHalf>0) rise-=Mathf.Max(0,lower-Owner.PortLift);
                        }
                        gunPlace+=across+Vector3.up*rise;
                    }
                }
                var bags=Owner.Bags;
                var kit=magazine;
                bool still=cue.Velocity.sqrMagnitude<.0484f && !shies && !throws && act<0 && carriage<Carriage.Slung;
                // A planted yoke fixes the firing line. Fold the barrel only after
                // taking the gun off the bags, never about a point already bent sideways.
                bool fromBags=Owner.ModelRole==Role.Guard && (bags.Radius>0 || supportShift!=default);
                if (fromBags && kit?.BipodRest is Vector3 restAt)
                {
                    var rest=OnGun(restAt);
                    var offset=bags.Radius>0 ? bags.Closest(rest.Ground())-rest.Ground() : default;
                    float press=1-Mathf.InverseLerp(bags.Radius+.14f,bags.Radius+.25f,offset.magnitude);
                    float load=still && carriage==Carriage.Shoulder && feed==0 && bags.Radius>0 ?
                        press*Mathf.SmoothStep(0,1,(behind*rise*raise-.38f)/.62f) : 0;
                    extension=cue.Fresh ? load : Mathf.MoveTowards(extension,load,dt*5);
                    kit.Deploy(extension);
                    var slide=offset-Vector2.ClampMagnitude(offset,bags.Radius*.68f);
                    var target=load>0 ? Vector3.ClampMagnitude(slide.World(bags.Top-rest.y),.24f)*extension : default;
                    supportShift=cue.Fresh ? target : Vector3.MoveTowards(supportShift,target,dt*1.4f);
                    gunPlace+=supportShift;
                    Shift(supportShift);
                    float excess=Mathf.Max(Short(Takes.LegL,left),Short(Takes.LegR,right));
                    if (excess>0 && supportShift.y>0) Shift(Vector3.down*Mathf.Min(supportShift.y,excess));
                }
                if (bags.Radius>0 && carriage<Carriage.Slung || fold!=0 || withdraw!=default) ClearLip(bags,cue,dt);
                if (fromBags || kit?.BipodRest is not Vector3 feet) return;

                bool tripod=Launcher && kit.TripodHighRest.HasValue;
                bool open=still && Owner.Pair is not { Switching:true } && cue.Ground!=null && !cue.Tight && bags.Radius==0 && !Owner.OnBank;
                var level=LevelOf(pose.Held);
                // Passing through a knee on the way down must never raise the stand.
                bool high=open && tripod && !cue.Prone && level==Level.Knee && cue.Take is ("Crouch" or "KneelAim");
                bool low=open && level==Level.Flat && cue.Take is ("Prone" or "ProneAim") && (tripod || feed==0);
                bool deploy=high || low;
                if (extension==0 && deploy)
                {
                    tall=high;
                    tripodAxis=default;
                }
                float want=deploy && high==tall ? 1 : 0;
                extension=cue.Fresh || cue.Ground==null ? want : Mathf.MoveTowards(extension,want,dt*(want>0 ? 4 : 7));
                float weight=Mathf.SmoothStep(0,1,extension);
                kit.Deploy(weight,tall,stature);
                if (weight<=0) return;
                if (tripod)
                {
                    RestTripod(cue,tall ? kit.TripodHighRest.Value : feet,weight,dt);
                    return;
                }
                // The bipod can roll across the slope without changing the aim.
                var normal=cue.Ground.Normal(OnGun(feet),.25f*stature);
                var z=Turn.Rot(gun,Vector3.forward);
                var x=Vector3.Cross(normal,z).normalized;
                gun=Turn.Blend(gun,Turn.Basis(x,Vector3.Cross(z,x),z),weight);
                var foot=OnGun(feet);
                float start=foot.y;
                if (Owner.ModelRole==Role.Guard)
                {
                    groundRest=weight;
                    gunPlace+=Rise(at[Neck],(Floor(cue,foot)-start)*weight);
                    foot=OnGun(feet);
                }
                // The shoulders already took part of the lift. Blend from the original height only once.
                gunPlace.y+=Mathf.Lerp(start,Floor(cue,foot),weight)-foot.y;
            }

            void RestTripod(in Cue cue,Vector3 feet,float weight,float dt)
            {
                // With his cheek off the sight to change the tube, the stand
                // stays put. All three feet share the slope under the yoke.
                bool aim=carriage==Carriage.Shoulder && cue.Aiming && feed==0;
                if (aim || tripodAxis==default)
                    tripodAxis=aim ? lastAim.Ground() : Turn.Ahead(yaw).Ground();
                sighted=cue.Fresh ? (aim ? 1 : 0) : Mathf.MoveTowards(sighted,aim ? 1 : 0,dt*6);
                var heading=Turn.Yaw(Turn.Bearing(tripodAxis));
                var eye=tall ? new Vector3(-.12f,0,-.26f) : new Vector3(-.015f,0,-.455f);
                var cup=Owner.EyeCup+Vector3.forward*.035f;
                var line=root+Turn.Rot(heading,eye)*stature;
                var normal=cue.Ground.Normal(line,.5f);
                var x=Vector3.Cross(normal,Turn.Rot(heading,Vector3.forward)).normalized;
                var q=Turn.Basis(x,normal,Vector3.Cross(x,normal));
                var place=line+Turn.Rot(tall ? q : heading,feet-cup);
                place.y=Floor(cue,place);
                var origin=place-Turn.Rot(q,feet);
                var sight=origin+Turn.Rot(q,cup);
                var head=Turn.Mul(q,hold.Head);
                var pupil=at[Neck]+(Turn.Rot(Turn.Blend(turn[Chest],head,.5f),Takes.Offsets[Head])+
                    Turn.Rot(head,new Vector3(-.0315f,.082f,-.11f)))*stature;
                var seat=at[Hips];
                if (tall)
                {
                    seat=root+Turn.Rot(heading,new Vector3(-.03f,0,.062f))*stature;
                    seat.y=sight.y-.59f*stature;
                }
                var lean=Vector3.ClampMagnitude(sight-pupil,tall ? .19f : .035f);
                Shift(Vector3.Lerp(seat-at[Hips],lean,sighted)*weight);
                // Bring the support shoulder around the sight housing.
                turn[Takes.ClavicleL]=Turn.Mul(Turn.About(normal,19*Mathf.Deg2Rad*weight),turn[Takes.ClavicleL]);
                Join(Takes.ArmL);
                gunPlace=Vector3.Lerp(gunPlace,origin,weight);
                gun=Turn.Blend(gun,q,weight);
            }

            // Sight over the near edge from the shoulder before blending into aim.
            Vector3 OverLip(Quaternion chest,Vector3 butt)
            {
                var wall=Owner.Bags;
                if (wall.Radius<=0) return lastAim;
                var stock=at[Chest]+Turn.Rot(chest,butt)*stature;
                var normal=Vector2.Perpendicular(wall.Along);
                float depth=Vector2.Dot(wall.At-stock.Ground(),normal);
                float toward=Vector2.Dot(lastAim.Ground(),normal)*Mathf.Sign(depth);
                float room=Mathf.Max(.05f,Mathf.Abs(depth)-wall.Radius-KitRadius(Owner.WeaponRole)*stature);
                if (room>=GunScale*(Stock.z-Owner.Muzzle.z)*toward) return lastAim;
                float slope=(wall.Top-stock.y)*toward/room;
                return slope>lastAim.y ? lastAim.Ground().World(slope).normalized : lastAim;
            }

            // Fold only the part of the barrel below the crest. As the muzzle
            // comes over it, unwind the turn instead of snapping straight.
            void ClearLip(in ContactShape bags,in Cue cue,float dt)
            {
                bool free=climbs || cue.Shot || (cue.Prone || riseSpeed>0) && carriage==Carriage.Shoulder ||
                    Owner.Releasing || bags.Radius<=0 || carriage>=Carriage.Slung || extension>0;
                float radius=KitRadius(Owner.WeaponRole)*stature;
                float top=bags.Top+radius;
                var tip=OnGun(Owner.Muzzle);
                var breech=gunPlace;
                var normal=Vector2.Perpendicular(bags.Along);
                if (Vector2.Dot(bags.At-root.Ground(),normal)<0) normal=-normal;
                float target=0,turning=Turn.Wrap(cue.Facing-yaw);
                bool alongside=false;
                if (!free && Mathf.Min(breech.y,tip.y)<top)
                {
                    if (tip.y>top) tip=Vector3.Lerp(breech,tip,Mathf.InverseLerp(breech.y,tip.y,top));
                    float a=Vector2.Dot(breech.Ground()-bags.At,bags.Along);
                    float b=Vector2.Dot(tip.Ground()-bags.At,bags.Along);
                    if (Mathf.Min(a,b)<=bags.Half+radius && Mathf.Max(a,b)>=-bags.Half-radius)
                    {
                        alongside=true;
                        // Leave a palm's width for the hands to follow the turn.
                        float roomAtGrip=Vector2.Dot(bags.At-breech.Ground(),normal)-bags.Radius-radius-.08f*stature;
                        target=Tuck((tip-breech).Ground(),normal,roomAtGrip,turning);
                    }
                }
                // Draw in as the muzzle drops, faster while he turns towards the bags. Unfold faster to meet the shot on the way up.
                fold=cue.Fresh ? target : Mathf.MoveTowards(fold,target,dt*(target==0 || Mathf.Abs(turning)>.5f ? 7 : 4));
                if (fold!=0)
                {
                    var turnIn=Turn.Yaw(fold);
                    gun=Turn.Mul(turnIn,gun);
                    tip=breech+Turn.Rot(turnIn,tip-breech);
                }
                // When the muzzle reaches the bags before he has turned it,
                // draw back by up to one stock length and ease it out again.
                var face=bags.At;
                float depth=bags.Radius+radius+.002f;
                float Room(Vector3 end) => Mathf.Min(Vector2.Dot(face-gunPlace.Ground(),normal),
                    Vector2.Dot(face-end.Ground(),normal))-depth;
                var tuck=alongside ? normal.World(0)*Mathf.Clamp(-Room(tip),0,Stock.z*GunScale) : Vector3.zero;
                float speed=tuck.sqrMagnitude>withdraw.sqrMagnitude ? 3.8f : 1.6f;
                withdraw=cue.Fresh ? tuck : Vector3.MoveTowards(withdraw,tuck,dt*speed);
                gunPlace-=withdraw;
                if (!covered && fold==0 && withdraw==default) return;

                // Leave both forearms room when the stock draws back. Move the grips together.
                var ahead=Turn.Rot(Turn.Blend(turn[Chest],gun,OnSight),Vector3.back);
                float room=.19f*stature;
                float Clearance(Vector3 wrist)
                {
                    float forward=Vector3.Dot(wrist,ahead);
                    return room-(wrist.sqrMagnitude-forward*forward)/(2*room)-forward;
                }
                float need=Mathf.Max(Clearance(OnGun(hold.Left)-at[Takes.ArmL]),Clearance(OnGun(hold.Right)-at[Takes.ArmR]));
                if (need<=0) return;
                var extend=ahead*need;
                tip=OnGun(Owner.Muzzle);
                if (extend.y<0) extend.y=Mathf.Max(extend.y,Mathf.Min(0,Floor(cue,tip)+.05f*stature-tip.y));
                if (alongside)
                {
                    // Lowering the wrists brings more of an upturned barrel below the crest.
                    if (tip.y+extend.y>top)
                        tip=Vector3.Lerp(gunPlace,tip,Mathf.InverseLerp(gunPlace.y,tip.y,top-extend.y));
                    extend-=normal.World(0)*Mathf.Max(0,Vector2.Dot(extend.Ground(),normal)-Mathf.Max(0,Room(tip)));
                }
                gunPlace+=extend;
            }

            float Tuck(Vector2 barrel,Vector2 normal,float room,float turning)
            {
                float reach=barrel.magnitude;
                if (reach<=.001f || room>=reach) return 0;
                float angle=Turn.Wrap(Turn.Bearing(barrel)-Turn.Bearing(normal));
                // Draw the stock in for the last few centimetres rather than
                // pointing straight along the line of men.
                float limit=Mathf.Min(75*Mathf.Deg2Rad,Mathf.Acos(Mathf.Clamp01(room/reach)));
                // Turning towards the bags he starts before the barrel gets there.
                float faced=angle+turning;
                if (Mathf.Min(Mathf.Abs(angle),Mathf.Abs(faced))>=limit) return 0;
                // Prefer the support side if it can clear in one turn. Keep that side through the lift.
                const float arc=1.65f;
                float side=Mathf.Abs(fold)>.1f ? Mathf.Sign(fold) : faced+limit>arc ? 1 : -1;
                // It swings past the bags to the other side only while, drawn back a stock's length, it clears them.
                if (Mathf.Abs(fold)<=.1f && side*angle<0 && room+Stock.z*GunScale<reach) side=-side;
                return side*Mathf.Clamp(limit-side*angle,0,arc);
            }

            public (Vector3 heel,Vector3 toe) SoleEnds(bool isLeft)
            {
                ref readonly var foot=ref isLeft ? ref left : ref right;
                var shift=at[isLeft ? Takes.FootL : Takes.FootR]-foot.Ankle;
                return (Sole(foot,1)+shift,Sole(foot,3)+shift);
            }
        }

        // Scratch plane for a single horizontal tread or the top of a wall.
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

        // Draw contact only where the finished pose actually bears weight.
        void ShadeSupport(Figure f)
        {
            if (contactBlend<=0) return;
            var surface=f.Fall.Surface;
            float amount=f.Opacity*contactBlend*footing.Contrast;
            float scale=f.Stature;
            var man=f.Act;
            bool bank=f.OnBank && !HeldContact(f);
            Boot(Takes.ShinL);
            Boot(Takes.ShinR);
            var hips=man.At(Takes.Hips);
            if (hips.y-surface.Floor(hips)>.5f*scale) return;
            var chest=man.At(Takes.Chest);
            Shadow(hips,chest,.34f,.235f,.62f);
            Shadow(chest,man.At(Takes.Neck),.28f,.21f,.54f);
            for (int arm=Takes.ArmL;arm<=Takes.ArmR;arm+=Takes.ArmR-Takes.ArmL)
            {
                var elbow=man.At(arm+1);
                var wrist=man.At(arm+2);
                Shadow(man.At(arm),elbow,.15f,.092f,.42f);
                Shadow(elbow,wrist,.125f,.078f,.49f);
                Shadow(wrist,man.Palm(arm+2),.105f,.067f,.61f);
            }

            void Boot(int shin)
            {
                var (rear,fore)=man.SoleEnds(shin==Takes.ShinL);
                var ground=surface;
                bool a=false,b=false;
                float back=bank ? surface.WalkFloor(rear,out a) : surface.Floor(rear);
                float tip=bank ? surface.WalkFloor(fore,out b) : surface.Floor(fore);
                if (bank)
                {
                    var at=Mathf.Abs(rear.y-back)<Mathf.Abs(fore.y-tip) ? rear.Ground().World(back) : fore.Ground().World(tip);
                    if (a || b || at.y>surface.Floor(at)+.01f)
                    {
                        contactPlane.Sample(game.Map,at,true,0,true);
                        ground=contactPlane;
                    }
                }
                float load=SoleContact(ref rear,ref fore,back,tip,scale);
                if (load>0) effects.Contact(ground,rear,fore,.112f*scale,0,amount*.58f*load);
                if (a || b) return;
                var knee=man.At(shin);
                float press=Mathf.SmoothStep(1,0,((knee.y-surface.Floor(knee))/scale-.13f)/.14f);
                if (press>0) Shadow(knee,Vector3.Lerp(knee,man.At(shin+1),.45f),.154f,.115f,.55f*press);
            }

            void Shadow(Vector3 a,Vector3 b,float radius,float depth,float alpha) =>
                effects.Contact(surface,a,b,radius*scale,depth*scale,amount*alpha);
        }
    }
}
