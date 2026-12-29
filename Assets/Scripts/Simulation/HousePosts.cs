using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Where men can stand in a house of the city, how they get there and what stops a round. All of it follows from the plan.
    internal sealed partial class HousePlan
    {
        internal struct Stand
        {
            internal Vector2 At,Facing,Cover;
            internal int Storey;
            internal float Wide,Sill; // Half the width of the opening, and its height above the floor.
            internal bool Open;       // No sill to get down behind.
            internal Vector3[] Via;   // From the front door, as x, z and storey.
        }

        // One bit each in the state of a house (Structure.lostMask, StructureFire.Closed).
        internal const int MostStands=64;
        internal readonly List<Stand> Stands=new();
        // The middle of the front door in the face of the wall, half its width and its height.
        internal Vector2 Entry { get; private set; }
        internal float DoorWide { get; private set; }
        internal float DoorHigh { get; private set; }
        // The front door has a leaf. A porch and a shop stand open.
        internal bool Leaf => Front!=null && Front.Openings[FrontGap].Kind==Gap.Door;
        // The storeys men can get to.
        internal int Reached => HasWell ? Floors : 1;
        // Foot and head of each flight, seen from above.
        internal Vector2 Foot { get; private set; }
        internal Vector2 Head { get; private set; }
        // Where the beams of a helicopter hang over the roof: both ropes have flat ground under them. Null where they would not.
        internal Vector2? Drop { get; private set; }

        // Beside a wall a man with his load walks this far off it. At a window he stands as in every other house.
        const float Aside=.45f, Inside=.55f, Body=.3f;

        // From one room to the next, through a door or over the open roof.
        struct Passage { internal int A,B; internal bool AlongX; internal float Line,From,To,Deep; }

        // Every stop on a way and the one before it, -1 at the front door. A way is its last stop, so all that lead through
        // the same rooms share them.
        readonly List<(Vector3 at,int before)> stops=new();
        int Stop(Vector2 at,float storey,int before)
        {
            stops.Add((new(at.x,at.y,storey),before));
            return stops.Count-1;
        }
        int Past(in Turn turn,int storey,int way)
        {
            if (turn.Count>0) way=Stop(turn.First,storey,way);
            return turn.Count>1 ? Stop(turn.Second,storey,way) : way;
        }

        void Settle()
        {
            if (Front==null) return;
            stops.Clear();
            var gap=Front.Openings[FrontGap];
            Entry=new((gap.From+gap.To)*.5f,Front.Line);
            DoorWide=Mathf.Min((gap.To-gap.From)*.5f,1.1f);
            DoorHigh=gap.Head-Deck(0);
            int start=Front.Room, stairs=Rooms.FindIndex(r=>r.Use==Use.Stairs);
            var at=Entry+Vector2.up*Aside;
            if (HasWell) (Foot,Head)=(InWell(-Aside,Flight*.5f),InWell(-Aside,WellWide-Flight*.5f));
            int up=-1;
            for (int s=0;s<=Reached;s++)
            {
                bool roof=s==Floors;
                if (roof && !HasWell) break;
                var ways=Spread(s,start,at,up);
                if (roof) Parapets(s,ways);
                else Windows(s,ways);
                if (roof || !HasWell || ways[stairs]<0) break;
                up=ways[stairs];
                if (!Round(stops[up].at,Foot,s,stairs,out var turn)) break;
                up=Climb(s,Stop(Foot,s,Past(turn,s,up)));
                start=stairs;
                at=Head;
                if (s+1<Floors) continue;
                // Through the door of the stair head.
                at=HeadDoor(HeadSide,Aside);
                up=Stop(at,Floors,Stop(HeadDoor(HeadSide,-Aside),Floors,up));
            }
            // With no window at all somebody can still stand in the open door.
            if (Stands.Count==0) Add(0,Stop(Entry+Vector2.up*Aside,0,Stop(Vector2.zero,0,-1)),Front,Entry.x,DoorWide,0);
            Hover();
            for (int extra=Stands.Count-MostStands, all=Stands.Count, k=extra;k>0;k--) Stands.RemoveAt(k*all/(extra+1));
        }

        // A point in the stairwell, along the flight and across it.
        Vector2 InWell(float along,float across)
        {
            bool z=WellWay.y!=0;
            if (WellWay.x+WellWay.y<0) along=WellDeep-along;
            return Well.min+(z ? new Vector2(across,along) : new Vector2(along,across));
        }

        // Up to the landing, round and up again, with a stop wherever the flight begins and ends.
        int Climb(int storey,int way)
        {
            const float end=WellDeep-Landing, middle=end+Landing*.5f, left=Flight*.5f, right=WellWide-Flight*.5f;
            void To(float along,float across,float level) => way=Stop(InWell(along,across),storey+level,way);
            To(0,left,0);
            To(end,left,.5f);
            To(middle,left,.5f);
            To(middle,right,.5f);
            To(end,right,.5f);
            To(0,right,1);
            To(-Aside,right,1);
            return way;
        }

        // The stair head can have its door ahead (0) or at either end of its landing, where the most roof lies before it.
        Vector2 HeadDoor(int side,float off) => side==0 ? InWell(-HeadLanding-Inner*.5f-off,WellWide*.5f) :
            InWell(-HeadLanding*.5f,side==1 ? -Inner*.5f-off : WellWide+Inner*.5f+off);

        int BestHeadSide()
        {
            int best=0;
            float most=0;
            for (int side=0;side<3;side++)
            {
                float open=0;
                while (open<3 && OnRoof(HeadDoor(side,Aside+open))) open+=.1f;
                if (open>most+.05f) (best,most)=(side,open);
            }
            return best;
        }

        List<Passage> passages;

        // The shortest way from the start to every room of a storey, up to the last door before it. -1 where none leads.
        int[] Spread(int storey,int start,Vector2 at,int before)
        {
            passages=Passages(storey);
            var ways=new int[Rooms.Count];
            Array.Fill(ways,-1);
            var length=new float[Rooms.Count];
            var done=new bool[Rooms.Count];
            Array.Fill(length,float.PositiveInfinity);
            // Out on the roof the door of the stair head may lead onto the room next to the stairs.
            if (storey==Floors) start=RoomAt(at,storey);
            if (start<0) return ways;
            ways[start]=Stop(at,storey,before);
            length[start]=0;
            while (true)
            {
                int here=-1;
                for (int i=0;i<done.Length;i++) if (!done[i] && ways[i]>=0 && (here<0 || length[i]<length[here])) here=i;
                if (here<0) return ways;
                done[here]=true;
                Vector2 from=stops[ways[here]].at;
                foreach (var p in passages)
                {
                    if (p.A!=here && p.B!=here) continue;
                    int next=p.A==here ? p.B : p.A;
                    // Nobody walks along behind a small step in the front.
                    if (done[next] || storey<Floors && Shallow(next)) continue;
                    // A is the room before the line, B the one behind it. Up on the roof nothing stands between two rooms, and
                    // there and through a wide opening they cross wherever the way is free, off the corners if there is room.
                    bool roof=storey==Floors;
                    float side=p.A==here ? -1 : 1, middle=(p.From+p.To)*.5f, reach=Mathf.Max(0,middle-p.From-Aside);
                    float straight=Mathf.Clamp(p.AlongX ? from.x : from.y,middle-reach,middle+reach);
                    float leave=!roof && Shallow(here) ? 0 : side*(Aside+p.Deep), enter=-side*(Aside+p.Deep);
                    foreach (float along in stackalloc[] { straight,middle-reach,middle,middle+reach })
                        if (!Cross(P(along,leave),P(along,enter)) && roof && !Cross(P(along,side*Body),P(along,-side*Body)))
                            Cross(P(along,0),P(along,0));

                    Vector2 P(float along,float off) => p.AlongX ? new(along,p.Line+off) : new(p.Line+off,along);
                    bool Cross(Vector2 near,Vector2 far)
                    {
                        if (!Round(from,near,storey,here,out var turn) || HasWell && !Clear(near,far,Keep(storey))) return false;
                        float way=length[here]+(near-from).magnitude+(far-near).magnitude+turn.Count*.5f;
                        if (way>=length[next]) return true;
                        length[next]=way;
                        ways[next]=Stop(near,storey,Past(turn,storey,ways[here]));
                        if (far!=near) ways[next]=Stop(far,storey,ways[next]);
                        return true;
                    }
                }
            }
        }

        int RoomAt(Vector2 at,int storey) => RoomAt(at) is var r && r>=0 && Rooms[r].Storeys>=storey ? r : -1;

        List<Passage> Passages(int storey)
        {
            var found=new List<Passage>();
            if (storey<Floors)
            {
                foreach (var wall in Walls)
                    if (wall.Part==Part.Partition && wall.Storey==storey)
                        foreach (var gap in wall.Openings)
                            found.Add(new Passage { A=wall.Room,B=wall.Beyond,AlongX=wall.AlongX,Line=wall.Line,From=gap.From,To=gap.To });
                // Straight across a narrow strip between two rooms.
                for (int i=0, all=found.Count;i<all;i++) for (int j=0;Shallow(found[i].B) && j<all;j++)
                {
                    var (a,b)=(found[i],found[j]);
                    if (a.AlongX!=b.AlongX || a.B!=b.A || Shallow(a.A) || Shallow(b.B)) continue;
                    float low=Mathf.Max(a.From,b.From), high=Mathf.Min(a.To,b.To);
                    if (high-low>2*Body) found.Add(new Passage { A=a.A,B=b.B,AlongX=a.AlongX,Line=(a.Line+b.Line)*.5f,Deep=(b.Line-a.Line)*.5f,From=low,To=high });
                }
                return found;
            }
            int Side(int i,int j) => At(i,j,storey-1);
            Runs(Side,(alongX,line,from,to,before,after)=>
            {
                if (before<0 || after<0) return;
                var along=alongX ? xs : zs;
                if (along[to]-along[from]<2*Aside+.2f) return;
                found.Add(new Passage { A=before,B=after,AlongX=alongX,Line=(alongX ? zs : xs)[line],From=along[from],To=along[to] });
            });
            return found;
        }

        // The stairs, or their head on the roof, with room for a body all round.
        Rect Keep(int storey)
        {
            var stairs=storey==Floors ? StairHead : Well;
            return Rect.MinMaxRect(stairs.xMin-Body,stairs.yMin-Body,stairs.xMax+Body,stairs.yMax+Body);
        }

        // The corners on the way round the stairs, two at most.
        struct Turn { internal int Count; internal Vector2 First,Second; }

        // Rooms are rectangles, so only the stairs can be in the way. False where there is no way round them.
        bool Round(Vector2 from,Vector2 to,int storey,int room,out Turn turn)
        {
            turn=default;
            if (!HasWell) return true;
            var block=Keep(storey);
            if (Clear(from,to,block)) return true;
            const float past=.02f;
            var (low,high)=(block.min-Vector2.one*past,block.max+Vector2.one*past);
            Span<Vector2> corners=stackalloc[]{ low,new(high.x,low.y),high,new(low.x,high.y) };
            float best=float.PositiveInfinity;
            for (int i=0;i<4;i++)
            {
                if (!Standable(corners[i],storey,room) || !Clear(from,corners[i],block)) continue;
                float first=(corners[i]-from).magnitude;
                if (Clear(corners[i],to,block) && first+(to-corners[i]).magnitude<best)
                {
                    best=first+(to-corners[i]).magnitude;
                    turn=new() { Count=1,First=corners[i] };
                }
                for (int side=1;side<4;side+=2)
                {
                    var next=corners[(i+side)%4];
                    float all=first+(next-corners[i]).magnitude+(to-next).magnitude;
                    if (all>=best || !Standable(next,storey,room) || !Clear(next,to,block)) continue;
                    best=all;
                    turn=new() { Count=2,First=corners[i],Second=next };
                }
            }
            return turn.Count>0;
        }

        // Room to stand between the stairs and the wall: inside the same room, or anywhere on the roof.
        bool Standable(Vector2 at,int storey,int room)
        {
            if (storey==Floors) return OnRoof(at);
            var a=Rooms[room].Area;
            return Rect.MinMaxRect(a.xMin+Body,a.yMin+Body,a.xMax-Body,a.yMax-Body).Contains(at);
        }

        bool OnRoof(Vector2 at)
        {
            for (int i=0;i<4;i++)
                if (RoomAt(at+new Vector2(i%2==0 ? -Body : Body,i<2 ? -Body : Body),Floors)<0) return false;
            return true;
        }

        static bool Clear(Vector2 from,Vector2 to,Rect block)
        {
            var way=to-from;
            float enter=0, leave=1;
            for (int axis=0;axis<2;axis++)
            {
                float low=block.min[axis]-from[axis], high=block.max[axis]-from[axis];
                if (Mathf.Abs(way[axis])<1e-6f) { if (low>=0 || high<=0) return true; continue; }
                float a=low/way[axis], b=high/way[axis];
                enter=Mathf.Max(enter,Mathf.Min(a,b));
                leave=Mathf.Min(leave,Mathf.Max(a,b));
            }
            return enter>=leave-1e-5f;
        }

        // One man to each metre and a half of opening.
        void Windows(int storey,int[] ways)
        {
            foreach (var wall in Walls)
            {
                if (wall.Part!=Part.Outside || wall.Storey!=storey) continue;
                foreach (var gap in wall.Openings)
                {
                    if (gap.Kind is not (Gap.Window or Gap.Shutter)) continue;
                    int men=Mathf.Max(1,Mathf.FloorToInt((gap.To-gap.From)/1.5f));
                    float wide=(gap.To-gap.From)/men;
                    for (int k=0;k<men;k++)
                    {
                        float along=gap.From+wide*(k+.5f);
                        if (WayTo(wall,along,storey,ways) is var way && way>=0) Add(storey,way,wall,along,wide*.5f,gap.Kind==Gap.Shutter ? 0 : gap.Sill-Deck(storey));
                    }
                }
            }
        }

        // Into a small step of the front they go straight from the room behind it.
        int WayTo(Wall wall,float along,int storey,int[] ways)
        {
            if (!Shallow(wall.Room)) return ways[wall.Room];
            foreach (var p in passages)
            {
                if (p.AlongX!=wall.AlongX || p.A!=wall.Room && p.B!=wall.Room || along<p.From+Body || along>p.To-Body) continue;
                int room=p.A==wall.Room ? p.B : p.A;
                if (Shallow(room) || ways[room]<0) continue;
                float line=p.Line+(p.A==room ? -Aside : Aside);
                var at=p.AlongX ? new Vector2(along,line) : new Vector2(line,along);
                if (Round(stops[ways[room]].at,at,storey,room,out var turn)) return Stop(at,storey,Past(turn,storey,ways[room]));
            }
            return -1;
        }

        // Behind the breast wall of the roof, three metres apart.
        void Parapets(int storey,int[] ways)
        {
            foreach (var wall in Walls)
            {
                if (wall.Part!=Part.Parapet || wall.Storey!=storey) continue;
                float length=wall.To-wall.From;
                int men=Mathf.Clamp(Mathf.RoundToInt(length/3),1,4);
                if (length<1.2f) continue;
                for (int k=0;k<men;k++)
                {
                    float along=wall.From+length*(k+.5f)/men, line=wall.Line+wall.Into*Inside;
                    int room=RoomAt(wall.AlongX ? new(along,line) : new(line,along),storey);
                    if (room>=0 && ways[room]>=0) Add(storey,ways[room],wall,along,length*.5f/men,Parapet);
                }
            }
        }

        void Add(int storey,int way,Wall wall,float along,float wide,float sill)
        {
            Vector2 P(float along,float off) => wall.AlongX ? new(along,wall.Line+wall.Into*off) : new(wall.Line+wall.Into*off,along);
            var at=P(along,Inside);
            if (!Round(stops[way].at,at,storey,wall.Part==Part.Parapet ? -1 : wall.Room,out var turn)) return;
            var facing=P(along,-1)-P(along,0);
            // The bent knee goes to the side with more wall beside the opening.
            float side=along-wall.From>wall.To-along ? -1 : 1;
            // Without the first stop, just inside the front door.
            int last=Past(turn,storey,way), length=0;
            for (int k=last;stops[k].before>=0;k=stops[k].before) length++;
            var via=new Vector3[length];
            for (int k=last;length>0;k=stops[k].before) via[--length]=stops[k].at;
            Stands.Add(new Stand { At=at,Facing=facing,Storey=storey,Wide=wide,Sill=sill,Open=sill<=0,Via=via,
                Cover=at-facing*.12f+(wall.AlongX ? new Vector2(side,0) : new Vector2(0,side))*.05f });
        }

        // Both ropes come down where the roof is clearest: as far from the stair head and the parapet as the men need to spread,
        // which is the width between the ropes. Among those, nearest to the middle of the house.
        void Hover()
        {
            if (!HasWell || !Stands.Exists(s=>s.Storey==Floors)) return;
            var best=(0f,float.PositiveInfinity);
            foreach (var room in Rooms)
            {
                if (room.Storeys<Floors) continue;
                for (float x=room.Area.xMin+.5f;x<room.Area.xMax;x+=.5f)
                for (float z=room.Area.yMin+.5f;z<room.Area.yMax;z+=.5f)
                {
                    var middle=new Vector2(x,z);
                    var across=Vector2.right*Structure.RopeSpan;
                    if (!Free(middle-across) || !Free(middle+across)) continue;
                    var rank=(-Mathf.Min(2*Structure.RopeSpan,Mathf.Min(Room(middle-across),Room(middle+across))),middle.sqrMagnitude);
                    if (rank.CompareTo(best)>=0) continue;
                    best=rank;
                    Drop=middle;
                }
            }

            bool Free(Vector2 at) => OnRoof(at) && !Keep(Floors).Contains(at);

            float Room(Vector2 at)
            {
                var shed=StairHead;
                float room=new Vector2(Mathf.Max(0,Mathf.Max(shed.xMin-at.x,at.x-shed.xMax)),Mathf.Max(0,Mathf.Max(shed.yMin-at.y,at.y-shed.yMax))).magnitude;
                foreach (var wall in Walls)
                {
                    if (wall.Part!=Part.Parapet || wall.Storey!=Floors) continue;
                    float along=wall.AlongX ? at.x : at.y, off=(wall.AlongX ? at.y : at.x)-wall.Line, past=along-Mathf.Clamp(along,wall.From,wall.To);
                    room=Mathf.Min(room,Mathf.Sqrt(off*off+past*past));
                }
                return room;
            }
        }

        // How much of the outer walls of the ground floor is left once the house is down, for each piece between the openings.
        internal IEnumerable<(Wall wall,Bounds left)> Stumps()
        {
            uint fall=PersonalKit.MixKey(Seed^0x5bd1e995u);
            foreach (var wall in Walls)
            {
                if (wall.Part!=Part.Outside || wall.Storey!=0) continue;
                foreach (var box in wall.Boxes())
                {
                    var left=box;
                    left.max=new(box.max.x,Mathf.Min(box.max.y,.4f+2.4f*Dice.Roll(ref fall)),box.max.z);
                    if (left.size.y>.1f) yield return (wall,left);
                }
            }
        }

        // What stops a round, as upright boxes in the frame of the house.
        internal Masonry Boxes(Laws.Heap heap)
        {
            var walls=new List<float>();
            var rooms=new List<float>();
            var floors=new List<float>();
            var ruin=new List<float>();
            foreach (var wall in Walls)
                foreach (var box in wall.Boxes()) Write(wall.Part==Part.Partition ? rooms : walls,box);
            foreach (var step in Steps) Write(rooms,step);
            foreach (var deck in Decks) Write(floors,deck);
            // The heap a step at a time, never above what is drawn, and the stumps that stick out of it. Two boxes across each other leave out the round corners of a step.
            int steps=Mathf.Max(1,Mathf.RoundToInt(heap.Top/Laws.RubbleStep));
            foreach (var (_,left) in Stumps())
            {
                var far=new Vector2(Mathf.Max(Mathf.Abs(left.min.x),Mathf.Abs(left.max.x)),Mathf.Max(Mathf.Abs(left.min.z),Mathf.Abs(left.max.z)));
                if (left.max.y>heap.At(far)) Write(ruin,left);
            }
            for (int i=1;i<=steps;i++)
            {
                float low=heap.Top*(i-1)/steps, high=heap.Top*i/steps, reach=heap.Spill-high/Laws.RubbleSlope;
                if (Half.x+reach<.2f || Half.y+reach<.2f) break; // The ridge.
                if (reach<=.4f) Step(reach,reach);
                else { Step(reach,.38f*reach); Step(.38f*reach,reach); }
                void Step(float x,float z) => Write(ruin,new Bounds(new(0,.5f*(low+high),0),new(2*(Half.x+x),high-low,2*(Half.y+z))));
            }
            var intact=walls.ToArray();
            var none=Array.Empty<float>();
            var laid=new string[Floors];
            Array.Fill(laid,"tile");
            return new Masonry { intact=intact,damaged=intact,rooms=rooms.ToArray(),floors=floors.ToArray(),fallen=ruin.ToArray(),
                bags=none,boards=none,underfoot=laid };

            static void Write(List<float> to,Bounds box)
            {
                var (low,high)=(box.min,box.max);
                to.Add(low.x); to.Add(low.y); to.Add(low.z);
                to.Add(high.x); to.Add(high.y); to.Add(high.z);
            }
        }
    }
}
