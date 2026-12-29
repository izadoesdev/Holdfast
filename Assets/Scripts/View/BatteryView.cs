using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal sealed class BatteryRig
        {
            internal readonly Transform[] Exits;
            readonly VehicleRig vehicle;
            internal bool Aft => vehicle.Spec.FacesAft;
            Transform Yoke => vehicle.Turret;
            Transform Tube => vehicle.Cradle;
            Transform centre, blade, port, starboard;
            Vector3 portStowed, starboardStowed;
            Support left, right;
            float lastOpen;
            readonly Role role;
            readonly Transform chassis;
            readonly float rest, elevation;
            internal readonly float Rise;
            float lastSwing, lastPitch, lastSlide;
            Vector2 lastLay;
            Quaternion lastHome;
            int rounds=-1;
            Transform beam;
            Vector3 seated;
            // Emitter is the end face of the pod. The bridge is cut
            // out of the cradle at import, with its origin still at the trunnion.
            const float PodLength=4.133f;
            internal static readonly Vector3 PodEye=new(0,.37f,PodLength/2);
            internal static readonly Vector3 Hook=new(0,.588f,-4.723f);
            float exchange,previousTime,startYaw;
            float? loadingYaw;
            int handover=-1,truck;
            bool servicing;

            internal BatteryRig(VehicleRig rig,Role family)
            {
                vehicle=rig;
                chassis=rig.Body;
                role=family;
                string asset=rig.Spec.Build;
                elevation=Skirmish.BatteryElevation(role);
                Rise=BattleMath.Tan(elevation*Mathf.Deg2Rad);
                rest=TravelPitch(asset);
                // Simulation reads the same numbered tubes from the flat prefab.
                // A single bore uses the gun's emitter instead of a rack.
                rig.Spec.LoadPlates();
                int count=rig.Spec.Plates.Exits.Length;
                if (count==1) return;
                Exits=new Transform[count];
                for (int i=0;i<count;i++) Exits[i]=chassis.Find(asset+"_Tube"+i.ToString("00"));
            }

            internal static float TravelPitch(string asset) => VehicleModel.For(asset).TravelPitch;

            internal void Bind()
            {
                if (Exits!=null)
                    foreach (var exit in Exits) exit.SetParent(vehicle.Emitter,true);
                if (role==Role.Himars)
                {
                    beam=Tube.Find("Hoist");
                    seated=vehicle.Emitter.localPosition;
                }
                if (rest!=0)
                {
                    lastPitch=rest;
                    Tube.localRotation=Quaternion.Euler(rest,0,0);
                }
                if (vehicle.Spec.Build=="ChinaSokol")
                {
                    port=chassis.Find("ChinaSokol_JackL");
                    starboard=chassis.Find("ChinaSokol_JackR");
                }
                if (vehicle.Spec.Build=="RivalTOS1A")
                {
                    blade=chassis.Find("RivalTOS1A_Blade");
                    port=chassis.Find("RivalTOS1A_LegL");
                    starboard=chassis.Find("RivalTOS1A_LegR");
                    portStowed=port.localPosition;
                    starboardStowed=starboard.localPosition;
                }
                if (vehicle.Spec.Build!="Badger") return;
                centre=chassis.Find("Badger_RoofDoorC");
                centre.SetParent(vehicle.RightLid,true);
                left=new Support(this,"L");
                right=new Support(this,"R");
            }

            // A leg is diagonal in the flat export. Stretch only along its own
            // axis so the foot stays planted and its diameter stays constant.
            readonly struct Support
            {
                readonly Transform axis, collar;
                readonly float length;

                internal Support(BatteryRig mount,string side)
                {
                    var leg=mount.chassis.Find("Badger_MortarLeg"+side);
                    collar=mount.chassis.Find("Badger_MortarCollar"+side);
                    collar.SetParent(mount.Tube,true);
                    axis=new GameObject("Bipod "+side).transform;
                    axis.SetParent(mount.Yoke,false);
                    var delta=collar.position-leg.position;
                    length=delta.magnitude;
                    axis.SetPositionAndRotation(leg.position,Quaternion.LookRotation(delta,mount.Yoke.up));
                    leg.SetParent(axis,true);
                }

                internal void Align()
                {
                    var delta=collar.position-axis.position;
                    axis.rotation=Quaternion.LookRotation(delta,axis.parent.up);
                    axis.localScale=new Vector3(1,1,delta.magnitude/length);
                }
            }

            // Sample while the crew is in sight. A second glimpse can wait for
            // the first to fade, even if the crew has since disappeared.
            internal Vector2 Lay { get; private set; }
            internal int FireTick { get; private set; }=-1;
            float deployment, age;
            int covers=-1;

            internal void Observe(Person p,float now,bool own)
            {
                var team=p?.Team;
                Lay=team?.Lay ?? Vector2.zero;
                covers=p==null ? 0 : own ? p.Ammo : -1;
                deployment=team==null ? 0 : Mathf.Clamp01(team.LaidAt>=0 ?
                    1-(team.LaidAt-now)/team.Stats.SetTicks : (team.PackUntil-now)/team.Stats.PackTicks);
                FireTick=p!=null && p.MortarFireUntil>0 ? p.MortarFireUntil-Person.FireGestureTicks : -1;
                age=FireTick>=0 ? (now-FireTick)*Skirmish.Step : -1;
                if (!beam) return;
                // Only a friendly empty rack alongside a supply truck has an
                // exchange window. Depots and top-ups simply change the seals.
                float dt=Mathf.Max(0,now-previousTime)*Skirmish.Step;
                previousTime=now;
                if (!own || p==null)
                {
                    exchange=0;
                    handover=-1;
                }
                else if (covers==0 && team.Mission==null && !p.TravelPending && !p.Crew.Disabled &&
                    p.SupplySeen>=0 && p.SupplySeen>=p.UnsafeUntil && now-p.SupplySeen<11 && p.SupplyReady>now)
                {
                    if (handover!=p.SupplyReady || truck!=p.SupplyFrom)
                    {
                        handover=p.SupplyReady;
                        truck=p.SupplyFrom;
                        if (exchange==0) loadingYaw=null;
                    }
                    float t=1-Mathf.Abs(1-2*(p.SupplyReady-now)/Person.HandoverTicks);
                    exchange=Mathf.Max(Mathf.Clamp01(t),exchange-dt*.5f);
                }
                else exchange=Mathf.MoveTowards(exchange,0,dt*.5f);
            }

            // Prefer the tail. A supply truck can itself be parked behind
            // the launcher. Try either side before keeping the load aboard.
            bool Room(FieldView view,float yaw)
            {
                if (view==null) return true;
                var axis=-(chassis.rotation*Quaternion.Euler(0,yaw,0)*Vector3.forward).Ground().normalized;
                var ring=Yoke.position.Ground();
                var game=view.game;
                var supplier=game.People[truck];
                if (Routes.Overlap(new Vector2(2.85f,.78f),ring+axis*4.8f,axis,
                    Routes.WreckSize(supplier.Team),supplier.Position,supplier.Facing)) return false;
                return game.Map.Routes.OpenSegment(ring+axis*2,ring+axis*7.6f,Travel.Wheel,true);
            }

            void Exchange(FieldView view,ref float pitch)
            {
                if (!loadingYaw.HasValue)
                {
                    loadingYaw=Room(view,180) ? 180 : Room(view,90) ? 90 : Room(view,-90) ? -90 : 0;
                    startYaw=Yoke.localEulerAngles.y;
                }
                if (loadingYaw==0) return;
                float Phase(float from,float to) => Mathf.SmoothStep(0,1,(exchange-from)/(to-from));
                // Lift clear of the cab before slewing. Only move the pod
                // after the bridge has lifted past the top row of tubes.
                float lift=Phase(0,.06f);
                pitch=Mathf.Lerp(pitch,12,lift)*(1-Phase(.27f,.34f));
                float yaw=Mathf.LerpAngle(startYaw,loadingYaw.Value,Phase(.06f,.27f));
                Yoke.localRotation=Quaternion.Slerp(Yoke.localRotation,Quaternion.Euler(0,yaw,0),lift);
                var pack=vehicle.Emitter;
                var released=seated-Vector3.forward*5.1f;
                pack.localPosition=Vector3.Lerp(seated,released,Phase(.45f,.8f));
                // Extend to the plumb line over the released pod, even on a grade.
                float rise=.36f*Phase(.34f,.42f);
                var up=Yoke.InverseTransformDirection(Vector3.up);
                var offset=released+PodEye-Hook;
                float reach=offset.z+(rise-offset.y)*up.z/up.y;
                beam.localPosition=new Vector3(0,rise,reach*Phase(.41f,.73f));
                bool suspended=exchange>.8f;
                if (suspended)
                {
                    // Rest on the highest contact along the two skids.
                    if (lastPitch!=0) Tube.localRotation=Quaternion.identity;
                    float drop=view==null ? 1.66f+VehicleLift : float.PositiveInfinity;
                    if (view!=null)
                        for (int z=0;z<=8;z++)
                        for (int s=-1;s<=1;s+=2)
                        {
                            var point=pack.TransformPoint(new Vector3(s*.496f,-.376f,z*(PodLength/8)));
                            float ground=Footing.Surface(view.game.Map,point.Ground());
                            drop=Mathf.Min(drop,point.y-ground);
                        }
                    pack.position+=Vector3.down*(Mathf.Max(0,drop)*Phase(.8f,.985f));
                }
                if (exchange>.34f && view!=null) view.hoists.Add((Tube,beam,suspended ? pack : null));
            }

            internal void Pose(FieldView view=null)
            {
                // Only friendly ammunition can change the two end covers of a
                // sealed pod. Keep the exit transforms alive for flight effects.
                if (vehicle.Spec.Build=="Himars" && rounds!=covers)
                {
                    for (int i=0;i<Exits.Length;i++)
                        Exits[i].gameObject.SetActive(covers<0 || i>=Exits.Length-covers);
                    rounds=covers;
                }
                float set=deployment;
                if (lastOpen!=set)
                {
                    lastOpen=set;
                    float open=Mathf.SmoothStep(0,1,centre ? (set-.16f)/.22f : set/.42f);
                    if (centre)
                    {
                        // Fold the centre over the right leaf before opening both
                        // outwards. Reverse the sequence only after the tube clears.
                        centre.localRotation=Quaternion.Euler(0,0,-180*Mathf.SmoothStep(0,1,set/.16f));
                        vehicle.LeftLid.localRotation=Quaternion.Euler(0,0,161*open);
                        vehicle.RightLid.localRotation=Quaternion.Euler(0,0,-159*open);
                        vehicle.Gate.localRotation=Quaternion.Euler(117*Mathf.SmoothStep(0,1,set/.38f),0,0);
                    }
                    else if (blade)
                    {
                        blade.localRotation=Quaternion.Euler(55*open,0,0);
                        var drop=new Vector3(0,-.54f,.405f)*open;
                        port.localPosition=portStowed+drop;
                        starboard.localPosition=starboardStowed+drop;
                    }
                    else if (port)
                    {
                        port.localRotation=Quaternion.Euler(0,0,80*open);
                        starboard.localRotation=Quaternion.Euler(0,0,-80*open);
                    }
                }
                if (centre) set=Mathf.InverseLerp(.38f,1,set);
                // Clear the PCL cab channel before traversing, in both directions.
                float start=port ? .42f : .18f;
                float swing=Lay.sqrMagnitude>.5f ? Mathf.SmoothStep(0,1,Mathf.InverseLerp(start,1,set)) : 0;
                if (swing>0)
                {
                    // The bed can rock under a fixed world-space firing direction.
                    var home=chassis.rotation;
                    if (servicing || swing!=lastSwing || !home.Equals(lastHome) || !Lay.Equals(lastLay))
                    {
                        var forward=(Aft ? Lay : -Lay).World(0);
                        Yoke.rotation=Quaternion.Slerp(home,Quaternion.LookRotation(forward),swing);
                        lastHome=home;
                        lastLay=Lay;
                    }
                }
                else if (lastSwing!=0 || servicing) Yoke.localRotation=Quaternion.identity;
                lastSwing=swing;
                float pitch=Mathf.SmoothStep(rest,elevation,set);
                if (exchange>0)
                {
                    servicing=true;
                    Exchange(view,ref pitch);
                }
                else if (servicing)
                {
                    servicing=false;
                    beam.localPosition=Vector3.zero;
                    vehicle.Emitter.localPosition=seated;
                }
                if (vehicle.Spec.Build=="ChinaSokol") pitch=Mathf.Max(pitch,swing>0 ? 16 : rest);
                float slide=0;
                if (age>0 && age<1)
                {
                    // The floor-mounted mortar stays on its foot. Only open rails flex.
                    var (travel,seconds)=vehicle.Spec.BatterySlide;
                    slide=BarrelSlide(age,travel,seconds);
                    if (Exits!=null)
                    {
                        float flick=Stroke(age,0,.068f,.09f,.25f)-.31f*Stroke(age,.19f,.29f,.31f,.52f);
                        pitch+=flick*(role==Role.Branik ? 3.4f : 2.65f);
                    }
                }
                if (pitch==lastPitch && slide==lastSlide) return;
                lastPitch=pitch;
                lastSlide=slide;
                Tube.localRotation=Quaternion.Euler(Aft ? -pitch : pitch,0,0);
                vehicle.Main.Recoil(-1,slide);
                vehicle.AlignLauncher();
                if (centre)
                {
                    left.Align();
                    right.Align();
                }
            }
        }
    }
}
