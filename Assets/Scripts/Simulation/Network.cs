using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum RunnerLeg : byte { None, Leaving, Outbound, Returning }

    // What a person posted at an outpost does there.
    public enum PostDuty : byte { None, Gunner, Soldier, Runner, Observer }

    // A blueprint carries a value, not a live list of orders. Editing the next
    // placement cannot change an earlier job, and nothing here reserves stock.
    public readonly struct PostRoster
    {
        public const int Capacity=Skirmish.PostRingSides/2;
        public static readonly PostRoster Empty=default;
        public static readonly PostRoster Infantry=Empty.With(Role.Line,true);
        readonly int mask;
        public readonly int Seats, Personnel, Slots;

        PostRoster(int mask)
        {
            this.mask=mask;
            Seats=Personnel=Slots=0;
            for (int i=0;i<Profile.Roster.Length;++i)
            {
                if ((mask & (1<<i))==0) continue;
                var profile=Profile.Roster[i];
                Seats+=profile.Members;
                Personnel+=profile.Personnel;
                ++Slots;
            }
        }

        public bool Has(Role role) => (mask & (1<<(int)role))!=0;

        internal int CostFor(Force force)
        {
            int cost=0;
            foreach (var role in Skirmish.WatchRoles)
                if (Has(role)) cost+=force.UnitCost(role);
            return cost;
        }

        public PostRoster With(Role role,bool on) => Set(1<<(int)role,on);
        internal PostRoster With(PostRoster teams,bool on) => Set(teams.mask,on);
        PostRoster Set(int bits,bool on) => new PostRoster(on ? mask|bits : mask & ~bits);
    }

    internal sealed partial class Person
    {
        internal PostDuty Posting;
        internal Site PostedAt;
        internal RunnerLeg Errand;
        internal int ErrandStock, ErrandAt, ErrandOrder;
        // A destination distinguishes a supply trip from a radio report.
        internal Site ErrandTo;
        internal string ErrandProblem;
        internal int Carry;

        internal void EndErrand() => (Errand,ErrandTo,ErrandProblem)=(RunnerLeg.None,null,null);
        internal bool Gunner => !Launcher &&
            (Posting==PostDuty.Gunner && AtPost && PostedAt!=null && !PostedAt.Lost || OnGun);
        internal bool FieldObserver;
        internal bool Spotter => FieldObserver && !UnderPressure && !TravelPending && Mobile && !Inside ||
            Posting==PostDuty.Observer && AtPost && PostedAt!=null && !PostedAt.Lost;
    }

    // Supply roads lead toward the surviving base. Trucks act on reported stock, runners bridge radio cuts.
    public sealed partial class Skirmish
    {
        internal const int Load = 120, RadioReach = 150;
        const int MinimumShipment=Load/4;
        // What the army at home sends for a full load handed over at a forward base, and how long it takes to replace a lost truck.
        internal const int Shipment=20, TruckReplacement=30*Production.TicksPerSecond;
        // What one person carries on foot, and how far a runner will walk for it.
        public const int RunnerLoad = Load/2, RunnerReach = 260;
        public static int Capacity(PostDuty duty) => duty switch
        {
            PostDuty.Gunner => 2, PostDuty.Runner => 1, PostDuty.Observer => 1, _ => 0
        };

        public void SetPriority(Site site,Urgency priority)
        {
            if (site==null || !site.Node || !PlayerSide(site.Side) || site.Priority==priority) return;
            site.Priority=priority;
            if (site.Type==Works.Depot) Link(Of(site.Side));
            Desk(site.Side).LogAt(Ticks,DeskUpdate.Info,$"Supply road to {site.Name} {(priority==Urgency.Paused ? "paused" : "resumed")}");
        }

        bool RadioUp(Force f,Site post)
        {
            if (RadioOverride(f.Side,post.Position) is bool linked) return linked;
            if (Ticks<post.JamUntil) return false;
            foreach (var s in f.Sites)
                if (s!=post && !s.Lost && s.Type is Works.ForwardBase or Works.Relay &&
                    (s.Position-post.Position).sqrMagnitude<RadioReach*RadioReach) return true;
            return FieldStationAt(f,post.Position);
        }

        internal void Jam(Site post,int seconds) => post.JamUntil=Mathf.Max(post.JamUntil,Ticks+seconds*20);
        public bool RadioCut(Site post) => post.Type==Works.Outpost && !RadioUp(Of(post.Side),post);

        public static readonly Role[] WatchRoles =
            { Role.Line, Role.Guard, Role.Mortar, Role.Medic, Role.Sniper, Role.AntiArmor, Role.Engineer, Role.Scout };

        internal static bool IsWatchRole(Role role) => System.Array.IndexOf(WatchRoles,role)>=0;

        // Check seats now. The forward base waits for the supplies and people.
        public string WatchError(PostRoster watch)
        {
            if (Winner!=0) return "Battle over";
            int supported=0;
            foreach (var role in WatchRoles)
                if (watch.Has(role)) ++supported;
            if (supported!=watch.Slots) return "Choose an outpost team";
            return watch.Seats>PostRoster.Capacity ? $"Needs {watch.Seats} seats / {PostRoster.Capacity} available" : null;
        }

        public string SetWatch(Assignment job,PostRoster watch)
        {
            if (job==null || job.Type!=Works.Outpost || !PlayerSide(job.Side) || !Of(job.Side).Works.Contains(job))
                return "That outpost is no longer planned";
            if (WatchError(watch) is string reason) return reason;
            job.Watch=watch;
            return null;
        }

        public static string WatchSummary(PostRoster watch,Faction faction=Faction.Union)
        {
            if (watch.Slots==0) return "No teams requested";
            if (watch.Slots==1)
                foreach (var role in WatchRoles)
                    if (watch.Has(role)) return Profile.Roster[(int)role].NameFor(faction)+" requested";
            return $"{watch.Slots} teams requested";
        }

        void InitializeWatch(Assignment job,Site post)
        {
            if (!PlayerSide(post.Side)) return;
            var crew=CrewOf(post.Host);
            // Ask once at completion. A later redirect must leave the outpost empty.
            if (job.Watch.Slots==0) Staff(post.Host,crew,automatic:true);
            int due=Ticks+5*Production.TicksPerSecond;
            foreach (var role in WatchRoles)
                if (job.Watch.Has(role)) crew.Watch.Add(new StaffRequest(role,due,crew.Watch));
        }

        static StaffRequest RequestFor(Crew crew,Role role)
        {
            foreach (var request in crew.Watch)
                if (request.Role==role) return request;
            return null;
        }

        static bool AvailablePost(Force f,Site post) =>
            post is { Type: Works.Outpost, Lost: false, Host: { Collapsed: false } }
            && post.Side==f.Side && post.Host.Service==post && f.Sites.Contains(post);

        bool AvailablePost(Site post) => post!=null && PlayerSide(post.Side) && AvailablePost(Of(post.Side),post);

        StaffRequest PostRequest(Site post,Role role) =>
            crews.TryGetValue(post.Host,out var crew) ? RequestFor(crew,role) : null;

        public bool PostRequested(Site post,Role role) => AvailablePost(post) && PostRequest(post,role)!=null;

        public string SetPostRequest(Site post,Role role,bool on)
        {
            if (Winner!=0) return "Battle over";
            if (!AvailablePost(post)) return "That outpost is gone";
            if (!IsWatchRole(role)) return "Choose an outpost team";
            var crew=CrewOf(post.Host);
            var request=RequestFor(crew,role);
            if (on)
            {
                if (request==null) crew.Watch.Add(request=new StaffRequest(role,Ticks,crew.Watch));
                request.Due=Ticks;
                Provision(post,request);
            }
            else if (request!=null)
            {
                RefundTraining(request);
                Recall(post,request);
                request.Cancel();
            }
            return null;
        }

        void Recall(Site post,StaffRequest request)
        {
            var team=request.Team;
            if (team==null || team.Wiped) return;
            if (team.ExitPost==post) { team.ExitPost=null; return; }
            var g=request.Assigned;
            if (g.Target!=post.Host.Id || !Orderable(g)) return;
            var home=Force.SupplyBase(post);
            if (home!=null &&
                Map.Routes.Nearest(home.Position+(post.Position-home.Position).normalized*(home.Plan.Radius+3),
                    Travel.Foot,out var door,8) && Move(g,door)) return;
            Move(g,post.Host.Door);
        }

        static bool BoundFor(Section team,Group report,Site post) => !team.Wiped && !report.Safe &&
            (team.ExitPost==post || report.Target==post.Host.Id || report.Garrison==post.Host.Id);

        // IncomingCrew omits teams in production or on their way from the base.
        bool ReinforcementsDue(Site post)
        {
            if (PostPurchase(post)!=null) return true;
            foreach (var team in Teams(post.Side))
                if (team.ExitPost==post && CanServe(team)) return true;
            return false;
        }

        // Present already counts mobile arrivals. Reserve seats for incapacitated occupants too.
        static (int seats,bool staffed) PostOccupancy(Group group,Site post)
        {
            int seats=group.Present;
            bool staffed=false;
            if (group.Held>0)
                foreach (ref readonly var member in group.Reports)
                {
                    if (member.Building!=post.Host.Id) continue;
                    if (member.Condition is Condition.Dead or Condition.Unable) ++seats;
                    else staffed=true;
                }
            return (seats,staffed);
        }

        // Prefer a team on duty to one still en route, including teams posted by the player.
        public Group PostGroup(Site post,Role role) => AvailablePost(post) ? FindPostGroup(post,role) : null;

        Group FindPostGroup(Site post,Role role)
        {
            Group found=null;
            foreach (var team in Teams(post.Side))
            {
                if (team.Role!=role) continue;
                var g=Desk(team.Side).Units[team.Id];
                if (!BoundFor(team,g,post) || !CanServe(team)) continue;
                if (g.Target==post.Host.Id && PostOccupancy(g,post).staffed) return g;
                if (found==null || g.Target==post.Host.Id || team.ExitPost==post) found=g;
            }
            return found;
        }

        Production PostPurchase(Site post,Role? role=null,StaffRequest skip=null)
        {
            foreach (var item in Of(post.Side).Queue)
                if (item.Outpost==post && (role==null || item.Role==role) && (skip==null || item.Request!=skip))
                    return item;
            return null;
        }

        // A recovered team still owns its retry after a refused order clears the destination.
        bool PostCovered(Site post,Role role,StaffRequest pending=null) =>
            pending!=null && (pending.Cancelled || CanServe(pending.Team)) ||
            PostGroup(post,role)!=null || PostPurchase(post,role,pending)!=null;

        // A pending order can still carry the previous assignment's reply.
        static string PostDelay(Site post,Group group)
        {
            if (group.ReportedAt<0 || !group.Ready) return group.Activity;
            if (group.Pending) return null;
            if (group.Entry.Active && group.Entry.Building==post.Host.Id) return group.Entry.Status;
            return group.Reply==OrderReply.HeldUp ? group.Feedback ?? "Held up" : null;
        }

        // Count only this base’s queue, then estimate travel from the last radio fix.
        public int PostEta(Site post,Role role)
        {
            if (!AvailablePost(post)) return -1;
            var g=FindPostGroup(post,role);
            if (g==null) return Of(post.Side).DispatchEstimate(PostPurchase(post,role)).seconds;
            if (PostOccupancy(g,post).staffed) return g.Target==post.Host.Id ? 0 : -1;
            if (PostDelay(post,g)!=null) return -1;
            // New troops gather at their base before they receive the order to enter the post.
            var team=Team(g);
            var door=post.Host.Door;
            float seconds=0;
            if (team.ExitPost==post)
            {
                // FinishArrival waits for the last rank, then everyone starts again from rest.
                seconds=WaySeconds(g,g.Destination)+Laws.RestartTime(g.Stats.Speed);
                seconds+=Production.RankGap*((g.Present-1)/3)/g.Stats.Speed;
                seconds+=Siltline.Radio.OrderDelay(Of(g.Side),g.Destination,g)*Step;
                seconds+=Laws.MarchTime(g.Stats.Speed,Map.Routes.Ride(g.Destination,door,null),g.Tired);
            }
            else seconds=WaySeconds(g,door);
            return Mathf.Max(1,Mathf.CeilToInt(seconds+ReportTime(g,door)));
        }

        public string PostStatus(Site post,Role role)
        {
            if (!AvailablePost(post)) return "That outpost is gone";
            var g=FindPostGroup(post,role);
            if (g!=null)
            {
                if (PostOccupancy(g,post).staffed)
                    return g.Holding ? "Holding" : g.Target==post.Host.Id ? "On duty" : "Leaving";
                return PostDelay(post,g) ?? "En route";
            }
            if (PostPurchase(post,role) is { } item)
            {
                if (Of(post.Side).DispatchEstimate(item).blocked is string reason) return reason;
                if (item.Short is string wait) return wait;
                if (item.Request?.Team!=null) return item.Waiting ? "Replacement queued" : "Replacing";
                return item.Waiting ? "Queued" : "Preparing";
            }
            var request=PostRequest(post,role);
            return request==null ? null : request.Waiting ?? PostSourceError(post) ?? "Requested";
        }

        void Provision(Site post,StaffRequest request)
        {
            if (Ticks<request.Due) return;
            // After a refund the original team may still need its order.
            if (request.Training!=null)
            {
                if (!PostCovered(post,request.Role,request)) return;
                RefundTraining(request);
            }
            if (PostCovered(post,request.Role)) return;
            // Retry a failed entry with the same team unless reassigned. Never buy a second unit.
            var team=request.Team;
            if (team is { Wiped:false } && (team.Safe || request.Assigned.Pending)) return;
            if (CanServe(team))
            {
                if (team.InboundOrder) return;
                var group=request.Assigned;
                if (!Orderable(group)) { request.Waiting=group.Activity; return; }
                request.Waiting=PostSeatError(Of(post.Side),post,group.Present);
                if (request.Waiting!=null) return;
                request.Waiting="No way to the outpost";
                request.Due=Ticks+5*Production.TicksPerSecond;
                HoldPosition(team,post.Host,staffing:request);
                return;
            }
            if (ReplacementWaits(request,post)) return;
            request.Waiting=Purchase(Of(post.Side),Profile.Roster[(int)request.Role],post:post,request:request).Error;
        }

        // No team follows a lost one into the same guns. The next is bought once no enemy is on report there or at the site.
        bool ReplacementWaits(StaffRequest request,Site site)
        {
            if (request.Team is not { Wiped:true } lost) return false;
            if (Ticks<request.Due) return true;
            var desk=Desk(site.Side);
            if (!Contested(desk,site,Ticks) && !Contested(desk,lost.Position,Ticks,current:true)) return false;
            request.Waiting="Waits until the enemy leaves";
            request.Due=Ticks+5*Production.TicksPerSecond;
            return true;
        }

        // Reserve seats from purchase until the garrison order takes over.
        internal int PostVacancies(Force f,Site post)
        {
            int places=post.Host.Capacity;
            foreach (var item in f.Queue)
                if (item.Outpost==post && item.Stats.Human) places-=item.Stats.Members;
            var reports=Desk(f.Side).Units;
            foreach (var team in Teams(f.Side))
            {
                var report=reports[team.Id];
                if (BoundFor(team,report,post))
                    places-=PostOccupancy(report,post).seats;
            }
            return Mathf.Max(0,places);
        }

        static string PostSourceError(Site post) => Force.SupplyBase(post)!=null ? null : "No supply base";

        string PostSeatError(Force f,Site post,int members) =>
            members<=PostVacancies(f,post) ? null : members==1 ? "Needs 1 free seat" : $"Needs {members} free seats";

        internal string PostError(Force f,Role role,Site post)
        {
            if (!AvailablePost(f,post)) return "That outpost is gone";
            if (PostSourceError(post) is string error) return error;
            var profile=Profile.Roster[(int)role];
            // A vehicle guards it from outside.
            return profile.Human ? PostSeatError(f,post,profile.Members) : null;
        }

        public int Posted(Site post,PostDuty duty)
        {
            int n=0;
            foreach (var p in people)
                if (p.PostedAt==post && p.Posting==duty && p.Health!=Condition.Dead) ++n;
            return n;
        }

        internal OrderCheck RunnerQuote(Site post)
        {
            if (Winner!=0) return new OrderCheck("Battle over");
            if (!AvailablePost(post)) return new OrderCheck("That outpost is gone");
            if (post.Courier!=null) return new OrderCheck("This outpost already has a runner");
            if (post.Capture>0 || Contested(post)) return new OrderCheck("Enemies are at this outpost");
            return OrderCheck.Cost(Of(post.Side),Profile.Runner.Cost,Profile.Runner.Personnel);
        }

        internal string HireRunner(Site post) => RunnerOrder(post).Error;

        internal OrderCheck RunnerOrder(Site post)
        {
            var check=RunnerQuote(post);
            if (!check.Success) return check;
            if (!Map.Routes.Nearest(post.Host.Door,Travel.Foot,out var entry,3)) return new OrderCheck("Outpost entrance blocked");
            var f=Of(post.Side);
            f.Supplies-=Profile.Runner.Cost;
            f.Personnel-=Profile.Runner.Personnel;
            var runner=Add(f.Side,Profile.Runner,post.Name+" runner",entry).Leader;
            (runner.Posting,runner.PostedAt)=(PostDuty.Runner,post);
            post.Courier=runner;
            return default;
        }

        // Forward pickups keep an eighth of their target for local use.
        static int Floor(Force f,Site source) => source==f.Sites[0] ? 0 : source.Goal/8;

        void Link(Force f) => SupplyNetwork.Link(f);
        void ReportStock(Force f,Site site,int minimum=2) => SupplyNetwork.ReportStock(f,site,minimum);

        internal readonly SupplyRoutes SupplyNetwork;
        internal sealed class SupplyRoutes
        {
            [LanLocal("Owning battle")] readonly Skirmish game;
            internal SupplyRoutes(Skirmish game) => this.game=game;

            readonly List<(int due,Site site,int stock,int at)> stockReports = new();
            internal int nextStockReport=int.MaxValue;

            // Warm the editor JIT on a scratch force before the first tick.
            static bool warmed;
            internal void Warm()
            {
                if (warmed) return;
                warmed=true;
                var f=new Force(1,game.Company.Yard,"Warm",0,size:game.Map.Size);
                f.Sites[0].Ammo=Load;
                var post=new Site { Type=Works.ForwardBase, Side=1, Position=game.Company.Yard+Vector2.right*20, Name="Warm",
                    Reported=0, ReportedAt=0 };
                f.Sites.Add(post);
                Link(f);
                Neediest(f,post,post.Position,0,null);
            }

            internal void State(ref LanHash h)
            {
                h.Add(stockReports.Count);
                foreach (var report in stockReports)
                {
                    h.Add(report.site.Side); h.Add(game.Of(report.site.Side).Sites.IndexOf(report.site));
                    h.Add(report.stock); h.Add(report.at); h.Add(report.due);
                }
            }

            internal void ChangeDriver(Section s,Site to)
            {
                var old=s.Supply?.Destination;
                if (old==to) return;
                if (old!=null) siteDrivers[old].Remove(s);
                if (to==null) return;
                if (!siteDrivers.TryGetValue(to,out var drivers)) siteDrivers.Add(to,drivers=new(2));
                drivers.Add(s);
            }

            internal void ReportStock(Force f,Site site,int minimum=2)
            {
                int delay=minimum+Mathf.RoundToInt(48*Mathf.Min(1,Vector2.Distance(site.Position,f.Yard)/191));
                int due=game.Ticks+delay;
                stockReports.Add((due,site,site.Ammo,game.Ticks));
                nextStockReport=Mathf.Min(nextStockReport,due);
            }

            // Keep relays in site order so equally near pickups keep the same winner.
            [LanLocal("Rebuilt on relink")] readonly List<(Site site,float home)> supplyBases=new(8);
            internal void Link(Force f)
            {
                var root=f.SupplyRoot;
                supplyBases.Clear();
                foreach (var n in f.Sites)
                {
                    n.Parent=root==null || n==root || n.Lost || n.Side!=f.Side || !n.Node || n.Host?.Collapsed==true ? null : root;
                    if (n.Parent!=null && (n.Type==Works.ForwardBase || n.Type==Works.Depot &&
                        n.Priority!=Urgency.Paused && n.Goal-Floor(f,n)>=MinimumShipment))
                        supplyBases.Add((n,(n.SupplyPoint-root.Position).sqrMagnitude));
                }
                if (supplyBases.Count==0) return;
                // Require progress toward the root. Direct forward-base roads prevent duplicate income.
                foreach (var n in f.Sites)
                {
                    if (n.Parent==null || n.Type==Works.ForwardBase) continue;
                    float home=(n.SupplyPoint-root.Position).sqrMagnitude;
                    float distance=home;
                    foreach (var (m,fromYard) in supplyBases)
                    {
                        if (fromYard>=home) continue;
                        float d=(m.Position-n.SupplyPoint).sqrMagnitude;
                        if (d<distance) { distance=d; n.Parent=m; }
                    }
                }
            }

            [LanLocal("Index of assigned supply lines")] readonly Dictionary<Site,List<Section>> siteDrivers=new(8);
            // What is on its way to a site: in a runner's hands and on the trucks, and for a new plan also what trucks still
            // empty have gone to fetch. A driver must never wait for himself or for another who already waits.
            internal int Pending(Site site,SupplyLine asking=null,bool promised=true)
            {
                int load=site.RunnerCarry;
                if (site.Priority==Urgency.Paused || !siteDrivers.TryGetValue(site,out var drivers)) return load;
                foreach (var truck in drivers)
                {
                    var line=truck.Supply;
                    if (line==asking || line.Blocked || line.Done || truck.Wiped || truck.Safe ||
                        line.Loading && line.Wait==SupplyWait.Inbound) continue;
                    load+=truck.Reserve>0 ? truck.Reserve : promised && line.Convoy && line.Loading && line.Stage!=SupplyStage.Waiting ? Load : 0;
                }
                return load;
            }

            Site FightingAt(CommandPost desk,Site target,Site from) => Contested(desk,target,game.Ticks) ? target :
                from!=null && Contested(desk,from,game.Ticks) ? from : null;

            // Where a base's own truck does the most good next: the emptiest base for the shortest drive.
            Site Neediest(Force f,Site home,Vector2 at,int cargo,SupplyLine line)
            {
                var desk=game.Desk(f.Side);
                Site best=null;
                float top=0;
                foreach (var n in f.Sites)
                {
                    if (!n.Node || n.Lost || n.Parent is not { Lost:false } from || n.Priority==Urgency.Paused ||
                        line?.Blocked==true && line.Destination==n || FightingAt(desk,n,from)!=null) continue;
                    int known=game.ReportedStores(n), need=n.Goal-Mathf.Max(n.Ammo,known);
                    if (need>=MinimumShipment) need-=Pending(n,line);
                    // The first truck opens the road, however little it can bring.
                    bool opens=n==home && !n.Linked && n.Type==Works.ForwardBase;
                    if (need<MinimumShipment && !opens || !opens && cargo+game.ReportedStores(from)-Floor(f,from)<MinimumShipment) continue;
                    float distance=Vector2.Distance(at,from.Position)+Vector2.Distance(from.Position,n.SupplyPoint);
                    // A nearby half-full base must not starve an empty outpost.
                    float shortfall=Mathf.Clamp01(need/(float)Mathf.Max(1,n.Goal));
                    float score=Mathf.Clamp(need,1,Load)*(.25f+3*shortfall*shortfall)/(60+distance);
                    if (n==home) score*=1.5f;
                    if (known<=0) score*=2;
                    if (score<=top) continue;
                    (top,best)=(score,n);
                }
                return best;
            }

            // A truck whose base is gone goes to the next base without one.
            Section Orphan(Force f)
            {
                foreach (var s in game.Teams(f.Side))
                    if (s.Stats==Profile.Convoy && !s.Wiped && !s.Safe && !s.Leader.Crew.Disabled &&
                        !f.Sites.Exists(site=>!site.Lost && site.Truck==s)) return s;
                return null;
            }

            // Every base in the field has its own truck. Half a minute after a loss the main base sends another.
            void Convoy(Force f,Site site,Site root)
            {
                if (site.Truck is { } lost && (lost.Wiped || game.Desk(f.Side).Units[lost.Id].Disabled))
                {
                    site.Truck=null;
                    site.Opened=false;
                    site.TruckDue=game.Ticks+TruckReplacement;
                    bool hunted=game.Stalked(f.Side,lost.Position,lost.Position);
                    if (hunted) site.HuntedUntil=site.TruckDue+DriveTicks(lost.Vehicle,(site.Parent??root).SupplyPoint,site.SupplyPoint);
                    var sends=hunted ? "the next waits until the enemy leaves the road" : $"replacement in {TimeLabel.Seconds(TruckReplacement/Production.TicksPerSecond)}";
                    game.Desk(f.Side).LogAt(game.Ticks,DeskUpdate.TruckLost,$"{site.Name} / truck {(lost.Wiped ? "lost" : "disabled")} / {sends}",
                        true,game.Desk(f.Side).Units[lost.Id].Position);
                }
                if (site.Truck==null)
                {
                    if (game.Ticks<site.TruckDue) return;
                    // No truck follows one that armour or an aircraft destroyed into the same guns. While one of them covers
                    // this base's road on report, and until none has for as long as the drive takes, its next one waits.
                    if (f.Sites.Exists(other=>game.Ticks<other.HuntedUntil))
                    {
                        var load=(site.Parent??root).SupplyPoint;
                        if (game.Stalked(f.Side,root.SupplyPoint,load) || game.Stalked(f.Side,load,site.SupplyPoint))
                            site.HuntedUntil=game.Ticks+DriveTicks(Profile.Convoy.VehicleFor(f.Faction),load,site.SupplyPoint);
                        if (game.Ticks<site.HuntedUntil) return;
                    }
                    site.Truck=Orphan(f);
                    if (site.Truck==null)
                    {
                        bool docked=game.LoadingBay(f,root,site.SupplyPoint,out var at,out var outward);
                        if (!docked && !game.FindBay(f,Role.Hauler,out at,root.Position)) return;
                        site.Truck=game.Add(f.Side,Profile.Convoy,Skirmish.NextCall(f,Role.Hauler,Profile.Convoy),at);
                        if (docked) site.Truck.Leader.PreviousFacing=site.Truck.Leader.Facing=outward;
                    }
                }
                var truck=site.Truck;
                var group=game.Desk(f.Side).Units[truck.Id];
                var line=truck.Supply;
                // Whoever gave it another order keeps it until that is done.
                if (line==null ? !group.AllowsDispatch || group.ActiveOrder || game.SeatsTaken(group,reserved:true)>0 :
                    !line.Convoy || !line.Blocked && truck.Reserve>0 && (line.Stage!=SupplyStage.Waiting || line.Wait==SupplyWait.Contact)) return;
                var next=Neediest(f,site,truck.Position,truck.Reserve,line) ?? site;
                // The last base left has nowhere to fetch from.
                if (next.Parent is { } from && (line==null || line.Destination!=next || line.Source!=from))
                    game.StartSupply(group,from,next,null,convoy:true);
            }

            internal void Step(Force f)
            {
                if (game.Ticks%20==5) Link(f);
                if (f.SupplyRoot is Site root)
                    for (int i=0;i<f.Sites.Count;i++)
                        if ((game.Ticks+i)%10==0 && f.Sites[i] is { HasTruck:true, Lost:false } site) Convoy(f,site,root);
                DeliverStock(f);
                if (game.Ticks%20==7) { Outposts(f); WalkHome(f,game.Desk(f.Side)); }
            }

            // Several reports can change one shelf in a tick. Preserve filing order.
            void DeliverStock(Force f,Person runner=null)
            {
                if (runner==null && game.Ticks<nextStockReport) return;
                nextStockReport=int.MaxValue;
                int kept=0;
                for (int k=0;k<stockReports.Count;++k)
                {
                    var r=stockReports[k];
                    if (r.due<=game.Ticks && game.Of(r.site.Side)==f)
                    {
                        Heard(r.site,r.stock,r.at);
                        continue;
                    }
                    // Only a runner who arrives can supersede a radio report in flight.
                    if (runner!=null && r.site==runner.PostedAt && r.at==runner.ErrandAt) continue;
                    // Include reports due for the other side on this same tick.
                    nextStockReport=Mathf.Min(nextStockReport,r.due);
                    if (kept!=k) stockReports[kept]=r;
                    ++kept;
                }
                stockReports.RemoveRange(kept,stockReports.Count-kept);
                if (runner!=null) Heard(runner.PostedAt,runner.ErrandStock,runner.ErrandAt);
            }

            static void Heard(Site site,int stock,int at)
            {
                if (at<site.ReportedAt) return;
                (site.Reported,site.ReportedAt)=(stock,at);
            }

            // Whoever is in the outpost sees to its gun, then to its glass, then to the second gun. A man keeps his duty until
            // he is down or gone. Then the next one takes it over, somebody still on his way there if nobody inside can.
            static readonly PostDuty[] duties = { PostDuty.Gunner, PostDuty.Observer, PostDuty.Gunner };
            void ManDuties(Site post)
            {
                System.Span<int> open=stackalloc int[(int)PostDuty.Observer+1];
                foreach (var duty in duties) ++open[(int)duty];
                foreach (var p in game.people)
                {
                    if (p.PostedAt!=post || p.Posting is not (PostDuty.Gunner or PostDuty.Observer)) continue;
                    if (OnWatch(p,post)) --open[(int)p.Posting];
                    else p.Posting=PostDuty.Soldier;
                }
                foreach (var duty in duties)
                {
                    if (open[(int)duty]<=0) continue;
                    Person best=null;
                    int most=0;
                    foreach (var p in game.people)
                    {
                        if (p.PostedAt!=post || p.Posting!=PostDuty.Soldier || !p.Mobile) continue;
                        int suits=Suits(p,duty);
                        if (suits>0 && OnWatch(p,post)) suits+=InPlace;
                        if (suits<=most) continue;
                        (best,most)=(p,suits);
                    }
                    if (best==null) continue;
                    best.Posting=duty;
                    --open[(int)duty];
                }
            }

            static bool Seated(Person p,Site post) => p.Mobile && p.Inside && p.Building==post.Host;
            // Not while he sees to a comrade.
            static bool OnWatch(Person p,Site post) => Seated(p,post) && p.Duty==Duty.Holding;

            // More than any man is better suited than another.
            const int InPlace=8;
            static int Suits(Person p,PostDuty duty)
            {
                if (duty==PostDuty.Gunner && (p.ServesLauncher || p.Team.Stats.PilotsDrone && !SpareOperator(p))) return 0;
                bool glass=p.Team.Role is Role.Scout or Role.Sniper or Role.Drone;
                int suits=duty==PostDuty.Observer ? glass ? 3 : p.SquadGunner ? 1 : 2 : p.SquadGunner ? 3 : glass ? 1 : 2;
                return p.Health==Condition.Fit ? suits+3 : suits;
            }

            // Another one of the team stays free to fly.
            static bool SpareOperator(Person p)
            {
                foreach (var mate in p.Team.People)
                    if (mate!=p && mate.Mobile && mate.Posting!=PostDuty.Gunner) return true;
                return false;
            }

            [LanLocal("Rebuilt on outpost review")] readonly Dictionary<Site,int> watchStrength=new();

            void Outposts(Force f)
            {
                var desk=game.Desk(f.Side);
                // Redirecting a recovered team can leave relief queued behind other jobs.
                for (int i=f.Queue.Count-1;i>=0;--i)
                    if (Force.ReliefCancelled(f.Queue[i])) game.Refund(f,i);

                // Reserve seats on issue but change local duties only on acceptance.
                watchStrength.Clear();
                foreach (var team in game.Teams(f.Side))
                {
                    if (team.Stats.Unarmed) continue;
                    var post=team.Garrison?.Service;
                    if (team.Wiped || post==null || post.Type!=Works.Outpost || post.Lost ||
                        post.Side!=f.Side || team.Accepted.Building!=team.Garrison.Id) post=null;
                    string posted=null;
                    foreach (var p in team.People)
                    {
                        // Those it has no room for live on their own rations.
                        if (post!=null && Seated(p,post))
                        {
                            watchStrength.TryGetValue(post,out int count);
                            watchStrength[post]=count+1;
                        }
                        if (p.PostedAt==post) continue;
                        (p.Posting,p.PostedAt)=(PostDuty.None,post);
                        if (post==null || p.Health==Condition.Dead) continue;
                        p.Posting=PostDuty.Soldier;
                        team.Respond(posted??=$"Posted at {post.Name}");
                    }
                }
                foreach (var post in f.Sites)
                {
                    if (post.Type is Works.ForwardBase or Works.Depot or Works.Helipad && post!=f.Sites[0] && !post.Lost && game.Ticks>=post.NextReport)
                    {
                        post.NextReport=game.Ticks+600;
                        ReportStock(f,post);
                    }
                    if (post.Type!=Works.Outpost) continue;
                    var runner=post.Courier;
                    post.Runners=default;
                    if (runner!=null && (post.Lost || post.Host is not { Collapsed:false } || runner.Health==Condition.Dead || runner.Recovered))
                    {
                        ReleaseRunner(f,post);
                        runner=null;
                    }
                    if (post.Lost || post.Host==null || post.Host.Collapsed) continue;
                    ManDuties(post);
                    if (game.PlayerSide(f.Side) && post.Host.Service==post)
                        foreach (var request in game.CrewOf(post.Host).Watch) game.Provision(post,request);
                    watchStrength.TryGetValue(post,out int manned);
                    // Rations and medical stores: one a quarter-minute for every three posted.
                    if (game.Ticks%300<20 && manned>0) post.Ammo=Mathf.Max(0,post.Ammo-(manned+2)/3);
                    bool report=false;
                    if ((manned>0 || runner!=null) && game.Ticks>=post.NextReport)
                    {
                        post.NextReport=game.Ticks+600;
                        if (game.RadioUp(f,post)) ReportStock(f,post,4);
                        else report=post.Parent is { Lost:false };
                    }
                    if (runner==null) continue;
                    if (runner.Mobile && runner.Errand!=RunnerLeg.None) Errand(f,runner,desk);
                    if (runner.Errand==RunnerLeg.None && runner.Health==Condition.Fit && !runner.InCare && !runner.TravelPending)
                    {
                        // A supply trip also delivers the report. A paused road stops trucks only.
                        int room=post.Goal-post.Ammo;
                        if (room>0) room-=Pending(post);
                        // Batch small top-ups, but never wait on a low shelf or waste a report trip.
                        bool shortfall=room>0 && (room>=RunnerLoad || Site.LowSupply(post.Ammo,post.Goal) || report);
                        bool unsafePost=shortfall && Contested(desk,post,game.Ticks);
                        var source=shortfall && !unsafePost ? RunnerSource(f,post,room) : null;
                        if (source!=null || report) StartErrand(runner,post,source);
                        else if (shortfall) post.Runners.problem=unsafePost ? "Enemies are at this outpost" : "No safe pickup in range";
                    }
                    post.Runners.carry=runner.Carry;
                    if (runner.Errand==RunnerLeg.Returning) post.Runners.returning=1;
                    else if (runner.Errand!=RunnerLeg.None)
                    {
                        post.Runners.fetching=1;
                        post.Runners.source=runner.ErrandTo ?? post.Parent;
                    }
                    post.Runners.problem??=runner.Mobile ? runner.ErrandProblem : "Runner needs help";
                }
            }

            void StartErrand(Person p,Site post,Site source)
            {
                (p.Errand,p.ErrandTo,p.ErrandProblem)=(RunnerLeg.Leaving,source,null);
                (p.ErrandStock,p.ErrandAt)=(post.Ammo,game.Ticks);
                p.ErrandOrder=p.LastOrder;
                p.Team.Respond($"Runner to {(source ?? post.Parent).Name}");
            }

            // Both trips deliver a report on arrival. A supply runner also brings stock back.
            void Errand(Force f,Person p,CommandPost desk)
            {
                var post=p.PostedAt;
                bool haul=p.ErrandTo!=null;
                var to=p.ErrandTo ?? post.Parent;
                if (p.Errand==RunnerLeg.Returning)
                {
                    // Outpost staff never occupy a firing port or displace a garrison.
                    var door=post.Host.Door;
                    if (DistanceSquared(p.Position,door)<=9 && game.Map.Routes.OpenSegment(p.Position,door,Travel.Foot))
                    {
                        if (p.Carry>0)
                        {
                            post.Ammo+=p.Carry;
                            post.RunnerStores+=p.Carry;
                            p.Carry=0;
                            if (game.RadioUp(f,post)) ReportStock(f,post,4);
                        }
                        p.EndErrand();
                    }
                    else if (!p.TravelPending && !p.InCare) ReturnRunner(p);
                    return;
                }
                if (to==null || !ServiceOpen(to) || to.Side!=f.Side || haul && FightingAt(desk,post,to)!=null)
                {
                    ReturnRunner(p,Contested(desk,post,game.Ticks) ? "Enemies are at this outpost" : "Nothing can be picked up there");
                    return;
                }
                if (p.Errand==RunnerLeg.Leaving)
                {
                    if (RunnerDoor(p.Position,to,out var door) && p.Accept(game.Map,door,p.LastOrder)) p.Errand=RunnerLeg.Outbound;
                    else ReturnRunner(p,$"No route to {to.Name}");
                    return;
                }
                if (game.Ticks-p.ErrandAt>3600)
                {
                    ReturnRunner(p,$"No route to {to.Name}");
                    return;
                }
                if ((p.Position-to.Position).sqrMagnitude>(to.Plan.Radius+6)*(to.Plan.Radius+6)) return;
                DeliverStock(f,p);
                if (!haul)
                {
                    desk.LogAt(game.Ticks,DeskUpdate.Info,$"Runner from {post.Name} · {p.ErrandStock} ammo",false,post.Position,p.ErrandAt,unit:p.Team.Id);
                    ReturnRunner(p);
                    return;
                }
                // Recheck the shelf and any incoming trucks at pickup.
                int room=post.Goal-post.Ammo-Pending(post);
                int take=Mathf.Max(0,Mathf.Min(RunnerLoad,Mathf.Min(to.Ammo-Floor(f,to),room)));
                to.Ammo-=take;
                if (take>0 && to!=f.Sites[0]) ReportStock(f,to);
                p.Carry=take;
                ReturnRunner(p,take>0 ? null : room<=0 ? "No more supplies needed" : $"{to.Name} has no spare supplies");
            }

            void ReturnRunner(Person p,string reason=null)
            {
                p.Errand=RunnerLeg.Returning;
                p.ErrandProblem=p.Accept(game.Map,p.PostedAt.Host.Door,p.LastOrder) ? reason : "Entrance blocked";
            }

            void LoseCarry(Person p,CommandPost desk,string from)
            {
                desk.LogAt(game.Ticks,DeskUpdate.RunnerLost,$"Runner from {from} down · {p.Carry} ammo lost",true,unit:p.Team.Id);
                p.Carry=0;
            }

            internal void ReleaseRunner(Force f,Site post)
            {
                var runner=post.Courier;
                runner.EndErrand();
                (runner.PostedAt,runner.Posting)=(null,PostDuty.None);
                post.Courier=null;
                post.Runners=default;
                if (runner.Health==Condition.Dead || runner.Recovered)
                {
                    var desk=game.Desk(f.Side);
                    if (runner.Carry!=0) LoseCarry(runner,desk,post.Name);
                    if (!post.TakenDown) desk.LogAt(game.Ticks,DeskUpdate.NeedRunner,post.Name+" needs a new runner",true,post.Position);
                }
                else Stranded(f,runner,post);
            }

            // After losing a post, its runner takes any cargo back to a friendly shelf.
            void Stranded(Force f,Person p,Site post)
            {
                if (!p.Mobile || p.Inside) return;
                Vector2 door=default;
                float near=float.PositiveInfinity;
                foreach (var s in f.Sites)
                {
                    if (s==post || !s.Node || !ServiceOpen(s) || s.Side!=f.Side) continue;
                    float d=(s.Position-p.Position).sqrMagnitude;
                    if (d>=near || !RunnerDoor(p.Position,s,out var at)) continue;
                    (near,door)=(d,at);
                }
                if (near==float.PositiveInfinity) return;
                // A crew on its own doesn't set out past weapons its side knows of. They wait and look again.
                if (p.Team.Stats==Profile.Crewman && game.NearbyInfantry(p.Team,friendly:true)==null &&
                    p.Known(p.Position,door)?.Quiet(p.Position,door)==false) return;
                p.Accept(game.Map,door,p.LastOrder);
            }

            // Runners who lost their post and crews who lost their vehicle. At a base they count as staff again.
            void WalkHome(Force f,CommandPost desk)
            {
                foreach (var p in game.people)
                {
                    if (!p.Team.Stats.Unarmed || p.PostedAt!=null || p.Team.Company!=f || p.Team.Safe) continue;
                    // Whoever gave him a lift has only to come near.
                    bool rides=p.Aboard && p.Carrier!=p.LeftHull?.Team && !p.Carrier.Leader.Airborne && p.Health!=Condition.Dead;
                    if (!p.Mobile && !rides)
                    {
                        if (p.Carry!=0 && (p.Health==Condition.Dead || p.Recovered)) LoseCarry(p,desk,p.Team.Call);
                        continue;
                    }
                    foreach (var s in f.Sites)
                    {
                        if (!s.Node || !ServiceOpen(s) || s.Side!=f.Side) continue;
                        // Aircraft need clear ground outside the HQ buildings.
                        float reach=rides && p.Carrier.Stats.Helicopter && s.Plan.Base ? BaseReach(s) : s.Plan.Radius+6;
                        if ((s.Position-p.Position).sqrMagnitude>reach*reach) continue;
                        s.Ammo+=p.Carry;
                        desk.LogAt(game.Ticks,DeskUpdate.Info,$"{p.Team.Call} returned to {s.Name}"+(p.Carry>0 ? $" with {p.Carry} ammo" : null),unit:p.Team.Id);
                        if (rides) { p.ClearSeat(); p.Team.Riding=null; }
                        p.Carry=0;
                        ++f.Personnel;
                        if (p.Team.Stats==Profile.Crewman) f.ReturnedCrew.Add(p);
                        p.Team.Safe=true;
                        game.RadioFor(f.Side).Report(p.Team,game.Supported(p.Team));
                        break;
                    }
                    // Whoever has been given an order stays with it.
                    if (p.Team.Safe || !p.Mobile || p.TravelPending || p.InCare || p.Rescues || desk.Units[p.Team.Id].Issued!=0) continue;
                    if (p.Team.Stats==Profile.Crewman)
                    {
                        if (!game.CrewCanReturn(p)) continue;
                    }
                    else if (SeekCompany(p)) continue;
                    if (!game.Besieged(p)) Stranded(f,p,null);
                }
            }

            // Under fire he stays in the cover he has. In the open he makes for the nearest squad if that is closer than home, and stays with it until it is quiet.
            bool SeekCompany(Person p)
            {
                if (!p.UnderFire(game.Ticks)) return false;
                if (p.Sheltered) return true;
                Section best=null;
                float near=float.PositiveInfinity;
                foreach (var s in p.Team.Company.Sites)
                    if (s.Node && ServiceOpen(s)) near=Mathf.Min(near,(s.Position-p.Position).sqrMagnitude);
                foreach (var team in game.Teams(p.Team.Side))
                {
                    float d=(team.Position-p.Position).sqrMagnitude;
                    if (d<near && Town.CanHold(team.Leader)) (near,best)=(d,team);
                }
                if (best==null) return false;
                if (near>4*4 && game.Map.Routes.NearestReachable(p.Position,best.Position,Travel.Foot,out var at,4)) p.Accept(game.Map,at,p.LastOrder);
                return true;
            }

            bool RunnerDoor(Vector2 from,Site site,out Vector2 door)
            {
                float reach=site.Plan.Radius+6;
                var apron=site.Position+(from-site.Position).normalized*(site.Plan.Radius+3);
                return game.Map.Routes.NearestReachable(from,apron,Travel.Foot,out door,8) &&
                    (door-site.Position).sqrMagnitude<=reach*reach;
            }

            Site RunnerSource(Force f,Site post,int room)
            {
                Site best=null;
                float cost=float.PositiveInfinity;
                foreach (var s in f.Sites)
                {
                    if (!ServiceOpen(s) || s.Side!=f.Side || s.Type is not (Works.ForwardBase or Works.Depot)) continue;
                    float d=(s.Position-post.Position).sqrMagnitude;
                    if (d>RunnerReach*RunnerReach) continue;
                    int load=Mathf.Min(Mathf.Min(room,RunnerLoad),Mathf.Min(game.ReportedStores(s),s.Ammo)-Floor(f,s));
                    // Compare distance per store. A nearly empty base can still help in a pinch.
                    if (load<=0 || d>=cost*load*load || Contested(game.Desk(f.Side),s,game.Ticks) ||
                        !RunnerDoor(post.Courier.Position,s,out _)) continue;
                    (cost,best)=(d/(load*load),s);
                }
                return best;
            }
        }
    }
}
