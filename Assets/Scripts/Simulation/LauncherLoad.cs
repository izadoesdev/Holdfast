using UnityEngine;

namespace Siltline
{
    internal sealed partial class Person
    {
        // BlastAmmo remains the section's stock. Sling is the part still on the rifleman's back.
        internal enum Tube : byte { Ready, Spent, Approaching, Paired, Received, Finishing, InHand, Solo, Unavailable }
        internal Tube Loading;
        internal int Sling;
        internal Person Loader => Team.People[^1]; // Last rifleman. The AT team's middle man covers with the gun.
        internal bool Paired => Loading is Tube.Paired or Tube.Received;
        internal bool TakingTube => Loading==Tube.Approaching || Paired;
        internal bool ChangingTube => Paired || Loading is Tube.Finishing or Tube.Solo;
        // Somebody shoots at him, or his loader is gone: nobody works on the tube until that is over.
        internal bool LoadStopped(int tick) => tick>fallBackAt && Loading is Tube.Spent or Tube.InHand or Tube.Unavailable;
        internal bool LoadingWith(Person other) => Team==other.Team &&
            (TakingTube && other==Loader || other.TakingTube && this==other.Loader);
        internal bool BringingTube => Profile.IsLauncher(Team.Role) && this==Loader && Health==Condition.Fit &&
            Team.People[0] is { TakingTube:true, Mobile:true };
        internal int ChangeTicks => VehicleCrew.ReloadTicks(ATWeapon.ReloadTicks-LaunchTicks,Loading==Tube.Solo ? 1 : 0);

        internal int TransferTick => NextRound-ChangeTicks/2;

        // LOW2 hips and sling, left shoulder to left shoulder.
        internal static Vector2 LoaderPlace(Vector2 gunner,Vector2 facing,Stance stance) =>
            gunner+Vector2.Perpendicular(facing)*(stance==Stance.Prone ? .70f : .75f)+
            facing*(stance==Stance.Prone ? 1.03f : stance==Stance.Crouch ? .18f : 0);
        // A short withdrawal leaves him facing away from his last shot.
        Vector2 LoadAxis => ShotFacing==default || Inside ? Facing : ShotFacing;
        Stance LoadPose => Inside ? Stance : Team.OrderedStance ??
            (Member.LauncherDown(Stance,false) ? Stance.Crouch : Stance);
        internal Vector2 LoaderFacing => -LoadAxis;
        Vector2 Shoulder => LoaderPlace(Position,LoadAxis,LoadPose);

        // The loader offers the sling by up to one forearm. Use the shortest arms
        // and the farthest of the four fittings across both stature extremes.
        internal const float UpperArm=.315f, Forearm=.270f, MinHeight=.939f, MaxHeight=1.061f;
        internal float SlingReach => LoadPose==Stance.Prone ? .678f : LoadPose==Stance.Crouch ? .658f : .522f;
        // The loader's grip two palms down the tube has 52 mm to spare at worst.
        float ReachMargin => Mathf.Min(.052f,(UpperArm+2*Forearm)*MinHeight-SlingReach);
        internal bool AtShoulder(Vector2 point,float rise=0) =>
            Vector2.Dot(point-Position,Vector2.Perpendicular(LoadAxis))>=Skirmish.BodyGap &&
            (point-Shoulder).sqrMagnitude+rise*rise<=ReachMargin*ReachMargin;
        internal bool InReach(Battlefield map,Vector2 point)
        {
            float rise=Inside ? 0 : map.GroundHeight(point)-map.GroundHeight(Position);
            return AtShoulder(point,rise) &&
                (Inside || map.Routes.OpenSegment(Position,point,Travel.Foot));
        }

        // A casualty he is on his way to comes before the tube.
        bool CanHandle(int tick) => HandsEmpty && patient==null &&
            !AtTransport && Team.Work==null && tick>=DiveUntil && tick>=ThrowUntil &&
            (Inside ? AtPost || BringingTube && Underway && !exiting :
             Building==null && Duty is Duty.Moving or Duty.Waiting or Duty.Loading or Duty.Resting);

        bool CallLoader(Battlefield map)
        {
            var mate=Loader;
            if (Inside)
            {
                if (!mate.AtPost) return false;
                if (mate.Lift==Lift && InReach(map,mate.Position)) return true;
                for (int i=0;i<Building.Holders.Length;i++)
                {
                    if (Building.Holders[i]!=null || !Building.SafePost(i)) continue;
                    var place=Building.StopAt(Building.Mark(i));
                    if (place.y==Lift && InReach(map,place.Ground()) && mate.BeginRound(i)) return true;
                }
                return false;
            }
            var point=Shoulder;
            var side=Vector2.Perpendicular(LoadAxis);
            float margin=ReachMargin;
            for (int i=0;i<5;i++)
            {
                var at=point+margin*(i switch { 1=>side,2=>-side,3=>LoadAxis,4=>-LoadAxis,_=>Vector2.zero });
                if (!map.Routes.Free(at,Travel.Foot) || !map.StepClear(mate,at) || !InReach(map,at) ||
                    !KeepsTrench(map,at) || !mate.KeepsTrench(map,at)) continue;
                bool around=Vector2.Dot(mate.Position-Position,side)<0 ||
                    Battlefield.DistanceToLine(Position,mate.Position,at)<Skirmish.BodyGap;
                if (around)
                {
                    // Pass behind the receiver's boots, clear of the man covering the front.
                    var behind=Position-LoadAxis*(Skirmish.ProneRear+Skirmish.BodyGap)+side*Skirmish.BodyGap;
                    mate.bypass??=new(12);
                    if (Battlefield.DistanceToLine(Position,mate.Position,behind)>=Skirmish.BodyGap &&
                        map.Routes.OpenSegment(mate.Position,behind,Travel.Foot) && map.Routes.OpenSegment(behind,at,Travel.Foot))
                    {
                        mate.bypass.Clear();
                        mate.bypass.Add(behind);
                        mate.bypass.Add(at);
                    }
                    else if (!map.Routes.Around(mate.Position,at,Position,LoadAxis,Travel.Foot,mate.bypass,pedestrian:true)) continue;
                }
                if (mate.Route(map,at,Duty.Loading,prepared:around ? mate.bypass : null) && !mate.Short) return true;
            }
            return false;
        }

