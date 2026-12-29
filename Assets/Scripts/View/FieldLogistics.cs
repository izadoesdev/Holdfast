using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // The two skids queue on the bed, then cross the lowered gate in order.
        internal readonly struct FreightPose
        {
            public static readonly FreightPose Stowed=new(0,false,false);
            public static readonly FreightPose HalfBed=new(0,false,false,single:true);
            public readonly bool Single;
            public readonly int Retained;
            public readonly float Back, Front, BackAcross, FrontAcross;
            public readonly float Gate, Cover, Raise, Roll, CartFade, CargoFade;
            // After a split delivery only the returning skid still counts as payload.
            public float Weight => Single || Retained==1 ? 1-FrontAcross : 1-(BackAcross+FrontAcross)*.5f;

            public FreightPose(float t,bool edge,bool pickup,float received=0,bool single=false,int retained=0,float away=0)
            {
                // Run the path backwards for pickup. A returning truck can
                // spend 17 s at the pad; the last 3 s are common to all loads.
                float first=edge ? .74f : pickup ? .36f : .44f;
                float second=edge ? .79f : pickup ? .46f : .58f;
                Single=single;
                Retained=retained;
                Back=Ease(.18f,first,t);
                Front=Ease(.23f,second,t);
                BackAcross=single ? 0 : Ease(first,edge ? .94f : pickup ? .59f : .78f,t);
                FrontAcross=Ease(second,pickup ? .72f : 1,t);
                float close=retained>0 ? Mathf.Max(0,received-.6f) : received;
                Gate=Mathf.Clamp01(Mathf.Min(1,t*5.5f)-close*2.6f);
                if (pickup) Gate*=Mathf.Clamp01((1-t)*4.5f);
                // The skids pass beneath the roller, so the canvas takes as long as they roll along the bed.
                Cover=Mathf.Clamp01(1-t/second);
                Raise=Ease(.06f,first-.025f,t)*(1-(pickup ? Ease(.73f,1,t) : Ease(0,1.18f,close)));
                Roll=.59f*(1-Ease(0,.24f,t))+1.86f*(pickup ? Ease(1,1.92f,t) : Ease(1.16f,4.5f,received));
                if (edge && received>0) Roll=2*RoadUser.HalfWidth*Ease(0,.85f,received);
                CargoFade=Mathf.Max(pickup ? Ease(1.73f,1.92f,t) : Ease(4.5f,5.5f,received),Ease(0,1,away));
                CartFade=Mathf.Max(CargoFade,1-Ease(0,.16f,t));
                // Roll any surplus back before the gate closes. The front
                // skid is nearest the bed and stays aboard on a split load.
                if (retained>0)
                {
                    float stow=Ease(0,.6f,received);
                    FrontAcross=1-stow;
                    Front*=1-stow;
                    if (retained==2)
                    {
                        BackAcross=1-stow;
                        Back*=1-stow;
                    }
                    Cover=Ease(0,1,close);
                }
            }

            static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,(t-a)/(b-a));

            // Last short travel onto the deck, or back onto the bed on pickup.
            public static bool Landed(float before,float after) =>
                before<.96f && after>=.96f || before>.04f && after<=.04f;
        }

        // What the lift at a bay shows. Never lower or take away a load
        // on the strength of the countdown alone: the truck can still be lost.
        internal struct FreightStop
        {
            public FreightPose Pose;
            public Vector2 Bay, Aft, RollDirection;
            public bool Handling, Received, Stranded;
            // Time since the hit that left the lift standing beside the wreck.
            public float Since;
            // Even the smallest load takes this long to cross the gate.
            const float Quickest=1.7f, Shown=5.5f;
            bool docked, halted, pickup, single;
            int deliveries, due, handedOver;
            Site host;
            float whole, progress, away, seen, ended;
            public bool Active => docked || halted || Stranded || Received || Pose.Retained>0;
            // A split delivery can start home while the last skid still
            // straddles the two rigs. Neither end can be culled on its own.
            public bool Coupled => docked || halted || Stranded || Pose.Retained>0 && Pose.FrontAcross>0;

            void Dock(Vector2 bay,Vector2 aft,Site at)
            {
                docked=true;
                host=at;
                Received=halted=false;
                Bay=bay;
                RollDirection=Aft=aft;
            }

            // What the load goes to stands right behind the cart, and the truck pulls out ahead of it.
            // It leaves along the front, on the side away from the middle.
            void Receive()
            {
                Received=true;
                var side=Vector2.Perpendicular(Aft);
                RollDirection=side*Mathf.Sign(Vector2.Dot(side,Bay-host.SupplyPoint));
            }

            // The scheduled delivery to the main base runs by its own clock.
            public void Arrival(Skirmish game,Force owner,float fraction)
            {
                var arrival=owner.Inbound;
                var yard=owner.Sites[0];
                bool standing=arrival.State==Freight.Unloading;
                Handling=standing && !yard.Lost;
                if (standing)
                {
                    Dock(arrival.Position,-arrival.Direction,yard);
                    deliveries=arrival.Deliveries;
                    // Age a confirmed receipt from the transfer, not from
                    // the first frame rendered after a fast-forward.
                    due=game.Ticks+arrival.UnloadLeft;
                    Pose=new FreightPose(arrival.UnloadProgress(fraction),true,false);
                    return;
                }
                if (docked)
                {
                    docked=false;
                    if (!yard.Lost && arrival.Deliveries==deliveries+1) Receive();
                }
                Clear(yard.Lost ? Shown : (game.Ticks-due+fraction)*Skirmish.Step,true,false);
            }

            // A base's own truck, by what it really hands over.
            public void Serve(in Motion truck,Section unit,float now)
            {
                float step=Mathf.Max(0,now-seen)*Skirmish.Step;
                seen=now;
                var line=unit.Supply;
                Stranded=truck.Dead && (docked || halted || Stranded);
                // The last hand-over still runs for a moment after the truck is sent for its next load. A pickup starts with a new one.
                if (docked && !pickup && line?.Stage!=SupplyStage.Loading) handedOver=unit.TransferUntil;
                Handling=!truck.Dead && truck.Transferring && (line?.Loading==true ? line.Stage==SupplyStage.Loading && unit.TransferUntil>handedOver :
                    line?.Stage==SupplyStage.Unloading && line.Destination!=null);
                if (Stranded)
                {
                    // Nobody finishes the job. Each skid stays where the hit caught it.
                    Since=(now-truck.DamageTick)*Skirmish.Step;
                    return;
                }
                int half=unit.Capacity/2;
                if (Handling && (!docked || pickup!=line.Loading))
                {
                    Dock(truck.Position,-truck.Facing,line.Loading ? line.Source : line.Destination);
                    pickup=line.Loading;
                    int room=line.Destination==null ? unit.Capacity : line.Destination.Goal-line.Destination.Ammo;
                    int load=Mathf.Min(pickup ? unit.Capacity : unit.Reserve,room);
                    single=pickup ? load<=half : Pose.Single;
                    whole=Mathf.Max(1,pickup ? load-unit.Reserve : load);
                    progress=step=0;
                }
                if (docked && !Handling && (line==null || pickup && line.Loading))
                {
                    // Half a second's grace for a job called off. Another order often follows.
                    docked=false;
                    halted=true;
                    away=-1;
                }
                if (docked)
                {
                    progress=Mathf.Min(1,progress+step*(Handling ?
                        Mathf.Min(1/Quickest,Skirmish.FreightPerSecond/whole) : 1/Quickest));
                    // The last skid is aboard half a second before the crew is done. The canvas it closed stays shut until then.
                    if (Handling || progress<1 || pickup && truck.Transferring) { Show(); return; }
                    docked=false;
                    if (!pickup) Receive();
                    ended=now;
                    // The surplus goes back on the bed.
                    if (Received) Pose=new FreightPose(1,false,false,0,single,
                        unit.Reserve==0 ? 0 : single || unit.Reserve<=half ? 1 : 2);
                }
                if (halted && (away+=step*2)<1) { Show(); return; }
                halted=false;
                Clear((now-ended)*Skirmish.Step,false,unit.Reserve>0 && unit.Reserve<=half);
            }

            void Show() => Pose=new FreightPose(pickup ? 1-progress : progress,false,pickup,single:single,away:halted ? away : 0);

            void Clear(float age,bool edge,bool light)
            {
                if ((Received || Pose.Retained>0) && age<Shown)
                {
                    Pose=new FreightPose(1,edge,false,Mathf.Max(0,age),Pose.Single,Pose.Retained);
                    return;
                }
                Received=false;
                Pose=light ? FreightPose.HalfBed : FreightPose.Stowed;
            }
        }

        // A delivery truck brings its own crew and a mechanic for the lift.
        Figure Supplier(int side,int key)
        {
            var truck=Create(Profile.Roster[(int)Role.Hauler],side,key);
            Enlist(truck,side,key);
            truck.Vehicle.Lift=new FreightLift(this,truck.Vehicle,side,key);
            return truck;
        }

        void Deliveries(Force owner,ref Figure incoming,float phase,float dt)
        {
            bool show=owner==game.Own || RevealEnemies;
            var stats=Profile.Roster[(int)Role.Hauler];
            if (show)
            {
                incoming??=Supplier(PaintSide(owner.Side),0);
                Hauler(owner,incoming,phase,dt);
            }
            else if (incoming!=null)
            {
                DestroyFigure(incoming);
                incoming=null;
            }
        }

        void Hauler(Force owner,Figure truck,float phase,float dt)
        {
            var arrival=owner.Inbound;
            var lift=truck.Vehicle.Lift;
            lift.Mark(truck.Placed);
            lift.Stop.Arrival(game,owner,tickFraction);
            var pose=arrival.Picture(owner.Sites[0].Lost,tickFraction);
            if (arrival.Visible)
            {
                ClearCamp(pose.Position,pose.Facing,Routes.WreckSize(Role.Hauler));
                FreightWear(truck,pose,owner);
            }

            // Keep sampling the stop outside the lens, but never the skeleton.
            var coordinate=Sample(truck,pose.Position);
            // The land runs on past the border, a delivery does not. It thins out on the way.
            float seen=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(9,29,Vector2.Distance(pose.Position,game.Map.Size.Clamp(pose.Position,0))));
            bool draw=arrival.Visible && seen>0 && !Deserted &&
                (lift.Holds(displayed,game.Map) || InFrame(displayed,coordinate,Role.Hauler));
            Show(truck,draw);
            if (draw) Opacity(truck,seen);
            if (draw) Animate(truck,pose,coordinate.y,phase,dt,false);
            else truck.Placed=false;
            lift.Display(this,truck.Phase,phase,dt,draw,pose,1-seen);
        }

        // All pieces belong to this hauler's hierarchy and lifetime, including
        // the yard hand. No person, unit, order or stock is added to the game.
        internal sealed class FreightLift
        {
            public FreightStop Stop;
            public bool Active => Stop.Active;
            const float WheelRadius=.12f;
            internal const float Slot=.54f, SkidDepth=.957f;
            readonly float bedCentre, bedHeight, hinge, lip, rise;
            readonly Vector3 skidOffset, panelCentre;
            float Dock => lip+1.16f;
            readonly Transform body, cart, table, handrail;
            readonly Transform[] wheels=new Transform[4], braces=new Transform[4];
            readonly Renderer back, front;
            readonly Figure worker;
            readonly Renderer[] parts;
            readonly Material[] paints;
            readonly int crew;
            readonly Material wrapping;
            float cartFade, handFade, cargoFade;
            bool stowed, single;

            public FreightLift(FieldView view,VehicleRig rig,int team,int key)
            {
                body=rig.Cargo.parent;
                var load=rig.Cargo.GetComponent<MeshFilter>().sharedMesh.bounds;
                var gate=rig.Gate.GetComponent<MeshFilter>().sharedMesh.bounds;
                bedCentre=rig.Cargo.localPosition.z+load.center.z;
                bedHeight=rig.Cargo.localPosition.y+load.min.y;
                hinge=rig.Gate.localPosition.z;
                lip=hinge+gate.max.y;
                rise=Mathf.Max(0,rig.Gate.localPosition.y-gate.min.z-bedHeight);
                panelCentre=gate.center;
                var scale=new Vector3(SkidDepth/load.size.x,.84f/load.size.y,1.96f/load.size.z);
                skidOffset=Quaternion.Euler(0,90,0)*Vector3.Scale(scale,new Vector3(-load.center.x,-load.min.y,-load.center.z));
                cart=new GameObject("Receiving lift").transform;
                cart.SetParent(body,false);
                // Freight is a single non-readable mesh. Turn two instances
                // across the bed as strapped skids, rigid all the way through.
                // Keep the original pivot/active flag for the real handover.
                back=Skid("Rear skid");
                front=Skid("Forward skid");
                wrapping=back.sharedMaterial;
                rig.Cargo.GetComponent<Renderer>().enabled=false;

                Renderer Skid(string name)
                {
                    var skid=Object.Instantiate(rig.Cargo,body,false);
                    skid.name=name;
                    skid.localScale=scale;
                    var renderer=skid.GetComponent<Renderer>();
                    renderer.forceRenderingOff=false;
                    renderer.enabled=false;
                    return renderer;
                }

                // The gate's ribbed panel doubles as the trolley's deck, with
                // narrow sections for the crossed arms and the push bar.
                Transform Panel(string name,float width,float depth,float thickness)
                {
                    var panel=Object.Instantiate(rig.Gate,cart,false);
                    panel.name=name;
                    panel.localScale=new Vector3(width/gate.size.x,depth/gate.size.y,thickness/gate.size.z);
                    return panel;
                }
                Centre(Panel("Chassis",1.86f,2.11f,.085f),new Vector3(0,.14f,0),Quaternion.Euler(90,0,0));
                table=Panel("Lift deck",2.26f,2.18f,.078f);
                handrail=Panel("Drawbar",.61f,.053f,.05f);
                for (int i=0;i<4;i++)
                {
                    int side=i<2 ? -1 : 1;
                    var wheel=wheels[i]=Object.Instantiate(rig.Wheels[0],cart,false);
                    wheel.name="Castor";
                    wheel.localScale=Vector3.one*(WheelRadius/rig.Radius);
                    wheel.localPosition=new Vector3(side*1.01f,WheelRadius,(i%2==0 ? -.84f : .84f));
                    braces[i]=Panel("Lift arm",1.62f,.079f,.063f);
                    if (i%2==0)
                        Centre(Panel("Upright",.047f,.77f,.053f),new Vector3(side*.26f,.473f,1.18f),Quaternion.Euler(14,0,0));
                }

                worker=view.Recruit(team,ref key);
                worker.Body.name="Lift attendant";
                worker.Body.SetParent(cart,false);
                parts=cart.GetComponentsInChildren<Renderer>(true);
                crew=parts.Length-worker.Body.GetComponentsInChildren<Renderer>(true).Length;
                paints=new Material[parts.Length];
                for (int i=0;i<parts.Length;i++)
                {
                    parts[i].forceRenderingOff=false;
                    paints[i]=parts[i].sharedMaterial;
                }
                cart.gameObject.SetActive(false);
            }

            void Centre(Transform panel,Vector3 point,Quaternion turn) =>
                panel.SetLocalPositionAndRotation(point-turn*Vector3.Scale(panelCentre,panel.localScale),turn);

            Vector2 CentrePoint => Stop.Bay+Stop.Aft*Dock+Stop.RollDirection*Stop.Pose.Roll;

            FreightPose before;
            bool transferring, apron;

            // Before the next sample of the stop: what was seen last.
            public void Mark(bool placed)
            {
                before=Stop.Pose;
                transferring=placed && Stop.Coupled;
            }

            // The lift has its own bounds: it stays at the bay as the truck leaves. Ask every frame, or it keeps the last answer.
            public bool Holds(Camera camera,Battlefield map)
            {
                apron=Active && InFrame(camera,CentrePoint.World(map.Natural(CentrePoint)),Role.Hauler);
                return apron && Stop.Coupled;
            }

            public void Hide()
            {
                cart.gameObject.SetActive(false);
                Toggle(back,false);
                Toggle(front,false);
                stowed=false;
            }

            public void Display(FieldView view,float seed,float clock,float dt,bool draw,in Motion truck,float gone)
            {
                // The wreck contains its own bed. Only skids on the trolley survive separately.
                bool loaded=truck.Loaded && !truck.Dead;
                bool show=apron || draw && Stop.Coupled;
                if (cart.gameObject.activeSelf!=show) cart.gameObject.SetActive(show);
                int retained=Stop.Pose.Retained;
                bool visible=show || draw && loaded;
                bool one=Stop.Pose.Single || !show && retained==1;
                Toggle(back,!one && (retained==2 ? draw && loaded : visible));
                Toggle(front,retained>0 ? draw && loaded : visible);
                if (!visible || !show && stowed && single==one && cargoFade==gone) return;
                stowed=!show;
                single=one;
                var pose=show ? Stop.Pose : single ? FreightPose.HalfBed : FreightPose.Stowed;
                // The lift outlasts the truck it was serving. Its hand backs off and is gone.
                float settle=Stop.Stranded ? Mathf.Clamp01(1-Stop.Since*2) : 1;
                float dim=show ? pose.CartFade*settle : 0;
                float hand=Stop.Stranded ? Mathf.Max(dim,Mathf.SmoothStep(0,1,Stop.Since/1.4f)) : dim;
                if (dim!=cartFade || hand!=handFade)
                {
                    cartFade=dim;
                    handFade=hand;
                    for (int i=0;i<parts.Length;i++) view.FadePart(parts[i],paints[i],i<crew ? dim : hand);
                }
                float clear=Mathf.Max(pose.CargoFade*settle,gone);
                if (clear!=cargoFade)
                {
                    cargoFade=clear;
                    view.FadePart(back,wrapping,retained==2 ? gone : cargoFade);
                    view.FadePart(front,wrapping,retained>0 ? gone : cargoFade);
                }
                if (show) Position(view,seed,apron && hand<1,clock);
                if (!pose.Single) Slide(back.transform,pose.Back,Slot,pose.BackAcross);
                Slide(front.transform,pose.Front,pose.Single ? 0 : -Slot,pose.FrontAcross);
                if (!transferring || dt<=0 || !apron && !(draw && Stop.Active) || view.Foley is not { } foley) return;
                if (FreightPose.Landed(before.BackAcross,Stop.Pose.BackAcross))
                    foley.Offer(FoleyTone.Freight,back.transform.position,.95f,seed);
                if (FreightPose.Landed(before.FrontAcross,Stop.Pose.FrontAcross))
                    foley.Offer(FoleyTone.Freight,front.transform.position,.87f,seed+.39f);
            }

            // Stage the pair one skid apart, then clear the hinge in order.
            internal static float OnBed(float progress,float centre,float hinge,float slot) =>
                Mathf.Lerp(centre+slot/Slot,hinge-Slot+slot,progress);

            void Slide(Transform skid,float progress,float slot,float across)
            {
                var turn=Quaternion.Euler(0,90,0);
                float bed=OnBed(progress,bedCentre,hinge,slot);
                float advance=Mathf.Lerp(bed,Dock+slot,across);
                float lift=rise*Mathf.SmoothStep(0,1,(advance-hinge+.86f)/.38f);
                var local=skidOffset+new Vector3(0,bedHeight+lift,bed);
                if (across<=0)
                {
                    skid.SetLocalPositionAndRotation(local,turn);
                    return;
                }
                var goal=cart.TransformPoint(skidOffset+new Vector3(0,deckHeight,slot));
                skid.SetPositionAndRotation(Vector3.Lerp(body.TransformPoint(local),goal,across),
                    Quaternion.Slerp(body.rotation,cart.rotation,across)*turn);
            }

            float deckHeight;
            void Position(FieldView view,float seed,bool near,float clock)
            {
                var map=view.game.Map;
                var p=Stop.Pose;
                var at=CentrePoint;
                float floor=map.Elevation(at);
                float x=map.Elevation(at-Vector2.right)-map.Elevation(at+Vector2.right);
                float z=map.Elevation(at-Vector2.up)-map.Elevation(at+Vector2.up);
                var slope=Quaternion.FromToRotation(Vector3.up,new Vector3(x,2,z).normalized);
                var facing=Quaternion.LookRotation(Stop.Aft.World(0));
                cart.SetPositionAndRotation(at.World(floor),slope*facing);

                // Match the lip on sloping ground without tying the raised
                // deck to a vehicle that's turning into or out of the bay.
                var edge=Stop.Bay+Stop.Aft*lip;
                float high=cart.InverseTransformPoint(edge.World(map.Natural(edge)+bedHeight+rise+VehicleLift)).y;
                deckHeight=Mathf.Lerp(.33f,Mathf.Clamp(high,1.1f,1.68f),p.Raise);
                Centre(table,new Vector3(0,deckHeight-.039f,0),Quaternion.Euler(90,0,0));
                float span=deckHeight-.24f;
                float angle=Mathf.Asin(span/1.62f)*Mathf.Rad2Deg;
                var spin=Quaternion.Euler(p.Roll*Mathf.Rad2Deg/WheelRadius,Vector2.SignedAngle(Stop.RollDirection,Stop.Aft),0);
                for (int i=0;i<4;i++)
                {
                    int side=i<2 ? -1 : 1;
                    float tilt=i%2==0 ? -angle : angle;
                    Centre(braces[i],new Vector3(side*(.78f+.074f*(i%2)),.18f+span*.5f,0),Quaternion.Euler(0,90,tilt));
                    wheels[i].localRotation=spin;
                }

                float press=4*p.Raise*(1-p.Raise);
                var handle=new Vector3(0,.85f-.045f*press,1.273f);
                Centre(handrail,handle,Quaternion.identity);
                // Close against a building there is no room for him behind it.
                near=near && !view.levels.OverviewAt(seed,cart.position) && !map.Routes.Hits(at+Stop.Aft*1.62f,Stop.Aft,Vector2.one*.25f);
                if (worker.Body.gameObject.activeSelf!=near) worker.Body.gameObject.SetActive(near);
                if (!near) { worker.Placed=false; return; }
                var retreat=Vector3.forward*(Stop.Stranded ? Stop.Since : 0);
                var foot=cart.TransformPoint(new Vector3(0,0,1.62f)+retreat);
                foot.y=map.Elevation(foot.Ground());
                var man=worker.PerformerForRig();
                float dt=worker.Placed ? clock-worker.PosedPhase : 0;
                bool reset=!worker.Placed || dt<0 || dt>.25f || (foot-worker.DisplayPoint).sqrMagnitude>=MaxStepSquared;
                if (!reset && dt==0 && foot==worker.DisplayPoint) return;
                var travel=reset || dt==0 ? Vector2.zero : (foot-worker.DisplayPoint).Ground()/dt;
                worker.DisplayPoint=foot;
                worker.PosedPhase=clock;
                worker.Placed=true;
                worker.ClipName="Drag";
                worker.Fall.Surface.Sample(map,foot,false,0,true);
                man.Advance(new Performer.Cue {
                    Take=worker.ClipName,Point=foot.Ground(),Floor=foot.y,Facing=Turn.Bearing(-Stop.Aft),
                    Velocity=travel,Ground=worker.Fall.Surface,Dt=reset ? 0 : dt,Clock=clock,Fresh=reset,Throw=-1,Fuse=9
                });
                man.Rail(cart.TransformPoint(handle+retreat),cart.right*.19f);
                man.Write();
            }
        }
    }
}
