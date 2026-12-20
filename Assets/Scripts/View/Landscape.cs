using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // Terrain vertices and vegetation are rebuilt only where a new cut changed the ground.
    public sealed class Landscape
    {
        internal static readonly Quaternion Afternoon=Quaternion.Euler(32,116,0);
        static readonly int FieldSky=Shader.PropertyToID("_FieldSky");
        static float warmth, night;
        static bool overcast;
        internal static float DaylightFactor => 1-night;
        internal static Vector3 LightRay { get; private set; }

        internal static void Skylight(Light sun,float amber,float dark,bool diffuse=false)
        {
            LightRay=sun.transform.forward;
            warmth=amber;
            night=dark;
            overcast=diffuse;
            RenderSettings.reflectionIntensity=.21f-.17f*night;
            // Offsets from neutral, in linear light, for the materials with
            // their own sky reflections and diffuse fill.
            Shader.SetGlobalVector(FieldSky,diffuse ? new Vector4(.29f,.14f,-.04f,0) :
                new Vector4(-.18f*amber-.90f*dark,
                -.28f*amber-.83f*dark,-.06f*amber-.66f*dark,dark));
        }

        public static void Daylight(Light sun)
        {
            sun.type = LightType.Directional;
            sun.transform.rotation = Afternoon;
            sun.useColorTemperature = false;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            Skylight(sun,0,0);
        }

        // Background and haze colour. FieldCamera sets the haze distances for each zoom.
        public static void Sky(Camera lens)
        {
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = DistantSky;
            RenderSettings.fog = true;
            RenderSettings.fogColor = lens.backgroundColor;
            RenderSettings.fogMode = FogMode.Linear;
        }

        static readonly Color DistantSky=new Color(.228f,.268f,.291f);
        internal static void Haze(Camera lens,Quaternion rotation,float distance,float span)
        {
            // The clear colour meets the terrain at the map edge.
            // Warm the far air when looking up-sun, never the foreground or HUD.
            float detail=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(24,88,span));
            var sun=RenderSettings.sun;
            var toward=rotation*Vector3.forward;
            float glare=sun ? Mathf.Clamp01(Vector3.Dot(toward.Ground().normalized,
                -sun.transform.forward.Ground().normalized)) : 0;
            glare*=glare;
            var sky=Color.Lerp(new Color(.49f,.576f,.635f),new Color(.89f,.764f,.558f),glare);
            sky=Color.Lerp(sky,Color.Lerp(new Color(.535f,.483f,.61f),new Color(1,.605f,.31f),glare),warmth);
            sky=Color.Lerp(sky,Color.Lerp(new Color(.134f,.195f,.302f),new Color(.32f,.439f,.623f),glare),night);
            var distant=Color.Lerp(DistantSky,new Color(.298f,.237f,.224f),warmth);
            distant=Color.Lerp(distant,new Color(.074f,.105f,.172f),night);
            if (overcast)
            {
                glare*=.22f;
                sky=Color.Lerp(new Color(.534f,.596f,.65f),new Color(.82f,.845f,.86f),glare);
                distant=new Color(.265f,.296f,.322f);
            }
            lens.backgroundColor=RenderSettings.fogColor=Color.Lerp(distant,sky,detail);
            RenderSettings.fogStartDistance=distance+span*Mathf.Lerp(.29f,.14f,detail);
            RenderSettings.fogEndDistance=distance+span*Mathf.Lerp(3.25f,2.8f-.52f*glare,detail);
        }

        internal static readonly Vector3 Breeze=Battlefield.Breeze;
        internal const int Size = 32;
        internal SnowSurface Snow => null;
        internal FieldEffects Traffic;
        internal float Foliage=1, DrawDistance=1;
        const int Edges = Size * 2;
        const int ApronColumns = 3;
        internal const int ApronRows = 4;
        readonly Battlefield field;
        readonly Transform parent;
        readonly Material turf, paint;
        readonly Dictionary<Vector2Int, Tile> tiles = new Dictionary<Vector2Int, Tile>();
        // Actual cuts and the untouched survey tiles under the next metre of work.
        readonly List<Tile> changed = new List<Tile>();
        readonly List<Tile> ahead = new List<Tile>();
        readonly Dictionary<Vector2Int, List<Batch>> plants = new Dictionary<Vector2Int, List<Batch>>();
        readonly Dictionary<Vector2Int, PlantBlock> plantBlocks = new();
        readonly List<List<Batch>> visiblePatches = new();
        List<Batch>[] patches;
        uint[] visibleBits;
        readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>();
        readonly Plane[] planes = new Plane[6];
        static readonly int[] naturalTriangles = Triangles(Size,Size), fineTriangles = Triangles(Edges,Edges);
        static readonly int[] surveyIndices=new int[naturalTriangles.Length];
        bool distantGround;
        static readonly int[] endTriangles = Triangles(Size,2), sideTriangles = Triangles(2,Size), cornerTriangles = Triangles(2,2);
        // The mesh owns the finished tile. Share one staging buffer across all
        // patches, copying only complete vertex records from the edited rows.
        internal static GroundVertex[] GroundBuffer() => new GroundVertex[(Edges+1)*(Edges+1)];
        readonly GroundVertex[] vertices = GroundBuffer();
        // Reuse the halo for the metre survey, then the half-metre excavation depths.
        readonly float[] heights = new float[(Edges+3)*(Edges+3)];
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        // What one frame may spend giving natural patches near digging their fine vertices.
        const double AheadMs = .5;
        internal readonly Trenchworks Trenches;
        readonly Light sun;
        readonly UniversalAdditionalLightData sunlight;
        readonly Texture2D cloudCover;
        Vector2 cloudOffset;
        float? sceneryTime;
        static readonly int GlassDrift = Shader.PropertyToID("_SiltlineGlassDrift");
        static readonly int FieldTime = Shader.PropertyToID("_FieldTime");
        static readonly Vector4 cutBlend=new(.045f,.46f,0,0);

        int renderedCuts, renderedClearings, renderedHoles;
        Texture2D clearedCrowns;
        bool crownsChanged;
        static readonly int SceneryShadow=Shader.PropertyToID("_SceneryShadow");
        readonly MaterialPropertyBlock shadowFade=new();
        internal const int BatchSize=511;
        readonly Matrix4x4[] windBatch = new Matrix4x4[BatchSize];
        float plantDetail;
        int plantMask=-1;
        (Matrix4x4 eye,Matrix4x4 projection,float size,float width) plantView;

        // One 32 m patch of ground. A natural patch keeps the one-metre mesh it
        // was built with. The first cut near it gives it half-metre vertices,
        // which it keeps, so later cuts recompute only the ground they changed.
        sealed class Tile
        {
            public Vector2Int Key;
            public Mesh Mesh;
            public MeshFilter Filter;
            public MeshRenderer Survey;
            // Whole metres (inclusive) to recompute, when Pending.
            public int X0, Z0, X1, Z1;
            public bool Pending, Fine;
        }

        sealed class PlantBlock
        {
            public const int Side=4;
            public readonly List<int> Patches=new(Side*Side);
            public Bounds Bounds;
            public bool InFrame;
        }

        sealed class Batch
        {
            public Kind Kind;
            public Bounds Bounds;
            public readonly List<Matrix4x4> Poses = new List<Matrix4x4>();
            public bool InFrame;
        }

        // Merge visible patches by species before splitting them into instanced draws.
        internal sealed class Kind
        {
            public readonly Mesh Mesh, Far, Crown;
            public readonly Material Material;
            public readonly bool Grass, Tree, Brush;
            public bool InRange(float detail) => (!Grass || detail<=GrassLimit) && (!Brush || detail<=BrushLimit);
            public Matrix4x4[] Visible;
            public bool Dirty;
            public int Count;
            public int Falling;
            public Bounds FallBounds;
            public Bounds Bounds;

            public Kind(Vale.Prop p)
            {
                string species=Species(p);
                string suffix=species==p.model ? "" : "_"+species;
                var shape=Shape(p.model,suffix);
                if (!shape) throw new System.InvalidOperationException($"Missing scenery mesh {p.model}{suffix}");
                Tree=Battlefield.Tree(p.model);
                Brush=p.model=="Brush";
                Grass=p.model=="Tuft";
                Mesh=shape.sharedMesh;
                Far=Grass ? null : Shape(p.model,suffix+"_LOD1")?.sharedMesh;
                Crown=Tree ? Shape(p.model,suffix+"_LOD2")?.sharedMesh : null;
                Material=shape.GetComponent<MeshRenderer>().sharedMaterial;
            }
        }

        internal struct GroundVertex
        {
            public Vector3 Position, Normal;
            public Color32 Mask;
        }

        static readonly VertexAttributeDescriptor[] groundLayout =
        {
            new(VertexAttribute.Position,VertexAttributeFormat.Float32,3),
            new(VertexAttribute.Normal,VertexAttributeFormat.Float32,3),
            new(VertexAttribute.Color,VertexAttributeFormat.UNorm8,4)
        };

        // The source heightfield is one metre per sample. Only excavated
        // patches need half-metre vertices. Both meshes meet at the same rim.
        static int[] Triangles(int width,int height)
        {
            int side=width+1;
            var triangles=new int[width*height*6];
            for (int z=0,t=0;z<height;z++)
            for (int x=0;x<width;x++)
            {
                int i=x+z*side;
                triangles[t++]=i;
                triangles[t++]=i+side;
                triangles[t++]=i+1;
                triangles[t++]=i+1;
                triangles[t++]=i+side;
                triangles[t++]=i+side+1;
            }
            return triangles;
        }

        public Landscape(Battlefield map, Transform root, Material company)
        {
            field = map;
            parent = root;
            paint = company;
            turf = new Material(Resources.Load<Material>("Field/Meadow"));
            if (map.Layout.Id==District.Foundry)
            {
                string path=Vale.SurveyPath(map.Layout.Id);
                turf.SetFloat("_Urban",1);
                turf.SetTexture("_BaseMap",Resources.Load<Texture2D>(path+"Ground"));
                turf.SetTexture("_Cover",Resources.Load<Texture2D>(path+"Cover"));
                turf.SetTexture("_Canopy",Resources.Load<Texture2D>(path+"Canopy"));
            }
            turf.SetVector("_CutBlend",cutBlend);
            if (map.Layout.SurveyClearedTrees!=null)
            {
                foreach (var tree in map.Layout.SurveyClearedTrees) ClearCrown(tree);
                ApplyCrownChanges();
            }
            int span=field.Width+2*Battlefield.Border;
            Shader.SetGlobalVector("_Vale",new Vector4(field.Width,field.Height,span,Battlefield.Border));
            sun=RenderSettings.sun;
            if (sun)
            {
                sunlight=sun.GetUniversalAdditionalLightData();
                sunlight.lightCookieSize=new Vector2(174,136);
                cloudCover=CloudCover();
                sun.cookie=cloudCover;
            }
            Trenches = new Trenchworks(map,root);
        }

        // Move only immutable GPU meshes across a rematch, never the old renderers or battlefield.
        internal sealed class SurveyMeshes : System.IDisposable
        {
            internal readonly Dictionary<Vector2Int,Mesh> Uncut;

            internal SurveyMeshes(Landscape source)
            {
                Uncut=new(source.tiles.Count);
                foreach (var tile in source.tiles.Values)
                {
                    if (tile.Fine || !tile.Mesh) continue;
                    Debug.Assert(!tile.Mesh.isReadable);
                    Uncut.Add(tile.Key,tile.Mesh);
                    tile.Mesh=null;
                }
            }

            // The loader also disposes its iterator when interrupted partway through a new field.
            public void Dispose()
            {
                foreach (var mesh in Uncut.Values) Object.Destroy(mesh);
                Uncut.Clear();
            }
        }

        // Bound work between loading frames, even when the district grows.
        internal IEnumerable<string> Build(SurveyMeshes survey)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            for (int z = -ApronRows; z < field.Height/Size+ApronRows; ++z)
            for (int x = -ApronColumns; x < field.Width/Size+ApronColumns; ++x)
            {
                var key = new Vector2Int(x,z);
                tiles.Add(key,new Tile { Key=key });
            }
            // A restored field needs the same cut footprint (including the apron) as live digging.
            FitCuts();
            foreach (var patch in tiles.Values)
            {
                var key=patch.Key;
                if (patch.Pending || survey==null || !survey.Uncut.Remove(key,out patch.Mesh))
                {
                    patch.Mesh=new Mesh { name = $"Land {key.x}/{key.y}" };
                    if (patch.Pending || field.Size.Inside((Vector2)key*Size)) Fill(patch,patch.Pending);
                    else Border(field,key,patch.Mesh,vertices);
                    patch.Pending=false;
                    if (!patch.Fine) patch.Mesh.UploadMeshData(true);
                }
                var mesh=patch.Mesh;
                var tile=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
                tile.transform.SetParent(parent,false);
                patch.Filter=tile.GetComponent<MeshFilter>();
                patch.Filter.sharedMesh=mesh;
                var renderer=tile.GetComponent<MeshRenderer>();
                if (mesh.lodCount>1)
                {
                    patch.Survey=renderer;
                    renderer.forceMeshLod=0;
                }
                renderer.sharedMaterial=turf;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
                if (clock.ElapsedMilliseconds>=9)
                {
                    yield return "Surveying the valley";
                    clock.Restart();
                }
            }

            changed.Clear();
            foreach (var p in field.Layout.props)
            {
                if (clock.ElapsedMilliseconds>=9)
                {
                    yield return "Placing scenery";
                    clock.Restart();
                }
                // Enterable buildings are separate objects so roofs can fade.
                if (!field.Size.Inside(p.Point) || Structure.Enterable(p.model)) continue;
                string species=Species(p);
                if (!kinds.TryGetValue(species, out var kind))
                    kinds.Add(species,kind=new Kind(p));
                Vector2Int key = Chunk(p.Point);
                if (!plants.TryGetValue(key, out var batches))
                    plants.Add(key, batches = new List<Batch>());
                Batch batch = null;
                foreach (var group in batches)
                    if (group.Kind == kind) { batch = group; break; }
                if (batch == null)
                {
                    // The highest bare shelves can be above the entire valley's prop bounds.
                    var bounds=tiles[key].Mesh.bounds;
                    bounds.Expand(new Vector3(24,32,19));
                    batch = new Batch { Kind = kind, Bounds = bounds };
                    batches.Add(batch);
                }
                if (kind.Grass && field.CutWeight(p.Point) > 0) continue;
                bool planted=kind.Grass || kind.Tree || kind.Brush || p.model is "SplitRail" or "Stone";
                Vector3 at = p.Point.World(planted ? RootHeight(field,p.Point) : field.Natural(p.Point));
                if (!kind.Grass && !kind.Brush)
                {
                    // Crowns and tall props can stand above the patch. The
                    // first batch also bounds the entire patch for culling.
                    var top=at+Vector3.up*(kind.Mesh.bounds.max.y*p.size+1);
                    batch.Bounds.Encapsulate(top);
                    batches[0].Bounds.Encapsulate(top);
                }
                Quaternion rotation = Quaternion.Euler(0,p.yaw,0);
                var scale=Vector3.one*p.size;
                if (p.Crop) scale=new Vector3(1,p.size,1.09f);
                batch.Poses.Add(Matrix4x4.TRS(at,rotation,scale));
                ++kind.Count;
            }
            foreach (var kind in kinds.Values)
            {
                kind.Visible=new Matrix4x4[kind.Count];
                kind.Count=0;
            }
            IndexPlants();
            Trenches.Update();
        }

        // Only the finished patch bounds include both shadow margins and tall crowns.
        void IndexPlants()
        {
            patches=new List<Batch>[plants.Count];
            visibleBits=new uint[(plants.Count+31)/32];
            visiblePatches.Capacity=plants.Count;
            int index=0;
            foreach (var pair in plants)
            {
                var key=pair.Key/PlantBlock.Side;
                var bounds=pair.Value[0].Bounds;
                if (!plantBlocks.TryGetValue(key,out var block))
                    plantBlocks.Add(key,block=new PlantBlock { Bounds=bounds });
                else block.Bounds.Encapsulate(bounds);
                block.Patches.Add(index);
                patches[index++]=pair.Value;
            }
            // Allow for rounding when the union is stored as centre and extents.
            foreach (var block in plantBlocks.Values) block.Bounds.Expand(.01f);
        }

        // A seamless density mask in the directional light's plane. It shades
        // roofs, characters and the terrain together without extra shadow draws.
        static Texture2D CloudCover()
        {
            const int n=128;
            var texture=new Texture2D(n,n,TextureFormat.RGBA32,true,true)
                { name="High clouds",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear };
            var pixels=new Color32[n*n];
            for (int y=0;y<n;y++)
            for (int x=0;x<n;x++)
            {
                float u=(float)x/n,v=(float)y/n;
                float Layer(float scale)
                {
                    float a=17.2f+u*scale,b=23.6f+v*scale;
                    return Mathf.Lerp(
                        Mathf.Lerp(Mathf.PerlinNoise(a,b),Mathf.PerlinNoise(a-scale,b),u),
                        Mathf.Lerp(Mathf.PerlinNoise(a,b-scale),Mathf.PerlinNoise(a-scale,b-scale),u),v);
                }
                float density=Layer(4)*.66f+Layer(9)*.24f+Layer(21)*.1f;
                float shade=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.422f,.65f,density));
                pixels[y*n+x]=new Color(1-.36f*shade,1-.32f*shade,1-.23f*shade,1);
            }
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }

        static Vector2Int Chunk(Vector2 p) => Vector2Int.FloorToInt(p/Size);

        static string Species(Vale.Prop p) => string.IsNullOrEmpty(p.variety) ? p.model : p.variety;

        // The original and its cheaper levels share a material and a pivot.
        static MeshFilter Shape(string model, string level = "")
        {
            var filters = Resources.Load<GameObject>("Field/Models/" + model).GetComponentsInChildren<MeshFilter>();
            foreach (var filter in filters) if (filter.name == model+level) return filter;
            return level == "" ? filters[0] : null;
        }

        const float FarPlants=24, GrassLimit=27, BrushLimit=80, Cutaway=14;

        // A tree changes level once within each band. Use its root, so the
        // transition reverses exactly and never crawls when the camera pans.
        internal static float TreeLevel(float detail) =>
            Mathf.InverseLerp(21,32,detail)+Mathf.InverseLerp(52,84,detail);

        static float TreePhase(float x,float z) => Mathf.Repeat(x*.754878f+z*.56984f,1);

        internal static float RootHeight(Battlefield field,Vector2 p,float offset=0) => field.RootHeight(p,offset);

        // Keep Y at one so a bank's own profile can be added before normalization.
        internal static Vector3 BedNormal(Battlefield field,Vector2 p) =>
            new Vector3(field.Bed(p-Vector2.right)-field.Bed(p+Vector2.right),2,
                field.Bed(p-Vector2.up)-field.Bed(p+Vector2.up))*.5f;

        // Beyond the clamped survey, only the first metre still carries the rim's slope.
        static readonly int[] lowEdge={0,Size-1,Size}, highEdge={0,1,Size}, profile=FullEdge();
        static int[] FullEdge()
        {
            var edge=new int[Size+1];
            for (int i=0;i<edge.Length;i++) edge[i]=i;
            return edge;
        }

        static int[] BorderAxis(float start,int limit) => start<0 ? lowEdge : start>=limit ? highEdge : profile;

        internal static void Border(Battlefield field,Vector2Int key,Mesh mesh,GroundVertex[] vertices)
        {
            Vector2 start = (Vector2)key*Size;
            var xs=BorderAxis(start.x,field.Width);
            var zs=BorderAxis(start.y,field.Height);
            int count=0;
            foreach (int z in zs)
            foreach (int x in xs)
            {
                var p=start+new Vector2(x,z);
                ref var vertex=ref vertices[count++];
                vertex.Position=p.World(field.Bed(p));
                vertex.Mask=default;
                // Match Recompute's slope across the join, even on the long axis.
                vertex.Normal=BedNormal(field,p).normalized;
            }
            UploadGround(mesh,vertices,count,xs==profile ? endTriangles : zs==profile ? sideTriangles : cornerTriangles);
        }

        void Fill(Tile patch,bool fine)
        {
            patch.Fine=fine;
            Recompute(patch,0,0,Size,Size);
            // A first excavation replaces a GPU-only survey tile with a writable fine mesh.
            var previous=patch.Mesh;
            if (patch.Filter) patch.Mesh=new Mesh { name=previous.name };
            UploadGround(patch.Mesh,vertices,fine);
            if (patch.Filter)
            {
                if (patch.Survey)
                {
                    patch.Survey.forceMeshLod=0;
                    patch.Survey=null;
                }
                patch.Filter.sharedMesh=patch.Mesh;
                Object.Destroy(previous);
            }
        }

        internal static void UploadGround(Mesh mesh,GroundVertex[] vertices,bool fine)
        {
            int side=(fine ? Edges : Size)+1;
            UploadGround(mesh,vertices,side*side,fine ? fineTriangles : naturalTriangles);
            if (fine) return;

            // Share vertices with the close mesh. Both sides of an edge make the
            // same midpoint decision. The rim always matches a freshly dug tile.
            int n=0;
            for (int z=0;z<Size;z+=2)
            for (int x=0;x<Size;x+=2)
            {
                int a=z*side+x,b=a+side*2,c=b+2,d=a+2,center=a+side+1;
                bool left=x==0 || Bent(a,b), top=z==Size-2 || Bent(b,c);
                bool right=x==Size-2 || Bent(c,d), bottom=z==0 || Bent(d,a);
                if (!(left || top || right || bottom || Bent(b,d)))
                {
                    Triangle(a,b,d);
                    Triangle(d,b,c);
                    continue;
                }
                Edge(center,a,b,left);
                Edge(center,b,c,top);
                Edge(center,c,d,right);
                Edge(center,d,a,bottom);
            }
            mesh.lodCount=2;
            mesh.SetTriangles(surveyIndices,0,n,0,1,false);

            bool Bent(int a,int b) => Mathf.Abs(vertices[(a+b)/2].Position.y-
                .5f*(vertices[a].Position.y+vertices[b].Position.y))>.06f;
            void Edge(int center,int a,int b,bool split)
            {
                if (split)
                {
                    int mid=(a+b)/2;
                    Triangle(center,a,mid);
                    a=mid;
                }
                Triangle(center,a,b);
            }
            void Triangle(int a,int b,int c)
            {
                surveyIndices[n++]=a;
                surveyIndices[n++]=b;
                surveyIndices[n++]=c;
            }
        }

        static void UploadGround(Mesh mesh,GroundVertex[] vertices,int count,int[] triangles)
        {
            mesh.Clear();
            mesh.lodCount=1;
            mesh.SetVertexBufferParams(count,groundLayout);
            mesh.SetVertexBufferData(vertices,0,0,count,0,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetTriangles(triangles,0,false);
            // The raw vertex upload leaves zero bounds even with valid indices.
            // Without explicit bounds Unity culls the entire tile.
            mesh.RecalculateBounds();
        }

        internal Mesh[] GroundMeshesForCheck()
        {
            var meshes=new Mesh[tiles.Count];
            int i=0;
            foreach (var tile in tiles.Values) meshes[i++]=tile.Filter.sharedMesh;
            return meshes;
        }

        internal void CheckGround()
        {
            int count=0;
            foreach (var patch in tiles.Values)
            {
                var start=(Vector2)patch.Key*Size;
                if (field.Size.Inside(start)) ++count;
                else if (!patch.Fine) continue;
                var mesh=patch.Mesh;
                if (mesh.isReadable!=patch.Fine)
                    throw new System.InvalidOperationException($"Unexpected CPU mesh storage at {patch.Key}, dug {patch.Fine}");
                int edges=patch.Fine ? Edges : Size;
                var bounds=mesh.bounds;
                if (mesh.vertexCount!=(edges+1)*(edges+1) || mesh.subMeshCount!=1 ||
                    mesh.GetIndexCount(0)!=6*edges*edges ||
                    Mathf.Abs(bounds.size.x-Size)>.01f || Mathf.Abs(bounds.size.z-Size)>.01f)
                    throw new System.InvalidOperationException($"Missing ground at {patch.Key}: {mesh.vertexCount} vertices, {mesh.subMeshCount} submeshes, bounds {bounds}");
                if (!patch.Fine) continue;
                // Compare partial uploads with a fresh mesh, including the edge shared with the apron.
                Recompute(patch,0,0,Size,Size,true);
                var points=mesh.vertices;
                var normals=mesh.normals;
                var mask=mesh.colors32;
                for (int z=0;z<=edges;z++)
                for (int x=0;x<=edges;x++)
                {
                    int i=z*(edges+1)+x;
                    var p=start+new Vector2(x,z)*.5f;
                    var edge=new Vector2(x%2,-(z%2))*.5f;
                    float weight=field.GroundWeight(p);
                    float depth=Battlefield.Deformation(weight);
                    float y=field.SurveyHeight(p)+depth;
                    if (depth<0) y=Mathf.Lerp(y,field.Bed(p)+depth,depth/Battlefield.FloorDrop);
                    if (points[i]!=p.World(y) || normals[i]!=vertices[i].Normal || mask[i].r!=SoilMask(weight) ||
                        !mask[i].Equals(vertices[i].Mask))
                        throw new System.InvalidOperationException($"Ground disagrees with survey or fresh cut at {p}");
                    if (x<edges && z<edges && mask[i].r!=0)
                    {
                        var mid=(points[i+1]+points[i+edges+1])*.5f;
                        var contact=mid.Ground();
                        float soil=(mask[i+1].r+mask[i+edges+1].r)*.5f/255;
                        if (mid!=contact.World(DugHeight(field,contact)) || BareSoil(field,contact)!=(soil>=cutBlend.y))
                            throw new System.InvalidOperationException($"Contact missed the rendered cut at {mid}");
                    }
                    if (mask[i].r!=0 && (x==0 && !tiles[patch.Key+Vector2Int.left].Fine ||
                        z==0 && !tiles[patch.Key+Vector2Int.down].Fine ||
                        x==edges && !tiles[patch.Key+Vector2Int.right].Fine ||
                        z==edges && !tiles[patch.Key+Vector2Int.up].Fine))
                        throw new System.InvalidOperationException($"Only one side of the ground was dug at {p}");
                    if (field.GroundWeight(p-Vector2.right*.5f)==0 && field.GroundWeight(p+Vector2.right*.5f)==0 &&
                        field.GroundWeight(p-Vector2.up*.5f)==0 && field.GroundWeight(p+Vector2.up*.5f)==0 &&
                        normals[i]!=(BedNormal(field,p-edge).normalized+BedNormal(field,p+edge).normalized)*.5f)
                        throw new System.InvalidOperationException($"Refinement changed the survey normal at {p}");
                }
            }
            if (count!=field.Width/Size*(field.Height/Size))
                throw new System.InvalidOperationException($"Incomplete landscape: {count} ground tiles");

            foreach (var block in plantBlocks.Values)
            foreach (int index in block.Patches)
            {
                var bounds=patches[index][0].Bounds;
                if (!block.Bounds.Contains(bounds.min) || !block.Bounds.Contains(bounds.max))
                    throw new System.InvalidOperationException($"Scenery extends outside its block at {bounds.center}");
            }

            // Compare cached patches and roots with a fresh pass after travel or excavation.
            if (plantView.size==0) return;
            int visible=0;
            foreach (var group in plants.Values)
            {
                bool inside=GeometryUtility.TestPlanesAABB(planes,group[0].Bounds);
                if (inside!=group[0].InFrame || inside && (visible>=visiblePatches.Count || visiblePatches[visible++]!=group))
                    throw new System.InvalidOperationException("Scenery patches disagree with the camera or draw order");
            }
            if (visible!=visiblePatches.Count)
                throw new System.InvalidOperationException("Scenery patches disagree with the camera or draw order");
            foreach (var kind in kinds.Values)
            {
                if (kind.Count>0 && (kind.Grass || kind.Tree))
                {
                    ref readonly var root=ref kind.Visible[0];
                    var view=plantView.eye.MultiplyPoint3x4(new Vector3(root.m03,root.m13,root.m23));
                    Debug.Assert(ProjectRoot(plantView.eye.GetRow(0),root)==view.x &&
                        ProjectRoot(plantView.eye.GetRow(1),root)==view.y);
                }
                if (kind.Tree && plantView.size<Cutaway) continue;
                int index=0;
                if (kind.InRange(plantDetail))
                {
                    foreach (var group in visiblePatches)
                    foreach (var batch in group)
                    {
                        if (batch.Kind!=kind) continue;
                        foreach (var pose in batch.Poses)
                            if (index>=kind.Count || !pose.Equals(kind.Visible[index++]))
                                throw new System.InvalidOperationException($"Stale scenery on the ground: {kind.Mesh.name}");
                    }
                }
                if (index!=kind.Count)
                    throw new System.InvalidOperationException($"Stale scenery on the ground: {kind.Mesh.name}");
            }
        }

        // Subdivide the survey before digging. A cut at one corner must not move
        // an untouched midpoint or give it the slope of that corner's new bank.
        void Recompute(Tile patch, int x0, int z0, int x1, int z1, bool fullExcavation=false)
        {
            Vector2 start = (Vector2)patch.Key*Size;
            int scale = patch.Fine ? 2 : 1;
            int side = Size*scale+1;
            int span = x1-x0+3;
            for (int z = z0-1; z <= z1+1; ++z)
            for (int x = x0-1; x <= x1+1; ++x)
                heights[(z-z0+1)*span+x-x0+1] = field.Bed(start+new Vector2(x,z));
            for (int z = z0; z <= z1; ++z)
            for (int x = x0; x <= x1; ++x)
            {
                int c = (z-z0+1)*span+(x-x0+1);
                int i = (z*side+x)*scale;
                var p = start+new Vector2(x,z);
                ref var vertex=ref vertices[i];
                vertex.Position = p.World(heights[c]);
                vertex.Normal = new Vector3(heights[c-1]-heights[c+1],2,heights[c-span]-heights[c+span]).normalized;
                vertex.Mask=default;
                if (!patch.Fine) continue;
                if (x>x0) Midpoint(i-1,1);
                if (z>z0) Midpoint(i-side,side);
                if (x>x0 && z>z0) Midpoint(i-side-1,side-1);
            }
            // First refinement needs the whole survey. Mark already covers the cut and its normals.
            if (fullExcavation) Excavate(start,2*x0,2*z0,2*x1,2*z1);
            else if (patch.Pending) Excavate(start,2*patch.X0,2*patch.Z0,2*patch.X1,2*patch.Z1);

            void Midpoint(int i,int offset)
            {
                ref var point=ref vertices[i];
                ref readonly var a=ref vertices[i-offset];
                ref readonly var b=ref vertices[i+offset];
                point.Position=(a.Position+b.Position)*.5f;
                point.Normal=(a.Normal+b.Normal)*.5f;
                point.Mask=default;
            }
        }

        static byte SoilMask(float weight) => (byte)(Mathf.Clamp01(weight*.88f)*255+.5f);

        // Use the same encoded corner colours that the ground shader interpolates.
        internal static bool BareSoil(Battlefield field,Vector2 p)
        {
            var (a,b,c,w)=Battlefield.SurveyFace(p,2);
            return w.x*SoilMask(field.GroundWeight(a))+w.y*SoilMask(field.GroundWeight(b))+
                w.z*SoilMask(field.GroundWeight(c))>=cutBlend.y*255;
        }

        internal static float DugHeight(Battlefield field,Vector2 p) => field.DugHeight(p,true);

        void Excavate(Vector2 start,int x0,int z0,int x1,int z1)
        {
            const int side=Edges+1;
            int span=x1-x0+3;
            for (int z=z0-1;z<=z1+1;z++)
            for (int x=x0-1;x<=x1+1;x++)
            {
                var p=start+new Vector2(x,z)*.5f;
                float weight=field.GroundWeight(p);
                float depth=field.ProfileOffset(p,Battlefield.Deformation(weight));
                heights[(z-z0+1)*span+x-x0+1]=depth;
                if (weight==0 || x<x0 || x>x1 || z<z0 || z>z1) continue;
                ref var vertex=ref vertices[z*side+x];
                vertex.Mask.r=SoilMask(weight);
                if (field.CutWeight(p)==0) vertex.Mask.g=(byte)Mathf.RoundToInt(weight*CraterBed.Precision);
                vertex.Position.y+=depth;
            }
            // Add the half-metre change in grade to the original triangle's slope.
            for (int z=z0;z<=z1;z++)
            for (int x=x0;x<=x1;x++)
            {
                int c=(z-z0+1)*span+x-x0+1;
                float dx=heights[c-1]-heights[c+1], dz=heights[c-span]-heights[c+span];
                if (dx==0 && dz==0) continue;
                ref var n=ref vertices[z*side+x].Normal;
                n=(n+new Vector3(dx,0,dz)*n.y).normalized*n.magnitude;
            }
        }

        void UpdateGround(Tile patch)
        {
            Recompute(patch,patch.X0,patch.Z0,patch.X1,patch.Z1);
            const int side=Edges+1;
            const MeshUpdateFlags keep=MeshUpdateFlags.DontRecalculateBounds;
            int width=2*(patch.X1-patch.X0)+1;
            int z0=2*patch.Z0, z1=2*patch.Z1;
            // Between two partial rows the scratch buffer belongs to another
            // patch. Only full-width rows may be uploaded together.
            if (width==side)
            {
                int start=z0*side;
                patch.Mesh.SetVertexBufferData(vertices,start,start,(z1-z0+1)*side,0,keep);
            }
            else for (int z=z0;z<=z1;z++)
            {
                int start=z*side+2*patch.X0;
                patch.Mesh.SetVertexBufferData(vertices,start,start,width,0,keep);
            }
            patch.Mesh.RecalculateBounds();
        }

        // A cut changes the ground up to 2.2 m from its line (the brush), the
        // lattice interpolates another half metre, and normals one more point.
        internal const float CutReach = TrenchBanks.CutReach;

        // Use the same footprint for the survey and the actual cut, including its normal halo.
        void Mark(Vector2 a,Vector2 b,bool survey=false,float reach=CutReach)
        {
            var low=Vector2.Min(a,b)-Vector2.one*reach;
            var high=Vector2.Max(a,b)+Vector2.one*reach;
            var first = Chunk(low);
            var last = Chunk(high);
            for (int z = first.y; z <= last.y; ++z)
            for (int x = first.x; x <= last.x; ++x)
            {
                // A legal cut can reach the shared edge of a clamped apron tile.
                if (!tiles.TryGetValue(new Vector2Int(x,z),out var patch)) continue;
                if (survey)
                {
                    if (!patch.Fine && !ahead.Contains(patch)) ahead.Add(patch);
                    continue;
                }
                Vector2 start = (Vector2)patch.Key*Size;
                // Include both metre endpoints of every subdivided edge in the scratch buffer.
                int x0 = Mathf.Clamp(Mathf.FloorToInt(low.x-start.x),0,Size), x1 = Mathf.Clamp(Mathf.CeilToInt(high.x-start.x),0,Size);
                int z0 = Mathf.Clamp(Mathf.FloorToInt(low.y-start.y),0,Size), z1 = Mathf.Clamp(Mathf.CeilToInt(high.y-start.y),0,Size);
                if (!patch.Pending)
                {
                    patch.Pending = true;
                    patch.X0 = x0; patch.Z0 = z0; patch.X1 = x1; patch.Z1 = z1;
                    changed.Add(patch);
                }
                else
                {
                    patch.X0 = Mathf.Min(patch.X0,x0); patch.Z0 = Mathf.Min(patch.Z0,z0);
                    patch.X1 = Mathf.Max(patch.X1,x1); patch.Z1 = Mathf.Max(patch.Z1,z1);
                }
            }
        }

        // The first metre used to refine every touched mesh at once, then all
        // eight neighbours. Subdivide one untouched tile while the crew digs.
        void Rebuild(Camera camera,Skirmish game)
        {
            var armies=game.Armies;
            if (changed.Count==0)
            {
                int i=0;
                while (i<armies.Count && armies[i].Works.Count==0) ++i;
                if (i==armies.Count) return;
            }
            // Count mandatory updates against the time for speculative work.
            // Every touched tile still finishes this frame, even over budget.
            clock.Restart();
            foreach (var patch in changed)
            {
                if (patch.Fine) UpdateGround(patch);
                else Fill(patch,true);
                patch.Pending = false;
                RemoveGrass(patch);
            }
            changed.Clear();
            if (clock.Elapsed.TotalMilliseconds>=AheadMs) return;
            ahead.Clear();
            for (int i=0;i<armies.Count;i++) Prepare(armies[i]);
            if (ahead.Count == 0) return;
            var eye = camera.transform.position.Ground();
            Tile nearest=null;
            float best=float.MaxValue;
            foreach (var tile in ahead)
            {
                float d=((Vector2)tile.Key*Size+Vector2.one*(Size*.5f)-eye).sqrMagnitude;
                if (d<best) { best=d; nearest=tile; }
            }
            if (clock.Elapsed.TotalMilliseconds<AheadMs) Fill(nearest,true);

            void Prepare(Force owner)
            {
                foreach (var work in owner.Works)
                    if (work.Type==Works.Trench && work.LastWorkTick==game.Ticks)
                        Mark(work.Along(work.Dug),work.Along(work.Dug+1),survey:true);
            }
        }

        // Grass doesn't grow in a cut: drop the tufts the patch's new ground took.
        void RemoveGrass(Tile patch)
        {
            if (!plants.TryGetValue(patch.Key, out var list)) return;
            Vector2 start = (Vector2)patch.Key*Size;
            Vector2 low = start+new Vector2(patch.X0,patch.Z0), high = start+new Vector2(patch.X1,patch.Z1);
            foreach (var b in list)
            {
                if (!b.Kind.Grass) continue;
                var poses = b.Poses;
                int kept = 0;
                for (int i = 0; i < poses.Count; ++i)
                {
                    var m = poses[i];
                    var at = new Vector2(m.m03,m.m23);
                    if (at.x >= low.x && at.x <= high.x && at.y >= low.y && at.y <= high.y && field.CutWeight(at) > 0) continue;
                    if (kept!=i) poses[kept]=m;
                    ++kept;
                }
                if (kept == poses.Count) continue;
                poses.RemoveRange(kept,poses.Count-kept);
                OnRemoval(list,b.Kind);
            }
        }

        void FitCuts()
        {
            if (field.ViewedCraters is { } bed)
                while (renderedHoles<bed.Holes.Count)
                {
                    var hole=bed.Holes[renderedHoles++];
                    Mark(hole.At,hole.At,reach:hole.Radius+1);
                }
            while (renderedCuts < field.Cuts.Count)
            {
                var (a,b,front) = field.Cuts[renderedCuts++];
                Mark(a,b);
                Trenches.Add(a,b,front);
            }
        }

        // Short-lived poses only: clearing, canopy and pathing all belong to
        // Battlefield. Never put the animated prop back in the patch cache.
        readonly List<(Kind kind,Matrix4x4 pose,Vector3 dir,int tick,float duration,float angle)> falls=new(64);

        void RemoveScenery(int index,float tick,int viewer)
        {
            var item=field.Cleared[index];
            var prop=item.prop;
            var at=prop.Point;
            if (!plants.TryGetValue(Chunk(at),out var batches)) return;
            var kind=kinds[Species(prop)];
            foreach (var batch in batches)
            {
                if (batch.Kind!=kind) continue;
                for (int i=batch.Poses.Count-1;i>=0;i--)
                {
                    var pose=batch.Poses[i];
                    if (pose.m03!=at.x || pose.m23!=at.y) continue;
                    if ((item.side==0 || item.side==viewer) && tick-item.tick<42 && falls.Count<64 &&
                        (kind.Tree || kind.Brush || kind.Grass || prop.model=="SplitRail"))
                    {
                        float reach=Mathf.Max(.5f,kind.Mesh.bounds.size.y*pose.m11);
                        float slope=RootHeight(field,at+item.direction*reach)-pose.m13;
                        float duration=kind.Tree ? Mathf.Clamp(.38f*Mathf.Sqrt(reach),.8f,1.6f) :
                            prop.model=="SplitRail" ? .32f : .2f;
                        falls.Add((kind,pose,item.direction.World(0),item.tick,duration,
                            90-Mathf.Atan2(slope,reach)*Mathf.Rad2Deg));
                    }
                    batch.Poses.RemoveAt(i);
                    OnRemoval(batches,kind);
                    break;
                }
            }
            if (kind.Tree) ClearCrown(prop);
        }

        void OnRemoval(List<Batch> groups,Kind kind)
        {
            // An offscreen patch contributes no poses until it enters the frame.
            if (!groups[0].InFrame || kind.Count==0) return;
            kind.Dirty=true;
            plantMask=-1;
        }

        // Erase at the root so both overhead and projected shade disappear.
        void ClearCrown(Vale.Prop prop)
        {
            var at=prop.Point;
            if (!clearedCrowns)
            {
                clearedCrowns=new Texture2D(field.Width,field.Height,TextureFormat.R8,false,true)
                    { name="Cleared crowns",wrapMode=TextureWrapMode.Clamp };
                turf.SetTexture("_ClearedCrowns",clearedCrowns);
            }
            var cleared=clearedCrowns.GetPixelData<byte>(0);
            int r=Mathf.CeilToInt(prop.size*(prop.variety=="Willow" ? 3.4f : 2.8f));
            for (int z=Mathf.Max(0,(int)at.y-r);z<=Mathf.Min(field.Height-1,(int)at.y+r);z++)
            for (int x=Mathf.Max(0,(int)at.x-r);x<=Mathf.Min(field.Width-1,(int)at.x+r);x++)
                if ((new Vector2(x+.5f,z+.5f)-at).sqrMagnitude<=r*r) cleared[z*field.Width+x]=255;
            crownsChanged=true;
        }

        void ApplyCrownChanges()
        {
            if (!crownsChanged) return;
            clearedCrowns.Apply(false,false);
            crownsChanged=false;
        }

        void CollectFalls(float size,float tick)
        {
            for (int i=falls.Count-1;i>=0;i--)
            {
                var f=falls[i];
                float age=(tick-f.tick)*Skirmish.Step;
                float sink=Mathf.InverseLerp(f.duration+.15f,f.duration+.5f,age);
                if (sink>=1)
                {
                    falls[i]=falls[^1];
                    falls.RemoveAt(falls.Count-1);
                    continue;
                }
                if (!f.kind.InRange(size)) continue;
                Vector3 root=f.pose.GetColumn(3);
                var bounds=new Bounds(root,Vector3.one*40);
                if (!GeometryUtility.TestPlanesAABB(planes,bounds)) continue;
                float t=Mathf.Clamp01(age/f.duration);
                float bounce=Mathf.Clamp01((age-f.duration)/.3f);
                float angle=f.angle*t*(.24f+.76f*t)-4*Mathf.Sin(bounce*Mathf.PI);
                var pose=f.pose;
                pose.SetColumn(3,new Vector4(0,0,0,1));
                pose=Matrix4x4.Rotate(Quaternion.AngleAxis(angle,Vector3.Cross(Vector3.up,f.dir)))*pose;
                pose.m03=root.x;
                pose.m13=root.y;
                pose.m23=root.z;
                // Flatten into the cleared site before the new work takes its place.
                pose.m10*=1-sink; pose.m11*=1-sink; pose.m12*=1-sink;
                pose.m13-=sink*.2f;
                var kind=f.kind;
                if (kind.Falling==0) kind.FallBounds=bounds;
                else kind.FallBounds.Encapsulate(bounds);
                // Each transient replaces a removed pose, so the original capacity suffices.
                kind.Visible[kind.Count+kind.Falling++]=pose;
            }
        }

        // Only nearby, visible disturbances reach the plant pass. The wave
        // travels from its source and rebounds once, on the field clock.
        readonly List<(Vector2 point,float born,float radius)> gusts=new(16);
        internal void Stir(Vector2 point,float born,float radius) => gusts.Add((point,born,radius));

        internal static Vector2 Deflection(Vector2 delta,float age,float radius)
        {
            float sq=delta.sqrMagnitude;
            if (sq>=radius*radius || sq<.0001f) return default;
            float distance=Mathf.Sqrt(sq);
            float t=age-.046f*distance;
            if (t<=0 || t>=.56f) return default;
            float wave=FieldView.Stroke(t,0,.08f,.11f,.35f)-.22f*FieldView.Stroke(t,.29f,.39f,.4f,.56f);
            return delta*(wave*(1-distance/radius)/distance);
        }

        // Comb the vertical axis about the root without stretching the stem.
        // Only the height left upright catches wind and passing gusts.
        void BendGrass(ref Matrix4x4 pose,float phase)
        {
            var bend=Traffic.GrassPressure(new Vector2(pose.m03,pose.m23),phase);
            if (bend.Pressure<=0) return;
            float up=1-.86f*bend.Pressure;
            float reach=pose.m11*Mathf.Sqrt(1-up*up);
            var lay=bend.Lay*reach;
            pose.m01+=lay.x;
            pose.m21+=lay.y;
            pose.m11*=up;
        }

        internal static float ShadowCoverage(float size) =>
            1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(30,38,size));

        public void Render(Camera camera,float phase,float tick,Skirmish game,bool covered)
        {
            var gustMin=Vector2.positiveInfinity;
            var gustMax=Vector2.negativeInfinity;
            for (int i=gusts.Count-1;i>=0;--i)
            {
                var gust=gusts[i];
                if (tick<gust.born || (tick-gust.born)*Skirmish.Step>=.56f+.046f*gust.radius)
                {
                    gusts.RemoveAt(i);
                    continue;
                }
                var reach=Vector2.one*gust.radius;
                gustMin=Vector2.Min(gustMin,gust.point-reach);
                gustMax=Vector2.Max(gustMax,gust.point+reach);
            }
            AnimateScenery(phase);
            long rebuilt=Timings.Now;
            while (renderedClearings<field.Cleared.Count)
                RemoveScenery(renderedClearings++,tick,game.Viewer);
            ApplyCrownChanges();
            if (field.ViewedCraters!=game.ObservedCraters)
            {
                if (field.ViewedCraters is { } old)
                    foreach (var hole in old.Holes) Mark(hole.At,hole.At,reach:hole.Radius+1);
                field.ViewedCraters=game.ObservedCraters;
                renderedHoles=0;
            }
            FitCuts();
            Rebuild(camera,game);
            rebuilt=Timings.Lap(Timings.Part.Earthworks,rebuilt);
            Trenches.Update(camera);
            Timings.Lap(Timings.Part.Trenches,rebuilt);
            if (covered) return;
            float size=camera.orthographicSize, detail=size/DrawDistance;
            bool distant=size*2>=camera.pixelHeight*(distantGround ? .26f : .30f);
            if (distant!=distantGround)
            {
                distantGround=distant;
                foreach (var tile in tiles.Values)
                    if (tile.Survey) tile.Survey.forceMeshLod=(short)(distant ? 1 : 0);
            }
            UpdateVisibility(camera,size,detail);
            if (falls.Count!=0) CollectFalls(detail,tick);
            var settings = new RenderParams(paint) { receiveShadows = true, camera = camera };
            float coverage=ShadowCoverage(size);
            if (coverage>0 && coverage<1)
            {
                // Scale the world grid to the shadow map once per draw group, independent of zoom.
                var pipeline=UniversalRenderPipeline.asset;
                float cells=pipeline.mainLightShadowmapResolution/Mathf.Max(1,2*pipeline.shadowDistance);
                shadowFade.SetVector(SceneryShadow,new Vector4(coverage,cells,0,0));
                settings.matProps=shadowFade;
            }
            // Terrain chunks include a generous tree-shadow margin. At close
            // zoom most ground cover in those chunks is outside the lens.
            var horizontal=plantView.eye.GetRow(0);
            var vertical=plantView.eye.GetRow(1);
            var wind=WindPhase(phase);
            float right=plantView.width+2,top=size+2;
            float grassHeight=1-.96f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(21,GrassLimit,detail));
            float brushScale=1-.96f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(56,BrushLimit,detail));
            float treeLevel=TreeLevel(detail);
            foreach (var kind in kinds.Values)
            {
                int total=kind.Count+kind.Falling;
                if (total==0) continue;
                settings.material = kind.Material;
                var bounds=kind.Bounds;
                if (kind.Falling>0)
                {
                    if (kind.Count==0) bounds=kind.FallBounds;
                    else bounds.Encapsulate(kind.FallBounds);
                    kind.Falling=0;
                }
                settings.worldBounds = bounds;
                settings.shadowCastingMode = kind.Grass || coverage<=0 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (kind.Tree)
                {
                    DrawTrees(settings,kind,total,treeLevel,phase);
                    continue;
                }
                var mesh = kind.Far && detail >= FarPlants ? kind.Far : kind.Mesh;
                if (!kind.Grass && !kind.Brush)
                {
                    DrawInstances(settings,mesh,kind.Visible,total);
                    continue;
                }
                if (Foliage<=0) continue;
                // Shear the vertical axis only. Roots stay planted and cached
                // transforms never accumulate drift. Gusts travel down-valley.
                float flex=kind.Grass ? .32f : .085f;
                bool scaleBrush=kind.Brush && brushScale<1;
                int count=0;
                for (int i=0;i<total;i++)
                {
                    ref readonly var rootPose=ref kind.Visible[i];
                    if (Foliage<1 && Mathf.Repeat(rootPose.m03*7+rootPose.m23*13,1)>=Foliage) continue;
                    if (kind.Grass && (Mathf.Abs(ProjectRoot(horizontal,rootPose))>right ||
                        Mathf.Abs(ProjectRoot(vertical,rootPose))>top)) continue;
                    // Keep the roots in the survey so a different seat cannot inherit this view.
                    if (renderedHoles>0 && i<kind.Count &&
                        field.ViewedCraters.Weight(new Vector2(rootPose.m03,rootPose.m23))>.13f) continue;
                    var pose=rootPose;
                    if (kind.Grass)
                    {
                        pose.m11*=grassHeight;
                        if (i<kind.Count && Traffic!=null) BendGrass(ref pose,phase);
                    }
                    else if (scaleBrush)
                    {
                        pose.m00*=brushScale; pose.m01*=brushScale; pose.m02*=brushScale;
                        pose.m10*=brushScale; pose.m11*=brushScale; pose.m12*=brushScale;
                        pose.m20*=brushScale; pose.m21*=brushScale; pose.m22*=brushScale;
                    }
                    float gust=Gust(wind,pose.m03,pose.m23);
                    pose.m01+=pose.m11*flex*gust;
                    pose.m21+=pose.m11*flex*.36f*gust;
                    if (pose.m03>=gustMin.x && pose.m03<=gustMax.x && pose.m23>=gustMin.y && pose.m23<=gustMax.y)
                    {
                        var root=new Vector2(pose.m03,pose.m23);
                        Vector2 bend=default;
                        foreach (var pulse in gusts)
                            bend+=Deflection(root-pulse.point,(tick-pulse.born)*Skirmish.Step,pulse.radius);
                        bend=Vector2.ClampMagnitude(bend,1)*(kind.Grass ? .88f : .23f);
                        pose.m01+=pose.m11*bend.x;
                        pose.m21+=pose.m11*bend.y;
                        pose.m11*=1-.55f*bend.sqrMagnitude;
                    }
                    windBatch[count++]=pose;
                    if (count==windBatch.Length)
                    {
                        Graphics.RenderMeshInstanced(settings,mesh,0,windBatch,count);
                        count=0;
                    }
                }
                if (count!=0) Graphics.RenderMeshInstanced(settings,mesh,0,windBatch,count);
            }
        }

        void AnimateScenery(float phase)
        {
            bool newTime=phase!=sceneryTime;
            if (sunlight)
            {
                // Turn the cloud projection about the valley centre. Integrate
                // only this frame's wind, so a new sun angle cannot rotate
                // several minutes of accumulated displacement across the map.
                var center=new Vector3(field.Width*.5f,0,field.Height*.5f);
                var light=sun.transform;
                if (newTime)
                    cloudOffset+=(Vector2)light.InverseTransformDirection(Breeze)*(phase-(sceneryTime??0));
                sunlight.lightCookieOffset=(Vector2)light.InverseTransformPoint(center)+cloudOffset;
            }
            // Reflected cloud layer follows the same wind and pause clock as the sun cookie.
            Shader.SetGlobalVector(GlassDrift,new Vector4(Breeze.x,Breeze.z,0,0)*phase);
            // Local scenery follows the field clock. Lighting can change during pause.
            if (!newTime) return;
            sceneryTime=phase;
            turf.SetFloat(FieldTime,phase);
        }

        internal static void DrawInstances(in RenderParams settings,Mesh mesh,Matrix4x4[] poses,int total)
        {
            for (int start=0;start<total;start+=BatchSize)
                Graphics.RenderMeshInstanced(settings,mesh,0,poses,Mathf.Min(BatchSize,total-start),start);
        }

        void DrawTrees(in RenderParams settings, Kind kind,int total,float level,float phase)
        {
            var middle=kind.Far ? kind.Far : kind.Mesh;
            var crown=kind.Crown ? kind.Crown : middle;
            if (level>=2)
            {
                // Sway is subpixel here. Submit cached transforms directly.
                DrawInstances(settings,crown,kind.Visible,total);
                return;
            }
            var near=level<1 ? kind.Mesh : middle;
            var far=level<1 ? middle : crown;
            for (int start=0;start<total;start+=windBatch.Length)
            {
                int count=Mathf.Min(windBatch.Length,total-start);
                int split=TreeBatch(kind.Visible,start,count,windBatch,level,phase);
                if (split>0) Graphics.RenderMeshInstanced(settings,near,0,windBatch,split);
                if (split<count) Graphics.RenderMeshInstanced(settings,far,0,windBatch,count-split,split);
            }
        }

        // Fill opposite ends of the scratch buffer. A tree is submitted
        // exactly once, including while it falls or changes level.
        internal static int TreeBatch(Matrix4x4[] poses,int start,int count,Matrix4x4[] output,float level,float phase)
        {
            float blend=level<1 ? level : level-1;
            float flex=.017f*Mathf.Min(1,2-level);
            var wind=WindPhase(phase);
            int a=0,b=count;
            for (int i=start;i<start+count;i++)
            {
                var pose=poses[i];
                float sway=pose.m11*flex*Gust(wind,pose.m03,pose.m23);
                pose.m01+=sway;
                pose.m21+=sway*.36f;
                if (blend>0 && TreePhase(pose.m03,pose.m23)<blend) output[--b]=pose;
                else output[a++]=pose;
            }
            return a;
        }

        static Vector2 WindPhase(float phase) => new(phase*1.36f,phase*3.1f);
        internal static float Gust(float phase,float x,float z) => Gust(WindPhase(phase),x,z);
        static float Gust(Vector2 wind,float x,float z) =>
            .42f+.38f*Mathf.Sin(wind.x-x*.23f-z*.09f)+.2f*Mathf.Sin(wind.y-x*.47f+z*.38f);

        static float ProjectRoot(in Vector4 row,in Matrix4x4 pose) =>
            row.x*pose.m03+row.y*pose.m13+row.z*pose.m23+row.w;

        // A stationary lens keeps both the patch set and the close tree cutaway.
        // Clearing scenery or cutting grass invalidates plantMask even while parked.
        void UpdateVisibility(Camera camera,float size,float detail)
        {
            var view=(camera.worldToCameraMatrix,camera.projectionMatrix,size,size*camera.aspect);
            int mask=(size<Cutaway ? 1 : 0) | (detail<=GrassLimit ? 2 : 0) | (detail<=BrushLimit ? 4 : 0);
            bool moved=!plantView.Equals(view);
            if (!moved && mask==plantMask) return;
            plantMask=mask;
            bool cutaway=moved && (size<Cutaway || plantView.size<Cutaway);
            if (moved)
            {
                plantView=view;
                GeometryUtility.CalculateFrustumPlanes(camera,planes);
                UpdatePatches();
            }
            bool collect=false;
            foreach (var kind in kinds.Values)
            {
                bool inRange=kind.InRange(detail);
                kind.Dirty=inRange && (kind.Dirty || !kind.InRange(plantDetail) || kind.Tree && cutaway);
                if (!inRange || kind.Dirty) kind.Count=0;
                collect|=kind.Dirty;
            }
            plantDetail=detail;
            if (collect) Collect();
        }

        void UpdatePatches()
        {
            bool membershipChanged=false;
            foreach (var block in plantBlocks.Values)
            {
                bool overlaps=GeometryUtility.TestPlanesAABB(planes,block.Bounds);
                // Visit a departing block once to retire its visible patches.
                if (!overlaps && !block.InFrame) continue;
                block.InFrame=overlaps;
                foreach (int index in block.Patches)
                {
                    var groups=patches[index];
                    var patch=groups[0];
                    bool visible=overlaps && GeometryUtility.TestPlanesAABB(planes,patch.Bounds);
                    if (visible==patch.InFrame) continue;
                    patch.InFrame=visible;
                    visibleBits[index/32]^=1u<<(index%32);
                    membershipChanged=true;
                    foreach (var batch in groups) batch.Kind.Dirty=true;
                }
            }
            if (!membershipChanged) return;
            // Spatial neighbours need not be adjacent in the original draw order.
            visiblePatches.Clear();
            for (int word=0;word<visibleBits.Length;word++)
            {
                uint bits=visibleBits[word];
                for (int i=word*32;bits!=0;i++,bits>>=1)
                    if ((bits&1)!=0) visiblePatches.Add(patches[i]);
            }
        }

        void Collect()
        {
            float size=plantView.size;
            var horizontal=plantView.eye.GetRow(0);
            var vertical=plantView.eye.GetRow(1);
            // Ease the inspection cutaway closed in world metres. Scenery
            // quality must not change which trunks hide a selected unit.
            float opening=4.1f*Mathf.SmoothStep(1,0,Mathf.InverseLerp(9,Cutaway,size));
            foreach (var groups in visiblePatches)
            {
                foreach (var batch in groups)
                {
                    var kind = batch.Kind;
                    if (!kind.Dirty) continue;
                    if (kind.Count == 0) kind.Bounds = batch.Bounds;
                    else kind.Bounds.Encapsulate(batch.Bounds);
                    if (!kind.Tree || opening<=0)
                    {
                        batch.Poses.CopyTo(kind.Visible,kind.Count);
                        kind.Count+=batch.Poses.Count;
                        continue;
                    }
                    foreach (var pose in batch.Poses)
                    {
                        if (Mathf.Abs(ProjectRoot(horizontal,pose))<opening)
                        {
                            float y=ProjectRoot(vertical,pose);
                            if (y<1.4f && y>-12) continue;
                        }
                        kind.Visible[kind.Count++]=pose;
                    }
                }
            }
            foreach (var kind in kinds.Values) kind.Dirty=false;
        }

        public void Dispose()
        {
            Shader.SetGlobalVector("_Vale",Vector4.zero);
            if (sun && sun.cookie==cloudCover) sun.cookie=null;
            if (cloudCover) Object.Destroy(cloudCover);
            if (clearedCrowns) Object.Destroy(clearedCrowns);
            Trenches.Dispose();
            Object.Destroy(turf);
            foreach (var patch in tiles.Values) if (patch.Mesh) Object.Destroy(patch.Mesh);
        }
    }
}
