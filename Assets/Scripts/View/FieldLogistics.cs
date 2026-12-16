using System.Collections.Generic;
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

            public FreightPose(float t,bool edge,bool pickup,float received=0,bool single=false,int retained=0)
            {
                // Run the path backwards for pickup. A returning truck can
                // spend 17 s at the pad; the last 3 s are common to all loads.
                float first=edge ? .74f : pickup ? .36f : .44f;
                float second=edge ? .79f : pickup ? .46f : .58f;
                Single=single;
                Retained=retained;
                Back=Mathf.Lerp(3.08f,4.14f,Ease(.18f,first,t));
                Front=Mathf.Lerp(single ? 2.08f : 1.08f,single ? 3.59f : 3.04f,Ease(.23f,second,t));
                BackAcross=single ? 0 : Ease(first,edge ? .94f : pickup ? .59f : .78f,t);
                FrontAcross=Ease(second,pickup ? .72f : 1,t);
                float close=retained>0 ? Mathf.Max(0,received-.6f) : received;
                Gate=Mathf.Clamp01(Mathf.Min(1,t*5.5f)-close*2.6f);
                if (pickup) Gate*=Mathf.Clamp01((1-t)*4.5f);
                Cover=Mathf.Clamp01(1-t*6);
                Raise=Ease(.06f,first-.025f,t)*(1-(pickup ? Ease(.73f,1,t) : Ease(0,1.18f,close)));
                Roll=.59f*(1-Ease(0,.24f,t))+1.86f*(pickup ? Ease(1,1.92f,t) : Ease(1.16f,4.5f,received));
                if (edge && received>0) Roll=2*RoadUser.HalfWidth*Ease(0,.85f,received);
                CargoFade=pickup ? Ease(1.73f,1.92f,t) : Ease(4.5f,5.5f,received);
                CartFade=Mathf.Max(CargoFade,1-Ease(0,.16f,t));
                // Roll any surplus back before the gate closes. The front
                // skid is nearest the bed and stays aboard on a split load.
                if (retained>0)
                {
                    float stow=Ease(0,.6f,received);
                    FrontAcross=1-stow;
                    Front=Mathf.Lerp(Front,retained==1?HalfBed.Front:Stowed.Front,stow);
                    if (retained==2)
                    {
                        BackAcross=1-stow;
                        Back=Mathf.Lerp(Back,Stowed.Back,stow);
                    }
                    Cover=Ease(0,1,close);
                }
            }

            static float Ease(float a,float b,float t) => Mathf.SmoothStep(0,1,(t-a)/(b-a));

            // Last short travel onto the deck, or back onto the bed on pickup.
            public static bool Landed(float before,float after) =>
                before<.96f && after>=.96f || before>.04f && after<=.04f;
        }

        // Observe each side's own dispatch clocks. A loaded truck can
        // still be lost right up to the credit tick. Never lower or take away
        // a consignment on the strength of the countdown alone.
        internal struct FreightStop
        {
            public FreightPose Pose;
            public Vector2 Bay, Aft, RollDirection;
            public bool Handling, Received;
            bool docked;
            int deliveries, due, cargo;
            Site receiver;
            public bool Active => docked || Received || Pose.Retained>0;
            // A split delivery can start home while the last skid still
            // straddles the two rigs. Neither end can be culled on its own.
            public bool Coupled => docked || Pose.Retained>0 && Pose.FrontAcross>0;

            public void Sample(Skirmish game,SupplyRun run,float fraction,Force owner=null)
            {
                owner??=game.Own;
                var arrival=owner.Inbound;
                bool edge=run==null;
                var state=edge ? arrival.State : run.State;
                var target=edge ? owner.Sites[0] : run.Destination;
                int count=edge ? arrival.Deliveries : run.Deliveries;
                bool pickup=state==Freight.Loading;
                bool online=!owner.Sites[0].Lost;
                float left=edge ? 0 : run.HandlingLeft-(online ? fraction : 1)*Skirmish.Step;
                // Closing the yard stops both clocks. Reprioritising a road
                // invalidates dispatch, but the cargo stays until reassigned.
                docked=edge ? state==Freight.Unloading :
                    !run.Idle && !run.TurnedBack && target!=null && !target.Lost && run.Cargo>0 &&
                    (pickup ? left<=5.76f : state==Freight.Unloading && run.Loaded);
                Handling=online && docked;
                bool single=!edge && run.Payload is >0 and <=.5f;
                if (docked)
                {
                    Bay=edge ? arrival.Position : run.Position;
                    RollDirection=Aft=edge ? -arrival.Direction : -run.Facing;
                    receiver=pickup ? null : target;
                    cargo=edge ? 0 : run.Cargo;
                    deliveries=count;
                    Received=false;
                    // Age a confirmed receipt from the transfer, not from
                    // the first frame rendered after a fast-forward.
                    due=game.Ticks+(edge ? arrival.UnloadLeft : Mathf.CeilToInt(run.HandlingLeft/Skirmish.Step));
                    float t=edge ? arrival.UnloadProgress(fraction) : pickup ? left/3 : 1-left/4;
                    Pose=new FreightPose(pickup ? Mathf.Max(0,t) : Mathf.Clamp01(t),edge,pickup,single:single);
                    return;
                }
                int retained=Pose.Retained;
                if (receiver!=null)
                {
                    // Deliveries counts completed stops, including a full
                    // destination that took nothing. Only the cargo delta
                    // records what was accepted, even with concurrent arrivals.
                    bool complete=online && !receiver.Lost && count==deliveries+1;
                    Received=complete && (edge || run.Cargo<cargo);
                    // The scheduled truck reverses down its own spur. Pull
                    // the cart clear on the side away from the yard.
                    if (edge && Received)
                    {
                        var side=Vector2.Perpendicular(Aft);
                        RollDirection=side*Mathf.Sign(Vector2.Dot(side,Bay-receiver.Position));
                    }
                    if (complete && !edge && run.Cargo>0) retained=single?1:2;
                    receiver=null;
                }
                if (online && (Received || retained>0))
                {
                    float age=Mathf.Max(0,game.Ticks-due+fraction)*Skirmish.Step;
                    if (age<5.5f) { Pose=new FreightPose(1,edge,false,age,Pose.Single,retained); return; }
                }
                Received=false;
                Pose=single ? FreightPose.HalfBed : FreightPose.Stowed;
            }
        }

        // Only the booked vehicle is present. A road carrier takes the reserved
        // spur itself. Off-road services hand over to the ordinary yard truck.
        AidTrip aidTrip;
        internal Vector3? AidPosition => aidTrip!=null && Battlefield.Inside(aidTrip.Position.Ground())
            ? aidTrip.Position : null;
        sealed class AidTrip
        {
            public readonly DistrictAid Order;
            readonly Transform body, engine;
            public Vector3 Position => body.position;
            readonly Vector2 half;
            readonly WheelBed support;
            readonly bool drone;
            readonly List<(Transform part,Vector3 axis,float rate)> moving=new(8);
            Vector3 lastRail;
            float railMetres;

            public AidTrip(FieldView view,DistrictAid order,int side)
            {
                Order=order;
                drone=order.Model is "Surveyor" or "Parcel";
                body=view.Model("Free"+order.Model,side,out var pieces);
                var axles=order.Route==AidRoute.Road ? new List<Vector3>() : null;
                Bind(pieces,axles);
                if (order.Route==AidRoute.Rail && order.Model is not ("Shunter" or "RailBike" or "Trolley"))
                {
                    engine=view.Model("FreeShunter",side,out var locomotive);
                    Bind(locomotive);
                }
                var bounds=new Bounds(body.position,Vector3.zero);
                foreach (var piece in pieces) bounds.Encapsulate(piece.bounds);
                half=bounds.extents.Ground();
                if (axles!=null)
                {
                    // Tracked district machines have a single rigid undercarriage.
                    if (axles.Count==0)
                    {
                        var edge=half*new Vector2(.8f,.62f);
                        for (int s=-1;s<=1;s+=2)
                        {
                            axles.Add(new Vector3(s*edge.x,0,-edge.y));
                            axles.Add(new Vector3(s*edge.x,0,edge.y));
                        }
                    }
                    support=new WheelBed(axles.ToArray());
                }
            }

            void Bind(Renderer[] pieces,List<Vector3> axles=null)
            {
                foreach (var piece in pieces)
                {
                    var pivot=piece.transform;
                    string name=piece.name;
                    if (name.Contains("_Wheel") && pivot.localPosition.y>0)
                    {
                        axles?.Add(pivot.localPosition);
                        moving.Add((pivot,Vector3.right,-Mathf.Rad2Deg/pivot.localPosition.y));
                    }
                    else if (name.Contains("_Prop")) moving.Add((pivot,Vector3.forward,8930));
                    else if (name.Contains("_TailRotor")) moving.Add((pivot,Vector3.right,7410));
                    else if (name.Contains("_Rotor"))
                        moving.Add((pivot,Vector3.up,(name.Contains("_Rotor-")?-1:1)*(drone ? 8130 : 1640)));
                }
            }

            public void Clear()
            {
                Object.Destroy(body.gameObject);
                if (engine) Object.Destroy(engine.gameObject);
            }

            public void Display(FieldView view,DeliverySchedule arrival,float phase,float fraction)
            {
                var map=view.game.Map;
                var yard=map.Layout.home;
                const int arrivalTick=DeliverySchedule.TravelTicks+DeliverySchedule.UnloadTicks;
                const int tripTicks=arrivalTick+DeliverySchedule.TravelTicks;
                float tick=arrival.TripTick(fraction);
                // Both vehicles wait if a blockage stops the dispatch clock.
                float leg=Mathf.SmoothStep(0,1,Mathf.Min(tick,tripTicks-tick)/DeliverySchedule.TravelTicks);
                float travel=phase;
                switch (Order.Route)
                {
                    case AidRoute.Road:
                        var at=Vector2.Lerp(arrival.Previous,arrival.Position,fraction);
                        var facing=arrival.Direction;
                        travel=Vector2.Dot(at-yard,facing);
                        var frame=view.VehicleTilt(at)*Quaternion.LookRotation(-facing.World(0));
                        float ground=map.Natural(at);
                        var bed=support.Fit(map,at,frame,ground);
                        body.SetPositionAndRotation(at.World(ground+bed.z),frame*Quaternion.Euler(bed.x,0,bed.y));
                        view.footing.Add(map,body,half);
                        break;
                    case AidRoute.Air:
                        bool north=yard.y>Battlefield.Height*.5f;
                        if (drone)
                        {
                            // Small couriers hover over the yard and retrace
                            // the short leg to the district boundary.
                            float edge=north ? Battlefield.Height+40 : -40;
                            float h=map.Natural(yard)+Mathf.Lerp(27,13,leg);
                            var p=new Vector3(yard.x,h,Mathf.Lerp(edge,yard.y,leg));
                            body.SetPositionAndRotation(p,Quaternion.Euler(0,north?0:180,0));
                            break;
                        }
                        // Cross the yard at handover, approaching from the
                        // interior of the district and leaving over its edge.
                        float run=(tick-arrivalTick)*Skirmish.Step*44;
                        float height=map.Layout.Id==District.WhiteBasin ? 54 : 42;
                        var course=new Vector3(.15f,0,north ? 1 : -1).normalized;
                        body.SetPositionAndRotation(yard.World(height)+course*run,Quaternion.LookRotation(-course));
                        break;
                    case AidRoute.River:
                        // Use the unbridged end nearest the yard. The longest
                        // barge needs 12 m clear of the local launches.
                        bool south=map.Layout.Id==District.Frostmill;
                        float z=Mathf.Lerp(-40,36,leg);
                        if (!south) z=Battlefield.Height-z;
                        var bank=map.Layout.middle;
                        float Channel(float row)
                        {
                            row=Mathf.Clamp(row,0,Battlefield.Height);
                            int i=Mathf.Min((int)row,Battlefield.Height-1);
                            return Mathf.Lerp(bank[i],bank[i+1],row-i);
                        }
                        var tangent=new Vector3(Channel(z+4)-Channel(z-4),0,8);
                        var motion=Quaternion.Euler(.55f*Mathf.Sin(phase*2),0,1.1f*Mathf.Sin(phase*1.6f));
                        body.SetPositionAndRotation(new Vector3(Channel(z),.035f*Mathf.Sin(phase*1.84f),z),
                            Quaternion.LookRotation(south ? -tangent : tangent)*motion);
                        break;
                    case AidRoute.Rail:
                        // Between the viaduct and the freight sheds, before the
                        // first crossing. Follow the coupling length around bends.
                        float x=Mathf.Lerp(-44,108,leg);
                        var cab=Vale.Railway(x);
                        if (lastRail!=Vector3.zero)
                            railMetres+=(cab-lastRail).magnitude*Mathf.Sign(x-lastRail.x);
                        lastRail=cab;
                        travel=railMetres;
                        if (engine)
                        {
                            Rail(engine,x,2.3f);
                            x-=8.68f;
                            for (int i=0;i<2;i++) x+=(cab-Vale.Railway(x)).magnitude-8.68f;
                        }
                        Rail(body,x,engine ? 2.88f : Order.Model=="Shunter" ? 2.3f : 1);
                        break;
                }
                foreach (var joint in moving)
                    joint.part.localRotation=Quaternion.AngleAxis(travel*joint.rate,joint.axis);
            }

            static void Rail(Transform car,float x,float wheelbase)
            {
                var rear=Vale.Railway(x-wheelbase);
                var front=Vale.Railway(x+wheelbase);
                car.SetPositionAndRotation((rear+front)*.5f+Vector3.up*.133f,Quaternion.LookRotation(rear-front));
            }
        }

        void Deliveries(Force owner,ref Figure incoming,Camera camera,float phase,float dt,float fraction)
        {
            bool show=owner==game.Own || RevealEnemies;
            var stats=Profile.Roster[(int)Role.Hauler];
            if (show)
            {
                int side=game.Relative(owner.Side);
                incoming??=Create(stats,side,0);
                var aid=owner.AidInTransit;
                bool useTruck=owner.RoadCarrier==null;
                if (owner.FreeTowns && aidTrip?.Order!=aid)
                {
                    aidTrip?.Clear();
                    aidTrip=aid==null ? null : new AidTrip(this,aid,side);
                    incoming.Body.gameObject.SetActive(useTruck);
                    incoming.Placed=false;
                }
                if (aid!=null) aidTrip.Display(this,owner.Inbound,phase,fraction);
                if (useTruck) Hauler(owner,incoming,camera,phase,dt,fraction);
            }
            else if (incoming!=null)
            {
                if (owner.FreeTowns)
                {
                    aidTrip?.Clear();
                    aidTrip=null;
                }
                Object.Destroy(incoming.Body.gameObject);
                incoming=null;
            }
            for (int i=0;i<owner.Sites.Count;++i)
            {
                var site=owner.Sites[i];
                if (site.Run==null) continue;
                // Road freight has no unit record. Only the exposed wreck can
                // appear in the feed. Its route and replacement stay hidden.
                bool wreck=AirFeed && site.Run.Wrecked && game.AirSeesPoint(
                    site.Run.Position.World(game.Map.Elevation(site.Run.Position)+stats.Eye));
                if (site.Lost || !show && !wreck)
                {
                    if (freight.Remove(site.Run,out var old)) Object.Destroy(old.Body.gameObject);
                    continue;
                }
                if (!freight.TryGetValue(site.Run,out var truck))
                    freight.Add(site.Run,truck=Create(stats,game.Relative(owner.Side),i+1));
                Hauler(owner,truck,camera,phase,dt,fraction,site.Run);
            }
        }

        void Hauler(Force owner,Figure truck,Camera camera,float phase,float dt,float fraction,SupplyRun run=null)
        {
            var arrival=owner.Inbound;
            var lift=truck.Vehicle.Lift ??= new FreightLift(this,truck.Vehicle,game.Relative(owner.Side));
            var previous=lift.Stop.Pose;
            bool transferring=truck.Placed && lift.Stop.Coupled;
            lift.Stop.Sample(game,run,fraction,owner);
            bool edge=run==null;
            var state=edge ? arrival.State : run.State;
            bool idle=owner.Sites[0].Lost || !edge && run.Idle ||
                (state is Freight.Loading or Freight.Unloading) && !lift.Stop.Handling;
            var position=edge ? arrival.Position : run.Position;
            var at=idle ? position : Vector2.Lerp(edge ? arrival.Previous : run.Previous,position,fraction);
            var facing=edge ? arrival.Direction : idle ? run.Facing :
                Vector2.Lerp(run.PreviousFacing,run.Facing,fraction).normalized;
            var pose=new Motion(at,facing,idle ? 0 : edge ? arrival.Speed : run.Speed,
                state,edge ? arrival.Loaded : run.Loaded && run.Cargo>0,edge ? -1 : run.DamageTick,idle,
                edge ? 0 : run.Rack,edge ? 1 : run.Payload);
            if (!edge || arrival.Visible)
            {
                FreightWear(truck,pose,edge ? owner : null);
                ObserveSnow(truck,pose,false,dt);
            }

            // Keep sampling the stop outside the lens, but never the skeleton.
            // The lift has its own bounds: it stays at the bay as the truck leaves.
            bool apron=lift.OnScreen(camera,game.Map);
            var coordinate=Sample(truck,pose.Position);
            bool draw=(!edge || arrival.Visible) &&
                (apron && lift.Stop.Coupled || InFrame(camera,coordinate,Role.Hauler)) &&
                (!pose.Dead || game.Map.Routes.Free(pose.Position,Travel.Wheel));
            Show(truck,draw);
            if (draw) Animate(truck,pose,coordinate.y,phase,dt,false);
            else truck.Placed=false;
            lift.Display(this,truck.Phase,draw,apron,pose.Loaded);
            if (transferring && dt>0 && (apron || draw && lift.Stop.Active) && Foley!=null)
                lift.Land(Foley,previous,truck.Phase);
        }

        // All pieces belong to this hauler's hierarchy and lifetime, including
        // the yard hand. No person, unit, order or stock is added to the game.
        internal sealed class FreightLift
        {
            public FreightStop Stop;
            public bool Active => Stop.Active;
            const float Dock=5.92f, WheelRadius=.12f;
            readonly Transform body, cart, table, handrail, worker;
            readonly Transform[] wheels=new Transform[4], braces=new Transform[4];
            readonly Renderer back, front;
            readonly AnimationClip pull;
            readonly GameObject actor;
            readonly UpperBody upper;
            readonly Renderer[] parts;
            readonly Material[] paints;
            readonly Material wrapping;
            float cartFade, cargoFade;
            bool stowed, single;

            public FreightLift(FieldView view,VehicleRig rig,int team)
            {
                body=rig.Cargo.parent;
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
                    skid.localScale=new Vector3(.438f,.73f,.406f);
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
                    panel.localScale=new Vector3(width/2.453f,depth/.602f,thickness/.103f);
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

                worker=view.Create(Profile.Roster[(int)Role.Engineer],team,0).Body;
                worker.name="Lift attendant";
                worker.SetParent(cart,false);
                var animation=worker.GetComponentInChildren<Animation>();
                animation.playAutomatically=false;
                animation.Stop();
                animation.enabled=false;
                pull=animation.GetClip("Drag");
                actor=animation.gameObject;
                worker.GetComponentsInChildren(true,view.joints);
                upper=new UpperBody(view.joints);
                view.joints.Clear();
                parts=cart.GetComponentsInChildren<Renderer>(true);
                paints=new Material[parts.Length];
                for (int i=0;i<parts.Length;i++)
                {
                    parts[i].forceRenderingOff=false;
                    paints[i]=parts[i].sharedMaterial;
                }
                cart.gameObject.SetActive(false);
            }

            static void Centre(Transform panel,Vector3 point,Quaternion turn) =>
                panel.SetLocalPositionAndRotation(point-turn*new Vector3(0,.31f*panel.localScale.y,0),turn);

            Vector2 CentrePoint => Stop.Bay+Stop.Aft*Dock+Stop.RollDirection*Stop.Pose.Roll;

            public bool OnScreen(Camera camera,Battlefield map) =>
                Active && InFrame(camera,CentrePoint.World(map.Natural(CentrePoint)),Role.Hauler);

            public void Display(FieldView view,float seed,bool draw,bool apron,bool loaded)
            {
                bool show=apron || draw && Stop.Coupled;
                if (cart.gameObject.activeSelf!=show) cart.gameObject.SetActive(show);
                int retained=Stop.Pose.Retained;
                bool visible=show || draw && loaded;
                bool one=Stop.Pose.Single || !show && retained==1;
                Toggle(back,!one && (retained==2 ? draw && loaded : visible));
                Toggle(front,retained>0 ? draw && loaded : visible);
                if (!visible || !show && stowed && single==one) return;
                stowed=!show;
                single=one;
                var pose=show ? Stop.Pose : single ? FreightPose.HalfBed : FreightPose.Stowed;
                float dim=show ? pose.CartFade : 0;
                if (dim!=cartFade)
                {
                    cartFade=dim;
                    for (int i=0;i<parts.Length;i++) view.FadePart(parts[i],paints[i],dim);
                }
                if (pose.CargoFade!=cargoFade)
                {
                    cargoFade=pose.CargoFade;
                    view.FadePart(back,wrapping,retained==2 ? 0 : cargoFade);
                    view.FadePart(front,wrapping,retained>0 ? 0 : cargoFade);
                }
                if (show) Position(view.game.Map,apron && !view.levels.OverviewAt(seed),view.levels.Detail);
                if (!pose.Single) Slide(back.transform,pose.Back,.54f,pose.BackAcross);
                Slide(front.transform,pose.Front,pose.Single ? 0 : -.54f,pose.FrontAcross);
            }

            public void Land(FieldFoley foley,in FreightPose previous,float seed)
            {
                if (FreightPose.Landed(previous.BackAcross,Stop.Pose.BackAcross))
                    foley.Offer(FoleyTone.Freight,back.transform.position,.95f,seed);
                if (FreightPose.Landed(previous.FrontAcross,Stop.Pose.FrontAcross))
                    foley.Offer(FoleyTone.Freight,front.transform.position,.87f,seed+.39f);
            }

            void Slide(Transform skid,float bed,float slot,float across)
            {
                var turn=Quaternion.Euler(0,90,0);
                // FBX pivot is 39.5 mm aft of the middle of the stack.
                float advance=Mathf.Lerp(bed,Dock+slot,across);
                float lip=.055f*Mathf.SmoothStep(0,1,(advance-3.55f)/.37f);
                var local=new Vector3(.016f,1.365f+lip,bed);
                if (across<=0)
                {
                    skid.SetLocalPositionAndRotation(local,turn);
                    return;
                }
                var goal=cart.TransformPoint(new Vector3(.016f,deckHeight,slot));
                skid.SetPositionAndRotation(Vector3.Lerp(body.TransformPoint(local),goal,across),
                    Quaternion.Slerp(body.rotation,cart.rotation,across)*turn);
            }

            float deckHeight;
            void Position(Battlefield map,bool near,bool detail)
            {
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
                var lip=Stop.Bay+Stop.Aft*4.76f;
                float high=cart.InverseTransformPoint(lip.World(map.Natural(lip)+1.415f)).y;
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
                if (worker.gameObject.activeSelf!=near) worker.gameObject.SetActive(near);
                if (!near) return;
                // Drag has a stowed prop and a backwards, weight-bearing step.
                // Sample by actual wheel travel, including in reverse on pickup.
                pull.SampleAnimation(actor,Mathf.Repeat(.16f+p.Roll/GaitSpeed("Drag"),pull.length));
                var foot=cart.TransformPoint(new Vector3(0,0,1.62f));
                foot.y=map.Elevation(foot.Ground());
                worker.position=foot;
                if (!upper.Valid || !detail) return;
                var bones=upper.Bones;
                var axis=worker.right;
                bones[1].rotation=Quaternion.AngleAxis(-6-8*press,axis)*bones[1].rotation;
                bones[3].rotation=Quaternion.AngleAxis(-7*press,axis)*bones[3].rotation;
                for (int arm=5;arm<=9;arm+=4)
                {
                    float side=Mathf.Sign(Vector3.Dot(bones[arm].position-foot,axis));
                    var grip=cart.TransformPoint(handle)+axis*(side*.19f);
                    FitChain(bones[arm],bones[arm+1],Reach.Glove(bones[arm+1],bones[arm+2]),grip);
                }
            }
        }
    }
}
