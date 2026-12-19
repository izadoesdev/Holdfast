using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Town
    {
        internal const int BlockCount=4, AllBlocks=(1<<BlockCount)-1;

        internal readonly struct Observation
        {
            readonly Town town;
            internal readonly int Seen;
            internal Observation(Town town,int seen) { this.town=town; Seen=seen; }
            internal BlockState Block(int i) => (Seen & (1<<i))!=0 ? town.Block(i) : null;
            internal int Required(int side) => town.RequiredBlocks(side,seen:Seen);
            internal int Held(int side) => town.Held(side,Seen);
            internal bool Empty => Seen==AllBlocks && town.Empty;

            internal BlockState Claim
            {
                get
                {
                    if (Seen==AllBlocks) return town.phase;
                    BlockState best=null;
                    for (int i=0;i<BlockCount;i++)
                    {
                        var b=Block(i);
                        if (b==null || b.Claimant==0) continue;
                        if (best==null || Mathf.Abs(b.Claim)>Mathf.Abs(best.Claim)) best=b;
                    }
                    return best;
                }
            }
        }

        // Planners have roll calls, not the live occupant list. A flag on the
        // radio doesn't tell them which unvisited street to counterattack.
        internal Observation Reported(CommandPost desk,int tick)
        {
            int seen=0;
            foreach (var g in desk.Units)
            {
                if (!g.Ready || g.ReportedAt<0 || tick-g.ReportedAt>=CommandPost.Expiry) continue;
                foreach (ref readonly var p in g.Reports)
                {
                    if (!p.CanReport || !p.OnField || p.At<0 || tick-p.At is <0 or >=CommandPost.Expiry) continue;
                    int block=BlockAt(p.Position);
                    if (block<0) continue;
                    seen|=1<<block;
                    if (seen==AllBlocks) return new Observation(this,seen);
                }
            }
            return new Observation(this,seen);
        }

        readonly Vector2[][] blocks=new Vector2[BlockCount][];
        readonly (Vector2 low,Vector2 high)[] bounds=new (Vector2,Vector2)[BlockCount];
        readonly (int first,int last)[] lots=new (int,int)[BlockCount];
        readonly Vector2[] posts=new Vector2[BlockCount], outerPosts=new Vector2[BlockCount];
        readonly string[] names=new string[BlockCount];

        internal IReadOnlyList<Vector2> Outline(int index) => blocks[index];
        internal string BlockName(int index) => names[index];

        // Each outline starts at the junction and shares its first and last
        // street with the adjacent blocks. Only the outer lots bound a pickup.
        internal (int first,int last) OuterLots(int index) => lots[index];

        (int first,int last) FindOuterLots(int index)
        {
            var path=blocks[index];
            var previous=blocks[(index+BlockCount-1)%BlockCount];
            var next=blocks[(index+1)%BlockCount];
            int first=1,last=path.Length-1;
            while (first<last && path[first+1]==previous[previous.Length-first-1]) ++first;
            while (last>first && path[last-1]==next[path.Length-last+1]) --last;
            return (first,last);
        }
        internal Vector2 BlockCenter(int index) => posts[index];
        internal Vector2 OuterPost(int index) => outerPosts[index];

        // Keep one rally point off the central crossing in each block. Use the
        // surveyed lot edges so the two orders still work on irregular streets.
        Vector2 SideStreet(Routes routes,int index)
        {
            var (first,last)=OuterLots(index);
            var outline=blocks[index];
            var inner=posts[index];
            var best=inner;
            float score=0;
            for (int j=first;j<last;j++)
            {
                for (int sample=1;sample<=3;sample++)
                {
                    var edge=Vector2.Lerp(outline[j],outline[j+1],sample*.25f);
                    var goal=Vector2.MoveTowards(edge,inner,9);
                    if (!routes.NearestReachable(inner,goal,Travel.Foot,out var at,5) || BlockAt(at)!=index) continue;
                    float space=float.PositiveInfinity;
                    for (int k=0;k<outline.Length;k++)
                        space=Mathf.Min(space,Battlefield.DistanceToLine(at,outline[k],outline[(k+1)%outline.Length]));
                    float value=Mathf.Min(9,space)*3+Mathf.Min(36,Vector2.Distance(inner,at));
                    if (space<4 || value<=score) continue;
                    score=value;
                    best=at;
                }
            }
            return best;
        }

        // Public flag colors cover land inside the town. Test the whole ring of
        // ground just outside its actual lots, never the painted blocks themselves.
        int[] perimeter, approaches;

        internal void MapApproaches(Battlefield map,byte[] cost)
        {
            const int cell=ControlHistory.Cell;
            const float radius=SearchRadius+Skirmish.PresenceReach;
            var rim=new List<int>();
            var near=new List<int>();
            int width=map.Width/cell;
            for (int y=Mathf.Max(0,(int)(Center.y-radius)/cell);y<=Mathf.Min(map.Height/cell-1,(int)(Center.y+radius)/cell);y++)
            for (int x=Mathf.Max(0,(int)(Center.x-radius)/cell);x<=Mathf.Min(width-1,(int)(Center.x+radius)/cell);x++)
            {
                int index=y*width+x;
                if (cost[index]==255) continue;
                var p=new Vector2((x+.5f)*cell,(y+.5f)*cell);
                if (Contains(p)) { near.Add(index); continue; }
                float gap=radius;
                for (int i=0;i<BlockCount;i++)
                {
                    var (first,last)=OuterLots(i);
                    var path=blocks[i];
                    for (int j=first;j<last;j++)
                        gap=Mathf.Min(gap,Battlefield.DistanceToLine(p,path[j],path[j+1]));
                }
                if (gap<=cell) rim.Add(index);
                else if (gap<=Skirmish.PresenceReach) near.Add(index);
            }
            perimeter=rim.ToArray();
            approaches=near.ToArray();
        }

        bool Surrounded(ControlHistory field)
        {
            if (perimeter.Length==0) return false;
            foreach (int cell in perimeter)
            {
                var (own,foe)=field.At(cell);
                if (own<ControlHistory.BorderLevel || foe>=ControlHistory.BorderLevel) return false;
            }
            foreach (int cell in approaches)
                if (field.At(cell).foe>=ControlHistory.BorderLevel) return false;
            return true;
        }

        internal bool BeyondGate(Vector2 at) => BlockAt(at) is 1 or 2;

        // A click on the town name spreads a selection. Clicking the ground
        // still gives the player an exact destination.
        internal int Approach(Group group,int reserved,bool gate,int seen=AllBlocks)
        {
            float best=float.PositiveInfinity;
            int index=0;
            for (int i=0;i<BlockCount;i++)
            {
                if (gate && i is not (1 or 2)) continue;
                var b=Block(i);
                // Relieve an exposed post before opening another street.
                int priority=(reserved & (1<<i))!=0 ? 4 : (seen & (1<<i))==0 ? 0 :
                    b.Owner==group.Side && (b.Empty || b.Contested || b.Claimant!=0) ? -1 :
                    b.Owner==group.Side ? 3 :
                    b.Claimant==group.Side && !b.Contested ? 2 :
                    b.Owner!=0 ? 1 : 0;
                float score=priority*(SearchRadius*2)+Vector2.Distance(group.Position,posts[i]);
                if (score>=best) continue;
                best=score;
                index=i;
            }
            return index;
        }

        // Crossings on a shared street belong to one side only. The same
        // outline drives orders, map shading, house positions and capture.
        internal int BlockAt(Vector2 at)
        {
            if ((at-Center).sqrMagnitude>SearchRadius*SearchRadius) return -1;
            for (int i=0;i<BlockCount;i++)
            {
                var (low,high)=bounds[i];
                if (at.x<low.x || at.x>high.x || at.y<low.y || at.y>high.y) continue;
                var path=blocks[i];
                bool inside=false;
                var a=path[path.Length-1];
                foreach (var b in path)
                {
                    if ((a.y>at.y)!=(b.y>at.y) && at.x<a.x+(at.y-a.y)*(b.x-a.x)/(b.y-a.y))
                        inside=!inside;
                    a=b;
                }
                if (inside) return i;
            }
            return -1;
        }

        // Local metres from the junction. In clockwise order from the west,
        // each outline follows two through roads and the last occupied lots.
        // The recommended foot destination is inside the block, off the road.
        static readonly string[,] cityBlocks =
        {
            { "Boiler yard","Press shop","Dispatch","Loading bays" },
            { "Garden walk","Orchard","Park gates","West lawn" },
            { "North arcade","East court","Station steps","Civic row" },
            { "Signal box","Sidings","Freight office","West depot" },
            { "West tower","High court","East terrace","South flats" }
        };

        void InitBlocks(Battlefield map,int index)
        {
            int next=0;
            void Plot(string name,Vector2 post,params Vector2[] outline)
            {
                names[next]=name;
                posts[next]=Center+post;
                var low=Center;
                var high=Center;
                for (int i=0;i<outline.Length;i++)
                {
                    outline[i]+=Center;
                    low=Vector2.Min(low,outline[i]);
                    high=Vector2.Max(high,outline[i]);
                }
                bounds[next]=(low,high);
                blocks[next++]=outline;
            }

            if (map.Layout.Id==Siltline.District.Foundry)
            {
                // The four wards share the two through streets, clockwise from the northwest.
                for (int i=0;i<BlockCount;i++)
                {
                    int dx=i is 0 or 3 ? -1 : 1, dy=i<2 ? 1 : -1;
                    var x=new Vector2(52*dx,0);
                    var y=new Vector2(0,52*dy);
                    Plot(cityBlocks[index,i],new(17*dx,17*dy),Vector2.zero,
                        i%2==0 ? x : y,x+y,i%2==0 ? y : x);
                }
            }
            else switch(index)
            {
                case 0: // West Wells
                    Plot("Coaching inn",new(-17,17),
                        Vector2.zero,new(-56,-4),new(-56,5),new(-41,46),new(6,59),new(14,56),new(20,48),new(10,39),new(5,30));
                    Plot("North farms",new(14,15),
                        Vector2.zero,new(5,30),new(10,39),new(20,48),new(45,18),new(48,10),new(45,1));
                    Plot("Schoolhouse",new(15,-19),
                        Vector2.zero,new(45,1),new(37,-15),new(9,-53),new(1,-56),new(-11,-53),new(-4,-30));
                    Plot("South barns",new(-13,-17),
                        Vector2.zero,new(-4,-30),new(-11,-53),new(-25,-48),new(-53,-30),new(-56,-22),new(-56,-4));
                    break;
                case 1: // Quarry
                    Plot("Tenements",new(-19,15),
                        Vector2.zero,new(-57,2),new(-59,9),new(-56,17),new(-24,52),new(-12,57),new(-4,36));
                    Plot("Hill mills",new(16,15),
                        Vector2.zero,new(-4,36),new(-12,57),new(0,62),new(8,59),new(45,2),new(30,-1));
                    Plot("Smithy",new(11,-25),
                        Vector2.zero,new(30,-1),new(45,2),new(47,-8),new(42,-31),new(33,-55),new(25,-58),new(13,-58),new(5,-36));
                    Plot("Old ruins",new(-7.5f,-12.5f),
                        Vector2.zero,new(5,-36),new(13,-58),new(-1,-57),new(-41,-44),new(-50,-25),new(-57,2));
                    break;
                case 2: // Salt Market
                    // Follow the fork so a squad arriving at the bazaar stays on its side of the street.
                    var fork=new Vector2(-5,30);
                    Plot("Grand Bazaar",new(-10.5f,29.5f),
                        Vector2.zero,new(-18,0),new(-36,-5),new(-46,-10),new(-58,-21),new(-53,20),new(-38,54),new(-15,37),fork,new(-2,18));
                    Plot("Merchants’ row",new(7,25),
                        Vector2.zero,new(-2,18),fork,new(-15,37),new(-38,54),new(-33,62),new(-25,65),new(55,27),new(58,19),new(57,15),new(47,8),new(30,2));
                    Plot("Caravanserai",new(20.5f,-17.5f),
                        Vector2.zero,new(30,2),new(47,8),new(57,15),new(45,-31),new(28,-55),new(17,-44),new(7,-29),new(3,-18));
                    Plot("South arcades",new(-3,-23),
                        Vector2.zero,new(3,-18),new(7,-29),new(17,-44),new(28,-55),new(23,-62),new(15,-65),new(-55,-30),new(-58,-21),new(-46,-10),new(-36,-5),new(-18,0));
                    break;
                case 3: // Kilns
                    Plot("Weaving works",new(-18,19),
                        Vector2.zero,new(-30,0),new(-56,-4),new(-59,6),new(-56,14),new(-24,50),new(-12,55),new(-4,30));
                    Plot("Granaries",new(11,18),
                        Vector2.zero,new(-4,30),new(-12,55),new(0,60),new(29,53),new(47,45),new(50,37),new(54,-4),new(30,0));
                    Plot("Smithy",new(19,-15),
                        Vector2.zero,new(30,0),new(54,-4),new(54,-12),new(51,-20),new(8,-53),new(2,-30));
                    Plot("South mills",new(-16,-12),
                        Vector2.zero,new(2,-30),new(8,-53),new(-2,-58),new(-36,-42),new(-46,-34),new(-56,-4),new(-30,0));
                    break;
                case 4: // East Gate
                    Plot("Post office",new(-12,20),
                        Vector2.zero,new(-56,-3),new(-57,7),new(-47,32),new(-29,48),new(1,59),new(14,52),new(4,30));
                    Plot("Coaching inn",new(13,16),
                        Vector2.zero,new(4,30),new(14,52),new(49,24),new(52,16),new(53,4),new(30,-1));
                    Plot("Clock hall",new(12,-20),
                        Vector2.zero,new(30,-1),new(53,4),new(55,-24),new(52,-32),new(29,-54),new(21,-57),new(8,-56),new(-20,-48),new(-11,-40),new(-5,-30));
                    Plot("West barns",new(-15,-14),
                        Vector2.zero,new(-5,-30),new(-11,-40),new(-20,-48),new(-28,-45),new(-51,-18),new(-56,-3));
                    break;
            }
            for (int i=0;i<BlockCount;i++)
            {
                lots[i]=FindOuterLots(i);
                if (!map.Routes.NearestReachable(map.Yard,posts[i],Travel.Foot,out var at,8) || BlockAt(at)!=i)
                    throw new System.InvalidOperationException("No approach to "+Name+" / "+names[i]);
                posts[i]=at;
                outerPosts[i]=SideStreet(map.Routes,i);
            }
        }
    }
}
