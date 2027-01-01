using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // All pivots are authored in vehicle space. Link the moving subtrees
        // once, before the model is moved, scaled or given its unit name.
        internal sealed class RotorRig
        {
            readonly Rotorcraft craft;
            readonly TailRotor fan;
            readonly Transform rotor,upper,tail,pilot,second,gimbal,stabilator;
            readonly Vector3 tailAxis;
            readonly float tailRpm,headRate,direction;
            readonly (Transform blade,Vector3 pin,Renderer skin)[] blades;
            readonly Renderer tailSkin;
            readonly (Transform door,Vector3 pin)[] doors;
            readonly (Transform door,Vector3 home,Vector3 end,Transform chief,float glance)[] sliders;
            readonly Transform[] missiles,rockets;
            readonly float droop,hinge,grip;
            Vector2 previous;
            internal Vector3 Hub => rotor.position;
            internal float YawRate => craft.YawRate;
            internal float Wash { get; private set; }
            // What the plants under it lie in: the wake, over about a second, or they would jump at touchdown and take-off.
            internal float Draught { get; private set; }
            // A wreck turns nothing and stirs nothing.
            internal void Still() => Wash=Draught=0;
            // How much dust already hangs around it, as a share of what the air there can carry (FleetEffects.Downwash).
            internal float Laden, LadenAt=float.NegativeInfinity;
            // How far the picture has moved each point of a hull that hovers, for whatever hangs on it.
            float still, drawnAt;
            Vector3 rules,shown;
            Quaternion turned;

            // A pilot holds a hover by hand. The hull wanders about its place and he brings it back, and each push he gives it
            // is a tilt, by the law that flies it anywhere else. Metres forward, up and left, then degrees.
            internal (Vector3 Way,Vector2 Tilt,float Yaw) Hover(in Motion pose,float seed,float seconds,float dt,bool first)
            {
                float want=pose.Dead || pose.Falling ? 0 : Mathf.SmoothStep(0,1,pose.FlightHeight/3)*
                    (1-Mathf.SmoothStep(0,1,pose.FlightVelocity.magnitude/(10*Laws.Knot)));
                still=first ? want : Mathf.MoveTowards(still,want,dt*(pose.Falling ? 1 : .5f));
                if (still==0) return default;
                var (way,push,yaw)=Laws.HoverDrift(seconds,seed);
                return (still*way,-still*new Vector2(Laws.Bank(push.x),Laws.Bank(push.y)),still*yaw);
            }

            internal void Hangs(Vector3 at,Quaternion pose,Vector3 drawn,Quaternion turn,float tick) =>
                (rules,shown,turned,drawnAt)=(at,drawn,turn*Quaternion.Inverse(pose),tick);

            internal bool Shown(float tick) => Mathf.Abs(tick-drawnAt)<=2;

            // Where a point of the hull went, or null if it isn't this one's.
            internal Vector3? Carried(Vector3 point,float tick) => Shown(tick) &&
                (point-rules).Ground().sqrMagnitude<craft.Radius*craft.Radius && Mathf.Abs(point.y-rules.y)<craft.Radius ?
                shown+turned*(point-rules)-point : null;
            float azimuth,tailAngle,open,spin,sweep,tailSweep,flap;
            int left=-1,right=-1,pods=-1;

            internal RotorRig(Transform body,string asset,VehicleSpec spec,float bladeGrip)
            {
                Transform Part(string name,Transform parent=null)
                {
                    var part=body.Find(asset+"_"+name);
                    if (parent && part) part.SetParent(parent,true);
                    return part;
                }
                craft=spec.Airframe;
                fan=craft.Tail;
                rotor=Part("Rotor");
                Part("Rotor_Detail",rotor);
                upper=Part("RotorUpper");
                if (upper) Part("RotorUpper_Detail",upper);
                direction=craft.Clockwise ? 1 : -1;
                tail=Part("TailRotor");
                Transform Head(string seat) => Part(seat+"Head_Detail",Part(seat+"_Detail"));
                pilot=Head("Pilot");
                headRate=spec.Gun?.Traverse ?? Posture.Pace(Stance.Stand)/Skirmish.Step;
                blades=new (Transform,Vector3,Renderer)[craft.Blades*(upper ? 2 : 1)];
                for (int i=0;i<blades.Length;i++)
                {
                    var blade=i<craft.Blades ? Part("Blade"+i,rotor) : Part("UpperBlade"+(i-craft.Blades),upper);
                    blades[i]=(blade,Vector3.Cross(blade.localPosition,Vector3.up).normalized,blade.GetComponent<Renderer>());
                }
                var rest=Part("BladeRest").localPosition-rotor.localPosition;
                hinge=blades[0].blade.localPosition.magnitude;
                grip=bladeGrip;
                droop=Mathf.Atan2(-rest.y,rest.Ground().magnitude-hinge)*Mathf.Rad2Deg;
                if (tail)
                {
                    if (fan.Blades==0) throw new System.ArgumentException(asset+" has no tail rotor in Laws.Flight.cs");
                    var shaft=Part("TailAxis");
                    tailAxis=shaft ? (tail.localPosition-shaft.localPosition).normalized : Vector3.right;
                    tailRpm=craft.TailRpm;
                    tailSkin=tail.GetComponent<Renderer>();
                }
                if (craft.PassengerKg>0)
                {
                    stabilator=Part("Stabilator");
                    second=Head("Copilot");
                    sliders=new[]{Slider("L"),Slider("R")};
                    return;

                    (Transform,Vector3,Vector3,Transform,float) Slider(string side)
                    {
                        var door=Part("Slider"+side);
                        Part("Slider"+side+"_Glass",door);
                        var chief=Head("Chief"+side);
                        var rope=Part("Rope"+side).localPosition;
                        var glance=chief ? rope-body.InverseTransformPoint(chief.position) : default;
                        glance.y=0;
                        float yaw=Vector3.SignedAngle(Vector3.right*Mathf.Sign(rope.x),glance,Vector3.up);
                        return (door,door.localPosition,Part("Slider"+side+"End").localPosition,chief,yaw);
                    }
                }
                second=Head("Gunner");
                gimbal=Part("Gimbal");
                (Transform,Vector3) Hatch(string seat)
                {
                    var door=Part("Door"+seat);
                    Part(seat+"_Glass",door);
                    return (door,(Part("Door"+seat+"End").localPosition-door.localPosition).normalized);
                }
                doors=new[]{Hatch("Pilot"),Hatch("Gunner")};
                int Capacity(VehicleMount id) => System.Array.Find(spec.Secondary,s=>s.Id==id).Gun?.Capacity ?? 0;
                missiles=new Transform[spec.MissileCapacity];
                rockets=new Transform[Capacity(VehicleMount.Aux)];
                for (int i=0;i<missiles.Length;i++) missiles[i]=Part("Store"+i);
                for (int i=0;i<rockets.Length;i++)
                {
                    var cap=Part((i%2==0 ? "RocketL" : "RocketR")+(i/2).ToString("00"));
                    cap.gameObject.layer=DetailLayer;
                    rockets[i]=cap;
                }
            }

            // All blades look alike, so between two pictures they may pass less than half the gap from one to the next, or they seem
            // to stand or turn backwards. After this share of a gap (the golden ratio's third power) they never come to rest on the
            // same places. The camera's pictures are then a little slower than the rotor, as in any film.
            const float Stride=.236f;

            internal void Update(in Motion pose,float dt,VehicleRig rig,bool first)
            {
                // Powered standby has flat blades. Coast down only when power or crew is lost.
                bool turning=pose.RotorPowered;
                float before=first ? (turning ? 1 : 0) : spin;
                spin=craft.Spin(before,turning,dt);
                Wash=pose.FlightHeight>0 ? pose.Wash*spin : 0;
                Draught=first ? Wash : Mathf.Lerp(Draught,Wash,1-Mathf.Exp(-dt));
                float elapsed=(before+spin)*.5f*dt;
                azimuth=Mathf.Repeat(azimuth+Mathf.Min(craft.Rpm*6*elapsed,Stride*360/craft.Blades),360);
                if (tail) tailAngle=Mathf.Repeat(tailAngle+Mathf.Min(tailRpm*6*elapsed,Stride*360/fan.Blades),360);
                rotor.localRotation=Quaternion.Euler(0,direction*azimuth,0);
                if (upper) upper.localRotation=Quaternion.Euler(0,-direction*azimuth,0);
                if (tail) tail.localRotation=Quaternion.AngleAxis(tailAngle,tailAxis);
                // UH-60A hover proxy (NASA TM-85890). Positive X lowers the aft edge.
                if ((first || before!=spin) && stabilator)
                    stabilator.localRotation=Quaternion.Euler(39*spin,0,0);
                flap=spin*spin*(droop+(pose.FlightHeight>0 ? pose.Coning : 0));
                // At rest or when the tip travels less than its own chord keep the solid blade.
                if (dt>0 || first)
                {
                    float shutter=dt>0 ? dt : Laws.Shutter;
                    sweep=Laws.BladeSweep(craft.Rpm*spin,shutter);
                    tailSweep=Laws.BladeSweep(tailRpm*spin,shutter);
                    if (sweep*craft.Radius<=craft.MeanChord) sweep=0;
                    if (tailSweep*fan.Radius<=fan.Chord) tailSweep=0;
                }
                // The turning blades themselves cast the shadow, on ground, roofs and their own hull alike.
                foreach (var (blade,pin,skin) in blades)
                {
                    blade.localRotation=Quaternion.AngleAxis(flap,pin);
                    skin.shadowCastingMode=sweep==0 ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
                }
                if (tail) tailSkin.shadowCastingMode=tailSweep==0 ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
                // Follow the displayed path and traversed gun, never a hidden target.
                var travel=pose.Position-previous;
                previous=pose.Position;
                pilot.parent.gameObject.SetActive(rig.Manned);
                second.parent.gameObject.SetActive(rig.Manned);
                float heading=0;
                if (rig.Manned)
                {
                    var axis=rig.Body.InverseTransformDirection((first || travel==default ? pose.Facing : travel.normalized).World(0));
                    heading=Mathf.Atan2(-axis.x,-axis.z)*Mathf.Rad2Deg;
                    float pitch=Mathf.Asin(Mathf.Clamp(axis.y,-1,1))*Mathf.Rad2Deg;
                    Look(pilot,heading,pitch);
                    if (sliders!=null) Look(second,heading,pitch);
                    else
                    {
                        Look(second,rig.Yaw,rig.Elevation);
                        gimbal.localRotation=Quaternion.Euler(rig.Elevation,rig.Yaw,0);
                    }
                }
                void Look(Transform head,float yaw,float pitch)
                {
                    const float limit=1.15f*Mathf.Rad2Deg; // Same seated turn as the gun crews.
                    var look=Quaternion.Euler(Mathf.Clamp(pitch,-limit/2,limit/2),Mathf.Clamp(yaw,-limit,limit),0);
                    head.localRotation=first ? look : Quaternion.RotateTowards(head.localRotation,look,dt*headRate);
                }
                if (sliders!=null)
                {
                    foreach (var (door,home,end,chief,glance) in sliders)
                    {
                        door.localPosition=Vector3.Lerp(home,end,pose.DoorOpen);
                        if (!chief) continue;
                        chief.parent.gameObject.SetActive(rig.Manned);
                        if (rig.Manned) Look(chief,Mathf.Lerp(heading,glance,pose.DoorOpen),0);
                    }
                    return;
                }
                open=Mathf.MoveTowards(open,pose.FlightHeight==0 && pose.Transferring ? 1 : 0,dt);
                foreach (var (door,pin) in doors) door.localRotation=Quaternion.AngleAxis(58*open,pin);
                int l=pose.Stores(VehicleMount.MissileL),r=pose.Stores(VehicleMount.MissileR),n=pose.Stores(VehicleMount.Aux);
                if (left!=l || right!=r)
                    for (int i=0;i<missiles.Length;i++)
                        missiles[i].gameObject.SetActive(i/2>=missiles.Length/2-(i%2==0 ? l : r));
                if (pods!=n)
                    for (int i=0;i<rockets.Length;i++) rockets[i].gameObject.SetActive(i>=rockets.Length-n);
                (left,right,pods)=(l,r,n);
            }

            // Ends of blades that have struck the ground and flown off, and how far each gets before something stops it.
            (Transform part,Vector3 from,Quaternion turn,Vector3 along,float delay,float reach)[] loose;
            float looseSpeed, looseTurn, looseLength;

            internal void Snap(VehicleLoss.Snapped ends,System.Func<string,Mesh,Transform> part)
            {
                loose=new (Transform,Vector3,Quaternion,Vector3,float,float)[blades.Length];
                looseLength=ends.Length;
                (looseSpeed,looseTurn)=Laws.BladeThrow(craft,Mathf.Max(.1f,spin),looseLength);
                for (int i=0;i<blades.Length;i++)
                {
                    var hub=i<craft.Blades ? rotor : upper;
                    var pin=blades[i].blade.position;
                    var arm=(pin-hub.position).normalized;
                    var along=direction*(i<craft.Blades ? 1 : -1)*Vector3.Cross(Vector3.up,arm.Ground().normalized.World(0));
                    // One after the other, as they come round.
                    float delay=(float)(i%craft.Blades)/craft.Blades*60/(craft.Rpm*Mathf.Max(.1f,spin));
                    loose[i]=(part("_Loose"+i,ends.Blade),pin+ends.Arm*arm,Quaternion.LookRotation(arm,hub.up),along,delay,-1);
                    loose[i].part.SetPositionAndRotation(loose[i].from,loose[i].turn);
                }
            }

            // True once they all lie still.
            internal bool Fling(Battlefield map,float age)
            {
                bool still=true;
                float drag=Laws.BladeReach(craft), brake=Laws.HullGrip(Laws.Field)*Shell.Gravity;
                for (int i=0;i<loose.Length;i++)
                {
                    ref var b=ref loose[i];
                    float t=age-b.delay;
                    if (t<=0) { still=false; continue; }
                    // The middle carries on straight, and the ends turn round it.
                    float drop=Mathf.Max(.1f,b.from.y-map.Natural(b.from.Ground())), air=Mathf.Sqrt(2*drop/Shell.Gravity);
                    float flown=drag*Mathf.Log(1+looseSpeed*Mathf.Min(t,air)/drag);
                    if (t>air)
                    {
                        float speed=looseSpeed/(1+looseSpeed*air/drag), slide=Mathf.Min(t-air,speed/brake);
                        flown+=(speed-.5f*brake*slide)*slide;
                        still&=slide<t-air;
                    }
                    else still=false;
                    if (b.reach<0)
                        for (b.reach=0;b.reach<200 && map.Size.Inside((b.from+b.along*b.reach).Ground(),1) &&
                            map.StructureAt((b.from+b.along*b.reach).Ground(),.5f*looseLength)==null;) b.reach+=1;
                    flown=Mathf.Min(flown,b.reach);
                    var at=(b.from+b.along*flown).Ground();
                    float ground=map.Natural(at)+.05f, down=Mathf.Clamp01(t/air);
                    // Whatever slows its way slows its turning as much. The tip was ahead, so the hub end comes round.
                    float side=Vector3.Dot(Vector3.Cross(Vector3.up,b.turn*Vector3.forward),b.along)>0 ? 1 : -1;
                    var turn=Quaternion.AngleAxis(-side*looseTurn/looseSpeed*flown*Mathf.Rad2Deg,Vector3.up);
                    var flat=Quaternion.FromToRotation(b.turn*Vector3.up,Vector3.up);
                    // It ends its fall on the ground where it is by then, which can lie lower than where it broke off.
                    b.part.SetPositionAndRotation(at.World(Mathf.Lerp(b.from.y,ground,down*down)),
                        turn*Quaternion.Slerp(Quaternion.identity,flat,down)*b.turn);
                }
                return still;
            }

            internal void Disc(List<FieldEffects.TintVertex> points,float alpha)
            {
                if (alpha<=0 || sweep==0 && tailSweep==0) return;
                // Dark paint in the light of the hour.
                var sun=RenderSettings.sun;
                var light=RenderSettings.ambientSkyColor.linear;
                if (sun) light+=sun.color.linear*(sun.intensity*Mathf.Max(0,-sun.transform.forward.y));
                var paint=light*new Color(.0089f,.0102f,.0093f);
                if (sweep>0)
                {
                    var normal=rotor.up;
                    float cone=Mathf.Tan((flap-droop)*Mathf.Deg2Rad);
                    // The two coaxial sets cone upwards but trail in opposite directions.
                    foreach (var (blade,_,_) in blades)
                    {
                        var hub=blade.parent;
                        float trail=hub==rotor ? -direction : direction;
                        // Centre the exposure on the displayed pin, including the handoff from solid blades.
                        var arm=blade.position-hub.position;
                        var radial=Quaternion.AngleAxis(-.5f*sweep*trail*Mathf.Rad2Deg,normal)*arm.normalized;
                        Blade(hub.position,normal*trail,radial,arm.magnitude,craft.Radius,
                            craft.MeanChord,sweep,cone*trail,rootChord:grip);
                    }
                }
                if (tailSweep>0)
                {
                    var axis=tail.parent.TransformDirection(tailAxis);
                    var up=tail.TransformDirection(Vector3.ProjectOnPlane(Vector3.up,tailAxis).normalized);
                    // Once a blade sweeps past its neighbour, show mean coverage for the whole fan.
                    float arc=fan.Pair!=0 ? tailSweep : Mathf.Min(tailSweep,2*Mathf.PI/fan.Blades);
                    for (int i=0;i<fan.Blades;i++)
                    {
                        float angle=fan.Phase+(fan.Pair!=0 ? i%2*fan.Pair+180*(i/2) : 360f*i/fan.Blades);
                        float offset=i%2==0 ? fan.Depth : -fan.Depth;
                        Blade(tail.position+offset*axis,-axis,Quaternion.AngleAxis(angle,axis)*up,
                            fan.Root,fan.Radius,fan.Chord,arc,0,fan.Pair==0 && arc*fan.Blades>=2*Mathf.PI);
                    }
                }

                // A blade of finite chord crosses each point gradually. The exposure is
                // the overlap of the shutter interval and the blade's angular width.
                void Blade(Vector3 centre,Vector3 axis,Vector3 radial,float root,float radius,float chord,float arc,float slope,
                    bool closed=false,float rootChord=0)
                {
                    int steps=Mathf.CeilToInt(arc*radius/chord);
                    var lift=axis*slope;
                    centre-=lift*root;
                    float knee=Mathf.Clamp(chord/arc,root,radius);
                    var inner=Ring(root,rootChord>0 ? rootChord : chord);
                    if (rootChord>0 && root<.2f*radius) Band(.2f*radius);
                    if (knee>root) Band(knee);
                    float mid=Mathf.Sqrt(root*radius);
                    if (mid>root) Band(mid);
                    if (radius>mid) Band(radius);

                    (Vector3 lead,Vector3 first,Vector3 trail,Quaternion step,Color tint) Ring(float r,float localChord)
                    {
                        float width=closed ? 0 : localChord/r;
                        float flat=Mathf.Abs(arc-width);
                        Vector3 At(float angle) => Quaternion.AngleAxis(angle*Mathf.Rad2Deg,axis)*radial*r;
                        var tint=new Color(paint.r,paint.g,paint.b,alpha*Laws.BladeCoverage(localChord,r,arc));
                        return (At(-width/2),At((arc-flat)/2),At(arc+width/2),
                            Quaternion.AngleAxis(flat*Mathf.Rad2Deg/steps,axis),tint);
                    }

                    void Band(float radiusOfBand)
                    {
                        var outer=Ring(radiusOfBand,chord);
                        var a=inner.first;
                        var b=outer.first;
                        var u=centre+lift*root;
                        var v=centre+lift*radiusOfBand;
                        if (!closed)
                        {
                            points.Add(new(u+inner.lead,Color.clear)); points.Add(new(v+outer.lead,Color.clear));
                            points.Add(new(v+b,outer.tint)); points.Add(new(u+a,inner.tint));
                        }
                        for (int j=0;j<steps;j++)
                        {
                            points.Add(new(u+a,inner.tint)); points.Add(new(v+b,outer.tint));
                            a=inner.step*a; b=outer.step*b;
                            points.Add(new(v+b,outer.tint)); points.Add(new(u+a,inner.tint));
                        }
                        if (!closed)
                        {
                            points.Add(new(u+a,inner.tint)); points.Add(new(v+b,outer.tint));
                            points.Add(new(v+outer.trail,Color.clear)); points.Add(new(u+inner.trail,Color.clear));
                        }
                        inner=outer;
                        root=radiusOfBand;
                    }
                }
            }
        }

        readonly List<RotorRig> airframes=new();

        // How far a hovering hull has carried the top of this man's rope, and how much of that reaches him.
        (Vector3 top,float share) RopeSway(in Motion pose)
        {
            if (pose.ClimbHeight<=0) return default;
            float floor=pose.Lift-pose.Vault-pose.ClimbHeight*(1-pose.Climb), tick=game.Ticks+tickFraction;
            var sill=pose.RopeAt.World(floor+pose.ClimbHeight);
            foreach (var hull in airframes)
                if (hull.Carried(sill,tick) is Vector3 top) return (top,Mathf.Clamp01((pose.Lift-floor)/pose.ClimbHeight));
            return default;
        }

        // How far the lowest part of an airframe in this attitude hangs below its own datum. Below zero once the gear has
        // folded and the belly is the lowest part. The model looks backwards.
        static float Clearance(VehicleSpec spec,Quaternion turn,bool bellied=false)
        {
            var up=Quaternion.Inverse(turn)*Vector3.up;
            up=new Vector3(-up.z,up.y,up.x);
            return -Vector3.Dot(Laws.Lowest(spec,up,bellied),up);
        }

        // Where an aircraft first touches the ground.
        internal static Vector3 Touches(VehicleSpec spec,Vector3 at,Quaternion turn)
        {
            var up=Quaternion.Inverse(turn)*Vector3.up;
            var point=Laws.Lowest(spec,new Vector3(-up.z,up.y,up.x));
            return at+turn*new Vector3(point.z,point.y,-point.x);
        }

        // How many seconds after that all of the hull is down and its tanks burst.
        internal float Lands(VehicleSpec spec,in Motion pose)
        {
            var craft=spec.Airframe;
            if (craft.Radius<=0 || spec.Plates==null || pose.SinkRate<=0) return 0;
            var hull=spec.Plates.Hull;
            var (pitch,bank,lever)=Struck(spec,VehicleTilt(pose.Position),Quaternion.LookRotation(-pose.Facing.World(0)),pose);
            bool over=lever<0;
            var gyration=Laws.Gyration*craft.Radius;
            float sink=pose.SinkRate;
            float Down(float angle,float edge,float gyre) => angle==0 ? 0 :
                Laws.Tips(Mathf.Abs(angle)*Mathf.Deg2Rad,edge,hull.center.y,gyre,sink).seconds;
            return Mathf.Max(Down(pitch,hull.max.x-spec.Plates.Rotor.x,gyration.y),
                Down(over ? bank-Mathf.Sign(bank)*90 : bank,.5f*(Mathf.Abs(lever)+(over ? hull.center.y : hull.extents.z)),gyration.x));
        }

        // How it struck, against the slope it lies on as its bed is, and how far inside its gear its weight then is.
        static (float pitch,float bank,float lever) Struck(VehicleSpec spec,Quaternion ground,Quaternion heading,in Motion pose)
        {
            var struck=(Quaternion.Inverse(ground*heading)*heading*Quaternion.Euler(pose.FlightTilt.x,0,pose.FlightTilt.y)).eulerAngles;
            float bank=Mathf.DeltaAngle(0,struck.z), lean=Mathf.Abs(bank)*Mathf.Deg2Rad;
            var hull=spec.Plates.Hull;
            return (Mathf.DeltaAngle(0,struck.x),bank,hull.extents.z*Mathf.Cos(lean)-hull.center.y*Mathf.Sin(lean));
        }

        // From the attitude it struck in down to its bed. Past the balance point over the gear it goes onto its side.
        static (float Pitch,float Bank,float Height) Fallen(Figure f,in Motion pose,Quaternion heading,float age,out bool down)
        {
            var rig=f.Vehicle;
            var hull=rig.Spec.Plates.Hull;
            var (pitch,bank,lever)=Struck(rig.Spec,f.GroundTilt,heading,pose);
            float centre=hull.center.y, half=hull.extents.z;
            bool over=rig.Bellied ? rig.Rolled : lever<0;
            var bed=rig.Bed;
            if (over) bed.y=Mathf.Sign(bank)*90;
            // Mean of the lever it starts with and the one it ends with.
            lever=.5f*(Mathf.Abs(lever)+(over ? centre : half));
            float nose=hull.max.x-rig.Spec.Plates.Rotor.x;
            var gyration=Laws.Gyration*rig.Spec.Airframe.Radius;
            float p=Laws.Topple(pitch-bed.x,nose,centre,gyration.y,pose.SinkRate,age,out bool level);
            float b=Laws.Topple(bank-bed.y,lever,centre,gyration.x,pose.SinkRate,age,out bool still);
            down=level && still;
            pitch=bed.x+(pitch-bed.x)*p;
            bank=bed.y+(bank-bed.y)*b;
            // The bed already carries the height of the gear on it.
            var turn=Quaternion.Euler(pitch,0,bank);
            float gear=Clearance(rig.Spec,turn), rise=gear-Clearance(rig.Spec,Quaternion.Euler(rig.Bed.x,0,rig.Bed.y));
            // Folding gear lets it down at the speed it came with.
            if (rig.Bellied) rise-=Mathf.Min(pose.SinkRate*age,gear-Clearance(rig.Spec,turn,true));
            else rise=Mathf.Max(0,rise);
            return (pitch,bank,f.GroundHeight+VehicleLift+bed.z+rise);
        }

        // In the air as the rules have it, afterwards from the attitude it struck in down to its bed.
        static (float Pitch,float Bank,float Height) Attitude(Figure f,in Motion pose,Quaternion heading,float age,out bool down)
        {
            if (pose.Dead) return Fallen(f,pose,heading,age,out down);
            down=false;
            var tilt=pose.FlightTilt;
            // The nose or a blade grip meets the ground before the middle does.
            float level=!pose.Falling ? pose.FlightLevel : Mathf.Max(pose.FlightLevel,f.GroundHeight+VehicleLift+
                Clearance(f.Vehicle.Spec,Quaternion.Inverse(f.GroundTilt)*heading*Quaternion.Euler(tilt.x,0,tilt.y)));
            return (tilt.x,tilt.y,level);
        }

        static bool Sliding(in Motion pose,Battlefield map,float age,ref Vector2 at)
        {
            float brake=Laws.HullGrip(Laws.SoilAt(map,pose.Position-pose.Slid))*Shell.Gravity;
            float whole=pose.Slid.magnitude, t=Mathf.Min(age,pose.Skid/brake), gone=(pose.Skid-.5f*brake*t)*t;
            if (gone>=whole-.001f || t<age) return false;
            at-=pose.Slid*(1-gone/whole);
            return true;
        }
    }
}
