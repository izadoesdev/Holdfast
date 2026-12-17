#if SILTLINE_WATCH
extern alias Imported;
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Saved district IDs. Keep the two original choices at 0 and 1.
    public enum District { Alder, Frostmill, DryHollow, WhiteBasin, RedSalt }

    // A preview, a previous match and a new match can coexist while loading.
    // Keep their metre grids independent. Default construction is the original survey.
    public readonly struct FieldSize
    {
        readonly bool large;
        public FieldSize(District district) => large=district==District.RedSalt;
        public static FieldSize Standard => default;
        public int Width => large ? 1280 : 640;
        public int Height => large ? 1024 : 512;
        public Vector2 Center => new(Width*.5f,Height*.5f);
        public Vector2 Mirror(Vector2 p) => new(Width-p.x,Height-p.y);
        public bool Inside(Vector2 p,float margin=0) =>
            p.x>=margin && p.x<Width-margin && p.y>=margin && p.y<Height-margin;
        public Vector2 Clamp(Vector2 p,float margin=.5f) =>
            new(Mathf.Clamp(p.x,margin,Width-margin),Mathf.Clamp(p.y,margin,Height-margin));

        public string Grid(Vector2 at)
        {
            int column=Mathf.Clamp((int)(at.x*8/Width),0,7);
            int row=Mathf.Clamp((int)((Height-at.y)*6/Height),0,5);
            return $"{(char)('A'+column)}{row+1}";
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
        public int[] bridges, levels;
        public string roads;
        [NonSerialized] public District Id;
        public FieldSize Size => new(Id);
        public bool Winter => Id is District.Frostmill or District.WhiteBasin;
        public bool OpenCountry => Id is District.DryHollow or District.WhiteBasin;
        public bool HasRiver => middle.Length!=0;
        public string Name => Title(Id);
        public static string Title(District id) => id switch
        {
            District.Alder=>"Alder Reach", District.Frostmill=>"Frostmill",
            District.DryHollow=>"Dry Hollow", District.WhiteBasin=>"White Basin",
            District.RedSalt=>"Red Salt",
            _=>throw new ArgumentOutOfRangeException(nameof(id))
        };
        internal static readonly Vector2 Train=new(151,155), Platform=new(150,158), Tower=new(170,158.5f);
        internal static readonly Vector2 Quay=new(77.5f,154), BondStore=new(83.5f,154);
        internal static readonly Vector2 LowerLift=new(305,260), LiftTower=new(334,260), UpperLift=new(365,260);
        internal const float WharfDeck=1.32f, CraneReach=4.35f;
        // Shared by the scenery and route grid. Dimensions are the solid
        // objects only; leave the space beneath wires and overhangs open.
        internal enum Fixture { Logs, Boards, Transformer, Lorry, Estate, Saloon, Stall }
        internal static readonly (Fixture type,Vector2 at,float width,float depth,float height)[] Parcels={
            (Fixture.Logs,new(106,171),6.2f,2.8f,1.8f),
            (Fixture.Boards,new(107,176),6,2.1f,1.6f),
            (Fixture.Transformer,new(109,151),2.7f,3.2f,2.8f),
            (Fixture.Lorry,new(117,176.5f),6,2.1f,2.6f),
            (Fixture.Estate,new(146,151.3f),4.3f,1.8f,1.52f),
            (Fixture.Saloon,new(155,151.3f),4.3f,1.8f,1.4f),
            (Fixture.Estate,new(174,151.3f),4.3f,1.8f,1.52f),
            (Fixture.Stall,new(155.6f,165.2f),3.4f,1.7f,2.4f),
            (Fixture.Stall,new(175,165.2f),3.4f,1.7f,2.4f)
        };
        internal static readonly Vector2[] PowerLine={
            new(109,153.4f),new(109,161),new(110.5f,172),new(110.5f,178.5f),new(124,178.5f)
        };

        // Survey chainage (west to east), northing and finished bed height.
        // The river span and the station throat must each be straight and level.
        internal const int WestPier=55, EastPier=79;
        static readonly Vector3[] survey={
            new(0,151,1.57f),new(WestPier,174,3.45f),new(EastPier,174,3.45f),
            new(118,161,3.86f),new(140,155,2.45f),new(161,155,2.45f),
            new(185,155,1.48f),new(234,140,.57f),new(272,152,1.54f),
            new(305,146,3.06f),new(344,157,1.35f),new(405,185,.72f),
            new(444,182,2.43f),new(480,179,1.04f),new(546,153,3.7f),
            new(596,174,4.16f),new(FieldSize.Standard.Width,170,3.2f)
        };

        internal static Vector3 Railway(float x)
        {
            int i=1;
            while (i<survey.Length-1 && x>survey[i].x) ++i;
            var a=survey[i-1];
            var b=survey[i];
            float t=Mathf.InverseLerp(a.x,b.x,x);
            return new Vector3(x,Mathf.Lerp(a.z,b.z,t),Mathf.SmoothStep(a.y,b.y,t));
        }

        internal static readonly RectInt[] Streets={
            new(139,146,48,4),new(126,160,61,4),new(162,132,4,46),
            new(183,146,4,33),new(126,141,4,40),new(114,140,16,4),
            new(294,258,8,4),new(347,258,14,4)
        };

        // Only the surveyed station streets have signals. The baked district
        // roads also meet the track and get planked sleepers along the line.
        internal const float CrossingSetback=2.5f;
        internal static readonly RectInt[] StationCrossings=Array.FindAll(Streets,street=>
            street.Contains(Vector2Int.FloorToInt(Railway(street.center.x).Ground())));

        // Batch editors and grouped captures have fixed inputs for the life
        // of the process. Keep the decoded survey private. Tests legitimately
        // flatten terrain, remove props and change roads on their own copy.
#if !SILTLINE_WATCH
        static Vale batchSurvey;
#endif
        public static Vale Load(bool winter=false) => Load(winter ? District.Frostmill : District.Alder);

        public static Vale Load(District id)
        {
#if !SILTLINE_WATCH
            bool grouped=Application.isBatchMode && (Application.isEditor || SavedOptions.Flag("-siltline-scenarios"));
            if (grouped && id==District.Alder) return (batchSurvey??=ReadSurvey(id)).CopySurvey();
#endif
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
            string path=id==District.Alder ? "Field/Vale" : "Field/"+id;
#if SILTLINE_WATCH
            // JsonUtility only recognizes nested Prop records registered during
            // import. Decode with the editor's type, then run the new game code.
            // Use the host cache only for Alder. Other districts need raw data
            // so station and district setup run in the current assembly.
            var data=id!=District.Alder ? JsonUtility.FromJson<Imported::Siltline.Vale>(Resources.Load<TextAsset>(path).text)
                            : Imported::Siltline.Vale.Load();
            var map=new Vale { home=data.home, relays=data.relays, middle=data.middle, halfWidth=data.halfWidth,
                bridges=data.bridges, levels=data.levels, roads=data.roads, props=Array.ConvertAll(data.props,
                    p=>new Prop { model=p.model,variety=p.variety,x=p.x,z=p.z,size=p.size,yaw=p.yaw,radius=p.radius }) };
#else
            var map=JsonUtility.FromJson<Vale>(Resources.Load<TextAsset>(path).text);
#endif
            map.Id=id;
            if (map.levels.Length!=(map.Size.Width+1)*(map.Size.Height+1) ||
                (map.HasRiver ? map.middle.Length!=map.Size.Height+1 : map.bridges.Length!=0 || !(map.OpenCountry || id==District.RedSalt)) ||
                map.halfWidth.Length!=map.middle.Length)
                throw new InvalidOperationException("Wrong terrain dimensions in "+path);
            if (id==District.Frostmill) map.BuildStation();
            if (map.HasRiver) Architecture.Populate(map);
            return map;
        }

        // SnowCover still contains the crowns of trees removed by the survey.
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

        void BuildStation()
        {
            var lanes=Convert.FromBase64String(roads);
            int stride=Size.Width+1;
            var lots=new List<Prop>(props.Length);
            var trees=new List<Prop>();
            foreach (var p in props)
            {
                bool tree=Battlefield.Tree(p.model);
                if ((tree || p.model=="Stone") &&
                    ((p.x>289 && p.x<376 && Mathf.Abs(p.z-LowerLift.y)<7) ||
                     (p.x>73 && p.x<199 && p.z>126 && p.z<182) ||
                     Mathf.Abs(p.z-Railway(p.x).z)<4))
                {
                    if (tree) trees.Add(p);
                }
                else lots.Add(p);
            }
            SurveyClearedTrees=trees;
            foreach (var street in Streets)
            for (int z=street.yMin;z<street.yMax;z++)
            for (int x=street.xMin;x<street.xMax;x++)
            {
                int i=z*Size.Width+x;
                lanes[i>>3]|=(byte)(1<<(i&7));
            }
            void Lot(string model,int x,int z,int yaw)
            {
                bool works=model=="Hangar";
                lots.Add(new Prop{model=model,x=x,z=z,yaw=yaw,size=1,radius=works?5.6f:3.7f});
                int pad=works?7:4;
                int height=levels[z*stride+x];
                for (int j=-4;j<=4;j++)
                for (int i=-pad;i<=pad;i++) levels[(z+j)*stride+x+i]=height;
            }
            // Freight sheds face the market lane. Two-storey terraces face
            // each other across High Street, leaving a square at its bend.
            Lot("Hangar",118,153,-90);
            Lot("Hangar",118,169,-90);
            Lot("Mill",150,141,180);
            Lot("Farm",158,141,180);
            Lot("Farm",171,141,180);
            Lot("Mill",179,142,180);
            Lot("Farm",136,169,90);
            Lot("Mill",120,135,180);
            Lot("Barn",193,167,90);
            Lot("Mill",144,169,0);
            Lot("Farm",152,169,0);
            Lot("Farm",171,169,0);
            Lot("Mill",179,169,0);
            // The square and market have their own footprints. Keep the
            // roadside firs in the normal, clearable growth index.
            lots.Add(new Prop{model="Landmark",variety="ClockHall",x=159,z=169,yaw=0,size=.85f,radius=3});
            // A level rail bed between the two road crossings. Feather
            // the embankment to meet the original grade at both ends.
            for (int z=151;z<=160;z++)
            for (int x=136;x<=165;x++)
            {
                int i=z*stride+x;
                float fade=Mathf.Min(Mathf.InverseLerp(136,141,x),Mathf.InverseLerp(165,160,x))*
                    Mathf.Min(Mathf.InverseLerp(151,154,z),Mathf.InverseLerp(160,159,z));
                levels[i]=Mathf.RoundToInt(Mathf.Lerp(levels[i],245,fade));
            }
            // Feather cuttings and embankments into the same height grid
            // used for walking and construction. Leave the river bed intact.
            for (int x=0;x<=Size.Width;x++)
            {
                if (x>WestPier && x<EastPier) continue;
                var rail=Railway(x);
                for (int z=Mathf.FloorToInt(rail.z)-6;z<=rail.z+6;z++)
                {
                    int i=z*stride+x;
                    float weight=Mathf.InverseLerp(6,2.1f,Mathf.Abs(z-rail.z));
                    levels[i]=Mathf.RoundToInt(Mathf.Lerp(levels[i],rail.y*100,weight));
                }
            }
            // Match the warehouse sill to the apron without raising the
            // riverbed beneath the jetty or disturbing the road to the east.
            for (int z=148;z<=160;z++)
            for (int x=77;x<=87;x++)
            {
                int i=z*stride+x;
                float w=Mathf.Min(Mathf.Clamp01((x-77)*.5f),Mathf.Clamp01((87-x)*.5f));
                w*=Mathf.Clamp01((6-Mathf.Abs(z-154))*.5f);
                levels[i]=Mathf.RoundToInt(Mathf.Lerp(levels[i],WharfDeck*100,w));
                if (x<=80) levels[i]=Mathf.Min(levels[i],Mathf.RoundToInt((WharfDeck-.16f)*100));
            }
            foreach (var terminal in new[]{LowerLift,UpperLift})
            {
                int cx=(int)terminal.x,cz=(int)terminal.y;
                int height=levels[cz*stride+cx];
                for (int j=-6;j<=6;j++)
                for (int i=-6;i<=6;i++)
                {
                    int index=(cz+j)*stride+cx+i;
                    float blend=Mathf.InverseLerp(6,4,Mathf.Max(Mathf.Abs(i),Mathf.Abs(j)));
                    levels[index]=Mathf.RoundToInt(Mathf.Lerp(levels[index],height,blend));
                }
            }
            lots.Add(new Prop{model="Stores",x=112,z=158,yaw=-90,size=1,radius=1.7f});
            lots.Add(new Prop{model="Waypost",variety="Fingerpost",x=166.8f,z=150.7f,size=1,radius=-1});
            lots.Add(new Prop{model="Waypost",x=140,z=163,size=1,radius=-1});
            void Fir(float x,float z,float size) => lots.Add(new Prop{
                model="Fir0",variety="Spruce",x=x,z=z,size=size,yaw=x*17%360
            });
            Fir(143,143,.9f);
            Fir(141,151.8f,.76f);
            Fir(160,159,.95f);
            Fir(168.5f,144,.68f);
            Fir(179.4f,151.6f,.82f);
            Fir(147.8f,165.5f,.72f);
            Fir(167.5f,165.4f,.88f);
            Fir(123,164,.81f);
            Fir(112,165,.67f);
            foreach (var lot in Parcels)
            {
                int cx=Mathf.RoundToInt(lot.at.x),cz=Mathf.RoundToInt(lot.at.y);
                int h=levels[cz*stride+cx];
                for (int z=Mathf.FloorToInt(lot.at.y-lot.depth*.5f);z<=Mathf.CeilToInt(lot.at.y+lot.depth*.5f);z++)
                for (int x=Mathf.FloorToInt(lot.at.x-lot.width*.5f);x<=Mathf.CeilToInt(lot.at.x+lot.width*.5f);x++)
                    levels[z*stride+x]=h;
            }
            props=lots.ToArray();
            roads=Convert.ToBase64String(lanes);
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
        public readonly Vector3 Origin;
        public readonly int Tick,Side;
        readonly Vector3 center;
        readonly float radiusSquared,density;

        internal SmokeCloud(Vector3 origin,int tick,int side,int now) : this()
        {
            Origin=origin;
            Tick=tick;
            Side=side;
            center=Center(now);
            float r=Radius(now);
            radiusSquared=r*r;
            density=r>0 ? Opacity(now)/radiusSquared : 0;
        }

        public float Radius(float tick) => Mathf.SmoothStep(0,4,(tick-Tick)/48);
        public float Opacity(float tick) => Mathf.SmoothStep(0,1,(tick-Tick)/22)*
            Mathf.SmoothStep(0,1,(Tick+Lifetime-tick)/100);
        public Vector3 Center(float tick) => Origin+Vector3.up*(Radius(tick)*.41f)+
            Battlefield.Breeze*(Mathf.Max(0,tick-Tick)*Skirmish.Step*.21f);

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
        public readonly Routes Routes;
        public readonly List<(Vector2 a, Vector2 b)> Cuts = new List<(Vector2, Vector2)>();
        internal readonly List<TrenchHub> TrenchHubs = new();
        internal TrenchBanks Banks { get; private set; }
        internal void AddHub(TrenchHub hub)
        {
            TrenchHubs.Add(hub);
            Banks?.Connect(hub);
        }
        public readonly List<Structure> Structures = new List<Structure>();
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
            internal readonly bool Blocks(Battlefield map,double low,Vector3 a,Vector3 b,Structure from,Structure into,ref Structure tested,
                SurveyMask survey=null)
            {
                foreach (var wall in Walls)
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
                        if (survey!=null && survey.Unpublished(wall.bag)) continue;
                        if (ShotPath.CrossesBag(map,wall.bag,a,b)) return true;
                        continue;
                    }
                    if (room==from || room==into || room==tested) continue;
                    // Test the entire ray once, even when a breach spans several grid cells.
                    tested=room;
                    if (ShotPath.Crosses(map,room,a,b)) return true;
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
            internal void RefreshBank(TrenchBanks.Cut cut,bool keep)
            {
                for (int i=0;i<Walls.Length;i++)
                {
                    if (Walls[i].bank!=cut) continue;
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
        readonly SightCell[] sight;
        readonly int[] sightEdits;
        int sightRevision=1,shellRevision=1;
        internal int SightRevision => sightRevision;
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
            int x=cell%Width,z=cell/Width;
            sightEdits[SightBlock(x,z)]=NextSightRevision();
            tileTops[Tile(x,z)]=float.PositiveInfinity;
            return ref sight[cell];
        }
        readonly ushort[,] fences;
        // Remaining scenery a job can clear, by 16 m cell, so starting a job
        // looks only at the ground round it, never at every tuft on the map.
        const int GrowthCell = 16;
        int GrowthColumns => Width/GrowthCell;
        readonly List<Vale.Prop>[] growth;
        readonly List<Structure>[] shotCells;
        readonly List<Structure> shotCandidates=new();
        (int x0,int z0,int x1,int z1,int count) shotBounds;
        int indexedStructures;
        float shotReach;
        internal readonly List<(Vale.Prop prop,int tick,int side,Vector2 direction)> Cleared = new();
        internal static bool Tree(string model) => model.StartsWith("Fir",StringComparison.Ordinal) ||
            model.StartsWith("Aspen",StringComparison.Ordinal);
        readonly bool[,] cover;
        readonly byte[] roads;
        int Stride => Width+1;
        readonly float[] surface;
        // The highest the ground can stand anywhere in each one-metre cell: its
        // highest corner or a bridge deck, plus the most a trench's spoil
        // raises it. A sight line above it needs no exact height there.
        const float Spoil = .23f;
        const int TileShift=2, TileSize=1<<TileShift;
        readonly bool[] dugTiles;
        readonly float[] tileTops;
        readonly bool[] crossingRows;
        readonly int tileColumns;
        int Tile(int x,int z) => (z>>TileShift)*tileColumns+(x>>TileShift);

        // Cell ceilings already include the full spoil allowance. Only edits
        // to scenery and walls can change a tile's bound, in either direction.
        float RefreshTop(int x,int z)
        {
            float high=float.NegativeInfinity;
            for (int j=z;j<z+TileSize;++j)
            for (int i=x;i<x+TileSize;++i)
                high=Mathf.Max(high,sight[j*Width+i].Top);
            tileTops[Tile(x,z)]=high;
            return high;
        }

        // A half-metre sampling lattice is shared by the terrain mesh and the movement model.
        readonly float[,] brush;
        bool hasExcavation;

        public Battlefield(Vale layout)
        {
            Layout = layout;
            Size=layout.Size;
            Routes=new Routes(Size);
            tileColumns=Width/TileSize;
            int tileCount=tileColumns*(Height/TileSize);
            sight=new SightCell[Width*Height];
            fences=new ushort[Width*2,Height*2];
            growth=new List<Vale.Prop>[GrowthColumns*(Height/GrowthCell)];
            sightEdits=new int[growth.Length];
            shotCells=new List<Structure>[growth.Length];
            cover=new bool[Width*2,Height*2];
            surface=new float[Stride*(Height+1)];
            dugTiles=new bool[tileCount];
            tileTops=new float[tileCount];
            crossingRows=new bool[Height];
            brush=new float[Width * 2 + 1, Height * 2 + 1];
            foreach (int bridge in layout.bridges)
                for (int row=Mathf.Max(0,bridge-5);row<=Mathf.Min(Height-1,bridge+4);row++)
                    crossingRows[row]=true;
            if (!string.IsNullOrEmpty(layout.roads))
            {
                roads=Convert.FromBase64String(layout.roads);
                if (roads.Length!=(Width*Height+7)/8) throw new ArgumentException("Road mask does not match the battlefield");
            }
            for (int z = 0; z <= Height; ++z)
            for (int x = 0; x <= Width; ++x)
            {
                surface[z*Stride+x] = layout.levels[z*Stride+x]*.01f;
                if (x>=Width || z>=Height || !layout.HasRiver) continue;
                var point=new Vector2(x+.5f,z+.5f);
                float bank=Shore(point);
                // Side rails continue over dry land. Enter a bridge via its
                // ends, not through the truss just before the waterline.
                if ((bank<.52f || Bridge(point,3.75f)) && !Bridge(point,2.5f))
                    Routes.Block(point,.51f,Travel.Foot);
                if ((bank<1.24f || Bridge(point,4.5f)) && !Bridge(point,1.75f))
                    Routes.Block(point,.51f,Travel.Wheel);
            }
            for (int z = 0; z < Height; ++z)
            for (int x = 0; x < Width; ++x)
            {
                int i=z*Stride+x;
                float high = Mathf.Max(Mathf.Max(surface[i],surface[i+1]),Mathf.Max(surface[i+Stride],surface[i+Stride+1]));
                // Gradient of the bilinear ground at the cell centre. A
                // surfaced road or a level bridge replaces the soil below.
                float dx=surface[i+1]-surface[i]+surface[i+Stride+1]-surface[i+Stride];
                float dz=surface[i+Stride]-surface[i]+surface[i+Stride+1]-surface[i+1];
                if (dx*dx+dz*dz>4*.32f*.32f)
                {
                    var point=new Vector2(x+.5f,z+.5f);
                    if (!OnRoad(point) && !Bridge(point)) Routes.Steep(x,z);
                }
                foreach (int crossing in layout.bridges)
                    if (Mathf.Abs(z+.5f-crossing)<BridgeWidth+.5f && Mathf.Abs(x+.5f-layout.middle[crossing])<=BridgeReach+.5f)
                        high = Mathf.Max(high,DeckHeight);
                sight[z*Width+x] = new SightCell(high+Spoil);
            }
            BlockSite(layout.home, 6);
            BlockSite(Size.Mirror(layout.home), 6);
            for (int i=2;i<layout.Armies;i++)
                BlockSite(Skirmish.Home(layout,MatchRules.SideAt(i)),6);
            BlockSite(layout.home + new Vector2(3,-7.6f),1.37f,1.32f);
            BlockSite(layout.home + new Vector2(-8,2),1.37f,1.32f);
            for (int i=0;i<layout.relays.Length;i++) BlockSite(layout.relays[i],3.6f,footprint:i==0 || i==2);
            if (layout.Id==District.Frostmill)
            {
                BlockRect(Vale.Train,0,18,2.6f,4);
                BlockRect(Vale.Platform,0,13,2.6f,4.4f);
                BlockSite(Vale.Tower,2.45f,11);
                BlockRect(Vale.Quay,0,5,12,1.65f);
                BlockSite(Vale.Quay,1.15f,7);
                BlockRect(Vale.BondStore,0,4.8f,7.6f,4.8f);
                BlockRect(Vale.LowerLift,0,7,8,9);
                BlockRect(Vale.UpperLift,0,7,8,9);
                BlockSite(Vale.LiftTower,1.24f,10);
                foreach (var lot in Vale.Parcels)
                    BlockRect(lot.at,0,lot.width,lot.depth,lot.height);
                foreach (var pole in Vale.PowerLine) BlockSite(pole,.18f,7.6f);
                // The high span is rail-only, not another road bridge.
                BlockRect(Vale.Railway(67).Ground(),0,Vale.EastPier-Vale.WestPier,3.8f,4);
            }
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
                if (prop.radius > 0)
                {
                    BlockSite(prop.Point,prop.radius,prop.radius > 2 ? 4.6f : 1.15f,Structure.Enterable(prop.model));
                    continue;
                }
                bool rock = prop.model == "Stone";
                BlockSite(prop.Point, rock ? 1.7f * prop.size : .55f, rock ? 1.9f*prop.size : 5.4f*prop.size);
            }
            // The two search sites stand on the outer relays.
            bool desert=layout.Id==District.RedSalt;
            Structures.Add(new Structure(0,"Farm",desert ? "Well House" : "Orchard",layout.relays[0],12,3.6f,Routes));
            Structures.Add(new Structure(1,"Mill",desert ? "Salt Works" : "Sawmill",layout.relays[2],-34,3.6f,Routes));
            foreach (var prop in enterable)
            {
                Structures.Add(new Structure(Structures.Count,prop.model,null,
                    prop.Point,prop.yaw,prop.radius,Routes));
            }
            // Label connected ground once, after every rotated footprint is solid.
            // On a clear plateau the nearest free cells around the FOB tie.
            // Give each route the same inward-facing start on its own apron.
            aprons=new Vector2[layout.Armies];
            var apron=layout.home;
            if (!layout.HasRiver) apron+=(Size.Mirror(apron)-apron).normalized*8;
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
            for (int z=0;z<Height;z+=TileSize)
            for (int x=0;x<Width;x+=TileSize)
                RefreshTop(x,z);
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
                if (!remove) MarkCanopy(prop);
            }
            else if (prop.model=="SplitRail")
            {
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
            if (job.Building!=null) return;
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
                    if (Tree(prop.model)) felled.Add(prop);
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
                    if ((int)prop.x==x && (int)prop.z==z && Tree(prop.model)) MarkCanopy(prop);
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
            Courses.Add(boxes,groups.Count*6<boxes.Length ? groups.ToArray() : null);
        }

        // The grid stores the maximum envelope. Damage changes the solids inside it.
        internal void Silhouette(Structure b)
        {
            if (b.Model=="Outpost" || b.SightMap==this) return;
            b.SightMap=this;
            if (b.CanAdapt && Architecture.Shell(b.Model) is { } shell)
            {
                IndexCourses(shell.intact);
                IndexCourses(shell.damaged);
                IndexCourses(shell.rooms);
                IndexCourses(shell.bags);
                IndexCourses(shell.boards);
            }
            var wall=new[]{(building:b,top:Natural(b.Center)+b.Height+.01f,bag:-1,bank:(TrenchBanks.Cut)null)};
            foreach (var point in b.FootprintCells(ShotPath.ShellMargin(b)))
            {
                if (!Size.Inside(point)) continue;
                EditSight((int)point.y*Width+(int)point.x).AddWall(wall);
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
            foreach (int index in cut.Cells) EditSight(index).RefreshBank(cut,bankCells.Remove(index));
            cut.Cells.Clear();
            cut.Cells.AddRange(nextBankCells);
            if (bankCells.Count==0) return;
            foreach (int index in cut.Cells)
                if (bankCells.Contains(index)) EditSight(index).AddWall(cut.Wall);
        }

        public void Rubble(Structure b) => Silhouette(b);

        public void BlockSite(Vector2 center, float radius, float high = 3.3f, bool footprint=false)
        {
            Routes.Block(center, radius + .55f, Travel.Foot);
            Routes.Block(center, radius + 1.68f, Travel.Wheel);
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

        // A building's rectangle: people can't walk through it, vehicles keep further
        // off, and it hides what is behind it up to its height.
        public void BlockRect(Vector2 center, float yaw, float width, float depth, float high = 3.3f,bool footprint=false) =>
            SiteCells(center,yaw,width,depth,high,null,footprint);

        // Owned by the view. A shadow on empty ground would disclose a private work.
        internal sealed class SurveyMask
        {
            readonly Battlefield map;
            internal readonly BitArray Sites;
            readonly (int index,int scan,bool hidden)[] bags=new (int,int,bool)[1024];
            IReadOnlyList<Force> armies;
            int viewer,sites,missing,walls,scan;

            internal SurveyMask(Battlefield map)
            {
                this.map=map;
                Sites=new BitArray(map.Width*map.Height);
            }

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
                sites=total;
                missing=hidden;
                Sites.SetAll(false);
                for (int i=0;i<forces.Count;i++)
                {
                    if (forces[i].Side==side) continue;
                    foreach (var site in forces[i].Sites)
                        if (!site.SeenBy(side) && site.Host==null)
                            map.SiteCells(site.Position,site.Yaw,site.Plan.Width,site.Plan.Depth,0,Sites);
                }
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

        void SiteCells(Vector2 center,float yaw,float width,float depth,float high,BitArray mask,bool footprint=false)
        {
            float top = Natural(center)+high;
            for (float z = -depth*.5f; z <= depth*.5f+.01f; z += .7f)
            for (float x = -width*.5f; x <= width*.5f+.01f; x += .7f)
            {
                var p = Footprint.ToWorld(new Vector2(x,z),center,yaw);
                if (!Size.Inside(p)) continue;
                int index=(int)p.y*Width+(int)p.x;
                if (mask!=null) { mask[index]=true; continue; }
                Routes.Block(p,.75f,Travel.Foot);
                Routes.Block(p,1.9f,Travel.Wheel);
                if (footprint) continue;
                ref var cell=ref EditSight(index);
                cell.Silhouette=Mathf.Max(cell.Silhouette,top);
            }
        }

        public bool Rail(Vector2 p) => Size.Inside(p) && RailInside(p);
        bool RailInside(Vector2 p) => fences[(int)(p.x*2),(int)(p.y*2)]!=0;

        public bool CrossesRail(Vector2 p,Vector2 travel)
        {
            if (Rail(p)) return true;
            for (int i=1;i<=5;i++)
                if (Rail(p+travel*(i*.2f))) return true;
            return false;
        }

        public bool AtEdge(Vector2 p) => Sheltered(p) || NearBarrier(p);

        internal bool OnRoad(Vector2 p)
        {
            if (roads==null || !Size.Inside(p)) return false;
            int cell=(int)p.y*Width+(int)p.x;
            return (roads[cell>>3] & (1<<(cell&7)))!=0;
        }

        internal bool NearBarrier(Vector2 p)
        {
            // The margin covers all eight probes, even at the map corners.
            if (!Size.Inside(p,1.4f)) return false;
            if (RailInside(p+Vector2.right*.85f) || RailInside(p-Vector2.right*.85f) ||
                RailInside(p+Vector2.up*.85f) || RailInside(p-Vector2.up*.85f)) return true;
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
                    if (walking && (other.Destination-point).sqrMagnitude<rangeSquared)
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
        (int routes,int cuts,int cleared) refugeRevision;

        // Only foot obstacles, newly dug floor and cleared rails change the
        // terrain test. A new tick or a moving neighbour doesn't change it.
        internal (int routes,int cuts,int cleared) RefugeTerrain =>
            (Routes.RevisionOf(Travel.Foot),Cuts.Count,Cleared.Count);

        internal bool RefugeChanged(Vector2 at,(int routes,int cuts,int cleared) since)
        {
            var now=RefugeTerrain;
            if (since.routes!=now.routes || since.cleared!=now.cleared) return true;
            // A crew can extend a trench every metre. Only wake a failed
            // search if the new floor could be in its reach.
            for (int i=since.cuts;i<now.cuts;i++)
            {
                var (a,b)=Cuts[i];
                if (DistanceToLine(at,a,b)<=RefugeReach+TrenchFloorRadius) return true;
            }
            return false;
        }

        internal bool RefugeGround(Vector2 p,out bool shelter,out bool floor)
        {
            shelter=floor=false;
            if (!Routes.Free(p,Travel.Foot) || RailInside(p)) return false;
            shelter=Sheltered(p,out floor);
            return shelter ? floor || CutWeight(p)<=1.09f : NearBarrier(p) && Shore(p)>1.8f;
        }

        internal Vector2 Refuge(Person walker,int tick,out List<Vector2> detour)
        {
            var revision=RefugeTerrain;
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
                if (!RefugeGround(p,out bool shelter,out bool floor))
                {
                    // A sample on the wall projects to the walker's side.
                    if (!Routes.ByWall(center)) rejected=cell;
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
        internal float SightBase(Vector2 point,Structure room) =>
            room is { FixedDeck:true } ? Natural(room.Center) :
            room?.Model=="Outpost" ? ImpactFloor(point) : Elevation(point);

        // Trace from the lower end so terrain and haze agree on the return view.
        static bool ReverseSight(Vector2 a,float start,Vector2 b,float end) =>
            start>end || start==end && (a.x>b.x || a.x==b.x && a.y>b.y);

        // Only live observations see the haze. Static map queries (road
        // planning, solid obstructions, etc.) keep using ClearView.
        internal bool ClearSight(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from=null,Structure into=null,
            SurveyMask survey=null)
        {
            // A moving cloud changes the haze, not the solid terrain underneath.
            if (survey!=null)
            {
                if (!Size.Inside(a) || !Size.Inside(b)) return false;
                float start=SightBase(a,from)+aHeight, end=SightBase(b,into)+bHeight;
                if (!ClearCells(a,start,b,end,from,into,survey:survey)) return false;
                return Smoke.Count==0 || ClearSmoke(a.World(start),b.World(end));
            }
            if (!ClearView(a,aHeight,b,bHeight,from,into)) return false;
            if (Smoke.Count==0) return true;
            var eye=a.World(SightBase(a,from)+aHeight);
            var point=b.World(SightBase(b,into)+bHeight);
            return ClearSmoke(eye,point);
        }

        internal bool ClearSmoke(Vector3 eye,Vector3 point)
        {
            if (ReverseSight(eye.Ground(),eye.y,point.Ground(),point.y)) (eye,point)=(point,eye);
            const float obscured=1.55f;
            var line=point-eye;
            float length=line.magnitude;
            if (length<=obscured) return true;
            var dir=line/length;
            float depth=0;
            foreach (var cloud in Smoke)
            {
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
        struct SightLine
        {
            public int Revision,Blocker;
            public Vector2 A, B;
            public float HeightA, HeightB;
            public Structure From, Into;
            public bool Clear;
        }
        const int SightBuckets=512;
        readonly SightLine[] sightLines=new SightLine[SightBuckets*2];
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
            int blocker=0;
            return ClearGroundSight(a,aHeight,aBase,b,bHeight,bBase,ref blocker);
        }

        internal bool ClearGroundSight(Vector2 a,float aHeight,float aBase,Vector2 b,float bHeight,float bBase,ref int blocker) =>
            CachedView(a,aHeight,b,bHeight,null,null,true,aBase,bBase,ref blocker) &&
            (Smoke.Count==0 || ClearSmoke(a.World(aBase+aHeight),b.World(bBase+bHeight)));

        public bool ClearView(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from=null,Structure into=null)
        {
            int blocker=0;
            return CachedView(a,aHeight,b,bHeight,from,into,false,0,0,ref blocker);
        }

        bool CachedView(Vector2 a,float aHeight,Vector2 b,float bHeight,Structure from,Structure into,
            bool sampled,float aBase,float bBase,ref int blocker)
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
            // The map width is a multiple of 128. Fold the high bits back in
            // so parallel streets do not all alias the same few cache entries.
            int hash=(first*397)^second;
            int bucket=(hash^(hash>>9))&(SightBuckets-1);
            bool Matches(in SightLine entry) => entry.A.Equals(a) && entry.B.Equals(b) &&
                entry.HeightA==aHeight && entry.HeightB==bHeight && entry.From==from && entry.Into==into;
            int recent=bucket*2+recentSight[bucket];
            bool match=Matches(in sightLines[recent]);
            if (!match)
            {
                recentSight[bucket]^=1;
                recent^=1;
                match=Matches(in sightLines[recent]);
            }
            ref var line=ref sightLines[recent];
            if (match && SightCurrent(ref line))
            {
                blocker=line.Blocker;
                return line.Clear;
            }
            ++SightTraces;
            if (!sampled)
            {
                aBase=SightBase(a,from);
                bBase=SightBase(b,into);
            }
            line=new SightLine { Revision=sightRevision, A=a, B=b, HeightA=aHeight, HeightB=bHeight,
                From=from, Into=into, Blocker=blocker };
            line.Clear=ClearViewAt(a,aBase+aHeight,b,bBase+bHeight,SightDensity,from,into,recent);
            blocker=line.Blocker;
            return line.Clear;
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
            Structure tested=null;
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
                ref readonly var cell=ref sight[(int)y*Width+(int)x];
                if (cell.Top<=h) continue;
                var p=new Vector2((float)x,(float)y);
                if (cell.Walls!=null && cell.Blocks(this,h,a.World(start),b.World(end),from,into,ref tested)) return false;
                if (cell.Obstacle>h && !AtWindow(from,p) && !AtWindow(into,p)) return false;
                if (cell.Ceiling > h && Elevation(p) > h) return false;
            }
            return true;
        }

        enum SightLayer { All, Terrain, Walls }

        internal bool AboveGround(Vector3 a,Vector3 b) =>
            ClearCells(a.Ground(),a.y,b.Ground(),b.y,null,null,SightLayer.Terrain);

        internal bool ClearWalls(Vector3 a,Vector3 b) =>
            ClearCells(a.Ground(),a.y,b.Ground(),b.y,null,null,SightLayer.Walls);

        // A ceiling for vertical traces. Only the narrow phase decides contact.
        internal float WallTop(Vector2 at)
        {
            if (!Size.Inside(at)) return float.NegativeInfinity;
            ref readonly var cell=ref sight[(int)at.y*Width+(int)at.x];
            return cell.Walls!=null ? cell.Top : float.NegativeInfinity;
        }

        bool ClearCells(Vector2 a,float start,Vector2 b,float end,Structure from,Structure into,SightLayer layer=SightLayer.All,
            int slot=-1, SurveyMask survey=null)
        {
            if (ReverseSight(a,start,b,end))
            {
                (a,b)=(b,a);
                (start,end)=(end,start);
            }
            double dx=(double)b.x-a.x, dz=(double)b.y-a.y, rise=(double)end-start;
            double CrossX(double edge) => dx==0 ? double.PositiveInfinity : (edge-a.x)/dx;
            double CrossZ(double edge) => dz==0 ? double.PositiveInfinity : (edge-a.y)/dz;
            Vector2 Point(double t) => new((float)(a.x+dx*t),(float)(a.y+dz*t));
            double HeightAt(double t) => start+rise*t;
            int width=Width;
            int cellX=(int)a.x, cellZ=(int)a.y;
            double nextX=0, nextZ=0;
            Structure tested=null;
            if (slot>=0)
            {
                int hint=sightLines[slot].Blocker;
                if (hint>0 && hint<=sight.Length && StillBlocked(hint-1)) return false;
                sightLines[slot].Blocker=0;
            }
            return Walk(cellX&~(TileSize-1),cellZ&~(TileSize-1),TileSize,0,1);

            // A previous obstruction is only a place to look. Clip the new ray
            // with the same double crossings and half-open cells as Walk.
            bool StillBlocked(int index)
            {
                ref readonly var cell=ref sight[index];
                if (cell.Top<=start) return false;
                int z=index/width, x=index-z*width;
                double enter=0,leave=1;
                if (dx==0)
                {
                    if (x!=cellX) return false;
                }
                else
                {
                    enter=Math.Max(enter,CrossX(dx>0 ? x : x+1));
                    leave=Math.Min(leave,CrossX(dx>0 ? x+1 : x));
                }
                if (dz==0)
                {
                    if (z!=cellZ) return false;
                }
                else
                {
                    enter=Math.Max(enter,CrossZ(dz>0 ? z : z+1));
                    leave=Math.Min(leave,CrossZ(dz>0 ? z+1 : z));
                }
                if (leave<=enter) return false;
                double low=HeightAt(enter);
                return cell.Top>low && !ClearCell(in cell,x,z,low,enter,leave);
            }

            bool Walk(int x,int z,int size,double enter,double stop)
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
                            ref readonly var cell=ref sight[z*width+x];
                            if (cell.Top>low)
                            {
                                // An unobstructed shell was checked against the whole ray.
                                bool skip=cell.Ceiling<=low && cell.Obstacle<=low &&
                                    (layer==SightLayer.Terrain || tested!=null &&
                                     cell.Walls is { Length:1 } && cell.Walls[0].building==tested);
                                if (!skip && !ClearCell(in cell,x,z,low,enter,leave))
                                {
                                    if (slot>=0) sightLines[slot].Blocker=z*width+x+1;
                                    return false;
                                }
                            }
                        }
                        else
                        {
                            float top=tileTops[Tile(x,z)];
                            if (survey==null && top==float.PositiveInfinity) top=RefreshTop(x,z);
                            // Resume from the last cell, clamped past any skipped tiles.
                            // Rounding the entry point could miss a sliver at a corner.
                            if (top>low && !Walk(Mathf.Clamp(cellX,x,x+size-1),Mathf.Clamp(cellZ,z,z+size-1),
                                1,enter,leave)) return false;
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

            bool ClearCell(in SightCell cell,int x,int z,double low,double enter,double stop)
            {
                float top=layer==SightLayer.All ? cell.Obstacle : float.NegativeInfinity;
                if (survey!=null && top>low && survey.Sites[z*Width+x]) top=cell.Canopy;
                if (top>low && from==null && into==null) return false;
                if (layer!=SightLayer.Terrain && cell.Walls!=null &&
                    cell.Blocks(this,low,a.World(start),b.World(end),from,into,ref tested,survey)) return false;
                if (layer==SightLayer.Walls) return true;
                // Check walls and openings up to the cell exit even when the ground is split.
                Vector2 Below(float height) => Point(HeightAt(stop)<=height ? stop : (height-(double)start)/rise);
                bool cut=hasExcavation && cell.Ceiling>low && dugTiles[Tile(x,z)];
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
                        // half a metre. A bridge replaces the bed only inside its deck.
                        void Split(double t) { if (t>enter && t<leave) leave=t; }
                        if (cut)
                        {
                            Split(halfX);
                            Split(halfZ);
                        }
                        if (crossingRows[z])
                            foreach (int row in Layout.bridges)
                            {
                                double center=Layout.middle[row];
                                Split(CrossX(center-BridgeReach));
                                Split(CrossX(center+BridgeReach));
                                Split(CrossZ(row-BridgeWidth));
                                Split(CrossZ(row+BridgeWidth));
                            }
                        bool deck=crossingRows[z] && Bridge(Point((enter+leave)*.5));
                        if (!ClearGround(enter,leave,cut,deck)) return false;
                    }
                    if (leave==stop) return true;
                    enter=leave;
                    low=HeightAt(enter);
                } while (cell.Top>low);
                return true;
            }

            bool ClearGround(double lo,double hi,bool cut,bool deck)
            {
                double mid=(lo+hi)*.5;
                var p=Point(lo);
                var q=Point(mid);
                var r=Point(hi);
                double left=HeightAt(lo)-(deck ? DeckHeight : Bed(p));
                double middle=HeightAt(mid)-(deck ? DeckHeight : Bed(q));
                double right=HeightAt(hi)-(deck ? DeckHeight : Bed(r));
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
                return ClearGround(lo,mid,true,deck) && ClearGround(mid,hi,true,deck);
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

        public float Shore(Vector2 p)
        {
            if (!Layout.HasRiver) return float.PositiveInfinity;
            float z=Mathf.Clamp(p.y,0,Height);
            int i=Mathf.Min((int)z,Height-1);
            return Mathf.Abs(p.x-Mathf.Lerp(Layout.middle[i],Layout.middle[i+1],z-i))
                 - Mathf.Lerp(Layout.halfWidth[i],Layout.halfWidth[i+1],z-i);
        }

        const float BridgeWidth=3.25f, BridgeReach=11.8f;
        public bool Bridge(Vector2 p,float width = BridgeWidth)
        {
            if (width<=5 && p.y>=0 && p.y<Height && !crossingRows[(int)p.y]) return false;
            foreach (int crossing in Layout.bridges)
                if (Mathf.Abs(p.y-crossing)<width && Mathf.Abs(p.x-Layout.middle[crossing])<=BridgeReach)
                    return true;
            return false;
        }

        public bool PassableGoal(Vector2 p, Travel mode) =>
            Size.Inside(p) && (Shore(p)>.28f || Bridge(p));

        // Scenery sits on one of the two survey triangles, even when a nearby
        // cut subdivides it. The bilinear bed can leave roots hanging on ridges.
        internal float RootHeight(Vector2 p,float offset=0) =>
            Bridge(p) ? DeckHeight+offset : SurveyHeight(p)+ProfileOffset(p,offset);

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
        internal float DugHeight(Vector2 p)
        {
            var (a,b,c,w)=SurveyFace(p,2);
            return w.x*Height(a)+w.y*Height(b)+w.z*Height(c);

            float Height(Vector2 at) => SurveyHeight(at)+ProfileOffset(at,Deformation(CutWeight(at)));
        }

        internal float ProfileOffset(Vector2 p,float depth)
        {
            // Start on the survey face and meet the boards at full depth.
            // The survey and the bilinear bed already agree on metre edges.
            if (depth<0 && p.x!=(int)p.x && p.y!=(int)p.y)
                depth+=(Bed(p)-SurveyHeight(p))*Mathf.Min(1,depth/FloorDrop);
            return depth;
        }

        public float Natural(Vector2 p) => Bridge(p) ? DeckHeight : Bed(p);

        public float Bed(Vector2 p)
        {
            int x=(int)p.x, z=(int)p.y;
            if (p.x<0) { p.x=0; x=0; }
            else if (x>=Width) { p.x=Width; x=Width-1; }
            if (p.y<0) { p.y=0; z=0; }
            else if (z>=Height) { p.y=Height; z=Height-1; }
            int i=z*Stride+x;
            float t = p.x-x;
            float a = surface[i] + t*(surface[i+1]-surface[i]);
            float b = surface[i+Stride] + t*(surface[i+Stride+1]-surface[i+Stride]);
            return a+(b-a)*(p.y-z);
        }

        // A contact patch can cross a bank even when its centre is on untouched ground.
        internal bool NearExcavation(Vector2 p,int radius)
        {
            if (!hasExcavation) return false;
            int x=Mathf.FloorToInt(p.x), z=Mathf.FloorToInt(p.y);
            int right=Mathf.Min(Width-1,x+radius)>>2, top=Mathf.Min(Height-1,z+radius)>>2;
            for (int j=Mathf.Max(0,z-radius)>>2;j<=top;j++)
            for (int i=Mathf.Max(0,x-radius)>>2;i<=right;i++)
                if (dugTiles[j*(Width/4)+i]) return true;
            return false;
        }

        public float CutWeight(Vector2 p)
        {
            if (!hasExcavation || !Size.Inside(p) || !dugTiles[Tile((int)p.x,(int)p.y)]) return 0;
            float x = p.x*2, z = p.y*2;
            int i = (int)x, j = (int)z;
            return Mathf.Lerp(Mathf.Lerp(brush[i,j], brush[i+1,j], x-i),
                Mathf.Lerp(brush[i,j+1], brush[i+1,j+1], x-i), z-j);
        }

        internal const float TrenchFloor=1.523f;
        internal static readonly float FloorDrop=Deformation(TrenchFloor);
        internal const float BoardLevel=-1.134f;
        internal float BoardLift(Vector2 point) => Mathf.Max(0,BoardLevel-Deformation(CutWeight(point)));
        internal float ImpactFloor(Vector2 at,float cut) => Natural(at)+Mathf.Max(BoardLevel,Deformation(cut));
        internal float ImpactFloor(Vector2 at) => ImpactFloor(at,CutWeight(at));
        const float CutRadius=2.2f;
        // The brush rounds the end of a cut. The timber cap is at the
        // endpoint, one floor radius before that rounded surface runs out.
        internal const float TrenchFloorRadius=CutRadius-TrenchFloor;
        const float SpoilCrest=.776f;
        public static float Deformation(float w) =>
            w <= .13f ? 0f :
            .225f * (Smooth(.13f, SpoilCrest, w) - Smooth(SpoilCrest, 1.15f, w)) - 1.23f*Smooth(.945f, TrenchFloor, w);
        public float Elevation(Vector2 p) => Natural(p) + Deformation(CutWeight(p));
        public bool Sheltered(Vector2 p) => Sheltered(p,out _);

        internal bool Sheltered(Vector2 p,out bool onFloor)
        {
            float cut=CutWeight(p);
            onFloor=cut>=TrenchFloor;
            return cut>1.09f || (Size.Inside(p) && cover[(int)(p.x*2),(int)(p.y*2)]);
        }

        public static Vector2 NearestOnLine(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b-a;
            float t = Mathf.Clamp01(Vector2.Dot(p-a, d) / Mathf.Max(.0001f, d.sqrMagnitude));
            return a + d*t;
        }

        // Only scenery rails can be vaulted. Both sides of a wall offer cover.
        public void Fence(Works type, Vector2 a, Vector2 b, int side = 1)
        {
            Defences.Add((type, a, b, side));
            BlockLine(type,a,b);
        }

        internal void BlockLine(Works type,Vector2 a,Vector2 b)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt((b-a).magnitude*4));
            for (int i = 0; i <= steps; ++i)
            {
                var p = Vector2.Lerp(a, b, i/(float)steps);
                if (!Size.Inside(p, .5f)) continue;
                if (type == Works.Wire) { Routes.Block(p, .8f, Travel.Foot); continue; }
                Routes.Block(p, type == Works.TankTraps ? 1.5f : 1.9f, Travel.Wheel);
            }
            if (type != Works.Sandbags) return;
            var span=b-a;
            int count=Mathf.Max(1,Mathf.RoundToInt(span.magnitude/2));
            float half=span.magnitude/(2*count);
            var axis=span.normalized;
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
                if (DistanceToLine(new Vector2(x*.5f+.25f, z*.5f+.25f), a, b) < 1.35f) cover[x,z] = true;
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
                if (!Routes.Free(q,Travel.Foot) || Rail(q) || CutWeight(q)>.45f ||
                    Shore(q)<1.48f || Bridge(q,4)) return false;
            }
            return true;
        }

        public void Excavate(Vector2 a, Vector2 b)
        {
            Dig(a,b);
            foreach (var hub in TrenchHubs) hub.JoinPost(this,a,b);
        }

        internal void Dig(Vector2 a,Vector2 b,bool deferBanks=false)
        {
            NextSightRevision();
            hasExcavation = true;
            Cuts.Add((a, b));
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
                dugTiles[z*(Width/4)+x]=true;
                sightEdits[SightBlock(x*TileSize,z*TileSize)]=sightRevision;
            }
            for (int z = z0; z <= z1; ++z)
            for (int x = x0; x <= x1; ++x)
            {
                float weight = CutRadius - DistanceToLine(new Vector2(x*.5f, z*.5f), a, b);
                brush[x,z] = Mathf.Max(brush[x,z], weight);
            }
            (Banks??=new TrenchBanks(this)).Add(a,b,deferBanks);
        }
    }
}
