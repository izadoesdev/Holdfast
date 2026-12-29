using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The lens is tens of metres behind the field. Listen at
    // head height at its focus, with a wider stereo centre as it pulls back.
    // Build the nearby finite surfaces once, for all the sounds in this frame.
    internal sealed class FieldAcoustics
    {
        internal BattleBus.ListeningWindow Listening;
        internal const float MaxReturnMetres=110;
        internal const float LastReflection=1.5f;
        internal FieldView View;
        internal struct Path
        {
            public float Gain, Pan, Cutoff;
            public float Transmission, Distance, Walls, Pressure;
            public float Echo, Delay, EchoPan, Diffuse;
            public float Return, ReturnDelay, ReturnPan, Ridge;
            public List<(float gain,float delay,float pan)> Answers;
            public bool OppositeFaces, ShortReport;
            public Space Surroundings;
            public Structure Room;
            public float Barrier;
            public Vector2 Image;

            // The survey counts everything under the ridge as indoors. A burst on the covering is outside it.
            public void Leave()
            {
                Room=null;
                if (Surroundings==Space.Room) Surroundings=Space.Open;
            }

            // The strongest image gives the slap a direction. Other hard
            // faces feed the shared tail without adding another copy per wall.
            public void Reflect(float extra,float bounce,Vector2 image)
            {
                if (extra<.7f || extra>22) return;
                float strength=bounce/(1+.13f*extra);
                Diffuse+=strength*strength;
                if (strength<=Echo) return;
                Echo=strength;
                Delay=FieldAudio.TravelDelay(extra);
                Image=image;
            }
        }

        struct Wall
        {
            public Vector2 Normal;
            public Portal Facade;
            public float Plane, Middle, Half, Bottom, Top, Door, Lintel, Loss, Return;
        }

        // Sample the horizontal path at most four metres apart. Padding each
        // rotated footprint by half a step also catches grazing rays at corners.
        const int Cell=4;
        const float Reach=40;
        sealed class Portal
        {
            public Structure Building;
            public bool OpenPit,Inside;
            public Vector2 X,Z;
            public float Ground,Radius,Loss,Bounce,Distance,Opening;
            public int Stage,Fortification;
            public int MinX,MaxX,MinZ,MaxZ,End,RoomStart,RoomEnd=-1;

            public Vector2 Face(Vector2 from)
            {
                var d=from-Building.Center;
                return Building.Center+X*Mathf.Clamp(Vector2.Dot(d,X),-Building.Half.x,Building.Half.x)
                    +Z*Mathf.Clamp(Vector2.Dot(d,Z),-Building.Half.y,Building.Half.y);
            }
        }
        // One bit per nearby building. Additional banks keep dense scenes uncapped.
        const int Bank=64;
        readonly List<ulong[]> tiles=new();
        int columns, rows, indexed, raySteps, listener;
        readonly Dictionary<Vector2Int,List<Portal>> portals=new();
        readonly List<Portal> nearby=new();
        readonly List<Structure> ruins=new();
        readonly List<(Vector2 a,Vector2 b,float top)> banks=new();
        readonly List<(Vector2 at,Vector2 normal,float half,float low,float high)> partitions=new();
        Wall[] walls=new Wall[64];
        const int Sectors=128;
        readonly List<(int wall,int slot)>[] directions=new List<(int,int)>[Sectors];
        bool indexedDirections;
        internal int TileCount => tiles[0].Length;
        internal int PanelCount => count;
        internal int PartitionCount => partitions.Count;

        internal void ClearField()
        {
            map=null;
            weather=default;
            house=null;
            partitions.Clear();
            // A LAN viewer change can immediately repeat the survey. Keep only the empty lists.
            foreach (var cell in portals) cell.Value.Clear();
            nearby.Clear();
            banks.Clear();
            ruins.Clear();
            indexed=count=surfaceRevision=raySteps=0;
            ClearFights();
            Silent=true;
        }

        public void Reset(Battlefield field,int viewer=1)
        {
            ClearField();
            map=field;
            listener=viewer;
            columns=(field.Width+Cell-1)/Cell;
            rows=(field.Height+Cell-1)/Cell;
            if (tiles.Count==0 || TileCount!=columns*rows)
            {
                tiles.Clear();
                tiles.Add(new ulong[columns*rows]);
            }
            else foreach (var bank in tiles) System.Array.Clear(bank,0,bank.Length);
            for (int i=0;i<Sectors;i++) directions[i]??=new(8);
            Index();
        }

        static Vector2Int ListenerCell(Vector2 at) => Vector2Int.FloorToInt(at/Reach);

        void Index()
        {
            while (indexed<map.Structures.Count)
            {
                var b=map.Structures[indexed++];
                if (b.BuiltBy!=0 && b.BuiltBy!=listener || !b.FixedDeck) continue;
                var p=new Portal { Building=b,OpenPit=b.Nest };
                if (!p.OpenPit) Survey(p);
                // Append in map order to every listener cell within reach.
                // Crossing a cell edge must never reorder overlapping walls.
                var cell=ListenerCell(b.Center);
                for (int z=cell.y-1;z<=cell.y+1;z++)
                for (int x=cell.x-1;x<=cell.x+1;x++)
                {
                    var key=new Vector2Int(x,z);
                    if (!portals.TryGetValue(key,out var bucket)) portals.Add(key,bucket=new());
                    Debug.Assert(bucket.Count==0 || bucket[^1]!=p);
                    bucket.Add(p);
                }
            }
        }

        void Survey(Portal p)
        {
            var b=p.Building;
            p.X=b.ToWorld(Vector2.right)-b.Center;
            p.Z=b.ToWorld(Vector2.up)-b.Center;
            p.Ground=map.Natural(b.Center);
            p.Radius=b.Half.magnitude;
            var pad=new Vector2(Mathf.Abs(p.X.x)*b.Half.x+Mathf.Abs(p.Z.x)*b.Half.y,
                Mathf.Abs(p.X.y)*b.Half.x+Mathf.Abs(p.Z.y)*b.Half.y)+Vector2.one*(Cell*.5f);
            var low=b.Center-pad;
            var high=b.Center+pad;
            p.MinX=Mathf.Max(0,Mathf.FloorToInt(low.x/Cell));
            p.MaxX=Mathf.Min(columns-1,Mathf.FloorToInt(high.x/Cell));
            p.MinZ=Mathf.Max(0,Mathf.FloorToInt(low.y/Cell));
            p.MaxZ=Mathf.Min(rows-1,Mathf.FloorToInt(high.y/Cell));
            (p.Loss,p.Bounce)=WallStuff.Of(b).Echo;
            raySteps=Mathf.Max(raySteps,Mathf.CeilToInt((Reach+p.Radius)/Cell)+1);
        }

        void Stamp(Portal p,int slot,bool insert)
        {
            if (slot/Bank==tiles.Count) tiles.Add(new ulong[columns*rows]);
            var bank=tiles[slot/Bank];
            ulong bit=1UL<<(slot%Bank);
            for (int z=p.MinZ;z<=p.MaxZ;z++)
            for (int x=p.MinX;x<=p.MaxX;x++)
            {
                ref var tile=ref bank[z*columns+x];
                if (insert) tile|=bit;
                else tile&=~bit;
            }
        }

        ulong MarkRay(Vector2 delta,ulong[] bank)
        {
            ulong hits=0;
            // Beyond the listener neighbourhood only distance and terrain apply.
            int steps=Mathf.Max(1,Mathf.CeilToInt(delta.magnitude/Cell));
            var step=delta/steps;
            int last=Mathf.Min(steps,raySteps);
            var focus=Focus;
            for (int i=0;i<=last;i++)
            {
                float x=focus.x+step.x*i, z=focus.y+step.y*i;
                if (x<0 || z<0 || x>=columns*Cell || z>=rows*Cell) continue;
                hits|=bank[(int)z/Cell*columns+(int)x/Cell];
            }
            return hits;
        }

        int count, surfaceRevision;
        Battlefield map;
        (FieldEffects source,float phase,int tick) weather;
        Structure house;
        Vector2 right;
        float height, ear, widthSq, ceiling, ceilingReturn;
        public Vector2 Focus { get; private set; }
        internal const float NearFire=165;
        const int HushTicks=360;
        int startledUntil;
        internal bool Firing => Startled && weather.tick<startledUntil-HushTicks+20;
        Vector2 startledAt;
        internal bool Startled => weather.tick<startledUntil && (Focus-startledAt).sqrMagnitude<105*105;
        internal bool Bark { get; private set; }

        // Only a witnessed discharge can set the dogs off. A nearer one silences them.
        internal void Disturb(Vector2 point)
        {
            float range=(point-Focus).sqrMagnitude;
            if (Silent || range>NearFire*NearFire) return;
            if (range<65*65) Bark=false;
            else if (!Startled) Bark=Detailed;
            startledAt=Focus;
            startledUntil=weather.tick+HushTicks;
        }

        // Only witnessed muzzles populate the history. Moving the camera must
        // not turn an ongoing exchange into first contact.
        readonly List<(Vector2 at,int tick)> fights=new();
        float openingAt=float.NegativeInfinity;
        internal float Background { get; private set; }=1;
        // What the wind keeps while there is a fight in the picture (FieldAudio.Gather).
        internal float Aside { get; set; }=1;

        void ClearFights()
        {
            fights.Clear();
            startledUntil=0;
            openingAt=float.NegativeInfinity;
            Background=Aside=1;
        }

        // A place that has been quiet for as long as the command post takes to call a fight over. The next shot there opens
        // a new one, near or far, and the air clears for it.
        internal bool FirstReport(Vector2 at,float arrival)
        {
            if (Silent) return false;
            int now=weather.tick;
            for (int i=fights.Count-1;i>=0;i--)
            {
                var fight=fights[i];
                if (now-fight.tick>=CommandPost.FightQuiet) fights.RemoveAt(i);
                else if ((fight.at-at).sqrMagnitude<=NearFire*NearFire)
                {
                    fights[i]=(fight.at,now);
                    return false;
                }
            }
            fights.Add((at,now));
            Clear(arrival);
            return true;
        }

        // Wind and motors make room for a sound that arrives then.
        internal void Clear(float arrival) => openingAt=arrival;

        internal void UpdateBackground(float time,float volume,float contrast=1)
        {
            // Move wind and motors back 10 dB at arrival, never at the flash.
            float age=time-openingAt;
            Background=age<0 || age>=.5f ? 1 : 1-.68f*volume*
                Mathf.SmoothStep(0,1,age/.04f)*Mathf.SmoothStep(1,0,(age-.12f)/.38f);
            Background=Mathf.Min(Background,contrast);
        }

        internal float Height => height;
        public float Span { get; private set; }
        public bool Silent { get; private set; }=true;
        internal float Detail { get; private set; }
        internal bool Detailed => !Silent && Detail>0;
        public bool Cut { get; private set; }
        public bool PathsChanged { get; private set; }
        public bool Holding(Battlefield field,float phase,int tick) =>
            map==field && !Silent && weather.tick==tick && weather.phase==phase;

        public void Listen(Battlefield field,Vector2 focus,Vector2 across,float span,bool quiet,List<Site> sites=null,
            int viewer=1,(FieldEffects source,float phase,int tick) weather=default,float? eye=null)
        {
            bool changed=map!=field || viewer!=listener;
            if (changed) Reset(field,viewer);
            bool silent=quiet || span>=150;
            bool detailed=Detailed;
            Cut=changed || Silent && !silent || weather.phase<this.weather.phase || weather.tick<this.weather.tick ||
                (Focus-focus).sqrMagnitude>64 || span>Span*2 || Span>span*2;
            Bark=false;
            if (weather.tick<this.weather.tick) ClearFights();
            int previous=count;
            PathsChanged=Cut || !Focus.Equals(focus);
            this.weather=weather;
            Focus=focus;
            right=across;
            Span=span;
            widthSq=Mathf.Max(2.25f,span*span*.13f);
            Silent=silent;
            Detail=Mathf.InverseLerp(92,32,span);
            banks.Clear();
            ruins.Clear();
            count=0;
            house=null;
            if (!Detailed) { PathsChanged|=previous>0; return; }
            // Trace samples the ground between source and listener as well as the walls.
            PathsChanged|=!detailed || surfaceRevision!=field.SurfaceRevision;
            surfaceRevision=field.SurfaceRevision;
            float nextHeight=eye ?? map.Elevation(focus)+1.38f;
            float nextEar=eye ?? map.Elevation(focus)+Above(span);
            PathsChanged|=eye.HasValue && height!=nextHeight || ear!=nextEar;
            height=nextHeight;
            ear=nextEar;

            // Only public shells and completed friendly works contribute. Never
            // use inspection cutaways, occupants or door reservations.
            if (indexed!=field.Structures.Count) Index();
            portals.TryGetValue(ListenerCell(focus),out var local);
            int active=0, candidates=local?.Count ?? 0;
            for (int n=0;n<candidates;n++)
            {
                var p=local[n];
                var b=p.Building;
                if (b.Collapsed)
                {
                    if (!b.Cleared) ruins.Add(b);
                    continue;
                }
                float distance=(b.Center-focus).sqrMagnitude;
                if (distance>=Reach*Reach) continue;
                // Enclose upgrades a pit in place, without appending a new structure.
                if (p.OpenPit)
                {
                    if (!b.Bunker) continue;
                    p.OpenPit=false;
                    Survey(p);
                }
                if (active==nearby.Count || nearby[active]!=p) PathsChanged=true;
                if (PathsChanged) p.Inside=(!eye.HasValue || height<p.Ground+b.Height) && b.Contains(focus);
                float ground=p.Ground;
                float deck=ground+b.Floor;
                if (p.Inside)
                {
                    height=eye ?? deck+1.38f;
                    house=b;
                    ceiling=b.TwoStorey ? deck+Structure.Upstairs :
                        b.RoofRemains && b.Overhead>0 ? deck+b.Overhead : float.PositiveInfinity;
                    ceilingReturn=p.Bounce*(1-.16f*b.Stage);
                }
                // A turn or zoom alone leaves the listener-relative panels in place.
                int stage=b.Stage;
                float opening=!b.CanAdapt || !b.DoorRemains ? 1 : View?.DoorOpening(b) ?? 0;
                if (!PathsChanged && p.Stage==stage && p.Fortification==b.Fortification && p.Opening==opening)
                {
                    Debug.Assert(p.End>count && p.End<=previous);
                    count=p.End;
                    ++active;
                    continue;
                }
                p.Opening=opening;
                p.Stage=stage;
                p.Fortification=b.Fortification;
                p.Distance=Mathf.Sqrt(distance);
                float fade=Mathf.InverseLerp(Reach,Reach-4,p.Distance);
                float solid=(1-.16f*p.Stage+.06f*p.Fortification)*fade;
                Shell(b.Center,p.X,p.Z,b.Half,ground-1.1f,ground+b.WallHeight,p.Loss*solid,p.Bounce*solid,b.DoorHalfWidth*opening,deck+b.DoorHeight);
                if (b.CanAdapt)
                    for (int i=count-4;i<count;i++) walls[i].Facade=p;
                if (b.TwoStorey && distance<14*14)
                {
                    // A city shell opens its full plan. Only nearby interior echoes need it.
                    if (p.RoomEnd<0)
                    {
                        p.RoomStart=partitions.Count;
                        Rooms(b,p.X,p.Z,ground);
                        p.RoomEnd=partitions.Count;
                    }
                    float inner=solid*Mathf.InverseLerp(14,12,p.Distance);
                    for (int i=p.RoomStart;i<p.RoomEnd;i++)
                    {
                        var r=partitions[i];
                        Panel(r.at,r.normal,r.half,r.low,r.high,p.Loss*inner*.73f,house==b ? p.Bounce*inner*.74f : 0);
                    }
                }
                p.End=count;
                // Only a change of membership rewrites the grid, never a pan
                // within the same block or a change to a wall's absorption.
                if (active==nearby.Count)
                {
                    nearby.Add(p);
                    Stamp(p,active,true);
                }
                else if (nearby[active]!=p)
                {
                    Stamp(nearby[active],active,false);
                    nearby[active]=p;
                    Stamp(p,active,true);
                }
                ++active;
            }
            while (nearby.Count>active)
            {
                PathsChanged=true;
                int last=nearby.Count-1;
                Stamp(nearby[last],last,false);
                nearby.RemoveAt(last);
            }
            if (sites!=null)
                foreach (var site in sites)
                {
                    if (site.Side==viewer && site.Host==null && (site.Position-focus).sqrMagnitude<36*36)
                        Yard(site);
                }
            foreach (var line in field.Defences)
            {
                if (line.side!=0 && line.side!=viewer || !Battlefield.Solid(line.type)) continue;
                var near=Battlefield.NearestOnLine(focus,line.a,line.b);
                float range=(near-focus).sqrMagnitude;
                if (range>90*90) continue;
                float ground=field.Natural(near);
                float top=ground+Battlefield.WallHeight(line.type);
                banks.Add((line.a,line.b,top));
                if (range>24*24) continue;
                var axis=line.b-line.a;
                Panel((line.a+line.b)*.5f,Vector2.Perpendicular(axis.normalized),axis.magnitude*.5f,ground-.1f,top,.34f,0);
            }
            PathsChanged|=count!=previous;
            if (PathsChanged) indexedDirections=false;
        }

        // Art/works.py local metres. Import mirrors X, then FieldView.Make
        // scales the assembled yard across the ground, never in height.
        void Yard(Site site)
        {
            var z=Footprint.ToWorld(Vector2.up,Vector2.zero,site.Yaw);
            var x=Vector2.Perpendicular(z);
            float floor=map.Natural(site.Position);
            void Box(float u,float v,float w,float d,bool tent=false)
            {
                Shell(site.Position+x*u+z*v,x,z,new Vector2(w,d)*.5f,floor-.1f,floor+(tent ? 3.3f : 2.5f),
                    tent ? .26f : .55f,tent ? .036f : .23f,tent ? .75f : 0,floor+2);
            }
            switch (site.Type)
            {
                case Works.ForwardBase: Box(-.601f,.461f,5.351f,6.614f,true); Box(4.117f,1.419f,2.447f,5.266f); break;
                case Works.Clinic: Box(-.71f,.329f,5.544f,5.533f,true); break;
                case Works.Depot: Box(-3.491f,1.077f,2.392f,5.073f); Box(-.845f,1.077f,2.392f,5.073f); break;
                case Works.Relay: Box(-1.374f,.239f,2.423f,3.526f); break;
                case Works.Bunkhouse: Box(0,0,8.39f,5.48f); break;
                case Works.Outpost or Works.Helipad: break;
                default: throw new System.InvalidOperationException("Nobody says which walls "+site.Type+" has");
            }
        }

        void Shell(Vector2 at,Vector2 x,Vector2 z,Vector2 half,float low,float top,float loss,float bounce,float door,float lintel)
        {
            var d=Focus-at;
            float u=Vector2.Dot(d,x), v=Vector2.Dot(d,z);
            bool inside=Mathf.Abs(u)<=half.x && Mathf.Abs(v)<=half.y;
            Panel(at-x*half.x,-x,half.y,low,top,loss,inside || u<-half.x ? bounce : 0);
            Panel(at+x*half.x, x,half.y,low,top,loss,inside || u> half.x ? bounce : 0);
            Panel(at+z*half.y, z,half.x,low,top,loss,inside || v> half.y ? bounce : 0);
            Panel(at-z*half.y,-z,half.x,low,top,loss,inside || v<-half.y ? bounce : 0,door,lintel);
        }

        // Door gaps are already cut into the surveyed partitions. Exclude
        // stair treads, trim and lintels from the ground-floor sound path.
        void Rooms(Structure b,Vector2 x,Vector2 z,float ground)
        {
            var room=b.Shell?.rooms;
            if (room==null) return;
            for (int i=0;i<room.Length;i+=6)
            {
                float u=room[i], low=room[i+1], v=room[i+2], w=room[i+3]-u, high=room[i+4], d=room[i+5]-v;
                if (low>b.Floor+.01f || high-low<1.9f || Mathf.Min(w,d)>.17f || Mathf.Max(w,d)<.2f) continue;
                partitions.Add((b.ToWorld(new Vector2(u+.5f*w,v+.5f*d)),w<d ? x : z,.5f*Mathf.Max(w,d),
                    ground+low,ground+high));
            }
        }

        void Panel(Vector2 centre,Vector2 normal,float half,float low,float top,float loss,float bounce,float door=0,float lintel=0)
        {
            if (half<=0) return;
            if (count==walls.Length) System.Array.Resize(ref walls,count*2);
            var d=centre-Focus;
            var wall=new Wall
            {
                Normal=normal, Plane=Vector2.Dot(d,normal), Middle=Vector2.Dot(d,Vector2.Perpendicular(normal)),
                Half=half, Bottom=low, Top=top, Door=door, Lintel=lintel, Loss=loss, Return=bounce
            };
            // Damage or construction can change a direct path under a stationary ear.
            ref var old=ref walls[count++];
            if (!PathsChanged)
                PathsChanged=old.Loss!=loss || old.Plane!=wall.Plane || old.Middle!=wall.Middle ||
                    old.Normal!=normal || old.Half!=half || old.Top!=top || old.Bottom!=low ||
                    old.Door!=door || old.Lintel!=lintel;
            old=wall;
        }

        public float Pan(Vector2 source)
        {
            var d=source-Focus;
            return .88f*Vector2.Dot(d,right)/Mathf.Sqrt(widthSq+d.sqrMagnitude);
        }

        internal enum Space { Open, Street, Court, Room }

        // Only permanent town scenery can make a sound on its own.
        internal bool StreetPoint(float pick,out Vector3 point,bool clear=false)
        {
            point=default;
            if (nearby.Count<2) return false;
            int start=(int)(pick*nearby.Count);
            // Start a passing sound at an audible facade. It can fall behind
            // a wall as the listener moves. A fixed engine keeps its position.
            for (int i=0;i<(clear ? nearby.Count : 1);i++)
            {
                var p=nearby[(start+i)%nearby.Count];
                if (p.Inside || p.Building.BuiltBy!=0 || !p.Building.CanAdapt) continue;
                point=p.Face(Focus).World(p.Ground+p.Building.Floor+1.4f);
                if (!clear || Trace(point).Gain>.8f) return true;
            }
            return false;
        }

        // Use the shell index at the muzzle. Moving the camera behind a
        // house can muffle the sound, but cannot put the shooter indoors.
        internal Space Surroundings(Vector2 at,float elevation) => Surroundings(at,elevation,out _);

        // The surveyed footprint includes the wall itself. Sample the air
        // on the struck face without moving the impact, cover ray or delay.
        internal void WallContact(ref Path path,Vector3 contact,Vector3 normal)
        {
            if (normal==default || !Detailed) return;
            var air=contact+normal*.1f;
            path.Surroundings=Surroundings(air.Ground(),air.y,out path.Room);
        }

        Space Surroundings(Vector2 at,float elevation,out Structure room)
        {
            room=null;
            if (!Detailed || !portals.TryGetValue(ListenerCell(at),out var local)) return Space.Open;
            int sides=0,close=0;
            foreach (var p in local)
            {
                var b=p.Building;
                if (p.OpenPit || b.Collapsed || elevation>p.Ground+b.WallHeight) continue;
                var d=at-b.Center;
                if (d.sqrMagnitude>Reach*Reach) continue;
                var half=b.Half;
                var wall=d-p.X*Mathf.Clamp(Vector2.Dot(d,p.X),-half.x,half.x)
                          -p.Z*Mathf.Clamp(Vector2.Dot(d,p.Z),-half.y,half.y);
                float gap=wall.sqrMagnitude;
                if (gap>26*26) continue;
                if (gap<.001f && b.RoofRemains && b.Contains(at))
                {
                    room=b;
                    return Space.Room;
                }
                int side=Mathf.Abs(wall.x)>Mathf.Abs(wall.y) ? (wall.x<0 ? 1 : 2) : (wall.y<0 ? 4 : 8);
                sides|=side;
                if (gap<12*12) close|=side;
            }
            // At least three close faces enclose a court. Opposing blocks
            // farther apart leave an open axis for a long street reflection.
            if (close is 7 or 11 or 13 or 14 or 15) return Space.Court;
            return (sides&3)==3 || (sides&12)==12 ? Space.Street : Space.Open;
        }

        // Copied into the voice before the next shot reuses this list.
        internal const int MaxAnswers=12;
        readonly List<(float gain,float delay,float pan)> answers=new(MaxAnswers);

        // A large, witnessed report can reach beyond the local wall survey.
        // An empty plain stays empty, even at a wide zoom.
        internal void Landscape(Vector2 source,float speed,ref Path path,bool opening=false)
        {
            path.Answers=null;
            if (Silent || map==null || !map.Size.Inside(source)) return;
            answers.Clear();
            float groundSq=(source-Focus).sqrMagnitude;
            float direct=Mathf.Max(path.Distance,Mathf.Sqrt(groundSq));
            float heightSq=Mathf.Max(0,direct*direct-groundSq);
            // The distant microphone already contains a roll. Only the opening
            // report adds individual answers to what escaped the source room.
            if (!opening && (direct>320 || path.Room!=null)) return;
            void Answer(Vector2 point,float reflect,float area)
            {
                float a=(point-source).magnitude,b=Mathf.Sqrt((point-Focus).sqrMagnitude+heightSq);
                float extra=a+b-direct;
                float delay=extra/speed;
                if (delay<.30f || delay>LastReflection) return;
                // Area of the first Fresnel zone at 500 Hz. Only the part
                // covered by the facade contributes to the returning wave.
                float zone=Mathf.PI*(speed/500)*a*b/(a+b);
                float fill=Mathf.Min(1,area/Mathf.Max(1,zone));
                float gain=Mathf.Min(.18f,reflect*fill*Mathf.Max(direct,10)/(a+b));
                if (gain<.003f) return;
                int i=answers.Count;
                if (i==MaxAnswers && answers[i-1].gain>=gain) return;
                if (i<MaxAnswers) answers.Add(default);
                else i--;
                while (i>0 && answers[i-1].gain<gain)
                {
                    answers[i]=answers[i-1];
                    i--;
                }
                answers[i]=(gain,delay,Pan(point));
            }
            // Each indexed static building occurs in the nine cells around
            // its centre. Read only the centre cell, without a per-shot list.
            var middle=ListenerCell((source+Focus)*.5f);
            int extent=Mathf.CeilToInt((direct+speed*LastReflection)/(2*Reach));
            for (int z=-extent;z<=extent;z++)
            for (int x=-extent;x<=extent;x++)
            {
                var key=new Vector2Int(middle.x+x,middle.y+z);
                if (!portals.TryGetValue(key,out var cell)) continue;
                foreach (var p in cell)
                {
                    var b=p.Building;
                    if (p.OpenPit || b.Collapsed || !ListenerCell(b.Center).Equals(key)) continue;
                    Answer(p.Face(source),p.Bounce,b.WallHeight*p.Radius);
                }
            }
            for (int axis=0;axis<4;axis++)
            {
                Vector2 ray=axis==0 ? Vector2.right : axis==1 ? -Vector2.right :
                    axis==2 ? Vector2.up : -Vector2.up;
                float last=map.Natural(source), top=last;
                for (int reach=32;reach<=256;reach+=32)
                {
                    var at=source+ray*reach;
                    if (!map.Size.Inside(at)) break;
                    float y=map.Natural(at);
                    if (y>top && y>last+1)
                        Answer(at,Mathf.InverseLerp(1,9,y-last)*(map.Snow(at) ? Laws.SnowReturn : 1),32*(y-last));
                    top=Mathf.Max(y,top);
                    last=y;
                }
            }
            path.Answers=answers;
        }

        // A bank across the field can scatter a shot back long after the
        // local ground image. Trace only the works and shells the viewer knows.
        internal void FieldReturn(Vector3 source,Vector3 direction,float listenerY,float direct,ref Path path)
        {
            if (!Detailed || house!=null || path.Room!=null || direct>120 || !map.Size.Inside(source.Ground())) return;
            var listenerPoint=Focus.World(listenerY);
            var ground=source.Ground();
            // Bursts and steep launches illuminate both sides of the street.
            bool radial=direction==Vector3.zero;
            float detail=Detail*Mathf.InverseLerp(120,80,direct);
            (float gain,float delay,float pan) best=default,left=default,right=default;
            float slopes=0;
            void Face(Vector2 at,float y,float size,float material,bool facade=false,bool slope=false)
            {
                var point=at.World(y);
                var leg=point-source;
                float length=leg.magnitude;
                if (length<5) return;
                float extra=length+(listenerPoint-point).magnitude-direct;
                if (extra<(facade ? .010f*FieldAudio.SoundSpeed : 9) || extra>MaxReturnMetres) return;
                // Distant walls give a late return, but the first street reflection
                // belongs to the closest illuminated pair.
                if (facade) material*=Mathf.Min(1,.060f*FieldAudio.SoundSpeed/extra);
                float facing=radial ? 1 : Mathf.Clamp01(.5f+.5f*Vector3.Dot(direction,leg)/length);
                float strength=material*(.24f+.76f*facing*facing)*Mathf.Min(1,size/9)/(1+extra*.012f);
                if (slope) slopes+=strength*strength;
                if (!facade && strength<=best.gain) return;
                var tap=(gain:strength,delay:FieldAudio.TravelDelay(extra),pan:Pan(at));
                if (strength>best.gain) best=tap;
                if (!facade) return;
                if (tap.pan<-.16f && strength>left.gain) left=tap;
                if (tap.pan>.16f && strength>right.gain) right=tap;
            }
            // A muzzle lights the slope ahead, a burst can return from any side.
            void Slope(Vector2 axis)
            {
                for (int reach=32;reach<=96;reach+=32)
                {
                    var crest=ground+reach*axis;
                    if (!map.Size.Inside(crest)) break;
                    float top=map.Natural(crest);
                    if (top<=source.y) continue;
                    float rise=top-map.Natural(crest-axis*16);
                    if (rise>1) Face(crest,top,16,.52f*Mathf.InverseLerp(1,6,rise),slope:true);
                }
            }
            var beam=direction.Ground();
            if (radial)
            {
                Slope(Vector2.right); Slope(-Vector2.right);
                Slope(Vector2.up); Slope(-Vector2.up);
            }
            else Slope(beam);
            // Keep the strongest arrival directional, but scatter energy from the whole slope.
            if (slopes>0) path.Ridge=Mathf.Sqrt(slopes)*detail;
            float bankReturn=Mathf.Lerp(.47f,.65f,Mathf.InverseLerp(20,53,Span));
            foreach (var bank in banks)
            {
                var middle=(bank.a+bank.b)*.5f;
                // Aim the return at the illuminated part of the bank. A
                // grazing shot catches only an edge of the same surface.
                var axis=bank.b-bank.a;
                var spot=ground+beam*Mathf.Max(0,Vector2.Dot(middle-ground,beam));
                var point=Battlefield.NearestOnLine(spot,bank.a,bank.b);
                float incidence=radial ? 1 : Mathf.Abs(Vector2.Dot(beam,Vector2.Perpendicular(axis.normalized)));
                Face(point,bank.top,axis.magnitude,bankReturn*incidence/(1+.06f*(point-spot).magnitude));
            }
            foreach (var p in nearby)
            {
                var b=p.Building;
                if (p.Inside || b.Contains(ground)) continue;
                Face(p.Face(ground),p.Ground+b.WallHeight*.5f,2*p.Radius,p.Bounce*2.6f*(1-.16f*p.Stage),true);
            }
            // In a street spend the two existing taps on opposite sides of
            // the listener. The muzzle and each facade set their own delay.
            if (left.gain>0 && right.gain>0 && Mathf.Max(left.gain,right.gain)>=best.gain)
            {
                path.OppositeFaces=true;
                path.Echo=left.gain*detail;
                path.Delay=left.delay;
                path.EchoPan=left.pan;
                path.Return=right.gain*detail;
                path.ReturnDelay=right.delay;
                path.ReturnPan=right.pan;
                return;
            }
            path.Return=best.gain*detail;
            path.ReturnDelay=best.delay;
            path.ReturnPan=best.pan;
        }

        // Use only the same public shells as the acoustic paths. A case
        // falling from upstairs should hit that floor, not the garden below.
        internal bool FloorBelow(Vector2 at,float y,ref float floor)
        {
            foreach (var p in nearby)
            {
                var b=p.Building;
                if ((at-b.Center).sqrMagnitude>p.Radius*p.Radius || !b.Contains(at)) continue;
                float deck=p.Ground+b.Floor;
                if (deck>y) continue;
                floor=deck+(b.TwoStorey && y>=deck+Structure.Upstairs ? Structure.Upstairs : 0);
                return true;
            }
            return false;
        }

        bool OnRubble(Vector2 at)
        {
            foreach (var ruin in ruins)
                if (ruin.Buries(at)) return true;
            return false;
        }

        internal FoleyTone Blade(Vector2 at)
        {
            if (OnRubble(at) || map.OnRoad(at)) return FoleyTone.SpadeStone;
            return map.Layout.Land.Desert ? FoleyTone.SpadeSand : FoleyTone.Spade;
        }

        internal struct WheelContact
        {
            public Path Sound;
            public float Soft, Road, Rubble;
        }

        // A low wall can hide the running gear while the engine is clear.
        // Trace once, sampling the centre of each belt or the four tyres.
        internal WheelContact Wheels(in Motion pose,VehicleSpec machine,float detail)
        {
            var contact=new WheelContact
            {
                Sound=Trace(pose.Position.World(map.Natural(pose.Position)+.18f),true)
            };
            contact.Sound.Echo*=detail;
            float weight=detail*(machine.Tracked ? .5f : .25f);
            var side=Vector2.Perpendicular(pose.Facing)*machine.HalfTrack;
            if (machine.Tracked)
            {
                Sample(pose.Position-side);
                Sample(pose.Position+side);
                return contact;
            }
            var axles=machine.Axles;
            var rear=pose.Position-pose.Facing*axles.Rear;
            var front=rear+pose.Facing*axles.Wheelbase;
            Sample(front-side);
            Sample(front+side);
            Sample(rear-side);
            Sample(rear+side);
            return contact;

            void Sample(Vector2 at)
            {
                if (OnRubble(at)) { contact.Rubble+=weight; return; }
                if (FieldView.Tread(map,at,false)==FoleyTone.Grit) contact.Road+=weight;
                else contact.Soft+=weight;
            }
        }

        // The wall index only needs circular order. Project onto a diamond,
        // then keep using the exact segment intersection for every candidate.
        static int Sector(Vector2 d)
        {
            float sum=Mathf.Abs(d.x)+Mathf.Abs(d.y);
            if (sum==0) return 0;
            float q=Mathf.Abs(d.y)/sum;
            if (d.x<0) q=2-q;
            if (d.y<0) q=4-q;
            return (int)(q*(Sectors/4)) & (Sectors-1);
        }

        // A sample within half a step of either endpoint or anywhere between
        // them must hit this building's stamped cells. Keep edge cases on the grid.
        bool Covered(Portal p,Vector2 end)
        {
            const float pad=Cell*.5f+.01f;
            float reach=(raySteps-1)*Cell;
            if (end.sqrMagnitude>=reach*reach) return false;
            end+=Focus;
            return end.x>p.MinX*Cell+pad && end.x<(p.MaxX+1)*Cell-pad &&
                end.y>p.MinZ*Cell+pad && end.y<(p.MaxZ+1)*Cell-pad;
        }

        // Preserve panel order and include adjoining sectors for grazing rays.
        void IndexDirections()
        {
            foreach (var list in directions) list.Clear();
            int slot=0;
            for (int i=0;i<count;i++)
            {
                if (slot<nearby.Count && i==nearby[slot].End) ++slot;
                ref readonly var w=ref walls[i];
                if (w.Plane==0) continue;
                var tangent=Vector2.Perpendicular(w.Normal);
                float half=w.Plane>0 ? w.Half : -w.Half;
                var a=w.Normal*w.Plane+tangent*(w.Middle-half);
                var b=w.Normal*w.Plane+tangent*(w.Middle+half);
                int first=Sector(a), last=Sector(b);
                int length=Mathf.Min(Sectors,((last-first)&(Sectors-1))+3);
                int check=-1;
                if (slot<nearby.Count)
                {
                    var p=nearby[slot];
                    float scale=w.Normal.sqrMagnitude;
                    if (!Covered(p,a/scale) || !Covered(p,b/scale)) check=slot;
                }
                for (int j=0;j<length;j++)
                {
                    int bin=(first-1+j)&(Sectors-1);
                    directions[bin].Add((i,check));
                }
            }
            indexedDirections=true;
        }

        internal static float SmoothCutoff(float from,float to,float seconds) =>
            from<=0 || to<=0 || Mathf.Abs(to-from)<1 ? to : to*Mathf.Exp(Mathf.Log(from/to)*Mathf.Exp(-seconds/.035f));

        public Path Trace(Vector3 source,bool reflect=false,bool directPan=true)
        {
            if (Silent) return default;
            var at=source.Ground();
            var path=new Path { Pan=directPan ? Pan(at) : 0, Gain=1, Cutoff=22000 };
            if (Detail<=0) return path;
            Trace(at,source.y,reflect,ref path);
            return path;
        }

        internal void Retrace(Vector2 at,float elevation,ref Path path) => Trace(at,elevation,false,ref path,true);

        // Measure the ray where it crosses the facade. Sills and boarded
        // firing slots belong to the building, regardless of who occupies it.
        static float Window(Portal p,Vector2 normal,Vector2 point,float y)
        {
            var b=p.Building;
            float aperture=0;
            var across=Vector2.Perpendicular(normal);
            for (int i=0;b.HasPort(i);i++)
            {
                if (!b.HasSill(i) || Vector2.Dot(b.Facing(i),normal)<.99f) continue;
                float width=b.PortHalfWidth(i)-Mathf.Abs(Vector2.Dot(point-b.Port(i),across));
                if (width<=0) continue;
                float mid=p.Ground+b.Floor+b.Storey(i)+b.PortHeight(i);
                float gap=(b.Fortification>=Structure.Fortified ? .08f : .56f)-Mathf.Abs(y-mid);
                aperture=Mathf.Max(aperture,Mathf.Clamp01(7*Mathf.Min(width,gap)));
            }
            return aperture;
        }

        void Trace(Vector2 at,float elevation,bool reflect,ref Path path,bool moving=false)
        {
            var d=at-Focus;
            float dy=elevation-height, distance=Mathf.Sqrt(d.sqrMagnitude+dy*dy);
            float through=1, ground=1, direct=1, down=elevation-ear;
            path.Barrier=0;
            if (reflect) path.Surroundings=Surroundings(at,elevation,out path.Room);
            if (reflect && house!=null && ceiling<float.PositiveInfinity && height<ceiling &&
                elevation<ceiling && house.Contains(at))
            {
                float extra=Mathf.Sqrt(distance*distance+4*(ceiling-height)*(ceiling-elevation))-distance;
                path.Reflect(extra,ceilingReturn,at);
            }
            if (house!=null && elevation>ceiling-.35f)
            {
                var local=house.ToLocal(at);
                float inset=Mathf.Min(house.Half.x-Mathf.Abs(local.x),house.Half.y-Mathf.Abs(local.y));
                // The slab blocks the crack as well as reducing the transmitted level.
                path.Barrier=.48f*Mathf.Clamp01(inset/.35f)*Mathf.InverseLerp(ceiling-.35f,ceiling+.35f,elevation);
                through-=path.Barrier;
            }
            float slab=path.Barrier;
            if (distance>2)
            {
                var mid=Focus+d*.5f;
                float cut=map.CutWeight(mid);
                bool hard=cut>Battlefield.TrenchBank || map.OnRoad(mid) || house!=null && house.Contains(mid);
                ground*=1-(hard ? .025f : .13f)*Mathf.InverseLerp(2,20,distance);
                // Reuse the midpoint cut for the same three terrain probes. Only one bank loss applies.
                if (map.Natural(mid)+Battlefield.Deformation(cut)>height+.5f*dy+.12f ||
                    map.Elevation(Focus+d*.25f)>height+.25f*dy+.12f ||
                    map.Elevation(Focus+d*.75f)>height+.75f*dy+.12f) ground*=.6f;
            }
            // A direct ray only meets marked footprints. A reflection can
            // also reach a building off the ray, within the extra path budget.
            if (moving && count>0 && !indexedDirections) IndexDirections();
            var candidates=moving && count>0 ? directions[Sector(d)] : null;
            int limit=moving ? candidates?.Count ?? 0 : count;
            ulong hits=0;
            int block=0, end=0, bank=-1;
            for (int i=0;i<limit;i++)
            {
                if (!moving && i==end && block<nearby.Count)
                {
                    if (block%Bank==0) hits=MarkRay(d,tiles[block/Bank]);
                    if (hits==0 && !reflect)
                    {
                        block=Mathf.Min(nearby.Count,(block/Bank+1)*Bank);
                        end=nearby[block-1].End;
                        i=end-1;
                        continue;
                    }
                    var p=nearby[block++];
                    end=p.End;
                    bool crossed=(hits&1)!=0;
                    hits>>=1;
                    if (!crossed && (!reflect ||
                        p.Distance+(p.Building.Center-at).magnitude>distance+22+2*p.Radius))
                    {
                        i=end-1;
                        continue;
                    }
                }
                var (panel,slot)=moving ? candidates[i] : (i,-1);
                ref readonly var w=ref walls[panel];
                float a=w.Plane, b=a-Vector2.Dot(d,w.Normal);
                bool crossing=a*b<0;
                if (!crossing && (!reflect || w.Return<=0 || a*b<=.01f)) continue;
                // Mirror the source across the wall. A return is real only
                // if the specular point is on the panel, outside its opening.
                float t=a/(crossing ? a-b : a+b);
                float y=height+t*dy;
                // A blast or a big gun is heard where the camera hangs, so only what stands in that line holds it back.
                // The walls round the source or the listener hold back both.
                bool own=crossing && w.Facade is Portal shell && (shell.Inside || shell.Building.Contains(at));
                float high=own ? y : ear+t*down;
                bool masks=crossing && high>=w.Bottom && high<=w.Top;
                bool low=y>=w.Bottom && y<=w.Top;
                if (!low && !masks) continue;
                float along=Mathf.Abs(t*Vector2.Dot(d,Vector2.Perpendicular(w.Normal))-w.Middle);
                if (along>w.Half) continue;
                if (slot>=0)
                {
                    if (bank!=slot/Bank)
                    {
                        bank=slot/Bank;
                        hits=MarkRay(d,tiles[bank]);
                    }
                    if ((hits&(1UL<<(slot%Bank)))==0) continue;
                }
                // Ease across a jamb or over a low wall instead of switching
                // the entire engine or river loop at a razor-thin boundary.
                if (masks && !own) direct*=1-w.Loss*Coverage(w,along,high,out _);
                if (!low) continue;
                float coverage=Coverage(w,along,y,out float full);
                if (crossing)
                {
                    float loss=w.Loss*coverage;
                    if (w.Facade is Portal face && (face.Inside || face.Building.Contains(at)))
                    {
                        // The solid part passes pressure but cuts the crack.
                        float window=Window(face,w.Normal,Focus+t*d,y);
                        path.Barrier=Mathf.Max(path.Barrier,loss*(1-window));
                        loss=.79f*loss*(1-.17f*window)+.30f*(full-coverage);
                    }
                    through*=1-loss;
                    if (own) direct*=1-loss;
                    continue;
                }
                float extra=Mathf.Sqrt(distance*distance+4*a*b)-distance;
                path.Reflect(extra,w.Return*coverage,at+w.Normal*(2*b));
            }
            // The leading pressure travels to the elevated listener. The
            // head-height ground probes still shade the remaining field.
            path.Walls=direct*(1-slab);
            path.Transmission=through*ground;
            path.Distance=distance;
            ApplyZoom(ref path);
            if (reflect)
            {
                path.Echo*=Detail;
                path.Diffuse=Mathf.Sqrt(path.Diffuse)*Detail;
                if (path.Echo>0) path.EchoPan=Pan(path.Image);
            }
        }

        static float Coverage(in Wall w,float along,float y,out float full)
        {
            full=Mathf.Clamp01(7*Mathf.Min(w.Half-along,w.Top-y));
            return w.Door>0 ? Mathf.Min(full,Mathf.Clamp01(7*Mathf.Max(along-w.Door,y-w.Lintel))) : full;
        }

        // How far above the ground the sound of a picture is taken, for its height in metres.
        internal static float Above(float span) => span*.9f;

        internal void ApplyZoom(ref Path path)
        {
            path.Gain=Mathf.Lerp(1,path.Transmission,Detail);
            path.Pressure=Mathf.Lerp(1,path.Walls,Detail);
            path.Cutoff=Mathf.Max(540,22000*path.Gain*path.Gain/(1+.035f*path.Distance*Detail));
            if (path.Barrier>0)
            {
                float blocked=path.Barrier*Detail;
                path.Cutoff=Mathf.Min(path.Cutoff,58/(blocked*blocked));
            }
        }
    }

    // From a wide view the whole district sounds at once. The fights that endanger our people most keep their full level
    // and everything else steps back. It knows only what our units have reported about themselves.
    internal sealed class WideMix
    {
        internal const int Kept=3;
        internal const float BackgroundDb=6;
        internal static readonly float Back=Mathf.Pow(10,-BackgroundDb/20);
        readonly List<(Vector2 at,int unit,int danger)> exposed=new();
        internal readonly List<Vector2> Fights=new(Kept);
        int readAt=-1;
        float background=1;

        // Nothing changes at the zoom a battle opens with. The step is complete where reports sound from the far microphone alone.
        internal static float Wide(float span) => Mathf.SmoothStep(0,1,Mathf.InverseLerp(FieldCamera.Opening,FieldAudio.FarSpan,span));

        static bool Together(Vector2 a,Vector2 b) => (a-b).sqrMagnitude<CommandPost.FightReach*CommandPost.FightReach;

        internal void Read(CommandPost desk,int now,float span)
        {
            float wide=Wide(span);
            background=Mathf.Pow(10,-BackgroundDb*wide/20);
            if (wide<=0 || now==readAt) return;
            readAt=now;
            exposed.Clear();
            Fights.Clear();
            foreach (var g in desk.Units)
                if (g.ReportedAt>=0 && !g.Safe && g.LostAt<0 && (g.PinnedDown || g.UnderFire))
                    Expose(g.Position,g.Id,g.PinnedDown ? DeskUpdate.Pinned : DeskUpdate.UnderFire);
            foreach (var item in desk.Log)
            {
                if (now-item.At>=Group.FireQuietTicks) break;
                if (item.Unit>=0 && item.Position is { } at) Expose(at,item.Unit,item.Kind);
            }
            // A fight is as dangerous as the warnings of all the units in it together.
            while (Fights.Count<Kept && exposed.Count>0)
            {
                int most=0;
                Vector2 worst=default;
                foreach (var (at,_,_) in exposed)
                {
                    int sum=0;
                    foreach (var other in exposed) if (Together(at,other.at)) sum+=other.danger;
                    if (sum>most) (most,worst)=(sum,at);
                }
                Fights.Add(worst);
                for (int i=exposed.Count-1;i>=0;i--) if (Together(worst,exposed[i].at)) exposed.RemoveAt(i);
            }
        }

        // Each unit counts once, with its worst news.
        void Expose(Vector2 at,int unit,DeskUpdate kind)
        {
            int danger=CommandPost.Severity(kind);
            if (danger==0) return;
            int i=exposed.FindIndex(e => e.unit==unit);
            if (i<0) exposed.Add((at,unit,danger));
            else if (danger>exposed[i].danger) exposed[i]=(at,unit,danger);
        }

        // A gun belongs to the fight it stands in and to the one its rounds land in. With nobody in danger nothing steps back.
        internal float Share(Vector2? source,Vector2? target)
        {
            if (Fights.Count==0) return 1;
            foreach (var fight in Fights)
                if (source is { } from && Together(fight,from) || target is { } to && Together(fight,to)) return 1;
            return background;
        }
    }

    // Filters affect every source on their object; keep each one off the
    // interface tones and all other voices. Reuse each source with its filter.
    internal sealed class FieldVoice
    {
        public readonly AudioSource Source;
        readonly AudioLowPassFilter filter;

        internal static AudioLowPassFilter Filter(GameObject holder)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return null; // Web Audio has no Unity low-pass component.
#else
            return holder.AddComponent<AudioLowPassFilter>();
#endif
        }

        readonly BattleBus.ListeningWindow window;
        // Keep ramps in dry units so repeated updates cannot compound the lift.
        internal float Dry { get; private set; }
        internal void Level(float gain)
        {
            Dry=gain;
            Source.volume=Mathf.Min(1,gain*(window?.Gain ?? 1));
        }

        public FieldVoice(GameObject parent,string name,FieldAcoustics ear)
        {
            window=ear?.Listening;
            var child=new GameObject(name);
            child.transform.SetParent(parent.transform,false);
            Source=child.AddComponent<AudioSource>();
            Source.playOnAwake=false;
            filter=Filter(child);
        }

        internal static float Blend(float dt) => 1-Mathf.Exp(-dt*38);

        public void Set(float gain,float pan,float cutoff,bool cut,float? mixedBlend=null)
        {
            if (!cut)
            {
                float dt=FilmTime.Step;
                float blend=mixedBlend ?? Blend(dt);
                if (!mixedBlend.HasValue) gain=Mathf.Lerp(Dry,gain,blend);
                pan=Mathf.Lerp(Source.panStereo,pan,blend);
                if (filter) cutoff=FieldAcoustics.SmoothCutoff(filter.cutoffFrequency,cutoff,dt);
            }
            Level(gain);
            Source.panStereo=pan;
            if (filter) filter.cutoffFrequency=cutoff;
        }

        public float Release()
        {
            if (!Source.isPlaying) return 0;
            float volume=Dry*Mathf.Exp(-FilmTime.Step*55);
            if (volume<.001f) { Source.Stop(); return 0; }
            Level(volume);
            return volume;
        }
    }
}
