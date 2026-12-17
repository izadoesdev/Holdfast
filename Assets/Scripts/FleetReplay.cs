#if UNITY_EDITOR || UNITY_STANDALONE_OSX
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    // Both fixtures sample the actual rig. Ending work resets its clock,
    // so a reset while stowing must never count as a return to the cut.
    internal sealed class DigCycleCheck
    {
        readonly FieldView.VehicleRig rig;
        Quaternion cut;
        float phase,spill,cutHeight,dumpHeight;
        bool deployed,discharged;
        internal bool Complete { get; private set; }

        internal DigCycleCheck(FieldView.VehicleRig rig) => this.rig=rig;

        internal string Sample()
        {
            float previous=phase;
            phase=rig.DigCycle;
            if (!(phase>=0 && phase<1) || phase==previous || rig.Work<=0)
                throw new InvalidOperationException($"{rig.Body.name}: stopped digging at {phase}");
            if (phase<previous)
            {
                if (!discharged || rig.Spill!=0 || Quaternion.Angle(cut,rig.Cab.localRotation)>=.5f ||
                    Mathf.Abs(rig.Bucket.position.y-cutHeight)>=Mathf.Abs(rig.Bucket.position.y-dumpHeight))
                    throw new InvalidOperationException($"{rig.Body.name}: missing discharge or return to the cut");
                Complete=true;
            }
            if (!deployed && rig.Work==1)
            {
                deployed=true;
                cut=rig.Cab.localRotation;
                cutHeight=rig.Bucket.position.y;
                return "Work";
            }
            // Photograph the crest of the discharge, not its first speck.
            if (!discharged && rig.Spill>0 && rig.Spill<=spill)
            {
                if (!deployed || Quaternion.Angle(cut,rig.Cab.localRotation)<=5 || rig.Bucket.position.y<=cutHeight)
                    throw new InvalidOperationException($"{rig.Body.name}: bucket did not lift and swing before discharge");
                discharged=true;
                dumpHeight=rig.Bucket.position.y;
                return "Sweep";
            }
            spill=rig.Spill;
            return null;
        }

        internal void CheckStowed()
        {
            if (!Complete || rig.Work!=0 || rig.DigCycle!=0 || rig.Spill!=0)
                throw new InvalidOperationException($"{rig.Body.name}: excavator still working after stowing");
        }
    }

