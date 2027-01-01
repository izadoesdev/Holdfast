using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A district building or ruin that people can enter and hold.
    // The building is public scenery, so its sandbags and damage are visible to
    // anyone looking; who is inside reaches a command post only through roll
    // calls from its own garrison or sightings by the other side.
    public sealed partial class Structure
    {
        internal bool GunPost(int post) => post>=0 &&
            (Nest || Bunker && post==1 && Service==null);

        public const int Fortified = 2, Price = 60;
        public readonly int Id;
        internal int BuiltBy;
        public Site Service { get; internal set; }
        // A house with rooms, a door and stairs, until it comes down.
        public bool CanAdapt => Walled && !Collapsed;
        // The row of what was built here. A house has none.
        [field: LanLocal("Follows the model")] internal Blueprint Row { get; private set; }
        internal bool CrewWork => Row?.Garrison==true;
        // The barrel and belt stay with the emplacement through crew relief.
        internal bool HasFixedGun => Row?.Gun==true;
        internal bool Bunker => HasFixedGun && Row.Roofed;
        internal bool Nest => HasFixedGun && !Row.Roofed;
        internal bool Ring => Row?.Ring==true;
        // Nothing over the heads of the people in it.
        internal bool OpenWork => CrewWork && !Row.Roofed;
        internal bool FixedDeck => Walled || HasFixedGun;
        public string Model { get; private set; }
        public string Name { get; private set; }
        public readonly int Variant;
        internal readonly BuildingPlan Plan;
        readonly Masonry shell;
        internal Masonry Shell => shell ?? City?.Shell;
        // Built of walls and rooms, not dug or stacked.
        internal bool Walled => City!=null || shell!=null;
        // What stops a bullet once it has come down, in the measures of the model.
        internal float[] Fallen { get => City!=null ? City.Shell.fallen : fallen; private set => fallen=value; }
        float[] fallen;
        // How far its rubble will run out beyond the walls, and how far beyond them that closes the ground now.
        internal Laws.Heap Heap { get; private set; }
        internal float Spill => Heap.Spill;
        internal float Toe => Rubble ? Mathf.Max(0,Spill-Laws.RubbleStep/Laws.RubbleSlope) : 0;
        // Which set of furniture stands in the rooms, and what of it stops a bullet.
        internal int Furnishing { get; private set; }
        internal float[] Furniture => Furnishing==1 ? Shell.cover1 : Shell.cover0;
        // Wardrobes, shelves and bolts of cloth. They hide a man from another in the house and let bullets through.
        internal float[] Screens => Desert ? Furnishing==1 ? Shell.desertScreen1 : Shell.desertScreen0 :
            Furnishing==1 ? Shell.screen1 : Shell.screen0;

        // What the boot meets on a storey: boards, tile or screed. A flight belongs to the storey it leads up to.
        internal string Underfoot(int storey) =>
            City!=null ? "tile" : (Desert ? Shell?.desertUnderfoot : Shell?.underfoot) is { } laid && storey<laid.Length ? laid[storey] : "boards";

        // The set that stands furthest off in another house of this model, so neighbours never look alike.
        internal void Furnish(List<Structure> district)
        {
            if (City!=null) return;
            int sets=Shell.cover1.Length>0 ? 2 : Plan==null ? 3 : 1;
            float furthest=-1;
            for (int set=0;set<sets;set++)
            {
                float nearest=float.PositiveInfinity;
                foreach (var other in district)
                    if (other!=this && other.SightMap!=null && other.Model==Model && other.Furnishing==set)
                        nearest=Mathf.Min(nearest,(other.Center-Center).sqrMagnitude);
                if (nearest<=furthest) continue;
                furthest=nearest;
                if (set==Furnishing) continue;
                Furnishing=set;
                JoinWays();
            }
        }
        // Houses with a desert version for Red Salt. It shares the shell, rooms and cover of the original.
        internal static readonly HashSet<string> DesertHouses=new() { "Drapers", "Farm", "Mill", "Barn", "Tenement", "GoodsHall", "Lodge", "Bakery", "Smithy", "Inn", "LoomWorks", "Printworks",
            "Schoolhouse", "Creamery", "PostOffice" };
        internal bool Desert;
        // What the walls are built of, which decides the rubble, the dust and the light inside.
        internal string Walling => Desert ? "plaster" : Plan?.wall ?? Model;
        internal bool HasPorch => CanAdapt && Floor>.3f;
        public bool HasTerrace => City!=null ? City.Stairs : TwoStorey && (Plan?.terrace ?? Variant>=3);
        public bool RoofAccess => HasTerrace && Stage<3;
        // Whether a squad can come in from above: a deck with a way down from it. If others hold the house there is a fight
        // for the stairs, unless their own men are already fighting their way up from the door.
        internal bool RoofOpen(int side) => RoofAccess && (!Hostile(side) ||
            CanAdapt && WayUp>=0 && (!Contested || Raid.Alliance==Alliance(side) && Raid.Above));
        internal bool Hostile(int side) => Side!=0 && Alliance(Side)!=Alliance(side);
        int Alliance(int side) => SightMap.Layout.Alliance(side);
        internal float DeckHeight(Battlefield map) => map.Natural(Center)+Floor+RoofLevel;
        internal bool DoorHangs => City?.Leaf!=false && !Damaged && !doorBlown && (Stage==0 || (BreakOrigin-Doorway).sqrMagnitude>=4);
        internal bool DoorRemains => DoorHangs && !DoorForced;
        // A damaged terrace may still shelter the floor below after access closes.
        internal bool Tower => Plan?.family=="apartments";
        internal float Eaves => Plan?.top ?? (TwoStorey ? 5.75f : Model=="Barn" ? 3.4285f : 3.83f);
        internal bool RoofRemains => !Collapsed && (Stage<3 || HasTerrace || Tower);
        internal float Overhead => Collapsed || OpenWork ? 0 :
            CanAdapt && !RoofRemains ? RoofLevel-Pitch : HasTerrace ? RoofLevel : WallHeight-Floor;
        public float DoorHalfWidth => City?.DoorWide ?? Model switch
        {
            "Farm"=>.55f, "Mill"=>.65f, "Barn"=>1.1f, "Hangar"=>1.3f, _=>Plan?.sliding==true ? 1.1f : .6f
        };
        internal float DoorHeight => City!=null ? City.DoorHigh : HasPorch ? 1.96f : Model=="Hangar" ? 2.88f : CanAdapt ? 2.7f : 1.95f;
        public float DoorSashX => Model=="Hangar" ? .68f : .56f;
        public readonly Vector2 Center;
        public readonly float Yaw;
        public float Radius { get; private set; }
        // Door is the walkable step outside the opening, Doorway the first step in. In a fallen house every place has
        // its own way up, and these two belong to the first that can be reached.
        public Vector2 Door { get; private set; }
        public Vector2 Doorway { get; private set; }
        // Both steps, as wide as a man with his load. Whoever parks there locks the house.
        internal Routes.Strip Threshold => new(Doorway,Door,DoorHalfWidth+.35f,.4f);
        internal bool LinkedEntrance { get; private set; }
        internal float DoorLift { get; private set; }
        // Dug with the bunker itself, with stairs up to the open ground.
        internal bool OwnPassage;

        internal void LinkEntrance(Battlefield map,Vector2 port)
        {
            Door=port;
            LinkedEntrance=true;
            DoorLift=map.Natural(port)+Battlefield.BoardLevel-map.Natural(Center)-Floor;
        }
        // The middle of the front door in the face of the wall, in the frame of the house.
        internal Vector2 Entry => City?.Entry ?? new Vector2(0,-half.y);
        // Worked out when somebody first asks, see Settle.
        Vector2[] posts { get { Settle(); return places; } set => places=value; }
        Vector2[] facings { get { Settle(); return outlooks; } set => outlooks=value; }
        Vector2[] places, outlooks;
        // From the doorway to each post, in world x, floor height, world y. Then the halls no post needs.
        Vector3[][] ways { get { Settle(); return paths; } set => paths=value; }
        Vector3[][] paths;
        List<Vector3[]> halls;
        // Only fitting rooms (including enclosing a gun pit) moves these openings.
        // Fortification, damage and fire still decide how they can be used.
        struct PostGeometry
        {
            public Vector2 Cover, Window, Port, Origin;
            public float Storey, HalfWidth;
            public byte Side, Level;
            public bool Door;
        }
        PostGeometry[] geometry { get { Settle(); return openings; } set => openings=value; }
        PostGeometry[] openings;
        int portCount;
        // From one floor to the next in the houses that were modelled by hand, and in this one.
        internal const float Upstairs=2.79f, GalleryRise=.9f;
        internal float Pitch => City!=null ? HousePlan.Pitch : Upstairs;
        // The floors with a ceiling over them, and the height of the flat roof above the ground floor.
        internal int Levels => City?.Levels ?? (TwoStorey ? 2 : 1);
        internal float RoofLevel => Levels*Pitch;
        // Which floor that height above the ground floor belongs to.
        internal int LevelAt(float lift) => City!=null ? Mathf.FloorToInt(lift/Pitch+.49f) : Mathf.RoundToInt(lift/Pitch); // A landing belongs to the storey below it.
        Vector2 half,gunRest;
        readonly float cos, sin;
        Person[] holders;
        internal Person[] Holders { get { Settle(); return holders; } private set => holders=value; }
        internal int DoorFreeAt;
        internal Battlefield SightMap;
        internal float Foundation;
        int fortification;
        public int Fortification
        {
            get => fortification;
            internal set
            {
                if (fortification==value) return;
                fortification=value;
                Alter();
                SightChanged();
            }
        }
        // Floor height relative to ground level.
        public float Floor { get; private set; }
        internal static float FloorFor(string model) => model switch
        {
            "Farm" or "Mill" => .46f, "Barn" or "Hangar" => .12f,
            _ => Architecture.Find(model) is { } plan ? (plan.sliding ? .12f : .46f) : Blueprint.OfModel(model)?.Floor ?? 0
        };
        // Narrow spires and stacks should not fill the entire footprint.
        internal float WallHeight => Plan==null || Tower ? Height : Mathf.Min(Height,Plan.top+1.14f);
        // Full roof line for labels and picking.
        public float Height => Plan==null && HasTerrace ? RoofLevel+1.46f : Built;
        // The house as its model is built. A terrace in place of the roof leaves the same ruin.
        float Built => Plan?.height ?? Row?.Height ?? Model switch
        {
            "Hangar" => 6.4f, "Farm" or "Mill" => 7.9f, _ => 5.3f
        };
        internal float Debris => Laws.RubbleVolume(half,Built);
        float integrity=1;
        public float Integrity
        {
            get => integrity;
            internal set
            {
                int before=Stage;
                if (value>=1) Embers=0;
                else if (value<=0 && Fire!=null) Embers=Fire.Lasts(this);
                if (value>=1 && integrity<1 || value<=0) { Fire=null; Burnt=0; }
                // The siege sets it in every tick, for thousands of houses nobody has touched.
                bool changed=integrity!=value;
                integrity=value;
                if (changed) Alter();
                Stage=Collapsed ? 4 : value<.25f ? 3 : value<.5f ? 2 : value<.75f ? 1 : 0;
                bool restored=value>=1 && (FractureCount>0 || fracturedWalls!=null);
                if (restored)
                {
                    fractures?.Clear();
                    doorBlown=DoorForced=false;
                    lostMask=0;
                    mappedStage=-1;
                    fracturedWalls=fracturedFloors=null;
                    ++FractureRevision;
                    ++Repaired;
                }
                else if (fracturedWalls!=null && (before>=2)!=Damaged || City!=null && !Collapsed && !HasTerrace && before>=3!=Stage>=3) Recut();
                if (before!=Stage || restored) SightChanged();
            }
        }
        // The city list remembers the first change for late viewers. A bound view needs every change.
        [field: LanLocal("Refreshes the house picture only")]
        internal event Action<Structure> PictureChanged;
        bool altered;
        internal void Alter()
        {
            PictureChanged?.Invoke(this);
            if (altered || City==null || SightMap==null) return;
            altered=true;
            SightMap.Altered.Add(this);
        }
        internal float PendingDamage;
        internal StructureFire Fire;
        // The megajoules of what was in it that have burnt since it was last whole.
        internal float Burnt;
        // For how many ticks what was alight when it fell goes on burning under the heap.
        internal int Embers;
        internal int LastStage;
        internal int[] PostLostAt;
        public int Stage { get; private set; }
        internal bool Rubble, Cleared;
        public bool Collapsed => Integrity <= 0;
        internal int? FellAt => Collapsed && PostLostAt is {Length:>0} ? PostLostAt[0] : null;
        internal bool FellSince(int tick) => FellAt>tick;
        // Men can still fight from what is left of a house, once the rubble has places of its own.
        // Of a work or a service nothing useful remains.
        internal bool Holdable => !Collapsed || entrances!=null && Service==null && !Cleared && Capacity>0;
        public bool Damaged => Integrity < .5f;
        internal bool AcceptsWork(Works type) => !Collapsed && Blueprint.Of(type) is var plan &&
            (!plan.Placeable || (plan.UpgradeOf is Works from ? Row?.Type==from : Service==null));
        // Side and number of people inside right now. Physical truth: views
        // read it only for the player's own garrisons.
        public int Side { get; internal set; }
        public int Inside { get; internal set; }
        int StageCapacity => (Seats*(4-Stage)+3)/4;
        // How many places there are, also in a house nobody has looked into yet.
        int Seats => City?.Seats ?? posts.Length;
        public int Capacity
        {
            get
            {
                if (Collapsed && !Walled) return 0;
                int cap=Collapsed ? portCount : StageCapacity;
                for (ulong struck=lostMask & (Stage is 0 or 4 ? ulong.MaxValue : StandingPosts(true));struck!=0;struck&=struck-1) --cap;
                return cap;
            }
        }
        Vector2 breakOrigin;
        public Vector2 BreakOrigin
        {
            get => breakOrigin;
            internal set
            {
                if (breakOrigin.Equals(value)) return;
                breakOrigin=value;
                if (Stage!=0 && !Collapsed) SightChanged();
            }
        }
        // Coordinates in the authored shell, before the FBX import mirrors x.
        // The same cut is subtracted from wall boxes and the rendered triangles.
        internal struct WallHit
        {
            internal const byte Roof=4, Emplacement=5;
            internal Vector3 Point;
            internal byte Face;
            internal bool OnRoof => Face==Roof;
            internal float Wear;
            internal int Tick;
            internal bool Opened => Face!=Emplacement && Wear>=.12f;
            internal Vector2 Normal => Face switch
            {
                0=>Vector2.down, 1=>Vector2.up, 2=>Vector2.left, 3=>Vector2.right, _=>Vector2.zero
            };

            internal Bounds Opening(Structure b)
            {
                if (OnRoof)
                {
                    // A pitch and the ceiling below it are one skin. Upper apartment floors and the decks of a city house are separate.
                    float depth=b.Tower || b.City!=null ? 0 : Mathf.Max(0,Point.y-b.Eaves);
                    return new Bounds(Point,new Vector3(1.44f,1.04f+2*depth,1.44f));
                }
                float deck=b.Floor+Mathf.Floor((Point.y-b.Floor)/b.Pitch)*b.Pitch;
                float low=Mathf.Clamp(Point.y-.78f,deck+.62f,deck+1.12f);
                var center=Point;
                if (b.Tower && Point.y>b.Plan.top) center.y=Mathf.Max(b.Plan.top+1,Point.y);
                else center.y=low+.74f;
                return new Bounds(center,Face>=2 ? new Vector3(1.04f,1.48f,1.44f) : new Vector3(1.44f,1.48f,1.04f));
            }

            // Hits this close wear the same place. Says whether that was open before.
            internal static bool Add(List<WallHit> hits,ref WallHit hit,float load,int tick)
            {
                int i=0;
                for (;i<hits.Count;i++)
                    if (hits[i].Face==hit.Face && (hits[i].Point-hit.Point).sqrMagnitude<.85f*.85f)
                    { hit=hits[i]; break; }
                bool opened=hit.Opened;
                hit.Wear+=load;
                hit.Tick=tick;
                if (i==hits.Count) hits.Add(hit);
                else hits[i]=hit;
                return opened;
            }
        }

        List<WallHit> fractures;
        float[] fracturedWalls, fracturedFloors;
        ulong lostMask;
        bool doorBlown;
        internal int FractureRevision { get; private set; }
        internal int FractureCount => fractures?.Count ?? 0;
        internal int Repaired { get; private set; }
        internal bool LostWindows => lostMask!=0;
        internal bool WindowLost(int i) => (lostMask>>i&1)!=0;
        internal WallHit Fracture(int i) => fractures[i];
        internal float[] WallBlocks => fracturedWalls ?? (Damaged ? Shell.damaged : Shell.intact);
        internal float[] FloorBlocks => fracturedFloors ?? Shell.floors;

        internal bool RoofGap(Vector3 point)
        {
            for (int i=0;i<FractureCount;i++)
            {
                var hit=fractures[i];
                if (hit.OnRoof && hit.Opened && BattleMath.Contains(hit.Opening(this),point)) return true;
            }
            return false;
        }

        internal float Exposure => 1-.3f*Fortification;

        // A fresh copy owns the only mutable collection used by StrikeWall. Recut replaces its blocks.
        internal Structure AfterHit(Vector3 impact,float amount)
        {
            float load=amount*Exposure;
            if (Collapsed || !Walled || load<.01f || fractures==null && !new WallHit { Wear=load }.Opened) return this;
            var trial=(Structure)MemberwiseClone();
            trial.PictureChanged=null;
            trial.fractures=fractures==null ? null : new(fractures);
            trial.StrikeWall(impact,load,0,preview:true);
            return trial;
        }

        internal void StrikeWall(Vector3 impact,float load,int tick,bool preview=false)
        {
            if (load<.01f || !Walled && !CrewWork) return;
            var p=ToLocal(impact.Ground());
            float x=half.x-Mathf.Abs(p.x), z=half.y-Mathf.Abs(p.y), y=impact.y-Foundation;
            int face;
            // A pitch can extend past the wall or rise above its height. Test its surface first.
            var point=p.World(y);
            if (CrewWork) face=WallHit.Emplacement;
            else if (ShotPath.OnRoof(this,point)) face=WallHit.Roof;
            else if (y<Floor || y>WallHeight || ShotPath.OnTop(FloorBlocks,point)) return;
            else if (Tower && y>Plan.top)
            {
                // Apartment balconies and the light well sit well inside the
                // podium. Use the surviving course, including its side returns.
                face=TowerFace(p,y);
                if (face<0) return;
            }
            else if (City!=null)
            {
                // Every outer wall, also the ones round a yard or a recess of the outline.
                face=NearestFace(ref p,y);
                if (face<0) return;
            }
            else
            {
                if (Mathf.Abs(Mathf.Min(x,z))>.42f) return;
                face=x<z ? (p.x<0 ? 2 : 3) : (p.y<0 ? 0 : 1);
                if (x<z) p.x=Mathf.Sign(p.x)*half.x;
                else p.y=Mathf.Sign(p.y)*half.y;
            }
            var hit=new WallHit { Point=p.World(y),Face=(byte)face };
            if (!preview) Alter();
            if (WallHit.Add(fractures??=new(),ref hit,load,tick)) return;
            ++FractureRevision;
            if (!hit.Opened) return;

            if (!hit.OnRoof) LosePosts(hit);
            Recut();
            if (!preview) SightChanged();
        }

        void LosePosts(WallHit hit)
        {
            var gap=hit.Opening(this);
            if (gap.min.z<=Entry.y && gap.min.y<Floor+DoorHeight &&
                Mathf.Abs(hit.Point.x-Entry.x)<DoorHalfWidth+gap.extents.x) doorBlown=true;
            for (int post=0;post<posts.Length;post++)
            {
                if ((lostMask>>post&1)!=0 || IsRoof(post)) continue;
                var at=ToLocal(Port(post)).World(Floor+Storey(post)+1.38f);
                if (BattleMath.SqrDistance(gap,at)>.16f) continue;
                lostMask|=1ul<<post;
            }
        }

        internal bool StandingFace(WallHit hit) => hit.OnRoof ? RoofRemains : !Tower || hit.Point.y<=Plan.top ||
            TowerFace(hit.Point.Ground(),hit.Point.y)==hit.Face;

        int TowerFace(Vector2 p,float y)
        {
            var blocks=Damaged ? Shell.damaged : Shell.intact;
            const float skin=.012f;
            for (int i=0;i<blocks.Length;i+=6)
            {
                if (y<=blocks[i+1] || y>=blocks[i+4] || blocks[i+4]-blocks[i+1]<2 ||
                    p.x<blocks[i]-skin || p.x>blocks[i+3]+skin || p.y<blocks[i+2]-skin || p.y>blocks[i+5]+skin) continue;
                if (Mathf.Abs(p.y-blocks[i+2])<skin) return 0;
                if (Mathf.Abs(p.y-blocks[i+5])<skin) return 1;
                if (Mathf.Abs(p.x-blocks[i])<skin) return 2;
                if (Mathf.Abs(p.x-blocks[i+3])<skin) return 3;
            }
            return -1;
        }

        int NearestFace(ref Vector2 p,float y)
        {
            int face=-1;
            float nearest=.42f;
            var (at,blocks)=(p,Shell.intact);
            for (int i=0;i<blocks.Length;i+=6)
            {
                if (y<blocks[i+1]-.01f || y>blocks[i+4]+.01f) continue;
                var low=new Vector2(blocks[i],blocks[i+2]);
                var high=new Vector2(blocks[i+3],blocks[i+5]);
                // The long sides of a wall. Its ends are corners and the jambs of its openings.
                int across=high.x-low.x<high.y-low.y ? 0 : 1, along=1-across;
                if (at[along]<low[along]-.05f || at[along]>high[along]+.05f) continue;
                for (int side=0;side<2;side++)
                {
                    float skin=side==0 ? low[across] : high[across], gap=Mathf.Abs(at[across]-skin);
                    if (gap>=nearest) continue;
                    nearest=gap;
                    face=across==0 ? 2+side : side;
                    p=at;
                    p[across]=skin;
                }
            }
            return face;
        }

        // Preserve box order and all the non-wall layers (floors, furnishings,
        // reinforcements). No house ever edits another instance's survey.
        void Recut()
        {
            fracturedWalls=Cut(Damaged ? Shell.damaged : Shell.intact,Eaves,false);
            fracturedFloors=City!=null && (!RoofRemains || fractures?.Exists(hit => hit.OnRoof && hit.Opened)==true) ? Cut(Shell.floors,float.MinValue,true) : null;
        }

        // A city house without a stair head loses its roof before it falls. What stood higher than this went with it.
        internal float BrokenOff => City==null || RoofRemains ? float.PositiveInfinity : Eaves-.1f;

        // Keep the wall beneath a hole at the eaves. A deck has a hole only where something came through it from above.
        float[] Cut(float[] source,float eaves,bool deck)
        {
            var result=new List<float>(source.Length+24);
            for (int i=0;i<source.Length;i+=6)
                if (source[i+1]<BrokenOff)
                    Carve(new Vector3(source[i],source[i+1],source[i+2]),
                        new Vector3(source[i+3],Mathf.Min(source[i+4],BrokenOff),source[i+5]),0);
            return result.ToArray();

            void Carve(Vector3 low,Vector3 high,int first)
            {
                for (int i=first;i<FractureCount;i++)
                {
                    if (!fractures[i].Opened || deck && !fractures[i].OnRoof) continue;
                    var cut=fractures[i].Opening(this);
                    var a=Vector3.Max(low,cut.min);
                    if (fractures[i].OnRoof) a.y=Mathf.Max(a.y,eaves);
                    var b=Vector3.Min(high,cut.max);
                    if (a.x>=b.x || a.y>=b.y || a.z>=b.z) continue;
                    for (int axis=0;axis<3;axis++)
                    {
                        if (low[axis]<a[axis])
                        {
                            var end=high;
                            end[axis]=a[axis];
                            Carve(low,end,i+1);
                            low[axis]=a[axis];
                        }
                        if (high[axis]>b[axis])
                        {
                            var start=low;
                            start[axis]=b[axis];
                            Carve(start,high,i+1);
                            high[axis]=b[axis];
                        }
                    }
                    return;
                }
                result.Add(low.x); result.Add(low.y); result.Add(low.z);
                result.Add(high.x); result.Add(high.y); result.Add(high.z);
            }
        }

        // Apply local losses after the stage mask. Blowing out a second
        // window must never restore a station lost in the original collapse.
        ulong openPosts;
        int mappedStage=-1;
        Vector2 mappedOrigin;
        // Heat denies a firing position without changing public masonry or shot paths.
        internal bool Burning(int i) => Fire!=null && (Fire.Closed>>i&1)!=0;
        internal bool SafePost(int i) => !Burning(i) && Available(i);
        internal bool Available(int i) => Available(i,false);
        bool Available(int i,bool readOnly) =>
            !WindowLost(i) && (Collapsed ? Walled && HasPort(i) : Stage==0 || (StandingPosts(readOnly)>>i&1)!=0);

        ulong StandingPosts(bool readOnly)
        {
            Settle();
            ulong open=openPosts;
            if (mappedStage!=Stage || !mappedOrigin.Equals(BreakOrigin))
            {
                open=0;
                int remaining=0, capacity=StageCapacity;
                bool roof=RoofAccess;
                for (int j=0;j<posts.Length;j++)
                    if (roof || !IsRoof(j)) { open|=1ul<<j; ++remaining; }
                for (;remaining>capacity;--remaining)
                {
                    int nearest=-1;
                    float best=float.MaxValue;
                    for (int j=0;j<posts.Length;j++)
                    {
                        if ((open>>j&1)==0) continue;
                        float d=(posts[j]-BreakOrigin).sqrMagnitude;
                        if (d<best) { nearest=j; best=d; }
                    }
                    open&=~(1ul<<nearest);
                }
                if (!readOnly)
                {
                    mappedStage=Stage;
                    mappedOrigin=BreakOrigin;
                    openPosts=open;
                }
            }
            return open;
        }
        public Vector2 Post(int i) => posts[i];
        // Floor height of a post above the building's ground floor (upstairs windows).
        public float Storey(int i) => geometry[i].Storey;
        public bool IsRoof(int i) => i>=0 && Storey(i)==RoofLevel;
        public Vector2 Cover(int i) => geometry[i].Cover;
        public bool TwoStorey { get; }
        // Still there to look into and walk about in. TwoStorey is how it was built.
        internal bool HasUpstairs => TwoStorey && !Collapsed;
        internal int Steps(int post) => marks[post].Length;
        internal Vector2 Step(int post, int k) => stops[marks[post][k]].Ground();
        internal float Rise(int post, int k) => stops[marks[post][k]].y;
        public Vector2 Facing(int i) => facings[i];

        // A lookout leans 20 cm forward from the .55 m post. Window is the
        // outside marker, Port the opening for sight and projectile paths.
        internal const float PortSetback=.35f;
        internal bool HasPort(int post) => (uint)post<(uint)portCount;
        internal Vector2 Port(int post) => geometry[post].Port;

        // On open ground start at the guard, behind the bank or surviving brickwork.
        internal Vector2 PortOrigin(int post) => geometry[post].Origin;

        internal int GunReadyAt, GunBurst;
        internal Magazine GunBelt;
        internal int GunStock
        {
            get
            {
                int stock=0;
                foreach (var p in Holders)
                    if (p!=null && p.Mobile && !p.Team.Isolated && p.Emplacement==this) stock+=p.Ammo;
                return stock;
            }
        }
        internal Vector2 NestMuzzle => ToWorld(new Vector2(0,Row.Muzzle.x));
        Vector2 WatchPoint(int post) => post==0 && Nest ? gunRest : posts[post];
        // Art/works.py fits the pickup gun to a wider spade bracket. The operator
        // stands .41 m behind the grips, 1.603 m back from the muzzle.
        internal const float NestGripReach=1.603f, BunkerPortHalfWidth=.32f;
        internal Vector2 GripEdge => Nest ? Vector2.Perpendicular((gunRest-posts[0]).normalized)*
            (.121f+.022f) : default;

        internal bool HasSill(int post) => HasPort(post) &&
            (Bunker || Walled && !IsRoof(post) && !geometry[post].Door);

        // Height above the local deck. Boards leave a .16 m slot starting
        // .30 m above the authored sill. Sliding doors have their own cut.
        internal float PortHeight(int post)
        {
            if (HasFixedGun) return Row.Muzzle.y-Floor;
            if (!Walled) return Profile.Roster[(int)Role.Line].Eye;
            if (IsRoof(post)) return Mathf.Max(Skirmish.TorsoHeight(true,Stance.Crouch),RoofRim+Person.BoreOverLip);
            if (geometry[post].Door) return 1.33f;
            if (Fortification==0) return 1.38f;
            float sill=SillHeight(post);
            return Fortification>=Fortified ? sill+.38f : Mathf.Max(1.38f,sill+.38f);
        }

        internal float PortHeight(int post,Stance stance) =>
            stance==Stance.Stand && IsRoof(post) ? Skirmish.TorsoHeight(true,stance) : PortHeight(post);

        internal float RoofRim => City!=null ? HousePlan.Parapet : ShotPath.FlatParapet;

        // On one knee, or bent behind a higher wall, he fires over the parapet with his chest behind it. For what the
        // parapet hides he has to stand up.
        // `height` is that of the mark above the deck.
        internal Stance RoofStance(int post,Vector2 mark,float height)
        {
            var at=ToLocal(PortOrigin(post));
            var way=ToLocal(mark)-at;
            float knee=PortHeight(post), edge=Mathf.Min(1,Mathf.Min(Leaves(at.x,way.x,half.x),Leaves(at.y,way.y,half.y)));
            return knee+(height-knee)*edge<RoofRim ? Stance.Stand : Stance.Crouch;

            static float Leaves(float from,float by,float wall) => by==0 ? 1 : (wall-from*Mathf.Sign(by))/Mathf.Abs(by);
        }

        internal float SillHeight(int post) => City!=null ? City.Sill(post) : Plan!=null ? .86f : Model=="Barn" ? 1.3f-Floor :
                Model=="Hangar" ? 2.005f-Floor-GalleryRise : Storey(post)>0 ? .9f :
                (geometry[post].Side==0 ? 1.26f : 1.203f)-Floor;

        // Sash cuts in Art/district.py, Art/streets.py and EntryDoor.
        internal float PortHalfWidth(int post) => !HasPort(post) && Bunker ? 0 : geometry[post].HalfWidth;
        float MeasureHalfWidth(int post)
        {
            if (City!=null) return City.Wide(post);
            if (Bunker) return BunkerPortHalfWidth;
            if (IsRoof(post)) return geometry[post].Side<2 ? half.x : half.y;
            if (geometry[post].Door) return .35f;
            bool front=geometry[post].Side==0;
            if (Plan!=null) return front && Storey(post)==0 && Plan.display>0 ? Plan.display*.5f : .52f;
            if (Model=="Hangar") return .82f;
            if (Model=="Barn" || Storey(post)>0) return .45f;
            return front ? .47f : .49f;
        }

        internal bool Faces(int post,Vector2 point,bool readOnly=false)
        {
            if (!HasPort(post) || !Available(post,readOnly)) return false;
            var normal=facings[post];
            if (!CanAdapt && !Bunker) return Vector2.Dot(point-WatchPoint(post),normal)>0;
            var delta=point-Port(post);
            float outwards=Vector2.Dot(delta,normal);
            if (outwards<0) return false;
            if (IsRoof(post)) return true;
            float across=Mathf.Abs(Vector2.Dot(delta,Vector2.Perpendicular(normal)));
            return across*PortSetback <= geometry[post].HalfWidth*(outwards+PortSetback);
        }
        public Vector2 Corner(int i) =>
            ToWorld(new Vector2(i == 0 || i == 3 ? -half.x : half.x,i < 2 ? -half.y : half.y));
        // Where someone at a post looks out: just beyond the wall at the window,
        // or over what is left of the wall.
        public Vector2 Window(int i) => geometry[i].Window;

        public static bool Enterable(string model) =>
            model == "Farm" || model == "Mill" || model == "Barn" || model == "Hangar" || Architecture.Find(model)!=null;

        internal Structure(int id, string model, string name, Vector2 center, float yaw, float radius, Routes routes, Vector2 anchor, bool fallen=false)
            : this(id,model,name,center,yaw,radius,routes,fallen:fallen)
        {
            SetDoor(routes,anchor);
        }

        internal Structure(int id, string model, string name, Vector2 center, float yaw, float radius, Routes routes, bool desert=false, bool fallen=false)
        {
            Id = id;
            Model = model;
            Plan=Architecture.Find(model);
            Desert=desert && DesertHouses.Contains(model);
            TwoStorey=Plan?.upper ?? (model is "Farm" or "Mill");
            if (Plan!=null || TwoStorey || model is "Barn" or "Hangar") shell=Architecture.Shell(model);
            // The same address keeps its architecture across map and prop reorderings.
            Variant = Plan!=null || id<2 || Shell==null ? 0 : Mathf.Abs(Mathf.RoundToInt(center.x*31+center.y*17))%6;
            Name = name ?? (fallen ? "Ruin" : Plan?.label ?? Kind())+" "+routes.Size.Grid(center);
            Center = center;
            Yaw = yaw;
            Radius = radius;
            cos = BattleMath.Cos(yaw*Mathf.Deg2Rad);
            sin = BattleMath.Sin(yaw*Mathf.Deg2Rad);
            FitRooms(routes);
            if (!fallen) return;
            Integrity=0;
            LastStage=Stage;
            if (routes==null) Rubble=true;
            else Spread(routes);
            FitRubble();
        }

        // The footprint and its approaches are already in the copied grid. Only the building state is new.
        internal Structure CopyForSurvey(Battlefield map)
        {
            var b=City!=null ? new Structure(Id,City,map.Size) :
                new Structure(Id,Model,Name,Center,Yaw,Radius,null,Desert,Rubble);
            b.Door=Door;
            b.Doorway=Doorway;
            b.entrances=(Vector2[])entrances?.Clone();
            b.lostMask=lostMask;
            if (Furnishing!=b.Furnishing)
            {
                b.Furnishing=Furnishing;
                b.JoinWays();
            }
            b.Foundation=Foundation;
            b.SightMap=map;
            return b;
        }

        // Keep the same address, garrison, fire orders and belt. The centre
        // gun moves from post zero in the pit to slit one in the bunker.
        internal void Enclose(Battlefield map,Vector2 apron)
        {
            var plan=Blueprint.Of(Works.Bunker);
            var old=Holders;
            var linked=LinkedEntrance;
            map.ReleaseFootprint(this);
            Model=plan.Model;
            Name=plan.Name+" "+map.Size.Grid(Center);
            Radius=plan.Radius;
            Integrity=1;
            LastStage=0;
            mappedStage=-1;
            PostLostAt=null;
            FitRooms(map.Routes);
            if (linked) LinkEntrance(map,Door);
            else SetDoor(map.Routes,apron);
            for (int i=0;i<old.Length;i++)
            {
                if (old[i] is not Person p) continue;
                int slit=i==0 ? 1 : i==1 ? 0 : i;
                Holders[slit]=p;
                p.ChangeSlit(slit);
            }
        }

        void FitRooms(Routes routes)
        {
            string model=Model;
            Row=Blueprint.OfModel(model);
            var layout = new List<(Vector2 at, Vector2 facing)>();
            var rooms = new List<(float storey, Vector3[] via, Vector2 cover)>();
            var halls = new List<Vector3[]>();
            half = Rooms(model,layout,rooms,halls);
            if (layout.Count==0) half=Layout(model,layout);
            posts = new Vector2[layout.Count];
            facings = new Vector2[layout.Count];
            geometry = new PostGeometry[layout.Count];
            portCount=Bunker ? Mathf.Min(3,posts.Length) : posts.Length;
            Floor=FloorFor(model);
            Fallen=Architecture.Shell(model)?.fallen;
            Heap=Shell==null ? default : Laws.Heap.Ridge(half,Built);
            Face(layout);
            if (Nest)
            {
                // Keep sight over the front rest. The operator stands .41 m behind the grips.
                gunRest=posts[0];
                posts[0]=ToWorld(new Vector2(0,Row.Muzzle.x-NestGripReach-.41f));
            }
            Holders = new Person[posts.Length];
            watch=preview=default;
            BreakOrigin=Corner(Id%4);
            LinkedEntrance=Ring;
            Doorway = ToWorld(new Vector2(0,LinkedEntrance ? -Skirmish.PostRadius : -half.y+.45f));
            LayWays(rooms,halls);
            JoinWays();
            if (routes!=null) BlockFootprint(routes,false);
            Fortification = !CrewWork ? 0 : Nest ? 1 : Fortified;
        }

        void Face(List<(Vector2 at, Vector2 facing)> layout)
        {
            for (int i = 0; i < layout.Count; ++i)
            {
                posts[i] = ToWorld(layout[i].at);
                facings[i] = (ToWorld(layout[i].at+layout[i].facing)-posts[i]).normalized;
                var n=layout[i].facing;
                geometry[i].Side=(byte)(n.y<0 ? 0 : n.y>0 ? 1 : n.x<0 ? 2 : 3);
            }
        }

        void LayWays(List<(float storey, Vector3[] via, Vector2 cover)> rooms,List<Vector3[]> halls)
        {
            ways = new Vector3[posts.Length][];
            float lookout=Nest ? .6f : LeanOut;
            for (int i = 0; i < posts.Length; ++i)
            {
                var via = i < rooms.Count ? rooms[i].via : System.Array.Empty<Vector3>();
                var way = ways[i] = new Vector3[via.Length+2];
                way[0] = new Vector3(Doorway.x,0,Doorway.y);
                for (int k = 0; k < via.Length; ++k) way[k+1] = Stop(via[k]);
                ref var g=ref geometry[i];
                g.Storey=i < rooms.Count ? rooms[i].storey*Pitch : 0;
                g.Level=(byte)LevelAt(g.Storey);
                way[via.Length+1] = new Vector3(posts[i].x,g.Storey,posts[i].y);
                g.Cover=i < rooms.Count ? ToWorld(rooms[i].cover) : posts[i];
                g.Door=City!=null ? City.Open(i) : g.Side==0 && !HasPorch && g.Storey==0 && Mathf.Abs(ToLocal(posts[i]).x)<DoorHalfWidth;
                g.HalfWidth=MeasureHalfWidth(i);
                g.Window=HasPort(i) ? WatchPoint(i)+facings[i]*lookout : posts[i];
                g.Port=CanAdapt ? posts[i]+facings[i]*Sill :
                    Bunker && HasPort(i) ? posts[i]+facings[i]*.55f : g.Window;
                g.Origin=!FixedDeck ? posts[i] : CanAdapt ? g.Port-facings[i]*PortSetback : g.Port;
            }
            this.halls=halls.ConvertAll(hall=>System.Array.ConvertAll(hall,Stop));

            Vector3 Stop(Vector3 at) => ToWorld(new Vector2(at.x,at.y)).World(at.z*Pitch);
        }

        const float Sill=.55f, LeanOut=1.05f;
        // Where each way up into the rubble leaves the open ground.
        Vector2[] entrances;

        // What is left of a house once it is down: places behind the walls that still stand. The numbers of its windows
        // keep their count, since reports from before the fall go on naming them.
        internal void FitRubble()
        {
            Floor=0;
            Fortification=0;
            lostMask=0;
            var stands=Shell.stands;
            portCount=stands.Length;
            entrances=new Vector2[portCount];
            if (portCount==0) return;
            for (int i=0;i<posts.Length;i++)
            {
                var stand=stands[Mathf.Min(i,portCount-1)];
                var way=ways[i]=new Vector3[stand.way.Length/3-1];
                for (int k=0;k<way.Length;k++)
                    way[k]=ToWorld(new Vector2(stand.way[3*k+3],stand.way[3*k+4])).World(stand.way[3*k+5]);
                var at=posts[i]=way[^1].Ground();
                var facing=facings[i]=(ToWorld(new Vector2(stand.x+stand.dx,stand.z+stand.dz))-at).normalized;
                geometry[i]=new PostGeometry { Storey=stand.foot, Cover=at, Window=at+facing*LeanOut, Port=at+facing*Sill,
                    Origin=at+facing*(Sill-PortSetback), HalfWidth=.52f,
                    Side=(byte)(stand.dz<0 ? 0 : stand.dz>0 ? 1 : stand.dx<0 ? 2 : 3) };
            }
            watch=preview=default;
            halls=new();
            JoinWays();
        }

        // The rubble slopes down into the street, so the nearest open ground may lie a step or two further out.
        void OpenRubble(Routes routes,Vector2 anchor)
        {
            int first=-1;
            for (int i=0;i<portCount;i++)
            {
                var way=Shell.stands[i].way;
                var start=ToWorld(new Vector2(way[0],way[1]));
                var outward=(start-ways[i][0].Ground()).normalized;
                float reach=0;
                while (reach<=3 && !routes.Reachable(start+outward*reach,anchor,Travel.Foot)) reach+=.5f;
                entrances[i]=start+outward*reach;
                if (reach>3) lostMask|=1ul<<i;
                else if (first<0) first=i;
            }
            if (first<0) return;
            Door=entrances[first];
            Doorway=ways[first][0].Ground();
        }

        static readonly float RoundCorner=1-Mathf.Sqrt(1-Mathf.PI/4); // Of a corner two boxes a share k in cover 2k-k², a quarter circle π/4.

        internal bool Buries(Vector2 world) => !Cleared && (Spill>0 ?
            Rubble && Heap.At(ToLocal(world))>0 : Contains(world,1.25f));

        // How high the heap lies there so long after the house gave way.
        internal float HeapUnder(Vector2 world,float seconds) =>
            Heap.At(ToLocal(world))*Laws.Heaped(seconds,Laws.FallTime(Height));

        // The heap closes more ground than the walls did.
        internal void Spread(Routes routes)
        {
            if (Spill>0) BlockFootprint(routes,true);
            Rubble=true;
            if (Spill>0) BlockFootprint(routes,false);
        }

        internal void BlockFootprint(Routes routes,bool remove)
        {
            // Drivers cross an outpost's trenches, but not the pit in the middle.
            bool post=Ring;
            if (!post)
                foreach (var cell in FootprintCells(Toe))
                    if (Toe==0 || OwnsCell(cell) || Heap.At(ToLocal(cell))>Laws.RubbleStep)
                        routes.Block(cell,0,Travel.Foot,remove);
            var axis=ToWorld(Vector2.right)-Center;
            if (City!=null)
                foreach (var part in City.Parts) routes.Stand(new(ToWorld(part.center),axis,part.size*.5f+Vector2.one*Toe),remove);
            else if (Toe==0) routes.Stand(new(Center,axis,post ? Vector2.one*(half.x-Routes.WheelRoom) : half),remove);
            else
            {
                // Two boxes across each other leave out the round corners of the heap.
                routes.Stand(new(Center,axis,half+new Vector2(Toe,RoundCorner*Toe),true),remove);
                routes.Stand(new(Center,axis,half+new Vector2(RoundCorner*Toe,Toe),true),remove);
            }
        }

        string Kind() => (Model,Variant) switch
        {
            ("Farm",1) => "Glasshouse", ("Farm",2) => "Manor",
            ("Farm",3) => "Terrace house", ("Farm",4) => "Water house", ("Farm",5) => "Workshop",
            ("Farm",_) => "Farmhouse",
            ("Mill",1) => "Weaving mill", ("Mill",2) => "Kiln house",
            ("Mill",3) => "Counting house", ("Mill",4) => "Pump house", ("Mill",5) => "Machine shop",
            ("Barn",1 or 3 or 5) => "Hayloft", ("Barn",2 or 4) => "Malthouse",
            ("Hangar",1 or 3 or 5) => "Freight shed", ("Hangar",2 or 4) => "Foundry",
            _ => Model
        };

        // Routes and sight need every cell touched by a wall, even a rotated corner.
        internal bool OwnsCell(Vector2 point) =>
            Contains(new Vector2(Mathf.Floor(point.x)+.5f,Mathf.Floor(point.y)+.5f),.5f*(Mathf.Abs(cos)+Mathf.Abs(sin)));

        internal IEnumerable<Vector2> FootprintCells(float margin=0)
        {
            float c=Mathf.Abs(cos), s=Mathf.Abs(sin);
            float dx=c*(half.x+margin)+s*(half.y+margin), dy=s*(half.x+margin)+c*(half.y+margin);
            int left=Mathf.CeilToInt(Center.x-dx)-1, right=Mathf.FloorToInt(Center.x+dx);
            int top=Mathf.FloorToInt(Center.y+dy);
            float padding=.5f*(c+s)+margin;
            for (int y=Mathf.CeilToInt(Center.y-dy)-1;y<=top;++y)
            for (int x=left;x<=right;++x)
            {
                var cell=new Vector2(x+.5f,y+.5f);
                if (Contains(cell,padding)) yield return cell;
            }
        }

        internal void SetDoor(Routes routes,Vector2 anchor)
        {
            Door=Doorstep(routes,anchor);
            if (Rubble && Walled) OpenRubble(routes,anchor);
        }

        const float DoorClearance=1.2f;
        internal static Vector2 RearDoor(Vector2 center,float yaw,float radius) =>
            Footprint.ToWorld(new Vector2(0,-radius-DoorClearance),center,yaw);

        // The nearest open ground in front of the opening that connects to the
        // rest of the district, widening out past fences, stones and trees.
        Vector2 Doorstep(Routes routes, Vector2 anchor)
        {
            if (Ring && routes.Reachable(Doorway,anchor,Travel.Foot)) return Doorway;
            // In the city the front door is where the plan has it, not in the middle of a round footprint.
            Vector2 front=City?.Entry ?? new Vector2(0,-Radius);
            var first=City!=null ? ToWorld(front+Vector2.down*DoorClearance) : RearDoor(Center,Yaw,Radius);
            // Behind the walls of the yards most of the ground in front is closed. The search by area below finds the way in at once.
            if (City!=null && routes.Reachable(first,anchor,Travel.Foot)) return first;
            for (float reach = DoorClearance; City==null && reach < 7; reach += .8f)
                for (int k = 0; k < 5; ++k)
                {
                    var p = k==0 && reach==DoorClearance ? first :
                        ToWorld(front+new Vector2((k+1)/2*(k%2 == 0 ? .9f : -.9f),-reach));
                    if (routes.Reachable(p,anchor,Travel.Foot)) return p;
                }
            // Buried or built up in front, he comes in from the nearest ground beside that.
            if (!routes.NearestReachable(anchor,first,Travel.Foot,out var door)) routes.Nearest(first,Travel.Foot,out door);
            return door;
        }

        // The FBX import mirrors model x before the prop turns into place.
        public Vector2 ToLocal(Vector2 world)
        {
            var d = world-Center;
            return new Vector2(-(d.x*cos-d.y*sin),d.x*sin+d.y*cos);
        }

        // Half the footprint's length and width, along the building's own axes.
        public Vector2 Half => half;

        // The side of a cube as large as the building. Its fall raises that much dust.
        internal float Bulk
        {
            get
            {
                float volume=4*half.x*half.y*Height, side=1;
                for (int i=0;i<12;i++) side=Mathf.Sqrt(Mathf.Sqrt(volume*side)); // the cube root
                return side;
            }
        }

        public Vector2 ToWorld(Vector2 local) =>
            Center+new Vector2(-local.x*cos+local.y*sin,local.x*sin+local.y*cos);

        public bool Contains(Vector2 world, float margin = 0)
        {
            if (Cleared) return false;
            var p = ToLocal(world);
            if (Mathf.Abs(p.x) > half.x+margin || Mathf.Abs(p.y) > half.y+margin) return false;
            if (City==null) return true;
            foreach (var part in City.Parts)
                if (p.x>=part.xMin-margin && p.x<=part.xMax+margin && p.y>=part.yMin-margin && p.y<=part.yMax+margin) return true;
            return false;
        }

        // Firing posts sit half a metre inside each window, facing out. The
        // window positions match the Blender layouts in works.py and district.py;
        // buildings with rooms are laid out in Rooms.
        static Vector2 Layout(string model, List<(Vector2, Vector2)> posts)
        {
            void Window(float x, float z, float fx, float fz) =>
                posts.Add((new Vector2(x-fx*.55f,z-fz*.55f),new Vector2(fx,fz)));
            switch (model)
            {
                case "Bunker":
                    // Three front slits with the gun in the middle. Two relief
                    // crew wait behind them, clear of the entrance.
                    foreach (float x in new[]{-1.05f,0,1.05f}) Window(x,Blueprint.Of(Works.Bunker).Muzzle.x,0,1);
                    posts.Add((new Vector2(-1.05f,-.55f),Vector2.up));
                    posts.Add((new Vector2(1.05f,-.55f),Vector2.up));
                    return Blueprint.Of(Works.Bunker).ModelSize*.5f;
                case "MGNest":
                    // Sight from the gun rest, inside the front sandbags.
                    posts.Add((new Vector2(0,.72f),Vector2.up));
                    posts.Add((new Vector2(-1,.35f),new Vector2(-.6f,.8f)));
                    posts.Add((new Vector2(1,.35f),new Vector2(.6f,.8f)));
                    return Blueprint.Of(Works.MGNest).ModelSize*.5f;
            }
            return Vector2.zero;
        }

        // Match the partitions, stairs and furniture in Art/interior.py and streets.py.
        // A post has a position, floor, cover beside the opening and a route
        // from the doorway as (x, z, floor) points. Halls join ways that lead to different posts. Other models use Layout.
        Vector2 Rooms(string model, List<(Vector2, Vector2)> posts, List<(float, Vector3[], Vector2)> rooms, List<Vector3[]> halls)
        {
            void Post(float x, float z, float fx, float fz, float storey, float cx, float cz, params Vector3[][] via)
            {
                var way = new List<Vector3>();
                foreach (var leg in via) way.AddRange(leg);
                var post = new Vector2(x,z);
                var facing = new Vector2(fx,fz);
                // A bent knee needs room behind the sill. Keep the 13 cm step
                // on the furnished side of the window without moving the firing line.
                var side = (new Vector2(cx,cz)-post).normalized;
                posts.Add((post,facing));
                rooms.Add((storey,way.ToArray(),post-facing*.12f+side*.05f));
            }
            Vector3[] W(params float[] p)
            {
                var a = new Vector3[p.Length/3];
                for (int i = 0; i < a.Length; ++i) a[i] = new Vector3(p[3*i],p[3*i+1],p[3*i+2]);
                return a;
            }
            const float foot=2.42f;
            Vector3[] Stairs() => W(.36f,-1.7f,0, .36f,foot,0, -.26f,foot,0, -.26f,-.8f,1, -.2f,-1.7f,1);
            void Terrace(float px,float pz,Vector3[] up)
            {
                if (!HasTerrace) return;
                // The second flight sits above the first. Keep to the left
                // of the hatch on the way to the rear parapet.
                var roof=W(.36f,-1.15f,1, .36f,foot,1, -.26f,foot,1, -.26f,-.8f,2);
                Post(0,-pz,0,-1,2,-.68f,-pz,up,roof);
                Post(-px,0,-1,0,2,-px,.7f,up,roof,W(-RopeSpan,RopeLine,2));
                Post(px,0,1,0,2,px,.7f,up,roof,W(RopeSpan,RopeLine,2));
                Post(-1.6f,pz,0,1,2,-1.05f,pz,up,roof,W(-1.2f,-.8f,2));
            }
            if (model=="Outpost")
            {
                // Follow the shorter arc from the entrance, leaving the four
                // landings between occupied places clear for through traffic.
                const int entry=Skirmish.PostRingSides/2;
                for (int i=1;i<Skirmish.PostRingSides;i+=2)
                {
                    var point=Skirmish.PostRingPoint(Vector2.zero,0,i);
                    var via=new Vector3[Mathf.Abs(i-entry)];
                    for (int j=0;j<via.Length;j++)
                        via[j]=Skirmish.PostRingPoint(Vector2.zero,0,entry+(i<entry ? -j : j));
                    posts.Add((point,point.normalized));
                    rooms.Add((0,via,point));
                }
                var plan=Blueprint.Of(Works.Outpost);
                return new Vector2(plan.Width,plan.Depth)*.5f;
            }
            if (Plan!=null)
            {
                float px=Plan.x-.55f, pz=Plan.z-.55f, cross=Plan.z-.86f, far=Plan.x-.88f;
                var up=TwoStorey ? Stairs() : null;
                for (int level=0;level<=(TwoStorey ? 1 : 0);++level)
                {
                    var entry=level==0 ? System.Array.Empty<Vector3>() : up;
                    var landing=W(0,-cross,level);
                    for (int side=-1;side<=1;side+=2)
                    {
                        float lane=side*far;
                        var aisle=W(lane,-cross,level);
                        float cover=level==0 ? Mathf.Max(.7f,Plan.display*.5f+.17f) : .7f;
                        // Leave the aisle only at the chosen window. There is no sidestep on the last leg.
                        foreach (float bay in Plan.frontBays)
                        {
                            float x=side*bay;
                            var turn=Plan.frontBays.Length==1 ? Array.Empty<Vector3>() : W(side*Mathf.Min(bay,far),-cross,level);
                            Post(x,-pz,0,-1,level,x-side*cover,-pz,entry,landing,turn);
                        }
                        foreach (float bay in Plan.backBays)
                        {
                            float x=side*bay;
                            var turn=Plan.backBays.Length==1 ? Array.Empty<Vector3>() : W(x,cross,level);
                            Post(x,pz,0,1,level,x-side*.7f,pz,entry,landing,aisle,W(lane,cross,level),turn);
                        }
                        foreach (float bay in Plan.SideWindows)
                        for (int end=-1;end<=1;end+=2)
                        {
                            float z=Plan.z*bay*end;
                            Post(side*px,z,side,0,level,side*px,z-end*.7f,entry,landing,aisle,W(lane,z,level));
                        }
                    }
                    if (up==null) continue;
                    // Along the back wall to the foot of the flight, clear of the well, and upstairs beside it.
                    float rear=Mathf.Abs(cross-foot)<.05f ? foot : cross, left=rear<foot ? -.86f : -.26f;
                    halls.Add(W(-far,cross,level, left,rear,level, left,foot,level, .36f,foot,level, .36f,rear,level, far,cross,level));
                    if (level==1) halls.Add(W(-.2f,-1.7f,1, .36f,-1.15f,1, .36f,foot,1));
                }
                if (Plan.sliding)
                {
                    Post(-DoorSashX,-pz,0,-1,0,-1.38f,-pz);
                    Post(DoorSashX,-pz,0,-1,0,1.38f,-pz);
                }
                Terrace(px,pz,up);
                return new Vector2(Plan.x,Plan.z);
            }
            switch (model)
            {
                case "Farm":
                case "Mill":
                {
                    float hx = model == "Mill" ? 3.1f : 2.845f, px = hx-.55f, lane = hx-.89f;
                    var kitchen = W(-.33f,-1.7f,0, -1.3f,-1.7f,0);
                    var living = W(.36f,-1.7f,0, 1.3f,-1.7f,0);
                    var back = W(.36f,-1.7f,0, .36f,1.8f,0, 1.3f,1.9f,0);
                    var pantry = W(-lane,-1.15f,0, -lane,1.35f,0);
                    var up = Stairs();
                    Post(-1.947f,-2.3f,0,-1,0,-1.167f,-2.3f,kitchen);
                    Post(1.947f,-2.3f,0,-1,0,1.167f,-2.3f,living);
                    Post(-1.6f,-2.3f,0,-1,1,-.95f,-2.3f,up,W(-1.3f,-1.7f,1));
                    Post(1.6f,-2.3f,0,-1,1,.95f,-2.3f,up,W(1.3f,-1.7f,1));
                    Post(-px,0,-1,0,0,-px,.72f,kitchen,W(-lane,-1.15f,0, -lane,-.35f,0));
                    Post(px,0,1,0,0,px,.72f,living,W(lane,-1.15f,0, lane,-.35f,0));
                    Post(-px,-1.3f,-1,0,1,-px,-.55f,up,W(-1.3f,-1.7f,1));
                    Post(px,-1.3f,1,0,1,px,-.55f,up,W(1.3f,-1.7f,1));
                    Post(-1.5f,2.3f,0,1,0,-.92f,2.3f,kitchen,pantry);
                    Post(1.5f,2.3f,0,1,0,.92f,2.3f,back);
                    Post(-px,1.3f,-1,0,1,-px,.55f,up,W(-1.3f,-1.7f,1, -lane,-.9f,1, -lane,.95f,1));
                    Post(px,1.7f,1,0,1,px,.95f,up,W(.36f,-1.15f,1, .36f,1.4f,1, 1.3f,1.4f,1));
                    Post(-px,-1.604f,-1,0,0,-px,-.8f,kitchen);
                    Post(px,-1.604f,1,0,0,px,-.8f,living);
                    Post(-px,1.604f,-1,0,0,-px,2.38f,kitchen,pantry);
                    Post(px,1.604f,1,0,0,px,2.38f,back);
                    Terrace(px,2.3f,up);
                    return new Vector2(hx,2.85f);
                }
                case "Hangar":
                {
                    // Walk up the two front ramps to the high side lights.
                    float gallery=GalleryRise/Pitch;
                    for (int z=-5;z<=5;z+=2)
                    for (int sign=-1;sign<=1;sign+=2)
                        Post(sign*3.55f,z,sign,0,gallery,sign*3.55f,z+.52f,
                            W(sign*1.15f,-5,0, sign*2.65f,-5,gallery, sign*2.93f,-5,gallery, sign*2.93f,z,gallery));
                    Post(-DoorSashX,-5.8f,0,-1,0,-1.45f,-5.8f);
                    Post(DoorSashX,-5.8f,0,-1,0,1.45f,-5.8f);
                    return new Vector2(4.1f,6.35f);
                }
                case "Barn":
                {
                    var left = W(0,-2.2f,0, -2.65f,-2,0);
                    var right = W(0,-2.2f,0, 2.65f,-2,0);
                    Post(-3.35f,-1.6f,-1,0,0,-3.35f,-.8f,left);
                    Post(3.35f,-1.6f,1,0,0,3.35f,-.8f,right);
                    Post(-3.35f,1.6f,-1,0,0,-3.35f,.8f,left,W(-2.65f,1.3f,0));
                    Post(3.35f,1.6f,1,0,0,3.35f,.8f,right,W(2.65f,1.3f,0));
                    Post(-2.4f,2.82f,0,1,0,-1.62f,2.82f,left,W(-2.65f,2.25f,0));
                    Post(0,2.82f,0,1,0,.78f,2.82f,left,W(-2.65f,2.25f,0, -.9f,2.3f,0));
                    Post(2.4f,2.82f,0,1,0,1.62f,2.82f,right,W(2.65f,2.25f,0));
                    Post(-DoorSashX,-2.82f,0,-1,0,-1.4f,-2.82f);
                    Post(DoorSashX,-2.82f,0,-1,0,1.4f,-2.82f);
                    return new Vector2(3.9f,3.37f);
                }
            }
            return Vector2.zero;
        }

        internal int Level(int post) { Settle(); return geometry[post].Level; }

        // Whoever is inside can fire at that place from a window, or throw a grenade there.
        internal bool Reaches(Battlefield map,Vector2 at)
        {
            if (Contains(at,Person.LongThrow)) return true;
            if ((at-Center).sqrMagnitude>Person.RifleRange*Person.RifleRange) return false;
            for (int i=0;i<Holders.Length;i++)
                if (Faces(i,at,readOnly:true) && Look.Through(map,this,i,at,Laws.StandingEye,smoke:false)) return true;
            return false;
        }

        // How far somebody on foot gets on his way before they do. A gap he is across before anyone has found him doesn't stop him.
        internal Vector2? LastCover(Battlefield map,Vector2 from,Vector2 to,float gap=0)
        {
            var way=new List<Vector2>();
            if (!map.Routes.Plan(from,to,Travel.Foot,way)) return null;
            var hidden=from;
            float seen=0;
            foreach (var corner in way)
                while (from!=corner)
                {
                    var next=Vector2.MoveTowards(from,corner,Skirmish.FightingInterval/2);
                    seen=Reaches(map,next) ? seen+(next-from).magnitude : 0;
                    if (seen>gap) return hidden;
                    from=next;
                    if (seen==0) hidden=from;
                }
            return hidden;
        }

        // A reservation chooses a window. Only physical arrival can exclude the
        // other side from an ordinary building. Works keep their staffing rules.
        internal bool Opposed(Person p)
        {
            if (!CanAdapt || Service!=null || !p.SeekingEntry) return false;
            if (Contested && Raid.For(p.Team)) return true;
            foreach (var holder in Holders)
                if (holder!=null) return holder.Team.Hostile(p.Team);
            return false;
        }

        internal EntryReport ReportFor(Person p,int tick)
        {
            if (!Contested || !p.Mobile || !(p.Inside || Raid.For(p.Team)) || Raid.For(p.Team) && !Raid.Men.Contains(p)) return default;
            bool attack=Raid.For(p.Team);
            int taken=Raid.Inside==0 ? 0 : 100*(spots.Length-Raid.Least)/spots.Length;
            return new EntryReport(Id,tick,Raid.Inside>0,attack ? taken : -taken,!attack,!DoorRemains,attack ? Raid.Storey : Raid.Held);
        }

        internal void Release(Person p, int post)
        {
            if (holders!=null && post >= 0 && post < Holders.Length && Holders[post] == p) Holders[post] = null;
        }

        internal void Census()
        {
            int count = 0, side = 0;
            if (holders!=null) foreach (var p in holders)
            {
                if (p == null || !p.Inside || p.Building != this || p.Health==Condition.Dead) continue;
                ++count;
                side = p.Team.Side;
            }
            Inside = count;
            Side = side;
        }
    }

    public sealed partial class Skirmish
    {
        public IReadOnlyList<Structure> Structures => Map.Structures;

        // Damage propagates over time. Even multiple simultaneous impacts
        // leave time for individual occupants to leave a failing room.
        internal void Damage(Structure b,float amount,Vector3 impact)
        {
            if (b != null && !b.Collapsed)
            {
                // On the deck or the head of its open stair. Bullets and light cannon only chip the parapet.
                if (amount>=.04f && impact.y>b.DeckHeight(Map)-1) b.ClearRoof(b.Side);
                if (b.Integrity==1 && b.PendingDamage==0) b.BreakOrigin=impact.Ground();
                float exposure=b.Exposure;
                float load=amount*exposure;
                b.StrikeWall(impact,load,Ticks);
                if (b.CanAdapt && load>=.09f) Kindle(b,Ticks,impact);
                bool shell=amount>=.04f;
                if (b.CanAdapt) amount=Laws.HouseLoss(amount,4*b.Half.x*b.Half.y*b.Levels);
                b.PendingDamage=Mathf.Min(b.Integrity,b.PendingDamage+amount*exposure);
                if (shell && b.CanAdapt && b.Integrity-b.PendingDamage<.5f) b.DriveOut(Map,Ticks);
            }
        }

        void Siege()
        {
            Map.HotWindows.Clear();
            foreach (var b in Map.Structures)
            {
                if (b.Rubble) { b.Census(); continue; }
                float change=Mathf.Min(.004f,b.PendingDamage);
                if (change>0)
                    foreach (var force in sides)
                        foreach (var job in force.Works)
                            if (job.Building==b) job.ResumeAt=Ticks+4*Production.TicksPerSecond;
                b.PendingDamage-=change;
                b.Integrity=Mathf.Max(0,b.Integrity-change);
                bool spread=Burn(b);
                if (b.Integrity<.00001f) b.Integrity=0;
                bool damaged=b.Stage>b.LastStage;
                if (damaged) TownDamage(b);
                if (b.Collapsed) Collapse(b);
                else
                {
                    b.Fire?.Radiate(b,Map,Ticks);
                    if (damaged) CancelInvalidWork(b);
                    if (damaged || spread || change>0 && b.LostWindows)
                    {
                        for (int i=0;i<b.Holders.Length;i++)
                            if (b.Holders[i] is Person holder && !b.SafePost(i)) holder.LosePost(Map,Ticks);
                        if (damaged && b.Side!=0) Desk(b.Side).LogAt(Ticks,DeskUpdate.Damaged,$"{b.Name} damaged / {b.Capacity} spaces left",true,b.Center);
                    }
                    b.KeepClear(Map,Ticks);
                    b.CoolRoof();
                    b.LastStage=b.Stage;
                    b.Census();
                    if (b.Contested) Storm(b);
                    else b.LeaveDoor(Ticks);
                    b.CloseRaid(Ticks);
                    b.CallBack(this);
                }
            }
        }

        // Reconcile competing plans before another side can finish on the same shell.
        void CancelInvalidWork(Structure b)
        {
            foreach (var force in sides)
                for (int i=force.Works.Count-1;i>=0;--i)
                {
                    var job=force.Works[i];
                    if (job.Building==b && !b.AcceptsWork(job.Type)) Cancel(job,why:b.Collapsed ? "building lost" : "building already in use");
                }
        }

        internal void Collapse(Structure b,bool takenDown=false)
        {
            // The open ground that his own door led to.
            var outside=Map.Routes.Reachable(b.Door,Map.Yard,Travel.Foot) ? Map.Yard : b.Door;
            b.Spread(Map.Routes);
            if (crews.TryGetValue(b,out var crew) && crew.Watch!=null)
                for (int i=crew.Watch.Count-1;i>=0;--i)
                {
                    var request=crew.Watch[i];
                    RefundTraining(request);
                    request.Cancel();
                }
            if (!takenDown && b.Service!=null)
            {
                b.Service.Lost=true;
                Desk(b.Service.Side).LogAt(Ticks,DeskUpdate.Destroyed,b.Service.Name+" destroyed",true,b.Center);
            }
            // Supersede the damage report before evacuation clears the occupant's side.
            if (!takenDown && b.Side!=0 && b.Side!=b.Service?.Side)
                Desk(b.Side).LogAt(Ticks,DeskUpdate.Collapsed,b.Name+" collapsed",true,b.Center);
            CancelInvalidWork(b);
            // Everyone bound for it, not only those holding a post: the overflow
            // waiting outside and anyone still on the way.
            foreach (var p in people)
            {
                if (takenDown && b.Service!=null && p.PostedAt==b.Service) (p.Posting,p.PostedAt)=(PostDuty.None,null);
                if (p.Building != b) continue;
                if (p.Inside) p.Eject(Map,Ticks);
                else p.LeaveRoom(Map);
            }
            System.Array.Clear(b.Holders,0,b.Holders.Length);
            b.Census();
            b.Abandon(Ticks);
            if (!takenDown && b.Walled)
            {
                b.FitRubble();
                b.SetDoor(Map.Routes,outside);
                KeepOpen(b,outside);
            }
            // Who was seen at a post stood in a room that is gone.
            System.Array.Fill(b.PostLostAt??=new int[b.Holders.Length],Ticks);
            if (takenDown) Map.ClearRubble(b);
            else
            {
                Map.Rubble(b);
                Map.CutSoot(b,Ticks);
                Map.RaiseDust(b,Ticks);
            }
            foreach (var roster in rosters)
                foreach (var team in roster)
                {
                    if (takenDown && b.Service!=null && team.ExitPost==b.Service) team.ExitPost=null;
                    Abandoned(team,b,takenDown);
                }
        }

        // The rubble of a tower can run up to the next house or close the end of a yard. The doors beside it open onto
        // free ground again, and whoever stood where it lies, or behind it, clambers out over it.
        void KeepOpen(Structure b,Vector2 outside)
        {
            float near=Reach(b);
            var around=Beside(b);
            foreach (var house in around)
                if (!house.Ring && !Map.Routes.Reachable(house.Door,outside,Travel.Foot)) house.SetDoor(Map.Routes,outside);
            foreach (var p in people)
            {
                if (p.Health==Condition.Dead || p.Inside || p.Aboard || p.Airborne || p.Climbing || p.Descent!=null || p.Team.Safe ||
                    DistanceSquared(p.Position,b.Center)>=near*near) continue;
                if (p.Team.Stats.Human) WalkOut(p);
                else if (p.Mobile) DriveOut(p,b,around);
            }

            void WalkOut(Person p)
            {
                float pace=p.Mobile ? 1 : .5f; // The rubble pushes a wounded man along.
                if (Map.Routes.Reachable(p.Position,outside,Travel.Foot)) return;
                for (float ring=.5f;ring<=24;ring+=.5f)
                    for (int k=0;k<16;k++)
                    {
                        var to=p.Position+Routes.Around(k)*ring;
                        if (!Map.Routes.Free(to,Travel.Foot) || !Over(p.Position,to) || !Map.Routes.Reachable(to,outside,Travel.Foot)) continue;
                        p.Clamber(b,to,pace,Ticks);
                        return;
                    }
            }

            // Only this heap may lie in his way.
            bool Over(Vector2 from,Vector2 to)
            {
                int steps=Mathf.CeilToInt((to-from).magnitude/.4f);
                for (int i=1;i<steps;i++)
                {
                    var at=Vector2.Lerp(from,to,(float)i/steps);
                    if (Map.Routes.Free(at,Travel.Foot)) continue;
                    if (!b.Contains(at,b.Spill+.7f)) return false;
                    foreach (var house in around) if (house.Contains(at,.3f)) return false;
                }
                return true;
            }
        }

        static float Reach(Structure b) => b.Half.magnitude+b.Spill+12;

        List<Structure> Beside(Structure b) => Map.Structures.FindAll(house => house!=b && !house.Cleared &&
            DistanceSquared(house.Center,b.Center)<Reach(b)*Reach(b));

        // A driver rolls straight on or back, whichever takes him clear sooner. Where neither does, tracks come round on
        // the spot first, as little as it takes.
        [LanLocal("Scratch for one tick")] readonly List<Vector2> wayOut=new();
        void DriveOut(Person p,Structure b,List<Structure> around)
        {
            const float Pace=1.5f;
            const int Turn=10;
            var half=Routes.WreckSize(p.Team);
            // Cut off from the yard already, any ground will do.
            bool road=Map.Routes.NearestReachable(Map.Yard,p.Position,Travel.Wheel,out _,24);
            if (Leads(p.Position) && Map.Routes.RollsOut(p.Position,p.Facing,half,p.Tracked))
            {
                if (p.Climbing) p.StopClimbing();
                return;
            }
            bool left=true, right=true;
            for (int turn=0;turn<(p.Tracked ? 90 : Turn);turn+=Turn)
                if (Out(turn,ref left) || turn>0 && Out(-turn,ref right)) return;

            bool Leads(Vector2 at) => !road ? Map.Routes.Free(at,Travel.Wheel) : Map.Routes.Reachable(at,Map.Yard,Travel.Wheel) && !Closes(at);

            // The gaps count by his own hull: this heap may leave room for a truck and none for a tank.
            bool Closes(Vector2 at)
            {
                var nav=Map.Routes;
                return p.Driver is { } driver && nav.Plan(at,Map.Yard,Travel.Wheel,wayOut,false,null,driver) && wayOut.Count>0 &&
                    !nav.Turns.Drives(nav,driver,at,wayOut) && b.Contains(nav.Turns.Stuck.nose,b.Spill+half.x);
            }

            bool Out(int turn,ref bool open)
            {
                var facing=turn==0 ? p.Facing : Person.Rotate(p.Facing,turn);
                open=open && !Map.Routes.Hits(p.Position,facing,half,true,p.Tracked,(p.Position,p.Facing));
                bool on=open, back=open;
                for (float roll=.5f;roll<=24 && (on || back);roll+=.5f)
                    if (Clear(roll,ref on) || Clear(-roll,ref back)) return true;
                return false;

                bool Clear(float roll,ref bool way)
                {
                    var to=p.Position+facing*roll;
                    way=way && !Map.Routes.Hits(to,facing,half,true,p.Tracked,(p.Position,p.Facing)) && Map.Routes.HullRoom(to,facing,half,p.Position,true,true) && !b.Contains(to,0) && !around.Exists(house => house.Contains(to,0));
                    if (!way || !Map.Routes.ParkingRoom(to,facing,half,p.Position,true) ||
                        !Map.Routes.RollsOut(to,facing,half,p.Tracked) || !Leads(to)) return false;
                    p.Clamber(b,to,Pace,Ticks);
                    return true;
                }
            }
        }

        void Abandoned(Section team, Structure b,bool takenDown)
        {
            if (team.AwaitsRounds && team.Accepted.Building==b.Id)
            {
                team.Accepted.Pause=OrderPause.None;
                team.Accepted.Purpose=team.Accepted.ResumePurpose;
                team.BrokenApproach=null;
            }
            else if (team.Garrison != b) return;
            // Detached diggers are outside the collapsed structure and missed the ejection pass.
            if (team.Work is { Type:Works.Trench }) EndApproach(team);
            // Occupants have already left. Only members still waiting for their
            // local message could be following an earlier order.
            foreach (var p in team.People)
                if (p.LastOrder<team.LastOrder) p.EndApproach(Map);
            team.Destination=team.Position;
            team.Garrison = null;
            team.Accepted.Building=null;
            if (takenDown) team.Respond(b.Name+" taken down",OrderReply.Update);
            else team.Respond(b.Name+" collapsed",OrderReply.Refused);
            if (team.CrewReturn is Vector2 place && team.Leader.Mobile)
                Transmit(team,Intent.Move,place,"Return from "+b.Name);
        }

        public bool Garrison(Group g,Structure b) => GarrisonOrder(g,b)==null;

        internal string GarrisonOrder(Group g,Structure b,Vector2 toward=default)
        {
            if (!Registered(g) || !g.Stats.Human) return "Select infantry first";
            if (UnitError(g,aboard:true) is string error) return error;
            if (b is not { Holdable:true }) return "This building can't be used";
            HoldPosition(Team(g),b,toward:toward.normalized);
            return null;
        }

        static bool CanWorkOn(Force f,Structure b) =>
            !b.Collapsed && (b.Side==0 || b.Side==f.Side) && (b.BuiltBy==0 || b.BuiltBy==f.Side) &&
            (b.Service==null || b.Service.Side==f.Side && !b.Service.Lost);

        static string StructureError(Force f,Structure b)
        {
            if (!CanWorkOn(f,b)) return "This building can't be used";
            foreach (var job in f.Works)
                if (job.Building==b) return "Work already in progress";
            return null;
        }

        public string RefitError(Structure b,Works type) => RefitQuote(Own,b,type).Error;

        internal OrderCheck RefitQuote(Force f,Structure b,Works type)
        {
            if (Winner!=0) return new OrderCheck("Battle over");
            var plan=Blueprint.Of(type);
            return Unfit(f,b,plan) is string error ? new OrderCheck(error) : f.Payable(plan.ConversionCost,plan.ConversionStaff);
        }

        string Unfit(Force f,Structure b,Blueprint plan)
        {
            bool stands=b!=null && Map.Structures.Contains(b), accepts=stands && b.AcceptsWork(plan.Type);
            if (!plan.Placeable)
            {
                if (!accepts) return "Nothing left to fortify";
                if (b.Nest && b.Integrity>=1) return "Choose Upgrade to bunker";
                if (b.Fortification>=Structure.Fortified && b.Integrity>=1) return b.Name+" is fully fortified";
                return StructureError(f,b);
            }
            if (plan.UpgradeOf!=null)
                return !accepts || b.BuiltBy!=f.Side ? "Choose your MG nest" :
                    StructureError(f,b) ?? Placement(f,plan.Type,b.Center,b.Yaw,nest:b);
            if (!plan.Adaptable || !stands || !b.CanAdapt) return "Choose a house, mill, barn or hangar";
            if (!accepts) return KnownSiteName(b.Service,f.Side) is string name ? "Already fitted as "+name : "This building can't be used";
            return StructureError(f,b);
        }

        // Work on a building that stands: sandbags and repairs, a roof for a nest, or a house fitted out.
        internal OrderCheck Refit(Structure b,Works type,IList<Group> crews=null,bool queue=false,int side=1)
        {
            var f=Of(side);
            var check=RefitQuote(f,b,type);
            if (!check.Success) return check;
            var job=new Assignment { Type=type, Side=side, Building=b, Start=b.Center, End=b.Center };
            // Sandbags follow the house. What is put into it has a front of its own.
            bool placed=job.Plan.Placeable;
            if (placed) job.Yaw=b.Yaw;
            Book(f,job,crews,queue);
            if (placed) Desk(side).LogAt(Ticks,DeskUpdate.Info,job.Name+" / "+b.Name);
            return new OrderCheck(null,warning:Danger(f,b.Center));
        }
    }
}

