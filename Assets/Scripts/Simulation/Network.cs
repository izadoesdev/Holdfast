using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    internal enum RunnerState { Ready, Unassigned, Full, Empty, Blocked, Contested, Lost, LockedOut, Traveling, Inbound }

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
        public int Cost(Force force)
        {
            int cost=0;
            foreach (var role in Skirmish.WatchRoles)
                if (Has(role)) cost+=force.UnitCost(role);
            return cost;
        }

        public PostRoster With(Role role,bool on)
        {
            int bit=1<<(int)role;
            return new PostRoster(on ? mask|bit : mask & ~bit);
        }
    }

    internal sealed partial class Person
    {
        internal PostDuty Posting;
        internal Site PostedAt;
        // A runner's trip with the outpost's report: 1 leaving the post, 2 on
        // the road to the parent site, 3 walking back.
        internal int Errand, ErrandStock, ErrandAt, ErrandOrder;
        // A supply runner picked by the player's count at this outpost, the
        // site this trip draws from, and the stores in hand. Stores stay with
        // the person until handed in at a friendly site or lost with them.
        internal bool Hauls;
        internal Site ErrandTo;
        internal int Carry;
        internal bool Gunner => Posting==PostDuty.Gunner && AtPost && PostedAt!=null && !PostedAt.Lost || OnGun;
        internal bool Spotter => Posting==PostDuty.Observer && AtPost && PostedAt!=null && !PostedAt.Lost;
    }

    // The supply network runs itself. Every FOB, depot and outpost draws from
    // a parent: the main FOB, or a FOB nearer to it. Trucks pick the road whose
    // site is shortest of stores by what headquarters has heard, weighted by
    // priority and distance; a paused road gets no trucks. Sites report their
    // stock by radio; an outpost whose radio is cut sends a runner instead.
    public sealed partial class Skirmish
    {
        internal const int Load = 120, RadioReach = 150;
        // What one person carries on foot, and how far a runner will walk for it.
        public const int RunnerLoad = 12, RunnerReach = 260;
        public static int Capacity(PostDuty duty) => duty switch
        {
            PostDuty.Gunner => 2, PostDuty.Soldier => 3, PostDuty.Runner => 1, PostDuty.Observer => 1, _ => 0
        };

        sealed class Posting { public Section Team; public Site Post; public int Serial; }
        readonly List<Posting> postings = new();
        // Only forward pickups use this list. There are a handful per battle;
        // avoid first-use tuple hashing on the tick that plans the first trip.
        readonly List<(SupplyRun run,Site source,Vector2 pad)> pads = new(8);
        readonly List<(int due,Site site,int stock,int at)> stockReports = new();
        readonly int[] wheelSeen = { -1, -1 }, waited = new int[2];

        // The network's first decision comes minutes into a battle, often on a
        // busy tick, and a just-in-time runtime (the editor's) compiles it
        // then. Make one throwaway decision on a scratch force before the first
        // tick instead; nothing of it touches this battle.
        static bool warmed;
        void WarmNetwork()
        {
            if (warmed) return;
            warmed=true;
            var f=new Force(1,Company.Yard,"Warm",0);
            f.Sites[0].Ammo=Load;
            var run=new SupplyRun(Company.Yard);
            var post=new Site { Type=Works.ForwardBase, Side=1, Position=Company.Yard+Vector2.right*20, Name="Warm",
                Run=run, Reported=0, ReportedAt=0 };
            f.Sites.Add(post);
            Link(f);
            Choose(f,run);
            run.Tick(Map);
        }

        public void SetPriority(Site site,Urgency priority)
        {
            if (site==null || !site.Node || site.Side!=1) return;
            if (site.Priority==priority) return;
            site.Priority=priority;
            // A truck loading at its source can still take the new priority.
            // Dispatch returns its reserved cargo there before choosing again.
            // Keep the loading clock and leave trips on the road alone.
            foreach (var node in Company.Sites)
                if (node.Run is { AtHome:true } run) run.Decided=false;
            Headquarters.LogAt(Ticks,priority switch
            {
                Urgency.Paused => $"Supply road to {site.Name} paused",
                Urgency.High => $"Supply road to {site.Name}: high priority",
                _ => $"Supply road to {site.Name}: normal"
            });
        }

        public void CyclePriority(int index)
        {
            if (index<=0 || index>=Company.Sites.Count) return;
            var site=Company.Sites[index];
            SetPriority(site,(Urgency)(((int)site.Priority+1)%3));
        }

        // Every FOB, depot and outpost hangs off the nearest of the main FOB and
        // the FOBs closer to it than itself. Cheap: a handful of sites.
        static void Link(Force f)
        {
            var root=f.Sites[0].Lost ? null : f.Sites[0];
            foreach (var n in f.Sites)
            {
                n.Parent=null;
                if (root==null || n==root || !n.Node || n.Lost) continue;
                // Every FOB has its own road from the main yard; depots and
                // outposts draw from the nearest FOB on the way.
                if (n.Type==Works.ForwardBase) { n.Parent=root; continue; }
                float home=(n.Position-root.Position).sqrMagnitude;
                Site best=root;
                float distance=home;
                foreach (var m in f.Sites)
                {
                    if (m==n || m.Lost || m.Type!=Works.ForwardBase || m==root) continue;
                    if ((m.Position-root.Position).sqrMagnitude>=home) continue;
                    float d=(m.Position-n.Position).sqrMagnitude;
                    if (d<distance) { distance=d; best=m; }
                }
                n.Parent=best;
            }
        }

        // A FOB keeps an eighth of its target for itself before passing stores on.
        static int Floor(Force f,Site source) => source==f.Sites[0] ? 0 : source.Goal/8;

        // Headquarters knows its own yard; every other site only by report.
        static int Known(Force f,Site site) => site==f.Sites[0] ? site.Ammo : Mathf.Max(0,site.Reported);

        Vector2 Pad(Force f,SupplyRun run,Site source)
        {
            if (source==f.Sites[0]) return run.Base;
            foreach (var entry in pads)
                if (entry.run==run && entry.source==source) return entry.pad;
            var toward=(f.Sites[0].Position-source.Position).normalized;
            var pad=Map.Routes.LoadingPad(source.Position+toward*12);
            pads.Add((run,source,pad));
            return pad;
        }

        // Only committed cargo counts. Paused shuttles keep their loads
        // aboard, so they must not prevent other deliveries.
        int Pending(Force f,Site site,SupplyRun except=null,bool unloading=false)
        {
            int load=site.RunnerCarry;
            if (!unloading && f==Company && site.Priority!=Urgency.Paused)
                foreach (var truck in blue)
                {
                    if (truck.Supply is not { Paused:false, Loading:false } line ||
                        line.Destination!=site || line.Blocked || truck.Wiped || truck.Safe) continue;
                    load+=truck.Reserve;
                }
            foreach (var other in f.Sites)
            {
                var run=other.Run;
                if (run==null || run==except || run.TurnedBack || other.Lost || run.Wrecked || run.State==Freight.Blocked || run.Idle || run.Destination!=site) continue;
                load+=run.Cargo>0 || unloading || run.Decided ? run.Cargo : f.RoadLoad;
            }
            return load;
        }

        // Reports guide dispatch. An older report cannot reserve storage
        // already used by a delivery since the last update.
        int Shortfall(Force f,Site site,SupplyRun run) =>
            site.Goal-Mathf.Max(site.Ammo,Known(f,site))-Pending(f,site,run);

        // A parked, empty truck picks its next road. Returns the reason it waits.
        void Choose(Force f,SupplyRun run)
        {
            Site best=null, own=null;
            float top=0;
            // Why it waits, as a kind and a site: the text is made only when it changes.
            int wait=0;
            Site about=null;
            foreach (var s in f.Sites) if (s.Run==run) { own=s; break; }
            foreach (var n in f.Sites)
            {
                if (!n.Node || n.Lost || n.Parent==null || n==run.Avoid && Ticks<run.AvoidUntil) continue;
                int need=Shortfall(f,n,run);
                if (need<30) continue;
                if (n.Priority==Urgency.Paused) { if (best==null) { wait=1; about=n; } continue; }
                var from=n.Parent;
                int available=(from==f.Sites[0] ? from.Ammo : Known(f,from))-Floor(f,from);
                if (available<30) { if (best==null) { wait=2; about=from; } continue; }
                float distance=Vector2.Distance(run.Position,from.Position)+Vector2.Distance(from.Position,n.Position);
                // The emptier a site is against its target, the sooner it is served:
                // a near, half-full FOB must not starve an empty outpost.
                float shortfall=Mathf.Clamp01(need/(float)Mathf.Max(1,n.Goal));
                float score=Mathf.Min(need,f.RoadLoad)*(.25f+3*shortfall*shortfall)*(n.Priority==Urgency.High ? 3 : 1)/(60+distance);
                // A FOB's own truck favours its own road.
                if (n==own) score*=1.5f;
                // A site headquarters believes empty comes first.
                if (Known(f,n)<=0) score*=2;
                if (score<=top) continue;
                top=score;
                best=n;
            }
            // One trip opens the link even if another truck stocked the base.
            // Once linked, wait at the yard until there is cargo to move.
            bool linking=best==null && !run.Linked && own!=null && own.Type==Works.ForwardBase &&
                !own.Lost && own.Parent!=null && own.Priority!=Urgency.Paused &&
                (own!=run.Avoid || Ticks>=run.AvoidUntil);
            if (linking) best=own;
            if (best==null && (run.Home-run.Base).sqrMagnitude>.01f)
            {
                // Nothing to carry: wait in the main yard, never on a forward
                // pad that may sit in a lane other vehicles need.
                run.Source=run.Destination=null;
                run.Reason="Returning to the yard";
                run.Retarget(run.Base,f.Sites[0].Position);
                return;
            }
            if (best==null)
            {
                run.Idle=true;
                if (run.Reason==null || run.WaitKind!=wait || run.WaitAbout!=about)
                {
                    run.WaitKind=wait;
                    run.WaitAbout=about;
                    run.Reason=wait==1 ? $"Waiting: road to {about.Name} paused" :
                        wait==2 ? $"Waiting: no stores at {about.Name}" : "Waiting: all sites stocked";
                }
                run.Destination=null;
                return;
            }
            run.WaitKind=-1;
            run.Source=best.Parent;
            run.Destination=best;
            run.Reason=linking ? $"Opening road to {best.Name}" :
                best.Priority==Urgency.High ? $"To {best.Name}: high priority" : $"To {best.Name}: stores low";
            Bays(f,best,run.Bays);
            run.Retarget(Pad(f,run,best.Parent),best.Position);
            if (!run.AtHome) return;
            var source=best.Parent;
            int want=Shortfall(f,best,run);
            run.Cargo=Mathf.Max(0,Mathf.Min(f.RoadLoad,Mathf.Min(source.Ammo-Floor(f,source),want)));
            source.Ammo-=run.Cargo;
            run.Decided=true;
        }

        void SupplyTrucks(Force f)
        {
            var desk=Desk(f.Side);
            if (Ticks%20==(f.Side>0 ? 5 : 15)) Link(f);
            // The tick after new works change the ground, the first route search
            // renumbers the map's areas; let the builders' tick have it alone.
            int ground=Map.Routes.RevisionOf(Travel.Wheel);
            int own=f.Side>0 ? 0 : 1;
            bool settle=ground!=wheelSeen[own] && waited[own]<10;
            waited[own]=settle ? waited[own]+1 : 0;
            if (!settle) wheelSeen[own]=ground;
            bool planned=false;
            for (int i=0;i<f.Sites.Count;i++)
            {
                var site=f.Sites[i];
                var run=site.Run;
                if (run==null || site.Lost || f.Sites[0].Lost || run.DamageTick==Ticks) continue;
                // A truck that came with works finished this tick starts on the
                // next: the builders' tick is busy enough.
                if (run.Seen<0) { run.Seen=Ticks; continue; }
                // Construction can permanently cover a pickup while the
                // truck is away. Replace the reservation, since a road to
                // the nearest free cell cannot load from the original pad.
                if (!Map.Routes.Free(run.Home,Travel.Wheel))
                {
                    var oldPad=run.Home;
                    var replacement=Map.Routes.LoadingPad(oldPad,replacing:true);
                    for (int k=0;k<pads.Count;++k)
                        if (pads[k].run==run && pads[k].pad==oldPad)
                            pads[k]=(run,pads[k].source,replacement);
                    run.ReplacePad(replacement);
                }
                var old=run.State;
                if (run.AtHome && (run.TurnedBack || run.Cargo>0 && !run.Decided))
                {
                    // Back at the pickup with the load it could not deliver.
                    if (run.Source!=null && !run.Source.Lost && run.Source.Side==f.Side)
                    {
                        run.Source.Ammo+=run.Cargo;
                        ReportStock(f,run.Source);
                    }
                    run.Cargo=0;
                    if (run.TurnedBack)
                    {
                        run.TurnedBack=false;
                        run.Avoid=run.Destination;
                        run.AvoidUntil=Ticks+1200;
                        if (run.Destination!=null) desk.LogAt(Ticks,$"Road to {run.Destination.Name} blocked / truck turned back",true);
                    }
                    run.Destination=null;
                    run.Decided=false;
                    old=run.State;
                }
                if (old==Freight.Loading && run.Cargo==0 && !run.Decided && run.AtHome &&
                    (!run.Idle || (Ticks+i)%10==0)) Choose(f,run);
                run.MayPlan=!settle && !planned;
                run.Planned=false;
                int shipment=run.Tick(Map);
                planned|=run.Planned;
                if (run.State!=Freight.Loading) run.Decided=false;
                if (old==Freight.Wrecked && !run.Wrecked)
                    desk.LogAt(Ticks,site.Name+" / replacement truck loading");
                if (shipment>0)
                {
                    var target=run.Destination;
                    if (target!=null && !target.Lost && target.Side==f.Side)
                    {
                        // A runner or another truck can arrive first. Excess
                        // cargo stays aboard until the actual return to source.
                        int room=Mathf.Max(0,target.Goal-target.Ammo-target.RunnerCarry);
                        int cargo=Mathf.Min(room,run.Cargo);
                        run.Cargo-=cargo;
                        shipment=target.Type==Works.ForwardBase ? shipment*cargo/Load : 0;
                        shipment+=Mathf.RoundToInt(shipment*f.Bonus(Tech.Contracts)/100f);
                        f.Supplies+=shipment;
                        target.Ammo+=cargo;
                        // The driver's word reaches headquarters by radio.
                        ReportStock(f,target);
                        if (shipment>0 || cargo>0)
                            desk.LogAt(Ticks,target.Name+(shipment>0?$"  +{shipment} supplies":"")+$"  +{cargo} stores");
                    }
                    run.Reason=target!=null ? $"Returning from {target.Name}" : "Returning";
                    run.Destination=null;
                }
                if (run.State==Freight.Blocked && old!=Freight.Blocked)
                    desk.LogAt(Ticks,(run.Destination?.Name ?? site.Name)+" road interrupted",true);
            }
            for (int k=stockReports.Count-1;k>=0;--k)
            {
                var r=stockReports[k];
                if (r.due>Ticks || Of(r.site.Side)!=f) continue;
                Heard(r.site,r.stock,r.at);
                stockReports.RemoveAt(k);
            }
            if (Ticks%20==(f.Side>0 ? 7 : 17)) { Outposts(f); LooseCarry(f,desk); }
        }

        int StockDelay(Force f,Site site,int minimum)
        {
            int delay=minimum+Mathf.RoundToInt(48*Mathf.Min(1,Vector2.Distance(site.Position,f.Yard)/191));
            return f.Learned(Tech.Couriers) ? delay/2 : delay;
        }

        static void Heard(Site site,int stock,int at)
        {
            if (at<site.ReportedAt) return;
            site.Reported=stock;
            site.ReportedAt=at;
        }

        bool RadioUp(Force f,Site post)
        {
            if (Ticks<post.JamUntil) return false;
            int reach=RadioReach+f.Bonus(Tech.Signals);
            foreach (var s in f.Sites)
                if (s!=post && !s.Lost && s.Type is Works.ForwardBase or Works.Relay &&
                    (s.Position-post.Position).sqrMagnitude<reach*reach) return true;
            return false;
        }

        // Cut an outpost's radio for a while: jamming, or the mast hit.
        internal void Jam(Site post,int seconds) => post.JamUntil=Mathf.Max(post.JamUntil,Ticks+seconds*20);
        public bool RadioCut(Site post) => post.Type==Works.Outpost && !RadioUp(Of(post.Side),post);

        public static readonly Role[] WatchRoles =
            { Role.Line, Role.Guard, Role.Mortar, Role.Medic, Role.Sniper, Role.AntiArmor, Role.Engineer };

        // Research and the physical seats must fit the whole plan. Temporary
        // shortages (including unit slots) are handled when the FOB dispatches.
        public string WatchError(PostRoster watch)
        {
            if (Winner!=0) return "Battle over";
            int supported=0;
            foreach (var role in WatchRoles)
            {
                if (!watch.Has(role)) continue;
                if (Company.ResearchError(role) is string reason) return reason;
                ++supported;
            }
            if (supported!=watch.Slots) return "Choose an outpost team";
            return watch.Seats>PostRoster.Capacity ? $"Needs {watch.Seats} seats / {PostRoster.Capacity} available" : null;
        }

        public string SetWatch(Assignment job,PostRoster watch)
        {
            if (job==null || job.Type!=Works.Outpost || job.Side!=Company.Side || !Company.Works.Contains(job))
                return "Outpost plan unavailable";
            if (WatchError(watch) is string reason) return reason;
            job.Watch=watch;
            return null;
        }

        public static string WatchSummary(PostRoster watch)
        {
            if (watch.Slots==0) return "No automatic teams";
            if (watch.Slots==1)
                foreach (var role in WatchRoles)
                    if (watch.Has(role)) return Profile.Roster[(int)role].Name+" requested";
            return $"{watch.Slots} teams requested";
        }

        void InitializeWatch(Assignment job,Site post)
        {
            if (post.Side!=Company.Side) return;
            var crew=CrewOf(post.Host);
            int due=Ticks+5*Production.TicksPerSecond;
            foreach (var role in WatchRoles)
                if (job.Watch.Has(role)) crew.Watch.Add(new PostRequest(role,due));
        }

        // A standing request can be satisfied by a manual assignment, but
        // only the team bought for this request belongs to the watch.
        internal sealed class PostRequest
        {
            internal readonly Role Role;
            internal int Due, Serial;
            internal bool Cancelled;
            internal string Waiting;
            internal Section Team;

            internal PostRequest(Role role,int due) { Role=role; Due=due; }
        }

        static PostRequest RequestFor(Crew crew,Role role)
        {
            foreach (var request in crew.Watch)
                if (request.Role==role) return request;
            return null;
        }

        static bool AvailablePost(Force f,Site post) =>
            post is { Type: Works.Outpost, Lost: false, Host: { Collapsed: false } }
            && post.Side==f.Side && post.Host.Service==post && f.Sites.Contains(post);

        public bool PostRequested(Site post,Role role) =>
            AvailablePost(Company,post) && RequestFor(CrewOf(post.Host),role)!=null;

        public string SetPostRequest(Site post,Role role,bool on)
        {
            if (Winner!=0) return "Battle over";
            if (!AvailablePost(Company,post)) return "Outpost unavailable";
            var crew=CrewOf(post.Host);
            var request=RequestFor(crew,role);
            if (on)
            {
                if (!Profile.Roster[(int)role].Human) return "Only infantry can hold an outpost";
                if (Company.ResearchError(role) is string reason) return reason;
                if (request==null) crew.Watch.Add(request=new PostRequest(role,Ticks));
                crew.Auto=true;
                request.Due=Ticks;
                Provision(post,request);
            }
            else if (request!=null)
            {
                crew.Watch.Remove(request);
                for (int i=Company.Queue.Count-1;i>=0;--i)
                    if (Company.Queue[i].Request==request) Refund(Company,i);
                Recall(post,request);
            }
            return null;
        }

        void Recall(Site post,PostRequest request)
        {
            var team=request.Team;
            if (team==null || team.Wiped) return;
            if (team.ExitPost==post) { team.ExitPost=null; return; }
            var g=Groups[team.Id];
            if (g.Issued!=request.Serial || g.Target!=post.Host.Id || !CanOrder(g)) return;
            var home=post.Parent;
            if (home!=null && !home.Lost &&
                Map.Routes.Nearest(home.Position+(post.Position-home.Position).normalized*(home.Plan.Yard+3),
                    Travel.Foot,out var door,8) && Move(g,door)) return;
            Move(g,post.Host.Door);
        }

        static bool BoundFor(Section team,Group report,Site post) => !team.Wiped && !report.Safe &&
            (team.ExitPost==post || report.Target==post.Host.Id || report.Garrison==post.Host.Id);

        // Show the actual team, including a player assignment that satisfies
        // a request. Prefer the team already there if another is on the way.
        public Group PostGroup(Site post,Role role)
        {
            if (!AvailablePost(Company,post)) return null;
            Group found=null;
            foreach (var team in blue)
            {
                if (team.Role!=role) continue;
                var g=Groups[team.Id];
                if (!BoundFor(team,g,post)) continue;
                if (g.Garrison==post.Host.Id && g.Held>0 && g.Target==post.Host.Id) return g;
                if (found==null || g.Target==post.Host.Id || team.ExitPost==post) found=g;
            }
            return found;
        }

        Production PostPurchase(Site post,Role role,PostRequest skip=null)
        {
            foreach (var item in Company.Queue)
                if (item.Outpost==post && item.Role==role && (skip==null || item.Request!=skip))
                    return item;
            return null;
        }

        // Countdown to dispatch at this FOB, then an approximate walk from
        // the last radio fix. Other FOBs work in parallel. A blocked gate
        // makes the times of every following purchase unknowable.
        public int PostEta(Site post,Role role)
        {
            if (!AvailablePost(Company,post)) return -1;
            var g=PostGroup(post,role);
            if (g!=null)
            {
                if (g.Garrison==post.Host.Id && g.Held>0) return g.Target==post.Host.Id ? 0 : -1;
                if (g.ReportedAt<0 || !g.Ready) return -1;
                return Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(g.Position,post.Host.Door)/g.Stats.Speed));
            }
            return DispatchEta(PostPurchase(post,role));
        }

        int DispatchEta(Production order)
        {
            if (order==null || order.Source.Lost) return -1;
            int ticks=0;
            foreach (var item in Company.Queue)
            {
                if (item.Source!=order.Source) continue;
                if (item.BlockedSince>=0) return -1;
                ticks+=item.Left;
                if (item==order) return Mathf.Max(1,(ticks+Production.TicksPerSecond-1)/Production.TicksPerSecond);
            }
            return -1;
        }

        string PostAssignment(Site post,Role role,PostRequest skip=null)
        {
            var g=PostGroup(post,role);
            if (g!=null)
            {
                if (g.Garrison==post.Host.Id && g.Held>0) return g.Target==post.Host.Id ? "On duty" : "Leaving";
                return "En route";
            }
            var item=PostPurchase(post,role,skip);
            if (item==null) return null;
            if (item.Source.Lost) return "FOB unavailable";
            if (DispatchEta(item)<0) return "FOB exit blocked";
            if (item.Request?.Team?.Wiped==true) return item.Waiting ? "Replacement queued" : "Replacing";
            return item.Waiting ? "Queued" : "Preparing";
        }

        public string PostStatus(Site post,Role role)
        {
            if (!AvailablePost(Company,post)) return "Outpost unavailable";
            if (PostAssignment(post,role) is string assignment) return assignment;
            var crew=CrewOf(post.Host);
            var request=RequestFor(crew,role);
            return request==null ? null : !crew.Auto ? "Auto-crew off" : request.Waiting ?? "Requested";
        }

        void Provision(Site post,PostRequest request)
        {
            if (Ticks<request.Due) return;
            // A player may send a team after the automatic purchase. Release
            // that purchase while it's still queued and can be refunded.
            bool covered=PostAssignment(post,request.Role,request)!=null;
            for (int i=0;i<Company.Queue.Count;++i)
                if (Company.Queue[i].Request==request)
                {
                    if (covered) Refund(Company,i);
                    return;
                }
            if (covered) return;
            // A declined hold (e.g. a temporarily blocked entrance) releases
            // the reservation. Retry with the same team unless the player
            // gave it another order. A failed walk must not buy a second unit.
            var team=request.Team;
            if (team!=null && !team.Wiped)
            {
                if (team.Safe || request.Serial==0 || Groups[team.Id].Issued!=request.Serial) return;
                request.Waiting=PostError(Company,request.Role,post);
                if (request.Waiting!=null) return;
                request.Waiting="Cannot reach outpost";
                request.Due=Ticks+5*Production.TicksPerSecond;
                if (!CanOrder(Groups[team.Id])) return;
                HoldPosition(team,post.Host);
                request.Serial=Groups[team.Id].Issued;
                return;
            }
            request.Waiting=OrderUnit(Company,request.Role,post:post,request:request);
        }

        // A request reserves seats as well as a unit slot. Keep the reservation
        // through the walk from the edge, then let the garrison order own it.
        internal int PostVacancies(Force f,Site post)
        {
            int places=post.Host.Capacity;
            foreach (var item in f.Queue)
                if (item.Outpost==post) places-=Profile.Roster[(int)item.Role].Members;
            var reports=Desk(f.Side).Units;
            foreach (var team in Teams(f.Side))
            {
                var report=reports[team.Id];
                if (BoundFor(team,report,post))
                    places-=Mathf.Max(report.Present,report.Held);
            }
            return Mathf.Max(0,places);
        }

        internal string PostError(Force f,Role role,Site post)
        {
            if (!AvailablePost(f,post)) return "Outpost unavailable";
            if (post.Parent==null || post.Parent.Lost) return "No supply FOB";
            var profile=Profile.Roster[(int)role];
            if (!profile.Human) return "Only infantry can hold an outpost";
            return profile.Members>PostVacancies(f,post) ? $"Needs {profile.Members} free seats" : null;
        }

        // Posting a unit: a hold order to the outpost; on arrival its people take
        // up duties in turn. Any later order releases them.
        internal void Post(Section team,Structure building,int serial)
        {
            var site=building.Service;
            if (site==null || site.Type!=Works.Outpost || site.Side!=team.Side || site.Lost) return;
            // The first hold is issued at the end of the production walk.
            // Work from the ring retains that assignment. A later player
            // move or hold supersedes it, even if it targets this ring.
            if (team.Side>0 && (serial==1 || serial==team.MissionOrder) &&
                RequestFor(CrewOf(building),team.Role) is PostRequest request && request.Team==team)
                request.Serial=serial;
            postings.RemoveAll(p => p.Team==team);
            postings.Add(new Posting { Team=team, Post=site, Serial=serial });
        }

        public int Posted(Site post,PostDuty duty)
        {
            int n=0;
            foreach (var p in people)
                if (p.PostedAt==post && p.Posting==duty && p.Health!=Condition.Dead) ++n;
            return n;
        }

        static readonly PostDuty[] heavy = { PostDuty.Gunner, PostDuty.Soldier, PostDuty.Runner, PostDuty.Observer };
        static readonly PostDuty[] eyes = { PostDuty.Observer, PostDuty.Runner, PostDuty.Soldier, PostDuty.Gunner };

        void Outposts(Force f)
        {
            var desk=Desk(f.Side);
            for (int k=postings.Count-1;k>=0;--k)
            {
                var posting=postings[k];
                var team=posting.Team;
                if (Of(team.Side)!=f) continue;
                if (team.Wiped || team.LastOrder>posting.Serial || posting.Post.Lost ||
                    team.LastOrder==posting.Serial && team.Garrison!=posting.Post.Host)
                {
                    foreach (var p in team.People)
                        if (p.PostedAt==posting.Post)
                        {
                            p.Posting=PostDuty.None; p.PostedAt=null; p.Errand=0; p.Hauls=false; p.ErrandTo=null;
                            if (p.Carry>0) Stranded(f,p,posting.Post,team.LastOrder==posting.Serial);
                        }
                    postings.RemoveAt(k);
                    continue;
                }
                if (team.LastOrder<posting.Serial) continue;
                var order=team.Role is Role.Guard or Role.AntiArmor ? heavy : eyes;
                foreach (var p in team.People)
                {
                    if (p.PostedAt==posting.Post || p.Health==Condition.Dead) continue;
                    p.PostedAt=posting.Post;
                    p.Posting=PostDuty.Soldier;
                    foreach (var duty in order)
                        if (Posted(posting.Post,duty)<Capacity(duty)) { p.Posting=duty; break; }
                    team.Response=$"Posted at {posting.Post.Name}";
                }
            }
            foreach (var post in f.Sites)
            {
                // FOBs and depots radio their stock every half minute.
                if (post.Type is Works.ForwardBase or Works.Depot && post!=f.Sites[0] && !post.Lost && Ticks>=post.NextReport)
                {
                    post.NextReport=Ticks+600/Mathf.Max(1,f.Bonus(Tech.Ledgers));
                    ReportStock(f,post);
                }
                if (post.Type!=Works.Outpost || post.Lost) continue;
                if (f==Company && post.Host?.Service==post && !post.Host.Collapsed)
                {
                    var crew=CrewOf(post.Host);
                    for (int i=0;i<crew.Watch.Count;)
                    {
                        var request=crew.Watch[i];
                        // A new destination releases the paid request, even
                        // during walk-in. Loss alone calls for a replacement.
                        if (request.Team is Section team && !team.Wiped && Groups[team.Id].Issued!=request.Serial &&
                            Groups[team.Id].Issued!=team.MissionOrder)
                        {
                            crew.Watch.RemoveAt(i);
                            continue;
                        }
                        if (crew.Auto) Provision(post,request);
                        ++i;
                    }
                }
                int manned=0;
                Person runner=null, spare=null;
                haulers.Clear();
                foreach (var p in people)
                {
                    if (p.PostedAt!=post) continue;
                    if (p.Health==Condition.Dead)
                    {
                        if (p.Carry>0) LoseCarry(p,desk,post.Name);
                        p.Hauls=false;
                        continue;
                    }
                    if (!p.Mobile) continue;
                    ++manned;
                    if (p.Posting==PostDuty.Runner && (runner==null || p.Errand>0)) runner=p;
                    if (p.Errand>0) Errand(f,p,desk);
                    else if (p.Carry>0 && p.Inside && p.Building==post.Host) HandIn(p,post);
                    if (p.Hauls) haulers.Add(p);
                    else if (p.Health==Condition.Fit && p.Errand==0 &&
                        (spare==null || RunnerRank(p.Posting)<RunnerRank(spare.Posting))) spare=p;
                }
                if (post.Runners>0 || haulers.Count>0 || post.RunnerNote!=null) SupplyRunners(f,post,spare);
                // Rations and medical stores: one a quarter-minute for every three posted.
                if (Ticks%300<20 && manned>0) post.Ammo=Mathf.Max(0,post.Ammo-(manned+2)/3);
                if (manned==0 || Ticks<post.NextReport) continue;
                post.NextReport=Ticks+600/Mathf.Max(1,f.Bonus(Tech.Survey));
                if (RadioUp(f,post))
                {
                    ReportStock(f,post,4);
                }
                else if (runner!=null && runner.Errand==0 && runner.Carry==0 && post.Parent!=null)
                {
                    runner.Errand=1;
                    runner.ErrandTo=null;
                    runner.ErrandStock=post.Ammo;
                    runner.ErrandAt=Ticks;
                    runner.ErrandOrder=runner.LastOrder;
                    runner.Team.Response=$"Runner to {post.Parent.Name}";
                }
            }
        }

        // A runner walks the report to the parent site and back. Shot or
        // stopped on the way, the report never arrives. A supply runner makes
        // the same walk to a stocked site and carries a load home.
        void Errand(Force f,Person p,CommandPost desk)
        {
            var post=p.PostedAt;
            bool haul=p.ErrandTo!=null;
            var to=p.ErrandTo ?? post.Parent;
            if (to==null || p.LastOrder!=p.ErrandOrder) { p.Errand=0; p.ErrandTo=null; return; }
            switch (p.Errand)
            {
                case 1:
                    if (p.Inside) { p.LeaveRoom(Map); return; }
                    if (!Map.Routes.Nearest(to.Position+(post.Position-to.Position).normalized*(to.Plan.Yard+3),Travel.Foot,out var door,8) ||
                        !p.Accept(Map,door,p.LastOrder))
                    {
                        if (haul) TurnBack(p,post,RunnerState.Blocked,to);
                        else p.Errand=0;
                        return;
                    }
                    p.Errand=2;
                    return;
                case 2:
                    if (haul && (to.Lost || to.Capture>0 || to.Side!=f.Side)) { TurnBack(p,post,RunnerState.Lost,to); return; }
                    if (Ticks-p.ErrandAt>3600)
                    {
                        if (haul) TurnBack(p,post,RunnerState.Blocked,to);
                        else p.Errand=0;
                        return;
                    }
                    if ((p.Position-to.Position).sqrMagnitude>(to.Plan.Yard+6)*(to.Plan.Yard+6)) return;
                    Heard(post,p.ErrandStock,p.ErrandAt);
                    if (haul)
                    {
                        // Only what is on the shelf, above the site's own reserve,
                        // and no more than the outpost still has room for.
                        int room=post.Goal-post.Ammo-Pending(f,post);
                        int take=Mathf.Max(0,Mathf.Min(RunnerLoad,Mathf.Min(to.Ammo-Floor(f,to),room)));
                        to.Ammo-=take;
                        p.Carry=take;
                        post.RunnerCarry+=take;
                        if (take==0 && room>0) { post.RunnerWait=RunnerState.Empty; post.RunnerAbout=to; }
                    }
                    else desk.LogAt(Ticks,$"Runner from {post.Name} / stores {p.ErrandStock}, {CommandPost.Age(Ticks-p.ErrandAt)} old");
                    p.Errand=3;
                    if (post.Host!=null) p.Hold(Map,post.Host,p.LastOrder);
                    return;
                default:
                    if (p.Inside && p.Building==post.Host)
                    {
                        HandIn(p,post);
                        p.Errand=0;
                        p.ErrandTo=null;
                    }
                    else if (p.Building==null)
                    {
                        // The way in was refused. A supply runner keeps
                        // trying; the report runner's trip simply ends.
                        if (!haul || post.Host==null) { p.Errand=0; p.ErrandTo=null; }
                        else if (!p.Hold(Map,post.Host,p.LastOrder)) { post.RunnerWait=RunnerState.LockedOut; post.RunnerAbout=null; }
                    }
                    return;
            }
        }

        readonly List<Person> haulers = new(8);

        static int RunnerRank(PostDuty duty) => duty switch
        {
            PostDuty.Runner => 0, PostDuty.Soldier => 1, PostDuty.Observer => 2, _ => 3
        };

        void TurnBack(Person p,Site post,RunnerState why,Site about)
        {
            post.RunnerWait=why;
            post.RunnerAbout=about;
            post.RunnerHold=Ticks+30*Production.TicksPerSecond;
            p.Errand=3;
            if (post.Host!=null) p.Hold(Map,post.Host,p.LastOrder);
        }

        static void HandIn(Person p,Site post)
        {
            post.Ammo+=p.Carry;
            post.RunnerStores+=p.Carry;
            p.Carry=0;
            if (post.RunnerWait==RunnerState.LockedOut) post.RunnerWait=RunnerState.Ready;
        }

        void LoseCarry(Person p,CommandPost desk,string from)
        {
            desk.LogAt(Ticks,$"Runner from {from} down / {p.Carry} stores lost",true);
            p.Carry=0;
        }

        // Released with a load in hand (the outpost fell, or the team was
        // ordered elsewhere). An order is obeyed first; with none, the load
        // goes back to the nearest friendly site. Nothing is credited until
        // the person is actually there.
        void Stranded(Force f,Person p,Site post,bool free)
        {
            if (!free || !p.Mobile) return;
            Site best=null;
            float near=float.PositiveInfinity;
            foreach (var s in f.Sites)
            {
                if (s==post || s.Lost || s.Capture>0 || !s.Node) continue;
                float d=(s.Position-p.Position).sqrMagnitude;
                if (d<near) { near=d; best=s; }
            }
            if (best==null || p.Inside) return;
            if (Map.Routes.Nearest(best.Position+(p.Position-best.Position).normalized*(best.Plan.Yard+3),Travel.Foot,out var door,8))
                p.Accept(Map,door,p.LastOrder);
        }

        // Loads carried by people no longer posted: handed in at any friendly
        // site they reach, lost if they die with it.
        void LooseCarry(Force f,CommandPost desk)
        {
            foreach (var p in people)
            {
                if (p.Carry==0 || p.PostedAt!=null || Of(p.Team.Side)!=f) continue;
                if (p.Health==Condition.Dead) { LoseCarry(p,desk,p.Team.Call); continue; }
                foreach (var s in f.Sites)
                {
                    if (s.Lost || !s.Node || (s.Position-p.Position).sqrMagnitude>(s.Plan.Yard+6)*(s.Plan.Yard+6)) continue;
                    s.Ammo+=p.Carry;
                    desk.LogAt(Ticks,$"{s.Name} / {p.Carry} stores handed in by {p.Team.Call}");
                    p.Carry=0;
                    break;
                }
            }
        }

        // The nearest friendly FOB or depot headquarters believes has stores
        // to spare. Runners never draw from a site under capture.
        Site RunnerSource(Force f,Site post)
        {
            Site best=null;
            float near=RunnerReach*RunnerReach;
            foreach (var s in f.Sites)
            {
                if (s==post || s.Lost || s.Capture>0 || s.Type is not (Works.ForwardBase or Works.Depot) && s!=f.Sites[0]) continue;
                if (Known(f,s)-Floor(f,s)<=0 || s.Ammo-Floor(f,s)<=0) continue;
                float d=(s.Position-post.Position).sqrMagnitude;
                if (d<near) { near=d; best=s; }
            }
            return best;
        }

        // Keep the player's count of runners filled from the people posted
        // here, and send each one at the ring for a load while there is room
        // for it and a stocked site to draw from.
        void SupplyRunners(Force f,Site post,Person spare)
        {
            if (haulers.Count<post.Runners && spare!=null) { spare.Hauls=true; haulers.Add(spare); }
            while (haulers.Count>post.Runners)
            {
                // Whoever is out finishes the trip; the flag only starts new ones.
                int drop=haulers.Count-1;
                for (int i=0;i<haulers.Count;++i) if (haulers[i].Errand==0) drop=i;
                haulers[drop].Hauls=false;
                haulers.RemoveAt(drop);
            }
            int away=0, carry=0;
            Site going=null;
            foreach (var p in people)
            {
                if (p.PostedAt!=post || p.Health==Condition.Dead) continue;
                carry+=p.Carry;
                if (p.ErrandTo!=null && p.Errand>0) { ++away; going=p.ErrandTo; }
            }
            post.RunnerCarry=carry;
            int expected=Pending(f,post);
            foreach (var p in haulers) if (p.Errand is 1 or 2) expected+=RunnerLoad;
            Site source=null;
            bool looked=false;
            foreach (var p in haulers)
            {
                if (p.Errand>0 || !p.Mobile || p.Health!=Condition.Fit) continue;
                if (p.Carry>0)
                {
                    // An interrupted return: finish it under the current order.
                    p.Errand=3;
                    p.ErrandTo??=post.Parent ?? post;
                    p.ErrandOrder=p.LastOrder;
                    if (post.Host!=null && !(p.Inside && p.Building==post.Host)) p.Hold(Map,post.Host,p.LastOrder);
                    ++away;
                    continue;
                }
                if (!p.AtPost || p.Building!=post.Host) continue;
                if (post.Capture>0) { post.RunnerWait=RunnerState.Contested; post.RunnerAbout=null; continue; }
                if (post.Goal-post.Ammo-expected<=0)
                {
                    post.RunnerWait=post.Ammo>=post.Goal ? RunnerState.Full : RunnerState.Inbound;
                    post.RunnerAbout=null;
                    continue;
                }
                if (Ticks<post.RunnerHold) continue;
                if (!looked) { source=RunnerSource(f,post); looked=true; }
                if (source==null) { post.RunnerWait=RunnerState.Empty; post.RunnerAbout=null; continue; }
                p.Errand=1;
                p.ErrandTo=source;
                p.ErrandStock=post.Ammo;
                p.ErrandAt=Ticks;
                p.ErrandOrder=p.LastOrder;
                p.Team.Response=$"Runner to {source.Name}";
                post.RunnerWait=RunnerState.Ready;
                post.RunnerAbout=null;
                expected+=RunnerLoad;
                ++away;
                going=source;
            }
            // A trip that failed keeps its reason until the next one starts.
            bool failed=post.RunnerWait is RunnerState.Empty or RunnerState.Blocked or RunnerState.Lost or RunnerState.LockedOut;
            var wait=post.Runners==0 && away==0 ? RunnerState.Ready :
                haulers.Count==0 && away==0 ? RunnerState.Unassigned :
                away>0 && !failed ? RunnerState.Traveling : post.RunnerWait;
            var about=wait==RunnerState.Traveling ? going : post.RunnerAbout;
            var key=(wait,about,away,carry,haulers.Count);
            post.RunnersPosted=haulers.Count;
            post.RunnersOut=away;
            post.RunnerSource=going;
            if (key==post.RunnerKey) return;
            post.RunnerKey=key;
            post.RunnerNote=wait switch
            {
                RunnerState.Ready => post.Runners==0 ? null : "Ready at the ring",
                RunnerState.Unassigned => "No one posted to carry stores",
                RunnerState.Full => "Stores full",
                RunnerState.Inbound => "Stores inbound",
                RunnerState.Empty => about!=null ? $"No stores at {about.Name}" : "No stocked base or depot in reach",
                RunnerState.Blocked => $"No route to {about.Name} / turned back",
                RunnerState.Contested => "Waiting: outpost under attack",
                RunnerState.Lost => $"{about.Name} lost / turned back",
                RunnerState.LockedOut => "Cannot re-enter the ring",
                _ => carry>0 ? $"{away} out / carrying {carry} stores" : $"{away} out / to {about?.Name ?? post.Name}"
            };
        }

        // Explicit assignment: how many of the people posted at this outpost
        // carry stores on foot. Only people already there; nobody is bought.
        public string SetRunners(Site post,int count)
        {
            if (Winner!=0) return "Battle over";
            if (!AvailablePost(Company,post)) return "Outpost unavailable";
            count=Mathf.Max(0,count);
            if (count>post.Runners)
            {
                int fit=0;
                foreach (var p in people)
                    if (p.PostedAt==post && p.Mobile && p.Health==Condition.Fit) ++fit;
                if (fit==0) return "No one posted here to carry stores";
                if (count>fit) return fit==1 ? "Only 1 person posted here" : $"Only {fit} people posted here";
            }
            post.Runners=count;
            return null;
        }

        // What the outpost's runners are doing, in the words the panels show.
        // Null when none are assigned. Counts are on the site: Runners (asked
        // for), RunnersPosted, RunnersOut, RunnerCarry, RunnerStores, RunnerSource.
        public string RunnerStatus(Site post) =>
            post==null || post.Lost ? null : post.Runners>0 && post.RunnerNote==null ? "Assigning" : post.RunnerNote;
    }
}