#if !UNITY_EDITOR
    public sealed partial class FieldView
    {
        internal static (float cutoff,int mask) ReplayDetail => (DetailSize,1<<DetailLayer);
        internal VehicleRig ReplayRig(Group group) => groups[group.Id][0].Vehicle;
    }

    public sealed partial class Skirmish
    {
        internal void ReplayShot(Person actor,Person subject) =>
            Shoot(actor,subject,Vector2.Distance(actor.Position,subject.Position));
    }

    public sealed partial class PlayerCheck
    {
        static IEnumerator VehicleCheck(FieldGame field,Camera lens,RenderTexture target,Person p,
            Transform body,bool rival,System.Action<int,System.Action> render)
        {
            void display(int frame) => render(frame,null);
            var game=field.Game;
            var role=p.Team.Role;
            var model=rival ? p.Team.Stats.RivalModel : p.Team.Stats.Model;
            var group=game.Groups[p.Team.Id];
            bool armored=Profile.Armored(role);
            using var film=DetailFilm.Open(lens,target,"Fleet"+model);
            void Record()
            {
                if (film==null) return;
                var (height,span)=role switch
                {
                    Role.Mole=>(2.1f,4.85f), Role.Tank=>(1.85f,4.76f),
                    Role.Hauler=>(1.89f,4.14f), Role.Warden=>(1.45f,2.91f),
                    Role.AFV=>(2.26f,3.89f), Role.Workshop=>(1.94f,3.55f),
                    Role.IFV=>(1.96f,3.51f), _=>(1.78f,3.18f)
                };
                var focus=body.position+Vector3.up*height;
                if (role==Role.Mole) focus-=body.forward*1.78f;
                if (role==Role.Tank) focus+=lens.transform.right*1.04f;
                film.Frame(focus,span);
            }
            var parts=body.GetComponentsInChildren<Transform>(true);
            Transform Part(string suffix) => parts.Single(t=>t.name==model+"_"+suffix);
            var doors=role switch
            {
                Role.Ambulance=>new[]{Part("DoorL"),Part("DoorR"),Part("Step_Detail")},
                Role.Workshop when rival=>new[]{Part("Gate"),Part("DoorL"),Part("DoorR")},
                Role.Workshop=>new[]{Part("Gate")},
                _=>Array.Empty<Transform>()
            };
            var belts=role is Role.Mole or Role.Tank or Role.IFV
                ? new[]{Part("BeltL_Detail"),Part("BeltR_Detail")} : Array.Empty<Transform>();
            var minZ=belts.Select(t=>t.localPosition.z).ToArray();
            var maxZ=(float[])minZ.Clone();
            var turret=parts.SingleOrDefault(t=>t.name.EndsWith("_Turret"));
            var emitter=armored ? Part("Emitter") : null;
            var extended=armored ? emitter.localPosition : Vector3.zero;
            Vector3 muzzle=default,launch=default;
            var debris=parts.Single(t=>t.name.EndsWith("_Debris"));
            var breach=Part("Breach");
            var wheels=parts.Where(t=>t.name.Contains("_Wheel") || t.name.Contains("_Roll")).ToArray();
            Require(!armored || turret && emitter.parent==Part("Cradle") && emitter.parent.parent==turret
                ? null : $"{role}: disconnected turret");
            Require(!debris.gameObject.activeSelf && !breach.gameObject.activeSelf && wheels.Length>0
                ? null : $"{role}: broken moving parts or visible debris at spawn");
            var subject=armored ? new Section(0,-1,Role.Scout,"Cue",p.Position,-1,game.Map,0).Leader : null;
            var idle=turret ? turret.localRotation : Quaternion.identity;
            var reference=wheels.Select(t=>t.localRotation).ToArray();
            var travel=new float[wheels.Length];
            var start=body.position;
            float scan=0;
            void Shot(string state)
            {
                Require(Drawn(body,lens) ? null : $"{role}: invisible at {state}");
                if (armored && state is "Flash" or "Recoil")
                {
                    var home=lens.transform.position;
                    var focus=body.position+Vector3.up*1.85f+lens.transform.right*1.04f;
                    lens.transform.position+=Vector3.ProjectOnPlane(focus-home,lens.transform.forward);
                    try
                    {
                        var tip=lens.WorldToViewportPoint(emitter.position);
                        Require(Drawn(emitter,lens) && tip.x>=0 && tip.x<=1 && tip.y>=0 && tip.y<=1 &&
                            tip.z>=lens.nearClipPlane && tip.z<=lens.farClipPlane
                            ? null : $"{role}: muzzle outside {state} capture at {tip}");
                        Save(lens,target,"Fleet"+model+state);
                    }
                    finally { lens.transform.position=home; }
                }
                else Photo(lens,target,"Fleet"+model+state,body);
            }

            void ZoomShots()
            {
                var rig=field.Rig;
                var focus=rig.Focus;
                var home=lens.transform.position;
                float span=rig.Span,closeSize=lens.orthographicSize;
                var at=body.position.Ground();
                var (cutoff,mask)=FieldView.ReplayDetail;
                try
                {
                    // Hold the last sample of the tick at opening zoom and twice its span.
                    rig.Center(at,fieldZoom:true);
                    foreach (bool near in new[]{true,false})
                    {
                        if (!near) rig.Frame(at,rig.Span*2);
                        display(-1);
                        string name="Fleet"+model+(near ? "Play" : "Wide");
                        float size=lens.orthographicSize;
                        bool detailed=(lens.cullingMask & mask)!=0;
                        Require(size*2==rig.Span && (near ? size<cutoff : size>cutoff) && detailed==near
                            ? null : $"{name}: span {rig.Span}, size {size}, detail layer {detailed}");
                        Require(Drawn(body,lens) ? null : $"{name}: invisible at span {rig.Span}");
                        var distant=body.Find(model+"_Running_LOD1");
                        if (distant)
                            Require(Drawn(distant,lens)!=near && Drawn(belts[0],lens)==near
                                ? null : $"{name}: missing or doubled running gear");
                        Save(lens,target,name);
                    }
                }
                finally
                {
                    // ModelChecks offsets the close lens independently of the rig.
                    rig.Frame(focus,span);
                    lens.orthographicSize=closeSize;
                    lens.transform.position=home;
                    display(-1);
                }
            }

            for (int frame=0;frame<(armored ? 240 : 150);frame++)
            {
                if (frame%3==0)
                {
                    bool moving=frame>=87 && frame<147;
                    MoveSample(p,moving ? 2.4f : 0,moving ? Duty.Moving : Duty.Waiting);
                    if (armored && frame>=24 && frame%24==0)
                    {
                        subject.Position=p.Position+(Quaternion.Euler(0,-53,0)*p.Facing.World(0)).Ground()*32;
                        p.Acquire(subject,game.Ticks+1);
                    }
                    if (armored) p.Traverse(game.Ticks+1);
                    if (frame==195) p.Wound(false,game.Ticks+1);
                }
                if (frame==150) render(frame,()=>game.ReplayShot(p,subject));
                else display(frame);
                yield return null;
                Record();
                for (int i=0;i<wheels.Length;i++)
                    travel[i]=Mathf.Max(travel[i],Quaternion.Angle(reference[i],wheels[i].localRotation));
                for (int i=0;i<belts.Length;i++)
                {
                    float z=belts[i].localPosition.z;
                    minZ[i]=Mathf.Min(minZ[i],z);
                    maxZ[i]=Mathf.Max(maxZ[i],z);
                }
                if (frame<24 && turret) scan=Mathf.Max(scan,Quaternion.Angle(idle,turret.localRotation));
                if (frame==86)
                {
                    Shot("Idle");
                    Require(!armored || scan>.1f ? null : $"{role}: no idle turret motion");
                    foreach (var door in doors)
                        Require(Quaternion.Angle(Quaternion.identity,door.localRotation)>75 && Drawn(door,lens)
                            ? null : $"{door.name} did not open while parked");
                    if (role==Role.Hauler)
                        Require(game.FriendlyMotion(group,0,1).Loaded && Drawn(Part("Freight"),lens) &&
                            Part("Canopy").localScale.z>.99f
                            ? null : "Loaded hauler has no freight");
                    ZoomShots();
                }
                if (frame==143)
                {
                    Shot("Moving");
                    Require(Vector2.Dot((body.position-start).Ground(),p.Facing)>1.8f ? null : $"{role}: no travel");
                    Require(travel.All(angle=>angle>20) ? null : $"{role}: stationary wheel");
                    foreach (var door in doors)
                        Require(Quaternion.Angle(Quaternion.identity,door.localRotation)<1 && Drawn(door,lens)
                            ? null : $"{door.name} did not close in motion");
                    for (int i=0;i<belts.Length;i++)
                        Require(maxZ[i]-minZ[i]>.12f && Drawn(belts[i],lens)
                            ? null : $"{belts[i].name} missing or stationary");
                }
                if (armored && frame==149)
                {
                    var pose=game.FriendlyMotion(group,0,1);
                    float error=Vector2.Angle((-turret.forward).Ground(),pose.ActionFacing);
                    Debug.Log($"FLEET {role}: pre-action error {error:F2}");
                    Require(pose.Aiming && !pose.Firing && error<9 ? null : $"{role}: late turret turn");
                    Shot("Turn");
                }
                if (frame is 150 or 152)
                {
                    var round=game.Shots.Last();
                    var rig=field.View.ReplayRig(group);
                    Require(round.Vehicle==group.Id && round.Tick==game.Ticks && rig.Emitter==emitter &&
                        rig.HasLaunch(round.Tick) && field.View.ShotRig(round)==rig
                        ? null : $"{role}: missing launch on the firing rig at {frame}");
                    var sample=rig.LaunchAt(round.Tick);
                    Require(Vector3.Distance(rig.Muzzle,emitter.position)<.002f &&
                        Vector2.Angle(rig.Bore.Ground(),p.ShotFacing)<2 &&
                        (frame==150 ? Vector3.Distance(sample,emitter.position)<.002f : sample==muzzle)
                        ? null : $"{role}: barrel or launch sample misaligned at {frame}");
                    // Only the flash follows recoil. Anchored rounds also project both points onto the verified lane.
                    var tip=emitter.position;
                    var expected=FieldView.Departure(round,frame==150 ? emitter.position : muzzle,ref tip);
                    var from=field.View.LaunchPoint(round,rig,out var flash);
                    Require(Vector3.Distance(from,expected)<.002f && Vector3.Distance(flash,tip)<.002f
                        ? null : $"{role}: tracer or flash left its firing path at {frame}");
                    if (frame==150)
                    {
                        muzzle=sample;
                        launch=from;
                        Shot("Flash");
                    }
                    else Require(from==launch ? null : $"{role}: departure moved during recoil");
                }
                if (frame==152)
                {
                    float stroke=emitter.localPosition.z-extended.z;
                    Require(stroke>.08f && stroke<.5f ? null : $"{role}: disconnected recoil");
                    var paused=new StillPose(parts);
                    display(-1);
                    yield return null;
                    paused.Sample();
                    paused.Check(role+" paused shot",.002f,.25f);
                    Shot("Recoil");
                }
                if (frame==189)
                    Require(emitter.localPosition==extended ? null : $"{role}: failed to recover");
                if (frame==239)
                {
                    Shot("Damaged");
                    var pose=game.FriendlyMotion(group,0,1);
                    float error=Vector2.Angle((-turret.forward).Ground(),pose.ActionFacing);
                    Debug.Log($"FLEET {role}: idle scan {scan:F2}, heading error {error:F2}, wear {pose.Wear:F2}");
                    Require(!pose.Dead && pose.Wear>0 && pose.Wear<1 && pose.DamageTick==p.DamageTick &&
                        !pose.Firing && pose.Aiming && error<12
                        ? null : $"{role}: damaged state or turret tracking incorrect");
                }
            }

            if (role==Role.IFV)
            {
                // The simulation checks cover the stock change and deployment.
                // Here replay the resulting pulse, including its release.
                var panels=rival ? new[]{Part("Gate"),Part("DoorL"),Part("DoorR")} : new[]{Part("Gate")};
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
                        float open=Quaternion.Angle(panel.localRotation,Quaternion.identity)/88;
                        bool correct=frame==52 ? open>.98f : frame!=21 ? open<.01f :
                            !rival ? open>.2f && open<.8f : i==0 ? open>.98f : open<.8f;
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
                var arm=new[]{Part("Cab"),Part("Boom"),Part("Stick"),Part("Bucket")};
                for (int i=1;i<arm.Length;i++)
                    Require(arm[i].parent==arm[i-1] ? null : $"{arm[i].name} disconnected");
                var rest=arm.Select(t=>t.localRotation).ToArray();
                var size=arm.Select(t=>t.localScale).ToArray();
                Quaternion[] working=null;
                var excursion=new float[arm.Length];
                var cycle=new DigCycleCheck(field.View.ReplayRig(group));
                int stowing=0;
                for (int frame=0;stowing<54;frame++)
                {
                    p.Duty=cycle.Complete ? Duty.Waiting : Duty.Working;
                    display(frame);
                    yield return null;
                    Record();
                    for (int i=1;i<arm.Length;i++)
                        Require(arm[i].localScale==size[i] ? null : $"{arm[i].name} stretched during dig");
                    if (cycle.Complete) { ++stowing; continue; }
                    string shot=cycle.Sample();
                    if (shot=="Work") working=arm.Select(t=>t.localRotation).ToArray();
                    if (shot!=null) Shot(shot);
                    if (working!=null)
                        for (int i=0;i<arm.Length;i++)
                            excursion[i]=Mathf.Max(excursion[i],Quaternion.Angle(working[i],arm[i].localRotation));
                }
                cycle.CheckStowed();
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
            StillPose asleep=null;
            var hull=body.GetComponentsInChildren<MeshRenderer>().OrderByDescending(r=>r.bounds.size.sqrMagnitude).First();
            for (int frame=0;frame<165;frame++)
            {
                display(frame);
                yield return null;
                Record();
                Require(hull.enabled && !hull.forceRenderingOff && hull.gameObject.activeInHierarchy
                    ? null : $"{role}: hull vanished during loss at frame {frame}");
                if (frame==8)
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
                if (frame==5) Shot("Impact");
                if (frame==105)
                    Require(Mathf.Abs(height)<.85f ? null : $"{role}: wreck not grounded, height {height:F2}");
                if (frame==120) asleep=new StillPose(parts);
                asleep?.Sample();
            }
            Shot("Wreck");
            Require(Drawn(debris,lens) && Drawn(breach,lens) && breach.position.y>body.position.y &&
                breach.localScale.y>.99f ? null : $"{role}: missing or misplaced wreckage");
            Debug.Log($"FLEET {role}: altitude {initial:F2} to {Altitude():F2}, peak step {peak:F3} m");
            asleep.Check(role+" wreck",.01f,.5f);

            // Force a real visibility change, then check the very first visible
            // frame, including all wheel and turret angles.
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
#endif
}
#endif