namespace Siltline
{
    // Holding a building: walk to the door, claim a post at a window, walk in
    // and face out. Leaving walks back out through the same door first.
    internal sealed partial class Person
    {
        public Structure Building { get; private set; }
        public int Post { get; private set; } = -1;
        public bool Inside { get; private set; }
        int relief=-1, reliefOrder=-1, nextWatch, nextResponse;
        int sillUntil, warnedUntil;
        Vector2 warning;

        // Call out a direction, never an unseen soldier. Only other sentries in
        // the same building hear it. They must acquire their own target as usual.
        void SillHit(Vector2 from,int tick,bool fell)
        {
            if (!AtPost || !Building.Walled || !Building.HasSill(Post) || Building.Contains(from)) return;
            if (Building.Faces(Post,from)) Building.Strike(Post,tick);
            nextResponse=tick;
            if (fell) return;
            danger=from;
            foreach (var mate in Building.Holders)
                if (mate!=null && mate!=this && !mate.Team.Hostile(Team)) mate.Warn(from,tick);
        }

        // Someone at a window with nothing else to watch turns to check, or goes to a window that faces it.
        internal void Warn(Vector2 from,int tick)
        {
            if (!AtPost || !Mobile || Target!=null || HasNews(tick) || tick<pressureUntil || tick<warnedUntil) return;
            warning=from;
            warnedUntil=tick+ContactMemory;
            nextResponse=tick+1+(ScanTurn&3);
            NextCheck=Mathf.Min(NextCheck,tick+1);
        }
        internal int Relief => relief;
        internal bool CrossingDoor => Inside && (exiting ? Underway ? course[step]<=0 : !BySill : relief<0 && behind<0);
        internal string IndoorPosition => !Inside ? null : exiting || leaving ? "Leaving" :
            behind<0 ? "Entering" : Underway && Building.StopAt(course[step]).y!=Lift ? "Stairs" :
            Building.Collapsed ? "Ground" : Lift>=Building.RoofLevel ? "Roof" : Lift>=Building.Pitch ? "Upstairs" :
            Lift>0 ? "Gallery" : "Ground";
        // Height of the floor under someone inside above the ground floor: up a flight of
        // stairs or on the upper floor of a farmhouse or mill.
        public float Lift { get; private set; }
        public bool AtPost => Inside && !Underway && !exiting && stand<0 && Post>=0 && patient==null;
        internal int ReportedPost => AtPost ? Post : -1;
        internal bool SeekingEntry => Mobile && HasTeamOrder && (Team.Accepted.Kind==Intent.Garrison || Team.Hiding) &&
            Team.Garrison==Building && Team.Work==null;
        // Where he goes in: the door, or his own way up into the rubble.
        Vector2 Entrance => Building.StopAt(Building.StepOutside(Post)).Ground();
        internal bool AtDoor(Battlefield map) => (Position-Entrance).sqrMagnitude<=
            (Building.LinkedEntrance ? .45f*.45f : DoorReachSquared) &&
            map.Routes.OpenSegment(Position,Entrance,Travel.Foot);
        bool CrawlsIn => Post>=0 && Duty is Duty.Moving or Duty.Waiting && !Inside && !Building.Opposed(this);
        // On the step, or beside the door of a held house. Closing up doesn't give up the claim.
        internal bool WaitingAtDoor(Battlefield map) => (!Pinned || CrawlsIn) && patient==null &&
            Duty is not (Duty.Resting or Duty.SeekingShelter) &&
            (!TravelPending && AtDoor(map) ||
             Building.Opposed(this) && BesideDoor(map) && (!TravelPending || Building.BesideDoor(Goal)));
        Structure after;
        bool exiting, displaced;
        int retry;
        const float DoorReachSquared=2.6f;

