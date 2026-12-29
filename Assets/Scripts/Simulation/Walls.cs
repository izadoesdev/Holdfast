using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One straight stretch of a solid wall. Its top and foot follow the ground between its two ends.
    internal readonly struct WallBox
    {
        internal readonly Vector2 At, Axis;
        internal readonly float Half, Ground, Grade, Width, Height;
        internal bool Standing => Height>0;
        internal float Top => Ground+Height+Mathf.Abs(Grade)*Half;
        internal Vector2 A => At-Axis*Half;
        internal Vector2 B => At+Axis*Half;

        internal WallBox(Vector2 at,Vector2 axis,float half,float ground,float grade,float width,float height) =>
            (At,Axis,Half,Ground,Grade,Width,Height)=(at,axis,half,ground,grade,width,height);
    }

    public sealed partial class Battlefield
    {
        // Filled earth cells take the strain of a shell that scatters a sandbag wall.
        internal static bool Solid(Works type) => type is Works.Sandbags or Works.Barrier;
        internal static float WallHeight(Works type) => type==Works.Barrier ? 1.22f : BagHeight;
        internal static float WallHalfWidth(Works type) => type==Works.Barrier ? .53f : BagHalfWidth;
        // Anyone standing this close to the centre line, on either side, is behind the wall.
        internal static float WallCoverReach(Works type) => Solid(type) ? WallReachFromFace+WallHalfWidth(type) : 0;
        const float WallReachFromFace=1.122f;
        // A route keeps a body clear of a bag wall. Two lines do the same for a thicker one.
        static float WallLane(Works type) => WallHalfWidth(type)-BagHalfWidth;

        // Adjust spacing to fit a whole number of pieces without stretching them.
        internal const float BarrierCell=1.06f;
        internal static float SegmentLength(Works type) => type switch
        {
            Works.Barrier => BarrierCell, Works.Wire => 3.8f, _ => 2
        };
        internal static int SegmentCount(Works type,float length) => Mathf.Max(1,Mathf.RoundToInt(length/SegmentLength(type)));

        // Where the three beams of a hedgehog cross above the ground.
        internal const float HedgehogHub=.679f, HedgehogReach=.6f;
        // The view and shots share the pose limited by the ground slope.
        internal (Vector3 at,Quaternion turn) Hedgehog(Vector2 at,Vector2 along)
        {
            const float foot=HedgehogReach;
            float height=RootHeight(at);
            var across=Vector2.Perpendicular(along);
            var forward=along.World(RootHeight(at+along*foot)-RootHeight(at-along*foot));
            forward.y/=2*foot;
            var right=across.World(RootHeight(at+across*foot)-RootHeight(at-across*foot));
            right.y/=2*foot;
            var up=Vector3.Cross(forward,right);
            if (up.y<0) up=-up;
            // Crews drop them by hand. No two in a row point the same way.
            uint seed=(uint)(Mathf.RoundToInt(at.x*8)*73856093 ^ Mathf.RoundToInt(at.y*8)*19349663);
            seed^=seed>>13;
            seed*=0x5bd1e995;
            float yaw=(seed>>8&0xFFFF)*(120f/65536);
            return (at.World(height),BattleMath.LookRotation(forward,up)*BattleMath.Yaw(yaw));
        }

        public void Fence(Works type, Vector2 a, Vector2 b, int side = 1)
        {
            Defences.Add((type, a, b, side));
            BlockLine(type,a,b);
        }

        internal List<int> RemovedDefences => walls.RemovedDefences;
        internal List<(Works type,Vector2 a,Vector2 b,Vector2 push)> Spills => walls.Spills;
        internal int ClearedSpills => walls.ClearedSpills;

        sealed class WallLines
        {
            // Finished walls, wire and tank traps, for the view and the chart.
            internal readonly List<(Works type, Vector2 a, Vector2 b, int side)> Defences=new();
            // A breached stretch keeps its index: sight cells refer to it.
            [LanLocal("Derived wall geometry")] internal readonly List<WallBox> Sandbags=new();
            [LanLocal("Wall spatial index")] internal readonly List<(int first,int end,Vector2 low,Vector2 high)> BagRuns=new();
            // Views can be several ticks behind, or be created after the breach.
            [LanLocal("View updates")] internal readonly List<int> RemovedDefences=new();

            // What lies in a gap torn through sandbags or an earth barrier until something is built over it.
            [LanLocal("Debris for the view")] internal readonly List<(Works type,Vector2 a,Vector2 b,Vector2 push)> Spills=new();
            [field: LanLocal("View revision")] internal int ClearedSpills { get; private set; }

            internal void ClearSpills(Assignment job,float reach)
            {
                ClearedSpills+=Spills.RemoveAll(gap=>
                {
                    for (int n=0;n<=4;n++)
                        if (job.Away(Vector2.Lerp(gap.a,gap.b,n*.25f))<=reach+1.2f) return true;
                    return false;
                });
            }

            // Keep surviving pieces at their original positions on either side of the gap.
            internal (Vector2,Vector2) Breach(Battlefield map,int index,float along,float reach,Vector2 push=default)
            {
                var (type,a,b,side)=Defences[index];
                map.BlockLine(type,a,b,remove:true);
                RemovedDefences.Add(index);
                Defences.RemoveAt(index);
                float length=(b-a).magnitude;
                if (length<.001f) return (a,b);
                int count=type==Works.Sandbags ? Mathf.Max(1,Mathf.RoundToInt(length*2)) : SegmentCount(type,length);
                float step=length/count, stub=type==Works.Sandbags ? .75f : 0;
                float first=Mathf.Floor((along-reach)/step+.001f)*step, last=Mathf.Ceil((along+reach)/step-.001f)*step;
                var (low,high)=(first>stub ? first : 0,last<length-Mathf.Max(stub,.001f) ? last : length);
                var start=Vector2.Lerp(a,b,low/length);
                var end=Vector2.Lerp(a,b,high/length);
                if (type is Works.Sandbags or Works.Barrier && push!=default)
                {
                    var across=Vector2.Perpendicular(b-a).normalized;
                    Spills.Add((type,start,end,Vector2.Dot(across,push)<0 ? -across : across));
                }
                if (low>0) map.Fence(type,a,start,side);
                if (high<length) map.Fence(type,end,b,side);
                return (start,end);
            }

            internal void State(ref Skirmish.LanHash h)
            {
                h.Add(Defences.Count);
                foreach (var line in Defences)
                {
                    h.Add((int)line.type); h.Add(line.side); h.Add(line.a); h.Add(line.b);
                }
            }
        }

        // A heavy vehicle pushes through a sandbag wall. Its track lies half a width either side of the point.
        internal void FlattenWall(int index,Vector2 at,float half,Vector2 travel)
        {
            var line=Defences[index];
            Debug.Assert(line.type==Works.Sandbags,"only sandbags give way to a vehicle");
            Breach(index,(NearestOnLine(at,line.a,line.b)-line.a).magnitude,half,travel);
        }

        internal void ClearDefence(int index,Vector2 point) =>
            Breach(index,(point-Defences[index].a).magnitude,Defences[index].type==Works.Wire ? 1.5f : 1.25f);

        void Breach(int index,float along,float reach,Vector2 push=default) => walls.Breach(this,index,along,reach,push);

        // A heavy shell opens a gap where it lands. Small bursts only spill sand.
        // An earth barrier needs a howitzer or a large missile on the cell itself.
        internal bool BreachWalls(Vector2 at,BlastCharge charge,Skirmish game=null)
        {
            float power=charge.Breach;
            if (power<.14f) return false;
            // Hollow blocks go as far as a sandbag wall does.
            bool any=BreachYards(at,power*7,game?.Ticks ?? 0);
            for (int i=Defences.Count-1;i>=0;i--)
            {
                var line=Defences[i];
                float reach=line.type switch
                {
                    Works.Sandbags => power*7, Works.Wire => power*8,
                    _ => power>=.2f ? line.type==Works.Barrier ? .55f : .9f : 0
                };
                if (reach==0) continue;
                var low=Vector2.Min(line.a,line.b);
                var high=Vector2.Max(line.a,line.b);
                if (at.x<low.x-reach || at.x>high.x+reach || at.y<low.y-reach || at.y>high.y+reach) continue;
                var nearest=NearestOnLine(at,line.a,line.b);
                float gap=(nearest-at).sqrMagnitude;
                if (gap>=reach*reach) continue;
                var (start,end)=walls.Breach(this,i,(nearest-line.a).magnitude,line.type is Works.Barrier or Works.TankTraps ? .1f : Mathf.Sqrt(reach*reach-gap),
                    gap>1e-6f ? nearest-at : Vector2.Perpendicular(line.b-line.a));
                if (game!=null && line.type!=Works.Sandbags)
                {
                    var kind=line.type switch { Works.Wire=>Skirmish.BrokenWork.Wire, Works.Barrier=>Skirmish.BrokenWork.Barrier,
                        _=>Skirmish.BrokenWork.TankTraps };
                    foreach (var (side,view) in game.pictures)
                        if (line.side!=0 && !game.Rules.Hostile(line.side,side) || game.Observed(side,nearest))
                            view.Breaks.Add((kind,start,end,game.Ticks));
                }
                any=true;
            }
            return any;
        }

        // Stamp the same fixed points on construction and removal, independent of step length.
        const float StripStep=.25f;
        void BlockWire(Vector2 a,Vector2 axis,float from,float to,float length,bool remove)
        {
            void Stamp(Vector2 p)
            {
                if (Size.Inside(p,.5f)) Routes.Block(p,.8f,Travel.Foot,remove);
            }
            for (int i=Mathf.CeilToInt(from/StripStep);i*StripStep<to;i++) Stamp(a+axis*(i*StripStep));
            if (to>=length) Stamp(a+axis*length);
        }

        internal void BlockLine(Works type,Vector2 a,Vector2 b,bool remove=false)
        {
            float length=(b-a).magnitude;
            BlockLine(type,a,b,0,length,length,remove);
        }

        // Close the part of a leg between two distances from its start.
        internal void BlockLine(Works type,Vector2 a,Vector2 b,float from,float to,float length,bool remove=false)
        {
            var axis=length<.001f ? Vector2.zero : (b-a)/length;
            if (type==Works.Wire) BlockWire(a,axis,from,to,length,remove);
            else
            {
                // One outline for as much of the leg as stands. The longer goes up before the shorter comes down.
                float width=type==Works.TankTraps ? HedgehogReach : WallHalfWidth(type);
                Routes.Stand(new(a,a+axis*to,width),remove);
                if (from>0) Routes.Stand(new(a,a+axis*from,width),true);
            }
            if (type==Works.TankTraps)
            {
                if (length<.001f) return;
                var steel=Architecture.Cover(Blueprint.Of(type).Model);
                int count=SegmentCount(type,length);
                for (int i=0;i<count;i++)
                {
                    var center=a+axis*((i+.5f)*length/count);
                    if (!Size.Inside(center)) continue;
                    var pose=Hedgehog(center,axis);
                    if (remove) RemoveCover(steel,pose.at.Ground());
                    else AddCover(new Scenery(steel,pose.at,pose.turn,Vector3.one,CoverMaterial.Metal));
                }
                return;
            }
            if (!Solid(type)) return;
            var start=a+axis*from;
            var end=to>=length ? b : a+axis*to;
            var offset=Vector2.Perpendicular(axis)*WallLane(type);
            if (remove)
            {
                Routes.OpenWall(start-offset,end-offset);
                if (offset!=Vector2.zero) Routes.OpenWall(start+offset,end+offset);
                RemoveWall(type,a,b);
                ShadeWall(start,end,WallCoverReach(type),true);
                return;
            }
            void Edge(Vector2 shift) => Routes.Wall(start+shift,end+shift,WallHeight(type),2*WallHalfWidth(type),CoverMaterial.Sandbag,extend:from>0);
            Edge(-offset);
            if (offset!=Vector2.zero) Edge(offset);
            if (to-from>=.001f)
            {
                int count=Mathf.Max(1,Mathf.RoundToInt((to-from)/2));
                float half=(to-from)/(2*count);
                for (int i=0;i<count;i++) AddWall(type,start+axis*((2*i+1)*half),axis,half,i>0);
                if (from<=0) CloseCorner(type,a,axis);
                if (to>=length) CloseCorner(type,b,axis);
            }
            ShadeWall(start,end,WallCoverReach(type),false);
        }

        void AddWall(Works type,Vector2 at,Vector2 axis,float half,bool joined)
        {
            int index=Sandbags.Count;
            float low=Natural(at-axis*half), high=Natural(at+axis*half);
            var wall=new WallBox(at,axis,half,(low+high)*.5f,(high-low)/(2*half),WallHalfWidth(type),WallHeight(type));
            Sandbags.Add(wall);
            WallSilhouette(index);
            // Include the full barrel clearance radius, rounded out for distant endpoints.
            var pad=Vector2.one*(half+BagMargin+.01f);
            var last=index>0 ? Sandbags[index-1] : default;
            joined|=last.Standing && (last.B-wall.A).sqrMagnitude<.0001f;
            if (index==0 || !joined || BagRuns.Count==0 || BagRuns[^1].end!=index || index-BagRuns[^1].first>=16)
                BagRuns.Add((index,index+1,at-pad,at+pad));
            else
            {
                var run=BagRuns[^1];
                BagRuns[^1]=(run.first,index+1,Vector2.Min(run.low,at-pad),Vector2.Max(run.high,at+pad));
            }
        }

        // Two stretches that meet at an angle leave the outside of the bend open. Fill it.
        void CloseCorner(Works type,Vector2 at,Vector2 axis)
        {
            foreach (var run in BagRuns)
            {
                if (!Overlap(run.low,run.high,at,at)) continue;
                for (int i=run.first;i<run.end;i++)
                {
                    var other=Sandbags[i];
                    if (!other.Standing || Mathf.Abs(Vector2.Dot(other.Axis,axis))>.985f ||
                        (NearestOnLine(at,other.A,other.B)-at).sqrMagnitude>.0025f) continue;
                    AddWall(type,at,axis,WallHalfWidth(type),false);
                    return;
                }
            }
        }

        // Boxes belong to the leg they stand on. A corner goes with either of its legs.
        void RemoveWall(Works type,Vector2 a,Vector2 b)
        {
            var axis=(b-a).normalized;
            float width=WallHalfWidth(type);
            for (int r=BagRuns.Count-1;r>=0;r--)
            {
                var run=BagRuns[r];
                if (!Overlap(run.low,run.high,Vector2.Min(a,b),Vector2.Max(a,b))) continue;
                bool standing=false;
                for (int i=run.first;i<run.end;i++)
                {
                    var box=Sandbags[i];
                    if (!box.Standing) continue;
                    if (box.Width!=width || Mathf.Abs(Vector2.Dot(box.Axis,axis))<.9999f ||
                        (NearestOnLine(box.At,a,b)-box.At).sqrMagnitude>.0025f) { standing=true; continue; }
                    WallSilhouette(i,remove:true);
                    Sandbags[i]=default;
                }
                if (!standing) BagRuns.RemoveAt(r);
            }
        }

        static (Vector2 low,Vector2 high) WallBounds(Vector2 at,Vector2 axis,float half,float width)
        {
            float dx=Mathf.Abs(axis.x),dz=Mathf.Abs(axis.y);
            var extent=new Vector2(dx*half+dz*width,dz*half+dx*width)+Vector2.one*.001f;
            return (at-extent,at+extent);
        }

        void WallSilhouette(int index,bool remove=false)
        {
            var box=Sandbags[index];
            var wall=remove ? null : new[]{(building:-1,top:box.Top+.001f,bag:index,bank:(TrenchBanks.Cut)null)};
            var (low,high)=WallBounds(box.At,box.Axis,box.Half,box.Width);
            for (int z=Mathf.Max(0,Mathf.FloorToInt(low.y));z<=high.y && z<Height;z++)
            for (int x=Mathf.Max(0,Mathf.FloorToInt(low.x));x<=high.x && x<Width;x++)
            {
                ref var cell=ref EditSight(z*Width+x);
                if (remove) cell.RefreshWall(null,false,index);
                else cell.AddWall(wall);
            }
        }

        // After a breach keep half-metre cells still sheltered by another stretch.
        void ShadeWall(Vector2 a,Vector2 b,float reach,bool remove)
        {
            int pad=Mathf.CeilToInt(reach*2)+1;
            int x0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.x,b.x)*2)-pad), x1=Mathf.Min(Width*2-1,Mathf.CeilToInt(Mathf.Max(a.x,b.x)*2)+pad);
            int z0=Mathf.Max(0,Mathf.FloorToInt(Mathf.Min(a.y,b.y)*2)-pad), z1=Mathf.Min(Height*2-1,Mathf.CeilToInt(Mathf.Max(a.y,b.y)*2)+pad);
            for (int z=z0;z<=z1;++z)
            for (int x=x0;x<=x1;++x)
            {
                if (remove && cover[z]?[x]!=true) continue;
                var p=new Vector2(x*.5f+.25f,z*.5f+.25f);
                if (DistanceToLine(p,a,b)>=reach) continue;
                if (remove) cover[z][x]=Walled(p,out _);
                else (cover[z]??=new bool[Width*2])[x]=true;
            }
        }

        internal bool Walled(Vector2 p,out float top,SurveyMask survey=null)
        {
            top=float.NegativeInfinity;
            foreach (var run in BagRuns)
            {
                if (!Overlap(run.low,run.high,p,p)) continue;
                for (int i=run.first;i<run.end;i++)
                {
                    var box=Sandbags[i];
                    float reach=box.Width+WallReachFromFace;
                    if (!box.Standing || survey?.Unpublished(i)==true) continue;
                    var foot=NearestOnLine(p,box.A,box.B);
                    if ((foot-p).sqrMagnitude<reach*reach)
                        top=Mathf.Max(top,box.Ground+box.Height+box.Grade*Vector2.Dot(foot-box.At,box.Axis));
                }
            }
            return !float.IsNegativeInfinity(top);
        }
    }
}
