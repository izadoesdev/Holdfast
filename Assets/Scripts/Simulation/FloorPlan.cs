using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // One floor of a building from above, the way in at the bottom: metres from the middle, x to the right.
    // It is read from the walls that stop rounds, the posts men take and the ways they walk, so there is no
    // second list to keep in step. Public scenery only: who stands where comes from the roll calls.
    internal sealed class FloorPlan
    {
        // 0 on the ground, 1 upstairs, 2 on the roof, as in Structure.Level.
        internal int Level;
        // Height of the boards above the ground outside.
        internal float Deck;
        // Walls as they stand now, with what has been shot out of them left open.
        internal readonly List<Rect> Walls=new(), Windows=new(), Doors=new();
        // Post matches PersonReport.Post. Window indexes Windows, or is -1 behind a parapet or low wall.
        internal readonly List<(int Post,int Window,Vector2 At,Vector2 Facing)> Spots=new();
        // Each flight appears on both floors it joins.
        internal readonly List<(Rect Steps,Vector2 Foot,Vector2 Head,int From,int To)> Stairs=new();
    }

    public sealed partial class Structure
    {
        FloorPlan[] floors;
        (string model,int cuts,bool damaged,bool fallen,bool ways) drawn;

        // From the ground up. Built works have one floor, with their posts and slits but no walls, and so has a fallen
        // house, with what still stands of it. A house of the city shows its stairs once the ways through it are worked out,
        // so that nobody waits for that with the picture.
        internal FloorPlan[] Floors
        {
            get
            {
                var now=(Model,FractureRevision,Damaged,Collapsed,ways:City?.Known!=false);
                if (floors!=null && drawn==now) return floors;
                drawn=now;
                Settle();
                floors=new FloorPlan[Collapsed ? 1 : HasTerrace ? Levels+1 : Levels];
                for (int level=0;level<floors.Length;level++) floors[level]=DrawFloor(level);
                if (City!=null)
                {
                    for (int i=0;now.ways && !Collapsed && i<flights.Length;i++)
                        if (flights[i].foot!=flights[i].head) AddFlight(stops[flights[i].foot],stops[flights[i].head]);
                }
                else foreach (var way in ways)
                    for (int k=1;k<way.Length;k++) AddFlight(way[k-1],way[k]);
                return floors;
            }
        }

        // Height of a floor's boards above the ground outside, without working out what stands on them.
        internal float Deck(int level) => Floor+level*Pitch;

        // Where a point on the ground lies on the plan. The authored x runs the other way.
        internal Vector2 OnPlan(Vector2 world) => ToLocal(world).Mirrored();

        static Rect Flip(float[] box,int i) => Rect.MinMaxRect(-box[i+3],box[i+2],-box[i],box[i+5]);

        FloorPlan DrawFloor(int level)
        {
            float deck=Deck(level);
            var plan=new FloorPlan { Level=level,Deck=deck };
            if (City!=null && !Collapsed) Standing(plan,WallBlocks,deck+.6f);
            else if (level==Levels) Parapet(plan);
            else if (Walled && Collapsed) Standing(plan,Fallen,geometry[0].Storey+.8f);
            else if (Walled)
            {
                // Chest height where the men stand, which in a shed is up on the walkway along the windows.
                float chest=0;
                for (int post=0;post<posts.Length;post++)
                    if (Level(post)==level) chest=Mathf.Max(chest,Floor+Storey(post)+1.4f);
                Standing(plan,WallBlocks,chest);
                Standing(plan,Shell.rooms,chest);
                Openings(plan,Shell.intact);
                Openings(plan,Shell.rooms);
            }
            for (int post=0;post<posts.Length;post++)
            {
                if (Level(post)!=level) continue;
                int window=-1;
                if (level<Levels && HasPort(post) && (CanAdapt || Bunker))
                {
                    window=plan.Windows.Count;
                    plan.Windows.Add(Sash(post));
                }
                var at=ToLocal(Post(post));
                plan.Spots.Add((post,window,at.Mirrored(),(ToLocal(Post(post)+Facing(post))-at).Mirrored()));
            }
            return plan;
        }

        // Whatever still stands at that height, apart from the steps themselves.
        void Standing(FloorPlan plan,float[] boxes,float chest)
        {
            for (int i=0;boxes!=null && i<boxes.Length;i+=6)
                if (boxes[i+1]<chest && boxes[i+4]>chest && !InStairwell(boxes,i)) plan.Walls.Add(Flip(boxes,i));
        }

        // A door is a lintel with nothing standing under it.
        void Openings(FloorPlan plan,float[] boxes)
        {
            float low=plan.Deck+1.7f, high=plan.Deck+(TwoStorey ? 2.6f : 3);
            for (int i=0;boxes!=null && i<boxes.Length;i+=6)
            {
                if (boxes[i+1]<=low || boxes[i+1]>=high || InStairwell(boxes,i) ||
                    Mathf.Min(boxes[i+3]-boxes[i],boxes[i+5]-boxes[i+2])>.5f) continue;
                var middle=new Vector2((boxes[i]+boxes[i+3])*.5f,(boxes[i+2]+boxes[i+5])*.5f);
                if (Masonry.Clear(Shell.intact,middle,plan.Deck+.25f,plan.Deck+1) &&
                    Masonry.Clear(Shell.rooms,middle,plan.Deck+.25f,plan.Deck+1)) plan.Doors.Add(Flip(boxes,i));
            }
        }

        bool InStairwell(float[] boxes,int i)
        {
            var well=City?.Well ?? Architecture.Stairwell;
            return boxes[i]>=well.xMin-.01f && boxes[i+3]<=well.xMax+.01f &&
                boxes[i+2]>=well.yMin-.01f && boxes[i+5]<=well.yMax+.01f;
        }

        // The masonry under a window is as wide as the window. Doors and slits have no sill of their own.
        Rect Sash(int post)
        {
            var port=ToLocal(Port(post));
            float deck=Floor+Storey(post), top=deck+.3f;
            int sill=-1;
            for (int i=0;Walled && !geometry[post].Door && i<Shell.intact.Length;i+=6)
            {
                var b=Shell.intact;
                if (b[i+4]<=top || b[i+4]>=deck+1.38f || port.x<b[i]-.15f || port.x>b[i+3]+.15f ||
                    port.y<b[i+2]-.15f || port.y>b[i+5]+.15f) continue;
                sill=i;
                top=b[i+4];
            }
            if (sill>=0) return Flip(Shell.intact,sill);
            const float leaf=.1f;
            float wide=geometry[post].HalfWidth;
            var size=geometry[post].Side<2 ? new Vector2(wide,leaf) : new Vector2(leaf,wide);
            return new Rect(port.Mirrored()-size,size*2);
        }

        internal const float ParapetWidth=.21f;
        internal float ParapetLoss(int side) => Damaged && side<0 ? (Plan!=null ? 1.46f : 1.34f) : 0;

        void Parapet(FloorPlan plan)
        {
            for (int side=-1;side<=1;side+=2)
            {
                float loss=ParapetLoss(side);
                float edge=side<0 ? -half.y : half.y-ParapetWidth;
                plan.Walls.Add(Rect.MinMaxRect(loss-half.x,edge,half.x,edge+ParapetWidth));
                edge=side<0 ? half.x-ParapetWidth : -half.x;
                plan.Walls.Add(Rect.MinMaxRect(-edge-ParapetWidth,loss-half.y,-edge,half.y));
            }
        }

        void AddFlight(Vector3 foot,Vector3 head)
        {
            if (head.y-foot.y<1) return;
            int from=Mathf.RoundToInt(foot.y/Pitch), to=Mathf.RoundToInt(head.y/Pitch);
            var well=City?.Well ?? Architecture.Stairwell;
            foreach (var plan in floors)
            {
                if (plan.Level!=from && plan.Level!=to) continue;
                foreach (var flight in plan.Stairs) if (flight.From==from && flight.To==to) return;
                plan.Stairs.Add((Rect.MinMaxRect(-well.xMax,well.yMin,-well.xMin,well.yMax),
                    OnPlan(foot.Ground()),OnPlan(head.Ground()),from,to));
            }
        }
    }
}