        internal void ChangeSlit(int slit)
        {
            Post=slit;
            if (!Inside) return;
            // The pit has become a room with ways of its own. Pick them up from its door.
            relief=-1;
            aside=Vector2.zero;
            step=end=0;
            behind=Building.Mark(slit,0);
            Span<int> route=stackalloc int[Building.LongestCourse];
            SetOut(route[..(exiting ? Out(route) : Toward(route,Building.Mark(slit)))]);
        }

        internal void YieldReservation()
        {
            Building.Release(this,Post);
            Post=-1;
            retry=0;
        }

        // Out of the house, or away from its door.
        internal void GiveGround(Battlefield map,int tick)
        {
            if (Inside) { LeaveRoom(map); return; }
            var away=Outside(map,tick);
            StopApproach();
            Goal=away;
            Route(map,away,Duty.Moving);
        }

        // A lost reservation and a lost room have different consequences.
        // Someone still outside can keep the same route to another window.
        internal void LosePost(Battlefield map,int tick)
        {
            if (Inside && Mobile) { TakeRefuge(); return; }
            if (Inside || !Mobile) { LeaveRoom(map); return; }
            Building.Release(this,Post);
            Post=Building.Reserve(this,map);
            if (Post<0) ApproachPost(map,tick);
        }

        // Losing a window does not condemn the house. Fall back to the nearest safe one, even on Hold Fire,
        // and take to the street only when there is none left.
        void TakeRefuge()
        {
            if (exiting || Fighting || patient!=null || relief>=0 && Building.SafePost(relief) && Building.Holders[relief]==null) return;
            int safe=Building.Refuge(this);
            if (safe<0) Exit(forced:true);
            else if (!BeginRound(safe,regardless:held>Urgency)) ++held;
        }

