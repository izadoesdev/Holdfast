using UnityEngine;

namespace Siltline
{
    public sealed partial class Commander
    {
        // Use only information that travelled with the sighting. A newer roll call
        // can withdraw a target even while the gun is still getting into action.
        enum FireJob { None, Open, House, Trench, Screen }

        Sighting? fireRequest;

        FireJob Job(in Sighting c,int tick,bool trackVehicles=false)
        {
            if (c.ByEar || c.Airborne || c.Action==Sighting.Activity.Moving && (!trackVehicles || c.Stats.Human) ||
                c.Stats.Medical ||
                tick<c.At || desk.Withdrawn(c)) return FireJob.None;
            if (!c.Stats.Human && tick-c.At>=Sighting.ReportLife) return FireJob.None;
            if (!c.Stats.Human) return FireJob.Open;
            if (c.Post>=0 || c.Action==Sighting.Activity.DugIn)
            {
                if (!StillHeld(c,tick)) return FireJob.None;
                return c.Post>=0 ? FireJob.House : FireJob.Trench;
            }
            return tick-c.At<PressureMemory ? FireJob.Open : FireJob.None;
        }

        // A block report tells us who holds the street, not which window to hit.
        // Keep the actual house or trench reported by the repulsed force.
        internal void Repulsed(int town)
        {
            Sighting? target=null;
            foreach (var c in picture.Contacts.Values)
                if (Job(c,now) is FireJob.House or FireJob.Trench && towns[town].Contains(c.Position) &&
                    (!target.HasValue || c.At>target.Value.At)) target=c;
            if (target.HasValue) fireRequest=target;
        }

        // Hold the reported point through delivery and setup. A movement report,
        // surrender or recapture releases the gun even before its first round.
        bool Requested(int tick,out Sighting c)
        {
            c=default;
            if (fireRequest is not Sighting first) return false;
            c=picture.Latest(first);
            return c.Position==first.Position && Job(c,tick) is FireJob.House or FireJob.Trench;
        }

        // A new street report also cancels the original contact, which may
        // still be on the radio when the attackers take the block.
        bool StillHeld(in Sighting c,int tick)
        {
            int confirmed=c.At;
            for (int i=0;i<towns.Count;i++)
            {
                int b=towns[i].BlockAt(c.Position);
                if (b<0) continue;
                var last=views[i].Report.Last(b);
                if (last.At>c.At && last.State is { } block)
                {
                    if (block.Scoring==own.Alliance || block.Empty) return false;
                    if (block.Contested || block.Scoring!=0) confirmed=last.At;
                }
                if (c.Post>=0)
                    foreach (var room in views[i].Buildings)
                        if (room.Contains(c.Position) && ReportedWindow(room,c)>=0 && !CurrentPost(room,c.Post,c.At)) return false;
            }
            // A fresh street report can keep the mission alive through a long delivery.
            return tick-confirmed<180*Production.TicksPerSecond;
        }

        internal bool StillReported(Vector2 point,int tick)
        {
            if (Requested(tick,out var held) && held.Position==point) return true;
            foreach (var c in desk.Contacts.Values)
                if (c.Position==point && DroneReport(c,tick) && Job(c,tick)!=FireJob.None) return true;
            foreach (var c in picture.Contacts.Values)
            {
                var latest=picture.Latest(c);
                if ((point-latest.Position).sqrMagnitude<=Skirmish.MortarAccuracy*Skirmish.MortarAccuracy &&
                    tick-latest.At<PressureMemory && Job(latest,tick)!=FireJob.None) return true;
            }
            return false;
        }

        bool InReach(Profile gun,Vector2 from,Vector2 target) => InReach(gun.RangeFor(own.Faction),from,target);

        static bool InReach((float min,float max) limits,Vector2 from,Vector2 target)
        {
            float distance=(target-from).sqrMagnitude;
            var (min,max)=limits;
            return distance>=min*min && distance<=max*max;
        }

        // The crew's own rule, by the last roll call.
        bool Endangered(Group friend,Vector2 at,float pattern)
        {
            foreach (ref readonly var p in friend.Reports)
            {
                if (!p.CanReport) continue;
                var cover=Skirmish.BlastPath.SameBay;
                if (friend.Stats.Human && !p.EnRoute)
                {
                    if (p.Building>=0 && p.Building<buildings.Count && !buildings[p.Building].Contains(at)) cover=Skirmish.Walls(buildings[p.Building]);
                    else if (p.InTrench) cover=Skirmish.BlastPath.Lip;
                }
                float safe=Skirmish.SafeDistance(cover)+pattern;
                if ((p.Position-at).sqrMagnitude<safe*safe) return true;
            }
            return false;
        }

