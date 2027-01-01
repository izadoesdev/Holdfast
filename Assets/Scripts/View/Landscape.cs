using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Siltline
{
    // Terrain vertices and vegetation are rebuilt only where a new cut changed the ground.
    public sealed class Landscape
    {
        static readonly int FieldSky=Shader.PropertyToID("_FieldSky"), FieldLux=Shader.PropertyToID("_FieldLux"),
            FieldOvercast=Shader.PropertyToID("_FieldOvercast"), FieldShade=Shader.PropertyToID("_FieldShade"),
            LampLens=Shader.PropertyToID("_LampLens"), FieldLead=Shader.PropertyToID("_FieldLead");
        static float warmth, night, lead, sunlit, lamplit;
        static bool overcast;
        internal static float Extinction=.0003f;
        internal static float DaylightFactor => 1-night;
        internal static Vector3 LightRay { get; private set; }

        // `ahead` is how far the stronger of sun and moon leads. They stand on opposite sides, so what only asks where the light
        // comes from fades out and in again while they change places.
        internal static void Skylight(Light sun,float amber,float dark,float lux,float kept,Color sky,Color shade,float ahead,bool clouded=false)
        {
            Shader.SetGlobalFloat(FieldLead,lead=ahead);
            LightRay=sun.transform.forward;
            warmth=amber;
            night=dark;
            overcast=clouded;
            Shader.SetGlobalFloat(FieldOvercast,clouded ? 1 : 0);
            RenderSettings.reflectionIntensity=.28f-.23f*night;
            // How the sky overhead and the light on an upright face in the shade differ from a clear noon, in linear light.
            // The sky picture asks for the first; glass, smoke and haze, painted for a clear noon, for the second.
            var (noon,upright)=(VideoSettings.NoonSky.linear,VideoSettings.NoonShade);
            Shader.SetGlobalVector(FieldShade,new Vector4(shade.r/upright.r,shade.g/upright.g,shade.b/upright.b));
            Shader.SetGlobalVector(FieldSky,new Vector4(sky.r/noon.r-1,sky.g/noon.g-1,sky.b/noon.b-1,dark));
            Shader.SetGlobalFloat(FieldLux,sunlit=lux);
            // A lit window is as bright as it gets once 33 lux are left. Then how bright as much lamplight as daylight would be.
            Shader.SetGlobalVector(LampLens,new Vector4(Mathf.Min(1,Laws.Lens(lux/33,kept)),lamplit=Laws.Lamplit(lux,kept)));
        }

        internal static float Lux => sunlit;

        // The light of a lamp and of flames, and how brightly so many lux of it are drawn (Kindled in ReflectedSky.hlsl).
        internal static readonly Color LampColour=new(1.46f,.904f,.591f), FlameColour=new(1.994f,.766f,.39f);
        internal static Color Lit(Color by,float lux) => by*(lux/sunlit*lamplit*BattleMath.Pow(1+lux/sunlit,-2/3f));

        public static void Daylight(Light sun)
        {
            sun.type = LightType.Directional;
            sun.useColorTemperature = false;
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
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
            // Behind closed cloud the air is no brighter on the side of the sun.
            glare=overcast ? 0 : lead*glare*glare;
            var sky=Color.Lerp(new Color(.49f,.576f,.635f),new Color(.89f,.764f,.558f),glare);
            sky=Color.Lerp(sky,Color.Lerp(new Color(.574f,.605f,.694f),new Color(.978f,.742f,.514f),glare),warmth);
            sky=Color.Lerp(sky,Color.Lerp(new Color(.206f,.247f,.352f),new Color(.473f,.555f,.761f),glare),night);
            var distant=Color.Lerp(DistantSky,new Color(.298f,.237f,.224f),warmth);
            distant=Color.Lerp(distant,new Color(.108f,.134f,.202f),night);
            lens.backgroundColor=RenderSettings.fogColor=Color.Lerp(distant,sky,detail);
            // The lens takes the air before the middle of the picture as clear. What lies behind it fades with depth.
            RenderSettings.fogStartDistance=distance;
            RenderSettings.fogEndDistance=distance+1/Extinction;
            Shader.SetGlobalFloat(FieldCamera.AirCleared,0); // a low view sets its own after this (FieldCamera.GroundShot)
        }

        // The rules know one steady breeze. Before and in a dust wall the wind the picture shows is so many times that (DustView).
        internal static float Rising=1;
        internal static Vector3 Breeze => Battlefield.Breeze*Rising;
        internal const int Size = 32;
        internal FieldEffects Traffic;
        internal float Foliage=1, DrawDistance=1;
        const int Edges = Size * 2;
        // Tiles past the border that a cut inside it can still reach.
        const int Apron = 1;
        readonly Battlefield field;
        internal readonly Country Beyond;
        readonly Transform parent;
        readonly Material turf;
        // The program of AmberGround.shader that paints each map.
        internal static readonly Dictionary<District,string> Lands=new()
        {
            [District.RedSalt]="LAND_SAND", [District.Foundry]="LAND_TOWN", [District.Fallujah]="LAND_DRYTOWN", [District.Rimewater]="LAND_SNOWTOWN"
        };
        internal readonly SnowTracks Snow;
        bool unlit;
        // The ground asks for no lamp by day (LampLux in ReflectedSky.hlsl) unless a fire, flash or flare shines on it.
        internal void Lit(bool fires)
        {
            bool day=sunlit>2000 && !fires;
            if (day==unlit) return;
            if (unlit=day) turf.EnableKeyword(FieldWarmup.Unlit);
            else turf.DisableKeyword(FieldWarmup.Unlit);
        }
        internal void ShowTracks(Texture observed,bool reveal)
        {
            turf.SetTexture("_SnowObservation",observed);
            turf.SetFloat("_SnowSeen",reveal ? 1 : 0);
        }
        internal Material StreetSurface => turf;
        readonly Dictionary<Vector2Int, Tile> tiles = new Dictionary<Vector2Int, Tile>();
        // Actual cuts and the untouched survey tiles under the next metre of work.
        readonly List<Tile> changed = new List<Tile>();
        readonly List<Tile> ahead = new List<Tile>();
        readonly Dictionary<Vector2Int, List<Batch>> plants = new Dictionary<Vector2Int, List<Batch>>();
        readonly Dictionary<Vector2Int, PlantBlock> plantBlocks = new();
        readonly List<List<Batch>> visiblePatches = new();
        List<Batch>[] patches;
        readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>();
        readonly Plane[] planes = new Plane[6];
        static readonly int[] naturalTriangles = Triangles(Size,Size), fineTriangles = Triangles(Edges,Edges), broadTriangles = Triangles(Broad*Size,Broad*Size);
        bool distantGround;
        static readonly int[] endTriangles = Triangles(Size,9), sideTriangles = Triangles(9,Size), cornerTriangles = Triangles(9,9);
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
        readonly Texture2D tracks;
        Vector2 cloudOffset;
        float? sceneryTime;
        static readonly int GlassDrift = Shader.PropertyToID("_SiltlineGlassDrift");
        static readonly int Drought = Shader.PropertyToID("_Drought");
        static readonly Vector4 cutBlend=new(.045f,.46f,0,0);

        int renderedCuts, renderedScrapes, renderedClearings, renderedHoles;
        Texture2D clearedCrowns;
        bool crownsChanged;
        static readonly int Parting=Shader.PropertyToID("_Parting");
        readonly MaterialPropertyBlock changing=new();
        internal const int BatchSize=511;
        readonly Matrix4x4[] windBatch = new Matrix4x4[BatchSize];
        float plantDetail;
        bool replanted;
        (Matrix4x4 eye,Matrix4x4 projection,float size,float width) plantView;

        // One 32 m patch of ground. Natural ground lies in the block above it. The first
        // cut near it gives it a mesh of its own with half-metre vertices, which it
        // keeps, so later cuts recompute only the ground they changed.
        sealed class Tile
        {
            public Vector2Int Key;
            public Block Under;
            public Mesh Mesh;
            public MeshFilter Filter;
            public float Low, High;
            // Whole metres (inclusive) to recompute, when Pending.
            public int X0, Z0, X1, Z1;
            public bool Pending, Fine;
        }

        // Ground nobody has dug in, up to four patches a side in one mesh with a vertex per metre.
        internal sealed class Block
        {
            public Vector2Int Key;
            public int Side;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            // The lowest and highest ground of each patch.
            public (float low,float high)[] Heights;
        }
        const int Broad=4;
        readonly HashSet<Block> blocks=new();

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
            public List<int> Seeds;
            public Bounds Bounds;
            public readonly List<Matrix4x4> Poses = new List<Matrix4x4>();
            public bool InFrame;
        }

        // Merge visible patches by species before splitting them into instanced draws.
        internal sealed class Kind
        {
            public readonly Mesh Mesh, Far, Crown;
            public readonly Material Material;
            public MaterialPropertyBlock Soil;
            public readonly bool Grass, Yard, Tree, Shrub;
            // What a heavy vehicle leaves of it. Debris takes no wind.
            public Kind Flat, Stub;
            public readonly bool Debris;
            public bool InRange(float detail) => !Grass || detail<=(Yard ? YardLimit : GrassLimit);
            // What stands there at a zoom, and the same three one by one.
            public Mesh Look(float detail) => Crown && TreeLevel(detail)>=2 ? Crown : Far && detail>=FarPlants ? Far : Mesh;
            public Mesh Look(int step) => step==0 ? Mesh : step==1 ? Far : Crown;
            public Matrix4x4[] Visible;
            public bool Dirty;
            public int Count;
            public int Falling;
            public Bounds FallBounds;
            public Bounds Bounds;

            internal const string Supplies="Stores", DesertSupplies="SaltStores";

            public Kind(string model,string piece=null) : this(new Vale.Prop { model=model,variety=piece }) => Debris=true;

            public Kind(Vale.Prop p,string look=null)
            {
                string species=look ?? (string.IsNullOrEmpty(p.variety) ? p.model : p.variety);
                string model=species==DesertSupplies ? species : p.model;
                string suffix=species==model ? "" : "_"+species;
                var shape=Shape(model,suffix);
                if (!shape) throw new System.InvalidOperationException($"Missing scenery mesh {model}{suffix}");
                Tree=Battlefield.Tree(p.model);
                Shrub=Battlefield.Shrub(p.model);
                Grass=p.model=="Tuft";
                Yard=Grass && species.StartsWith("Yard",System.StringComparison.Ordinal);
                Mesh=shape.sharedMesh;
                Far=Grass ? null : Shape(model,suffix+"_LOD1")?.sharedMesh;
                Crown=Grass ? null : Shape(model,suffix+"_LOD2")?.sharedMesh;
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

        // What a shell or a spade digs up, in linear light: soil that looks on the level as a ploughed field does on average, or desert sand.
        internal static Color FreshEarth(Battlefield map) =>
            map.Layout.Land.Desert ? new(.345f,.262f,.158f) : new(.087f,.07f,.061f);

        // The random numbers behind every slow change of tone over the ground (`Slow` in ReflectedSky.hlsl): in each point those at
        // the four corners of its cell. Worked out anew for every dot they were a sixth of the ground's arithmetic.
        static Texture2D numbers;
        static void Numbers()
        {
            const int cells=512;
            if (numbers) return;
            var each=new float[cells*cells];
            for (int i=0;i<each.Length;i++)
            {
                float number=Mathf.Sin(127.1f*(i%cells)+311.7f*(i/cells))*43758.55f;
                each[i]=number-Mathf.Floor(number);
            }
            var texels=new ushort[4*each.Length];
            for (int i=0;i<texels.Length;i++)
                texels[i]=Mathf.FloatToHalf(each[(i/4/cells+(i>>1&1))%cells*cells+(i/4+(i&1))%cells]);
            numbers=new Texture2D(cells,cells,TextureFormat.RGBAHalf,false,true) { name="Cell numbers", filterMode=FilterMode.Point, hideFlags=HideFlags.HideAndDontSave };
            numbers.SetPixelData(texels,0);
            numbers.Apply(false,true);
            Shader.SetGlobalTexture("_CellNumbers",numbers);
        }

        public Landscape(Battlefield map, Transform root)
        {
            Numbers();
            field = map;
            Beyond = new Country(map);
            parent = root;
            turf = new Material(Resources.Load<Material>("Field/Meadow"));
            turf.EnableKeyword(Lands[map.Layout.Id]);
            string path=Vale.SurveyPath(map.Layout.Id);
            turf.SetFloat("_Country",Beyond.Span);
            if (map.Layout.Id==District.Rimewater) Snow=new SnowTracks(map,turf);
            bool desert=map.Layout.Land.Desert;
            // The shared material holds no map of its own, or every match would load it.
            Cover(("_Streets",path+"Streets"),("_Beyond",path+"Beyond"),("_BaseMap",path+"Ground"),("_Cover",path+"Cover"),
                ("_Canopy",path+"Canopy"),("_Crust","Field/Crust"),("_Scree","Field/Scree"),("_Ledges","Field/Ledges"));
            if (map.Layout.Id==District.Fallujah)
            {
                Cover(("_Floor","Field/Pan"),("_Tracks","Field/Tarmac"),("_Grit","Field/Grit"),("_Asphalt",path+"Wear"),("_Traffic",path+"Traffic"));
            }
            else if (desert) Cover(("_Floor","Field/Pan"),("_Tracks","Field/Tracks"),("_Market",path+"Market"));
            else
            {
                Cover(("_Floor","Field/Steppe"),("_Tracks","Field/Tarmac"),("_Grass","Field/Grass"),("_Grit","Field/Grit"),
                    ("_Till","Field/Till"),("_Asphalt","Field/FoundryAsphalt"),("_Rails",path+"Tracks"),
                    ("_Traffic",path+"Traffic"));
                tracks=(Texture2D)turf.GetTexture("_Rails");
            }
            turf.SetVector("_CutBlend",cutBlend);
            // The survey is padded to the north and east. Its footprint must survive texture quality changes.
            turf.SetVector("_TrafficUV",new Vector4(1f/Mathf.NextPowerOfTwo(field.Width),1f/Mathf.NextPowerOfTwo(field.Height),0,0));
            Shader.SetGlobalVector(Drought,desert ? new Vector4(1.02f,1.05f,.66f,.88f) : Vector4.zero);
            if (map.Layout.SurveyClearedTrees!=null)
            {
                foreach (var tree in map.Layout.SurveyClearedTrees) ClearCrown(tree);
            }
            int span=field.Width+2*Battlefield.Border;
            Shader.SetGlobalVector("_Vale",new Vector4(field.Width,field.Height,span,Battlefield.Border));
            Shader.SetGlobalVector("_FreshEarth",FreshEarth(map));
            sun=RenderSettings.sun;
            if (sun)
            {
                sunlight=sun.GetUniversalAdditionalLightData();
                // The clouds that cover most of a fair sky are 700 m wide, .58 of this pattern.
                sunlight.lightCookieSize=new Vector2(1200,940);
                cloudCover=CloudCover();
                sun.cookie=cloudCover;
            }
            Trenches = new Trenchworks(map,root);

            void Cover(params (string slot,string picture)[] pictures)
            {
                foreach (var (slot,picture) in pictures) turf.SetTexture(slot,Resources.Load<Texture2D>(picture));
            }
        }

        // Move only immutable GPU meshes across a rematch, never the old renderers or battlefield.
        internal sealed class SurveyMeshes : System.IDisposable
        {
            internal readonly Dictionary<Vector2Int,Mesh> Rim, Country;
            internal readonly Dictionary<(Vector2Int,int),Block> Uncut;

            internal SurveyMeshes(Landscape source)
            {
                Country=new(source.country);
                source.country.Clear();
                Rim=new();
                foreach (var tile in source.tiles.Values)
                {
                    if (tile.Fine || !tile.Mesh) continue;
                    Debug.Assert(!tile.Mesh.isReadable);
                    Rim.Add(tile.Key,tile.Mesh);
                    tile.Mesh=null;
                }
                Uncut=new(source.blocks.Count);
                foreach (var block in source.blocks)
                {
                    Debug.Assert(!block.Mesh.isReadable);
                    block.Renderer=null;
                    Uncut.Add((block.Key,block.Side),block);
                }
                source.blocks.Clear();
            }

            // The loader also disposes its iterator when interrupted partway through a new field.
            public void Dispose()
            {
                foreach (var block in Uncut.Values) Object.Destroy(block.Mesh);
                foreach (var mesh in Rim.Values) Object.Destroy(mesh);
                foreach (var mesh in Country.Values) Object.Destroy(mesh);
                Uncut.Clear();
                Rim.Clear();
                Country.Clear();
            }
        }

        // Bound work between loading frames, even when the district grows.
        internal IEnumerable<object> Build(SurveyMeshes survey)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            foreach (var step in Pieces(survey))
            {
                if (clock.ElapsedMilliseconds<FieldGame.LoadStep) continue;
                yield return step;
                clock.Restart();
            }
        }

        IEnumerable<object> Pieces(SurveyMeshes survey)
        {
            for (int z = -Apron; z < field.Height/Size+Apron; ++z)
            for (int x = -Apron; x < field.Width/Size+Apron; ++x)
            {
                var key = new Vector2Int(x,z);
                tiles.Add(key,new Tile { Key=key });
            }
            // A restored field needs the same cut footprint (including the apron) as live digging.
            FitCuts();
            foreach (var patch in tiles.Values)
            {
                var key=patch.Key;
                if (field.Size.Inside((Vector2)key*Size)) continue;
                if (patch.Pending) Fill(patch);
                else
                {
                    if (survey==null || !survey.Rim.Remove(key,out patch.Mesh))
                    {
                        patch.Mesh=new Mesh { name = $"Land {key.x}/{key.y}" };
                        Border(Beyond,key,patch.Mesh,vertices);
                        patch.Mesh.UploadMeshData(true);
                    }
                    patch.Filter=Lay(patch.Mesh).Item1;
                }
                yield return null;
            }
            var bare=new List<Block>();
            for (int z=0;z<field.Height/Size;z+=Broad)
            for (int x=0;x<field.Width/Size;x+=Broad)
            {
                Part(new Vector2Int(x,z),Broad,bare);
                yield return null;
            }
            foreach (var patch in changed) patch.Pending=false;
            changed.Clear();
            // The other processors measure a few blocks ahead of the one that is laid.
            var measuring=new Queue<(Block block,System.Threading.Tasks.Task<Relief> relief)>();
            var spare=new Stack<Relief>();
            for (int next=0;next<bare.Count || measuring.Count>0;)
            {
                while (next<bare.Count && measuring.Count<8)
                {
                    var wanted=bare[next++];
                    if (survey!=null && survey.Uncut.Remove((wanted.Key,wanted.Side),out var ready)) Raise(ready,null);
                    else
                    {
                        var into=spare.Count>0 ? spare.Pop() : new Relief();
                        measuring.Enqueue((wanted,FieldGame.Beside(() => Measure(wanted,into))));
                    }
                }
                if (measuring.Count==0) break;
                var (block,task)=measuring.Dequeue();
                while (!task.IsCompleted) yield return null;
                var relief=task.GetAwaiter().GetResult();
                Raise(block,relief);
                spare.Push(relief);
                yield return null;
            }

            foreach (var key in Beyond.Pieces())
            {
                if (survey==null || !survey.Country.Remove(key,out var mesh))
                {
                    mesh=new Mesh { name = $"Country {key.x}/{key.y}" };
                    Beyond.Piece(key,mesh,vertices);
                    mesh.UploadMeshData(true);
                }
                country.Add(key,mesh);
                Lay(mesh);
                yield return null;
            }

            foreach (var p in field.Layout.props)
            {
                yield return null;
                // Enterable buildings are separate objects so roofs can fade.
                if (!field.Size.Inside(p.Point) || Structure.Enterable(p.model)) continue;
                string species=Species(p);
                if (!kinds.TryGetValue(species, out var kind))
                {
                    kinds.Add(species,kind=new Kind(p,species));
                    // Instances of the same model can straddle the step height.
                    bool goods=Battlefield.Goods(p,anySize:true)!=null;
                    bool flattens=goods || Battlefield.Flattens(p), wall=p.model=="Landmark" && !goods;
                    string flat=(wall || species==p.model ? "" : p.model+"_")+species+"_Flat";
                    if (flattens) kinds.Add(flat,kind.Flat=goods ? new Kind(p,species) :
                        wall ? new Kind("WallBreaks",flat) : new Kind(flat));
                    if (flattens && wall) kinds.Add(species+"_Stub",kind.Stub=new Kind("WallBreaks",species+"_Stub"));
                }
                Vector2Int key = Chunk(p.Point);
                var batch=PlantBatch(key,kind,out var batches);
                if (kind.Grass && !kind.Yard && (field.CutWeight(p.Point)>0 || Harvested(p.Point))) continue;
                bool planted=kind.Grass || kind.Tree || kind.Shrub || p.model is "SplitRail" or "Stone";
                Vector3 at = p.Point.World(planted ? field.RootHeight(p.Point) : field.Natural(p.Point));
                if (kind.Tree || kind.Shrub)
                {
                    var shape=kind.Mesh.bounds;
                    tallest=Mathf.Max(tallest,shape.max.y*p.size);
                    widest=Mathf.Max(widest,Mathf.Max(shape.extents.x,shape.extents.z)*p.size);
                }
                if (!kind.Grass && !kind.Shrub)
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
                if (kind.Flat==null) continue;
                ++kind.Flat.Count;
                if (kind.Stub!=null) ++kind.Stub.Count;
                if (!Hedge(p)) continue;
                if (torn==null) kinds.Add("Hedge_Torn",torn=new Kind("Hedge_Torn"));
                ++torn.Count;
                var run=(rotation*Vector3.right).Ground()*Battlefield.Reach(p);
                hedgeEnds.Add((p.Point,p.Point-run));
                hedgeEnds.Add((p.Point,p.Point+run));
            }
            if (field.Layout.Id==District.Foundry)
            {
                sward=Resources.Load<TextAsset>(Vale.SurveyPath(field.Layout.Id)+"Sward").bytes;
                var soil=new MaterialPropertyBlock();
                soil.SetTexture("_GrassBed",turf.GetTexture("_BaseMap"));
                soil.SetFloat("_Pasture",1);
                Kind Patch(string name) => new Kind(new Vale.Prop { model="Tuft",variety=name }) { Soil=soil };
                var meadow=new[]{Patch("Tuft"),Patch("Thistle"),new Kind("Stone","Scree_LOD2")};
                kinds.Add("Meadow",meadow[0]);
                kinds.Add("MeadowThistle",meadow[1]);
                kinds.Add("Fieldstone",meadow[2]);
                for (int i=0;i<sward.Length;i+=5)
                {
                    var batch=PlantBatch(Chunk(Root(i)),meadow[sward[i+4]>>6],out _);
                    (batch.Seeds??=new List<int>()).Add(i);
                    if (i%5120==0) yield return null;
                }
            }
            foreach (var kind in kinds.Values) (kind.Visible,kind.Count)=(new Matrix4x4[kind.Count],0);
            IndexPlants();
            Trenches.Update();
        }

        Batch PlantBatch(Vector2Int key,Kind kind,out List<Batch> batches)
        {
            if (!plants.TryGetValue(key, out batches))
                plants.Add(key, batches = new List<Batch>());
            var batch=Of(batches,kind);
            if (batch == null)
            {
                // The highest bare shelves can be above the entire valley's prop bounds.
                var bounds=new Bounds();
                var under=tiles[key];
                bounds.SetMinMax(((Vector2)key*Size).World(under.Low),((Vector2)(key+Vector2Int.one)*Size).World(under.High));
                bounds.Expand(new Vector3(24,32,19));
                batch = new Batch { Kind = kind, Bounds = bounds };
                batches.Add(batch);
            }
            return batch;
        }

        // View-only seed positions, in 32nds of a metre, then species and height in cm.
        // Only open patches need transforms. After that they share the ordinary cut,
        // traffic, fire, wind and instance paths of the field's original tufts.
        byte[] sward;
        Vector2 Root(int i) => new((sward[i]+256*sward[i+1])/32f,(sward[i+2]+256*sward[i+3])/32f);

        void Grow(Batch batch)
        {
            var poses=batch.Poses;
            poses.Capacity=poses.Count+batch.Seeds.Count;
            var bounds=batch.Kind.Mesh.bounds;
            float unit=.01f/bounds.max.y;
            // At 35 cm the six central sprays occupy a disc of 6/5 m². Shorter fans spread less.
            float spread=batch.Kind.Grass ? 2*Mathf.Sqrt(1.2f/Mathf.PI)/(35*bounds.size.x) : unit;
            foreach (int i in batch.Seeds)
            {
                var p=Root(i);
                if (field.CutWeight(p)>0 || Harvested(p)) continue;
                int cm=sward[i+4]&63;
                float width=cm*spread;
                var turn=Quaternion.Euler(0,360*Scatter(p.x,p.y),0);
                poses.Add(Matrix4x4.TRS(p.World(field.RootHeight(p)),turn,new Vector3(width,cm*unit,width)));
            }
            batch.Seeds=null;
        }

        bool Harvested(Vector2 point)
        {
            if (!tracks) return false;
            // GetPixelBilinear puts texel centres at integer indices, half a texel before GPU sampling.
            var uv=(point-field.Size.Center)/(field.Width+2*Battlefield.Border)+Vector2.one*(.5f-.5f/tracks.width);
            var row=tracks.GetPixelBilinear(uv.x,uv.y);
            return row.r==0 && Mathf.Abs(row.g-.5f)>.04f;
        }

        (MeshFilter,MeshRenderer) Lay(Mesh mesh)
        {
            var ground=new GameObject(mesh.name,typeof(MeshFilter),typeof(MeshRenderer));
            ground.transform.SetParent(parent,false);
            var filter=ground.GetComponent<MeshFilter>();
            filter.sharedMesh=mesh;
            var renderer=ground.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=turf;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            return (filter,renderer);
        }

        // Only the finished patch bounds include both shadow margins and tall crowns.
        void IndexPlants()
        {
            patches=new List<Batch>[plants.Count];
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

        // Scenery keeps its surveyed shape on every map. The city and the desert build it from their
        // own materials, and a piece with several looks shows them in turn, so neighbours differ.
        string Species(Vale.Prop p)
        {
            if (p.model==Kind.Supplies) return field.Layout.Land.Desert ? Kind.DesertSupplies : p.model;
            if (string.IsNullOrEmpty(p.variety)) return p.model;
            if (p.model!="Landmark") return p.variety;
            if (!looks.TryGetValue(p.variety,out var set))
            {
                string local=(field.Layout.Land.Desert ? "Salt" : "City")+p.variety;
                string look=Shape(p.model,"_"+local) ? local : p.variety;
                var found=new List<string> { look };
                for (char next='B';Shape(p.model,$"_{look}_{next}");next++) found.Add($"{look}_{next}");
                // Taxi and minibus liveries belong to Fallujah. Rust red is scarce among the pale cars.
                if (field.Layout.Id!=District.Fallujah) found.RemoveAll(name=>name is "Saloon_E" or "PanelVan_C");
                else if (look=="Saloon")
                {
                    var shares=new[]{ 1,5,3,4,2 }; // rust, ivory, grey, sand, taxi
                    for (int i=Mathf.Min(shares.Length,found.Count)-1;i>=0;i--)
                        for (int n=1;n<shares[i];n++) found.Add(found[i]);
                }
                looks.Add(p.variety,set=found);
            }
            return set[Mathf.FloorToInt(set.Count*Scatter(p.x,p.z))];
        }
        readonly Dictionary<string,List<string>> looks=new();

        // The original and its cheaper levels share a material and a pivot.
        static MeshFilter Shape(string model, string level = "")
        {
            var filters = Resources.Load<GameObject>("Field/Models/" + model).GetComponentsInChildren<MeshFilter>();
            foreach (var filter in filters) if (filter.name == model+level) return filter;
            return level == "" ? filters[0] : null;
        }

        const float FarPlants=24, GrassLimit=27, YardLimit=42, GrassReach=110;

        // Within each band one stand after another changes its mesh, spray by spray. The root picks the
        // stand, so the change reverses exactly and never crawls when the camera pans. The second band
        // starts where a spray of the wide mesh stands two pixels past the one it replaces.
        internal static float TreeLevel(float detail) =>
            Mathf.InverseLerp(21,32,detail)+Mathf.InverseLerp(110,170,detail);

        // Even over any stretch of ground, from 0 to 1, and always the same at one root.
        static float Scatter(float x,float z) => Mathf.Repeat(x*.754878f+z*.56984f,1);

        internal const int Stands=8;
        internal static int Stand(in Matrix4x4 pose) =>
            Mathf.Min(Stands-1,(int)(Scatter(pose.m03,pose.m23)*Stands));

        // The land past the border, for the view alone. Nothing is simulated on it.
        // Art/ground.py surveys it, as finely as a piece along the border is drawn, in centimetres, south row first.
        internal readonly struct Country
        {
            const int Rings=6;
            readonly Battlefield field;
            readonly TextAsset survey;
            readonly NativeArray<short> samples;
            readonly int side, step, rows, columns;
            readonly Vector2 corner;
            internal readonly int Span, Block;
            internal FieldSize Bounds => this.field.Size;

            internal Country(Battlefield map)
            {
                field=map;
                (Block,step)=(Side(map),Step(map));
                (columns,rows)=(map.Width/Block,map.Height/Block);
                Span=map.Width+2*Reach(map);
                side=Span/step+1;
                corner=map.Size.Center-Vector2.one*(Span*.5f);
                string path=Vale.SurveyPath(map.Layout.Id)+"BeyondHeights";
                survey=Resources.Load<TextAsset>(path);
                if (!survey || survey.dataSize!=side*side*sizeof(short))
                    throw new System.InvalidOperationException("Missing or incorrectly sized land beyond the border: "+path);
                samples=survey.GetData<short>();
            }

            // The larger the field, the wider the lens opens to hold it, and the more land it sees around it.
            // Turned aslant in a 16:9 window it sees 1.36 widths past the middle. Four tiles north to south put the rim at least 1.7 widths away from the middle, behind the haze.
            internal static int Reach(Battlefield map) => Rings*Side(map);
            internal static int Step(Battlefield map) => Side(map)/Edges;
            static int Side(Battlefield map) => map.Height/4;

            internal IEnumerable<Vector2Int> Pieces()
            {
                for (int z=-Rings;z<rows+Rings;z++)
                for (int x=-Rings;x<columns+Rings;x++)
                    if (x<0 || z<0 || x>=columns || z>=rows) yield return new(x,z);
            }

            // Inside the border this is the ground itself. The first strides past it
            // take up any difference from the surveyed rim, so the join is exact.
            internal float Height(Vector2 p)
            {
                var rim=field.Size.Clamp(p,0);
                if (rim==p) return field.Bed(p);
                float past=Vector2.Distance(p,rim)/24;
                return past>=1 ? Sample(p) : Sample(p)+(field.Bed(rim)-Sample(rim))*(1-Mathf.SmoothStep(0,1,past));
            }

            float Sample(Vector2 p)
            {
                p=(p-corner)/step;
                int x=Mathf.Clamp((int)p.x,0,side-2), z=Mathf.Clamp((int)p.y,0,side-2);
                int i=z*side+x;
                float t=p.x-x;
                return Mathf.Lerp(Mathf.Lerp(samples[i],samples[i+1],t),Mathf.Lerp(samples[i+side],samples[i+side+1],t),p.y-z)*.01f;
            }

            // Keep Y at one, as Battlefield.BedNormal does.
            internal Vector3 Normal(Vector2 p,float reach=1) =>
                new Vector3(Height(p-Vector2.right*reach)-Height(p+Vector2.right*reach),2*reach,
                    Height(p-Vector2.up*reach)-Height(p+Vector2.up*reach))/(2*reach);

            internal GroundVertex Vertex(Vector2 p,float reach) =>
                new() { Position=p.World(Height(p)), Normal=Normal(p,reach).normalized };

            // One broad piece. The apron already covers the first strip along the border.
            internal void Piece(Vector2Int key,Mesh mesh,GroundVertex[] vertices)
            {
                var start=(Vector2)key*Block;
                bool near=field.Size.Inside(start+Vector2.one*(Block*.5f),-Block);
                int cells=near ? Edges : Size, stride=Block/cells, n=0;
                for (int z=0;z<=cells;z++)
                for (int x=0;x<=cells;x++)
                    vertices[n++]=Vertex(start+new Vector2(x,z)*stride,stride);
                var triangles=near ? fineTriangles : naturalTriangles;
                if (near)
                {
                    var open=new List<int>(triangles.Length);
                    for (int i=0;i<triangles.Length;i+=6)
                    {
                        int cell=triangles[i];
                        var middle=start+(new Vector2(cell%(cells+1),cell/(cells+1))+Vector2.one*.5f)*stride;
                        if (!field.Size.Inside(middle,-Apron*Size))
                            for (int j=0;j<6;j++) open.Add(triangles[i+j]);
                    }
                    triangles=open.ToArray();
                }
                UploadGround(mesh,vertices,n,triangles);
            }
        }
        readonly Dictionary<Vector2Int,Mesh> country=new();

        // The rim keeps the survey's metre detail. Past it the land has a sample every four.
        static readonly int[] lowEdge={0,4,8,12,16,20,24,28,Size-1,Size}, highEdge={0,1,4,8,12,16,20,24,28,Size}, profile=Enumerable.Range(0,Size+1).ToArray();

        static int[] BorderAxis(float start,int limit) => start<0 ? lowEdge : start>=limit ? highEdge : profile;

        internal static void Border(in Country beyond,Vector2Int key,Mesh mesh,GroundVertex[] vertices)
        {
            Vector2 start = (Vector2)key*Size;
            var size=beyond.Bounds;
            var xs=BorderAxis(start.x,size.Width);
            var zs=BorderAxis(start.y,size.Height);
            int count=0;
            foreach (int z in zs)
            foreach (int x in xs)
            {
                var p=start+new Vector2(x,z);
                // Match Recompute's slope across the join, then widen to the coarser survey.
                float past=Vector2.Distance(p,size.Clamp(p,0));
                vertices[count++]=beyond.Vertex(p,Mathf.Clamp(past,1,4));
            }
            UploadGround(mesh,vertices,count,xs==profile ? endTriangles : zs==profile ? sideTriangles : cornerTriangles);
        }

        // The largest squares of a part of the field that nobody has dug in. What has been gets its fine mesh.
        void Part(Vector2Int key,int side,List<Block> bare)
        {
            bool any=false, whole=true;
            for (int z=0;z<side;z++)
            for (int x=0;x<side;x++)
            {
                var at=key+new Vector2Int(x,z);
                bool there=field.Size.Inside((Vector2)at*Size);
                any|=there;
                whole&=there && !tiles[at].Pending && !tiles[at].Fine;
            }
            if (!any) return;
            if (whole) bare.Add(new Block { Key=key,Side=side });
            else if (side==1) Fill(tiles[key]);
            else
                for (int i=0;i<4;i++) Part(key+new Vector2Int(i%2,i/2)*(side/2),side/2,bare);
        }

        // A cut takes its patch out of the block. The rest lies on in smaller ones.
        void Dig(Tile patch)
        {
            if (patch.Under is not { } block) { Fill(patch); return; }
            patch.Fine=true;
            Object.Destroy(block.Renderer.gameObject);
            Object.Destroy(block.Mesh);
            blocks.Remove(block);
            // Another cut of this frame in the same block is dug with it and brought up to date in its turn.
            var bare=new List<Block>();
            Part(block.Key,block.Side,bare);
            foreach (var rest in bare) Raise(rest,Measure(rest,digging??=new()));
        }
        Relief digging;

        void Fill(Tile patch)
        {
            patch.Fine=true;
            patch.Under=null;
            Recompute(patch,0,0,Size,Size);
            // A first excavation at the border replaces a GPU-only mesh with a writable fine one.
            var previous=patch.Mesh;
            patch.Mesh=new Mesh { name=$"Land {patch.Key.x}/{patch.Key.y}" };
            UploadGround(patch.Mesh,vertices);
            (patch.Low,patch.High)=(patch.Mesh.bounds.min.y,patch.Mesh.bounds.max.y);
            if (patch.Filter)
            {
                patch.Filter.sharedMesh=patch.Mesh;
                Object.Destroy(previous);
            }
            else patch.Filter=Lay(patch.Mesh).Item1;
        }

        // The vertices of a block and the triangles that are enough for it from far off.
        internal sealed class Relief
        {
            internal readonly GroundVertex[] Points=new GroundVertex[(Broad*Size+1)*(Broad*Size+1)];
            internal readonly int[] Far=new int[Broad*Size*Broad*Size*6];
            internal int Count;
            internal readonly float[] Heights=new float[(Broad*Size+3)*(Broad*Size+3)];

            // Share vertices with the close mesh. Both sides of an edge make the same midpoint
            // decision. The rim always matches a freshly dug patch.
            internal void Simplify(int edges)
            {
                int side=edges+1, n=0;
                for (int z=0;z<edges;z+=2)
                for (int x=0;x<edges;x+=2)
                {
                    int a=z*side+x,b=a+side*2,c=b+2,d=a+2,center=a+side+1;
                    bool left=x==0 || Bent(a,b), top=z==edges-2 || Bent(b,c);
                    bool right=x==edges-2 || Bent(c,d), bottom=z==0 || Bent(d,a);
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
                Count=n;

                bool Bent(int a,int b) => Mathf.Abs(Points[(a+b)/2].Position.y-
                    .5f*(Points[a].Position.y+Points[b].Position.y))>.06f;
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
                    Far[n++]=a;
                    Far[n++]=b;
                    Far[n++]=c;
                }
            }
        }

        // Asks nothing of Unity, so it runs beside the drawing thread.
        Relief Measure(Block block,Relief relief)
        {
            var start=(Vector2)block.Key*Size;
            int edges=block.Side*Size, side=edges+1, span=edges+3;
            bool rim=!field.Size.Inside(start,1) || !field.Size.Inside(start+Vector2.one*edges,1);
            var heights=relief.Heights;
            for (int z=-1;z<=edges+1;z++)
            for (int x=-1;x<=edges+1;x++)
            {
                var p=start+new Vector2(x,z);
                heights[(z+1)*span+x+1]=rim ? Beyond.Height(p) : field.Bed(p);
            }
            block.Heights=new (float,float)[block.Side*block.Side];
            System.Array.Fill(block.Heights,(float.PositiveInfinity,float.NegativeInfinity));
            for (int z=0;z<=edges;z++)
            for (int x=0;x<=edges;x++)
            {
                int c=(z+1)*span+x+1;
                relief.Points[z*side+x]=new()
                {
                    Position=(start+new Vector2(x,z)).World(heights[c]),
                    Normal=new Vector3(heights[c-1]-heights[c+1],2,heights[c-span]-heights[c+span]).normalized
                };
                // A vertex on a seam belongs to the patches on both sides.
                for (int k=z/Size;k>=0 && k*Size>=z-Size;k--)
                for (int i=x/Size;i>=0 && i*Size>=x-Size;i--)
                {
                    if (k==block.Side || i==block.Side) continue;
                    ref var patch=ref block.Heights[k*block.Side+i];
                    patch=(Mathf.Min(patch.low,heights[c]),Mathf.Max(patch.high,heights[c]));
                }
            }
            relief.Simplify(edges);
            return relief;
        }

        void Raise(Block block,Relief relief)
        {
            var (low,high)=(float.PositiveInfinity,float.NegativeInfinity);
            for (int i=0;i<block.Heights.Length;i++)
            {
                var tile=tiles[block.Key+new Vector2Int(i%block.Side,i/block.Side)];
                tile.Under=block;
                (tile.Low,tile.High)=block.Heights[i];
                (low,high)=(Mathf.Min(low,tile.Low),Mathf.Max(high,tile.High));
            }
            if (relief!=null)
            {
                block.Mesh=new Mesh { name=$"Land {block.Key.x}/{block.Key.y} x{block.Side}" };
                UploadSurvey(block.Mesh,relief,block.Side*Size);
                block.Mesh.UploadMeshData(true);
            }
            block.Renderer=Lay(block.Mesh).Item2;
            block.Renderer.forceMeshLod=(short)(distantGround ? 1 : 0);
            blocks.Add(block);
        }

        internal static void UploadSurvey(Mesh mesh,Relief relief,int edges)
        {
            UploadGround(mesh,relief.Points,(edges+1)*(edges+1),
                edges==Size ? naturalTriangles : edges==Edges ? fineTriangles : broadTriangles);
            mesh.lodCount=2;
            mesh.SetTriangles(relief.Far,0,relief.Count,0,1,false);
        }

        internal static void UploadGround(Mesh mesh,GroundVertex[] vertices) =>
            UploadGround(mesh,vertices,(Edges+1)*(Edges+1),fineTriangles);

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

        internal Mesh[] GroundMeshesForCheck() => tiles.Values.Where(tile=>tile.Filter).Select(tile=>tile.Filter.sharedMesh)
            .Concat(blocks.Select(block=>block.Mesh)).ToArray();

        internal void CheckGround()
        {
            foreach (var block in blocks)
            {
                int edges=block.Side*Size;
                var (mesh,bounds)=(block.Mesh,block.Mesh.bounds);
                if (mesh.isReadable || mesh.vertexCount!=(edges+1)*(edges+1) || mesh.subMeshCount!=1 || mesh.lodCount!=2 ||
                    mesh.GetIndexCount(0)!=6*edges*edges || block.Renderer.GetComponent<MeshFilter>().sharedMesh!=mesh ||
                    Mathf.Abs(bounds.size.x-edges)>.01f || Mathf.Abs(bounds.size.z-edges)>.01f)
                    throw new System.InvalidOperationException($"Missing ground at {block.Key}: {mesh.vertexCount} vertices, bounds {bounds}");
            }
            int count=0;
            foreach (var patch in tiles.Values)
            {
                var start=(Vector2)patch.Key*Size;
                if (field.Size.Inside(start))
                {
                    ++count;
                    if (patch.Fine==(patch.Under!=null) || patch.Fine!=(bool)patch.Filter)
                        throw new System.InvalidOperationException($"The ground at {patch.Key} lies twice or not at all, dug {patch.Fine}");
                    if (patch.Under is { } block && (!blocks.Contains(block) || !new RectInt(block.Key,Vector2Int.one*block.Side).Contains(patch.Key)))
                        throw new System.InvalidOperationException($"The ground at {patch.Key} went with its block");
                }
                if (!patch.Fine) continue;
                var mesh=patch.Mesh;
                const int edges=Edges;
                var bounds=mesh.bounds;
                const float slack=.75f; // Corners beside a trench can stand past the edge (Battlefield.DrawnCorner).
                if (!mesh.isReadable || mesh.vertexCount!=(edges+1)*(edges+1) || mesh.subMeshCount!=1 ||
                    mesh.GetIndexCount(0)!=6*edges*edges ||
                    Mathf.Abs(bounds.size.x-Size)>slack || Mathf.Abs(bounds.size.z-Size)>slack)
                    throw new System.InvalidOperationException($"Missing ground at {patch.Key}: {mesh.vertexCount} vertices, {mesh.subMeshCount} submeshes, bounds {bounds}");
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
                    if (points[i]!=DrawnCorner(field,p,weight,out _) || normals[i]!=vertices[i].Normal || mask[i].r!=SoilMask(weight) ||
                        !mask[i].Equals(vertices[i].Mask))
                        throw new System.InvalidOperationException($"Ground disagrees with survey or fresh cut at {p}");
                    if (x<edges && z<edges && mask[i].r!=0)
                    {
                        var mid=(points[i+1]+points[i+edges+1])*.5f;
                        var contact=mid.Ground();
                        float soil=(mask[i+1].r+mask[i+edges+1].r)*.5f/255;
                        bool moved=false;
                        foreach (var corner in new[]{p,p+Vector2.right*.5f,p+Vector2.up*.5f,p+Vector2.one*.5f})
                        {
                            DrawnCorner(field,corner,field.GroundWeight(corner),out bool there);
                            moved|=there;
                        }
                        if (!moved && (mid!=contact.World(field.DugHeight(contact,true)) || BareSoil(field,contact)!=(soil>=cutBlend.y)))
                            throw new System.InvalidOperationException($"Contact missed the rendered cut at {mid}");
                    }
                    if (mask[i].r!=0 && (x==0 && !tiles[patch.Key+Vector2Int.left].Fine ||
                        z==0 && !tiles[patch.Key+Vector2Int.down].Fine ||
                        x==edges && !tiles[patch.Key+Vector2Int.right].Fine ||
                        z==edges && !tiles[patch.Key+Vector2Int.up].Fine))
                        throw new System.InvalidOperationException($"Only one side of the ground was dug at {p}");
                    if (field.GroundWeight(p-Vector2.right*.5f)==0 && field.GroundWeight(p+Vector2.right*.5f)==0 &&
                        field.GroundWeight(p-Vector2.up*.5f)==0 && field.GroundWeight(p+Vector2.up*.5f)==0 &&
                        normals[i]!=(Beyond.Normal(p-edge).normalized+Beyond.Normal(p+edge).normalized)*.5f)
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
            const int side = Edges+1;
            int span = x1-x0+3;
            bool rim = !field.Size.Inside(start,1) || !field.Size.Inside(start+Vector2.one*Size,1);
            for (int z = z0-1; z <= z1+1; ++z)
            for (int x = x0-1; x <= x1+1; ++x)
            {
                var p=start+new Vector2(x,z);
                heights[(z-z0+1)*span+x-x0+1] = rim ? Beyond.Height(p) : field.Bed(p);
            }
            for (int z = z0; z <= z1; ++z)
            for (int x = x0; x <= x1; ++x)
            {
                int c = (z-z0+1)*span+(x-x0+1);
                int i = (z*side+x)*2;
                var p = start+new Vector2(x,z);
                ref var vertex=ref vertices[i];
                vertex.Position = p.World(heights[c]);
                vertex.Normal = new Vector3(heights[c-1]-heights[c+1],2,heights[c-span]-heights[c+span]).normalized;
                vertex.Mask=default;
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

        static Vector3 DrawnCorner(Battlefield field,Vector2 p,float weight,out bool moved)
        {
            var at=field.DrawnCorner(p,weight,out float depth);
            moved=at!=p || depth!=Battlefield.Deformation(weight);
            return at.World(field.SurveyHeight(at)+field.ProfileOffset(at,depth));
        }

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
                var corner=DrawnCorner(field,p,weight,out bool moved);
                if (moved) vertex.Position=corner;
                else vertex.Position.y+=depth;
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
            int width=2*(patch.X1-patch.X0)+1, last=2*patch.Z1;
            // Between two partial rows the scratch buffer belongs to another
            // patch. Only full-width rows may be uploaded together.
            int rows=width==side ? last-2*patch.Z0+1 : 1;
            for (int z=2*patch.Z0;z<=last;z+=rows)
            {
                int start=z*side+2*patch.X0;
                patch.Mesh.SetVertexBufferData(vertices,start,start,rows*width,0,keep);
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
                    (patch.X0,patch.Z0,patch.X1,patch.Z1) = (x0,z0,x1,z1);
                    changed.Add(patch);
                }
                patch.X0 = Mathf.Min(patch.X0,x0);
                patch.Z0 = Mathf.Min(patch.Z0,z0);
                patch.X1 = Mathf.Max(patch.X1,x1);
                patch.Z1 = Mathf.Max(patch.Z1,z1);
            }
        }

        // The first metre used to refine every touched mesh at once, then all
        // eight neighbours. Subdivide one untouched tile while the crew digs.
        void Rebuild(Camera camera,Skirmish game)
        {
            // Count mandatory updates against the time for speculative work.
            // Every touched tile still finishes this frame, even over budget.
            clock.Restart();
            foreach (var patch in changed)
            {
                if (patch.Fine) UpdateGround(patch);
                else Dig(patch);
                patch.Pending = false;
                RemoveGrass(patch);
            }
            changed.Clear();
            if (clock.Elapsed.TotalMilliseconds>=AheadMs) return;
            ahead.Clear();
            foreach (var army in game.Armies)
            foreach (var work in army.Works)
                if (work.Type==Works.Trench && work.LastWorkTick==game.Ticks)
                    foreach (var face in work.Faces) Mark(work.Along(face.Open),work.Along(face.Open+1),survey:true);
            if (ahead.Count == 0) return;
            var eye = camera.transform.position.Ground();
            Tile nearest=null;
            float best=float.MaxValue;
            foreach (var tile in ahead)
            {
                float d=((Vector2)tile.Key*Size+Vector2.one*(Size*.5f)-eye).sqrMagnitude;
                if (d<best) { best=d; nearest=tile; }
            }
            if (clock.Elapsed.TotalMilliseconds<AheadMs) Dig(nearest);
        }

        // Grass doesn't grow in a cut: drop the tufts the patch's new ground took.
        void RemoveGrass(Tile patch)
        {
            if (!plants.TryGetValue(patch.Key, out var list)) return;
            Vector2 start = (Vector2)patch.Key*Size;
            Vector2 low = start+new Vector2(patch.X0,patch.Z0), high = start+new Vector2(patch.X1,patch.Z1);
            foreach (var b in list)
                if (b.Kind.Grass && !b.Kind.Yard && b.Poses.RemoveAll(Lost)!=0) Refresh(list,b.Kind);

            bool Lost(Matrix4x4 pose)
            {
                var at = new Vector2(pose.m03,pose.m23);
                return at.x >= low.x && at.x <= high.x && at.y >= low.y && at.y <= high.y && field.CutWeight(at) > 0;
            }
        }

        System.Action<Vector2,Vector2,float> disturbed;

        internal void FollowGround(System.Action<Vector2,Vector2,float> observer)
        {
            disturbed=observer;
            // The first survey can already contain cuts and craters from a restored field.
            renderedCuts=renderedScrapes=renderedHoles=0;
            FitCuts(restored:true);
        }

        void FitCuts(bool restored=false)
        {
            void Changed(Vector2 a,Vector2 b,float reach)
            {
                if (!restored) Mark(a,b,reach:reach);
                disturbed?.Invoke(a,b,reach);
            }

            if (field.ViewedCraters is { } bed)
                while (renderedHoles<bed.Holes.Count)
                {
                    var hole=bed.Holes[renderedHoles++];
                    Changed(hole.At,hole.At,hole.Radius+1);
                }
            while (renderedScrapes<field.Scrapes.Count)
            {
                var (a,b,_)=field.Scrapes[renderedScrapes++];
                Changed(a,b,CutReach);
            }
            while (renderedCuts < field.Cuts.Count)
            {
                var (a,b,_) = field.Cuts[renderedCuts++];
                Changed(a,b,CutReach);
            }
        }

        // Short-lived poses only: clearing, canopy and pathing all belong to
        // Battlefield. Never put the animated prop back in the patch cache.
        readonly List<(Kind kind,Matrix4x4 pose,Vector3 dir,int tick,float duration,float angle)> falls=new(64);

        void RemoveScenery(int index,float tick,int viewer)
        {
            var (prop,since,side,direction,flat)=field.Cleared[index];
            var at=prop.Point;
            var kind=kinds[Species(prop)];
            // Works clear away whatever is still there, standing or flat.
            if (kind.Flat!=null && Take(kind.Flat,at,Battlefield.Run(prop).at,out _) || !Take(kind,at,at,out var pose)) return;
            if (Battlefield.Goods(prop) is { } mesh)
            {
                if (!flat) return;
                // Leave the crushed stack under the tracks at the same ground contact and yaw.
                pose.m11=Laws.RubbleStep/mesh.High.y;
                Put(kind.Flat,at,pose);
                return;
            }
            if ((side==0 || side==viewer) && tick-since<42 && falls.Count<64 &&
                (kind.Tree || kind.Shrub || kind.Grass || prop.model=="SplitRail"))
            {
                float reach=Mathf.Max(.5f,kind.Mesh.bounds.size.y*pose.m11);
                float slope=field.RootHeight(at+direction*reach)-pose.m13;
                falls.Add((kind,pose,direction.World(0),since,Mathf.Min(.38f*Mathf.Sqrt(reach),1.6f),
                    90-Mathf.Atan2(slope,reach)*Mathf.Rad2Deg));
            }
            if (flat) Put(kind.Flat,at,Lie(prop,direction,kind.Flat.Mesh.bounds));
            if (kind.Stub!=null) Put(kind.Stub,at,pose);
            if (Hedge(prop)) Tear(at,flat);
            if (kind.Tree) ClearCrown(prop);
        }

        static bool Hedge(Vale.Prop prop) => prop.model!="SplitRail" && Battlefield.Reach(prop)>0;

        // The torn edge of a standing hedge. It goes with the section it belongs to.
        Kind torn;
        readonly List<(Vector2 piece,Vector2 at)> hedgeEnds=new();

        void Tear(Vector2 piece,bool flat)
        {
            foreach (var own in hedgeEnds)
            {
                if (own.piece!=piece) continue;
                Take(torn,piece,own.at,out _);
                if (!flat) continue;
                foreach (var next in hedgeEnds)
                {
                    if (next.piece==piece || (next.at-own.at).sqrMagnitude>.36f) continue;
                    float yaw=Mathf.Atan2(next.at.y-piece.y,piece.x-next.at.x)*Mathf.Rad2Deg;
                    Put(torn,next.piece,Matrix4x4.TRS(next.at.World(field.RootHeight(next.at)),Quaternion.Euler(0,yaw,0),Vector3.one));
                }
            }
            hedgeEnds.RemoveAll(end=>end.piece==piece);
        }

        // Debris follows the ground under both its axes, keeping its height above it upright.
        Matrix4x4 Lie(Vale.Prop prop,Vector2 travel,in Bounds shape)
        {
            var at=Battlefield.Run(prop).at;
            var ahead=travel*prop.size;
            var right=new Vector2(ahead.y,-ahead.x);
            var pose=Matrix4x4.identity;
            pose.SetColumn(0,right.World(Grade(right,shape.min.x,shape.max.x)));
            pose.m11=prop.size;
            pose.SetColumn(2,ahead.World(Grade(ahead,shape.min.z,shape.max.z)));
            pose.m03=at.x;
            pose.m13=field.RootHeight(at);
            pose.m23=at.y;
            return pose;

            float Grade(Vector2 axis,float low,float high) =>
                (field.RootHeight(at+axis*high)-field.RootHeight(at+axis*low))/(high-low);
        }

        // Loose goods under more than a step of rubble were crushed, and go when it is carted off. What only its toe reached still stands.
        internal void ClearYard(Structure house)
        {
            var reach=Vector2.one*(house.Half.magnitude+house.Spill);
            var first=Chunk(house.Center-reach);
            var last=Chunk(house.Center+reach);
            for (int z=first.y;z<=last.y;z++)
            for (int x=first.x;x<=last.x;x++)
            {
                if (!plants.TryGetValue(new Vector2Int(x,z),out var batches)) continue;
                foreach (var batch in batches)
                    if (batch.Kind.Yard && batch.Poses.RemoveAll(p=>house.HeapUnder(new Vector2(p.m03,p.m23),float.MaxValue)>Laws.RubbleStep)!=0)
                        Refresh(batches,batch.Kind);
            }
        }

        bool Take(Kind kind,Vector2 patch,Vector2 at,out Matrix4x4 pose)
        {
            pose=default;
            if (!plants.TryGetValue(Chunk(patch),out var batches)) return false;
            var batch=Of(batches,kind);
            int i=batch==null ? -1 : batch.Poses.FindIndex(p=>p.m03==at.x && p.m23==at.y);
            if (i<0) return false;
            pose=batch.Poses[i];
            batch.Poses.RemoveAt(i);
            Refresh(batches,kind);
            return true;
        }

        static Batch Of(List<Batch> batches,Kind kind)
        {
            foreach (var batch in batches)
                if (batch.Kind==kind) return batch;
            return null;
        }

        void Put(Kind kind,Vector2 patch,in Matrix4x4 pose)
        {
            var batches=plants[Chunk(patch)];
            var batch=Of(batches,kind);
            if (batch==null) batches.Add(batch=new Batch { Kind=kind,Bounds=batches[0].Bounds });
            batch.Poses.Add(pose);
            Refresh(batches,kind);
        }

        void Refresh(List<Batch> groups,Kind kind)
        {
            // An offscreen patch contributes no poses until it enters the frame.
            if (!groups[0].InFrame) return;
            kind.Dirty=true;
            replanted=true;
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
            int r=Mathf.CeilToInt(prop.size*2.8f);
            for (int z=Mathf.Max(0,(int)at.y-r);z<=Mathf.Min(field.Height-1,(int)at.y+r);z++)
            for (int x=Mathf.Max(0,(int)at.x-r);x<=Mathf.Min(field.Width-1,(int)at.x+r);x++)
                if ((new Vector2(x+.5f,z+.5f)-at).sqrMagnitude<=r*r) cleared[z*field.Width+x]=255;
            crownsChanged=true;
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
                Widen(ref kind.FallBounds,bounds,kind.Falling==0);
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

        // The air of the rotors over the field, as the last picture's aircraft left it: where it comes down, how far out it
        // runs fastest, how fast that is, and how far it still counts.
        readonly List<(Vector2 centre,float peak,float speed,float reach)> washes=new(4);
        // Slower than this a rotor's far jet is lost in the weather's own gusts, m/s.
        const float Calm=5;
        internal void Blow(Vector2 centre,float peak,float speed)
        {
            if (speed>Calm) washes.Add((centre,peak,speed,peak*speed/Calm));
        }

        // Plants lie away from a rotor, flat where the air is a near gale, in slow waves that run outward. The speed rises
        // to its peak and falls as one over the distance, as in Laws.WashAt.
        internal static Vector2 Lay(Vector2 delta,float peak,float speed,float phase)
        {
            float x=delta.x, z=delta.y, sq=x*x+z*z, reach=peak*speed/Calm;
            if (sq>=reach*reach || sq<.0001f) return default;
            float distance=Mathf.Sqrt(sq), air=speed*(distance<peak ? distance/peak : peak/distance);
            if (air<=Calm) return default;
            // A rounded sine is enough for a picture and costs a fraction of one for each of thousands of roots.
            float turn=.159f*phase-.064f*distance;
            turn-=(int)turn;
            float wave=turn<0 ? -turn : turn, swell=wave<.5f ? 1-2*wave : 2*wave-1;
            float lay=(air-Calm)/(Laws.NearGale-Calm);
            lay=(lay<1 ? lay : 1)*(.7f+.3f*swell*swell)/distance;
            return new Vector2(x*lay,z*lay);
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
            foreach (var wash in washes)
            {
                gustMin=Vector2.Min(gustMin,wash.centre-Vector2.one*wash.reach);
                gustMax=Vector2.Max(gustMax,wash.centre+Vector2.one*wash.reach);
            }
            AnimateScenery(phase);
            long rebuilt=Timings.Now;
            while (renderedClearings<field.Cleared.Count)
                RemoveScenery(renderedClearings++,tick,game.Viewer);
            if (crownsChanged) clearedCrowns.Apply(false,false);
            crownsChanged=false;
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
            Trenches.Update(camera,game.Ticks);
            Timings.Lap(Timings.Part.Trenches,rebuilt);
            if (covered) { washes.Clear(); return; }
            float size=camera.orthographicSize, nearSize=FieldCamera.NearSize(camera), detail=nearSize/DrawDistance;
            bool distant=nearSize*2>=camera.pixelHeight*(distantGround ? .26f : .30f);
            if (distant!=distantGround)
            {
                distantGround=distant;
                foreach (var block in blocks) block.Renderer.forceMeshLod=(short)(distant ? 1 : 0);
            }
            UpdateVisibility(camera,size,detail);
            if (falls.Count!=0) CollectFalls(detail,tick);
            var settings = new RenderParams(turf) { receiveShadows = true, camera = camera };
            // Terrain chunks include a generous tree-shadow margin. At close
            // zoom most ground cover in those chunks is outside the lens.
            var horizontal=plantView.eye.GetRow(0);
            var vertical=plantView.eye.GetRow(1);
            var wind=WindPhase(phase);
            float right=plantView.width+2,top=size+2;
            // The lens on a camp opens with the distance, and its last grass sinks into the ground far off.
            var ahead=plantView.eye.GetRow(2);
            float open=camera.orthographic ? 0 : Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad);
            float grassReach=open>0 ? Mathf.Max(GrassReach,2*size/open) : GrassReach;
            if (open>0) right=top=2;
            bool deep=Seat(camera,ahead,open);
            float treeLevel=TreeLevel(detail);
            foreach (var kind in kinds.Values)
            {
                int total=kind.Count+kind.Falling;
                if (total==0) continue;
                settings.material = kind.Material;
                settings.matProps = kind.Soil;
                var bounds=kind.Bounds;
                if (kind.Falling>0)
                {
                    Widen(ref bounds,kind.FallBounds,kind.Count==0);
                    kind.Falling=0;
                }
                settings.worldBounds = bounds;
                settings.shadowCastingMode = kind.Grass ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (kind.Tree)
                {
                    if (deep) DrawWood(settings,kind,total,phase);
                    else DrawTrees(settings,kind,kind.Visible,total,treeLevel,phase);
                    continue;
                }
                bool still=!kind.Grass && !kind.Shrub;
                if (still && !deep)
                {
                    DrawInstances(settings,kind.Look(detail),kind.Visible,total);
                    continue;
                }
                if (!still && Foliage<=0) continue;
                // Shear the vertical axis only. Roots stay planted and cached
                // transforms never accumulate drift. Gusts travel down-valley.
                float limit=kind.Yard ? YardLimit : GrassLimit;
                float grassHeight=1-.96f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(limit-6,limit,detail));
                float flex=still || kind.Debris || kind.Yard ? 0 : kind.Grass ? .32f : .085f;
                for (int step=0;step<(deep ? 3 : 1);step++)
                {
                    var mesh=deep ? kind.Look(step) : kind.Look(detail);
                    if (!mesh) continue;
                    int count=0;
                    for (int i=0;i<total;i++)
                    {
                        ref readonly var rootPose=ref kind.Visible[i];
                        if (deep && kind.Look(DetailAt(kind,rootPose))!=mesh) continue;
                        if (still)
                        {
                            windBatch[count++]=rootPose;
                            if (count==windBatch.Length) Flush();
                            continue;
                        }
                        if (Foliage<1 && Mathf.Repeat(rootPose.m03*7+rootPose.m23*13,1)>=Foliage) continue;
                        float depth=open>0 ? -ProjectRoot(ahead,rootPose) : 0;
                        if (kind.Grass && (depth>grassReach || Mathf.Abs(ProjectRoot(horizontal,rootPose))>right+depth*open*camera.aspect ||
                            Mathf.Abs(ProjectRoot(vertical,rootPose))>top+depth*open)) continue;
                        // Keep the roots in the survey so a different seat cannot inherit this view.
                        if (renderedHoles>0 && i<kind.Count &&
                            field.ViewedCraters.Weight(new Vector2(rootPose.m03,rootPose.m23))>.13f) continue;
                        var pose=rootPose;
                        if (kind.Grass)
                        {
                            pose.m11*=grassHeight*Mathf.InverseLerp(grassReach,.6f*grassReach,depth);
                            if (i<kind.Count && Traffic!=null) BendGrass(ref pose,phase);
                        }
                        float gust=Gust(wind,pose.m03,pose.m23);
                        pose.m01+=pose.m11*flex*gust;
                        pose.m21+=pose.m11*flex*.36f*gust;
                        if (flex>0 && pose.m03>=gustMin.x && pose.m03<=gustMax.x && pose.m23>=gustMin.y && pose.m23<=gustMax.y)
                        {
                            var root=new Vector2(pose.m03,pose.m23);
                            Vector2 bend=default;
                            foreach (var pulse in gusts)
                                bend+=Deflection(root-pulse.point,(tick-pulse.born)*Skirmish.Step,pulse.radius);
                            foreach (var wash in washes)
                                bend+=Lay(root-wash.centre,wash.peak,wash.speed,2*wind.x);
                            bend=Vector2.ClampMagnitude(bend,1)*(kind.Grass ? .88f : .23f);
                            pose.m01+=pose.m11*bend.x;
                            pose.m21+=pose.m11*bend.y;
                            pose.m11*=1-.55f*bend.sqrMagnitude;
                        }
                        windBatch[count++]=pose;
                        if (count==windBatch.Length) Flush();
                    }
                    Flush();

                    void Flush()
                    {
                        if (count==0) return;
                        Graphics.RenderMeshInstanced(settings,mesh,0,windBatch,count);
                        count=0;
                    }
                }
            }
            washes.Clear();
        }

        // A lens near the ground has a stone at its feet and a wood on the horizon in one picture. There everything is drawn as
        // finely as in a flat view where it is as large. The field's own lens keeps one step for all it shows.
        // The lens on a camp never stands quite still, so a small move changes nothing.
        (Vector4 ahead,Vector3 eye,float open) seat;
        bool Seat(Camera camera,Vector4 ahead,float open)
        {
            if (FieldCamera.Above(camera))
            {
                seat=default;
                return false;
            }
            var eye=camera.transform.position;
            if ((seat.eye-eye).sqrMagnitude>4 || ((Vector3)(seat.ahead-ahead)).sqrMagnitude>.006f || Mathf.Abs(seat.open-open)>.03f*open)
                seat=(ahead,eye,open);
            return true;
        }
        float DetailAt(Kind kind,in Matrix4x4 root) =>
            Mathf.Max(0,-ProjectRoot(seat.ahead,root))*seat.open/(kind.Tree || kind.Shrub ? Aside*DrawDistance : DrawDistance);
        // From above only the top of a crown shows. From the side one also sees its stems, and the sky between the leaves, which the
        // wider meshes close. Side by side at the size drawn they look alike three times as far off. Stones look alike at once.
        const float Aside=3;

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
            Shader.SetGlobalVector(GlassDrift,new Vector4(Battlefield.Breeze.x,Battlefield.Breeze.z,0,0)*phase);
            sceneryTime=phase;
        }

        static void Widen(ref Bounds all,in Bounds more,bool first)
        {
            if (first) all=more;
            else all.Encapsulate(more);
        }

        // What only throws a shadow needs no picture of its own. The ground's has no holes in it.
        internal void Shade(Camera camera,Mesh mesh,Matrix4x4[] poses,int count) =>
            DrawInstances(new RenderParams(turf)
            {
                camera=camera, shadowCastingMode=ShadowCastingMode.ShadowsOnly,
                worldBounds=new Bounds(field.Size.Center.World(0),new Vector3(field.Width,400,field.Height))
            },mesh,poses,count);

        internal static void DrawInstances(in RenderParams settings,Mesh mesh,Matrix4x4[] poses,int total)
        {
            for (int start=0;start<total;start+=BatchSize)
                Graphics.RenderMeshInstanced(settings,mesh,0,poses,Mathf.Min(BatchSize,total-start),start);
        }

        void DrawTrees(in RenderParams settings, Kind kind,Matrix4x4[] poses,int total,float level,float phase)
        {
            var middle=kind.Far ? kind.Far : kind.Mesh;
            var crown=kind.Crown ? kind.Crown : middle;
            if (level>=2)
            {
                // Sway is subpixel here. Submit cached transforms directly.
                DrawInstances(settings,crown,poses,total);
                return;
            }
            var near=level<1 ? kind.Mesh : middle;
            var far=level<1 ? middle : crown;
            float changed=(level<1 ? level : level-1)*Stands;
            int stand=(int)changed;
            float share=changed-stand, flex=.017f*Mathf.Min(1,2-level);
            Draw(settings,far,0,stand);
            Draw(settings,near,share>0 ? stand+1 : stand,Stands);
            if (share<=0) return;
            // The sprays of the wider mesh arrive in the order the others leave.
            var parted=settings;
            parted.matProps=changing;
            changing.SetFloat(Parting,share);
            Draw(parted,near,stand,stand+1);
            changing.SetFloat(Parting,1-share);
            Draw(parted,far,stand,stand+1);

            void Draw(in RenderParams with,Mesh mesh,int from,int to)
            {
                if (from>=to) return;
                for (int next=0;next<total;)
                {
                    int count=TreeBatch(poses,ref next,total,windBatch,from,to,flex,phase);
                    if (count>0) Graphics.RenderMeshInstanced(with,mesh,0,windBatch,count);
                }
            }
        }

        // The same wood seen along the ground: each tree at its own distance's step. How far one has parted goes in eighths,
        // so that all in the same eighth share a draw.
        const int Parts=8;
        readonly List<Matrix4x4>[] wood=System.Array.ConvertAll(new int[2*Parts+1],_=>new List<Matrix4x4>());

        // From 0, the finest mesh, over the middle one at Parts to the crown at twice that. Between them it stands in both.
        internal static int TreeStep(in Matrix4x4 root,float level)
        {
            if (level>=2) return 2*Parts;
            int band=(int)level;
            return Parts*band+Mathf.RoundToInt(Parts*Mathf.Clamp01((level-band)*Stands-Stand(root)));
        }

        void DrawWood(in RenderParams settings,Kind kind,int total,float phase)
        {
            var wind=WindPhase(phase);
            foreach (var trees in wood) trees.Clear();
            for (int i=0;i<total;i++)
            {
                var pose=kind.Visible[i];
                float level=TreeLevel(DetailAt(kind,pose));
                var trees=wood[TreeStep(pose,level)];
                Sway(ref pose,.017f*Mathf.Clamp01(2-level),wind);
                trees.Add(pose);
            }
            var middle=kind.Far ? kind.Far : kind.Mesh;
            var crown=kind.Crown ? kind.Crown : middle;
            var parted=settings;
            parted.matProps=changing;
            for (int step=0;step<wood.Length;step++)
            {
                if (wood[step].Count==0) continue;
                int band=step/Parts, part=step%Parts;
                var mesh=band==0 ? kind.Mesh : band==1 ? middle : crown;
                if (part==0)
                {
                    Draw(settings,mesh);
                    continue;
                }
                changing.SetFloat(Parting,part/(float)Parts);
                Draw(parted,mesh);
                changing.SetFloat(Parting,1-part/(float)Parts);
                Draw(parted,band==0 ? middle : crown);

                void Draw(in RenderParams with,Mesh shape)
                {
                    var trees=wood[step];
                    for (int start=0;start<trees.Count;start+=BatchSize)
                        Graphics.RenderMeshInstanced(with,shape,0,trees,Mathf.Min(BatchSize,trees.Count-start),start);
                }
            }
        }

        static void Sway(ref Matrix4x4 pose,float flex,Vector2 wind)
        {
            float sway=pose.m11*flex*Gust(wind,pose.m03,pose.m23);
            pose.m01+=sway;
            pose.m21+=sway*.36f;
        }

        // The next trees of these stands, bent by the wind.
        internal static int TreeBatch(Matrix4x4[] poses,ref int next,int total,Matrix4x4[] output,int from,int to,float flex,float phase)
        {
            var wind=WindPhase(phase);
            int count=0;
            for (;next<total && count<output.Length;next++)
            {
                var pose=poses[next];
                int stand=Stand(pose);
                if (stand<from || stand>=to) continue;
                Sway(ref pose,flex,wind);
                output[count++]=pose;
            }
            return count;
        }

        static Vector2 WindPhase(float phase) => new(phase*1.36f,phase*3.1f);
        internal static float Gust(float phase,float x,float z) => Gust(WindPhase(phase),x,z);
        static float Gust(Vector2 wind,float x,float z) =>
            Rising*(.42f+.38f*Mathf.Sin(wind.x-x*.23f-z*.09f)+.2f*Mathf.Sin(wind.y-x*.47f+z*.38f));

        static float ProjectRoot(in Vector4 row,in Matrix4x4 pose) =>
            row.x*pose.m03+row.y*pose.m13+row.z*pose.m23+row.w;

        // A stationary lens keeps its patch set. Clearing scenery or cutting grass counts even while parked.
        void UpdateVisibility(Camera camera,float size,float detail)
        {
            var view=(camera.worldToCameraMatrix,camera.projectionMatrix,size,size*camera.aspect);
            bool moved=!plantView.Equals(view);
            if (!moved && detail==plantDetail && !replanted) return;
            replanted=false;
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
                kind.Dirty=inRange && (kind.Dirty || !kind.InRange(plantDetail));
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
                    membershipChanged=true;
                    foreach (var batch in groups) batch.Kind.Dirty=true;
                }
            }
            if (!membershipChanged) return;
            // Spatial neighbours need not be adjacent in the original draw order.
            visiblePatches.Clear();
            foreach (var groups in patches)
                if (groups[0].InFrame) visiblePatches.Add(groups);
        }

        void Collect()
        {
            foreach (var groups in visiblePatches)
            foreach (var batch in groups)
            {
                var kind=batch.Kind;
                if (!kind.Dirty) continue;
                Widen(ref kind.Bounds,batch.Bounds,kind.Count==0);
                if (batch.Seeds!=null) Grow(batch);
                int needed=kind.Count+batch.Poses.Count;
                if (needed>kind.Visible.Length) System.Array.Resize(ref kind.Visible,Mathf.NextPowerOfTwo(needed));
                batch.Poses.CopyTo(kind.Visible,kind.Count);
                kind.Count+=batch.Poses.Count;
            }
            foreach (var kind in kinds.Values) kind.Dirty=false;
        }

        // Whether a tree or a shrub may stand between a lens this way off and a point: as wide and as high as its mesh.
        // With `fade`, trees give way instead: it takes the root of each whose crown stands before him, and only what stays counts.
        internal bool Behind(Vector3 at,float radius,Vector2 toLens,float climb,System.Action<Vector2> fade=null)
        {
            var a=at.Ground();
            var b=a+toLens*((tallest+radius)/climb);
            var margin=Vector2.one*(widest+radius);
            var first=Chunk(Vector2.Min(a,b)-margin);
            var last=Chunk(Vector2.Max(a,b)+margin);
            for (int z=first.y;z<=last.y;z++)
            for (int x=first.x;x<=last.x;x++)
            {
                if (!plants.TryGetValue(new Vector2Int(x,z),out var batches)) continue;
                foreach (var batch in batches)
                {
                    if (!batch.Kind.Tree && !batch.Kind.Shrub) continue;
                    var shape=batch.Kind.Mesh.bounds;
                    float wide=Mathf.Max(shape.extents.x,shape.extents.z);
                    foreach (var pose in batch.Poses)
                    {
                        var root=new Vector2(pose.m03,pose.m23);
                        float reach=wide*pose.m11+radius, along=Vector2.Dot(root-a,toLens);
                        float side=(root-a-toLens*along).sqrMagnitude;
                        if (along<-reach || side>reach*reach) continue;
                        float top=shape.max.y*pose.m11;
                        if (at.y-radius+Mathf.Max(0,along-reach)*climb>=pose.m13+top) continue;
                        if (fade==null || !batch.Kind.Tree) return true;
                        // A fir is a cone. The way to the lens comes nearest to its side where the cone is so wide.
                        float slope=wide*pose.m11*climb/top, over=(at.y+along*climb-pose.m13)/top;
                        if (along>0 && Mathf.Sqrt(side*Mathf.Max(0,1-slope*slope))<wide*pose.m11*(1-over)+radius) fade(root);
                    }
                }
            }
            return false;
        }
        // Of all trees and shrubs, in metres.
        float tallest, widest;

        public void Dispose()
        {
            Shader.SetGlobalVector("_Vale",Vector4.zero);
            if (sun && sun.cookie==cloudCover) sun.cookie=null;
            if (cloudCover) Object.Destroy(cloudCover);
            if (clearedCrowns) Object.Destroy(clearedCrowns);
            Trenches.Dispose();
            Snow?.Dispose();
            Object.Destroy(turf);
            foreach (var patch in tiles.Values) if (patch.Mesh) Object.Destroy(patch.Mesh);
            foreach (var block in blocks) Object.Destroy(block.Mesh);
            foreach (var mesh in country.Values) Object.Destroy(mesh);
        }
    }
}
