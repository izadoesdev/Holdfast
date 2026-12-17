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
        public int Cost(Force force)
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

        internal void EndErrand()
        {
            Errand=RunnerLeg.None;
            ErrandTo=null;
            ErrandProblem=null;
        }
        internal bool Gunner => MemberRole!=Role.AntiArmor &&
            (Posting==PostDuty.Gunner && AtPost && PostedAt!=null && !PostedAt.Lost || OnGun);
        internal bool Spotter => Posting==PostDuty.Observer && AtPost && PostedAt!=null && !PostedAt.Lost;
    }

    // The supply network runs itself. Every FOB, depot and outpost draws from
    // a parent: the main FOB, or a FOB nearer to it. Trucks pick the road whose
    // site is shortest of stores by what headquarters has heard, weighted by
    // distance. A paused road gets no trucks. Sites report their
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

        // Only forward pickups use this list. There are a handful per battle;
        // avoid first-use tuple hashing on the tick that plans the first trip.
        readonly List<(SupplyRun run,Site source,Vector2 pad)> pads = new(8);
        readonly List<(int due,Site site,int stock,int at)> stockReports = new();
        int nextStockReport=int.MaxValue;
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
            var f=new Force(1,Company.Yard,"Warm",0,size:Map.Size);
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
            if (site==null || !site.Node || !PlayerSide(site.Side)) return;
            if (site.Priority==priority) return;
            site.Priority=priority;
            // A truck loading at its source can still take the new priority.
            // Dispatch returns its reserved cargo there before choosing again.
            // Keep the loading clock and leave trips on the road alone.
            foreach (var node in Of(site.Side).Sites)
                if (node.Run is { AtHome:true } run) run.Decided=false;
            Desk(site.Side).LogAt(Ticks,$"Supply road to {site.Name} {(priority==Urgency.Paused ? "paused" : "resumed")}");
        }

        public void CyclePriority(int index,int side=1)
        {
            var sites=Of(side).Sites;
            if (index<=0 || index>=sites.Count) return;
            var site=sites[index];
            SetPriority(site,site.Priority==Urgency.Normal ? Urgency.Paused : Urgency.Normal);
        }

        // Keep live FOBs in site order so equally near pickups keep the same winner.
        readonly List<(Site site,float home)> supplyBases=new(4);
        void Link(Force f)
        {
            var root=f.Sites[0].Lost ? null : f.Sites[0];
            supplyBases.Clear();
            foreach (var n in f.Sites)
            {
                n.Parent=root==null || n==root || n.Lost || !n.Node ? null : root;
                if (n.Parent!=null && n.Type==Works.ForwardBase)
                    supplyBases.Add((n,(n.Position-root.Position).sqrMagnitude));
            }
            if (supplyBases.Count==0) return;
            // Every FOB draws from the main yard. Depots and outposts can
            // draw from a nearer FOB only if it is closer to the yard.
            foreach (var n in f.Sites)
            {
                if (n.Parent==null || n.Type==Works.ForwardBase) continue;
                float home=(n.Position-root.Position).sqrMagnitude;
                float distance=home;
                foreach (var (m,fromYard) in supplyBases)
                {
                    if (fromYard>=home) continue;
                    float d=(m.Position-n.Position).sqrMagnitude;
                    if (d<distance) { distance=d; n.Parent=m; }
                }
            }
        }

        // A FOB keeps an eighth of its target for itself before passing stores on.
        static int Floor(Force f,Site source) => source==f.Sites[0] ? 0 : source.Goal/8;

        // Headquarters knows its own yard; every other site only by report.
        static int Known(Force f,Site site) => site==f.Sites[0] ? site.Ammo : Mathf.Max(0,site.Reported);

        static Vector2 ForwardPad(Force f,Site source) =>
            source.Position+(f.Sites[0].Position-source.Position).normalized*12;

        Vector2 Pad(Force f,SupplyRun run,Site source)
        {
            if (source==f.Sites[0]) return run.Base;
            foreach (var entry in pads)
                if (entry.run==run && entry.source==source) return entry.pad;
            var pad=Map.Routes.LoadingPad(ForwardPad(f,source));
            pads.Add((run,source,pad));
            return pad;
        }

        // A field truck or runner needs one total. A dispatcher compares every destination.
        readonly Dictionary<Site,int> pendingLoads=new(8);
        int Pending(Force f,Site site,bool unloading=false,SupplyLine requester=null) =>
            site.RunnerCarry+TruckLoads(f,site,unloading,requester);

        int TruckLoads(Force f,Site only=null,bool unloading=false,SupplyLine requester=null,SupplyRun except=null)
        {
            int load=0;
            if (only==null) pendingLoads.Clear();
            if (!unloading && PlayerSide(f.Side) && only?.Priority!=Urgency.Paused)
                foreach (var truck in Teams(f.Side))
                {
                    if (truck.Supply is not { Destination:Site to } line || truck.Reserve==0 ||
                        line.Blocked || truck.Wiped || truck.Safe || to.Priority==Urgency.Paused) continue;
                    // A driver tops up to a total and must never wait on itself or another driver already yielding.
                    if (requester!=null && (line==requester || line.Loading && line.Wait==SupplyWait.Inbound)) continue;
                    Count(to,truck.Reserve);
                }
            // SupplyTrucks parks every automatic road while the main yard is lost.
            if (f.Sites[0].Lost) return load;
            foreach (var other in f.Sites)
            {
                var run=other.Run;
                if (run?.Destination is not Site to || run==except || run.TurnedBack || other.Lost ||
                    run.Wrecked || run.State==Freight.Blocked || run.Idle) continue;
                // Only an empty truck heading to or waiting at a pickup can still load.
                bool pickup=run.PendingLoad || run.State==Freight.Homebound && run.Source is { Lost:false };
                Count(to,!unloading && pickup && run.Cargo==0 ? f.RoadLoad : run.Cargo);
            }
            return load;

            void Count(Site to,int cargo)
            {
                if (to==only) load+=cargo;
                else if (only==null && cargo!=0)
                {
                    pendingLoads.TryGetValue(to,out int prior);
                    pendingLoads[to]=prior+cargo;
                }
            }
        }

        Site FightingAt(CommandPost desk,Site target,Site from) => Contested(desk,target,Ticks) ? target :
            from!=null && Contested(desk,from,Ticks) ? from : null;

        // A parked, empty truck picks its next road. Returns the reason it waits.
        void Choose(Force f,SupplyRun run)
        {
            const int minimum=30;
            var desk=Desk(f.Side);
            Site best=null, opening=null;
            int want=0, openingLoad=0;
            bool counted=false;
            float top=0;
            // Why it waits, as a kind and a site: the text is made only when it changes.
            var wait=SupplyWait.None;
            Site about=null;
            foreach (var n in f.Sites)
            {
                if (!n.Node || n.Lost || n.Parent==null) continue;
                bool first=n.Run==run && !run.Linked && n.Type==Works.ForwardBase;
                // Inbound loads can only reduce the room left by reports and actual stock.
                // Only an opening trip can leave below the usual minimum.
                int known=Known(f,n);
                int need=n.Goal-Mathf.Max(n.Ammo,known);
                if (need>=minimum || first && need>0)
                {
                    // An earlier truck can reserve or return stores on this same tick.
                    if (!counted) { TruckLoads(f,except:run); counted=true; }
                    pendingLoads.TryGetValue(n,out int inbound);
                    need-=n.RunnerCarry+inbound;
                }
                if (need<minimum && !first) continue;
                if (n.Priority==Urgency.Paused)
                {
                    if (best==null && wait!=SupplyWait.Contact) { wait=SupplyWait.Paused; about=n; }
                    continue;
                }
                if (n==run.Avoid && Ticks<run.AvoidUntil)
                {
                    if (wait==SupplyWait.None) { wait=SupplyWait.RoadRetry; about=n; }
                    continue;
                }
                var from=n.Parent;
                if (FightingAt(desk,n,from) is Site unsafeSite)
                {
                    if (best==null) { wait=SupplyWait.Contact; about=unsafeSite; }
                    continue;
                }
                if (first) { opening=n; openingLoad=need; }
                if (need<minimum) continue;
                int available=(from==f.Sites[0] ? from.Ammo : Known(f,from))-Floor(f,from);
                if (available<minimum)
                {
                    if (best==null && wait!=SupplyWait.Contact) { wait=SupplyWait.NoStores; about=from; }
                    continue;
                }
                float distance=Vector2.Distance(run.Position,from.Position)+Vector2.Distance(from.Position,n.Position);
                // The emptier a site is against its target, the sooner it is served:
                // a near, half-full FOB must not starve an empty outpost.
                float shortfall=Mathf.Clamp01(need/(float)Mathf.Max(1,n.Goal));
                float score=Mathf.Min(need,f.RoadLoad)*(.25f+3*shortfall*shortfall)/(60+distance);
                // A FOB's own truck favours its own road.
                if (n.Run==run) score*=1.5f;
                // A site headquarters believes empty comes first.
                if (known<=0) score*=2;
                if (score<=top) continue;
                top=score;
                best=n;
                want=need;
            }
            // One trip opens the link even if another truck stocked the base.
            // Once linked, wait at the yard until there is cargo to move.
            bool linking=best==null && opening!=null;
            if (linking) { best=opening; want=openingLoad; }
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
                if (!run.Idle || run.WaitKind!=wait || run.WaitAbout!=about)
                {
                    run.WaitKind=wait;
                    run.WaitAbout=about;
                    run.Reason=wait switch
                    {
                        SupplyWait.Paused => $"Waiting: road to {about.Name} paused",
                        SupplyWait.NoStores => $"Waiting: low spare stock at {about.Name}",
                        SupplyWait.Contact => $"Waiting: fighting at {about.Name}",
                        SupplyWait.RoadRetry => $"Waiting to retry road to {about.Name}",
                        _ => "Waiting: no shipment due"
                    };
                }
                run.Idle=true;
                run.Destination=null;
                return;
            }
            run.Source=best.Parent;
            run.Destination=best;
            run.Reason=linking ? $"Opening road to {best.Name}" : $"To {best.Name}: stores low";
            Bays(f,best,run.Bays);
            run.Retarget(Pad(f,run,best.Parent),best.Position);
            if (!run.AtHome) return;
            var source=best.Parent;
            run.Cargo=Mathf.Max(0,Mathf.Min(f.RoadLoad,Mathf.Min(source.Ammo-Floor(f,source),want)));
            source.Ammo-=run.Cargo;
            run.Decided=true;
        }

        void SupplyTrucks(Force f)
        {
            var desk=Desk(f.Side);
            var yard=f.Sites[0];
            bool Friendly(Site site) => site!=null && !site.Lost && site.Side==f.Side;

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
                if (run==null || site.Lost || yard.Lost || run.DamageTick==Ticks) continue;
                // A truck that came with works finished this tick starts on the
                // next: the builders' tick is busy enough.
                if (run.Seen<0) { run.Seen=Ticks; continue; }
                // Construction closes a pad immediately. Give parked traffic
                // a chance to clear before moving the loading reservation.
                bool covered=!Map.Routes.Free(run.Home,Travel.Wheel);
                if (covered || run.NeedsNewPad(Map.Routes))
                {
                    var oldPad=run.Home;
                    // Reuse the original pickup area when traffic blocks a pad.
                    // When construction removes ground, search from its edge.
                    var origin=covered ? oldPad :
                        oldPad==run.Base || run.Source==null ? SupplyRun.YardPad(site.Position,f.Yard) : ForwardPad(f,run.Source);
                    var replacement=Map.Routes.LoadingPad(origin,run);
                    for (int k=0;k<pads.Count;++k)
                        if (pads[k].run==run && pads[k].pad==oldPad)
                            pads[k]=(run,pads[k].source,replacement);
                    run.ReplacePad(replacement);
                }
                var old=run.State;
                bool review=(Ticks+i)%10==0;
                // The road can close during loading, before the driver leaves.
                if (review && run.Decided && run.AtHome && run.Destination!=null &&
                    FightingAt(desk,run.Destination,run.Source)!=null) run.Decided=false;

                // A pickup can fall between parking and handing back the load.
                // With no pickup, only a truck carrying stores needs the yard.
                var pickup=run.Home==run.Base ? yard : run.Source;
                bool handoff=run.AtHome && (run.TurnedBack || run.Cargo>0 && !run.Decided);
                bool returning=old==Freight.Homebound || old==Freight.Blocked && (run.TurnedBack || run.Destination==null);
                if ((handoff || review && returning) && pickup!=yard && (pickup!=null || run.Cargo>0) &&
                    (!Friendly(pickup) || Contested(desk,pickup,Ticks)))
                {
                    run.Reason=Friendly(pickup) ? $"Turned back: fighting at {pickup.Name}" : "Returning to the yard";
                    run.Source=yard;
                    // A failed delivery still needs its road marked on return.
                    if (!run.TurnedBack) run.Destination=null;
                    run.ReplacePad(run.Base);
                }
                else if (handoff)
                {
                    if (run.Cargo>0)
                    {
                        pickup.Ammo+=run.Cargo;
                        run.Cargo=0;
                        ReportStock(f,pickup);
                    }
                    if (run.TurnedBack)
                    {
                        run.TurnedBack=false;
                        if (!run.Fighting)
                        {
                            run.Avoid=run.Destination;
                            run.AvoidUntil=Ticks+1200;
                            if (run.Destination!=null) desk.LogAt(Ticks,$"Road to {run.Destination.Name} blocked / truck turned back",true,run.Position);
                        }
                        run.Fighting=false;
                    }
                    run.Destination=null;
                    run.Decided=false;
                }
                if (run.AtHome && run.Cargo==0 && !run.Decided && (!run.Idle || review)) Choose(f,run);
                run.MayPlan=!settle && !planned;
                run.Planned=false;
                int shipment=run.Tick(Map);
                planned|=run.Planned;
                if (run.State!=Freight.Loading) run.Decided=false;
                // Recheck at the bay as well, before the first unloading tick.
                if ((review || old!=run.State) && !run.TurnedBack && run.Destination is Site to &&
                    (run.State==Freight.Outbound || run.State==Freight.Blocked && run.Loaded ||
                     run.State==Freight.Unloading && old!=Freight.Unloading) && Contested(desk,to,Ticks))
                {
                    run.TurnBack(Map.Routes,fighting:true);
                    run.Reason=$"Turned back: fighting at {to.Name}";
                    desk.LogAt(Ticks,$"Road to {to.Name}: fighting reported / truck turned back",true,run.Position);
                }
                if (old==Freight.Wrecked && !run.Wrecked)
                    desk.LogAt(Ticks,site.Name+" / replacement truck loading");
                if (shipment>0)
                {
                    var target=run.Destination;
                    if (Friendly(target))
                    {
                        // A runner or another truck can arrive first. Excess
                        // cargo stays aboard until the truck reaches a pickup.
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
                            desk.LogAt(Ticks,target.Name+(shipment>0?$"  +{shipment} supplies":"")+$"  +{cargo} stores",false,target.Position);
                    }
                    run.Reason=target!=null ? $"Returning from {target.Name}" : "Returning";
                    run.Destination=null;
                }
                if (run.State==Freight.Blocked && old!=Freight.Blocked)
                    desk.LogAt(Ticks,(run.Destination?.Name ?? site.Name)+" road interrupted",true,run.Position);
            }
            DeliverStock(f);
            if (Ticks%20==(f.Side>0 ? 7 : 17)) { Outposts(f); LooseCarry(f,desk); }
        }

        // Several trucks can change one site's stock in a tick. Read their
        // reports in filing order and leave the rest in that same order.
        void DeliverStock(Force f,Person runner=null)
        {
            if (runner==null && Ticks<nextStockReport) return;
            nextStockReport=int.MaxValue;
            int kept=0;
            for (int k=0;k<stockReports.Count;++k)
            {
                var r=stockReports[k];
                if (r.due<=Ticks && Of(r.site.Side)==f)
                {
                    Heard(r.site,r.stock,r.at);
                    continue;
                }
                // Runners leave after the trucks report. Only a runner who
                // arrives can supersede a radio report still in flight.
                if (runner!=null && r.site==runner.PostedAt && r.at==runner.ErrandAt) continue;
                // Include reports due for the other side on this same tick.
                nextStockReport=Mathf.Min(nextStockReport,r.due);
                if (kept!=k) stockReports[kept]=r;
                ++kept;
            }
            stockReports.RemoveRange(kept,stockReports.Count-kept);
            if (runner!=null) Heard(runner.PostedAt,runner.ErrandStock,runner.ErrandAt);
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
            return FieldStationAt(f,post.Position);
        }

        // Cut an outpost's radio for a while: jamming, or the mast hit.
        internal void Jam(Site post,int seconds) => post.JamUntil=Mathf.Max(post.JamUntil,Ticks+seconds*20);
        public bool RadioCut(Site post) => post.Type==Works.Outpost && !RadioUp(Of(post.Side),post);

        public static readonly Role[] WatchRoles =
            { Role.Line, Role.Guard, Role.Mortar, Role.Medic, Role.Sniper, Role.AntiArmor, Role.Engineer };

        // Research and the physical seats must fit the whole plan. Temporary
        // shortages (including unit slots) are handled when the FOB dispatches.
        public string WatchError(PostRoster watch) => WatchError(Own,watch);

        internal string WatchError(Force f,PostRoster watch)
        {
            if (Winner!=0) return "Battle over";
            int supported=0;
            foreach (var role in f.WatchRoles)
            {
                if (!watch.Has(role)) continue;
                if (f.ResearchError(role) is string reason) return reason;
                ++supported;
            }
            if (supported!=watch.Slots) return "Choose an outpost team";
            return watch.Seats>PostRoster.Capacity ? $"Needs {watch.Seats} seats / {PostRoster.Capacity} available" : null;
        }

        public string SetWatch(Assignment job,PostRoster watch)
        {
            if (job==null || job.Type!=Works.Outpost || !PlayerSide(job.Side) || !Of(job.Side).Works.Contains(job))
                return "Outpost plan unavailable";
            if (WatchError(Of(job.Side),watch) is string reason) return reason;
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

        public bool PostRequested(Site post,Role role) =>
            AvailablePost(post) && RequestFor(CrewOf(post.Host),role)!=null;

        public string SetPostRequest(Site post,Role role,bool on)
        {
            if (Winner!=0) return "Battle over";
            if (!AvailablePost(post)) return "Outpost unavailable";
            if (!Of(post.Side).IsWatchRole(role)) return "Choose an outpost team";
            var crew=CrewOf(post.Host);
            var request=RequestFor(crew,role);
            if (on)
            {
                if (Of(post.Side).ResearchError(role) is string reason) return reason;
                if (request==null) crew.Watch.Add(request=new StaffRequest(role,Ticks,crew.Watch));
                crew.Auto=true;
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
            var g=Desk(team.Side).Units[team.Id];
            if (g.Staffing!=request || g.Target!=post.Host.Id || !Orderable(g)) return;
            var home=post.Parent;
            if (home!=null && !home.Lost &&
                Map.Routes.Nearest(home.Position+(post.Position-home.Position).normalized*(home.Plan.Yard+3),
                    Travel.Foot,out var door,8) && Move(g,door)) return;
            Move(g,post.Host.Door);
        }

        static bool BoundFor(Section team,Group report,Site post) => !team.Wiped && !report.Safe &&
            (team.ExitPost==post || report.Target==post.Host.Id || report.Garrison==post.Host.Id);

        // IncomingCrew covers issued orders. A seat alone says nothing about
        // reinforcements still in production or walking out of the FOB.
        bool ReinforcementsDue(Site post)
        {
            if (PostPurchase(post)!=null) return true;
            foreach (var team in Teams(post.Side))
                if (team.ExitPost==post && CanServe(team)) return true;
            return false;
        }

        // Present reserves a place for each mobile member, including those
        // still walking in. Incapacitated occupants need their own seats.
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

        // Show the actual team, including a player assignment that satisfies
        // a request. Prefer the team already there if another is on the way.
        public Group PostGroup(Site post,Role role)
        {
            if (!AvailablePost(post)) return null;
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

        // A refused order clears the destination. The recovered team still
        // owns the retry, even if it recovers on the last tick of training.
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

        // Countdown to dispatch at this FOB, then an approximate walk from
        // the last radio fix. Other FOBs work in parallel.
        public int PostEta(Site post,Role role)
        {
            if (!AvailablePost(post)) return -1;
            var g=PostGroup(post,role);
            if (g!=null)
            {
                if (PostOccupancy(g,post).staffed) return g.Target==post.Host.Id ? 0 : -1;
                if (PostDelay(post,g)!=null) return -1;
                return Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(g.Position,post.Host.Door)/g.Stats.Speed));
            }
            return Of(post.Side).DispatchEstimate(PostPurchase(post,role)).seconds;
        }

        public string PostStatus(Site post,Role role)
        {
            if (!AvailablePost(post)) return "Outpost unavailable";
            var g=PostGroup(post,role);
            if (g!=null)
            {
                if (PostOccupancy(g,post).staffed)
                    return g.Holding ? "Holding" : g.Target==post.Host.Id ? "On duty" : "Leaving";
                return PostDelay(post,g) ?? "En route";
            }
            if (PostPurchase(post,role) is { } item)
            {
                if (Of(post.Side).DispatchEstimate(item).blocked is string reason) return reason;
                if (item.Request?.Team!=null) return item.Waiting ? "Replacement queued" : "Replacing";
                return item.Waiting ? "Queued" : "Preparing";
            }
            var crew=CrewOf(post.Host);
            var request=RequestFor(crew,role);
            if (request==null) return null;
            if (!crew.Auto) return "Requests paused";
            return request.Waiting ?? PostSourceError(post) ?? "Requested";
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
            // A declined hold (e.g. a temporarily blocked entrance) releases
            // the reservation. Retry with the same team unless the player
            // gave it another order. A failed walk must not buy a second unit.
            var team=request.Team;
            if (team is { Wiped:false } && (team.Safe || request.Assigned.Pending)) return;
            if (CanServe(team))
            {
                if (team.InboundOrder) return;
                var group=request.Assigned;
                if (!Orderable(group)) { request.Waiting=group.Activity; return; }
                request.Waiting=PostSeatError(Of(post.Side),post,group.Present);
                if (request.Waiting!=null) return;
                request.Waiting="Cannot reach outpost";
                request.Due=Ticks+5*Production.TicksPerSecond;
                HoldPosition(team,post.Host,staffing:request);
                return;
            }
            request.Waiting=OrderUnit(Of(post.Side),request.Role,post:post,request:request);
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
                    places-=PostOccupancy(report,post).seats;
            }
            return Mathf.Max(0,places);
        }

        static string PostSourceError(Site post) => post.Parent is { Lost:false } ? null : "No supply FOB";

        string PostSeatError(Force f,Site post,int members) =>
            members<=PostVacancies(f,post) ? null : members==1 ? "Needs 1 free seat" : $"Needs {members} free seats";

        internal string PostError(Force f,Role role,Site post)
        {
            if (!AvailablePost(f,post)) return "Outpost unavailable";
            if (PostSourceError(post) is string error) return error;
            var profile=Profile.Roster[(int)role];
            if (!profile.Human) return "Only infantry can hold an outpost";
            return PostSeatError(f,post,profile.Members);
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
        readonly Dictionary<Site,List<Section>> postTeams=new();

        void Outposts(Force f)
        {
            var desk=Desk(f.Side);
            // Redirecting a recovered team removes its watch before Provision
            // can release the queued relief, including orders behind other jobs.
            for (int i=f.Queue.Count-1;i>=0;--i)
                if (Force.ReliefCancelled(f.Queue[i])) Refund(f,i);

            // Headquarters reserves seats at issue. Local duties follow the
            // accepted order, so a superseded transfer never touches them.
            foreach (var roster in postTeams.Values) roster.Clear();
            foreach (var team in Teams(f.Side))
            {
                var post=team.Garrison?.Service;
                if (team.Wiped || post==null || post.Type!=Works.Outpost || post.Lost ||
                    post.Side!=f.Side || team.Accepted.Building!=team.Garrison.Id) post=null;
                if (post!=null)
                {
                    if (!postTeams.TryGetValue(post,out var roster)) postTeams.Add(post,roster=new());
                    roster.Add(team);
                }
                string posted=null;
                foreach (var p in team.People)
                {
                    if (p.PostedAt==post) continue;
                    if (p.PostedAt is Site previous)
                    {
                        p.Posting=PostDuty.None;
                        p.PostedAt=null;
                        p.EndErrand();
                        if (p.Carry>0 && previous.Lost && team.Accepted.Kind==Intent.Garrison &&
                            (team.Garrison==null || team.Garrison==previous.Host)) Stranded(f,p,previous);
                    }
                    if (post==null || p.Health==Condition.Dead) continue;
                    p.PostedAt=post;
                    p.Posting=PostDuty.Soldier;
                    var order=team.Role is Role.Guard or Role.AntiArmor ? heavy : eyes;
                    foreach (var duty in order)
                        if ((duty!=PostDuty.Gunner || p.MemberRole!=Role.AntiArmor) && Posted(post,duty)<Capacity(duty)) { p.Posting=duty; break; }
                    team.Respond(posted??=$"Posted at {post.Name}");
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
                if (post.Type!=Works.Outpost) continue;
                if (post.Lost) { post.Runners=default; continue; }
                if (PlayerSide(f.Side) && post.Host?.Service==post && !post.Host.Collapsed)
                {
                    var crew=CrewOf(post.Host);
                    if (crew.Auto)
                        foreach (var request in crew.Watch) Provision(post,request);
                }
                if (!postTeams.TryGetValue(post,out var roster) || roster.Count==0) { post.Runners=default; continue; }
                int manned=0, carry=0;
                Person runner=null, trip=null, available=null;
                // Teams and their member slots follow muster order, including replacements.
                foreach (var team in roster)
                foreach (var p in team.People)
                {
                    if (p.PostedAt!=post) continue;
                    if (p.Health==Condition.Dead)
                    {
                        if (p.Carry>0) LoseCarry(p,desk,post.Name);
                        p.EndErrand();
                        continue;
                    }
                    if (p.Mobile)
                    {
                        ++manned;
                        if (p.Posting==PostDuty.Runner && (runner==null || p.Errand!=RunnerLeg.None)) runner=p;
                        if (p.Errand!=RunnerLeg.None) Errand(f,p,desk);
                        else if (p.Carry>0 && p.Inside && p.Building==post.Host) HandIn(p,post);
                    }
                    carry+=p.Carry;
                    if (p.ErrandTo!=null) trip=p;
                    else if (p.Health==Condition.Fit && p.Inside && p.Building==post.Host && p.Errand==RunnerLeg.None &&
                        p.Carry==0 && OnPostDuty(p,post) && (available==null || RunnerRank(p.Posting)<RunnerRank(available.Posting)))
                        available=p;
                }
                post.Runners=default;
                post.Runners.carry=carry;
                // Rations and medical stores: one a quarter-minute for every three posted.
                if (Ticks%300<20 && manned>0) post.Ammo=Mathf.Max(0,post.Ammo-(manned+2)/3);
                if (manned>0 && Ticks>=post.NextReport)
                {
                    post.NextReport=Ticks+600/Mathf.Max(1,f.Bonus(Tech.Survey));
                    if (RadioUp(f,post)) ReportStock(f,post,4);
                    else if (runner!=null && runner.Errand==RunnerLeg.None && runner.Carry==0 && post.Parent!=null && OnPostDuty(runner,post))
                        StartErrand(runner,post,null);
                }
                // Reports have first call on the courier. A road pause only stops trucks.
                if (trip==null && available?.Errand==RunnerLeg.None && post.Ammo<post.Goal && AvailablePost(f,post) &&
                    post.Ammo+Pending(f,post)<post.Goal && !Contested(desk,post,Ticks) && RunnerSource(f,post) is Site source)
                {
                    trip=available;
                    StartErrand(trip,post,source);
                }
                if (trip==null) continue;
                if (trip.Errand==RunnerLeg.Returning) post.Runners.returning=1;
                else { post.Runners.fetching=1; post.Runners.source=trip.ErrandTo; }
                post.Runners.problem=trip.Mobile ? trip.ErrandProblem : "Runner needs help";
            }
        }

        // The outpost roster refreshes once a second. A newer order can revoke
        // the posting before that refresh, even while everyone is still inside.
        bool OnPostDuty(Person p,Site post) => p.PostedAt==post && p.Mobile && p.HasTeamOrder &&
            p.Team.Garrison==post.Host && p.Team.Accepted.Building==post.Host.Id &&
            !p.Team.AwaitingOrder(Desk(p.Team.Side).Units[p.Team.Id]);

        void StartErrand(Person p,Site post,Site source)
        {
            p.Errand=RunnerLeg.Leaving;
            p.ErrandTo=source;
            p.ErrandProblem=null;
            p.ErrandStock=post.Ammo;
            p.ErrandAt=Ticks;
            p.ErrandOrder=p.LastOrder;
            p.Team.Respond($"Runner to {(source ?? post.Parent).Name}");
        }

        // A runner walks the report to the parent site and back. Shot or
        // stopped on the way, the report never arrives. A supply runner makes
        // the same walk to a stocked site and carries a load home.
        void Errand(Force f,Person p,CommandPost desk)
        {
            var post=p.PostedAt;
            bool haul=p.ErrandTo!=null;
            var to=p.ErrandTo ?? post.Parent;
            if (to==null || p.LastOrder!=p.ErrandOrder) { p.EndErrand(); return; }
            if (p.Errand==RunnerLeg.Returning)
            {
                if (p.Inside && p.Building==post.Host)
                {
                    HandIn(p,post);
                    p.EndErrand();
                }
                else if (p.Building==null)
                {
                    if (haul) ReturnRunner(p);
                    else p.EndErrand();
                }
                return;
            }
            if (haul && (to.Lost || to.Side!=f.Side || FightingAt(desk,post,to)!=null))
            {
                ReturnRunner(p,Contested(desk,post,Ticks) ? "Outpost contested" : $"{to.Name} unavailable");
                return;
            }
            if (p.Errand==RunnerLeg.Leaving)
            {
                if (p.Inside) { p.LeaveRoom(Map); return; }
                if (Map.Routes.Nearest(to.Position+(post.Position-to.Position).normalized*(to.Plan.Yard+3),Travel.Foot,out var door,8) &&
                    p.Accept(Map,door,p.LastOrder)) p.Errand=RunnerLeg.Outbound;
                else if (haul) ReturnRunner(p,$"No route to {to.Name}");
                else p.EndErrand();
                return;
            }
            if (Ticks-p.ErrandAt>3600)
            {
                if (haul) ReturnRunner(p,$"No route to {to.Name}");
                else p.EndErrand();
                return;
            }
            if ((p.Position-to.Position).sqrMagnitude>(to.Plan.Yard+6)*(to.Plan.Yard+6)) return;
            DeliverStock(f,p);
            if (!haul)
            {
                desk.LogAt(Ticks,$"Runner from {post.Name} / stores {p.ErrandStock}",false,post.Position,p.ErrandAt);
                ReturnRunner(p);
                return;
            }
            // Recheck the shelf and any incoming trucks at pickup.
            int room=post.Goal-post.Ammo-Pending(f,post);
            int take=Mathf.Max(0,Mathf.Min(RunnerLoad,Mathf.Min(to.Ammo-Floor(f,to),room)));
            to.Ammo-=take;
            p.Carry=take;
            ReturnRunner(p,take>0 ? null : room<=0 ? "No more supplies needed" : $"{to.Name} has no spare supplies");
        }

        void ReturnRunner(Person p,string reason=null)
        {
            p.Errand=RunnerLeg.Returning;
            p.ErrandProblem=p.Hold(Map,p.PostedAt.Host,p.LastOrder) ? reason : "Entrance blocked";
        }

        static void HandIn(Person p,Site post)
        {
            post.Ammo+=p.Carry;
            post.RunnerStores+=p.Carry;
            p.Carry=0;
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
        void Stranded(Force f,Person p,Site post)
        {
            if (!p.Mobile) return;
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
                    if (s.Lost || s.Capture>0 || !s.Node || (s.Position-p.Position).sqrMagnitude>(s.Plan.Yard+6)*(s.Plan.Yard+6)) continue;
                    s.Ammo+=p.Carry;
                    desk.LogAt(Ticks,$"{s.Name} / {p.Carry} stores handed in by {p.Team.Call}");
                    p.Carry=0;
                    break;
                }
            }
        }

        // The nearest quiet FOB or depot with spare stores.
        Site RunnerSource(Force f,Site post)
        {
            Site best=null;
            float near=RunnerReach*RunnerReach;
            foreach (var s in f.Sites)
            {
                if (s.Lost || s.Side!=f.Side || s.Type is not (Works.ForwardBase or Works.Depot)) continue;
                float d=(s.Position-post.Position).sqrMagnitude;
                if (d>=near || Mathf.Min(Known(f,s),s.Ammo)<=Floor(f,s) || Contested(Desk(f.Side),s,Ticks)) continue;
                near=d;
                best=s;
            }
            return best;
        }

        static int RunnerRank(PostDuty duty) => duty switch
        {
            PostDuty.Runner => 0, PostDuty.Soldier => 1, PostDuty.Observer => 2, _ => 3
        };
    }
}
