using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Siltline.Editor
{
    public static class ConstructionChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Construction: "+reason);
        }

        public static void Run()
        {
            Excavation();
            Sapping(Role.Line,Role.Guard);
            Sapping(Role.Engineer,Role.Engineer);
            GunEntrances();
            DefenceDrafts();
            var area=new Rect(0,0,312,228);
            var grid=new FieldHud.OrderGrid(area,6,false);
            for (int i=0;i<6;i++)
            {
                var slot=grid.Slot(i);
                Require(slot.width==area.width/3 && slot.y==i/3*slot.height && slot.yMax<=area.yMax,"compact build card clipped");
                for (int j=0;j<i;j++) Require(!slot.Overlaps(grid.Slot(j)),"compact build cards overlap");
            }
            var kit=new FieldView.ConstructionKit();
            foreach (var plan in Blueprint.Catalog)
            {
                if (!plan.Placeable || plan.Line || plan.Type==Works.Outpost) continue;
                Model(kit,plan.Model);
                if (plan.Adaptable) Model(kit,plan.Model+"Sign");
            }
            Galleries(kit);
            Require(!FieldView.ShowWork(new Assignment { Type=Works.Bunkhouse, Side=-1 }),"opposing plan drawn");
            Require(!FieldView.ShowWork(new Assignment { Type=Works.Trench }),"duplicate trench");
        }

        static void GunEntrances()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            Array.Clear(layout.levels,0,layout.levels.Length);
            foreach (var type in new[]{Works.MGNest,Works.Bunker})
            foreach (bool gunFirst in new[]{false,true})
            {
                var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
                var map=game.Map;
                var home=game.Company.Yard+new Vector2(18,20);
                var post=new TrenchHub(Blueprint.Of(Works.Outpost),home,0,1);
                var foot=post.Port(1);
                var plan=Blueprint.Of(type);
                var center=foot+Vector2.right*(plan.Depth*.5f+TrenchHub.Apron);
                void Raise(Works work,Vector2 at,float yaw) =>
                    game.Complete(new Assignment { Type=work,Side=1,Start=at,End=at,Yaw=yaw });
                if (!gunFirst)
                {
                    Raise(Works.Outpost,home,0);
                    var snap=game.Settle(type,center+Vector2.up*.35f,0,null,false,out var yaw,out var landing);
                    Require(landing.Attached && landing.Point==foot && snap==center &&
                        Mathf.Abs(Mathf.DeltaAngle(90,yaw))<.01f,"gun did not snap facing out from its rear port");
                }
                Raise(type,center,90);
                var gun=game.Structures[^1];
                if (gunFirst)
                {
                    Require(!gun.LinkedEntrance,"unconnected gun acquired an entrance cut");
                    var rear=new TrenchHub(plan,center,90,1,host:gun);
                    Require(game.PortOpen(rear,0),"clear rear apron refused a snap");
                    var approach=rear.Approach(0);
                    // Scenery samples cell centres. Block just the cell containing the approach.
                    var block=new Vector2((int)approach.x+.5f,(int)approach.y+.5f);
                    map.Routes.Scenery(block,0,Travel.Foot,false);
                    Require(!map.Routes.Free(approach,Travel.Foot),"rear apron obstacle missed its cell");
                    Require(!game.PortOpen(rear,0),"blocked rear apron offered a snap");
                    map.Routes.Scenery(block,0,Travel.Foot,true);
                    Require(game.PortOpen(rear,0),"rear apron did not reopen");
                    Raise(Works.Outpost,home,0);
                }
                var hub=new TrenchHub(plan,center,90,1,host:gun);
                var port=type==Works.MGNest ? gun.NestMuzzle : gun.Port(1);
                Require(FieldMarks.TryGunOrigin(map,hub,out var origin) &&
                    Vector3.Distance(origin,port.World(gun.Foundation+gun.Floor+gun.PortHeight(1)))<.001f,
                    "linked firing fan moved off the level gun deck");
                Require(gun.LinkedEntrance && gun.Door==foot && !game.PortOpen(hub,2) &&
                    map.CutWeight(center)<=.45f && TrenchWalk.OnFloor(map,post.Sill(1),foot) &&
                    new TrenchWalk().Plan(map,post.Sill(0),gun.Door,null),"gun severed the ring or accepted a front port");
                var guard=game.StageCheck(1,Role.Line,post.Sill(0)).Leader;
                guard.Position=guard.Previous=post.Sill(0);
                Require(guard.Hold(map,gun,1),"guard could not enter the gun passage");
                for (int tick=1;tick<600 && !guard.AtPost;tick++)
                {
                    // Match PrepareMotion so KeepsTrench checks one stride around the ring.
                    guard.Previous=guard.Position;
                    guard.Step(map,tick);
                    Require(guard.Inside || TrenchWalk.OnFloor(map,guard.Previous,guard.Position),
                        "guard climbed onto open ground between ring and gun");
                }
                Require(guard.AtPost,$"guard never reached the attached gun ({type}, gunFirst={gunFirst}) {guard.Trace(map.Routes)}");
                if (type!=Works.MGNest) continue;

                var bunker=Blueprint.Of(Works.Bunker);
                int cost=bunker.Cost-plan.Cost;
                int staff=game.Company.Personnel, hubs=map.TrenchHubs.Count;
                var order=LanStateChecks.Transfer(game,game,new BattleOrder(Request.Convert,value:(int)Works.Bunker){ House=gun });
                game.Company.Supplies=cost-1;
                Require(!order.Apply(game).Ok && game.Company.Supplies==cost-1 && game.WorkAt(center)==null,
                    "underfunded upgrade reserved the nest");
                game.Company.Supplies=cost;
                var result=order.Apply(game);
                var job=game.WorkAt(center);
                Require(result.Ok && job is { Hardening:true } && job.Building==gun && job.Total+plan.Work==bunker.Work &&
                    game.Company.Supplies==0 && game.Company.Personnel==staff,"linked upgrade failed / "+result.Error);
                game.Company.Supplies=cost;
                Require(!order.Apply(game).Ok && game.Company.Supplies==cost,"duplicate upgrade charged twice");
                job.Done=job.Total*.5f;
                game.Cancel(job);
                Require(game.Company.Supplies==cost+cost/2 && gun.Capacity==3 && guard.AtPost && gun.Holders[0]==guard,
                    "cancelling a partial roof changed the garrison or refunded finished work");
                if (gunFirst)
                {
                    var flank=center+Vector2.up*(bunker.Width*.5f+1);
                    map.Dig(flank-Vector2.right,flank+Vector2.right);
                    float stock=game.Company.Supplies;
                    Require(!order.Apply(game).Ok && game.Company.Supplies==stock && game.WorkAt(center)==null,
                        "the rear entrance exemption swallowed an unrelated trench");
                    continue;
                }
                Require(order.Apply(game).Ok,"cancelled roof could not be ordered again");
                game.Complete(game.WorkAt(center));
                Require(game.Structures[gun.Id]==gun && gun.Model=="Bunker" && gun.Capacity==5 && gun.Holders[1]==guard &&
                    guard.Post==1 && gun.LinkedEntrance && gun.Door==foot && map.TrenchHubs.Count==hubs &&
                    new TrenchWalk().Plan(map,post.Sill(0),gun.Door,null),"upgrade lost the gunner or severed the trench");
                for (int tick=600;tick<760 && !guard.AtPost;tick++) guard.Step(map,tick);
                Require(guard.AtPost && guard.Building==gun,"gunner never reached the new slit");
            }

            var baseGame=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
            var yard=baseGame.Company.Sites[0];
            var baseHub=new TrenchHub(yard.Plan,yard.Position,yard.Yaw,yard.Side,yard,main:true);
            bool linked=false;
            for (int i=0;i<baseHub.Faces && !linked;i++)
            {
                if (!baseGame.PortOpen(baseHub,i)) continue;
                var point=baseHub.Port(i)+baseHub.Normal(i)*(Blueprint.Of(Works.MGNest).Depth*.5f+TrenchHub.Apron);
                var snap=baseGame.Settle(Works.MGNest,point,0,null,false,out var yaw,out var landing);
                if (!landing.Attached || landing.Point!=baseHub.Port(i)) continue;
                baseGame.Complete(new Assignment { Type=Works.MGNest,Side=1,Start=snap,End=snap,Yaw=yaw });
                linked=baseGame.Structures[^1].LinkedEntrance && baseGame.Map.CutWeight(yard.Position)==0;
            }
            Require(linked,"no reachable gun socket outside the main FOB footprint");

            // A crest right at the muzzle must hide the sector. Turning the
            // same level emplacement away from it restores the firing lane.
            int crest=33*(layout.Size.Width+1)+32;
            layout.levels[crest]=layout.levels[crest+layout.Size.Width+1]=160;
            var bank=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
            TrenchHub OnSlope(float yaw) => new(Blueprint.Of(Works.MGNest),new Vector2(32,32),yaw,1);
            Require(!FieldMarks.TryGunOrigin(bank.Map,OnSlope(0),out _) &&
                FieldMarks.TryGunOrigin(bank.Map,OnSlope(180),out _),"buried muzzle or turn recovery");
            var join=bank.Company.Yard+new Vector2(18,20);
            bank.Map.Excavate(join-Vector2.up*3,join);
            bank.Map.Excavate(join,join+Vector2.up*3);
            foreach (var yaw in new[]{90f,-90f})
            {
                var type=Works.MGNest;
                var at=Footprint.ToWorld(Vector2.up*(Blueprint.Of(type).Depth*.5f+TrenchHub.Apron),join,yaw);
                var snap=bank.Settle(type,at,0,yaw,false,out _,out var landing);
                Require(landing.Point==join && snap==at,"rear gun snap moved the trench centerline");
                bank.Complete(new Assignment { Type=type,Side=1,Start=snap,End=snap,Yaw=yaw });
                Require(bank.Structures[^1].LinkedEntrance && bank.Map.Routes.Free(join,Travel.Foot) &&
                    bank.Map.CutWeight(at)<=.45f,"opposite gun blocked the walkable trench");
            }
        }

        static void Sapping(Role diggers,Role garrison)
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            Array.Clear(layout.levels,0,layout.levels.Length);
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
            var start=game.Company.Yard+new Vector2(18,20);
            var end=start+Vector2.right*9;
            var team=game.StageCheck(1,diggers,start);
            var group=game.Groups[team.Id];
            var order=new BattleOrder(Request.Commission,value:(int)Works.Trench)
                { Flag=true, Teams=new(){group}, Point=start, Path=new(){start,end} };
            Require(!order.Apply(game).Ok && game.Company.Works.Count==0,"sappers started on bare ground");
            game.Map.Excavate(start-Vector2.up*5,start+Vector2.up*5);
            for (int i=0;i<team.People.Length;i++)
            {
                var member=team.People[i];
                member.Previous=member.Goal=member.Position=start+Vector2.up*(i-2);
                member.NextRound=int.MaxValue;
            }
            for (int i=0;i<400 && !game.CanSap(group);i++) game.Tick();
            Require(order.Apply(game).Ok,"occupied trench rejected an extension");
            var job=game.Company.Works[0];
            for (int i=0;i<800 && job.Dug<2;i++) game.Tick();
            Require(job.Dug==2 && job.LeadHand!=null && job.LeadHand.Fatigue>0 &&
                game.Map.CutWeight(job.LeadHand.Position)>=Battlefield.TrenchFloor &&
                game.CurrentWork(game.Groups[3])!=job,"hand digging left cover or dispatched a machine");
            float before=job.Done;
            var enemy=game.StageCheck(-1,Role.Hauler,job.Focus+Vector2.up*5);
            game.Tick();
            Require(job.Contested && job.Done==before,"sapping continued under attack");
            enemy.Safe=true;
            for (int i=0;i<400 && job.Done==before;i++) game.Tick();
            Require(job.Done>before && !job.Stalled,"sappers never resumed");
            var face=job.Along(job.Dug);
            game.Cancel(job);
            Require(team.Work==null && game.Map.CutWeight(face)>=Battlefield.TrenchFloor &&
                game.Map.CutWeight(end)<Battlefield.TrenchFloor,"cancellation lost dug cover or completed the uncut run");

            var center=game.Company.Yard+new Vector2(18,38);
            game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=center,End=center });
            var ring=game.Structures[^1];
            var watch=game.StageCheck(1,garrison,ring.Door);
            var report=game.Groups[watch.Id];
            Require(game.Garrison(report,ring),"could not assign a ring watch");
            for (int i=0;i<1200 && (!game.CanSap(report) || !watch.Leader.AtPost);i++) game.Tick();
            order.Teams=new(){report};
            order.Point=center;
            order.Path=new(){center,center+Vector2.right*18};
            Require(order.Apply(game).Ok,"could not extend an occupied outpost");
            var wing=game.Company.Works[0];
            for (int i=0;i<800 && wing.Dug==0;i++) game.Tick();
            Require(wing.Dug>0 && wing.LeadHand is { Inside:false } && watch.Garrison==ring &&
                report.Target==ring.Id,"working party lost the watch or never reached the ring");
            ring.Integrity=0;
            game.Tick();
            Require(wing.Sappers==null && watch.Work==null && watch.Garrison==null,
                "destroyed outpost retained a digging party");
        }

        static void Excavation()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            Array.Clear(layout.levels,0,layout.levels.Length);
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
            var force=game.Company;
            var machine=game.Groups[3];
            void Until(Func<bool> done,string action,int seconds=90)
            {
                for (int i=0;i<seconds*Production.TicksPerSecond && !done();i++) game.Tick();
                Require(done(),$"{action} / excavator {machine.Position} to {machine.Destination} / {machine.Activity}");
            }
            var start=force.Yard+new Vector2(18,20);
            var bend=start+Vector2.right*3.25f;
            var end=bend+Vector2.up*8.5f;
            var stroke=new List<Vector2> { start,bend,end };
            var flags=new List<bool>();
            var invalid=new List<Vector2> { start,bend,force.Yard-Vector2.one*20,force.Yard-Vector2.one*23 };
            var error=game.PlanLine(force,Works.Trench,invalid,out var trace,out _,out _);
            Require(error!=null && trace.Count==4 && game.InspectLine(Works.Trench,trace,flags)==error &&
                flags.Count==3 && flags[0] && !flags[1] && flags[2] &&
                game.Commission(Works.Trench,start,invalid,0)==error && force.Works.Count==0,
                "a blocked middle segment hid the rest of the preview or left work behind");
            var hits=new List<(int leg,Vector2 point)>();
            var approach=new List<Vector2> { bend+Vector2.up*8,bend,start };
            var blocker=new Assignment { Type=Works.MGNest,Side=force.Side,Start=bend,End=bend };
            force.AddWork(blocker);
            // The 3.05 m clearance excludes the 3.2 m sample and catches the next one at 2.4 m.
            Require(game.InspectLine(Works.Trench,approach,flags,hits)!=null && hits.Count==2 &&
                hits[0].leg==1 && hits[0].point==bend+Vector2.up*2.4f && hits[1].leg==2 && hits[1].point==bend,
                "trench preview missed the first obstruction on the approach or at the turn");
            game.Cancel(blocker);
            Require(game.InspectLine(Works.Trench,approach,flags,hits)==null && hits.Count==0,
                "cancelling a planned nest left an obstruction on the same stroke");
            var stub=new List<Vector2> { start,start+Vector2.right };
            Require(game.InspectLine(Works.Trench,stub,flags,hits)!=null && hits.Count==0,
                "short trench draft invented a ground obstruction");
            Require(game.InspectLine(Works.Sandbags,stub,flags,hits)==null && hits.Count==0 && flags.Count==1 &&
                flags[0],"clear short sandbag line was marked obstructed");
            foreach (var shape in new[]{TrenchShape.Straight,TrenchShape.Zigzag,TrenchShape.Drawn})
            {
                Require(game.PlanLine(force,Works.Trench,stroke,out trace,out _,out _,shape:shape)==null &&
                    game.InspectLine(Works.Trench,trace,flags)==null && flags.Count==trace.Count-1 && !flags.Contains(false),
                    "clear trace rejected for "+shape);
                Require(game.Commission(Works.Trench,start,stroke,0,shape:shape)==null,"order rejected for "+shape);
                var job=force.Works[0];
                Require(job.Path.Count==trace.Count && (shape!=TrenchShape.Straight || trace.Count==2),
                    "trace length changed for "+shape);
                for (int i=0;i<trace.Count;i++) Require(job.Path[i]==trace[i],"preview moved for "+shape);
                if (shape!=TrenchShape.Drawn) game.Cancel(job);
            }
            var cut=force.Works[0];
            Require(cut.Path.Count==3 && cut.Path[1]==bend,"freehand trench lost its corner");
            Require(cut.Done==0 && game.Groups[0].Issued==0,"booking a trench borrowed a squad");
            Until(()=>cut.Dug>=4,"excavator did not reach the first bend");
            var cuts=game.Map.Cuts;
            Require(cut.Dug==4 && cuts.Exists(c=>c.b==bend) && cuts.Exists(c=>c.a==bend) &&
                game.WorkAt(start)==null && game.WorkAt(end)==cut,"excavation cut a corner or left the dug prefix selectable");
            int count=cuts.Count;
            game.Cancel(cut);
            game.Tick();
            Require(cuts.Count==count && force.Works.Count==0,"cancellation changed dug ground");

            var run=force.Yard+new Vector2(18,36);
            var second=run+Vector2.up*7;
            game.Stop(machine);
            Until(()=>machine.Holding,"stop order was not received");
            int estimate=game.BuildSeconds(Works.Trench,6,null,second);
            Require(game.Commission(Works.Trench,run,run+Vector2.right*12)==null &&
                game.Commission(Works.Trench,second,second+Vector2.right*6)==null,"trench queue or work time");
            var first=force.Works[0];
            var next=force.Works[1];
            Require(estimate>0 && game.WorkSeconds(next)==estimate && game.WorkSeconds(first)>estimate,
                "trench preview did not match the queued work");
            var help=new BattleOrder(Request.Help){ Ticket=first.Ticket,Teams=new(){game.Groups[0]} };
            Require(help.Apply(game).Ok,"infantry could not join the trench");
            Until(()=>game.CurrentWork(game.Groups[0])==first && !game.Sections(1)[0].Leader.TravelPending,
                "helpers never arrived");
            for (int i=0;i<Production.TicksPerSecond;i++) game.Tick();
            Require(first.Done==0 && next.Done==0 && first.Helpers==0,"infantry dug without a machine");
            Require(game.Help(first,new[]{machine}),"excavator did not take over");
            Until(()=>first.Excavating && first.Helpers>0,"crew did not help");
            Require(first.Done>0 && next.Done==0,"excavator did two jobs at once");
            var progress=first.Done;
            game.Tick();
            Require(first.Done-progress>Blueprint.Of(Works.Trench).DirectRate*Skirmish.Step,"helpers added no work");
            game.Cancel(first);
            Require(!help.Apply(game).Ok,"cancelled work still accepted helpers");
            Until(()=>next.Dug>0,"excavator did not take the next job");
            game.Cancel(next);

            force.Personnel=5;
            var plot=game.FindSite(force,Works.Bunkhouse,force.Yard,0,24);
            Require(plot.HasValue && game.Commission(Works.Bunkhouse,plot.Value,plot.Value)==null,"missing construction site");
            var site=force.Works[0];
            Until(()=>site.Done>0,"excavator did not begin the bunkhouse");
            float before=site.Done;
            foreach (var p in game.People) p.NextRound=int.MaxValue;
            var enemy=game.StageCheck(-1,Role.Hauler,site.Start+Vector2.up*10);
            game.Tick();
            Require(before>0 && site.Done==before && site.Stalled && site.Contested,"nearby enemy did not pause work");
            enemy.Safe=true;
            game.Tick();
            Require(!site.Stalled && !site.Contested && site.Done>before,"cleared site failed to resume");
            int refund=site.CancellationRefund;
            float balance=force.Supplies;
            int staff=force.Personnel;
            game.Cancel(site);
            game.Cancel(site);
            Require(refund<site.Paid && force.Supplies==balance+refund && force.Personnel==staff+site.Staff && force.Works.Count==0,
                "cancel did not return unspent stores and reserved staff exactly once");

            var at=force.Yard+Vector2.up*100;
            var house=new Structure(game.Map.Structures.Count,"Farm","Station",at,0,3.7f,game.Map.Routes,force.Yard)
                { Integrity=.6f };
            game.Map.Structures.Add(house);
            Require(game.FortifyError(house)!=null,"fortified a distant house without local control");
            var support=game.StageCheck(1,Role.Hauler,at+Vector2.right*15);
            var remote=at+new Vector2(18,4);
            Require(game.Commission(Works.Trench,remote,remote+Vector2.up*6)==null,"could not start a field trench");
            support.Safe=true;
            game.Tick();
            Require(!game.Present(force,remote) && force.Works[0].Done==0 && !force.Works[0].Stalled,
                "a remote field order dug ahead of the excavator or lost its place");
            game.Cancel(force.Works[0]);
            Require(game.Commission(Works.Trench,remote,remote+Vector2.up*6)!=null,"started a new trench without local control");
            support.Safe=false;
            Require(game.Fortify(house)==null,"could not repair without selecting a unit");
            house.PendingDamage=.001f;
            game.Tick();
            Require(force.Works[0].Contested && force.Works[0].Done==0,"repair ignored an incoming hit");
            Until(()=>force.Works.Count==0,"field repair");
            Require(house.Integrity==1 && house.Fortification==1,"repair never resumed");
            Require(game.Adapt(house,Works.Clinic)==null,"could not commission a local conversion");
            var conversion=force.Works[0];
            Until(()=>conversion.Done>0,"conversion");
            before=conversion.Done;
            support.Safe=true;
            game.Sections(1)[machine.Id].Safe=true;
            game.Tick();
            Require(before>0 && conversion.Stalled && !conversion.Contested && conversion.Done==before,
                "losing ground did not pause the conversion");
            balance=force.Supplies;
            staff=force.Personnel;
            int arrivals=force.Inbound.Deliveries, recruits=force.NextRecruits, supplies=force.NextSupplies;
            for (int i=0;i<30*Production.TicksPerSecond;i++) game.Tick();
            if (force.Inbound.Deliveries>arrivals)
            {
                balance+=supplies;
                staff+=recruits;
            }
            Require(force.Works.Count==0 && house.Service==null && force.Personnel==staff+1 &&
                force.Supplies==balance+conversion.CancellationRefund,"abandoned conversion kept its staff or supplies");
        }

        static void Galleries(FieldView.ConstructionKit kit)
        {
            var routes=new Routes();
            foreach (var model in new[]{"Farm","Mill","Hangar"})
            {
                var b=new Structure(2,model,model,new Vector2(210,211),32,4,routes);
                CheckDeck(b.HasTerrace ? kit.Terrace(b,false) : kit.Gallery(b.Floor));
                if (b.HasTerrace) CheckDeck(kit.Terrace(b,true));

                void CheckDeck(Mesh mesh)
                {
                    try
                    {
                        CheckDeckSupport(b,mesh.vertices,mesh.triangles);
                    }
                    finally { Object.DestroyImmediate(mesh); }
                }
            }
        }

        // Horizontal, upward-facing surface at the requested point in model space.
        internal static bool Supports(Vector3[] vertices,int[] indices,Vector2 local,float height,float tolerance=.001f)
        {
            var at=new Vector3(-local.x,height,local.y);
            for (int j=0;j<indices.Length;j+=3)
            {
                var a=vertices[indices[j]];
                var u=vertices[indices[j+1]]-a;
                var v=vertices[indices[j+2]]-a;
                if (Mathf.Abs(a.y-at.y)>tolerance || Mathf.Abs(u.y)+Mathf.Abs(v.y)>.001f) continue;
                var delta=at-a;
                float area=Vector3.Cross(u,v).y;
                if (area<=0) continue;
                float x=Vector3.Cross(delta,v).y, z=Vector3.Cross(u,delta).y;
                if (x>=-.001f && z>=-.001f && x+z<=area+.001f) return true;
            }
            return false;
        }

        internal static void CheckDeckSupport(Structure b,Vector3[] vertices,int[] indices)
        {
            bool Board(Vector2 local,float height) => Supports(vertices,indices,local,b.Floor+height);
            for (int i=0;i<b.Capacity;i++)
                if (b.HasTerrace ? b.IsRoof(i) : b.Storey(i)>0)
                    Require(Board(b.ToLocal(b.Post(i)),b.Storey(i)),b.Model+" unsupported post "+i);
            if (b.HasTerrace)
                Require(!Board(new Vector2(-.26f,.85f),Structure.RoofLevel),b.Model+" deck sealed the stairs");
        }

        static void Model(FieldView.ConstructionKit kit,string model)
        {
            var asset=Resources.Load<GameObject>("Field/Models/"+model);
            Require(asset,"missing "+model);
            var body=Object.Instantiate(asset).transform;
            body.name=model;
            var scale=new Vector3(.73f,1,.73f);
            body.localScale=scale;
            var parts=body.GetComponentsInChildren<Renderer>();
            FieldView.ConstructionKit.Build build=null;
            try
            {
                build=kit.Assemble(body,parts);
                var mesh=build.Mesh;
                build.Show(0);
                Require(Array.TrueForAll(parts,r=>r.enabled==r.name.EndsWith("_Site")),model+" already built at mark-out");
                uint last=0;
                int changes=0;
                for (int step=5;step<=95;step+=5)
                {
                    build.Show(step*.01f);
                    uint count=mesh.GetIndexCount(0);
                    if (count!=last) changes++;
                    last=count;
                }
                Require(changes>=6 && last>0,model+" lacks intermediate courses");
                if (model=="Clinic")
                {
                    var vertices=mesh.vertices;
                    float Top(float progress)
                    {
                        build.Show(progress);
                        float top=0;
                        foreach (int index in mesh.triangles) top=Mathf.Max(top,vertices[index].y);
                        return top;
                    }
                    Require(Top(.4f)<1.5f && Top(.5f)>3 && Top(.95f)>3.3f,"grading, trusses and fly out of sequence");
                }
                build.Show(.65f);
                if (!model.EndsWith("Sign"))
                    Require(Array.Exists(parts,r=>r.enabled && r.name.EndsWith("_Frame")),model+" frame not tied in");
                var hold=mesh.GetIndexCount(0);
                // Another site can reuse the shared buffers while this one is paused.
                if (model=="Bunkhouse") Repair(kit);
                build.Show(.65f);
                Require(hold==mesh.GetIndexCount(0) && body.localScale==scale,model+" changed while paused or resized");
                build.Show(1);
                Require(mesh.GetIndexCount(0)==0 && Array.TrueForAll(parts,
                    r=>r.enabled!=(r.name.EndsWith("_Site") || r.name.EndsWith("_Frame"))),model+" dirty handoff");
            }
            finally
            {
                if (build!=null) Object.DestroyImmediate(build.Mesh);
                Object.DestroyImmediate(body.gameObject);
            }
        }

        static void Repair(FieldView.ConstructionKit kit)
        {
            var house=new Structure(0,"Barn","Repair",new Vector2(40,40),31,5,new Routes()) { Integrity=.2f };
            house.BreakOrigin=Footprint.ToWorld(new Vector2(0,house.Half.y),house.Center,house.Yaw);
            var job=new Assignment { Type=Works.Clinic, Building=house };
            Require(FieldView.ShowWork(job),"conversion shoring hidden on a damaged shell");
            job.Type=Works.Fortify;
            Require(FieldView.ShowWork(job),"repair hidden");
            var root=new GameObject("Repair");
            FieldView.ConstructionKit.Build build=null;
            try
            {
                build=kit.Assemble(root.transform,null,house);
                build.Show(.8f);
                Require(build.Mesh.bounds.center.z>house.Half.y && build.Mesh.GetIndexCount(0)>0 &&
                    house.Integrity==.2f,"shoring on wrong face or changed integrity");
                house.Integrity=0;
                Require(!FieldView.ShowWork(job),"shoring after collapse");
                job.Type=Works.Clinic;
                Require(!FieldView.ShowWork(job),"conversion shoring survived collapse");
            }
            finally
            {
                if (build!=null) Object.DestroyImmediate(build.Mesh);
                Object.DestroyImmediate(root);
            }
        }

        static void DefenceDrafts()
        {
            var layout=Vale.Load();
            layout.props=Array.Empty<Vale.Prop>();
            Array.Clear(layout.levels,0,layout.levels.Length);
            var home=layout.home;
            int width=layout.Size.Width, edge=(int)home.y+9;
            var mask=new byte[width*layout.Size.Height/8];
            for (int y=edge-5;y<edge;y++)
            for (int x=(int)home.x+10;x<(int)home.x+42;x++)
            {
                int cell=y*width+x;
                mask[cell>>3]|=(byte)(1<<(cell&7));
            }
            layout.roads=Convert.ToBase64String(mask);
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
            var start=home+new Vector2(18,20);
            var end=start+Vector2.right*12;
            Require(game.Commission(Works.Trench,start,end)==null,"could not plan a trench for the bank");
            var path=new List<Vector2>();
            void Along(Works type,Vector2 a,Vector2 b,float bank)
            {
                float offset=bank+Blueprint.Of(type).Radius;
                path.Clear();
                path.Add(a+Vector2.up*(offset-.9f));
                path.Add((a+b)*.5f+Vector2.up*(offset-.5f));
                path.Add(b+Vector2.up*(offset-.8f));
                var state=game.LanFingerprint();
                Require(game.FitDefence(type,path,0) && path.Count==2 &&
                    (path[0]-a-Vector2.up*offset).sqrMagnitude<.00001f &&
                    (path[1]-b-Vector2.up*offset).sqrMagnitude<.00001f && game.CheckPath(type,path)==null,
                    type+" did not follow a clear, parallel bank at "+a);
                Require(game.LanFingerprint()==state,"a local defence preview changed network state");
            }
            const float lip=TrenchBanks.LipHalf+TrenchBanks.Spill;
            Along(Works.Wire,start,end,lip);
            game.Cancel(game.Company.Works[^1]);
            game.Map.Excavate(start,end);
            foreach (var type in new[]{Works.Sandbags,Works.Wire,Works.TankTraps}) Along(type,start,end,lip);
            var anchor=path[0];
            var press=anchor-Vector2.up*1.5f;
            path.Clear();
            path.Add(anchor);
            path.Add(press);
            path.Add(press+Vector2.right*4);
            path.Add(press+Vector2.right*8);
            Require(game.FitDefence(Works.TankTraps,path,1) && path.Count==2 && path[0]==anchor &&
                path[^1]==anchor+Vector2.right*8,"resuming a snapped drag turned back into the trench");
            var road=new Vector2(start.x,edge);
            Along(Works.Sandbags,road,road+Vector2.right*12,0);
            var order=new BattleOrder(Request.Commission,value:(int)Works.Sandbags) { Point=path[0], Path=path };
            Require(order.Apply(game).Ok && game.Company.Works[^1].Start==path[0] && game.Company.Works[^1].End==path[^1],
                "the ordered road defence moved from its preview");
            var tip=path[^1];
            Require(game.DefencePoint(Works.Wire,tip+Vector2.right*.4f,tip,out _)==tip,"gap at a planned wall end");
            game.Cancel(game.Company.Works[^1]);
            game.Map.Fence(Works.Wire,tip-Vector2.right*4,tip);
            path.Clear();
            path.Add(tip);
            path.Add(tip+Vector2.right*6);
            Require(game.FitDefence(Works.Wire,path,1) && path[0].x>tip.x && path[0].x-tip.x<1.6f &&
                game.CheckPath(Works.Wire,path)==null,"wire finished under a pin blocked the next leg");

            var post=home+new Vector2(18,38);
            Require(game.Commission(Works.Outpost,post,post)==null,"could not plan the ring");
            Along(Works.Wire,post-Vector2.right*4,post+Vector2.right*4,Skirmish.PostRadius+lip);
            var job=game.Company.Works[^1];
            game.Cancel(job);
            game.Complete(job);
            Along(Works.Wire,post-Vector2.right*4,post+Vector2.right*4,Skirmish.PostRadius+lip);

            path.Clear();
            path.Add(road);
            path.Add(start);
            path.Add(end);
            Require(FieldGame.UndoCorner(path,true) && path.Count==2 && path[^1]==start &&
                FieldGame.UndoCorner(path,false) && path.Count==1 && path[0]==road &&
                FieldGame.UndoCorner(path,false) && path.Count==0 && FieldGame.UndoCorner(path,true) &&
                !FieldGame.UndoCorner(path,false),"undo skipped a bend or trapped the empty tool");
        }
    }
}
