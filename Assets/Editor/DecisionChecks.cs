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
            RoutinePosting(vale,field);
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
            Require(fresh.Orders.Exists(d=>d.Group==depleted.Id && d.Reason=="Hold the line"),
                "Survivors still waiting for unavailable replacements instead of defending the base");
            MixedRoster(vale,field);
            EscortCoverage(vale,field);
            ResponseCooldown(vale,field);
            BlockedPost(vale,field);
            CheckpointReports(vale,field,false);
            CheckpointReports(vale,field,true);
            OutpostReports(vale);
            MortarReports(field);
            ArtilleryPosts(vale,field);
            MortarApproach(vale,field);
            MortarDetour();
            ArmourSurvey();
            ScreenedApproach(vale,field);
            PendingFlank(vale,field);
            TownReports(vale,field);
            TownArrival(vale,field);
            BlockOrders(vale,field);
            TownPosts(vale,field);
            PitCapacity(vale,field);
            TownRelief(vale,field,Faction.Union,Role.Line);
            TownRelief(vale,field,Faction.FreeTowns,Role.Line);
            GuardHandover(vale,field);
            SplitGarrison(vale,field);
            CarryAcrossFlag(vale,field);
            IsolatedGuard(vale,field);
            IncomingFire(field);
            OccupiedHouse(vale,field);
            DoorwayWarning(vale,field);
            BlindPost(vale,field);
            ReportedFloor(field);
            SharedWatch(field);
            ArmedWatch(field);
            HouseCover(vale,field);
            TownRegroup(vale,field);
            VacatedHouse(vale,field);
            TownEngineering(vale,field);
            TownArmour(vale,field);
            BaseGuns(vale);
            ForwardWorks(vale,field);
            BlockedConstruction(vale);
            ObjectiveArrival(vale,field,false);
            ObjectiveArrival(vale,field,true);
            ObjectiveCosts(vale,field);
            LocalObjectives(vale,field);
            ContestedCheckpoint();
            RetryWithReserves();
            ServiceRounds(vale,field);
            ReportedLoads(vale,field,Role.IFV);
            ReportedLoads(vale,field,Role.AFV);
            LocalRecovery(vale,field);
            StagedDelivery(vale,field);
            ServiceBudget(vale,field);
            ServiceBudget(vale,field,new[]{new Town(field,2),new Town(field,3),new Town(field,4)});
            Coverage(vale,field);
            Delivery();
            AmbulanceArrival();
            Engineering(vale,field);
            PurchasePriorities(vale,field,Faction.Union);
            PurchasePriorities(vale,field,Faction.Frontier);
            PurchasePriorities(vale,field,Faction.FreeTowns);
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                var house=new Structure(0,"Farm","Post",vale.home+Vector2.right*90,0,3.7f,new Routes(),vale.home);
                var force=new Force(-1,vale.home,"Test",0,faction:faction){ Personnel=10 };
                var garrison=new CommandPost();
                Register(garrison,field,Role.Line,house.Door,1);
                ReportPost(garrison.Units[0],house,1);
                foreach (var type in new[]{Works.Relay,Works.Fortify})
                {
                    force.Supplies=force.UnitCost(Role.Line)+(type==Works.Fortify ? Structure.Price : Blueprint.Of(type).ConversionCost);
                    var planner=new Commander(force,vale.relays,new[]{house});
                    planner.Think(garrison,1,reviewField:false);
                    Require(planner.Orders.Exists(d=>d.Kind==Directive.Refit && d.Type==type && d.Building==house.Id),
                        $"{faction} did not plan {type} in a reported garrison");
                    house.Integrity=.6f;
                }
            }
            Reinforcements(vale,field);
            NormalProgression(vale);
            HoldoutEvacuation(vale);
            ContestedProgression(vale);
            foreach (int offset in new[]{3,8})
            {
                InterruptedExpansion(vale,offset,defended:false);
                InterruptedExpansion(vale,offset,defended:true);
            }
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

        static void BlockedPost(Vale vale,Battlefield field)
        {
            var home=vale.home;
            var post=new Structure(0,"Outpost","Test",home+Vector2.right*30,0,3,field.Routes,home){BuiltBy=-1};
            var ai=new Commander(new Force(-1,home,"Test",0),vale.relays,new[]{post});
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
            team.Respond("Cannot reach outpost",OrderReply.Unreachable);
            desk.Receive(new RollCall(team,21),21);
            ai.Think(desk,21,false);
            ai.Think(desk,601,false);
            Require(guard.Target<0 && !Assigned() && ai.Orders.Exists(d=>d.Group==guard.Id && d.Kind==Directive.Move),
                "Guard sent straight back to the door it could not reach");
            desk.Receive(new RollCall(team,1201),1201);
            ai.Think(desk,1201,false);
            Require(Assigned(),"A failed entry closed the outpost permanently");

            // A replacement issued during the same tick failed at a different door.
            guard.Issued+=2;
            team.LastOrder=team.LastReceived=guard.Issued;
            team.Accepted=new OrderDetails { Kind=Intent.Garrison,OrderedAt=1201 };
            desk.Receive(new RollCall(team,1221),1221);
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

        static void CheckpointReports(Vale vale,Battlefield field,bool interrupted)
        {
            var home=vale.home;
            // A reported forward base just past the first stop.
            var far=Vector2.Lerp(home,FieldSize.Standard.Mirror(home),.5f);
            var desk=new CommandPost();
            var teams=new Section[5];
            for (int i=0;i<teams.Length;i++) teams[i]=Register(desk,field,Role.Line,home,1);
            var own=new Force(-1,home,"Test",0);
            var structures=new System.Collections.Generic.List<Structure>();
            var ai=new Commander(own,vale.relays,structures,map:field);
            desk.BaseReport(0,far,true,1);
            void Review(int tick)
            {
                foreach (var g in desk.Units) g.ReportedAt=tick;
                ai.Think(desk,tick,false);
            }
            Review(1);
            var stop=ai.Operations[0].Objective;
            // Secure the stop while keeping the northern contacts outside the post's defence radius.
            CompleteOutpost(own,structures,stop+Vector2.down*20,new Routes());
            var pair=desk.Units.FindAll(g=>ai.Committed(g.Id));
            Require(pair.Count==2 && ai.Chosen==Approach.Stop,"Missing checkpoint pair");
            foreach (var g in pair) g.Position=stop;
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
                desk.ConfirmSurrender(new(){503},ridge,1531,1531);
                Review(1541);
                Require(ai.Secured==1 && !ai.Orders.Exists(d=>d.Group==partner.Id),
                    "A withdrawn warning or a player hold stranded the remaining group");
                return;
            }
            Review(201);
            Review(401);
            var report=stop+Vector2.up*25;
            desk.Receive(new Sighting(501,601,"Test",report,Vector2.left,Role.Line),601);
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

            // Once the local contact fades the stop is complete. A deliberate
            // wait at the next objective must not turn that success into a stall.
            for (int i=0;i<5;i++) desk.Receive(new Sighting(510+i,901,"Test",far,Vector2.left,Role.IFV),901);
            Review(901);
            Review(1001);
            var completed=ai.Operations[0];
            Require(ai.Secured==1 && completed.End==901 && !completed.Failed && ai.Operations[^1].Kind==Approach.Wait,
                "An expired contact or a planned wait left the old checkpoint active");
            int before=ai.Operations.Count;
            Review(1501);
            Require(ai.Operations.Count>before,"Planned wait put the next objective on failure cooldown");
        }

        static void OutpostReports(Vale vale)
        {
            var desk=new CommandPost();
            var at=vale.home+Vector2.right*60;
            var post=new Structure(0,"Outpost","Test",at,0,4,new Routes(),vale.home) { BuiltBy=1 };
            post.Service=new Site { Side=1,Type=Works.Outpost,Host=post,Position=at,Seen=true };
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,new[]{post});
            void Check(int tick,int observed)
            {
                ai.Think(desk,tick,false);
                Require(desk.OccupiedAt(at)==observed && ai.GunNear(at)==(observed>=0),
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
            Require(!ai.GunNear(at),"Public collapse left a reported outpost covering the approach");

            // Reuse the lost site's survey, then displace a moving vehicle from a full desk.
            var away=at+Vector2.up*60;
            desk.Receive(new Sighting(500,1023,"Gun",away,Vector2.left,Role.Guard),1023);
            for (int i=1;i<16;i++)
                desk.Receive(new Sighting(500+i,1023,"Column",away,Vector2.left,Role.Warden),1023);
            ai.Think(desk,1023,false,reviewField:false);
            Require(ai.GunNear(away),"A reused gun report inherited the collapsed site");
            desk.Receive(new Sighting(501,1024,"Column",at,Vector2.left,Role.Warden),1024);
            ai.Think(desk,1024,false,reviewField:false);
            desk.Receive(new Sighting(516,1625,"Gun",at,Vector2.left,Role.Guard),1625);
            ai.Think(desk,1625,false,reviewField:false);
            ai.Think(desk,2526,false,reviewField:false);
            Require(ai.GunNear(away) && ai.GunNear(at),"A replacement gun inherited armour or movement from its old survey");
            desk.ConfirmSurrender(new(){516},at,2527,2527);
            ai.Think(desk,2527,false,reviewField:false);
            Require(ai.GunNear(away) && !ai.GunNear(at),"Surrender cleared the wrong survey after replacement");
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
                var ai=new Commander(own,vale.relays,map:field,towns:new[]{town});
                var team=Register(desk,field,battery.Family,vale.home,1);
                ai.Think(desk,1,false);
                var move=ai.Orders.Find(d=>d.Group==team.Id && d.Kind==Directive.Move);
                float distance=Vector2.Distance(town.Center,move.Point);
                Require(distance>=team.Stats.MinRange && distance<=team.Stats.MaxRange &&
                    field.Routes.Free(move.Point,Travel.Wheel),$"{faction} sent artillery to {move.Point}, {distance:F0} m from the flag");
                team.Mission=new FireMission { Target=town.Center };
                desk.Receive(new RollCall(team,702),702);
                ai.Think(desk,702,false);
                Require(!ai.Orders.Exists(d=>d.Group==team.Id),faction+" redirected an active gun as an escort");
            }
        }

        static void MortarApproach(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var desk=new CommandPost();
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,towns:new[]{town});
            var from=town.Center-Vector2.up*160;
            Register(desk,field,Role.Line,from,1);
            var g=desk.Units[0];
            g.Position=from;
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
            desk.Receive(new RollCall(far,5),5);
            desk.Receive(warning,5);
            ai.Think(desk,5,false);
            var stop=ai.Orders.Find(d=>d.Group==g.Id);
            Require(ai.Orders.Exists(d=>d.Group==g.Id && d.Kind==Directive.Move) &&
                Battlefield.DistanceToLine(aim,from,stop.Point)>Skirmish.DangerClose &&
                (stop.Point-town.Center).sqrMagnitude<(from-town.Center).sqrMagnitude,
                "An accepted march crossed the corrected aim between two safe endpoints");
            ReportMove(g,5,stop.Point);
            g.Position=stop.Point;
            g.EnRoute=false;
            far.Mission=null;
            desk.Receive(new RollCall(far,6),6);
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
            var vale=Vale.Load();
            vale.props=Array.Empty<Vale.Prop>();
            Array.Clear(vale.levels,0,vale.levels.Length);
            var field=new Battlefield(vale);
            var town=new Town(field,1);
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,map:field,towns:new[]{town});
            var survey=ai.PlanningMap.Routes;
            var post=town.BlockCenter(1);
            var from=post+Vector2.right*68;
            var gate=from+new Vector2(-28,13);
            var aim=gate+Vector2.up*42;
            // The uncorrected target also lies inside the waiting radius, beside a clear stretch.
            var target=from+new Vector2(-1,61);
            // The straight leg clears the aim by 55 m. Every route through the gate comes within 44 m.
            survey.Wall(new Vector2(gate.x,0),gate-Vector2.up*2);
            survey.Wall(gate+Vector2.up*2,new Vector2(gate.x,field.Height));
            Require(survey.Reachable(from,post,Travel.Foot) && !survey.OpenSegment(from,post,Travel.Foot),
                "Missing forced detour at the town gate");
            var desk=new CommandPost();
            Register(desk,field,Role.Line,from,1);
            var g=desk.Units[0];
            g.Position=from;
            var crew=Register(desk,field,Role.Mortar,vale.home,1);
            crew.Mission=new FireMission { Target=target };
            void Review(int tick)
            {
                g.ReportedAt=tick;
                ai.Think(desk,tick,false);
            }
            void Correct(int tick,Vector2 point)
            {
                crew.Mission.Offset=point-target;
                desk.Receive(new RollCall(crew,tick),tick);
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
            desk.Receive(new RollCall(second,206),206);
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
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,map:field);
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
            desk.Receive(new RollCall(crew,2),2);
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
            desk.Receive(new RollCall(crew,4),4);
            ai.Think(desk,4,false);
            Require(ai.Orders.Exists(d=>d.Group==g.Id && d.Kind==Directive.Move && d.Point==leg.Point),
                "The march did not resume when the barrage ended");

            foreach (var move in march) desk.Units[move.Group].Position=move.Point;
            var left=Register(desk,field,Role.AntiArmor,vale.home+Vector2.up*30,5);
            var right=Register(desk,field,Role.AntiArmor,vale.home+Vector2.up*40,5);
            desk.Receive(new Sighting(501,5,"Tank",goal,Vector2.down,Role.Tank),5);
            ai.Think(desk,5,false);
            Vector2 Bearing(Section team)
            {
                var move=ai.Orders.Find(d=>d.Group==team.Id);
                var delta=move.Point-goal;
                Require(move.Kind==Directive.Move && delta.magnitude<=Person.AntiArmorEffective &&
                    field.Routes.Reachable(team.Position,move.Point,Travel.Foot) &&
                    field.ClearView(move.Point,team.Stats.Eye,goal,2.24f),
                    "A launcher lacked a reachable firing position against reported armour");
                return delta.normalized;
            }
            Require(Vector2.Angle(Bearing(left),Bearing(right))>=30,"Both launchers approached along the same bearing");
        }

        static void ArmourSurvey()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var field=new Battlefield(flat);
            ConquestSupport(flat,field);
            var planner=new Commander(new Force(-1,flat.home,"Test",0),flat.relays,map:field);
            var desk=new CommandPost();
            var at=flat.Size.Center;
            desk.Receive(new Sighting(501,1,"Tank",at,Vector2.left,Role.Tank),1);
            float reach=Profile.Roster[(int)Role.Tank].DirectRange;
            // On flat ground the first 16 probes finish east and only start the next bearing.
            var diagonal=at+new Vector2(.92388f,.38268f)*(reach-1);
            foreach (int tick in new[]{1,101})
            {
                planner.Think(desk,tick,false);
                Require(planner.ArmourCovers(diagonal) && planner.ArmourCovers(at+Vector2.right*reach) &&
                    !planner.ArmourCovers(at+Vector2.right*(reach+1)), $"Open armour survey changed effective reach at tick {tick}");
            }
        }

        static void ScreenedApproach(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var house=new Structure(0,"Farm","North",town.Center+Vector2.up*11,0,3.7f,new Routes(),town.Center);
            var from=town.Center-Vector2.up*160;
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                var desk=new CommandPost();
                var ai=new Commander(new Force(-1,vale.home,"Test",0,faction:faction),vale.relays,new[]{house},towns:new[]{town});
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
                desk.Receive(new RollCall(mortar,900),900);
                desk.Receive(Window(901),901);
                ai.Think(desk,901,false);
                Require(!ai.Orders.Exists(d=>d.Group==g.Id),faction+" abandoned cover while every entry crossed friendly fire");
                mortar.Mission=null;
                desk.Receive(new RollCall(mortar,902),902);
                ai.Think(desk,902,false);
                Require(ai.Orders.Exists(d=>d.Group==g.Id && d.Kind==Directive.Move && town.Contains(d.Point) &&
                    d.Point!=town.Center && !house.Contains(d.Point)),faction+" circled the town without entering capture range");
            }

            var reports=new CommandPost();
            var planner=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,towns:new[]{town});
            from=town.Center-Vector2.up*(VehicleLibrary.MountedRange+60);
            Register(reports,field,Role.Line,from,1);
            var team=reports.Units[0];
            team.Position=from;
            reports.Receive(new Sighting(501,1,"Armour",town.Center,Vector2.left,Role.Warden),1);
            planner.Think(reports,1,false);
            Require(planner.Orders.Count==1 && (planner.Orders[0].Point-town.Center).magnitude>VehicleLibrary.MountedRange,
                "Unsupported infantry walked into the reported gun's reach");
            ReportMove(team,1,planner.Orders[0].Point);
            team.Position=team.Destination;
            team.EnRoute=false;
            reports.Receive(new Sighting(501,201,"Armour",town.Center+Vector2.right*(VehicleLibrary.MountedRange+55),Vector2.left,Role.Warden),201);
            planner.Think(reports,201,false);
            Require(planner.Orders.Exists(d=>d.Group==team.Id && town.Contains(d.Point)),
                "A newer report of departing armour left the relief section waiting");
        }

        static void PendingFlank(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var desk=new CommandPost();
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,towns:new[]{town});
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
            crew.Mission=new FireMission { Target=(from+retry)*.5f+side*55 };
            desk.Receive(new RollCall(crew,602),602);
            crew.Mission.Offset=-side*15;
            var correction=new RollCall(crew,603);
            ai.Think(desk,603,false);
            Require(g.Pending && !ai.Orders.Exists(d=>d.Group==g.Id),"A hidden correction stopped a pending retry");
            desk.Receive(correction,604);
            ai.Think(desk,604,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==g.Id && ai.Orders[0].Kind==Directive.Move &&
                !town.Contains(ai.Orders[0].Point) &&
                Battlefield.DistanceToLine(correction.MissionAim,from,ai.Orders[0].Point)>Skirmish.DangerClose,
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
            desk.Receive(new RollCall(team,606),606);
            ai.Think(desk,805,false);
            Require(!g.Pending && g.EnRoute && g.Destination==run && !ai.Orders.Exists(d=>d.Group==g.Id),
                "A cancelled retry interrupted the accepted run");
            team.Leader.Position=run;
            team.Leader.Duty=Duty.Waiting;
            crew.Mission=null;
            desk.Receive(new RollCall(team,806),806);
            desk.Receive(new RollCall(crew,806),806);
            ai.Think(desk,806,false);
            Require(ai.Orders.Exists(d=>d.Group==g.Id && town.Contains(d.Point)),
                "A superseded flank or mortar stop blocked a fresh assignment after the run");
        }

        static void ReportPost(Group guard,Structure house,int tick,int post=0)
        {
            guard.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=tick,Building=house.Id },house.Door);
            guard.Acknowledged=++guard.Issued;
            guard.Garrison=house.Id;
            guard.Held=1;
            guard.Position=house.Post(post);
        }

        internal static void ReportAt(CommandPost desk,Section team,Vector2 at,int tick)
        {
            foreach (var member in team.People)
            {
                member.Position=at+Vector2.one*(member.Slot*.3f);
                team.LocalReports[member.Slot]=new PersonReport(member,tick);
            }
            var g=desk.Units[team.Id];
            team.LastOrder=team.LastReceived=g.Issued;
            team.Accepted=g.Details;
            team.Destination=at;
            desk.Receive(new RollCall(team,tick),tick);
        }

        internal static Section Station(CommandPost desk,Battlefield field,Role role,Vector2 at,int tick,int reserve=-1)
        {
            var team=Register(desk,field,role,at,tick-1,reserve:reserve);
            ReportAt(desk,team,at,tick);
            return team;
        }

        static void BlockOrders(Vale vale,Battlefield field)
        {
            var towns=new[]{new Town(field,0),new Town(field,2),new Town(field,4)};
            var desk=new CommandPost();
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,towns:towns);
            var first=Register(desk,field,Role.Line,vale.home,1);
            var second=Register(desk,field,Role.Line,vale.home,1);
            ai.Think(desk,1,false);
            var a=ai.Orders.Find(d=>d.Group==first.Id).Point;
            var b=ai.Orders.Find(d=>d.Group==second.Id).Point;
            var town=System.Array.Find(towns,t=>t.Contains(a));
            Require(town!=null && town.Contains(b) && town.BlockAt(a)!=town.BlockAt(b),
                "The opening pair did not take separate blocks of the same town");
            var guard=desk.Units[first.Id];
            guard.ApplyOrder(new OrderDetails { Kind=Intent.Move,OrderedAt=1 },a);
            ++guard.Issued;
            ai.Think(desk,201,false);
            Require(guard.Pending && ai.Orders.Count==1 && ai.Orders[0].Group==second.Id && ai.Orders[0].Point==b,
                "A pending order lost its block reservation");
            ReportAt(desk,first,a,202);
            ReportAt(desk,second,a,202);
            ai.Think(desk,401,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==second.Id && town.Contains(ai.Orders[0].Point) &&
                town.BlockAt(ai.Orders[0].Point)!=town.BlockAt(a),"Two idle sections stayed on one block");
            ReportAt(desk,second,b,402);

            var people=new System.Collections.Generic.List<Person>(first.People);
            people.AddRange(second.People);
            for (int i=0;i<Town.BlockCount;i++)
            {
                if (i==town.BlockAt(a) || i==town.BlockAt(b)) continue;
                var enemy=new Section(10+i,2,Role.Line,"Rival",town.BlockCenter(i),-1,field,500+i*10);
                foreach (var p in enemy.People) p.Position=town.BlockCenter(i);
                people.AddRange(enemy.People);
            }
            for (int i=0;i<=Town.Seconds;i++) town.Sample(people);
            Require(town.Held(-1)==2 && town.Held(2)==2 && town.Income==0,"Missing two-block tie");
            var spare=Register(desk,field,Role.Line,vale.home,602);
            ai.Think(desk,602,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==spare.Id && town.Contains(ai.Orders[0].Point) &&
                town.Block(town.BlockAt(ai.Orders[0].Point)).Owner==2,"A third section failed to break a tie against another army");
        }

        static void TownPosts(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,town.BlockCenter(0),1);
            Station(desk,field,Role.Line,town.BlockCenter(1),1);
            var roads=new Routes();
            Structure House(int id,Vector2 offset) =>
                new(id,"Farm","House",town.Center+offset,0,3.7f,roads,town.Center);
            var left=House(0,new Vector2(-9,10));
            var right=House(1,new Vector2(9,10));
            var edge=House(2,Vector2.up*9);
            var backup=House(3,new Vector2(-19,12));
            var houses=new[]{left,right,edge,backup};
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,houses,towns:new[]{town});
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
        }

        static void PitCapacity(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var desk=new CommandPost();
            var roads=new Routes();
            var house=new Structure(0,"Farm","House",town.Center+new Vector2(-10,12),0,3.7f,roads,town.Center);
            var pit=new Structure(1,"MGNest","Pit",town.Center+new Vector2(10,12),0,2,roads,town.Center) { BuiltBy=-1 };
            var buildings=new System.Collections.Generic.List<Structure>{house,pit};
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,buildings,towns:new[]{town});
            Station(desk,field,Role.Line,town.BlockCenter(0),1);
            var rifle=desk.Units[0];
            ai.Think(desk,1,false);
            Require(ai.Orders.Exists(d=>d.Group==rifle.Id && d.Building==house.Id),"Half the squad was posted outside a gun pit");
            ReportPost(rifle,house,1);
            rifle.Held=rifle.Present;
            ai.Think(desk,301,false);
            Require(ai.Orders.Count==0,"A finished pit displaced a fully sheltered guard");
            var small=Station(desk,field,Role.Sniper,town.BlockCenter(1),321);
            ai.Think(desk,321,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==small.Id && ai.Orders[0].Building==pit.Id,
                "A smaller available crew did not take the pit");
            pit.Integrity=0;
            var replacement=new Structure(2,"MGNest","New pit",town.Center+new Vector2(10,22),0,2,roads,town.Center) { BuiltBy=-1 };
            buildings.Add(replacement);
            ai.Think(desk,621,false);
            Require(ai.Orders.Exists(d=>d.Group==small.Id && d.Building==replacement.Id),
                "Town planning missed a completed pit or kept its collapsed predecessor");
            pit.Integrity=1;
            house.Integrity=0;
            var fresh=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,new[]{house,pit},towns:new[]{town});
            rifle.ApplyOrder(default,town.Center);
            rifle.Garrison=-1;
            rifle.Held=0;
            fresh.Think(desk,341,false);
            Require(fresh.Orders.Exists(d=>d.Group==small.Id && d.Building==pit.Id),
                "Roster order beat crew fit at the only usable emplacement");

            // The gun is at the farther of two guarded flags. The local rifles fit only in the house.
            var near=new Town(field,4);
            for (int i=0;i<Town.Seconds;i++) near.Advance(false,true);
            house.Integrity=1;
            desk=new CommandPost();
            Station(desk,field,Role.Line,town.BlockCenter(0),1);
            Station(desk,field,Role.Line,near.BlockCenter(0),1);
            Station(desk,field,Role.Line,near.BlockCenter(1),1);
            Station(desk,field,Role.Line,town.BlockCenter(3),1);
            var crew=Register(desk,field,Role.Sniper,Vector2.MoveTowards(near.Center,town.Center,Town.SearchRadius+10),1);
            var spare=desk.Units[crew.Id];
            var two=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,new[]{house,pit},towns:new[]{near,town});
            two.Think(desk,1,false);
            Require(two.Orders.Exists(d=>d.Group==0 && d.Building==house.Id) &&
                two.Orders.Exists(d=>d.Group==crew.Id && town.BlockAt(d.Point)==town.BlockAt(pit.Door)),
                "A spare crew reinforced the nearer quiet flag and left the distant gun empty");
            ReportPost(desk.Units[0],house,1);
            ReportMove(spare,1,two.Orders.Find(d=>d.Group==crew.Id).Point);
            ReportAt(desk,crew,spare.Destination,301);
            two.Think(desk,301,false);
            Require(two.Orders.Count==1 && two.Orders[0].Group==crew.Id && two.Orders[0].Building==pit.Id,
                "The arriving crew failed to take the empty gun alongside a sheltered guard");
        }

        static void TownRelief(Vale vale,Battlefield field,Faction faction,Role role)
        {
            var town=new Town(field,2);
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
            var ai=new Commander(force,vale.relays,new[]{edge},towns:new[]{town,open});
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
                desk.Receive(new RollCall(section,2),2);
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
            var town=new Town(field,2);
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
            var ai=new Commander(force,vale.relays,new[]{away},towns:new[]{nearby,town});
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
            Station(desk,field,Role.Line,nearby.BlockCenter(0),tick);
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
            Require(guard.EmptyAmmo && incoming.Ready && ai.Orders.Count==0,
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
            var remote=new Town(field,2);
            for (int i=0;i<Town.Seconds;i++)
            {
                local.Advance(false,true);
                remote.Advance(false,true);
            }
            remote.Advance(true,true);
            var bunker=new Structure(0,"Bunker","Post",local.BlockCenter(0),0,3,new Routes(),local.Center) { BuiltBy=-1 };
            foreach (var flags in new[]{new[]{local,remote},new[]{remote,local}})
            {
                var desk=new CommandPost();
                var team=Station(desk,field,Role.Line,bunker.Door,1);
                var guard=desk.Units[team.Id];
                for (int slot=1;slot<=2;slot++)
                {
                    team.People[slot].Position=remote.BlockCenter(1);
                    team.LocalReports[slot]=new PersonReport(team.People[slot],2);
                }
                desk.Receive(new RollCall(team,2),2);
                var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,new[]{bunker},towns:flags);
                var player=Station(desk,field,Role.Line,remote.BlockCenter(1),2);
                ReportMove(desk.Units[player.Id],2,vale.home);
                ai.Think(desk,2,false);
                Require(!ai.CanSpare(guard,desk,2,bunker) && ai.Orders.Count==0,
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
                for (int i=0;i<Town.Seconds;i++) town.Sample(people);
                var force=new Force(-1,vale.home,"Test",0);
                force.Sites[0].Ammo=100;
                var ai=new Commander(force,vale.relays,towns:new[]{town});
                void Report(int at)
                {
                    foreach (var p in people) team.LocalReports[p.Slot]=new PersonReport(p,at);
                    desk.Receive(new RollCall(team,at),at);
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
                    desk.Receive(new RollCall(relief,tick),tick);
                    desk.Receive(new RollCall(team,tick),tick);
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
            var town=new Town(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,town.BlockCenter(0),1,reserve:0);
            var truck=Register(desk,field,Role.Hauler,vale.home,1,reserve:100);
            var force=new Force(-1,vale.home,"Test",0);
            var ai=new Commander(force,vale.relays,towns:new[]{town});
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
                desk.Receive(new RollCall(team,tick),tick);
                desk.Receive(new RollCall(truck,tick),tick);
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
                member.Ammo=team.Stats.Member(member.Slot).PersonalStores;
                team.LocalReports[member.Slot]=new PersonReport(member,2*grace+402);
            }
            desk.Receive(new RollCall(team,2*grace+402),2*grace+402);
            ai.Think(desk,2*grace+402,false);
            Require(!guard.PinnedDown && !guard.LowAmmo && Pins()==1 &&
                ai.Orders.Exists(d=>d.Group==team.Id && town.Contains(d.Point)),
                "A resupplied section failed to return to the empty flag");
        }

        static void IncomingFire(Battlefield field)
        {
            var desk=new CommandPost();
            var team=Register(desk,field,Role.Line,new Town(field,2).Center,1);
            var guard=desk.Units[team.Id];
            team.LastOrder=team.LastReceived=++guard.Issued;
            void Report(int tick,float strain)
            {
                foreach (var member in team.People)
                {
                    member.Strain=strain;
                    team.LocalReports[member.Slot]=new PersonReport(member,tick);
                }
                desk.Receive(new RollCall(team,tick),tick);
            }
            int Calls(string line) => desk.Log.FindAll(d=>d.Text==guard.Call+" / "+line).Count;
            team.Leader.Suppress(field.Yard,.1f,2);
            desk.Receive(new RollCall(team,2),2);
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
        }

        static void OccupiedHouse(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var far=new Town(field,4);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var roads=new Routes();
            var square=town.Center+Vector2.right*12;
            var target=new Structure(0,"Farm","North",square+Vector2.up*16,0,3.7f,roads,town.Center);
            var cover=new Structure(1,"Farm","South",square-Vector2.up*11,180,3.7f,roads,town.Center);
            foreach (Faction faction in System.Enum.GetValues(typeof(Faction)))
            {
                var force=new Force(-1,vale.home,"Test",0,faction:faction);
                var ai=new Commander(force,vale.relays,new[]{target,cover},towns:new[]{town,far});
                var desk=new CommandPost();
                var team=Station(desk,field,Role.Line,cover.Door,1);
                var guard=desk.Units[0];
                Sighting Seen(int tick,Vector2 at) => new(501,tick,"Window",at,Vector2.down,Role.Line);
                team.Leader.See(Seen(10,target.Post(0)));
                desk.Receive(new RollCall(team,11),15);
                desk.Receive(Seen(5,far.Center),16);
                ai.Think(desk,16,false);
                Require(ai.Orders.Count==1 && ai.Orders[0].Building==cover.Id,
                    faction+" ignored a roll call or sent the only guard into an occupied door");
                ReportPost(guard,cover,16);
                var scout=Station(desk,field,Role.Line,cover.Door+Vector2.right*10,110);
                ai.Think(desk,110,false);
                Require(ai.Orders.Count==1 && ai.Orders[0].Group==1 && ai.Orders[0].Kind==Directive.Move &&
                    town.Contains(ai.Orders[0].Point) && !target.Contains(ai.Orders[0].Point),
                    faction+" treated a delayed sighting as a live doorway contact");
                ReportMove(desk.Units[1],110,ai.Orders[0].Point);
                ReportAt(desk,scout,desk.Units[1].Destination,111);
                desk.Receive(Seen(309,target.Post(0)),310);
                ai.Think(desk,310,false);
                Require(ai.Orders.Count==1 && ai.Orders[0].Group==1 && ai.Orders[0].Building==target.Id &&
                    ai.Orders[0].Point==target.Door,faction+" failed to contest a covered doorway");
                var spare=desk.Units[1];
                spare.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=310 },spare.Position);
                spare.Acknowledged=++spare.Issued;
                spare.Reply=OrderReply.Refused;
                desk.Receive(Seen(510,target.Post(0)),510);
                ai.Think(desk,510,false);
                Require(!ai.Orders.Exists(d=>d.Building==target.Id),faction+" immediately retried a lost doorway");
                ReportAt(desk,team,cover.Door,810);
                guard.Garrison=cover.Id;
                ReportAt(desk,scout,cover.Door,810);
                Station(desk,field,Role.Line,town.BlockCenter(0),810);
                ai.Think(desk,810,false);
                Require(ai.Orders.Count==1 && ai.Orders[0].Group==1 && far.Contains(ai.Orders[0].Point),
                    faction+" held relief at an expired contact");
            }
        }

        static void DoorwayWarning(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var roads=new Routes();
            var square=town.Center+Vector2.right*12;
            var target=new Structure(0,"Farm","North",square+Vector2.up*11,0,3.7f,roads,town.Center);
            var cover=new Structure(1,"Farm","South",square-Vector2.up*11,180,3.7f,roads,town.Center);
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,new[]{target,cover},towns:new[]{town});
            var desk=new CommandPost();
            Station(desk,field,Role.Line,cover.Door,1);
            ReportPost(desk.Units[0],cover,1);
            Station(desk,field,Role.Line,cover.Door,1);
            var entry=desk.Units[1];
            var scout=Register(desk,field,Role.Medic,vale.home,1);
            Sighting Window(int at) => new(501,at,"Window",target.Post(0),Vector2.down,Role.Line);
            Sighting Armour(int at,Vector2 point) => new(502,at,"Vehicle",point,Vector2.left,Role.Warden);
            desk.Receive(Armour(1,vale.home),1);
            scout.Leader.See(Window(2));
            desk.Receive(new RollCall(scout,2),2);
            ai.Think(desk,2,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==target.Id),"Missing covered entry before warning");
            entry.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=2,Building=target.Id },target.Door);
            entry.Acknowledged=++entry.Issued;
            entry.EnRoute=true;
            scout.Leader.Hear(Armour(3,target.Door));
            ai.Think(desk,3,false);
            Require(!ai.Orders.Exists(d=>d.Group==entry.Id),"Undelivered armour warning recalled the entry");
            desk.ReviewPending=false;
            desk.Receive(new RollCall(scout,4),5);
            Require(desk.ReviewPending,"An existing contact silenced a new armour warning");
            ai.Think(desk,5,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Kind==Directive.Move),
                "Shared armour at the door lost to an older map marker");
            ReportMove(entry,5,entry.Position);
            scout.Leader.See(Armour(240,vale.home));
            desk.Receive(new RollCall(scout,241),242);
            desk.Receive(Armour(230,target.Door),243);
            desk.Receive(Window(243),243);
            ai.Think(desk,243,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==target.Id),
                "A late marker overruled the direct report of departing armour");
        }

        static void BlindPost(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var roads=new Routes();
            var square=town.Center+new Vector2(23,-23);
            Structure House(int id,int x,int y) =>
                new(id,"Farm","House",square+new Vector2(x,y),0,3.7f,roads,square);
            var blind=House(0,0,10);
            var cover=House(1,0,-10);
            var target=House(2,-10,0);
            target.Integrity=0;
            var desk=new CommandPost();
            Station(desk,field,Role.Line,square,1);
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,new[]{blind,cover,target},towns:new[]{town});
            ai.Think(desk,1,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Building==blind.Id,"Guard missed the closest house");
            ReportPost(desk.Units[0],blind,1);
            target.Integrity=1;
            desk.Receive(new Sighting(501,201,"Window",target.Post(0),Vector2.down,Role.Line),301);
            ai.Think(desk,301,false);
            Require(ai.Orders.Count==0,"A delayed report pulled a lone guard from shelter");
            desk.Receive(new Sighting(501,321,"Window",target.Post(0),Vector2.down,Role.Line),321);
            ai.Think(desk,321,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Building==cover.Id,
                "A guard with no angle ignored a live window or charged the enemy door");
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
            var roads=new Routes();
            var square=town.Center+Vector2.right*6;
            var center=town.Center+Vector2.up*5.2f;
            var house=new Structure(0,"PostOffice","Street",center,0,4,roads,town.Center);
            int upper=Upstairs(house);
            Sighting Report(int post) => new(501,1,"Window",house.Post(0),Vector2.down,Profile.Roster[(int)Role.Line],post);
            var witnessed=Report(upper);
            Require(Commander.ReportedWindow(house,witnessed)==upper && Commander.ReportedWindow(house,Report(-1))==0 &&
                Commander.ReportedWindow(house,Report(1))<0,"Town cover substituted the wrong floor for the reported opening");
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,house.Door,1);
            var crew=desk.Units[team.Id];
            var member=team.Leader;
            int tick=1;
            var upstairs=ReachWindow(field,house,member,upper,ref tick);
            Require(!Commander.ReportedWatch(crew,house,upper,tick),"An unreported lookout supplied covering fire");
            desk.Receive(upstairs,tick);
            Require(Commander.ReportedWatch(crew,house,upper,tick) && !Commander.ReportedWatch(crew,house,0,tick) &&
                !Commander.ReportedWatch(crew,house,upper,tick+CommandPost.Expiry),
                "The friendly upstairs report covered both floors or survived expiry");
            desk.ReviewPending=false;
            ++tick;
            desk.Receive(new RollCall(team,tick),tick);
            Require(!desk.ReviewPending,"An unchanged post triggered another review");

            member.LeaveRoom(field);
            var downstairs=ReachWindow(field,house,member,0,ref tick);

            var target=new Structure(1,"Farm","South",square-Vector2.up*11,180,3.7f,roads,town.Center);
            var ai=new Commander(new Force(-1,field.Yard,"Test",0),field.Layout.relays,new[]{house,target},towns:new[]{town});
            var spare=Station(desk,field,Role.Line,square+Vector2.up*3,tick);
            var entry=desk.Units[spare.Id];
            desk.Receive(new Sighting(502,tick,"South",target.Post(0),Vector2.up,Role.Line),tick);
            ai.Think(desk,tick,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==target.Id),"No entry under upstairs cover");
            ++entry.Issued;
            entry.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=tick,Building=target.Id },target.Door);

            // Damage closes the lower opening while the change of floor is still in transit.
            house.BreakOrigin=house.ToWorld(new Vector2(-.8f,-.6f));
            house.Integrity=.7f;
            Commander.TownDamage(house,tick+1,ai,null);
            Require(!house.Available(0) && house.Available(upper),"Damage did not separate the two openings");
            member.LosePost(field,tick+1);
            ai.Think(desk,tick+1,false);
            Require(!ai.Orders.Exists(d=>d.Group==entry.Id),"A hidden change of floor recalled the assault");
            desk.ReviewPending=false;
            desk.Receive(downstairs,tick+2);
            desk.Receive(upstairs,tick+3);
            Require(desk.ReviewPending && !Commander.ReportedWatch(crew,house,upper,tick+3),
                "A delivered change of floor failed to trigger review or an old report restored cover");
            ai.Think(desk,tick+3,false);
            var recall=ai.Orders.Find(d=>d.Group==entry.Id);
            Require(recall.Kind==Directive.Move && town.Contains(recall.Point),
                "An entry continued under a lost window because the other floor was still open");
            ReportMove(entry,tick+3,recall.Point);
            entry.Position=entry.Destination;
            entry.EnRoute=false;

            int retry=tick+303;
            tick+=3;
            house.Integrity=1;
            var returned=ReachWindow(field,house,member,0,ref tick);
            Require(!Commander.ReportedWatch(crew,house,0,tick),"Repair revived the evicted guard's old report");
            desk.Receive(returned,tick+1);
            retry=Mathf.Max(retry,tick+1);
            desk.Receive(new Sighting(502,retry,"South",target.Post(0),Vector2.up,Role.Line),retry);
            ai.Think(desk,retry,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==target.Id),
                "A fresh report from the repaired window failed to restore cover");
            entry.Acknowledged=++entry.Issued;
            entry.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=retry,Building=target.Id },target.Door);
            entry.EnRoute=true;
            desk.ReviewPending=false;
            house.Integrity=.7f;
            Commander.TownDamage(house,retry+1,null,ai);
            Require(desk.ReviewPending,"Public loss of the covering post did not trigger review");
            ai.Think(desk,retry+1,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Kind==Directive.Move && town.Contains(d.Point)),
                "An acknowledged entry continued after the window closed without a new roll call");
            house.Integrity=.25f;
            Require(!house.Available(upper) && Commander.ReportedWindow(house,witnessed)==upper,
                "Damage relocated a remembered contact downstairs");
        }

        static void SharedWatch(Battlefield field)
        {
            var town=new Town(field,2);
            var roads=new Routes();
            var square=town.Center+Vector2.right*6;
            var house=new Structure(0,"PostOffice","North",town.Center+Vector2.up*5.2f,0,4,roads,town.Center);
            var target=new Structure(1,"PostOffice","South",square-Vector2.up*11,180,4,roads,town.Center);
            var ai=new Commander(new Force(-1,field.Yard,"Test",0),field.Layout.relays,new[]{house,target},towns:new[]{town});
            var desk=new CommandPost();
            int tick=1, upper=Upstairs(house);
            var first=Station(desk,field,Role.Line,house.Door,tick);
            var second=Station(desk,field,Role.Line,house.Door,tick);
            var lookout=second.People[1];
            lookout.Position=house.Door;
            second.Accepted=new OrderDetails { Kind=Intent.Garrison,Building=house.Id,OrderedAt=tick };
            desk.Receive(ReachWindow(field,house,first.Leader,0,ref tick),tick);
            desk.Receive(ReachWindow(field,house,lookout,upper,ref tick),tick);
            var spare=Station(desk,field,Role.Line,square+Vector2.up*3,tick);
            var entry=desk.Units[spare.Id];
            Sighting Seen(int post,int at) => new(600+post,at,"South",target.Post(post),Vector2.up,
                Profile.Roster[(int)Role.Line],post);
            desk.Receive(Seen(upper,tick),tick);
            ai.Think(desk,tick,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==target.Id),"No entry with two covering squads");
            entry.Acknowledged=++entry.Issued;
            entry.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=tick,Building=target.Id },target.Door);
            entry.EnRoute=true;

            void DamageAndRepair(Structure b,Vector2 origin)
            {
                b.BreakOrigin=origin;
                b.Integrity=.7f;
                Commander.TownDamage(b,++tick,ai,null);
                b.Integrity=1;
            }
            void StillCovered(string failure)
            {
                ai.Think(desk,tick,false);
                Require(!ai.Orders.Exists(d=>d.Group==entry.Id),failure);
            }

            var late=Seen(0,++tick);
            DamageAndRepair(target,target.ToWorld(new Vector2(-.8f,-.6f)));
            desk.Receive(late,tick);
            StillCovered("A newer sighting from a lost window displaced a live upstairs contact");
            DamageAndRepair(house,house.ToWorld(new Vector2(-.8f,-.6f)));
            first.Leader.LosePost(field,tick);
            second.Leader.Duty=Duty.Moving;
            desk.Receive(new RollCall(second,tick),tick);
            Require(!Commander.ReportedWatch(desk.Units[first.Id],house,0,tick) && desk.Units[second.Id].EnRoute &&
                Commander.ReportedWatch(desk.Units[second.Id],house,upper,tick),"The upper sentry was not the sole lookout");
            StillCovered("A straggler disqualified the other squad's posted lookout");

            // The first squad returns to the other bay before the upper post is hit.
            int other=1;
            while (other<upper && house.Facing(other)!=house.Facing(0)) ++other;
            Require(other<upper,"No second ground floor window facing the target");
            var back=ReachWindow(field,house,first.Leader,other,ref tick);
            desk.Receive(back,tick);
            desk.Receive(Seen(upper,tick),tick);
            DamageAndRepair(house,house.Post(upper));
            lookout.LosePost(field,tick);
            desk.Receive(new RollCall(second,tick),tick);
            Require(!Commander.ReportedWatch(desk.Units[second.Id],house,upper,tick),
                "A fresh roll call renewed a member's pre-damage report");
            StillCovered("The surviving lower lookout could not take over the entry");

            var delayed=new RollCall(first,++tick);
            DamageAndRepair(house,house.Post(other));
            desk.Receive(delayed,tick);
            desk.Receive(back,tick);
            ai.Think(desk,tick,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Kind==Directive.Move && town.Contains(d.Point)),
                "Late reports from two repaired floors sustained an uncovered entry");
        }

        static void ArmedWatch(Battlefield field)
        {
            var town=new Town(field,2);
            var roads=new Routes();
            var square=town.Center+Vector2.right*6;
            var house=new Structure(0,"PostOffice","North",town.Center+Vector2.up*5.2f,0,4,roads,town.Center);
            var target=new Structure(1,"Farm","South",square-Vector2.up*11,180,3.7f,roads,town.Center);
            var ai=new Commander(new Force(-1,field.Yard,"Test",0),field.Layout.relays,new[]{house,target},towns:new[]{town});
            var desk=new CommandPost();
            int tick=1, upper=Upstairs(house);
            var team=Station(desk,field,Role.AntiArmor,house.Door,tick);
            var crew=desk.Units[team.Id];
            team.Accepted=new OrderDetails { Kind=Intent.Garrison,Building=house.Id,OrderedAt=tick };
            desk.Receive(ReachWindow(field,house,team.Leader,0,ref tick),tick);
            Require(crew.ArmedLauncher && !Commander.ReportedWatch(crew,house,0,tick),
                "A loaded launcher borrowed a rifle from outside the house");
            var escort=team.People[1];
            escort.Position=house.Door;
            desk.Receive(ReachWindow(field,house,escort,upper,ref tick),tick);
            Require(!Commander.ReportedWatch(crew,house,0,tick) && Commander.ReportedWatch(crew,house,upper,tick) &&
                Commander.ReportedWatch(crew,house,upper,tick,house.Window(upper)+Vector2.right*(escort.Range-1)) &&
                !Commander.ReportedWatch(crew,house,upper,tick,house.Window(upper)+Vector2.right*(escort.Range+1)),
                "The escort's weapon reached the wrong floor or fired beyond its range");
            var spare=Station(desk,field,Role.Line,square+Vector2.up*3,tick);
            var entry=desk.Units[spare.Id];
            desk.Receive(new Sighting(502,tick,"South",target.Post(0),Vector2.up,Role.Line),tick);
            ai.Think(desk,tick,false);
            Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==target.Id),"A loaded escort failed to cover entry");
            entry.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=tick,Building=target.Id },target.Door);
            entry.Acknowledged=++entry.Issued;
            entry.EnRoute=true;
            int rounds=escort.Ammo;
            escort.Ammo=0;
            team.LocalReports[escort.Slot]=new PersonReport(escort,++tick);
            ai.Think(desk,tick,false);
            Require(!ai.Orders.Exists(d=>d.Group==entry.Id),"An undelivered ammo change recalled the entry");
            desk.Receive(new RollCall(team,tick),tick);
            ai.Think(desk,++tick,false);
            Require(crew.ArmedLauncher && ai.Orders.Exists(d=>d.Group==entry.Id && d.Kind==Directive.Move),
                "The launcher or shared reserve sustained an empty escort's covering fire");
            escort.Ammo=rounds;
            team.LocalReports[escort.Slot]=new PersonReport(escort,++tick);
            desk.Receive(new RollCall(team,tick),tick);
            Require(Commander.ReportedWatch(crew,house,upper,tick),"Reloading failed to restore the escort's watch");
        }

        static void HouseCover(Vale vale,Battlefield field)
        {
            var town=new Town(field,1);
            var far=new Town(field,4);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            foreach (var (vehicle,blocked) in new[]{(false,false),(true,false),(false,true),(true,true)})
            {
                var desk=new CommandPost();
                var roads=new Routes();
                // The Quarry road divides the two shelters and the two possible entry lanes.
                var square=town.Center+new Vector2(-4,19);
                float side=vehicle ? 1 : -1;
                var offset=blocked ? new Vector2(side*22,23) : new Vector2(side*7,11);
                var reserve=new Structure(0,"Farm","Reserve",town.Center+offset,0,3.7f,roads,town.Center)
                    { Integrity=blocked ? 1 : 0 };
                var left=new Structure(1,"Farm","Left",square+new Vector2(-8,-9),180,3.7f,roads,town.Center);
                var right=new Structure(2,"Farm","Right",square+new Vector2(8,-9),180,3.7f,roads,town.Center);
                var target=new Structure(3,"Farm","Window",square+new Vector2(side*5,11),0,3.7f,roads,town.Center);
                var houses=new[]{reserve,left,right,target};
                var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,houses,towns:new[]{town,far});
                var a=Station(desk,field,Role.Line,left.Door,321);
                var b=Station(desk,field,Role.Line,right.Door,321);
                Register(desk,field,Role.Line,far.Center,1);
                desk.Receive(new Sighting(501,1,"Window",target.Post(0),Vector2.down,Role.Line),1);
                ai.Think(desk,321,false);
                for (int i=0;i<2;i++)
                {
                    var g=desk.Units[i];
                    var order=ai.Orders.Find(d=>d.Group==g.Id);
                    Require(order.Kind==Directive.Garrison && order.Building!=target.Id,"No friendly covering house");
                    ReportPost(g,houses[order.Building],321,vehicle || i==0 ? 8 : 0);
                }
                Section tank=null;
                if (vehicle)
                {
                    tank=Register(desk,field,Role.Tank,square-Vector2.up*26,621);
                    Register(desk,field,Role.Tank,vale.home,621);
                    ReportMove(desk.Units[4],621,town.Center);
                    ++desk.Units[4].Issued;
                    desk.Receive(new Sighting(502,621,"Armour",far.Center,Vector2.left,Role.Tank),621);
                }
                desk.Receive(new Sighting(501,621,"Window",target.Post(0),Vector2.down,Role.Line),621);
                ai.Think(desk,621,false);
                Require(ai.Orders.Exists(d=>d.Group==(vehicle ? 1 : 0) && d.Building==target.Id) &&
                    !ai.Orders.Exists(d=>d.Group==(vehicle ? 3 : 1)),
                    $"Entry lost cover, vehicle {vehicle}, blocked {blocked}, orders "+
                    string.Join(", ",ai.Orders.ConvertAll(d=>$"{d.Group} {d.Reason} {d.Building}")));

                var attacker=vehicle ? b : a;
                var entry=desk.Units[attacker.Id];
                var guard=desk.Units[vehicle ? 0 : 1];
                var shelter=houses[entry.Garrison];
                void BeginEntry(int tick,bool pending)
                {
                    ++entry.Issued;
                    entry.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=tick,Building=target.Id },target.Door);
                    if (pending) return;
                    entry.Acknowledged=entry.Issued;
                    entry.Garrison=-1;
                    entry.Held=0;
                    entry.EnRoute=true;
                    entry.ReportedAt=tick;
                }
                BeginEntry(621,vehicle);
                if (vehicle) tank.Leader.Health=Condition.Dead;
                ai.Think(desk,641,false);
                Require(!ai.Orders.Exists(d=>d.Group==entry.Id),"An undelivered loss cancelled a covered approach");
                if (vehicle)
                {
                    desk.Receive(new RollCall(tank,642),661);
                    if (blocked)
                    {
                        // The entry is still pending, so its last roll call also claims this shelter.
                        var relief=desk.Units[2];
                        ++relief.Issued;
                        relief.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=651,Building=shelter.Id },shelter.Door);
                    }
                }
                else if (blocked)
                {
                    ReportMove(guard,641,far.Center);
                    shelter.Integrity=0;
                    reserve.Integrity=.2f;
                }
                else
                {
                    var remote=new Structure(4,"Bunker","Away",far.Center,0,3,roads,far.Center);
                    Require(!ai.CanSpare(guard,desk,641,remote),"An assault counted as relief before reaching the door");
                    guard.Position=houses[guard.Garrison].Post(8);
                }
                if (!blocked)
                {
                    // A nearer house comes first in the survey, but the original shelter is still safe.
                    reserve.Integrity=1;
                    Require((reserve.Door-town.Center).sqrMagnitude<(shelter.Door-town.Center).sqrMagnitude,
                        "Missing closer alternate shelter");
                }
                ai.Think(desk,661,false);
                if (blocked && vehicle)
                {
                    Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==reserve.Id),
                        "A departing squad's old report overrode another squad's claim on its shelter");
                    void BlockReturn(int tick,Structure post)
                    {
                        entry.Acknowledged=++entry.Issued;
                        entry.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=tick,Building=post.Id },post.Door);
                        ReportAt(desk,attacker,shelter.Door,tick+300);
                        entry.Garrison=shelter.Id;
                        entry.EnRoute=true;
                        entry.Reply=OrderReply.HeldUp;
                    }
                    BlockReturn(661,reserve);
                    desk.Units[2].ReportedAt=961;
                    // The blocked approach and the other guard's claim expire independently.
                    int opens=guard.ReportedAt+CommandPost.Expiry;
                    ai.Think(desk,opens,false);
                    Require(!ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==guard.Garrison),
                        "A blocked return drew the last guard to shelter in another block");
                    ReportMove(desk.Units[2],opens+20,far.Center);
                    int retry=opens+300;
                    desk.Receive(new Sighting(501,retry,"Window",target.Post(0),Vector2.down,Role.Line),retry);
                    ai.Think(desk,retry,false);
                    Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==shelter.Id),
                        "A trailing member prevented the section from returning when the original shelter reopened");
                    continue;
                }
                if (blocked)
                {
                    Require(reserve.Capacity<entry.Present && ai.Orders.Exists(d=>d.Group==entry.Id && d.Kind==Directive.Move &&
                        town.Contains(d.Point) && !target.Contains(d.Point) && !reserve.Contains(d.Point)),
                        "A retreat with too few surviving posts failed to find open ground inside the flag");
                    continue;
                }
                Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==shelter.Id),
                    "An exposed entry continued after its cover was lost");
                ReportPost(entry,shelter,661,8);
                entry.EnRoute=false;
                entry.ReportedAt=guard.ReportedAt=661;
                guard.Position=houses[guard.Garrison].Post(0);
                desk.Receive(new Sighting(501,961,"Window",target.Post(0),Vector2.down,Role.Line),961);
                ai.Think(desk,961,false);
                Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==target.Id),
                    "A recalled section could not resume with fresh cover");
                BeginEntry(961,false);
                ReportMove(guard,981,far.Center);
                if (vehicle) entry.Entry=new EntryReport(target.Id,981,true,0);
                else ++entry.Issued;
                ai.Think(desk,981,false);
                Require(!ai.Orders.Exists(d=>d.Group==entry.Id),"Recall overrode a door fight or a newer order");
            }
        }

        static void TownRegroup(Vale vale,Battlefield field)
        {
            var town=new Town(field,1);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            foreach (bool replaced in new[]{false,true})
            {
                var roads=new Routes();
                var desk=new CommandPost();
                var houses=new System.Collections.Generic.List<Structure>();
                void Add(string model,float x,float y,float yaw=0)
                {
                    houses.Add(new Structure(houses.Count,model,model,town.Center+new Vector2(x,y),yaw,3.7f,roads,town.Center));
                }
                Add("Farm",-12,10,180);
                Add("Farm",4,10,180);
                Add("Farm",-9,30);
                var target=houses[2];
                var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,houses,towns:new[]{town});
                Station(desk,field,Role.Line,houses[0].Door,321);
                Station(desk,field,Role.Line,houses[1].Door,321);
                desk.Receive(new Sighting(501,1,"Window",target.Post(0),Vector2.down,Role.Line),321);
                ai.Think(desk,321,false);
                var entry=desk.Units[0];
                var guard=desk.Units[1];
                var shelter=houses[ai.Orders.Find(d=>d.Group==entry.Id).Building];
                var watch=houses[ai.Orders.Find(d=>d.Group==guard.Id).Building];
                ReportPost(entry,shelter,321,8);
                ReportPost(guard,watch,321);
                desk.Receive(new Sighting(501,621,"Window",target.Post(0),Vector2.down,Role.Line),621);
                ai.Think(desk,621,false);
                Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Building==target.Id),"No covered entry to recall");
                ++entry.Issued;
                entry.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=621,Building=target.Id },target.Door);
                guard.Position=watch.Post(8);

                // Block the fallback stations in the crew's own street.
                var center=town.BlockCenter(town.BlockAt(shelter.Door));
                for (int i=0;i<24;i++)
                {
                    float angle=i*Mathf.PI/12;
                    var offset=center-town.Center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*12;
                    Add("Bunker",offset.x,offset.y);
                }
                var team=Register(desk,field,Role.Medic,vale.home,631);
                var other=desk.Units[team.Id];
                team.LastReceived=++other.Issued;
                other.ApplyOrder(new OrderDetails { Kind=Intent.Garrison,OrderedAt=631,Building=shelter.Id },shelter.Door);
                ai.Think(desk,641,false);
                Require(ai.Orders.Exists(d=>d.Group==entry.Id && d.Kind==Directive.Move && d.Point==shelter.Door),
                    "A trapped squad kept advancing or moved into a blocked station");
                entry.Position=shelter.Door;
                ReportMove(entry,641,shelter.Door);
                entry.ReportedAt=941;
                team.Respond("Unable to proceed",OrderReply.Refused);
                var release=new RollCall(team,921);
                ai.Think(desk,941,false);
                Require(!ai.Orders.Exists(d=>d.Group==entry.Id),"An undelivered refusal freed the shelter");
                if (replaced)
                {
                    ReportMove(entry,951,vale.home);
                    entry.Garrison=-1;
                    entry.Held=0;
                }
                desk.Receive(release,961);
                var spare=Station(desk,field,Role.Line,shelter.Door,961);
                ai.Think(desk,961,false);
                int expected=replaced ? spare.Id : entry.Id;
                Require(ai.Orders.Exists(d=>d.Group==expected && d.Building==shelter.Id) &&
                    !ai.Orders.Exists(d=>d.Group!=expected && d.Building==shelter.Id) &&
                    (!replaced || !ai.Orders.Exists(d=>d.Group==entry.Id)),
                    "A released shelter was missed, claimed twice or reserved by a superseded withdrawal");
            }
        }

        static void VacatedHouse(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var house=new Structure(0,"Farm","House",town.BlockCenter(1),0,3.7f,new Routes(),town.Center);
            var force=new Force(-1,vale.home,"Test",0){ Supplies=300 };
            var desk=new CommandPost();
            var team=Station(desk,field,Role.Line,house.Door,1);
            var ai=new Commander(force,vale.relays,new[]{house},towns:new[]{town});
            Sighting Seen(int key,int tick,Vector2 point) => new(key,tick,"Window",point,Vector2.down,Role.Line);
            desk.Receive(Seen(501,5,house.Post(0)),10);
            ai.Think(desk,10);
            Require(ai.Fortifying==null && !ai.Orders.Exists(d=>d.Kind==Directive.Garrison),
                "The only guard entered a reported enemy house");
            team.Leader.See(Seen(501,20,vale.home));
            desk.Receive(new RollCall(team,21),21);
            ai.Think(desk,21,reviewField:false);
            team.Leader.See(Seen(502,30,vale.home));
            desk.Receive(new RollCall(team,31),31);
            desk.Receive(Seen(501,15,house.Post(0)),32);
            ai.Think(desk,32);
            Require(ai.Fortifying==town && ai.Orders.Exists(d=>d.Kind==Directive.Garrison && d.Building==house.Id),
                "An old marker restored pressure after a newer report placed its subject outside");
            desk.Receive(Seen(501,41,house.Post(0)),41);
            ai.Think(desk,41,reviewField:false);
            Require(ai.Fortifying==null,"A fresh return to the window was ignored");
            desk.ConfirmSurrender(new(){501},house.Center,42,42);
            ai.Think(desk,42,reviewField:false);
            Require(ai.Fortifying==town,"Confirmed surrender kept the flag under pressure");
            desk.Receive(Seen(503,43,house.Post(0)),43);
            ai.Think(desk,642,reviewField:false);
            Require(ai.Fortifying==null,"Dropping an expired approach also erased the remaining pressure");
            ai.Think(desk,643,reviewField:false);
            Require(ai.Fortifying==town,"Last decision's pressure stayed on the flag after expiry");
        }

        static void TownEngineering(Vale vale,Battlefield field)
        {
            var flags=new[]{new Town(field,0),new Town(field,4)};
            var desk=new CommandPost();
            var crews=new System.Collections.Generic.List<Section>();
            foreach (var town in flags)
            {
                for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
                crews.Add(Station(desk,field,Role.Line,town.BlockCenter(1),1));
            }
            var force=new Force(-1,vale.home,"Test",0){ Personnel=Profile.Roster[(int)Role.AntiArmor].Personnel };
            var ai=new Commander(force,vale.relays,towns:flags);
            force.Supplies=force.UnitCost(Role.AntiArmor)+Skirmish.Price(Works.MGNest)-1;
            ai.Think(desk,1,reviewField:false);
            Require(ai.Fortifying==null && ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.AntiArmor),
                "A gun pit spent the relief team's supplies");
            ++force.Supplies;
            ai.Think(desk,101,reviewField:false);
            var pit=ai.Orders.Find(d=>d.Kind==Directive.Build && d.Type==Works.MGNest);
            var first=ai.Fortifying;
            Require(first!=null && first.Contains(pit.Point) && ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.AntiArmor),
                "Surplus supplies failed to fund simultaneous relief and engineering");
            var gun=new Structure(0,"MGNest","Pit",pit.Point,pit.Yaw,Blueprint.Of(pit.Type).Radius,new Routes(),first.Center);
            Require(gun.Faces(0,force.Size.Mirror(force.Yard)) && first.Contains(gun.Door),
                "Gun faced its own base or drew the guard outside the flag");
            ai.Placed(false);
            ai.Think(desk,201,reviewField:false);
            Require(ai.Fortifying!=null && ai.Fortifying!=first,"One blocked plot stopped construction at every flag");
            ai.Placed(true);
            ai.Think(desk,901,reviewField:false);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Line && d.Type==Works.Trench),"Missing free trench at the base");
            ai.Placed(true);
            foreach (var team in crews) ReportAt(desk,team,team.Leader.Position,1301);
            ai.Think(desk,1301,reviewField:false);
            Require(ai.Fortifying==first,"A blocked plot never reopened");
            var staffed=first==flags[0] ? flags[1] : flags[0];
            force.Supplies=500;
            Station(desk,field,Role.AntiArmor,staffed.BlockCenter(0),1501);
            ai.Think(desk,1501,reviewField:false);
            Require(ai.Fortifying==staffed,"The gun pit went to a full rifle section ahead of a crew that fits");
        }

        static void TownArmour(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            var home=vale.Size.Mirror(vale.home);
            var force=new Force(-1,home,"Test",0){ Personnel=30,Supplies=500 };
            var forward=new Site { Side=-1,Type=Works.ForwardBase,Position=Vector2.MoveTowards(town.Center,home,15) };
            force.Sites.Add(forward);
            var desk=new CommandPost();
            foreach (var role in new[]{Role.Line,Role.Line,Role.Guard,Role.AntiArmor,Role.AFV})
                Register(desk,field,role,home,1);
            force.Count=desk.Units.Count;
            var ai=new Commander(force,vale.relays,towns:new[]{town});
            bool OrdersAt(int tick,int index)
            {
                ai.Think(desk,tick,reviewField:false);
                return ai.Orders.Exists(d=>d.Kind==Directive.Base && d.Building==index) &&
                    ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.IFV);
            }
            Require(OrdersAt(1,1),"IFV not offered at the nearby town base");
            force.SelectBase(1);
            ai.PurchaseResult(Role.IFV,"Blocked",2,forward);
            Require(OrdersAt(302,0) && force.DeploymentBase==1,"Armour retried the blocked exit or changed the base during planning");
            force.SelectBase(0);
            Require(OrdersAt(1203,1),"A cleared forward base stayed excluded");

            var vehicle=Register(desk,field,Role.IFV,home,1203);
            ai.Think(desk,1203,false);
            Require(ai.Orders.Exists(d=>d.Group==vehicle.Id && d.Reason=="Support town" && town.Contains(d.Point) &&
                (d.Point-forward.Position).magnitude>forward.Plan.Yard),"IFV parked on the town FOB apron");

            var flank=new Town(field,0);
            var patrol=new CommandPost();
            var first=Register(patrol,field,force.LightTransport,home,1);
            var second=Register(patrol,field,force.LightTransport,home,1);
            var cannon=Register(patrol,field,Role.IFV,home,1);
            patrol.Receive(new Sighting(501,1,"Armour",town.Center,Vector2.left,Role.Tank),1);
            var planner=new Commander(force,vale.relays,towns:new[]{town,flank});
            planner.Think(patrol,1,false);
            bool Supports(Section unit,Town flag) => planner.Orders.Exists(d=>d.Group==unit.Id && flag.Contains(d.Point));
            Require(Supports(first,flank) && Supports(second,flank) && Supports(cannon,town),
                "Machine guns followed armour into town or the IFV abandoned the armoured approach");
            patrol.Receive(new Sighting(502,501,"Armour",flank.Center,Vector2.left,Role.Tank),501);
            planner.Think(patrol,501,false);
            Require(!planner.Orders.Exists(d=>d.Group==first.Id || d.Group==second.Id),
                "An escort was sent into reported armour when both flags were covered");
        }

        static void BaseGuns(Vale vale)
        {
            foreach (int side in new[]{1,-1})
            {
                var home=side>0 ? vale.home : vale.Size.Mirror(vale.home);
                var own=new Force(side,home,"Test",0,size:vale.Size) { Supplies=500, Personnel=30 };
                foreach (var type in new[]{Works.ForwardBase,Works.Clinic})
                    own.Sites.Add(new Site { Side=side,Type=type,Position=home });
                var ai=new Commander(own,vale.relays);
                var desk=new CommandPost();
                foreach (var type in new[]{Works.Outpost,Works.Trench,Works.MGNest,Works.Bunker})
                {
                    ai.Think(desk,13*60*Production.TicksPerSecond,reviewField:false);
                    var order=ai.Orders.Find(d=>d.Kind is Directive.Build or Directive.Line);
                    Require(order.Type==type && (order.Kind is Directive.Build or Directive.Line),"Base construction order missing");
                    if (type is Works.MGNest or Works.Bunker)
                    {
                        var plan=Blueprint.Of(type);
                        var gun=new Structure(0,plan.Model,plan.Name,order.Point,order.Yaw,plan.Radius,new Routes(),home);
                        int slit=type==Works.Bunker ? 1 : 0;
                        Require(gun.Faces(slit,own.Size.Mirror(home)) && !gun.Faces(slit,home),"Base gun faced its own yard");
                    }
                    ai.Placed(true);
                }
            }
        }

        static void ForwardWorks(Vale vale,Battlefield field)
        {
            var town=new Town(field,2);
            for (int i=0;i<Town.Seconds;i++) town.Advance(false,true);
            var desk=new CommandPost();
            var force=new Force(-1,vale.home,"Test",0)
                { Supplies=Skirmish.Price(Works.ForwardBase),Personnel=Skirmish.StaffCost(Works.ForwardBase) };
            var ai=new Commander(force,vale.relays,towns:new[]{town});
            ai.Think(desk,Production.TicksPerSecond*60,reviewField:false);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Line && d.Type==Works.Trench),"Missing opening trench");
            ai.Placed(true);
            int tick=6*60*Production.TicksPerSecond;
            Direction Plan()
            {
                tick+=500;
                ai.Think(desk,tick,reviewField:false);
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
            var outside=Direction.Line(Works.Trench,new(){Vector2.left*10,Vector2.left*4});
            Require(!game.LayLine(force,outside).Success && force.Works.Count==before+2 &&
                wire.Path[0]==a+offset && wall.Path[0]==a && wall.Path[1]==b && cut.Path[0]==a && cut.Path[1]==b,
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
            var town=new Town(field,2);
            var desk=new CommandPost();
            var team=Register(desk,field,Role.Line,vale.home,1);
            var house=new Structure(0,"Farm","House",town.BlockCenter(2)+new Vector2(8,-10),0,3.7f,new Routes(),town.Center);
            Require(town.BlockAt(house.Door)==2 && town.BlockAt(house.Center)==2,"Cover must stay on the guard’s street");
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,new[]{house},towns:new[]{town});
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

        static void TownReports(Vale vale,Battlefield field)
        {
            var near=new Town(field,2);
            var far=new Town(field,4);
            for (int i=0;i<=Town.Seconds;i++) near.Advance(false,true);
            var desk=new CommandPost();
            var ai=new Commander(new Force(-1,vale.home,"Test",0),vale.relays,towns:new[]{near,far});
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
            ai.Think(desk,241,false);
            Require(ai.Orders.Count==0,"Reissued a blocked approach to the same report");
            ai.Think(desk,321,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==1 && far.Contains(ai.Orders[0].Point),
                "An old contact kept the spare from an open flag");

            // The leader can still reach a block on a short route.
            var destination=ai.Orders[0].Point;
            var start=Vector2.MoveTowards(far.Center,near.Center,Town.SearchRadius+10);
            foreach (var member in team.People)
            {
                member.Position=start;
                team.LocalReports[member.Slot]=new PersonReport(member,521);
            }
            team.LastOrder=team.LastReceived=++spare.Issued;
            team.Accepted=new OrderDetails { Kind=Intent.Move,OrderedAt=321 };
            team.Destination=destination;
            team.Respond("Stopping short",OrderReply.Short);
            team.Leader.Duty=Duty.Moving;
            desk.Receive(new RollCall(team,521),521);
            ai.Think(desk,521,false);
            Require(ai.Orders.Count==0,"A route ending short was abandoned while still moving");
            team.Leader.Duty=Duty.Waiting;
            team.People[1].Duty=Duty.Moving;
            team.LocalReports[1]=new PersonReport(team.People[1],541);
            desk.Receive(new RollCall(team,541),541);
            relief.Busy=false;
            ReportAt(desk,reserve,start,541);
            ai.Think(desk,541,false);
            Require(spare.EnRoute && !ai.Orders.Exists(d=>d.Group==1 && d.Point==destination) &&
                ai.Orders.Exists(d=>d.Group==2 && far.Contains(d.Point)),"Failed trip kept the open block reserved");

            // The replacement stalls too. A pending hold order
            // at the flag cannot stand in for an incoming section.
            ++spare.Issued;
            spare.ApplyOrder(new OrderDetails { Kind=Intent.Hold,OrderedAt=561 },far.Center);
            var held=ai.Orders.Find(d=>d.Group==relief.Id).Point;
            ReportMove(relief,541,held,OrderReply.HeldUp);
            relief.ReportedAt=741;
            ai.Think(desk,741,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==relief.Id && far.Contains(ai.Orders[0].Point) &&
                ai.Orders[0].Point!=held && far.BlockAt(ai.Orders[0].Point)==far.BlockAt(held),"A stalled trip or a pending hold reserved an empty flag");
            ReportMove(relief,741,relief.Position,OrderReply.Unreachable);
            ai.Think(desk,941,false);
            Require(ai.Orders.Count==0,"Repeated a blocked circuit of the flag");
            ai.Think(desk,961,false);
            Require(ai.Orders.Count==1 && ai.Orders[0].Group==relief.Id && near.Contains(ai.Orders[0].Point),
                "An expired guard report or a second blocked entry froze the remaining section");
        }

        static void InterruptedExpansion(Vale vale,int warmup,bool defended)
        {
            var game=new Skirmish(vale);
            var alder=game.Company.Yard;
            float yard=Skirmish.BaseReach(game.Company.Sites[0]);
            // Test the full march separately from an attack on a defended yard.
            // Defenders can now repel the attackers before they reach 48 m.
            if (!defended)
                foreach (var team in game.Teams(1)) team.HoldFire=true;
            int incoming=0,outgoing=0,friendlyHits=0;
            Shot lastFriendly=default;
            var thorn=game.Rival.Yard;
            // A local interruption must not stall the rest of the match.
            for (int i=0;i<270*20+warmup;++i) game.Tick();
            var at=thorn+(alder-thorn).normalized*40;
            if (game.Map.Routes.Nearest(at,Travel.Foot,out var open,10)) at=open;
            game.StageCheck(1,Role.Medic,at);
            bool responded=false, resumed=false;
            float closest=float.PositiveInfinity;
            // Red Salt puts the yards 1.28 km apart. Require all three stops
            // and a real attack on time, then allow the pair its final march.
            int advance=game.Ticks+603*Production.TicksPerSecond;
            int limit=advance;
            while (game.Ticks<limit && game.Winner==0)
            {
                game.Tick();
                if (game.LastCommandTick==game.Ticks)
                    foreach (var order in game.Resident.Orders)
                    {
                        if (order.Group<0) continue;
                        responded|=order.Reason=="Defend the base";
                        resumed|=responded && order.Reason=="Form up";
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
                        if (shot.Tick!=game.Ticks || shot.Weapon!=Weapon.Rifle) continue;
                        if (shot.Side==-1 && (shot.Impact.Ground()-alder).sqrMagnitude<=yard*yard) ++incoming;
                        if (shot.Side==1 && (shot.Muzzle.Ground()-alder).sqrMagnitude<=yard*yard) ++outgoing;
                    }
                if ((advance-game.Ticks)%Production.TicksPerSecond!=0) continue;
                foreach (var team in game.Teams(-1))
                    if (team.Role==Role.Line && !team.Safe && team.Leader.Mobile)
                        closest=Mathf.Min(closest,Vector2.Distance(team.Position,alder));
                bool reached=defended ? closest<=Person.RifleRange && incoming>0 && outgoing>0 : closest<48;
                if (game.Ticks==advance && !reached)
                {
                    var operations=game.Resident.Operations;
                    float leg=0;
                    foreach (var op in operations)
                        if (op.Kind==Approach.Stop && op.End>=0 && !op.Failed) leg=Vector2.Distance(op.Objective,alder);
                    Require(resumed && game.Resident.Secured==3 && closest<leg &&
                        operations[^1].Objective==alder && !operations[^1].Failed,
                        $"No attack beyond the third checkpoint by {game.Seconds:F0}s, nearest Line {closest:F1} m, last stop {leg:F1} m, regrouped {resumed}, secured {game.Resident.Secured}, yard {alder}, last {operations[^1].Kind} at {operations[^1].Objective} failed {operations[^1].Failed} from {operations[^1].Start*Skirmish.Step:F0}s");
                    // A probe sends the smaller group ahead before the Line moves.
                    // Allow one attack from its actual start, including that probe.
                    limit=operations[^1].Start+Commander.AdvanceTicks;
                }
                if (!reached) continue;
                Require(resumed && game.Resident.Secured==3,"Skipped local response, regrouping or checkpoint progression");
                Debug.Log($"Expansion offset {warmup} defended {defended}, nearest Line {closest:F1} m at {game.Seconds:F0}s, yard rifle shots in/out {incoming}/{outgoing}");
                return;
            }
            string trace="";
            if (friendlyHits>0)
                trace+=$" [{friendlyHits} direct hits on friendly infantry, last {lastFriendly.Weapon} from {lastFriendly.Muzzle} to {lastFriendly.Impact} fired at {lastFriendly.Tick}]";
            foreach (var op in game.Resident.Operations)
                trace+=$" [{op.Start*Skirmish.Step:F0}–{op.End*Skirmish.Step:F0}s {op.Kind} at {op.Objective} roster strength {op.Committed} to {op.Left} {(op.Failed ? "failed" : "")}]";
            foreach (var g in game.ResidentDesk.Units)
                if (g.Ready && g.Stats.Human) trace+=$" [{g.Id} {g.Role} {g.Position} to {g.Destination} {g.Activity}]";
            Require(false,$"Expansion stalled after distraction (offset {warmup}, defended {defended}, shots {incoming}/{outgoing}): {game.Resident.Secured} stops, "+
                $"nearest Line {closest:F1} m at {game.Seconds:F0}s, response {responded}, resumed {resumed}.{trace}");
        }

        static void PlotClearance(Skirmish game,Vector2 at)
        {
            var force=game.Company;
            // Only the padded corners of these two bunkers touch.
            var site=new Site { Type=Works.Bunker,Position=at+new Vector2(4.7f,4.7f),Yaw=90,Name="East" };
            var planned=new Assignment { Type=site.Type,Start=site.Position,Yaw=site.Yaw };
            force.Sites.Add(site);
            force.Works.Add(planned);
            var reports=game.Headquarters.Contacts;
            reports[-1]=new Sighting(-1,game.Ticks-1200,"Scout",at+Vector2.right*7,Vector2.left,Role.Line);
            reports[-2]=new Sighting(-2,game.Ticks,"Scout",at+Vector2.up*3,Vector2.down,Role.Line);
            string Check() => game.Placement(force,Works.Bunker,at,0);
            Require(Check()==Skirmish.NearEnemy && game.NearestThreat(force,at,150,out var threat) && threat==reports[-2].Position,
                "The footprint hid a threat or the gun turned toward the first report");
            reports.Remove(-2);
            Require(Check()=="Blocked by East","A stale report masked the footprint blocker");
            int cutoff=game.Ticks-10*Production.TicksPerSecond;
            Sighting Report(int tick) => new(-1,tick,"Scout",at+Vector2.right*7,Vector2.left,Role.Line);
            reports[-1]=Report(cutoff+1);
            Require(Check()==Skirmish.NearEnemy,"The contact expired a tick early");
            reports[-1]=Report(cutoff);
            Require(Check()=="Blocked by East","The contact still blocked construction after ten seconds");
            reports.Remove(-1);
            Require(Check()=="Blocked by East","Missed an existing rotated corner or named the planned work first");
            site.Lost=true;
            Require(Check()=="Blocked by planned bunker","Missed a planned corner after the site was lost");
            force.Sites.Remove(site);
            force.Works.Remove(planned);
        }

        static void Engineering(Vale vale,Battlefield field)
        {
            var game=new Skirmish(vale);
            var line=game.Groups[0];
            var spot=game.FindSite(game.Company,Works.Bunker,line.Position,0,10);
            Require(spot.HasValue,"Missing defence plot");
            var at=spot.Value;
            game.Company.Supplies=Skirmish.Price(Works.Bunker);
            PlotClearance(game,at);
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
            var ai=new Commander(own,vale.relays);
            ai.Think(desk,tick,false);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit),"Urgent reports spent the engineering budget");
            ai.Think(desk,tick);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Recruit) &&
                !ai.Orders.Exists(d=>d.Kind==Directive.Recruit && Profile.Retired(d.Role)),
                "The construction backlog displaced normal recruitment");

            AddVehicles(own,field,desk,tick,new[]{Role.IFV,Role.Tank});
            Register(desk,field,Role.Mortar,vale.home,tick);
            foreach (var role in new[]{Role.Scout,Role.Engineer})
            {
                own.Count=desk.Units.Count;
                ai.Think(desk,tick,reviewField:false);
                Require(ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role),"Missing support purchase: "+role);
                Register(desk,field,role,vale.home+Vector2.up*60,tick);
            }
            own.Count=desk.Units.Count;
            ai.Think(desk,tick);
            foreach (var g in desk.Units)
                if (g.Role is Role.Scout or Role.Engineer)
                    Require(ai.Orders.Exists(d=>d.Kind==Directive.Move && d.Group==g.Id) &&
                        !ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==g.Role),
                        "Deployed support ignored or purchased twice: "+g.Role);
        }

        static void PurchasePriorities(Vale vale,Battlefield field,Faction faction)
        {
            var own=new Force(-1,vale.home,"Test",0,faction:faction) { Personnel=20 };
            var desk=new CommandPost();
            var ai=new Commander(own,vale.relays);
            bool Wants(Role role) => ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role);
            own.Supplies=own.UnitCost(Role.AntiArmor)-1;
            ai.Think(desk,1,reviewField:false);
            Require(Wants(Role.Line),faction+" delayed affordable infantry");
            desk.Receive(new Sighting(42,2,"Test",vale.home+Vector2.right*40,Vector2.left,Role.IFV),2);
            ai.Think(desk,2,reviewField:false);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit),faction+" spent the anti-armour reserve");
            ++own.Supplies;
            ai.Think(desk,3,reviewField:false);
            Require(Wants(Role.AntiArmor),faction+" ignored affordable anti-armour");
            LauncherLoss(own,vale,field);

            desk=new CommandPost();
            desk.Receive(new Sighting(43,4,"Patrol",vale.home+Vector2.right*100,Vector2.left,Role.Line),4);
            foreach (var role in new[]{Role.Line,Role.Line,Role.Guard,Role.AntiArmor})
                Register(desk,field,role,vale.home,4);
            own.Count=desk.Units.Count;
            ai=new Commander(own,vale.relays,towns:new[]{new Town(field,0),new Town(field,1),new Town(field,2),new Town(field,3)});
            const Role relief=Role.Line;
            own.Supplies=own.UnitCost(relief);
            ai.Think(desk,4,reviewField:false);
            Require(Wants(relief),faction+" missed the relief section for the flags");
            Register(desk,field,relief,vale.home,5);
            ++own.Count;
            var next=own.LightTransport;
            own.Supplies=own.UnitCost(next);
            ai.Think(desk,5,reviewField:false);
            Require(Wants(next) && !ai.Orders.Exists(d=>d.Kind==Directive.Recruit && !own.Offers(d.Role)),
                faction+" waited for unavailable vehicles or skipped "+next);
            desk.Receive(new Sighting(44,6,"Armour",vale.home+Vector2.right*100,Vector2.left,Role.Tank),6);
            ai.Think(desk,6,reviewField:false);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit),faction+" spent the tank reserve on a machine gun");
            own.Supplies=own.UnitCost(Role.Tank);
            ai.Think(desk,7,reviewField:false);
            Require(Wants(Role.Tank),faction+" did not back the launcher with a tank");
        }

        static void LauncherLoss(Force own,Vale vale,Battlefield field)
        {
            var flag=new Town(field,2);
            var other=new Town(field,4);
            for (int i=0;i<Town.Seconds;i++) flag.Advance(false,true);
            var desk=new CommandPost();
            var squad=Station(desk,field,Role.AntiArmor,flag.BlockCenter(0),1);
            var ai=new Commander(own,vale.relays,towns:new[]{flag,other});
            desk.Receive(new Sighting(501,1,"Armour",flag.Center,Vector2.left,Role.Tank),1);
            bool Replacing(int tick)
            {
                ai.Think(desk,tick,reviewField:false);
                return ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==Role.AntiArmor);
            }
            var lead=squad.People[0];
            lead.Health=Condition.Dead;
            Require(!Replacing(2),"An undelivered launcher loss changed production");
            void Report(int tick)
            {
                squad.LocalReports[0]=new PersonReport(lead,tick);
                desk.Receive(new RollCall(squad,tick),tick);
            }
            Report(3);
            Require(Replacing(3),"Survivors without a launcher filled the anti-armour quota");
            lead.Health=Condition.Fit;
            lead.Ammo=0;
            Report(4);
            Require(Replacing(4),"An empty launcher counted as ready");
            lead.Ammo=squad.Stats.PersonalStores;
            Report(5);
            Require(!Replacing(5),"Reloaded launcher did not restore coverage");
            lead.Health=Condition.Dead;
            Report(6);
            var relief=Register(desk,field,Role.AntiArmor,other.Center+Vector2.right*(Town.SearchRadius+5),6);
            ai.Think(desk,6,false);
            Require(ai.Orders.Exists(d=>d.Group==relief.Id && flag.Contains(d.Point)) &&
                !ai.Orders.Exists(d=>d.Group==squad.Id && !flag.Contains(d.Point)),
                "A surviving rifleman suppressed the armed response to a reported tank");
        }

        static void Reinforcements(Vale vale,Battlefield field)
        {
            var own=new Force(-1,vale.home,"Test",0){ Supplies=250, Personnel=30 };
            var second=new Site { Side=-1, Type=Works.ForwardBase, Position=vale.home+Vector2.right*60 };
            own.Sites.Add(second);
            var desk=new CommandPost();
            var ai=new Commander(own,vale.relays);
            void Fill(Site site)
            {
                for (int i=0;i<Production.QueueLimit;i++)
                    own.Queue.Add(new Production { Role=Role.Medic, Source=site, Left=200 });
                own.Reserved+=Production.QueueLimit;
            }
            Fill(own.Depot);
            ai.Think(desk,1);
            int select=ai.Orders.FindIndex(d=>d.Kind==Directive.Base && d.Building==1);
            Require(select>=0 && ai.Orders.FindIndex(d=>d.Kind==Directive.Recruit && d.Role==Role.Line)>select &&
                own.DeploymentBase==0,"No order at the open FOB, or planning changed deployment");
            second.Lost=true;
            ai.Think(desk,1);
            Require(!ai.Orders.Exists(d=>d.Kind is Directive.Base or Directive.Recruit),"Recruited from a lost or full FOB");
            second.Lost=false;
            Fill(second);
            ai.Think(desk,1);
            Require(!ai.Orders.Exists(d=>d.Kind is Directive.Base or Directive.Recruit),"Overfilled the second queue");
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
            var ai=new Commander(own,vale.relays);
            desk.Receive(new Sighting(42,1,"Test",remote+Vector2.up*10,Vector2.left,Role.Warden),1);
            ai.Think(desk,1,false);
            Require(ai.Attacks==0 && ai.Orders.Exists(d=>d.Group==first.Id && Vector2.Distance(remote,d.Point)<18) &&
                ai.Orders.Exists(d=>d.Group==second.Id && Vector2.Distance(home,d.Point)<18),"Coverage duplicated or left the base exposed");
            desk.Receive(new Sighting(42,301,"Test",home,Vector2.left,Role.Warden),301);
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
            // Keep routine freight away from the opposing starting platoon.
            var at=flat.Size.Center;
            var crew=game.StageCheck(-1,Role.Mortar,at);
            var truck=game.StageCheck(-1,Role.Hauler,at+Vector2.right*25);
            // Staged fixtures suppress reports by default. Let the desk learn
            // of a depleted reserve and deliver through the normal radio.
            crew.Reserve=0;
            crew.NextReport=truck.NextReport=2;
            game.ResidentDesk.Receive(new RollCall(crew,1),1);
            game.ResidentDesk.Receive(new RollCall(truck,1),1);
            var record=game.ResidentDesk.Units[truck.Id];
            var post=game.ResidentDesk.Units[crew.Id];
            for (int i=0;i<280 && crew.Reserve==0;++i) game.Tick();
            Require(record.Issued==1 && truck.Reserve<truck.Capacity && crew.Reserve>0 && post.Issued==0,
                $"No single-order delivery: {record.Issued} orders, {truck.Reserve} aboard, {crew.Reserve} delivered, "+
                $"{truck.Position} to {record.Destination} for {crew.Position}, {record.Activity}, crew {post.Activity} ({post.Issued} orders)");
            EmptySquadMeetsStandoffTruck(game);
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
                team.Leader.Ammo=0;
                if (role==Role.AntiArmor) team.Leader.Strain=.3f;
                else foreach (var member in team.People) member.Ammo=0;
                var enemy=blocked ? Vector2.MoveTowards(fight,home,35) : fight;
                void Review(int tick,bool contact=true)
                {
                    ReportAt(desk,team,team.Position,tick);
                    desk.Receive(new RollCall(truck,tick),tick);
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
                    Review(202+Skirmish.ContactWindow,false);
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
        }

        static void AmbulanceArrival()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat);
            var at=flat.Size.Center;
            // A straggler fell away from the squad's destination. Otherwise
            // Alongside's formation spacing masks the occupied pickup point.
            var crew=game.StageCheck(-1,Role.Mortar,at+Vector2.up*25);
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
            var work=new Assignment { Type=Works.Bunker,Side=-1,Start=home+Vector2.up*60 };
            own.Works.Add(work);
            own.Works.Add(new Assignment { Type=Works.Bunkhouse,Side=-1,Start=home+Vector2.up*30 });
            var injury=Register(reports,field,Role.Line,home+Vector2.right*70,1,Condition.Injured);
            var fallen=Register(reports,field,Role.Line,home+Vector2.up*80,1,Condition.Dead);
            var low=Register(reports,field,Role.Guard,home+Vector2.right*90,1,reserve:0);
            var ambulance=Register(reports,field,Role.Ambulance,home,1);
            var medic=Register(reports,field,Role.Medic,home,1);
            var truck=Register(reports,field,Role.Hauler,home,1);
            var spare=Register(reports,field,Role.Hauler,home+Vector2.left*15,1);
            var held=Register(reports,field,Role.Hauler,low.Position-Vector2.right*20,0);
            held.Accepted.Kind=Intent.Hold;
            held.LastOrder=held.LastReceived=reports.Units[held.Id].Issued=1;
            reports.Receive(new RollCall(held,1),1);
            bool Sent(Section team,Vector2 point,float radius=1) =>
                ai.Orders.Exists(d=>d.Group==team.Id && Vector2.Distance(point,d.Point)<radius);
            ai.Think(reports,1,false);
            Require(!ai.Orders.Exists(d=>d.Group==held.Id),"service dispatcher diverted a held truck");
            Require(Sent(ambulance,injury.People[0].Position) && Sent(medic,fallen.People[0].Position),
                "Recovery and field care did not split the calls");
            Require(Sent(truck,low.Position) && !ai.Orders.Exists(d=>d.Group==spare.Id),
                "Reserve refill duplicated or ignored");
            Require(!ai.Orders.Exists(d=>d.Group<0),"An urgent service pass spent resources");

            var record=reports.Units[truck.Id];
            record.Issued++;
            ai.Think(reports,101,false);
            Require(!ai.Orders.Exists(d=>d.Group>=ambulance.Id),"Repeated pending or recent service order");
            truck.LastReceived=truck.LastOrder=record.Issued;
            truck.Accepted=new OrderDetails { Kind=Intent.Move,OrderedAt=1 };
            truck.Respond("Delivery delayed",OrderReply.Unreachable);
            reports.Receive(new RollCall(truck,201),201);
            ai.Think(reports,201,false);
            Require(Sent(spare,low.Position) && !Sent(truck,low.Position),"Failed delivery was not reassigned");

            var depot=new Site { Type=Works.Depot,Position=home+Vector2.up*48,Side=-1,Ammo=200,Reported=200,ReportedAt=501 };
            own.Sites.Add(depot);
            truck.Reserve=0;
            truck.Respond("Ready");
            reports.Receive(new RollCall(truck,501),501);
            own.Works.Clear();
            ai.Think(reports,501,false);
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
            var ai=new Commander(own,vale.relays);
            var team=Register(desk,field,Role.AntiArmor,home+Vector2.up*80,1);
            var carrier=Register(desk,field,role,home+Vector2.right*90,1);
            var truck=Register(desk,field,Role.Hauler,home,1);
            own.Sites.Add(new Site { Type=Works.Depot,Side=-1,Position=carrier.Position,Ammo=200,Reported=0 });
            // A point with less than one usable refill must not cancel the dispatch.
            own.Sites.Add(new Site { Type=Works.Depot,Side=-1,Position=team.Position,Ammo=200,Reported=team.Stats.RoundCost-1 });
            // Full shared stores must not hide an empty lead or an empty carrier.
            team.People[0].Ammo=carrier.People[0].Ammo=0;
            desk.Receive(new RollCall(team,2),2);
            desk.Receive(new RollCall(carrier,2),2);
            ai.Think(desk,2,false);
            Require(ai.Orders.Exists(d=>d.Group==truck.Id && (d.Point-team.Position).sqrMagnitude<1) &&
                !ai.Orders.Exists(d=>d.Group==team.Id) &&
                ai.Orders.Exists(d=>d.Group==carrier.Id && (d.Point-home).sqrMagnitude<20*20),
                "Empty lead or carrier mistaken for available cargo support");
            carrier.People[0].Ammo=carrier.Stats.PersonalStores;
            ai.Think(desk,302,false);
            Require(ai.Orders.Exists(d=>d.Group==carrier.Id && d.Reason=="Recover and resupply"),
                "Unreported refill interrupted recovery");
            desk.Receive(new RollCall(carrier,303),303);
            ai.Think(desk,303,false);
            Require(!ai.Orders.Exists(d=>d.Group==carrier.Id),"Carrier immediately reversed its return");
            desk.Receive(new RollCall(team,603),603);
            desk.Receive(new RollCall(carrier,603),603);
            desk.Receive(new RollCall(truck,603),603);
            ai.Think(desk,603,false);
            Require(ai.Orders.Exists(d=>d.Group==carrier.Id && d.Reason.StartsWith("Support ")),
                "Restocked carrier did not rejoin");

            team.People[0].Ammo=team.Stats.PersonalStores;
            carrier.People[0].Ammo=0;
            desk.Receive(new RollCall(team,803),803);
            desk.Receive(new RollCall(carrier,803),803);
            desk.Receive(new RollCall(truck,803),803);
            ai.Think(desk,803,false);
            Require(ai.Orders.Exists(d=>d.Group==truck.Id && (d.Point-carrier.Position).sqrMagnitude is >=36 and <100) &&
                !ai.Orders.Exists(d=>d.Group==carrier.Id),"Delivery missed the empty carrier or sent it away");

            truck.Leader.Health=Condition.Dead;
            carrier.Leader.Ammo=carrier.Stats.PersonalStores;
            desk.Receive(new RollCall(truck,1003),1003);
            desk.Receive(new RollCall(carrier,1003),1003);
            ai.Think(desk,1003,false);
            team.Leader.Ammo=0;
            desk.Receive(new RollCall(team,1203),1203);
            ai.Think(desk,1203,false);
            Require(ai.Orders.Exists(d=>d.Group==carrier.Id && (d.Point-team.Position).sqrMagnitude<1),
                role+" failed to supply the empty launcher after the truck was lost");
        }

        static void LocalRecovery(Vale vale,Battlefield field)
        {
            var at=vale.home+Vector2.right*90;
            // Compare the same casualty reports with a working provider and after its loss.
            foreach (var provider in new[]{Works.Depot,Works.Outpost,Works.Bunkhouse})
            {
                var own=new Force(-1,vale.home,"Test",0) { Personnel=6 };
                var desk=new CommandPost();
                var ai=new Commander(own,vale.relays);
                var post=new Site { Type=provider,Side=-1,Position=at,Ammo=120,Reported=120 };
                own.Sites.Add(post);
                bool repair=provider==Works.Depot;
                var team=Register(desk,field,repair ? Role.Tank : Role.Line,at,1);
                if (repair) team.Leader.Injuries=Profile.Durability(team.Role)/2;
                else for (int i=team.People.Length/2;i<team.People.Length;i++)
                {
                    team.People[i].Health=Condition.Dead;
                    team.LocalReports[i]=new PersonReport(team.People[i],2);
                }
                desk.Receive(new RollCall(team,2),2);
                ai.Think(desk,2,false);
                Require(!ai.Orders.Exists(d=>d.Group==team.Id),"Abandoned local recovery at "+provider);
                post.Lost=true;
                desk.Receive(new RollCall(team,202),202);
                ai.Think(desk,202,false);
                Require(ai.Orders.Exists(d=>d.Group==team.Id && (d.Point-vale.home).sqrMagnitude<30*30 &&
                    d.Reason==(repair ? "Return for repairs" : "Recover and resupply")),
                    "No fallback after losing "+provider);
            }

            var force=new Force(-1,vale.home,"Test",0);
            var reports=new CommandPost();
            var commander=new Commander(force,vale.relays);
            var vehicle=Register(reports,field,Role.IFV,at,1);
            var truck=Register(reports,field,Role.Hauler,at+Vector2.up*8,1,reserve:100);
            void Review(int tick,int damage)
            {
                vehicle.Leader.Injuries=damage;
                reports.Receive(new RollCall(vehicle,tick),tick);
                reports.Receive(new RollCall(truck,tick),tick);
                commander.Think(reports,tick,false);
            }
            Review(2,Profile.Durability(vehicle.Role)/2);
            Require(!commander.Orders.Exists(d=>d.Group==vehicle.Id),"Abandoned repairs beside loaded truck");
            Review(202,1);
            Require(!commander.Orders.Exists(d=>d.Group==vehicle.Id),"Interrupted the last repair");
            Review(402,0);
            Require(commander.Orders.Exists(d=>d.Group==vehicle.Id && d.Reason.StartsWith("Support ")),
                "Repaired vehicle did not return to duty");
        }

        static void StagedDelivery(Vale vale,Battlefield field)
        {
            var home=vale.home;
            foreach (bool stalled in new[]{false,true})
            {
                var own=new Force(-1,home,"Test",0);
                own.Depot.Ammo=200;
                var desk=new CommandPost();
                var ai=new Commander(own,vale.relays);
                var fight=home+(own.Size.Center-home).normalized*180;
                var tank=Register(desk,field,Role.Tank,fight,1);
                var truck=Register(desk,field,Role.Hauler,home,1,reserve:100);
                tank.Leader.Ammo=0;
                void Review(int tick)
                {
                    desk.Receive(new RollCall(tank,tick),tick);
                    desk.Receive(new RollCall(truck,tick),tick);
                    desk.Receive(new Sighting(501,tick,"Contact",fight,Vector2.left,Role.Line),tick);
                    ai.Think(desk,tick,false);
                }
                Review(2);
                var stop=ai.Orders.Find(d=>d.Group==truck.Id);
                Require(stop.Group==truck.Id && Vector2.Distance(stop.Point,tank.Position)>own.TruckReach &&
                    !ai.Orders.Exists(d=>d.Group==tank.Id),"An empty tank left before the driver staged");
                truck.Leader.Position=stop.Point;
                Review(202);
                var meet=ai.Orders.Find(d=>d.Group==tank.Id);
                Require(ai.Orders.Exists(d=>d.Group==tank.Id) && Vector2.Distance(meet.Point,truck.Position)<=own.TruckReach &&
                    !ai.Orders.Exists(d=>d.Group==truck.Id),"The tank waited beyond the parked truck's transfer range");
                if (!stalled)
                {
                    tank.Leader.Position=meet.Point;
                    Review(402);
                    Require(!ai.Orders.Exists(d=>d.Group==truck.Id || d.Group==tank.Id),"The rendezvous moved during transfer");
                    tank.Leader.Ammo=tank.Stats.PersonalStores;
                }
                Review(1102);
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
            if (towns!=null) Register(desk,field,Role.IFV,home,tick);
            Register(desk,field,Role.Line,home+Vector2.right*90,tick,Condition.Injured,0);
            own.Count=desk.Units.Count;
            own.Works.Add(new Assignment { Type=Works.Bunker,Side=-1,Start=home+Vector2.up*50 });
            own.Works.Add(new Assignment { Type=Works.Outpost,Side=-1,Start=home+Vector2.right*70 });
            var ai=new Commander(own,vale.relays,towns:towns);
            bool Wants(Role role)=>ai.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role);
            ai.Think(desk,tick);
            Require(!ai.Orders.Exists(d=>d.Kind is Directive.Recruit or Directive.Build or Directive.Line or Directive.ExpandFleet),
                "Spent the service reserve on a cheaper role");
            ++own.Supplies;
            ai.Think(desk,tick);
            Require(Wants(Role.Hauler),"Field shortage did not precede optional vehicle purchases");
            own.Supplies=300;
            own.Queue.Add(new Production { Role=Role.Hauler,Source=own.Depot,Left=60 });
            ++own.Reserved;
            ai.Think(desk,tick);
            Require(Wants(Role.Ambulance),"Queued transport counted twice or remote care ignored");
            ai.PurchaseResult(Role.Ambulance,"Blocked",tick);
            ai.Think(desk,tick);
            Require(!ai.Orders.Exists(d=>d.Kind==Directive.Recruit && Profile.Retired(d.Role)),"Blocked purchase requested a retired unit");
            own.Count=own.Slots-own.Reserved;
            own.Works.Clear();
            ai.Think(desk,tick);
            Require(ai.Orders.Exists(d=>d.Kind==Directive.Build && d.Type==Works.Bunkhouse) &&
                !ai.Orders.Exists(d=>d.Kind==Directive.Recruit),
                $"Service growth at {own.Count}+{own.Reserved}/{own.Slots}: "+string.Join(", ",ai.Orders.ConvertAll(d=>d.Reason)));
            own.Count=desk.Units.Count;
            ai.Think(desk,tick+300);
            Require(!Wants(Role.Ambulance),"Expired reports or finished work triggered support");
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
            var far=FieldSize.Standard.Mirror(home);
            var reports=new CommandPost();
            var own=new Force(-1,home,"Test",0) { Supplies=400, Personnel=40 };
            for (int i=0;i<5;++i) Register(reports,field,Role.Line,home,1);
            reports.BaseReport(0,far,true,1);
            var structures=new System.Collections.Generic.List<Structure>();
            var ai=new Commander(own,vale.relays,structures);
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
            var post=ai.Orders.Find(d=>d.Kind==Directive.Build && d.Type==Works.Outpost);
            Require(post.Kind==Directive.Build && Vector2.Distance(post.Point,advance[0].Point)<25,
                "No local construction order after arrival");
            ai.Placed(true);
            Refresh(1701);
            Require(ai.Secured==0,"Placement counted as finished construction");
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

        static void ContestedCheckpoint()
        {
            const int seed=89,contact=10000;
            // The reported contact contests this stop. ContestedProgression
            // exercises a live opponent with its own orders and timing.
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest),seed);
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
            while (game.Ticks<8*60*Production.TicksPerSecond && game.Winner==0 && ai.Secured==0)
            {
                // Keep the original stop contested through the next decision,
                // then let the sighting expire. The distant FOB gets no updates.
                if (retry<0 && game.Ticks%game.Rules.ReviewInterval==0)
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

        static void RetryWithReserves()
        {
            var vale=Vale.Load();
            var rules=new MatchRules(BattleMode.Conquest,rival:Difficulty.Easy);
            void Check(int spares,bool away=false)
            {
                var game=new Skirmish(vale,rules,89);
                var own=game.Rival;
                var desk=game.ResidentDesk;
                var ai=game.Resident;
                var ops=ai.Operations;
                // The two opening squads guard home and hold the latest stop.
                const int guardId=0;
                Require(desk.Units[guardId].Role==Role.Line && desk.Units[guardId+1].Role==Role.Line,
                    "Missing opening guard or checkpoint holder");
                for (int i=0;i<2+spares;i++)
                {
                    own.Personnel+=Profile.Roster[(int)Role.Line].Personnel;
                    own.Supplies+=own.UnitCost(Role.Line);
                    string error=game.Deploy(own,Role.Line,out _);
                    Require(error==null,"Could not muster retry groups: "+error);
                }

                // A pair without a spare does not set out in the first five minutes.
                int tick=5*60*Production.TicksPerSecond+1;
                void Review(int elapsed,bool followOrders=false)
                {
                    if (followOrders)
                        foreach (var d in ai.Orders)
                            if (d.Group>=0) desk.Units[d.Group].Position=d.Point;
                    tick+=elapsed;
                    foreach (var g in desk.Units) g.ReportedAt=tick;
                    ai.Think(desk,tick,planEconomy:false);
                }

                Review(0);
                for (int i=0;i<3;i++)
                {
                    Require(ops.Count>0 && ops[^1].Start==tick && ops[^1].Kind==Approach.Stop,
                        $"Expected checkpoint {i+1} before the base retry");
                    Review(rules.ReviewInterval,followOrders:true); // Form up.
                    Review(rules.ReviewInterval,followOrders:true); // Arrive.
                    // This command-only exercise never builds the planned outpost.
                    Review(1200,followOrders:true); // Hold the unfortified stop for the full minute.
                }
                int first=ops.Count-1;
                Require(ai.Secured==3 && ops[first].Key>0 && ops[first].Groups==2 && ops[first].End<0,
                    "Expected the opening pair to target a known base after three stops");
                var guard=desk.Units[guardId];
                void Retry(bool guardAway)
                {
                    // Leave the pair in place until the commander calls them back.
                    int attempt=ops.Count-1;
                    Review(rules.ReviewInterval);
                    Review(1400);
                    var failed=ops[attempt];
                    Require(failed.Failed && failed.End==tick,"Stalled base attempt did not fail");
                    if (guardAway) guard.Position=desk.Units[guardId+1].Position;
                    Review(1800);
                    var op=ops[^1];
                    Require(ops.Count==attempt+2 && op.Start==tick && op.End<0 && op.Key>0 &&
                        op.Key==failed.Key && desk.KnownBases.ContainsKey(op.Key-1),
                        $"No new retry at the failed base with {spares} spare groups");
                    int groups=0,members=0,home=0;
                    foreach (var g in desk.Units)
                    {
                        if (ai.Committed(g.Id)) { ++groups; members+=g.Present; }
                        else if (g.Ready && (g.Role is Role.Line or Role.Guard) &&
                            Vector2.Distance(g.Position,own.Yard)<60) ++home;
                    }
                    int reserves=guardAway ? 0 : spares;
                    float distance=Vector2.Distance(guard.Position,own.Yard);
                    Require(groups==2+reserves && op.Groups==groups,
                        $"Expected a pair plus {reserves} reserves on retry at {tick}, got {groups} groups, recorded {op.Groups}, guard {distance:F2} m from home");
                    Require(guard.Ready && guard.ReportedAt==tick && !ai.Committed(guardId),"Retry lost the reported guard");
                    Require(ai.Secured==3 && op.Groups<=4 && members<=24 && (guardAway ? home==0 : home>0),
                        $"Unsafe retry at {op.Start} with {op.Groups} groups, {members} members, home guards {home}, {ai.Secured} stops");
                    Require(op.Kind==ai.Chosen && ai.Flanking==(op.Kind is Approach.Flank or Approach.Feint),
                        $"A retry with {op.Groups} groups selected {ai.Chosen} but executed {op.Kind}");
                    Debug.Log($"Conquest base {op.Key} failed at {failed.End}, {op.Kind} retry at {op.Start} with "+
                        $"{op.Groups} groups including {reserves} reserves, {members} members, home guards {home}, "+
                        $"guard {distance:F2} m from home, {ai.Secured} stops");
                }
                Retry(away);
                if (!away) return;
                // Only the guard follows its order. The stalled pair must retry again.
                var orders=ai.Orders.FindAll(d=>d.Group==guardId);
                Require(orders.Count==1,"Expected the distant guard to be ordered home");
                guard.Position=orders[0].Point;
                Retry(false);
            }
            Check(2);
            Check(0);
            Check(2,away:true);
        }

        static void NormalProgression(Vale vale)
        {
            var game=new Skirmish(vale);
            bool supported=false, travelled=false;
            int built=0, carrierAt=-1;
            // An unopposed commander can finish the battle before the IFV.
            // Check the escort and forward construction in the opening.
            for (int t=0;t<16*60*Production.TicksPerSecond && game.Winner==0;++t)
            {
                game.Tick();
                if (t%100!=0) continue;
                foreach (var g in game.ResidentDesk.Units)
                {
                    if (!g.Ready) continue;
                    if (g.Role==game.Rival.LightTransport)
                    {
                        if (carrierAt<0) carrierAt=game.Ticks;
                        supported|=g.Task!=null && g.Task.StartsWith("Support ");
                        travelled|=Vector2.Distance(g.Position,game.Rival.Yard)>60;
                    }
                    Require(game.Rival.Offers(g.Role),"Rival fielded an unavailable unit: "+g.Role);
                }
                built=0;
                foreach (var b in game.Structures)
                    if (b.BuiltBy==-1 && !b.Collapsed && Vector2.Distance(b.Center,game.Rival.Yard)>50) ++built;
                if (game.Resident.Secured>=2 && built>=2 && supported && travelled)
                {
                    Debug.Log($"Rival carrier ready at {carrierAt*Skirmish.Step:F0}s, escort moving by {game.Seconds:F0}s");
                    return;
                }
            }
            Require(false,$"Normal progression: {game.Resident.Secured} stops, {built} forward structures, "+
                $"carrier support={supported}, travelled={travelled} at {game.Seconds:F0}s, "+
                $"{game.Rival.Personnel} people, {game.Rival.Supplies} stores, {game.Rival.Count}/{game.Rival.Slots} units: "+
                string.Join(", ",game.ResidentDesk.Units.ConvertAll(g=>g.Role.ToString())));
        }

        static void HoldoutEvacuation(Vale vale)
        {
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
            for (int i=0;i<Production.TicksPerSecond;i++) game.Tick();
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

        static void RoutinePosting(Vale vale,Battlefield field)
        {
            var force=new Force(-1,vale.home,"Test",0);
            var planner=new Commander(force,vale.relays);
            var desk=new CommandPost();
            var team=new Section(0,-1,Role.Line,"Watch",vale.home+Vector2.right*100,-1,field,100);
            desk.Register(team);
            var leader=team.Leader;
            desk.Receive(new RollCall(team,0),0);
            leader.Suppress(leader.Position+Vector2.up*20,.15f,1);
            desk.Receive(new RollCall(team,2),2);
            planner.Think(desk,2);
            Require(!planner.Orders.Exists(d=>d.Group==team.Id),"routine posting pulled a busy squad out of contact");
            for (int tick=3;tick<=100;tick++) leader.Step(field,tick);
            desk.Receive(new RollCall(team,101),101);
            planner.Think(desk,101);
            Require(!leader.UnderFire(101) && !planner.Orders.Exists(d=>d.Group==team.Id),
                "a single quiet report started a long transfer");
            for (int tick=102;tick<=240;tick++) leader.Step(field,tick);
            desk.Receive(new RollCall(team,241),241);
            planner.Think(desk,241);
            Require(planner.Orders.Exists(d=>d.Group==team.Id),"quiet squad never resumed its post");
        }

        // Under pressure the first carrier must still be followed by heavier armour.
        static void ContestedProgression(Vale vale)
        {
            var game=new Skirmish(vale);
            game.EnableDuel();
            int first=-1;
            for (int t=0;t<24*60*Production.TicksPerSecond && game.Winner==0;++t)
            {
                game.Tick();
                if (t%100!=0) continue;
                foreach (var group in game.ResidentDesk.Units)
                {
                    Require(game.Rival.Offers(group.Role),"Rival fielded an unavailable unit: "+group.Role);
                    if (!group.Ready) continue;
                    if (group.Role==game.Rival.LightTransport && first<0) first=game.Ticks;
                    if (group.Role is not (Role.IFV or Role.Tank)) continue;
                    Require(first>=0 && first<game.Ticks,"Skipped the carrier stage");
                    Debug.Log($"Contested carrier {first*Skirmish.Step:F0}s, {group.Role} {game.Seconds:F0}s");
                    return;
                }
            }
            Require(false,$"Contested match at {game.Seconds:F0}s: {game.Result}, "+
                $"{game.Rival.Personnel} people, {game.Rival.Supplies} stores, {game.Rival.Count}/{game.Rival.Slots} units: "+
                string.Join(", ",game.ResidentDesk.Units.ConvertAll(g=>g.Role.ToString())));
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
            var reports=new CommandPost();
            var own=MixedForce(vale,field,reports,tick);
            var buyer=new Commander(own,vale.relays);
            var models=new[]{own.LightTransport,Role.IFV,Role.Tank};
            foreach (var role in models)
            {
                own.Supplies=own.UnitCost(role)-1;
                buyer.Think(reports,tick);
                Require(!buyer.Orders.Exists(d=>d.Kind==Directive.Recruit),"Spent the reserve for "+role);
                ++own.Supplies;
                buyer.Think(reports,tick);
                Require(buyer.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role),
                    "Missing model or duplicate queued purchase: "+role);
                own.Queue.Add(new Production { Role=role,Source=own.Depot,Left=200 });
                ++own.Reserved;
            }
            own.Queue.Clear();
            own.Reserved=0;
            AddVehicles(own,field,reports,tick,models);
            var near=vale.home+Vector2.right*100;
            reports.BaseReport(0,near,true,tick);
            var ai=new Commander(own,vale.relays);
            ai.Think(reports,tick);
            int members=0,groups=0;
            var support=new System.Collections.Generic.HashSet<Vector2>();
            foreach (var d in ai.Orders)
            {
                Require(d.Kind!=Directive.Recruit || d.Role!=Role.Line,"Expanded a saturated Line roster");
                if (d.Reason.StartsWith("Support ")) support.Add(d.Point);
                if (d.Reason!="Form up") continue;
                ++groups;
                members+=reports.Units[d.Group].Present;
            }
            Require(groups==2 && members==11 && support.Count==models.Length && ai.Orders.Exists(d=>d.Reason.StartsWith("Support ") &&
                reports.Units[d.Group].Role==Role.Tank),$"Expected one Line, one Guard and all vehicles: {groups} groups, {members} members, {support.Count} support; "+string.Join(", ",ai.Orders.ConvertAll(d=>$"{d.Group}:{d.Reason}")));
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
                var planner=new Commander(own,vale.relays);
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
            reports.BaseReport(0,goal,true,tick);
            var ai=new Commander(own,vale.relays);
            void Review(int elapsed)
            {
                tick+=elapsed;
                foreach (var g in reports.Units) g.ReportedAt=tick;
                ai.Think(reports,tick,false);
            }
            void CheckEscorts(int groups,bool firstPush=false)
            {
                var targets=reports.Units.FindAll(g=>ai.Committed(g.Id)).ConvertAll(g=>"Support "+g.Call);
                Require(targets.Count==groups,$"Expected {groups} groups, got {targets.Count}");
                var escorts=new int[groups];
                var points=new System.Collections.Generic.HashSet<Vector2>();
                foreach (var vehicle in reports.Units)
                {
                    if (!Profile.Armored(vehicle.Role)) continue;
                    var orders=ai.Orders.FindAll(d=>d.Group==vehicle.Id);
                    Require(orders.Count==1,$"{vehicle.Call} received {orders.Count} orders");
                    var order=orders[0];
                    Require(points.Add(order.Point),"Shared support destination: "+order.Point);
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
                int min=Mathf.Min(escorts),max=Mathf.Max(escorts);
                Require(firstPush ? min==1 && max==1 : max-min<=1,
                    "Unexpected escort coverage: "+string.Join(", ",targets.ConvertAll(t=>t+" x"+escorts[targets.IndexOf(t)])));
            }

            Review(0);
            // Report the pair at the forward edge of each stop, so following
            // them is distinguishable from covering the checkpoint itself.
            for (int i=0;i<3;i++)
            {
                var stop=ai.Operations[^1];
                Require(stop.Key==0 && stop.Kind==Approach.Stop && stop.Start==tick,$"Expected checkpoint {i+1}");
                CheckEscorts(2);
                foreach (var g in reports.Units)
                    if (ai.Committed(g.Id)) g.Position=Vector2.MoveTowards(stop.Objective,goal,12);
                Review(200);
                Review(200);
                Review(1200);
            }
            var push=ai.Operations[^1];
            Require(push.Key>0 && push.Kind==Approach.Advance && push.Start==tick && ai.Secured==3,"Expected a direct advance as the first push on the reported base");
            CheckEscorts(2,firstPush:true);
            // The MRAP stays on escort duty even beyond the last radio post.
            foreach (var d in ai.Orders)
                if (d.Reason=="Form up") reports.Units[d.Group].Position=d.Point;
            Review(200);
            Require(ai.Orders.FindAll(d=>d.Purpose==MovePurpose.Attack).Count==2,"Pair never left the staging point");
            CheckEscorts(2);
            // Stall at the base so the next attempt can draw on the reserves.
            Review(200);
            Review(1400);
            Review(1800);
            CheckEscorts(4);
        }
    }
}
