using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    public sealed partial class FieldView
    {
        internal sealed partial class Building
        {
            internal TownShadows.Shape Shade;
            internal bool Boxed, WaitingShade;

            // As it was built, with nothing of it lifted off.
            internal bool Untouched => Whole && Roof && Data.Stage==0 && !Data.Collapsed && !Data.Cleared && Broken.Count==0 &&
                Open==0 && Cut==0 && !Inspecting;

            // Its own walls, roof and panes cast no shadow while the boxes do.
            internal void Box(bool on)
            {
                Boxed=on;
                var mode=on ? ShadowCastingMode.Off : ShadowCastingMode.On;
                foreach (var part in Shells) part.shadowCastingMode=mode;
                Roof.shadowCastingMode=mode;
                Distant?.Cast(mode);
                if (Glass) Glass.shadowCastingMode=mode;
                if (UpperGlass) UpperGlass.shadowCastingMode=mode;
            }
        }

        // Over a whole town the shadow map cannot show a window frame. From that height every untouched house casts the shadow
        // of a stack of boxes as high as its roof, and all houses of one shape are drawn at once.
        internal sealed class TownShadows
        {
            // The side of a cell and a step in height in metres, and how far that moves the edge of a shadow on average
            // (docs/FORMULAS.md, Shadows of a town). The boxes stand in once a texel of the shadow map is as wide.
            internal const float Cell=.25f, Shift=.2f;

            internal sealed class Shape
            {
                internal Relief Relief;
                internal Mesh Mesh;
                readonly Dictionary<Building,Matrix4x4> houses=new();
                Matrix4x4[] poses=new Matrix4x4[8];
                Vector3 last;
                bool changed;

                internal void Set(Building b,bool boxed)
                {
                    b.Box(boxed);
                    if (boxed) houses.Add(b,b.Body.localToWorldMatrix);
                    else houses.Remove(b);
                    changed=true;
                }

                internal void Draw(FieldView view,Camera camera,Vector3 push)
                {
                    if (houses.Count==0) return;
                    if (changed || !last.Equals(push))
                    {
                        if (poses.Length<houses.Count) System.Array.Resize(ref poses,2*houses.Count);
                        int i=0;
                        foreach (var house in houses.Values)
                        {
                            var m=house;
                            m.m03+=push.x;
                            m.m13+=push.y;
                            m.m23+=push.z;
                            poses[i++]=m;
                        }
                        last=push;
                        changed=false;
                    }
                    view.land.Shade(camera,Mesh,poses,houses.Count);
                }
            }

            // Seen from above, a house is as high in each cell as the highest thing over its middle.
            internal sealed class Relief
            {
                internal readonly int Wide,Deep;
                internal readonly Vector3 Low;
                internal readonly float[] Top;

                internal Relief(List<Vector3> points,List<int> corners)
                {
                    Low=Vector3.positiveInfinity;
                    var high=Vector3.negativeInfinity;
                    foreach (var p in points) (Low,high)=(Vector3.Min(Low,p),Vector3.Max(high,p));
                    Wide=Mathf.CeilToInt((high.x-Low.x)/Cell);
                    Deep=Mathf.CeilToInt((high.z-Low.z)/Cell);
                    Top=new float[Wide*Deep];
                    for (int i=0;i<corners.Count;i+=3) Cover(points[corners[i]],points[corners[i+1]],points[corners[i+2]]);
                }

                internal float At(float x,float z) =>
                    Top[Mathf.Clamp((int)((x-Low.x)/Cell),0,Wide-1)*Deep+Mathf.Clamp((int)((z-Low.z)/Cell),0,Deep-1)];

                void Cover(Vector3 a,Vector3 b,Vector3 c)
                {
                    float area=(b.x-a.x)*(c.z-a.z)-(b.z-a.z)*(c.x-a.x);
                    if (Mathf.Abs(area)<1e-6f) return; // Upright.
                    var from=Vector3.Min(a,Vector3.Min(b,c))-Low;
                    var to=Vector3.Max(a,Vector3.Max(b,c))-Low;
                    int right=Mathf.Min(Wide-1,Mathf.FloorToInt(to.x/Cell-.5f)), back=Mathf.Min(Deep-1,Mathf.FloorToInt(to.z/Cell-.5f));
                    for (int x=Mathf.Max(0,Mathf.CeilToInt(from.x/Cell-.5f));x<=right;x++)
                    for (int z=Mathf.Max(0,Mathf.CeilToInt(from.z/Cell-.5f));z<=back;z++)
                    {
                        float px=Low.x+(x+.5f)*Cell-a.x, pz=Low.z+(z+.5f)*Cell-a.z;
                        float u=(px*(c.z-a.z)-pz*(c.x-a.x))/area, v=((b.x-a.x)*pz-(b.z-a.z)*px)/area;
                        if (u<0 || v<0 || u+v>1) continue;
                        ref float held=ref Top[x*Deep+z];
                        held=Mathf.Max(held,a.y+u*(b.y-a.y)+v*(c.y-a.y));
                    }
                }
            }

            readonly Dictionary<(Mesh walls,Mesh roof,int style),Shape> shapes=new();
            readonly List<Vector3> points=new();
            readonly List<int> corners=new();

            readonly Queue<Building> waiting=new();
            bool boxed;

            internal void Draw(FieldView view,Camera camera)
            {
                bool next=FieldCamera.Above(camera) && Texel(camera)>=Shift;
                if (!next && !boxed) return;
                var houses=view.buildings;
                bool crossing=next!=boxed;
                if (crossing)
                {
                    boxed=next;
                    // Every standing shell changes shadow mode together at this boundary.
                    houses.Updated.Clear();
                    houses.Updated.AddRange(houses.Live);
                }
                foreach (var b in houses.Updated)
                {
                    if (b.Data.City!=null) continue;
                    bool stands=boxed && b.Untouched;
                    if (stands && b.Shade==null && !b.WaitingShade)
                    {
                        waiting.Enqueue(b);
                        b.WaitingShade=true;
                    }
                    stands=stands && b.Shade?.Mesh;
                    if (stands!=b.Boxed) b.Shade.Set(b,stands);
                }
                // A new shape still costs one turn. Until then the shell casts its own shadow.
                bool made=false;
                while (!made && waiting.Count>0)
                {
                    var b=waiting.Dequeue();
                    b.WaitingShade=false;
                    if (!boxed || !b.Untouched || b.Boxed) continue;
                    if (b.Shade==null) (b.Shade,made)=Of(b);
                    if (!b.Shade.Mesh) continue;
                    b.Shade.Set(b,true);
                    if (!crossing && !houses.Updated.Contains(b)) houses.Updated.Add(b);
                }
                if (!boxed) return;
                var push=Landscape.LightRay*Clearance(camera);
                foreach (var shape in shapes.Values) shape.Draw(view,camera,push);
            }

            // The map covers the ball round what the lens sees as far as shadows reach.
            internal static float Texel(Camera lens)
            {
                var pipeline=UniversalRenderPipeline.asset;
                float near=lens.nearClipPlane,far=Mathf.Min(pipeline.shadowDistance,lens.farClipPlane);
                float diagonal=Mathf.Sqrt(1+lens.aspect*lens.aspect);
                if (lens.orthographic)
                    return new Vector2(2*lens.orthographicSize*diagonal,far-near).magnitude/pipeline.mainLightShadowmapResolution;
                // Enclose both corner rings about the optical axis.
                float slope=diagonal*Mathf.Tan(.5f*lens.fieldOfView*Mathf.Deg2Rad);
                float center=Mathf.Min(far,(near+far)*(1+slope*slope)*.5f);
                return 2*new Vector2(far*slope,far-center).magnitude/pipeline.mainLightShadowmapResolution;
            }

            // A level roof must not shade itself. For that the pipeline sinks what casts a shadow into itself by half a texel for each
            // of the 2.5 its soft edge spreads. Sinking would part the boxes, so they move as far along the light, which leaves
            // their shadow on the ground where it was.
            static float Clearance(Camera lens)
            {
                float rise=Mathf.Max(.1f,-Landscape.LightRay.y);
                return UniversalRenderPipeline.asset.shadowNormalBias*2.5f*Texel(lens)*(1-rise)/rise;
            }

            // How high it stood over each spot, before anything hit it. One new shape a frame, and none until then.
            internal Relief Heights(Building b)
            {
                if (b.Shade==null && b.Untouched && measured!=Time.frameCount)
                {
                    bool made;
                    (b.Shade,made)=Of(b);
                    if (made) measured=Time.frameCount;
                }
                return b.Shade?.Relief;
            }
            int measured=-1;

            (Shape,bool) Of(Building b)
            {
                var walls=b.Whole.GetComponent<MeshFilter>().sharedMesh;
                var roof=b.Roof.GetComponent<MeshFilter>().sharedMesh;
                if (shapes.TryGetValue((walls,roof,b.RoofStyle),out var shape)) return (shape,false);
                shapes.Add((walls,roof,b.RoofStyle),shape=new Shape());
                points.Clear();
                corners.Clear();
                foreach (var part in b.Shells) if (!Read(part)) return (shape,true);
                if (!Read(b.Roof)) return (shape,true);
                shape.Relief=new Relief(points,corners);
                shape.Mesh=Boxes(shape.Relief);
                return (shape,true);

                bool Read(Renderer part)
                {
                    if (!part.enabled || !part.gameObject.activeInHierarchy) return true;
                    var mesh=part.GetComponent<MeshFilter>().sharedMesh;
                    if (!mesh.isReadable) return false;
                    int first=points.Count;
                    var place=b.Body.worldToLocalMatrix*part.transform.localToWorldMatrix;
                    foreach (var p in mesh.vertices) points.Add(place.MultiplyPoint3x4(p));
                    foreach (int i in mesh.triangles) corners.Add(first+i);
                    return true;
                }
            }

            // Cells of one height make one box.
            static Mesh Boxes(Relief relief)
            {
                var (low,wide,deep)=(relief.Low,relief.Wide,relief.Deep);
                var top=(float[])relief.Top.Clone();
                var vertices=new List<Vector3>();
                var faces=new List<int>();
                for (int x=0;x<wide;x++)
                for (int z=0;z<deep;z++)
                {
                    int steps=Steps(x,z);
                    // A doorstep or a plinth.
                    if (steps<2) continue;
                    int right=x+1, back=z+1;
                    while (back<deep && Steps(x,back)==steps) back++;
                    while (right<wide && Even(right)) right++;
                    for (int i=x;i<right;i++) System.Array.Clear(top,i*deep+z,back-z);
                    Box(new Vector3(low.x+x*Cell,low.y,low.z+z*Cell),new Vector3(low.x+right*Cell,steps*Cell,low.z+back*Cell));

                    bool Even(int at)
                    {
                        for (int i=z;i<back;i++) if (Steps(at,i)!=steps) return false;
                        return true;
                    }
                }
                var mesh=new Mesh { name="Town shadow",indexFormat=IndexFormat.UInt32 };
                mesh.SetVertices(vertices);
                // Without a direction nothing sinks into itself.
                mesh.SetNormals(new Vector3[vertices.Count]);
                mesh.SetTriangles(faces,0);
                mesh.UploadMeshData(true);
                return mesh;

                int Steps(int x,int z) => Mathf.FloorToInt(top[x*deep+z]/Cell+.001f);

                // Nobody sees the floor.
                void Box(Vector3 near,Vector3 far)
                {
                    var size=far-near;
                    Face(new(near.x,far.y,near.z),Vector3.forward*size.z,Vector3.right*size.x);
                    Face(near,Vector3.up*size.y,Vector3.right*size.x);
                    Face(new(far.x,near.y,far.z),Vector3.up*size.y,Vector3.left*size.x);
                    Face(new(near.x,near.y,far.z),Vector3.up*size.y,Vector3.back*size.z);
                    Face(new(far.x,near.y,near.z),Vector3.up*size.y,Vector3.forward*size.z);
                }

                // Clockwise as seen from outside.
                void Face(Vector3 at,Vector3 up,Vector3 across)
                {
                    int first=vertices.Count;
                    vertices.Add(at);
                    vertices.Add(at+up);
                    vertices.Add(at+up+across);
                    vertices.Add(at+across);
                    foreach (int i in quad) faces.Add(first+i);
                }
            }
            static readonly int[] quad={0,1,2,0,2,3};

            internal void Dispose()
            {
                foreach (var shape in shapes.Values) if (shape.Mesh) Object.Destroy(shape.Mesh);
            }
        }
    }
}
