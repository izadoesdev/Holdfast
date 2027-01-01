using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    // Helicopters fetch soldiers and set them down in the field. No battle here has a helipad. Every order is the
    // answer to a click, sent over the wire as a player's is.
    public static class FlightOrderChecks
    {
        public static string Run(Vale vale)
        {
            var told=new List<string>();
            foreach (var map in new[]{ District.RedSalt,District.Foundry,District.Fallujah })
            {
                var layout=Vale.Load(map);
                told.Add(map+": "+Fetch(layout,1)+", "+Fetch(layout,2)+", "+FromHouse(layout)+", "+LandHere(layout)+", "+Ropes(layout)+", "+Chain(layout));
            }
            told.Add(PadFirst());
            told.Add(TakenPad());
            told.Add(DropAhead());
            told.Add(LastManDown());
            told.Add(BesideTown());
            told.Add(UnderFire());
            told.Add(TakenPlace());
            told.Add(TallNeighbours());
            told.Add(QuickTurnaround());
            told.Add(AttackAtTheEdge());
            told.Add(LowAndHigh());
            told.Add(Circle());
            told.Add(CircleAnyArmy());
            told.Add(Stops());
            told.Add(KeepsAttacking());
            told.Add(Foreseen());
            told.Add(Returns());
            Computer(vale);
            return string.Join("; ",told);
        }

        static Skirmish Open(Vale layout,int seed=17)
        {
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,teamCount:2,supplies:400),seed);
            game.StageEncounter(0);
            Require(!game.Company.Sites.Exists(s=>s.Type==Works.Helipad),"a helipad on the field");
            return game;
        }

        static List<Section> Aircraft(Skirmish game)
        {
            var fleet=new List<Section>();
            foreach (var team in game.Teams(1)) if (team.Stats.Helicopter && team.Leader.Mobile) fleet.Add(team);
            return fleet;
        }

        // A second helicopter with one pad. The first lifts off for it, unless it was told to hold.
        static string TakenPad()
        {
            string told=null;
            foreach (bool holds in new[]{false,true})
            {
                var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,supplies:900),17);
                game.StageEncounter(0);
                var f=game.Company;
                var at=game.FindSite(f,Works.Helipad,f.Yard,0) ?? throw new System.InvalidOperationException("no room for a helipad");
                (f.Supplies,f.Personnel)=(9000,100);
                var unit=Profile.Roster[(int)Role.BlackHawk];
                Require(BattleOrder.PadFor(unit,at,0).Apply(game).Ok,"no first helicopter");
                var limit=game.Ticks+600*Production.TicksPerSecond;
                while (f.Queue.Count>0 && game.Ticks<limit) game.Tick();
                var pad=f.Sites.Find(s=>s.Type==Works.Helipad);
                var first=Aircraft(game).Find(_=>true);
                Require(pad!=null && first?.Position==pad.Position,"the first helicopter doesn't stand on its pad");
                if (holds) game.Stop(game.Groups[first.Id]);
                Require(BattleOrder.Recruit(unit,null).Apply(game).Ok,"no second helicopter");
                var order=f.Queue[0];
                int ready=-1;
                for (limit=game.Ticks+300*Production.TicksPerSecond;f.Queue.Count>0 && game.Ticks<limit;game.Tick())
                    if (ready<0 && order.Paid && order.Left<=1) ready=game.Ticks;
                int second=Aircraft(game).Count;
                if (holds)
                {
                    Require(second==1 && first.Position==pad.Position && f.Supplies+f.UnitCost(Role.BlackHawk)>order.Cost,"a helicopter on hold left the pad");
                    continue;
                }
                float wait=(game.Ticks-ready)/(float)Production.TicksPerSecond;
                Require(second==2 && wait<60,$"{second} helicopters, {wait:0} s after the second was ready");
                for (int i=0;i<60*Production.TicksPerSecond && first.Leader.Airborne;i++) game.Tick();
                Require(first.Leader.Mobile && !first.Leader.Airborne && Vector2.Distance(first.Position,pad.Position)>Landing.PadRadius,"the first helicopter didn't come down beside the pad");
                told=$"pad free {wait:0} s after the second was ready";
            }
            return told;
        }

        // Sent on to a roof while the squad still walks up to be collected. They get out there all the same.
        static string DropAhead()
        {
            var game=Open(Vale.Load(District.RedSalt));
            var house=default(Structure);
            foreach (var b in game.Map.Structures) if (b.RoofAccess && b.Name.StartsWith("Customs house")) house=b;
            var heli=game.StageCheck(1,Role.BlackHawk,new Vector2(380,282));
            var squad=game.StageCheck(1,Role.Line,new Vector2(440,312));
            var (craft,men)=(game.Groups[heli.Id],game.Groups[squad.Id]);
            Require(game.Board(men,craft)==null,"they can't board");
            game.Tick();
            Require(BattleOrder.Fly(game.ChooseFlight(craft,house.Center,house:house)).Apply(game).Ok,"no ropes to the roof");
            int aboard=-1, said=-1;
            for (int i=0;i<120*Production.TicksPerSecond && !System.Array.TrueForAll(squad.People,p=>p.Inside && p.Building==house);i++)
            {
                game.Tick();
                if (aboard<0 && squad.Riding==heli) aboard=game.Ticks;
                if (said<0 && aboard>=0 && men.Riding==craft && men.Boarding==null) said=game.Ticks;
            }
            Require(System.Array.TrueForAll(squad.People,p=>p.Inside && p.Building==house),$"the squad never got out on the roof: {heli.Response}");
            Require(said==aboard,$"the helicopter waited {(said-aboard)/(float)Production.TicksPerSecond:0.0} s for a squad that was aboard");
            return "ropes ordered before they were aboard";
        }

        // Called home while men are on the ropes. The whole squad comes down, keeps its order for the house, and then it leaves.
        static string LastManDown()
        {
            float longest=0;
            foreach (bool roof in new[]{true,false})
            foreach (int late in new[]{0,20,55})
            {
                var game=Open(Vale.Load(District.RedSalt));
                var house=default(Structure);
                foreach (var b in game.Map.Structures) if (b.RoofAccess && b.Name.StartsWith("Customs house")) house=b;
                var heli=game.StageCheck(1,Role.BlackHawk,new Vector2(404,288));
                var squad=game.StageCheck(1,Role.Line,new Vector2(404,280));
                var (craft,men)=(game.Groups[heli.Id],game.Groups[squad.Id]);
                bool Until(int seconds,System.Func<bool> done)
                {
                    for (int i=0;i<seconds*Production.TicksPerSecond && !done();i++) game.Tick();
                    return done();
                }
                Require(game.Board(men,craft)==null && Until(60,()=>men.Riding==craft),"they never got aboard");
                var spot=roof ? null : game.RopeStop(craft,new Vector2(330,300));
                Require(roof ? BattleOrder.Fly(game.ChooseFlight(craft,house.Center,house:house)).Apply(game).Ok :
                    spot is Vector2 at && game.FlyOrder(craft,FlightAct.Ropes,at,at,null,null,false)==null,"no ropes");
                Require(Until(60,()=>System.Array.Exists(squad.People,p=>p.Descent!=null)),"nobody came down");
                for (int i=0;i<late;i++) game.Tick();
                var home=game.ChooseFlight(craft,craft.Position,act:FlightAct.Return);
                Require(BattleOrder.Fly(home).Apply(game).Ok,"no way home");
                int called=game.Ticks;
                bool unable=false;
                Require(Until(20,()=> { unable|=squad.Reply==OrderReply.Unreachable; return squad.Riding==null; }),$"called home {late} ticks into the drop, {squad.People.Length-System.Array.FindAll(squad.People,p=>p.Aboard).Length} got out and the others flew off");
                longest=Mathf.Max(longest,(game.Ticks-called)/(float)Production.TicksPerSecond);
                Require(!roof || System.Array.TrueForAll(squad.People,p=>p.Inside && p.Building==house),"they are not in the house");
                var over=heli.Position;
                Require(Until(30,()=>(heli.Position-over).sqrMagnitude>900),$"it never left: {heli.Response}");
                Require(!unable && (!roof || squad.Accepted.Building==house.Id),$"the squad on the {(roof ? "roof" : "ground")} says {squad.Response}");
            }
            return $"called home on the ropes, all down within {longest:0.0} s";
        }

        // A helicopter without a pad brings its pad along: one order, one cancellation, and the same on both machines.
        static string PadFirst()
        {
            var rules=new MatchRules(BattleMode.Conquest,versus:true,supplies:900);
            var host=new Skirmish(CheckTerrain.Flat(),rules,17);
            var peer=new Skirmish(CheckTerrain.Flat(),rules,17) { Viewer=-1 };
            var f=host.Company;
            var unit=Profile.Roster[(int)Role.BlackHawk];
            var plan=Blueprint.Of(Works.Helipad);
            Receipt Send(BattleOrder order)
            {
                var other=LanStateChecks.Transfer(host,peer,order).Apply(peer);
                var own=order.Apply(host);
                Require(own.Error==other.Error,$"the machines answered {own.Error} and {other.Error}");
                Same();
                return own;
            }
            void Same() => Require(host.LanFingerprint()==peer.LanFingerprint() && host.StateHash()==peer.StateHash(),"the machines differ");
            void Tick() { host.Tick(); peer.Tick(); }
            void Money(float supplies,int people)
            {
                foreach (var game in new[]{host,peer}) (game.Company.Supplies,game.Company.Personnel)=(supplies,people);
            }
            var at=host.FindSite(f,Works.Helipad,f.Yard,0) ?? throw new System.InvalidOperationException("no room for a helipad");
            var pair=BattleOrder.PadFor(unit,at,0);

            Require(host.PadFor(f)==(null,null) && host.OrderUnit(f,Role.BlackHawk)!=null,"a helicopter without any pad");
            var check=host.CheckPadFor(f,unit,out var price);
            Require(check.Success && price.pad==(plan.Cost,plan.Staff) && price.craft==(unit.CostFor(f.Faction),unit.PersonnelFor(f.Faction)),"wrong quote for the two");
            Require(!host.CheckPadFor(f,Profile.Roster[(int)Role.Line],out _).Success,"a pad for riflemen");
            var before=host.LanFingerprint();
            Require(!Send(BattleOrder.PadFor(unit,f.Yard,0)).Ok && host.LanFingerprint()==before,"a refused place left half of the order");

            // Only the pad's price is there. The helicopter holds nothing back from the squad ordered after it.
            int squad=f.UnitCost(Role.Line), crew=f.UnitPersonnel(Role.Line);
            Money(plan.Cost+squad,plan.Staff+crew);
            Require(Send(pair).Ok && f.Works.Count==1 && f.Works[0].Funded && f.Queue.Count==1,"the pair was not ordered");
            var pad=f.Works[0];
            var craft=f.Queue[0];
            Require(craft.Pad==pad && !craft.Paid && craft.Short==Production.WaitsForPad && craft.Waiting && host.PadFor(f)==(null,pad),"it doesn't wait for its pad");
            Require(Send(BattleOrder.Recruit(Profile.Roster[(int)Role.Line],null)).Ok && f.Queue[1].Paid && !f.Queue[1].Waiting,"the squad waits behind a helicopter without a pad");
            Send(new BattleOrder(Request.Refund) { Ticket=f.Queue[1].Ticket });

            // Either ticket takes back both, with everything that was paid.
            Require(Skirmish.Returned(f,craft)==(plan.Cost,plan.Staff) && Skirmish.Returned(pad)==(plan.Cost,plan.Staff),"wrong sum to give back");
            foreach (bool site in new[]{true,false})
            {
                if (f.Works.Count==0) Require(Send(pair).Ok,"the pair was refused the second time");
                Require(Send(new BattleOrder(site ? Request.CancelWork : Request.Refund) { Ticket=site ? f.Works[0].Ticket : f.Queue[0].Ticket }).Ok &&
                    f.Works.Count==0 && f.Queue.Count==0 && f.Supplies==plan.Cost+squad && f.Personnel==plan.Staff+crew && f.Reserved==0,
                    $"cancelling the {(site ? "pad" : "helicopter")} left {f.Works.Count} pads, {f.Queue.Count} orders, {f.Supplies} supplies, {f.Personnel} people");
            }

            // A second one queues behind the same pad. The pad stays while either of them waits for it.
            Require(Send(pair).Ok && Send(BattleOrder.Recruit(unit,null)).Ok && f.Works.Count==1 && f.Queue.Count==2 && f.Queue[1].Pad==f.Works[0],"no place behind the pad on order");
            Require(Skirmish.Returned(f,f.Queue[0])==default && Send(new BattleOrder(Request.Refund) { Ticket=f.Queue[0].Ticket }).Ok &&
                f.Works.Count==1 && f.Queue.Count==1,"the pad went while another helicopter waits for it");
            // A pad the player placed by itself stays his.
            Send(new BattleOrder(Request.CancelWork) { Ticket=f.Works[0].Ticket });
            Require(f.Queue.Count==0 && Send(new BattleOrder(Request.Commission,value:(int)Works.Helipad) { Point=at }).Ok &&
                Send(BattleOrder.Recruit(unit,null)).Ok && Send(new BattleOrder(Request.Refund) { Ticket=f.Queue[0].Ticket }).Ok &&
                f.Works.Count==1 && f.Queue.Count==0,"cancelling a helicopter took the player's own pad");
            Send(new BattleOrder(Request.CancelWork) { Ticket=f.Works[0].Ticket });

            // Built, paid and delivered without another click, about when its clock said.
            Money(2000,100);
            Require(Send(pair).Ok && !f.Queue[0].Paid && f.Supplies==2000-plan.Cost,"the helicopter was paid before its pad stands");
            craft=f.Queue[0];
            int start=host.Ticks, limit=start+600*Production.TicksPerSecond, promised=-1, seen=0, stood=0;
            while (f.Queue.Contains(craft) && host.Ticks<limit)
            {
                Tick();
                if (host.Ticks%200==0) Same();
                if (promised<0 && craft.Pad!=null && f.DispatchEstimate(craft) is { seconds:>0 } said) (promised,seen)=(said.seconds,host.Ticks);
                if (stood==0 && craft.Pad==null) stood=host.Ticks;
            }
            Same();
            var arrived=host.Teams(1)[^1];
            int took=(host.Ticks-seen)/Production.TicksPerSecond;
            Require(stood>0 && arrived.Role==Role.BlackHawk && arrived.Leader.Position==at && craft.Source==f.Sites[^1],"no helicopter on the new pad");
            Require(promised>0 && Mathf.Abs(took-promised)<=Mathf.Max(3,promised/10),$"{promised} s promised, {took} s taken");
            return $"pad and helicopter in one order, {promised} s promised, {took} s taken";
        }

        // Ground a man can stand on, this far from headquarters towards the middle of the map.
        static Vector2 Ground(Skirmish game,float way)
        {
            var home=game.Company.Yard;
            var at=home+(game.Map.Size.Center-home).normalized*way;
            Vector2 Near(Vector2 to,System.Predicate<Vector2> fits)
            {
                for (int r=0;r<200;r+=4)
                for (int i=0;i<16;i++)
                    if (to+Person.Rotate(Vector2.right,i*22.5f)*r is var spot && game.Map.Routes.Free(spot,Travel.Foot) && fits(spot)) return spot;
                throw new System.InvalidOperationException($"no ground to walk on near {to}");
            }
            var gate=Near(home,static _=>true);
            return Near(at,spot=>game.Map.Routes.Reachable(gate,spot,Travel.Foot));
        }

        // The same with room for a helicopter.
        static Vector2 Room(Skirmish game,Group craft,float way)
        {
            var near=Ground(game,way);
            return game.Helicopters.FieldSpot(craft,near,game.Helicopters.WholeField,near) ?? throw new System.InvalidOperationException("no room for a helicopter on the whole field");
        }

        static FlightChoice Click(Skirmish game,Group craft,Vector2 at,Group squad=null,Structure house=null,Vector2? walk=null,bool land=false,bool later=false,FlightAct? act=null,Sighting? enemy=null)
        {
            var choice=game.ChooseFlight(craft,at,squad,house,walk,land ? FlightAct.Land : act,later,enemy);
            Require(choice.Refusal==null,$"refused at {at}: {choice.Refusal}");
            var answer=LanStateChecks.Transfer(game,game,BattleOrder.Fly(choice)).Apply(game);
            Require(answer.Ok,$"{choice.Act} at {choice.At}: {answer.Error}");
            return choice;
        }

        static bool Aboard(Section squad,Section aircraft) =>
            squad.Riding==aircraft && System.Array.TrueForAll(squad.People,p=>p.Aboard);

        static string State(Section aircraft,params Section[] squads) =>
            $"aircraft {aircraft.Position} {(aircraft.Leader.Airborne ? "up" : "down")} goal {aircraft.Leader.Goal} {aircraft.Leader.Duty} {aircraft.PausedFor} \"{aircraft.Response}\", legs {aircraft.Legs.Count}"+
            string.Concat(System.Array.ConvertAll(squads,s=>$"; squad {s.Position} {s.Accepted.Kind} {s.Accepted.Purpose} \"{s.Response}\" pickup {s.PickupMove}"));

        // It is in the air somewhere else. One squad stands, the other is walking.
        static string Fetch(Vale layout,int squads)
        {
            var game=Open(layout);
            var at=Ground(game,220);
            var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
            Require(game.Move(craft,Ground(game,120)) && game.Wait(()=>aircraft.Leader.Airborne,30),"no take-off");
            var teams=new Section[squads];
            for (int i=0;i<squads;i++)
            {
                Require(game.Map.Routes.NearestReachable(at,at+Vector2.right*30*i,Travel.Foot,out var place,80),"no place for a squad");
                teams[i]=game.StageCheck(1,i==0 ? Role.Specialist : Role.Scout,place);
            }
            if (squads>1)
            {
                Require(game.Move(game.Groups[teams[1].Id],Ground(game,300)),"no walk");
                game.AdvanceSeconds(5);
            }
            int start=game.Ticks;
            for (int i=0;i<squads;i++)
            {
                // One by a click on the squad, the other by a click on the helicopter.
                var unit=game.Groups[teams[i].Id];
                if (i==0) Click(game,craft,unit.Position,squad:unit);
                else Require(new BattleOrder(Request.Board,unit){ Target=craft }.Apply(game) is { Ok:true },"boarding refused");
            }
            Require(game.Wait(()=>System.Array.TrueForAll(teams,t=>Aboard(t,aircraft)),240),
                $"{layout.Id}: {squads} not aboard, "+State(aircraft,teams));
            int took=(game.Ticks-start)/Production.TicksPerSecond;
            var stood=aircraft.Position;
            game.AdvanceSeconds(20);
            Require(!aircraft.Leader.Airborne && aircraft.Position==stood,"did not wait on the ground after the pickup");
            // Set down where they click. Empty it doesn't stay there, it flies home. Let out where it stands, it stays.
            var choice=Click(game,craft,Room(game,craft,400));
            Require(choice.Act==FlightAct.SetDown,"open ground offered "+choice.Act);
            bool down=false;
            Require(game.Wait(()=> { down|=!aircraft.Leader.Airborne && (aircraft.Position-choice.At).magnitude<1; return System.Array.TrueForAll(teams,t=>t.Riding==null); },240) &&
                down,$"{layout.Id}: not set down at {choice.At}, "+State(aircraft,teams));
            game.AdvanceSeconds(5);
            Require((choice.At-stood).magnitude<1 ? !aircraft.Leader.Airborne : aircraft.Leader.Airborne && craft.Order==Intent.Move,
                "stays in the open after setting them down, "+State(aircraft,teams));
            return $"{squads} fetched in {took} s";
        }

        // The squad comes out by itself.
        static string FromHouse(Vale layout)
        {
            var game=Open(layout);
            var near=Ground(game,220);
            Structure house=null;
            foreach (var s in game.Structures)
                if (s.Holdable && !s.Collapsed && (house==null || (s.Center-near).sqrMagnitude<(house.Center-near).sqrMagnitude)) house=s;
            Require(house!=null,"no house");
            var squad=game.StageCheck(1,Role.Line,house.Door);
            var unit=game.Groups[squad.Id];
            Require(game.Garrison(unit,house) && game.Wait(()=>System.Array.TrueForAll(squad.People,p=>p.Building==house),120),"squad did not go in");
            var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
            Click(game,craft,unit.Position,squad:unit);
            Require(game.Wait(()=>Aboard(squad,aircraft),240),$"{layout.Id}: not out of the house, "+State(aircraft,squad));
            return "out of a house";
        }

        static string LandHere(Vale layout)
        {
            var game=Open(layout);
            var (aircraft,craft)=game.Stage(1,Role.Apache,Ground(game,60));
            var choice=Click(game,craft,Ground(game,250),land:true);
            Require(game.Wait(()=>aircraft.Leader.Airborne,30) && game.Wait(()=>!aircraft.Leader.Airborne,120) &&
                (aircraft.Position-choice.At).magnitude<1,"did not land, "+State(aircraft));
            game.AdvanceSeconds(30);
            Require(!aircraft.Leader.Airborne,"did not wait");
            // Right here, in the middle of a flight.
            Require(game.Move(craft,Ground(game,60)) && game.Wait(()=>aircraft.Leader.Velocity.magnitude>15,60),"no flight");
            var here=Click(game,craft,game.HaltPoint(craft),land:true);
            Require(game.Wait(()=>!aircraft.Leader.Airborne,120) && (aircraft.Position-here.At).magnitude<1,"did not come down, "+State(aircraft));
            // The densest place there is still has a nearest place with room, and it is shown before the click.
            Structure middle=null;
            int crowd=-1;
            foreach (var s in game.Structures)
            {
                int around=0;
                foreach (var other in game.Structures) if ((s.Center-other.Center).sqrMagnitude<60*60) ++around;
                if (around>crowd) (middle,crowd)=(s,around);
            }
            var far=Click(game,craft,middle.Center,land:true);
            Require(far.Shifted && game.Wait(()=>aircraft.Leader.Airborne,30) && game.Wait(()=>!aircraft.Leader.Airborne,180) && (aircraft.Position-far.At).magnitude<1,
                $"among houses: shown {far.At}, "+State(aircraft));
            return $"nearest room among {crowd} houses {(far.At-middle.Center).magnitude:F0} m off";
        }

        static string Ropes(Vale layout)
        {
            var game=Open(layout);
            Structure house=null;
            var near=Ground(game,250);
            foreach (var s in game.Structures)
                if (s.RoofAccess && !s.Collapsed && (house==null || (s.Center-near).sqrMagnitude<(house.Center-near).sqrMagnitude)) house=s;
            if (house==null) return "no roof";
            var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
            var squad=game.StageCheck(1,Role.Line,Ground(game,85));
            Click(game,craft,squad.Position,squad:game.Groups[squad.Id]);
            Require(game.Wait(()=>Aboard(squad,aircraft),240),"not aboard for the roof, "+State(aircraft,squad));
            var choice=Click(game,craft,house.Center,house:house);
            Require(choice.Act==FlightAct.Ropes,"a roof offered "+choice.Act);
            Require(game.Wait(()=>squad.Riding==null,240) && aircraft.Leader.Airborne,"not down on the ropes, "+State(aircraft,squad));
            return "ropes to a roof";
        }

        // Fetch them, set them down, come home: clicked one after another.
        static string Chain(Vale layout)
        {
            var game=Open(layout);
            var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
            var start=Room(game,craft,60);
            var squad=game.StageCheck(1,Role.Line,Ground(game,200));
            Click(game,craft,squad.Position,squad:game.Groups[squad.Id]);
            var drop=Click(game,craft,Room(game,craft,420),later:true);
            Require(drop.Act==FlightAct.SetDown,"next stop offered "+drop.Act);
            var home=Click(game,craft,start,land:true,later:true);
            Require(aircraft.Legs.Count==2 || aircraft.Legs.Count==3,$"{aircraft.Legs.Count} orders wait");
            int began=game.Ticks;
            Require(game.Wait(()=>Aboard(squad,aircraft),240),"chain: not aboard, "+State(aircraft,squad));
            Require(game.Wait(()=>squad.Riding==null,240) && (squad.Position-drop.At).magnitude<40,"chain: not set down, "+State(aircraft,squad));
            Require(game.Wait(()=>aircraft.Legs.Count==0 && !aircraft.Leader.Airborne && (aircraft.Position-home.At).magnitude<1,240),"chain: not home, "+State(aircraft,squad));
            return $"there and back in {(game.Ticks-began)/Production.TicksPerSecond} s";
        }

        // Next to a tall chimney the rotor stays too high for the ropes. Where they reach from the other side of the roof it
        // stands there. Where they don't, the click says so, and the squad gets out beside the house and goes in by the door.
        static string TallNeighbours()
        {
            var layout=Vale.Load(District.Foundry);
            string told="";
            foreach (bool reached in new[]{true,false})
            {
                var game=Open(layout);
                var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
                var squad=game.StageCheck(1,Role.Line,Ground(game,60));
                Click(game,craft,game.Groups[squad.Id].Position,squad:game.Groups[squad.Id]);
                Require(game.Wait(()=>Aboard(squad,aircraft),240),"tall neighbours: not aboard, "+State(aircraft,squad));
                Structure house=null;
                int found=0;
                foreach (var b in game.Structures)
                {
                    if (!b.RoofAccess || !b.Holdable) continue;
                    var nose=b.RopeDrop.nose;
                    bool one=game.RoofReach(aircraft,b,nose), other=game.RoofReach(aircraft,b,-nose);
                    if (reached ? one==other : one || other) continue;
                    ++found;
                    if (house==null || (b.Center-aircraft.Position).sqrMagnitude<(house.Center-aircraft.Position).sqrMagnitude) house=b;
                }
                Require(house!=null,"tall neighbours: none in this town");
                var choice=Click(game,craft,house.Center,house:house);
                Require(choice.House==house && choice.ShortRopes==!reached && (choice.Act==FlightAct.Ropes && choice.At==house.Center)==reached,
                    $"{house.Name}: {choice.Act} at {choice.At}, {choice.Text}");
                bool deck=false;
                Require(game.Wait(()=> { deck|=System.Array.Exists(squad.People,p=>p.Descent!=null && squad.DropRoof==house);
                    return System.Array.TrueForAll(squad.People,p=>p.Inside && p.Building==house); },300) && deck==reached,
                    $"{house.Name}: not in the house as told, on the roof {deck}, "+State(aircraft,squad));
                told+=(reached ? "" : ", ")+$"{found} {(reached ? "roofs from one side only" : "by the door")}";
            }
            return told;
        }

        // The squad stands beside the rotor as it touches down, and nobody in its way. The doors are open then, both ways.
        // Empty, it goes home by itself, unless it has more to do, stood there already or was called off.
        static string QuickTurnaround()
        {
            const int S=Production.TicksPerSecond;
            var layout=Vale.Load(District.RedSalt);
            string told="";
            foreach (string then in new[]{"home","next","off","stays"})
            {
                var game=Open(layout);
                var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
                var squad=game.StageCheck(1,Role.Line,Ground(game,260));
                var pilot=aircraft.Leader;
                Click(game,craft,squad.Position,squad:game.Groups[squad.Id]);
                Require(game.Wait(()=>pilot.Airborne,10) && game.Wait(()=>!pilot.Airborne,120),"turnaround: no landing at the squad, "+State(aircraft,squad));
                int down=game.Ticks;
                Require(aircraft.Gate==aircraft.OpenTicks,"turnaround: the doors are shut as it lands for them");
                foreach (var p in squad.People)
                {
                    float off=(p.Position-pilot.Position).magnitude;
                    Require(off>craft.Vehicle.Airframe.Radius && off<25,$"turnaround: {off:F0} m off as it touches down");
                }
                Require(game.Wait(()=>Aboard(squad,aircraft),12),"turnaround: not aboard within 12 s, "+State(aircraft,squad));
                float boarded=(game.Ticks-down)/(float)S;
                game.AdvanceTicks(2*S);
                if (then=="stays")
                {
                    var here=Click(game,craft,aircraft.Position);
                    Require(here.Act==FlightAct.SetDown && game.Wait(()=>squad.Riding==null,20),"turnaround: not out where it stood, "+State(aircraft,squad));
                    game.AdvanceTicks(10*S);
                    Require(!pilot.Airborne,$"turnaround: took off from where it stood already, sent to {here.At}, "+State(aircraft,squad));
                    continue;
                }
                var drop=Click(game,craft,Ground(game,420));
                Require(drop.Act==FlightAct.SetDown && game.Wait(()=>pilot.Airborne,10),"turnaround: no set-down, "+State(aircraft,squad));
                if (then=="next") Click(game,craft,Ground(game,340),later:true,land:true);
                if (then=="off")
                {
                    Require(game.Wait(()=>pilot.Airborne && pilot.Position==pilot.Goal && pilot.Flight.Height<2,120),"turnaround: never came down");
                    Require(game.Move(craft,Ground(game,300)),"turnaround: could not call it off");
                    game.AdvanceTicks(15*S);
                    Require(System.Array.TrueForAll(squad.People,p=>p.Aboard) && pilot.Airborne && aircraft.Gate==0,"turnaround: somebody jumped, "+State(aircraft,squad));
                    continue;
                }
                Require(game.Wait(()=>!pilot.Airborne,120),"turnaround: not down, "+State(aircraft,squad));
                down=game.Ticks;
                Require(game.Wait(()=>System.Array.Exists(squad.People,p=>!p.Aboard),2) && game.Ticks-down<=S/2,
                    $"turnaround: first man out {(game.Ticks-down)/(float)S:F1} s after touchdown");
                Require(game.Wait(()=>squad.Riding==null,10) && game.Wait(()=>pilot.Airborne,3),"turnaround: still on the ground empty, "+State(aircraft,squad));
                float lifted=(game.Ticks-down)/(float)S;
                Require(game.Wait(()=>!pilot.Airborne,120),"turnaround: never came down again, "+State(aircraft));
                float home=(aircraft.Position-game.Company.Yard).magnitude;
                Require(home<150==(then=="home"),$"turnaround: {then}, but landed {home:F0} m from headquarters");
                if (then=="home") told=$"aboard {boarded:F1} s after touchdown, off again {lifted:F1} s after the next";
            }
            return told;
        }

        // A gunship attacks a tank that stands close to the edge of the field. Its nose starts and stops turning as fast as its
        // tail rotor brings it round and no faster, its circles stay over the field, and one Hellfire finishes the tank.
        static string AttackAtTheEdge()
        {
            foreach (var plate in new[]{ (true,false),(false,true),(false,false) })
            foreach (var army in new[]{ Faction.Union,Faction.China,Faction.Frontier,Faction.FreeTowns })
                if (Profile.Find(Role.Tank).VehicleFor(army) is {} hull)
                    Require(Shot.HullDamage(Weapon.Launcher,0,false,Role.Tank,hull,plate.Item1,plate.Item2,charge:BlastCharge.Hellfire)>=hull.Durability,
                        $"a Hellfire leaves {hull.Build} alive");
            int attacks=0, killed=0;
            foreach (var map in new[]{ District.RedSalt,District.Foundry })
            {
                var layout=Vale.Load(map);
                for (int way=0;way<4;way++)
                {
                    var game=Open(layout);
                    var middle=game.Map.Size.Center;
                    var to=Person.Rotate(Vector2.right,way*90);
                    var at=middle+to*(Mathf.Abs(Vector2.Dot(middle,to))-60);
                    for (int i=1;i<40 && !game.Map.Routes.Free(at,Travel.Wheel);i++)
                        at+=Vector2.Perpendicular(to)*(i%2==0 ? -i : i)*8;
                    var (aircraft,craft)=game.Stage(1,Role.Apache,at-to*300);
                    var pilot=aircraft.Leader;
                    var tank=game.StageCheck(-1,Role.Tank,at);
                    tank.HoldFire=true;
                    pilot.Flight.SetLevel(game.Map.PhysicalHeight(pilot.Position)+Laws.LowHeight,game.Map.PhysicalHeight(pilot.Position));
                    game.Move(craft,at-to*195);
                    float most=aircraft.Vehicle.Airframe.YawRate/Production.TicksPerSecond, half=aircraft.Vehicle.Airframe.Length*.5f, rate=0;
                    bool sent=false;
                    for (int i=0;i<90*Production.TicksPerSecond && tank.Leader.Mobile;i++)
                    {
                        if (i%10==0) game.Desk(1).Receive(new Sighting(tank.Leader,game.Ticks,"Check"),game.Ticks);
                        sent|=i%10==0 && !sent && game.DirectFire(new List<Group>{ craft },tank.Leader.Key,false,out _,out _,true)==null;
                        var nose=pilot.Facing;
                        game.Tick();
                        float now=BattleMath.SignedAngle(nose,pilot.Facing)*Production.TicksPerSecond;
                        Require(Mathf.Abs(now-rate)<=2*most+.2f,$"{map} {way}: the nose jumps from {rate:F1} to {now:F1} degrees a second at {i}");
                        rate=now;
                        Require(game.Map.Size.Inside(pilot.Position,half),$"{map} {way}: at the edge of the field after {i} ticks, "+State(aircraft));
                        // Its rockets may scratch the tank, its missile doesn't.
                        Require(!tank.Leader.Mobile || tank.Leader.Injuries==0 || tank.Leader.ImpactWeapon!=Weapon.Launcher,
                            $"{map} {way}: a Hellfire hit left {tank.Leader.Injuries} of {tank.Durability}");
                    }
                    Require(sent,$"{map} {way}: no attack order");
                    ++attacks;
                    if (!tank.Leader.Mobile) ++killed;
                }
            }
            Require(killed*2>attacks,$"{killed} of {attacks} tanks at the edge destroyed");
            return $"{killed} of {attacks} tanks at the edge";
        }

        // A click beside a town, where there is no room at that very spot. It lands near by and they walk the rest.
        // Standing nearly there already, it doesn't fly at all.
        static string BesideTown()
        {
            var game=Open(Vale.Load(District.RedSalt));
            var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
            var squad=game.StageCheck(1,Role.Line,Ground(game,60));
            Click(game,craft,game.Groups[squad.Id].Position,squad:game.Groups[squad.Id]);
            Require(game.Wait(()=>Aboard(squad,aircraft),240),"beside a town: not aboard, "+State(aircraft,squad));
            foreach (var at in new Vector2[]{ new(260,228),new(275,222) })
            {
                var choice=game.ChooseFlight(craft,at);
                Require(choice.Act==FlightAct.SetDown && choice.Refusal==null && (choice.At-at).magnitude<=2*Skirmish.LocalReach,
                    $"beside a town at {at}: {choice.Act} at {choice.At}, {(choice.At-at).magnitude:F0} m off, from {craft.Position}");
            }
            // This one is on a flat roof, and that is where they go.
            Require(game.ChooseFlight(craft,new Vector2(241,253)) is { Act:FlightAct.Ropes,House:{ RoofAccess:true } },"no ropes to a flat roof beside a town");
            var stand=Click(game,craft,new Vector2(263,184),land:true).At;
            Require(game.Wait(()=>!aircraft.Leader.Airborne && (aircraft.Position-stand).magnitude<1,240),"beside a town: not landed, "+State(aircraft));
            var near=Click(game,craft,new Vector2(307,227));
            Require(near.Act==FlightAct.SetDown && (near.At-aircraft.Position).magnitude<.1f,$"flies from {stand} to {near.At} for people who could walk");
            Require(game.Wait(()=>{ Require(!aircraft.Leader.Airborne,"took off to let them out"); return squad.Riding==null && (squad.Position-near.Walk).magnitude<30; },240),
                "beside a town: not there on foot, "+State(aircraft,squad));
            return $"stays down for a walk of {(near.Walk-stand).magnitude:F0} m";
        }

        // Wire that nobody had seen lies where it was sent. It says so and lands beside it.
        static string TakenPlace()
        {
            var game=Open(CheckTerrain.Flat());
            var at=game.Map.Size.Center;
            var (aircraft,craft)=game.Stage(1,Role.BlackHawk,at-Vector2.right*300);
            var choice=Click(game,craft,at,land:true);
            Require(choice.At==at && game.Wait(()=>aircraft.Leader.Airborne,30),"no flight to open ground");
            game.Map.Fence(Works.Wire,at-Vector2.up*4,at+Vector2.up*4,-1);
            Require(game.Wait(()=>!aircraft.Leader.Airborne,120),"hovers over the wire, "+State(aircraft));
            float beside=(aircraft.Position-at).magnitude;
            Require(beside>craft.Vehicle.Airframe.Length && beside<LocalReach && craft.Destination==aircraft.Position,
                $"landed {beside} m from the wire, "+State(aircraft));
            return $"{beside:F0} m beside wire";
        }

        const float LocalReach=2*45;

        // The computer sends an aircraft that stands in a field, far from any helipad, to a squad with a long march.
        // By itself it flies at normal height over the roofs, by the switch just over them, and up again when it is switched off.
        static string LowAndHigh()
        {
            var game=Open(Vale.Load(District.Foundry));
            var (carrier,unit)=game.Stage(1,Role.BlackHawk,Ground(game,60));
            var craft=carrier.Leader;
            var way=(game.Map.Size.Center-craft.Position).normalized;
            float Over() => craft.Flight.Level-game.Map.RotorClearance(craft.Position,craft.Team.Vehicle.Airframe.Radius)+Laws.LowHeight;
            float Leg(float metres)
            {
                Require(game.Move(unit,craft.Position+way*metres) && game.Wait(()=>craft.Velocity.magnitude>5,20),"did not set off");
                float most=0;
                Require(game.Wait(()=> { most=Mathf.Max(most,Over()); return craft.Velocity==default; },60),"did not arrive");
                return most;
            }
            void Switch(bool low)
            {
                var order=new BattleOrder(Request.StayLow){Teams=new(){unit}};
                Require(LanStateChecks.Transfer(game,game,order).Apply(game).Ok && game.StaysLow(unit)==low,"the switch did nothing");
            }
            float high=Leg(150);
            Switch(true);
            Require(game.Wait(()=>Over()<Laws.LowHeight+3,40),$"stays up at {Over():F0} m although told to stay low");
            float hugs=Leg(150);
            Switch(false);
            float again=Leg(150);
            Require(high>.8f*Laws.CruiseHeight && again>.8f*Laws.CruiseHeight,$"flew only {high:F0} and {again:F0} m over what lay below");
            Require(hugs<high,$"low {hugs:F0} m, normal {high:F0} m");
            return $"normal {high:F0} m, low {hugs:F0} m over the roofs";
        }

        // Round and round at the distance its gun needs, until something else is ordered. An enemy is attacked from there, and
        // fuel fetched, without the order being given again.
        static string Circle()
        {
            var game=Open(Vale.Load(District.Foundry));
            var (aircraft,craft)=game.Stage(1,Role.Apache,Ground(game,60));
            var pilot=aircraft.Leader;
            float radius=Skirmish.Aviation.CircleRadius(aircraft.Vehicle);
            var choice=Click(game,craft,game.Map.Size.Center,act:FlightAct.Circle);
            Require(choice.Forecast.Stay>60 && choice.Forecast.Turns==null,$"foresees {choice.Forecast.Stay:F0} s over the place, {choice.Forecast.Turns}");
            float Off() => Mathf.Abs((pilot.Position-choice.At).magnitude-radius);
            Require(game.Wait(()=>Off()<.05f*radius && pilot.Flight.Circled>60,90),$"never on its circle, {Off():F0} m off, "+State(aircraft));
            float worst=0, slowest=float.PositiveInfinity;
            int turns=0;
            float was=pilot.Flight.VerticalSpeed;
            float from=pilot.Flight.Circled;
            Require(game.Wait(()=>
            {
                worst=Mathf.Max(worst,Off());
                slowest=Mathf.Min(slowest,pilot.Velocity.magnitude);
                if (Mathf.Abs(pilot.Flight.VerticalSpeed)>.5f) { if (pilot.Flight.VerticalSpeed*was<0) ++turns; was=pilot.Flight.VerticalSpeed; }
                return pilot.Flight.Circled>from+720;
            },180),"did not keep circling, "+State(aircraft));
            Require(worst<.1f*radius && slowest>Laws.LowSpeed*.8f && turns<=2,$"wanders {worst:F0} m off a circle of {radius:F0} m, down to {slowest:F0} m/s, {turns} times up and down");
            // Low on fuel it goes to fill up. The order stays open.
            pilot.Flight.Fuel=Laws.ReturnFuel(aircraft.Vehicle.Airframe,0);
            Require(game.Wait(()=>aircraft.PausedFor==OrderPause.Rearming,5) && aircraft.Accepted.Purpose==MovePurpose.Circle,"forgot its circle on the way to fuel, "+State(aircraft));
            // Another order ends it.
            var land=Click(game,craft,Ground(game,60),land:true);
            Require(game.Wait(()=>!pilot.Airborne && (pilot.Position-land.At).magnitude<1,240),"an order to land did not end the circle, "+State(aircraft));
            return $"circles {radius:F0} m off, {worst:F0} m of play";
        }

        // Every army's helicopters fly their circle, and hold, land or go home out of it, just begun or well under way.
        static string CircleAnyArmy()
        {
            int flown=0;
            foreach (Faction army in System.Enum.GetValues(typeof(Faction)))
                foreach (var role in new[]{ Role.BlackHawk,Role.Apache })
                    foreach (var then in new[]{ "hold","land","retreat" })
                        foreach (int after in new[]{ 1,23,300 })
                        {
                            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,teamCount:2,supplies:400,alderFaction:army),17);
                            game.StageEncounter(0);
                            var (aircraft,craft)=game.Stage(1,role,Ground(game,60));
                            var pilot=aircraft.Leader;
                            string what=$"{army} {role}, {then} after {after}: ";
                            float radius=Skirmish.Aviation.CircleRadius(craft.Vehicle);
                            Require(radius>craft.Vehicle.Airframe.Length,$"{what}a circle of {radius:F0} m");
                            Click(game,craft,Ground(game,250));
                            game.AdvanceTicks(200);
                            var ring=Click(game,craft,game.Map.Size.Center,act:FlightAct.Circle);
                            for (int i=0;i<after;i++) game.Tick();
                            if (then=="land") Click(game,craft,ring.At,land:true);
                            else
                            {
                                var answer=LanStateChecks.Transfer(game,game,new BattleOrder(then=="hold" ? Request.Hold : Request.Withdraw,craft)).Apply(game);
                                Require(answer.Ok,what+answer.Error);
                            }
                            Require(game.Wait(()=>!Skirmish.Aviation.Circles(aircraft),10) &&
                                game.Wait(()=>pilot.Velocity==default && (then=="hold" || !pilot.Airborne),120),what+State(aircraft));
                            Require(pilot.Mobile && pilot.Injuries==0,what+"hurt, "+State(aircraft));
                            flown++;
                        }
            return $"{flown} circles left in every army";
        }

        // Stops wait in their order, one can be taken out, and a circle in the middle is flown once round.
        static string Stops()
        {
            var game=Open(CheckTerrain.Flat());
            var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
            Click(game,craft,Ground(game,250));
            var ring=Click(game,craft,Ground(game,350),later:true,act:FlightAct.Circle);
            var wrong=Click(game,craft,Ground(game,500),later:true);
            var home=Click(game,craft,Ground(game,60),later:true,land:true);
            var stops=game.Stops(craft);
            Require(stops.Count==3 && stops[0].Act==FlightAct.Circle && stops[1].At==wrong.At && stops[2].Act==FlightAct.Land,$"{stops.Count} stops wait");
            var drop=BattleOrder.DropStop(craft,1,stops[1]);
            Require(LanStateChecks.Transfer(game,game,drop).Apply(game).Ok && stops.Count==2 && stops[1].Act==FlightAct.Land,"the stop is still there");
            Require(!LanStateChecks.Transfer(game,game,drop).Apply(game).Ok && stops.Count==2,"took a stop out twice");
            float round=0;
            Require(game.Wait(()=>{ if (Skirmish.Aviation.Circles(aircraft)) round=aircraft.Leader.Flight.Circled; return stops.Count==0 && !aircraft.Leader.Airborne && (aircraft.Position-home.At).magnitude<1; },400) &&
                round is >=355 and <400,$"flew {round:F0} degrees round, "+State(aircraft));
            return "one stop taken out, once round in between";
        }

        // One order, and it goes in again and again until he is down. Then the next stop.
        static string KeepsAttacking()
        {
            var layout=CheckTerrain.Flat();
            var game=Open(layout);
            var at=game.Map.Size.Center;
            var (aircraft,craft)=game.Stage(1,Role.Apache,at-Vector2.right*280);
            var truck=game.StageCheck(-1,Role.Hauler,at);
            truck.HoldFire=true;
            game.StageCheck(1,Role.Scout,at-Vector2.right*60).HoldFire=true;
            Require(game.Wait(()=>game.Desk(1).Contacts.ContainsKey(truck.Leader.Key),30),"nobody reported the truck");
            var seen=game.Desk(1).Contacts[truck.Leader.Key];
            var choice=Click(game,craft,seen.Position,enemy:seen);
            Require(choice.Act==FlightAct.Attack && choice.Reach>0 && choice.Forecast.Turns==null,"an enemy offered "+choice.Act);
            var after=Click(game,craft,at+Vector2.up*250,later:true);
            Require(aircraft.Legs.Count==1,"the next stop did not wait for the attack");
            Require(game.Wait(()=>!truck.Leader.Mobile,120),"gave up the attack, "+State(aircraft));
            Require(game.Wait(()=>(aircraft.Position-after.At).magnitude<1,120),"did not go on after the attack, "+State(aircraft));
            // Nothing left to fire: that is said before the click.
            aircraft.Leader.Ammo=0;
            for (int i=0;i<aircraft.Leader.Stations.Length;i++) aircraft.Leader.Stations[i].Ammo=0;
            Require(game.ChooseFlight(craft,seen.Position,enemy:seen).Refusal!=null && game.ChooseFlight(craft,at,act:FlightAct.Circle).Forecast.Turns=="Returning to rearm",
                "offers an attack without a round aboard");
            return "attacks until it is done";
        }

        // What is said before the click is what happens: how long, how much fuel, and whose fire it comes under.
        // Within two seconds or a tenth.
        static bool Kept(float off,float took) => Mathf.Abs(off)<=Mathf.Max(2,.1f*took);

        static string Foreseen()
        {
            float worst=0;
            foreach (var map in new[]{ District.RedSalt,District.Foundry,District.Fallujah })
                foreach (var act in new FlightAct?[]{ null,FlightAct.Land,FlightAct.Circle })
                    foreach (float way in new[]{ 150f,400f })
                    {
                        var game=Open(Vale.Load(map));
                        var (aircraft,craft)=game.Stage(1,Role.Apache,Ground(game,60));
                        var pilot=aircraft.Leader;
                        var choice=Click(game,craft,Ground(game,60+way),act:act);
                        int start=game.Ticks;
                        float edge=act==FlightAct.Circle ? 1.1f*Skirmish.Aviation.CircleRadius(aircraft.Vehicle) : 1;
                        Require(game.Wait(()=>(pilot.Position-choice.At).magnitude<=edge && (act!=FlightAct.Land || !pilot.Airborne),200),$"{act} over {way} m: not there, "+State(aircraft));
                        float took=(game.Ticks-start)*Skirmish.Step, off=took-choice.Forecast.Seconds;
                        Require(Kept(off,took),$"{map} {act} over {way} m: said {choice.Forecast.Seconds:F1} s, took {took:F1} s");
                        worst=Mathf.Max(worst,Mathf.Abs(off)/took);
                        float share=pilot.Flight.Fuel/aircraft.Vehicle.Airframe.FuelKg;
                        Require(Mathf.Abs(share-choice.Forecast.Fuel)<.01f,$"{act}: said {choice.Forecast.Fuel:P1} fuel left, has {share:P1}");
                    }
            // Sent on to a second place, and turned round to another one in the air.
            foreach (bool later in new[]{ true,false })
            {
                var game=Open(Vale.Load(District.RedSalt));
                var (aircraft,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
                var pilot=aircraft.Leader;
                Click(game,craft,Ground(game,later ? 220 : 450));
                if (!later) Require(game.Wait(()=>pilot.Airborne && pilot.Velocity.magnitude>20,60),"not under way, "+State(aircraft));
                int start=game.Ticks;
                var choice=Click(game,craft,Ground(game,later ? 400 : 200),act:FlightAct.Land,later:later);
                Require(game.Wait(()=>(pilot.Position-choice.At).magnitude<1 && !pilot.Airborne,200),"not down, "+State(aircraft));
                float took=(game.Ticks-start)*Skirmish.Step;
                Require(Kept(took-choice.Forecast.Seconds,took),$"{(later ? "queued" : "turned round")}: said {choice.Forecast.Seconds:F1} s, took {took:F1} s");
            }
            // Nobody takes off while the weather keeps flights on the ground. The time says so, and why.
            var fog=Open(Vale.Load(District.Foundry),6);
            Require(fog.Map.WeatherAt(fog.Ticks).Grounded,"flights are not grounded at the start of seed 6");
            {
                var (aircraft,craft)=fog.Stage(1,Role.BlackHawk,Ground(fog,60));
                int start=fog.Ticks;
                var choice=Click(fog,craft,Ground(fog,220),act:FlightAct.Land);
                Require(choice.Forecast.Waits!=null,"says nothing of the weather");
                // Fog stands for four minutes before it lifts.
                Require(fog.Wait(()=>(aircraft.Position-choice.At).magnitude<1 && !aircraft.Leader.Airborne,420),"not down after the fog, "+State(aircraft));
                float took=(fog.Ticks-start)*Skirmish.Step;
                Require(Kept(took-choice.Forecast.Seconds,took),$"in fog: said {choice.Forecast.Seconds:F1} s, took {took:F1} s");
            }
            // The clear spot it offers is the nearest one it would accept.
            {
                var game=Open(Vale.Load(District.Foundry));
                var (_,craft)=game.Stage(1,Role.BlackHawk,Ground(game,60));
                var middle=game.Map.Size.Center;
                var spot=game.Helicopters.FieldSpot(craft,middle,game.Helicopters.WholeField) ?? throw new System.InvalidOperationException("no room on the whole field");
                float off=(spot-middle).magnitude;
                for (float ring=0;ring<off-2;ring+=2)
                    for (int way=0;way<360;way+=5)
                        Require(game.Helicopters.FieldSpot(craft,middle+Person.Rotate(Vector2.right,way)*ring,0)==null,$"a clear spot {ring:F0} m away, offered one at {off:F0} m");
            }
            // A reported missile team on the way is named, one nobody knows of isn't.
            var field=Open(CheckTerrain.Flat());
            var at=field.Map.Size.Center;
            var (gunship,unit)=field.Stage(1,Role.Apache,at-Vector2.right*300);
            var post=field.StageCheck(-1,Role.AirDefense,at);
            post.HoldFire=true;
            Require(field.ChooseFlight(unit,at+Vector2.right*200).Forecast.Threat==null,"knows of a missile team nobody has reported");
            field.StageCheck(1,Role.Scout,at-Vector2.right*50).HoldFire=true;
            Require(field.Wait(()=>field.Desk(1).Contacts.ContainsKey(post.Leader.Key),40),"nobody reported the missile team");
            // Low over the trees, but high enough to set off: a hop beside him costs seconds, not all the fuel.
            float tops=field.Map.RotorClearance(gunship.Leader.Position,gunship.Vehicle.Airframe.Radius);
            gunship.Leader.Flight.SetLevel(tops-.5f*(Laws.LowHeight-Laws.HoverHeight),field.Map.PhysicalHeight(gunship.Leader.Position));
            var hop=field.ChooseFlight(unit,gunship.Leader.Position+Vector2.up*15).Forecast;
            Require(hop.Seconds is >0 and <30 && hop.Turns==null,$"a hop of 15 m: {hop.Seconds} s, {hop.Turns}");
            uint before=field.LanFingerprint();
            var warned=field.ChooseFlight(unit,at+Vector2.right*200);
            Require(warned.Forecast is { Threat: { Shape:Role.AirDefense },Threats:>0 } && before==field.LanFingerprint(),$"no warning of the missile team: {warned.Forecast.Threats}");
            return $"times foretold within {worst:P0}";
        }

        // Home to the pad that was clicked, not to the nearest one, in the time that was said, and there it is filled up. Clicked
        // elsewhere it goes where the crew would go by itself.
        static string Returns()
        {
            var game=Open(CheckTerrain.Flat());
            // Off the road through the middle, where nobody may build.
            var at=game.Map.Size.Center+Vector2.up*80;
            Vector2 near=at-Vector2.right*120, far=at+Vector2.right*250;
            foreach (var spot in new[]{ near,far }) game.Complete(new Assignment { Type=Works.Helipad,Side=1,Start=spot,End=spot });
            var pads=game.Company.Sites.FindAll(s=>s.Type==Works.Helipad);
            Require(pads.Count==2 && pads[0].Name!=pads[1].Name,"two pads with one name");
            var (aircraft,craft)=game.Stage(1,Role.Apache,at-Vector2.right*60);
            var pilot=aircraft.Leader;
            pilot.Flight.Fuel*=.6f;
            var free=game.ChooseFlight(craft,at+Vector2.up*200,act:FlightAct.Return);
            Require(free.Refusal==null && free.Pad!=null && (free.Pad.Position-near).magnitude<5,
                $"does not go to the nearest pad by itself: {free.Refusal} {free.Pad?.Name} {free.At}, pads at {pads[0].Position} and {pads[1].Position}");
            var choice=Click(game,craft,far,act:FlightAct.Return);
            Require(choice.Pad!=null && (choice.Pad.Position-far).magnitude<5 && choice.Text.Contains(choice.Pad.Name),"names "+choice.Text);
            int start=game.Ticks;
            Require(game.Wait(()=>!pilot.Airborne && (pilot.Position-choice.At).magnitude<1 && game.Ticks>start+40,120),"not on the pad that was clicked, "+State(aircraft));
            float took=(game.Ticks-start)*Skirmish.Step;
            Require(Kept(took-choice.Forecast.Seconds,took),$"return: said {choice.Forecast.Seconds:F1} s, took {took:F1} s");
            Require(game.Wait(()=>pilot.Flight.Fuel>=aircraft.Vehicle.Airframe.FuelKg*.99f,400),"is not filled up on the pad, "+State(aircraft));
            // Retreat means the same: to the pad, and beside the headquarters when there is none. So does a click on either.
            Require(game.ChooseFlight(craft,far).Act==FlightAct.Return && game.ChooseFlight(craft,game.Company.Sites[0].Position).Act==FlightAct.Return,"a click on the pad or the headquarters is not the way home");
            foreach (bool pad in new[]{ true,false })
            {
                game=Open(CheckTerrain.Flat());
                if (pad) game.Complete(new Assignment { Type=Works.Helipad,Side=1,Start=near,End=near });
                (aircraft,craft)=game.Stage(1,Role.Apache,at+Vector2.right*200);
                pilot=aircraft.Leader;
                Click(game,craft,at+Vector2.up*150);
                Require(game.Wait(()=>pilot.Airborne,20),"did not take off, "+State(aircraft));
                var answer=LanStateChecks.Transfer(game,game,new BattleOrder(Request.Withdraw,craft)).Apply(game);
                var home=pad ? near : game.Company.Sites[0].Position;
                Require(answer.Ok && answer.Confirmation==Receipt.FlyingHome,"retreat refused: "+answer.Error);
                Require(game.Wait(()=>!pilot.Airborne && pilot.Velocity==default && (pilot.Position-home).magnitude<(pad ? 5 : 80),200),$"retreat with{(pad ? "" : "out")} a pad did not end at {home}, "+State(aircraft));
            }
            return $"back on the named pad after {took:F0} s, retreat leads home";
        }

        static void Computer(Vale vale)
        {
            var field=new Battlefield(vale);
            var own=new Force(-1,vale.home,"Test",0);
            Town far=null;
            for (int i=0;i<field.Layout.towns.Length;i++)
                if (new Town(field,i) is var town && (far==null || (town.Center-vale.home).sqrMagnitude>(far.Center-vale.home).sqrMagnitude)) far=town;
            var desk=new CommandPost();
            var ai=field.Planner(own,towns:new[]{far});
            var squad=Register(desk,field,Role.Line,vale.home,1);
            Register(desk,field,Role.BlackHawk,vale.home+(vale.home-far.Center).normalized*120,1);
            ai.Think(desk,1,false);
            Require(ai.Orders.Exists(d=>d.Group==squad.Id && d.Kind==Directive.Board),"the computer let a squad walk that a helicopter could fetch");
        }

        // Shot at on the way in, it may turn away. It comes back and fetches them.
        static string UnderFire()
        {
            var game=Open(CheckTerrain.Flat());
            var at=game.Map.Size.Center;
            var (aircraft,craft)=game.Stage(1,Role.BlackHawk,at-Vector2.right*300);
            var squad=game.StageCheck(1,Role.Line,at);
            Click(game,craft,at,squad:game.Groups[squad.Id]);
            Require(game.Wait(()=>aircraft.Leader.Airborne && (aircraft.Position-at).magnitude<150,60),"never came near");
            var pilot=aircraft.Leader;
            pilot.Wound(false,game.Ticks,1);
            Require(game.Wait(()=>game.Ticks<pilot.Flight.BreakUntil,2),"never broke off, "+State(aircraft,squad));
            Require(aircraft.Response=="Under fire, breaking off" && squad.PickupMove!=0,"broke off without a word, "+State(aircraft,squad));
            Require(game.Wait(()=>Aboard(squad,aircraft),240),"did not come back, "+State(aircraft,squad));
            return "came back after fire";
        }
    }
}