        bool DroneReport(in Sighting c,int tick)
        {
            if (c.ByEar || !desk.IsContact(c,tick)) return false;
            foreach (var pilot in desk.Units)
                if (pilot.Stats.PilotsDrone && pilot.Call==c.Source) return true;
            return false;
        }

        // Stay with a reported mission through corrections, even when a ground report replaces the frame.
        internal Vector2? Adjustment(Group pilot,Vector2? eye,int tick)
        {
            foreach (var gun in desk.Units)
                if (gun.Ready && gun.OnMission && Profile.Indirect(gun.Role) &&
                    (gun.MissionTarget-pilot.Position).sqrMagnitude<=Laws.Square(ScoutReach) &&
                    (!eye.HasValue || (gun.MissionTarget-eye.Value).sqrMagnitude<=Laws.Square(VehicleLibrary.DroneRadius)))
                    return gun.MissionTarget;
            foreach (var c in desk.Contacts.Values)
            {
                if (c.Source!=pilot.Call || !desk.IsContact(c,tick) || Job(c,tick)==FireJob.None) continue;
                foreach (var gun in desk.Units)
                    if (gun.Ready && Profile.Indirect(gun.Role) && !gun.EmptyAmmo && !gun.EnRoute && !gun.OnMission &&
                        InReach(gun.Stats,gun.Position,c.Position))
                        return c.Position;
            }
            return null;
        }

        // A squad moves together. Count its best reported eye once, then combine independent squads.
        float Watching(Sighting mark,int tick,int impact)
        {
            var at=mark.Position;
            if (own.Air.Covers(tick,at) && own.Air.Covers(impact,at)) return 1;
            float blind=1;
            foreach (var g in desk.Units)
            {
                if (!g.Ready || g.Riding!=null || g.Surrendered) continue;
                float watch=g.Scouting && mark.Source==g.Call && Sighting.Recent(mark.At,-1,tick) ?
                    Laws.ReportChance(mark,impact,Skirmish.DroneGroundRadius(VehicleLibrary.PatrolCamera.Reach(map.SightShare(impact)))) : 0;
                for (int slot=0;slot<g.Reports.Length;slot++)
                {
                    ref readonly var p=ref g.Reports[slot];
                    if (!p.CanReport || p.At<0 || p.At>tick || tick-p.At>=CommandPost.Expiry) continue;
                    bool window=p.Post>=0 && p.Building>=0 && p.Building<buildings.Count;
                    float reach=Laws.SurveySight(g,window,map,impact,slot);
                    float d=(p.Aperture-at).sqrMagnitude;
                    if (!Look.InReach(d,reach)) continue;
                    float stay=Laws.WatchChance(g,p,impact,reach-Mathf.Sqrt(d));
                    if (stay<=watch) continue;
                    if (window ? Look.Through(map,buildings[p.Building],p.Post,at,Skirmish.ObservationHeight,planning:Planning) :
                        map.ClearView(p.Aperture,g.Stats.Eye+p.FlightHeight,at,Skirmish.ObservationHeight,Planning)) watch=stay;
                }
                blind*=1-watch;
                if (blind==0) break;
            }
            return 1-blind;
        }

        readonly BarrageEstimate barrages;

        Skirmish.FirePlan MissionPlan(Profile gun,float range,Vector2 point) =>
            new(map,gun.Family,own.Faction,range,point,Profile.Battery(gun.Family));

