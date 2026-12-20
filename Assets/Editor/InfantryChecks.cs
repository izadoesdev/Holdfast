using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    public static class InfantryChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Infantry: "+message);
        }

        static void Individuals()
        {
            var looks=new bool[12,6,6,2];
            int count=0;
            foreach (int start in new[]{0,1_000_000})
                for (int key=start;key<start+2048;key++)
                {
                    var p=new FieldView.Individual(key);
                    Check(p.Face==FieldView.Individual.Head(key),"portrait mismatch");
                    Check(p.Height>.93f && p.Height<1.07f,"scale outside rig range");
                    int lead=p.PushOff("Walk",0)>.5f ? 1 : 0;
                    int right=lead;
                    for (int i=1;i<6;i++)
                    {
                        var other=new FieldView.Individual(key+i);
                        Check(p.Face!=other.Face,"duplicate face in a fresh squad");
                        if (other.PushOff("Walk",0)>.5f) right++;
                    }
                    Check(right is >=2 and <=4,"fresh squad stepped off in lockstep");
                    if (looks[p.Face,p.Dress,p.Pack,lead]) continue;
                    looks[p.Face,p.Dress,p.Pack,lead]=true;
                    ++count;
                }
            Check(count==looks.Length,"not every wardrobe combination can lead with either foot");
        }

        // Measure the imported, posed end face. Include both uniform swaps
        // and both levels without requiring CPU-readable models in the player.
        static void PropSockets()
        {
            foreach (var model in Profile.Roster)
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                if (Profile.Retired(model.Family) || !model.Human) continue;
                var body=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Field/Models/"+model.Model));
                var baked=new Mesh();
                try
                {
                    var rig=body.GetComponentInChildren<Animation>();
                    var prop=Array.Find(body.GetComponentsInChildren<Transform>(),t=>t.name=="Prop");
                    var outfit=FieldView.LoadUniform(model.SkinFor(faction));
                    var skins=body.GetComponentsInChildren<SkinnedMeshRenderer>();
                    FieldView.OperatorKit equipment=null;
                    if (model.Family==Role.Drone)
                    {
                        var renderers=body.GetComponentsInChildren<Renderer>();
                        var rifle=Profile.Roster[(int)Role.Line].SkinFor(faction);
                        equipment=new FieldView.OperatorKit(ref renderers,Resources.Load<GameObject>("Field/Models/"+rifle));
                        Check(equipment.Held.sharedMesh==FieldView.LoadUniform(rifle).far,rifle+" operator weapon mismatch");
                        Check(!equipment.Armed && renderers[^1]==equipment.Held,"operator starts with controller");
                    }
                    body.transform.SetPositionAndRotation(new Vector3(-3,1,12),Quaternion.Euler(9,73,-4));
                    foreach (var skin in skins)
                    {
                        var mesh=skin.name.EndsWith("_LOD1") ? outfit.far : outfit.near;
                        skin.sharedMesh=mesh;
                        var clip=rig.GetClip(model.Family==Role.AntiArmor ? "KneelAim" : "Aim");
                        clip.SampleAnimation(rig.gameObject,.13f);
                        // Separate the end face from other carried geometry.
                        // Keep the model at unit scale for BakeMesh, which
                        // bakes inherited scale into the child renderer.
                        prop.position-=prop.forward*2;
                        if (equipment!=null)
                        {
                            equipment.Present(true);
                            Check(equipment.Armed && !Controller(),"controller stayed visible while aiming");
                        }
                        var held=equipment?.Held ?? skin;
                        held.BakeMesh(baked);
                        var local=prop.worldToLocalMatrix*held.transform.localToWorldMatrix;
                        var cap=new Bounds();
                        float front=0;
                        int count=0;
                        var pointsAtRest=baked.vertices;
                        foreach (var point in pointsAtRest)
                        {
                            var p=local.MultiplyPoint3x4(point);
                            if (Mathf.Abs(p.x)>.11f || Mathf.Abs(p.y)>.16f || p.z>front+.0001f) continue;
                            if (p.z<front-.0001f) { front=p.z; count=0; }
                            // UV seams can duplicate one corner more than another.
                            if (++count==1) cap=new Bounds(p,Vector3.zero);
                            else cap.Encapsulate(p);
                        }
                        var expected=prop.TransformPoint(cap.center);
                        var tip=FieldView.PropTip(equipment!=null ? Role.Line : model.Family,prop);
                        Check(count>=4 && Vector3.Distance(tip,expected)<.001f,
                            $"{mesh.name} shot origin {tip:F4}, posed face {expected:F4} ({count} corners, local {cap.center:F4}, target {prop.InverseTransformPoint(tip):F4})");
                        if (model.Family==Role.Guard)
                        {
                            // Changing the face must not rotate the normal map on the detached weapon.
                            int faceIndex=FieldView.Individual.Shape(mesh,"Face1");
                            var before=baked.tangents;
                            var normals=baked.normals;
                            Check(faceIndex>=0 && before.Length==pointsAtRest.Length && normals.Length==before.Length,
                                mesh.name+" missing face or tangent basis");
                            skin.SetBlendShapeWeight(faceIndex,100);
                            skin.BakeMesh(baked);
                            skin.SetBlendShapeWeight(faceIndex,0);
                            var shaped=baked.vertices;
                            var after=baked.tangents;
                            var shapedNormals=baked.normals;
                            bool changed=false,weapon=false;
                            for (int i=0;i<pointsAtRest.Length;i++)
                            {
                                var point=pointsAtRest[i];
                                if (local.MultiplyPoint3x4(point).z<-.2f)
                                {
                                    weapon=true;
                                    if (point!=shaped[i] || normals[i]!=shapedNormals[i] || before[i]!=after[i])
                                        Check(false,$"{mesh.name} face changed rifle vertex {i}, position {(point-shaped[i]).magnitude:G4}, "+
                                            $"normal {(normals[i]-shapedNormals[i]).magnitude:G4}, tangent {(before[i]-after[i]).magnitude:G4}");
                                }
                                else if (point!=shaped[i]) changed=true;
                            }
                            Check(changed && weapon,mesh.name+" missing face movement or detached weapon");
                        }
                        if (equipment!=null)
                        {
                            equipment.Present(false);
                            Check(!equipment.Armed && Controller(),"controller failed to return after aiming");
                        }

                        bool Controller()
                        {
                            skin.BakeMesh(baked);
                            var transform=prop.worldToLocalMatrix*skin.transform.localToWorldMatrix;
                            foreach (var v in baked.vertices)
                                if (transform.MultiplyPoint3x4(v).z<-.2f) return true;
                            return false;
                        }
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(baked);
                    UnityEngine.Object.DestroyImmediate(body);
                }
            }
            var parts=Resources.Load<GameObject>("Field/Models/DistantPerson").GetComponentsInChildren<MeshFilter>();
            var silhouette=Array.Find(parts,p=>!p.name.EndsWith("_Pack")).sharedMesh;
            using var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(silhouette);
            using var points=new Unity.Collections.NativeArray<Vector3>(silhouette.vertexCount,Unity.Collections.Allocator.Temp);
            data[0].GetVertices(points);
            var face=new Bounds();
            int corners=0;
            foreach (var point in points)
                if (point.z<-.6f)
                {
                    if (++corners==1) face=new Bounds(point,Vector3.zero);
                    else face.Encapsulate(point);
                }
            Check(corners>=4 && Vector3.Distance(face.center,FieldView.DistantTip)<.001f,$"overview prop tip {face.center:F4}");
        }

        static void Kit(Vale flat,Vector2 at)
        {
            int[] loads=new int[4];
            for (int key=0;key<2400;key++)
            {
                var kit=PersonalKit.Issue(Role.Line,key,key%6,6);
                ++loads[(int)kit.Load];
                Check(PersonalKit.Issue(Role.Medic,key,key%3,3).Load!=FieldLoad.NoPack &&
                    PersonalKit.Issue(Role.Mortar,key,key%3,3).Load!=FieldLoad.NoPack,
                    "missing a role bag");
            }
            Check(loads[0]>1700 && loads[1]>loads[2] && loads[2]>loads[3] && loads[3]>0,
                "kit omissions missing or too frequent");

            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Line,at);
            var group=game.Groups[team.Id];
            Person Find(Special item) => Array.Find(team.People,p=>p.Kit.Carried==item);
            foreach (Special item in Enum.GetValues(typeof(Special)))
                Check(Find(item)!=null,"missing personal item "+item);
            var carrier=Find(Special.Smoke);
            var before=group.People[carrier.Slot];
            var rounds=carrier.Grenades;
            game.Tick();
            Check(!carrier.Kit.Spent && game.Map.Smoke.Count==0,"quiet unit spent its smoke");
            carrier.Strain=.76f;
            game.Tick();
            Check(!carrier.Kit.Spent && game.Map.Smoke.Count==0,"stationary observer wasted smoke");
            var origin=carrier.Position;
            Check(carrier.Accept(game.Map,origin+Vector2.up*24,1) && carrier.Walking,"missing departure");
            game.Tick();
            var pose=game.FriendlyMotion(group,carrier.Slot,1);
            Check(game.Map.Smoke.Count==1 && game.Map.Smoke[0].Origin.Ground()==origin &&
                game.VisibleSmoke(game.Map.Smoke[0]) && pose.Kit.Spent && pose.Kit.Carried==Special.None &&
                carrier.Grenades==rounds && game.Grenades.Count==0 && carrier.Health==Condition.Fit,
                "smoke was not a separate non-damaging item");
            Check(group.People[carrier.Slot].Kit.Carried==Special.Smoke,
                "a private equipment change bypassed the radio");
            for (int i=0;i<120;i++) game.Tick();
            Check(group.People[carrier.Slot].Kit.Spent && before.Kit.Carried==Special.Smoke,
                "smoke use missing from roll call or changed an old report");
            for (int i=120;i<SmokeCloud.Lifetime;i++) game.Tick();
            carrier.Strain=.78f;
            Check(carrier.Accept(game.Map,carrier.Position+Vector2.up*24,2),"missing second departure");
            game.Tick();
            Check(game.Map.Smoke.Count==0 && carrier.Kit.Spent,"spent smoke came back");

            var outfit=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Field/Models/Line"));
            var neighbour=UnityEngine.Object.Instantiate(outfit);
            try
            {
                var others=neighbour.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (var skin in outfit.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh=skin.sharedMesh;
                    FieldView.Individual.Prepare(mesh);
                    var other=Array.Find(others,s=>s.sharedMesh==mesh);
                    Check(other,skin.name+" missing matching uniform");
                    new FieldView.Individual(1_000_003,new PersonalKit(FieldLoad.NoVest,Special.Smoke)).Wear(other,default);
                    var previous=default(FieldView.Individual);
                    foreach (var kind in new[]{FieldLoad.NoPack,FieldLoad.NoVest,FieldLoad.NoBelt,FieldLoad.Full})
                    {
                        var fresh=new FieldView.Individual(1_000_002,new PersonalKit(kind,Special.Smoke));
                        fresh.Wear(skin,previous);
                        float Weight(string name) => skin.GetBlendShapeWeight(FieldView.Individual.Shape(skin.sharedMesh,name));
                        Check(Weight("Special1")==100,"carrier missing a visible item");
                        for (int i=1;i<=3;i++)
                            Check(Weight("Load"+i)==(i==(int)kind ? 100 : 0),"old clothing survived replacement");
                        if (kind==FieldLoad.NoPack)
                            for (int i=1;i<=5;i++) Check(Weight("Pack"+i)==0,"floating pack contents");
                        var used=new FieldView.Individual(fresh.Key,new PersonalKit(kind,Special.Smoke,true));
                        used.Wear(skin,fresh);
                        Check(Weight("Special1")==0 && used.Face==fresh.Face && used.Pack==fresh.Pack,
                            "using smoke did not clear the pocket independently");
                        previous=used;
                    }
                    Check(skin.sharedMesh==mesh && other.sharedMesh==mesh &&
                        other.GetBlendShapeWeight(FieldView.Individual.Shape(mesh,"Special1"))==100 &&
                        other.GetBlendShapeWeight(FieldView.Individual.Shape(mesh,"Load3"))==100,
                        skin.name+" changing kit altered a squadmate's uniform");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(neighbour);
                UnityEngine.Object.DestroyImmediate(outfit);
            }

            var terrain=new Battlefield(flat);
            var unit=new Section(0,1,Role.Line,"Field",at,-1,terrain,0);
            var helper=Array.Find(unit.People,p=>p.Kit.Carried==Special.Dressing);
            var patient=Array.Find(unit.People,p=>p.Kit.Carried==Special.None);
            patient.Health=Condition.Injured;
            patient.Position=helper.Position+Vector2.right*.4f;
            helper.Assist(terrain,patient);
            helper.Step(terrain,1);
            float aided=patient.Aid;
            helper.Step(terrain,2);
            Check(helper.Kit.Spent && aided>.19f && patient.Aid>aided && patient.Aid-aided<.02f,
                "dressing missing or reused");
            var resting=Array.Find(unit.People,p=>p.Kit.Carried==Special.Thermos);
            resting.Fatigue=.9f;
            resting.Duty=Duty.Resting;
            resting.RestUntil=80;
            resting.Step(terrain,1);
            resting.Step(terrain,2);
            Check(resting.Kit.Spent && resting.Kit.Carried==Special.Thermos && resting.Fatigue is >.7f and <.8f,
                "thermos discarded or used more than once");
        }

        static void GroundContacts(Battlefield map,Vector2 at)
        {
            var ground=new LandingSurface();
            var p=at.World(map.Natural(at));
            Check(FieldView.Tread(map,at,true)==FoleyTone.Boards,"indoor step left an outdoor print");
            Check(ground.Sample(map,p,false,0,true) && Mathf.Abs(ground.Floor(p)-p.y)<.001f,"boot above flat field");
            Check(!ground.Sample(map,p,false,0,true),"stationary support resampled");
            Check(ground.Sample(map,p,false,0),"fall reused the smaller stride patch");
            var distant=at+Vector2.right*20;
            map.Excavate(distant-Vector2.up,distant+Vector2.up);
            Check(!ground.Sample(map,p,false,0),"distant digging disturbed a settled body");
            map.Excavate(at-Vector2.up*5,at+Vector2.up*5);
            Check(FieldView.Tread(map,at,false)==FoleyTone.Boards,"trench did not sound like the deck");
            Check(ground.Sample(map,p,false,map.CutWeight(at),true) &&
                Mathf.Abs(ground.Floor(p)-p.y-LandingSurface.Boards)<.001f,"boot missed the duckboards");
            float y=p.y;
            for (int n=-20;n<=20;n++)
            {
                var xy=at+Vector2.right*(n*.1f);
                var q=xy.World(map.Elevation(xy));
                float weight=map.CutWeight(xy);
                y=ground.WalkHeight(map,q,weight,y,.12f);
                Check(Mathf.Abs(y-ground.Floor(q))<.06f,"pelvis left the boot surface on the bank");
                Check(ground.WalkHeight(map,q,weight,y,0)==y,"paused boot contact drifted");
            }
            p.y+=2;
            Check(ground.Sample(map,p,true,0,true) && ground.Floor(p)==p.y && ground.Wall==Vector3.zero,
                "room inherited the trench floor");
            Check(FieldView.PalmLoad("Lower",.65f,.65f)==1 && FieldView.PalmLoad("Rise",.65f,.35f)==1 &&
                FieldView.PalmLoad("Rise",.26f,.74f)==0,"reversing stance lost or retained the support hand");
            Check(FieldView.PalmLoad("Dive",0,.735f)==1 && FieldView.PalmLoad("Dive",0,1)==0 &&
                FieldView.PalmLoad("Crawl",1,.69f)==1 && FieldView.PalmLoad("Crawl",1,.21f)==0,
                "load did not follow the free glove");

            // A rotated front wall constrains the upper floor even directly
            // above the door. Opening the shell invalidates its cached bounds.
            var farm=new Structure(0,"Farm","Orchard",at,37,4,map.Routes);
            var sill=farm.ToWorld(new Vector2(0,-farm.Half.y)).World(p.y);
            var side=farm.ToWorld(new Vector2(farm.Half.x,1)).World(p.y);
            ground.Sample(map,p,true,0,room:farm);
            var fitted=farm.ToLocal(ground.Inside(side,.09f).Ground());
            Check(Mathf.Abs(fitted.x-(farm.Half.x-.31f))<.0001f && Mathf.Abs(fitted.y-1)<.0001f &&
                ground.Inside(sill,.09f)==sill,"missed an inside wall or closed the ground-floor doorway");
            var upstairs=p+Vector3.up*Structure.Upstairs;
            ground.Sample(map,upstairs,true,0,room:farm,storey:Structure.Upstairs);
            var high=sill+Vector3.up*Structure.Upstairs;
            Check(farm.Contains(ground.Inside(high,.09f).Ground(),-.3f),"fell out through the upper wall");
            farm.Integrity=.4f;
            Check(ground.Sample(map,upstairs,true,0,room:farm,storey:Structure.Upstairs) &&
                ground.Inside(high,.09f)==high,"damaged wall kept an invisible barrier");
            var office=new Structure(1,"PostOffice","Door",at,37,4,map.Routes);
            ground.Sample(map,p,true,0,room:office);
            var clear=office.ToWorld(new Vector2(office.DoorHalfWidth-.1f,-office.Half.y)).World(p.y);
            var jamb=office.ToWorld(new Vector2(office.DoorHalfWidth-.05f,-office.Half.y)).World(p.y);
            Check(ground.Inside(clear,.09f)==clear && office.Contains(ground.Inside(jamb,.09f).Ground(),-.3f),
                "a falling limb crossed the jamb of the narrow street door");
            ground.SampleImpact(map,at,map.CutWeight(at));
            Check(!ground.Enclosed && ground.Inside(jamb,.09f)==jamb &&
                Mathf.Abs(ground.Floor(p)-map.Natural(at)-LandingSurface.Boards)<.001f,
                "outdoor impact kept the previous room's walls or floor");
        }

        static void Landings(Vale flat,Vector2 at)
        {
            // The same slope, once on each triangle of a grid cell.
            for (int z=133;z<=146;z++)
            for (int x=19;x<=32;x++)
                flat.levels[z*(FieldSize.Standard.Width+1)+x]=18*(x-25)-9*(z-139);
            var map=new Battlefield(flat);
            var surface=new LandingSurface();
            var point=at.World(map.Natural(at));
            void CheckPatch(Vector2 center,bool walking)
            {
                var cold=new LandingSurface();
                var weight=map.CutWeight(center);
                surface.Sample(map,center.World(0),false,weight,walking);
                cold.Sample(map,center.World(0),false,weight,walking);
                for (int z=-5;z<=5;z++)
                for (int x=-5;x<=5;x++)
                {
                    var spot=(center+new Vector2(x+.17f,z-.21f)*(weight>0 ? .5f : 1)).World(0);
                    Check(surface.Support(spot,.08f,out var n)==cold.Support(spot,.08f,out var expected) && n==expected,
                        "moving terrain patch disagreed with fresh ground");
                }
            }
            foreach (bool walking in new[]{true,false})
            {
                CheckPatch(at,walking);
                CheckPatch(at+Vector2.right,walking);
                CheckPatch(at+Vector2.down,walking);
                CheckPatch(at+Vector2.up,walking);
                CheckPatch(at+Vector2.left*15,walking);
            }
            surface.Sample(map,point,false,0);
            foreach (float offset in new[]{-.21f,.21f})
            {
                var p=point+new Vector3(offset,0,offset);
                var height=surface.Support(p,.14f,out var normal);
                Check(Vector3.Dot(normal,new Vector3(-.18f,1,.09f).normalized)>.99999f &&
                    Mathf.Abs((height-map.Natural(p.Ground()))*normal.y-.14f)<.0001f,
                    "sloping contact lost the thickness of a joint");
            }

            var body=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Field/Models/Line"));
            try
            {
                var joints=body.GetComponentsInChildren<Transform>(true);
                Transform Bone(string name) => Array.Find(joints,b=>b.name==name);
                var hips=Bone("Hips");
                var shoulder=Bone("ClavicleL");
                var wrist=Bone("HandL");
                var toe=Bone("ToeL");
                var shell=Bone("PadL");
                Check(hips && shoulder && wrist && toe && shell,"missing fall joints");
                foreach (bool prone in new[]{false,true})
                {
                    if (prone)
                    {
                        map.Excavate(at-Vector2.up*5,at+Vector2.up*5);
                        CheckPatch(at,false);
                        CheckPatch(at+Vector2.right*.625f,false);
                        CheckPatch(at-Vector2.up*.625f,false);
                        CheckPatch(at,false);
                    }
                    body.transform.position=at.World(map.Elevation(at));
                    var sample=FieldView.PreviewFall(body,Role.Line,map,prone);
                    sample(0);
                    var startingHeight=hips.position.y;
                    var a=shoulder.localRotation;
                    var b=wrist.localRotation;
                    var c=toe.localRotation;
                    var d=shell.localRotation;
                    for (int i=1;i<=12;i++) sample(i/30f);
                    var hold=wrist.position;
                    var foot=toe.rotation;
                    sample(.4f);
                    Check((hold-wrist.position).sqrMagnitude<1e-8f && Quaternion.Angle(foot,toe.rotation)<.1f,
                        "pause moved a falling limb");
                    for (int i=13;i<=30;i++) sample(i/30f);
                    var seat=hips.position;
                    var hand=wrist.position;
                    var tip=toe.position;
                    if (!prone)
                    {
                        Check(startingHeight-seat.y>.3f,"pelvis did not drop");
                        Check(Quaternion.Angle(a,shoulder.localRotation)>1 && Quaternion.Angle(b,wrist.localRotation)>1 &&
                            Quaternion.Angle(c,toe.localRotation)>1 && Quaternion.Angle(d,shell.localRotation)>1,
                            "clavicle, wrist, toe or pad stayed locked");
                    }
                    Check((hand-Bone("HandR").position).sqrMagnitude>.005f &&
                        (hand-Bone("Head").position).sqrMagnitude>.014f,"hands folded into each other or head");
                    sample(2);
                    // Restoring a local rotation re-normalizes it. A single
                    // float step in world Z here exceeds Vector3's == epsilon.
                    float shift=Mathf.Max((hand-wrist.position).magnitude,
                        Mathf.Max((tip-toe.position).magnitude,(seat-hips.position).magnitude));
                    Check(shift<.0001f,$"settled body drifted {shift*1000:F4} mm (prone={prone})");
                    var restored=(hips.position,wrist.position,toe.position);
                    sample(3);
                    Check(restored.Equals((hips.position,wrist.position,toe.position)),
                        "resting pose changed between consecutive recalls");
                    // A reused rig must forget the previous landing. Drive its
                    // next fall at a different render rate on the same clock.
                    for (int i=0;i<=60;i++) sample(i/60f);
                    Check((hand-wrist.position).sqrMagnitude<1e-7f && (tip-toe.position).sqrMagnitude<1e-7f &&
                        (seat-hips.position).sqrMagnitude<1e-7f,"landing changed with render rate or reuse");
                }

                // Take the same rig through opposite bend planes. The hip
                // or shoulder should turn, with no sideways hinge motion.
                foreach (var end in new[]{wrist,toe.parent})
                {
                    var hinge=end.parent;
                    var root=hinge.parent;
                    bool leg=end!=wrist;
                    var goal=root.position+new Vector3(.2f,-.33f,.19f);
                    var hingeAxis=hinge.localRotation*Vector3.right;
                    foreach (var pole in new[]{Vector3.right,Vector3.left})
                    {
                        Check(FieldView.FitChain(root,hinge,end.position,goal,pole:pole,leg:leg) &&
                            Vector3.Distance(end.position,goal)<.0001f &&
                            Vector3.Angle(hingeAxis,hinge.localRotation*Vector3.right)<.2f,
                            $"off-axis bend or missed contact at {hinge.name}");
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(body); }
        }

        static void Rhythm()
        {
            foreach (var take in new[]{"Walk","Run","Sprint","Scramble","CrouchWalk","Limp","Carry","Drag"})
            foreach (int samples in new[]{5,19,120})
            {
                int left=0,right=0;
                for (int i=1;i<=3*samples;i++)
                {
                    float now=(float)i/samples;
                    var hit=FieldView.ContactsIn(take,(float)(i-1)/samples,now);
                    if ((hit&FieldView.Beat.Left)!=0) left++;
                    if ((hit&FieldView.Beat.Right)!=0) right++;
                    Check(FieldView.ContactsIn(take,now,now)==FieldView.Beat.None,"paused boot stepped twice");
                }
                Check(left==3 && right==3,"stride contacts changed with sampling rate: "+take);
            }
            Check(FieldView.ContactsIn("Limp",.14f,.17f)==FieldView.Beat.Left &&
                FieldView.ContactsIn("Limp",.6f,.62f)==FieldView.Beat.Right,"limp lost asymmetric foot timing");
            Check(FieldView.ContactsIn("Dig",.25f,.4f)==FieldView.Beat.Dig &&
                FieldView.ContactsIn("Dig",.5f,.75f)==FieldView.Beat.Cast &&
                FieldView.ContactsIn("Help",.35f,.64f)==FieldView.Beat.None &&
                FieldView.ContactsIn("Build",.7f,.8f)==FieldView.Beat.Knock &&
                FieldView.ContactsIn("Crawl",.48f,.53f)==FieldView.Beat.Pull,"action lost its contact frame");
        }

        static void Footwork()
        {
            // Switch while either foot is supporting the body, including
            // just before and after the animation wraps to the next stride.
            var gaits=new[]{"Walk","Run","Sprint","Scramble","CrouchWalk","Limp","Walk"};
            for (int i=1;i<gaits.Length;i++)
            for (int n=0;n<24;n++)
            {
                float phase=3+n/24f;
                string from=gaits[i-1],to=gaits[i];
                float next=FieldView.MatchStride(from,to,phase);
                Check(next>=0 && next<1 && Mathf.Abs(FieldView.WeightSide(from,phase)-FieldView.WeightSide(to,next))<.001f,
                    $"body weight jumped on {from} to {to}");
            }
            foreach (int hz in new[]{20,60,120})
            {
                var drive=new FieldView.StepDrive();
                float dt=1f/hz, metres=0;
                for (int i=0;i<hz;i++)
                {
                    drive.Sample(Vector2.right*(1.6f*dt),Vector2.zero,.5f,dt,true);
                    metres+=drive.Speed*dt;
                }
                drive.Sample(Vector2.zero,Vector2.zero,.5f,dt,true);
                Check(Mathf.Abs(metres-1.6f)<.0001f && drive.Speed==0 && drive.Gait>0 && drive.Push.x<0,
                    "sidestep lost travel or the boots coasted through braking");
                var push=drive.Push;
                drive.Sample(Vector2.one,Vector2.zero,.5f,0,true);
                Check(drive.Push==push && drive.Speed==0,"pause advanced a weight transfer");
                drive.Sample(Vector2.one*4,Vector2.up,.5f,dt,false);
                Check(drive.Speed==1 && drive.Push==Vector2.zero && drive.Bend==Vector2.zero,"re-entry gap became a stride");
                foreach (int side in new[]{-1,1})
                {
                    drive.Sample(Vector2.zero,Vector2.up*4,.5f,dt,false);
                    for (int i=0;i<hz/2;i++)
                    {
                        float angle=side*i*dt;
                        var direction=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                        drive.Sample(direction*(4*dt),Vector2.zero,.5f,dt,true);
                        Check(Mathf.Abs(Vector2.Dot(drive.Bend,direction))<.001f,"lean pushed a runner along the path");
                    }
                    Check(drive.Bend.x*side>.2f,"runner leaned away from the bend");
                    drive.Sample(Vector2.zero,Vector2.zero,.5f,dt,true);
                    Check(drive.Bend==Vector2.zero,"standing figure kept banking");
                }
            }

            foreach (bool right in new[]{false,true})
            {
                var held=right ? FieldView.Beat.Right : FieldView.Beat.Left;
                var free=right ? FieldView.Beat.Left : FieldView.Beat.Right;
                Check(FieldView.PlantBeat(.8f,.94f,right)==held &&
                    FieldView.PlantBeat(.94f,1,right)==FieldView.Beat.None &&
                    FieldView.PlantBeat(1,0,right)==FieldView.Beat.None,"pivot contact repeated or changed sides");
                var stop=new FieldView.Gather();
                stop.Begin("Walk",right ? .7f : .2f,false,.2f);
                Vector3 Boot(bool foot)
                {
                    var at=Vector3.right*.27f;
                    var turn=Quaternion.Euler(0,45,0);
                    stop.Place(foot,1,Vector3.zero,Quaternion.identity,ref at,ref turn);
                    if (at==Vector3.zero) Check(turn==Quaternion.identity,"loaded boot spun in place");
                    return at;
                }
                Check(stop.Advance(.5f,.1f)==FieldView.Beat.None,"brake sounded in midair");
                Check(Boot(right)==Vector3.zero && Boot(!right).y>.04f,"brake released both feet");
                var raised=Boot(!right);
                Check(stop.Advance(.5f,0)==FieldView.Beat.None,"paused brake made contact");
                Check(Boot(!right)==raised,"paused catch drifted");
                Check(stop.Advance(.5f,.2f)==free,"missing first catch or wrong boot");
                Check(Boot(!right)==Vector3.right*.27f && Boot(right).y>.04f,"trailing foot dragged in");
                Check(stop.Advance(.5f,.15f)==held,"missing follow step or wrong boot");
                Check(!stop.Active && stop.Advance(.5f,.1f)==FieldView.Beat.None,"brake never handed back to idle");
            }
        }

        static void Anatomy()
        {
            var neck=FieldView.Cervical;
            var neutral=Quaternion.Euler(-8,14,-7);
            var free=neutral;
            Check(!neck.Limit(ref free) && free==neutral,"normal head movement constrained");
            var head=Quaternion.Euler(-45,57,28);
            var opposite=new Quaternion(-head.x,-head.y,-head.z,-head.w);
            Check(neck.UsageSquared(head)>1 && neck.Limit(ref head) && neck.Limit(ref opposite) &&
                neck.UsageSquared(head)<=1 && Mathf.Abs(Quaternion.Dot(head,opposite))>.99999f,
                "compound head bend or quaternion sign escaped the neck limit");
            foreach (int side in new[]{-1,1})
            {
                var turn=Quaternion.AngleAxis(38*side,Vector3.up);
                Check(FieldView.Lumbar.Limit(ref turn) && Quaternion.Angle(Quaternion.identity,turn)<=10.01f &&
                    turn.y*side>0,"lower back took the whole turn");
            }
            // Ask for an unreachable fold, an ordinary grip and a full
            // extension. Recover the physical bend from the solved triangle.
            void Fold(float a,float b,bool leg,float limit)
            {
                float reach=FieldView.JointReach(a,b,0,leg);
                float bend=Mathf.Acos((reach*reach-a*a-b*b)/(2*a*b))*Mathf.Rad2Deg;
                Check(Mathf.Abs(bend-limit)<.01f && Mathf.Abs(FieldView.JointReach(a,b,.16f,leg)-.4f)<.0001f &&
                    FieldView.JointReach(a,b,4,leg)<a+b,"hinge folded, shortened or stretched a limb");
            }
            Fold(.315f,.27f,false,FieldView.ElbowFlexion);
            Fold(.315f,.342f,false,FieldView.ElbowFlexion);
            Fold(.43f,.425f,true,FieldView.KneeFlexion);

            var grip=Vector3.forward*.65f;
            float near=FieldView.JointReach(.315f,.342f,0,false);
            float far=FieldView.JointReach(.315f,.342f,float.PositiveInfinity,false);
            float sideways=FieldView.GripTravel(grip,Vector3.right,near,far);
            float forward=FieldView.GripTravel(grip,Vector3.forward,near,far);
            float tuck=FieldView.GripTravel(grip,Vector3.back,near,far);
            Check(sideways>forward && Mathf.Abs((grip+Vector3.right*sideways).magnitude-far)<.0001f &&
                Mathf.Abs(grip.z+forward-far)<.0001f && Mathf.Abs(grip.z-tuck-near)<.0001f,
                "a supported turn lost lateral reach or folded the arm through its limit");

            var thigh=Vector3.down*.43f;
            var receiver=Vector3.right*.9f;
            var supported=FieldView.SupportThigh(thigh,receiver,far,1);
            Check(Mathf.Abs(supported.magnitude-thigh.magnitude)<.0001f &&
                Mathf.Abs((receiver-supported).magnitude-far)<.0001f && supported.y<0 &&
                FieldView.SupportThigh(thigh,receiver,far,0)==thigh &&
                FieldView.SupportThigh(thigh,receiver*.4f,far,1)==thigh,
                "handoff missed a reachable knee, stretched the thigh or moved an unloaded leg");

            var timing=new FieldView.MuscleTiming(.01f);
            var pair=new FieldView.MusclePair();
            float pull=pair.Drive(1,timing);
            var relaxing=pair;
            float residual=relaxing.Drive(0,timing);
            float reverse=pair.Drive(-1,timing);
            Check(pull>0 && pull<1 && residual<pull && residual>pull*(1-pull) &&
                pair.Tension>0 && reverse<0 && reverse>-pull,"muscle release lost resistance on reversal");
            var fresh=new FieldView.TurnResponse();
            var tired=new FieldView.TurnResponse();
            for (int i=0;i<6;i++)
            {
                fresh.Advance(55,28,2,.5f,1f/60);
                tired.Advance(55,28,2,.5f,1f/60,1);
            }
            Check(tired.Twist>0 && tired.Twist<fresh.Twist,"effort did not slow the torso response");
        }

        static void UpperTurns()
        {
            foreach (int hz in new[]{20,60,120})
            foreach (float load in new[]{0f,1f})
            {
                var turn=new FieldView.TurnResponse();
                float dt=1f/hz;
                for (int i=0;i<hz/4;i++) turn.Advance(90,35,160*dt,load,dt);
                Check(turn.Gaze>turn.Twist && turn.Twist>0 && turn.Arms.x<0 && turn.Arms.y<0,
                    "head, shoulders and arms turned as one");
                var paused=turn;
                turn.Advance(-90,-35,-8,load,0);
                Check(turn.Gaze==paused.Gaze && turn.Twist==paused.Twist && turn.Arms==paused.Arms,
                    "pause changed the turn");
                // Reverse the order mid-turn, then stop. Check the first
                // frame after pause as well as the eventual follow-through.
                for (int i=0;i<hz/2;i++)
                {
                    float before=turn.Gaze;
                    turn.Advance(-90,-35,-160*dt,load,dt);
                    Check(Mathf.Abs(turn.Gaze-before-160*dt)<dt*820,"gaze snapped through a reversal");
                }
                Check(turn.Gaze<turn.Twist && turn.Twist<0 && turn.Arms.y>0,"arms failed to reverse");
                for (int i=0;i<hz;i++) turn.Advance(0,0,0,load,dt);
                Check(Mathf.Abs(turn.Gaze)+Mathf.Abs(turn.Twist)+Mathf.Abs(turn.Bank)<.05f && turn.Arms.magnitude<.05f,
                    "turn did not settle");

                var moving=new FieldView.StrideLoad();
                var facing=Quaternion.Euler(0,67,0);
                var travel=facing*Vector3.back*2;
                var at=travel*dt;
                moving.Sample(Vector3.zero,facing,1,travel,load,FieldView.Beat.None,dt);
                moving.Sample(at,facing,1,travel,load,FieldView.Beat.None,dt);
                Check(moving.Arms.magnitude<.01f && moving.Waist.magnitude<.01f,"steady travel dragged the sleeves");
                var left=moving;
                var right=moving;
                left.Sample(at*2,facing,1,travel,load,FieldView.Beat.Left,dt);
                right.Sample(at*2,facing,1,travel,load,FieldView.Beat.Right,dt);
                Check(left.Waist.z<0 && right.Waist.z>0 && left.Arms.x<0 && right.Arms.x<0,
                    "foot contact failed to load the supporting side");

                moving.Sample(at,facing,1,Vector3.zero,load,FieldView.Beat.None,dt);
                Check(moving.Waist.x<0 && moving.Arms.x>0,"braking lost forward momentum");
                var held=moving;
                moving.Sample(at,facing,1,Vector3.zero,load,FieldView.Beat.Left,0);
                Check(moving.Waist==held.Waist && moving.Arms==held.Arms,"pause replayed a landing");
                for (int i=0;i<hz;i++) moving.Sample(at,facing,1,Vector3.zero,load,FieldView.Beat.None,dt);
                Check(moving.Waist.magnitude+moving.Arms.magnitude<.05f,"braking never settled");
                moving.Sample(at,Quaternion.AngleAxis(160*dt,Vector3.up)*facing,1,Vector3.zero,load,FieldView.Beat.None,dt);
                Check(moving.Arms.y<0 && moving.Waist.z<0,"a planted pivot swung the sleeves ahead of the turn");
                held.Sample(at+Vector3.up*3,facing,1,Vector3.zero,load,FieldView.Beat.None,dt);
                Check(held.Waist==Vector3.zero && held.Arms==Vector2.zero,"floor change carried an old impulse");
            }
        }

        static void Temperaments(Section team)
        {
            var sentry=new Person("Watch",team,Vector2.zero,8,0) { Duty=Duty.Holding, FireUntil=40 };
            var recruit=new FieldView.Individual(sentry.Key);
            float Tuck(int tick) => FieldView.Flinch(new Motion(sentry,0,tick),recruit);
            Check(Tuck(10)==0,"spontaneous impact reaction");
            sentry.Suppress(Vector2.right,.12f,10);
            float peak=Tuck(15);
            sentry.Suppress(Vector2.right,.12f,15);
            Check(peak>.75f && Tuck(15)==peak && Tuck(33)==0,"startle lost, repeated or stuck while aiming");
            sentry.Suppress(Vector2.right,.12f,51);
            Check(Tuck(56)==peak,"fresh impact after recovery ignored");
            sentry.DiveUntil=60;
            Check(Tuck(56)==0,"double reaction during dive");
            sentry.Sheltered=true;
            sentry.Stance=Stance.Crouch;
            sentry.NextRound=80;
            sentry.Acquire(team.Leader,60);
            var tucked=new Motion(sentry,1,61);
            sentry.Acquire(team.Leader,72);
            var risen=new Motion(sentry,1,73);
            Check(tucked.Ducked && !tucked.Aiming && risen.Aiming && !risen.Ducked,
                "held sighting prevented settling or returning to the watch");
            // Resting on the elbows permits a look without a standing gesture.
            int FirstLook(int key,Duty duty)
            {
                var resting=new Person("Rest",team,Vector2.zero,key,0) { Duty=duty, Stance=Stance.Prone };
                var individual=new FieldView.Individual(key);
                var style=FieldView.BearingStyle.For(team.Role,individual,resting.Temper);
                var action=new FieldView.Manner();
                for (int tick=1;tick<50;tick++)
                {
                    action.Advance(new Motion(resting,1,tick),individual,style,0,true,.05f);
                    if (action.Current==FieldView.Habit.None) continue;
                    Check(action.Current is FieldView.Habit.Survey or FieldView.Habit.Recheck,"upright gesture on elbows");
                    var torso=Vector3.zero;
                    var head=Vector3.zero;
                    float firstHead=0,firstChest=0;
                    for (int n=1;n<=36;n++)
                    {
                        action.Advance(new Motion(resting,1,tick),individual,style,0,true,1f/60);
                        torso=head=Vector3.zero;
                        action.Express(style,0,0,ref torso,ref head);
                        if (firstHead==0 && Mathf.Abs(head.y)>1) firstHead=n;
                        if (firstChest==0 && Mathf.Abs(torso.y)>1) firstChest=n;
                    }
                    Check(firstHead>0 && firstChest>firstHead && torso.x>4 && torso.y*head.y>0 &&
                        torso.z*torso.y<0,"resting glance lost the head lead or the weight transfer");
                    torso=head=Vector3.zero;
                    action.Express(style,1,0,ref torso,ref head);
                    Check(head==Vector3.zero && torso==Vector3.zero,"idle glance fought a change of direction");
                    resting.Suppress(Vector2.right,.2f,tick);
                    action.Advance(new Motion(resting,1,tick),individual,style,0,true,.05f);
                    Check(action.Current==FieldView.Habit.None,"low glance continued through a flinch");
                    return tick;
                }
                throw new InvalidOperationException("No glance while resting");
            }
            int relaxed=FirstLook(1,Duty.Resting);
            Check(relaxed!=FirstLook(2,Duty.Resting),"neighbours turn their heads in lockstep");
            Check(FirstLook(1,Duty.Holding)<relaxed,"a relaxed figure scanned as often as a lookout");
            // Give the same rig and the same delay to all five dispositions.
            var person=new FieldView.Individual(1_000_001);
            int responses=0;
            for (int i=0;i<5;i++)
            {
                var actor=new Person("Walker",team,Vector2.zero,i,i) { Duty=Duty.Moving, Previous=Vector2.down*.12f };
                var moving=new Motion(actor,1,20);
                actor.Previous=actor.Position;
                var waiting=new Motion(actor,1,21);
                Check(waiting.Temper==actor.Temper,"motion dropped the recruit's disposition");
                var style=FieldView.BearingStyle.For(team.Role,person,waiting.Temper);
                FieldView.Manner Halt(float effort)
                {
                    var action=new FieldView.Manner();
                    for (int n=0;n<24;n++) action.Advance(moving,person,style,effort,true,.05f);
                    for (int n=0;n<14;n++) action.Advance(waiting,person,style,effort,true,.05f);
                    return action;
                }
                var fresh=Halt(0);
                int bit=1<<(int)fresh.Current;
                Check(fresh.Current!=FieldView.Habit.None && (responses&bit)==0,"identical response to a hold-up");
                responses|=bit;
                Check(Halt(.8f).Current==FieldView.Habit.Recover,"fatigue failed to interrupt the usual response");
                var torso=Vector3.zero;
                var head=Vector3.zero;
                fresh.Express(style,0,0,ref torso,ref head);
                fresh.Advance(waiting,person,style,0,true,0);
                var paused=Vector3.zero;
                var look=Vector3.zero;
                fresh.Express(style,0,0,ref paused,ref look);
                Check(torso==paused && head==look && head.sqrMagnitude>0,"paused gesture lost its pose");
                var guard=fresh;
                actor.Duty=Duty.Holding;
                guard.Advance(new Motion(actor,1,22),person,style,0,true,0);
                Check(guard.Current==FieldView.Habit.None,"idle gesture crossed into a paused guard pose");
                int tick=22;
                while (guard.Current==FieldView.Habit.None && tick<220)
                    guard.Advance(new Motion(actor,1,++tick),person,style,0,true,.05f);
                Check(guard.Current is FieldView.Habit.Survey or FieldView.Habit.Recheck,"missing or inappropriate glance on hold");
                actor.FireUntil=240;
                guard.Advance(new Motion(actor,1,tick+1),person,style,0,true,.05f);
                Check(guard.Current==FieldView.Habit.None,"glance continued over a new action");
                fresh.Advance(waiting,person,style,0,false,.05f);
                Check(fresh.Current==FieldView.Habit.None,"gesture survived a constrained action");
            }
        }

        static void Footwork(Battlefield map,Vector2 start)
        {
            var p=new Section(0,1,Role.Line,"Motion",start,-1,map,0).Leader;
            // A 1.65 m landing fits here, but the leading arm would pass
            // through the end of the trench. Extend it and try again.
            var bank=new Battlefield(map.Layout);
            bank.Excavate(start-Vector2.up*2,start+Vector2.up*1.7f);
            var watcher=new Section(0,1,Role.Line,"Bank",start,-1,bank,0);
            foreach (var other in watcher.People) other.Previous=other.Position=start-Vector2.up*(2*other.Slot);
            var guard=watcher.Leader;
            guard.InTrench=true;
            guard.Dive(bank,start-Vector2.up,10);
            Check(guard.DiveUntil==0,"dived through a closed end");
            // The long dive's midpoint is in the first cut and its landing in the second.
            bank.Excavate(start+Vector2.up*3.5f,start+Vector2.up*5);
            guard.Dive(bank,start-Vector2.up,15);
            Check(guard.DiveUntil==0,"dived across a bank between separate trenches");
            watcher.LastOrder=watcher.MarchOrder=watcher.TrenchOrder=1;
            guard.MarchGoal=start+Vector2.up;
            Check(guard.Accept(bank,guard.MarchGoal,1),"refused the nearby post");
            guard.Step(bank,16);
            Check(guard.FollowingTrench && !guard.InTrench,"expected a moving trench guard");
            guard.Dive(bank,start-Vector2.up,17);
            Check(guard.DiveUntil==0,"moving guard dived over the bank");
            guard.KnockDown(bank,Vector2.up,1.2f,18);
            int recover=guard.DiveUntil;
            var stopped=new Motion(guard,1,18);
            Check(recover>18 && guard.DiveGoal==guard.Position && stopped.Blast.Push>0 && stopped.Blast.Travel==0,
                "blocked knockdown lost its impact or crossed a bank");
            bank.Excavate(start+Vector2.up*1.7f,start+Vector2.up*3.5f);
            watcher.People[1].Position=start+Vector2.up;
            guard.Dive(bank,start-Vector2.up,recover);
            Check(guard.DiveUntil==recover,"dived through a neighbour");
            watcher.People[1].Position=start-Vector2.up*2;
            guard.Dive(bank,start-Vector2.up,recover+1);
            Check(guard.DiveUntil>recover+1 && guard.DiveGoal.y>start.y+3 && new Motion(guard,1,recover+1).Blast.Push==0,
                "clear dive blocked or replayed the previous blast");

            // A returning party already has a walking casualty. Take fire halfway across the cut.
            var returning=new Section(1,1,Role.Line,"Rescue",start-Vector2.right*3,0,bank,6) { Isolated=false };
            var hurt=returning.People[1];
            hurt.Previous=hurt.Position=start-Vector2.right*3;
            Check(hurt.Accept(bank,start+Vector2.right*12,1),"wounded return refused");
            bool hit=false,lowOutside=false,resumed=false;
            for (int tick=1;tick<=200 && !resumed;tick++)
            {
                hurt.Previous=hurt.Position;
                hurt.CheckPassage(bank.Routes);
                hurt.Step(bank,tick);
                bool cut=bank.Sheltered(hurt.Position);
                bool low=cut || hurt.UnderFire(tick);
                var report=new PersonReport(hurt,tick);
                Check(report.Duty==Duty.Returning && report.Sheltered==(cut && hurt.CoveredHere(bank,hurt.Position,tick)) &&
                    FieldHud.Status(report)==(low ? "Low move" : "Limping") &&
                    Skirmish.BodyHeight(bank,hurt)==Skirmish.BodyHeight(bank,hurt.Position,true,low ? Stance.Crouch : Stance.Stand),
                    "returning casualty crossed the bank with stale cover, height or gait");
                if (!hit && cut && hurt.Position.x>=start.x)
                {
                    hurt.Suppress(start-Vector2.right*5,.08f,tick);
                    hit=true;
                }
                if (hit && !cut) { lowOutside|=low; resumed=!low; }
            }
            Check(lowOutside && resumed,"returner did not stay low through fire and resume the limp");

            p.Position=p.Previous=start;
            p.Facing=Vector2.right;
            p.Suppress(start+Vector2.left*20,.1f,0);
            Check(p.Facing==Vector2.right,"alert snapped heading");
            for (int tick=1;tick<=26;tick++)
            {
                var before=p.Facing;
                p.Step(map,tick);
                Check(Vector2.Angle(before,p.Facing)<=14.3f,"instant stationary turn");
            }
            Check(Vector2.Dot(p.Facing,Vector2.left)>.98f,"ignored new heading");
            p.Steering=Vector2.up;
            var origin=p.Position;
            p.Step(map,80);
            Check(p.Velocity.y>0 && p.Velocity.magnitude<=.26f &&
                (p.Position-origin-p.Velocity*Skirmish.Step).sqrMagnitude<.000001f,"untracked shuffle");
            p.Steering=Vector2.zero;
            Check(p.Accept(map,start+Vector2.up*20,1),"forward order refused");
            for (int tick=81;tick<=110;tick++) p.Step(map,tick);
            Check(p.Velocity.y>1,"never built up speed");
            Check(p.Accept(map,start,2),"reverse order refused");
            for (int tick=111;tick<=220;tick++)
            {
                var heading=p.Facing;
                var velocity=p.Velocity;
                p.Step(map,tick);
                Check(Vector2.Angle(heading,p.Facing)<=14.3f,"instant walking turn");
                if (velocity.y>0)
                    Check((velocity-p.Velocity).magnitude<=.46f,"did not brake before reversing");
            }
            Check(!p.Walking && (start-p.Position).sqrMagnitude<.01f,"reversal lost destination");
        }

        static void FirstView(Vale flat,Vector2 center)
        {
            var game=new Skirmish(flat);
            var sun=RenderSettings.sun;
            var textures=Array.ConvertAll(new[]{"_LampSpill","_SightMap","_FieldWeather"},name=>
            {
                var texture=Shader.GetGlobalTexture(name);
                return (name,texture ? texture : null);
            });
            var vectors=Array.ConvertAll(new[]{"_Vale","_SiltlineGlassDrift","_SightState","_FieldWeatherUV","_RainRetention"},
                name=>(name,Shader.GetGlobalVector(name)));
            int flashId=Shader.PropertyToID("_FieldFlashes");
            var flashes=Shader.GetGlobalVectorArray(flashId);
            var root=new GameObject("First view").transform;
            try
            {
                RenderSettings.sun=null;
                var lens=new GameObject("Lens").AddComponent<Camera>();
                lens.transform.SetParent(root,false);
                lens.enabled=false;
                lens.orthographic=true;
                lens.orthographicSize=21;
                lens.aspect=1.6f;
                var view=new FieldView(game,root) { RevealEnemies=true };
                var picture=new Dictionary<int,Sighting>();
                var open=new HashSet<int>();
                float phase=1;
                void Frame(Vector2 at,float dt=1f/60)
                {
                    lens.transform.SetPositionAndRotation(at.World(60),Quaternion.Euler(90,0,0));
                    phase+=dt;
                    view.Display(lens,dt,phase,1,picture,open);
                    foreach (var rig in root.GetComponentsInChildren<Animation>())
                        if (rig.enabled) rig.Sample();
                    view.FitFeet();
                }
                Transform BodyAt(Vector3 point)
                {
                    foreach (Transform child in root)
                        if (child.position==point) return child;
                    return null;
                }
                bool Drawn(Transform body) => body.gameObject.activeInHierarchy &&
                    Array.Exists(body.GetComponentsInChildren<Renderer>(),
                        r=>r.enabled && !r.forceRenderingOff && (lens.cullingMask & (1<<r.gameObject.layer))!=0);

                // Start with the opening roster, then jump to a mix of offscreen
                // reinforcements and groups arriving on the very frame of the pan.
                view.SyncGroups();
                Frame(game.Foe.Yard);
                int initial=root.childCount;
                var people=new List<Person>();
                void Stage(int x,params Role[] roles)
                {
                    for (int i=0;i<roles.Length;i++)
                    foreach (int side in new[]{1,-1})
                    {
                        var team=game.StageCheck(side,roles[i],center+new Vector2(x+i*10,side*8));
                        if (team.Stats.Human)
                            foreach (var p in team.People) p.Stance=Stance.Crouch;
                        people.AddRange(team.People);
                    }
                }
                Stage(-25,Role.Line,Role.Guard,Role.Drone);
                Frame(game.Foe.Yard);
                Check(root.childCount-initial==2,"expected one offscreen rig prepared per side");
                Stage(5,Role.Medic,Role.Hauler,Role.Tank);
                Frame(center);
                Check(root.childCount-initial==people.Count,"missing or duplicate rigs on first view");
                foreach (var p in people)
                {
                    string who=$"{p.Team.Side} {p.Team.Role} {p.Slot+1}";
                    Vector3 point;
                    if (p.Team.Side>0) point=view.Member(game.Groups[p.Team.Id],p.Slot);
                    else Check(view.DisplayedAlpha(p.Key,out point)==1,"missing contact "+who);
                    var body=BodyAt(point);
                    Check(body && point.Ground()==p.Position && Mathf.Abs(point.y-game.Map.Elevation(p.Position))<.15f &&
                        Vector2.Dot(-body.forward.Ground(),p.Facing)>.99f,
                        "misplaced on first view "+who);
                    Check(Drawn(body),"hidden on first view "+who);
                    if (!p.Team.Stats.Human) continue;
                    var rig=body.GetComponentInChildren<Animation>();
                    var hips=Array.Find(body.GetComponentsInChildren<Transform>(),t=>t.name=="Hips");
                    Check(rig && rig.enabled && rig["Crouch"].enabled && rig["Crouch"].weight>.99f &&
                        hips && body.InverseTransformPoint(hips.position).y is >.3f and <.75f,"unposed on first view "+who);
                    if (p.Team.Side>0 && p.Team.Role==Role.Line && p.Slot==0)
                    {
                        var weapon=Array.Find(body.GetComponentsInChildren<Transform>(),t=>t.name=="Prop");
                        var posed=FieldView.PropTip(p.MemberRole,weapon);
                        var firstShot=new Shot(point,point+Vector3.forward*10,p.Team.Side,game.Ticks,true,true,
                            Weapon.Rifle,Strike.Person,p.Team.Id,slot:p.Slot);
                        Check(view.LaunchPoint(firstShot)==posed && FieldView.PropTip(p.MemberRole,weapon)==posed,
                            "first muzzle lookup lost or resampled the crouched pose");
                    }
                }
                int parts=root.hierarchyCount;
                Frame(center);
                Check(root.hierarchyCount==parts,"additional models built after the first view");

                // A camera cut must keep the person's floor even when the
                // overview replaces the animated rig with a batched mesh.
                var farm=new Structure(game.Structures.Count,"Farm","Orchard",new Vector2(210,211),0,3.6f,
                    game.Map.Routes,game.Map.Yard);
                game.Map.Structures.Add(farm);
                var residents=game.StageCheck(1,Role.Sniper,farm.Door);
                var upstairs=residents.Leader;
                Check(upstairs.Hold(game.Map,farm,1) && farm.IsRoof(upstairs.Post),"could not enter the terrace");
                for (int tick=1;tick<=20*Production.TicksPerSecond && !upstairs.AtPost;++tick)
                    upstairs.Step(game.Map,tick);
                Check(upstairs.AtPost && upstairs.Lift>0,
                    $"resident at {upstairs.Position}, {upstairs.Duty}, {upstairs.IndoorPosition}, lift {upstairs.Lift}, pending {upstairs.TravelPending}");
                var group=game.Groups[residents.Id];
                float floor=game.Map.Natural(farm.Center)+farm.Floor+upstairs.Lift;
                Frame(farm.Center);
                float close=view.Member(group,upstairs.Slot).y;
                lens.orthographicSize=50;
                Frame(farm.Center);
                float wide=view.Member(group,upstairs.Slot).y;
                Check(Mathf.Abs(close-floor)<.15f && Mathf.Abs(wide-floor)<.15f,
                    $"upper-floor anchor at {close}/{wide} instead of {floor} across zoom");
                lens.orthographicSize=8;
                Frame(farm.Center);
                var roofGuard=BodyAt(view.Member(group,upstairs.Slot));
                Check(roofGuard && Drawn(roofGuard),"missing terrace rig before ejection");
                var roofHips=Array.Find(roofGuard.GetComponentsInChildren<Transform>(),t=>t.name=="Hips");
                upstairs.ResolveInjury(game.Map,true,0,game.Ticks,Vector2.right);
                Frame(upstairs.Position);
                var outside=upstairs.Position.World(game.Map.Elevation(upstairs.Position));
                Check(upstairs.Health==Condition.Dead && !upstairs.Inside && roofHips && Drawn(roofGuard) &&
                    (roofHips.position-outside).sqrMagnitude<1,"first fatal pose inherited the upstairs skeleton");
                lens.orthographicSize=50;
                Frame(upstairs.Position,0);
                Check((view.Member(group,upstairs.Slot)-outside).sqrMagnitude<.01f,"overview returned the casualty upstairs");

                var survivor=residents.People[1];
                survivor.Position=survivor.Previous=farm.Door;
                Check(survivor.Hold(game.Map,farm,1),"survivor refused entry");
                int entryTick=farm.DoorFreeAt;
                for (int i=0;i<350 && !survivor.AtPost;i++) survivor.Step(game.Map,++entryTick);
                Check(survivor.AtPost && farm.IsRoof(survivor.Post),"missing relief on the terrace");
                lens.orthographicSize=8;
                Frame(farm.Center);
                var survivorRig=BodyAt(view.Member(group,survivor.Slot));
                Check(Mathf.Abs(survivorRig.position.y-floor)<.15f,
                    $"relief stayed at {survivorRig.position.y} after climbing to the roof at {floor}");
                var hipsAfterFall=Array.Find(survivorRig.GetComponentsInChildren<Transform>(),t=>t.name=="Hips");
                var beforeFall=hipsAfterFall.position;
                survivor.ResolveInjury(game.Map,true,1,game.Ticks,Vector2.right);
                Frame(farm.Center);
                Check(survivor.Health==Condition.Unable && survivor.Inside,
                    $"injury ejected casualty {survivor.Key}, {survivor.Health}, inside {survivor.Inside}");
                Check(hipsAfterFall.position.y>=floor-.15f,
                    $"casualty {survivor.Key} hips {beforeFall} to {hipsAfterFall.position} below roof {floor}, "+
                    $"lift {survivor.Lift}, rig {survivorRig.position}, anchor {view.Member(group,survivor.Slot)}");
                survivor.Eject(game.Map,entryTick);
                outside=survivor.Position.World(game.Map.Elevation(survivor.Position));
                Frame(survivor.Position,0);
                Check(Drawn(survivorRig) && (hipsAfterFall.position-outside).sqrMagnitude<1,
                    "paused casualty inherited the roof after ejection");
                lens.orthographicSize=50;
                Frame(survivor.Position,0);
                Check((view.Member(group,survivor.Slot)-outside).sqrMagnitude<.01f,"overview retained the upper floor");

                var entrant=game.StageCheck(1,Role.Line,farm.Door).Leader;
                entrant.Position=entrant.Previous=farm.Door;
                entrant.Health=Condition.Injured;
                entrant.Team.OrderedStance=Stance.Stand;
                Check(entrant.Hold(game.Map,farm,1),"wounded sentry refused entry");
                entryTick=farm.DoorFreeAt+1;
                entrant.Suppress(farm.Door+Vector2.right*5,.08f,entryTick);
                entrant.Step(game.Map,entryTick);
                Check(entrant.CrossingDoor && entrant.Sheltered && entrant.Stance==Stance.Crouch &&
                    FieldHud.Status(new PersonReport(entrant,entryTick))=="Entering" &&
                    Mathf.Abs(Skirmish.BodyHeight(game.Map,entrant)-entrant.FloorHeight-1.02f)<.001f,
                    "outdoor stance persisted across the threshold");
                Check(entrant.Accept(game.Map,farm.Door+(farm.Door-farm.Center).normalized*6,2),"door reversal refused");
                for (int i=0;i<40 && entrant.Inside;i++) entrant.Step(game.Map,++entryTick);
                Check(!entrant.Inside && entrant.Walking && !entrant.Sheltered,"leaving retained room cover");
                entrant.Step(game.Map,++entryTick);
                Check(entrant.Stance==Stance.Stand,"leaving lost the outdoor stance order");

                // Reveal sees [J,X,P,Q,H], direct sight [J,P,Q]. Index 2
                // would put P on Q's helper J, close enough to pass the reach check.
                foreach (var team in game.Teams(-1)) team.Isolated=true;
                var squad=game.StageCheck(-1,Role.Guard,center+Vector2.up*4).People;
                var patient=squad[2];
                var helper=squad[4];
                squad[1].NextLook=helper.NextLook=game.Ticks+1;
                void Carry(Person who,Person by,Vector2 at,Vector2 from)
                {
                    who.Position=who.Previous=at;
                    by.Position=by.Previous=from;
                    who.Health=Condition.Unable;
                    by.Assist(game.Map,who);
                    Check(who.Helper==by,"could not stage observer carry");
                    by.Duty=Duty.Carrying;
                    who.Duty=Duty.Evacuated;
                }
                Carry(patient,helper,center,center+Vector2.right);
                Carry(squad[3],squad[0],center+Vector2.left+Vector2.up,center+Vector2.left);
                lens.orthographicSize=21;
                Frame(center);
                Check(view.DisplayedAlpha(patient.Key,out var seat)>0,"missing revealed patient");
                var carried=BodyAt(seat);
                Check(carried && Drawn(carried),"reveal dropped patient before the first sight sample");
                var pelvis=Array.Find(carried.GetComponentsInChildren<Transform>(),t=>t.name=="Hips");
                bool OnHelper(Person by)
                {
                    if (view.DisplayedAlpha(by.Key,out var support)<=0) return false;
                    var body=BodyAt(support);
                    if (!body || !Drawn(body)) return false;
                    var anchor=Array.Find(body.GetComponentsInChildren<Transform>(),t=>t.name=="Passenger");
                    return Drawn(carried) && pelvis && anchor && anchor.localScale.sqrMagnitude<.001f &&
                        (pelvis.position-anchor.position).sqrMagnitude<.10f;
                }
                Check(OnHelper(helper),"reveal missed the first shoulder pose");
                var filtered=new List<VisibleEnemy>();
                game.VisibleEnemies(1,filtered);
                Check(view.EnemyPoses[2].Key==patient.Key && filtered.Count==3 && filtered[1].Key==patient.Key &&
                    game.VisibleHelper(1)<0 && game.VisibleHelper(2)==0,
                    "observer fixture did not separate the two contact lists");
                Frame(center);
                Check(OnHelper(helper),"a filtered sight sample moved the patient to another helper");
                helper.Position=helper.Previous=farm.Center;
                Frame(center);
                Check(!Drawn(carried),"an offscreen helper kept the carried patient visible");
                helper.Position=helper.Previous=center+Vector2.right;
                Frame(center);
                Check(OnHelper(helper),"returning helper did not restore the carried patient");
                // All three displays share Unity's frame number. The hidden pass must
                // neither read the old rifle tip nor reserve its slot for another shot.
                var observedShot=new Shot(default,default,-1,game.Ticks,false,true,Weapon.Rifle,
                    Strike.Ground,squad[1].Key,slot:squad[1].Slot);
                var wrappedShot=new Shot(default,default,-1,game.Ticks+Shot.RetentionTicks+1,false,true,
                    Weapon.Rifle,Strike.Ground,squad[1].Key,slot:squad[1].Slot);
                var observedTip=view.LaunchPoint(observedShot);
                Check(observedTip!=observedShot.Muzzle,"missing revealed rifle tip");
                view.RevealEnemies=false;
                Frame(center);
                Check(!Drawn(carried),"direct sight reused a helper from reveal");
                Check(!view.InSight.Contains(squad[1].Key) && view.LaunchPoint(observedShot)==observedShot.Muzzle &&
                    view.LaunchPoint(wrappedShot)==wrappedShot.Muzzle,"same-frame sight loss exposed a rifle tip");
                view.RevealEnemies=true;
                Frame(center);
                Check(OnHelper(helper),"returning to reveal lost the carried patient");
                Check(view.LaunchPoint(observedShot,null,out var seenTip)==observedTip &&
                    seenTip!=observedShot.Muzzle && view.LaunchPoint(wrappedShot)==seenTip,
                    "reacquired rifle lost its original departure or reused a hidden sample");

                // The patient is still tracked while the helper is out of sight.
                // A halt there must land at the new point, never the old shoulder.
                view.RevealEnemies=false;
                Frame(center);
                var landing=center+Vector2.right*4;
                patient.Position=patient.Previous=landing;
                helper.Position=helper.Previous=landing+Vector2.right;
                Check(helper.Accept(game.Map,helper.Position,helper.LastOrder+1) && patient.Helper==null,
                    "halt did not release the hidden pair");
                Frame(center);
                var grounded=pelvis.position;
                Check(Drawn(carried) && Vector3.Distance(grounded,landing.World(game.Map.Elevation(landing)))<.5f,
                    "support loss pulled the patient back to the last visible helper");

                // A replacement takes over while paused. Only revealing the
                // helper may restore the patient, and time has not advanced.
                void HoldPose(Vector3 prior,string reason)
                {
                    Frame(center,0);
                    Check(Drawn(carried) && Vector3.Distance(pelvis.position,prior)<.002f,reason);
                }
                var replacement=squad[1];
                Carry(patient,replacement,landing+Vector2.up*.55f,landing+Vector2.up);
                Frame(center,0);
                Check(!Drawn(carried),"a paused pickup exposed the patient without support");
                view.RevealEnemies=true;
                HoldPose(grounded,"reacquiring support during pause skipped the pickup");

                // Reverse halfway to the new support, then resume.
                // Both turns must keep the last rendered hips at zero elapsed time.
                Frame(center,.29f);
                var midway=pelvis.position;
                replacement.Dragging=true;
                HoldPose(midway,"switching to drag jumped to the new trailing point");
                replacement.Dragging=false;
                HoldPose(midway,"resuming the lift moved the patient while paused");
                Frame(center,.29f);
                Check(OnHelper(replacement),"resumed pickup missed the replacement helper");
                var raised=pelvis.position;
                Check(grounded.y<midway.y && midway.y<raised.y,"pickup skipped the intermediate pose");
                patient.ReceiveAid(1);
                Check(replacement.Accept(game.Map,replacement.Position,replacement.LastOrder+1) && patient.Helper==null,
                    "could not release the recovering patient");
                patient.Position=patient.Previous=landing;
                HoldPose(raised,"recovery replayed the shoulder pose on a moving root");
                view.RevealEnemies=false;
                Frame(center,.24f);
                var loweringAt=pelvis.position;
                Check(view.InSight.Contains(patient.Key) && loweringAt.y<raised.y && loweringAt.y>grounded.y,
                    "the patient was not visibly partway through set-down");
                var rings=new List<(Vector3 at,float alpha)>();
                view.ShownContacts(rings);
                var ring=rings.Find(r=>(r.at.Ground()-loweringAt.Ground()).sqrMagnitude<.09f);
                Check(ring.alpha>0 && ring.at.Ground()!=landing,"the contact ring reached the landing before the patient");
                var other=squad[3];
                Check(view.DisplayedAlpha(other.Key,out var otherSeat)>0,"missing second carried patient");
                var second=BodyAt(otherSeat);
                Check(second && Drawn(second),"second patient hidden with the helper in sight");
                var otherHips=Array.Find(second.GetComponentsInChildren<Transform>(),t=>t.name=="Hips");
                Check(otherHips && otherHips.position.y>otherSeat.y+1,"second patient was not on the shoulder");
                patient.Team.Isolated=true;
                game.AdvancePoseClock();
                HoldPose(loweringAt,"lost sight mid-release and the patient jumped to the get-up pose");
                view.ShownContacts(rings);
                Check(!rings.Exists(r=>r.at==ring.at),"a held pose kept its live contact ring");
                Check(!view.InSight.Contains(patient.Key) && !view.InSight.Contains(other.Key),
                    "a patient remained visible during the interrupted release");
                // Only the second patient moved during the break in sight.
                other.Position=other.Previous=center+Vector2.left*5;
                squad[0].Position=squad[0].Previous=other.Position+Vector2.down;
                other.ReceiveAid(1);
                patient.Team.Isolated=false;
                view.RevealEnemies=true;
                HoldPose(loweringAt,"returning to the same paused sample finished the set-down");
                Check(view.InSight.Contains(other.Key) && Drawn(second) &&
                    (otherHips.position.Ground()-other.Position).sqrMagnitude<.25f,
                    "reacquired patient returned to the old shoulder after a hidden set-down");
                Frame(center,.24f);
                var recovered=pelvis.position.Ground();
                Check(view.InSight.Contains(patient.Key) && Drawn(carried) &&
                    (recovered-landing).sqrMagnitude<(recovered-replacement.Position).sqrMagnitude,
                    "recovery left the patient on the helper");

                // Follow one imported rig through both skin levels and the
                // instanced overview. Compare actual contacts after FitFeet.
                var prone=people[0];
                prone.Previous=prone.Position;
                prone.Stance=Stance.Prone;
                prone.Duty=Duty.Resting;
                lens.orthographicSize=8;
                Frame(farm.Center);
                Frame(prone.Position);
                var figure=BodyAt(view.Member(game.Groups[prone.Team.Id],prone.Slot));
                var joints=figure.GetComponentsInChildren<Transform>();
                Transform Bone(string name) => Array.Find(joints,b=>b.name==name);
                var hip=Bone("Hips");
                var head=Bone("Head");
                var prop=Bone("Prop");
                var left=Bone("HandL");
                var right=Bone("HandR");
                var rest=hip.position;
                var face=head.rotation;
                var held=prop.rotation;
                var gripL=FieldView.GripPoint(prop,left);
                var gripR=FieldView.GripPoint(prop,right);
                bool Gripping() => (FieldView.GripPoint(prop,left)-gripL).sqrMagnitude<1e-5f &&
                    (FieldView.GripPoint(prop,right)-gripR).sqrMagnitude<1e-5f;
                bool Supported() => figure.InverseTransformPoint(right.parent.position).y is >.06f and <.11f;
                Frame(prone.Position,.83f);
                Check((hip.position-rest).sqrMagnitude<1e-6f && Supported(),"prone idle lost the hip or elbow contact");
                var forward=-figure.forward;
                prone.Duty=Duty.Holding;
                prone.Facing=(Quaternion.AngleAxis(16,Vector3.up)*forward).Ground();
                Frame(prone.Position,.15f);
                float Yaw(Transform bone,Quaternion before) => Vector3.SignedAngle(forward,
                    Vector3.ProjectOnPlane(bone.rotation*Quaternion.Inverse(before)*forward,Vector3.up),Vector3.up);
                Check(Yaw(head,face)>Yaw(prop,held) && Yaw(prop,held)>1 && (hip.position-rest).sqrMagnitude<1e-6f,
                    "small prone turn lost the head lead or swivelled the pelvis");
                Check(Gripping() && Supported(),"glove or elbow slipped as the shoulders turned");
                void PauseZoom(string stage)
                {
                    var gaze=head.rotation;
                    var hand=left.position;
                    var hips=hip.position;
                    var leftElbow=left.parent.position;
                    var rightElbow=right.parent.position;
                    foreach (float size in new[]{17,25,50,25,8})
                    {
                        lens.orthographicSize=size;
                        Frame(prone.Position,0);
                    }
                    Check(Quaternion.Angle(gaze,head.rotation)<.1f && (hand-left.position).sqrMagnitude<1e-6f &&
                        (hips-hip.position).sqrMagnitude<1e-6f,"paused zoom moved the "+stage);
                    Check((leftElbow-left.parent.position).sqrMagnitude<1e-6f &&
                        (rightElbow-right.parent.position).sqrMagnitude<1e-6f,"paused zoom shifted an elbow during "+stage);
                }
                PauseZoom("prone glance");

                var animation=figure.GetComponentInChildren<Animation>();
                prone.Acquire(people.Find(p=>p.Team.Side<0),game.Ticks);
                prone.LookFacing=prone.Facing;
                Frame(prone.Position,.09f);
                PauseZoom("partly raised grip");
                Frame(prone.Position,.18f);
                Check(animation["ProneAim"].weight>.99f && (hip.position-rest).sqrMagnitude<1e-6f && Gripping() && Supported(),
                    "taking up a held pose shifted a prone contact");
                prone.Acquire(null,game.Ticks);
                prone.Duty=Duty.Moving;
                var crawl=animation["Crawl"];
                void Pull(float size,float distance=.03f)
                {
                    lens.orthographicSize=size;
                    prone.Previous=prone.Position;
                    prone.Position+=prone.Facing*distance;
                    Frame(prone.Position,Skirmish.Step);
                }
                Pull(8);
                float start=crawl.normalizedTime;
                Pull(8);
                float step=Mathf.Repeat(crawl.normalizedTime-start,1);
                Pull(50);
                lens.orthographicSize=8;
                Frame(prone.Position,0);
                Check(crawl.enabled && step>0 && Mathf.Abs(Mathf.Repeat(crawl.normalizedTime-start,1)-2*step)<.001f,
                    "overview broke the distance between consecutive crawl contacts");
                crawl.normalizedTime=.53f;
                Pull(8);
                Pull(8);
                PauseZoom("loaded palm");

                void StopCrawl()
                {
                    prone.Duty=Duty.Resting;
                    prone.Previous=prone.Position;
                    Frame(prone.Position,Skirmish.Step);
                    Frame(prone.Position,.1f);
                    Frame(prone.Position,.2f);
                    Check(!crawl.enabled && animation["Prone"].weight>.99f,"stopped crawl kept pulling");
                }
                StopCrawl();
                const float slow=.004f;
                prone.Duty=Duty.Moving;
                Pull(8,slow);
                start=crawl.normalizedTime;
                Pull(8,slow);
                float increment=Mathf.Repeat(crawl.normalizedTime-start,1);
                Check(crawl.enabled && Mathf.Abs(increment-step*slow/.03f)<.0001f,
                    "a slow crawl slid in a resting pose or accelerated the hands");
                StopCrawl();
                prone.Duty=Duty.SeekingShelter;
                Pull(50,slow);
                Pull(50,slow);
                lens.orthographicSize=8;
                Frame(prone.Position,0);
                Check(crawl.enabled && Mathf.Abs(crawl.normalizedTime-start-increment)<.0001f,
                    "a slow crawl starting in overview lost its first pull");
                StopCrawl();

                prone.Duty=Duty.Waiting;
                prone.Stance=Stance.Stand;
                Frame(prone.Position,.23f);
                float depth=1-animation["Rise"].normalizedTime;
                lens.orthographicSize=50;
                Frame(prone.Position,Skirmish.Step);
                prone.Stance=Stance.Prone;
                lens.orthographicSize=8;
                Frame(prone.Position,0);
                var lower=animation["Lower"];
                Check(lower.enabled && lower.normalizedTime>.5f && lower.normalizedTime<depth,
                    "reversing an overview rise skipped to an endpoint");
                PauseZoom("reversed descent");
                Frame(prone.Position,.5f);
                Frame(prone.Position,.2f);

                prone.Health=Condition.Unable;
                Frame(prone.Position,.42f);
                prone.ReceiveAid(1);
                prone.Facing=(-figure.forward).Ground();
                Frame(prone.Position,.48f);
                rest=hip.position;
                Frame(prone.Position,.3f);
                Check((hip.position-rest).sqrMagnitude<1e-6f && Supported(),"recovery shifted the prone hips on release");
                face=head.rotation;
                held=prop.rotation;
                prone.Facing=(Quaternion.AngleAxis(16,Vector3.up)*-figure.forward).Ground();
                Frame(prone.Position,.15f);
                Check(Yaw(head,face)>Yaw(prop,held) && Yaw(prop,held)>1 && Gripping(),
                    "a lingering injury guard froze the supported turn");
                PauseZoom("recovered pose");

                // Halfway between deck and bank, the rendered triangle differs
                // from applying the cut function to the interpolated brush.
                var channel=new Vector2(Mathf.Floor(prone.Position.x),prone.Position.y);
                game.Map.Excavate(channel-Vector2.up*5,channel+Vector2.up*5);
                prone.Position=prone.Previous=channel+Vector2.right*.75f;
                prone.Facing=Vector2.up;
                Frame(farm.Center);
                Frame(prone.Position);
                var bank=figure.position;
                Check(figure.up.y<.99f,"the prone turn missed the bank");
                prone.Facing=new Vector2(.8f,.6f);
                Frame(prone.Position,.15f);
                Check(Gripping(),"turning across the boards separated a glove");
                PauseZoom("turn across the boards");
                lens.orthographicSize=50;
                Frame(prone.Position,.25f);
                var marker=view.Member(game.Groups[prone.Team.Id],prone.Slot);
                lens.orthographicSize=8;
                Frame(prone.Position,0);
                Check((bank-marker).sqrMagnitude<1e-6f && (figure.position-bank).sqrMagnitude<1e-6f,
                    "a stationary figure changed floors at the edge of the boards");

                // Keep the same rendered bank through a fall, a pause and aid in overview.
                lens.orthographicSize=50;
                Frame(prone.Position,0);
                prone.Health=Condition.Unable;
                Frame(prone.Position,.42f);
                // The overview muzzle follows the instance matrix, including the bank tilt.
                var bankShot=new Shot(default,default,game.Viewer,game.Ticks+1,false,true,Weapon.Rifle,
                    Strike.Ground,prone.Team.Id,slot:prone.Slot);
                var departure=view.LaunchPoint(bankShot);
                view.LaunchPoint(bankShot,null,out var beforeTip);
                Frame(prone.Position,0);
                view.LaunchPoint(bankShot,null,out var afterTip);
                Check(beforeTip!=Vector3.zero && (beforeTip-afterTip).sqrMagnitude<1e-6f,
                    "a paused casualty changed its tilt on the bank");
                Check(!Drawn(figure) && (view.Member(game.Groups[prone.Team.Id],prone.Slot)-bank).sqrMagnitude<1e-6f,
                    "a downed figure missed the overview floor at the edge of the boards");
                prone.ReceiveAid(1);
                Frame(prone.Position,.48f);
                lens.orthographicSize=8;
                Frame(prone.Position,0);
                Check(prone.Health==Condition.Injured && Drawn(figure) && (figure.position-bank).sqrMagnitude<1e-6f,
                    "recovery changed floors on the return from overview");

                // A later report can clear the push before the close rig sees the fall.
                lens.orthographicSize=50;
                prone.Stance=Stance.Stand;
                prone.Duty=Duty.Waiting;
                Frame(prone.Position,.9f);
                var liveDeparture=view.LaunchPoint(bankShot,null,out var standingTip);
                Check(departure==beforeTip && view.LaunchPoint(bankShot)==departure &&
                    liveDeparture==departure && standingTip!=beforeTip,
                    "a frozen departure moved or held the live muzzle through recovery");
                var nextShot=new Shot(default,default,game.Viewer,bankShot.Tick+Shot.RetentionTicks+1,false,true,
                    Weapon.Rifle,Strike.Ground,prone.Team.Id,slot:prone.Slot);
                Check(view.LaunchPoint(nextShot)==standingTip,"a reused history slot kept the old muzzle");
                prone.Health=Condition.Unable;
                prone.ImpactDirection=prone.Facing;
                Frame(prone.Position,.6f);
                prone.Health=Condition.Dead;
                prone.ImpactDirection=Vector2.zero;
                Frame(prone.Position,0);
                lens.orthographicSize=8;
                Frame(prone.Position,0);
                Check(Drawn(figure) && animation["Prone"].weight>.99f &&
                    Vector2.Dot((head.position-hip.position).Ground(),prone.Facing)>0,
                    "returning from overview reversed a settled fall");

                // A friendly pickup can start after both rigs have left the close view.
                var friend=prone.Team.People[1];
                var section=game.Groups[friend.Team.Id];
                var medic=people.Find(p=>p.Team.Side>0 && p.Team.Role==Role.Medic);
                var pickup=center+Vector2.down*6;
                game.Map.Excavate(pickup-Vector2.up*3,pickup+Vector2.up*3);
                friend.Position=friend.Previous=pickup;
                friend.Health=Condition.Unable;
                medic.Position=medic.Previous=pickup+Vector2.right;
                Frame(pickup);
                var passenger=BodyAt(view.Member(section,friend.Slot));
                var porter=BodyAt(view.Member(game.Groups[medic.Team.Id],medic.Slot));
                var seatBone=Array.Find(passenger.GetComponentsInChildren<Transform>(),t=>t.name=="Hips");
                var supportBone=Array.Find(porter.GetComponentsInChildren<Transform>(),t=>t.name=="Passenger");
                lens.orthographicSize=50;
                Frame(pickup,.6f);
                Check(!Drawn(passenger) && !Drawn(porter),"idle rigs stayed active in overview");
                Carry(friend,medic,pickup,medic.Position);
                Frame(pickup,.29f);
                float lifting=seatBone.position.y;
                float liftMarker=view.Member(section,friend.Slot).y;
                Frame(pickup,.29f);
                var shoulder=seatBone.position;
                Check(Drawn(passenger) && Drawn(porter) && lifting<shoulder.y &&
                    (shoulder-supportBone.position).sqrMagnitude<.10f && supportBone.localScale.sqrMagnitude<.001f,
                    "overview skipped the lift or lost the patient");
                var carriedMarker=view.Member(section,friend.Slot);
                Check(passenger.position.y<liftMarker && liftMarker<carriedMarker.y &&
                    Mathf.Abs(carriedMarker.y-porter.position.y)<.001f,"the marker stayed on the trench floor during pickup");
                Check(view.LocateMember(section,friend.Slot)==carriedMarker.Ground() && carriedMarker.Ground()!=pickup,
                    "the member card located the trailing patient instead of the visible carry");
                lens.orthographicSize=21;
                Frame(pickup,0);
                Check((seatBone.position-shoulder).sqrMagnitude<.000004f,"paused zoom moved the passenger");

                // Both exchanges happen between frames, with no grounded pose in between.
                var relief=people.Find(p=>p.Team.Side>0 && p.Team.Role==Role.Guard);
                Check(medic.Accept(game.Map,medic.Position,medic.LastOrder+1),"medic could not hand over");
                Carry(friend,relief,pickup,pickup+Vector2.left);
                Frame(pickup,0);
                Check((seatBone.position-shoulder).sqrMagnitude<.000004f && view.Member(section,friend.Slot)==carriedMarker,
                    "changing helpers moved the paused passenger or marker");
                Frame(pickup,.29f);
                var between=seatBone.position;
                var passing=view.Member(section,friend.Slot);
                Check(Drawn(passenger) && between.y>lifting && Mathf.Abs(between.x-pickup.x)<.5f &&
                    passing.y>liftMarker && Mathf.Abs(passing.x-pickup.x)<.5f &&
                    view.LocateMember(section,friend.Slot)==passing.Ground(),"handoff skipped the crossing or lost the marker");
                Check(relief.Accept(game.Map,relief.Position,relief.LastOrder+1),"relief could not hand back");
                Carry(friend,medic,pickup,medic.Position);
                Frame(pickup,0);
                Check((seatBone.position-between).sqrMagnitude<.000004f && view.Member(section,friend.Slot)==passing,
                    "reversing the handoff jumped to the medic");
                Frame(pickup,.58f);
                carriedMarker=view.Member(section,friend.Slot);
                Check((seatBone.position-supportBone.position).sqrMagnitude<.10f &&
                    Mathf.Abs(carriedMarker.y-porter.position.y)<.001f,"handoff did not settle on the returning medic");

                lens.orthographicSize=50;
                medic.Dragging=true;
                Frame(pickup,.24f);
                float lowering=view.Member(section,friend.Slot).y;
                Frame(pickup,.24f);
                Check(lowering<carriedMarker.y && lowering>passenger.position.y &&
                    view.Member(section,friend.Slot)==passenger.position,"the marker skipped set-down onto the trench floor");
                Check(Drawn(passenger) && Drawn(porter) && seatBone.position.y<lifting,
                    "overview lost the patient while lowering into a drag");
                Check(medic.Accept(game.Map,medic.Position,medic.LastOrder+1) && friend.Helper==null,
                    "halt did not release the overview pair");
                Frame(pickup,0);
                Check(!Drawn(passenger) && !Drawn(porter) && view.Member(section,friend.Slot).Ground()==pickup &&
                    view.LocateMember(section,friend.Slot)==pickup,
                    "release left an active rig or a marker on the helper");

                lens.orthographicSize=8;
                var aidAt=new Vector2(145,240);
                var aidTeam=game.StageCheck(1,Role.Line,aidAt);
                var aide=aidTeam.People[0];
                var wounded=aidTeam.People[1];
                aide.Position=aide.Previous=aidAt;
                wounded.Health=Condition.Injured;
                wounded.Position=wounded.Previous=aidAt+Vector2.up*4;
                aide.Assist(game.Map,wounded);
                Frame(aidAt);
                var treatment=BodyAt(view.Member(game.Groups[aidTeam.Id],0)).GetComponentInChildren<Animation>()["Help"];
                var patientBones=BodyAt(view.Member(game.Groups[aidTeam.Id],1)).GetComponentsInChildren<Transform>();
                var guardHand=Array.Find(patientBones,b=>b.name=="HandL");
                var patientGun=Array.Find(patientBones,b=>b.name=="Prop");
                var guarding=FieldView.GripPoint(patientGun,guardHand);
                Check(new PersonReport(aide,0).Approaching && !treatment.enabled,
                    "stationary helper started treatment before reaching the patient");
                wounded.ShotFacing=wounded.Facing;
                wounded.FireUntil=game.Ticks+Person.FireGestureTicks;
                Frame(aidAt,.35f);
                var firingGrip=FieldView.GripPoint(patientGun,guardHand);
                Check((guarding-firingGrip).sqrMagnitude>.01f && Vector2.Dot(-patientGun.forward.Ground(),wounded.Facing)>.95f,
                    "wounded rifleman kept guarding instead of aiming");
                wounded.FireUntil=game.Ticks;
                wounded.Position=wounded.Previous=aidAt+Vector2.up*.5f;
                aide.Step(game.Map,1);
                for (int i=0;i<16;i++) Frame(aidAt,.05f);
                Check(!new PersonReport(aide,1).Approaching && wounded.Aid>0 && treatment.weight>.99f,"field aid lacked the treatment pose");
                wounded.ReceiveAid(1);
                for (int i=0;i<16;i++) Frame(aidAt,.05f);
                Check(!aide.Helping && !treatment.enabled &&
                    (firingGrip-FieldView.GripPoint(patientGun,guardHand)).sqrMagnitude<.0025f,
                    "treatment continued or the support hand did not return to the rifle");

                var walker=aidTeam.People[2];
                walker.Position=walker.Previous=aidAt+Vector2.right*5;
                walker.Health=Condition.Injured;
                Check(walker.Accept(game.Map,walker.Position+Vector2.up*20,1),"injured march refused");
                int walkTick=1;
                void Stride()
                {
                    walker.Previous=walker.Position;
                    walker.Step(game.Map,++walkTick);
                    Frame(walker.Position,Skirmish.Step);
                }
                for (int i=0;i<20;i++) Stride();
                var gait=BodyAt(view.Member(game.Groups[aidTeam.Id],walker.Slot)).GetComponentInChildren<Animation>();
                bool Playing(string clip) => gait[clip].enabled && gait[clip].weight>.99f;
                Check(Playing("Limp") && !walker.Running &&
                    FieldHud.Status(new PersonReport(walker,walkTick))=="Limping","wounded march missed the upright limp");
                aidTeam.OrderedStance=Stance.Crouch;
                for (int i=0;i<16;i++) Stride();
                Check(Playing("CrouchWalk"),"limp overrode a low move");
                aidTeam.OrderedStance=Stance.Prone;
                Stride();
                Check(walker.Stance==Stance.Prone,"limp overrode a crawl");
                aidTeam.OrderedStance=null;
                for (int i=0;i<24;i++) Stride();
                Check(Playing("Limp"),"limp did not return after clearing the stance order");
                var crossing=walker.Position+Vector2.up*1.5f;
                game.Map.Excavate(crossing-Vector2.right*4,crossing+Vector2.right*4);
                for (int i=0;i<20 && !game.Map.Sheltered(walker.Position);i++) Stride();
                Check(walker.Sheltered && walker.Stance==Stance.Crouch,"wounded walker stood over the lip");
                walker.Suppress(walker.Position-Vector2.up*5,.08f,walkTick);
                for (int i=0;i<16;i++) Stride();
                Check(Playing("CrouchWalk") && FieldHud.Status(new PersonReport(walker,walkTick))=="Low move",
                    "wounded walker stayed upright under fire");

                // These two recruits span the authored height range (0.939 to 1.061).
                var watch=game.StageCheck(1,Role.Line,new Vector2(210,240));
                var target=game.StageCheck(-1,Role.Line,new Vector2(230,240)).Leader;
                int panes=view.GlassIndices(farm,false), upstairsPanes=view.GlassIndices(farm,true);
                var sentry=watch.Leader;
                sentry.Position=sentry.Previous=farm.Door;
                Check(sentry.Hold(game.Map,farm,1),"glazed window refused a sentry");
                for (int i=0;i<200 && !sentry.AtPost;i++) sentry.Step(game.Map,++entryTick);
                Frame(farm.Center);
                int opened=view.GlassIndices(farm,false);
                Frame(farm.Center,0);
                Check(sentry.AtPost && opened>0 && opened<panes && view.GlassIndices(farm,false)==opened &&
                    view.GlassIndices(farm,true)==upstairsPanes,"opening a sash removed a second pane or changed floors");
                sentry.ShotFacing=farm.Facing(sentry.Post);
                sentry.FireUntil=game.Ticks+Person.FireGestureTicks-1;
                Frame(farm.Center,.05f);
                sentry.Eject(game.Map,game.Ticks);

                // Reserve the surviving front sash after losing the right corner.
                // Skip the intervening frames, but walk the actual stairs.
                farm.BreakOrigin=farm.Port(7);
                farm.Integrity=.49f;
                const int sash=2;
                Check(farm.Available(sash) && farm.Holders[sash]==null,"lost the intact upstairs sash");
                farm.Holders[sash]=sentry;
                sentry.Health=Condition.Injured;
                sentry.Position=sentry.Previous=farm.Door;
                Check(sentry.Hold(game.Map,farm,2),"second farmhouse assignment refused");
                for (int i=0;i<350 && !sentry.AtPost;i++) sentry.Step(game.Map,++entryTick);
                Check(sentry.AtPost && sentry.Post==sash && sentry.Lift==Structure.Upstairs,"missed the surviving window");
                sentry.Previous=sentry.Position;
                sentry.Facing=farm.Facing(sash);
                sentry.Ducked=true;
                lens.orthographicSize=8;
                Frame(farm.Center,0);
                var windowRig=BodyAt(view.Member(game.Groups[watch.Id],sentry.Slot));
                Check(windowRig && Drawn(windowRig),"reassigned guard hidden");
                var jointsAtSash=windowRig.GetComponentsInChildren<Transform>();
                var carbine=Array.Find(jointsAtSash,t=>t.name=="Prop");
                var handL=Array.Find(jointsAtSash,t=>t.name=="HandL");
                var handR=Array.Find(jointsAtSash,t=>t.name=="HandR");
                var holdL=FieldView.GripPoint(carbine,handL);
                var holdR=FieldView.GripPoint(carbine,handR);
                Vector3 SashTip() => FieldView.PropTip(Role.Line,carbine);
                bool BothGrips() => (FieldView.GripPoint(carbine,handL)-holdL).sqrMagnitude<1e-5f &&
                    (FieldView.GripPoint(carbine,handR)-holdR).sqrMagnitude<1e-5f;
                var lowTip=SashTip();
                float deckY=game.Map.Natural(farm.Center)+farm.Floor+Structure.Upstairs;
                Check(Mathf.Abs(windowRig.position.y-deckY)<.01f &&
                    Vector2.Distance(windowRig.position.Ground(),farm.Post(sash))<.131f,"tuck displaced the guard");
                Check(lowTip.y>deckY && lowTip.y<deckY+.9f &&
                    Vector2.Dot(farm.Port(sash)-lowTip.Ground(),sentry.Facing)>.22f,"crouched muzzle crossed the wall");
                lens.orthographicSize=50;
                Frame(farm.Center,0);
                lens.orthographicSize=8;
                Frame(farm.Center,0);
                Check((SashTip()-lowTip).sqrMagnitude<1e-6f && BothGrips(),"paused zoom changed the tucked rifle");

                // Carry the grip past the right arm's reach while the left can still follow.
                var rigL=(arm:handL.parent.parent,elbow:handL.parent,hand:handL);
                var rigR=(arm:handR.parent.parent,elbow:handR.parent,hand:handR);
                var acrossSash=Vector3.ProjectOnPlane(rigL.arm.position-rigR.arm.position,Vector3.up).normalized;
                var graspL=carbine.TransformPoint(holdL);
                var graspR=carbine.TransformPoint(holdR);
                float ArmSpan(Transform elbow,Vector3 grip) =>
                    Vector3.Distance(elbow.parent.position,elbow.position)+Vector3.Distance(elbow.position,grip);
                var pull=rigR.arm.position+acrossSash*(ArmSpan(rigR.elbow,graspR)+.01f)-graspR;
                pull.y=0;
                Check(Vector3.Distance(rigL.arm.position,graspL+pull)<ArmSpan(rigL.elbow,graspL) &&
                    Vector3.Distance(rigR.arm.position,graspR+pull)>ArmSpan(rigR.elbow,graspR),"expected one arm beyond reach");
                var barrelAtSash=Vector3.ProjectOnPlane(-carbine.forward,Vector3.up);
                Check(!FieldView.FoldWeapon(carbine,rigL,rigR,holdL,(graspL+graspR)*.5f+pull,barrelAtSash,1) &&
                    BothGrips() && (SashTip()-lowTip).sqrMagnitude<1e-6f,"one failed reach moved the other hand");
                sentry.Ducked=false;
                sentry.Exposed=true;
                for (int frame=0;frame<16;frame++)
                {
                    Frame(farm.Center,.05f);
                    var tip=SashTip();
                    Check(tip.y>=deckY+.9f || Vector2.Dot(farm.Port(sash)-tip.Ground(),sentry.Facing)>0,
                        $"rifle passed through masonry while rising at frame {frame}");
                }
                var watchPose=game.FriendlyMotion(game.Groups[watch.Id],sentry.Slot,1);
                Check(watchPose.Exposed && !watchPose.Aiming && !watchPose.Firing,"sash watch required a target or shot");
                Check(Mathf.Abs(SashTip().y-deckY-farm.PortHeight(sash))<.08f,
                    $"watch muzzle at {SashTip().y-deckY:F3} m missed the {farm.PortHeight(sash):F3} m sash");
                Check(BothGrips(),$"failed to raise both hands to the sash for {sentry.MemberRole} {sentry.Key} "+
                    $"at scale {windowRig.localScale.x:F4}, left {holdL:F5} to {FieldView.GripPoint(carbine,handL):F5}, "+
                    $"right {holdR:F5} to {FieldView.GripPoint(carbine,handR):F5}");
                target.Position=sentry.Aperture+sentry.Facing*20;
                sentry.Acquire(target,game.Ticks);
                Frame(farm.Center,.25f);
                Check(BothGrips() && Mathf.Abs(SashTip().y-deckY-farm.PortHeight(sash))<.08f,
                    "wounded guard lost the grip before returning fire");
                var returnShot=game.StageShot(sentry,target);
                Frame(farm.Center,.05f);
                Check(returnShot.Weapon==Weapon.Rifle && BothGrips() && SashTip().y>deckY+.9f &&
                    Vector2.Dot(SashTip().Ground()-farm.Port(sash),sentry.Facing)>0,"return fire kept the rifle tucked");
                sentry.DuckForGrenade(game.Ticks,game.Ticks+10);
                for (int frame=0;frame<16;frame++) Frame(farm.Center,.05f);
                Check(BothGrips() && Vector2.Dot(farm.Port(sash)-SashTip().Ground(),sentry.Facing)>.22f,
                    "duck after firing lost the grip or crossed the wall");
                sentry.Eject(game.Map,game.Ticks);
                float watchZ=240;
                foreach (var model in new[]{"Barn","PostOffice","Bunker","MGNest","Outpost","Ruin"})
                {
                    var location=new Vector2(210,watchZ);
                    watchZ+=30;
                    if (model=="Outpost")
                        game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=location,End=location,Yaw=27 });
                    else game.Map.Structures.Add(new Structure(game.Structures.Count,model,model,
                        location,0,4,game.Map.Routes,game.Map.Yard));
                    var room=game.Map.Structures[^1];
                    var sentries=model switch
                    {
                        "PostOffice" => new[]{(2117,Role.Line),(2494,Role.Line),(2117,Role.Guard)},
                        "MGNest" => new[]{(2117,Role.Line),(2340,Role.AntiArmor),(2494,Role.Line)},
                        "Outpost" => new[]{(2494,Role.Line),(2117,Role.Line),(1740,Role.Drone)},
                        _ => new[]{(2117,Role.Line),(2494,Role.Line)}
                    };
                    foreach (var (key,role) in sentries)
                    {
                        if (room.CanAdapt) room.Fortification=0;
                        bool launcher=role==Role.AntiArmor;
                        var unit=role==Role.Line ? watch : game.StageCheck(1,role,room.Door);
                        var reports=game.Groups[unit.Id];
                        var guard=unit.People[0]=new Person("Lookout",unit,room.Door,key,0);
                        Check(guard.Hold(game.Map,room,1),"window order refused");
                        for (int tick=1;tick<=200 && !guard.AtPost;tick++) guard.Step(game.Map,tick);
                        Check(guard.AtPost && guard.Post==0 && room.Holders[0]==guard,"missing lookout");
                        guard.Previous=guard.Position;
                        guard.Facing=room.Facing(guard.Post);
                        var contact=launcher || model=="Outpost" ?
                            game.StageCheck(-1,launcher ? Role.IFV : Role.Line,room.Center+guard.Facing*20).Leader : target;
                        contact.Position=guard.Aperture+guard.Facing*20;
                        if (model=="Outpost")
                        {
                            contact.Facing=-guard.Facing;
                            contact.Stance=Stance.Stand;
                            Check(Mathf.Abs(game.Map.Natural(guard.Position)-game.Map.Natural(contact.Position))>.2f &&
                                new Look(guard,game.Ticks).Sees(game.Map,contact) &&
                                new Look(contact,game.Ticks).Sees(game.Map,guard),"sloping ring notch blocked sight");
                            guard.See(contact,game.Ticks);
                            guard.Cover(game.Ticks);
                        }
                        else guard.Acquire(contact,game.Ticks);
                        reports.People[0]=new PersonReport(guard,game.Ticks);
                        Frame(room.Center);
                        var lookout=BodyAt(view.Member(reports,0));
                        Check(lookout && Drawn(lookout),"lookout hidden");
                        var partsAtPost=lookout.GetComponentsInChildren<Transform>();
                        var rifle=Array.Find(partsAtPost,t=>t.name=="Prop");
                        var glove=Array.Find(partsAtPost,t=>t.name=="HandL");
                        var controller=rifle.Find("Controller");
                        var weapon=Array.Find(partsAtPost,t=>t.name=="Operator kit")?.GetComponent<SkinnedMeshRenderer>();
                        var feet=lookout.position;
                        void PostFrame()
                        {
                            Frame(room.Center,.05f);
                            if (!room.CanAdapt || room.IsRoof(guard.Post)) return;
                            float scale=lookout.localScale.y;
                            Check(Vector2.Distance(lookout.position.Ground(),room.Post(guard.Post))<.131f,
                                $"{model} moved off the firing post during a change of height");
                            foreach (var part in partsAtPost)
                            {
                                if (part.name is not ("ShinL" or "ShinR" or "FootL" or "FootR" or "ToeL" or "ToeR")) continue;
                                bool toe=part.name.StartsWith("Toe");
                                float radius=toe ? .064f : part.name.StartsWith("Shin") ? .118f : .105f;
                                var point=part.position+(toe ? part.up*(.08f*scale) : Vector3.zero);
                                Check(room.Contains(point.Ground(),-.218f-radius*scale),
                                    $"{model} {part.name} crossed the inside wall at {room.ToLocal(point.Ground())}");
                            }
                        }
                        float Muzzle() => FieldView.PropTip(role==Role.Drone ? Role.Line : role,rifle).y-feet.y;
                        void Equipped(bool armed)
                        {
                            if (role!=Role.Drone) return;
                            Check(weapon && controller && weapon.enabled==armed && !weapon.forceRenderingOff &&
                                (armed ? controller.localScale.x<.01f : controller.localScale==Vector3.one),
                                "operator rifle and controller failed to swap");
                        }
                        void Watching()
                        {
                            Equipped(true);
                            Check(guard.Exposed && guard.Target==null && lookout.position==feet &&
                                Mathf.Abs(Muzzle()-room.PortHeight(guard.Post))<.08f,
                                $"lookout {key} lost the notch without a target at {Muzzle():F3} m");
                        }
                        if (model=="Outpost")
                        {
                            Watching();
                            guard.Acquire(contact,game.Ticks);
                            for (int frame=0;frame<12;frame++) Frame(room.Center,.05f);
                        }
                        var grip=FieldView.GripPoint(rifle,glove);
                        void Aligned()
                        {
                            Equipped(true);
                            Check(Mathf.Abs(Muzzle()-room.PortHeight(guard.Post))<.08f && lookout.position==feet &&
                                (FieldView.GripPoint(rifle,glove)-grip).sqrMagnitude<1e-5f,
                                $"{model} lookout {key} lost the slit, feet or grip at {Muzzle():F3} m");
                            if (launcher)
                                Check(room.ToLocal(rifle.position.Ground()).x>.18f &&
                                    room.ToLocal(rifle.TransformPoint(grip).Ground()).x>.18f,
                                    "launcher hands crossed the fixed gun grips");
                        }
                        Aligned();
                        if (room.CanAdapt) room.Fortification=Structure.Fortified;
                        Frame(room.Center,.4f);
                        Aligned();
                        guard.FireUntil=game.Ticks+Person.FireGestureTicks;
                        Frame(room.Center,.05f);
                        Check(Muzzle()>room.PortHeight(guard.Post)-.08f && lookout.position==feet,
                            $"{model} shot dropped below the opening");
                        if (model=="Outpost")
                        {
                            var origin=room.PortOrigin(guard.Post);
                            float deck=game.Map.Natural(origin)+LandingSurface.Boards;
                            var muzzle=game.StageShot(guard,contact).Muzzle;
                            Check(game.Map.CutWeight(origin)>=Battlefield.TrenchFloor &&
                                Mathf.Abs(feet.y-deck)<.01f && Mathf.Abs(game.Map.SightBase(origin,room)-deck)<.01f &&
                                muzzle.Ground()==origin && Mathf.Abs(muzzle.y-(feet.y+Muzzle()))<.08f,
                                "guard or rifle missed the ring boards");
                        }
                        else if (room.CrewWork)
                        {
                            var shot=new Shot(feet,contact.Position.World(1),unit.Side,game.Ticks,true,true,
                                launcher ? Weapon.Launcher : guard.Gunner ? Weapon.Machinegun : Weapon.Rifle,
                                launcher ? Strike.Armor : Strike.Person,unit.Id,slot:0);
                            view.LaunchPoint(shot,null,out var tip);
                            var socket=model=="MGNest" && !launcher ? room.NestMuzzle : room.Port(guard.Post);
                            Check((tip-socket.World(feet.y+room.PortHeight(guard.Post))).sqrMagnitude<1e-6f,
                                $"{model} flash missed the crew's firing point");
                        }
                        guard.FireUntil=0;
                        if (model=="Outpost")
                        {
                            guard.DropContact(game.Ticks);
                            guard.Cover(game.Ticks);
                            for (int frame=0;frame<12;frame++) Frame(room.Center,.05f);
                            Watching();
                            if (role==Role.Drone)
                            {
                                var beforeZoom=FieldView.GripPoint(rifle,glove);
                                lens.orthographicSize=50;
                                Frame(room.Center,0);
                                Check(weapon.forceRenderingOff,"operator rifle doubled at overview");
                                lens.orthographicSize=8;
                                Frame(room.Center,0);
                                Watching();
                                Check((FieldView.GripPoint(rifle,glove)-beforeZoom).sqrMagnitude<1e-5f,
                                    "operator lost the foregrip on returning to the raised watch");
                            }
                        }
                        guard.Ducked=true;
                        for (int frame=0;frame<16;frame++) PostFrame();
                        Equipped(true);
                        Check(Muzzle()<room.PortHeight(guard.Post)-.08f,"duck left a rifle in the slit");
                        if (role==Role.Guard)
                        {
                            var trigger=Array.Find(partsAtPost,t=>t.name=="HandR");
                            var toss=lookout.GetComponentInChildren<Animation>()["Throw"];
                            bool GripsBack() => FieldView.GripPoint(rifle,trigger).sqrMagnitude<1e-5f &&
                                (FieldView.GripPoint(rifle,glove)-grip).sqrMagnitude<1e-5f;
                            var tucked=rifle.localRotation;
                            guard.Ducked=false;
                            guard.ShotFacing=guard.Facing;
                            guard.ThrowUntil=game.Ticks+Grenade.Flight;
                            Frame(room.Center,0);
                            Check(Quaternion.Angle(rifle.localRotation,tucked)<.2f,"paused throw unfolded the outgoing crouch");

                            // Go to overview just before release, with the gun in the left hand.
                            guard.ThrowUntil-=6;
                            Frame(room.Center,.2f);
                            var chest=rifle.parent;
                            var freeHand=chest.InverseTransformPoint(trigger.position);
                            var carriedGun=rifle.localRotation;
                            Check(toss.weight>.99f && FieldView.GripPoint(rifle,glove).sqrMagnitude<.0025f &&
                                FieldView.GripPoint(rifle,trigger).sqrMagnitude>.04f,"throw kept both hands on the gun");
                            lens.orthographicSize=50;
                            guard.ThrowUntil--;
                            Frame(room.Center,0);
                            Check(!Drawn(lookout),"overview retained the throwing rig");
                            guard.DuckForGrenade(game.Ticks,game.Ticks+10);
                            int lastFlinch=guard.FlinchTick;
                            guard.FlinchTick=game.Ticks-3;
                            lens.orthographicSize=8;
                            Frame(room.Center,0);
                            Check(Drawn(lookout) && guard.Ducked && toss.weight>.99f &&
                                Quaternion.Angle(rifle.localRotation,carriedGun)<.2f &&
                                (chest.InverseTransformPoint(trigger.position)-freeHand).sqrMagnitude<1e-6f,
                                "interrupted throw turned the free hand with the gun");
                            for (int frame=0;frame<6;frame++) Frame(room.Center,.05f);
                            var braced=chest.rotation;
                            Frame(room.Center,0);
                            Check(!toss.enabled && GripsBack() && Quaternion.Angle(braced,chest.rotation)<.2f &&
                                Mathf.Abs(Vector3.Dot(rifle.forward,guard.Facing.World(0)))<.01f,
                                "flinch failed to restore both grips behind the sill");
                            guard.FlinchTick=lastFlinch;
                            guard.Cover(game.Ticks+11);

                            // Advance the observed action faster than the view's return blend.
                            guard.Ducked=false;
                            guard.ThrowUntil=game.Ticks+Person.FireGestureTicks;
                            Frame(room.Center,.2f);
                            guard.DuckForGrenade(game.Ticks,game.Ticks);
                            Frame(room.Center,.05f);
                            Check(toss.weight>.5f,"expected an outgoing throw");
                            guard.Cover(game.Ticks+1);
                            guard.Acquire(contact,game.Ticks);
                            var volley=game.StageShot(guard,contact);
                            Frame(room.Center,0);
                            Check(volley.Weapon==Weapon.Machinegun && !toss.enabled && GripsBack() &&
                                Mathf.Abs(Muzzle()-room.PortHeight(guard.Post))<.08f,"new shot kept the throw pose");
                            float pitch=rifle.forward.y;
                            Frame(room.Center,.05f);
                            Check(GripsBack() && Mathf.Abs(rifle.forward.y-pitch)>.02f,"return shot lost recoil or grip");
                        }
                        guard.Ducked=false;
                        for (int frame=0;frame<16;frame++) PostFrame();
                        Equipped(true);
                        Check(Mathf.Abs(Muzzle()-room.PortHeight(guard.Post))<.08f &&
                            Vector3.Distance(lookout.position,feet)<.16f,"failed to return to the opening");
                        if (model=="MGNest")
                        {
                            Check(lookout.position.Ground()==room.Post(0) && guard.Gunner!=launcher,
                                "crew change or duck moved the centre operator");
                            Aligned();
                        }
                        if (model=="Outpost" && key==2494)
                        {
                            guard.ResolveInjury(game.Map,true,1,game.Ticks,Vector2.right);
                            Frame(room.Center);
                            Check(guard.Health==Condition.Unable && room.Holders[0]==guard,"wound released an occupied post");
                        }
                        if (role==Role.Drone)
                        {
                            guard.Acquire(contact,game.Ticks);
                            Frame(room.Center,.24f);
                            // The fixture advances poses on a fixed game clock. Give the three shots distinct expiries.
                            guard.FireUntil=game.Ticks+Person.FireGestureTicks-2;
                            Frame(room.Center,.05f);
                            guard.Eject(game.Map,game.Ticks);

                            // Walk straight into a second building without drawing the intervening frames.
                            var nextRoom=new Structure(game.Structures.Count,"Ruin","Second watch",
                                guard.Position-Structure.RearDoor(Vector2.zero,90,4),90,4,game.Map.Routes,game.Map.Yard);
                            game.Map.Structures.Add(nextRoom);
                            Check(guard.Hold(game.Map,nextRoom,2),"second watch refused");
                            for (int tick=1;tick<=200 && !guard.AtPost;tick++) guard.Step(game.Map,tick);
                            Check(guard.AtPost && guard.Building==nextRoom,"second watch never reached its post");
                            guard.Previous=guard.Position;
                            guard.Facing=nextRoom.Facing(guard.Post);
                            guard.Cover(game.Ticks);
                            Frame(nextRoom.Center,0);
                            Equipped(true);
                            Check(guard.Exposed && !game.FriendlyMotion(reports,0,1).Aiming &&
                                Vector2.Dot(-lookout.forward.Ground(),guard.Facing)>.99f &&
                                Mathf.Abs(FieldView.PropTip(Role.Line,rifle).y-lookout.position.y-nextRoom.PortHeight(guard.Post))<.08f,
                                "paused arrival retained the old bearing or lowered the new watch");

                            contact=game.StageCheck(-1,Role.Line,guard.Aperture+guard.Facing*20).Leader;
                            guard.Acquire(contact,game.Ticks);
                            Frame(nextRoom.Center,.24f);
                            var newShot=game.StageShot(guard,contact);
                            Frame(nextRoom.Center,.05f);
                            Equipped(true);
                            float recoil=rifle.forward.y;
                            Frame(nextRoom.Center,.25f);
                            Check(newShot.Weapon==Weapon.Rifle && game.FriendlyMotion(reports,0,1).Firing &&
                                Mathf.Abs(rifle.forward.y-recoil)>.02f,"second watch lost its own shot");
                            guard.FireUntil=game.Ticks+Person.FireGestureTicks-1;
                        }
                        bool exitThrow=model=="PostOffice" && role==Role.Line;
                        if (exitThrow)
                        {
                            guard.ShotFacing=guard.Facing;
                            guard.ThrowUntil=game.Ticks+Grenade.Flight-6;
                            Frame(room.Center,.15f);
                            Check(lookout.GetComponentInChildren<Animation>()["Throw"].weight>.99f,"missing window windup");
                            lens.orthographicSize=50;
                        }
                        guard.Eject(game.Map,game.Ticks);
                        if (exitThrow)
                        {
                            // Show the interrupted windup's next sample only in overview.
                            guard.ThrowUntil=game.Ticks;
                            Frame(guard.Position,0);
                            var afterExit=game.FriendlyMotion(reports,0,1);
                            Check(!Drawn(lookout) && !afterExit.Indoors && !afterExit.Throwing,"thrower stayed at the window");
                            bool shoot=key==2117;
                            var sight=shoot ? Vector2.Perpendicular(afterExit.DisplayFacing) : afterExit.DisplayFacing;
                            contact.Position=guard.Position+sight*16;
                            guard.Acquire(contact,game.Ticks);
                            var trigger=Array.Find(partsAtPost,t=>t.name=="HandR");
                            void CheckAim(bool firing)
                            {
                                var shown=game.FriendlyMotion(reports,0,1);
                                Check(Drawn(lookout) && shown.Aiming && shown.Firing==firing &&
                                    !lookout.GetComponentInChildren<Animation>()["Throw"].enabled &&
                                    Vector2.Dot(-rifle.forward.Ground(),sight)>.98f &&
                                    FieldView.GripPoint(rifle,trigger).sqrMagnitude<1e-5f &&
                                    (FieldView.GripPoint(rifle,glove)-grip).sqrMagnitude<1e-5f,
                                    "paused return kept the throw, old bearing or open grip");
                            }
                            void CheckReturn(bool firing)
                            {
                                Frame(guard.Position,.01f);
                                lens.orthographicSize=8;
                                Frame(guard.Position,0);
                                CheckAim(firing);
                                float pitch=rifle.forward.y;
                                Frame(guard.Position,.05f);
                                float change=Mathf.Abs(rifle.forward.y-pitch);
                                Check(firing ? change>.02f : change<.01f,"ejected guard lost or invented recoil");
                                CheckAim(firing);
                                var heldKick=rifle.rotation;
                                lens.orthographicSize=50;
                                Frame(guard.Position,0);
                                lens.orthographicSize=8;
                                Frame(guard.Position,0);
                                CheckAim(firing);
                                Check(Quaternion.Angle(rifle.rotation,heldKick)<.2f,"paused zoom restarted recoil");
                            }
                            // Give successive rounds distinct gesture expiries on the fixed simulation clock.
                            void FireRound(int intervalsAgo)
                            {
                                game.StageShot(guard,contact);
                                guard.FireUntil-=intervalsAgo*Person.BurstInterval;
                            }
                            if (shoot) FireRound(2);
                            CheckReturn(shoot);
                            if (shoot)
                            {
                                // The latest round turns toward a new bearing before the next close view.
                                lens.orthographicSize=50;
                                float interval=Person.BurstInterval*Skirmish.Step;
                                Frame(guard.Position,interval);
                                FireRound(1);
                                Frame(guard.Position,interval-Skirmish.Step);
                                guard.Facing=sight;
                                sight=afterExit.DisplayFacing;
                                guard.TurnOnFoot(sight);
                                contact.Position=guard.Position+sight*16;
                                guard.Acquire(contact,game.Ticks);
                                Frame(guard.Position,Skirmish.Step);
                                FireRound(0);
                                CheckReturn(true);

                                // Leave at peak recoil and let an entire burst expire unseen.
                                lens.orthographicSize=50;
                                FireRound(1);
                                Frame(guard.Position,interval);
                                FireRound(0);
                                Frame(guard.Position,Person.FireGestureTicks*Skirmish.Step);
                                guard.FireUntil=game.Ticks;
                                CheckReturn(false);
                            }
                        }
                        if (role==Role.Drone)
                        {
                            var dropSpot=guard.Position;
                            Frame(dropSpot,0);
                            Equipped(false);
                            Check(new Motion(guard,1,game.Ticks).Firing && !game.FriendlyMotion(reports,0,1).Aiming &&
                                !new VisibleEnemy(guard,1,game.Ticks).Motion.Aiming,
                                "ejection changed the physical shot or replayed its pose outside");

                            lens.orthographicSize=50;
                            Frame(dropSpot,0);
                            var round=game.StageShot(guard,contact.Team.People[1]);
                            lens.orthographicSize=8;
                            Frame(dropSpot,.05f);
                            Equipped(true);
                            float kick=rifle.forward.y;
                            Check(round.Weapon==Weapon.Rifle && game.FriendlyMotion(reports,0,1).Firing &&
                                new VisibleEnemy(guard,1,game.Ticks).Motion.Firing,"new outdoor shot lost the operator rifle");
                            Frame(dropSpot,.25f);
                            Check(Mathf.Abs(rifle.forward.y-kick)>.02f,"new outdoor shot lost its recoil");

                            guard.Accept(game.Map,dropSpot,guard.LastOrder+1);
                            var partner=unit.People[1];
                            partner.Health=Condition.Injured;
                            partner.Position=partner.Previous=dropSpot+guard.Facing*.45f;
                            guard.Assist(game.Map,partner,tick:game.Ticks);
                            Check(guard.Duty==Duty.Assisting && !guard.Helping,"field aid skipped the approach");
                            Frame(dropSpot,.05f);
                            guard.Step(game.Map,game.Ticks+1);
                            Frame(dropSpot,.05f);
                            Equipped(false);
                            for (int frame=1;frame<16;frame++) Frame(dropSpot,.05f);
                            lens.orthographicSize=50;
                            Frame(dropSpot,0);
                            lens.orthographicSize=8;
                            Frame(dropSpot,0);
                            Check(guard.Helping && lookout.GetComponentInChildren<Animation>()["Help"].weight>.99f,
                                "operator kept aiming while tending a casualty");
                            Equipped(false);
                        }
                        Frame(farm.Center);
                    }
                }

                // Advance sight samples without advancing Unity's frame or the fade clock.
                var tank=people.Find(p=>p.Team.Side<0 && p.Team.Role==Role.Tank);
                tank.Team.Isolated=false;
                view.RevealEnemies=false;
                game.AdvancePoseClock();
                Frame(tank.Position,0);
                var armor=tank.Position.World(1);
                var source=armor+Vector3.forward*20;
                Shot Cannon(int tick) => new Shot(armor,source,-1,tick,false,true,Weapon.Cannon,Strike.Ground,tank.Key);
                var outgoing=Cannon(game.Ticks);
                var incoming=new Shot(source,armor,1,game.Ticks,true,true,Weapon.Cannon,Strike.Armor,
                    struckVehicle:tank.Key,path:new ShotPath { Contact=tank,Normal=Vector3.forward });
                var tankRig=view.ShotRig(outgoing);
                var tankTip=view.LaunchPoint(outgoing);
                Check(tankRig!=null && tankTip!=outgoing.Muzzle &&
                    view.HullContact(incoming,source,out var hitPoint,out var tankNormal)==tankRig &&
                    hitPoint==incoming.Impact && tankNormal==incoming.ImpactNormal,"missing observed tank or shifted impact");

                tank.NextLook=game.Ticks+2;
                game.AdvancePoseClock();
                Frame(tank.Position,0);
                var later=Cannon(game.Ticks);
                Check(!view.InSight.Contains(tank.Key) && view.DisplayedAlpha(tank.Key,out _)>0 &&
                    view.ShotRig(outgoing)==null && view.LaunchPoint(outgoing)==tankTip &&
                    view.LaunchPoint(later)==later.Muzzle && !tankRig.HasLaunch(later.Tick) &&
                    view.HullContact(incoming,source,out hitPoint,out _)==null && hitPoint==incoming.Impact,
                    "held tank supplied a live pose or lost a witnessed flight");

                game.AdvancePoseClock();
                Frame(tank.Position,0);
                Check(view.ShotRig(outgoing)==tankRig && view.LaunchPoint(outgoing)==tankTip &&
                    view.HullContact(incoming,source,out _,out _)==tankRig,"tank did not return on the next sight pass");

                // Keep the last witnessed kick while hidden, never replay it or an unseen round.
                var shooter=game.StageCheck(-1,Role.Line,center+Vector2.right*40).Leader;
                var spot=shooter.Previous=shooter.Position;
                var witness=game.StageCheck(1,Role.Tank,spot+Vector2.left*16).Leader;
                var observers=new List<Section>();
                foreach (var team in game.Teams(1)) if (!team.Isolated) observers.Add(team);
                void Observe(bool seeing)
                {
                    foreach (var team in observers) team.Isolated=!seeing;
                    game.AdvancePoseClock();
                }
                lens.orthographicSize=8;
                view.RevealEnemies=false;
                Observe(true);
                Check(game.StageShot(shooter,witness).Seen,"missing witnessed rifle shot");
                Frame(spot,0);
                Check(view.DisplayedAlpha(shooter.Key,out var seenAt)>0,"missing rifleman");
                var rifleParts=BodyAt(seenAt).GetComponentsInChildren<Transform>();
                var gun=Array.Find(rifleParts,t=>t.name=="Prop");
                float level=gun.forward.y;
                Frame(spot,.05f);
                var peak=gun.rotation;
                Check(Mathf.Abs(gun.forward.y-level)>.02f,"witnessed shot lost recoil");
                Observe(false);
                Frame(spot,.25f);
                Check(!view.InSight.Contains(shooter.Key) && Quaternion.Angle(gun.rotation,peak)<.2f,
                    "lost contact changed the last witnessed pose");
                Observe(true);
                Frame(spot,0);
                Check(view.InSight.Contains(shooter.Key),"rifleman did not reappear");
                Check(Mathf.Abs(gun.forward.y-level)<.01f,
                    $"reacquired rifle {shooter.Key} missed its resting pitch, forward.y {level:F5} to {gun.forward.y:F5}");
                Observe(false);
                witness.Position=witness.Previous=spot+Vector2.up*16;
                Check(!game.StageShot(shooter,witness).Seen,"hidden round had a witness");
                lens.orthographicSize=50;
                Frame(spot,.05f);
                Observe(true);
                lens.orthographicSize=8;
                foreach (float dt in new[]{0f,.05f})
                {
                    Frame(spot,dt);
                    Check(view.InSight.Contains(shooter.Key) && Mathf.Abs(gun.forward.y-level)<.01f &&
                        Vector2.Dot(-gun.forward.Ground(),shooter.Facing)>.98f,
                        $"hidden round gave away recoil or bearing at {dt:F2} s, forward {gun.forward:F5}");
                }
                Observe(true);
                var fresh=game.StageShot(shooter,witness);
                Check(fresh.Seen && Vector2.Dot(shooter.ShotFacing,Vector2.up)>.98f,"missing witnessed return fire to the north");
                Frame(spot,0);
                level=gun.forward.y;
                Frame(spot,.05f);
                Check(Vector2.Dot(-gun.forward.Ground(),(fresh.Impact-fresh.Muzzle).Ground().normalized)>.98f &&
                    Mathf.Abs(gun.forward.y-level)>.02f,
                    "fresh return fire lost the new bearing or recoil");

                // Keep the rifleman on screen. A paused first sight would bypass the turn and reach blends.
                var supportHand=Array.Find(rifleParts,t=>t.name=="HandL");
                var triggerHand=Array.Find(rifleParts,t=>t.name=="HandR");
                var supportGrip=FieldView.GripPoint(gun,supportHand);
                for (int i=0;i<Person.BurstInterval;i++) game.AdvancePoseClock();
                witness.Position=witness.Previous=spot+Vector2.down*16;
                shooter.Stance=Stance.Crouch;
                var reverse=game.StageShot(shooter,witness);
                var lane=(reverse.Impact-reverse.Muzzle).Ground().normalized;
                Check(reverse.Seen && Vector2.Dot(-gun.forward.Ground(),lane)<-.9f,"missing witnessed reversal");
                Frame(spot);
                var frozen=view.LaunchPoint(reverse);
                for (int i=0;i<2;i++)
                {
                    if (i!=0) { game.AdvancePoseClock(); Frame(spot,Skirmish.Step); }
                    Check(Vector2.Dot(-gun.forward.Ground(),lane)>.99f &&
                        (FieldView.GripPoint(gun,supportHand)-supportGrip).sqrMagnitude<1e-5f &&
                        FieldView.GripPoint(gun,triggerHand).sqrMagnitude<1e-5f &&
                        view.LaunchPoint(reverse,null,out var flash)==frozen && Vector2.Dot(flash.Ground()-spot,lane)>.4f,
                        $"rifle, grips or flash missed the reversed shot at frame {i}");
                }
                var barrel=FieldView.PropTip(Role.Line,gun);
                var lowLine=barrel-Vector3.up*.2f-lane.World(0)*.3f;
                Shot AnchoredRifle(float distance) => new Shot(lowLine,lowLine+lane.World(0)*distance,
                    reverse.Side,reverse.Tick,false,true,Weapon.Rifle,Strike.Wall,reverse.Shooter,
                    slot:reverse.Slot,path:new ShotPath { Anchored=true });
                var anchored=AnchoredRifle(12);
                Check(view.LaunchPoint(anchored,null,out var anchoredFlash)==view.LaunchPoint(anchored) &&
                    anchoredFlash==barrel && view.LaunchPoint(anchored)!=barrel,
                    "distant cover pulled a clear flash off the recoiling rifle or moved its tracer");
                view.LaunchPoint(AnchoredRifle(.1f),null,out var earlyWall);
                Check(earlyWall==lowLine,"a flash reached beyond a point-blank obstruction");

                // Two crews in the same view exchange which tube is laid during a paused zoom.
                var battery=center+Vector2.down*40;
                var crews=new[]{game.StageCheck(1,Role.Mortar,battery+Vector2.left*4),
                    game.StageCheck(-1,Role.Mortar,battery+Vector2.right*4)};
                view.RevealEnemies=true;
                void CheckPacks(Section laid)
                {
                    game.AllEmplacements.Clear();
                    foreach (var crew in crews)
                    {
                        crew.Baseplate=crew.Leader.Position+Vector2.up;
                        crew.Lay=Vector2.up;
                        game.AllEmplacements.Add(new Emplacement(crew,0,crew==laid));
                    }
                    Frame(battery,0);
                    foreach (var crew in crews)
                    foreach (var p in crew.People)
                    {
                        Vector3 at;
                        if (crew.Side==game.Viewer) at=view.Member(game.Groups[crew.Id],p.Slot);
                        else Check(view.DisplayedAlpha(p.Key,out at)>0,"missing mortar contact");
                        var issued=new FieldView.Individual(p.Key,p.Kit);
                        var skins=BodyAt(at).GetComponentsInChildren<SkinnedMeshRenderer>(true);
                        Check(skins.Length==2,"missing mortar skin");
                        foreach (var skin in skins)
                        {
                            float Weight(string name) => skin.GetBlendShapeWeight(FieldView.Individual.Shape(skin.sharedMesh,name));
                            int pack=0;
                            for (int i=1;i<=5;i++)
                            {
                                float weight=Weight("Pack"+i);
                                if (weight==0) continue;
                                Check(pack==0 && weight==100,"overlapping or partial mortar packs");
                                pack=i;
                            }
                            Check(crew==laid && p.Slot<2 ? pack is 2 or 5 : pack==issued.Pack,
                                $"{skin.name} wrong mortar pack {pack} on slot {p.Slot}");
                            Check(issued.Item==Special.None || Weight("Special"+(int)issued.Item)==100,"lost personal kit");
                        }
                    }
                }
                CheckPacks(crews[0]);
                lens.orthographicSize=50;
                Frame(battery,0);
                lens.orthographicSize=8;
                CheckPacks(crews[1]);
                CheckPacks(null);

                // Follow the actual skinned hips through impulse, pause, contact
                // and release. The simulation root reaches its goal much earlier.
                var blastLane=new Vector2(166,230);
                var pair=game.StageCheck(1,Role.Line,blastLane).People;
                for (int i=0;i<pair.Length;i++)
                    pair[i].Previous=pair[i].Position=blastLane+Vector2.up*(i*3);
                Frame(blastLane);
                var tossed=pair[0];
                var mobile=pair[1];
                Transform Seat(Person p) => Array.Find(BodyAt(view.Member(game.Groups[p.Team.Id],p.Slot))
                    .GetComponentsInChildren<Transform>(),b=>b.name=="Hips");
                var bodySeat=Seat(tossed);
                var liveSeat=Seat(mobile);
                var beforeHit=bodySeat.position;
                var beforePush=liveSeat.position;
                tossed.ResolveInjury(game.Map,true,0,game.Ticks,Vector2.left,blast:true);
                tossed.KnockDown(game.Map,Vector2.left,1,game.Ticks);
                mobile.KnockDown(game.Map,Vector2.left,.75f,game.Ticks);
                for (int i=0;i<36;i++)
                {
                    mobile.Previous=mobile.Position;
                    if (game.Ticks<mobile.DiveUntil) mobile.Step(game.Map,game.Ticks);
                    else mobile.Stance=Stance.Stand;
                    Frame(blastLane,Skirmish.Step);
                    if (i==3)
                    {
                        var apex=bodySeat.position;
                        Check(apex.y>beforeHit.y+.24f && apex.x<beforeHit.x-.1f && liveSeat.position.y>beforePush.y+.04f,
                            "blast dropped a standing casualty or survivor in place");
                        lens.orthographicSize=50;
                        Frame(blastLane,0);
                        lens.orthographicSize=8;
                        Frame(blastLane,0);
                        Check((bodySeat.position-apex).sqrMagnitude<1e-7f,"paused zoom advanced the blast");
                    }
                    game.AdvancePoseClock();
                }
                Check(bodySeat.position.x<beforeHit.x-.65f && bodySeat.position.y<beforeHit.y-.35f &&
                    liveSeat.position.y>beforePush.y-.15f && (liveSeat.position.Ground()-mobile.Position).sqrMagnitude<.08f,
                    "blast slid back, failed to settle or left the survivor down");

                // A first round can depart only one tick after acquisition.
                var quick=pair[2];
                var pit=quick.Position;
                quick.Facing=quick.PreviousFacing=Vector2.left;
                quick.Stance=Stance.Stand;
                target.Position=target.Previous=pit+quick.Facing*9;
                Frame(pit,.4f);
                var stock=Array.Find(BodyAt(view.Member(game.Groups[quick.Team.Id],quick.Slot))
                    .GetComponentsInChildren<Transform>(),b=>b.name=="Prop");
                quick.Acquire(target,game.Ticks);
                Frame(pit,Skirmish.Step);
                game.AdvancePoseClock();
                int rounds=quick.Ammo;
                Check(quick.SpendRound(),"first round unavailable");
                var early=game.StageShot(quick,target);
                Frame(pit,1f/60);
                var departing=view.LaunchPoint(early);
                float readyHeight=stock.position.y;
                Check(early.Tick==game.Ticks && quick.Ammo==rounds-1 &&
                    Vector2.Dot(-stock.forward.Ground(),(early.Impact-early.Muzzle).Ground().normalized)>.98f,
                    "partial raise missed the departing shot");
                for (int i=0;i<5;i++) { game.AdvancePoseClock(); Frame(pit,Skirmish.Step); }
                Check(stock.position.y>readyHeight+.04f && view.LaunchPoint(early)==departing,
                    "first round snapped to full height or the rising stock moved a fired round");

                // Cross the bank in both directions, including the moment the
                // leading leg reaches down while the rear boot still has load.
                var climber=pair[3];
                var lip=blastLane+Vector2.right*17;
                game.Map.Excavate(lip-Vector2.up*4,lip+Vector2.up*4);
                climber.Previous=climber.Position=lip-Vector2.right*2.8f;
                climber.Duty=Duty.Moving;
                climber.Stance=Stance.Stand;
                Frame(lip);
                var legs=BodyAt(view.Member(game.Groups[climber.Team.Id],climber.Slot)).GetComponentsInChildren<Transform>();
                var boots=Array.FindAll(legs,t=>t.name is "FootL" or "FootR");
                Check(boots.Length==2,"missing bank traversal boots");
                foreach (int sign in new[]{1,-1})
                {
                    climber.Facing=climber.PreviousFacing=Vector2.right*sign;
                    int flexed=0;
                    for (int i=0;i<80;i++)
                    {
                        game.AdvancePoseClock();
                        climber.Previous=climber.Position;
                        climber.Position+=climber.Facing*.07f;
                        Frame(lip,Skirmish.Step);
                        float weight=game.Map.CutWeight(climber.Position);
                        if (weight is <.945f or >Battlefield.TrenchFloor) continue;
                        foreach (var boot in boots)
                        {
                            var shin=boot.parent;
                            if (Vector2.Dot(boot.position.Ground()-climber.Position,climber.Facing)>0 &&
                                Vector3.Angle(shin.position-shin.parent.position,boot.position-shin.position)>6) flexed++;
                        }
                    }
                    Check(flexed>=2,"leading knee stayed locked across the trench lip");
                }
            }
            finally
            {
                try
                {
                    RenderSettings.sun=sun;
                    foreach (var (name,texture) in textures) Shader.SetGlobalTexture(name,texture ? texture : null);
                    foreach (var (name,value) in vectors) Shader.SetGlobalVector(name,value);
                    if (flashes is {Length:>0}) Shader.SetGlobalVectorArray(flashId,flashes);
                    // Unity cannot unset an array first published by this view. Zero every light it added.
                    else if (Shader.GetGlobalVectorArray(flashId) is {Length:>0} lights)
                        Shader.SetGlobalVectorArray(flashId,new Vector4[lights.Length]);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root.gameObject);
                    // FieldView.Dispose uses delayed destruction, unavailable in edit mode.
                    UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate(true);
                }
            }
            foreach (var (name,texture) in textures)
            {
                var restored=Shader.GetGlobalTexture(name);
                Check(texture is null ? restored is null : restored && restored==texture,"stale view texture "+name);
            }
        }

        static void SmokeBreaks(Vale flat,Vector2 start)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Line,start);
            var group=game.Groups[team.Id];
            while (game.Ticks<1400 && team.Smoker==null) game.Tick();
            var smoker=team.Smoker;
            Check(smoker!=null && game.Ticks>=600,"missing or premature idle break");
            game.Tick();
            Check(new PersonReport(smoker,game.Ticks).Smoking &&
                game.FriendlyMotion(group,smoker.Slot,1).SmokeSeconds>0,"break not reflected in roster and pose");
            Check(FieldHud.Status(new PersonReport(smoker,game.Ticks))=="On break","break status missing");
            smoker.Duty=Duty.Working;
            Check(!new PersonReport(smoker,game.Ticks).Smoking && game.FriendlyMotion(group,smoker.Slot,1).SmokeSeconds==0,
                "work and break claimed the same sample");
            smoker.Duty=Duty.Waiting;
            Check(game.Move(group,start+Vector2.up*32),"break blocked a move");
            game.Tick();
            Check(team.Smoker==null && !new PersonReport(smoker,game.Ticks).Smoking,"pending order did not interrupt break");
            for (int i=0;i<100;i++) game.Tick();
            Check(smoker.Walking && team.Smoker==null,"break delayed departure");

            var idle=new Section(0,1,Role.Line,"Idle",start,-1,game.Map,0);
            for (int tick=1;tick<=600;tick++) idle.BreakStep(tick,true);
            Check(idle.Smoker!=null,"idle break did not start");
            for (int tick=601;tick<=600+Section.SmokeDuration;tick++) idle.BreakStep(tick,true);
            Check(idle.Smoker==null,"idle break did not end");
        }

        static void Injuries(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var group=game.StageCheck(1,Role.Line,at);
            var wounded=group.People[0];
            wounded.ResolveInjury(game.Map,true,.8f,10,Vector2.right,blast:true);
            wounded.KnockDown(game.Map,Vector2.right,.9f,10);
            Check(wounded.Health==Condition.Unable && wounded.LimbLoss==LostLimb.None,
                "A recoverable casualty lost a limb");
            wounded.Bleeding=wounded.AidDeadline;
            wounded.Step(game.Map,11);
            Check(wounded.Health==Condition.Dead && wounded.LimbLoss==LostLimb.None &&
                wounded.ImpactDirection==Vector2.zero && new Motion(wounded,1,11).Blast.Push==0,
                "Delayed death replayed the initial impact");
            var fatal=group.People[1];
            fatal.ResolveInjury(game.Map,true,0,12,Vector2.left,blast:true);
            var sample=new Motion(fatal,.5f,13);
            Check(sample.Dead && sample.LimbLoss!=LostLimb.None && sample.LimbLoss==new Motion(fatal,1,314).LimbLoss,
                "Fatal injury changed between sightings");
            var other=group.People[2];
            other.KnockDown(game.Map,Vector2.up,.4f,11);
            other.ResolveInjury(game.Map,true,0,12,Vector2.right);
            Check(other.Health==fatal.Health && other.LimbLoss==LostLimb.None && new Motion(other,1,12).Blast.Push==0,
                "Ordinary injury inherited blast damage");
        }

        static void ConstructionMotion()
        {
            var site=new GameObject("Clinic");
            FieldView.ConstructionKit.Build build=null;
            try
            {
                build=new FieldView.ConstructionKit().Assemble(site.transform,null);
                build.Show(0);
                var final=build.Mesh.vertices;
                build.Show(.05f,.04f);
                var moving=build.Mesh.vertices;
                var indices=build.Mesh.triangles;
                int top=Array.FindIndex(indices,i=>moving[i].y<final[i].y);
                Check(top>=0,"new course appeared at full height");
                int vertex=indices[top];
                Check(!build.Show(.05f,0).HasValue && build.Mesh.vertices[vertex]==moving[vertex],
                    "course moved while paused");
                Check(build.Show(.05f,.13f).HasValue && build.Mesh.vertices[vertex]==final[vertex] &&
                    !build.Show(.05f,.2f).HasValue,"course missed or repeated its landing");
                build.Show(.1f,.04f);
                Check(build.Mesh.vertices[vertex]==final[vertex],"new work moved the finished course");
                Check(!build.Show(0,.04f).HasValue && build.Mesh.vertices.AsSpan().SequenceEqual(final),
                    "rewinding construction replayed a landing or left a course compressed");
            }
            finally
            {
                if (build!=null) UnityEngine.Object.DestroyImmediate(build.Mesh);
                UnityEngine.Object.DestroyImmediate(site);
            }
        }

        public static void Run()
        {
            ConstructionMotion();
            Individuals();
            PropSockets();
            Rhythm();
            Footwork();
            UpperTurns();
            Anatomy();
            var flat=CheckTerrain.Flat();
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*78;
            Footwork(new Battlefield(flat),start);
            // Give the rotated outpost and its approach a continuous grade.
            for (int z=334;z<=386;z++)
            for (int x=184;x<=236;x++)
                flat.levels[z*(flat.Size.Width+1)+x]=3*(x-210)+4*(z-360);
            FirstView(flat,start+Vector2.right*25);
            Array.Clear(flat.levels,0,flat.levels.Length);
            SmokeBreaks(flat,start);
            Kit(flat,start);
            Injuries(flat,start);

            (float distance,float fatigue) Travel(bool run)
            {
                var game=new Skirmish(flat);
                var team=game.StageCheck(1,Role.Line,start);
                if (!run) Temperaments(team);
                var group=game.Groups[team.Id];
                game.Tick();
                Check(game.Move(group,goal,run) && group.Pending && team.RunOrder<0,"order bypassed the radio");
                bool sprint=false, reported=false;
                for (int i=0;i<180;i++)
                {
                    game.Tick();
                    foreach (var p in team.People)
                    {
                        Check(!p.Running || run && p.LastOrder==group.Issued,"pace changed before local delivery");
                        sprint |= p.Running && p.Velocity.sqrMagnitude>4.3f*4.3f;
                    }
                    foreach (var p in group.People) reported |= p.Running;
                }
                Check(sprint==run && reported==run,"missing stride or run report");
                float distance=0, fatigue=0;
                foreach (var p in team.People)
                {
                    distance+=p.Position.y-start.y;
                    fatigue+=p.Fatigue;
                }
                if (run)
                {
                    var runner=Array.Find(team.People,p=>p.Running);
                    Check(runner!=null,"no runners on open ground");
                    float effort=runner.Fatigue;
                    runner.Fatigue=.85f;
                    Check(!runner.Running,"out of breath but still running");
                    runner.Fatigue=effort;
                    runner.Health=Condition.Injured;
                    Check(!runner.Running,"injured runner");
                    runner.Health=Condition.Fit;
                    Check(game.Move(group,goal),"plain move refused");
                    for (int i=0;i<90;i++) game.Tick();
                    Check(team.LastOrder==group.Issued && team.RunOrder<0 &&
                        Array.TrueForAll(team.People,p=>!p.Running),"run outlived order");
                    var vehicle=game.Groups[2];
                    Check(game.Move(vehicle,goal,true) && vehicle.Task=="Move","vehicle inherited infantry pace");
                }
                else GroundContacts(game.Map,start);
                return (distance,fatigue);
            }
            var normal=Travel(false);
            var fast=Travel(true);
            Check(fast.distance>normal.distance*1.25f && fast.fatigue>normal.fatigue*2,
                "run should cover more ground and cost more effort");
            Landings(flat,start);
        }
    }
}
