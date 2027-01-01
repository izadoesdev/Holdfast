#if SILTLINE_WATCH
extern alias Imported;
#endif
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public readonly partial struct FieldSize
    {
        // Earlier surveys predate the size fields.
        internal const int StandardWidth=1280;
        internal const int StandardHeight=1024;
        public static FieldSize Standard => default;
        readonly int width,height;
        internal FieldSize(int width,int height) => (this.width,this.height)=(width,height);
        public int Width => width==0 ? StandardWidth : width;
        public int Height => height==0 ? StandardHeight : height;
        public Vector2 Center => new(Width*.5f,Height*.5f);
        public Vector2 Mirror(Vector2 p) => new(Width-p.x,Height-p.y);
        // Which way a yard's front lies: 1 from the west of the field, -1 from the east. An army's number says nothing about it.
        internal int Ahead(Vector2 yard) => yard.x<Width*.5f ? 1 : -1;
        public bool Inside(Vector2 p,float margin=0) =>
            p.x>=margin && p.x<Width-margin && p.y>=margin && p.y<Height-margin;
        public Vector2 Clamp(Vector2 p,float margin=.5f) =>
            new(Mathf.Clamp(p.x,margin,Width-margin),Mathf.Clamp(p.y,margin,Height-margin));

        const int Columns=8, Rows=6;
        static readonly string[] squares=new string[Columns*Rows];
        public string Grid(Vector2 at)
        {
            int column=Mathf.Clamp((int)(at.x*Columns/Width),0,Columns-1);
            int row=Mathf.Clamp((int)((Height-at.y)*Rows/Height),0,Rows-1);
            return squares[row*Columns+column] ??= $"{(char)('A'+column)}{row+1}";
        }
    }

    [Serializable]
    public sealed partial class Vale
    {
        [Serializable]
        public struct Prop
        {
            public string model;
            public string variety;
            public bool Crop => variety is "Grain" or "Sunflower" or "Maize" or "Lavender" or "Flax";
            public float x, z, size, yaw, radius;
            public bool fallen; // A house that came down before the battle.
            public Vector2 Point => new Vector2(x, z);
        }

        public partial struct Place
        {
            internal readonly Vector2 point => new(x,y);
        }

        public Prop[] props;
        public Vector2[] homes, relays;
        public Vector2 home { get=>homes[0]; set=>homes[0]=value; }
        [NonSerialized] public short[] levels;
        // The town every army reaches at about the same time: the one whose farthest yard lies nearest. Where a river runs
        // through the middle of the land, that is a bridgehead.
        internal Vector2 Middle
        {
            get
            {
                var middle=Size.Center;
                float least=float.MaxValue;
                foreach (var town in towns)
                {
                    float farthest=0;
                    for (int i=0;i<Armies;i++) farthest=Mathf.Max(farthest,(town.point-homes[i]).sqrMagnitude);
                    if (farthest<least) (middle,least)=(town.point,farthest);
                }
                return middle;
            }
        }
        public string roads, soft, paved;
        public District Id { get; private set; }
        [LanLocal("Survey dimensions copied into Battlefield.Size")] public int width,height;
        public FieldSize Size => new(width,height);
        public string Name => Title(Id);
        internal static string SurveyPath(District id) => "Field/"+Normalize(id);

        // Cache only the private survey. Each batch check can reshape its own copy.
        static Vale batchSurvey;
        internal static bool GroupedChecks;
        public static Vale Load(District id=District.RedSalt)
        {
            id=Normalize(id);
            bool grouped=Application.isBatchMode && (Application.isEditor || GroupedChecks);
            if (grouped)
            {
                if (batchSurvey?.Id!=id) batchSurvey=ReadSurvey(id);
                return batchSurvey.CopySurvey();
            }
            return ReadSurvey(id);
        }

        internal Vale CopyProps()
        {
            var copy=(Vale)MemberwiseClone();
            copy.props=(Prop[])props.Clone();
            return copy;
        }

        Vale CopySurvey()
        {
            var copy=CopyProps();
            copy.homes=(Vector2[])homes.Clone();
            copy.towns=(Place[])towns.Clone();
            copy.relays=(Vector2[])relays.Clone();
            copy.houses=(HouseSurvey[])houses.Clone();
            copy.yards=(YardSurvey[])yards.Clone();
            copy.levels=(short[])levels.Clone();
            copy.city=null;
            copy.lots=null;
            return copy;
        }

        static Vale ReadSurvey(District id)
        {
            string path=SurveyPath(id);
            var survey=RuleData.Text(path);
            if (!survey) throw new InvalidOperationException("Missing terrain survey: "+path);
            return ReadSurvey(id,survey.text);
        }

        internal static Vale ReadSurvey(District id,string json)
        {
            string path=SurveyPath(id);
#if SILTLINE_WATCH
            // JsonUtility only recognizes nested records registered during import.
            var data=JsonUtility.FromJson<Imported::Siltline.Vale>(json);
            var map=new Vale { width=data.width,height=data.height,facades=data.facades,homes=data.homes, towns=Array.ConvertAll(data.towns,p=>new Place { x=p.x,y=p.y }),
                houses=Array.ConvertAll(data.houses ?? new Imported::Siltline.HouseSurvey[0],p=>new HouseSurvey { ring=p.ring,floors=p.floors,door=p.door,kind=p.kind }),
                yards=Array.ConvertAll(data.yards ?? new Imported::Siltline.YardSurvey[0],p=>new YardSurvey { path=p.path,gate=p.gate,house=p.house }),
                relays=data.relays, roads=data.roads, soft=data.soft, paved=data.paved, props=Array.ConvertAll(data.props,
                    p=>new Prop { model=p.model,variety=p.variety,x=p.x,z=p.z,size=p.size,yaw=p.yaw,radius=p.radius,fallen=p.fallen }) };
            if (data.river is { water:{} pools } river)
                map.river=new RiverSurvey {
                    water=Array.ConvertAll(pools,p=>new RiverSurvey.Water {
                        bank=p.bank,level=p.level,depth=p.depth,
                        islands=p.islands==null ? null : Array.ConvertAll(p.islands,i=>new RiverSurvey.Island { bank=i.bank })
                    }),
                    decks=river.decks==null ? null : Array.ConvertAll(river.decks,d=>new RiverSurvey.Deck {
                        course=d.course,width=d.width,height=d.height,truss=d.truss,spans=d.spans
                    })
                };
#else
            var map=JsonUtility.FromJson<Vale>(json);
#endif
            map.Id=id;
            map.houses??=new HouseSurvey[0];
            map.yards??=new YardSurvey[0];
            YardSurvey.Plot(map.yards,map.houses);
            // Unity can create an empty inline record for an absent JSON field.
            if (map.river?.water is not { Length:>0 }) map.river=null;
            else
            {
                map.river.decks??=Array.Empty<RiverSurvey.Deck>();
                foreach (var pool in map.river.water) pool.islands??=Array.Empty<RiverSurvey.Island>();
                foreach (var deck in map.river.decks) deck.spans??=Array.Empty<float>();
            }
            // The growth and sight grids consist of whole blocks.
            if ((map.width==0)!=(map.height==0) || map.Size.Width<=0 || map.Size.Height<=0 ||
                map.Size.Width%Battlefield.GrowthCell!=0 || map.Size.Height%Battlefield.GrowthCell!=0)
                throw new InvalidOperationException("Invalid battlefield dimensions in "+path);
            var names=map.Land.Towns;
            if (map.homes?.Length!=4 || map.towns?.Length!=names.Length)
                throw new InvalidOperationException("Wrong number of bases or towns in "+path);
            var sites=new HashSet<Vector2>();
            void CheckSite(Vector2 point,float margin)
            {
                if (!map.Size.Inside(point,margin) || !sites.Add(point))
                    throw new InvalidOperationException("Invalid or duplicate site in "+path);
            }
            foreach (var yard in map.homes) CheckSite(yard,28);
            for (int i=0;i<names.Length;i++)
            {
                CheckSite(map.towns[i].point,0);
                map.towns[i].name=names[i];
            }
            var heights=RuleData.Text(path+"Heights");
            int count=(map.Size.Width+1)*(map.Size.Height+1);
            if (!heights || heights.dataSize!=count*sizeof(short))
                throw new InvalidOperationException("Missing or incorrectly sized terrain heights for "+path);
            var samples=heights.GetData<short>();
            map.levels=new short[count];
            for (int i=0;i<count;i++)
                map.levels[i]=BitConverter.IsLittleEndian ? samples[i] : BinaryPrimitives.ReverseEndianness(samples[i]);
            return map;
        }

        // Extra assembly areas also clear the shade baked into the canopy.
        internal IReadOnlyList<Prop> SurveyClearedTrees { get; private set; }

        // Keep extra assembly areas out of the shared menu survey.
        int extraArmies;
        bool pairs;
        internal int Armies => 2+extraArmies;
        internal int Alliance(int side) => MatchRules.Alliance(side,pairs);
        internal int Opposing(int side) => (uint)MatchRules.IndexOf(-side)<Armies ? -side : 1;

        internal int NearestYard(Vector2 point)
        {
            int nearest=0;
            for (int i=1;i<Armies;i++)
                if ((point-homes[i]).sqrMagnitude<(point-homes[nearest]).sqrMagnitude) nearest=i;
            return nearest;
        }

        internal Vale WithArmies(int count,bool pairs=false)
        {
            if (count==Armies && pairs==this.pairs) return this;
            var field=CopySurvey();
            field.extraArmies=count-2;
            field.pairs=pairs;
            var trees=new List<Prop>(SurveyClearedTrees??Array.Empty<Prop>());
            var lots=new List<Prop>(props);
            for (int i=2;i<count;i++)
            {
                var yard=homes[i];
                lots.RemoveAll(p=>
                {
                    if ((p.Point-yard).sqrMagnitude>24*24) return false;
                    if (Battlefield.Tree(p.model)) { trees.Add(p); return true; }
                    return Battlefield.Shrub(p.model) || p.model is "Tuft" or "Stone" or "SplitRail";
                });
                int stride=Size.Width+1, x=(int)yard.x, z=(int)yard.y;
                int level=levels[z*stride+x];
                for (int j=-28;j<=28;j++)
                for (int k=-28;k<=28;k++)
                {
                    int at=(z+j)*stride+x+k;
                    float blend=Mathf.InverseLerp(28,12,Mathf.Sqrt(k*k+j*j));
                    field.levels[at]=checked((short)Mathf.RoundToInt(Mathf.Lerp(levels[at],level,blend)));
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
        internal static Vector3 Corner(this Bounds box,int i) =>
            box.center+Vector3.Scale(box.extents,new Vector3((i&1)*2-1,(i&2)-1,(i>>1&2)-1));
    }

    // Cache one tick for all observers. The view interpolates the same envelope.
    internal readonly struct SmokeCloud
    {
        public const int Lifetime=280;
        internal const float MaxRadius=4;
        public readonly Vector3 Origin;
        public readonly int Tick,Side;
        internal readonly int SmokeTube;
        // What a falling building raises, with a reach and a life of its own. Its picture is the film of the fall.
        internal readonly bool Dust;
        readonly int life;
        readonly float reach,pace;
        readonly Vector3 center;
        readonly float radius,radiusSquared,density;

        internal SmokeCloud(Vector3 origin,int tick,int side,int now,int smokeTube=0) :
            this(origin,tick,side,now,smokeTube,MaxRadius,Lifetime,false) {}

        internal SmokeCloud(Vector3 origin,int tick,float reach,int life) : this(origin,tick,0,tick,0,reach,life,true) {}

        SmokeCloud(Vector3 origin,int tick,int side,int now,int smokeTube,float reach,int life,bool dust) : this()
        {
            (Origin,Tick,Side,SmokeTube)=(origin,tick,side,smokeTube);
            (Dust,this.reach,this.life)=(dust,reach,life);
            pace=life/(float)Lifetime;
            center=Center(now,out radius);
            radiusSquared=radius*radius;
            density=radius>0 ? Opacity(now)/radiusSquared : 0;
        }

        internal SmokeCloud At(int now) => new(Origin,Tick,Side,now,SmokeTube,reach,life,Dust);
        internal bool Gone(int now) => now-Tick>=life;

        public float Radius(float tick) => Mathf.SmoothStep(0,reach,(tick-Tick)/(SmokeTube!=0 ? 20 : 48*pace));
        public float Opacity(float tick) => Mathf.SmoothStep(0,1,(tick-Tick)/(22*pace))*
            Mathf.SmoothStep(0,1,(Tick+life-tick)/(100*pace));
        // Full centre chord of the same parabolic density integral as Depth.
        internal float CentreDepth(float tick) => (4f/3)*Radius(tick)*Opacity(tick);
        public Vector3 Center(float tick) => Center(tick,out _);
        internal Vector3 Center(float tick,out float radius)
        {
            radius=Radius(tick);
            return Origin+Vector3.up*(radius*.41f)+Battlefield.Breeze*(Mathf.Max(0,tick-Tick)*Skirmish.Step*.21f);
        }

        internal bool InBounds(Vector2 low,Vector2 high) => density!=0 &&
            center.x+radius>=low.x && center.x-radius<=high.x && center.z+radius>=low.y && center.z-radius<=high.y;

        // Integrate parabolic density only over the segment inside the sphere.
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

    internal sealed partial class BridgeSpan
    {
        internal const float TrackOffset=1.086f, TrackWidth=.738f, TrackLift=.0845f;
        internal const float HalfLength=9, Width=6.5f;
        [LanLocal("Dimensions from the selected crossing")] internal readonly float Reach=HalfLength, HalfWidth=Width*.5f;
        [LanLocal("Immutable course in the district survey")] internal readonly RiverSurvey.Deck River;
        internal readonly int Id;
        internal readonly bool Road;
        internal readonly Vector2 Center,Axis,A,B;
        // The planks people can walk on, and the whole deck as a hull sees it while it is missing.
        internal readonly List<Vector2> Lanes=new();
        internal Routes.Strip Deck => new(Center,Axis,new Vector2(River==null ? CutReach : Reach,HalfWidth-Kerb));
        // Beyond this the drain is shallow enough to put a wheel in.
        internal const float CutReach=6.32f, Kerb=.17f;
        readonly float level,grade;
        internal int Strength=100, Fuse, ArmedBy, FellAt=-1;
        internal Vector3 Charge;
        internal Person Demolitionist;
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
            if (!road) Strength=0;
            // A planning survey shares the excavated bed, never another game's damage.
            if (original!=null) { level=original.level; grade=original.grade; return; }
            float a=field.Bed(A), b=field.Bed(B);
            level=(a+b)*.5f+.06f;
            grade=(b-a)/(2*HalfLength);
        }

        internal BridgeSpan(int id,RiverSurvey.Deck river,Vector2 a,Vector2 b)
        {
            Id=id;
            River=river;
            Road=true;
            A=a;
            B=b;
            Axis=(b-a).normalized;
            Center=(a+b)*.5f;
            Reach=(b-a).magnitude*.5f;
            HalfWidth=river.width*.5f;
            level=river.height;
        }

        internal float Along(Vector2 p) => Vector2.Dot(p-Center,Axis);
        internal float Across(Vector2 p) => Vector2.Dot(p-Center,Vector2.Perpendicular(Axis));
        internal float Height(Vector2 p) => level+Along(p)*grade;
        internal float BoardHeight(Vector2 p,Vector2 halfTread=default)
        {
            if (River!=null && !Temporary) return Height(p);
            // A wide track can rest on a raised strip even when its centre misses.
            float width=Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(Axis),halfTread));
            bool board=Mathf.Abs(Mathf.Abs(Across(p))-TrackOffset)<=TrackWidth*.5f+width;
            return Height(p)+(board ? TrackLift : 0);
        }
        internal bool Contains(Vector2 p,float width) => Mathf.Abs(Across(p))<=width &&
            (River==null ? Mathf.Abs(Along(p))<=Reach : Vector2.Dot(p-A,Axis)>=0 && Vector2.Dot(p-B,Axis)<=0);

        // A cell straddling a deck edge has a discontinuity. Clip the ray to the
        // deck plane separately from the bilinear earth below it.
        internal bool DeckInterval(Vector2 a,Vector2 b,out double first,out double last)
        {
            double enter=0, leave=1;
            bool crosses=Clip(Along(a),Along(b),Reach) && Clip(Across(a),Across(b),HalfWidth);
            first=enter;
            last=leave;
            return crosses;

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

    public sealed partial class Battlefield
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
        internal int SurfaceRevision => Cuts.Count+Scrapes.Count+BridgeRevision;
        public readonly struct Excavation
        {
            public readonly Vector2 a,b;
            public readonly int front,side;
            internal Excavation(Vector2 a,Vector2 b,int front,int side) =>
                (this.a,this.b,this.front,this.side)=(a,b,front,side);
            public void Deconstruct(out Vector2 start,out Vector2 end,out int facing) => (start,end,facing)=(a,b,front);
        }
        public readonly List<Excavation> Cuts = new();
        // Every layer that people have taken off a metre on its way down to a trench floor.
        internal readonly List<(Vector2 a,Vector2 b,int layer)> Scrapes=new();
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
        // The first bites of a trench cut the ground before there is a place to stand in it.
        internal bool TrenchHere(Vector2 at) => Banks!=null && CutWeight(at)>.13f;
        internal int BankRevision { get; private set; }
        internal void AddHub(TrenchHub hub)
        {
            TrenchHubs.Add(hub);
            Banks?.Connect(hub);
        }
        public readonly List<Structure> Structures = new List<Structure>();
        // The houses of a city that something has happened to, in that order. All the others stand as they were built.
        internal readonly List<Structure> Altered=new();
        readonly int districtStructures;
        internal readonly List<Section> Residents = new List<Section>();
        readonly WallLines walls=new();
        public List<(Works type,Vector2 a,Vector2 b,int side)> Defences => walls.Defences;
        internal List<WallBox> Sandbags => walls.Sandbags;
        internal List<(int first,int end,Vector2 low,Vector2 high)> BagRuns => walls.BagRuns;
        internal const float BagHeight=1.15f, BagHalfWidth=.228f, BagMargin=2;

        internal void State(ref Skirmish.LanHash h)
        {
            h.Add(Cuts.Count);
            foreach (var cut in Cuts) { h.Exact(cut.a); h.Exact(cut.b); h.Add(cut.front); h.Add(cut.side); }
            h.Add(Scrapes.Count);
            foreach (var (a,b,layer) in Scrapes) { h.Exact(a); h.Exact(b); h.Add(layer); }
            walls.State(ref h);
            h.Add(YardGaps.Count);
            foreach (var gap in YardGaps) { h.Add(gap.Yard); h.Exact(gap.A); h.Exact(gap.B); }
            h.Add(Smoke.Count);
            foreach (var cloud in Smoke) { h.Add(cloud.Tick); h.Add(cloud.Side); h.Add(cloud.Origin); }
        }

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
        // Maintain a cell ceiling so most sight samples need only one comparison.
        struct SightCell
        {
            internal float Top;
            internal readonly float Ceiling;
            internal (int building,float top,int bag,TrenchBanks.Cut bank)[] Walls;
            float silhouette, canopy;
            [LanLocal("Follows from the growth that still stands")] float leaves;
            internal SightCell(float ceiling)
            {
                Top=Ceiling=ceiling;
                Walls=null;
                // Zero is a real height above some trench floors.
                silhouette=canopy=leaves=float.NegativeInfinity;
            }
            internal float Silhouette { get=>silhouette; set { silhouette=value; Update(); } }
            internal float Canopy { get=>canopy; set { canopy=value; Update(); } }
            // The top of a hedge or bush standing here. It dims a look and stops nothing.
            internal float Leaves { get=>leaves; set { leaves=value; Update(); } }
            internal readonly float Obstacle => Mathf.Max(canopy,silhouette);
            internal readonly bool Blocks(Battlefield map,double low,Vector3 a,Vector3 b,Structure from,Structure into,ref (Structure room,int prop) tested,
                SurveyMask survey=null,int slot=-1,bool pressure=false)
            {
                foreach (ref readonly var wall in Walls.AsSpan())
                {
                    // A round cracking against the bags or trench lip still makes the crew duck.
                    if (wall.top<=low || pressure && wall.building<0 && (wall.bag>=0 || wall.bank!=null)) continue;
                    if (wall.bank!=null)
                    {
                        if (ShotPath.Crosses(wall.bank,a,b)) return Hit();
                        continue;
                    }
                    if (wall.building<0)
                    {
                        // Negative indices select scenery. Sight and shots share the same faces.
                        if (wall.bag<0)
                        {
                            if (tested.prop==wall.bag) continue;
                            tested.prop=wall.bag;
                            var obstacle=map.scenery[~wall.bag];
                            if (obstacle.Site!=null && survey!=null && survey.Unpublished(obstacle.Site)) continue;
                            if (slot<0 ? ShotPath.Crosses(obstacle,a,b) :
                                ShotPath.Crosses(obstacle,a,b,ref map.sightLines[slot].Blocker.Panel)) return Hit();
                            continue;
                        }
                        if (survey!=null && survey.Unpublished(wall.bag)) continue;
                        if (ShotPath.CrossesBag(map,wall.bag,a,b)) return Hit();
                        continue;
                    }
                    var room=map.Structures[wall.building];
                    if (room==from || room==into || room==tested.room) continue;
                    // Test the entire ray once, even when a breach spans several grid cells.
                    tested.room=room;
                    if (survey!=null)
                    {
                        if (ShotPath.Crosses(map,room,a,b,out survey.Wall)) return Hit(room);
                    }
                    else if (slot<0 ? ShotPath.Crosses(map,room,a,b) :
                        ShotPath.Crosses(map,room,a,b,ref map.sightLines[slot].Blocker.Panel)) return Hit(room);
                }
                return false;

                bool Hit(Structure building=null)
                {
                    survey?.Reject(building==null ? Look.Obstruction.Cover : Look.Obstruction.Building,building);
                    return true;
                }
            }
            internal void AddWall((int building,float top,int bag,TrenchBanks.Cut bank)[] wall)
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
                    if (Walls[i].bank!=cut || cut==null && (Walls[i].building!=(building?.Id ?? -1) || Walls[i].bag!=prop)) continue;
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
                Top=Mathf.Max(Ceiling,Mathf.Max(Obstacle,leaves));
                if (Walls!=null)
                    foreach (var wall in Walls) Top=Mathf.Max(Top,wall.top);
            }
        }
        // Only bridges raise the ceiling above the terrain. Keep those rows, read the rest from the bed.
        readonly float[][] deckTops;
        float Ceiling(int x,int z)
        {
            int i=z*Stride+x;
            float high=Mathf.Max(Mathf.Max(surface[i],surface[i+1]),Mathf.Max(surface[i+Stride],surface[i+Stride+1]));
            if (Layout.river!=null) high=Mathf.Max(high,WaterLevel);
            return Mathf.Max(deckTops[z]?[x] ?? 0,high+Spoil);
        }

        // Only walls and foliage need tiles. A level tile under one roof needs just one entry.
        readonly SightCell[][] sight;
        [LanLocal("Copy ownership only, sight is derived from the field")] bool[] sharedSight;
        static int LocalCell(SightCell[] cells,int x,int z) => cells.Length==1 ? 0 : (z&(TileSize-1))*TileSize+(x&(TileSize-1));
        SightCell ReadSight(int x,int z) => sight[Tile(x,z)] is { } cells ?
            cells[LocalCell(cells,x,z)] : new SightCell(Ceiling(x,z));
        readonly int[] sightEdits;
        int sightRevision=1,shellRevision=1;
        internal int SightRevision => sightRevision;
        // Track discoveries separately so unseen impacts cannot flush every eye.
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
                int left=x&~(TileSize-1), bottom=z&~(TileSize-1);
                for (int j=0;j<TileSize;j++)
                for (int i=0;i<TileSize;i++)
                    cells[j*TileSize+i]=new SightCell(Ceiling(left+i,bottom+j));
            }
            else if (cells.Length==1 || sharedSight!=null && sharedSight[tile])
            {
                if (sharedSight!=null) sharedSight[tile]=false;
                if (cells.Length==1)
                {
                    var first=cells[0];
                    cells=sight[tile]=new SightCell[TileSize*TileSize];
                    Array.Fill(cells,first);
                }
                else cells=sight[tile]=(SightCell[])cells.Clone();
                foreach (ref var entry in cells.AsSpan())
                    if (entry.Walls!=null) entry.Walls=entry.Walls.AsSpan().ToArray();
            }
            return ref cells[LocalCell(cells,x,z)];
        }
        const int RailScale=2;
        ushort[,] fences;
        // Index remaining scenery by cell so construction only scans nearby props.
        internal const int GrowthCell = 16;
        int GrowthColumns => Width/GrowthCell;
        // Flattened pieces stay listed: they still have to be cleared before anything is built on them.
        readonly List<(Vale.Prop prop,bool flat)>[] growth;
        readonly List<Scenery> scenery=new();
        readonly List<int>[] propCells;
        float propReach;
        readonly List<Structure>[] shotCells;
        readonly List<Structure> shotCandidates=new();
        (int x0,int z0,int x1,int z1,int count) shotBounds;
        int indexedStructures;
        float shotReach;
        internal readonly List<(Vale.Prop prop,int tick,int side,Vector2 direction,bool flat)> Cleared = new();
        // Each kind has numbered shapes. Art/ground.py plants the same two lists.
        static bool Grows(string model,string kind) => model.StartsWith(kind,StringComparison.Ordinal);
        internal static bool Tree(string model) => Grows(model,"Birch") || Grows(model,"Maple") || Grows(model,"Poplar") ||
            Grows(model,"Palm") || Grows(model,"Fir");
        internal static bool Shrub(string model) => Grows(model,"Sapling") || Grows(model,"Hawthorn") || Grows(model,"Hedge");

        // Half the length of scenery laid end to end along its own right.
        internal static float Reach(Vale.Prop prop) => prop.model=="SplitRail" ? 1.743f : Grows(prop.model,"Hedge") ? 2*prop.size : 0;
        readonly bool[][] cover;
        readonly byte[] roads, soft, paved;
        int Stride => Width+1;
        readonly float[] surface;
        // Above the highest corner plus maximum spoil a ray clears the whole cell.
        const float Spoil = .23f;
        const int TileShift=2, TileSize=1<<TileShift;
        const byte TrenchTile=1, CraterTile=2;
        readonly byte[] dugTiles;
        readonly float[] tileTops,blockTops;
        readonly int tileColumns;
        int Tile(int x,int z) => (z>>TileShift)*tileColumns+(x>>TileShift);

        // Ceilings include maximum spoil. Only scenery and walls change the tile bound.
        float RefreshTop(int x,int z,int tile)
        {
            float high=float.NegativeInfinity;
            if (sight[tile] is { } cells)
            {
                ref readonly var first=ref cells[0];
                bool uniform=cells.Length>1;
                foreach (ref readonly var cell in cells.AsSpan())
                {
                    high=Mathf.Max(high,cell.Top);
                    uniform=uniform && cell.Walls==first.Walls && cell.Ceiling==first.Ceiling &&
                        cell.Canopy==first.Canopy && cell.Silhouette==first.Silhouette && cell.Leaves==first.Leaves && cell.Top==first.Top;
                }
                if (uniform) sight[tile]=new[] { first };
            }
            else
            {
                for (int j=z;j<z+TileSize;++j)
                for (int i=x;i<x+TileSize;++i)
                    high=Mathf.Max(high,Ceiling(i,j));
            }
            return tileTops[tile]=high;
        }

        float TileTop(int x,int z)
        {
            int tile=Tile(x,z);
            float top=tileTops[tile];
            return top==float.PositiveInfinity ? RefreshTop(x,z,tile) : top;
        }

        float RefreshBlock(int x,int z)
        {
            float high=float.NegativeInfinity;
            for (int j=z;j<z+GrowthCell;j+=TileSize)
            for (int i=x;i<x+GrowthCell;i+=TileSize)
            {
                high=Mathf.Max(high,TileTop(i,j));
            }
            return blockTops[SightBlock(x,z)]=high;
        }

        // A half-metre sampling lattice is shared by the terrain mesh and the movement model.
        readonly float[][] brush;
        const int BrushShift=1, BrushScale=1<<BrushShift; // Trench samples per metre.
        readonly float[] uncut;
        bool hasExcavation;

        public Battlefield(Vale layout) : this(layout,null) {}

        // Take the planner's copy before the first private change, including reserving the supply lanes.
        // The planner keeps the original survey, while the view needs the goods in their settled places.
        [LanLocal("Survey after initial goods placement")] readonly Vale placed;
        internal Battlefield(Vale layout,out Battlefield survey,Battlefield start=null) :
            this(start?.placed ?? layout,start) => survey=new(layout,this);

