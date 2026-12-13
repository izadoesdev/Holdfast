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
            ResponseCooldown(vale,field);
            ObjectiveArrival(vale,field,false);
            ObjectiveArrival(vale,field,true);
            ObjectiveCosts(vale,field);
            LocalObjectives(vale,field);
            ServiceRounds(vale,field);
            ServiceBudget(vale,field);
            Coverage(vale,field);
            Delivery();
            AmbulanceArrival();
            Specialists(vale,field);
            PlayerLift();
            ResidentLift(false);
            ResidentLift(true);
            NormalProgression(vale);
            InterruptedExpansion(vale);
            Debug.Log("Commander decision checks passed");
        }

        static void ObjectiveArrival(Vale vale,Battlefield field,bool losses)
        {
            var home=vale.home;
            var goal=home+Vector2.right*100;
            var desk=new CommandPost();
            var ai=new Commander(new Force(-1,home,"Test",0),vale.relays);
            for (int i=0;i<5;i++) Register(desk,field,Role.Line,home,1);
            desk.BaseReport(0,goal,true,1);
            void Review(int tick)
            {
                foreach (var g in desk.Units) g.ReportedAt=tick;
                ai.Think(desk,tick,false);
            }
            Review(1);
            var pair=ai.Orders.FindAll(d=>d.Reason=="Form up");
            Require(pair.Count==2,"No objective pair");
            foreach (var d in pair) desk.Units[d.Group].Position=d.Point;
            Review(301);
            Require(ai.Orders.Exists(d=>d.Reason=="Attack"),"Pair never left the staging point");
            foreach (var d in pair) desk.Units[d.Group].Position=goal-Vector2.right*8;
            Review(601);
            Review(2101);
            Require(!ai.Orders.Exists(d=>d.Reason=="Fall back"),"Arrival counted as a travel stall");
            if (losses) desk.Units[pair[0].Group].Present=0;
            Review(losses?2201:3001);
            Require(ai.Orders.Exists(d=>d.Reason=="Fall back"),
                losses?"Losses ignored at the objective":"Stalemate had no time limit");
        }

        static void ResponseCooldown(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            var ai=new Commander(own,vale.relays);
            void Add(int id,int tick)
            {
                var group=new Section(id,-1,Role.Line,"Test "+id,home,-1,field,id*100);
                reports.Register(group);
                reports.Receive(new RollCall(group,tick),tick);
            }
            Add(0,1);
            ai.Think(reports,1,false);
            Require(ai.Orders.Exists(d=>d.Group==0),"Missing initial post order");
            Add(1,21);
            var at=home+Vector2.up*25;
            reports.Receive(new Sighting(42,21,"Test",at,Vector2.left,Role.Line),21);
            ai.Think(reports,21,false);
            Require(ai.Orders.Exists(d=>d.Group==1 && d.Reason=="Defend the base" && d.Point==at),
                "A suppressed order consumed the only response slot");
            Require(!ai.Orders.Exists(d=>d.Group==0),"Response bypassed cooldown");
        }

        static void InterruptedExpansion(Vale vale)
        {
            var game=new Skirmish(vale);
            var alder=game.Company.Yard;
            var thorn=game.Rival.Yard;
            // Reproduce a capture warm-up offset that previously let a
            // temporarily reassigned scout enter a checkpoint pair.
            for (int i=0;i<270*20+3;++i) game.Tick();
            var at=thorn+(alder-thorn).normalized*40;
            if (game.Map.Routes.Nearest(at,Travel.Foot,out var open,10)) at=open;
            game.StageCheck(1,Role.Scout,at);
            bool responded=false, resumed=false;
            float closest=float.PositiveInfinity;
            for (int i=0;i<603*20 && game.Winner==0;++i)
            {
                game.Tick();
                if (game.LastCommandTick==game.Ticks)
                    foreach (var order in game.Resident.Orders)
                    {
                        if (order.Group<0) continue;
                        responded|=order.Reason=="Defend the base";
                        if (game.ResidentDesk.Units[order.Group].Role!=Role.Scout) continue;
                        Require(order.Reason!="Form up","Patrol scout counted toward a checkpoint pair");
                        resumed|=responded && order.Reason=="Scout";
                    }
                if (i%20!=0) continue;
                foreach (var team in game.Teams(-1))
                    if (team.Role==Role.Line && !team.Safe && team.Leader.Mobile)
                        closest=Mathf.Min(closest,Vector2.Distance(team.Position,alder));
                if (closest>=48) continue;
                Require(resumed && game.Resident.Secured==3,"Skipped local response, patrol return or checkpoint progression");
                return;
            }
            Require(false,$"Expansion stalled after distraction: {game.Resident.Secured} stops, nearest Line {closest:F1} m");
        }

        static void Specialists(Vale vale,Battlefield field)
        {
            var game=new Skirmish(vale);
            var engineer=game.Groups[0];
            var specialist=game.StageCheck(1,Role.Specialist,engineer.Position);
            var group=game.Groups[specialist.Id];
            var spot=game.FindSite(game.Company,Works.Bunker,engineer.Position,0,10);
            Require(spot.HasValue,"Missing specialist job site");
            var at=spot.Value;
            Require(game.Worker(Works.Bunker,at)==group && game.Worker(Works.Bunker,at,engineer)==engineer &&
                game.Worker(Works.Barracks,at)==engineer && game.Worker(Works.Trench,game.Groups[1].Position)==game.Groups[1],
                "Specialist, generalist, excavation or selected builder priority");
            Require(game.Commission(Works.Bunker,at,at)==null && group.Pending && !engineer.Pending,
                "Automatic dispatch disagreed with the preview");
            var work=game.Company.Works[0];
            for (int i=0;i<600 && work.Done==0;++i) game.Tick();
            Require(work.Done>0 && specialist.Work==work,"Specialist never contributed construction progress");

            const int tick=13*60*20;
            var own=new Force(-1,vale.home,"Test",0){ Supplies=200,Personnel=30 };
            var school=new Site { Side=-1,Type=Works.FieldSchool,Position=vale.home };
            own.Sites.Add(school);
            own.Works.Add(new Assignment { Side=-1,Type=Works.Bunker,Start=at });
            own.Works.Add(new Assignment { Side=-1,Type=Works.Watchtower,Start=at+Vector2.up*12 });
            var desk=new CommandPost();
            foreach (var role in new[]{Role.Engineer,Role.Line,Role.Line,Role.Guard,Role.Scout})
                Register(desk,field,role,vale.home,tick);
            own.Count=desk.Units.Count;
            var ai=new Commander(own,vale.relays);
            bool WantsCrew()=>ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.Specialist);
            ai.Think(desk,tick);
            Require(WantsCrew(),"Field school did not cover a late works backlog");
            own.Queue.Add(new Production { Role=Role.Specialist,Source=school,Left=200 });
            ++own.Reserved;
            ai.Think(desk,tick);
            Require(!WantsCrew() && !ai.Orders.Exists(d=>d.Group==0),"Repeated specialist purchase or interrupted engineer");
        }

        static Skirmish FlatGame()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            return new Skirmish(flat);
        }

        static void PlayerLift()
        {
            var game=FlatGame();
            var f=game.Company;
            var carrier=game.StageCheck(1,Role.Kestrel,new Vector2(110,60));
            var g=game.Groups[carrier.Id];
            int count=f.Count;
            f.Supplies=Skirmish.LiftCost;
            f.Personnel=Skirmish.LiftStaff-1;
            Require(game.Airlift(g)!=null && f.Reserved==0 && f.Supplies==Skirmish.LiftCost,"Underfunded airlift accepted");
            ++f.Personnel;
            Require(game.Airlift(g)==null && game.Airlift(g)!=null && f.Reserved==1 && f.Count==count &&
                game.PendingLifts(f)==1 && game.PendingLifts(game.Rival)==0 &&
                f.Supplies==0 && f.Personnel==0,"Airlift was not a single delayed reservation");
            game.Stop(g);
            for (int t=0;t<80;++t) game.Tick();
            Require(!g.Pending && f.Reserved==0 && game.PendingLifts(f)==0 && f.Count==count && f.Supplies==Skirmish.LiftCost &&
                f.Personnel==Skirmish.LiftStaff && carrier.DropReady==0 && carrier.TransferUntil==0,
                "Superseded airlift was not fully refunded or opened its doors");
            Require(game.Airlift(g)==null,"Cancelled carrier was consumed");
            int open=0;
            for (int t=0;t<80;++t)
            {
                game.Tick();
                if (!game.FriendlyMotion(g,0,1).Transferring) continue;
                Require(f.Count==count+1,"Carrier signalled deployment before delivery");
                ++open;
            }
            Require(open==2*Production.TicksPerSecond && !game.FriendlyMotion(g,0,1).Transferring,
                $"Relief transfer signalled for {open} ticks");
            f.Supplies=Skirmish.LiftCost;
            f.Personnel=Skirmish.LiftStaff;
            Require(!g.Pending && f.Reserved==0 && f.Count==count+1 && game.Groups[count].Role==Role.Line &&
                game.Airlift(g)!=null && f.Reserved==0,"Player lift did not deploy exactly once");
            var lost=game.StageCheck(1,Role.Kestrel,new Vector2(110,62));
            Require(game.Airlift(game.Groups[lost.Id])==null,"Second carrier could not reserve a team");
            lost.Leader.Health=Condition.Dead;
            for (int t=0;t<80;++t) game.Tick();
            Require(game.PendingLifts(f)==0 && f.Reserved==0 && f.Supplies==Skirmish.LiftCost &&
                f.Personnel==Skirmish.LiftStaff && game.Groups.Count==lost.Id+1,"Carrier loss leaked a reservation");
        }

        static void ResidentLift(bool interrupted)
        {
            var game=FlatGame();
            var f=game.Rival;
            var at=f.Yard+Vector2.left*60;
            var post=new Site { Side=f.Side,Type=Works.ForwardBase,Name="Test",Position=at,Ammo=120,
                Run=new SupplyRun(game.Map,at,f.Yard) };
            f.Sites.Add(post);
            var carrier=game.StageCheck(-1,Role.Kestrel,at+Vector2.right*12);
            var g=game.ResidentDesk.Units[carrier.Id];
            g.Busy=false;
            f.Supplies=Skirmish.LiftCost;
            f.Personnel=Skirmish.LiftStaff;
            int count=f.Count, otherCount=game.Company.Count;
            Require(game.Airlift(g)!=null && game.Airlift(f,g,post)!=null && f.Reserved==0,
                "Accepted the wrong desk or an unlinked post");
            for (int i=0;i<2400 && !post.Run.Linked;++i) post.Run.Tick(game.Map);
            Require(post.Run.Linked,"Test delivery did not establish a link");
            post.Capture=.1f;
            Require(game.Airlift(f,g,post)!=null && f.Reserved==0,"Contested relief site accepted");
            post.Capture=0;
            if (!interrupted) ReliefPlan(game,post);
            Require(game.Airlift(f,g,post)==null && f.Reserved==1 && f.Supplies==0 && f.Personnel==0 &&
                game.PendingLifts(f)==1 && game.PendingLifts(game.Company)==0 &&
                f.Count==count && game.Company.Reserved==0,"Resident reservation crossed sides");
            if (interrupted) post.Run.Lose(0);
            for (int t=0;t<80;++t) game.Tick();
            Require(f.Reserved==0 && game.PendingLifts(f)==0 && game.Company.Count==otherCount && game.Company.Personnel==0 &&
                game.Company.Supplies==100 && game.Company.Reserved==0,"Relief mutated player resources");
            if (interrupted)
            {
                Require(f.Count==count && f.Supplies==Skirmish.LiftCost && f.Personnel==Skirmish.LiftStaff &&
                    carrier.DropReady==0 && carrier.TransferUntil==0,"Broken link did not cancel resident relief");
                return;
            }
            f.Supplies=Skirmish.LiftCost;
            f.Personnel=Skirmish.LiftStaff;
            Require(!g.Pending && f.Count==count+1 && game.Teams(-1)[count].Role==Role.Line &&
                Vector2.Distance(game.Teams(-1)[count].Position,at)<20 && game.Airlift(f,g,post)!=null,
                "Resident relief did not deploy once at the supplied post");
        }

        static void ReliefPlan(Skirmish game,Site post)
        {
            const int tick=16*60*20;
            var own=game.Rival;
            var desk=new CommandPost();
            var ai=new Commander(own,game.Map.Layout.relays);
            var carrier=Register(desk,game.Map,Role.Kestrel,own.Yard,tick);
            var record=desk.Units[carrier.Id];
            own.Supplies=300;
            own.Personnel=30;
            ai.Think(desk,tick);
            Require(ai.Orders.Exists(d=>d.Group==record.Id && d.Kind==Directive.Move &&
                Vector2.Distance(d.Point,post.Position)<16),"No flight to the supplied post");
            record.Position=post.Position+Vector2.right*12;
            ai.Think(desk,tick+100,false);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Airlift),"Unscheduled review spent relief funds");
            ai.Think(desk,tick+100);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Airlift && d.Post==post),"Missing scheduled relief");
            ai.Think(desk,tick+200);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Airlift),"Duplicate pending relief");
            own.Supplies=Skirmish.LiftCost;
            own.Personnel=Skirmish.LiftStaff;
        }

        static void Coverage(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            var remote=home+Vector2.right*100;
            own.Sites.Add(new Site { Type=Works.Depot,Position=remote,Side=-1 });
            var desk=new CommandPost();
            var first=Register(desk,field,Role.AirGuard,home,1);
            var second=Register(desk,field,Role.AirGuard,home,1);
            Register(desk,field,Role.Sniper,home,1);
            Register(desk,field,Role.Specialist,home,1);
            Register(desk,field,Role.Engineer,home,1);
            Register(desk,field,Role.Mole,home,1);
            var ai=new Commander(own,vale.relays);
            desk.Receive(new Sighting(42,1,"Test",remote+Vector2.up*10,Vector2.left,Role.Kite),1);
            ai.Think(desk,1,false);
            Require(ai.Attacks==0 && ai.Orders.Exists(d=>d.Group==first.Id && Vector2.Distance(remote,d.Point)<18) &&
                ai.Orders.Exists(d=>d.Group==second.Id && Vector2.Distance(home,d.Point)<18) &&
                !ai.Orders.Exists(d=>d.Group>=4),"Coverage duplicated or commandeered standby builders");
            desk.Receive(new Sighting(42,301,"Test",home,Vector2.left,Role.Kite),301);
            ai.Think(desk,301,false);
            Require(ai.Orders.Count==0,"One changed report interrupted a recent posting");
            ai.Think(desk,601,false);
            Require(ai.Orders.Exists(d=>d.Group==first.Id && Vector2.Distance(home,d.Point)<18),
                "Expired information pinned the remote posting");
        }

        static void Delivery()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat);
            var crew=game.StageCheck(-1,Role.Engineer,new Vector2(210,60));
            var truck=game.StageCheck(-1,Role.Hauler,new Vector2(235,60));
            // Staged fixtures suppress reports by default. Let the desk learn
            // of a depleted reserve and deliver through the normal radio.
            crew.Reserve=0;
            crew.NextReport=truck.NextReport=2;
            game.ResidentDesk.Receive(new RollCall(crew,1),1);
            game.ResidentDesk.Receive(new RollCall(truck,1),1);
            for (int i=0;i<280 && crew.Reserve==0;++i) game.Tick();
            var record=game.ResidentDesk.Units[truck.Id];
            Require(record.Issued==1 && truck.Reserve<truck.Capacity && crew.Reserve>0,
                $"No single-order delivery: {record.Issued} orders, {truck.Reserve} aboard, {crew.Reserve} delivered");
        }

        static void AmbulanceArrival()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat);
            var at=new Vector2(210,60);
            // A straggler fell away from the squad's destination. Otherwise
            // Alongside's formation spacing masks the occupied pickup point.
            var crew=game.StageCheck(-1,Role.Engineer,at+Vector2.up*25);
            var ambulance=game.StageCheck(-1,Role.Ambulance,at+Vector2.right*40);
            var patient=crew.People[0];
            patient.Health=Condition.Unable;
            patient.Position=patient.Previous=at;
            for (int i=1;i<crew.People.Length;i++)
                crew.People[i].Position=crew.People[i].Previous=at+Vector2.up*(22+i*2);
            for (int i=0;i<crew.People.Length;i++)
                crew.LocalReports[i]=new PersonReport(crew.People[i],1);
            crew.NextReport=ambulance.NextReport=2;
            game.ResidentDesk.Receive(new RollCall(crew,1),1);
            game.ResidentDesk.Receive(new RollCall(ambulance,1),1);
            var driver=ambulance.Leader;
            for (int tick=0;tick<390 && patient.Aid==0;tick++) game.Tick();
            float gap=Vector2.Distance(driver.Position,patient.Position);
            Require(patient.Aid>0 && patient.Helper==null && !driver.Walking && !driver.Stalled && gap>=6 && gap<=12,
                $"Field care failed: aid {patient.Aid}, gap {gap}, walking {driver.Walking}, stalled {driver.Stalled}");
            float aid=patient.Aid;
            for (int i=0;i<40;i++) game.Tick();
            Require(patient.Aid>aid && !driver.Walking && game.ResidentDesk.Units[ambulance.Id].Issued==1,
                "Ambulance left the patient or received duplicate dispatches");
        }

        static Section Register(CommandPost desk,Battlefield field,Role role,Vector2 at,int tick,
            Condition condition=Condition.Fit,int reserve=-1)
        {
            int id=desk.Units.Count;
            var team=new Section(id,-1,role,"Test "+id,at,-1,field,id*100);
            if (reserve>=0) team.Reserve=reserve;
            team.People[0].Health=condition;
            team.LocalReports[0]=new PersonReport(team.People[0],tick);
            desk.Register(team);
            desk.Receive(new RollCall(team,tick),tick);
            return team;
        }

        static void ServiceRounds(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            var ai=new Commander(own,vale.relays);
            var work=new Assignment { Type=Works.Bunker,Side=-1,Start=home+Vector2.up*60,Workers=3 };
            own.Works.Add(work);
            own.Works.Add(new Assignment { Type=Works.Barracks,Side=-1,Start=home+Vector2.up*30 });
            var injury=Register(reports,field,Role.Line,home+Vector2.right*70,1,Condition.Injured);
            var fallen=Register(reports,field,Role.Line,home+Vector2.up*80,1,Condition.Dead);
            var low=Register(reports,field,Role.Guard,home+Vector2.right*90,1,reserve:0);
            var ambulance=Register(reports,field,Role.Ambulance,home,1);
            var medic=Register(reports,field,Role.Medic,home,1);
            var workshop=Register(reports,field,Role.Workshop,home,1);
            var truck=Register(reports,field,Role.Hauler,home,1);
            var spare=Register(reports,field,Role.Hauler,home+Vector2.left*15,1);
            bool Sent(Section team,Vector2 point,float radius=1) =>
                ai.Orders.Exists(d=>d.Group==team.Id && Vector2.Distance(point,d.Point)<radius);
            ai.Think(reports,1,false);
            Require(Sent(ambulance,injury.People[0].Position) && Sent(medic,fallen.People[0].Position),
                "Recovery and field care did not split the calls");
            Require(Sent(workshop,work.Start,12),"Workshop not sent within service range of active construction");
            Require(Sent(truck,low.Position) && !ai.Orders.Exists(d=>d.Group==spare.Id),
                "Reserve refill duplicated or ignored");
            Require(!ai.Orders.Exists(d=>d.Group<0),"An urgent service pass spent resources");

            var record=reports.Units[truck.Id];
            record.Issued++;
            ai.Think(reports,101,false);
            Require(!ai.Orders.Exists(d=>d.Group>=ambulance.Id),"Repeated pending or recent service order");
            record.Acknowledged=record.Issued;
            record.OrderedAt=1;
            record.ReportedAt=201;
            record.Feedback="Held up: no way through";
            ai.Think(reports,201,false);
            Require(Sent(spare,low.Position) && !Sent(truck,low.Position),"Failed delivery was not reassigned");

            var depot=new Site { Type=Works.Depot,Position=home+Vector2.up*48,Side=-1,Ammo=200 };
            own.Sites.Add(depot);
            truck.Reserve=0;
            truck.LastOrder=record.Acknowledged;
            reports.Receive(new RollCall(truck,501),501);
            own.Works.Clear();
            ai.Think(reports,501,false);
            Require(Sent(truck,depot.Position,20) && !Sent(spare,low.Position) &&
                !ai.Orders.Exists(d=>d.Group==workshop.Id || d.Group==ambulance.Id || d.Group==medic.Id),
                "Ignored stocked depot or dispatched to stale work or reports");
        }

        static void ServiceBudget(Vale vale,Battlefield field)
        {
            const int tick=12*60*20;
            var home=vale.home;
            var own=new Force(-1,home,"Test",0){ Supplies=84,Personnel=50 };
            var pool=new Site { Type=Works.MotorPool,Side=-1,Position=home };
            own.Sites.Add(pool);
            own.Sites.Add(new Site { Type=Works.Barracks,Side=-1,Position=home });
            own.Sites.Add(new Site { Type=Works.Bunkhouse,Side=-1,Position=home });
            var desk=new CommandPost();
            foreach (var role in new[]{Role.Engineer,Role.Engineer,Role.Line,Role.Line,Role.Guard,
                Role.Medic,Role.Tank,Role.Warden})
                Register(desk,field,role,home,tick);
            Register(desk,field,Role.Line,home+Vector2.right*90,tick,Condition.Injured,0);
            own.Count=desk.Units.Count;
            own.Works.Add(new Assignment { Type=Works.Bunker,Side=-1,Start=home+Vector2.up*50 });
            own.Works.Add(new Assignment { Type=Works.Watchtower,Side=-1,Start=home+Vector2.right*70 });
            var ai=new Commander(own,vale.relays);
            bool Wants(Role role)=>ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role);
            ai.Think(desk,tick);
            Require(!ai.Orders.Exists(d=>d.Group<0),"Spent the service reserve on a cheaper role");
            own.Supplies=300;
            ai.Think(desk,tick);
            Require(Wants(Role.Hauler),"Field shortage did not precede optional vehicle purchases");
            own.Queue.Add(new Production { Role=Role.Hauler,Source=pool,Left=60 });
            ++own.Reserved;
            ai.Think(desk,tick);
            Require(Wants(Role.Ambulance),"Queued transport counted twice or remote care ignored");
            ai.PurchaseResult(Role.Ambulance,"Blocked",tick);
            ai.Think(desk,tick);
            Require(Wants(Role.Workshop),"Blocked purchase stalled work support");
            own.Count=own.Slots-own.Reserved;
            own.Works.Clear();
            ai.Think(desk,tick);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Build && d.Type==Works.Bunkhouse) &&
                !ai.Orders.Exists(d=>d.Kind==Directive.Recruit),"Service growth exceeded capacity");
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
            // The first checkpoint is 29% of the way to the base and the pair
            // forms up just over halfway to it, 16% of the way (39 m on the
            // old map, 70 m on today's). Heading for the base itself would
            // form up past halfway. Measured against the map, not in metres.
            float way=Vector2.Distance(home,far);
            Require(pair.Count==2 && pair.TrueForAll(d=>Vector2.Distance(d.Point,home)<.2f*way),
                $"Known main base bypassed the first checkpoint: form-up {string.Join(", ",pair.ConvertAll(d=>Vector2.Distance(d.Point,home).ToString("F0")))} m from home, base {way:F0} m");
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
