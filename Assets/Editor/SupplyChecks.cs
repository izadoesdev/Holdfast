using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    // The supply network with nobody touching it: trucks find the roads that
    // need stores, a paused road gets none, and a cut outpost sends a runner.
    public static class SupplyChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Supply check failed: "+message);
        }

        static void Advance(Skirmish game,int seconds)
        {
            for (int i=0;i<seconds*20 && game.Winner==0;++i) game.Tick();
        }

        public static void Run()
        {
            Automatic();
            PartialLoad();
            Paused();
            ReprioritizePickup();
            Runner();
            SupplyRunners();
            PlannedWatch(false);
            PlannedWatch(true);
            StandingWatch();
            RedirectWatch();
            HauledDelivery();
            Docks();
        }

        static int Rank(List<Vector2> bays,Site site,Vector2 face)
        {
            for (int i=0;i<bays.Count;i++)
            {
                var offset=bays[i]-site.Position;
                if (Vector2.Dot(offset.normalized,face)>.95f) return i;
            }
            return bays.Count;
        }

        // Every site takes deliveries at the same bays, rear face first; a
        // scheduled truck unloads in one, and moves to the next when the
        // first is built over. Stores arrive only once it has unloaded.
        static void Docks()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (fob,otherPost)=Network(game,f);
            // Keep the second trip on the same route after closing a bay.
            game.SetPriority(otherPost,Urgency.Paused);
            var roads=game.Map.Routes;
            var bays=new List<Vector2>();
            var again=new List<Vector2>();
            game.Bays(f,fob,bays);
            game.Bays(f,fob,again);
            Require(bays.Count>=6,$"only {bays.Count} bays at the FOB");
            for (int i=0;i<bays.Count;i++)
                Require(bays[i]==again[i] && Vector2.Distance(bays[i],fob.Position)>=Mathf.Min(fob.Plan.Width,fob.Plan.Depth)*.5f+4.49f,
                    $"bay {i} moved between two looks or stands inside the footprint");
            var home=(f.Sites[0].Position-fob.Position).normalized;
            Require(Vector2.Dot(bays[0]-fob.Position,home)>0 && Vector2.Dot(bays[bays.Count-1]-fob.Position,home)<0,
                "first bay is not on the home side, or the last not on the far side");

            // A hostile base reported on one flank puts that flank behind the other.
            var back=Footprint.ToWorld(Vector2.down,Vector2.zero,fob.Yaw);
            var flank=Mathf.Abs(Vector2.Dot(back,home))>.7071f ? Vector2.Perpendicular(back) : back;
            game.Headquarters.BaseReport(0,fob.Position+flank*60,true,game.Ticks+1);
            game.Bays(f,fob,again);
            Require(Rank(again,fob,-flank)<Rank(again,fob,flank),"bays did not turn away from a reported base");
            game.Headquarters.BaseReport(0,fob.Position-flank*60,true,game.Ticks+2);
            game.Bays(f,fob,again);
            Require(Rank(again,fob,flank)<Rank(again,fob,-flank),"bays did not follow the newer report");
            game.Headquarters.BaseReport(0,default,false,game.Ticks+3);

            // One truck's promise keeps another out, and lapses if not renewed.
            Require(game.DropPoint(fob,out var open) && bays.Contains(open),"no drop point shown for an open FOB");
            object first=new object(), second=new object();
            roads.HoldBay(first,open);
            Require(roads.BayTaken(open,second) && !roads.BayTaken(open,first) &&
                game.DropPoint(fob,out var other) && other!=open,"a promised bay was offered twice");
            roads.LeaveBay(first);
            Require(!roads.BayTaken(open,second),"a released bay stayed taken");
            roads.HoldBay(first,open);
            roads.NewTick(game.Ticks+400);
            Require(!roads.BayTaken(open,second),"an abandoned promise never lapsed");

            // The first trip may only open the road: follow trips until one carries stores.
            var run=fob.Run;
            var used=open;
            int cargo=0;
            bool unloading=false;
            for (int t=0;t<360*20 && fob.Ammo==0;t++)
            {
                unloading=run.State==Freight.Unloading;
                if (unloading)
                {
                    Require(run.Bay is Vector2 bay && bays.Contains(bay) && Vector2.Distance(run.Position,bay)<.6f,
                        $"truck unloading at {run.Position}, not in its bay {run.Bay}: {run.Reason}");
                    used=run.Bay.Value;
                    cargo=run.Cargo;
                }
                game.Tick();
            }
            Require(unloading && cargo>0 && fob.Ammo>0 && fob.Ammo<=cargo && run.Bay==null,
                $"{fob.Ammo} stores at the FOB from a load of {cargo}, truck {run.State} / {run.Reason}, bay {run.Bay}");
            Require(used==open,$"truck took {used}, not the open rear bay {open}");
            for (int t=0;t<120*20 && run.State!=Freight.Loading;t++) game.Tick();
            Require(run.AtHome && Vector2.Distance(run.Position,run.Home)<=SupplyRun.DockReach,
                $"truck never came back to load: {run.State} at {run.Position}, pad {run.Home} / {run.Reason}");

            // The rear bay is built over while the truck is away.
            roads.Block(used,3,Travel.Wheel);
            Require(!roads.Free(used,Travel.Wheel) && game.DropPoint(fob,out var next) && next!=used,
                "no fallback drop point for a blocked bay");
            int trips=run.Deliveries, stock=fob.Ammo;
            for (int t=0;t<360*20 && run.Deliveries==trips;t++)
            {
                game.Tick();
                if (run.State!=Freight.Unloading) continue;
                Require(run.Bay is Vector2 bay && bay!=used && bays.Contains(bay) && roads.Free(bay,Travel.Wheel) &&
                    Vector2.Distance(run.Position,bay)<.6f,$"second delivery stopped at {run.Position}, bay {run.Bay}");
            }
            var pickup=run.Home;
            roads.Block(pickup,4,Travel.Wheel);
            for (int t=0;t<120*20 && !run.AtHome;t++) game.Tick();
            Require(run.AtHome && run.Home!=pickup && roads.Free(run.Home,Travel.Wheel) &&
                Vector2.Distance(run.Position,run.Home)<=SupplyRun.DockReach,
                $"truck could not return after construction covered {pickup}: {run.State} at {run.Position}, new pad {run.Home}");
            Require(run.Deliveries==trips+1 && fob.Ammo>stock,
                $"no delivery after the rear bay was blocked: {run.State} / {run.Reason} from {run.Position} via {run.Bay} load {run.Cargo} trips {trips} -> {run.Deliveries} stock {stock} -> {fob.Ammo}");
        }

        // A truck the player assigns stops in the site's bays too. Stopped
        // short of one, it tries another; the stores it hands over are
        // exactly the stores it loses.
        static void HauledDelivery()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (_,post)=Network(game,f);
            var roads=game.Map.Routes;
            Require(roads.Nearest(f.Yard+new Vector2(f.Side*16,10),Travel.Wheel,out var park),"nowhere to stage a truck");
            var carrier=game.StageCheck(1,Role.Hauler,park);
            carrier.Reserve=carrier.Capacity;
            var truck=game.Groups[carrier.Id];
            var bays=new List<Vector2>();
            game.Bays(f,post,bays);
            foreach (var bay in bays)
                Require(!roads.InTrench(bay) && (bay-post.Host.Door).sqrMagnitude>=25,"outpost bay in the trench or across the door");
            Require(game.DropPoint(post,out var rear),"no drop point at the outpost");
            Require(game.AssignSupply(truck,f.Sites[0],post)==null,"supply order refused");
            var line=game.SupplyFor(truck);
            for (int t=0;t<400 && line.Bay==null;t++) game.Tick();
            Require(line.Bay==rear,$"truck sent to {line.Bay}, not the rear bay {rear}: {line.Status}");

            // Halted on the way for more than five seconds: as good as blocked.
            game.PauseSupply(truck,true);
            for (int t=0;t<400 && carrier.Leader.Walking;t++) game.Tick();
            Require(!carrier.Leader.Walking && line.Bay==null && carrier.Reserve==carrier.Capacity && post.Ammo==0,
                "paused truck kept driving or handed over stores");
            game.PauseSupply(truck,false);
            for (int t=0;t<400 && line.Bay==null;t++) game.Tick();
            Require(line.Bay==rear && line.Balked==null,"a pause by order was counted against the rear bay");
            line.BayAt=game.Ticks-100;
            game.PauseSupply(truck,true);
            for (int t=0;t<400 && carrier.Leader.Walking;t++) game.Tick();
            line.Paused=false;
            line.Bay=rear;
            line.RetryAt=game.Ticks;
            for (int t=0;t<400 && (line.Bay==null || line.Bay==rear);t++) game.Tick();
            Require(line.Balked==rear && line.Bay is Vector2 second && second!=rear && bays.Contains(second),
                $"truck stopped short of {rear} was sent to {line.Bay} ({line.Status})");

            for (int t=0;t<240*20 && carrier.Reserve>0 && post.Ammo<post.Goal;t++) game.Tick();
            int reach=f.ResupplyReach;
            Require(line.Delivered>0 && line.Delivered==carrier.Capacity-carrier.Reserve &&
                line.Bay is Vector2 deliveredAt && Vector2.Distance(carrier.Position,deliveredAt)<=SupplyRun.DockReach &&
                (carrier.Position-post.Position).sqrMagnitude<=reach*reach,
                $"delivered {line.Delivered} of {carrier.Capacity-carrier.Reserve} unloaded, {line.Status} at {carrier.Position}");
        }

        static (Site fob,Site post) Network(Skirmish game,Force f)
        {
            var fob=game.Prebuild(f,Works.ForwardBase);
            // A forward post, clear of the yard's loading road.
            float yaw=f.Side>0 ? 0 : 180;
            var spot=game.FindSite(f,Works.Outpost,f.Yard+new Vector2(f.Side*50,8),yaw,4);
            Require(spot.HasValue,"no room for an outpost");
            game.Complete(new Assignment { Type=Works.Outpost, Side=f.Side, Start=spot.Value, End=spot.Value, Yaw=yaw, Watch=PostRoster.Infantry });
            var post=f.Sites[f.Sites.Count-1];
            Require(fob!=null && post!=null && post.Type==Works.Outpost && post.Host!=null,"no room for a FOB and an outpost");
            Require(post.Parent!=null && fob.Parent==f.Sites[0],"sites not linked to the main FOB");
            return (fob,post);
        }

        // With zero input, a new FOB and an outpost hold stores within six
        // minutes, and the resident force's FOB is supplied by the same rules.
        static void Automatic()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company);
            var rival=game.Prebuild(game.Rival,Works.ForwardBase);
            Require(rival!=null,"no room for a resident FOB");
            string trace="";
            for (int t=0;t<360*20 && (fob.Ammo==0 || post.Ammo==0 || rival.Ammo==0);t++)
            {
                game.Tick();
                if (t%200==0) trace+=$" [{t/20}s {fob.Run.State} {fob.Run.Position} cargo {fob.Run.Cargo} idle {fob.Run.Idle} {fob.Run.Reason} dest {fob.Run.Destination?.Name} hq {game.Sites[0].Ammo} del {fob.Run.Deliveries}]";
            }
            Require(fob.Ammo>0,$"FOB never stocked at {fob.Position}, pad {fob.Run.Home}:{trace}");
            Require(post.Ammo>0,$"outpost at {post.Position} (parent {post.Parent?.Name}) never stocked: FOB {fob.Ammo}, HQ heard {fob.Reported}:{trace}");
            Require(rival.Ammo>0,$"resident FOB never stocked: {rival.Run.State} / {rival.Run.Reason}");
            Require(post.Reported>0 || fob.Reported>0,"headquarters never heard of a delivery");
        }

        static void PartialLoad()
        {
            var game=new Skirmish(Vale.Load());
            var fob=game.Prebuild(Works.ForwardBase);
            Require(fob!=null,"No room for a forward base");
            float opening=game.Supplies;
            float FreightIncome() => game.Supplies-opening-game.Inbound.Deliveries*game.Company.DeliveryStores;
            fob.Target=0;
            Advance(game,90);
            Require(fob.Run.Linked && fob.Run.Idle && FreightIncome()==0,
                "Opening an empty supply road must establish the link without earning supplies");
            fob.Target=Skirmish.Load/2;
            Advance(game,90);
            Require(fob.Ammo==fob.Target && fob.Run.Idle && FreightIncome()==SupplyRun.Shipment/2,
                $"Half load earned {FreightIncome()} supplies, stock {fob.Ammo}, truck {fob.Run.Reason}");

            // Simulate a second delivery filling the store before the truck
            // gets there. The surplus must travel back to the loading pad.
            var run=fob.Run;
            fob.Target+=Skirmish.Load;
            for (int i=0;i<1200 && run.State!=Freight.Outbound;i++) game.Tick();
            int sent=run.Cargo;
            Require(sent>12 && run.State==Freight.Outbound,"no truck for the concurrent delivery");
            fob.Ammo=fob.Goal-12;
            for (int i=0;i<2400 && run.State!=Freight.Homebound;i++) game.Tick();
            Require(run.State==Freight.Homebound && fob.Ammo==fob.Goal && run.Cargo==sent-12,
                $"overlapping delivery left {fob.Ammo}/{fob.Goal}, returning {run.Cargo} of {sent}");
            for (int i=0;i<2400 && !run.AtHome;i++) game.Tick();
            int stock=game.Sites[0].Ammo;
            Require(run.AtHome && run.Cargo==sent-12,"excess stores vanished before returning");
            game.Tick();
            Require(run.Cargo==0 && game.Sites[0].Ammo>=stock+sent-12,"excess cargo never returned to the yard");
        }

        // A paused road gets no trucks; resuming it brings stores.
        static void Paused()
        {
            var game=new Skirmish(Vale.Load());
            var (fob,post)=Network(game,game.Company);
            game.SetPriority(post,Urgency.Paused);
            Advance(game,240);
            Require(post.Ammo==0,$"paused road still delivered {post.Ammo}");
            Require(fob.Ammo>0,"the FOB starved while the outpost road was paused");
            game.SetPriority(post,Urgency.High);
            for (int t=0;t<300*20 && post.Ammo==0;t++) game.Tick();
            Require(post.Ammo>0,$"resumed road never delivered: {fob.Run.State} / {fob.Run.Reason}");
        }

        static void ReprioritizePickup()
        {
            var game=new Skirmish(Vale.Load());
            var yard=game.Company.Sites[0];
            yard.Ammo=720;
            var (fob,post)=Network(game,game.Company);
            game.SetPriority(post,Urgency.Paused);
            var run=fob.Run;
            for (int t=0;t<120*20 && !(run.Deliveries>0 && run.AtHome && run.Cargo>0);++t) game.Tick();
            Require(run.AtHome && run.Destination==fob && run.Cargo>0 && run.Deliveries==1,
                "second load was not staged at the yard");
            int stock=yard.Ammo+fob.Ammo+post.Ammo+run.Cargo;
            game.SetPriority(post,Urgency.High);
            game.Tick();
            Require(run.Destination==post && yard.Ammo+fob.Ammo+post.Ammo+run.Cargo==stock,
                "new road priority ignored at pickup or lost stores");
            for (int t=0;t<120*20 && run.State!=Freight.Outbound;++t) game.Tick();
            Require(run.State==Freight.Outbound && run.Destination==post,"second load left for the wrong site");
            game.SetPriority(fob,Urgency.High);
            game.Tick();
            Require(run.Destination==post && run.Cargo>0,"a priority change diverted a truck already on the road");
        }

        // An outpost whose radio is cut reports only by runner.
        static void Runner()
        {
            var game=new Skirmish(Vale.Load());
            var (_,post)=Network(game,game.Company);
            game.Company.Personnel=Profile.Roster[(int)Role.Line].Personnel;
            Advance(game,6);
            Require(game.Company.Queue.Count==1,"no automatic order to supersede");
            var infantry=game.StageCheck(1,Role.Line,post.Host.Door+Vector2.right*4);
            Require(game.Garrison(game.Groups[infantry.Id],post.Host),"posting refused");
            Advance(game,20);
            Require(game.PostGroup(post,Role.Line)==game.Groups[infantry.Id] &&
                game.SetPostRequest(post,Role.Line,false)==null && game.Groups[infantry.Id].Target==post.Host.Id &&
                game.Company.Queue.Count==0,"turning off the watch redirected a manual team or bought duplicate infantry");
            Require(game.Posted(post,PostDuty.Observer)==1 && game.Posted(post,PostDuty.Runner)==1,
                $"duties: observers {game.Posted(post,PostDuty.Observer)}, runners {game.Posted(post,PostDuty.Runner)}");
            game.Jam(post,600);
            Require(game.RadioCut(post),"radio not cut");
            int before=post.ReportedAt;
            for (int t=0;t<120*20 && post.ReportedAt==before;t++) game.Tick();
            Require(post.ReportedAt>before,"no report reached headquarters while the radio was cut");
            bool ran=false;
            foreach (var d in game.Headquarters.Log) ran|=d.Text.StartsWith("Runner from "+post.Name,StringComparison.Ordinal);
            Require(ran,"report did not come by runner");
        }

        // People already posted carry stores on foot: what leaves the source
        // is what arrives, nobody is bought, a direct order ends the job and
        // an empty network is reported instead of walked to.
        static void SupplyRunners()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (fob,post)=Network(game,f);
            game.SetPriority(fob,Urgency.Paused);
            game.SetPriority(post,Urgency.Paused);
            f.Sites[0].Ammo+=200;
            Advance(game,6);
            while (f.Queue.Count>0) game.CancelProduction(0);
            Require(game.SetRunners(post,1)!=null && post.Runners==0 && game.RunnerStatus(post)==null,
                "a runner was assigned with nobody posted");
            var team=game.StageCheck(1,Role.Line,post.Host.Door+Vector2.right*4);
            var group=game.Groups[team.Id];
            Require(game.Garrison(group,post.Host),"posting refused");
            Advance(game,20);
            int groups=game.Groups.Count;
            Require(game.SetRunners(post,99)!=null && post.Runners==0,"more runners accepted than people posted");
            Require(game.SetRunners(post,1)==null && post.Runners==1 && post.Ammo==0,"runner refused or stores already present");
            int taken=0;
            for (int t=0;t<300*20 && post.RunnerStores==0;++t)
            {
                var source=post.RunnerSource;
                int shelf=source?.Ammo ?? 0, landed=game.Inbound.Deliveries, held=0, carried=0;
                foreach (var p in team.People) held+=p.Carry;
                game.Tick();
                foreach (var p in team.People) carried+=p.Carry;
                if (carried<=held) continue;
                taken+=carried-held;
                Require(source!=null && source!=post && !source.Lost && carried-held<=Skirmish.RunnerLoad,
                    $"picked up {carried-held} from {source?.Name}");
                Require(game.Inbound.Deliveries!=landed || shelf-source.Ammo==carried-held,
                    $"{source.Name} gave up {shelf-source.Ammo} for a load of {carried-held}");
            }
            Require(taken>0 && post.RunnerStores==taken && post.Ammo>0 && post.Ammo<=taken,
                $"carried {taken}, handed in {post.RunnerStores}, stock {post.Ammo}: {game.RunnerStatus(post)}");
            Require(game.Groups.Count==groups && f.Queue.Count==0 && post.RunnersPosted==1,"runners cost a new team or lost their place");
            for (int t=0;t<120*20 && post.RunnersOut==0;++t) game.Tick();
            Require(post.RunnersOut==1,$"no second trip: {game.RunnerStatus(post)}");
            Require(game.Move(group,post.Host.Door+Vector2.right*14),"posted team refused a move");
            Advance(game,3);
            Require(post.Runners==1 && post.RunnersPosted==0 && post.RunnersOut==0 &&
                game.RunnerStatus(post)=="No one posted to carry stores",$"an ordered team kept running: {game.RunnerStatus(post)}");
            foreach (var p in team.People) Require(!p.Hauls && p.Errand==0 && p.PostedAt==null,"a runner ignored the order");
            int stock=post.Ammo;
            Require(game.Garrison(group,post.Host),"second posting refused");
            for (int t=0;t<25*20;++t)
            {
                foreach (var site in f.Sites) if (site!=post) site.Ammo=0;
                game.Tick();
            }
            Require(post.RunnersPosted==1 && post.RunnersOut==0 && post.Ammo<=stock && post.RunnerStores==taken &&
                game.RunnerStatus(post)=="No stocked base or depot in reach",$"empty network: {game.RunnerStatus(post)}");
            Require(game.SetRunners(post,0)==null && post.Runners==0,"runner could not be removed");
            Advance(game,3);
            Require(post.RunnersPosted==0 && game.RunnerStatus(post)==null,"removed runner still listed");
        }

        static void PlannedWatch(bool empty)
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=600;
            f.Personnel=30;
            var spot=game.FindSite(f,Works.Outpost,f.Yard,0,16);
            Require(spot.HasValue && game.Commission(Works.Outpost,spot.Value,spot.Value,game.Groups[0])==null,
                "could not commission a planned outpost");
            var job=f.Works[0];
            Require(job.Watch.Slots==0 && game.SetWatch(job,PostRoster.Infantry)==null &&
                job.Watch.Has(Role.Line) && game.SetWatch(job,PostRoster.Empty)==null,
                "could not decline the infantry before completion");
            var watch=PostRoster.Empty;
            if (!empty)
            {
                watch=watch.With(Role.Medic,true).With(Role.Guard,true);
                Require(game.SetWatch(job,watch)!=null && job.Watch.Slots==0,"locked roster was partially accepted");
                ResearchChecks.Unlock(game,Role.Guard);
                ResearchChecks.Unlock(game,Role.Mortar);
                Require(game.SetWatch(job,watch)==null,"unlocked roster refused");
                var overflow=watch.With(Role.Line,true).With(Role.Mortar,true);
                Require(game.SetWatch(job,overflow)!=null && job.Watch.Slots==2 && !job.Watch.Has(Role.Line) &&
                    !job.Watch.Has(Role.Mortar),"overcrowded edit changed the accepted plan");
            }
            Advance(game,6);
            Require(f.Works.Contains(job) && f.Queue.Count==0 && f.Reserved==0 &&
                f.Supplies==600-job.Paid && f.Personnel==30-job.Staff,"crew charged during construction");
            for (int t=0;t<240*20 && f.Works.Contains(job);++t) game.Tick();
            var post=f.Sites[f.Sites.Count-1];
            Require(post.Type==Works.Outpost && post.Host.Capacity==PostRoster.Capacity &&
                !game.PostRequested(post,Role.Line) && game.SetWatch(job,PostRoster.Infantry)!=null,
                "completed outpost lost the plan or still accepted construction edits");
            Advance(game,6);
            Require(f.Queue.Count==watch.Slots && f.Reserved==watch.Slots &&
                game.PostVacancies(f,post)==post.Host.Capacity-watch.Seats,"reservation disagrees with the plan");
            if (empty)
            {
                Require(game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==1,
                    "empty plan prevented a later team request");
                return;
            }
            var first=f.Queue[0];
            var second=f.Queue[1];
            Require(first.Role!=second.Role && watch.Has(first.Role) && watch.Has(second.Role) &&
                first.Outpost==post && second.Outpost==post && first.Cost+second.Cost==watch.Cost(f) &&
                first.Staff+second.Staff==watch.Personnel,"planned costs or dispatch destination changed");
            Require(game.PostEta(post,second.Role)==first.Seconds+second.Seconds &&
                game.PostGroup(post,second.Role)==null,"dispatch ETA did not account for the earlier order");
            game.CancelProduction(0);
            Require(game.PostEta(post,second.Role)==second.Seconds,"ETA did not move up on cancellation");
        }

        static void RedirectWatch()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (_,post)=Network(game,f);
            f.Supplies=600;
            f.Personnel=30;
            int before=game.Groups.Count;
            for (int t=0;t<90*20 && game.Groups.Count==before;t++) game.Tick();
            Require(game.Groups.Count==before+1 && game.Sections(1)[before].ExitPost==post,
                "Missing reinforcement on the approach");
            Require(game.Move(game.Groups[before],f.Yard),"Could not redirect incoming team");
            Advance(game,120);
            Require(!game.PostRequested(post,Role.Line) && f.Queue.Count==0 && game.Groups.Count==before+1,
                "Reassigning a living team silently purchased a replacement");
            Require(game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==1,
                "Could not explicitly renew the watch");
        }

        static void StandingWatch()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var (_,post)=Network(game,f);
            f.Supplies=600;
            f.Personnel=30;
            Advance(game,4);
            Require(game.PostRequested(post,Role.Line) && f.Queue.Count==0,"no time to decline the default watch");
            Advance(game,2);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Line && f.Queue[0].Source==post.Parent &&
                f.Queue[0].Outpost==post && f.Reserved==1,"default watch did not order from the supply FOB");
            game.CancelProduction(0);
            Advance(game,2);
            Require(!game.PostRequested(post,Role.Line) && f.Queue.Count==0 && f.Reserved==0 &&
                f.Supplies==600 && f.Personnel==30,"cancelled watch was bought again or not refunded");
            Require(game.SetPostRequest(post,Role.Guard,true)!=null && !game.PostRequested(post,Role.Guard),
                "watch bypassed research");
            ResearchChecks.Unlock(game,Role.Mortar);
            ResearchChecks.Unlock(game,Role.Guard);
            f.Personnel=0;
            Require(game.SetPostRequest(post,Role.Mortar,true)==null && f.Queue.Count==0 &&
                game.PostStatus(post,Role.Mortar)==game.RecruitError(Role.Mortar,post),"missing personnel not reported");
            f.Personnel=30;
            Advance(game,1);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Mortar,"watch did not recover after recruits arrived");
            Require(game.SetPostRequest(post,Role.Guard,true)==null && game.SetPostRequest(post,Role.Medic,true)==null &&
                game.SetPostRequest(post,Role.Guard,true)==null && f.Reserved==3 && f.Queue.Count==3 &&
                game.PostVacancies(f,post)==1,"watch overbooked, duplicated or left out a team");
            Require(game.SetPostRequest(post,Role.Line,true)==null && f.Queue.Count==3 &&
                game.PostStatus(post,Role.Line)==game.RecruitError(Role.Line,post),"over-capacity request charged without seats");
            game.SetPostRequest(post,Role.Guard,false);
            Advance(game,1);
            Require(f.Queue.Count==3 && f.Queue[2].Role==Role.Line && game.PostVacancies(f,post)==0,
                "freeing seats did not admit a waiting team");
            game.SetPostRequest(post,Role.Line,false);
            game.SetPostRequest(post,Role.Medic,false);
            int first=game.Groups.Count;
            for (int i=0;i<60*20 && game.Groups.Count==first;++i) game.Tick();
            Require(game.Groups.Count==first+1 && game.Sections(1)[first].ExitPost==post,"no march to the ring");
            foreach (var p in game.Sections(1)[first].People)
                for (int i=0;i<5 && p.Health!=Condition.Dead;i++) p.ResolveInjury(game.Map,true,0,game.Ticks);
            Advance(game,3);
            Require(f.Queue.Count==1 && f.Queue[0].Role==Role.Mortar && f.Queue[0].Outpost==post &&
                game.PostGroup(post,Role.Mortar)==null && game.PostEta(post,Role.Mortar)>0,
                "watch did not replace a team lost in transit");
            int replacement=game.Groups.Count;
            for (int i=0;i<120*20 && game.PostStatus(post,Role.Mortar)!="On duty";++i) game.Tick();
            Require(game.Groups.Count==replacement+1 && game.PostGroup(post,Role.Mortar)==game.Groups[replacement] &&
                game.PostEta(post,Role.Mortar)==0 && game.Groups[replacement].Target==post.Host.Id &&
                game.Groups[replacement].Held>0 && f.Queue.Count==0,"watch failed to arrive once");
            Require(game.SetPostRequest(post,Role.Mortar,false)==null && game.Groups[replacement].Target!=post.Host.Id,
                "standing team was not released");
            Advance(game,10);
            Require(game.PostVacancies(f,post)==post.Host.Capacity && f.Queue.Count==0,"dismissed watch kept its seats");
        }
    }
}
