using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal sealed class BatteryRig
        {
            internal readonly VehicleSpec Spec;
            internal readonly MeshFilter Deck;
            internal readonly Transform Yoke, Tube;
            internal const int RackCount=4;
            readonly MeshFilter[] racks=new MeshFilter[RackCount];
            readonly Mesh[] loads;
            readonly Role role;
            readonly Transform chassis;
            readonly float rest, elevation;
            float lastSwing, lastPitch, lastSlide;
            Vector2 lastLay;
            Quaternion lastHome;
            int rounds=-1;

            internal BatteryRig(Transform body,Profile unit,Faction faction,ConstructionKit kit,ref Renderer[] parts)
            {
                chassis=body;
                role=unit.Family;
                Spec=VehicleLibrary.For(unit,faction);
                var paint=parts[0].sharedMaterial;
                // Keep the original sibling indices for axle and hit-plate binding.
                foreach (var part in parts)
                {
                    string name=part.name;
                    if (name.Contains("_Turret") || name.EndsWith("_Cradle") || name.EndsWith("_Emitter") ||
                        name.Contains("_Canopy") || name.Contains("_Freight") || name.EndsWith("_Bow_Detail"))
                        part.gameObject.SetActive(false);
                }
                var model=kit.Armament(unit);
                var (aft,height,_,raise)=Skirmish.BatteryMount(role);
                rest=role==Role.Sokol ? 11 : role==Role.Katyusha ? 6 : 3;
                elevation=raise;
                Deck=Fit(model.Deck,body,Vector3.zero);
                Yoke=Fit(model.Yoke,body,new Vector3(0,height,aft)).transform;
                Tube=Fit(model.Tube,Yoke,Vector3.zero).transform;
                Tube.localRotation=Quaternion.Euler(rest,0,0);
                lastPitch=rest;
                loads=model.Loads;
                bool rail=Profile.RocketBattery(role);
                for (int i=0;i<racks.Length;i++)
                {
                    racks[i]=Fit(loads[0],rail ? Tube : body,Rack(role,i));
                    if (!rail) racks[i].transform.localRotation=Quaternion.Euler(90,0,0);
                }
                parts=body.GetComponentsInChildren<Renderer>();

                MeshFilter Fit(Mesh mesh,Transform parent,Vector3 at)
                {
                    var obj=new GameObject(mesh.name);
                    var part=obj.transform;
                    part.SetParent(parent,false);
                    part.localPosition=at;
                    var filter=obj.AddComponent<MeshFilter>();
                    obj.AddComponent<MeshRenderer>().sharedMaterial=paint;
                    filter.sharedMesh=mesh;
                    return filter;
                }
            }

            internal static Vector3 Rack(Role role,int i) => role switch
            {
                Role.Badger=>new(i<2 ? -1.13f : 1.13f,3.13f,.07f+.74f*(i%2)),
                Role.Sokol=>new(i<2 ? -.47f : .47f,1.74f,3.12f+.49f*(i%2)),
                _=>(Vector3)Skirmish.RailOffset(role,i*(Profile.Roster[(int)role].PersonalStores/RackCount))
            };

            // Sample the discharge on the simulation clock. The load starts at zero
            // on the launch tick and the rails settle before the next ripple.
            static float SinceShot(Person p,float now) => p!=null && p.MortarFireUntil>0 ?
                (now-(p.MortarFireUntil-Person.FireGestureTicks))*Skirmish.Step : -1;

            internal float Suspension(Person p,float now)
            {
                float age=SinceShot(p,now);
                if (age<=0 || age>=.9f) return 0;
                // The carriage takes the first blow. Weight reaches the springs
                // a little later, with one smaller rebound in the other direction.
                float t=role==Role.Sokol ? age*.64f : age;
                float load=Stroke(t,.02f,.11f,.13f,.31f)-.36f*Stroke(t,.24f,.36f,.38f,.56f);
                return load*(role switch
                {
                    Role.Sokol=>3.15f, Role.Badger=>1.25f, Role.Branik=>1.85f, _=>1.5f
                });
            }

            internal void Pose(Person p,float now,bool own,float impact)
            {
                // A closed rack gives away no reserve count on a contact or preview.
                int count=p==null ? 0 : own ? p.Ammo : -1;
                if (count!=rounds)
                {
                    int capacity=loads.Length-1;
                    for (int i=0;i<racks.Length;i++)
                    {
                        int left=Mathf.Clamp(count-i*capacity,0,capacity);
                        if (rounds>=0 && count>=0 && left==Mathf.Clamp(rounds-i*capacity,0,capacity)) continue;
                        racks[i].sharedMesh=count<0 ? loads[0] : left>0 ? loads[left] : null;
                    }
                    rounds=count;
                }

                var team=p?.Team;
                float set=team==null ? 0 : team.LaidAt>=0 ? 1-(team.LaidAt-now)/team.Stats.SetTicks :
                    team.PackUntil>now ? (team.PackUntil-now)/team.Stats.PackTicks : 0;
                var lay=team?.Lay ?? Vector2.zero;
                float swing=lay.sqrMagnitude>.5f ? Mathf.SmoothStep(0,1,(set-.18f)/.82f) : 0;
                if (swing>0)
                {
                    // The bed can rock under a fixed world-space firing direction.
                    var home=chassis.rotation;
                    if (swing!=lastSwing || !home.Equals(lastHome) || !lay.Equals(lastLay))
                    {
                        Yoke.rotation=Quaternion.Slerp(home,Quaternion.LookRotation(-lay.World(0)),swing);
                        lastHome=home;
                        lastLay=lay;
                    }
                }
                else if (lastSwing!=0) Yoke.localRotation=Quaternion.identity;
                lastSwing=swing;
                float pitch=Mathf.SmoothStep(rest,elevation,set)-9*impact;
                float slide=0, age=SinceShot(p,now);
                if (age>0 && age<1)
                {
                    // The gun runs back along its bore and returns under damping.
                    // The open rails flex at the pivot without sliding off the bed.
                    if (role==Role.Sokol)
                    {
                        slide=.68f*Stroke(age,0,.085f,.16f,1);
                        pitch+=1.6f*Stroke(age,0,.12f,.14f,.56f);
                    }
                    else if (role==Role.Badger)
                    {
                        slide=.18f*Stroke(age,0,.06f,.09f,.45f);
                        pitch+=2.2f*Stroke(age,0,.08f,.1f,.36f);
                    }
                    else
                    {
                        float flick=Stroke(age,0,.068f,.09f,.25f)-.31f*Stroke(age,.19f,.29f,.31f,.52f);
                        pitch+=flick*(role==Role.Branik ? 3.4f : 2.65f);
                    }
                }
                if (pitch==lastPitch && slide==lastSlide) return;
                lastPitch=pitch;
                lastSlide=slide;
                var turn=Quaternion.Euler(pitch,0,0);
                Tube.SetLocalPositionAndRotation(turn*Vector3.forward*slide,turn);
            }
        }

        internal sealed partial class ConstructionKit
        {
            readonly Dictionary<Role,(Mesh Deck,Mesh Yoke,Mesh Tube,Mesh[] Loads)> armaments=new();

            internal void ClearArmaments()
            {
                foreach (var (deck,yoke,tube,loads) in armaments.Values)
                {
                    Clear(deck); Clear(yoke); Clear(tube);
                    foreach (var mesh in loads) Clear(mesh);
                }
                armaments.Clear();

                static void Clear(Mesh mesh)
                {
                    if (Application.isPlaying) Object.Destroy(mesh);
                    else Object.DestroyImmediate(mesh);
                }
            }

            // VehicleWorks reserves these weathered finishes for the fleet.
            const Tile Enamel=(Tile)53, Armor=(Tile)54, Panel=(Tile)58, Black=(Tile)10;

            internal (Mesh Deck,Mesh Yoke,Mesh Tube,Mesh[] Loads) Armament(Profile unit)
            {
                var role=unit.Family;
                if (armaments.TryGetValue(role,out var cached)) return cached;
                var (aft,height,length,_)=Skirmish.BatteryMount(role);
                bool mortar=role==Role.Badger, rockets=Profile.RocketBattery(role), katyusha=role==Role.Katyusha;
                float floor=mortar ? 2.93f : 1.36f;
                float baseY=height-(mortar ? .32f : .8f);
                float width=mortar ? .38f : katyusha ? 1.22f : rockets ? 1.01f : .51f;

                ResetParts();
                Block(0,Armor,0,floor+.08f,aft,mortar ? 1.93f : 2.14f,.2f,mortar ? 1.73f : 2.38f);
                if (!mortar)
                {
                    for (int s=-1;s<=1;s+=2)
                    for (int e=-1;e<=1;e+=2)
                        Beam(0,Enamel,new(s*.86f,floor+.13f,aft+e*1.04f),new(s*.44f,baseY,aft+e*.32f),.17f,.22f);
                    Block(0,Tile.Alloy,0,baseY-.09f,aft,1.43f,.18f,1.18f);
                }
                if (!rockets)
                    for (int i=0;i<BatteryRig.RackCount;i++)
                    {
                        var rack=BatteryRig.Rack(role,i);
                        float w=mortar ? .49f : .87f, d=mortar ? .68f : .43f;
                        Block(0,Tile.Crate,rack.x,(rack.y+floor)*.5f,rack.z,w,rack.y-floor,d);
                        Block(0,Black,rack.x,rack.y,rack.z,w-.054f,.015f,d-.054f);
                    }
                var deck=EndDistrict("Weapon bed");

                ResetParts();
                Block(0,Tile.Alloy,0,baseY-height+.05f,0,width*2+.15f,.13f,mortar ? .78f : 1.14f);
                Block(0,Tile.Steel,0,0,0,width*2,.15f,.15f);
                for (int s=-1;s<=1;s+=2)
                {
                    float h=height-baseY;
                    Block(0,Panel,s*width,.08f-h*.5f,0,.14f,h+.14f,.56f);
                    Block(0,Tile.Steel,s*(width+.08f),0,0,.075f,.24f,.24f);
                    if (mortar)
                    {
                        // Open armoured roof leaves flank the elevated mortar.
                        Block(0,Tile.Alloy,s*.53f,-.205f,0,.3f,.1f,1.1f);
                        Block(0,Armor,new(s*.68f,.01f,0),new(.1f,.72f,1.34f),Quaternion.Euler(0,0,-s*21),101);
                        Block(0,Tile.Team,new(s*.74f,.17f,0),new(.115f,.14f,1.36f),Quaternion.Euler(0,0,-s*21),101);
                    }
                    else if (!rockets)
                    {
                        // Split shield leaves the recuperators free to rise between its wings.
                        var rake=Quaternion.Euler(0,-s*18,0);
                        Block(0,Armor,s*.51f,-.2f,-.39f,.13f,.29f,.62f);
                        Block(0,Enamel,new(s*.72f,.16f,-.56f),new(.78f,1.09f,.11f),rake,101);
                        Block(0,Tile.Team,new(s*.72f,.44f,-.56f),new(.8f,.12f,.13f),rake,101);
                    }
                }
                var yoke=EndDistrict("Trunnions");

                ResetParts();
                if (katyusha)
                {
                    // Each open beam carries one rocket above and another below.
                    float span=length+.24f, mid=.4f-span*.5f, bay=(span-.28f)/3;
                    float edge=width-.05f;
                    for (int i=0;i<unit.PersonalStores/2;i++)
                    {
                        float x=Skirmish.RailOffset(role,i).x;
                        Block(0,Tile.Steel,x,0,mid,.052f,.13f,span);
                        for (int s=-1;s<=1;s+=2)
                            Block(0,Tile.Alloy,x,s*.067f,mid,.145f,.024f,span);
                    }
                    for (int i=0;i<4;i++)
                    {
                        float z=.26f-i*bay;
                        Block(0,Enamel,0,0,z,2*edge,.12f,.14f);
                        for (int s=-1;s<=1;s+=2)
                        {
                            float x=s*edge;
                            Block(0,i==3 ? Tile.Team : Armor,x,0,z,.074f,.6f,.14f);
                            if (i<3) Beam(0,Tile.Steel,new(x,-.27f,z),new(x,.27f,z-bay),.056f,.06f);
                        }
                    }
                    for (int s=-1;s<=1;s+=2)
                    {
                        float x=s*edge;
                        Block(0,Enamel,x,.27f,mid,.068f,.072f,span);
                        Block(0,Enamel,x,-.27f,mid,.068f,.072f,span);
                    }
                }
                else if (rockets)
                {
                    for (int i=0;i<BatteryRig.RackCount;i++)
                    {
                        float x=BatteryRig.Rack(role,i).x;
                        Block(0,Tile.Steel,x,-.17f,-1.06f,.32f,.09f,3.12f);
                        for (int s=-1;s<=1;s+=2)
                            Block(0,Tile.Alloy,x+s*.17f,-.09f,-1.06f,.044f,.19f,3.12f);
                    }
                    for (int i=0;i<3;i++)
                    {
                        float z=.12f-i*1.18f;
                        Block(0,Enamel,0,-.27f,z,1.96f,.13f,.15f);
                        Block(0,Tile.Hazard,0,.205f,z,1.94f,.066f,.12f);
                        for (int s=-1;s<=1;s+=2) Block(0,Armor,s*.92f,-.04f,z,.09f,.54f,.14f);
                    }
                }
                else
                {
                    float r=mortar ? .115f : .14f;
                    float sleeve=mortar ? -.57f : -1.84f;
                    Block(0,Armor,0,0,.08f,mortar ? .32f : .51f,mortar ? .33f : .48f,mortar ? .33f : .78f);
                    Barrel(0,0,Tile.Alloy,-length+.17f,r,sleeve,r);
                    Barrel(0,0,Enamel,sleeve,r+.055f,0,r+.055f);
                    Barrel(0,0,Tile.Steel,sleeve,r,sleeve,r+.055f);
                    Barrel(0,0,Tile.Alloy,-length+.17f,r+.025f,-length+.17f,r);
                    Barrel(0,0,Tile.Steel,-length,r+.025f,-length+.17f,r+.025f);
                    Barrel(0,0,Tile.Steel,-length,r*.62f,-length,r+.025f);
                    Barrel(0,0,Black,-length+.14f,0,-length,r*.62f);
                    if (!mortar)
                    {
                        for (int s=-1;s<=1;s+=2)
                        {
                            Barrel(.14f*s,.2f,Panel,-1.65f,.092f,.06f,.092f);
                            Barrel(.14f*s,.2f,Tile.Steel,-1.65f,0,-1.65f,.092f);
                            Block(0,Armor,.19f*s,0,-length+.27f,.105f,.34f,.48f);
                            for (int i=0;i<2;i++)
                                Block(0,Black,.245f*s,0,-length+.15f+.2f*i,.012f,.19f,.105f);
                        }
                    }
                }
                var tube=EndDistrict(rockets ? "Launch rails" : mortar ? "Mortar" : "Howitzer");

                var loads=new Mesh[1+unit.PersonalStores/BatteryRig.RackCount];
                ResetParts();
                // Share the same partial-load meshes across both halves of both tiers.
                float lane=katyusha ? Skirmish.RailOffset(role,1).x-Skirmish.RailOffset(role,0).x : 0;
                if (katyusha)
                {
                    float span=lane*(loads.Length-2);
                    Block(0,Tile.Tarp,span*.5f,0,(.35f-length)*.5f,span+.25f,.24f,length+.35f);
                }
                else
                    Block(0,Tile.Tarp,0,0,rockets ? -1.08f : -.06f,rockets ? .29f : mortar ? .49f : .87f,
                        rockets ? .29f : mortar ? .68f : .43f,rockets ? 2.95f : .14f);
                loads[0]=EndDistrict("Covered rack");
                ResetParts();
                for (int i=0;i<loads.Length-1;i++)
                {
                    float x=rockets ? i*lane : mortar ? (i%2-.5f)*.197f : (i-1)*.27f;
                    float y=mortar ? (i/2-1)*.2f : 0;
                    float tip=rockets ? -length : mortar ? -.32f : -.66f;
                    float radius=katyusha ? .108f : rockets ? .142f : mortar ? .076f : .109f;
                    float shoulder=katyusha ? tip+.46f : tip*.78f;
                    Barrel(x,y,Tile.Steel,tip,0,shoulder,radius);
                    Barrel(x,y,Tile.Hazard,shoulder,radius,shoulder+.046f,radius);
                    Barrel(x,y,Enamel,shoulder+.046f,radius,rockets ? .35f : 0,radius);
                    if (rockets) Barrel(x,y,Black,.35f,radius,.35f,0);
                    if (katyusha)
                    {
                        Barrel(x,y,Panel,-.22f,.11f,-.12f,.11f);
                        Block(0,Tile.Steel,x,y,.14f,.264f,.026f,.34f);
                        Block(0,Tile.Steel,x,y,.14f,.026f,.22f,.34f);
                    }
                    loads[i+1]=EndDistrict(rockets ? "Rocket" : "Ready rounds");
                }
                return armaments[role]=(deck,yoke,tube,loads);
            }

            // A tapered band, lip or recessed bore along local -Z. Duplicate
            // the seam per face, just like Solid, to stay within one swatch.
            void Barrel(float x,float y,Tile tile,float front,float r,float back,float radius)
            {
                const int sides=12;
                int id=(int)tile;
                var corner=new Vector2((id%8+.068f)/8,1-(id/8+.932f)/8);
                var start=new Vector3(x,y,front);
                var end=new Vector3(x,y,back);
                var a=Vector3.right;
                for (int i=1;i<=sides;i++)
                {
                    float angle=i*(2*Mathf.PI/sides);
                    var b=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
                    var along=(b-a).normalized;
                    var normal=Vector3.Cross(along,end-start+a*(radius-r)).normalized;
                    points.Add(start+a*r); points.Add(start+b*r);
                    points.Add(end+b*radius); points.Add(end+a*radius);
                    for (int j=0;j<4;j++)
                    {
                        normals.Add(normal);
                        tangents.Add(new Vector4(along.x,along.y,0,1));
                        uv.Add(corner+new Vector2(j is 1 or 2 ? .108f : 0,j>=2 ? .108f : 0));
                    }
                    a=b;
                }
            }
        }
    }
}
