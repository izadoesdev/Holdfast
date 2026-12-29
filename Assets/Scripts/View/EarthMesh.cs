using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The patterns of Earthworks.shader. Wood carries the metres along it instead, counted from below nought.
    internal enum Grain { Wood, Cloth, Sheet, Packed, Loose }

    // What a spade throws up, and the wood and iron that hold it back, as one mesh for Earthworks.shader.
    internal sealed class EarthMesh
    {
        // Lumps about 4.5 cm across, strewn at random h metres deep, leave exp(-h/Crumb) of the ground bare.
        const float Crumb=.03f;
        internal static float Bare(float depth) => Mathf.Exp(-Mathf.Max(0,depth)/Crumb);

        internal readonly List<Vector3> Points, Normals;
        internal readonly List<Color32> Colors;
        internal readonly List<Vector2> Grains;
        internal readonly List<int> Triangles;

        internal EarthMesh(int corners)
        {
            Points=new(corners); Normals=new(corners); Colors=new(corners); Grains=new(corners);
            Triangles=new(corners*2);
        }

        internal void Read(Mesh mesh)
        {
            mesh.GetVertices(Points);
            mesh.GetNormals(Normals);
            mesh.GetColors(Colors);
            mesh.GetUVs(0,Grains);
            mesh.GetTriangles(Triangles,0);
        }

        internal void Write(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(Points);
            mesh.SetNormals(Normals);
            mesh.SetColors(Colors);
            mesh.SetUVs(0,Grains);
            mesh.SetTriangles(Triangles,0);
        }

        internal void Keep(int corners,int indices)
        {
            Cut(Points,corners); Cut(Normals,corners); Cut(Colors,corners); Cut(Grains,corners);
            Cut(Triangles,indices);
        }

        internal static void Cut<T>(List<T> list,int count) => list.RemoveRange(count,list.Count-count);

        internal int Add(Vector3 point,Vector3 normal,Color32 color,Vector2 grain)
        {
            Points.Add(point); Normals.Add(normal); Colors.Add(color); Grains.Add(grain);
            return Points.Count-1;
        }

        internal void Triangle(int a,int b,int c)
        {
            Triangles.Add(a); Triangles.Add(b); Triangles.Add(c);
        }

        // Two triangles wound to face `outwards`.
        internal void Quad(int a,int b,int c,int d,Vector3 outwards)
        {
            bool front=Vector3.Dot(Vector3.Cross(Points[b]-Points[a],Points[c]-Points[a]),outwards)>=0;
            Triangle(a,front ? b : c,front ? c : b);
            Triangle(a,front ? c : d,front ? d : c);
        }
    }
}
