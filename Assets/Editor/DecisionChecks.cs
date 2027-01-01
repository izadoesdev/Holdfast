using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class DecisionChecks
    {
        static int MarkerExpiry(Sighting seen,float radius=Laws.MarkerRadius)
        {
            int tick=seen.At;
            while (Laws.ReportChance(seen,tick,radius)>.5f) ++tick;
            return tick;
        }

        public static void Run()
        {
            var vale=Vale.Load();
            var field=new Battlefield(vale);
            var home=vale.home;
            ReliefPosts(vale,field);
            SpareSections(vale,field);
            MarksmanPost();
            TimedQueue(vale,field);
            RoutinePosting(vale,field);
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            var teams=new Section[5];
            for (int i=0;i<teams.Length;++i)
            {
                teams[i]=new Section(i,-1,Role.Line,"Test "+i,home,-1,field,i*100);
                reports.Register(teams[i]);
            }
            void Refresh(int tick) => reports.ReportNow(tick,teams);
            Refresh(1);
            var first=home+Vector2.right*100;
            var second=home-Vector2.right*100;
            reports.BaseReport(1,second,true,1);
            reports.BaseReport(0,first,true,1);
            var ai=new Commander(own,Causeway(field,home,first,second));
            var cash=own.Supplies;
            int staff=own.Personnel;
            ai.Think(reports,1);
            Require(ai.Attacks==1 && ai.Operations[^1].Objective==first,"Unstable site tie");
            ai.Think(reports,101);
            Require(!ai.Orders.Exists(d=>d.Group>=0),"Repeated unchanged orders");
            for (int tick=201;tick<=2401;tick+=100)
            {
                Refresh(tick);
                ai.Think(reports,tick);
            }
            Require(ai.Attacks==2 && ai.Operations[^1].Objective==second,"Stalled choice not rotated");
            reports.BaseReport(1,second,false,2501);
            Refresh(2501);
            ai.Think(reports,2501);
            Require(!ai.Orders.Exists(d=>d.Reason=="Fall back"),"Completed objective counted as failure");
            Refresh(3401);
            ai.Think(reports,3401);
            Require(ai.Attacks==3 && ai.Operations[^1].Objective==first,"Failed site never reconsidered");
            Require(own.Supplies==cash && own.Personnel==staff && own.Queue.Count==0,"Planning spent resources");

            // It stands out in front of the yard, where new people would join it.
            var depleted=teams[4];
            for (int i=depleted.People.Length/2;i<depleted.People.Length;++i) depleted.People[i].Health=Condition.Dead;
            ReportAt(reports,depleted,home+Vector2.up*60,3501);
            Refresh(3501);
            // Three squads have an order on the way, the depleted one goes back, and one alone never sets out.
            for (int i=1;i<4;i++) reports.Units[i].Issued++;
            var fresh=field.Planner(own);
            fresh.Think(reports,3501);
            Require(fresh.Attacks==0 && fresh.Orders.Exists(d=>d.Group==4 && d.Reason=="Recover and resupply"),
                "Vacancies ignored in readiness");
            ReportAt(reports,depleted,home,3601);
            fresh.Think(reports,3601);
            Require(!fresh.Orders.Exists(d=>d.Group>=2),"Pending or recovering group reordered");
            fresh.Think(reports,16001);
            Require(fresh.Attacks==0,"Expired roll calls started a new commitment");
            Refresh(16101);
            // Two can go now. The two that don't answer get the time a laden squad needs from the yard to where they gather, and no
            // longer: it walks at more than half its speed.
            reports.Units[1].Acknowledged=reports.Units[1].Issued;
            int late=16101, longest=late+(int)(36/(.5f*Profile.Roster[(int)Role.Line].Speed)*Production.TicksPerSecond);
            bool defended=false;
            for (;late<=longest && fresh.Attacks==0;late+=Production.TicksPerSecond)
            {
                Refresh(late);
                fresh.Think(reports,late);
                defended|=fresh.Orders.Exists(d=>d.Group==depleted.Id && d.Reason=="Hold the line");
                Require(!fresh.Orders.Exists(d=>d.Group is 2 or 3),"Squads that don't answer were given another order");
            }
            Require(fresh.Attacks==1 && fresh.Committed(0) && fresh.Committed(1) &&
                !reports.Units.Exists(g=>g.Id>=2 && fresh.Committed(g.Id)),
                "Small late roster stalled or reused unavailable groups");
            Require(defended,
                "Survivors still waiting for unavailable replacements instead of defending the base");
            MixedRoster(vale,field);
            HelicopterOrders(vale,field);
            AnswerFirst(vale,field);
            EscortCoverage(vale,field);
            ResponseCooldown(vale,field);
            BlockedPost(vale,field);
            CheckpointReports(vale,field,false);
            CheckpointReports(vale,field,true);
            SomebodyBeside(vale,field);
            HeldFromTheLanes(vale,field);
            OutpostReports(vale,field);
            WeaponReports(vale,field);
            MortarReports(field);
            ArtilleryPosts(vale,field);
            MortarApproach(vale,field);
            MortarDetour();
            ArmourSurvey();
            UnseenCover();
            DamagedWindows();
            ScreenedApproach(vale,field);
            ArriveTogether(vale,new Battlefield(CheckTerrain.Flat()));
            AnotherWayIn(vale,new Battlefield(CheckTerrain.Flat()));
            LiesInWait(vale);
            PendingFlank(new Battlefield(CheckTerrain.Flat()));
            Patrols(vale,field);
            DroneWatch(vale,field);
            TownReports(field);
            TownArrival(vale,field);
            CounterMarch(field);
            LoadedDelivery(vale,field);
            BlockOrders(vale,field);
            TownPosts(vale,field);
            TownOutpost(vale,field);
            TownRelief(vale,field,Faction.Union,Role.Line);
            TownRelief(vale,field,Faction.FreeTowns,Role.Line);
            GuardHandover(vale,field);
            SplitGarrison(vale,field);
            CarryAcrossFlag(vale,field);
            IsolatedGuard(vale,field);
            IncomingFire(field);
            DiveWarning();
            CoverMoves(vale,field);
            OccupiedHouse(vale,field);
            StrikeAftermath(vale,field);
            ArmourWarning(vale,field);
            BlindPost(vale,field);
            ReportedFloor(field);
            ReleasedShelter(vale,field);
            VacatedHouse(vale,field);
            TownEngineering(vale,field);
            BlockedTown(vale,field);
            TownArmour(vale,field);
            ParkedFront(vale);
            BaseWorks(vale,field);
            ForwardWorks(vale,field);
            BlockedConstruction(vale);
            ObjectiveArrival(vale,field,false);
            ObjectiveArrival(vale,field,true);
            ObjectiveCosts(vale,field);
            foreach (bool near in new[]{true,false}) LocalObjectives(vale,field,near);
            PostKeptBack(vale,field);
            WayRoundByNight();
            BasesOnTheWay(vale,field);
            ContestedCheckpoint();
            RoundALostStop(vale,field);
            OwnYard(vale,field);
            CalledHome(vale,field);
            GuardKeepsTrench(vale,field);
            WhichEnemy();
            NextEnemy(vale,field);
            LoneTank(vale,field);
            LateEscort(vale,field);
            GunPlaces();
            LooksAhead();
            RetryWithReserves();
            ServiceRounds(vale,field);
            ReportedLoads(vale,field,Role.IFV);
            MountedWait(vale,field);
            CarrierWork();
            ReportedLoads(vale,field,Role.AFV);
            LocalRecovery(vale,field);
            InterruptedReturn();
            MadeUp();
            WayBack();
            StagedDelivery(vale,field);
            ServiceBudget(vale,field);
            ServiceBudget(vale,field,new[]{new Town(field,2),new Town(field,3),new Town(field,4)});
            Coverage(vale,field);
            Delivery();
            AmbulanceArrival();
            StoppedVehicles();
            SetDown();
            NextRide();
            MusterHouse();
            KeptDelivery(vale,field);
            HiddenWayBack(field);
            Engineering(vale,field);
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                PurchasePriorities(vale,field,faction);
                var house=new Structure(0,"Farm","Post",vale.home+Vector2.right*90,0,3.7f,new Routes(),vale.home);
                var force=new Force(-1,vale.home,"Test",0,faction:faction){ Personnel=10 };
                var garrison=new CommandPost();
                Register(garrison,field,Role.Line,house.Door,1);
                ReportPost(garrison.Units[0],house,1);
                foreach (var type in new[]{Works.Relay,Works.Fortify})
                {
                    force.Supplies=force.UnitCost(Role.Line)+(type==Works.Fortify ? Structure.Price : Blueprint.Of(type).ConversionCost);
                    var planner=field.Planner(force,new[]{house});
                    planner.Think(garrison,1);
                    Require(planner.Orders.Exists(d=>d.Kind==Directive.Refit && d.Type==type && d.Building==house.Id),
                        $"{faction} did not plan {type} in a reported garrison");
                    house.Integrity=.6f;
                }
            }
            Reinforcements(vale,field);
            DriversAfterLosses();
            SquadsUnderGuns();
            CoverNobodyFound();
            WatchedBase();
            CoveredBase();
            BrokenExcavator();
            NormalProgression(vale);
            HoldoutEvacuation(vale);
            GuardApproach(Vale.Load(District.Foundry));
            GatePair(vale);
            GuardLot(vale);
            GateWindow(vale);
            AlliedGuard(vale);
            AlliedGuard(Vale.Load(),swapYards:true);
            StrandedEscort(vale);
            FlightFallback(vale,field);
            FlightApproach(vale,field);
            FlightStation(vale,field);
            AirPostRetry(vale,field);
            MovingBattery(vale,field);
            GateRide(vale);
            ContestedProgression(vale);
            SilentAdvance(vale);
            DefendedAdvance(vale);
            Debug.Log("Commander decision checks passed");
        }

        // A narrow causeway leaves room to form up, but no ground for a flank on either side.
        static Battlefield Causeway(Battlefield field,Vector2 home,params Vector2[] goals)
        {
            var survey=field.Survey();
            foreach (var goal in goals)
            {
                var side=Vector2.Perpendicular((goal-home).normalized);
                foreach (int sign in new[]{-1,1}) survey.Routes.Block(goal+side*(sign*160),150,Travel.Foot);
            }
            return survey;
        }

        static void ObjectiveArrival(Vale vale,Battlefield field,bool losses)
        {
            var home=vale.home;
            var goal=home+Vector2.right*100;
            var desk=new CommandPost();
            var ai=new Commander(new Force(-1,home,"Test",0),Causeway(field,home,goal));
            for (int i=0;i<3;i++) Register(desk,field,Role.Line,home,1);
            desk.BaseReport(0,goal,true,1);
            void Review(int tick) => ai.ReviewWithFreshReports(desk,tick,planEconomy:false);
            Review(1);
            var pair=ai.Orders.FindAll(d=>d.Reason=="Form up");
            Require(pair.Count==2,"No objective pair");
            foreach (var d in pair) desk.Units[d.Group].Position=d.Point;
            Review(301);
            var sent=ai.Orders.Find(d=>d.Purpose==MovePurpose.Attack);
            Require(sent.Purpose==MovePurpose.Attack,"Pair never left the staging point");
            // The squad broke off after taking losses. A fresh report of fire outlasts the radio retry.
            var pulled=desk.Units[sent.Group];
            pulled.ApplyOrder(new OrderDetails { Kind=Intent.Move, Purpose=MovePurpose.Withdraw, OrderedAt=301 },pulled.Position);
            pulled.Acknowledged=++pulled.Issued;
            pulled.Reply=OrderReply.HeldUp;
            pulled.LastFireReport=501;
            bool Retried() => ai.Orders.Exists(d=>d.Group==pulled.Id && d.Purpose==MovePurpose.Attack);
            Review(pulled.LastFireReport);
            Require(!Retried(),"Sent the squad straight back into the fire that turned it around");
            Review(pulled.LastFireReport+Group.FireQuietTicks);
            Require(Retried(),"A squad that broke contact never rejoined the attack");
            // Six metres a minute for six and a half minutes: slow, but closer every time.
            int tick=301;
            for (int step=1;step<=6;step++)
            {
                foreach (var d in pair) desk.Units[d.Group].Position=Vector2.Lerp(d.Point,goal-Vector2.right*8,step/6f);
                Review(tick+=1300);
                Require(!ai.Orders.Exists(d=>d.Reason=="Fall back"),"Called off an attack that was getting closer");
            }
            Review(tick+=1500);
            Require(!ai.Orders.Exists(d=>d.Reason=="Fall back"),"Arrival counted as a travel stall");
            if (losses)
            {
                // Half of the pair is gone, and more than twice as many as are left have shown themselves there.
                desk.Units[pair[0].Group].Present=0;
                for (int i=0;i<13;i++) desk.Receive(new Sighting(601+i,tick+80,"Test",goal+Vector2.up*(i-6)*2,Vector2.left,Role.Line),tick+80);
            }
            Review(tick+(losses ? 100 : 900));
            Require(ai.Orders.Exists(d=>d.Reason=="Fall back"),
                losses?"Losses ignored at the objective":"Stalemate had no time limit");
        }

        static void ResponseCooldown(Vale vale,Battlefield field)
        {
            var home=vale.home;
            // Both squads stand at a base up front. The first has just been sent home to guard the yard.
            var front=Vector2.Lerp(home,FieldSize.Standard.Mirror(home),.4f);
            var own=new Force(-1,home,"Test",0);
            own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=front });
            var reports=new CommandPost();
            var ai=field.Planner(own);
            void Add(int id,int tick)
            {
                var group=new Section(id,-1,Role.Line,"Test "+id,front,-1,field,id*100);
                reports.Register(group);
                reports.ReportNow(tick,group);
            }
            Add(0,1);
            ai.Think(reports,1,false);
            Require(ai.Orders.Exists(d=>d.Group==0),"Missing initial post order");
            Add(1,21);
            var at=front+Vector2.up*25;
            reports.Receive(new Sighting(42,21,"Test",at,Vector2.left,Role.Line),21);
            ai.Think(reports,21,false);
            Require(ai.Orders.Exists(d=>d.Group==1 && d.Reason=="Defend the base" && d.Point==at),
                "A suppressed order consumed the only response slot");
            Require(!ai.Orders.Exists(d=>d.Group==0),"Response bypassed cooldown");
        }

        static void BlockedPost(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var post=new Structure(0,"Outpost","Test",home+Vector2.right*30,0,3,field.Routes,home){BuiltBy=-1};
            var ai=field.Planner(new Force(-1,home,"Test",0),new[]{post});
            var desk=new CommandPost();
            var team=Register(desk,field,Role.Line,home,1);
            var guard=desk.Units[team.Id];
            bool Assigned() => ai.Orders.Exists(d=>d.Group==guard.Id && d.Building==post.Id);
            ai.Think(desk,1,false);
            Require(Assigned(),"No guard assigned to the outpost");

            guard.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=1,Building=post.Id },post.Door);
            ++guard.Issued;
            Register(desk,field,Role.Line,home,10);
            ai.Think(desk,10,false);
            Require(!ai.Orders.Exists(d=>d.Building==post.Id),"Another section took a post pending on the radio");
            // EndApproach returns the section's position and clears the building.
            team.LastOrder=team.LastReceived=guard.Issued;
            team.Accepted=new OrderDetails { Kind=Intent.Garrison,OrderedAt=1 };
            team.Respond("No way to the outpost",OrderReply.Unreachable);
            desk.ReportNow(21,team);
            ai.Think(desk,21,false);
            ai.Think(desk,601,false);
            Require(guard.Target<0 && !Assigned() && ai.Orders.Exists(d=>d.Group==guard.Id && d.Kind==Directive.Move),
                "Guard sent straight back to the door it could not reach");
            desk.ReportNow(1201,team);
            ai.Think(desk,1201,false);
            Require(Assigned(),"A failed entry closed the outpost permanently");

            // A replacement issued during the same tick failed at a different door.
            guard.Issued+=2;
            team.LastOrder=team.LastReceived=guard.Issued;
            team.Accepted=new OrderDetails { Kind=Intent.Garrison,OrderedAt=1201 };
            desk.ReportNow(1221,team);
            ai.Think(desk,1801,false);
            Require(Assigned(),"A superseding order blacklisted the original post");

            // A player's run carries the same move purpose as routine AI travel.
            ++guard.Issued;
            ReportMove(guard,1801,home+Vector2.up*60);
            guard.ReportedAt=2401;
            ai.Think(desk,2401,false);
            Require(!ai.Orders.Exists(d=>d.Group==guard.Id),"Handover redirected an accepted run");
            guard.Position=guard.Destination;
            guard.EnRoute=false;
            ai.Think(desk,2421,false);
            Require(Assigned(),"An inherited run prevented posting after arrival");
        }

        static void ReportMove(Group g,int tick,Vector2 destination,OrderReply reply=OrderReply.Acknowledged)
        {
            g.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=tick },destination);
            g.Acknowledged=++g.Issued;
            g.Reply=reply;
            g.EnRoute=g.Position!=destination;
        }

        static void CompleteOutpost(Force own,System.Collections.Generic.List<Structure> structures,Vector2 at,Routes routes)
        {
            var site=new Site { Type=Works.Outpost,Side=own.Side,Position=at };
            site.Host=new Structure(structures.Count,site.Plan.Model,"Test",at,0,site.Plan.Radius,routes,own.Yard)
                { BuiltBy=own.Side,Service=site };
            structures.Add(site.Host);
            own.Sites.Add(site);
        }

        // A pair that has walked onto its first stop, with a forward base reported just past it.
        static (Commander ai,CommandPost desk,Section[] teams,System.Collections.Generic.List<Group> pair,Vector2 stop,Vector2 far) AtFirstStop(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var far=Vector2.Lerp(home,FieldSize.Standard.Mirror(home),.5f);
            var desk=new CommandPost();
            var teams=new Section[3];
            for (int i=0;i<teams.Length;i++) teams[i]=Register(desk,field,Role.Line,home,1);
            var own=new Force(-1,home,"Test",0);
            var structures=new System.Collections.Generic.List<Structure>();
            var ai=field.Planner(own,structures);
            desk.BaseReport(0,far,true,1);
            ai.ReviewWithFreshReports(desk,1,planEconomy:false);
            var stop=ai.Operations[0].Objective;
            // Secure the stop while keeping the northern contacts outside the post's defence radius.
            CompleteOutpost(own,structures,stop+Vector2.down*20,new Routes());
            var pair=desk.Units.FindAll(g=>ai.Committed(g.Id));
            Require(pair.Count==2 && ai.attack.Kind==Approach.Stop,"Missing checkpoint pair");
            foreach (var g in pair) g.Position=stop;
            return (ai,desk,teams,pair,stop,far);
        }

        // Whoever drew them aside is shot when they get there. They don't go on round the empty place for the rest of the time they had.
        static void DealtWith(Vale vale,Battlefield field)
        {
            var (ai,desk,_,pair,stop,_)=AtFirstStop(vale,field);
            var beside=stop+Vector2.up*57;
            int tick=201;
            void Review(bool walk)
            {
                ai.ReviewWithFreshReports(desk,tick,planEconomy:false);
                foreach (var d in ai.Orders)
                    if (walk && pair.Exists(g=>g.Id==d.Group)) { desk.Units[d.Group].Position=d.Point; ReportMove(desk.Units[d.Group],tick,d.Point); }
                tick+=100;
            }
            for (int end=tick+6000;!ai.attack.Diversion.HasValue && tick<end;)
            {
                desk.Receive(new Sighting(501,tick,"Test",beside,Vector2.left,Role.Line),tick);
                Review(walk:true);
            }
            Require(ai.attack.Diversion==beside,"Nobody took him on");
            int left=ai.attack.ResumeAt-tick;
            Require(left>2*Production.TicksPerSecond,"Too little time left to tell");
            var first=pair[0];
            first.Position=beside;
            ReportMove(first,tick,beside);
            desk.ConfirmSurrender(new(){501},beside,tick,tick);
            Review(walk:false);
            Require(!ai.attack.Diversion.HasValue,$"He is gone and one of them stands there, and they went on round the place for another {left/Production.TicksPerSecond} s");
        }

        // Of four squads the two outer ones stand in their lanes, outside the stop, and the two for the middle are still on the road.
        // The two hold the stop: he goes on without waiting for the slow ones. A third that walks in, or drops out so that the
        // lanes move up, doesn't start the wait again.
        static void HeldFromTheLanes(Vale vale,Battlefield field)
        {
            foreach (var change in new[]{ "nobody","a third walks in","the third drops out" })
            {
                var (ai,desk,_,_,stop,_)=AtFirstStop(vale,field);
                // One stays at home and four are on the attack.
                for (int i=0;i<2;i++) Register(desk,field,Role.Line,vale.home,1);
                var way=(stop-vale.home).normalized;
                var four=desk.Units.GetRange(1,4);
                ai.attack.Squads.Clear();
                ai.attack.Squads.AddRange(four);
                foreach (var g in four) ai.attack.Axis[g.Id]=vale.home;
                int tick=201;
                void March(Group g,Vector2 at,Vector2 to)
                {
                    g.Position=at;
                    g.ApplyOrder(new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Attack,OrderedAt=tick },to);
                    g.Acknowledged=++g.Issued;
                    g.EnRoute=at!=to;
                }
                for (int i=0;i<4;i++)
                {
                    var lane=stop+Vector2.Perpendicular(way)*((i-1.5f)*18);
                    March(four[i],i is 0 or 3 ? lane : stop-way*150,lane);
                }
                var third=four[2];
                for (;tick<=701 && ai.Secured==0;tick+=100)
                {
                    if (tick==401 && change=="a third walks in") March(third,stop,stop);
                    if (tick==401 && change=="the third drops out") ai.attack.Squads.Remove(third);
                    ai.ReviewWithFreshReports(desk,tick,planEconomy:false);
                }
                Require(ai.Secured==1,$"Two squads stood in their lanes for {(tick-301)/Production.TicksPerSecond} s and he still waited for the others ({change})");
            }
        }

        // With somebody beside the stop they hold they take him on instead of standing there, and once he is gone they settle
        // on it: the fight doesn't cost them the stop, however long it took.
        static void SomebodyBeside(Vale vale,Battlefield field)
        {
            var (ai,desk,_,pair,stop,_)=AtFirstStop(vale,field);
            var beside=stop+Vector2.up*57;
            int tick=201;
            // Everybody is where he was sent by the next review.
            void Review()
            {
                ai.ReviewWithFreshReports(desk,tick,planEconomy:false);
                foreach (var d in ai.Orders)
                    if (pair.Exists(g=>g.Id==d.Group)) { desk.Units[d.Group].Position=d.Point; ReportMove(desk.Units[d.Group],tick,d.Point); }
                tick+=100;
            }
            Review();
            int arrived=ai.attack.Arrived;
            Require(arrived>=0,"The pair on the stop hasn't arrived");
            while (!ai.attack.Diversion.HasValue && tick<arrived+3000)
            {
                desk.Receive(new Sighting(501,tick,"Test",beside,Vector2.left,Role.Line),tick);
                Review();
            }
            Require(ai.attack.Diversion==beside,$"A pair stood on its stop with a squad {Vector2.Distance(stop,beside):F0} m beside it for the whole {(tick-arrived)/Production.TicksPerSecond} s");
            while (ai.attack.Diversion.HasValue)
            {
                if (tick<arrived+3000) desk.Receive(new Sighting(501,tick,"Test",beside,Vector2.left,Role.Line),tick);
                else desk.ConfirmSurrender(new(){501},beside,tick,tick);
                Review();
                Require(tick<arrived+12000,"The fight beside the stop never ends");
            }
            if (tick<arrived+3000) { desk.ConfirmSurrender(new(){501},beside,tick,tick); tick=arrived+3000; }
            int gone=tick;
            while (ai.Secured==0 && !ai.Operations[0].Failed && tick<gone+3000) Review();
            Require(ai.Secured==1 && !ai.Operations[0].Failed,"They drove him off and gave the stop up all the same");
            DealtWith(vale,field);
        }

        static void CheckpointReports(Vale vale,Battlefield field,bool interrupted)
        {
            var (ai,desk,teams,pair,stop,far)=AtFirstStop(vale,field);
            void Review(int tick) => ai.ReviewWithFreshReports(desk,tick,planEconomy:false);
            if (interrupted)
            {
                var partner=pair[1];
                partner.Position=stop+Vector2.right*32;
                ReportMove(partner,1,stop+Vector2.right*8);
                bool Quiet() => ai.Secured==0 && !ai.Orders.Exists(d=>ai.Committed(d.Group));
                var ridge=stop+Vector2.up*40;
                desk.Receive(new Sighting(502,201,"Test",ridge,Vector2.left,Role.Line),201);
                Review(201);
                Require(Quiet() && ai.Operations.Count==1,"A report on first arrival pulled both groups off the stop");
                Review(401);
                Review(801);
                Require(Quiet(),"An inbound partner was redirected or counted as already on the flag");
                desk.Receive(new Sighting(502,821,"Test",ridge,Vector2.left,Role.Line),821);
                partner.ApplyOrder(new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Attack,OrderedAt=811 },far);
                partner.Acknowledged=++partner.Issued;
                Review(821);
                Require(ai.Orders.Exists(d=>d.Group==partner.Id && d.Point==stop) && ai.Secured==0,
                    "A report swallowed the regroup order for a partner heading away");
                ReportMove(partner,821,stop,OrderReply.HeldUp);
                Review(1221);
                var entry=ai.Orders.Find(d=>d.Group==partner.Id);
                Require(entry.Group==partner.Id && entry.Point!=stop && Vector2.Distance(entry.Point,stop)<20,
                    "Stalled partner never tried another entry to the same stop");
                partner.Position=entry.Point;
                ReportMove(partner,1221,entry.Point);
                desk.Receive(new Sighting(502,1421,"Test",ridge,Vector2.left,Role.Line),1421);
                Review(1421);
                Require(ai.Orders.Exists(d=>d.Group==partner.Id && d.Point.y>stop.y) && ai.Secured==0,
                    "A fresh ridge observation was ignored on departure");
                partner.ApplyOrder(new OrderDetails { Kind=Intent.Hold,OrderedAt=1421 },partner.Position);
                partner.Issued+=2;
                partner.Acknowledged=partner.Issued;
                Review(1441);
                Require(partner.Holding && !ai.Committed(partner.Id) && ai.Committed(pair[0].Id) && Quiet(),
                    "Handover treated a hold as a casualty or recalled its guard");
                var guard=teams[pair[0].Id];
                guard.Leader.Position=stop;
                guard.Leader.Heard=new Sighting(503,1501,"Test",ridge,Vector2.left,Role.Line);
                desk.Receive(new RollCall(guard,1511),1521);
                Review(1521);
                Require(Quiet(),"Left during a fresh local warning or moved on an unconfirmed marker");
                // The man seen there before counts as well for as long as he is likely to be there.
                desk.ConfirmSurrender(new(){502,503},ridge,1531,1531);
                Review(1541);
                Require(ai.Secured==1 && !ai.Orders.Exists(d=>d.Group==partner.Id),
                    "A withdrawn warning or a player hold stranded the remaining group");
                return;
            }
            Review(201);
            Review(401);
            var report=stop+Vector2.up*25;
            var contact=new Sighting(501,601,"Test",report,Vector2.left,Role.Line);
            desk.Receive(contact,601);
            Review(601);
            var moves=ai.Orders.FindAll(d=>ai.Committed(d.Group));
            Require(moves.Count==1 && Vector2.Distance(moves[0].Point,report)<Vector2.Distance(stop,report) &&
                ai.Secured==0,"Late contact ignored or both sections left the checkpoint");
            var responder=desk.Units[moves[0].Group];
            ReportMove(responder,601,stop,OrderReply.Unreachable);
            Review(701);
            moves=ai.Orders.FindAll(d=>ai.Committed(d.Group));
            Require(moves.Count==1 && moves[0].Group!=responder.Id && moves[0].Point.y>stop.y,
                "A failed approach stranded both guards instead of exchanging roles");
            var replacement=desk.Units[moves[0].Group];
            replacement.Position=moves[0].Point+Vector2.right*8;
            ReportMove(replacement,701,replacement.Position);
            Review(801);
            Require(ai.Secured==0 && !ai.Orders.Exists(d=>ai.Committed(d.Group)),
                "Repeated a response or advanced through an active report");

            // Once the local contact fades the stop is complete. Against five carriers at the next base a pair would have
            // to give up at once. Waiting for a better chance must not turn that success into a stall.
            int clear=MarkerExpiry(contact);
            desk.Expire(clear);
            for (int i=0;i<5;i++) desk.Receive(new Sighting(510+i,clear,"Test",far,Vector2.left,Role.IFV),clear);
            // The base lies half way, so as many turn up unseen on either side.
            bool Worth() => Laws.Odds(Laws.OnTheWay*2*Profile.Roster[(int)Role.Line].Members+Laws.Unseen(0),
                ai.picture.Against(far,Skirmish.ContestRadius,1)+Laws.Unseen(0))>=Commander.Lost;
            Review(clear);
            Review(clear+100);
            var completed=ai.Operations[0];
            Require(ai.Secured==1 && completed.End==clear && !completed.Failed && ai.Operations.Count==1 &&
                !desk.Units.Exists(g=>ai.Committed(g.Id)),
                "An expired contact left the old checkpoint active, or a pair went for a base full of carriers");
            // It holds for as long as the staff takes them to be there. Then the pair goes, and no failure holds it back.
            int next=clear+100;
            while (!Worth())
            {
                Require(ai.Operations.Count==1 && next<clear+12000,
                    $"A pair went for five carriers seen {(next-clear)/Production.TicksPerSecond} s ago, or nobody forgets them");
                next+=200;
                desk.Expire(next);
                Review(next);
            }
            Require(ai.Operations.Count==2 && ai.Operations[1].Start==next && ai.Operations[1].Groups==2,
                "Waiting for a better chance put the next objective on failure cooldown");
        }

        static void OutpostReports(Vale vale,Battlefield field)
        {
            var desk=new CommandPost();
            var at=vale.home+Vector2.right*60;
            var post=new Structure(0,"Outpost","Test",at,0,4,new Routes(),vale.home) { BuiltBy=1 };
            post.Service=new Site { Side=1,Type=Works.Outpost,Host=post,Position=at,Seen=true };
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),new[]{post});
            void Check(int tick,int observed)
            {
                ai.Think(desk,tick,false);
                Require(desk.OccupiedAt(at)==observed && ai.picture.GunNear(at)==(observed>=0),
                    "Outpost threat disagreed with the last delivered report at "+tick);
            }
            Check(1,-1);
            desk.SiteReport(7,Works.Outpost,at,true,10);
            Check(30,10);
            post.Service.Lost=true;
            Check(501,10);
            desk.SiteReport(7,Works.Outpost,at,false,510);
            Check(511,-1);
            post.Service.Lost=false;
            desk.SiteReport(7,Works.Outpost,at,true,509);
            Check(1011,-1);
            desk.SiteReport(7,Works.Outpost,at,true,1012);
            Check(1021,1012);
            post.Integrity=0;
            ai.Think(desk,1022,false);
            Require(!ai.picture.GunNear(at),"Public collapse left a reported outpost covering the approach");

            // A gun is remembered until somebody hears otherwise, however many vehicles are reported after it.
            var away=at+Vector2.up*60;
            desk.Receive(new Sighting(500,1023,"Gun",away,Vector2.left,Role.Guard),1023);
            ai.Think(desk,1023,false);
            for (int i=1;i<=16;i++)
                desk.Receive(new Sighting(500+i,1024,"Column",away,Vector2.left,Role.AFV),1024);
            ai.Think(desk,1024,false);
            desk.Receive(new Sighting(517,1625,"Gun",at,Vector2.left,Role.Guard),1625);
            ai.Think(desk,1625,false);
            ai.Think(desk,2526,false);
            Require(ai.picture.GunNear(away) && ai.picture.GunNear(at),"A column on the road made the staff forget a gun");
            desk.ConfirmSurrender(new(){517},at,2527,2527);
            ai.Think(desk,2527,false);
            Require(ai.picture.GunNear(away) && !ai.picture.GunNear(at),"Surrender cleared the wrong gun");
        }

        static void WeaponReports(Vale vale,Battlefield field)
        {
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,vale.home,"Test",0));
            var at=vale.home+Vector2.right*60;
            var guard=new Section(0,1,Role.Guard,"Gun",at,-1,field,500).Leader;
            var still=new Sighting(guard,1,"Scout");
            desk.Receive(still,1);
            ai.Think(desk,1,false);
            guard.Velocity=Vector2.right;
            var moving=new Sighting(guard,2,"Scout");
            desk.Receive(moving,2);
            ai.Think(desk,2,false);
            guard.Velocity=default;
            int gone=MarkerExpiry(moving,moving.Coverage);
            desk.Expire(gone-1);
            ai.Think(desk,gone-1,false);
            Require(ai.picture.GunNear(at) && !desk.Contacts.ContainsKey(guard.Key),"Lost the gun with its map marker");
            ai.Think(desk,gone,false);
            Require(!ai.picture.GunNear(at) && Laws.ReportChance(still,gone,still.Coverage)>.5f,
                "The staff ignored the last report of movement");

            var back=new Sighting(guard,gone+1,"Scout");
            desk.Receive(back,back.At);
            ai.Think(desk,back.At,false);
            int faded=MarkerExpiry(back);
            var team=Station(desk,field,Role.Line,at,faded-1);
            desk.Expire(faded);
            ai.Think(desk,faded,false);
            Require(ai.picture.GunNear(at),"An earlier visit cleared a gun as its marker faded");
            ReportAt(desk,team,at+Vector2.up*31,faded+1);
            ai.Think(desk,faded+1,false);
            Require(ai.picture.GunNear(at),"A distant roll call cleared a remembered gun");
            ReportAt(desk,team,at,faded+2);
            ai.Think(desk,faded+2,false);
            Require(!ai.picture.GunNear(at),"A quiet visit failed to clear the remembered gun");
        }

        static void MortarReports(Battlefield field)
        {
            var desk=new CommandPost();
            var team=Register(desk,field,Role.Mortar,field.Yard,1);
            var g=desk.Units[team.Id];
            var flag=new Town(field,2).Center;
            team.Mission=new FireMission { Target=flag, Offset=Vector2.left*30 };
            var first=new RollCall(team,2);
            team.Mission.Offset=Vector2.right*20;
            var correction=new RollCall(team,3);
            desk.ReviewPending=false;
            desk.Receive(first,4);
            Require(desk.ReviewPending && g.OnMission && g.MissionTarget==flag && g.MissionAim==flag+Vector2.left*30,
                "A correction in transit changed the original mortar warning");
            desk.ReviewPending=false;
            team.Mission=null;
            desk.Receive(correction,5);
            Require(desk.ReviewPending && g.OnMission && g.MissionAim==flag+Vector2.right*20,
                "An undelivered ceasefire cleared the corrected aim");
            desk.ReviewPending=false;
            desk.Receive(new RollCall(team,6),7);
            desk.Receive(first,8);
            Require(desk.ReviewPending && !g.OnMission && g.MissionTarget==default && g.MissionAim==default,
                "A late mission report renewed a completed bombardment");
        }

        static void ArtilleryPosts(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            foreach (var battery in Profile.Batteries)
            {
                var faction=Profile.BatteryFaction(battery.Family);
                var desk=new CommandPost();
                var own=new Force(-1,vale.home,"Test",0,faction:faction);
                var ai=field.Planner(own,towns:new[]{town});
                var team=Register(desk,field,battery.Family,vale.home,1);
                ai.Think(desk,1,false);
                var move=ai.Orders.Find(d=>d.Group==team.Id && d.Kind==Directive.Move);
                float distance=Vector2.Distance(town.Center,move.Point);
                Require(distance>=team.Stats.MinRange && distance<=team.Stats.MaxRange &&
                    field.Routes.Free(move.Point,Travel.Wheel),$"{faction} sent artillery to {move.Point}, {distance:F0} m from the flag");
                team.Mission=new FireMission { Target=town.Center };
                desk.ReportNow(702,team);
                ai.Think(desk,702,false);
                Require(!ai.Orders.Exists(d=>d.Group==team.Id),faction+" redirected an active gun as an escort");
            }

            // A stopped crew is a point target only as long as the spotter keeps it there.
            var reports=new CommandPost();
            var army=new Force(-1,vale.home,"Test",0,faction:Faction.Union);
            var planner=field.Planner(army,towns:new[]{town});
            var enemy=new Section(0,1,Role.IFV,"Carrier",town.Center,-1,field,100).Leader;
            var rockets=Profile.Roster[(int)Role.Himars];
            var origin=enemy.Position-Vector2.right*320;
            var estimate=enemy.Position+Vector2.up*4;
            reports.Receive(new Sighting(enemy,1,"Listener",estimate),1);
            planner.Think(reports,1,false);
            Require(!planner.StillReported(estimate,1) && planner.SupportTarget(rockets,1,out _,out _,origin)==0,
                "The battery took engine noise for a firing point");
            reports.Receive(new Sighting(enemy,1,"Scout"),1);
            planner.Think(reports,1,false);
            Require(planner.SupportTarget(rockets,1,out var mark,out bool smoke,origin)>0 &&
                mark==enemy.Position && !smoke && planner.StillReported(mark,1) &&
                !planner.StillReported(mark,1+Sighting.ReportLife),"Guided rockets lost a fresh fix or kept a stale one");
            var tube=Profile.Roster[(int)Role.Mortar];
            Require(planner.SupportTarget(tube,1,out var parked,out smoke,origin)>0 && parked==enemy.Position && !smoke &&
                planner.SupportTarget(tube,1+Sighting.ReportLife,out _,out _,origin)==0,
                "A mortar ignored a stopped carrier or shelled an expired report");
            reports.Receive(new Sighting(enemy,2,"Listener",estimate),2);
            Require(planner.StillReported(mark,2),"An engine sound displaced a witnessed firing point");
            // The same report gains a correction only once a lookout's roll call has reached the desk.
            var lookouts=new CommandPost();
            var fire=field.Planner(army);
            var aim=new Sighting(enemy,1,"Scout");
            lookouts.Receive(aim,1);
            fire.Think(lookouts,1,false);
            float blind=fire.MissionEffect(tube,aim,origin,1,out float delay,true);
            float fixedAim=fire.MissionEffect(rockets,aim,origin,1,out _,true);
            int delivery=Skirmish.Duration(Role.Mortar)*Production.TicksPerSecond;
            Require(fire.MissionEffect(tube,aim,origin,1,out _,wait:delivery)==0,
                "A purchase counted on a parked target after the only fix expired");
            var scout=Register(lookouts,field,Role.Scout,aim.Position+Vector2.right*5,1);
            Require(fire.MissionEffect(tube,aim,origin,1,out _,wait:delivery)>0,
                "A purchase ignored a reported lookout who could renew the fix");
            float seen=fire.MissionEffect(tube,aim,origin,1,out _,true);
            Require(seen>blind && fixedAim==fire.MissionEffect(rockets,aim,origin,1,out _,true) &&
                delay>Skirmish.BatteryFlightTicks(Role.Mortar,Vector2.Distance(origin,aim.Position))*Skirmish.Step,
                "A lookout failed to improve a ranging mission, corrected rockets, or skipped radio time");
            var fresh=field.Planner(army);
            fresh.Think(lookouts,1,false);
            var near=origin+Vector2.right*70;
            Require(fire.MissionEffect(tube,aim,near,1,out _,true)==fresh.MissionEffect(tube,aim,near,1,out _,true) &&
                seen==fresh.MissionEffect(tube,aim,origin,1,out _,true),
                "The forecast depended on the order of the ranges or the previous lookout");
            scout.Leader.Position=origin;
            Require(fire.MissionEffect(tube,aim,origin,1,out _,true)==seen &&
                fire.MissionEffect(tube,aim,origin,1+CommandPost.Expiry,out _,true)==blind,
                "A lookout moved before a report arrived or kept watching on an expired roll call");

            var house=new Structure(field.Structures.Count,"Farm","Map",field.Yard,0,3.7f,new Routes(),vale.home);
            field.Structures.Add(house);
            bool known=Skirmish.FirePlan.IsKnown(field,house.Center,false);
            house.BuiltBy=1;
            Require(known && !Skirmish.FirePlan.IsKnown(field,house.Center,false) &&
                Skirmish.FirePlan.IsKnown(field,house.Center,true),"A field work became a surveyed map point");
            field.Structures.RemoveAt(field.Structures.Count-1);
            enemy.Velocity=Vector2.right;
            reports.Receive(new Sighting(enemy,2,"Scout"),2);
            Require(!planner.StillReported(mark,2),"A new report of movement did not cancel the shot");
            planner.Think(reports,2,false);
            Require(planner.SupportTarget(rockets,2,out _,out _,origin)==0 && planner.SupportTarget(tube,2,out _,out _,origin)==0,
                "Fire support followed a moving carrier");
            var hunter=Profile.Roster[(int)Role.AFT10];
            var hunters=field.Planner(new Force(-1,vale.home,"Test",0,Faction.China));
            hunters.Think(reports,2,false);
            Require(hunters.SupportTarget(hunter,2,out var tracked,out _,origin)>0 && tracked==enemy.Position,
                "A missile carrier ignored a moving vehicle under observation");

            var crew=new Section(1,1,Role.Guard,"Gun",town.Center,-1,field,200).Leader;
            crew.InTrench=true;
            reports.Receive(new Sighting(crew,3,"Scout"),3);
            planner.Think(reports,3,false);
            var close=Profile.Roster[(int)Role.TOS1A];
            Require(planner.SupportTarget(close,3,out _,out _,origin)==0 &&
                planner.SupportTarget(close,3,out _,out _,crew.Position-Vector2.right*150)>0,
                "Short-range battery ignored its firing envelope");
            var friends=Register(reports,field,Role.Line,crew.Position-Vector2.right*25,4);
            reports.Units[friends.Id].LastFireReport=4;
            planner.Think(reports,4,false);
            Require(planner.SupportTarget(close,4,out _,out _)==0 &&
                planner.SupportTarget(Profile.Roster[(int)Role.Badger],4,out _,out smoke,origin)>0 && smoke,
                "A nearby squad under fire needed a screen instead of explosives");
        }

        static void MortarApproach(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var desk=new CommandPost();
            var own=new Force(-1,vale.home,"Test",0);
            var ai=field.Planner(own,towns:new[]{town});
            // Both ends must also clear the spread around the midpoint, with room to advance.
            float spread=Skirmish.Barrage(Role.Mortar,own.Faction,Vector2.Distance(vale.home,town.Center),true,0).Radius;
            var from=town.Center-Vector2.up*(160+2*spread);
            Register(desk,field,Role.Line,from,1);
            var g=desk.Units[0];
            g.Position=from;
            TownChecks.Witness(town,-1,1);
            ai.Think(desk,1,false);
            var post=ai.Orders.Find(d=>d.Group==g.Id).Point;
            Require(town.Contains(post),"No incoming section on a clear flag");
            ReportMove(g,1,post);
            var far=Register(desk,field,Role.Mortar,vale.home,2);
            var mortar=Register(desk,field,Role.Mortar,vale.home,2);
            var target=town.Center+Vector2.right*100;
            var aim=(from+post)*.5f;
            mortar.Mission=new FireMission { Target=target, Offset=aim-target };
            var warning=new RollCall(mortar,3);
            ai.Think(desk,4,false);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"A hidden correction changed the approach");
            // Both warnings cross the march. Only staging behind the nearer aim allows progress.
            far.Mission=new FireMission { Target=town.Center };
            desk.ReportNow(5,far);
            desk.Receive(warning,5);
            ai.Think(desk,5,false);
            var stop=ai.Orders.Find(d=>d.Group==g.Id);
            Require(ai.Orders.Exists(d=>d.Group==g.Id && d.Kind==Directive.Move) &&
                Battlefield.DistanceToLine(aim,from,stop.Point)>Skirmish.DangerClose+spread &&
                (stop.Point-town.Center).sqrMagnitude<(from-town.Center).sqrMagnitude,
                "An accepted march crossed the corrected aim between two safe endpoints");
            // The formation puts the leader two metres closer to the warning, beyond a wall.
            var slot=Vector2.MoveTowards(stop.Point,aim,2);
            var wall=Vector2.MoveTowards(stop.Point,from,5);
            var across=Vector2.Perpendicular((stop.Point-from).normalized)*4;
            var survey=ai.PlanningMap.Routes;
            var span=survey.Wall(wall-across,wall+across);
            ReportMove(g,5,slot);
            ai.Think(desk,6,false);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"A formation offset restarted the march to the same mortar stop");
            survey.OpenWall(wall-across,wall+across,span);
            mortar.Mission.Offset=slot-target;
            desk.ReportNow(7,mortar);
            ai.Think(desk,7,false);
            int diverted=ai.Orders.FindIndex(d=>d.Group==g.Id && d.Point!=stop.Point);
            Require(diverted>=0,"A correction onto the staging point did not divert the march");
            stop=ai.Orders[diverted];
            ReportMove(g,7,stop.Point);
            g.Position=stop.Point;
            g.EnRoute=false;
            far.Mission=null;
            desk.ReportNow(8,far);
            mortar.Mission=null;
            ai.Think(desk,205,false);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"Relief moved before the ceasefire reached the desk");
            desk.Receive(new RollCall(mortar,206),207);
            ai.Think(desk,207,false);
            Require(ai.Orders.Exists(d=>d.Group==g.Id && town.Contains(d.Point)),"Ceasefire failed to release the staging point");
            ReportMove(g,207,ai.Orders.Find(d=>d.Group==g.Id).Point);
            g.ApplyOrder(new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Direct,OrderedAt=208 },town.Center);
            g.Acknowledged=++g.Issued;
            mortar.Mission=new FireMission { Target=town.Center };
            desk.Receive(new RollCall(mortar,209),210);
            ai.Think(desk,210,false);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"A mortar correction superseded a newer player order");
        }

        static void MortarDetour()
        {
            // The staged wall must be the only obstacle at the gate.
            var vale=CheckTerrain.Flat();
            var field=new Battlefield(vale);
            var town=new Town(field,1);
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),towns:new[]{town});
            var survey=ai.PlanningMap.Routes;
            var post=town.BlockCenter(1);
            var from=post+Vector2.right*68;
            var desk=new CommandPost();
            Register(desk,field,Role.Line,from,1);
            var g=desk.Units[0];
            g.Position=from;
            var crew=Register(desk,field,Role.Mortar,vale.home,1);
            var target=from+new Vector2(-1,61);
            float spread=Skirmish.Barrage(crew.Role,crew.Equipment,Vector2.Distance(crew.Position,target),true,0).Radius;
            var gate=from+new Vector2(-28,13+spread);
            var aim=gate+Vector2.up*42;
            // The uncorrected target also lies inside the waiting radius, beside a clear stretch.
            target+=Vector2.up*spread;
            // The straight leg clears the edge of the spread by 55 m. The gate is within 44 m of the aim.
            survey.Wall(new Vector2(gate.x,0),gate-Vector2.up*2);
            survey.Wall(gate+Vector2.up*2,new Vector2(gate.x,field.Height));
            Require(survey.Reachable(from,post,Travel.Foot) && !survey.OpenSegment(from,post,Travel.Foot),
                "Missing forced detour at the town gate");
            crew.Mission=new FireMission { Target=target };
            void Review(int tick)
            {
                g.ReportedAt=tick;
                ai.Think(desk,tick,false);
            }
            void Correct(int tick,Vector2 point)
            {
                crew.Mission.Offset=point-target;
                desk.ReportNow(tick,crew);
                Review(tick);
            }
            void Approach(int tick)
            {
                Require(ai.Orders.Exists(d=>d.Group==g.Id && town.Contains(d.Point)),"Safe detour stayed closed");
                ReportMove(g,tick-1,ai.Orders.Find(d=>d.Group==g.Id).Point);
                Correct(tick,aim);
                Require(ai.Orders.Exists(d=>d.Group==g.Id && d.Point==from),"Relief headed through a gate inside mortar fire");
                ReportMove(g,tick,from);
            }
            Correct(2,target);
            Approach(3);
            crew.Mission.Offset=default;
            Review(203);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"A hidden correction reopened the detour");
            Correct(204,target);
            Approach(205);
            var second=Register(desk,field,Role.Mortar,vale.home,205);
            second.Mission=new FireMission { Target=target, Offset=aim-target };
            desk.ReportNow(206,second);
            int expires=205+CommandPost.Expiry;
            Review(expires-1);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"The gate warning expired early");
            Review(expires);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"One expired report cleared another crew's identical aim");
            Review(expires+1);
            Approach(expires+2);
            ReportMove(g,expires+2,from+Vector2.right*32);
            Correct(expires+203,target);
            Require(g.EnRoute && !ai.Orders.Exists(d=>d.Group==g.Id),"A reopened detour displaced a newer player run");
        }

        static void ConquestSupport(Vale vale,Battlefield field)
        {
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,vale.home,"Test",0));
            var goal=vale.home+Vector2.up*330;
            for (int i=0;i<5;i++) Register(desk,field,Role.Line,vale.home+Vector2.up*(16+i),1);
            desk.BaseReport(0,goal,true,1);
            ai.Think(desk,1,false);
            var march=ai.Orders.FindAll(d=>d.Kind==Directive.Move && ai.Committed(d.Group));
            Require(march.Count>0,"Missing Conquest assembly orders");
            var leg=march[0];
            var g=desk.Units[leg.Group];
            ReportMove(g,1,leg.Point);

            // Only the correction reaches the march, and only a delivered ceasefire clears it.
            var crew=Register(desk,field,Role.Mortar,vale.home,1);
            var across=Vector2.Perpendicular((leg.Point-g.Position).normalized);
            var aim=Vector2.Lerp(g.Position,leg.Point,.5f)+across*Skirmish.DangerClose;
            crew.Mission=new FireMission { Target=aim+across*18, Offset=-across*18 };
            desk.ReportNow(2,crew);
            ai.Think(desk,2,false);
            var stop=ai.Orders.Find(d=>d.Group==g.Id);
            Require(stop.Group==g.Id && stop.Kind==Directive.Move && stop.Point!=leg.Point &&
                Battlefield.DistanceToLine(aim,g.Position,stop.Point)>Skirmish.DangerClose,
                "A corrected barrage failed to stop a Conquest march outside the blast area");
            g.Position=stop.Point;
            ReportMove(g,2,stop.Point);
            crew.Mission=null;
            ai.Think(desk,3,false);
            Require(!ai.Orders.Exists(d=>d.Group==g.Id),"An undelivered ceasefire restarted the march");
            desk.ReportNow(4,crew);
            ai.Think(desk,4,false);
            Require(ai.Orders.Exists(d=>d.Group==g.Id && d.Kind==Directive.Move && d.Point==leg.Point),
                "The march did not resume when the barrage ended");

            foreach (var move in march) desk.Units[move.Group].Position=move.Point;
            var left=Register(desk,field,Role.AntiArmor,vale.home+Vector2.up*30,5);
            var right=Register(desk,field,Role.AntiArmor,vale.home+Vector2.up*40,5);
            desk.Receive(new Sighting(501,5,"Carrier",goal,Vector2.down,Role.IFV),5);
            ai.Think(desk,5,false);
            Vector2 Bearing(Section team)
            {
                var move=ai.Orders.Find(d=>d.Group==team.Id);
                var delta=move.Point-goal;
                Require(move.Kind==Directive.Move && delta.magnitude<=desk.Units[team.Id].ATWeapon.Effective &&
                    field.Routes.Reachable(team.Position,move.Point,Travel.Foot) &&
                    field.ClearView(move.Point,team.Stats.Eye,goal,2.24f),
                    "A launcher lacked a reachable firing position against reported armour");
                return delta.normalized;
            }
            Require(Vector2.Angle(Bearing(left),Bearing(right))>=30,"Both launchers approached along the same bearing");
            // The carrier has gone and a tank comes instead. Against that there is no such ground, and no house here. They keep out of its reach and leave it to a gun.
            foreach (var team in new[]{left,right}) ReportMove(desk.Units[team.Id],5,ai.Orders.Find(d=>d.Group==team.Id).Point);
            desk.Contacts.Clear();
            desk.RetiredFixes[501]=6;
            desk.Receive(new Sighting(502,205,"Tank",goal,Vector2.down,Role.Tank),205);
            foreach (var team in new[]{left,right}) desk.Units[team.Id].ReportedAt=205;
            ai.Think(desk,205,false);
            foreach (var team in new[]{left,right})
            {
                var told=ai.Orders.Find(d=>d.Group==team.Id);
                var bound=told.Reason!=null ? told.Point : desk.Units[team.Id].Destination;
                Require(told.Building>=0 && told.Reason!=null || (bound-goal).magnitude>desk.Units[team.Id].ATWeapon.Effective ||
                    !field.ClearView(bound,team.Stats.Eye,goal,2.24f),$"A launcher goes to open ground {(bound-goal).magnitude:F0} m from a tank: {told.Reason}");
            }

            var rally=new CommandPost();
            var regroup=field.Planner(new Force(-1,vale.home,"Test",0));
            Register(rally,field,Role.Line,vale.home,1);
            var rear=Register(rally,field,Role.Line,vale.home+Vector2.up*120,1);
            var gun=Register(rally,field,Role.AFV,vale.home+Vector2.up*180,1);
            var carrier=rally.Units[gun.Id];
            var rifles=rally.Units[rear.Id];
            rifles.ApplyOrder(new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Withdraw },vale.home);
            carrier.ApplyOrder(new OrderDetails { Kind=Intent.Move },rear.Position);
            rifles.EnRoute=carrier.EnRoute=true;
            regroup.Think(rally,1,false);
            Require(!regroup.Orders.Exists(d=>d.Group==gun.Id && d.Kind==Directive.Move),
                "Assembly turned a carrier back before it reached the returning rifles");
            carrier.EnRoute=false;
            regroup.Think(rally,101,false);
            Require(regroup.Orders.Exists(d=>d.Group==gun.Id && d.Kind==Directive.Move && (d.Point-rear.Position).magnitude<30),
                "The carrier drove past the returning rifles to wait at the yard");
        }

        // What one squad of an army of ten can expect to lose to a reported weapon on the road it takes, as a share of what
        // the straight way would cost it.
        internal static float RoundIt(Battlefield field,Force own,Role role,Vector2 from,Vector2 to,Sighting weapon)
        {
            var desk=new CommandPost();
            for (int i=0;i<10;i++) Register(desk,field,i==0 ? role : Role.Line,from,1);
            desk.Receive(weapon,1);
            var g=desk.Units[0];
            field.Routes.NewTick(1);
            var fire=new KnownFire(field,own,desk).For(g.Stats,g.Equipment,0,0,g.Details,from,to);
            var road=FootRoute(field,from,to,fire);
            float Loss(List<Vector2> way) => fire.Way(from,way,0)-Routes.WalkLength(from,way);
            return Loss(road)/Loss(new List<Vector2>{to});
        }

        // A launcher team goes to a damaged house for the windows it has left, whatever their numbers, and no longer once
        // the windows on the tank have gone, though the tank hasn't moved.
        static void DamagedWindows()
        {
            var flat=CheckTerrain.Flat();
            var at=new Town(new Battlefield(flat),2).Center;
            Battlefield field=null;
            Town town=null;
            Structure house=null;
            Vector2 tank=default, door=default;
            List<int> Looking(Vector2 from)
            {
                var posts=new List<int>();
                for (int i=0;i<house.Holders.Length;i++)
                    if (Look.Through(field,house,i,from,2.24f,planning:Commander.Planning)) posts.Add(i);
                return posts;
            }
            bool Sees(Vector2 point) => field.ClearView(tank,2.24f,point,1.4f,Commander.Planning);
            // Damage that leaves only windows on the tank with a number beyond the count of posts still standing. The tank
            // must not have the door in view.
            bool Spared()
            {
                foreach (string model in new[]{"Farm","Mill","Barn","Apartments"})
                {
                    flat.props=new[]{new Vale.Prop { model=model,x=at.x+15,z=at.y+15,size=1,radius=3.6f }};
                    field=new Battlefield(flat);
                    town=new Town(field,2);
                    // The first two stand on every map.
                    house=field.Structures[2];
                    door=(house.Door-house.Center).normalized;
                    foreach (float left in new[]{.6f,.4f})
                    for (int corner=0;corner<4;corner++)
                    {
                        house.Integrity=left;
                        house.BreakOrigin=house.Corner(corner);
                        for (int turn=0;turn<360;turn+=15)
                        {
                            tank=house.Center+Person.Rotate(Vector2.up,turn)*40;
                            if (!town.Contains(tank) || house.Capacity<4 || Sees(house.Door) || Sees(house.Door+door*5)) continue;
                            var posts=Looking(tank);
                            if (posts.Count>0 && posts[0]>=house.Capacity) return true;
                        }
                    }
                }
                return false;
            }
            Require(Spared(),"No damage leaves a house only windows with a high number on a tank");

            // A second squad holds the street all along, or the team would keep its post for that reason alone.
            (Commander ai,CommandPost desk,Section team,Section relief) Post()
            {
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,house.Center+door*300,"Test",0),field.Structures,towns:new[]{town});
                return (ai,desk,Register(desk,field,Role.AntiArmor,house.Door+door*15,1),Register(desk,field,Role.Line,house.Door+door*15,1));
            }
            bool Sent((Commander ai,CommandPost desk,Section team,Section relief) side,int tick)
            {
                ReportAt(side.desk,side.team,house.Door+door*15,tick);
                ReportAt(side.desk,side.relief,house.Door+door*15,tick);
                side.desk.Receive(new Sighting(501,tick,"Tank",tank,Vector2.left,Role.Tank),tick);
                side.ai.Think(side.desk,tick,false);
                return side.ai.Orders.Exists(d=>d.Group==side.team.Id && d.Building==house.Id && d.Reason=="Hunt armour");
            }
            Require(Sent(Post(),2),$"A launcher team ignored window {Looking(tank)[0]} of a house with {house.Capacity} posts left");

            house.Integrity=1;
            var watch=Post();
            Require(Sent(watch,2),"A launcher team ignored a whole house with a window on the tank");
            foreach (int post in Looking(tank))
                house.StrikeWall(house.Port(post).World(house.Foundation+house.Floor+house.Storey(post)+1.38f),1,3);
            Require(Looking(tank).Count==0,"The windows on the tank are still there");
            Require(!Sent(watch,402),"A launcher team was sent to windows that had been shot away");
        }

        static void ArmourSurvey()
        {
            var flat=CheckTerrain.Flat();
            var field=new Battlefield(flat);
            ConquestSupport(flat,field);

            // The launcher is taking a flag beyond the tank. A hunt gets a firing order of its own.
            var town=new Town(field,2);
            var from=town.Center-Vector2.right*400;
            var gun=Vector2.Lerp(from,town.Center,.5f);
            var own=new Force(-1,from,"Test",0);
            var march=field.Planner(own,towns:new[]{town});
            var orders=new CommandPost();
            Register(orders,field,Role.AntiArmor,from,1);
            TownChecks.Witness(town,-1,1);
            var tank=new Sighting(502,1,"Tank",gun,Vector2.left,Role.Tank);
            orders.Receive(tank,1);
            march.Think(orders,1,false);
            var leg=march.Orders.Find(d=>d.Kind==Directive.Move && d.Group==0);
            Require(town.Contains(leg.Point) && RoundIt(field,own,Role.AntiArmor,from,leg.Point,tank)<=.5f,
                "A launcher on a town march walked past a reported tank");

            // A supply runner can be all that is left of an army. Its road still has a price in metres.
            var last=new CommandPost();
            last.Receive(tank,1);
            for (int i=0;i<16;i++)
            {
                var goal=gun+Person.Rotate(Vector2.up,i*22.5f)*150;
                float way=new KnownFire(field,own,last).For(Profile.Runner,Faction.Union,0,0,default,gun,goal).Way(gun,new List<Vector2>{goal},0);
                Require(way>=.999f*(goal-gun).magnitude && !float.IsInfinity(way),$"The last runner of an army reckons with a road of {way} m");
            }

            // A road past a reported tank can also leave the map, at any of its corners.
            for (int i=0;i<4;i++)
            {
                var corner=new Vector2(i%2*field.Size.Width,i/2*field.Size.Height);
                var inwards=new Vector2(1-i%2*2,1-i/2*2);
                var edge=new CommandPost();
                edge.Receive(new Sighting(503,1,"Tank",corner+inwards*30,Vector2.left,Role.Tank),1);
                Vector2 begin=corner+inwards*90, end=corner-inwards*12;
                var danger=new KnownFire(field,own,edge).For(Profile.Roster[(int)Role.Line],Faction.Union,0,0,default,begin,end);
                // Price the last two metres on the map. The next metre is quiet in either direction.
                foreach (var axis in new[]{Vector2.right*inwards.x,Vector2.up*inwards.y})
                {
                    var rim=corner+(inwards-axis)*30;
                    var inside=rim+axis*2;
                    float lastLeg=danger.Way(inside,rim);
                    int traced=danger.Traced;
                    float past=danger.Way(inside,rim-axis);
                    Require(lastLeg>2 && Mathf.Abs(past-lastLeg-1)<.001f && danger.Traced==traced,
                        $"Fire beyond the map at {rim}: {lastLeg} then {past}");
                    Require(danger.Way(rim-axis*3,rim-axis)==2 && danger.Traced==traced,$"Outside road saw fire at {rim}");
                    Require(!field.Routes.Fits(inside,rim-axis,1) && !field.Routes.Fits(rim-axis,inside,1),
                        $"A hull could leave the map at {rim}");
                }
                float way=danger.Way(begin,new List<Vector2>{end},0);
                Require(way>=.999f*(end-begin).magnitude && !float.IsInfinity(way),$"A road over corner {i} is reckoned at {way} m");
            }

            // A big battle reports more weapons than fit into the desk's memory of views. Each still counts by what it sees
            // itself, in whatever order the reports came.
            float Crowd(bool turned)
            {
                var reports=new CommandPost();
                for (int i=0;i<90;i++)
                {
                    int n=turned ? 89-i : i;
                    reports.Receive(new Sighting(600+n,1,"Tank",new Vector2(n%10+.5f,n/10+.5f)*.1f*new Vector2(field.Size.Width,field.Size.Height),
                        Vector2.left,Role.Tank),1);
                }
                Vector2 begin=new(20,20), end=new(field.Size.Width-20,field.Size.Height-20);
                return new KnownFire(field,own,reports).For(Profile.Roster[(int)Role.Line],Faction.Union,0,0,default,begin,end).Way(begin,new List<Vector2>{end},0);
            }
            Require(Crowd(false)==Crowd(true),$"Ninety reported tanks weigh {Crowd(false)} m in one order and {Crowd(true)} m in the other");

            // One crew has a clear flag to take while two reported tanks sit on the other one.
            var camp=new Town(field,0);
            var home=town.Center+(town.Center-camp.Center).normalized*90;
            var relief=field.Planner(new Force(-1,home,"Test",0),towns:new[]{camp,town});
            var report=new CommandPost();
            Register(report,field,Role.AntiArmor,home,1);
            report.Receive(new Sighting(501,1,"Tank",camp.Center,Vector2.left,Role.Tank),1);
            report.Receive(new Sighting(502,1,"Tank",camp.Center+Vector2.right*10,Vector2.left,Role.Tank),1);
            relief.Think(report,1,false);
            Require(relief.Orders.Exists(d=>d.Group==0 && d.Kind==Directive.Move && town.Contains(d.Point)),
                "The lone launcher ignored the open town beside a tank camp");

            var planner=field.Planner(new Force(-1,flat.home,"Test",0));
            var desk=new CommandPost();
            var at=flat.Size.Center;
            desk.Receive(new Sighting(501,1,"Tank",at,Vector2.left,Role.Tank),1);
            float reach=Profile.Roster[(int)Role.Tank].DirectRange;
            // On flat ground the first 16 probes finish east and only start the next bearing.
            var diagonal=at+new Vector2(.92388f,.38268f)*(reach-1);
            foreach (int tick in new[]{1,101})
            {
                planner.Think(desk,tick,false);
                Require(planner.picture.ArmourCovers(diagonal) && planner.picture.ArmourCovers(at+Vector2.right*reach) &&
                    !planner.picture.ArmourCovers(at+Vector2.right*(reach+1)), $"Open armour survey changed effective reach at tick {tick}");
            }
        }

        // What a road past a reported gun costs, where it leads and how it is drawn go by the ground as the traveller's side
        // knows it, for a person's squads and the computer's alike. What the enemy has put there makes no difference until
        // somebody has seen it.
        static void UnseenCover()
        {
            foreach (int side in new[]{1,-1})
            {
                // A squad three hundred metres to one side of a place, to be sent as far to the other side of it.
                (Skirmish game,Section team,Group unit,Vector2 place) Stage(Vale vale=null)
                {
                    var game=new Skirmish(vale ?? CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true),17);
                    var place=game.Map.Size.Center;
                    var team=game.StageCheck(side,Role.Line,place-Vector2.right*300);
                    var unit=game.Desk(side).Units[team.Id];
                    unit.Busy=false;
                    return (game,team,unit,place);
                }
                void March(Skirmish game,Group unit) =>
                    Require(game.Move(unit,game.Map.Size.Center+Vector2.right*300),"The squad refused to march");
                void Report(Skirmish game,Vector2 at,Role role,int post=-1) =>
                    game.Desk(side).Receive(new Sighting(501,game.Ticks,"Scout",at,Vector2.left,Profile.Roster[(int)role],post),game.Ticks);
                Site Tent(Skirmish game,Vector2 at)
                {
                    var foe=game.Of(-side);
                    var tent=new Site { Side=-side,Type=Works.ForwardBase,Position=at };
                    game.Map.BlockRect(at,0,tent.Plan.Width,tent.Plan.Depth,footprint:true);
                    game.Map.AddService(tent,foe.Faction);
                    foe.Sites.Add(tent);
                    return tent;
                }

                // Past a tank without a tent beside it, with one nobody has seen until later, and with one that was reported
                // before. The same on a machine that draws nothing.
                (List<Vector2> drawn,List<(int tick,Vector2 point)> walked,uint after) Walk(bool raised,bool reported=false,bool draws=true)
                {
                    var (game,team,unit,place)=Stage();
                    var tent=raised ? Tent(game,place+Vector2.up*24) : null;
                    if (reported) tent.Seen=true;
                    Report(game,place,Role.Tank);
                    March(game,unit);
                    var walked=new List<(int,Vector2)>();
                    List<Vector2> drawn=null;
                    for (int i=0;i<500;i++)
                    {
                        uint before=game.LanFingerprint();
                        if (draws) game.UpdateCourse(unit);
                        Require(game.LanFingerprint()==before,"Drawing a road changed the battle");
                        drawn??=new(unit.Course);
                        game.Tick();
                        if (i<400)
                        {
                            // Routes can share the first turn. Keep the path with its target at each tick.
                            walked.Add((i,team.Leader.RoadTarget));
                            foreach (var point in team.Leader.Way.path) walked.Add((i,point));
                        }
                        else if (raised) tent.Seen=true;
                    }
                    return (drawn,walked,game.LanFingerprint());
                }
                var bare=Walk(false);
                var unseen=Walk(true);
                var seen=Walk(true,true);
                Require(unseen.drawn.SequenceEqual(bare.drawn) && unseen.walked.SequenceEqual(bare.walked),
                    $"A tent side {side} hasn't seen bends its road past a tank: drawn {string.Join(" ",unseen.drawn)} for {string.Join(" ",bare.drawn)}");
                Require(!seen.drawn.SequenceEqual(bare.drawn) && !seen.walked.SequenceEqual(bare.walked),$"Side {side} knows of a tent and makes no use of it");
                Require(Walk(true,draws:false).after==unseen.after,"Two machines parted because one of them drew the road");

                // What hides a road from a gun, or opens it to one, changes its price from the moment it is known, for whoever
                // walks it and where it is drawn.
                void Screen(string what,Vale vale,Func<Skirmish,Group,Vector2> aim,Action<Skirmish,Vector2> put,Action<Skirmish> tell,
                    bool opens=false)
                {
                    (float walked,float drawn) Past(Skirmish game,Group unit,Vector2 point)
                    {
                        var along=Vector2.Perpendicular(point-game.Map.Size.Center).normalized*10;
                        unit.Position=point-along;
                        unit.EnRoute=true;
                        unit.ApplyOrder(new OrderDetails { Kind=Intent.Move },point+along);
                        unit.ClearCourse();
                        // The road is looked for first and weighed when it is due for another look.
                        game.UpdateCourse(unit);
                        unit.CourseReview=0;
                        game.UpdateCourse(unit);
                        return (game.Of(side).Known.For(unit.Stats,unit.Equipment,0,0,default,unit.Position,unit.Destination)
                            .Way(unit.Position,new List<Vector2>{unit.Destination},0),unit.CourseCost);
                    }
                    var (empty,_,first,_)=Stage(vale);
                    var open=Past(empty,first,aim(empty,first));
                    var (game,_,unit,_)=Stage(vale);
                    var at=aim(game,unit);
                    put(game,at);
                    var still=Past(game,unit,at);
                    tell(game);
                    var told=Past(game,unit,at);
                    Require(still==open && told.walked>open.walked==opens && told.drawn>open.drawn==opens && told!=open,
                        $"{what} makes the road {still} m long for side {side}, which hasn't seen it, and {told} m once it has, instead of {open} m");
                }
                var farm=CheckTerrain.Flat();
                farm.props=new[]{new Vale.Prop { model="Farm",x=farm.Size.Center.x,z=farm.Size.Center.y,size=1,radius=3.6f }};
                Screen("A tent before a window",farm,(game,unit) =>
                {
                    var house=game.Map.StructureAt(farm.Size.Center);
                    int post=-1;
                    Vector2 point;
                    do point=house.Center+(house.Port(++post)-house.Center).normalized*60;
                    while (!Look.Through(game.Map,house,post,point,unit.Stats.Eye,planning:Commander.Planning));
                    Report(game,house.Post(post),Role.Guard,post);
                    return point;
                },(game,point) => Tent(game,Vector2.Lerp(farm.Size.Center,point,.6f)),game => game.Of(-side).Sites[^1].Seen=true);

                // Bags hide a man who is in a shell hole. Roads are weighed at the middle of cells four metres wide.
                Vector2 Hollow(Skirmish game,bool dug,bool walled)
                {
                    var place=game.Map.Size.Center;
                    var point=new Vector2(Mathf.Floor(place.x/4)*4+2,Mathf.Floor(place.y/4)*4+62);
                    Report(game,place,Role.Tank);
                    if (dug) game.Crater(point.World(game.Map.CollisionFloor(point)),BlastCharge.Howitzer);
                    if (dug) game.Map.KnownCraters(side).Stamp(game.Map.Craters.Holes[0]);
                    if (walled) game.Map.Fence(Works.Sandbags,point+new Vector2(-8,-4),point+new Vector2(8,-4));
                    return point;
                }
                Screen("A shell hole behind bags",null,(game,_) => Hollow(game,false,true),
                    (game,point) => game.Crater(point.World(game.Map.CollisionFloor(point)),BlastCharge.Howitzer),
                    game => game.Map.KnownCraters(side).Stamp(game.Map.Craters.Holes[0]));
                Screen("A wall that is being laid before a shell hole",null,(game,_) => Hollow(game,true,false),
                    (game,point) =>
                    {
                        var wall=new Assignment { Type=Works.Sandbags,Side=-side,Start=point+new Vector2(-8,-4),End=point+new Vector2(12,-4),Laid=16 };
                        wall.Path.Add(wall.Start);
                        wall.Path.Add(wall.End);
                        wall.Measure();
                        game.Of(-side).AddWork(wall);
                        game.Map.BlockLine(wall.Type,wall.Start,wall.Along(wall.Laid));
                    },game => game.Of(-side).Works.Clear());

                // A ridge thirty metres away hides him until a shell breaks its crest.
                var ridge=CheckTerrain.Flat();
                var middle=ridge.Size.Center;
                int crest=(int)middle.y+30;
                for (int z=-8;z<=8;z++)
                for (int x=-60;x<=60;x++)
                    ridge.levels[(crest+z)*(ridge.Size.Width+1)+(int)middle.x+x]=checked((short)(Mathf.Max(0,240-30*Mathf.Abs(z))));
                Screen("A shell hole in a ridge",ridge,(game,_) => Hollow(game,false,false),(game,point) =>
                {
                    var at=Vector2.Lerp(middle,point,(crest-middle.y)/(point.y-middle.y));
                    game.Crater(at.World(game.Map.CollisionFloor(at)),BlastCharge.Howitzer);
                },game => game.Map.KnownCraters(side).Stamp(game.Map.Craters.Holes[0]),opens:true);

                // Mines, and wire that is still being laid, lie across the straight way. It is taken and drawn straight.
                {
                    var (game,team,unit,place)=Stage();
                    var crew=game.Desk(-side).Units[game.StageCheck(-side,Role.Engineer,place+new Vector2(60,8)).Id];
                    crew.Busy=false;
                    Require(game.Mines.Order(crew,FieldOp.AP,place+Vector2.right*60,true)==null,"The engineers laid no mines");
                    var wire=new Assignment { Type=Works.Wire,Side=-side,Start=place-Vector2.up*15,End=place+Vector2.up*15,Done=.5f };
                    wire.Path.Add(wire.Start);
                    wire.Path.Add(wire.End);
                    wire.Measure();
                    game.Of(-side).AddWork(wire);
                    while (!game.Mines.All[0].Armed) game.Tick();
                    March(game,unit);
                    game.UpdateCourse(unit);
                    Require(unit.Course.Count==1,$"The drawn road gives away mines or wire side {side} hasn't seen: {string.Join(" ",unit.Course)}");
                    for (int i=0;i<200;i++) game.Tick();
                    Require(!game.Mines.All[0].SeenBy(side) && team.Leader.StepsLeft==1 && team.Leader.RoadTarget==unit.Destination,
                        $"A squad of side {side} avoided mines or wire nobody had seen");
                    game.Map.Fence(wire.Type,wire.Start,wire.End);
                    game.UpdateCourse(unit);
                    Require(unit.Course.Count>1,"A road is drawn through finished wire, which everybody sees");
                }

                // Looked for a piece in each picture, the road comes out the same, and no picture does more than its piece.
                {
                    var (game,_,unit,place)=Stage();
                    Report(game,place,Role.Tank);
                    March(game,unit);
                    game.UpdateCourse(unit);
                    var whole=new List<Vector2>(unit.Course);
                    unit.ClearCourse();
                    var shown=new List<Group>{ unit };
                    int pictures=0;
                    while (unit.CourseRevision<0 && pictures++<1000)
                    {
                        long cells=game.Map.Routes.Expanded;
                        game.UpdateCourses(shown);
                        Require(game.Map.Routes.Expanded-cells<=Skirmish.WayWork,"One picture looked for the whole road");
                    }
                    Require(pictures>1 && whole.Count>1 && unit.Course.SequenceEqual(whole),
                        $"In {pictures} pictures the road past a tank became {string.Join(" ",unit.Course)} instead of {string.Join(" ",whole)}");
                }
            }
        }

        static void ArriveTogether(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            var house=new Structure(0,"Farm","North",town.Center+Vector2.up*45,0,3.7f,new Routes(),town.Center);
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),new[]{house},towns:new[]{town});
            var far=town.Center-Vector2.up*300;
            Station(desk,field,Role.Line,far,1);
            var partner=desk.Units[0];
            desk.Receive(new Sighting(502,1,"Window",house.Post(0),Vector2.down,Role.Line),1);
            ai.Think(desk,1,false);
            ReportMove(partner,1,ai.Orders.Find(d=>d.Group==partner.Id).Point);
            var edge=town.Center-Vector2.up*(Town.SearchRadius+38);
            Station(desk,field,Role.Line,edge,101);
            var near=desk.Units[1];
            partner.Position=far+Vector2.up*5;
            desk.Receive(new Sighting(502,101,"Window",house.Post(0),Vector2.down,Role.Line),101);
            ai.ReviewWithFreshReports(desk,101,false);
            var order=ai.Orders.Find(d=>d.Group==near.Id);
            Require(order.Reason=="Wait for the others" && order.Point==edge,"A squad at the edge went in alone while another was on its way");
            // The other squad stops getting closer: nobody waits for it any longer.
            ReportMove(near,101,edge);
            desk.Receive(new Sighting(502,901,"Window",house.Post(0),Vector2.down,Role.Line),901);
            ai.ReviewWithFreshReports(desk,901,false);
            Require(ai.Orders.Exists(d=>d.Group==near.Id && d.Point!=edge && (d.Point-town.Center).sqrMagnitude<(edge-town.Center).sqrMagnitude),
                "A squad went on waiting for one that had stopped coming");
        }

        static void AnotherWayIn(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            var house=new Structure(0,"Farm","North",town.Center+Vector2.up*11,0,3.7f,new Routes(),town.Center);
            var from=town.Center-Vector2.up*220;
            // Where the next squad is sent, long after the spot itself is quiet again.
            Vector2 NextWay(Vector2? bledAt)
            {
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,vale.home,"Test",0),new[]{house},towns:new[]{town});
                var first=Station(desk,field,Role.Line,from,1);
                var g=desk.Units[0];
                void Window(int tick) => desk.Receive(new Sighting(503,tick,"Window",house.Post(0),Vector2.down,Role.Line),tick);
                Window(1);
                ai.Think(desk,1,false);
                ReportMove(g,1,ai.Orders.Find(d=>d.Group==g.Id).Point);
                if (bledAt is Vector2 spot)
                {
                    // A man falls on the way in.
                    first.People[1].Health=Condition.Dead;
                    ReportAt(desk,first,spot,101);
                    g.EnRoute=true;
                }
                Window(101);
                ai.Think(desk,101,false);
                Station(desk,field,Role.Line,from,1201);
                Window(1201);
                ai.ReviewWithFreshReports(desk,1201,false);
                var next=ai.Orders.Find(d=>d.Group==desk.Units[1].Id);
                Require(next.Reason!=null,"No second squad sent to the held town");
                return next.Point;
            }
            var usual=NextWay(null);
            Require(Vector2.Angle(NextWay(usual)-town.Center,usual-town.Center)>30,"The next squad went the way the last one was bled");
        }

        static void LiesInWait(Vale vale)
        {
            // Their guard with nobody about holds its fire of its own accord.
            var town=new Skirmish(vale,new MatchRules(BattleMode.TownControl),1);
            var held=town.Towns.OrderBy(t=>(t.Center-town.Rival.Yard).sqrMagnitude).First();
            var house=town.Map.Structures.Where(b=>b.BuiltBy==0 && b.Holdable && Structure.Enterable(b.Model) && held.Contains(b.Door) && b.Capacity>=8)
                .OrderBy(b=>(b.Center-held.Center).sqrMagnitude).Skip(1).First();
            foreach (var man in town.Sections(-1).Where(c=>c.Stats.CanCapture).SelectMany(c=>c.People)) man.ResolveInjury(town.Map,true,0,town.Ticks);
            var guard=town.StageCheck(-1,Role.Line,house.Door);
            guard.NextReport=1;
            town.Garrison(town.Desk(-1).Units[guard.Id],house);
            Require(town.Wait(()=>guard.Lying,60),"A guard with nobody about did not lie in wait");

            (Skirmish game,Section lying,Section passer) Scene(bool quiet)
            {
                var game=CheckTerrain.Flat().Encounter();
                var at=game.Map.Size.Center;
                var lying=game.StageCheck(-1,Role.Line,at);
                var up=at+Vector2.up*(Commander.CloseReach+35);
                var passer=quiet ? game.StageQuiet(1,Role.Line,up) : game.StageCheck(1,Role.Line,up);
                lying.LieInWait(game.Ticks);
                return (game,lying,passer);
            }
            static int Rounds(Section team) => team.People.Sum(p=>p.Ammo);
            static void Walk(Section team,float along)
            {
                var from=team.Leader.Position;
                foreach (var p in team.People) p.Put(p.Position+(along-from.y)*Vector2.up);
            }

            var (walk,squad,stroller)=Scene(quiet:true);
            int loaded=Rounds(squad);
            walk.Wait(()=>false,5);
            Require(squad.Lying && squad.NearestSeen(walk.Ticks)<Person.RifleRange && Rounds(squad)==loaded,"A squad lying in wait fired early");
            Walk(stroller,walk.Map.Size.Center.y+Commander.CloseReach*.6f);
            Require(walk.Wait(()=>!squad.Lying && Rounds(squad)<loaded,10),"Nobody opened on men who walked into the ambush");

            (walk,squad,stroller)=Scene(quiet:true);
            walk.Wait(()=>false,5);
            Walk(stroller,stroller.Leader.Position.y+25);
            Require(walk.Wait(()=>!squad.Lying,10),"A squad lay quiet while the men it had in view drew away");

            (walk,squad,_)=Scene(quiet:false);
            Require(walk.Wait(()=>!squad.Lying,10),"A squad under fire went on lying in wait");

            (walk,squad,_)=Scene(quiet:true);
            walk.StageCheck(-1,Role.Line,walk.Map.Size.Center+Vector2.right*30);
            Require(walk.Wait(()=>!squad.Lying,10),"A squad lay quiet beside a friend who was shooting");

            // His own held squad says when they are that near, once, and leaves the word to him.
            var cue=CheckTerrain.Flat().Encounter();
            var middle=cue.Map.Size.Center;
            var waiting=cue.StageQuiet(1,Role.Line,middle);
            var walker=cue.StageQuiet(-1,Role.Line,middle+Vector2.up*(Commander.CloseReach+35));
            int Calls() => cue.Desk(1).Log.Count(x=>x.Text.EndsWith("Enemy in our sights"));
            loaded=Rounds(waiting);
            cue.Wait(()=>false,5);
            Require(!waiting.InSights(cue.Ticks) && Calls()==0,"A held squad called an enemy it would mostly miss");
            Walk(walker,middle.y+Commander.CloseReach*.6f);
            Require(cue.Wait(()=>waiting.InSights(cue.Ticks),10),"A held squad never said the enemy was in its sights");
            cue.Wait(()=>false,15);
            Require(Calls()==1 && waiting.HoldFire && Rounds(waiting)==loaded,"A held squad said it over and over, or opened by itself");
        }

        static void ScreenedApproach(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            var house=new Structure(0,"Farm","North",town.Center+Vector2.up*11,0,3.7f,new Routes(),town.Center);
            var from=town.Center-Vector2.up*160;
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,vale.home,"Test",0,faction:faction),new[]{house},towns:new[]{town});
                Register(desk,field,Role.Line,from,1);
                var g=desk.Units[0];
                g.Position=from;
                ai.Think(desk,1,false);
                ReportMove(g,1,ai.Orders.Find(d=>d.Group==g.Id).Point);
                Sighting Window(int tick) => new(500,tick,"Window",house.Post(0),Vector2.down,Role.Line);
                desk.Receive(Window(101),101);
                ai.Think(desk,101,false);
                var stop=ai.Orders.Find(d=>d.Group==g.Id);
                Require(ai.Orders.Count==1 && stop.Kind==Directive.Move && !town.Contains(stop.Point) &&
                    Mathf.Abs(stop.Point.x-town.Center.x)>Town.SearchRadius*.5f && (stop.Point-town.Center).sqrMagnitude<(from-town.Center).sqrMagnitude,
                    faction+" continued straight at a reported occupied window");
                ReportMove(g,101,from,OrderReply.Unreachable);
                desk.Receive(Window(301),301);
                ai.Think(desk,301,false);
                Require(ai.Orders.Count==0,faction+" repeated a blocked route before giving relief a chance");
                desk.Receive(Window(701),701);
                ai.Think(desk,701,false);
                var next=ai.Orders.Find(d=>d.Group==g.Id);
                Require(ai.Orders.Count==1 && next.Kind==Directive.Move && !town.Contains(next.Point) &&
                    (next.Point-stop.Point).sqrMagnitude>40 && (next.Point-town.Center).sqrMagnitude<(from-town.Center).sqrMagnitude,
                    faction+" retried the blocked flank or went straight through the defended square");
                ReportMove(g,701,next.Point);
                g.ReportedAt=701;
                g.Position=next.Point;
                g.EnRoute=false;
                var mortar=Register(desk,field,Role.Mortar,vale.home,702);
                mortar.Mission=new FireMission { Target=town.Center };
                desk.ReportNow(900,mortar);
                desk.Receive(Window(901),901);
                ai.Think(desk,901,false);
                Require(!ai.Orders.Exists(d=>d.Group==g.Id),faction+" abandoned cover while every entry crossed friendly fire");
                mortar.Mission=null;
                desk.ReportNow(902,mortar);
                ai.Think(desk,902,false);
                Require(ai.Orders.Exists(d=>d.Group==g.Id && d.Kind==Directive.Move && town.Contains(d.Point) &&
                    d.Point!=town.Center && !house.Contains(d.Point)),faction+" circled the town without entering capture range");
            }

            // On open ground there is no cover. In town the route planner can accept a short
            // crossing under fire to reach a screened post, so that would test a different choice.
            field=new Battlefield(CheckTerrain.Flat());
            town=TownChecks.Seen(field,2);
            var reports=new CommandPost();
            var own=new Force(-1,vale.home,"Test",0);
            var planner=field.Planner(own,towns:new[]{town});
            from=town.Center-Vector2.up*(VehicleLibrary.MountedRange+60);
            Register(reports,field,Role.Line,from,1);
            var team=reports.Units[0];
            team.Position=from;
            reports.Receive(new Sighting(501,1,"Armour",town.Center,Vector2.left,Role.AFV),1);
            planner.Think(reports,1,false);
            Require(planner.Orders.Count==1 && (planner.Orders[0].Point-town.Center).magnitude>VehicleLibrary.MountedRange,
                "Unsupported infantry walked into the reported gun's reach");
            var to=planner.Orders[0].Point;
            field.Routes.NewTick(1);
            var risk=new KnownFire(field,own,reports).For(team.Stats,team.Equipment,0,0,team.Details,from,to);
            var gun=planner.picture.Threats[0];
            foreach (var end in FootRoute(field,from,to,risk))
            {
                int steps=Mathf.CeilToInt(Vector2.Distance(from,end));
                for (int i=1;i<=steps;i++)
                {
                    var at=Vector2.Lerp(from,end,(float)i/steps);
                    Require(!Look.InReach((at-gun.At).sqrMagnitude,gun.Reach) || !gun.Sees(field,at),
                        $"Unsupported infantry walked into the reported gun's sight at {at}");
                }
                from=end;
            }
            ReportMove(team,1,planner.Orders[0].Point);
            team.Position=team.Destination;
            team.EnRoute=false;
            reports.Receive(new Sighting(501,201,"Armour",town.Center+Vector2.right*(VehicleLibrary.MountedRange+55),Vector2.left,Role.AFV),201);
            planner.Think(reports,201,false);
            Require(planner.Orders.Exists(d=>d.Group==team.Id && town.Contains(d.Point)),
                "A newer report of departing armour left the relief section waiting");
        }

        static void PendingFlank(Battlefield field)
        {
            var vale=field.Layout;
            var town=TownChecks.Seen(field,2);
            var desk=new CommandPost();
            // One squad is no match for whoever is there. This town is worth it all the same.
            var ai=new Commander(new Force(-1,vale.home,"Test",0),field.Survey(),towns:new[]{town}) { PreferredTown=0 };
            var from=town.Center-Vector2.up*160;
            var team=Register(desk,field,Role.Line,from,1);
            var g=desk.Units[team.Id];
            g.Position=team.Leader.Position=from;
            desk.Receive(new Sighting(501,1,"Guard",town.Center,Vector2.down,Role.Line),1);
            ai.Think(desk,1,false);
            Require(ai.Orders.Count==1 && !town.Contains(ai.Orders[0].Point),"Missing outer flank");
            ReportMove(g,1,from,OrderReply.Unreachable);
            ai.Think(desk,601,false);
            Require(ai.Orders.Count==1 && town.Contains(ai.Orders[0].Point) && ai.Orders[0].Point!=town.Center,
                "An expired warning prevented a blocked flank retry");
            var retry=ai.Orders[0].Point;
            g.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=601 },retry);
            team.LastOrder=team.LastReceived=++g.Issued;
            team.Accepted=g.Details;
            team.Destination=retry;
            team.Leader.Duty=Duty.Moving;
            team.Respond("Moving",OrderReply.Acknowledged);
            var late=new RollCall(team,603);

            var crew=Register(desk,field,Role.Mortar,vale.home,601);
            var side=Vector2.Perpendicular((retry-from).normalized);
            var target=(from+retry)*.5f+side*55;
            float spread=Skirmish.Barrage(crew.Role,crew.Equipment,Vector2.Distance(crew.Position,target),true,0).Radius;
            crew.Mission=new FireMission { Target=target+side*spread };
            desk.ReportNow(602,crew);
            crew.Mission.Offset=-side*15;
            var correction=new RollCall(crew,603);
            ai.Think(desk,603,false);
            Require(g.Pending && !ai.Orders.Exists(d=>d.Group==g.Id),"A hidden correction stopped a pending retry");
            desk.Receive(correction,604);
            ai.Think(desk,604,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==g.Id && ai.Orders[0].Kind==Directive.Move &&
                !town.Contains(ai.Orders[0].Point) &&
                Battlefield.DistanceToLine(correction.MissionAim,from,ai.Orders[0].Point)>Skirmish.DangerClose+spread,
                "A pending retry waited for acknowledgement before respecting the corrected aim");

            // A player run replaces the diversion in the same tick and shares its move purpose.
            var move=new OrderDetails { Kind=Intent.Move,OrderedAt=604 };
            g.ApplyOrder(move,ai.Orders[0].Point);
            ++g.Issued;
            var run=Vector2.Lerp(from,retry,.5f);
            g.ApplyOrder(move,run);
            ++g.Issued;
            desk.Receive(late,605);
            ai.Think(desk,605,false);
            Require(g.Pending && g.Destination==run && !ai.Orders.Exists(d=>d.Group==g.Id),
                "A late acknowledgement let a mortar diversion replace a pending player run");
            team.LastOrder=team.LastReceived=g.Issued;
            team.Accepted=move;
            team.Destination=run;
            desk.ReportNow(606,team);
            ai.Think(desk,805,false);
            Require(!g.Pending && g.EnRoute && g.Destination==run && !ai.Orders.Exists(d=>d.Group==g.Id),
                "A cancelled retry interrupted the accepted run");
            team.Leader.Position=run;
            team.Leader.Duty=Duty.Waiting;
            crew.Mission=null;
            desk.ReportNow(806,team,crew);
            ai.Think(desk,806,false);
            Require(ai.Orders.Exists(d=>d.Group==g.Id && town.Contains(d.Point)),
                "A superseded flank or mortar stop blocked a fresh assignment after the run");
        }

        static void ReportPost(Group guard,Structure house,int tick)
        {
            guard.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=tick,Building=house.Id },house.Door);
            guard.Acknowledged=++guard.Issued;
            guard.Garrison=house.Id;
            guard.Held=1;
            guard.Position=house.Post(0);
        }

        static void CounterMarch(Battlefield field)
        {
            var flag=new Town(field,2);
            var rear=new Town(field,4);
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,field.Opposite,"Test",0),towns:new[]{flag,rear});
            for (int t=0;t<Town.Seconds;t++) { flag.Advance(false,true); rear.Advance(false,true); }
            ai.Think(desk,1,false);
            void Lose(Town town)
            {
                for (int t=0;t<2*Town.Seconds;t++) town.Advance(true,false);
            }
            Lose(flag);
            var start=Vector2.Lerp(flag.Center,rear.Center,.5f);
            Station(desk,field,Role.Line,start,801);
            var point=desk.Units[0];
            ai.Think(desk,801,false);
            var order=ai.Orders.Find(d=>d.Group==point.Id && d.Kind==Directive.Move);
            Require(order.Reason!=null && flag.Contains(order.Point),"No immediate counterattack after a flag loss");
            ReportMove(point,801,order.Point);
            point.Position=Vector2.MoveTowards(start,order.Point,20);
            // Two closer reserves now compete for the same front. The point squad is already on its way.
            for (int i=0;i<Town.FrontBlocks;i++)
                Station(desk,field,Role.Guard,Vector2.MoveTowards(flag.Center,start,Town.SearchRadius+i),1201);
            ai.ReviewWithFreshReports(desk,1201,false);
            Require(!ai.Orders.Exists(d=>d.Group==point.Id),"A progressing counterattack was recalled");
            point.Position=Vector2.MoveTowards(point.Position,order.Point,30);
            Lose(rear);
            ai.ReviewWithFreshReports(desk,2001,false);
            Require(ai.Orders.Exists(d=>d.Group==point.Id && d.Kind==Directive.Move && rear.Contains(d.Point)),
                "A new loss failed to divert the counterattack");
        }

        static void LoadedDelivery(Vale vale,Battlefield field)
        {
            foreach (var (near,spare) in new[]{(false,true),(true,false),(false,false)})
            {
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,vale.home,"Test",0,Faction.Frontier),towns:new[]{new Town(field,4)});
                Station(desk,field,Role.Hauler,vale.home,1);
                Station(desk,field,Role.AntiArmor,vale.home,1);
                var truck=desk.Units[0];
                ai.Think(desk,1,false);
                desk.Units[1].Riding=truck;
                ai.ReviewWithFreshReports(desk,201,false);
                var drive=ai.Orders.Find(d=>d.Group==truck.Id && d.Kind==Directive.Move);
                Require(drive.Reason!=null,"Loaded truck never left");
                ReportMove(truck,201,drive.Point);
                truck.Position=near ? Vector2.MoveTowards(drive.Point,vale.home,30) : Vector2.MoveTowards(vale.home,drive.Point,60);
                var more=Station(desk,field,Role.Guard,vale.home,401);
                var free=spare ? Station(desk,field,Role.Hauler,vale.home,401) : null;
                ai.ReviewWithFreshReports(desk,401,false);
                Require(ai.Orders.Exists(d=>d.Group==truck.Id && d.Kind==Directive.Move)==(!near && !spare),
                    $"Wrong loaded pickup with near={near}, spare={spare}");
                if (spare) Require(ai.Orders.Exists(d=>d.Group==more.Id && d.Kind==Directive.Board && d.Building==free.Id),
                    "The spare truck was passed over");
            }
        }

        static void BlockOrders(Vale vale,Battlefield field)
        {
            // One squad beyond the yard's own town brings less than half of its pay, two together all of it. So the
            // opening pair goes on together, and the nearest town is left to the next squad.
            var five=new Town[5];
            for (int i=0;i<five.Length;i++) five[i]=new Town(field,i);
            var opening=new CommandPost();
            var scout=field.Planner(new Force(-1,vale.home,"Test",0),towns:five);
            for (int i=0;i<2;i++) Register(opening,field,Role.Line,vale.home,1);
            var truck=Register(opening,field,Role.Hauler,vale.home,1);
            scout.Think(opening,1,false);
            // The driver hears with the first squad where they are going.
            var boards=scout.Orders.FindAll(d=>d.Group!=truck.Id);
            Require(boards.Count==2 && boards.TrueForAll(d=>d.Group is 0 or 1 && d.Kind==Directive.Board && d.Building==truck.Id) &&
                boards[0].Group!=boards[1].Group,"The opening pair split up before boarding");
            var ride=scout.Orders.Find(d=>d.Group==truck.Id);
            for (int i=0;i<2;i++) opening.Units[i].Riding=opening.Units[truck.Id];
            scout.ReviewWithFreshReports(opening,201,false);
            Require(!scout.Orders.Exists(d=>d.Group==truck.Id && d.Point!=ride.Point),"The truck was sent elsewhere once they were aboard");
            var driver=opening.Units[truck.Id];
            Require(ride.Group==truck.Id && ride.Kind==Directive.Move,"The truck never left the yard");
            ReportMove(driver,201,ride.Point);
            ReportAt(opening,truck,ride.Point,601);
            scout.ReviewWithFreshReports(opening,601,false);
            Require(scout.Orders.Exists(d=>d.Group==truck.Id && d.Kind==Directive.Unload) &&
                Array.Exists(five,t=>t!=five[0] && Vector2.Distance(t.Center,ride.Point)<=Town.SearchRadius &&
                    scout.Orders.Exists(d=>d.Group==0 && t.Contains(d.Point)) && scout.Orders.Exists(d=>d.Group==1 && t.Contains(d.Point))),"The opening pair split up or stayed at the nearest town");
            var towns=new[]{new Town(field,0),new Town(field,2),new Town(field,4)};

            // A town left open later needs a block each.
            const int late=180*Production.TicksPerSecond;
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),towns:towns);
            var first=Register(desk,field,Role.Line,vale.home,late+1);
            var second=Register(desk,field,Role.Line,vale.home,late+1);
            ai.Think(desk,late+1,false);
            var a=ai.Orders.Find(d=>d.Group==first.Id).Point;
            var b=ai.Orders.Find(d=>d.Group==second.Id).Point;
            var town=System.Array.Find(towns,t=>t.Contains(a));
            Require(town!=null && town.Contains(b) && town.BlockAt(a)!=town.BlockAt(b),
                "The opening pair did not take separate blocks of the same town");
            var guard=desk.Units[first.Id];
            guard.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=late+1 },a);
            ++guard.Issued;
            ai.Think(desk,late+201,false);
            Require(guard.Pending && ai.Orders.Count==1 && ai.Orders[0].Group==second.Id && ai.Orders[0].Point==b,
                "A pending order lost its block reservation");
            ReportAt(desk,first,a,late+202);
            ReportAt(desk,second,a,late+202);
            ai.Think(desk,late+401,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==second.Id && town.Contains(ai.Orders[0].Point) &&
                town.BlockAt(ai.Orders[0].Point)!=town.BlockAt(a),"Two idle sections stayed on one block");
            ReportAt(desk,second,b,late+402);

            var people=new System.Collections.Generic.List<Person>(first.People);
            people.AddRange(second.People);
            for (int i=0;i<Town.BlockCount;i++)
            {
                if (i==town.BlockAt(a) || i==town.BlockAt(b)) continue;
                var enemy=new Section(10+i,2,Role.Line,"Rival",town.BlockCenter(i),-1,field,500+i*10);
                foreach (var p in enemy.People) p.Position=town.BlockCenter(i);
                people.AddRange(enemy.People);
            }
            town.SampleFor(people,Town.Seconds+1);
            Require(town.Held(-1)==2 && town.Held(2)==2 && town.Income==0,"Missing two-block tie");
            TownChecks.Witness(town,-1,late+601);
            // The town by the yard has its guards.
            for (int i=0;i<Town.FrontBlocks;i++) Station(desk,field,Role.Line,towns[0].BlockCenter(i),late+601);
            var spare=Register(desk,field,Role.Line,vale.home,late+602);
            ai.Think(desk,late+602,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==spare.Id && town.Contains(ai.Orders[0].Point) &&
                town.Block(town.BlockAt(ai.Orders[0].Point)).Owner==2,"A third section failed to break a tie against another army");

            // Two squads are in the town. One of them is shooting, on its way across the street or a step outside its own
            // quarter. The next goes to another town.
            for (int i=0;i<five.Length;i++) five[i]=new Town(field,i);
            towns=five;
            foreach (bool outside in new[]{false,true})
            {
                desk=new CommandPost();
                ai=field.Planner(new Force(-1,vale.home,"Test",0),towns:towns);
                first=Register(desk,field,Role.Line,vale.home,late+1);
                second=Register(desk,field,Role.Line,vale.home,late+1);
                ai.Think(desk,late+1,false);
                a=ai.Orders.Find(d=>d.Group==first.Id).Point;
                b=ai.Orders.Find(d=>d.Group==second.Id).Point;
                town=System.Array.Find(towns,t=>t.Contains(a));
                ReportMove(desk.Units[first.Id],late+1,a);
                ReportMove(desk.Units[second.Id],late+1,b);
                second.Leader.Strain=.3f;
                var at=outside ? b : a;
                while (outside && town.Contains(at)) at+=(at-town.Center).normalized;
                ReportAt(desk,first,a,late+202);
                ReportAt(desk,second,at,late+202);
                desk.Units[second.Id].EnRoute=true;
                var next=Register(desk,field,Role.Line,vale.home,late+202);
                ai.Think(desk,late+202,false);
                Require(desk.Units[second.Id].UnderFire && ai.Orders.Exists(d=>d.Group==next.Id && !town.Contains(d.Point)),
                    "A squad shooting beside its quarter was counted out, and another was sent for its block");
            }
        }

        static Vale.Prop HouseAt(Vector2 at,float yaw=0,string model="Farm") =>
            new() { model=model,x=at.x,z=at.y,size=1,yaw=yaw,radius=model=="Farm" ? 3.7f : 4 };

        static Battlefield Street(params Vale.Prop[] houses)
        {
            var plan=CheckTerrain.Flat();
            plan.props=houses;
            return new Battlefield(plan);
        }

        static void TownPosts(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            field=Street(HouseAt(town.Center+new Vector2(-9,10)),HouseAt(town.Center+new Vector2(9,10)),
                HouseAt(town.Center+Vector2.up*9),HouseAt(town.Center+new Vector2(-25,38)));
            var houses=field.Structures;
            var left=houses[2];
            var right=houses[3];
            var backup=houses[5];
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,town.BlockCenter(0),1);
            Station(desk,field,Role.Line,town.BlockCenter(1),1);
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),houses,towns:new[]{town});
            ai.Think(desk,1,false);
            Require(ai.Orders.Count==2 && ai.Orders.Exists(d=>d.Building==left.Id) &&
                ai.Orders.Exists(d=>d.Building==right.Id),"Sections waited in the square or shared a house");
            var guard=desk.Units[0];
            var house=houses[ai.Orders.Find(d=>d.Group==guard.Id).Building];
            ReportPost(guard,house,1);
            desk.Units[1].Busy=true;
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            ai.Think(desk,301,false);
            Require(ai.Orders.Count==0,"Interrupted a guard already inside");
            house.Integrity=0;
            guard.Garrison=-1;
            guard.Held=0;
            guard.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=1 },guard.Position);
            guard.Reply=OrderReply.Refused;
            ai.Think(desk,321,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Building==backup.Id,
                "Guard left its block to replace a collapsed post");
            var other=houses[ai.Orders[0].Building];
            guard.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=321,Building=other.Id },other.Door);
            guard.Acknowledged=++guard.Issued;
            guard.Reply=OrderReply.HeldUp;
            guard.EnRoute=true;
            guard.ReportedAt=621;
            house.Integrity=1;
            ai.Think(desk,621,false);
            Require(ai.Orders.Count==0,"Retried a failed door too soon or relied on an edge seat");
            ReportAt(desk,team,house.Door,1201);
            guard.EnRoute=true;
            guard.Reply=OrderReply.HeldUp;
            ai.Think(desk,1201,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Building==house.Id,
                "A stalled entry held the guard after an alternative reopened");

            // Two posts hold a quiet crossroads. The other two can retake a lost flag together.
            var lost=new Town(field,0);
            for (int i=0;i<Town.Seconds;i++) lost.Advance(true,false);
            desk=new CommandPost();
            for (int i=0;i<Town.BlockCount;i++) Station(desk,field,Role.Line,town.BlockCenter(i),1);
            ai=field.Planner(new Force(-1,vale.home,"Test",0),towns:new[]{town,lost});
            ai.Think(desk,1,false);
            Require(ai.Orders.FindAll(d=>lost.Contains(d.Point)).Count==2,
                "A quiet crossroads kept the extra pair needed to retake a lost flag");
        }

        // A town's guard takes the house that holds all of it, and leaves that house only for the town's own outpost.
        static void TownOutpost(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var desk=new CommandPost();
            field=Street(HouseAt(town.Center+new Vector2(-6,8)),HouseAt(town.Center+new Vector2(-10,22)));
            var buildings=field.Structures;
            var wreck=buildings[2];
            wreck.Integrity=.2f;
            var house=buildings[3];
            Structure Outpost(float north) =>
                new(buildings.Count,"Outpost","Outpost",town.Center+new Vector2(-26,north),0,2,field.Routes,town.Center) { BuiltBy=-1 };
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),buildings,towns:new[]{town});
            var guard=desk.Units[Station(desk,field,Role.Line,town.BlockCenter(0),1).Id];
            Require(wreck.Capacity>0 && wreck.Capacity<guard.Present && house.Capacity>=guard.Present,"No house too small for the squad");
            bool Sent(int tick,Structure to)
            {
                ai.Think(desk,tick,false);
                return ai.Orders.Count==1 && ai.Orders[0].Group==guard.Id && ai.Orders[0].Building==to.Id;
            }
            Require(Sent(1,house),"Half the squad was posted outside a damaged house");
            ReportPost(guard,house,1);
            guard.Held=guard.Present;
            var post=Outpost(12);
            Require(town.BlockAt(post.Door)==town.BlockAt(house.Door),"The outpost is in another block");
            buildings.Add(post);
            desk.Receive(new Sighting(501,320,"Test",town.Center+Vector2.up*50,Vector2.down,Role.Line),320);
            ai.Think(desk,321,false);
            Require(ai.Orders.Count==0,"The guard crossed the street to its outpost with the enemy on report");
            desk.ConfirmSurrender(new(){501},town.Center,341,341);
            Require(Sent(341,post),"The guard left its town's outpost empty");
            ReportPost(guard,post,341);
            post.Integrity=0;
            guard.ApplyOrder(default,post.Door);
            guard.Garrison=-1;
            guard.Held=0;
            var replacement=Outpost(18);
            buildings.Add(replacement);
            Require(Sent(661,replacement),"Town planning missed a finished outpost or kept its collapsed predecessor");
        }

        static void TownRelief(Vale vale,Battlefield field,Faction faction,Role role)
        {
            var town=TownChecks.Seen(field,2);
            var open=new Town(field,0);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var desk=new CommandPost();
            var other=Register(desk,field,Role.Line,town.Center+Vector2.right*82,1);
            var post=town.BlockCenter(0);
            var team=Station(desk,field,role,post,1);
            Station(desk,field,Role.Line,town.BlockCenter(1),1);
            var guard=desk.Units[team.Id];
            var edge=new Structure(0,"Bunker","Edge",town.Center+new Vector2(-9,-1),0,3,new Routes(),town.Center)
                { BuiltBy=-1 };
            var force=new Force(-1,vale.home,"Test",0,faction:faction);
            force.Sites[0].Ammo=100;
            var ai=field.Planner(force,new[]{edge},towns:new[]{town,open});
            Require(town.Contains(edge.Door) && !ai.CanSpare(guard,desk,1,edge),
                "A neighbouring guard let automatic staffing leave a block uncovered");
            foreach (var section in new[]{other,team})
            {
                section.Reserve=0;
                foreach (var member in section.People)
                {
                    if (section==team) member.Strain=.8f;
                    member.Ammo=0;
                    section.LocalReports[member.Slot]=new PersonReport(member,2);
                }
                desk.ReportNow(2,section);
            }
            var reserve=Register(desk,field,role,Vector2.MoveTowards(open.Center,town.Center,Town.SearchRadius+10),2);
            var relief=desk.Units[reserve.Id];
            var truck=Register(desk,field,Role.Hauler,vale.home,2,reserve:100);
            ai.Think(desk,2,false);
            Require(guard.PinnedDown && guard.EmptyAmmo && !ai.Orders.Exists(d=>d.Group==guard.Id) &&
                ai.Orders.Exists(d=>d.Group==relief.Id && d.Point==post) &&
                ai.Orders.Exists(d=>d.Group==truck.Id && !town.Contains(d.Point) && d.Point!=other.Position),
                "A nearer flag or earlier request took relief and stores from a pinned, empty guard");
            relief.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=2 },post);
            ++relief.Issued;
            var extra=Register(desk,field,Role.Line,(town.Center+open.Center)*.5f,22);
            ai.Think(desk,22,false);
            Require(!ai.Orders.Exists(d=>d.Group==guard.Id) && ai.Orders.Exists(d=>d.Group==extra.Id && open.Contains(d.Point)),
                faction+" ignored an incoming relief order or treated it as an arrival");
            ReportMove(desk.Units[extra.Id],22,ai.Orders.Find(d=>d.Group==extra.Id).Point);
            relief.Acknowledged=relief.Issued;
            relief.EnRoute=true;
            relief.Position=town.Center+Vector2.right*(Town.SearchRadius+1);
            Require(!ai.CanSpare(relief,desk,102,edge),"A bunker borrowed the only incoming relief section");
            relief.Reply=OrderReply.Unreachable;
            Require(ai.CanSpare(relief,desk,102,edge),"A failed march still reserved the relief section");
            relief.Reply=OrderReply.Acknowledged;
            ai.Think(desk,102,false);
            Require(!ai.Orders.Exists(d=>d.Group==guard.Id),"The guard left while relief was still outside");
            ReportAt(desk,reserve,town.BlockCenter(1),142);
            ai.Think(desk,142,false);
            Require(!ai.Orders.Exists(d=>d.Group==guard.Id),"Relief in another block released a pinned guard");
            ReportAt(desk,reserve,post,202);
            ai.Think(desk,202,false);
            Require(ai.Orders.Exists(d=>d.Group==guard.Id && !town.Contains(d.Point)) &&
                !ai.Orders.Exists(d=>d.Group==relief.Id && !town.Contains(d.Point)),
                "A distant supply truck blocked the handover or both guards left");
        }

        static void GuardHandover(Vale vale,Battlefield field)
        {
            var nearby=new Town(field,1);
            var town=TownChecks.Seen(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var desk=new CommandPost();
            var team=Register(desk,field,Role.Line,town.Center,1);
            var guard=desk.Units[team.Id];
            var lost=team.Leader;
            lost.Health=Condition.Dead;
            var medic=new Section(0,-1,Role.Medic,"Recovery",lost.Position,-1,field,900).Leader;
            medic.Assist(field,lost,lost.Position);
            for (int i=2;i<=100 && !lost.Recovered;i++) medic.Step(field,i);
            int tick=101;
            void Report(Section s) => desk.Receive(new RollCall(s,tick),tick);
            var post=town.BlockCenter(0);
            // The new leader meets the acting guard just across the outer street.
            int iEdge=town.OuterLots(0).first;
            var outline=town.Outline(0);
            var edge=(outline[iEdge]+outline[iEdge+1])*.5f;
            var outward=(edge-post).normalized;
            Require(town.BlockAt(edge-outward)==0 && !town.Contains(edge+outward),"Invalid handover boundary");
            foreach (var p in team.People)
            {
                if (p!=lost) p.Position=edge+outward*(p.Slot<=3 ? -p.Slot : p.Slot);
                team.LocalReports[p.Slot]=new PersonReport(p,tick);
            }
            Report(team);
            int expiry=tick+CommandPost.Expiry;
            var away=new Structure(0,"Bunker","Away",nearby.Center,0,3,new Routes(),town.Center);
            var force=new Force(-1,vale.home,"Test",0);
            force.Sites[0].Ammo=100;
            var ai=field.Planner(force,new[]{away},towns:new[]{nearby,town});
            tick+=Skirmish.ReplacementTicks;
            var late=new RollCall(team,tick);
            var recruit=new Person("Recruit",team,edge+outward,1_000_000,lost.Slot);
            team.AdmitRecruit(recruit,tick);
            for (int i=0;i<2*Production.TicksPerSecond;i++) team.ReviewHandover(++tick,true);
            Require(guard.Reports[0].Recovered && guard.Dead==1 && !ai.CanSpare(guard,desk,tick,away),
                "An unreported replacement released the acting guard");
            Report(team);
            desk.Receive(late,++tick);
            Require(guard.LeaderSlot==0 && guard.Reports[0].Key==recruit.Key && guard.Dead==0 &&
                guard.Fallen.Count==1 && !ai.CanSpare(guard,desk,tick,away),
                "A handover across the flag lost the remaining defender or counted the casualty twice");

            tick=expiry;
            Report(team);
            Require(ai.CanSpare(guard,desk,tick,away),"A fresh leader packet renewed an expired guard report");

            // A casualty at the previous flag can stand again while a squadmate still holds this one.
            for (int i=0;i<Town.Seconds;i++) nearby.Advance(false,true);
            town.Advance(true,true);
            var injured=team.People[2];
            injured.Position=nearby.BlockCenter(0);
            injured.Health=Condition.Unable;
            injured.ReceiveAid(1);
            ++tick;
            foreach (var p in team.People) team.LocalReports[p.Slot]=new PersonReport(p,tick);
            Report(team);
            Require(!ai.CanSpare(guard,desk,tick,away),"Staffing the previous flag would abandon the contested one");
            // Two squads hold the previous flag. One alone would not, and might as well go.
            for (int i=0;i<Town.FrontBlocks;i++) Station(desk,field,Role.Line,nearby.BlockCenter(i),tick);
            team.Reserve=0;
            foreach (var p in team.People)
            {
                p.Ammo=0;
                team.LocalReports[p.Slot]=new PersonReport(p,tick);
            }
            ++tick;
            Report(team);
            var relief=Station(desk,field,Role.Line,post,++tick);
            var incoming=desk.Units[relief.Id];
            foreach (var p in relief.People) p.Health=Condition.Unable;
            ++tick;
            Report(relief);
            ai.Think(desk,tick,false);
            Require(guard.EmptyAmmo && incoming.Ready && ai.Orders.TrueForAll(d=>d.Group>=0 &&
                d.Group!=guard.Id && d.Group!=incoming.Id && nearby.Contains(d.Point) &&
                nearby.BlockAt(d.Point)==nearby.BlockAt(desk.Units[d.Group].Position)),
                "Old member reports made a downed relief section count as an arrival");

            foreach (var p in relief.People) p.Health=Condition.Fit;
            ReportAt(desk,relief,Vector2.MoveTowards(town.Center,nearby.Center,Town.SearchRadius+5),++tick);
            ai.Think(desk,tick,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==incoming.Id && ai.Orders[0].Point==post,
                "Relief at the previous flag released the guard or took the contested flag's reinforcement");

            // The section reaches the flag, but its arrival is still in the radio queue.
            foreach (var member in relief.People)
            {
                member.Position=post;
                relief.LocalReports[member.Slot]=new PersonReport(member,tick);
            }
            relief.LastOrder=relief.LastReceived=++incoming.Issued;
            incoming.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=tick },post);
            relief.Accepted=incoming.Details;
            relief.Destination=post;
            relief.Respond("Arrived",OrderReply.Acknowledged);
            var arrived=new RollCall(relief,++tick);
            ++incoming.Issued;
            incoming.ApplyOrder(new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Direct,OrderedAt=++tick },vale.home);
            tick+=200; // Let the AI's dispatch cooldown lapse before receiving the old arrival.
            desk.Receive(arrived,tick);
            ai.Think(desk,tick,false);
            Require(incoming.Acknowledged==arrived.Number && incoming.Pending && incoming.Destination==vale.home &&
                ai.Orders.Count==0,
                "A delayed arrival released the guard or displaced a pending player move");
            relief.LastOrder=relief.LastReceived=incoming.Issued;
            relief.Accepted=incoming.Details;
            relief.Destination=vale.home;
            relief.Leader.Duty=Duty.Moving;
            ++tick;
            Report(relief);
            ai.Think(desk,tick,false);
            Require(!incoming.Pending && incoming.EnRoute && incoming.Destination==vale.home && ai.Orders.Count==0,
                "A departing player squad counted as relief or lost its move");
            Station(desk,field,Role.Line,post,++tick);
            ai.Think(desk,tick,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==guard.Id && !town.Contains(ai.Orders[0].Point),
                "An independent relief section failed to free only the guard");
        }

        static void SplitGarrison(Vale vale,Battlefield field)
        {
            var local=new Town(field,1);
            var remote=TownChecks.Seen(field,2);
            for (int i=0;i<Town.Seconds;i++)
            {
                local.Advance(false,true);
                remote.Advance(false,true);
            }
            remote.Advance(true,true);
            var bunker=new Structure(0,"Bunker","Post",local.BlockCenter(0),0,3,new Routes(),local.Center) { BuiltBy=-1 };
            foreach (var flags in new[]{new[]{local,remote},new[]{remote,local}})
            {
                // Half of a squad is in the bunker of its flag, the other half stands at the next one. Another squad holds
                // the first flag with it. Alone it would not, and might as well go.
                var desk=new CommandPost();
                var team=Station(desk,field,Role.Line,bunker.Door,1);
                Station(desk,field,Role.Line,local.BlockCenter(1),1);
                var guard=desk.Units[team.Id];
                for (int slot=1;slot<=2;slot++)
                {
                    team.People[slot].Position=remote.BlockCenter(1);
                    team.LocalReports[slot]=new PersonReport(team.People[slot],2);
                }
                desk.ReportNow(2,team);
                var ai=field.Planner(new Force(-1,vale.home,"Test",0),new[]{bunker},towns:flags);
                var player=Station(desk,field,Role.Line,remote.BlockCenter(1),2);
                ReportMove(desk.Units[player.Id],2,vale.home);
                ai.Think(desk,2,false);
                Require(!ai.CanSpare(guard,desk,2,bunker) && ai.Orders.TrueForAll(d=>d.Group>=0 &&
                    d.Group!=guard.Id && d.Group!=player.Id && local.Contains(d.Point) &&
                    local.BlockAt(d.Point)==local.BlockAt(desk.Units[d.Group].Position)),
                    "A local garrison pulled the last defender off another flag or interrupted a player move");
                Station(desk,field,Role.Line,remote.BlockCenter(1),3);
                ai.Think(desk,3,false);
                Require(ai.CanSpare(guard,desk,3,bunker) && ai.Orders.Count==1 &&
                    ai.Orders[0].Group==guard.Id && ai.Orders[0].Building==bunker.Id,
                    "Relief at the second flag failed to release only the local bunker crew");
            }
        }

        static void CarryAcrossFlag(Vale vale,Battlefield field)
        {
            foreach (var (slot,handoff) in new[]{(0,false),(1,false),(0,true)})
            {
                var town=new Town(field,2);
                var desk=new CommandPost();
                var team=Register(desk,field,Role.Line,town.Center,1,reserve:0);
                var guard=desk.Units[team.Id];
                var people=new System.Collections.Generic.List<Person>(team.People);
                var post=town.BlockCenter(0);
                var edge=town.Center+Vector2.right*Town.SearchRadius;
                foreach (var p in people) { p.Ammo=0; p.Position=edge+Vector2.right*(p.Slot+2); }
                var carrier=people[slot];
                var patient=people[2];
                patient.Health=Condition.Unable;
                carrier.Position=patient.Position=post;
                people[3].Position=post+Vector2.right;
                if (handoff) people[4].Position=post+Vector2.left;
                carrier.Assist(field,patient,field.Yard);
                carrier.Step(field,2);
                town.SampleFor(people,Town.Seconds);
                var force=new Force(-1,vale.home,"Test",0);
                force.Sites[0].Ammo=100;
                var ai=field.Planner(force,towns:new[]{town});
                void Report(int at)
                {
                    foreach (var p in people) team.LocalReports[p.Slot]=new PersonReport(p,at);
                    desk.ReportNow(at,team);
                    ai.Think(desk,at,false);
                }
                Report(2);
                Require(town.Block(0).Owner==-1 && guard.EnRoute && guard.EmptyAmmo && guard.Reports[slot].Duty==Duty.Carrying &&
                    guard.Reports[2].Duty==Duty.Evacuated && ai.Orders.Count==0,
                    "A moving rescuer lost last-guard protection inside the flag");
                var late=new RollCall(team,3);
                if (handoff)
                {
                    carrier.Wound(false,3);
                    carrier=people[1];
                    carrier.Position=patient.Position;
                    carrier.Assist(field,patient,field.Yard,3);
                    carrier.Step(field,3);
                }
                carrier.Position=edge+Vector2.right*.5f;
                patient.Position=post;
                town.Sample(people);
                ai.Think(desk,3,false);
                Require(town.Block(0).VacantSeconds==(handoff ? 0 : 1) && ai.Orders.Count==0,
                    "The passenger kept scoring or the commander saw an undelivered departure");
                int tick=4;
                Report(tick);
                if (handoff)
                {
                    desk.Receive(late,5);
                    Require(guard.ReportedAt==4 && guard.Reports[0].Duty==Duty.Waiting &&
                        guard.Reports[1].Duty==Duty.Carrying && ai.Orders.Count==0,
                        "The second carrier pulled the injured guard off the flag or revived the first pickup");

                    // The two remaining guards update. The carrier's movement expires as relief goes down.
                    tick+=CommandPost.Expiry;
                    team.LocalReports[3]=new PersonReport(people[3],tick);
                    team.LocalReports[4]=new PersonReport(people[4],tick);
                    var relief=Station(desk,field,Role.Line,post,tick-1);
                    foreach (var p in relief.People) p.Health=Condition.Unable;
                    desk.ReportNow(tick,relief,team);
                    var player=Station(desk,field,Role.Line,post,tick);
                    ReportMove(desk.Units[player.Id],tick,field.Opposite);
                    ai.Think(desk,tick,false);
                    Require(guard.EnRoute && guard.Reports[1].At==tick-CommandPost.Expiry && ai.Orders.Count==0,
                        "Expired movement, disabled relief or a departing player squad released the last guard");
                    Station(desk,field,Role.Line,post,++tick);
                    ai.Think(desk,tick,false);
                    Require(!ai.Orders.Exists(d=>d.Group==player.Id),"Relief interrupted the player's move");
                }
                Require(ai.Orders.Exists(d=>d.Group==guard.Id && !town.Contains(d.Point)),
                    "A reported departure or fresh relief failed to release the empty section");

                // Review after the depot retry delay so the player move is the only veto.
                team.LastOrder=team.LastReceived=++guard.Issued;
                team.Accepted=new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Direct,OrderedAt=tick+1 };
                team.Destination=field.Opposite;
                Report(tick+301);
                Require(guard.EnRoute && guard.Destination==field.Opposite && ai.Orders.Count==0,
                    "A recovery retry displaced a player move during the carry");
            }
        }

        static void IsolatedGuard(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,town.BlockCenter(0),1,reserve:0);
            var truck=Register(desk,field,Role.Hauler,vale.home,1,reserve:100);
            var force=new Force(-1,vale.home,"Test",0);
            var ai=field.Planner(force,towns:new[]{town});
            var guard=desk.Units[team.Id];
            team.LastOrder=team.LastReceived=++guard.Issued;
            void Review(int tick)
            {
                foreach (var member in team.People)
                {
                    member.Strain=.8f;
                    member.Ammo=0;
                    team.LocalReports[member.Slot]=new PersonReport(member,tick);
                }
                desk.ReportNow(tick,team,truck);
                ai.Think(desk,tick,false);
            }
            int Pins() => desk.Log.FindAll(d=>d.Text==guard.Call+" / Pinned down").Count;
            int grace=Town.Grace*Production.TicksPerSecond;
            Review(2);
            Require(guard.PinnedDown && guard.EmptyAmmo && Pins()==0 && ai.Orders.Count==1 &&
                ai.Orders[0].Group==truck.Id && !town.Contains(ai.Orders[0].Point),
                "A pinned guard drew a supply truck into the fight or left without waiting");
            truck.Leader.Position=ai.Orders[0].Point;
            Review(102);
            Require(guard.PinnedDown && Pins()==0,"Pin status followed the radio cooldown");
            Review(grace+2);
            Require(!ai.Orders.Exists(d=>d.Group==team.Id),"A pinned guard left before the resupply attempt could finish");
            Review(2*grace+2);
            Require(!ai.Orders.Exists(d=>d.Group==team.Id),"The last guard went to an empty depot");
            force.Sites[0].Ammo=100;
            Review(2*grace+102);
            var pull=ai.Orders.Find(d=>d.Group==team.Id);
            Require(pull.Kind==Directive.Move && Vector2.Distance(pull.Point,vale.home)<force.ResupplyReach,
                "A stalled delivery trapped an empty section on the flag");
            foreach (var member in team.People) member.Position=pull.Point;
            team.Reserve=team.Capacity;
            foreach (var member in team.People)
            {
                member.Strain=0;
                member.Ammo=member.LoadLimit;
                team.LocalReports[member.Slot]=new PersonReport(member,2*grace+402);
            }
            desk.Receive(new RollCall(team,2*grace+402),2*grace+402);
            ai.Think(desk,2*grace+402,false);
            Require(!guard.PinnedDown && !guard.LowAmmo && Pins()==1 &&
                (ai.Orders.Exists(d=>d.Group==team.Id && town.Contains(d.Point)) || ai.RidingTo(team.Id,0)),
                "A resupplied section failed to return to the empty flag");
        }

        static void DiveWarning()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true));
            var at=game.Map.Size.Center;
            var squad=game.StageCheck(-1,Role.Line,at);
            var pilots=game.StageCheck(1,Role.Drone,at+Vector2.left*75);
            squad.HoldFire=pilots.HoldFire=true;
            var drone=game.Desk(1).Units[pilots.Id];
            game.AdvanceTicks(CheckStage.DroneUp);
            Require(game.OrderDive(drone,squad.Leader.Key)==null &&
                game.Desk(-1).Units[squad.Id].IncomingAt==game.Ticks && drone.IncomingAt<0,
                "Dive did not warn just the exposed squad at launch");
            for (int i=0;i<200 && pilots.Flight>.1f;i++) game.Tick();
            Require(drone.FlightState==DroneState.Diving && Array.Exists(squad.People,p=>p.DiveUntil>game.Ticks),
                "Nobody went down before the drone burst");
        }

        static void CoverMoves(Vale vale,Battlefield field)
        {
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,vale.home,"Test",0));
            var at=vale.home+Vector2.right*90;
            var gun=at+Vector2.right*55;
            var squad=Station(desk,field,Role.Line,at,1);
            var support=Station(desk,field,Role.Guard,at+Vector2.up*20,1);
            var moving=desk.Units[squad.Id];
            moving.Issued++;
            moving.LastFireReport=desk.Units[support.Id].LastFireReport=2;
            desk.Receive(new Sighting(900,2,"Scout",gun,Vector2.left,Role.Line),2);
            foreach (var way in new[]{Vector2.right,Vector2.left})
            {
                moving.ApplyOrder(new OrderDetails { Kind=Intent.Move },at+way*30);
                ai.Think(desk,3,false);
                Require(ai.Orders.Exists(d=>d.Kind==Directive.Smoke && d.Group==squad.Id &&
                    (d.Point-at).sqrMagnitude<Skirmish.SmokeRange*Skirmish.SmokeRange && d.Point.x>=at.x),
                    "A crossing or withdrawal left the gun on the wrong side of the smoke");
                Require(ai.Orders.Exists(d=>d.Kind==Directive.Suppress && d.Group==support.Id && d.Point==gun),
                    "The standing squad did not cover the moving one");
            }
            ai.Think(desk,2+Sighting.ReportLife,false);
            Require(!ai.Orders.Exists(d=>d.Kind is Directive.Smoke or Directive.Suppress),
                "An expired sighting kept drawing smoke and fire");
        }

        static void IncomingFire(Battlefield field)
        {
            var desk=new CommandPost();
            var team=Register(desk,field,Role.Line,new Town(field,2).Center,1);
            var guard=desk.Units[team.Id];
            team.LastOrder=team.LastReceived=++guard.Issued;
            void Report(int tick,float strain,int delay=0)
            {
                foreach (var member in team.People)
                {
                    member.Strain=strain;
                    team.LocalReports[member.Slot]=new PersonReport(member,tick);
                }
                desk.Receive(new RollCall(team,tick),tick+delay);
            }
            int Calls(string line) => desk.Log.FindAll(d=>d.Text==guard.Call+" / "+line).Count;
            team.Leader.Suppress(field.Yard,.1f,2);
            desk.ReportNow(2,team);
            Require(Skirmish.Contested(desk,guard,2) && !guard.PinnedDown && Calls("Taking fire")==0,
                "A radio acknowledgement exposed the supply driver to an unpinned hit");
            Report(102,.4f);
            Require(guard.UnderFire && Calls("Taking fire")==0,"A suppressed caption hid incoming fire");
            Report(162,.4f);
            Report(322,.4f);
            Report(342,.8f);
            Report(502,.8f);
            Require(guard.PinnedDown && Calls("Taking fire")==1 && Calls("Pinned down")==1,
                "A single fight lost or repeated the fire and pin calls");
            Report(662,0);
            Require(!guard.PinnedDown && !Skirmish.Contested(desk,guard,662),"The resupply route never reopened");
            Report(682,.4f);
            Require(Calls("Taking fire")==2,"A later fight inherited the previous call");
            Report(826,0,20);
            Require(!guard.UnderFire,"A late quiet report kept the supply route closed");
            Report(842,.4f,20);
            Require(guard.UnderFire && Calls("Taking fire")==2,"Radio delay split a single fight");
        }

        static void OccupiedHouse(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            var far=TownChecks.Seen(field,4);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var square=town.Center+Vector2.right*12;
            field=Street(HouseAt(square+Vector2.up*16),HouseAt(square-Vector2.up*11,180));
            var target=field.Structures[2];
            var cover=field.Structures[3];
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                var force=new Force(-1,vale.home,"Test",0,faction:faction);
                var ai=field.Planner(force,field.Structures,towns:new[]{town,far});
                var desk=new CommandPost();
                var team=Station(desk,field,Role.Line,cover.Door,1);
                Sighting Seen(int tick,Vector2 at) => new(501,tick,"Window",at,Vector2.down,Role.Line);
                team.Leader.See(Seen(10,target.Post(0)));
                desk.Receive(new RollCall(team,11),15);
                desk.Receive(Seen(5,far.Center),16);
                ai.Think(desk,16,false);
                Require(ai.Orders.Count==1 && ai.Orders[0].Building==cover.Id,
                    faction+" ignored a roll call or sent the only guard into an occupied door");
                // Nobody knows any more whether they are still in there.
                int gone=MarkerExpiry(Seen(10,target.Post(0)));
                ReportAt(desk,team,cover.Door,gone);
                Station(desk,field,Role.Line,town.BlockCenter(0),gone);
                Station(desk,field,Role.Line,town.BlockCenter(0),gone);
                desk.Expire(gone);
                ai.Think(desk,gone,false);
                Require(ai.Orders.Exists(d=>far.Contains(d.Point)),faction+" held relief at an expired contact");
            }
        }

        // Whoever beats a strike back stays a target for the guns long after the last word of them.
        static void StrikeAftermath(Vale vale,Battlefield field)
        {
            bool Wanted(bool won)
            {
                var town=TownChecks.Seen(field,2);
                for (int i=0;i<Town.Seconds;i++) town.Advance(true,false);
                var house=new Structure(0,"Farm","House",town.Center+new Vector2(12,16),0,3.7f,new Routes(),town.Center);
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,vale.home,"Test",0),new[]{house},towns:new[]{town});
                for (int i=0;i<2;i++) Register(desk,field,Role.Line,vale.home,1);
                ai.Think(desk,1,false);
                Require(ai.Orders.FindAll(d=>town.Contains(d.Point)).Count==2,"Nobody went for the lost flag");
                foreach (var d in ai.Orders) ReportMove(desk.Units[d.Group],1,d.Point);
                int over=1+420*Production.TicksPerSecond;
                if (won) for (int i=0;i<2*Town.Seconds;i++) town.Advance(false,true);
                desk.Receive(new Sighting(501,over,"Window",house.Post(0),Vector2.down,Profile.Roster[(int)Role.Line],0),over);
                ai.Think(desk,over,false);
                return ai.StillReported(house.Post(0),over+900);
            }
            Require(Wanted(false),"The guns never heard which house had beaten them back");
            Require(!Wanted(true),"The guns were given a house in a town that is ours");
        }

        // Word of a vehicle travels from squad to squad. It counts once it reaches the desk, and an older marker that arrives
        // after it says nothing new.
        static void ArmourWarning(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),towns:new[]{town});
            var from=town.Center-Vector2.up*(VehicleLibrary.MountedRange+60);
            var away=town.Center+Vector2.right*(VehicleLibrary.MountedRange+55);
            Register(desk,field,Role.Line,from,1);
            var scout=Register(desk,field,Role.Medic,vale.home,1);
            var squad=desk.Units[0];
            squad.Position=from;
            Sighting Armour(int at,Vector2 point) => new(501,at,"Vehicle",point,Vector2.left,Role.AFV);
            Direction Order(int tick) { ai.Think(desk,tick,false); return ai.Orders.Find(d=>d.Group==squad.Id); }
            scout.Leader.See(Armour(1,away));
            desk.ReportNow(2,scout);
            desk.Receive(Armour(1,away),2);
            var post=Order(2).Point;
            Require(town.Contains(post),"No section on its way before the warning");
            ReportMove(squad,2,post);
            scout.Leader.Hear(Armour(103,post));
            Require(Order(103).Reason==null,"An undelivered armour warning turned the section round");
            desk.ReviewPending=false;
            desk.Receive(new RollCall(scout,104),105);
            Require(desk.ReviewPending,"An existing contact silenced a new armour warning");
            var detour=Order(105);
            Require(detour.Reason!=null && ai.picture.ArmourCovers(post) && !ai.picture.ArmourCovers(detour.Point),
                "Shared armour on the flag lost to an older map marker");
            ReportMove(squad,105,detour.Point);
            squad.Position=detour.Point;
            squad.EnRoute=false;
            scout.Leader.See(Armour(303,away));
            desk.Receive(new RollCall(scout,304),305);
            desk.Receive(Armour(293,post),306);
            Require(town.Contains(Order(306).Point) && !ai.picture.ArmourCovers(post),
                "A late marker overruled the direct report of departing armour");
        }

        static void BlindPost(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var square=town.Center+new Vector2(23,-23);
            var north=HouseAt(square+Vector2.up*10);
            var south=HouseAt(square-Vector2.up*10);
            field=Street(north,south,HouseAt(square+Vector2.left*10));
            var blind=field.Structures[2];
            var target=field.Structures[4];
            target.Integrity=0;
            var desk=new CommandPost();
            Station(desk,field,Role.Line,square,1);
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),field.Structures,towns:new[]{town});
            ai.Think(desk,1,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Building==blind.Id,"Guard missed the closest house");
            ReportPost(desk.Units[0],blind,1);
            target.Integrity=1;
            desk.Receive(new Sighting(501,201,"Window",target.Post(0),Vector2.down,Role.Line),301);
            ai.Think(desk,301,false);
            Require(ai.Orders.Count==0,"A delayed report pulled a lone guard from shelter");
            // His windows don't face them. He stays all the same: whoever crosses the street for a better look is shot on the way.
            desk.Receive(new Sighting(501,321,"Window",target.Post(0),Vector2.down,Role.Line),321);
            ai.Think(desk,321,false);
            Require(ai.Orders.Count==0,"A guard left its house for a better look at a held window");

            // A squad still in the street takes the house that sees the live window. The shells that took the window
            // below say nothing about the man above it, and a late word from a lost window on the other side counts for nothing.
            field=Street(HouseAt(square+Vector2.left*10,model:"Printworks"),north,south);
            var houses=field.Structures;
            var office=houses[2];
            int upper=Upstairs(office), tick=621;
            office.Integrity=.7f;
            foreach (int below in new[]{0,1})
            {
                office.BreakOrigin=office.ToWorld(new Vector2(-.8f,below==0 ? -.6f : .6f));
                Require(!office.Available(below) && office.Available(upper),"Damage did not separate the two openings");
                Commander.TownDamage(office,tick);
            }
            office.Integrity=1;
            desk=new CommandPost();
            Station(desk,field,Role.Line,square,tick);
            foreach (var (key,post) in new[]{(501,upper),(502,1)})
                desk.Receive(new Sighting(key,tick-503+key,"Window",office.Post(post),Vector2.down,
                    Profile.Roster[(int)Role.Line],post),tick);
            ai=field.Planner(new Force(-1,vale.home,"Test",0),houses,towns:new[]{town});
            ai.Think(desk,tick,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Building==houses[4].Id,
                "A late sighting from a lost window displaced a live contact upstairs");
        }

        static int Upstairs(Structure house)
        {
            int upper=1;
            while (upper<house.Holders.Length && house.Post(upper)!=house.Post(0)) ++upper;
            Require(upper<house.Holders.Length && house.Storey(upper)>house.Storey(0),"No stacked windows in the fixture");
            return upper;
        }

        static RollCall ReachWindow(Battlefield field,Structure house,Person member,int post,ref int tick)
        {
            int limit=tick+400;
            // A guard who lost his window may have found another one in the same house.
            member.LeaveRoom(field);
            while (member.Inside && tick<limit) member.Step(field,++tick);
            Require(!member.Inside,"Lookout never left the previous post");
            house.Holders[post]=member;
            Require(member.Hold(field,house,member.LastOrder+1),"Lookout could not reach the door");
            while (!member.AtPost && tick<limit) member.Step(field,++tick);
            Require(member.AtPost && member.Post==post && member.Position==house.Post(post),"Lookout missed the assigned window");
            member.Team.LocalReports[member.Slot]=new PersonReport(member,tick);
            return new RollCall(member.Team,tick);
        }

        static void ReportedFloor(Battlefield field)
        {
            var town=new Town(field,2);
            var house=new Structure(0,"PostOffice","Street",town.Center+Vector2.up*5.2f,0,4,new Routes(),town.Center);
            int upper=Upstairs(house);
            Sighting Report(int post) => new(501,1,"Window",house.Post(0),Vector2.down,Profile.Roster[(int)Role.Line],post);
            var witnessed=Report(upper);
            Require(Commander.ReportedWindow(house,witnessed)==upper && Commander.ReportedWindow(house,Report(-1))==0 &&
                Commander.ReportedWindow(house,Report(1))<0,"Town cover substituted the wrong floor for the reported opening");
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,house.Door,1);
            var member=team.Leader;
            int tick=1;
            desk.Receive(ReachWindow(field,house,member,upper,ref tick),tick);
            desk.ReviewPending=false;
            ++tick;
            desk.ReportNow(tick,team);
            Require(!desk.ReviewPending,"An unchanged post triggered another review");
            member.LeaveRoom(field);
            var downstairs=ReachWindow(field,house,member,0,ref tick);
            Require(!desk.ReviewPending,"A change of floor was known before it was reported");
            desk.Receive(downstairs,tick);
            Require(desk.ReviewPending,"A delivered change of floor failed to trigger review");
            house.Integrity=.25f;
            Require(!house.Available(upper) && Commander.ReportedWindow(house,witnessed)==upper,
                "Damage relocated a remembered contact downstairs");
        }

        static void ReleasedShelter(Vale vale,Battlefield field)
        {
            var town=new Town(field,1);
            // The block is not secure yet. No outdoor hold order competes with the shelter.
            field=Street(HouseAt(town.Center+new Vector2(-12,10),180));
            var shelter=field.Structures[2];
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),field.Structures,towns:new[]{town});
            var desk=new CommandPost();
            Station(desk,field,Role.Line,shelter.Door,321);
            var crew=Register(desk,field,Role.Medic,vale.home,321);
            var claim=desk.Units[crew.Id];
            crew.LastReceived=++claim.Issued;
            claim.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=321,Building=shelter.Id },shelter.Door);
            ai.Think(desk,331,false);
            Require(!ai.Orders.Exists(d=>d.Building==shelter.Id),"A shelter was claimed twice");
            crew.Respond("They can't go on with this",OrderReply.Refused);
            var release=new RollCall(crew,341);
            ai.Think(desk,351,false);
            Require(!ai.Orders.Exists(d=>d.Building==shelter.Id),"An undelivered refusal freed the shelter");
            desk.Receive(release,361);
            ai.Think(desk,361,false);
            Require(ai.Orders.Exists(d=>d.Group==0 && d.Building==shelter.Id),"A released shelter was missed");
        }

        static void VacatedHouse(Vale vale,Battlefield field)
        {
            const int start=7000;
            var town=new Town(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            field=Street(HouseAt(town.BlockCenter(1)));
            var house=field.Structures[2];
            // The forward base comes to this town as soon as the flag is quiet.
            var force=new Force(-1,vale.home,"Test",0)
                { Supplies=Skirmish.Price(Works.ForwardBase),Personnel=Blueprint.Of(Works.ForwardBase).Staff };
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,house.Door,1200);
            var ai=field.Planner(force,field.Structures,towns:new[]{town});
            ai.Think(desk,1200);
            ai.Placed(true);
            ReportAt(desk,team,house.Door,start+1);
            Sighting Seen(int key,int tick,Vector2 point) => new(key,tick,"Window",point,Vector2.down,Role.Line);
            desk.Receive(Seen(501,start+5,house.Post(0)),start+10);
            ai.Think(desk,start+10);
            Require(ai.Fortifying==null && !ai.Orders.Exists(d=>d.Kind==Directive.Garrison),
                "The only guard entered a reported enemy house");
            var outside=ai.Orders.Find(d=>d.Group==team.Id);
            team.Leader.See(Seen(501,start+20,vale.home));
            desk.ReportNow(start+21,team);
            ai.Think(desk,start+21);
            Require(ai.Fortifying==town,"The forward base waited after the house was clear");
            Require(outside.Kind==Directive.Move && outside.Reason!=null && town.Contains(outside.Point),"No guard outside the occupied house");
            ReportMove(desk.Units[team.Id],start+10,outside.Point);
            // The guard can receive a fresh hold order after 300 ticks.
            ReportAt(desk,team,outside.Point,start+311);
            ai.Think(desk,start+311);
            Require(ai.Fortifying==town && ai.Orders.Exists(d=>d.Kind==Directive.Garrison && d.Building==house.Id && d.Group==team.Id),
                "The guard ignored the house after reporting its occupant outside");
            team.Leader.See(Seen(502,start+330,vale.home));
            desk.ReportNow(start+331,team);
            desk.Receive(Seen(501,start+15,house.Post(0)),start+332);
            ai.Think(desk,start+332);
            Require(ai.Fortifying==town && !ai.Orders.Exists(d=>d.Group==team.Id),
                "An old marker put the enemy back in the house or caused a second order to the guard");
            desk.Receive(Seen(501,start+341,house.Post(0)),start+341);
            ai.Think(desk,start+341);
            Require(ai.Fortifying==null,"A fresh return to the window was ignored");
            desk.ConfirmSurrender(new(){501},house.Center,start+342,start+342);
            ai.Think(desk,start+342);
            Require(ai.Fortifying==town,"Confirmed surrender left the enemy at the flag");
            var last=Seen(503,start+343,house.Post(0));
            desk.Receive(last,start+343);
            int expiry=MarkerExpiry(last);
            ai.Think(desk,expiry-1);
            Require(ai.Fortifying==null,"The flag was quiet before the last marker had expired");
            ai.Think(desk,expiry);
            Require(ai.Fortifying==town,"The last decision's enemy stayed at the flag after his marker expired");
        }

        static void TownEngineering(Vale vale,Battlefield field)
        {
            var flags=new[]{new Town(field,0),new Town(field,4)};
            var desk=new CommandPost();
            foreach (var town in flags)
            {
                for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
                Station(desk,field,Role.Line,town.BlockCenter(1),901);
            }
            var force=new Force(-1,vale.home,"Test",0)
                { Supplies=500,Personnel=Profile.Roster[(int)Role.AntiArmor].Personnel };
            var ai=field.Planner(force,towns:flags);
            ai.Think(desk,901);
            var line=ai.Orders.Find(d=>d.Kind==Directive.Line && d.Type==Works.Trench);
            Require(line.Path!=null && flags[0].BlockAt((line.Path[0]+line.Path[1])*.5f)==1,
                "The opening trench missed the block held by the rear guard");
            ai.Placed(true);
            var staffed=flags[1];
            var launcher=Station(desk,field,Role.AntiArmor,staffed.BlockCenter(0),1501);
            ++force.Serials[(int)Role.AntiArmor];
            ai.Think(desk,1501);
            foreach (var p in launcher.People) p.Health=Condition.Dead;
            ReportAt(desk,launcher,staffed.BlockCenter(0),1601);
            ai.Think(desk,1601);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.AntiArmor),
                "The opening launcher was replaced without a single report of armour");
            var tank=Station(new CommandPost(),field,Role.Tank,staffed.Center,1602).Leader;
            desk.Receive(new Sighting(tank,1602,"Armour"),1602);
            ai.Think(desk,1602);
            // A drone may be the quicker answer. The launcher still has to follow it.
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role is Role.Drone or Role.AntiArmor),
                "The first reported tank brought nothing that can stop it");
            Station(desk,field,Role.Drone,force.Yard,1603);
            ai.Think(desk,1702);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.AntiArmor),
                "The first reported tank did not bring a replacement launcher");
        }

        // A site without room, or given up, waits. The forward base goes to the other town meanwhile.
        static void BlockedTown(Vale vale,Battlefield field)
        {
            var flags=new[]{new Town(field,2),new Town(field,4)};
            var desk=new CommandPost();
            var crews=new System.Collections.Generic.List<Section>();
            foreach (var town in flags)
            {
                for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
                crews.Add(Station(desk,field,Role.Line,town.BlockCenter(1),1200));
            }
            var force=new Force(-1,vale.home,"Test",0)
                { Supplies=Skirmish.Price(Works.ForwardBase),Personnel=Blueprint.Of(Works.ForwardBase).Staff };
            const int start=7000;
            Commander Dug()
            {
                var fresh=field.Planner(force,towns:flags);
                fresh.Think(desk,1200);
                fresh.Placed(true);
                return fresh;
            }
            Town Site(Commander who,int tick)
            {
                foreach (var team in crews) ReportAt(desk,team,team.Leader.Position,tick);
                who.Think(desk,tick);
                return who.Fortifying;
            }
            var (ai,driven)=(Dug(),Dug());
            var first=Site(ai,start);
            var plan=ai.Orders.Find(d=>d.Kind==Directive.Build && d.Type==Works.ForwardBase);
            Require(first!=null && first.Contains(plan.Point),"The forward base missed the quiet town");
            driven.AvoidPlot(new Assignment { Type=Works.ForwardBase,Side=-1,Start=plan.Point },start);
            var second=Site(driven,start);
            Require(second!=null && second!=first,"The next base went to the town whose site had just been given up");
            ai.Placed(false);
            Require(Site(ai,start+100)==second,"One blocked plot stopped construction in every town");
            ai.Placed(true);
            Require(Site(ai,start+1300)==first,"A blocked plot never reopened");
        }

        static void Reinforce(CommandPost desk,Battlefield field,Force force,int tick,params Role[] roles)
        {
            foreach (var role in roles) Register(desk,field,role,force.Yard,tick);
            force.Count=desk.Units.Count;
        }

        // A tank stands at a town of his while he saves for a gunship. If nobody he has can get at it, he buys somebody who can
        // first, unless the gunship is there sooner.
        internal static void AnswerFirst(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var town=TownChecks.Seen(field,Enumerable.Range(0,vale.towns.Length).OrderBy(i=>(new Town(field,i).Center-home).sqrMagnitude).First());
            for (int i=0;i<=Town.Seconds;i++) town.Advance(false,true);
            Require(town.Owner==-1,"the town is not his");
            string Buys(float supplies,bool tank=true,bool hunter=false,bool ordered=false,bool flies=false,int stood=0)
            {
                var own=new Force(-1,home,"Test",0) { Personnel=DeliverySchedule.YardBeds, Supplies=supplies };
                own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=Vector2.MoveTowards(town.Center,home,15) });
                own.Sites.Add(new Site { Side=-1,Type=Works.Helipad,Position=home+Vector2.right*50 });
                own.Inbound.Fleet=8;
                var desk=new CommandPost();
                var sections=new List<Section>();
                void Join(Role role,Vector2 at) => sections.Add(Station(desk,field,role,at,1));
                foreach (var role in new[]{ Role.Line,Role.Line,Role.Line,Role.Line,Role.Guard,Role.Guard,Role.AntiArmor,Role.AntiArmor,
                    Role.Mole,Role.Engineer,Role.Scout,Role.Sniper,Role.Drone,Role.Mortar,Role.IFV,own.LightTransport,Role.Hauler,Role.Hauler }) Join(role,home);
                for (int b=0;b<Town.BlockCount;b++) Join(Role.Line,town.BlockCenter(b));
                if (hunter) Join(Role.Specialist,home);
                if (flies) Join(Role.Apache,home+Vector2.right*50);
                if (ordered) own.Queue.Add(new Production(own,own.Sites[0]) { Stats=Profile.Roster[(int)Role.Specialist],Left=200,Paid=true });
                own.Count=desk.Units.Count;
                var ai=field.Planner(own,field.Structures,towns:new[]{town});
                void See(int tick) => desk.Receive(new Sighting(501,tick,"Tank",town.Center+(town.Center-home).normalized*110,Vector2.left,Role.Tank),tick);
                if (tank) See(2);
                if (stood>0)
                {
                    // A launcher squad is on its way to a window that looks on it, and it stays where it is.
                    ai.Think(desk,2,false);
                    var window=field.Structures.First(b=>b.Holdable && ai.picture.Overlooks(b,ai.picture.Threats.Single()));
                    int now=2+stood*Production.TicksPerSecond;
                    foreach (var team in sections) ReportAt(desk,team,team.People[0].Position,now);
                    var hunters=desk.Units.Find(static g=>g.Role==Role.AntiArmor);
                    hunters.EnRoute=true;
                    hunters.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=2,Building=window.Id },window.Door);
                    See(now);
                    ai.Think(desk,now);
                }
                else ai.Think(desk,2);
                return string.Join(" ",ai.Orders.FindAll(d=>d.Kind==Directive.Recruit).ConvertAll(d=>d.Role.ToString()));
            }
            var quote=new Force(-1,home,"Test",0);
            int gunship=quote.UnitCost(Role.Apache), raid=quote.UnitCost(Role.Specialist);
            void Expect(string buys,string what,string got) => Require(got==buys,$"{what}: bought '{got}'");
            Expect("Specialist","saved on while a tank nobody can get at stands at his town",Buys(raid));
            Expect("","bought an answer to nothing",Buys(raid,tank:false));
            Expect("","a second answer beside a raid team that is ready",Buys(raid,hunter:true));
            Expect("","a second answer while one is on order",Buys(raid,ordered:true));
            Expect("","an answer beside a gunship that is ready",Buys(raid,flies:true));
            Expect("","an answer beside launchers that only just have it in their sights",Buys(raid,stood:5));
            Expect("Specialist","saved on while a tank stands unharmed in front of his launchers",Buys(raid,stood:200));
            Expect("","spent the gunship's price just before it was in",Buys(gunship-1));
            Expect("Apache","no gunship with its price in",Buys(gunship));
        }

        static void TownArmour(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            var home=vale.Size.Mirror(vale.home);
            // The five squads are already in the field. Only the vehicle crew is at the depot.
            var force=new Force(-1,home,"Test",0);
            force.Personnel=force.UnitPersonnel(Role.IFV);
            var forward=new Site { Side=-1,Type=Works.ForwardBase,Position=Vector2.MoveTowards(town.Center,home,15) };
            force.Sites.Add(forward);
            var desk=new CommandPost();
            Reinforce(desk,field,force,1,Role.Line,Role.Line,Role.Line,Role.Guard,Role.AntiArmor,Role.Hauler,Role.Hauler);
            force.Supplies=force.UnitCost(Role.IFV);
            var ai=field.Planner(force,towns:new[]{town});
            bool OrdersAt(int tick,int index)
            {
                ai.Think(desk,tick);
                return ai.Orders.Exists(d=>d.Kind==Directive.Base && d.Building==index) &&
                    ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.IFV);
            }
            Require(OrdersAt(1,1),"IFV not offered at the nearby town base");
            force.SelectBase(1);
            ai.PurchaseResult(Role.IFV,"Blocked",2,forward);
            Require(OrdersAt(302,0) && force.DeploymentBase==1,"Armour retried the blocked exit or changed the base during planning");
            force.SelectBase(0);
            Require(OrdersAt(1203,1),"A cleared forward base stayed excluded");

            // The gun can cover the approach even when only its crew can leave.
            var column=new CommandPost();
            Reinforce(column,field,force,1,Role.Line,Role.Line,Role.Line,Role.Guard,Role.AntiArmor,Role.Hauler);
            var firstGun=field.Planner(force,towns:new[]{town});
            firstGun.Think(column,1);
            Require(!force.CanMount(Role.IFV) && firstGun.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.IFV),
                "Passed up a bare gun that can cover the advance");
            force.Personnel+=force.UnitPersonnel(Role.Line);
            force.Supplies+=force.UnitCost(Role.Line);
            firstGun.Think(column,2);
            Require(force.CanMount(Role.IFV) && firstGun.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.IFV),
                "Bought a second unarmed truck before the mounted escort");
            float night=field.SightShare(Mathf.RoundToInt(Vale.SecondOf(vale.Id,0)*Production.TicksPerSecond));
            foreach (Faction issue in System.Enum.GetValues(typeof(Faction)))
            {
                var hull=Profile.Roster[(int)Role.IFV].VehicleFor(issue);
                float day=Commander.GunCover(issue,1,1), dark=Commander.GunCover(issue,night,1);
                Require(dark>0 && (hull.Optics.Thermal ? dark==day : dark<day),"Escort ignored its night sight for "+issue);
                float both=Commander.GunCover(issue,1,2);
                Require(both>day && Commander.GunCover(issue,1,Town.BlockCount)<=Town.BlockCount*Laws.Quarter,
                    "Escort missed the relief or counted defenders twice for "+issue);
            }
            foreach (var role in new[]{Role.IFV,Role.Tank})
            {
                var unit=Profile.Roster[(int)role];
                float best=0;
                foreach (Faction issue in System.Enum.GetValues(typeof(Faction)))
                {
                    float lit=Commander.GroundCover(unit,issue,1), dim=Commander.GroundCover(unit,issue,night);
                    best=Mathf.Max(best,lit);
                    var glass=unit.VehicleFor(issue).Optics;
                    bool shortened=glass.Reach(night)*Laws.VehicleScale<2*Town.SearchRadius;
                    Require(dim>0 && lit<=1 && (shortened ? dim<lit : dim==lit),
                        $"Invalid approach cover for {issue} {role}");
                }
                Require(best==1,$"The best daylight {role} must count as one vehicle");
            }

            var coverage=new CommandPost();
            var relief=field.Planner(force,towns:new[]{town});
            Station(coverage,field,Role.Line,town.BlockCenter(0),1);
            relief.Think(coverage,1,false);
            float uncovered=relief.EscortWork(Role.IFV,home,0);
            Require(uncovered>0 && relief.EscortWork(Role.IFV,home,relief.ForecastLeft)==0,
                "Escort did not depend on time left to cover the squad");
            Station(coverage,field,Role.IFV,town.BlockCenter(0),2);
            Require(relief.EscortWork(Role.IFV,home,0)<uncovered,"Second gun counted men already covered");

            // A vehicle by itself holds no town. It goes where a squad does.
            Station(desk,field,Role.Line,town.BlockCenter(0),1203);
            var vehicle=Register(desk,field,Role.IFV,home,1203);
            ai.Think(desk,1203,false);
            Require(ai.Orders.Exists(d=>d.Group==vehicle.Id && d.Reason=="Support town" && town.Contains(d.Point) &&
                (d.Point-forward.Position).magnitude>forward.Plan.Radius),"IFV parked on the town FOB apron");
            Require(ai.Orders.Exists(d=>d.Group==vehicle.Id && Vector2.Dot(d.Front,(vale.home-d.Point).normalized)>.7f),
                "IFV sent into town with its flank to the enemy's base");
            // Leave the request undispatched, as when the crew finds no firing position.
            ai.Think(desk,1204,false);
            Require(ai.Orders.Exists(d=>d.Group==vehicle.Id && d.Reason=="Support town"),
                "An unsent request held the town escort at home");
            var crew=desk.Units[vehicle.Id];
            ReportMove(crew,1204,crew.Position);
            ai.Think(desk,1205,false);
            Require(!ai.Orders.Exists(d=>d.Group==vehicle.Id),"A dispatched escort order was repeated");

            // On the way in it waits for the squad. A fight that its gun reaches from the town calls it there, one farther out doesn't.
            float reach=Profile.Roster[(int)Role.Tank].DirectRange, way=reach+60;
            Require((home-town.Center).magnitude>way,"The town is too near for this check");
            string Sent(float distance,bool shotAt)
            {
                var post=new CommandPost();
                var at=Vector2.MoveTowards(town.Center,home,distance);
                var squad=Register(post,field,Role.Line,at,1);
                var gun=Register(post,field,Role.Tank,Vector2.MoveTowards(town.Center,home,way),1);
                post.Units[squad.Id].UnderFire=shotAt;
                var alone=field.Planner(new Force(-1,home,"Test",0),towns:new[]{town});
                alone.Think(post,1,false);
                foreach (var d in alone.Orders) if (d.Group==gun.Id && d.Kind==Directive.Move) return town.Contains(d.Point) ? "town" : d.Reason;
                return "stays";
            }
            string calm=Sent(reach-20,false), beside=Sent(reach-20,true), far=Sent(reach+40,true);
            Require(calm!="town" && beside=="town" && far!="town",
                $"A tank {way:F0} m from the town: squad {reach-20:F0} m out {calm}, shot at there {beside}, shot at {reach+40:F0} m out {far}");

            var flank=TownChecks.Seen(field,0);
            var patrol=new CommandPost();
            var first=Register(patrol,field,force.LightTransport,home,1);
            var second=Register(patrol,field,force.LightTransport,home,1);
            var cannon=Register(patrol,field,Role.IFV,home,1);
            foreach (var flag in new[]{town,flank})
                for (int i=0;i<Town.FrontBlocks;i++) Station(patrol,field,Role.Line,flag.BlockCenter(i),1);
            patrol.Receive(new Sighting(501,1,"Armour",town.Center,Vector2.left,Role.Tank),1);
            var planner=field.Planner(force,towns:new[]{town,flank});
            planner.Think(patrol,1,false);
            bool Supports(Section unit,Town flag) => planner.Orders.Exists(d=>d.Group==unit.Id && flag.Contains(d.Point));
            Require(Supports(first,flank) && Supports(second,flank) && Supports(cannon,town),
                "Machine guns followed armour into town or the IFV abandoned the armoured approach");
            var driver=patrol.Units[cannon.Id];
            ReportMove(driver,1,planner.Orders.Find(d=>d.Group==cannon.Id).Point);
            driver.Position=town.Center;
            driver.ReportedAt=101;
            planner.Think(patrol,101,false);
            Require(!planner.Orders.Exists(d=>d.Group==cannon.Id),
                "The moving IFV was sent back to its last radio position");
            patrol.Receive(new Sighting(502,501,"Armour",flank.Center,Vector2.left,Role.Tank),501);
            driver.ReportedAt=501;
            planner.Think(patrol,501,false);
            Require(!planner.Orders.Exists(d=>d.Group==cannon.Id),
                "A second town took the IFV before it finished its first approach");
            Require(!planner.Orders.Exists(d=>d.Group==first.Id || d.Group==second.Id),
                "An escort was sent into reported armour when both flags were covered");

            // A parking space alongside the requested one still covers the flag.
            var duty=new CommandPost();
            Station(duty,field,Role.Line,town.BlockCenter(0),1);
            var escort=Register(duty,field,Role.IFV,home,1);
            var truck=duty.Units[escort.Id];
            var watch=field.Planner(force,towns:new[]{town});
            watch.Think(duty,1,false);
            var post=watch.Orders.Find(d=>d.Group==escort.Id && d.Reason=="Support town");
            Require(town.Contains(post.Point),"No support order for the carrier");
            ReportMove(truck,1,post.Point);
            Register(duty,field,Role.Guard,home+Vector2.up*80,501,reserve:0);
            bool Dispatched(int tick)
            {
                watch.Think(duty,tick,false);
                return watch.Orders.Exists(d=>d.Group==escort.Id);
            }
            Require(!Dispatched(501),"A delivery interrupted the carrier on its way to the fight");
            ReportAt(duty,escort,Vector2.MoveTowards(post.Point,town.Center,8),502);
            Require(!Dispatched(542),"The commander moved a parked gun off a clear lane");
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            Require(Dispatched(582) && watch.Orders.Exists(d=>d.Group==escort.Id && d.Reason=="Deliver stores"),
                "The carrier stayed tied to a secure flag instead of taking supplies to the guard");
        }

        // A tank is beyond the last town when its orders come. Wherever it is sent, it drives home to get there and pulls
        // in with its engine towards the enemy's base. Once it stands, a shot from there has to meet the front plate.
        // In one battle or another it is in a fight or sent for repairs before it stands. It has four to take its place in.
        static void ParkedFront(Vale vale)
        {
            int stood=0;
            string late="";
            for (int seed=0;seed<4;seed++)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,versus:true),seed);
                var enemy=game.Rival.Yard;
                var last=game.Towns[0];
                foreach (var town in game.Towns)
                    if ((town.Center-enemy).sqrMagnitude<(last.Center-enemy).sqrMagnitude) last=town;
                var tank=game.StageCheck(1,Role.Tank,Vector2.MoveTowards(last.Center,enemy,90));
                game.Handover(1);
                var g=game.Groups[tank.Id];
                // A halt on the way, held up or for a shot, isn't his place yet.
                bool Stands() => g.Task=="Support town" && !g.Pending && !g.EnRoute && !tank.Leader.Walking && !tank.Leader.TurningHull &&
                    Vector2.Distance(tank.Position,tank.Destination)<=1;
                // It lets the squads go into the town ahead of it. Sent to an attack or home for repairs meanwhile, it isn't late.
                for (int given=0;!Stands() && tank.Leader.Mobile && game.Winner==0 && given<720*Production.TicksPerSecond;game.Tick())
                    if (g.Task=="Support town") given++;
                bool posted=false;
                foreach (var town in game.Towns) posted|=Stands() && town.Contains(tank.Position);
                if (!posted)
                {
                    late+=$" start {seed}: {g.Task} at {tank.Position} for {tank.Destination}, {tank.Leader.Trace(game.Map.Routes)};";
                    continue;
                }
                stood++;
                Require(Shot.ArmorFace(tank.Leader.Facing,Weapon.Cannon,enemy.World(0),tank.Position.World(0),default).front,
                    $"Start {seed}: the tank stands {Vector2.Angle(tank.Leader.Facing,enemy-tank.Position):F0} degrees off the enemy's base, flank or engine to its guns");
            }
            Require(stood>1,$"The tank took its place in a town in {stood} of 4 battles:{late}");
        }

        static void BaseWorks(Vale vale,Battlefield field)
        {
            foreach (int side in new[]{1,-1})
            {
                var home=side>0 ? vale.home : vale.Size.Mirror(vale.home);
                var own=new Force(side,home,"Test",0,size:vale.Size) { Supplies=500, Personnel=30 };
                foreach (var type in new[]{Works.Bunkhouse,Works.ForwardBase,Works.Clinic})
                    own.Sites.Add(new Site { Side=side,Type=type,Position=home });
                var ai=field.Planner(own);
                var desk=new CommandPost();
                foreach (var type in new[]{Works.Trench,Works.Outpost})
                {
                    ai.Think(desk,13*60*Production.TicksPerSecond);
                    var order=ai.Orders.Find(d=>d.Kind is Directive.Build or Directive.Line);
                    Require(order.Type==type && (order.Kind is Directive.Build or Directive.Line),
                        $"Expected {type} next at the base, got {order.Kind} {order.Type} from {string.Join(", ",ai.Orders.ConvertAll(d=>$"{d.Kind} {d.Type} {d.Role}"))}");
                    if (type==Works.Trench)
                    {
                        var center=(order.Path[0]+order.Path[1])*.5f;
                        var approach=(ai.OpponentYard-home).normalized;
                        Require(Vector2.Dot(approach,center-home)>0 && (center-home).magnitude<own.Sites[0].CaptureReach+5 &&
                            Mathf.Abs(Vector2.Dot(approach,order.Path[0]-order.Path[1]))<.01f,
                            "The trench failed to cover the approach within guarding distance of headquarters");
                    }
                    ai.Placed(true);
                }
                ai.Think(desk,13*60*Production.TicksPerSecond);
                Require(!ai.Orders.Exists(d=>d.Kind is Directive.Build or Directive.Line),"Guns were ordered at a base where nobody mans them");
            }
        }

        static void ForwardWorks(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var desk=new CommandPost();
            var force=new Force(-1,vale.home,"Test",0)
                { Supplies=Skirmish.Price(Works.ForwardBase),Personnel=Blueprint.Of(Works.ForwardBase).Staff };
            var ai=field.Planner(force,towns:new[]{town});
            ai.Think(desk,Production.TicksPerSecond*60);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Line && d.Type==Works.Trench),"Missing opening trench");
            ai.Placed(true);
            int tick=6*60*Production.TicksPerSecond;
            Direction Plan()
            {
                tick+=500;
                ai.Think(desk,tick);
                return ai.Orders.Find(d=>d.Kind==Directive.Build);
            }
            for (int i=0;i<3;i++)
            {
                Require(Plan().Type==Works.ForwardBase,"A blocked plot skipped the forward base");
                ai.Placed(false);
                tick+=800;
            }
            var first=Plan();
            Require(first.Type==Works.ForwardBase && town.Contains(first.Point),"Forward base drifted home");
            ai.Placed(true);
            force.AddWork(new Assignment { Type=Works.ForwardBase,Side=-1,Start=first.Point });
            Require(Plan().Kind!=Directive.Build,"A booking released an outpost or duplicate base");
            force.Works.Clear();
            var retry=Plan();
            Require(retry.Type==Works.ForwardBase && town.Contains(retry.Point),"Cancelled forward work never recovered");
            ai.Placed(true);
            var site=new Site { Side=-1,Type=Works.ForwardBase,Position=retry.Point };
            force.Sites.Add(site);
            // A foot squad stays in the budget even before its six recruits arrive.
            force.Supplies=force.UnitCost(Role.Line)+Skirmish.Price(Works.Outpost);
            force.Personnel+=force.UnitPersonnel(Role.Line);
            var post=Plan();
            Require(post.Kind==Directive.Build && post.Type==Works.Outpost && Vector2.Distance(post.Point,site.Position)<20,
                $"Expected an outpost by {site.Position}, got {post.Kind} {post.Type} at {post.Point}");
            ai.Placed(true);
            force.Sites.Add(new Site { Side=-1,Type=Works.Outpost,Position=post.Point });
            site.Lost=true;
            town.Advance(true,true);
            Require(Plan().Kind!=Directive.Build,"Rebuilt a lost forward base on a disputed flag");
            town.Advance(false,true);
            var replacement=Plan();
            Require(replacement.Type==Works.ForwardBase && town.Contains(replacement.Point),
                "The lost forward base was never restored at the recovered town");
        }

        static void BlockedConstruction(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl));
            var force=game.Rival;
            var ai=game.Resident;
            var plot=game.FindSite(force,Works.Bunker,force.Yard,0,20);
            Require(plot.HasValue,"No opening defence plot");
            var project=new Assignment { Type=Works.Bunker,Side=force.Side,Start=plot.Value };
            ai.AvoidPlot(project,7);
            var next=game.FindSite(force,project.Type,force.Yard,0,20,avoid:ai.FailedSite(project.Type));
            Require(next.HasValue && Vector2.Distance(next.Value,project.Start)>project.Plan.Radius,
                "The replacement reused a blocked plot");
            PlanningHandover(game);
            LineRetries(game,next.Value);
            ExcavatorRoad();
            RecalledCrew();
            DriversResume();
            DriversGiveUp(false);
            DriversGiveUp(true);
            TownUpkeep();
            RestingCrew();
            ForwardBaseCrew();
            ForwardBasePlace();
            BaseBeforeWish();
        }

        static void ExcavatorRoad()
        {
            var game=CheckTerrain.Flat().Encounter();
            var middle=game.Map.Size.Center;
            var half=Vector2.right*(2*Person.RifleRange);
            var crew=game.StageCheck(-1,Role.Mole,middle-half);
            var desk=game.Desk(-1);
            var g=desk.Units[crew.Id];
            var job=new Assignment { Side=-1,Type=Works.Clinic,Start=middle+half };
            game.Rival.AddWork(job);
            string Watch(Vector2 at)
            {
                desk.ReportNow(++game.Ticks,crew);
                g.Busy=false;
                desk.Receive(new Sighting(501,game.Ticks,"Contact",at,Vector2.left,Role.Line),game.Ticks);
                game.Resident.Think(desk,game.Ticks,false);
                return game.Help(job,new[]{g});
            }
            // An order given by hand is refused with the reason, and leaves the job as it was.
            Require(Watch(job.Start)=="Enemy watches the road" && job.RetryAt==0 && !job.RoadWatched,"A refused crew wasn't told why");
            game.DispatchExcavator(job);
            Require(game.AssignedExcavator(job)==null && game.ExcavatorStatus(job)=="Enemy watches the road",
                "Crew drove into reported fire or failed to explain the wait");
            Watch(middle+Vector2.up*(Person.RifleRange/2));
            Require(game.AssignedExcavator(job)==g && !job.RoadWatched,"A safe detour left the machine idle");
            game.RadioFor(-1).Advance(game.Ticks+=100);
            Require(crew.Work==job && crew.Destination.y<middle.y-Person.RifleRange/2,
                "The excavator took the watched road or lost its assignment at the bend");
        }

        // Two excavators dig. The front one leaves when a gun has it in view, and keeps its job. Once its site is fought
        // over it drops that job, only its own, and does so once.
        static void RecalledCrew()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var at=game.Map.Size.Center;
            var own=new Force(-1,at-Vector2.right*220,"Test",0);
            var desk=new CommandPost();
            var ai=game.Resident.Opponent(own);
            (Section team,Assignment job) Dig(Vector2 site)
            {
                var team=Register(desk,game.Map,Role.Mole,site,1);
                var job=new Assignment { Type=Works.Wire,Side=-1,Start=site };
                own.AddWork(job);
                var g=desk.Units[team.Id];
                g.ApplyOrder(new OrderDetails { Kind=Intent.Work,OrderedAt=1,Work=job.Ticket },site);
                g.Acknowledged=++g.Issued;
                return (team,job);
            }
            var rear=Dig(at-Vector2.right*90);
            var front=Dig(at);
            void Review(int tick,float enemy)
            {
                foreach (var (team,_) in new[]{rear,front}) ReportAt(desk,team,team.Leader.Position,tick);
                desk.Receive(new Sighting(501,tick,"Contact",at+Vector2.right*enemy,Vector2.left,Role.Line),tick);
                ai.Think(desk,tick,false);
            }
            void Leaves(string error)
            {
                var away=ai.Orders.FindAll(d=>d.Kind==Directive.Move);
                Require(away.Count==1 && away[0].Group==front.team.Id && Vector2.Distance(away[0].Point,at)>10,error);
            }
            Review(2,Person.RifleRange-10);
            Leaves("A gun in view of the front site moved the wrong excavator or none");
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Cancel),"A report alone took an excavator's job away");
            Review(202,Skirmish.ContestRadius-10);
            Leaves("The wrong excavator left a site that is fought over");
            var cancelled=ai.Orders.FindAll(d=>d.Kind==Directive.Cancel);
            Require(cancelled.Count==1 && cancelled[0].Building==front.job.Ticket,
                "An excavator that left took the job behind it along");
            Review(242,Skirmish.ContestRadius-10);
            Require(!ai.Orders.Exists(d=>d.Kind is Directive.Move or Directive.Cancel),"Called a job off without calling the crew back");
        }

        // A delivery with no way through or round waits as long as walking there would take, not for the rest of the battle.
        // Then its driver is free for the next job, whether he was called back or has stopped for what he sees himself.
        static void DriversGiveUp(bool covered)
        {
            var game=CheckTerrain.Flat().Encounter();
            var at=game.Map.Size.Center;
            var truck=game.StageCheck(-1,Role.Hauler,at);
            var dry=game.StageCheck(-1,Role.Line,at+Vector2.right*150);
            truck.Reserve=truck.Capacity;
            dry.Reserve=0;
            foreach (var p in dry.People) p.Ammo=0;
            var desk=game.Desk(-1);
            var g=desk.Units[truck.Id];
            var ai=game.Resident;
            Direction Review(bool watched,string reason)
            {
                desk.ReportNow(game.Ticks,truck);
                desk.ReportNow(game.Ticks,dry);
                if (watched) desk.Receive(new Sighting(501,game.Ticks,"Contact",at+Vector2.right*75,Vector2.left,Role.Line),game.Ticks);
                ai.Think(desk,game.Ticks,true);
                return ai.Orders.Find(d=>d.Group==truck.Id && d.Reason==reason);
            }
            void Deliver() => game.RadioFor(-1).Advance(game.Ticks+=100);
            Deliver();
            var load=Review(false,"Deliver stores");
            Require(load.Reason!=null,"no truck was sent to the dry squad");
            game.Transmit(truck,Intent.Move,load.Point,load.Reason,purpose:load.Purpose);
            ai.ServiceOrder(g);
            Deliver();
            var back=Review(true,"Pull back out of fire");
            Require(back.Evade==true,"the truck drove on into a rifle squad");
            if (covered) Require(truck.PauseOrder(OrderPause.Watched,game.Ticks),"the truck could not stop for the rifles");
            else game.ShelterDriver(truck,back.Point,true);
            Deliver();
            truck.Leader.Put(back.Point);
            truck.Leader.StandDown(game.Ticks);
            int since=game.Ticks;
            Direction wait=default;
            while (wait.Reason==null && game.Ticks-since<6*60*Production.TicksPerSecond)
            {
                wait=Review(true,"Wait for a safe road");
                Deliver();
            }
            Require(wait.Reason!=null && game.Ticks-since>=30*Production.TicksPerSecond,
                wait.Reason==null ? "a truck with no way through stayed parked with its load for six minutes" :
                "the truck gave up its delivery before walking there would have been quicker");
            game.Transmit(truck,Intent.Move,wait.Point,wait.Reason,purpose:wait.Purpose);
            Deliver();
            Require(truck.PausedFor==OrderPause.None && !ai.OnRun(g.Id),"the truck was not freed for the next job");
        }

        static void DriversResume()
        {
            foreach (var role in new[]{Role.Hauler,Role.Mole})
            {
                var game=CheckTerrain.Flat().Encounter();
                var at=game.Map.Size.Center;
                var team=game.StageCheck(-1,role,at);
                var desk=game.Desk(-1);
                var g=desk.Units[team.Id];
                var goal=at+Vector2.right*(Person.RifleRange+Skirmish.ContestRadius);
                var job=role==Role.Mole ? new Assignment { Side=-1,Type=Works.Clinic,Start=goal } : null;
                if (job!=null) game.Rival.AddWork(job);
                game.Transmit(team,job==null ? Intent.Supply : Intent.Work,goal,"Trip",work:job);
                void Deliver()
                {
                    game.RadioFor(-1).Advance(game.Ticks+=100);
                    desk.ReportNow(game.Ticks,team);
                }
                Deliver();
                int order=team.LastOrder;
                var destination=team.Destination;
                Direction Review(float distance)
                {
                    desk.Receive(new Sighting(501,game.Ticks,"Contact",at+Vector2.right*distance,Vector2.left,Role.Line),game.Ticks);
                    game.Resident.Think(desk,game.Ticks,false);
                    return game.Resident.Orders.Find(d=>d.Group==team.Id && d.Evade.HasValue);
                }
                var back=Review(Person.RifleRange-10);
                Require(back.Evade==true && back.Point!=goal,$"{role} drove through reported fire");
                game.ShelterDriver(team,back.Point,true);
                Deliver();
                Require(team.PausedFor==OrderPause.RoadClosed && g.Activity==OrderPause.RoadClosed.Reason() &&
                    !g.Holding && team.Work==job && team.Destination==destination && !Review(Person.RifleRange-10).Evade.HasValue,
                    $"{role} lost the job or drove on while watched");
                Deliver();
                if (role==Role.Hauler)
                {
                    Require(!Review(Person.RifleRange*3).Evade.HasValue && g.EnRoute,
                        "An all-clear interrupted the truck on its way into cover");
                    team.Leader.Put(back.Point);
                    team.Leader.StandDown(game.Ticks);
                    Deliver();
                    Require(!g.EnRoute && !Review(Person.RifleRange*2+Skirmish.ContestRadius/2).Evade.HasValue,
                        "The truck resumed while a reported gun still covered the destination");
                    Deliver();
                    Require(!Review(Person.RifleRange*3).Evade.HasValue,"The truck took one quiet report for an all-clear");
                    Deliver();
                    Require(!Review(Person.RifleRange-10).Evade.HasValue,"The truck ignored renewed danger");
                    Deliver();
                    Require(!Review(Person.RifleRange*3).Evade.HasValue,"The truck kept the cancelled all-clear");
                    game.Ticks+=Skirmish.ResumeTicks-1;
                    desk.ReportNow(game.Ticks,team);
                    Require(!Review(Person.RifleRange*3).Evade.HasValue,"The truck left before the road cleared");
                    ++game.Ticks;
                }
                Require(Review(Person.RifleRange*3).Evade==false,$"{role} did not get the all-clear");
                game.ShelterDriver(team,destination,false);
                Deliver();
                Require(team.LastOrder==order && team.PausedFor==OrderPause.None && team.Work==job &&
                    team.Leader.TravelPending && team.Leader.Goal==team.Destination,$"{role} failed to resume its own trip");
                game.ShelterDriver(team,back.Point,true);
                Deliver();
                game.ShelterDriver(team,destination,false);
                game.Transmit(team,Intent.Hold,team.Position,"Hold");
                Deliver();
                Require(team.Holding && team.PausedFor==OrderPause.None && team.Work==null,"Late all-clear overrode Hold");
            }
        }

        static void TownUpkeep()
        {
            var field=new Battlefield(CheckTerrain.Flat());
            var town=new Town(field,0);
            int tick=8*60*Production.TicksPerSecond;
            var at=town.BlockCenter(0);
            var own=new Force(-1,at-Vector2.right*100,"Test",0);
            var ai=field.Planner(own,towns:new[]{town});
            var desk=new CommandPost();
            var digger=Station(desk,field,Role.Mole,at-Vector2.right*6,tick);
            Station(desk,field,Role.Line,at,tick);
            ai.Placed(true); // opening trench
            Direction Review()
            {
                var memory=town.Known(-1);
                for (int b=0;b<Town.BlockCount;b++) memory.See(b,town.Block(b),null,tick);
                memory.Hear(null);
                ai.ReviewWithFreshReports(desk,tick,true);
                return ai.Orders.Find(d=>d.Kind==Directive.Line);
            }
            Require(Review().Path==null,"Dug a town before securing it");
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            tick+=100;
            var line=Review();
            Require(line.Path!=null && line.Type==Works.Trench && town.Contains((line.Path[0]+line.Path[1])*.5f) &&
                Mathf.Abs(Vector2.Dot((line.Path[1]-line.Path[0]).normalized,(ai.EnemyYard(town.Center)-town.Center).normalized))<.1f,
                "Free excavator did not cut across a held town's approach");
            ai.Placed(true);
            var truck=Station(desk,field,Role.Hauler,at,tick);
            truck.Leader.Injuries=1;
            tick+=100;
            ReportAt(desk,truck,at,tick);
            own.Supplies=desk.Units[truck.Id].RepairCost;
            Review();
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Repair && d.Group==digger.Id && d.Building==truck.Id),
                "An idle excavator ignored the damaged truck beside it in a held town");
        }

        // With the forward base up and nothing to build, the excavator at the front goes back behind the main base. It stays
        // while a job is open, and before there is a forward base.
        static void RestingCrew()
        {
            var home=CheckTerrain.Flat().Size.Center-Vector2.right*220;
            Vector2? Sent(bool based,bool job)
            {
                var game=new Skirmish(CheckTerrain.Flat());
                var own=new Force(-1,home,"Test",0);
                var desk=new CommandPost();
                var front=home+Vector2.right*200;
                var team=Register(desk,game.Map,Role.Mole,front,1);
                if (based) own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=front });
                if (job) own.AddWork(new Assignment { Type=Works.Wire,Side=-1,Start=front });
                ReportAt(desk,team,team.Leader.Position,2);
                var ai=game.Resident.Opponent(own);
                ai.Think(desk,2,false);
                var sent=ai.Orders.FindAll(d=>d.Kind==Directive.Move && d.Group==team.Id);
                return sent.Count>0 ? sent[0].Point : null;
            }
            Require(Sent(true,false) is Vector2 back && Vector2.Distance(back,home) is >15 and <60,
                "An excavator without work stayed at the front");
            Require(Sent(true,true)==null,"An excavator left while a job was open");
            Require(Sent(false,false)==null,"An excavator left the front before a base stood there");
        }

        // A forward base stands on his own side of the front, also in a city where the first free yard lies beyond it.
        static void ForwardBasePlace()
        {
            var game=new Skirmish(Vale.Load(District.Fallujah),new MatchRules(BattleMode.Conquest),1);
            game.EnableDuel();
            var begun=new System.Collections.Generic.HashSet<Assignment>();
            while (game.Winner==0 && game.Seconds<10*60)
            {
                game.Tick();
                foreach (var own in new[]{game.Rival,game.Company})
                {
                    var ai=game.Planner(own);
                    if (ai==null || own.Works.Find(static w=>w.Type==Works.ForwardBase) is not { } work || !begun.Add(work)) continue;
                    float front=Vector2.Distance(ai.Gathering,own.Yard), at=Vector2.Distance(work.Start,own.Yard);
                    Require(at<=front,$"Side {own.Side} began a forward base {at-front:F0} m beyond its own front at {game.Seconds:F0} s");
                }
            }
            Require(begun.Count>0,"Nobody began a forward base");
        }

        // A tank is on report and he wants a gun vehicle of his own. While he can't pay for it yet, the first forward base goes first.
        // Once he has begun to save he finishes.
        static void BaseBeforeWish()
        {
            var vale=CheckTerrain.Flat();
            // The post of the stop he marches on is kept back.
            int price=Skirmish.Price(Works.ForwardBase)+Blueprint.Of(Works.Outpost).Cost;
            Works? Ordered(bool begun)
            {
                var field=new Battlefield(vale);
                var home=vale.home;
                var own=new Force(-1,home,"Test",0) { Supplies=price, Personnel=60 };
                foreach (var type in new[]{Works.Bunkhouse,Works.Clinic})
                    own.Sites.Add(new Site { Side=-1,Type=type,Position=home });
                var ai=field.Planner(own);
                var desk=new CommandPost();
                for (int i=0;i<5;i++) Register(desk,field,Role.Line,home,1);
                for (int i=0;i<3;i++) Register(desk,field,Role.AntiArmor,home,1);
                Register(desk,field,Role.Mole,home,1);
                desk.BaseReport(0,vale.Size.Mirror(home),true,1,main:true);
                Direction Review(int tick)
                {
                    desk.Receive(new Sighting(501,tick,"Contact",vale.Size.Mirror(home),Vector2.left,Role.Tank),tick);
                    ai.ReviewWithFreshReports(desk,tick,planEconomy:true);
                    return ai.Orders.Find(static d=>d.Kind is Directive.Build or Directive.Line or Directive.Recruit);
                }
                Review(1);
                ai.Placed(true);
                if (begun) Review(201);
                ai.Placed(true);
                ai.Secured=1;
                var order=Review(401);
                return order.Kind==Directive.Build ? order.Type : null;
            }
            Require(Ordered(false)==Works.ForwardBase,"He began to save for a gun vehicle before his first forward base");
            Require(Ordered(true)!=Works.ForwardBase,"He broke off a saving that had begun");
        }

        // The forward base in Conquest: its crew drives on past a gun that cannot see the road, and pulls back from one
        // that can. When they fight over the site the base is given up and ordered again further back, where it is quiet.
        // Nobody is sent to the old site for two minutes, or to any while they fight at all of them. A site nobody is at
        // doesn't keep its stores for a crew that can't get there.
        static void ForwardBaseCrew()
        {
            var vale=CheckTerrain.Flat();
            var field=new Battlefield(vale);
            var home=vale.home;
            var own=new Force(-1,home,"Test",0) { Supplies=2000, Personnel=60 };
            foreach (var type in new[]{Works.Bunkhouse,Works.Clinic})
                own.Sites.Add(new Site { Side=-1,Type=type,Position=home });
            var structures=new System.Collections.Generic.List<Structure>();
            var ai=field.Planner(own,structures);
            var desk=new CommandPost();
            for (int i=0;i<5;i++) Register(desk,field,Role.Line,home,1);
            var crew=desk.Units[Register(desk,field,Role.Mole,home,1).Id];
            desk.BaseReport(0,vale.Size.Mirror(home),true,1,main:true);
            Direction Review(int tick)
            {
                ai.ReviewWithFreshReports(desk,tick,planEconomy:true);
                return ai.Orders.Find(d=>d.Kind is Directive.Build or Directive.Line);
            }
            Review(1);
            var stop=ai.Operations[0].Objective;
            CompleteOutpost(own,structures,stop+Vector2.down*20,new Routes());
            foreach (var g in desk.Units) if (ai.Committed(g.Id)) g.Position=stop;
            for (int tick=201;tick<1000;tick+=200) Review(tick);
            Require(ai.Secured==1,"The first stop was never secured");

            int now=13*60*Production.TicksPerSecond;
            var order=Review(now);
            for (int i=0;i<4 && order.Type!=Works.ForwardBase;i++) { ai.Placed(true); order=Review(now+=100); }
            Require(order.Type==Works.ForwardBase,$"Expected the forward base, got {order.Kind} {order.Type}");
            ai.Placed(true);
            var site=order.Point;
            var job=new Assignment { Type=Works.ForwardBase,Side=-1,Start=site };
            own.AddWork(job);
            crew.ApplyOrder(new OrderDetails { Kind=Intent.Work,OrderedAt=now,Work=job.Ticket },site);
            crew.Acknowledged=++crew.Issued;
            crew.EnRoute=true;
            crew.Position=Vector2.MoveTowards(site,home,60);
            Direction Seen(float beyond)
            {
                desk.Receive(new Sighting(501,now+=200,"Contact",site+(site-home).normalized*beyond,Vector2.left,Role.Line),now);
                return Review(now);
            }
            void Expect(float beyond,bool waits,bool gives,string error)
            {
                Seen(beyond);
                Require(ai.Orders.Exists(d=>d.Kind==Directive.Move && d.Group==crew.Id)==waits &&
                    ai.Orders.Exists(d=>d.Kind==Directive.Cancel && d.Building==job.Ticket)==gives,error);
            }
            Expect(Person.RifleRange+10,false,false,"The crew turned round for a gun that cannot see its road");
            Expect(Skirmish.ContestRadius+10,true,false,"The crew drove into view of a gun, or gave up its base for it");
            Expect(Skirmish.ContestRadius-10,true,true,"The crew drove on to a site that was fought over");
            own.Works.Remove(job);
            crew.ApplyOrder(new OrderDetails { Kind=Intent.Hold,OrderedAt=now },crew.Position);
            crew.EnRoute=false;
            int left=now;
            order=Review(now+=100);
            Require(order.Type==Works.ForwardBase && Vector2.Distance(order.Point,site)>=Skirmish.ContestRadius && Vector2.Distance(order.Point,stop)<150,
                $"The base was not ordered again where it is quiet: {order.Kind} {order.Type}, {Vector2.Distance(order.Point,site):F0} m from the fight");
            Require(Seen(-40).Type!=Works.ForwardBase,"The base was ordered where they fight");
            order=Review(left+110*Production.TicksPerSecond);
            Require(order.Type==Works.ForwardBase && order.Point!=site,"A crew was sent back to the site it had just given up");
            order=Review(left+125*Production.TicksPerSecond);
            Require(order.Type==Works.ForwardBase && order.Point==site,"The site right behind the stop was never used again");
            // It takes the excavator alone this long to drive there and build. Whoever has probably come that far by then
            // sends the base further back. A step further off, he does not.
            var plan=Blueprint.Of(Works.ForwardBase);
            float seconds=crew.Vehicle.DriveTime(field.Routes.Least(crew.Position,site,crew.Vehicle))+
                Skirmish.CrewSeconds(own,site,plan.Effort(0,null),plan.Staff,own.Excavator.Bucket,plan.Driver);
            now=left+400*Production.TicksPerSecond;
            var squad=new Sighting(502,now,"Contact",default,Vector2.left,Role.Line);
            float gap=0;
            while (Laws.ReportChance(squad,now+(int)(seconds*Production.TicksPerSecond),gap)<=.5f) gap+=1;
            foreach (int step in new[]{-5,5})
            {
                desk.Receive(new Sighting(502,now+=200,"Contact",site+(site-home).normalized*(Skirmish.ContestRadius+gap+step),
                    Vector2.left,Role.Line),now);
                order=Review(now);
                Require(order.Type==Works.ForwardBase && order.Point==site==step>0,
                    $"The base takes {seconds:F0} s to stand. With a squad {gap+step:F0} m short of it the crew was sent {Vector2.Distance(order.Point,site):F0} m from it");
            }

            now+=600*Production.TicksPerSecond;
            own.AddWork(job);
            var other=new Assignment { Type=Works.Clinic,Side=-1,Start=home };
            void Alone(float beyond,float done,bool contested,bool gives,string error)
            {
                job.Done=done;
                job.Contested=contested;
                Seen(beyond);
                Require(ai.Orders.Exists(d=>d.Kind==Directive.Cancel && d.Building==job.Ticket)==gives,error);
            }
            float hidden=Person.RifleRange+10, watched=Skirmish.ContestRadius+10;
            Alone(hidden,0,false,false,"A base was called off with its road clear");
            Alone(watched,0,false,true,"A base kept its stores for a crew that can't get there");
            Alone(watched,.5f,false,false,"Half a base was called off because its road is watched");
            Alone(hidden,.5f,true,true,"A base they fight over kept its stores with nobody there");
            own.AddWork(other);
            crew.ApplyOrder(new OrderDetails { Kind=Intent.Work,OrderedAt=now,Work=other.Ticket },home);
            Alone(watched,0,false,false,"A base was called off while its crew had other work to finish first");
        }

        static void LineRetries(Skirmish game,Vector2 at)
        {
            var force=game.Rival;
            int before=force.Works.Count;
            Vector2 a=at-Vector2.right*2, b=at+Vector2.right*2;
            var offset=Vector2.up*3.5f;
            // The original and first positive shift hit the bunker. The negative shift fits.
            force.Sites.Add(new Site { Type=Works.Bunker,Side=force.Side,Position=at+offset*1.5f });
            var wire=Direction.Line(Works.Wire,new(){a+offset,b+offset});
            int price=Skirmish.Price(wire.Type,Vector2.Distance(a,b));
            force.Supplies=price-1;
            Require(game.LayLine(force,wire).Shortage && force.Works.Count==before && force.Supplies==price-1,
                "A shifted line short of supplies was booked or charged");
            ++force.Supplies;
            Require(game.LayLine(force,wire).Success && force.Works.Count==before+1 && force.Supplies==0,
                "A funded line retry failed or charged for rejected shifts");
            var wall=force.Works[before];
            var trench=Direction.Line(Works.Trench,wire.Path);
            Require(game.LayLine(force,trench).Success,"A shifted trench failed on the cleared plot");
            var cut=force.Works[before+1];
            // The excavator digs from the end nearer to it, so either may come first.
            foreach (var line in new[]{ wall,cut })
                Require(line.Path.Count==2 && line.Path.Contains(a) && line.Path.Contains(b),$"The {line.Type} doesn't run between the ends of the cleared plot");
            Vector2[] fence=wall.Path.ToArray(), booked=cut.Path.ToArray();
            var outside=Direction.Line(Works.Trench,new(){Vector2.left*10,Vector2.left*4});
            Require(!game.LayLine(force,outside).Success && force.Works.Count==before+2 &&
                wire.Path[0]==a+offset && wall.Path.SequenceEqual(fence) && cut.Path.SequenceEqual(booked),
                "Failed retries changed the original order or a previously booked path");
        }

        static void PlanningHandover(Skirmish game)
        {
            var survey=game.Resident.PlanningMap;
            var at=survey.Yard;
            var far=survey.Opposite;
            bool view=survey.ClearView(at,1.6f,far,1.4f);
            game.Map.Routes.Block(at,2,Travel.Foot);
            uint state=game.Resident.DecisionState;
            game.Handover(1);
            var first=game.CompanyAI;
            first.Think(game.Headquarters,1,false);
            game.Reclaim(1);
            game.Handover(1);
            var next=game.CompanyAI;
            Require(first!=next && first.PlanningMap==survey && next.PlanningMap==survey && survey!=game.Map &&
                !game.Map.Routes.Free(at,Travel.Foot) && survey.Routes.Reachable(at,at,Travel.Foot) &&
                next.PlanningMap.ClearView(far,1.4f,at,1.6f)==view,"A handover copied live obstacles or lost the starting survey");
            Require(game.Resident.DecisionState==state && first.Orders!=next.Orders && next.Orders.Count==0 &&
                next.Orders!=game.Resident.Orders,"Handover carried orders or changed the other commander's decisions");
        }

        static void TownArrival(Vale vale,Battlefield field)
        {
            var town=TownChecks.Seen(field,2);
            field=Street(HouseAt(town.BlockCenter(2)+new Vector2(9,12)));
            var desk=new CommandPost();
            var team=Register(desk,field,Role.Line,vale.home,1);
            var house=field.Structures[2];
            Require(town.BlockAt(house.Door)==2 && town.BlockAt(house.Center)==2,"Cover must stay on the guard’s street");
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),field.Structures,towns:new[]{town});
            ai.Think(desk,1,false);
            var g=desk.Units[0];
            ReportMove(g,1,ai.Orders[0].Point);
            ReportAt(desk,team,town.BlockCenter(2),200);
            Station(desk,field,Role.Line,town.BlockCenter(0),201);
            desk.Units[1].Garrison=house.Id;
            var at=town.BlockCenter(2)+Vector2.right*6;
            desk.Receive(new Sighting(501,201,"Street",at,Vector2.left,Role.Line),201);
            ai.Think(desk,201,false);
            Require(ai.Orders.Exists(d=>d.Group==g.Id && d.Point==at),
                "A routine arrival was counted as a response to a new report");
            ReportMove(g,201,at);
            desk.Units[1].Safe=true;
            g.ReportedAt=501;
            ai.Think(desk,501,false);
            Require(ai.Orders.Count==0,"Interrupted a section still moving inside the flag");
            g.Reply=OrderReply.HeldUp;
            g.ReportedAt=521;
            ai.Think(desk,521,false);
            Require(g.EnRoute && ai.Orders.Count==1 && ai.Orders[0].Building==house.Id,
                $"Blocked guard at {g.Position} in block {town.BlockAt(g.Position)} missed cover {house.Door}, " +
                $"orders={ai.Orders.Count}, destination={g.Destination}, serial={g.Acknowledged}, held={g.Reply}");
        }

        static void DroneWatch(Vale vale,Battlefield field)
        {
            var towns=new[]{new Town(field,0),new Town(field,2),new Town(field,4)};
            var desk=new CommandPost();
            var owner=new Force(-1,vale.home,"Test",0) { Supplies=1000,Personnel=30 };
            var ai=field.Planner(owner,field.Structures,towns:towns);
            var point=towns[1].BlockCenter(0);
            for (int i=0;i<4;i++) Station(desk,field,Role.Line,point,1);
            Station(desk,field,Role.IFV,point,1);
            Station(desk,field,Role.AntiArmor,point,1);
            ai.Think(desk,1,false);
            bool BuysScout() => ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.Drone);
            ai.ReviewWithFreshReports(desk,101,true);
            Require(BuysScout(),"A column approaching unknown blocks did not bid for eyes");
            var crew=Station(desk,field,Role.Drone,point,201);
            var scout=desk.Units[crew.Id];
            scout.FlightState=DroneState.Scouting;
            ai.ReviewWithFreshReports(desk,201,true);
            Require(!BuysScout(),"A second drone was funded for the same approach");
            var gun=Station(desk,field,Role.Mortar,Vector2.MoveTowards(point,vale.home,200),201);
            var mortar=desk.Units[gun.Id];
            var mark=point+Vector2.right*20;
            mortar.OnMission=true;
            mortar.MissionTarget=mark;
            Require(ai.Adjustment(scout,point,201)==mark,"The observer left before the correction");
            mortar.OnMission=false;
            Require(!ai.Adjustment(scout,point,201).HasValue,"The observer stayed on a cancelled mission");
            var street=Vector2.MoveTowards(point,vale.home,100);
            var frame=new Sighting(501,201,scout.Call,street,default,Role.Line);
            desk.PendingDroneReports[frame.Key]=frame.At;
            Require(ai.SupportTarget(mortar.Stats,201,out _,out _,mortar.Position)==0,
                "A frame still on the radio started a mission");
            desk.PendingDroneReports.Remove(frame.Key);
            desk.Receive(frame,202);
            Require(ai.SupportTarget(mortar.Stats,202,out var aim,out bool smoke,mortar.Position)>0 &&
                aim==street && !smoke && ai.Adjustment(scout,point,202)==street,
                "The ready gun missed a delivered frame between reviews");
            foreach (var pilot in crew.People) pilot.Health=Condition.Dead;
            ReportAt(desk,crew,point,301);
            ai.ReviewWithFreshReports(desk,301,true);
            Require(BuysScout(),"The lost operators still counted as eyes");

            var game=CheckTerrain.Flat().Duel(seed:1);
            var at=new Vector2(210,210);
            var pilots=game.StageCheck(-1,Role.Drone,at+Vector2.right*200);
            var flight=game.Desk(-1).Units[pilots.Id];
            pilots.HoldFire=true;
            Require(game.Wait(()=>flight.Scouting,10),"Scout never lifted off");
            pilots.Drone.DroneTask=Patrol.Hover;
            pilots.Drone.DronePoint=pilots.Drone.PreviousDronePoint=pilots.Drone.PatrolCenter=at+Vector2.right*30;
            var guard=game.StageCheck(1,Role.Line,at);
            guard.HoldFire=true;
            game.AdvanceSeconds(3);
            Require(flight.Scouting && pilots.Drone.Defender==null && !game.WatchingDrone(guard),"Held rifles engaged a scout");
            var observed=new List<(Vector3 point,Faction equipment,float yaw,Vector2 lean)>();
            game.VisibleEnemyDrones(.5f,false,observed);
            Require(game.DronePose(flight,.5f,out var hoverPose) && observed.Count==1 && observed[0].point==hoverPose &&
                observed[0].lean!=default && pilots.DronePoint==pilots.Drone.PatrolCenter &&
                game.DronePose(flight,1,out var nextPose) && nextPose!=hoverPose &&
                (hoverPose.Ground()-pilots.DronePoint).magnitude<=Skirmish.ScoutDrone.HoverAccuracy,"Hover pose disagreed with its observer or moved the patrol");
            guard.HoldFire=false;
            Require(game.Wait(()=>pilots.Drone.Defender!=null,5) &&
                new Motion(pilots.Drone.Defender,1,game.Ticks,forView:true) is { Aiming:true,Firing:false,GunSlope:>0 },
                "The lookout waited for the first round before raising his rifle");
            Require(game.Wait(()=>pilots.Drone.UnderFireUntil>game.Ticks,5),"Idle rifles ignored a visible scout");
            Require(game.WatchingDrone(guard) && game.Shots.Any(s=>s.AirDefence && s.Seen && !s.DepartureOnly &&
                s.Impact.y>s.Muzzle.y && FieldEffects.TracerRound(s)),"Shooting at a scout left no activity or upward tracer");
            Require(guard.People.Any(p=>new Motion(p,1,game.Ticks,forView:true) is { Firing:true,Aiming:true,GunSlope:>0 }),
                "A rifle fired level at the overhead scout");
            Require(guard.People.Any(p=>new Motion(p,1,game.Ticks,forView:true) is { Aiming:false,StreetLook:{y:>0} }),
                "No idle listener looked up with the rifleman");
            Require(game.Wait(()=>flight.FlightState==DroneState.Refitting,120) && !game.DronePose(flight,1,out _),
                "A drone kept observing after it was shot down");
            var losses=game.Picture(1).DroneLosses;
            Require(game.Desk(1).Log.Count(item=>item.Kind==DeskUpdate.EnemyDroneDown && item.Unit==guard.Id)==1 &&
                game.Desk(pilots.Side).Log.Count(item=>item.Kind==DeskUpdate.DroneLost && item.Unit==pilots.Id)==1,
                "A scout loss should reach the guard and pilot once each");
            Require(losses.Count==1 && losses[0].seen && losses[0].tick==game.Ticks,"The visible scout vanished on the hit");
            var loss=losses[0];
            var ownLosses=game.Picture(pilots.Side).DroneLosses;
            Require(ownLosses.Count==1 && ownLosses[0].Equals(loss),"The two sides saw different falls for the same scout");
            var piece=FieldEffects.DropScout(game.Map,new LandingSurface(),loss.issue,loss.at,loss.speed);
            float hit=piece.Flight.Hit;
            Vector3 Tilt(float time,float side) => FieldEffects.FallingScout(Quaternion.identity,
                Vector3.right*(side*VehicleLibrary.DroneMotorDiagonal/2),piece.Flight,time,out _)*Vector3.up;
            Require(!game.WatchingDrone(guard) && Tilt(VehicleLibrary.DroneSpoolSeconds,1).x>0 &&
                Tilt(VehicleLibrary.DroneSpoolSeconds,-1).x<0 && Mathf.Abs(Vector3.Dot(Tilt(piece.Flight.Stop,1),piece.Flight.Normal))>.999f,
                "Loss did not tip towards the failed motor or settle on the ground");
            float fall=loss.at.y-piece.Flight.Contact.y;
            Require(hit>0 && Mathf.Abs(.5f*Shell.Gravity*hit*hit-loss.speed.y*hit-fall)<.0036f*fall && piece.At(0)==loss.at &&
                piece.At(hit/2).y>piece.At(hit).y && piece.At(piece.Flight.Stop)==piece.At(piece.Flight.Stop+3),
                $"The downed scout skipped its fall or moved after settling: hit {hit}, fall {fall}, up {loss.speed.y}, stop {piece.Flight.Stop}");
            guard.HoldFire=true;
            Require(game.Wait(()=>flight.Scouting,Skirmish.DroneRefit/Production.TicksPerSecond+10),
                "The operators never launched their replacement");
            Require(guard.Overhead.until<game.Ticks && losses.Count==1,"A replacement repeated the loss or held the old glance");

            var duel=CheckTerrain.Flat().Duel(Faction.Frontier,Faction.Union,seed:1);
            var (team,unit)=duel.Stage(1,Role.Drone,at);
            team.HoldFire=true;
            Require(duel.Wait(()=>unit.Scouting,10),"Scout failed to launch before the ambush");
            var hover=at+Vector2.right*170;
            team.Drone.DroneTask=Patrol.Hover;
            team.Drone.DronePoint=team.Drone.PreviousDronePoint=team.Drone.PatrolCenter=hover;
            team.Drone.PatrolAfter=duel.Ticks+Person.QuietTicks;
            // Screen the pilots, leaving the scout itself in full view.
            duel.Map.AddSmoke((team.Position+Vector2.right*20).World(0),duel.Ticks-80);
            var rifles=duel.StageCheck(-1,Role.Line,at+Vector2.right*200);
            rifles.HoldFire=true;
            duel.AdvanceSeconds(3);
            duel.EnableDuel();
            rifles.HoldFire=false;
            Require(duel.Wait(()=>team.Drone.UnderFireUntil>duel.Ticks,5),"The exposed scout drew no fire");
            Require(unit.Scouting && team.PatrolCenter!=hover,$"Warned scout stayed over the rifles ({unit.FlightState}, {unit.Order})");
            Require(duel.Wait(()=>team.Drone.Height(duel.Ticks)>VehicleLibrary.DroneHeight,1) &&
                team.Drone.BreakSide!=default,"The scout did not bank and climb away from the first miss");
            Require(duel.Wait(()=>team.Drone.Defender==null && !Array.Exists(rifles.People,p=>duel.CanWatchDrone(p,team)),5) &&
                unit.Scouting && team.Drone.UnderFireUntil>duel.Ticks,"The scout failed to leave gun reach while still observing");
            float altitude=team.Drone.Height(duel.Ticks);
            Require(altitude>VehicleLibrary.DroneHeight && altitude-VehicleLibrary.DroneHeight<team.Drone.BreakSide.magnitude,
                "The scout should break farther sideways than it climbs");
            Require(duel.SetPatrol(unit,team.DronePoint,true)==null &&
                duel.PatrolPoint(team)==team.DronePoint && team.Drone.Height(duel.Ticks)==altitude,
                "Hover during a climb shifted the aircraft or dropped it to cruise height");
        }

        static void Patrols(Vale vale,Battlefield field)
        {
            // Two opening squads. One stays with the yard, the other can check the road, never storm a base alone.
            var yard=vale.home;
            foreach (bool near in new[]{true,false})
            {
                var reports=new CommandPost();
                var planner=field.Planner(new Force(-1,yard,"Test",0) { Supplies=0 });
                for (int i=0;i<2;i++) Register(reports,field,Role.Line,yard,1);
                reports.BaseReport(0,near ? yard+Vector2.right*100 : field.Opposite,true,1,main:true);
                planner.Think(reports,1,false);
                Require(near ? planner.Operations.Count==0 :
                    planner.Operations.Count==1 && planner.attack.Kind==Approach.Stop && planner.Operations[0].Groups==1,
                    "A lone patrol waited for a second squad on a clear road, or went into a base");
                if (near) continue;

                var scout=reports.Units.Find(g=>planner.Committed(g.Id));
                scout.Position=planner.Operations[0].Objective;
                foreach (int tick in new[]{201,401,601})
                {
                    planner.ReviewWithFreshReports(reports,tick,planEconomy:true);
                    if (tick<601) Require(planner.Secured==0,"The patrol skipped its rest");
                }
                Require(planner.Secured==1 && planner.Operations.Count==2,
                    "A rested patrol waited for a post the army could not afford");
            }

            var home=new Town(field,0);
            var middle=new Town(field,2);
            var far=new Town(field,4);
            for (int i=0;i<=Town.Seconds;i++) { home.Advance(false,true); middle.Advance(true,false); far.Advance(true,false); }
            var post=home.BlockCenter(0);
            // With a majority available the opening patrol rule would leave both squads in the town plan.
            int lost=1+Group.FireQuietTicks;
            var clue=middle.BlockCenter(0);
            var engine=new Section(99,1,Role.Tank,"Engine",clue,1,field,3001);
            foreach (string watch in new[]{"absent","overhead","walking","elsewhere"})
            {
                bool drone=watch=="overhead";
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,yard,"Test",0),field.Structures,towns:new[]{home,middle,far});
                Station(desk,field,Role.Line,yard,lost);
                Station(desk,field,Role.Line,yard,lost);
                Station(desk,field,Role.Line,yard,lost);
                desk.Units[0].ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=1 },post);
                desk.Units[0].EnRoute=true;
                desk.Units[1].ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=lost },post);
                ++desk.Units[1].Issued;
                desk.Units[0].LastFireReport=1;
                desk.Receive(new Sighting(501,1,"Watch",clue,default,Role.Line),lost);
                Station(desk,field,Role.IFV,yard,lost);
                if (watch!="absent")
                {
                    Station(desk,field,Role.Drone,watch=="walking" ? yard : clue,lost);
                    var crew=desk.Units[^1];
                    if (watch=="walking")
                    {
                        crew.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=1 },clue);
                        crew.EnRoute=true;
                    }
                    else
                    {
                        crew.FlightState=DroneState.Scouting;
                        crew.ScoutPoint=drone ? clue : Vector2.MoveTowards(clue,yard,VehicleLibrary.DroneLink);
                    }
                    if (drone) desk.Receive(new Sighting(engine.Leader,lost,"Listener",clue),lost);
                }
                ai.Think(desk,lost,false);
                bool Patrol(Direction d) => d.Reason=="Scout block";
                Require(ai.Orders.Exists(d=>d.Reason=="Cover patrol" && d.Group==3)!=drone,
                    "The spare IFV failed to escort the patrol, or went despite the linked scout");
                Require(drone ? !ai.Orders.Exists(Patrol) && ai.ScoutOrbit(clue,null)==clue :
                    ai.Orders.FindAll(Patrol).Count==1,"Lost sight without sending one patrol or using the linked drone");
                if (!drone)
                {
                    var order=ai.Orders.Find(Patrol);
                    Require(order.Group==2,"The search diverted a marching squad or one awaiting an order");
                    if (watch!="absent") continue;
                    var nearby=Vector2.MoveTowards(yard,post,VehicleLibrary.DroneOrbit);
                    var street=new Sighting(502,lost,"Patrol",nearby,default,Role.Line);
                    Require(Vector2.Distance(yard,clue)>ai.ScoutReach && ai.ScoutOrbit(yard,street)==nearby,
                        "The drone left a reported street for a flag beyond its camera");
                    var scout=desk.Units[order.Group];
                    scout.ApplyOrder(new OrderDetails { Kind=order.Building>=0 ? Intent.Garrison : Intent.Move,
                        OrderedAt=lost,Building=order.Building,Task=order.Reason },order.Point);
                    scout.Acknowledged=++scout.Issued;
                    scout.EnRoute=true;
                    int flash=lost+CommandPost.Expiry;
                    scout.Position=Vector2.Lerp(yard,order.Point,.5f);
                    desk.Receive(new Sighting(502,flash,"Other flank",far.Center,default,Role.Line),flash);
                    ai.ReviewWithFreshReports(desk,flash,false);
                    bool Recalled(Direction d) => d.Group==scout.Id && d.Kind is Directive.Move or Directive.Garrison;
                    Require(!ai.Orders.Exists(Recalled),"A distant glimpse turned the lookout around mid-march");
                    scout.Position=order.Point;
                    scout.Garrison=order.Building;
                    scout.EnRoute=false;
                    ai.ReviewWithFreshReports(desk,flash+1,false);
                    Require(!ai.Orders.Exists(Recalled),"Arrival at the lookout counted as a completed observation");
                    ai.ReviewWithFreshReports(desk,flash+2,false);
                    Require(ai.Orders.Exists(Recalled),"The patrol stayed reserved after reporting from the lookout");
                    continue;
                }
                Station(desk,field,Role.Line,yard,lost+1);
                desk.Receive(new Sighting(501,lost+1,"Watch",clue,default,Role.Line),lost+1);
                ai.ReviewWithFreshReports(desk,lost+1,false);
                Require(!ai.Orders.Exists(Patrol) && ai.ScoutOrbit(clue,null)!=clue,
                    "A fresh sighting failed to release the search");
            }

            int stale=MarkerExpiry(new Sighting(501,1,"Watch",post,default,Role.Line));
            foreach (var (tick,threatened) in new[]{(1,false),(stale,true),(stale,false)})
            {
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,yard,"Test",0),field.Structures,towns:new[]{home,middle,far});
                Station(desk,field,Role.Sniper,post,tick);
                foreach (var town in new[]{middle,far})
                {
                    var memory=town.Known(-1);
                    for (int b=0;b<Town.BlockCount;b++) memory.See(b,town.Block(b),null,1);
                    memory.Hear(null);
                }
                if (threatened) desk.Receive(new Sighting(501,tick,"Approach",post+Vector2.up*10,Vector2.left,Role.Line),tick);
                ai.Think(desk,tick,false);
                var patrols=ai.Orders.FindAll(d=>d.Kind==Directive.Garrison && !home.Contains(d.Point));
                Require(patrols.Count==(tick==stale && !threatened ? 1 : 0),"Patrol ignored report age or abandoned a threatened post");
                if (patrols.Count==0) continue;
                var order=patrols[0];
                var house=field.Structures[order.Building];
                bool sees=false;
                foreach (var town in new[]{middle,far})
                for (int b=0;b<Town.BlockCount;b++)
                for (int w=0;w<house.Holders.Length;w++)
                    if (!town.Contains(house.Door) && Look.InReach((house.Post(w)-town.BlockCenter(b)).sqrMagnitude,
                        desk.Units[order.Group].Stats.DirectRange) && Look.Through(field,house,w,town.BlockCenter(b),
                        Skirmish.ObservationHeight,planning:Commander.Planning)) sees=true;
                Require(sees,"Patrol cannot see a block from cover within weapon range");

                var scout=desk.Units[order.Group];
                scout.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=tick,Building=house.Id },order.Point);
                scout.Acknowledged=++scout.Issued;
                scout.EnRoute=true;
                Station(desk,field,Role.Sniper,post,tick+1);
                ai.Think(desk,tick+1,false);
                Require(!ai.Orders.Exists(d=>d.Kind==Directive.Garrison && !home.Contains(d.Point)),
                    "A second patrol followed the first before it reached its lookout");
            }
        }

        static void TownReports(Battlefield field)
        {
            var near=new Town(field,2);
            var far=new Town(field,4);
            for (int i=0;i<=Town.Seconds;i++) near.Advance(false,true);
            var desk=new CommandPost();
            // The far flag is this side's own town. It has no reason to leave it open.
            var ai=field.Planner(new Force(-1,field.Opposite,"Test",0),towns:new[]{near,far});
            var post=near.BlockCenter(0);
            var guard=Station(desk,field,Role.Line,post,1);
            desk.Units[0].Garrison=0;
            var report=near.Center+new Vector2(12,38);
            desk.Receive(new Sighting(502,1,"Test",near.Center-new Vector2(12,38),Vector2.left,Role.Line),1);
            desk.Receive(new Sighting(501,1,"Test",report,Vector2.left,Role.Line),1);
            ai.Think(desk,1,false);
            Require(ai.Orders.Count==0,"A lone guard chased a contact off the flag");
            var team=Station(desk,field,Role.Line,post,21);
            ai.Think(desk,21,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==1 && near.Contains(ai.Orders[0].Point) &&
                ai.Orders[0].Point.y>near.Center.y,"Spare section failed to check the reported approach");
            var spare=desk.Units[1];
            ReportMove(spare,21,ai.Orders[0].Point);
            ReportAt(desk,guard,post,221);
            desk.Units[0].Garrison=0;
            ai.Think(desk,221,false);
            Require(ai.Orders.Count==0,"Interrupted the section already checking the approach");
            var reserve=Station(desk,field,Role.Line,post,231);
            var relief=desk.Units[2];
            ai.Think(desk,231,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==relief.Id && far.Contains(ai.Orders[0].Point),
                "A fresh arrival displaced the section already investigating the report");
            relief.Busy=true;
            spare.EnRoute=false;
            spare.ApplyOrder(spare.Details,spare.Position);
            spare.Reply=OrderReply.Unreachable;
            var partner=Station(desk,field,Role.Line,near.BlockCenter(1),241);
            desk.Units[partner.Id].Garrison=1;
            // The partner holds the second quarter now. The spare gives the blocked spot up for the open flag.
            const int clear=241;
            ai.Think(desk,clear,false);
            Require(!ai.Orders.Exists(d=>near.Contains(d.Point)),"Reissued a blocked approach to the same report");
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==1 && far.Contains(ai.Orders[0].Point),
                "An old contact kept the spare from an open flag");

            // The leader can still reach a block on a short route.
            var destination=ai.Orders[0].Point;
            var start=Vector2.MoveTowards(far.Center,near.Center,Town.SearchRadius+10);
            foreach (var member in team.People)
            {
                member.Position=start;
                team.LocalReports[member.Slot]=new PersonReport(member,clear+200);
            }
            team.LastOrder=team.LastReceived=++spare.Issued;
            team.Accepted=new OrderDetails { Kind=Intent.Move,OrderedAt=clear };
            team.Destination=destination;
            team.Respond("Stopping short",OrderReply.Short);
            team.Leader.Duty=Duty.Moving;
            desk.ReportNow(clear+200,team);
            ai.Think(desk,clear+200,false);
            Require(ai.Orders.Count==0,"A route ending short was abandoned while still moving");
            team.Leader.Duty=Duty.Waiting;
            team.People[1].Duty=Duty.Moving;
            team.LocalReports[1]=new PersonReport(team.People[1],clear+220);
            desk.ReportNow(clear+220,team);
            relief.Busy=false;
            ReportAt(desk,reserve,start,clear+220);
            ai.Think(desk,clear+220,false);
            Require(spare.EnRoute && !ai.Orders.Exists(d=>d.Group==1 && d.Point==destination) &&
                ai.Orders.Exists(d=>d.Group==2 && far.Contains(d.Point)),"Failed trip kept the open block reserved");

            // The replacement stalls too. A pending hold order
            // at the flag cannot stand in for an incoming section.
            ++spare.Issued;
            spare.ApplyOrder(new OrderDetails { Kind=Intent.Hold,OrderedAt=clear+240 },far.Center);
            var held=ai.Orders.Find(d=>d.Group==relief.Id).Point;
            ReportMove(relief,clear+220,held,OrderReply.HeldUp);
            relief.ReportedAt=clear+420;
            ai.Think(desk,clear+420,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==relief.Id && far.Contains(ai.Orders[0].Point) &&
                ai.Orders[0].Point!=held && far.BlockAt(ai.Orders[0].Point)==far.BlockAt(held),"A stalled trip or a pending hold reserved an empty flag");
            ReportMove(relief,clear+420,relief.Position,OrderReply.Unreachable);
            ai.Think(desk,clear+620,false);
            Require(!ai.Orders.Exists(d=>far.Contains(d.Point)),"Repeated a blocked circuit of the flag");
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==relief.Id && near.Contains(ai.Orders[0].Point),
                "An expired guard report or a second blocked entry froze the remaining section");
        }

        // How long he is held up on the way is the luck of that battle. That he answers the intruder, sends his squads on and
        // takes a further stop after both holds in every battle, and he reaches the yard in most of them.
        static void SilentAdvance(Vale vale) => InterruptedExpansion(vale,false);
        static void DefendedAdvance(Vale vale) => InterruptedExpansion(vale,true);
        static void InterruptedExpansion(Vale vale,bool defended)
        {
            // Two in three starts of a silent yard get there in time, seven in ten of a defended one (32 played). Five of those
            // would miss the half by luck once in six rounds, fifteen once in twenty. Played until the half is certain.
            // A farm plays each start in a process of its own, where the others have no story.
            int starts=defended ? 15 : 7, arrived=0, missed=0;
            string yard=defended ? "a defended yard" : "a silent yard", advances="";
            for (int seed=0;seed<starts && (!defended || 2*arrived<starts && 2*missed<starts);seed++)
            {
                var (reached,summary)=Advance(vale,defended,seed);
                if (reached) ++arrived;
                else if (summary!=null) ++missed;
                advances+=$"\n  start {seed}: {summary}";
            }
            Require(2*arrived>starts,$"Interrupted advance: reached {yard} in only {arrived} of {arrived+missed} starts{advances}");
            Debug.Log($"Interrupted advance reached {yard} in {arrived} of {arrived+missed} starts{advances}");
        }

        static (bool reached,string summary) Advance(Vale vale,bool defended,int seed) =>
            Expansion(vale,defended || seed%2==0 ? 3 : 8,seed,defended);
        static (bool reached,string summary) Expansion(Vale vale,int warmup,int seed,bool defended)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),seed);
            var alder=game.Company.Yard;
            float yard=Skirmish.BaseReach(game.Company.Sites[0]);
            // The third truck brings a tank after the opening teams get their orders.
            var defenders=game.Teams(1);
            int briefed=0;
            void HoldFire()
            {
                if (defended) return;
                while (briefed<defenders.Count) defenders[briefed++].HoldFire=true;
            }
            int incoming=0,outgoing=0,friendlyHits=0;
            Shot lastFriendly=default;
            var thorn=game.Rival.Yard;
            // A local interruption must not stall the rest of the match.
            HoldFire();
            game.AdvanceTicks(270*20+warmup,HoldFire);
            var at=thorn+(alder-thorn).normalized*40;
            if (game.Map.Routes.Nearest(at,Travel.Foot,out var open,10)) at=open;
            var intruder=game.StageCheck(1,Role.Medic,at);
            int? stopsAtResponse=null,stopsAtOrder=null;
            bool MovedOn() => game.Resident.Secured>stopsAtOrder && game.Resident.Secured>stopsAtResponse;
            bool Resumed() => game.Resident.Secured==3 && MovedOn();
            float closest=float.PositiveInfinity;
            int shotAt=-Group.FireQuietTicks, answered=-Group.FireQuietTicks;
            // The ride out took the first stop, and he may stand in the town halfway already. The others have the time the buyer
            // reckons with for a march from there to the enemy's yard, whether a squad goes alone or a pair keeps together. Then he attacks as soon as three squads can have come up, and may
            // go the long way round.
            Require(game.Resident.Secured is 1 or 2,$"{game.Resident.Secured} stops before the interruption");
            // In some starts his first attack opens a few seconds later. Until then he stands where the ride left him.
            var from=game.Resident.Operations.Count>0 ? game.Resident.Operations[0].Objective : game.Resident.Gathering;
            int advance=game.Ticks+(int)(Commander.AdvanceTicks*Vector2.Distance(from,alder)/250);
            int limit=advance+300*Production.TicksPerSecond;
            while (game.Ticks<limit && game.Winner==0)
            {
                game.Tick();
                // The guards have answered once one of the intruders is down. The others keep to cover and can hold out for long,
                // while the column advances. A further stop must follow both.
                if (!Array.TrueForAll(intruder.People,p=>p.Mobile)) stopsAtResponse??=game.Resident.Secured;
                if (stopsAtOrder==null && game.LastCommandTick==game.Ticks)
                    foreach (var order in game.Resident.Orders)
                        if (order.Group>=0 && order.Purpose==MovePurpose.Attack &&
                            (order.Point-alder).sqrMagnitude<(game.ResidentDesk.Units[order.Group].Position-alder).sqrMagnitude)
                            stopsAtOrder=game.Resident.Secured;
                if (game.Resident.Operations.Count==0) continue;
                var fight=game.Resident.Operations[^1];
                if (defended && fight.End<0)
                    foreach (var shot in game.AllShots)
                    {
                        if (shot.Tick!=game.Ticks) continue;
                        if (shot.Side==1 && (shot.Muzzle.Ground()-fight.Objective).sqrMagnitude<Person.RifleRange*Person.RifleRange) shotAt=game.Ticks;
                        if (shot.Side==-1 && (shot.Impact.Ground()-fight.Objective).sqrMagnitude<Person.RifleRange*Person.RifleRange) answered=game.Ticks;
                    }
                if (game.Resident.Secured==3)
                    foreach (var shot in game.AllShots)
                    {
                        // A silent yard can still cost the attackers a squad. Count
                        // moving projectiles at impact, after any change of target.
                        if (shot.Side==-1 && shot.StruckSide==shot.Side && shot.Hit && shot.Strike==Strike.Person &&
                            (shot.Travelling ? shot.LandingTick : shot.Tick)==game.Ticks)
                        {
                            ++friendlyHits;
                            lastFriendly=shot;
                        }
                        if (shot.Tick!=game.Ticks) continue;
                        if (shot.Side==1 && (shot.Muzzle.Ground()-alder).sqrMagnitude<=yard*yard)
                        {
                            Require(defended,$"The silent yard fired a {shot.Weapon}");
                            if (shot.Weapon==Weapon.Rifle) ++outgoing;
                        }
                        if (shot.Side==-1 && shot.Weapon==Weapon.Rifle && (shot.Impact.Ground()-alder).sqrMagnitude<=yard*yard) ++incoming;
                    }
                if ((advance-game.Ticks)%Production.TicksPerSecond!=0) continue;
                foreach (var team in game.Teams(-1))
                    if (team.Role==Role.Line && !team.Safe && team.Leader.Mobile)
                        closest=Mathf.Min(closest,Vector2.Distance(team.Position,alder));
                // Whoever stands in the yard has arrived once nobody is left there to fire at him.
                bool manned=defended && game.Teams(1).Exists(t=>t.Stats.Human && !t.Safe && t.Leader.Mobile &&
                    (t.Position-alder).sqrMagnitude<=yard*yard);
                bool reached=closest<48 && !manned || defended && closest<=Person.RifleRange && incoming>0 && outgoing>0;
                var last=game.Resident.Operations[^1];
                // The march time is for a road nobody holds. The clock rests only while both sides are shooting around the place
                // he fights for on the way. Whoever just stands there runs out of time.
                if (last.Objective!=alder && game.Ticks-Mathf.Min(shotAt,answered)<Group.FireQuietTicks)
                {
                    advance+=Production.TicksPerSecond;
                    limit+=Production.TicksPerSecond;
                }
                if (game.Ticks==advance && !Resumed())
                {
                    string late=$"Advance incomplete by {game.Seconds:F0}s, nearest Line {closest:F1} m, stops at response {stopsAtResponse}, at advance {stopsAtOrder}, secured {game.Resident.Secured}, last {last.Kind} at {last.Objective} failed {last.Failed} from {last.Start*Skirmish.Step:F0}s";
                    Require(MovedOn(),late);
                    return (false,late);
                }
                // An attack that stops getting closer is called off. Until then it may take its time.
                if (last.Objective==alder && last.End<0) limit=game.Ticks+Production.TicksPerSecond;
                if (!reached) continue;
                Require(Resumed(),"Skipped local response, forward order or checkpoint progression");
                return (true,$"Expansion offset {warmup} defended {defended}, nearest Line {closest:F1} m at {game.Seconds:F0}s, yard rifle shots in/out {incoming}/{outgoing}");
            }
            // Any squad may storm the yard, not only riflemen. Once it has fallen, he has arrived.
            if (game.Winner==-1)
            {
                Require(Resumed(),"Took the yard without a local response, a forward order or a stop on the way");
                return (true,$"Expansion offset {warmup} defended {defended}, took the yard at {game.Seconds:F0}s");
            }
            string trace="";
            if (friendlyHits>0)
                trace+=$" [{friendlyHits} direct hits on friendly infantry, last {lastFriendly.Weapon} from {lastFriendly.Muzzle} to {lastFriendly.Impact} fired at {lastFriendly.Tick}]";
            foreach (var op in game.Resident.Operations)
                trace+=$" [{op.Start*Skirmish.Step:F0}–{op.End*Skirmish.Step:F0}s {op.Kind} at {op.Objective} roster strength {op.Committed} to {op.Left} {(op.Failed ? "failed" : "")}]";
            foreach (var g in game.ResidentDesk.Units)
                if (g.Ready && g.Stats.Human) trace+=$" [{g.Id} {g.Role} {g.Position} to {g.Destination} {g.Activity}]";
            string stalled=$"Expansion stalled after distraction (offset {warmup}, defended {defended}, shots {incoming}/{outgoing}): {game.Resident.Secured} stops, "+
                $"nearest Line {closest:F1} m at {game.Seconds:F0}s, stops at response {stopsAtResponse}, at advance {stopsAtOrder}, resumed {Resumed()}.{trace}";
            Require(MovedOn(),stalled);
            return (false,stalled);
        }

        static void PlotClearance(Vale vale,Vector2 at)
        {
            Sighting Report(int tick) => new(-1,tick,"Scout",at+Vector2.right*7,Vector2.left,Role.Line);
            var game=new Skirmish(vale);
            int expiry=MarkerExpiry(Report(0));
            while (game.Ticks<expiry) game.Tick();
            var force=game.Company;
            force.Supplies=Skirmish.Price(Works.Bunker);
            // Only the padded corners of these two bunkers touch.
            var site=new Site { Type=Works.Bunker,Position=at+new Vector2(4.7f,4.7f),Yaw=90,Name="East" };
            var planned=new Assignment { Type=site.Type,Start=site.Position,Yaw=site.Yaw };
            force.Sites.Add(site);
            force.Works.Add(planned);
            var reports=game.Headquarters.Contacts;
            reports[-1]=Report(0);
            reports[-2]=new Sighting(-2,game.Ticks,"Scout",at+Vector2.up*3,Vector2.down,Role.Line);
            string Risk() => game.Danger(force,at);
            string Check() => game.Placement(force,Works.Bunker,at,0);
            Require(Check()=="Blocked by East" && Risk()=="Enemy reported 3 m away" && game.NearestThreat(force,at,150,out var threat) && threat==reports[-2].Position,
                "The footprint hid a threat or the gun turned toward the first report");
            reports.Remove(-2);
            Require(Check()=="Blocked by East","A stale report masked the footprint blocker");
            reports[-1]=Report(1);
            Require(Risk()=="Enemy reported 7 m away","The contact expired a tick early");
            reports[-1]=Report(0);
            Require(Risk()==null,"The expired contact still counted as a danger");
            reports.Remove(-1);
            Require(Check()=="Blocked by East","Missed an existing rotated corner or named the planned work first");
            site.Lost=true;
            Require(Check()=="Blocked by East","Built into a captured site that still stands");
            force.Sites.Remove(site);
            Require(Check()=="Blocked by planned bunker","Missed a planned corner after the site was gone");
            force.Works.Remove(planned);
        }

        static void Engineering(Vale vale,Battlefield field)
        {
            var game=new Skirmish(vale,CheckStage.InTheYard());
            var line=game.Groups[0];
            var spot=game.FindSite(game.Company,Works.Bunker,line.Position,0,10);
            Require(spot.HasValue,"Missing defence plot");
            var at=spot.Value;
            game.Company.Supplies=Skirmish.Price(Works.Bunker);
            PlotClearance(vale,at);
            Require(game.Commission(Works.Bunker,at,at)==null && !line.Pending,
                "Construction commandeered a squad");
            var work=game.Company.Works[0];
            game.Tick();
            Require(work.Done==0 && line.Issued==0 && game.Sections(1)[line.Id].Work==null &&
                game.Groups[3].Issued>0,"construction failed to wait for its excavator");
            for (int i=0;i<60*20 && work.Done==0;i++) game.Tick();
            Require(work.Done>0 && work.Excavating && work.Helpers==0,"unassisted excavator did not start");

            const int tick=13*60*20;
            var own=new Force(-1,vale.home,"Test",0){ Personnel=30 };
            own.Supplies=own.UnitCost(Role.Tank);
            own.Works.Add(new Assignment { Side=-1,Type=Works.Bunker,Start=at });
            own.Works.Add(new Assignment { Side=-1,Type=Works.Outpost,Start=at+Vector2.up*12 });
            var desk=new CommandPost();
            foreach (var role in new[]{Role.Line,Role.Line,Role.Guard,Role.Medic,own.LightTransport})
                Register(desk,field,role,vale.home,tick);
            own.Count=desk.Units.Count;
            var ai=field.Planner(own);
            ai.Think(desk,tick,false);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit),"Urgent reports spent the engineering budget");
            ai.Think(desk,tick);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Recruit) &&
                !ai.Orders.Exists(d=>d.Kind==Directive.Recruit && Profile.Retired(d.Role)),
                "The construction backlog displaced normal recruitment");

            // A staffed and motorised company still needs scouts and engineers, and first of all a mortar crew for the
            // attack on the headquarters.
            foreach (var type in new[]{Works.Bunkhouse,Works.ForwardBase})
                own.Sites.Add(new Site { Side=-1,Type=type,Position=vale.home+Vector2.up*30 });
            Reinforce(desk,field,own,tick,Role.Line,Role.Line,Role.Guard,Role.AntiArmor,Role.Hauler,Role.IFV,Role.Tank);
            own.Inbound.Fleet=3;
            ai.Think(desk,tick);
            foreach (var role in new[]{Role.Mortar,Role.Scout,Role.Engineer})
            {
                Require(ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role),"Missing support purchase: "+role);
                var team=Register(desk,field,role,vale.home+Vector2.up*60,tick);
                own.Count=desk.Units.Count;
                ai.Think(desk,tick);
                Require(ai.Orders.Exists(d=>d.Kind==Directive.Move && d.Group==team.Id),
                    "New specialist received no assignment: "+role);
            }
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role is Role.Mortar or Role.Scout or Role.Engineer),
                "Bought a deployed specialist twice");
        }

        static void HelicopterOrders(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var front=vale.Size.Center;
            var own=new Force(-1,home,"Test",0,Faction.Union) { Personnel=DeliverySchedule.YardBeds };
            own.Inbound.Fleet=8;
            own.Sites.Add(new Site { Side=-1, Type=Works.ForwardBase, Position=front });
            var desk=new CommandPost();
            Reinforce(desk,field,own,1,Role.Line,Role.Line,Role.Line,Role.Line,Role.Guard,Role.Guard,Role.AntiArmor,
                Role.Mole,Role.Engineer,Role.Scout,Role.IFV,Role.Tank,Role.AFV);
            var ai=field.Planner(own);
            own.Supplies=Blueprint.Of(Works.Helipad).Cost;
            ai.Think(desk,1);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Build && d.Type==Works.Helipad),"Diverted ground supplies to an unrequested pad");
            var pad=new Site { Side=-1, Type=Works.Helipad, Position=home+Vector2.right*50, Capture=1 };
            own.Sites.Add(pad);
            own.Supplies=own.UnitCost(Role.Apache);
            bool OrdersFlight(int tick)
            {
                ai.Think(desk,tick);
                return ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.Apache);
            }
            Require(!OrdersFlight(2),"Contested pad accepted an aircraft");
            pad.Capture=0;
            Require(!OrdersFlight(3),"Spent ground reinforcements on an aircraft at a captured pad");
            var flight=Station(desk,field,Role.Apache,pad.Position,4);
            Require(!OrdersFlight(5) && !ai.Orders.Exists(d=>d.Group==flight.Id),"Duplicated a ready flight or sent it out blind");
            var lift=Station(desk,field,Role.BlackHawk,home,5);
            desk.Receive(new Sighting(5001,6,"Scout",front,Vector2.left,Role.Guard),6);
            ai.Think(desk,6,false);
            Require(!ai.Orders.Exists(d=>d.Group==lift.Id && d.Kind==Directive.Move),"Unarmed transport sent to attack");
            var post=ai.Orders.Find(d=>d.Group==flight.Id);
            Require(post.Kind==Directive.Move && post.Group==flight.Id && post.Point!=front &&
                Vector2.Distance(post.Point,front)<=flight.Vehicle.Gun.Range,"Apache failed to cover the report from gun range");
            flight.Leader.Ammo=0;
            ReportAt(desk,flight,post.Point,106);
            ai.Think(desk,106,false);
            Require(ai.Orders.Exists(d=>d.Group==flight.Id && d.Point==pad.Position),"Depleted flight did not return to the pad");

            // The same report warrants a pad as soon as the site is paid for. The stores for its aircraft come in while it is built.
            var plan=Blueprint.Of(Works.Helipad);
            var budget=new Force(-1,home,"Test",0,Faction.Union) { Personnel=DeliverySchedule.YardBeds };
            budget.Inbound.Fleet=8;
            budget.Sites.Add(new Site { Side=-1, Type=Works.ForwardBase, Position=front });
            var rollCall=new CommandPost();
            Reinforce(rollCall,field,budget,1,Role.Line,Role.Line,Role.Line,Role.Guard,Role.Guard,Role.AntiArmor,
                Role.Mole,Role.IFV,Role.Tank,Role.Tank,Role.AFV,Role.Mortar);
            rollCall.Receive(new Sighting(5020,1,"Armour",front,Vector2.left,Role.Tank),1);
            var buyer=field.Planner(budget);
            bool BuildsPad(int tick)
            {
                buyer.Think(rollCall,tick);
                return buyer.Orders.Exists(d=>d.Kind==Directive.Build && d.Type==Works.Helipad);
            }
            budget.Supplies=plan.Cost-1;
            Require(!BuildsPad(1),"Started a pad without its stores");
            ++budget.Supplies;
            budget.Personnel=plan.Staff-1;
            Require(!BuildsPad(2),"Started a pad without its crew");
            ++budget.Personnel;
            Require(BuildsPad(3) && !buyer.Orders.Exists(d=>d.Kind==Directive.Recruit),"Missing funded pad, or spent its stores on something else");
            budget.Supplies-=plan.Cost;
            budget.Personnel-=plan.Staff;
            budget.Works.Add(new Assignment { Side=-1,Type=Works.Helipad,Start=pad.Position });
            rollCall.Receive(new Sighting(5021,4,"Armour",front+Vector2.up*30,Vector2.left,Role.Tank),4);
            rollCall.Receive(new Sighting(5022,4,"Armour",front-Vector2.up*30,Vector2.left,Role.Tank),4);
            Require(!BuildsPad(4) && !buyer.Orders.Exists(d=>d.Kind is Directive.Recruit or Directive.ExpandFleet or Directive.CallAir),
                "Spent the flight budget while building its pad");
            budget.Supplies=3287;
            budget.Personnel=DeliverySchedule.YardBeds;
            Require(!BuildsPad(4) && buyer.Orders.Exists(d=>d.Kind==Directive.Recruit && !d.Stats.Helicopter),
                "An unfinished pad froze the other queues despite surplus stores and people");
            budget.Supplies=budget.UnitCost(Role.Apache);
            budget.Works.Clear();
            budget.Sites.Add(new Site { Side=-1,Type=Works.Helipad,Position=pad.Position });
            Require(!BuildsPad(5) && buyer.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.Apache),
                "Completed pad did not field its funded aircraft: "+string.Join(", ",buyer.Orders.ConvertAll(d=>$"{d.Kind} {d.Role} {d.Type}")));

            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                var force=new Force(-1,home,"Test",0,faction) { Personnel=DeliverySchedule.YardBeds };
                force.Inbound.Fleet=8;
                var reports=new CommandPost();
                Reinforce(reports,field,force,1,Role.Line,Role.Line,Role.Line,Role.Guard,Role.AntiArmor);
                force.Supplies=force.RecruitOffer(Role.IFV).cost;
                var defender=field.Planner(force);
                reports.Receive(new Sighting(5002,1,"Scout",front,Vector2.left,Profile.Roster[(int)Role.Apache],flightHeight:Laws.LowHeight),1);
                defender.Think(reports,1);
                // Whichever answer is worth more for its price, it has to be one that can hit something in the air.
                bool recruits=false, reaches=true;
                foreach (var d in defender.Orders)
                {
                    if (d.Kind!=Directive.Recruit) continue;
                    recruits=true;
                    reaches&=d.Role is Role.IFV or Role.AirDefense;
                }
                Require(recruits && reaches && !defender.picture.ArmourCovers(front) && !defender.StillReported(front,1),
                    faction+" failed to distinguish a helicopter from a ground target");
                var gun=Station(reports,field,Role.IFV,home,2);
                bool Intercepts(int tick)
                {
                    defender.Think(reports,tick,false);
                    return defender.Orders.Exists(d=>d.Group==gun.Id && Vector2.Distance(d.Point,front)<=gun.Vehicle.Gun.Range);
                }
                Require(Intercepts(2) && !Intercepts(202),faction+" missed the aircraft or pursued an expired track");
                bool BuysLauncher(int tick)
                {
                    defender.Think(reports,tick);
                    return defender.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.AirDefense);
                }
                Station(reports,field,Role.Tank,home,203);
                force.Count=reports.Units.Count;
                force.Supplies=force.UnitCost(Role.AirDefense);
                reports.Receive(new Sighting(5002,203,"Scout",front,Vector2.left,Role.Apache),203);
                Require(!BuysLauncher(203),faction+" bought air defence for a grounded aircraft");
                reports.Receive(new Sighting(5003,204,"Scout",front,Vector2.left,
                    Profile.Roster[(int)Role.BlackHawk],flightHeight:Laws.LowHeight),204);
                Require(BuysLauncher(204),faction+" failed to bid for air defence after a flight report");
                var pair=Station(reports,field,Role.AirDefense,home,205);
                bool Covers(int tick)
                {
                    defender.Think(reports,tick,false);
                    return defender.Orders.Exists(d=>d.Group==pair.Id && d.Kind==Directive.Move &&
                        Vector2.Distance(d.Point,front)<=pair.Leader.Range);
                }
                Require(Covers(205) && !Covers(405),faction+" left a missile team idle or pursued an expired aircraft report");
                // Each team posted makes the next one worth less, never nothing. What is at risk decides, not a count of one.
                defender.Think(reports,406);
                float first=defender.SkyWork(20,0), second=defender.SkyWork(20,1);
                Require(first>second && second>0 && Mathf.Approximately(defender.SkyWork(40,0),2*first),
                    faction+" doesn't weigh air defence by the men below the aircraft");
                // Out of sight is not gone. Its marker fades from the map long before that. Only a loss somebody saw ends it.
                reports.Receive(new Sighting(5002,407,"Scout",front,Vector2.left,Profile.Roster[(int)Role.Apache],flightHeight:Laws.LowHeight),407);
                defender.Think(reports,407);
                reports.ConfirmLoss(5003,20000,20000);
                reports.Expire(20000);
                defender.Think(reports,20000);
                Require(!reports.Contacts.ContainsKey(5002) && defender.SkyWork(20,0)>0,$"{faction} forgot a gunship that flew out of sight, marker {reports.Contacts.ContainsKey(5002)}, worth {defender.SkyWork(20,0)}");
                reports.ConfirmLoss(5002,20001,20001);
                Require(defender.SkyWork(20,0)==0,faction+" keeps guarding against a gunship seen destroyed");
            }

            var town=new Town(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var roll=new CommandPost();
            Require(field.Routes.Nearest(home,Travel.Foot,out var start,Town.SearchRadius),"No dispatch point outside HQ");
            var team=Station(roll,field,Role.AirDefense,start,1);
            var guard=field.Planner(new Force(-1,home,"Test",0),towns:new[]{town});
            guard.Think(roll,1,false);
            var watch=guard.Orders.Find(d=>d.Group==team.Id && d.Kind==Directive.Move);
            var at=watch.Point;
            Require(watch.Kind==Directive.Move && watch.Group==team.Id && Vector2.Distance(at,town.Center)<=Town.SearchRadius+1 &&
                field.RefugeGround(at,out _,out bool floor,-1) && (floor || Person.Screens(field,at,town.Center,-1)) &&
                field.ClearView(at,Skirmish.BodyHeight(field,at,true,Stance.Crouch),town.Center,Laws.LowHeight,Commander.Planning),
                "Missile team did not take cover overlooking a friendly town before the first aircraft report");
            ReportAt(roll,team,at,101);
            guard.Think(roll,101,false);
            Require(!guard.Orders.Exists(d=>d.Group==team.Id),"Displaced a posted missile team without a new report");
        }

        static void PurchasePriorities(Vale vale,Battlefield field,Faction faction)
        {
            // A player can afford the technical on the first delivery.
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,alderFaction:Faction.FreeTowns,thornFaction:faction));
            while (game.Ticks<DeliverySchedule.First*Production.TicksPerSecond) game.Tick();
            Require(game.Enqueue(Role.Warden)==null,"Could not buy the opening technical");
            int arrival=game.Ticks+game.Company.Queue.Sum(item=>item.Left);
            while (game.Ticks<arrival-1) game.Tick();
            Require(game.ResidentDesk.Units.Exists(g=>g.Role==Role.AntiArmor && g.Ready),
                faction+" left the first technical unopposed");

            var own=new Force(-1,vale.home,"Test",0,faction:faction) { Personnel=20 };
            var desk=new CommandPost();
            var ai=field.Planner(own);
            // Keep the job and crew fixed. Sweep both sides of the former class-price threshold.
            void CheckBid(Profile unit,bool fleet=false,bool mounted=false)
            {
                var offer=own.RecruitOffer(unit.Family,fleet,mounted);
                float cover=unit.EscortsTown && !mounted ? Commander.GroundCover(unit,faction,field.SightShare(ai.picture.Now)) : 0;
                float previous=0;
                for (int cost=Mathf.Max(unit.Cost,offer.cost)+1;cost>0;--cost)
                {
                    offer.cost=cost;
                    float bid=ai.PurchaseBid(unit.Family,1,offer,0,fleet,squadWork:1);
                    if (!(bid>0 && bid>=previous))
                        throw new InvalidOperationException($"{faction} {unit.Family} bid fell from {previous} to {bid} at {cost} stores");
                    if (unit.EscortsTown && !mounted)
                    {
                        float expected=ai.PurchaseBid(unit.Family,0,offer,0,extra:cover);
                        Require(bid==expected,"Price changed vehicle cover for "+faction+" "+unit.Family);
                    }
                    previous=bid;
                }
            }
            foreach (var unit in Profile.Roster)
                if (own.Offers(unit)) CheckBid(unit);
            CheckBid(Profile.Roster[(int)Role.Hauler],fleet:true);
            CheckBid(Profile.Roster[(int)Role.IFV],mounted:true);

            var truck=own.RecruitOffer(Role.Hauler,fleet:true);
            float FleetBid(int left)
            {
                ai.ForecastLeft=left;
                return ai.PurchaseBid(Role.Hauler,1,truck,0,fleet:true);
            }
            float payback=truck.cost/(own.Inbound.StoresPerSecond(2)-own.Inbound.StoresPerSecond(1));
            int end=ai.ForecastLeft;
            float early=FleetBid(Mathf.FloorToInt(payback)), later=FleetBid(Mathf.CeilToInt(payback)+1);
            Require(early==0 && later>0 && later<FleetBid(end),"Convoy ignored time left after payback");

            bool Wants(Role role) => ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role);
            own.Supplies=own.UnitCost(Role.Line);
            ai.Think(desk,1);
            Require(Wants(Role.Line),faction+" delayed affordable infantry");
            own.Supplies=own.UnitCost(Role.AntiArmor)-1;
            desk.Receive(new Sighting(42,2,"Test",vale.home+Vector2.right*40,Vector2.left,Role.IFV),2);
            ai.Think(desk,2);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit),faction+" spent the anti-armour reserve");
            ++own.Supplies;
            ai.Think(desk,3);
            Require(Wants(Role.AntiArmor),faction+" ignored affordable anti-armour");
            LauncherLoss(own,field);

            desk=new CommandPost();
            desk.Receive(new Sighting(43,4,"Patrol",vale.home+Vector2.right*100,Vector2.left,Role.Line),4);
            const Role relief=Role.Line;
            Reinforce(desk,field,own,4,relief,relief,Role.Guard,Role.AntiArmor,Role.Hauler,Role.Hauler);
            ai=field.Planner(own,towns:new[]{new Town(field,0),new Town(field,1),new Town(field,2),new Town(field,3)});
            own.Supplies=own.UnitCost(relief);
            ai.Think(desk,4);
            Require(Wants(relief),faction+" missed the relief section for the flags");
            // By now a forward base makes room for more.
            own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=vale.home+Vector2.right*40 });
            Reinforce(desk,field,own,5,relief,relief,Role.Guard,Role.AntiArmor,Role.IFV);
            own.Inbound.Fleet=3;
            // Enough for any lighter unit, one store short of a tank.
            own.Supplies=own.UnitCost(Role.Tank)-1;
            ai.Think(desk,5);
            Require(!ai.Orders.Exists(d=>d.Kind is Directive.Recruit or Directive.ExpandFleet),faction+" spent the first tank's money");
            ++own.Supplies;
            ai.Think(desk,6);
            Require(Wants(Role.Tank),faction+" did not order its first tank");
            var tank=Register(desk,field,Role.Tank,vale.home,7);
            ++own.Count;
            // Its scouts and engineers are out already. They cost less and would come first.
            foreach (var cheap in new[] { Role.Scout,Role.Engineer })
            {
                Register(desk,field,cheap,vale.home,7);
                ++own.Count;
            }
            var next=own.LightTransport;
            own.Supplies=own.UnitCost(next);
            ai.Think(desk,7);
            Require(Wants(next) && !ai.Orders.Exists(d=>d.Kind==Directive.Recruit && !own.Offers(d.Role)),
                $"{faction} waited for unavailable vehicles or skipped {next}: {string.Join(", ",ai.Orders.ConvertAll(d=>$"{d.Kind} {d.Role} {d.Reason}"))}");
            tank.Leader.Health=Condition.Dead;
            tank.LocalReports[0]=new PersonReport(tank.Leader,8);
            desk.ReportNow(8,tank);
            --own.Count;
            desk.Receive(new Sighting(44,8,"Armour",vale.home+Vector2.right*100,Vector2.left,Role.Tank),8);
            ai.Think(desk,8);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit),faction+" spent the tank reserve on a machine gun");
            own.Supplies=own.UnitCost(Role.Tank);
            ai.Think(desk,9);
            Require(Wants(Role.Tank),faction+" did not back the launcher with a tank");
        }

        static void LauncherLoss(Force own,Battlefield field)
        {
            var flag=TownChecks.Seen(field,2);
            var other=new Town(field,4);
            for (int i=0;i<Town.Seconds;i++) flag.Advance(false,true);
            var desk=new CommandPost();
            var squad=Station(desk,field,Role.AntiArmor,flag.BlockCenter(0),1);
            var ai=field.Planner(own,towns:new[]{flag,other});
            desk.Receive(new Sighting(501,1,"Armour",flag.Center,Vector2.left,Role.Tank),1);
            bool Replacing(int tick)
            {
                ai.Think(desk,tick);
                return ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.AntiArmor);
            }
            var lead=squad.People[0];
            lead.Health=Condition.Dead;
            Require(!Replacing(2),"An undelivered launcher loss changed production");
            void Report(int tick)
            {
                squad.LocalReports[0]=new PersonReport(lead,tick);
                desk.ReportNow(tick,squad);
            }
            Report(3);
            Require(Replacing(3),"Survivors without a launcher filled the anti-armour quota");
            lead.Health=Condition.Fit;
            lead.Rounds()=0;
            Report(4);
            Require(Replacing(4),"An empty launcher counted as ready");
            lead.Rounds()=squad.Stats.StoresFor(squad.Equipment);
            Report(5);
            Require(!Replacing(5),"Reloaded launcher did not restore coverage");
            lead.Health=Condition.Dead;
            Report(6);
            var relief=Register(desk,field,Role.AntiArmor,other.Center+Vector2.right*(Town.SearchRadius+5),6);
            ai.Think(desk,6,false);
            Require(!ai.Orders.Exists(d=>d.Group==squad.Id && !flag.Contains(d.Point)) &&
                ReachesFlag(ai,desk,field,relief,flag,6),
                "A surviving rifleman suppressed the armed response to a reported tank");
        }

        static void Reinforcements(Vale vale,Battlefield field)
        {
            var own=new Force(-1,vale.home,"Test",0){ Supplies=250, Personnel=30 };
            var second=new Site { Side=-1, Type=Works.ForwardBase, Position=vale.home+Vector2.right*60 };
            own.Sites.Add(second);
            var desk=new CommandPost();
            var ai=field.Planner(own);
            for (int i=0;i<12;i++) own.Queue.Add(new Production(own,own.Depot) { Role=Role.Medic, Left=200, Paid=true });
            ai.Think(desk,1);
            int select=ai.Orders.FindIndex(d=>d.Kind==Directive.Base && d.Building==1);
            Require(select>=0 && ai.Orders.FindIndex(d=>d.Kind==Directive.Recruit && d.Role==Role.Line)>select &&
                own.DeploymentBase==0,"No order at the open FOB, or planning changed deployment");
            second.Lost=true;
            ai.Think(desk,1);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Base),"Recruited from a lost FOB");
        }

        // A loss is a report like any other. No excavator comes out of a base where our people were just hit, or is bought
        // for work there, until whoever did it has probably left or a squad of ours has looked. One behind a house hasn't.
        static void DriversAfterLosses()
        {
            var flat=CheckTerrain.Flat();
            var town=new Town(new Battlefield(flat),2);
            var home=flat.Size.Mirror(flat.home);
            var front=Vector2.MoveTowards(town.Center,home,15);
            var side=Vector2.Perpendicular((home-front).normalized);
            Vector2 hit=front+side*15, house=hit+side*10, behind=hit+side*20, open=hit-side*20;
            flat.props=new[]{ new Vale.Prop { model="Farm",x=(int)house.x,z=(int)house.y,size=1,radius=3.6f } };
            var field=new Battlefield(flat);
            Require(!field.ClearView(behind,1.6f,hit,1.4f,.5f) && field.ClearView(open,1.6f,hit,1.4f,.5f),"The house hides nothing");
            var own=new Force(-1,home,"Test",0){ Personnel=60,Supplies=2000 };
            own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=front });
            ++own.Serials[(int)Role.Mole];
            var desk=new CommandPost();
            Reinforce(desk,field,own,1,Role.Line,Role.Line,Role.Line,Role.Guard,Role.AntiArmor,Role.Hauler,Role.Hauler);
            var ai=field.Planner(own,towns:new[]{town});
            // The base the next excavator comes out of, or -1 for none.
            int Exit(int tick)
            {
                ai.Think(desk,tick);
                int from=ai.Orders.FindIndex(d=>d.Kind==Directive.Base);
                return !ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.Mole) ? -1 : from<0 ? own.DeploymentBase : ai.Orders[from].Building;
            }
            void Lose(int tick)
            {
                var truck=Station(desk,field,Role.Hauler,hit,tick-1);
                truck.People[0].Health=Condition.Dead;
                ReportAt(desk,truck,hit,tick);
            }
            Require(Exit(1)==1,"The excavator did not come out of the base near the front");
            Lose(101);
            Require(Exit(101)==0,"An excavator came out where a truck had just been lost");
            var work=new Assignment { Type=Works.Bunker,Side=-1,Start=hit };
            own.AddWork(work);
            Require(Exit(201)==-1,"An excavator was bought for work it could not get to");
            own.AddWork(new Assignment { Type=Works.Bunker,Side=-1,Start=home+side*30 });
            Require(Exit(301)==0,"One site under fire kept the excavator from the others");
            own.Works.Clear();
            int gone=101;
            while (new Sighting(-1,101,"",hit,Vector2.zero,Role.IFV).CloseTo(front,gone)) gone+=100;
            Require(Exit(gone-100)==0 && Exit(gone)==1,"The base stayed closed after whoever hit the truck had probably left");

            // A tank does it next time and is not seen again. A squad behind the house says nothing about either, and
            // clears both once it can see the place.
            var tank=new Sighting(501,gone+100,"Tank",hit,Vector2.left,Role.Tank);
            Lose(tank.At);
            desk.Receive(tank,tank.At);
            Require(Exit(tank.At)==0,"An excavator came out in front of a tank");
            int now=tank.At;
            while (tank.Located(now)) now+=100;
            var squad=Station(desk,field,Role.Line,behind,now);
            Require(Exit(now)==0 && ai.picture.ArmourCovers(open),"A squad behind a house reported the ground beyond it clear");
            ReportAt(desk,squad,open,now+100);
            Require(Exit(now+100)==1 && !ai.picture.ArmourCovers(open),"A squad with the place in view did not clear it");
        }

        // A forward base in the open, and a squad that is to leave it.
        static (Skirmish game,Production squad) BaseInField(bool versus=false)
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:versus));
            game.Company.Supplies=1000;
            game.Company.Personnel=50;
            var at=flat.Size.Center;
            game.Complete(new Assignment { Type=Works.ForwardBase,Side=1,Start=at,End=at,Yaw=90 });
            game.SetBase(1);
            game.Tick();
            return (game,new Production(game.Company,game.Company.Sites[1]));
        }

        // New units leave a base in the field by the side that the fewest gun vehicles their headquarters has on report see,
        // whoever commands there, and come out even with one on every side.
        static void SquadsUnderGuns()
        {
            foreach (bool person in new[]{ true,false })
            {
                var (game,squad)=BaseInField();
                if (!person) game.EnableDuel();
                string A=person ? "A person's squad " : "The computer's squad ";
                var open=squad.Front;
                Vector2 Report(int id,Role role,Vector2 bearing)
                {
                    var from=squad.Source.Position+bearing.normalized*80;
                    game.Headquarters.Receive(new Sighting(id,game.Ticks,role.ToString(),from,-bearing,role),game.Ticks);
                    game.Tick();
                    return from;
                }
                Vector2 Side() => game.TryExit(game.Company,squad,out _) ? squad.Front : default;
                bool Seen(Vector2 from) => game.TryExit(game.Company,squad,out var leg) && (game.Map.ClearView(from,2.24f,squad.Start(0),1.4f) ||
                    game.Map.ClearView(from,2.24f,squad.Start(0)+leg,1.4f));
                Require(Side()==open,A+"left the open face without a report");
                var tank=Report(500,Role.Tank,open);
                var hidden=Side();
                Require(hidden!=default && hidden!=open && !Seen(tank),A+"came out in front of a tank on report");
                // For the moment others stand in that way out. By the time a new squad is trained they are gone.
                var others=game.StageCheck(1,Role.Line,squad.Start(0)).People;
                Require(Side()!=hidden && game.GunsAtExit(game.Company,squad.Source,squad.Stats)==0,A+"found the base watched because of passers-by");
                foreach (var p in others) p.Position=p.Previous=p.Goal=p.Position+hidden*100;
                Report(501,Role.Line,hidden);
                Report(503,Role.Guard,hidden);
                Require(Side()==hidden,A+"came out in front of a tank because of riflemen and a machine gun");
                // From here it cannot see the door behind the base, but where the first steps out of it end.
                tank=Report(500,Role.Tank,open*2+Vector2.Perpendicular(open));
                Require(Side()==open && Seen(tank),A+"went round the base and walked into the view of the same tank");
                Report(502,Role.Tank,-open);
                Require(Side()!=default,A+"stayed in with a tank on every side");
            }
        }

        // An enemy base stands between the base and a tank on report. As long as nobody has found it, they take the tank to
        // have the open face in view.
        static void CoverNobodyFound()
        {
            foreach (bool person in new[]{ true,false })
            {
                var (game,squad)=BaseInField();
                if (!person) game.EnableDuel();
                string A=person ? "A person's squad " : "The computer's squad ";
                var post=squad.Source.Position;
                var open=squad.Front;
                game.Complete(new Assignment { Type=Works.ForwardBase,Side=-1,Start=post+open*45,End=post+open*45,Yaw=90 });
                var between=game.Rival.Sites[^1];
                game.Headquarters.Receive(new Sighting(500,game.Ticks,"tank",post+open*90,-open,Role.Tank),game.Ticks);
                game.Tick();
                Vector2 Side() => game.TryExit(game.Company,squad,out _) ? squad.Front : default;
                Require(!between.Seen && Side()!=default && Side()!=open,A+"relied on an enemy base that nobody had found");
                between.Seen=true;
                Require(Side()==open,A+"went round its base though a known enemy base hides it from the tank");
            }
        }

        // A person keeps the base he chose. If gun vehicles on report see every way out of it he hears so before he pays, and
        // the order stands. Of one that nobody has reported he hears nothing. The other player's machine fights the same battle.
        static void WatchedBase()
        {
            var ((game,squad),(peer,_))=(BaseInField(versus:true),BaseInField(versus:true));
            peer.Viewer=-1;
            var both=new[]{ game,peer };
            var post=squad.Source;
            var open=squad.Front;
            void Tick()
            {
                foreach (var match in both) match.Tick();
                Require(game.LanFingerprint()==peer.LanFingerprint(),"The two machines went apart");
            }
            void Report(int key,Role role,Vector2 bearing)
            {
                foreach (var match in both)
                    match.Headquarters.Receive(new Sighting(key,match.Ticks,role.ToString(),post.Position+bearing*80,-bearing,role),match.Ticks);
                Tick();
            }
            Vector2 Side() => game.TryExit(game.Company,squad,out _) ? squad.Front : default;
            string Warning(Role role=Role.Line)
            {
                uint before=game.LanFingerprint();
                var check=game.CheckRecruit(game.Company,role,false,null,out var order);
                Require(check.Success && order.source==post,"A watched base refused an order or passed it on: "+check.Error);
                Require(game.LanFingerprint()==before,"Asking for a squad changed the battle");
                return check.Warning;
            }

            // One real vehicle in front of the base and one behind it.
            int Stage(Vector2 bearing)
            {
                foreach (var match in both) match.StageCheck(-1,Role.IFV,post.Position+bearing*80);
                return game.Teams(-1)[^1].Leader.Key;
            }
            int ahead=Stage(open),behind=Stage(-open);
            for (int i=0;i<20;i++) Tick();
            Require(game.Headquarters.Contacts.Count==0 && Side()==open && Warning()==null,"Guns that nobody has reported changed something");
            Report(ahead,Role.IFV,open);
            Require(Side()==-open && Warning()==null,"His squad came out in front of the gun on report, or he heard of the other one");
            while (game.Headquarters.Contacts.Count>0) Tick();
            Require(Side()==-open,"His headquarters forgot the gun with its marker");
            Require(Warning(Role.IFV)==null,"He was warned about a vehicle that can leave behind the base");
            var back=post.Position-open*(post.Plan.Depth*.5f+5);
            var along=Vector2.Perpendicular(open)*8;
            foreach (var match in both) match.Map.Fence(Works.TankTraps,back-along,back+along);
            Require(Warning(Role.IFV)!=null && Warning()==null,"Tank traps behind the base close it to vehicles only");
            Report(500,Role.Tank,-open);
            Require(Warning()!=null,"Nobody told him that guns see every way out");
            foreach (var match in both)
            {
                Require(match.Enqueue(Role.Line)==null && match.Company.Queue[^1].Source==match.Company.Sites[1],"The order did not stand");
                match.Headquarters.Discount(new List<int>{ 500 },match.Ticks);
            }
            Tick();
            Require(Side()==-open && Warning()==null,"A crew that gave up still watched the base");
            Report(behind,Role.IFV,-open);
            Require(Side()==open && Warning()!=null,"Nobody told him about the next gun");
            // His own people see it burn. He knows that, the rules go on by the report.
            foreach (var match in both)
            {
                match.StageCheck(1,Role.Medic,post.Position-open*75);
                var hull=match.Teams(-1)[^1].Leader;
                while (hull.Health!=Condition.Dead) hull.Wound(true,match.Ticks);
            }
            Tick();
            Require(Side()==open && Warning()==null,"A wreck still watched the base");
            int teams=game.Teams(1).Count;
            foreach (var match in both) match.Company.Queue[0].Left=1;
            for (int i=0;i<100;i++) Tick();
            Require(game.Teams(1).Count==teams+1,"The squad stayed in");
        }

        // A tank on one side of the base near the front does not close it, until the only side it can't see is shut: for
        // squads by wire, for vehicles by tank traps, for both by a wreck. With every base watched like that they still come,
        // by the shortest way to the front.
        static void CoveredBase()
        {
            // Without a line it is the wreck.
            foreach (var shut in new Works?[]{ Works.Wire,Works.TankTraps,null })
            {
                var flat=CheckTerrain.Flat();
                var game=new Skirmish(flat,new MatchRules(BattleMode.TownControl,versus:true));
                var own=game.Company;
                var at=Vector2.MoveTowards(game.Towns[2].Center,own.Yard,15);
                game.Complete(new Assignment { Type=Works.ForwardBase,Side=1,Start=at,End=at });
                var front=own.Sites[1];
                game.EnableDuel();
                var ai=game.CompanyAI;
                int now=game.Ticks;
                void Tank(int id,Vector2 from) => game.Headquarters.Receive(new Sighting(id,now,"tank",from,Vector2.left,Role.Tank),now);
                // The base the next squad, or the next armoured vehicle, comes out of, or -1 for none.
                int Exit(bool squad=true)
                {
                    own.Supplies=2000;
                    own.Personnel=60;
                    now+=400;
                    foreach (var profile in Profile.Orders)
                        if (profile.Human!=squad || !squad && !Profile.Armored(profile.Family,own.Faction)) ai.PurchaseResult(profile.Family,"Not now",now);
                    ai.Think(game.Headquarters,now);
                    int from=ai.Orders.FindIndex(static d=>d.Kind==Directive.Base);
                    bool bought=ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Stats.Human==squad);
                    return !bought ? -1 : from<0 ? own.DeploymentBase : ai.Orders[from].Building;
                }
                void Close(Works line,Vector2 way,bool remove=false)
                {
                    var from=front.Position+way*((way.x==0 ? front.Plan.Depth : front.Plan.Width)*.5f+(line==Works.Wire ? 2 : 5));
                    var along=Vector2.Perpendicular(way)*8;
                    game.Map.BlockLine(line,from-along,from+along,remove);
                }
                Require(Exit()==1 && Exit(false)==1,"Nobody came out of the base near the front");
                var others=new[]{ Vector2.right,Vector2.up,Vector2.down };
                if (shut==Works.TankTraps)
                {
                    Close(Works.TankTraps,Vector2.left);
                    foreach (var way in others) Close(Works.TankTraps,way);
                    Require(Exit()==1 && Exit(false)==0,"A vehicle was sent to a base that it can't leave");
                    foreach (var way in others) Close(Works.TankTraps,way,remove:true);
                    Close(Works.TankTraps,Vector2.left,remove:true);
                }
                Tank(501,front.Position+Vector2.right*60);
                Require(Exit()==1 && Exit(false)==1,"A tank on one side closed the base");
                if (shut is Works line) Close(line,Vector2.left);
                else
                {
                    var behind=front.Position+Vector2.left*(front.Plan.Width*.5f+5);
                    var wreck=game.StageCheck(1,Role.Tank,behind).Leader;
                    wreck.Previous=wreck.Position=behind;
                    wreck.PreviousFacing=wreck.Facing=Vector2.up;
                    while (wreck.Mobile) wreck.Wound(true,game.Ticks);
                }
                Require(Exit()==(shut==Works.TankTraps ? 1 : 0),"Squads left by the wrong base with the hidden side shut by "+(shut?.ToString() ?? "a wreck"));
                Require(Exit(false)==(shut==Works.Wire ? 1 : 0),"Vehicles left by the wrong base with the hidden side shut by "+(shut?.ToString() ?? "a wreck"));
                var edge=new Production(own,own.Sites[0]);
                Tank(502,edge.Start(0)+edge.Front*60);
                Require(Exit()==1 && Exit(false)==1,"With every base watched nobody came");
            }
        }

        // One that stands broken builds nothing. Another is bought when neither a base nor a truck mends it.
        static void BrokenExcavator()
        {
            var flat=CheckTerrain.Flat();
            var field=new Battlefield(flat);
            var home=flat.Size.Mirror(flat.home);
            var town=new Town(field,2);
            var front=Vector2.MoveTowards(town.Center,home,15);
            var lane=Vector2.MoveTowards(front,home,60);
            bool Bought(bool broken,Vector2 at)
            {
                var own=new Force(-1,home,"Test",0){ Personnel=60,Supplies=2000 };
                own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=front });
                ++own.Serials[(int)Role.Mole];
                var desk=new CommandPost();
                Reinforce(desk,field,own,1,Role.Line,Role.Line,Role.Line,Role.Guard,Role.AntiArmor);
                var digger=Station(desk,field,Role.Mole,at,1);
                // Mending takes stores, and these trucks have none.
                for (int i=0;i<2;i++) Station(desk,field,Role.Hauler,at+Vector2.up*(30+20*i),1,reserve:0);
                own.Count=desk.Units.Count;
                own.AddWork(new Assignment { Type=Works.Bunker,Side=-1,Start=home+Vector2.Perpendicular((front-home).normalized)*30 });
                var ai=field.Planner(own,towns:new[]{ town });
                bool bought=false;
                for (int tick=1;tick<=401;tick+=100)
                {
                    digger.Leader.Crew.Disabled=broken;
                    ReportAt(desk,digger,at,tick);
                    ai.Think(desk,tick);
                    bought|=ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.Mole);
                }
                return bought;
            }
            Require(!Bought(false,lane),"A second excavator was bought beside one that runs");
            Require(Bought(true,lane),"Nobody could mend the broken excavator and no other was bought");
            Require(!Bought(true,front+Vector2.right*10),"Another excavator was bought while the base mends the broken one");
        }

        static void Coverage(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            var remote=home+Vector2.right*100;
            own.Sites.Add(new Site { Type=Works.Depot,Position=remote,Side=-1 });
            var desk=new CommandPost();
            var first=Register(desk,field,Role.AntiArmor,home,1);
            var second=Register(desk,field,Role.AntiArmor,home,1);
            Register(desk,field,Role.Sniper,home,1);
            var ai=field.Planner(own);
            desk.Receive(new Sighting(42,1,"Test",remote+Vector2.up*10,Vector2.left,Role.AFV),1);
            ai.Think(desk,1,false);
            Require(ai.Attacks==0 && ai.Orders.Exists(d=>d.Group==first.Id && Vector2.Distance(remote,d.Point)<18) &&
                ai.Orders.Exists(d=>d.Group==second.Id && Vector2.Distance(home,d.Point)<18),"Coverage duplicated or left the base exposed");
            desk.Receive(new Sighting(42,301,"Test",home,Vector2.left,Role.AFV),301);
            ai.Think(desk,301,false);
            Require(ai.Orders.Count==0,"One changed report interrupted a recent posting");
            ai.Think(desk,601,false);
            Require(ai.Orders.Exists(d=>d.Group==first.Id && Vector2.Distance(home,d.Point)<18),
                "Expired information pinned the remote posting");
        }

        static void Delivery()
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat);
            // Keep routine freight away from the opposing starting platoon.
            var at=flat.Size.Center;
            var crew=game.StageCheck(-1,Role.Mortar,at);
            var truck=game.StageCheck(-1,Role.Hauler,at+Vector2.right*25);
            // Staged fixtures suppress reports by default. Let the desk learn
            // of a depleted reserve and deliver through the normal radio.
            crew.Reserve=0;
            crew.NextReport=truck.NextReport=2;
            game.ResidentDesk.ReportNow(1,crew,truck);
            var record=game.ResidentDesk.Units[truck.Id];
            var post=game.ResidentDesk.Units[crew.Id];
            for (int i=0;i<400 && crew.Reserve==0;++i) game.Tick();
            Require(record.Issued==1 && truck.Reserve<truck.Capacity && crew.Reserve>0 && post.Issued==0,
                $"No single-order delivery: {record.Issued} orders, {truck.Reserve} aboard, {crew.Reserve} delivered, "+
                $"{truck.Position} to {record.Destination} for {crew.Position}, {record.Activity}, crew {post.Activity} ({post.Issued} orders)");
            ShortDelivery();
            EmptySquadMeetsStandoffTruck(game);
        }

        static void ShortDelivery()
        {
            var field=new Battlefield(CheckTerrain.Flat());
            var at=field.Size.Center;
            var home=at-Vector2.right*180;
            var own=new Force(-1,home,"Test",0);
            var ai=field.Planner(own);
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,at,1,reserve:0);
            var truck=Station(desk,field,Role.IFV,home,1,reserve:100);
            var driver=desk.Units[truck.Id];
            ai.Think(desk,1,false);
            var trip=ai.Orders.Single(d=>d.Group==truck.Id && d.Purpose==MovePurpose.Service);
            var stop=Vector2.MoveTowards(at,home,own.HandoverReach(truck.Stats)-2);
            ReportMove(driver,1,stop);
            truck.Respond("Road blocked",OrderReply.Short);
            ReportAt(desk,truck,stop,801);
            ReportAt(desk,team,at,801);
            ai.Think(desk,801,false);
            Require(driver.SuppliesNearby && !ai.Orders.Exists(d=>d.Group==driver.Id),
                "The carrier restarted within handover range");
            ReportAt(desk,team,at+Vector2.right*60,1001);
            ReportAt(desk,truck,stop,1001);
            ai.Think(desk,1001,false);
            Require(ai.Orders.Exists(d=>d.Group==driver.Id && d.Purpose==MovePurpose.Service && d.Point!=trip.Point),
                "The carrier ignored a squad that moved out of range");

            // A stand just short of the former meeting point can still be too far from the people who asked.
            var next=ai.Orders.Single(d=>d.Group==driver.Id && d.Purpose==MovePurpose.Service);
            stop=Vector2.MoveTowards(next.Point,home,own.HandoverReach(truck.Stats)-2);
            ReportMove(driver,1001,stop);
            truck.Respond("Road blocked",OrderReply.Short);
            ReportAt(desk,truck,stop,1801);
            ReportAt(desk,team,next.Point+Vector2.right*6,1801);
            ai.Think(desk,1801,false);
            Require(!ai.Orders.Exists(d=>d.Group==truck.Id && d.Purpose==MovePurpose.Service) &&
                desk.Log.Exists(d=>d.Unit==driver.Id && d.Kind==DeskUpdate.HoldingBack && d.Position==stop),
                "The driver retried an unreachable handover or gave no reason");
        }

        static void EmptySquadMeetsStandoffTruck(Skirmish game)
        {
            var fight=game.Map.Size.Center;
            var home=fight-Vector2.right*180;
            foreach (var (role,blocked) in new[]{(Role.Line,false),(Role.Line,true),(Role.AntiArmor,false)})
            {
                var own=new Force(-1,home,"Test",0);
                own.Depot.Ammo=200;
                var desk=new CommandPost();
                var ai=game.Resident.Opponent(own);
                var team=Register(desk,game.Map,role,fight,1,reserve:0);
                var truck=Register(desk,game.Map,Role.Hauler,home,1,reserve:100);
                team.Leader.Rounds()=0;
                if (role==Role.AntiArmor) team.Leader.Strain=.3f;
                else foreach (var member in team.People) member.Ammo=0;
                var enemy=blocked ? Vector2.MoveTowards(fight,home,35) : fight;
                void Review(int tick,bool contact=true)
                {
                    ReportAt(desk,team,team.Position,tick);
                    desk.ReportNow(tick,truck);
                    if (contact) desk.Receive(new Sighting(501,tick,"Contact",enemy,Vector2.left,Role.Line),tick);
                    ai.Think(desk,tick,false);
                }
                Review(2);
                var stop=ai.Orders.Find(d=>d.Group==truck.Id);
                Require(stop.Group==truck.Id && Vector2.Distance(stop.Point,team.Position)>own.TruckReach &&
                    !ai.Orders.Exists(d=>d.Group==team.Id),"Dry infantry left before the truck staged");
                truck.Leader.Position=stop.Point;
                Review(202);
                if (role==Role.AntiArmor)
                {
                    var g=desk.Units[team.Id];
                    Require(g.EmptyAmmo && g.ReportedSupply.stock>0 && g.UnderFire &&
                        !ai.Orders.Exists(d=>d.Group==team.Id),"An empty launcher pulled armed escorts out of a fight");
                    continue;
                }
                if (blocked)
                {
                    Require(!ai.Orders.Exists(d=>d.Group==team.Id),"Dry infantry crossed a reported fight for supplies");
                    int clear=202+15*Production.TicksPerSecond;
                    while (new Sighting(501,202,"Contact",enemy,Vector2.left,Role.Line).Located(clear)) clear+=20;
                    Review(clear,false);
                    Require(ai.Orders.Exists(d=>d.Group==truck.Id && Vector2.Distance(d.Point,fight)<=own.TruckReach) &&
                        !ai.Orders.Exists(d=>d.Group==team.Id),"The truck stayed back after the approach cleared");
                    continue;
                }
                var meet=ai.Orders.Find(d=>d.Group==team.Id);
                Require(meet.Reason=="Meet supply truck" && Vector2.Distance(meet.Point,truck.Position)<=own.TruckReach &&
                    !Skirmish.Contested(desk,meet.Point,202) && !ai.Orders.Exists(d=>d.Group==truck.Id),
                    $"No safe meeting beside the parked driver at {truck.Position}: {meet.Reason} {meet.Point}");
                // Close some distance, then keep reporting from the same two positions.
                team.Leader.Position=Vector2.MoveTowards(fight,meet.Point,10);
                for (int tick=402;tick<=1202;tick+=200) Review(tick);
                Require(ai.Orders.Exists(d=>d.Group==team.Id && d.Reason=="Meet supply truck"),
                    "Closing the gap did not extend the delivery");
                Review(1402);
                Require(ai.Orders.Exists(d=>d.Group==team.Id && d.Reason=="Recover and resupply" &&
                    Vector2.Distance(d.Point,home)<own.ResupplyReach),"A parked driver stranded the empty squad");
            }

            // A squad that has lost half its people has the same way back to think of.
            {
                var own=new Force(-1,home,"Test",0);
                var desk=new CommandPost();
                var house=new Structure(0,"Farm","House",fight,0,3.7f,new Routes(),home);
                var ai=game.Map.Planner(own,new[]{house});
                own.Known=new KnownFire(game.Map,own,desk);
                var team=Register(desk,game.Map,Role.Line,fight,1);
                for (int i=0;i<9;i++) Register(desk,game.Map,Role.Line,home,1);
                for (int i=team.People.Length/2;i<team.People.Length;i++) team.People[i].Health=Condition.Dead;
                bool Leaves(int tick,bool indoors,Vector2? contact=null)
                {
                    ReportAt(desk,team,team.Position,tick);
                    if (indoors) desk.Units[team.Id].Garrison=house.Id;
                    if (contact is Vector2 at) desk.Receive(new Sighting(501,tick,"Contact",at,Vector2.left,Role.Line),tick);
                    ai.Think(desk,tick,false);
                    return ai.Orders.Exists(d=>d.Group==team.Id && d.Reason=="Recover and resupply");
                }
                Require(!Leaves(2,false,Vector2.MoveTowards(fight,home,35)),"A hurt squad left its cover to walk past a reported fight");
                Require(!Leaves(2+15*Production.TicksPerSecond,true,Vector2.MoveTowards(fight,home,-100)),
                    "A hurt squad stepped out in front of a gun that had its door in view");
                team.Leader.Strain=.3f;
                Require(!Leaves(2+2*15*Production.TicksPerSecond,true),"A hurt squad left its house under fire");
                team.Leader.Strain=0;
                Require(Leaves(2+3*15*Production.TicksPerSecond,true),"A hurt squad stayed behind after the way back had cleared");
                Require(!ai.CanSpare(desk.Units[team.Id],desk,2+3*15*Production.TicksPerSecond,house),"A crew call turned a hurt squad round on its way to help");
            }
        }

        static void AmbulanceArrival()
        {
            var flat=CheckTerrain.Flat();
            var game=new Skirmish(flat);
            var at=flat.Size.Center;
            // A straggler fell away from the squad's destination. Otherwise
            // Alongside's formation spacing masks the occupied pickup point.
            var crew=game.StageCheck(-1,Role.Mortar,at+Vector2.up*25);
            var patient=crew.People[0];
            patient.Health=Condition.Unable;
            patient.Position=patient.Previous=at;
            // The others are hurt themselves. Nobody but the ambulance can see to him.
            for (int i=1;i<crew.People.Length;i++)
            {
                crew.People[i].Health=Condition.Injured;
                crew.People[i].Position=crew.People[i].Previous=at+Vector2.up*(22+i*2);
            }
            for (int i=0;i<crew.People.Length;i++)
                crew.LocalReports[i]=new PersonReport(crew.People[i],1);
            crew.NextReport=2;
            crew.Accepted.Kind=Intent.Hold;
            crew.LastOrder=crew.LastReceived=game.ResidentDesk.Units[crew.Id].Issued=1;
            game.ResidentDesk.ReportNow(1,crew);
            // The others stay with him. Fifteen seconds, a report and a review later the place counts as quiet.
            game.AdvanceTicks(440);
            var ambulance=game.StageCheck(-1,Role.Ambulance,at+Vector2.right*40);
            ambulance.NextReport=game.Ticks+1;
            var driver=ambulance.Leader;
            for (int tick=0;tick<390 && patient.Aid==0;tick++) game.Tick();
            float gap=Vector2.Distance(driver.Position,patient.Position);
            Require(patient.Aid>0 && patient.Helper==null && !driver.Walking && !driver.Stalled && gap>=6 && gap<=12,
                $"Field care failed: aid {patient.Aid}, gap {gap}, walking {driver.Walking}, stalled {driver.Stalled}");
            float aid=patient.Aid;
            game.AdvanceTicks(40);
            Require(patient.Aid>aid && !driver.Walking && game.ResidentDesk.Units[ambulance.Id].Issued==1,
                "Ambulance left the patient or received duplicate dispatches");
        }

        // Whatever has seats fetches a squad and whatever has stores brings them, each by its own numbers. A gun does so
        // once nothing keeps it where it is.
        static void CarrierWork()
        {
            var flat=CheckTerrain.Flat();
            var home=flat.home;
            var field=new Battlefield(flat);
            Town town=null;
            for (int i=0;town==null || town.Contains(field.Size.Center) || Vector2.Distance(town.Center,home)<250;i++) town=new Town(field,i);
            // Cover the square, advance with the squad, and leave a stalled posting under fire.
            var contested=new Town(field,town.Index);
            for (int i=0;i<Town.Seconds;i++) contested.Advance(true,false);
            var reports=new CommandPost();
            var commander=field.Planner(new Force(-1,home,"Test",0,Faction.FreeTowns),towns:new[]{contested});
            var carrier=new Section(0,-1,Profile.Roster[(int)Role.IFV],"Test",home,-1,field,0,faction:Faction.FreeTowns);
            reports.Register(carrier);
            ReportAt(reports,carrier,home,1);
            var crew=reports.Units[carrier.Id];
            Direction Posting(int tick)
            {
                commander.Think(reports,tick,false);
                return commander.Orders.Find(d=>d.Group==carrier.Id && d.Kind==Directive.Move);
            }
            var wait=Posting(1);
            Require(wait.Reason=="Support town" && !contested.Contains(wait.Point) &&
                Look.InReach((wait.Point-contested.Center).sqrMagnitude,crew.Stats.DirectRange) &&
                field.ClearView(wait.Point,crew.Stats.Eye,contested.Center,Skirmish.ObservationHeight),
                "The carrier failed to cover an enemy flag from outside");
            ReportMove(crew,1,wait.Point);
            ReportAt(reports,carrier,wait.Point,501);
            var men=Station(reports,field,Role.Line,contested.BlockCenter(0),501);
            var advance=Posting(501);
            Require(advance.Reason=="Support town" && contested.Contains(advance.Point),"The carrier stayed behind after the squad arrived");
            ReportMove(crew,501,advance.Point);
            carrier.Leader.TakeCover(601);
            ReportAt(reports,carrier,advance.Point,601);
            ReportAt(reports,men,home,601);
            crew.EnRoute=true;
            var escape=Posting(601);
            Require(escape.Reason=="Break contact" && !field.OnRoad(escape.Point) && escape.Point!=advance.Point,
                "The unsupported carrier waited under fire at the end of its route");
            // Report the IFV only after the AI has dispatched its support and the squad has taken the post.
            void CoveredPost(Role role,bool arriving=false,bool byHand=false)
            {
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,home,"Test",0,Faction.FreeTowns),towns:new[]{town});
                var team=Station(desk,field,role,home,1);
                var group=desk.Units[team.Id];
                foreach (var p in team.People) if (!p.Member.CarriesLauncher) p.BlastAmmo=0;
                ai.Think(desk,1,false);
                var post=ai.Orders.Find(d=>d.Group==group.Id && d.Kind==Directive.Move);
                Require(post.Reason!=null,$"No initial posting for {role}");
                ReportMove(group,1,post.Point);
                const int tick=501;
                var away=(post.Point-home).normalized;
                var armour=new Sighting(9102,tick,"Scout",post.Point+away*(role==Role.Warden ? 11 : Person.RifleRange),-away,Role.IFV);
                if (!arriving) team.Leader.See(armour);
                ReportAt(desk,team,arriving ? home : post.Point,tick);
                group.EnRoute=arriving;
                group.ApplyOrder(group.Details,post.Point);
                if (byHand)
                {
                    group.ApplyOrder(new OrderDetails { Kind=Intent.Hold,OrderedAt=tick },group.Position);
                    group.Acknowledged=++group.Issued;
                }
                desk.Receive(armour,tick);
                ai.Think(desk,tick,false);
                if (byHand)
                {
                    Require(!ai.Orders.Exists(d=>d.Group==group.Id),"An armour report overrode the player's hold");
                    return;
                }
                var retreat=ai.Orders.Find(d=>d.Group==group.Id && d.Reason=="Break contact");
                if (role==Role.AntiArmor)
                {
                    Require(retreat.Reason==null,"The commander recalled a loaded launcher");
                    return;
                }
                Require(retreat.Reason!=null && (arriving ? retreat.Point==group.Position :
                    Vector2.Distance(retreat.Point,armour.Position)>Vector2.Distance(group.Position,armour.Position)),
                    $"{role} continued into or stayed in the open under a reported IFV");
                ReportMove(group,tick,retreat.Point);
                int clear=tick+100;
                ReportAt(desk,team,group.Position,clear);
                desk.Discount(new(){armour.Key},clear);
                ai.Think(desk,clear,false);
                Require(!ai.Orders.Exists(d=>d.Group==team.Id && d.Reason=="Break contact"),
                    "A surrendered IFV kept driving its opponent away");
            }
            CoveredPost(Role.Warden);
            CoveredPost(Role.Warden,arriving:true);
            CoveredPost(Role.AFV);
            CoveredPost(Role.Guard);
            CoveredPost(Role.Guard,byHand:true);
            CoveredPost(Role.AntiArmor);
            foreach (var faction in new[]{Faction.Union,Faction.Frontier,Faction.China,Faction.FreeTowns})
            {
                var own=new Force(-1,home,"Test",0,faction);
                foreach (var role in new[]{Role.Hauler,Role.IFV,own.LightTransport,Role.BlackHawk})
                {
                    if (role==Role.BlackHawk) own.Sites.Add(new Site { Side=-1,Type=Works.Helipad,Position=home+Vector2.up*15 });
                    var place=new Town(field,town.Index);
                    var desk=new CommandPost();
                    var ai=field.Planner(own,towns:new[]{place});
                    var squad=Register(desk,field,Role.Line,home,1);
                    Register(desk,field,role,home+Vector2.up*15,1);
                    ai.Think(desk,1,false);
                    Require(ai.Orders.Exists(d=>d.Group==squad.Id && d.Kind==Directive.Board),$"A squad walked beside an idle {role} of {faction}");
                    if (role is Role.Hauler or Role.BlackHawk) continue;

                    // The same vehicle goes to support a squad in the town. It is needed there until the town is ours.
                    desk=new CommandPost();
                    Station(desk,field,Role.Line,place.BlockCenter(0),1);
                    ai=field.Planner(own,towns:new[]{place});
                    var car=Register(desk,field,role,home,1);
                    var gun=desk.Units[car.Id];
                    Require(ai.Spared(gun),$"An idle {role} of {faction} was not free for a trip");
                    ai.Think(desk,1,false);
                    var post=ai.Orders.Find(d=>d.Group==car.Id && d.Reason=="Support town");
                    Require(place.Contains(post.Point),$"The {role} of {faction} got no orders for the town");
                    ReportMove(gun,1,post.Point);
                    ReportAt(desk,car,post.Point,501);
                    ai.Think(desk,501,false);
                    Require(!ai.Spared(gun),$"The {role} of {faction} was free to leave a town that is not ours yet");
                    for (int i=0;i<Town.Seconds;i++) place.Advance(false,true);
                    ai.Think(desk,542,false);
                    Require(ai.Spared(gun),$"The {role} of {faction} was kept in a quiet town of ours");
                    // It hands stores to a squad right beside it. When the enemy comes into the town it is a gun again.
                    Register(desk,field,Role.Guard,post.Point+Vector2.up*6,582,reserve:0);
                    ReportAt(desk,car,post.Point,582);
                    ai.Think(desk,582,false);
                    Require(ai.OnRun(car.Id),$"The {role} of {faction} kept its stores from a squad beside it");
                    for (int i=0;i<Town.Seconds;i++) place.Advance(true,false);
                    ai.Think(desk,622,false);
                    Require(!ai.Spared(gun) && !ai.OnRun(car.Id),$"The {role} of {faction} went on with a delivery while the town was lost");
                }
            }

            // A raid team rides to a gun or a grounded helicopter far off, not to a town, and walks where getting in and out takes longer.
            foreach (var (mark,far) in new[]{(Role.Badger,true),(Role.Badger,false),(Role.Apache,false)})
            foreach (var role in new[]{Role.Hauler,Role.BlackHawk})
            {
                var own=new Force(-1,home,"Test",0);
                if (role==Role.BlackHawk) own.Sites.Add(new Site { Side=-1,Type=Works.Helipad,Position=home+Vector2.up*15 });
                var desk=new CommandPost();
                var ai=field.Planner(own,towns:new[]{new Town(field,town.Index)});
                var raid=Register(desk,field,Role.Specialist,home,1);
                Register(desk,field,role,home+Vector2.up*15,1);
                var at=Vector2.MoveTowards(home,field.Size.Center,far ? 330 : 50);
                desk.Receive(new Sighting(501,1,"Test",at,(home-at).normalized,mark),1);
                ai.Think(desk,1,false);
                bool rides=ai.Orders.FindAll(d=>d.Group==raid.Id && d.Kind==Directive.Board).Count==1 && ai.RidingTo(raid.Id,-1);
                Require(far ? rides : ai.Orders.Exists(d=>d.Group==raid.Id && d.Reason=="Hunt armour"),
                    $"A raid team {(far ? "did not ride" : "did not walk")} to a {mark} beside a {role}: {string.Join(", ",ai.Orders.FindAll(d=>d.Group==raid.Id).ConvertAll(d=>d.Kind+" "+d.Reason))}");
            }

            // From the same distance, the one with enough on board beats the one that would have to drive twice, and with
            // enough on board the quicker one beats the slower.
            Role Sent(Role first,int stores,Role second,int more)
            {
                var desk=new CommandPost();
                var ai=field.Planner(new Force(-1,home,"Test",0),towns:new[]{new Town(field,town.Index)});
                var at=town.Center;
                Register(desk,field,Role.Guard,at,1,reserve:0);
                var near=Register(desk,field,first,at+Vector2.right*120,1,reserve:stores);
                var far=Register(desk,field,second,at+Vector2.left*120,1,reserve:more);
                ai.Think(desk,1,false);
                var order=ai.Orders.Find(d=>d.Reason=="Deliver stores");
                return order.Group==far.Id && order.Kind==Directive.Move ? second : order.Group==near.Id && order.Kind==Directive.Move ? first : Role.Medic;
            }
            Require(Sent(Role.IFV,30,Role.Hauler,300)==Role.Hauler,"A driver was sent who has to drive twice");
            Require(Sent(Role.Hauler,120,Role.AFV,120)==Role.AFV,"The slower driver was sent with the same load");
        }

        static void MountedWait(Vale vale,Battlefield field)
        {
            foreach (bool town in new[]{true,false})
            {
                var desk=new CommandPost();
                // The flag and all the nearby drop sites are closed to wheels.
                var survey=field.Survey();
                var flag=new Town(field,2);
                survey.Routes.Block(flag.Center,Town.SearchRadius+120,Travel.Wheel);
                var ai=new Commander(new Force(-1,vale.home,"Test",0),survey,towns:town ? new[]{flag} : null);
                var carrier=Register(desk,field,Role.IFV,vale.home,1);
                var squad=Register(desk,field,Role.Line,vale.home,1);
                squad.Riding=carrier;
                desk.ReportNow(2,squad);
                if (town)
                {
                    Register(desk,field,Role.Guard,vale.home+Vector2.up*80,2,reserve:0);
                    ai.Think(desk,3,false);
                    Require(!ai.Orders.Exists(d=>d.Group==carrier.Id && d.Kind==Directive.Move),
                        "Unbooked carrier left with a waiting squad");
                }
                carrier.Leader.Crew.Disabled=true;
                ReportAt(desk,carrier,vale.home,4);
                ai.Think(desk,5,false);
                Require(ai.Orders.Exists(d=>d.Group==carrier.Id && d.Kind==Directive.Unload),
                    "Disabled carrier kept the squad before its first trip");
            }
        }

        static void StoppedVehicles()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var at=game.Map.Size.Center;
            var home=at-Vector2.right*220;
            // The first review by which whoever stopped it has probably left, and the same for a gun beside the road.
            int quiet=1902, passed=800;
            while (new Sighting(-1,2,"Test",at,Vector2.zero,Role.IFV).CloseTo(at,quiet)) quiet+=100;
            while (new Sighting(501,700,"Contact",at,Vector2.left,Role.Line).Located(passed)) passed+=100;
            foreach (bool watched in new[]{false,true})
            {
                var own=new Force(-1,home,"Test",0) { Supplies=400 };
                var desk=new CommandPost();
                var ai=game.Resident.Opponent(own);
                var stopped=Register(desk,game.Map,Role.Hauler,at,1);
                var truck=Register(desk,game.Map,Role.Hauler,home,1,reserve:100);
                stopped.Leader.Crew.CabHits=5;
                stopped.Leader.Crew.Disabled=true;
                bool Sent(int tick)
                {
                    ReportAt(desk,stopped,at,tick);
                    ReportAt(desk,truck,home,tick);
                    if (watched) desk.Receive(new Sighting(501,tick,"Contact",at+Vector2.right*100,Vector2.left,Role.Line),tick);
                    ai.Think(desk,tick,false);
                    Require(!ai.Orders.Exists(d=>d.Group==stopped.Id),"Ordered a vehicle that cannot move");
                    return ai.Orders.Exists(d=>d.Group==truck.Id && d.Reason.StartsWith("Repair ") &&
                        Vector2.Distance(d.Point,at)<own.TruckReach);
                }
                Require(!Sent(2) && !Sent(1002),"Sent a truck while the shooter could still be there");
                Require(Sent(quiet)!=watched,watched ? "Sent a truck into known fire" : "Left a stopped truck on a quiet road");
                if (watched) continue;
                // The last supplies go on something else, and a squad closer by would like more rounds.
                var low=Register(desk,game.Map,Role.Line,home+Vector2.up*50,quiet+1,reserve:0);
                ReportMove(desk.Units[truck.Id],quiet,at);
                own.Supplies=0;
                for (int tick=quiet+100;tick<=quiet+400;tick+=100)
                {
                    ReportAt(desk,stopped,at,tick);
                    ReportAt(desk,low,home+Vector2.up*50,tick);
                    desk.Units[truck.Id].ReportedAt=tick;
                    desk.Units[truck.Id].Position=Vector2.MoveTowards(home,at,(tick-quiet)*.25f);
                    ai.Think(desk,tick,false);
                    Require(!ai.Orders.Exists(d=>d.Group==truck.Id),"An empty purse turned the repair truck round");
                }
            }

            // Walls round the hull leave the cable no lane, but a loaded truck can still work from just beyond the gun.
            {
                var own=new Force(-1,home,"Test",0) { Supplies=400 };
                var desk=new CommandPost();
                var stopped=Register(desk,game.Map,Role.Hauler,at,1);
                // A tow comes as far as the lane lets it, so the walls stand within a metre of the hull.
                var half=Routes.WreckSize(desk.Units[stopped.Id]);
                var facing=desk.Units[stopped.Id].Reports[0].Facing;
                var walls=new[]{Vector2.right,Vector2.up,Vector2.left,Vector2.down}
                    .Select(side=>new Routes.Strip(at+side*((Mathf.Abs(Vector2.Dot(side,facing))>.7f ? half.x : half.y)+.8f),
                        Vector2.Perpendicular(side),new Vector2(8.5f,.3f))).ToArray();
                var ai=game.Resident.Opponent(own);
                // The computer plans on its own survey of the ground, so the walls stand there.
                foreach (var wall in walls) ai.PlanningMap.Routes.Stand(wall);
                var truck=Register(desk,game.Map,Role.Hauler,home,1,reserve:100);
                stopped.Leader.Crew.CabHits=5;
                stopped.Leader.Crew.Disabled=true;
                ReportAt(desk,stopped,at,2);
                ai.Think(desk,2,false);
                ReportAt(desk,stopped,at,quiet);
                ReportAt(desk,truck,home,quiet);
                var gun=new Sighting(501,quiet,"Contact",at,Vector2.left,Role.Line);
                var from=at+Vector2.right*(gun.Coverage-11);
                desk.Receive(new Sighting(501,quiet,"Contact",from,Vector2.left,Role.Line),quiet);
                ai.Think(desk,quiet,false);
                Require(ai.Orders.Exists(d=>d.Group==truck.Id && d.Reason.StartsWith("Repair ") &&
                    Vector2.Distance(d.Point,at)<own.TruckReach && Vector2.Distance(d.Point,from)>gun.Coverage),
                    "An impossible tow blocked a repair from cover");
                foreach (var wall in walls) ai.PlanningMap.Routes.Stand(wall,true);
            }

            // The crew can clear its own stale loss report before the wider danger area expires.
            foreach (bool watched in new[]{false,true})
            {
                var own=new Force(-1,home,"Test",0) { Supplies=400 };
                var desk=new CommandPost();
                var ai=game.Resident.Opponent(own);
                var tank=Register(desk,game.Map,Role.Tank,at,1);
                var truck=Register(desk,game.Map,Role.Hauler,home,1,reserve:100);
                tank.Leader.Crew.Drive=HullPart.RightTrack;
                ReportAt(desk,tank,at,2);
                ai.Think(desk,2,false);
                var loss=new Sighting(tank.Id,2,"Test",at,Vector2.zero,Role.IFV);
                int tick=MarkerExpiry(loss)+Commander.ServiceReview;
                Require(loss.CloseTo(at,tick),"Loss already expired before the crew reported");
                ReportAt(desk,tank,at,tick);
                ReportAt(desk,truck,home,tick);
                if (watched) desk.Receive(new Sighting(501,tick,"Contact",at+Vector2.right*100,Vector2.left,Role.Line),tick);
                ai.Think(desk,tick,false);
                Require(ai.Orders.Exists(d=>d.Group==truck.Id && d.Purpose==MovePurpose.Service)!=watched,
                    watched ? "Recovery truck entered live fire" : "Its own stale mark prevented recovery");
            }

            // Prefer the crew already there. Only an exposed hull needs the winch, with the far end in cover.
            foreach (var helper in new[]{ Role.Engineer,Role.Mole,Role.Hauler })
            {
                bool tow=helper==Role.Hauler;
                var own=new Force(-1,home,"Test",0) { Supplies=400 };
                var desk=new CommandPost();
                var ai=game.Resident.Opponent(own);
                var tank=Register(desk,game.Map,Role.Tank,at,1);
                var near=Register(desk,game.Map,helper,at-Vector2.right*(tow ? 25 : 6),1,reserve:100);
                var far=Register(desk,game.Map,Role.Hauler,home,1,reserve:100);
                tank.Leader.Crew.Drive=HullPart.RightTrack;
                ReportAt(desk,tank,at,2);
                ai.Think(desk,2,false);
                ReportAt(desk,tank,at,quiet);
                ReportAt(desk,near,near.Leader.Position,quiet);
                ReportAt(desk,far,home,quiet);
                if (tow)
                {
                    var gun=new Sighting(501,quiet,"Contact",at,Vector2.left,Role.Line);
                    desk.Receive(new Sighting(501,quiet,"Contact",at+Vector2.right*(gun.Coverage-5),Vector2.left,Role.Line),quiet);
                }
                ai.Think(desk,quiet,false);
                Require(ai.Orders.Exists(d=>d.Group==near.Id && d.Building==tank.Id &&
                    d.Kind==(tow ? Directive.Tow : Directive.Repair)) && !ai.Orders.Exists(d=>d.Group==tank.Id),
                    $"missed {helper} beside a stopped tank / {string.Join(", ",ai.Orders.ConvertAll(d=>d.Reason))}");
            }

            // A gun turns up beside the road, then one on each side of it. Neither has the vehicle in sight.
            foreach (int guns in new[]{1,2})
            {
                var yard=at-Vector2.right*400;
                var own=new Force(-1,yard,"Test",0) { Supplies=400 };
                var desk=new CommandPost();
                var ai=game.Resident.Opponent(own);
                var stopped=Register(desk,game.Map,Role.Hauler,at,1);
                stopped.Leader.Crew.CabHits=5;
                stopped.Leader.Crew.Disabled=true;
                var truck=desk.Units[Register(desk,game.Map,Role.Hauler,yard,1,reserve:100).Id];
                Vector2 Gun(int i) => at-Vector2.right*175+Vector2.up*(i==0 ? 115 : -115);
                bool Seen(Vector2 from,Vector2 to)
                {
                    for (int i=0;i<guns;i++)
                        if ((Vector2.MoveTowards(from,to,Mathf.Max(0,Vector2.Dot(Gun(i)-from,(to-from).normalized)))-Gun(i)).magnitude<Person.RifleRange) return true;
                    return false;
                }
                Direction? Told(int tick,bool contact)
                {
                    ReportAt(desk,stopped,at,tick);
                    truck.ReportedAt=tick;
                    for (int i=0;contact && i<guns;i++) desk.Receive(new Sighting(501+i,tick,"Contact",Gun(i),Vector2.left,Role.Line),tick);
                    ai.Think(desk,tick,false);
                    int order=ai.Orders.FindIndex(d=>d.Group==truck.Id);
                    if (order<0) return null;
                    ReportMove(truck,tick,ai.Orders[order].Point);
                    return ai.Orders[order];
                }
                bool Mends(Direction? order) => order is { } d && d.Reason.StartsWith("Repair ");
                Told(2,false);
                Require(Mends(Told(quiet,false)) && Vector2.Distance(truck.Destination,at)<own.TruckReach,"No driver left for a vehicle on a quiet road");
                own.Supplies=0;
                truck.Position=yard+Vector2.right*100;
                Require(Told(quiet+300,true) is { } halt && halt.MoveIntent(truck)==Intent.SupplyWait && !Seen(truck.Position,halt.Point),
                    "A driver ordered to stop before a gun was sent on another drive");
                var other=Told(quiet+700,true);
                Require(guns==1 ? Mends(other) && !Seen(truck.Position,truck.Destination) : !other.HasValue || !Seen(truck.Position,truck.Destination),
                    guns==1 ? "The driver found no way round one gun" : "The driver set out while every road was watched");
                Require(Mends(Told(quiet+passed,false)) && Vector2.Distance(truck.Destination,at)<own.TruckReach,"The driver lost his job to a gun that has gone");
            }

            // The whole round: a squad takes a truck off the enemy, then our own driver gets it going, or the digger that comes up behind it.
            foreach (var helper in new[]{ Role.Hauler,Role.Mole })
            {
                game=new Skirmish(CheckTerrain.Flat());
                var squad=game.StageCheck(-1,Role.Line,at);
                var driver=game.StageCheck(-1,helper,at-Vector2.right*60);
                var prize=game.StageCheck(1,Role.Hauler,at+Vector2.right*35);
                prize.Leader.Facing=Vector2.right;
                prize.Leader.Crew.CabHits=5;
                prize.Leader.Crew.Disabled=true;
                squad.NextReport=driver.NextReport=2;
                game.Rival.Supplies=400;
                game.Rival.Personnel=10;
                Section taken=null;
                for (int i=0;i<1200 && taken==null;i++)
                {
                    game.Tick();
                    taken=game.Teams(-1)[^1];
                    if (taken.EquipmentSide!=1) taken=null;
                }
                Require(taken!=null && prize.Wiped,"A squad walked past an empty truck");
                for (int i=0;i<4000 && taken.Leader.Crew.Disabled;i++) game.Tick();
                Require(!taken.Leader.Crew.Disabled && taken.Leader.Mobile,
                    $"{helper} never repaired the captured truck and stands {Vector2.Distance(driver.Leader.Position,taken.Leader.Position):F1} m from it");
            }
        }

        // One trip over open ground. The men get out where no known gun has the ground behind the truck in view.
        static void SetDown()
        {
            var flat=CheckTerrain.Flat();
            var home=flat.home;
            var gun=default(Vector2);
            CommandPost desk=null;
            Commander ai=null;
            Town town=null;
            Group squad=null,truck=null;
            Battlefield field=null;
            // Everybody has reported by now. What does the driver hear?
            Direction? Told(int tick,params Vector2[] guns)
            {
                squad.ReportedAt=truck.ReportedAt=tick;
                truck.Contact=guns.Length>0;
                for (int i=0;i<guns.Length;i++) desk.Receive(new Sighting(501+i,tick,"Contact",guns[i],Vector2.left,Role.Line),tick);
                ai.Think(desk,tick,false);
                int order=ai.Orders.FindIndex(d=>d.Group==truck.Id);
                if (order<0) return null;
                var told=ai.Orders[order];
                if (told.Kind==Directive.Move) ReportMove(truck,tick,told.Point);
                return told;
            }
            // A squad boards at the yard, and the driver sets out with it.
            void Pickup()
            {
                field=new Battlefield(flat);
                for (int i=0;town==null || town.Contains(field.Size.Center) || Vector2.Distance(town.Center,home)<250;i++) town=new Town(field,i);
                town=new Town(field,town.Index);
                desk=new CommandPost();
                ai=field.Planner(new Force(-1,home,"Test",0),towns:new[]{town});
                squad=desk.Units[Register(desk,field,Role.Line,home,1).Id];
                truck=desk.Units[Register(desk,field,Role.Hauler,home+Vector2.up*15,1).Id];
                ai.Think(desk,1,false);
                Require(ai.Orders.Exists(d=>d.Group==squad.Id && d.Kind==Directive.Board),"No ride to a quiet town");
            }
            Vector2 Leave()
            {
                Pickup();
                squad.Riding=truck;
                Require(Told(41) is { Kind:Directive.Move } trip && town.Contains(trip.Point),"The driver did not take the squad to its street");
                return truck.Destination;
            }
            bool Seen(Vector2 at) => (gun-at).magnitude<Person.RifleRange && field.ClearView(gun,1.6f,at,1.4f);
            // The truck comes to a halt facing the way it came. Its men land up to twelve metres behind its middle.
            bool Exposed(Vector2 stop,Vector2 from)
            {
                var back=(from-stop).normalized;
                var across=Vector2.Perpendicular(back);
                return Seen(stop) || Seen(stop+back*9) || Seen(stop+back*9+across*4) || Seen(stop+back*9-across*4);
            }

            Pickup();
            squad.Boarding=truck;
            squad.ApplyOrder(new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Board,Pause=OrderPause.Boarding },truck.Position);
            Require(!Told(41).HasValue,"Driver abandoned casualty care on a quiet road");
            truck.UnderFire=true;
            Require(Told(141) is { Kind:Directive.Move } escape && escape.Point!=truck.Position,
                "Driver waited under fire for a squad treating a casualty");

            var street=Leave();
            var crossing=(truck.Position+street)*.5f;
            Require(Told(141,crossing) is { Kind:Directive.Move,Evade:null } detour && detour.Point!=street,
                "Loaded truck kept driving through the gun");
            truck.Position=Vector2.MoveTowards(truck.Position,truck.Destination,4);
            Require(!Told(241,field.Size.Mirror(home)).HasValue,"A fleeting all-clear reversed a safe detour");
            truck.Position=truck.Destination;
            truck.EnRoute=false;
            Require(Told(341) is { Kind:Directive.Move,Evade:null } onward && town.Contains(onward.Point),
                "Loaded truck never left its bend for the street");
            // Two houses hide the street and the road there from a gun on the flank, not the ground beside them.
            var back=(home-street).normalized;
            gun=street+Vector2.Perpendicular(back)*100;
            flat.props=new Vale.Prop[2];
            for (int i=0;i<2;i++)
            {
                var hidden=street+back*(i*40);
                var house=Vector2.MoveTowards(hidden,gun,15);
                flat.props[i]=new Vale.Prop { model="Farm",x=(int)house.x,z=(int)house.y,size=1,radius=3.6f };
            }
            Require(Leave()==street && !Seen(street) && Exposed(street,home),"No street with a view of the tailgate only");
            truck.Position=Vector2.MoveTowards(street,home,160);
            Require(Told(241,gun) is { Kind:Directive.Move } other && !Exposed(other.Point,truck.Position) &&
                Vector2.Distance(other.Point,town.Center)<250,"The driver kept to a place where his men get out in front of a gun");

            // On the way he comes into view of somebody himself. The men stay aboard until he is out of it.
            gun=Vector2.MoveTowards(truck.Position,truck.Destination,90);
            Require(Told(361,gun) is { Kind:Directive.Move } away && !Exposed(away.Point,truck.Position),"The men got out in front of the gun, or the driver went on towards it");
            truck.Position=Vector2.MoveTowards(truck.Position,truck.Destination,20);
            Require(!Told(401,gun).HasValue,"The men got out before the driver had left the gun's view");
            truck.Position=truck.Destination;
            truck.EnRoute=false;
            Require(Told(441,gun) is { Kind:Directive.Unload },"The squad stayed aboard out of sight");

            // Two squads take longer than ten seconds. The driver himself says when he is done, and that there was no room.
            void Report(OrderDetails order,OrderReply reply=OrderReply.Acknowledged)
            {
                truck.ApplyOrder(order,truck.Position);
                truck.Acknowledged=++truck.Issued;
                truck.Reply=reply;
            }
            Report(new OrderDetails { Kind=Intent.Hold,OrderedAt=441,Purpose=MovePurpose.Unload });
            Require(!Told(681,gun).HasValue,"The driver drove off while his men were getting out");
            Report(default);
            truck.ReportedAt=721;
            ai.Think(desk,721,false);
            Require(!ai.Orders.Exists(d=>d.Group==truck.Id),"The driver looked for more room before the squad had answered");
            Report(default,OrderReply.Unreachable);
            Require(Told(761,gun) is { Kind:Directive.Move } room && (room.Point-truck.Position).magnitude>8 && !Exposed(room.Point,truck.Position),
                "The driver gave up with the squad still aboard");

            // In its seats the squad already hears its block, and nobody tells it twice once it walks there.
            truck.Position=truck.Destination;
            truck.EnRoute=false;
            Require(Told(961,gun) is { Kind:Directive.Unload },"The driver did not let them out where there is room");
            int word=ai.Orders.FindIndex(d=>d.Group==squad.Id);
            Require(word>=0 && town.Contains(ai.Orders[word].Point),"The squad was let out without a word where to go");
            ReportMove(squad,961,ai.Orders[word].Point);
            squad.Riding=null;
            Told(1041,gun);
            Require(!ai.Orders.Exists(d=>d.Group==squad.Id),"The squad was sent off a second time on its first steps");
        }

        // A truck that has let one squad out is there for the next, whatever happens to it in between: for squads
        // still walking, then for the one due at the yard. With nobody to fetch it drives round the quiet town that
        // one squad holds, and only then it hauls stores.
        static void NextRide()
        {
            var flat=CheckTerrain.Flat();
            var field=new Battlefield(flat);
            var home=flat.home;
            var cost=ControlHistory.Costs(field);
            for (int next=0;next<5;next++)
            {
                bool catching=next==4, walking=next==0, repair=next==3, due=next==1 || repair;
                var towns=new Town[5];
                for (int i=0;i<towns.Length;i++) (towns[i]=new Town(field,i)).MapApproaches(field,cost);
                // Somebody has looked at the crossroads, nobody is there, and that is where the plan wants its first pair.
                var centre=System.Array.Find(towns,t=>t.Contains(field.Size.Center));
                TownChecks.Witness(centre,-1,1);
                var ground=new ControlHistory(field.Width/ControlHistory.Cell,field.Height/ControlHistory.Cell);
                var desk=new CommandPost();
                var own=new Force(-1,home,"Test",0);
                var survey=field.Survey();
                var ai=new Commander(own,survey,towns:towns) { HeldGround=ground,PreferredTown=centre.Index };
                var truck=desk.Units[Register(desk,field,Role.Hauler,home+Vector2.up*15,1,reserve:100).Id];
                var squads=new Section[3];
                for (int i=0;i<2;i++) squads[i]=Register(desk,field,Role.Line,home+Vector2.right*i*4,1);
                string heard="";
                // Everybody reports, and does what the desk then asks of him.
                void Review(int tick,Vector2? gun=null)
                {
                    ground.Seeds.Clear();
                    foreach (var g in desk.Units)
                    {
                        g.ReportedAt=tick;
                        ground.Presence(cost,g.Position,Skirmish.PresenceReach,true);
                    }
                    ground.Survey(cost,ref ground.Seeds);
                    truck.Contact=gun.HasValue;
                    if (gun is Vector2 at) desk.Receive(new Sighting(501,tick,"Contact",at,Vector2.left,Role.Line),tick);
                    ai.Think(desk,tick,false);
                    foreach (var d in ai.Orders)
                    {
                        if (d.Group<0) continue;
                        var g=desk.Units[d.Group];
                        if (d.Kind==Directive.Board) g.Riding=truck;
                        else if (d.Kind==Directive.Move) ReportMove(g,tick,d.Point);
                        if (g!=truck) continue;
                        heard+=d.Reason+"; ";
                        if (d.Kind!=Directive.Unload) continue;
                        g.ApplyOrder(new OrderDetails { Kind=Intent.Hold,OrderedAt=tick,Purpose=MovePurpose.Unload },g.Position);
                        g.Acknowledged=++g.Issued;
                    }
                }
                void Drive(float distance)
                {
                    truck.Position=Vector2.MoveTowards(truck.Position,truck.Destination,distance);
                    truck.EnRoute=truck.Position!=truck.Destination;
                }
                Section stopped=null;
                if (repair)
                {
                    stopped=Register(desk,field,Role.Hauler,home+Vector2.right*180,0);
                    stopped.Leader.Crew.Disabled=true;
                    ReportAt(desk,stopped,stopped.Position,1);
                    own.Supplies=stopped.RepairCost;
                }
                if (catching)
                {
                    // The truck becomes free after the march starts. Its last roll call
                    // still says parked when the order to pick the squad up goes out.
                    truck.Busy=true;
                    Review(1);
                    var march=desk.Units[squads[0].Id];
                    Require(march.EnRoute,"No opening march to meet");
                    var way=(march.Destination-march.Position).normalized;
                    var other=desk.Units[squads[1].Id];
                    other.Position=other.Destination;
                    other.EnRoute=false;
                    march.Position=march.Destination-way*320;
                    truck.Position=march.Position-way*30;
                    truck.Busy=false;
                    Review(101);
                    var meet=truck.Destination;
                    Require(truck.EnRoute && Vector2.Dot(way,meet-march.Position)>0 &&
                        ai.Orders.Exists(d=>d.Group==truck.Id && d.Reason=="Pick up "+march.Call) &&
                        !ai.Orders.Exists(d=>d.Group==march.Id),"The pickup missed the march or halted it before the truck left");
                    march.Position+=way*5;
                    truck.Position=march.Position+way*3;
                    Review(201);
                    Require(truck.Destination==meet && march.EnRoute && !ai.Orders.Exists(d=>d.Group==march.Id || d.Group==truck.Id),
                        "A passing truck stopped the march or changed course");
                    Drive(1000);
                    march.Position=meet+way*5;
                    Review(301);
                    Require(truck.EnRoute && Vector2.Dot(way,truck.Destination-march.Position)>0 &&
                        !ai.Orders.Exists(d=>d.Group==march.Id),"A missed stop called the march back");
                    Drive(1000);
                    ai.NeedsPickupStop=v=>v==truck;
                    Review(401);
                    Require(march.EnRoute && !ai.Orders.Exists(d=>d.Group==march.Id),"A braking driver halted the march");
                    ai.NeedsPickupStop=null;
                    Review(501);
                    Require(ai.Orders.Exists(d=>d.Kind==Directive.Board && d.Group==march.Id),"The parked truck never collected the squad");
                    continue;
                }
                Review(1);
                Review(41);
                Drive(1000);
                Review(2001);
                Require(heard=="Carry troops to "+centre.Name+"; Unload; ","The opening truck did something else: "+heard);
                squads[2]=Register(desk,field,Role.Line,home+Vector2.right*8,2002);
                // The next two come in while it still stands at the crossroads.
                for (int i=0;walking && i<2;i++) Register(desk,field,Role.Line,home+Vector2.right*i*4,2002);
                if (due) own.Queue.Add(new Production(own,own.Depot) { Role=Role.Line,Left=500 });
                Review(2041);

                // The first two are where they were sent, each alone in its quarter, one of them low on rounds. The third is nearly there.
                void Arrive(int tick)
                {
                    for (int i=0;i<2;i++) ReportAt(desk,squads[i],desk.Units[squads[i].Id].Destination,tick);
                    var last=desk.Units[squads[2].Id];
                    last.Position=Vector2.MoveTowards(last.Destination,home,40);
                    // A town changes hands once one squad stands in it and the ground all round it is friendly.
                    foreach (var t in towns)
                        if (System.Array.Exists(squads,q=>t.Contains(desk.Units[q.Id].Destination)) &&
                            t.OpenEdge(ground,t.Center,field.Width/ControlHistory.Cell,new System.Collections.Generic.List<Vector2>())==null)
                            while (t.Owner==0) t.Advance(false,true);
                }
                foreach (var person in squads[0].People) person.Ammo=1;
                squads[0].Reserve=0;
                Arrive(2080);
                truck.ApplyOrder(default,truck.Position);
                heard="";
                Review(2081);
                Drive(150);
                if (repair)
                {
                    // The near side is open to people but has no room for the truck.
                    var near=Vector2.MoveTowards(stopped.Position,truck.Position,own.TruckReach-2);
                    survey.Routes.Stand(new Routes.Strip(near,Vector2.right,Vector2.one*4));
                    Review(2401);
                    Require(ai.Orders.Exists(d=>d.Group==truck.Id && d.Purpose==MovePurpose.Service &&
                        Vector2.Distance(d.Point,stopped.Position)<=own.TruckReach &&
                        survey.Routes.Reachable(truck.Position,d.Point,Travel.Wheel)),
                        "An empty trip back for future recruits kept the truck from a breakdown: "+heard);
                    continue;
                }
                // Somebody turns up on the road home, and is gone again later.
                var gun=Vector2.MoveTowards(truck.Position,truck.Destination,90);
                Review(2201,gun);
                Review(2241,gun);
                Require(heard=="Return for the next squad; Pull back out of fire; ","The driver did not wait out of sight on his way back: "+heard);
                for (int tick=2601;tick<=7001 && !heard.Contains("stores") && !heard.Contains("Carry");tick+=400)
                {
                    Drive(1000);
                    Arrive(tick-1);
                    Review(tick);
                }
                if (walking) Require(heard.Contains("Pick up ") && heard.Contains("Carry troops to "),"The driver forgot the squads that were still walking: "+heard);
                else if (due) Require(!heard.Contains("stores") && heard.EndsWith("Return for the next squad; "),"The driver was not there for the squad due at the yard: "+heard);
                else Require(heard.IndexOf("Patrol ") is >=0 and var round && heard.IndexOf("Deliver stores")>round,
                    "With nobody to fetch, the driver went round no quiet town, or hauled stores before that: "+heard);
            }
        }

        // In Conquest two more squads come up to the last stop he holds. Each waits in a house of its own there while one is free
        // and else out in the open, and it makes no difference whether they walk or a truck lets them out.
        static void MusterHouse()
        {
            var flat=CheckTerrain.Flat();
            var field=new Battlefield(flat);
            var home=flat.home;
            const int leg=10*Production.TicksPerSecond;
            (Direction first,Direction second,Vector2 stop) Told(int houses,bool ride)
            {
                var desk=new CommandPost();
                for (int i=0;i<4;i++) Register(desk,field,Role.Line,home,1);
                desk.BaseReport(1,field.Size.Mirror(home),true,1,main:true);
                var buildings=new List<Structure>();
                var ai=field.Planner(new Force(-1,home,"Test",0),buildings);
                int tick=1;
                void Review()
                {
                    tick+=leg;
                    ai.ReviewWithFreshReports(desk,tick,planEconomy:false);
                }
                for (int i=0;i<90 && ai.Secured==0;i++)
                {
                    Review();
                    foreach (var d in ai.Orders) if (d.Group>=0) desk.Units[d.Group].Position=d.Point;
                }
                Require(ai.Secured==1,"Nobody took the first stop");
                var stop=ai.Operations[0].Objective;
                for (int i=0;i<houses;i++)
                    buildings.Add(new Structure(i,"Farm","Farm",stop+Vector2.up*(i*30-15),0,3.7f,new Routes(),home));

                var truck=ride ? desk.Units[Register(desk,field,Role.Hauler,home+Vector2.up*15,tick).Id] : null;
                var squads=new Group[2];
                for (int i=0;i<2;i++) squads[i]=desk.Units[Register(desk,field,Role.Line,home+Vector2.right*i*4,tick).Id];
                Review();
                if (ride)
                {
                    foreach (var squad in squads)
                    {
                        Require(ai.Orders.Exists(d=>d.Group==squad.Id && d.Kind==Directive.Board),"A squad was not taken along to the last stop");
                        squad.Riding=truck;
                    }
                    Review();
                    int way=ai.Orders.FindIndex(d=>d.Group==truck.Id && d.Kind==Directive.Move);
                    Require(way>=0,"The driver did not set out for the last stop");
                    truck.Position=ai.Orders[way].Point;
                    Review();
                    Require(ai.Orders.Exists(d=>d.Group==truck.Id && d.Kind==Directive.Unload),"The driver did not let them out at the last stop");
                }
                Direction Word(Group squad)
                {
                    var told=ai.Orders.FindAll(d=>d.Group==squad.Id);
                    Require(told.Count==1,$"{squad.Call} got {told.Count} orders {(ride ? "off the truck" : "on foot")} with {houses} houses free");
                    return told[0];
                }
                return (Word(squads[0]),Word(squads[1]),stop);
            }
            for (int houses=0;houses<=2;houses++)
                foreach (bool ride in new[]{false,true})
                {
                    var (first,second,stop)=Told(houses,ride);
                    string how=$"{(ride ? "off the truck" : "on foot")} with {houses} houses free: {first.Reason}, {second.Reason}";
                    int inside=0;
                    foreach (var told in new[]{first,second})
                        if (told.Kind==Directive.Garrison) ++inside;
                        else Require(told.Kind==Directive.Move && told.Point==stop,"A squad without a house does not wait at the last stop, "+how);
                    Require(inside==houses,$"{inside} squads wait in a house, "+how);
                    Require(inside<2 || first.Building!=second.Building,"Two squads were sent into one house, "+how);
                }
        }

        // A machine gun that keeps moving covers what it sees and nothing behind the houses. A squad that has lost half its people
        // goes back past it behind a house, and stays where it is while the gun has the way in view.
        static void HiddenWayBack(Battlefield field)
        {
            int hidden=0, open=0;
            float wide=new Sighting(501,1,"Contact",default,Vector2.left,Role.Guard).Coverage+30;
            // Once with the gun behind the house, once out in front of it, both too far off to hold the way back by being there.
            foreach (var house in field.Structures)
            foreach (int stand in new[]{60,-120})
            {
                var away=(house.Center-house.Door).normalized;
                Vector2 gun=house.Center+away*stand, pass=house.Center-away*30, along=Vector2.Perpendicular(away)*wide;
                if (house.Id%12!=0 || !Structure.Enterable(house.Model) || !field.Size.Inside(gun+away*20) || !field.Size.Inside(pass+along) || !field.Size.Inside(pass-along)) continue;
                var own=new Force(-1,pass-along,"Test",0);
                var desk=new CommandPost();
                var ai=field.Planner(own);
                var team=Register(desk,field,Role.Line,pass+along,1);
                void Review(int tick,Vector2 seen)
                {
                    ReportAt(desk,team,pass+along,tick);
                    desk.Receive(new Sighting(501,tick,"Contact",seen,Vector2.left,Role.Guard),tick);
                    ai.Think(desk,tick,false);
                }
                Review(2,gun+away*20);
                for (int i=team.People.Length/2;i<team.People.Length;i++) team.People[i].Health=Condition.Dead;
                Review(402,gun);
                bool seen=field.ClearView(gun,1.6f,pass,1.4f,.5f), left=ai.Orders.Exists(d=>d.Group==team.Id && d.Reason=="Recover and resupply");
                if (seen) ++open;
                else ++hidden;
                Require(left!=seen,$"A hurt squad {(left ? "went past a gun in the open" : "stayed because of a gun that cannot see the way back")} at {house.Name} {house.Center}");
            }
            Require(hidden>0 && open>0,$"{hidden} ways back hidden from the gun, {open} in its view");
        }

        // A driver finishes the job he has, and hands stores over where no known gun can reach him.
        static void KeptDelivery(Vale vale,Battlefield field)
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var at=game.Map.Size.Center;
            var home=at-Vector2.right*220;
            var own=new Force(-1,home,"Test",0);
            var desk=new CommandPost();
            var ai=game.Resident.Opponent(own);
            var late=Register(desk,game.Map,Role.Line,at-Vector2.up*45,1);
            var first=Register(desk,game.Map,Role.Line,at+Vector2.up*45,1,reserve:0);
            var truck=Register(desk,game.Map,Role.Hauler,home,1,reserve:200);
            bool Sent(Section squad,int tick)
            {
                foreach (var team in new[]{late,first}) ReportAt(desk,team,team.Position,tick);
                desk.Units[truck.Id].ReportedAt=tick;
                ai.Think(desk,tick,false);
                return ai.Orders.Exists(d=>d.Group==truck.Id && (d.Point-squad.Position).sqrMagnitude<=own.TruckReach*own.TruckReach);
            }
            Require(Sent(first,2),"No driver left for the squad without a reserve");
            ReportMove(desk.Units[truck.Id],2,first.Position);
            desk.Units[truck.Id].Position=Vector2.MoveTowards(home,first.Position,60);
            late.Reserve=0;
            Require(!Sent(late,302),"A second squad in the same need took a driver off his delivery");
            desk.Units[truck.Id].Reply=OrderReply.HeldUp;
            Require(!Sent(late,402) && ai.OnRun(truck.Id),"A brief traffic hold-up cancelled a delivery still making progress");
            desk.Units[truck.Id].Reply=OrderReply.Acknowledged;
            foreach (var member in late.People) member.Ammo=0;
            Require(Sent(late,602),"A driver topped up one squad while another had nothing left to fire");

            // The squad is just outside rifle range, but the front of a parked truck would be in it.
            desk=new CommandPost();
            ai=game.Resident.Opponent(own);
            var waiting=Register(desk,game.Map,Role.Line,at,1,reserve:0);
            var driver=Register(desk,game.Map,Role.Hauler,home,1,reserve:200);
            var gun=at+Vector2.right*(Person.RifleRange+1);
            desk.Receive(new Sighting(501,2,"Contact",gun,Vector2.left,Role.Line),2);
            ai.Think(desk,2,false);
            Require(ai.Orders.Exists(d=>d.Group==driver.Id && Vector2.Distance(d.Point,waiting.Position)<=own.TruckReach &&
                d.Point.x<at.x),"The truck did not pull up on the sheltered side of the squad");

            // Somebody shoots at a garrison from the far side of its house.
            int houses=0, met=0;
            foreach (var house in field.Structures)
            {
                var enemy=house.Center+(house.Center-house.Door).normalized*60;
                if (house.Id%6!=0 || !Structure.Enterable(house.Model) || !field.Size.Inside(enemy)) continue;
                ++houses;
                own=new Force(-1,vale.home,"Test",0);
                desk=new CommandPost();
                ai=field.Planner(own);
                var guard=Register(desk,field,Role.Line,house.Center,1,reserve:0);
                var record=desk.Units[Register(desk,field,Role.Hauler,vale.home,1,reserve:200).Id];
                void Review(int tick,bool contact)
                {
                    ReportAt(desk,guard,house.Center,tick);
                    record.ReportedAt=tick;
                    if (contact) desk.Receive(new Sighting(501,tick,"Contact",enemy,Vector2.left,Role.Line),tick);
                    ai.Think(desk,tick,false);
                }
                Review(2,true);
                if (!ai.Orders.Exists(d=>d.Group==record.Id && d.Reason=="Deliver stores")) continue;
                var stop=ai.Orders.Find(d=>d.Group==record.Id).Point;
                Require((stop-enemy).sqrMagnitude>=Person.RifleRange*Person.RifleRange || !field.ClearView(enemy,1.6f,stop,1.4f,.5f),
                    $"A driver was sent to {stop} for {house.Name} at {house.Center}, in view of {enemy}");
                // Some go round the shooter first. This is about the last leg.
                if ((stop-guard.Position).sqrMagnitude>own.TruckReach*own.TruckReach) continue;
                ++met;
                // The contact fades and comes back while he drives. The place is as good as before.
                ReportMove(record,2,stop);
                record.Position=Vector2.MoveTowards(vale.home,stop,40);
                foreach (var (tick,contact) in new[]{(402,false),(702,true),(1102,false)})
                {
                    Review(tick,contact);
                    Require(!ai.Orders.Exists(d=>d.Group==record.Id),$"A driver was turned round between two spots beside {house.Name}");
                }
            }
            Debug.Log($"Deliveries: {met} of {houses} houses reached directly, out of sight of a shooter on the far side");
            Require(met*2>houses,$"Drivers reached only {met} of {houses} houses under fire from one side");
        }

        static void ServiceRounds(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            var ai=field.Planner(own);
            var work=new Assignment { Type=Works.Bunker,Side=-1,Start=home+Vector2.up*60 };
            own.Works.Add(work);
            own.Works.Add(new Assignment { Type=Works.Bunkhouse,Side=-1,Start=home+Vector2.up*30 });
            var injury=Register(reports,field,Role.Line,home+Vector2.right*70,1,Condition.Injured);
            var fallen=Register(reports,field,Role.Line,home+Vector2.up*80,1,Condition.Dead);
            // Their squads have stood by them quietly since.
            ai.Think(reports,1,false);
            ReportAt(reports,injury,injury.Position,401);
            ReportAt(reports,fallen,fallen.Position,401);
            var low=Register(reports,field,Role.Guard,home+Vector2.right*90,401,reserve:0);
            var ambulance=Register(reports,field,Role.Ambulance,home,401);
            var medic=Register(reports,field,Role.Medic,home,401);
            var truck=Register(reports,field,Role.Hauler,home,401);
            var spare=Register(reports,field,Role.Hauler,home+Vector2.left*15,401);
            var held=Register(reports,field,Role.Hauler,low.Position-Vector2.right*20,400);
            held.Accepted.Kind=Intent.Hold;
            held.LastOrder=held.LastReceived=reports.Units[held.Id].Issued=1;
            reports.ReportNow(401,held);
            bool Sent(Section team,Vector2 point,float radius=1) =>
                ai.Orders.Exists(d=>d.Group==team.Id && Vector2.Distance(point,d.Point)<radius);
            ai.Think(reports,401,false);
            Require(!ai.Orders.Exists(d=>d.Group==held.Id),"service dispatcher diverted a held truck");
            Require(Sent(ambulance,injury.People[0].Position) && Sent(medic,fallen.People[0].Position),
                "Recovery and field care did not split the calls");
            Require(Sent(truck,low.Position) && !ai.Orders.Exists(d=>d.Group==spare.Id),
                "Reserve refill duplicated or ignored");
            Require(!ai.Orders.Exists(d=>d.Group<0),"An urgent service pass spent resources");

            var record=reports.Units[truck.Id];
            record.Issued++;
            ai.Think(reports,501,false);
            Require(!ai.Orders.Exists(d=>d.Group>=ambulance.Id),"Repeated pending or recent service order");
            truck.LastReceived=truck.LastOrder=record.Issued;
            truck.Accepted=new OrderDetails { Kind=Intent.Move,OrderedAt=401 };
            truck.Respond("Delivery delayed",OrderReply.Unreachable);
            reports.ReportNow(601,truck);
            ai.Think(reports,601,false);
            Require(Sent(spare,low.Position) && !Sent(truck,low.Position),"Failed delivery was not reassigned");

            var depot=new Site { Type=Works.Depot,Position=home+Vector2.up*48,Side=-1,Ammo=200,Reported=200,ReportedAt=901 };
            own.Sites.Add(depot);
            truck.Reserve=0;
            truck.Respond("Ready");
            reports.ReportNow(901,truck);
            own.Works.Clear();
            ai.Think(reports,901,false);
            Require(Sent(truck,depot.Position,20) && !Sent(spare,low.Position) &&
                !ai.Orders.Exists(d=>d.Group==ambulance.Id || d.Group==medic.Id),
                "Ignored stocked depot or dispatched to stale work or reports");
        }

        static void ReportedLoads(Vale vale,Battlefield field,Role role)
        {
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            own.Depot.Ammo=200;
            var desk=new CommandPost();
            var ai=field.Planner(own);
            var team=Register(desk,field,Role.AntiArmor,home+Vector2.up*80,1);
            var carrier=Register(desk,field,role,home+Vector2.right*90,1);
            // Park behind HQ. A spawn inside it can put the wreck close enough to make the handover unsafe.
            var truck=Register(desk,field,Role.Hauler,home-Vector2.up*(own.Depot.Plan.Radius+3),1);
            own.Sites.Add(new Site { Type=Works.Depot,Side=-1,Position=carrier.Position,Ammo=200,Reported=0 });
            // A point with less than one usable refill must not cancel the dispatch.
            own.Sites.Add(new Site { Type=Works.Depot,Side=-1,Position=team.Position,Ammo=200,Reported=team.Stats.RoundCost-1 });
            // Full shared stores must not hide an empty lead or an empty carrier.
            team.People[0].BlastAmmo=carrier.People[0].Ammo=0;
            desk.ReportNow(2,team,carrier);
            ai.Think(desk,2,false);
            Require(ai.Orders.Exists(d=>d.Group==truck.Id && (d.Point-team.Position).sqrMagnitude<1) &&
                !ai.Orders.Exists(d=>d.Group==team.Id) &&
                ai.Orders.Exists(d=>d.Group==carrier.Id && (d.Point-home).sqrMagnitude<20*20),
                "Empty lead or carrier mistaken for available cargo support");
            carrier.People[0].Ammo=carrier.Stats.StoresFor(carrier.Equipment);
            ai.Think(desk,302,false);
            Require(ai.Orders.Exists(d=>d.Group==carrier.Id && d.Reason=="Recover and resupply"),
                "Unreported refill interrupted recovery");
            desk.ReportNow(303,carrier);
            ai.Think(desk,303,false);
            Require(!ai.Orders.Exists(d=>d.Group==carrier.Id),"Carrier immediately reversed its return");
            desk.ReportNow(603,team,carrier,truck);
            ai.Think(desk,603,false);
            Require(ai.Orders.Exists(d=>d.Group==carrier.Id && d.Reason.StartsWith("Support ")),
                "Restocked carrier did not rejoin");

            team.People[0].BlastAmmo=team.Stats.StoresFor(team.Equipment);
            carrier.People[0].Ammo=0;
            desk.ReportNow(803,team,carrier,truck);
            ai.Think(desk,803,false);
            Require(ai.Orders.Exists(d=>d.Group==truck.Id && (d.Point-carrier.Position).sqrMagnitude is >=36 and <100) &&
                !ai.Orders.Exists(d=>d.Group==carrier.Id),"Delivery missed the empty carrier or sent it away");

            truck.Leader.Health=Condition.Dead;
            carrier.Leader.Ammo=carrier.Stats.StoresFor(carrier.Equipment);
            desk.ReportNow(1003,truck,carrier);
            ai.Think(desk,1003,false);
            team.Leader.BlastAmmo=0;
            desk.ReportNow(1203,team);
            ai.Think(desk,1203,false);
            Require(ai.Orders.Exists(d=>d.Group==carrier.Id && (d.Point-team.Position).sqrMagnitude<1),
                role+" failed to supply the empty launcher after the truck was lost");
        }

        static void InterruptedReturn()
        {
            var field=new Battlefield(CheckTerrain.Flat());
            var front=field.Size.Center;
            var own=new Force(-1,front-Vector2.right*400,"Yard",0,Faction.Union);
            var desk=new CommandPost();
            var ai=field.Planner(own);
            var team=Register(desk,field,Role.IFV,front,1,reserve:100);
            team.Leader.Injuries=team.Durability*2/3;
            desk.ReportNow(2,team);
            ai.Think(desk,2,false);
            var g=desk.Units[team.Id];
            var order=ai.Orders.Single(d=>d.Group==g.Id);
            Require(order.Reason=="Return for repairs","Damaged carrier stayed on combat duty");
            ReportMove(g,2,order.Point);
            void Review(int tick,Vector2 enemy)
            {
                desk.Receive(new Sighting(501,tick,"Road",enemy,Vector2.left,Role.Line),tick);
                ai.ReviewWithFreshReports(desk,tick,false);
            }
            var road=(front+own.Yard)*.5f;
            Review(102,road);
            Require(ai.Orders.Any(d=>d.Group==g.Id && d.Evade==true),"Lost the repair order when its road closed");
            var paused=g.Details;
            paused.Pause=OrderPause.RoadClosed;
            g.ApplyOrder(paused,order.Point);
            g.EnRoute=false;
            g.Reply=OrderReply.HeldUp;
            var dry=Register(desk,field,Role.Line,front+Vector2.up*80,302,reserve:0);
            foreach (var member in dry.People) member.Ammo=0;
            desk.ReportNow(302,dry);
            Review(302,road);
            Require(!ai.OnRun(g.Id) && !ai.Orders.Any(d=>d.Group==g.Id),"Interrupted repair gave way to combat or freight");
            own.Supplies=0;
            Review(342,front+Vector2.right*400);
            Require(ai.Orders.Any(d=>d.Group==g.Id && d.Evade==false && d.Point==order.Point),
                "The first clear road did not release the same repair order");
        }

        static void LocalRecovery(Vale vale,Battlefield field)
        {
            var at=vale.home+Vector2.right*90;
            // Compare the same casualty reports with a working provider and after its loss.
            foreach (var provider in new[]{Works.Depot,Works.Outpost,Works.Bunkhouse})
            {
                var own=new Force(-1,vale.home,"Test",0) { Personnel=6 };
                var desk=new CommandPost();
                var ai=field.Planner(own);
                var post=new Site { Type=provider,Side=-1,Position=at,Ammo=120,Reported=120 };
                own.Sites.Add(post);
                bool repair=provider==Works.Depot;
                var team=Register(desk,field,repair ? Role.Tank : Role.Line,at,1);
                if (repair) team.Leader.Injuries=team.Durability/2;
                else for (int i=team.People.Length/2;i<team.People.Length;i++)
                {
                    team.People[i].Health=Condition.Dead;
                    team.LocalReports[i]=new PersonReport(team.People[i],2);
                }
                desk.ReportNow(2,team);
                ai.Think(desk,2,false);
                Require(!ai.Orders.Exists(d=>d.Group==team.Id),"Abandoned local recovery at "+provider);
                post.Lost=true;
                desk.ReportNow(202,team);
                ai.Think(desk,202,false);
                Require(ai.Orders.Exists(d=>d.Group==team.Id && (d.Point-vale.home).sqrMagnitude<30*30 &&
                    d.Reason==(repair ? "Return for repairs" : "Recover and resupply")),
                    "No fallback after losing "+provider);
            }

            var force=new Force(-1,vale.home,"Test",0);
            var reports=new CommandPost();
            var commander=field.Planner(force);
            var vehicle=Register(reports,field,Role.IFV,at,1);
            var truck=Register(reports,field,Role.Hauler,at+Vector2.up*8,1,reserve:100);
            void Review(int tick,int damage)
            {
                vehicle.Leader.Injuries=damage;
                reports.ReportNow(tick,vehicle,truck);
                commander.Think(reports,tick,false);
            }
            Review(2,vehicle.Durability/2);
            Require(!commander.Orders.Exists(d=>d.Group==vehicle.Id),"Abandoned repairs beside loaded truck");
            Review(202,1);
            Require(!commander.Orders.Exists(d=>d.Group==vehicle.Id),"Interrupted the last repair");
            Review(402,0);
            Require(commander.Orders.Exists(d=>d.Group==vehicle.Id && d.Reason.StartsWith("Support ")),
                "Repaired vehicle did not return to duty");
            // With all but one of its crew hurt it takes that one longer to have anything to show. It stays for that as well.
            for (int seat=1;seat<vehicle.CrewSize;seat++) vehicle.Leader.Crew.Wound(seat);
            int shown=602+Laws.RepairSetup+Mathf.CeilToInt(Laws.RepairSeconds(false,1)*Production.TicksPerSecond);
            for (int tick=602;tick<shown+100;tick+=100)
            {
                Review(Mathf.Min(tick,shown),vehicle.Durability/2);
                Require(!commander.Orders.Exists(d=>d.Group==vehicle.Id),$"Left the truck {(tick-602)/20} s into a repair that takes {(shown-602)/20f:F1} s");
            }
            for (int seat=1;seat<vehicle.CrewSize;seat++) vehicle.Leader.Crew.Treat();
            Review(1002,0);
            // Nobody mends anything beside a truck that has stopped for good.
            truck.Leader.Crew.Disabled=true;
            Review(1302,vehicle.Durability-1);
            Require(commander.Orders.Exists(d=>d.Group==vehicle.Id && d.Reason=="Return for repairs" &&
                (d.Point-vale.home).sqrMagnitude<30*30),"Waited for repairs beside a truck that cannot drive");

            // Nor is anybody treated beside an ambulance that has. The squad walks on to the yard.
            var flat=CheckTerrain.Flat();
            var survey=new Battlefield(flat);
            var front=survey.Size.Center;
            foreach (bool runs in new[]{true,false})
            {
                var desk=new CommandPost();
                var ai=survey.Planner(new Force(-1,flat.home,"Test",0),towns:new[]{new Town(survey,0)});
                var hurt=Register(desk,survey,Role.Line,front,1);
                for (int i=0;i<4;i++)
                {
                    hurt.People[i].Health=Condition.Injured;
                    hurt.LocalReports[i]=new PersonReport(hurt.People[i],2);
                }
                var ambulance=Register(desk,survey,Role.Ambulance,front+Vector2.right*40,1);
                ambulance.Leader.Crew.Disabled=!runs;
                desk.ReportNow(2,hurt,ambulance);
                ai.Think(desk,2,false);
                Require(ai.Orders.Exists(d=>d.Group==hurt.Id && d.Reason=="Recover and resupply" &&
                    Vector2.Distance(d.Point,ambulance.Position)<Skirmish.AmbulanceReach==runs),
                    runs ? "A hurt squad passed the ambulance behind its town" : "A hurt squad was sent to an ambulance that cannot drive");
            }
        }

        // A hurt squad goes to the nearest place that can help it, and on from there while somebody else still can.
        static void MadeUp()
        {
            var flat=CheckTerrain.Flat();
            var field=new Battlefield(flat);
            var front=field.Size.Center;
            Vector2 Back(float metres) => front-Vector2.right*metres;
            var own=new Force(-1,Back(420),"Yard",0) { Personnel=12 };
            var desk=new CommandPost();
            var ai=field.Planner(own,towns:new[]{new Town(field,0)});
            var team=Register(desk,field,Role.Line,front,1);
            var ambulance=Register(desk,field,Role.Ambulance,Back(120),1);
            var truck=Register(desk,field,Role.Hauler,Back(300),1,reserve:100);
            var low=Register(desk,field,Role.Guard,front+Vector2.up*60,1,reserve:0);
            // Its shelves are empty: it looks after wounded, but nobody joins a squad there.
            var outpost=new Site { Type=Works.Outpost,Side=-1,Position=Back(210) };
            own.Sites.Add(outpost);
            // Enough for another squad, or for the people who are missing in this one.
            own.Supplies=own.UnitCost(Role.Line)+team.Stats.ReplacementCostFor(own.Faction);
            var g=desk.Units[team.Id];
            void Lose(int dead,int injured)
            {
                foreach (var p in team.People)
                    p.Health=p.Slot<dead ? Condition.Dead : p.Slot<dead+injured ? Condition.Injured : Condition.Fit;
            }
            void Review(int tick,Vector2 at,bool marching)
            {
                var goal=g.Destination;
                ReportAt(desk,team,at,tick);
                if (marching) g.ApplyOrder(g.Details,goal);
                g.EnRoute=marching;
                desk.ReportNow(tick,ambulance,truck,low);
                ai.Think(desk,tick);
            }
            Direction? Order(Section section)
            {
                int i=ai.Orders.FindIndex(d=>d.Group==section.Id);
                return i<0 ? null : ai.Orders[i];
            }
            bool Buys() => ai.Orders.Exists(d=>d.Kind==Directive.Recruit);
            Lose(3,1);
            Review(2,front,false);
            Require(Order(team) is { Reason: "Recover and resupply" } first &&
                Vector2.Distance(first.Point,ambulance.Position)<Skirmish.AmbulanceReach,"A hurt squad passed the ambulance on its way back");
            var treatment=ai.Orders.Find(d=>d.Group==team.Id).Point;
            ReportMove(g,2,treatment);
            var march=g.Details;
            var shelter=march;
            shelter.Pause=OrderPause.Outgunned;
            g.ApplyOrder(shelter,Back(20));
            g.Reply=OrderReply.HeldUp;
            ai.ReviewWithFreshReports(desk,202,false);
            Require(!Order(team).HasValue,"A recovery order was repeated on the way to cover");
            g.EnRoute=false;
            ai.ReviewWithFreshReports(desk,302,false);
            Require(!Order(team).HasValue,"The same recovery order sent a squad back out of cover");
            g.ApplyOrder(march,treatment);

            // Nobody is hurt any more, but half of them are missing. New people come with the truck.
            Lose(3,0);
            Review(402,g.Destination,false);
            Require(Order(team) is { Reason: "Recover and resupply" } next &&
                Vector2.Distance(next.Point,truck.Position)<own.TruckReach,"A squad with half its people went back to duty past a truck that brings new ones");
            ReportMove(g,402,ai.Orders.Find(d=>d.Group==team.Id).Point);
            foreach (int tick in new[]{602,1002})
            {
                Review(tick,Back(200),true);
                Require(!Order(team).HasValue,"A squad was judged at an outpost it only marched past");
                Require(!Order(truck).HasValue,"The truck left while a squad was on its way to it");
                Require(!Buys(),"The stores for the people of a hurt squad went on another one");
            }
            Lose(1,0);
            Review(1202,g.Destination,false);
            Require(!Order(team).HasValue && !Order(truck).HasValue,"The squad or the truck left before the last man had joined");
            Lose(0,0);
            Review(1242,g.Position,false);
            // On the truck or on foot, whichever is quicker from there.
            Require(Order(team) is { Kind: Directive.Board } || Order(team) is { Kind: Directive.Move, Reason: "Secure town" },
                "A squad that was complete again did not go back to its town at once");
            Require(Buys(),"Stores were kept back for a squad that was complete again");

            // On its next way back the outpost it comes past gets its stores.
            Lose(4,0);
            Review(2002,front,false);
            ReportMove(g,2002,ai.Orders.Find(d=>d.Group==team.Id).Point);
            outpost.Reported=100;
            Review(2402,Back(200),true);
            Require(Order(team) is { Reason: "Recover and resupply" } near &&
                Vector2.Distance(near.Point,outpost.Position)<own.ResupplyReach,"A hurt squad marched past a place that could help it");

            // A house stands between a squad and the truck. It walks round it.
            var foundry=Vale.Load(District.Foundry);
            var streets=new Battlefield(foundry);
            bool Hides(Vector2 from,Vector2 parked)
            {
                var way=(from-parked).normalized;
                for (int i=0;i<4;i++,way=Vector2.Perpendicular(way))
                    if (!streets.Routes.NearestReachable(from,parked+way*8,Travel.Foot,out var beside,2) ||
                        (beside-parked).sqrMagnitude is <36 or >=100 || streets.Routes.OpenSegment(from,beside,Travel.Foot)) return false;
                return true;
            }
            (Vector2 from,Vector2 parked)? pair=null;
            for (int i=0;i<4000 && pair==null;i++)
            {
                var from=streets.Size.Center+new Vector2(Mathf.Cos(i*2.4f),Mathf.Sin(i*2.4f))*(i*.05f);
                var parked=from+new Vector2(Mathf.Cos(i*.7f),Mathf.Sin(i*.7f))*60;
                if (streets.Routes.Free(from,Travel.Foot) && streets.Routes.Free(parked,Travel.Wheel) && Hides(from,parked)) pair=(from,parked);
            }
            Require(pair.HasValue,"No house between two streets");
            desk=new CommandPost();
            ai=streets.Planner(new Force(-1,foundry.home,"Yard",0) { Personnel=12 });
            team=Register(desk,streets,Role.Line,pair.Value.from,1);
            truck=Register(desk,streets,Role.Hauler,pair.Value.parked,1,reserve:100);
            Lose(3,0);
            ReportAt(desk,team,pair.Value.from,2);
            desk.ReportNow(2,truck);
            ai.Think(desk,2,false);
            Require(Order(team) is { } round && Vector2.Distance(round.Point,truck.Position)<own.TruckReach,"A squad walked past the truck behind the next house");
        }

        // On its way back a hurt squad keeps the spot and the road it was given while both are good. It hears nothing
        // more until it is there, or until something has changed.
        static void WayBack()
        {
            var flat=CheckTerrain.Flat();
            var field=new Battlefield(flat);
            var front=field.Size.Center;
            Vector2 Back(float metres,float aside=0) => front+new Vector2(-metres,aside);
            var own=new Force(-1,Back(420),"Yard",0) { Personnel=12 };
            CommandPost desk=null;
            Commander ai=null;
            Section team=null;
            void Stage()
            {
                desk=new CommandPost();
                ai=field.Planner(own,towns:new[]{new Town(field,0)});
            }
            Section Worn(Vector2 at,int tick)
            {
                var squad=Register(desk,field,Role.Line,at,tick);
                for (int i=squad.People.Length/2;i<squad.People.Length;i++) squad.People[i].Health=Condition.Dead;
                ReportAt(desk,squad,at,tick);
                return squad;
            }
            void Hurt(int tick) => team=Worn(front,tick);
            // Everybody reports. The squad has walked this far, or stands where it was sent.
            Direction Review(int tick,Vector2 at,params Section[] others)
            {
                field.Routes.NewTick(tick);
                var g=desk.Units[team.Id];
                var goal=g.Destination;
                bool walking=g.Issued>0 && at!=goal;
                ReportAt(desk,team,at,tick);
                if (walking) g.ApplyOrder(g.Details,goal);
                g.EnRoute=walking;
                foreach (var other in others) desk.Receive(new RollCall(other,tick),tick);
                ai.Think(desk,tick,false);
                return ai.Orders.Find(d=>d.Group==team.Id);
            }
            bool Sent(Direction order,Vector2 to,float reach) =>
                order.Reason=="Recover and resupply" && Vector2.Distance(order.Point,to)<reach;

            // Somebody stands at the spot beside the truck already, so the squad forms up a few metres from them.
            Stage();
            Hurt(1);
            var truck=Register(desk,field,Role.Hauler,Back(300),1,reserve:100);
            var spot=Review(2,front,truck);
            Require(Sent(spot,truck.Position,own.TruckReach),"A hurt squad walked past a truck that brings new people");
            ReportMove(desk.Units[team.Id],2,spot.Point+Vector2.up*9);
            foreach (var (tick,at) in new[]{(402,Back(100)),(802,Back(250,-80)),(1202,desk.Units[team.Id].Destination)})
            {
                Require(Review(tick,at,truck).Reason==null,"A squad on its way to a truck was sent there again after "+(at-front).magnitude+" m");
                Require(!ai.Orders.Exists(d=>d.Group==truck.Id),"The truck left before the squad on its way to it was made up");
            }
            truck.Leader.Crew.Disabled=true;
            Require(Sent(Review(1602,team.Position,truck),own.Yard,30),"A hurt squad stayed beside a truck that brings nobody any more");

            // One truck and several hurt squads: each gets a side of its own. Where every side is taken, the next squad
            // waits a little further off until one is free.
            Stage();
            Hurt(1);
            truck=Register(desk,field,Role.Hauler,Back(300),1,reserve:100);
            var first=Worn(spot.Point,1);
            var side=Review(2,front,truck,first);
            Require(Sent(side,truck.Position,own.TruckReach) && Vector2.Distance(side.Point,spot.Point)>8,"Two hurt squads were sent to the same side of a truck");
            Vector2 near=spot.Point-truck.Position, across=Vector2.Perpendicular(near);
            var crowd=new[]{truck,first,Worn(truck.Position+across,41),Worn(truck.Position-near,41),Worn(truck.Position-across,41)};
            var aside=truck.Position+(side.Point-truck.Position)*2;
            ReportMove(desk.Units[team.Id],2,aside);
            Require(Review(402,aside,crowd).Reason==null,"A squad waiting for its turn at a truck was sent where another one stands");
            var done=Array.Find(crowd,s=>Vector2.Distance(s.Position,side.Point)<1);
            foreach (var person in done.People) person.Health=Condition.Fit;
            ReportAt(desk,done,front,801);
            Require(Sent(Review(802,aside,crowd),side.Point,1),"A squad waited beside a truck for ever, although there was room at it again");

            // A truck with a squad aboard is gone in a moment. The one further back stays.
            Stage();
            var fresh=Register(desk,field,Role.Line,Back(104),1);
            truck=Register(desk,field,Role.Hauler,Back(100),1,reserve:100);
            ai.Think(desk,2,false);
            Require(ai.Orders.Exists(d=>d.Group==fresh.Id && d.Kind==Directive.Board),"A fresh squad did not take the truck beside it");
            desk.Units[fresh.Id].Riding=desk.Units[truck.Id];
            var parked=Register(desk,field,Role.Hauler,Back(180),41,reserve:100);
            Hurt(41);
            Require(Sent(Review(42,front,truck,parked),parked.Position,own.TruckReach),"A hurt squad was sent to a truck that was about to leave");

            // Who stands beside a squad that is being made up, and can't help it, goes to those who ask for them.
            void Parked(int dead,int hurt,Role? helps,params Role[] idle)
            {
                Stage();
                team=Register(desk,field,Role.Line,front,1);
                foreach (var p in team.People)
                    p.Health=p.Slot<dead ? Condition.Dead : p.Slot<dead+hurt ? Condition.Injured : Condition.Fit;
                ReportAt(desk,team,front,1);
                var helper=helps is Role role ? new[]{Register(desk,field,role,Back(300),1,reserve:100)} : new Section[0];
                var order=Review(2,front,helper);
                var place=order.Point;
                Require(Sent(order,helper.Length>0 ? helper[0].Position : own.Yard,30),$"A squad with {dead} dead and {hurt} hurt did not go back");
                ReportMove(desk.Units[team.Id],2,place);
                // An ambulance drives up to a casualty once it has been quiet there for a while.
                var down=Register(desk,field,Role.Line,place-Vector2.up*150,41,Condition.Unable);
                Review(42,Vector2.Lerp(front,place,.1f),helper);
                var away=(place-(helper.Length>0 ? helper[0].Position : own.Yard)).normalized;
                var parked=Array.ConvertAll(idle,kind=>Register(desk,field,kind,
                    place+away*8+Vector2.Perpendicular(away)*(kind==Role.Ambulance ? 5 : -5),401,reserve:100));
                var dry=Register(desk,field,Role.Guard,place+Vector2.up*150,401,reserve:0);
                desk.ReportNow(402,down);
                Review(402,place,helper);
                foreach (var car in parked)
                {
                    var job=ai.Orders.Find(d=>d.Group==car.Id);
                    Require(Vector2.Distance(job.Point,(car.Role==Role.Ambulance ? down : dry).Position)<own.TruckReach,
                        $"{car.Role} waited beside a squad it could not help: {job.Reason} {job.Point-place}");
                }
                foreach (var car in helper) Require(!ai.Orders.Exists(d=>d.Group==car.Id),car.Role+" left a squad that counted on it");
            }
            Parked(3,0,Role.Hauler,Role.Ambulance,Role.Hauler);
            Parked(0,4,Role.Ambulance,Role.Hauler);
            Parked(3,0,null,Role.Hauler);

            // A machine gun covers the way home. The squad stays where it is until the gun has probably left the reach it had
            // there, and is then sent home.
            Stage();
            own.Known=new KnownFire(field,own,desk);
            for (int i=0;i<9;i++) Register(desk,field,Role.Line,Back(420,20*i-80),1);
            Hurt(1);
            Sighting Gun(int tick,float side) => new(501,tick,"Gun",Back(210,side*40),Vector2.right,Role.Guard);
            var watching=Gun(2,1);
            desk.Receive(watching,2);
            int faded=2;
            Direction homeward;
            for (;;faded+=200)
            {
                desk.Expire(faded);
                homeward=Review(faded,front);
                if (Laws.ReportChance(watching,faded,watching.Coverage)<=.5f) break;
                Require(homeward.Reason==null,$"A hurt squad was sent down a road a gun was covering, {faded/Production.TicksPerSecond} s after the report");
            }
            Require(Sent(homeward,own.Yard,30),$"A hurt squad still waited {faded/Production.TicksPerSecond} s after the report for a gun that had probably gone");
            ReportMove(desk.Units[team.Id],faded,homeward.Point);
            // On its way the gun shows itself again, then moves across the road. The order stands. The road leads round either place.
            var onWay=Vector2.Lerp(front,homeward.Point,.15f);
            for (int i=1;i<=6;i++)
            {
                int tick=faded+i*200;
                desk.Receive(Gun(tick,i<4 ? 1 : -1),tick);
                Require(Review(tick,onWay).Reason==null,"A squad on its way round a gun was sent another way on every review");
            }
            foreach (int flank in new[]{1,-1})
            {
                float left=RoundIt(field,own,Role.Line,onWay,homeward.Point,Gun(1,flank));
                Require(left<=.5f,$"A squad on its way home did not go round a gun {(flank>0 ? "beside its road" : "that had moved across it")}: {left:P0} of the loss on the straight way");
            }
            own.Known=null;

            // On its way home for the next squad a truck waits for the hurt one that was sent to it, then goes on.
            Stage();
            own.Queue.Add(new Production(own,own.Depot) { Role=Role.Line,Left=500 });
            fresh=Register(desk,field,Role.Line,Back(304),1);
            truck=Register(desk,field,Role.Hauler,Back(300),1,reserve:100);
            var driver=desk.Units[truck.Id];
            string Told(int tick,Vector2 at)
            {
                ReportAt(desk,truck,at,tick);
                desk.Units[fresh.Id].ReportedAt=tick;
                ai.Think(desk,tick,false);
                var d=ai.Orders.Find(o=>o.Group==truck.Id);
                if (d.Kind==Directive.Move) ReportMove(driver,tick,d.Point);
                return d.Reason;
            }
            Told(2,Back(300));
            desk.Units[fresh.Id].Riding=driver;
            string carry=Told(42,Back(300)), unload=Told(442,driver.Destination);
            desk.Units[fresh.Id].Riding=null;
            // It got out at the front, too far off for the truck to fetch it again on its way home.
            ReportAt(desk,fresh,front,842);
            string home=Told(842,driver.Destination);
            var halt=Vector2.Lerp(driver.Position,own.Yard,.4f);
            Require(unload=="Unload" && home=="Return for the next squad" && Told(1242,halt)==home,$"The truck did not go home for the next squad: {carry}, {unload}, {home}");
            // Its losses are reported at the front, a long way from this truck.
            Hurt(1242);
            Review(1243,front,truck);
            ReportAt(desk,truck,halt,1641);
            Require(Sent(Review(1642,halt+Vector2.up*60,truck),halt,own.TruckReach),"A hurt squad walked past the truck on its way home");
            ReportMove(desk.Units[team.Id],1642,ai.Orders.Find(d=>d.Group==team.Id).Point);
            Review(2042,halt+Vector2.up*30,truck);
            Require(!ai.Orders.Exists(d=>d.Group==truck.Id),"The truck left the hurt squad that was on its way to it: "+ai.Orders.Find(d=>d.Group==truck.Id).Reason);
            foreach (var person in team.People) person.Health=Condition.Fit;
            Review(2442,desk.Units[team.Id].Destination,truck);
            Review(3242,team.Position,truck);
            Require(ai.Orders.Exists(d=>d.Group==truck.Id && d.Reason==home),"The truck did not go on once the squad was made up");
        }

        static void StagedDelivery(Vale vale,Battlefield field)
        {
            var home=vale.home;
            foreach (bool stalled in new[]{false,true})
            {
                var own=new Force(-1,home,"Test",0);
                own.Depot.Ammo=200;
                var desk=new CommandPost();
                var ai=field.Planner(own);
                var fight=home+(own.Size.Center-home).normalized*180;
                var tank=Register(desk,field,Role.Tank,fight,1);
                var truck=Register(desk,field,Role.Hauler,home,1,reserve:100);
                tank.Leader.Ammo=0;
                void Review(int tick)
                {
                    desk.ReportNow(tick,tank,truck);
                    desk.Receive(new Sighting(501,tick,"Contact",fight,Vector2.left,Role.Line),tick);
                    ai.Think(desk,tick,false);
                }
                Review(2);
                var stop=ai.Orders.Find(d=>d.Group==truck.Id);
                Require(stop.Group==truck.Id && Vector2.Distance(stop.Point,tank.Position)>own.TruckReach &&
                    !ai.Orders.Exists(d=>d.Group==tank.Id),"An empty tank left before the driver staged");
                truck.Leader.Position=stop.Point;
                Review(202);
                var delivery=ai.Orders.Find(d=>d.Group==truck.Id);
                Require(delivery.Group==truck.Id && !ai.Orders.Exists(d=>d.Group==tank.Id) &&
                    ai.picture.OutOfSight(delivery.Point),"The driver failed to reach a sheltered stop before calling the tank");
                truck.Leader.Position=delivery.Point;
                Review(402);
                var meet=ai.Orders.Find(d=>d.Group==tank.Id);
                Require(ai.Orders.Exists(d=>d.Group==tank.Id) && Vector2.Distance(meet.Point,truck.Position)<=own.TruckReach &&
                    !ai.Orders.Exists(d=>d.Group==truck.Id),"The tank waited beyond the parked truck's transfer range");
                if (!stalled)
                {
                    tank.Leader.Position=meet.Point;
                    Review(602);
                    Require(!ai.Orders.Exists(d=>d.Group==truck.Id || d.Group==tank.Id),"The rendezvous moved during transfer");
                    tank.Leader.Ammo=tank.Stats.StoresFor(tank.Equipment);
                }
                Review(402+900); // Count the failed meeting from the parked truck’s arrival.
                Require(ai.Orders.Exists(d=>d.Group==tank.Id && Vector2.Distance(d.Point,home)<own.ResupplyReach &&
                    d.Reason=="Recover and resupply")==stalled,"Truck arrival masked a failed transfer or a refill");
            }
        }

        static void ServiceBudget(Vale vale,Battlefield field,Town[] towns=null)
        {
            const int tick=12*60*20;
            var home=vale.home;
            var own=new Force(-1,home,"Test",0){ Personnel=50 };
            own.Sites.Add(new Site { Type=Works.Bunkhouse,Side=-1,Position=home });
            own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=home+Vector2.right*40 });
            // Leave enough for medics but one supply short of the truck.
            own.Supplies=own.UnitCost(Role.Hauler)-1;
            Require(own.Supplies>=own.UnitCost(Role.Medic),"No cheaper alternative to the supply truck");
            var desk=new CommandPost();
            foreach (var role in new[]{Role.Line,towns==null ? Role.Line : Role.AntiArmor,Role.Guard,
                Role.Medic,Role.Tank,own.LightTransport})
                Register(desk,field,role,home,tick);
            // Nothing is missing but the truck. For towns that takes an IFV as well, against a headquarters a mortar crew.
            Register(desk,field,towns!=null ? Role.IFV : Role.Mortar,home,tick);
            Register(desk,field,Role.Line,home+Vector2.right*90,tick,Condition.Injured,0);
            Reinforce(desk,field,own,tick,Role.Line,Role.Guard,Role.AntiArmor);
            own.Inbound.Fleet=3;
            own.Works.Add(new Assignment { Type=Works.Bunker,Side=-1,Start=home+Vector2.up*50 });
            own.Works.Add(new Assignment { Type=Works.Outpost,Side=-1,Start=home+Vector2.right*70 });
            var ai=field.Planner(own,towns:towns);
            bool Wants(Role role)=>ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role);
            ai.Think(desk,tick);
            Require(!ai.Orders.Exists(d=>d.Kind is Directive.Recruit or Directive.Build or Directive.Line or Directive.ExpandFleet),
                "Spent the service reserve on a cheaper role");
            ++own.Supplies;
            ai.Think(desk,tick);
            Require(Wants(Role.Hauler),"Field shortage did not precede optional vehicle purchases");
            own.Supplies=300;
            void Queue()
            {
                own.Queue.Add(new Production(own,own.Depot) { Role=Role.Hauler,Left=60 });
                ai.Think(desk,tick);
            }
            Queue();
            if (towns!=null)
            {
                Require(Wants(Role.Hauler),"One queued truck counted as both");
                Queue();
            }
            Require(Wants(Role.Ambulance),"Queued transport counted twice or remote care ignored");
            ai.PurchaseResult(Role.Ambulance,"Blocked",tick);
            ai.Think(desk,tick);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit && Profile.Retired(d.Role)),"Blocked purchase requested a retired unit");
            // Stores for the next squad are there, its people aren't.
            own.Personnel=Blueprint.Of(Works.Bunkhouse).Staff;
            own.Supplies=1000;
            own.Works.Clear();
            ai.Think(desk,tick);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Build && d.Type==Works.Bunkhouse) &&
                !ai.Orders.Exists(d=>d.Kind==Directive.Recruit),
                "Service growth: "+string.Join(", ",ai.Orders.ConvertAll(d=>d.Reason)));
            own.Count=desk.Units.Count;
            ai.Think(desk,tick+300);
            Require(!Wants(Role.Ambulance),"Expired reports or finished work triggered support");
        }

        static void ObjectiveCosts(Vale vale,Battlefield field)
        {
            const int tick=2701;
            var home=vale.home;
            var near=home+Vector2.right*90;
            var other=home-Vector2.right*100;
            var ground=Causeway(field,home,near,other);
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            for (int i=0;i<5;++i)
            {
                var team=new Section(i,-1,Role.Line,"Team "+i,home,-1,field,100*i);
                reports.Register(team);
                reports.ReportNow(tick,team);
            }
            reports.BaseReport(0,near,true,tick);
            reports.BaseReport(1,other,true,tick);
            Commander Start()
            {
                var ai=new Commander(own,ground);
                ai.Think(reports,tick);
                return ai;
            }
            bool Chose(Commander ai,Vector2 point) => ai.Operations.Count>0 && ai.Operations[^1].Objective==point;

            // Two minutes old: he has more likely left than stayed.
            reports.Receive(new Sighting(42,tick-2400,"Test",near,Vector2.left,Role.Line),tick);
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
            var stalled=new Commander(own,ground);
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

        static void LocalObjectives(Vale vale,Battlefield field,bool diggerNear)
        {
            var home=vale.home;
            var far=FieldSize.Standard.Mirror(home);
            var reports=new CommandPost();
            var own=new Force(-1,home,"Test",0) { Supplies=400, Personnel=40 };
            for (int i=0;i<3;++i) Register(reports,field,Role.Line,home,1);
            reports.BaseReport(0,far,true,1,main:true);
            var structures=new System.Collections.Generic.List<Structure>();
            var ai=field.Planner(own,structures);
            ai.Think(reports,1);
            var pair=ai.Orders.FindAll(d=>d.Reason=="Form up");
            // The pair should form up on the approach to the first checkpoint.
            float way=Vector2.Distance(home,far);
            Require(pair.Count==2 && pair.TrueForAll(d=>Vector2.Distance(d.Point,home)<.2f*way),
                $"Known main base bypassed the first checkpoint: form-up {string.Join(", ",pair.ConvertAll(d=>Vector2.Distance(d.Point,home).ToString("F0")))} m from home, base {way:F0} m");
            foreach (var d in pair) reports.Units[d.Group].Position=d.Point;
            var local=pair[0].Point+Vector2.Perpendicular((far-home).normalized)*20;
            reports.Receive(new Sighting(42,201,"Test",local,Vector2.left,Role.Line),201);
            ai.Think(reports,201);
            Require(ai.Orders.Exists(d=>d.Reason=="Contest nearby ground" && d.Point==local),
                "Walked past a current report");
            reports.Receive(new Sighting(42,301,"Test",local+Vector2.right*15,Vector2.left,Role.Line),301);
            ai.Think(reports,301);
            Require(!ai.Orders.Exists(d=>d.Reason=="Contest nearby ground" && d.Point!=local),
                "A moving contact changed the commitment");
            void Refresh(int tick) => ai.ReviewWithFreshReports(reports,tick,planEconomy:true);
            Refresh(1001);
            var advance=ai.Orders.FindAll(d=>d.Reason=="Attack");
            Require(advance.Count==2,"Expired report blocked checkpoint progress");
            foreach (var d in advance) reports.Units[d.Group].Position=d.Point;
            Refresh(1201);
            Refresh(1301);
            var post=ai.Orders.Find(d=>d.Kind==Directive.Build && d.Type==Works.Outpost);
            Require(post.Kind==Directive.Build && Vector2.Distance(post.Point,advance[0].Point)<25,
                "No local construction order after arrival");
            var job=new Assignment { Type=post.Type,Side=own.Side,Start=post.Point };
            own.AddWork(job);
            ai.Placed(true);
            // With the digger beside it the post stands in half a minute, and the attack waits for that. It doesn't wait for one
            // still at home.
            Register(reports,field,Role.Mole,diggerNear ? post.Point+Vector2.right*12 : home,1);
            Refresh(1701);
            if (!diggerNear)
            {
                Require(ai.Secured==1,"The attack stood waiting for a digger that was still at home");
                return;
            }
            Require(ai.Secured==0,"Placement counted as finished construction");
            own.Works.Remove(job);
            var roads=new Routes();
            CompleteOutpost(own,structures,post.Point,roads);
            Refresh(1801);
            Require(ai.Secured==1 && ai.Attacks==2,"Completed stop did not release the next leg");
            var nearby=new Structure(1,"Bunker","Nearby",advance[0].Point+Vector2.right*20,
                0,3,roads,home){BuiltBy=1};
            structures.Add(nearby);
            Refresh(2001);
            Require(ai.Orders.Exists(d=>d.Reason=="Contest nearby ground" && d.Point==nearby.Door),
                "Walked past a nearby player structure");
        }

        // While squads march to a stop, recruits leave the price of its post in store. Once they are called away
        // it is free again.
        static void PostKeptBack(Vale vale,Battlefield field)
        {
            Profile Recruited(float stores,bool called)
            {
                var own=new Force(-1,vale.home,"Test",0) { Supplies=stores, Personnel=40 };
                var reports=new CommandPost();
                var teams=new Section[3];
                for (int i=0;i<teams.Length;++i)
                    reports.Register(teams[i]=new Section(i,-1,Role.Line,"Test "+i,vale.home,-1,field,i*100));
                reports.ReportNow(1,teams);
                reports.BaseReport(0,FieldSize.Standard.Mirror(vale.home),true,1,main:true);
                var ai=field.Planner(own);
                ai.Think(reports,1);
                Require(ai.attack.Stop && ai.attack.Squads.Count>0,"Nobody set out for the first stop");
                if (called)
                {
                    foreach (var g in reports.Units) g.Busy=true;
                    ai.ReviewWithFreshReports(reports,101,planEconomy:false);
                }
                Require(ai.attack.Squads.Count>0!=called && ai.attack.Arrived<0,"Expected "+(called ? "no attack" : "squads on the march"));
                ai.ReviewWithFreshReports(reports,201,planEconomy:true);
                return ai.Orders.Find(d=>d.Kind==Directive.Recruit).Stats;
            }
            int post=Blueprint.Of(Works.Outpost).Cost;
            foreach (bool called in new[]{false,true})
            {
                int price=Recruited(2000,called).CostFor(default), enough=price+(called ? 0 : post);
                Require(Recruited(enough,called)!=null,$"{enough} in store bought nobody for {price}, called away: {called}");
                Require(Recruited(enough-1,called)==null,$"{enough-1} in store bought a unit for {price}, called away: {called}");
            }
        }

        // The way round a base keeps out of sight of whoever may stand there, and goes no further out than the hour asks.
        static void WayRoundByNight()
        {
            var flat=CheckTerrain.Flat(District.Foundry);
            var game=new Skirmish(flat);
            var target=Vector2.MoveTowards(flat.home,game.Map.Size.Center,250);
            float Round(float hour)
            {
                int tick=Mathf.RoundToInt(Vale.SecondOf(flat.Id,hour)*Production.TicksPerSecond);
                var reports=new CommandPost();
                for (int i=0;i<4;++i) Register(reports,game.Map,Role.Line,flat.home,tick);
                reports.BaseReport(0,target,true,tick,main:true);
                var ai=game.Map.Planner(new Force(-1,flat.home,"Test",0));
                ai.Think(reports,tick);
                Require(ai.attack.Flanking,"Expected a way round at "+hour);
                var way=ai.attack.FlankWay-target;
                var flank=ai.attack;
                var holder=reports.Units[flank.Holding];
                var lead=reports.Units[flank.Turning];
                var assembly=flank.Goals[holder.Id];
                Require(assembly!=flank.FirePost,"Exposed the fire group before the flank set out");
                holder.Position=assembly;
                lead.Position=flank.FlankWay;
                ai.ReviewWithFreshReports(reports,tick+201,false);
                Require(flank.Phase==0 && ai.Orders.Exists(d=>d.Group==holder.Id && d.Point==flank.FirePost),
                    "Left the fire group behind until every squad finished the turn");
                lead.Position=flat.home;
                ai.ReviewWithFreshReports(reports,tick+402,false);
                Require(flank.Goals[holder.Id]==flank.FirePost,"A delayed flank recalled its covering fire");
                var eye=new Section(1,1,Role.Line,"Watch",target,-1,game.Map,0).Leader;
                eye.Facing=way.normalized;
                bool Sees(float share)
                {
                    var man=new Section(2,-1,Role.Line,"Round",target+way*share,-1,game.Map,0).Leader;
                    man.Position=man.Previous=target+way*share;
                    man.Stance=Stance.Stand;
                    return new Look(eye,tick).Sees(game.Map,man,false);
                }
                Require(!Sees(1.05f) && Sees(.9f),$"The way round at {hour} runs {way.magnitude:F0} m out");
                return way.magnitude;
            }
            Require(Round(0)<Round(12),"By night the way round was as long as by day");
        }

        // A pair on its way takes on a forward base beside the road. A headquarters is an attack of its own,
        // whichever army's it is.
        static void BasesOnTheWay(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var far=FieldSize.Standard.Mirror(home);
            foreach (bool main in new[]{false,true})
            {
                var reports=new CommandPost();
                for (int i=0;i<5;++i) Register(reports,field,Role.Line,home,1);
                reports.BaseReport(1,far,true,1,main:true);
                var ai=field.Planner(new Force(-1,home,"Test",0));
                ai.Think(reports,1);
                var pair=ai.Orders.FindAll(d=>d.Reason=="Form up");
                foreach (var d in pair) reports.Units[d.Group].Position=d.Point;
                var beside=pair[0].Point+Vector2.Perpendicular((far-home).normalized)*20;
                reports.BaseReport(2,beside,true,201,main);
                ai.Think(reports,201);
                Require(ai.Orders.Exists(d=>d.Reason=="Contest nearby ground" && d.Point==beside)!=main,
                    main ? "A pair on its way turned aside for a headquarters" : "A pair walked past a reported forward base");
            }
        }

        static void ContestedCheckpoint()
        {
            const int seed=89,contact=10000;
            // The reported contact contests this stop. ContestedProgression
            // exercises a live opponent with its own orders and timing.
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard(),seed);
            var own=game.Rival;
            // Start with enough for the first trip and a guard at home.
            for (int i=0;i<3;i++)
            {
                own.Personnel+=Profile.Roster[(int)Role.Line].Personnel;
                own.Supplies+=own.UnitCost(Role.Line);
                string error=game.Deploy(own,Role.Line,out _);
                Require(error==null,"Could not muster checkpoint groups: "+error);
            }
            var ai=game.Resident;
            var ops=ai.Operations;
            var desk=game.ResidentDesk;
            game.Tick();
            Require(ops.Count>0 && ops[0].Kind==Approach.Stop && desk.KnownBases.ContainsKey(0),
                "No opening checkpoint toward the known FOB");
            var blocked=ops[0].Objective;
            float span=Vector2.Distance(own.Yard,game.Company.Yard), closest=span;
            int heldAt=-1,retry=-1,reviews=0,guard=0,attempts=0,reached=-1;
            string abandoned=null,departure=null;
            string Positions()
            {
                var state=$"tick {game.Ticks}, retry {ops[retry].Objective}";
                foreach (var g in desk.Units)
                    if (g.Ready && g.Stats.Human)
                        state+=$" [{g.Id} {g.Role}{(ai.Committed(g.Id) ? "*" : "")} {Vector2.Distance(g.Position,own.Yard):F0}m {g.Position} to {g.Destination} {g.Activity}]";
                return state;
            }
            // Thrown back, he has four minutes to go round and hold his ground there, however long the first attempt took.
            int Deadline() => (ops[0].Failed ? ops[0].End/Production.TicksPerSecond+4*60 : 8*60)*Production.TicksPerSecond;
            while (game.Ticks<Deadline() && game.Winner==0 && ai.Secured==0)
            {
                // Keep the original stop contested through the next decision,
                // then let the sighting expire. The distant FOB gets no updates.
                if (retry<0 && game.Ticks%(5*Production.TicksPerSecond)==0)
                    desk.Receive(new Sighting(contact,game.Ticks,"Test",blocked,Vector2.right,Role.Line),game.Ticks);
                game.Tick();
                if (game.LastCommandTick!=game.Ticks || ai.Secured>0) continue;
                if (!ops[0].Failed)
                {
                    // A route failure before anyone reached the stop would
                    // also cause a retry, without exercising the contest.
                    if (heldAt<0 && desk.Contacts.ContainsKey(contact) && desk.Units.Exists(g=>
                        ai.Committed(g.Id) && g.Ready && !g.ActiveOrder && Vector2.Distance(g.Position,blocked)<30))
                        heldAt=game.Ticks;
                    continue;
                }
                // Track each new leg, including the one that actually secured the stop.
                for (int i=Math.Max(1,retry+1);i<ops.Count;i++)
                    if (ops[i].Kind==Approach.Stop && (ops[i].End<0 || !ops[i].Failed))
                    {
                        if (retry<0) Require(heldAt>=0 && desk.Contacts.ContainsKey(contact),
                            "First retry did not follow a hold at the contested checkpoint");
                        retry=i;
                        ++attempts;
                        Require(Vector2.Distance(blocked,ops[i].Objective)>30,
                            $"Returned to the same contested checkpoint on retry {attempts}");
                        break;
                    }
                if (retry<0 || ops[retry].End>=0) continue;
                int home=0;
                foreach (var s in game.Sections(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile || s.Role is not (Role.Line or Role.Guard)) continue;
                    if (!ai.Committed(s.Id))
                    {
                        if (Vector2.Distance(s.Position,own.Yard)<60) ++home;
                    }
                    else if (!desk.Contacts.ContainsKey(contact))
                        closest=Mathf.Min(closest,Vector2.Distance(s.Position,game.Company.Yard));
                }
                if (reached<0 && desk.Units.Exists(g=>ai.Committed(g.Id) && g.Ready && !g.EnRoute &&
                    Vector2.Distance(g.Position,ops[retry].Objective)<17)) reached=game.Ticks;
                departure??=Positions();
                if (home==0) abandoned??=Positions();
                guard=reviews==0 ? home : Mathf.Min(guard,home);
                ++reviews;
            }
            float shift=retry<0 ? 0 : Vector2.Distance(blocked,ops[retry].Objective);
            string result=$"Conquest seed {seed} at {game.Seconds:F0}s, retry moved {shift:F0} m, {reviews} reviews, "+
                $"{ai.Secured} stops, {span-closest:F0} m from home toward FOB after contact faded, minimum home groups {guard}";
            result+=$", {attempts} retries, first stop held at tick {heldAt}, failed at {ops[0].End}, base known {desk.KnownBases.ContainsKey(0)}";
            if (abandoned!=null) result+="; empty at "+abandoned;
            if (ai.Secured==0 && retry>=0) result+=$"; reached {reached}, left at "+departure+"; ended at "+Positions()+" "+FieldChecks.WorkTrace(game,own);
            Debug.Log(result);
            Require(retry>=0 && shift>30 && !ops[retry].Failed && ops[retry].End>=0 && ai.Secured>0 &&
                reviews>=2 && guard>0 && closest<span*.8f && desk.KnownBases.ContainsKey(0),result);
        }

        // Thrown back at the crossroads he passes them out of the rifles' reach, not on the same side in every match,
        // and his last stop is the flank on the side he passed.
        static void RoundALostStop(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var far=FieldSize.Standard.Mirror(home);
            const int leg=10*Production.TicksPerSecond;
            int Side(Vector2 p) => (far.x-home.x)*(p.y-home.y)>(far.y-home.y)*(p.x-home.x) ? 1 : -1;
            (Vector2 round,Vector2 last) March(int seed,Vector2? watched)
            {
                var reports=new CommandPost();
                for (int i=0;i<4;++i) Register(reports,field,Role.Line,home,1);
                reports.BaseReport(1,far,true,1,main:true);
                var ai=field.Planner(new Force(-1,home,"Test",0),seed:seed);
                var ops=ai.Operations;
                int tick=1;
                void Review(int elapsed,bool walk)
                {
                    if (walk) foreach (var d in ai.Orders) if (d.Group>=0) reports.Units[d.Group].Position=d.Point;
                    tick+=elapsed;
                    foreach (var g in reports.Units) g.ReportedAt=tick;
                    if (watched is Vector2 at && ops.Count==2) reports.Receive(new Sighting(900,tick,"Test",at,Vector2.left,Role.Line),tick);
                    ai.Think(reports,tick,planEconomy:false);
                }
                Vector2 Next(int count)
                {
                    for (int i=0;i<90 && ops.Count<count;i++) Review(leg,true);
                    Require(ops.Count==count && ops[^1].Kind==Approach.Stop,$"Seed {seed}: no stop {count} by {tick/Production.TicksPerSecond} s");
                    return ops[^1].Objective;
                }
                Next(1);
                var lost=Next(2);
                Review(leg,false);
                Review(1400,false);
                Require(ops[1].Failed && ai.Secured==1,"A pair that never moved still took the crossroads");
                var round=Next(3);
                Require(Vector2.Distance(round,lost)>Person.RifleRange,
                    $"Seed {seed}: went back to {Vector2.Distance(round,lost):F0} m from the crossroads that threw him back");
                return (round,Next(4));
            }
            bool left=false,right=false;
            for (int seed=1;seed<=8;seed++)
            {
                var (round,last)=March(seed,null);
                Require(Side(round)==Side(last),$"Seed {seed}: passed the crossroads on one side and went for the flank on the other");
                left|=Side(round)>0;
                right|=Side(round)<0;
                var (other,behind)=March(seed,round);
                Require(Side(other)==-Side(round) && Side(behind)==Side(other),
                    $"Seed {seed}: walked into a reported squad, or crossed the front to the far flank after going round it");
            }
            Require(left && right,"Every match he passes the crossroads on the same side");
            // On every map, from both yards, however the rivers bend his road: whoever passes a stop goes forward.
            foreach (District land in System.Enum.GetValues(typeof(District)))
            {
                var game=new Skirmish(Vale.Load(land),new MatchRules(BattleMode.Conquest),1);
                game.EnableDuel();
                for (int i=0;i<=10*Production.TicksPerSecond;i++) game.Tick();
                foreach (var (own,yard) in new[]{(game.Rival,game.Company.Yard),(game.Company,game.Rival.Yard)})
                {
                    var ai=game.Planner(own);
                    ai.Secured=1;
                    float front=Vector2.Distance(ai.Gathering,yard);
                    for (ai.stopRetries=1;ai.stopRetries<=2;++ai.stopRetries)
                    {
                        float at=Vector2.Distance(ai.NextStop(),yard);
                        Require(at<front,$"{land}, side {own.Side}: thrown back from the middle, he attacks a place {at-front:F0} m behind his own front");
                    }
                }
            }
        }

        // Somebody is in from the start: one squad, and the same one while its order is still on the radio. More of his men
        // in sight of the yard keep whoever is free nearby, but the attack goes on until they are taking it. Then everybody
        // comes who still gets there in time. Men far off bring nobody, and a base up front calls on those beside it.
        static void OwnYard(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var far=FieldSize.Standard.Mirror(home);
            var front=Vector2.Lerp(home,far,.4f);
            Vector2 Out(float metres) => Vector2.MoveTowards(home,far,metres);
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            const int guard=0, away=1, near=2, fresh=3;
            foreach (var at in new[]{home,front,Out(220)}) Register(reports,field,Role.Line,at,1);
            var ai=field.Planner(own);
            int tick=1, seen=900;
            bool Told(int group,string reason) => ai.Orders.Exists(d=>d.Group==group && d.Reason==reason);
            bool Called(int group) => Told(group,"Hold the line") || Told(group,"Defend the base");
            void Review(int elapsed)
            {
                tick+=elapsed;
                ai.ReviewWithFreshReports(reports,tick,planEconomy:false);
            }
            void Show(int men,Vector2 at)
            {
                for (int i=0;i<men;i++) reports.Receive(new Sighting(seen++,tick,"Test",at+Vector2.up*(i%6),Vector2.left,Role.Line),tick);
            }
            Review(0);
            Require(Called(guard) && !Called(away) && !Called(near),"Not exactly the squad at the yard stays there");
            ++reports.Units[guard].Issued;
            for (int i=0;i<4;i++)
            {
                Review(i==0 ? 700 : 5);
                Require(!Called(away) && !Called(near),"A second guard was called back while the first had its order on the radio");
            }
            reports.Units[guard].Acknowledged=reports.Units[guard].Issued;

            Register(reports,field,Role.Line,Out(150),tick);
            Show(24,Out(400));
            Review(700);
            Require(!Called(fresh),"Men who were seen four hundred metres off kept a squad at home");
            Show(24,Out(100));
            Review(200);
            Require(Called(fresh),"Two dozen men in front of the yard, and the free squad beside it wasn't called");
            Require(!Called(near) && !Called(away),"A squad was called out of the attack before the yard was being taken");
            own.Sites[0].Capture=.1f;
            Show(24,Out(40));
            Review(200);
            Require(Called(near),"They are taking the yard, and a squad a minute away wasn't called");
            Require(!Called(away),"A squad was called home for a fight that is over before it gets there");
            own.Sites[0].Capture=0;
            Review(700);
            Review(700);
            Require(!Called(near) && !Called(fresh),"More than one squad stayed at home when nobody was in sight any more");

            var post=new Site { Side=-1,Type=Works.ForwardBase,Position=front };
            own.Sites.Add(post);
            Review(700);
            post.Capture=.1f;
            Review(200);
            Require(Told(near,"Defend the base") && !Told(guard,"Defend the base"),"The guard left the yard for a base up front");

            // One behind the yard goes up to the others next and could be back within two minutes. That stops nobody: once
            // they are taking it, he is told as well. Whoever stands in the ring already stays there.
            own=new Force(-1,home,"Test",0);
            reports=new CommandPost();
            foreach (float metres in new[]{own.Sites[0].GuardReach-2,own.Sites[0].GuardReach+8,-95}) Register(reports,field,Role.Line,Out(metres),tick);
            ai=field.Planner(own);
            Review(0);
            own.Sites[0].Capture=.1f;
            Review(200);
            Require(!ai.Orders.Exists(d=>d.Group==0),"A squad that stood in the ring was sent somewhere else while they were taking the yard");
            for (int g=1;g<3;g++)
                Require(Told(g,"Defend the base"),$"They are taking the yard, and a free squad {(reports.Units[g].Position-home).magnitude:F0} m away wasn't told");
        }

        // Whoever was called home for the yard has the job until he is in: with the order on the radio, on the march and under
        // fire on the way, also when somebody else is nearer by then. No gun up front borrows him. Once he can't come any
        // more, the next is called.
        static void CalledHome(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var far=FieldSize.Standard.Mirror(home);
            Vector2 Out(float metres) => Vector2.MoveTowards(home,far,metres);
            var nest=new Structure(0,"MG Nest","Test",Out(240),0,3,new Routes(),home);
            var pit=new Structure(1,"MG Nest","Test",Out(30),0,3,new Routes(),home);
            foreach (string end in new[]{"lost","silent","held up","under a player's orders"})
            {
                var reports=new CommandPost();
                foreach (float metres in new[]{200f,240f}) Register(reports,field,Role.Line,Out(metres),1);
                var ai=field.Planner(new Force(-1,home,"Test",0));
                Group guard=reports.Units[0], other=reports.Units[1];
                int tick=1;
                bool Called(Group g) => ai.Orders.Exists(d=>d.Group==g.Id && d.Reason=="Hold the line");
                void Review(int elapsed)
                {
                    tick+=elapsed;
                    foreach (var g in reports.Units) if (end!="silent" || g!=guard || !guard.EnRoute || elapsed<CommandPost.Expiry) g.ReportedAt=tick;
                    ai.Think(reports,tick,planEconomy:false);
                }
                void Kept(string when)
                {
                    Require(!Called(other),"A second squad was called home while the first "+when);
                    Require(!ai.Orders.Exists(d=>d.Group==guard.Id && !d.Point.Equals(guard.Destination)),"The squad called home was sent somewhere else while it "+when);
                }
                Review(0);
                Require(Called(guard) && !Called(other),"Not exactly the nearest squad was called home");
                guard.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=1 },ai.Orders.Find(d=>d.Group==guard.Id).Point);
                ++guard.Issued;
                Review(5);
                Kept("had its order on the radio");
                other.Position=Out(100);
                Review(700);
                Kept("had its order on the radio, and the second was nearer");
                guard.Acknowledged=guard.Issued;
                guard.Reply=OrderReply.Acknowledged;
                guard.EnRoute=true;
                guard.Position=Out(150);
                Review(700);
                Kept("was on its way, and the second was nearer");
                other.Position=home;
                Review(700);
                Kept("was on its way, and the second passed through the yard");
                other.Position=Out(240);
                guard.LastFireReport=tick+700;
                Review(700);
                Kept("was under fire on its way");
                Require(!ai.CanSpare(guard,reports,tick,nest),"A gun up front borrowed the squad called home");
                Require(ai.CanSpare(guard,reports,tick,pit) && ai.CanSpare(other,reports,tick,nest),"A gun at the yard, or a squad with no job there, was refused");

                if (end=="lost") guard.Present=0;
                else if (end=="held up") guard.Reply=OrderReply.Unreachable;
                else if (end!="silent") ReportMove(guard,tick,Out(300));
                other.Position=Out(100);
                Review(CommandPost.Expiry);
                Require(Called(other),"Nobody else was called home when the first was "+end);
            }
        }

        // The squad it was driving to is gone. A tank out in front of everybody turns round for the last stop instead of driving
        // on to where that squad stood. One on its way in already is left alone.
        static void LoneTank(Vale vale,Battlefield field)
        {
            var home=vale.home;
            Vector2 Out(float share) => Vector2.Lerp(home,FieldSize.Standard.Mirror(home),share);
            foreach (bool outward in new[]{true,false})
            {
                var reports=new CommandPost();
                Register(reports,field,Role.Line,home,1);
                Register(reports,field,Role.Tank,Out(.5f),1);
                var tank=reports.Units[1];
                tank.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=1,Purpose=MovePurpose.Attack },Out(outward ? .7f : .3f));
                tank.EnRoute=true;
                var ai=field.Planner(new Force(-1,home,"Test",0));
                ai.Think(reports,1,false);
                Require(ai.Orders.Exists(d=>d.Group==tank.Id && d.Reason=="Support the line" && (d.Point-home).magnitude<(tank.Position-home).magnitude)==outward,
                    outward ? "A tank drove on alone to a squad that is gone" : "A tank on its way back to the others was turned round again");
                if (!outward) continue;
                var post=ai.Orders.Single(d=>d.Group==tank.Id).Point;
                // The driver has parked beside the requested spot. The next review must leave it there.
                tank.Position=post+Vector2.right*Routes.WreckSize(tank).magnitude*2;
                ReportMove(tank,1,tank.Position);
                ai.ReviewWithFreshReports(reports,401,planEconomy:false);
                Require(!ai.Orders.Exists(d=>d.Group==tank.Id),"an escort was sent to park again at the same post");
            }
        }

        // A gun sent at a tank takes the first clear line on its own way up, keeps a place that is good, and the squads wait for
        // it as long as it comes closer.
        static void GunPlaces()
        {
            var vale=CheckTerrain.Flat();
            var field=new Battlefield(vale);
            var home=vale.home;
            var ahead=(FieldSize.Standard.Mirror(home)-home).normalized;
            var at=home+ahead*600;
            var target=new Threat { Key=501,Tank=true,Armour=true,At=at,Reach=Person.FixedGunRange };

            // It comes from the side, far off the line between the target and where the attack gathers.
            var desk=new CommandPost();
            Register(desk,field,Role.Tank,at+Vector2.Perpendicular(ahead)*450,1);
            var gun=desk.Units[0];
            var ai=field.Planner(new Force(-1,home,"Test",0));
            ai.Think(desk,1,false);
            int tick=2001;
            ReportMove(gun,tick,gun.Position);
            ai.ReviewWithFreshReports(desk,tick,false);
            ReportMove(gun,tick,gun.Position);
            ai.picture.Now+=400;
            Require(ai.FiringAngle(gun,target,false) is Vector2,"a tank on open ground found no place to fire from");
            var place=ai.FiringAngle(gun,target,false).Value;
            float drive=Vector2.Distance(gun.Position,place), least=Vector2.Distance(gun.Position,at)-Vector2.Distance(place,at);
            Require(drive<=least+5,$"a tank drives {drive:F0} m round its target for a line it has after {least:F0} m on its way");

            // Somebody else now fires along almost the same line.
            gun.Position=place;
            ReportMove(gun,tick,place);
            ai.firingLines.Add((place-at).normalized);
            Require(ai.FiringAngle(gun,target,true)==place,"a tank left a good place because another fires along the same line");

            // Nobody else moves meanwhile.
            ai.picture.Heavy.All.Add(target);
            ai.attack.Quarry=target.Key;
            ai.attack.NewBound(ai.picture.Now);
            void Drives(float left)
            {
                gun.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=tick,Task=Commander.EngageArmour },gun.Position+ahead*left);
                ai.Progress();
            }
            Drives(100);
            int first=ai.picture.Now;
            ai.picture.Now+=1000;
            Drives(60);
            Require(ai.attack.ProgressAt>first,"an attack counted as stuck while its tank came closer to its place");
            int last=ai.attack.ProgressAt;
            ai.picture.Now+=1000;
            Drives(60);
            Require(ai.attack.ProgressAt==last,"a tank that stands still counted as one on its way");
        }

        // The first vehicle at the front drives on to the next stop and looks who is there while the squads come up, and stays
        // when it has found somebody.
        static void LooksAhead()
        {
            var field=new Battlefield(CheckTerrain.Flat());
            var home=field.Layout.home;
            var yard=FieldSize.Standard.Mirror(home);
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,home,"Test",0));
            ai.Secured=1;
            desk.BaseReport(0,yard,true,1);
            Register(desk,field,Role.Line,home,1);
            Register(desk,field,Role.IFV,home,1);
            Register(desk,field,Role.IFV,home,1);
            var car=desk.Units[1];
            car.Position=ai.Gathering;
            ReportMove(car,1,car.Position);
            ai.Think(desk,1,false);
            var ahead=ai.Orders.FindAll(d=>d.Reason=="Look ahead");
            Require(ahead.Count==1 && ahead[0].Group==car.Id && Vector2.Distance(ahead[0].Point,yard)<Vector2.Distance(ai.Gathering,yard)-10,
                "the first vehicle at the front waited there for the squads");
            car.Position=ahead[0].Point;
            car.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=1,Task="Look ahead" },car.Position);
            car.EnRoute=false;
            desk.Receive(new Sighting(501,401,"Scout",Vector2.MoveTowards(car.Position,yard,150),Vector2.left,Role.Line),401);
            ai.ReviewWithFreshReports(desk,401,false);
            Require(!ai.Orders.Exists(d=>d.Group==car.Id),"it was called back to the line as soon as it had found somebody");
        }

        // A reinforcement joins the held flank from behind, then closes up with the infantry.
        static void LateEscort(Vale vale,Battlefield field)
        {
            var reports=new CommandPost();
            Register(reports,field,Role.AFV,vale.home,1);
            var car=reports.Units[0];
            var ai=field.Planner(new Force(-1,vale.home,"Test",0));
            ai.Secured=3;
            ai.Think(reports,1,false);
            var turn=ai.Orders.Single(d=>d.Group==car.Id).Point;
            car.Position=turn;
            ReportMove(car,1,turn);
            ai.ReviewWithFreshReports(reports,401,false);
            var back=(vale.home-ai.OpponentYard).normalized;
            Require(ai.Orders.Exists(d=>d.Group==car.Id && Vector2.Dot(turn-ai.OpponentYard,back)>=
                Vector2.Distance(d.Point,ai.OpponentYard)-12),"late escort cut across the yard instead of turning behind the flank");
        }

        // With three or four armies a place is exposed to the one with the shortest way to it. Where the headquarters
        // are the prize, each enemy is drawn as often as its yard can be reached in the same time.
        static void WhichEnemy()
        {
            foreach (var district in new[]{District.RedSalt,District.Foundry})
            {
                var vale=Vale.Load(district);
                for (int armies=2;armies<=4;armies++)
                {
                    var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,teamCount:armies));
                    foreach (var own in game.Armies)
                    {
                        float Shortest(Vector2 place)
                        {
                            float best=float.PositiveInfinity;
                            foreach (var other in game.Armies)
                                if (other!=own) best=Mathf.Min(best,Vector2.Distance(other.Yard,place));
                            return best;
                        }
                        var planner=game.Resident.Opponent(own);
                        Require(Vector2.Distance(planner.OpponentYard,own.Yard)==Shortest(own.Yard),
                            $"{district}, {game.Rules.ArmyName(own.Side)}, {armies} armies: the road leads past a nearer enemy");
                        foreach (var town in game.Towns)
                            Require(Vector2.Distance(planner.EnemyYard(town.Center),town.Center)==Shortest(town.Center),
                                $"{district}, {game.Rules.ArmyName(own.Side)}, {armies} armies: {town.Name} is watched against an army farther off than another");

                        const int battles=400;
                        var drawn=new System.Collections.Generic.Dictionary<Vector2,int>();
                        for (int seed=0;seed<battles;seed++)
                        {
                            var yard=new Commander(own,game.Resident.PlanningMap,seed:seed).OpponentYard;
                            drawn[yard]=drawn.TryGetValue(yard,out int times) ? times+1 : 1;
                        }
                        float all=0;
                        foreach (var other in game.Armies) if (other!=own) all+=1/Vector2.Distance(other.Yard,own.Yard);
                        foreach (var other in game.Armies)
                        {
                            if (other==own) continue;
                            float share=1/(Vector2.Distance(other.Yard,own.Yard)*all);
                            drawn.TryGetValue(other.Yard,out int times);
                            Require(Mathf.Abs(times-battles*share)<=4*Mathf.Sqrt(battles*share*(1-share)),
                                $"{district}, {game.Rules.ArmyName(own.Side)}, {armies} armies: goes for {game.Rules.ArmyName(other.Side)} in {times} of {battles} battles, {battles*share:F0} expected");
                        }
                    }
                }
            }
        }

        // Once the army drawn has gone home, whoever was after it comes back to the last stop, and from there the road
        // leads to another.
        static void NextEnemy(Vale vale,Battlefield field)
        {
            var layout=vale.WithArmies(3);
            var home=layout.homes[0];
            var reports=new CommandPost();
            for (int i=0;i<4;i++) Register(reports,field,Role.Line,home,1);
            for (int i=1;i<3;i++) reports.BaseReport(i,layout.homes[i],true,1,main:true);
            var map=new Battlefield(layout);
            var ai=new Commander(new Force(-1,home,"Test",0),map);
            var ops=ai.Operations;
            int tick=1;
            void Review(int elapsed)
            {
                foreach (var d in ai.Orders) if (d.Group>=0) reports.Units[d.Group].Position=d.Point;
                tick+=elapsed;
                ai.ReviewWithFreshReports(reports,tick,planEconomy:false);
            }
            // These stops are on open road. Check the bearing towards halfway along that road,
            // and the full position at 51% of the drive, including which stop the road began at.
            bool Towards(Vector2 start,Vector2 yard)
            {
                var road=new Passage(map.Routes,start,yard);
                var stop=ops[^1].Objective;
                return Vector2.Dot((stop-start).normalized,(road.At(road.Length*.5f)-start).normalized)>.99f &&
                    Vector2.Distance(stop,road.At(road.Length*.51f))<.001f;
            }
            for (int i=0;i<40 && ops.Count<2;i++) Review(200);
            var first=ai.OpponentYard;
            Require(ops.Count==2 && ops[1].End<0 && ai.Secured==1 && Towards(home,first),$"No attack on the way to the first enemy: {ops.Count} attacks, {ai.Secured} stops, last {(ops.Count>0 ? ops[^1].Kind+" at "+ops[^1].Objective+" from "+ops[^1].Start+" to "+ops[^1].End : "none")}, home {home}, yard {first}, tick {tick}");
            int beaten=layout.NearestYard(first);
            reports.WentHome=1<<beaten;
            reports.BaseReport(beaten,first,false,tick,main:true);
            Review(100);
            var next=ai.OpponentYard;
            Require(next!=first && next!=home && ops[1].End==tick,"The attack went on towards an army that has gone home");
            // He goes on from the stop he holds.
            var held=ops[0].Objective;
            for (int i=0;i<40 && ops.Count<3;i++) Review(200);
            Require(ops.Count==3 && Towards(held,next),
                "The road didn't lead from the last stop to the next enemy");
        }

        // The guard stands in the finished trench. A link to it that is only planned doesn't send him out into the open.
        static void GuardKeepsTrench(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var at=home+Vector2.up*20;
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            Register(reports,field,Role.Line,home,1);
            var guard=reports.Units[0];
            Assignment Trench(Vector2 from,Vector2 to)
            {
                var line=new Assignment { Type=Works.Trench,Side=-1,Start=from,End=to,Length=Vector2.Distance(from,to) };
                line.Path.Add(from);
                line.Path.Add(to);
                return line;
            }
            var cut=Trench(at+Vector2.left*6,at+Vector2.right*6);
            own.Works.Add(cut);
            var ai=field.Planner(own);
            int tick=1;
            void Review(int elapsed)
            {
                tick+=elapsed;
                guard.ReportedAt=tick;
                ai.Think(reports,tick,planEconomy:false);
            }
            bool Enters() => ai.Orders.Exists(d=>d.Group==0 && d.Kind==Directive.Occupy);
            cut.Dug=11;
            Review(12000);
            Require(!Enters(),"The guard climbed in while the excavator was still at work");
            own.Works.Clear();
            Review(700);
            Require(Enters(),"The guard left the finished trench empty");
            guard.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=tick,TrenchPosts=new[]{at} },at);
            guard.Acknowledged=++guard.Issued;
            guard.Position=at;
            var link=Trench(at,at+Vector2.up*4);
            own.Works.Add(link);
            for (int i=0;i<3;i++)
            {
                Review(700);
                Require(ai.Orders.Count==0,"The guard climbed out of his trench for a link nobody has started to dig");
            }
            link.Dug=1;
            Review(700);
            Require(ai.Orders.Count==0,"The guard climbed out of his trench when digging began on a link to it");
        }

        static void RetryWithReserves()
        {
            var vale=Vale.Load();
            void Check(int squads,bool away=false,int side=-1,int armies=2,bool late=false)
            {
                var rules=new MatchRules(BattleMode.Conquest,rival:Difficulty.Easy,teamCount:armies,
                    aiMask:1<<MatchRules.IndexOf(side),guided:true);
                var game=new Skirmish(vale,rules,89);
                var own=game.Of(side);
                var desk=game.Desk(side);
                var ai=side==1 ? game.CompanyAI : game.Resident;
                var ops=ai.Operations;
                // One of the two opening squads guards home. Everybody else goes.
                const int guardId=0;
                Require(desk.Units[guardId].Role==Role.Line && desk.Units[guardId+1].Role==Role.Line,
                    "Missing opening guard or second squad");
                void Raise()
                {
                    own.Personnel+=Profile.Roster[(int)Role.Line].Personnel;
                    own.Supplies+=own.UnitCost(Role.Line);
                    string error=game.Deploy(own,Role.Line,out _);
                    Require(error==null,"Could not muster retry groups: "+error);
                }
                for (int i=1;i<squads;i++) Raise();

                int tick=1;
                const int leg=10*Production.TicksPerSecond;
                Vector2? guardOrder=null;
                bool stranded=false;
                void Review(int elapsed,bool followOrders=false)
                {
                    foreach (var d in ai.Orders)
                    {
                        if (followOrders && d.Group>=0 && !(stranded && d.Group==guardId)) desk.Units[d.Group].Position=d.Point;
                    }
                    tick+=elapsed;
                    ai.ReviewWithFreshReports(desk,tick,planEconomy:false);
                    // The recall and the next assault may now be ordered on the same review.
                    foreach (var d in ai.Orders) if (d.Group==guardId) guardOrder=d.Point;
                }

                // Everyone walks where he is sent until the operation after these starts.
                int Gather(int done)
                {
                    int from=tick;
                    while (ops.Count<=done && tick-from<=9*60*Production.TicksPerSecond)
                        Review(leg,followOrders:true);
                    return tick-from;
                }

                Review(0);
                for (int i=0;i<3;i++)
                {
                    Require(ops.Count>0 && ops[^1].Start==tick && ops[^1].Kind==Approach.Stop,
                        $"Expected checkpoint {i+1} before the base retry");
                    Review(leg,followOrders:true); // Form up.
                    Review(leg,followOrders:true); // Arrive.
                    if (late && i==2)
                    {
                        Raise();
                        // A bay behind the yard would be farther off than home.
                        desk.Units[^1].Position=own.Yard;
                    }
                    // This command-only exercise never builds the planned outpost.
                    Review(1200,followOrders:true); // Hold the unfortified stop for the full minute.
                }
                // Whoever stands at the last stop goes for the main yard together, and at once. Only a pair waits for a third who
                // has just left home: with him it falls sooner on average. How far off he is decides that, never his radio.
                if (late)
                {
                    var third=desk.Units[^1];
                    Vector2? sent=null;
                    for (int i=0;i<4;i++)
                    {
                        Require(ai.Secured==3 && ops.Count==3,$"A pair left without the third, {(third.Pending ? "an" : "no")} order on his radio");
                        third.Issued=third.Acknowledged+(i+1)%2;
                        third.Position+=(ops[^1].Objective-third.Position).normalized*25;
                        Review(leg);
                        foreach (var d in ai.Orders) if (d.Group==third.Id) sent=d.Point;
                    }
                    third.Issued=third.Acknowledged;
                    // He comes up to the post he was sent to, a house beside the stop too.
                    Require(sent!=null,"Nobody sent the third forward");
                    third.Position=sent.Value;
                    ++squads;
                }
                int waited=Gather(3), first=ops.Count-1;
                Require(ai.Secured==3 && ops[first].Key>0 && ops[first].Groups==squads && ops[first].End<0 && waited<=2*leg,
                    $"Expected {squads} squads at a known base after three stops, got {ops[first].Groups} after {waited/Production.TicksPerSecond} s: "+
                    string.Join(", ",desk.Units.FindAll(static g=>g.Role==Role.Line).ConvertAll(g=>$"{g.Call} {Vector2.Distance(g.Position,own.Yard):F0} m out {(ai.Committed(g.Id) ? "goes" : "stays")}")));
                // Against several armies the next attempt can go to another of them.
                if (armies>2) return;
                var guard=desk.Units[guardId];
                void Retry(bool guardAway)
                {
                    // Leave the attackers in place until the commander calls them back.
                    int attempt=ops.Count-1;
                    Review(leg);
                    Review(1400);
                    var failed=ops[attempt];
                    Require(failed.Failed && failed.End==tick,"Stalled base attempt did not fail");
                    // Far from home, and still the nearest to it.
                    if (guardAway) guard.Position=Vector2.Lerp(desk.Units[guardId+1].Position,own.Yard,.3f);
                    stranded=guardAway;
                    guardOrder=null;
                    Gather(ops.Count);
                    stranded=false;
                    var op=ops[^1];
                    Require(ops.Count==attempt+2 && op.Start==tick && op.End<0 && op.Key>0 &&
                        op.Key==failed.Key && desk.KnownBases.ContainsKey(op.Key-1),
                        $"No new retry at the failed base with {squads} squads");
                    int groups=0,members=0,home=0;
                    foreach (var g in desk.Units)
                    {
                        if (ai.Committed(g.Id)) { ++groups; members+=g.Present; }
                        else if (g.Ready && (g.Role is Role.Line or Role.Guard) &&
                            Vector2.Distance(g.Position,own.Yard)<60) ++home;
                    }
                    // One squad stays out of it even when nobody is at home: it goes back to guard.
                    float distance=Vector2.Distance(guard.Position,own.Yard);
                    Require(groups==squads && op.Groups==groups,
                        $"Expected {squads} squads on retry at {tick}, got {groups}, recorded {op.Groups}, guard {distance:F2} m from home");
                    Require(guard.Ready && guard.ReportedAt==tick && !ai.Committed(guardId),"Retry lost the reported guard");
                    Require(ai.Secured==3 && (guardAway ? home==0 : home>0),
                        $"Unsafe retry at {op.Start} with {op.Groups} groups, {members} members, home guards {home}, {ai.Secured} stops");
                    Require(op.Kind==ai.attack.Kind && ai.attack.Flanking==(op.Kind==Approach.Flank),
                        $"A retry with {op.Groups} groups selected {ai.attack.Kind} but executed {op.Kind}");
                    Debug.Log($"Conquest base {op.Key} failed at {failed.End}, {op.Kind} retry at {op.Start} with "+
                        $"{op.Groups} groups, {members} members, home guards {home}, "+
                        $"guard {distance:F2} m from home, {ai.Secured} stops");
                }
                Retry(away);
                if (!away) return;
                // Now the guard follows its order. The stalled squads must retry again.
                Require(guardOrder is Vector2 post && Vector2.Distance(post,own.Yard)<60,"Expected the distant guard to be ordered home");
                guard.Position=guardOrder.Value;
                Retry(false);
            }
            Check(5);
            Check(2);
            Check(2,late:true);
            Check(5,away:true);
            Check(5,side:1,armies:4);
        }

        // One start is a coin toss for the second forward post: the excavator may be back at headquarters building the clinic
        // when the second stop falls, or the yard falls first. Everything else happens in every battle.
        static void NormalProgression(Vale vale)
        {
            const int starts=5;
            int extended=0;
            var opened="";
            for (int seed=0;seed<starts;seed++)
            {
                var (forward,summary)=Progression(vale,seed);
                if (forward>=2) ++extended;
                opened+=$"\n  start {seed}: {summary}";
            }
            Require(2*extended>starts,$"Normal progression: a second forward structure in only {extended} of {starts} starts{opened}");
            Debug.Log($"Rival built a second forward structure in {extended} of {starts} starts{opened}");
        }

        static (int forward,string summary) Progression(Vale vale,int seed)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),seed);
            bool supported=false, travelled=false, guarded=false;
            int built=0, escortAt=-1;
            // Check the escort and forward construction in the opening. The
            // last stop lies beside the enemy's yard, eleven hundred metres
            // out, and the second forward post is ordered on the way there.
            for (int t=0;t<20*60*Production.TicksPerSecond && game.Winner==0;++t)
            {
                game.Tick();
                if (t%100!=0) continue;
                foreach (var g in game.ResidentDesk.Units)
                {
                    if (!g.Ready) continue;
                    guarded|=g.TrenchPosts!=null && g.Trench.posted>0;
                    if (g.Role is Role.IFV or Role.Tank || g.Role==game.Rival.LightTransport)
                    {
                        if (escortAt<0) escortAt=game.Ticks;
                        supported|=g.Task!=null && g.Task.StartsWith("Support ");
                        travelled|=Vector2.Distance(g.Position,game.Rival.Yard)>60;
                    }
                    Require(game.Rival.Offers(g.Role),"Rival fielded an unavailable unit: "+g.Role);
                }
                built=0;
                foreach (var b in game.Structures)
                    if (b.BuiltBy==-1 && !b.Collapsed && Vector2.Distance(b.Center,game.Rival.Yard)>50) ++built;
                if (game.Resident.Secured>=2 && built>=2 && supported && travelled) break;
            }
            var summary=$"{game.Resident.Secured} stops, {built} forward structures, escort ready at {escortAt*Skirmish.Step:F0}s, "+
                $"support={supported}, travelled={travelled} at {game.Seconds:F0}s, "+
                $"{game.Rival.Personnel} people, {game.Rival.Supplies} stores, {game.Rival.Count} units: "+
                string.Join(", ",game.ResidentDesk.Units.ConvertAll(g=>g.Role.ToString()));
            Require(game.Resident.Secured>=2 && built>=1 && supported && travelled,$"Normal progression, start {seed}: {summary}");
            Require(guarded,$"The resident guard never took a post in the headquarters trench, start {seed}");
            return (built,summary);
        }

        static void MarksmanPost()
        {
            var field=new Battlefield(CheckTerrain.Flat());
            var at=field.Size.Center;
            var home=at-Vector2.right*(2*Person.SniperRange);
            var ai=field.Planner(new Force(-1,home,"Test",0));
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Sniper,home,1);
            desk.Receive(new Sighting(501,1,"Scout",at,Vector2.left,Role.Line),1);
            ai.Think(desk,1,false);
            Require(ai.Orders.Exists(d=>d.Group==team.Id && Vector2.Distance(d.Point,at)<=Person.SniperRange &&
                field.ClearView(d.Point,team.Stats.Eye,at,Profile.Roster[(int)Role.Line].Eye,Commander.Planning)),
                "Marksmen stayed out of sight or range of exposed infantry");
        }

        static void TimedQueue(Vale vale,Battlefield field)
        {
            var desk=new CommandPost();
            var own=new Force(-1,vale.home,"Test",0) { Supplies=3287,Personnel=DeliverySchedule.YardBeds };
            int left=60*Production.TicksPerSecond;
            var ai=new Commander(own,field.Survey(),deadline:1+left);
            own.Queue.Add(new Production(own,own.Depot) { Role=Role.Line,Left=left });
            bool Buys() => ai.Orders.Exists(d=>d.Kind is Directive.Recruit or Directive.ExpandFleet);
            ai.Think(desk,1);
            Require(!Buys(),"A full minute in the queue was left out of the arrival time");
            own.Queue.Clear();
            ai.Think(desk,2);
            Require(Buys(),"An empty queue still delayed the next squad");
        }

        static void SpareSections(Vale vale,Battlefield field)
        {
            var desk=new CommandPost();
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            var structures=new System.Collections.Generic.List<Structure>();
            var ai=field.Planner(own,structures);
            for (int i=0;i<3;i++) Register(desk,field,Role.Line,home,1);
            desk.BaseReport(0,home+Vector2.right*100,true,1);
            ai.Think(desk,1,false);
            Require(ai.Attacks==1,"First assault did not launch");
            var second=home+Vector2.up*100;
            desk.BaseReport(1,second,true,2);
            CompleteOutpost(own,structures,home+Vector2.right*65,new Routes());
            for (int i=0;i<2;i++) Register(desk,field,Role.Line,home,2);
            ai.Think(desk,2,false);
            Require(!ai.Orders.Exists(d=>d.Building==0),"A squad fit for the attack sat down in an outpost nobody threatens");
            Require(ai.Orders.Exists(d=>d.Group>=3 && d.Purpose==MovePurpose.Attack && d.Point==second),
                "A free section waited for the first attack to finish");
            var door=structures[0].Door;
            desk.Receive(new Sighting(42,3,"Test",door+Vector2.down*20,Vector2.up,Role.Line),3);
            for (int i=0;i<2;i++) Register(desk,field,Role.Line,home,3);
            ai.Think(desk,3,false);
            Require(ai.Orders.Exists(d=>d.Group>=3 && (d.Building==0 || d.Purpose==MovePurpose.DefendBase && (d.Point-door).magnitude<25)),
                "Nobody went to an outpost with the enemy beside it");
        }

        static void ReliefPosts(Vale vale,Battlefield field)
        {
            var desk=new CommandPost();
            var town=new Town(field,2);
            var ai=field.Planner(new Force(-1,vale.home,"Test",0),towns:new[]{town});
            for (int i=0;i<Town.BlockCount+2;i++) Register(desk,field,Role.Line,vale.home,1);
            ai.Think(desk,1,planEconomy:false);
            foreach (var squad in desk.Units)
                Require(ai.Orders.Exists(d=>d.Group==squad.Id),"No duty for fresh section "+squad.Id+" at the only town");
            var relief=ai.Orders.FindAll(d=>d.Reason=="Stand by for relief");
            Require(relief.Count==2 && relief[0].Point!=relief[1].Point,"Surplus squads crowded the occupied blocks");
        }

        static void HoldoutEvacuation(Vale vale)
        {
            bool Dispatch(float distance,bool marching,int age=0)
            {
                var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Holdout,versus:true));
                var ai=game.Resident.Opponent(game.Company);
                var reports=game.Headquarters;
                var squad=game.Sections(1)[0];
                var truck=game.Sections(1)[2];
                var wells=game.Wells;
                var man=squad.People[1];
                ReportAt(reports,squad,game.Company.Yard,1);
                man.Position=wells.Center+Vector2.right*distance;
                if (marching) man.Duty=Duty.Moving;
                squad.LocalReports[man.Slot]=new PersonReport(man,2);
                reports.ReportNow(2,squad);
                if (marching) ReportMove(reports.Units[squad.Id],2,wells.Center);
                ReportAt(reports,truck,Vector2.Lerp(game.Company.Yard,game.Rival.Yard,.5f),2+age);
                ai.ThinkHoldout(reports,2+age,wells,-1,false,false);
                return ai.Orders.Exists(d=>d.Group==truck.Id && wells.Contains(d.Point));
            }
            Require(Dispatch(0,false),"A lone reported escort at the pickup did not bring the truck");
            Require(!Dispatch(0,false,CommandPost.Expiry),"A stale escort report sent the truck");
            Require(Dispatch(Town.SearchRadius+1,true),"The truck ignored an escort arriving before it");
            Require(!Dispatch(400,true),"The truck left before anyone could meet it");

            // The rifles at the machine shop see the junction, but not every loading bay.
            var works=new Skirmish(Vale.Load(District.Foundry),new MatchRules(BattleMode.Holdout,versus:true));
            var approach=works.Resident.Opponent(works.Company);
            var carrier=works.Sections(1)[2];
            var gun=new Vector2(395.9f,319.1f);
            works.Headquarters.Receive(new Sighting(501,1,"Contact",gun,Vector2.left,Role.Line),1);
            ReportAt(works.Headquarters,works.Sections(1)[0],works.Wells.Center,2);
            ReportAt(works.Headquarters,carrier,new Vector2(306.3f,235.8f),2);
            approach.ThinkHoldout(works.Headquarters,2,works.Wells,-1,false,false);
            Require(approach.Orders.Exists(d=>d.Group==carrier.Id && works.Wells.Contains(d.Point) &&
                !works.Map.ClearView(gun,Profile.Roster[(int)Role.Line].Eye,d.Point,1.4f,Commander.Planning)),
                "The driver missed the sheltered loading bay beside the watched junction");

            // The escort can approach the same sheltered street instead of stopping outside the pickup.
            var relief=new Skirmish(Vale.Load(District.Foundry),new MatchRules(BattleMode.Holdout,versus:true));
            var reliefPlan=relief.Resident.Opponent(relief.Company);
            var escort=relief.Sections(1)[0];
            relief.Headquarters.Receive(new Sighting(501,1,"Contact",gun,Vector2.left,Role.Line),1);
            ReportAt(relief.Headquarters,escort,relief.Map.Apron(1),2);
            ReportAt(relief.Headquarters,relief.Sections(1)[2],relief.Company.Yard,2);
            reliefPlan.ThinkHoldout(relief.Headquarters,2,relief.Wells,-1,false,false);
            Require(reliefPlan.Orders.Exists(d=>d.Group==escort.Id && relief.Wells.Contains(d.Point) &&
                !relief.Map.ClearView(gun,Profile.Roster[(int)Role.Line].Eye,d.Point,1.4f,Commander.Planning)),
                "The escort stopped short of the sheltered pickup street");

            var flat=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Holdout,versus:true));
            var planner=flat.Resident.Opponent(flat.Company);
            var desk=flat.Headquarters;
            var guard=flat.Sections(1)[0];
            var driver=flat.Sections(1)[2];
            var stop=flat.Wells.Center;
            desk.Receive(new Sighting(501,1,"Contact",stop,Vector2.left,Role.Line),1);
            bool Collect(int tick)
            {
                ReportAt(desk,guard,stop,tick);
                ReportAt(desk,driver,flat.Company.Yard,tick);
                planner.ThinkHoldout(desk,tick,flat.Wells,-1,false,false);
                return planner.Orders.Exists(d=>d.Group==driver.Id && flat.Wells.Contains(d.Point));
            }
            Require(!Collect(2) && Collect(2002),"The driver must wait while Wells is under reported fire and go when clear");

            var truckAt=stop+Vector2.up*12;
            var passing=flat.StageCheck(1,Role.Hauler,truckAt);
            var watcher=flat.StageCheck(-1,Role.Line,stop+Vector2.right*40).Leader;
            foreach (var mate in watcher.Team.People)
                if (mate!=watcher) mate.Position=mate.Previous=watcher.Position+Vector2.right*10;
            flat.IndexPeople();
            flat.Observe(watcher);
            var empty=new Sighting(passing.Leader,flat.Ticks,watcher.ReportName);
            Require(watcher.Target?.Team==guard,"An empty truck displaced the nearer escort");
            flat.Evacuate();
            flat.Observe(watcher);
            Require(!empty.Evacuating && watcher.Target==passing.Leader && watcher.Seen is { Evacuating:true },
                "A visible pickup failed to change target or rewrote an earlier report");
            watcher.Team.DirectFire(flat.Ticks,null,hold:true);
            flat.Observe(watcher);
            Require(watcher.Target==null,"The pickup overrode hold fire");

            // The other side denies the pickup by holding the town, and only as long as it does.
            var held=new Skirmish(vale,new MatchRules(BattleMode.Holdout,versus:true));
            var denied=held.Wells;
            held.StageCheck(1,Role.Line,denied.Center);
            var parked=held.Sections(1)[2];
            var bay=denied.Center+Vector2.up*8;
            ReportAt(held.Headquarters,parked,bay,1);
            for (int i=0;i<Town.Seconds;i++) denied.Advance(false,true);
            held.Evacuate();
            Require(denied.Owner==-1 && held.EvacuationTruck<0,"A group boarded in a town the enemy holds");
            // The driver on the enemy's desk knows it too: he leaves the town, and none sets out for it.
            string Drive(Vector2 at,int tick)
            {
                var ai=held.Resident.Opponent(held.Company);
                ReportAt(held.Headquarters,held.Sections(1)[0],denied.Center,tick);
                ReportAt(held.Headquarters,parked,at,tick);
                ai.ThinkHoldout(held.Headquarters,tick,denied,-1,false,false);
                foreach (var d in ai.Orders)
                    if (d.Group==parked.Id) return denied.Contains(d.Point) ? "in" : "out";
                return "none";
            }
            string away=Drive(held.Company.Yard,2), inside=Drive(bay,3);
            Require(away!="in" && inside=="out",$"The driver took no notice of who holds the town: {away} from the yard, {inside} from the town");
            for (int i=0;denied.Owner==-1 && i<4*Town.Seconds;i++) denied.Advance(true,false);
            held.Evacuate();
            Require(denied.Owner!=-1 && held.EvacuationTruck==parked.Id,"The group stayed behind after the town was free");

            var rescue=new Skirmish(vale,new MatchRules(BattleMode.Holdout,versus:true));
            var pickup=rescue.Wells.Center;
            rescue.StageCheck(1,Role.Line,pickup);
            var stalled=rescue.StageCheck(1,Role.Hauler,pickup+Vector2.up*8);
            stalled.Leader.Crew.CabHits=5;
            stalled.Leader.Crew.Disabled=true;
            rescue.Evacuate();
            Require(rescue.EvacuationTruck<0,"Passengers boarded a disabled truck");
            stalled.Leader.Crew=default;
            rescue.Evacuate();
            Require(rescue.EvacuationTruck==stalled.Id,"A repaired truck could not take the group");

            var road=Vector2.Lerp(pickup,rescue.Company.Yard,.5f);
            // Keep the road unguarded until the relief squad arrives.
            ReportAt(rescue.Headquarters,rescue.Sections(1)[1],pickup,1);
            stalled.Leader.Crew.CabHits=5;
            stalled.Leader.Crew.Disabled=true;
            ReportAt(rescue.Headquarters,stalled,road,1);
            var winch=rescue.StageCheck(1,Role.Mole,road+Vector2.left*25);
            ReportAt(rescue.Headquarters,winch,winch.Position,1);
            Require(rescue.Towing.Order(rescue.Groups[winch.Id],road,false)==null,
                "Disabled truck could not be towed with the group aboard");
            var spare=rescue.StageCheck(1,Role.Hauler,road+Vector2.up*10);
            rescue.Evacuate();
            Require(rescue.EvacuationTruck==stalled.Id,"A guard at Wells covered a transfer out on the road");
            rescue.StageCheck(1,Role.Line,road+Vector2.right*7);
            uint waiting=rescue.LanFingerprint();
            rescue.Evacuate();
            Require(rescue.EvacuationTruck==spare.Id && rescue.EvacuationLoad==1 && rescue.Evacuated==0 &&
                rescue.LanFingerprint()!=waiting,"Relief truck failed to take the same passengers");
            spare.Leader.Position=rescue.Company.Yard;
            rescue.Evacuate();
            rescue.Evacuate();
            Require(rescue.Evacuated==1 && rescue.EvacuationTruck<0,"Transferred group lost or credited twice");

            var game=new Skirmish(vale,new MatchRules(BattleMode.Holdout,versus:true));
            game.Handover(-1);
            game.Tick();
            var wells=game.Wells;
            Require(game.ResidentDesk.Units.Exists(g=>g.Issued>0 && (g.Destination-wells.Center).sqrMagnitude<70*70),
                "Thorn did not send an opening section to intercept the evacuation");
            // Withdraw the attackers so only the staged wreck can interrupt the trips.
            game.Reclaim(-1);
            foreach (var team in game.Sections(-1)) team.Safe=true;
            var alder=game.Sections(1);
            var first=alder[2];
            Require(game.Move(game.Groups[first.Id],wells.Center),"Opening truck could not set out for Wells");
            while (game.Winner==0 && game.Ticks<game.Rules.Deadline/3 &&
                (!wells.Contains(first.Position) || first.Leader.TravelPending))
                game.Tick();
            game.AdvanceTicks(Production.TicksPerSecond);
            Require(wells.Contains(first.Position) && game.EvacuationTruck<0,"An unguarded truck loaded or missed Wells");

            game.Handover(1);
            int lastGroup=0;
            while (game.Winner==0 && game.Ticks<game.Rules.Deadline)
            {
                int truck=game.EvacuationTruck, load=game.EvacuationLoad, score=game.Evacuated;
                game.Tick();
                if (game.EvacuationTruck==first.Id && first.Leader.Mobile)
                    first.Leader.Wound(false,game.Ticks,Profile.Durability(Role.Hauler));
                if (game.Evacuated!=score)
                {
                    Require(first.Wiped && truck>=0 && truck!=first.Id && load>lastGroup && game.Evacuated==score+1 &&
                        Vector2.Distance(alder[truck].Position,game.Company.Yard)<=game.Company.ResupplyReach,
                        "Evacuation scored without a new group reaching Alder in a replacement truck");
                    lastGroup=load;
                }
            }
            Require(game.Result==Ending.Held && game.Evacuated==2 && game.Ticks<game.Rules.Deadline,
                $"Alder failed to replace the wreck and evacuate two groups by {game.Seconds:F0}s ({game.Result})");
        }

        static void PickupWatch(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Holdout));
            var ai=game.Resident;
            game.Tick();
            var road=Vector2.MoveTowards(game.Wells.Center,game.Company.Yard,Town.SearchRadius);
            int first=-1,second=-1;
            foreach (var d in ai.Orders)
            {
                if (d.Kind!=Directive.Garrison || !game.Wells.Contains(d.Point)) continue;
                var house=game.Map.Structures[d.Building];
                if (!Sees(house,road) || !Sees(house,game.Wells.Center)) continue;
                if (d.Group==0) first=d.Building;
                if (d.Group==1) second=d.Building;
            }
            Require(first>=0 && second>=0 && first!=second,
                "The two opening squads did not cover both pickup and road from separate houses");
            // Which street a truck takes is up to its driver, who keeps out of every one he knows to be watched and comes minutes
            // later. Whoever chooses first takes the nearest good house, to be in it before he comes. The other has to add as many
            // streets as any house that also covers pickup and road could.
            var streets=new List<Vector2>();
            for (int i=0;i<Town.BlockCount;i++)
                if (ai.PickupStreet(game.Wells,i,game.Map.Apron(1),out var stop)) streets.Add(stop);
            var posts=new List<Structure>();
            foreach (var house in game.Map.Structures)
                if (house.BuiltBy==0 && house.Holdable && Structure.Enterable(house.Model) && game.Wells.Contains(house.Door) &&
                    Sees(house,road) && Sees(house,game.Wells.Center)) posts.Add(house);
            (int added,int most) Added(int post,int given)
            {
                int Adds(Structure house) => streets.FindAll(stop=>!Sees(game.Map.Structures[given],stop) && Sees(house,stop)).Count;
                int most=0;
                foreach (var house in posts) most=Mathf.Max(most,Adds(house));
                return (Adds(game.Map.Structures[post]),most);
            }
            var (one,two)=(Added(first,second),Added(second,first));
            Require(one.added>0 && one.added>=one.most || two.added>0 && two.added>=two.most,
                $"Beside the other the guards add {one.added} and {two.added} of {streets.Count} side streets, other houses would add {one.most} and {two.most}");

            bool Sees(Structure house,Vector2 point)
            {
                for (int w=0;w<house.Holders.Length;w++)
                    if (Vector2.Distance(house.Post(w),point)<Person.RifleRange &&
                        Look.Through(game.Map,house,w,point,1.6f)) return true;
                return false;
            }
        }

        // Between two groups the pickup is closed. Whoever holds the town when it opens again denies it, so all of the
        // defender's squads go on into it meanwhile.
        static void PickupClosed(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Holdout));
            var wells=game.Wells;
            game.StageCheck(1,Role.Line,wells.Center);
            var truck=game.StageCheck(1,Role.Hauler,wells.Center+Vector2.up*8);
            game.Evacuate();
            truck.Leader.Position=game.Company.Yard;
            game.Evacuate();
            Require(game.EvacuationDelivered,"The first group did not get home");
            foreach (var team in game.Sections(1)) team.Safe=true;
            // Nobody shoots at them. They have the whole pause for 300 m.
            var road=Vector2.MoveTowards(wells.Center,game.Rival.Yard,300);
            Require(game.Map.Routes.NearestReachable(game.Rival.Yard,road,Travel.Foot,out road,20),"No road to stage a squad on");
            var third=game.StageCheck(-1,Role.Line,road);
            (third.NextReport,game.ResidentDesk.Units[third.Id].Busy)=(0,false);
            var due=new List<Section>();
            foreach (var team in game.Sections(-1)) if (team.Stats.CanCapture) due.Add(team);
            int squads=due.Count;
            while (game.Winner==0 && game.EvacuationRun==1)
            {
                game.Tick();
                due.RemoveAll(t=>wells.Contains(t.Position) || game.ResidentDesk.Units[t.Id].Contact);
            }
            Require(squads==3 && due.Count==0 && wells.Owner==-1,
                $"With the pickup closed {due.Count} of {squads} squads never reached the town, held by {wells.Owner}: "+
                string.Join("; ",due.ConvertAll(t=>t.Call+" "+(t.Position-wells.Center).magnitude.ToString("F0")+" m "+game.ResidentDesk.Units[t.Id].Task)));
            game.StageCheck(1,Role.Line,wells.Center);
            game.StageCheck(1,Role.Hauler,wells.Center+Vector2.up*8);
            game.Evacuate();
            Require(!game.EvacuationDelivered && game.EvacuationTruck<0,"The next group boarded in a town the defender holds");
        }

        static void GuardApproach(Vale vale)
        {
            PickupWatch(vale);
            PickupWatch(Vale.Load(District.RedSalt));
            PickupClosed(vale);
            PickupClosed(Vale.Load(District.RedSalt));
            var crossing=new Skirmish(vale,new MatchRules(BattleMode.Breakthrough));
            crossing.Tick();
            var gate=crossing.EastGate;
            Require(crossing.ResidentDesk.Units.Exists(g=>g.Stats.CanCapture && g.Issued>0 &&
                gate.BeyondGate(g.Destination) && crossing.Map.RefugeGround(g.Destination,out _,out _,-1) &&
                crossing.Map.ClearView(g.Destination,1.6f,gate.BlockCenter(2),1.4f,.5f)),
                "The crossing had no sentry in cover watching the southeast exit");
        }

        static void GateWindow(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Breakthrough,versus:true));
            var gate=game.EastGate;
            var road=game.Towns[1];
            var axis=(gate.Center-road.Center).normalized;
            var flank=gate.Center+Vector2.Perpendicular(axis)*Person.RifleRange;
            var desk=game.Headquarters;
            var ai=game.Resident.Opponent(game.Company);
            bool Sent(int tick)
            {
                ReportAt(desk,game.Sections(1)[0],road.BlockCenter(3),tick);
                ReportAt(desk,game.Sections(1)[1],flank,tick);
                ai.Think(desk,tick,false,game.Towns);
                return ai.Orders.Exists(d=>d.Group==1 && gate.BeyondGate(d.Point));
            }
            int start=game.Rules.Deadline-190*Production.TicksPerSecond;
            Require(!Sent(start) && Sent(start+Skirmish.CommandInterval),"A lone striker missed its opening at the exit");
            ai=game.Resident.Opponent(game.Company);
            int next=start+2*Skirmish.CommandInterval;
            var relief=game.Sections(1)[3];
            Require(game.Map.Routes.NearestReachable(vale.home,flank,Travel.Foot,out var meet,24),"No gate rendezvous");
            Require(game.Map.Routes.NearestReachable(meet,Vector2.MoveTowards(meet,road.Center,12),Travel.Foot,out var from,12),
                "No approach for the partner");
            ReportAt(desk,relief,from,next);
            var partner=desk.Units[relief.Id];
            partner.ApplyOrder(new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Attack,OrderedAt=next },meet);
            partner.EnRoute=true;
            Require(!Sent(next) && !Sent(next+Skirmish.CommandInterval),"A nearby partner was left behind");
            ai=game.Resident.Opponent(game.Company);
            Require(Sent(game.Rules.Deadline-Town.Seconds*Production.TicksPerSecond),
                "A fresh review still waited for a partner without time to capture");
        }

        static void AlliedGuard(Vale vale,bool swapYards=false)
        {
            // Exchanging the allies' yards must exchange which player keeps the sentry.
            if (swapYards) (vale.homes[1],vale.homes[3])=(vale.homes[3],vale.homes[1]);
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,teamCount:4,pairs:true,aiMask:0));
            var town=game.Towns[4];
            var a=game.Sections(-1)[0];
            var b=game.Sections(-2)[0];
            const int tick=15000;
            var desk=game.Desk(-1);
            ReportAt(desk,a,town.BlockCenter(1),tick);
            foreach (var p in b.People) p.Position=town.BlockCenter(0);
            town.SampleFor(a.People.Concat(b.People).ToList(),Town.Seconds+1);
            ReportAt(desk.Ally,b,town.BlockCenter(1)+Vector2.right*3,tick);
            int Guard(Commander planner,int side,int now)
            {
                var known=town.Known(side);
                for (int i=0;i<Town.BlockCount;i++) known.See(i,town.Block(i),null,now);
                known.Hear(null);
                planner.Think(game.Desk(side),now,false);
                return planner.Orders.Exists(d=>d.Group==0) ? town.BlockAt(planner.Orders.Find(d=>d.Group==0).Point) : 1;
            }
            Require(Guard(game.Resident,-1,tick)==(swapYards ? 1 : 0) &&
                Guard(game.Resident.Opponent(game.Of(-2)),-2,tick)==(swapYards ? 0 : 1),
                "Allied guards failed to keep one sentry and cover the empty block");
            int expired=tick+CommandPost.Expiry;
            ReportAt(desk,a,town.BlockCenter(1),expired);
            Require(Guard(game.Resident,-1,expired)==1,"Expired allied report still released the guard");
        }

        static void StrandedEscort(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Holdout,versus:true));
            var ai=game.Resident.Opponent(game.Company);
            var desk=game.Headquarters;
            var crew=game.Sections(1);
            var home=game.Company.Yard;
            var stop=Vector2.Lerp(home,game.Wells.Center,.5f);
            Require(game.Map.Routes.NearestReachable(home,stop,Travel.Wheel,out stop,20),"No pickup road");
            var spare=game.StageCheck(1,Role.Hauler,home);
            game.StageStop(crew[2]);
            game.Company.EvacuationTruck=crew[2].Id;
            game.EvacuationLoad=1;
            void Review(int tick,Vector2 guard,Vector2 truck)
            {
                ReportAt(desk,crew[2],stop,tick);
                ReportAt(desk,crew[0],guard,tick);
                ReportAt(desk,spare,truck,tick);
                ai.ThinkHoldout(desk,tick,game.Wells,crew[2].Id,false,false);
            }
            Review(1000,home,home);
            var escort=ai.Orders.Single(d=>d.Group==0);
            Require(game.Company.BesideTruck(escort.Point,stop),"Escort went to Wells instead of the stranded passengers");
            Review(1300,escort.Point,home);
            Require(!ai.Orders.Exists(d=>d.Group==0),"Escort left before the replacement arrived");
            ReportAt(desk,spare,Vector2.MoveTowards(stop,home,8),1301);
            game.Evacuate();
            Require(game.EvacuationTruck==spare.Id && game.EvacuationLoad==1,"The escort did not enable the transfer");
        }

        static void FlightApproach(Vale vale,Battlefield field)
        {
            var own=new Force(-1,vale.home,"Test",0,Faction.Union);
            var pad=vale.home+Vector2.right*50;
            own.Sites.Add(new Site { Side=-1, Type=Works.Helipad, Position=pad });
            var ai=field.Planner(own);
            var desk=new CommandPost();
            var pilot=desk.Units[Station(desk,field,Role.Apache,pad,1).Id];
            void Spot(int key,int tick,Vector2 at) =>
                desk.Receive(new Sighting(key,tick,"Scout",at,Vector2.left,Role.Guard),tick);
            Spot(501,1,field.Size.Center);
            ai.Think(desk,1,false);
            var post=ai.Orders.Single(d=>d.Group==pilot.Id).Point;
            ReportMove(pilot,1,post);
            pilot.Position=Vector2.MoveTowards(pad,post,10);
            var far=field.Size.Mirror(vale.home);
            Spot(501,100,field.Size.Center);
            Spot(502,101,far);
            ai.ReviewWithFreshReports(desk,101,false);
            Require(!ai.Orders.Any(d=>d.Group==pilot.Id),"A fresher report reversed a useful gunship approach");
            Spot(501,201,far);
            ai.ReviewWithFreshReports(desk,201,false);
            Require(ai.Orders.Any(d=>d.Group==pilot.Id && d.Point!=post && d.Point!=pad),
                "The pilot kept flying to a post that could no longer cover either contact");
        }

        // He doesn't wait for a tank to drive in under him, and nobody sends a pilot out again whom the next hit cripples.
        static void FlightStation(Vale vale,Battlefield field)
        {
            var own=new Force(-1,vale.home,"Test",0,Faction.Union);
            var pad=new Site { Side=-1,Type=Works.Helipad,Position=vale.home+Vector2.right*50 };
            own.Sites.Add(pad);
            var desk=new CommandPost();
            var ai=field.Planner(own);
            var target=field.Size.Center;
            var above=target;
            for (int i=0;i<72 && (above==target || !field.ClearView(above,Laws.LowHeight,target,Profile.Roster[(int)Role.Tank].Eye,Commander.Planning));i++)
                above=target+Person.Rotate(Vector2.right,i*5)*30;
            var team=Station(desk,field,Role.Apache,above,1);
            var pilot=desk.Units[team.Id];
            desk.Receive(new Sighting(501,1,"Scout",target,Vector2.left,Role.Tank),1);
            ai.Think(desk,1,false);
            float post=ai.Orders.Find(d=>d.Group==pilot.Id) is { } order ? Vector2.Distance(order.Point,target) : 30;
            Require(post>100,$"The gunship hovers {post:0} m from a tank");
            Require(ai.AirStation(pilot,desk.Contacts[501]).HasValue,"no place to fight the tank from");
            desk.Receive(new Sighting(502,1,"Scout",target,Vector2.left,Role.AirDefense),1);
            ai.Think(desk,26,false);
            Require(ai.AirStation(pilot,desk.Contacts[501]) is not Vector2 kept || Clear(kept),
                "The gunship goes where a missile team it knows of has it in sight");
            bool Clear(Vector2 at) => (at-target).magnitude>Profile.Roster[(int)Role.AirDefense].DirectRange ||
                !field.ClearView(target,Profile.Roster[(int)Role.AirDefense].Eye,at,Laws.LowHeight,Commander.Planning);
            desk.Contacts.Remove(502);
            team.Leader.Crew.FlaresSpent=1;
            desk.ReportNow(126,team);
            desk.Receive(new Sighting(501,126,"Scout",target,Vector2.left,Role.Tank),126);
            ai.Think(desk,126,false);
            Require(ai.Orders.Exists(d=>d.Group==pilot.Id && d.Point==pad.Position),"A gunship that had a missile after it didn't leave for new flares");
            team.Leader.Crew.FlaresSpent=0;
            team.Leader.Injuries=team.Durability/2;
            desk.ReportNow(226,team);
            desk.Receive(new Sighting(501,226,"Scout",target,Vector2.left,Role.Tank),226);
            ai.Think(desk,226,false);
            Require(ai.Orders.Exists(d=>d.Group==pilot.Id && d.Point==pad.Position),"A gunship one hit from losing an engine was sent out again");
        }

        static void FlightFallback(Vale vale,Battlefield field)
        {
            var force=new Force(-1,vale.home,"Test",0,Faction.Union);
            var pad=new Site { Side=-1,Type=Works.Helipad,Position=vale.home+Vector2.right*50 };
            force.Sites.Add(pad);
            var desk=new CommandPost();
            var ai=field.Planner(force);
            Station(desk,field,Role.Apache,pad.Position,1);
            ai.Think(desk,1,false);
            Sighting? blind=null,clear=null;
            Vector2? station=null;
            foreach (var house in field.Structures)
            {
                if (!Structure.Enterable(house.Model) || !house.Holdable) continue;
                var at=house.Post(0);
                var seen=new Sighting(5002,1,"Scout",at,Vector2.left,Profile.Roster[(int)Role.Line],post:0);
                if (ai.AirStation(desk.Units[0],seen,pad) is Vector2 post) { clear=seen; station=post; }
                else blind=new Sighting(5001,2,"Scout",at,Vector2.left,Profile.Roster[(int)Role.Line],post:0);
                if (blind.HasValue && clear.HasValue) break;
            }
            Require(blind.HasValue && clear.HasValue,"Missing obstructed and open flight approaches");
            desk.Receive(blind.Value,2);
            ai.Think(desk,2,false);
            Require(!ai.Orders.Exists(d=>d.Group==0),"Aircraft launched without a view");
            desk.Receive(clear.Value,2);
            ai.Think(desk,2,false);
            Require(ai.Orders.Exists(d=>d.Group==0 && d.Point==station.Value),"Unreachable first contact grounded a ready helicopter");
        }

        static void AirPostRetry(Vale vale,Battlefield field)
        {
            var desk=new CommandPost();
            var ai=field.Planner(new Force(-1,vale.home,"Test",0,Faction.Frontier));
            var launcher=Station(desk,field,Role.AirDefense,vale.home,1);
            ai.Think(desk,1,false);
            Require(!ai.Orders.Exists(d=>d.Group==0),"Expected no opening air defence post at the yard");
            int tick=1+Skirmish.CommandInterval;
            ReportAt(desk,launcher,vale.home,tick);
            desk.Receive(new Sighting(999,tick,"Scout",vale.Size.Center,Vector2.left,Profile.Roster[(int)Role.Apache],
                flightHeight:Laws.LowHeight),tick);
            ai.Think(desk,tick,false);
            Require(ai.Orders.Exists(d=>d.Group==0 && d.Point!=vale.home),"Empty post search delayed the air defence response");
        }

        static void MovingBattery(Vale vale,Battlefield field)
        {
            var force=new Force(-1,vale.home,"Test",0,Faction.Frontier) { Supplies=5000,Personnel=25 };
            var desk=new CommandPost();
            var ai=field.Planner(force);
            var mid=vale.Size.Center;
            var gun=Station(desk,field,Role.Sokol,Vector2.MoveTowards(mid,vale.home,320),1);
            var tank=new Section(99,1,Role.Tank,"Target",mid,1,field,3001);
            desk.Receive(new Sighting(tank.Leader,1,"Scout"),1);
            bool CallsAir(int tick,bool moving=false)
            {
                ReportAt(desk,gun,gun.Position,tick);
                desk.Units[0].EnRoute=moving;
                ai.Think(desk,tick,false);
                ai.SupportOffer(0,Mathf.FloorToInt(force.Supplies),0,(q,v)=>false);
                return ai.Orders.Exists(d=>d.Kind==Directive.CallAir && d.Point==mid);
            }
            Require(CallsAir(2,true),"Moving gun withheld air support");
            gun.PackUntil=4;
            Require(CallsAir(3) && !CallsAir(4),"Battery did not take over once unpacked");
        }

        static void GatePair(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Breakthrough,versus:true));
            var ai=game.Resident.Opponent(game.Company);
            var gate=game.EastGate;
            var road=game.Towns[1];
            var flank=gate.Center+Vector2.Perpendicular((gate.Center-road.Center).normalized)*Person.RifleRange;
            var squads=game.Sections(1);
            ReportAt(game.Headquarters,squads[0],road.BlockCenter(3),1);
            ReportAt(game.Headquarters,squads[1],flank,1);
            bool Sent(int squad) => ai.Orders.Exists(d=>d.Group==squad && d.Kind is Directive.Run or Directive.Move or Directive.Garrison);
            foreach (var p in squads[3].People) if (p.Slot>0) p.Health=Condition.Exhausted;
            ReportAt(game.Headquarters,squads[3],flank,1);
            ai.Think(game.Headquarters,1,false,crossing:game.Towns);
            Require(!Sent(1),"One squad went into the gate without a partner");
            foreach (var p in squads[3].People) p.Health=Condition.Fit;
            ReportAt(game.Headquarters,squads[3],game.Company.Yard,2);
            var relief=game.Groups[3];
            relief.ApplyOrder(new OrderDetails { Kind=Intent.Move,Purpose=MovePurpose.Attack,OrderedAt=2 },gate.BlockCenter(1));
            relief.EnRoute=true;
            ai.Think(game.Headquarters,2,false,crossing:game.Towns);
            Require(!Sent(1),"A distant order counted as a second squad");
            ReportAt(game.Headquarters,squads[3],flank,3);
            ai.Think(game.Headquarters,3,false,crossing:game.Towns);
            var pair=ai.Orders.FindAll(d=>d.Group is 1 or 3 && gate.BeyondGate(d.Point));
            Require(pair.Count==2 && pair[0].Group!=pair[1].Group && gate.BlockAt(pair[0].Point)==gate.BlockAt(pair[1].Point),
                "The two squads did not go for one exit together: "+string.Join("; ",ai.Orders.ConvertAll(d=>d.Kind+" "+d.Group+" "+d.Reason+" "+gate.BlockAt(d.Point))));
            int one=1<<1,both=one | 1<<2;
            Require(gate.Reservations(one)==one && gate.Reservations(both)==0 && road.Reservations(both)==both,
                "Follow-up orders repeated a street or skipped the near side of a normal town");
        }

        // With nothing seen, the defender of the gate does not watch the same corner every battle.
        static void GuardLot(Vale vale)
        {
            var posts=new HashSet<Vector2>();
            for (int seed=0;seed<8;seed++)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.Breakthrough,versus:true),seed);
                var ai=game.Resident;
                var desk=game.Desk(-1);
                foreach (var t in game.Sections(-1)) ReportAt(desk,t,t.Position,1);
                ai.Think(desk,1,false,crossing:game.Towns);
                foreach (var d in ai.Orders) if (d.Reason=="Cut the route") posts.Add(d.Point);
            }
            Require(posts.Count>1,$"The defender watched {posts.Count} corner(s) of the middle town in eight battles");
        }

        // A squad that is sent to the gate again takes the truck beside it, as a new one would.
        static void GateRide(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Breakthrough,versus:true));
            var ai=game.Resident.Opponent(game.Company);
            var desk=game.Headquarters;
            var teams=new List<Section>(game.Sections(1));
            var guard=teams.Find(t=>t.Stats.CanCapture);
            var squad=teams.Find(t=>t.Stats.CanCapture && t!=guard);
            var truck=teams.Find(t=>t.Role==Role.Hauler);
            var at=game.Company.Yard;
            Require((at-game.EastGate.Center).sqrMagnitude>300*300,"The yard is too near the gate for this check");
            foreach (var t in teams)
                if (t!=squad && t!=guard && t.Stats.CanCapture) foreach (var p in t.People) p.Health=Condition.Exhausted;
            desk.Units[squad.Id].Acknowledged=++desk.Units[squad.Id].Issued;
            foreach (var t in teams) ReportAt(desk,t,t==guard ? game.Towns[1].BlockCenter(3) : t==truck ? at+Vector2.right*12 : at,1);
            ai.Think(desk,1,false,crossing:game.Towns);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Board && d.Group==squad.Id) && !ai.Orders.Exists(d=>d.Kind==Directive.Run && d.Group==squad.Id),
                "A squad sent to the gate again walked past the truck beside it: "+string.Join("; ",ai.Orders.ConvertAll(d=>d.Kind+" "+d.Group+" "+d.Reason)));
        }

        static void RoutinePosting(Vale vale,Battlefield field)
        {
            var force=new Force(-1,vale.home,"Test",0);
            var planner=field.Planner(force);
            var desk=new CommandPost();
            var team=new Section(0,-1,Role.Line,"Watch",vale.home+Vector2.right*100,-1,field,100);
            desk.Register(team);
            var leader=team.Leader;
            desk.ReportNow(0,team);
            leader.Suppress(leader.Position+Vector2.up*20,.15f,1);
            desk.ReportNow(2,team);
            planner.Think(desk,2);
            Require(!planner.Orders.Exists(d=>d.Group==team.Id),"routine posting pulled a busy squad out of contact");
            for (int tick=3;tick<=100;tick++) leader.Step(field,tick);
            desk.ReportNow(101,team);
            planner.Think(desk,101);
            Require(!leader.UnderFire(101) && !planner.Orders.Exists(d=>d.Group==team.Id),
                "a single quiet report started a long transfer");
            for (int tick=102;tick<=240;tick++) leader.Step(field,tick);
            desk.ReportNow(241,team);
            planner.Think(desk,241);
            Require(planner.Orders.Exists(d=>d.Group==team.Id),"quiet squad never resumed its post");
        }

        // In the middle of a battle over a headquarters both armies save for a gun vehicle and bring it to the fight early, whoever wins.
        // In 48 battles 88 of 94 armies had one within twelve minutes, so of eight armies fewer than half would be one time in thousands.
        static void ContestedProgression(Vale vale)
        {
            const int matches=4;
            int armoured=0;
            var fielded=new System.Text.StringBuilder();
            for (int seed=1;seed<=matches;seed++)
            {
                var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest),seed);
                game.EnableDuel();
                var arrived=new bool[2];
                while (game.Winner==0 && !(arrived[0] && arrived[1]) && game.Ticks<12*60*Production.TicksPerSecond)
                {
                    game.Tick();
                    if (game.Ticks%100!=0) continue;
                    for (int i=0;i<2;i++)
                    {
                        var own=game.Of(MatchRules.SideAt(i));
                        foreach (var group in game.Desk(own.Side).Units)
                        {
                            Require(own.Offers(group.Role),$"{own.Faction} fielded an unavailable unit: {group.Role}");
                            if (!group.Ready || arrived[i] || group.Role is not (Role.IFV or Role.Tank)) continue;
                            Debug.Log($"Contested {group.Role} {game.Seconds:F0}s");
                            arrived[i]=true;
                            armoured++;
                        }
                    }
                }
                foreach (int side in new[]{1,-1})
                    fielded.Append($"\n{seed} {game.Of(side).Faction} {game.Of(side).Supplies:F0} stores: "+
                        string.Join(", ",game.Desk(side).Units.ConvertAll(g=>g.Role.ToString())));
            }
            Require(armoured>=matches,$"{armoured} of {2*matches} armies brought a gun vehicle within 12 minutes"+fielded);
        }

        static Force MixedForce(Vale vale,Battlefield field,CommandPost reports,int tick)
        {
            var own=new Force(-1,vale.home,"Test",0) { Supplies=1000, Personnel=80 };
            own.Sites.Add(new Site { Side=-1,Type=Works.Bunkhouse,Position=vale.home });
            own.Sites.Add(new Site { Side=-1,Type=Works.ForwardBase,Position=vale.home+Vector2.right*40 });
            var start=vale.home+Vector2.right*12;
            Register(reports,field,Role.Medic,start,tick);
            for (int i=0;i<5;++i) Register(reports,field,Role.Line,start,tick);
            Register(reports,field,Role.Guard,start,tick);
            own.Count=reports.Units.Count;
            return own;
        }

        static void AddVehicles(Force own,Battlefield field,CommandPost reports,int tick,Role[] models)
        {
            // Keep vehicles off the blocked FOB cell and away from their meeting points.
            for (int i=0;i<models.Length;i++)
                Register(reports,field,models[i],own.Yard+new Vector2(5+i*6,-18),tick);
            own.Count=reports.Units.Count;
        }

        static void MixedRoster(Vale vale,Battlefield field)
        {
            const int tick=14*60*20;
            var yard=new CommandPost();
            var stock=MixedForce(vale,field,yard,tick);
            var buyer=field.Planner(stock);
            var models=new[]{stock.LightTransport,Role.IFV,Role.Tank};
            // With infantry posts filled, the first cannon opens the way for them. The IFV can escort without buying riders and
            // beats the tank on cost. The headquarters gives the mortar a target even before the first report.
            foreach (var role in new[]{Role.IFV,Role.Tank,Role.Mortar})
            {
                stock.Inbound.Fleet=3;
                var offer=stock.RecruitOffer(role);
                stock.Supplies=offer.cost-1;
                buyer.Think(yard,tick);
                Require(!buyer.Orders.Exists(d=>d.Kind is Directive.Recruit or Directive.ExpandFleet),"Spent the reserve for "+role+" on "+string.Join(", ",buyer.Orders.ConvertAll(d=>$"{d.Kind} {d.Role}")));
                ++stock.Supplies;
                buyer.Think(yard,tick);
                Require(buyer.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role),
                    "Missing model or duplicate queued purchase: "+role+", ordered "+string.Join(", ",buyer.Orders.ConvertAll(d=>$"{d.Kind} {d.Role}")));
                var order=new Production(stock,stock.Depot) { Role=role,Left=200,Staff=offer.staff };
                stock.Queue.Add(order);
                buyer.Think(yard,tick);
                Require(!buyer.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role),"Ordered a second "+role);
                stock.Queue.Clear();
                Reinforce(yard,field,stock,tick,role);
            }
            var reports=new CommandPost();
            var own=MixedForce(vale,field,reports,tick);
            AddVehicles(own,field,reports,tick,models);
            var near=vale.home+Vector2.right*100;
            reports.BaseReport(0,near,true,tick);
            var ai=new Commander(own,Causeway(field,vale.home,near));
            ai.Think(reports,tick);
            int members=0,groups=0;
            var support=new System.Collections.Generic.HashSet<Vector2>();
            foreach (var d in ai.Orders)
            {
                Require(d.Kind!=Directive.Recruit || d.Role!=Role.Line,"Expanded a saturated Line roster");
                if (d.Reason.StartsWith("Support ")) support.Add(d.Point);
            }
            foreach (var g in reports.Units)
            {
                if (!ai.Committed(g.Id)) continue;
                ++groups;
                members+=g.Present;
            }
            Require(groups==5 && members==29 && support.Count==models.Length && ai.Orders.Exists(d=>d.Reason.StartsWith("Support ") &&
                reports.Units[d.Group].Role==Role.Tank),$"Expected everybody but the home guard and all vehicles: {groups} groups, {members} members, {support.Count} support; "+string.Join(", ",ai.Orders.ConvertAll(d=>$"{d.Group}:{d.Reason}")));
            ai.Think(reports,tick+100);
            Require(!ai.Orders.Exists(d=>d.Group>=0),"Mixed roster reordered after five seconds");

            var clear=vale.home+Vector2.up*190;
            reports.BaseReport(1,clear,true,tick+100);
            // The tank covers the near base from beyond the old 110 m proximity test.
            var tank=near+Vector2.right*150;
            float reach=Profile.Roster[(int)Role.Tank].DirectRange;
            Require(Vector2.Distance(near,tank)<reach && Vector2.Distance(clear,tank)>reach,
                "The two objectives must be on opposite sides of the reported tank's reach");
            reports.Receive(new Sighting(2001,tick+100,"Armour",tank,Vector2.left,Role.Tank),tick+100);
            Vector2 Target()
            {
                var planner=field.Planner(own);
                planner.Think(reports,tick+100,false);
                return planner.Operations[0].Objective;
            }
            Require(Target()==near,"A cannon escort avoided the closer defended objective");
            foreach (var g in reports.Units)
                if (g.Role is Role.Tank or Role.IFV) g.Present=0;
            Require(Target()==clear,"Machine guns counted as an answer to reported armour");
            Register(reports,field,Role.AntiArmor,vale.home,tick+100);
            Require(Target()==near,"A fresh launcher did not restore the armoured approach");
        }

        static void EscortCoverage(Vale vale,Battlefield field)
        {
            int tick=14*60*20;
            var reports=new CommandPost();
            var own=MixedForce(vale,field,reports,tick);
            var models=new[]{Role.Tank,Role.IFV,Role.AFV};
            AddVehicles(own,field,reports,tick,models);
            var goal=FieldSize.Standard.Mirror(vale.home);
            reports.BaseReport(0,goal,true,tick,main:true);
            var ai=new Commander(own,Causeway(field,vale.home,goal));
            // Six rifle and machine gun squads: one guards the yard.
            const int groups=5;
            void Review(int elapsed)
            {
                tick+=elapsed;
                ai.ReviewWithFreshReports(reports,tick,planEconomy:false);
            }
            void CheckEscorts(bool firstPush=false)
            {
                var targets=reports.Units.FindAll(g=>ai.Committed(g.Id)).ConvertAll(g=>"Support "+g.Call);
                Require(targets.Count==groups,$"Expected {groups} groups, got {targets.Count}");
                var escorts=new int[groups];
                var points=new System.Collections.Generic.HashSet<Vector2>();
                foreach (var vehicle in reports.Units)
                {
                    if (!vehicle.Armored) continue;
                    var orders=ai.Orders.FindAll(d=>d.Group==vehicle.Id);
                    Require(orders.Count==1,$"{vehicle.Call} received {orders.Count} orders");
                    var order=orders[0];
                    Require(points.Add(order.Point),"Shared support destination: "+order.Point);
                    Require(Vector2.Dot(order.Front,(goal-order.Point).normalized)>.7f,
                        $"{vehicle.Call} would stand with its flank to the enemy's base");
                    int target=targets.IndexOf(order.Reason);
                    if (firstPush && target<0)
                    {
                        var stop=ai.Operations[^2].Objective;
                        Require((order.Point-goal).sqrMagnitude>=(stop-goal).sqrMagnitude,
                            $"{vehicle.Call} followed the pair past the last checkpoint: {order.Reason}");
                        continue;
                    }
                    Require(target>=0,$"Uncommitted escort for {vehicle.Call}: {order.Reason}");
                    ++escorts[target];
                }
                Require(points.Count==models.Length,$"Expected {models.Length} vehicle orders, got {points.Count}");
                // No group gets a second vehicle while another committed group has none.
                int min=Mathf.Min(escorts),max=Mathf.Max(escorts),following=0;
                foreach (int n in escorts) following+=n;
                Require(firstPush ? max==1 && following==Mathf.Min(groups,models.Length) : max-min<=1,
                    "Unexpected escort coverage: "+string.Join(", ",targets.ConvertAll(t=>t+" x"+escorts[targets.IndexOf(t)])));
            }

            Review(0);
            // Report the pair at the forward edge of each stop, so following
            // them is distinguishable from covering the checkpoint itself.
            for (int i=0;i<3;i++)
            {
                var stop=ai.Operations[^1];
                Require(stop.Key==0 && stop.Kind==Approach.Stop && stop.Start==tick,$"Expected checkpoint {i+1}");
                CheckEscorts();
                foreach (var g in reports.Units)
                    if (ai.Committed(g.Id)) g.Position=Vector2.MoveTowards(stop.Objective,goal,12);
                    else if (g.Armored) g.Position=stop.Objective;
                Review(200);
                Review(200);
                Review(1200);
            }
            // Squads on foot walk where they are sent until the next operation starts.
            void Gather()
            {
                for (int i=0,count=ai.Operations.Count;i<50 && ai.Operations.Count==count;i++)
                {
                    foreach (var d in ai.Orders)
                        if (d.Group>=0 && reports.Units[d.Group].Stats.Human) reports.Units[d.Group].Position=d.Point;
                    Review(200);
                }
            }
            Gather();
            var push=ai.Operations[^1];
            Require(push.Key>0 && push.Start==tick && push.Groups==groups && ai.Secured==3,
                $"Expected everybody but the home guard to go for the reported base from the last stop, got {push.Kind} with {push.Groups}");
            Require(push.Kind==Approach.Advance,"No direct advance on the reported base");
            CheckEscorts(firstPush:true);
            // Follow the rally and any phase line. Each squad must get an attack order.
            var sent=new HashSet<int>();
            for (int elapsed=0;elapsed<Commander.AdvanceTicks && sent.Count<groups;elapsed+=200)
            {
                foreach (var d in ai.Orders)
                    if (ai.Committed(d.Group))
                    {
                        if (d.Purpose==MovePurpose.Attack) sent.Add(d.Group);
                        else reports.Units[d.Group].Position=d.Point;
                    }
                if (sent.Count<groups) Review(200);
            }
            Require(sent.Count==groups,"The squads never left the staging point");
            CheckEscorts();
            // Stall at the base and go again.
            Review(200);
            Review(1400);
            Gather();
            CheckEscorts();

            // A new tank at home can follow the reinforcements. The other guns are already with the attack.
            var late=Register(reports,field,Role.Tank,own.Yard,tick);
            var next=Register(reports,field,Role.Line,Vector2.Lerp(own.Yard,goal,.2f),tick);
            own.Count=reports.Units.Count;
            var squad=reports.Units[next.Id];
            Review(200);
            var march=ai.Orders.Find(d=>d.Group==squad.Id);
            Require(march.Reason=="Move up","The reinforcement did not set out for the column");
            ReportMove(squad,tick,march.Point);
            Review(200);
            Require(ai.Orders.Exists(d=>d.Group==late.Id && d.Reason=="Support "+squad.Call),
                "A late tank chased the assault past the squad marching up from home");
        }
    }
}