        // Reuse the route and turn used by other short errands. A new march owns its own route.
        bool ServeTube(int tick)
        {
            if (TakingTube && CanHandle(tick) && !TravelPending)
            {
                Take(LoadPose,tick);
                TurnOnFoot(LoadAxis,tick);
                Velocity=Vector2.zero;
                return true;
            }
            if (!BringingTube || !CanHandle(tick) || Health!=Condition.Fit || Walking) return false;
            var gun=Team.People[0];
            if (Inside && !AtPost) return false;
            TurnOnFoot(gun.LoaderFacing,tick);
            Take(gun.LoadPose,tick);
            Velocity=Vector2.zero;
            return true;
        }

        void ReleaseLoader(Battlefield map)
        {
            var mate=Loader;
            if (mate.Duty!=Duty.Loading || mate.patient!=null || mate.Inside) return;
            mate.StopAidRoute();
            mate.Duty=Duty.Waiting;
            if (mate.Mobile && !mate.Pinned && mate.HasTeamOrder) mate.Rejoin(map);
        }

        void InterruptLoad(Battlefield map)
        {
            if (TakingTube) ReleaseLoader(map);
            // Once the tube has changed hands, finishing it never costs a second spare.
            Loading=Loading is Tube.Received or Tube.Finishing or Tube.InHand or Tube.Solo ? Tube.InHand : Tube.Spent;
        }

        // Admission, transfer and release are checked after both steps and body separation.
        internal void ChangeTube(Battlefield map,int tick)
        {
            if (tick<fallBackAt) return;
            // On his back it is not loaded. He goes on with it once he has it in his hands again.
            if (!LauncherInHand) { if (TakingTube || ChangingTube) InterruptLoad(map); return; }
            var mate=Loader;
            if (Loading==Tube.Unavailable && BlastAmmo<=Sling) return;
            if (!CanHandle(tick) || TravelPending || BlastAmmo==0 || !HasTeamOrder ||
                Member.LauncherDown(Team.OrderedStance,Inside))
            {
                InterruptLoad(map);
                return;
            }
            if (Loading is Tube.Finishing or Tube.Solo)
            {
                if (tick>=NextRound) Loading=Tube.Ready;
                return;
            }
            bool available=(Sling>0 || Loading==Tube.Received) && mate.Health==Condition.Fit && mate.CanHandle(tick) &&
                mate.Building==Building && mate.HasTeamOrder;
            if (Loading is Tube.Spent or Tube.Unavailable)
            {
                // Finish a shot already under way. Serving the launcher takes precedence over the next one.
                if (available && tick<mate.FireUntil) return;
                if (available && !mate.TravelPending && CallLoader(map))
                {
                    Loading=Tube.Approaching;
                    NextRound=tick+ATWeapon.ReloadTicks;
                    return;
                }
            }
            else if (available)
            {
                bool together=!mate.TravelPending && (!Inside || mate.AtPost && mate.Lift==Lift) &&
                    mate.Stance==Stance && Stance==LoadPose && Steady(tick) && mate.Steady(tick) &&
                    Vector2.Dot(Facing,LoadAxis)>.9999f &&
                    Vector2.Dot(mate.Facing,LoaderFacing)>.9999f && InReach(map,mate.Position);
                if (Loading==Tube.Approaching && !mate.Short && tick<NextRound)
                {
                    if (together)
                    {
                        Loading=Tube.Paired;
                        NextRound=tick+ChangeTicks;
                        return;
                    }
                    // A third man can displace the receiver during the approach.
                    if (mate.TravelPending || InReach(map,mate.Position) || !Inside &&
                        mate.Destination!=Shoulder && CallLoader(map)) return;
                }
                if (Paired && together)
                {
                    int left=NextRound-tick;
                    if (Loading==Tube.Paired && tick>=TransferTick)
                    {
                        --Sling;
                        Loading=Tube.Received;
                    }
                    // The receiving arm clears the sling at 65% of the reload take.
                    if (left<=ChangeTicks*.35f)
                    {
                        Loading=Tube.Finishing;
                        ReleaseLoader(map);
                    }
                    return;
                }
            }
            ReleaseLoader(map);
            Loading=BlastAmmo>Sling ? Tube.Solo : Tube.Unavailable;
            NextRound=tick+ChangeTicks;
        }
    }
}
