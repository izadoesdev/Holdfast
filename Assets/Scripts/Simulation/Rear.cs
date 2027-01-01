using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    public sealed partial class Skirmish
    {
        // Steering into cover changes the driver's route, never the section's destination or work ticket.
        internal void ShelterDriver(Section team,Vector2 point,bool evade,OrderPause reason=OrderPause.RoadClosed)
        {
            var radio=RadioFor(team.Side);
            int serial=team.LastOrder;
            var payload=new LanHash(RadioEvent.Order);
            payload.Add(serial); payload.Add(evade); payload.Add((int)reason); payload.Exact(point);
            radio.Send(team,Supported(team),payload,() =>
            {
                var driver=team.Leader;
                // On foot they go together.
                if (team.Stats.Human)
                {
                    if (team.LastOrder!=serial) { }
                    else if (team.AwaitsRounds) GoBehind(team,point,null,at=>Watched(team,at),false);
                    // Off its spot for rounds and back again, both on the order it already has.
                    else if (reason==OrderPause.Supplies && evade && team.PauseOrder(reason,Ticks))
                    {
                        GoBehind(team,point,null,at=>Watched(team,at),false);
                        team.Accepted.Purpose=MovePurpose.Service;
                    }
                    else if (reason==OrderPause.Supplies && !evade && team.BrokenApproach is Vector2 spot) TakeUpMarch(team,spot,reason);
                    radio.Report(team,Supported(team));
                    return;
                }
                if (team.LastOrder!=serial || team.Holding || !driver.Mobile || driver.Crew.Disabled) return;
                if (evade)
                {
                    if (team.PausedFor!=OrderPause.None || !team.PauseOrder(reason,Ticks)) return;
                }
                else if (!team.ResumeOrder(reason,Ticks)) return;
                if (!driver.Accept(Map,evade ? point : team.Destination,serial))
                    team.Respond("There is no way to get there",OrderReply.Unreachable);
                radio.Report(team,Supported(team));
            });
        }
    }

    // Trucks, ambulances and excavators have no armour. One rifle squad with a view of the road stops them, so
    // they keep out of sight of every gun reported and away from where our people were just hit.
    public sealed partial class Commander
    {
        internal static bool Unarmoured(Role role) => role is Role.Hauler or Role.Ambulance or Role.Mole;

        internal static bool Armed(in Sighting seen) => seen.Stats!=Profile.Crewman && !Unarmoured(seen.Shape) && !seen.Stats.Lift;

        // A support order can predate the report. Recheck it before treating sight of the enemy as a reason to stay.
        bool AvoidArmour(Group g)
        {
            if (!(g.Stats.CanCapture || g.Stats.DirectArmor) || OnRun(g.Id) ||
                g.Entry.Active || attack.Squads.Contains(g) || g.Purpose!=MovePurpose.Other ||
                !ReportedTask(g,out _)) return false;
            foreach (var seen in picture.Contacts.Values)
            {
                if (!seen.Located(now) || !Outmatched(g,seen)) continue;
                float reach=seen.CoverageIn(map,now);
                // An approach is not a posting. A driver needs warning before he reaches the exposed stop.
                bool covered=g.Stats.Human ? !g.EnRoute && ExposedPost(g,seen,reach) :
                    picture.InView(seen.Position,Goal(g),reach,seen.Stats.Eye);
                if (!covered) continue;
                if (g.EnRoute && !picture.InView(seen.Position,g.Position,reach,seen.Stats.Eye))
                    Task(g,new Direction(g.Id,g.Position,"Break contact"),100,true);
                else
                    BreakContact(g,Back(seen.Position,g.Position));
                return true;
            }
            return false;
        }

        // A garrison can change windows behind cover. Only an exposed squad needs a new position.
        bool ExposedPost(Group g,in Sighting seen,float reach)
        {
            if (g.Garrison>=0) return false;
            foreach (ref readonly var p in g.Reports)
                if (p.CanReport && !p.Sheltered && !p.InTrench && p.Building<0 &&
                    p.Direct is Sighting local && local.Key==seen.Key && Sighting.Recent(local.At,-1,now) &&
                    picture.InView(seen.Position,p.Position,reach,seen.Stats.Eye)) return true;
            return false;
        }

        // Closed armour that can hurt them, and nothing they carry hurts it.
        internal static bool Outmatched(Group g,in Sighting seen) =>
            seen.ClosedArmour && Person.DirectWeapon(seen.Stats,g.Vehicle) && !CanAnswer(g,seen);

        static bool CanAnswer(Group g,in Sighting seen)
        {
            for (int i=0;i<g.Reports.Length;i++)
            {
                ref readonly var p=ref g.Reports[i];
                if (p.CanReport && seen.CanAnswer(g.Member(i),p.Ammo,p.BlastAmmo>0 ? g.Stats.ShoulderFor(g.Equipment,i) : null,p.Grenades,p.Position)) return true;
            }
            return false;
        }

        void BreakContact(Group g,Vector2 back)
        {
            var rear=own.Size.Clamp(g.Position+back*Town.SearchRadius);
            var refuge=g.Stats.Human ? Hidden(Departure(g),Departure(g),Town.SearchRadius,step:6,travel:Travel.Foot,away:back) :
                Hidden(rear,g.Position,Town.SearchRadius);
            Task(g,Park(g,refuge ?? rear,"Break contact"),100,true);
        }

        // One direction after the other to either side of this one, a step further out each time.
        static Vector2 Fan(Vector2 way,int i,float step) => Turn(way,(i+1)/2*(i%2==0 ? step : -step));

        // The nearest ground a unit can reach that none of them can see, looking back the way it came.
        Vector2? Hidden(Vector2 near,Vector2 back,float reach,Vector2? watched=null,int step=25,float room=0,Travel travel=Travel.Wheel,Vector2? away=null,Group carrier=null)
        {
            System.Predicate<Vector2> fits=carrier!=null && !carrier.Stats.Lift && DropClear!=null ? p=>DropClear(carrier,p) : null;
            var way=away ?? (back-near).normalized;
            if (way==Vector2.zero) way=-ahead;
            for (int ring=0;ring*step<=reach;ring++)
            for (int i=0;i<(ring==0 ? 1 : 5);i++)
            {
                var at=near+Fan(way,i,40)*(ring*step);
                if (!map.Routes.NearestReachable(back,at,travel,out at,8,fits)) continue;
                if (watched is Vector2 crossing && picture.InView(crossing,at) || !picture.OutOfSight(at,room)) continue;
                if (carrier?.Stats.Lift==true && DropClear?.Invoke(carrier,at)==false) continue;
                return at;
            }
            return null;
        }

        // Stop or turn round a rifle shot before a stretch of road that is watched, not after the first hit. A
        // driver keeps his job and goes on once there is a road again.
        bool PullBack(Group g)
        {
            if (g.Details.Pause is OrderPause.RoadClosed or OrderPause.Evading) return true;
            if (!CanTask(g,100,true) || !g.UnderFire && !Watched(g.Position,Goal(g),Person.RifleRange)) return false;
            return Shelter(g);
        }

        bool Shelter(Group g)
        {
            if (now<g.OrderDue) return true;
            var refuge=Refuge(g,g.UnderFire ? Vector2.MoveTowards(g.Position,home,60) : g.Position);
            if (refuge==g.Position && !g.EnRoute && !g.Busy) return false;
            if (Unarmoured(g.Role)) Notes(g).ClearAt=-1;
            Orders.Add(new Direction(g.Id,refuge,"Pull back out of fire") { Evade=true });
            return true;
        }

        void ResumeDriver(Group g)
        {
            if (now<g.OrderDue || g.ReportedAt<g.OrderDue || g.Stats.Cargo>0 && (g.EnRoute || g.UnderFire || Notes(g).ClearAt!=0)) return;
            // The distance gained before retreating isn't a deadline to beat on the first report out of cover.
            if (Incoming(g) is { } trip)
            {
                (trip.remaining,trip.progressAt)=((g.Position-trip.point).sqrMagnitude,now);
                Notes(g).Last=trip;
            }
            Orders.Add(new Direction(g.Id,g.Destination,"Resume after cover") { Evade=false });
        }

        // Check the original road even if the request has since left the dispatcher.
        void ResumeDrivers()
        {
            foreach (var g in desk.Units)
            {
                if (!g.Ready || !Heard(g) || g.Disabled || g.Pending) continue;
                if (SupportOnly && g.Stats.DirectArmor && g.Details.Pause==OrderPause.Supplies)
                {
                    if (!g.LowAmmo || !g.EnRoute && !Stocked(g.Position,g.Stats.RoundCost))
                        Orders.Add(new Direction(g.Id,g.Destination,"Return from resupply") { Evade=false,Purpose=MovePurpose.Service });
                    continue;
                }
                // A squad that went for rounds stays while there is something left to take, then goes back.
                if (SupportOnly && g.Stats.Human && g.Details.Pause==OrderPause.Supplies && g.Purpose==MovePurpose.Service)
                {
                    if (!g.EnRoute && !((g.LowAmmo || Skirmish.NeedsStores(g)) && (Stocked(g.Position,g.Stats.RoundCost) || TruckBeside(g))))
                        Orders.Add(new Direction(g.Id,g.Destination,"Return from resupply") { Evade=false,Purpose=MovePurpose.Service });
                    continue;
                }
                var run=RunOf(g);
                if (run!=null && g.Details.Pause==OrderPause.None) run.ShutAt=-1;
                // A dispatcher's driver also waits where he has stopped for what he sees himself.
                bool covered=g.Details.Pause==OrderPause.Watched && run!=null && run.Serial==g.Issued;
                if (g.Details.Pause!=OrderPause.RoadClosed && !covered || !Unarmoured(g.Role)) continue;
                if (run!=null) run.Progress=now;
                // A dispatcher's driver goes round where there is a way round. His trip keeps where he is bound, so this leg
                // doesn't replace it. Whoever drives on an order of yours keeps to its road.
                var leg=g.Destination;
                bool shut=false;
                if (run!=null && run.Serial==g.Issued &&
                    (covered || Watched(g.Position,leg) || Watched(g.Position,leg,room:Tailgate)))
                {
                    // Going on needs a leg that would be resumed, and after his own eyes another one than this.
                    if (Road(g.Position,run.For.At,room:Tailgate) is Vector2 way && !Watched(g.Position,way) &&
                        !(covered && SameGoal(way,leg))) leg=way;
                    else shut=true;
                }
                // A passing gap as the truck turns into cover isn't a clear road. Check the entire leg from shelter.
                var notes=Notes(g);
                bool danger=g.EnRoute || g.UnderFire || Watched(g.Position,leg,room:Tailgate);
                notes.ClearAt=Skirmish.SupplyClearAt(notes.ClearAt,danger,now);
                if (shut) GiveUpRoad(g,run);
                else if (LiftOf(g) is { Leg:Leg.Drive } || g.UnderFire) continue;
                // The whole road: the stretch he turned back from lies further ahead than anybody could shoot at him in his cover.
                else if (leg==g.Destination)
                {
                    if (!Watched(g.Position,leg)) ResumeDriver(g);
                }
                else if (notes.ClearAt==0 && now>=g.OrderDue && g.ReportedAt>=g.OrderDue)
                    Task(g,new Direction(g.Id,leg,g.Task) { Purpose=MovePurpose.Service },100,true);
            }
        }

        // No way for as long as walking there would take: at worst twice the time of whoever knew how long the gun would stay
        // (the ski-rental rule, as for riders). Then he says so and is free for the next job.
        void GiveUpRoad(Group g,Run run)
        {
            if (run.ShutAt<0) run.ShutAt=now;
            var request=run.For;
            float walk=Laws.MarchTime(Profile.Roster[(int)Role.Line].Speed,Vector2.Distance(g.Position,request.At));
            if (g.EnRoute || g.UnderFire || now-run.ShutAt<walk*Production.TicksPerSecond || !CanTask(g,100,true)) return;
            // The new order lifts the pause. It stays where it is.
            QueueTask(g,new Direction(g.Id,g.Position,"Wait for a safe road") { Purpose=MovePurpose.Service });
            trips.Remove(run);
            GiveUp(g,request);
            if (request.Kind!=Service.Standby)
                desk.LogAt(now,DeskUpdate.HoldingBack,$"{g.Call} / No safe way to {(request.Team>=0 ? desk.Units[request.Team].Call : "the depot")}",
                    position:g.Position,observedAt:g.ReportedAt,unit:g.Id);
        }

        // The nearest hidden ground, looking from there towards home.
        Vector2 Refuge(Group g,Vector2 from)
        {
            var refuge=Hidden(from,home,175,step:6,room:Tailgate) ?? home;
            return (refuge-g.Position).sqrMagnitude<9*9 ? g.Position : refuge;
        }

        // Whether a driver passes a known gun, on the whole way or this far ahead. Leaving the sight of one is always right.
        bool Watched(Vector2 from,Vector2 to,float ahead=float.PositiveInfinity,float room=0) => Watched(from,to,ahead,false,out _,room);

        // The middle of the first stretch of the way that somebody could fire on, as far ahead as asked. It is looked
        // at every 40 m counted back from its end, so a driver under way sees the same places as when he set out.
        // Who only wants to know whether there is one doesn't follow it to its end.
        bool Watched(Vector2 from,Vector2 to,float ahead,bool whole,out Vector2 middle,float room=0)
        {
            Vector2 Before(float stretches) => Vector2.MoveTowards(to,from,stretches*40);
            middle=to;
            float way=Vector2.Distance(from,to);
            bool leaving=!picture.OutOfSight(from);
            int first=-1, left=Mathf.CeilToInt(way/40)-1;
            for (;left>=0 && way-left*40<=ahead;left--)
            {
                bool seen=!picture.OutOfSight(Before(left),room);
                leaving&=seen;
                if (seen && !leaving)
                {
                    if (!whole) return true;
                    if (first<0) first=left;
                }
                else if (first>=0) break;
            }
            if (first>=0) middle=Before((first+left+1)*.5f);
            return first>=0 || leaving;
        }

        // The road a driver takes, a leg at a time: straight there, or round the guns in the way by the shorter
        // side. While they watch every road there is none, and he waits out of sight.
        Vector2? Road(Group g,Vector2 to,bool standby=false) => Road(g.Position,to,standby,Unarmoured(g.Role));

        internal Vector2? Road(Vector2 from,Vector2 to,bool standby=false,bool unarmoured=true,float room=0)
        {
            // A detour is itself a stop until the next report. Keep even that leg behind a held quarter.
            bool CanWait(Vector2 at) => !standby || views[Least<float>(towns.Count,i=>(towns[i].Center-at).sqrMagnitude)].Report.Held(own.Alliance)>0;
            if (!CanWait(to)) return null;
            if (!unarmoured || !Watched(from,to,float.PositiveInfinity,true,out var middle,room)) return to;
            var across=Vector2.Perpendicular((to-from).normalized);
            for (int reach=60;reach<=180;reach+=60)
                for (int side=-1;side<=1;side+=2)
                    if (map.Routes.NearestReachable(from,middle+across*(side*reach),Travel.Wheel,out var via,16) &&
                        (via-from).sqrMagnitude>30*30 && CanWait(via) && !Watched(from,via,room:room) && !Watched(via,to,room:room)) return via;
            return null;
        }

        // The nearest of them that will do. Of two equally near the first.
        static Group Nearest(List<Group> squads,Vector2 at,System.Predicate<Group> fits=null)
        {
            Group nearest=null;
            foreach (var g in squads)
                if ((nearest==null || (g.Position-at).sqrMagnitude<(nearest.Position-at).sqrMagnitude) && fits?.Invoke(g)!=false) nearest=g;
            return nearest;
        }

        Group NearestExcavator(Vector2 at) => Nearest(desk.Units,at,static g=>g.Stats.Excavates && g.Ready);

        // The nearest excavator, or the next one from its base, gets there without driving past a known gun.
        internal bool CrewCanReach(Vector2 at)
        {
            var from=NearestExcavator(at)?.Position ??
                (ReinforcementBase(Profile.Roster[(int)Role.Mole]) is >=0 and int exit ? own.Sites[exit].Position : home);
            return Road(from,at).HasValue;
        }

        // Seconds until an excavator alone has driven there and has this standing.
        float StandsIn(Works type,Vector2 at,float length=0,Structure host=null)
        {
            var plan=Blueprint.Of(type);
            var digger=NearestExcavator(at);
            var machine=digger?.Vehicle ?? own.Excavator;
            return (digger==null ? 0 : DriveTime(digger,digger.Position,at))+
                Skirmish.CrewSeconds(own,at,plan.Effort(length,host),host==null ? plan.Staff : plan.ConversionStaff,
                    machine.Bucket,plan.Driver);
        }

        // It does before any armed enemy on report will probably have come that far.
        bool TimeFor(Works type,Vector2 at,float length=0,Structure host=null)
        {
            float seconds=StandsIn(type,at,length,host);
            return seconds<ForecastLeft && AloneFor(seconds,at);
        }

        // A new excavator could get to the next job or to one that stands open, or there is none.
        bool CrewHasWork(Vector2? next) => own.Works.Count>0 ? own.Works.Exists(work=>CrewCanReach(work.Start)) :
            !next.HasValue || CrewCanReach(next.Value);

        // There is time for it, and no crew has given the place up in the last two minutes.
        bool QuietSite(Works type,Vector2 at) => TimeFor(type,at) && !Abandoned(type,at);
        bool Abandoned(Works type,Vector2 at) =>
            FailedSite(type) is Vector2 left && (left-at).sqrMagnitude<Skirmish.ContestRadius*Skirmish.ContestRadius;

        // An excavator sees its job through. Only a site that is fought over is given up, and then once: the job is
        // dropped, the plot waits and the driver has somewhere to go.
        // Release a booking without a first bucket when all the free crews found every road watched.
        void RecallCrews()
        {
            foreach (var g in desk.Units)
            {
                if (!g.Stats.Excavates || !g.Ready || !Heard(g) || g.Disabled || g.Party>=0 || PlayerOrder(g)) continue;
                if (own.WorkByTicket(g.Details.Work) is { } job && Fought(job) &&
                    Task(g,new Direction(g.Id,Refuge(g,Vector2.MoveTowards(g.Position,home,60)),"Leave contested site"),100,true))
                    GiveUp(job);
                else if (!PullBack(g)) Rest(g);
            }
            foreach (var job in own.Works)
                if (Deserted(job)) GiveUp(job);

            // Once the forward base stands, a driver with nothing to build waits behind the main one. On wheels he is soon back.
            void Rest(Group g)
            {
                if (own.Works.Count>0 || g.PendingWork!=null || g.ActiveOrder || OnRun(g.Id) || !Ready(Works.ForwardBase) ||
                    Orders.Exists(d=>d.Kind is Directive.Line or Directive.Build or Directive.Refit) || requests.Exists(r=>r.Mends) ||
                    (g.Position-home).sqrMagnitude<60*60) return;
                if (Hidden(home-ahead*30,home,75,room:Tailgate) is Vector2 at) Task(g,new Direction(g.Id,at,"Wait behind the lines"),600);
            }

            bool Deserted(Assignment job)
            {
                // Squads dig their trench themselves, and a garrison mends its own walls.
                if (job.Type==Works.Trench && job.Builders!=null || !job.Plan.Placeable && Skirmish.Manned(job)) return false;
                bool free=true;
                foreach (var g in desk.Units)
                {
                    if (!g.Stats.Excavates || !g.Ready) continue;
                    var work=g.PendingWork ?? own.WorkByTicket(g.Details.Work);
                    if (work==job) return false;
                    free&=work==null;
                }
                return job.Contested || free && job.Completed==0 &&
                    (job.RetryAt>now ? job.RoadWatched : !AtHome(job.Start) && !CrewCanReach(job.Start));
            }

            bool Fought(Assignment job) => activeGuns.Exists(gun=>
                (gun.seen.Position-job.Start).sqrMagnitude<Skirmish.ContestRadius*Skirmish.ContestRadius);

            void GiveUp(Assignment job)
            {
                AvoidPlot(job,now);
                Orders.Add(Direction.Cancel(job));
            }
        }

        // Visible capture targets and the places our squads are already securing.
        internal readonly List<(Vector2 at,Profile stats,Faction equipment,bool disabled,int progress,int seenAt)> Hulls=new();
        int nextClaim;

        internal const string TakeVehicle="Go to the vehicle";

        // Twenty clear seconds take a base, so a squad already inside one stays for that. Defenders
        // who hold out for twice as long make it a fight to plan for. An assault keeps its own clock.
        bool Overrunning(Group g)
        {
            float reach=Site.CaptureReachOf(Works.ForwardBase);
            if (g.Stats.CanCapture && !g.EnRoute && !Committed(g.Id))
                foreach (var (known,_) in desk.KnownBases.Values)
                {
                    if ((g.Position-known).sqrMagnitude>=reach*reach) continue;
                    return now-(Notes(g).Overrunning??=now)<2*Site.CaptureSeconds*Production.TicksPerSecond;
                }
            Notes(g).Overrunning=null;
            return false;
        }

        // Our squad on its way to one, or already at the hatch. Seeing somebody doesn't turn it back, being shot at does.
        bool Securing(Group g)
        {
            bool leaving=g.Task==TakeVehicle && Notes(g).Last is { } sent && now-sent.tick<40*Production.TicksPerSecond;
            if (!leaving && g.Purpose!=MovePurpose.Board || g.UnderFire) return false;
            foreach (var hull in Hulls)
            {
                if ((hull.at-g.Destination).sqrMagnitude>=8*8 || !leaving && hull.progress<0) continue;
                // The order to take it needs men on foot.
                if (leaving && !g.Pending && g.Garrison<0) QueueTask(g,Direction.Capture(g.Id,hull.at));
                return true;
            }
            return false;
        }

        // Seconds there, to take it, and back.
        static float Detour(Group g,float way,VehicleSpec hull) =>
            2*Laws.MarchTime(g.Stats.Speed,way)+Skirmish.CaptureTicks(hull)/(float)Production.TicksPerSecond;

        // On its way into a town that is short of a squad. The vehicle waits, the town doesn't.
        bool Filling(Group g) => towns.Count>0 && townPlan.Of(g) is >=0 and var town && views[town].Posts<views[town].Needed && OnPost(g,towns[town],now)<0;

        // A quarter of the price puts it in our own ranks. The nearest squad walks over, as long as
        // the way is out of everyone's fire. It takes two fit people, as at the gate. A block's last guard
        // has to be back before it lapses. Nobody leaves an assault for it: the vehicle is still there once the yard has fallen.
        // Returns the squad it sent.
        Group SecureVehicles(Group defender)
        {
            // A purchase in this same step hasn't been paid for yet.
            if (now<nextClaim || Orders.Exists(static order => order.Kind==Directive.Recruit)) return null;
            foreach (var hull in Hulls)
            {
                if (hull.progress>=0 || Skirmish.CaptureExpense(own,hull.stats,hull.equipment)!=null || picture.Swept(hull.at)) continue;
                var near=new List<Group>(available);
                if (defender!=null) near.Add(defender);
                // An attack isn't left to a single squad for it. That one would only be called back.
                if (attack.Squads.Count==2) near.RemoveAll(attack.Squads.Contains);
                var best=Nearest(near,hull.at,g=>(g.Position-hull.at).sqrMagnitude is <90*90 and var gap && g.Stats.TakesVehicle && g.Present>=3 && !Closing(g) && !Filling(g) &&
                    !g.Contact && CanCross(g) && CanTask(g,100,true) && !Engaged(g) && Unseen(Departure(g),hull.at) &&
                    !(Detour(g,Mathf.Sqrt(gap),hull.stats.VehicleFor(hull.equipment))>=Town.Grace && LeavesPost(g,hull.at)));
                if (best==null) continue;
                available.Remove(best);
                QueueTask(best,best.Posted ? new Direction(best.Id,hull.at,TakeVehicle) : Direction.Capture(best.Id,hull.at));
                nextClaim=now+200;
                return best;
            }
            return null;
        }
    }
}
