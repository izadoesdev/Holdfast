using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class ConstructionChecks
    {
        public static void Run()
        {
            Excavation();
            HandDigging(Role.Line,Role.Guard);
            HandDigging(Role.Engineer,Role.Engineer);
            GunsInLine();
            GunOnDugLine();
            RingOpens();
            GunEntrances();
            DefenceDrafts();
            var kit=new Blockwork();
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

        // A nest or bunker set on the line of a trench: the trench goes on round behind it, past its door.
        static void GunsInLine()
        {
            var layout=CheckTerrain.Flat();
            foreach (var type in new[]{ Works.MGNest,Works.Bunker })
            foreach (bool finished in new[]{ true,false })
            foreach (float turn in new[]{ 0f,30f })
            {
                var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:900));
                var map=game.Map;
                var f=game.Company;
                var middle=f.Yard+new Vector2(4,34);
                var along=Footprint.ToWorld(Vector2.right,Vector2.zero,turn);
                Vector2 left=middle-along*14, right=middle+along*14;
                string name=$"{type}, {(finished ? "dug" : "planned")}, {turn:F0} degrees";
                Assignment line=null;
                if (finished)
                    for (int i=0;i<28;i++) map.Excavate(left+along*i,left+along*(i+1),1);
                else
                {
                    Require(game.Commission(Works.Trench,left,right)==null,name+": no trench plan");
                    line=f.Works[^1];
                }
                float length=line?.Length ?? 0;
                var spot=game.Settle(type,middle+Vector2.Perpendicular(along)*.8f,turn,null,false,out var yaw,out var landing);
                Require(landing.Attached && (spot-middle).magnitude<.05f && Mathf.Abs(Vector2.Dot(Footprint.ToWorld(Vector2.up,Vector2.zero,yaw),along))<.01f,
                    $"{name}: it did not turn into the line, {spot-middle} {yaw}, {game.Placement(f,type,middle,turn)}");
                var beside=game.Settle(type,middle+Vector2.Perpendicular(along)*4.3f,turn,null,false,out _,out var apart);
                Require(apart.Attached && Battlefield.DistanceToLine(beside,left,right)>3,name+": it can no longer stand in front of the trench");
                Require(game.Commission(type,spot,spot,yaw:yaw)==Skirmish.TrenchInWay,name+": it cut the trench in two");
                var route=new List<Vector2>();
                int metres=game.PreviewAccess(type,spot,yaw,route,out _,out _), before=(int)f.Supplies;
                Require(metres>0,name+": no way round");
                var order=LanStateChecks.Transfer(game,game,new BattleOrder(Request.Commission,value:(int)type){ Point=spot,Yaw=yaw,Connect=true,Path=route });
                var receipt=order.Apply(game);
                Require(receipt.Ok && receipt.Linked && before-f.Supplies==Skirmish.Price(type)+Skirmish.Price(Works.Trench,metres),
                    $"{name}: refused or not at the price shown, {receipt.Error}, {before-f.Supplies}");
                var site=f.Works.Find(w=>w.Type==type);
                if (finished) line=site.Access;
                else Require(f.Works.Count==2 && line.Length>length+4 &&
                    (line.Start==left && line.End==right || line.Start==right && line.End==left),name+": the plan did not go round");
                for (float at=0;at<line.Length;at+=.25f)
                    Require(site.Away(line.Along(at))>TrenchBanks.TopHalf,name+": the way round runs into the nest");
                f.Works.Remove(site);
                game.Complete(site);
                for (int i=1;i<line.Path.Count;i++) map.Excavate(line.Path[i-1],line.Path[i],1);
                var gun=game.Structures[^1];
                Require(gun.LinkedEntrance && !gun.OwnPassage,name+": its door does not open into the trench");
                Require(new TrenchWalk().Plan(map,left+along,right-along,null),name+": nobody can walk past behind it");
                Require(new TrenchWalk().Plan(map,left+along,gun.Door,null),name+": nobody gets in from the trench");
                var guard=game.StageCheck(1,Role.Line,left+along).Leader;
                guard.Position=guard.Previous=left+along;
                Require(guard.Hold(map,gun,1),name+": he could not take a post");
                for (int tick=1;tick<900 && !guard.AtPost;tick++)
                {
                    guard.Previous=guard.Position;
                    guard.Step(map,tick);
                    Require(guard.Inside || TrenchWalk.OnFloor(map,guard.Previous,guard.Position),name+": he climbed out on his way in");
                }
                Require(guard.AtPost,name+": he never got to his post");
                if (type==Works.MGNest && finished)
                    Require(game.Placement(f,Works.Bunker,spot,yaw,nest:gun)==null,name+": it cannot become a bunker, "+game.Placement(f,Works.Bunker,spot,yaw,nest:gun));
            }
        }

        // A nest on a line that a squad or the excavator is to dig, before and after the first metres.
        static void GunOnDugLine()
        {
            foreach (bool byHand in new[]{ true,false })
            foreach (bool begun in new[]{ false,true })
            {
                var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,supplies:900));
                game.StageEncounter(0);
                var f=game.Company;
                var middle=f.Yard+new Vector2(4,34);
                Vector2 left=middle-Vector2.right*14, right=middle+Vector2.right*14;
                string name=$"{(byHand ? "squad" : "excavator")}, {(begun ? "begun" : "planned")}";
                var crews=byHand ? new List<Group>{ game.Groups[game.StageCheck(1,Role.Line,left-Vector2.up*3).Id] } : null;
                Require(game.Commission(Works.Trench,left,new List<Vector2>{ left,right },0,crews)==null,name+": no trench plan");
                var line=f.Works[^1];
                if (begun) Require(game.Wait(()=>line.Metres>2,120),name+": nobody began");
                else game.AdvanceUntil(100,()=>line.Faces.Count>0);
                var spot=game.Settle(Works.MGNest,middle+Vector2.up*.8f,0,null,false,out var yaw,out _);
                var route=new List<Vector2>();
                bool open=game.PreviewAccess(Works.MGNest,spot,yaw,route,out _,out _)>0;
                if (byHand && begun)
                {
                    Require(game.Commission(Works.MGNest,middle,middle)!=null && Battlefield.DistanceToLine(spot,left,right)>3,
                        name+": a nest moved a trench that is open in several places");
                    Require(game.Wait(()=>!f.Works.Contains(line),400),name+": it was never dug");
                    spot=game.Settle(Works.MGNest,middle+Vector2.up*.8f,0,null,false,out yaw,out _);
                    Require(game.PreviewAccess(Works.MGNest,spot,yaw,route,out _,out _)>0,name+": no nest on it once it was dug");
                    continue;
                }
                float dug=line.Metres;
                Require(open && new BattleOrder(Request.Commission,value:(int)Works.MGNest){ Point=spot,Yaw=yaw,Connect=true,Path=route }.Apply(game).Ok,name+": no nest on it");
                Require(line.Length>28 && Mathf.Abs(line.Metres-dug)<.01f && line.Faces.TrueForAll(face=>face.To<=line.Length),name+": what was dug got lost");
                var site=f.Works.Find(w=>w.Type==Works.MGNest);
                f.Works.Remove(site);
                game.Complete(site);
                Require(game.Wait(()=>!f.Works.Contains(line),600),$"{name}: never finished, {line.Progress:P0}");
                Require(new TrenchWalk().Plan(game.Map,left+Vector2.right,right-Vector2.right,null),name+": nobody can walk past behind it");
            }
        }

        // A trench that reaches an outpost's ring opens into it, whichever of the two is ordered and finished first.
        static void RingOpens()
        {
            var layout=CheckTerrain.Flat();
            foreach (var first in new[]{ "dug","planned","post" })
            foreach (float turn in new[]{ 0f,40f,90f,300f })
            {
                var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:900));
                var map=game.Map;
                var f=game.Company;
                var post=f.Yard+new Vector2(4,30);
                var way=Footprint.ToWorld(Vector2.up,Vector2.zero,turn);
                string name=$"trench {turn:F0} degrees, {first} first";
                // The player points at the ring and at the end of the trench, not at the exact spot.
                Vector2 near=post+way*(Skirmish.PostRadius+1.3f), far=post+way*17;
                Assignment line=null;
                void Plan(Vector2 a,Vector2 b)
                {
                    var error=game.Commission(Works.Trench,a,b);
                    Require(error==null,$"{name}: no trench plan, {error}");
                    line=f.Works.FindLast(w=>w.Type==Works.Trench);
                }
                void DigLine() { for (int i=1;i<line.Path.Count;i++) map.Excavate(line.Path[i-1],line.Path[i],1); }
                if (first=="dug") for (int i=0;i<15;i++) map.Excavate(Vector2.Lerp(far,near,i/15f),Vector2.Lerp(far,near,(i+1)/15f),1);
                else if (first=="planned") Plan(far,near);
                if (first!="post") post=game.Settle(Works.Outpost,post,0,null,false,out _,out _);
                game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=post,End=post });
                if (first=="post") Plan(far,near);
                if (line!=null) DigLine();
                var hub=map.TrenchHubs[^1];
                Require(hub.Plan.Ring && new TrenchWalk().Plan(map,far,hub.Sill(0),null),$"{name}: nobody gets from the trench into the ring");
            }
        }

        static void GunEntrances()
        {
            var layout=CheckTerrain.Flat();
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
                    Require(gun.LinkedEntrance==(type==Works.Bunker) && gun.OwnPassage==gun.LinkedEntrance,
                        "an open pit was cut off or a bunker has no way down");
                    if (gun.OwnPassage) WayDown(game,gun,new TrenchHub(plan,center,90,1,host:gun));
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
                Require(order.Apply(game).Ok && game.Company.Supplies==cost-1 && game.WorkAt(center) is { Funded:false },
                    "an upgrade it could not pay for yet did not wait for its supplies");
                game.Cancel(game.WorkAt(center));
                Require(game.Company.Supplies==cost-1 && game.WorkAt(center)==null,"cancelling an unpaid upgrade cost something");
                game.Company.Supplies=cost;
                var result=order.Apply(game);
                var job=game.WorkAt(center);
                var (earth,manHours,_)=bunker.Effort(0,gun);
                Require(result.Ok && job is { Hardening:true } && job.Building==gun &&
                    earth+plan.Earth==bunker.Earth && manHours+plan.ManHours==bunker.ManHours &&
                    game.Company.Supplies==0 && game.Company.Personnel==staff,"linked upgrade failed / "+result.Error);
                game.Company.Supplies=cost;
                Require(!order.Apply(game).Ok && game.Company.Supplies==cost,"duplicate upgrade charged twice");
                job.Done=.5f;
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

        // Nobody on the way in may stand under the ground around them, and the flight
        // out of the passage may not have a step taller than a knee.
        static void WayDown(Skirmish game,Structure bunker,TrenchHub hub)
        {
            var map=game.Map;
            var outward=hub.Normal(0);
            Require(map.Elevation(bunker.Door)<=map.Natural(bunker.Door)+bunker.DoorLift+bunker.Floor+.12f,
                "the crew stands under the floor of its own passage");
            float last=map.Elevation(hub.Port(0));
            for (float d=.1f;d<=Battlefield.StairTop+.4f;d+=.1f)
            {
                float height=map.Elevation(hub.Port(0)+outward*d);
                Require(Mathf.Abs(height-last)<.13f,$"a {height-last:F2} m drop {d:F1} m behind the bunker's door");
                last=height;
            }
            Require(Mathf.Abs(last-map.Natural(hub.Port(0)+outward*(Battlefield.StairTop+.4f)))<.25f,"the stairs end below ground");
        }

        static void HandDigging(Role diggers,Role garrison)
        {
            // What one of them needs for a metre.
            static int Metre(Role role) =>
                Mathf.CeilToInt(Laws.WorkSeconds(Battlefield.TrenchEarth,0,0,Laws.Hands(role))*Production.TicksPerSecond);
            var layout=CheckTerrain.Flat();
            (Skirmish game,Section team,Group group,Assignment job) Begin(float length,bool beyondSupply=false)
            {
                var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
                var start=game.Company.Yard+new Vector2(18,20);
                if (beyondSupply) start+=Vector2.up*game.Company.ResupplyReach;
                var (team,group)=game.Stage(1,diggers,start-Vector2.up*6);
                game.People.HoldShots();
                var order=new BattleOrder(Request.Commission,value:(int)Works.Trench)
                    { Teams=new(){group}, Point=start, Path=new(){start,start+Vector2.right*length} };
                Require(order.Apply(game).Ok,"a squad on open ground could not dig a trench");
                return (game,team,group,game.Company.Works[0]);
            }
            static List<TrenchBanks.Cut> Lined(Skirmish game,Assignment job) => game.Map.Banks.Batches.SelectMany(batch=>batch.Cuts)
                .Where(cut=>Battlefield.DistanceToLine(cut.Mid,job.Start,job.End)<.1f).ToList();
            bool Floor(Skirmish game,Vector2 at) => game.Map.CutWeight(at)>=Battlefield.TrenchFloor;

            var (game,team,group,job)=Begin(18);
            int hands=Mathf.Min(team.People.Length,Mathf.FloorToInt(18/1.52f));
            Require(game.AdvanceUntil(600,()=>job.Helpers==hands),$"{job.Helpers} of {hands} {diggers} came to dig");
            var working=team.People.Where(p=>p.Duty==Duty.Working).ToList();
            Require(working.All(p=>working.All(q=>p==q || Vector2.Distance(p.Position,q.Position)>1)) &&
                job.Faces.Count==hands && job.Faces.All(face=>face.To-face.From>=1.52f),"diggers crowded one place");
            Require(game.CurrentWork(game.Groups[3])!=job,"hand digging sent for a machine");
            var exposed=job.Faces[0];
            double dug=exposed.Share;
            float progress=job.Done;
            exposed.Hand.Suppress(job.Start+Vector2.up,0,game.Ticks);
            game.Tick();
            Require(exposed.Share==dug && job.Done>progress && !job.Contested,"one digger under fire stopped the rest or kept digging");
            // Halfway down it hides a man who lies or kneels, but it is no trench floor yet.
            bool Half(Face face) => face.Layer>=Battlefield.Layers/2;
            Require(game.AdvanceUntil(Metre(diggers),()=>job.Faces.Count(Half)>1) && job.Dug==0 &&
                job.Faces.Where(Half).All(face=>game.Map.Sheltered(job.Along(face.From+.3f)) && !Floor(game,job.Along(face.From+.3f))),
                "a half-dug metre gives no cover, or all of it");
            Require(game.AdvanceUntil(Metre(diggers),()=>job.Faces.Count(face=>face.Open>face.From)>1) &&
                working.Any(p=>p.Fatigue>0),"the stretches did not open side by side");
            Require(group.DescribeActivity(out var detail)==group.Task && detail==Group.ActivityDetail.HandWork,
                "diggers still reported travelling to the site");
            var enemy=game.StageCheck(-1,Role.Tank,job.Along(9)+Vector2.up*5);
            enemy.HoldFire=true;
            game.People.HoldShots();
            game.AdvanceUntil(400,()=>job.Contested);
            float before=job.Done;
            game.Tick();
            Require(job.Contested && job.Done==before,"digging continued under attack");
            enemy.Safe=true;
            Require(game.AdvanceUntil(400,()=>job.Done!=before) && job.Done>before && !job.Stalled,"diggers never resumed");
            var open=job.Faces.Where(face=>face.Open>face.From).Select(face=>job.Along(face.From+.3f)).ToList();
            var closed=job.Faces.Where(face=>face.Open<face.To-1.9f).Select(face=>job.Along(face.To-.9f)).ToList();
            game.Cancel(job);
            Require(team.Work==null && open.Count>1 && closed.Count>1 && open.All(at=>Floor(game,at)) && !closed.Any(at=>Floor(game,at)) && Lined(game,job).Count>1,
                "cancellation lost dug cover or completed the uncut run");

            // One is hit and another is called away. The rest finish the line, meet and man it without a new order.
            (game,team,group,job)=Begin(9);
            hands=Mathf.Min(team.People.Length,Mathf.FloorToInt(9/1.52f));
            Require(game.AdvanceUntil(600,()=>job.Helpers==hands),"the second party never began");
            var hit=job.Faces[1].Hand;
            hit.Wound(true,game.Ticks,99);
            int issued=group.Issued;
            Require(!hit.Mobile && game.Wait(()=>!game.Company.Works.Contains(job),240),
                $"a casualty ended the digging at {job.Progress:P0}, "+string.Join(", ",team.People.Select(p=>$"{p.Health} {p.Duty} {job.FaceOf(p)?.From:F1} at {p.Position-job.Start} for {p.Goal-job.Start}")));
            for (float at=0;at<=9;at+=.25f) Require(Floor(game,job.Along(at)),$"the stretches left a gap at {at} m");
            var lined=Lined(game,job);
            Require(game.Map.Cuts.Count>=9 && lined.Count==game.Map.Cuts.Count && lined.All(cut=>cut.Run==lined[0].Run) &&
                lined[0].Run[0]==job.Start && lined[0].Run[^1]==job.End,"the stretches got no banks where they met");
            Require(group.Issued>issued && game.Wait(()=>team.People.Count(p=>p.Mobile && p.InTrench)>=hands-1,40),
                $"{team.People.Count(p=>p.InTrench)} manned the trench they had dug");

            // One lies where the digging goes on. While the others are wounded too, an excavator is called and they keep the job.
            // Outside the yard a replacement cannot take the fallen man's slot and remove him from the field.
            (game,team,group,job)=Begin(9,beyondSupply:true);
            Require(game.AdvanceUntil(600,()=>job.Helpers==hands),"the fourth party never began");
            var fallen=job.Faces[0].Hand;
            // A casualty rescued by the yard medic can return to his own stretch before anyone else is free.
            fallen.Die(game.Map,game.Ticks);
            Require(game.AdvanceUntil(60*Production.TicksPerSecond,()=>job.Faces[0].Hand is { Duty:Duty.Working } next && next!=fallen) &&
                game.PersonIndex(fallen.Key)>=0 && fallen.Lying &&
                // Bodies push apart to exactly a body's gap. A millimetre is left for the rounding of that.
                Skirmish.FromBody(job.Faces[0].Hand.Position-fallen.Position,fallen.Facing).magnitude>Skirmish.BodyGap-.001f,
                "nobody dug on beside a fallen comrade");
            foreach (var p in team.People) if (p.Mobile) p.Wound(false,game.Ticks);
            game.Tick();
            Require(job.Helpers==0 && job.Builders==null && team.Work==job && game.Wait(()=>job.Bucket>0,240) &&
                game.Wait(()=>!game.Company.Works.Contains(job),60),"a wounded squad's trench was left unfinished");

            // Another squad joins, and an excavator takes over where the line begins.
            (game,team,group,job)=Begin(30);
            var more=game.Groups[game.StageCheck(1,Role.Line,job.Along(20)+Vector2.up*8).Id];
            Require(game.AdvanceUntil(600,()=>job.Helpers==team.People.Length),"the third party never began");
            int alone=game.WorkSeconds(job), both=game.WorkSeconds(job,more);
            Require(both<alone && game.HelpError(job,new[]{more})==null && game.Help(job,new[]{more})==null &&
                game.AdvanceUntil(600,()=>job.Helpers==team.People.Length+more.Reports.Length),$"{job.Helpers} dig after a second squad came");
            // From its first bucket the machine has what is left done by the law. A backhoe also has to come about once, which
            // takes it up to 20 s on a line where nobody else is.
            const int about=20;
            Require(game.Help(job,new[]{game.Groups[3]})==null && game.Wait(()=>job.Bucket>0,90) && job.FirstFace.Hand==null,
                "the machine never took over the first stretch");
            int left=game.WorkSeconds(job);
            Require(game.WorkEta(job)==left && left*Laws.RunTransition>=job.Faces.Last(f=>!job.Finished(f)).To-job.Metres,
                "the time left omitted travel over the stretches already dug by hand");
            Require(game.Wait(()=>!game.Company.Works.Contains(job),left+about),"machine and squads got in each other's way");

            game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
            var center=game.Company.Yard+new Vector2(18,38);
            game.Complete(new Assignment { Type=Works.Outpost,Side=1,Start=center,End=center });
            var ring=game.Structures[^1];
            foreach (bool destroyed in new[]{false,true})
            {
                var (watch,report)=destroyed ? (game.Sections(1)[game.Groups[^1].Id],game.Groups[^1]) : game.Stage(1,garrison,ring.Door);
                if (!destroyed) Require(game.Garrison(report,ring),"could not assign a ring watch");
                Require(game.AdvanceUntil(2400,()=>watch.People.All(p=>p.AtPost)),"the watch did not return to the ring");
                var side=destroyed ? Vector2.left : Vector2.right;
                var order=new BattleOrder(Request.Commission,value:(int)Works.Trench)
                    { Teams=new(){report}, Point=center, Path=new(){center,center+side*(destroyed ? 18 : 12)} };
                Require(order.Apply(game).Ok,"could not extend an occupied outpost");
                var wing=game.Company.Works[0];
                Require(game.AdvanceUntil(600+2*Metre(garrison),()=>wing.Dug>0) && watch.People.Any(p=>p.Duty==Duty.Working && !p.Inside) &&
                    watch.Garrison==ring && report.Target==ring.Id,$"working party lost the watch or never left the ring, {wing.Helpers} at work, {wing.Dug} m");
                if (!destroyed) Require(game.Wait(()=>!game.Company.Works.Contains(wing),240) && watch.Garrison==ring,"the wing was never finished");
                else
                {
                    ring.Integrity=0;
                    game.Tick();
                    Require(watch.Work==null && watch.Garrison==null && !wing.Faces.Exists(face=>face.Hand!=null),
                        "destroyed outpost retained a digging party");
                }
            }
        }

        static void Excavation()
        {
            var layout=CheckTerrain.Flat();
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,supplies:300));
            var force=game.Company;
            var machine=game.Groups[3];
            void Until(Func<bool> done,string action,int seconds=90) => Require(game.Wait(done,seconds),
                $"{action} / excavator {machine.Position} to {machine.Destination} / {machine.Activity}");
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
            float clearance=blocker.Plan.Depth*.5f+Blueprint.Of(Works.Trench).Radius;
            float length=Vector2.Distance(approach[0],bend);
            float sample=length/Skirmish.LineSteps(length);
            float firstHit=Mathf.Floor(clearance/sample)*sample;
            Require(game.InspectLine(Works.Trench,approach,flags,hits)!=null && hits.Count==2 &&
                hits[0].leg==1 && hits[0].point==bend+Vector2.up*firstHit && hits[1].leg==2 && hits[1].point==bend,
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
            Until(()=>first.Helpers==game.Groups[0].Reports.Length,"infantry sent to a trench waited for the machine",10);
            Require(first.Done>0 && next.Done==0 && first.Bucket==0,"the machine dug after a stop order");
            Require(game.HelpError(first,new[]{machine})==null && game.Help(first,new[]{machine})==null,"excavator did not take over");
            Until(()=>first.Bucket>0 && first.Helpers>0,"crew did not help");
            Require(first.Done>0 && next.Done==0,"excavator did two jobs at once");
            double progress=first.Completed;
            game.Tick();
            float law=Laws.WorkSeconds(12*Battlefield.TrenchEarth,0,force.Excavator.Bucket,first.Helpers,1,12/Laws.RunTransition);
            Require(System.Math.Abs((first.Completed-progress)*law/Skirmish.Step-1)<.0005,
                $"machine and {first.Helpers} helpers went on at {(first.Completed-progress)*law/Skirmish.Step:P1} of the law");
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
            var truck=game.StageCheck(-1,Role.Hauler,site.Start+Vector2.up*10);
            Until(()=>game.Headquarters.Contacts.ContainsKey(truck.Leader.Key),"nobody reported the truck at the site");
            before=site.Done;
            game.Tick();
            Require(before>0 && site.Done>before && !site.Contested,"work stopped for an unarmed truck");
            truck.Safe=true;
            var enemy=game.StageCheck(-1,Role.Tank,site.Start+Vector2.up*10);
            enemy.HoldFire=true;
            enemy.People.HoldShots();
            before=site.Done;
            game.Tick();
            Require(site.Done>before && !site.Contested,"work stopped for an enemy nobody had reported");
            Until(()=>site.Contested,"nobody reported the enemy at the site");
            before=site.Done;
            // However long he stays, only the player gives the building up.
            for (int i=0;i<=Production.RefundSeconds*Production.TicksPerSecond;i++) game.Tick();
            Require(site.Done==before && site.Stalled && force.Works.Contains(site),"a reported enemy did not pause the work, or cost the building");
            enemy.Safe=true;
            Until(()=>site.Done>before,"cleared site failed to resume",20);
            Require(!site.Stalled && !site.Contested,"cleared site still marked as contested");
            int refund=site.CancellationRefund;
            float balance=force.Supplies;
            int staff=force.Personnel;
            game.Cancel(site);
            game.Cancel(site);
            Require(refund<site.Paid && force.Supplies==balance+refund && force.Personnel==staff+site.Staff && force.Works.Count==0,
                "cancel did not return unspent stores and reserved staff exactly once");

            Require(game.Commission(Works.Bunkhouse,plot.Value,plot.Value)==null,"could not plan the site again");
            var late=force.Works[0];
            Until(()=>late.Done>0,"excavator did not come back to the site");
            game.Complete(new Assignment { Type=Works.Bunkhouse,Side=-1,Start=late.Start,End=late.Start,Yaw=late.Yaw });
            late.Done=.999f;
            balance=force.Supplies;
            Until(()=>!force.Works.Contains(late),"the second building on one plot never gave up");
            Require(force.Supplies>=balance+late.Paid,"a building that lost its ground kept the supplies");

            var at=force.Yard+Vector2.up*100;
            var house=new Structure(game.Map.Structures.Count,"Farm","Station",at,0,3.7f,game.Map.Routes,force.Yard)
                { Integrity=.6f };
            game.Map.Structures.Add(house);
            var remote=at+new Vector2(18,4);
            Require(game.Commission(Works.Trench,remote,remote+Vector2.up*6)==null,"could not start a field trench");
            game.Tick();
            Require(force.Works[0].Done==0 && !force.Works[0].Stalled,
                "a remote field order dug ahead of the excavator or lost its place");
            var log=game.Desk(1).History;
            int logged=log.Count;
            game.Cancel(force.Works[0]);
            Require(log.Count==logged,"the player's own cancel was logged as a loss");
            Require(game.Refit(house,Works.Fortify).Error==null,"could not repair without selecting a unit");
            house.PendingDamage=.001f;
            game.Tick();
            Require(force.Works[0].Contested && force.Works[0].Done==0,"repair ignored an incoming hit");
            Until(()=>force.Works.Count==0,"field repair",90+game.WorkSeconds(force.Works[0]));
            Require(house.Integrity==1 && house.Fortification==1,"repair never resumed");
            Require(game.Refit(house,Works.Clinic).Error==null,"could not commission a local conversion");
            var conversion=force.Works[0];
            Until(()=>conversion.Done>0,"conversion");
            // Nobody has to stand by: the machine alone finishes it.
            Until(()=>house.Service!=null,"the conversion away from the base",30+game.WorkSeconds(conversion));
            Require(force.Works.Count==0 && house.Service.Type==Works.Clinic,"the conversion was given up");

            // A job the battle calls off stays in the log with its place.
            var barn=new Structure(game.Map.Structures.Count,"Farm","Barn",at+Vector2.left*40,0,3.7f,game.Map.Routes,force.Yard)
                { Integrity=.6f };
            game.Map.Structures.Add(barn);
            Require(game.Refit(barn,Works.Fortify).Error==null,"could not order the barn repaired");
            var doomed=force.Works[0];
            barn.Integrity=0;
            game.Collapse(barn);
            game.Tick();
            bool told=false;
            foreach (var line in log)
                told|=line.Kind==DeskUpdate.Interrupted && line.Text.StartsWith(doomed.Plan.Name+" cancelled") && line.Position==doomed.Start;
            Require(force.Works.Count==0 && told,"a building called off by the battle left no line in the log");
        }

        static void Galleries(Blockwork kit)
        {
            var routes=new Routes();
            foreach (var model in new[]{"Farm","Mill","Hangar"})
            {
                var b=new Structure(2,model,model,new Vector2(210,211),32,4,routes);
                CheckDeck(b.HasTerrace ? FieldView.HouseParts.Terrace(kit,b,FieldView.Deck.Whole) : FieldView.HouseParts.Gallery(kit,b.Floor));
                if (b.HasTerrace) CheckDeck(FieldView.HouseParts.Terrace(kit,b,FieldView.Deck.Broken));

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
                Require(!Board(new Vector2(-.26f,.85f),b.RoofLevel),b.Model+" deck sealed the stairs");
        }

        static void Model(Blockwork kit,string model)
        {
            var asset=Resources.Load<GameObject>("Field/Models/"+model);
            Require(asset,"missing "+model);
            var body=Object.Instantiate(asset).transform;
            body.name=model;
            var scale=new Vector3(.73f,1,.73f);
            body.localScale=scale;
            var parts=body.GetComponentsInChildren<Renderer>();
            FieldView.CourseMesh build=null;
            try
            {
                build=FieldView.SiteCourses.Assemble(kit,body,parts);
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

        static void Repair(Blockwork kit)
        {
            var house=new Structure(0,"Barn","Repair",new Vector2(40,40),31,5,new Routes()) { Integrity=.2f };
            house.BreakOrigin=Footprint.ToWorld(new Vector2(0,house.Half.y),house.Center,house.Yaw);
            var job=new Assignment { Type=Works.Clinic, Building=house };
            Require(FieldView.ShowWork(job),"conversion shoring hidden on a damaged shell");
            job.Type=Works.Fortify;
            Require(FieldView.ShowWork(job),"repair hidden");
            var root=new GameObject("Repair");
            FieldView.CourseMesh build=null;
            try
            {
                build=FieldView.SiteCourses.Assemble(kit,root.transform,null,house);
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
            var layout=CheckTerrain.Flat();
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
            Require(game.DefencePoint(Works.Wire,tip+Vector2.right*.4f,out _)==tip,"gap at a planned wall end");
            game.Cancel(game.Company.Works[^1]);
            game.Map.Fence(Works.Wire,tip-Vector2.right*4,tip);
            path.Clear();
            path.Add(tip);
            path.Add(tip+Vector2.right*6);
            Require(game.FitDefence(Works.Wire,path,1) && path[0]==tip && game.CheckPath(Works.Wire,path)==null,
                "wire finished under a pin left a gap before the next leg");
            var side=tip-Vector2.right*2;
            Require(game.DefencePoint(Works.Sandbags,side+Vector2.up*.6f,out _)==side && game.CheckPath(Works.Sandbags,
                new List<Vector2>{side,side+Vector2.up*5})==null,"a wall drawn to the side of another did not close against it");
            Require(game.DefenceJoin(Works.Sandbags,side) is { Name:"Wire", Planned:false } &&
                !game.DefenceJoin(Works.Sandbags,side+Vector2.up*3).Attached,"a joined end did not name the wall it meets");

            var post=home+new Vector2(18,38);
            Require(game.Commission(Works.Outpost,post,post)==null,"could not plan the ring");
            Along(Works.Wire,post-Vector2.right*4,post+Vector2.right*4,Skirmish.PostRadius+lip);
            var job=game.Company.Works[^1];
            Require(game.DefenceJoin(Works.Wire,path[0]) is { Name:"Outpost", Planned:true },"a planned outpost was not named");
            game.Cancel(job);
            game.Complete(job);
            Require(game.DefenceJoin(Works.Wire,path[0]) is { Name:"Outpost", Planned:false },"a finished outpost was not named");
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