        public bool Hold(Battlefield map, Structure building, int number, bool turned=false)
        {
            if (number < LastOrder || !building.Holdable) return false;
            LastOrder = number;
            localHome=null;
            // Who lies dead on a floor takes no order: it would send him looking for another window.
            if (!Mobile && (!Inside || Health==Condition.Dead)) return false;
            Goal = building.Door;
            if (Inside)
            {
                if (Building != building) { after = building; Exit(); }
                else
                {
                    StayInside();
                    if (turned) WatchAnew(map);
                }
                return true;
            }
            if (turned && Building==building) YieldReservation();
            Claim(map,building);
            return ApproachPost(map,int.MaxValue);
        }

        // Told another way to watch, he goes to the window that is worth more now. It is an order, so Hold Fire doesn't keep
        // him where he is. Whoever is busy just now moves over later, on his watch.
        void WatchAnew(Battlefield map)
        {
            int tick=map.Routes.Game?.Ticks ?? 0;
            nextWatch=tick;
            if (!AtPost || !Mobile || leaving || Helper!=null || Team.Work!=null || Building.Serves(this) ||
                !HandsFree(tick) || !CanChangeWatch(tick)) return;
            var (best,gain)=Building.Improves(this,map);
            if (gain>=Structure.Settled) BeginRound(best);
        }

