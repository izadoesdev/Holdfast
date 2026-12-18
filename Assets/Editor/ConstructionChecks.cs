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
            Require(game.InspectLine(Works.Trench,new List<Vector2> { start,start+Vector2.right },flags,hits)!=null &&
                hits.Count==0,"short trench draft invented a ground obstruction");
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
            Require(cut.Path.Count==3 && cut.Path[1]==bend && game.DirectBuildSeconds(Works.Trench,20)==10,
                "freehand corner or digging rate changed");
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
            Require(game.Commission(Works.Trench,run,run+Vector2.right*12)==null &&
                game.BuildSeconds(Works.Trench,6,null,second)==3 &&
                game.Commission(Works.Trench,second,second+Vector2.right*6)==null,"trench queue or work time");
            var first=force.Works[0];
            var next=force.Works[1];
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
            Require(!FieldView.ShowWork(job),"conversion on a ruined shell");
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
            }
            finally
            {
                if (build!=null) Object.DestroyImmediate(build.Mesh);
                Object.DestroyImmediate(root);
            }
        }
    }
}
