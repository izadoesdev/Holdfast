using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Places every bag, coil, hedgehog and earth cell of a drawn line. The preview,
    // the wall going up and the finished wall all come from here, so nothing moves
    // or changes shape when an order is given or work ends.
    internal sealed class WallLayout
    {
        internal enum Part { Bag0, Bag1, Bag2, Bag3, Bag4, Bag5, Coil, Picket, Hedgehog, Cage, Fill, BagBurst0, BagBurst1, BagBurst2, BagBurst3,
            // Loose earth, tinted like the ground.
            Spill0, Spill1, SandRun0, SandRun1, BagFill0, BagFill1, BagFill2, BagFill3,
            // The same runs in the earth of a barrier, and the heap its basket leaves in the gap.
            EarthRun0, EarthRun1, Heap0, Heap1 }
        internal const int Parts=(int)Part.Heap1+1, Bags=6, Courses=8;
        internal const float Course=Battlefield.BagHeight/Courses, Header=.24f, Stretcher=.48f, BagWidth=.235f, BagThickness=.155f, Turn=.32f, Coil=.4f;
        // Upper courses follow this far behind the one below, so a growing end steps down to the ground beside its crew.
        const float Rake=Assignment.BagFrontage/Courses, FillLag=3*Battlefield.BarrierCell, ChunkLength=4;
        // How far the work travels while a piece settles into place.
        internal const float Drop=.25f;

        // How one end of a line meets its neighbours. Courses alternate at a corner:
        // one wall runs through on even courses and the other on odd ones.
        struct Joint : System.IEquatable<Joint>
        {
            internal float Even, Odd, Slant;
            internal bool Corner, Yields;
            // One wall of a bag corner runs through on this course and shows its last bag on both faces.
            internal bool Through(bool even) => Even!=Odd && (even ? Even : Odd)>0;
            internal Vector2 Facing;
            public bool Equals(Joint o) => Even==o.Even && Odd==o.Odd && Slant==o.Slant && Corner==o.Corner &&
                Yields==o.Yields && Facing==o.Facing;
        }

        // Pieces of one kind, in the order they go up.
        internal sealed class Group
        {
            internal readonly List<Matrix4x4> Poses=new();
            internal readonly List<float> At=new();
        }

        internal sealed class Chunk
        {
            internal readonly Group[] Groups=new Group[Parts];
            // What lies ready beside the work, from one front of it to another.
            internal readonly List<(Part part,Matrix4x4 pose,float from,float until)> Stock=new();
            internal Bounds Bounds;
            internal bool Any;
        }

        internal Works Type { get; private set; }
        internal Vector2 A { get; private set; }
        internal Vector2 B { get; private set; }
        internal float Length { get; private set; }
        Joint Start, End;
        internal readonly List<Chunk> Chunks=new();
        // Distance the front has to travel for the last piece to be in place.
        internal float Travel => Length+Tail(Type)+Drop;
        // The front as drawn. It follows the work and lets each piece land.
        internal float Front=float.PositiveInfinity;

        Vector2 axis;
        // This grid runs the same way even when the player draws the line backwards.
        Vector2 forward;
        bool reversed;
        float origin;
        uint lineSeed;
        readonly List<float> heights=new();

        static float Tail(Works type) => type switch
        {
            Works.Sandbags => Assignment.BagFrontage, Works.Wire => 1.2f, Works.Barrier => FillLag+Battlefield.BarrierCell, _ => 0
        };

        // For so many metres' worth of pieces: the whole slope at each end takes as much as half its length of finished wall.
        internal float Target(float built)
        {
            if (Length<=0) return 0;
            float tail=Tail(Type), end=Mathf.Min(Length,tail), slope=tail>0 ? end*end/(2*tail) : 0, left=Mathf.Max(0,Length-built);
            return Drop+(built<slope ? Mathf.Sqrt(2*tail*built) : left<slope ? Length+tail-Mathf.Sqrt(2*tail*left) :
                built*Mathf.Max(1,tail/Length)+.5f*end);
        }

        // Catch up within a sixth of a second whatever the pace of work.
        internal void Follow(float target,float dt)
        {
            if (Front>=target || dt<0) { Front=target; return; }
            Front=Mathf.Min(target,Front+Mathf.Max(Drop,target-Front)*Mathf.Min(1,dt/.16f));
        }

        // How high its bags lie at this point so far.
        internal float Height(Vector2 p)
        {
            float along=Vector2.Dot(p-A,axis);
            if (along<-.1f || along>Length+.1f || (A+axis*along-p).sqrMagnitude>.04f) return 0;
            return Course*Mathf.Clamp(Mathf.Floor((Front-Drop-along)/Rake)+1,0,Courses);
        }

        // The middle of the uppermost bag that still lies ready there, or nothing.
        internal Vector3 Ready(Vector2 near)
        {
            Vector3 top=default;
            foreach (var chunk in Chunks)
                foreach (var (part,pose,from,until) in chunk.Stock)
                {
                    Vector3 at=pose.GetColumn(3);
                    if (Front>from && Front<until && (at.Ground()-near).sqrMagnitude<.16f && (top==default || at.y>top.y)) top=at;
                }
            return top;
        }

        internal void Build(Battlefield map,Works type,Vector2 a,Vector2 b,
            List<(Works type,Vector2 a,Vector2 b)> neighbours,bool rejoin=false)
        {
            var along=(b-a).normalized;
            var start=Meet(type,a,along,neighbours);
            var end=Meet(type,b,-along,neighbours);
            if (rejoin && start.Equals(Start) && end.Equals(End)) return;
            (Type,Start,End)=(type,start,end);
            Clear(a,b);
            if (Length<.05f) return;
            if (type!=Works.TankTraps)
            {
                heights.Clear();
                for (float s=-1;s<=Length+1+Sample;s+=Sample) heights.Add(map.RootHeight(A+axis*s));
            }
            if (type==Works.Sandbags) LayBags(map);
            else if (type==Works.Wire) Uncoil(map);
            else if (type==Works.Barrier) SetCells(map);
            else
            {
                int count=Battlefield.SegmentCount(type,Length);
                for (int i=0;i<count;i++)
                {
                    float s=(i+.5f)*Length/count;
                    var (at,turn)=map.Hedgehog(a+axis*s,axis);
                    Add(Part.Hedgehog,Pose(at,turn,Vector3.one),s,s);
                }
            }
        }

        void Clear(Vector2 a,Vector2 b)
        {
            (A,B)=(a,b);
            Length=(b-a).magnitude;
            axis=Length>0 ? (b-a)/Length : Vector2.right;
            reversed=axis.x<0 || axis.x==0 && axis.y<0;
            forward=reversed ? -axis : axis;
            origin=Vector2.Dot(A,forward);
            // Coarse steps keep a cut or extension on the same side of a rounding edge.
            lineSeed=(uint)(Mathf.RoundToInt(Vector2.Dot(A,Vector2.Perpendicular(forward))*.125f)*73856093 ^
                Mathf.RoundToInt(forward.x*8)*19349663 ^ Mathf.RoundToInt(forward.y*8)*83492791);
            foreach (var chunk in Chunks)
            {
                chunk.Any=false;
                chunk.Stock.Clear();
                foreach (var group in chunk.Groups)
                {
                    if (group==null) continue;
                    group.Poses.Clear();
                    group.At.Clear();
                }
            }
        }

        // What the crew has put down ahead of itself and takes from. Five filled bags lie between any two men, a metre
        // apart along the whole line, and go one by one as the wall there grows. Of wire every picket lies in a bundle
        // until it is driven in.
        internal void Supply(Skirmish game,float before)
        {
            const float early=4;
            if (Chunks.Count==0) return;
            var map=game.Map;
            float foot=.25f+(Type==Works.Sandbags ? Battlefield.WallHalfWidth(Type) : Blueprint.Of(Type).Width*.5f);
            void Put(Part part,float s,float aside,float lift,float from,float until,float yaw=0)
            {
                var at=A+axis*s;
                at+=game.WorkSide(Type,at,axis)*(foot+aside);
                var up=map.BedNormal(at).normalized;
                var along=Vector3.ProjectOnPlane(axis.World(0),up).normalized;
                var turn=part==Part.Picket ? Quaternion.LookRotation(up,along) :
                    Quaternion.LookRotation(along,up)*Quaternion.Euler(0,yaw,0);
                Chunks[Mathf.Clamp((int)(s/ChunkLength),0,Chunks.Count-1)].Stock.Add(
                    (part,Pose(at.World(map.RootHeight(at))+up*lift,turn,Vector3.one),from,until));
            }
            if (Type==Works.Sandbags)
            {
                const int bags=5;
                for (float s=Mathf.Ceil(before)-before;s<=Length;s++)
                    for (int i=0;i<bags;i++)
                    {
                        uint seed=(uint)(Mathf.RoundToInt((A.x+axis.x*s)*8)*73856093 ^ Mathf.RoundToInt((A.y+axis.y*s)*8)*19349663 ^ i*40503);
                        float place=i==bags-1 ? 0 : (i%2-.5f)*BagWidth, yaw=16*(Roll(seed,1)-.5f)+(i/2==1 ? 0 : 90);
                        Put((Part)(int)(Roll(seed,2)*Bags),i/2==0 ? s+place : s,i/2==1 ? place : 0,(i/2+.5f)*Course,
                            Mathf.Max(0,s-early)+.12f*i,s+Drop+Assignment.BagFrontage*(bags-i)/bags,yaw);
                    }
            }
            else if (Type==Works.Wire)
            {
                const int bundle=4;
                int count=Battlefield.SegmentCount(Type,Length);
                for (int i=0;i<=count;i++)
                {
                    float s=Length*(i-i%bundle)/count;
                    Put(Part.Picket,s,.05f*(i%bundle),.03f,Mathf.Max(0,s-early),Mathf.Max(0,Length*i/count-1));
                }
            }
        }

        // Sand runs out through the gap and two burst bags lie in every half metre of it. Where the
        // tracks went, all of it is pressed flatter. The bags keep to the map's grid like the wall's.
        internal void Scatter(Battlefield map,Vector2 a,Vector2 b,Vector2 push)
        {
            const float cell=.5f, lane=1.25f, shoe=.36f;
            Clear(a,b);
            float middle=Vector2.Dot((a+b)*.5f,forward);
            for (int k=Mathf.CeilToInt((middle-Length*.5f)/cell-.5f);(k+.5f)*cell<=middle+Length*.5f;k++)
            {
                float u=(k+.5f)*cell, off=u-middle;
                uint seed=BagSeed(u);
                float press=Mathf.Abs(Mathf.Abs(off)-lane)<shoe ? .36f : 1, reach=.74f+.62f*Roll(seed,3);
                Drop(Part.SandRun0+(int)(2*Roll(seed,1)),0,0,0,32*Roll(seed,2)-16,reach);
                Bag(4,reach*(-.55f+.53f*Roll(seed,5)),.071f);
                Bag(8,reach*(.31f+.72f*Roll(seed,9)),.062f);

                void Bag(uint n,float ahead,float lift)
                {
                    int look=(int)(4*Roll(seed,n+2));
                    float aside=.32f*(Roll(seed,n)-.5f), yaw=360*Roll(seed,n+3);
                    Drop(Part.BagBurst0+look,aside,ahead,lift*press,yaw,1);
                }

                void Drop(Part part,float aside,float ahead,float lift,float yaw,float length)
                {
                    var at=A+forward*(u-origin+aside)+push*ahead;
                    if (map.CutWeight(at)>0) return;
                    var up=map.BedNormal(at).normalized;
                    var turn=Quaternion.LookRotation(Vector3.ProjectOnPlane(push.World(0),up),up)*Quaternion.Euler(0,yaw,0);
                    var pose=Pose(at.World(map.RootHeight(at))+up*lift,turn,new Vector3(1,press,length));
                    float s=Mathf.Abs(u-origin);
                    Add(part,pose,s,0,6);
                    if (part is >=Part.BagBurst0 and <=Part.BagBurst3)
                        Add(Part.BagFill0+(part-Part.BagBurst0),pose,s,0,6);
                }
            }
        }

        // The earth a basket leaves in its gap, a metre and a bit wide: half of what it held. It falls from both open faces
        // to the middle and from there to both sides, as steeply as loose earth lies. Its brow is flat, so two gaps side by side
        // share one mound.
        internal static Mesh Heap(int look,int columns,int rows)
        {
            const float half=Battlefield.BarrierCell*.5f, tuck=.2f, reach=1.05f, crown=.2f, brow=.36f;
            // Its foot is half as wide again as the wall.
            float saddle=Mathf.Max(0,.5f*Battlefield.WallHeight(Works.Barrier)/1.5f-half*Laws.RubbleSlope*.5f);
            var points=new Vector3[(columns+1)*(rows+1)];
            var uv=new Vector2[points.Length];
            var faces=new int[columns*rows*6];
            for (int j=0,n=0;j<=rows;j++)
            for (int i=0;i<=columns;i++,n++)
            {
                float u=(float)i/columns, v=(float)j/rows, x=(2*u-1)*(half+tuck), z=(2*v-1)*reach;
                float Lumps(float grain) => Mathf.PerlinNoise((x+7.3f+look*11)*grain,(z+3.7f)*grain)-.5f;
                float aside=Mathf.Max(0,Mathf.Abs(z+.3f*Lumps(1.9f))-crown);
                float y=saddle+(Mathf.Min(Mathf.Abs(x),brow)-aside)*Laws.RubbleSlope+.24f*Lumps(2.7f)+.09f*Lumps(9)+.04f*Lumps(23);
                // It thins out at its foot instead of ending in an edge.
                y=y<.12f ? .12f*Mathf.Exp((y-.12f)/.12f)-.03f : y-.03f;
                points[n]=new(x,i==0 || i==columns || j==0 || j==rows ? -.06f : y,z);
                // `earth` in FinishEarthworks: the third of four across and down.
                uv[n]=new((2+.068f+.864f*u)*.25f,1-(2+.068f+.864f*v)*.25f);
                if (i==columns || j==rows) continue;
                int q=(j*columns+i)*6, up=n+columns+1;
                (faces[q],faces[q+1],faces[q+2],faces[q+3],faces[q+4],faces[q+5])=(n,up,up+1,n,up+1,n+1);
            }
            var mesh=new Mesh { name="Heap"+look,vertices=points,uv=uv,triangles=faces };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            return mesh;
        }

        // Where a shell took a basket. Some of the earth has run out on the far side and the empty basket lies crumpled on it.
        internal void Burst(Battlefield map,Vector2 a,Vector2 b,Vector2 push)
        {
            Clear(a,b);
            var middle=(a+b)*.5f;
            uint seed=BagSeed(Vector2.Dot(middle,forward)), next=0;
            float half=Length*.5f;
            var up=map.BedNormal(middle).normalized;
            var ahead=Vector3.ProjectOnPlane(push.World(0),up).normalized;
            var turn=Quaternion.AngleAxis(110*Any()-55,up)*Quaternion.AngleAxis(24*Any()-12,ahead);
            var side3=Vector3.Cross(ahead,up);
            float crushed=.45f+.35f*Any(), skew=.7f*Any()-.35f;
            var spot=middle+axis*(.3f*Any()-.15f)+push*(.45f*Any());
            var basket=new Matrix4x4(turn*(side3*.92f),turn*(ahead*crushed+side3*skew-up*.2f),turn*(up*.24f+ahead*.1f),
                spot.World(map.RootHeight(spot))+up*.36f);
            basket.m33=1;
            Add(Part.Cage,basket,half,0);
            Add(Any()<.5f ? Part.Heap0 : Part.Heap1,Pose(middle.World(map.RootHeight(middle)),Quaternion.LookRotation(ahead,up),
                new Vector3(Length/Battlefield.BarrierCell,1,1)),half,0,6);
            for (int k=-1;k<=1;k++)
            {
                var at=middle+axis*(k*.42f)+push*(.55f+.15f*Any());
                var normal=map.BedNormal(at).normalized;
                Add(Any()<.5f ? Part.EarthRun0 : Part.EarthRun1,Pose(at.World(map.RootHeight(at)),
                    Quaternion.LookRotation(Vector3.ProjectOnPlane(push.World(0),normal),normal)*Quaternion.Euler(0,40*Any()-20+k*20,0),
                    new Vector3(1.1f,1.2f,.6f+.35f*Any())),half,0,6);
            }

            float Any() => Roll(seed,++next);
        }

        float Distance(float u) => reversed ? origin-u : u-origin;
        uint BagSeed(float u) => lineSeed ^ (uint)(Mathf.RoundToInt(u*100)*2654435761L);

        // Sample the ground once per quarter metre along the line, a metre past each end.
        const float Sample=.25f;
        float Ground(float s)
        {
            s=(s+1)/Sample;
            int i=Mathf.Clamp((int)s,0,heights.Count-2);
            return Mathf.LerpUnclamped(heights[i],heights[i+1],s-i);
        }

        void Add(Part part,in Matrix4x4 pose,float s,float at,float size=3)
        {
            int index=Mathf.Clamp((int)(s/ChunkLength),0,Mathf.Max(0,Mathf.CeilToInt(Length/ChunkLength)-1));
            while (Chunks.Count<=index) Chunks.Add(new Chunk());
            var chunk=Chunks[index];
            var group=chunk.Groups[(int)part]??=new Group();
            // Pieces arrive nearly in order. Slide each back to its place.
            int i=group.At.Count;
            while (i>0 && group.At[i-1]>at) i--;
            group.At.Insert(i,at);
            group.Poses.Insert(i,pose);
            var box=new Bounds(pose.GetColumn(3),Vector3.one*size);
            if (chunk.Any) chunk.Bounds.Encapsulate(box);
            else (chunk.Bounds,chunk.Any)=(box,true);
        }

        static Matrix4x4 Pose(Vector3 at,Quaternion turn,Vector3 size)
        {
            var pose=new Matrix4x4(turn*Vector3.right*size.x,turn*Vector3.up*size.y,turn*Vector3.forward*size.z,at);
            pose.m33=1;
            return pose;
        }

        internal static float Roll(uint seed,uint salt) => TrenchBanks.Roll(seed ^ salt*0x9E3779B9,0);

        // Only the two faces of an actual gap slump. A new run built back into it, a normal end and a corner keep
        // their full height.
        static bool Torn(Battlefield map,Vector2 end,Vector2 outward)
        {
            foreach (var gap in map.Spills)
            {
                if (Mathf.Abs(Vector2.Dot(outward,gap.push))>.01f) continue;
                if (gap.a==end && Vector2.Dot(gap.b-end,outward)>0 ||
                    gap.b==end && Vector2.Dot(gap.a-end,outward)>0) return true;
            }
            return false;
        }

        // Joints sit on a grid fixed to the map, not to the wall's end. A wall that
        // is extended, or cut by a shell, keeps every bag that still stands where it was.
        void LayBags(Battlefield map)
        {
            var across=Vector2.Perpendicular(forward);
            bool tornLow=Torn(map,reversed ? B : A,-forward), tornHigh=Torn(map,reversed ? A : B,forward);
            float lowEnd=reversed ? origin-Length : origin, highEnd=reversed ? origin : origin+Length;
            const float lip=.07f; // allow for the turn and bulge of the last bag

            void Bag(float u,float side,int course,bool header,int salt,float fit=1,int slide=0)
            {
                float s=Distance(u);
                uint seed=BagSeed(u) ^ (uint)((course+2)*40503+salt*977);
                float ground=Ground(s);
                float grade=(Ground(s+.24f)-Ground(s-.24f))/.48f;
                var along=forward.World((reversed ? -grade : grade)+slide*Course/Header).normalized;
                var sideways=across.World(0);
                var up=Vector3.Cross(sideways,along);
                if (up.y<0) up=-up;
                // Bags settle a little out of line and no two show the same face.
                float turn=(Roll(seed,1)-.5f)*(slide!=0 ? 26 : header ? 9 : 5);
                var length=header ? sideways : along;
                var rotation=Quaternion.LookRotation(Vector3.Cross(length,up),up)*
                    Quaternion.Euler((Roll(seed,2)-.5f)*4,turn+(Roll(seed,3)<.5f ? 180 : 0),(Roll(seed,4)-.5f)*2.4f);
                // A slanting bag settles into the rounded shoulders of the course below.
                float height=ground+(course+.5f)*Course-.012f-(slide!=0 ? .066f : 0);
                var at=(A+axis*s+across*(side+(Roll(seed,5)-.5f)*.022f)).World(height)+
                    along*((Roll(seed,6)-.5f)*.014f);
                if (slide!=0)
                {
                    float centre=Vector2.Dot(at.Ground()-A,axis);
                    Debug.Assert(Mathf.Min(centre,Length-centre)>.28f,"Loose sandbag outside the standing run");
                }
                var size=new Vector3((header ? .96f : .985f)+Roll(seed,7)*.035f,1,1+Roll(seed,8)*.04f);
                if (header) size.z*=fit;
                else size.x*=fit;
                Add((Part)(int)(Roll(seed,9)*Bags),Pose(at,rotation,size),s,
                    Mathf.Clamp(s,0,Length)+Mathf.Max(0,course)*Rake);
            }

            void Lay(int course)
            {
                bool header=course is <=0 or 2 or 4 or Courses-1, even=(course&1)==0;
                float start=even ? Start.Even : Start.Odd, end=even ? End.Even : End.Odd;
                bool turnsLow=!header && Start.Through(even), turnsHigh=!header && End.Through(even);
                if (reversed) (start,end,turnsLow,turnsHigh)=(end,start,turnsHigh,turnsLow);
                float retreat=lip+Mathf.Max(0,course)*Header;
                float low=lowEnd+(tornLow ? retreat : -start);
                float high=highEnd+(tornHigh ? -retreat : end);
                if ((tornLow || tornHigh) && high-low<Header) return;
                // Turn a corner on a bag laid across. Its long side then alternates between the two faces.
                if (turnsLow)
                {
                    Bag(low+Header*.5f,0,course,true,8);
                    low+=Header;
                }
                if (turnsHigh)
                {
                    Bag(high-Header*.5f,0,course,true,9);
                    high-=Header;
                }
                float pitch=header ? Header : Stretcher;
                // Every joint sits over the middle of the bag below it. Rows of the same
                // kind move on by half a bag each time.
                float phase=header ? Header*.5f : course is 3 or 6 ? Header : 0;
                int first=Mathf.CeilToInt((low-.02f-phase)/pitch), last=Mathf.FloorToInt((high+.02f-phase)/pitch)-1;
                void Row(float u,float fit=1)
                {
                    if (header) Bag(u,0,course,true,0);
                    else for (int side=-1;side<=1;side+=2) Bag(u,side*BagWidth*.5f,course,false,side,fit);
                }
                for (int k=first;k<=last;k++) Row((k+.5f)*pitch+phase);
                if (last<first)
                {
                    // Too short for the grid. Work in from both ends instead.
                    float width=high-low;
                    if (header || width<=.3f)
                    {
                        if (width>.1f) Bag((low+high)*.5f,0,course,true,0);
                    }
                    else if (width<Stretcher)
                    {
                        Bag(low+Header*.5f,0,course,true,0);
                        Bag(high-Header*.5f,0,course,true,0);
                    }
                    else
                    {
                        Row(low+Stretcher*.5f);
                        if (width>Stretcher+.09f) Row(high-Stretcher*.5f);
                    }
                    return;
                }
                Close(low,first*pitch+phase-low,1);
                Close(high,high-(last+1)*pitch-phase,-1);

                // Tuck a last bag flush with the end, packed to the gap that is left.
                // A narrow gap takes one laid across.
                void Close(float edge,float gap,int into)
                {
                    if (gap<=.09f) return;
                    bool sideways=header || gap<=.3f;
                    float room=sideways ? Header : Stretcher, fit=Mathf.Clamp(gap/room,.63f,1.25f);
                    if (sideways) Bag(edge+into*room*fit*.5f,0,course,true,7,fit);
                    else Row(edge+into*room*fit*.5f,fit);
                }
            }

            for (int course=0;course<Courses;course++) Lay(course);
            // A pair of dislodged stretchers rests across the noses of the steps.
            // Short remnants can lose their upper courses altogether.
            void Slide(float end,int into)
            {
                float reach=tornLow && tornHigh ? Length*.5f : Length;
                if (reach<lip+Header+.29f) return;
                int step=reach>=lip+3*Header+.29f ? 3 : 1;
                Bag(end+into*(lip+Header),-.126f,2,false,10,slide:into);
                Bag(end+into*(lip+step*Header),.126f,step+1,false,11,slide:into);
            }
            if (tornLow) Slide(lowEnd,1);
            if (tornHigh) Slide(highEnd,-1);
            Spill(map,Battlefield.WallHalfWidth(Works.Sandbags),.5f*Assignment.BagFrontage);
            // On a side slope, a hidden course under the wall fills the low side.
            float lean=0;
            for (float s=0;s<=Length;s+=1)
                foreach (int side in stackalloc[]{-1,1})
                    lean=Mathf.Max(lean,Ground(s)-map.RootHeight(A+axis*s+across*(side*.24f)));
            if (lean>.04f) Lay(-1);
        }

        // Sand and soil shaken loose by the work gather along both feet. The drifts keep to
        // the map's grid like the bags, so they stay put when the wall is cut or extended.
        void Spill(Battlefield map,float half,float lag)
        {
            const float step=.48f;
            // Half a drift short of the ends, so none runs on past the last bag.
            float low=.2f-Mathf.Max(Start.Even,Start.Odd), high=Length-.2f+Mathf.Max(End.Even,End.Odd);
            float from=reversed ? origin-high : low+origin, to=reversed ? origin-low : high+origin;
            for (int k=Mathf.CeilToInt(from/step);k*step<=to;k++)
            for (int side=-1;side<=1;side+=2)
            {
                float s=Distance(k*step);
                // The side is fixed to the map too, whichever end the wall was drawn from.
                var outward=Vector2.Perpendicular(forward)*side;
                var foot=A+axis*s+outward*half;
                // It lies in heaps with bare stretches between them, never as an even border.
                int knot=Mathf.FloorToInt(k/4f);
                uint line=(uint)(Mathf.RoundToInt(Vector2.Dot(foot,outward)*side*4)*83492791+side);
                float heap=Mathf.InverseLerp(.25f,.85f,Mathf.SmoothStep(
                    Roll(line+(uint)knot*73856093,5),Roll(line+(uint)(knot+1)*73856093,5),k/4f-knot));
                if (heap==0) continue;
                uint seed=(uint)(Mathf.RoundToInt(foot.x*8)*73856093 ^ Mathf.RoundToInt(foot.y*8)*19349663);
                var up=map.BedNormal(foot).normalized;
                var out3=Vector3.ProjectOnPlane(outward.World(0),up).normalized;
                Add(Roll(seed,1)<.5f ? Part.Spill0 : Part.Spill1,
                    Pose(foot.World(map.RootHeight(foot)),Quaternion.LookRotation(out3,up),
                        new Vector3(1+Roll(seed,2)*.4f,.45f+heap*.8f+Roll(seed,3)*.3f,.45f+heap*.8f+Roll(seed,4)*.35f)),
                    s,Mathf.Clamp(s,0,Length)+lag);
            }
        }

        // Two coils on the ground and one on top, each a single unbroken spiral along the wall.
        void Uncoil(Battlefield map)
        {
            var across=Vector2.Perpendicular(axis);
            for (int coil=0;coil<3;coil++)
            {
                float side=coil==2 ? 0 : coil==0 ? -Coil : Coil, height=coil==2 ? 1.07f : .39f;
                // At a bend the outer coil runs on and the inner one stops short.
                float from=side*Start.Slant, to=Length+side*End.Slant;
                int turns=Mathf.Max(1,Mathf.RoundToInt((to-from)/Turn));
                float step=(to-from)/turns;
                var lift=Vector3.up;
                float spin=coil*2.1f+Vector2.Dot(A,axis);
                var x=-across.World(0)*Mathf.Cos(spin)-lift*Mathf.Sin(spin);
                var y=lift*Mathf.Cos(spin)-across.World(0)*Mathf.Sin(spin);
                // A loose coil wanders. The path is continuous, so its wire is too.
                Vector3 Path(float s)
                {
                    float wander=Mathf.Sin(s*1.7f+coil*2.3f)*.035f+Mathf.Sin(s*.61f+coil)*.03f;
                    return (A+axis*s+across*(side+wander)).World(Ground(s)+height+Mathf.Sin(s*1.1f+coil*1.9f)*.025f);
                }
                var last=Path(from);
                for (int i=0;i<turns;i++)
                {
                    float s=from+(i+.5f)*step;
                    var next=Path(from+(i+1)*step);
                    var pose=new Matrix4x4(x,y,(next-last)/Turn,((last+next)*.5f));
                    pose.m33=1;
                    Add(Part.Coil,pose,s,Mathf.Clamp(s,0,Length)+(coil==2 ? Tail(Type) : 0));
                    last=next;
                }
            }
            int count=Battlefield.SegmentCount(Works.Wire,Length);
            for (int i=Start.Yields ? 1 : 0;i<=(End.Yields ? count-1 : count);i++)
            {
                float s=Length*i/count;
                var p=A+axis*s;
                float turn=Mathf.Atan2(axis.x,axis.y)*Mathf.Rad2Deg+Mathf.Sin(p.x*12.9f+p.y*78.2f)*20;
                Add(Part.Picket,Pose(p.World(map.RootHeight(p)),Quaternion.Euler(0,turn,0),Vector3.one),s,Mathf.Max(0,s-1));
            }
        }

        // A basket beside a gap leans into it by up to this many metres and its open side sinks by half as much again.
        const float Give=.24f;

        // The cages unfold along the line first. The excavator fills them from behind.
        void SetCells(Battlefield map)
        {
            const float cell=Battlefield.BarrierCell;
            var across=Vector2.Perpendicular(axis).World(0);
            float from=-Start.Even, to=Length+End.Even;
            int count=Battlefield.SegmentCount(Type,to-from);
            float step=(to-from)/count;
            bool tornLow=Torn(map,A,-axis), tornHigh=Torn(map,B,axis);
            for (int i=0;i<count;i++)
            {
                float s=from+(i+.5f)*step;
                float low=Bed(map,s-step*.5f), high=Bed(map,s+step*.5f);
                float give=(i==count-1 && tornHigh ? 1 : 0)-(i==0 && tornLow ? 1 : 0);
                give*=Give*(.4f+.6f*Roll(BagSeed(Vector2.Dot(A+axis*s,forward)),1));
                // Upright sides, with the top following the ground.
                Cell(new Matrix4x4(axis.World((high-low)/step-1.5f*give)*(step/cell),
                    (axis*(give/Battlefield.WallHeight(Type))).World(1),across,
                    (A+axis*s).World((low+high)*.5f-.75f*Mathf.Abs(give))),s);
            }
            if (Start.Corner) Corner(0,Start.Facing);
            if (End.Corner) Corner(Length,End.Facing);
            Spill(map,Battlefield.WallHalfWidth(Works.Barrier),FillLag);

            void Corner(float s,Vector2 facing) => Cell(new Matrix4x4(facing.World(0),Vector3.up,
                Vector2.Perpendicular(facing).World(0),(A+axis*s).World(Bed(map,s))),s);

            void Cell(Matrix4x4 pose,float s)
            {
                pose.m33=1;
                float at=Mathf.Clamp(s-cell*.5f,0,Length);
                Add(Part.Cage,pose,s,at);
                Add(Part.Fill,pose,s,at+FillLag);
            }
        }

        // Dig the low side in a little instead of leaving daylight under a cage.
        float Bed(Battlefield map,float s)
        {
            float ground=Ground(s);
            var side=Vector2.Perpendicular(axis)*.45f;
            var p=A+axis*s;
            return Mathf.Max(ground-.18f,Mathf.Min(ground,Mathf.Min(map.RootHeight(p+side),map.RootHeight(p-side))))-.02f;
        }

        // Read how the end at `end` meets the lines around it. `inward` points along this one.
        static Joint Meet(Works type,Vector2 end,Vector2 inward,List<(Works type,Vector2 a,Vector2 b)> others)
        {
            var joint=new Joint { Facing=inward };
            if (type==Works.TankTraps) return joint;
            float half=Battlefield.WallHalfWidth(type);
            int ends=0;
            Vector2 other=default;
            Works kind=type;
            float butt=0;
            bool side=false, through=false, junction=false;
            foreach (var (t,a,b) in others)
            {
                if ((t==Works.Wire)!=(type==Works.Wire) || t==Works.TankTraps) continue;
                bool atA=(a-end).sqrMagnitude<.01f, atB=(b-end).sqrMagnitude<.01f;
                var along=(b-a).normalized;
                if (atA || atB)
                {
                    var away=atA ? along : -along;
                    float dot=Vector2.Dot(inward,away);
                    if (dot>.999f) continue; // The same line drawn twice.
                    if (dot< -.985f) { through=true; other=away; }
                    else if (ends++>0) junction|=Vector2.Dot(other,away)< -.985f;
                    if (!through) { other=away; kind=t; }
                    continue;
                }
                float width=Battlefield.WallHalfWidth(t), gap=Battlefield.DistanceToLine(end,a,b);
                float sine=Mathf.Abs(inward.x*along.y-inward.y*along.x);
                if (gap>=width+.05f || sine<.2f) continue;
                side=true;
                butt=Mathf.Max(butt,Mathf.Clamp((width-gap)/sine,0,2*width));
            }
            if (through)
            {
                float bend=half*Mathf.Tan(Vector2.Angle(-inward,other)*.5f*Mathf.Deg2Rad);
                joint.Even=joint.Odd=bend;
                joint.Slant=Slant(inward,other);
                joint.Yields=First(other,inward);
                return joint;
            }
            if (side)
            {
                // The wall already standing runs on. This one butts into its face,
                // with every other course reaching in between its bags.
                joint.Even=-butt;
                joint.Odd=type==Works.Barrier ? -butt : -Mathf.Max(0,butt-.13f);
                joint.Yields=true;
                return joint;
            }
            if (ends==0) return joint;
            float angle=Vector2.Angle(-inward,other)*Mathf.Deg2Rad;
            bool first=kind==type ? First(inward,other) : type==Works.Barrier;
            joint.Yields=!first;
            if (ends>1)
            {
                float trim=half/Mathf.Max(.5f,Mathf.Sin(angle));
                joint.Even=junction || !first ? -trim : 0;
                joint.Odd=joint.Even+(type==Works.Barrier || joint.Even==0 ? 0 : .13f);
                return joint;
            }
            joint.Slant=Slant(inward,other);
            float tangent=Mathf.Tan(angle*.5f), theirs=Battlefield.WallHalfWidth(kind);
            bool cells=type==Works.Barrier && kind==type;
            if (angle<(cells ? 25 : 35)*Mathf.Deg2Rad)
            {
                joint.Even=joint.Odd=half*tangent;
                return joint;
            }
            if (cells)
            {
                // A square cell turns the corner and both runs start from its sides.
                joint.Corner=first;
                joint.Facing=angle<60*Mathf.Deg2Rad ? (inward-other).normalized : inward;
                joint.Even=joint.Odd=angle>.6f*Mathf.PI && !first ? -Mathf.Min(1.5f*half,half/Mathf.Sin(angle)) : -half;
                return joint;
            }
            float run=Mathf.Min(1.5f,tangent)*theirs, stop=-theirs*(1-Mathf.Abs(Mathf.Cos(angle)))/Mathf.Max(.3f,Mathf.Sin(angle));
            if (kind!=type) joint.Even=joint.Odd=first ? run : stop;
            else (joint.Even,joint.Odd)=first ? (run,stop) : (stop,run);
            return joint;
        }

        // Which of two walls runs through at a corner. Compare their bearings, so the
        // answer stays the same whichever was built first or drawn from the far end.
        static bool First(Vector2 a,Vector2 b)
        {
            static float Bearing(Vector2 v) => v.y<0 || v.y==0 && v.x<0 ? Mathf.Atan2(-v.y,-v.x) : Mathf.Atan2(v.y,v.x);
            return Bearing(a)<Bearing(b);
        }

        // Extra coil length per metre of offset to its left, positive past the end.
        static float Slant(Vector2 inward,Vector2 other)
        {
            float turn=Vector2.SignedAngle(-inward,other)*Mathf.Deg2Rad;
            return -Mathf.Clamp(Mathf.Tan(turn*.5f),-1,1);
        }
    }
}