#if UNITY_EDITOR
        // Checks can request a fresh survey long after a battle has begun.
        internal Battlefield Survey() => new(Layout);
#endif

        Battlefield(Vale layout,Battlefield source)
        {
            (Layout,Size)=(layout,layout.Size);
            if (source!=null)
                foreach (var span in source.Bridges)
                {
                    var copy=span.River==null ? new BridgeSpan(span.Id,span.Center,span.Axis,this,span,span.Road) :
                        new BridgeSpan(span.Id,span.River,span.A,span.B);
                    copy.Rails=span.Rails;
                    copy.Lanes.AddRange(span.Lanes);
                    Bridges.Add(copy);
                }
            Routes=new Routes(Size,source?.Routes,Bridges,out var wallCopies,this) { Houses=Structures, Residents=Residents };
            tileColumns=Width/TileSize;
            int tileCount=tileColumns*(Height/TileSize);
            sight=new SightCell[tileCount][];
            deckTops=source?.deckTops ?? new float[Height][];
            growth=new List<(Vale.Prop,bool)>[GrowthColumns*(Height/GrowthCell)];
            propCells=new List<int>[growth.Length];
            yardPieces=new List<YardPiece>[growth.Length];
            sightEdits=new int[growth.Length];
            shotCells=new List<Structure>[growth.Length];
            cover=new bool[Height*2][];
            surface=source?.surface ?? new float[Stride*(Height+1)];
            dugTiles=new byte[tileCount];
            tileTops=new float[tileCount];
            blockTops=new float[growth.Length];
            // Most half-metre rows never see a trench. Share an untouched row until the first cut.
            brush=new float[Height*BrushScale+1][];
            uncut=new float[Width*BrushScale+1];
            System.Array.Fill(brush,uncut);
            roads=source!=null ? source.roads : Cells(layout.roads);
            soft=source!=null ? source.soft : Cells(layout.soft);
            paved=source!=null ? source.paved : Cells(layout.paved);
            if (source!=null)
            {
                placed=source.Layout;
                FixedWorks=source.FixedWorks;
                aprons=source.aprons;
                districtStructures=source.districtStructures;
                foreach (var building in source.Structures) Structures.Add(building.CopyForSurvey(this));
                IndexShotCells();
                Courses=new(source.Courses);
                scenery.AddRange(source.scenery);
                propReach=source.propReach;
                fences=(ushort[,])source.fences?.Clone();
                for (int i=0;i<growth.Length;i++)
                {
                    if (source.growth[i] is {} plants) growth[i]=new(plants);
                    if (source.propCells[i] is {} props) propCells[i]=new(props);
                    // Opening a gap removes the exact span indexed on this map.
                    if (source.yardPieces[i] is {} pieces)
                        yardPieces[i]=pieces.ConvertAll(p=>new YardPiece(p.Yard,p.A,p.B,wallCopies[p.Span.Id]));
                }
                CopySight(source);
                return;
            }
            for (int i=0;i<surface.Length;i++) surface[i]=layout.levels[i]*.01f;
            if (layout.river!=null) RiverCrossings(layout.river);
            else BridgeCuts();
            Routes.SurveyRoads(roads,paved);
            if (layout.river!=null)
            {
                var kit=new Blockwork();
                foreach (var span in Bridges)
                {
                    span.Build(kit);
                    span.Rails=new CoverMesh(kit.Survey());
                    var turn=BattleMath.LookRotation(span.Axis.World(0));
                    AddCover(new Scenery(span.Rails,span.Center.World(span.River.height),turn,Vector3.one,CoverMaterial.Metal));
                }
            }
            // Movement reserves the whole apron. The force supplies the actual building.
            var yard=Blueprint.Of(Works.ForwardBase);
            for (int i=0;i<layout.Armies;i++)
            {
                var home=layout.homes[i];
                BlockRect(home,Force.Heading(Size,home),yard.Width,yard.Depth,footprint:true);
            }
            // The stacks stand in the southwest yard, whoever starts there.
            var stacks=layout.home;
            foreach (var home in layout.homes) if (home.x+home.y<stacks.x+stacks.y) stacks=home;
            // Keep the stores on the far side of the yard when the truck comes in from the west.
            bool across=new DeliverySchedule(stacks,Size).Direction.y==0;
            (string,Vector2,float,int) Stores(Vector2 offset,float yaw)
            {
                var mesh=Architecture.Cover("Stores");
                var mid=(mesh.Low+mesh.High).Ground()*.5f;
                var half=(mesh.High-mesh.Low).Ground()*.5f;
                var middle=Footprint.ToWorld(new(-mid.x,mid.y),offset,yaw);
                var axis=Footprint.ToWorld(Vector2.right,Vector2.zero,yaw);
                var move=yard.Clearance(Force.Heading(Size,stacks),middle,axis,half,Blueprint.Gap);
                return ("Stores",stacks+offset+move,yaw,1);
            }
            FixedWorks=new[]
            {
                Stores(new(3,across ? 7.6f : -7.6f),-19f),
                Stores(new(-8,2),71f),
                ("Relay",layout.relays[1],0f,0)
            };
            foreach (var (model,at,yaw,_) in FixedWorks)
            {
                if (!Size.Inside(at)) continue;
                bool stores=model=="Stores";
                var mesh=Architecture.Cover(model);
                var footprint=Print(mesh,at,yaw,1);
                BlockRect(footprint.Center,yaw,footprint.Half.x*2,footprint.Half.y*2,footprint:true);
                AddCover(new Scenery(mesh,at.World(Natural(at)),
                    BattleMath.Yaw(yaw),Vector3.one,stores ? CoverMaterial.Timber : CoverMaterial.Metal));
            }
            SiteRoutes(layout.relays[0],3.6f,false);
            SiteRoutes(layout.relays[2],3.6f,false);
            var enterable = new List<Vale.Prop>();
            foreach (var prop in layout.props)
            {
                if (Structure.Enterable(prop.model) && Size.Inside(prop.Point)) enterable.Add(prop);
                if (!Size.Inside(prop.Point)) continue;
                if (prop.radius<0 || prop.model is "Tuft" or "SplitRail" || Tree(prop.model) || Shrub(prop.model))
                {
                    if (Goods(prop)!=null) continue;
                    int cell = (int)prop.z/GrowthCell*GrowthColumns+(int)prop.x/GrowthCell;
                    (growth[cell] ??= new()).Add((prop,false));
                    MarkGrowth(prop,false);
                    continue;
                }
                var mesh=PlaceCover(prop);
                if (mesh?.WallPath is {Length:>1})
                {
                    BlockWall(prop,mesh);
                    continue;
                }
                bool house=Structure.Enterable(prop.model), rock=prop.model=="Stone";
                float radius=prop.radius>0 ? prop.radius : rock ? 1.7f*prop.size : .55f;
                float high=prop.radius>0 ? prop.radius>2 ? 4.6f : 1.15f : rock ? 1.9f*prop.size : 5.4f*prop.size;
                BlockSite(prop.Point,radius,high,mesh!=null || house,mesh==null && !house);
                // Nothing much fills the corners of the box round a boulder.
                if (mesh!=null) Routes.Stand(Print(mesh,prop.Point,prop.yaw,rock ? prop.size*.9f : prop.size));
            }
            var land=layout.Land;
            // The two search sites stand on the outer relays.
            Structures.Add(new Structure(0,"Farm",land.Farm,layout.relays[0],12,3.6f,Routes,land.Desert));
            Structures.Add(new Structure(1,"Mill",land.Mill,layout.relays[2],-34,3.6f,Routes,land.Desert));
            foreach (var prop in enterable)
            {
                Structures.Add(new Structure(Structures.Count,prop.model,null,
                    prop.Point,prop.yaw,prop.radius,Routes,land.Desert,prop.fallen));
            }
            // Keep survey order even for houses across the edge of the map.
            int firstHouse=Structures.Count;
            foreach (var house in layout.City()) Structures.Add(new Structure(Structures.Count,house,Size));
            districtStructures=Structures.Count;
            aprons=new Vector2[layout.Armies];

            // Routes and sight read the same plans. Each writes its own grid in survey order.
            void Streets()
            {
                for (int i=firstHouse;i<Structures.Count;i++) Structures[i].BlockFootprint(Routes,false);
                RaiseYards(BlockYard);
                for (int i=0;i<aprons.Length;i++)
                {
                    var home=layout.homes[i];
                    Routes.Nearest(home+(layout.Middle-home).normalized*8,Travel.Wheel,out aprons[i]);
                }
            }
            void Walls()
            {
                RaiseYards(CoverYard);
                foreach (var building in Structures) Silhouette(building);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            Streets();
            Walls();
#else
            System.Threading.Tasks.Parallel.Invoke(Streets,Walls);
#endif
            foreach (var building in Structures) building.SetDoor(Routes,Yard);
            IndexShotCells();
            // Choose doorsteps on the permanent ground first. A planner inherits the resulting survey.
            var lanes=new List<(DeliverySchedule freight,Routes.Strip apron)>();
            var walks=new List<Routes.Strip>();
            if (source==null)
                foreach (var home in layout.homes)
                {
                    var lane=new DeliverySchedule(home,Size);
                    lanes.Add((lane,Production.Apron(home,Size,lane.Direction)));
                    // The flank camps don't lie exactly opposite each other. Both halves of the map keep the same ground clear.
                    foreach (var town in layout.towns)
                    {
                        walks.Add(StraightIn(town.point,home));
                        walks.Add(StraightIn(town.point,Size.Mirror(home)));
                    }
                }
            for (int i=0;i<layout.props.Length;i++)
            {
                var prop=layout.props[i];
                if (Goods(prop) is not { } mesh || !Size.Inside(prop.Point)) continue;
                if (source==null && !RoomForGoods(prop,mesh,lanes,walks))
                {
                    if (Layout==layout) Layout=layout.CopyProps();
                    Layout.props[i]=prop=MoveGoods(prop,mesh,lanes,walks);
                }
                (growth[ShotRow(prop.z)*GrowthColumns+ShotColumn(prop.x)]??=new()).Add((prop,false));
                MarkGrowth(prop,false);
            }
            Array.Fill(tileTops,float.PositiveInfinity);
            void SurveyBlocks(int row)
            {
                for (int x=0;x<Width;x+=GrowthCell) RefreshBlock(x,row*GrowthCell);
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            for (int row=0;row<Height/GrowthCell;row++) SurveyBlocks(row);
#else
            System.Threading.Tasks.Parallel.For(0,Height/GrowthCell,SurveyBlocks);
#endif
            // Split the ground into pieces now, not in the first tick that asks.
            Routes.Prepare();
        }

        internal Laws.Ground Grade(int x,int z)
        {
            int i=z*Stride+x;
            var at=new Vector2(x+.5f,z+.5f);
            // Bilinear gradient at the centre of a metre of ground. Use the deck, not the stream bed.
            float dx=(surface[i+1]-surface[i]+surface[i+Stride+1]-surface[i+Stride])*.5f;
            float dz=(surface[i+Stride]-surface[i]+surface[i+Stride+1]-surface[i+1])*.5f;
            if (DeckAt(at) is {} deck)
            {
                dx=deck.Height(at+Vector2.right)-deck.Height(at);
                dz=deck.Height(at+Vector2.up)-deck.Height(at);
            }
            return new Laws.Ground(dx,dz,Laws.SoilAt(this,at),Snow(at));
        }

        void CopySight(Battlefield source)
        {
            sightRevision=source.sightRevision;
            shellRevision=source.shellRevision;
            source.sightEdits.CopyTo(sightEdits,0);
            source.tileTops.CopyTo(tileTops,0);
            source.blockTops.CopyTo(blockTops,0);
            // Wall indices resolve against each field's own buildings. Only edited tiles diverge.
            source.sight.CopyTo(sight,0);
            source.sharedSight??=new bool[sight.Length];
            sharedSight=new bool[sight.Length];
            for (int i=0;i<sight.Length;i++)
                sharedSight[i]=source.sharedSight[i]=sight[i]!=null;
        }

        // The same removable dressings include grass cards, flat litter and solid cargo.
        // Only rigid pieces have a surveyed mesh. Apply the step height after instance scaling.
        internal static CoverMesh Goods(Vale.Prop prop,bool anySize=false) =>
            prop.radius<0 && !string.IsNullOrEmpty(prop.variety) && Architecture.Cover(prop) is { } mesh &&
            (anySize || mesh.High.y*prop.size>Laws.RubbleStep) ? mesh : null;

        internal static Routes.Strip GoodsPrint(Vale.Prop prop,CoverMesh mesh) =>
            Print(mesh,prop.Point,prop.yaw,prop.size,goods:true);

        // The straight way out of the middle of a town towards a camp, as far as nothing solid stands in it. The shapes decide,
        // since a middle on the border of four cells counts to another one when the map is turned half round.
        Routes.Strip StraightIn(Vector2 town,Vector2 camp)
        {
            var way=(camp-town).normalized;
            var body=new Vector2(.5f,Skirmish.BodyGap*.5f);
            int open=0;
            while (open<Town.SearchRadius && !Routes.Hits(town+way*(open+.5f),way,body)) ++open;
            return new(town,town+way*open,Skirmish.ProneRear);
        }

        bool RoomForGoods(Vale.Prop prop,CoverMesh mesh,List<(DeliverySchedule freight,Routes.Strip apron)> lanes,List<Routes.Strip> walks)
        {
            var box=GoodsPrint(prop,mesh);
            if (!Size.Inside(box.Center,box.Radius+Routes.WheelRoom) || Routes.Hits(box.Center,box.Axis,box.Half)) return false;
            foreach (var (freight,apron) in lanes)
                if (apron.Touches(box) || freight.Reserved(box.Center,box.Axis,box.Half)) return false;
            foreach (var walk in walks) if (walk.Touches(box)) return false;
            var reach=box.Extent+Vector2.one*Routes.WheelRoom;
            foreach (var house in ShotCandidates(box.Center-reach,box.Center+reach))
            {
                if ((house.Door-box.Center).sqrMagnitude<144 && (house.Threshold.Touches(box) ||
                    box.Away(house.Door)<Routes.WheelRoom*Routes.WheelRoom)) return false;
                if (!house.Contains(box.Center,box.Radius+Skirmish.ProneRear)) continue;
                var axis=house.ToWorld(Vector2.right)-house.Center;
                if (house.City==null)
                {
                    if (BlocksTurn(new(house.Center,axis,house.Half))) return false;
                }
                else foreach (var part in house.City.Parts)
                    if (BlocksTurn(new(house.ToWorld(part.center),axis,part.size*.5f))) return false;
            }
            return Routes.RoomForGoods(box,this);

            bool BlocksTurn(Routes.Strip wall)
            {
                // Compare in survey millimetres so a half turn cannot open a gap.
                // Allow a man's width at a flush stack, his prone reach in a passage.
                float gap=box.Gap(wall.Center,wall.Axis,wall.Half);
                int room=Millimetres(Millimetres(gap)<Millimetres(Skirmish.BodyGap) ? Skirmish.BodyGap : Skirmish.ProneRear);
                for (int i=0;i<4;i++) if (Millimetres(Mathf.Sqrt(box.Away(wall.Corner(i))))<room) return true;
                return false;

                static int Millimetres(float metres) => Mathf.RoundToInt(metres*1000);
            }
        }

        Vale.Prop MoveGoods(Vale.Prop prop,CoverMesh mesh,List<(DeliverySchedule freight,Routes.Strip apron)> lanes,List<Routes.Strip> walks)
        {
            var start=prop.Point;
            // Search the same corners first when the yard is turned half round.
            int ahead=Size.Ahead(start);
            for (int r=1;r<Mathf.Max(Width,Height);r++)
            for (int n=-r;n<r;n++)
            for (int side=0;side<4;side++)
            {
                var offset=side switch { 0=>new Vector2(n,-r),1=>new Vector2(r,n),2=>new Vector2(-n,r),_=>new Vector2(-r,-n) };
                var at=start+offset*ahead;
                if (!Routes.Free(at,Travel.Foot) || OnRoad(at) || InRiver(at)) continue;
                prop.x=at.x;
                prop.z=at.y;
                if (RoomForGoods(prop,mesh,lanes,walks)) return prop;
            }
            throw new InvalidOperationException("No free ground for "+prop.variety);
        }

        const int RailSteps=7;
        static Vector2 RailStep(Vale.Prop prop) => (BattleMath.Yaw(prop.yaw)*Vector3.right).Ground()*(Reach(prop)/RailSteps);

        static Routes.Strip RailPrint(Vale.Prop prop)
        {
            var end=RailStep(prop)*(RailSteps+.4f);
            return new(prop.Point-end,prop.Point+end,.1f,fragile:true);
        }

        void MarkGrowth(Vale.Prop prop,bool remove)
        {
            var at=prop.Point;
            if (Tree(prop.model))
            {
                Routes.Scenery(at,1.1f,Travel.Foot,remove);
                Routes.Stand(new(at,Vector2.right,Vector2.one*.5f),remove);
                if (remove) Fell(prop);
                else if (PlaceCover(prop)==null) MarkCanopy(prop);
            }
            else if (Goods(prop) is { } mesh)
            {
                Routes.Stand(GoodsPrint(prop,mesh),remove);
                if (remove) RemoveCover(mesh,at);
                else PlaceCover(prop,mesh);
            }
            else if (Leafy(prop.model)) MarkLeaves(prop,remove);
            else if (prop.model=="SplitRail")
            {
                fences??=new ushort[Width*RailScale,Height*RailScale];
                var step=RailStep(prop);
                var end=step*RailSteps;
                Routes.Stand(RailPrint(prop),remove);
                if (remove) Routes.OpenWall(at-end,at+end,growth:true);
                else Routes.Wall(at-end,at+end,.99f*prop.size,.21f*prop.size,CoverMaterial.Timber,growth:true);
                for (int n=-RailSteps;n<=RailSteps;n++)
                {
                    var p=at+step*n;
                    if (!Size.Inside(p)) continue;
                    ref ushort count=ref RailCell(p);
                    count=checked((ushort)(count+(remove ? -1 : 1)));
                }
            }
        }

        // How high each shape grows its leaves and how far they stand out from its stems, as Art/autumn.py scrub() draws them
        // at full size. The last hedge shape is the ragged end of a row, which slopes down towards its gateway.
        static readonly float[] hedgeTops={1.78f,1.67f,1.94f,1.62f,1.72f}, hawthornTops={1.6f,2.18f,1.32f,1.92f};
        const float HedgeHalfWidth=.85f, HawthornRadius=1.05f, EndSlope=.38f;
        static bool Leafy(string model) => Grows(model,"Hawthorn") || Grows(model,"Hedge");

        // Every metre of ground whose middle lies under the leaves.
        void MarkLeaves(Vale.Prop prop,bool remove)
        {
            bool hedge=Grows(prop.model,"Hedge"), end=prop.model=="HedgeEnd";
            var tops=hedge ? hedgeTops : hawthornTops;
            float top=tops[end ? tops.Length-1 : prop.model[^1]-'0']*prop.size, spread=(hedge ? HedgeHalfWidth : HawthornRadius)*prop.size;
            var axis=(BattleMath.Yaw(prop.yaw)*Vector3.right).Ground();
            float run=Reach(prop), span=run+spread;
            for (int z=Mathf.Max(0,(int)(prop.z-span));z<=Mathf.Min(Height-1,(int)(prop.z+span));z++)
            for (int x=Mathf.Max(0,(int)(prop.x-span));x<=Mathf.Min(Width-1,(int)(prop.x+span));x++)
            {
                var middle=new Vector2(x+.5f,z+.5f);
                var from=middle-prop.Point;
                float along=Mathf.Clamp(Vector2.Dot(from,axis),-run,run);
                // The smallest bush still stands on its own metre.
                if ((from-axis*along).sqrMagnitude>spread*spread && (x!=(int)prop.x || z!=(int)prop.z)) continue;
                float high=end && along>0 ? top*(1-EndSlope*along/prop.size) : top;
                ref var cell=ref EditSight(z*Width+x);
                cell.Leaves=remove ? float.NegativeInfinity : Mathf.Max(cell.Leaves,Natural(middle)+high);
            }
            if (!remove) return;
            // Its neighbours in the row keep the ground they share.
            const float Near=12;
            for (int z=Mathf.Max(0,(int)(prop.z-Near)/GrowthCell);z<=Mathf.Min(growth.Length/GrowthColumns-1,(int)(prop.z+Near)/GrowthCell);z++)
            for (int x=Mathf.Max(0,(int)(prop.x-Near)/GrowthCell);x<=Mathf.Min(GrowthColumns-1,(int)(prop.x+Near)/GrowthCell);x++)
            {
                if (growth[z*GrowthColumns+x] is not { } list) continue;
                foreach (var (other,flat) in list)
                    if (!flat && Leafy(other.model) && (other.model!=prop.model || other.Point!=prop.Point) &&
                        (other.Point-prop.Point).sqrMagnitude<=Near*Near) MarkLeaves(other,false);
            }
        }

        void MarkCanopy(Vale.Prop prop)
        {
            int x=(int)prop.x,z=(int)prop.z;
            ref var cell=ref EditSight(z*Width+x);
            cell.Canopy=Mathf.Max(cell.Canopy,Natural(prop.Point)+5.4f*prop.size);
        }

        // Clear the match copy on actual work. Previews and the shared survey stay intact.
        internal void ClearGrowth(Assignment job,int tick)
        {
            if (job.Building!=null && !job.Hardening) return;
            float edge=job.Line ? job.Plan.Width*.5f : 0;
            bool pad=job.Plan.Pad;
            float range=(pad ? Landing.Reach : job.Line ? job.Length+edge : job.Plan.Radius)+4;
            var focus=job.Focus;
            felled.Clear();
            walls.ClearSpills(job,edge);
            int x0=Mathf.Max(0,(int)((job.Start.x-range)/GrowthCell)), x1=Mathf.Min(GrowthColumns-1,(int)((job.Start.x+range)/GrowthCell));
            int z0=Mathf.Max(0,(int)((job.Start.y-range)/GrowthCell)), z1=Mathf.Min(growth.Length/GrowthColumns-1,(int)((job.Start.y+range)/GrowthCell));
            for (int cz=z0;cz<=z1;cz++)
            for (int cx=x0;cx<=x1;cx++)
            {
                var list=growth[cz*GrowthColumns+cx];
                if (list==null) continue;
                for (int i=list.Count-1;i>=0;i--)
                {
                    var prop=list[i].prop;
                    if ((prop.Point-job.Start).sqrMagnitude>range*range) continue;
                    float padding=Tree(prop.model) ? 1.55f : Shrub(prop.model) ? .9f :
                        prop.Crop ? .78f : .42f;
                    var (at,half)=Run(prop);
                    if (Goods(prop) is { } mesh)
                    {
                        var box=GoodsPrint(prop,mesh);
                        at=box.Center;
                        padding=box.Radius;
                    }
                    bool Remove(Vector2 p) => pad ? Vector2.Distance(p,job.Start)<=Landing.PadRadius+padding ||
                        Landing.InBay(p,job.Start,job.Yaw,padding) : job.Away(p)<=edge+padding;
                    bool hit=Remove(at);
                    for (int n=-7;n<=7 && !hit && half!=default;n++) hit=Remove(at+half*(n/7f));
                    if (hit) ClearPiece(list,i,tick,job.Side,focus);
                }
            }
            // Refresh only the one-metre cells where a canopy changed.
            foreach (var tree in felled)
            {
                int x=(int)tree.x, z=(int)tree.z;
                EditSight(z*Width+x).Canopy=float.NegativeInfinity;
                foreach (var (prop,_) in growth[z/GrowthCell*GrowthColumns+x/GrowthCell])
                    if ((int)prop.x==x && (int)prop.z==z && Tree(prop.model) && Architecture.Cover(prop)==null) MarkCanopy(prop);
            }
        }
        void ClearPiece(List<(Vale.Prop prop,bool flat)> list,int i,int tick,int side,Vector2 focus)
        {
            var (prop,flat)=list[i];
            if (!flat) MarkGrowth(prop,true);
            Cleared.Add((prop,tick,side,Topple(prop,prop.Point-focus),false));
            list[i]=list[^1];
            list.RemoveAt(list.Count-1);
        }

        readonly List<Vale.Prop> felled = new List<Vale.Prop>();

        // The stretch of a piece that a vehicle can roll flat: its middle, and half its length along it.
        internal static (Vector2 at,Vector2 half) Run(Vale.Prop prop)
        {
            if (Architecture.Cover(prop) is not { Broken:{ } } wall)
                return (prop.Point,(BattleMath.Yaw(prop.yaw)*Vector3.right).Ground()*Reach(prop));
            var (a,b)=(OnWall(prop,wall.LowRun.a),OnWall(prop,wall.LowRun.b));
            return ((a+b)*.5f,(b-a)*.5f);
        }

        // Fences, hedges and walls go over across their run. Anything else falls the way it is pushed.
        static Vector2 Topple(Vale.Prop prop,Vector2 push)
        {
            var half=Run(prop).half;
            if (half==default) return push.sqrMagnitude<.001f ? Vector2.right : push.normalized;
            var across=Vector2.Perpendicular(half).normalized;
            return Vector2.Dot(across,push)<0 ? -across : across;
        }

        internal static bool Flattens(Vale.Prop prop) =>
            prop.model=="SplitRail" || Shrub(prop.model) || Goods(prop)!=null || Architecture.Cover(prop)?.Broken!=null;

        // Flatten once per match. Side zero reports debris to everyone.
        internal bool Flatten(Vale.Prop prop,Vector2 travel,int side,int tick)
        {
            if (!Flattens(prop)) return false;
            ref var list=ref growth[(int)prop.z/GrowthCell*GrowthColumns+(int)prop.x/GrowthCell];
            if (Architecture.Cover(prop) is { Broken:{ } stub } whole)
            {
                if (!RemoveCover(whole,prop.Point)) return false;
                BlockWall(prop,whole,remove:true);
                BlockWall(prop,PlaceCover(prop,stub));
                (list??=new()).Add((prop,true));
            }
            else
            {
                int i=list?.FindIndex(g=>!g.flat && g.prop.Point==prop.Point && g.prop.model==prop.model) ?? -1;
                if (i<0) return false;
                MarkGrowth(prop,true);
                list[i]=(prop,true);
            }
            Cleared.Add((prop,tick,side,Topple(prop,travel),true));
            return true;
        }

        internal void Crush(Vector2 at,Vector2 facing,Vector2 half,Vector2 travel,int tick,bool goodsOnly=false)
        {
            CrushYards(at,facing,half,travel,tick);
            float reach=half.magnitude+4;
            for (int z=ShotRow(at.y-reach);z<=ShotRow(at.y+reach);z++)
            for (int x=ShotColumn(at.x-reach);x<=ShotColumn(at.x+reach);x++)
            {
                var list=growth[z*GrowthColumns+x];
                if (list==null) continue;
                for (int i=0;i<list.Count;i++)
                {
                    var (prop,flat)=list[i];
                    if (flat || (prop.Point-at).sqrMagnitude>reach*reach) continue;
                    if (prop.model=="SplitRail" ? RailPrint(prop).Touches(at,facing,half) :
                        Goods(prop) is { } mesh && GoodsPrint(prop,mesh).Touches(at,facing,half)) Flatten(prop,travel,0,tick);
                }
            }
            if (goodsOnly) return;
            foreach (var prop in Layout.props)
            {
                if ((prop.Point-at).sqrMagnitude>reach*reach || Goods(prop)!=null || !Flattens(prop)) continue;
                var (middle,run)=Run(prop);
                bool under=false;
                for (int n=-4;n<=4 && !under;n++) under=Landing.Hull(middle+run*(n/4f),at,facing,half,.3f);
                if (under) Flatten(prop,travel,0,tick);
            }
            for (int i=Defences.Count-1;i>=0;i--)
            {
                var (type,a,b,_)=Defences[i];
                if (type!=Works.Sandbags) continue;
                int steps=Mathf.CeilToInt((b-a).magnitude*2);
                for (int n=0;n<=steps;n++)
                {
                    var p=Vector2.Lerp(a,b,n/(float)Mathf.Max(1,steps));
                    if (!Landing.Hull(p,at,facing,half,.3f)) continue;
                    FlattenWall(i,p,half.y,travel);
                    break;
                }
            }
        }

        public Structure StructureAt(Vector2 p, float margin = .4f)
        {
            // A city has thousands of houses, so only those of the cells around are asked. Where two overlap the older one counts.
            if (indexedStructures!=Structures.Count) IndexShotCells();
            float reach=shotReach+1.5f*margin;
            Structure found=null;
            int right=ShotColumn(p.x+reach), top=ShotRow(p.y+reach);
            for (int z=ShotRow(p.y-reach);z<=top;z++)
            for (int x=ShotColumn(p.x-reach);x<=right;x++)
                if (shotCells[z*GrowthColumns+x] is { } rooms)
                    foreach (var b in rooms)
                        if ((found==null || b.Id<found.Id) && b.Contains(p,margin)) found=b;
            return found;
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
                (Site,Mesh,Material)=(site,mesh,material);
                (origin,Center)=(at,at.Ground());
                // Art coordinates mirror X. Steel defences also pitch and stretch along the road.
                var right=turn*Vector3.left;
                var up=turn*Vector3.up;
                var forward=turn*Vector3.forward;
                (x,y,z)=(right/scale.x,up/scale.y,forward/scale.z);
                var r=Vector3.Scale(Vector3.Max(-mesh.Low,mesh.High),scale);
                var half=Vector3.Max(right,-right)*r.x+Vector3.Max(up,-up)*r.y+Vector3.Max(forward,-forward)*r.z;
                Extent=half.Ground()+Vector2.one*.002f;
                Radius=Extent.magnitude;
                Top=at.y+half.y+.002f;
            }
            // What of it stands between the axles and the roof. A lamp's arm hangs clear above.
            internal (Routes.Strip print,float foot,float top) Block
            {
                get
                {
                    var (side,ahead)=(x.Ground(),z.Ground());
                    var middle=Mesh.Base.center;
                    side/=side.sqrMagnitude;
                    ahead/=ahead.sqrMagnitude;
                    return (new(Center+side*middle.x+ahead*middle.y,side.normalized,
                        .5f*new Vector2(Mesh.Base.width*side.magnitude,Mesh.Base.height*ahead.magnitude)),origin.y,Top);
                }
            }
            internal Vector3 Local(Vector3 p) => Direction(p-origin);
            internal Vector3 Direction(Vector3 v) => new(Vector3.Dot(x,v),Vector3.Dot(y,v),Vector3.Dot(z,v));
            internal Vector3 Normal(Vector3 n) => (x*n.x+y*n.y+z*n.z).normalized;
        }

        // The ground a model takes up between a vehicle's wheels and its roof.
        static Routes.Strip Print(CoverMesh mesh,Vector2 at,float yaw,float size,bool goods=false)
        {
            var turn=BattleMath.Yaw(yaw);
            Vector2 right=(turn*Vector3.left).Ground(), ahead=(turn*Vector3.forward).Ground();
            var footprint=goods ? mesh.BaseAt(size) : mesh.Base;
            var middle=footprint.center*size;
            return new(at+right*middle.x+ahead*middle.y,right,footprint.size*(.5f*size),goods:goods);
        }

        internal static Vector2 OnWall(Vale.Prop prop,Vector2 v) =>
            Footprint.ToWorld(new Vector2(-v.x,v.y)*prop.size,prop.Point,prop.yaw);

        // Wall slots let infantry hug either face and round the end of the return.
        void BlockWall(Vale.Prop prop,CoverMesh mesh,bool remove=false)
        {
            foreach (var (from,to,height,width) in mesh.WallSections)
            {
                var (a,b)=(OnWall(prop,from),OnWall(prop,to));
                if (remove) Routes.OpenWall(a,b);
                else Routes.Wall(a,b,height*prop.size,width*prop.size,CoverMaterial.Stone);
            }
            for (int i=1;i<mesh.WallPath.Length;i++)
                Routes.Stand(new(OnWall(prop,mesh.WallPath[i-1]),OnWall(prop,mesh.WallPath[i]),.42f),remove);
        }

        CoverMesh PlaceCover(Vale.Prop prop,CoverMesh mesh=null)
        {
            if (prop.size<=0 || (mesh??=Architecture.Cover(prop))==null) return null;
            float ground=prop.model is "Stone" or "Tuft" || Tree(prop.model) ? RootHeight(prop.Point) : Natural(prop.Point);
            var material=prop.model=="Cistern" || prop.variety is "Granary" or "StreetLamp" or "BusShelter"
                or "Saloon" or "PanelVan" or "PowerPole" or "PowerPoleTransformer" or "Generator" ? CoverMaterial.Metal :
                Tree(prop.model) || prop.model=="Stores" || prop.variety is "RugStall" or "SpiceStall"
                    or "ProduceStall" or "ClothStall" or "Handcart" or "FruitUmbrella" ?
                CoverMaterial.Timber : CoverMaterial.Stone;
            AddCover(new Scenery(mesh,prop.Point.World(ground),BattleMath.Yaw(prop.yaw),Vector3.one*prop.size,material));
            return mesh;
        }

        internal void AddService(Site site,Faction faction,bool main=false)
        {
            AddHub(new TrenchHub(site.Plan,site.Position,site.Yaw,site.Side,site,main:main));
            site.CoverIndex=scenery.Count;
            AddCover(ServiceShape(site,faction));
            if (site.Plan.Pad) AddCover(BayShape(site,false));
        }

        internal void RemoveHub(Structure gun,Site site)
        {
            int i=TrenchHubs.FindIndex(h=>gun!=null ? h.Entrance==gun : h.site==site);
            if (i<0) return;
            var hub=TrenchHubs[i];
            TrenchHubs.RemoveAt(i);
            Banks?.Disconnect(hub);
        }

        internal void RemoveService(Site site)
        {
            BlockRect(site.SupplyPoint,site.Yaw,site.SupplyPlan.Width,site.SupplyPlan.Depth,footprint:true,remove:true);
            var shape=scenery[site.CoverIndex];
            RemoveCover(shape.Mesh,shape.Center);
            site.CoverIndex=-1;
            ShellChanged();
        }

        // Level yards at their highest point and bank the low side. Guns rest at centre height.
        internal float PadHeight(Blueprint plan,Vector2 at,float yaw) => PadHeight(plan,at,yaw,out _);

        internal float PadHeight(Blueprint plan,Vector2 at,float yaw,out float cubicMetres)
        {
            cubicMetres=0;
            float top=Natural(at);
            if (plan==null || plan.Line || plan.Garrison) return top;
            var size=plan.ModelSize;
            int across=Mathf.CeilToInt(size.x), along=Mathf.CeilToInt(size.y);
            double sum=0;
            for (int j=0;j<=along;j++)
            for (int i=0;i<=across;i++)
            {
                float height=Natural(Footprint.ToWorld(new Vector2(size.x*((float)i/across-.5f),
                    size.y*((float)j/along-.5f)),at,yaw));
                top=Mathf.Max(top,height);
                if (plan.Pad)
                    sum+=height*(i==0 || i==across ? .5 : 1)*(j==0 || j==along ? .5 : 1);
            }
            if (plan.Pad)
                cubicMetres=size.x*size.y*(Landing.PadBed+Mathf.Max(0,top-(float)(sum/(across*along))));
            return top;
        }

        internal Scenery ServiceCover(Site site,Faction faction) =>
            site.CoverIndex>=0 ? scenery[site.CoverIndex] : ServiceShape(site,faction);

        internal Scenery ServiceShape(Site site,Faction faction)
        {
            var plan=site.Plan;
            // The attached command roof is procedural. Baked services identify each face.
            var material=faction==Faction.Union ? CoverMaterial.Metal : CoverMaterial.Fabric;
            var shape=plan.Pad ? PadSurface : Architecture.ServiceCover(Blueprint.ModelFor(plan.Model,faction),faction);
            return new Scenery(shape,site.Position.World(PadHeight(plan,site.Position,site.Yaw)),
                BattleMath.Yaw(site.Yaw),Vector3.one,material,site);
        }

        // The bay is the second cover mesh of the same site, with the same owner and damage.
        internal Scenery ReportedBay(Site site,bool ruined) =>
            site.CoverIndex>=0 && ruined==site.Broken ? scenery[site.CoverIndex+1] : BayShape(site,ruined);

        Scenery BayShape(Site site,bool ruined)
        {
            var bay=Blueprint.PadBay;
            var at=Landing.Bay(site.Position,site.Yaw);
            return new Scenery(Architecture.Cover(ruined ? bay.Model+"Fallen" : bay.Model),
                at.World(PadHeight(bay,at,site.Yaw)),BattleMath.Yaw(site.Yaw),Vector3.one,CoverMaterial.Metal,site);
        }

        // Bombs have broken the pad, or it lies whole again.
        internal void RefreshBay(Site site)
        {
            if (site.CoverIndex>=0) ReplaceCover(site.CoverIndex+1,BayShape(site,site.Broken));
        }

        void ReplaceCover(int id,in Scenery shape)
        {
            CoverCells(scenery[id],id,false);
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

        // The walls, wagons, trunks and camp buildings round a light that stand in its way.
        internal void Standing(Vector2 at,float reach,List<(Routes.Strip print,float foot,float top)> found)
        {
            float wide=reach+propReach;
            for (int z=ShotRow(at.y-wide);z<=ShotRow(at.y+wide);z++)
            for (int x=ShotColumn(at.x-wide);x<=ShotColumn(at.x+wide);x++)
            {
                if (propCells[z*GrowthColumns+x] is not { } ids) continue;
                foreach (int id in ids)
                    if ((scenery[id].Center-at).sqrMagnitude<Laws.Square(reach+scenery[id].Radius)) found.Add(scenery[id].Block);
            }
            foreach (var (type,a,b,_) in Defences)
            {
                if (!Solid(type) || a==b || DistanceToLine(at,a,b)>reach) continue;
                var middle=.5f*(a+b);
                float foot=Natural(middle);
                found.Add((new(middle,(b-a).normalized,new Vector2(.5f*(b-a).magnitude,WallHalfWidth(type))),foot,foot+WallHeight(type)));
            }
        }

        void Fell(Vale.Prop prop)
        {
            var mesh=Architecture.Cover(prop);
            if (mesh==null) { felled.Add(prop); return; }
            RemoveCover(mesh,prop.Point);
        }

        bool RemoveCover(CoverMesh mesh,Vector2 at)
        {
            var ids=propCells[SightBlock((int)at.x,(int)at.y)];
            if (ids==null) return false;
            for (int i=ids.Count-1;i>=0;i--)
            {
                var shape=scenery[ids[i]];
                if (shape.Mesh!=mesh || shape.Center!=at) continue;
                CoverCells(shape,ids[i],false);
                ids.RemoveAt(i);
                return true;
            }
            return false;
        }

        void CoverCells(in Scenery shape,int id,bool add)
        {
            var low=shape.Center-shape.Extent;
            var high=shape.Center+shape.Extent;
            var wall=add ? new[]{(-1,shape.Top,~id,(TrenchBanks.Cut)null)} : null;
            for (int z=Mathf.Max(0,(int)low.y);z<=high.y && z<Height;z++)
            for (int x=Mathf.Max(0,(int)low.x);x<=high.x && x<Width;x++)
            {
                ref var cell=ref EditSight(z*Width+x);
                if (add) cell.AddWall(wall);
                else cell.RefreshWall(null,false,~id);
            }
        }

        // Horizontal travel is monotone. Widen the strip for props rooted outside it.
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
                        if (near.sqrMagnitude<=shape.Radius*shape.Radius && shot.Trace(shape,from,to) && shot.Stopped) return;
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

        // Round out across cell boundaries including the full pose margin.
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

        void IndexCourses(float[] boxes) => IndexCourses(Courses,boxes);
        internal static void IndexCourses(Dictionary<float[],ShotPath.Course[]> index,float[] boxes)
        {
            if (boxes.Length<=6 || index.ContainsKey(boxes)) return;
            var groups=new List<ShotPath.Course>();
            for (int i=0;i<boxes.Length;)
            {
                var group=new ShotPath.Course(boxes,i);
                groups.Add(group);
                i=group.End;
            }
            // Small sets stay flat. Larger sets share a stackless tree per immutable model array.
            if (groups.Count<4)
            {
                index.Add(boxes,groups.Count*6<boxes.Length ? groups.ToArray() : null);
                return;
            }
            var nodes=new ShotPath.Course[groups.Count*2-1];
            Write(0,0,groups.Count);
            index.Add(boxes,nodes);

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
            if (b.Ring || b.SightMap==this && !enlarged) return;
            if (enlarged) shotReach=Mathf.Max(shotReach,Mathf.Sqrt(ShotPath.PoseRadiusSquared(b))+.01f);
            b.SightMap=this;
            b.Foundation=Natural(b.Center);
            if (b.City==null && b.Shell is { } shell)
            {
                IndexCourses(shell.intact);
                IndexCourses(shell.damaged);
                IndexCourses(shell.rooms);
                IndexCourses(shell.bags);
                IndexCourses(shell.boards);
                b.Furnish(Structures);
                IndexCourses(b.Furniture);
            }
            if (b.City==null && b.Fallen!=null) IndexCourses(b.Fallen);
            var wall=new[]{(building:b.Id,top:b.Foundation+b.Height+.01f,bag:-1,bank:(TrenchBanks.Cut)null)};
            foreach (var point in b.FootprintCells(ShotPath.ShellMargin(b)))
            {
                if (!Size.Inside(point)) continue;
                ref var cell=ref EditSight((int)point.y*Width+(int)point.x);
                if (enlarged && cell.Walls!=null)
                {
                    // Replace the pit's entry without duplicating it in overlapping cells.
                    int i=0;
                    while (i<cell.Walls.Length && cell.Walls[i].building!=b.Id) i++;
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

        readonly HashSet<int> bankCells=new();
        readonly List<int> nextBankCells=new(8);

        internal void SetBank(TrenchBanks.Cut cut,List<TrenchBanks.Sack> bags)
        {
            if (cut.Unchanged(bags)) return;
            ++BankRevision;
            bankCells.Clear();
            nextBankCells.Clear();
            cut.Bags.Clear();
            cut.Bags.AddRange(bags);
            float top=float.NegativeInfinity;
            foreach (var bag in bags)
            {
                top=Mathf.Max(top,bag.At.y+bag.Rise+Mathf.Abs(bag.Tilt));
                var (low,high)=WallBounds(bag.At.Ground(),bag.Along,bag.Half,bag.Width);
                for (int z=Mathf.Max(0,Mathf.FloorToInt(low.y));z<=high.y && z<Height;z++)
                for (int x=Mathf.Max(0,Mathf.FloorToInt(low.x));x<=high.x && x<Width;x++)
                {
                    int index=z*Width+x;
                    if (bankCells.Add(index)) nextBankCells.Add(index);
                }
            }
            if (nextBankCells.Count!=0)
            {
                cut.Wall??=new (int,float,int,TrenchBanks.Cut)[1];
                cut.Wall[0]=(-1,top+.001f,-1,cut);
            }
            // Only new cells need another entry. Keep the survey's first-touch order.
            foreach (int index in cut.Cells) EditSight(index).RefreshWall(cut,bankCells.Remove(index));
            cut.Cells.Clear();
            cut.Cells.AddRange(nextBankCells);
            if (bankCells.Count==0) return;
            foreach (int index in cut.Cells)
                if (bankCells.Contains(index)) EditSight(index).AddWall(cut.Wall);
        }

        public void Rubble(Structure b) => Silhouette(b,b.Walled);

        internal bool Buried(Vector2 at)
        {
            foreach (var b in ShotCandidates(at,at)) if (b.Rubble && b.Buries(at)) return true;
            return false;
        }

        internal void ReleaseFootprint(Structure b)
        {
            b.BlockFootprint(Routes,true);
            if (b.Id<districtStructures && b.Radius>0 && b.City==null) SiteRoutes(b.Center,b.Radius,true);
            else if (b.BuiltBy!=0 && b.HasFixedGun)
                BlockRect(b.Center,b.Yaw,b.Row.Width-.5f,b.Row.Depth-.5f,footprint:true,remove:true,outline:false);
        }

        internal void ClearRubble(Structure b)
        {
            // Take the goods buried in the heap with it. Otherwise the view clears a yard
            // where the routes and incoming fire still meet an invisible obstacle.
            float reach=b.Half.magnitude+b.Spill;
            for (int z=ShotRow(b.Center.y-reach);z<=ShotRow(b.Center.y+reach);z++)
            for (int x=ShotColumn(b.Center.x-reach);x<=ShotColumn(b.Center.x+reach);x++)
            {
                if (growth[z*GrowthColumns+x] is not { } list) continue;
                for (int i=list.Count-1;i>=0;i--)
                    if (Goods(list[i].prop)!=null && b.HeapUnder(list[i].prop.Point,float.MaxValue)>Laws.RubbleStep)
                        ClearPiece(list,i,Routes.Game?.Ticks ?? 0,0,b.Center);
            }
            // Keep the id for old orders, reports and the district roster.
            ReleaseFootprint(b);
            if (!b.Ring)
                foreach (var p in b.FootprintCells(ShotPath.ShellMargin(b)))
                    if (Size.Inside(p)) EditSight((int)p.y*Width+(int)p.x).RefreshWall(null,false,-1,b);
            b.Cleared=true;
            b.Alter();
            ShellChanged();
        }

        void SiteRoutes(Vector2 center,float radius,bool remove) =>
            Routes.Block(center,radius+.55f,Travel.Foot,remove);

        public void BlockSite(Vector2 center, float radius, float high = 3.3f, bool footprint=false, bool outline=true)
        {
            SiteRoutes(center,radius,false);
            if (outline) Routes.Stand(new(center,Vector2.right,Vector2.one*(.9f*radius)));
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

            // Only the view needs a reason for a failed ray. Keep it off the simulation's sight lines.
            internal (Look.Obstruction reason,Structure building) LastBlock;
            // What stopped the last ray: the metre, one past its index, and the piece of wall if it was one.
            // The next ray looks there first.
            internal int Blocker;
            internal ShotPath.Solid Wall;
            internal Leafage Leaves;
            internal bool Reject(Look.Obstruction reason,Structure building=null)
            {
                LastBlock=(reason,building);
                return false;
            }

            internal bool Refresh(IReadOnlyList<Force> forces,int side)
            {
                BeginScan();
                int total=0,hidden=0,building=0;
                for (int i=0;i<forces.Count;i++)
                {
                    var foe=forces[i];
                    if (map.Layout.Alliance(foe.Side)==map.Layout.Alliance(side)) continue;
                    total+=foe.Sites.Count;
                    foreach (var site in foe.Sites)
                        if (!site.SeenBy(side) && site.Host==null) ++hidden;
                    foreach (var job in foe.Works)
                        if (Solid(job.Type) && job.Laid>0) ++building;
                }
                bool changed=building!=walls;
                walls=building;
                if (forces==armies && viewer==side && sites==total && missing==hidden) return changed;
                (armies,viewer)=(forces,side);
                Holes=map.KnownCraters(side);
                (sites,missing)=(total,hidden);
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
                    entry=(index,scan,Unpublished(map.Sandbags[index].At));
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
                    if (armies[army].Side==viewer || !Solid(job.Type)) continue;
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
        public void BlockRect(Vector2 center,float yaw,float width,float depth,bool footprint=false,bool remove=false,bool outline=true)
        {
            float top = Natural(center)+3.3f;
            if (outline) Routes.Stand(new(center,Footprint.ToWorld(Vector2.right,center,yaw)-center,new Vector2(width,depth)*.5f),remove);
            for (float z = -depth*.5f; z <= depth*.5f+.01f; z += .7f)
            for (float x = -width*.5f; x <= width*.5f+.01f; x += .7f)
            {
                var p = Footprint.ToWorld(new Vector2(x,z),center,yaw);
                if (!Size.Inside(p)) continue;
                int index=(int)p.y*Width+(int)p.x;
                Routes.Block(p,.75f,Travel.Foot,remove);
                if (footprint) continue;
                ref var cell=ref EditSight(index);
                cell.Silhouette=Mathf.Max(cell.Silhouette,top);
            }
        }

        public bool Rail(Vector2 p) => Size.Inside(p) && RailInside(p);
        ref ushort RailCell(Vector2 p) => ref fences[(int)(p.x*RailScale),(int)(p.y*RailScale)];
        bool RailInside(Vector2 p) => fences!=null && RailCell(p)!=0;

        public bool CrossesRail(Vector2 p,Vector2 travel)
        {
            if (fences==null) return false;
            const int steps=5;
            if (Rail(p)) return true;
            for (int i=1;i<=steps;i++)
                if (Rail(p+travel*(i*(1f/steps)))) return true;
            return false;
        }

        public bool AtEdge(Vector2 p) => Sheltered(p) || NearBarrier(p);

        // One bit for each metre of ground.
        byte[] Cells(string packed)
        {
            if (string.IsNullOrEmpty(packed)) return null;
            var cells=Convert.FromBase64String(packed);
            if (cells.Length!=(Width*Height+7)/8) throw new ArgumentException("Survey mask does not match the battlefield");
            return cells;
        }

        bool Marked(byte[] cells,Vector2 p)
        {
            if (cells==null || !Size.Inside(p)) return false;
            int cell=(int)p.y*Width+(int)p.x;
            return (cells[cell>>3] & (1<<(cell&7)))!=0;
        }

        /// Loose sand on Red Salt, worked fields at Foundry.
        internal bool Soft(Vector2 p) => Marked(soft,p);

        /// Asphalt, flags and cast yards. Red Salt has none: its roads are beaten earth.
        internal bool Paved(Vector2 p) => Marked(paved,p);

        internal bool Snow(Vector2 at) => Layout.Land.Celsius<0 && !Surfaced(at);
        internal bool Surfaced(Vector2 p) => Bridge(p) || Paved(p) || OnRoad(p);

        internal bool OnRoad(Vector2 p)
        {
            if (roads==null || !Size.Inside(p)) return false;
            if (Routes.Crossing(p) is { } span && span.Contains(p,span.HalfWidth)) return span.Open;
            return Marked(roads,p);
        }

        internal bool NearBarrier(Vector2 p)
        {
            // The margin covers all eight probes, even at the map corners.
            if (!Size.Inside(p,1.4f)) return false;
            const float rail=.85f, wall=1.24f;
            if (fences!=null && (RailInside(p+Vector2.right*rail) || RailInside(p-Vector2.right*rail) ||
                RailInside(p+Vector2.up*rail) || RailInside(p-Vector2.up*rail))) return true;
            if (Routes.ClearStrideArea(p)) return false;
            return !Routes.FreeInside(p+Vector2.right*wall,Travel.Foot) ||
                   !Routes.FreeInside(p-Vector2.right*wall,Travel.Foot) ||
                   !Routes.FreeInside(p+Vector2.up*wall,Travel.Foot) ||
                   !Routes.FreeInside(p-Vector2.up*wall,Travel.Foot);
        }

        // Live slots also reserve space, so cancellations leave no stale claims.
        const float SlotGap=1.4f;
        internal const float SlotGapSquared=SlotGap*SlotGap;
        internal bool StepClear(Person walker,Vector2 at,bool reserved=false) =>
            !FindSlots(walker,at,Skirmish.BodyGapSquared,reserved,null);

        internal bool RoomFor(Person walker, Vector2 point,bool reserved=false,bool ownOnly=false) =>
            !FindSlots(walker,point,SlotGapSquared,reserved,null,ownOnly);

        // Survey occupants, reservations and casualties once for nearby candidates.
        readonly List<Vector2> claims=new(32);
        readonly List<Person> fallen=new(16);
        internal void Survey(Person walker,Vector2 at,float reach)
        {
            fallen.Clear();
            FindSlots(walker,at,reach*reach,true,claims,fallen:fallen);
        }

        internal bool Vacant(Vector2 at,float gapSquared)
        {
            foreach (var claim in claims) if ((claim-at).sqrMagnitude<gapSquared) return false;
            foreach (var man in fallen) if (man.LiesOn(at)) return false;
            return true;
        }

        // A single position can stop at the first conflict. A refuge search needs all nearby slots.
        bool FindSlots(Person walker,Vector2 point,float rangeSquared,bool reserved,List<Vector2> slots,bool ownOnly=false,List<Person> fallen=null)
        {
            slots?.Clear();
            foreach (var team in Residents)
            {
                if (team.Safe) continue;
                if (fallen!=null)
                    foreach (var man in team.People)
                    {
                        const float body=Skirmish.ProneRear+Skirmish.BodyGap;
                        if (!man.Mobile && (man.Position-point).sqrMagnitude<2*(rangeSquared+body*body)) fallen.Add(man);
                    }
                if (team.Wiped || ownOnly && team.Hostile(walker.Team)) continue;
                foreach (var other in team.People)
                {
                    if (other==walker || other.Inside || other.Aboard || other.Health==Condition.Dead) continue;
                    // Riders sharing a line reserve its foot together until they touch down.
                    if (other.Descent is { OffRoof:false } && other.Carrier==walker?.Carrier) continue;
                    bool walking=other.Walking;
                    if ((!reserved || !walking) && (other.Position-point).sqrMagnitude<rangeSquared)
                    {
                        if (slots==null) return true;
                        slots.Add(other.Position);
                    }
                    // Only our own orders reserve space. An opponent can occupy a spot on arrival.
                    if (walking && !team.Hostile(walker.Team) && (other.Destination-point).sqrMagnitude<rangeSquared)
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

        // Cache only terrain rejections. A one-based cell key tells apart the fields that share a place (256 m apart).
        const int RefugeSide=256; // Wider than any search, so that one doesn't overwrite what it has just learned.
        internal const int RefugeReach=12; // Fire avoidance and a moving column’s short diversion.
        readonly int[] rejectedRefuges=new int[RefugeSide*RefugeSide];
        ((int,int,int),int) refugeRevision;

        // Only foot obstacles, excavation and rail removal invalidate the terrain test.
        internal (int routes,int cuts,int cleared) RefugeTerrain =>
            (Routes.RevisionOf(Travel.Foot),Cuts.Count,Cleared.Count);

        internal bool RefugeChanged(Vector2 at,(int routes,int cuts,int cleared) since,int side,int surveyed)
        {
            var now=RefugeTerrain;
            if (since.routes!=now.routes || since.cleared!=now.cleared) return true;
            // Only a new floor within reach can change a failed search.
            for (int i=since.cuts;i<now.cuts;i++)
            {
                var (a,b,_)=Cuts[i];
                if (DistanceToLine(at,a,b)<=Skirmish.LocalReach+TrenchFloorRadius) return true;
            }
            var holes=KnownCraters(side).Holes;
            for (int i=surveyed;i<holes.Count;i++)
                if (Vector2.Distance(at,holes[i].At)<=Skirmish.LocalReach+holes[i].Radius) return true;
            return false;
        }

        // Rebuilt with the fire step. Each opening adds its share of the skin limit outside its wall.
        [LanLocal("Rebuilt from the hashed fires, openings and tick at each siege step.")]
        internal readonly List<(Structure house,Vector3 mouth,Vector2 facing,float now,float full)> HotWindows=new();
        internal bool HotAhead(Vector2 from,Vector2 to,out Vector2 at)
        {
            at=default;
            if (HotWindows.Count==0) return false;
            var end=Vector2.MoveTowards(from,to,RefugeReach);
            foreach (var window in HotWindows)
            {
                var mouth=window.mouth.Ground();
                if ((from-mouth).sqrMagnitude>4*RefugeReach*RefugeReach) continue;
                at=NearestOnLine(mouth,from,end);
                if (TooHot(at,cell:true)) return !TooHot(from);
            }
            return false;
        }

        internal bool TooHot(Vector2 at,bool settling=false,int knownTo=0,bool cell=false)
        {
            if (HotWindows.Count==0) return false;
            // Only test sight for a proposed spot that heat would actually rule out.
            if (knownTo!=0 && !TooHot(at,settling,cell:cell)) return false;
            float chest=GroundHeight(at)+Skirmish.BodyHeight(this,at,true,Stance.Stand);
            float exposure=0;
            for (int i=0;i<HotWindows.Count;i++)
            {
                var (house,mouth,facing,now,full)=HotWindows[i];
                var delta=at-mouth.Ground();
                if (Vector2.Dot(delta,facing)<0) continue;
                // A shortcut can clip a corner of a metre cell without touching its centre.
                if (cell)
                {
                    delta.x=Mathf.MoveTowards(delta.x,0,.5f);
                    delta.y=Mathf.MoveTowards(delta.y,0,.5f);
                }
                if (knownTo!=0 && !Known(i,house,mouth,facing)) continue;
                // Leave when the heat reaches him. Settle only where the same openings can finish flaring up safely.
                float rangeSquared=settling ? full : now;
                if (rangeSquared<=0) continue;
                float rise=mouth.y-chest;
                float squared=delta.sqrMagnitude+rise*rise;
                if (squared<rangeSquared) return true;
                exposure+=rangeSquared/squared;
                if (exposure>1) return true;
            }
            return false;

            bool Known(int i,Structure house,Vector3 mouth,Vector2 facing)
            {
                if (searching && heatSeen[i] is bool known) return known;
                bool seen=house.Side==knownTo && house.Inside>0 || Routes.Game.SeenBlast(mouth+facing.World(0)*.24f,knownTo);
                if (searching) heatSeen[i]=seen;
                return seen;
            }
        }

        // Nobody moves while a side looks for cover, so it looks at each burning window once.
        [LanLocal("Lives for one search")] bool searching;
        [LanLocal("Lives for one search")] bool?[] heatSeen=System.Array.Empty<bool?>();

        internal bool RefugeGround(Vector2 p,out bool shelter,out bool floor,int side=0)
        {
            if (!CoverGround(p,out shelter,out floor,side)) return false;
            if (!TooHot(p,true,side)) return true;
            shelter=floor=false;
            return false;
        }

        bool CoverGround(Vector2 p,out bool shelter,out bool floor,int side)
        {
            shelter=floor=false;
            if (!Routes.Free(p,Travel.Foot) || RailInside(p)) return false;
            shelter=ShelteredInside(p,out floor,out float cut,KnownCraters(side));
            return shelter ? floor || cut<=TrenchBank : NearBarrier(p);
        }

        // Search rings for a runner or gather the frontage for a formation. Retest occupancy and fire.
        readonly List<(Vector2 at,bool sheltered)> refuges=new();
        internal void CoverPlaces(Vector2 at,int side,Vector2? threat,int reach,
            List<(Vector2 at,bool sheltered)> places,int ring=-1,float rangeSquared=float.PositiveInfinity)
        {
            var revision=(RefugeTerrain,Craters.Holes.Count);
            if (revision!=refugeRevision)
            {
                Array.Clear(rejectedRefuges,0,rejectedRefuges.Length);
                refugeRevision=revision;
            }
            places.Clear();
            if (heatSeen.Length<HotWindows.Count) heatSeen=new bool?[2*HotWindows.Count];
            Array.Clear(heatSeen,0,HotWindows.Count);
            searching=true;
            void Gap(Vector2 from,Vector2 axis)
            {
                var p=from+axis*.5f;
                if ((p-at).sqrMagnitude<=reach*reach && CutWeight(from+axis)>=TrenchFloor &&
                    RefugeGround(p,out _,out bool floor,side) && floor) places.Add((p,true));
            }

            int last=ring<0 ? reach+1 : ring;
            for (int r=Mathf.Max(0,ring);r<=last;r++)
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
                int radius=p==center ? reach : reach+1;
                bool near=(p-at).sqrMagnitude<=radius*radius;
                // A trench gap half a metre nearer may still be in range.
                if (near && threat.HasValue && (p-threat.Value).sqrMagnitude>rangeSquared) near=false;
                if (!near && CutWeight(p)<TrenchFloor) continue;
                if (!CoverGround(p,out bool shelter,out bool floor,side))
                {
                    // Wall slots depend on the walker, crater surveys on the side.
                    if (!Routes.ByWall(center) && !Craters.Shelters(p)) rejected=cell;
                    continue;
                }
                if (near && !TooHot(p,true,ring<0 ? side : 0) && (floor || !threat.HasValue || Person.Screens(this,p,threat.Value,side)))
                    places.Add((p,shelter));
                // A half-metre step fits between claims on a trench floor.
                if (!floor) continue;
                Gap(p,Vector2.right);
                Gap(p,Vector2.up);
            }
            searching=false;
        }

        // How wide the street is there: the shortest line across the place from one house to another, or 0 in open country.
        internal float StreetWidth(Vector2 at)
        {
            const float step=1;
            float best=float.PositiveInfinity;
            for (int k=0;k<8;k++)
            {
                var way=Person.Rotate(Vector2.right,k*22.5f);
                float width=0;
                foreach (int side in stackalloc[]{ -1,1 })
                {
                    float far=step;
                    while (far<=Town.SearchRadius && StructureAt(at+way*(side*far)) is not { Collapsed:false }) far+=step;
                    width+=far<=Town.SearchRadius ? far : float.PositiveInfinity;
                }
                best=Mathf.Min(best,width);
            }
            return best<=Town.SearchRadius ? best : 0;
        }

        // The nearest cover to a place, against a threat from there.
        internal Vector2? CoverBy(Vector2 at,int side,Vector2 threat,Predicate<Vector2> open)
        {
            Vector2? result=null;
            float best=float.PositiveInfinity;
            CoverPlaces(at,side,threat,RefugeReach,refuges);
            foreach (var (p,_) in refuges)
            {
                float cost=(p-at).sqrMagnitude;
                if (cost>=best || !open(p)) continue;
                (best,result)=(cost,p);
            }
            return result;
        }

        internal Vector2 Refuge(Person walker,int tick,out List<Vector2> detour,bool pickup=false,Sighting? view=null,
            (Vector2 at,float height)? above=null,(Vector2 At,float Eye)? gun=null,KnownFire others=null)
        {
            detour=null;
            var at=walker.Position;
            var aircraft=above ?? (pickup || view.HasValue || walker.AirThreat(tick) is not Sighting gunship ? null :
                (gunship.Position,gunship.FlightHeight));
            bool local=pickup || view.HasValue || walker.Duty==Duty.Waiting || walker.Duty is Duty.Resting or Duty.SeekingShelter && !walker.MarchPaused;
            float near=view is Sighting far ? Skirmish.WatchReach(walker.Team,walker.Place,far) : Skirmish.LocalReach;
            int reach=local ? Mathf.CeilToInt(near) : RefugeReach;
            // A casualty may still need moving even when the helper himself is screened.
            bool stayClose=!pickup && walker.UnderFire(tick) && !TooHot(at) && RefugeGround(at,out _,out bool onFloor,walker.Team.Side) &&
                walker.CoveredHere(this,at,tick,onFloor);
            var result=at;
            var bend=at;
            float best=float.PositiveInfinity, indirect=float.PositiveInfinity;
            bool gathered=false;
            // The wall slot can be one cell beyond the first sheltered approach.
            int wallReach=reach+1;
            // On the way somewhere, ground given up has to be crossed again under the same fire.
            bool onward=!local && walker.OnMarch && walker.Team.Accepted.Purpose!=MovePurpose.Withdraw;
            float left=onward ? (walker.Goal-at).magnitude : 0;
            float Way(Vector2 p,float squared)
            {
                if (!onward) return squared;
                float travel=Mathf.Sqrt(squared)+Mathf.Max(0,(walker.Goal-p).magnitude-left);
                return travel*travel;
            }

            // A scout drone doesn't stay where it was heard. The metres he could run while it flies its loop count by the share of
            // the sky a place leaves open.
            float lingers=2*Mathf.PI/VehicleLibrary.DroneOrbitRate*walker.EscapePace(tick);

            void Offer(Vector2 p,float cost,bool shelter)
            {
                if (stayClose && (p-at).sqrMagnitude>36 || TooHot(p,true)) return;
                if (local && !gun.HasValue && ((walker.Place-p).sqrMagnitude>near*near ||
                    Routes.Game?.KeepsBlock(walker.Place,p,walker)==false)) return;
                bool direct=Routes.OpenSegment(at,p,Travel.Foot);
                if (!direct && (!shelter && !aircraft.HasValue || cost>=indirect)) return;
                if (view is Sighting seen && !walker.CanSeeFrom(this,p,seen,tick)) return;
                // A casualty is brought out of sight of the gun on him, whether his helper has noticed it or not.
                if (gun is { } on && walker.SeenFrom(on,p)) return;
                // Nobody leaves a wall that hides him from one gun to hide from another behind one that doesn't.
                if (others?.Reaches(p) is { } other && !walker.SeenFrom(other,at)) return;
                if (aircraft is { } air && !Person.BelowAircraft(this,p,air.at,air.height)) return;
                if (above.HasValue && (cost=Laws.Square(Mathf.Sqrt(cost)+OpenSky(p)*lingers))>=(direct ? best : indirect)) return;
                if (!gathered)
                {
                    // Round outwards for the broad phase. The next walker can reserve a new slot this tick.
                    float radius=wallReach+SlotGap;
                    FindSlots(walker,at,radius*radius,false,refugeSlots);
                    gathered=true;
                }
                foreach (var slot in refugeSlots)
                    if ((slot-p).sqrMagnitude<SlotGapSquared) return;
                if (direct) { best=cost; result=p; }
                else { indirect=cost; bend=p; }
            }

            // Jambs can fall between grid centres. Offer the screened face first.
            if (walker.UnderFire(tick) && OnRoad(at) && !walker.InTrench)
                foreach (var house in ShotCandidates(at-Vector2.one*reach,at+Vector2.one*reach))
                {
                    if (!house.CanAdapt ||
                        (house.Door-at).sqrMagnitude>(reach+2)*(reach+2)) continue;
                    var jamb=Vector2.Perpendicular((house.Door-house.Doorway).normalized)*(house.DoorHalfWidth+.55f);
                    for (int side=-1;side<=1;side+=2)
                    {
                        var p=house.Door+jamb*side;
                        float squared=(p-at).sqrMagnitude, cost=Way(p,squared);
                        if (squared>=.25f && squared<=reach*reach && cost<best && RefugeGround(p,out bool sheltered,out bool floor,walker.Team.Side) &&
                            (gun.HasValue || walker.CoveredHere(this,p,tick,floor))) Offer(p,cost,sheltered);
                    }
                }

            float rangeSquared=view.HasValue ? walker.RangeSquared : float.PositiveInfinity;
            for (int r=0;r<=wallReach && (r-1)*(r-1)<best;r++)
            {
                CoverPlaces(at,walker.Team.Side,aircraft.HasValue ? null : gun?.At ?? view?.Position ?? walker.Alarm(tick),reach,refuges,r,rangeSquared);
                foreach (var (p,shelter) in refuges)
                {
                    float cost=(p-at).sqrMagnitude;
                    if (cost<.25f || cost>=best || (cost=Way(p,cost))>=best) continue;
                    // A trench or a crater is worth two metres more travel.
                    if (!shelter && !aircraft.HasValue)
                    {
                        float travel=Mathf.Sqrt(cost)+2;
                        cost=travel*travel;
                    }
                    if (cost<best) Offer(p,cost,shelter);
                }
            }
            if (indirect<best && Routes.Spare && Routes.TryFootDetour(at,bend,shelterPath))
            {
                float length=Routes.WalkLength(at,shelterPath);
                if (length<=(stayClose ? 6 : reach+2) && length*length<best)
                {
                    detour=shelterPath;
                    return bend;
                }
            }
            // A clear stretch of open ground beats staying under burning windows, or behind a wall that hides the enemy.
            if (result==at && (view.HasValue ? !walker.UnderFire(tick) : TooHot(at)))
                return Shelter(at,available:p=>(view is not Sighting seen ||
                    Skirmish.NearPlace(walker.Team.Destination,p) && Routes.Game?.KeepsBlock(walker.Team.Destination,p,walker)!=false &&
                    walker.CanSeeFrom(this,p,seen,tick)) && RoomFor(walker,p,reserved:true),open:true);
            return result;
        }

        // From how many of eight sides a scout drone halfway up the sky sees him crouch there.
        float OpenSky(Vector2 at)
        {
            const int sides=8;
            int open=0;
            for (int i=0;i<sides;i++)
                if (!Person.BelowAircraft(this,at,at+Person.Rotate(Vector2.right,i*360f/sides)*VehicleLibrary.DroneHeight,VehicleLibrary.DroneHeight)) ++open;
            return open/(float)sides;
        }

        // Find a reachable edge on the current ground, including unfinished works.
        public Vector2 Shelter(Vector2 at, int preference = 0, Predicate<Vector2> available=null,bool open=false)
        {
            float best = 13*13;
            var result = at;
            var offset=available==null ? new Vector2(BattleMath.Sin(preference*2.4f),BattleMath.Cos(preference*2.4f))*.91f : Vector2.zero;
            for (int j=-12; j<=12; ++j)
            for (int i=-12; i<=12; ++i)
            {
                var p=Routes.WallSlot(new Vector2((int)at.x+i+.5f,(int)at.y+j+.5f),at);
                float d = (p-at-offset).sqrMagnitude;
                if (d >= best || !Routes.Free(p, Travel.Foot) || RailInside(p) || !open && !AtEdge(p) || TooHot(p,true)) continue;
                if (!Routes.OpenSegment(at,p,Travel.Foot) || available!=null && !available(p)) continue;
                (best,result)=(d,p);
            }
            return result;
        }

        internal void AddSmoke(Vector3 origin,int tick,int side=0,int smokeTube=0) =>
            Smoke.Add(new SmokeCloud(origin,tick,side,tick,smokeTube));

        // Dust follows FieldEffects.Fall. A wider short cloud and a lingering core both scale with building size.
        internal void RaiseDust(Structure house,int tick)
        {
            float side=house.Bulk, pace=Mathf.Sqrt(side)*Production.TicksPerSecond;
            var (rolls,hangs)=DustStands(house);
            var foot=house.Center.World(house.Foundation);
            const int breaks=12;
            Smoke.Add(new SmokeCloud(foot,tick+breaks,1.6f*side,Mathf.RoundToInt(rolls*pace)));
            Smoke.Add(new SmokeCloud(foot,tick+breaks,.9f*side,Mathf.RoundToInt(hangs*pace)));
        }

        // For how many seconds a common house's dust rolls and hangs, for each root of its size.
        static (float rolls,float hangs) DustStands(Structure house) => house.Tower ? (1.9f,2.6f) : (1.5f,2.4f);

        // After so many seconds one sees through it again.
        internal static float DustHides(Structure house) => DustStands(house).hangs*Mathf.Sqrt(house.Bulk);

        // The smoke over a burning house is torn off when it falls.
        internal void CutSoot(Structure house,int tick)
        {
            const int torn=5*Production.TicksPerSecond;
            int from=tick+torn-SmokeCloud.Lifetime;
            for (int i=0;i<Smoke.Count;i++)
            {
                var cloud=Smoke[i];
                if (cloud.Side==0 && cloud.Tick>from && house.Contains(cloud.Origin.Ground(),.8f))
                    Smoke[i]=new SmokeCloud(cloud.Origin,from,0,tick);
            }
        }

        internal void AdvanceSmoke(int tick)
        {
            for (int i=Smoke.Count-1;i>=0;--i)
            {
                var cloud=Smoke[i];
                if (cloud.Gone(tick)) Smoke.RemoveAt(i);
                else Smoke[i]=cloud.At(tick);
            }
        }

        // Room floors stay level across a slope. Callers supply the floor and storey.
        internal float SightBase(Vector2 point,Structure room,SurveyMask survey=null)
        {
            if (room!=null)
            {
                if (room.FixedDeck) return Natural(room.Center);
                if (room.Ring) return ImpactFloor(point);
            }
            return BedHeight(point,survey?.Holes ?? Craters);
        }

        // Trace from the lower end so terrain and haze agree on the return view.
        internal static bool ReverseSight(Vector2 a,float start,Vector2 b,float end) =>
            start>end || start==end && (a.x>b.x || a.x==b.x && a.y>b.y);

        // Live sight sees haze. Static planning uses ClearView.
        internal bool ClearSight(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from=null,Structure into=null,
            SurveyMask survey=null,bool smoke=true,float reach=0,bool search=false,bool eyeAtB=false)
        {
            if (survey==null)
            {
                SightHint blocker=default;
                return CachedView(a,aHeight,b,bHeight,from,into,false,0,0,ref blocker,smoke && Smoke.Count!=0,reach,eyeAtB);
            }
            // Whoever asks here may want the reason, and that is the first thing on the way, not a remembered one. A search
            // through thousands of places only wants to know whether, and the same wall hides most of them.
            survey.LastBlock=(Look.Obstruction.Ground,null);
            if (!search) survey.Blocker=0;
            if (!Size.Inside(a) || !Size.Inside(b)) return false;
            float start=SightBase(a,from,survey)+aHeight, end=SightBase(b,into,survey)+bHeight;
            if (!SurveyGeometry(a,start,b,end,survey,from,into)) return false;
            if (!ThroughLeaves(survey.Leaves,eyeAtB,(a-b).sqrMagnitude,ref reach)) return survey.Reject(Look.Obstruction.Cover);
            return !smoke || Smoke.Count==0 || ClearSmoke(a.World(start),b.World(end),reach:reach) ||
                survey.Reject(Look.Obstruction.Smoke);
        }

        internal bool SurveyGeometry(Vector2 a,float start,Vector2 b,float end,SurveyMask survey,
            Structure from=null,Structure into=null)
        {
            // The barrel of a vehicle at the edge of the land reaches out over it.
            if (!Size.Inside(a)) a=Size.Clamp(a);
            if (!Size.Inside(b)) b=Size.Clamp(b);
            if (survey!=null) survey.Leaves=default;
            return ClearCells(a,start,b,end,from,into,survey:survey);
        }

        // Hands on a job need no view through the dust of a fall, so field work asks without it.
        internal bool ClearSmoke(Vector3 eye,Vector3 point,bool dust=true,float reach=0)
        {
            if (Smoke.Count==0) return true;
            // Pad for rounding at a grazing endpoint. Only a nearby cloud needs a 3D ray.
            var pad=Vector2.one*.01f;
            var a=eye.Ground();
            var b=point.Ground();
            var low=Vector2.Min(a,b)-pad;
            var high=Vector2.Max(a,b)+pad;
            Vector3 dir=default;
            float length=0,depth=0;
            foreach (var cloud in Smoke)
            {
                if (!cloud.InBounds(low,high) || cloud.Dust && !dust) continue;
                if (length==0)
                {
                    if (ReverseSight(a,eye.y,b,point.y)) (eye,point)=(point,eye);
                    var line=point-eye;
                    length=line.magnitude;
                    if (length==0) return true;
                    dir=line/length;
                }
                depth+=cloud.Depth(eye,dir,length);
                if (depth>=Laws.Opaque) return false;
            }
            return depth==0 || Laws.ThroughSmoke(depth,(a-b).sqrMagnitude,reach);
        }

        static bool AtWindow(Structure building,Vector2 p) => building!=null && building.Contains(p,.8f);

        const float SightDensity=1.5f;
        // Cache two exact terrain rays per bucket. Facing, range and posture stay live.
        internal struct SightHint
        {
            public int Cell,Panel;
        }
        // Metres of leaves a look crosses, and those of them within LeafReach of either end.
        internal struct Leafage
        {
            public float All,NearA,NearB;
        }
        // Whoever is at a hedge looks through its gaps. Its drawn leaves are 1.7 m deep.
        const float LeafReach=2;

        // What is left of the eye's reach behind the leaves on its way. A look asked without one is about walls and ground.
        internal static bool ThroughLeaves(in Leafage met,bool fromB,float squared,ref float reach)
        {
            float metres=met.All-(fromB ? met.NearB : met.NearA);
            if (metres<=0 || reach<=0) return true;
            reach*=Laws.LeafShare(metres);
            return squared<=reach*reach;
        }

        // The same as a number, for how long the search for him takes.
        internal float LeafShare(Vector2 eye,float eyeHeight,Vector2 point,float height)
        {
            SightHint blocker=default;
            TraceSight(eye,SightBase(eye,null)+eyeHeight,point,SightBase(point,null)+height,null,null,ref blocker);
            var met=sightLines[ProbeSlot].Leaves;
            return Laws.LeafShare(met.All-met.NearA);
        }

        struct SightLine
        {
            public int Revision;
            public SightHint Blocker;
            [LanLocal("Part of the cached trace")] public Leafage Leaves;
            public Vector2 A, B;
            public float HeightA, HeightB, BaseA, BaseB;
            public bool Sampled, Clear;
            public Structure From, Into;
        }
        // Moving pairs retest a blocker outside both stationary slots.
        const int SightBits=12, SightBuckets=1<<SightBits, ProbeSlot=SightBuckets*2;
        readonly SightLine[] sightLines=new SightLine[ProbeSlot+1];
        readonly byte[] recentSight=new byte[SightBuckets];
        internal int SightTraces { get; private set; }

        bool SightCurrent(ref SightLine line)
        {
            if (line.Revision==sightRevision) return true;
            if (!Size.Inside(line.A) || !Size.Inside(line.B) ||
                !SightHolds(Vector2.Min(line.A,line.B),Vector2.Max(line.A,line.B),line.Revision)) return false;
            line.Revision=sightRevision;
            return true;
        }

        // Include both endpoints because digging can change their elevation.
        internal bool SightHolds(Vector2 low,Vector2 high,int since)
        {
            if (since<shellRevision || since>sightRevision) return false;
            int columns=GrowthColumns, x0=Mathf.Max(0,(int)low.x/GrowthCell), x1=Mathf.Min(columns-1,(int)high.x/GrowthCell);
            int z0=Mathf.Max(0,(int)low.y/GrowthCell), z1=Mathf.Min((Height-1)/GrowthCell,(int)high.y/GrowthCell);
            for (int row=z0*columns;row<=z1*columns;row+=columns)
            for (int i=row+x0;i<=row+x1;i++)
                if (sightEdits[i]>since) return false;
            return true;
        }

        // Ground observers reuse sampled elevations. Smoke stays live.
        internal bool ClearGroundSight(Vector2 a,float aHeight,float aBase,Vector2 b,float bHeight,float bBase)
        {
            SightHint blocker=default;
            return ClearGroundSight(a,aHeight,aBase,b,bHeight,bBase,ref blocker);
        }

        internal bool ClearGroundSight(Vector2 a,float aHeight,float aBase,Vector2 b,float bHeight,float bBase,
            ref SightHint blocker,bool moving=false,float reach=0)
        {
            // Retest moving pairs without evicting stationary rays.
            if (!moving || blocker.Cell==0)
                return CachedView(a,aHeight,b,bHeight,null,null,true,aBase,bBase,ref blocker,Smoke.Count!=0,reach);
            float start=aBase+aHeight,end=bBase+bHeight;
            return TraceSight(a,start,b,end,null,null,ref blocker) &&
                ThroughLeaves(sightLines[ProbeSlot].Leaves,false,(a-b).sqrMagnitude,ref reach) &&
                (Smoke.Count==0 || ClearSmoke(a.World(start),b.World(end),reach:reach));
        }

        bool TraceSight(Vector2 a,float start,Vector2 b,float end,Structure from,Structure into,ref SightHint blocker)
        {
            ++SightTraces;
            sightLines[ProbeSlot].Blocker=blocker;
            sightLines[ProbeSlot].Leaves=default;
            bool clear=ClearViewAt(a,start,b,end,SightDensity,from,into,ProbeSlot);
            blocker=sightLines[ProbeSlot].Blocker;
            return clear;
        }

        static bool ClipCell(Vector2 a,double dx,double dz,int x,int z,out double enter,out double leave)
        {
            static bool ClipAxis(double start,double delta,int cell,ref double low,ref double high)
            {
                if (delta==0) return cell==(int)start;
                low=Math.Max(low,((delta>0 ? cell : cell+1)-start)/delta);
                high=Math.Min(high,((delta>0 ? cell+1 : cell)-start)/delta);
                return true;
            }
            (enter,leave)=(0,1);
            return ClipAxis(a.x,dx,x,ref enter,ref leave) && ClipAxis(a.y,dz,z,ref enter,ref leave) && leave>enter;
        }

        public bool ClearView(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from=null,Structure into=null)
        {
            SightHint blocker=default;
            return CachedView(a,aHeight,b,bHeight,from,into,false,0,0,ref blocker);
        }

        bool CachedView(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from,Structure into,
            bool sampled,float aBase,float bBase,ref SightHint blocker,bool smoke=false,float reach=0,bool eyeAtB=false)
        {
            // Opposite views share the solid trace, including the room at each end.
            bool turned=ReverseSight(a,aHeight,b,bHeight), hazy=smoke;
            if (turned)
            {
                (a,b)=(b,a);
                (aHeight,bHeight)=(bHeight,aHeight);
                (from,into)=(into,from);
                (aBase,bBase)=(bBase,aBase);
            }
            int first=(int)a.y*Width+(int)a.x, second=(int)b.y*Width+(int)b.x;
            // Each aligned page of 4096 targets spans all buckets, even on grid-aligned streets.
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
                float start=aBase+aHeight, end=bBase+bHeight;
                // Retry known blockers first. On a new ray smoke may save a terrain trace.
                if (smoke && blocker.Cell==0)
                {
                    if (!ClearSmoke(a.World(start),b.World(end),reach:reach)) return false;
                    smoke=false;
                }
                // On a miss the other slot is the most recent ray. Retest its obstruction against the live geometry.
                if (!sampled && !match) blocker=sightLines[recent^1].Blocker;
                bool clear=TraceSight(a,start,b,end,from,into,ref blocker);
                line=new SightLine { Revision=sightRevision, A=a, B=b, HeightA=aHeight, HeightB=bHeight,
                    From=from, Into=into, Blocker=blocker, Leaves=sightLines[ProbeSlot].Leaves, Sampled=sampled, BaseA=aBase, BaseB=bBase, Clear=clear };
            }
            if (!firstHit) recentSight[bucket]^=1;
            blocker=line.Blocker;
            float left=reach;
            if (!line.Clear || !ThroughLeaves(line.Leaves,turned!=eyeAtB,(a-b).sqrMagnitude,ref left)) return false;
            // Smoke was weighed against the whole reach. Behind leaves it has less to take.
            return !(smoke || hazy && left<reach) || ClearSmoke(a.World(line.BaseA+aHeight),b.World(line.BaseB+bHeight),reach:left);
        }

        // Live sight follows the grid. Route and post planning keep their sparse samples.
        internal bool ClearView(Vector2 a,float aHeight,Vector2 b,float bHeight,float density,Structure from=null,Structure into=null,
            SurveyMask survey=null) =>
            ClearViewAt(a,SightBase(a,from,survey)+aHeight,b,SightBase(b,into,survey)+bHeight,density,from,into,survey:survey);

        // Absolute endpoint heights can be reused across the motion snapshot.
        internal bool ClearViewAt(Vector2 a,float start,Vector2 b,float end,float density=SightDensity,Structure from=null,Structure into=null,
            int slot=-1,SurveyMask survey=null)
        {
            bool edge=!Size.Inside(a) || !Size.Inside(b);
            if (density==SightDensity && !edge)
                return a.Equals(b) && start==end || ClearCells(a,start,b,end,from,into,slot:slot,survey:survey);
            int steps=Mathf.CeilToInt((b-a).magnitude*density);
            if (steps<=1) return true;
            // Probe every fourth sample from the subject first. A clear ray still visits each sample once.
            int stride=steps>=48 ? 4 : 1;
            var holes=survey?.Holes ?? Craters;
            (Structure room,int prop) tested=default;
            for (int pass=1;pass<=stride;++pass)
            for (int i=steps-pass;i>0;i-=stride)
            {
                // Weight before rounding so reverse rays agree at grid corners.
                double Sample(double first,double last) => (first*(steps-i)+last*i)/steps;
                double x=Sample(a.x,b.x), y=Sample(a.y,b.y);
                if (edge && !(x>=0 && x<Width && y>=0 && y<Height)) return false;
                float h=(float)Sample(start,end);
                // Only build a point for samples below the cell ceiling.
                int ix=(int)x, iz=(int)y;
                var cells=sight[Tile(ix,iz)];
                if (cells==null)
                {
                    if (Ceiling(ix,iz)>h && BedHeight(new Vector2((float)x,(float)y),holes)>h) return false;
                    continue;
                }
                ref readonly var cell=ref cells[LocalCell(cells,ix,iz)];
                if (cell.Top<=h) continue;
                var p=new Vector2((float)x,(float)y);
                if (cell.Walls!=null && cell.Blocks(this,h,a.World(start),b.World(end),from,into,ref tested,survey)) return false;
                if (cell.Obstacle>h && !AtWindow(from,p) && !AtWindow(into,p)) return false;
                if (cell.Ceiling>h && BedHeight(p,holes)>h) return false;
            }
            return true;
        }

        enum SightLayer { All, Terrain, Walls, Pressure, Crest }

        internal float GroundRise(Vector3 from,Vector3 foot)
        {
            if (!Size.Inside(from.Ground()) || !Size.Inside(foot.Ground())) return float.PositiveInfinity;
            ClearCells(from.Ground(),from.y,foot.Ground(),foot.y,null,null,SightLayer.Crest,out double rise);
            return (float)rise;
        }

        internal bool AboveGround(Vector3 a,Vector3 b,bool viewed=false) =>
            ClearCells(a.Ground(),a.y,b.Ground(),b.y,null,null,SightLayer.Terrain,viewed:viewed);

        internal bool PressureReaches(Vector3 a,Vector3 b) =>
            Size.Inside(a.Ground()) && Size.Inside(b.Ground()) &&
            ClearCells(a.Ground(),a.y,b.Ground(),b.y,null,null,SightLayer.Pressure);

        // Nothing stands beyond the edge of the map.
        internal bool ClearWalls(Vector3 a,Vector3 b) =>
            !Size.Inside(a.Ground()) || !Size.Inside(b.Ground()) ||
            ClearCells(a.Ground(),a.y,b.Ground(),b.y,null,null,SightLayer.Walls);

        // A ceiling for vertical traces. Only the narrow phase decides contact.
        internal float WallTop(Vector2 at)
        {
            if (!Size.Inside(at)) return float.NegativeInfinity;
            var cell=ReadSight((int)at.x,(int)at.y);
            return cell.Walls!=null ? cell.Top : float.NegativeInfinity;
        }

        bool ClearCells(Vector2 a,float start,Vector2 b,float end,Structure from,Structure into,SightLayer layer=SightLayer.All,
            int slot=-1, SurveyMask survey=null,bool viewed=false) =>
            ClearCells(a,start,b,end,from,into,layer,out _,slot,survey,viewed);

        bool ClearCells(Vector2 a,float start,Vector2 b,float end,Structure from,Structure into,SightLayer layer,
            out double groundRise,int slot=-1, SurveyMask survey=null,bool viewed=false)
        {
            bool crest=layer==SightLayer.Crest,reverse=ReverseSight(a,start,b,end);
            double lift=0;
            groundRise=0;
            if (reverse)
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
            double lastEnd=double.NaN, lastGap=0;
            (Structure room,int prop) tested=default;
            Leafage met=default;
            if (slot>=0)
            {
                int hint=sightLines[slot].Blocker.Cell;
                if (hint>0 && hint<=width*Height && StillBlocked(hint-1)) return false;
                sightLines[slot].Blocker=default;
            }
            else if (survey!=null)
            {
                int hint=survey.Blocker;
                if (hint>0 && BlockedBeside(hint-1)) return false;
                survey.Blocker=0;
            }
            int stride=Math.Abs(dx)<GrowthCell && Math.Abs(dz)<GrowthCell ? TileSize : GrowthCell;
            // A look at an old blocker has walked some cells already.
            met=default;
            bool clear=Walk(cellX&~(stride-1),cellZ&~(stride-1),stride,0,1);
            groundRise=lift;
            if (reverse) (met.NearA,met.NearB)=(met.NearB,met.NearA);
            if (slot>=0) sightLines[slot].Leaves=met;
            else if (survey!=null) survey.Leaves=met;
            return clear;

            // Retest old blockers with the same double crossings and half-open cells as Walk.
            bool StillBlocked(int index)
            {
                int z=index/width, x=index-z*width;
                if (!ClipCell(a,dx,dz,x,z,out double enter,out double leave)) return false;
                double low=HeightAt(enter);
                int tile=Tile(x,z);
                var entries=sight[tile];
                if (entries==null)
                {
                    float ceiling=Ceiling(x,z);
                    return ceiling>low && !ClearCell(new SightCell(ceiling),x,z,low,enter,leave,dugTiles[tile]!=0);
                }
                ref readonly var cell=ref entries[LocalCell(entries,x,z)];
                return cell.Top>low && !ClearCell(in cell,x,z,low,enter,leave,dugTiles[tile]!=0);
            }

            // The same wall or crest mostly hides the ground beside it too. Walk the few metres of this
            // ray that pass it, from one true cell crossing to another, so the answer is Walk's own.
            bool BlockedBeside(int index)
            {
                const double beside=2;
                int z=index/width, x=index-z*width;
                double square=dx*dx+dz*dz;
                if (square==0) return false;
                double nearest=((x+.5-a.x)*dx+(z+.5-a.y)*dz)/square, span=beside/Math.Sqrt(square);
                if (nearest<=0 || nearest>=1) return false;
                Vector2 first=Point(Math.Max(0,nearest-span)), last=Point(Math.Min(1,nearest+span));
                if (!ClipCell(a,dx,dz,(int)first.x,(int)first.y,out double enter,out _) ||
                    !ClipCell(a,dx,dz,(int)last.x,(int)last.y,out _,out double stop)) return false;
                (int homeX,int homeZ)=(cellX,cellZ);
                (cellX,cellZ)=((int)first.x,(int)first.y);
                bool blocked=!Walk(cellX&~(TileSize-1),cellZ&~(TileSize-1),TileSize,enter,stop);
                (cellX,cellZ,nextX,nextZ)=(homeX,homeZ,0,0);
                return blocked;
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
                                float ceiling=Ceiling(x,z);
                                clear=ceiling<=low || (dug
                                    ? ClearCell(new SightCell(ceiling),x,z,low,enter,leave,true)
                                    : ClearGround(enter,leave,false));
                            }
                            else
                            {
                                ref readonly var cell=ref entries[LocalCell(entries,x,z)];
                                if (cell.Leaves>low && layer==SightLayer.All) Brush(cell.Leaves,enter,leave);
                                // An unobstructed shell was checked against the whole ray.
                                clear=cell.Top<=low || cell.Ceiling<=low &&
                                    (layer==SightLayer.Terrain || crest || tested.room!=null &&
                                     cell.Walls is { Length:1 } && cell.Walls[0].building==tested.room.Id && cell.Obstacle<=low) ||
                                    ClearCell(in cell,x,z,low,enter,leave,dug);
                            }
                            if (!clear)
                            {
                                if (slot>=0) sightLines[slot].Blocker.Cell=z*width+x+1;
                                else if (survey!=null) survey.Blocker=z*width+x+1;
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
                            // Resume from the last cell. Rounding the entry point may skip a corner sliver.
                            if (top>low && (layer!=SightLayer.Walls || sight[tile]!=null) &&
                                !Walk(Mathf.Clamp(cellX,x,x+size-1),Mathf.Clamp(cellZ,z,z+size-1),
                                    1,enter,leave,sight[tile],dugTiles[tile]!=0)) return false;
                        }
                        enter=leave;
                    }
                    if (enter>=stop) break;
                    // Recompute crossed axes from the original endpoint to preserve corner ties.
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

            // What this ray runs through the leaves of one metre of ground, until it rises over them.
            void Brush(float top,double enter,double leave)
            {
                if (rise>0) leave=Math.Min(leave,(top-(double)start)/rise);
                double flat=Math.Sqrt(dx*dx+dz*dz), near=LeafReach/flat;
                met.All+=(float)((leave-enter)*flat);
                met.NearA+=(float)(Math.Max(0,Math.Min(leave,near)-enter)*flat);
                met.NearB+=(float)(Math.Max(0,leave-Math.Max(enter,1-near))*flat);
            }

            bool ClearCell(in SightCell cell,int x,int z,double low,double enter,double stop,bool dug)
            {
                float top=layer==SightLayer.All ? cell.Obstacle : float.NegativeInfinity;
                if (top>low && from==null && into==null) return survey?.Reject(Look.Obstruction.Cover) ?? false;
                if (layer!=SightLayer.Terrain && !crest && cell.Walls!=null &&
                    cell.Blocks(this,low,a.World(start),b.World(end),from,into,ref tested,survey,slot,layer==SightLayer.Pressure)) return false;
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
                        if (!Opening(from) && !Opening(into)) return survey?.Reject(Look.Obstruction.Cover) ?? false;
                    }
                    double leave=stop;
                    if (cell.Ceiling>low)
                    {
                        // The bed is bilinear per metre and the trench brush per half metre.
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
                if (Routes.Crossing(q) is { Open:true } span)
                {
                    double aGap=HeightAt(lo)-span.Height(p),bGap=HeightAt(hi)-span.Height(r);
                    if ((aGap<0 || bGap<0) && span.DeckInterval(p,r,out double enter,out double leave))
                    {
                        double near=aGap+(bGap-aGap)*enter,far=aGap+(bGap-aGap)*leave;
                        if ((span.River==null || Math.Max(near,far)>=-BridgeSpan.Slab) &&
                            (!Raise(lo+(hi-lo)*enter,near) || !Raise(lo+(hi-lo)*leave,far))) return false;
                    }
                }
                if (layer==SightLayer.Pressure)
                    return Minimum(HeightAt(lo)-SurfaceAt(p),HeightAt(mid)-SurfaceAt(q),HeightAt(hi)-SurfaceAt(r))>=BoardLevel;
                // After the half-metre split only the crater mesh diagonal can bend the surface.
                if (cut && holes!=null && CraterTileAt(q) && holes.Weight(q)>0 && CutWeight(q)==0)
                {
                    if (!Raise(lo,HeightAt(lo)-DugHeight(p,holes)) || !Raise(hi,HeightAt(hi)-DugHeight(r,holes))) return false;
                    if (dx+dz==0) return true;
                    double edge=(Math.Floor(q.x*2)+Math.Floor(q.y*2)+1)*.5;
                    double cross=(edge-a.x-a.y)/(dx+dz);
                    return cross<=lo || cross>=hi || Raise(cross,HeightAt(cross)-DugHeight(Point(cross),holes));
                }
                // Adjacent intervals share the exact same crossing on this ray.
                double left=lo==lastEnd ? lastGap : HeightAt(lo)-SurfaceAt(p);
                double middle=HeightAt(mid)-SurfaceAt(q);
                double right=HeightAt(hi)-SurfaceAt(r);
                (lastEnd,lastGap)=(hi,right);
                double gap=Minimum(left,middle,right);
                if (crest && gap<(cut ? Spoil : 0))
                {
                    if (!cut) BedRise(lo,hi,left,middle,right);
                    else
                    {
                        if (gap<BoardLevel) BedRise(lo,hi,left-BoardLevel,middle-BoardLevel,right-BoardLevel);
                        TrenchRise(lo,hi,CutWeight(p),CutWeight(q),CutWeight(r),left,middle,right);
                    }
                    return true;
                }
                if (!cut || gap>=Spoil) return gap>=0;
                // Even at full depth the boards bound every point on this interval.
                if (gap<BoardLevel) return false;

                // Bound the spoil crest over the interval before subdividing uncertain crossings.
                float u=CutWeight(p),v=CutWeight(q),w=CutWeight(r);
                if (left<Deformation(u) || middle<Deformation(v) || right<Deformation(w)) return false;
                float peak=Mathf.Clamp(SpoilCrest,(float)Minimum(u,v,w),(float)-Minimum(-u,-v,-w));
                if (gap>=Deformation(peak) || p.Equals(q) || q.Equals(r)) return true;
                return ClearGround(lo,mid,true) && ClearGround(mid,hi,true);
            }

            double Fraction(double t) => reverse ? 1-t : t;

            bool Raise(double t,double gap)
            {
                if (gap>=0) return true;
                if (!crest) return false;
                lift=Math.Max(lift,-gap/Fraction(t));
                return true;
            }

            // Along a cell the gap is quadratic. The steepest ray touches an end
            // or is tangent where gap(t) = t * gap'(t), with t measured from the muzzle.
            void BedRise(double lo,double hi,double left,double middle,double right)
            {
                Raise(lo,left);
                Raise(hi,right);
                double bend=2*(left+right-2*middle);
                if (bend<=0) return;
                if (reverse) (left,right)=(right,left);
                double offset=(reverse ? 1-hi : lo)/(hi-lo);
                double slope=right-left-bend;
                double square=offset*offset+(left-offset*slope)/bend;
                if (square<=offset*offset || square>=(offset+1)*(offset+1)) return;
                double u=Math.Sqrt(square)-offset;
                Raise(reverse ? hi-u*(hi-lo) : lo+u*(hi-lo),left+u*(slope+bend*u));
            }

            // Both bed and brush weight are quadratic inside a half-cell. Subdivide
            // those polynomials, without walking the map again or rounding new world points.
            void TrenchRise(double lo,double hi,double u,double v,double w,double left,double middle,double right)
            {
                double least=Minimum(u,v,w),most=-Minimum(-u,-v,-w);
                float top=Deformation(Mathf.Clamp(SpoilCrest,(float)least,(float)most));
                if (Minimum(left+lift*Fraction(lo),middle+lift*Fraction((lo+hi)*.5),right+lift*Fraction(hi))>=top) return;
                if ((float)least==(float)most || most<=DeformationStart || least>=TrenchFloor)
                {
                    BedRise(lo,hi,left-top,middle-top,right-top);
                    return;
                }
                double mid=(lo+hi)*.5;
                double a=left-Deformation((float)u),b=middle-Deformation((float)v),c=right-Deformation((float)w);
                Raise(lo,a);
                Raise(mid,b);
                Raise(hi,c);
                // Smoothstep's first and second derivatives are bounded by 1.5 and 6.
                // Bound the bow above the chord, including the brush's own curvature.
                double du=w-u,bow=v-(u+w)*.5;
                double error=MaxGrade*Math.Abs(bow)+MaxCurvature*du*du/8;
                double limit=lift+.00001;
                if (double.IsInfinity(lift) || mid==lo || mid==hi || Minimum(a+limit*Fraction(lo),
                    (a+c)*.5+middle-(left+right)*.5-error+limit*Fraction(mid),c+limit*Fraction(hi))>=0) return;
                double bend=(middle-(left+right)*.5)*.25;
                TrenchRise(lo,mid,u,(u+v)*.5+bow*.25,v,left,(left+middle)*.5+bend,middle);
                TrenchRise(mid,hi,v,(v+w)*.5+bow*.25,w,middle,(middle+right)*.5+bend,right);
            }
        }

        // The bilinear field along a ray is quadratic. Only a rising derivative can give an interior minimum.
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
        void BridgeCuts()
        {
            var (center,axis,side,start,end,ramp,lip)=Layout.Land.Cut;
            if (!OnRoad(center) || !OnRoad(Size.Mirror(center)) || Bed(center)<=0) return;
            Cut(center,axis.normalized);
            Cut(Size.Mirror(center),-axis.normalized);

            void Cut(Vector2 at,Vector2 along)
            {
                var across=Vector2.Perpendicular(along)*side;
                var road=Add(at,true);
                var bypass=Add(at+across*16,false);
                int reach=Mathf.CeilToInt(14+end*Mathf.Abs(across.x));
                for (int z=(int)at.y-48;z<=(int)at.y+48;z++)
                for (int x=(int)at.x-reach;x<=(int)at.x+reach;x++)
                {
                    var p=new Vector2(x,z);
                    float u=Mathf.Abs(road.Along(p)), v=Vector2.Dot(p-at,across);
                    var span=v<8 ? road : bypass;
                    float lateral=Mathf.Abs(span.Across(p));
                    if (u<14 && v>start && v<end)
                    {
                        ref float h=ref surface[z*Stride+x];
                        float shoulder=(1-Smooth(3,6,lateral))*(1-Smooth(10,14,u));
                        h=Mathf.Lerp(h,span.Height(p)-.06f,shoulder);
                        float taper=Smooth(start,start+ramp,v)*(1-Smooth(end-12,end,v));
                        float depth=2.85f*taper*(1-Smooth(3,7.5f,u));
                        h-=Mathf.Min(depth,Mathf.Max(0,h-.18f));
                    }
                    p+=Vector2.one*.5f;
                    u=Mathf.Abs(road.Along(p));
                    v=Vector2.Dot(p-at,across);
                    if (u>11 || v<start+lip || v>end-6) continue;
                    span=v<8 ? road : bypass;
                    lateral=Mathf.Abs(span.Across(p));
                    Routes.BridgeCell(x,z,span,lateral,u<=8);
                    // The sight broad phase must include either deck, even before it is built.
                    if (lateral<=4) (deckTops[z]??=new float[Width])[x]=span.Height(p)+Spoil;
                }
                // To a hull the drain beside a deck is as solid as a wall.
                float edge=road.Deck.Half.y;
                Bank(start+lip,-edge);
                Bank(edge,16-edge);
                Bank(16+edge,end-6);
                foreach (var span in new[]{road,bypass})
                    if (!span.Open) Routes.Stand(span.Deck);

                void Bank(float from,float to) =>
                    Routes.Stand(new(at+across*((from+to)*.5f),along,new Vector2(BridgeSpan.CutReach,(to-from)*.5f)));

                BridgeSpan Add(Vector2 point,bool main)
                {
                    int id=Bridges.Count;
                    var span=new BridgeSpan(id,point,along,this,null,main);
                    Bridges.Add(span);
                    return span;
                }
            }
        }

        internal void ChangeBridge(BridgeSpan span)
        {
            if (!span.Open && !span.Temporary && span.Rails!=null) RemoveCover(span.Rails,span.Center);
            foreach (var point in span.Lanes) Routes.Scenery(point,0,Travel.Foot,span.Open);
            Routes.Stand(span.Deck,span.Open);
            ++BridgeRevision;
            ShellChanged();
        }

        internal BridgeSpan DeckAt(Vector2 p) =>
            Routes.Crossing(p) is { Open:true } span && span.Contains(p,span.HalfWidth) ? span : null;
        public bool Bridge(Vector2 p) => DeckAt(p)!=null;
        public bool PassableGoal(Vector2 p, Travel mode) => Size.Inside(p) &&
            ((Layout.river==null && Routes.Crossing(p)==null) || Routes.FreeInside(p,mode));

        // Use survey triangles for roots on ridges. Unit Y lets banks add their profile before normalization.
        internal Vector3 BedNormal(Vector2 p) =>
            new Vector3(Bed(p-Vector2.right)-Bed(p+Vector2.right),2,Bed(p-Vector2.up)-Bed(p+Vector2.up))*.5f;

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

        // Interpolate displaced heights. Applying the nonlinear brush afterwards can bury a tread.
        internal float DugHeight(Vector2 p,bool viewed=false) => DugHeight(p,viewed ? ViewedCraters : null);

        float DugHeight(Vector2 p,CraterBed holes)
        {
            var (a,b,c,w)=SurveyFace(p,2);
            return w.x*DugVertex(a,holes)+w.y*DugVertex(b,holes)+w.z*DugVertex(c,holes);
        }

        float DugVertex(Vector2 at,CraterBed holes)
        {
            if (holes==null || holes.Holes.Count==0) return SurveyHeight(at)+ProfileOffset(at,Deformation(CutWeight(at)));
            int x=(int)(at.x*2), z=(int)(at.y*2);
            if (!holes.Corner(x,z,SurfaceRevision+holes.Holes.Count,out float height))
                holes.Learn(x,z,height=SurveyHeight(at)+ProfileOffset(at,Deformation(GroundWeight(at,holes))));
            return height;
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

        // Movement and shots use physical crater triangles regardless of the player’s survey.
        internal bool CraterTileAt(Vector2 p) => Craters.Holes.Count!=0 && Size.Inside(p) &&
            (dugTiles[Tile((int)p.x,(int)p.y)]&CraterTile)!=0;

        internal float PhysicalHeight(Vector2 p) => BedHeight(p,Craters);
        internal float CollisionFloor(Vector2 p) => BedHeight(p,Craters,true);
        internal float SurveyFloor(Vector2 p,int side) => BedHeight(p,KnownCraters(side),true);
        internal float ViewedFloor(Vector2 p) => BedHeight(p,ViewedCraters,true);

        float BedHeight(Vector2 p,CraterBed holes,bool boards=false)
        {
            if (Layout.river!=null && !boards && InRiver(p) && !Bridge(p)) return Bed(p);
            if ((!hasExcavation && (holes==null || holes.Holes.Count==0)) || !Size.Inside(p)) return Natural(p);
            byte flags=dugTiles[Tile((int)p.x,(int)p.y)];
            if (flags==0) return Natural(p);
            float cut=(flags&TrenchTile)!=0 ? BrushWeight(p) : 0;
            if (cut==0 && (flags&CraterTile)!=0 && holes?.Weight(p)>0) return DugHeight(p,holes);
            return boards ? ImpactFloor(p,cut) : Natural(p)+Deformation(cut);
        }

        // Tracks cross the lip more easily than tyres. The driver still controls braking.
        internal float CrossingSpeed(Vector2 at,Vector2 forward,float limit,bool tracked)
        {
            if (Craters.Holes.Count==0) return limit;
            var ahead=at+forward*1.6f;
            if (!CraterTileAt(at) && !CraterTileAt(ahead)) return limit;
            float depth=Mathf.Max(Craters.Weight(at),Craters.Weight(ahead));
            if (depth<=DeformationStart || Bridge(at) || CutWeight(at)>0) return limit;
            return limit*Mathf.Lerp(1,tracked ? .7f : .42f,Mathf.InverseLerp(DeformationStart,1.22f,depth));
        }

        internal bool StampCrater(CraterBed.Hole hole)
        {
            if (!Craters.Stamp(hole)) return false;
            // Invalidate adjacent triangles too when a rim sample falls on a tile edge.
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
            // Blend from survey to boards. Survey and bed already match on metre edges.
            if (depth<0 && p.x!=(int)p.x && p.y!=(int)p.y)
                depth+=(Bed(p)-SurveyHeight(p))*Mathf.Min(1,depth/FloorDrop);
            return depth;
        }

        public float Natural(Vector2 p) => DeckAt(p) is {} span ? span.Height(p) : SurfaceAt(p);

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
            int right=Mathf.Min(Width-1,x+radius)>>TileShift, top=Mathf.Min(Height-1,z+radius)>>TileShift;
            for (int j=Mathf.Max(0,z-radius)>>TileShift;j<=top;j++)
            for (int i=Mathf.Max(0,x-radius)>>TileShift;i<=right;i++)
                if ((dugTiles[j*tileColumns+i]&TrenchTile)!=0) return true;
            return false;
        }

        public float CutWeight(Vector2 p) => hasExcavation && Size.Inside(p) ? CutInside(p) : 0;

        float CutInside(Vector2 p) =>
            (dugTiles[Tile((int)p.x,(int)p.y)]&TrenchTile)!=0 ? BrushWeight(p) : 0;

        float BrushWeight(Vector2 p)
        {
            float x=p.x*BrushScale, z=p.y*BrushScale;
            int i = (int)x, j = (int)z;
            var low=brush[j];
            // Refuge rings and trench paths often land exactly on a brush sample.
            if (z==j) return x==i ? low[i] : Mathf.Lerp(low[i],low[i+1],x-i);
            var high=brush[j+1];
            if (x==i) return Mathf.Lerp(low[i],high[i],z-j);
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
        internal const float CutRadius=2.2f;
        // Trenchworks joins two rows, behind the boards and under the crest, to hide slivers of soil.
        internal Vector2 DrawnCorner(Vector2 p,float weight,out float depth)
        {
            const float step=.25f, foot=CutRadius-.75f, crown=CutRadius-1.35f, under=.1f;
            depth=Deformation(weight);
            if (weight<=CutRadius-1.75f || weight>=CutRadius-.4f || CutWeight(p)!=weight) return p;
            var inward=new Vector2(CutWeight(p+Vector2.right*step)-CutWeight(p-Vector2.right*step),
                CutWeight(p+Vector2.up*step)-CutWeight(p-Vector2.up*step)).normalized;
            // Another cut can have taken the bank away.
            if (inward==default || weight<TrenchFloor &&
                CutWeight(p-inward*(TrenchBanks.LipHalf-CutRadius+weight))>CutRadius-TrenchBanks.CrestOuter) return p;
            bool behind=weight>TrenchBank;
            float row=behind ? foot : Mathf.Min(weight,crown);
            if (behind) depth=FloorDrop;
            var at=p+inward*(row-weight);
            // In the corner of a bend the way out of one cut leads into the next.
            if (Mathf.Abs(CutWeight(at)-row)>.06f) return p;
            if (!behind) depth=Deformation(row)-under;
            return at;
        }
        // How high thrown earth lies this far from the middle of a cut.
        internal static float SpoilHeight(float from) => Deformation(CutRadius-from);
        internal static float CutDepth(Vector2 point,Vector2 a,Vector2 b) => CutRadius-DistanceToLine(point,a,b);
        // The brush rounds the cut one floor radius past the timber cap.
        internal const float TrenchFloorRadius=CutRadius-TrenchFloor, TrenchDepth=1.23f;
        internal const float DeformationStart=.13f;
        const float SpoilCrest=.776f;
        const float SpoilHeightMax=.225f,SpoilEnd=1.15f,DropStart=.945f;
        const double SpoilSpan=SpoilEnd-SpoilCrest,DropSpan=TrenchFloor-DropStart;
        const double MaxGrade=1.5*(SpoilHeightMax/SpoilSpan+TrenchDepth/DropSpan);
        const double MaxCurvature=6*(SpoilHeightMax/(SpoilSpan*SpoilSpan)+TrenchDepth/(DropSpan*DropSpan));
        public static float Deformation(float w) =>
            w <= DeformationStart ? 0f :
            SpoilHeightMax*(Smooth(DeformationStart,SpoilCrest,w)-Smooth(SpoilCrest,SpoilEnd,w)) -
            TrenchDepth*Smooth(DropStart,TrenchFloor,w);
        // Cubic metres dug out per metre of that profile. Each side slopes evenly, so its middle counts.
        internal const float TrenchEarth=2*TrenchDepth*(CutRadius-(DropStart+TrenchFloor)/2);
        // People take a metre down in layers. How far each of them reaches down that slope, and the share of the earth
        // that is out by then.
        internal const int Layers=8;
        static float LayerFloor(int layer) => Mathf.Lerp(DropStart,TrenchFloor,layer/(float)Layers);
        internal static float LayerShare(int layer) => Smooth(DropStart,TrenchFloor,LayerFloor(layer))*
            2*TrenchDepth*(CutRadius-(DropStart+LayerFloor(layer))/2)/TrenchEarth;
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
            return cut>TrenchBank || BagsInside(p) || cut==0 && holes?.Shelters(p)==true;
        }

        // At a sandbag wall, which is too high to fire over from a crouch.
        internal bool AtBags(Vector2 p) => Size.Inside(p) && BagsInside(p);
        bool BagsInside(Vector2 p) => cover[(int)(p.y*2)]?[(int)(p.x*2)]==true;

        public static Vector2 NearestOnLine(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b-a;
            float t = Mathf.Clamp01(Vector2.Dot(p-a, d) / Mathf.Max(.0001f, d.sqrMagnitude));
            return a + d*t;
        }

        public static float DistanceToLine(Vector2 p,Vector2 a,Vector2 b) => (p-NearestOnLine(p,a,b)).magnitude;

        // Whether two boxes along the map's axes touch, each from its low corner to its high one.
        internal static bool Overlap(Vector2 lowA,Vector2 highA,Vector2 lowB,Vector2 highB) =>
            lowA.x<=highB.x && lowA.y<=highB.y && highA.x>=lowB.x && highA.y>=lowB.y;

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

        // Bound the entire brush cell. Overlapping regions still need an exact walk.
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

        internal bool NearFloor(Vector2 from,Vector2 to)
        {
            var low=Vector2.Min(from,to);
            var high=Vector2.Max(from,to);
            foreach (var region in floorRegions)
                if (Overlap(low,high,region.min,region.max)) return true;
            return false;
        }

        internal bool MayShareFloor(Vector2 from,Vector2 to)
        {
            foreach (var region in floorRegions)
                if (BattleMath.Contains(region,from) && BattleMath.Contains(region,to)) return true;
            return false;
        }

        public void Excavate(Vector2 a, Vector2 b,int side=0) => Excavate(a,b,side,null);
        internal void Excavate(Vector2 a,Vector2 b,int side,TrenchBanks.Dug dug)
        {
            Dig(a,b,side:side,dug:dug);
            foreach (var hub in TrenchHubs) hub.JoinPost(this,a,b);
        }

        // Stairs rise from b toward a. Linear half-metre samples avoid artificial ledges.
        internal const float StairFoot=.6f, StairTop=2.35f;
        static float StairWeight(float along) => along<=StairFoot ? CutRadius :
            Mathf.Lerp(TrenchFloor,1,(along-StairFoot)/(StairTop-StairFoot));

        internal void Scrape(Vector2 a,Vector2 b,int layer)
        {
            Scrapes.Add((a,b,layer));
            Carve(a,b,LayerFloor(layer),false);
        }

        // On which side of a cut its builders look out: 1 to the left of the way from a to b, -1 to the right.
        internal int Front(Vector2 a,Vector2 b,int side)
        {
            var mid=(a+b)*.5f;
            // Unowned survey cuts have no builder. Player works keep their own front across midfield.
            var away=side!=0 ? mid-Apron(side) :
                ((mid-Yard).sqrMagnitude<(mid-Opposite).sqrMagnitude ? Opposite : Yard)-mid;
            var left=Vector2.Perpendicular(b-a);
            float facing=Vector2.Dot(left,away);
            if (side!=0 && Mathf.Abs(facing)<.001f) facing=Vector2.Dot(left,Outward(side,mid));
            return facing>=0 ? 1 : -1;
        }

        internal void Dig(Vector2 a,Vector2 b,bool deferBanks=false,int side=0,bool stairs=false,TrenchBanks.Dug dug=null)
        {
            int front=Front(a,b,side);
            Cuts.Add(new Excavation(a,b,front,side));
            ExtendFloor(a,b);
            Routes.Trench(a,b);
            Carve(a,b,CutRadius,stairs);
            Banks??=new TrenchBanks(this);
            Banks.Add(a,b,front,deferBanks,dug);
        }

        void Carve(Vector2 a,Vector2 b,float deepest,bool stairs)
        {
            NextSightRevision();
            hasExcavation = true;
            int reach=Mathf.CeilToInt(CutRadius*BrushScale);
            int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x)*BrushScale)-reach);
            int z0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y)*BrushScale)-reach);
            int x1=Mathf.Min(Width*BrushScale,Mathf.CeilToInt(Mathf.Max(a.x,b.x)*BrushScale)+reach);
            int z1=Mathf.Min(Height*BrushScale,Mathf.CeilToInt(Mathf.Max(a.y,b.y)*BrushScale)+reach);
            // A tile boundary sample also changes the preceding half-metre cell.
            const int shift=TileShift+BrushShift;
            int minX=Mathf.Max(0,x0-1)>>shift, maxX=Mathf.Min(tileColumns-1,x1>>shift);
            int minZ=Mathf.Max(0,z0-1)>>shift, maxZ=Mathf.Min(Height/TileSize-1,z1>>shift);
            for (int z=minZ;z<=maxZ;z++)
            for (int x=minX;x<=maxX;x++)
                dugTiles[z*tileColumns+x]|=TrenchTile;
            const int tilesPerBlock=GrowthCell/TileSize;
            if (minX<=maxX && minZ<=maxZ)
                for (int z=minZ/tilesPerBlock;z<=maxZ/tilesPerBlock;z++)
                for (int x=minX/tilesPerBlock;x<=maxX/tilesPerBlock;x++)
                    sightEdits[z*GrowthColumns+x]=sightRevision;
            for (int z = z0; z <= z1; ++z)
            {
                var row=brush[z];
                for (int x = x0; x <= x1; ++x)
                {
                    var point=new Vector2(x/(float)BrushScale,z/(float)BrushScale);
                    float weight=Mathf.Min(deepest,CutDepth(point,a,b));
                    if (stairs) weight=Mathf.Min(weight,StairWeight(Vector2.Dot(point-b,(a-b).normalized)));
                    if (weight<=row[x]) continue;
                    if (row==uncut) row=brush[z]=new float[uncut.Length];
                    row[x]=weight;
                }
            }
        }
    }

    internal sealed partial class Section
    {
        // Entering a building or a vehicle stops him using the charge, but he still wears it.
        internal Person ChargeBearer => ChargeSpent ? null : System.Array.Find(People,p=>Stats.BearsCharge(p.Slot));
        internal Person ChargeCarrier => ChargeBearer is { Mobile:true, Inside:false, Recovered:false } carrier &&
            !Wiped && !Isolated && Riding==null && Pickup==null ? carrier : null;

        internal Person ReadyCharge(int tick) => ChargeCarrier is Person p && p.CanWire(tick) ? p : null;

        internal void SpendCharge(int tick)
        {
            ChargeSpent=true;
            NextReport=Mathf.Min(NextReport,tick+1);
        }
    }

    internal sealed partial class Person
    {
        // Fine work: he stands at it, unhurt, with nobody waiting for his help and no throw under way.
        internal bool CanWire(int tick) => HandsEmpty && !InCare && !Inside && Health==Condition.Fit &&
            !TravelPending && tick>=DiveUntil && tick>=ThrowUntil;
    }

    public sealed partial class Skirmish
    {
        internal const int DemolitionCost=60, DemolitionSeconds=5, DemolitionReach=6;
        readonly List<(int target,Person by,Vector3 at,int due,Site depot)> raids=new();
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
            if (unit?.Role==Role.Specialist) return RaidOrder(unit,at,apply);
            if (!Orderable(unit) || unit.Role is not (Role.Line or Role.Engineer) || unit.Pending || unit.Busy ||
                unit.Boarding!=null || Team(unit).Work!=null || Team(unit).Bridging) return "Select available infantry or engineers";
            var span=Map.Routes.Crossing(at);
            if (span==null || !span.Open || !span.Contains(at,span.HalfWidth+1)) return "Choose a standing bridge";
            foreach (var p in Team(unit).People)
            {
                if (!p.CanWire(Ticks)) continue;
                var point=Battlefield.NearestOnLine(p.Position,span.A,span.B);
                if (!CanReachCharge(p,point) ||
                    !new Look(p,Ticks,true).Sees(Map,point,.6f)) continue;
                if (span.Fuse!=0) return "There is a charge on this bridge already";
                var force=Of(unit.Side);
                if (OrderCheck.Cost(force,DemolitionCost).Error is string error) return error;
                if (!apply) return null;
                force.Supplies-=DemolitionCost;
                span.ArmedBy=unit.Side;
                span.Demolitionist=p;
                span.Charge=point.World(span.Height(point)+.1f);
                span.Fuse=ArmCharge(unit.Side,span.Center,bridge:true);
                return null;
            }
            return $"Stop a healthy soldier within {DemolitionReach} m of the bridge";
        }

        bool CanReachCharge(Person p,Vector2 at) => DistanceSquared(p.Position,at)<=DemolitionReach*DemolitionReach &&
            Map.Routes.OpenSegment(p.Position,at,Travel.Foot);

        // Field tickets identify the actual target. A delayed click cannot hit a replacement parked on the same spot.
        (int ticket,Person hull,Site depot) RaidTarget(Group unit,Vector2 at)
        {
            if (Team(unit).ChargeCarrier is not Person p) return default;
            var look=new Look(p,Ticks,true);
            foreach (var hull in vehicles)
            {
                var team=hull.Team;
                if (!team.Hostile(unit.Side) || !hull.Mobile || hull.Airborne || team.Wiped || team.Isolated ||
                    DistanceSquared(at,WreckEdge(hull,at))>1.5f*1.5f || !look.Sees(Map,hull,retainWitness:false)) continue;
                return (hull.Key+1,hull,null);
            }
            foreach (var force in sides)
            {
                if (!Hostile(force.Side,unit.Side)) continue;
                for (int i=0;i<force.Sites.Count;i++)
                {
                    var site=force.Sites[i];
                    if (site.Type!=Works.Depot || site.Lost || !site.SeenBy(unit.Side) || site.Host?.Collapsed==true) continue;
                    if (site.Host?.Contains(at) ?? InRect(at,site.Position,site.Yaw,site.Plan.Width,site.Plan.Depth,0))
                        return (int.MaxValue-SiteKey(force.Side,i),null,site);
                }
            }
            return default;
        }

        internal const string ChargeUsed="Charge used. Get a new one at a truck or depot";
        string RaidOrder(Group unit,Vector2 at,bool apply)
        {
            var team=FieldCrew(unit);
            if (team==null) return "Select an available team on foot";
            if (team.ChargeSpent) return ChargeUsed;
            if (team.ReadyCharge(Ticks) is not Person p)
                return "The soldier with the charge has to stand still, on foot and unhurt";
            var (target,hull,depot)=RaidTarget(unit,at);
            Vector2 point;
            if (hull!=null)
            {
                if (!DoorStationary(hull.Team)) return "Wait for the vehicle to stop";
                point=hull.Position;
            }
            else if (depot!=null)
            {
                // A converted house has a door. A purpose-built depot blocks foot traffic across its whole pad.
                var local=Footprint.ToLocal(p.Position,depot.Position,depot.Yaw);
                var half=new Vector2(depot.Plan.Width,depot.Plan.Depth)*.5f;
                var edge=depot.Host?.Door ?? Footprint.ToWorld(Vector2.Max(-half,Vector2.Min(half,local)),depot.Position,depot.Yaw);
                if (!Map.Routes.Nearest(edge,Travel.Foot,out point,2) || !new Look(p,Ticks,true).Sees(Map,edge,.6f))
                    return "Nobody can see the depot from here";
            }
            else return "Choose a visible enemy vehicle or supply depot";
            if (!CanReachCharge(p,point)) return $"The soldier with the charge has to get within {DemolitionReach} m";
            if (depot?.Ammo==0) return "Depot already empty";
            foreach (var raid in raids)
                if (raid.target==target && raid.depot==depot) return "There is a charge on it already";
            if (!apply) return null;
            // The charge stays where it was set. A vehicle can drive clear during the warning.
            team.SpendCharge(Ticks);
            var placed=point.World(Map.CollisionFloor(point)+.1f);
            raids.Add((target,p,placed,ArmCharge(unit.Side,point),depot));
            int defender=depot?.Side ?? hull.Team.Side;
            if (SeenBlast(placed+Vector3.up,defender))
                Desk(defender).LogAt(Ticks,DeskUpdate.Mine,"Charge spotted / Move clear",true,point);
            return null;
        }

        int ArmCharge(int side,Vector2 at,bool bridge=false)
        {
            Desk(side).LogAt(Ticks,bridge ? DeskUpdate.Wired : DeskUpdate.Mine,
                $"{(bridge ? "Bridge wired" : "Charge set")} / Move clear in {DemolitionSeconds} seconds",true,at);
            return Ticks+DemolitionSeconds*Production.TicksPerSecond;
        }

        bool StepCharge(Person by,Vector3 at,int due)
        {
            int left=due-Ticks;
            if (left>0 && left!=Person.DiveTicks) return false;
            // A planted charge has no thrower or flight to disclose.
            var charge=new Grenade(at,at,0,due-Grenade.Life);
            if (left>0) { Scatter(charge,null); return false; }
            AllGrenades.Add(charge);
            foreach (var (side,picture) in pictures)
                if (!Hostile(side,by.Team.Side) || SeenBlast(at+Vector3.up,side)) picture.Grenades.Add(charge);
                else ++picture.UnseenBursts;
            Blast(charge,null,new HitSource(by,BattleCause.Demolition));
            return true;
        }

        internal void StepBridge()
        {
            foreach (var span in Map.Bridges)
                if (span.Fuse!=0 && StepCharge(span.Demolitionist,span.Charge,span.Fuse) && span.Open) DropBridge(span);
            for (int i=raids.Count-1;i>=0;i--)
            {
                var raid=raids[i];
                if (!StepCharge(raid.by,raid.at,raid.due)) continue;
                raids.RemoveAt(i);
                if (raid.depot is not { Lost:false, Ammo:>0 } depot || depot.Host?.Collapsed==true) continue;
                depot.Ammo=0;
                ReportStock(Of(depot.Side),depot);
                Desk(depot.Side).LogAt(Ticks,DeskUpdate.Damaged,depot.Name+" / Ammunition destroyed",true,depot.Position);
            }
        }

        internal void DamageBridges(BlastCharge charge,Vector3 impact)
        {
            foreach (var span in Map.Bridges)
            {
                if (!span.Open) continue;
                var p=impact.Ground();
                float end=Mathf.Max(0,Mathf.Abs(span.Along(p))-span.Reach);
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
            span.Demolitionist=null;
            span.FellAt=Ticks;
            Map.ChangeBridge(span);
            if (span.River==null) return;
            foreach (var p in people)
            {
                var rider=p.Aboard ? p.Carrier.Leader : p;
                if (!rider.Grounded || rider.Team.Safe || Map.Routes.Crossing(rider.Position)!=span ||
                    !span.Contains(rider.Position,span.HalfWidth) || !Map.InRiver(rider.Position)) continue;
                if (p.Aboard) p.ClearSeat();
                if (!p.Team.Stats.Human) p.Wound(true,Ticks,p.Team.Durability);
                else if (p.Health!=Condition.Dead) p.Die(Map,Ticks);
                p.Scrapped=true;
            }
        }

        internal void HashBridge(ref LanHash h)
        {
            h.Add(Bridges.Count);
            foreach (var span in Map.Bridges)
            {
                h.Add(span.Strength); h.Add(span.Temporary); h.Add(span.Fuse); h.Add(span.ArmedBy); h.Add(span.FellAt);
                if (span.Fuse!=0) h.Add(span.Charge);
            }
            if (raids.Count==0) return;
            h.Add(raids.Count);
            foreach (var raid in raids)
            {
                h.Add(raid.target); h.Add(raid.by.Key); h.Add(raid.at); h.Add(raid.due);
            }
        }
    }
}