        // Where he had gone to ground by himself he doesn't stay behind.
        internal void Flee(Battlefield map,Structure house)
        {
            if (Duty is Duty.SeekingShelter or Duty.Resting && Helper==null && patient==null && !Inside)
            {
                StopHere();
                Duty=Duty.Waiting;
            }
            if (house!=null) Hold(map,house,Team.LastOrder);
            else Accept(map,MarchGoal,Team.LastOrder);
        }

        // A place of his own in this house, if one is free. He gives up the one he had in another.
        bool Claim(Battlefield map,Structure building)
        {
            if (Building!=building) Abandon();
            Building=building;
            Post=building.Reserve(this,map);
            return Post>=0;
        }

        // For somebody who will come in over the roof. The place stays his on the way there until he gives it up.
        internal bool Book(Battlefield map,Structure house)
        {
            if (!house.Hostile(Team.Side) && house.RoofOpen(Team.Side) && Claim(map,house)) return true;
            Abandon();
            return false;
        }

        // Down the rope onto the deck, and on from there like anybody else in the house. If the roof is gone by now, or the
        // house in other hands, he ends up beside it like a man whose room is gone.
        internal bool LandOnRoof(Battlefield map,int tick,Structure house)
        {
            LastOrder=Team.LastOrder;
            if (house.Hostile(Team.Side) && house.RoofOpen(Team.Side))
            {
                Abandon();
                Building=house;
                Goal=house.Door;
                if (house.Besiege(this,map,tick,above:true))
                {
                    int at=house.DeckStop(Position);
                    StepIn(map,tick,at,at,house.RoofLevel);
                    (stand,watched)=(at,-1);
                    var (stop,look)=house.Stand(this,tick);
                    TakeStand(stop,look);
                    return true;
                }
                house.Census();
            }
            if (!Book(map,house))
            {
                Building=house;
                Eject(map,tick);
                return false;
            }
            Goal=Entrance;
            StepIn(map,tick,house.Mark(Post),house.DeckStop(Position),house.RoofLevel);
            return true;
        }

