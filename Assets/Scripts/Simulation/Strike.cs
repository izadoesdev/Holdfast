using UnityEngine;

namespace Siltline
{
    // Taking ground that somebody may be holding. Squads that could arrive
    // together leave together. Nobody walks into a defended town alone.
    public sealed partial class Commander
    {
        // Public knowledge only: who the flag belongs to, and whose yard is closer.
        // Positive on the enemy's half of the map.
        float Exposed(Vector2 at) => Vector2.Distance(at,home)-Vector2.Distance(at,EnemyYard(at));

        // The town both armies reach first.
        bool Crossroads(int i) => towns[i].Contains(middle);

        // The one by their yard.
        bool TheirRear(int i)
        {
            if (i==rearTown) return false;
            var yard=EnemyYard(towns[i].Center);
            foreach (var t in towns)
                if ((t.Center-yard).sqrMagnitude<(towns[i].Center-yard).sqrMagnitude) return false;
            return true;
        }

        // Who is known to be in a town, by the flag and the quarters our people last saw in enemy hands.
        float Known(int i)
        {
            var report=views[i].Report;
            int flag=towns[i].Owner, quarters=0;
            bool looked=false;
            for (int b=0;b<Town.BlockCount;b++)
            {
                if (report.Last(b).State is not { } state) continue;
                looked=true;
                if (state.Owner!=0 && state.Owner!=own.Alliance || state.Claimant!=0 && state.Claimant!=own.Alliance) ++quarters;
            }
            // Both armies reach the crossroads at the same moment, and each its own nearest town long before the other.
            // Until somebody has looked, their first pair is in the one and a squad in the other.
            if (!looked) quarters=Crossroads(i) ? Town.FrontBlocks : TheirRear(i) ? 1 : 0;
            if (flag!=0 && flag!=own.Alliance) quarters=Mathf.Max(quarters,report.Required(flag));
            else if (towns[i].Contested) quarters=Mathf.Max(quarters,1);
            return picture.Against(towns[i].Center,Town.SearchRadius,quarters,towns[i]);
        }

        // ---- A vehicle parked in a town keeps it from paying for as long as it likes ----

        const float HuntRange=180;

        // The house anybody in the group last reported from.
        Structure Indoors(Group g)
        {
            foreach (var p in g.Reports)
                if (p.CanReport && p.Building>=0 && p.Building<buildings.Count) return buildings[p.Building];
            return null;
        }

        // In a house with a vehicle outside that has the door. Whoever steps out now is shot, hurt or not.
        bool Boxed(Group g) => !g.EnRoute && Indoors(g) is Structure house && picture.Threats.Exists(t=>
            t.Armour && t.Still && now-t.Seen<60*Production.TicksPerSecond && picture.HasDoor(t.At,house));

        // Where this team takes it on, and the order that sends it there if it has none yet. Two teams take it from two
        // sides. False if there is no such place for it, or the vehicle has gone.
        bool Hunt(Group g,Threat target,out Direction? order)
        {
            order=null;
            var launcher=g.ATWeapon;
            bool moving=g.EnRoute || g.Pending;
            var house=!moving ? Indoors(g) : g.Order==Intent.Garrison && g.Target>=0 && g.Target<buildings.Count ? buildings[g.Target] : null;
            var at=house!=null ? house.Center : moving ? g.Destination : g.Position;
            // A shot on the way there is worth more than the walk.
            if (g.EnRoute && !g.Pending && Indoors(g)==null && picture.Takes(g.Position,null,target,launcher) && CanTask(g,100,true))
                order=new Direction(g.Id,at=g.Position,"Hunt armour");
            else if (!picture.Takes(moving ? at : g.Reports[0].Position,house,target,launcher))
            {
                if (!CanTask(g,100,true)) return false;
                if (FiringHouse(g,target) is Structure blind)
                {
                    // The last guard fires from the post, but doesn't leave it for a hunt.
                    if (UnrelievedPost(g,desk,now,blind).HasValue) return false;
                    at=blind.Center;
                    order=new Direction(g.Id,blind.Door,"Hunt armour",blind.Id) { Quarry=target.Prey };
                }
                // Hidden beside it with no window on it, they stay.
                else if (Boxed(g)) return true;
                else if (FiringSpot(g,target) is Vector2 spot && !LeavesPost(g,spot)) order=new Direction(g.Id,at=spot,"Hunt armour");
                else return false;
            }
            // In the right house already. They still have to hear what they are to watch for, and from which window.
            else if (house!=null && target.Prey is Sighting prey && g.Details.Quarry?.Key!=prey.Key)
                order=new Direction(g.Id,house.Door,"Hunt armour",house.Id) { Quarry=prey };
            // In a house somebody may first have to cross to the right window.
            else if (!moving && Gone(g,target,house!=null ? 20 : 10)) return false;
            firingLines.Add((at-target.At).normalized);
            return true;
        }

