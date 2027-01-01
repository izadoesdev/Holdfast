using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Town
    {
        internal const int BlockCount=4, AllBlocks=(1<<BlockCount)-1;

        // A post as somebody last saw it. The state is a copy, so what happens there afterwards stays unknown.
        internal readonly struct Sight
        {
            internal readonly BlockState State;
            internal readonly int At;
            internal Sight(BlockState state,int at) { State=state; At=at; }
        }

        // What one army knows of this town: what its people last saw, the look on its way by radio
        // and the last one headquarters has heard of.
        internal sealed class Memory
        {
            internal readonly Sight[] Seen=new Sight[BlockCount], Sent=new Sight[BlockCount], Heard=new Sight[BlockCount];
            internal readonly Person[] Lookouts=new Person[BlockCount];

            // A section passes on what it saw with its next roll call, one look at a time.
            internal void Hear(Skirmish game)
            {
                for (int i=0;i<BlockCount;i++)
                {
                    if (Lookouts[i] is { } p && game.Desk(p.Team.Side).Units[p.Team.Id].ReportedAt<Sent[i].At) continue;
                    Heard[i]=Sent[i];
                    Sent[i]=Seen[i];
                }
            }

            internal void See(int i,BlockState live,Person lookout,int tick)
            {
                var last=Seen[i].State;
                Seen[i]=new Sight(last==live ? last : live with { },tick);
                // Nothing is on the air, or it was somebody else's look.
                if (Heard[i].At==Sent[i].At || lookout?.Team!=Lookouts[i]?.Team) Sent[i]=Seen[i];
                Lookouts[i]=lookout;
            }
        }

        readonly Memory[] memories={ new(),new(),new(),new() };
        internal Memory Known(int side) => memories[MatchRules.IndexOf(side)];

        // Everybody looks once a second. A guard under fire is back at his window within 26 ticks,
        // so he misses two looks at most before the post counts as out of sight.
        const int InSight=3*Production.TicksPerSecond;
        internal Observation Watched(int side,int tick) => new(this,side,Known(side).Seen,tick-InSight);
        internal Observation Reported(int side,int tick) => new(this,side,Known(side).Heard,tick-CommandPost.Expiry+1);
        // The streets as they are, for the rules themselves and a match without fog.
        internal Observation Live => new(this,AllBlocks);

        // The four streets as far as they are known. The flag and what it pays are public.
        internal readonly struct Observation
        {
            readonly Town town;
            readonly Sight[] sights;
            readonly int alliance;
            internal readonly int Seen;

            internal Observation(Town town,int seen) { this.town=town; Seen=seen; sights=null; alliance=0; }
            internal Observation(Town town,int side,Sight[] sights,int since) : this(town,0)
            {
                alliance=town.layout.Alliance(side);
                this.sights=sights;
                for (int i=0;i<BlockCount;i++)
                    if (sights[i].State!=null && sights[i].At>=since) Seen|=1<<i;
            }

            internal BlockState Block(int i) => (Seen & (1<<i))==0 ? null : sights==null ? town.control[i] : sights[i].State;
            // However long ago that was. No state means nobody has been there yet.
            internal Sight Last(int i) => sights==null ? default : sights[i];

            internal int Held(int side)
            {
                int count=0;
                for (int i=0;i<BlockCount;i++) if (side!=0 && Block(i)?.Scoring==side) ++count;
                return count;
            }

            internal int Required(int side,int forecast=-1)
            {
                // The public contest cancels the one-block bonus before the street reports arrive.
                if (side==0 || sights!=null && town.Contested) return FrontBlocks;
                // Only our own perimeter is known. Their flag proves at least one block until reports show more.
                bool onePossible=sights!=null && side!=alliance ? town.Owner==side :
                    (town.FriendlyGround & (1<<MatchRules.IndexOf(side)))!=0;
                if (!onePossible) return FrontBlocks;
                for (int i=0;i<BlockCount;i++)
                {
                    if (Block(i) is not { } b) continue;
                    if (b.Contested || b.Claimant!=0 && b.Claimant!=side && !b.Receding) return FrontBlocks;
                    if (b.Owner==0 || b.Owner==side) continue;
                    if (forecast>=0 && b.ExpiresIn(forecast)<=0) continue;
                    return FrontBlocks;
                }
                return 1;
            }

            // With every street known, only a claim on the holder's own blocks moves the flag.
            internal BlockState Claim
            {
                get
                {
                    BlockState best=null;
                    var progress=(-1,false);
                    bool split=false;
                    for (int i=0;i<BlockCount;i++)
                    {
                        if (Block(i) is not { Claimant: not 0 } b || Seen==AllBlocks && town.Owner!=0 && b.Owner!=town.Owner) continue;
                        var rank=(Mathf.Abs(b.Claim),!b.Receding);
                        if (rank.CompareTo(progress)>0)
                        {
                            progress=rank;
                            best=b;
                            split=false;
                        }
                        else if (rank==progress && b.Claimant!=best.Claimant) split=true;
                    }
                    return split ? null : best;
                }
            }

            // Only count down when a block needed for control goes empty.
            internal int VacantSeconds
            {
                get
                {
                    int youngest=int.MaxValue,second=int.MaxValue;
                    for (int i=0;i<BlockCount;i++)
                    {
                        if (Block(i) is not { Owner: not 0 } b || b.Owner!=town.Owner ||
                            (town.Income!=0 ? b.Income==0 : town.Scoring!=0 && b.Scoring==0)) continue;
                        int age=b.VacantSeconds;
                        if (age<youngest) { second=youngest; youngest=age; }
                        else if (age<second) second=age;
                    }
                    int atRisk=Required(town.Owner)==1 ? youngest : second;
                    return atRisk==int.MaxValue ? 0 : atRisk;
                }
            }

            internal bool Empty => Seen==AllBlocks && VacantSeconds>0 && town.Scoring!=0;

            internal bool SecureFor(int side)
            {
                if (side==0 || town.Owner!=side || town.Contested || VacantSeconds>0) return false;
                for (int i=0;i<BlockCount;i++) if (Block(i) is { } b && b.Owner==side && b.Claimant!=0) return false;
                return true;
            }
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

        // Break equal route scores to the right of the approach, then farther ahead.
        bool Prefer(Vector2 from,Vector2 at,Vector2 other)
        {
            var forward=Center-from;
            if (forward==Vector2.zero) forward=Vector2.up;
            var delta=at-other;
            float right=delta.x*forward.y-delta.y*forward.x;
            return right>0 || right==0 && Vector2.Dot(delta,forward)>0;
        }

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
                    // Within a centimetre two places are equally good, or rounding would choose between them.
                    if (space<4 || value<score-.01f || value<score+.01f && !Prefer(inner,at,best)) continue;
                    score=value;
                    best=at;
                }
            }
            return best;
        }

        // Public flag colors cover land inside the town. Test the whole ring of
        // ground just outside its actual lots, never the painted blocks themselves.
        internal int[] perimeter, approaches;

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
                float gap=radius;
                for (int i=0;i<BlockCount;i++)
                {
                    var (first,last)=OuterLots(i);
                    var path=blocks[i];
                    for (int j=first;j<last;j++)
                        gap=Mathf.Min(gap,Battlefield.DistanceToLine(p,path[j],path[j+1]));
                }
                // Ground whose centre lies on the outline itself belongs to the lots, on every side alike.
                bool inside=gap<.01f || Contains(p);
                if (!inside && gap<=cell) rim.Add(index);
                else if (inside || gap<=Skirmish.PresenceReach) near.Add(index);
            }
            perimeter=rim.ToArray();
            approaches=near.ToArray();
        }

        static bool OpenCell(ControlHistory field,int cell) => field.At(cell).own<ControlHistory.BorderLevel;

        bool Surrounded(ControlHistory field)
        {
            if (perimeter.Length==0 || Disputed(field)) return false;
            foreach (int cell in perimeter)
                if (OpenCell(field,cell)) return false;
            return true;
        }

        // Enemy ground on the ring or the streets behind it.
        internal bool Disputed(ControlHistory field)
        {
            if (!field.Disputes.TryGetValue(this,out bool disputed)) field.Disputes[this]=disputed=EnemyOn(field);
            return disputed;
        }

        bool EnemyOn(ControlHistory field)
        {
            foreach (int cell in perimeter)
                if (field.At(cell).foe>=ControlHistory.BorderLevel) return true;
            foreach (int cell in approaches)
                if (field.At(cell).foe>=ControlHistory.BorderLevel) return true;
            return false;
        }

        // The block that closes most of the ring when one squad and its yard are
        // all that hold the town. Fixed by the streets, so measured once.
        readonly int[] keystones=new int[4];
        internal int Keystone(int side) => keystones[MatchRules.IndexOf(side)];

        internal void ChoosePosts(ControlHistory field,byte[] cost,Vector2 yard,byte[] support,int army)
        {
            int fewest=int.MaxValue;
            for (int i=0;i<BlockCount;i++)
            {
                field.Presence(cost,yard,ControlHistory.YardReach,true);
                field.Presence(cost,posts[i],Skirmish.PresenceReach,true,support);
                field.Survey(cost,ref field.Seeds,yard);
                int open=0;
                foreach (int cell in perimeter)
                    if (OpenCell(field,cell)) ++open;
                field.ResetDistrict();
                if (open>fewest || open==fewest && !Prefer(yard,posts[i],posts[keystones[army]])) continue;
                fewest=open;
                keystones[army]=i;
            }
        }

        // The nearest stretch of the ring still short of friendly ground. An
        // enemy claim needs a fight, never a patrol.
        internal Vector2? OpenEdge(ControlHistory field,Vector2 from,int width,List<Vector2> skip)
        {
            Vector2? best=null;
            float nearest=float.PositiveInfinity;
            foreach (int cell in perimeter)
            {
                if (!OpenCell(field,cell)) continue;
                var at=new Vector2((cell%width+.5f)*ControlHistory.Cell,(cell/width+.5f)*ControlHistory.Cell);
                float d=(at-from).sqrMagnitude;
                if (d>nearest || d==nearest && !Prefer(from,at,best.Value) || Missed(at)) continue;
                nearest=d;
                best=at;
            }
            return best;

            bool Missed(Vector2 at)
            {
                foreach (var p in skip) if ((p-at).sqrMagnitude<20*20) return true;
                return false;
            }
        }

        readonly int goals;
        internal bool Gate => goals!=AllBlocks;
        internal bool IsGoal(int block) => block>=0 && (goals & (1<<block))!=0;
        internal bool BeyondGate(Vector2 at) => IsGoal(BlockAt(at));
        // The ground of both exits, every eight metres, to tell how much of it somebody overlooks.
        internal readonly Vector2[] Exits;

        Vector2[] ExitGround()
        {
            const int step=2*ControlHistory.Cell;
            var ground=new List<Vector2>();
            for (int x=-SearchRadius;x<SearchRadius;x+=step)
            for (int y=-SearchRadius;y<SearchRadius;y+=step)
            {
                var at=Center+new Vector2(x,y);
                if (BeyondGate(at)) ground.Add(at);
            }
            return ground.ToArray();
        }

        // Whether this side has taken an exit and still has a squad in it.
        internal bool ExitHeld(int side)
        {
            for (int i=0;i<BlockCount;i++) if (IsGoal(i) && control[i].Income==side && control[i].VacantSeconds==0) return true;
            return false;
        }
        internal int Reservations(int assigned) => (assigned & goals)==goals ? 0 : assigned;

        internal int AssignedBlocks(IReadOnlyList<Group> groups,int tick,List<Group> moving=null)
        {
            int assigned=0;
            foreach (var ally in groups)
            {
                if (!ally.Stats.Human && !Holds(ally,tick) || !ally.Ready || ally.Riding!=null || moving?.Contains(ally)==true) continue;
                int index=BlockAt(ally.EnRoute || ally.Pending ? ally.Destination : ally.Position);
                if (index>=0) assigned|=1<<index;
            }
            return assigned;
        }

        // A click on the town name spreads a selection. Clicking the ground
        // still gives the player an exact destination.
        internal int Approach(Group group,int reserved,Observation? known=null)
        {
            reserved=Reservations(reserved);
            var streets=known ?? Live;
            float best=float.PositiveInfinity;
            int index=0;
            int ours=layout.Alliance(group.Side);
            for (int i=0;i<BlockCount;i++)
            {
                if (!IsGoal(i)) continue;
                var b=streets.Block(i);
                // Relieve an exposed post before opening another street.
                int priority=(reserved & (1<<i))!=0 ? 4 : b==null ? 0 :
                    b.Owner==ours && (b.Empty || b.Contested || b.Claimant!=0) ? -1 :
                    b.Owner==ours ? 3 :
                    b.Claimant==ours && !b.Contested ? 2 :
                    b.Owner!=0 ? 1 : 0;
                float score=priority*(SearchRadius*2)+Vector2.Distance(group.Position,posts[i]);
                if (score>best || score==best && !Prefer(group.Position,posts[i],posts[index])) continue;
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
        static readonly string[] quarters={ "Northwest","Northeast","Southeast","Southwest" };
        static readonly string[,] cityBlocks =
        {
            { "Boiler yard","Press shop","Dispatch","Loading bays" },
            { "Garden walk","Orchard","Park gates","West lawn" },
            { "North arcade","East court","Station steps","Civic row" },
            { "Signal box","Sidings","Freight office","West depot" },
            { "West tower","High court","East terrace","South flats" }
        };

        // At a grid corner the same post samples opposite cells when the map turns.
        // At a wall corner gather opposite the blocked cell so both flanks have room.
        Vector2 RallyPoint(Routes routes,Vector2 post)
        {
            if (post.x!=(int)post.x || post.y!=(int)post.y) return post;
            var best=post;
            var room=Vector2.zero;
            int clear=0;
            for (int x=-1;x<=1;x+=2)
            for (int y=-1;y<=1;y+=2)
            {
                var cell=post+new Vector2(x,y)*.5f;
                if (!routes.Reachable(Center,cell,Travel.Foot)) continue;
                room+=cell-post;
                if (clear++==0 || Prefer(post,cell,best)) best=cell;
            }
            // Four offsets cancel. Three sum to the centre opposite the wall.
            return clear>=3 ? post+room : best;
        }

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

            if (map.Layout.Id!=Siltline.District.RedSalt)
            {
                // The four wards share the two through streets, clockwise from the northwest.
                for (int i=0;i<BlockCount;i++)
                {
                    int dx=i is 0 or 3 ? -1 : 1, dy=i<2 ? 1 : -1;
                    var x=new Vector2(52*dx,0);
                    var y=new Vector2(0,52*dy);
                    Plot(map.Layout.Id==Siltline.District.Foundry ? cityBlocks[index,i] : quarters[i],new(17*dx,17*dy),Vector2.zero,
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
                    Plot("Schoolhouse",new(11,-19),
                        Vector2.zero,new(45,1),new(37,-15),new(9,-53),new(1,-56),new(-11,-53),new(-4,-30));
                    Plot("South barns",new(-13,-17),
                        Vector2.zero,new(-4,-30),new(-11,-53),new(-25,-48),new(-53,-30),new(-56,-22),new(-56,-4));
                    break;
                case 1: // Quarry
                    Plot("Tenements",new(-19,15),
                        Vector2.zero,new(-57,2),new(-59,9),new(-56,17),new(-24,52),new(-12,57),new(-4,36));
                    Plot("Hill mills",new(16,15),
                        Vector2.zero,new(-4,36),new(-12,57),new(0,62),new(8,59),new(45,2),new(30,-1));
                    Plot("Smithy",new(6,-18),
                        Vector2.zero,new(30,-1),new(45,2),new(47,-8),new(42,-31),new(33,-55),new(25,-58),new(13,-58),new(5,-36));
                    Plot("Old ruins",new(-11,-18),
                        Vector2.zero,new(5,-36),new(13,-58),new(-1,-57),new(-41,-44),new(-50,-25),new(-57,2));
                    break;
                case 2: // Salt Market
                    // Follow the fork so a squad arriving at the bazaar stays on its side of the street.
                    // The southern quarters are the northern ones turned round the crossing, like the streets themselves.
                    var fork=new Vector2(-5,30);
                    Vector2[] bazaar={ Vector2.zero,new(-18,0),new(-36,-5),new(-46,-10),new(-58,-21),new(-53,20),new(-38,54),new(-15,37),fork,new(-2,18) };
                    Vector2[] row={ Vector2.zero,new(-2,18),fork,new(-15,37),new(-38,54),new(-33,62),new(-25,65),new(55,27),new(58,21),new(46,10),new(36,5),new(18,0) };
                    Vector2[] Turned(Vector2[] outline) => System.Array.ConvertAll(outline,p=>-p);
                    var caravans=Turned(bazaar);
                    var arcades=Turned(row);
                    Plot("Grand Bazaar",new(-14,32),bazaar);
                    Plot("Merchants’ row",new(5,25),row);
                    Plot("Caravanserai",new(14,-32),caravans);
                    Plot("South arcades",new(-5,-25),arcades);
                    break;
                case 3: // Kilns
                    Plot("Weaving works",new(-6,18),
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
                var goal=RallyPoint(map.Routes,posts[i]);
                if (!map.Routes.NearestReachable(map.Yard,goal,Travel.Foot,out var at,8) || BlockAt(at)!=i)
                    throw new System.InvalidOperationException("No approach to "+Name+" / "+names[i]);
                posts[i]=at;
                outerPosts[i]=SideStreet(map.Routes,i);
            }
        }
    }
}