        bool StepsIn(Battlefield map,Vector2 at) => OnStep((at-Goal).sqrMagnitude) && map.Routes.OpenSegment(at,Goal,Travel.Foot);

        // A hull that stands or lies across the doorstep leaves room beside it. Of the places he can step in from he takes the
        // nearest to him, so the one on his own side of it.
        bool BesideHull(Battlefield map,out Vector2 place)
        {
            const float stride=.5f;
            float nearest=float.PositiveInfinity;
            place=Goal;
            for (float x=-3*stride;x<=3*stride;x+=stride)
                for (float y=-3*stride;y<=3*stride;y+=stride)
                {
                    var at=Goal+new Vector2(x,y);
                    float way=(at-Position).sqrMagnitude;
                    if (way>=nearest || !StepsIn(map,at) || !map.Routes.Free(at,Travel.Foot) || !map.Routes.ParkedClear(at,at,Travel.Foot) ||
                        !map.Routes.Reachable(Position,at,Travel.Foot)) continue;
                    nearest=way;
                    place=at;
                }
            return nearest<float.PositiveInfinity;
        }

        bool ApproachPost(Battlefield map,int tick)
        {
            bool opposed=Post<0 && Building.Opposed(this), approach=Post>=0 || opposed;
            Goal=!approach ? Outside(map,tick) :
                opposed && Building.FormUp(this,map) is Vector2 place ? place : Entrance;
            if (patient != null || Duty == Duty.Resting && Health == Condition.Exhausted) return true;
            // The house is the cover. Whoever was on his way to some of his own turns round.
            if (Duty is Duty.SeekingShelter or Duty.Resting) StopHere();
            // Already in reach of his entrance, he queues here instead of trying to walk through the file to its centre.
            if (Post>=0 && AtDoor(map)) return Route(map,Position,Duty.Moving);
            // A blocked door can snap to a free cell too far away to enter.
            // Reject it once instead of repeatedly walking to that same cell.
            var entry=Goal;
            bool reachable=!approach || (Post<0 || map.Routes.ParkedClear(Goal,Goal,Travel.Foot) ?
                map.Routes.NearestReachable(Position,Goal,Travel.Foot,out entry,2) && StepsIn(map,entry) : BesideHull(map,out entry));
            if (reachable && Route(map,entry,Duty.Moving) && !Short) return true;
            LeaveRoom(map);
            return false;
        }

