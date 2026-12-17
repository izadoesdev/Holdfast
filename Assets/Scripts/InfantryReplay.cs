#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        internal bool WatchThrow(Person p,Person target) => TryThrow(p,target);

        // Put a round on a repeatable line. CombatStep still owns the
        // landing check, pressure, injury rolls, displacement and expiry.
        internal Grenade WatchGrenade(Person thrower,Person subject,Vector2 aim,bool spotted)
        {
            var round=GrenadeFlight(thrower,subject,aim,out var room);
            live.Add((round,room,spotted));
            AllGrenades.Add(round);
            if (spotted) alderView.Grenades.Add(round);
            thornView?.Grenades.Add(round);
            return round;
        }

        internal void WatchShell(Vector2 at,int remaining)
        {
            var tube=at+Vector2.right*(at.x>Map.Size.Width/2 ? -120 : 120);
            Ballistics(120,out _,out _,out float seconds);
            int flight=Mathf.RoundToInt(seconds/Step);
            var round=new Shell(tube.World(Map.Elevation(tube)+1),ShellLanding(at,out _,launch:true),-1,
                Ticks+remaining-flight,flight,false,false,false,++nextAudioId);
            shells.Add(round);
            thornView?.Shells.Add(round);
            inbound.Add((shells.Count-1,null,null));
        }
    }

    public sealed partial class FieldView
    {
        internal string WatchPose(Person actor)
        {
            var f=groups[actor.Team.Id][actor.Slot];
            if (f.OverviewFrame==Time.frameCount) return "Overview";
            if (!f.Shown || f.CarryHidden) return "Hidden";
            if (f.WindowBlend) return $"Window {f.Rise:P0}";
            if (f.MotionDetail.Operator!=null) return f.MotionDetail.Operator.Armed ? "Rifle" : "Controller";
            return f.ClipName ?? "Rig";
        }

        internal Vector3? WatchHead(Person actor)
        {
            var f=groups[actor.Team.Id][actor.Slot];
            return f.Shown && !f.CarryHidden && f.Upper is { Valid:true } ? f.Upper.Bones[3].position : null;
        }

        internal void WatchFloor(Structure house,int level) => buildings[house.Id].FloorLock=level;

        internal (float pack,float knee) HandoffGaps(Person patient,Person helper)
        {
            var body=groups[patient.Team.Id][patient.Slot];
            var carrier=groups[helper.Team.Id][helper.Slot];
            // Narrow knee and palm radii from trousers and glove in Art/people.py.
            float knee=Vector3.Distance(Palm(carrier.Upper.Bones,9),body.Right.knee.position)
                -.082f*body.Stature-.032f*carrier.Stature;
            if (body.Person.Load==FieldLoad.NoPack)
                throw new System.InvalidOperationException("Trench handoff needs a loaded pack");
            // The central panel of the Line pack, inside the rounded corners on every cut.
            var panel=new Bounds(new Vector3(0,0,.203f),new Vector3(.24f,.2f,.14f));
            var chest=body.Upper.Bones[1];
            var head=SkullCenter(carrier.Upper.Bones[3],carrier.Stature);
            var local=Quaternion.Inverse(chest.rotation)*(head-chest.position)/body.Stature;
            return (Mathf.Sqrt(panel.SqrDistance(local))*body.Stature-SkullRadius*carrier.Stature,knee);
        }

        // Exercise each member through the same differential fitting path as
        // replacements. The view's cached occupant must agree with both skins.
        internal void Wardrobe(Person actor,bool rival)
        {
            var f=groups[actor.Team.Id][actor.Slot];
            var body=f.Body;
            var material=rival ? "Uniform_Rival" : "Uniform";
            if (f.ModelRole!=actor.MemberRole)
                throw new System.InvalidOperationException($"{body.name}: expected {actor.MemberRole} in slot {actor.Slot}");
            var skins=body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var uniform=Resources.Load<Material>("Field/Materials/"+material);
            if (actor.MemberRole==Role.Drone)
            {
                var held=skins.SingleOrDefault(PlayerCheck.HandProp);
                if (!held || !held.sharedMesh || held.sharedMaterials.Length!=1 || held.sharedMaterial!=uniform ||
                    !held.bones.Any(b=>b && b.name=="Prop") || !held.bones.Any(b=>b && b.name=="Controller"))
                    throw new System.InvalidOperationException($"{body.name}: missing bound operator kit");
                skins=skins.Where(s=>s!=held).ToArray();
            }
            var meshes=skins.Select(s=>s.sharedMesh).ToArray();
            if (!uniform || skins.Length!=2 || meshes[0]==meshes[1] || skins.Any(s=>s.sharedMaterials.Length!=1))
                throw new System.InvalidOperationException($"{body.name}: expected two LODs sharing {material}");

            if (rival)
            {
                var pair=RivalUniform(actor.Team.Stats.Member(actor.Slot));
                foreach (var skin in skins)
                    if (skin.sharedMesh!=(skin.gameObject.layer==FarLayer ? pair.far : pair.near))
                        throw new System.InvalidOperationException($"{body.name}: opposing skin was not bound");
            }

            void Verify(int key,PersonalKit kit)
            {
                var person=f.Person;
                if (person.Key!=key || person.Load!=kit.Load || person.Item!=kit.Carried ||
                    kit.Load==FieldLoad.NoPack && person.Pack!=0)
                    throw new System.InvalidOperationException($"{body.name}: wrong kit at key {key}");
                for (int i=0;i<skins.Length;i++)
                {
                    var skin=skins[i];
                    var mesh=meshes[i];
                    if (skin.sharedMesh!=mesh || skin.sharedMaterial!=uniform || skin.HasPropertyBlock())
                        throw new System.InvalidOperationException($"{skin.name}: unshared {material} at key {key}");
                    // The basis has no weight. Every other shape, including
                    // anything left behind by the previous kit, must be zero.
                    int Selected(string channel,int value)
                    {
                        if (value==0) return -1;
                        int index=Individual.Shape(mesh,channel+value);
                        if (index<0) throw new System.InvalidOperationException($"{mesh.name}: missing {channel}{value}");
                        return index;
                    }
                    int face=Selected("Face",person.Face), dress=Selected("Dress",person.Dress),
                        pack=Selected("Pack",person.Pack), load=Selected("Load",(int)person.Load),
                        item=Selected("Special",(int)person.Item);
                    for (int j=0;j<mesh.blendShapeCount;j++)
                    {
                        bool active=j==face || j==dress || j==pack || j==load || j==item;
                        if (skin.GetBlendShapeWeight(j)!=(active ? 100 : 0))
                            throw new System.InvalidOperationException($"{mesh.name}: incorrect {mesh.GetBlendShapeName(j)} at key {key}");
                    }
                }
            }

            Verify(actor.Key,actor.Kit);
            var seen=new bool[12,6,6];
            var bags=new int[seen.GetLength(2)];
            int count=0;
            try
            {
                for (int key=0;key<2048 && count<seen.Length;key++)
                {
                    var next=new Individual(key);
                    if (seen[next.Face,next.Dress,next.Pack]) continue;
                    seen[next.Face,next.Dress,next.Pack]=true;
                    bags[next.Pack]=key;
                    count++;
                    Dress(f,key,default);
                    Verify(key,default);
                }
                if (count!=seen.Length) throw new System.InvalidOperationException($"{body.name}: only {count} outfits exercised");
                foreach (int key in bags)
                for (var load=FieldLoad.Full;load<=FieldLoad.NoVest;load++)
                for (var item=Special.None;item<=Special.Rope;item++)
                {
                    var kit=new PersonalKit(load,item);
                    Dress(f,key,kit);
                    Verify(key,kit);
                }
            }
            finally { Dress(f,actor.Key,actor.Kit); }
            Verify(actor.Key,actor.Kit);
            Debug.Log($"WARDROBE {body.name} key {actor.Key} {actor.Kit.Load}/{actor.Kit.Carried}: {count} combinations, meshes {meshes[0].GetEntityId()}/{meshes[1].GetEntityId()}, uniform {uniform.GetEntityId()}");
        }
    }

    public sealed partial class PlayerCheck
    {
        // A hand prop is bound beneath its wearer's skin. It is not a
        // third level of the uniform, even when both share a material.
        internal static bool HandProp(SkinnedMeshRenderer part) =>
            part.transform.parent && part.transform.parent.GetComponent<SkinnedMeshRenderer>();

        sealed class JointTravel
        {
            readonly Transform[] tips;
            readonly Transform chest;
            float elbow,knee,waist,back,neck,twist;
            public JointTravel(Transform[] joints)
            {
                tips=joints;
                chest=tips[0].parent.parent;
            }

            public void Sample()
            {
                for (int i=1;i<5;i++)
                {
                    var end=tips[i];
                    var joint=end.parent;
                    float angle=Vector3.Angle(joint.position-joint.parent.position,end.position-joint.position);
                    if (i<3) elbow=Mathf.Max(elbow,angle);
                    else knee=Mathf.Max(knee,angle);
                }
                var lumbar=chest.parent.localRotation;
                waist=Mathf.Max(waist,FieldView.Lumbar.UsageSquared(lumbar));
                back=Mathf.Max(back,FieldView.Trunk.UsageSquared(lumbar*chest.localRotation));
                neck=Mathf.Max(neck,FieldView.Cervical.UsageSquared(tips[0].parent.localRotation*tips[0].localRotation));
                twist=Mathf.Max(twist,2*Mathf.Rad2Deg*Mathf.Atan2(Mathf.Abs(lumbar.y),Mathf.Abs(lumbar.w)));
            }

            public void Report(string name)
            {
                string summary=$"{name} waist/back/neck {Mathf.Sqrt(waist):F3}/{Mathf.Sqrt(back):F3}/{Mathf.Sqrt(neck):F3}, "+
                    $"lumbar twist {twist:F1}, elbow {elbow:F1}, knee {knee:F1}";
                Debug.Log("ARC "+summary);
                Require(waist<=1.002f && back<=1.002f && neck<=1.002f &&
                    elbow<=FieldView.ElbowFlexion+.05f && knee<=FieldView.KneeFlexion+.05f ?
                    null : "Joint range exceeded in "+summary);
            }
        }

        static IEnumerator UnitCheck(FieldGame field,Camera lens,RenderTexture target,Person[] actors,
            Transform[] bodies,bool rival,System.Action<int> display)
        {
            string variant=rival ? "Rival" : "";
            string prefix="Units"+variant;
            var label=prefix+string.Join("",actors.Select(p=>p.Team.Role.ToString()));
            var starts=actors.Select(p=>(p.Position,p.Facing,p.PreviousFacing,p.Injuries,p.ImpactDirection,p.Fatigue,p.Turn)).ToArray();
            using var film=DetailFilm.Open(lens,target,label);
            var joints=bodies.Select(body=>{
                var bones=body.GetComponentsInChildren<Transform>();
                var animation=body.GetComponentInChildren<Animation>();
                foreach (var clip in new[]{"Stand","Walk","Help","Build","Dig","Work","Limp","Prone"})
                    Require(animation && animation.GetClip(clip) && animation.GetClip(clip).length>0
                        ? null : $"{body.name}: missing or empty {clip}");
                return new[]{"Head","HandL","HandR","FootL","FootR"}.Select(n=>bones.Single(t=>t.name==n)).ToArray();
            }).ToArray();
            var previous=joints.Select(row=>row.Select(t=>t.position).ToArray()).ToArray();
            var arcs=joints.Select(row=>new JointTravel(row)).ToArray();
            var strides=new float[actors.Length];
            var lowering=new int[actors.Length];
            void Treat(Person helper,Person patient)
            {
                // Contact starts the Help pose. Assignment alone is still the approach.
                helper.Team.LastOrder=helper.LastOrder=1;
                helper.Assist(field.Game.Map,patient,tick:field.Game.Ticks+1);
                helper.Step(field.Game.Map,field.Game.Ticks+1);
                Require(helper.Helping && patient.Helper==helper ? null : "Medic did not reach the patient");
            }
            float peak=0;
            for (int frame=0;frame<330;frame++)
            {
                if (frame%3==0)
                foreach (var p in actors)
                {
                    if (frame==180)
                    {
                        p.Wound(false);
                        p.InjuryTick=field.Game.Ticks+1;
                        p.ImpactDirection=-p.Facing;
                    }
                    if (frame==240) p.Stance=Stance.Prone;
                    bool work=frame>=120 && frame<180;
                    float speed=frame>=60 && frame<120 ? 1.5f : frame>=180 && frame<240 ? .8f : 0;
                    MoveSample(p,speed,work ? (p.Team.Role==Role.Medic ? Duty.Assisting : Duty.Working) :
                        speed>0 ? Duty.Moving : Duty.Waiting);
                    if (frame==120 && p.Team.Role==Role.Medic)
                        Treat(p,new Person("Patient",p.Team,p.Position,field.Game.People.Count,0){Health=Condition.Injured});
                }
                display(frame);
                yield return null;
                film?.Frame((bodies[0].position+bodies[bodies.Length-1].position)*.5f+Vector3.up*.8f,2.52f);
                string shot=frame switch { 59=>"Idle", 113=>"Walk", 179=>"Task", 236=>"Limp", 329=>"Prone", _=>null };
                for (int i=0;i<actors.Length;i++)
                {
                    var row=joints[i];
                    arcs[i].Sample();
                    var p=actors[i];
                    for (int j=0;j<row.Length;j++)
                    {
                        var point=row[j].position;
                        var screen=lens.WorldToViewportPoint(point);
                        Require(screen.z>0 && screen.x>0 && screen.x<1 && screen.y>0 && screen.y<1
                            ? null : $"{p.Team.Role}: {row[j].name} outside frame {frame}");
                        peak=Mathf.Max(peak,Vector3.Distance(previous[i][j],point));
                        previous[i][j]=point;
                    }
                    float height=row[0].position.y-field.Game.Map.Natural(row[0].position.Ground());
                    if (frame>=80 && frame<120)
                        strides[i]=Mathf.Max(strides[i],Mathf.Abs(Vector2.Dot((row[3].position-row[4].position).Ground(),p.Facing)));
                    if (frame>=240 && height>.65f && height<1.2f) ++lowering[i];
                    if (shot==null) continue;
                    Require(Drawn(bodies[i],lens) ? null : $"{p.Team.Role}: invisible in {shot}");
                    var anim=bodies[i].GetComponentInChildren<Animation>();
                    bool Active(string clip) => anim[clip].enabled && anim[clip].weight>.5f;
                    bool valid=shot switch
                    {
                        "Idle"=>height>1,
                        "Walk"=>Active("Walk") && strides[i]>.15f,
                        "Task"=>p.Duty==Duty.Assisting ? Active("Help") : Active("Work") || Active("Dig") || Active("Build"),
                        "Limp"=>Active("Limp") && p.Health==Condition.Injured,
                        _=>Active("Prone") && height>-.1f && height<.65f && lowering[i]>=3
                    };
                    Require(valid ? null : $"{p.Team.Role}: invalid {shot}, head {height:F2}, stride {strides[i]:F2}, lowering {lowering[i]}");
                }
                if (shot is "Idle" or "Walk")
                {
                    // Check the submitted pools and landed drops, including their rims.
                    var scars=GameObject.Find("Scars").GetComponent<MeshFilter>().sharedMesh;
                    Require(!scars.vertices.Any(v=>(v.Ground()-field.Rig.Focus).sqrMagnitude<Skirmish.OpenFieldRadius*Skirmish.OpenFieldRadius)
                        ? null : $"{label}{shot}: earlier ground marks at {field.Rig.Focus}");
                }
                if (shot!=null) Photo(lens,target,label+shot,bodies);
                if (frame==188) Photo(lens,target,label+"Injury",bodies);
            }
            Debug.Log($"{label}: peak joint step {peak:F3} m");
            for (int i=0;i<actors.Length;i++) arcs[i].Report(actors[i].Team.Role.ToString());
            Require(peak<.38f ? null : $"{label}: abrupt pose change {peak:F3} m");
            int helper=System.Array.FindIndex(actors,p=>p.Team.Role==Role.Medic);
            if (helper>=0)
            {
                int casualty=System.Array.FindIndex(actors,p=>p.Team.Role!=Role.Medic && !Profile.Retired(p.Team.Role));
                Require(casualty>=0 ? null : "No active patient in the medic's replay group");
                var medic=actors[helper];
                var patient=actors[casualty];
                var helperBody=bodies[helper];
                var patientBody=bodies[casualty];
                var axis=field.Rig.Right;
                foreach (var p in actors)
                    if (p!=medic && p!=patient) p.Previous=p.Position=field.Rig.Focus-axis*20;
                patient.Previous=patient.Position=field.Rig.Focus-axis*1.15f;
                medic.Previous=medic.Position=patient.Position+axis*2.35f;
                patient.Wound(true);
                patient.InjuryTick=field.Game.Ticks+1;
                medic.Health=Condition.Fit;
                medic.Injuries=0;
                medic.InjuryTick=-1;
                medic.ImpactDirection=Vector2.zero;
                medic.Stance=Stance.Stand;
                medic.PreviousFacing=medic.Facing=-axis;
                using var assistance=DetailFilm.Open(lens,target,prefix+"Assistance");
                for (int frame=0;frame<120;frame++)
                {
                    if (frame%3==0) MoveSample(medic,frame>=36 && frame<84 ? 1.55f : 0,Duty.Assisting);
                    if (frame==84) Treat(medic,patient);
                    display(frame);
                    yield return null;
                    assistance?.Frame((patientBody.position+helperBody.position)*.5f+Vector3.up*.66f,1.66f);
                }
                var help=helperBody.GetComponentInChildren<Animation>()["Help"];
                Require(help.enabled && help.weight>.5f && patient.Health==Condition.Unable && patient.Helper==medic &&
                    Vector2.Distance(patient.Position,medic.Position)<1.3f && Drawn(patientBody,lens) && Drawn(helperBody,lens)
                    ? null : "Missing close assistance pose");
                Photo(lens,target,prefix+"Assistance",patientBody,helperBody);

                // The replay supplies a destination and a halt. The real aid
                // step owns the lift, the trailing position and the release.
                Require(medic.Accept(field.Game.Map,medic.Position,medic.LastOrder+1) && !patient.InCare
                    ? null : "Treatment did not release before evacuation");
                medic.Assist(field.Game.Map,patient,medic.Position+axis*5,field.Game.Ticks+1);
                var hips=patientBody.GetComponentsInChildren<Transform>().Single(t=>t.name=="Hips");
                var anchor=helperBody.GetComponentsInChildren<Transform>().Single(t=>t.name=="Passenger");
                var group=field.Game.Groups[patient.Team.Id];
                int raised=0,lowered=0;
                for (int frame=0;frame<114;frame++)
                {
                    if (frame%3==0)
                    {
                        medic.Previous=medic.Position;
                        medic.PreviousFacing=medic.Facing;
                        patient.Previous=patient.Position;
                        patient.PreviousFacing=patient.Facing;
                        if (frame==72)
                            Require(medic.Accept(field.Game.Map,medic.Position,medic.LastOrder+1) &&
                                !medic.InCare && !patient.InCare && patient.Duty==Duty.Recovering
                                ? null : "Halt did not release the carry pair");
                        if (frame<72)
                        {
                            medic.Step(field.Game.Map,field.Game.Ticks+1);
                            patient.Step(field.Game.Map,field.Game.Ticks+1);
                            Require(field.Game.FriendlyMotion(group,patient.Slot,1).Shouldered &&
                                patient.Helper==medic ? null : $"Lost the carried patient at frame {frame}");
                        }
                    }
                    display(frame);
                    yield return null;
                    assistance?.Frame((patientBody.position+helperBody.position)*.5f+Vector3.up,1.83f);
                    float height=hips.position.y-field.Game.Map.Elevation(hips.position.Ground());
                    if (height>.53f && height<1.05f)
                    {
                        if (frame<72) ++raised;
                        else ++lowered;
                    }
                    if (frame==65)
                    {
                        Require(patient.Position!=patient.Previous && height>1 && (hips.position-anchor.position).sqrMagnitude<.10f &&
                            anchor.localScale.sqrMagnitude<.001f && Drawn(patientBody,lens) && Drawn(helperBody,lens)
                            ? null : "Carry lost the actual patient, missed support or showed a duplicate");
                        Photo(lens,target,prefix+"Carry",patientBody,helperBody);
                        var paused=new StillPose(joints[casualty].Concat(joints[helper]).Append(hips).ToArray());
                        for (int i=0;i<5;i++)
                        {
                            display(-1);
                            yield return null;
                            paused.Sample();
                        }
                        paused.Check("carry paused",.002f,.18f);
                    }
                }
                Require(!patient.InCare && !medic.InCare && raised>=3 && lowered>=3 && Drawn(patientBody,lens) &&
                    hips.position.y-field.Game.Map.Elevation(hips.position.Ground())<.5f
                    ? null : $"Interruption lost the landing or support transition: lift {raised}, set-down {lowered}");
            }

            // The role packs have very different depths. Check all of them,
            // including oblique impacts from a knee, with the live close skin.
            for (int i=0;i<actors.Length;i++)
            {
                var p=actors[i];
                (p.Position,p.Facing,p.PreviousFacing,p.Injuries,p.ImpactDirection,p.Fatigue,p.Turn)=starts[i];
                p.Health=Condition.Fit;
                p.InjuryTick=-1;
                p.Stance=i==1 ? Stance.Crouch : Stance.Stand;
                MoveSample(p,0,Duty.Waiting);
            }
            for (int frame=0;frame<150;frame++)
            {
                if (frame==60)
                    foreach (var p in actors)
                    {
                        p.Health=Condition.Dead;
                        p.InjuryTick=field.Game.Ticks+1;
                        p.ImpactDirection=(-p.Facing+Vector2.Perpendicular(p.Facing)*.6f).normalized;
                    }
                display(frame);
                yield return null;
            }
            for (int i=0;i<actors.Length;i++)
                CheckContact(field.Game.Map,lens,target,bodies[i],variant+actors[i].Team.Role);
        }

        // A straight approach to Alder and the climb above the lake road.
        // Compare identical squads after delivery, not after the click: the
        // two courses have very different radio delays. Keep every obstacle.
        // Start below the crest so both six-second samples traverse the
        // rising face of the hill on the expanded Alder survey.
        static readonly Vector2 Ascent=new Vector2(190.5f,379.5f);

        static void TerrainPace(Vale layout)
        {
            foreach (bool road in new[]{true,false})
            {
                string course=road ? "road" : "climb";
                Vector2 start=road ? new Vector2(6.5f,94.5f) : Ascent;
                float Travel(bool run)
                {
                    var game=new Skirmish(layout);
                    var team=game.StageCheck(1,Role.Line,start);
                    var group=game.Groups[team.Id];
                    game.Tick();
                    Require(game.Move(group,start+34*Vector2.right,run) ? null : $"{course}: refused order");
                    for (int i=0;i<100 && team.LastOrder!=group.Issued;i++) game.Tick();
                    Require(team.LastOrder==group.Issued ? null : $"{course}: order never arrived");
                    var from=team.People.Select(p=>p.Position).ToArray();
                    float onRoad=0,path=0;
                    bool running=false;
                    for (int tick=0;tick<120;tick++)
                    {
                        game.Tick();
                        foreach (var p in team.People)
                        {
                            float step=Vector2.Distance(p.Position,p.Previous);
                            path+=step;
                            if (game.Map.OnRoad(p.Position)) onRoad+=step;
                            running|=p.Running;
                        }
                    }
                    // A detour cannot inflate progress. Check the ground each
                    // squad actually crossed, not just the requested endpoints.
                    float distance=0,rise=0;
                    foreach (var p in team.People)
                    {
                        distance+=p.Position.x-from[p.Slot].x;
                        rise+=game.Map.Elevation(p.Position)-game.Map.Elevation(from[p.Slot]);
                    }
                    distance/=from.Length;
                    rise/=from.Length;
                    float coverage=onRoad/Mathf.Max(.01f,path);
                    string result=$"{course} {group.Task}: mean advance {distance:F2} m in 6 s, rise {rise:F2} m, road {coverage:P0}";
                    Debug.Log("TERRAIN "+result);
                    Require(running==run && distance>10 && (road ? coverage>.6f : coverage<.2f && rise>2)
                        ? null : "Invalid terrain trial: "+result);
                    return distance;
                }
                float walk=Travel(false), fast=Travel(true);
                Require(fast>1.25f*walk ? null : $"{course}: run {fast:F2} m vs walk {walk:F2} m");
            }
        }

        // A joint can be a long way above the surface supporting it, especially
        // at a pack or a turned boot. Measure the actual close skin in the player.
        static void CheckContact(Battlefield map,Camera lens,RenderTexture target,Transform body,string label)
        {
            var skin=body.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Single(r=>r.enabled && !HandProp(r) && (lens.cullingMask & (1<<r.gameObject.layer))!=0);
            Require(skin.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.Off && skin.receiveShadows
                ? null : $"{label}: missing skinned shadow caster or receiver");
            var shade=GameObject.Find("Contact shade").GetComponent<MeshFilter>().sharedMesh;
            Require(shade.vertices.Any(p=>(p.Ground()-body.position.Ground()).sqrMagnitude<.36f)
                ? null : $"{label}: missing ground occlusion");
            var bones=body.GetComponentsInChildren<Transform>();
            var names=new[]{"Hips","Chest","Head","FootL","FootR","HandL","HandR","ShinL","ShinR","ForearmL","ForearmR"};
            var joints=names.Select(name=>bones.Single(t=>t.name==name).position.Ground()).ToArray();
            var gaps=names.Select(_=>float.PositiveInfinity).ToArray();
            var world=skin.transform.localToWorldMatrix;
            float depth=float.PositiveInfinity;
            var mesh=new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                foreach (var vertex in mesh.vertices)
                {
                    var p=world.MultiplyPoint3x4(vertex);
                    float gap=p.y-map.Elevation(p.Ground());
                    depth=Mathf.Min(depth,gap);
                    for (int i=0;i<joints.Length;i++)
                        if ((p.Ground()-joints[i]).sqrMagnitude<.19f*.19f) gaps[i]=Mathf.Min(gaps[i],gap);
                }
            }
            finally { Destroy(mesh); }
            string measured=$"{label}: deepest {depth:F3} m, "+string.Join(", ",names.Select((n,i)=>$"{n} {gaps[i]:F3}"));
            Debug.Log("CONTACT "+measured);
            // One low accessory must not make an unsupported body pass.
            // Require separated patches at the torso, lower and upper limbs.
            bool supported=Mathf.Min(gaps[0],gaps[1])<.045f && Mathf.Max(gaps[3],gaps[4])<.04f &&
                Mathf.Min(gaps[5],gaps[6])<.04f;
            Require(supported && depth>-.05f ? null : "Bad skin contact: "+measured);

            // Low side view: gaps that disappear in a plan view are obvious here.
            var view=lens.transform;
            var home=view.position;
            var angle=view.rotation;
            float span=lens.orthographicSize;
            try
            {
                view.rotation=Quaternion.LookRotation(Vector3.Cross(joints[0].World(0)-joints[2].World(0),
                    Vector3.up).normalized-Vector3.up*.46f);
                view.position=body.position+Vector3.up*.31f-view.forward*8;
                lens.orthographicSize=.86f;
                Save(lens,target,"Contact"+label);
            }
            finally
            {
                view.SetPositionAndRotation(home,angle);
                lens.orthographicSize=span;
            }
        }

        static IEnumerator WinterContacts(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
        {
            var game=field.Game;
            var snow=field.View.Snow;
            void CaptureSnow(string label)
            {
                // Headless captures render manually before the next late
                // pose pass. Resubmit its single-frame meshes for this draw.
                field.View.DrawLosses();
                Save(lens,target,label);
            }
            var axis=field.Rig.Right;
            var up=field.Rig.North;
            var center=game.OpenField(axis,p=>game.Map.Bed(p)>1 && !game.Map.OnRoad(p));
            field.Rig.Inspect(center,true);
            for (int i=0;i<90;i++) yield return null;
            field.enabled=false;
            hud.canvas.enabled=false;
            field.Rig.Center(center);
            var patrol=game.StageCheck(1,Role.Line,center,"Patrol");
            var driver=game.StageCheck(1,Role.Tank,center-axis*6+up*3,"Track").Leader;
            var walker=patrol.People[0];
            var patient=patrol.People[1];
            var casualty=patrol.People[2];
            for (int i=0;i<patrol.People.Length;i++)
            {
                var p=patrol.People[i];
                p.Previous=p.Position=center+(i==0 ? -axis*6-up*.85f : i==1 ? axis*3-up*2 :
                    i==2 ? -axis-up*2.7f : up*15+axis*i);
                p.Duty=Duty.Waiting;
                p.PreviousFacing=p.Facing=axis;
            }
            driver.Previous=driver.Position=center-axis*6+up*3;
            driver.PreviousFacing=driver.Facing=axis;
            const int samples=2;
            float dt=Skirmish.Step/samples, phase=field.Phase;
            float closeSpan=field.Rig.Span;
            for (int frame=0;frame<260;frame++)
            {
                // Walk beyond the animation cutoff, then move the camera away
                // while both actors cross the middle of the return shot.
                if (frame==10 || frame==82) field.Rig.Frame(center,105);
                if (frame==36) field.Rig.Frame(center+axis*48,closeSpan);
                if (frame==98) field.Rig.Frame(center,closeSpan);
                if (frame%samples==0)
                {
                    game.AdvancePoseClock();
                    walker.Previous=walker.Position;
                    driver.Previous=driver.Position;
                    if (frame<186)
                    {
                        walker.Position+=axis*.102f;
                        walker.Duty=Duty.Moving;
                    }
                    else walker.Duty=Duty.Waiting;
                    if (frame<170) driver.Position+=axis*.201f;
                    if (frame==136)
                    {
                        casualty.ResolveInjury(game.Map,true,0,game.Ticks,axis,blast:true);
                        patient.ResolveInjury(game.Map,true,.9f,game.Ticks,-up,blast:true);
                    }
                }
                phase+=dt;
                field.View.Display(lens,dt,phase,(frame%samples+1f)/samples,field.Picture,field.OpenRoofs);
                yield return null;
                if (frame==104) CaptureSnow("SnowTreads");
                if (frame==145) CaptureSnow("SnowImpact");
            }
            CaptureSnow("SnowAftermath");
            float Peak(Vector2 at,float distance,bool blood)
            {
                float best=0;
                for (float x=-distance;x<=distance;x+=.046f)
                for (float z=-distance;z<=distance;z+=.046f)
                {
                    var here=snow.Sample(at+new Vector2(x,z));
                    best=Mathf.Max(best,blood ? here.z : here.x);
                }
                return best;
            }
            var tread=center+up*3;
            Require(Peak(tread-up*1.49f,.3f,false)>.15f && Peak(tread+up*1.49f,.3f,false)>.15f &&
                snow.Sample(tread).x==0 ? null : "Tracked vehicle did not leave two separate compressed belts");
            foreach (float x in new[]{-4.7f,-3,-1.6f})
                Require(Peak(center+axis*x-up*.85f,.57f,false)>.11f ? null :
                    $"Missing footprints after overview and off-screen movement at {x}");
            for (int i=-4;i<=1;i++)
                foreach (float offset in new[]{-1.49f,1.49f})
                    Require(Peak(tread+axis*i+up*offset,.22f,false)>.15f ? null :
                        $"Interrupted snow track after camera return at {i}, {offset}");
            Require(patient.Health==Condition.Unable && patient.LimbLoss==LostLimb.None &&
                Peak(patient.Position,1,true)>.45f && Peak(patient.Position,1,false)>.18f
                ? null : "Recoverable injury did not settle into stained snow");
            Require(field.View.DetachedContact(casualty.Key,out var piece) && Peak(piece.Ground(),.25f,true)>.5f
                ? null : "Detached part did not settle or mark its contact");
            var joint=casualty.LimbLoss switch {
                LostLimb.LeftArm=>"ForearmL", LostLimb.RightArm=>"ForearmR",
                LostLimb.LeftLeg=>"ShinL", _=>"ShinR"
            };
            var body=GameObject.Find(game.Groups[patrol.Id].Call+" 3");
            var cut=body.GetComponentsInChildren<Transform>().Single(t=>t.name==joint);
            Require(cut.localScale.sqrMagnitude<.00001f ? null : "Original segment still visible");
            for (int i=0;i<6;i++)
            {
                field.View.Display(lens,0,phase,1,field.Picture,field.OpenRoofs);
                yield return null;
            }
            Require(field.View.DetachedContact(casualty.Key,out var still) && (piece-still).sqrMagnitude<.00001f
                ? null : "Paused casualty drifted");
            field.Rig.Center(game.Map.Layout.home);
            field.View.Display(lens,0,phase,1,field.Picture,field.OpenRoofs);
            yield return null;
            field.Rig.Center(center);
            for (int i=0;i<3;i++)
            {
                field.View.Display(lens,0,phase,1,field.Picture,field.OpenRoofs);
                yield return null;
            }
            Require(Peak(piece.Ground(),.25f,true)>.5f && field.View.DetachedContact(casualty.Key,out var back) &&
                (piece-back).sqrMagnitude<.001f ? null : "Lost settled pose or stain after a camera cut");
            CaptureSnow("SnowReturn");

            // Exercise the rendered impacts, including a smaller cut and two
            // overlapping cuts across a tread. Leave the casualty checks intact.
            void Impact(Vector2 at,Weapon type)
            {
                var hit=at.World(game.Map.Elevation(at));
                game.AudioCheckShot(hit-axis.World(0)*10+Vector3.up,hit,type);
            }
            Impact(center,Weapon.Cannon);
            Impact(center-axis*2.6f,Weapon.Autocannon);
            Impact(center+axis*2.6f+up*1.4f,Weapon.Cannon);
            Impact(center+axis*3.5f+up*.9f,Weapon.Cannon);
            for (int i=0;i<3;i++) game.AdvancePoseClock();
            phase+=3*Skirmish.Step;
            field.View.Display(lens,0,phase,1,field.Picture,field.OpenRoofs);
            yield return null;
            CaptureSnow("SnowBurst");
            for (int i=0;i<120;i++) game.AdvancePoseClock();
            phase+=120*Skirmish.Step;
            foreach (var (span,label) in new[]{(closeSpan,"SnowScars"),(24f,"SnowScarsWide"),
                (105f,null),(closeSpan,"SnowScarsReturn")})
            {
                field.Rig.Frame(center,span);
                field.View.Display(lens,0,phase,1,field.Picture,field.OpenRoofs);
                yield return null;
                if (label!=null) CaptureSnow(label);
            }
            // A flat circular stamp compresses every point this far out equally.
            float low=1,high=0;
            for (int i=0;i<32;i++)
            {
                float a=i*Mathf.PI/16;
                float pressure=snow.Sample(center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*.78f).x;
                low=Mathf.Min(low,pressure);
                high=Mathf.Max(high,pressure);
            }
            Require(snow.Sample(center).x>.6f && high-low>.2f && Peak(patient.Position,1,true)>.45f
                ? null : "Missing or uniform blast relief, or lost stain after zoom");
            Debug.Log("Winter contacts passed: tracks, boots, fall, stain, blast relief, separated part, pause and return");
        }

        static IEnumerator Casualties(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,bool hillside=false)
        {
            var game=field.Game;
            var axis=hillside ? Vector2.right : field.Rig.Right.normalized;
            var center=hillside ? Ascent+axis*12 : game.OpenField(axis);
            if (field.enabled)
            {
                field.Rig.Inspect(center,true);
                for (int i=0;i<90;i++) yield return null;
                field.enabled=false;
                hud.canvas.enabled=false;
            }
            Require(field.Rig.Span<8 ? null : "Casualty camera did not reach inspection zoom");

            var team=game.StageCheck(1,Role.Line,center,hillside ? "Hill" : null);
            for (int i=0;i<team.People.Length;i++)
            {
                var p=team.People[i];
                p.Previous=p.Position=center+axis*(i<3 ? (i-1)*9 : 16+i);
                p.Facing=axis;
                p.Duty=Duty.Waiting;
            }

            const int samples=3;
            const float dt=Skirmish.Step/samples;
            float phase=field.Phase;
            void Display(int frame)
            {
                if (frame%samples==0) game.AdvancePoseClock();
                phase+=dt;
                field.View.Display(lens,dt,phase,(frame%samples+1f)/samples,field.Picture,field.OpenRoofs);
            }

            // Keep each subject in place, including after death. Measure in world
            // space so a root jump or a floating body can't hide behind a low pose.
            for (int slot=0;slot<3;slot++)
            {
                var actor=team.People[slot];
                field.Rig.Center(actor.Position);
                for (int i=0;i<60;i++) { Display(i); yield return null; }
                var body=GameObject.Find($"{game.Groups[team.Id].Call} {slot+1}").transform;
                var bones=body.GetComponentsInChildren<Transform>();
                var joints=new[]{"Head","HandL","HandR","FootL","FootR"}
                    .Select(name=>bones.Single(t=>t.name==name)).ToArray();
                var previous=joints.Select(t=>t.position).ToArray();
                var hips=bones.Single(t=>t.name=="Hips");
                float Height(Vector3 point) => point.y-game.Map.Natural(point.Ground());
                float upright=Height(previous[0]);
                Require(upright>1 ? null : $"Casualty {slot}: missing standing pose");

                IEnumerator Stage(string name,Condition health,bool hit=false,bool head=false)
                {
                    using var film=DetailFilm.Open(lens,target,"Casualty"+name);
                    bool wasLow=Height(previous[0])<.65f;
                    bool low=health is Condition.Unable or Condition.Dead || actor.Stance==Stance.Prone;
                    actor.Health=health;
                    actor.InjuryTick=hit || health==Condition.Dead ? game.Ticks+1 : -1;
                    actor.HeadImpact=head;
                    actor.ImpactDirection=!hit ? Vector2.zero : head ? -axis : axis;
                    float peak=0,highest=0,clearance=float.PositiveInfinity;
                    int closest=0,lowest=0;
                    float startHeight=Height(hips.position),first=0,early=0;
                    int intermediate=0;
                    StillPose settled=null;
                    for (int frame=0;frame<150;frame++)
                    {
                        Display(frame);
                        yield return null;
                        film?.Frame(actor.Position.World(game.Map.Natural(actor.Position)+.73f),1.45f);
                        for (int j=0;j<joints.Length;j++)
                        {
                            var point=joints[j].position;
                            var screen=lens.WorldToViewportPoint(point);
                            Require(body.gameObject.activeInHierarchy && screen.z>0 && screen.x>0 && screen.x<1 && screen.y>0 && screen.y<1
                                ? null : $"{name} {frame}: {joints[j].name} out of view");
                            if (hillside && Height(point)<clearance)
                            {
                                clearance=Height(point);
                                closest=j;
                                lowest=frame;
                            }
                            peak=Mathf.Max(peak,Vector3.Distance(previous[j],point));
                            previous[j]=point;
                        }
                        if (frame==120) settled=new StillPose(bones);
                        settled?.Sample();
                        if (frame==17 && hit && low)
                        {
                            var paused=new StillPose(bones);
                            var home=lens.transform.position;
                            for (int n=0;n<12;n++)
                            {
                                if (n==5) lens.transform.position+=lens.transform.right*56;
                                if (n==6) lens.transform.position=home;
                                field.View.Display(lens,0,phase,1,field.Picture,field.OpenRoofs);
                                yield return null;
                                if (n==5)
                                {
                                    Require(!Drawn(body,lens) ? null : "Offscreen casualty remained visible");
                                    continue;
                                }
                                paused.Sample();
                            }
                            paused.Check(name+" paused",.002f,.5f);
                        }
                        float height=Height(previous[0]);
                        if (frame==0) first=startHeight-Height(hips.position);
                        if (frame==5) early=startHeight-Height(hips.position);
                        highest=Mathf.Max(highest,height);
                        if (height>.65f && height<upright-.22f) ++intermediate;
                        if (frame==5 || frame==24 || frame==149)
                            Save(lens,target,"Casualty"+name+(frame==149 ? "" : frame.ToString()));
                    }
                    float end=Height(previous[0]);
                    if (health is Condition.Unable or Condition.Dead)
                        CheckContact(game.Map,lens,target,body,name);
                    if (hit && low && !wasLow)
                    {
                        Debug.Log($"DROP {name}: hip drop first frame {first:F3} m, after 100 ms {early:F3} m");
                        Require(first>.002f && early>(head ? .11f : .06f) ? null : $"{name}: delayed loss of support");
                    }
                    Debug.Log($"CASUALTY {name}: head {end:F3}, highest {highest:F3}, intermediate {intermediate}, peak step {peak:F3}, settled drift {settled.Drift:F4}");
                    if (hillside)
                    {
                        Debug.Log($"TERRAIN {name}: minimum joint clearance {clearance:F3} m");
                        Require(clearance>=0 ? null : $"{name} frame {lowest}: {joints[closest].name} buried at {clearance:F3} m");
                    }
                    Require(peak<.38f ? null : $"{name}: abrupt joint step {peak:F3} m");
                    Require(!low || previous.All(p=>Height(p)>-.18f && Height(p)<.65f)
                        ? null : $"{name}: joints not near ground");
                    Require(!wasLow || !low || highest<.75f ? null : $"{name}: rose during ground transition");
                    Require(wasLow==low || intermediate>=3 ? null : $"{name}: skipped transition");
                    if (health==Condition.Dead) settled.Check(name+" asleep",.01f,1);
                    if (health==Condition.Unable)
                        Require(settled.Drift>.0005f && settled.Drift<.08f ? null : $"{name}: missing or excessive movement at rest");
                    Require(low || Mathf.Abs(end-upright)<.35f ? null : $"{name}: failed to return upright");
                }

                if (slot==0)
                {
                    yield return Stage("Injured",Condition.Injured,hit:true);
                    yield return Stage("Downed",Condition.Unable,hit:true);
                    // Bleeding out gets a new timestamp but no impact direction.
                    yield return Stage("Expired",Condition.Dead);
                }
                else if (slot==1)
                {
                    yield return Stage("BeforeAid",Condition.Unable,hit:true);
                    yield return Stage("Recovery",Condition.Injured);
                    yield return Stage("HeadImpact",Condition.Dead,hit:true,head:true);
                }
                else
                {
                    actor.Stance=Stance.Prone;
                    yield return Stage("Prone",Condition.Fit);
                    yield return Stage("ProneHit",Condition.Unable,hit:true);
                }
            }
            if (hillside) yield break;
            // Use the other half of the section to check the loose parts on
            // grass, well away from the original contact points.
            var row=center+field.Rig.North*4;
            field.Rig.Center(row);
            for (int i=3;i<team.People.Length;i++)
            {
                var p=team.People[i];
                p.Previous=p.Position=row+axis*(i-4.5f)*2.7f;
            }
            for (int i=0;i<150;i++)
            {
                if (i==18)
                    for (int j=3;j<team.People.Length;j++)
                        team.People[j].ResolveInjury(game.Map,true,0,game.Ticks+1,field.Rig.North,blast:true);
                Display(i);
                yield return null;
            }
            field.View.DrawLosses();
            Save(lens,target,"FieldAftermath");
            for (int i=3;i<team.People.Length;i++)
            {
                var p=team.People[i];
                Require(field.View.DetachedContact(p.Key,out var loose) &&
                    Mathf.Abs(HeightAt(loose))<.15f ? null : $"Missing settled {p.LimbLoss} for {p.Key}");
            }
            float HeightAt(Vector3 p) => p.y-game.Map.Elevation(p.Ground());
        }

        // scenario poses -- -capture-detail -infantry-watch all (or one chapter).
        // Play each distance independently so a camera cut never resets a blend.
        sealed class InfantryWatch
        {
            readonly FieldGame field;
            readonly FieldHud hud;
            readonly Canvas canvas;
            readonly Camera lens;
            readonly RenderTexture target;
            readonly List<Vector2> plots=new();
            Skirmish game => field.Game;
            Battlefield map => game.Map;
            Vector2 axis => field.Rig.Right;
            Vector2 north => field.Rig.North;
            float phase;
            bool wide,checkedZoom;
            DetailFilm film;
            StreamWriter index;

            internal InfantryWatch(FieldGame field,FieldHud hud,Camera lens,RenderTexture target)
            {
                this.field=field;
                this.hud=hud;
                canvas=hud.canvas;
                this.lens=lens;
                this.target=target;
            }

            internal IEnumerator Run(string selection)
            {
                string[] chapters={"open","cover","rooms","works","care","roles","surrender"};
                Require(Flag("-capture-detail") && (selection=="all" || chapters.Contains(selection)) ? null :
                    "Use -capture-detail -infantry-watch all or "+string.Join(", ",chapters));
                field.enabled=false;
                canvas.enabled=false;
                field.Act(Action.District,(int)District.Alder);
                foreach (string chapter in chapters)
                {
                    if (selection!="all" && selection!=chapter) continue;
                    foreach (var faction in new[]{Faction.Union,Faction.Frontier,Faction.FreeTowns})
                    foreach (bool overview in new[]{false,true})
                    {
                        field.Restart(new MatchRules(BattleMode.Conquest,versus:chapter!="surrender",alderFaction:faction));
                        yield return null;
                        plots.Clear();
                        phase=0;
                        wide=overview;
                        checkedZoom=false;
                        string name=$"Watch_{chapter}_{faction}_{(wide ? "Overview" : "Close")}";
                        using var movie=DetailFilm.Open(lens,target,name);
                        using var log=new StreamWriter(Path.Combine(Application.dataPath,"../../Footage",name+".tsv"));
                        film=movie;
                        index=log;
                        yield return chapter switch
                        {
                            "open"=>Open(), "cover"=>Cover(), "rooms"=>Rooms(), "works"=>WorksWatch(),
                            "care"=>Care(), "roles"=>Roles(), _=>Surrender()
                        };
                        index.WriteLine("Complete");
                        Debug.Log("INFANTRY "+name+" complete");
                    }
                }
            }

            Vector2 Plot()
            {
                var at=game.OpenField(axis,q=>plots.All(p=>(q-p).sqrMagnitude>26*26),district:true);
                plots.Add(at);
                return at;
            }

            Person Actor(Vector2 at,Role role=Role.Line,int side=1)
            {
                var s=game.StageCheck(side,role,at);
                s.HoldFire=true;
                foreach (var p in s.People)
                {
                    p.Previous=p.Position=map.Size.Clamp(at+(p.Slot==0 ? Vector2.zero : north*9+axis*(p.Slot-3)*1.5f));
                    p.Facing=p.PreviousFacing=axis*side;
                }
                return s.People[0];
            }

            void PoseTick()
            {
                game.AdvancePoseClock();
                map.Routes.NewTick(game.Ticks);
            }

            // The film queues its readback after feet and rescue fitting, while
            // this frame's overview instances and transient effects still exist.
            IEnumerator Take(string name,Person p,System.Action<int> act,(int tick,string label)[] frames,
                bool live=false,float span=6,Vector2? focus=null,System.Func<int,bool> reached=null,bool firstSample=false)
            {
                const int samples=3;
                const float dt=Skirmish.Step/samples;
                // A close tracer can finish its flight by the last sample of the launch tick.
                int capture=firstSample ? 1 : samples;
                int next=0;
                Vector3? head=null;
                float jump=0;
                int jumpAt=0;
                for (int tick=0;tick<=frames[^1].tick && next<frames.Length;tick++)
                {
                    if (live) game.Tick();
                    else PoseTick();
                    act?.Invoke(tick);
                    if (live)
                    {
                        field.Picture.Clear();
                        foreach (var pair in game.OwnDesk.Contacts) field.Picture.Add(pair.Key,pair.Value);
                    }
                    for (int i=1;i<=samples;i++)
                    {
                        float fraction=(float)i/samples;
                        var pose=game.FriendlyMotion(game.Groups[p.Team.Id],p.Slot,fraction);
                        var at=pose.Position+Vector2.ClampMagnitude((focus ?? pose.Position)-pose.Position,span*.52f);
                        field.Rig.Frame(at,wide ? 94 : span);
                        float height=pose.Indoors ? map.Natural(p.Building.Center)+pose.Lift+pose.Storey : map.Elevation(at);
                        var camera=lens.transform;
                        camera.position+=Vector3.ProjectOnPlane(at.World(height+.85f)-camera.position,camera.forward);
                        phase+=dt;
                        field.View.Display(lens,dt,phase,fraction,field.Picture,field.OpenRoofs);
                        if (i==capture && (reached?.Invoke(next) ?? tick==frames[next].tick))
                        {
                            var shown=field.View.WatchPose(p);
                            if (!checkedZoom)
                            {
                                Require((wide ? shown=="Overview" : field.View.WatchHead(p).HasValue)
                                    ? null : "Missed infantry zoom");
                                checkedZoom=true;
                            }
                            string state=$"{shown} / {pose.Stance} / {pose.Health}";
                            if (pose.Diving) state+=" / dive";
                            if (pose.Ducked) state+=" / duck";
                            if (pose.Exposed) state+=" / exposed";
                            if (pose.Aiming && !pose.Firing) state+=" / aim";
                            if (pose.Throwing) state+=" / throw";
                            if (pose.Firing) state+=p.Suppressing(game.Ticks) ? " / suppress" : " / fire";
                            if (p.Pinned) state+=" / pinned";
                            if (pose.Shouldered) state+=" / carried";
                            if (pose.BeingDragged) state+=" / dragged";
                            if (pose.LimbLoss!=LostLimb.None) state+=" / "+pose.LimbLoss;
                            if (canvas.enabled)
                            {
                                hud.SetVerticesDirty();
                                // Batch URP can skip the canvas in a film. Keep the
                                // confirmation with the explicit still overlay too.
                                if (game.Headquarters.WhiteFlags.Count>0)
                                    Save(lens,target,$"Footage/WatchFlag_{game.Rules.AlderFaction}_{(wide ? "Overview" : "Close")}",jpg:true);
                                state+=$" / {game.Rules.FactionFor(-1)} " +
                                    (game.Headquarters.WhiteFlags.Count>0 ? "flag" : "no flag");
                            }
                            index.WriteLine($"{name}\t{tick}\t{frames[next++].label}\t{state}\t{p.MemberRole}\t{pose.Pose}\t"+
                                $"{pose.Position:F2}\t{pose.Storey:F2}\t{pose.Post}\t{p.Ammo}\t{Mathf.Max(0,p.NextRound-game.Ticks)}");
                            film.Record(everyFrame:true);
                        }
                        yield return null;
                        var now=field.View.WatchHead(p);
                        if (head.HasValue && now.HasValue)
                        {
                            float step=Vector3.Distance(head.Value,now.Value);
                            if (step>jump) { jump=step; jumpAt=tick; }
                        }
                        head=now;
                    }
                }
                if (jump>0) Debug.Log($"INFANTRY {name} largest head step {jump:F3} m at +{jumpAt} ticks");
                Require(next==frames.Length && pendingFilm==null ? null : "Missed keyframe in "+name);
            }

            IEnumerator Incoming(string name,Person p,Vector2 aim,Vector2 from,bool shell=false,bool expectDive=false,
                bool spotted=true)
            {
                // Keep the thrower's squad out of the scene. A second contact would
                // alert or turn the subject before the round arrives.
                var thrower=shell ? null : Actor(from,Role.Line,-1);
                if (thrower!=null) thrower.Team.Safe=true;
                int launch=12, burst=launch+(shell ? 36 : Grenade.Fuse);
                int land=shell ? burst-12 : launch+Grenade.Flight;
                Vector2 start=p.Position;
                bool dived=false;
                yield return Take(name,p,tick=>
                {
                    if (tick==launch)
                    {
                        if (shell) game.WatchShell(aim,burst-launch);
                        else
                        {
                            var round=game.WatchGrenade(thrower,p,aim,spotted);
                            Debug.Log($"INFANTRY {name} aim {aim:F2}, landed {round.Landing:F2}, subject {p.Position:F2}");
                        }
                    }
                    if (tick==land)
                        Debug.Log($"INFANTRY {name} facing {p.Facing:F2}, goal {p.DiveGoal:F2}, flinch {p.FlinchTick==game.Ticks}");
                    if (tick<burst && p.DiveUntil>game.Ticks) dived=true;
                },new[]{(10,"Before"),(land-3,"Incoming"),(land,shell ? "Warning" : "Landing"),(land+3,"Reaction"),
                    (burst-1,"Before blast"),(burst+1,"Blast"),(burst+8,"Fall"),(burst+29,"Settle"),
                    (burst+31,"Ground"),(burst+52,"After")},
                    live:true,span:7,focus:start);
                if (expectDive) Require(dived && p.DiveUntil<=game.Ticks && (start-p.Position).sqrMagnitude>1
                    ? null : name+" did not complete an evasive dive");
            }

            IEnumerator Open()
            {
                var walker=Actor(Plot());
                yield return Take("Stride and stop",walker,t=>
                {
                    float speed=t<10 || t>=76 ? 0 : t<30 ? 1.4f : t<50 ? 2.7f : 4.7f;
                    MoveSample(walker,speed,speed>0 ? Duty.Moving : Duty.Waiting);
                },new[]{(9,"Stand"),(25,"Walk"),(46,"Run"),(72,"Sprint"),(78,"Brake"),(97,"Stop")});
                yield return Take("Posture",walker,t=>
                {
                    walker.Stance=t<16 ? Stance.Crouch : t<65 ? Stance.Prone : Stance.Stand;
                    bool crawl=t>=38 && t<60;
                    MoveSample(walker,crawl ? .72f : 0,crawl ? Duty.Moving : Duty.Waiting);
                },new[]{(13,"Crouch"),(22,"Lower"),(37,"Prone"),(54,"Crawl"),(71,"Push off"),(92,"Stand")});
                var tired=Actor(Plot());
                yield return Take("Exhaustion",tired,t=>
                {
                    if (t==10) tired.Fatigue=.94f;
                    if (t==40) tired.Fatigue=.49f;
                    Step(tired);
                },new[]{(8,"Ready"),(12,"Winded"),(36,"Rest"),(44,"Recovered")});

                foreach (var (name,stance,offset) in new[]{
                    ("Standing front",Stance.Stand,1.3f),("Standing rear",Stance.Stand,-1.3f),
                    ("Crouched",Stance.Crouch,1.3f),("Prone",Stance.Prone,1.3f),
                    ("Inside warning radius",Stance.Stand,BlastCharge.Grenade.FragmentRadius-.15f),
                    ("Outside warning radius",Stance.Stand,BlastCharge.Grenade.FragmentRadius+.15f)})
                {
                    var at=Plot();
                    var p=Actor(at);
                    p.Team.OrderedStance=stance;
                    yield return Incoming(name,p,at+axis*offset,at+axis*Mathf.Sign(offset)*11,
                        expectDive:name=="Standing front");
                }
                var unseen=Actor(Plot());
                yield return Incoming("Unseen thrower",unseen,unseen.Position+axis*1.3f,unseen.Position+axis*11,
                    spotted:false);
                var moving=Actor(Plot()-axis*4);
                Require(moving.Accept(map,moving.Position+axis*12,1) ? null : "Cannot start moving grenade take");
                yield return Incoming("On the march",moving,moving.Position+axis*4,moving.Position+axis*14);
                var neighbour=Actor(Plot());
                Actor(neighbour.Position-axis*2.8f,Role.Guard);
                yield return Incoming("Another squad behind",neighbour,neighbour.Position+axis,neighbour.Position+axis*11);

                // Isolate the surviving branch even when every close burst in
                // this seed wounds or kills its subject.
                var survivor=Actor(Plot());
                yield return Take("Knockdown and rise",survivor,t=>
                {
                    if (t==12) survivor.KnockDown(map,-axis,.6f,game.Ticks);
                    Step(survivor);
                },new[]{(10,"Standing"),(12,"Impulse"),(16,"Fall"),(24,"Down"),(30,"Rise"),(54,"Recovery")});
                Require(survivor.Stance==Stance.Stand && survivor.DiveUntil<=game.Ticks
                    ? null : "Survivor never recovered from knockdown");
            }

            void Cut(Vector2 at,float end=6)
            {
                for (int i=-6;i<end;i++) map.Excavate(at+Vector2.right*i,at+Vector2.right*Mathf.Min(i+1,end));
            }

            IEnumerator Cover()
            {
                foreach (bool screened in new[]{true,false})
                {
                    var at=Plot();
                    var wall=at+axis;
                    map.Fence(Works.Sandbags,wall-north*4,wall+north*4);
                    var p=Actor(at);
                    var dir=screened ? axis : -axis;
                    yield return Incoming(screened ? "Beyond bags" : "Against bags",p,at+dir*2,at+dir*11);
                }
                var bags=Plot();
                map.Fence(Works.Sandbags,bags+axis-north*3,bags+axis+north*3);
                var leaving=Actor(bags);
                yield return Take("Leaving sandbags",leaving,t=>
                {
                    if (t==15) Require(leaving.Accept(map,bags-axis*5,1) ? null : "Cannot leave sandbags");
                },new[]{(12,"Cover"),(17,"Turn"),(25,"Break cover"),(41,"Withdraw"),(85,"Stop")},live:true);
                var rail=map.Layout.props.First(b=>b.model=="SplitRail" && map.Size.Inside(b.Point,20) &&
                    map.Routes.Free(b.Point,Travel.Foot));
                var normal=(Quaternion.Euler(0,rail.yaw,0)*Vector3.forward).Ground();
                yield return Incoming("Back to rail",Actor(rail.Point+normal),rail.Point+normal*2.5f,rail.Point+normal*12);
                foreach (bool wreck in new[]{false,true})
                {
                    var at=Plot();
                    var hull=Actor(at,Role.Warden);
                    hull.Facing=hull.PreviousFacing=north;
                    if (wreck) hull.Wound(true,game.Ticks,damage:Profile.Durability(hull.Team.Role));
                    var p=Actor(at-axis*2.35f);
                    Actor(at+axis*2.35f,Role.Guard);
                    yield return Incoming(wreck ? "Wreck screen" : "Hull screen",p,at+axis*3,default,shell:true);
                }
                var brush=map.Layout.props.First(b=>b.model=="Brush" && map.Size.Inside(b.Point,14) &&
                    map.Routes.OpenSegment(b.Point-axis*3,b.Point+axis*4,Travel.Foot)).Point;
                var scout=Actor(brush-axis);
                yield return Take("Leaving brush",scout,t=>
                {
                    if (t==8) scout.Suppress(brush+axis*6,.3f,game.Ticks);
                    if (t==22) scout.Accept(map,brush+axis*4,1);
                },new[]{(6,"In brush"),(11,"Flinch"),(21,"Low"),(32,"Leave"),(53,"Cross"),(87,"Clear")},live:true);
                foreach (string name in new[]{"In cut","Beyond parapet","Closed end","Shell in cut"})
                {
                    var at=Plot();
                    Cut(at,name=="Closed end" ? 1.7f : 6);
                    var dir=name=="Beyond parapet" ? Vector2.up : Vector2.left;
                    yield return Incoming(name,Actor(at),at+dir*(name=="Beyond parapet" ? 2.65f : 1.1f),
                        at+dir*11,shell:name=="Shell in cut");
                }
                var center=Plot();
                Cut(center);
                var sentry=Actor(center);
                var enemy=Actor(center+Vector2.up*11,Role.Line,-1);
                yield return Take("Parapet",sentry,t=>
                {
                    sentry.InTrench=true;
                    sentry.Stance=t>=38 && t<63 ? Stance.Prone : Stance.Crouch;
                    sentry.Acquire(t>=10 && t<37 ? enemy : null,game.Ticks);
                    if (t==24) Fire(sentry);
                    if (t==38) sentry.Suppress(enemy.Position,3,game.Ticks);
                    if (t==63) sentry.Strain=0;
                    if (t==68) sentry.Facing=sentry.PreviousFacing=Vector2.right;
                    MoveSample(sentry,t>=68 ? 1.2f : 0,t>=68 ? Duty.Moving : Duty.Waiting);
                },new[]{(8,"Floor"),(22,"Peek"),(26,"Fire"),(42,"Pinned"),(60,"Down"),(88,"Traverse")});
            }

            void Fire(Person p)
            {
                p.ShotFacing=p.Target==null ? p.Facing : p.LookFacing;
                p.FireUntil=game.Ticks+Person.FireGestureTicks;
            }

            void Step(Person p)
            {
                p.Previous=p.Position;
                p.PreviousFacing=p.Facing;
                p.Step(map,game.Ticks);
                p.Cover(game.Ticks);
            }

            Person Enter(Structure room,int post,bool walk=false)
            {
                var p=Actor(room.Door);
                // Reserve the requested elevation before taking the real door and stairs.
                Require(room.Available(post) && room.Holders[post]==null ? null : "Unavailable watch post");
                room.Holders[post]=p;
                Require(p.Hold(map,room,1) && p.Post==post ? null : "Could not enter "+room.Name);
                field.OpenRoofs.Add(room.Id);
                field.View.WatchFloor(room,room.Level(post));
                if (!walk)
                {
                    for (int i=0;i<500 && !p.AtPost;i++) { PoseTick(); Step(p); }
                    Require(p.AtPost ? null : "Missed post in "+room.Name);
                    p.Previous=p.Position;
                }
                return p;
            }

            IEnumerator WatchPort(Person p,string name,float span=5,bool shoot=false)
            {
                const int fire=23,returnFire=69;
                var room=p.Building;
                p.Previous=p.Position;
                p.Stance=Stance.Crouch;
                var other=Actor(p.Aperture+room.Facing(p.Post)*12,Role.Line,-1);
                other.Team.Safe=true;
                yield return Take(name,p,t=>
                {
                    p.Acquire(t>=12 && t<35 || t>=58 ? other : null,game.Ticks);
                    if (t==35) p.Suppress(other.Position,3,game.Ticks);
                    if (t==58) p.Strain=0;
                    if (!shoot && (t==fire || t==58)) Fire(p);
                    p.Cover(game.Ticks);
                    if (t==0) p.Facing=p.PreviousFacing=room.Facing(p.Post);
                    if (shoot && (t==fire || t==returnFire))
                    {
                        Require(p.ReadyToFire(game.Ticks) && p.SpendRound() ? null : "Gun not ready in "+name);
                        game.ReplayShot(p,other);
                        var shot=game.Shots[^1];
                        Require(shot.Tick==game.Ticks && shot.Side==p.Team.Side && shot.Shooter==p.Team.Id &&
                            shot.Slot==p.Slot && field.View.ShowsLaunch(shot) ? null : "Missing muzzle cue in "+name);
                    }
                },new[]{(10,"Watch"),(20,"Sight"),(shoot ? fire : 25,"Fire"),(38,"Incoming"),(55,"Duck"),(returnFire,"Return")},
                    span:span,firstSample:shoot);
                p.Acquire(null,game.Ticks);
            }

            IEnumerator Rooms()
            {
                var houses=map.Structures.Where(b=>b.CanAdapt && !b.Collapsed && b.Service==null &&
                    map.Size.Inside(b.Center,25)).ToList();
                Structure House(System.Func<Structure,bool> fits)
                {
                    var room=houses.First(fits);
                    houses.Remove(room);
                    return room;
                }
                int Post(Structure b,int level) => Enumerable.Range(0,b.Capacity)
                    .First(i=>b.Level(i)==level && b.Available(i));

                var farm=House(b=>b.Model=="Farm");
                var ground=Enter(farm,Post(farm,0));
                for (int i=0;i<=Structure.Fortified;i++)
                {
                    farm.Fortification=i;
                    yield return WatchPort(ground,new[]{"Bare window","Sandbagged window","Boarded window"}[i]);
                }
                var barn=House(b=>b.Model=="Barn");
                barn.Fortification=Structure.Fortified;
                int high=Enumerable.Range(0,barn.Capacity).Where(barn.Available).OrderByDescending(barn.PortHeight).First();
                yield return WatchPort(Enter(barn,high),"High sill");

                var wall=House(b=>b.Model=="Farm");
                var outward=wall.Facing(0);
                var outside=Actor(wall.Port(0)+outward*1.25f);
                yield return Incoming("Back to wall",outside,outside.Position+outward*1.2f,outside.Position+outward*11);

                var upper=House(b=>b.Model=="Farm");
                var climber=Enter(upper,Post(upper,1),walk:true);
                yield return Take("Entry and stairs",climber,t=>Step(climber),
                    new[]{(0,"Entry"),(0,"Door"),(0,"Hall"),(0,"Stairs"),(0,"Landing"),(500,"Window")},
                    reached:i=>i switch
                    {
                        0=>true, 1=>climber.CrossingDoor, 2=>climber.Inside && !climber.CrossingDoor,
                        3=>climber.Lift>1, 4=>climber.Lift>2.5f, _=>climber.AtPost
                    });
                yield return WatchPort(climber,"Upstairs");
                var post=climber.Position;
                yield return Take("Indoor fatal hit",climber,t=>
                {
                    if (t==15) climber.ResolveInjury(map,true,0,game.Ticks,axis,head:true);
                },new[]{(13,"Window"),(15,"Eject"),(17,"Impact"),(23,"Fall"),(32,"Ground"),(57,"Rest")},
                    span:11,focus:post);
                Require(!climber.Inside && climber.Health==Condition.Dead ? null : "Fatal hit left occupant inside");

                var terrace=House(b=>b.RoofAccess);
                var roof=Enter(terrace,Post(terrace,2));
                yield return WatchPort(roof,"Terrace");
                yield return Incoming("Rooftop shell",roof,roof.Position,default,shell:true);

                var door=House(b=>b.Model=="Farm");
                var defender=Enter(door,Post(door,0));
                var visitor=Actor(door.Door,Role.Line,-1);
                visitor.Team.Garrison=door;
                visitor.Team.Accepted=new OrderDetails { Kind=Intent.Garrison,Building=door.Id };
                visitor.Team.LastOrder=visitor.Team.LastReceived=1;
                Require(visitor.Hold(map,door,1) ? null : "Door challenge refused");
                yield return Take("Door challenge",defender,t=>
                {
                    Step(visitor);
                    Step(defender);
                    door.ResolveEntry(map,game.Ticks);
                },new[]{(0,"Challenge"),(0,"Leave post"),(0,"Approach"),(400,"Meeting")},span:8,
                    reached:i=>i switch { 0=>true,1=>defender.Meeting,2=>defender.Meeting &&
                        (defender.Position-door.Doorway).sqrMagnitude<1, _=>defender.AtDoorway });
                yield return Incoming("Doorway grenade",defender,door.Doorway,
                    door.Doorway+(door.Doorway-door.Center).normalized*12);
                visitor.LeaveRoom(map);
                door.ResolveEntry(map,game.Ticks);

                var changing=House(b=>b.Model=="Farm");
                var watch=Enter(changing,Post(changing,0));
                int original=watch.Post;
                var flank=Enumerable.Range(0,changing.Capacity)
                    .Select(i=>changing.Port(i)+changing.Facing(i)*13)
                    .First(at=>changing.Response(watch,map,(at,null,default,-1))>=0);
                var contact=Actor(flank,Role.Line,-1);
                contact.Team.Safe=true;
                yield return Take("Change window",watch,t=>
                {
                    if (t==6) Fire(watch);
                    if (t>=23) watch.Hear(new Sighting(contact,game.Ticks,"Flank"));
                    Step(watch);
                    if (watch.Relief>=0) field.View.WatchFloor(changing,changing.Level(watch.Relief));
                },new[]{(0,"Fire"),(0,"Report"),(0,"Leave"),(0,"Junction"),(500,"New angle")},span:8,
                    reached:i=>i switch { 0=>watch.FireUntil>game.Ticks,1=>watch.Relief>=0,
                        2=>!watch.AtPost,3=>watch.Post!=original,_=>watch.Post!=original && watch.AtPost });

                foreach (bool through in new[]{false,true})
                {
                    var b=House(h=>h.Model=="Farm");
                    var p=Enter(b,Post(b,0));
                    var dir=b.Facing(p.Post);
                    yield return Incoming(through ? "Window high arc" : "Window low arc",p,
                        p.Aperture-dir*(through ? 2.1f : .9f),p.Aperture+dir*16);
                }
                var damaged=House(b=>b.Model=="Farm");
                damaged.Integrity=.12f;
                var occupant=Enter(damaged,Enumerable.Range(0,damaged.Holders.Length).First(damaged.Available));
                yield return Incoming("Roof collapse",occupant,damaged.Center,default,shell:true);
                Require(damaged.Collapsed && !occupant.Inside ? null : "Occupied building did not collapse");
            }

            IEnumerator WorksWatch()
            {
                foreach (var type in new[]{Works.Bunker,Works.MGNest,Works.Outpost})
                {
                    var at=Plot();
                    game.Complete(new Assignment { Type=type,Start=at,End=at });
                    var room=map.Structures[^1];
                    var crew=Actor(room.Door).Team.People;
                    int count=Mathf.Min(crew.Length,room.Capacity);
                    for (int i=0;i<count;i++)
                    {
                        var p=crew[i];
                        p.Position=p.Previous=room.Door;
                        Require(p.Hold(map,room,1) ? null : "Cannot enter "+room.Name);
                    }
                    void March()
                    {
                        for (int i=0;i<count;i++) if (crew[i].Building==room) Step(crew[i]);
                        room.Census();
                    }
                    for (int t=0;t<400 && crew.Take(count).Any(p=>!p.AtPost);t++)
                    {
                        PoseTick();
                        March();
                    }
                    Require(crew.Take(count).All(p=>p.AtPost) ? null : "Missing crew at "+room.Name);
                    field.OpenRoofs.Add(room.Id);
                    var gun=room.Holders[type==Works.Bunker ? 1 : 0];
                    yield return WatchPort(gun,room.Model,9,shoot:true);
                    if (type==Works.Bunker)
                    {
                        var reserve=room.Holders[3];
                        yield return Take("Bunker relief",reserve,t=>
                        {
                            if (t==10) gun.ResolveInjury(map,true,1,game.Ticks,axis);
                            if (t==28) gun.LeaveRoom(map);
                            March();
                        },new[]{(8,"Three plus two"),(15,"Down"),(27,"Occupied"),(30,"Vacant"),
                            (43,"Relief"),(108,"New gunner")},span:10,focus:at);
                        Require(reserve.AtPost && reserve.Post==1 && room.Holders[4]!=null
                            ? null : "Bunker reserve failed to fill the vacancy");
                        var front=room.Facing(reserve.Post);
                        yield return Incoming("Recessed slit",reserve,reserve.Aperture-front*2.8f,reserve.Aperture+front*16);
                    }
                    var hub=map.TrenchHubs[^1];
                    var port=hub.Port(1);
                    var dir=hub.Normal(1);
                    for (int i=0;i<5;i++) map.Excavate(port+dir*i,port+dir*(i+1));
                    var runner=Actor(port+dir*4);
                    yield return Take(room.Model+" steps",runner,t=>
                    {
                        if (t==6 || t==95)
                            Require(runner.Accept(map,t==6 ? hub.Sill(1)+dir*.4f : port+dir*4,t)
                                ? null : "Hub route refused");
                        Step(runner);
                    },new[]{(4,"Cut"),(31,"Approach"),(51,"Steps"),(92,"Sill"),(116,"Exit"),(169,"Return")});
                }
            }

            IEnumerator Care()
            {
                foreach (string fate in new[]{"Fatal head hit","Blast limb loss","Bleed out","Hit while prone"})
                {
                    var p=Actor(Plot());
                    if (fate=="Hit while prone") p.Stance=Stance.Prone;
                    yield return Take(fate,p,t=>
                    {
                        if (t==14) p.ResolveInjury(map,true,fate is "Bleed out" or "Hit while prone" ? 1 : 0,
                            game.Ticks,-axis,head:fate=="Fatal head hit",blast:fate=="Blast limb loss");
                        if (t==43 && fate=="Bleed out") p.Bleeding=p.AidDeadline-1;
                        if (t>=14) Step(p);
                    },new[]{(12,"Before"),(15,"Hit"),(20,"Fall"),(33,"Contact"),(45,"Settle"),(75,"After")});
                    Require(fate switch
                    {
                        "Fatal head hit"=>p.Health==Condition.Dead && p.HeadImpact,
                        "Blast limb loss"=>p.LimbLoss!=LostLimb.None,
                        "Bleed out"=>p.Health==Condition.Dead,
                        _=>p.Health==Condition.Unable
                    } ? null : "Wrong casualty outcome in "+fate);
                }

                var injured=Actor(Plot());
                yield return Take("Wounded march",injured,t=>
                {
                    if (t==7) injured.ResolveInjury(map,false,1,game.Ticks,-axis);
                    if (t==30) injured.Team.OrderedStance=Stance.Stand;
                    if (t==53) injured.Team.OrderedStance=Stance.Prone;
                    if (t==76) { injured.ReceiveAid(1); injured.Team.OrderedStance=null; }
                    Step(injured);
                    if (t>=10 && t<76) MoveSample(injured,t<53 ? .85f : .55f,Duty.Moving);
                },new[]{(6,"Fit"),(9,"Injured"),(28,"Default"),(50,"Ordered upright"),(73,"Crawl"),(95,"Treated")});

                foreach (var role in new[]{Role.Line,Role.Medic})
                {
                    var p=Actor(Plot());
                    bool medicOnPost=role==Role.Medic;
                    var helper=Actor(p.Position+axis*(medicOnPost ? 1 : 3),role);
                    helper.Facing=helper.PreviousFacing=-axis;
                    yield return Take(role==Role.Line ? "Buddy aid" : "Medic aid",p,t=>
                    {
                        if (t==8) p.ResolveInjury(map,medicOnPost,1,game.Ticks,axis);
                        if (t==26)
                        {
                            // A helper ordered to hold treats in place.
                            if (medicOnPost) helper.Team.LastOrder=helper.LastOrder=1;
                            helper.Assist(map,p,tick:game.Ticks);
                        }
                        // Hold the first approach sample so premature treatment
                        // can be distinguished from actual hand contact.
                        if (medicOnPost || t<26 || t>=35) Step(helper);
                        Step(p);
                    },new[]{(6,"Before"),(15,"Casualty"),(32,"Assigned"),(39,"Approach"),(62,"Treat"),
                        (111,"Recovery"),(224,"Released")});
                    Require(p.Health==Condition.Fit && p.Helper==null ? null : "Aid stalled for "+role);
                }
                foreach (bool trench in new[]{false,true})
                {
                    var at=Plot();
                    if (trench) Cut(at);
                    var dir=trench ? Vector2.right : axis;
                    var p=Actor(at);
                    var first=Actor(at-dir*.8f,Role.Medic);
                    var relief=trench ? Actor(at+Vector2.up*.95f) : null;
                    var helper=first;
                    void Lift()
                    {
                        helper.Assist(map,p,at+dir*5,game.Ticks);
                        Step(helper);
                        Require(helper.Passenger==p && !helper.Dragging ? null : "Missing shoulder pickup");
                    }
                    void Halt() => Require(helper.Accept(map,helper.Position,helper.LastOrder+1) &&
                        p.Helper==null ? null : "Missing set-down");
                    yield return Take(trench ? "Trench handoff" : "Shoulder carry",p,t=>
                    {
                        if (t==6) p.ResolveInjury(map,true,1,game.Ticks,dir);
                        // The helper moves the passenger. Preserve that tick's
                        // starting position for all three interpolated samples.
                        Step(p);
                        if (t==23) Lift();
                        else if (trench && t==42) { Halt(); helper=relief; Lift(); }
                        else if (t==61) Halt();
                        else if (t>23 && t<61 && (!trench || t>42)) Step(helper);
                    },new[]{(21,"Down"),(28,"Lift"),(40,"Support"),(43,"Transfer"),(56,"Carry"),(65,"Lower"),(87,"Rest")});
                }
                var house=map.Structures.First(b=>b.Model=="Farm" && b.CanAdapt && !b.Collapsed);
                int upper=Enumerable.Range(0,house.Capacity).First(i=>house.Level(i)==1 && house.Available(i));
                var stair=Enter(house,upper,walk:true);
                var medic=Actor(house.Door,Role.Medic);
                for (int i=0;i<400 && stair.Lift<1;i++) { PoseTick(); Step(stair); }
                Require(stair.Lift>=1 && !stair.AtPost ? null : "Missing stair casualty");
                yield return Take("Stair rescue boundary",stair,t=>
                {
                    if (t==8) stair.ResolveInjury(map,true,1,game.Ticks,-axis);
                    if (t==23)
                    {
                        medic.Assist(map,stair,house.Door+axis*4,game.Ticks);
                        Require(stair.Helper==null ? null : "Indoor rescue rules changed");
                    }
                    if (t==37)
                    {
                        stair.LeaveRoom(map);
                        medic.Assist(map,stair,tick:game.Ticks);
                    }
                    Step(medic);
                    Step(stair);
                },new[]{(6,"On stairs"),(14,"Down"),(27,"No pickup"),(38,"Outside"),(54,"Approach"),(80,"Rescue")},span:9);
            }

            IEnumerator Roles()
            {
                var line=Actor(Plot());
                var group=game.Groups[line.Team.Id];
                yield return Take("Signal",line,t=>
                {
                    if (t==10) ++group.Issued;
                    if (t==34) group.Acknowledged=group.Issued;
                },new[]{(8,"Idle"),(12,"Order"),(20,"Signal"),(30,"Hold"),(37,"Reply"),(53,"Idle")});

                var engineer=Actor(Plot(),Role.Engineer);
                yield return Take("Engineer",engineer,t=>
                {
                    if (t%25!=0) return;
                    engineer.Duty=t>=75 ? Duty.Waiting : Duty.Working;
                    engineer.Team.Work=t>=75 ? null : new Assignment { Type=t==0 ? Works.Trench :
                        t==25 ? Works.Sandbags : Works.Bunker,Start=engineer.Position };
                },new[]{(12,"Dig"),(23,"Trench"),(39,"Sandbags"),(59,"Build"),(71,"Work"),(91,"Stop")});

                var patrol=Actor(Plot(),game.Company.Offers(Role.Scout) ? Role.Scout : Role.Line);
                var builder=Actor(patrol.Position+axis*2,Role.Engineer);
                patrol.Facing=patrol.PreviousFacing=north;
                yield return Take("Patrol and field defences",patrol,t=>
                {
                    if (t==6) builder.Team.Work=new Assignment { Type=Works.Sandbags,Start=builder.Position };
                    if (t==46) builder.Team.Work=null;
                    builder.Duty=builder.Team.Work==null ? Duty.Waiting : Duty.Working;
                    MoveSample(patrol,t<34 ? 1.5f : 0,t<34 ? Duty.Moving : Duty.Waiting);
                },new[]{(4,"Approach"),(16,"Build"),(30,"Patrol"),(42,"Stop"),(56,"Finish")});

                var thrower=Actor(Plot());
                var pair=Actor(thrower.Position+axis*10,Role.Line,-1);
                pair.Team.People[1].Previous=pair.Team.People[1].Position=pair.Position+north;
                yield return Take("Throw",thrower,t=>
                {
                    if (t==12) Require(game.WatchThrow(thrower,pair) ? null : "Grenade throw rejected");
                },new[]{(10,"Before"),(12,"Launch"),(16,"Windup"),(23,"Release"),(32,"Landing"),(43,"Blast")},
                    live:true);
                pair.Team.Safe=true;

                bool Available(Role role,(int tick,string label)[] frames)
                {
                    if (game.Company.Offers(role)) return true;
                    // Preserve the comparison slots without staging a substitute or recording pixels.
                    foreach (var frame in frames)
                        index.WriteLine($"{role}\t\t{frame.label}\tUnavailable\t{role}\t\t\t\t\t\t");
                    return false;
                }

                var weaponFrames=new[]{(9,"Ready"),(21,"Aim"),(33,"Brace"),(36,"Shot"),(46,"Burst"),
                    (55,"Recovery"),(61,"Hold fire"),(71,"Flinch"),(91,"Pinned")};
                foreach (var role in new[]{Role.Line,Role.Guard,Role.Sniper,Role.AntiArmor,Role.Drone})
                {
                    if (!Available(role,weaponFrames)) continue;
                    var p=Actor(Plot(),role);
                    bool launcher=p.Launcher;
                    var enemy=Actor(p.Position+axis*10,launcher ? Role.Warden : Role.Line,-1);
                    int ammo=p.Ammo;
                    p.Team.LastOrder=1;
                    foreach (var mate in p.Team.People)
                    {
                        mate.LastOrder=1;
                        if (mate!=p) mate.NextRound=int.MaxValue;
                    }
                    p.Team.OrderedStance=launcher ? Stance.Crouch : Stance.Stand;
                    int start=game.Ticks;
                    p.NextRound=start+36;
                    p.Grenades=0;
                    yield return Take(role.ToString(),p,t=>
                    {
                        if (t==12)
                        {
                            // A move by the assistant recalls the aircraft while
                            // the operator remains in place to draw the rifle.
                            if (role==Role.Drone)
                            {
                                var mate=p.Team.People[1];
                                Require(p.Team.Flight>0 && mate.Accept(map,p.Position+north*3,2)
                                    ? null : "Drone was not airborne before recall");
                            }
                            p.Team.DirectFire(game.Ticks);
                            p.Team.SuppressionOrdered=role==Role.Guard;
                            p.Acquire(enemy,game.Ticks);
                        }
                        if (t==58) p.Team.DirectFire(game.Ticks,hold:true);
                        if (t==69) p.Suppress(enemy.Position,1.5f,game.Ticks);
                    },weaponFrames,live:true);
                    Debug.Log($"INFANTRY {role} spent {ammo-p.Ammo}, next round {p.NextRound-start}, suppression {p.LastSuppression-start}");
                    Require(p.Ammo<ammo && (role!=Role.Guard || p.LastSuppression>=start)
                        ? null : role+" did not fire");
                    enemy.Team.Safe=true;
                }

                const int launch=37;
                var mortarFrames=new[]{(3,"Set up"),(19,"Baseplate"),(25,"Laid"),(launch,"Launch"),(launch+1,"Recoil"),
                    (44,"Settled"),(76,"Pack")};
                if (!Available(Role.Mortar,mortarFrames)) yield break;
                var s=game.StageCheck(1,Role.Mortar,Plot());
                s.HoldFire=true;
                var crew=s.Leader;
                yield return Take("Mortar",crew,t=>
                {
                    if (t==5)
                    {
                        s.LaidAt=game.Ticks+15;
                        s.HoldFire=false;
                        s.Mission=new FireMission { Target=s.Baseplate+s.Lay*120,Ordered=true };
                        s.NextMortar=game.Ticks+launch-t;
                    }
                    if (t==launch)
                        Require(game.Shells.Any(r=>r.Launch && r.Side==s.Side && r.Tick==game.Ticks)
                            ? null : "Missing mortar launch at the capture tick");
                    if (t==launch+1)
                        Require(game.Emplacements.Any(e=>e.Side==s.Side && e.Position==s.Baseplate && e.Laid &&
                            e.Fired-Person.FireGestureTicks==game.Ticks-1) ? null : "Missing tube recoil");
                    if (t==58) crew.Accept(map,crew.Position+axis*8,1);
                },mortarFrames,live:true,span:8,firstSample:true);
            }

            IEnumerator Surrender()
            {
                // Only the resident side can surrender. The player's side is the
                // witness and the white flag belongs to its delayed radio report.
                var at=Plot();
                var red=game.StageCheck(-1,Role.Line,at);
                var observer=game.StageCheck(1,Role.Line,at-axis*7);
                foreach (var p in red.People.Concat(observer.People)) p.NextRound=int.MaxValue;
                foreach (var p in red.People) { p.Wound(p.Slot>=3,game.Ticks); p.Strain=1; }
                canvas.enabled=true;
                yield return Take("Surrender",observer.Leader,t=>
                {
                    if (!red.Safe) foreach (var p in red.People) p.Strain=1;
                },new[]{(0,"Sighted"),(0,"Hesitate"),(0,"Stand down"),(0,"Flag"),(410,"Cleared")},
                    live:true,span:13,focus:at,reached:i=>i switch
                    {
                        0=>true,1=>red.BreakingSince>=0,2=>red.Surrendered,
                        3=>game.Headquarters.WhiteFlags.Count>0,_=>game.Headquarters.WhiteFlags.Count==0
                    });
                canvas.enabled=false;
            }
        }

        // Drive the normal view with controlled 20 Hz movement samples. Leave
        // Unity's animation, late foot fitting and gameplay camera rendering live.
        static IEnumerator Poses(FieldGame field,FieldHud hud,Camera lens,RenderTexture target,bool trench=false)
        {
            if (!trench && Flag("-infantry-watch"))
            {
                yield return new InfantryWatch(field,hud,lens,target).Run(Value("-infantry-watch"));
                yield break;
            }
            var game=field.Game;
            var axis=trench ? Vector2.right : field.Rig.Right;
            // Leave the foreground clear in the tight portrait. Smoke from
            // a nearby chimney can otherwise hide the whole upper body.
            var center=game.OpenField(axis);
            if (!trench) center-=axis*4;
            if (trench)
                for (int i=-5;i<5;i++) game.Map.Excavate(center+axis*i,center+axis*(i+1));
            field.Rig.Inspect(center,true);
            for (int i=0;i<90;i++) yield return null;
            field.enabled=false;
            hud.canvas.enabled=false;
            field.Rig.Center(center);
            Require(field.Rig.Span<8 ? null : "Pose camera did not reach inspection zoom");
            var team=game.StageCheck(1,Role.Line,center);
            var group=game.Groups[team.Id];
            var actor=team.People[0];
            var other=game.StageCheck(-1,Role.Scout,center-axis*10).Leader;
            other.Previous=other.Position=center-axis*10;
            for (int i=1;i<team.People.Length;i++)
                team.People[i].Previous=team.People[i].Position=center+axis*(9+i);
            actor.Previous=actor.Position=center-axis*1.5f;
            actor.Facing=axis;
            const int samples=3;
            const float dt=Skirmish.Step/samples;
            float phase=field.Phase;
            void Display(float fraction)
            {
                phase+=dt;
                field.View.Display(lens,dt,phase,fraction,field.Picture,field.OpenRoofs);
            }
            for (int i=0;i<36;i++)
            {
                if (i%samples==0) game.AdvancePoseClock();
                Display((i%samples+1f)/samples);
                yield return null;
            }

            // Sample the actual animated rig after LateUpdate, not the requested
            // stance. Subtract root translation to isolate animation discontinuities.
            var body=GameObject.Find($"{group.Call} 1").transform;
            var bones=body.GetComponentsInChildren<Transform>();
            var joints=new[]{"Head","HandL","HandR","FootL","FootR"}
                .Select(name=>bones.Single(t=>t.name==name)).ToArray();
            var spine=bones.Single(t=>t.name=="Spine");
            var travel=new JointTravel(joints);
            float ForwardLean() => Vector3.Dot(joints[0].position-spine.position,body.rotation*Vector3.back)/body.localScale.y;
            float relaxed=ForwardLean();
            var previous=joints.Select(t=>t.position-body.position).ToArray();
            float upright=previous[0].y, low=0, peak=0, stride=0, alignment=0;
            int lowering=0,rising=0,worst=0;
            string joint=null;
            var animation=body.GetComponentInChildren<Animation>();
            var gait=animation[trench ? "CrouchWalk" : "Walk"];
            var rise=animation["Rise"];
            var anchor=new Vector2[2];
            var planted=new int[2];
            // Measure from heel-down to heel-off against one world anchor.
            // A series of small errors can still slide the boot a long way.
            float Drift(AnimationState clip,int foot)
            {
                float stance=Mathf.Repeat(clip.normalizedTime+.5f*foot,1)/FieldView.StanceTime(clip.name,foot==1);
                if (!clip.enabled || clip.weight<.95f || stance<.23f || stance>.61f)
                {
                    planted[foot]=0;
                    return 0;
                }
                var at=joints[3+foot].position.Ground();
                if (++planted[foot]==1) anchor[foot]=at;
                return Vector2.Distance(at,anchor[foot]);
            }
            int steps=0,turnSteps=0,slipFrame=0;
            float slip=0,wall=float.PositiveInfinity;
            bool pushOff=false;
            using var film=DetailFilm.Open(lens,target,"Pose");
            for (int frame=0;frame<300;frame++)
            {
                // Pick up the contact on the move, then stop before the turn.
                bool moving=frame>=30 && frame<120;
                bool action=frame>=90 && frame<180;
                if (frame%samples==0)
                {
                    game.AdvancePoseClock();
                    actor.Previous=actor.Position;
                    actor.Velocity=moving ? axis*1.5f : Vector2.zero;
                    actor.Position+=actor.Velocity*Skirmish.Step;
                    actor.Duty=moving ? Duty.Moving : Duty.Waiting;
                    actor.Facing=moving || frame<90 ? axis : -axis;
                    actor.Acquire(action ? other : null,game.Ticks);
                    if (action && frame>=150 && (frame-150)%(9*samples)==0)
                    {
                        actor.ShotFacing=actor.LookFacing;
                        actor.FireUntil=game.Ticks+12;
                    }
                    actor.Seen=action ? new Sighting(other.Key,game.Ticks,"Replay",other.Position,axis,Role.Scout) : (Sighting?)null;
                    actor.Stance=frame>=180 && frame<240 ? Stance.Prone : Stance.Stand;
                }
                Display((frame%samples+1f)/samples);
                yield return null;
                film?.Frame(body.position+Vector3.up*.74f,1.49f);
                travel.Sample();
                for (int i=0;i<joints.Length;i++)
                {
                    var point=joints[i].position;
                    var screen=lens.WorldToViewportPoint(point);
                    Require(screen.z>0 && screen.x>.02f && screen.x<.98f && screen.y>.02f && screen.y<.98f
                        ? null : $"Pose {frame}: {joints[i].name} out of view at {screen}");
                    var relative=point-body.position;
                    float step=(relative-previous[i]).magnitude;
                    if (step>peak) { peak=step; worst=frame; joint=joints[i].name; }
                    previous[i]=relative;
                    if (trench)
                    {
                        // Inner wall in Trenchworks.Wall: 60 cm from the
                        // centreline at the floor, flaring to 111 cm at the lip.
                        float floor=game.Map.Elevation(new Vector2(point.x,center.y));
                        float halfWidth=Mathf.Lerp(.6f,1.11f,(point.y-floor)/1.2f);
                        wall=Mathf.Min(wall,halfWidth-Mathf.Abs(point.z-center.y));
                        Require(point.y>=floor ? null : $"Pose {frame}: {joints[i].name} below trench floor");
                    }
                }
                for (int foot=0;moving && foot<2;foot++)
                {
                    float drift=Drift(gait,foot);
                    if (planted[foot]==4) { steps++; if (action) turnSteps++; }
                    if (drift>slip) { slip=drift; slipFrame=frame; }
                }
                if (frame>=240 && rise.enabled && rise.weight>.5f) pushOff=true;
                float height=previous[0].y;
                if (frame>=60 && frame<90)
                    stride=Mathf.Max(stride,Mathf.Abs(Vector2.Dot((previous[3]-previous[4]).Ground(),axis)));
                if (frame==119)
                {
                    var pose=game.FriendlyMotion(group,0,1);
                    Require(!pose.Aiming && !pose.Firing && pose.Speed>0 ? null : "Lost the walking pose before stopping");
                }
                if (frame==149)
                {
                    var pose=game.FriendlyMotion(group,0,1);
                    float reach=Vector2.Dot(((previous[1]+previous[2])*.5f-previous[0]).Ground(),-axis);
                    Require(pose.Aiming && !pose.Firing && reach>.03f ? null : $"Hands still facing away before action ({reach:F3} m)");
                }
                if (frame==179)
                {
                    alignment=Vector2.Dot(((previous[1]+previous[2])*.5f-previous[0]).Ground(),-axis);
                    float lean=ForwardLean()-relaxed;
                    Debug.Log($"POSE Focus: head advanced {lean:F3} m relative to waist");
                    Require(lean>.075f ? null : "Held focus still has the relaxed silhouette");
                }
                if (frame==239) low=height;
                if (height>.55f && height<upright-.22f)
                {
                    if (frame>=240) ++rising;
                    else if (frame>=180) ++lowering;
                }
                string shot=frame switch
                {
                    29=>"Stand", 77=>"Move", 119=>"BeforeTurn", 120=>"TurnStart", 134=>"Turn", 149=>"Ready", 179=>"Action",
                    188=>"Lower1", 196=>"Lower2", 204=>"Lower3", 239=>"Prone",
                    248=>"Rise1", 256=>"Rise2", 264=>"Rise3", 299=>"Upright", _=>null
                };
                if (shot!=null)
                {
                    Debug.Log($"POSE {shot}: head {previous[0]}, feet {previous[3]}, {previous[4]}, root {body.position}");
                    Save(lens,target,"Pose"+shot);
                }
            }
            travel.Report("poses");
            Debug.Log($"POSES head {upright:F2}/{low:F2}/{previous[0].y:F2}, intermediate frames down/up {lowering}/{rising}, "+
                $"stride {stride:F2}, held action hand projection {alignment:F2}, largest joint step {peak:F3} m ({joint}, frame {worst})");
            Require(upright>1 && low<.65f && Mathf.Abs(previous[0].y-upright)<.22f ? null : "Pose endpoints incorrect");
            Require(stride>.15f && alignment>.03f ? null : "Missing stride or turn after stopping");
            Require(lowering>=3 && rising>=3 && peak<.38f ? null : $"Abrupt pose transition: {joint} at {worst}");
            Debug.Log($"POSES planted {steps} steps ({turnSteps} before the turn), peak slide {slip:F3} m at frame {slipFrame}, push-off {pushOff}");
            Require(steps>=3 && turnSteps>0 && pushOff ? null : "Missing push-off or foot contacts");
            Require(slip<.08f ? null : $"Planted foot slid {slip:F3} m by frame {slipFrame}");
            if (trench)
            {
                Debug.Log($"TERRAIN minimum wall clearance {wall:F3} m");
                Require(game.Map.CutWeight(body.position.Ground())>1.5f && wall>.1f ? null : "Outside trench or too close to wall");
                // Hold the helpers at their pickup points for the close shot.
                // The second takes over on the bank without a grounded frame.
                var first=team.People[1];
                var relief=team.People[2];
                first.Previous=first.Position=actor.Position-axis*.8f;
                relief.Previous=relief.Position=actor.Position+Vector2.up*.95f;
                first.PreviousFacing=first.Facing=axis;
                relief.PreviousFacing=relief.Facing=Vector2.down;
                var hips=bones.Single(t=>t.name=="Hips");
                var floor=body.position;
                var bank=new LandingSurface();
                bank.Sample(game.Map,floor,false,game.Map.CutWeight(actor.Position));
                actor.Wound(true,game.Ticks);
                void Lift(Person helper)
                {
                    helper.Assist(game.Map,actor,center+axis*4,game.Ticks);
                    helper.Step(game.Map,game.Ticks);
                    Require(helper.Passenger==actor && !helper.Dragging ? null : "Trench pickup lost its helper");
                }
                void Halt(Person helper) => Require(helper.Accept(game.Map,helper.Position,helper.LastOrder+1) &&
                    actor.Helper==null ? null : "Trench helper did not release the patient");
                float clearance=float.PositiveInfinity;
                int closest=-1,lastReach=-1;
                for (int frame=0;frame<156;frame++)
                {
                    if (frame%samples==0) game.AdvancePoseClock();
                    if (frame==36) Lift(first);
                    if (frame==78) { Halt(first); Lift(relief); }
                    if (frame==120) Halt(relief);
                    Display((frame%samples+1f)/samples);
                    yield return null;
                    film?.Frame(floor+Vector3.up,1.85f);
                    if (frame is >=77 and <120)
                    {
                        Require(field.View.ShowsRescue(actor,frame<78 ? first : relief) && hips.position.y>floor.y+1
                            ? null : $"Trench handoff lost shoulder support at frame {frame}");
                        var (gap,knee)=field.View.HandoffGaps(actor,relief);
                        if (gap<clearance) { clearance=gap; closest=frame; }
                        if (frame>=78 && knee>0) lastReach=frame;
                        if (frame>=94) Require(knee<=0 ? null : $"Trench handoff left a {knee:F3} m glove gap at frame {frame}");
                        foreach (var limb in joints)
                            Require(limb.position.y>=bank.Floor(limb.position) ? null :
                                $"Trench handoff buried {limb.name} at frame {frame}");
                    }
                    if (frame is 77 or 94 or 119 or 155)
                        Save(lens,target,frame switch { 77=>"TrenchPickup",94=>"TrenchHandoff",119=>"TrenchRelief",_=>"TrenchLanding" });
                    if (frame is 100 or 155)
                    {
                        // Look along the trench past the sandbags without advancing either pose.
                        var camera=lens.transform;
                        camera.GetPositionAndRotation(out var home,out var turn);
                        try
                        {
                            var look=Quaternion.LookRotation(Vector3.left+Vector3.down);
                            camera.SetPositionAndRotation(floor+look*Vector3.back*8,look);
                            Photo(lens,target,frame==100 ? "TrenchExchangeSide" : "TrenchLandingSide",body);
                        }
                        finally { camera.SetPositionAndRotation(home,turn); }
                    }
                }
                Require(hips.position.y<floor.y+.5f && field.View.Member(group,actor.Slot).Ground()==actor.Position
                    ? null : "Trench handoff missed the landing");
                Debug.Log($"TERRAIN receiving helmet to pack {clearance:F3} m at frame {closest}");
                Debug.Log($"TERRAIN receiver supports knee from frame {Mathf.Max(78,lastReach+1)} through 119");
                Require(closest>=0 && clearance>=0 ? null : $"Trench handoff hit the pack at frame {closest}");
                yield break;
            }

            // Leave a pivot before the boot lands. Accelerate through the
            // gaits on a bend, brake and turn again from a planted stance.
            // Measure the actual late rig, including both sides of each blend.
            var chest=bones.Single(t=>t.name=="Chest");
            var prop=bones.Single(t=>t.name=="Prop");
            var chain=joints.Concat(new[]{spine,chest,bones.Single(t=>t.name=="Neck"),prop}).ToArray();
            yield return Bend(axis,"Turn");
            actor.Previous=actor.Position=center-axis*2;
            actor.Facing=axis;
            field.Rig.Center(actor.Position);
            yield return Bend(-axis,"Return");

            IEnumerator Bend(Vector2 along,string name)
            {
                using var corner=DetailFilm.Open(lens,target,name);
                var arcs=new JointTravel(joints);
                var north=field.Rig.North;
                var sprint=animation["Sprint"];
                float plantedDrift=0;
                int sprintSteps=0;
                planted[0]=planted[1]=0;
                var last=new[]{joints[3].position,joints[4].position};
                float driftMax=0, footJump=0, headJump=0;
                int driftAt=0, jumpAt=0, contacts=0;
                var headAt=joints[0].position-body.position;
                Quaternion waist=default,ribs=default,face=default,held=default,previousHead=default;
                Vector3 start=default,leftGrip=default,rightGrip=default;
                float headLead=0,chestLead=0,armSwing=0,headStep=0,gripDrift=0;
                const int pivot=119*samples;
                float Clearance(Vector3 p) => p.y-game.Map.Natural(p.Ground())-.095f*body.localScale.y;
                for (int frame=0;frame<450;frame++)
                {
                    int tick=frame/samples;
                    if (frame%samples==0)
                    {
                        game.AdvancePoseClock();
                        float angle=tick<14 ? -180 : tick>=119 ? -37 :
                            Mathf.SmoothStep(-37,-170,(tick-43)/43f);
                        angle*=Mathf.Deg2Rad;
                        actor.PreviousFacing=actor.Facing;
                        actor.Facing=along*Mathf.Cos(angle)+north*Mathf.Sin(angle);
                        float speed=1.45f*Mathf.SmoothStep(0,1,(tick-22)/9f)+
                            3.25f*Mathf.SmoothStep(0,1,(tick-42)/18f);
                        speed*=1-Mathf.SmoothStep(0,1,(tick-80)/23f);
                        MoveSample(actor,speed,speed>0 ? Duty.Moving : Duty.Waiting);
                    }
                    Display((frame%samples+1f)/samples);
                    yield return null;
                    corner?.Frame(body.position+Vector3.up*.79f,1.82f);
                    arcs.Sample();
                    var head=joints[0].position-body.position;
                    if (frame>0) headJump=Mathf.Max(headJump,Vector3.Distance(head,headAt));
                    headAt=head;
                    for (int i=0;i<2;i++)
                    {
                        var p=joints[3+i].position;
                        float distance=Vector2.Distance(last[i].Ground(),p.Ground());
                        if (frame>0 && distance>footJump) { footJump=distance; jumpAt=frame; }
                        if (frame>0 && Clearance(p)<.014f && Clearance(last[i])<.014f)
                        {
                            contacts++;
                            if (distance>driftMax) { driftMax=distance; driftAt=frame; }
                        }
                        plantedDrift=Mathf.Max(plantedDrift,Drift(sprint,i));
                        if (planted[i]==3) sprintSteps++;
                        last[i]=p;
                    }
                    // Compare the turns of the actual bones to the last
                    // quiet frame. Bone axes differ across imported models.
                    if (frame==pivot-1)
                    {
                        waist=spine.rotation;
                        ribs=chest.rotation;
                        face=previousHead=joints[0].rotation;
                        held=prop.localRotation;
                        start=body.rotation*Vector3.back;
                        leftGrip=FieldView.GripPoint(prop,joints[1]);
                        rightGrip=FieldView.GripPoint(prop,joints[2]);
                    }
                    if (frame>=pivot)
                    {
                        if (frame<pivot+24)
                        {
                            float sign=Mathf.Sign(Vector3.SignedAngle(start,actor.Facing.World(0),Vector3.up));
                            float Travel(Transform bone,Quaternion initial) =>
                                sign*Vector3.SignedAngle(start,bone.rotation*Quaternion.Inverse(initial)*start,Vector3.up);
                            float turn=Travel(chest,ribs);
                            headLead=Mathf.Max(headLead,Travel(joints[0],face)-turn);
                            chestLead=Mathf.Max(chestLead,turn-Travel(spine,waist));
                            armSwing=Mathf.Max(armSwing,Quaternion.Angle(held,prop.localRotation));
                        }
                        headStep=Mathf.Max(headStep,Quaternion.Angle(previousHead,joints[0].rotation));
                        gripDrift=Mathf.Max(gripDrift,Vector3.Distance(leftGrip,FieldView.GripPoint(prop,joints[1])));
                        gripDrift=Mathf.Max(gripDrift,Vector3.Distance(rightGrip,FieldView.GripPoint(prop,joints[2])));
                        previousHead=joints[0].rotation;
                    }
                    if (frame is 210 or 376)
                    {
                        var paused=new StillPose(chain);
                        for (int i=0;i<5;i++)
                        {
                            field.View.Display(lens,0,phase,(frame%samples+1f)/samples,field.Picture,field.OpenRoofs);
                            yield return null;
                            paused.Sample();
                        }
                        paused.Check(name+(frame==210 ? " sprint paused" : " pivot paused"),.002f,.18f);
                    }
                }
                arcs.Report(name);
                Debug.Log($"{name} {contacts} low boot samples, max ground step {driftMax:F3} at {driftAt}, "+
                    $"swing {footJump:F3} at {jumpAt}, head {headJump:F3}, {sprintSteps} sprint plants, drift {plantedDrift:F3}");
                Debug.Log($"{name} lead head {headLead:F1}, chest {chestLead:F1}, arms {armSwing:F1}, "+
                    $"max head step {headStep:F1}, grip drift {gripDrift:F4} m");
                Require(headLead>5 && chestLead>5 && armSwing>4 ? null : $"{name} upper body turned as one");
                Require(headStep<10 && gripDrift<.012f ? null : $"{name} abrupt look or detached hand");
                Require(contacts>300 && sprintSteps>=3 ? null : $"{name} missing foot contacts");
                Require(plantedDrift<.02f ? null : $"{name} sprint drift {plantedDrift:F3} m");
                Require(driftMax<.055f ? null : $"{name} boot skimmed {driftMax:F3} m at {driftAt}");
                Require(footJump<.22f && headJump<.08f ? null : $"{name} abrupt stride or head movement");
            }
        }
    }
}
#endif
