using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Siltline.Editor
{
    public static class InfantryChecks
    {
        // One failure must not hide the next one: all of them are listed, and any of them fails the run.
        static readonly List<string> failures=new();

        static void Check(bool ok,string message)
        {
            if (ok || failures.Contains(message)) return;
            failures.Add(message);
            Debug.Log($"Infantry failure {failures.Count}: {message}\n{Environment.StackTrace}");
            // So many mean that something underneath is broken.
            if (failures.Count==30) throw new InvalidOperationException("no use going on");
        }

        static Transform Named(Transform body,string bone) =>
            Array.Find(body.GetComponentsInChildren<Transform>(),t=>t.name==bone);

        static void Individuals()
        {
            var looks=new bool[12,6,6];
            int count=0;
            foreach (int start in new[]{0,1_000_000})
                for (int key=start;key<start+2048;key++)
                {
                    var p=new FieldView.Individual(key);
                    Check(p.Face==FieldView.Individual.Head(key),"portrait mismatch");
                    Check(p.Height>.93f && p.Height<1.07f,"scale outside rig range");
                    for (int i=1;i<6;i++)
                        Check(p.Face!=new FieldView.Individual(key+i).Face,"duplicate face in a fresh squad");
                    if (looks[p.Face,p.Dress,p.Pack]) continue;
                    looks[p.Face,p.Dress,p.Pack]=true;
                    ++count;
                }
            Check(count==looks.Length,"wardrobe combination unreachable");
            // The Rebels have three jackets and two pairs of trousers in three dyes, and four kinds of headgear
            // (FTWear in Art/kit.py). No two men of a squad match.
            Array.Clear(looks,0,looks.Length);
            count=0;
            for (int key=0;key<2048;key++)
            {
                var p=new FieldView.Individual(key,default,3);
                for (int i=1;i<6;i++)
                {
                    var mate=new FieldView.Individual(key+i,default,3);
                    Check((p.Dye,p.Dress%3)!=(mate.Dye,mate.Dress%3) && (p.Dye,p.Dress%2)!=(mate.Dye,mate.Dress%2),
                        $"rebels {key} and {key+i} share a jacket or trousers");
                    Check(i>1 || p.Dye!=mate.Dye && p.Dress%3!=mate.Dress%3 && p.Dress%2!=mate.Dress%2 && p.Face%4!=mate.Face%4,
                        $"rebels {key} and {key+1} match");
                }
                if (looks[p.Face,p.Dress,p.Pack]) continue;
                looks[p.Face,p.Dress,p.Pack]=true;
                ++count;
            }
            Check(count==looks.Length,"rebel outfit unreachable");
        }

        // Measure the imported, posed end face. Include both uniform swaps
        // and both levels without requiring CPU-readable models in the player.
        static void PropSockets()
        {
            var sling=new Vector3(-.232f,.228f,.338f);
            var slung=new Quaternion(-.7161f,-.1986f,.1788f,.6448f);
            var onSide=new Quaternion(-.3659f,-.6468f,-.3295f,.5824f);
            foreach (var (army,z) in new[]{(Faction.Union,.1863f),(Faction.Frontier,.1873f),
                (Faction.China,.1673f),(Faction.FreeTowns,.1403f)})
            {
                var (point,turn)=FieldView.MedicSling(army,sling,slung,1);
                Check(Vector3.Distance(point,new Vector3(-.2786f,.1929f,z))<.001f &&
                    Mathf.Abs(Quaternion.Dot(turn,onSide))>.9999f,"Medic rifle stood on its sight for "+army);
            }
            foreach (var model in Profile.Roster)
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                if (Profile.Retired(model.Family) || !model.Human) continue;
                if (model.Family==Role.Specialist)
                {
                    var worn=new HashSet<string>();
                    for (int slot=0;slot<model.Members;slot++)
                        if (Profile.RaidSkin(faction,slot) is string skin && worn.Add(skin)) Measure(model,faction,false,skin);
                    continue;
                }
                Measure(model,faction,false);
                if (model.Family==Role.Guard) Measure(model,faction,true);
                if (model.Family==Role.Guard && faction==Faction.FreeTowns) Measure(model,faction,false,Profile.LightGunSkin);
            }

            static void Measure(Profile model,Faction faction,bool heavy,string raid=null)
            {
                bool missile=model.Family==Role.AirDefense;
                var uniform=missile ? model.UniformFor(faction,model.Family,0).skin : raid ?? model.SkinFor(faction,heavy);
                var body=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Field/Models/"+model.Model));
                var baked=new Mesh();
                try
                {
                    var prop=Named(body.transform,"Prop");
                    var outfit=FieldView.LoadUniform(uniform);
                    var weapon=model.Family==Role.Drone ? Profile.Roster[(int)Role.Line].SkinFor(faction) : uniform;
                    var kit=Resources.Load<GameObject>("Field/Models/"+weapon+"Magazine");
                    var cup=kit ? kit.transform.Find("Prop/EyeCup") : null;
                    Check(cup && cup.localPosition.y>0 && Quaternion.Angle(cup.localRotation,Quaternion.identity)<.01f,
                        weapon+" missing or rotated sight reference");
                    var muzzle=kit.transform.Find("Prop/Muzzle");
                    if (missile)
                    {
                        foreach (string socket in new[]{"Prop/Muzzle","Prop/Shoulder","Prop/Tail","Prop/Cheek","Prop/Grip",
                            "Prop/Support","Prop/MagazineSeat/Caps","Chest/Slung","Chest/SpareTube"})
                            Check(kit.transform.Find(socket),weapon+" missing "+socket);
                    }
                    if (raid!=null) Check(muzzle && FieldView.Individual.Shape(outfit.near,"MagazineOut")>=0,
                        raid+" missing the muzzle or removable magazine");
                    var seat=kit.transform.Find("Prop/MagazineSeat");
                    var pull=kit.transform.Find("Prop/LoadPull");
                    var hinge=kit.transform.Find("Prop/MagazineHinge");
                    Check(seat && pull && (seat.localPosition-pull.localPosition).sqrMagnitude<1e-6f,
                        weapon+" extraction marker is off the seated part");
                    var way=pull.localRotation*Vector3.up;
                    float tilt=Vector3.SignedAngle(seat.localRotation*Vector3.down,way,Vector3.right);
                    Check(Profile.IsLauncher(model.Family) ? way.y>.99f || Mathf.Abs(way.z)>.99f :
                        hinge ? tilt is >0 and <45 && hinge.localPosition.y>seat.localPosition.y : Mathf.Abs(tilt)<.1f,
                        weapon+" magazine cannot leave along its marked axis");
                    if (heavy)
                    {
                        var tray=kit.transform.Find("Prop/BeltTray");
                        bool right=faction is Faction.Frontier or Faction.FreeTowns;
                        Check(tray && (right ? tray.localPosition.x<0 : tray.localPosition.x>0),
                            uniform+" missing belt tray or wrong feed side");
                        Check(kit.transform.Find("Prop/BipodRest") &&
                            FieldView.Individual.Shape(outfit.near,"BipodOut")>=0 &&
                            FieldView.Individual.Shape(outfit.far,"BipodOut")>=0 &&
                            FieldView.Individual.Shape(outfit.near,"MagazineOut")>=0,
                            uniform+" missing gun support or removable ammunition");
                    }
                    var skins=body.GetComponentsInChildren<SkinnedMeshRenderer>();
                    FieldView.OperatorKit equipment=null;
                    if (model.Family==Role.Drone)
                    {
                        var renderers=body.GetComponentsInChildren<Renderer>();
                        equipment=new FieldView.OperatorKit(ref renderers,Resources.Load<GameObject>("Field/Models/"+weapon),
                            FieldView.LoadUniform(weapon).dyes[0]);
                        Check(equipment.Held.sharedMesh==FieldView.LoadUniform(weapon).far,weapon+" operator weapon mismatch");
                        Check(!equipment.Armed && renderers[^1]==equipment.Held,"operator starts with controller");
                    }
                    body.transform.SetPositionAndRotation(new Vector3(-3,1,12),Quaternion.Euler(9,73,-4));
                    // Isolate the muzzle in the shared bind pose. BakeMesh
                    // includes inherited scale, so keep the model at unit size.
                    prop.position-=prop.forward*2;
                    foreach (var skin in skins)
                    {
                        var mesh=skin.name.EndsWith("_LOD1") ? outfit.far : outfit.near;
                        skin.sharedMesh=mesh;
                        if (equipment!=null)
                        {
                            equipment.Present(true);
                            Check(equipment.Armed && !Controller(),"controller stayed visible while aiming");
                        }
                        var held=equipment?.Held ?? skin;
                        if (missile)
                        {
                            int covers=FieldView.Individual.Shape(mesh,"CapsOff");
                            Check(covers>=0 && FieldView.Individual.Shape(mesh,"MagazineOut")>=0,mesh.name+" missing covers or removable tube");
                            skin.SetBlendShapeWeight(covers,100);
                        }
                        held.BakeMesh(baked);
                        var local=prop.worldToLocalMatrix*held.transform.localToWorldMatrix;
                        var cap=new Bounds();
                        float front=0;
                        int count=0;
                        var pointsAtRest=baked.vertices;
                        // A power unit can project beyond the mouth. The rim is the
                        // first section with vertices on all four sides of the bore.
                        float mouth=float.NegativeInfinity;
                        if (missile)
                        {
                            float left=0,right=0,top=0,bottom=0;
                            var axis=muzzle.localPosition;
                            foreach (var point in pointsAtRest)
                            {
                                var p=local.MultiplyPoint3x4(point);
                                if (p.x<axis.x) left=Mathf.Min(left,p.z);
                                if (p.x>axis.x) right=Mathf.Min(right,p.z);
                                if (p.y<axis.y) bottom=Mathf.Min(bottom,p.z);
                                if (p.y>axis.y) top=Mathf.Min(top,p.z);
                            }
                            mouth=Mathf.Max(Mathf.Max(left,right),Mathf.Max(top,bottom));
                        }
                        foreach (var point in pointsAtRest)
                        {
                            var p=local.MultiplyPoint3x4(point);
                            if (p.z<mouth-.0001f) continue;
                            // Prop is already isolated. A rifle-sized crop truncates launcher rims.
                            if (p.z>front+.0001f) continue;
                            if (p.z<front-.0001f) { front=p.z; count=0; }
                            // UV seams can duplicate one corner more than another.
                            if (++count==1) cap=new Bounds(p,Vector3.zero);
                            else cap.Encapsulate(p);
                        }
                        if (weapon is "FreeLine" or "FreeMedic" or "FreeSpecialistHeavy")
                        {
                            // Art/arms.py slant_brake: only the lower lip is foremost. The widest
                            // corners of the ring meet the bore height or straddle it on the far mesh.
                            float back=front+cap.size.x, radius=0;
                            foreach (var point in pointsAtRest)
                            {
                                var p=local.MultiplyPoint3x4(point);
                                float r=Mathf.Abs(p.x);
                                if (p.z>back || r<radius-.0001f) continue;
                                if (r>radius+.0001f) { radius=r; cap=new Bounds(p,Vector3.zero); }
                                else cap.Encapsulate(p);
                            }
                            Check(radius>0 && cap.size.x>radius,mesh.name+" missing one side of the brake");
                        }
                        var expected=prop.TransformPoint(cap.center);
                        var tip=raid!=null || missile ? prop.TransformPoint(muzzle.localPosition) : FieldView.PropTip(model.Family,faction,prop,heavy);
                        Check(count>=4 && Vector3.Distance(tip,expected)<.001f,
                            $"{mesh.name} shot origin {tip:F4}, posed face {expected:F4} ({count} corners, local {cap.center:F4}, target {prop.InverseTransformPoint(tip):F4})");
                        if (model.Family==Role.AntiArmor && faction==Faction.Frontier)
                        {
                            Stand("BipodOut","BipodRest",.387f);
                            Stand("TripodHigh","TripodHighRest",1.02f);

                            void Stand(string shape,string socket,float height)
                            {
                                var rest=kit.transform.Find("Prop/"+socket);
                                int index=FieldView.Individual.Shape(mesh,shape);
                                Check(rest && index>=0 && Mathf.Abs(cap.center.y-rest.localPosition.y-height)<.001f,
                                    mesh.name+" missing or misaligned "+shape);
                                skin.SetBlendShapeWeight(index,100);
                                skin.BakeMesh(baked);
                                skin.SetBlendShapeWeight(index,0);
                                var points=baked.vertices;
                                int feet=0;
                                for (int i=0;i<points.Length;i++)
                                {
                                    if (points[i]==pointsAtRest[i]) continue;
                                    var p=local.MultiplyPoint3x4(points[i])-rest.localPosition;
                                    if (p.y<-.001f) Check(false,mesh.name+" leg below "+socket);
                                    if (p.y<.001f) feet|=p.z>0 ? 1 : p.x>0 ? 2 : 4;
                                }
                                Check(feet==7,mesh.name+" does not rest on all three feet in "+shape);
                            }
                        }
                        if (model.Family==Role.Guard)
                        {
                            // Changing the face must not rotate the normal map on the detached weapon.
                            int faceIndex=FieldView.Individual.Shape(mesh,"Face1");
                            var before=baked.tangents;
                            var normals=baked.normals;
                            Check(faceIndex>=0 && before.Length==pointsAtRest.Length && normals.Length==before.Length,
                                mesh.name+" missing face or tangent basis");
                            FieldView.Individual.ChangeFace(skin,0,1);
                            skin.BakeMesh(baked);
                            FieldView.Individual.ChangeFace(skin,1,0);
                            var shaped=baked.vertices;
                            var after=baked.tangents;
                            var shapedNormals=baked.normals;
                            bool changed=false,hasGun=false;
                            for (int i=0;i<pointsAtRest.Length;i++)
                            {
                                var point=pointsAtRest[i];
                                if (local.MultiplyPoint3x4(point).z<-.2f)
                                {
                                    hasGun=true;
                                    if (point!=shaped[i] || normals[i]!=shapedNormals[i] || before[i]!=after[i])
                                        Check(false,$"{mesh.name} face changed rifle vertex {i}, position {(point-shaped[i]).magnitude:G4}, "+
                                            $"normal {(normals[i]-shapedNormals[i]).magnitude:G4}, tangent {(before[i]-after[i]).magnitude:G4}");
                                }
                                else if (point!=shaped[i]) changed=true;
                            }
                            Check(changed && hasGun,mesh.name+" missing face movement or detached weapon");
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
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                string overview=FieldView.Overview(faction);
                var parts=Resources.Load<GameObject>("Field/Models/"+overview).GetComponentsInChildren<MeshFilter>();
                var silhouette=Array.Find(parts,p=>!p.name.EndsWith("_Pack")).sharedMesh;
                using var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(silhouette);
                using var points=new Unity.Collections.NativeArray<Vector3>(silhouette.vertexCount,Unity.Collections.Allocator.Temp);
                data[0].GetVertices(points);
                var tip=FieldView.DistantTip(faction);
                var face=new Bounds();
                int corners=0;
                foreach (var point in points)
                    if ((point-tip).sqrMagnitude<.0025f)
                    {
                        if (++corners==1) face=new Bounds(point,Vector3.zero);
                        else face.Encapsulate(point);
                    }
                Check(corners>=4 && Vector3.Distance(face.center,tip)<.001f,$"{overview} prop tip {face.center:F4} ({corners} corners)");
                Check(silhouette.isReadable && parts.All(p=>p.sharedMesh.isReadable),$"{overview} can't be bent into its poses");
                FarPoses(overview,points.ToArray());
            }
        }

        // Zoomed out, a man steps with his legs, kneels and lies as the takes have it.
        static void FarPoses(string name,Vector3[] standing)
        {
            var takes=Takes.Shared;
            var pose=new Takes.Pose();
            FieldView.FarBend.Soles(standing,out var left,out var right);
            float Top(Vector3[] shape) => shape.Max(p=>p.y);
            Vector3[] Bent(int kind,float share)
            {
                var (take,_,moments)=Array.Find(FieldView.FarBend.Takings,t=>t.first==kind);
                int clip=Array.FindIndex(takes.Clips,c=>c.Name==take);
                var (from,to)=moments>1 ? FieldView.FarBend.Stride(takes,clip,pose) : (takes.Clips[clip].Count/2,takes.Clips[clip].Count/2);
                takes.Sample(clip,(from+(to-from)*share)/Takes.Fps,pose);
                var bend=new FieldView.FarBend(pose,left,right);
                return Array.ConvertAll(standing,p=>bend.Point(p,out _));
            }
            foreach (int gait in new[]{ FieldView.FarBend.Walking,FieldView.FarBend.Creeping,FieldView.FarBend.Crawling })
            {
                // A quarter and three quarters into a stride, with the other foot ahead.
                Vector3[] one=Bent(gait,.25f),other=Bent(gait,.75f);
                float apart=0;
                for (int i=0;i<standing.Length;i++)
                    if (standing[i].y<.14f) apart=Mathf.Max(apart,Vector3.Distance(one[i],other[i]));
                Check(apart>.2f,$"{name} slid along without stepping, {apart:F2} m between his boots' places");
            }
            float high=Top(standing),knee=Top(Bent(FieldView.FarBend.Kneeling,0)),down=Top(Bent(FieldView.FarBend.Lying,0));
            Check(knee<.85f*high && down<.3f*high,$"{name} stood {knee/high:P0} high on a knee and {down/high:P0} lying");
        }

        static void Kit(Vale flat,Vector2 at)
        {
            int[] loads=new int[4];
            for (int key=0;key<2400;key++)
            {
                var kit=PersonalKit.Issue(Role.Line,key,key%6,6);
                ++loads[(int)kit.Load];
                Check(PersonalKit.Issue(Role.Medic,key,key%3,3).Load!=FieldLoad.NoPack &&
                    PersonalKit.Issue(Role.Mortar,key,key%3,3).Load!=FieldLoad.NoPack &&
                    PersonalKit.Issue(Role.Sniper,key,key%2,2).Load!=FieldLoad.NoPack,
                    "missing a role bag");
            }
            Check(loads[0]>1700 && loads[1]>loads[2] && loads[2]>loads[3] && loads[3]>0,
                "kit omissions missing or too frequent");
            foreach (var squad in Profile.Roster)
            {
                if (!squad.Human || Profile.Retired(squad.Family)) continue;
                for (int slot=0;slot<squad.Members;slot++)
                {
                    var member=squad.Member(slot).Family;
                    bool aerial=Profile.Rig(member)==Role.Line &&
                        PersonalKit.Issue(member,977+slot,slot,squad.Members,squad.RadioSlot).CrewPackGroup==2;
                    Check(aerial==(slot==squad.RadioSlot),$"{squad.Name}: wrong man with the long aerial, slot {slot}");
                }
            }

            var game=new Skirmish(flat);
            var (team,group)=game.Stage(1,Role.Line,at);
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
            game.AdvanceTicks(120);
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
            var bank=p+Vector3.right*1.5f;
            var above=bank+Vector3.up*.2f;
            var below=bank+Vector3.up*LandingSurface.Boards;
            Check(ground.Inside(above,.155f)==above && ground.Inside(below,.155f).x<bank.x,
                "trench wall caught a casualty over the lip or let him through below it");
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

        // The gunner on screen has his shoulders where the rule fires at him, also after he has walked round behind his gun.
        static void Gunners(Skirmish game,FieldView view,System.Action<Vector2,float> frame)
        {
            var at=new Vector2(142,180);
            foreach (var role in new[]{Role.Tank,Role.AFV,Role.Badger,Role.Warden})
            {
                var hull=game.StageCheck(1,role,at).Leader;
                hull.Position=hull.Previous=at;
                var ways=role==Role.Warden ? new[]{hull.Facing,Vector2.Perpendicular(hull.Facing)} : new[]{hull.Facing};
                foreach (var way in ways)
                {
                    hull.TurretFacing=hull.PreviousTurret=way;
                    for (int i=0;i<40;i++)
                    {
                        game.AdvancePoseClock();
                        frame(at,Skirmish.Step);
                    }
                    var seat=hull.Team.Vehicle.OpenSeats[0];
                    seat.Visible(hull,at+Vector2.right*50,1,out var target,out _);
                    var joints=view.WatchGunner(hull,seat.Seat).body.GetComponentsInChildren<Transform>();
                    Vector2 Joint(string name) => Array.Find(joints,t=>t.name==name).position.Ground();
                    float apart=(.5f*(Joint("ArmL")+Joint("ArmR"))-target).magnitude;
                    // Beside a turned gun the wall of the bed is in his way. The rule grants a hit the same quarter of a metre.
                    Check(apart<(way==hull.Facing ? .1f : .25f),
                        $"{hull.Team.Vehicle.Build} gunner stands {apart:F2} m from where he can be hit, gun {way}");
                }
                hull.Position=hull.Previous=at+Vector2.up*100;
            }
        }

        // Pan back to men who have already taken aim. The root can be correct
        // while a backward take makes a prone man shoot past his own boots.
        static void FirstAim(Skirmish game,FieldView view,System.Action<Vector2,float> frame)
        {
            var at=new Vector2(142,213);
            var target=game.StageCheck(1,Role.Line,at).Leader;
            target.Position=target.Previous=at;
            var men=new List<Person>();
            for (int i=0;i<2;i++)
                foreach (var p in game.StageCheck(-1,Role.Line,at).People)
                    if (p.MemberRole==Role.Line && men.Count<8) men.Add(p);
            Check(men.Count==8,"not enough riflemen to cover eight bearings");
            foreach (var stance in new[]{Stance.Prone,Stance.Crouch,Stance.Stand})
            {
                frame(at+Vector2.up*100,Skirmish.Step);
                for (int i=0;i<men.Count;i++)
                {
                    var p=men[i];
                    p.Team.OrderedStance=p.Stance=stance;
                    p.Facing=p.PreviousFacing=(Quaternion.AngleAxis(45*i,Vector3.up)*Vector3.forward).Ground();
                    p.Position=p.Previous=at-p.Facing*5;
                    p.Acquire(target,game.Ticks);
                }
                frame(at,Skirmish.Step);
                foreach (var p in men)
                {
                    var joints=view.WatchBody(p).GetComponentsInChildren<Transform>();
                    var hips=Array.Find(joints,t=>t.name=="Hips");
                    var gun=Array.Find(joints,t=>t.name=="Prop");
                    var ahead=p.Facing.World(0);
                    Check(Vector3.Dot(Vector3.Cross(hips.right,Vector3.down),ahead)>0 &&
                        Vector3.Dot(-gun.forward,ahead)>0,
                        $"{view.WatchTake(p)} turned away on the first {stance} frame facing {p.Facing}");
                }
            }

            // Turn from the first standing aim and fire on the first permitted tick.
            var shooter=men[0];
            var rifle=Named(view.WatchBody(shooter),"Prop");
            target.Position=target.Previous=shooter.Position+Vector2.right*30;
            int ready=Posture.TurnTicks(Stance.Stand,90);
            for (int tick=0;tick<=ready;tick++)
            {
                game.AdvancePoseClock();
                shooter.Acquire(target,game.Ticks);
                if (tick==ready) game.StageShot(shooter,target);
                frame(at,Skirmish.Step);
                var eye=view.EyeAtSight(shooter);
                Check(FieldWatch.OnSight(eye),
                    $"{view.WatchTake(shooter)} lost the sight on turn tick {tick}: eye {eye:F4}");
            }
            Check(shooter.FireUntil>game.Ticks && Vector3.Angle(-rifle.forward,Vector3.right)<=15,
                "standing shot left before the rifle completed the turn");
            view.CheckRaidGrips(shooter);
        }

        // The four special teams carry other rifles with other sights. Every man looks through his own
        // while he holds on somebody, turns to another and fires, in each stance.
        static void TeamSights(Vale flat,Transform parent,Camera lens)
        {
            var at=new Vector2(142,213);
            foreach (var (own,foe) in new[]{(Faction.Union,Faction.Frontier),(Faction.China,Faction.FreeTowns)})
            {
                var game=new Skirmish(flat,new MatchRules(BattleMode.TownControl,versus:true,alderFaction:own,thornFaction:foe));
                var root=new GameObject(own+" and "+foe).transform;
                root.SetParent(parent,false);
                var view=new FieldView(game,root) { RevealEnemies=true };
                var picture=new Dictionary<int,Sighting>();
                var open=new HashSet<int>();
                float phase=1;
                void Frame()
                {
                    lens.transform.SetPositionAndRotation(at.World(60),Quaternion.Euler(90,0,0));
                    phase+=Skirmish.Step;
                    view.Display(lens,Skirmish.Step,phase,1,picture,open);
                    view.FinishPoses();
                }
                foreach (int side in new[]{1,-1})
                {
                    var men=game.StageCheck(side,Role.Specialist,at).People;
                    var target=game.StageCheck(-side,Role.Line,at+Vector2.right*60).Leader;
                    Check(men.Length==InfantryKit.RaidSeats,"special team short of people");
                    // On a slant around the middle of the picture, so that nobody stands before a comrade's barrel or outside the view.
                    for (int i=0;i<men.Length;i++) men[i].Position=men[i].Previous=at+new Vector2(2*i+1-men.Length,men.Length-1-2*i);
                    foreach (var stance in new[]{Stance.Stand,Stance.Crouch,Stance.Prone})
                    {
                        foreach (var p in men)
                        {
                            p.Team.OrderedStance=p.Stance=stance;
                            p.Facing=p.PreviousFacing=Vector2.right;
                        }
                        const int settled=40,hold=60;
                        int turned=hold+Posture.TurnTicks(stance,90);
                        for (int tick=0;tick<turned+20;tick++)
                        {
                            target.Position=target.Previous=at+(tick<hold ? Vector2.right : Vector2.up)*60;
                            game.AdvancePoseClock();
                            foreach (var p in men)
                            {
                                p.Acquire(target,game.Ticks);
                                if (tick==hold-10 || tick==turned) game.StageShot(p,target);
                            }
                            Frame();
                            if (tick<settled) continue;
                            foreach (var p in men)
                            {
                                var eye=view.EyeAtSight(p);
                                Check(FieldWatch.OnSight(eye),
                                    $"{Profile.RaidSkin(p.Team.Equipment,p.Slot)} slot {p.Slot} {stance} {view.WatchTake(p)} lost the sight on tick {tick}: eye {eye:F4}");
                            }
                        }
                    }
                    var launchers=men.Where(p=>p.HasTube).ToArray();
                    Check(launchers.Length==men.Count(p=>p.Team.Stats.ShoulderFor(p.Team.Equipment,p.Slot)!=null),
                        "missing specialist launcher");
                    foreach (var p in launchers) p.Team.OrderedStance=p.Stance=Stance.Crouch;
                    for (int tick=0;tick<=LauncherSpec.UnslingTicks;tick++)
                    {
                        foreach (var p in launchers) p.DrawTicks=tick;
                        game.AdvancePoseClock();
                        Frame();
                    }
                    foreach (var p in launchers)
                    {
                        var f=view.Watched(p);
                        var tube=Named(f.Body,"LightTube");
                        Check(tube && f.Tube.Held && FieldWatch.OnSight(Quaternion.Inverse(tube.rotation)*
                            (f.Act.Pupil-tube.TransformPoint(f.Tube.EyeCup.localPosition))),
                            $"{p.Team.Equipment} slot {p.Slot} missed the shouldered sight");
                        p.DrawTicks=0;
                    }
                    foreach (var p in men) p.Position=p.Previous=at+Vector2.down*80;
                    foreach (var role in new[]{Role.AntiArmor,Role.AirDefense})
                    {
                        var gunner=game.StageCheck(side,role,at).Leader;
                        gunner.Position=gunner.Previous=at;
                        const int draw=LauncherSpec.UnslingTicks;
                        for (int tick=-draw;tick<=draw;tick++)
                        {
                            if (tick==-draw+1) gunner.SlungAt=game.Ticks+draw;
                            if (tick>-draw) gunner.DrawTicks=Mathf.Max(0,tick);
                            game.AdvancePoseClock();
                            Frame();
                            var f=view.Watched(gunner);
                            Check(f.Pair!=null && f.Tube==null,$"{f.Army} {role} needs one dedicated launcher");
                            bool rifle=f.Magazine==f.Pair.Rifle;
                            var rest=rifle ? f.Pair.Back : f.Pair.Front;
                            var idle=rifle ? f.Pair.Launcher : f.Pair.Rifle;
                            Check(!idle.loose.enabled && (idle.prop.localPosition-rest.localPosition).sqrMagnitude<1e-6f &&
                                Quaternion.Angle(idle.prop.localRotation,rest.localRotation)<.1f,
                                $"{f.Army} {role} lost the sling at {tick}");
                            if (tick!=0 && Mathf.Abs(tick)!=draw) continue;
                            var held=tick==0 ? f.Pair.Rifle : f.Pair.Launcher;
                            Check(f.Act.Gun==held.prop && f.WeaponRole==(tick==0 ? Role.Line : role) &&
                                f.Muzzle==held.Seat.parent.Find("Muzzle").localPosition,
                                $"{f.Army} {role} shot from the slung weapon at {tick}");
                        }
                        foreach (var p in gunner.Team.People) p.Position=p.Previous=at+Vector2.down*80;
                    }
                }
                if (foe==Faction.FreeTowns) CrewRelief(game,view,at,Frame);
            }
        }

        // On the twin gun both seats are visible. The second man keeps his face at the first wheel.
        static void CrewRelief(Skirmish game,FieldView view,Vector2 at,System.Action frame)
        {
            var hull=game.StageCheck(-1,Role.IFV,at).Leader;
            void Step()
            {
                game.AdvancePoseClock();
                hull.Crew.Relieve(hull.Team,parked:true);
                hull.AdvanceCrew(game.Ticks);
                frame();
            }
            (Transform body,int key) Relief()
            {
                hull.HitOpenSeat(1,game.Ticks,default);
                Step();
                Check(!view.WatchGunner(hull,1).body && !view.WatchGunner(hull,2).body,"crew still at controls during transfer");
                for (int i=0;i<10*Production.TicksPerSecond && !view.WatchGunner(hull,1).body;i++) Step();
                return view.WatchGunner(hull,1);
            }
            Step();
            var gunner=view.WatchGunner(hull,1);
            var loader=view.WatchGunner(hull,2);
            Check(gunner.body && loader.body && gunner.key!=loader.key,"missing original gun crew");
            Check(Relief().key==loader.key && !view.WatchGunner(hull,2).body,"loader missing or at both wheels");
            var third=Relief();
            Check(third.body && third.key!=gunner.key && third.key!=loader.key,"second replacement kept a casualty's face");
            hull.Crew.Treat();
            hull.Crew.Treat();
            Step();
            Check(view.WatchGunner(hull,1).key==gunner.key && view.WatchGunner(hull,2).key==loader.key,
                "crew did not return to their own controls after treatment");
        }

        static void GunSupport(Skirmish game,FieldView view,System.Action<Vector2,float> frame)
        {
            var at=new Vector2(142,165);
            var man=game.StageCheck(1,Role.Guard,at).Leader;
            var target=game.StageCheck(-1,Role.Line,at+Vector2.right*40).Leader;
            man.Position=man.Previous=at;
            man.Facing=man.PreviousFacing=Vector2.right;
            void Hold(Stance stance,int ticks)
            {
                man.Team.OrderedStance=man.Stance=stance;
                for (int i=0;i<ticks;i++)
                {
                    game.AdvancePoseClock();
                    man.Acquire(target,game.Ticks);
                    frame(at,Skirmish.Step);
                }
            }
            Hold(Stance.Stand,1);
            var body=view.WatchBody(man);
            var bones=body.GetComponentsInChildren<Transform>();
            Transform Bone(string name) => Array.Find(bones,t=>t.name==name);
            var gun=Bone("Prop");
            var model=man.Member.SkinFor(game.Rules.FactionFor(man.Team.Side),man.HeavyGun());
            var feet=Resources.Load<GameObject>("Field/Models/"+model+"Magazine").transform.Find("Prop/BipodRest");
            var skins=body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool Deployed(float amount) => skins.Length==2 && Array.TrueForAll(skins,skin=>
                skin.GetBlendShapeWeight(FieldView.Individual.Shape(skin.sharedMesh,"BipodOut"))==amount);
            float Height(Vector3 point) => point.y-game.Map.Elevation(point.Ground());
            for (int t=0;t<60 && Height(Bone("Hips").position)>.18f;t++) Hold(Stance.Prone,1);
            Hold(Stance.Prone,20);
            Check(Deployed(100) && Mathf.Abs(Height(gun.TransformPoint(feet.localPosition)))<.02f &&
                Height(Bone("ForearmL").position) is >.035f and <.09f &&
                Height(Bone("ForearmR").position) is >.035f and <.09f,
                model+" did not settle on elbows and bipod within a second of lying down");
            frame(at+Vector2.up*100,0);
            frame(at,0);
            Check(Deployed(100),model+" folded its bipod across a paused camera cut");
            Hold(Stance.Stand,20);
            Check(Deployed(0),model+" left the legs down as he got up");
        }

        static void InterruptedReload(Skirmish game,FieldView view,System.Action<Vector2,float> frame)
        {
            var at=new Vector2(142,186);
            var p=game.StageCheck(1,Role.Line,at).Leader;
            p.Previous=p.Position=at;
            p.Seen=new Sighting(9012,game.Ticks,"Lookout",at+Vector2.right*20,Vector2.left,Role.Line);
            p.ShotFacing=p.Facing;
            frame(at,Skirmish.Step);
            p.PersonalFeed.Loaded=1;
            Check(p.SpendRound(),"no rifle ammunition");
            p.Cycle(game.Ticks,20,.5f,null,suppressing:true,out _);
            var group=game.Groups[p.Team.Id];
            var start=game.FriendlyMotion(group,p.Slot,0);
            Check(start.ReloadSpan>0 && start.ReloadAge==0 && !start.Belt &&
                new Motion(p,1,game.Ticks).ReloadSpan==0,
                "rifle change missing or exposed outside the view");
            bool lifted=false;
            while (game.Ticks<p.PersonalFeed.ReloadUntil)
            {
                game.AdvancePoseClock();
                frame(at,Skirmish.Step);
                if (!view.WatchWeapon(p).loose) continue;
                lifted=true;
                frame(at,0);
                Check(view.WatchWeapon(p).loose,"pause returned the live magazine");
                break;
            }
            Check(lifted,"empty rifle never released its magazine");
            p.ResolveInjury(game.Map,true,1,game.Ticks,Vector2.right);
            for (int i=0;i<30;i++)
            {
                game.AdvancePoseClock();
                p.AdvanceReload(game.Ticks);
                frame(at,Skirmish.Step);
                Check(p.Health==Condition.Unable && game.FriendlyMotion(group,p.Slot,1).ReloadSpan==0 &&
                    !view.WatchWeapon(p).loose,"casualty kept changing magazines");
            }
        }

        static void InterruptedDraw(Skirmish game,FieldView view,System.Action<Vector2,float> frame)
        {
            var at=new Vector2(154,186);
            var man=game.StageCheck(1,Role.Line,at).People[4];
            man.BlastAmmo=1; // Stage the light launcher explicitly.
            void Draw(int ticks)
            {
                man.DrawTicks=ticks;
                game.AdvancePoseClock();
                frame(at,Skirmish.Step);
            }
            Draw(0);
            var tube=Named(view.WatchBody(man),"LightTube");
            var slung=tube.localPosition;
            int halfway=LauncherSpec.UnslingTicks/2;
            for (int i=1;i<=halfway;i++) Draw(i);
            float away=Vector3.Distance(tube.localPosition,slung);
            Check(away>Takes.Forearm,"launcher never left the pack");
            Draw(0);
            Draw(0);
            Check(Vector3.Distance(tube.localPosition,slung)>Takes.Forearm,"interrupted launcher jumped back to the pack");
            for (int i=2;i<=halfway;i++) Draw(0);
            Check(tube.localPosition==slung,"interrupted launcher never settled on the pack");
            man.Team.OrderedStance=man.Stance=Stance.Prone;
            man.Settle(game.Ticks);
            for (int i=1;i<=LauncherSpec.UnslingTicks;i++)
            {
                Draw(i);
                var gap=view.DrawClearance(man);
                if (i==LauncherSpec.InHandTicks) Check(gap.HasValue,"prone launcher stayed on the pack");
                if (gap.HasValue && i<=LauncherSpec.InHandTicks)
                    Check(gap.Value>=-.001f,$"launcher entered the ground on draw tick {i}, clearance {gap:F3} m");
            }
            Check(Vector3.Distance(tube.localPosition,slung)>Takes.Forearm,"launcher failed to come back up");
        }

        static void Dismount(Skirmish game,FieldView view,System.Action<Vector2,float> frame,bool loaded)
        {
            var at=new Vector2(loaded ? 142 : 160,138);
            var truck=game.StageCheck(1,Role.Hauler,at);
            truck.Reserve=loaded ? truck.Capacity : 0;
            var squad=game.StageCheck(1,Role.Line,at);
            var man=squad.Leader;
            truck.Gate=truck.OpenTicks;
            squad.Riding=truck;
            game.Groups[squad.Id].Riding=game.Groups[truck.Id];
            man.SeatPassenger(truck,0,game.Ticks);
            frame(at,Skirmish.Step);
            var hull=view.WatchBody(truck.Leader);
            var seat=hull.Find(truck.Vehicle.Build+"_SeatPassenger0");
            var bones=view.WatchBody(man).GetComponentsInChildren<Transform>();
            var hips=Array.Find(bones,t=>t.name=="Hips");
            var left=Array.Find(bones,t=>t.name=="FootL");
            var right=Array.Find(bones,t=>t.name=="FootR");
            var freight=hull.Find(truck.Vehicle.Build+"_Freight");
            Check(freight && freight.gameObject.activeSelf==loaded,"wrong load for dismount check");
            var cases=freight.GetComponent<MeshFilter>().sharedMesh.bounds;
            Check(hips && seat && Vector3.Distance(hips.position,seat.position+hull.up*.10f)<.01f,
                "passenger missed his numbered seat before unloading");
            var gate=hull.Find(truck.Vehicle.Build+"_Gate");
            var back=-truck.Leader.Facing;
            void Riding()
            {
                var take=view.WatchTake(man);
                var butt=view.RifleButt(man);
                if (loaded)
                {
                    Check(!cases.Contains(freight.InverseTransformPoint(butt)),"seated rifle stock inside freight");
                    return;
                }
                float gap=Vector3.Dot(butt-gate.position,hull.up);
                Check(take.take.StartsWith("ride-") && Mathf.Abs(gap)<.01f && view.SupportHandGap(man)<.01f,
                    $"passenger lost the seated hold {take}, butt above deck {gap:F3} m, grip {view.SupportHandGap(man):F3} m");
            }
            Riding();
            // An open gate does not call anybody out until his own squad dismounts.
            squad.Landings=new Vector2[squad.People.Length];
            squad.UnloadStart=game.Ticks;
            for (int i=0;i<8*Production.TicksPerSecond;i++)
            {
                game.AdvancePoseClock();
                frame(at,Skirmish.Step);
                if (Vector2.Dot((gate.position-hips.position).Ground(),back)<Takes.Ankle) break;
            }
            Check(hips.position.y>seat.position.y+.10f && Vector2.Dot((gate.position-hips.position).Ground(),back)<Takes.Ankle,
                "passenger failed to stand up and walk to the gate");
            man.Aboard=false;
            man.PassageStart=-game.Ticks;
            man.Doorway=gate.position.Ground()+back;
            man.TravelWith(man.Doorway,back);
            var row=(seat.position-gate.position).Ground();
            var across=(row-back*Vector2.Dot(row,back)).normalized;
            var legs=new[] { hips,left.parent,right.parent,left,right };
            bool crossed=false,landed=false;
            float sole=Takes.Ankle*view.WatchBody(man).lossyScale.y;
            for (int i=0;i<truck.Stats.PassageTicks;i++)
            {
                frame(at,Skirmish.Step);
                if (i+1==truck.Stats.LandingTicks)
                {
                    var pose=view.WatchTake(man);
                    Check(Array.Exists(Takes.Shared.Named("leap"),a =>
                    {
                        var act=Takes.Shared.Acts[a];
                        return Takes.Shared.Clips[act.Clip].Name==pose.take && Mathf.Abs(pose.time*Takes.Fps-act.Mark)<.01f;
                    }),"tailgate touchdown missed the first walking tick "+pose);
                }
                if (loaded)
                    foreach (var joint in legs)
                        Check(!cases.Contains(freight.InverseTransformPoint(joint.position)),
                            $"{joint.name} entered the freight at passage tick {i+1}");
                crossed|=Vector2.Dot(hips.position.Ground()-gate.position.Ground(),back)>=0 && hips.position.y>gate.position.y;
                if (crossed && !landed && hips.position.y<gate.position.y)
                {
                    Check(Vector2.Distance(left.position.Ground(),hips.position.Ground())<RoadUser.Shoulder &&
                        Vector2.Distance(right.position.Ground(),hips.position.Ground())<RoadUser.Shoulder,
                        $"boot left behind during the drop at passage tick {i+1}");
                    landed=Down(left) && Down(right);
                    if (landed) Check(Vector2.Dot(hips.position.Ground()-man.Doorway,across)>=RoadUser.Shoulder-.001f,
                        $"passenger landed in the opposite row's clearance, {Vector2.Dot(hips.position.Ground()-man.Doorway,across):F3} m from the middle, "+
                        $"loaded {loaded}, passage tick {i+1}, take {view.WatchTake(man)}");
                }
                game.AdvancePoseClock();
            }
            bool Down(Transform boot) => Mathf.Abs(boot.position.y-sole-game.Map.GroundHeight(boot.position.Ground()))<.03f;
            Check(crossed && landed && hips.position.y<gate.position.y,"passenger skipped the tailgate or missed the two-foot landing");
            var before=hips.position;
            man.ClearSeat();
            squad.Landings=null;
            frame(at,Skirmish.Step);
            Check(Vector3.Distance(before,hips.position)<Takes.Ankle,"passenger jumped as the seat was released");

            // He counts as aboard well before his hands and feet have cleared the gate.
            int start=game.Ticks,span=truck.Stats.PassageTicks;
            man.Carrier=truck;
            man.Seat=0;
            man.Doorway=gate.position.Ground()+back;
            man.TravelWith(man.Doorway,-back);
            man.PassageStart=start;
            var seated=seat.position+hull.up*.10f;
            for (int i=0;i<span+8*Production.TicksPerSecond;i++)
            {
                if (i==truck.StepTicks) man.SeatPassenger(truck,0,game.Ticks,start);
                if (i==span) man.PassageStart=0;
                frame(at,Skirmish.Step);
                if (i==span/2)
                {
                    var climb=view.WatchTake(man);
                    Check(climb.take.StartsWith("board"),"passenger skipped the climb "+climb);
                    var paused=hips.position;
                    frame(at,0);
                    Check(view.WatchTake(man)==climb && Vector3.Distance(hips.position,paused)<.001f,
                        "paused boarding moved the passenger");
                }
                if (i==span-1) Check(hips.position.y>gate.position.y && Vector3.Distance(hips.position,seated)>Takes.Ankle,
                    "passenger missed the deck or jumped straight to his seat");
                if (loaded && i>=span)
                    foreach (var joint in legs)
                        Check(!cases.Contains(freight.InverseTransformPoint(joint.position)),
                            $"{joint.name} entered the freight on the way to the bench at tick {i}");
                game.AdvancePoseClock();
            }
            Check(Vector3.Distance(hips.position,seated)<.01f,"passenger never settled on his own bench");
            Riding();
        }

        static void LastTube(Skirmish game,FieldView view,System.Action<Vector2,float> frame)
        {
            var at=new Vector2(142,158);
            var team=game.StageCheck(1,Role.AirDefense,at);
            var gunner=team.Leader;
            Check(--gunner.BlastAmmo==1,"missing first missile");
            frame(at,Skirmish.Step);
            Check(!view.WatchWeapon(gunner).loose,"spare missile already in hand");
            Check(--gunner.BlastAmmo==0,"missing last missile");
            frame(at,Skirmish.Step);
            frame(at+Vector2.up*100,0);
            frame(at,0);
            Check(!view.WatchWeapon(gunner).loose && !view.WatchWeapon(team.People[1]).loose,
                "a spent launcher put a spare in someone's hand");
            gunner.BlastAmmo++;
            frame(at,Skirmish.Step);
            Check(!view.WatchWeapon(gunner).loose,"resupply left a loose tube");
        }

        static void March(Skirmish game,FieldView view,Camera lens,System.Action<Vector2,float> frame)
        {
            var library=Takes.Shared;
            Dressing(library);
            foreach (string name in new[]{"kneel-easy","kneel-sit","rise-easy","boot"})
            {
                var choices=library.Named(name);
                Check(choices.Length>0,"missing rest movement "+name);
                foreach (int index in choices)
                {
                    var act=library.Acts[index];
                    Check(act.From<=act.Enter && act.Enter<=act.Mark && act.Mark<act.To && act.To<=library.Clips[act.Clip].Count,
                        "invalid contact or end frame for "+library.Clips[act.Clip].Name);
                }
            }
            var start=new Vector2(142,197);
            var team=game.StageCheck(1,Role.Line,start);
            var men=team.People;
            var previous=new bool[men.Length,2];
            var steps=new int[men.Length,2];
            var sounds=new int[men.Length,2];
            var idle=new HashSet<string>();
            var passing=new HashSet<(string take,int frame)>();
            foreach (var p in men)
            {
                p.Previous=p.Position=start+Vector2.right*(p.Slot-2);
                p.PreviousFacing=p.Facing=Vector2.up;
            }
            frame(start,Skirmish.Step);
            foreach (var p in men) idle.Add(view.WatchTake(p).take);
            Check(idle.Count>=2,"the whole squad waited in the same pose");

            var waiting=Array.ConvertAll(men,view.WatchRest);
            float close=lens.orthographicSize;
            lens.orthographicSize=50;
            frame(start,0);
            lens.orthographicSize=close;
            frame(start,0);
            foreach (var p in men) Check(view.WatchRest(p)==waiting[p.Slot],
                $"soldier {p.Slot}'s rest changed on a paused zoom");
            lens.orthographicSize=50;
            frame(start,0);
            for (int tick=0;tick<5;tick++) frame(start,4*Skirmish.Step);
            foreach (var p in men)
            {
                // No choice yet (0) can become standing ease while time passes in overview.
                var rest=view.WatchRest(p);
                var prior=waiting[p.Slot];
                Check(rest==prior || prior==0 && rest==Takes.Use.Ease,
                    $"soldier {p.Slot}'s rest changed from {prior} to {rest} in overview");
                waiting[p.Slot]=rest;
                float height=view.OverviewScale(p);
                Check(rest switch {
                    Takes.Use.Sit=>height is >.4f and <.6f,
                    Takes.Use.EaseKneel=>height is >.6f and <.85f,
                    _=>height>.85f
                },$"overview changed {rest} into a figure at {height:P0} height");
            }
            lens.orthographicSize=close;
            frame(start,0);
            foreach (var p in men) Check(view.WatchRest(p)==waiting[p.Slot],
                $"soldier {p.Slot}'s rest changed from {waiting[p.Slot]} to {view.WatchRest(p)} on return from overview");

            // Everyone hears the same order. Follow each boot onto the ground
            // independently as they accelerate, brake and turn on the spot.
            void Step(int tick)
            {
                game.AdvancePoseClock();
                float speed=tick<40 ? 1.5f : tick<80 ? 4.65f : 0;
                foreach (var p in men)
                {
                    p.Previous=p.Position;
                    p.PreviousFacing=p.Facing;
                    p.Facing=tick<95 ? Vector2.up : Vector2.right;
                    p.Velocity=p.Facing*speed;
                    p.Position+=p.Velocity*Skirmish.Step;
                    p.Duty=speed>0 ? Duty.Moving : Duty.Waiting;
                }
            }
            for (int tick=0;tick<120;tick++)
            {
                Step(tick);
                var at=team.Leader.Position;
                frame(at,Skirmish.Step);
                foreach (var p in men)
                {
                    if (tick==62)
                    {
                        var pose=view.WatchTake(p);
                        passing.Add((pose.take,Mathf.RoundToInt(pose.time*Takes.Fps)));
                    }
                    var rig=view.WatchBody(p);
                    Check(Vector2.Distance(rig.position.Ground(),p.Position)<.35f,"moving body left its soldier");
                    for (int i=0;i<2;i++)
                    {
                        var plant=view.WatchSupport(p,i==1).point;
                        int contacts=view.Footfalls(p,i==1);
                        Check(contacts<=1,"a boot registered twice in one step");
                        if (tick is >=20 and <80)
                        {
                            bool landed=plant.HasValue && !previous[p.Slot,i];
                            Check(!view.PassedPlant(p,i==1) && contacts==(landed ? 1 : 0),
                                $"soldier {p.Slot} boot {i} at tick {tick} landed={landed} sounds={contacts}");
                            if (landed) ++steps[p.Slot,i];
                            sounds[p.Slot,i]+=contacts;
                        }
                        previous[p.Slot,i]=plant.HasValue;
                    }
                }
                if (tick is 33 or 63 or 83 or 100)
                {
                    var lead=team.Leader;
                    var before=view.WatchTake(lead);
                    var plant=view.WatchSupport(lead,true);
                    frame(at,0);
                    Check(before==view.WatchTake(lead) && plant==view.WatchSupport(lead,true) &&
                        view.Footfalls(lead,true)==0 && view.Footfalls(lead,false)==0,
                        "pause changed the take, moved a boot or repeated a footfall");
                }
            }
            Check(passing.Count>=2,"the whole squad marched in lockstep");
            foreach (var p in men)
                Check(steps[p.Slot,0]>=2 && steps[p.Slot,1]>=2 && sounds[p.Slot,0]>=2 && sounds[p.Slot,1]>=2 &&
                    Vector2.Dot(-view.WatchBody(p).forward.Ground(),p.Facing)>.9f,
                    $"soldier {p.Slot} missed a plant or the turn after stopping");

            // At 4× a boot can land and leave again between pictures.
            int between=0;
            for (int tick=0;tick<80;tick+=4)
            {
                for (int j=0;j<4;j++) Step(tick+j);
                frame(team.Leader.Position,4*Skirmish.Step);
                foreach (var p in men)
                for (int i=0;i<2;i++)
                {
                    bool down=view.WatchSupport(p,i==1).point.HasValue;
                    bool passed=!down && !previous[p.Slot,i] && view.PassedPlant(p,i==1);
                    bool landed=down && !previous[p.Slot,i];
                    int contacts=view.Footfalls(p,i==1,passed);
                    Check(contacts==(landed || passed ? 1 : 0),
                        $"4× soldier {p.Slot} boot {i} at tick {tick+4} landed={landed} passed={passed} sounds={contacts}");
                    if (passed) ++between;
                    previous[p.Slot,i]=down;
                }
            }
            Check(between>0,"4× march never passed a complete footstep between pictures");

            // Stand watch after the march. A change inside the watch sector needs only a glance.
            team.OrderedStance=Stance.Stand;
            foreach (var p in men)
            {
                p.Previous=p.Position;
                p.Velocity=default;
                p.Duty=Duty.Waiting;
                p.Stance=Stance.Stand;
            }
            var guard=team.Leader;
            var sentry=view.Watched(guard).Act;
            void Watch(float degrees,int ticks)
            {
                guard.Facing=guard.PreviousFacing=(Quaternion.AngleAxis(degrees,Vector3.up)*Vector3.forward).Ground();
                for (int i=0;i<ticks;i++)
                {
                    game.AdvancePoseClock();
                    frame(guard.Position,Skirmish.Step);
                }
            }
            Watch(0,40);
            var forward=sentry.Facing;
            Watch(40,20);
            float glance=sentry.Look;
            Watch(-40,20);
            Check(glance>sentry.Look && Quaternion.Angle(forward,sentry.Facing)<20,"watch turned his feet or never looked across");
            Watch(110,40);
            Check(Vector2.Dot((sentry.Facing*Vector3.back).Ground(),guard.Facing)>.9f,"watch ignored a turn beyond his shoulders");
        }

        static void Landings(Skirmish game,FieldView view,System.Action<Vector2,float> frame)
        {
            var at=new Vector2(125.5f,139.5f);
            var map=game.Map;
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

            // Follow a visible man through the hit, fall and landing,
            // with the same simulation samples at two display rates.
            var squad=game.StageCheck(1,Role.Line,at);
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
                foreach (int hz in new[]{30,60})
                {
                    var p=squad.People[(prone ? 2 : 0)+(hz==30 ? 0 : 1)];
                    p.Previous=p.Position=at;
                    p.Stance=prone ? Stance.Prone : Stance.Stand;
                    p.Seen=new Sighting(9001,game.Ticks,"Lookout",at+Vector2.right*20,Vector2.left,Role.Line);
                    frame(at+Vector2.right*50,Skirmish.Step);
                    frame(at,Skirmish.Step);
                    var joints=view.WatchBody(p).GetComponentsInChildren<Transform>(true);
                    Transform Bone(string name) => Array.Find(joints,b=>b.name==name);
                    var hips=Bone("Hips");
                    var wrist=Bone("HandL");
                    var toe=Bone("ToeL");
                    var pad=Bone("PadL");
                    var shoulder=Bone("ClavicleL");
                    Check(hips && wrist && toe && pad && shoulder,"missing fall joints");
                    var start=hips.position;
                    var a=shoulder.localRotation;
                    var b=wrist.localRotation;
                    var c=toe.localRotation;
                    var d=pad.localRotation;
                    p.ResolveInjury(map,true,0,game.Ticks,Vector2.right);
                    for (int i=1;i<=3*hz;i++)
                    {
                        if ((i-1)*Production.TicksPerSecond/hz!=i*Production.TicksPerSecond/hz) game.AdvancePoseClock();
                        frame(at,1f/hz);
                        if (i!=hz*2/5) continue;
                        var hold=wrist.position;
                        var foot=toe.rotation;
                        frame(at,0);
                        Check((hold-wrist.position).sqrMagnitude<1e-8f && Quaternion.Angle(foot,toe.rotation)<.1f,
                            "pause moved a falling limb");
                    }
                    var seat=hips.position;
                    var hand=wrist.position;
                    var tip=toe.position;
                    Check(p.Health==Condition.Dead && seat.y-map.Elevation(at)<.5f &&
                        (seat.Ground()-at).sqrMagnitude<1,
                        $"fall left the soldier suspended or off his mark: prone {prone}, {hz} Hz, {p.Health}, "+
                        $"hips {seat.y-map.Elevation(at):F2} m up and {(seat.Ground()-at).magnitude:F2} m away, take {view.WatchTake(p)}");
                    if (!prone)
                    {
                        Check(start.y-seat.y>.3f,"pelvis did not drop");
                        Check(Quaternion.Angle(a,shoulder.localRotation)>1 && Quaternion.Angle(b,wrist.localRotation)>1 &&
                            Quaternion.Angle(c,toe.localRotation)>1 && Quaternion.Angle(d,pad.localRotation)>1,
                            "clavicle, wrist, toe or pad stayed locked");
                    }
                    Check((hand-Bone("HandR").position).sqrMagnitude>.005f &&
                        (hand-Bone("Head").position).sqrMagnitude>.014f,"hands folded into each other or head");
                    for (int i=1;i<=hz;i++)
                    {
                        if ((i-1)*Production.TicksPerSecond/hz!=i*Production.TicksPerSecond/hz) game.AdvancePoseClock();
                        frame(at,1f/hz);
                    }
                    float shift=Mathf.Max((hand-wrist.position).magnitude,
                        Mathf.Max((tip-toe.position).magnitude,(seat-hips.position).magnitude));
                    Check(shift<.0001f,$"settled body drifted {shift*1000:F4} mm (prone={prone}, {hz} Hz)");
                    frame(at+Vector2.right*50,0);
                    frame(at,0);
                    Check((seat-hips.position).sqrMagnitude<1e-7f && (hand-wrist.position).sqrMagnitude<1e-7f &&
                        (tip-toe.position).sqrMagnitude<1e-7f,"settled body jumped on returning from offscreen");
                }
            }
        }

        static void Temperaments(Section team,Battlefield map)
        {
            var sentry=new Person("Watch",team,team.Leader.Position+Vector2.up*4,8,0) { Duty=Duty.Holding, FireUntil=40 };
            foreach (var member in team.People)
                Check(new Motion(member,0,0).Temper==member.Temper,"motion lost a recruit's disposition");
            var recruit=new FieldView.Individual(sentry.Key);
            float Tuck(int tick) => FieldView.Flinch(new Motion(sentry,0,tick),recruit);
            Check(Tuck(10)==0,"spontaneous impact reaction");
            sentry.Suppress(Vector2.right,.12f,10);
            float peak=Tuck(15);
            sentry.Suppress(Vector2.right,.12f,15);
            Check(peak>.75f && Tuck(15)==peak && Tuck(33)==0,"startle lost, repeated or stuck while aiming");
            sentry.Suppress(Vector2.right,.12f,51);
            Check(Tuck(56)==peak,"fresh impact after recovery ignored");
            foreach (var duty in new[]{Duty.Assisting,Duty.Carrying})
            {
                sentry.Duty=duty;
                Check(Tuck(56)==peak && Tuck(74)==0,"rescue lost the near miss or stayed ducked");
            }
            sentry.Duty=Duty.Holding;
            // DiveUntil alone also covers waiting flat for the burst.
            sentry.Stance=Stance.Crouch;
            sentry.Dive(map,sentry.Position+Vector2.right,60,56);
            Check(new Motion(sentry,0,56).Diving && Tuck(56)==0,"double reaction during dive");
            int back=sentry.DiveUntil;
            sentry.Sheltered=true;
            sentry.Stance=Stance.Crouch;
            sentry.NextRound=back+20;
            sentry.Acquire(team.Leader,back);
            var tucked=new Motion(sentry,1,back+1);
            sentry.Acquire(team.Leader,back+12);
            var risen=new Motion(sentry,1,back+13);
            Check(tucked.Ducked && !tucked.Aiming && risen.Aiming && !risen.Ducked,
                "held sighting prevented settling or returning to the watch");
        }

        static void Movement(Battlefield map,Vector2 start)
        {
            var launcher=new Section(0,1,Role.AntiArmor,"Launch",start,-1,map,0).Leader;
            launcher.Team.OrderedStance=Stance.Stand;
            Check(new Motion(launcher,1,0,forView:true).HoldStance &&
                !new Motion(launcher,1,0).HoldStance,"ordered stance lost or exposed outside the view");
            launcher.Team.OrderedStance=null;
            Check(!new Motion(launcher,1,0,forView:true).HoldStance,"rest stayed disabled after clearing the stance");
            launcher.Stance=Stance.Prone;
            launcher.Duty=Duty.SeekingShelter;
            launcher.FireUntil=30;
            Check(new Motion(launcher,1,31,forView:true).Stance==Stance.Crouch,"lost the knee after launch");
            launcher.Strain=1;
            var pinned=new Motion(launcher,1,32,forView:true);
            Check(pinned.Stance==Stance.Prone && pinned.Ducked && !pinned.Firing,"pinned launcher stayed up after firing");
            launcher.Strain=0;
            Check(new Motion(launcher,1,50,forView:true).Stance==Stance.Prone,"expired knee hold resumed after pressure lifted");

            var p=new Section(0,1,Role.Line,"Motion",start,-1,map,0).Leader;
            // A run to where the trench still goes fits here, but the leading arm would pass
            // through its end. He goes down where he is. Extend it and try again.
            var bank=new Battlefield(map.Layout);
            bank.Excavate(start-Vector2.up*2,start+Vector2.up*1.7f);
            var watcher=new Section(0,1,Role.Line,"Bank",start,-1,bank,0);
            foreach (var other in watcher.People) other.Previous=other.Position=start-Vector2.up*(2*other.Slot);
            var guard=watcher.Leader;
            guard.InTrench=true;
            bool InPlace(int tick) => guard.DiveGoal==guard.Position && guard.DropBy==0 && guard.DiveUntil>tick && guard.Stance==Stance.Prone;
            void Up(int tick) { guard.Stance=Stance.Stand; guard.Change=new(Stance.Stand); guard.DiveUntil=tick; }
            guard.Dive(bank,start-Vector2.up,50,10);
            Check(InPlace(10),"dived through a closed end");
            Up(15);
            // The long dive's midpoint is in the first cut and its landing in the second.
            bank.Excavate(start+Vector2.up*3.5f,start+Vector2.up*5);
            guard.Dive(bank,start-Vector2.up,55,15);
            Check(InPlace(15),"dived across a bank between separate trenches");
            Up(16);
            watcher.LastOrder=watcher.MarchOrder=watcher.TrenchOrder=1;
            guard.MarchGoal=start+Vector2.up;
            Check(guard.Accept(bank,guard.MarchGoal,1),"refused the nearby post");
            guard.Step(bank,16);
            Check(guard.FollowingTrench && !guard.InTrench,"expected a moving trench guard");
            guard.Dive(bank,start-Vector2.up,57,17);
            Check(guard.DropBy==0 && guard.DiveGoal.y<start.y+1.7f,"moving guard dived over the bank");
            Up(18);
            guard.KnockDown(bank,Vector2.up,1.2f,18);
            int recover=guard.DiveUntil;
            var stopped=new Motion(guard,1,18);
            Check(recover>18 && guard.DiveGoal==guard.Position && stopped.Blast.Push>0 && stopped.Blast.Travel==0,
                "blocked knockdown lost its impact or crossed a bank");
            bank.Excavate(start+Vector2.up*1.7f,start+Vector2.up*3.5f);
            watcher.People[1].Position=start+Vector2.up;
            Up(recover);
            guard.Dive(bank,start-Vector2.up,recover+40,recover);
            Check(InPlace(recover),"dived through a neighbour");
            Up(recover+1);
            watcher.People[1].Position=start-Vector2.up*2;
            guard.Dive(bank,start-Vector2.up,recover+50,recover+1);
            Check(guard.DiveUntil>recover+1 && guard.DropBy>recover+1 && guard.DiveGoal.y>start.y+2 && new Motion(guard,1,recover+1).Blast.Push==0,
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
            // He drops at the near miss, so he has as long as the table gives a man in his posture.
            for (int tick=1;tick<=Posture.TurnTicks(p.Stance,180);tick++)
            {
                var before=p.Facing;
                p.Step(map,tick);
                Check(Vector2.Angle(before,p.Facing)<=Posture.Pace(p.Stance)+.1f,"instant stationary turn");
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
                Check(Vector2.Angle(heading,p.Facing)<=Posture.Pace(p.Stance)+.1f,"instant walking turn");
                if (velocity.y>0)
                    Check((velocity-p.Velocity).magnitude<=.46f,
                        $"did not brake before reversing: from {velocity:F3} to {p.Velocity:F3} m/s in one tick, {p.Stance}, tick {tick-111} after the order");
            }
            Check(!p.Walking && (start-p.Position).sqrMagnitude<.01f,"reversal lost destination");
        }

        // One battle seen straight from above, close up and from far away. Each scene goes on where the one before it stopped.
        sealed class CloseUp
        {
            readonly Vale flat;
            readonly Vector2 center;
            readonly Skirmish game;
            readonly CheckView stage;
            readonly FieldView view;
            readonly Camera lens;
            readonly Transform root;
            readonly List<Person> people=new();
            // The house and the enemy that several scenes share, and the last tick somebody on the stairs has lived through.
            Structure farm;
            Person target;
            int entryTick;

            internal CloseUp(Vale flat,Vector2 center,Skirmish game,CheckView stage)
            {
                (this.flat,this.center,this.game,this.stage)=(flat,center,game,stage);
                (view,lens,root)=(stage.View,stage.Lens,stage.Root);
            }

            internal void Run()
            {
                OpeningRoster();
                TerraceAndStairs();
                CarriedOutOfSight();
                ProneContacts();
                PickupAndDrag();
                AidAndLimp();
                WindowPosts();
                TankOutOfSight();
                RiflemanOutOfSight();
                MortarPacks();
                BlastAndTrenchLip();
                InterruptedReload(game,view,Frame);
                InterruptedDraw(game,view,Frame);
                March(game,view,lens,Frame);
                Landings(game,view,Frame);
                GunSupport(game,view,Frame);
                FirstAim(game,view,Frame);
                Gunners(game,view,Frame);
                LastTube(game,view,Frame);
                TeamSights(flat,root,lens);
                Dismount(game,view,Frame,true);
                Dismount(game,view,Frame,false);
            }

            // Metres from the middle of the picture to its upper edge: soldiers with their rigs, and the overview without.
            const float Close=8,Far=50;

            void Frame(Vector2 at,float dt=1f/60) => stage.Frame(at,dt);

            void Frame(float size,Vector2 at,float dt=1f/60)
            {
                lens.orthographicSize=size;
                Frame(at,dt);
            }

            bool Drawn(Transform body) => body.gameObject.activeInHierarchy &&
                Array.Exists(body.GetComponentsInChildren<Renderer>(),
                    r=>r.enabled && !r.forceRenderingOff && (lens.cullingMask & (1<<r.gameObject.layer))!=0);

            void Carry(Person who,Person by,Vector2 at,Vector2 from,float progress=1)
            {
                who.Position=who.Previous=at;
                by.Position=by.Previous=from;
                who.Health=Condition.Unable;
                by.Assist(game.Map,who);
                Check(who.Helper==by,"could not stage observer carry");
                by.StagePickup(game.Ticks,progress);
            }

            // Prop points down the bore along -Z. Measure the signed rise from a settled shot.
            bool Kicked(Person man,Transform gun,float before)
            {
                float rise=Mathf.Asin(before)-Mathf.Asin(gun.forward.y);
                return rise>0 && Mathf.Abs(rise-FieldView.FirstShotPitch(man,Skirmish.Step))<.2f*Mathf.Deg2Rad;
            }

            // StageShot bypasses the fire gate. Draw every tick leading up to the first legal shot.
            void AimUntilReady(Person man,Person contact)
            {
                for (int i=0;i<80;i++)
                {
                    man.PreviousFacing=man.Facing;
                    man.Acquire(contact,game.Ticks);
                    man.Settle(game.Ticks);
                    if (man.ReadyToFire(game.Ticks)) return;
                    Frame(man.Position,Skirmish.Step);
                    game.AdvancePoseClock();
                }
                Check(false,$"Rifleman {man.Key} never got ready to fire");
            }

            // Start with the opening roster, then jump to a mix of offscreen
            // reinforcements and groups arriving on the very frame of the pan.
            void OpeningRoster()
            {
                view.SyncGroups();
                Frame(game.Foe.Yard);
                int initial=root.childCount;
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
                    var body=view.WatchBody(p);
                    Check(body && body.position==point && point.Ground()==p.Position && Mathf.Abs(point.y-game.Map.Elevation(p.Position))<.15f &&
                        Vector2.Dot(-body.forward.Ground(),p.Facing)>.99f,
                        "misplaced on first view "+who);
                    Check(Drawn(body),"hidden on first view "+who);
                    if (!p.Team.Stats.Human) continue;
                    var army=game.Rules.FactionFor(p.Team.Side);
                    var worn=FieldView.LoadUniform(p.Member.UniformFor(army,p.Team.Role,p.Slot).skin);
                    Check(Array.Exists(body.GetComponentsInChildren<SkinnedMeshRenderer>(true),s=>s.sharedMesh==worn.near) &&
                        Array.Exists(body.GetComponentsInChildren<SkinnedMeshRenderer>(true),s=>s.sharedMesh==worn.far),
                        $"{who} does not hold his {p.PersonalWeapon.Name}");
                    var take=view.WatchTake(p);
                    var hips=Named(body,"Hips");
                    Check(hips && (hips.parent.position-body.position).sqrMagnitude<1e-6f &&
                        Quaternion.Angle(hips.parent.rotation,body.rotation)<.1f,"tilted soldier rig "+who);
                    // A man sitting on his heel is lower than one kneeling tall.
                    float error=Vector3.Distance(hips.position,view.TakeHips(p));
                    Check((take.use&(Takes.Use.Kneel|Takes.Use.KneelAim|Takes.Use.EaseKneel))!=0 && error<=.03f,
                        $"unposed on first view {who}, {take} hip error {error:F3} m");
                    if (p.Team.Side>0 && p.Team.Role==Role.Line && p.Slot==0)
                    {
                        var weapon=Named(body,"Prop");
                        var posed=FieldView.PropTip(p.MemberRole,game.Own.Faction,weapon);
                        var firstShot=new Shot(point,point+Vector3.forward*10,p.Team.Side,game.Ticks,true,true,
                            Weapon.Rifle,Strike.Person,p.Team.Id,slot:p.Slot);
                        Check(view.LaunchPoint(firstShot)==posed && FieldView.PropTip(p.MemberRole,game.Own.Faction,weapon)==posed,
                            "first muzzle lookup lost or resampled the crouched pose");
                    }
                }
                int parts=root.hierarchyCount;
                Frame(center);
                Check(root.hierarchyCount==parts,"additional models built after the first view");
            }

            // A camera cut must keep the person's floor even when the
            // overview replaces the animated rig with a batched mesh.
            void TerraceAndStairs()
            {
                farm=new Structure(game.Structures.Count,"Farm","Orchard",new Vector2(210,211),0,3.6f,
                    game.Map.Routes,game.Map.Yard);
                game.Map.Structures.Add(farm);
                var (residents,group)=game.Stage(1,Role.Sniper,farm.Door);
                // Each man climbs alone. Entering may leave his feet on the step for one tick,
                // but repeating a position on the same level after that means a stall or a loop.
                var visited=new HashSet<(Person,Vector2,float,bool)>();
                bool Climbing(Person man) => !man.AtPost && visited.Add((man,man.Position,man.Lift,man.Inside));
                var upstairs=residents.Leader;
                Check(upstairs.Hold(game.Map,farm,1) && farm.IsRoof(upstairs.Post),"could not enter the terrace");
                for (int tick=1;Climbing(upstairs);++tick)
                    upstairs.Step(game.Map,tick);
                Check(upstairs.AtPost && upstairs.Lift>0,
                    $"resident at {upstairs.Position}, {upstairs.Duty}, {upstairs.IndoorPosition}, lift {upstairs.Lift}, pending {upstairs.TravelPending}");
                float floor=game.Map.Natural(farm.Center)+farm.Floor+upstairs.Lift;
                Frame(farm.Center);
                float close=view.Member(group,upstairs.Slot).y;
                Frame(Far,farm.Center);
                float wide=view.Member(group,upstairs.Slot).y;
                Check(Mathf.Abs(close-floor)<.15f && Mathf.Abs(wide-floor)<.15f,
                    $"upper-floor anchor at {close}/{wide} instead of {floor} across zoom");
                Frame(Close,farm.Center);
                var roofGuard=view.WatchBody(upstairs);
                Check(roofGuard && Drawn(roofGuard),"missing terrace rig before ejection");
                var roofHips=Named(roofGuard,"Hips");
                var fell=upstairs.Position;
                upstairs.ResolveInjury(game.Map,true,0,game.Ticks,Vector2.right);
                Frame(upstairs.Position);
                // He stays on the floor where he fell, in the close view and in the wide one.
                var there=fell.World(floor);
                Check(upstairs.Health==Condition.Dead && upstairs.Inside && (upstairs.Position-fell).sqrMagnitude<.01f && !farm.Holders.Contains(upstairs),
                    $"killed on the terrace he lies at {upstairs.Position} instead of {fell}, inside {upstairs.Inside}");
                Check(roofHips && Drawn(roofGuard) && (roofHips.position-there).sqrMagnitude<1,
                    $"first fatal pose at {(roofHips ? roofHips.position : default)} instead of {there}");
                Frame(Far,upstairs.Position,0);
                Check((view.Member(group,upstairs.Slot)-there).sqrMagnitude<.0225f,$"overview moved the casualty to {view.Member(group,upstairs.Slot)} from {there}");

                var survivor=residents.People[1];
                survivor.Position=survivor.Previous=farm.Door;
                Check(survivor.Hold(game.Map,farm,1),"survivor refused entry");
                entryTick=farm.DoorFreeAt;
                lens.orthographicSize=Close;
                var treads=new HashSet<float>();
                while (Climbing(survivor))
                {
                    survivor.Previous=survivor.Position;
                    survivor.PreviousFacing=survivor.Facing;
                    survivor.Step(game.Map,++entryTick);
                    Frame(farm.Center,Skirmish.Step);
                    if (survivor.Lift<=0 || survivor.Lift>=Structure.Upstairs) continue;
                    var here=view.Member(group,survivor.Slot).Ground();
                    var stairs=new FieldView.StepRun(game.Map,farm,here,survivor.Lift);
                    if (stairs.Weight<.99f) continue;
                    for (int side=0;side<2;side++)
                    {
                        if (view.WatchSupport(survivor,side==1).point is not Vector3 foot) continue;
                        float height=stairs.Floor(stairs.Distance+Vector2.Dot(foot.Ground()-here,stairs.Along));
                        Check(Mathf.Abs(foot.y-height)<.03f,
                            $"boot missed the stair under it at tick {entryTick}, side {side}, boot {foot.y:F4}, tread {height:F4}, lift {survivor.Lift:F4}");
                        treads.Add(height);
                    }
                }
                Check(survivor.AtPost && farm.IsRoof(survivor.Post) && treads.Count>=2,
                    "relief missed the stairs or terrace");
                Frame(farm.Center);
                var survivorRig=view.WatchBody(survivor);
                Check(Mathf.Abs(survivorRig.position.y-floor)<.15f,
                    $"relief stayed at {survivorRig.position.y} after climbing to the roof at {floor}");
                var hipsAfterFall=Named(survivorRig,"Hips");
                var beforeFall=hipsAfterFall.position;
                survivor.ResolveInjury(game.Map,true,1,game.Ticks,Vector2.right);
                Frame(farm.Center);
                Check(survivor.Health==Condition.Unable && survivor.Inside,
                    $"injury ejected casualty {survivor.Key}, {survivor.Health}, inside {survivor.Inside}");
                Check(hipsAfterFall.position.y>=floor-.15f,
                    $"casualty {survivor.Key} hips {beforeFall} to {hipsAfterFall.position} below roof {floor}, "+
                    $"lift {survivor.Lift}, rig {survivorRig.position}, anchor {view.Member(group,survivor.Slot)}");
                survivor.Eject(game.Map,entryTick);
                var outside=survivor.Position.World(game.Map.Elevation(survivor.Position));
                Frame(survivor.Position,0);
                Check(Drawn(survivorRig) && (hipsAfterFall.position-outside).sqrMagnitude<1,
                    "paused casualty inherited the roof after ejection");
                Frame(Far,survivor.Position,0);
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
            }

            // Reveal sees [J,X,P,Q,H], direct sight [J,P,Q]. Index 2
            // would put P on Q's helper J, close enough to pass the reach check.
            void CarriedOutOfSight()
            {
                while (game.Ticks<Person.LiftTicks) game.AdvancePoseClock();
                foreach (var team in game.Teams(-1)) team.Isolated=true;
                var squad=game.StageCheck(-1,Role.Guard,center+Vector2.up*4).People;
                var patient=squad[2];
                var helper=squad[4];
                squad[1].SightAt(0).NextLook=helper.SightAt(0).NextLook=game.Ticks+1;
                Carry(patient,helper,center,center+Vector2.right);
                Carry(squad[3],squad[0],center+Vector2.left+Vector2.up,center+Vector2.left);
                lens.orthographicSize=21;
                Frame(center);
                Check(view.DisplayedAlpha(patient.Key,out _)>0,"missing revealed patient");
                var carried=view.WatchBody(patient);
                Check(carried && Drawn(carried),"reveal dropped patient before the first sight sample");
                var pelvis=Named(carried,"Hips");
                bool OnHelper(Person by)
                {
                    if (view.DisplayedAlpha(by.Key,out _)<=0) return false;
                    var body=view.WatchBody(by);
                    if (!body || !Drawn(body)) return false;
                    return Drawn(carried) && pelvis && view.OnShoulder(patient,by);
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
                Carry(patient,replacement,landing,landing+Vector2.up,0);
                Frame(center,0);
                Check(!Drawn(carried),"a paused pickup exposed the patient without support");
                view.RevealEnemies=true;
                HoldPose(grounded,"reacquiring support during pause skipped the pickup");

                replacement.StagePickup(game.Ticks,.5f);
                Frame(center);
                var midway=pelvis.position;
                HoldPose(midway,"paused lift moved the patient");
                replacement.StagePickup(game.Ticks,1);
                Frame(center);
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
                var rings=new List<(Vector3 at,float alpha,int side)>();
                view.ShownContacts(rings);
                var ring=rings.Find(r=>(r.at.Ground()-loweringAt.Ground()).sqrMagnitude<.09f);
                Check(ring.alpha>0 && ring.at.Ground()!=landing,"the contact ring reached the landing before the patient");
                Check(ring.side==patient.Team.Side,"the patient lost their army during set-down");
                var other=squad[3];
                Check(view.DisplayedAlpha(other.Key,out var otherSeat)>0,"missing second carried patient");
                var second=view.WatchBody(other);
                Check(second && Drawn(second),"second patient hidden with the helper in sight");
                var otherHips=Named(second,"Hips");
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
            }

            // Follow one imported rig through both skin levels and the
            // instanced overview. Compare actual contacts after the final pose.
            void ProneContacts()
            {
                var prone=people[0];
                prone.Previous=prone.Position;
                prone.Stance=Stance.Prone;
                prone.Duty=Duty.Resting;
                Frame(Close,farm.Center);
                Frame(prone.Position);
                var figure=view.WatchBody(prone);
                var joints=figure.GetComponentsInChildren<Transform>();
                Transform Bone(string name) => Array.Find(joints,b=>b.name==name);
                var hip=Bone("Hips");
                var head=Bone("Head");
                var prop=Bone("Prop");
                var left=Bone("HandL");
                var right=Bone("HandR");
                bool Using(Takes.Use use) => (view.WatchTake(prone).use&use)!=0;
                void Hold(int ticks)
                {
                    for (int i=0;i<ticks;i++) Frame(prone.Position,Skirmish.Step);
                }
                Hold(16);
                var rest=hip.position;
                var face=head.rotation;
                var gripL=FieldView.GripPoint(prop,left);
                var gripR=FieldView.GripPoint(prop,right);
                bool Gripping() => (FieldView.GripPoint(prop,left)-gripL).sqrMagnitude<1e-5f &&
                    (FieldView.GripPoint(prop,right)-gripR).sqrMagnitude<1e-5f;
                float Height(Transform joint) => figure.InverseTransformPoint(joint.position).y;
                // The loaded sleeve is 5 cm thick. Check both elbows and
                // the spread of the trailing boots, even after a turn.
                bool Supported() => Height(right.parent) is >.035f and <.09f &&
                    Height(left.parent) is >.035f and <.09f;
                string Contacts() => $"{view.WatchTake(prone)}, elbow heights {Height(left.parent):F4}/{Height(right.parent):F4} m, " +
                    $"grip shifts {Vector3.Distance(FieldView.GripPoint(prop,left),gripL):F4}/{Vector3.Distance(FieldView.GripPoint(prop,right),gripR):F4} m";
                Hold(16);
                Check(Using(Takes.Use.Prone) && Vector3.Distance(hip.position,rest)<.08f && Supported(),
                    "prone idle lost the hip or elbow contact");
                // The prone rig lies obliquely to the watch direction. Turning from its hips
                // would add that slant to the glance and start an elbow pivot.
                var originalWatch=prone.Facing;
                prone.Duty=Duty.Holding;
                prone.Facing=(Quaternion.AngleAxis(16,Vector3.up)*originalWatch.World(0)).Ground();
                Hold(3);
                Check(Quaternion.Angle(head.rotation,face)>1 && Vector3.Distance(hip.position,rest)<.08f,
                    "small prone turn froze the guard or swivelled the pelvis");
                Check(Gripping() && Supported(),$"glove or elbow slipped as the shoulders turned: gloves moved {Vector3.Distance(FieldView.GripPoint(prop,left),gripL)*1000:F1} mm left and "+
                    $"{Vector3.Distance(FieldView.GripPoint(prop,right),gripR)*1000:F1} mm right (3.2 allowed), elbows at {Height(left.parent)*100:F1} cm left and {Height(right.parent)*100:F1} cm right (3.5 to 9)");
                void PauseZoom(string stage)
                {
                    var sample=view.WatchTake(prone);
                    var gaze=head.rotation;
                    var hand=left.position;
                    var hips=hip.position;
                    var leftElbow=left.parent.position;
                    var rightElbow=right.parent.position;
                    foreach (float size in new[]{17,25,Far,25,Close}) Frame(size,prone.Position,0);
                    Check(view.WatchTake(prone)==sample,"paused zoom changed the take during "+stage);
                    Check(Quaternion.Angle(gaze,head.rotation)<.1f && (hand-left.position).sqrMagnitude<1e-6f &&
                        (hips-hip.position).sqrMagnitude<1e-6f,"paused zoom moved the "+stage);
                    Check((leftElbow-left.parent.position).sqrMagnitude<1e-6f &&
                        (rightElbow-right.parent.position).sqrMagnitude<1e-6f,$"paused zoom shifted an elbow during {stage} on {sample}, "+
                        $"left {Vector3.Distance(leftElbow,left.parent.position)*1000:F1} mm, right {Vector3.Distance(rightElbow,right.parent.position)*1000:F1} mm");
                }
                PauseZoom("prone glance");

                prone.Acquire(people.Find(p=>p.Team.Side<0),game.Ticks);
                prone.LookFacing=prone.Facing;
                Frame(prone.Position,.09f);
                PauseZoom("partly raised grip");
                Hold(12);
                Check(Using(Takes.Use.ProneAim) && Vector3.Distance(hip.position,rest)<.08f && Gripping() && Supported(),
                    "taking up a held pose shifted a prone contact on "+Contacts());
                var bootL=Bone("FootL");
                var bootR=Bone("FootR");
                Check(Height(bootL) is >.03f and <.085f && Height(bootR) is >.03f and <.085f &&
                    (bootL.position-bootR.position).sqrMagnitude>.25f,$"prone boots stood up or closed together on {view.WatchTake(prone)}, "+
                    $"heights {Height(bootL):F4}/{Height(bootR):F4} m, spread {Vector3.Distance(bootL.position,bootR.position):F4} m");
                prone.Acquire(null,game.Ticks);
                void Crawl(float distance,bool startWide)
                {
                    prone.Duty=startWide ? Duty.SeekingShelter : Duty.Moving;
                    var arm=left.position-hip.position;
                    float stroke=0;
                    bool moving=false;
                    for (int i=0;i<30;i++)
                    {
                        lens.orthographicSize=(startWide ? i<3 : i==12) ? Far : Close;
                        prone.Previous=prone.Position;
                        prone.Position+=prone.Facing*distance;
                        Frame(prone.Position,Skirmish.Step);
                        if (lens.orthographicSize>8)
                        {
                            Check(view.OverviewScale(prone) is >0 and <.4f,"crawl stood up in overview");
                            continue;
                        }
                        moving|=Using(Takes.Use.Crawl);
                        Check(Height(head)<.65f && Vector2.Distance(figure.position.Ground(),prone.Position)<.2f,
                            "crawl rose or left the soldier's position after zoom");
                        stroke=Mathf.Max(stroke,Vector3.Distance(left.position-hip.position,arm));
                        if (i==19) PauseZoom("loaded palm");
                    }
                    Check(moving && stroke>.05f,"crawl carried a rigid arm along the ground");
                    prone.Duty=Duty.Resting;
                    prone.Previous=prone.Position;
                    Hold(16);
                    Check(Using(Takes.Use.Prone) && !Using(Takes.Use.Crawl) && Supported(),"stopped crawl kept pulling");
                }
                Crawl(.03f,false);
                Crawl(.004f,false);
                Crawl(.004f,true);

                prone.Duty=Duty.Waiting;
                prone.Stance=Stance.Stand;
                for (int i=0;i<40 && Height(head)<.7f;i++) Hold(1);
                var halfway=head.position;
                Check(Height(head) is >.65f and <1.3f,"rise skipped the supporting knee");
                Frame(Far,prone.Position,Skirmish.Step);
                prone.Stance=Stance.Prone;
                Frame(Close,prone.Position,0);
                Check(Vector3.Distance(head.position,halfway)<.3f,"reversing an overview rise skipped to an endpoint");
                PauseZoom("reversed descent");
                Hold(40);
                Check(Using(Takes.Use.Prone) && Height(head)<.65f,"interrupted rise never returned to ground");

                prone.Health=Condition.Unable;
                Hold(10);
                prone.ReceiveAid(1);
                Hold(20);
                rest=hip.position;
                Hold(6);
                Check(Vector3.Distance(hip.position,rest)<.08f && Supported(),"recovery shifted the prone hips on release");
                face=head.rotation;
                // Look back to the original sector instead of adding a second turn.
                prone.Facing=originalWatch;
                Hold(3);
                Check(Quaternion.Angle(face,head.rotation)>1 && Gripping(),"a lingering injury guard froze the supported turn");
                PauseZoom("recovered pose");

                // A new survey can move a stationary man without adding a trench cut.
                var beforeLip=prone.Position;
                var bowl=game.Map.Size.Center;
                prone.Position=prone.Previous=bowl+new Vector2(1.5f,.25f);
                Frame(farm.Center);
                Frame(prone.Position);
                Frame(Far,prone.Position,0);
                var flatHip=hip.rotation;
                game.ObservedCraters.Stamp(new CraterBed.Hole(bowl,2.4f));
                Frame(prone.Position,0);
                var rim=view.Member(game.Groups[prone.Team.Id],prone.Slot);
                Frame(Close,prone.Position,0);
                Check(Mathf.Abs(rim.y-game.Map.GroundHeight(prone.Position))<.01f &&
                    Mathf.Abs(figure.position.y-rim.y)<.01f && Quaternion.Angle(flatHip,hip.rotation)>2,
                    "the prone rifleman missed a newly surveyed crater lip");
                PauseZoom("crater lip");
                prone.Position=prone.Previous=beforeLip;

                // Halfway between deck and bank, the rendered triangle differs
                // from applying the cut function to the interpolated brush.
                var channel=new Vector2(Mathf.Floor(prone.Position.x),prone.Position.y);
                game.Map.Excavate(channel-Vector2.up*5,channel+Vector2.up*5);
                prone.Position=prone.Previous=channel+Vector2.right*.75f;
                prone.Facing=Vector2.up;
                Frame(farm.Center);
                Frame(prone.Position);
                var bank=figure.position;
                Hold(12);
                var crossSlope=Bone("LegL").position-Bone("LegR").position;
                Check(Mathf.Abs(crossSlope.y)>.02f,"the prone hips missed the bank");
                prone.Facing=new Vector2(.8f,.6f);
                Frame(prone.Position,.15f);
                Check(Gripping(),"turning across the boards separated a glove");
                PauseZoom("turn across the boards");
                Frame(Far,prone.Position,.25f);
                var marker=view.Member(game.Groups[prone.Team.Id],prone.Slot);
                Frame(Close,prone.Position,0);
                Check((bank-marker).sqrMagnitude<1e-6f && (figure.position-bank).sqrMagnitude<1e-6f,
                    "a stationary figure changed floors at the edge of the boards");

                // Keep the same rendered bank through a fall, a pause and aid in overview.
                Frame(Far,prone.Position,0);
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
                Frame(Close,prone.Position,0);
                Check(prone.Health==Condition.Injured && Drawn(figure) && (figure.position-bank).sqrMagnitude<1e-6f,
                    "recovery changed floors on the return from overview");

                // A later report can clear the push before the close rig sees the fall.
                lens.orthographicSize=Far;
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
                Frame(Close,prone.Position,0);
                Check(Drawn(figure) && Height(head)<.65f && Height(hip)<.5f,
                    $"returning from overview stood up a settled casualty, head {Height(head):F2} m, hips {Height(hip):F2} m, drawn {Drawn(figure)}, take {view.WatchTake(prone)}");
                PauseZoom("settled fall");
            }

            // A friendly pickup can start after both rigs have left the close view.
            void PickupAndDrag()
            {
                var friend=people[0].Team.People[1];
                var section=game.Groups[friend.Team.Id];
                var medic=people.Find(p=>p.Team.Side>0 && p.Team.Role==Role.Medic);
                var pickup=center+Vector2.down*6;
                game.Map.Excavate(pickup-Vector2.up*3,pickup+Vector2.up*3);
                friend.Position=friend.Previous=pickup;
                friend.Health=Condition.Unable;
                medic.Position=medic.Previous=pickup+Vector2.right;
                Frame(pickup);
                // The marker is on the boards even while the body is still falling.
                float boards=game.Map.Natural(pickup)+LandingSurface.Boards;
                float firstMarker=view.Member(section,friend.Slot).y;
                Check(Mathf.Abs(firstMarker-boards)<.001f,
                    $"first casualty marker at {firstMarker:F3} m missed trench boards at {boards:F3} m");
                Check(view.WatchAid(friend).supporting,"untended casualty made no effort");
                friend.Bleeding=friend.AidDeadline-1;
                Frame(pickup);
                Check(friend.Unconscious && !view.WatchAid(friend).supporting,"unconscious casualty still braced");
                friend.Bleeding=0;
                Frame(pickup);
                Check(view.WatchAid(friend).supporting,"conscious casualty never regained support");
                var passenger=view.WatchBody(friend);
                var porter=view.WatchBody(medic);
                var seatBone=Named(passenger,"Hips");
                Frame(Far,pickup,.6f);
                Check(!Drawn(passenger) && !Drawn(porter),"idle rigs stayed active in overview");
                Carry(friend,medic,pickup,medic.Position,.5f);
                Frame(pickup);
                Check(view.WatchTake(medic).take.StartsWith("hoist-"),"helper missed the mid-lift take");
                float lifting=seatBone.position.y;
                float liftMarker=view.Member(section,friend.Slot).y;
                medic.StagePickup(game.Ticks,1);
                Frame(pickup);
                var shoulder=seatBone.position;
                Check(Drawn(passenger) && Drawn(porter) && lifting<shoulder.y &&
                    view.OnShoulder(friend,medic),
                    "overview skipped the lift or lost the patient");
                var carriedMarker=view.Member(section,friend.Slot);
                Check(passenger.position.y<liftMarker && liftMarker<carriedMarker.y &&
                    Mathf.Abs(carriedMarker.y-porter.position.y)<.001f,"the marker stayed on the trench floor during pickup");
                Check(view.LocateMember(section,friend.Slot)==carriedMarker.Ground() && carriedMarker.Ground()!=pickup,
                    "the member card located the trailing patient instead of the visible carry");
                lens.orthographicSize=21;
                Frame(pickup,0);
                Check((seatBone.position-shoulder).sqrMagnitude<.000004f,"paused zoom moved the passenger");

                // A replacement may claim immediately, but his lift starts at zero.
                var relief=people.Find(p=>p.Team.Side>0 && p.Team.Role==Role.Guard);
                Check(medic.Accept(game.Map,medic.Position,medic.LastOrder+1),"medic could not set down");
                Carry(friend,relief,pickup,pickup+Vector2.left,0);
                Frame(pickup,0);
                Check((seatBone.position-shoulder).sqrMagnitude<.000004f && view.Member(section,friend.Slot)==carriedMarker,
                    "changing helpers moved the paused passenger or marker");
                Frame(pickup,.24f);
                float lowering=view.Member(section,friend.Slot).y;
                Check(!view.WatchTake(medic).take.StartsWith("lower-"),
                    "the replaced carrier lowered a patient he no longer held");
                Frame(pickup,.24f);
                Check(lowering<carriedMarker.y && lowering>passenger.position.y &&
                    view.Member(section,friend.Slot)==passenger.position && seatBone.position.y<lifting,
                    "the marker skipped set-down onto the trench floor");
                Frame(pickup);
                relief.StagePickup(game.Ticks,.5f);
                Frame(pickup);
                var midwayMarker=view.Member(section,friend.Slot);
                Check(midwayMarker.x<pickup.x && midwayMarker.x>relief.Position.x &&
                    view.LocateMember(section,friend.Slot)==midwayMarker.Ground(),"fresh pickup lost its marker");
                var midwaySeat=seatBone.position;
                Check(relief.Accept(game.Map,relief.Position,relief.LastOrder+1),"relief could not put down");
                Frame(pickup,0);
                Check((seatBone.position-midwaySeat).sqrMagnitude<.000004f && view.Member(section,friend.Slot)==midwayMarker,
                    "interruption moved the paused casualty");
                Frame(pickup,.48f);
                Check(view.Member(section,friend.Slot)==passenger.position && Mathf.Abs(passenger.position.y-boards)<.001f &&
                    seatBone.position.y<midwaySeat.y,
                    "interrupted lift did not return to the trench");

                lens.orthographicSize=Far;
                void DragToFeet()
                {
                    Carry(friend,medic,pickup,medic.Position,0);
                    medic.Dragging=true;
                    for (int i=0;i<=Person.LiftTicks;i++)
                    {
                        medic.StagePickup(game.Ticks,i/(float)Person.LiftTicks);
                        Frame(pickup,Skirmish.Step);
                        Check(view.DroppedWeapon(friend).gap>=-.002f,$"Drag buried the rifle at pickup tick {i}");
                    }
                }
                DragToFeet();
                Check(Drawn(passenger) && Drawn(porter) && view.AidContact(friend,medic,drag:true),
                    "overview lost the patient or the helper's grip in a drag");
                Check(medic.Accept(game.Map,medic.Position,medic.LastOrder+1) && friend.Helper==null,
                    "halt did not release the overview pair");
                Frame(pickup,0);
                Check(!Drawn(passenger) && !Drawn(porter) && view.Member(section,friend.Slot).Ground()==pickup &&
                    view.LocateMember(section,friend.Slot)==pickup,
                    "release left an active rig or a marker on the helper");

                lens.orthographicSize=Close;
                // Follow a complete release without culling the patient at the end of the drag.
                DragToFeet();
                var ribcage=Named(passenger,"Chest");
                Check(medic.Accept(game.Map,medic.Position,medic.LastOrder+1) && friend.Helper==null,"drag did not end");
                for (int i=0;i<20;i++) Frame(pickup,Skirmish.Step);
                Check(ribcage.forward.y<0,"patient rolled face down on release");
                var dropped=Named(passenger,"Prop");
                var onGround=dropped.position.Ground();
                friend.ReceiveAid(1);
                friend.Stance=Stance.Prone;
                Frame(pickup,Skirmish.Step);
                Check(Vector2.Distance(dropped.position.Ground(),onGround)<.01f,"recovery snapped the dropped rifle into his hands");
                Check(view.WatchTake(friend).take.StartsWith("over-") && ribcage.forward.y<0,"recovery skipped the roll");
                for (int i=0;i<60;i++) Frame(pickup,Skirmish.Step);
                Check(ribcage.forward.y>0,"recovered patient stayed on his back");
            }

            void StartDressing(Person helper)
            {
                game.AdvancePoseClock();
                helper.Step(game.Map,game.Ticks);
                var pose=new Motion(helper,1,game.Ticks,forView:true);
                Check(pose.Helping && pose.Stance==Stance.Crouch && !pose.Aiming,
                    $"{helper.Name} did not start dressing at tick {game.Ticks}: {pose.Pose}, {pose.Stance}, aiming {pose.Aiming}");
            }

            void AidAndLimp()
            {
                var aidAt=new Vector2(145,240);
                var aidTeam=game.StageCheck(1,Role.Line,aidAt);
                var aide=aidTeam.People[0];
                var wounded=aidTeam.People[1];
                aide.Position=aide.Previous=aidAt;
                wounded.Health=Condition.Injured;
                wounded.Position=wounded.Previous=aidAt+Vector2.up*4;
                aide.Assist(game.Map,wounded,tick:game.Ticks);
                Frame(aidAt);
                bool Treating() => view.WatchTake(aide).intent=="Help";
                var guardHand=Named(view.WatchBody(wounded),"HandL");
                var patientGun=Named(view.WatchBody(wounded),"Prop");
                var guarding=FieldView.GripPoint(patientGun,guardHand);
                Check(new PersonReport(aide,game.Ticks).Approaching && !Treating(),
                    "stationary helper started treatment before reaching the patient");
                wounded.ShotFacing=wounded.Facing;
                wounded.FireUntil=game.Ticks+Person.FireGestureTicks;
                Frame(aidAt,.35f);
                var firingGrip=FieldView.GripPoint(patientGun,guardHand);
                Check((guarding-firingGrip).sqrMagnitude>.01f && Vector2.Dot(-patientGun.forward.Ground(),wounded.Facing)>.95f,
                    "wounded rifleman kept guarding instead of aiming");
                wounded.FireUntil=game.Ticks;
                wounded.Position=wounded.Previous=aidAt+Vector2.up*.5f;
                StartDressing(aide);
                for (int i=0;i<16;i++) Frame(aidAt,.05f);
                Check(!new PersonReport(aide,game.Ticks).Approaching && wounded.Aid>0 && Treating() && view.AidContact(wounded,aide),"field aid lacked the treatment pose");
                Check(view.WatchAid(wounded).progress==wounded.Aid,"medic lost the patient's treatment stage");
                wounded.ReceiveAid(1);
                for (int i=0;i<16;i++) Frame(aidAt,.05f);
                Check(!aide.Helping && !Treating() &&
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
                bool Playing(Takes.Use use) => (view.WatchTake(walker).use&use)!=0;
                Check(Playing(Takes.Use.Limp) && !walker.Running &&
                    FieldHud.Status(new PersonReport(walker,walkTick))=="Limping","wounded march missed the upright limp");
                aidTeam.OrderedStance=Stance.Crouch;
                for (int i=0;i<16;i++) Stride();
                Check(Playing(Takes.Use.Low),"limp overrode a low move");
                aidTeam.OrderedStance=Stance.Prone;
                Stride();
                Check(walker.Stance==Stance.Prone,"limp overrode a crawl");
                aidTeam.OrderedStance=null;
                for (int i=0;i<24;i++) Stride();
                Check(Playing(Takes.Use.Limp),"limp did not return after clearing the stance order");
                var crossing=walker.Position+Vector2.up*1.5f;
                game.Map.Excavate(crossing-Vector2.right*4,crossing+Vector2.right*4);
                for (int i=0;i<20 && !game.Map.Sheltered(walker.Position);i++) Stride();
                Check(walker.Sheltered && walker.Stance==Stance.Crouch,"wounded walker stood over the lip");
                walker.Suppress(walker.Position-Vector2.up*5,.08f,walkTick);
                for (int i=0;i<16;i++) Stride();
                // Bent low, down on his belly or on the way there: he limps upright no longer.
                Check(!Playing(Takes.Use.Limp) && walker.Stance!=Stance.Stand && FieldHud.Status(new PersonReport(walker,walkTick)) is "Low move" or "Crawling",
                    $"wounded walker stayed upright under fire: {view.WatchTake(walker)}, {walker.Stance}, strain {walker.Strain:F3}, {FieldHud.Status(new PersonReport(walker,walkTick))}");
            }

            // These two recruits span the authored height range (0.939 to 1.061).
            void WindowPosts()
            {
                var watch=game.StageCheck(1,Role.Line,new Vector2(210,240));
                target=game.StageCheck(-1,Role.Line,new Vector2(230,240)).Leader;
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
                Frame(Close,farm.Center,0);
                var windowRig=view.WatchBody(sentry);
                Check(windowRig && Drawn(windowRig),"reassigned guard hidden");
                var carbine=Named(windowRig,"Prop");
                var handL=Named(windowRig,"HandL");
                var handR=Named(windowRig,"HandR");
                var holdL=FieldView.GripPoint(carbine,handL);
                var holdR=FieldView.GripPoint(carbine,handR);
                Vector3 SashTip() => FieldView.PropTip(Role.Line,game.Own.Faction,carbine);
                bool BothGrips() => (FieldView.GripPoint(carbine,handL)-holdL).sqrMagnitude<1e-5f &&
                    (FieldView.GripPoint(carbine,handR)-holdR).sqrMagnitude<1e-5f;
                var lowTip=SashTip();
                float deckY=game.Map.Natural(farm.Center)+farm.Floor+Structure.Upstairs;
                Check(Mathf.Abs(windowRig.position.y-deckY)<.01f &&
                    Vector2.Distance(windowRig.position.Ground(),farm.Post(sash))<.131f,"tuck displaced the guard");
                Check(lowTip.y>deckY && lowTip.y<deckY+.9f &&
                    Vector2.Dot(farm.Port(sash)-lowTip.Ground(),sentry.Facing)>.22f,"crouched muzzle crossed the wall");
                Frame(Far,farm.Center,0);
                Frame(Close,farm.Center,0);
                Check((SashTip()-lowTip).sqrMagnitude<1e-6f && BothGrips(),"paused zoom changed the tucked rifle");

                var torso=Named(windowRig,"Chest");
                var headAtSill=Named(windowRig,"Head");
                void CheckStock()
                {
                    // Upper edge of the M7 comb, Art/arms.py m7, S(790,95) to S(934,95).
                    var helmet=carbine.InverseTransformPoint(headAtSill.TransformPoint(FieldView.Performer.HelmetCentre));
                    helmet.y-=.086f;
                    helmet.z-=Mathf.Clamp(helmet.z,.094f,FieldView.Performer.Stock.z);
                    Check(helmet.magnitude>=FieldView.Performer.HeadRadius,"window stock entered the helmet");
                    Check(view.EyeAtSight(sentry).y>=-.03f,"window guard sank below his sight");
                }
                // Test the final bones, including the frames between the two holds.
                void CheckReach(Transform hand)
                {
                    var elbow=hand.parent;
                    var span=Vector3.Distance(elbow.parent.position,hand.position)/windowRig.localScale.y;
                    Check(span<=Takes.UpperArm+Takes.Forearm+.001f,"window reach stretched "+hand.name);
                    Check(span>=FieldView.Performer.Folded-.001f,"window reach folded past 150 degrees "+hand.name);
                    var inverse=Quaternion.Inverse(torso.rotation);
                    Vector3 Local(Transform t) => inverse*(t.position-torso.position)/windowRig.localScale.y;
                    float clear=FieldView.Performer.BareClearance;
                    Check(FieldView.Performer.Ribs(Local(elbow),Local(hand))>=clear*clear,
                        "window forearm crossed the chest "+hand.name);
                    Check(Vector3.Angle(elbow.parent.right,elbow.right)<=FieldView.Performer.ForearmTurn+.05f,
                        "window forearm twisted past the grip "+hand.name);
                    var upper=elbow.position-elbow.parent.position;
                    Check(Vector3.Dot(upper.normalized,torso.forward)<=Mathf.Sin(FieldView.Performer.ArmBack*Mathf.Deg2Rad)+.001f,
                        "window shoulder extended too far "+hand.name);
                }
                CheckReach(handL);
                CheckReach(handR);
                sentry.Ducked=false;
                sentry.Exposed=true;
                for (int frame=0;frame<16;frame++)
                {
                    Frame(farm.Center,.05f);
                    CheckReach(handL);
                    CheckReach(handR);
                    var tip=SashTip();
                    Check(tip.y>=deckY+.9f || Vector2.Dot(farm.Port(sash)-tip.Ground(),sentry.Facing)>0,
                        $"rifle passed through masonry while rising at frame {frame}");
                }
                var watchPose=game.FriendlyMotion(game.Groups[watch.Id],sentry.Slot,1);
                CheckStock();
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
                CheckStock();
                var returnShot=game.StageShot(sentry,target);
                Frame(farm.Center,.05f);
                Check(returnShot.Weapon==Weapon.Rifle && BothGrips() && SashTip().y>deckY+.9f &&
                    Vector2.Dot(SashTip().Ground()-farm.Port(sash),sentry.Facing)>0,"return fire kept the rifle tucked");
                sentry.DuckForGrenade(game.Ticks,game.Ticks+10);
                for (int frame=0;frame<4;frame++)
                {
                    Frame(farm.Center,4*Skirmish.Step);
                    CheckReach(handL);
                    CheckReach(handR);
                }
                Check(BothGrips() && Vector2.Dot(farm.Port(sash)-SashTip().Ground(),sentry.Facing)>.22f,
                    "duck after firing lost the grip or crossed the wall");
                sentry.Eject(game.Map,game.Ticks);
                float watchZ=240;
                foreach (var model in new[]{"Barn","PostOffice","Bunker","MGNest","Outpost","Rubble"})
                {
                    var location=new Vector2(210,watchZ);
                    watchZ+=30;
                    if (model=="Outpost")
                        game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=location,End=location,Yaw=27 });
                    else game.Map.Structures.Add(new Structure(game.Structures.Count,model=="Rubble" ? "Farm" : model,model,
                        location,0,4,game.Map.Routes,game.Map.Yard,fallen:model=="Rubble"));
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
                        var assigned=new int[1];
                        room.PlanPosts(new[]{guard},game.Map,assigned);
                        Check(guard.Hold(game.Map,room,1),"window order refused");
                        for (int tick=1;tick<=200 && !guard.AtPost;tick++) guard.Step(game.Map,tick);
                        Check(guard.AtPost && guard.Post==assigned[0] && room.Holders[guard.Post]==guard,
                            $"{model} lookout {key} expected at post {assigned[0]}, reached {guard.ReportedPost}");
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
                        var lookout=view.WatchBody(guard);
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
                                float radius=toe ? Takes.ToeRadius : part.name.StartsWith("Shin") ? Takes.KneeRadius : Takes.AnkleRadius;
                                var point=part.position+(toe ? part.up*(Takes.ToeReach*scale) : Vector3.zero);
                                Check(room.Contains(point.Ground(),-.218f-radius*scale),
                                    $"{model} {part.name} crossed the inside wall at {room.ToLocal(point.Ground())}");
                            }
                        }
                        float Muzzle() => FieldView.PropTip(role,game.Own.Faction,rifle,guard.HeavyGun()).y-feet.y;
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
                        var (grip,triggerGrip)=view.AimGrips(guard);
                        void ClearMount()
                        {
                            float clear=room.GripEdge.magnitude+FieldView.KitRadius(role)*lookout.localScale.x;
                            float inside=Mathf.Min(room.ToLocal(rifle.position.Ground()).x,
                                room.ToLocal(rifle.TransformPoint(grip).Ground()).x);
                            Check(inside>=clear-.002f,$"launcher hands crossed the fixed gun grips by {(clear-inside)*1000:F1} mm");
                        }
                        string Stood() => $"muzzle {Muzzle():F3} m, slit {room.PortHeight(guard.Post):F3} m, feet moved {Vector3.Distance(lookout.position,feet)*100:F1} cm, "+
                            $"support hand {(FieldView.GripPoint(rifle,glove)-grip).magnitude*100:F1} cm off, {view.WatchTake(guard)}";
                        void Aligned()
                        {
                            Equipped(true);
                            Check(Mathf.Abs(Muzzle()-room.PortHeight(guard.Post))<.08f && lookout.position==feet &&
                                (FieldView.GripPoint(rifle,glove)-grip).sqrMagnitude<1e-5f,
                                $"{model} lookout {key} {role} lost the slit, feet or grip: {Stood()}");
                            if (launcher) ClearMount();
                        }
                        Aligned();
                        if (room.CanAdapt) room.Fortification=Structure.Fortified;
                        Frame(room.Center,.4f);
                        Aligned();
                        guard.FireUntil=game.Ticks+Person.FireGestureTicks;
                        Frame(room.Center,.05f);
                        Check(Muzzle()>room.PortHeight(guard.Post)-.08f && lookout.position==feet,
                            $"{model} lookout {key} {role} shot dropped below the opening: {Stood()}");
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
                                Frame(Far,room.Center,0);
                                Check(weapon.forceRenderingOff,"operator rifle doubled at overview");
                                Frame(Close,room.Center,0);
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
                            bool FreeHand() => (FieldView.GripPoint(rifle,trigger)-triggerGrip).sqrMagnitude>.04f;
                            bool GripsBack() => (FieldView.GripPoint(rifle,trigger)-triggerGrip).sqrMagnitude<1e-5f &&
                                (FieldView.GripPoint(rifle,glove)-grip).sqrMagnitude<1e-5f;
                            var tucked=rifle.localRotation;
                            guard.Ducked=false;
                            guard.ShotFacing=guard.Facing;
                            guard.ThrowUntil=game.Ticks+Grenade.Gesture;
                            Frame(room.Center,0);
                            Check(Quaternion.Angle(rifle.localRotation,tucked)<.2f,"paused throw unfolded the outgoing crouch");

                            // Go to overview just before release, with the gun in the left hand.
                            guard.ThrowUntil-=6;
                            Frame(room.Center,.2f);
                            var chest=rifle.parent;
                            var freeHand=chest.InverseTransformPoint(trigger.position);
                            var carriedGun=rifle.localRotation;
                            Check(FreeHand() && (FieldView.GripPoint(rifle,glove)-grip).sqrMagnitude<.0025f,
                                "throw kept the trigger hand or lost the support hand");
                            lens.orthographicSize=Far;
                            guard.ThrowUntil--;
                            Frame(room.Center,0);
                            Check(!Drawn(lookout),"overview retained the throwing rig");
                            guard.DuckForGrenade(game.Ticks,game.Ticks+10);
                            int lastFlinch=guard.FlinchTick;
                            guard.FlinchTick=game.Ticks-3;
                            Frame(Close,room.Center,0);
                            Check(Drawn(lookout) && guard.Ducked && FreeHand() &&
                                Quaternion.Angle(rifle.localRotation,carriedGun)<.2f &&
                                (chest.InverseTransformPoint(trigger.position)-freeHand).sqrMagnitude<1e-6f,
                                "interrupted throw turned the free hand with the gun");
                            for (int frame=0;frame<6;frame++) Frame(room.Center,.05f);
                            var braced=chest.rotation;
                            Frame(room.Center,0);
                            Check(GripsBack() && Quaternion.Angle(braced,chest.rotation)<.2f &&
                                Mathf.Abs(Vector3.Dot(rifle.forward,guard.Facing.World(0)))<.01f,
                                $"{model} lookout {key} flinch failed to restore both grips behind the sill: turned {Quaternion.Angle(braced,chest.rotation):F2} deg, "+
                                $"gun {Vector3.Dot(rifle.forward,guard.Facing.World(0)):F3} along the shot, trigger hand {(FieldView.GripPoint(rifle,trigger)-triggerGrip).magnitude*100:F1} cm off, {Stood()}");
                            guard.FlinchTick=lastFlinch;
                            guard.Cover(game.Ticks+11);

                            // Advance the observed action faster than the view's return blend.
                            guard.Ducked=false;
                            guard.ThrowUntil=game.Ticks+Grenade.Gesture-6;
                            Frame(room.Center,.2f);
                            guard.DuckForGrenade(game.Ticks,game.Ticks);
                            Frame(room.Center,.05f);
                            Check(!GripsBack(),"expected an outgoing throw");
                            guard.Cover(game.Ticks+1);
                            guard.Acquire(contact,game.Ticks);
                            var volley=game.StageShot(guard,contact);
                            Frame(room.Center,0);
                            Check(volley.Weapon==Weapon.Machinegun && GripsBack() &&
                                Mathf.Abs(Muzzle()-room.PortHeight(guard.Post))<.08f,"new shot kept the throw pose");
                            float pitch=rifle.forward.y;
                            Frame(room.Center,Skirmish.Step);
                            Check(GripsBack() && Kicked(guard,rifle,pitch),"return shot lost recoil or grip");
                        }
                        guard.Ducked=false;
                        for (int frame=0;frame<16;frame++)
                        {
                            PostFrame();
                            if (launcher && Muzzle()>=room.PortHeight(guard.Post)-FieldView.KitRadius(role)*lookout.localScale.x)
                                ClearMount();
                        }
                        Equipped(true);
                        Check(Mathf.Abs(Muzzle()-room.PortHeight(guard.Post))<.08f &&
                            Vector3.Distance(lookout.position,feet)<.16f,$"{model} lookout {key} {role} failed to return to the opening: {Stood()}");
                        if (model=="MGNest")
                        {
                            Check(lookout.position.Ground()==room.Post(0) && guard.Gunner!=launcher,
                                "crew change or duck moved the centre operator");
                            Aligned();
                        }
                        if (model=="Outpost" && key==2494)
                        {
                            int post=guard.Post;
                            guard.ResolveInjury(game.Map,true,1,game.Ticks,Vector2.right);
                            Frame(room.Center);
                            Check(guard.Health==Condition.Unable && guard.Post==post && room.Holders[post]==guard,"wound released an occupied post");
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
                            var nextRoom=new Structure(game.Structures.Count,"Farm","Second watch",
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
                            // Points keeps the rifle forward until he has turned far enough to cover the last sighting.
                            var arrived=game.FriendlyMotion(reports,0,1);
                            var watched=guard.Points(game.Ticks);
                            if (watched==Vector2.zero) watched=guard.Facing;
                            Check(guard.Exposed && !arrived.Aiming && Vector2.Dot(-lookout.forward.Ground(),watched)>.99f &&
                                Mathf.Abs(FieldView.PropTip(Role.Line,game.Own.Faction,rifle).y-lookout.position.y-nextRoom.PortHeight(guard.Post))<.08f,
                                $"paused arrival retained the old bearing or lowered the new watch: {Vector2.Angle(-lookout.forward.Ground(),watched):F1} deg off, "+
                                $"muzzle {FieldView.PropTip(Role.Line,game.Own.Faction,rifle).y-lookout.position.y:F3} m, slit {nextRoom.PortHeight(guard.Post):F3} m, "+
                                $"exposed {guard.Exposed}, aiming {arrived.Aiming}, {view.WatchTake(guard)}");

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
                            guard.ThrowUntil=game.Ticks+Grenade.Gesture-6;
                            Frame(room.Center,.15f);
                            var throwing=Array.Find(partsAtPost,t=>t.name=="HandR");
                            Check((FieldView.GripPoint(rifle,throwing)-triggerGrip).sqrMagnitude>.04f,"missing window windup");
                            lens.orthographicSize=Far;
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
                                    Vector2.Dot(-rifle.forward.Ground(),sight)>.98f &&
                                    (FieldView.GripPoint(rifle,trigger)-triggerGrip).sqrMagnitude<1e-5f &&
                                    (FieldView.GripPoint(rifle,glove)-grip).sqrMagnitude<1e-5f,
                                    "paused return kept the throw, old bearing or open grip");
                            }
                            void CheckReturn(bool firing)
                            {
                                Frame(guard.Position,.01f);
                                Frame(Close,guard.Position,0);
                                CheckAim(firing);
                                float pitch=rifle.forward.y;
                                Frame(guard.Position,.05f);
                                float change=Mathf.Abs(rifle.forward.y-pitch);
                                Check(firing ? change>.02f : change<.01f,"ejected guard lost or invented recoil");
                                CheckAim(firing);
                                var heldKick=rifle.rotation;
                                Frame(Far,guard.Position,0);
                                Frame(Close,guard.Position,0);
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
                                lens.orthographicSize=Far;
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
                                lens.orthographicSize=Far;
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

                            Frame(Far,dropSpot,0);
                            var round=game.StageShot(guard,contact.Team.People[1]);
                            Frame(Close,dropSpot,.05f);
                            Equipped(true);
                            float kick=rifle.forward.y;
                            Check(round.Weapon==Weapon.Rifle && game.FriendlyMotion(reports,0,1).Firing &&
                                new VisibleEnemy(guard,1,game.Ticks).Motion.Firing,"new outdoor shot lost the operator rifle");
                            Frame(dropSpot,.25f);
                            Check(Mathf.Abs(rifle.forward.y-kick)>.02f,"new outdoor shot lost its recoil");

                            // Ejection clears the target, but he still covers the last sighting before dressing a walking casualty.
                            for (int i=0;i<Sighting.ReportLife;i++) game.AdvancePoseClock();
                            guard.Accept(game.Map,dropSpot,guard.LastOrder+1);
                            var partner=unit.People[1];
                            partner.Health=Condition.Injured;
                            partner.Position=partner.Previous=dropSpot+guard.Facing*.45f;
                            guard.Assist(game.Map,partner,tick:game.Ticks);
                            Check(guard.Duty==Duty.Assisting && !guard.Helping,"field aid skipped the approach");
                            Frame(dropSpot,.05f);
                            StartDressing(guard);
                            Frame(dropSpot,.05f);
                            Equipped(false);
                            for (int frame=1;frame<16;frame++) Frame(dropSpot,.05f);
                            Frame(Far,dropSpot,0);
                            Frame(Close,dropSpot,0);
                            Check(guard.Helping && view.WatchTake(guard).intent=="Help" && view.AidContact(partner,guard),
                                "operator kept aiming while tending a casualty");
                            Equipped(false);
                        }
                        Frame(farm.Center);
                    }
                }
            }

            // Advance sight samples without advancing Unity's frame or the fade clock.
            void TankOutOfSight()
            {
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
                    view.HullContact(incoming,source,out var hitPoint,out var tankNormal)==tankRig.Vehicle &&
                    hitPoint==incoming.Impact && tankNormal==incoming.ImpactNormal,"missing observed tank or shifted impact");

                tank.SightAt(0).NextLook=game.Ticks+2;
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
                    view.HullContact(incoming,source,out _,out _)==tankRig.Vehicle,"tank did not return on the next sight pass");

                // Out of sight it rolls on. A short way is made up in view. Farther off, the old picture
                // goes first. It may never stand in two places in neighbouring frames.
                var parked=tank.Position;
                var reported=new List<VisibleEnemy>();
                bool SeenAt(Vector2 at)
                {
                    tank.Previous=tank.Position=at;
                    game.AdvancePoseClock();
                    game.VisibleEnemies(1,reported);
                    return reported.Exists(e=>e.Key==tank.Key);
                }
                var way=Array.Find(new[]{Vector2.right,Vector2.left,Vector2.up,Vector2.down},d=>
                    game.Map.Routes.OpenSegment(parked,parked+d*9,Travel.Foot) && SeenAt(parked+d*2) && SeenAt(parked+d*9));
                Check(way!=default && SeenAt(parked),"no open ground in sight for the tank");
                Frame(parked,.05f);
                var tankMarks=new List<(Vector3 at,float alpha,int side)>();
                foreach (var (metres,glimpse) in new[]{(2f,false),(7f,false),(-9f,true)})
                {
                    float was=view.DisplayedAlpha(tank.Key,out var stood);
                    Check(was==1 && (stood.Ground()-tank.Position).sqrMagnitude<.01f,"tank was not in full view before it rolled on");
                    tank.SightAt(0).NextLook=game.Ticks+2;
                    game.AdvancePoseClock();
                    Frame(parked+way*4.5f,.05f);
                    tank.Previous=tank.Position+=way*metres;
                    bool arrived=false;
                    int late=0;
                    for (int pass=0;pass<16;pass++)
                    {
                        game.AdvancePoseClock();
                        Frame(parked+way*4.5f,.05f);
                        if (glimpse && pass==0)
                        {
                            Check(view.InSight.Contains(tank.Key),"no glimpse of the tank");
                            tank.SightAt(0).NextLook=game.Ticks+30;
                        }
                        float alpha=view.DisplayedAlpha(tank.Key,out var stands);
                        float leap=(stands-stood).Ground().magnitude;
                        Check(was==0 || alpha==0 || leap<.75f,$"tank jumped {leap:F1} m of {metres} in one frame");
                        if (metres==2) Check(alpha==1,"a short gap faded the tank");
                        bool there=alpha>0 && (stands.Ground()-tank.Position).sqrMagnitude<.01f;
                        if (glimpse && there && !arrived)
                            Check(!view.InSight.Contains(tank.Key) && view.ShotRig(Cannon(game.Ticks))==null &&
                                view.HullContact(incoming,source,out _,out _)==null,"delayed glimpse became a live contact");
                        if (Mathf.Abs(metres)>2)
                        {
                            bool livePose=there && view.InSight.Contains(tank.Key);
                            Check(view.TargetBounds(tank.Key,out _,out _)==livePose,
                                $"tank {metres} m away was targetable on the wrong pose at pass {pass}");
                            view.ShownContacts(tankMarks);
                            Check(alpha==0 || livePose || !tankMarks.Exists(r=>(r.at.Ground()-stands.Ground()).sqrMagnitude<.01f),
                                "a held tank kept its live marker after a distant sighting");
                        }
                        if (!there && !arrived) ++late;
                        arrived|=there;
                        (was,stood)=(alpha,stands);
                    }
                    Check(arrived && late<9 && (glimpse ? !view.InSight.Contains(tank.Key) : was==1),
                        $"tank {metres} m on arrived {arrived} after {late} frames at {was}");
                }
                tank.SightAt(0).NextLook=game.Ticks;
                tank.Previous=tank.Position=parked;
            }

            // Keep the last witnessed kick while hidden, never replay it or an unseen round.
            void RiflemanOutOfSight()
            {
                var shooter=game.StageCheck(-1,Role.Line,center+Vector2.right*40).Leader;
                var spot=shooter.Previous=shooter.Position;
                // He rightly holds his fire with a comrade in the line, so the others stand clear of all three lanes.
                foreach (var mate in shooter.Team.People)
                    if (mate!=shooter) mate.Previous=mate.Position=mate.Goal=spot+Vector2.right*(3+1.5f*mate.Slot);
                var witness=game.StageCheck(1,Role.Tank,spot+Vector2.left*16).Leader;
                var observers=new List<Section>();
                foreach (var team in game.Teams(1)) if (!team.Isolated) observers.Add(team);
                void Observe(bool seeing)
                {
                    foreach (var team in observers) team.Isolated=!seeing;
                    game.AdvancePoseClock();
                }
                lens.orthographicSize=Close;
                view.RevealEnemies=false;
                Observe(true);
                Check(game.StageShot(shooter,witness).Seen,"missing witnessed rifle shot");
                Frame(spot,0);
                Check(view.DisplayedAlpha(shooter.Key,out _)>0,"missing rifleman");
                var gun=Named(view.WatchBody(shooter),"Prop");
                float level=gun.forward.y;
                Frame(spot,Skirmish.Step);
                var peak=gun.rotation;
                Check(Kicked(shooter,gun,level),"witnessed shot lost recoil");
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
                Frame(Far,spot,.05f);
                Observe(true);
                lens.orthographicSize=Close;
                foreach (float dt in new[]{0f,.05f})
                {
                    Frame(spot,dt);
                    Check(view.InSight.Contains(shooter.Key) && Mathf.Abs(gun.forward.y-level)<.01f &&
                        Vector2.Dot(-gun.forward.Ground(),shooter.Facing)>.98f,
                        $"hidden round gave away recoil or bearing at {dt:F2} s, forward {gun.forward:F5}");
                }
                Observe(true);
                AimUntilReady(shooter,witness);
                var fresh=game.StageShot(shooter,witness);
                Check(fresh.Seen && Vector2.Dot(shooter.ShotFacing,Vector2.up)>.98f,"missing witnessed return fire to the north");
                Frame(spot,0);
                level=gun.forward.y;
                Frame(spot,Skirmish.Step);
                Check(Vector2.Dot(-gun.forward.Ground(),(fresh.Impact-fresh.Muzzle).Ground().normalized)>.98f &&
                    Kicked(shooter,gun,level),
                    "fresh return fire lost the new bearing or recoil");

                // Keep the rifleman on screen. A paused first sight would bypass the turn and reach blends.
                var supportHand=Named(view.WatchBody(shooter),"HandL");
                var triggerHand=Named(view.WatchBody(shooter),"HandR");
                var (supportGrip,rifleGrip)=view.AimGrips(shooter);
                for (int i=0;i<Person.BurstInterval;i++) game.AdvancePoseClock();
                witness.Position=witness.Previous=spot+Vector2.down*16;
                shooter.Stance=Stance.Crouch;
                Check(Vector2.Dot(-gun.forward.Ground(),Vector2.down)<-.9f,"missing witnessed reversal");
                AimUntilReady(shooter,witness);
                var reverse=game.StageShot(shooter,witness);
                var lane=(reverse.Impact-reverse.Muzzle).Ground().normalized;
                Check(reverse.Seen && Vector2.Dot(lane,Vector2.down)>.98f,"missing witnessed shot to the south");
                Frame(spot);
                var frozen=view.LaunchPoint(reverse);
                for (int i=0;i<2;i++)
                {
                    if (i!=0) { game.AdvancePoseClock(); Frame(spot,Skirmish.Step); }
                    Check(Vector2.Dot(-gun.forward.Ground(),lane)>.99f &&
                        (FieldView.GripPoint(gun,supportHand)-supportGrip).sqrMagnitude<1e-5f &&
                        (FieldView.GripPoint(gun,triggerHand)-rifleGrip).sqrMagnitude<1e-5f &&
                        view.LaunchPoint(reverse,null,out var flash)==frozen && Vector2.Dot(flash.Ground()-spot,lane)>.4f,
                        $"rifle, grips or flash missed the reversed shot at frame {i}");
                }
                var barrel=FieldView.PropTip(Role.Line,game.Rules.FactionFor(shooter.Team.Side),gun);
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
            }

            // Two crews in the same view exchange which tube is laid during a paused zoom.
            void MortarPacks()
            {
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
                        if (crew.Side!=game.Viewer) Check(view.DisplayedAlpha(p.Key,out _)>0,"missing mortar contact");
                        var issued=new FieldView.Individual(p.Key,p.Kit);
                        var skins=view.WatchBody(p).GetComponentsInChildren<SkinnedMeshRenderer>(true);
                        Check(skins.Length==2,"missing mortar skin");
                        var load=Emplacement.Model(crew.Equipment)+(p.Slot==0 ? "Barrel" : "Plate");
                        var chest=System.Array.Find(skins[0].bones,b=>b.name=="Chest");
                        var piece=chest.Find(load);
                        Check((piece && piece.gameObject.activeSelf)==(crew!=laid && p.Slot<2),
                            $"{load} on slot {p.Slot} did not follow deployment");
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
                            Check(pack==issued.Pack && (pack is 2 or 5)==(p.Slot==crew.Stats.RadioSlot),
                                $"{skin.name} wrong mortar pack {pack} on slot {p.Slot}");
                            Check(issued.Item==Special.None || Weight("Special"+(int)issued.Item)==100,"lost personal kit");
                        }
                        // A laid piece can stay under Chest, hidden. It must no longer prop up the body.
                        var support=FieldView.MortarBounds(Array.Find(skins[0].bones,b=>b.name=="Chest"));
                        bool onBack=Profile.Rig(Role.Mortar)==Role.Line && crew!=laid && p.Slot<2;
                        Check(onBack ? support.min.y<0 && support.max.y>0 && support.max.z>.4f &&
                            (support.size.y>1)==(p.Slot==0) : support.size==Vector3.zero,
                            $"wrong ground contact for mortar slot {p.Slot} on {crew.Side}");
                    }
                }
                CheckPacks(crews[0]);
                Frame(Far,battery,0);
                lens.orthographicSize=Close;
                CheckPacks(crews[1]);
                CheckPacks(null);
            }

            // Follow the actual skinned hips through impulse, pause, contact
            // and release. The simulation root reaches its goal much earlier.
            void BlastAndTrenchLip()
            {
                var blastLane=new Vector2(166,230);
                var pair=game.StageCheck(1,Role.Line,blastLane).People;
                for (int i=0;i<pair.Length;i++)
                    pair[i].Previous=pair[i].Position=blastLane+Vector2.up*(i*3);
                Frame(blastLane);
                var tossed=pair[0];
                var mobile=pair[1];
                var quick=pair[2];
                Transform Seat(Person p) => Named(view.WatchBody(p),"Hips");
                var bodySeat=Seat(tossed);
                var liveSeat=Seat(mobile);
                var beforeHit=bodySeat.position;
                var beforePush=liveSeat.position;
                tossed.ResolveInjury(game.Map,true,0,game.Ticks,Vector2.left,blast:true);
                tossed.KnockDown(game.Map,Vector2.left,1,game.Ticks);
                mobile.KnockDown(game.Map,Vector2.left,.75f,game.Ticks);
                for (int i=0;i<36;i++)
                {
                    quick.Settle(game.Ticks);
                    mobile.Previous=mobile.Position;
                    if (game.Ticks<mobile.DiveUntil) mobile.Step(game.Map,game.Ticks);
                    else mobile.Stance=Stance.Stand;
                    Frame(blastLane,Skirmish.Step);
                    if (i==3)
                    {
                        var apex=bodySeat.position;
                        Check(apex.y>beforeHit.y+.24f && apex.x<beforeHit.x-.1f && liveSeat.position.y>beforePush.y+.04f,
                            "blast dropped a standing casualty or survivor in place");
                        Frame(Far,blastLane,0);
                        Frame(Close,blastLane,0);
                        Check((bodySeat.position-apex).sqrMagnitude<1e-7f,"paused zoom advanced the blast");
                    }
                    game.AdvancePoseClock();
                }
                Check(bodySeat.position.x<beforeHit.x-.65f && bodySeat.position.y<beforeHit.y-.35f &&
                    liveSeat.position.y>beforePush.y-.15f && (liveSeat.position.Ground()-mobile.Position).sqrMagnitude<.08f,
                    "blast slid back, failed to settle or left the survivor down");

                // The rifle starts low and comes up before the round can leave.
                var pit=quick.Position;
                // He still faces east. Let Acquire time the half turn as well as the raise.
                quick.Stance=Stance.Stand;
                target.Position=target.Previous=pit+Vector2.left*9;
                Frame(pit,.4f);
                var stock=Named(view.WatchBody(quick),"Prop");
                quick.Acquire(target,game.Ticks);
                quick.Settle(game.Ticks);
                Check(!quick.ReadyToFire(game.Ticks),"first round skipped the raise");
                Frame(pit,Skirmish.Step);
                float firstHeight=stock.position.y;
                game.AdvancePoseClock();
                AimUntilReady(quick,target);
                int rounds=quick.Ammo;
                var early=game.StageShot(quick,target);
                Frame(pit,1f/60);
                var departing=view.LaunchPoint(early);
                Check(stock.position.y>firstHeight+.04f,"first tick snapped the rifle to full height");
                Check(early.Tick==game.Ticks && quick.Ammo==rounds-1 &&
                    Vector2.Dot(-stock.forward.Ground(),(early.Impact-early.Muzzle).Ground().normalized)>.98f,
                    "raised rifle missed the first legal shot");
                for (int i=0;i<5;i++)
                {
                    game.AdvancePoseClock();
                    Frame(pit,Skirmish.Step);
                    Check(view.LaunchPoint(early)==departing,"recoiling stock moved a fired round");
                }

                // Cross the bank in both directions, including the moment the
                // leading leg reaches down while the rear boot still has load.
                var climber=pair[3];
                var lip=blastLane+Vector2.right*17;
                game.Map.Excavate(lip-Vector2.up*4,lip+Vector2.up*4);
                climber.Previous=climber.Position=lip-Vector2.right*2.8f;
                climber.Duty=Duty.Moving;
                climber.Stance=Stance.Stand;
                Frame(lip);
                var legs=view.WatchBody(climber).GetComponentsInChildren<Transform>();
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
        }

        static void FirstView(Vale flat,Vector2 center)
        {
            var game=new Skirmish(flat);
            var sun=RenderSettings.sun;
            CheckView stage;
            try
            {
                RenderSettings.sun=null;
                using (stage=new CheckView(game,center.World(0),42)) new CloseUp(flat,center,game,stage).Run();
            }
            finally
            {
                RenderSettings.sun=sun;
            }
            foreach (var (name,texture) in stage.Textures)
            {
                var restored=Shader.GetGlobalTexture(name);
                Check(texture is null ? restored is null : restored && restored==texture,"stale view texture "+name);
            }
        }

        static void SmokeBreaks(Vale flat,Vector2 start)
        {
            var game=new Skirmish(flat);
            var (team,group)=game.Stage(1,Role.Line,start);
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
            Check(team.Smoker==smoker,"the break ended before the word had arrived");
            game.AdvanceUntil(100,()=>!team.AwaitingOrder(group));
            game.Tick();
            Check(team.Smoker==null && !new PersonReport(smoker,game.Ticks).Smoking,"the order did not interrupt the break");
            game.AdvanceTicks(100);
            Check(smoker.Walking && team.Smoker==null,"break delayed departure");

            var idle=new Section(0,1,Role.Line,"Idle",start,-1,game.Map,0);
            // Every squad has its own patience, from 30 to 54 quiet seconds.
            int tick=1;
            for (;tick<=1080 && idle.Smoker==null;tick++) idle.BreakStep(tick,true);
            Check(idle.Smoker!=null && idle.SmokeStart>=600,"idle break did not start");
            for (;tick<=idle.SmokeStart+Section.SmokeDuration;tick++) idle.BreakStep(tick,true);
            Check(idle.Smoker==null,"idle break did not end");
        }

        static void Dressing(Takes library)
        {
            foreach (var (site,limb) in new[]{(Laws.Wound.Arm,false),(Laws.Wound.Leg,true),(Laws.Wound.Junction,false)})
            foreach (bool lying in new[]{false,true})
            {
                string way=lying ? "mend_low-" : "mend-";
                int reaches=0,looks=0,previous=-1;
                float last=0;
                var hit=new FieldView.Reaction { Site=site };
                foreach (Condition stage in new[]{Condition.Unable,Condition.Injured})
                for (int i=0;i<=100;i++)
                {
                    int tick=i+(stage==Condition.Unable ? 0 : 101);
                    hit.Treatment(i/100f,stage,tick,.5f);
                    Check(Mathf.Abs(hit.Aid-Mathf.Max(0,i-.5f)/100)<.00001f,"dressing skipped the half tick");
                    hit.Treatment(i/100f,stage,tick,1);
                    int index=library.Treatment(hit.Aid,limb,hit.Stage,lying,out float seconds);
                    var act=library.Acts[index];
                    Check(library.Clips[act.Clip].Name.StartsWith(way,StringComparison.Ordinal),"helper changed between knee and stomach within one dressing");
                    Check(seconds*Takes.Fps>=act.From-.001f && seconds*Takes.Fps<=act.To+.001f &&
                        (index!=previous || seconds>=last),"dressing ran backwards or beyond its take");
                    if (index!=previous && library.Clips[act.Clip].Name==way+1) reaches++;
                    if (index!=previous && stage==Condition.Unable && library.Clips[act.Clip].Name==way+4) looks++;
                    (previous,last)=(index,seconds);
                }
                Check(reaches==1,"helper did not visit the pouch exactly once across both treatment stages");
                Check(site!=Laws.Wound.Junction || looks>1,"helper spent the long dressing in a single slow reach");
            }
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
            Check(new Motion(wounded,1,10,forView:true).WoundSite==wounded.WoundSite &&
                new Motion(wounded,1,10).WoundSite==Laws.Wound.Junction,"Treatment site disagrees with the wound or leaked into a non-view sample");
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
            FieldView.CourseMesh build=null;
            try
            {
                build=FieldView.SiteCourses.Assemble(new Blockwork(),site.transform,null);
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
            failures.Clear();
            string broke=null;
            try { RunAll(); }
            catch (Exception e) when (failures.Count>0) { broke=$"; then {e.GetType().Name}: {e.Message}\n{e.StackTrace}"; }
            if (failures.Count>0) throw new InvalidOperationException($"Infantry: {string.Join("; ",failures)}{broke}");
        }

        static void RunAll()
        {
            ConstructionMotion();
            Individuals();
            PropSockets();
            var flat=CheckTerrain.Flat();
            var start=new Vector2(25.5f,139.5f);
            var goal=start+Vector2.up*78;
            Movement(new Battlefield(flat),start);
            // Keep the landing grade on both triangles of each cell.
            for (int z=133;z<=146;z++)
            for (int x=119;x<=132;x++)
                flat.levels[z*(flat.Size.Width+1)+x]=checked((short)(18*(x-125)-9*(z-139)));
            // Give the rotated outpost and its approach a continuous grade.
            for (int z=334;z<=386;z++)
            for (int x=184;x<=236;x++)
                flat.levels[z*(flat.Size.Width+1)+x]=checked((short)(3*(x-210)+4*(z-360)));
            FirstView(flat,start+Vector2.right*25);
            Array.Clear(flat.levels,0,flat.levels.Length);
            SmokeBreaks(flat,start);
            Kit(flat,start);
            Injuries(flat,start);

            (float distance,float fatigue) Travel(bool run)
            {
                var game=new Skirmish(flat);
                var (team,group)=game.Stage(1,Role.Line,start);
                if (!run) Temperaments(team,game.Map);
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
                    game.AdvanceTicks(90);
                    // Only a straggler making up his place can still be running on a walk order.
                    Check(team.LastOrder==group.Issued && team.RunOrder<0 &&
                        Array.TrueForAll(team.People,p=>p.LastOrder==group.Issued &&
                            (!p.Running || p.Marching && p.Lag>0 && p.MarchPace>1)),"run outlived order");
                    var vehicle=game.Groups[2];
                    Check(game.Move(vehicle,goal,true) && vehicle.Task=="Reverse","vehicle told to hurry doesn't drive backwards");
                }
                else GroundContacts(game.Map,start);
                return (distance,fatigue);
            }
            var normal=Travel(false);
            var fast=Travel(true);
            Check(fast.distance>normal.distance*1.25f && fast.fatigue>normal.fatigue*2,
                "run should cover more ground and cost more effort");
        }
    }
}