        // Orders other than "hold" take a garrisoned person out first. A hold
        // order in place keeps them at their post.
        bool Relocate(Vector2 at)
        {
            if (!Inside)
            {
                Abandon();
                return false;
            }
            if (Health==Condition.Dead) return true;
            if ((at-Position).sqrMagnitude < .01f && !Raiding) StayInside();
            else { after = null; Exit(); }
            return true;
        }

        public void LeaveRoom(Battlefield map)
        {
            if (Building==null) return;
            if (Inside)
            {
                if (!Mobile) Eject(map);
                else if (!exiting) Exit(forced:true);
                return;
            }
            StopApproach();
        }

        internal void Abandon()
        {
            Building?.Release(this,Post);
            Building = null;
            Post = -1;
        }

        // Back the way he came in, down the stairs and out through the door. Nobody walks into a fight for the
        // door or into people coming up the same stairs. Told to leave then, he goes over the sill of a back window if
        // there is one. Otherwise he stays of use where he is until they are through.
        void Exit(bool forced=false)
        {
            displaced=forced;
            if (exiting) return;
            // He sees to his comrade first. Only the loss of the room takes him away from him.
            if (patient!=null && !forced) { leaving=true; return; }
            Span<int> route=stackalloc int[Building.LongestCourse];
            // Whoever came in over the roof and is still nearer to it leaves that way, if there is a side to go down on.
            bool deck=Building.LeavesByRoof(this);
            int rope=deck ? Building.RopePost(this) : -1;
            if (deck && rope<0) { leaving=true; return; }
            int sill=!forced && !deck && Team.Garrison!=Building && Health==Condition.Fit && !Pinned && Building.Besieged(Team.Side) &&
                Building.Raid.Inside==0 && !Building.OutFront(Goal) ? Building.BackWindow(Mathf.Max(0,At),out _) : -1;
            route=route[..(deck || sill>=0 ? Toward(route,Building.Mark(deck ? rope : sill)) : Out(route))];
            leaving=!(forced && held>Urgency || (forced || sill>=0 || !Building.Contested || Post<0) && WayClear(route));
            if (leaving) return;
            relief=-1;
            held=0;
            exiting=true;
            // Another one goes first now, and he no longer waits for the grenade.
            if (Building.Raid is { } raid && raid.Point==this) raid.Point=null;
            SetOut(route);
            Duty=Duty.Moving;
        }

        // Reaffirming this building or holding in place cannot rewind an encounter.
        void StayInside()
        {
            leaving=false;
            Return();
        }

        internal void Return()
        {
            after=null;
            if (Fighting)
            {
                // He turns round where he is.
                if (!exiting) return;
                exiting=displaced=false;
                Span<int> back=stackalloc int[Building.LongestCourse];
                SetOut(back[..Toward(back,stand=Mathf.Max(0,At))]);
                return;
            }
            if (!Building.SafePost(Post))
            {
                // A halt or a repeated hold cannot put someone back into the room that forced him out.
                int safe=exiting ? Building.Refuge(this) : -1;
                if (!exiting) TakeRefuge();
                else if (safe<0 || !BeginRound(safe)) displaced=true;
                return;
            }
            if (!exiting && relief<0 && !resumeAfterAid) return;
            Span<int> route=stackalloc int[Building.LongestCourse];
            route=route[..Toward(route,Building.Mark(Post))];
            // With others close behind he goes along with them and turns round once they have passed.
            if (!WayClear(route))
            {
                if (exiting) after=Building;
                return;
            }
            exiting=displaced=false;
            relief=-1;
            SetOut(route);
        }

        // He has a place in the house or is in line to take one. Whoever it has no room for stands in the open like anybody else.
        bool Housed => Building!=null && (Post>=0 || Building.Opposed(this));

        // Clear of the entrance, behind the nearest cover to it. Use the same live claims as other walkers
        // so separate squads heading to a full house don't pick the same spot.
        Vector2 Outside(Battlefield map, int tick)
        {
            var b = Building;
            bool Open(Vector2 at) => !b.BesideDoor(at) && !b.ThroughFight(Position,at) && !b.Contains(at,.5f) &&
                map.RoomFor(this,at,reserved:true) && map.Routes.Reachable(Position,at,Travel.Foot);
            // Whoever is hidden here from the gun he knows of has no reason to run past the door to another wall.
            if (Sheltered && Alarm(tick).HasValue && Skirmish.NearPlace(b.Door,Position) && Open(Position)) return Position;
            // If he had a post of his own in a trench close by, he waits there.
            if ((MarchGoal-b.Door).sqrMagnitude<=Battlefield.RefugeReach*Battlefield.RefugeReach &&
                map.RefugeGround(MarchGoal,out _,out bool floor,Team.Side) && floor && Open(MarchGoal)) return MarchGoal;
            var threat = Alarm(tick) ?? b.Center+map.Outward(Team.Side,b.Center).normalized*RifleRange;
            if (map.CoverBy(b.Door,Team.Side,threat,Open) is Vector2 cover) return cover;
            // If every stop is taken, wait here until a post opens.
            var clear = map.Shelter(b.Door,available:Open,open:true);
            return clear==b.Door ? Position : clear;
        }

        // Outside with a building to hold: step in when at the door and a post
        // is free, otherwise wait in cover nearby and try again.
        void Approach(Battlefield map, int tick)
        {
            // Nobody lingers in front of a held door until his next look at it.
            bool exposed=Building.Contested && Building.InLine(Position) && BesideDoor(map);
            if (tick<retry && Post<0 && !exposed) return;
            bool atDoor=AtDoor(map);
            if (tick<retry && !atDoor) return;
            retry = tick+20+ScanTurn%7;
            if (Building.Contested && !Building.Raid.For(Team)) { KeepOff(map,tick); return; }
            if (Post<0 && Building.Opposed(this))
            {
                if (!atDoor && !BesideDoor(map)) { ApproachPost(map,tick); return; }
                if (tick<Building.DoorFreeAt) { retry=Building.DoorFreeAt; return; }
                if (Building.Besiege(this,map,tick)) { AwaitEntry(map,tick); return; }
            }
            if (Post < 0) Post = Building.Reserve(this,map);
            if (Post < 0)
            {
                // At the door, or as near to it as the others let him.
                if (!atDoor && !Short) return;
                Goal=Outside(map,tick);
                if (Goal!=Position) Route(map,Goal,Duty.Moving);
                return;
            }
            if (!atDoor) { ApproachPost(map,tick); return; }
            Goal=Entrance;
            if (tick<Building.DoorFreeAt) return;
            if (!MayEnter(map,tick,Building.Mark(Post))) { StepBeside(map); return; }
            // The approach can outlast the report. Choose again here, while
            // all windows still share the same entrance and the claim is ours.
            if (Building.CanAdapt && Team.Work==null && PostedAt==null)
            {
                // An escort may reach the door before the team's shooter.
                foreach (var mate in Team.People)
                    if (mate!=this && mate.Building==Building && mate.Post>=0 && mate.CanReserveShot)
                        mate.ChooseWindow(map,tick,waiting:true);
                ChooseWindow(map,tick);
            }
            StepIn(map,tick,Building.Mark(Post));
        }

        // Through the door and on to a stop of the house.
        void StepIn(Battlefield map,int tick,int goal)
        {
            Building.DoorFreeAt=tick+(Building.Contested ? Structure.Abreast : 9);
            AdvanceDoorQueue(map,tick);
            StepIn(map,tick,goal,Building.StepOutside(Post),Building.Sunk ? Building.Surface(Position) : Building.DoorLift);
        }

        // From here on he is in the house and walks there from this stop.
        void StepIn(Battlefield map,int tick,int goal,int stop,float lift)
        {
            DropContact(tick);
            steps.Clear();
            pendingFoot=Short=Stalled=false;
            destination=Position;
            Inside = true;
            // Whoever reports before the next look round says so too.
            if (Building.Contested && Building.Raid.Men.Contains(this)) ++Building.Raid.Inside;
            Lift=lift;
            Stance=Stance.Crouch;
            UpdateCover(map,tick);
            exiting = false;
            behind=stop;
            Span<int> route=stackalloc int[Building.LongestCourse];
            int n=stop<0 ? In(route,goal) : Toward(route,goal);
            if (n==0) route[n++]=goal;
            SetOut(route[..n]);
            gait=Mathf.Max(0,Vector2.Dot(Velocity,(Building.StopAt(course[step]).Ground()-Position).normalized));
            Duty = Duty.Moving;
        }

        bool CanReserveShot => !Inside && Mobile && !Pinned && PostedAt==null && !Team.HoldFire &&
            (ServesLauncher ? HasTube : Ammo>0 && MemberRole==Role.Sniper);

        void ChooseWindow(Battlefield map,int tick,bool waiting=false)
        {
            if (WatchReport(tick) is not { } report) return;
            bool shot=CanReserveShot && report.contact is Sighting seen && DirectWeapon(seen.Vehicle,airborne:seen.Airborne);
            if (waiting && !shot) return;
            int better=Building.Response(this,map,report,shot);
            if (better>=0) ChangePost(better);
        }

        void ChangePost(int other)
        {
            var waiting=Building.Holders[other];
            if (waiting!=null)
            {
                if (waiting.Inside!=Inside || waiting.Mobile && waiting.Team!=Team) return;
                if (Inside)
                {
                    // Both claims change together. Nobody fires again until he reaches his new window.
                    Span<int> mine=stackalloc int[Building.LongestCourse];
                    Span<int> his=stackalloc int[Building.LongestCourse];
                    mine=mine[..Toward(mine,Building.Mark(other))];
                    his=his[..waiting.Toward(his,Building.Mark(Post))];
                    if (!WayClear(mine) || waiting.Mobile && !waiting.WayClear(his)) return;
                    SetOut(mine);
                    waiting.SetOut(his);
                    waiting.drawn=!waiting.Mobile;
                }
                if (!waiting.Mobile) waiting.Helper?.Release();
                waiting.Post=Post;
            }
            Building.Holders[Post]=waiting;
            Post=other;
            Building.Holders[Post]=this;
        }

        internal bool CanYieldWindow(int tick) => MemberRole==Role.Line && AtPost && !leaving && Duty==Duty.Holding &&
            CanBreakOff(tick) && CanChangeWatch(tick) && !Reloading(tick) && !BringingTube;

        // He keeps the old post for as long as the way to the other one leads back along his own, so that an interrupted
        // round can always go back to it. Going for good he gives it up at once. False while the way there is taken.
        bool BeginRound(int other,bool automatic=false,bool regardless=false,bool forGood=false)
        {
            Span<int> route=stackalloc int[Building.LongestCourse];
            route=route[..Toward(route,Building.Mark(other))];
            if (!regardless && !WayClear(route)) return false;
            // Remain on holding duty: a round isn't a new march order.
            exiting=displaced=false;
            reliefOrder=automatic ? Team.LastOrder : -1;
            relief=-1;
            int own=Building.IndexOn(Post,behind);
            if (!OnStop) own=Mathf.Max(own,Building.IndexOn(Post,course[step]));
            foreach (int mark in route)
            {
                int back=Building.IndexOn(Post,mark);
                if (forGood || back<0 || back>=own) break;
                own=back;
                fork=mark;
                relief=other;
            }
            if (relief<0) ChangePost(other);
            SetOut(route);
            return true;
        }

        internal void CancelWatch()
        {
            if (relief>=0 && reliefOrder>=0) Return();
        }

        // Where those are who fire at them: seen, reported, or only the side the rounds come from.
        Vector2? Shooter(int tick) => !UnderFire(tick) && !Team.Answer.Active(tick) ? null : WatchReport(tick)?.point ??
            (Team.Answer.Active(tick) ? Team.Answer.Fire?.at ?? Building.Center+Team.Answer.From*(Building.Radius+WatchRange) : null);

        internal (Vector2 point,Sighting? contact)? WatchReport(int tick)
        {
            if (DirectedTarget is Sighting priority)
                return (priority.Position,priority);
            if (Team.SuppressArea is { } area) return (area.at,null);
            var news=RecentReport(tick);
            // Sent after a vehicle, the man with the weapon for it goes to the window that looks on it, seen from there yet or
            // not. Only another vehicle takes his mind off it.
            if (Target==null && Team.Accepted.Quarry is Sighting prey && prey.Key!=news?.Key && HasMissileFor(prey) &&
                !(news is Sighting other && HasMissileFor(other))) return (prey.Position,prey);
            // A newer call about somebody else need not displace the only sighting he can act on.
            if (Target==null && news is Sighting latest && Heard is Sighting heard && Seen is Sighting seen &&
                seen.Key!=heard.Key && !DirectWeapon(latest.Vehicle,airborne:latest.Airborne))
            {
                var alternative=latest.Key==heard.Key ? seen : heard;
                if (!alternative.ByEar && Sighting.Recent(alternative.At,-1,tick) && DirectWeapon(alternative.Vehicle,airborne:alternative.Airborne))
                    news=alternative;
            }
            if (news is Sighting report && (Target!=null || tick>=pressureUntil || report.At>=pressureUntil-PressureMemory))
                return (report.Position,report);
            if (tick<pressureUntil && !Building.Contains(danger)) return (danger,null);
            if (tick<warnedUntil) return (warning,null);
            return null;
        }

        // To stay put is an order of its own. How to stand or shoot is none, and says nothing about the window.
        bool FreeToShift => LastOrder>=Team.LastOrder && !Team.Holding && !Team.HoldFire &&
            !Team.ForcedTarget.HasValue && Team.Work==null && patient==null && Helper==null;

        // Not in the middle of a burst or a throw, and no grenade in the room.
        bool HandsFree(int tick) => ActiveBurst==0 && tick>=FireUntil && tick>=ThrowUntil && tick>=GrenadeCoverUntil;

        // No order keeps him where he is, and nothing he is in the middle of.
        bool CanBreakOff(int tick) => FreeToShift && !DirectedTarget.HasValue && !Team.SuppressArea.HasValue && Posting!=PostDuty.Runner &&
            !Pinned && HandsFree(tick);

        // Whoever holds a work holds all of it: also on Hold he steps over to its gun.
        internal bool CanTakeGun(int tick) => AtPost && Duty==Duty.Holding && Health==Condition.Fit && !ServesLauncher && !Pinned && !leaving &&
            Helper==null && Team.Work==null && HandsFree(tick);

        bool CanChangeWatch(int tick) =>
            Mobile && Team.Work==null && Target==null && !Pinned &&
            tick>=GrenadeCoverUntil && (!Ducked || tick>=alarmUntil) && !UnderPressure && tick>=FireUntil && tick>=ThrowUntil;

        // Nothing keeps him from going to another window by himself.
        internal bool CanStroll(int tick) => Inside && AtPost && Health==Condition.Fit && !leaving && !DirectedTarget.HasValue &&
            !Team.SuppressArea.HasValue && FreeToShift && HandsFree(tick) && !Reloading(tick) && !Guiding(tick) && CanChangeWatch(tick) && !UnderFire(tick);

