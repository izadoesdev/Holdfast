using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // Dust impressions are a bounded ring of decals. No per-footstep scene objects.
    public sealed class FieldEffects
    {
        const int Count = 2400;
        readonly Battlefield map;
        readonly Vector3[] imprints = new Vector3[Count*4];
        readonly Mesh tracks, clouds;
        readonly Material dust, smoke;
        readonly List<Vector3> vents = new List<Vector3>();
        readonly List<Vector3> vertices = new List<Vector3>(512);
        readonly List<Vector2> tex = new List<Vector2>(512);
        readonly List<Color> shades = new List<Color>(512);
        readonly List<int> faces = new List<int>(768);
        int cursor;
        bool dirty;
        float last;

        public FieldEffects(Battlefield map,Transform parent)
        {
            this.map = map;
            dust = new Material(Resources.Load<Shader>("Field/Orders"));
            smoke = new Material(Resources.Load<Shader>("Field/Weather"));
            smoke.mainTexture = Resources.Load<Texture2D>("Field/Vapour");
            tracks = Layer("Tracks",parent,dust);
            clouds = Layer("Chimneys",parent,smoke);
            tracks.vertices = imprints;
            var triangles = new int[Count*6];
            var colors = new Color32[Count*4];
            for (int i=0; i<Count; ++i)
            {
                int a=i*4, t=i*6;
                triangles[t]=a; triangles[t+1]=a+1; triangles[t+2]=a+2;
                triangles[t+3]=a; triangles[t+4]=a+2; triangles[t+5]=a+3;
                for (int j=0;j<4;j++) colors[a+j] = new Color32(24,21,19,(byte)(j<2 ? 76 : 47));
            }
            tracks.triangles=triangles;
            tracks.colors32=colors;
            tracks.bounds = new Bounds(new Vector3(160,0,128),new Vector3(335,45,270));
            var home = map.Layout.home;
            vents.Add(home.World(map.Natural(home)) + Quaternion.Euler(0,-17,0)*new Vector3(2.48f,5.24f,2.83f));
            foreach (var prop in map.Layout.props)
            {
                if (prop.model=="Ruin") vents.Add(prop.Point.World(map.Natural(prop.Point)+.24f));
                if (prop.model=="Farm" || prop.model=="Mill")
                    vents.Add(prop.Point.World(map.Natural(prop.Point))+Quaternion.Euler(0,prop.yaw,0)*new Vector3(-1.84f,5.72f,1));
            }
        }

        static Mesh Layer(string name,Transform parent,Material mat)
        {
            var o = new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            o.transform.SetParent(parent,false);
            var mesh = new Mesh {name=name};
            mesh.MarkDynamic();
            o.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = o.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return mesh;
        }

        public void Print(Vector2 point,Quaternion direction,bool truck)
        {
            if (map.Sheltered(point)) return;
            var side = (direction*Vector3.right).Ground();
            var along = (direction*Vector3.back).Ground()*(truck ? .361f : .149f);
            float size = truck ? .225f : .079f;
            for (int i=0; i<(truck ? 2 : 1); ++i)
            {
                var p = point+side*(truck ? (i*2-1)*1.176f : cursor%2==0 ? .112f : -.112f);
                float y = map.Elevation(p)+.044f;
                var n = cursor*4;
                imprints[n]=(p+along+side*size).World(y);
                imprints[n+1]=(p+along-side*size).World(y);
                imprints[n+2]=(p-along-side*size).World(y);
                imprints[n+3]=(p-along+side*size).World(y);
                cursor=(cursor+1)%Count;
            }
            dirty=true;
        }

        public void Render(Camera camera,float time)
        {
            if (dirty && time-last > .081f)
            {
                tracks.SetVertices(imprints,0,imprints.Length,MeshUpdateFlags.DontRecalculateBounds);
                last=time;
                dirty=false;
            }
            vertices.Clear(); tex.Clear(); shades.Clear(); faces.Clear();
            var right = camera.transform.right;
            var up = camera.transform.up;
            int index=0;
            foreach (var origin in vents)
            {
                ++index;
                var v = camera.WorldToViewportPoint(origin);
                if (v.x < -.49f || v.x > 1.4f || v.y < -.63f || v.y > 1.1f) continue;
                bool chimney = origin.y > 3.1f;
                for (int i=0; i<12; ++i)
                {
                    float t=Mathf.Repeat(time*.144f+i/12f+index*.3f,1);
                    float spin=i*2.17f+time*.182f;
                    var point=origin+new Vector3(t*t*9,t*6+Mathf.Sin(t*5)*.467f,t*1.75f);
                    float size = (.23f + t*2.65f)*(chimney ? 1 : 1.72f);
                    var u=(right*Mathf.Cos(spin)+up*Mathf.Sin(spin))*size;
                    var w=(up*Mathf.Cos(spin)-right*Mathf.Sin(spin))*size;
                    var color=chimney ? new Color(.681f,.688f,.679f,.213f) : new Color(.105f,.091f,.076f,.42f);
                    color.a *= (1-t)*Mathf.Clamp01(t*18);
                    int k=vertices.Count;
                    vertices.Add(point-u-w); vertices.Add(point-u+w);
                    vertices.Add(point+u+w); vertices.Add(point+u-w);
                    tex.Add(Vector2.zero); tex.Add(Vector2.up); tex.Add(Vector2.one); tex.Add(Vector2.right);
                    for(int j=0;j<4;j++) shades.Add(color);
                    faces.Add(k); faces.Add(k+1); faces.Add(k+2); faces.Add(k); faces.Add(k+2); faces.Add(k+3);
                }
            }
            clouds.Clear();
            clouds.SetVertices(vertices);
            clouds.SetColors(shades);
            clouds.SetUVs(0,tex);
            clouds.SetTriangles(faces,0);
        }

        public void Dispose()
        {
            Object.Destroy(tracks); Object.Destroy(clouds);
            Object.Destroy(dust); Object.Destroy(smoke);
        }
    }
}
