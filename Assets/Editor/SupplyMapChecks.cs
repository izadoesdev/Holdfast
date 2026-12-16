using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    // The supply map as the player reads it: every truck stage has words and
    // a reason, trucks sharing a road stay apart, and parked trucks' tags
    // never cover each other at full or compact size.
    public static class SupplyMapChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Supply map check failed: "+message);
        }

        static void Advance(Skirmish game,int seconds)
        {
            for (int i=0;i<seconds*20 && game.Winner==0;++i) game.Tick();
        }

        public static void Run() => SupplyMap();

        static void SupplyMap()
        {
            var game=new Skirmish(Vale.Load());
            var root=new GameObject("Supply chart check",typeof(RectTransform),typeof(CanvasRenderer));
            root.SetActive(false);
            try
            {
                // PreviewSupply uses the default scale without running FieldGame.Awake.
                var field=root.AddComponent<FieldGame>();
                typeof(FieldGame).GetProperty(nameof(FieldGame.Game)).SetValue(field,game);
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
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        static void RoadRecovery(Skirmish game,FieldHud hud,SupplyLine line)
        {
            var post=line.Destination;
            var truck=line.Truck;
            int load=game.Sections(1)[truck.Id].Reserve;
            // An old, full stock report must not turn a safety stop into a reroute prompt.
            post.Reported=post.Goal;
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
            var depot=new Site { Type=Works.Depot, Ammo=480 };
            game.Sites.Add(depot);
            void Check(int stock,bool low)
            {
                depot.Reported=stock;
                var shown=hud.CheckLowStock(depot);
                Require(Site.LowSupply(stock,depot.Goal)==low && shown==(low,low,low),
                    $"depot {stock}/{depot.Goal} expected low={low}, field/overlay/board {shown}");
            }
            Check(119,true);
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
            var team=game.StageCheck(1,Role.Line,home.Position);
            var target=game.Groups[team.Id];
            var driver=game.StageCheck(1,Role.Hauler,game.Groups[2].Position);
            var g=game.Groups[driver.Id];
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
            Advance(game,6);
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
        }
    }
}
