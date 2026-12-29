using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class FieldView
    {
        // Use observed travel in both directions. The hips ride a continuous ramp while boots follow individual treads.
        internal readonly struct StepRun
        {
            // Art/interior.py gives eleven treads with a 25 mm overhang and a 24.5 mm raised cap.
            const float Length=2.8f, Run=Length/11, Rise=Structure.Upstairs/11, Overhang=.025f, CapThickness=.025f;
            public readonly Vector2 Along;
            public readonly float Distance, Offset, Width, Weight, Height;
            readonly float bottom, deck, first, stride;
            public readonly bool Flight;
            readonly bool porch;
            internal readonly FoleyTone Surface;

            internal static FoleyTone SurfaceOf(Structure room,int storey,bool stairs=false) =>
                room.Underfoot(storey) switch
                {
                    "tile"=>FoleyTone.Tile,
                    "screed"=>FoleyTone.Concrete,
                    _=>stairs ? FoleyTone.Stair : FoleyTone.Boards
                };

            // Hinged doors sit on a concrete step, sliding doors on a slab.
            static float DoorDistance(Structure room,float depth) => depth+room.Half.y+(room.HasPorch ? .48f : .06f);
            static bool ReachedFirstStep(float distance) => distance>=0;

            // Room reservations start outside. Even distant boots change surface only at the step.
            public static bool OnStructure(Battlefield map,Vector2 foot,int building,float storey)
            {
                if (building<0) return false;
                var room=map.Structures[building];
                return !room.CanAdapt || storey>0 || ReachedFirstStep(DoorDistance(room,room.ToLocal(foot).y));
            }

            public StepRun(Battlefield map,Structure room,Vector2 at,float storey)
                : this(room,at,storey,0,0,map) { }

            public StepRun(Structure room,Vector2 at,float storey,float datum,float yard)
                : this(room,at,storey,datum,yard,null) { }

            StepRun(Structure room,Vector2 at,float storey,float datum,float yard,Battlefield map)
            {
                this=default;
                var local=room.ToLocal(at);
                float up=2.275f-local.y;
                float baseRise=room.HasTerrace && storey>Structure.Upstairs ? Structure.Upstairs : 0;
                if (room.TwoStorey && Mathf.Abs(local.x+.26f)<.34f && up>-.36f && up<3.34f &&
                    Mathf.Abs(baseRise+Mathf.Clamp01(up/Length)*Structure.Upstairs-storey)<.65f)
                {
                    Flight=true;
                    Surface=SurfaceOf(room,baseRise>0 ? 2 : 1,true);
                    Along=(room.Doorway-room.Center).normalized;
                    Offset=-.26f-local.x;
                    Width=.34f;
                    Distance=up;
                    first=Run*.5f;
                    // At the indoor pace a crouched step spans two boards.
                    stride=2*Run;
                    Weight=Stroke(up,-.36f,.04f,2.82f,3.34f)*
                        Mathf.SmoothStep(0,1,(Width-Mathf.Abs(Offset))/.2f);
                }
                else
                {
                    porch=room.HasPorch;
                    float into=DoorDistance(room,local.y);
                    float end=porch ? 1.18f : .88f;
                    if (storey>0 || into>=end) return;
                    Surface=FoleyTone.Tile;
                    Along=(room.Center-room.Doorway).normalized;
                    Offset=local.x;
                    Width=room.DoorHalfWidth;
                    Distance=into;
                    stride=porch ? .4f : .48f;
                    first=stride*.5f;
                    Weight=Stroke(into,-.77f,-.2f,end-.55f,end)*
                        Mathf.SmoothStep(0,1,(Width+.2f-Mathf.Abs(Offset))/.22f);
                }
                // A level room needs no terrain probes. Only the doorway meets the yard.
                if (map!=null) datum=map.Natural(room.Center);
                bottom=Flight ? datum+room.Floor+baseRise : map!=null ? map.Elevation(at) : yard;
                deck=Flight ? bottom+Structure.Upstairs : datum+room.Floor;
                Height=Ramp(Distance);
                if (Flight) Height=Mathf.Lerp(datum+room.Floor+storey,Height,Weight);
            }

            // What his hips ride over: a line through the middle of the boards.
            public float Ramp(float distance)
            {
                float phase=(distance-first)/stride;
                int i=Mathf.FloorToInt(phase);
                return Mathf.Lerp(Landing(i),Landing(i+1),phase-i);
            }

            // Match the simulation's approach and departure to the staircase.
            public float Ride(float distance) => Mathf.Lerp(bottom+Structure.Upstairs*Mathf.Clamp01((distance+.145f)/3.22f),
                Ramp(distance),Stroke(distance,-.36f,.04f,2.82f,3.34f));

            public float Floor(float distance) => Floor(distance,out _);

            // Below the projecting cap the sole still faces the previous board, up to the solid riser.
            public float SoleGap(float distance,float height)
            {
                float top=Floor(distance);
                if (Flight && distance>=0 && distance<Length && height<top-CapThickness)
                    top=Floor(distance-Overhang);
                return height-top;
            }

            public float Floor(float distance,out bool onStructure)
            {
                bool reached=ReachedFirstStep(distance);
                onStructure=Flight || reached;
                if (!reached) return bottom;
                if (Flight && distance<Length)
                    return bottom+.0245f+Rise*(1+Mathf.FloorToInt(distance/Run));
                return porch && distance<.4f ? deck-.23f : deck;
            }

            // The edge between these two distances, if there is one. Of a doorstep's two never more than one lies under a boot.
            public float? Edge(float from,float to)
            {
                for (int i=0;i<(Flight ? 12 : porch ? 2 : 1);i++)
                {
                    float at=i*(Flight ? Run : .4f);
                    if (at>from && at<to) return at;
                }
                return null;
            }

            float Landing(int i) => Floor(first+i*stride);
        }

        // One part of a man who lies there, by its bone and how thick it is with all he wears.
        internal readonly struct Limb
        {
            readonly Vector2 from,along,middle;
            readonly float low,rise,per;
            public readonly float Radius,Reach;
            public Limb(Vector3 a,Vector3 b,float radius)
            {
                (from,along,low,rise,Radius)=(a.Ground(),(b-a).Ground(),a.y,b.y-a.y,radius);
                if (along==default) (low,rise)=(low+Mathf.Max(0,rise),0);
                per=1/Mathf.Max(along.sqrMagnitude,1e-6f);
                middle=from+along*.5f;
                Reach=along.magnitude*.5f+radius;
            }

            public bool Near(Vector2 p,float within)
            {
                float x=p.x-middle.x,y=p.y-middle.y,most=Reach+within;
                return x*x+y*y<most*most;
            }

            // How far a place on the ground is from its middle line, squared, and how high that is there.
            public float Off(Vector2 p,out float high)
            {
                float x=p.x-from.x,y=p.y-from.y,t=(x*along.x+y*along.y)*per;
                t=t<0 ? 0 : t>1 ? 1 : t;
                high=low+rise*t;
                x-=along.x*t;
                y-=along.y*t;
                return x*x+y*y;
            }

            public float Top(Vector2 p,float wide)
            {
                if (!Near(p,wide)) return float.NegativeInfinity;
                float off=Off(p,out float high),most=Radius+wide;
                if (off>=most*most) return float.NegativeInfinity;
                off=Mathf.Max(0,Mathf.Sqrt(off)-wide);
                return high+Mathf.Sqrt(Mathf.Max(0,Radius*Radius-off*off));
            }
        }

        // The sole keeps its bearing throughout a search for a landing.
        internal readonly struct BootSole
        {
            public const float HalfSole=.05f;
            readonly Vector2 heel,toe;
            readonly float width,reach;

            public BootSole(float turned,float stature,float room=0)
            {
                var way=Turn.Ahead(turned).Ground()*stature;
                heel=way*Takes.Heel;
                toe=way*(Takes.Front+Takes.Tip);
                width=HalfSole*stature+room;
                reach=Reach(stature,room);
            }

            public static float Reach(float stature,float room=0) => (Takes.Front+Takes.Tip)*stature+(HalfSole*stature+room);

            bool Blocks(in Limb limb,Vector2 at)
            {
                if (!limb.Near(at,reach)) return false;
                float r=limb.Radius+width;
                return limb.Off(at,out _)<r*r || limb.Off(at-heel,out _)<r*r || limb.Off(at+toe,out _)<r*r;
            }

            public bool Crosses(ReadOnlySpan<Limb> limbs,Vector2 from,Vector2 to)
            {
                // The disc about the midpoint contains all nine sole positions.
                var middle=(from+to)*.5f;
                float radius=(to-from).magnitude*.5f+reach;
                foreach (ref readonly var limb in limbs)
                {
                    if (!limb.Near(middle,radius)) continue;
                    for (int i=0;i<=8;i++)
                        if (Blocks(limb,Vector2.Lerp(from,to,i/8f))) return true;
                }
                return false;
            }

            public bool Free(ReadOnlySpan<Limb> limbs,Vector2 at)
            {
                foreach (ref readonly var limb in limbs) if (Blocks(limb,at)) return false;
                return true;
            }

            // Inside a limb, even the closest edge is this far away. Entire inner rings can be skipped.
            public float BlockedRadius(in Limb limb,Vector2 at)
            {
                if (!limb.Near(at,reach)) return 0;
                float off=Mathf.Min(limb.Off(at,out _),Mathf.Min(limb.Off(at-heel,out _),limb.Off(at+toe,out _)));
                return limb.Radius+width-Mathf.Sqrt(off);
            }

            public float Above(ReadOnlySpan<Limb> limbs,Vector2 at)
            {
                float top=float.NegativeInfinity;
                foreach (ref readonly var limb in limbs)
                {
                    if (!limb.Near(at,reach)) continue;
                    top=Mathf.Max(top,limb.Top(at,width));
                    top=Mathf.Max(top,limb.Top(at-heel,width));
                    top=Mathf.Max(top,limb.Top(at+toe,width));
                }
                return top;
            }
        }

        // Find a clear landing first, then lift over intervening bodies.
        internal sealed partial class Performer
        {
            // Lead toe clearance in metres over a 15 cm obstacle (Sensors 24:3387, Table 1).
            const float Clears=.10f;
            // How near the ankle comes to the hip with the knee bent as far as it goes, 135 degrees.
            static readonly float Folds=Mathf.Sqrt(Takes.Thigh*Takes.Thigh+Takes.Shin*Takes.Shin+
                2*Takes.Thigh*Takes.Shin*Mathf.Cos(135*Mathf.Deg2Rad));
            // How far a knee that high turns out from the way he goes, in radians.
            const float Turnout=.55f;
            // How high his hips go to bring a leg over somebody: his legs all but straight.
            const float Tallest=.88f;

            // Each fallen man is indexed once, at the hips of the last pose that was drawn.
            public sealed class FallenGrid
            {
                const float RangeSquared=6.8f;
                static readonly float range=Mathf.Sqrt(RangeSquared);
                static int Cell(float at) => Mathf.FloorToInt(at/(2*range));
                readonly Dictionary<(int,int),int> heads=new();
                readonly List<(Performer man,int next)> links=new();

                public void Clear()
                {
                    heads.Clear();
                    links.Clear();
                }

                public void Add(Performer man)
                {
                    man.RememberBody();
                    var hips=man.fallenAt[Hips];
                    var cell=(Cell(hips.x),Cell(hips.z));
                    heads.TryGetValue(cell,out int next);
                    links.Add((man,next));
                    heads[cell]=links.Count;
                }

                public void Gather(Performer walker)
                {
                    if (links.Count==0) return;
                    var p=walker.goal;
                    int lastX=Cell(p.x+range),lastZ=Cell(p.z+range);
                    for (int z=Cell(p.z-range);z<=lastZ;z++)
                    for (int x=Cell(p.x-range);x<=lastX;x++)
                    {
                        if (!heads.TryGetValue((x,z),out int link)) continue;
                        while (link!=0)
                        {
                            var (man,next)=links[link-1];
                            link=next;
                            var d=man.fallenAt[Hips]-p;
                            if (man==walker || d.sqrMagnitude>=RangeSquared || Mathf.Abs(d.y)>=Structure.Upstairs*.5f) continue;
                            if (walker.nearbyCount==walker.nearby.Length)
                                Array.Resize(ref walker.nearby,Math.Max(1,walker.nearbyCount*2));
                            walker.nearby[walker.nearbyCount++]=man.BodyParts();
                        }
                    }
                }
            }

            // All walkers read the same immutable body slices until the late pose pass.
            const int MaxParts=2+4*2+1; // trunk and head, four limbs in two segments each, pack
            ReadOnlyMemory<Limb>[] nearby=Array.Empty<ReadOnlyMemory<Limb>>();
            Limb[] close=Array.Empty<Limb>(),bodyParts;
            int nearbyCount,partCount;
            FallenGrid pendingBodies;

            bool AmongBodies()
            {
                if (pendingBodies==null) return nearbyCount!=0;
                pendingBodies.Gather(this);
                pendingBodies=null;
                return nearbyCount!=0;
            }

            Vector3[] fallenAt;
            Vector3 pack;
            LostLimb loss;
            bool packed;
            float taller,tallerSpeed;

            void Among(in Cue cue)
            {
                nearbyCount=0;
                pendingBodies=cue.Fallen || down || vaults || ropes || steps.Flight || cue.Fresh ||
                    cue.Tight && steps.Along==default ? null : cue.Laid;
            }

            void RememberBody()
            {
                bool wears=Owner.Person.Load!=FieldLoad.NoPack;
                var offset=wears ? Turn.Rot(turn[Takes.Chest],Vector3.forward)*((Owner.Fall.Depth-.17f)*stature) : default;
                if (fallenAt!=null && loss==Owner.Hit.Loss && packed==wears && pack.Equals(offset) &&
                    at.AsSpan().SequenceEqual(fallenAt)) return;
                fallenAt??=new Vector3[Takes.Bones];
                Array.Copy(at,fallenAt,Takes.Bones);
                (loss,packed,pack)=(Owner.Hit.Loss,wears,offset);
                partCount=0;
            }

            internal const float HeadRadius=.13f;
            // Build the contact shapes only when somebody comes within a stride of this snapshot.
            ReadOnlyMemory<Limb> BodyParts()
            {
                if (partCount!=0) return bodyParts.AsMemory(0,partCount);
                bodyParts??=new Limb[MaxParts];
                void Part(int from,int to,float radius) => bodyParts[partCount++]=new Limb(fallenAt[from],fallenAt[to],radius*stature);
                Part(Hips,Takes.Neck,.20f);
                Part(Takes.Neck,Takes.Head,HeadRadius);
                for (int s=0;s<2;s++)
                {
                    int arm=s==0 ? Takes.ArmL : Takes.ArmR,leg=s==0 ? Takes.LegL : Takes.LegR;
                    Part(arm,arm+1,.07f);
                    if (loss!=(s==0 ? LostLimb.LeftArm : LostLimb.RightArm)) Part(arm+1,arm+2,.055f);
                    Part(leg,leg+1,.09f);
                    if (loss!=(s==0 ? LostLimb.LeftLeg : LostLimb.RightLeg)) Part(leg+1,leg+2,.075f);
                }
                if (packed) bodyParts[partCount++]=new Limb(fallenAt[Takes.Chest]+pack,fallenAt[Takes.Neck]+pack,.17f*stature);
                return bodyParts.AsMemory(0,partCount);
            }

            bool Crosses(Vector2 from,Vector2 to,float turned)
            {
                if (!AmongBodies()) return false;
                var sole=new BootSole(turned,stature);
                for (int i=0;i<nearbyCount;i++)
                    if (sole.Crosses(nearby[i].Span,from,to)) return true;
                return false;
            }

            bool Free(in BootSole sole,Vector2 point)
            {
                for (int i=0;i<nearbyCount;i++)
                    if (!sole.Free(nearby[i].Span,point)) return false;
                return true;
            }

            static readonly Vector2[] directions=System.Array.ConvertAll(new[]{0,-1,1,-2,2,-3,3,-4,4,-5,5,-6,6,-7,7,-8},
                i=>new Vector2(Mathf.Cos(i*Mathf.PI/8),Mathf.Sin(i*Mathf.PI/8)));

            // Keep only limbs that can reach any sample in this search.
            ReadOnlySpan<Limb> Within(Vector2 centre,float radius)
            {
                if (!AmongBodies()) return default;
                if (close.Length<nearbyCount*MaxParts) close=new Limb[nearby.Length*MaxParts];
                int n=0;
                for (int i=0;i<nearbyCount;i++)
                    foreach (ref readonly var limb in nearby[i].Span)
                        if (limb.Near(centre,radius)) close[n++]=limb;
                return close.AsSpan(0,n);
            }

            // Prefer the current landing on this boot's side unless another is appreciably closer.
            Vector2 Beside(Vector2 p,float turned,int hip)
            {
                if (!AmongBodies()) return p;
                var sole=new BootSole(turned,stature,.02f);
                if (Free(sole,p)) return p;
                ref readonly var foot=ref hip==Takes.LegL ? ref left : ref right;
                var ahead=Turn.Ahead(yaw).Ground();
                var aside=Vector2.Perpendicular(ahead)*(hip==Takes.LegL ? 1 : -1);
                var hips=at[Hips].Ground();
                bool keeps=foot.Stepping && OnBoard(foot.To,turned)==foot.To && Free(sole,foot.To);
                float kept=keeps ? (foot.To-p).magnitude-.12f : 9;
                if (kept<=.05f) return foot.To;
                var around=Within(p,(.7f+Takes.Front+Takes.Tip+BootSole.HalfSole)*stature+.02f);
                float blocked=0;
                foreach (ref readonly var limb in around)
                    blocked=Mathf.Max(blocked,sole.BlockedRadius(limb,p));
                for (int ring=1;ring<=14;ring++)
                {
                    float far=.05f*ring;
                    if (kept<=far) return foot.To;
                    if (far*stature<blocked) continue;
                    foreach (var direction in directions)
                    {
                        // Straight on first, then a little more to either side.
                        var q=p+(ahead*direction.x+aside*direction.y)*(far*stature);
                        if (steps.Along!=default && (OnBoard(q,turned)!=q ||
                            Mathf.Abs(steps.Offset+Vector2.Dot(q-goal.Ground(),Vector2.Perpendicular(steps.Along)))+BootSole.HalfSole*stature>steps.Width)) continue;
                        if (Vector2.Dot(q-hips,aside)>-.04f*stature && sole.Free(around,q)) return q;
                    }
                }
                return p;
            }

            // Use the known landing and flight time to schedule the lift and descent around the obstruction.
            void Pass(ref Foot foot,Vector3 lands,float hip,bool open,ref float left,out float travels,out float waits,float dt)
            {
                const int Parts=10;
                var p=new Vector3(foot.At.x,foot.At.y,foot.Yaw);
                float most=Mathf.Max(0,hip-(Folds+Takes.Ankle)*stature-foot.Floor);
                float swing=Mathf.Max(Swings((Vector2)(lands-p),(Vector2)foot.Pace,Vector2.zero,Hard),dt),falls=0,peak=0;
                // Glide can arc beyond either end of the step. Bound the actual samples.
                Span<Vector3> path=stackalloc Vector3[Parts];
                Vector2 centre=(p+lands)*.5f;
                float extent=0;
                for (int i=0;i<Parts;i++)
                {
                    float due=(i+1f)/Parts*swing;
                    var (q,v)=(p,foot.Pace);
                    Glide(ref q,ref v,lands,Vector3.zero,swing,due);
                    path[i]=q;
                    extent=Mathf.Max(extent,((Vector2)q-centre).sqrMagnitude);
                }
                var across=Within(centre,Mathf.Sqrt(extent)+BootSole.Reach(stature));
                Span<float> high=stackalloc float[Parts];
                waits=0;
                for (int i=0;i<Parts;i++)
                {
                    var q=path[i];
                    float due=(i+1f)/Parts*swing;
                    float clear=new BootSole(q.z,stature).Above(across,(Vector2)q)-foot.Floor+Clears*stature;
                    if (clear<=0) { high[i]=0; continue; }
                    foot.Short=Mathf.Max(foot.Short,clear-most+taller);
                    high[i]=Mathf.Min(clear,most);
                    if (high[i]>foot.Over) waits=Mathf.Max(waits,Rises(high[i]-foot.Over,foot.OverSpeed)-due);
                    peak=Mathf.Max(peak,high[i]);
                    falls=Mathf.Max(falls,Rises(high[i],0)-(swing-due));
                }
                // One that is on its way already does not stop for it.
                if (((Vector2)foot.Pace).sqrMagnitude>.25f) waits=0;
                if (open)
                {
                    left=Mathf.Max(left,Mathf.Max(waits+swing+falls,Rises(-foot.Over,foot.OverSpeed)));
                    foot.StepTime=left/(1-foot.Step);
                }
                travels=Mathf.Max(0,left-waits-falls);
                float force=-6*foot.Over/(left*left)-4*foot.OverSpeed/left;
                for (int i=0;i<Parts;i++)
                {
                    float due=Mathf.Max(waits+(i+1f)/Parts*travels,.03f);
                    if (high[i]>0) force=Mathf.Max(force,6*(high[i]-foot.Over)/(due*due)-4*foot.OverSpeed/due);
                }
                // No faster than he can still stop it at the top.
                if (foot.OverSpeed>0 && foot.Over+foot.OverSpeed*(dt+foot.OverSpeed/(2*Hard))>peak)
                    force=Mathf.Min(force,-foot.OverSpeed*foot.OverSpeed/(2*Mathf.Max(peak-foot.Over,.01f)));
                force=Mathf.Clamp(force,-Hard,Hard);
                foot.Over=left<=dt ? 0 : Mathf.Max(0,foot.Over+(foot.OverSpeed+.5f*force*dt)*dt);
                foot.OverSpeed+=force*dt;
            }

            // The least time in which it is that much higher, or lower, and still again.
            static float Rises(float high,float speed) => Swings(new Vector2(high,0),new Vector2(speed,0),Vector2.zero,Hard);
        }
    }
}
