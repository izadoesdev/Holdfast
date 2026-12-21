using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A district building or ruin that people can enter and hold.
    // The building is public scenery, so its sandbags and damage are visible to
    // anyone looking; who is inside reaches a command post only through roll
    // calls from its own garrison or sightings by the other side.
    public sealed class Structure
    {
        internal bool GunPost(int post) => post>=0 &&
            (Model=="MGNest" || Model=="Bunker" && post==1 && Service==null);

        public const int Fortified = 2, Price = 60;
        public readonly int Id;
        internal int BuiltBy;
        public Site Service { get; internal set; }
        public bool CanAdapt { get; }
        internal bool CrewWork => Model is "MGNest" or "Bunker" or "Outpost";
        internal bool FixedDeck => CanAdapt || HasFixedGun;
        public string Model { get; private set; }
        public string Name { get; private set; }
        public readonly int Variant;
        internal readonly BuildingPlan Plan;
        internal readonly Masonry Shell;
        internal bool HasPorch => CanAdapt && Floor>.3f;
        public bool HasTerrace => TwoStorey && (Plan?.terrace ?? Variant>=3);
        public bool RoofAccess => HasTerrace && Stage<3;
        internal bool DoorRemains => !Damaged && !doorBlown && (Stage==0 || (BreakOrigin-Doorway).sqrMagnitude>=4);
        // A damaged terrace may still shelter the floor below after access closes.
        internal bool Tower => Plan?.family=="apartments";
        internal bool RoofRemains => !Collapsed && (Stage<3 || HasTerrace || Tower);
        internal float Overhead => Collapsed || Model is "Ruin" or "Outpost" or "MGNest" ? 0 :
            CanAdapt && !RoofRemains ? (TwoStorey ? Upstairs : 0) : HasTerrace ? RoofLevel : WallHeight-Floor;
        public float DoorHalfWidth => Model switch
        {
            "Farm"=>.55f, "Mill"=>.65f, "Barn"=>1.1f, "Hangar"=>1.3f, _=>Plan?.sliding==true ? 1.1f : .6f
        };
        internal float DoorHeight => HasPorch ? 1.96f : Model=="Hangar" ? 2.88f : CanAdapt ? 2.7f : 1.95f;
        public float DoorSashX => Model=="Hangar" ? .68f : .56f;
        public readonly Vector2 Center;
        public readonly float Yaw;
        public float Radius { get; private set; }
        // Door is the walkable step outside the opening, Doorway the first step in.
        public Vector2 Door { get; private set; }
        public Vector2 Doorway { get; private set; }
        internal bool LinkedEntrance { get; private set; }
        internal float DoorLift { get; private set; }

        internal void LinkEntrance(Battlefield map,Vector2 port)
        {
            Door=port;
            LinkedEntrance=true;
            DoorLift=map.Natural(port)+Battlefield.BoardLevel-map.Natural(Center)-Floor;
        }
        Vector2[] posts, facings;
        // From the doorway to each post, in world x, floor height, world y.
        Vector3[][] ways;
        // Only fitting rooms (including enclosing a gun pit) moves these openings.
        // Fortification, damage and fire still decide how they can be used.
        struct PostGeometry
        {
            public Vector2 Cover, Window, Port, Origin;
            public float Storey, HalfWidth;
            public byte Side, Level;
            public bool Door;
        }
        PostGeometry[] geometry;
        int portCount;
        // Height of an upper floor above its ground floor.
        public const float Upstairs = 2.79f, RoofLevel = 2*Upstairs, GalleryRise = .9f;
        Vector2 half,gunRest;
        readonly float cos, sin;
        internal Person[] Holders { get; private set; }
        int nextRound, nextRelief;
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
                SightMap?.ShellChanged();
            }
        }
        // Floor height relative to ground level.
        public float Floor { get; private set; }
        internal static float FloorFor(string model) => model switch
        {
            "Farm" or "Mill" => .46f, "Barn" or "Hangar" => .12f,
            "Bunker" => -1,
            _ => Architecture.Find(model) is { } plan ? (plan.sliding ? .12f : .46f) : 0
        };
        // Narrow spires and stacks should not fill the entire footprint.
        internal float WallHeight => Plan==null || Tower ? Height : Mathf.Min(Height,Plan.top+1.14f);
        // Full roof line for labels and picking.
        public float Height => Plan?.height ?? Model switch
        {
            "Hangar" => 6.4f, "Bunker" => 1.9f, "MGNest" => 1.6f, "Outpost" => 4,
            "Farm" or "Mill" => HasTerrace ? RoofLevel+1.46f : 7.9f, _ => 5.3f
        };
        float integrity=1;
        public float Integrity
        {
            get => integrity;
            internal set
            {
                int before=Stage;
                if (value>=1 && integrity<1) LastStrike=null;
                if (value>=1 || value<=0) Fire=null;
                integrity=value;
                Stage=Collapsed ? 4 : value<.25f ? 3 : value<.5f ? 2 : value<.75f ? 1 : 0;
                bool restored=value>=1 && FractureCount>0;
                if (restored)
                {
                    fractures.Clear();
                    doorBlown=false;
                    lostMask=0;
                    mappedStage=-1;
                    fracturedWalls=null;
                    ++FractureRevision;
                    ++Repaired;
                }
                else if (fracturedWalls!=null && (before>=2)!=Damaged) Recut();
                if (before!=Stage || restored) SightMap?.ShellChanged();
            }
        }
        internal float PendingDamage;
        internal StructureFire Fire;
        internal int LastStage;
        internal int[] PostLostAt;
        public int Stage { get; private set; }
        internal bool Rubble, Cleared;
        public bool Collapsed => Integrity <= 0;
        public bool Damaged => Integrity < .5f;
        internal bool AcceptsWork(Works type) => !Collapsed && (type switch
        {
            Works.Fortify => true,
            Works.Bunker => Model=="MGNest",
            _ => Service==null
        });
        // Side and number of people inside right now. Physical truth: views
        // read it only for the player's own garrisons.
        public int Side { get; internal set; }
        public int Inside { get; internal set; }
        int StageCapacity => (posts.Length*(4-Stage)+3)/4;
        public int Capacity
        {
            get
            {
                if (!LostWindows || Collapsed) return StageCapacity;
                int cap=StageCapacity;
                for (uint struck=(uint)(lostMask & (Stage==0 ? -1 : StandingPosts(true)));struck!=0;struck&=struck-1) --cap;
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
                if (Stage!=0 && !Collapsed) SightMap?.ShellChanged();
            }
        }
        // Coordinates in the authored shell, before the FBX import mirrors x.
        // The same cut is subtracted from wall boxes and the rendered triangles.
        internal struct WallHit
        {
            internal Vector3 Point;
            internal byte Face;
            internal float Wear;
            internal int Tick;
            internal bool Opened => Wear>=.12f;
            internal Vector2 Normal => Face switch
            {
                0=>Vector2.down, 1=>Vector2.up, 2=>Vector2.left, _=>Vector2.right
            };

            internal Bounds Opening(Structure b)
            {
                float deck=b.Floor+Mathf.Floor((Point.y-b.Floor)/Upstairs)*Upstairs;
                float low=Mathf.Clamp(Point.y-.78f,deck+.62f,deck+1.12f);
                var center=Point;
                if (b.Tower && Point.y>b.Plan.top) center.y=Mathf.Max(b.Plan.top+1,Point.y);
                else center.y=low+.74f;
                return new Bounds(center,Face>=2 ? new Vector3(1.04f,1.48f,1.44f) : new Vector3(1.44f,1.48f,1.04f));
            }
        }

        List<WallHit> fractures;
        float[] fracturedWalls;
        int lostMask;
        bool doorBlown;
        internal int FractureRevision { get; private set; }
        internal int FractureCount => fractures?.Count ?? 0;
        internal int Repaired { get; private set; }
        // Only the collapse animation uses the last heavy impact. Post loss
        // and the original roof settlement stay anchored at BreakOrigin.
        internal Vector3? LastStrike { get; private set; }
        internal bool LostWindows => lostMask!=0;
        internal bool WindowLost(int i) => (lostMask & (1<<i))!=0;
        internal WallHit Fracture(int i) => fractures[i];
        internal float[] WallBlocks => fracturedWalls ?? (Damaged ? Shell.damaged : Shell.intact);

        internal void StrikeWall(Vector3 impact,float load,int tick)
        {
            // A blast on the roof or in a room still loads the whole shell,
            // but doesn't magically drill the nearest outside wall.
            if (load<.01f) return;
            LastStrike=impact;
            if (Shell==null) return;
            var p=ToLocal(impact.Ground());
            float x=half.x-Mathf.Abs(p.x), z=half.y-Mathf.Abs(p.y), y=impact.y-Foundation;
            if (y<Floor || y>WallHeight) return;
            int face;
            if (Tower && y>Plan.top)
            {
                // Apartment balconies and the light well sit well inside the
                // podium. Use the surviving course, including its side returns.
                face=TowerFace(p,y);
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
            fractures??=new();
            int i=0;
            for (;i<fractures.Count;i++)
                if (fractures[i].Face==face && (fractures[i].Point-hit.Point).sqrMagnitude<.85f*.85f)
                { hit=fractures[i]; break; }
            bool opened=hit.Opened;
            hit.Wear+=load;
            hit.Tick=tick;
            if (i==fractures.Count) fractures.Add(hit);
            else fractures[i]=hit;
            if (opened) return;
            ++FractureRevision;
            if (!hit.Opened) return;

            var gap=hit.Opening(this);
            if (gap.min.z<=-half.y && gap.min.y<Floor+DoorHeight &&
                Mathf.Abs(hit.Point.x)<DoorHalfWidth+gap.extents.x) doorBlown=true;
            for (int post=0;post<posts.Length;post++)
            {
                if ((lostMask & (1<<post))!=0 || IsRoof(post)) continue;
                var at=ToLocal(Port(post)).World(Floor+Storey(post)+1.38f);
                if (gap.SqrDistance(at)>.16f) continue;
                lostMask|=1<<post;
            }
            Recut();
            SightMap?.ShellChanged();
        }

        internal bool StandingFace(WallHit hit) => !Tower || hit.Point.y<=Plan.top ||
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

        // Preserve box order and all the non-wall layers (floors, furnishings,
        // reinforcements). No house ever edits another instance's survey.
        void Recut()
        {
            var source=Damaged ? Shell.damaged : Shell.intact;
            var result=new List<float>(source.Length+24);
            for (int i=0;i<source.Length;i+=6)
                Carve(new Vector3(source[i],source[i+1],source[i+2]),
                    new Vector3(source[i+3],source[i+4],source[i+5]),0);
            fracturedWalls=result.ToArray();

            void Carve(Vector3 low,Vector3 high,int first)
            {
                for (int i=first;i<fractures.Count;i++)
                {
                    if (!fractures[i].Opened) continue;
                    var cut=fractures[i].Opening(this);
                    var a=Vector3.Max(low,cut.min);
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
        int openPosts, mappedStage=-1;
        Vector2 mappedOrigin;
        // Heat denies a firing position without changing public masonry or shot paths.
        internal bool Burning(int i) => Fire!=null && (Fire.Closed & (1<<i))!=0;
        internal bool SafePost(int i) => !Burning(i) && Available(i);
        internal bool Available(int i) => Available(i,false);
        bool Available(int i,bool readOnly) =>
            !WindowLost(i) && (Stage==0 || !Collapsed && (StandingPosts(readOnly) & (1<<i))!=0);

        int StandingPosts(bool readOnly)
        {
            int open=openPosts;
            if (mappedStage!=Stage || !mappedOrigin.Equals(BreakOrigin))
            {
                open=0;
                int remaining=0;
                for (int j=0;j<posts.Length;j++)
                    if (!IsRoof(j) || RoofAccess) { open|=1<<j; ++remaining; }
                for (;remaining>StageCapacity;--remaining)
                {
                    int nearest=-1;
                    float best=float.MaxValue;
                    for (int j=0;j<posts.Length;j++)
                    {
                        if ((open & (1<<j))==0) continue;
                        float d=(posts[j]-BreakOrigin).sqrMagnitude;
                        if (d<best) { nearest=j; best=d; }
                    }
                    open&=~(1<<nearest);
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
        internal int Steps(int post) => ways[post].Length;
        internal Vector2 Step(int post, int k) => new Vector2(ways[post][k].x,ways[post][k].z);
        internal float Rise(int post, int k) => ways[post][k].y;
        public Vector2 Facing(int i) => facings[i];

        // A lookout leans 20 cm forward from the .55 m post. Window is the
        // outside marker, Port the opening for sight and projectile paths.
        internal const float PortSetback=.35f;
        internal bool HasPort(int post) => (uint)post<(uint)portCount;
        internal Vector2 Port(int post) => geometry[post].Port;

        // On open ground start at the guard, behind the bank or surviving brickwork.
        internal Vector2 PortOrigin(int post) => geometry[post].Origin;

        // The barrel and belt stay with the emplacement through crew relief.
        internal bool HasFixedGun { get; private set; }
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
        internal Vector2 NestMuzzle => ToWorld(new Vector2(0,1.85f*Blueprint.Of(Works.MGNest).Scale));
        Vector2 WatchPoint(int post) => post==0 && Model=="MGNest" ? gunRest : posts[post];

        internal bool HasSill(int post) => HasPort(post) &&
            (Model=="Bunker" || CanAdapt && !IsRoof(post) && !geometry[post].Door);

        // Height above the local deck. Boards leave a .16 m slot starting
        // .30 m above the authored sill. Sliding doors have their own cut.
        internal float PortHeight(int post)
        {
            if (HasFixedGun) return Model=="Bunker" ? .78f-Floor : 1.295f;
            if (!CanAdapt) return Profile.Roster[(int)Role.Line].Eye;
            if (geometry[post].Door) return 1.33f;
            if (Fortification==0 || IsRoof(post)) return 1.38f;
            float sill=Plan!=null ? .86f : Model=="Barn" ? 1.3f-Floor :
                Model=="Hangar" ? 2.005f-Floor-GalleryRise : Storey(post)>0 ? .9f :
                (geometry[post].Side==0 ? 1.26f : 1.203f)-Floor;
            return Fortification>=Fortified ? sill+.38f : Mathf.Max(1.38f,sill+.38f);
        }

        // Sash cuts in Art/district.py, Art/streets.py and EntryDoor.
        internal float PortHalfWidth(int post) => !HasPort(post) && Model=="Bunker" ? 0 : geometry[post].HalfWidth;
        float MeasureHalfWidth(int post)
        {
            if (Model=="Bunker") return .32f*Blueprint.Of(Works.Bunker).Scale;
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
            if (!CanAdapt && Model!="Bunker") return Vector2.Dot(point-WatchPoint(post),normal)>0;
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
        // or over the low rubble of a ruin.
        public Vector2 Window(int i) => geometry[i].Window;

        public static bool Enterable(string model) =>
            model == "Farm" || model == "Mill" || model == "Barn" || model == "Hangar" || model == "Ruin" || Architecture.Find(model)!=null;

        internal Structure(int id, string model, string name, Vector2 center, float yaw, float radius, Routes routes, Vector2 anchor)
            : this(id,model,name,center,yaw,radius,routes)
        {
            SetDoor(routes,anchor);
        }

        internal Structure(int id, string model, string name, Vector2 center, float yaw, float radius, Routes routes)
        {
            Id = id;
            Model = model;
            Plan=Architecture.Find(model);
            TwoStorey=Plan?.upper ?? (model is "Farm" or "Mill");
            CanAdapt=Plan!=null || TwoStorey || model is "Barn" or "Hangar";
            if (CanAdapt) Shell=Architecture.Shell(model);
            // The same address keeps its architecture across map and prop reorderings.
            Variant = Plan!=null || id<2 || !CanAdapt ? 0 : Mathf.Abs(Mathf.RoundToInt(center.x*31+center.y*17))%6;
            Name = name ?? (Plan?.label ?? Kind())+" "+routes.Size.Grid(center);
            Center = center;
            Yaw = yaw;
            Radius = radius;
            cos = Mathf.Cos(yaw*Mathf.Deg2Rad);
            sin = Mathf.Sin(yaw*Mathf.Deg2Rad);
            FitRooms(routes);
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
            var layout = new List<(Vector2 at, Vector2 facing)>();
            var rooms = new List<(float storey, Vector3[] via, Vector2 cover)>();
            half = Rooms(model,layout,rooms);
            if (layout.Count == 0)
            {
                // Built works are drawn squeezed across the ground (Blueprint.Scale):
                // their posts and walls move in with the model.
                half = Layout(model,layout);
                float k = Blueprint.ModelScale(model);
                half *= k;
                for (int i = 0; i < layout.Count; ++i) layout[i] = (layout[i].at*k,layout[i].facing);
            }
            posts = new Vector2[layout.Count];
            facings = new Vector2[layout.Count];
            geometry = new PostGeometry[layout.Count];
            portCount=model=="Bunker" ? Mathf.Min(3,posts.Length) : posts.Length;
            HasFixedGun=model is "MGNest" or "Bunker";
            Floor=FloorFor(model);
            for (int i = 0; i < layout.Count; ++i)
            {
                posts[i] = ToWorld(layout[i].at);
                facings[i] = (ToWorld(layout[i].at+layout[i].facing)-posts[i]).normalized;
                var n=layout[i].facing;
                geometry[i].Side=(byte)(n.y<0 ? 0 : n.y>0 ? 1 : n.x<0 ? 2 : 3);
            }
            if (model=="MGNest")
            {
                // Keep sight over the front rest. The operator stands .41 m behind the grips.
                gunRest=posts[0];
                posts[0]=ToWorld(new Vector2(0,-.7f*Blueprint.Of(Works.MGNest).Scale));
            }
            Holders = new Person[posts.Length];
            BreakOrigin=Corner(Id%4);
            LinkedEntrance=model=="Outpost";
            Doorway = ToWorld(new Vector2(0,LinkedEntrance ? -Skirmish.PostRadius : -half.y+.45f));
            ways = new Vector3[posts.Length][];
            float lookout=model=="Ruin" ? 1.6f : model=="MGNest" ? .6f : 1.05f;
            for (int i = 0; i < posts.Length; ++i)
            {
                var via = i < rooms.Count ? rooms[i].via : System.Array.Empty<Vector3>();
                var way = ways[i] = new Vector3[via.Length+2];
                way[0] = new Vector3(Doorway.x,0,Doorway.y);
                for (int k = 0; k < via.Length; ++k)
                {
                    var at = ToWorld(new Vector2(via[k].x,via[k].y));
                    way[k+1] = new Vector3(at.x,via[k].z*Upstairs,at.y);
                }
                ref var g=ref geometry[i];
                g.Storey=i < rooms.Count ? rooms[i].storey*Upstairs : 0;
                g.Level=(byte)(g.Storey<Upstairs ? 0 : IsRoof(i) ? 2 : 1);
                way[via.Length+1] = new Vector3(posts[i].x,g.Storey,posts[i].y);
                g.Cover=i < rooms.Count ? ToWorld(rooms[i].cover) : posts[i];
                g.Door=g.Side==0 && !HasPorch && g.Storey==0 && Mathf.Abs(ToLocal(posts[i]).x)<DoorHalfWidth;
                g.HalfWidth=MeasureHalfWidth(i);
                g.Window=HasPort(i) ? WatchPoint(i)+facings[i]*lookout : posts[i];
                g.Port=CanAdapt ? posts[i]+facings[i]*.55f :
                    model=="Bunker" && HasPort(i) ? posts[i]+facings[i]*(.55f*Blueprint.Of(Works.Bunker).Scale) : g.Window;
                g.Origin=!FixedDeck ? posts[i] : CanAdapt ? g.Port-facings[i]*PortSetback : g.Port;
            }
            BlockFootprint(routes,false);
            Fortification = model is "Bunker" or "Outpost" ? Fortified : model == "MGNest" ? 1 : 0;
        }

        internal void BlockFootprint(Routes routes,bool remove)
        {
            if (Model=="Outpost") routes.Block(Center,half.x,Travel.Wheel,remove);
            else foreach (var cell in FootprintCells()) routes.Block(cell,0,Travel.Foot|Travel.Wheel,remove);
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
            for (int y=Mathf.CeilToInt(Center.y-dy)-1;y<=Mathf.FloorToInt(Center.y+dy);++y)
            for (int x=Mathf.CeilToInt(Center.x-dx)-1;x<=Mathf.FloorToInt(Center.x+dx);++x)
            {
                var cell=new Vector2(x+.5f,y+.5f);
                if (Contains(cell,.5f*(c+s)+margin)) yield return cell;
            }
        }

        internal void SetDoor(Routes routes,Vector2 anchor) => Door=Doorstep(routes,anchor);

        const float DoorClearance=1.2f;
        internal static Vector2 RearDoor(Vector2 center,float yaw,float radius) =>
            Footprint.ToWorld(new Vector2(0,-radius-DoorClearance),center,yaw);

        // The nearest open ground in front of the opening that connects to the
        // rest of the district, widening out past fences, stones and trees.
        Vector2 Doorstep(Routes routes, Vector2 anchor)
        {
            if (Model=="Outpost" && routes.Reachable(Doorway,anchor,Travel.Foot)) return Doorway;
            var first=RearDoor(Center,Yaw,Radius);
            for (float reach = DoorClearance; reach < 7; reach += .8f)
                for (int k = 0; k < 5; ++k)
                {
                    var p = k==0 && reach==DoorClearance ? first :
                        ToWorld(new Vector2((k+1)/2*(k%2 == 0 ? .9f : -.9f),-Radius-reach));
                    if (routes.Reachable(p,anchor,Travel.Foot)) return p;
                }
            routes.Nearest(first,Travel.Foot,out var door);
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

        public Vector2 ToWorld(Vector2 local) =>
            Center+new Vector2(-local.x*cos+local.y*sin,local.x*sin+local.y*cos);

        public bool Contains(Vector2 world, float margin = 0)
        {
            if (Cleared) return false;
            var p = ToLocal(world);
            return Mathf.Abs(p.x) <= half.x+margin && Mathf.Abs(p.y) <= half.y+margin;
        }

        // The two wall normals and the segment normal are the only separating axes.
        internal bool Crosses(Vector2 start,Vector2 end)
        {
            var a=ToLocal(start);
            var b=ToLocal(end);
            if (Mathf.Min(a.x,b.x)>half.x || Mathf.Max(a.x,b.x)<-half.x ||
                Mathf.Min(a.y,b.y)>half.y || Mathf.Max(a.y,b.y)<-half.y) return false;
            var normal=Vector2.Perpendicular(b-a);
            return Mathf.Abs(Vector2.Dot(a,normal))<=half.x*Mathf.Abs(normal.x)+half.y*Mathf.Abs(normal.y);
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
                    foreach (float x in new[]{-1.05f,0,1.05f}) Window(x,1.84f,0,1);
                    posts.Add((new Vector2(-1.05f,-.55f),Vector2.up));
                    posts.Add((new Vector2(1.05f,-.55f),Vector2.up));
                    return new Vector2(2.5f,2);
                case "MGNest":
                    posts.Add((new Vector2(0,.9f),Vector2.up));
                    posts.Add((new Vector2(-1,.35f),new Vector2(-.6f,.8f)));
                    posts.Add((new Vector2(1,.35f),new Vector2(.6f,.8f)));
                    return new Vector2(1.75f,1.75f);
                case "Ruin":
                    // The brickwork still reaches x=-.47 and z=-1.44 at rifle height.
                    posts.Add((new Vector2(-.05f,1.95f),Vector2.up));
                    posts.Add((new Vector2(1.25f,1.95f),Vector2.up));
                    posts.Add((new Vector2(-2.35f,-1.76f),Vector2.left));
                    posts.Add((new Vector2(-2.35f,-2.63f),Vector2.left));
                    posts.Add((new Vector2(1.6f,-1.4f),Vector2.right));
                    posts.Add((new Vector2(-.6f,-2),Vector2.down));
                    return new Vector2(2.9f,2.9f);
            }
            return Vector2.zero;
        }

        // Match the partitions, stairs and furniture in Art/interior.py and streets.py.
        // A post has a position, floor, cover beside the opening and a route
        // from the doorway as (x, z, floor) points. Other models use Layout.
        Vector2 Rooms(string model, List<(Vector2, Vector2)> posts, List<(float, Vector3[], Vector2)> rooms)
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
            Vector3[] Stairs() => W(.36f,-1.7f,0, .36f,2.42f,0, -.26f,2.42f,0, -.26f,-.8f,1, -.2f,-1.7f,1);
            void Terrace(float px,float pz,Vector3[] up)
            {
                if (!HasTerrace) return;
                // The second flight sits above the first. Keep to the left
                // of the hatch on the way to the rear parapet.
                var roof=W(.36f,-1.15f,1, .36f,2.42f,1, -.26f,2.42f,1, -.26f,-.8f,2);
                Post(0,-pz,0,-1,2,-.68f,-pz,up,roof);
                Post(-px,0,-1,0,2,-px,.7f,up,roof,W(-1.2f,-.8f,2));
                Post(px,0,1,0,2,px,.7f,up,roof,W(1.2f,-.8f,2));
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
                float px=Plan.x-.55f, pz=Plan.z-.55f, cross=Plan.z-.86f;
                var up=TwoStorey ? Stairs() : null;
                for (int level=0;level<=(TwoStorey ? 1 : 0);++level)
                {
                    var entry=level==0 ? System.Array.Empty<Vector3>() : up;
                    var landing=W(0,-cross,level);
                    for (int side=-1;side<=1;side+=2)
                    {
                        float front=side*Plan.Front, lane=side*(Plan.x-.88f);
                        var aisle=W(lane,-cross,level);
                        float cover=level==0 ? Mathf.Max(.7f,Plan.display*.5f+.17f) : .7f;
                        Post(front,-pz,0,-1,level,front-side*cover,-pz,entry,landing);
                        Post(front,pz,0,1,level,front-side*.7f,pz,entry,landing,aisle,W(lane,cross,level));
                        foreach (float bay in Plan.SideWindows)
                        for (int end=-1;end<=1;end+=2)
                        {
                            float z=Plan.z*bay*end;
                            Post(side*px,z,side,0,level,side*px,z-end*.7f,entry,landing,aisle,W(lane,z,level));
                        }
                    }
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
                    const float gallery=GalleryRise/Upstairs;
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

        // One short survey per layout change, shared by every arrival. A wall
        // facing a shed can still guard the gap, but prefer an unobstructed view.
        int surveyed, surveyedFortification, surveyedStage=-1, clearPosts;
        void Survey(Battlefield map)
        {
            if (surveyed==map.SightRevision && surveyedFortification==Fortification && surveyedStage==Stage) return;
            surveyed=map.SightRevision;
            surveyedFortification=Fortification;
            surveyedStage=Stage;
            clearPosts=0;
            for (int i=0;i<posts.Length;i++)
                if (Look.Through(map,this,i,Port(i)+facings[i]*24,1.6f,planning:.5f))
                    clearPosts|=1<<i;
        }

        // Fill different sides first, then distribute observers across levels.
        // Count reservations here, including people still on the way to the door.
        internal int Reserve(Person p,Battlefield map)
        {
            if (Collapsed) return -1;
            System.Span<int> walls=stackalloc int[4], levels=stackalloc int[3];
            int changing=0;
            walls.Clear();
            levels.Clear();
            for (int i=0;i<Holders.Length;i++)
            {
                var other=Holders[i];
                if (other==null) continue;
                if (other==p) return i;
                if (other.Team.Side!=p.Team.Side) return -1;
                if (other.Mobile && other.Relief>=0) changing|=1<<other.Relief;
                ++walls[geometry[i].Side];
                ++levels[Level(i)];
            }
            if (CanAdapt) Survey(map);
            int free=-1, best=int.MinValue;
            for (int i=0;i<Holders.Length;i++)
            {
                if (Holders[i]!=null || (changing & (1<<i))!=0 || !SafePost(i)) continue;
                if (!CanAdapt) { free=i; break; }
                int level=Level(i);
                int score=-32*walls[geometry[i].Side]-4*Mathf.Min(3,levels[level]);
                if ((clearPosts & (1<<i))!=0) score+=6;
                if (level==2 && p.Team.Role is Role.Scout or Role.Sniper) score+=3;
                if (score>best || score==best && Crowded(free) && !Crowded(i)) { best=score; free=i; }
            }
            if (free>=0) Holders[free]=p;
            return free;

            // At equal outlook and priority, avoid sharing a corner. A full
            // room can still use both windows, and stacked sashes are independent.
            bool Crowded(int post)
            {
                for (int j=0;j<Holders.Length;j++)
                    if ((Holders[j]!=null || (changing & (1<<j))!=0) &&
                        Storey(j)==Storey(post) &&
                        (Cover(j)-Cover(post)).sqrMagnitude<Battlefield.SlotGapSquared) return true;
                return false;
            }
        }

        internal int Level(int post) => geometry[post].Level;

        internal int FreeSlit()
        {
            bool Open(int i) => Holders[i]==null && Available(i);
            int slit=Open(1) ? 1 : Open(0) ? 0 : Open(2) ? 2 : -1;
            if (slit<0) return -1;
            foreach (var holder in Holders)
                if (holder is { Mobile:true, Relief:>=0 }) return -1;
            return slit;
        }

        // A reservation chooses a window. Only physical arrival can exclude the
        // other side from an ordinary building. Works keep their staffing rules.
        List<Person> arrivals;
        Person guard;
        float balance;
        internal bool Contested => arrivals is { Count:>0 };

        internal bool Opposed(Person p)
        {
            if (!CanAdapt || Service!=null || Collapsed || !p.SeekingEntry) return false;
            foreach (var holder in Holders)
                if (holder!=null) return holder.Team.Side!=p.Team.Side;
            return false;
        }

        internal bool WaitForEntry(Person p)
        {
            // Census is from the previous tick. Someone else may have just
            // crossed the threshold, including in this very movement pass.
            foreach (var holder in Holders)
                if (holder is { Inside:true })
                {
                    arrivals??=new();
                    if (!arrivals.Contains(p)) arrivals.Add(p);
                    return true;
                }
            foreach (var holder in Holders) holder?.YieldReservation();
            return false;
        }

        internal EntryReport ReportFor(Person p,int tick)
        {
            if (!Contested || !p.Mobile || !(p.Inside || arrivals.Contains(p))) return default;
            bool engaged=p.Inside || p.Team.Side==arrivals[0].Team.Side;
            return new EntryReport(Id,tick,engaged && guard is { AtDoorway:true },
                engaged ? Mathf.RoundToInt((p.Inside ? -balance : balance)*100) : 0);
        }

        void EndMeeting()
        {
            if (guard is { Meeting:true }) guard.Return();
            guard=null;
            balance=0;
        }

        // One encounter per door, advanced once after both sides have moved.
        // The window stays reserved on the walk down and on the way back.
        internal void ResolveEntry(Battlefield map,int tick)
        {
            if (!Contested) return;
            int challenger=arrivals[0].Team.Side;
            for (int i=arrivals.Count-1;i>=0;--i)
            {
                var p=arrivals[i];
                if (p.Building!=this || p.Inside || !Opposed(p) || !p.WaitingAtDoor(map))
                    arrivals.RemoveAt(i);
            }
            if (!Contested || guard!=null && (!guard.Mobile || !guard.Meeting))
                EndMeeting();
            if (!Contested) return;
            var first=arrivals[0];
            if (first.Team.Side!=challenger) balance=0;
            if (guard==null)
            {
                // Respond along the shortest actual hall, not through a wall
                // or straight down from the roof.
                float best=float.MaxValue;
                bool mobile=false;
                foreach (var holder in Holders)
                {
                    if (holder is not { Mobile:true, Inside:true }) continue;
                    mobile=true;
                    int next=holder.StepToDoor;
                    if (next<0) continue;
                    var way=ways[holder.Post];
                    float length=HallLength(holder.Post,0,next,Vector3.Distance(holder.Position.World(holder.Lift),way[next]));
                    if (length>=best) continue;
                    best=length;
                    guard=holder;
                }
                if (guard!=null) guard.MeetAtDoor();
                else if (!mobile)
                {
                    // A casualty cannot hold the door indefinitely. Use the
                    // existing accessible recovery point, preserving health.
                    foreach (var holder in Holders)
                        if (holder is { Inside:true }) holder.Eject(map,tick);
                    arrivals.Clear();
                    Census();
                }
                return;
            }
            if (!guard.AtDoorway) return;

            // Equal readiness favours the occupant. Late arrivals and losses
            // can reverse progress, but only one person yields each time.
            float edge=first.Readiness-guard.Readiness;
            float support=0, backup=0;
            for (int i=1;i<arrivals.Count;i++)
                if (arrivals[i].Team.Side==first.Team.Side) support+=arrivals[i].Readiness;
            foreach (var holder in Holders)
                if (holder is { AtPost:true, Mobile:true })
                    backup+=holder.Readiness/(1+Level(holder.Post));
            edge+=.28f*(Mathf.Min(3,support)-Mathf.Min(3,backup))-.10f;
            float rate=Mathf.Clamp(.15f+Mathf.Abs(edge)*.65f,.15f,.55f);
            balance+=Mathf.Sign(edge)*rate*Skirmish.Step;
            if (Mathf.Abs(balance)<1) return;
            if (balance>0)
            {
                guard.GiveGround(map,tick);
                EndMeeting();
            }
            else
            {
                first.GiveGround(map,tick);
                arrivals.RemoveAt(0);
                balance=0;
                if (!Contested) EndMeeting();
            }
        }

        internal int Junction(int from,int to,int reached)
        {
            int junction=0, last=Mathf.Min(Steps(from),Steps(to))-1;
            while (junction<reached && junction+1<last &&
                Step(from,junction+1)==Step(to,junction+1) && Rise(from,junction+1)==Rise(to,junction+1)) ++junction;
            return junction;
        }

        float HallLength(int post,int first,int last,float length=0)
        {
            var way=ways[post];
            for (int k=first+1;k<=last;k++) length+=Vector3.Distance(way[k-1],way[k]);
            return length;
        }

        float BetweenPosts(int from,int to)
        {
            int last=Steps(from)-1, junction=Junction(from,to,last);
            return HallLength(from,junction,last)+HallLength(to,junction,Steps(to)-1);
        }

        // Keep the old path until its junction. Other guards must not claim
        // the same refuge, even if the blast catches several windows at once.
        internal int Refuge(int from)
        {
            int taken=0, best=-1;
            foreach (var other in Holders)
                if (other is { Relief:>=0 }) taken|=1<<other.Relief;
            float shortest=float.MaxValue;
            for (int i=0;i<Holders.Length;i++)
            {
                if (Holders[i]!=null || (taken & (1<<i))!=0 || !SafePost(i) ||
                    !HasSill(i) || Storey(i)!=Storey(from)) continue;
                float distance=BetweenPosts(from,i);
                if (distance<shortest) { best=i; shortest=distance; }
            }
            return best;
        }

        // Stacked windows can share a footprint. Use only the witnessed opening
        // when known, never the opposing building's current occupants.
        internal int Response(Person p,Battlefield map,(Vector2 point,Profile stats,Vector2 facing,int post) report,
            bool reserveShot=false,bool displace=false)
        {
            if (Contested || Service!=null || Collapsed) return -1;
            var (point,stats,facing,post)=report;
            var into=map.StructureAt(point,0);
            if (post>=0 && (into==null || !into.HasPort(post) || into.Post(post)!=point)) return -1;
            // Resolve a position-only report once, retaining every matching storey.
            System.Span<int> matches=stackalloc int[post<0 && into!=null && !into.Collapsed ? into.posts.Length : 0];
            if (!matches.IsEmpty)
            {
                int count=0;
                for (int j=0;j<into.posts.Length;j++)
                    if (into.Post(j)==point) matches[count++]=j;
                if (count==0) return -1;
                matches=matches.Slice(0,count);
            }
            bool directed=p.DirectedTarget.HasValue;
            // A window trace uses its own sill height. Only ground reports need terrain height.
            bool ground=post<0 && (into==null || into.Collapsed);
            float height=ground && stats!=null ? Skirmish.BodyHeight(map,point,stats.Human,Stance.Stand) : 1.6f;
            bool Covers(Person watcher,int i,System.ReadOnlySpan<int> openings)
            {
                float reach=Look.Reach(watcher,this,Storey(i));
                var at=Window(i);
                bool InReach(float distanceSquared,Structure room=null,int opening=-1) =>
                    (!directed || distanceSquared<=watcher.RangeSquared) && Look.InReach(distanceSquared,reach,room,opening);
                bool Through(int j) => InReach((into.Window(j)-at).sqrMagnitude,into,j) &&
                    Look.Through(map,this,i,point,height,into,j);
                if (post>=0) return Through(post);
                if (ground)
                    return InReach((point-at).sqrMagnitude) &&
                        Look.Through(map,this,i,point,height,launch:Look.LaunchAt(watcher,stats,facing));
                foreach (int j in openings)
                    if (Through(j)) return true;
                return false;
            }

            // Keep a useful angle. An escort can report a vehicle without covering
            // it with a rocket, and sight can extend beyond launcher range.
            var target=post>=0 ? into.Window(post) : point;
            bool InRange(Person watcher,int i) => (target-Window(i)).sqrMagnitude<=watcher.RangeSquared;
            bool needsLauncher=!directed && p.Ammo>0 && Look.LaunchAt(p,stats,facing).HasValue;
            bool reposition=displace || p.Inside && !directed && stats!=null && p.Ammo>0 && p.DirectWeapon(stats);
            bool watching=Covers(p,p.Post,matches);
            if (!displace && watching && (!(needsLauncher || reserveShot || reposition) || InRange(p,p.Post))) return -1;
            if (directed && p.Relief>=0 && Holders[p.Relief]==null && SafePost(p.Relief) && Covers(p,p.Relief,matches)) return p.Relief;
            int changing=0, covering=0, sameSide=0;
            for (int i=0;i<Holders.Length;i++)
            {
                var other=Holders[i];
                if (other==null || other==p || !other.Mobile) continue;
                if (other.Relief>=0)
                {
                    if (p.Inside) return -1;
                    changing|=1<<other.Relief;
                }
                if (!other.Inside) continue;
                // A new arrival on the stairs may outlast the report. Only
                // serialize changes of watch, which retain holding duty.
                if (p.Inside && !other.AtPost)
                {
                    if (other.Duty==Duty.Holding) return -1;
                    continue;
                }
                // A teammate's view cannot satisfy an order to take this shot.
                if (directed || other.Pinned || other.Meeting || other.Relief>=0) continue;
                if (geometry[i].Side==geometry[p.Post].Side) ++sameSide;
                if (!Covers(other,i,matches)) continue;
                if (needsLauncher && other.Launcher && other.Ammo>0 && InRange(other,i)) needsLauncher=false;
                ++covering;
                if (covering>=2 && !needsLauncher && !displace) return -1;
            }

            int best=-1;
            float score=float.MinValue, shortest=float.MaxValue;
            for (int i=0;i<Holders.Length;i++)
            {
                if (Holders[i]!=null || (changing & (1<<i))!=0 || !SafePost(i)) continue;
                // Step away from the struck opening, staying low on this floor.
                if (displace && (!HasSill(i) || Storey(i)!=Storey(p.Post) ||
                    (Window(i)-Window(p.Post)).sqrMagnitude<Battlefield.SlotGapSquared)) continue;
                bool canFire=(needsLauncher || reserveShot || reposition) && InRange(p,i);
                if (!canFire && (displace || watching || covering>=2)) continue;
                // Keep the sole watch on a different approach unless the squad needs this weapon.
                if (covering>0 && sameSide==0 && geometry[i].Side!=geometry[p.Post].Side &&
                    !(canFire && (needsLauncher || reserveShot))) continue;
                // A shot on this floor takes priority. Compare the actual paths around
                // furniture and stairs, keeping the first post on a tie.
                if (reposition && canFire && Storey(i)==Storey(p.Post))
                {
                    float length=BetweenPosts(p.Post,i);
                    if (length<shortest && Covers(p,i,matches)) { shortest=length; best=i; }
                    continue;
                }
                if (shortest<float.MaxValue) continue;
                float value=Vector2.Dot(facings[i],(point-Port(i)).normalized);
                if (Level(i)==Level(p.Post)) value+=.25f;
                if (canFire) value+=2;
                if (value<=score || !Covers(p,i,matches)) continue;
                score=value;
                best=i;
            }
            // Prefer a free firing angle. Only exchange two outside claims
            // when an escort holds the last usable shot for this weapon.
            if (reserveShot && (best<0 || !InRange(p,best)))
                foreach (var mate in p.Team.People)
                {
                    int i=mate.Post;
                    if (mate==p || mate.Inside || mate.Building!=this || i<0 || mate.PostedAt!=null ||
                        !mate.Mobile || Holders[i]!=mate || !SafePost(i) || !InRange(p,i)) continue;
                    if (!p.Launcher && mate.Ammo>0 && InRange(mate,i)) continue;
                    if (Covers(p,i,matches)) return i;
                }
            return best;
        }

        // A quiet sentry moves only to fill a blind side or replace a blocked outlook.
        int Patrol(Person p,Battlefield map,int tick)
        {
            if (tick<nextRound) return -1;
            System.Span<int> watching=stackalloc int[4];
            watching.Clear();
            for (int i=0;i<Holders.Length;i++)
            {
                var other=Holders[i];
                if (other==null || !other.Mobile || !other.Inside) continue;
                if (!other.AtPost || other.Target!=null || other.UnderFire(tick) || other.HasNews(tick)) return -1;
                if (!other.Pinned && other.Duty==Duty.Holding) ++watching[geometry[i].Side];
            }
            Survey(map);
            int current=geometry[p.Post].Side, best=-1;
            for (int i=0;i<Holders.Length;i++)
            {
                int side=geometry[i].Side, count=watching[side];
                if (Holders[i]!=null || side==current || !SafePost(i)) continue;
                bool blind=(clearPosts & (1<<p.Post))==0;
                if (count!=0 || (clearPosts & (1<<i))==0 || !blind && watching[current]<=1) continue;
                if (best>=0 && (Level(best)==Level(p.Post) || Level(i)!=Level(p.Post))) continue;
                best=i;
            }
            return best;
        }

        internal int Round(Person p,Battlefield map,int tick,(Vector2 point,Profile stats,Vector2 facing,int post)? report,bool displace=false)
        {
            if (Contested || tick<nextRelief || Service!=null || Collapsed) return -1;
            int best=report.HasValue ? Response(p,map,report.Value,displace:displace) : Patrol(p,map,tick);
            if (best>=0)
            {
                nextRelief=tick+(report.HasValue ? 10 : 50);
                nextRound=tick+200;
            }
            return best;
        }

        internal void Release(Person p, int post)
        {
            if (post >= 0 && post < Holders.Length && Holders[post] == p) Holders[post] = null;
        }

        internal void Census()
        {
            int count = 0, side = 0;
            foreach (var p in Holders)
            {
                if (p == null || !p.Inside || p.Building != this) continue;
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
        void Damage(Structure b,float amount,Vector3 impact)
        {
            if (b != null && !b.Collapsed)
            {
                if (b.Integrity==1 && b.PendingDamage==0) b.BreakOrigin=impact.Ground();
                float exposure=1-.3f*b.Fortification;
                float load=amount*exposure;
                b.StrikeWall(impact,load,Ticks);
                if (b.CanAdapt && load>=.09f) (b.Fire??=new()).Kindle(b,Ticks,impact);
                // A breach removes a smaller fraction of a longer perimeter. Small houses count as 6 m square.
                if (b.CanAdapt) amount*=4f/Mathf.Max(6f,b.Half.x+b.Half.y);
                b.PendingDamage=Mathf.Min(b.Integrity,b.PendingDamage+amount*exposure);
            }
        }

        void Siege()
        {
            foreach (var b in Map.Structures)
            {
                if (b.Rubble) continue;
                float change=Mathf.Min(.004f,b.PendingDamage);
                if (change>0)
                    foreach (var force in sides)
                        foreach (var job in force.Works)
                            if (job.Building==b) job.ResumeAt=Ticks+4*Production.TicksPerSecond;
                b.PendingDamage-=change;
                b.Integrity=Mathf.Max(0,b.Integrity-change);
                bool spread=b.Fire!=null && Burn(b,b.Fire);
                if (b.Integrity<.00001f) b.Integrity=0;
                bool damaged=b.Stage>b.LastStage;
                if (damaged) TownDamage(b);
                if (b.Collapsed) Collapse(b);
                else
                {
                    if (damaged) CancelInvalidWork(b);
                    if (damaged || spread || change>0 && b.LostWindows)
                    {
                        for (int i=0;i<b.Holders.Length;i++)
                            if (b.Holders[i] is Person holder && !b.SafePost(i)) holder.LosePost(Map,Ticks);
                        if (damaged && b.Side!=0) Desk(b.Side).LogAt(Ticks,$"{b.Name} damaged / {b.Capacity} spaces left",true,b.Center);
                    }
                    b.LastStage=b.Stage;
                    b.Census();
                    b.ResolveEntry(Map,Ticks);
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
                    if (job.Building==b && !b.AcceptsWork(job.Type)) CancelJob(job);
                }
        }

        void Collapse(Structure b)
        {
            b.Rubble=true;
            if (crews.TryGetValue(b,out var crew) && crew.Watch!=null)
                for (int i=crew.Watch.Count-1;i>=0;--i)
                {
                    var request=crew.Watch[i];
                    RefundTraining(request);
                    request.Cancel();
                }
            if (b.Service!=null)
            {
                b.Service.Lost=true;
                Desk(b.Service.Side).LogAt(Ticks,b.Service.Name+" destroyed",true,b.Center);
            }
            // Supersede the damage report before evacuation clears the occupant's side.
            if (b.Side!=0 && b.Side!=b.Service?.Side)
                Desk(b.Side).LogAt(Ticks,b.Name+" collapsed",true,b.Center);
            CancelInvalidWork(b);
            // Everyone bound for it, not only those holding a post: the overflow
            // waiting outside and anyone still on the way.
            foreach (var p in people)
            {
                if (p.Building != b) continue;
                if (p.Inside) p.Eject(Map,Ticks);
                else p.LeaveRoom(Map);
            }
            System.Array.Clear(b.Holders,0,b.Holders.Length);
            b.Census();
            b.ResolveEntry(Map,Ticks);
            Map.Rubble(b);
            foreach (var roster in rosters)
                foreach (var team in roster) Abandoned(team,b);
        }

        void Abandoned(Section team, Structure b)
        {
            if (team.Garrison != b) return;
            // Detached diggers are outside the collapsed structure and missed the ejection pass.
            if (team.Work?.Sappers==team) StandDownSappers(team.Work);
            if (Desk(team.Side).Units[team.Id].PendingWork is Assignment pending && pending.Sappers==team)
                StandDownSappers(pending);
            // Occupants have already left. Only members still waiting for their
            // local message could be following an earlier order.
            foreach (var p in team.People)
                if (p.LastOrder<team.LastOrder) p.EndApproach(Map);
            team.Destination=team.Position;
            team.Garrison = null;
            team.Accepted.Building=null;
            team.Respond(b.Name+" collapsed",OrderReply.Refused);
        }

        public bool Garrison(Group g, Structure b)
        {
            if (!Orderable(g) || b == null || b.Collapsed || !g.Stats.Human) return false;
            HoldPosition(Team(g),b);
            return true;
        }

        static bool CanWorkOn(Force f,Structure b) =>
            !b.Collapsed && (b.Side==0 || b.Side==f.Side) && (b.BuiltBy==0 || b.BuiltBy==f.Side) &&
            (b.Service==null || b.Service.Side==f.Side && !b.Service.Lost);

        string StructureError(Force f,Structure b,bool byHand=false)
        {
            if (!byHand && !HasExcavator(f)) return NoExcavator;
            if (!Present(f,b.Center)) return OutsideArea;
            if (!CanWorkOn(f,b)) return "Building unavailable";
            if (NearestThreat(f,b.Center,DefenceStandoff,out _,nearest:false)) return NearEnemy;
            foreach (var job in f.Works)
                if (job.Building==b) return "Work already in progress";
            return null;
        }

        public string FortifyError(Structure b) => FortifyError(Own,b);

        string FortifyError(Force f,Structure b,bool byHand=false)
        {
            if (Winner!=0) return "Battle over";
            if (b==null || !b.AcceptsWork(Works.Fortify) || !Map.Structures.Contains(b)) return "Nothing left to fortify";
            if (b.Model=="MGNest" && b.Integrity>=1) return "Choose Upgrade to bunker";
            if (b.Fortification>=Structure.Fortified && b.Integrity>=1) return b.Name+" is fully fortified";
            return StructureError(f,b,byHand) ?? OrderCheck.Cost(f,Structure.Price).Error;
        }

        public string Fortify(Structure b,Group selected=null,IList<Group> helpers=null,int side=1)
        {
            var f=Of(side);
            bool byHand=selected?.Role==Role.Engineer && selected.Side==side && Orderable(selected) && helpers==null;
            if (FortifyError(f,b,byHand) is string error) return error;
            Book(f,new Assignment { Type=Works.Fortify, Side=side, Start=b.Center, End=b.Center, Building=b },
                helpers ?? (selected==null ? null : new[]{selected}));
            return null;
        }

        public string AdaptError(Structure house,Works type) => AdaptError(Own,house,type);

        string AdaptError(Force f,Structure house,Works type)
        {
            if (Winner!=0) return "Battle over";
            var plan=Blueprint.Of(type);
            if (type==Works.Bunker)
            {
                if (house==null || !house.AcceptsWork(type) || house.BuiltBy!=f.Side || !Map.Structures.Contains(house))
                    return "Choose your MG nest";
                return StructureError(f,house) ?? Placement(f,type,house.Center,house.Yaw,nest:house) ??
                    OrderCheck.Cost(f,plan.ConversionCost).Error;
            }
            if (!plan.Adaptable || house==null || !house.CanAdapt || !Map.Structures.Contains(house))
                return "Choose a house, mill, barn or hangar";
            if (!house.AcceptsWork(type))
                return KnownSiteName(house.Service,f.Side) is string name ?
                    "Already fitted as "+name : "Building unavailable";
            return StructureError(f,house) ?? OrderCheck.Cost(f,plan.ConversionCost,plan.ConversionStaff).Error;
        }

        public string Adapt(Structure house,Works type,IList<Group> selection=null,bool queue=false,int side=1)
        {
            var f=Of(side);
            if (AdaptError(f,house,type) is string error) return error;
            var job=new Assignment { Type=type, Side=side, Building=house, Start=house.Center, End=house.Center, Yaw=house.Yaw };
            Book(f,job,selection,queue);
            Desk(side).LogAt(Ticks,job.Label+" / "+house.Name);
            return null;
        }

        // People inside who cannot walk are brought out to the door when their
        // section leaves; from there the usual rescue rules apply.
        void Evacuate(Section s)
        {
            foreach (var p in s.People)
                if (!p.Mobile && p.Inside) p.Eject(Map);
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
        readonly List<Vector2> hall=new(8);
        // Floor height at each hall point, and how far along the post's way in they are:
        // the index of the last point of Building.Step reached, -1 outside the doorway.
        readonly List<float> rise=new(8);
        int reached = -1;
        int relief=-1, reliefOrder=-1, nextWatch, nextResponse;
        int sillUntil, shiftAfter, warnedUntil;
        Vector2 warning;
        bool changingSill;

        // Call out a direction, never an unseen soldier. Only other sentries in
        // the same building hear it. They must acquire their own target as usual.
        void SillHit(Vector2 from,int tick)
        {
            if (!AtPost || !Building.CanAdapt || !Building.HasSill(Post) || Building.Contains(from)) return;
            danger=from;
            sillUntil=tick+7+(Key&3);
            nextResponse=tick;
            foreach (var mate in Building.Holders)
            {
                if (mate==null || mate==this || mate.Team.Side!=Team.Side || !mate.AtPost ||
                    !mate.Mobile || mate.Target!=null || mate.HasNews(tick) || tick<mate.pressureUntil) continue;
                if (tick<mate.warnedUntil) continue;
                mate.warning=from;
                mate.warnedUntil=tick+ContactMemory;
                mate.nextResponse=tick+1+(mate.Key&3);
                mate.NextCheck=Mathf.Min(mate.NextCheck,tick+1);
            }
        }
        internal int Relief => relief;
        internal bool CrossingDoor => Inside && (exiting ? hall.Count<=2 : AtDoorway || relief<0 && reached<0);
        internal string IndoorPosition => !Inside ? null : exiting ? "Leaving" : AtDoorway ? "At door" :
            reached<0 ? "Entering" : hall.Count>0 && rise[0]!=Lift ? "Stairs" :
            Lift>=Structure.RoofLevel ? "Roof" : Lift>=Structure.Upstairs ? "Upstairs" :
            Lift>0 ? "Gallery" : "Ground";
        // Height of the floor under someone inside above the ground floor: up a flight of
        // stairs or on the upper floor of a farmhouse or mill.
        public float Lift { get; private set; }
        public bool AtPost => Inside && hall.Count == 0 && !exiting && !Meeting && Post >= 0;
        internal int ReportedPost => AtPost ? Post : -1;
        internal bool Meeting { get; private set; }
        internal bool AtDoorway => Meeting && hall.Count==0;
        internal bool SeekingEntry => Mobile && HasTeamOrder && Team.Accepted.Kind==Intent.Garrison &&
            Team.Garrison==Building && Team.Work==null;
        internal float Readiness => Pinned ? 0 : Mathf.Clamp01(1-.45f*Fatigue-.5f*Strain-
            (Health==Condition.Injured ? .25f : 0));
        bool AtDoor(Battlefield map) => (Position-Building.Door).sqrMagnitude<=
            (Building.LinkedEntrance ? .45f*.45f : DoorReachSquared) &&
            map.Routes.OpenSegment(Position,Building.Door,Travel.Foot);
        internal bool WaitingAtDoor(Battlefield map) => !TravelPending && !Pinned && patient==null &&
            Duty is not (Duty.Resting or Duty.SeekingShelter) && AtDoor(map);
        Structure after;
        bool exiting, displaced;
        int retry;
        const float DoorReachSquared=2.6f;

        internal void ChangeSlit(int slit)
        {
            Post=slit;
            if (!Inside || exiting || Meeting) return;
            relief=-1;
            reached=Mathf.Min(reached,0);
            Way(reached+1);
        }

        internal void YieldReservation()
        {
            Building.Release(this,Post);
            Post=-1;
            retry=0;
        }

        // Reverse a climb through the last reached point. A descending
        // relief already passed it. Leave exits and threshold crossings alone.
        internal int StepToDoor => exiting || Meeting ? -1 : AtPost || relief>=0 ? reached-1 : reached;

        internal void MeetAtDoor()
        {
            int next=StepToDoor;
            if (next<0) return;
            reached=next+1;
            relief=-1;
            Meeting=true;
            Duty=Duty.Moving;
            Retrace(0);
        }

        internal void GiveGround(Battlefield map,int tick)
        {
            var house=Building;
            if (Inside) LeaveRoom(map);
            else
            {
                var away=Outside(map,tick);
                StopApproach();
                Goal=away;
                Route(map,away,Duty.Moving);
            }
            if (Team.Garrison!=house || Team.Work!=null || !HasTeamOrder) return;
            foreach (var mate in Team.People)
                if (mate!=this && mate.Mobile && (!mate.HasTeamOrder || mate.Building==house && !mate.exiting)) return;
            Team.Garrison=null;
            Team.Accepted.Building=null;
            Team.Destination=Team.Position;
            Team.EntryLostUntil=tick+8*Production.TicksPerSecond;
            Team.Respond("Lost entry to "+house.Name,OrderReply.Refused);
            Team.NextReport=tick;
        }

        // A lost reservation and a lost room have different consequences.
        // Someone still outside can keep the same route to another window.
        internal void LosePost(Battlefield map,int tick)
        {
            // Losing a sill does not condemn the whole floor. Retreat through
            // the hall before using the street, even on Hold Fire.
            if (Inside && Mobile && !exiting && (Building.WindowLost(Post) || Building.Burning(Post)))
            {
                if (relief>=0 && Building.SafePost(relief) && Building.Holders[relief]==null) return;
                if (AtPost && !Building.Contested)
                {
                    int safe=Building.Refuge(Post);
                    if (safe>=0) { BeginRound(safe); return; }
                }
            }
            if (Inside || !Mobile) { LeaveRoom(map); return; }
            Building.Release(this,Post);
            Post=Building.Reserve(this,map);
            if (Post<0) ApproachPost(map,tick);
        }

        public bool Hold(Battlefield map, Structure building, int number)
        {
            if (number < LastOrder || building.Collapsed) return false;
            LastOrder = number;
            if (!Mobile) return false;
            Goal = building.Door;
            if (Inside)
            {
                if (Building == building) StayInside();
                else { after = building; Exit(); }
                return true;
            }
            if (Building != building) Abandon();
            Building = building;
            Post = building.Reserve(this,map);
            return ApproachPost(map,int.MaxValue);
        }

        bool ApproachPost(Battlefield map,int tick)
        {
            bool approach=Post>=0 || Building.Opposed(this);
            Goal=approach ? Building.Door : Outside(map,tick);
            if (patient != null || Duty == Duty.SeekingShelter || Duty == Duty.Resting) return true;
            // A blocked door can snap to a free cell too far away to enter.
            // Reject it once instead of repeatedly walking to that same cell.
            var entry=Goal;
            bool reachable=!approach || map.Routes.NearestReachable(Position,Goal,Travel.Foot,out entry,2) &&
                (entry-Goal).sqrMagnitude<=DoorReachSquared && map.Routes.OpenSegment(entry,Goal,Travel.Foot);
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
            if ((at-Position).sqrMagnitude < .01f) StayInside();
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

        void Abandon()
        {
            Building?.Release(this,Post);
            Building = null;
            Post = -1;
        }

        // Back the way they came in, down the stairs and out through the door.
        void Exit(bool forced=false)
        {
            displaced=forced;
            if (exiting) return;
            bool retracing=(Meeting || relief>=0) && hall.Count>0;
            Meeting=false;
            relief=-1;
            exiting = true;
            Retrace(0,includeCurrent:!retracing);
            hall.Add(Building.Door);
            rise.Add(Building.DoorLift);
            Duty = Duty.Moving;
        }

        // Reaffirming this building or holding in place cannot rewind an
        // encounter. Structural damage can still invalidate the room.
        void StayInside()
        {
            if (!Meeting || !Building.SafePost(Post)) Return();
        }

        internal void Return()
        {
            after = null;
            if (!Building.SafePost(Post))
            {
                // A halt or a repeated hold cannot put someone back into
                // the room that forced them out.
                if (exiting) displaced=true;
                else Exit(forced:true);
                return;
            }
            // Reverse the current leg through its last waypoint. Skipping it
            // could mark a walker at the post while still out on the stairs.
            if (reached>=0 && (exiting || relief>=0 || Meeting && hall.Count>0)) --reached;
            exiting = displaced = false;
            Meeting=false;
            Way(reached+1);
            relief=-1;
        }

        void Way(int from)
        {
            hall.Clear();
            rise.Clear();
            for (int k = from; k < Building.Steps(Post); ++k)
            {
                hall.Add(Building.Step(Post,k));
                rise.Add(Building.Rise(Post,k));
            }
        }

        // Keep the entrance clear. Use the same live claims as other walkers
        // so separate squads heading to a full house don't pick the same spot.
        Vector2 Outside(Battlefield map, int tick)
        {
            var b = Building;
            var threat = tick < alarmUntil ? danger : b.Fire!=null ? b.Window(b.Fire.Vents[^1].post) :
                Position+map.Outward(Team.Side,Position);
            var away = (b.Center-threat).sqrMagnitude > .01f ? (b.Center-threat).normalized : -b.Facing(0);
            float Score(Vector2 at) => 3*Vector2.Dot((at-b.Center).normalized,away)
                -.12f*(at-b.Door).magnitude+(map.Sheltered(at) ? 1.5f : 0);
            bool Open(Vector2 at) => (at-b.Door).sqrMagnitude>4 && !b.Contains(at,.5f) &&
                map.RoomFor(this,at,reserved:true) && map.Routes.Reachable(Position,at,Travel.Foot);
            var best = map.Shelter(b.Door,Key);
            float top = Open(best) ? Score(best) : float.MinValue;
            for (int i = 0; i < 24; ++i)
            {
                var direction = new Vector2(Mathf.Cos(i*Mathf.PI/12),Mathf.Sin(i*Mathf.PI/12));
                for (float r = b.Radius+.95f; r < b.Radius+2.7f; r += .8f)
                {
                    var at = b.Center+direction*r;
                    if (!map.Size.Inside(at,1) || !map.Routes.Free(at,Travel.Foot) || map.Rail(at)) continue;
                    float value = Score(at)-.4f*(r-b.Radius);
                    if (value<=top) break;
                    if (!Open(at)) continue;
                    top = value;
                    best = at;
                    break;
                }
            }
            // If every stop is taken, wait here until a post opens.
            return top==float.MinValue ? Position : best;
        }

        // Outside with a building to hold: step in when at the door and a post
        // is free, otherwise wait in cover nearby and try again.
        void Approach(Battlefield map, int tick)
        {
            if (tick<retry && Post<0) return;
            bool atDoor=AtDoor(map);
            if (tick<retry && !atDoor) return;
            retry = tick+20+Key%7;
            if (Post<0 && Building.Opposed(this))
            {
                if (!atDoor) { ApproachPost(map,tick); return; }
                if (tick<Building.DoorFreeAt) { retry=Building.DoorFreeAt; return; }
                if (Building.WaitForEntry(this)) return;
            }
            if (Post < 0) Post = Building.Reserve(this,map);
            if (Post < 0)
            {
                // Waiting outside: move round the walls if the threat is on this side.
                bool exposed = tick < alarmUntil && Vector2.Dot(Position-Building.Center,danger-Building.Center) > 0;
                if (atDoor || exposed)
                {
                    Goal=Outside(map,tick);
                    if (atDoor ? Goal!=Position : (Goal-Position).sqrMagnitude>2.2f) Route(map,Goal,Duty.Moving);
                }
                return;
            }
            if (!atDoor) { ApproachPost(map,tick); return; }
            Goal=Building.Door;
            if (tick<Building.DoorFreeAt) return;
            Building.DoorFreeAt=tick+9;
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
            DropContact(tick);
            Inside = true;
            Lift=Building.DoorLift;
            Stance=Stance.Crouch;
            UpdateCover(map,tick);
            exiting = false;
            reached = -1;
            Way(0);
            Duty = Duty.Moving;
        }

        bool CanReserveShot => !Inside && Mobile && !Pinned && PostedAt==null && !Team.HoldFire && Ammo>0 &&
            (Launcher || MemberRole==Role.Sniper);

        void ChooseWindow(Battlefield map,int tick,bool waiting=false)
        {
            if (WatchReport(tick) is not { } report) return;
            bool shot=CanReserveShot && report.stats!=null && DirectWeapon(report.stats);
            if (waiting && !shot) return;
            int better=Building.Response(this,map,report,shot);
            if (better>=0) ChangePost(better);
        }

        void ChangePost(int other)
        {
            var waiting=Building.Holders[other];
            if (waiting!=null)
            {
                if (Inside || waiting.Inside || waiting.Team!=Team) return;
                waiting.Post=Post;
            }
            Building.Holders[Post]=waiting;
            Post=other;
            Building.Holders[Post]=this;
        }

        // Retrace the authored room path to the last common waypoint. Keep
        // the old reservation until the junction so an interrupted round
        // can always retrace the correct stairs or return to the old post.
        void BeginRound(int other,bool automatic=false)
        {
            Retrace(Building.Junction(Post,other,reached));
            // Remain on holding duty: a round isn't a new march order.
            relief=other;
            changingSill=false;
            reliefOrder=automatic ? Team.LastOrder : -1;
        }

        internal void CancelWatch()
        {
            if (relief>=0 && reliefOrder>=0) Return();
        }

        void Retrace(int junction,bool includeCurrent=false)
        {
            hall.Clear();
            rise.Clear();
            // The door guard can leave after this tick's combat pass.
            Acquire(null,0);
            Ducked=GrenadeCoverUntil!=0;
            Exposed=false;
            for (int k=includeCurrent ? reached : reached-1;k>=junction;k--)
            {
                hall.Add(Building.Step(Post,k));
                rise.Add(Building.Rise(Post,k));
            }
        }

        (Vector2 point,Profile stats,Vector2 facing,int post)? WatchReport(int tick)
        {
            if (DirectedTarget is Sighting priority)
                return (priority.Position,priority.Stats,priority.Facing,priority.Post);
            var news=RecentReport(tick);
            if (news is Sighting report && (Target!=null || tick>=pressureUntil || report.At>=pressureUntil-PressureMemory))
                return (report.Position,report.Stats,report.Facing,report.Post);
            if (tick<pressureUntil && !Building.Contains(danger)) return (danger,null,default,-1);
            if (tick<warnedUntil) return (warning,null,default,-1);
            return null;
        }

        bool FreeToShift => LastOrder>=Team.LastOrder && !Team.Holding && !Team.HoldFire &&
            !Team.ForcedTarget.HasValue && !Team.SuppressionOrdered && Team.OrderedStance==null &&
            Team.Work==null && patient==null && Helper==null;

        bool CanChangeWatch(int tick) =>
            Building.CanAdapt && Mobile && PostedAt==null && Team.Work==null && Target==null &&
            tick>=GrenadeCoverUntil && (!Ducked || tick>=alarmUntil) && Strain<.3f && tick>=FireUntil && tick>=ThrowUntil;

        void Watch(Battlefield map,int tick)
        {
            var outward=Building.Facing(Post);
            // Confirmed tracking takes priority over a later radio call. A report
            // only supplies its recorded position, never a live actor in fog.
            var report=WatchReport(tick);
            Vector2 toward=Target!=null && tick<LookUntil ? LookFacing :
                report.HasValue && Building.Faces(Post,report.Value.point) ?
                    report.Value.point-ContactPoint(report.Value.point) : Vector2.zero;
            bool ahead=Vector2.Dot(toward,outward)>0;
            // Look, dwell, then check the opposite corner. Each sentry has a different rhythm.
            int glance=(tick+Key*37)/(26+Key%17);
            float turn=Pinned ? 0 : ahead ? Mathf.Clamp(Vector2.SignedAngle(outward,toward),-72,72) :
                (glance&1)==0 ? 0 : ((glance&2)==0 ? -1 : 1)*(23+(Key+glance*7)%20);
            float angle=Vector2.SignedAngle(outward,Facing);
            Facing=Rotate(outward,Mathf.MoveTowardsAngle(angle,turn,ahead ? 9 : 5));
            bool automatic=!DirectedTarget.HasValue;
            if (automatic && !FreeToShift) return;
            // A near miss can interrupt a stare even when the target is still in view.
            // Give the guard a moment below the sill, and never break a burst or rocket reload.
            bool displace=automatic && tick<sillUntil && tick>=shiftAfter && !Pinned && !Launcher &&
                Ducked && ActiveBurst==0 && PostedAt==null && tick>=FireUntil && tick>=ThrowUntil &&
                tick>=GrenadeCoverUntil && report.HasValue && Building.HasSill(Post);
            if (!displace && !CanChangeWatch(tick)) return;
            if (report.HasValue)
            {
                if (tick<nextResponse) return;
                nextResponse=tick+(displace ? 4 : 7+Key%5);
            }
            else
            {
                if (Health!=Condition.Fit || tick<nextWatch || UnderFire(tick)) return;
                nextWatch=tick+40+Key%23;
            }
            int other=Building.Round(this,map,tick,report,displace);
            if (other<0) return;
            BeginRound(other,automatic);
            changingSill=displace;
            if (displace) shiftAfter=tick+120;
        }

        void Indoors(Battlefield map,int tick)
        {
            if (relief>=0 && reliefOrder>=0 && (Pinned || !FreeToShift || Team.LastOrder!=reliefOrder ||
                Building.Holders[relief]!=null || !Building.SafePost(relief))) Return();
            if (hall.Count > 0)
            {
                var next = hall[0];
                var delta = next-Position;
                float vertical=rise[0]-Lift;
                float distance=Mathf.Sqrt(delta.sqrMagnitude+vertical*vertical);
                float stride = Team.Stats.Speed*.62f*Skirmish.Step;
                if (distance > stride)
                {
                    Lift+=vertical*stride/distance;
                    if (delta.sqrMagnitude>.0001f) TurnOnFoot(delta);
                    Velocity=delta*(stride/distance/Skirmish.Step);
                    Position += Velocity*Skirmish.Step;
                    return;
                }
                Velocity=delta/Skirmish.Step;
                Position = next;
                Lift = rise[0];
                hall.RemoveAt(0);
                rise.RemoveAt(0);
                // An exit includes the current waypoint and ends at the door.
                reached = exiting ? hall.Count-1 : relief>=0 || Meeting ? reached-1 : reached+1;
                // Reconsider a directed shot at a junction or landing, never halfway up a flight.
                bool turning=hall.Count==0 ? relief>=0 : vertical!=0;
                if (turning && Duty==Duty.Holding && !Meeting && !exiting && Building.SafePost(Post) && CanChangeWatch(tick) &&
                    DirectedTarget is Sighting order)
                {
                    int other=Building.Response(this,map,(order.Position,order.Stats,order.Facing,order.Post));
                    if (other>=0 && other!=relief) BeginRound(other);
                    else if (other<0 && relief>=0)
                    {
                        relief=-1;
                        Way(reached+1);
                    }
                }
                if (hall.Count > 0) return;
                if (relief>=0)
                {
                    // Turn at a real junction if a different approach becomes threatened.
                    if (Building.SafePost(Post) && reliefOrder>=0 && WatchReport(tick) is { } report)
                    {
                        int best=Building.Response(this,map,report,displace:changingSill);
                        int junction=best>=0 && best!=relief ? Building.Junction(Post,best,reached) : reached;
                        if (junction<reached)
                        {
                            Retrace(junction);
                            relief=best;
                            return;
                        }
                        relief=best;
                    }
                    if (relief>=0 && Building.Holders[relief]==null && Building.SafePost(relief) && !Building.Contested && !Pinned)
                        ChangePost(relief);
                    relief=-1;
                    if (!Building.SafePost(Post)) { Exit(forced:true); return; }
                    Way(reached+1);
                    return;
                }
                if (exiting)
                {
                    FinishExit(map,tick,displaced);
                    return;
                }
                if (!Meeting)
                {
                    // A long climb is not time spent on watch.
                    nextWatch=tick+(Duty==Duty.Holding ? 300 : 240)+Key%97;
                    nextResponse=tick;
                    NextCheck=tick+1;
                }
            }
            Velocity = Vector2.zero;
            if (Meeting)
            {
                Duty=Duty.Holding;
                TurnOnFoot(Building.Door-Position);
                return;
            }
            if (Duty != Duty.Resting && Duty != Duty.Recovering) Duty = Duty.Holding;
            if (Duty==Duty.Holding && (Building.CanAdapt || Building.Model=="Bunker" && Building.HasPort(Post)))
            {
                Watch(map,tick);
                return;
            }
            TurnOnFoot(Building.Facing(Post));
            if (!Building.HasPort(Post) && Duty==Duty.Holding && !Pinned && tick>=GrenadeCoverUntil && Team.Work==null)
            {
                int slit=Building.FreeSlit();
                if (slit>=0) BeginRound(slit);
            }
        }

        // Retire only the old firing gesture. The round and its timing survive ejection.
        internal int EjectedFireUntil { get; private set; }

        // Only the original event inflicts injury. Losing a room is not a
        // second, blanket health penalty for everybody who occupied it.
        public void Eject(Battlefield map,int tick=0)
        {
            EjectedFireUntil=FireUntil;
            var door = Building != null ? Building.Door : Position;
            var edge=AtPost && Building.HasPort(Post) ? Building.Window(Post)+Building.Facing(Post)*1.8f : Position;
            hall.Clear();
            rise.Clear();
            var spot = edge+new Vector2(Mathf.Sin(Key*2.4f),Mathf.Cos(Key*2.4f))*.52f;
            var routes=map.Routes;
            // A window can face a fenced pocket; a later work can also block
            // the original doorstep. Never recover to an unchecked door.
            if (!routes.NearestReachable(door,spot,Travel.Foot,out spot,5) &&
                !routes.Nearest(door,Travel.Foot,out spot))
                routes.Nearest(door,Travel.Foot,out spot,routes.Size.Width);
            Previous=Position=spot;
            FinishExit(map,tick,!exiting || displaced);
        }

        internal void BeginSap(Battlefield map,int tick,int serial)
        {
            if (!Sapping)
            {
                if (Team.Garrison!=null) LastOrder=serial;
                else EndApproach(map);
                return;
            }
            // The post is already on the ring floor. Release the seat here, without walking to the gate.
            if (AtPost)
            {
                Goal=Position;
                FinishExit(map,tick,false);
            }
            Accept(map,this==Team.Work.LeadHand ? Team.Work.Start : Position,serial);
        }

        void FinishExit(Battlefield map,int tick,bool forced)
        {
            Inside=exiting=displaced=Ducked=Exposed=Meeting=false;
            GrenadeCoverUntil=sillUntil=warnedUntil=shiftAfter=0;
            relief=reached=-1;
            Lift=0;
            steps.Clear();
            pendingFoot=Short=Stalled=false;
            Velocity=face=Vector2.zero;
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
                    nextCover=tick+Key%6;
                }
            }
            Abandon();
            destination=Position;
            if (!Mobile) { Goal=Position; Duty=Duty.Recovering; return; }
            Duty=Duty.Waiting;
            if (target!=null && !target.Collapsed) Hold(map,target,LastOrder);
            else if (target!=null) Goal=Position;
            else if (Goal!=Position) Route(map,Goal,Team.Party>=0 ? Duty.Returning : Duty.Moving);
            UpdateCover(map,tick);
        }
    }
}
