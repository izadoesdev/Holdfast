using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    public sealed partial class FieldView
    {
        readonly ConstructionKit kit=new();
        readonly Dictionary<Faction,Mesh> commandRoofs=new();
        partial void CourseLanded(Assignment work,Vector3 at,bool complete);

        // The muzzle, occupants and shot tests all use the level bed at the
        // centre. Backfill below it instead of lifting or pitching the weapon.
        readonly Dictionary<Blueprint,Mesh> foundations=new();

        float FillDepth(Transform body,Blueprint plan)
        {
            // All vertices of the survey faces under the rotated pad fall inside
            // these bounds. The rear passage has its own cut and steps.
            var center=body.position;
            var right=body.right;
            var span=new Vector2(Mathf.Abs(right.x),Mathf.Abs(right.z));
            var half=(span*plan.Width+new Vector2(span.y,span.x)*plan.Depth)*.5f;
            var lo=Vector2Int.FloorToInt(center.Ground()-half);
            var hi=Vector2Int.CeilToInt(center.Ground()+half);
            float low=center.y;
            for (int z=lo.y;z<=hi.y;z++)
            for (int x=lo.x;x<=hi.x;x++)
                low=Mathf.Min(low,game.Map.Natural(new Vector2(x,z)));
            return center.y-low;
        }

        Renderer Backfill(Transform body,Blueprint plan,bool preview=false)
        {
            float depth=preview ? 1 : FillDepth(body,plan);
            if (depth<=0) return null;
            if (!foundations.TryGetValue(plan,out var mesh))
                foundations.Add(plan,mesh=kit.Foundation(plan));
            var renderer=AttachMesh(body,mesh,preview ? faded : kit.Paint);
            renderer.transform.localScale=new Vector3(1,depth,1);
            renderer.SetShaderUserValue(Scenery);
            if (preview) renderer.shadowCastingMode=ShadowCastingMode.Off;
            return renderer;
        }

        // Keep the surveyed footprint fixed. Only the rendered part changes height.
        readonly List<(Transform body,Vector3 scale,float travel,float age)> seating=new(16);
        void SeatCourse(Transform body,float travel,float dt)
        {
            if (dt<=0) return;
            var scale=body.localScale;
            seating.Add((body,scale,travel,0));
            body.localScale=new Vector3(scale.x,scale.y*(1-travel),scale.z);
        }

        void SettleSites(float dt)
        {
            if (dt<=0) return;
            for (int i=seating.Count-1;i>=0;i--)
            {
                var (body,scale,travel,age)=seating[i];
                if (!body) { seating.RemoveAt(i); continue; }
                age+=dt;
                if (age>=.16f)
                {
                    body.localScale=scale;
                    seating.RemoveAt(i);
                    continue;
                }
                seating[i]=(body,scale,travel,age);
                float left=1-age/.16f;
                scale.y*=1-travel*left*left*(3*left-2);
                body.localScale=scale;
            }
        }

        // Another army may win the same footprint on the final tick. Confirm
        // the actual handoff before reporting a completion or moving a mesh.
        void FinishSite(Assignment work,Project project,float dt)
        {
            Transform body=null;
            if (work.Type==Works.Fortify)
            {
                CourseLanded(work,project.Body.TransformPoint(project.Main.Mesh.bounds.center),true);
                return;
            }
            if (work.Plan.Garrison)
            {
                for (int i=buildings.Count-1;i>=0;i--)
                {
                    var data=buildings[i].Data;
                    if (data.BuiltBy!=work.Side || data.Center!=work.Start || data.Model!=work.Plan.Model || data.Collapsed) continue;
                    body=buildings[i].Body;
                    break;
                }
            }
            else
            {
                var sites=game.Of(work.Side).Sites;
                for (int i=sites.Count-1;i>=0;i--)
                {
                    var site=sites[i];
                    if (site.Type!=work.Type || site.Position!=work.Start || site.Host!=work.Building || site.Lost) continue;
                    body=siteBodies[MatchRules.IndexOf(work.Side)][i];
                    break;
                }
            }
            if (!body) return;
            // Picking and stove mouths use the finished root, even on this first frame.
            for (int i=0;i<body.childCount;i++)
            {
                var part=body.GetChild(i);
                if (part.TryGetComponent<MeshRenderer>(out var mesh) && mesh.enabled)
                    SeatCourse(part,.018f,dt);
            }
            CourseLanded(work,body.position,true);
        }

        // The imported shell isn't readable in the player. Share one attachment
        // per faction, parented before scaling, team paint and preview tint.
        void CoverCommand(Transform body,Faction faction)
        {
            if (!commandRoofs.TryGetValue(faction,out var roof))
                commandRoofs.Add(faction,roof=kit.CommandRoof(faction));
            AttachMesh(body,roof,kit.Paint);
        }

        // Trenches have their own terrain mesh. Conversion crews also repair damaged shells.
        internal static bool ShowWork(Assignment work,bool revealEnemies=false,int viewer=1) =>
            (work.Side==viewer || revealEnemies) && work.Type!=Works.Trench && work.Building?.Collapsed!=true &&
            (work.Type!=Works.Fortify || work.Building!=null);

        // Complete publishes the path's legs in order before releasing the job.
        // Fill the last gap once, then leave the existing sections under the
        // field root. Partial walls are rebuilt to the cancelled length instead.
        bool KeepLeg(Works type,Vector2 a,Vector2 b,int side,List<Transform> pieces)
        {
            foreach (var pair in construction)
            {
                var work=pair.Key;
                var project=pair.Value;
                int i=project.HandedOver;
                if (work.Side!=side || project.Segments==null || work.Type!=type || work.Progress<1 ||
                    i+1>=work.Path.Count || work.Path[i]!=a || work.Path[i+1]!=b) continue;
                if (pieces!=null)
                {
                    float length=(b-a).magnitude;
                    int count=length<.001f ? 0 : Battlefield.SegmentCount(type,length);
                    var segments=project.Segments;
                    if (i==0) LayPath(work,project);
                    if (segments.Count<count) return false;
                    // Consume from the tail in path order, without shifting all later legs each time.
                    if (i==0) segments.Reverse();
                    int first=segments.Count-count;
                    for (int j=segments.Count-1;j>=first;j--) pieces.Add(segments[j]);
                    segments.RemoveRange(first,count);
                    ++project.HandedOver;
                }
                else if (++project.HandedOver==work.Path.Count-1)
                {
                    LayPath(work,project);
                    project.Segments.Clear();
                }
                return true;
            }
            return false;
        }

        // The works FBXs have a staked pad, frame, finished shell and close
        // detail. The shells aren't CPU-readable in the player. Bridge those
        // parts with one local mesh per building, in the same atlas and model
        // space. Never change the root scale chosen by Make (including compounds).
        internal sealed partial class ConstructionKit
        {
            const int Staked=42, Frame=56, Clad=96;
            // Art/machines.py: VehicleWorks, eight swatches across.
            enum Tile
            {
                Team=3, Canvas=4, Panel=5, Flag=7, Glass=8, Alloy=13, Steel=14,
                Plank=16, Wood=17, Log=18, Bag=19, Web=20, Rope=21, Crate=22, Cargo=23,
                Lamp=24, Red=25, Hazard=27,
                Concrete=32, Gravel=33, Earth=34, Sod=35, Roof=36, Cream=37,
                Aid=38, Rib=39, Pad=40, Tarp=42
            }

            // One set of scratch buffers for the field, sized for the command
            // site. Each piece has six quads, a block or three double-sided cloth panels.
            const int Pieces=240, Vertices=6*4, TrianglesPerPiece=Vertices/4*2;
            readonly List<Vector3> points, normals;
            readonly List<Vector4> tangents;
            readonly List<Vector2> uv;
            readonly List<(int on,int off)> courses;
            List<Tile> surveyTiles;
            readonly List<int> indices;
            public ConstructionKit() : this(Pieces) {}
            ConstructionKit(int pieces)
            {
                int count=pieces*Vertices;
                points=new(count); normals=new(count); tangents=new(count); uv=new(count);
                courses=new(pieces);
                indices=new(pieces*TrianglesPerPiece*3);
            }

            Vector3[] moving;
            Material paint;
            internal Material Paint => paint ? paint : (paint=Resources.Load<Material>("Field/Materials/VehicleWorks"));

            internal sealed class Build
            {
                internal readonly Mesh Mesh;
                internal readonly Renderer Panels;
                readonly List<(Renderer part,int on,int off)> original;
                readonly (int on,int off)[] spans;
                readonly List<int> indices;
                readonly Vector3[] rest, scratch;
                readonly List<(int piece,float age,float bottom,float travel)> rising;
                int shown=-1, next;

                internal Build(ConstructionKit kit,Transform body,Renderer[] parts,bool animate=false)
                {
                    if (parts!=null)
                    {
                        original=new(parts.Length);
                        foreach (var part in parts)
                        {
                            if (!part.transform.IsChildOf(body)) continue;
                            var name=part.name;
                            if (name.EndsWith("_Site")) original.Add((part,0,Staked));
                            else if (name.EndsWith("_Frame")) original.Add((part,Frame,Clad));
                            else original.Add((part,name.EndsWith("_Detail") ? 99 : Clad,101));
                        }
                    }

                    spans=kit.courses.ToArray();
                    indices=kit.indices;
                    if (animate)
                    {
                        rest=kit.points.ToArray();
                        rising=new(spans.Length);
                        if (kit.moving==null || kit.moving.Length<rest.Length)
                            kit.moving=new Vector3[Mathf.Max(Pieces*Vertices,rest.Length)];
                        scratch=kit.moving;
                    }
                    Mesh=kit.Part("Work in place",true,animate);
                    Mesh.RecalculateBounds();
                    var panels=AttachMesh(body,Mesh,kit.Paint);
                    panels.SetShaderUserValue(Scenery);
                    Panels=panels;
                }

                bool Visible(int on,int off)
                {
                    if (shown>=off) return false;
                    next=Mathf.Min(next,shown<on ? on : off);
                    return shown>=on;
                }

                // A preview, supply change or first sight of an existing site
                // shows the current state immediately, without replaying work.
                internal void Show(float progress) => Show(progress,-1);

                internal Vector3? Show(float progress,float dt,FieldView view=null)
                {
                    int step=Mathf.FloorToInt(100*Mathf.Clamp01(progress));
                    if (step>=shown && step<next) return Settle(dt);
                    int previous=shown;
                    if (rising==null || step<previous) dt=-1;
                    shown=step;
                    next=101;
                    if (original!=null)
                        foreach (var (part,on,off) in original)
                        {
                            bool active=Visible(on,off);
                            Toggle(part,active);
                            if (active && dt>0 && on>previous && (previous>=0 || progress==0))
                                view?.SeatCourse(part.transform,on==0 ? .24f : .027f,dt);
                        }
                    indices.Clear();
                    for (int i=0;i<spans.Length;i++)
                    {
                        if (!Visible(spans[i].on,spans[i].off)) continue;
                        if (dt>0 && previous>=0 && spans[i].on>previous) Raise(i);
                        Faces(indices,i*Vertices,(i+1)*Vertices);
                    }
                    Mesh.SetTriangles(indices,0,false);
                    Toggle(Panels,indices.Count>0);
                    return Settle(dt);
                }

                void Raise(int piece)
                {
                    int start=piece*Vertices;
                    float bottom=rest[start].y,top=bottom;
                    for (int j=start+1;j<start+8;j++)
                    {
                        bottom=Mathf.Min(bottom,rest[j].y);
                        top=Mathf.Max(top,rest[j].y);
                    }
                    rising.Add((piece,0,bottom,Mathf.Min(.74f,.38f/Mathf.Max(.01f,top-bottom))));
                }

                // Only moving pieces touch the position stream. Restoring the
                // authored coordinates at landing also makes a reverse seek exact.
                Vector3? Settle(float dt)
                {
                    if (dt==0 || rising==null || rising.Count==0) return null;
                    const float duration=.16f;
                    Vector3? landed=null;
                    int first=rest.Length,end=0;
                    foreach (var (piece,_,_,_) in rising)
                    {
                        first=Mathf.Min(first,piece*Vertices);
                        end=Mathf.Max(end,(piece+1)*Vertices);
                    }
                    System.Array.Copy(rest,first,scratch,first,end-first);
                    for (int i=rising.Count-1;i>=0;i--)
                    {
                        var (piece,age,bottom,travel)=rising[i];
                        int start=piece*Vertices;
                        bool visible=spans[piece].on<=shown && shown<spans[piece].off;
                        age+=dt;
                        if (!visible || dt<0 || age>=duration)
                        {
                            if (visible && dt>=0) landed=(rest[start]+rest[start+7])*.5f;
                            rising.RemoveAt(i);
                            continue;
                        }
                        rising[i]=(piece,age,bottom,travel);
                        float left=1-age/duration;
                        float tuck=travel*left*left*left;
                        for (int j=start;j<start+Vertices;j++)
                            scratch[j].y-=(rest[j].y-bottom)*tuck;
                    }
                    Mesh.SetVertexBufferData(scratch,first,first,end-first,0,MeshUpdateFlags.DontRecalculateBounds);
                    return landed;
                }
            }

            static void Faces(List<int> indices,int start,int end)
            {
                for (int j=start;j<end;j+=4)
                {
                    indices.Add(j); indices.Add(j+1); indices.Add(j+2);
                    indices.Add(j); indices.Add(j+2); indices.Add(j+3);
                }
            }

            static readonly VertexAttributeDescriptor[] streams={
                new(VertexAttribute.Position),new(VertexAttribute.Normal,stream:1),
                new(VertexAttribute.Tangent,dimension:4,stream:2),new(VertexAttribute.TexCoord0,dimension:2,stream:3)
            };

            Mesh Part(string name,bool changing,bool animate=false)
            {
                var mesh=new Mesh { name=name };
                if (changing) mesh.MarkDynamic();
                if (animate)
                {
                    mesh.SetVertexBufferParams(points.Count,streams);
                    mesh.SetVertexBufferData(points,0,0,points.Count,0);
                    mesh.SetVertexBufferData(normals,0,0,normals.Count,1);
                    mesh.SetVertexBufferData(tangents,0,0,tangents.Count,2);
                    mesh.SetVertexBufferData(uv,0,0,uv.Count,3);
                    return mesh;
                }
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetTangents(tangents);
                mesh.SetUVs(0,uv);
                return mesh;
            }

            void ResetParts()
            {
                points.Clear(); normals.Clear(); tangents.Clear(); uv.Clear(); courses.Clear();
            }

            // Unit depth, in the same unscaled model space as the staked pad.
            // Leave the rear steps open up to the indoor route at the doorway.
            internal Mesh Foundation(Blueprint plan)
            {
                ResetParts();
                float x=plan.Width*.5f/plan.Scale, z=plan.Depth*.5f/plan.Scale;
                float door=Trenchworks.LandingHalfWidth/plan.Scale, inset=.45f/plan.Scale;
                float bevel=plan.Type==Works.MGNest ? .88f : .3f;
                Block(0,Tile.Earth,0,-.5f,inset*.5f,door*2,1,2*z-inset);
                int first=points.Count;
                for (int side=-1;side<=1;side+=2)
                    Block(0,Tile.Earth,side*(x+door)*.5f,-.5f,0,x-door,1,2*z);
                for (int i=first;i<points.Count;i++)
                {
                    var p=points[i];
                    if (Mathf.Abs(p.x)>door+.01f) p.z-=Mathf.Sign(p.z)*bevel;
                    points[i]=p;
                }
                return EndDistrict("Packed earth");
            }

            internal Build Assemble(Transform body,Renderer[] parts,Structure repair=null,Faction faction=Faction.Union,bool upgrade=false)
            {
                ResetParts();
                if (upgrade) EncloseGun();
                else if (repair!=null) Shore(repair);
                else Layout(body.name,faction);
                return new Build(this,body,parts,true);
            }

            void Block(int on,Tile tile,float x,float y,float z,float w,float h,float d,int off=Clad) =>
                Block(on,tile,new Vector3(x,y,z),new Vector3(w,h,d),Quaternion.identity,off);

            void Beam(int on,Tile tile,Vector3 a,Vector3 b,float h,float d,int off=Clad)
            {
                var run=b-a;
                Block(on,tile,(a+b)*.5f,new Vector3(run.magnitude,h,d),Quaternion.FromToRotation(Vector3.right,run),off);
            }

            void Block(int on,Tile tile,Vector3 center,Vector3 size,Quaternion turn,int off)
            {
                courses.Add((on,off));
                surveyTiles?.Add(tile);
                Solid((int)tile,8,8,center,size,turn);
            }

            void Solid(int tile,int columns,int rows,Vector3 center,Vector3 size,Quaternion turn)
            {
                var right=turn*Vector3.right;
                var up=turn*Vector3.up;
                var forward=turn*Vector3.forward;
                var x=right*(size.x*.5f);
                var y=up*(size.y*.5f);
                var z=forward*(size.z*.5f);
                var cell=Swatch(tile,columns,rows);
                Face(center+z,x,y,forward,right,cell);
                Face(center-z,-x,y,-forward,-right,cell);
                Face(center+x,-z,y,right,-forward,cell);
                Face(center-x,z,y,-right,forward,cell);
                Face(center+y,x,-z,up,right,cell);
                Face(center-y,x,z,-up,right,cell);
            }

            static Rect Swatch(int tile,int columns,int rows) =>
                new((tile%columns+.068f)/columns,1-(tile/columns+.932f)/rows,.864f/columns,.864f/rows);

            void Face(Vector3 p,Vector3 across,Vector3 rise,Vector3 normal,Vector3 tangent,Rect cell)
            {
                points.Add(p-across-rise); points.Add(p+across-rise);
                points.Add(p+across+rise); points.Add(p-across+rise);
                var t=new Vector4(tangent.x,tangent.y,tangent.z,Mathf.Sign(cell.width));
                for (int i=0;i<4;i++) { normals.Add(normal); tangents.Add(t); }
                uv.Add(cell.min); uv.Add(new(cell.xMax,cell.y));
                uv.Add(cell.max); uv.Add(new(cell.x,cell.yMax));
            }
        }
    }
}