        // A mission can only displace the people or the hull in the report.
        internal float MissionEffect(Profile gun,Sighting c,Vector2 pad,int tick,out float setup,bool deployed=false,Group crew=null,int wait=0,bool bound=false)
        {
            var role=gun.Family;
            float distance=Vector2.Distance(pad,c.Position);
            bool indirect=Profile.Indirect(role);
            var tube=indirect ? null : VehicleLibrary.For(gun,own.Faction);
            var limits=gun.RangeFor(own.Faction);
            float range=Mathf.Clamp(distance,limits.min,tube?.Gun.Range ?? limits.max);
            var plan=indirect ? MissionPlan(gun,range,c.Position) : default;
            int impact=indirect ? plan.FirstImpact(deployed,Radio.OrderDelay(own,pad,crew,mission:true)) :
                deployed ? 0 : tube?.Gun.SettleTicks ?? gun.SetTicks;
            setup=(gun.VehicleFor(own.Faction) is { } hull ? DriveTime(hull,pad,Vector2.LerpUnclamped(c.Position,pad,range/Mathf.Max(1,distance))) :
                Mathf.Abs(range-distance)/gun.Speed)+impact*Skirmish.Step;

            if (!indirect)
            {
                if (c.Stats.Human || !c.ObservedEquipment.HasValue) return 0;
                var plate=c.Vehicle;
                bool missile=role==Role.AFT10;
                var weapon=missile ? Weapon.Launcher : Weapon.Cannon;
                var line=(c.Position-pad).normalized;
                int damage=Shot.HullDamage(weapon,tube.MainCaliber,false,c.Shape,plate,c.Facing,
                    (c.Position-line*range).World(0),c.Position.World(0),missile ? Vector3.up : default);
                float hit=missile ? LauncherSpec.Reliability :
                    Laws.StationaryChance(weapon,range,plate,c.Facing,line);
                return Laws.GunVehicle*hit*Mathf.Min(1,(float)damage/plate.Durability);
            }

            int first=tick+wait+Mathf.CeilToInt(setup/Skirmish.Step);
            // A purchase cannot rely on a fix that will expire before the crew can fire.
            // In that case only a continuing observer can renew it, even for rockets.
            bool renew=wait>0 && !StillReported(c.Position,first-plan.Flight);
            float watch=renew || plan.Ranging || Skirmish.Correctable(role) ? Watching(c,tick,first) : 0;
            if (renew && watch==0) return 0;
            float available=renew ? watch : 1;
            if (renew) watch=1;
            if (Profile.RocketBattery(role)) watch=0;
            var lineOfFire=distance>0 ? (c.Position-pad).normalized : ahead;
            if (!c.Stats.Human)
            {
                if (!c.ObservedEquipment.HasValue) return 0;
                if (bound) return available*Laws.GunVehicle;
                barrages.Add(default,Skirmish.VehicleBody,Skirmish.BlastPath.SameBay,true,c.Armored,c.Vehicle.Durability);
                return available*Laws.GunVehicle*barrages.ExpectedHits(plan,watch,c.Position,lineOfFire);
            }
            float reach=Shell.ChargeFor(role).FragmentRadius+plan.Spread().Radius;
            int near=0;
            void Displaced(Sighting man)
            {
                var delta=man.Position-c.Position;
                if (delta.sqrMagnitude>reach*reach) return;
                ++near;
                if (bound) return;
                var point=new Vector2(Vector2.Dot(delta,Vector2.Perpendicular(lineOfFire)),Vector2.Dot(delta,lineOfFire));
                var roof=man.Post>=0 && !man.OpenAbove ? map.StructureAt(man.Position) : null;
                float height=roof is { BuiltBy:0 } && ReportedWindow(roof,man)>=0 ?
                    roof.WallHeight-roof.Floor-roof.Storey(man.Post)-Skirmish.PostBodyHeight : 0;
                var path=man.OpenAbove ? Skirmish.BlastPath.OpenPost : man.Post>=0 ? Skirmish.BlastPath.Window :
                    man.Action==Sighting.Activity.DugIn ? Skirmish.BlastPath.Lip : Skirmish.BlastPath.SameBay;
                barrages.Add(point,height,path);
            }
            Displaced(c);
            foreach (var seen in picture.Contacts.Values)
            {
                if (seen.Key==c.Key || !seen.Stats.Human) continue;
                var other=picture.Latest(seen);
                if (Job(other,tick)!=FireJob.None) Displaced(other);
            }
            return available*(bound ? near : barrages.ExpectedHits(plan,watch,c.Position,lineOfFire));
        }

        internal int SupportTarget(Profile gun,int tick,out Vector2 point,out bool smoke,Vector2? from=null) =>
            ChooseTarget(gun,tick,out point,out smoke,from,false);

        int ChooseTarget(Profile gun,int tick,out Vector2 point,out bool smoke,Vector2? from,bool any)
        {
            var crew=from is Vector2 pad ? Nearest(desk.Units,pad,g=>g.Ready && g.Stats==gun) : null;
            var best=(effect:0f,seen:-1);
            Vector2 target=default;
            bool screen=false;
            void Consider(Sighting c)
            {
                var job=Job(c,tick,trackVehicles:Profile.TankHunter(gun.Family));
                if (job==FireJob.None || from.HasValue && !InReach(gun,from.Value,c.Position)) return;
                if (Profile.Indirect(gun.Family))
                {
                    float range=from.HasValue ? Vector2.Distance(from.Value,c.Position) : gun.RangeFor(own.Faction).max;
                    float pattern=MissionPlan(gun,range,c.Position).Spread().Radius;
                    foreach (var friend in desk.Units)
                    {
                        if (!friend.Ready) continue;
                        if (friend.OnMission && (friend.MissionTarget-c.Position).sqrMagnitude<30*30) return;
                        if (!Endangered(friend,c.Position,pattern)) continue;
                        if (!gun.CanScreen || !friend.Stats.CanCapture || !friend.RecentFire(tick)) return;
                        job=FireJob.Screen;
                        break;
                    }
                }
                float effect=0;
                if (job!=FireJob.Screen)
                {
                    effect=MissionEffect(gun,c,from??home,tick,out float delay,from.HasValue,crew);
                    if (effect<=0) return;
                    effect*=Laws.ReportChance(c,tick+Mathf.CeilToInt(delay/Skirmish.Step),Laws.MarkerRadius);
                }
                var score=(effect,c.At);
                if (score.CompareTo(best)<=0) return;
                best=score;
                target=c.Position;
                screen=job==FireJob.Screen;
            }
            if (Requested(tick,out var held)) Consider(held);
            foreach (var c in picture.Contacts.Values)
            {
                if (any && best.seen>=0) break;
                Consider(picture.Latest(c));
            }
            // A new frame can reach the guns between staff reviews. Existing contacts went through Latest above.
            if (from.HasValue && Profile.Indirect(gun.Family))
                foreach (var c in desk.Contacts.Values)
                    if (!picture.Contacts.ContainsKey(c.Key) && DroneReport(c,tick)) Consider(c);
            point=target;
            smoke=screen;
            return best.seen<0 ? 0 : 1;
        }

