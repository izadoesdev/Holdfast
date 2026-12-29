using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Siltline
{
    internal enum CoverMaterial : byte { None, Timber, Stone, Metal, Fabric, Sandbag }

    // One segment in the building's mirrored model frame. The closest solid
    // wins even when the map lists a farther house or the far wall first.
    internal struct ShotPath
    {
        internal const float ProneChin=.27f, ProneHeight=.55f, ChestToCrown=.39f;
        internal Structure Wall;
        internal CoverMaterial Material;
        internal Vector3 Normal, Point, Bend;
        internal const float BunkerBack=1.68f, BunkerFace=1.795f;
        internal Person Contact;
        internal bool Anchored, Ground, Outside, SkipServices;
        internal HullPart HitPart;
        bool viewedGround;
        internal bool Hull => Contact!=null && !Contact.Team.Stats.Human;
        internal bool Blocked => Wall!=null || Ground;
        internal bool Stopped => anyHit && Blocked;
        internal bool HitsFriend(Person shooter) => Contact!=null && !Contact.Team.Hostile(shooter.Team);
        internal bool Passed => !Blocked && Contact==null;
        internal bool ReachedAim => Passed && !Outside;
        internal bool PassesTarget(bool through) => Outside || through && Passed;
        internal Strike StrikeAt(bool hit,Strike miss) =>
            Hull ? Strike.Armor : hit ? Strike.Person : Wall!=null ? Strike.Wall : miss;
        internal Structure ImpactWall(Strike strike,Person recipient) =>
            Wall ?? (strike==Strike.Person && recipient.Inside ? recipient.Building : null);
        internal float Time;
        // Before firing, how far to either side of the target this gun's misses can land.
        internal float Stray, MissDepth, MissRange;
        // Asks where a miss would go, not whether the line is open.
        internal bool Miss;
        internal bool FootLane(Person shooter) => MissRange==0 && shooter.Team.Stats.Human;
        float after;
        // Crosses only needs proof of contact. Box and Panel return true to
        // end that search. Travelling rounds keep comparing every solid.
        bool anyHit;
        int panelEnd;
        Solid solid;
        Vector3 start, delta;

        // In exposure mode delta points to the feet. A rise of h there lifts the ray by t*h here.
        float bodyHeight,cutHeight;
        List<Vector2> overhangs;

        const float Acceleration=.36f;

        internal static Vector3 Arc(Vector3 travel,bool lofted=false) => Arc(travel,travel.magnitude,lofted);

        static Vector3 Arc(Vector3 travel,float length,bool lofted) =>
            Vector3.up*(4*Mathf.Min(1.65f,length*.06f)+(lofted ? .9f*length : 0))-Acceleration*travel;

        internal static Vector3 At(Vector3 from,Vector3 to,Vector3 bend,float t) =>
            Vector3.LerpUnclamped(from,to,t)+bend*(t*(1-t));

        internal static float Clock(float u,float acceleration=Acceleration)
        {
            float initial=1-acceleration;
            return 2*u/(initial+Mathf.Sqrt(initial*initial+4*acceleration*u));
        }

        internal static bool Crosses(Battlefield map,Structure building,Vector3 start,Vector3 end,bool rocket=false)
        {
            int panel=0;
            return Crosses(map,building,start,end,ref panel,rocket);
        }

        internal static bool Crosses(Battlefield map,Structure building,Vector3 start,Vector3 end,ref int panel,bool rocket=false)
        {
            var path=new ShotPath { Time=1, anyHit=true, panelEnd=panel, Bend=rocket ? Arc(end-start) : default };
            path.Trace(map,building,start,end);
            panel=path.panelEnd;
            return path.Wall!=null;
        }

        internal static bool Crosses(Battlefield map,Structure building,Vector3 start,Vector3 end,out Solid wall)
        {
            var path=new ShotPath { Time=1, anyHit=true };
            path.Trace(map,building,start,end);
            wall=building.Collapsed ? default : path.solid;
            return path.Wall!=null;
        }

        // One box of a standing house, in the house's own axes. It hides whatever a straight line crosses it to reach.
        internal readonly struct Solid
        {
            readonly Structure house;
            readonly float[] boxes;
            readonly int first;

            internal Solid(Structure house,float[] boxes,int first) => (this.house,this.boxes,this.first)=(house,boxes,first);

            // Consecutive firing places against one target on unchanged ground. Try the last panel first.
            internal bool Hides(Battlefield map,Vector2 eye,float height,Vector2 goal,float end)
            {
                if (house==null) return false;
                float ground=house.SightMap==map ? house.Foundation : map.Natural(house.Center);
                var from=house.ToLocal(eye).World(height-ground);
                var to=house.ToLocal(goal).World(end-ground);
                var path=new ShotPath { Time=1 };
                if (Battlefield.ReverseSight(eye,height,goal,end)) (path.start,path.delta)=(to,from-to);
                else (path.start,path.delta)=(from,to-from);
                return path.StraightBox(boxes[first],boxes[first+1],boxes[first+2],boxes[first+3],boxes[first+4],boxes[first+5]);
            }

            // A ray to one point of a patch, eight by eight, ended here. Spread from it over the points asked for
            // that this box or the ones next to it in the wall hide as well.
            internal ulong Hides(Battlefield map,Vector2 eye,float height,Vector2 near,int step,float[] ends,ulong asked,int point)
            {
                const int beside=3;
                if (house==null) return 0;
                float ground=house.SightMap==map ? house.Foundation : map.Natural(house.Center);
                var from=house.ToLocal(eye).World(height-ground);
                var path=new ShotPath { Time=1 };
                System.Span<(int point,int box)> found=stackalloc (int,int)[64];
                found[0]=(point,first);
                ulong hidden=0;
                for (int next=0,known=1;next<known;next++)
                {
                    (int at,int box)=found[next];
                    for (int side=0;side<4;side++)
                    {
                        if ((side==0 ? at&7 : side==1 ? ~at&7 : side==2 ? at>>3 : 7-(at>>3))==0) continue;
                        int i=at+(side==0 ? -1 : side==1 ? 1 : side==2 ? -8 : 8);
                        ulong bit=1UL<<i;
                        if ((asked&bit)==0) continue;
                        var goal=near+new Vector2((i&7)*step,(i>>3)*step);
                        var to=house.ToLocal(goal).World(ends[i]-ground);
                        // The same end first as the ray itself, so both round alike.
                        if (Battlefield.ReverseSight(eye,height,goal,ends[i])) (path.start,path.delta)=(to,from-to);
                        else (path.start,path.delta)=(from,to-from);
                        for (int k=0;k<=2*beside;k++)
                        {
                            // The box itself, then one to each side in turn.
                            int b=box+6*((k&1)==0 ? k/2 : -(k+1)/2);
                            if (b<0 || b>=boxes.Length ||
                                !path.StraightBox(boxes[b],boxes[b+1],boxes[b+2],boxes[b+3],boxes[b+4],boxes[b+5])) continue;
                            hidden|=bit;
                            asked&=~bit;
                            found[known++]=(i,b);
                            break;
                        }
                    }
                }
                return hidden;
            }
        }

        // Between two people in the same house. A wardrobe hides a man as well as a wall does, though it stops no bullet.
        internal static bool Hides(Battlefield map,Structure house,Vector3 start,Vector3 end)
        {
            var path=new ShotPath { Time=1, anyHit=true };
            path.Trace(map,house,start,end);
            return path.Wall!=null || path.Blocks(map,house,house.Screens,true);
        }

        internal static bool Crosses(Battlefield map,Person vehicle,Vector3 start,Vector3 end,out float time,bool rocket=false)
        {
            var path=new ShotPath { Time=1, anyHit=true, Bend=rocket ? Arc(end-start) : default };
            path.CheckHull(map,vehicle,start,end);
            time=path.Time;
            return path.Hull;
        }

        internal static float PoseRadiusSquared(Structure b) => (b.Half+Vector2.one*Mathf.Max(2,ShellMargin(b))).sqrMagnitude;

        // Include the inn's gallery, and the rubble that ends up outside the walls.
        internal static float ShellMargin(Structure b) => !b.Walled ? .1f : b.Rubble ? Mathf.Max(1.12f,b.Spill+.1f) : 1.12f;

        internal static bool CrossesBag(Battlefield map,int index,Vector3 from,Vector3 to)
        {
            var path=new ShotPath { Time=1, anyHit=true };
            var bag=map.Sandbags[index];
            return bag.Standing && path.Bag(from,to,bag.At,bag.Axis,bag.Ground,bag.Half,bag.Width,bag.Height,bag.Grade);
        }

        internal static bool Crosses(TrenchBanks.Cut cut,Vector3 from,Vector3 to)
        {
            var path=new ShotPath { Time=1,anyHit=true };
            path.Bank(cut,from,to);
            return path.Ground;
        }

        void Bank(TrenchBanks.Cut cut,Vector3 from,Vector3 to)
        {
            foreach (var bag in cut.Bags)
                if (Bag(from,to,bag.At.Ground(),bag.Along,bag.At.y-bag.Rise,
                    bag.Half,bag.Width,2*bag.Rise,bag.Tilt/bag.Half) && anyHit) return;
        }

        bool Bag(Vector3 from,Vector3 to,Vector2 at,Vector2 axis,float ground,float half,float width,float height,float grade)
        {
            if (!OrientedBox(from,to,at,axis,ground,half,width,height,grade:grade,sightOnly:anyHit)) return false;
            Ground=true;
            Wall=null;
            Contact=null;
            return true;
        }

        internal static ShotPath Toss(Battlefield map,Vector3 from,Vector3 to,Vector3 bend,
            List<Structure> candidates=null,List<Person> hulls=null,bool skipServices=false,bool viewed=false,
            bool verticalToFloor=false,int launchKey=-1)
        {
            var path=new ShotPath { Time=1, Point=to, Bend=bend, SkipServices=skipServices, viewedGround=viewed };
            if (hulls!=null)
                foreach (var vehicle in hulls)
                    if (vehicle.Key!=launchKey) path.CheckHull(map,vehicle,from,to);
            path.Find(map,from,to,from,to,candidates,verticalToFloor);
            return path;
        }

        internal static ShotPath First(Battlefield map,Vector3 from,Vector3 to,bool rocket=false,List<Structure> candidates=null) =>
            Toss(map,from,to,rocket ? Arc(to-from) : default,candidates);

        // The height at which what falls straight down comes to lie, on one of these houses or on the floor.
        internal static float Landing(Battlefield map,Vector2 at,float top,float floor,List<Structure> houses)
        {
            var path=new ShotPath { Time=1 };
            foreach (var house in houses)
                if ((house.Center-at).sqrMagnitude<=(house.Half+Vector2.one*ShellMargin(house)).sqrMagnitude)
                    path.Trace(map,house,at.World(top),at.World(floor));
            return Mathf.Lerp(top,floor,path.Time);
        }

        // The view tests services against the last report, even if the real site has fallen.
        internal static ShotPath Pick(Battlefield map,Vector3 from,Vector3 to) =>
            Toss(map,from,to,default,skipServices:true,viewed:true);

        // Aim selection needs the front of the target, then just one obstruction before it.
        internal static bool ReachesBody(Battlefield map,Person target,Vector3 from,Vector3 aim,Stance stance,int tick)
        {
            var path=new ShotPath { Time=1, anyHit=true };
            path.CheckBody(map,target,from,aim,stance,tick);
            if (path.Contact==null) return false;
            var end=At(from,aim,default,path.Time);
            path.Find(map,from,aim,from,end);
            return !path.Blocked && !path.Outside;
        }

        // Keep the launch curve. Only the part ahead of the round can hit a
        // rebuilt wall. A vacated aim point can be passed on that same curve.
        internal static ShotPath Remaining(Battlefield map,Vector3 from,Vector3 aim,bool rocket,
            float after,float range,Skirmish game=null,Person shooter=null,Person target=null,bool checkTarget=false,
            Stance? launchStance=null,bool lofted=false,Vector3? bend=null)
        {
            var path=new ShotPath { after=after, Time=1, Point=aim };
            if (rocket || range>0)
            {
                var travel=aim-from;
                float length=travel.magnitude;
                float end=range>0 ? Mathf.Max(1,range/Mathf.Max(.01f,length)) : 1;
                path.Time=rocket ? Clock(end) : end;
                if (rocket) path.Bend=bend ?? Arc(travel,length,lofted);
                path.Anchored=rocket && lofted;
            }
            if (checkTarget)
            {
                // Only the two launch traces share the aim pose. In flight the target can duck.
                Debug.Assert(!launchStance.HasValue || after==0 && (!target.Inside || target.Fighting));
                if (target.Team.Stats.Human)
                    path.CheckBody(map,target,from,aim,launchStance ?? Skirmish.BodyStance(map,target,game?.Ticks ?? -1),game?.Ticks ?? -1);
                else path.CheckHull(map,target,from,aim);
            }
            var a=At(from,aim,path.Bend,after);
            float until=path.Time;
            var b=At(from,aim,path.Bend,until);
            // Only the intended target gets an accuracy roll. Everyone else
            // must physically intersect the unflown part of this same ray.
            game?.Intercept(ref path,from,aim,a.Ground(),b.Ground(),shooter,target);
            if (path.Time!=until) b=At(from,aim,path.Bend,path.Time);
            path.Find(map,from,aim,a,b);
            return path;
        }

        void Find(Battlefield map,Vector3 from,Vector3 to,Vector3 begin,Vector3 end,
            List<Structure> candidates=null,bool verticalToFloor=false)
        {
            var a=begin.Ground();
            var finish=end.Ground();
            var d=finish-a;
            float inverse=1/Mathf.Max(d.sqrMagnitude,.000001f);
            float OffsetSquared(Vector2 off) => (off-d*Mathf.Clamp01(Vector2.Dot(off,d)*inverse)).sqrMagnitude;
            foreach (var b in candidates ?? map.ShotCandidates(a,finish))
            {
                float distance2=OffsetSquared(b.Center-a);
                // A posed barrel or moving hull can shift a clear line into a corner.
                if (distance2>=PoseRadiusSquared(b)) continue;
                Anchored=true;
                float reach=ShellMargin(b);
                if (distance2>(b.Half+Vector2.one*reach).sqrMagnitude) continue;
                Trace(map,b,from,to);
                if (Stopped) return;
            }
            var low=Vector2.Min(a,finish);
            var high=Vector2.Max(a,finish);
            foreach (var run in map.BagRuns)
            {
                if (!Battlefield.Overlap(run.low,run.high,low,high)) continue;
                for (int i=run.first;i<run.end;i++)
                {
                    var bag=map.Sandbags[i];
                    if (!bag.Standing) continue;
                    if (OffsetSquared(bag.At-a)>Laws.Square(bag.Half+Battlefield.BagMargin)) continue;
                    Anchored=true;
                    if (Bag(from,to,bag.At,bag.Axis,bag.Ground,bag.Half,bag.Width,bag.Height,bag.Grade) && anyHit) return;
                }
            }
            if (map.Banks is { } banks)
                foreach (var batch in banks.Batches)
                {
                    if (!batch.Near(low,high)) continue;
                    foreach (var cut in batch.Cuts)
                    {
                        if (cut.Bags.Count==0) continue;
                        if (OffsetSquared(cut.Mid-a)>Laws.Square(cut.Reach)) continue;
                        Anchored=true;
                        Bank(cut,from,to);
                        if (Stopped) return;
                    }
                }
            if (Wall==null) Material=default; // A nearer sandbag replaces the wall behind it.
            map.TraceScenery(ref this,from,to,a,d,inverse);
            if (Stopped) return;
            // Sandbags and soil both report a ground strike. Record the face
            // before a nearer terrain intersection can replace it.
            if (Ground && Material==CoverMaterial.None) Material=CoverMaterial.Sandbag;
            if (bodyHeight>0)
            {
                if (cutHeight<bodyHeight)
                    cutHeight+=map.GroundRise(from,to+Vector3.up*cutHeight);
                return;
            }
            var last=At(from,to,Bend,Time);
            // A vertical descent to a sampled floor has already tested the terrain.
            // Retracing it could replace a blind launch point with an unseen rim.
            if (!verticalToFloor && Surface(map,from,to,after,Time,begin,last))
            {
                last=At(from,to,Bend,Time);
                Ground=!Outside;
                Material=default;
                Wall=null;
                Contact=null;
                Normal=Outside ? default : map.GroundNormal(last.Ground(),viewedGround);
            }
            if (Blocked || Outside || Time!=1)
            {
                Anchored=true;
                Point=last;
                // Reparameterize just the flown portion, without a second lift.
                Bend*=Time*Time;
            }
        }

        internal static bool Crosses(in Battlefield.Scenery shape,Vector3 a,Vector3 b)
        {
            int panel=0;
            return Crosses(shape,a,b,ref panel);
        }

        internal static bool Crosses(in Battlefield.Scenery shape,Vector3 a,Vector3 b,ref int panel)
        {
            var path=new ShotPath {Time=1,anyHit=true,panelEnd=panel};
            if (!path.Trace(shape,a,b)) return false;
            panel=path.panelEnd;
            return true;
        }

        internal bool Trace(in Battlefield.Scenery shape,Vector3 a,Vector3 b)
        {
            start=shape.Local(a);
            delta=shape.Local(b)-start;
            var curve=Bend;
            // Bound the curve about its chord in all three local axes. A
            // pitched obstacle sees some of the vertical lift along its length.
            var margin=Vector3.one*.0002f;
            if (!curve.Equals(Vector3.zero))
            {
                Bend=shape.Direction(curve);
                margin+=Vector3.Max(Bend,-Bend)*Mathf.Max(.25f,Time*(Time-1));
            }
            // A command canopy shares the shell below it. Keep the nearer face across both.
            var mesh=shape.Mesh;
            if (bodyHeight>0)
            {
                var up=shape.Direction(Vector3.up);
                if (mesh.Shell!=null) ProjectMesh(mesh.Shell,up,margin);
                ProjectMesh(mesh,up,margin);
                return false;
            }
            bool hit=mesh.Shell!=null && Faces(mesh.Shell,margin);
            if (!hit || !anyHit) hit|=Faces(mesh,margin);
            Bend=curve;
            if (hit && anyHit) Ground=true;
            else if (hit)
            {
                Normal=shape.Normal(Normal);
                if (Material==CoverMaterial.None) Material=shape.Material;
            }
            return hit;
        }

        // A sight ray crosses many internal nodes in a single model frame.
        // Reuse reciprocals there, allowing for rounding in [0,1]. Leaves
        // still use the same exact interval as bullets, including edge ties.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool MayCross(Vector3 lo,Vector3 hi,Vector3 inverse)
        {
            float x0=(lo.x-start.x)*inverse.x, x1=(hi.x-start.x)*inverse.x;
            float z0=(lo.z-start.z)*inverse.z, z1=(hi.z-start.z)*inverse.z;
            float enter=Mathf.Max(0,Mathf.Max(Mathf.Min(x0,x1),Mathf.Min(z0,z1)));
            float leave=Mathf.Min(1,Mathf.Min(Mathf.Max(x0,x1),Mathf.Max(z0,z1)));
            if (enter>leave+.000001f) return false;
            float y0=(lo.y-start.y)*inverse.y, y1=(hi.y-start.y)*inverse.y;
            enter=Mathf.Max(enter,Mathf.Min(y0,y1));
            leave=Mathf.Min(leave,Mathf.Max(y0,y1));
            return enter<=leave+.000001f;
        }

        bool Faces(CoverMesh mesh,Vector3 margin)
        {
            bool hit=false;
            var faces=mesh.Triangles;
            bool sight=anyHit && Bend.Equals(Vector3.zero);
            var nodes=sight ? mesh.SightNodes : mesh.Nodes;
            bool oblique=sight && Mathf.Abs(delta.x)>=Parallel && Mathf.Abs(delta.y)>=Parallel && Mathf.Abs(delta.z)>=Parallel;
            var inverse=oblique ? new Vector3(1/delta.x,1/delta.y,1/delta.z) : default;
            float bottom=Mathf.Min(start.y,start.y+delta.y)-margin.y-.0001f;
            float top=Mathf.Max(start.y,start.y+delta.y)+margin.y+.0001f;
            // Negative hints identify scenery leaves. A stale hint is just
            // another live box to test before starting at the root.
            int hint=~panelEnd;
            int index=sight && (uint)hint<(uint)nodes.Length && nodes[hint].end!=0 ? hint : 0;
            bool retry=index!=0;
            while (index<nodes.Length)
            {
                int current=index;
                ref readonly var node=ref nodes[current];
                int skip=retry ? 0 : node.next;
                index=retry ? 0 : current+1;
                retry=false;
                if (sight && (node.low.y>top || node.high.y<bottom))
                {
                    index=skip;
                    continue;
                }
                var lo=node.low-margin;
                var hi=node.high+margin;
                if (oblique && node.end==0 ? !MayCross(lo,hi,inverse) : !StraightBox(lo.x,lo.y,lo.z,hi.x,hi.y,hi.z))
                {
                    index=skip;
                    continue;
                }
                for (int i=node.first;i<node.end;i++)
                {
                    int id=sight ? mesh.SightFaces[i] : i;
                    ref readonly var face=ref faces[id];
                    if (sight)
                    {
                        // Visibility needs just one crossing, with the same plane and edge tests as a shot.
                        float rise=Vector3.Dot(delta,face.normal);
                        if (rise==0) continue;
                        float t=Vector3.Dot(face.a-start,face.normal)/rise;
                        if (t<after || t>Time) continue;
                        var p=start+delta*t;
                        if (!BeyondEdge(face.a,face.b,p,face.normal) && !BeyondEdge(face.b,face.c,p,face.normal) &&
                            !BeyondEdge(face.c,face.a,p,face.normal))
                        {
                            // A grazing hit must pass the original shot's leaf bounds.
                            ref readonly var leaf=ref mesh.Nodes[mesh.ShotLeaf[id]];
                            var min=leaf.low-margin;
                            var max=leaf.high+margin;
                            if (!StraightBox(min.x,min.y,min.z,max.x,max.y,max.z)) continue;
                            panelEnd=~current;
                            return true;
                        }
                    }
                    else if (Panel(null,face.a,face.b,face.c,face.c,normal:face.normal))
                    {
                        if (anyHit) return true;
                        Material=mesh.Material(i);
                        hit=true;
                    }
                }
            }
            return hit;
        }

        // Arcs are above their chords. Skip every clear interval, splitting
        // only a possible contact, in flight order, down to a millimetre.
        bool Surface(Battlefield map,Vector3 from,Vector3 to,float lo,float hi,Vector3 a,Vector3 b)
        {
            bool inside=map.Size.Inside(a.Ground()), exits=!map.Size.Inside(b.Ground());
            // A buried endpoint already proves this interval needs splitting. Avoid
            // retracing the whole chord down to the last millimetre on a low miss.
            bool buried=!exits && !viewedGround && b.y<map.Bed(b.Ground()) &&
                !map.CraterTileAt(b.Ground()) && map.CutWeight(b.Ground())==0;
            if (inside && !exits && !buried && map.AboveGround(a,b,viewedGround)) return false;
            if (!inside && exits && (Mathf.Max(a.x,b.x)<0 || Mathf.Min(a.x,b.x)>=map.Width ||
                Mathf.Max(a.z,b.z)<0 || Mathf.Min(a.z,b.z)>=map.Height)) return false;
            float mid=(lo+hi)*.5f;
            if (mid<=lo || mid>=hi || (b-a).sqrMagnitude<.000001f && Bend.sqrMagnitude*(hi-lo)*(hi-lo)<.000001f)
            {
                if (!inside) return false;
                Time=lo;
                Outside=exits;
                return true;
            }
            var m=At(from,to,Bend,mid);
            return Surface(map,from,to,lo,mid,a,m) || Surface(map,from,to,mid,hi,m,b);
        }

        // Keep NearestOnLine's division even for a grazing shoulder.
        internal static float GapSquared(Vector2 point,Vector2 origin,Vector2 span,float lengthSquared)
        {
            float t=Mathf.Clamp01(Vector2.Dot(point-origin,span)/lengthSquared);
            return (point-(origin+span*t)).sqrMagnitude;
        }

        // Stop at the first visible veto. Physical hits keep competing for nearest contact.
        internal bool CheckInterceptor(Skirmish game,Person p,Vector3 from,Vector3 aim,in Look look)
        {
            var lookout=look.Observer;
            anyHit=lookout!=null;
            if (p.Team.Stats.Human) CheckBody(game.Map,p,from,aim,
                p.Inside ? p.Stance : Skirmish.BodyStance(game.Map,p,game.Ticks),game.Ticks,lookout);
            else if (MissRange>0)
            {
                var bed=p.PhysicalBed(game.Map);
                LocalRay(from,aim,p.Position,p.Facing,bed.Height);
                var bounds=p.Team.Vehicle.Plates?.Envelope ??
                    new Bounds(default,Routes.WreckSize(p.Team).World(p.Team.Stats.Eye)*2);
                CheckFan(p,from,bounds.min.x,bounds.max.x,Mathf.Max(-bounds.min.z,bounds.max.z),
                    bounds.max.y+bed.Slope.magnitude*p.ShotReach);
            }
            else CheckHull(game.Map,p,from,aim);
            if (lookout==null || Contact==null) return false;
            if (MissDepth>0 ? look.KnowsLane(game.Map,p) : look.Sees(game.Map,p,retainWitness:false)) return true;
            // A hidden obstruction cannot mask another ally farther down the lane.
            Contact=null;
            if (MissRange==0) Time=1;
            return false;
        }

        // The shortest round bounds the cone from below. Longer rockets have more lift.
        void CheckFan(Person p,Vector3 from,float rear,float front,float half,float height)
        {
            float fraction=Mathf.Min(1,((p.Position-from.Ground()).magnitude+p.ShotReach)/MissRange);
            float room=Stray*fraction;
            if (Overlaps(rear-room,float.NegativeInfinity,-half-room,front+room,height,half+room)) Contact=p;
        }

        const float HeadArea=.28f*.29f;
        internal const float ExposedChest=.62f*.35f+HeadArea;

        // Measure down from the crown through the same horizontal strips as a standing front.
        internal static float VisibleArea(float height) =>
            height<=.29f ? .28f*height : height<=.64f ? HeadArea+.62f*(height-.29f) :
            height<=.93f ? ExposedChest+.44f*(height-.64f) : FrontArea(height-ChestToCrown);

        static float FrontArea(float chest) => .38f*Mathf.Max(0,chest-.54f)+.44f*.29f+ExposedChest;
        internal static float StandingArea => FrontArea(Stance.Stand);
        internal static float FrontArea(Stance stance) => stance==Stance.Prone ? .62f*.34f+.28f*.19f :
            FrontArea(Skirmish.TorsoHeight(true,stance));

        // Integrate the visible horizontal strips of the same rig used by CheckBody.
        internal static float BodyArea(Person target,Stance stance,int tick,Vector2 line,bool upper)
        {
            if (upper) return HeadArea;
            if (target.AtPost)
            {
                float width=Mathf.Min(.62f,2*target.Building.PortHalfWidth(target.Post));
                if (target.Ducked) return 0;
                if (target.Building.IsRoof(target.Post)) return VisibleArea(target.RoofRifle(tick)+ChestToCrown-target.Building.RoofRim);
                float height=target.Building.Fortification>=Structure.Fortified ? .16f : .35f;
                return target.Exposed ? HeadArea+width*height : HeadArea;
            }
            float front=Mathf.Abs(Vector2.Dot(line,target.Facing));
            float side=Mathf.Abs(Vector2.Dot(line,Vector2.Perpendicular(target.Facing)));
            if (stance==Stance.Prone)
                return front*FrontArea(stance)+side*(Skirmish.ProneRear*.28f+Skirmish.ProneFront*.53f);
            float chest=target.Chest(stance,tick);
            return ProjectedArea(front,side,FrontArea(chest),SideArea(stance,chest,float.PositiveInfinity));
        }

        static float ProjectedArea(float front,float side,float area,float profile) =>
            Mathf.Sqrt(Laws.Square(front*area)+Laws.Square(side*profile));

        static float SideArea(Stance stance,float chest,float visible)
        {
            float legs=Mathf.Max(0,chest-.54f);
            return (stance==Stance.Crouch ? .85f : .44f)*legs+
                .35f*Mathf.Clamp(visible-.29f,0,.64f)+.30f*Mathf.Min(visible,.29f);
        }

        const float ChestToHips=.46f;

        static float PosedChest(Battlefield map,Person p,Stance stance,int tick,float step)
        {
            float chest=p.Ducked ? .62f : p.Chest(stance,tick);
            if (stance==Stance.Stand) chest+=Mathf.Min(0,step)-p.ShoulderDrop(map);
            return chest;
        }

        internal static float ShelteredArea(Battlefield map,Person target,Vector3 from,Vector2 line,Stance stance,int tick,float full)
        {
            // Split rails alone have no shot mesh yet. Keep their directional screen until boards are traced.
            if (map.CrossesRail(target.Position,Vector2.ClampMagnitude(from.Ground()-target.Position,Person.ScreenReach)))
                return HeadArea;
            if (stance==Stance.Prone) return full;

            float step=stance==Stance.Stand ? target.FireStep(map) : 0;
            float height=PosedChest(map,target,stance,tick,step)+ChestToCrown;
            var foot=target.Position.World(BodyGround(map,target,step));
            var path=new ShotPath { Time=1, bodyHeight=height };
            path.Find(map,from,foot,from,foot);
            if (path.cutHeight>=height) return 0;
            if (path.cutHeight==0 && path.overhangs==null) return full;

            float visible=height-path.cutHeight;
            float area=VisibleArea(visible), profile=SideArea(stance,visible-ChestToCrown,visible);
            if (path.overhangs!=null)
                foreach (var shadow in path.overhangs)
                {
                    float lower=Mathf.Min(visible,height-shadow.x), upper=height-shadow.y;
                    if (lower<=upper) continue;
                    area-=VisibleArea(lower)-VisibleArea(upper);
                    profile-=SideArea(stance,lower-ChestToCrown,lower)-SideArea(stance,upper-ChestToCrown,upper);
                }
            float front=Vector2.Dot(line,target.Facing), side=Vector2.Dot(line,Vector2.Perpendicular(target.Facing));
            return Mathf.Min(full,ProjectedArea(front,side,area,profile));
        }

        // Solids rising from the foot share one crest. Keep disjoint shadows for windows and branches.
        void Shadow(float low,float high)
        {
            if (high<=cutHeight || low>=bodyHeight || low>=high) return;
            if (low<=cutHeight)
            {
                cutHeight=high;
                return;
            }
            overhangs??=new();
            for (int i=overhangs.Count-1;i>=0;i--)
            {
                var other=overhangs[i];
                if (low>other.y || high<other.x) continue;
                low=Mathf.Min(low,other.x);
                high=Mathf.Max(high,other.y);
                overhangs.RemoveAt(i);
            }
            overhangs.Add(new(low,Mathf.Min(high,bodyHeight)));
        }

        void ProjectBox(float x0,float y0,float z0,float x1,float y1,float z1)
        {
            float near=0,far=1;
            int face=-1;
            if (!Clip(start.x,delta.x,x0,x1,0,ref near,ref far,ref face) ||
                !Clip(start.z,delta.z,z0,z1,2,ref near,ref far,ref face) || far<=0) return;
            // A descending ray grazes the far edge, an ascending one the near edge.
            float bottom=y0-start.y,top=y1-start.y;
            Shadow(bottom/(bottom<0 ? near : far)-delta.y,top/(top>0 ? near : far)-delta.y);
        }

        internal static float HullArea(VehicleSpec vehicle,Vector2 facing,Vector2 line,Vector2 turret=default)
        {
            var plates=vehicle.Plates;
            if (plates==null) return 2*vehicle.HalfTrack*Skirmish.TorsoHeight(false,default);
            float Width(Bounds box,Vector2 axis) => box.size.z*Mathf.Abs(Vector2.Dot(axis,line))+
                box.size.x*Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(axis),line));
            var hull=plates.Hull;
            var top=plates.Turret;
            return Width(hull,facing)*hull.size.y+Width(top,turret==default ? facing : turret)*
                Mathf.Max(0,top.max.y-hull.max.y);
        }

        static float BodyGround(Battlefield map,Person p,float step) =>
            (p.Inside ? map.SightBase(p.Position,p.Building)+p.FloorHeight :
                p.SightGround(map,p.Position)+map.BoardLift(p.Position))+Mathf.Max(0,step);

        void CheckBody(Battlefield map,Person p,Vector3 from,Vector3 aim,Stance stance,int tick,Person lookout=null)
        {
            float step=stance==Stance.Stand ? p.FireStep(map) : 0;
            float ground=BodyGround(map,p,step);
            LocalRay(from,aim,p.Position,p.Facing,ground);
            var travel=aim-from;
            // Past the target, only real limbs can protrude into the bore.
            // A miss is checked along its actual path before the round is spent.
            bool beyond=MissDepth>0 && FootLane(lookout) && Vector2.Dot(p.Position-aim.Ground(),travel.Ground())>0;
            bool safety=lookout!=null && !p.Inside && !beyond;
            float away=(p.Position-from.Ground()).magnitude;
            float margin=safety ? Mathf.Min(.75f,.05f*away) : 0;
            if (MissDepth>0 && !beyond)
            {
                // Short misses reach full width first. A long miss climbs past the target.
                bool prone=stance==Stance.Prone;
                float front=prone ? Skirmish.ProneFront : stance==Stance.Crouch ? .46f : Skirmish.BodyGap*.5f;
                float rear=prone ? Skirmish.ProneRear : front;
                float height=prone ? ProneHeight : p.Chest(stance,tick)+ChestToCrown;
                if (MissRange>0)
                {
                    CheckFan(p,from,-rear,front,.345f,height);
                    return;
                }
                float span=Mathf.Max(.001f,travel.Ground().magnitude);
                float fall=span-MissDepth-Skirmish.ShortMiss(span);
                // Misses spread with the way ahead of the muzzle. In a room somebody often stands right beside or behind it.
                float ahead=lookout is { Fighting:true } ? Vector2.Dot(p.Position-from.Ground(),travel.Ground())/span : away;
                float fraction=Mathf.Clamp01((ahead+rear)/Mathf.Max(.001f,fall));
                float room=Stray*fraction;
                // Inside a house a miss ends on the floor the target stands on, not on the one below.
                float drop=lookout is { Fighting:true } ? 1+Mathf.Max(0,from.y-aim.y) :
                    Mathf.Max(0,Mathf.Max(from.y,aim.y)-map.CollisionFloor(aim.Ground()));
                var original=delta;
                delta*=1+MissDepth/span;
                if (StraightBox(-rear-room,-MissDepth*fraction,-.345f-room,front+room,height+drop*fraction,.345f+room))
                {
                    Contact=p;
                    return;
                }
                delta=original;
            }
            // The cone opens evenly from the muzzle to the patch where the misses land.
            float cone=safety && Stray>0 && MissDepth==0 ? Mathf.Min(1,away/Mathf.Max(.1f,travel.Ground().magnitude)) : 0;
            margin=Mathf.Max(margin,Stray*cone);
            // Art/rig.py plants the prone hips 23 cm behind the origin.
            // Art/people.py puts the sleeves outside the 44 cm chest.
            // A straight ray missing the safety box also misses the enclosed torso, arms and head.
            // Legs extend outside it. Curved shots still solve each part independently.
            bool straight=Bend.Equals(Vector3.zero);
            if (stance==Stance.Prone)
            {
                // Nearby sleeves can shift a handspan between release and impact.
                float room=margin>0 ? Mathf.Clamp(margin,.16f,.24f) : 0;
                // A passing shot above the whole body needs no limb tests.
                if (straight && !StraightBox(-Skirmish.ProneRear,.01f,-.31f-room,
                    Skirmish.ProneFront+room,ProneHeight,.31f+room)) return;
                // A low muzzle can skim a sleeve. Leave room beside the upper body
                // without denying a standing rifle a clean shot over it.
                if (room>0)
                {
                    Part(p,travel,p.Facing,new(-.34f-room,.02f,-.31f-room),
                        new(Skirmish.ProneFront+room,ProneHeight,.31f+room));
                    if (Contact!=null) return;
                }
                if (!straight || room==0)
                {
                    Part(p,travel,p.Facing,new(-.34f,.08f,-.21f),new(.25f,.41f,.21f));
                    Part(p,travel,p.Facing,new(.04f,.02f,-.31f),new(.28f,.36f,.31f));
                    Part(p,travel,p.Facing,new(.24f,ProneChin,-.14f),new(Skirmish.ProneFront,ProneHeight,.14f));
                }
                for (int side=-1;side<=1;side+=2)
                    Part(p,travel,p.Facing,new(-Skirmish.ProneRear,.01f,.17f*side-.1f),new(-.22f,.29f,.17f*side+.1f));
                return;
            }
            float chest=PosedChest(map,p,stance,tick,step);
            float hips=chest-ChestToHips;
            // Before release, leave room for dispersion and a step across the lane.
            // Keep the actual hit test, overhead clearance and prone profile exact.
            if (safety)
            {
                float width=Skirmish.BodyGap*.5f+margin;
                float top=chest+ChestToCrown;
                // A runner can rise while the burst is in flight. Reserve
                // headroom for that step and the low side of the dispersion cone.
                if (lookout.Team.Stats.MountedGun)
                {
                    if (p.Velocity.sqrMagnitude>1) top=Skirmish.TorsoHeight(true,Stance.Stand)+ChestToCrown;
                    top+=Mathf.Min(.3f,margin*.36f);
                }
                // The low side of that cone runs from the muzzle to the ground at the target's feet.
                if (cone>0) top+=Mathf.Max(0,aim.y-map.CollisionFloor(aim.Ground()))*cone;
                Part(p,travel,p.Facing,new(-width,.05f,-width),new(width,top,width));
                if (Contact!=null) return;
                // Only the legs can still block a straight safety ray, including a croucher's forward knee.
                if (straight && !StraightBox(-.46f,0,-.27f,.39f,Mathf.Max(.24f,hips+.06f),.3f)) return;
            }
            if (!safety || !straight)
            {
                Part(p,travel,p.Facing,new(-.16f,hips-.08f,-.22f),new(.19f,chest+.08f,.22f));
                Part(p,travel,p.Facing,new(-.09f,chest-.25f,-.31f),new(.21f,chest+.1f,.31f));
                Part(p,travel,p.Facing,new(-.09f,chest+.08f,-.14f),new(.21f,chest+ChestToCrown,.14f));
            }
            if (stance==Stance.Crouch)
            {
                Part(p,travel,p.Facing,new(-.18f,.07f,-.26f),new(.09f,hips,-.03f));
                Part(p,travel,p.Facing,new(-.46f,0,-.27f),new(.05f,.24f,-.08f));
                Part(p,travel,p.Facing,new(-.12f,hips-.16f,.03f),new(.36f,hips+.06f,.27f));
                Part(p,travel,p.Facing,new(.17f,0,.1f),new(.39f,hips,.3f));
            }
            else
                for (int side=-1;side<=1;side+=2)
                    Part(p,travel,p.Facing,new(.08f*side-.14f,0,.135f*side-.095f),
                        new(.08f*side+.14f,hips,.135f*side+.095f));
        }

        void CheckHull(Battlefield map,Person vehicle,Vector3 from,Vector3 aim)
        {
            var bed=vehicle.PhysicalBed(map);
            if (bed.Slope==Vector2.zero)
            {
                HullParts(vehicle,from,aim,bed.Height);
                return;
            }
            // Flatten the entire trajectory into the chassis frame, including
            // the curved part of rocket flight. Return the normal in world space.
            var bend=Bend;
            float before=Time;
            from.y-=Vector2.Dot(bed.Slope,from.Ground()-vehicle.Position);
            aim.y-=Vector2.Dot(bed.Slope,aim.Ground()-vehicle.Position);
            Bend.y-=Vector2.Dot(bed.Slope,bend.Ground());
            HullParts(vehicle,from,aim,bed.Height);
            Bend=bend;
            if (!anyHit && Time<before && Normal.y!=0)
                Normal=(Normal-bed.Slope.World(0)*Normal.y).normalized;
        }

        void HullParts(Person vehicle,Vector3 from,Vector3 aim,float ground)
        {
            var spec=vehicle.Team.Vehicle;
            var plates=spec.Plates;
            var axis=vehicle.Facing;
            if (plates==null)
            {
                var half=Routes.WreckSize(vehicle.Team);
                if (OrientedBox(from,aim,vehicle.Position,axis,ground,half.x,half.y,vehicle.Team.Stats.Eye)) Contact=vehicle;
                return;
            }
            LocalRay(from,aim,vehicle.Position,axis,ground);
            var low=plates.Envelope.min;
            var high=plates.Envelope.max;
            if (!Overlaps(low.x,low.y,low.z,high.x,high.y,high.z)) return;
            var travel=aim-from;
            for (int i=0;i<plates.Fixed.Length;i++)
            {
                var plate=plates.Fixed[i];
                int track=i-plates.FirstTrack;
                Part(vehicle,travel,axis,plate.min,plate.max,plates.FirstTrack<0 ? HullPart.None :
                    track==0 ? HullPart.LeftTrack : track==1 ? HullPart.RightTrack : HullPart.None);
            }
            if (plates.Cargo.size.y>0 && vehicle.Health!=Condition.Dead && vehicle.Payload>0)
                Part(vehicle,travel,axis,plates.Cargo.min,plates.Cargo.max);
            if (spec.Gun==null && !spec.Artillery) return;
            var pivot=vehicle.Position+axis*plates.Pivot.x+Vector2.Perpendicular(axis)*plates.Pivot.y;
            var turret=vehicle.TurretAxis;
            LocalRay(from,aim,pivot,turret,ground);
            Part(vehicle,travel,turret,plates.Turret.min,plates.Turret.max,HullPart.Turret);
        }

        void Part(Person actor,Vector3 travel,Vector2 axis,Vector3 low,Vector3 high,HullPart part=default)
        {
            if (!Intersects(low.x,low.y,low.z,high.x,high.y,high.z,out float enter,out int face)) return;
            Contact=actor;
            HitPart=part;
            Time=enter;
            if (!anyHit) SetNormal(travel,axis,face);
        }

        void LocalRay(Vector3 from,Vector3 aim,Vector2 center,Vector2 axis,float ground)
        {
            var across=Vector2.Perpendicular(axis);
            Vector3 Local(Vector3 p)
            {
                var offset=p.Ground()-center;
                return new(Vector2.Dot(offset,axis),p.y-ground,Vector2.Dot(offset,across));
            }
            start=Local(from);
            delta=Local(aim)-start;
        }

        bool OrientedBox(Vector3 from,Vector3 aim,Vector2 center,Vector2 axis,float ground,float halfLength,float halfWidth,float top,
            Structure wall=null,float grade=0,bool sightOnly=false)
        {
            LocalRay(from,aim,center,axis,ground);
            // Flatten the bag along its own grade. Rockets also accelerate
            // along that axis, so the vertical curve changes in this frame.
            float lift=Bend.y;
            if (grade!=0)
            {
                start.y-=grade*start.x;
                delta.y-=grade*delta.x;
                if (Bend.x!=0 || Bend.z!=0) lift+=Acceleration*grade*delta.x;
            }
            if (bodyHeight>0)
            {
                ProjectBox(-halfLength,0,-halfWidth,halfLength,top,halfWidth);
                return false;
            }
            if (sightOnly)
                return StraightBox(-halfLength,0,-halfWidth,halfLength,top,halfWidth);
            if (!Intersects(-halfLength,0,-halfWidth,halfLength,top,halfWidth,out float enter,out int face,lift)) return false;
            if (wall!=null && enter==Time && Wall!=null && Wall.Id<=wall.Id) return false;
            Time=enter;
            if (!anyHit) SetNormal(aim-from,axis,face,grade,lift);
            return true;
        }

        void SetNormal(Vector3 travel,Vector2 axis,int face,float grade=0,float lift=0)
        {
            if (face<0) Normal=-(travel+Bend*(1-2*Time)).normalized;
            else if (face==1) Normal=grade==0 ? VerticalNormal(Time) :
                (-grade*axis).World(1).normalized*-Mathf.Sign(delta.y+lift*(1-2*Time));
            else Normal=(face==0 ? axis : Vector2.Perpendicular(axis)).World(0)*-Mathf.Sign(delta[face]);
        }

        // Keep the IL2CPP class-initialization check out of every ray clip.
        static class Fixtures
        {
            internal static readonly (Vector2 at,Vector2 axis,float half)[] Rim=NestRim();
            internal static readonly Vector2[] Arch=BarrelProfile();
        }

        // Art/works.py nest: four courses along eight chords. Join only the
        // shared ends of the bags so the two rear ends stay open.
        internal const float NestRadius=1.491f, NestTurn=.599f;
        static (Vector2,Vector2,float)[] NestRim()
        {
            var runs=new (Vector2,Vector2,float)[8];
            float join=Battlefield.BagHalfWidth*BattleMath.Tan(NestTurn*.5f);
            Vector2 End(int i) => new Vector2(BattleMath.Sin((i-4)*NestTurn),BattleMath.Cos((i-4)*NestTurn))*NestRadius;
            for (int i=0;i<runs.Length;i++)
            {
                var a=End(i);
                var b=End(i+1);
                var axis=(b-a).normalized;
                if (i>0) a-=axis*join;
                if (i+1<runs.Length) b+=axis*join;
                runs[i]=((a+b)*.5f,axis,(b-a).magnitude*.5f);
            }
            return runs;
        }

        void Trace(Battlefield map,Structure b,Vector3 from,Vector3 to)
        {
            if (b.Cleared) return;
            if (!b.Walled && b.Ring) return; // Open trench ring.
            float ground=b.SightMap==map ? b.Foundation : map.Natural(b.Center);
            start=b.ToLocal(from.Ground()).World(from.y-ground);
            delta=b.ToLocal(to.Ground()).World(to.y-ground)-start;
            bool straight=Bend.Equals(Vector3.zero);
            // A house of the city is a plan until something comes near its walls.
            if (b.City!=null && !Near(b)) return;
            var shell=b.Shell;
            if (b.Collapsed)
            {
                if (!Blocks(map,b,b.Fallen,straight) && !anyHit && Wall==b) Material=CoverMaterial.Stone;
                return;
            }
            if (shell==null)
            {
                TraceEmplacement(b,from,to,ground);
                if (!anyHit && Wall==b && b.Bunker) Material=CoverMaterial.Stone;
                return;
            }
            if (Blocks(map,b,b.WallBlocks,straight)) return;
            if (!anyHit && Wall==b)
            {
                // The projecting floor timber shares the wall's survey.
                var p=start+delta*(Time*(Bend.x!=0 || Bend.z!=0 ? 1-Acceleration*(1-Time) : 1));
                Material=Mathf.Abs(p.x)>b.Half.x+.001f || Mathf.Abs(p.z)>b.Half.y+.001f ?
                    CoverMaterial.Timber : CoverMaterial.Stone;
            }
            float masonry=Time;
            if (Blocks(map,b,b.FloorBlocks,straight) || Blocks(map,b,shell.rooms,straight) ||
                Blocks(map,b,b.Furniture,straight) ||
                b.Fortification>0 && Blocks(map,b,shell.bags,straight) ||
                b.Fortification>=Structure.Fortified && Blocks(map,b,shell.boards,straight)) return;
            DoorAndRoof(b,masonry);
        }

        bool Near(Structure b)
        {
            const float eaves=.3f;
            foreach (var part in b.City.Parts)
                if (Overlaps(part.xMin-eaves,0,part.yMin-eaves,part.xMax+eaves,b.Height,part.yMax+eaves)) return true;
            return false;
        }

        void TraceEmplacement(Structure b,Vector3 from,Vector3 to,float ground)
        {
            const float top=1.3f;
            var h=b.Half;
            if (b.Nest)
            {
                const float rim=4*.271f;
                if (!Overlaps(-h.x,0,-h.y,h.x,rim,h.y)) return;
                const float width=Battlefield.BagHalfWidth;
                foreach (var run in Fixtures.Rim)
                {
                    var axis=(b.ToWorld(run.axis)-b.Center).normalized;
                    if (!OrientedBox(from,to,b.ToWorld(run.at),axis,ground,run.half,width,rim,b)) continue;
                    Wall=b;
                    Contact=null;
                    if (anyHit) return;
                }
            }
            else
            {
                // The slits recess into the earth return in Art/works.py.
                const float back=BunkerBack, face=BunkerFace;
                float rear=-h.y;
                if (b.LinkedEntrance)
                {
                    // Recess only the rear doorway. Keep a solid return behind the firing ports.
                    float jamb=.54f, throat=rear+.45f;
                    if (Box(b,-h.x,-1,rear,-jamb,top,throat) || Box(b,jamb,-1,rear,h.x,top,throat) ||
                        Box(b,-jamb,.923f,rear,jamb,top,throat)) return;
                    rear=throat;
                }
                if (Box(b,-h.x,-1,rear,h.x,top,back) ||
                    Box(b,-h.x,-1,back,h.x,.68f,face) ||
                    Box(b,-h.x,.88f,back,h.x,top,face)) return;
                float left=-h.x;
                for (int i=0;i<3;i++)
                {
                    float x=b.ToLocal(b.Post(i)).x, w=b.PortHalfWidth(i);
                    if (Box(b,left,.68f,back,x-w,.88f,face)) return;
                    left=x+w;
                }
                Box(b,left,.68f,back,h.x,.88f,face);
            }
        }

        void DoorAndRoof(Structure b,float masonry)
        {
            var h=b.Half;
            if (b.City!=null)
            {
                // A steel door in the frame. Roof, stair head and breast walls are among the walls and floors.
                var at=b.Entry;
                if (b.DoorRemains && Box(b,at.x-b.DoorHalfWidth,b.Floor,at.y,at.x+b.DoorHalfWidth,b.Floor+b.DoorHeight,at.y+.05f)) return;
                if (Time<masonry) Material=default;
                return;
            }
            if (b.DoorRemains)
            {
                // EntryDoor: the sliding leaves have a firing sash in each half.
                float w=b.DoorHalfWidth, z=-h.y, y=b.Floor;
                if (b.HasPorch)
                {
                    if (Box(b,-w,y,z,w,y+b.DoorHeight,z+.06f)) return;
                }
                else
                {
                    if (Box(b,-w,y,z,w,y+.88f,z+.06f) ||
                        Box(b,-w,y+1.78f,z,w,y+b.DoorHeight,z+.06f)) return;
                    for (int side=-1;side<=1;side+=2)
                    {
                        float x=b.DoorSashX*side;
                        if (Box(b,side<0 ? -w : 0,y+.88f,z,x-.35f,y+1.78f,z+.06f) ||
                            Box(b,x+.35f,y+.88f,z,side<0 ? 0 : w,y+1.78f,z+.06f)) return;
                    }
                }
            }
            // Bags, shutters and doors that precede the wall absorb the strike.
            if (Time<masonry) Material=default;
            Roof(b);
        }

        // Test the surface at the actual contact, including overhangs. Looking down from
        // above the whole house would mistake an impact inside for a hit on its roof.
        internal static bool OnRoof(Structure b,Vector3 point)
        {
            if (b.City!=null) return !b.Collapsed && point.y>b.Floor+1 && OnTop(b.FloorBlocks,point) && !Under(b.FloorBlocks,point);
            if (!b.RoofRemains || point.y<b.Eaves-.7f) return false;
            var path=new ShotPath { start=point+Vector3.up*PanelMargin,delta=Vector3.down*(2*PanelMargin),Time=1 };
            path.Roof(b,skinOnly:true);
            // Domes and the upper courses of towers are boxes in the shell survey.
            return path.Wall!=null && path.Time>0 || OnTop(b.WallBlocks,point,b.Eaves);
        }

        // A deck of a city house lies open to the sky where no other is above it, or where a hole in that one is.
        static bool Under(float[] decks,Vector3 point)
        {
            for (int i=0;i<decks.Length;i+=6)
                if (decks[i+1]>point.y+1 && point.x>decks[i] && point.x<decks[i+3] && point.z>decks[i+2] && point.z<decks[i+5]) return true;
            return false;
        }

        internal static bool OnTop(float[] blocks,Vector3 point,float bottom=float.MinValue)
        {
            for (int i=0;i<blocks.Length;i+=6)
                if (blocks[i+1]>=bottom && Mathf.Abs(blocks[i+4]-point.y)<=PanelMargin &&
                    point.x>=blocks[i] && point.x<=blocks[i+3] && point.z>=blocks[i+2] && point.z<=blocks[i+5]) return true;
            return false;
        }

        void Roof(Structure b,bool skinOnly=false)
        {
            var h=b.Half;
            // Apartment upper volumes are in the masonry survey above the playable floors.
            if (!b.RoofRemains || b.Tower || b.City!=null) return;
            float beforeRoof=Time;
            float eaves=b.Eaves;
            if (!b.HasTerrace)
            {
                if (!Overlaps(-h.x-1.12f,eaves-.7f,-h.y-1.12f,h.x+1.12f,eaves+3.4f,h.y+1.12f)) return;
                if (b.Desert && FlatRoofs.TryGetValue(b.Model,out var flat))
                {
                    FlatRoof(b,eaves,flat.lost,flat.low,flat.high,skinOnly);
                    if (Time<beforeRoof) Material=default;
                    return;
                }
                switch (b.Model)
                {
                    // Principal skins and torn corners from Art/district.py.
                    case "Farm": case "Mill": Gable(b,false,eaves,7.135f,3.13f,5.74f,h.x+.31f,.95f); break;
                    case "Barn": Gable(b,false,eaves,5.085f,3.61f,3.4f,4.175f,1.6f); break;
                    case "Hangar": Gable(b,true,eaves,5.54f,4.4f,3.78f,6.635f,1.9f); break;
                    // Art/parish.py and highstreet.py use both ridge directions.
                    case "Chapel": case "Lodge":
                        float over=b.Model=="Lodge" ? .548f : .26f;
                        float rise=b.Model=="Lodge" ? 2.964f : 2.57f;
                        Gable(b,true,eaves,eaves+rise+.09f,h.x+over,eaves+.09f-over*rise/h.x,h.y+over,0);
                        break;
                    case "Bakery": Gable(b,false,eaves,4.703f,h.y+.296f,eaves-.088f,h.x+.27f,0); break;
                    case "Inn": Gable(b,true,eaves,8.5f,h.x+.33f,eaves+.1f,h.y+.318f,-.221f); break;
                    case "TownHall": Hip(b,Span(h.x+.243f,h.y+.29f),eaves+.122f,Span(2.46f,.71f),7.005f,b.Damaged); break;
                    case "Drapers": Hip(b,Span(h.x+.24f,h.y+.25f),eaves+.102f,Span(h.x-.514f,h.y-.504f),7.402f,b.Damaged); break;
                    case "Schoolhouse":
                        var edge=h+Vector2.one*.34f;
                        if (!b.Damaged) Hip(b,Span(edge.x,edge.y),eaves-.047f,Span(1.4f,.036f),5);
                        else
                        {
                            if (Hip(b,Rect.MinMaxRect(-edge.x,0,edge.x,edge.y),eaves-.047f,Rect.MinMaxRect(-1.4f,0,1.4f,.06f),5)) return;
                            Hip(b,Rect.MinMaxRect(-edge.x,-edge.y,.22f,0),eaves-.047f,Rect.MinMaxRect(-1.4f,-.06f,.62f,0),5);
                        }
                        break;
                    case "Creamery":
                        var half=h+Vector2.one*.19f;
                        if (!b.Damaged) Hip(b,Span(half.x,half.y),eaves,Span(half.x-.71f,half.y-.47f),eaves+.43f);
                        else
                        {
                            if (Hip(b,Rect.MinMaxRect(-half.x,-half.y,0,half.y),eaves,
                                Rect.MinMaxRect(.71f-half.x,.47f-half.y,0,half.y-.47f),eaves+.43f)) return;
                            Hip(b,Rect.MinMaxRect(0,-.23f,half.x,half.y),eaves,
                                Rect.MinMaxRect(0,.24f,half.x-.71f,half.y-.47f),eaves+.43f);
                        }
                        break;
                    case "Smithy":
                        float stop=b.Damaged ? .73f : h.x+.18f;
                        if (Sheet(b,h.x+.18f,stop,-h.y-.45f,eaves+.07f,-1.77f,eaves+.44f)) return;
                        if (Sheet(b,h.x+.18f,stop,-1.77f,eaves+.44f,.74f,eaves+1.69f)) return;
                        Sheet(b,h.x+.18f,h.x+.18f,.74f,eaves+1.69f,h.y+.27f,eaves+.07f);
                        break;
                    case "LoomWorks":
                        float pitch=(h.y+.12f)*2/3;
                        for (int i=0;i<3;i++)
                        {
                            float z=-h.y-.12f+i*pitch;
                            if (Sheet(b,h.x+.16f,b.Damaged && i==0 ? 0 : h.x+.16f,z,eaves+1.502f,z+pitch,eaves+.104f)) return;
                        }
                        break;
                    case "GoodsHall": Barrel(b,eaves); break;
                    default: RoofBox(b,-h.x,eaves,-h.y,h.x,b.Floor+b.Overhead,h.y); break;
                }
                if (Time<beforeRoof) Material=default;
                return;
            }

            // Both terrace kits repeat the upper storey's stairwell. The
            // generated residential slab projects nine centimetres beyond it.
            float roof=b.Floor+b.Overhead;
            var well=Architecture.Stairwell;
            var deck=b.Plan==null ? h+Vector2.one*.09f : h;
            float baseY=b.Plan==null ? roof-.3f : eaves;
            if (Bend.Equals(Vector3.zero) &&
                !StraightBox(-deck.x,Mathf.Min(baseY,roof-b.Pitch)-bodyHeight,-deck.y,deck.x,roof+FlatParapet,deck.y)) return;
            if (RoofBox(b,-deck.x,baseY,-deck.y,well.xMin,roof,deck.y) ||
                RoofBox(b,well.xMax,baseY,-deck.y,deck.x,roof,deck.y) ||
                RoofBox(b,well.xMin,baseY,-deck.y,well.xMax,roof,well.yMin) ||
                RoofBox(b,well.xMin,baseY,well.yMax,well.xMax,roof,deck.y) || skinOnly) return;
            // DistrictArchitecture.Flight leaves the underside open.
            if (Overlaps(well.xMin,roof-b.Pitch,well.yMin,well.xMax,roof+.025f,well.yMax))
            {
                int steps=Architecture.Steps;
                float run=well.height/steps;
                for (int i=0;i<steps;i++)
                {
                    float front=well.yMin+i*run, y=roof-i*(b.Pitch/steps);
                    if (Box(b,well.xMin,y-.132f,front,well.xMax,y+.025f,front+run)) return;
                }
            }
            for (int side=-1;side<=1;side+=2)
            {
                const float width=Structure.ParapetWidth;
                float loss=b.ParapetLoss(side);
                if (Box(b,-h.x,roof,side<0 ? -h.y : h.y-width,h.x-loss,roof+FlatParapet,side<0 ? -h.y+width : h.y) ||
                    Box(b,side<0 ? h.x-width : -h.x,roof,-h.y+loss,side<0 ? h.x : -h.x+width,roof+FlatParapet,h.y)) return;
            }
            if (Time<beforeRoof) Material=CoverMaterial.Stone;
        }

        static Rect LostCorner(string model,float x,float z)
        {
            var plan=Architecture.Find(model);
            return Rect.MinMaxRect(x,-plan.z,plan.x,z);
        }

        // Red Salt's flat roofs: the corner each loses to damage, then the stair head if it has one.
        // Measured from the Salt models. Washing, tanks and awnings stop nothing.
        internal static readonly Dictionary<string,(Rect lost,Vector3 low,Vector3 high)> FlatRoofs=new()
        {
            ["Farm"]=(Rect.MinMaxRect(.95f,-2.85f,2.845f,-.35f),default,default),
            ["Mill"]=(Rect.MinMaxRect(.95f,-2.85f,3.1f,-.35f),default,default),
            ["Barn"]=(Rect.MinMaxRect(1.6f,-3.37f,3.9f,0),default,default),
            ["Lodge"]=(LostCorner("Lodge",.46f,.42f),new(.48f,3.37f,.73f),new(2.54f,5.17f,2.47f)),
            ["Bakery"]=(LostCorner("Bakery",.52f,0),default,default),
            ["Smithy"]=(LostCorner("Smithy",.73f,.74f),default,default),
            ["Inn"]=(LostCorner("Inn",0,-.221f),new(-2.84f,6,.41f),new(-.68f,7.94f,2.45f)),
            ["LoomWorks"]=(LostCorner("LoomWorks",0,-2.123f),default,default),
            ["Schoolhouse"]=(LostCorner("Schoolhouse",.22f,0),default,default),
            ["Creamery"]=(LostCorner("Creamery",0,-.23f),default,default)
        };
        internal const float FlatDeck=.25f, FlatParapet=.86f;

        void FlatRoof(Structure b,float eaves,Rect lost,Vector3 low,Vector3 high,bool skinOnly)
        {
            const float thick=.25f;
            var h=b.Half;
            float deck=eaves+FlatDeck, rim=deck+FlatParapet;
            if (high!=low && RoofBox(b,low.x,low.y,low.z,high.x,high.y,high.z)) return;
            if (!b.Damaged) lost=default;
            if (BoxAround(b,lost,-h.x,eaves,-h.y,h.x,deck,h.y,0) || skinOnly ||
                BoxAround(b,lost,-h.x,deck,-h.y,h.x,rim,thick-h.y) || BoxAround(b,lost,-h.x,deck,h.y-thick,h.x,rim,h.y) ||
                BoxAround(b,lost,-h.x,deck,thick-h.y,thick-h.x,rim,h.y-thick)) return;
            BoxAround(b,lost,h.x-thick,deck,thick-h.y,h.x,rim,h.y-thick);
        }

        bool RoofBox(Structure b,float x0,float y0,float z0,float x1,float y1,float z1,int first=0)
        {
            for (int i=first;i>=0 && i<b.FractureCount;i++)
            {
                var hit=b.Fracture(i);
                if (!hit.OnRoof || !hit.Opened) continue;
                var cut=hit.Opening(b);
                var lo=cut.min;
                var hi=cut.max;
                if (lo.y>=y1 || hi.y<=y0 || lo.x>=x1 || hi.x<=x0 || lo.z>=z1 || hi.z<=z0) continue;
                return BoxAround(b,Rect.MinMaxRect(lo.x,lo.z,hi.x,hi.z),x0,y0,z0,x1,y1,z1,i+1);
            }
            return Box(b,x0,y0,z0,x1,y1,z1);
        }

        // What is left of one slab around a lost corner or an opening. Keep even a narrow strip between holes.
        bool BoxAround(Structure b,Rect lost,float x0,float y0,float z0,float x1,float y1,float z1,int next=-1)
        {
            float left=Mathf.Max(x0,lost.xMin), right=Mathf.Min(x1,lost.xMax);
            float front=Mathf.Max(z0,lost.yMin), back=Mathf.Min(z1,lost.yMax);
            float trim=next>0 ? 0 : .02f;
            if (left>=right || front>=back) return RoofBox(b,x0,y0,z0,x1,y1,z1,next);
            return left-x0>trim && RoofBox(b,x0,y0,z0,left,y1,z1,next) ||
                x1-right>trim && RoofBox(b,right,y0,z0,x1,y1,z1,next) ||
                front-z0>trim && RoofBox(b,left,y0,z0,right,y1,front,next) ||
                z1-back>trim && RoofBox(b,left,y0,back,right,y1,z1,next);
        }

        void Gable(Structure b,bool acrossX,float eaves,float ridge,float run,float lip,float span,float torn)
        {
            var h=b.Half;
            float end=acrossX ? h.y : h.x, wall=acrossX ? h.x : h.y;
            float startOfRoof=b.Model=="Inn" ? -h.y-1.112f : -span;
            var ridgeSpan=new Vector2(startOfRoof,span);
            if (b.Damaged && torn!=0)
            {
                if (b.Model=="Inn") ridgeSpan.x=torn;
                else ridgeSpan.y=torn;
            }
            Vector3 P(float across,float y,float along) =>
                acrossX ? new Vector3(across,y,along) : new Vector3(along,y,across);
            for (int side=-1;side<=1;side+=2)
            {
                bool lost=b.Damaged && side==(acrossX ? 1 : -1);
                float front=lost ? ridgeSpan.x : startOfRoof, back=lost ? ridgeSpan.y : span;
                // The parish roofs lose individual courses, starting below the ridge.
                int courses=!lost ? 1 : b.Model switch { "Bakery"=>9, "Lodge" or "Chapel"=>8, _=>1 };
                for (int i=0;i<courses;i++)
                {
                    if (courses==8 && i>=2) front=-1.68f+.286f*i+.21f*BattleMath.Sin(i*17);
                    if (courses==9 && i>=3) back=1.37f-i*.144f+.18f*BattleMath.Cos(i*3);
                    float u=i/(float)courses,v=(i+1)/(float)courses;
                    float x=side*run*u,y=Mathf.Lerp(ridge,lip,u),x1=side*run*v,y1=Mathf.Lerp(ridge,lip,v);
                    if (Panel(b,P(x,y,front),P(x1,y1,front),P(x1,y1,back),P(x,y,back),i==0 ? ridgeSpan : default)) return;
                }
                for (int sign=-1;sign<=1;sign+=2)
                {
                    float z=b.Model=="Inn" ? sign<0 ? -end-1.013f : end+.219f : sign*end;
                    if (z<front || z>back) continue;
                    float head=Mathf.Max(eaves,Mathf.Lerp(ridge,lip,wall/run));
                    if (Panel(b,P(0,eaves,z),P(0,ridge,z),P(side*wall,head,z),P(side*wall,eaves,z))) return;
                }
            }
        }

        static Rect Span(float x,float z) => Rect.MinMaxRect(-x,-z,x,z);

        bool Hip(Structure b,Rect edge,float bottom,Rect crown,float top,bool torn=false)
        {
            if (RoofBox(b,crown.xMin,top-.12f,crown.yMin,crown.xMax,top,crown.yMax)) return true;
            for (int side=0;side<=1;side++)
            {
                // The front and right skins meet at the lost corner.
                float end=torn && side==0 ? .61f : 1;
                float begin=torn && side==1 ? .4f : 0;
                if (Panel(b,Low(0,side),Low(end,side),High(end,side),High(0,side))) return true;
                if (Panel(b,Low(side,begin),Low(side,1),High(side,1),High(side,begin))) return true;
            }
            return false;
            Vector3 Low(float x,float z) => new(edge.x+x*edge.width,bottom,edge.y+z*edge.height);
            Vector3 High(float x,float z) => new(crown.x+x*crown.width,top,crown.y+z*crown.height);
        }

        // Art/industry.py spans the forge and the three sawtooth bays with
        // sheets across X. Only the standing ends have a triangular return.
        bool Sheet(Structure b,float left,float right,float z,float y,float z1,float y1)
        {
            if (Panel(b,new(-left,y,z),new(right,y,z),new(right,y1,z1),new(-left,y1,z1))) return true;
            float bottom=b.Plan.top;
            for (int side=-1;side<=1;side+=2)
            {
                float x=side*b.Half.x;
                if (x<=right && Panel(b,new(x,bottom,z),new(x,y,z),new(x,y1,z1),new(x,bottom,z1))) return true;
            }
            return false;
        }

        static Vector2[] BarrelProfile()
        {
            const int segments=16;
            var points=new Vector2[segments];
            for (int i=0;i<points.Length;i++)
            {
                float angle=(i-7)*(Mathf.PI/segments);
                points[i]=new Vector2(BattleMath.Sin(angle),BattleMath.Cos(angle));
            }
            return points;
        }

        void Barrel(Structure b,float eaves)
        {
            float width=b.Half.x+.15f, end=b.Half.y+.135f;
            float x=-width,y=eaves+.054f;
            var arch=Fixtures.Arch;
            for (int i=0;i<arch.Length;i++)
            {
                float x1=width*arch[i].x, y1=eaves+1.99f*arch[i].y+.054f;
                float front=b.Damaged && i>=9 ? -2.73f+i%3*.66f : -end;
                if (Panel(b,new(x,y,front),new(x1,y1,front),new(x1,y1,end),new(x,y,end))) return;
                for (int side=-1;side<=1;side+=2)
                {
                    float z=side*b.Half.y;
                    float scale=b.Damaged && side<0 && i>=8 ? .19f : 1;
                    if (Panel(b,new(x*scale,eaves,z),new(x*scale,y,z),new(x1*scale,y1,z),new(x1*scale,eaves,z))) return;
                }
                x=x1;
                y=y1;
            }
        }

        internal const float PanelMargin=.0001f; // 0.1 mm for world-to-local rounding at distant roofs.

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool BeyondEdge(Vector3 u,Vector3 v,Vector3 p,Vector3 normal)
        {
            // Signed area grows with edge length. Keep the same margin on short edges.
            var edge=v-u;
            float area=Vector3.Dot(Vector3.Cross(edge,p-u),normal);
            return area < -PanelMargin && area*area > PanelMargin*PanelMargin*edge.sqrMagnitude;
        }

        void ProjectMesh(CoverMesh mesh,Vector3 up,Vector3 margin)
        {
            // In pitched model space the whole fan can spread across all three axes.
            var low=Vector3.Max(up,Vector3.zero)*bodyHeight+margin;
            var high=Vector3.Max(-up,Vector3.zero)*bodyHeight+margin;
            for (int index=0;index<mesh.Nodes.Length;)
            {
                ref readonly var node=ref mesh.Nodes[index++];
                var a=node.low-low;
                var b=node.high+high;
                if (!StraightBox(a.x,a.y,a.z,b.x,b.y,b.z))
                {
                    index=node.next;
                    continue;
                }
                for (int i=node.first;i<node.end;i++)
                {
                    ref readonly var face=ref mesh.Triangles[i];
                    ProjectPanel(null,face.a,face.b,face.c,face.c,face.normal,up);
                }
            }
        }

        // On a panel, inverse distance 1/t = k + m*h. Multiplying each edge test by
        // 1/t leaves a linear inequality in target height, even for a pitched model.
        void ProjectPanel(Structure b,Vector3 a,Vector3 c,Vector3 d,Vector3 e,Vector3 n,Vector3 up)
        {
            float gap=Vector3.Dot(a-start,n);
            if (gap==0)
            {
                // A muzzle on the panel hits at t=0 unless the entire fan is coplanar.
                if ((Vector3.Dot(delta,n)!=0 || Vector3.Dot(up,n)!=0) &&
                    !BeyondEdge(a,c,start,n) && !BeyondEdge(c,d,start,n) &&
                    (b==null || !BeyondEdge(d,e,start,n)) && !BeyondEdge(e,a,start,n) &&
                    (b==null || n.y==0 || !b.RoofGap(start))) cutHeight=bodyHeight;
                return;
            }
            float k=Vector3.Dot(delta,n)/gap,m=Vector3.Dot(up,n)/gap;
            float low=cutHeight,high=bodyHeight;
            var origin=start;
            var ray=delta;
            bool Edge(Vector3 u,Vector3 v)
            {
                var edge=v-u;
                var inward=Vector3.Cross(n,edge);
                float distance=Vector3.Dot(origin-u,inward)+PanelMargin*Mathf.Max(1,edge.magnitude);
                return Above(Vector3.Dot(ray,inward)+k*distance,Vector3.Dot(up,inward)+m*distance,ref low,ref high);
            }
            if (!Above(k-1,m,ref low,ref high) || !Edge(a,c) || !Edge(c,d) ||
                b!=null && !Edge(d,e) || !Edge(e,a)) return;
            if (b!=null && n.y!=0 && b.FractureCount>0)
                RoofShadow(b,low,high,k,m,0);
            else Shadow(low,high);
        }

        static bool Above(float offset,float slope,ref float low,ref float high)
        {
            if (slope>0) low=Mathf.Max(low,-offset/slope);
            else if (slope<0) high=Mathf.Min(high,-offset/slope);
            else return offset>=0;
            return low<high;
        }

        void RoofShadow(Structure b,float low,float high,float k,float m,int first)
        {
            for (int i=first;i<b.FractureCount;i++)
            {
                var hit=b.Fracture(i);
                if (!hit.OnRoof || !hit.Opened) continue;
                var hole=hit.Opening(b);
                float bottom=low,top=high;
                for (int j=0;j<3;j++)
                {
                    float u=start[j]-hole.min[j],v=hole.max[j]-start[j],lift=j==1 ? 1 : 0;
                    if (!Above(u*k+delta[j],u*m+lift,ref bottom,ref top) ||
                        !Above(v*k-delta[j],v*m-lift,ref bottom,ref top)) break;
                    if (j<2) continue;
                    if (bottom>low) RoofShadow(b,low,bottom,k,m,i+1);
                    if (top<high) RoofShadow(b,top,high,k,m,i+1);
                    return;
                }
            }
            Shadow(low,high);
        }

        // Intersect a convex face in model space. A rising shot can miss
        // the near end of a slope and still strike it on the way down.
        bool Panel(Structure b,Vector3 a,Vector3 c,Vector3 d,Vector3 e,Vector2 ridgeSpan=default,Vector3 normal=default)
        {
            var n=b==null ? normal : Vector3.Cross(c-a,d-a).normalized;
            if (bodyHeight>0)
            {
                ProjectPanel(b,a,c,d,e,n,Vector3.up);
                return false;
            }
            float k=Bend.x!=0 || Bend.z!=0 ? -Acceleration : 0;
            var bend=b==null ? Bend : new Vector3(delta.x*k,Bend.y,delta.z*k);
            float gap=Vector3.Dot(a-start,n), rise=Vector3.Dot(delta+bend,n), curve=Vector3.Dot(bend,n);
            float first,second;
            if (curve==0)
            {
                if (rise==0) return false;
                first=second=gap/rise;
            }
            else
            {
                float disc=rise*rise-4*curve*gap;
                if (disc<0) return false;
                float root=(rise+Mathf.Sign(rise)*Mathf.Sqrt(disc))*.5f;
                if (root==0) return false;
                first=gap/root;
                second=root/curve;
                if (first>second) (first,second)=(second,first);
            }
            for (int i=0;i<(first==second ? 1 : 2);i++)
            {
                float t=i==0 ? first : second;
                if (t<after) continue;
                if (t>Time || t==Time && Wall!=null && (b==null || Wall.Id<=b.Id)) return false;
                var p=start+(delta+bend*(1-t))*t;
                if (BeyondEdge(a,c,p,n) || BeyondEdge(c,d,p,n) || b!=null && BeyondEdge(d,e,p,n) || BeyondEdge(e,a,p,n)) continue;
                if (b!=null && n.y!=0 && b.RoofGap(p)) continue;
                float incidence=rise-2*t*curve;
                if (ridgeSpan.x<ridgeSpan.y)
                {
                    int across=a.z==e.z ? 2 : 0;
                    float along=p[2-across];
                    // Both pitches still own their common endpoint within the edge tolerance.
                    bool shared=along>=ridgeSpan.x-PanelMargin && along<=ridgeSpan.y+PanelMargin;
                    // Neither slope extends past the joint. A parallel shot has
                    // no crossing-time error, even one float off the seam.
                    bool tie=Mathf.Abs(p[across])<=Mathf.Abs(delta[across])*.000001f;
                    if (shared && !tie && p[across]*c[across]<0) continue;
                    if (shared && tie && !anyHit && delta[across]*c[across]>0)
                    {
                        // Keep a crest contact from either face with the incoming slope's normal.
                        n[across]=-n[across];
                        incidence=Vector3.Dot(delta+bend*(1-2*t),n);
                    }
                }
                Time=t;
                Contact=null;
                Wall=b;
                if (b==null)
                {
                    Ground=true;
                    Normal=n*-Mathf.Sign(incidence);
                    return true;
                }
                if (anyHit) return true;
                Normal=(b.ToWorld(n.Ground())-b.Center).World(n.y).normalized*-Mathf.Sign(incidence);
                return false;
            }
            return false;
        }

        // Consecutive jambs and sills share a wall plane. Bound them once in
        // model space, retaining the original box order for equal-time hits.
        internal readonly struct Course
        {
            internal readonly Vector3 Low,High;
            internal readonly int End,Skip;

            internal Course(float[] boxes,int first)
            {
                var lo=new Vector3(boxes[first],boxes[first+1],boxes[first+2]);
                var hi=new Vector3(boxes[first+3],boxes[first+4],boxes[first+5]);
                bool sameX=true,sameZ=true;
                int i=first+6;
                for (;i<boxes.Length;i+=6)
                {
                    sameX&=boxes[i]==lo.x && boxes[i+3]==hi.x;
                    sameZ&=boxes[i+2]==lo.z && boxes[i+5]==hi.z;
                    if (!sameX && !sameZ) break;
                    lo=Vector3.Min(lo,new Vector3(boxes[i],boxes[i+1],boxes[i+2]));
                    hi=Vector3.Max(hi,new Vector3(boxes[i+3],boxes[i+4],boxes[i+5]));
                }
                Low=lo;
                High=hi;
                End=i;
                Skip=0;
            }

            internal Course(in Course left,in Course right,int skip)
            {
                Low=Vector3.Min(left.Low,right.Low);
                High=Vector3.Max(left.High,right.High);
                End=right.End;
                Skip=skip;
            }
        }

        bool Blocks(Battlefield map,Structure b,float[] blocks,bool straight)
        {
            // A straight segment intersects a box only if it intersects its
            // enclosing course. Keep both roots of every curved shot untouched.
            if (blocks.Length==0) return false;
            // Moving observers often hit the same jamb again. Retest only against the
            // live set of boxes, so a breach or an aliased hint cannot hide an opening.
            if (anyHit && straight && panelEnd>0 && panelEnd<=blocks.Length &&
                BlockRange(b,blocks,panelEnd-6,panelEnd,true)) return true;
            if (straight && blocks.Length>6 && (b.City?.Courses ?? map.Courses).TryGetValue(blocks,out var courses) && courses!=null)
            {
                int first=0;
                for (int i=0;i<courses.Length;)
                {
                    ref readonly var course=ref courses[i++];
                    var lo=course.Low;
                    var hi=course.High;
                    if (course.End==first+6 || StraightBox(lo.x,lo.y-bodyHeight,lo.z,hi.x,hi.y,hi.z))
                    {
                        if (course.Skip!=0) continue; // Descend in source order.
                        if (BlockRange(b,blocks,first,course.End,anyHit)) return true;
                    }
                    else if (course.Skip!=0) i=course.Skip;
                    first=course.End;
                }
                return false;
            }
            return BlockRange(b,blocks,0,blocks.Length,straight && anyHit);
        }

        bool BlockRange(Structure b,float[] blocks,int first,int end,bool ray)
        {
            for (int i=first;i<end;i+=6)
            {
                if (ray)
                {
                    if (!StraightBox(blocks[i],blocks[i+1],blocks[i+2],blocks[i+3],blocks[i+4],blocks[i+5])) continue;
                    panelEnd=i+6;
                    solid=new Solid(b,blocks,i);
                    Wall=b;
                    return true;
                }
                if (Box(b,blocks[i],blocks[i+1],blocks[i+2],blocks[i+3],blocks[i+4],blocks[i+5])) return true;
            }
            return false;
        }

        const float Parallel=.000001f;

        bool Overlaps(float x0,float y0,float z0,float x1,float y1,float z1) =>
            Bend.Equals(Vector3.zero) ? StraightBox(x0,y0-bodyHeight,z0,x1,y1,z1) :
                Intersects(x0,y0,z0,x1,y1,z1,out _,out _);

        // Course rejection and sight need only a non-empty interval, never a face.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool StraightBox(float x0,float y0,float z0,float x1,float y1,float z1)
        {
            float enter=after,leave=Time>1 ? Time : 1;
            int face=-1;
            return Clip(start.y,delta.y,y0,y1,1,ref enter,ref leave,ref face) &&
                Clip(start.x,delta.x,x0,x1,0,ref enter,ref leave,ref face) &&
                Clip(start.z,delta.z,z0,z1,2,ref enter,ref leave,ref face) && leave>after && enter<=Time;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool Clip(float a,float d,float low,float high,int axis,ref float enter,ref float leave,ref int face)
        {
            if (d>-Parallel && d<Parallel) return a>=low && a<=high;
            float near=(low-a)/d, far=(high-a)/d;
            if (near>far) (near,far)=(far,near);
            if (near>=enter) { enter=near; face=axis; }
            if (far<leave) leave=far;
            return enter<=leave;
        }

        bool Intersects(float x0,float y0,float z0,float x1,float y1,float z1,out float enter,out int face,float? lift=null)
        {
            enter=after;
            float leave=Mathf.Max(1,Time);
            bool rocket=Bend.x!=0 || Bend.z!=0;
            if (rocket)
            {
                enter*=1-Acceleration+Acceleration*enter;
                leave*=1-Acceleration+Acceleration*leave;
            }
            face=-1;
            if (!Clip(start.x,delta.x,x0,x1,0,ref enter,ref leave,ref face) ||
                !Clip(start.z,delta.z,z0,z1,2,ref enter,ref leave,ref face)) return false;
            if (Bend==default)
            {
                if (!Clip(start.y,delta.y,y0,y1,1,ref enter,ref leave,ref face)) return false;
            }
            else
            {
                // Only rockets accelerate horizontally. A toss has vertical lift only.
                if (rocket)
                {
                    enter=Clock(enter);
                    leave=Clock(leave);
                }
                float bend=lift ?? Bend.y;
                float rise=delta.y+bend;
                float height=start.y+enter*(rise-enter*bend);
                if (height<y0 || height>y1)
                {
                    float gap=(height<y0 ? y0 : y1)-start.y;
                    float disc=rise*rise-4*bend*gap;
                    if (disc<0) return false;
                    float root=Mathf.Sqrt(disc)*(height<y0 ? 1 : -1);
                    float t=Mathf.Abs(rise+root)>Mathf.Abs(rise-root) ? 2*gap/(rise+root) : (rise-root)/(2*bend);
                    if (!(t>=enter && t<=leave)) return false;
                    enter=t;
                    face=1;
                }
            }
            return enter<=Time && leave>after;
        }

        Vector3 VerticalNormal(float t) => Vector3.down*Mathf.Sign(delta.y+Bend.y*(1-2*t));

        bool Box(Structure b,float x0,float y0,float z0,float x1,float y1,float z1)
        {
            if (bodyHeight>0)
            {
                ProjectBox(x0,y0,z0,x1,y1,z1);
                return false;
            }
            if (!Intersects(x0,y0,z0,x1,y1,z1,out float enter,out int face)) return false;
            // Equal-time contacts keep original map order across cell boundaries.
            if (enter==Time && Wall!=null && Wall.Id<=b.Id) return false;
            Time=enter;
            Contact=null;
            Wall=b;
            if (anyHit) return true;
            if (face<0) Normal=-(b.ToWorld(delta.Ground())-b.Center).World(delta.y).normalized;
            else if (face==1) Normal=VerticalNormal(enter);
            else
            {
                var axis=face==0 ? Vector2.right : Vector2.up;
                Normal=(b.ToWorld(axis)-b.Center).normalized.World(0)*-Mathf.Sign(delta[face]);
            }
            return false;
        }
    }
}
