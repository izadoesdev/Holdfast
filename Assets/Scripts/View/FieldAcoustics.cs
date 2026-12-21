using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // The orthographic lens is tens of metres behind the field. Listen at
    // head height at its focus, with a wider stereo centre as it pulls back.
    // Build the nearby finite surfaces once, for all the sounds in this frame.
    internal sealed class FieldAcoustics
    {
        internal struct Path
        {
            public float Gain, Pan, Cutoff;
            public float Transmission, Distance;
            public float Echo, Delay, EchoPan;
            public Vector2 Image;
        }

        struct Wall
        {
            public Vector2 Normal;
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
            public float Ground,Radius,Loss,Bounce,Distance;
            public int Stage,Fortification;
            public int MinX,MaxX,MinZ,MaxZ,End,RoomStart,RoomEnd;
        }
        // One bit per nearby building. Additional banks keep dense scenes uncapped.
        const int Bank=64;
        readonly List<ulong[]> tiles=new();
        int columns, rows, indexed, raySteps, listener;
        readonly Dictionary<Vector2Int,List<Portal>> portals=new();
        readonly List<Portal> nearby=new();
        readonly List<(Vector2 at,Vector2 normal,float half,float low,float high)> partitions=new();
        Wall[] walls=new Wall[64];
        const int Sectors=128;
        readonly List<(int wall,int slot)>[] directions=new List<(int,int)>[Sectors];
        bool indexedDirections;
        internal int TileCount => tiles[0].Length;
        internal int PanelCount => count;

        internal void ClearField()
        {
            map=null;
            weather=default;
            house=null;
            partitions.Clear();
            // A LAN viewer change can immediately repeat the survey. Keep only the empty lists.
            foreach (var cell in portals) cell.Value.Clear();
            nearby.Clear();
            indexed=count=surfaceRevision=raySteps=0;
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
                var p=new Portal { Building=b,OpenPit=b.Model=="MGNest" };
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
            (p.Loss,p.Bounce)=(b.Plan?.wall ?? b.Model) switch
            {
                "Farm" or "plaster" or "cream" => (.62f,.19f),
                "Mill" or "timber" or "log" => (.46f,.11f),
                "Barn" or "brick" => (.69f,.21f),
                "Hangar" or "cargo" => (.53f,.25f),
                _ => (.74f,.12f)
            };
            p.RoomStart=partitions.Count;
            if (b.TwoStorey) Rooms(b,p.X,p.Z,p.Ground);
            p.RoomEnd=partitions.Count;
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
        float height, widthSq, detail, ceiling;
        public Vector2 Focus { get; private set; }
        public float Span { get; private set; }
        public bool Silent { get; private set; }=true;
        internal bool Detailed => !Silent && detail>0;
        public bool Cut { get; private set; }
        public bool PathsChanged { get; private set; }
        public bool Holding(Battlefield field,float phase,int tick) =>
            map==field && !Silent && weather.tick==tick && weather.phase==phase;

        public void Listen(Battlefield field,Vector2 focus,Vector2 across,float span,bool quiet,List<Site> sites=null,
            int viewer=1,(FieldEffects source,float phase,int tick) weather=default)
        {
            bool changed=map!=field || viewer!=listener;
            if (changed) Reset(field,viewer);
            bool silent=quiet || span>=150;
            bool detailed=Detailed;
            Cut=changed || Silent && !silent || weather.phase<this.weather.phase || weather.tick<this.weather.tick ||
                (Focus-focus).sqrMagnitude>64 || span>Span*2 || Span>span*2;
            int previous=count;
            PathsChanged=Cut || !Focus.Equals(focus);
            this.weather=weather;
            Focus=focus;
            right=across;
            Span=span;
            widthSq=Mathf.Max(2.25f,span*span*.13f);
            Silent=silent;
            detail=Mathf.InverseLerp(92,32,span);
            count=0;
            house=null;
            if (!Detailed) { PathsChanged|=previous>0; return; }
            // Trace samples the ground between source and listener as well as the walls.
            PathsChanged|=!detailed || surfaceRevision!=field.SurfaceRevision;
            surfaceRevision=field.SurfaceRevision;
            height=map.Elevation(focus)+1.38f;

            // Only public shells and completed friendly works contribute. Never
            // use inspection cutaways, occupants or door reservations.
            if (indexed!=field.Structures.Count) Index();
            portals.TryGetValue(ListenerCell(focus),out var local);
            int active=0, candidates=local?.Count ?? 0;
            for (int n=0;n<candidates;n++)
            {
                var p=local[n];
                var b=p.Building;
                if (b.Collapsed) continue;
                float distance=(b.Center-focus).sqrMagnitude;
                if (distance>=Reach*Reach) continue;
                // Enclose upgrades a pit in place, without appending a new structure.
                if (p.OpenPit)
                {
                    if (b.Model!="Bunker") continue;
                    p.OpenPit=false;
                    Survey(p);
                }
                if (active==nearby.Count || nearby[active]!=p) PathsChanged=true;
                if (PathsChanged) p.Inside=b.Contains(focus);
                float ground=p.Ground;
                float deck=ground+b.Floor;
                if (p.Inside)
                {
                    height=deck+1.38f;
                    house=b;
                    ceiling=b.TwoStorey ? deck+Structure.Upstairs :
                        b.RoofRemains && b.Overhead>0 ? deck+b.Overhead : float.PositiveInfinity;
                }
                // A turn or zoom alone leaves the listener-relative panels in place.
                int stage=b.Stage;
                if (!PathsChanged && p.Stage==stage && p.Fortification==b.Fortification)
                {
                    Debug.Assert(p.End>count && p.End<=previous);
                    count=p.End;
                    ++active;
                    continue;
                }
                p.Stage=stage;
                p.Fortification=b.Fortification;
                p.Distance=Mathf.Sqrt(distance);
                float fade=Mathf.InverseLerp(Reach,Reach-4,p.Distance);
                float solid=(1-.16f*p.Stage+.06f*p.Fortification)*fade;
                Shell(b.Center,p.X,p.Z,b.Half,ground-1.1f,ground+b.WallHeight,p.Loss*solid,p.Bounce*solid,b.DoorHalfWidth,deck+b.DoorHeight);
                if (b.TwoStorey && distance<14*14)
                {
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
                    if (site.Side==viewer && !site.Lost && site.Host==null && (site.Position-focus).sqrMagnitude<36*36)
                        Yard(site);
                }
            foreach (var line in field.Defences)
            {
                if (line.side!=0 && line.side!=viewer || line.type!=Works.Sandbags) continue;
                var near=Battlefield.NearestOnLine(focus,line.a,line.b);
                if ((near-focus).sqrMagnitude>24*24) continue;
                var axis=line.b-line.a;
                float ground=field.Natural(near);
                Panel((line.a+line.b)*.5f,Vector2.Perpendicular(axis.normalized),axis.magnitude*.5f,ground-.1f,ground+1.15f,.34f,0);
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
            float floor=map.Natural(site.Position), scale=site.Plan.Scale;
            void Box(float u,float v,float w,float d,bool tent=false)
            {
                Shell(site.Position+(x*u+z*v)*scale,x,z,new Vector2(w,d)*(.5f*scale),floor-.1f,floor+(tent ? 3.3f : 2.5f),
                    tent ? .26f : .55f,tent ? .036f : .23f,tent ? .75f*scale : 0,floor+2);
            }
            switch (site.Type)
            {
                case Works.ForwardBase: Box(-.601f,.461f,5.351f,6.614f,true); Box(4.117f,1.419f,2.447f,5.266f); break;
                case Works.Clinic: Box(-.71f,.329f,5.544f,5.533f,true); break;
                case Works.Depot: Box(-3.491f,1.077f,2.392f,5.073f); Box(-.845f,1.077f,2.392f,5.073f); break;
                case Works.Relay: Box(-1.374f,.239f,2.423f,3.526f); break;
                case Works.Bunkhouse: Box(0,0,8.39f,5.48f); break;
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

        internal struct WheelContact
        {
            public Path Sound;
            public float Soft, Spray, SprayPan;

            // Damp grit settles with the dust. Water in the ruts keeps
            // hissing under a tyre after the rain itself has moved on.
            internal void Ground(FoleyTone tone,Color surface,float water,float weight,float pan)
            {
                bool gravel=tone==FoleyTone.Grit;
                float damp=1-FieldEffects.LooseDust(surface);
                Soft+=weight*(gravel ? damp : 1);
                // A wet film hisses gently even between hollows. The louder
                // bursts follow the same pool depths as the visible spray.
                float spray=weight*(gravel ? 1 : .35f)*(.24f*damp+.76f*water);
                if (spray<=0) return;
                Spray+=spray;
                SprayPan=Mathf.Lerp(SprayPan,pan,spray/Spray);
            }
        }

        // A tyre can be behind a low wall while the engine is clear. Trace
        // the rolling bed once, but sample both sides of each axle so the
        // near verge and the far end of a crossing come in progressively.
        internal WheelContact Wheels(in Motion pose,in AxleLayout axles,float detail)
        {
            var contact=new WheelContact
            {
                Sound=Trace(pose.Position.World(map.Natural(pose.Position)+.18f),true)
            };
            contact.Sound.Echo*=detail;
            float weight=detail*.25f;
            var side=Vector2.Perpendicular(pose.Facing)*axles.HalfTrack;
            var rear=pose.Position-pose.Facing*axles.Rear;
            var front=rear+pose.Facing*axles.Wheelbase;
            Sample(front-side);
            Sample(front+side);
            Sample(rear-side);
            Sample(rear+side);
            return contact;

            void Sample(Vector2 at)
            {
                var tone=FieldView.Tread(map,at,false);
                switch (tone)
                {
                    case FoleyTone.Grit:
                    case FoleyTone.Turf:
                        var surface=weather.source?.ContactWeather(at,weather.phase) ?? Color.clear;
                        float water=weather.source?.RoadWater(at,surface) ?? 0;
                        contact.Ground(tone,surface,water,weight,Pan(at));
                        break;
                    default: contact.Soft+=weight; break;
                }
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
            if (detail<=0) return path;
            Trace(at,source.y,reflect,ref path);
            return path;
        }

        internal void Retrace(Vector2 at,float elevation,ref Path path) => Trace(at,elevation,false,ref path,true);

        void Trace(Vector2 at,float elevation,bool reflect,ref Path path,bool moving=false)
        {
            var d=at-Focus;
            float dy=elevation-height, distance=Mathf.Sqrt(d.sqrMagnitude+dy*dy);
            float through=1;
            if (house!=null && elevation>ceiling-.35f)
            {
                var local=house.ToLocal(at);
                float inset=Mathf.Min(house.Half.x-Mathf.Abs(local.x),house.Half.y-Mathf.Abs(local.y));
                through-=.48f*Mathf.Clamp01(inset/.35f)*Mathf.InverseLerp(ceiling-.35f,ceiling+.35f,elevation);
            }
            if (distance>2)
            {
                var mid=Focus+d*.5f;
                float cut=map.CutWeight(mid);
                bool hard=cut>Battlefield.TrenchBank || map.OnRoad(mid) || house!=null && house.Contains(mid);
                through*=1-(hard ? .025f : .13f)*Mathf.InverseLerp(2,20,distance);
                // Reuse the midpoint cut for the same three terrain probes. Only one bank loss applies.
                if (map.Natural(mid)+Battlefield.Deformation(cut)>height+.5f*dy+.12f ||
                    map.Elevation(Focus+d*.25f)>height+.25f*dy+.12f ||
                    map.Elevation(Focus+d*.75f)>height+.75f*dy+.12f) through*=.6f;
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
                if (!crossing && (!reflect || w.Return<=path.Echo || a*b<=.01f)) continue;
                // Mirror the source across the wall. A return is real only
                // if the specular point is on the panel, outside its opening.
                float t=a/(crossing ? a-b : a+b);
                float y=height+t*dy;
                if (y<w.Bottom || y>w.Top) continue;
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
                float edge=Mathf.Min(w.Half-along,w.Top-y);
                if (w.Door>0) edge=Mathf.Min(edge,Mathf.Max(along-w.Door,y-w.Lintel));
                float coverage=Mathf.Clamp01(edge*7);
                if (crossing) { through*=1-w.Loss*coverage; continue; }
                float extra=Mathf.Sqrt(distance*distance+4*a*b)-distance;
                if (extra<.7f || extra>22) continue;
                float strength=w.Return*coverage/(1+.13f*extra);
                if (strength<=path.Echo) continue;
                path.Echo=strength;
                path.Delay=extra/343;
                path.Image=at+w.Normal*(2*b);
            }
            path.Transmission=through;
            path.Distance=distance;
            ApplyZoom(ref path);
            if (reflect)
            {
                path.Echo*=detail;
                if (path.Echo>0) path.EchoPan=Pan(path.Image);
            }
        }

        internal void ApplyZoom(ref Path path)
        {
            path.Gain=Mathf.Lerp(1,path.Transmission,detail);
            path.Cutoff=Mathf.Max(540,22000*path.Gain*path.Gain/(1+.035f*path.Distance*detail));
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

        public FieldVoice(GameObject parent,string name)
        {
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
                float dt=Time.unscaledDeltaTime;
                float blend=mixedBlend ?? Blend(dt);
                if (!mixedBlend.HasValue) gain=Mathf.Lerp(Source.volume,gain,blend);
                pan=Mathf.Lerp(Source.panStereo,pan,blend);
                if (filter) cutoff=FieldAcoustics.SmoothCutoff(filter.cutoffFrequency,cutoff,dt);
            }
            Source.volume=gain;
            Source.panStereo=pan;
            if (filter) filter.cutoffFrequency=cutoff;
        }

        public float Release()
        {
            if (!Source.isPlaying) return 0;
            float volume=Source.volume*Mathf.Exp(-Time.unscaledDeltaTime*55);
            if (volume<.001f) { Source.Stop(); return 0; }
            Source.volume=volume;
            return volume;
        }
    }
}
