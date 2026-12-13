using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Siltline
{
    // Terrain vertices and vegetation are rebuilt only for patches touched by a new cut.
    public sealed class Landscape
    {
        // The afternoon sun and sky light for the whole field.
        public static void Daylight(Light sun)
        {
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(46, 116, 0);
            sun.useColorTemperature = false;
            sun.color = new Color(1,.956f,.891f);
            sun.intensity = 2.34f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .93f;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.672f,.754f,.864f);
            RenderSettings.ambientEquatorColor = new Color(.531f,.585f,.657f);
            RenderSettings.ambientGroundColor = new Color(.486f,.465f,.412f);
            RenderSettings.reflectionIntensity = .21f;
        }

        // Background and haze colour. FieldCamera sets the haze distances for each zoom.
        public static void Sky(Camera lens)
        {
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(.228f,.268f,.291f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = lens.backgroundColor;
            RenderSettings.fogMode = FogMode.Linear;
        }

        const int Size = 32;
        const int Edges = Size * 2;
        readonly Battlefield field;
        readonly Transform parent;
        readonly Material turf, paint;
        readonly Dictionary<Vector2Int, Mesh> tiles = new Dictionary<Vector2Int, Mesh>();
        readonly HashSet<Vector2Int> dirty = new HashSet<Vector2Int>();
        readonly Dictionary<Vector2Int, List<Batch>> plants = new Dictionary<Vector2Int, List<Batch>>();
        readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>();
        readonly Plane[] planes = new Plane[6];
        readonly Grid natural = new Grid(Size);
        readonly Grid disturbed = new Grid(Edges);
        readonly Trenchworks trenches;
        readonly Mesh cables;
        readonly Material cablePaint;
        readonly Material water;
        readonly Mesh channel;
        int renderedCuts;
        int plantMask=-1;
        readonly System.Predicate<Matrix4x4> onCut;

        sealed class Batch
        {
            public Kind Kind;
            public Bounds Bounds;
            public readonly List<Matrix4x4> Poses = new List<Matrix4x4>();
            public bool InFrame;
        }

        // Every visible patch of one plant or prop goes out in a single
        // instanced draw per frame, instead of one draw per patch.
        sealed class Kind
        {
            public Mesh Mesh, Far;
            public Material Material;
            public bool Grass, Tree, Brush;
            public Matrix4x4[] Visible;
            public int Count;
            public Bounds Bounds;
        }

        // The source heightfield is one metre per sample. Only excavated
        // patches need half-metre vertices. Both meshes meet at the same rim.
        sealed class Grid
        {
            public readonly int Edges;
            public readonly Vector3[] Vertices;
            public readonly Color32[] Colors;
            public readonly int[] Triangles;

            public Grid(int edges)
            {
                Edges=edges;
                int side=edges+1;
                Vertices=new Vector3[side*side];
                Colors=new Color32[side*side];
                Triangles=new int[edges*edges*6];
                for (int z=0,t=0;z<edges;z++)
                for (int x=0;x<edges;x++)
                {
                    int i=x+z*side;
                    Triangles[t++]=i;
                    Triangles[t++]=i+side;
                    Triangles[t++]=i+1;
                    Triangles[t++]=i+1;
                    Triangles[t++]=i+side;
                    Triangles[t++]=i+side+1;
                }
            }
        }

        public Landscape(Battlefield map, Transform root, Material company)
        {
            field = map;
            onCut=m => field.CutWeight(new Vector2(m.m03,m.m23))>0;
            parent = root;
            paint = company;
            turf = new Material(Resources.Load<Material>("Field/Meadow"));
            water = new Material(Resources.Load<Shader>("Field/Current"));
            water.mainTexture=turf.GetTexture("_Grit");
            channel=RiverMesh();
            MeshObject(channel,water,"Alder River",root).GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
            trenches = new Trenchworks(map,root);

            for (int z = -4; z < 12; ++z)
            for (int x = -3; x < 13; ++x)
            {
                var key = new Vector2Int(x,z);
                var mesh = new Mesh { name = $"Land {x}/{z}" };
                tiles.Add(key, mesh);
                Fill(key, mesh, true);
                var tile = MeshObject(mesh, turf, $"Land {x}/{z}", parent);
                tile.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            var line = new List<Vector3>();
            Vector3 previous = Vector3.zero;
            foreach (var p in field.Layout.props)
            {
                // Enterable buildings are separate objects so roofs can fade.
                if (!Battlefield.Inside(p.Point) || Structure.Enterable(p.model)) continue;
                if (!kinds.TryGetValue(p.model, out var kind))
                {
                    var shape = Shape(p.model);
                    kind = new Kind
                    {
                        Mesh = shape.sharedMesh, Far = Shape(p.model,"_LOD1")?.sharedMesh,
                        Material = shape.GetComponent<MeshRenderer>().sharedMaterial,
                        Grass = p.model == "Tuft", Brush = p.model == "Brush",
                        Tree = p.model.StartsWith("Fir") || p.model.StartsWith("Aspen")
                    };
                    kinds.Add(p.model, kind);
                }
                Vector2Int key = Chunk(p.Point);
                if (!plants.TryGetValue(key, out var batches))
                    plants.Add(key, batches = new List<Batch>());
                Batch batch = null;
                foreach (var group in batches)
                    if (group.Kind == kind) { batch = group; break; }
                if (batch == null)
                {
                    batch = new Batch
                    {
                        Kind = kind,
                        Bounds = new Bounds(new Vector3((key.x+.5f)*Size, 8, (key.y+.5f)*Size), new Vector3(Size+24, 32, Size+19))
                    };
                    batches.Add(batch);
                }
                if (kind.Grass && field.CutWeight(p.Point) > 0) continue;
                Vector3 at = p.Point.World(field.Natural(p.Point));
                Quaternion rotation = Quaternion.Euler(0,p.yaw,0);
                batch.Poses.Add(Matrix4x4.TRS(at,rotation,Vector3.one*p.size));
                ++kind.Count;
                if (p.model != "Utility") continue;
                Vector3 anchor = at+Vector3.up*7.33f;
                if (previous != Vector3.zero)
                {
                    for (int side=-1; side<=1; side+=2)
                    for (int j=0; j<8; ++j)
                    for (int end=0; end<2; ++end)
                    {
                        float t = (j+end)*.125f;
                        line.Add(Vector3.Lerp(previous,anchor,t) + rotation*Vector3.right*side - Vector3.up*(3.38f*t*(1-t)));
                    }
                }
                previous = anchor;
            }
            cables = new Mesh {name = "Overhead wire"};
            cables.SetVertices(line);
            var ids = new int[line.Count];
            var wire = new Color32[line.Count];
            for (int i=0; i<ids.Length; i++) { ids[i]=i; wire[i]=new Color32(21,22,21,165); }
            cables.colors32 = wire;
            cables.SetIndices(ids,MeshTopology.Lines,0);
            cablePaint = new Material(Resources.Load<Shader>("Field/Orders"));
            MeshObject(cables,cablePaint,"Service lines",parent).GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
            foreach (var kind in kinds.Values)
            {
                kind.Visible=new Matrix4x4[kind.Count];
                kind.Count=0;
            }
            while (renderedCuts < field.Cuts.Count) FitCut(renderedCuts++);
            trenches.Update();
        }

        static Vector2Int Chunk(Vector2 p) => Vector2Int.FloorToInt(p/Size);

        Mesh RiverMesh()
        {
            const int rows=Battlefield.Height+129, columns=25;
            var positions=new Vector3[rows*columns];
            var flow=new Vector2[rows*columns];
            var indices=new int[(rows-1)*(columns-1)*6];
            int j=0;
            for (int i=0;i<rows;++i)
            {
                int z=i-64;
                int row=Mathf.Clamp(z,0,Battlefield.Height);
                float x=field.Layout.middle[row], width=field.Layout.halfWidth[row];
                for(int c=0;c<columns;c++)
                {
                    int k=i*columns+c;
                    float across=(2f*c/(columns-1)-1)*(width+1.28f);
                    positions[k]=new Vector3(x+across,0,z);
                    // Current uses the gap between |U| and V for its shallows.
                    // Sample the bed once so wet edges follow the actual mesh.
                    float depth=Mathf.Max(0,-field.Bed(new Vector2(x+across,row)));
                    float u=across+.17f*Mathf.Sin(z*.63f+across*.81f);
                    flow[k]=new Vector2(u,Mathf.Abs(u)+.24f+depth*3.85f);
                    if (i==rows-1 || c==columns-1) continue;
                    indices[j++]=k; indices[j++]=k+columns; indices[j++]=k+1;
                    indices[j++]=k+1; indices[j++]=k+columns; indices[j++]=k+columns+1;
                }
            }
            return new Mesh { name="Alder channel", vertices=positions, uv=flow, triangles=indices };
        }

        // A model's own mesh, or its cheaper level (<Model>_LOD1) when the FBX has one.
        static MeshFilter Shape(string model, string level = "")
        {
            var filters = Resources.Load<GameObject>("Field/Models/" + model).GetComponentsInChildren<MeshFilter>();
            foreach (var filter in filters) if (filter.name == model+level) return filter;
            return level == "" ? filters[0] : null;
        }

        // Plants switch to their cheaper mesh at the zoom where soldiers do.
        const float FarPlants = 24;

        static Transform MeshObject(Mesh mesh, Material mat, string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return obj.transform;
        }

        void Fill(Vector2Int key, Mesh mesh, bool initial)
        {
            Vector2 start = (Vector2)key*Size;
            if (!Battlefield.Inside(start))
            {
                if (!initial) return;
                // The non-playable border needs a silhouette only. Keep dense
                // shared edges and taper the rest of each tile towards its centre.
                int n = 4*Edges;
                var rim = new Vector3[n+1];
                var fan = new int[n*3];
                for (int i=0; i<n; ++i)
                {
                    float u=(i%Edges)*.5f;
                    Vector2 p=start+((i/Edges) switch {
                        0 => new Vector2(0,u), 1 => new Vector2(u,Size),
                        2 => new Vector2(Size,Size-u), _ => new Vector2(Size-u,0)
                    });
                    rim[i]=p.World(field.Bed(p));
                    fan[3*i]=n; fan[3*i+1]=i; fan[3*i+2]=(i+1)%n;
                }
                var mid=start+Vector2.one*(Size*.5f);
                rim[n]=mid.World(field.Bed(mid));
                mesh.vertices=rim;
                mesh.colors32=new Color32[n+1];
                mesh.triangles=fan;
                mesh.RecalculateNormals();
                return;
            }
            var grid=initial && field.Cuts.Count==0 ? natural : disturbed;
            float step=(float)Size/grid.Edges;
            for (int z = 0; z <= grid.Edges; ++z)
            for (int x = 0; x <= grid.Edges; ++x)
            {
                int i = z*(grid.Edges+1)+x;
                var p = start + new Vector2(x*step,z*step);
                float mask = grid==natural ? 0 : field.CutWeight(p);
                grid.Vertices[i] = p.World(field.Bed(p) + Battlefield.Deformation(mask));
                grid.Colors[i] = new Color(Mathf.Clamp01(mask*.88f), 0, 0);
            }
            bool rebuild=mesh.vertexCount!=grid.Vertices.Length;
            if (rebuild) mesh.Clear();
            mesh.vertices = grid.Vertices;
            mesh.colors32 = grid.Colors;
            if (rebuild) mesh.triangles = grid.Triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        void FitCut(int i)
        {
            (Vector2 a, Vector2 b) = field.Cuts[i];
            trenches.Add(a,b);
        }

        public void Render(Camera camera,float inset)
        {
            while (renderedCuts < field.Cuts.Count)
            {
                Vector2 point = field.Cuts[renderedCuts].a;
                var low = Chunk(point-Vector2.one*3.5f);
                var high = Chunk(point+Vector2.one*3.5f);
                for (int z = low.y; z <= high.y; ++z)
                for (int x = low.x; x <= high.x; ++x)
                    dirty.Add(new Vector2Int(x,z));
                FitCut(renderedCuts++);
            }
            trenches.Update();
            foreach (var key in dirty)
            {
                Fill(key, tiles[key], false);
                if (!plants.TryGetValue(key, out var list)) continue;
                foreach (var b in list)
                {
                    if (!b.Kind.Grass) continue;
                    if (b.Poses.RemoveAll(onCut)>0) plantMask=-1;
                }
            }
            dirty.Clear();
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            float size = camera.orthographicSize;
            // Motion within the same set of patches doesn't change the instance
            // lists. Close trees alone also depend on the exact lens position.
            const float cutaway=14;
            int mask=(size<cutaway ? 1 : 0) | (size<=27 ? 2 : 0) | (size<=40 ? 4 : 0) | (size<=52 ? 8 : 0);
            bool rebuild=mask!=plantMask;
            plantMask=mask;
            foreach (var groups in plants.Values)
            {
                var patch=groups[0];
                bool visible=GeometryUtility.TestPlanesAABB(planes,patch.Bounds);
                if (visible!=patch.InFrame) rebuild=true;
                patch.InFrame=visible;
            }
            if (rebuild || size<cutaway) Collect(camera,size,rebuild,(1-inset)*.5f,size<cutaway);
            var settings = new RenderParams(paint) { receiveShadows = true, camera = camera };
            foreach (var kind in kinds.Values)
            {
                if (kind.Count == 0) continue;
                settings.material = kind.Material;
                settings.worldBounds = kind.Bounds;
                settings.shadowCastingMode = kind.Grass || size > 38 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                var mesh = kind.Far && size >= FarPlants ? kind.Far : kind.Mesh;
                Graphics.RenderMeshInstanced(settings, mesh, 0, kind.Visible, kind.Count);
            }
        }

        void Collect(Camera camera,float size,bool rebuild,float center,bool close)
        {
            float width=size*camera.aspect;
            foreach (var kind in kinds.Values)
                if (rebuild || kind.Tree) kind.Count=0;
            foreach (var groups in plants.Values)
            {
                if (!groups[0].InFrame) continue;
                foreach (var batch in groups)
                {
                    var kind = batch.Kind;
                    if (!rebuild && !kind.Tree) continue;
                    if ((kind.Grass && size > 27) || (kind.Brush && size > 40) || (kind.Tree && size > 52)) continue;
                    if (kind.Count == 0) kind.Bounds = batch.Bounds;
                    else kind.Bounds.Encapsulate(batch.Bounds);
                    if (!kind.Tree || !close)
                    {
                        batch.Poses.CopyTo(kind.Visible,kind.Count);
                        kind.Count+=batch.Poses.Count;
                        continue;
                    }
                    foreach (var pose in batch.Poses)
                    {
                        var q = camera.WorldToViewportPoint(pose.GetColumn(3));
                        float bottom = (q.y-.5f)*size*2;
                        if (Mathf.Abs(q.x-center)*width*2 < 4.1f && bottom < 1.4f && bottom > -12) continue;
                        kind.Visible[kind.Count++]=pose;
                    }
                }
            }
        }

        public void Dispose()
        {
            trenches.Dispose();
            Object.Destroy(cablePaint);
            Object.Destroy(cables);
            Object.Destroy(water);
            Object.Destroy(channel);
            Object.Destroy(turf);
            foreach (var mesh in tiles.Values) Object.Destroy(mesh);
        }
    }
}
