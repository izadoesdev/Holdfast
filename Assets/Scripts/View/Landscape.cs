using System.Collections.Generic;
using System.Linq;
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
            // The clear colour meets the river and terrain at the map edge.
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
        internal readonly SnowSurface Snow;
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
        Mesh cables;
        Material cablePaint;
        readonly Material water;
        Material greenhouseGlass;
        readonly Light sun;
        readonly UniversalAdditionalLightData sunlight;
        readonly Texture2D cloudCover;
        Vector2 cloudOffset;
        float? sceneryTime;
        static readonly int RiverTime = Shader.PropertyToID("_RiverTime");
        static readonly int GlassDrift = Shader.PropertyToID("_SiltlineGlassDrift");
        static readonly int FieldTime = Shader.PropertyToID("_FieldTime");
        static readonly int PowderWeight = Shader.PropertyToID("_PowderWeight");
        static readonly int ContactWeight = Shader.PropertyToID("_ContactWeight");
        static readonly Vector4 cutBlend=new(.045f,.46f,0,0);
        static readonly int NorthWake = Shader.PropertyToID("_NorthWake");
        static readonly int SouthWake = Shader.PropertyToID("_SouthWake");
        static readonly int OuterRipple = Shader.PropertyToID("_OuterRipple");
        static readonly int InnerRipple = Shader.PropertyToID("_InnerRipple");
        readonly List<(Transform rotor,Quaternion bearing)> mills = new List<(Transform,Quaternion)>();
        readonly Transform outerSwan, innerSwan;
        readonly Transform northBoat, southBoat;
        readonly Mesh channel;
        int renderedCuts, renderedClearings;
        Texture2D clearedCrowns;
        bool crownsChanged;
        internal const int BatchSize=511;
        readonly Matrix4x4[] windBatch = new Matrix4x4[BatchSize];
        (float size,float pixels,bool showPrints) snowView;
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

        // Every visible patch of one plant or prop goes out in a single
        // instanced draw per frame, instead of one draw per patch.
        internal sealed class Kind
        {
            public readonly Mesh Mesh, Far, Crown;
            public readonly Material Material;
            public readonly bool Grass, Tree, Brush, Floating;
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
                Floating=species=="Skiff";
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
            if (map.Layout.Winter)
            {
                PackSnow();
                Snow=new SnowSurface(map);
            }
            parent = root;
            Shader.SetGlobalFloat("_Frostmill",map.Layout.Winter?1:0);
            paint = company;
            turf = new Material(Resources.Load<Material>("Field/Meadow"));
            turf.SetVector("_CutBlend",cutBlend);
            if (!map.Layout.HasRiver) turf.SetFloat("_Uplands",1);
            if (map.Layout.Id==District.RedSalt) turf.SetFloat("_Desert",1);
            if (map.Layout.Winter)
                turf.SetTexture("_Canopy",Resources.Load<Texture2D>(map.Layout.Id==District.WhiteBasin
                    ? "Field/BasinCover" : "Field/SnowCover"));
            if (map.Layout.SurveyClearedTrees!=null)
            {
                foreach (var tree in map.Layout.SurveyClearedTrees) ClearCrown(tree);
                ApplyCrownChanges();
            }
            if (map.Layout.Id is District.DryHollow or District.RedSalt)
            {
                string atlas=map.Layout.Id==District.RedSalt ? "Field/RedSalt" : "Field/Hollow";
                turf.SetTexture("_BaseMap",Resources.Load<Texture2D>(atlas+"Ground"));
                turf.SetTexture("_Cover",Resources.Load<Texture2D>(atlas+"Cover"));
                turf.SetTexture("_Canopy",Resources.Load<Texture2D>(atlas+"Canopy"));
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
            if (map.Layout.HasRiver)
            {
                water = new Material(Resources.Load<Shader>("Field/Current"));
                water.mainTexture=turf.GetTexture("_Grit");
                channel=RiverMesh(field);
                MeshObject(channel,water,"River",root).GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
            }
            if (map.Layout.Id==District.Frostmill || System.Array.Exists(field.Layout.props,p=>p.model=="Landing"))
            {
                var boat=Shape("Landing","_Launch");
                var finish=boat.GetComponent<MeshRenderer>().sharedMaterial;
                northBoat=MeshObject(boat.sharedMesh,finish,"North river launch",root);
                southBoat=MeshObject(boat.sharedMesh,finish,"South river launch",root);
                var swan=Shape("Landmark","_Swan");
                var feathers=swan.GetComponent<MeshRenderer>().sharedMaterial;
                outerSwan=MeshObject(swan.sharedMesh,feathers,"Alder swan",root);
                innerSwan=MeshObject(swan.sharedMesh,feathers,"Alder swan",root);
            }
            Trenches = new Trenchworks(map,root);
        }

        // Bound work between loading frames, even when the district grows.
        internal IEnumerable<string> Build()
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
                var mesh=patch.Mesh=new Mesh { name = $"Land {key.x}/{key.y}" };
                if (patch.Pending || field.Size.Inside((Vector2)key*Size)) Fill(patch,patch.Pending);
                else Border(field,key,mesh,vertices);
                patch.Pending=false;
                var tile = MeshObject(mesh, turf, mesh.name, parent);
                var renderer=tile.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                Snow?.Register(key,renderer);
                if (clock.ElapsedMilliseconds>=9)
                {
                    yield return "Surveying the valley";
                    clock.Restart();
                }
            }

            changed.Clear();
            var line = new List<Vector3>();
            Vector3 previous = Vector3.zero;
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
                Vector3 at = p.Point.World(planted ? RootHeight(field,p.Point) : p.model=="Landing" ? 0 : field.Natural(p.Point));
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
                if (species=="Tuft" && field.Shore(p.Point)<.75f) scale.y*=2.65f;
                batch.Poses.Add(Matrix4x4.TRS(at,rotation,scale));
                ++kind.Count;
                if (species=="Glasshouse")
                {
                    if (!greenhouseGlass) greenhouseGlass=new Material(Resources.Load<Shader>("Field/Hothouse"));
                    var panes=MeshObject(Shape("Landmark","_Panes").sharedMesh,greenhouseGlass,"Greenhouse panes",parent);
                    panes.SetPositionAndRotation(at,rotation);
                    panes.localScale=scale;
                    panes.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
                }
                if (species=="Landmark")
                {
                    var rotor=MeshObject(Shape("Landmark","_Sails").sharedMesh,kind.Material,"Mill sails",parent);
                    rotor.position=at+rotation*new Vector3(0,7.93f,-3.16f)*p.size;
                    rotor.localScale=scale;
                    mills.Add((rotor,rotation));
                }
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

        internal static Mesh RiverMesh(Battlefield field)
        {
            const int apron=ApronRows*Size, columns=25;
            int rows=field.Height+2*apron+1;
            var positions=new Vector3[rows*columns];
            var flow=new Vector4[rows*columns];
            for (int i=0;i<rows;++i)
            {
                int z=i-apron;
                int row=Mathf.Clamp(z,0,field.Height);
                float x=field.Layout.middle[row], width=field.Layout.halfWidth[row];
                // The current runs towards smaller z. Turbulence starts just
                // upstream of the deck, then trails past the second pier.
                float wake=0;
                foreach (int crossing in field.Layout.bridges)
                {
                    float downstream=crossing-z;
                    float fade=Mathf.InverseLerp(3,downstream<0 ? 5 : 11,Mathf.Abs(downstream));
                    wake=Mathf.Max(wake,Mathf.SmoothStep(1,0,fade));
                }
                for(int c=0;c<columns;c++)
                {
                    int k=i*columns+c;
                    float across=(2f*c/(columns-1)-1)*(width+1.28f);
                    positions[k]=new Vector3(x+across,0,z);
                    // Keep depth in metres, independent of the ripple distortion.
                    float depth=Mathf.Max(0,-field.Bed(new Vector2(x+across,row)));
                    float u=across+.17f*Mathf.Sin(z*.63f+across*.81f);
                    flow[k]=new Vector4(u,depth,wake,across);
                }
            }
            var mesh=new Mesh { name="River channel", vertices=positions, triangles=Triangles(columns-1,rows-1) };
            mesh.SetUVs(0,flow);
            return mesh;
        }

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

        static Transform MeshObject(Mesh mesh, Material mat, string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(parent, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return obj.transform;
        }

        // Roads are baked from the district splines. Stamp only the paths
        // that depend on camp and door positions onto the metre grid.
        Color32[] winterWear;
        int WearStride => field.Width+1;
        void PackSnow()
        {
            winterWear=new Color32[WearStride*(field.Height+1)];
            // Compacted snow under both camps, with paired wheel tracks
            // turning in from the freight spur and a footpath to the stores.
            foreach (int side in new[]{1,-1})
            {
                var yard=side>0 ? field.Layout.home : field.Size.Mirror(field.Layout.home);
                float approach=yard.y<field.Height*.5f ? -1 : 1;
                for (int z=-10;z<=10;z++)
                for (int x=-12;x<=12;x++)
                {
                    float distance=new Vector2(x*.85f,z).magnitude;
                    float wear=Mathf.InverseLerp(10,5,distance+.7f*Mathf.Sin(x*.93f+z*.62f));
                    winterWear[((int)yard.y+z)*WearStride+(int)yard.x+x].a=(byte)(wear*143);
                }
                for (int k=0;k<=48;k++)
                {
                    float t=k/48f;
                    float turn=t*Mathf.PI*.5f;
                    for (int wheel=-1;wheel<=1;wheel+=2)
                    {
                        float r=6+wheel*.96f;
                        Wear(yard+new Vector2(-side*(4+r*Mathf.Cos(turn)),approach*(13-r*Mathf.Sin(turn))));
                    }
                    Wear(yard+new Vector2(-8+11*t,2-10*t));
                }
            }
            if (field.Layout.Id==District.Frostmill)
            {
                // The station survey adds these streets after the district
                // bake. Blend their ploughed edges into the spline network.
                foreach (var street in Vale.Streets)
                for (int z=street.yMin;z<=street.yMax;z++)
                for (int x=street.xMin;x<=street.xMax;x++)
                {
                    bool edge=x==street.xMin || x==street.xMax || z==street.yMin || z==street.yMax;
                    ref var wear=ref winterWear[z*WearStride+x];
                    wear.b=(byte)Mathf.Max(wear.b,edge ? 101 : 192);
                }
                // Forklift lanes between the log deck and lumber, and the
                // lorry's curved approach from the market road. Visual only.
                for (int side=-1;side<=1;side+=2)
                {
                    for (int i=0;i<48;i++)
                    {
                        float t=i/47f;
                        Wear(new Vector2(97+14*t,173.65f+side*.81f+.35f*Mathf.Sin(4*t)));
                        Wear(new Vector2(111+17*t,176.5f+side*.92f+1.2f*Mathf.Sin(3.14f*t)));
                        // Store doors to the riverside road, turning around the
                        // warehouse corners rather than crossing its footprint.
                        float bend=t*Mathf.PI*.5f;
                        Wear(Vale.BondStore+new Vector2(4*(1-Mathf.Cos(bend)),
                             side*(3.8f+2.7f*Mathf.Sin(bend))));
                        Wear(Vale.BondStore+new Vector2(-4*t,side*(3.8f+.91f*Mathf.Sin(t*Mathf.PI))));
                    }
                }
            }
            foreach (var house in field.Structures)
            {
                var door=house.Door;
                float best=12*12;
                var end=door;
                for (int j=-12;j<=12;j++)
                for (int i=-12;i<=12;i++)
                {
                    var p=door+new Vector2(i,j);
                    if (i*i+j*j>=best || !field.OnRoad(p) ||
                        !field.Routes.OpenSegment(door,p,Travel.Foot)) continue;
                    best=i*i+j*j;
                    end=p;
                }
                if (end==door) continue;
                int steps=Mathf.CeilToInt(Mathf.Sqrt(best)*2);
                for (int k=0;k<=steps;k++) Wear(Vector2.Lerp(door,end,(float)k/steps));
            }
            void Wear(Vector2 p)
            {
                int left=(int)p.x,bottom=(int)p.y;
                for (int z=bottom;z<=bottom+1;z++)
                for (int x=left;x<=left+1;x++)
                {
                    int index=z*WearStride+x;
                    int wear=Mathf.RoundToInt(255*Mathf.Clamp01(1.25f-Vector2.Distance(p,new Vector2(x,z))));
                    winterWear[index].a=(byte)Mathf.Max(winterWear[index].a,wear);
                }
            }
        }

        // Scenery sits on one of the two survey triangles, even when a nearby
        // cut subdivides it. The bilinear bed can leave roots hanging on ridges.
        internal static float RootHeight(Battlefield field,Vector2 p,float offset=0) =>
            field.Bridge(p) ? Battlefield.DeckHeight+offset : SurveyHeight(field,p)+ProfileOffset(field,p,offset);

        // Barycentric coordinates on the same descending diagonal as Triangles.
        static (Vector2 a,Vector2 b,Vector2 c,Vector3 weights) Face(Vector2 p,int scale)
        {
            p*=scale;
            Vector2 corner=Vector2Int.FloorToInt(p);
            var f=p-corner;
            float step=1f/scale;
            if (f.x+f.y>1)
            {
                corner+=Vector2.one;
                f=Vector2.one-f;
                step=-step;
            }
            corner/=scale;
            return (corner,corner+Vector2.right*step,corner+Vector2.up*step,new Vector3(1-f.x-f.y,f.x,f.y));
        }

        static float SurveyHeight(Battlefield field,Vector2 p)
        {
            if (p.x==(int)p.x || p.y==(int)p.y) return field.Bed(p);
            var (a,b,c,w)=Face(p,1);
            return w.x*field.Bed(a)+w.y*field.Bed(b)+w.z*field.Bed(c);
        }

        // Keep Y at one so a bank's own profile can be added before normalization.
        internal static Vector3 BedNormal(Battlefield field,Vector2 p) =>
            new Vector3(field.Bed(p-Vector2.right)-field.Bed(p+Vector2.right),2,
                field.Bed(p-Vector2.up)-field.Bed(p+Vector2.up))*.5f;

        // Beyond the clamped survey, only the first metre still carries the rim's slope.
        static readonly int[] lowEdge={0,Size-1,Size}, highEdge={0,1,Size}, profile=Enumerable.Range(0,Size+1).ToArray();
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
            UploadGround(patch.Mesh,vertices,fine);
        }

        internal static void UploadGround(Mesh mesh,GroundVertex[] vertices,bool fine)
        {
            int side=(fine ? Edges : Size)+1;
            UploadGround(mesh,vertices,side*side,fine ? fineTriangles : naturalTriangles);
        }

        static void UploadGround(Mesh mesh,GroundVertex[] vertices,int count,int[] triangles)
        {
            mesh.Clear();
            mesh.SetVertexBufferParams(count,groundLayout);
            mesh.SetVertexBufferData(vertices,0,0,count,0,MeshUpdateFlags.DontRecalculateBounds);
            mesh.SetTriangles(triangles,0,false);
            // The raw vertex upload leaves zero bounds even with valid indices.
            // Without explicit bounds Unity culls the entire tile.
            mesh.RecalculateBounds();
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
                    float weight=field.CutWeight(p);
                    float depth=Battlefield.Deformation(weight);
                    float y=SurveyHeight(field,p)+depth;
                    if (depth<0) y=Mathf.Lerp(y,field.Bed(p)+depth,depth/FloorDrop);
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
                    if (field.CutWeight(p-Vector2.right*.5f)==0 && field.CutWeight(p+Vector2.right*.5f)==0 &&
                        field.CutWeight(p-Vector2.up*.5f)==0 && field.CutWeight(p+Vector2.up*.5f)==0 &&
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
            var expected=plants.Values.Where(group=>GeometryUtility.TestPlanesAABB(planes,group[0].Bounds)).ToArray();
            if (!expected.SequenceEqual(visiblePatches) ||
                !expected.SequenceEqual(plants.Values.Where(group=>group[0].InFrame)))
                throw new System.InvalidOperationException("Scenery patches disagree with the camera or draw order");
            var visible=expected.SelectMany(group=>group)
                .Where(batch=>batch.Kind.InRange(plantDetail)).ToLookup(batch=>batch.Kind);
            foreach (var kind in kinds.Values)
            {
                if (kind.Tree && plantView.size<Cutaway) continue;
                if (!visible[kind].SelectMany(batch=>batch.Poses).SequenceEqual(kind.Visible.Take(kind.Count)))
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
                vertex.Mask = winterWear!=null && p.x>=0 && p.x<=field.Width && p.y>=0 && p.y<=field.Height
                    ? winterWear[(int)p.y*WearStride+(int)p.x] : default;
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
                point.Mask=winterWear==null ? default : Color32.Lerp(a.Mask,b.Mask,.5f);
            }
        }

        static readonly float FloorDrop=Battlefield.Deformation(Battlefield.TrenchFloor);
        static byte SoilMask(float weight) => (byte)(Mathf.Clamp01(weight*.88f)*255+.5f);

        // Use the same encoded corner colours that the snow shader interpolates.
        internal static bool BareSoil(Battlefield field,Vector2 p)
        {
            var (a,b,c,w)=Face(p,2);
            return w.x*SoilMask(field.CutWeight(a))+w.y*SoilMask(field.CutWeight(b))+
                w.z*SoilMask(field.CutWeight(c))>=cutBlend.y*255;
        }

        // The ground mesh interpolates displaced heights. Applying the nonlinear
        // brush to an interpolated weight can bury a whole tread on the slope.
        internal static float DugHeight(Battlefield field,Vector2 p)
        {
            var (a,b,c,w)=Face(p,2);
            return w.x*Height(a)+w.y*Height(b)+w.z*Height(c);

            float Height(Vector2 at) => SurveyHeight(field,at)+ProfileOffset(field,at,Battlefield.Deformation(field.CutWeight(at)));
        }

        static float ProfileOffset(Battlefield field,Vector2 p,float depth)
        {
            // Start on the survey face and meet the boards at full depth.
            // The survey and the bilinear bed already agree on metre edges.
            if (depth<0 && p.x!=(int)p.x && p.y!=(int)p.y)
                depth+=(field.Bed(p)-SurveyHeight(field,p))*Mathf.Min(1,depth/FloorDrop);
            return depth;
        }

        void Excavate(Vector2 start,int x0,int z0,int x1,int z1)
        {
            const int side=Edges+1;
            int span=x1-x0+3;
            for (int z=z0-1;z<=z1+1;z++)
            for (int x=x0-1;x<=x1+1;x++)
            {
                var p=start+new Vector2(x,z)*.5f;
                float weight=field.CutWeight(p);
                float depth=ProfileOffset(field,p,Battlefield.Deformation(weight));
                heights[(z-z0+1)*span+x-x0+1]=depth;
                if (weight==0 || x<x0 || x>x1 || z<z0 || z>z1) continue;
                ref var vertex=ref vertices[z*side+x];
                vertex.Mask.r=SoilMask(weight);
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
        internal const float CutReach = 3.25f;

        // Use the same footprint for the survey and the actual cut, including its normal halo.
        void Mark(Vector2 a,Vector2 b,bool survey=false)
        {
            var low=Vector2.Min(a,b)-Vector2.one*CutReach;
            var high=Vector2.Max(a,b)+Vector2.one*CutReach;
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
            if (changed.Count==0 && game.Company.Works.Count==0 && game.Rival.Works.Count==0) return;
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
            Prepare(game.Company);
            Prepare(game.Rival);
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
                    if (work.Type==Works.Trench && work.WorkingAt(game.Ticks)>0)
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
            while (renderedCuts < field.Cuts.Count)
            {
                var (a,b) = field.Cuts[renderedCuts++];
                Mark(a,b);
                Trenches.Add(a,b);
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
                    if (item.side!=-viewer && tick-item.tick<42 && falls.Count<64 &&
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
            // snow_cover stamps a two-metre radius at unit scale. Rounding
            // that radius out to whole cells erases neighbouring firs too.
            float radius=field.Layout.Winter ? 2*prop.size :
                Mathf.CeilToInt(prop.size*(prop.variety=="Willow" ? 3.4f : 2.8f));
            int r=Mathf.CeilToInt(radius);
            for (int z=Mathf.Max(0,(int)at.y-r);z<=Mathf.Min(field.Height-1,(int)at.y+r);z++)
            for (int x=Mathf.Max(0,(int)at.x-r);x<=Mathf.Min(field.Width-1,(int)at.x+r);x++)
                if ((new Vector2(x+.5f,z+.5f)-at).sqrMagnitude<=radius*radius) cleared[z*field.Width+x]=255;
            crownsChanged=true;
        }

        void ApplyCrownChanges()
        {
            if (!crownsChanged) return;
            clearedCrowns.Apply(false,false);
            crownsChanged=false;
        }

        // Each launch stays in one reach. Smooth the turns at the ends of the
        // run and derive the bow and wake from the same local channel tangent.
        void Sail(Transform boat,int wake,float time,float center,float radius,float angle)
        {
            float c=Mathf.Cos(angle),s=Mathf.Sin(angle);
            float z=center+radius*s;
            var bank=field.Layout.middle;
            int row=(int)z;
            float drift=field.Layout.LaunchDrift(z);
            float x=Mathf.Lerp(bank[row],bank[row+1],z-row)+drift*c;
            float slope=Mathf.Lerp(bank[row+1]-bank[row-1],bank[row+2]-bank[row],z-row)*.5f;
            if (field.Layout.Id==District.Frostmill)
                slope+=c*(field.Layout.LaunchDrift(z+.5f)-field.Layout.LaunchDrift(z-.5f));
            var heading=new Vector3(slope*radius*c-drift*s,0,radius*c).normalized;
            boat.SetPositionAndRotation(new Vector3(x,.038f*Mathf.Sin(time*2.45f+z),z),
                Quaternion.LookRotation(heading)*Quaternion.Euler(1.15f*Mathf.Sin(time*2),0,2.15f*Mathf.Sin(time*1.72f+z)));
            float strength=Mathf.SmoothStep(.09f,1,Mathf.Abs(c));
            water.SetVector(wake,new Vector4(x,z,heading.x*strength,heading.z*strength));
        }

        // Nested paths keep the pair apart even as they round the bend.
        void Swim(Transform bird,int ripple,float angle,float radius)
        {
            float s=Mathf.Sin(angle), c=Mathf.Cos(angle);
            float z=226+radius*s;
            var bank=field.Layout.middle;
            int row=(int)z;
            float x=Mathf.Lerp(bank[row],bank[row+1],z-row)+radius*.38f*c;
            float slope=(bank[row+1]-bank[row-1])*.5f;
            var dir=new Vector3(slope*c-.38f*s,0,c).normalized;
            bird.SetPositionAndRotation(new Vector3(x,.022f*Mathf.Sin(angle*23),z),Quaternion.LookRotation(dir));
            water.SetVector(ripple,new Vector4(x,z,dir.x,dir.z));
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

        // The scans already contain fine shading. Fade their extra surface
        // tilt as a pixel grows from a grain of gravel to several centimetres.
        internal static float PowderRelief(float size,float pixelHeight)
        {
            float pixel=2*size/Mathf.Max(1,pixelHeight);
            return Mathf.SmoothStep(.55f,0,Mathf.InverseLerp(.008f,.075f,pixel));
        }

        public void Render(Camera camera,float phase,float tick,Skirmish game)
        {
            for (int i=gusts.Count-1;i>=0;--i)
            {
                var gust=gusts[i];
                if (tick<gust.born || (tick-gust.born)*Skirmish.Step>=.56f+.046f*gust.radius) gusts.RemoveAt(i);
            }
            AnimateScenery(phase);
            long rebuilt=Timings.Now;
            while (renderedClearings<field.Cleared.Count)
                RemoveScenery(renderedClearings++,tick,game.Viewer);
            ApplyCrownChanges();
            FitCuts();
            Rebuild(camera,game);
            rebuilt=Timings.Lap(Timings.Part.Earthworks,rebuilt);
            Trenches.Update(camera);
            Timings.Lap(Timings.Part.Trenches,rebuilt);
            float size=camera.orthographicSize, detail=size/DrawDistance;
            UpdateVisibility(camera,size,detail);
            if (Snow!=null)
            {
                // The ground is drawn at the pipeline's render scale, so each
                // drawn pixel covers more ground than a screen pixel.
                var pipeline=UniversalRenderPipeline.asset;
                float pixels=camera.pixelHeight*(pipeline?pipeline.renderScale:1);
                if (size!=snowView.size || pixels!=snowView.pixels)
                {
                    turf.SetFloat(PowderWeight,PowderRelief(size,pixels));
                    // Keep prints clear through four default wheel steps out
                    // from opening. Groove tilt softens sooner than colour.
                    float contact=Mathf.SmoothStep(0,1,Mathf.InverseLerp(52,44,size));
                    float groove=Mathf.SmoothStep(1,0,Mathf.InverseLerp(18,68,size));
                    turf.SetVector(ContactWeight,new Vector4(contact,groove,0,0));
                    snowView=(size,pixels,contact>0);
                }
                Snow.View(planes,snowView.showPrints);
            }
            if (falls.Count!=0) CollectFalls(detail,tick);
            var settings = new RenderParams(paint) { receiveShadows = true, camera = camera };
            // Terrain chunks include a generous tree-shadow margin. At close
            // zoom most ground cover in those chunks is outside the lens.
            var eye=plantView.eye;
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
                settings.shadowCastingMode = kind.Grass || size > 38 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (kind.Tree)
                {
                    DrawTrees(settings,kind,total,treeLevel,phase);
                    continue;
                }
                var mesh = kind.Far && detail >= FarPlants ? kind.Far : kind.Mesh;
                if (!kind.Grass && !kind.Brush && !kind.Floating)
                {
                    Graphics.RenderMeshInstanced(settings, mesh, 0, kind.Visible, total);
                    continue;
                }
                // Shear the vertical axis only. Roots stay planted and cached
                // transforms never accumulate drift. Gusts travel down-valley.
                float flex=kind.Grass ? .32f : .085f;
                int count=0;
                for (int i=0;i<total;i++)
                {
                    ref readonly var rootPose=ref kind.Visible[i];
                    if ((kind.Grass || kind.Brush) && Foliage<1 && Mathf.Repeat(rootPose.m03*7+rootPose.m23*13,1)>=Foliage) continue;
                    if (kind.Grass)
                    {
                        var at=eye.MultiplyPoint3x4(new Vector3(rootPose.m03,rootPose.m13,rootPose.m23));
                        if (Mathf.Abs(at.x)>right || Mathf.Abs(at.y)>top) continue;
                    }
                    var pose=rootPose;
                    if (kind.Grass)
                    {
                        pose.m11*=grassHeight;
                        if (i<kind.Count && Traffic!=null) BendGrass(ref pose,phase);
                    }
                    else if (kind.Brush && brushScale<1)
                    {
                        pose.m00*=brushScale; pose.m01*=brushScale; pose.m02*=brushScale;
                        pose.m10*=brushScale; pose.m11*=brushScale; pose.m12*=brushScale;
                        pose.m20*=brushScale; pose.m21*=brushScale; pose.m22*=brushScale;
                    }
                    if (kind.Floating)
                    {
                        float wave=phase*2.11f+pose.m23;
                        pose.m13=.045f*Mathf.Sin(wave);
                        pose*=Matrix4x4.Rotate(Quaternion.Euler(Mathf.Sin(wave*.7f),0,2.6f*Mathf.Cos(wave)));
                    }
                    else
                    {
                        float gust=Gust(phase,pose.m03,pose.m23);
                        pose.m01+=pose.m11*flex*gust;
                        pose.m21+=pose.m11*flex*.36f*gust;
                        if (gusts.Count!=0)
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
            if (field.Layout.Id==District.Frostmill)
            {
                Trenches.HarborTime(phase);
                Trenches.LiftTime(phase);
            }
            if (water) water.SetFloat(RiverTime,phase);
            turf.SetFloat(FieldTime,phase);
            foreach (var mill in mills)
            {
                float offset=mill.rotor.position.x;
                mill.rotor.rotation=mill.bearing*Quaternion.Euler(0,0,phase*25+offset+4*Mathf.Sin(phase+offset));
            }
            if (northBoat)
            {
                Swim(outerSwan,OuterRipple,phase*.097f,8.6f);
                Swim(innerSwan,InnerRipple,phase*.097f-.14f,4.8f);
                Sail(northBoat,NorthWake,phase,150,30,phase*.062f);
                Sail(southBoat,SouthWake,phase,75,21,phase*.078f+2.65f);
            }
        }

        void DrawTrees(in RenderParams settings, Kind kind,int total,float level,float phase)
        {
            var middle=kind.Far ? kind.Far : kind.Mesh;
            var crown=kind.Crown ? kind.Crown : middle;
            var near=level<1 ? kind.Mesh : middle;
            var far=level<1 ? middle : crown;
            for (int start=0;start<total;start+=windBatch.Length)
            {
                int count=Mathf.Min(windBatch.Length,total-start);
                if (level>=2)
                {
                    // Sway is subpixel here. Submit cached transforms directly.
                    Graphics.RenderMeshInstanced(settings,crown,0,kind.Visible,count,start);
                    continue;
                }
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
            int a=0,b=count;
            for (int i=start;i<start+count;i++)
            {
                var pose=poses[i];
                float sway=pose.m11*flex*Gust(phase,pose.m03,pose.m23);
                pose.m01+=sway;
                pose.m21+=sway*.36f;
                if (blend>0 && TreePhase(pose.m03,pose.m23)<blend) output[--b]=pose;
                else output[a++]=pose;
            }
            return a;
        }

        internal static float Gust(float phase,float x,float z) =>
            .42f+.38f*Mathf.Sin(phase*1.36f-x*.23f-z*.09f)+.2f*Mathf.Sin(phase*3.1f-x*.47f+z*.38f);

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
            if (collect) Collect(camera);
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

        void Collect(Camera camera)
        {
            float size=plantView.size, width=plantView.width;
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
                        var q = camera.WorldToViewportPoint(pose.GetColumn(3));
                        float bottom = (q.y-.5f)*size*2;
                        if (Mathf.Abs(q.x-.5f)*width*2 < opening && bottom < 1.4f && bottom > -12) continue;
                        kind.Visible[kind.Count++]=pose;
                    }
                }
            }
            foreach (var kind in kinds.Values) kind.Dirty=false;
        }

        public void Dispose()
        {
            Shader.SetGlobalFloat("_Frostmill",0);
            Shader.SetGlobalVector("_Vale",Vector4.zero);
            if (sun && sun.cookie==cloudCover) sun.cookie=null;
            if (cloudCover) Object.Destroy(cloudCover);
            if (clearedCrowns) Object.Destroy(clearedCrowns);
            Snow?.Dispose();
            Trenches.Dispose();
            Object.Destroy(cablePaint);
            Object.Destroy(cables);
            Object.Destroy(water);
            if (greenhouseGlass) Object.Destroy(greenhouseGlass);
            Object.Destroy(channel);
            Object.Destroy(turf);
            foreach (var patch in tiles.Values) Object.Destroy(patch.Mesh);
        }
    }
}
