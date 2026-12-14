using System.Collections.Generic;
using UnityEngine;

namespace Siltline
{
    // What a person posted at an outpost does there.
    public enum PostDuty : byte { None, Gunner, Soldier, Runner, Observer }

    internal sealed partial class Person
    {
        internal PostDuty Posting;
        internal Site PostedAt;
        // A runner's trip with the outpost's report: 1 leaving the post, 2 on
        // the road to the parent site, 3 walking back.
        internal int Errand, ErrandStock, ErrandAt, ErrandOrder;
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
            site.Priority=priority;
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

        int Pending(Force f,Site site,SupplyRun except)
        {
            int load=0;
            foreach (var other in f.Sites)
            {
                var run=other.Run;
                if (run==null || run==except || other.Lost || run.Wrecked || run.Idle || run.Destination!=site) continue;
                load+=run.Cargo>0 ? run.Cargo : f.RoadLoad;
            }
            return load;
        }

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
                int need=n.Goal-Known(f,n)-Pending(f,n,run);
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
            run.Retarget(Pad(f,run,best.Parent),best.Position);
            if (!run.AtHome) return;
            var source=best.Parent;
            int want=best.Goal-Known(f,best)-Pending(f,best,run);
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
                var old=run.State;
                if (run.TurnedBack && run.State==Freight.Loading)
                {
                    // Back at the pickup with the load it could not deliver.
                    run.TurnedBack=false;
                    if (run.Source!=null && !run.Source.Lost) run.Source.Ammo+=run.Cargo;
                    run.Cargo=0;
                    run.Avoid=run.Destination;
                    run.AvoidUntil=Ticks+1200;
                    if (run.Destination!=null) desk.LogAt(Ticks,$"Road to {run.Destination.Name} blocked / truck turned back",true);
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
                    int cargo=run.Cargo;
                    run.Cargo=0;
                    if (target!=null && !target.Lost)
                    {
                        shipment=target.Type==Works.ForwardBase ? shipment*cargo/Load : 0;
                        shipment+=Mathf.RoundToInt(shipment*f.Bonus(Tech.Contracts)/100f);
                        f.Supplies+=shipment;
                        target.Ammo+=cargo;
                        // The driver's word reaches headquarters by radio.
                        int delay=StockDelay(f,target,2);
                        stockReports.Add((Ticks+delay,target,target.Ammo,Ticks));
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
            if (Ticks%20==(f.Side>0 ? 7 : 17)) Outposts(f);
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
                if (team.ExitPost==post || report.Target==post.Host.Id || report.Garrison==post.Host.Id)
                    places-=report.Present;
            }
            return Mathf.Max(0,places);
        }

        internal string PostError(Force f,Role role,Site post)
        {
            if (post.Type!=Works.Outpost || post.Side!=f.Side || !f.Sites.Contains(post) ||
                post.Lost || post.Host==null || post.Host.Collapsed) return "Outpost unavailable";
            if (post.Parent==null || post.Parent.Lost) return "No supply FOB";
            var profile=Profile.Roster[(int)role];
            if (!profile.Human) return "Only infantry can hold an outpost";
            return profile.Members>PostVacancies(f,post) ? "Not enough space at the outpost" : null;
        }

        // Posting a unit: a hold order to the outpost; on arrival its people take
        // up duties in turn. Any later order releases them.
        internal void Post(Section team,Structure building,int serial)
        {
            var site=building.Service;
            if (site==null || site.Type!=Works.Outpost || site.Side!=team.Side || site.Lost) return;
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

        static readonly PostDuty[] riflemen = { PostDuty.Soldier, PostDuty.Gunner, PostDuty.Runner, PostDuty.Observer };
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
                    foreach (var p in team.People) if (p.PostedAt==posting.Post) { p.Posting=PostDuty.None; p.PostedAt=null; p.Errand=0; }
                    postings.RemoveAt(k);
                    continue;
                }
                if (team.LastOrder<posting.Serial) continue;
                var order=team.Role is Role.Guard or Role.AntiArmor ? heavy : team.Role is Role.Scout or Role.Sniper ? eyes : riflemen;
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
                    int delay=StockDelay(f,post,2);
                    stockReports.Add((Ticks+delay,post,post.Ammo,Ticks));
                }
                if (post.Type!=Works.Outpost || post.Lost) continue;
                int manned=0;
                Person runner=null;
                foreach (var p in people)
                {
                    if (p.PostedAt!=post || !p.Mobile) continue;
                    ++manned;
                    if (p.Posting==PostDuty.Runner && (runner==null || p.Errand>0)) runner=p;
                    if (p.Errand>0) Errand(f,p,desk);
                }
                // Rations and medical stores: one a quarter-minute for every three posted.
                if (Ticks%300<20 && manned>0) post.Ammo=Mathf.Max(0,post.Ammo-(manned+2)/3);
                if (manned==0 || Ticks<post.NextReport) continue;
                post.NextReport=Ticks+600/Mathf.Max(1,f.Bonus(Tech.Survey));
                if (RadioUp(f,post))
                {
                    int delay=StockDelay(f,post,4);
                    stockReports.Add((Ticks+delay,post,post.Ammo,Ticks));
                }
                else if (runner!=null && runner.Errand==0 && post.Parent!=null)
                {
                    runner.Errand=1;
                    runner.ErrandStock=post.Ammo;
                    runner.ErrandAt=Ticks;
                    runner.ErrandOrder=runner.LastOrder;
                    runner.Team.Response=$"Runner to {post.Parent.Name}";
                }
            }
        }

        // A runner walks the report to the parent site and back. Shot or
        // stopped on the way, the report never arrives.
        void Errand(Force f,Person p,CommandPost desk)
        {
            var post=p.PostedAt;
            var to=post.Parent;
            if (to==null || p.LastOrder!=p.ErrandOrder) { p.Errand=0; return; }
            switch (p.Errand)
            {
                case 1:
                    if (p.Inside) { p.LeaveRoom(Map); return; }
                    if (!Map.Routes.Nearest(to.Position+(post.Position-to.Position).normalized*(to.Plan.Yard+3),Travel.Foot,out var door,8) ||
                        !p.Accept(Map,door,p.LastOrder)) { p.Errand=0; return; }
                    p.Errand=2;
                    return;
                case 2:
                    if (Ticks-p.ErrandAt>3600) { p.Errand=0; return; }
                    if ((p.Position-to.Position).sqrMagnitude>(to.Plan.Yard+6)*(to.Plan.Yard+6)) return;
                    Heard(post,p.ErrandStock,p.ErrandAt);
                    desk.LogAt(Ticks,$"Runner from {post.Name} / stores {p.ErrandStock}, {CommandPost.Age(Ticks-p.ErrandAt)} old");
                    p.Errand=3;
                    if (post.Host!=null) p.Hold(Map,post.Host,p.LastOrder);
                    return;
                default:
                    if (p.Inside || p.Building==null) p.Errand=0;
                    return;
            }
        }
    }
}
