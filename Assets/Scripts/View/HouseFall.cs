using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // A piece of a house that comes loose: its runs in the shared mesh, its box and whether it bears weight.
    struct LoosePiece
    {
        internal int First,End,Face,FaceEnd;
        internal Vector3 Center,Half;
        internal bool Heavy; // Wall, floor or roof. The rest are loose fittings.
    }

    // How the loose part of a house comes down, worked out in full when it lets go. The house sinks as one body
    // and is broken up from below: each piece keeps its place in the body until it strikes the street, a stump
    // or the heap of those before it. There it topples over its foot and comes to rest, and the heap has grown by
    // it. The last fall leaves the heap of the rules, which grows as the storeys come down and swallows what lay there
    // first. Nothing passes through the ground and nothing disappears (docs/FORMULAS.md, "A falling house").
    sealed class HouseFall
    {
        const float Section=9; // Metres of a long house that go together.
        internal const float Cell=.7f; // Of the heap.
        const float Voids=.33f; // The share of air in broken masonry.
        const float Low=.35f; // On open ground, where people walk.
        const float High=1; // On what stands or lies there already.
        internal const float Strewn=.5f; // On the finished heap.
        internal const float Proud=.35f; // How far a shard sticks out of a heap. 99 in 100 corners of the house models stay below it.
        const float Tread=.45f; // The level step around a soldier on the heap (Art/district.py).
        const int Tries=17; // To find a place clear of the soldiers' way.
        const float Tilt=.08f; // What a wall is out of true when it starts to go over.
        const float Rebound=.12f; // The share of the speed of the blow that turns it over.

        struct Path
        {
            internal Vector3 From,Away,Meet,Rest,Half,Axis;
            internal Quaternion Lean; // On striking.
            internal float Start,Air,Roll; // When it lets go, how long until it strikes and how long until it lies.
            internal float Rate,Peel; // Of the wall it is in going over, and what comes off its face.
            internal float Angle,Topple,Push; // Degrees left to go over, and how fast.
            internal float Under,Floor; // What it strikes and what it lies on.
            internal float Flat; // The share of its height that is left.
            internal bool Buried;
        }

        readonly Path[] paths;
        readonly float[] heap,most;
        readonly float[] pile; // The rubble of the whole house, once all of it is down.
        // Where soldiers climb the heap and stand on it, and where another house stands. The survey knows that one's walls
        // and floors, not its pitched roof and chimney.
        readonly List<Vector2> kept=new();
        readonly Laws.Heap law;
        readonly Vector2 lot;
        readonly float down;
        readonly int wide,deep;
        internal float End { get; }
        internal Bounds Bounds;

        // Everything is in the space of the house as it is drawn. The import mirrors x, so the places of the soldiers,
        // which are in that of the rules, are turned over here. The first so many pieces are of the roof, or of the storeys of
        // a tower, whose faces stand back from the lot. Ground is the survey of what is there already. A worker can
        // do all of this: it asks neither the battle nor the scene.
        internal HouseFall(LoosePiece[] pieces,int roofs,Laws.Heap law,Vector2 face,float height,float door,Vector2 hit,
            bool ruin,int seed,float[] ground,bool[] taken,Stand[] stands)
        {
            this.law=law;
            lot=law.Half;
            if (ruin)
                foreach (var stand in stands)
                    for (int k=3;k<stand.way.Length;k+=3)
                    {
                        Vector2 from=new Vector2(stand.way[k-3],stand.way[k-2]).Mirrored(), to=new Vector2(stand.way[k],stand.way[k+1]).Mirrored();
                        int steps=Mathf.CeilToInt(Vector2.Distance(from,to)/.3f);
                        for (int n=k==3 ? 0 : 1;n<=steps;n++) kept.Add(Vector2.Lerp(from,to,(float)n/Mathf.Max(1,steps)));
                    }
            down=Laws.FallTime(height);
            var random=new System.Random(seed);
            float Range(float low,float high) => Mathf.Lerp(low,high,(float)random.NextDouble());
            (wide,deep)=Grid(law);
            heap=ground;
            most=new float[heap.Length];
            pile=new float[heap.Length];
            for (int i=0;i<heap.Length;i++)
            {
                var at=Middle(i,wide,deep);
                if (taken[i]) kept.Add(at);
                if (ruin) pile[i]=law.At(at);
                most[i]=pile[i]>0 ? Mathf.Max(heap[i],pile[i])+Strewn : heap[i]+(Inside(at) && heap[i]>.45f ? High : Low);
            }

            paths=new Path[pieces.Length];
            Bounds=new Bounds(new Vector3(0,height*.5f,0),new Vector3(2*lot.x,height,2*lot.y));
            // The failure runs along a long house from where it was hit.
            int along=lot.x>=lot.y ? 0 : 1, sections=Mathf.Max(1,Mathf.RoundToInt(2*lot[along]/Section));
            var order=new (float time,int piece)[pieces.Length];
            for (int i=0;i<pieces.Length;i++)
            {
                ref readonly var piece=ref pieces[i];
                ref var path=ref paths[i];
                var c=piece.Center;
                var h=piece.Half;
                var edge=i<roofs ? face : lot;
                var gap=new Vector2(edge.x-Mathf.Abs(c.x)-h.x,edge.y-Mathf.Abs(c.z)-h.z);
                bool flank=gap.x<.3f && (gap.y>=.3f || h.x<h.z), outside=flank || gap.y<.3f;
                path.From=c;
                path.Half=h;
                path.Away=!outside ? Vector3.zero : flank ? new Vector3(Mathf.Sign(c.x),0,0) : new Vector3(0,0,Mathf.Sign(c.z));
                int section=Mathf.Clamp((int)((c.Ground()[along]/lot[along]+1)*.5f*sections),0,sections-1);
                float middle=((section+.5f)/sections*2-1)*lot[along];
                path.Start=.13f*Mathf.Abs(middle-Mathf.Clamp(hit[along],-lot[along],lot[along]))/Section;
                if (outside)
                {
                    // A wall that has lost its floors goes over like a rod on its foot.
                    path.Rate=Mathf.Sqrt(1.5f*Shell.Gravity/Mathf.Max(3,height));
                    if (!piece.Heavy) path.Peel=Range(0,1)<.5f ? Range(.2f,1.1f) : 0;
                }
                order[i]=(path.Start+Mathf.Sqrt(2*Mathf.Max(0,c.y-h.y)/Laws.Sinking),i);
            }
            // What is lowest gets there first.
            Array.Sort(order,(a,b) => a.time.CompareTo(b.time));
            foreach (var (_,i) in order)
            {
                ref var path=ref paths[i];
                Land(ref path,pieces[i].Heavy);
                End=Mathf.Max(End,path.Start+path.Air+path.Roll);
                Bounds.Encapsulate(new Bounds(path.Rest,2*path.Half.magnitude*Vector3.one));
            }
            // What the later ones lie on top of is out of sight.
            for (int i=0;i<paths.Length;i++)
            {
                ref var path=ref paths[i];
                path.Buried|=path.Rest.y+Reach(path.Half,Turned(path,1))*path.Flat<Level(path.Rest.Ground(),.5f*path.Half.magnitude,End).low-.1f;
            }

            void Land(ref Path path,bool heavy)
            {
                // Where the sinking body meets what lies below it.
                var at=path.From;
                path.Lean=Quaternion.identity;
                for (int k=0;k<8;k++)
                {
                    float above=at.y-Reach(path.Half,path.Lean)-Top(At(at.Ground()),path.Start+path.Air);
                    path.Air=Mathf.Sqrt(Mathf.Max(0,path.Air*path.Air+2*above/Laws.Sinking));
                    Sink(path,path.Air,out at,out path.Lean);
                }
                path.Under=at.y-Reach(path.Half,path.Lean);
                path.Meet=at;

                // It ends on its flattest side. A wall lies on its face, a roof on its back.
                var h=path.Half;
                int thin=h.x<=h.y && h.x<=h.z ? 0 : h.y<=h.z ? 1 : 2;
                var side=Vector3.zero;
                side[thin]=1;
                var turn=Quaternion.identity;
                if (thin!=1)
                {
                    var over=Vector3.Cross(Vector3.up,side);
                    turn=Quaternion.AngleAxis(Vector3.Dot(side,path.Away==Vector3.zero ? -path.From : path.Away)<0 ? -90 : 90,over);
                }
                turn=Quaternion.Euler(Range(-8,8),Range(-28,28),Range(-8,8))*turn;
                float flat=2*Reach(h,turn), across=.5f*(h.x+h.y+h.z-h[thin]);

                // It stays at the height it struck at, and what comes later buries it.
                float struck=path.Start+path.Air;

                // It slides to the lowest place within reach, off the open ground if that is full.
                float best=float.MaxValue,space=0;
                var spot=at;
                bool way=true;
                for (int k=0;k<9 || way && k<Tries;k++)
                {
                    var to=at;
                    if (path.Away!=Vector3.zero)
                    {
                        float far=Range(0,1), beyond=.1f+(heavy ? 1.1f : 2.3f)*far*far+.05f*path.From.y*Range(0,1);
                        float slide=k<4 ? across+beyond : Range(-3.5f,.5f);
                        to+=path.Away*slide+Vector3.Cross(Vector3.up,path.Away)*Range(-.5f,.5f)*Mathf.Max(1,k-7);
                        // Leave the step and the swept width of the door clear.
                        float clear=door+.2f+across;
                        if (!ruin && to.z<-lot.y && Mathf.Abs(to.x)<clear) to.x=Mathf.Sign(to.x)*clear;
                    }
                    else to+=new Vector3(Range(-1,1),0,Range(-1,1))*(.5f+.25f*k);
                    float floor=Level(to.Ground(),.7f*across,struck).mean, room=most[At(to.Ground())]-floor;
                    float cost=floor+3*Mathf.Max(0,flat-room)+.25f*(to-at).magnitude;
                    bool on=Kept(to.Ground(),h,turn,thin);
                    if (way ? on && cost>=best : on || cost>=best) continue;
                    (best,spot,space,path.Floor,way)=(cost,to,room,floor,on);
                }
                // What finds no room there is ground down to grit.
                path.Flat=Mathf.Clamp(space/flat,.2f,1);
                // The rooms of a house that stands are swept clear, and so is the way up a heap and the house next door.
                path.Buried=way || !ruin && Inside(spot.Ground());
                if (path.Buried) path.Flat=.05f;
                else Raise(spot.Ground(),across,flat*path.Flat*(1-Voids),struck);
                float middle=.5f*flat*path.Flat;
                if (ruin && !path.Buried)
                {
                    // On the side of the heap it leans on the slope, at its foot with the lower end on the ground.
                    var up=Upright(spot.Ground(),Mathf.Max(.4f,across));
                    turn=Quaternion.FromToRotation(Vector3.up,up)*turn;
                    middle=Mathf.Max(middle/up.y,Level(spot.Ground(),across,down).low+Reach(h,turn)*path.Flat-path.Floor);
                }
                path.Rest=new Vector3(spot.x,path.Floor+middle,spot.z);
                path.Floor=path.Rest.y-Reach(h,turn)*path.Flat;

                // Toppling is a rod on its foot too, started by the blow.
                var rest=turn*Quaternion.Inverse(path.Lean);
                if (rest.w<0) rest=new Quaternion(-rest.x,-rest.y,-rest.z,-rest.w);
                path.Angle=2*Mathf.Acos(Mathf.Clamp(rest.w,-1,1))*Mathf.Rad2Deg;
                var axis=new Vector3(rest.x,rest.y,rest.z);
                path.Axis=axis.sqrMagnitude>1e-8f ? axis.normalized : Vector3.up;
                float tall=Mathf.Max(.5f,2*Reach(h,path.Lean)), goal=Mathf.Max(.5f,path.Angle*Mathf.Deg2Rad);
                path.Topple=Mathf.Sqrt(1.5f*Shell.Gravity/tall);
                path.Push=Rebound*Laws.Sinking*path.Air/tall/path.Topple;
                // goal = tilt cosh(wt) + push sinh(wt), solved for t.
                float p=Tilt+path.Push, q=Tilt-path.Push;
                path.Roll=Mathf.Log(Mathf.Max(1.01f,(goal+Mathf.Sqrt(Mathf.Max(0,goal*goal-p*q)))/p))/path.Topple;
                // What rolls down the heap takes at least as long as sliding there.
                float slow=Mathf.Max(1,Mathf.Sqrt(2*(path.Rest-path.Meet).magnitude/(.5f*Shell.Gravity))/path.Roll);
                path.Roll*=slow;
                path.Topple/=slow;
            }
        }

        bool Kept(Vector2 at,Vector3 half,Quaternion turn,int thin)
        {
            var back=Quaternion.Inverse(turn);
            half[thin]=0;
            float reach=half.magnitude+1.5f*Tread;
            half[thin]=float.PositiveInfinity;
            foreach (var step in kept)
            {
                if ((step-at).sqrMagnitude>reach*reach) continue;
                var p=back*(step-at).World(0);
                if (Mathf.Abs(p.x)<half.x+Tread && Mathf.Abs(p.y)<half.y+Tread && Mathf.Abs(p.z)<half.z+Tread) return true;
            }
            return false;
        }

        float Top(int cell,float seconds) => Mathf.Max(heap[cell],pile[cell]*Laws.Heaped(seconds,down));

        // Which way is up from the heap, over so many metres to every side.
        Vector3 Upright(Vector2 at,float e)
        {
            float High(float x,float z) => law.At(new Vector2(at.x+x,at.y+z));
            return new Vector3(High(-e,0)-High(e,0),2*e,High(0,-e)-High(0,e)).normalized;
        }

        static (int wide,int deep) Grid(in Laws.Heap law)
        {
            float around=Mathf.Max(5,law.Spill+2.5f);
            return (2*Mathf.CeilToInt((law.Half.x+around)/Cell),2*Mathf.CeilToInt((law.Half.y+around)/Cell));
        }

        static Vector2 Middle(int i,int wide,int deep) => new((i%wide+.5f-wide*.5f)*Cell,(i/wide+.5f-deep*.5f)*Cell);

        // What stands or lies on the lot and around it, a value for every cell.
        internal static T[] Survey<T>(in Laws.Heap law,Func<Vector2,T> of)
        {
            var (wide,deep)=Grid(law);
            var cells=new T[wide*deep];
            for (int i=0;i<cells.Length;i++) cells[i]=of(Middle(i,wide,deep));
            return cells;
        }

        // The same of the battle: where another house stands, and how high above its floor what is there already lies. `spot`
        // brings a place of the drawn house to that of the rules. What stops a bullet from above holds up a wall.
        // The heap itself only comes with the fall.
        internal static (bool[] taken,float[] ground) Survey(Battlefield map,Structure house,Func<Vector2,Vector2> spot)
        {
            var (law,height,corner)=(house.Heap,house.Height,house.Half+Vector2.one*(6+house.Spill));
            // The rules look for houses by the block. Only those that reach the lot count, for each cell only those that reach it.
            var around=new List<Structure>();
            foreach (var other in map.ShotCandidates(house.Center-corner,house.Center+corner))
                if (Near(other,house.Center,corner.magnitude) && !around.Contains(other)) around.Add(other);
            bool Near(Structure other,Vector2 at,float by)
            {
                float reach=other.Half.magnitude+other.Spill+by;
                return (other.Center-at).sqrMagnitude<=reach*reach;
            }
            bool Taken(Vector2 at)
            {
                foreach (var other in around)
                    if (other!=house && !other.Collapsed && Near(other,at,Cell) && other.Contains(at,.5f*Cell)) return true;
                return false;
            }
            return (Survey(law,at => Taken(spot(at))),
                Survey(law,at =>
                {
                    var on=spot(at);
                    float bare=map.Elevation(on), top=ShotPath.Landing(map,on,house.Foundation+height+2,bare,around);
                    if (house.Collapsed && top<=house.Foundation+law.At(at)+Proud) top=bare;
                    return top-house.Foundation;
                }));
        }

        // How far below its place on the finished heap something is while that is not there yet.
        internal static float Rise(float[] ground,in Laws.Heap law,Vector2 at) => law.At(at)+Proud+Mathf.Max(0,-Surveyed(ground,law,at));

        // The largest pieces carry the dust, spread over the whole of the break.
        internal List<FieldEffects.Slab> Slabs(LoosePiece[] pieces,Matrix4x4 world)
        {
            var slabs=new List<FieldEffects.Slab>();
            for (int i=0;i<pieces.Length;i++)
            {
                if (!pieces[i].Heavy) continue;
                ref readonly var path=ref paths[i];
                slabs.Add(new FieldEffects.Slab { From=world.MultiplyPoint3x4(pieces[i].Center),
                    To=world.MultiplyPoint3x4(new Vector3(path.Meet.x,path.Under,path.Meet.z)),
                    Away=world.MultiplyVector(path.Away==Vector3.zero ? pieces[i].Center.Ground().normalized.World(0) : path.Away),
                    Start=path.Start,Fall=path.Air,Size=Mathf.Clamp(.9f*pieces[i].Half.magnitude,.6f,2.2f),
                    Level=pieces[i].Half.y<.5f*Mathf.Min(pieces[i].Half.x,pieces[i].Half.z) });
            }
            slabs.Sort((p,q)=>q.Size.CompareTo(p.Size));
            int kept=0;
            for (int i=0;i<slabs.Count;i++)
            {
                int k=0;
                while (k<kept && (slabs[k].From-slabs[i].From).sqrMagnitude>=6) k++;
                if (k==kept) slabs[kept++]=slabs[i];
            }
            slabs.RemoveRange(kept,slabs.Count-kept);
            return slabs;
        }

        // What the survey found there.
        internal static T Surveyed<T>(T[] cells,in Laws.Heap law,Vector2 at)
        {
            var (wide,deep)=Grid(law);
            return cells[At(at,wide,deep)];
        }

        // How long ago a piece struck what is below it.
        internal float Struck(int i,float seconds) => seconds-paths[i].Start-paths[i].Air;

        // And when it lies still.
        internal float Rests(int i) => paths[i].Start+paths[i].Air+paths[i].Roll;

        // Where a piece is after so many seconds, how it has turned and the share of its height left along up.
        internal bool Pose(int i,float seconds,out Vector3 at,out Quaternion turn,out float flat)
        {
            ref readonly var path=ref paths[i];
            float t=seconds-path.Start;
            flat=1;
            if (t<=path.Air)
            {
                Sink(path,Mathf.Max(0,t),out at,out turn);
                return false;
            }
            t-=path.Air;
            float u=1;
            if (t<path.Roll) u=(Over(path,t)-Tilt)/(Over(path,path.Roll)-Tilt);
            turn=Turned(path,u);
            flat=Mathf.Lerp(1,path.Flat,u*u);
            at=Vector3.LerpUnclamped(path.Meet,path.Rest,u);
            at.y=Mathf.Lerp(path.Under,path.Floor,u)+Reach(path.Half,turn)*flat;
            return t>=path.Roll;
        }

        internal float Start(int i) => paths[i].Start;
        internal bool Buried(int i) => paths[i].Buried;
        internal float Floor(int i) => paths[i].Floor;

        static void Sink(in Path path,float t,out Vector3 at,out Quaternion turn)
        {
            at=path.From;
            turn=Quaternion.identity;
            at.y-=.5f*Laws.Sinking*t*t;
            if (path.Rate==0) return;
            float over=Tilt*((float)Math.Cosh(path.Rate*t)-1), foot=Mathf.Max(0,path.From.y);
            at+=path.Away*(foot*Mathf.Sin(over)+path.Peel*t);
            at.y-=foot*(1-Mathf.Cos(over));
            turn=Quaternion.AngleAxis(over*Mathf.Rad2Deg,Vector3.Cross(Vector3.up,path.Away));
        }

        static float Over(in Path path,float t) =>
            Tilt*(float)Math.Cosh(path.Topple*t)+path.Push*(float)Math.Sinh(path.Topple*t);

        static Quaternion Turned(in Path path,float u) => Quaternion.AngleAxis(path.Angle*u,path.Axis)*path.Lean;

        // How far a box reaches down from its middle.
        static float Reach(Vector3 half,Quaternion turn) =>
            Mathf.Abs((turn*Vector3.right).y)*half.x+Mathf.Abs((turn*Vector3.up).y)*half.y+Mathf.Abs((turn*Vector3.forward).y)*half.z;

        bool Inside(Vector2 at) => Mathf.Abs(at.x)<lot.x && Mathf.Abs(at.y)<lot.y;

        int At(Vector2 at) => At(at,wide,deep);

        static int At(Vector2 at,int wide,int deep) => At((int)(at.x/Cell+wide*.5f),(int)(at.y/Cell+deep*.5f),wide,deep);

        static int At(int x,int z,int wide,int deep) => Mathf.Clamp(z,0,deep-1)*wide+Mathf.Clamp(x,0,wide-1);

        (int x,int z,int right,int far) Under(Vector2 at,float across) =>
            (Mathf.FloorToInt((at.x-across)/Cell+wide*.5f),Mathf.FloorToInt((at.y-across)/Cell+deep*.5f),
                Mathf.FloorToInt((at.x+across)/Cell+wide*.5f),Mathf.FloorToInt((at.y+across)/Cell+deep*.5f));

        (float mean,float low) Level(Vector2 at,float across,float seconds)
        {
            var (x,z,right,far)=Under(at,across);
            float sum=0,low=float.MaxValue;
            for (int j=z;j<=far;j++)
                for (int i=x;i<=right;i++)
                {
                    float top=Top(At(i,j,wide,deep),seconds);
                    sum+=top;
                    low=Mathf.Min(low,top);
                }
            return (sum/((right-x+1)*(far-z+1)),low);
        }

        void Raise(Vector2 at,float across,float by,float seconds)
        {
            var (x,z,right,far)=Under(at,.7f*across);
            for (int j=z;j<=far;j++)
                for (int i=x;i<=right;i++)
                {
                    int k=At(i,j,wide,deep);
                    heap[k]=Mathf.Max(heap[k],Mathf.Min(most[k],Top(k,seconds)+by));
                }
        }
    }
}
