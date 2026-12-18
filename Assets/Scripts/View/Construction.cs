using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        readonly ConstructionKit kit=new();
        readonly Dictionary<Faction,Mesh> commandRoofs=new();

        // The imported shell isn't readable in the player. Share one attachment
        // per faction, parented before scaling, team paint and preview tint.
        void CoverCommand(Transform body,Faction faction)
        {
            if (!commandRoofs.TryGetValue(faction,out var roof))
                commandRoofs.Add(faction,roof=kit.CommandRoof(faction));
            var part=new GameObject(roof.name,typeof(MeshFilter),typeof(MeshRenderer));
            part.transform.SetParent(body,false);
            part.GetComponent<MeshFilter>().sharedMesh=roof;
            part.GetComponent<MeshRenderer>().sharedMaterial=kit.Paint;
        }

        // Trenches have their own terrain mesh. Hide failed conversions immediately.
        internal static bool ShowWork(Assignment work,bool revealEnemies=false,int viewer=1) =>
            (work.Side==viewer || revealEnemies) && work.Type!=Works.Trench && work.Building?.Collapsed!=true &&
            (work.Type!=Works.Fortify || work.Building!=null) && (!work.Conversion || work.Building.Stage<3);

        // Complete publishes the path's legs in order before releasing the job.
        // Fill the last gap once, then leave the existing sections under the
        // field root. Partial walls are rebuilt to the cancelled length instead.
        bool KeepLeg(Works type,Vector2 a,Vector2 b,int side)
        {
            foreach (var pair in construction)
            {
                var work=pair.Key;
                var project=pair.Value;
                int i=project.HandedOver;
                if (work.Side!=side || project.Segments==null || work.Type!=type || work.Progress<1 ||
                    i+1>=work.Path.Count || work.Path[i]!=a || work.Path[i+1]!=b) continue;
                if (++project.HandedOver==work.Path.Count-1)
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
                Team=3, Canvas=4, Panel=5, Glass=8, Alloy=13, Steel=14,
                Plank=16, Wood=17, Log=18, Bag=19, Web=20, Rope=21, Crate=22, Cargo=23,
                Lamp=24, Red=25, Hazard=27,
                Concrete=32, Gravel=33, Earth=34, Sod=35, Roof=36, Cream=37,
                Aid=38, Rib=39, Pad=40, Tarp=42
            }

            // One set of scratch buffers for the field, sized for the command
            // site. Each piece has six independent hard-edged quads.
            const int Pieces=240, Vertices=6*4;
            readonly List<Vector3> points=new(Pieces*Vertices), normals=new(Pieces*Vertices);
            readonly List<Vector4> tangents=new(Pieces*Vertices);
            readonly List<Vector2> uv=new(Pieces*Vertices);
            readonly List<(int on,int off)> courses=new(Pieces);
            List<Tile> surveyTiles;
            readonly List<int> indices=new(Pieces*36);
            Material paint;
            internal Material Paint => paint ? paint : (paint=Resources.Load<Material>("Field/Materials/VehicleWorks"));

            internal sealed class Build
            {
                internal readonly Mesh Mesh;
                internal readonly Renderer Panels;
                readonly List<(Renderer part,int on,int off)> original=new(4);
                readonly (int on,int off)[] spans;
                readonly List<int> indices;
                int shown=-1, next;

                internal Build(ConstructionKit kit,Transform body,Renderer[] parts)
                {
                    if (parts!=null)
                        foreach (var part in parts)
                        {
                            if (!part.transform.IsChildOf(body)) continue;
                            var name=part.name;
                            if (name.EndsWith("_Site")) original.Add((part,0,Staked));
                            else if (name.EndsWith("_Frame")) original.Add((part,Frame,Clad));
                            else original.Add((part,name.EndsWith("_Detail") ? 99 : Clad,101));
                        }

                    spans=kit.courses.ToArray();
                    indices=kit.indices;
                    Mesh=kit.Part("Work in place",true);
                    Mesh.RecalculateBounds();
                    var obj=new GameObject(Mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
                    obj.transform.SetParent(body,false);
                    obj.GetComponent<MeshFilter>().sharedMesh=Mesh;
                    var panels=obj.GetComponent<MeshRenderer>();
                    panels.SetShaderUserValue(Scenery);
                    Panels=panels;
                    Panels.sharedMaterial=kit.Paint;
                }

                bool Visible(int on,int off)
                {
                    if (shown>=off) return false;
                    next=Mathf.Min(next,shown<on ? on : off);
                    return shown>=on;
                }

                // Only the index list changes, and only when a piece goes in
                // or comes off the pile. SetTriangles copies the shared scratch
                // list; the vertices, normals, UVs and bounds stay put.
                internal void Show(float progress)
                {
                    int step=Mathf.FloorToInt(100*Mathf.Clamp01(progress));
                    if (step>=shown && step<next) return;
                    shown=step;
                    next=101;
                    foreach (var (part,on,off) in original) Toggle(part,Visible(on,off));
                    indices.Clear();
                    for (int i=0;i<spans.Length;i++)
                    {
                        if (!Visible(spans[i].on,spans[i].off)) continue;
                        Faces(indices,i*Vertices,(i+1)*Vertices);
                    }
                    Mesh.SetTriangles(indices,0,false);
                    Toggle(Panels,indices.Count>0);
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

            Mesh Part(string name,bool changing)
            {
                var mesh=new Mesh { name=name };
                if (changing) mesh.MarkDynamic();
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

            internal Build Assemble(Transform body,Renderer[] parts,Structure repair=null,Faction faction=Faction.Union)
            {
                ResetParts();
                if (repair!=null) Shore(repair);
                else Layout(body.name,faction);
                return new Build(this,body,parts);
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
                var corner=new Vector2((tile%columns+.068f)/columns,1-(tile/columns+.932f)/rows);
                float u=.864f/columns,v=.864f/rows;
                Face(center+z,x,y,forward,right);
                Face(center-z,-x,y,-forward,-right);
                Face(center+x,-z,y,right,-forward);
                Face(center-x,z,y,-right,forward);
                Face(center+y,x,-z,up,right);
                Face(center-y,x,z,-up,right);

                void Face(Vector3 p,Vector3 across,Vector3 rise,Vector3 normal,Vector3 tangent)
                {
                    points.Add(p-across-rise); points.Add(p+across-rise);
                    points.Add(p+across+rise); points.Add(p-across+rise);
                    var t=new Vector4(tangent.x,tangent.y,tangent.z,1);
                    for (int i=0;i<4;i++) { normals.Add(normal); tangents.Add(t); }
                    uv.Add(corner); uv.Add(corner+new Vector2(u,0));
                    uv.Add(corner+new Vector2(u,v)); uv.Add(corner+new Vector2(0,v));
                }
            }
        }
    }
}
