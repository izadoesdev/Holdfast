using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // All pivots are authored in vehicle space. Link the moving subtrees
        // once, before the model is moved, scaled or given its unit name.
        internal sealed class VehicleRig
        {
            public readonly Transform Turret, Cab, Boom, Bucket, Cargo, Canopy, Gate, LeftDoor, RightDoor;
            public readonly Transform Port, Starboard, Gimbal, LeftBelt, RightBelt, Debris, Breach;
            public readonly Transform[] Wheels, Rotors, Hubs;
            public readonly Vector3[] Axles;
            public readonly float[] ContactHeight;
            public readonly float AxleCentre, AxleMoment;
            readonly Vector3 leftClosed, rightClosed;
            readonly Vector3 boomScale, bucketScale;
            public readonly float Radius, Track, Pitch, Front, Rear;
            public float Steering, Suspension, Sway, Pitching, Speed;
            public float Brake, YawRate, Load, Heave, LastPhase, Spill;
            public Vector3 RideVelocity, Bed;
            public readonly FieldEffects.TyrePuff[] Dust;
            public float DustUntil, SampleStep;
            // Negative and positive local X respectively. The model faces -Z.
            public Vector2 Roll, EndRoll, Run;
            public bool TracksDirty;
            public float Stopped, Work, Yaw, LastYaw, Sunk, Cover;
            public int WreckTick=-1;
            public bool Settled;
            public Color Tint=Color.white;

            public VehicleRig(Transform body,string model)
            {
                var wheels=new List<Transform>();
                var rotors=new List<Transform>();
                var hubs=new List<Transform>();
                foreach (Transform child in body)
                {
                    string name=child.name;
                    if (name.Contains("_Wheel")) wheels.Add(child);
                    else if (name.Contains("_Rotor")) rotors.Add(child);
                    else if (name.Contains("_Roll")) hubs.Add(child);
                }
                Wheels=wheels.ToArray();
                Rotors=rotors.ToArray();
                Hubs=hubs.ToArray();
                Axles=new Vector3[Wheels.Length];
                for (int i=0;i<Wheels.Length;i++) Axles[i]=Wheels[i].localPosition;
                if (Wheels.Length>0)
                {
                    ContactHeight=new float[Wheels.Length];
                    Radius=Mathf.Clamp(Axles[0].y,.4f,.8f);
                    Track=Mathf.Abs(Axles[0].x);
                    foreach (var axle in Axles)
                    {
                        Front=Mathf.Min(Front,axle.z);
                        Rear=Mathf.Max(Rear,axle.z);
                        AxleCentre+=axle.z;
                    }
                    AxleCentre/=Axles.Length;
                    foreach (var axle in Axles) AxleMoment+=(axle.z-AxleCentre)*(axle.z-AxleCentre);
                }
                else if (Hubs.Length>0)
                {
                    Track=model switch { "Mole"=>1.127f, "IFV"=>1.255f, _=>1.49f };
                    Pitch=model=="Mole" ? .231f : .28f;
                    Radius=model=="Mole" ? .289f : .411f;
                    foreach (var hub in Hubs) Rear=Mathf.Max(Rear,hub.localPosition.z);
                    Front=-Rear;
                }
                if (Track>0) Dust=new FieldEffects.TyrePuff[8];

                Transform Part(string suffix,Transform parent=null)
                {
                    var joint=body.Find(model+"_"+suffix);
                    if (!joint) return null;
                    if (parent) joint.SetParent(parent,true);
                    var detail=body.Find(model+"_"+suffix+"_Detail");
                    if (detail) detail.SetParent(joint,true);
                    return joint;
                }

                Turret=Part("Turret");
                Cab=Part("Cab");
                Boom=Part("Boom",Cab);
                Bucket=Part("Bucket",Boom);
                if (Bucket)
                {
                    boomScale=Boom.localScale;
                    bucketScale=Bucket.localScale;
                }
                LeftBelt=Part("BeltL_Detail");
                RightBelt=Part("BeltR_Detail");
                Cargo=Part("Freight");
                Canopy=Part("Canopy");
                Gate=Part("Gate");
                LeftDoor=Part("DoorL");
                RightDoor=Part("DoorR");
                Port=Part("TiltL");
                Starboard=Part("TiltR");
                if (Port)
                {
                    Part("RotorL",Port);
                    Part("RotorR",Starboard);
                    leftClosed=LeftDoor.localPosition;
                    rightClosed=RightDoor.localPosition;
                }
                Gimbal=Part("Gimbal");
                Debris=Part("Debris");
                Breach=Part("Breach",Cab);
                Debris.gameObject.SetActive(false);
                Breach.gameObject.SetActive(false);
            }

            // Attach these points to the imported moving pieces, not the hull.
            public Vector3 CabLight => Cab.TransformPoint(new Vector3(1.19f,2.34f,.016f));
            public Vector3 BucketEdge => Bucket.TransformPoint(new Vector3(0,-.94f,.82f));
            public Vector3 WingLight(int side)
            {
                var pod=side<0 ? Starboard : Port;
                return pod.TransformPoint(new Vector3(side*.723f,.725f,.338f));
            }

            void MoveBucket(Vector3 target,float blend)
            {
                // The cab slews about the chassis centre, but the boom is mounted
                // off-centre. Keep that lateral offset when aiming the wrist.
                var local=Cab.parent.InverseTransformPoint(target)-Cab.localPosition;
                var pivot=Boom.localPosition;
                float forward=Mathf.Sqrt(Mathf.Max(0,local.x*local.x+local.z*local.z-pivot.x*pivot.x));
                var aim=new Vector3(pivot.x,local.y,-forward);
                Cab.localRotation=Quaternion.AngleAxis(blend*Vector2.SignedAngle(local.Ground(),aim.Ground()),Vector3.up);
                var reach=aim-pivot;
                var wrist=Vector3.Scale(Bucket.localPosition,boomScale);
                Boom.localRotation=Quaternion.Slerp(Quaternion.Euler(5,0,0),Quaternion.FromToRotation(wrist,reach),blend);
                // Telescope the arm, not the scoop. Limit reach if the tracks
                // are held up by an obstacle alongside the trench.
                float extension=Mathf.Lerp(1,Mathf.Clamp(reach.magnitude/wrist.magnitude,.55f,1.35f),blend);
                Boom.localScale=boomScale*extension;
                Bucket.localScale=bucketScale/extension;
            }

            public void Deploy(Role role,in Motion pose,float dt,float clock,float impact,bool placed,Battlefield map)
            {
                if (!Cab && !Gate && !LeftDoor) return;
                bool stopped=pose.Speed<.08f && pose.Pose!=Duty.Moving;
                Stopped=stopped ? Mathf.Min(Stopped+dt,1) : 0;
                bool service=pose.Pose==Duty.Working || pose.Transferring && (stopped || role==Role.Kestrel) ||
                    Stopped>.7f && role is Role.Ambulance or Role.Workshop;
                float previous=Work;
                Work=Mathf.MoveTowards(Work,service && !pose.Dead ? 1 : 0,dt*(stopped || service ? 1.3f : 2.6f));
                float w=Mathf.SmoothStep(0,1,Work);
                if (Cab)
                {
                    // When the cut goes away, fold from the last actual reach,
                    // not a fresh sweep around the chassis centre.
                    if (!service && !pose.Dead && previous>0)
                    {
                        if (dt<=0) return;
                        float fold=1-w/Mathf.SmoothStep(0,1,previous);
                        Cab.localRotation=Quaternion.Slerp(Cab.localRotation,Quaternion.identity,fold);
                        Boom.localRotation=Quaternion.Slerp(Boom.localRotation,Quaternion.Euler(5,0,0),fold);
                        Bucket.localRotation=Quaternion.Slerp(Bucket.localRotation,Quaternion.identity,fold);
                        Boom.localScale=Vector3.Lerp(Boom.localScale,boomScale,fold);
                        Bucket.localScale=bucketScale*(boomScale.x/Boom.localScale.x);
                        Spill=0;
                        return;
                    }
                    // Bite, curl, lift, tip to the side and return empty. Keep
                    // the loaded wrist over the cut until it clears the lip.
                    float stroke=Mathf.Repeat(clock*.39f,1);
                    float lift=Ramp(.24f,.53f)-Ramp(.8f,1);
                    float swing=Ramp(.42f,.65f)-Ramp(.72f,.96f);
                    float curl=Ramp(.09f,.32f)-Ramp(.61f,.76f);
                    float Ramp(float a,float b) => Mathf.SmoothStep(0,1,(stroke-a)/(b-a));
                    Spill=w*(Ramp(.64f,.71f)-Ramp(.75f,.84f));
                    if (!pose.Dead && pose.BucketOffset is Vector2 offset)
                    {
                        var cut=pose.Position+offset;
                        var spill=Vector2.Perpendicular(offset.normalized)*(1.86f*swing);
                        MoveBucket((cut+spill).World(map.Natural(cut)+.74f+1.68f*lift),w);
                    }
                    else
                    {
                        Cab.localRotation=Quaternion.Euler(0,w*(32*swing-9)+17*impact,0);
                        Boom.localRotation=Quaternion.Euler(Mathf.Lerp(5,-5+18*lift,w)-8*impact,0,0);
                        Boom.localScale=boomScale;
                        Bucket.localScale=bucketScale;
                    }
                    Bucket.localRotation=Quaternion.Euler(w*(12-53*curl+16*swing)+23*impact,0,0);
                }
                if (Gate)
                {
                    float open=role==Role.Workshop ? 90 : role==Role.Hauler ? 104 : 88;
                    Gate.localRotation=Quaternion.Euler(open*w+59*impact,0,0);
                }
                if (Cargo)
                {
                    if (Cargo.gameObject.activeSelf!=pose.Loaded) Cargo.gameObject.SetActive(pose.Loaded);
                    float target=pose.Loaded && !pose.Transferring ? 1 : 0;
                    Cover=placed && !pose.Dead ? Mathf.MoveTowards(Cover,target,dt*1.72f) : target;
                    Canopy.localScale=new Vector3(1,1,Mathf.SmoothStep(.075f,1,Cover));
                }
                if (Port)
                {
                    LeftDoor.localPosition=leftClosed+Vector3.forward*(1.64f*w+.47f*impact);
                    RightDoor.localPosition=rightClosed+Vector3.forward*(1.64f*w+.19f*impact);
                }
                else if (LeftDoor)
                {
                    float hand=Mathf.Sign(LeftDoor.localPosition.x);
                    // Hinges sit outside the handles: swing aft, then out.
                    LeftDoor.localRotation=Quaternion.Euler(0,hand*(112*Mathf.SmoothStep(0,1,Work*1.24f)+57*impact),0);
                    RightDoor.localRotation=Quaternion.Euler(0,-hand*(103*Mathf.SmoothStep(0,1,(Work-.18f)*1.22f)+23*impact),0);
                }
            }
        }

        const float FlightFall=1.6f;

        void Drive(Figure f,Role role,in Motion pose,float phase,float dt)
        {
            var rig=f.Vehicle;
            bool air=rig.Rotors.Length!=0;
            if (rig.WreckTick>=0 && (!pose.Dead || pose.DamageTick>=0 && pose.DamageTick!=rig.WreckTick))
            {
                // The road service reuses the truck model for a replacement
                // back at the yard. Don't interpolate or print across the map.
                rig.WreckTick=-1;
                rig.Settled=f.Placed=false;
                rig.Work=rig.Stopped=rig.Sunk=rig.Sway=rig.Pitching=rig.Steering=0;
                f.LastPrint=0;
                rig.Debris.gameObject.SetActive(false);
                rig.Breach.gameObject.SetActive(false);
            }
            bool newLoss=pose.Dead && rig.WreckTick<0;
            if (newLoss)
            {
                rig.WreckTick=pose.DamageTick>=0 ? pose.DamageTick : game.Ticks;
                rig.LastYaw=rig.Yaw;
            }
            int eventTick=pose.Dead ? rig.WreckTick : pose.DamageTick;
            float age=Mathf.Max(0,(game.Ticks-Mathf.Max(0,eventTick)+tickFraction)*Skirmish.Step);
            float landed=age-(air ? FlightFall : 0);
            if (rig.Settled)
            {
                // Retain the exact final pose through visibility changes.
                f.DisplayPoint=f.Body.position;
                if (landed<FieldEffects.SmokeSeconds)
                    effects.Motor(role,f.DisplayPoint,f.Body.rotation,pose,f.Phase,age,landed,0,rig);
                return;
            }
            // A contact can go missing briefly without losing its figure.
            // Never take a derivative or lay prints across that gap.
            if (rig.Track>0 && !pose.Dead && phase-rig.LastPhase>dt+.01f)
            {
                f.Placed=false;
                rig.Stopped=0;
                rig.Work=pose.Pose==Duty.Working || pose.Transferring ? 1 : 0;
            }
            rig.LastPhase=phase;
            bool moved=!f.Placed || !f.Point.Equals(pose.Position);
            var last=f.Bearing;
            var heading=pose.Dead && f.Placed ? last : Heading(f,pose.Facing,dt,false);
            // Sample once on loss too: a hovering craft may not have moved
            // since its last frame and hasn't needed a ground normal yet.
            if (moved || newLoss)
            {
                var at=pose.Position;
                var map=game.Map;
                f.GroundHeight=f.SampleCuts>=0 && f.SamplePoint.Equals(at) ? f.SampleNatural : map.Natural(at);
                if (!air || pose.Dead)
                {
                    float x=map.Natural(at+Vector2.left)-map.Natural(at+Vector2.right);
                    float z=map.Natural(at+Vector2.down)-map.Natural(at+Vector2.up);
                    f.GroundTilt=Quaternion.FromToRotation(Vector3.up,new Vector3(x,2,z).normalized);
                }
            }
            float clock=phase+f.Phase*11.3f;
            float impact=pose.Dead ? Mathf.SmoothStep(0,1,landed/.34f) : 0;
            float sign=f.Phase>.5f ? 1 : -1;
            float shock=eventTick>=0 && age<.46f ? Mathf.Sin(age*29)*(1-age/.46f)*(1-age/.46f) : 0;
            float height=f.GroundHeight+.026f;
            Quaternion rotation;
            if (air)
            {
                float response=1-Mathf.Exp(-dt*3.5f);
                float speed=pose.Dead ? 0 : pose.Speed;
                rig.Speed=f.Placed ? Mathf.Lerp(rig.Speed,speed,response) : speed;
                rig.Sway=Mathf.Lerp(rig.Sway,pose.Dead ? 0 : pose.Turn*-14,response);
                rotation=Flight(f,role,pose,clock,heading,age,impact,ref height);
            }
            else
            {
                bool rolling=GroundRide(f,pose,heading,last,dt,ref height);
                // A gun's recoil rocks the hull back for a moment after each
                // round: a tank's main gun about two degrees, lighter guns less.
                float recoil=0;
                if (pose.Firing && !pose.Dead && Profile.Armored(role))
                {
                    float since=(game.Ticks+tickFraction-(pose.ActionUntil-12))*Skirmish.Step;
                    if (since>=0 && since<.9f)
                        recoil=role==Role.Tank ? 3*Mathf.Exp(-since*5)*Mathf.Cos(since*11)*Mathf.Clamp01(since*25)
                            : .6f*Mathf.Exp(-since*7)*Mathf.Cos(since*15)*Mathf.Clamp01(since*25);
                }
                float pitch=rig.Pitching+shock*3-2*impact+recoil;
                float bank=rig.Sway+sign*(4.2f*impact+shock*5);
                if (pose.Dead && landed>=.68f) { pitch=-2; bank=sign*4.2f; }
                rotation=f.GroundTilt*heading*Quaternion.Euler(pitch,0,bank);
                height+=Mathf.Abs(shock)*.046f-impact*(rig.Wheels.Length==0 ? .115f : .225f);
                RunningGear(f,pose,rotation,height,moved || rolling,impact);
            }
            rig.Sunk=impact;
            f.DisplayPoint=pose.Position.World(height);
            f.Body.SetPositionAndRotation(f.DisplayPoint,rotation);
            if (rig.Turret) Traverse(f,role,pose,heading,phase,dt,impact);
            if (pose.Dead && landed>.8f) rig.Work=0;
            rig.Deploy(role,pose,dt,clock,impact,f.Placed,game.Map);
            if (pose.Dead && landed>=0)
            {
                if (!rig.Debris.gameObject.activeSelf)
                {
                    rig.Breach.gameObject.SetActive(true);
                    rig.Debris.gameObject.SetActive(true);
                }
                rig.Breach.localScale=Vector3.one*Mathf.Lerp(.18f,1,Mathf.Min(impact*2,1));
                float inset=role==Role.Kite ? .002f : .014f;
                rig.Debris.SetPositionAndRotation(pose.Position.World(f.GroundHeight-inset),f.GroundTilt*heading);
                rig.Debris.localScale=new Vector3(.63f+.37f*impact,1+.48f*Mathf.Sin(impact*Mathf.PI),.68f+.32f*impact);
            }
            var tint=pose.Dead ? Color.Lerp(new Color(.69f,.6f,.49f),new Color(.31f,.31f,.33f),impact)
                : Color.Lerp(Color.white,new Color(.54f,.47f,.39f),pose.Wear);
            if (rig.Tint!=tint)
            {
                rig.Tint=tint;
                Opacity(f,f.Opacity,true);
            }
            effects.Motor(role,f.DisplayPoint,rotation,pose,f.Phase,age,landed,pose.Transferring ? 1 : rig.Work,rig);
            rig.Settled=pose.Dead && landed>=(air ? .36f : .94f);
        }

        // Idle motion and visible gestures are presentation only. No reference
        // to a target, enemy order or underlying combat state is needed.
        void Traverse(Figure f,Role role,in Motion pose,Quaternion heading,float phase,float dt,float impact)
        {
            var v=f.Vehicle;
            if (pose.Dead)
            {
                v.Turret.localRotation=Quaternion.Euler(-7*impact,v.LastYaw+(f.Phase>.5f ? 23 : -23)*impact,6*impact);
                return;
            }
            if (pose.ActionUntil!=0 && pose.ActionFacing.sqrMagnitude>.5f)
            {
                f.ActionFacing=pose.ActionFacing;
                f.ActionUntil=pose.ActionUntil;
            }
            bool gesture=f.ActionUntil>0 && game.Ticks<f.ActionUntil+15;
            float target;
            if (gesture)
            {
                var local=Quaternion.Inverse(heading)*f.ActionFacing.World(0);
                target=Mathf.Atan2(-local.x,-local.z)*Mathf.Rad2Deg;
            }
            else
            {
                float sweep=phase*(role==Role.AFV ? 1.08f : role==Role.Tank ? .52f : .77f)+f.Phase*9;
                float range=role==Role.AFV ? 51 : role==Role.Warden ? 29 : 20;
                target=(Mathf.Sin(sweep)+.27f*Mathf.Sin(sweep*2.37f))*range/(1+v.Speed*.57f);
            }
            // A tank's heavy turret swings at about 40 degrees a second, the
            // pace the simulation allows it before it fires on a new target.
            bool heavyTurret=role==Role.Tank;
            float rate=gesture ? (heavyTurret ? 42 : 126) : role==Role.AFV ? 54 : 32;
            float delta=Mathf.DeltaAngle(v.Yaw,target);
            float step=Mathf.Clamp(delta*(1-Mathf.Exp(-dt*(gesture ? (heavyTurret ? 4 : 8) : 3))),-rate*dt,rate*dt);
            v.Yaw=f.Placed ? v.Yaw+step : target;
            v.Turret.localRotation=Quaternion.Euler(0,v.Yaw,0);
        }

        Quaternion Flight(Figure f,Role role,in Motion pose,float clock,Quaternion heading,float age,
                          float impact,ref float height)
        {
            var v=f.Vehicle;
            bool small=role==Role.Kite;
            float fall=pose.Dead ? Mathf.Clamp01(age/FlightFall) : 0;
            float t=fall*fall;
            float bank=f.Phase>.5f ? 1 : -1;
            float drift=Mathf.Sin(clock*1.81f);
            float hoverHeight=small ? 5.4f : 7.1f-.67f*Mathf.SmoothStep(0,1,v.Work);
            height+=(hoverHeight+drift*.19f)*(1-t);
            height+=Mathf.Sin(impact*Mathf.PI)*(small ? .07f : .19f)-impact*(small ? .064f : .32f);
            if (v.Gimbal)
                v.Gimbal.localRotation=Quaternion.Euler(Mathf.Lerp(-16+7*Mathf.Sin(clock*1.2f),-47,t),
                    Mathf.Lerp(35*Mathf.Sin(clock*.69f),bank*23,t),0);
            if (v.Port)
            {
                float tilt=-Mathf.Min(31,v.Speed*2.4f)*(1-t);
                v.Port.localRotation=Quaternion.Euler(tilt+impact*38,0,impact*9);
                v.Starboard.localRotation=Quaternion.Euler(tilt-impact*27,0,-impact*17);
            }
            // Integrate a linear rotor rundown analytically so skipping frames
            // or reacquiring sight during a crash never restarts the blades.
            float seconds=pose.Dead ? v.WreckTick*Skirmish.Step+FlightFall*(fall-.5f*t) :
                (game.Ticks+tickFraction)*Skirmish.Step;
            float spin=Mathf.Repeat(seconds*(small ? 1763 : 932)+f.Phase*180,360);
            for (int i=0;i<v.Rotors.Length;i++)
            {
                var rotor=v.Rotors[i];
                float bend=small && i%2==0 ? impact*33 : 0;
                rotor.localRotation=Quaternion.Euler(bend,(i%2==0 ? spin : -spin)+i*37,-bend*.4f);
                if (impact>0)
                    rotor.localScale=new Vector3(1-impact*(i%2==0 ? (small ? .81f : .38f) : .16f),1,1-impact*.27f);
            }
            var hover=heading*Quaternion.Euler(-v.Speed*.58f+drift*1.7f-18*t,
                drift*2+bank*fall*(small ? 146 : 33),v.Sway+bank*Mathf.Sin(fall*Mathf.PI)*27);
            if (fall<=0) return hover;
            var rest=f.GroundTilt*heading*Quaternion.Euler(-6,bank*(small ? 146 : 33),bank*(small ? 31 : 9));
            return Quaternion.Slerp(hover,rest,Mathf.SmoothStep(0,1,(fall-.81f)/.19f));
        }

        // Fit the support plane through the tyre patches, relative to the
        // normal at the vehicle centre. Each axle encounters a rut at its own
        // time. The tyres follow it immediately; the load rides on springs.
        Vector3 WheelBed(Figure f,Vector2 at,Quaternion heading)
        {
            var v=f.Vehicle;
            var frame=f.GroundTilt*heading;
            float sum=0,fore=0,side=0;
            for (int i=0;i<v.Axles.Length;i++)
            {
                var axle=v.Axles[i];
                axle.y=0;
                var patch=frame*axle;
                float surface=game.Map.Natural(at+patch.Ground());
                v.ContactHeight[i]=surface;
                float rise=Mathf.Clamp(surface-f.GroundHeight-patch.y,-.18f,.18f);
                sum+=rise;
                fore-=rise*(axle.z-v.AxleCentre);
                side+=rise*axle.x;
            }
            float pitch=fore/v.AxleMoment;
            float roll=side/(v.Track*v.Track*v.Axles.Length);
            return new Vector3(pitch*Mathf.Rad2Deg,roll*Mathf.Rad2Deg,sum/v.Axles.Length+pitch*v.AxleCentre);
        }

        bool GroundRide(Figure f,in Motion pose,Quaternion heading,Quaternion previous,float dt,ref float height)
        {
            var v=f.Vehicle;
            bool tracked=v.Hubs.Length>0;
            float speed=pose.Dead ? 0 : pose.Speed;
            float load=pose.Loaded ? 1 : 0;
            if (!f.Placed)
            {
                v.Speed=speed;
                v.Load=load;
                v.Steering=v.Brake=v.Pitching=v.Sway=v.YawRate=f.LastPrint=0;
                v.RideVelocity=v.Bed=Vector3.zero;
                if (v.DustUntil>0)
                {
                    System.Array.Clear(v.Dust,0,v.Dust.Length);
                    v.DustUntil=0;
                }
            }
            bool advance=f.Placed && !pose.Dead && dt>0;
            v.SampleStep=advance ? dt : 0;
            var offset=advance ? pose.Position-f.Point : Vector2.zero;
            var forward=heading*Vector3.back;
            float travel=Vector2.Dot(offset,forward.Ground());
            float turn=advance && !previous.Equals(heading) ?
                Mathf.Atan2(-Vector3.Dot(previous*Vector3.right,forward),Vector3.Dot(previous*Vector3.back,forward)) : 0;
            bool rolling=travel!=0 || turn!=0;
            if (rolling)
            {
                // The outside tyre has farther to go. On a skid turn one
                // track can reverse even as the centre moves forward.
                float arc=turn*v.Track;
                var run=new Vector2(travel-arc,travel+arc);
                v.Roll=Wrap(v.Roll-run*(Mathf.Rad2Deg/v.Radius),360);
                if (tracked)
                {
                    v.Run=Wrap(v.Run+run,v.Pitch);
                    if (v.Cab) v.EndRoll=Wrap(v.EndRoll-run*(Mathf.Rad2Deg/.472f),360);
                    v.TracksDirty=true;
                }
                // Retain spacing at fast forward; never backfill a teleport.
                const float spacing=.59f;
                float distance=offset.magnitude;
                f.LastPrint+=distance;
                if (distance>0 && f.LastPrint>=spacing)
                {
                    int count=Mathf.Min(3,(int)(f.LastPrint/spacing));
                    f.LastPrint=Mathf.Repeat(f.LastPrint,spacing);
                    var rear=pose.Position-forward.Ground()*v.Rear;
                    for (int i=0;i<count;i++)
                    {
                        var at=rear-offset*((f.LastPrint+spacing*i)/distance);
                        if (!game.Map.Bridge(at))
                            effects.Print(at,heading,true,v.Track,tracked ? .34f : .202f);
                    }
                }
            }

            float response=1-Mathf.Exp(-dt*6);
            // Use the filtered change per second, not the gap between
            // samples, so longer fast-forward frames don't amplify braking.
            float push=dt>0 ? Mathf.Clamp((speed-v.Speed)*response/(6*dt),-1,1) : 0;
            v.Speed=Mathf.Lerp(v.Speed,speed,response);
            v.YawRate=Mathf.Lerp(v.YawRate,dt>0 ? turn/dt : 0,response);
            if (Mathf.Abs(v.YawRate)<.001f) v.YawRate=0;
            v.Brake=Mathf.Lerp(v.Brake,Mathf.Clamp01((-push-.08f)*1.9f),response);
            // Wheelbase and curvature set the steering lock. At walking pace
            // the simulation can pivot in place, so cap the steering rack.
            float lockAngle=tracked || v.YawRate==0 ? 0 :
                Mathf.Atan2(v.YawRate*(v.Rear-v.Front),Mathf.Max(1.5f,v.Speed))*Mathf.Rad2Deg;
            float steer=Mathf.MoveTowards(v.Steering,Mathf.Clamp(lockAngle,-29,29),dt*117);
            bool changing=rolling || steer!=v.Steering || v.Load!=load;
            v.Steering=steer;
            v.Load=Mathf.MoveTowards(v.Load,load,dt*1.8f);

            if (!tracked && groundBlend>0 && !pose.Dead &&
                (!f.Placed || turn!=0 || !pose.Position.Equals(f.Point) || v.Suspension==0))
                v.Bed=WheelBed(f,pose.Position,heading);

            // A damped spring in pitch, roll and heave. The closed form gives
            // the same settling time at 4x, without frame-dependent integration.
            var target=new Vector3(push*2.5f,Mathf.Clamp(-v.YawRate*v.Speed*1.25f,-4,4),0);
            target*=tracked ? .43f : 1+.13f*v.Load;
            target+=new Vector3(.39f,0,-.047f)*v.Load;
            if (!pose.Dead) target+=v.Bed*groundBlend;
            var ride=new Vector3(v.Pitching,v.Sway,v.Heave);
            var error=ride-target;
            if (!f.Placed)
            {
                ride=target;
            }
            else if (dt>0 && error.sqrMagnitude+v.RideVelocity.sqrMagnitude>1e-6f)
            {
                // Freight lowers the natural frequency and settles more slowly.
                float step=dt*(1-.24f*v.Load);
                float decay=Mathf.Exp(-6*step), c=decay*Mathf.Cos(10*step), s=decay*Mathf.Sin(10*step)*.1f;
                ride=target+error*(c+6*s)+v.RideVelocity*s;
                v.RideVelocity=v.RideVelocity*(c-6*s)-error*(136*s);
                changing=true;
            }
            v.Pitching=ride.x;
            v.Sway=ride.y;
            v.Heave=ride.z;
            height+=v.Heave;
            return changing;

            static Vector2 Wrap(Vector2 value,float length) =>
                new Vector2(Mathf.Repeat(value.x,length),Mathf.Repeat(value.y,length));
        }

        void RunningGear(Figure f,in Motion pose,Quaternion chassis,float height,bool moved,float impact)
        {
            var v=f.Vehicle;
            if (v.Wheels.Length==0 || !moved && v.Suspension==groundBlend && v.Sunk==impact) return;
            v.Suspension=groundBlend;
            var minus=Quaternion.Euler(v.Roll.x,0,0);
            var plus=Quaternion.Euler(v.Roll.y,0,0);
            for (int i=0;i<v.Wheels.Length;i++)
            {
                var pivot=v.Axles[i];
                var local=pivot.x<0 ? minus : plus;
                if (pivot.z<0 && v.Steering!=0)
                {
                    // Inner tyre cuts tighter. A second steering axle closer
                    // to the rear bogie needs less lock than the leading pair.
                    float lockAngle=v.Steering*(v.Rear-pivot.z)/(v.Rear-v.Front);
                    lockAngle*=1-pivot.x*lockAngle*Mathf.Deg2Rad/(v.Rear-v.Front);
                    local=Quaternion.Euler(0,lockAngle,0)*local;
                }
                if (impact>0) local=Quaternion.Euler(0,0,Mathf.Sign(pivot.x)*impact*(i%2==0 ? 21 : 11))*local;
                if (groundBlend>0)
                {
                    var point=chassis*pivot;
                    float surface=pose.Dead ? game.Map.Natural(pose.Position+point.Ground()) : v.ContactHeight[i];
                    float suspension=surface+v.Radius-(height+point.y);
                    pivot.y+=Mathf.Clamp(suspension,-.155f,.155f)*groundBlend;
                }
                v.Wheels[i].SetLocalPositionAndRotation(pivot,local);
            }
        }

        // Each imported hub spans BOTH sides of its axle. Display the phase
        // of the facing side, switching only when the hub is seen edge-on.
        internal static void DrawTracks(VehicleRig v,Quaternion chassis,Camera camera)
        {
            if (!v.TracksDirty || camera.orthographicSize>=DetailSize) return;
            v.TracksDirty=false;
            bool minus=Vector3.Dot(chassis*Vector3.right,camera.transform.forward)>0;
            var wheel=Quaternion.Euler(minus ? v.Roll.x : v.Roll.y,0,0);
            var end=v.Cab ? Quaternion.Euler(minus ? v.EndRoll.x : v.EndRoll.y,0,0) : wheel;
            foreach (var hub in v.Hubs)
                hub.localRotation=v.Cab && Mathf.Abs(hub.localPosition.z)>v.Rear-.1f ? end : wheel;
            Slide(v.LeftBelt);
            Slide(v.RightBelt);

            void Slide(Transform belt)
            {
                var point=belt.localPosition;
                point.z=(point.x<0 ? v.Run.x : v.Run.y)-v.Pitch*.5f;
                belt.localPosition=point;
            }
        }
    }
}
