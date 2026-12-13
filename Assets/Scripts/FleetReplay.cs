#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    public sealed partial class PlayerCheck
    {
        static IEnumerator VehicleCheck(FieldGame field,Camera lens,RenderTexture target,Person p,
            Transform body,System.Action<int> display)
        {
            var game=field.Game;
            var role=p.Team.Role;
            var group=game.Groups[p.Team.Id];
            bool air=p.Team.Stats.Travel==Travel.Air;
            bool armored=Profile.Armored(role);
            using var film=DetailFilm.Open(lens,target,"Fleet"+role);
            void Record()
            {
                if (film==null) return;
                var (height,span)=role switch
                {
                    Role.Kite=>(.21f,.62f), Role.Kestrel=>(3.35f,7.41f),
                    Role.Mole=>(2.1f,4.85f), Role.Tank=>(1.85f,4.46f),
                    Role.Hauler=>(1.89f,4.14f), Role.Warden=>(1.92f,3.85f),
                    Role.IFV=>(1.9f,3.67f), _=>(1.78f,3.18f)
                };
                var focus=body.position+Vector3.up*height;
                if (role==Role.Mole) focus-=body.forward*1.78f;
                film.Frame(focus,span);
            }
            var parts=body.GetComponentsInChildren<Transform>(true);
            Transform Part(string suffix) => parts.Single(t=>t.name==role+"_"+suffix);
            var doors=role switch
            {
                Role.Ambulance=>new[]{Part("DoorL"),Part("DoorR")},
                Role.Workshop=>new[]{Part("Gate")},
                _=>Array.Empty<Transform>()
            };
            var belts=role is Role.Mole or Role.Tank or Role.IFV
                ? new[]{Part("BeltL_Detail"),Part("BeltR_Detail")} : Array.Empty<Transform>();
            var minZ=belts.Select(t=>t.localPosition.z).ToArray();
            var maxZ=(float[])minZ.Clone();
            var tilts=role==Role.Kestrel ? new[]{Part("TiltL"),Part("TiltR")} : Array.Empty<Transform>();
            var gimbal=air ? Part("Gimbal") : null;
            var gaze=gimbal ? gimbal.localRotation : Quaternion.identity;
            float sweep=0;
            var turret=parts.SingleOrDefault(t=>t.name.EndsWith("_Turret"));
            var debris=parts.Single(t=>t.name.EndsWith("_Debris"));
            var breach=Part("Breach");
            var rotors=parts.Where(t=>t.name.Contains("_Rotor")).ToArray();
            var wheels=parts.Where(t=>t.name.Contains("_Wheel") || t.name.Contains("_Roll")).ToArray();
            Require(!armored || turret ? null : $"{role}: missing turret pivot");
            Require(!debris.gameObject.activeSelf && !breach.gameObject.activeSelf && (air ? rotors.Length>0 : wheels.Length>0)
                ? null : $"{role}: broken moving parts or visible debris at spawn");
            var subject=armored ? new Section(0,-1,Role.Scout,"Cue",p.Position,-1,game.Map,0).Leader : null;
            var idle=turret ? turret.localRotation : Quaternion.identity;
            var rotating=air ? rotors : wheels;
            var reference=rotating.Select(t=>t.localRotation).ToArray();
            var travel=new float[rotating.Length];
            var start=body.position;
            float scan=0;
            void Shot(string state)
            {
                Require(Drawn(body,lens) ? null : $"{role}: invisible at {state}");
                Photo(lens,target,"Fleet"+role+state,body);
            }

            for (int frame=0;frame<(armored ? 240 : 150);frame++)
            {
                if (frame%3==0)
                {
                    bool moving=frame>=87 && frame<147;
                    MoveSample(p,moving ? 2.4f : 0,moving ? Duty.Moving : Duty.Waiting);
                    if (armored && (frame==96 || frame==129))
                    {
                        subject.Position=p.Position+(Quaternion.Euler(0,58,0)*p.Facing.World(0)).Ground()*10;
                        p.Acquire(subject,game.Ticks+1);
                    }
                    if (frame==150)
                    {
                        p.Wound(false,game.Ticks+1);
                        p.ShotFacing=p.LookFacing;
                        p.FireUntil=game.Ticks+32;
                    }
                }
                display(frame);
                yield return null;
                Record();
                for (int i=0;i<rotating.Length;i++)
                    travel[i]=Mathf.Max(travel[i],Quaternion.Angle(reference[i],rotating[i].localRotation));
                for (int i=0;i<belts.Length;i++)
                {
                    float z=belts[i].localPosition.z;
                    minZ[i]=Mathf.Min(minZ[i],z);
                    maxZ[i]=Mathf.Max(maxZ[i],z);
                }
                if (gimbal) sweep=Mathf.Max(sweep,Quaternion.Angle(gaze,gimbal.localRotation));
                if (frame<87 && turret) scan=Mathf.Max(scan,Quaternion.Angle(idle,turret.localRotation));
                if (frame==86)
                {
                    Shot("Idle");
                    Require(!armored || scan>.1f ? null : $"{role}: no idle turret motion");
                    if (air) Require(travel.All(angle=>angle>45) ? null : $"{role}: stationary rotor");
                    foreach (var door in doors)
                        Require(Quaternion.Angle(Quaternion.identity,door.localRotation)>75 && Drawn(door,lens)
                            ? null : $"{door.name} did not open while parked");
                    foreach (var tilt in tilts)
                        Require(Quaternion.Angle(Quaternion.identity,tilt.localRotation)<1
                            ? null : $"{tilt.name} not vertical in hover");
                    if (role==Role.Hauler)
                        Require(game.FriendlyMotion(group,0,1).Loaded && Drawn(Part("Freight"),lens) &&
                            Part("Canopy").localScale.z>.99f
                            ? null : "Loaded hauler has no freight");
                }
                if (frame==143)
                {
                    Shot("Moving");
                    Require(Vector2.Dot((body.position-start).Ground(),p.Facing)>1.8f ? null : $"{role}: no travel");
                    if (!air) Require(travel.All(angle=>angle>20) ? null : $"{role}: stationary wheel");
                    foreach (var door in doors)
                        Require(Quaternion.Angle(Quaternion.identity,door.localRotation)<1 && Drawn(door,lens)
                            ? null : $"{door.name} did not close in motion");
                    for (int i=0;i<belts.Length;i++)
                        Require(maxZ[i]-minZ[i]>.12f && Drawn(belts[i],lens)
                            ? null : $"{belts[i].name} missing or stationary");
                    foreach (var tilt in tilts)
                        Require(Mathf.DeltaAngle(0,tilt.localEulerAngles.x)<-4
                            ? null : $"{tilt.name} did not pitch forward");
                    if (gimbal)
                    {
                        Debug.Log($"FLEET {role}: gimbal sweep {sweep:F2}");
                        Require(sweep>3 && Drawn(gimbal,lens) ? null : $"{role}: gimbal missing or stationary");
                    }
                }
                if (armored && frame==149)
                {
                    var pose=game.FriendlyMotion(group,0,1);
                    float error=Vector2.Angle((-turret.forward).Ground(),pose.ActionFacing);
                    Debug.Log($"FLEET {role}: pre-action error {error:F2}");
                    Require(pose.Aiming && !pose.Firing && error<9 ? null : $"{role}: late turret turn");
                    Shot("Turn");
                }
                if (frame==239)
                {
                    Shot("Damaged");
                    var pose=game.FriendlyMotion(group,0,1);
                    float error=Vector2.Angle((-turret.forward).Ground(),pose.ActionFacing);
                    Debug.Log($"FLEET {role}: idle scan {scan:F2}, heading error {error:F2}, wear {pose.Wear:F2}");
                    Require(!pose.Dead && pose.Wear>0 && pose.Wear<1 && pose.DamageTick==p.DamageTick &&
                        pose.Firing && Vector2.Dot(pose.ActionFacing,p.ShotFacing)>.99f && error<12
                        ? null : $"{role}: damaged state or turret tracking incorrect");
                }
            }

            if (role is Role.Kestrel or Role.IFV)
            {
                // The simulation checks cover the stock change and deployment.
                // Here replay the resulting pulse, including its release.
                var panels=air ? new[]{Part("DoorL"),Part("DoorR")} : new[]{Part("Gate")};
                var shut=panels.Select(t=>t.localPosition).ToArray();
                p.Team.BeginTransfer(game.Ticks+1);
                int frames=(p.Team.TransferUntil-game.Ticks-1)*3;
                for (int frame=0;frame<frames+54;frame++)
                {
                    display(frame);
                    yield return null;
                    Record();
                    if (frame!=21 && frame!=52 && frame!=frames+53) continue;
                    for (int i=0;i<panels.Length;i++)
                    {
                        var panel=panels[i];
                        float open=air ? Vector3.Distance(panel.localPosition,shut[i])/1.64f :
                            Quaternion.Angle(panel.localRotation,Quaternion.identity)/88;
                        bool correct=frame==21 ? open>.2f && open<.8f : frame==52 ? open>.98f : open<.01f;
                        Require(correct && Drawn(panel,lens) ? null :
                            $"{panel.name} transfer at frame {frame}: {open:P0} open");
                    }
                    if (frame==52) Shot("Transfer");
                }
                Debug.Log($"FLEET {role}: {panels.Length} service panels opened and closed");
            }
            if (role==Role.Hauler)
            {
                // Compare the same parked position and deployed gate with and
                // without freight, independent of the truck's movement.
                p.Duty=Duty.Working;
                for (int i=0;i<48;i++) { display(i); yield return null; Record(); }
                var gate=Part("Gate");
                Require(Quaternion.Angle(Quaternion.identity,gate.localRotation)>75 && Drawn(gate,lens)
                    ? null : "Hauler gate failed to deploy");
                Shot("Loaded");
                p.Team.Reserve=0;
                var canopy=Part("Canopy");
                for (int i=0;i<42;i++)
                {
                    display(i);
                    yield return null;
                    Record();
                    if (i==16) Require(canopy.localScale.z>.2f && canopy.localScale.z<.85f ? null : "Canvas snapped");
                }
                Require(!game.FriendlyMotion(group,0,1).Loaded && !Part("Freight").gameObject.activeInHierarchy &&
                    canopy.localScale.z<.1f ? null : "Empty hauler retained its freight or cover");
                Shot("Empty");
                p.Duty=Duty.Waiting;
            }
            if (role==Role.Mole)
            {
                var arm=new[]{Part("Cab"),Part("Boom"),Part("Bucket")};
                Require(arm[1].parent==arm[0] && arm[2].parent==arm[1] ? null : "Mole arm hierarchy disconnected");
                var rest=arm.Select(t=>t.localRotation).ToArray();
                var working=new Quaternion[3];
                var excursion=new float[3];
                for (int frame=0;frame<198;frame++)
                {
                    p.Duty=frame<144 ? Duty.Working : Duty.Waiting;
                    display(frame);
                    yield return null;
                    Record();
                    if (frame==48)
                        for (int i=0;i<arm.Length;i++) working[i]=arm[i].localRotation;
                    if (frame>48 && frame<144)
                        for (int i=0;i<arm.Length;i++)
                            excursion[i]=Mathf.Max(excursion[i],Quaternion.Angle(working[i],arm[i].localRotation));
                    if (frame==48) Shot("Work");
                    if (frame==119) Shot("Sweep");
                }
                Shot("Parked");
                for (int i=0;i<arm.Length;i++)
                {
                    float residual=Quaternion.Angle(rest[i],arm[i].localRotation);
                    Debug.Log($"FLEET {arm[i].name}: sweep {excursion[i]:F2}, idle error {residual:F2}");
                    Require(excursion[i]>5 && residual<.5f && Drawn(arm[i],lens)
                        ? null : $"{arm[i].name} did not cycle and return to idle");
                }
            }

            // Only armored roles survive a hit. For the rest the first damage
            // frame is already terminal; don't fabricate an impossible Wear.
            int death=game.Ticks+1;
            for (int n=p.Injuries;n<Profile.Durability(role);n++) p.Wound(true,death);
            var before=body.position;
            float Altitude() => body.position.y-game.Map.Natural(body.position.Ground());
            float initial=Altitude(),peak=0;
            int descending=0;
            StillPose asleep=null;
            var hull=body.GetComponentsInChildren<MeshRenderer>().OrderByDescending(r=>r.bounds.size.sqrMagnitude).First();
            for (int frame=0;frame<165;frame++)
            {
                display(frame);
                yield return null;
                Record();
                Require(hull.enabled && !hull.forceRenderingOff && hull.gameObject.activeInHierarchy
                    ? null : $"{role}: hull vanished during loss at frame {frame}");
                if (frame==(air ? 47 : 8))
                {
                    var paused=new StillPose(parts);
                    int tick=game.Ticks;
                    for (int i=0;i<8;i++)
                    {
                        display(-1);
                        yield return null;
                        paused.Sample();
                    }
                    paused.Check(role+" paused loss",.002f,.25f);
                    Require(game.Ticks==tick && Drawn(body,lens) ? null : $"{role}: loss not held on pause");
                }
                var pose=game.FriendlyMotion(group,0,1);
                Require(pose.Dead && pose.Wear==1 && pose.DamageTick==death && !pose.Firing
                    ? null : $"{role}: missing terminal damage sample");
                float height=Altitude();
                peak=Mathf.Max(peak,Vector3.Distance(body.position,before));
                before=body.position;
                if (air && height>1 && height<initial-1) ++descending;
                if (frame==5) Shot("Impact");
                if (frame==48 && air) Shot("Descent");
                if (frame==105)
                    Require(Mathf.Abs(height)<.85f ? null : $"{role}: wreck not grounded, height {height:F2}");
                if (frame==120) asleep=new StillPose(parts);
                asleep?.Sample();
            }
            Shot("Wreck");
            Require(Drawn(debris,lens) && Drawn(breach,lens) && breach.position.y>body.position.y &&
                breach.localScale.y>.99f ? null : $"{role}: missing or misplaced wreckage");
            Debug.Log($"FLEET {role}: altitude {initial:F2} to {Altitude():F2}, descent {descending} frames, peak step {peak:F3} m");
            Require(!air || initial>4 && descending>=20 && peak<.65f ? null : $"{role}: discontinuous crash");
            asleep.Check(role+" wreck",.01f,.5f);

            // Force a real visibility change, then check the very first visible
            // frame, including all wheel, turret and rotor angles.
            var home=lens.transform.position;
            lens.transform.position+=lens.transform.right*40;
            for (int i=0;i<6;i++) { display(i); yield return null; }
            Require(body.GetComponentsInChildren<Renderer>().All(r=>r.forceRenderingOff || !r.enabled)
                ? null : $"{role}: camera move did not cull wreck");
            lens.transform.position=home;
            display(0);
            yield return null;
            Require(Drawn(body,lens) ? null : $"{role}: wreck lost on reentry");
            asleep.Sample();
            asleep.Check(role+" reentry",.02f,1);

            // Advance only the replay clock to the last live tick and expiry.
            while (game.Ticks<death+Person.WreckTicks-2) game.AdvancePoseClock();
            for (int i=0;i<3;i++) { display(i); yield return null; }
            Require(Drawn(body,lens) ? null : $"{role}: wreck disappeared before 75 seconds");
            for (int i=0;i<3;i++) { display(i); yield return null; }
            Require(!Drawn(body,lens) ? null : $"{role}: wreck still visible at 75 seconds");
        }
    }
}
#endif
