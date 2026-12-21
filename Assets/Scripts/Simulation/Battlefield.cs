#if SILTLINE_WATCH
extern alias Imported;
#endif
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Preserve the numeric IDs used by saved preferences and LAN settings.
    public enum District { Alder, Frostmill, DryHollow, WhiteBasin, RedSalt, Foundry }

    public readonly struct FieldSize
    {
        public FieldSize(District district) { }
        public static FieldSize Standard => default;
        public int Width => 1280;
        public int Height => 1024;
        public Vector2 Center => new(Width*.5f,Height*.5f);
        public Vector2 Mirror(Vector2 p) => new(Width-p.x,Height-p.y);
        public bool Inside(Vector2 p,float margin=0) =>
            p.x>=margin && p.x<Width-margin && p.y>=margin && p.y<Height-margin;
        public Vector2 Clamp(Vector2 p,float margin=.5f) =>
            new(Mathf.Clamp(p.x,margin,Width-margin),Mathf.Clamp(p.y,margin,Height-margin));

        static readonly string[] squares=new string[8*6];
        public string Grid(Vector2 at)
        {
            int column=Mathf.Clamp((int)(at.x*8/Width),0,7);
            int row=Mathf.Clamp((int)((Height-at.y)*6/Height),0,5);
            return squares[row*8+column] ??= $"{(char)('A'+column)}{row+1}";
        }
    }

    [Serializable]
    public sealed class Vale
    {
        [Serializable]
        public struct Prop
        {
            public string model;
            public string variety;
            public bool Crop => variety is "Grain" or "Sunflower" or "Maize" or "Lavender" or "Flax";
            public float x, z, size, yaw, radius;
            public Vector2 Point => new Vector2(x, z);
        }

        public Prop[] props;
        public Vector2 home;
        public Vector2[] relays;
        public float[] middle, halfWidth;
        public int[] bridges;
        [NonSerialized] public int[] levels;
        public string roads;
        public District Id { get; private set; }
        public FieldSize Size => FieldSize.Standard;
        public bool Winter => false;
        public bool OpenCountry => false;
        public bool HasRiver => false;
        public string Name => Title(Id);
        public static District Normalize(District id) => id==District.Foundry ? id : District.RedSalt;
        public static string Title(District id) => id==District.Foundry ? "Foundry" : "Red Salt";
        internal static string SurveyPath(District id) => id==District.Foundry ? "Field/Foundry" : "Field/RedSalt";

        // Batch editors and grouped captures have fixed inputs for the life
        // of the process. Keep the decoded survey private. Tests legitimately
        // flatten terrain, remove props and change roads on their own copy.
        static Vale batchSurvey;
        public static Vale Load() => Load(District.RedSalt);
        public static Vale Load(bool winter=false) => Load();

        public static Vale Load(District id=District.RedSalt)
        {
            id=Normalize(id);
            bool grouped=Application.isBatchMode && (Application.isEditor || SavedOptions.Flag("-siltline-scenarios"));
            if (grouped)
            {
                if (batchSurvey?.Id!=id) batchSurvey=ReadSurvey(id);
                return batchSurvey.CopySurvey();
            }
            return ReadSurvey(id);
        }

        Vale CopySurvey()
        {
            var copy=(Vale)MemberwiseClone();
            copy.props=(Prop[])props.Clone();
            copy.relays=(Vector2[])relays.Clone();
            copy.middle=(float[])middle.Clone();
            copy.halfWidth=(float[])halfWidth.Clone();
            copy.bridges=(int[])bridges.Clone();
            copy.levels=(int[])levels.Clone();
            return copy;
        }

        static Vale ReadSurvey(District id)
        {
            string path=SurveyPath(id);
            var survey=Resources.Load<TextAsset>(path);
            if (!survey) throw new InvalidOperationException("Missing terrain survey: "+path);
#if SILTLINE_WATCH
            // JsonUtility only recognizes nested Prop records registered during import.
            var data=JsonUtility.FromJson<Imported::Siltline.Vale>(survey.text);
            var map=new Vale { home=data.home, relays=data.relays, middle=data.middle, halfWidth=data.halfWidth,
                bridges=data.bridges, roads=data.roads, props=Array.ConvertAll(data.props,
                    p=>new Prop { model=p.model,variety=p.variety,x=p.x,z=p.z,size=p.size,yaw=p.yaw,radius=p.radius }) };
#else
            var map=JsonUtility.FromJson<Vale>(survey.text);
#endif
            map.Id=id;
            if (map.middle?.Length!=0 || map.halfWidth?.Length!=0 || map.bridges?.Length!=0)
                throw new InvalidOperationException("Wrong terrain dimensions in "+path);
            var heights=Resources.Load<TextAsset>(path+"Heights");
            int count=(map.Size.Width+1)*(map.Size.Height+1);
            if (!heights || heights.dataSize!=count*sizeof(short))
                throw new InvalidOperationException("Missing or incorrectly sized terrain heights for "+path);
            var samples=heights.GetData<short>();
            map.levels=new int[count];
            for (int i=0;i<count;i++)
                map.levels[i]=BitConverter.IsLittleEndian ? samples[i] : BinaryPrimitives.ReverseEndianness(samples[i]);
            return map;
        }

        // Extra assembly areas also clear the shade baked into the canopy.
        internal IReadOnlyList<Prop> SurveyClearedTrees { get; private set; }

        // Only a multi-army match needs the two additional assembly areas.
        // Keep the district shared by the menu and other games unchanged.
        int extraArmies;
        internal int Armies => 2+extraArmies;
        internal Vale WithArmies(int count)
        {
            if (count==Armies) return this;
            var field=CopySurvey();
            field.extraArmies=count-2;
            var trees=new List<Prop>(SurveyClearedTrees??Array.Empty<Prop>());
            var lots=new List<Prop>(props);
            for (int i=2;i<count;i++)
            {
                var yard=Skirmish.Home(this,MatchRules.SideAt(i));
                lots.RemoveAll(p=>
                {
                    if ((p.Point-yard).sqrMagnitude>24*24) return false;
                    if (Battlefield.Tree(p.model)) { trees.Add(p); return true; }
                    return p.model is "Tuft" or "Brush" or "Stone" or "SplitRail" or "Waypost";
                });
                int stride=Size.Width+1, x=(int)yard.x, z=(int)yard.y;
                int level=levels[z*stride+x];
                for (int j=-28;j<=28;j++)
                for (int k=-28;k<=28;k++)
                {
                    int at=(z+j)*stride+x+k;
                    float blend=Mathf.InverseLerp(28,12,Mathf.Sqrt(k*k+j*j));
                    field.levels[at]=Mathf.RoundToInt(Mathf.Lerp(levels[at],level,blend));
                }
            }
            field.props=lots.ToArray();
            field.SurveyClearedTrees=trees;
            return field;
        }
    }

    public static class Coordinates
    {
        public static Vector3 World(this Vector2 p, float height) => new Vector3(p.x, height, p.y);
        public static Vector2 Ground(this Vector3 p) => new Vector2(p.x, p.z);
    }

    // The view samples the same envelope between ticks. Cache the integer
    // sample once for all observers, independent of camera and detail settings.
    internal readonly struct SmokeCloud
    {
        public const int Lifetime=280;
        internal const float MaxRadius=4;
        public readonly Vector3 Origin;
        public readonly int Tick,Side;
        readonly Vector3 center;
        readonly float radiusSquared,density;

        internal SmokeCloud(Vector3 origin,int tick,int side,int now) : this()
        {
            Origin=origin;
            Tick=tick;
            Side=side;
            center=Center(now,out float r);
            radiusSquared=r*r;
            density=r>0 ? Opacity(now)/radiusSquared : 0;
        }

        public float Radius(float tick) => Mathf.SmoothStep(0,MaxRadius,(tick-Tick)/48);
        public float Opacity(float tick) => Mathf.SmoothStep(0,1,(tick-Tick)/22)*
            Mathf.SmoothStep(0,1,(Tick+Lifetime-tick)/100);
        public Vector3 Center(float tick) => Center(tick,out _);
        internal Vector3 Center(float tick,out float radius)
        {
            radius=Radius(tick);
            return Origin+Vector3.up*(radius*.41f)+Battlefield.Breeze*(Mathf.Max(0,tick-Tick)*Skirmish.Step*.21f);
        }

        internal bool InBounds(Vector2 low,Vector2 high) => density!=0 &&
            center.x>=low.x && center.x<=high.x && center.z>=low.y && center.z<=high.y;

        // Integrate a soft sphere (density falls with squared radius) only
        // along the part of the sight segment actually inside the cloud.
        internal float Depth(Vector3 eye,Vector3 dir,float length)
        {
            var offset=center-eye;
            float along=Vector3.Dot(offset,dir);
            float chord=radiusSquared-(offset-dir*along).sqrMagnitude;
            if (chord<=0 || density==0) return 0;
            float half=Mathf.Sqrt(chord);
            float lo=Mathf.Max(-half,-along),hi=Mathf.Min(half,length-along);
            return hi<=lo ? 0 : density*(hi-lo)*(chord-(lo*lo+lo*hi+hi*hi)/3);
        }
    }

    internal sealed class BridgeSpan
    {
        internal const float TrackOffset=1.086f, TrackWidth=.738f, TrackLift=.0845f;
        internal const float HalfLength=9, Width=6.5f;
        internal float HalfWidth => Width*.5f;
        internal readonly int Id;
        internal readonly bool Road;
        internal readonly Vector2 Center,Axis,A,B;
        internal readonly List<(Vector2 point,Travel mode)> Lanes=new();
        readonly float level,grade;
        internal int Strength, Fuse, ArmedBy, FellAt=-1;
        internal Vector3 Charge;
        internal bool Temporary;
        internal bool Open => Strength>0;
        internal bool Ruined => !Open && FellAt>=0;

        internal BridgeSpan(int id,Vector2 center,Vector2 axis,Battlefield field,BridgeSpan original,bool road)
        {
            Id=id;
            Road=road;
            Center=center;
            Axis=axis;
            A=center-axis*HalfLength;
            B=center+axis*HalfLength;
            Strength=road ? 100 : 0;
            // A planning survey shares the excavated bed, never another game's damage.
            if (original!=null) { level=original.level; grade=original.grade; return; }
            float a=field.Bed(A), b=field.Bed(B);
            level=(a+b)*.5f+.06f;
            grade=(b-a)/(2*HalfLength);
        }

        internal float Along(Vector2 p) => Vector2.Dot(p-Center,Axis);
        internal float Across(Vector2 p) => Vector2.Dot(p-Center,Vector2.Perpendicular(Axis));
        internal float Height(Vector2 p) => level+Along(p)*grade;
        internal float BoardHeight(Vector2 p,Vector2 halfTread=default)
        {
            // A wide track can rest on a raised strip even when its centre misses.
            float width=Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(Axis),halfTread));
            bool board=Mathf.Abs(Mathf.Abs(Across(p))-TrackOffset)<=TrackWidth*.5f+width;
            return Height(p)+(board ? TrackLift : 0);
        }
        internal bool Contains(Vector2 p,float width) => Mathf.Abs(Along(p))<=HalfLength && Mathf.Abs(Across(p))<=width;

        // A cell straddling a deck edge has a discontinuity. Clip the ray to the
        // deck plane separately from the bilinear earth below it.
        internal bool Blocks(Vector2 a,double start,Vector2 b,double end)
        {
            double low=start-Height(a), high=end-Height(b);
            if (low>=0 && high>=0) return false;
            double enter=0, leave=1;
            return Clip(Along(a),Along(b),HalfLength) && Clip(Across(a),Across(b),HalfWidth) &&
                low+(high-low)*(low<high ? enter : leave)<0;

            bool Clip(double first,double last,double half)
            {
                if (first==last) return Math.Abs(first)<=half;
                double near=first<last ? -half : half;
                enter=Math.Max(enter,(near-first)/(last-first));
                leave=Math.Min(leave,(-near-first)/(last-first));
                return enter<=leave;
            }
        }
    }

    public sealed class Battlefield
    {
        public readonly FieldSize Size;
        public int Width => Size.Width;
        public int Height => Size.Height;
        internal const int Border = 32; // Surveyed land beyond the playable area.
        public const float DeckHeight = 1.24f;
        internal static readonly Vector3 Breeze=new(1.24f,0,.45f);
        internal readonly List<SmokeCloud> Smoke=new(8);
        public readonly Vale Layout;
        internal readonly (string model,Vector2 at,float yaw,int side)[] FixedWorks;
        public readonly Routes Routes;
        internal readonly List<BridgeSpan> Bridges=new(4);
        internal int BridgeRevision { get; private set; }
        internal int SurfaceRevision => Cuts.Count+BridgeRevision;
        public readonly List<(Vector2 a, Vector2 b,int front)> Cuts = new();
        internal readonly CraterBed Craters=new();
        readonly CraterBed[] craterReports={new(0),new(1),new(2),new(3)};
        internal CraterBed KnownCraters(int side) => side==0 ? Craters : craterReports[MatchRules.IndexOf(side)];
        // Presentation only. A blind fire mission must not expose a change in the ground.
        internal CraterBed ViewedCraters;
        internal int CraterVersion => ViewedCraters?.Version ?? 0;
        internal int GroundVersion => SurfaceRevision+CraterVersion;
        internal int PhysicalRevision => SurfaceRevision+Craters.Holes.Count;
        internal readonly List<TrenchHub> TrenchHubs = new();
        internal TrenchBanks Banks { get; private set; }
        internal void AddHub(TrenchHub hub)
        {
            TrenchHubs.Add(hub);
            Banks?.Connect(hub);
        }
        public readonly List<Structure> Structures = new List<Structure>();
        readonly int districtStructures;
        internal readonly List<Section> Residents = new List<Section>();
        // Finished sandbag walls, wire and tank traps, for the view and the chart.
        public readonly List<(Works type, Vector2 a, Vector2 b, int side)> Defences = new List<(Works, Vector2, Vector2, int)>();
        // BlockLine also receives the laid portions of unfinished walls.
        internal const float BagHeight=1.15f, BagHalfWidth=.228f, BagMargin=2;
        internal readonly List<(Vector2 at,Vector2 axis,float half,float ground)> Sandbags=new();
        internal readonly List<(int first,int end,Vector2 low,Vector2 high)> BagRuns=new();
        Vector2 lastBagEnd;
        // Open ground next to each main yard that every doorstep must connect to.
        readonly Vector2[] aprons;
        public Vector2 Yard => aprons[0];
        public Vector2 Opposite => aprons[1];
        internal Vector2 Apron(int side) => aprons[MatchRules.IndexOf(side)];
        internal Vector2 Front(int side) => aprons.Length>2 ? Size.Center : side==1 ? Opposite : Yard;
        internal Vector2 Outward(int side,Vector2 at)
        {
            var home=Apron(side);
            var toward=Front(side)-at;
            // Past the objective the map centre can be directly behind the formation.
            if (toward.sqrMagnitude>1 && Vector2.Dot(toward,at-home)>=0) return toward;
            return (at-home).sqrMagnitude>1 ? at-home : Front(side)-home;
        }
        // Most sight samples clear the entire cell. Maintain the top when
        // terrain changes so the inner loop only needs a single comparison.
        struct SightCell
        {
            internal float Top;
            internal readonly float Ceiling;
            internal (Structure building,float top,int bag,TrenchBanks.Cut bank)[] Walls;
            float silhouette, canopy;
            internal SightCell(float ceiling)
            {
                Top=Ceiling=ceiling;
                Walls=null;
                // Zero is a real height above some trench floors.
                silhouette=canopy=float.NegativeInfinity;
            }
            internal float Silhouette { get=>silhouette; set { silhouette=value; Update(); } }
            internal float Canopy { get=>canopy; set { canopy=value; Update(); } }
            internal readonly float Obstacle => Mathf.Max(canopy,silhouette);
            internal readonly bool Blocks(Battlefield map,double low,Vector3 a,Vector3 b,Structure from,Structure into,ref (Structure room,int prop) tested,
                SurveyMask survey=null,int slot=-1)
            {
                foreach (ref readonly var wall in Walls.AsSpan())
                {
                    if (wall.top<=low) continue;
                    if (wall.bank!=null)
                    {
                        if (ShotPath.Crosses(wall.bank,a,b)) return true;
                        continue;
                    }
                    var room=wall.building;
                    if (room==null)
                    {
                        // Static props use the negative indices. A scenery ray
                        // and a bullet visit exactly the same solid faces.
                        if (wall.bag<0)
                        {
                            if (tested.prop==wall.bag) continue;
                            tested.prop=wall.bag;
                            var obstacle=map.scenery[~wall.bag];
                            if (obstacle.Site!=null && survey!=null && survey.Unpublished(obstacle.Site)) continue;
                            if (slot<0 ? ShotPath.Crosses(obstacle,a,b) :
                                ShotPath.Crosses(obstacle,a,b,ref map.sightLines[slot].Blocker.Panel)) return true;
                            continue;
                        }
                        if (survey!=null && survey.Unpublished(wall.bag)) continue;
                        if (ShotPath.CrossesBag(map,wall.bag,a,b)) return true;
                        continue;
                    }
                    if (room==from || room==into || room==tested.room) continue;
                    // Test the entire ray once, even when a breach spans several grid cells.
                    tested.room=room;
                    if (slot<0 ? ShotPath.Crosses(map,room,a,b) :
                        ShotPath.Crosses(map,room,a,b,ref map.sightLines[slot].Blocker.Panel)) return true;
                }
                return false;
            }
            internal void AddWall((Structure building,float top,int bag,TrenchBanks.Cut bank)[] wall)
            {
                // One shared entry for every cell touched by this object, except overlaps.
                if (Walls==null) Walls=wall;
                else
                {
                    Array.Resize(ref Walls,Walls.Length+1);
                    Walls[^1]=wall[0];
                }
                Top=Mathf.Max(Top,wall[0].top);
            }
            internal void RefreshWall(TrenchBanks.Cut cut,bool keep,int prop=0,Structure building=null)
            {
                if (Walls==null) return;
                for (int i=0;i<Walls.Length;i++)
                {
                    if (Walls[i].bank!=cut || cut==null && (Walls[i].building!=building || Walls[i].bag!=prop)) continue;
                    // Preserve swap-remove then append order without resizing a retained overlap.
                    Walls[i]=Walls[^1];
                    if (keep) Walls[^1]=cut.Wall[0];
                    else if (Walls.Length==1) Walls=null;
                    else if (Walls.Length==2 && Walls[0].bank is { } other) Walls=other.Wall;
                    else Array.Resize(ref Walls,Walls.Length-1);
                    Update();
                    return;
                }
            }
            internal void Update()
            {
                Top=Mathf.Max(Ceiling,Obstacle);
                if (Walls!=null)
                    foreach (var wall in Walls) Top=Mathf.Max(Top,wall.top);
            }
        }
        // Bare ground needs only its surveyed height. Allocate the wall and
        // canopy records one 4 m tile at a time, independently for each map.
        readonly float[] ceilings;
        readonly SightCell[][] sight;
        static int LocalCell(int x,int z) => (z&(TileSize-1))*TileSize+(x&(TileSize-1));
        SightCell ReadSight(int x,int z) => sight[Tile(x,z)] is { } cells ?
            cells[LocalCell(x,z)] : new SightCell(ceilings[z*Width+x]);
        readonly int[] sightEdits;
        int sightRevision=1,shellRevision=1;
        internal int SightRevision => sightRevision;
        // Physical edits advance once per stamped hole. Each survey tracks
        // discovery separately, so an unseen impact cannot flush every eye.
        internal int SurveyRevision => sightRevision-Craters.Holes.Count;
        internal void ShellChanged() => shellRevision=NextSightRevision();

        int NextSightRevision()
        {
            if (sightRevision<int.MaxValue) return ++sightRevision;
            Array.Clear(sightLines,0,sightLines.Length);
            Array.Clear(sightEdits,0,sightEdits.Length);
            return shellRevision=sightRevision=1;
        }

        // Use the existing 16 m scenery grid for both construction and excavation.
        int SightBlock(int x,int z) => z/GrowthCell*GrowthColumns+x/GrowthCell;
        ref SightCell EditSight(int cell)
        {
            int z=cell/Width,x=cell-z*Width;
            int block=SightBlock(x,z);
            sightEdits[block]=NextSightRevision();
            int tile=Tile(x,z);
            blockTops[block]=tileTops[tile]=float.PositiveInfinity;
            var cells=sight[tile];
            if (cells==null)
            {
                cells=sight[tile]=new SightCell[TileSize*TileSize];
                int origin=(z&~(TileSize-1))*Width+(x&~(TileSize-1));
                for (int j=0;j<TileSize;j++)
                for (int i=0;i<TileSize;i++)
                    cells[j*TileSize+i]=new SightCell(ceilings[origin+j*Width+i]);
            }
            return ref cells[LocalCell(x,z)];
        }
        ushort[,] fences;
        // Remaining scenery a job can clear, by 16 m cell, so starting a job
        // looks only at the ground round it, never at every tuft on the map.
        const int GrowthCell = 16;
        int GrowthColumns => Width/GrowthCell;
        readonly List<Vale.Prop>[] growth;
        readonly List<Scenery> scenery=new();
        readonly List<int>[] propCells;
        float propReach;
        readonly List<Structure>[] shotCells;
        readonly List<Structure> shotCandidates=new();
        (int x0,int z0,int x1,int z1,int count) shotBounds;
        int indexedStructures;
        float shotReach;
        internal readonly List<(Vale.Prop prop,int tick,int side,Vector2 direction)> Cleared = new();
        internal static bool Tree(string model) => model.StartsWith("Fir",StringComparison.Ordinal) ||
            model.StartsWith("Aspen",StringComparison.Ordinal);
        readonly bool[][] cover;
        readonly byte[] roads;
        int Stride => Width+1;
        readonly float[] surface;
        // The highest corner plus the most a trench's spoil raises it.
        // A sight line above this bound needs no exact height in the cell.
        const float Spoil = .23f;
        const int TileShift=2, TileSize=1<<TileShift;
        const byte TrenchTile=1, CraterTile=2;
        readonly byte[] dugTiles;
        readonly float[] tileTops,blockTops;
        readonly int tileColumns;
        int Tile(int x,int z) => (z>>TileShift)*tileColumns+(x>>TileShift);

        // Cell ceilings already include the full spoil allowance. Only edits
        // to scenery and walls can change a tile's bound, in either direction.
        float RefreshTop(int x,int z,int tile)
        {
            float high=float.NegativeInfinity;
            if (sight[tile] is { } cells)
            {
                foreach (ref readonly var cell in cells.AsSpan()) high=Mathf.Max(high,cell.Top);
            }
            else
            {
                for (int j=z;j<z+TileSize;++j)
                for (int i=x;i<x+TileSize;++i)
                    high=Mathf.Max(high,ceilings[j*Width+i]);
            }
            return tileTops[tile]=high;
        }

        float RefreshBlock(int x,int z)
        {
            float high=float.NegativeInfinity;
            for (int j=z;j<z+GrowthCell;j+=TileSize)
            for (int i=x;i<x+GrowthCell;i+=TileSize)
            {
                int tile=Tile(i,j);
                float top=tileTops[tile];
                high=Mathf.Max(high,top==float.PositiveInfinity ? RefreshTop(i,j,tile) : top);
            }
            return blockTops[SightBlock(x,z)]=high;
        }

        // A half-metre sampling lattice is shared by the terrain mesh and the movement model.
        readonly float[][] brush;
        readonly float[] uncut;
        bool hasExcavation;

        public Battlefield(Vale layout) : this(layout,null) {}

        // The planner sees the starting district. Only immutable survey samples
        // are shared. Cuts, obstacles, damage and routes belong to each field.
        internal Battlefield Survey() => new(Layout,this);

        Battlefield(Vale layout,Battlefield source)
        {
            Layout = layout;
            Size=layout.Size;
            Routes=new Routes(Size);
            tileColumns=Width/TileSize;
            int tileCount=tileColumns*(Height/TileSize);
            sight=new SightCell[tileCount][];
            ceilings=source?.ceilings ?? new float[Width*Height];
            growth=new List<Vale.Prop>[GrowthColumns*(Height/GrowthCell)];
            propCells=new List<int>[growth.Length];
            sightEdits=new int[growth.Length];
            shotCells=new List<Structure>[growth.Length];
            cover=new bool[Height*2][];
            surface=source?.surface ?? new float[Stride*(Height+1)];
            dugTiles=new byte[tileCount];
            tileTops=new float[tileCount];
            blockTops=new float[growth.Length];
            // Most half-metre rows never see a trench. Share an untouched row until the first cut.
            brush=new float[Height*2+1][];
            uncut=new float[Width*2+1];
            System.Array.Fill(brush,uncut);
            if (source!=null) roads=source.roads;
            else if (!string.IsNullOrEmpty(layout.roads))
            {
                roads=Convert.FromBase64String(layout.roads);
                if (roads.Length!=(Width*Height+7)/8) throw new ArgumentException("Road mask does not match the battlefield");
            }
            if (source==null)
                for (int i=0;i<surface.Length;i++) surface[i]=layout.levels[i]*.01f;
            BridgeCuts(source);
            for (int z = 0; z < Height; ++z)
            for (int x = 0; x < Width; ++x)
            {
                int i=z*Stride+x;
                if (source==null)
                {
                    float high=Mathf.Max(Mathf.Max(surface[i],surface[i+1]),Mathf.Max(surface[i+Stride],surface[i+Stride+1]));
                    ceilings[z*Width+x]=Mathf.Max(ceilings[z*Width+x],high+Spoil);
                }
                // Gradient of the bilinear ground at the cell centre. A
                // surfaced road replaces the soil below.
                float dx=surface[i+1]-surface[i]+surface[i+Stride+1]-surface[i+Stride];
                float dz=surface[i+Stride]-surface[i]+surface[i+Stride+1]-surface[i+1];
                if (dx*dx+dz*dz>4*.32f*.32f && !OnRoad(new Vector2(x+.5f,z+.5f))) Routes.Steep(x,z);
            }
            // Movement reserves the whole apron. The force supplies the actual building.
            BlockSite(layout.home,6,footprint:true);
            BlockSite(Size.Mirror(layout.home),6,footprint:true);
            for (int i=2;i<layout.Armies;i++)
                BlockSite(Skirmish.Home(layout,MatchRules.SideAt(i)),6,footprint:true);
            FixedWorks=new[]
            {
                ("Stores",layout.home+new Vector2(3,-7.6f),-19f,1),
                ("Stores",layout.home+new Vector2(-8,2),71f,1),
                ("Relay",layout.relays[1],0f,0)
            };
            foreach (var (model,at,yaw,_) in FixedWorks)
            {
                if (!Size.Inside(at)) continue;
                bool stores=model=="Stores";
                BlockSite(at,stores ? 1.37f : 3.6f,footprint:true);
                float k=Blueprint.ModelScale(model);
                AddCover(new Scenery(Architecture.Cover(model),at.World(Natural(at)),
                    Quaternion.Euler(0,yaw,0),new(k,1,k),stores ? CoverMaterial.Timber : CoverMaterial.Metal));
            }
            BlockSite(layout.relays[0],3.6f,footprint:true);
            BlockSite(layout.relays[2],3.6f,footprint:true);
            var enterable = new List<Vale.Prop>();
            foreach (var prop in layout.props)
            {
                if (Structure.Enterable(prop.model) && Size.Inside(prop.Point)) enterable.Add(prop);
                if (!Size.Inside(prop.Point)) continue;
                if (prop.model is "Tuft" or "Brush" or "SplitRail" or "Waypost" || Tree(prop.model))
                {
                    int cell = (int)prop.z/GrowthCell*GrowthColumns+(int)prop.x/GrowthCell;
                    (growth[cell] ??= new List<Vale.Prop>()).Add(prop);
                    MarkGrowth(prop,false);
                    continue;
                }
                if (prop.radius<0) continue;
                var mesh=PlaceCover(prop);
                if (mesh?.WallPath is {Length:>1} path)
                {
                    // Wall slots let infantry hug either face and round the end of the return.
                    Vector2 At(Vector2 v) => Footprint.ToWorld(new Vector2(-v.x,v.y)*prop.size,prop.Point,prop.yaw);
                    for (int i=1;i<path.Length;i++)
                    {
                        var a=At(path[i-1]);
                        var b=At(path[i]);
                        Routes.Wall(a,b);
                        BlockStrip(a,b,2.1f,Travel.Wheel);
                    }
                    continue;
                }
                if (prop.radius > 0)
                {
                    BlockSite(prop.Point,prop.radius,prop.radius > 2 ? 4.6f : 1.15f,mesh!=null || Structure.Enterable(prop.model));
                    continue;
                }
                bool rock = prop.model == "Stone";
                BlockSite(prop.Point, rock ? 1.7f * prop.size : .55f, rock ? 1.9f*prop.size : 5.4f*prop.size,mesh!=null);
            }
            // The two search sites stand on the outer relays.
            Structures.Add(new Structure(0,"Farm",layout.Id==District.Foundry?"Pump house":"Well House",layout.relays[0],12,3.6f,Routes));
            Structures.Add(new Structure(1,"Mill",layout.Id==District.Foundry?"Machine shop":"Salt Works",layout.relays[2],-34,3.6f,Routes));
            foreach (var prop in enterable)
            {
                Structures.Add(new Structure(Structures.Count,prop.model,null,
                    prop.Point,prop.yaw,prop.radius,Routes));
            }
            // Label connected ground once, after every rotated footprint is solid.
            districtStructures=Structures.Count;
            // On a clear plateau the nearest free cells around the FOB tie.
            // Give each route the same inward-facing start on its own apron.
            aprons=new Vector2[layout.Armies];
            var apron=layout.home;
            apron+=(Size.Mirror(apron)-apron).normalized*8;
            Routes.Nearest(apron,Travel.Foot,out aprons[0]);
            Routes.Nearest(Size.Mirror(apron),Travel.Foot,out aprons[1]);
            for (int i=2;i<aprons.Length;i++)
            {
                var home=Skirmish.Home(layout,MatchRules.SideAt(i));
                Routes.Nearest(home+(Size.Center-home).normalized*8,Travel.Foot,out aprons[i]);
            }
            foreach (var building in Structures)
            {
                building.SetDoor(Routes,Yard);
                Silhouette(building);
            }
            IndexShotCells();
            Array.Fill(tileTops,float.PositiveInfinity);
            for (int z=0;z<Height;z+=GrowthCell)
            for (int x=0;x<Width;x+=GrowthCell)
                RefreshBlock(x,z);
            // Split the ground into pieces now, not in the first tick that asks.
            Routes.Prepare();
        }

        void MarkGrowth(Vale.Prop prop,bool remove)
        {
            var at=prop.Point;
            if (Tree(prop.model))
            {
                Routes.Scenery(at,1.1f,Travel.Foot,remove);
                Routes.Scenery(at,2.23f,Travel.Wheel,remove);
                if (remove) Fell(prop);
                else if (PlaceCover(prop)==null) MarkCanopy(prop);
            }
            else if (prop.model=="SplitRail")
            {
                fences??=new ushort[Width*2,Height*2];
                var step=(Quaternion.Euler(0,prop.yaw,0)*Vector3.right).Ground()*.249f;
                for (int n=-7;n<=7;n++)
                {
                    var p=at+step*n;
                    if (!Size.Inside(p)) continue;
                    ref ushort count=ref fences[(int)(p.x*2),(int)(p.y*2)];
                    count=checked((ushort)(count+(remove ? -1 : 1)));
                    Routes.Scenery(p,1.67f,Travel.Wheel,remove);
                }
            }
        }

        void MarkCanopy(Vale.Prop prop)
        {
            int x=(int)prop.x,z=(int)prop.z;
            ref var cell=ref EditSight(z*Width+x);
            cell.Canopy=Mathf.Max(cell.Canopy,Natural(prop.Point)+5.4f*prop.size);
        }

        // Called once, on actual work rather than the placement preview. The
        // shared Vale is immutable: each match owns its own remaining scenery.
        internal void ClearGrowth(Assignment job,int tick)
        {
            if (job.Building!=null && !job.Hardening) return;
            float edge=job.Line ? job.Plan.Width*.5f : 0;
            float range=(job.Line ? job.Length+edge : job.Plan.Radius)+4;
            var focus=job.Focus;
            felled.Clear();
            int x0=Mathf.Max(0,(int)((job.Start.x-range)/GrowthCell)), x1=Mathf.Min(GrowthColumns-1,(int)((job.Start.x+range)/GrowthCell));
            int z0=Mathf.Max(0,(int)((job.Start.y-range)/GrowthCell)), z1=Mathf.Min(growth.Length/GrowthColumns-1,(int)((job.Start.y+range)/GrowthCell));
            for (int cz=z0;cz<=z1;cz++)
            for (int cx=x0;cx<=x1;cx++)
            {
                var list=growth[cz*GrowthColumns+cx];
                if (list==null) continue;
                for (int i=list.Count-1;i>=0;i--)
                {
                    var prop=list[i];
                    if ((prop.Point-job.Start).sqrMagnitude>range*range) continue;
                    float padding=Tree(prop.model) ? 1.55f : prop.model=="Brush" ? .9f :
                        prop.Crop ? .78f : .42f;
                    if (prop.model=="SplitRail")
                    {
                        var step=(Quaternion.Euler(0,prop.yaw,0)*Vector3.right).Ground()*.249f;
                        bool hit=false;
                        for (int n=-7;n<=7 && !hit;n++) hit=job.Away(prop.Point+step*n)<=edge+padding;
                        if (!hit) continue;
                    }
                    else if (job.Away(prop.Point)>edge+padding) continue;
                    MarkGrowth(prop,true);
                    var push=prop.Point-focus;
                    if (push.sqrMagnitude<.001f) push=Vector2.right;
                    if (prop.model=="SplitRail")
                    {
                        var normal=(Quaternion.Euler(0,prop.yaw,0)*Vector3.forward).Ground();
                        push=Vector2.Dot(normal,push)<0 ? -normal : normal;
                    }
                    Cleared.Add((prop,tick,job.Side,push.normalized));
                    list[i]=list[list.Count-1];
                    list.RemoveAt(list.Count-1);
                }
            }
            // A tree's canopy fills its own one-metre cell: redo just those
            // cells from the trees still standing in them.
            foreach (var tree in felled)
            {
                int x=(int)tree.x, z=(int)tree.z;
                EditSight(z*Width+x).Canopy=float.NegativeInfinity;
                foreach (var prop in growth[z/GrowthCell*GrowthColumns+x/GrowthCell])
                    if ((int)prop.x==x && (int)prop.z==z && Tree(prop.model) && Architecture.Cover(prop)==null) MarkCanopy(prop);
            }
        }
        readonly List<Vale.Prop> felled = new List<Vale.Prop>();

        public Structure StructureAt(Vector2 p, float margin = .4f)
        {
            foreach (var b in Structures)
                if ((b.Center-p).sqrMagnitude < (b.Radius+3)*(b.Radius+3) && b.Contains(p,margin)) return b;
            return null;
        }

        int ShotColumn(float x) => Mathf.Clamp((int)(x/GrowthCell),0,GrowthColumns-1);
        int ShotRow(float z) => Mathf.Clamp((int)(z/GrowthCell),0,Height/GrowthCell-1);

        internal readonly struct Scenery
        {
            internal readonly Site Site;
            internal readonly CoverMesh Mesh;
            internal readonly CoverMaterial Material;
            internal readonly Vector2 Center,Extent;
            internal readonly float Top,Radius;
            readonly Vector3 origin,x,y,z;

            internal Scenery(CoverMesh mesh,Vector3 at,Quaternion turn,Vector3 scale,CoverMaterial material,Site site=null)
            {
                Site=site;
                Mesh=mesh;
                Material=material;
                origin=at;
                Center=at.Ground();
                // Art coordinates mirror X. Steel defences also pitch and stretch along the road.
                var right=turn*Vector3.left;
                var up=turn*Vector3.up;
                var forward=turn*Vector3.forward;
                x=right/scale.x;
                y=up/scale.y;
                z=forward/scale.z;
                var r=Vector3.Scale(Vector3.Max(-mesh.Low,mesh.High),scale);
                var half=Vector3.Max(right,-right)*r.x+Vector3.Max(up,-up)*r.y+Vector3.Max(forward,-forward)*r.z;
                Extent=half.Ground()+Vector2.one*.002f;
                Radius=Extent.magnitude;
                Top=at.y+half.y+.002f;
            }
            internal Vector3 Local(Vector3 p) => Direction(p-origin);
            internal Vector3 Direction(Vector3 v) => new(Vector3.Dot(x,v),Vector3.Dot(y,v),Vector3.Dot(z,v));
            internal Vector3 Normal(Vector3 n) => (x*n.x+y*n.y+z*n.z).normalized;
        }

        CoverMesh PlaceCover(Vale.Prop prop)
        {
            if (prop.size<=0 || Architecture.Cover(prop) is not { } mesh) return null;
            float ground=prop.model=="Stone" || Tree(prop.model) ? RootHeight(prop.Point) : Natural(prop.Point);
            var material=prop.model=="Cistern" || prop.variety=="Granary" ? CoverMaterial.Metal :
                Tree(prop.model) || prop.model=="Stores" || prop.variety is "RugStall" or "SpiceStall" ?
                CoverMaterial.Timber : CoverMaterial.Stone;
            AddCover(new Scenery(mesh,prop.Point.World(ground),Quaternion.Euler(0,prop.yaw,0),Vector3.one*prop.size,material));
            return mesh;
        }

        internal void AddService(Site site,Faction faction,bool main=false)
        {
            AddHub(new TrenchHub(site.Plan,site.Position,site.Yaw,site.Side,site,main:main));
            site.CoverIndex=scenery.Count;
            AddCover(ServiceShape(site,faction,false));
        }

        internal Scenery ReportedService(Site site,Faction faction,bool ruined) =>
            site.CoverIndex>=0 && ruined==site.Lost ? scenery[site.CoverIndex] : ServiceShape(site,faction,ruined);

        Scenery ServiceShape(Site site,Faction faction,bool ruined)
        {
            var plan=site.Plan;
            string model=ruined ? "SiteRuin" : Blueprint.ModelFor(plan.Model,faction);
            var scale=ruined ? site.RuinScale : new Vector3(plan.Scale,1,plan.Scale);
            // The attached command roof is procedural. Baked services identify each face.
            var material=ruined ? CoverMaterial.Stone : faction==Faction.Union ? CoverMaterial.Metal : CoverMaterial.Fabric;
            return new Scenery(Architecture.ServiceCover(model,faction),site.Position.World(Natural(site.Position)),
                Quaternion.Euler(0,site.Yaw,0),scale,material,site);
        }

        internal void RefreshService(Site site,Faction faction)
        {
            int id=site.CoverIndex;
            if (id<0) return; // Conversions and outposts use their host's walls.
            CoverCells(scenery[id],id,false);
            var shape=ServiceShape(site,faction,site.Lost);
            scenery[id]=shape;
            propReach=Mathf.Max(propReach,shape.Radius);
            CoverCells(shape,id,true);
        }

        void AddCover(in Scenery shape)
        {
            int id=scenery.Count;
            scenery.Add(shape);
            propReach=Mathf.Max(propReach,shape.Radius);
            (propCells[SightBlock((int)shape.Center.x,(int)shape.Center.y)]??=new List<int>()).Add(id);
            CoverCells(shape,id,true);
        }

        void Fell(Vale.Prop prop)
        {
            var mesh=Architecture.Cover(prop);
            if (mesh==null) { felled.Add(prop); return; }
            RemoveCover(mesh,prop.Point);
        }

        void RemoveCover(CoverMesh mesh,Vector2 at)
        {
            var ids=propCells[SightBlock((int)at.x,(int)at.y)];
            if (ids==null) return;
            for (int i=ids.Count-1;i>=0;i--)
            {
                var shape=scenery[ids[i]];
                if (shape.Mesh!=mesh || shape.Center!=at) continue;
                CoverCells(shape,ids[i],false);
                ids.RemoveAt(i);
                return;
            }
        }

        void CoverCells(in Scenery shape,int id,bool add)
        {
            var low=shape.Center-shape.Extent;
            var high=shape.Center+shape.Extent;
            var wall=add ? new[]{((Structure)null,shape.Top,~id,(TrenchBanks.Cut)null)} : null;
            for (int z=Mathf.Max(0,(int)low.y);z<=high.y && z<Height;z++)
            for (int x=Mathf.Max(0,(int)low.x);x<=high.x && x<Width;x++)
            {
                ref var cell=ref EditSight(z*Width+x);
                if (add) cell.AddWall(wall);
                else cell.RefreshWall(null,false,~id);
            }
        }

        // Visit only the strip swept by the shot, including props rooted
        // just outside a crossed cell. Horizontal travel stays monotone.
        internal void TraceScenery(ref ShotPath shot,Vector3 from,Vector3 to,Vector2 a,Vector2 d,float inverse)
        {
            int z0=ShotRow(Mathf.Min(a.y,a.y+d.y)-propReach), z1=ShotRow(Mathf.Max(a.y,a.y+d.y)+propReach);
            for (int z=z0;z<=z1;z++)
            {
                float left=a.x,right=a.x+d.x;
                if (Mathf.Abs(d.y)>.0001f)
                {
                    left=a.x+d.x*Mathf.Clamp01((z*GrowthCell-propReach-a.y)/d.y);
                    right=a.x+d.x*Mathf.Clamp01(((z+1)*GrowthCell+propReach-a.y)/d.y);
                }
                int x0=ShotColumn(Mathf.Min(left,right)-propReach),x1=ShotColumn(Mathf.Max(left,right)+propReach);
                for (int x=x0;x<=x1;x++)
                {
                    if (propCells[z*GrowthColumns+x] is not { } ids) continue;
                    foreach (int id in ids)
                    {
                        var shape=scenery[id];
                        if (shape.Site!=null && shot.SkipServices) continue;
                        var off=shape.Center-a;
                        var near=off-d*Mathf.Clamp01(Vector2.Dot(off,d)*inverse);
                        if (near.sqrMagnitude<=shape.Radius*shape.Radius) shot.Trace(shape,from,to);
                    }
                }
            }
        }

        // Structures only append. Repairs and collapse keep the same centre.
        void IndexShotCells()
        {
            while (indexedStructures<Structures.Count)
            {
                var room=Structures[indexedStructures++];
                int cell=ShotRow(room.Center.y)*GrowthColumns+ShotColumn(room.Center.x);
                (shotCells[cell]??=new List<Structure>()).Add(room);
                shotReach=Mathf.Max(shotReach,Mathf.Sqrt(ShotPath.PoseRadiusSquared(room))+.01f);
            }
        }

        // Rockets also travel monotonically along their horizontal segment.
        // Include the full pose margin and round out across cell boundaries.
        internal List<Structure> ShotCandidates(Vector2 a,Vector2 b)
        {
            if (indexedStructures!=Structures.Count) IndexShotCells();
            int x0=ShotColumn(Mathf.Min(a.x,b.x)-shotReach), x1=ShotColumn(Mathf.Max(a.x,b.x)+shotReach);
            int z0=ShotRow(Mathf.Min(a.y,b.y)-shotReach), z1=ShotRow(Mathf.Max(a.y,b.y)+shotReach);
            // Reuse membership only. Every trace still samples the live damage state.
            var bounds=(x0,z0,x1,z1,indexedStructures);
            if (shotBounds==bounds) return shotCandidates;
            shotCandidates.Clear();
            for (int z=z0;z<=z1;z++)
            for (int x=x0;x<=x1;x++)
                if (shotCells[z*GrowthColumns+x] is { } rooms) shotCandidates.AddRange(rooms);
            shotBounds=bounds;
            return shotCandidates;
        }

        internal readonly Dictionary<float[],ShotPath.Course[]> Courses=new();

        void IndexCourses(float[] boxes)
        {
            if (boxes.Length<=6 || Courses.ContainsKey(boxes)) return;
            var groups=new List<ShotPath.Course>();
            for (int i=0;i<boxes.Length;)
            {
                var group=new ShotPath.Course(boxes,i);
                groups.Add(group);
                i=group.End;
            }
            // Keep small sets flat. Larger sets share a stackless tree per
            // immutable model array, so a breach selects its own index.
            if (groups.Count<4)
            {
                Courses.Add(boxes,groups.Count*6<boxes.Length ? groups.ToArray() : null);
                return;
            }
            var nodes=new ShotPath.Course[groups.Count*2-1];
            Write(0,0,groups.Count);
            Courses.Add(boxes,nodes);

            int Write(int node,int first,int count)
            {
                if (count==1)
                {
                    nodes[node]=groups[first];
                    return node+1;
                }
                int half=count/2;
                int right=Write(node+1,first,half);
                int next=Write(right,first+half,count-half);
                nodes[node]=new ShotPath.Course(nodes[node+1],nodes[right],next);
                return next;
            }
        }

        // The grid stores the maximum envelope. Damage changes the solids inside it.
        internal void Silhouette(Structure b,bool enlarged=false)
        {
            if (b.Model=="Outpost" || b.SightMap==this && !enlarged) return;
            if (enlarged) shotReach=Mathf.Max(shotReach,Mathf.Sqrt(ShotPath.PoseRadiusSquared(b))+.01f);
            b.SightMap=this;
            b.Foundation=Natural(b.Center);
            if (b.CanAdapt && b.Shell is { } shell)
            {
                IndexCourses(shell.intact);
                IndexCourses(shell.damaged);
                IndexCourses(shell.rooms);
                IndexCourses(shell.bags);
                IndexCourses(shell.boards);
            }
            var wall=new[]{(building:b,top:b.Foundation+b.Height+.01f,bag:-1,bank:(TrenchBanks.Cut)null)};
            foreach (var point in b.FootprintCells(ShotPath.ShellMargin(b)))
            {
                if (!Size.Inside(point)) continue;
                ref var cell=ref EditSight((int)point.y*Width+(int)point.x);
                if (enlarged && cell.Walls!=null)
                {
                    // Replace the pit's entry without duplicating it in overlapping cells.
                    int i=0;
                    while (i<cell.Walls.Length && cell.Walls[i].building!=b) i++;
                    if (i<cell.Walls.Length)
                    {
                        cell.Walls[i]=wall[0];
                        cell.Update();
                        continue;
                    }
                }
                cell.AddWall(wall);
            }
        }

        void BagSilhouette(int index)
        {
            var bag=Sandbags[index];
            var wall=new[]{(building:(Structure)null,top:bag.ground+BagHeight+.001f,bag:index,bank:(TrenchBanks.Cut)null)};
            float dx=Mathf.Abs(bag.axis.x), dz=Mathf.Abs(bag.axis.y);
            var extent=new Vector2(dx*bag.half+dz*BagHalfWidth,dz*bag.half+dx*BagHalfWidth)+Vector2.one*.001f;
            var low=bag.at-extent;
            var high=bag.at+extent;
            for (int z=Mathf.Max(0,Mathf.FloorToInt(low.y));z<=high.y && z<Height;z++)
            for (int x=Mathf.Max(0,Mathf.FloorToInt(low.x));x<=high.x && x<Width;x++)
                EditSight(z*Width+x).AddWall(wall);
        }

        readonly HashSet<int> bankCells=new();
        readonly List<int> nextBankCells=new(8);

        internal void SetBank(TrenchBanks.Cut cut,List<TrenchBanks.Sack> bags)
        {
            if (cut.Unchanged(bags)) return;
            bankCells.Clear();
            nextBankCells.Clear();
            cut.Bags.Clear();
            cut.Bags.AddRange(bags);
            float top=float.NegativeInfinity;
            foreach (var bag in bags)
            {
                top=Mathf.Max(top,bag.At.y+bag.Rise+Mathf.Abs(bag.Tilt));
                float dx=Mathf.Abs(bag.Along.x),dz=Mathf.Abs(bag.Along.y);
                var extent=new Vector2(dx*bag.Half+dz*bag.Width,dz*bag.Half+dx*bag.Width)+Vector2.one*.001f;
                var low=bag.At.Ground()-extent;
                var high=bag.At.Ground()+extent;
                for (int z=Mathf.Max(0,Mathf.FloorToInt(low.y));z<=high.y && z<Height;z++)
                for (int x=Mathf.Max(0,Mathf.FloorToInt(low.x));x<=high.x && x<Width;x++)
                {
                    int index=z*Width+x;
                    if (bankCells.Add(index)) nextBankCells.Add(index);
                }
            }
            if (nextBankCells.Count!=0)
            {
                cut.Wall??=new (Structure,float,int,TrenchBanks.Cut)[1];
                cut.Wall[0]=(null,top+.001f,-1,cut);
            }
            // Only new cells need another entry. Keep the survey's first-touch order.
            foreach (int index in cut.Cells) EditSight(index).RefreshWall(cut,bankCells.Remove(index));
            cut.Cells.Clear();
            cut.Cells.AddRange(nextBankCells);
            if (bankCells.Count==0) return;
            foreach (int index in cut.Cells)
                if (bankCells.Contains(index)) EditSight(index).AddWall(cut.Wall);
        }

        public void Rubble(Structure b) => Silhouette(b);

        internal void ReleaseFootprint(Structure b)
        {
            b.BlockFootprint(Routes,true);
            if (b.Id<districtStructures && b.Radius>0) SiteRoutes(b.Center,b.Radius,true);
            else if (b.BuiltBy!=0 && b.Model is "Bunker" or "MGNest")
            {
                var plan=Blueprint.Of(b.Model=="Bunker" ? Works.Bunker : Works.MGNest);
                BlockRect(b.Center,b.Yaw,plan.Width-.5f,plan.Depth-.5f,footprint:true,remove:true);
            }
        }

        internal void ClearRubble(Structure b)
        {
            // Keep the id for old orders, reports and the district roster.
            ReleaseFootprint(b);
            if (b.Model!="Outpost")
                foreach (var p in b.FootprintCells(ShotPath.ShellMargin(b)))
                    if (Size.Inside(p)) EditSight((int)p.y*Width+(int)p.x).RefreshWall(null,false,-1,b);
            b.Cleared=true;
            ShellChanged();
        }

        void SiteRoutes(Vector2 center,float radius,bool remove)
        {
            Routes.Block(center,radius+.55f,Travel.Foot,remove);
            Routes.Block(center,radius+1.68f,Travel.Wheel,remove);
        }

        public void BlockSite(Vector2 center, float radius, float high = 3.3f, bool footprint=false)
        {
            SiteRoutes(center,radius,false);
            if (footprint) return;
            float top = Natural(center) + high;
            int r = Mathf.CeilToInt(radius);
            for (int j = -r; j <= r; ++j)
            for (int i = -r; i <= r; ++i)
            {
                int x = (int)center.x+i, z = (int)center.y+j;
                if (x < 0 || x >= Width || z < 0 || z >= Height || i*i+j*j > radius*radius) continue;
                ref var cell=ref EditSight(z*Width+x);
                cell.Silhouette=Mathf.Max(cell.Silhouette,top);
            }
        }

        // Owned by the view. A shadow on empty ground would disclose a private work.
        internal sealed class SurveyMask
        {
            readonly Battlefield map;
            readonly (int index,int scan,bool hidden)[] bags=new (int,int,bool)[1024];
            IReadOnlyList<Force> armies;
            int viewer,sites,missing,walls,scan;

            internal SurveyMask(Battlefield map)
            {
                this.map=map;
                Holes=map.Craters;
            }
            // Keep the side's live bed. Discovery can happen without another Refresh.
            internal CraterBed Holes { get; private set; }

            internal bool Refresh(IReadOnlyList<Force> forces,int side)
            {
                BeginScan();
                int total=0,hidden=0,building=0;
                for (int i=0;i<forces.Count;i++)
                {
                    var foe=forces[i];
                    if (foe.Side==side) continue;
                    total+=foe.Sites.Count;
                    foreach (var site in foe.Sites)
                        if (!site.SeenBy(side) && site.Host==null) ++hidden;
                    foreach (var job in foe.Works)
                        if (job.Type==Works.Sandbags && job.Laid>0) ++building;
                }
                bool changed=building!=walls;
                walls=building;
                if (forces==armies && viewer==side && sites==total && missing==hidden) return changed;
                armies=forces;
                viewer=side;
                Holes=map.KnownCraters(side);
                sites=total;
                missing=hidden;
                return true;
            }

            internal void BeginScan()
            {
                if (scan==int.MaxValue)
                {
                    Array.Clear(bags,0,bags.Length);
                    scan=0;
                }
                ++scan;
            }

            internal bool Unpublished(Site site) => !site.SeenBy(viewer);

            // A long wall can share slots with earlier jobs. Only an exact index is a hit.
            internal bool Unpublished(int index)
            {
                if (walls==0) return false;
                ref var entry=ref bags[index&(bags.Length-1)];
                if (entry.scan!=scan || entry.index!=index)
                    entry=(index,scan,Unpublished(map.Sandbags[index].at));
                return entry.hidden;
            }

            // Completion and cancellation both publish the laid prefix in Defences.
            internal bool Unpublished(Vector2 at)
            {
                const float margin=.002f;
                if (walls==0) return false;
                for (int army=0;army<armies.Count;army++)
                foreach (var job in armies[army].Works)
                {
                    if (armies[army].Side==viewer || job.Type!=Works.Sandbags) continue;
                    float left=job.Laid;
                    for (int i=1;i<job.Path.Count && left>0;i++)
                    {
                        var a=job.Path[i-1];
                        var b=Vector2.MoveTowards(a,job.Path[i],left);
                        if ((NearestOnLine(at,a,b)-at).sqrMagnitude<=margin*margin) return true;
                        left-=(b-a).magnitude;
                    }
                }
                return false;
            }
        }

        // Built works reserve a rectangular yard for traffic and use their own mesh for cover.
        public void BlockRect(Vector2 center,float yaw,float width,float depth,float high=3.3f,bool footprint=false,bool remove=false)
        {
            float top = Natural(center)+high;
            for (float z = -depth*.5f; z <= depth*.5f+.01f; z += .7f)
            for (float x = -width*.5f; x <= width*.5f+.01f; x += .7f)
            {
                var p = Footprint.ToWorld(new Vector2(x,z),center,yaw);
                if (!Size.Inside(p)) continue;
                int index=(int)p.y*Width+(int)p.x;
                Routes.Block(p,.75f,Travel.Foot,remove);
                Routes.Block(p,1.9f,Travel.Wheel,remove);
                if (footprint) continue;
                ref var cell=ref EditSight(index);
                cell.Silhouette=Mathf.Max(cell.Silhouette,top);
            }
        }

        public bool Rail(Vector2 p) => Size.Inside(p) && RailInside(p);
        bool RailInside(Vector2 p) => fences!=null && fences[(int)(p.x*2),(int)(p.y*2)]!=0;

        public bool CrossesRail(Vector2 p,Vector2 travel)
        {
            if (fences==null) return false;
            if (Rail(p)) return true;
            for (int i=1;i<=5;i++)
                if (Rail(p+travel*(i*.2f))) return true;
            return false;
        }

        public bool AtEdge(Vector2 p) => Sheltered(p) || NearBarrier(p);

        internal bool OnRoad(Vector2 p)
        {
            if (roads==null || !Size.Inside(p)) return false;
            if (Routes.Crossing(p) is { } span && span.Contains(p,span.HalfWidth)) return span.Open;
            int cell=(int)p.y*Width+(int)p.x;
            return (roads[cell>>3] & (1<<(cell&7)))!=0;
        }

        internal bool NearBarrier(Vector2 p)
        {
            // The margin covers all eight probes, even at the map corners.
            if (!Size.Inside(p,1.4f)) return false;
            if (fences!=null && (RailInside(p+Vector2.right*.85f) || RailInside(p-Vector2.right*.85f) ||
                RailInside(p+Vector2.up*.85f) || RailInside(p-Vector2.up*.85f))) return true;
            return !Routes.FreeInside(p+Vector2.right*1.24f,Travel.Foot) ||
                   !Routes.FreeInside(p-Vector2.right*1.24f,Travel.Foot) ||
                   !Routes.FreeInside(p+Vector2.up*1.24f,Travel.Foot) ||
                   !Routes.FreeInside(p-Vector2.up*1.24f,Travel.Foot);
        }

        // Live slots double as reservations: changing orders, arriving or replacing
        // a member never leaves an orphan claim in the map.
        const float SlotGap=1.4f;
        internal const float SlotGapSquared=SlotGap*SlotGap;
        internal bool RoomFor(Person walker, Vector2 point,bool reserved=false) =>
            !FindSlots(walker,point,SlotGapSquared,reserved,null);

        // A single position can stop at the first conflict. A refuge search needs all nearby slots.
        bool FindSlots(Person walker,Vector2 point,float rangeSquared,bool reserved,List<Vector2> slots)
        {
            slots?.Clear();
            foreach (var team in Residents)
            {
                if (team.Safe || team.Wiped) continue;
                foreach (var other in team.People)
                {
                    if (other==walker || other.Inside || other.Aboard || other.Health==Condition.Dead) continue;
                    bool walking=other.Walking;
                    if ((!reserved || !walking) && (other.Position-point).sqrMagnitude<rangeSquared)
                    {
                        if (slots==null) return true;
                        slots.Add(other.Position);
                    }
                    // Only our own orders reserve space. An opponent can occupy a spot on arrival.
                    if (walking && team.Side==walker.Team.Side && (other.Destination-point).sqrMagnitude<rangeSquared)
                    {
                        if (slots==null) return true;
                        slots.Add(other.Destination);
                    }
                }
            }
            return slots is { Count:>0 };
        }

        readonly List<Vector2> shelterPath = new List<Vector2>();
        readonly List<Vector2> refugeSlots=new(32);

        // Nearby walkers search overlapping rings. Remember only cells ruled
        // out by terrain. The full cell number (one-based) guards against
        // collisions in this rolling 32 m square.
        const int RefugeSide=32, RefugeReach=12;
        readonly int[] rejectedRefuges=new int[RefugeSide*RefugeSide];
        ((int,int,int),int) refugeRevision;

        // Only foot obstacles, excavations and cleared rails change the
        // terrain test. A new tick or a moving neighbour doesn't change it.
        internal (int routes,int cuts,int cleared) RefugeTerrain =>
            (Routes.RevisionOf(Travel.Foot),Cuts.Count,Cleared.Count);

        internal bool RefugeChanged(Vector2 at,(int routes,int cuts,int cleared) since,int side,int surveyed)
        {
            var now=RefugeTerrain;
            if (since.routes!=now.routes || since.cleared!=now.cleared) return true;
            // A crew can extend a trench every metre. Only wake a failed
            // search if the new floor could be in its reach.
            for (int i=since.cuts;i<now.cuts;i++)
            {
                var (a,b,_)=Cuts[i];
                if (DistanceToLine(at,a,b)<=RefugeReach+TrenchFloorRadius) return true;
            }
            var holes=KnownCraters(side).Holes;
            for (int i=surveyed;i<holes.Count;i++)
                if (Vector2.Distance(at,holes[i].At)<=RefugeReach+holes[i].Radius) return true;
            return false;
        }

        internal bool RefugeGround(Vector2 p,out bool shelter,out bool floor,int side=0)
        {
            shelter=floor=false;
            if (!Routes.Free(p,Travel.Foot) || RailInside(p)) return false;
            shelter=ShelteredInside(p,out floor,out float cut,KnownCraters(side));
            return shelter ? floor || cut<=TrenchBank : NearBarrier(p);
        }

        internal Vector2 Refuge(Person walker,int tick,out List<Vector2> detour)
        {
            var revision=(RefugeTerrain,Craters.Holes.Count);
            if (revision!=refugeRevision)
            {
                Array.Clear(rejectedRefuges,0,rejectedRefuges.Length);
                refugeRevision=revision;
            }
            detour=null;
            var at=walker.Position;
            var result=at;
            var bend=at;
            float best=float.PositiveInfinity, indirect=float.PositiveInfinity;
            bool gathered=false;
            bool InReach(float d) => d>=.25f && d<=RefugeReach*RefugeReach && d<best;

            void Offer(Vector2 p,float cost,bool shelter)
            {
                bool direct=Routes.OpenSegment(at,p,Travel.Foot);
                if (!direct && (!shelter || cost>=indirect)) return;
                if (!gathered)
                {
                    // Round outwards for the broad phase. The next walker can reserve a new slot this tick.
                    float reach=RefugeReach+Mathf.Ceil(SlotGap);
                    FindSlots(walker,at,reach*reach,false,refugeSlots);
                    gathered=true;
                }
                foreach (var slot in refugeSlots)
                    if ((slot-p).sqrMagnitude<SlotGapSquared) return;
                if (direct) { best=cost; result=p; }
                else { indirect=cost; bend=p; }
            }

            // The terrain's half-metre lattice can fit a person between two
            // claims even when neither metre centre is free. Visit each edge
            // once and only between floor samples.
            void Gap(Vector2 from,Vector2 axis)
            {
                var p=from+axis*.5f;
                float d=(p-at).sqrMagnitude;
                if (!InReach(d) || CutWeight(from+axis)<TrenchFloor) return;
                if (RefugeGround(p,out _,out bool floor) && floor) Offer(p,d,true);
            }

            // A half-step can reach the near edge of the next ring.
            for (int r=0;r<=RefugeReach && (r-1)*(r-1)<best;r++)
            for (int j=-r;j<=r;j++)
            for (int i=-r;i<=r;i+=Mathf.Abs(j)==r ? 1 : 2*r)
            {
                int x=(int)at.x+i, y=(int)at.y+j;
                if ((uint)x>=Width || (uint)y>=Height) continue;
                int cell=y*Width+x+1;
                ref int rejected=ref rejectedRefuges[(y%RefugeSide)*RefugeSide+x%RefugeSide];
                if (rejected==cell) continue;
                var center=new Vector2(x+.5f,y+.5f);
                var p=Routes.WallSlot(center,at);
                float d=(p-at).sqrMagnitude;
                // The midpoint may be closer than this centre.
                bool inReach=InReach(d);
                if (!inReach && CutWeight(p)<TrenchFloor) continue;
                if (!RefugeGround(p,out bool shelter,out bool floor,walker.Team.Side))
                {
                    // Wall slots depend on the walker, crater surveys on the side.
                    if (!Routes.ByWall(center) && !Craters.Shelters(p)) rejected=cell;
                    continue;
                }
                float cost=d+(shelter ? 0 : 4);
                if (inReach && cost<best && walker.CoveredHere(this,p,tick)) Offer(p,cost,shelter);
                if (floor)
                {
                    Gap(p,Vector2.right);
                    Gap(p,Vector2.up);
                }
            }
            if (indirect<best && Routes.Spare && Routes.TryFootDetour(at,bend,shelterPath))
            {
                float length=0;
                var last=at;
                foreach (var point in shelterPath) { length+=(point-last).magnitude; last=point; }
                if (length<=14 && length*length<best)
                {
                    detour=shelterPath;
                    return bend;
                }
            }
            return result;
        }

        // Find a reachable edge of actual occupied ground. Changes to a work site
        // or trench are visible immediately, with no pre-authored refuge points.
        public Vector2 Shelter(Vector2 at, int preference = 0)
        {
            float best = 13*13;
            var result = at;
            Vector2 offset = new Vector2(Mathf.Sin(preference*2.4f),Mathf.Cos(preference*2.4f))*.91f;
            for (int j=-12; j<=12; ++j)
            for (int i=-12; i<=12; ++i)
            {
                var p=Routes.WallSlot(new Vector2((int)at.x+i+.5f,(int)at.y+j+.5f),at);
                float d = (p-at-offset).sqrMagnitude;
                if (d >= best || !Routes.Free(p, Travel.Foot) || RailInside(p) || !AtEdge(p)) continue;
                if (!Routes.OpenSegment(at,p,Travel.Foot)) continue;
                best = d;
                result = p;
            }
            return result;
        }

        internal void AddSmoke(Vector3 origin,int tick,int side=0) =>
            Smoke.Add(new SmokeCloud(origin,tick,side,tick));

        internal void AdvanceSmoke(int tick)
        {
            for (int i=Smoke.Count-1;i>=0;--i)
            {
                var cloud=Smoke[i];
                if (tick-cloud.Tick>=SmokeCloud.Lifetime) Smoke.RemoveAt(i);
                else Smoke[i]=new SmokeCloud(cloud.Origin,cloud.Tick,cloud.Side,tick);
            }
        }

        // Room floors stay level across a slope. Callers supply the floor and storey.
        internal float SightBase(Vector2 point,Structure room,SurveyMask survey=null)
        {
            if (room!=null)
            {
                if (room.FixedDeck) return Natural(room.Center);
                if (room.Model=="Outpost") return ImpactFloor(point);
            }
            return BedHeight(point,survey?.Holes ?? Craters);
        }

        // Trace from the lower end so terrain and haze agree on the return view.
        static bool ReverseSight(Vector2 a,float start,Vector2 b,float end) =>
            start>end || start==end && (a.x>b.x || a.x==b.x && a.y>b.y);

        // Only live observations see the haze. Static map queries (road
        // planning, solid obstructions, etc.) keep using ClearView.
        internal bool ClearSight(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from=null,Structure into=null,
            SurveyMask survey=null)
        {
            if (survey==null)
            {
                SightHint blocker=default;
                return CachedView(a,aHeight,b,bHeight,from,into,false,0,0,ref blocker,Smoke.Count!=0);
            }
            if (!Size.Inside(a) || !Size.Inside(b)) return false;
            float start=SightBase(a,from,survey)+aHeight, end=SightBase(b,into,survey)+bHeight;
            return SurveyGeometry(a,start,b,end,survey,from,into) &&
                (Smoke.Count==0 || ClearSmoke(a.World(start),b.World(end)));
        }

        internal bool SurveyGeometry(Vector2 a,float start,Vector2 b,float end,SurveyMask survey,
            Structure from=null,Structure into=null) =>
            ClearCells(a,start,b,end,from,into,survey:survey);

        internal bool ClearSmoke(Vector3 eye,Vector3 point)
        {
            if (Smoke.Count==0) return true;
            // Pad for rounding at a grazing endpoint. Only a nearby cloud needs a 3D ray.
            var reach=Vector2.one*(SmokeCloud.MaxRadius+.01f);
            var low=Vector2.Min(eye.Ground(),point.Ground())-reach;
            var high=Vector2.Max(eye.Ground(),point.Ground())+reach;
            const float obscured=1.55f;
            Vector3 dir=default;
            float length=0,depth=0;
            foreach (var cloud in Smoke)
            {
                if (!cloud.InBounds(low,high)) continue;
                if (length==0)
                {
                    if (ReverseSight(eye.Ground(),eye.y,point.Ground(),point.y)) (eye,point)=(point,eye);
                    var line=point-eye;
                    length=line.magnitude;
                    if (length<=obscured) return true;
                    dir=line/length;
                }
                depth+=cloud.Depth(eye,dir,length);
                if (depth>=obscured) return false;
            }
            return true;
        }

        static bool AtWindow(Structure building,Vector2 p) => building!=null && building.Contains(p,.8f);

        const float SightDensity=1.5f;
        // Observation, tracking and the camera can ask about the same ground.
        // Reuse only the terrain trace. Facing, range and posture are always
        // tested anew by the caller. Keep two exact views per bucket so
        // observers in the same cells needn't evict each other on every pass.
        internal struct SightHint
        {
            public int Cell,Panel;
        }
        struct SightLine
        {
            public int Revision;
            public SightHint Blocker;
            public Vector2 A, B;
            public float HeightA, HeightB, BaseA, BaseB;
            public bool Sampled, Clear;
            public Structure From, Into;
        }
        // The last slot is outside the two ways. A moving pair can retest its
        // obstruction without overwriting either stationary view.
        const int SightBits=12, SightBuckets=1<<SightBits, ProbeSlot=SightBuckets*2;
        readonly SightLine[] sightLines=new SightLine[ProbeSlot+1];
        readonly byte[] recentSight=new byte[SightBuckets];
        internal int SightTraces { get; private set; }

        bool SightCurrent(ref SightLine line)
        {
            if (line.Revision==sightRevision) return true;
            if (line.Revision<shellRevision || !Size.Inside(line.A) || !Size.Inside(line.B)) return false;
            // Include both endpoints since digging can change the observer's or target's elevation.
            int x0=(int)Mathf.Min(line.A.x,line.B.x)/GrowthCell, x1=(int)Mathf.Max(line.A.x,line.B.x)/GrowthCell;
            int z0=(int)Mathf.Min(line.A.y,line.B.y)/GrowthCell, z1=(int)Mathf.Max(line.A.y,line.B.y)/GrowthCell;
            int columns=GrowthColumns;
            for (int row=z0*columns;row<=z1*columns;row+=columns)
            for (int i=row+x0;i<=row+x1;i++)
                if (sightEdits[i]>line.Revision) return false;
            line.Revision=sightRevision;
            return true;
        }

        // Ground observers share the same exact trace as tracking, with elevations
        // already sampled for their current positions. Smoke is always live.
        internal bool ClearGroundSight(Vector2 a,float aHeight,float aBase,Vector2 b,float bHeight,float bBase)
        {
            SightHint blocker=default;
            return ClearGroundSight(a,aHeight,aBase,b,bHeight,bBase,ref blocker);
        }

        internal bool ClearGroundSight(Vector2 a,float aHeight,float aBase,Vector2 b,float bHeight,float bBase,ref SightHint blocker)
        {
            // A moving pair rarely repeats the exact cache key. Check its previous
            // wall against the new segment before evicting a stationary pair.
            int cell=blocker.Cell-1;
            if (blocker.Panel>0 && (uint)cell<(uint)ceilings.Length)
            {
                int z=cell/Width,x=cell-z*Width;
                var cells=sight[Tile(x,z)];
                if (cells!=null && cells[LocalCell(x,z)].Walls is {Length:1} walls &&
                    walls[0].building is {} room && Size.Inside(a) && Size.Inside(b) &&
                    BlockedByRoom(a,aBase+aHeight,b,bBase+bHeight,x,z,room,walls[0].top,ref blocker.Panel)) return false;
            }
            return CachedView(a,aHeight,b,bHeight,null,null,true,aBase,bBase,ref blocker,Smoke.Count!=0);
        }

        bool BlockedByRoom(Vector2 a,float start,Vector2 b,float end,int x,int z,Structure room,float top,ref int panel)
        {
            if (ReverseSight(a,start,b,end)) { (a,b)=(b,a); (start,end)=(end,start); }
            return !a.Equals(b) && ClipCell(a,(double)b.x-a.x,(double)b.y-a.y,x,z,out double enter,out _) &&
                top>start+((double)end-start)*enter && ShotPath.Crosses(this,room,a.World(start),b.World(end),ref panel);
        }

        static bool ClipCell(Vector2 a,double dx,double dz,int x,int z,out double enter,out double leave)
        {
            enter=0;
            leave=1;
            if (dx==0)
            {
                if (x!=(int)a.x) return false;
            }
            else
            {
                enter=Math.Max(enter,((dx>0 ? x : x+1)-(double)a.x)/dx);
                leave=Math.Min(leave,((dx>0 ? x+1 : x)-(double)a.x)/dx);
            }
            if (dz==0)
            {
                if (z!=(int)a.y) return false;
            }
            else
            {
                enter=Math.Max(enter,((dz>0 ? z : z+1)-(double)a.y)/dz);
                leave=Math.Min(leave,((dz>0 ? z+1 : z)-(double)a.y)/dz);
            }
            return leave>enter;
        }

        public bool ClearView(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from=null,Structure into=null)
        {
            SightHint blocker=default;
            return CachedView(a,aHeight,b,bHeight,from,into,false,0,0,ref blocker);
        }

        bool CachedView(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from,Structure into,
            bool sampled,float aBase,float bBase,ref SightHint blocker,bool smoke=false)
        {
            // Opposite views share the solid trace, including the room at each end.
            if (ReverseSight(a,aHeight,b,bHeight))
            {
                (a,b)=(b,a);
                (aHeight,bHeight)=(bHeight,aHeight);
                (from,into)=(into,from);
                (aBase,bBase)=(bBase,aBase);
            }
            int first=(int)a.y*Width+(int)a.x, second=(int)b.y*Width+(int)b.x;
            // For a fixed first cell, each aligned page of 4096 target cells
            // permutes all buckets, including on streets parallel to the grid.
            int hash=(first*397)^second;
            int bucket=(hash^(hash>>SightBits))&(SightBuckets-1);
            bool Matches(in SightLine entry) => entry.A.Equals(a) && entry.B.Equals(b) &&
                entry.HeightA==aHeight && entry.HeightB==bHeight && entry.From==from && entry.Into==into &&
                entry.Sampled==sampled && (!sampled || entry.BaseA==aBase && entry.BaseB==bBase);
            int recent=bucket*2+recentSight[bucket];
            bool firstHit=Matches(in sightLines[recent]), match=firstHit;
            if (!match)
            {
                recent^=1;
                match=Matches(in sightLines[recent]);
            }
            ref var line=ref sightLines[recent];
            if (!match || !SightCurrent(ref line))
            {
                if (!sampled)
                {
                    aBase=SightBase(a,from);
                    bBase=SightBase(b,into);
                }
                ++SightTraces;
                sightLines[ProbeSlot].Blocker=blocker;
                bool clear=ClearViewAt(a,aBase+aHeight,b,bBase+bHeight,SightDensity,from,into,ProbeSlot);
                var hit=sightLines[ProbeSlot].Blocker;
                // A moving pair still behind cover can keep its own hint.
                // Fill unused ways and refresh invalidated matches as usual.
                if (!match && !clear && hit.Cell!=0 && hit.Cell==blocker.Cell && line.Revision>=shellRevision)
                {
                    blocker=hit;
                    return false;
                }
                line=new SightLine { Revision=sightRevision, A=a, B=b, HeightA=aHeight, HeightB=bHeight,
                    From=from, Into=into, Blocker=hit, Sampled=sampled, BaseA=aBase, BaseB=bBase, Clear=clear };
            }
            if (!firstHit) recentSight[bucket]^=1;
            blocker=line.Blocker;
            return line.Clear && (!smoke || ClearSmoke(a.World(line.BaseA+aHeight),b.World(line.BaseB+bHeight)));
        }

        // Live sight follows the grid. Route and post planning keep their sparse samples.
        public bool ClearView(Vector2 a, float aHeight, Vector2 b, float bHeight, float density, Structure from = null, Structure into = null) =>
            ClearViewAt(a,SightBase(a,from)+aHeight,b,SightBase(b,into)+bHeight,density,from,into);

        // Absolute endpoint heights can be reused across the motion snapshot.
        internal bool ClearViewAt(Vector2 a,float start,Vector2 b,float end,float density=SightDensity,Structure from=null,Structure into=null,
            int slot=-1)
        {
            bool edge=!Size.Inside(a) || !Size.Inside(b);
            if (density==SightDensity && !edge)
                return a.Equals(b) && start==end || ClearCells(a,start,b,end,from,into,slot:slot);
            int steps=Mathf.CeilToInt((b-a).magnitude*density);
            if (steps<=1) return true;
            // Cover near the subject often blocks a long view. Start there
            // and probe every fourth sample first, then fill in the gaps.
            // A clear line still visits every original sample exactly once.
            int stride=steps>=48 ? 4 : 1;
            (Structure room,int prop) tested=default;
            for (int pass=1;pass<=stride;++pass)
            for (int i=steps-pass;i>0;i-=stride)
            {
                // Weight both endpoints before rounding so reversing the line
                // picks the same cell and height, even at a grid corner.
                double Sample(double first,double last) => (first*(steps-i)+last*i)/steps;
                double x=Sample(a.x,b.x), y=Sample(a.y,b.y);
                if (edge && !(x>=0 && x<Width && y>=0 && y<Height)) return false;
                float h=(float)Sample(start,end);
                // Most samples clear the entire cell. Only construct a point for
                // the slower building and terrain tests, at the same sample.
                int ix=(int)x, iz=(int)y;
                var cells=sight[Tile(ix,iz)];
                if (cells==null)
                {
                    if (ceilings[iz*Width+ix]>h && PhysicalHeight(new Vector2((float)x,(float)y))>h) return false;
                    continue;
                }
                ref readonly var cell=ref cells[LocalCell(ix,iz)];
                if (cell.Top<=h) continue;
                var p=new Vector2((float)x,(float)y);
                if (cell.Walls!=null && cell.Blocks(this,h,a.World(start),b.World(end),from,into,ref tested)) return false;
                if (cell.Obstacle>h && !AtWindow(from,p) && !AtWindow(into,p)) return false;
                if (cell.Ceiling > h && PhysicalHeight(p) > h) return false;
            }
            return true;
        }

        enum SightLayer { All, Terrain, Walls }

        internal bool AboveGround(Vector3 a,Vector3 b,bool viewed=false) =>
            ClearCells(a.Ground(),a.y,b.Ground(),b.y,null,null,SightLayer.Terrain,viewed:viewed);

        internal bool ClearWalls(Vector3 a,Vector3 b) =>
            ClearCells(a.Ground(),a.y,b.Ground(),b.y,null,null,SightLayer.Walls);

        // A ceiling for vertical traces. Only the narrow phase decides contact.
        internal float WallTop(Vector2 at)
        {
            if (!Size.Inside(at)) return float.NegativeInfinity;
            var cell=ReadSight((int)at.x,(int)at.y);
            return cell.Walls!=null ? cell.Top : float.NegativeInfinity;
        }

        bool ClearCells(Vector2 a,float start,Vector2 b,float end,Structure from,Structure into,SightLayer layer=SightLayer.All,
            int slot=-1, SurveyMask survey=null,bool viewed=false)
        {
            if (ReverseSight(a,start,b,end))
            {
                (a,b)=(b,a);
                (start,end)=(end,start);
            }
            var holes=viewed ? ViewedCraters : survey?.Holes ?? Craters;
            double dx=(double)b.x-a.x, dz=(double)b.y-a.y, rise=(double)end-start;
            double CrossX(double edge) => dx==0 ? double.PositiveInfinity : (edge-a.x)/dx;
            double CrossZ(double edge) => dz==0 ? double.PositiveInfinity : (edge-a.y)/dz;
            Vector2 Point(double t) => new((float)(a.x+dx*t),(float)(a.y+dz*t));
            double HeightAt(double t) => start+rise*t;
            int width=Width;
            int cellX=(int)a.x, cellZ=(int)a.y;
            double nextX=0, nextZ=0;
            (Structure room,int prop) tested=default;
            if (slot>=0)
            {
                int hint=sightLines[slot].Blocker.Cell;
                if (hint>0 && hint<=ceilings.Length && StillBlocked(hint-1)) return false;
                sightLines[slot].Blocker=default;
            }
            int stride=Math.Abs(dx)<GrowthCell && Math.Abs(dz)<GrowthCell ? TileSize : GrowthCell;
            return Walk(cellX&~(stride-1),cellZ&~(stride-1),stride,0,1);

            // A previous obstruction is only a place to look. Clip the new ray
            // with the same double crossings and half-open cells as Walk.
            bool StillBlocked(int index)
            {
                int z=index/width, x=index-z*width;
                if (!ClipCell(a,dx,dz,x,z,out double enter,out double leave)) return false;
                double low=HeightAt(enter);
                int tile=Tile(x,z);
                var entries=sight[tile];
                if (entries==null)
                {
                    float ceiling=ceilings[index];
                    return ceiling>low && !ClearCell(new SightCell(ceiling),x,z,low,enter,leave,dugTiles[tile]!=0);
                }
                ref readonly var cell=ref entries[LocalCell(x,z)];
                return cell.Top>low && !ClearCell(in cell,x,z,low,enter,leave,dugTiles[tile]!=0);
            }

            bool Walk(int x,int z,int size,double enter,double stop,SightCell[] entries=null,bool dug=false)
            {
                int stepX=dx>0 ? size : -size, stepZ=dz>0 ? size : -size;
                int edgeX=dx>0 ? size : 0, edgeZ=dz>0 ? size : 0;
                // A pending crossing beyond entry is still the next edge on that axis.
                double tx=size==1 && nextX>enter ? nextX : CrossX(x+edgeX);
                double tz=size==1 && nextZ>enter ? nextZ : CrossZ(z+edgeZ);
                while (true)
                {
                    double leave=tx<tz ? tx : tz;
                    if (leave>stop) leave=stop;
                    if (leave>enter)
                    {
                        double low=start+rise*enter;
                        if (size==1)
                        {
                            bool clear;
                            if (entries==null)
                            {
                                float ceiling=ceilings[z*width+x];
                                clear=ceiling<=low || (dug
                                    ? ClearCell(new SightCell(ceiling),x,z,low,enter,leave,true)
                                    : ClearGround(enter,leave,false));
                            }
                            else
                            {
                                ref readonly var cell=ref entries[LocalCell(x,z)];
                                // An unobstructed shell was checked against the whole ray.
                                clear=cell.Top<=low || cell.Ceiling<=low &&
                                    (layer==SightLayer.Terrain || tested.room!=null &&
                                     cell.Walls is { Length:1 } && cell.Walls[0].building==tested.room && cell.Obstacle<=low) ||
                                    ClearCell(in cell,x,z,low,enter,leave,dug);
                            }
                            if (!clear)
                            {
                                if (slot>=0) sightLines[slot].Blocker.Cell=z*width+x+1;
                                return false;
                            }
                        }
                        else if (size==GrowthCell)
                        {
                            float top=blockTops[SightBlock(x,z)];
                            if (survey==null && top==float.PositiveInfinity) top=RefreshBlock(x,z);
                            // Rays ascend. Grazing blocks still take the original tile walk.
                            if (top>=low-.0001 && !Walk(
                                Mathf.Clamp(cellX&~(TileSize-1),x,x+size-TileSize),
                                Mathf.Clamp(cellZ&~(TileSize-1),z,z+size-TileSize),TileSize,enter,leave)) return false;
                        }
                        else
                        {
                            int tile=Tile(x,z);
                            float top=tileTops[tile];
                            if (survey==null && top==float.PositiveInfinity) top=RefreshTop(x,z,tile);
                            // Resume from the last cell, clamped past any skipped tiles.
                            // Rounding the entry point could miss a sliver at a corner.
                            if (top>low && (layer!=SightLayer.Walls || sight[tile]!=null) &&
                                !Walk(Mathf.Clamp(cellX,x,x+size-1),Mathf.Clamp(cellZ,z,z+size-1),
                                    1,enter,leave,sight[tile],dugTiles[tile]!=0)) return false;
                        }
                        enter=leave;
                    }
                    if (enter>=stop) break;
                    // Only the crossed axis needs a new parameter. Recompute from
                    // the original endpoint so exact corners still advance both.
                    if (tx==leave) { x+=stepX; tx=(x+edgeX-(double)a.x)/dx; }
                    if (tz==leave) { z+=stepZ; tz=(z+edgeZ-(double)a.y)/dz; }
                }
                if (size==1)
                {
                    cellX=x; cellZ=z;
                    nextX=tx; nextZ=tz;
                }
                return true;
            }

            bool ClearCell(in SightCell cell,int x,int z,double low,double enter,double stop,bool dug)
            {
                float top=layer==SightLayer.All ? cell.Obstacle : float.NegativeInfinity;
                if (top>low && from==null && into==null) return false;
                if (layer!=SightLayer.Terrain && cell.Walls!=null &&
                    cell.Blocks(this,low,a.World(start),b.World(end),from,into,ref tested,survey,slot)) return false;
                if (layer==SightLayer.Walls) return true;
                if (top<=low)
                {
                    if (cell.Ceiling<=low) return true;
                    if (!dug) return ClearGround(enter,stop,false);
                }
                // Check walls and openings up to the cell exit even when the ground is split.
                Vector2 Below(float height) => Point(HeightAt(stop)<=height ? stop : (height-(double)start)/rise);
                bool cut=dug && cell.Ceiling>low;
                double halfX=cut ? CrossX(x+.5) : 0, halfZ=cut ? CrossZ(z+.5) : 0;
                do
                {
                    if (top>low)
                    {
                        var p=Point(enter);
                        var q=Below(top);
                        // The padded footprint is convex, so its two ends suffice.
                        bool Opening(Structure s) => AtWindow(s,p) && AtWindow(s,q);
                        if (!Opening(from) && !Opening(into)) return false;
                    }
                    double leave=stop;
                    if (cell.Ceiling>low)
                    {
                        // The bed is bilinear within a metre, the trench brush within
                        // half a metre.
                        void Split(double t) { if (t>enter && t<leave) leave=t; }
                        if (cut)
                        {
                            Split(halfX);
                            Split(halfZ);
                        }
                        if (!ClearGround(enter,leave,cut)) return false;
                    }
                    if (leave==stop) return true;
                    enter=leave;
                    low=HeightAt(enter);
                } while (cell.Top>low);
                return true;
            }

            bool ClearGround(double lo,double hi,bool cut)
            {
                double mid=(lo+hi)*.5;
                var p=Point(lo);
                var q=Point(mid);
                var r=Point(hi);
                if (Routes.Crossing(q) is { Open:true } span && span.Blocks(p,HeightAt(lo),r,HeightAt(hi))) return false;
                // ClearCell split the ray at the half-metre grid. Over a
                // crater the only remaining bend is the mesh diagonal.
                if (cut && holes!=null && CraterTileAt(q) && holes.Weight(q)>0 && CutWeight(q)==0)
                {
                    if (HeightAt(lo)<DugHeight(p,holes) || HeightAt(hi)<DugHeight(r,holes)) return false;
                    if (dx+dz==0) return true;
                    double edge=(Math.Floor(q.x*2)+Math.Floor(q.y*2)+1)*.5;
                    double cross=(edge-a.x-a.y)/(dx+dz);
                    return cross<=lo || cross>=hi || HeightAt(cross)>=DugHeight(Point(cross),holes);
                }
                double left=HeightAt(lo)-Bed(p);
                double middle=HeightAt(mid)-Bed(q);
                double right=HeightAt(hi)-Bed(r);
                double gap=Minimum(left,middle,right);
                if (!cut || gap>=Spoil) return gap>=0;
                // Even at full depth the boards bound every point on this interval.
                if (gap<BoardLevel) return false;

                // Spoil rises to one crest then falls into the cut. Bound it over
                // the entire brush interval and split only if clearance is uncertain.
                float u=CutWeight(p),v=CutWeight(q),w=CutWeight(r);
                if (left<Deformation(u) || middle<Deformation(v) || right<Deformation(w)) return false;
                float peak=Mathf.Clamp(SpoilCrest,(float)Minimum(u,v,w),(float)-Minimum(-u,-v,-w));
                if (gap>=Deformation(peak) || p.Equals(q) || q.Equals(r)) return true;
                return ClearGround(lo,mid,true) && ClearGround(mid,hi,true);
            }
        }

        // Along a straight segment a bilinear field is quadratic. Its minimum
        // is at an edge unless the derivative changes from negative to positive.
        static double Minimum(double left,double middle,double right)
        {
            double bend=2*(left+right-2*middle), delta=left-right;
            return bend>Math.Abs(delta) ? middle-delta*delta/(4*bend) : Math.Min(left,right);
        }

        static float Smooth(float low, float high, float x)
        {
            float t = Mathf.InverseLerp(low, high, x);
            return t*t*(3-2*t);
        }

        // The arterial roads cross dry drainage cuts. Keep the ends shallow and
        // passable so even after losing both decks a convoy can go around.
        void BridgeCuts(Battlefield source)
        {
            bool urban=Layout.Id==District.Foundry;
            // Span the two Salt Market side roads clear of the opening marches to the bazaar.
            var center=urban ? new Vector2(615,281) : new Vector2(454,531);
            var axis=(urban ? new Vector2(5,1) : new Vector2(11,5)).normalized;
            if (!OnRoad(center) || !OnRoad(Size.Mirror(center)) || Bed(center)<=0) return;
            Cut(center,axis);
            Cut(Size.Mirror(center),-axis);

            void Cut(Vector2 at,Vector2 along)
            {
                var across=Vector2.Perpendicular(along)*(urban ? -1 : 1);
                var road=Add(at,true);
                var bypass=Add(at+across*16,false);
                // The Foundry drain runs up to the retaining wall below the tower.
                float start=urban ? -9 : -34, end=urban ? 37 : 44;
                int reach=Mathf.CeilToInt(14+end*Mathf.Abs(across.x));
                for (int z=(int)at.y-48;z<=(int)at.y+48;z++)
                for (int x=(int)at.x-reach;x<=(int)at.x+reach;x++)
                {
                    var p=new Vector2(x,z);
                    float u=Mathf.Abs(road.Along(p)), v=Vector2.Dot(p-at,across);
                    var span=v<8 ? road : bypass;
                    float lateral=Mathf.Abs(span.Across(p));
                    if (source==null && u<14 && v>start && v<end)
                    {
                        ref float h=ref surface[z*Stride+x];
                        float shoulder=(1-Smooth(3,6,lateral))*(1-Smooth(10,14,u));
                        h=Mathf.Lerp(h,span.Height(p)-.06f,shoulder);
                        float taper=Smooth(start,start+(urban ? 4 : 11),v)*(1-Smooth(end-12,end,v));
                        float depth=2.85f*taper*(1-Smooth(3,7.5f,u));
                        h-=Mathf.Min(depth,Mathf.Max(0,h-.18f));
                    }
                    p+=Vector2.one*.5f;
                    u=Mathf.Abs(road.Along(p));
                    v=Vector2.Dot(p-at,across);
                    if (u>11 || v<start+(urban ? 1 : 5) || v>end-6) continue;
                    span=v<8 ? road : bypass;
                    lateral=Mathf.Abs(span.Across(p));
                    Routes.BridgeCell(x,z,span,lateral,u<=8);
                    // The sight broad phase must include either deck, even before it is built.
                    if (source==null && lateral<=4) ceilings[z*Width+x]=span.Height(p)+Spoil;
                }

                BridgeSpan Add(Vector2 point,bool main)
                {
                    int id=Bridges.Count;
                    var span=new BridgeSpan(id,point,along,this,source?.Bridges[id],main);
                    Bridges.Add(span);
                    return span;
                }
            }
        }

        internal void ChangeBridge(BridgeSpan span)
        {
            foreach (var (point,mode) in span.Lanes) Routes.Scenery(point,0,mode,span.Open);
            ++BridgeRevision;
            ShellChanged();
        }

        public float Shore(Vector2 p) => float.PositiveInfinity;
        internal BridgeSpan DeckAt(Vector2 p,float width=BridgeSpan.Width*.5f) =>
            Routes.Crossing(p) is { Open:true } span && span.Contains(p,width) ? span : null;
        public bool Bridge(Vector2 p,float width=BridgeSpan.Width*.5f) => DeckAt(p,width)!=null;
        public bool PassableGoal(Vector2 p, Travel mode) => Size.Inside(p) &&
            (Routes.Crossing(p)==null || Routes.FreeInside(p,mode));

        // Scenery sits on one of the two survey triangles, even when a nearby
        // cut subdivides it. The bilinear bed can leave roots hanging on ridges.
        internal float RootHeight(Vector2 p,float offset=0) =>
            SurveyHeight(p)+ProfileOffset(p,offset);

        // Barycentric coordinates on the same descending diagonal as Triangles.
        internal static (Vector2 a,Vector2 b,Vector2 c,Vector3 weights) SurveyFace(Vector2 p,int scale)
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

        internal float SurveyHeight(Vector2 p)
        {
            if (p.x==(int)p.x || p.y==(int)p.y) return Bed(p);
            var (a,b,c,w)=SurveyFace(p,1);
            return w.x*Bed(a)+w.y*Bed(b)+w.z*Bed(c);
        }

        // The ground mesh interpolates displaced heights. Applying the nonlinear
        // brush to an interpolated weight can bury a whole tread on the slope.
        internal float DugHeight(Vector2 p,bool viewed=false) => DugHeight(p,viewed ? ViewedCraters : null);

        float DugHeight(Vector2 p,CraterBed holes)
        {
            var (a,b,c,w)=SurveyFace(p,2);
            return w.x*DugVertex(a,holes)+w.y*DugVertex(b,holes)+w.z*DugVertex(c,holes);
        }

        // Shell fragments, wheels and spreading dust repeatedly cross the same
        // half-metre triangles. Cache vertices, never interpolated ray heights.
        readonly (CraterBed bed,int revision,int key,float y)[] dugVertices=new (CraterBed,int,int,float)[64*64];

        float DugVertex(Vector2 at,CraterBed holes)
        {
            if (holes==null || holes.Holes.Count==0) return SurveyHeight(at)+ProfileOffset(at,Deformation(CutWeight(at)));
            int x=(int)(at.x*2), z=(int)(at.y*2);
            int key=(z<<16)|(x&65535), revision=SurfaceRevision+holes.Holes.Count;
            ref var vertex=ref dugVertices[((z&63)<<6)|(x&63)];
            if (vertex.key!=key || vertex.bed!=holes || vertex.revision!=revision)
                vertex=(holes,revision,key,SurveyHeight(at)+ProfileOffset(at,Deformation(GroundWeight(at,holes))));
            return vertex.y;
        }

        internal Vector3 GroundNormal(Vector2 p,bool viewed)
        {
            var holes=viewed ? ViewedCraters : Craters;
            if (CraterTileAt(p) && holes?.Weight(p)>0 && CutWeight(p)==0)
            {
                // The two triangles have opposite steps along both axes.
                var (a,b,c,_)=SurveyFace(p,2);
                float h=DugVertex(a,holes), inv=1/(b.x-a.x);
                return new Vector3((h-DugVertex(b,holes))*inv,1,(h-DugVertex(c,holes))*inv).normalized;
            }
            const float step=.05f;
            var dx=Vector2.right*step;
            var dz=Vector2.up*step;
            return new Vector3(Elevation(p-dx)-Elevation(p+dx),2*step,Elevation(p-dz)-Elevation(p+dz)).normalized;
        }

        internal float GroundWeight(Vector2 p) => GroundWeight(p,ViewedCraters);

        float GroundWeight(Vector2 p,CraterBed holes)
        {
            float cut=CutWeight(p);
            return cut>0 || holes==null ? cut : holes.Weight(p);
        }

        // Ballistics and movement do not depend on a connected player's survey.
        // Use the same displaced triangles as the ground mesh inside a shell hole.
        internal bool CraterTileAt(Vector2 p) => Craters.Holes.Count!=0 && Size.Inside(p) &&
            (dugTiles[Tile((int)p.x,(int)p.y)]&CraterTile)!=0;

        internal float PhysicalHeight(Vector2 p) => BedHeight(p,Craters);
        internal float CollisionFloor(Vector2 p) => BedHeight(p,Craters,true);
        internal float SurveyFloor(Vector2 p,int side) => BedHeight(p,KnownCraters(side),true);
        internal float ViewedFloor(Vector2 p) => BedHeight(p,ViewedCraters,true);

        float BedHeight(Vector2 p,CraterBed holes,bool boards=false)
        {
            if ((!hasExcavation && (holes==null || holes.Holes.Count==0)) || !Size.Inside(p)) return Natural(p);
            byte flags=dugTiles[Tile((int)p.x,(int)p.y)];
            if (flags==0) return Natural(p);
            float cut=(flags&TrenchTile)!=0 ? BrushWeight(p) : 0;
            if (cut==0 && (flags&CraterTile)!=0 && holes?.Weight(p)>0) return DugHeight(p,holes);
            return boards ? ImpactFloor(p,cut) : Natural(p)+Deformation(cut);
        }

        // Keep a way through a bombed road. Tracks bridge the lip more
        // easily than tyres, and braking remains with the normal driver.
        internal float CrossingSpeed(Vector2 at,Vector2 forward,float limit,bool tracked)
        {
            if (Craters.Holes.Count==0) return limit;
            var ahead=at+forward*1.6f;
            if (!CraterTileAt(at) && !CraterTileAt(ahead)) return limit;
            float depth=Mathf.Max(Craters.Weight(at),Craters.Weight(ahead));
            if (depth<=.13f || Bridge(at) || CutWeight(at)>0) return limit;
            return limit*Mathf.Lerp(1,tracked ? .7f : .42f,Mathf.InverseLerp(.13f,1.22f,depth));
        }

        internal bool StampCrater(CraterBed.Hole hole)
        {
            if (!Craters.Stamp(hole)) return false;
            // Only rays touching the brush need a fresh trace. A rim sample
            // on a tile edge also moves the adjacent half-metre triangle.
            int revision=NextSightRevision();
            var extent=Vector2.one*(hole.Radius+.5f);
            var low=hole.At-extent;
            var high=hole.At+extent;
            for (int z=(int)low.y&~(TileSize-1);z<=high.y && z<Height;z+=TileSize)
            for (int x=(int)low.x&~(TileSize-1);x<=high.x && x<Width;x+=TileSize)
            {
                dugTiles[Tile(x,z)]|=CraterTile;
                sightEdits[SightBlock(x,z)]=revision;
            }
            return true;
        }

        internal float GroundHeight(Vector2 p) => GroundHeight(p,CutWeight(p),Natural(p));
        internal float GroundHeight(Vector2 p,float cut,float natural) =>
            cut==0 && ViewedCraters?.Weight(p)>0 ? DugHeight(p,true) : natural+Deformation(cut);

        internal float ProfileOffset(Vector2 p,float depth)
        {
            // Start on the survey face and meet the boards at full depth.
            // The survey and the bilinear bed already agree on metre edges.
            if (depth<0 && p.x!=(int)p.x && p.y!=(int)p.y)
                depth+=(Bed(p)-SurveyHeight(p))*Mathf.Min(1,depth/FloorDrop);
            return depth;
        }

        public float Natural(Vector2 p) => DeckAt(p) is {} span ? span.Height(p) : Bed(p);

        public float Bed(Vector2 p)
        {
            int x=(int)p.x, z=(int)p.y;
            if (p.x<0) { p.x=0; x=0; }
            else if (x>=Width) { p.x=Width; x=Width-1; }
            if (p.y<0) { p.y=0; z=0; }
            else if (z>=Height) { p.y=Height; z=Height-1; }
            int i=z*Stride+x;
            if (p.x==x && p.y==z) return surface[i];
            float t = p.x-x;
            float a = surface[i] + t*(surface[i+1]-surface[i]);
            float b = surface[i+Stride] + t*(surface[i+Stride+1]-surface[i+Stride]);
            return a+(b-a)*(p.y-z);
        }

        // A contact patch can cross a bank even when its centre is on untouched ground.
        internal bool NearExcavation(Vector2 p,int radius)
        {
            if (ViewedCraters!=null && ViewedCraters.Near(p,radius)) return true;
            if (!hasExcavation) return false;
            int x=Mathf.FloorToInt(p.x), z=Mathf.FloorToInt(p.y);
            int right=Mathf.Min(Width-1,x+radius)>>2, top=Mathf.Min(Height-1,z+radius)>>2;
            for (int j=Mathf.Max(0,z-radius)>>2;j<=top;j++)
            for (int i=Mathf.Max(0,x-radius)>>2;i<=right;i++)
                if ((dugTiles[j*(Width/4)+i]&TrenchTile)!=0) return true;
            return false;
        }

        public float CutWeight(Vector2 p) => hasExcavation && Size.Inside(p) ? CutInside(p) : 0;

        float CutInside(Vector2 p) =>
            (dugTiles[Tile((int)p.x,(int)p.y)]&TrenchTile)!=0 ? BrushWeight(p) : 0;

        float BrushWeight(Vector2 p)
        {
            float x = p.x*2, z = p.y*2;
            int i = (int)x, j = (int)z;
            var low=brush[j];
            // Refuge rings and trench paths often land exactly on a brush sample.
            if (x==i && z==j) return low[i];
            var high=brush[j+1];
            return Mathf.Lerp(Mathf.Lerp(low[i], low[i+1], x-i),
                Mathf.Lerp(high[i], high[i+1], x-i), z-j);
        }

        internal const float TrenchBank=1.09f;
        internal const float TrenchFloor=1.523f;
        internal static readonly float FloorDrop=Deformation(TrenchFloor);
        internal const float BoardLevel=-1.134f;
        internal float BoardLift(Vector2 point) => Mathf.Max(0,BoardLevel-Deformation(CutWeight(point)));
        internal float ImpactFloor(Vector2 at,float cut) => Natural(at)+Mathf.Max(BoardLevel,Deformation(cut));
        internal float ImpactFloor(Vector2 at) => ImpactFloor(at,CutWeight(at));
        const float CutRadius=2.2f;
        internal static float CutDepth(Vector2 point,Vector2 a,Vector2 b) => CutRadius-DistanceToLine(point,a,b);
        // The brush rounds the end of a cut. The timber cap is at the
        // endpoint, one floor radius before that rounded surface runs out.
        internal const float TrenchFloorRadius=CutRadius-TrenchFloor;
        const float SpoilCrest=.776f;
        public static float Deformation(float w) =>
            w <= .13f ? 0f :
            .225f * (Smooth(.13f, SpoilCrest, w) - Smooth(SpoilCrest, 1.15f, w)) - 1.23f*Smooth(.945f, TrenchFloor, w);
        public float Elevation(Vector2 p) => Natural(p) + Deformation(CutWeight(p));
        // Strategic surveys and old field marks must not disclose unseen shell holes.
        public bool Sheltered(Vector2 p) => Size.Inside(p) && ShelteredInside(p,out _,out _,null);

        internal bool Sheltered(Vector2 p,out bool onFloor,int side=0)
        {
            onFloor=false;
            return Size.Inside(p) && ShelteredInside(p,out onFloor,out _,KnownCraters(side));
        }

        bool ShelteredInside(Vector2 p,out bool onFloor,out float cut,CraterBed holes)
        {
            cut=hasExcavation ? CutInside(p) : 0;
            onFloor=cut>=TrenchFloor;
            return cut>TrenchBank || cover[(int)(p.y*2)]?[(int)(p.x*2)]==true ||
                cut==0 && holes?.Shelters(p)==true;
        }

        public static Vector2 NearestOnLine(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b-a;
            float t = Mathf.Clamp01(Vector2.Dot(p-a, d) / Mathf.Max(.0001f, d.sqrMagnitude));
            return a + d*t;
        }

        internal static float SegmentLength(Works type) => type == Works.Sandbags ? 2 : 4;
        internal static int SegmentCount(Works type,float length) => Mathf.Max(1,Mathf.RoundToInt(length/SegmentLength(type)));

        // Fit each model between the same two ground contacts in the ghost,
        // the growing wall and its permanent replacement.
        internal (Vector3 at,Quaternion turn,float stretch) SegmentPose(Vector2 center,Vector2 along,float length,float unit)
        {
            var half=along*(length*.5f);
            var a=center-half;
            var b=center+half;
            var start=a.World(RootHeight(a));
            var end=b.World(RootHeight(b));
            return ((start+end)*.5f,Quaternion.LookRotation(end-start),(end-start).magnitude/unit);
        }

        // Both sides of a wall offer cover.
        public void Fence(Works type, Vector2 a, Vector2 b, int side = 1)
        {
            Defences.Add((type, a, b, side));
            BlockLine(type,a,b);
        }

        // Views can be several ticks behind, or be created after the breach.
        internal readonly List<int> RemovedDefences=new();

        internal void ClearDefence(int index,Vector2 point)
        {
            var (type,a,b,side)=Defences[index];
            BlockLine(type,a,b,remove:true);
            RemovedDefences.Add(index);
            Defences.RemoveAt(index);
            // Cut at model joints so the surviving steel keeps its exact spacing.
            float length=(b-a).magnitude;
            if (length<.001f) return;
            int count=SegmentCount(type,length);
            float along=(point-a).magnitude, margin=type==Works.Wire ? 1.5f : 2.5f;
            int first=Mathf.FloorToInt((along-margin)*count/length);
            int last=Mathf.CeilToInt((along+margin)*count/length);
            if (first>0) Fence(type,a,Vector2.Lerp(a,b,(float)first/count),side);
            if (last<count) Fence(type,Vector2.Lerp(a,b,(float)last/count),b,side);
        }

        void BlockStrip(Vector2 a,Vector2 b,float clearance,Travel mode,bool remove=false)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt((b-a).magnitude*4));
            for (int i = 0; i <= steps; ++i)
            {
                var p = Vector2.Lerp(a, b, i/(float)steps);
                if (!Size.Inside(p, .5f)) continue;
                Routes.Block(p,clearance,mode,remove);
            }
        }

        internal void BlockLine(Works type,Vector2 a,Vector2 b,bool remove=false)
        {
            if (type==Works.Wire) BlockStrip(a,b,.8f,Travel.Foot,remove);
            else BlockStrip(a,b,type==Works.TankTraps ? 1.5f : 1.9f,Travel.Wheel,remove);
            if (type is not (Works.Sandbags or Works.TankTraps)) return;
            var span=b-a;
            float unit=SegmentLength(type);
            int count=SegmentCount(type,span.magnitude);
            float half=span.magnitude/(2*count);
            var axis=span.normalized;
            if (type==Works.TankTraps)
            {
                if (span.magnitude<.001f) return;
                var steel=Architecture.Cover(Blueprint.Of(type).Model);
                for (int i=0;i<count;i++)
                {
                    var center=a+axis*((i+.5f)*2*half);
                    if (!Size.Inside(center)) continue;
                    var pose=SegmentPose(center,axis,2*half,unit);
                    if (remove) RemoveCover(steel,pose.at.Ground());
                    else AddCover(new Scenery(steel,pose.at,pose.turn,new Vector3(1,1,pose.stretch),CoverMaterial.Metal));
                }
                return;
            }
            // Include the full barrel clearance radius, rounded out for distant endpoints.
            var pad=Vector2.one*(half+BagMargin+.01f);
            for (int i=0;i<count && a!=b;i++)
            {
                var at=a+span*((i+.5f)/count);
                int index=Sandbags.Count;
                Sandbags.Add((at,axis,half,Natural(at)));
                BagSilhouette(index);
                // LayWall may finish a connected run in many small increments.
                if (index==0 || i==0 && a!=lastBagEnd || index-BagRuns[^1].first>=16)
                    BagRuns.Add((index,index+1,at-pad,at+pad));
                else
                {
                    var run=BagRuns[^1];
                    BagRuns[^1]=(run.first,index+1,Vector2.Min(run.low,at-pad),Vector2.Max(run.high,at+pad));
                }
                lastBagEnd=b;
            }
            Routes.Wall(a,b);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x)*2)-4), x1 = Mathf.Min(Width*2-1, Mathf.CeilToInt(Mathf.Max(a.x, b.x)*2)+4);
            int z0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y)*2)-4), z1 = Mathf.Min(Height*2-1, Mathf.CeilToInt(Mathf.Max(a.y, b.y)*2)+4);
            for (int z = z0; z <= z1; ++z)
            for (int x = x0; x <= x1; ++x)
                if (DistanceToLine(new Vector2(x*.5f+.25f, z*.5f+.25f), a, b) < 1.35f)
                    (cover[z]??=new bool[Width*2])[x]=true;
        }

        public static float DistanceToLine(Vector2 p,Vector2 a,Vector2 b) => (p-NearestOnLine(p,a,b)).magnitude;

        public bool ClearPlot(Vector2 p, float radius)
        {
            if (!Size.Inside(p, radius + 1)) return false;
            int size = Mathf.CeilToInt(radius);
            for (int z = -size; z <= size; ++z)
            for (int x = -size; x <= size; ++x)
            {
                if (x*x+z*z > radius*radius) continue;
                Vector2 q = p + new Vector2(x,z);
                if (!Routes.Free(q,Travel.Foot) || Rail(q) || CutWeight(q)>.45f) return false;
            }
            return true;
        }

        // A floor point needs a brush corner within the cut radius for walking.
        // Include the whole half-metre cell. Overlapping boxes still need an exact walk.
        readonly List<Bounds> floorRegions=new();

        void ExtendFloor(Vector2 a,Vector2 b)
        {
            var pad=Vector2.one*(TrenchFloorRadius+.51f);
            var region=new Bounds();
            region.SetMinMax(Vector2.Min(a,b)-pad,Vector2.Max(a,b)+pad);
            for (int i=floorRegions.Count-1;i>=0;i--)
            {
                if (!region.Intersects(floorRegions[i])) continue;
                region.Encapsulate(floorRegions[i]);
                floorRegions.RemoveAt(i);
                i=floorRegions.Count; // The enlarged box may bridge earlier cuts.
            }
            floorRegions.Add(region);
        }

        internal bool MayShareFloor(Vector2 from,Vector2 to)
        {
            foreach (var region in floorRegions)
                if (region.Contains(from) && region.Contains(to)) return true;
            return false;
        }

        public void Excavate(Vector2 a, Vector2 b,int side=0)
        {
            Dig(a,b,side:side);
            foreach (var hub in TrenchHubs) hub.JoinPost(this,a,b);
        }

        internal void Dig(Vector2 a,Vector2 b,bool deferBanks=false,int side=0)
        {
            NextSightRevision();
            hasExcavation = true;
            var mid=(a+b)*.5f;
            // Unowned survey cuts have no builder. Player works keep their own front across midfield.
            var away=side!=0 ? mid-Apron(side) :
                ((mid-Yard).sqrMagnitude<(mid-Opposite).sqrMagnitude ? Opposite : Yard)-mid;
            var left=Vector2.Perpendicular(b-a);
            float facing=Vector2.Dot(left,away);
            if (side!=0 && Mathf.Abs(facing)<.001f) facing=Vector2.Dot(left,Outward(side,mid));
            int front=facing>=0 ? 1 : -1;
            Cuts.Add((a,b,front));
            ExtendFloor(a,b);
            Routes.Trench(a,b);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x)*2)-5);
            int z0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y)*2)-5);
            int x1 = Mathf.Min(Width*2, Mathf.CeilToInt(Mathf.Max(a.x, b.x)*2)+5);
            int z1 = Mathf.Min(Height*2, Mathf.CeilToInt(Mathf.Max(a.y, b.y)*2)+5);
            // A lattice point on a tile boundary affects the preceding
            // half-metre cell too. Keep both sides eligible for interpolation.
            for (int z=Mathf.Max(0,z0-1)>>3;z<=Mathf.Min(Height/4-1,z1>>3);z++)
            for (int x=Mathf.Max(0,x0-1)>>3;x<=Mathf.Min(Width/4-1,x1>>3);x++)
            {
                dugTiles[z*(Width/4)+x]|=TrenchTile;
                sightEdits[SightBlock(x*TileSize,z*TileSize)]=sightRevision;
            }
            for (int z = z0; z <= z1; ++z)
            {
                var row=brush[z];
                if (row==uncut) row=brush[z]=new float[uncut.Length];
                for (int x = x0; x <= x1; ++x)
                {
                    float weight = CutDepth(new Vector2(x*.5f, z*.5f),a,b);
                    row[x]=Mathf.Max(row[x],weight);
                }
            }
            (Banks??=new TrenchBanks(this)).Add(a,b,front,deferBanks);
        }
    }

    public sealed partial class Skirmish
    {
        internal const int DemolitionCost=60;
        internal IReadOnlyList<BridgeSpan> Bridges => Map.Bridges;

        internal bool OpenBridge(BridgeSpan span)
        {
            if (span==null || span.Open || (uint)span.Id>=Bridges.Count || Bridges[span.Id]!=span) return false;
            span.Strength=60;
            span.Temporary=true;
            Map.ChangeBridge(span);
            return true;
        }

        internal string DemolishOrder(Group unit,Vector2 at,bool apply)
        {
            if (!Orderable(unit) || unit.Role is not (Role.Line or Role.Engineer) || unit.Pending || unit.Busy ||
                unit.Boarding!=null || Team(unit).Work!=null || Team(unit).Bridging) return "Select available infantry or engineers";
            var span=Map.Routes.Crossing(at);
            if (span==null || !span.Open || !span.Contains(at,span.HalfWidth+1)) return "Choose a standing bridge";
            foreach (var p in Team(unit).People)
            {
                if (!p.Mobile || p.Inside || p.Pinned || p.InCare || p.Health!=Condition.Fit ||
                    p.TravelPending || Ticks<p.DiveUntil) continue;
                var point=Battlefield.NearestOnLine(p.Position,span.A,span.B);
                if (DistanceSquared(p.Position,point)>36 || !Map.Routes.OpenSegment(p.Position,point,Travel.Foot) ||
                    !new Look(p,Ticks,true).Sees(Map,point,.6f)) continue;
                if (span.Fuse!=0) return "Bridge already wired";
                var force=Of(unit.Side);
                if (OrderCheck.Cost(force,DemolitionCost).Error is string error) return error;
                if (!apply) return null;
                force.Supplies-=DemolitionCost;
                span.ArmedBy=unit.Side;
                span.Charge=point.World(span.Height(point)+.1f);
                span.Fuse=Ticks+5*Production.TicksPerSecond;
                Desk(unit.Side).LogAt(Ticks,"Bridge wired / Move clear in 5 seconds",true,span.Center);
                return null;
            }
            return "Stop a fit soldier within 6 m of the bridge";
        }

        internal void StepBridge()
        {
            foreach (var span in Map.Bridges)
            {
                if (span.Fuse==0) continue;
                int left=span.Fuse-Ticks;
                if (left>0 && left!=Grenade.Fuse-Grenade.Flight) continue;
                var at=span.Charge;
                // A planted charge has no thrower or flight to disclose.
                var charge=new Grenade(at,at,0,span.Fuse-Grenade.Fuse);
                if (left>0) { Scatter(charge,null); continue; }
                AllGrenades.Add(charge);
                foreach (var (side,picture) in pictures)
                    if (side==span.ArmedBy || SeenBlast(at+Vector3.up,side)) picture.Grenades.Add(charge);
                    else ++picture.UnseenBursts;
                Blast(charge,null);
                if (span.Open) DropBridge(span);
            }
        }

        internal void DamageBridges(BlastCharge charge,Vector3 impact)
        {
            foreach (var span in Map.Bridges)
            {
                if (!span.Open) continue;
                var p=impact.Ground();
                float end=Mathf.Max(0,Mathf.Abs(span.Along(p))-BridgeSpan.HalfLength);
                float side=Mathf.Max(0,Mathf.Abs(span.Across(p))-span.HalfWidth);
                float rise=impact.y-span.Height(p);
                float distance=Mathf.Sqrt(end*end+side*side+rise*rise);
                if (distance>=charge.Core) continue;
                span.Strength-=Mathf.RoundToInt(4*charge.Scale*(charge.Core-distance));
                if (!span.Open) DropBridge(span);
            }
        }

        void DropBridge(BridgeSpan span)
        {
            span.Strength=span.Fuse=span.ArmedBy=0;
            span.Charge=default;
            span.FellAt=Ticks;
            Map.ChangeBridge(span);
        }

        internal void HashBridge(ref LanHash h)
        {
            h.Add(Bridges.Count);
            foreach (var span in Map.Bridges)
            {
                h.Add(span.Strength); h.Add(span.Temporary); h.Add(span.Fuse); h.Add(span.ArmedBy); h.Add(span.FellAt);
                if (span.Fuse!=0) h.Add(span.Charge);
            }
        }
    }
}
