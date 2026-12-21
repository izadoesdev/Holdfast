using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class LanStateChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("LAN fingerprint: "+reason);
        }

        internal static BattleOrder Transfer(Skirmish from,Skirmish to,BattleOrder order)
        {
            using var data=new MemoryStream();
            using (var writer=new BinaryWriter(data,System.Text.Encoding.UTF8,true)) order.Write(writer,from);
            data.Position=0;
            using var reader=new BinaryReader(data);
            return BattleOrder.Read(reader,to);
        }

        static void ForcedTarget()
        {
            var flat=CheckTerrain.Flat();
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            var a=new Skirmish(flat,rules,17) { Viewer=-1 };
            var b=new Skirmish(flat,rules,17);
            var at=new Vector2(100,158);
            foreach (var game in new[]{a,b})
            {
                game.StageCheck(-1,Role.AntiArmor,at);
                game.StageCheck(1,Role.Tank,at-new Vector2(32,12)).Leader.NextRound=int.MaxValue;
                game.StageCheck(1,Role.IFV,at-Vector2.right*53).Leader.NextRound=int.MaxValue;
            }
            var squad=a.Sections(-1)[^1];
            var unit=a.ResidentDesk.Units[squad.Id];
            var ifv=a.Sections(1)[^1].Leader;
            var order=new BattleOrder(Request.ForceTarget,value:ifv.Key) { Side=-1, Teams=new(){unit} };
            int issued=unit.Issued;
            a.VisibleEnemies(1,new List<VisibleEnemy>());
            Require(a.LanFingerprint()==b.LanFingerprint(),"preview changed retained sight");
            Require(order.Apply(a).Ok && a.LanFingerprint()!=b.LanFingerprint(),"vehicle priority absent from fingerprint");
            Require(Transfer(a,b,order).Apply(b).Ok && unit.Issued==issued && squad.Leader.Target==null,
                "vehicle priority moved the squad or bypassed observation");
            a.Tick();
            b.Tick();
            Require(squad.Leader.Target==ifv && a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),
                "nearer tank displaced the designated IFV or peer replay disagreed");
            var observer=ifv.LiveWitness;
            ifv.LiveWitness=null;
            Require(observer!=null && a.LanFingerprint()!=b.LanFingerprint(),"missing retained IFV witness");
            ifv.LiveWitness=observer;
            ++ifv.NextLook;
            Require(a.LanFingerprint()!=b.LanFingerprint(),"missing IFV visibility deadline");
            --ifv.NextLook;
            Require(a.LanFingerprint()==b.LanFingerprint(),"restored sight diverged");
            var hold=new BattleOrder(Request.HoldFire) { Side=-1, Teams=new(){unit} };
            Require(hold.Apply(a).Ok && a.LanFingerprint()!=b.LanFingerprint() &&
                Transfer(a,b,hold).Apply(b).Ok && squad.HoldFire && squad.ForcedTarget==null &&
                squad.Leader.Target==null,"holding fire kept a lock or failed to replay");
            a.Tick();
            b.Tick();
            Require(squad.Leader.Target==null && a.LanFingerprint()==b.LanFingerprint(),"silent peers diverged");
            var auto=new BattleOrder(Request.FireAtWill) { Side=-1, Teams=new(){unit} };
            Require(auto.Apply(a).Ok && Transfer(a,b,auto).Apply(b).Ok && !squad.HoldFire &&
                a.StateHash()==b.StateHash() && unit.Issued==issued,"fire at will disturbed the route or peer");
            var toggle=new BattleOrder(Request.HoldFire,flag:true) { Side=-1, Teams=new(){unit} };
            var first=Transfer(a,b,toggle);
            var second=Transfer(a,b,toggle);
            Require(first.Apply(b).HoldingFire && !second.Apply(b).HoldingFire && !b.Sections(-1)[squad.Id].HoldFire,
                "two guest presses before confirmation did not release hold fire");
            Require(toggle.Apply(a).HoldingFire && !toggle.Apply(a).HoldingFire && a.LanFingerprint()==b.LanFingerprint(),
                "replaying rapid fire toggles diverged");
            Require(order.Apply(a).Ok && Transfer(a,b,order).Apply(b).Ok,"could not retarget");
            a.Tick();
            b.Tick();
            Require(squad.Leader.Target==ifv && a.LanFingerprint()==b.LanFingerprint(),"retarget did not replay");
            var last=ifv.Position;
            ifv.Team.Isolated=true;
            ifv.Position+=Vector2.up*20;
            a.Tick();
            Require(!order.Apply(a).Ok && squad.Leader.Target==null && squad.ForcedTarget?.Position==last,
                "lost IFV remained a firing target or disclosed its movement");
            order.Value=squad.Leader.Key;
            Require(!order.Apply(a).Ok && squad.ForcedTarget?.Key==ifv.Key,"friendly order replaced a valid target");
            a.Stop(unit);
            Require(squad.ForcedTarget?.Key==ifv.Key && squad.ForcedTarget?.Position==last && squad.Leader.Target==null,
                "halt discarded priority or restored sight of a hidden target");
            Require(auto.Apply(a).Ok && squad.ForcedTarget==null,"fire at will retained the vehicle priority");
        }

        static void BreakContact()
        {
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            var a=new Skirmish(CheckTerrain.Flat(),rules);
            var b=new Skirmish(CheckTerrain.Flat(),rules) { Viewer=-1 };
            var at=new Vector2(358,300);
            var mine=at+Vector2.right*16;
            foreach (var game in new[]{a,b})
            {
                var team=game.StageCheck(1,Role.Line,at);
                Require(game.MineOrderAt(game.Groups[team.Id],MineOrder.AP,mine,true)==null,"field across escape route");
                for (int i=0;i<4*Production.TicksPerSecond;i++) game.Tick();
                Require(game.Minefields.Count==1 && game.Minefields[0].Armed,"escape route was clear");
                var enemy=game.StageCheck(-1,Role.Line,at-Vector2.right*65);
                team.HoldFire=enemy.HoldFire=true;
                team.OrderedStance=Stance.Crouch;
                team.Leader.See(new Sighting(enemy.Leader,game.Ticks,"Contact"));
                game.Groups[team.Id].People[team.Leader.Slot]=new PersonReport(team.Leader,game.Ticks);
            }
            var unit=a.Groups[^1];
            var squad=a.Sections(1)[unit.Id];
            var quiet=new BattleOrder(Request.Stealth,unit,flag:true);
            var retreat=new BattleOrder(Request.Withdraw,unit);
            Require(quiet.Apply(a).Ok && a.LanFingerprint()!=b.LanFingerprint() &&
                Transfer(a,b,quiet).Apply(b).Ok && a.LanFingerprint()==b.LanFingerprint(),"stealth order failed to replay");
            Require(retreat.Apply(a).Ok && Transfer(a,b,retreat).Apply(b).Ok &&
                unit.Destination.x>at.x+16 && squad.Stealth,"retreat ignored the last report or skipped the radio");
            Require(Battlefield.DistanceToLine(mine,unit.Position,unit.Destination)>Skirmish.MineRadius,
                "withdrawing squad chose a marked minefield");
            bool ran=false;
            for (int i=0;i<400;i++)
            {
                a.Tick(); b.Tick();
                ran|=squad.Leader.Running && squad.Leader.BreakingContact;
            }
            Require(ran && !squad.Stealth && squad.HoldFire && squad.Leader.Position.x>at.x+16 &&
                squad.OrderedStance==Stance.Crouch && !squad.Leader.BreakingContact && a.Minefields.Count==1 &&
                a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),
                $"withdrawal failed to run, recover or replay (ran {ran}, at {squad.Leader.Position}, {squad.Leader.Duty})");
        }

        static void Minefields()
        {
            var flat=CheckTerrain.Flat();
            var rules=new MatchRules(BattleMode.Conquest,supplies:500,versus:true);
            var a=new Skirmish(flat,rules,17);
            var b=new Skirmish(flat,rules,17) { Viewer=-1 };
            var point=new Vector2(100.5f,256.5f);
            foreach (var game in new[]{a,b})
            {
                game.StageCheck(1,Role.Engineer,point-Vector2.right*13);
                game.StageCheck(1,Role.Line,point+Vector2.up*14);
                game.StageCheck(1,Role.Line,flat.home+Vector2.up*30);
                game.StageCheck(1,Role.Tank,point+Vector2.right*16);
            }
            var engineer=a.Groups[^4];
            var infantry=a.Groups[^3];
            var command=a.Groups[^2];
            var tank=a.Groups[^1];
            bool Sync() => a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash();
            void Advance(int ticks)
            {
                for (int i=0;i<ticks;i++) { a.Tick(); b.Tick(); }
                Require(Sync(),"field work depended on the viewer");
            }
            void Order(Group g,MineOrder kind,bool ok=true,int? stale=null)
            {
                int ticket=stale ?? a.MineTicket(g,kind,point);
                string preview=a.FieldOrder(g,(FieldOp)kind,point,false);
                if (stale.HasValue) preview=BattleOrder.Stale;
                Require(Sync(),"field preview changed the world");
                var order=new BattleOrder(Request.Field,g,(int)kind){Side=g.Side,Point=point,Ticket=ticket};
                var received=Transfer(a,b,order);
                string result=order.Apply(a).Error;
                Require((result==null)==ok && result==preview &&
                    received.Apply(b).Error==result && Sync(),
                    $"{kind} field order differed / {result}");
            }
            const int second=Production.TicksPerSecond;
            Order(tank,MineOrder.AP,false);
            float opening=a.Company.Supplies;
            Order(engineer,MineOrder.IED);
            Order(engineer,MineOrder.Trigger,false);
            Require(a.Company.Supplies==opening-65 && !a.Minefields[0].SeenBy(-1),"hidden IED cost or visibility");
            Advance(4*second);
            var ied=a.Minefields[0];
            Require(ied.Armed && ied.SeenBy(1) && !ied.SeenBy(-1) &&
                a.MineTicket(a.ResidentDesk.Units[0],MineOrder.Clear,point)==0,"unreported marker leaked");
            Order(engineer,MineOrder.Trigger,false);
            Order(command,MineOrder.Trigger);
            Order(command,MineOrder.Trigger,false);
            Advance(2*second-1);
            Require(a.Minefields.Count==1 && a.AllGrenades.Count==0,"IED skipped warning");
            Advance(1);
            Require(a.Minefields.Count==0 && a.AllGrenades.Count==1 && a.Map.Routes.BadLanding(point),
                "manual burst did not resolve once");

            float before=a.Company.Supplies;
            Order(infantry,MineOrder.Decoy);
            foreach (var game in new[]{a,b}) game.Stop(game.Groups[infantry.Id]);
            Advance(1);
            Require(a.Minefields.Count==0 && a.Company.Supplies==before,"cancelled decoy kept its charge");

            Order(engineer,MineOrder.AP);
            // Let the distant Hold and its acknowledgement cross the radio.
            Advance(7*second);
            Order(infantry,MineOrder.Clear,false,ied.Id);
            Order(infantry,MineOrder.Clear);
            Advance(3*second);
            Require(a.WorkingMine(infantry),"infantry matched specialist clearance speed");
            foreach (var game in new[]{a,b}) game.Stop(game.Groups[infantry.Id]);
            Advance(1);
            Require(!a.WorkingMine(infantry) && a.Minefields[0].Armed,"interrupted clearance removed field");
            Order(engineer,MineOrder.Clear);
            Advance(3*second);
            Require(a.Minefields.Count==0 && a.AllGrenades.Count==0,"engineer clearance caused a blast");

            Order(engineer,MineOrder.AT);
            Advance(4*second);
            foreach (var game in new[]{a,b})
                Require(game.DirectedMove(game.Groups[tank.Id],point),"tank refused marked destination");
            for (int i=0;i<20*second && a.Minefields.Count!=0;i++) { a.Tick(); b.Tick(); }
            var driver=a.Sections(1)[tank.Id].Leader;
            Require(Sync() && a.Minefields.Count==0 && driver.Mobile && driver.Injuries==5 &&
                driver.SlowedUntil>a.Ticks,"explicit friendly move did not take a single AT hit");

            point=engineer.Position-Vector2.up*13;
            Order(engineer,MineOrder.Alarm);
            Advance(4*second);
            foreach (var game in new[]{a,b})
            {
                var scout=game.StageCheck(-1,Role.Engineer,point+Vector2.left*16);
                foreach (var team in game.Sections(1)) team.HoldFire=true;
                scout.HoldFire=true;
                Require(!game.Minefields[0].SeenBy(-1),"alarm known before observation");
            }
            Advance(6);
            Require(a.Minefields[0].SeenBy(-1),"engineers failed to mark an exposed alarm");
            void SurveyFrom(float distance)
            {
                foreach (var game in new[]{a,b})
                    foreach (var p in game.Sections(-1)[game.ResidentDesk.Units[^1].Id].People)
                        p.Position=p.Previous=p.Goal=point+Vector2.left*distance+Vector2.up*p.Slot;
            }
            SurveyFrom(40);
            Advance(Skirmish.MineFresh+6);
            Require(a.Rival.MarkedFields.Single().Uncertain(-1,a.Ticks),"unobserved field stayed confirmed");
            Order(engineer,MineOrder.Clear);
            Advance(3*second+6);
            Require(a.Minefields.Count==0 && a.Rival.MarkedFields.Count==1 &&
                a.MineTicket(a.ResidentDesk.Units[^1],MineOrder.Clear,point)!=0,"distant clearance leaked through fog");
            SurveyFrom(16);
            Advance(6);
            Require(a.Rival.MarkedFields.Count==0,"returning observers failed to retire a stale field");
            Order(engineer,MineOrder.Alarm);
            Advance(4*second+6);
            Require(a.Minefields[0].SeenBy(-1),"replacement alarm was not sighted");
            foreach (var game in new[]{a,b})
            {
                var crossing=game.ResidentDesk.Units[^1];
                var crew=game.StageCheck(-1,Role.Line,point+Vector2.down*10);
                crew.HoldFire=true;
                game.ResidentDesk.Units[crew.Id].Busy=false;
                Require(game.Move(crossing,point,true),"opposing advance refused");
            }
            var clearing=a.ResidentDesk.Units[^1];
            Order(clearing,MineOrder.Clear);
            int finish=a.Minefields[0].Finish;
            for (int i=0;i<20*second && a.Minefields.Count!=0;i++) { a.Tick(); b.Tick(); }
            Require(Sync() && a.Ticks<finish && a.Minefields.Count==0 && a.AllGrenades.Count==0 &&
                a.Headquarters.Log.Any(d=>d.Urgent && d.Position==point),"alarm failed to report without harm");
            Advance(5);
            Require(!a.WorkingMine(clearing) && a.Rival.MarkedFields.Count==0 &&
                a.MineTicket(clearing,MineOrder.Clear,point)==0,"spent alarm retained the crew or blocked a fresh survey");
        }

        static void Transport()
        {
            var flat=CheckTerrain.Flat();
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            var a=new Skirmish(flat,rules,17);
            var b=new Skirmish(flat,rules,17) { Viewer=-1 };
            var park=new Vector2(25.5f,157.5f);
            foreach (var game in new[]{a,b})
            {
                game.StageCheck(1,Role.Hauler,park);
                game.StageCheck(1,Role.Line,park-Vector2.up*18);
                game.StageCheck(1,Role.Line,park+Vector2.up*18);
                game.StageCheck(1,Role.Medic,park+Vector2.left*15);
            }
            var teams=a.Sections(1);
            int id=teams.Count-4;
            var truck=a.Groups[id];
            var first=a.Groups[id+1];
            var second=a.Groups[id+2];
            var driver=teams[id].Leader;
            bool Synced() => a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash();
            var pit=park+Vector2.right*40;
            a.Map.Routes.MarkImpact(pit);
            Require(a.LanFingerprint()!=b.LanFingerprint() && a.StateHash()!=b.StateHash(),
                "one-sided blast pit missing from replay");
            b.Map.Routes.MarkImpact(pit);
            Require(Synced(),"identical blast pits diverged");
            var lane=WheelSteer.DockSweep(park,park+Vector2.right*8);
            a.Map.Routes.HoldBay(truck,park,lane);
            b.Map.Routes.HoldBay(b.Groups[id],park,lane);
            Order(new BattleOrder(Request.Board,first){Target=truck},false);
            Require(a.SeatsReserved(truck)==0 && b.SeatsReserved(b.Groups[id])==0,
                "blocked boarding held seats");
            a.Map.Routes.LeaveBay(truck);
            b.Map.Routes.LeaveBay(b.Groups[id]);

            void Order(BattleOrder order,bool expected=true)
            {
                var copy=Transfer(a,b,order);
                var result=order.Apply(a);
                var other=copy.Apply(b);
                Require(result.Ok==expected && result.Error==other.Error && Synced(),
                    $"Transport {order.Kind} at {a.Ticks} / {result.Error} / {other.Error}");
            }
            void Until(Func<bool> done,string step)
            {
                for (int i=0;i<600 && !done();i++) { a.Tick(); b.Tick(); }
                Require(done() && Synced(),$"{step} at {a.Ticks} / {first.Activity} / {second.Activity} / {truck.Activity}");
            }
            var board=new BattleOrder(Request.Board,first){Target=truck};
            Order(board);
            Order(new(Request.Hold,first));
            Require(a.SeatsReserved(truck)==0,"hold retained a seat reservation");
            Order(board);
            Order(new(Request.Board,second){Target=truck});
            Order(new(Request.Board,a.Groups[id+3]){Target=truck},false);
            Require(a.SeatsReserved(truck)==12 && a.SeatsUsed(truck)==0 && !a.CanHaul(truck),
                "units boarded remotely or a loaded truck was available for dispatch");
            Until(()=>first.Riding==truck && second.Riding==truck,"squad pickup");
            Require(a.SeatsUsed(truck)==12 && a.SeatsReserved(truck)==0 && !a.CanOrder(first),
                "reported riders still orderable or counted twice");
            Order(new(Request.Move,first){Point=park},false);
            Order(new(Request.Move,truck){Point=park+Vector2.right*22});
            Until(()=>(driver.Position-park).sqrMagnitude>64,"drive with passengers");
            foreach (var p in teams[id+1].People)
                Require(p.Aboard && !p.Mobile && p.Position==driver.Position && !first.Reports[p.Slot].OnField,
                    "a rider was left on the field");
            Order(new(Request.Unload,truck));
            Until(()=>first.Riding==null && second.Riding==null,"stop and dismount");
            Require(!driver.TravelPending && a.CanOrder(first) && a.SeatsUsed(truck)==0,"unloaded in motion");
            foreach (var p in teams[id+1].People)
            {
                Require(p.Mobile && a.Map.Routes.Free(p.Position,Travel.Foot),"invalid passenger exit");
                foreach (var q in teams[id+2].People)
                    Require((p.Position-q.Position).sqrMagnitude>=Battlefield.SlotGapSquared,"overlapping squads");
            }
            Until(()=>!truck.ActiveOrder,"unload acknowledgement");
            Order(board);
            Until(()=>first.Riding==truck,"second pickup");
            foreach (var game in new[]{a,b})
                game.Sections(1)[id].Leader.Wound(false,game.Ticks,damage:Profile.Durability(Role.Hauler));
            Until(()=>first.Riding==null,"escape wreck");
            Require(a.CanOrder(first) && teams[id+1].Leader.Strain>0,"wreck stranded passengers or caused no pressure");

            // A new driver order can overtake both pickup messages on the same radio tick.
            var road=park+new Vector2(50,72);
            int start=teams.Count;
            foreach (var game in new[]{a,b})
            {
                game.StageCheck(1,Role.Hauler,road);
                game.StageCheck(1,Role.Line,road+Vector2.up*18);
                game.StageCheck(1,Role.Line,road-Vector2.up*18);
                game.StageCheck(1,Role.IFV,road+Vector2.left*32);
                game.StageCheck(1,Role.Medic,road+Vector2.left*20);
            }
            truck=a.Groups[start];
            first=a.Groups[start+1];
            second=a.Groups[start+2];
            driver=teams[start].Leader;
            Order(new(Request.Move,truck){Point=road+Vector2.right*60});
            Until(()=>driver.Velocity.sqrMagnitude>1,"rolling pickup");
            int issued=truck.Issued;
            var pickup=new BattleOrder(Request.Board,first){Target=truck};
            Order(pickup);
            Order(new(Request.Board,second){Target=truck});
            Require(truck.Order==Intent.Hold && truck.Issued==issued+1 && a.SeatsReserved(truck)==12 &&
                first.Order==Intent.Hold && second.Order==Intent.Hold &&
                first.Purpose==MovePurpose.Board && second.Purpose==MovePurpose.Board,
                "moving pickup recalled the driver twice or sent passengers into the road");
            Order(new(Request.Move,truck){Point=road+Vector2.right*45});
            Until(()=>first.Boarding==null && second.Boarding==null,"superseded pickup");
            Require(truck.Order==Intent.Move && truck.Issued==issued+2 &&
                a.SeatsReserved(truck)==0 && a.SeatsUsed(truck)==0,"departure left reservations or lost its order");
            Order(new(Request.Deliver,truck){Target=first});
            var route=truck.Supply;
            issued=truck.Issued;
            Order(pickup,false);
            Require(route!=null && truck.Supply==route && truck.Issued==issued && first.Boarding==null,
                "pickup interrupted an active supply run");
            Order(new(Request.Detach,truck));
            Order(new(Request.Move,truck){Point=road+Vector2.right*30});
            var cover=teams[first.Id].Position;
            Order(pickup);
            Until(()=>
            {
                if (driver.TravelPending || driver.Velocity.sqrMagnitude>=.01f)
                    Require(teams[first.Id].Position==cover && first.Order==Intent.Hold,
                        "passengers left cover before the truck stopped");
                return first.Riding==truck;
            },"moving pickup after release from supply");
            Order(new(Request.Unload,truck));
            Order(new(Request.Board,second){Target=truck},false);
            Until(()=>teams[first.Id].Riding==null,"protected dismount");
            // Delay the passengers' roll call until the driver has acknowledged the stop.
            foreach (var game in new[]{a,b}) game.Sections(1)[first.Id].NextReport=int.MaxValue;
            Until(()=>!truck.Pending,"driver unload acknowledgement");
            Require(first.Riding==truck && a.SeatsUsed(truck)>0,"missing stale passenger report");
            issued=truck.Issued;
            Order(new(Request.Unload,truck),false);
            Require(truck.Issued==issued,"an empty truck accepted another unload");
            foreach (var game in new[]{a,b}) game.Sections(1)[first.Id].NextReport=game.Ticks+1;
            Until(()=>first.Riding==null,"dismount report");
            Order(pickup);
            Until(()=>first.Riding==truck,"pickup after stale unload");

            // A tracked vehicle can have zero road speed while its door is still swinging.
            var carrier=a.Groups[start+3];
            var hull=teams[carrier.Id].Leader;
            uint parked=hull.ReactionFingerprint(a.Ticks);
            Order(new(Request.Move,carrier){Point=hull.Position,Heading=Vector2.up});
            Until(()=>!hull.TravelPending && hull.Velocity.sqrMagnitude<.01f && hull.Facing.y>0 &&
                hull.Facing.x>0,"turning in place");
            Require(hull.ReactionFingerprint(a.Ticks)!=parked,"a pivot looked parked in the fingerprint");
            var aid=a.Groups[start+4];
            Order(new(Request.Board,aid){Target=carrier});
            Require(carrier.Order==Intent.Hold && aid.Order==Intent.Hold && aid.Boarding==carrier,
                "medics approached a pivoting hull");
            foreach (var game in new[]{a,b})
            {
                var medics=game.Sections(1)[aid.Id];
                var patient=medics.People[1];
                patient.Health=Condition.Injured;
                patient.Position=medics.Leader.Position+Vector2.up;
                medics.Leader.Assist(game.Map,patient,tick:game.Ticks);
                Require(patient.Helper==medics.Leader,"medic did not start treatment during pickup");
            }
            Until(()=>aid.Boarding==null && teams[aid.Id].LastReceived==aid.Issued,"pickup interrupted by treatment");
            Require(teams[aid.Id].People[1].Helper==teams[aid.Id].Leader && a.SeatsReserved(carrier)==0,
                "a late boarding order released a patient or kept the seats");
        }

        static string AirSupport()
        {
            var flat=CheckTerrain.Flat();
            var rules=new MatchRules(BattleMode.Conquest,supplies:Sortie.Price-1,versus:true);
            var a=new Skirmish(flat,rules,17) { Viewer=-1 };
            var b=new Skirmish(flat,rules,17);
            var station=new Vector2(320,200);
            var visible=new List<VisibleEnemy>();
            bool Synced() => a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash();
            void Send(BattleOrder order,bool success=true)
            {
                var copy=Transfer(a,b,order);
                var receipt=order.Apply(a);
                var replay=copy.Apply(b);
                Require(receipt.Ok==success && replay.Error==receipt.Error && Synced(),
                    $"Air order {order.Kind} at {a.Ticks} / {receipt.Error} / {replay.Error}");
            }
            void Advance(int ticks,Func<bool> until=null)
            {
                for (int i=0;i<ticks && (until==null || !until());i++)
                {
                    // Sample only one view. A replay never opens a camera.
                    a.AirContacts(.5f,visible);
                    a.AirWrecks(visible);
                    a.Tick();
                    b.Tick();
                }
                Require(Synced(),"air replay diverged");
            }
            void Dispatch(Skirmish game,Vector2 point)
            {
                Require(new BattleOrder(Request.CallAir){Point=point}.Apply(game).Ok,"fresh call refused");
                for (int i=0;i<Sortie.Travel;i++) game.Tick();
            }
            var call=new BattleOrder(Request.CallAir) { Side=-1, Point=station };
            var district=new Skirmish(flat,rules.With(supplies:Sortie.Price,alderFaction:Faction.FreeTowns),17) { Viewer=-1 };
            foreach (var order in new[]{new BattleOrder(Request.Recruit,value:(int)Role.Specialist),
                new BattleOrder(Request.Mission,district.Groups[0]),
                new BattleOrder(Request.PostTeam,value:(int)Role.Tank,flag:true){Site=district.Company.Sites[0]}})
            {
                Require(!order.Apply(district).Ok,"District accepted a restricted order");
                try { Transfer(district,district,order); Require(false,"District packet accepted for "+order.Kind); }
                catch (InvalidDataException) { }
            }
            Require(Transfer(district,district,call).Apply(district).Ok && district.Rival.Air.Active &&
                !district.Company.Air.Active,"Union opponent lost its flight");
            var watch=PostRoster.Empty.With(Role.Mortar,true).With(Role.Sniper,true);
            var request=Transfer(district,district,new BattleOrder(Request.Watch,flag:true){Watch=watch});
            Require(request.Watch.Has(Role.Mortar) && request.Watch.Has(Role.Sniper) &&
                district.WatchError(request.Watch)==null,"Rebel outpost lost its watch roles");
            var flight=Transfer(district,district,new BattleOrder(Request.CallAir){Point=station});
            Require(flight.Apply(district).Ok && district.Company.Air.Active && district.Company.Supplies==0 &&
                !flight.Apply(district).Ok && district.Rival.Air.Active,"Rebel air dispatch or ticket mismatch");
            district.Company.Supplies=district.Company.UnitCost(Role.Drone);
            district.Company.Personnel=Profile.Roster[(int)Role.Drone].Personnel;
            var drone=new BattleOrder(Request.Recruit,value:(int)Role.Drone);
            Require(Transfer(district,district,drone).Apply(district).Ok && district.Company.Queue[0].Role==Role.Drone,
                "District lost its survey team on the wire");
            Send(call,false);
            Require(a.Own.Supplies==rules.Supplies && !a.Own.Air.Active,"short call debited supplies");
            foreach (var game in new[]{a,b})
            {
                game.Rival.Supplies=Sortie.Price*3;
                game.StageCheck(1,Role.Line,station+Vector2.up*12);
            }
            Send(new(Request.CallAir) { Side=-1, Point=a.Company.Yard },false);
            Send(call);
            Send(call,false);
            Require(a.Own.Air.Active && a.Own.Supplies==2*Sortie.Price && !a.Company.Air.Active &&
                a.Company.Supplies==rules.Supplies,"air call crossed sides or charged twice");
            int key=a.Sections(1)[^1].Leader.Key;
            int ticket=a.Own.Air.Ticket;
            var strike=new BattleOrder(Request.Strike,value:key) { Side=-1, Ticket=ticket };
            var recall=new BattleOrder(Request.RecallAir) { Side=-1, Ticket=ticket };
            Advance(Sortie.Travel-1);
            a.AirContacts(1,visible);
            Require(visible.Count==0 && !a.HasAirContact(key),"early view while en route");
            Send(strike,false);
            Advance(1);
            for (int i=0;i<24;i++) a.AirContacts(i/24f,visible);
            Require(visible.Exists(p=>p.Key==key) && !a.OwnDesk.Contacts.ContainsKey(key) &&
                a.Own.Air.Remaining(a.Ticks)==Sortie.Duration && Synced(),"paused feed advanced time or issued reports");
            b.AirContacts(1,visible);
            Require(visible.Count==0,"other desk inherited drone sight");
            Send(new(Request.Strike,value:a.Sections(-1)[0].Leader.Key) { Side=-1, Ticket=ticket },false);
            Send(strike);
            Send(strike,false);
            var balance=a.Own.Supplies;
            Send(recall);
            Require(!a.Own.Air.Active && a.Own.Supplies==balance,"recall refunded supplies");
            ++b.Rival.Air.ReadyAt;
            Require(a.StateHash()!=b.StateHash() && a.LanFingerprint()!=b.LanFingerprint(),"refit not fingerprinted");
            --b.Rival.Air.ReadyAt;
            Send(call,false);
            call.Ticket=ticket;
            Advance(Sortie.Refit-1);
            Send(call,false);
            Advance(1);
            Send(call);
            Send(recall,false);
            Send(strike,false);
            strike.Ticket=a.Own.Air.Ticket;
            Advance(Sortie.Travel+Sortie.Delay);
            Require(a.Shells.Count==0 && a.Own.Air.Remaining(a.Ticks)==Sortie.Duration-Sortie.Delay,
                "recalled strike resolved or countdown drifted");
            // Keep watching past the old 90-second limit before committing the strike.
            Advance(90*Production.TicksPerSecond);
            Send(strike);
            Advance(Sortie.Delay-1);
            Require(a.Shells.Count==0 && a.Own.Air.Strike==AirStrike.Inbound,"strike landed early");
            var squad=a.Sections(1)[^1].People;
            var flank=squad[0].Position+Vector2.right*12;
            var exposed=a.StageCheck(1,Role.Line,flank).Leader;
            b.StageCheck(1,Role.Line,flank);
            Advance(1);
            Require(exposed.Blast.Tick==a.Ticks && exposed.Blast.Push>0,"Hellfire missed the open flank at 12 m");
            int disabled=0;
            foreach (var soldier in squad) if (!soldier.Mobile) disabled++;
            Require(a.Shells.Count==1 && a.Shells[0].Burst && b.Shells.Count==1 && b.Shells[0].Burst &&
                a.Shells[0].Explosion==a.Ticks && a.Own.Air.Strike==AirStrike.Complete && !squad[0].Mobile &&
                disabled>=4,$"late Hellfire disabled {disabled}/{squad.Length} in the open or missed a peer's burst");
            Send(strike,false);
            Advance(a.Own.Air.Remaining(a.Ticks)-1);
            Require(a.Own.Air.Active,"drone departed early");
            Advance(1);
            Require(!a.Own.Air.Active && !b.Rival.Air.Active && a.Own.Air.UntilReady(a.Ticks)==Sortie.Refit,
                "expiry failed to start refit");

            var armor=new Skirmish(flat,rules.With(supplies:Sortie.Price));
            Dispatch(armor,station);
            var tank=armor.StageCheck(-1,Role.Tank,station+Vector2.up*80).Leader;
            var nearbyTank=armor.StageCheck(-1,Role.Tank,tank.Position+Vector2.right*9).Leader;
            Require(armor.StrikeError(armor.Own,tank.Key,out bool danger)==null && !danger &&
                new BattleOrder(Request.Strike,value:tank.Key){Ticket=armor.Own.Air.Ticket}.Apply(armor).Ok,
                "could not designate tank");
            armor.Map.BlockSite(tank.Position-Vector2.up*8,3);
            armor.StageCheck(1,Role.Hauler,tank.Position+Vector2.right*24);
            for (int i=1;i<Sortie.Delay;i++) armor.Tick();
            Require(tank.Injuries==0,"tank already damaged before impact");
            armor.Tick();
            Require(armor.Own.Air.Strike==AirStrike.Complete && tank.Health==Condition.Dead &&
                nearbyTank.Mobile && !armor.HasAirContact(tank.Key),
                $"Hellfire damage to targeted and adjacent tanks: {tank.Injuries}, {nearbyTank.Injuries}");

            var edge=new Skirmish(flat,rules.With(supplies:Sortie.Price));
            var home=edge.Foe.Yard;
            var direction=(station-home).normalized;
            float radius=Skirmish.YardProtection(edge.Foe.Sites[0]);
            Dispatch(edge,home+direction*(radius+15));
            var guard=edge.StageCheck(-1,Role.Hauler,home+direction*(radius-5)).Leader;
            var border=new BattleOrder(Request.Strike,value:guard.Key){Ticket=edge.Own.Air.Ticket};
            Require(edge.HasAirContact(guard.Key) && border.Apply(edge).Error==Skirmish.YardNotice,
                "panning past the station reached a protected unit");
            var yard=new BattleOrder(Request.Strike,value:Skirmish.StrikePointKey(guard.Position)){Ticket=edge.Own.Air.Ticket};
            Require(Transfer(edge,edge,yard).Apply(edge).Error==Skirmish.YardNotice && edge.Own.Air.Strike==AirStrike.Ready,
                "a ground designation bypassed yard protection or spent the strike");
            guard.Position=home+direction*(radius+5);
            Require(border.Apply(edge).Ok,"unit outside the protected area refused");
            guard.Position=home+direction*(radius-5);
            edge.Tick();
            Require(edge.Own.Air.Strike==AirStrike.Protected && edge.Shells.Count==0,"base protection lost on entry");

            var abort=new Skirmish(flat,rules.With(supplies:Sortie.Price));
            Require(new BattleOrder(Request.CallAir){Point=station}.Apply(abort).Ok &&
                new BattleOrder(Request.RecallAir){Ticket=abort.Own.Air.Ticket}.Apply(abort).Ok &&
                abort.Own.Supplies==0 && !abort.Own.Air.Active && abort.Own.Air.UntilReady(abort.Ticks)==Sortie.Refit,
                "recalling a flight in transit refunded or skipped refit");

            void Interrupted(bool death)
            {
                var game=new Skirmish(flat,rules.With(supplies:Sortie.Price));
                Dispatch(game,station);
                var enemy=game.StageCheck(-1,Role.Line,station+Vector2.up*200).Leader;
                var f=game.Own;
                var order=new BattleOrder(Request.Strike,value:enemy.Key){Ticket=f.Air.Ticket};
                var at=enemy.Position;
                Require(game.HasAirContact(enemy.Key),"Reaper missed the outer patrol area");
                enemy.Position=station+Vector2.up*(Sortie.Radius+1);
                game.Headquarters.Receive(new Sighting(enemy.Key,0,"Old report",at,Vector2.left,Role.Line),0);
                game.AirContacts(1,visible);
                Require(!visible.Exists(p=>p.Key==enemy.Key) && !order.Apply(game).Ok,"old report gave live sight");
                enemy.Position=at;
                Require(order.Apply(game).Ok,"returning contact still rejected");
                if (death) enemy.Health=Condition.Dead;
                else enemy.Position=station+Vector2.up*(Sortie.Radius+1);
                game.Tick();
                game.AirContacts(1,visible);
                Require(!visible.Exists(p=>p.Key==enemy.Key),"lost contact still drawn");
                Require(f.Air.Strike==AirStrike.Lost,"strike survived interruption");
                for (int i=0;i<Sortie.Delay;i++) game.Tick();
                Require(game.Shells.Count==0 && !order.Apply(game).Ok,"interrupted strike repeated");
            }
            Interrupted(false);
            Interrupted(true);

            flat.props=new[]{new Vale.Prop {model="PostOffice",x=station.x-65,z=station.y,size=1,radius=4}};
            var haze=new Skirmish(flat,rules.With(supplies:Sortie.Price));
            Dispatch(haze,station);
            var wreck=haze.StageCheck(-1,Role.Hauler,station+Vector2.left*10).Leader;
            wreck.Wound(false,haze.Ticks,damage:Profile.Durability(wreck.Team.Role));
            bool Drawn()
            {
                haze.AirContacts(1,visible);
                Require(!visible.Exists(p=>p.Key==wreck.Key) && !haze.HasAirContact(wreck.Key),"wreck became a live unit");
                haze.AirWrecks(visible);
                return visible.Exists(p=>p.Key==wreck.Key && p.Motion.Dead);
            }
            Require(Drawn(),"visible wreck missing");
            var spot=wreck.Position;
            wreck.Position=station+Vector2.left*(Sortie.Radius+1);
            Require(!Drawn(),"wreck revealed outside view");
            wreck.Position=spot;
            Require(Drawn(),"returning wreck remained hidden");
            wreck.Scrapped=true;
            Require(!Drawn(),"scrapped wreck lingered");
            var scout=haze.StageCheck(1,Role.Drone,flat.home+Vector2.right*25);
            var far=haze.StageCheck(-1,Role.Line,station+Vector2.up*64).Leader;
            var medic=haze.StageCheck(-1,Role.Medic,station+Vector2.right*18).Leader;
            Require(haze.HasAirContact(far.Key),"clear station missed its contact");
            Require(haze.HasAirContact(medic.Key) && !new BattleOrder(Request.Strike,value:medic.Key)
                {Ticket=haze.Own.Air.Ticket}.Apply(haze).Ok,"medical contact accepted");
            haze.Map.AddSmoke(far.Position.World(haze.Map.Elevation(far.Position)),haze.Ticks-60,-1);
            haze.Map.AdvanceSmoke(haze.Ticks);
            var obscured=new BattleOrder(Request.Strike,value:far.Key){Ticket=haze.Own.Air.Ticket};
            haze.AirContacts(1,visible);
            Require(haze.VisibleSmoke(haze.Map.Smoke[0],air:true) && visible.Exists(p=>p.Key==far.Key) &&
                haze.StrikeError(haze.Own,far.Key,out _)==null && !haze.OwnDesk.Contacts.ContainsKey(far.Key),
                "smoke blocked a Reaper target or leaked a field report");
            for (int i=0;i<Sortie.Duration-Sortie.Delay;i++) haze.Tick();
            Require(haze.HasAirContact(far.Key) && !obscured.Apply(haze).Ok && haze.Own.Air.Strike==AirStrike.Ready,
                "cleared view lost contact or accepted a strike too late");

            var house=haze.Map.Structures.Find(b=>b.Model=="PostOffice");
            var sentry=haze.StageCheck(-1,Role.Line,house.Door).Leader;
            sentry.Previous=sentry.Position=house.Door;
            Require(sentry.Hold(haze.Map,house,1),"sentry refused entry");
            for (int i=1;i<=300 && !sentry.AtPost;i++) sentry.Step(haze.Map,haze.Ticks+i);
            scout.DronePoint=station;
            haze.AirContacts(1,visible);
            Require(sentry.AtPost && !house.IsRoof(sentry.Post) && !haze.DroneSees(scout,sentry) &&
                visible.Exists(p=>p.Key==sentry.Key) && haze.HasAirContact(sentry.Key),
                "indoor sentry missing from Reaper or revealed to patrol");
            var patrol=haze.OwnGroups[scout.Id];
            Require(patrol.Scouting && haze.DronePose(patrol,1,out var before) &&
                new BattleOrder(Request.RecallAir){Ticket=haze.Own.Air.Ticket}.Apply(haze).Ok &&
                patrol.Scouting && haze.DronePose(patrol,1,out var after) && before==after &&
                !haze.HasAirContact(far.Key),"paid recall disturbed the free patrol or kept paid sight");

            var timed=new Skirmish(flat,rules.With(mode:BattleMode.Holdout,minutes:1,supplies:Sortie.Price));
            Dispatch(timed,station);
            var ally=timed.StageCheck(1,Role.Line,station);
            var close=timed.StageCheck(-1,Role.Line,ally.Position+Vector2.right*18).Leader;
            var nearby=new BattleOrder(Request.Strike,value:close.Key){Ticket=timed.Own.Air.Ticket};
            Require(timed.StrikeError(timed.Own,close.Key,out bool warning)==null && warning &&
                nearby.Apply(timed).Ok && timed.Own.Air.Strike==AirStrike.Inbound && !nearby.Apply(timed).Ok,
                "close strike lacked its warning, was vetoed or could be ordered twice");
            for (int i=timed.Ticks;i<timed.Rules.Deadline;i++) timed.Tick();
            Require(timed.Winner!=0 && !timed.Own.Air.Active && !nearby.Apply(timed).Ok,"flight survived the result");

            // Aim beside the stairwell so the intact deck intercepts the strike.
            var roof=house.ToWorld(Vector2.right);
            foreach (var aim in new[]{station+new Vector2(.0625f,-.0625f),roof})
            {
                a=new Skirmish(flat,rules.With(supplies:Sortie.Price),17);
                b=new Skirmish(flat,a.Rules,17) { Viewer=-1 };
                Send(new(Request.CallAir){Point=station});
                Advance(Sortie.Travel);
                int pointKey=Skirmish.StrikePointKey(aim);
                Require(Skirmish.TryStrikePoint(pointKey,out var point) && point==aim &&
                    !Skirmish.TryStrikePoint(key,out _) && !a.HasAirContact(pointKey),"strike point and personnel key collided");
                var landing=a.ShellLanding(point,out var building);
                Require(aim==roof ? building?.Id==house.Id && landing.y>a.Map.Natural(point)+Structure.Upstairs :
                    building==null && landing.y==a.Map.ImpactFloor(point),"missing roof or open ground beneath the strike");
                Send(new(Request.Strike,value:pointKey){Ticket=a.Own.Air.Ticket});
                Require(a.Own.Air.Contact==pointKey && b.Company.Air.Contact==pointKey,"strike point changed on the wire");
                Advance(Sortie.Delay);
                Require(a.Own.Air.Strike==AirStrike.Complete && a.Shells.Count==1 && b.AllShells.Count==1 &&
                    a.Shells[0].Burst && a.Shells[0].Landing==landing && b.AllShells[0].Landing==landing,
                    "peers disagreed on the ground or roof impact");
                Require(!b.Shells[0].Burst && b.Shells[0].Landing==default && b.Shells[0].Muzzle==default,
                    "an unwitnessed strike exposed its position to the opposing viewer");
            }

            // The two players see opposite sides. The aircraft follows the same command on both.
            a=new Skirmish(flat,rules,17) { Viewer=-1 };
            b=new Skirmish(flat,rules,17);
            var pilots=a.StageCheck(-1,Role.Drone,station);
            b.StageCheck(-1,Role.Drone,station);
            var unit=a.OwnGroups[pilots.Id];
            var perch=station+Vector2.right*150;
            var task=new BattleOrder(Request.Patrol,unit,flag:true){Side=-1,Point=perch,Ticket=unit.Issued};
            Send(task,false);
            Advance(80);
            var crewStart=pilots.Position;
            var launch=pilots.DronePoint;
            Send(task);
            Require(pilots.DronePoint==launch && pilots.DroneTask==Patrol.Hover,"patrol teleported or lost hover");
            var bad=task;
            bad.Point=station+Vector2.right*(VehicleLibrary.DroneLink+5);
            Send(bad,false);
            Advance(1);
            Require(Vector2.Distance(launch,pilots.DronePoint)<=VehicleLibrary.DroneNormalSpeed*Skirmish.Step+.001f,
                "patrol jumped to its new assignment");
            Advance(280);
            Require(pilots.DronePoint==perch && pilots.Position==crewStart && unit.Issued==task.Ticket && unit.Scouting,
                "hover moved the crew, lost its position or stopped reporting");
            task.Flag=false;
            Send(task);
            Advance(240);
            Require(Mathf.Abs(Vector2.Distance(perch,pilots.DronePoint)-VehicleLibrary.DroneOrbit)<.1f,
                "remote orbit missed its assigned centre");

            // Both aircraft can see the impact beyond the obstacle. Neither can see the other gun.
            var impact=perch-Vector2.right*45;
            a.Company.Supplies=b.Company.Supplies=Sortie.Price;
            Send(new(Request.CallAir){Point=perch});
            Advance(Sortie.Travel);
            foreach (var game in new[]{a,b})
            {
                game.Map.BlockSite(station+Vector2.right*30,10,5);
                Require(!game.Map.ClearSight(crewStart,2,impact,2),"missing ground obstruction under the patrol");
                game.StageCheck(-1,Role.Sokol,impact+Vector2.up*320).HoldFire=true;
                game.StageCheck(1,Role.Mortar,impact+Vector2.right*320).HoldFire=true;
            }

            void Observe(Group crew,bool withdraw=false)
            {
                var shooter=crew.Side==a.Viewer ? a : b;
                var other=shooter==a ? b : a;
                var gun=shooter.Sections(crew.Side)[crew.Id];
                Send(new(Request.Mission,crew){Side=crew.Side,Point=impact});
                bool Fired() => gun.Mission?.Serial==crew.Issued && shooter.Shells.Count>0 &&
                    shooter.Shells[^1].Tick==shooter.Ticks && shooter.Shells[^1].Side==crew.Side;
                Advance(a.Company.Air.Remaining(a.Ticks),Fired);
                Require(Fired(),"no launch during the Reaper patrol");
                var round=shooter.Shells[^1];
                var mission=gun.Mission;
                var unseen=other.Shells[^1];
                Require(round.Source==crew.Role && round.Launch && !unseen.Launch &&
                    unseen.Muzzle==default && unseen.Landing==default,
                    "aircraft disclosed a hidden trajectory before impact");
                if (withdraw)
                {
                    Send(new(Request.RecallAir){Ticket=a.Company.Air.Ticket});
                    Send(new BattleOrder(Request.Move,unit){Side=-1,Point=crewStart+Vector2.left*18});
                    Send(task,false);
                    Advance(1);
                    Require(!unit.Scouting && pilots.DroneTask==Patrol.Returning,"remote drone kept scouting on recall");
                }
                Advance(round.Explosion-a.Ticks);
                var incoming=other.Shells.First(s=>s.AudioId==round.AudioId);
                var burst=round.Landing.Ground().World(2);
                Require(!a.SeenBlast(burst,1) && !a.SeenBlast(burst,-1),"a ground observer could correct the shot");
                Require(!incoming.Launch && incoming.Muzzle==default && incoming.Burst==!withdraw &&
                    (withdraw ? incoming.Landing==default : incoming.Landing.Ground()==round.Landing.Ground()),
                    "aerial observation disclosed the gun or kept sight after recall");
                Require(gun.Mission==mission && (round.Adjusting || mission.Rounds>0) &&
                    mission.Adjusted==(withdraw ? 0 : 1),
                    "the crew missed a correction or adjusted without an observer");
                if (withdraw)
                {
                    // The return clock started on recall, while the round was in flight.
                    Advance(360-(round.Flight-1));
                    Require(pilots.DroneTask==Patrol.Local && pilots.Position!=crewStart,"remote drone stranded its crew");
                }
            }
            // At this range the first Sokol shell lands before the last gun cycle.
            Observe(a.OwnGroups[^1]);
            Observe(a.Groups[^1]);
            Observe(a.Groups[^1],withdraw:true);

            a=new Skirmish(flat,rules,17) { Viewer=-1 };
            b=new Skirmish(flat,rules,17);
            var mark=station+Vector2.right*75;
            foreach (var game in new[]{a,b})
            {
                game.StageCheck(-1,Role.Hauler,mark+Vector2.up*16);
                game.StageCheck(-1,Role.Drone,station).HoldFire=true;
                game.StageCheck(1,Role.Ambulance,mark-Vector2.up*18);
                game.StageCheck(1,Role.Tank,mark).HoldFire=true;
            }
            Advance(80);
            pilots=a.Sections(-1)[^1];
            unit=a.OwnGroups[pilots.Id];
            var tracked=a.Sections(1)[^1].Leader;
            var dive=new BattleOrder(Request.DroneStrike,unit,tracked.Key){Side=-1,Ticket=unit.DroneLaunch};
            Require(a.DiveError(unit,tracked.Key,out bool warned)==null && warned,"nearby truck did not warn on dive");
            var rejected=dive;
            rejected.Value=pilots.Leader.Key;
            Send(rejected,false);
            rejected.Value=a.Sections(1)[^2].Leader.Key;
            Send(rejected,false);
            a.Rival.Supplies=b.Rival.Supplies=Skirmish.DivePrice-1;
            Send(dive,false);
            Require(unit.Scouting && a.Rival.Supplies==Skirmish.DivePrice-1,"rejected dive consumed drone or supplies");
            a.Rival.Supplies=b.Rival.Supplies=2*Skirmish.DivePrice;
            Send(dive);
            Send(dive,false);
            Advance(10);
            Require(a.DroneSees(pilots,tracked) && !a.DroneSees(pilots,a.Sections(1)[^2].Leader),
                "dive dropped the tracked contact or revealed a second one");
            Require(unit.FlightState==DroneState.Diving && !unit.Scouting && tracked.Injuries==0 &&
                a.Rival.Supplies==Skirmish.DivePrice && a.Shells.Count==0,"dive charged twice, kept surveying or hit early");
            foreach (var game in new[]{a,b}) game.Sections(1)[^1].Leader.Position+=Vector2.right*6;
            for (int i=0;i<200 && unit.FlightState==DroneState.Diving;i++) Advance(1);
            Require(unit.FlightState==DroneState.Refitting && !a.DronePose(unit,1,out _) &&
                tracked.Injuries==7 && tracked.Mobile && a.Shells.Count==1 && a.Shells[0].Source==Role.Drone &&
                a.Shells[0].Burst && !a.Shells[0].Hellfire,"dive missed moved tank, doubled splash or failed to expend drone");
            Advance(Skirmish.DroneRefit-1);
            Require(!a.DronePose(unit,1,out _) && !unit.Scouting,"replacement arrived early");
            Advance(80);
            Require(unit.Scouting && unit.DroneLaunch!=dive.Ticket,"replacement never launched");
            Send(dive,false);
            dive.Ticket=unit.DroneLaunch;
            Send(dive);
            Advance(4);
            var lastSeen=pilots.PatrolCenter;
            foreach (var game in new[]{a,b}) game.Sections(1)[^1].Leader.Position=station+Vector2.right*260;
            Advance(180);
            Require(pilots.DronePoint==lastSeen && tracked.Injuries==7 &&
                unit.FlightState==DroneState.Refitting,"lost contact guided the drone beyond its sight");
            return $"Hellfire disabled {disabled}/{squad.Length} exposed troops, destroyed only the struck tank";
        }

        static void DelayedMuster(Vale vale)
        {
            var rules=new MatchRules(BattleMode.Conquest,supplies:300);
            var host=new Skirmish(vale,rules,17);
            var guest=new Skirmish(vale,rules,17);
            var truck=Profile.Roster[(int)Role.Hauler];
            var f=host.Company;
            var forward=host.Prebuild(Works.ForwardBase);
            Require(forward!=null && guest.Prebuild(Works.ForwardBase)!=null,"missing second muster base");
            int id=f.Sites.IndexOf(forward);
            int staff=2*truck.Personnel, cost=f.UnitCost(truck.Family);
            f.Personnel=guest.Company.Personnel=staff;
            float stock=f.Supplies;
            void Commit(BattleOrder order,string error=null)
            {
                var replay=Transfer(host,guest,order);
                var sent=order.Apply(host);
                var received=replay.Apply(guest);
                Require(sent.Error==error && received.Error==error && host.LanFingerprint()==guest.LanFingerprint(),
                    $"muster {order.Kind} differed / {sent.Error} / {received.Error}");
            }
            void Balance(int count)
            {
                bool Exact(Force side) => side.Queue.Count==count && side.Reserved==count &&
                    side.Supplies==stock-count*cost && side.Personnel==staff-count*truck.Personnel;
                Require(Exact(f) && Exact(guest.Company),$"wrong charges for {count} field trucks");
            }

            // Both clicks precede the host's switch. Only the station click promises a specific FOB.
            Commit(new(Request.Base,value:id));
            Require(guest.Company.Depot==guest.Sites[id] && f.Depot==forward,"forward muster not selected");
            var delayed=Transfer(guest,host,BattleOrder.Recruit(truck,guest.Company.Depot));
            var general=Transfer(guest,host,BattleOrder.Recruit(truck,null));
            Commit(new(Request.Base,value:0));
            uint before=host.LanFingerprint();
            Commit(delayed,BattleOrder.Stale);
            Require(host.LanFingerprint()==before,"stale purchase changed the queue, ticket or resources");
            Balance(0);

            // A newly free truck closes the map offer. Explicit purchases remain valid.
            Require(host.AvailableTruck(host.Groups[2]),"opening field truck unavailable");
            Commit(Transfer(guest,host,BattleOrder.Recruit(truck,guest.Company.Depot,supplyMap:true)),BattleOrder.Stale);
            Balance(0);
            Commit(general);
            Balance(1);
            int first=f.Queue[0].Ticket;
            Commit(new(Request.Base,value:id));
            Commit(Transfer(guest,host,BattleOrder.Recruit(truck,guest.Sites[id])));
            Balance(2);
            Commit(new(Request.Base,value:0));
            Require(f.Queue[0].Source==f.Sites[0] && f.Queue[1].Source==forward && !f.Queue[1].Waiting,
                "retry used the other base's queue");
            Commit(new(Request.Refund){Ticket=f.Queue[1].Ticket});
            Balance(1);
            Require(f.Queue[0].Ticket==first,"refund took the other base's truck");

            Commit(new(Request.Base,value:id));
            Commit(delayed);
            Balance(2);
            var following=Transfer(guest,host,new BattleOrder(Request.Refund){Ticket=guest.Company.Queue[1].Ticket});
            Commit(new(Request.Refund){Ticket=first});
            Balance(1);
            Require(f.Queue[0].Ticket==following.Ticket,"cancelling the first truck took the second");
            Commit(following);
            Commit(following,BattleOrder.Stale);
            Balance(0);

            // The receiving FOB is pinned even if a teammate changes deployment in transit.
            var delivery=Transfer(guest,host,BattleOrder.AddSupplyTruck(guest.Sites[id]));
            Commit(new(Request.Base,value:0));
            Commit(delivery);
            Balance(1);
            Require(f.Depot==f.Sites[0] && f.Queue[0].Source==f.Depot && f.Queue[0].Destination==forward &&
                guest.Company.Queue[0].Destination==guest.Sites[id] && !f.Queue[0].FieldTruck,
                "Supply order lost its destination or promised an unassigned truck");
            Commit(new(Request.Refund){Ticket=f.Queue[0].Ticket});
            Balance(0);
            Commit(new(Request.Base,value:id));

            var post=host.Prebuild(Works.Outpost);
            Require(post!=null && guest.Prebuild(Works.Outpost)!=null,"runner station unavailable");
            int count=f.Count;
            var hire=new BattleOrder(Request.HireRunner){Site=post};
            Commit(hire);
            uint hired=host.LanFingerprint();
            Commit(hire,"Runner already assigned");
            Require(hired==host.LanFingerprint() && f.Count==count && f.Personnel==staff-1 &&
                f.Supplies==stock-Profile.Runner.Cost && post.Courier!=null,"duplicate or mischarged runner order");
            for (int i=0;i<200;i++) { host.Tick(); guest.Tick(); }
            Require(host.LanFingerprint()==guest.LanFingerprint(),"runner movement diverged");
        }

        static void DelayedRefund(Skirmish game)
        {
            game.Company.Personnel=Profile.Roster[(int)Role.Line].Personnel;
            var item=new BattleOrder(Request.Recruit,value:(int)Role.Line);
            Require(item.Apply(game).Ok,"could not queue a team");
            var queue=game.Company.Queue;
            var cancel=new BattleOrder(Request.Refund) {Ticket=queue[0].Ticket};
            var delayed=Transfer(game,game,cancel);
            Require(cancel.Apply(game).Ok && item.Apply(game).Ok,"could not replace an order");
            var replacement=queue[0];
            float stock=game.Company.Supplies;
            Require(!delayed.Apply(game).Ok && queue.Count==1 && queue[0]==replacement &&
                game.Company.Supplies==stock,"late refund took the replacement");
        }

        static void IndependentArmies(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl,supplies:300,teamCount:4,aiMask:2,
                birchFaction:Faction.FreeTowns,flintFaction:Faction.FreeTowns);
            var a=new Skirmish(vale,rules,17) { Viewer=2 };
            var b=new Skirmish(vale,rules,17) { Viewer=-2 };
            var yards=new HashSet<Vector2>();
            foreach (var force in a.Armies)
                Require(yards.Add(force.Yard) && force.Sites[0].Position==force.Yard &&
                    a.Desk(force.Side).KnownBases.Count==3,"independent starting yards and rival reports");
            var unit=a.OwnGroups[0];
            Require(yards.Count==4 && a.CanOrder(unit) && !a.CanOrder(a.Desk(-2).Units[0]) &&
                a.Own.FreeTowns && b.Own.FreeTowns,"mirrored factions shared control");
            try
            {
                Transfer(a,b,new BattleOrder(Request.Hold,unit) { Side=-2 });
                Require(false,"accepted another army's group with the same roster index");
            }
            catch (InvalidDataException) { }
            var hold=new BattleOrder(Request.HoldFire) { Side=2, Teams=new(){unit} };
            var copy=Transfer(a,b,hold);
            Require(hold.Apply(a).Ok && copy.Apply(b).Ok && a.LanFingerprint()==b.LanFingerprint(),
                "Birch order diverged on Flint");
            var peers=new[]{a,b};
            void CheckFlint()
            {
                foreach (var game in peers)
                {
                    var teams=game.Sections(-2);
                    Require(teams[0].OrderedStance==null && !teams[1].SuppressionOrdered,
                        "Flint retained manual stance or suppression after takeover");
                }
            }
            foreach (var game in peers)
            {
                var flint=game.Desk(-2).Units;
                Require(game.SetPosture(flint[0],Stance.Prone) && game.ToggleSuppression(new(){flint[1]})==true,
                    "could not issue separate Flint stance and suppression orders");
                game.Handover(2);
                Require(!game.Sections(2)[unit.Id].HoldFire && game.Posture(flint[0])==Stance.Prone &&
                    game.Sections(-2)[flint[1].Id].SuppressionOrdered,"Birch takeover changed the wrong fire orders");
                game.Handover(-2);
            }
            CheckFlint();
            for (int i=0;i<40;i++)
            {
                if (i==10) { a.Reclaim(-2); b.Reclaim(-2); CheckFlint(); }
                if (i==20) { a.Reclaim(2); b.Reclaim(2); }
                a.Tick();
                b.Tick();
                if (i==0) CheckFlint();
                Require(a.LanFingerprint()==b.LanFingerprint(),"four-army handover diverged");
            }
        }

        static int Versus(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl,supplies:300,versus:true);
            var a=new Skirmish(vale,rules,17) { Viewer=-1 };
            var b=new Skirmish(vale,rules,17);
            var blue=a.Groups[0];
            var red=a.OwnGroups[0];
            var truck=a.OwnGroups[2];
            var home=a.Sites[0];
            var goal=a.Towns[0].Center;
            bool Synced() => a.LanFingerprint()==b.LanFingerprint();
            void Send(BattleOrder order,bool ok=true)
            {
                var copy=Transfer(a,b,order);
                var sent=order.Apply(a);
                var received=copy.Apply(b);
                Require(sent.Ok==ok && sent.Error==received.Error && Synced(),
                    $"side {order.Side} {order.Kind} differed or refused / {sent.Error} / {received.Error}");
            }
            void Reject(BattleOrder order)
            {
                try { Transfer(a,b,order); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException($"LAN accepted invalid side or reference in {order.Kind}");
            }
            Require(Synced() && a.Own==a.Rival && home==a.Rival.Sites[0] && a.Foe==a.Company &&
                a.OwnDesk==a.ResidentDesk && red==a.ResidentDesk.Units[0] && a.CanOrder(red) && !a.CanOrder(blue),
                "opposite views did not share one simulation");
            Reject(new(Request.Hold,blue) { Side=-1 });
            Reject(new(Request.Hold,red));
            Reject(new(Request.Hold,blue) { Side=2 });
            Reject(new(Request.Deliver) { Side=-1, Site=a.Company.Sites[0] });
            Reject(new(Request.Assign,truck) { Side=-1, Target=red, Source=a.Company.Sites[0] });
            Reject(new(Request.Assign,truck) { Side=-1, Target=blue, Source=home });
            Reject(new(Request.Suppress) { Side=-1, Teams=new(){red,blue} });
            Reject(new(Request.Base,value:a.Rival.Sites.Count) { Side=-1 });
            Reject(new(Request.Move,red) { Side=-1, Heading=new Vector2(0,float.NaN) });
            Require(!new BattleOrder(Request.Hold,blue) { Side=-1 }.Apply(a).Ok && Synced(),
                "local cross-side order was applied");

            var plot=a.FindSite(a.Rival,Works.Outpost,truck.Position,180,16);
            Require(plot.HasValue,"missing outpost plot");
            var build=new BattleOrder(Request.Commission,value:(int)Works.Outpost)
                { Side=-1, Point=plot.Value, Yaw=180 };
            Send(build);
            int job=a.Rival.Works[0].Ticket;
            var watch=new BattleOrder(Request.Watch,flag:true) { Side=-1, Ticket=job, Watch=PostRoster.Infantry };
            var cancel=new BattleOrder(Request.CancelWork) { Side=-1, Ticket=job };
            Send(watch);
            var clear=new BattleOrder(Request.Watch) { Side=-1, Ticket=job, Watch=a.Rival.Works[0].Watch };
            Send(new(Request.Watch,flag:true) { Side=-1, Ticket=job, Watch=PostRoster.Empty.With(Role.Medic,true) });
            Send(watch);
            // Each request fits with infantry alone. Together they need 14 seats.
            var guards=new BattleOrder(Request.Watch,flag:true) { Side=-1, Ticket=job, Watch=PostRoster.Empty.With(Role.Guard,true) };
            Send(guards,false);
            var both=a.Rival.Works[0].Watch;
            Require(both.Slots==2 && both.Has(Role.Line) && both.Has(Role.Medic),"one outpost edit erased another");
            Send(clear);
            var remaining=a.Rival.Works[0].Watch;
            Require(remaining.Slots==1 && remaining.Has(Role.Medic),"late clear removed a teammate's new request");
            Send(guards);
            Send(cancel);
            Send(build);
            Send(watch,false);
            Send(cancel,false);
            Require(a.Company.Works.Count==0 && a.Rival.Works.Count==1 && a.Rival.Works[0].Watch.Slots==0,
                "late construction order changed the replacement or the other force");
            Send(new(Request.CancelWork) { Side=-1, Ticket=a.Rival.Works[0].Ticket });

            foreach (var game in new[]{a,b}) game.StageCheck(-1,Role.Line,game.Structures[0].Door);
            Send(new(Request.Fortify) { Side=-1, House=a.Structures[0] });
            Require(a.Rival.Works[0].Building==a.Structures[0] && red.Issued==0,"fortification redirected a squad");
            Send(new(Request.CancelWork) { Side=-1, Ticket=a.Rival.Works[0].Ticket });

            Send(new(Request.Move,blue) { Side=0, Point=goal });
            Require(blue.Issued>0 && red.Issued==0,"solo default moved both squads");
            Send(new(Request.Move,red) { Side=-1, Point=goal });
            Send(new(Request.Posture,red,(int)Stance.Crouch) { Side=-1 });
            Send(new(Request.Suppress) { Side=-1, Teams=new(){red} });
            Send(new(Request.Rally) { Side=-1, Point=goal });
            var dispatch=new BattleOrder(Request.Assign,truck) { Side=-1, Target=red, Source=home };
            Send(dispatch);
            Require(red.Issued>0 && a.Posture(red)==Stance.Crouch && a.Posture(blue)==null &&
                a.Rival.HasRally && !a.Company.HasRally &&
                truck.Supply?.Target==red && a.Groups[truck.Id].Supply==null,"red orders crossed sides");

            var line=truck.Supply;
            var prior=(line.Stage,line.WaitSite,line.WaitGroup,line.Wait);
            line.Set(SupplyStage.Waiting,group:red,wait:SupplyWait.Rendezvous);
            uint waiting=a.LanFingerprint();
            line.Set(SupplyStage.Waiting,group:red,wait:SupplyWait.Stocked);
            Require(a.LanFingerprint()!=waiting,"same recipient masked a different supply wait");
            line.Set(prior.Stage,prior.WaitSite,prior.WaitGroup,prior.Wait);
            Require(Synced(),"restoring the dispatch wait did not restore agreement");

            // Even the same truck and destination can be a new assignment on a paused tick.
            var detach=new BattleOrder(Request.Detach,truck) { Side=-1 };
            var reroute=new BattleOrder(Request.Deliver,truck) { Side=-1, Target=a.OwnGroups[1] };
            Send(detach);
            Require(a.AvailableTruck(truck,selected:true),"detached truck still busy before the paused reassignment");
            Send(dispatch,false);
            Send(new(Request.Assign,truck) { Side=-1, Target=red, Source=home });
            var replacement=truck.Supply;
            Send(detach,false);
            Send(reroute,false);
            Require(replacement!=line && truck.Supply==replacement && replacement?.Target==red,
                "late route control changed the replacement delivery");

            foreach (var game in new[]{a,b}) game.Company.Personnel=game.Rival.Personnel=20;
            Send(new(Request.Recruit,value:(int)Role.Line));
            var recruit=new BattleOrder(Request.Recruit,value:(int)Role.Line) { Side=-1 };
            Send(recruit);
            int ticket=a.Company.Queue[0].Ticket;
            var refund=new BattleOrder(Request.Refund) { Side=-1, Ticket=a.Rival.Queue[0].Ticket };
            Send(refund);
            Send(recruit);
            Send(refund,false);
            Require(a.Company.Queue[0].Ticket==ticket && a.Rival.Queue[0].Ticket!=refund.Ticket,
                "red refund took a replacement or the matching blue ticket");

            // Put one blue team within sight of Thorn. Switch desks at the
            // same tick to catch reuse of the other side's cached samples.
            foreach (var game in new[]{a,b})
                game.StageCheck(1,Role.Line,game.ResidentDesk.Units[0].Position+Vector2.up*3);
            var visible=new List<VisibleEnemy>();
            var smoke=new SmokeCloud(home.Position.World(1),0,-1,0);
            // A replacement reuses a slot, while the previous key can still be visible.
            var sideByKey=new Dictionary<int,int>();
            void Look(int side)
            {
                a.Viewer=side;
                a.VisibleEnemies(.5f,visible);
                if (a.Ticks==0) Require(visible.Count>0,"nearby opposing team missing");
                foreach (var person in a.People) sideByKey[person.Key]=person.Team.Side;
                foreach (var contact in visible)
                    Require(sideByKey.TryGetValue(contact.Key,out int owner) && owner==-side,
                        $"unknown or friendly contact {contact.Key} shown as an enemy");
                a.FriendlyMotion(a.OwnGroups[0],0,.5f);
                a.VisibleSmoke(smoke);
                a.ReportedTaken(0);
            }
            Look(1);
            Look(-1);
            void Advance(int count)
            {
                for (int i=0;i<count;i++)
                {
                    Look(i%3==0 ? 1 : -1);
                    a.Tick();
                    b.Tick();
                    if (i%20==19 && !Synced())
                        throw new InvalidOperationException($"LAN Versus diverged at tick {a.Ticks}");
                }
            }
            uint initial=a.Resident.DecisionState;
            Advance(300);
            Require(a.LastCommandTick==0 && a.Resident.DecisionState==initial && a.Resident.Orders.Count==0,
                "resident gave orders during human control");
            a.Handover(-1);
            Require(!Synced(),"missed resident handover");
            b.Handover(-1);
            int purchases=a.Rival.LastTicket;
            Advance(200);
            Require(a.LastCommandTick>300 && a.Rival.LastTicket>purchases,"resident did not take over");
            int last=a.LastCommandTick;
            uint decisions=a.Resident.DecisionState;
            a.Reclaim(-1);
            Require(!Synced(),"missed rejoining player");
            b.Reclaim(-1);
            a.Handover(1);
            Require(!Synced(),"missed company handover");
            b.Handover(1);
            Advance(200);
            a.Reclaim(1);
            b.Reclaim(1);
            Require(Synced() && a.LastCommandTick==last && a.Resident.DecisionState==decisions,
                "resident kept issuing orders after rejoin");
            return a.Ticks;
        }

        static void AidRetries(Skirmish game)
        {
            var team=game.StageCheck(1,Role.Medic,game.Company.Yard);
            var helper=team.Leader;
            var patient=team.People[1];
            team.LastOrder=1;
            helper.Accept(game.Map,helper.Position,team.LastOrder);
            patient.Health=Condition.Unable;
            patient.Position=helper.Position+Vector2.right*4;
            uint lan=game.LanFingerprint();
            ulong replay=game.StateHash();
            // Holding the post refuses a distant pickup without changing either person's duty.
            helper.Assist(game.Map,patient,tick:game.Ticks-160);
            Require(game.LanFingerprint()==lan && game.StateHash()==replay,"expired aid retry changed agreement");
            helper.Assist(game.Map,patient,tick:game.Ticks);
            Require(patient.Helper==null && game.LanFingerprint()!=lan && game.StateHash()!=replay,
                "missed a pending retry with both people still in place");
        }

        static void OutpostReports()
        {
            var a=new CommandPost();
            var b=new CommandPost();
            uint Digest(CommandPost desk)
            {
                var hash=Skirmish.LanHash.Start;
                hash.Reports(desk);
                return hash.Value;
            }
            var at=new Vector2(30,70);
            a.SiteReport(2,Works.Outpost,at,true,12);
            b.SiteReport(2,Works.Outpost,at,true,10);
            Require(Digest(a)!=Digest(b),"outpost report age missing");
            a.SiteReport(2,Works.Outpost,at,false,20);
            b.SiteReport(2,Works.Outpost,at,true,20);
            Require(Digest(a)!=Digest(b),"outpost capture missing");
            a.SiteReport(2,Works.Outpost,at,true,25);
            b.SiteReport(2,Works.Outpost,at,true,25);
            Require(!b.SiteReport(2,Works.Outpost,at,false,21) && Digest(a)==Digest(b),
                "a late capture changed the recaptured outpost");
        }

        internal static string Run(Vale vale)
        {
            OutpostReports();
            // A runner looks like infantry and the command bus shares the truck role.
            static uint Contact(Profile unit)
            {
                var hash=Skirmish.LanHash.Start;
                hash.Contact(new Sighting(7,11,"Observer",Vector2.zero,Vector2.up,unit));
                return hash.Value;
            }
            Require(Contact(Profile.Runner)!=Contact(Profile.Roster[(int)Role.Line]) &&
                Contact(Profile.FieldBus)!=Contact(Profile.Roster[(int)Role.Hauler]),
                "contact lost the difference between units with a shared role");

            var rules=new MatchRules(BattleMode.TownControl);
            var a=new Skirmish(vale,rules,17);
            var b=new Skirmish(vale,rules,17);
            bool Synced() => a.LanFingerprint()==b.LanFingerprint();
            Require(Synced(),"different initial states");
            var enemy=b.Sections(-1)[0].Leader;
            enemy.Fatigue+=.00001f;
            Require(Synced(),"rounding noise counted as a change");
            enemy.Fatigue=a.Sections(-1)[0].Leader.Fatigue;
            --enemy.Ammo;
            Require(!Synced(),"missed a rival ammunition change");
            ++enemy.Ammo;
            Require(Synced(),"restoring ammunition did not restore agreement");

            var counterpart=a.Sections(-1)[0].Leader;
            enemy.Strain=.8f;
            enemy.Strain=counterpart.Strain=.65f;
            Require(!Synced() && a.StateHash()!=b.StateHash(),"equal strain hid different pin states");
            enemy.Strain=counterpart.Strain=0;
            Require(Synced() && a.StateHash()==b.StateHash(),"recovery left a stale pin");

            var guard=a.Groups[0];
            guard.PinnedDown=true;
            Require(!Synced() && a.StateHash()!=b.StateHash(),"missed a pin on the command net");
            guard.PinnedDown=false;
            guard.UnderFire=true;
            Require(!Synced() && a.StateHash()!=b.StateHash(),"missed a change in supply approach safety");
            guard.UnderFire=false;

            Require(Synced(),"a cleared warning still affected the command net");

            // Only the report differs. The field positions and live squad still match.
            var section=a.Sections(1)[guard.Id];
            var reports=guard.People;
            var leader=section.Leader;
            var stance=leader.Stance;
            leader.Stance=stance==Stance.Prone ? Stance.Stand : Stance.Prone;
            guard.People=new RollCall(section,a.Ticks).People;
            leader.Stance=stance;
            Require(!Synced() && a.StateHash()!=b.StateHash(),"missed a different reported firing height");
            --leader.Ammo;
            guard.People=new RollCall(section,a.Ticks).People;
            ++leader.Ammo;
            Require(guard.ReportedAmmo.stock!=b.Groups[guard.Id].ReportedAmmo.stock &&
                !Synced() && a.StateHash()!=b.StateHash(),"missed different reported supplies");
            guard.People=reports;
            Require(Synced() && a.StateHash()==b.StateHash(),"restoring the roll call did not restore agreement");

            // The same rounded integrity can describe two different damage stages.
            var house=a.Structures[0];
            var peer=b.Structures[0];
            var original=house.BreakOrigin;
            house.Integrity=.7499f;
            peer.Integrity=.75f;
            Require(!Synced(),"rounded away a change of damage stage");
            house.Integrity=peer.Integrity=.6f;
            house.BreakOrigin=house.Doorway+Vector2.right*1.999f;
            peer.BreakOrigin=peer.Doorway+Vector2.right*2.001f;
            Require(!house.DoorRemains && peer.DoorRemains && !Synced() && a.StateHash()!=b.StateHash(),
                "peers disagreed on whether a door blocks shots");
            house.Integrity=peer.Integrity=1;
            house.BreakOrigin=peer.BreakOrigin=original;
            Require(Synced() && a.StateHash()==b.StateHash(),"restoring reports and masonry did not restore agreement");

            // Repaired windows look identical but admit different radio reports.
            house.Integrity=peer.Integrity=.2f;
            Commander.TownDamage(house,8,null,null);
            Commander.TownDamage(peer,9,null,null);
            house.Integrity=peer.Integrity=1;
            Require(!Synced() && a.StateHash()!=b.StateHash(),"missed a different window loss before repair");
            house.Integrity=.2f;
            Commander.TownDamage(house,9,null,null);
            house.Integrity=1;
            Require(Synced() && a.StateHash()==b.StateHash(),"matching window histories diverged");

            var goal=a.Towns[0].Center;
            var squad=a.Groups[0];
            var move=new BattleOrder(Request.Move,squad){ Point=goal, Heading=Vector2.left };
            Require(move.Apply(a).Ok && !Synced(),"missed an order still on the radio");
            var copy=Transfer(a,b,move);
            Require(copy.Unit==b.Groups[squad.Id] && copy.Apply(b).Ok && Synced(),"wire order did not restore agreement");
            int issued=squad.Issued;
            Require(move.Apply(a).Ok && squad.Issued==issued && Synced(),
                "repeating a pending move changed radio delivery or peer state");
            try
            {
                Transfer(a,b,new BattleOrder(Request.Move,squad){Point=new Vector2(float.NaN,1)});
                throw new InvalidOperationException("LAN accepted a non-finite destination");
            }
            catch (InvalidDataException) { }
            try
            {
                Transfer(a,b,new BattleOrder(Request.Recruit,value:Profile.Roster.Length));
                throw new InvalidOperationException("LAN accepted a vehicle order outside the roster");
            }
            catch (InvalidDataException) { }

            var start=vale.home+new Vector2(12,14);
            var dig=new BattleOrder(Request.Commission,value:(int)Works.Trench)
            {
                Point=start, Shape=TrenchShape.Drawn, Path=new(){start,start+Vector2.right*3.25f,start+new Vector2(3.25f,5)}
            };
            var wire=Transfer(a,b,dig);
            Require(dig.Apply(a).Ok && wire.Apply(b).Ok && Synced(),"construction order changed in transit");
            var cut=a.Company.Works[0];
            cut.ResumeAt++;
            Require(!Synced(),"missed a construction interruption");
            cut.ResumeAt--;
            Require(Synced() && cut.Path.Count==3,"trench corner changed in transit");
            var bend=cut.Path[1];
            cut.Path[1]=bend+Vector2.right*.001f;
            Require(a.LanFingerprint()!=b.LanFingerprint(),"rounded away a change to the ordered stroke");
            cut.Path[1]=bend;
            foreach (var game in new[]{a,b}) game.StageCheck(-1,Role.Line,goal+Vector2.right*8);
            // Only one peer draws routes, checks placement and samples visibility.
            var visible=new List<VisibleEnemy>();
            var selected=new List<Group> { squad };
            var preview=new List<Vector2>();
            for (int i=0;i<900;i++)
            {
                a.UpdateCourse(squad);
                a.VisibleEnemies(.25f,visible);
                a.FriendlyMotion(squad,0,.75f);
                if (i%7==0)
                {
                    a.PlanOccupation(selected,start,preview);
                    a.PreviewAccess(Works.Outpost,start+Vector2.up*14,0,preview,out _,out _);
                    a.DropPoint(a.Sites[0],out _);
                }
                a.Tick();
                b.Tick();
                if (i%20==19 && !Synced())
                    throw new InvalidOperationException($"LAN peers diverged at tick {a.Ticks}");
            }
            Require(a.Inbound.Deliveries>0 && a.Map.Cuts.Count>0,"scenario missed deliveries or construction");
            var tank=a.StageCheck(1,Role.Tank,vale.home+Vector2.right*50).Leader;
            b.StageCheck(1,Role.Tank,vale.home+Vector2.right*50);
            Require(Synced(),"different starting loads");
            --tank.BlastAmmo;
            Require(!Synced(),"missed a different mix with the same total");
            ++tank.BlastAmmo;
            Require(Synced() && a.StateHash()==b.StateHash(),"restoring the load did not restore agreement");
            // Same unit, deadline and destination, different requested facings.
            int id=tank.Team.Id;
            Require(a.Move(a.Groups[id],goal,arrival:Vector2.left) && b.Move(b.Groups[id],goal,arrival:Vector2.right),
                "could not queue moves with different arrival headings");
            Require(!Synced() && a.StateHash()!=b.StateHash(),"missed different headings before radio delivery");
            AidRetries(a);
            uint expected=a.LanFingerprint();
            const int samples=32;
            using var counter=new AllocationCheck();
            counter.Start();
            for (int i=0;i<samples;i++) Require(a.LanFingerprint()==expected,"sampling changed the world");
            long allocations=counter.Stop();
            string sampling=$"{allocations} GC.Alloc events across {samples} samples";
            Debug.Log($"LAN fingerprint: {sampling}");
            ForcedTarget();
            IndependentArmies(vale);
            BreakContact();
            Minefields();
            Transport();
            string air=AirSupport();
            DelayedMuster(vale);
            DelayedRefund(new Skirmish(vale,new MatchRules(BattleMode.Conquest,supplies:300)));
            Require(!rules.Versus && a.Viewer==1 && a.LastCommandTick>0,"solo commander stood down");
            return $"{a.Ticks} solo and {Versus(vale)} Versus ticks with independent views, {sampling}, {air}";
        }
    }
}