        void Watch(Battlefield map,int tick)
        {
            var outward=Building.Facing(Post);
            // Confirmed tracking takes priority over a later radio call. A report
            // only supplies its recorded position, never a live actor in fog.
            var report=WatchReport(tick);
            // He stays on the place he answers fire from while he ducks, reloads or is pinned between two bursts.
            var at=Target==null && !DirectedTarget.HasValue && !Team.SuppressArea.HasValue && AnswerLine ? Team.Answer.Fire?.at ?? report?.point : report?.point;
            Vector2 toward=Target!=null && tick<LookUntil ? LookFacing :
                at is Vector2 point && Building.Faces(Post,point) ? point-ContactPoint(point) : Team.Watches(Building);
            bool ahead=Vector2.Dot(toward,outward)>0;
            // Eyes and head do the looking. The body comes round for what the rifle no longer reaches from here, and then all
            // the way. Once it has been quiet he squares up to the window again.
            if (Laying(tick)) face=Facing;
            else
            {
                if (ahead) toward=Rotate(outward,Mathf.Clamp(BattleMath.SignedAngle(outward,toward),-72,72));
                else toward=LastWord(tick).HasValue && face!=Vector2.zero ? face : outward;
                bool turning=face==Vector2.zero || Vector2.Dot(Facing,face)<.9999f;
                if (turning || Vector2.Dot(face,toward)<AimedShare) face=toward;
                Facing=Rotate(outward,Mathf.MoveTowardsAngle(BattleMath.SignedAngle(outward,Facing),
                    BattleMath.SignedAngle(outward,face),ahead ? 9 : 5));
            }
            Reconsider(map,tick,report);
        }

        // His eyes go from corner to corner while his body stays where it is. For the picture only.
        internal Vector3 LookRound(int tick)
        {
            // Nor does he look round where he was told which way to watch and his window looks that way.
            if (Pinned || LastWord(tick).HasValue || UnderFire(tick) || Vector2.Dot(Building.Facing(Post),Team.Watches(Building))>0) return default;
            int glance=(tick+ScanTurn*37)/(60+ScanTurn*7%41);
            return Rotate(Building.Facing(Post),(glance&1)==0 ? 0 : ((glance&2)==0 ? -1 : 1)*(23+(ScanTurn+glance*7)%20)).World(0);
        }

        // On a drone or a piece of ground he brings his weapon round himself. His post must not turn him back.
        bool Laying(int tick) => Target==null && tick<LookUntil;

        // Is there a better place for him by now?
        void Reconsider(Battlefield map,int tick,(Vector2 point,Sighting? contact)? report)
        {
            bool automatic=!DirectedTarget.HasValue && !Team.SuppressArea.HasValue;
            if (leaving || automatic && (!FreeToShift || !HandsFree(tick) || Reloading(tick) || Guiding(tick))) return;
            // Rounds strike his window: below the sill he makes off along the floor, whoever is in view and however
            // hard he is pressed. The wall is between them.
            bool struck=Building.Struck(Post,tick) && Startled(tick) && Ducked && report.HasValue && Building.CanAdapt &&
                FreeToShift && HandsFree(tick);
            // The trench of an outpost covers him on the way.
            if (!struck && !(Building.Ring ? Target==null && CanBreakOff(tick) : CanChangeWatch(tick))) return;
            if (report.HasValue)
            {
                if (tick<nextResponse) return;
                nextResponse=tick+(struck ? 4 : 7+ScanTurn%5);
            }
            else
            {
                if (Health!=Condition.Fit || tick<nextWatch || UnderFire(tick)) return;
                nextWatch=tick+40+ScanTurn%23;
            }
            int other=Building.Round(this,map,tick,report);
            if (other<0) return;
            if (Building.Holders[other]!=null) { ChangePost(other); return; }
            BeginRound(other,automatic);
        }

        void Indoors(Battlefield map,int tick)
        {
            // Under a comrade's hands he keeps still.
            if (Helper!=null) { gait=0; Velocity=Vector2.zero; return; }
            if (patient!=null && AidInside(tick)) return;
            if (Fighting)
            {
                if (!Building.Contested && !exiting) StandDown(map,tick);
                if (Fighting) { Fight(map,tick); return; }
            }
            // Nobody changes windows while there is a fight at the door, or once the reason to has gone.
            if (relief>=0 && (Building.Contested && Building.SafePost(Post) || reliefOrder>=0 && (Pinned && !Building.Struck(Post,tick) || !FreeToShift ||
                Team.LastOrder!=reliefOrder || Building.Holders[relief]!=null || !Building.SafePost(relief) ||
                Building.Shelled(this,relief)))) Return();
            if (exiting && after==Building) Return();
            else if (exiting && !displaced && !BySill && Building.Contested && Building.SafePost(Post))
            {
                // The way out leads into that fight. Back to his window until it is decided.
                var next=after;
                Return();
                after=next;
                leaving=!exiting;
            }
            if (leaving)
            {
                if (displaced) ++held;
                Exit(displaced);
            }
            else if (!exiting && (!Building.SafePost(Post) || Building.Shelled(this,Post) && !Building.Contested &&
                CanBreakOff(tick) && Building.Refuge(this)>=0)) TakeRefuge();
            else if (resumeAfterAid) Return();
            // Done with his comrade, he waits beside him until the way out or back to his window is clear.
            if (resumeAfterAid && !exiting) { gait=0; Velocity=Vector2.zero; return; }
            if (!Underway && BySill) { ClimbOut(map,tick); return; }
            if (Underway)
            {
                if (!Walk(tick,out bool landing)) return;
                // Reconsider a directed shot at a fork or landing, never halfway up a flight.
                bool turning=relief>=0 && behind==fork;
                if ((turning || landing) && Duty==Duty.Holding && !exiting && Building.SafePost(Post) && CanChangeWatch(tick) &&
                    DirectedTarget is Sighting order)
                {
                    int other=Building.Response(this,map,(order.Position,order));
                    if (other>=0 && other!=relief && BeginRound(other)) return;
                    if (other<0 && relief>=0) { GoBack(); return; }
                }
                if (turning) { TurnOff(map,tick); return; }
                // Fired at on the way in, he takes the first window that looks out on the gun, if they have an answer to it. His own
                // place can wait. On the way out he goes on: turned back, he stayed in the house and its order was lost.
                if (Underway && !exiting && Duty==Duty.Moving && !Pinned && !Team.RunsFromArmour && !ServesLauncher && FreeToShift && !DirectedTarget.HasValue &&
                    !Team.SuppressArea.HasValue && Shooter(tick) is Vector2 enemy && Building.First(this,enemy) is >=0 and int window) BeginRound(window,forGood:true);
                if (Underway) return;
                if (exiting)
                {
                    if (behind==Structure.Street) ClearingDoor=Building;
                    if (BySill) ClimbOut(map,tick);
                    else FinishExit(map,tick,displaced);
                    return;
                }
                // A long climb is not time spent on watch.
                nextWatch=tick+(Duty==Duty.Holding ? 300 : 240)+ScanTurn%97;
                nextResponse=tick;
                NextCheck=tick+1;
            }
            Velocity = Vector2.zero;
            if (Duty != Duty.Resting && Duty != Duty.Recovering) Duty = Duty.Holding;
            if (CanTakeGun(tick) && Building.IdleGun(this,tick) is >=0 and int gun)
            {
                if (Building.Holders[gun]!=null) ChangePost(gun);
                else BeginRound(gun);
                if (Underway) return;
            }
            if (Duty==Duty.Holding && (Building.Walled || Building.Bunker && Building.HasPort(Post)))
            {
                Watch(map,tick);
                return;
            }
            var facing=Building.Facing(Post);
            var report=WatchReport(tick);
            if (Building.Ring && Duty==Duty.Holding)
            {
                var front=report is { } threat ? (threat.point-Building.Center).normalized : map.Outward(Team.Side,Building.Center).normalized;
                if (Vector2.Dot(facing,front)>=0) facing=(front+facing).normalized;
            }
            if (!Laying(tick)) TurnOnFoot(facing);
            if (Duty==Duty.Holding) Reconsider(map,tick,report);
        }

        // Where the ways to the two posts part. Another approach may have become the threatened one meanwhile.
        void TurnOff(Battlefield map,int tick)
        {
            bool safe=Building.SafePost(Post);
            if (safe && reliefOrder>=0 && WatchReport(tick) is { } report)
            {
                int best=Building.Response(this,map,report);
                if (best<0) { GoBack(); return; }
                if (best!=relief && BeginRound(best,automatic:true)) return;
            }
            if (Building.Holders[relief]!=null || !Building.SafePost(relief) || safe && (Building.Contested || Pinned && !Building.Struck(Post,tick))) { GoBack(); return; }
            ChangePost(relief);
            relief=-1;
        }

        // From the fork on to his own post after all.
        void GoBack()
        {
            relief=-1;
            step=end;
            Span<int> route=stackalloc int[Building.LongestCourse];
            SetOut(route[..Toward(route,Building.Mark(Post))]);
            if (!Building.SafePost(Post)) TakeRefuge();
        }

        // Over the sill, one man after the other.
        void ClimbOut(Battlefield map,int tick)
        {
            gait=0;
            Velocity=Vector2.zero;
            int post=Building.BackWindow(At,out var way);
            // The window is gone, or he can't get over it any more: back to his own, and out by the door when its turn comes.
            if (post<0 || Building.Mark(post)!=At || Health!=Condition.Fit || Building.OutFront(Goal))
            {
                var next=after;
                Return();
                after=next;
                leaving=!exiting;
                return;
            }
            if (Pinned) return;
            foreach (var mate in Team.People)
                if (mate.Climbing && mate.WallLink.Wall?.Id==Building.SillId(post)) return;
            var sill=Building.SillWall(post);
            WallLink=new(sill,Position,way.foot);
            ClimbStart=tick;
            ClimbTicks=ClimbTime(sill.Material,false);
            var over=(way.foot-Position).normalized;
            FinishExit(map,tick,displaced);
            Facing=over;
            Stance=Stance.Stand;
            Exposed=true;
        }

        // He stays on the floor where he fell, and his window is free for the living. So is the one he was on his way to.
        internal void LieStill()
        {
            Building.Release(this,Post);
            Post=relief=reliefOrder=-1;
        }

        // Retire only the old firing gesture. The round and its timing survive ejection.
        internal int EjectedFireUntil { get; private set; }

        // Only the original event inflicts injury. Losing a room is not a
        // second, blanket health penalty for everybody who occupied it.
        public void Eject(Battlefield map,int tick=0)
        {
            EjectedFireUntil=FireUntil;
            var door = Building != null ? Entrance : Position;
            var edge=AtPost && Building.HasPort(Post) ? Building.Window(Post)+Building.Facing(Post)*1.8f : Position;
            var spot = edge+new Vector2(BattleMath.Sin(ScanTurn*2.4f),BattleMath.Cos(ScanTurn*2.4f))*.52f;
            var routes=map.Routes;
            // A window can face a fenced pocket; a later work can also block
            // the original doorstep. Never recover to an unchecked door.
            if (!routes.NearestReachable(door,spot,Travel.Foot,out spot,5) &&
                !routes.Nearest(door,Travel.Foot,out spot))
                routes.Nearest(door,Travel.Foot,out spot,routes.Size.Width);
            if (!Mobile && Building is { Collapsed:false } house && house.BesideDoor(spot))
                spot=CasualtySpot(map,house,spot);
            Previous=Position=spot;
            Velocity=Vector2.zero;
            FinishExit(map,tick,displaced || !exiting && !leaving);
        }

        // Fallen men cannot step aside for a file leaving the house or forming up along the wall.
        Vector2 CasualtySpot(Battlefield map,Structure house,Vector2 spot)
        {
            var approach=house.Door+(house.ToWorld(Vector2.down)-house.Center)*2.5f;
            var places=house.DoorPlaces(map);
            bool Clear(Vector2 at)
            {
                if (Battlefield.DistanceToLine(at,house.Doorway,approach)<Skirmish.ProneRear+RoadUser.Shoulder) return false;
                foreach (var place in places)
                    if (Skirmish.FromBody(place.at-at,Facing).sqrMagnitude<Skirmish.BodyGap*Skirmish.BodyGap) return false;
                return true;
            }
            // In a confined yard keep the reachable ground rather than strand a wounded man.
            return map.Routes.NearestReachable(house.Door,spot,Travel.Foot,out var beside,5,Clear) ? beside : spot;
        }

        // The others dig. He has heard the order and stays at his post.
        internal void KeepWatch(int serial) => LastOrder=serial;

        void FinishExit(Battlefield map,int tick,bool forced)
        {
            // The way outside begins here for whoever came out for a comrade.
            var comrade=patient is { Inside:false } ? patient : null;
            Release();
            Inside=exiting=displaced=Ducked=Exposed=resumeAfterAid=false;
            stand=watched=-1;
            GrenadeCoverUntil=sillUntil=warnedUntil=0;
            relief=-1;
            step=end=held=0;
            behind=Structure.Street;
            leaving=false;
            aside=Vector2.zero;
            gait=0;
            Lift=0;
            steps.Clear();
            pendingFoot=Short=Stalled=false;
            face=Vector2.zero;
            var target=after;
            after=null;
            if (Mobile)
            {
                // Check the last known direction again in the open. A report
                // can turn the head, but only a new observation finds a contact.
                DropContact(tick);
                if (tick>=pressureUntil && RecentReport(tick) is Sighting report)
                {
                    danger=report.Position;
                    alarmUntil=Mathf.Max(alarmUntil,tick+24);
                }
                if (tick<alarmUntil)
                {
                    glanceUntil=tick+20;
                    TurnOnFoot(danger-Position);
                }
                if (forced)
                {
                    // A lost room has no ordered destination. Spread along the
                    // remaining walls, or reassess the ground around the rubble.
                    Goal=Building is { Collapsed:false } ? Outside(map,tick) : Position;
                    nextCover=tick+ScanTurn%6;
                }
            }
            Abandon();
            destination=Position;
            if (!Mobile)
            {
                // Whoever was told to go still has somewhere to be once he is on his feet.
                if (forced) Goal=Position;
                Duty=Duty.Recovering;
                return;
            }
            Duty=Duty.Waiting;
            if (comrade!=null)
            {
                resumeAfterAid=true;
                Assist(map,comrade,tick:tick);
            }
            else if (target is { Holdable:true }) Hold(map,target,LastOrder);
            else if (target!=null) Goal=Position;
            else if (Goal!=Position) Route(map,Goal,Team.Party>=0 ? Duty.Returning : Duty.Moving);
            UpdateCover(map,tick);
        }
    }
}
