using System;
using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    // The supply map as the player reads it: every truck stage has words and
    // a reason, trucks sharing a road stay apart, and parked trucks' tags
    // never cover each other at full or compact size.
    public static class SupplyMapChecks
    {
        public static void Run()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var root=new GameObject("Supply chart check",typeof(RectTransform),typeof(CanvasRenderer));
            root.SetActive(false);
            try
            {
                var field=root.AddComponent<FieldGame>();
                field.BindCheckMatch(game);
                var hud=root.AddComponent<FieldHud>();
                hud.BindSupplyCheck(field);
                StockReports(game,hud);
                var (_,post)=SupplyChecks.Network(game,game.Company);
                var home=game.Sites[0];
                var first=game.Groups[2];
                Group Park()
                {
                    var team=game.StageCheck(1,Role.Hauler,first.Position);
                    return game.Groups[team.Id];
                }
                var second=Park();
                Park();
                var sizes=new[]{new Vector2(1440,900),new Vector2(1024,590)};
                foreach (var size in sizes) CheckTags(hud,size,home,3);
                Park();
                var last=Park();
                Require(game.AssignSupply(second,home,post)==null,"could not stage loading truck");
                game.SupplyFor(second).Set(SupplyStage.Loading);
                Require(game.AssignSupply(last,home,post)==null,"could not assign parked truck");
                game.SupplyFor(last).Set(SupplyStage.Waiting,post,wait:SupplyWait.Contact);
                int waiting=0;
                foreach (var g in game.Groups) if (game.CanHaul(g) && hud.CheckTruck(g).Waiting) waiting++;
                foreach (var size in sizes)
                {
                    var stack=CheckTags(hud,size,home,5,grouped:true,waiting:waiting);
                    CheckTags(hud,size,home,5,pointer:stack.center);
                    CheckTags(hud,size,home,5,focus:last);
                    CheckTags(hud,size,home,5,grouped:true,waiting:waiting);
                }

                Require(game.DropPoint(post,out var bay),"no receiving bay for shared trip");
                foreach (var g in new[]{first,second})
                {
                    Require(game.AssignSupply(g,home,post)==null,"could not stage shared trip");
                    var line=game.SupplyFor(g);
                    line.Set(SupplyStage.Delivering);
                    line.Loading=false;
                    line.Bay=bay;
                }
                foreach (var size in sizes)
                {
                    (Vector2 a,Vector2 b) Leg(Group g)
                    {
                        var map=hud.PreviewSupply(size,g);
                        Require(map.stop==bay && map.leg.Count==1,"direct trip did not draw one leg to its bay");
                        var (a,b)=map.leg[0];
                        return (a*hud.Scale,b*hud.Scale);
                    }
                    var one=Leg(first);
                    var two=Leg(second);
                    var direction=(one.b-one.a).normalized;
                    float gap=Mathf.Abs(Vector2.Dot((two.a+two.b-one.a-one.b)*.5f,Vector2.Perpendicular(direction)));
                    Require(gap+.01f>=FieldHud.RouteGap*hud.Scale && Vector2.Dot(direction,two.b-two.a)>0,
                        $"parallel trucks merged or reversed at {size}, gap {gap:F2} pixels");
                }
                var hold=game.SupplyFor(first);
                hold.Set(SupplyStage.Waiting,post,wait:SupplyWait.Contact);
                hold.Bay=Vector2.Lerp(first.Position,bay,.5f);
                var waitingTrip=hud.PreviewSupply(sizes[1],first);
                Require(waitingTrip.stop==hold.Bay && waitingTrip.leg.Count==1,"holding truck ignored its waiting point");
                hold.Bay=null;
                Require(hud.PreviewSupply(sizes[1],first).leg.Count==0,"waiting truck without a safe point still showed a driving leg");
                RoadRecovery(game,hud,hold);
                TruckReports(game,hud,post);
                MovingDelivery(field,hud);
                foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
                    TruckProduction(field,hud,faction);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void MovingDelivery(FieldGame field,FieldHud hud)
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            field.BindCheckMatch(game);
            var home=game.Sites[0];
            var group=SupplyChecks.MarchingGroup(game,out _);
            var halt=group.Destination;
            // Both pickups have stock. Only the depot and relief truck are near the planned halt.
            home.Ammo=Skirmish.Load;
            var depot=new Site { Type=Works.Depot, Name="Relay", Position=halt+Vector2.down*25,
                Ammo=Skirmish.Load, Reported=Skirmish.Load, ReportedAt=game.Ticks };
            game.Sites.Add(depot);
            var relief=game.StageCheck(1,Role.Hauler,halt+Vector2.up*20,"Relief");
            hud.PreviewSupply(new Vector2(1024,590));
            hud.SuggestDelivery(null,group);
            Require(hud.CheckDraft().next==halt && game.CurrentDelivery(depot,null,group) &&
                !game.CurrentDelivery(home,null,group),"stale pickup for marching squad");
            Require(game.SendTruck(null,group,null,out var line)==null && line.Source==depot && line.Truck.Id==relief.Id &&
                hud.CheckTruck(line.Truck).NextStop==halt,"confirming delivery changed the rendezvous");
        }

        static void TruckProduction(FieldGame field,FieldHud hud,Faction faction)
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard(alder:faction));
            field.BindCheckMatch(game);
            var f=game.Company;
            var forward=game.Prebuild(Works.ForwardBase);
            Require(forward!=null,"no second dispatch base");
            f.Sites[0].Ammo=0;
            AdvanceWhileOpen(game,1);
            Require(forward.Truck?.Supply?.Destination==forward && forward.Truck.Reserve==0 &&
                hud.CurrentOffer(hud.CheckSupplyOffer(forward)),"empty opening trip hid a delivery by a loaded truck");
            var opening=game.Sections(1)[2];
            Require(hud.CheckDraft().next==forward.Position,"loaded truck planned a stop at the empty pickup");
            opening.Reserve=0;
            Require(hud.CheckDraft().next==forward.Position,"draft used unreported cargo");
            game.Headquarters.ReportNow(game.Ticks+1,opening);
            var dry=hud.CheckDraft();
            Require(dry.next==null && dry.wait!=null && dry.row==dry.wait && dry.hint.Contains(dry.wait) &&
                dry.help?.Contains(dry.wait)==true,"dry pickup disagreement between map, row, hover and assignment");
            var driver=game.Groups[opening.Id];
            Require(game.AssignSupply(driver,f.Sites[0],forward)==null && hud.CheckTruck(driver).Why==dry.wait &&
                hud.CheckTruck(driver).NextStop==null,"confirming a dry pickup drew a trip before dispatch");
            game.CancelSupply(driver);
            f.Sites[0].Ammo=Skirmish.Load;
            Require(hud.CheckDraft().next==f.Yard,"pickup did not resume after restocking");
            forward.Capture=.5f;
            var unsafeTrip=hud.CheckDraft();
            Require(unsafeTrip.next==null && unsafeTrip.wait!=null && unsafeTrip.wait!=dry.wait &&
                unsafeTrip.row==unsafeTrip.wait && unsafeTrip.help?.Contains(unsafeTrip.wait)==true,
                "draft sent a truck into reported contact");
            forward.Capture=0;
            game.Stop(game.Groups[2]);
            f.Supplies=(f.FreeTowns ? Profile.FieldBus.Cost : game.Own.FleetPrice)+2*f.UnitCost(Role.Hauler);
            // Without people the truck can be ordered all the same. The order waits for its crew and takes nothing until then.
            f.Personnel=0;
            var shortStaff=hud.CheckTruckOrder();
            Require(shortStaff.purchase.HasValue && shortStaff.wait==null,"a truck that would wait for its crew was not offered");
            float unspent=f.Supplies;
            Require(shortStaff.purchase.Value.Apply(game).Ok && f.Queue.Count==1 && !f.Queue[0].Paid && f.Supplies==unspent && f.Personnel==0,
                "a truck without a crew was paid for");
            var crewless=hud.CheckTruckOrder();
            Require(crewless.purchase==null && crewless.order==f.Queue[0] && crewless.wait!=null,"a truck waiting for its crew was offered twice");
            game.CancelProduction(0);
            Require(f.Queue.Count==0 && f.Supplies==unspent && f.Personnel==0,"an order that was never paid for gave something back");
            // Nobody comes once the headquarters is gone, so there it is refused.
            game.SetBase(f.Sites.IndexOf(forward));
            f.Sites[0].Lost=true;
            var stranded=hud.CheckTruckOrder();
            Require(stranded.purchase==null && stranded.wait!=null,"a truck was offered that no crew will ever come for");
            f.Sites[0].Lost=false;
            game.SetBase(0);
            f.Personnel=30;
            // Neither a command bus nor a scheduled convoy is the field truck on this board.
            Require((f.FreeTowns ? game.Enqueue(Profile.FieldBus) : game.Enqueue(Role.Hauler,true))==null,
                "could not occupy the main queue");
            var purchase=hud.CheckTruckOrder().purchase;
            Require(purchase.HasValue && purchase.Value.Source==f.Depot,"no field truck quote at the selected base");
            game.SetBase(f.Sites.IndexOf(forward));
            float supplies=f.Supplies;
            int staff=f.Personnel;
            Require(purchase.Value.Apply(game).Error==BattleOrder.Stale && f.Queue.Count==1 &&
                f.Supplies==supplies && f.Personnel==staff,"stale quote spent funds at a different base");
            game.SetBase(0);
            var duplicate=LanStateChecks.Transfer(game,game,purchase.Value);
            Require(purchase.Value.Apply(game).Ok && f.Queue[1].Waiting,"could not queue the truck at its original base");
            var queued=f.Queue[1];
            Require(duplicate.Apply(game).Error==BattleOrder.Stale && f.Queue.Count==2 && f.Queue[1]==queued &&
                f.Supplies==supplies-queued.Cost && f.Personnel==staff-queued.Staff,
                "a second supply map click bought another truck");
            game.SetBase(f.Sites.IndexOf(forward));
            var error=game.Enqueue(Role.Hauler);
            Require(error==null,"second truck order rejected: "+error);
            Require(hud.CheckTruckOrder().order==f.Queue[2],
                "a queued truck hid the earlier dispatch from the other base");
            forward.Lost=true;
            forward.Capture=1;
            Require(hud.CheckTruckOrder().order==queued,"a lost base still promised the next truck");
            game.Tick();
            Require(f.Queue.Count==2 && f.Queue[1]==queued && f.Supplies==supplies-queued.Cost &&
                f.Personnel==staff-queued.Staff,"losing one FOB refunded the wrong truck");
            game.CancelProduction(1);
            Require(f.Supplies==supplies && f.Personnel==staff && hud.CheckTruckOrder().order==null,
                "cancelling the remaining field truck lost its refund or exposed a different vehicle");
        }

        static void RoadRecovery(Skirmish game,FieldHud hud,SupplyLine line)
        {
            var post=line.Destination;
            var truck=line.Truck;
            int load=game.Sections(1)[truck.Id].Reserve;
            // The driver stops on the actual stock. HQ must wait for the report.
            int stock=post.Ammo;
            post.Reported=0;
            post.Ammo=post.Goal;
            game.Distribute(game.Company);
            var pending=hud.CheckTruck(truck);
            Require(line.Wait==SupplyWait.Stocked && pending.Waiting && pending.NextStop==null &&
                pending.Fix==FieldHud.TruckFix.None && pending.Why!=line.Why,"unreported stock prompted a reroute");
            post.Reported=post.Goal;
            Require(hud.CheckTruck(truck).Fix==FieldHud.TruckFix.Reassign && game.SupplyFor(truck)==line &&
                game.Sections(1)[truck.Id].Reserve==load,"stock confirmation changed the load or failed to offer rerouting");
            // An old, full stock report must not turn a safety stop into a reroute prompt.
            post.Ammo=stock;
            post.Capture=.5f;
            game.Distribute(game.Company);
            hud.PreviewSupply(new Vector2(1024,590),truck);
            Require(line.Wait==SupplyWait.Contact && hud.CheckTruck(truck).Fix==FieldHud.TruckFix.None,
                "reported stock overrode the driver's reason for waiting");
            game.SetPriority(post,Urgency.Paused);
            Require(hud.CheckTruck(truck).Fix==FieldHud.TruckFix.ResumeRoad && hud.CheckTruck(truck).NextStop==null,
                "road pause left a driving leg or hid Resume until the next tick");
            game.Distribute(game.Company);
            Require(line.Wait==SupplyWait.Paused && line.Bay==null,"pause kept the old holding point");
            post.Capture=0;
            post.Reported=0;
            game.SetPriority(post,Urgency.Normal);
            Require(hud.CheckTruck(truck).Fix==FieldHud.TruckFix.None,"resumed road still offered Resume");
            game.Distribute(game.Company);
            Require(line.ClearAt>game.Ticks && hud.CheckTruck(truck).Why!=line.Why &&
                game.SupplyFor(truck)==line && game.Sections(1)[truck.Id].Reserve==load,
                "quiet period still reported fighting or replaced the route or load");
        }

        static void StockReports(Skirmish game,FieldHud hud)
        {
            // Keep the depot full so a live inventory read would hide a reported shortage.
            var depot=new Site { Type=Works.Depot, Name="Depot", Ammo=480 };
            game.Sites.Add(depot);
            void Check(int stock,bool low)
            {
                depot.Reported=stock;
                var shown=hud.CheckLowStock(depot);
                Require(Site.LowSupply(stock,depot.Goal)==low && shown==(low,low,low),
                    $"depot {stock}/{depot.Goal} expected low={low}, field/overlay/board {shown}");
            }
            Check(119,true);
            int offer=hud.CheckSupplyOffer(depot);
            Require(hud.CurrentOffer(offer),"live stock hid the reported shortage");
            var order=new BattleOrder(Request.Assign,game.Groups[2],flag:true) { Source=game.Sites[0],Site=depot };
            var sent=LanStateChecks.Transfer(game,game,order);
            depot.Reported=depot.Goal;
            Require(!hud.CurrentOffer(offer) && sent.Apply(game).Error==BattleOrder.Stale,
                "a full report left the old dispatch button or pending order valid");
            depot.Reported=119;
            game.SetPriority(depot,Urgency.Paused);
            Require(!hud.CurrentOffer(offer),"a paused delivery still accepted a suggested truck");
            game.SetPriority(depot,Urgency.Normal);
            Require(hud.CurrentOffer(offer) && game.AvailableTruck(game.Groups[2]),"reviewing offers issued an order");
            Require(sent.Apply(game).Ok && game.SupplyFor(order.Unit)?.Destination==depot,"fresh shortage could not be served");
            game.CancelSupply(order.Unit);
            Require(!hud.CurrentOffer(offer) && sent.Apply(game).Error==BattleOrder.Stale,"late order restarted a detached trip");
            Check(120,true);
            Check(121,false);
            Check(-1,false);
            depot.Target=0;
            Check(0,false);
            depot.Target=7;
            Check(1,true);
            Check(2,false);
            game.Sites.Remove(depot);
        }

        static Rect CheckTags(FieldHud hud,Vector2 size,Site home,int count,Group focus=null,
            Vector2 pointer=default,bool grouped=false,int waiting=0)
        {
            var map=hud.PreviewSupply(size,focus,pointer);
            var occupied=new List<Rect>();
            Rect stack=default;
            int vehicles=0;
            bool sawHome=false,sawDetail=false;
            Rect detail=default;
            foreach (var label in hud.SupplyCheckLabels())
            {
                void Occupy(Rect r)
                {
                    Require(map.area.Contains(r.min) && map.area.Contains(r.max),$"marker outside chart at {size}");
                    foreach (var other in occupied)
                        Require(!r.Overlaps(other),$"markers overlap at {size}: {r} and {other}");
                    occupied.Add(r);
                }
                Occupy(label.pin);
                Occupy(label.tag);
                Require(label.pin.Contains(label.sign.center) && label.pin.width>=label.sign.width &&
                    label.pin.height>=label.sign.height,"supply sign outside its hit area");
                if (label.group!=null) Require(label.sign.width>label.sign.height,"group lost its rectangular unit sign");
                sawHome|=label.site==home;
                if (label.group?.Role!=Role.Hauler) continue;
                vehicles++;
                if (grouped)
                {
                    stack=label.tag;
                    Require(label.trucks==count && label.waiting==waiting,"parked truck count or waits lost");
                }
                else
                {
                    Require(label.trucks==1,"parked trucks did not expand");
                    if (label.group==focus || label.tag.Contains(pointer))
                    {
                        detail=label.tag;
                        sawDetail=detail.height>60 && detail.width*hud.Scale>120;
                    }
                }
            }
            Require(sawHome && vehicles==(grouped?1:count),$"missing site or truck tags at {size}: {vehicles} vehicles");
            Require(focus==null && pointer==default || sawDetail,$"focused truck has no room for its reason at {size}, {focus?.Call}, pointer {pointer}, tag {detail}, scale {hud.Scale}");
            return stack;
        }

        static void TruckReports(Skirmish game,FieldHud hud,Site post)
        {
            var home=game.Sites[0];
            var (team,target)=game.Stage(1,Role.Line,home.Position);
            var (driver,g)=game.Stage(1,Role.Hauler,game.Groups[2].Position);
            string Check(string context)
            {
                var report=hud.CheckTruck(g);
                Require(!string.IsNullOrWhiteSpace(report.State) && !string.IsNullOrWhiteSpace(report.Why),
                    $"empty truck report for {context}");
                Require((report.Cargo,report.Capacity)==g.ReportedSupply,$"unreported truck cargo for {context}");
                if (report.Waiting && report.Fix==FieldHud.TruckFix.None)
                {
                    var line=game.SupplyFor(g);
                    var subject=line?.WaitSite?.Name??line?.WaitGroup?.Call;
                    Require(line!=null && (subject==null || report.Why.Contains(subject)),$"unexplained wait for {context}: {report.Why}");
                }
                return report.State;
            }
            Require(game.AvailableTruck(g),"report check needs a free truck");
            var free=Check("free");
            game.Stop(g);
            Require(g.Pending && hud.CheckTruck(g).Fix==FieldHud.TruckFix.None,"offered dispatch before Hold arrived");
            AdvanceWhileOpen(game,6);
            Require(g.Holding && !game.AvailableTruck(g) && hud.CheckTruck(g).Fix==FieldHud.TruckFix.Send,
                "held truck should allow only explicit dispatch");
            var held=Check("held");
            Require(game.Move(g,game.Groups[2].Position) && g.ActiveOrder && game.SupplyFor(g)==null,"move report setup");
            var moving=Check("on orders");
            Require(free!=held && held!=moving && moving!=free,"unassigned truck states indistinguishable");
            // Every stage, and every reason the simulation gives for a wait.
            var cases=new (SupplyStage stage,bool group,bool site,SupplyWait wait,bool loading)[]
            {
                (SupplyStage.Loading,false,false,SupplyWait.None,true),
                (SupplyStage.Delivering,false,false,SupplyWait.None,false),
                (SupplyStage.Delivering,true,false,SupplyWait.None,false),
                (SupplyStage.Unloading,false,false,SupplyWait.None,false),
                (SupplyStage.Blocked,false,true,SupplyWait.None,false),
                (SupplyStage.Waiting,false,true,SupplyWait.Contact,false),
                (SupplyStage.Waiting,true,false,SupplyWait.Contact,false),
                (SupplyStage.Waiting,false,true,SupplyWait.Stocked,false),
                (SupplyStage.Waiting,false,true,SupplyWait.Paused,false),
                (SupplyStage.Waiting,false,true,SupplyWait.Inbound,false),
                (SupplyStage.Waiting,true,false,SupplyWait.Rendezvous,false),
                (SupplyStage.Waiting,false,false,SupplyWait.NoStores,true),
            };
            foreach (SupplyStage stage in Enum.GetValues(typeof(SupplyStage)))
                Require(Array.Exists(cases,c=>c.stage==stage),$"no report case for {stage}");
            foreach (var c in cases)
            {
                Require(game.AssignSupply(g,home,c.group?null:post,c.group?target:null)==null,"report assignment");
                var line=game.SupplyFor(g);
                line.Loading=c.loading;
                line.Set(c.stage,c.site?post:null,c.group?target:null,c.wait);
                Check($"{c.stage} {c.wait}");
            }

            // A lost pickup must not erase a trip to the driver's holding point.
            driver.Reserve=0;
            post.Ammo=post.Reported=0;
            foreach (var site in game.Sites) if (site!=home && game.CanSupplyFrom(site)) site.Ammo=site.Reported=0;
            Require(game.AssignSupply(g,home,post)==null,"could not stage an empty truck");
            var retreat=game.SupplyFor(g);
            home.Capture=.5f;
            game.Distribute(game.Company);
            Require(retreat.Wait==SupplyWait.Contact && retreat.Bay.HasValue,"truck missed its holding point");
            home.Lost=true;
            home.Capture=1;
            game.Distribute(game.Company);
            Require(hud.CheckTruck(g).NextStop==retreat.Bay && retreat.Bay.HasValue &&
                game.SupplyFor(g)==retreat && driver.Reserve==0,"lost pickup erased the driver's active leg");
        }
    }
}
