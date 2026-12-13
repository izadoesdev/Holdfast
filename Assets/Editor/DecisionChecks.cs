using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class DecisionChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        public static void Run()
        {
            var vale=Vale.Load();
            var field=new Battlefield(vale);
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            var teams=new Section[5];
            for (int i=0;i<teams.Length;++i)
            {
                teams[i]=new Section(i,-1,Role.Line,"Test "+i,home,-1,field,i*100);
                reports.Register(teams[i]);
            }
            void Refresh(int tick)
            {
                foreach (var team in teams) reports.Receive(new RollCall(team,tick),tick);
            }
            Refresh(1);
            var first=home+Vector2.right*100;
            var second=home+Vector2.up*100;
            reports.BaseReport(1,second,true,1);
            reports.BaseReport(0,first,true,1);
            var ai=new Commander(own,vale.relays);
            var cash=own.Supplies;
            int staff=own.Personnel;
            ai.Think(reports,1);
            Require(ai.Attacks==1 && Vector2.Distance(ai.Approaches[0],first)<41,"Unstable site tie");
            ai.Think(reports,101);
            Require(!ai.Orders.Exists(d=>d.Group>=0),"Repeated unchanged orders");
            for (int tick=201;tick<=2401;tick+=100)
            {
                Refresh(tick);
                ai.Think(reports,tick);
            }
            Require(ai.Attacks==2 && Vector2.Distance(ai.Approaches[0],second)<41,"Stalled choice not rotated");
            reports.BaseReport(1,second,false,2501);
            Refresh(2501);
            ai.Think(reports,2501);
            Require(!ai.Orders.Exists(d=>d.Reason=="Fall back"),"Completed objective counted as failure");
            Refresh(3401);
            ai.Think(reports,3401);
            Require(ai.Attacks==3 && Vector2.Distance(ai.Approaches[0],first)<41,"Failed site never reconsidered");
            Require(own.Supplies==cash && own.Personnel==staff && own.Queue.Count==0,"Planning spent resources");

            var depleted=teams[4];
            for (int i=depleted.People.Length/2;i<depleted.People.Length;++i)
            {
                depleted.People[i].Health=Condition.Dead;
                depleted.LocalReports[i]=new PersonReport(depleted.People[i],3501);
            }
            Refresh(3501);
            var fresh=new Commander(own,vale.relays);
            fresh.Think(reports,3501);
            Require(fresh.Attacks==0 && fresh.Orders.Exists(d=>d.Group==4 && d.Reason=="Recover and resupply"),
                "Vacancies ignored in readiness");
            reports.Units[3].Issued++;
            fresh.Think(reports,3601);
            Require(!fresh.Orders.Exists(d=>d.Group==3 || d.Group==4),"Pending or recovering group reordered");
            fresh.Think(reports,16001);
            Require(fresh.Attacks==0,"Expired roll calls started a new commitment");
            Refresh(16101);
            reports.Units[2].Issued++;
            fresh.Think(reports,16101);
            Require(fresh.Attacks==1 && fresh.Orders.FindAll(d=>d.Reason=="Form up").Count==2 &&
                !fresh.Orders.Exists(d=>d.Group>=2 && d.Reason=="Form up"),
                "Small late roster stalled or reused unavailable groups");
            MixedRoster(vale,field);
            ObjectiveCosts(vale,field);
            LocalObjectives(vale,field);
            NormalProgression(vale);
            Debug.Log("Commander decision checks passed");
        }

        static void ObjectiveCosts(Vale vale,Battlefield field)
        {
            const int tick=701;
            var home=vale.home;
            var near=home+Vector2.right*90;
            var other=home+Vector2.up*100;
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            for (int i=0;i<5;++i)
            {
                var team=new Section(i,-1,Role.Line,"Team "+i,home,-1,field,100*i);
                reports.Register(team);
                reports.Receive(new RollCall(team,tick),tick);
            }
            reports.BaseReport(0,near,true,tick);
            reports.BaseReport(1,other,true,tick);
            Commander Start()
            {
                var ai=new Commander(own,vale.relays);
                ai.Think(reports,tick);
                return ai;
            }
            bool Chose(Commander ai,Vector2 point) => ai.Approaches.Count==1 &&
                Vector2.Distance(ai.Approaches[0],point)<41;

            reports.Receive(new Sighting(42,tick-500,"Test",near,Vector2.left,Role.Line),tick);
            Require(Chose(Start(),near),"Old sighting outweighed the shorter trip");
            reports.Receive(new Sighting(42,tick,"Test",near,Vector2.left,Role.Line),tick);
            var committed=Start();
            Require(Chose(committed,other),"Fresh local pressure ignored");
            own.Supplies=0;
            Require(Chose(Start(),near),"Low stock did not favour the shorter trip");
            reports.Receive(new Sighting(42,tick+100,"Test",other,Vector2.left,Role.Line),tick+100);
            committed.Think(reports,tick+100);
            Require(Chose(committed,other) && committed.Attacks==1 && !committed.Orders.Exists(d=>d.Group>=0),
                "Changed costs interrupted an active leg");

            own.Supplies=100;
            var stalled=new Commander(own,vale.relays);
            void At(int time)
            {
                foreach (var g in reports.Units) g.ReportedAt=time;
                stalled.Think(reports,time);
            }
            At(tick+100);
            Require(Chose(stalled,near),"Moved report left pressure at the old location");
            At(tick+200);
            At(tick+1600);
            At(tick+3500);
            Require(stalled.Attacks==2 && Chose(stalled,other),
                "Just-reopened failed objective beat a comparable alternative");
        }

        static void LocalObjectives(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var far=Battlefield.Mirror(home);
            var reports=new CommandPost();
            var own=new Force(-1,home,"Test",0) { Supplies=400, Personnel=40 };
            for (int i=0;i<5;++i)
            {
                var team=new Section(i,-1,Role.Line,"Team "+i,home,-1,field,100*i);
                reports.Register(team);
                reports.Receive(new RollCall(team,1),1);
            }
            reports.BaseReport(0,far,true,1);
            var structures=new System.Collections.Generic.List<Structure>();
            var ai=new Commander(own,vale.relays,structures);
            ai.Think(reports,1);
            var pair=ai.Orders.FindAll(d=>d.Reason=="Form up");
            Require(pair.Count==2 && pair.TrueForAll(d=>Vector2.Distance(d.Point,home)<55),
                "Known main base bypassed the first checkpoint");
            foreach (var d in pair) reports.Units[d.Group].Position=d.Point;
            var local=pair[0].Point+Vector2.up*20;
            reports.Receive(new Sighting(42,201,"Test",local,Vector2.left,Role.Line),201);
            ai.Think(reports,201);
            Require(ai.Orders.Exists(d=>d.Reason=="Contest nearby ground" && d.Point==local),
                "Walked past a current report");
            reports.Receive(new Sighting(42,301,"Test",local+Vector2.right*15,Vector2.left,Role.Line),301);
            ai.Think(reports,301);
            Require(!ai.Orders.Exists(d=>d.Reason=="Contest nearby ground" && d.Point!=local),
                "A moving contact changed the commitment");
            void Refresh(int tick)
            {
                foreach (var g in reports.Units) g.ReportedAt=tick;
                ai.Think(reports,tick);
            }
            Refresh(1001);
            var advance=ai.Orders.FindAll(d=>d.Reason=="Attack");
            Require(advance.Count==2,"Expired report blocked checkpoint progress");
            foreach (var d in advance) reports.Units[d.Group].Position=d.Point;
            Refresh(1201);
            Refresh(1301);
            var post=ai.Orders.Find(d=>d.Kind==Directive.Build && d.Type==Works.Watchtower);
            Require(post.Kind==Directive.Build && Vector2.Distance(post.Point,advance[0].Point)<25,
                "No local construction order after arrival");
            ai.Placed(true);
            Refresh(1701);
            Require(ai.Secured==0,"Placement counted as finished construction");
            structures.Add(new Structure(0,"Watchtower","Test",post.Point,0,2,field.Routes,home){BuiltBy=-1});
            Refresh(1801);
            Require(ai.Secured==1 && ai.Attacks==2,"Completed stop did not release the next leg");
            var nearby=new Structure(1,"Bunker","Nearby",advance[0].Point+Vector2.right*20,
                0,3,field.Routes,home){BuiltBy=1};
            structures.Add(nearby);
            Refresh(2001);
            Require(ai.Orders.Exists(d=>d.Reason=="Contest nearby ground" && d.Point==nearby.Door),
                "Walked past a nearby player structure");
        }

        static void NormalProgression(Vale vale)
        {
            var game=new Skirmish(vale);
            bool supported=false, travelled=false, mixed=false;
            int built=0;
            for (int t=0;t<16*60*20 && game.Winner==0;++t)
            {
                game.Tick();
                if (t%100!=0) continue;
                foreach (var g in game.ResidentDesk.Units)
                {
                    if (!g.Ready) continue;
                    if (g.Role==Role.Tank)
                    {
                        supported|=g.Task!=null && g.Task.StartsWith("Support ");
                        travelled|=Vector2.Distance(g.Position,game.Rival.Yard)>60;
                    }
                    else if (Profile.Armored(g.Role)) mixed=true;
                }
                built=0;
                foreach (var b in game.Structures)
                    if (b.BuiltBy==-1 && !b.Collapsed && Vector2.Distance(b.Center,game.Rival.Yard)>50) ++built;
                if (game.Resident.Secured>=2 && built>=2 && supported && travelled && mixed) return;
            }
            Require(false,$"Normal progression: {game.Resident.Secured} stops, {built} forward structures, "+
                $"tank support={supported}, travelled={travelled}, other vehicle={mixed} at {game.Seconds:F0}s");
        }

        static void MixedRoster(Vale vale,Battlefield field)
        {
            const int tick=14*60*20;
            var own=new Force(-1,vale.home,"Test",0) { Supplies=1000, Personnel=80 };
            var pool=new Site { Side=-1,Type=Works.MotorPool,Position=vale.home };
            own.Sites.Add(pool);
            own.Sites.Add(new Site { Side=-1,Type=Works.Barracks,Position=vale.home });
            own.Sites.Add(new Site { Side=-1,Type=Works.Barracks,Position=vale.home });
            var reports=new CommandPost();
            void Add(Role role)
            {
                int id=own.Count++;
                // Do not start all four vehicles on the same blocked FOB cell:
                // the first could already be at the proposed meeting point.
                var start=vale.home+(Profile.Roster[(int)role].Travel==Travel.Wheel ?
                    new Vector2(5+(id-7)*6,-18) : Vector2.right*12);
                var team=new Section(id,-1,role,"Test "+id,start,-1,field,id*100);
                reports.Register(team);
                reports.Receive(new RollCall(team,tick),tick);
            }
            Add(Role.Engineer);
            for (int i=0;i<5;++i) Add(Role.Line);
            Add(Role.Guard);
            var buyer=new Commander(own,vale.relays);
            var models=new[]{Role.Tank,Role.Warden,Role.IFV,Role.AFV};
            foreach (var role in models)
            {
                buyer.Think(reports,tick);
                Require(buyer.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role),
                    "Missing model or duplicate queued purchase: "+role);
                own.Queue.Add(new Production { Role=role,Source=pool,Left=200 });
                ++own.Reserved;
            }
            own.Queue.Clear();
            own.Reserved=0;
            foreach (var role in models) Add(role);
            reports.BaseReport(0,vale.home+Vector2.right*100,true,tick);
            var ai=new Commander(own,vale.relays);
            ai.Think(reports,tick);
            int members=0,groups=0,support=0;
            foreach (var d in ai.Orders)
            {
                Require(d.Kind!=Directive.Recruit || d.Role!=Role.Line,"Expanded a saturated Line roster");
                if (d.Reason.StartsWith("Support ")) ++support;
                if (d.Reason!="Form up") continue;
                ++groups;
                members+=reports.Units[d.Group].Present;
            }
            Require(groups==2 && members==11 && support==1 && ai.Orders.Exists(d=>d.Reason.StartsWith("Support ") &&
                reports.Units[d.Group].Role==Role.Tank),$"Expected one Line, one Guard and one tank: {groups} groups, {members} members, {support} support; "+string.Join(", ",ai.Orders.ConvertAll(d=>$"{d.Group}:{d.Reason}")));
            ai.Think(reports,tick+100);
            Require(!ai.Orders.Exists(d=>d.Group>=0),"Mixed roster reordered after five seconds");
        }
    }
}