        bool FireSupportTask(Group g)
        {
            if (!Profile.Indirect(g.Role) && !Profile.TankHunter(g.Role)) return false;
            if (!g.AllowsDispatch || g.OnMission || Notes(g).Supplier!=null || g.EnRoute) return true;
            bool displace=Profile.Battery(g.Role) && g.Order==Intent.Mission;
            bool holds=Profile.TankHunter(g.Role) || Notes(g).Post.HasValue;
            for (int i=0;!holds && i<towns.Count;i++)
                holds=InReach(g.Stats,g.Position,towns[i].Center);
            // If every possible assignment leaves the crew here, only the existence of a task matters.
            bool Covered(Sighting c) => InReach(g.Stats,g.Position,c.Position) || Job(c,now,trackVehicles:Profile.TankHunter(g.Role))==FireJob.None;
            bool stays=!CanTask(g,200,false);
            if (!stays && !displace && g.Role!=Role.SPG9)
            {
                stays=!Requested(now,out var request) || Covered(request);
                foreach (var seen in picture.Contacts.Values)
                    if (!Covered(picture.Latest(seen))) { stays=false; break; }
            }
            if (stays && (holds || displace)) return true;
            bool assigned=ChooseTarget(g.Stats,now,out var target,out _,null,stays)>0;
            if (!assigned && !displace) return holds;
            if (stays) return true;
            if (FirePosition(map,g,g.Position,ahead,assigned ? target : null,displace) is Vector2 post)
                Task(g,new Direction(g.Id,post,displace ? "Change fire position" : "Fire position"),200);
            return true;
        }

        internal static Vector2? FirePosition(Battlefield map,Group g,Vector2 from,Vector2 ahead,Vector2? mark,bool displace)
        {
            var target=mark.GetValueOrDefault();
            bool assigned=mark.HasValue;
            var limits=g.Stats.RangeFor(g.Equipment);
            bool direct=g.Role is Role.SPG9 or Role.Sniper;
            bool Sight(Vector2 at) => map.ClearView(at,g.Stats.Eye,target,g.Role==Role.Sniper ? Profile.Roster[(int)Role.Line].Eye : 2.24f,Planning);
            if (!displace && InReach(limits,from,target) && (!direct || Sight(from))) return null;
            // Stay near the current position, allowing for a route snapping to the nearest road.
            const int search=12;
            var offset=from-target;
            float radius=Mathf.Clamp(offset.magnitude,limits.min+search,limits.max-search);
            var back=assigned && offset.sqrMagnitude>1 ? offset.normalized : -ahead;
            // Clear the old position without making long-range guns drive a wide arc.
            float sweep=displace && assigned ? Skirmish.DangerClose/radius : .45f;
            Vector2 post=default;
            float best=float.NegativeInfinity;
            for (int i=-2;i<=2;i++)
            {
                var bearing=(back+Vector2.Perpendicular(back)*(sweep*i)).normalized;
                var at=map.Size.Clamp(assigned ? target+bearing*radius : from+bearing*Skirmish.DangerClose);
                if (!map.Routes.NearestReachable(from,at,g.Stats.Travel,out at,search)) continue;
                float travel=(at-from).magnitude;
                if (assigned && !InReach(limits,at,target) || displace && travel<30) continue;
                bool visible=assigned && Sight(at);
                if (direct && !visible) continue;
                float score=(visible ? 0 : radius)-travel;
                if (score<=best) continue;
                best=score;
                post=at;
            }
            return best>float.NegativeInfinity ? post : null;
        }
    }
}
