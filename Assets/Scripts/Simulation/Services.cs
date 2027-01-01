using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // Who brings stores, fetches the wounded and mends or tows what has stopped: what squads ask for, and which truck,
    // ambulance, medic or engineer goes.
    public sealed partial class Commander
    {
        internal const int ServiceReview=2*Production.TicksPerSecond;
        bool SupportOnly => own.Support==this;

        void DispatchServices()
        {
            nextService=now+ServiceReview;
            foreach (var n in allNotes) n.Supplier=null;
            if (responders.Count>0) Services();
            ShowWaits();
            if (!SupportOnly) ReachCrew();
            if (SupportOnly)
            {
                foreach (var request in requests)
                    if (request.Kind==Service.Freight) FetchRounds(desk.Units[request.Team]);
                StockPosts();
            }
        }

        // A post with no runner whose shelf runs low gets one load. A squad that is low and has nobody coming goes first.
        void StockPosts()
        {
            foreach (var request in requests)
                if (request.Kind==Service.Freight && request.Priority>55 && Notes(request.Team).Supplier==null) return;
            for (int i=1;i<own.Sites.Count;i++)
                if (own.Sites[i] is { Plan:{ Ring:true }, Lost:false, Courier:null } post && post.Capture<=0 &&
                    post.Reported>=0 && post.Reported<post.Goal/2)
                    Orders.Add(Direction.Stock(i));
        }

        // Who is kept from whom, for the cards, the log and the map. A wait is logged once, and again only after it has ended.
        void ShowWaits()
        {
            foreach (var g in desk.Units) g.AidHeld=null;
            foreach (var (wounded,gun) in kept)
            {
                Group medic=null;
                float near=float.PositiveInfinity;
                foreach (var g in responders)
                {
                    float away=(g.Position-wounded.Position).sqrMagnitude;
                    if (g.Role is Role.Medic or Role.Ambulance && g!=wounded && g.AidHeld==null && !assigned.Contains(g.Id) && away<near)
                        (medic,near)=(g,away);
                }
                // With nobody to send it is not the enemy that keeps them waiting.
                if (medic==null) continue;
                wounded.AidHeld=medic.AidHeld=(wounded,gun);
                TellWait(wounded,wounded.AidWait);
            }
            foreach (var g in desk.Units)
                if (g.KeptBy!=null && g.Details.Pause is OrderPause.Outgunned or OrderPause.Breaking) TellWait(g,g.PauseReason);
        }

        void TellWait(Group g,string why)
        {
            if (now-g.WaitTold>=CommandPost.FightQuiet)
                desk.LogAt(now,DeskUpdate.HoldingBack,g.Call+" / "+why,false,g.Position,unit:g.Id);
            g.WaitTold=now;
        }

        // No driver can reach it. An empty vehicle, or a dry squad, can collect them and return on the same order. A squad that
        // fights, was given a post to man, is taking a base or is the only one on a town block stays.
        void FetchRounds(Group unit)
        {
            bool waits=unit.AwaitsRounds;
            if (!(unit.Stats.DirectArmor || unit.Stats.Human) || !unit.EmptyAmmo || !unit.AllowsDispatch || (waits ? unit.Reports[unit.LeaderSlot].EnRoute : unit.ActiveOrder) ||
                unit.HasPassengers || unit.OnMission || unit.Details.Pause!=OrderPause.None && !waits || unit.UnderFire) return;
            if (unit.Stats.Human && !waits && (unit.Posted || unit.Party>=0 || unit.Details.Escort!=0 || unit.Details.Watch!=null ||
                OnRun(unit.Id) || Engaged(unit) || Overrunning(unit) || UnrelievedPost(unit,desk,now).HasValue)) return;
            if (Notes(unit).Supplier is Group driver && (driver.Details.Pause!=OrderPause.RoadClosed || driver.EnRoute)) return;
            if (TruckBeside(unit)) return;
            if (RecoveryPoint(unit,true,false) is Vector2 depot && (waits ? map.Structures[unit.Target].LastCover(map,unit.Position,depot,Laws.SearchTime*Person.Pace(unit.Stats.Speed,Person.RunShare(unit.Tired),1,0))==depot :
                Unseen(unit.Position,depot)))
                Orders.Add(new Direction(unit.Id,depot,"Collect rounds") { Evade=true,Purpose=MovePurpose.Service });
        }

        bool TruckBeside(Group unit) => desk.Units.Exists(t=>t!=unit && t.SuppliesNearby && t.ReportedReserve>=unit.Stats.RoundCost &&
            Within(unit.Position,t,own.TruckReach));

        enum Service { Freight, Reload, Aid, Recovery, Standby, Repair, Tow }
        struct Request
        {
            public Service Kind;
            public Vector2 At;
            // Whom it is for, or -1.
            public int Team;
            public int Priority, Patients;
            public bool Immobile;
            public bool Mends => Kind is Service.Repair or Service.Tow;
        }
        // One order for a vehicle, a medic or an engineer. Nobody has two: the next one replaces it.
        abstract class Trip { public Group Who; }
        // Stores, the wounded, a stopped vehicle, or the post where it waits for the next of these.
        sealed class Run : Trip
        {
            public Request For;
            public Vector2 Origin;
            public int Serial;
            // When it last came closer and how near that was, and when it was sent, or -1.
            public int Progress, Issued=-1;
            public float Distance;
            // Since when it stands there and nothing gets better, or -1, and how things stood then.
            public int TransferAt=-1, Rounds;
            public float Gap;
            // Since when a driver who waits has had no way on or round, or -1.
            public int ShutAt=-1;
            public bool Matches(Request request) => For.Kind==request.Kind &&
                (request.Team>=0 && request.Team==For.Team || !request.Mends && request.Kind!=Service.Freight && (For.At-request.At).sqrMagnitude<10*10);
        }
        readonly List<Trip> trips=new();
        Trip TripOf(Group g)
        {
            foreach (var trip in trips)
                if (trip.Who==g) return trip;
            return null;
        }
        Run RunOf(Group g) => TripOf(g) as Run;
        internal void ServiceOrder(Group g)
        {
            if (RunOf(g) is Run run) run.Serial=g.Issued;
        }
        void Give(Trip trip)
        {
            trips.RemoveAll(old=>old.Who==trip.Who);
            trips.Add(trip);
        }
        // Fetching or delivering stores, or the wounded.
        internal bool OnRun(int id)
        {
            foreach (var trip in trips)
                if (trip is Run && trip.Who.Id==id) return true;
            return false;
        }
        internal bool FreeToHelp(Group driver) => TripOf(driver) is null or Run { For:{ Kind:Service.Standby } };
        // Its last trip to this place came to nothing. Another may set out at once.
        bool GaveUp(Group g,Vector2 at,float reach=16) => Notes(g).Failed is var trip && trip.until>now && (trip.at-at).sqrMagnitude<reach*reach;
        bool GaveUpOn(Group g,int team) => Notes(g).Failed is var trip && trip.until>now && trip.team==team;
        void GiveUp(Group g,in Request request) => Notes(g).Failed=(request.At,request.Kind==Service.Freight ? request.Team : -1,now+1000);
        readonly List<Request> requests=new();
        // Casualties left where the enemy's gun has them, found with the requests.
        [LanLocal("Shown only")] readonly List<(Group wounded,Sighting? gun)> kept=new();
        static readonly System.Comparison<Request> byPriority=static (a,b) =>
            (-a.Priority,a.Team,a.At.x,a.At.y).CompareTo((-b.Priority,b.Team,b.At.x,b.At.y));
        readonly List<Group> responders=new();
        readonly HashSet<int> assigned=new();

        bool HasStores(Site site,int minimum=1) =>
            site.Node && (site==own.Sites[0] ? site.Ammo : site.Reported)>=minimum;

        bool Stocked(Vector2 at,int minimum) => own.Sites.Exists(site=>!site.Lost && site.Capture<=0 && HasStores(site,minimum) &&
            (site.Position-at).sqrMagnitude<own.ResupplyReach*own.ResupplyReach);

        // A building of ours looks after wounded here.
        bool Ward(Vector2 at) => own.Sites.Exists(site=>site.Plan.ProvidesCare && Skirmish.ServiceOpen(site) &&
            Skirmish.InCareRange(own,site,at,out _));

        bool AidStop(Group g) => g.Role==Role.Ambulance && g.Ready && Heard(g) && !g.Disabled && !g.Pending && !g.EnRoute &&
            !Skirmish.Contested(desk,g,now);

        void Needs(Group g,ref int casualties)
        {
            // One pickup per team. Prefer the most urgent report, then the oldest
            // roster slot. Whoever lies at a ward does not summon an ambulance.
            int priority=0,patients=0;
            bool immobile=false;
            Vector2 at=default;
            foreach (ref readonly var p in g.Reports)
            {
                if (p.Condition is Condition.Fit or Condition.Exhausted || p.Recovered || p.Duty==Duty.Evacuated) continue;
                ++casualties;
                if (p.Building>=0) continue;
                int rank=Laws.AidPriority(p);
                if (rank>50) ++patients;
                if (rank<=priority || rank>50 && Ward(p.Position)) continue;
                if (SupportOnly && rank<=50 && (Skirmish.CareDestination(map,own,p.Position) is not { } ward ||
                    !Skirmish.NearPlace(p.Position,ward.Point))) continue;
                priority=rank;
                immobile=p.Condition==Condition.Unable;
                at=p.Position;
            }
            // A casualty lying in ground reported armour covers waits.
            if (priority>0 && (towns.Count==0 || !Notes(g).Recovering.HasValue || immobile))
            {
                if (picture.CoveringArmour(at) is { } cover)
                {
                    kept.Add((g,cover.Report));
                    return;
                }
                if (priority>50) ++fieldPatients;
                requests.Add(new Request { Kind=priority>50 ? Service.Aid : Service.Recovery, At=at, Team=g.Id, Priority=priority, Patients=patients, Immobile=immobile });
            }
        }

        void SupplyNeeds(Group g,ref int shortages)
        {
            // Cargo is for other groups. Only infantry also request a shared reserve.
            if (SupportOnly && (g.Pending || g.EnRoute && !g.AwaitsRounds || desk.Units.Exists(driver=>driver.Supply?.Target==g))) return;
            bool low=g.LowAmmo;
            if (!low && !g.ShortReserve) return;
            if (Stocked(g.Position,g.Stats.RoundCost)) return;
            if (low) ++shortages;
            ++fieldShortages;
            if (Notes(g).Recovering.HasValue || !g.Stats.Human && Repairing(g)) return;
            bool lastGuard=low && UnrelievedPost(g,desk,now).HasValue;
            // Once relief reaches the flag the old guard collects stores on its way back.
            if (low && !lastGuard && Notes(g).Unrelieved.HasValue) return;
            if (MeetingPoint(g,low) is not Vector2 at) return;
            int priority=g.EmptyAmmo ? 95 : low ? 85 : 55;
            requests.Add(new Request { Kind=Service.Freight, At=at, Team=g.Id, Priority=lastGuard ? priority+5 : priority });
        }

        // Where a driver hands over stores. He pulls up beside the squad, on the side nobody can fire at, and keeps
        // to the point agreed on for as long as it stays out of sight. Where there is no such side, a squad that is
        // low meets him further back and one with rounds left does without.
        Vector2? MeetingPoint(Group g,bool low)
        {
            float reach=own.TruckReach-2;
            bool seen=!picture.OutOfSight(g.Position,Tailgate);
            Vector2? agreed=Notes(g).Supplier is { } driver && RunOf(driver)?.For is { Kind:Service.Freight } trip &&
                trip.Team==g.Id && picture.OutOfSight(trip.At,Tailgate) ? trip.At : null;
            // A nearby truck cannot hand over heavy rounds under fire, even without a fix on the shooter.
            if (!g.Stats.Human && g.EmptyAmmo && g.UnderFire)
            {
                if (agreed is Vector2 cover && !Within(cover,g,own.TruckReach)) return cover;
                var rear=Skirmish.Standoff(own,desk,map,now,g.Position,home,home);
                return Hidden(rear,home,150,room:Tailgate);
            }
            if (agreed is Vector2 point && (point-g.Position).sqrMagnitude<=reach*reach) return point;
            if (!seen && !Skirmish.Contested(desk,g,now)) return g.Position;
            // Fire from nobody we have placed calls for distance instead.
            bool placed=seen || !g.UnderFire;
            if (placed && Hidden(g.Position,home,12,step:6,room:Tailgate) is Vector2 beside && (beside-g.Position).sqrMagnitude<=reach*reach) return beside;
            if (!low) return null;
            // Before a driver is chosen, use the yard's wheel network.
            return agreed ?? (placed ? Hidden(g.Position,home,150,room:Tailgate) : null) ??
                Skirmish.Standoff(own,desk,map,now,g.Position,home,home);
        }

        static bool OnDuty(Group g)
        {
            foreach (ref readonly var p in g.Reports)
                if (p.Duty is Duty.Carrying or Duty.Assisting) return true;
            return false;
        }

        static bool CanMend(Group g) => Skirmish.CanService(g.Role,true) && g.Reports[0].Reserve>0 || g.Stats.FieldRepairs;

        void Services()
        {
            assigned.Clear();
            foreach (var g in responders) if (Occupied(g)) assigned.Add(g.Id);
            if (requests.Count>1) requests.Sort(byPriority);
            foreach (var request in requests)
            {
                Group chosen=null;
                var job=request;
                float best=float.PositiveInfinity;
                // Whoever is sent waits until the place is out of their sight, on foot or on wheels. The squad's own men are nearer.
                bool exposed=request.Kind==Service.Aid && !picture.OutOfSight(request.At), coming=false;
                foreach (var g in responders)
                {
                    if (!request.Mends && LiftOf(g)!=null) continue;
                    var run=RunOf(g);
                    bool same=run?.Matches(request)==true;
                    if (assigned.Contains(g.Id))
                    {
                        if (!same) continue;
                        if (request.Kind==Service.Freight) Notes(request.Team).Supplier=g;
                        chosen=null;
                        coming=true;
                        break;
                    }
                    bool fits=request.Kind switch
                    {
                        Service.Freight=>g.Stats.Cargo>0 && !GaveUpOn(g,request.Team),
                        Service.Recovery=>g.Role==Role.Medic,
                        Service.Repair=>CanMend(g),
                        Service.Tow=>g.Stats.Tows,
                        _=>!exposed && (g.Role==Role.Medic || g.Role==Role.Ambulance && (request.Immobile || request.Patients>1 ||
                            (g.Position-request.At).sqrMagnitude<150*150))
                    };
                    if (!fits || g.Id==request.Team || GaveUp(g,request.At) ||
                        !same && (Notes(g).Last is { } last && now-last.tick<200 || Committed(run,request) || g.Stats.ArmoredSupply && RepairDue(g))) continue;
                    var candidate=request;
                    float score=request.Mends ? RecoverySeconds(g,ref candidate) : Until(g,request)-(same ? 7 : 0);
                    if (score>=best)
                    {
                        // Keep the accepted job while the road is watched, unless another crew can get through.
                        if (same && request.Mends && chosen==null) chosen=g;
                        continue;
                    }
                    best=score;
                    job=candidate;
                    chosen=g;
                }
                if (chosen==null)
                {
                    if (exposed && !coming) kept.Add((desk.Units[request.Team],picture.CoveringArmour(request.At)?.Report));
                    continue;
                }
                assigned.Add(chosen.Id);
                if (!float.IsPositiveInfinity(best)) Serve(chosen,job);
            }
            foreach (var g in responders)
            {
                if (assigned.Contains(g.Id) || LiftOf(g)!=null) continue;
                Vector2 at;
                if (!SupportOnly && !g.Stats.DirectArmor && !g.Stats.FieldRepairs && ServicePost(g) is Vector2 post)
                    at=post+side*(g.Role==Role.Hauler?8:g.Role==Role.Medic?-8:0);
                else
                {
                    var run=RunOf(g);
                    if (run==null) continue;
                    if (!SupportOnly) { trips.Remove(run); continue; }
                    at=run.Origin;
                    if (!g.EnRoute && (at-g.Position).sqrMagnitude<12) { trips.Remove(run); continue; }
                }
                if (!GaveUp(g,at)) Serve(g,new Request { Kind=Service.Standby, At=at, Team=-1 });
            }
        }

        // Whether it takes no request: it carries people, is needed where it is, keeps out of fire or fetches stores itself.
        bool Occupied(Group g)
        {
            var run=RunOf(g);
            if (g.Details.Pause!=OrderPause.None || g.Order==Intent.SupplyWait && run?.For.Mends==true && g.Stats.FieldRepairs) return true;
            if (Skirmish.Relaying(desk,g))
            {
                if (run!=null) trips.Remove(run);
                return true;
            }
            if (SupportOnly && (g.Order==Intent.SupplyWait && run==null && now-g.OrderedAt<200 || g.Posted || g.EnRoute && run==null || g.OnMission)) return true;
            if (!g.AllowsDispatch || Evacuates(g) || PlayerOrder(g) || g.LowAmmo || Notes(g).Recovering.HasValue ||
                !g.EnRoute && Refilling(g) || !Spared(g) || g.HasPassengers ||
                g.Role==Role.Medic && (OnDuty(g) || NeedsRest(g)))
            {
                if (!g.Pending && !SupportOnly) trips.Remove(run);
                else if (run?.For.Kind==Service.Freight) Notes(run.For.Team).Supplier=g;
                return true;
            }
            // A breakdown can take an empty truck off its circuit, never a promised ride.
            if (LiftOf(g) is Lift lift) return lift.Leg is not (Leg.Return or Leg.Patrol) || lift.Riders.Count!=0 || g.UnderFire;
            if ((!SupportOnly || run!=null) && Unarmoured(g.Role) && PullBack(g)) return true;
            if (run!=null && Stalled(run))
            {
                if (run.For.Kind==Service.Freight && !g.EnRoute)
                {
                    var recipient=desk.Units[run.For.Team];
                    if (!Within(recipient.Position,g,own.HandoverReach(g.Stats)))
                        desk.LogAt(now,DeskUpdate.HoldingBack,$"{g.Call} / Can't reach {recipient.Call} to hand over supplies",
                            position:g.Position,observedAt:g.ReportedAt,unit:g.Id);
                }
                GiveUp(g,run.For);
                if (SupportOnly)
                {
                    run.For=new Request { Kind=Service.Standby, At=run.Origin, Team=-1 };
                    run.Progress=now;
                    run.Distance=Vector2.Distance(g.Position,run.Origin);
                    if (g.EnRoute) return true;
                }
                else trips.Remove(run);
                run=null;
            }
            // A moving crew can briefly report a corner with no line to the hull. Judge its stand on arrival.
            if (run?.For.Mends==true && g.EnRoute && Within(run.For.At,g,own.TruckReach) &&
                requests.Exists(run.Matches) && picture.OutOfSight(run.For.At)) return true;
            // Finish an accepted delivery, but don't strand a damaged carrier
            // waiting for cargo at a post whose remaining stores are reserved.
            if (g.Stats.ArmoredSupply && RepairDue(g))
            {
                if (run?.For.Kind==Service.Freight && g.Reports[0].Reserve>=30) return false;
                trips.Remove(run);
                return true;
            }
            if (SupportOnly && run==null && !requests.Exists(r=>r.Kind==Service.Freight)) return false;
            // Its gun is worth more to an attack under way than a full hold.
            if (g.Stats.DirectArmor && attack.Launched>=0 && run?.For.Kind is null or Service.Reload && !requests.Exists(static r=>r.Kind==Service.Freight)) return false;
            if (g.Stats.Cargo==0 || g.Reports[0].Reserve>=(run?.For.Kind==Service.Reload ? g.Stats.Cargo*3/4 : 30)) return false;
            Site source=null;
            float best=float.PositiveInfinity;
            foreach (var s in own.Sites)
            {
                float d=(g.Position-s.Position).sqrMagnitude;
                if (d>=best || s.Lost || s.Capture>0 || !HasStores(s) || GaveUp(g,s.Position,20)) continue;
                source=s;
                best=d;
            }
            if (source==null)
            {
                if (!SupportOnly) trips.Remove(run);
                return !SupportOnly || run==null;
            }
            var dir=best>1?(g.Position-source.Position).normalized:ahead;
            Serve(g,new Request { Kind=Service.Reload, At=source.Position+dir*(source.Plan.Radius+4), Team=-1 });
            return true;
        }

        // It comes no nearer, or stands there and nothing gets better.
        bool Stalled(Run run)
        {
            var g=run.Who;
            float distance=Vector2.Distance(g.Position,run.For.At);
            // A squad with rounds left won't leave its post to meet a truck. Measure to the squad, not the parking place.
            bool arrived=distance<=10;
            if (run.For.Kind==Service.Freight && !g.EnRoute)
            {
                var recipient=desk.Units[run.For.Team];
                int reach=own.HandoverReach(g.Stats);
                arrived=Within(recipient.Position,g,reach) || recipient.EmptyAmmo && distance<=reach;
            }
            if (distance<run.Distance-4 || arrived) { run.Progress=now; run.Distance=distance; }
            if (arrived && !g.EnRoute && run.For.Team>=0)
            {
                var other=desk.Units[run.For.Team];
                if (run.For.Kind==Service.Freight && (!other.Stats.Human || other.EmptyAmmo))
                {
                    // Arrival buys time to meet. Only closing the gap or receiving rounds buys more.
                    float gap=Vector2.Distance(other.Position,g.Position);
                    int rounds=other.ReportedAmmo.stock;
                    if (run.TransferAt<0 || gap<run.Gap-4 || rounds>run.Rounds) (run.TransferAt,run.Gap,run.Rounds)=(now,gap,rounds);
                    // Shells and missiles cross only after both have stood side by side for 55 seconds.
                    return now-run.TransferAt>=(other.Stats.Human || gap>own.HandoverReach(g.Stats) ? 900 : 1400);
                }
                if (run.For.Mends)
                {
                    if (run.TransferAt<0 || own.Supplies<other.RepairCost) run.TransferAt=now;
                    return now-run.TransferAt>=600;
                }
            }
            // Whoever loads stays for as long as something still comes off the shelf.
            if (arrived && !g.EnRoute && run.For.Kind==Service.Reload)
            {
                int load=g.Reports[0].Reserve;
                if (run.TransferAt<0 || load>run.Rounds) (run.TransferAt,run.Rounds)=(now,load);
                return now-run.TransferAt>=600;
            }
            run.TransferAt=-1;
            return !arrived && (now-run.Progress>=900 || run.Issued>=0 && g.OrderedAt==run.Issued &&
                g.ReportedAt>=g.OrderedAt && g.Reply!=OrderReply.HeldUp && FailedMove(g).HasValue);
        }

        // In how many seconds the job is done, at its own pace. One that can't bring all the stores at once drives back for more.
        float Until(Group g,in Request request)
        {
            float way=g.Stats.Human ? Walk(g,g.Position,request.At) : DriveTime(g,g.Position,request.At);
            if (request.Kind!=Service.Freight) return way;
            int missing=desk.Units[request.Team].ReportedShortage, load=Mathf.Max(1,g.Reports[0].Reserve);
            return way*(2*Mathf.Max(1,Mathf.CeilToInt(missing/(float)load))-1);
        }

        // Where idle trucks and medics wait. In a town fight they stand behind the front
        // town, so squads refill there. One truck stays free to carry the next squads up.
        Vector2? ServicePost(Group g)
        {
            if (towns.Count==0) return Secured==0 ? null : Frontier-ahead*12;
            if (g.Role==Role.Hauler && !desk.Units.Exists(other=>other.Role==Role.Hauler && other.Id<g.Id && other.Ready && other.Supply==null)) return null;
            // Only a delivery takes a truck into a fight. A waiting post has to stay quiet.
            return AidPoint() is Vector2 at && (g.Role!=Role.Hauler || !picture.Bled(at) && !Skirmish.Contested(desk,at,now)) ? at : null;
        }

        // Close behind the town being fought over, on our side of it. A town is the front
        // once we hold a quarter there, not from the moment we set out.
        Vector2? AidPoint()
        {
            int front=Front();
            if (front<0 || views[front].Report.Held(own.Alliance)==0)
            {
                front=-1;
                for (int i=0;i<towns.Count;i++)
                    if (i!=rearTown && views[i].Guard!=null && views[i].Report.Held(own.Alliance)>0 &&
                        (front<0 || views[i].Exposed>views[front].Exposed)) front=i;
            }
            if (front<0) return null;
            var at=Vector2.MoveTowards(towns[front].Center,home,75);
            return Hidden(at,home,75);
        }

        // A driver finishes the job he has for as long as it is asked for. Only a far greater need takes him off it.
        bool Committed(Run run,Request other)
        {
            int mine=run==null ? -1 : requests.FindIndex(run.Matches);
            return mine>=0 && other.Priority-requests[mine].Priority<25;
        }

        void Serve(Group g,Request request)
        {
            var run=RunOf(g);
            if (request.Kind==Service.Freight) Notes(request.Team).Supplier=g;
            var recipient=request.Kind==Service.Freight ? desk.Units[request.Team] : null;
            bool standoff=recipient!=null && request.At!=recipient.Position;
            // Keep the handover still. If the threat clears first, close the remaining distance.
            if (recipient!=null && run?.TransferAt>=0 && run.For.Team==request.Team &&
                recipient.EmptyAmmo && (standoff || recipient.EnRoute) &&
                !Skirmish.Contested(desk,g,now)) return;
            if (standoff && !map.Routes.Reachable(g.Position,request.At,Travel.Wheel))
                request.At=Skirmish.Standoff(own,desk,map,now,recipient.Position,g.Position,home);
            bool same=run?.Matches(request)==true;
            if (!same) Give(run=new Run { Who=g, Origin=run?.Origin ?? g.Position, Serial=g.Issued,
                Progress=now, Distance=Vector2.Distance(g.Position,request.At) });
            run.For=request;
            if (recipient!=null && !g.EnRoute && Within(recipient.Position,g,own.HandoverReach(g.Stats)))
            {
                // The approach succeeded. Its short report cannot fail a later move by the recipient.
                run.Issued=-1;
                return;
            }
            if (request.Mends && !g.EnRoute)
            {
                var hull=desk.Units[request.Team];
                bool tow=request.Kind==Service.Tow;
                if (CanReachHull(g,hull,tow))
                {
                    if ((tow || g.Stats.FieldRepairs) && !hull.Pending) Orders.Add(Direction.Recover(g.Id,hull,tow));
                    return;
                }
            }
            if (!request.Mends && !g.EnRoute && ((g.Position-request.At).sqrMagnitude<=(request.Kind==Service.Standby ? 12 : 9*9) ||
                same && run.Issued>=0 && now-run.Issued<600 && (g.Destination-request.At).sqrMagnitude<12*12)) return;
            bool park=request.Immobile && g.Role==Role.Ambulance ||
                recipient!=null && !standoff && !recipient.Stats.Human;
            float gap=(g.Destination-request.At).sqrMagnitude;
            if (same && g.EnRoute && gap<(recipient!=null ? own.TruckReach*own.TruckReach : 10*10) && (!park || gap>=6*6)) return;
            var goal=request.At;
            // Keep the recipient as the progress reference, but park clear
            // of the patient or vehicle and inside service range.
            if (SupportOnly && recipient!=null && !standoff && (recipient.EmptyAmmo || !recipient.Stats.Human))
            {
                var near=Vector2.MoveTowards(request.At,g.Position,own.TruckReach-2);
                if (!map.Routes.NearestReachable(g.Position,near,g.Stats.Travel,out goal,own.TruckReach,
                    at=>Within(at,recipient,own.TruckReach-2) && !Within(at,recipient,6) &&
                        map.Routes.Open(at,Routes.WreckSize(g).magnitude) && picture.OutOfSight(at,Tailgate)))
                    ParkBeside(g,request.At,out goal);
            }
            else if (park) ParkBeside(g,request.At,out goal);
            string reason=request.Kind switch
            {
                Service.Freight=>"Deliver stores",
                Service.Reload=>"Collect stores",
                Service.Standby=>request.At==run.Origin ? "Returning to post" : "Staff service point",
                Service.Repair=>"Repair "+desk.Units[request.Team].Call,
                Service.Tow=>"Tow "+desk.Units[request.Team].Call,
                _=>g.Role==Role.Medic?"Recover casualties":"Provide field care"
            };
            bool standby=request.Kind==Service.Standby && !SupportOnly && towns.Count>0;
            if (Road(g,goal,standby) is not Vector2 way) return;
            if (Task(g,new Direction(g.Id,way,reason) { Purpose=MovePurpose.Service },200))
            {
                run.Issued=now;
                run.TransferAt=-1;
            }
        }

        bool SafeService(Site site) => site.Side==own.Side && Skirmish.ServiceOpen(site) &&
            !Skirmish.Contested(desk,site,now);

        // Vehicles are mended here, or new people join a squad: at a building of ours, or beside the nearest truck.
        bool Serves(Vector2 at,bool repair,out Group truck)
        {
            truck=null;
            foreach (var site in own.Sites)
                if (site.Plan.Serves(repair) && (!site.Plan.Ring || HasStores(site)) &&
                    (at-site.Position).sqrMagnitude<=own.ResupplyReach*own.ResupplyReach && SafeService(site)) return true;
            truck=Nearest(desk.Units,at,v=>Within(at,v,own.TruckReach) && Skirmish.CanService(v.Role,repair) && ServiceStop(v));
            return truck!=null;
        }

        static bool Within(Vector2 at,Group g,float reach) => (g.Position-at).sqrMagnitude<=reach*reach;

        // Somebody looks after wounded here: in a ward, beside an ambulance or at a Russian field station.
        bool Treats(Vector2 at,out Group station)
        {
            station=null;
            if (Ward(at)) return true;
            station=Nearest(desk.Units,at,v=>AidStop(v) ? Within(at,v,Skirmish.AmbulanceReach) : v.FieldStation && Within(at,v,own.TruckReach) && ServiceStop(v));
            return station!=null;
        }

        // A squad gets stronger here: new people join it, or somebody looks after its wounded.
        bool Helped(Group g,Vector2 at) => g.Dead>0 && Serves(at,false,out _) || g.Wounded>0 && Treats(at,out _);

        // One with passengers to fetch or to set down is gone in a moment.
        bool ServiceStop(Group truck) => truck.Ready && Heard(truck) && !truck.ActiveOrder && truck.SuppliesNearby &&
            LiftOf(truck) is null or { Leg: Leg.Return } && !Skirmish.Contested(desk,truck,now);

        // Winch from cover only if the pull takes the vehicle out of the reported field of fire.
        void RepairNeeds(Group g)
        {
            var driver=Mender(g);
            bool tow=picture.UnderGuns(g.Position);
            if (tow && g.Holding || driver?.Busy==true || !tow && driver==null &&
                (own.Supplies<g.RepairCost || Skirmish.Contested(desk,g,now) || Serves(g.Position,true,out var truck) && truck==null)) return;
            var kind=tow ? Service.Tow : Service.Repair;
            requests.Add(new Request { Kind=kind, At=g.Position, Team=g.Id, Priority=70 });
        }

        // A stand reachable on foot from the yard may be on the wrong side of a wall for a driver.
        Vector2? RepairStand(Group helper,Group hull,bool tow)
        {
            if (!helper.EnRoute && CanReachHull(helper,hull,tow) && picture.OutOfSight(helper.Position)) return helper.Position;
            float reach=tow ? Skirmish.TowReach : helper.Stats.FieldRepairs ? Skirmish.ExcavatorReach : own.TruckReach;
            var back=(helper.Position-hull.Position).normalized;
            for (int i=0;i<8;i++)
            {
                var at=hull.Position+Fan(back,i,45)*(reach-(tow || helper.Stats.FieldRepairs ? .5f : 2));
                if (!map.Routes.NearestReachable(helper.Position,at,helper.Stats.Travel,out at,2) || !picture.OutOfSight(at)) continue;
                if (helper.Stats.Travel==Travel.Wheel && !map.Routes.HasRoom(at,Routes.WreckSize(helper))) continue;
                if (tow ? !CanTow(helper,hull,at) :
                    helper.Stats.FieldRepairs ? !FittersReach(at,hull,helper) : !Within(at,hull,reach)) continue;
                return at;
            }
            // A narrow street can leave only a sliver beside the near end of a long hull.
            if (!tow && helper.Stats.Excavates && !picture.Bled(hull.Position) &&
                map.Routes.NearestReachable(helper.Position,hull.Position+back*reach,Travel.Wheel,out var beside,
                    Mathf.CeilToInt(2*reach),at=> !Within(at,hull,6) && map.Routes.HasRoom(at,Routes.WreckSize(helper)) &&
                        FittersReach(at,hull,helper) && picture.OutOfSight(at))) return beside;
            return null;
        }

        float RecoverySeconds(Group helper,ref Request request)
        {
            var hull=desk.Units[request.Team];
            bool tow=request.Kind==Service.Tow;
            if (RepairStand(helper,hull,tow) is not Vector2 at)
            {
                // No clear pull. A quiet crew can still take help from behind cover.
                if (!tow || Skirmish.Contested(desk,hull,now) || own.Supplies<hull.RepairCost ||
                    !CanMend(helper) || RepairStand(helper,hull,false) is not Vector2 beside) return float.PositiveInfinity;
                request.Kind=Service.Repair;
                tow=false;
                at=beside;
            }
            request.At=at;
            int fitters=tow || !helper.Stats.FieldRepairs ? 0 : Mathf.Min(Skirmish.Fitters,helper.Reports.Length);
            var damage=hull.Reports[0].Crew;
            float time=Laws.RepairSetup*Skirmish.Step+Laws.RepairSeconds(damage.TrackBroken,Laws.RepairHands(hull.CrewSize-damage.Wounded,fitters,helper.Role,own.Faction));
            if (tow)
            {
                var axis=at-hull.Position;
                float pull=Skirmish.TowRoom(helper,hull,axis.magnitude);
                time+=(Skirmish.Tow.TakeUp+Skirmish.Tow.PullTicks(axis.normalized,hull.Reports[0].Facing,hull.Vehicle,pull))
                    /(float)Production.TicksPerSecond;
            }
            if (at==helper.Position) return time;
            if (Road(helper,at) is not Vector2 via || helper.Stats.Human && Watched(helper.Position,at) ||
                !map.Routes.Reachable(helper.Position,at,helper.Stats.Travel)) return float.PositiveInfinity;
            return time+(helper.Vehicle!=null ? DriveTime(helper,helper.Position,via)+DriveTime(helper,via,at) :
                Laws.MarchTime(helper.Stats.Speed,Vector2.Distance(helper.Position,via)+Vector2.Distance(via,at),helper.Tired));
        }

        bool CanReachHull(Group helper,Group hull,bool tow)
        {
            if (picture.UnderGuns(helper.Position)) return false;
            if (tow) return CanTow(helper,hull,helper.Position);
            return helper.Stats.FieldRepairs ? FittersReach(helper.Position,hull,helper) : Within(helper.Position,hull,own.TruckReach);
        }

        bool CanTow(Group helper,Group hull,Vector2 at)
        {
            float distance=Vector2.Distance(at,hull.Position);
            float pull=Skirmish.TowRoom(helper,hull,distance);
            if (distance>Skirmish.TowReach) return false;
            for (;pull>=1;--pull)
            {
                var end=Vector2.MoveTowards(hull.Position,at,pull);
                if (Skirmish.VehicleRecovery.Lane(map,at,hull.Position,hull.Reports[0].Facing,Routes.WreckSize(hull),end))
                    return !picture.UnderGuns(end);
            }
            return false;
        }

        // From the near face, as the work itself counts it: behind a truck a digger stops 8 m from its middle but 3 m from its tail.
        bool FittersReach(Vector2 from,Group hull,Group helper)
        {
            var edge=Skirmish.NearEdge(Routes.WreckSize(hull),hull.Position,hull.Reports[0].Facing,from);
            return Skirmish.FieldEngineering.Reach(map,from,helper.Stats.Eye,edge)==null;
        }

        // Who is on the way to a stopped hull. It stays on the roll that long.
        Group Mender(Group g) => desk.Units.Find(who=>RunOf(who) is { For:{ Mends:true } } run && run.For.Team==g.Id);

        // A stopped vehicle nearby comes before the next ride. Once it runs again, two can carry people.
        bool MendsFirst(Group truck)
        {
            if (truck.Reports[0].Reserve<30) return false;
            foreach (var request in requests)
                if (request.Mends && Mender(desk.Units[request.Team])==null && (truck.Position-request.At).sqrMagnitude<250*250 &&
                    !GaveUp(truck,request.At) && Road(truck,request.At).HasValue) return true;
            return false;
        }

        // Keep back one repair point per stopped vehicle and the cost of the replacements already requested.
        int Promised()
        {
            int price=0, people=own.Personnel;
            foreach (var trip in trips)
                if (trip is Run { For:{ Mends:true } } run) price+=desk.Units[run.For.Team].RepairCost;
            foreach (var g in desk.Units)
            {
                if (!g.Ready || !g.Stats.Human || !Notes(g).Recovering.HasValue) continue;
                int places=Mathf.Min(g.Dead,people);
                people-=places;
                price+=places*g.Stats.ReplacementCostFor(own.Faction);
            }
            return price;
        }
    }
}
