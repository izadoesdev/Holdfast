using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Art/district.py's Village atlas. Keep doors, masonry and the original
        // FBXs on the same material, including the unclaimed search sites.
        internal enum Finish
        {
            Alloy, Bag, Bark, Brick, Canvas, Cargo,
            Crate, Cream, Crete, Glass, Lamp, Log,
            Night, Plank, Red, Roof, Rust, Steel,
            Straw, Trim, Vent, Web, Wood, Zinc,
            Plaster, Clay, Timber, Decking, Fabric, Rug
        }

        static readonly System.Type[] meshParts={typeof(MeshFilter),typeof(MeshRenderer)};
        internal static MeshRenderer AttachMesh(Transform parent,Mesh mesh,Material paint,string name=null)
        {
            var part=new GameObject(name ?? mesh.name,meshParts);
            part.transform.SetParent(parent,false);
            part.GetComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=paint;
            return renderer;
        }

        readonly Dictionary<(Mesh source,int variant),Mesh> districtMeshes=new();
        readonly CombineInstance[] roofParts=new CombineInstance[2];
        Mesh roofFlight, gallery, ridge;

        // The FBX import mirrors model x. Keep collision in the original frame.
        static Rect RoofOpening
        {
            get
            {
                var well=Architecture.Stairwell;
                return Rect.MinMaxRect(-well.xMax,well.yMin,-well.xMin,well.yMax);
            }
        }

        void ClearDistrict()
        {
            foreach (var mesh in districtMeshes.Values) Object.Destroy(mesh);
            districtMeshes.Clear();
            windowSkies.Clear();
            floorPaint.Clear();
            if (roofFlight) Object.Destroy(roofFlight);
            if (gallery) Object.Destroy(gallery);
            if (ridge) Object.Destroy(ridge);
        }

        void DressDistrict(Building b)
        {
            var s=b.Data;
            float span=2*s.Half.magnitude;
            b.RoomBounds=new Bounds(b.Body.position+Vector3.up*(s.Height*.5f),new Vector3(span,s.Height,span));
            if (s.Model=="Hangar")
            {
                if (!gallery) gallery=kit.Gallery(s.Floor);
                b.Rooms=Attach(gallery,true);
            }
            if (!b.Roof || (s.Variant==0 && !s.HasTerrace)) return;
            if (!s.HasTerrace)
            {
                // Keep the existing pitch, dormers and authored damaged roof.
                // Batch the extra silhouette into the intact roof's single draw.
                var filter=b.Roof.GetComponent<MeshFilter>();
                var source=filter.sharedMesh;
                int type=s.Variant%2;
                // The second barn style already has a full-length glazed ridge.
                if (s.Model=="Barn" && type==1 && b.Roof.name.Contains("_Style1_")) return;
                if (!districtMeshes.TryGetValue((source,type),out var roof))
                {
                    ridge=kit.Ridge(s,type==1,ridge);
                    roof=new Mesh { name=source.name+" "+ridge.name };
                    roofParts[0]=new CombineInstance { mesh=source,transform=Matrix4x4.identity };
                    roofParts[1]=new CombineInstance { mesh=ridge,transform=filter.transform.worldToLocalMatrix*b.Body.localToWorldMatrix };
                    roof.CombineMeshes(roofParts);
                    districtMeshes.Add((source,type),roof);
                }
                filter.sharedMesh=roof;
                return;
            }

            if (s.Shell==null) return;
            // The commercial roofs already have a matching deck and hatch.
            if (s.Plan==null)
            {
                b.Roof=Replace(b.Roof,false);
                b.RoofDamaged=Replace(b.RoofDamaged,true);
                OpenLanding(b);
            }
            if (!roofFlight) roofFlight=kit.Flight(s.Floor+Structure.Upstairs);
            b.RoofStairs=Attach(roofFlight,true);
            b.Storey.Add((b.RoofStairs,b.Paint));

            Renderer Replace(Renderer pitched,bool damaged)
            {
                pitched.gameObject.SetActive(false);
                // Every gable style of this footprint uses the same deck.
                var key=(b.Ground.GetComponent<MeshFilter>().sharedMesh,damaged ? -s.Variant : s.Variant);
                if (!districtMeshes.TryGetValue(key,out var deck))
                {
                    deck=kit.Terrace(s,damaged);
                    districtMeshes.Add(key,deck);
                }
                return Attach(deck);
            }

            Renderer Attach(Mesh mesh,bool interior=false)
            {
                var renderer=AttachMesh(b.Body,mesh,b.Paint);
                if (interior)
                {
                    renderer.enabled=false;
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                return renderer;
            }
        }

        // The floorboards and exterior walls share a renderer. Only the low
        // inspection mesh can take the room probe without dimming the facade.
        readonly Stack<MaterialPropertyBlock> floorPaint=new();
        struct CutFloor
        {
            Renderer shell;
            LightProbeUsage original;
            MaterialPropertyBlock paint;
            Stack<MaterialPropertyBlock> pool;

            public Renderer Bind(Renderer part,Stack<MaterialPropertyBlock> unused)
            {
                if (shell || !part) return shell;
                shell=part;
                original=part.lightProbeUsage;
                if (part.HasPropertyBlock())
                {
                    pool=unused;
                    paint=pool.Count==0 ? new MaterialPropertyBlock() : pool.Pop();
                    part.GetPropertyBlock(paint);
                }
                return shell;
            }

            public void Restore()
            {
                if (shell)
                {
                    shell.lightProbeUsage=original;
                    shell.SetPropertyBlock(paint!=null && !paint.isEmpty ? paint : null);
                }
                if (paint!=null) pool.Push(paint);
                this=default;
            }
        }

        readonly Plane[] roomPlanes=new Plane[6];
        readonly Dictionary<Structure,WindowSky> windowSkies=new();
        readonly MaterialPropertyBlock roomLight=new();
        readonly SphericalHarmonicsL2[] roomProbe=new SphericalHarmonicsL2[1];
        (Color sky,Color horizon,Color ground,Vector3 ray,Color sun,float night) daylight;
        int lightVersion;

        void RoomDaylight(Camera camera)
        {
            GeometryUtility.CalculateFrustumPlanes(camera,roomPlanes);
            var sun=RenderSettings.sun;
            var current=(RenderSettings.ambientSkyColor.linear,RenderSettings.ambientEquatorColor.linear,
                RenderSettings.ambientGroundColor.linear,Landscape.LightRay,
                sun ? sun.color.linear*sun.intensity : Color.black,1-Landscape.DaylightFactor);
            if (current==daylight) return;
            daylight=current;
            ++lightVersion;
        }

        void LightRooms(Building b,Camera camera)
        {
            // Faded has no shadow pass. Keep the actual roof, walls and deck
            // between the sun and the people below throughout the crossfade.
            if (b.Open>.02f) Cast(b.StandingRoof);
            if (b.Lowered) Cast(b.StandingLower);
            if (b.Inspecting || b.Cut>.02f) Cast(b.StandingUpper);

            if (!GeometryUtility.TestPlanesAABB(roomPlanes,b.RoomBounds)) return;
            if (!windowSkies.TryGetValue(b.Data,out var street))
            {
                street=new WindowSky(buildings,b);
                windowSkies.Add(b.Data,street);
            }
            if (!street.Refresh(game.Map,b.Data) && b.LightVersion==lightVersion) return;
            b.LightVersion=lightVersion;
            roomProbe[0]=RoomProbe(b,false,street);
            Fill(b.Rooms);
            if (b.Lowered) Fill(b.LowerFloor.Bind(b.StandingLower,floorPaint));
            if (!b.Data.TwoStorey || b.Cut>=.98f) return;
            roomProbe[0]=RoomProbe(b,true,street);
            Fill(b.Loft);
            Fill(b.RoofStairs);
            if (b.Inspecting) Fill(b.UpperFloor.Bind(b.StandingUpper,floorPaint));

            void Fill(Renderer part)
            {
                if (!part || !part.enabled) return;
                part.GetPropertyBlock(roomLight);
                roomLight.CopySHCoefficientArraysFrom(roomProbe);
                part.lightProbeUsage=LightProbeUsage.CustomProvided;
                part.SetPropertyBlock(roomLight);
            }

            void Cast(Renderer part)
            {
                if (!part || !part.TryGetComponent<MeshFilter>(out var filter)) return;
                var draw=new RenderParams(b.Paint) { camera=camera,shadowCastingMode=ShadowCastingMode.ShadowsOnly };
                Graphics.RenderMesh(draw,b.StandingMesh(filter),0,filter.transform.localToWorldMatrix);
            }
        }

        // The same street can cover a downstairs window but leave the loft
        // looking over the opposite roof. Use the district buildings alone,
        // so a hidden construction or a camera cut cannot change the light.
        sealed class WindowSky
        {
            readonly List<(Building building,int stage)> neighbours;
            readonly Vector3[] horizon;

            public WindowSky(List<Building> district,Building room)
            {
                var street=room.RoomBounds;
                street.Expand(32); // sixteen metres beyond each wall
                foreach (var other in district)
                    if (other!=room && other.Data.CanAdapt && street.Intersects(other.RoomBounds))
                        (neighbours??=new()).Add((other,-1));
                if (neighbours!=null) horizon=new Vector3[room.Data.Holders.Length];
            }

            public (float cover,float beam) Exposure(int window,Vector2 facing,Vector3 ray)
            {
                var toward=-ray.Ground();
                float beam=Mathf.Max(0,Vector2.Dot(toward,facing));
                if (horizon==null) return (0,beam);
                var edge=horizon[window];
                // Interpolate between the centre and the 45-degree side
                // sample as the sun moves past the edge of a roof.
                if (beam>0)
                {
                    float across=Vector2.Dot(toward,Vector2.Perpendicular(facing))/beam;
                    float ridge=Mathf.Lerp(edge.y,across<0 ? edge.x : edge.z,Mathf.Abs(across));
                    if (ridge>0) beam*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(ridge-.1f,ridge+.1f,-ray.y));
                }
                return ((edge.x+2*edge.y+edge.z)*.25f,beam);
            }

            public bool Refresh(Battlefield map,Structure room)
            {
                if (neighbours==null) return false;
                bool changed=false;
                for (int n=0;n<neighbours.Count;n++)
                {
                    var (other,stage)=neighbours[n];
                    if (stage==other.Data.Stage) continue;
                    neighbours[n]=(other,other.Data.Stage);
                    changed=true;
                }
                if (!changed) return false;

                // Cache the sine of the elevation at three bearings across
                // each pane. A gap between buildings still admits side light.
                System.Array.Clear(horizon,0,horizon.Length);
                float floor=map.Natural(room.Center)+room.Floor;
                foreach (var (other,_) in neighbours)
                {
                    var house=other.Data;
                    if (house.Collapsed) continue;
                    float height=house.WallHeight;
                    if (house.Damaged && !house.HasTerrace && !house.Tower)
                    {
                        float lintel=house.Floor+(house.TwoStorey ? Structure.Upstairs : 0)+house.DoorHeight;
                        height=other.StandingRoof ? Mathf.Lerp(lintel,height,.5f) : lintel;
                    }
                    float top=map.Natural(house.Center)+height;
                    var footprint=new Bounds(Vector3.zero,house.Half.World(1)*2);
                    for (int i=0;i<horizon.Length;i++)
                    {
                        if (room.IsRoof(i)) continue;
                        float rise=top-(floor+room.Storey(i)+1.45f);
                        if (rise<=0) continue;
                        var start=house.ToLocal(room.Window(i)).World(0);
                        var forward=house.ToLocal(house.Center+room.Facing(i));
                        // ToLocal mirrors X, reversing the world-space perpendicular.
                        var side=-Vector2.Perpendicular(forward);
                        for (int j=0;j<3;j++)
                        {
                            var ray=new Ray(start,(forward+side*(j-1)).World(0));
                            if (!footprint.IntersectRay(ray,out float distance)) continue;
                            float elevation=rise/Mathf.Sqrt(rise*rise+distance*distance);
                            horizon[i][j]=Mathf.Max(horizon[i][j],elevation);
                        }
                    }
                }
                return true;
            }
        }

        SphericalHarmonicsL2 RoomProbe(Building b,bool upper,WindowSky street)
        {
            var s=b.Data;
            var (sky,horizon,ground,ray,sun,night)=daylight;
            bool top=upper || !s.TwoStorey;
            float overhead=!top ? 0 : !b.StandingRoof ? 1 : s.Tower ? 0 : s.HasTerrace ? .05f : s.Damaged ? .34f : 0;
            float transmission=1-.32f*s.Fortification;
            float deck=game.Map.Natural(s.Center)+s.Floor+(upper ? Structure.Upstairs : 0);
            var light=new SphericalHarmonicsL2();
            float windows=0;
            // The fixed floor plan supplies the apertures, never occupancy.
            // Weight the patch of sky by its solid angle and the rising ground
            // outside the sill. High galleries admit light above head height.
            for (int i=0;i<s.Holders.Length;i++)
            {
                if (s.Level(i)!=(upper ? 1 : 0)) continue;
                var window=s.Window(i);
                var facing=s.Facing(i);
                float rise=game.Map.Natural(window+facing*4)-deck;
                float area=transmission*Mathf.InverseLerp(3,-1,rise);
                if (!upper && s.Plan is { display: > 0 } plan && s.ToLocal(window).y < -s.Half.y)
                    area*=plan.display;
                float weight=area/(window-s.Center).sqrMagnitude;
                var (cover,beam)=street.Exposure(i,facing,ray);
                var direction=facing.World(.48f+(upper ? 0 : s.Storey(i))).normalized;
                var diffuse=Color.Lerp(sky*.62f,horizon*.24f,cover);
                light.AddDirectionalLight(direction,diffuse+sun*(.16f*beam),weight);
                windows+=weight*(1-.8f*cover);
            }
            for (int i=0;i<s.FractureCount;i++)
            {
                var hit=s.Fracture(i);
                if (!hit.Opened || !hit.Opening(s).Contains(hit.Point.Ground().World(deck-s.Foundation+1.38f))) continue;
                var normal=hit.Normal;
                light.AddDirectionalLight((s.ToWorld(normal)-s.Center).World(.36f).normalized,sky,.18f);
                windows+=.16f;
            }
            if (s.Damaged && !s.Tower)
            {
                var hit=BreakAtWall(s,out _);
                var gap=b.Body.TransformDirection(hit.normalized.World(.56f)).normalized;
                light.AddDirectionalLight(gap,sky,.26f);
            }
            float access=Mathf.Clamp01(windows+overhead+(s.Damaged ? .24f : 0));
            // Filter the return from the street through the wall finish.
            // As masonry falls away, more of the light comes from outside.
            var wall=WallFinish(s) switch
            {
                Finish.Timber or Finish.Log => new Color(.86f,.62f,.39f),
                Finish.Brick => new Color(.94f,.56f,.43f),
                Finish.Cargo => new Color(.61f,.72f,.76f),
                _ => new Color(1,.94f,.82f)
            };
            var bounce=Color.Lerp(ground,sky,.08f);
            bounce*=Color.Lerp(wall,Color.white,access*.45f+.15f*s.Stage);
            light.AddAmbientLight(horizon*(.22f+.33f*access)+bounce*(.24f+.32f*access));
            light.AddDirectionalLight(Vector3.down,bounce,.36f*access);
            light.AddDirectionalLight(Vector3.up,sky,.1f+.23f*windows+.64f*overhead);
            if (b.LitWindows)
                light.AddAmbientLight(new Color(.23f,.098f,.03f)*(night*night));
            return light;
        }

        // The added flight stacks over the first. Art/interior.py closes the
        // short end of the landing with a rail. Take just that rail out of each
        // furnishing once, before the cutaway and damage copies are prepared.
        void OpenLanding(Building b)
        {
            var filter=b.Loft.GetComponent<MeshFilter>();
            var source=filter.sharedMesh;
            if (!districtMeshes.TryGetValue((source,0),out var room))
            {
                var local=b.Body.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                var vertices=wallVertices;
                var triangles=paneIndices;
                source.GetVertices(vertices);
                source.GetTriangles(triangles,0);
                for (int part=1;part<source.subMeshCount;part++)
                {
                    source.GetTriangles(landingPart??=new(),part);
                    triangles.AddRange(landingPart);
                }
                float floor=b.Data.Floor+Structure.Upstairs;
                var well=RoofOpening;
                int kept=0;
                for (int i=0;i<triangles.Count;i+=3)
                {
                    var p=local.MultiplyPoint3x4((vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3);
                    if (p.x>well.xMin-.01f && p.x<well.xMax+.01f && p.z>well.yMax-.01f &&
                        p.z<well.yMax+.06f && p.y>=floor-.01f && p.y<floor+1) continue;
                    triangles[kept++]=triangles[i];
                    triangles[kept++]=triangles[i+1];
                    triangles[kept++]=triangles[i+2];
                }
                room=Object.Instantiate(source);
                room.SetTriangles(triangles,0,kept,0,false);
                districtMeshes.Add((source,0),room);
            }
            filter.sharedMesh=room;
        }
        List<int> landingPart;

        // Subtract the very same six planes as Structure.WallBlocks. Keep the
        // outside of each plane, passing the remainder on to the next one.
        // Whole triangles can span a floor, so centroid culling loses intact bays.
        internal sealed class WallCutter
        {
            readonly List<Vector3> points=new(), local=new(), normals=new();
            readonly List<Vector4> tangents=new();
            readonly List<Vector2> uv=new();
            List<int> faces=new(), kept=new();

            internal bool Cut(Mesh source,Matrix4x4 frame,Structure house)
            {
                if (!source || !source.isReadable || source.subMeshCount!=1) return false;
                source.GetVertices(points);
                source.GetNormals(normals);
                source.GetTangents(tangents);
                source.GetUVs(0,uv);
                source.GetTriangles(faces,0);
                local.Clear();
                foreach (var v in points) local.Add(frame.MultiplyPoint3x4(v));
                bool changed=false;
                System.Span<int> polygon=stackalloc int[12], inside=stackalloc int[12], outside=stackalloc int[12];
                for (int w=0;w<house.FractureCount;w++)
                {
                    var hit=house.Fracture(w);
                    if (!hit.Opened) continue;
                    var opening=hit.Opening(house);
                    var lo=opening.min;
                    var hi=opening.max;
                    kept.Clear();
                    for (int j=0;j<faces.Count;j+=3)
                    {
                        int a=faces[j], b=faces[j+1], c=faces[j+2];
                        var min=Vector3.Min(local[a],Vector3.Min(local[b],local[c]));
                        var max=Vector3.Max(local[a],Vector3.Max(local[b],local[c]));
                        if (max.x<=lo.x || min.x>=hi.x || max.y<=lo.y || min.y>=hi.y || max.z<=lo.z || min.z>=hi.z)
                        {
                            kept.Add(a); kept.Add(b); kept.Add(c);
                            continue;
                        }
                        changed=true;
                        polygon[0]=a; polygon[1]=b; polygon[2]=c;
                        int count=3;
                        for (int plane=0;plane<6 && count>=3;plane++)
                        {
                            int axis=plane/2, sign=(plane&1)==0 ? 1 : -1;
                            float edge=sign==1 ? lo[axis] : hi[axis];
                            int n=0,m=0,prev=polygon[count-1];
                            float d=(local[prev][axis]-edge)*sign;
                            for (int k=0;k<count;k++)
                            {
                                int next=polygon[k];
                                float e=(local[next][axis]-edge)*sign;
                                if (d*e<0)
                                {
                                    int split=Interpolate(prev,next,d/(d-e));
                                    inside[n++]=split;
                                    outside[m++]=split;
                                }
                                if (e>=0) inside[n++]=next;
                                if (e<=0) outside[m++]=next;
                                prev=next;
                                d=e;
                            }
                            for (int k=2;k<m;k++)
                            {
                                kept.Add(outside[0]); kept.Add(outside[k-1]); kept.Add(outside[k]);
                            }
                            inside.Slice(0,n).CopyTo(polygon);
                            count=n;
                        }
                    }
                    (faces,kept)=(kept,faces);
                }
                return changed;
            }

            int Interpolate(int a,int b,float t)
            {
                int i=points.Count;
                points.Add(Vector3.LerpUnclamped(points[a],points[b],t));
                local.Add(Vector3.LerpUnclamped(local[a],local[b],t));
                if (normals.Count!=0) normals.Add(Vector3.LerpUnclamped(normals[a],normals[b],t).normalized);
                if (tangents.Count!=0) tangents.Add(Vector4.LerpUnclamped(tangents[a],tangents[b],t));
                if (uv.Count!=0) uv.Add(Vector2.LerpUnclamped(uv[a],uv[b],t));
                return i;
            }

            internal int[] Upload(Mesh mesh)
            {
                mesh.Clear();
                if (points.Count>65535) mesh.indexFormat=IndexFormat.UInt32;
                mesh.SetVertices(points);
                if (normals.Count!=0) mesh.SetNormals(normals);
                if (tangents.Count!=0) mesh.SetTangents(tangents);
                if (uv.Count!=0) mesh.SetUVs(0,uv);
                mesh.SetTriangles(faces,0);
                return faces.ToArray();
            }
        }

        readonly WallCutter cutter=new();

        sealed partial class Building
        {
            FieldView district;
            int seenHits, openHits, seenRepair, lastShed=-1;
            bool cutShell;
            Renderer edges;
            Mesh edgeMesh;
            (Mesh lower,Mesh upper,Mesh lowerCopy,Mesh upperCopy,int opened) panes;

            public void ClearFractures()
            {
                if (district==null) return;
                foreach (var part in Broken.Values) district.wallTopology.Remove(part.copy);
                if (openHits>0)
                {
                    if (panes.lower) Glass.GetComponent<MeshFilter>().sharedMesh=panes.lower;
                    if (panes.upper) UpperGlass.GetComponent<MeshFilter>().sharedMesh=panes.upper;
                    if (LowerPanes) Object.Destroy(LowerPanes);
                    if (UpperPanes) Object.Destroy(UpperPanes);
                    LowerPanes=panes.lowerCopy;
                    UpperPanes=panes.upperCopy;
                    Opened=panes.opened;
                    panes=default;
                }
                if (edges) Object.Destroy(edges.gameObject);
                if (edgeMesh) Object.Destroy(edgeMesh);
                edges=null;
                edgeMesh=null;
                district=null;
                seenHits=openHits=0;
                ++WallRevision;
                LightVersion=-1;
            }

            public void Fractures(FieldView field)
            {
                if (district!=null && seenRepair!=Data.Repaired) Clear();
                if (Data.Collapsed || Data.FractureCount==0)
                {
                    if (district!=null) Clear();
                    return;
                }
                bool exterior=!Inspecting && Cut<.02f && (!Data.Tower || Open<.02f);
                if (edges) edges.enabled=exterior;
                if (seenHits==Data.FractureRevision && cutShell==Data.Damaged) return;
                district=field;
                seenRepair=Data.Repaired;
                int opened=0;
                for (int i=0;i<Data.FractureCount;i++)
                {
                    var hit=Data.Fracture(i);
                    if (hit.Opened) ++opened;
                    if (hit.Tick>lastShed && field.game.Ticks-hit.Tick<3)
                        field.effects.Shedding(Data,hit);
                }
                lastShed=field.game.Ticks;
                seenHits=Data.FractureRevision;
                var kit=field.kit;
                kit.StartDistrict();
                kit.Edges(Data,field.game.Map);
                edgeMesh=kit.EndDistrict("Broken courses",edgeMesh);
                if (!edges) edges=AttachMesh(Body,edgeMesh,Paint);
                edges.enabled=exterior;
                if (opened==openHits && cutShell==Data.Damaged) return;
                if (openHits==0 && opened>0)
                {
                    // OpenWindow makes a writable copy on first use. Keep
                    // the undamaged panes, including any already fired through.
                    panes=(Glass ? Glass.GetComponent<MeshFilter>().sharedMesh : null,
                        UpperGlass ? UpperGlass.GetComponent<MeshFilter>().sharedMesh : null,LowerPanes,UpperPanes,Opened);
                    LowerPanes=UpperPanes=null;
                }
                openHits=opened;
                cutShell=Data.Damaged;
                if (opened==0) return;

                var frame=Matrix4x4.Scale(new Vector3(-1,1,1))*Body.worldToLocalMatrix;
                if (Data.Tower) CutPart(StandingRoof);
                CutPart(StandingLower);
                CutPart(StandingUpper);
                if (!Data.Damaged)
                {
                    if (Data.TwoStorey) CutPart(Whole);
                    foreach (var trim in Trim) CutPart(trim);
                    CutPart(UpperDetail);
                    for (int i=0;i<Data.Holders.Length;i++)
                        if (Data.WindowLost(i)) OpenWindow(i,field.wallVertices,field.paneIndices);
                }
                ++WallRevision;
                LightVersion=-1;

                void CutPart(Renderer renderer)
                {
                    if (!renderer || !renderer.TryGetComponent<MeshFilter>(out var filter)) return;
                    bool present=Broken.TryGetValue(filter,out var part);
                    var source=present ? part.original : StandingMesh(filter);
                    if (!field.cutter.Cut(source,frame*filter.transform.localToWorldMatrix,Data)) return;
                    var mesh=present ? part.copy : new Mesh { name="Breached "+source.name };
                    field.wallTopology[mesh]=field.cutter.Upload(mesh);
                    if (filter.sharedMesh==source) filter.sharedMesh=mesh;
                    bool bend=Data.Damaged && !Data.HasTerrace && renderer==(Data.TwoStorey ? UpperDamaged : ShellDamaged);
                    Broken[filter]=(source,mesh,bend ? mesh.vertices : null,bend ? new Vector3[mesh.vertexCount] : null);
                    if (bend) Bend(renderer,BreakAtWall(Data,out _));
                }
            }
        }

        // A tower leaves its own floor plate, not the small freestanding ruin.
        // Keep the collapsed courses inside the original 1.1 m cover volume.
        Transform TowerRuin(Building b)
        {
            var s=b.Data;
            var h=s.Half;
            var filter=b.Rubble.GetComponent<MeshFilter>();
            var wall=WallFinish(s);
            var strike=BreakAtWall(s,out var outward);
            var facing=Quaternion.LookRotation(outward.World(0));
            kit.StartDistrict();
            kit.Box(Finish.Crete,0,-.12f,0,2*h.x,.68f,2*h.y);
            // Pancaked slabs are staggered toward the failed bay. Windows
            // and beams are still legible at the normal district zoom.
            for (int row=-1;row<=1;row++)
            for (int col=-2;col<=2;col++)
            {
                float x=col*h.x*.386f,z=row*h.y*.62f;
                float angle=(row*5+col)*2.4f+s.Id;
                float lean=Mathf.Sin(angle);
                float crush=Mathf.Clamp01(1-(new Vector2(x,z)-strike).magnitude/h.magnitude);
                for (int layer=0;layer<3;layer++)
                {
                    float y=.26f+layer*(.225f-crush*.046f);
                    kit.Box(layer==1 ? wall : Finish.Crete,x+layer*.08f*lean,y,z+layer*.06f,
                        h.x*.34f,.19f,h.y*.55f,Quaternion.Euler(lean*4,angle*3,layer*2*Mathf.Cos(angle)));
                }
                float span=1.18f+.2f*lean;
                var frame=Quaternion.Euler(0,angle*19,0);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    var offset=frame*new Vector3(sign*span*.5f,0,0);
                    kit.Box(Finish.Trim,x+offset.x,.88f,z+offset.z,.095f,.11f,.98f,frame);
                    offset=frame*new Vector3(0,0,sign*.45f);
                    kit.Box(Finish.Trim,x+offset.x,.88f,z+offset.z,span,.11f,.09f,frame);
                }
                kit.Box(Finish.Rust,x,.97f,z,span*1.48f,.09f,.13f,frame*Quaternion.Euler(0,34,0));
            }
            for (int i=0;i<12;i++)
            {
                var p=strike-outward*(.42f+i*.21f)+Vector2.Perpendicular(outward)*Mathf.Sin(i*1.82f);
                p=Vector2.Max(-h+Vector2.one,Vector2.Min(p,h-Vector2.one));
                kit.Box(i%2==0 ? wall : Finish.Crete,p.x,.84f,p.y,1.4f-i*.07f,.21f,.38f,
                    facing*Quaternion.Euler(12,i*39,6));
            }
            var mesh=kit.EndDistrict("Fallen apartment floors");
            districtMeshes.Add((filter.sharedMesh,-1000-s.Id),mesh);
            filter.sharedMesh=mesh;
            b.Rubble.enabled=true;
            return b.Rubble.transform;
        }

        // BreakOrigin may be inside or outside the shell. Resolve the closest
        // face once in Unity's mirrored building coordinates for both roof and spill.
        static Vector2 BreakAtWall(Structure house,out Vector2 outward)
        {
            var hit=house.ToLocal(house.BreakOrigin);
            hit.x=-hit.x;
            var half=house.Half;
            bool side=half.x-Mathf.Abs(hit.x)<half.y-Mathf.Abs(hit.y);
            outward=side ? new Vector2(Mathf.Sign(hit.x),0) : new Vector2(0,Mathf.Sign(hit.y));
            return side ? new Vector2(outward.x*half.x,Mathf.Clamp(hit.y,-half.y,half.y)) :
                new Vector2(Mathf.Clamp(hit.x,-half.x,half.x),outward.y*half.y);
        }

        static Finish WallFinish(Structure house) => (house.Plan?.wall ?? house.Model) switch
        {
            "brick" or "Barn" => Finish.Brick, "timber" or "Mill" => Finish.Timber,
            "log" => Finish.Log, "cargo" or "Hangar" => Finish.Cargo,
            "cream" => Finish.Cream, "crete" => Finish.Crete, _ => Finish.Plaster
        };

        internal sealed partial class ConstructionKit
        {
            internal void StartDistrict() => ResetParts();

            internal void Box(Finish tile,float x,float y,float z,float w,float h,float d,Quaternion? turn=null) =>
                Solid((int)tile,6,5,new Vector3(x,y,z),new Vector3(w,h,d),turn??Quaternion.identity);

            internal Mesh EndDistrict(string name,Mesh reuse=null)
            {
                indices.Clear();
                Faces(indices,0,points.Count);
                if (reuse)
                {
                    reuse.name=name;
                    UploadDistrict(reuse);
                    return reuse;
                }
                var mesh=Part(name,false);
                mesh.SetTriangles(indices,0);
                return mesh;
            }

            internal void Edges(Structure house,Battlefield map)
            {
                var stone=WallFinish(house);
                bool wood=stone is Finish.Timber or Finish.Log;
                for (int i=0;i<house.FractureCount;i++)
                {
                    var hit=house.Fracture(i);
                    var normal=hit.Normal;
                    normal.x=-normal.x;
                    var tangent=Vector2.Perpendicular(normal);
                    var turn=Quaternion.LookRotation(normal.World(0));
                    var p=hit.Opened ? hit.Opening(house).center : hit.Point;
                    p.x=-p.x;
                    bool standing=house.StandingFace(hit);
                    if (standing && house.Tower && hit.Point.y>house.Plan.top && hit.Opened)
                    {
                        // Above the garrison the survey is solid behind the
                        // exposed bay. Close the recess at its actual back face.
                        var back=p-normal.World(0)*.56f;
                        Box(Finish.Vent,back.x,back.y,back.z,1.44f,1.48f,.08f,turn);
                        for (int sign=-1;sign<=1;sign+=2)
                        {
                            var edge=p-normal.World(0)*.26f;
                            var side=edge+tangent.World(0)*(sign*.76f);
                            Box(Finish.Crete,side.x,side.y,side.z,.08f,1.48f,.52f,turn);
                            Box(Finish.Crete,edge.x,edge.y+sign*.78f,edge.z,1.44f,.08f,.52f,turn);
                        }
                    }
                    float size=hit.Opened ? 1 : Mathf.Clamp01(hit.Wear*6);
                    int count=!standing ? 0 : hit.Opened ? 24 : 8;
                    for (int j=0;j<count;j++)
                    {
                        float phase=j*2.4f+house.Id+i;
                        float a=(j%6-2.5f)*.24f, depth=.19f+.055f*Mathf.Sin(phase);
                        float sign=(j/6&1)==0 ? -1 : 1;
                        bool upright=j>=12;
                        var axis=hit.Opened ? (upright ? tangent*sign*.77f : tangent*a) :
                            tangent*(Mathf.Cos(phase)*size*.46f);
                        float lift=hit.Opened ? (upright ? a : sign*.8f) : Mathf.Sin(phase)*size*.46f;
                        var v=p+axis.World(lift)-normal.World(0)*(hit.Opened ? .084f : 0);
                        var tile=j%5==0 ? stone : wood ? Finish.Bark : j%3==0 ? Finish.Brick : Finish.Crete;
                        Box(tile,v.x,v.y,v.z,upright ? .13f : .24f,upright ? .24f : .15f,hit.Opened ? depth : .048f,
                            turn*Quaternion.Euler(7*Mathf.Sin(phase),0,17*Mathf.Cos(phase)));
                    }
                    // Fragments stop short of the walkable doorstep and keep
                    // their own terrain height when opposite walls sit on a slope.
                    for (int j=0;j<(hit.Opened ? 13 : 4);j++)
                    {
                        float phase=i+j*2.4f;
                        var foot=p.Ground();
                        if (house.Tower && hit.Point.y>house.Plan.top)
                        {
                            if (normal.x!=0) foot.x=normal.x*house.Half.x;
                            else foot.y=normal.y*house.Half.y;
                        }
                        var q=foot+tangent*(Mathf.Sin(phase)*.82f)+normal*(.22f+.084f*j);
                        if (q.y<-house.Half.y+.4f && Mathf.Abs(q.x)<house.DoorHalfWidth+.66f) continue;
                        var world=house.ToWorld(new Vector2(-q.x,q.y));
                        float y=map.Elevation(world)-house.Foundation;
                        float w=.12f+size*(.34f-.022f*j);
                        Box(j%3==0 ? stone : wood ? Finish.Plank : Finish.Crete,q.x,y+.13f*w,q.y,
                            w,.45f*w,.7f*w,Quaternion.Euler(18,phase*41,13));
                    }
                }
            }

            // Keep one rubble draw. First the strike sheds pieces of its own
            // wall. Once the damaged shell opens, its authored piles join them.
            // Each stage extends the same scatter, even across a camera cut.
            internal void Spill(Mesh mesh,Mesh source,Transform body,Structure house,Vector2 hit,Vector2 outward,Battlefield map)
            {
                StartDistrict();
                indices.Clear();
                if (house.Damaged)
                {
                    source.GetVertices(points);
                    source.GetNormals(normals);
                    source.GetTangents(tangents);
                    source.GetUVs(0,uv);
                    source.GetTriangles(indices,0);
                }
                int first=points.Count;
                var along=Vector2.Perpendicular(outward);
                var facing=WallFinish(house);
                // Short, thick fragments settle against the footing. Chips
                // carry farther and broken lengths of timber lie across them.
                const int pieces=16;
                int count=house.Stage*pieces;
                for (int i=0;i<count;i++)
                {
                    float angle=house.Id+i*2.4f;
                    float reach=(i%pieces)/(pieces-1f);
                    float size=Mathf.Lerp(.44f,.09f,reach);
                    bool beam=i%pieces==6;
                    bool slate=i>=2*pieces && !house.HasTerrace && !beam;
                    float width=beam ? 1.18f : slate ? size*1.8f : size;
                    float height=beam ? .095f : slate ? .065f : size*.58f;
                    var p=hit+along*(Mathf.Sin(angle)*(.64f+reach))+
                        outward*(.26f+reach*(1.23f+.64f*Mathf.Cos(angle)));
                    // Leave the step and the swept width of the door clear.
                    float clear=house.DoorHalfWidth+.2f+width;
                    if (p.y<-house.Half.y+width && Mathf.Abs(p.x)<clear)
                        p.x=Mathf.Sign(p.x)*clear;
                    var tile=beam ? Finish.Log : slate ? Finish.Roof : i%3==0 ? Finish.Crete : facing;
                    Box(tile,p.x,height*.33f,p.y,width,height,beam ? .12f : size*.76f,
                        Quaternion.Euler(14*Mathf.Sin(angle),angle*Mathf.Rad2Deg,beam ? 3 : 17*Mathf.Cos(angle)));
                }
                Faces(indices,first,points.Count);
                // All district rubble is authored at the house origin. Follow
                // the surface under each corner, including on falling ground.
                var world=body.localToWorldMatrix;
                for (int i=0;i<points.Count;i++)
                {
                    var v=points[i];
                    var p=world.MultiplyPoint3x4(v);
                    v.y+=map.Elevation(p.Ground())-world.m13;
                    points[i]=v;
                }
                UploadDistrict(mesh);
            }

            void UploadDistrict(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetTangents(tangents);
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(indices,0);
            }

            internal Mesh Ridge(Structure b,bool glazed,Mesh reuse=null)
            {
                StartDistrict();
                bool shed=b.Model=="Hangar", barn=b.Model=="Barn";
                float y=shed ? 5.56f : barn ? 5 : 7.12f;
                if (!glazed)
                {
                    for (int i=0;i<2;i++)
                        Stack(shed ? 1 : 1.55f+i*.79f,y-.77f,shed ? i*2.6f-1.3f : 1.09f,1.88f-i*.32f);
                    return EndDistrict("Double stack",reuse);
                }

                // A run of high lights with a shallow zinc gable, across the
                // house or lengthwise down the hangar between the two vents.
                float cx=shed ? 0 : barn ? 2.19f : .86f;
                float length=shed ? 6.45f : barn ? 2.43f : 3.04f;
                int panes=shed ? 10 : 5;
                void Light(Finish tile,float x,float h,float z,float w,float rise,float d,float tilt=0)
                {
                    if (shed) Box(tile,z,y+h,x,d,rise,w,Quaternion.Euler(0,0,-tilt));
                    else Box(tile,cx+x,y+h,z,w,rise,d,Quaternion.Euler(tilt,0,0));
                }
                Light(Finish.Timber,0,.12f,0,length,.98f,1.13f);
                for (int side=-1;side<=1;side+=2)
                {
                    for (int i=0;i<panes;i++)
                        Light(Finish.Glass,(i+.5f-panes*.5f)*length/panes,.31f,.577f*side,length/panes-.066f,.45f,.04f);
                    Light(Finish.Zinc,0,.7f,.349f*side,length+.26f,.09f,.8f,side*20);
                    Light(Finish.Steel,0,.06f,.61f*side,length+.04f,.063f,.148f);
                }
                Light(Finish.Trim,0,.84f,0,length+.34f,.088f,.15f);
                return EndDistrict("Roof lantern",reuse);
            }

            void Stack(float x,float bottom,float z,float h)
            {
                Box(Finish.Brick,x,bottom+h*.5f,z,.57f,h,.56f);
                Box(Finish.Crete,x,bottom+h,z,.7f,.135f,.7f);
                Box(Finish.Clay,x,bottom+h+.16f,z,.32f,.25f,.32f);
                Box(Finish.Night,x,bottom+h+.29f,z,.224f,.024f,.224f);
            }

            // A loading gallery puts the high industrial sills at chest height.
            // Keep the ramp clear of the sliding doors and central cargo stack.
            internal Mesh Gallery(float slab)
            {
                StartDistrict();
                const float rise=Structure.GalleryRise,run=1.5f;
                float y=slab+rise,tilt=Mathf.Atan2(rise,run);
                for (int side=-1;side<=1;side+=2)
                {
                    for (int bay=0;bay<6;bay++)
                        Box(Finish.Plank,side*3.3f,y-.047f,-4.75f+1.9f*bay,1.3f,.094f,1.899f);
                    for (int edge=-1;edge<=1;edge+=2)
                        Box(Finish.Steel,side*(3.3f+.552f*edge),y-.17f,0,.095f,.157f,11.4f);
                    for (int i=0;i<=5;i++)
                    {
                        float z=-4.35f+i*2;
                        Box(Finish.Steel,side*2.61f,y+.428f,z,.064f,.888f,.064f);
                        Box(Finish.Log,side*2.748f,slab+rise*.5f-.077f,z,.13f,rise-.154f,.149f);
                    }
                    Box(Finish.Rust,side*2.61f,y+.88f,.65f,.064f,.068f,10.1f);
                    Box(Finish.Steel,side*2.61f,y+.42f,.65f,.039f,.042f,10.1f);
                    Box(Finish.Steel,side*2.748f,slab+rise*.5f-.077f,-5.56f,.13f,rise-.154f,.149f);
                    // Shift the centre by half the thickness along the surface
                    // normal so the *top* runs exactly between both waypoints.
                    Box(Finish.Plank,side*(1.90f+.05f*Mathf.Sin(tilt)),slab+rise*.5f-.05f*Mathf.Cos(tilt),-5,
                        Mathf.Sqrt(run*run+rise*rise),.1f,1.05f,Quaternion.Euler(0,0,side*tilt*Mathf.Rad2Deg));
                }
                return EndDistrict("Loading galleries");
            }

            // The second flight leaves the space under the treads open.
            internal Mesh Flight(float y)
            {
                StartDistrict();
                var well=RoofOpening;
                float x=well.center.x,z=well.center.y,rail=well.xMin-.02f;
                float run=well.height/Architecture.Steps,rise=Structure.Upstairs/Architecture.Steps;
                for (int i=0;i<Architecture.Steps;i++)
                {
                    float depth=well.yMax-(i+.5f)*run,top=y+(i+1)*rise;
                    Box(Finish.Plank,x,top-.066f,depth,well.width,.132f,run);
                    Box(Finish.Wood,x,top+.012f,depth+.01f,well.width+.02f,.025f,run+.03f);
                }
                float length=Mathf.Sqrt(well.height*well.height+Structure.Upstairs*Structure.Upstairs);
                var slope=Quaternion.Euler(Mathf.Atan2(Structure.Upstairs,well.height)*Mathf.Rad2Deg,0,0);
                for (int side=-1;side<=1;side+=2)
                    Box(Finish.Log,x+side*(well.width*.5f-.06f),y+Structure.Upstairs*.5f-.055f,z,.087f,.154f,length,slope);
                Box(Finish.Wood,rail,y+Structure.Upstairs*.5f+.95f,z,.055f,.064f,length,slope);
                for (int i=0;i<3;i++)
                    Box(Finish.Timber,rail,y+.48f+i*Structure.Upstairs*.5f,well.yMax-well.height*.5f*i,.058f,.98f,.058f);
                return EndDistrict("Roof stairs");
            }

            internal Mesh Terrace(Structure b,bool damaged)
            {
                StartDistrict();
                float y=b.Floor+Structure.RoofLevel,x=b.Half.x,z=b.Half.y;
                bool tile=b.Variant==3, brick=b.Variant==4;
                var wall=tile ? Finish.Plaster : brick ? Finish.Brick : Finish.Cargo;
                var cap=tile ? Finish.Clay : brick ? Finish.Crete : Finish.Zinc;
                var floor=tile ? Finish.Brick : brick ? Finish.Crete : Finish.Timber;
                // The soffit meets the existing 5.75 m eaves. Four slabs leave
                // the opening exactly above the two flights, with a coping
                // around the outside and steel rails on three sides of the well.
                void Slab(float left,float right,float front,float back)
                {
                    Box(floor,(left+right)*.5f,y-.15f,(front+back)*.5f,right-left,.3f,back-front);
                }
                var well=RoofOpening;
                Slab(-x-.09f,well.xMin,-z-.09f,z+.09f);
                Slab(well.xMax,x+.09f,-z-.09f,z+.09f);
                Slab(well.xMin,well.xMax,-z-.09f,well.yMin);
                Slab(well.xMin,well.xMax,well.yMax,z+.09f);
                for (int side=-1;side<=1;side+=2)
                {
                    // The authored break in the wall is the front corner on
                    // the model's right. Lose the coping and wall there too.
                    float loss=damaged && side<0 ? 1.34f : 0;
                    Box(wall,loss*.5f,y+.397f,side*(z-.106f),2*x-loss,.794f,.212f);
                    Box(cap,loss*.5f,y+.842f,side*(z-.106f),2*x+.08f-loss,.096f,.296f);
                    Box(wall,side*(x-.106f),y+.397f,loss*.5f,.212f,.794f,2*z-.424f-loss);
                    Box(cap,side*(x-.106f),y+.842f,loss*.5f,.296f,.096f,2*z-.508f-loss);
                    float edge=well.center.x+side*(well.width*.5f+.05f);
                    for (int i=0;i<4;i++)
                        Box(Finish.Steel,edge,y+.46f,well.yMin+.11f+i*(well.height-.073f)/3,.05f,.92f,.05f);
                    Box(Finish.Steel,edge,y+.92f,well.center.y+.073f,.056f,.054f,well.height-.01f);
                    Box(Finish.Steel,edge,y+.47f,well.center.y+.073f,.034f,.034f,well.height-.01f);
                }
                Box(Finish.Steel,well.center.x,y+.92f,well.yMax+.036f,well.width+.1f,.054f,.05f);
                // The rear service corner is clear of all four post approaches.
                if (tile) Stack(-1.83f,y,1.74f,damaged ? .55f : 1.48f);
                else if (brick)
                {
                    const float tank=1.76f;
                    for (int side=-1;side<=1;side+=2)
                        Box(Finish.Log,-1.76f+.42f*side,y+.118f,tank,.16f,.236f,1.47f);
                    Box(Finish.Cargo,-1.76f,y+.86f,tank,1.34f,1.25f,1.32f);
                    for (int i=0;i<3;i++) Box(Finish.Steel,-1.76f,y+.294f+i*.576f,tank,1.41f,.065f,1.39f);
                    Box(Finish.Zinc,-1.76f,y+1.53f,tank,1.43f,.091f,1.42f);
                    Box(Finish.Alloy,-1.48f,y+1.61f,tank-.21f,.46f,.085f,.44f);
                    Box(Finish.Rust,-.97f,y+.34f,tank,.093f,.68f,.106f);
                    Box(Finish.Rust,-1.05f,y+.63f,tank,.25f,.098f,.106f);
                }
                else
                {
                    for (int i=0;i<2;i++)
                    {
                        float cx=-1.34f-i*.86f;
                        Box(Finish.Vent,cx,y+.446f,1.72f,.71f,.892f,.95f);
                        for (int j=0;j<4;j++) Box(Finish.Alloy,cx,y+.32f+j*.155f,1.72f,.778f,.043f,1.02f);
                        Box(Finish.Zinc,cx,y+.918f,1.72f,.816f,.105f,1.08f);
                    }
                }
                return EndDistrict(damaged ? "Damaged terrace" : "Terrace");
            }
        }
    }
}
