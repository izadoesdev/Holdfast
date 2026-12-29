using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal static class Landing
    {
        // Czech CAA 1034-24-401 p.7, Mi-17 length with rotors turning, in metres.
        // ICAO Doc 9261 II §§3.2–3.3: 0.83D surface, 1.5D approach area, 0.25D clear on each side.
        internal const float PadRadius=Laws.Mi8Length;
        internal const float PadWidth=.83f*PadRadius;
        // How deep the mat and its bed lie in ground that is level already.
        internal const float PadBed=.052f;
        internal const float ApproachRadius=.75f*PadRadius;
        internal const string Occupied="Landing area occupied";
        // Leave one wheel clearance outside the protected circle for the route mask.
        internal static float BayOffset => PadRadius+2+Blueprint.PadBay.Width*.5f;
        internal static float Reach => BayOffset+Blueprint.PadBay.Radius;
        internal static Vector2 Bay(Vector2 at,float yaw) => Footprint.ToWorld(Vector2.right*BayOffset,at,yaw);
        internal static bool InBay(Vector2 point,Vector2 at,float yaw,float padding)
        {
            var local=Footprint.ToLocal(point,at,yaw);
            return Mathf.Abs(local.x-BayOffset)<=Blueprint.PadBay.Width*.5f+padding &&
                Mathf.Abs(local.y)<=Blueprint.PadBay.Depth*.5f+padding;
        }

        // EASA AMC1 SPA.HEMS.125(b)(4): daytime site diameter 2D, clear of obstacles. US Army FM 3-21.38 §4-13: ground slope
        // up to 7° without caution. It counts where the machine stands, under the hull and its rotor.
        internal static readonly float FieldGrade=BattleMath.Tan(7*Mathf.Deg2Rad);

        internal static bool OnMat(Vector2 point,Vector2 at,float yaw)
        {
            var local=Footprint.ToLocal(point,at,yaw);
            return Mathf.Max(Mathf.Abs(local.x),Mathf.Abs(local.y))<=PadWidth*.5f;
        }

        internal static Site NearestPad(Force f,Vector2 point,System.Predicate<Site> suits=null)
        {
            Site best=null;
            foreach (var site in f.Sites)
                if (site.Plan.Pad && Skirmish.ServiceOpen(site) &&
                    (best==null || (point-site.Position).sqrMagnitude<(point-best.Position).sqrMagnitude) &&
                    suits?.Invoke(site)!=false) best=site;
            return best;
        }

        internal static bool Serves(Force f,Site pad) =>
            pad?.Plan.Pad==true && pad.Side==f.Side && f.Sites.Contains(pad) && Skirmish.ServiceOpen(pad);

        internal static Site PadAt(Force f,Vector2 point) =>
            NearestPad(f,point) is Site pad && pad.Position==point ? pad : null;

        internal static bool Touches(Vector2 local,Vector2 half,float radius)
        {
            var gap=local-Vector2.Max(-half,Vector2.Min(local,half));
            return gap.sqrMagnitude<=radius*radius;
        }

        internal static bool Hull(Vector2 at,Vector2 point,Vector2 axis,Vector2 half,float clearance)
        {
            if (axis==default) axis=Vector2.right;
            var delta=at-point;
            return Touches(new Vector2(Vector2.Dot(delta,axis),Vector2.Dot(delta,Vector2.Perpendicular(axis))),half,clearance);
        }
    }

    public sealed partial class Skirmish
    {
        internal sealed partial class Aviation
        {
            internal string PadError(Force f,Vector2 at,bool finishing,float yaw)
            {
                if (!finishing)
                    foreach (var job in f.Works)
                    {
                        float gap=job.Plan.Pad ? Vector2.Distance(at,job.Start)-Landing.PadRadius :
                            job.Away(at)-(job.Line ? job.Plan.Width*.5f : 0);
                        if (gap<=Landing.PadRadius) return "Blocked by planned work";
                    }
                var bay=Landing.Bay(at,yaw);
                if (!Map.Size.Inside(bay,Blueprint.PadBay.Radius+1)) return "No room for the service bay";
                return battle.PlotError(f,Blueprint.PadBay,bay,yaw,true,finishing,null) ??
                    LandingError(f,at,Landing.PadRadius,preview:!finishing,yaw:yaw);
            }

            // For this aircraft on a field or a pad, for a new one on a pad, or for a pad still to be built.
            internal string LandingError(Force f,Vector2 at,float diameter,Section aircraft=null,Site pad=null,bool preview=false,float yaw=0)
            {
                bool building=aircraft==null && pad==null;
                bool prepared=building || pad!=null;
                float radius=prepared ? Landing.PadRadius : diameter;
                if (!Map.Size.Inside(at,radius)) return "Too close to the edge";
                yaw=pad?.Yaw ?? yaw;
                if (!float.IsFinite(yaw)) return "Turn the helipad another way";
                if (pad!=null && (pad.Position!=at || !Landing.Serves(f,pad))) return "This helipad is gone";
                if (battle.DeliveryLane(at,radius)) return "This would block the supply road";
                foreach (var side in battle.sides)
                foreach (var site in side.Sites)
                {
                    if (site==pad || site.TakenDown || site.Host?.Cleared==true || preview && !site.SeenBy(f.Side)) continue;
                    if (site.Plan.Pad ? DistanceSquared(at,site.Position)<=(radius+Landing.PadRadius)*(radius+Landing.PadRadius) ||
                        Landing.Touches(Footprint.ToLocal(at,Landing.Bay(site.Position,site.Yaw),site.Yaw),
                            new Vector2(Blueprint.PadBay.Width,Blueprint.PadBay.Depth)*.5f,radius) :
                        Landing.Touches(Footprint.ToLocal(at,site.Position,site.Yaw),new Vector2(site.Plan.Width,site.Plan.Depth)*.5f,radius))
                        return "This would block the landing area";
                }
                foreach (var item in battle.Deployed.All)
                    if ((!preview || item.Side==f.Side) && DistanceSquared(at,item.Nearest(at))<=radius*radius)
                        return "Blocked by equipment";
                // The crew and supply truck work beside the pad. Keep their hulls outside the touchdown disc.
                // On a field its own people wait at the edge of the disc, and the crew sees them.
                float friendly=(pad==null ? diameter : Mathf.Max(Landing.PadWidth,diameter))*.5f;
                float fill=prepared ? Steepness(Blueprint.Of(Works.Helipad)) : 0;
                return Map.LandingGround(at,radius,yaw,fill,preview ? f.Side : 0) ??
                    (LandingOccupied(f,at,radius,friendly,aircraft,preview,building) ? Landing.Occupied : null);
            }

            // A work crew and its vehicles can move aside. A parked aircraft or wreck cannot.
            static bool BlocksLanding(Profile stats,bool building,bool airborne,bool wreck=false) =>
                !airborne && (!building || stats.Helicopter || wreck);

            bool HullOnLanding(Person p,Vector2 at,float clearance,bool building) =>
                p.HullPresent && !p.Team.Isolated && BlocksLanding(p.Team.Stats,building,p.Airborne,!p.Mobile) &&
                Landing.Hull(at,p.Position,p.Facing,p.Driver?.Half ?? Routes.WreckSize(p.Team),clearance);

            // A friendly pilot can land between the last radio fix and payment.
            internal bool ParkedAircraft(Force f,Vector2 at)
            {
                foreach (var team in battle.Allies(f.Side))
                    if (team.Stats.Helicopter && HullOnLanding(team.Leader,at,Landing.PadRadius,building:true)) return true;
                return false;
            }

            bool LandingOccupied(Force f,Vector2 at,float radius,float friendly,Section aircraft,bool preview,bool building)
            {
                bool PersonAt(Vector2 p,float clearance) =>
                    DistanceSquared(at,p)<=(clearance+RoadUser.Shoulder)*(clearance+RoadUser.Shoulder);
                bool Occupies(Profile stats,VehicleSpec vehicle,Vector2 point,Vector2 facing,float clearance,bool airborne,bool wreck=false)
                {
                    if (!BlocksLanding(stats,building,airborne,wreck)) return false;
                    if (stats.Human) return PersonAt(point,clearance);
                    var half=stats.Helicopter ? new Vector2(vehicle.Airframe.Length*.5f,vehicle.HalfTrack) : Routes.WreckSize(stats);
                    return Landing.Hull(at,point,facing,half,clearance);
                }

                if (preview)
                {
                    if (battle.Picture(f.Side) is { } picture)
                        foreach (var wreck in picture.Wrecks)
                            if (Occupies(wreck.Stats,wreck.Vehicle,wreck.Motion.Position,wreck.Motion.Facing,radius,
                                wreck.Motion.FlightHeight>0,wreck:true)) return true;
                    var desk=battle.Desk(f.Side);
                    foreach (var group in desk.Units)
                    {
                        if (group.Id==aircraft?.Id || group.Safe || group.Party>=0) continue;
                        foreach (ref readonly var p in group.Reports)
                            if (p.OnField && p.Building<0 && Occupies(group.Stats,group.Vehicle,p.Position,p.Facing,
                                group.Stats.Helicopter ? radius : friendly,p.FlightHeight>0)) return true;
                    }
                    foreach (var seen in desk.Contacts.Values)
                        if (desk.IsContact(seen,Ticks) && Occupies(seen.Stats,seen.Vehicle,seen.Position,seen.Facing,radius,seen.Airborne)) return true;
                    return false;
                }
                foreach (var p in battle.people)
                {
                    if (p.Team==aircraft) continue;
                    float clearance=!battle.Hostile(p.Team.Side,f.Side) && p.Mobile && p.Flight==null ? friendly : radius;
                    if (p.Team.Stats.Human)
                    {
                        if (!building && !p.Team.Safe && !p.Team.Isolated && !p.Aboard && !p.Recovered && !p.Inside &&
                            p.Health!=Condition.Dead && p.Duty!=Duty.Evacuated && PersonAt(p.Position,clearance)) return true;
                    }
                    else if (HullOnLanding(p,at,clearance,building)) return true;
                }
                if (!building)
                    foreach (var point in Map.Routes.Landings)
                        if (PersonAt(point,radius)) return true;
                return false;
            }
        }
    }

    public sealed partial class Battlefield
    {
        bool ClearableTree(in Scenery shape)
        {
            if (shape.Material!=CoverMaterial.Timber) return false;
            var trees=growth[SightBlock((int)shape.Center.x,(int)shape.Center.y)];
            if (trees!=null)
                foreach (var (prop,_) in trees)
                    if (prop.Point==shape.Center && Tree(prop.model)) return true;
            return false;
        }

        // Hedges and rails have a run on the ground but no solid sight mesh.
        Vector2? FieldGrowth(Vector2 at,float radius)
        {
            float range=radius+GrowthCell;
            for (int z=ShotRow(at.y-range);z<=ShotRow(at.y+range);z++)
            for (int x=ShotColumn(at.x-range);x<=ShotColumn(at.x+range);x++)
            {
                var list=growth[z*GrowthColumns+x];
                if (list==null) continue;
                foreach (var (prop,flat) in list)
                {
                    if (flat || prop.model!="SplitRail" && !Shrub(prop.model)) continue;
                    var (center,half)=Run(prop);
                    if (DistanceToLine(at,center-half,center+half)<=radius) return NearestOnLine(at,center-half,center+half);
                }
            }
            return null;
        }

        // What no aircraft lands on in this square metre.
        string Unfit(int x,int z,bool prepared,bool slab)
        {
            const string blocked="This would block the landing area";
            var cell=ReadSight(x,z);
            if ((prepared ? cell.Silhouette : cell.Obstacle)>float.NegativeInfinity) return blocked;
            if (cell.Walls!=null)
                foreach (var wall in cell.Walls)
                {
                    if (wall.building>=0 || wall.bank!=null) return blocked;
                    if (wall.bag>=0) continue;
                    var shape=scenery[~wall.bag];
                    if (shape.Site==null && !(prepared && ClearableTree(shape))) return blocked;
                }
            int i=z*Stride+x;
            float low=Mathf.Min(Mathf.Min(surface[i],surface[i+1]),Mathf.Min(surface[i+Stride],surface[i+Stride+1]));
            if (low<(Layout.river==null ? 0 : WaterLevel)) return "Choose dry ground";
            var p=new Vector2(x+.5f,z+.5f);
            if (Routes.Crossing(p)!=null) return "This would block the bridge";
            if (slab && OnRoad(p)) return "On a road";
            if (Routes.InTrench(p)) return "A trench is in the way";
            return null;
        }

        // Which square metres an aircraft can land on, and how many metres it is along the row from each to the next one it can't,
        // or to the next one that is too steep. Everything that makes ground unfit is a sight edit, and the slope stays as surveyed.
        [LanLocal("Read from the ground")] bool[] fit;
        [LanLocal("Read from the ground")] byte[] room, level;
        // For each row of blocks the sight edit it was read at, and the last one that changed anything in it.
        [LanLocal("Read from the ground")] int[] roomRead, roomChanged;
        // The middles of all circles of a size with nothing in them that rules out a landing, block by block.
        [LanLocal("Read from the ground")] readonly List<(float radius,int[] read,int[][] middles)> fields=new();
        [LanLocal("One search")] readonly List<int> middles=new();

        void ReadRoom(int blockRow)
        {
            if (fit==null)
            {
                (fit,room,level)=(new bool[Width*Height],new byte[Width*Height],new byte[Width*Height]);
                (roomRead,roomChanged)=(new int[(Height+GrowthCell-1)/GrowthCell],new int[(Height+GrowthCell-1)/GrowthCell]);
            }
            int read=roomRead[blockRow], z0=blockRow*GrowthCell, z1=Mathf.Min(Height,z0+GrowthCell);
            if (read==sightRevision) return;
            bool changed=read==0;
            for (int block=0;block<GrowthColumns;block++)
            {
                if (read>0 && sightEdits[blockRow*GrowthColumns+block]<=read) continue;
                for (int z=z0;z<z1;z++)
                for (int x=block*GrowthCell;x<(block+1)*GrowthCell;x++)
                {
                    ref bool known=ref fit[z*Width+x];
                    bool now=Unfit(x,z,false,false)==null;
                    changed|=now!=known;
                    known=now;
                }
            }
            roomRead[blockRow]=sightRevision;
            if (!changed) return;
            roomChanged[blockRow]=sightRevision;
            for (int z=z0;z<z1;z++)
            {
                AlongRow(room,z,x=>fit[z*Width+x]);
                if (read==0) AlongRow(level,z,x=>FieldLevel(x,z));
            }
        }

        void AlongRow(byte[] distance,int z,System.Func<int,bool> good)
        {
            int row=z*Width, since=byte.MaxValue;
            for (int x=0;x<Width;x++) distance[row+x]=(byte)(since=good(x) ? Mathf.Min(since+1,byte.MaxValue) : 0);
            since=byte.MaxValue;
            for (int x=Width-1;x>=0;x--) distance[row+x]=(byte)(since=Mathf.Min(distance[row+x],since+1));
        }

        // Bed interpolates bilinearly. Its steepest gradient occurs at a corner.
        bool FieldLevel(int x,int z)
        {
            int i=z*Stride+x;
            float a=surface[i], b=surface[i+1], c=surface[i+Stride], d=surface[i+Stride+1];
            float dx=Mathf.Max(Mathf.Abs(b-a),Mathf.Abs(d-c)), dz=Mathf.Max(Mathf.Abs(c-a),Mathf.Abs(d-b));
            return dx*dx+dz*dz<=Landing.FieldGrade*Landing.FieldGrade;
        }

        int[] Middles(int field,int block)
        {
            var (radius,read,known)=fields[field];
            int reach=Mathf.CeilToInt(radius), x0=block%GrowthColumns*GrowthCell, z0=block/GrowthColumns*GrowthCell, newest=1;
            for (int row=Mathf.Max(0,z0-reach)/GrowthCell;row<=Mathf.Min(Height-1,z0+GrowthCell-1+reach)/GrowthCell;row++)
            {
                ReadRoom(row);
                newest=Mathf.Max(newest,roomChanged[row]);
            }
            if (read[block]>=newest) return known[block];
            read[block]=newest;
            middles.Clear();
            for (int z=Mathf.Max(reach,z0);z<Mathf.Min(Height-reach,z0+GrowthCell);z++)
            for (int x=Mathf.Max(reach,x0);x<Mathf.Min(Width-reach,x0+GrowthCell);x++)
                if (Clear(z*Width+x)) middles.Add(z*Width+x);
            return known[block]=middles.Count==0 ? System.Array.Empty<int>() : middles.ToArray();

            bool Clear(int middle)
            {
                for (int down=0;down<reach;down++)
                for (int way=-1;way<=1;way+=2)
                {
                    int cell=middle+way*down*Width, side=room[cell], steep=level[cell];
                    if (side*side+down*down<radius*radius || steep*steep+down*down<=radius*radius*.25f) return false;
                }
                return true;
            }
        }

        // The places between these distances where nothing in the circle rules out a field landing, a metre apart, the nearest first.
        internal void FieldPlaces(Vector2 near,float within,float far,float radius,List<(float squared,Vector2 at)> places)
        {
            places.Clear();
            int field=fields.FindIndex(f=>f.radius==radius);
            if (field<0)
            {
                field=fields.Count;
                fields.Add((radius,new int[sightEdits.Length],new int[sightEdits.Length][]));
            }
            int x1=Mathf.Min(Width-1,(int)(near.x+far))/GrowthCell, z1=Mathf.Min(Height-1,(int)(near.y+far))/GrowthCell;
            for (int row=Mathf.Max(0,(int)(near.y-far))/GrowthCell;row<=z1;row++)
            for (int column=Mathf.Max(0,(int)(near.x-far))/GrowthCell;column<=x1;column++)
            {
                var middle=new Vector2(column+.5f,row+.5f)*GrowthCell;
                float away=Vector2.Distance(near,middle);
                if (away-GrowthCell>far || away+GrowthCell<within) continue;
                foreach (int cell in Middles(field,row*GrowthColumns+column))
                {
                    var at=new Vector2(cell%Width+.5f,cell/Width+.5f);
                    float squared=(at-near).sqrMagnitude;
                    if (squared>within*within && squared<=far*far) places.Add((squared,at));
                }
            }
            places.Sort(static (a,b)=>(a.squared,a.at.x,a.at.y).CompareTo((b.squared,b.at.x,b.at.y)));
        }

        internal string LandingGround(Vector2 at,float radius,float yaw,float fill,int viewer) => LandingGround(at,radius,yaw,fill,viewer,out _);

        // With it what stands in the way, and how near to it every other circle of that size is blocked too.
        internal string LandingGround(Vector2 at,float radius,float yaw,float fill,int viewer,out (Vector2 at,float reach)? stands)
        {
            stands=null;
            const string blocked="This would block the landing area";
            foreach (var line in Defences)
                if (DistanceToLine(at,line.a,line.b)<=radius+Blueprint.Of(line.type).Width*.5f)
                {
                    stands=(NearestOnLine(at,line.a,line.b),radius);
                    return blocked;
                }
            foreach (var hole in KnownCraters(viewer).Holes)
                if ((at-hole.At).sqrMagnitude<=(radius+hole.Radius)*(radius+hole.Radius))
                {
                    stands=(hole.At,radius+hole.Radius);
                    return "Crater in landing area";
                }

            bool prepared=fill>0;
            if (!prepared && FieldGrowth(at,radius) is Vector2 bush)
            {
                stands=(bush,radius);
                return blocked;
            }
            float deck=prepared ? PadHeight(Blueprint.Of(Works.Helipad),at,yaw) : 0;
            var right=Footprint.ToWorld(Vector2.right,Vector2.zero,yaw);
            var forward=Vector2.Perpendicular(right);
            float half=Landing.PadWidth*.5f+.5f*(Mathf.Abs(right.x)+Mathf.Abs(right.y));
            if (!prepared)
                for (int row=Mathf.Max(0,(int)(at.y-radius))/GrowthCell;row<=Mathf.Min(Height-1,(int)(at.y+radius))/GrowthCell;row++) ReadRoom(row);
            for (int z=(int)(at.y-radius);z<=at.y+radius;z++)
            for (int x=(int)(at.x-radius);x<=at.x+radius;x++)
            {
                var p=new Vector2(x+.5f,z+.5f);
                var delta=p-at;
                if (!Landing.Touches(delta,Vector2.one*.5f,radius)) continue;
                stands=(p,radius);
                bool slab=prepared && Mathf.Abs(Vector2.Dot(delta,right))<=half && Mathf.Abs(Vector2.Dot(delta,forward))<=half;
                if ((prepared || !fit[z*Width+x]) && Unfit(x,z,prepared,slab) is string unfit) return unfit;
                // Road users keep a margin around buildings. Only the slab needs that traffic clearance.
                // The outer circle tests the actual sites, walls, obstructions and terrain on both paths.
                if (viewer==0 && (prepared ? slab && !Routes.Buildable(p) : !Routes.FreeInside(p,Travel.Foot))) return blocked;

                int i=z*Stride+x;
                float a=surface[i], b=surface[i+1], c=surface[i+Stride], d=surface[i+Stride+1];
                if (prepared)
                {
                    float low=Mathf.Min(Mathf.Min(a,b),Mathf.Min(c,d));
                    // The slab is levelled to PadHeight. Beyond it, guard the 2% approach and 4% rising safety area.
                    if (slab)
                    {
                        if (deck-low>fill) return "Too steep";
                        continue;
                    }
                    float high=Mathf.Max(Mathf.Max(a,b),Mathf.Max(c,d));
                    if (high<=deck) continue;
                    float distance=delta.magnitude;
                    float rise=.02f*Mathf.Min(distance,Landing.ApproachRadius)+.04f*Mathf.Max(0,distance-Landing.ApproachRadius);
                    if (high>deck+rise) return "Too steep";
                }
                else if (delta.sqrMagnitude<=radius*radius*.25f)
                {
                    if (FieldLevel(x,z)) continue;
                    stands=(p,radius*.5f);
                    return "Too steep";
                }
            }
            stands=null;
            return null;
        }
    }
}
