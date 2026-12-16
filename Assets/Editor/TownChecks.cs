using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    static class TownChecks
    {
        static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Town Control: "+detail);
        }

        internal static string District(Vale layout)
        {
            return Routes(new Skirmish(layout,new MatchRules(BattleMode.TownControl),17));
        }

        internal static string OpenDistrict(Siltline.District id,bool winter)
        {
            var layout=Vale.Load(id);
            Require(layout.Id==id && layout.OpenCountry && layout.Winter==winter && !layout.HasRiver,
                id+" loaded the wrong survey");
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl),17);
            var map=game.Map;
            Require(map.Structures.Count<=6,id+" too many buildings: "+map.Structures.Count);
            // Same two 120 m views on both surveys. The saddle interrupts the
            // first in Dry Hollow, the basin rim interrupts the second in snow.
            Require(map.ClearView(new Vector2(260,250),1.5f,new Vector2(380,250),1.5f)==winter &&
                map.ClearView(new Vector2(430,150),1.5f,new Vector2(550,150),1.5f)!=winter,
                id+" lost the open view or the intervening ridge");
            string routes=Routes(game);
            foreach (var side in new[]{ game.Company,game.Rival })
            {
                Require(side.Sites.Count==1 && side.HasLab && side.Slots==10 && side.Personnel==0 &&
                    !side.CanRecruit(Role.Guard),id+" opening on side "+side.Side);
                Require(map.Routes.Nearest(side.Yard,Travel.Wheel,out var gate),id+" motor exit");
                foreach (var town in game.Towns)
                    Require(map.Routes.Reachable(gate,town.Center,Travel.Wheel),"no vehicle access to "+town.Name);
            }
            int ours=game.Sections(1).Count, theirs=game.Sections(-1).Count;
            for (int i=1;i<=ResearchNode.LabSeconds*Production.TicksPerSecond;++i)
            {
                int blue=game.Sections(1).Count, red=game.Sections(-1).Count;
                game.Tick();
                if (i==DeliverySchedule.First*Production.TicksPerSecond)
                    Require(game.Enqueue(Role.Line)==null && game.Personnel==0,id+" first squad staffing");
                if (game.Sections(1).Count>blue) CheckEntry(game.Company,blue);
                if (game.Sections(-1).Count>red) CheckEntry(game.Rival,red);
            }
            void CheckEntry(Force side,int index)
            {
                var unit=game.Sections(side.Side)[index].Leader;
                bool south=side.Yard.y<Battlefield.Height/2;
                Require((south ? unit.Position.y<8 : unit.Position.y>Battlefield.Height-8) &&
                    !side.Inbound.Reserved(unit.Position,1) && unit.Walking &&
                    (south ? unit.Goal.y>unit.Position.y : unit.Goal.y<unit.Position.y),
                    $"{id} wrong reinforcement lane at {unit.Position} on side {side.Side}");
            }
            Require(game.Sections(1).Count>ours && game.Sections(-1).Count>theirs,
                id+" reinforcements never reached the map");
            Require(game.Personnel==DeliverySchedule.Recruits &&
                game.BuildError(Works.Research)!=null,id+" unexpected recruits or duplicate lab");
            var guards=ResearchNode.RequiredFor(Role.Guard);
            Require(game.Company.ResearchPoints==1 && game.Research(guards.Id)==null &&
                game.Company.ActiveStudy==guards && !game.Company.CanRecruit(Role.Guard),
                id+" first study did not start at the FOB");
            for (int i=1;i<guards.Seconds*Production.TicksPerSecond;++i) game.Tick();
            Require(!game.Company.CanRecruit(Role.Guard) && game.Rival.ActiveStudy==guards,
                id+" early unlock or rival did not use its FOB lab");
            game.Tick();
            Require(game.Company.CanRecruit(Role.Guard),id+" guards unavailable after research");
            for (int i=0;i<2*game.Rules.ReviewInterval;++i) game.Tick();
            Require(game.Rival.CanRecruit(Role.Guard),id+" rival's first study did not finish");

            // Let the rival play without player intervention. It should be
            // able to occupy flags and advance in Conquest on the initial FOB.
            while (game.Seconds<240 && game.Winner==0 && game.RivalScore==0) game.Tick();
            Require(game.RivalScore>0 && game.Rival.Bases==1,id+" rival waited for a forward base to score");
            var advance=new Skirmish(layout);
            while (advance.Seconds<360 && advance.Winner==0 && advance.Resident.Attacks==0) advance.Tick();
            Require(advance.Resident.Attacks>0 && advance.Rival.Bases==1,
                $"{id} construction stalled advance after {advance.Resident.Secured} stops");

            // Town Control protects both yards. In Conquest a second FOB keeps
            // the match running while the original research site is lost.
            var conquest=new Skirmish(layout);
            var company=conquest.Company;
            Require(conquest.Prebuild(Works.ForwardBase)!=null,id+" backup FOB");
            conquest.Tick();
            int slots=company.Slots;
            company.Sites[0].Lost=true;
            conquest.Tick();
            Require(!company.HasLab && company.LabTicks==1 &&
                company.Slots==slots-company.Sites[0].Plan.Slots-Force.OpenSlots,
                id+" main FOB services survived capture");
            company.Sites[0].Lost=false;
            conquest.Tick();
            Require(company.HasLab && company.LabTicks==2 && company.Slots==slots,
                id+" retaking the main FOB did not resume research");
            return routes+$" {map.Structures.Count} buildings, rival scored at {game.Seconds:F0}s and advanced at {advance.Seconds:F0}s";
        }

        static string Yards(Skirmish game)
        {
            string yards="";
            var type=game.Map.Layout.OpenCountry ? Works.Clinic : Works.Research;
            foreach (var force in new[]{game.Company,game.Rival})
            {
                int sites=0;
                for (int i=-4;i<=4;i++)
                for (int j=-4;j<=4;j++)
                {
                    var at=force.Yard+new Vector2(i,j)*14;
                    if (game.Placement(force,type,at,0,clearGrowth:false)==null) ++sites;
                }
                Require(sites>=24,game.Map.Layout.Name+" cramped yard on side "+force.Side);
                yards+=$" {sites} plots";
            }
            return yards;
        }

        static string Routes(Skirmish game)
        {
            var map=game.Map;
            Require(game.Towns.Count==5,map.Layout.Name+" town count");
            var path=new List<Vector2>();
            float Distance(Vector2 at,Town town)
            {
                Require(map.Routes.Plan(at,town.Center,Travel.Foot,path),"unreachable "+town.Name);
                float length=0;
                foreach (var p in path) { length+=Vector2.Distance(at,p); at=p; }
                return length;
            }
            string summary="";
            float west=0,east=0;
            var fromWest=new List<float>();
            var fromEast=new List<float>();
            foreach (var town in game.Towns)
            {
                Require(map.Routes.Free(town.Center,Travel.Foot),"blocked "+town.Name);
                int buildings=map.Structures.FindAll(b=>Vector2.Distance(b.Center,town.Center)<=Town.Radius).Count;
                Require(map.Layout.OpenCountry ? buildings==0 : buildings>=2,
                    $"{town.Name} has {buildings} buildings inside the flag");
                foreach (var other in game.Towns)
                    Require(other==town || other.Name!=town.Name && Vector2.Distance(other.Center,town.Center)>80,
                        "duplicate or crowded: "+town.Name);
                float a=Distance(map.Yard,town),b=Distance(map.Opposite,town);
                west+=a; east+=b;
                fromWest.Add(a);
                fromEast.Add(b);
                summary+=$" {town.Name} {a:F0}/{b:F0}m";
            }
            Require(Mathf.Abs(fromWest[0]-fromEast[4])<=8 && Mathf.Abs(fromWest[1]-fromEast[3])<=5 &&
                Mathf.Abs(fromWest[2]-fromEast[2])<=4,"uneven opening routes:"+summary);
            Require(Mathf.Abs(fromWest[3]-fromEast[1])<=10 && Mathf.Abs(fromWest[4]-fromEast[0])<=25 &&
                Mathf.Abs(west-east)<=.03f*Mathf.Min(west,east),"uneven cross-map routes:"+summary);
            return map.Layout.Name+":"+summary+Yards(game);
        }

        static void Flags(Skirmish game)
        {
            var flag=new Town(game.Map,0);
            var p=game.Sections(1)[0].Leader;
            var vehicle=game.Sections(-1)[1].Leader;
            p.Position=vehicle.Position=flag.Center;
            var sample=new List<Person>{p,vehicle};
            p.Health=Condition.Unable;
            flag.Sample(sample);
            p.Health=Condition.Fit;
            p.Duty=Duty.Evacuated;
            flag.Sample(sample);
            p.Duty=Duty.Waiting;
            p.Team.Isolated=true;
            flag.Sample(sample);
            Require(flag.Claim==0 && !flag.Contested,"incapacitated, evacuated, absent or vehicle captured");
            p.Team.Isolated=false;
            flag.Sample(sample);
            Require(flag.Claim==1 && !flag.Contested,"one person beside a vehicle");
            flag.Advance(true,false);
            Require(!flag.Receding && flag.PhaseLeft==Town.Seconds-2,"capture countdown");
            flag.Advance(false,false);
            Require(flag.Receding && flag.PhaseLeft==1 && flag.Income==0,"abandoned claim still advancing");
            flag.Advance(false,false);
            Require(flag.Claim==0,"abandoned claim");
            foreach (bool blue in new[]{true,false})
            {
                int side=blue?1:-1;
                for (int i=1;i<Town.Seconds;++i) flag.Advance(blue,!blue);
                flag.Advance(true,true);
                Require(flag.Contested && flag.Owner==0 && flag.Claim==side*(Town.Seconds-1) && flag.PhaseLeft==1,"contest did not freeze");
                flag.Advance(blue,!blue);
                Require(flag.Owner==side && flag.Scoring==0 && flag.Income==side,"capture boundary");
                flag.Advance(false,false);
                Require(flag.Scoring==side,"empty owned flag");
                flag.Advance(true,true);
                Require(flag.Scoring==0 && flag.Owner==side && flag.Income==0,"contested income");
                for (int i=1;i<Town.Seconds;++i) flag.Advance(!blue,blue);
                Require(flag.Owner==side && flag.Scoring==0 && flag.Income==0 && flag.PhaseLeft==1,"neutralization timing");
                flag.Advance(!blue,blue);
                Require(flag.Owner==0 && flag.Claim==0 && !flag.Abandoned,"skipped neutral phase");
                for (int i=0;i<Town.Seconds;i++) flag.Advance(blue,!blue);
                for (int i=0;i<Town.Grace;i++) flag.Advance(false,false);
                Require(flag.Owner==side && flag.Scoring==side && flag.Income==0,"early abandonment");
                flag.Advance(!blue,blue);
                Require(flag.VacantSeconds==Town.Grace && flag.Scoring==0,"challenger renewed an empty flag");
                flag.Advance(blue,!blue);
                Require(flag.VacantSeconds==0 && flag.Scoring==side,"relief did not renew control");
                for (int i=0;i<=Town.Grace;i++) flag.Advance(false,false);
                Require(flag.Owner==0 && flag.Scoring==0 && flag.Abandoned,"unguarded town kept scoring");
                flag.Advance(false,false);
                Require(!flag.Abandoned,"empty town reported a second departure");
            }
            game.Company.Sites[0].Lost=game.Rival.Sites[0].Lost=true;
            Ending Result(int a,int b) => game.Rules.Resolve(100000,game.Company,game.Rival,a,b);
            Require(Result(0,0)==Ending.None && Result(Town.Standard,Town.Standard)==Ending.None &&
                Result(Town.Standard+1,Town.Standard)==Ending.TownsWon && Result(Town.Standard,Town.Standard+1)==Ending.TownsLost,
                "HQ shortcut or side-biased tiebreak");
        }

        // Compare the HUD forecast to actual payments and match resolution.
        // Each flag is either held continuously or already empty for N seconds.
        static void Forecast(Battlefield map)
        {
            var rules=new MatchRules(BattleMode.TownControl,townTarget:Town.Long);
            void Race(int blueLeft,int redLeft,params (int side,int empty)[] posts)
            {
                int blue=rules.TownTarget-blueLeft,red=rules.TownTarget-redLeft;
                var flags=new Town[posts.Length];
                for (int i=0;i<flags.Length;i++)
                {
                    var flag=flags[i]=new Town(map,i);
                    var (side,empty)=posts[i];
                    for (int k=0;k<Town.Seconds;k++) flag.Advance(side>0,side<0);
                    for (int k=0;k<empty;k++) flag.Advance(false,false);
                }
                var pace=Town.Forecast(flags,rules.TownTarget,blue,red);
                for (int t=1;t<=rules.TownTarget+Town.Grace;t++)
                {
                    int a=blue,b=red;
                    for (int i=0;i<flags.Length;i++)
                    {
                        var (side,empty)=posts[i];
                        flags[i].Advance(empty==0 && side>0,empty==0 && side<0);
                        if (flags[i].Scoring>0) blue++;
                        if (flags[i].Scoring<0) red++;
                    }
                    if (t==1) Require(blue-a==pace.blue && red-b==pace.red,"wrong next payout");
                    var outcome=rules.Resolve(t*20,null,null,blue,red);
                    if (outcome==Ending.None) continue;
                    Require(pace.seconds==t && pace.winner==(outcome==Ending.TownsWon ? 1 : -1),
                        $"projected {pace} but got {outcome} after {t}s");
                    return;
                }
                Require(pace.winner==0,$"invented winner {pace}");
            }
            Race(Town.Long,Town.Long,(1,0));
            Race(2,1,(1,0),(1,0),(-1,0)); // equal at goal, lead a second later
            Race(1,1,(1,0),(-1,0),(-1,0)); // same second, rival overshoots
            Race(1,1,(1,0),(-1,0)); // stays tied
            Race(1,1,(1,Town.Grace-1),(-1,0)); // expiry breaks the tie
            Race(10,5,(1,Town.Grace-1),(1,Town.Grace-3),(1,0),(-1,0));
            Race(3,2,(1,Town.Grace-2),(-1,Town.Grace)); // all income expires
        }

        static void SettledTowns(Skirmish game)
        {
            var towns=new[]{new Town(game.Map,2),new Town(game.Map,3),new Town(game.Map,4)};
            var desk=new CommandPost();
            for (int i=0;i<2;i++)
            {
                var home=towns[i+1];
                for (int j=0;j<=Town.Seconds;j++) home.Advance(false,true);
                var team=new Section(i,-1,Role.Line,"Town "+i,home.Center,-1,game.Map,i*100);
                desk.Register(team);
                desk.Receive(new RollCall(team,1),1);
            }
            var ai=new Commander(game.Rival,game.Map.Layout.relays,Array.Empty<Structure>(),towns:towns);
            int tick=0;
            void Review(int seconds)
            {
                tick+=seconds*Production.TicksPerSecond;
                foreach (var g in desk.Units) g.ReportedAt=tick;
                ai.Think(desk,tick,false);
            }
            int Moves() => ai.Orders.FindAll(d=>d.Point==towns[0].Center).Count;
            Review(60);
            Require(Moves()==0,"left a scoring post during a short pause");
            ai.ForecastWinner=Town.Forecast(towns,4500,0,0).winner;
            Review(150);
            Require(Moves()==0,"abandoned a scoring post while on course to win");
            ai.ForecastWinner=1;
            Review(10);
            Require(Moves()==1,"settled board failed to free exactly one group");
            var moving=desk.Units[ai.Orders.Find(d=>d.Point==towns[0].Center).Group];
            moving.EnRoute=true;
            moving.ApplyOrder(new OrderDetails { Kind=Intent.Move },towns[0].Center);
            Review(15);
            Require(!ai.Orders.Exists(d=>d.Group==moving.Id),"repeated or reversed a move already accepted");
            moving.EnRoute=false;
            Review(Town.Grace);
            Require(Moves()==0,"renewed a stalled move without progress");

            var flag=towns[1];
            string Sample(bool blue,bool red)
            {
                int previous=flag.Owner;
                bool contested=flag.Contested;
                tick+=Production.TicksPerSecond;
                flag.Advance(blue,red);
                return flag.Report(tick,previous,contested);
            }
            Require(Sample(true,true)!=null && Sample(false,true)==null,"brief contest produced extra chatter");
            Sample(true,true);
            for (int i=1;i<Town.Seconds;++i) Require(Sample(true,true)==null,"duplicate contest call");
            Require(Sample(false,true)!=null && Sample(false,true)==null,"missing or repeated resolution");
            for (int i=0;i<Town.Seconds;i++) Sample(true,false);
            Require(flag.Owner==0,"expected a neutral interval");
            for (int i=1;i<Town.Seconds;i++) Sample(false,true);
            Require(Sample(false,true)?.Contains("reclaimed")==true,"missed a returning holder");
        }

        static void TownTrips(Skirmish game)
        {
            foreach (int moving in new[]{0,1})
            {
                var near=new Town(game.Map,3);
                var far=new Town(game.Map,2);
                var start=Vector2.MoveTowards(near.Center,far.Center,Town.Radius+10);
                var desk=new CommandPost();
                for (int i=0;i<2;i++)
                {
                    var team=new Section(i,-1,Role.Line,"Town "+i,start,-1,game.Map,i*100);
                    desk.Register(team);
                    desk.Receive(new RollCall(team,1),1);
                }
                var trip=desk.Units[moving];
                trip.ApplyOrder(new OrderDetails { Kind=Intent.Move },near.Center);
                trip.EnRoute=true;
                var ai=new Commander(game.Rival,game.Map.Layout.relays,Array.Empty<Structure>(),towns:new[]{near,far});
                ai.Think(desk,1,false);
                Require(!ai.Orders.Exists(d=>d.Group==moving) &&
                    ai.Orders.Exists(d=>d.Group!=moving && d.Point==far.Center),
                    "report order displaced a group already headed to an open town");

                // A confirmed handover frees the original traveller to reconsider.
                desk.Units[1-moving].Position=near.Center;
                for (int i=0;i<=Town.Seconds;i++) near.Advance(false,true);
                foreach (var g in desk.Units) g.ReportedAt=501;
                ai.Think(desk,501,false);
                Require(ai.Orders.Exists(d=>d.Group==moving && d.Point==far.Center),
                    "kept a duplicate trip after a different group took over the town");
            }
        }

        static void Relief(Skirmish game)
        {
            var near=game.Towns[4];
            var desk=new CommandPost();
            for (int i=0;i<2;i++)
            {
                var s=new Section(i,-1,Role.Line,"Town "+i,i==0?near.Center:game.Map.Opposite,-1,game.Map,i*100);
                desk.Register(s);
                desk.Receive(new RollCall(s,1),1);
            }
            var ai=new Commander(game.Rival,game.Map.Layout.relays,towns:game.Towns);
            for (int i=0;i<Town.Seconds;i++) near.Advance(false,true);
            near.Advance(true,true);
            ai.Think(desk,1,false);
            Require(ai.Orders.Exists(d=>d.Group==1 && d.Point==near.Center && d.Reason=="Reinforce town"),
                "ignored contested town");
            for (int i=0;i<2*Town.Seconds;i++) near.Advance(true,false);
            desk.Units[0].Safe=true;
            desk.Units[1].ReportedAt=301;
            ai.Think(desk,301,false);
            Require(ai.Orders.Exists(d=>d.Group==1 && d.Point==near.Center && d.Reason=="Retake town"),"ignored lost town");
        }

        static void ReportResponse(Skirmish game)
        {
            var far=game.Towns[0].Center;
            bool Redirected(Role shape)
            {
                var desk=new CommandPost();
                var team=new Section(0,-1,Role.AntiArmor,"Reserve",game.Map.Opposite,-1,game.Map,0);
                desk.Register(team);
                desk.Receive(new RollCall(team,100),100);
                desk.Receive(new Sighting(701,100,"Test",far,Vector2.left,shape),100);
                var ai=new Commander(game.Rival,game.Map.Layout.relays,towns:game.Towns);
                ai.Think(desk,100,false);
                return ai.Orders.Exists(d=>d.Group==0 && d.Point==far);
            }
            Require(!Redirected(Role.Line) && Redirected(Role.IFV),"town response ignored reported mix");
        }

        static Skirmish LoneCarrier(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl),17);
            // Both sides order their reinforcements through the starting FOB.
            while (game.Ticks<20*90) game.Tick();
            ResearchChecks.Unlock(game,Role.IFV);
            Require(game.Enqueue(Role.IFV)==null,"player IFV purchase");
            var flag=game.Towns[4];
            Require(game.Map.Routes.NearestReachable(game.Map.Yard,flag.Center,Travel.Wheel,out var road,12),
                "no vehicle route to "+flag.Name);
            bool sent=false, arrived=false, reported=false, response=false, held=false;
            // Vehicles cannot set Contested. Require a sighting, field response
            // and actual infantry presence on the scoring flag, not ownership alone.
            while (game.Winner==0 && game.Ticks<20*720)
            {
                game.Tick();
                if (game.Ticks%20!=0) continue;
                foreach (var g in game.Groups)
                {
                    if (g.Role!=Role.IFV || !g.Ready) continue;
                    if (!sent) sent=game.Move(g,road);
                    arrived|=Vector2.Distance(g.Position,flag.Center)<55;
                }
                foreach (var c in game.ResidentDesk.Contacts.Values)
                    reported|=c.Shape==Role.IFV && Vector2.Distance(c.Position,flag.Center)<70;
                if (!reported || !arrived) continue;
                foreach (var s in game.Sections(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    float distance=Vector2.Distance(s.Position,flag.Center);
                    if (distance<45 && (s.Role==Role.AntiArmor || Profile.Armored(s.Role))) response=true;
                    if (response && distance<Town.Radius && s.Stats.Human && flag.Scoring<0) held=true;
                }
                if (held) break;
            }
            Require(sent && arrived && reported && response && held,
                $"lone IFV: sent={sent}, arrived={arrived}, reported={reported}, response={response}, held={held}");
            return game;
        }

        static void CommandBus(Skirmish game,Skirmish alder)
        {
            var f=game.Company;
            var model=Profile.FieldBus;
            Require(f.Offers(model) && !alder.Company.Offers(model) && !game.Rival.Offers(model) &&
                alder.Enqueue(model)!=null,"command bus available outside the Free Towns");
            using var packet=new System.IO.MemoryStream();
            var writer=new System.IO.BinaryWriter(packet);
            var reader=new System.IO.BinaryReader(packet);
            new BattleOrder(Request.Recruit,value:model.OrderId).Write(writer,game);
            packet.Position=0;
            Require(BattleOrder.Read(reader,game).Value==model.OrderId,"bus order changed in transit");
            packet.Position=0;
            try { BattleOrder.Read(reader,alder); Require(false,"Alder accepted a district order"); }
            catch (System.IO.InvalidDataException) { }

            var town=game.Towns[1];
            for (int i=0;i<=Town.Seconds;i++) town.Advance(true,false);
            var bus=game.StageCheck(1,model,town.Center+Vector2.right*5);
            var truck=game.Groups[bus.Id];
            Require(!game.AvailableTruck(truck) && game.AvailableTruck(truck,true),"automatic dispatch diverted the bus");
            Require(game.AssignSupply(truck,f.Sites[0],target:game.Groups[0])==null &&
                !game.BusAt(town) && !game.MobileRelay(bus),"bus on a supply route kept its mast up");
            game.CancelSupply(truck);
            Require(game.BusAt(town) && game.MobileRelay(bus),"parked district office offline");
            int regular=f.NextRecruits;
            packet.Position=0;
            new BattleOrder(Request.RingBell,value:1,flag:true).Write(writer,game);
            packet.Position=0;
            var call=BattleOrder.Read(reader,game);
            bus.Leader.Duty=Duty.Moving;
            Require(!game.MobileRelay(bus) && !call.Apply(game).Ok && town.CanRing &&
                f.NextRecruits==regular,"delayed request released the flag after departure");
            bus.Leader.Duty=Duty.Waiting;
            bus.Leader.Position=town.Center+Vector2.right*(Town.Radius+1);
            Require(!call.Apply(game).Ok && town.CanRing,"bus outside the flag answered the bell");
            bus.Leader.Position=town.Center+Vector2.right*5;
            Require(call.Apply(game).Ok && town.Owner==1 && town.Income==1 && town.Scoring==1 &&
                !call.Apply(game).Ok && f.NextRecruits==regular+DeliverySchedule.FirstRecruits,
                "district office lost the flag or paid the wrong number of volunteers");
        }

        static void MutualAid(Vale vale,Skirmish alder)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,freeTowns:true),17);
            var f=game.Company;
            var trip=game.Inbound;
            var models=new HashSet<string>();
            foreach (var offer in DistrictAid.All)
            {
                Require(models.Add(offer.Model) && DistrictAid.All[offer.Id]==offer,"ambiguous aid vehicle "+offer.Model);
                Require(offer.Stores*offer.Recruits<0 && f.DeliveryStores+offer.Stores>=0 &&
                    f.DeliveryRecruits+offer.Recruits>=0,"invalid aid load "+offer.Model);
                if (offer.Route==AidRoute.Rail && vale.Id!=Siltline.District.Frostmill ||
                    offer.Route==AidRoute.River && !vale.HasRiver)
                    Require(game.BookAid(offer.Id,1)!=null,"route outside surveyed district "+offer.Model);
            }

            var bus=Array.Find(DistrictAid.All,a=>a.Model=="DistrictBus");
            var freight=Array.Find(DistrictAid.All,a=>a.Model=="Courier");
            Require(alder.BookAid(bus.Id,1)!=null && game.BookAid(-2,1)!=null &&
                game.BookAid(DistrictAid.All.Length,1)!=null && f.BookedAid==null,"invalid district order accepted");
            int crew=f.NextRecruits, stores=f.NextStores;
            Require(game.BookAid(freight.Id,1)==null && game.BookAid(bus.Id,1)==null &&
                game.BookAid(-1,1)==null && f.NextRecruits==crew && f.NextStores==stores,"cancelled load still due");

            using var packet=new System.IO.MemoryStream();
            new BattleOrder(Request.BookAid,value:bus.Id) { Ticket=1 }.Write(new System.IO.BinaryWriter(packet),game);
            packet.Position=0;
            var booking=BattleOrder.Read(new System.IO.BinaryReader(packet),game);
            Require(booking.Apply(game).Ok && f.BookedAid==bus && f.AidInTransit==null,"lost aid booking");
            float start=f.Supplies;
            for (int i=1;i<DeliverySchedule.First*Production.TicksPerSecond;i++) game.Tick();
            Require(trip.BookingDelivery==2 && !booking.Apply(game).Ok && game.BookAid(freight.Id,2)==null &&
                f.AidInTransit==bus && f.NextAid==bus && f.Supplies==start && f.Personnel==0,
                "inbound load changed or paid before unloading");
            game.Tick();
            Require(f.Supplies==start+stores+bus.Stores && f.Personnel==crew+bus.Recruits &&
                f.AidInTransit==bus && f.NextAid==freight && f.NextRecruits==f.DeliveryRecruits+freight.Recruits &&
                f.NextStores==f.DeliveryStores+freight.Stores,"wrong load credited or forecast");
            for (int i=0;trip.Visible && i<DeliverySchedule.First*Production.TicksPerSecond;i++) game.Tick();
            Require(!trip.Visible && f.AidInTransit==null && f.BookedAid==freight && game.BookAid(-1,2)==null &&
                f.NextAid==null && f.NextRecruits==f.DeliveryRecruits,"returning vehicle erased the next booking");
        }

        static void FreeTowns(Vale vale,Skirmish alder)
        {
            MutualAid(vale,alder);
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,freeTowns:true),17);
            var f=game.Company;
            Require(game.OpeningCount==alder.OpeningCount+2 && game.Rival.Count==alder.Rival.Count &&
                f.Serials[(int)Role.Line]==2 && f.Serials[(int)Role.Warden]==1,"Free Towns opening");
            Require(f.Offers(Role.Scout) && f.Offers(Role.Specialist) && !alder.Company.Offers(Role.Scout) &&
                !game.Rival.Offers(Role.Specialist),"district roster leaked across sides");
            Require(f.WorkRate(Works.Clinic,conversion:true)==1.25f && f.WorkRate(Works.Clinic)==1,
                "conversion bonus applied to new construction");

            var flag=game.Towns[0];
            var bell=new BattleOrder(Request.RingBell);
            Require(!bell.Apply(game).Ok && game.RingBell(-1)!=null,"unheld flag paid volunteers");
            for (int i=0;i<Town.Seconds;i++) flag.Advance(true,false);
            flag.Advance(true,true);
            Require(!bell.Apply(game).Ok,"contested flag paid volunteers");
            flag.Advance(false,false);
            Require(!bell.Apply(game).Ok,"empty flag paid volunteers");
            flag.Advance(true,false);
            using var packet=new System.IO.MemoryStream();
            bell.Write(new System.IO.BinaryWriter(packet),game);
            packet.Position=0;
            var received=BattleOrder.Read(new System.IO.BinaryReader(packet),game);
            int regular=f.NextRecruits;
            Require(received.Apply(game).Ok && flag.Owner==0 && flag.Income==0 && f.Personnel==0 &&
                f.NextRecruits==regular+DeliverySchedule.FirstRecruits,"flag trade or delivery timing");
            for (int i=0;i<Town.Seconds;i++) flag.Advance(true,false);
            Require(flag.Owner==1 && !bell.Apply(game).Ok,"recaptured flag paid twice");
            for (int i=0;i<DeliverySchedule.First*Production.TicksPerSecond;i++) game.Tick();
            Require(f.Inbound.Deliveries==1 && f.Personnel==regular+DeliverySchedule.FirstRecruits &&
                f.NextRecruits==f.DeliveryRecruits,"volunteers missing or carried into next load");

            ResearchChecks.Unlock(game,Role.Tank);
            f.Supplies=1000;
            Require(game.Enqueue(Role.Tank)==null && game.Enqueue(Role.Tank)!=null,"duplicate Titan reservation");
            game.CancelProduction(0);
            Require(game.Enqueue(Role.Tank)==null,"cancellation lost the district Titan");
            for (int i=0;i<120*Production.TicksPerSecond && f.Queue.Count>0;i++) game.Tick();
            Require(f.Serials[(int)Role.Tank]==1 && game.Enqueue(Role.Tank)!=null,"second Titan issued");
            CommandBus(game,alder);
        }

        internal static string Run(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl);
            Require(rules.TownTarget==4500,"default points");
            foreach (int target in new[]{Town.Short,Town.Medium,Town.Standard,Town.Long})
            {
                var match=new MatchRules(BattleMode.TownControl,townTarget:target);
                Require(match.Resolve(0,null,null,target-1,0)==Ending.None &&
                    match.Resolve(0,null,null,target,target)==Ending.None &&
                    match.Resolve(0,null,null,target,0)==Ending.TownsWon &&
                    match.Resolve(0,null,null,0,target)==Ending.TownsLost,"point goal "+target);
            }
            var game=new Skirmish(vale,rules,17);
            FreeTowns(vale,game);
            var replay=new Skirmish(vale,rules,17);
            string summary=Routes(game)+"; "+Routes(new Skirmish(Vale.Load(true),rules,17));
            Require(game.Towns.Count==5 && game.Rules.Deadline==0,"setup");
            SettledTowns(game);
            TownTrips(game);
            for (int i=0;i<20*100;++i) { game.Tick(); replay.Tick(); }
            Require(game.StateHash()==replay.StateHash() && game.RivalScore>0,"opening stalled or diverged");
            ReportResponse(replay);
            Flags(replay);
            Forecast(game.Map);
            var loss=new Skirmish(vale,rules,17);
            var held=loss.Towns[0];
            for (int t=0;t<Town.Seconds;t++) held.Advance(true,false);
            Require(loss.RingBell(0)!=null && held.Owner==1,"Alder released a flag for volunteers");
            loss.StageCheck(-1,Role.Line,held.Center);
            for (int t=0;t<60;t++) loss.Tick();
            var alerts=loss.Headquarters.Log.FindAll(d=>d.Urgent && d.Position==held.Center);
            Require(held.Owner==1 && held.Claim==-3 && held.Income==0 && alerts.Count==1 && alerts[0].At==20,
                "unopposed flag loss must alert its owner once on the first missed point");
            Relief(replay);
            var challenge=LoneCarrier(vale);
            Require(challenge.StateHash()==LoneCarrier(vale).StateHash(),"lone IFV replay diverged");
            summary+=$"; lone IFV arrived and reported, {challenge.Towns[4].Name} defended and scoring at "+
                $"{challenge.Seconds:F1}s (company {challenge.CompanyScore}, rival {challenge.RivalScore}, replay {challenge.StateHash():X})";
            bool defended=false;
            var deployed=new HashSet<Role>();
            int peakLines=0;
            while (game.Winner==0 && game.Ticks<20*(Town.Standard+120))
            {
                game.Tick();
                if (game.Ticks%100!=0) continue;
                int staffed=0;
                int lines=0;
                foreach (var s in game.Sections(-1))
                {
                    if (s.Wiped || s.Safe || !s.Leader.Mobile) continue;
                    if (s.Role==Role.Line) ++lines;
                    foreach (var town in game.Towns)
                        if (Vector2.Distance(s.Position,town.Center)<(s.Stats.Human?Town.Radius:40))
                            deployed.Add(s.Role);
                }
                peakLines=Mathf.Max(peakLines,lines);
                foreach (var town in game.Towns)
                    if (town.Owner<0)
                        foreach (var g in game.ResidentDesk.Units)
                            if (g.Ready && g.Stats.Human && !g.EnRoute && Vector2.Distance(g.Position,town.Center)<Town.Radius)
                            { ++staffed; break; }
                defended|=staffed>=2;
                Require(game.Resident.Attacks==0 && !game.Company.Sites[0].Lost,"scripted base attack");
            }
            Require(defended && game.Result==Ending.TownsLost && game.RivalScore>=Town.Standard,
                $"passive battle: defended={defended}, score {game.RivalScore} at {game.Seconds}s");
            Require(game.Seconds>=Town.Standard/5+Town.Seconds,"faster than a five-town sweep");
            Require(peakLines<=2 && deployed.Contains(Role.AntiArmor) && deployed.Contains(Role.Guard) &&
                deployed.Contains(Role.AFV) && (deployed.Contains(Role.IFV) || deployed.Contains(Role.Tank)),
                $"town deployments: {string.Join(", ",deployed)}, peak rifles={peakLines}, {game.Seconds:F0}s, {game.Rival.Count}/{game.Rival.Slots} units, "+
                $"{game.Rival.Personnel} people, {game.Rival.Supplies} stores, IFV researched={game.Rival.CanRecruit(Role.IFV)}");
            int end=game.Ticks;
            game.Tick();
            Require(game.Ticks==end,"continued after victory");

            // Same sim path as -check-towns, with no camera or input devices.
            // The player scenario selects the short goal; the passive battle above uses the default.
            var player=new Skirmish(vale,new MatchRules(BattleMode.TownControl,townTarget:Town.Short));
            var first=player.Towns[0];
            Require(player.CompanyScore==0 && player.RivalScore==0 && first.Owner==0,"fresh match");
            var infantry=player.Groups[2];
            Require(player.Groups.Count==4 && player.Groups[3].Role==Role.Hauler &&
                infantry.Role==Role.Line && player.Move(infantry,first.Center),"opening order");
            while (player.CompanyScore==0 && player.Ticks<2400) player.Tick();
            int score=player.CompanyScore;
            Require(score>0 && first.Owner==1,"company never reached first town");
            player.StageTownContest();
            Require(first.Contested && player.CompanyScore==score,"income during contest");
            player.FinishTownCheck();
            Require(player.Result==Ending.TownsWon,$"company score {player.CompanyScore} vs {player.RivalScore}");
            return summary+$"; deployed {string.Join(", ",deployed)}, peak rifles={peakLines}"+
                $"; resident held multiple towns and won at {game.Seconds:F0}s; company won at {player.Seconds:F0}s";
        }
    }
}