        // A clear view of the place for so many seconds and still no word of it: it isn't there any more.
        bool Gone(Group g,Threat target,int seconds)
        {
            if (g.ReportedAt<=target.Seen) return false;
            if (target.Watched==0) target.Watched=now;
            if (now-target.Watched<seconds*Production.TicksPerSecond) return false;
            picture.Heavy.Drop(target);
            return true;
        }

        // The nearest house with a window on it and a door out of its sight. At a window a team wins half
        // its duels with a carrier, even head-on, and is hardly ever wiped out by a tank.
        Structure FiringHouse(Group g,Threat target)
        {
            var from=Departure(g);
            if (!map.Routes.Nearest(from,Travel.Foot,out var start,4)) return null;
            float reach=g.ATWeapon.Effective, best=float.PositiveInfinity;
            Structure chosen=null;
            foreach (var b in buildings)
            {
                if ((b.Center-target.At).sqrMagnitude>reach*reach || !Structure.Enterable(b.Model) || b.Collapsed || b.BuiltBy!=0 ||
                    b.Service?.SeenBy(own.Side)==true || b.Capacity<g.Present || Vector2.Distance(from,b.Door)>=best || Blocked(g,b) || Hostile(b) ||
                    !picture.Overlooks(b,target) || picture.HasDoor(target.At,b)) continue;
                float cost=Vector2.Distance(from,b.Door);
                for (int k=1;k<4;k++)
                    if (map.ClearView(target.At,2.24f,Vector2.Lerp(from,b.Door,k/4f),1.4f,Planning)) cost+=40;
                foreach (var line in firingLines)
                    if (Vector2.Dot(line,(b.Center-target.At).normalized)>.866f) cost+=40;
                if (cost>=best || !map.Routes.Reachable(start,b.Door,Travel.Foot)) continue;
                best=cost;
                chosen=b;
            }
            return chosen;
        }

        // Within certain range, off the hull's front, behind cover, and with a hidden way there.
        Vector2? FiringSpot(Group g,Threat target)
        {
            if (target.NeedsWindow) return null;
            var from=Departure(g);
            var hull=picture.ReportedFacing(target);
            var failed=FailedMove(g);
            bool alone=firingLines.Count==0 && now-target.Since<60*Production.TicksPerSecond;
            float best=float.NegativeInfinity;
            Vector2? chosen=null;
            for (float ring=g.ATWeapon.Effective-6;ring>25;ring-=20)
            for (int i=0;i<12;i++)
            {
                if (!map.Routes.NearestReachable(from,target.At+Turn(Vector2.up,i*30)*ring,Travel.Foot,out var at,6) ||
                    failed.HasValue && SameGoal(at,failed.Value) || !picture.Favoured(at,target,g.ATWeapon)) continue;
                var bearing=(at-target.At).normalized;
                bool front=Vector2.Dot(hull,bearing)>.64f;
                // One team loses to a gun it walks up to from the front.
                if (Beside(bearing) || front && alone) continue;
                float score=(front ? -30 : 0)+(map.Sheltered(at) ? 12 : 0)-Vector2.Distance(from,at)*.15f;
                foreach (var t in picture.Threats) if (t!=target && picture.Covers(t,at)) score-=20;
                if (score<=best || !picture.HasShot(at,target,g.ATWeapon)) continue;
                for (int k=1;k<3;k++)
                    if (map.ClearView(target.At,2.24f,Vector2.Lerp(from,at,k/3f),1.4f,Planning)) score-=8;
                if (score<=best) continue;
                best=score;
                chosen=at;
            }
            return chosen;
        }
    }
}
