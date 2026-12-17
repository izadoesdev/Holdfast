using System;
using System.Collections.Generic;
using System.IO;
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
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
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
            Require(squad.ForcedTarget==null,"new order retained an old vehicle priority");
        }

        static void Transport()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            var a=new Skirmish(flat,rules,17);
            var b=new Skirmish(flat,rules,17) { Viewer=-1 };
            var park=new Vector2(25.5f,157.5f);
            foreach (var game in new[]{a,b})
            {
                game.StageCheck(1,Role.Hauler,park);
                game.StageCheck(1,Role.Line,park-Vector2.up*18);
                game.StageCheck(1,Role.Line,park+Vector2.up*18);
                game.StageCheck(1,Role.Engineer,park+Vector2.left*15);
            }
            var teams=a.Sections(1);
            int id=teams.Count-4;
            var truck=a.Groups[id];
            var first=a.Groups[id+1];
            var second=a.Groups[id+2];
            var driver=teams[id].Leader;
            bool Synced() => a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash();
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
        }

        static void AirSupport()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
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
            void Advance(int ticks)
            {
                for (int i=0;i<ticks;i++)
                {
                    // Sample only one view. A replay never opens a camera.
                    a.AirContacts(.5f,visible);
                    a.AirWrecks(visible);
                    a.Tick();
                    b.Tick();
                }
                Require(Synced(),"air replay diverged");
            }
            void Research(Skirmish game, Force f)
            {
                if (!f.HasLab) Require(game.Prebuild(f,Works.Research)!=null,"missing Recon lab");
                var plan=f.StudyPlan(Tech.Reaper);
                while (f.ResearchPoints<plan.Cost) f.CreditLoss(Role.Line);
                var study=new BattleOrder(Request.Study,value:(int)Tech.Reaper){Side=f.Side};
                Require(Transfer(game,game,study).Apply(game).Ok,"cannot queue Reaper Drone");
                for (int i=1;i<plan.Work*Production.TicksPerSecond;i++) f.AdvanceResearch();
                Require(f.CanRecruit(Role.Drone) && f.Learned(Tech.Sweep) && !f.Learned(Tech.Reaper) &&
                    game.CallAir(f,0,station)!=null && !f.Air.Active,"scout research unlocked paid flights early");
                f.AdvanceResearch();
                Require(f.Learned(Tech.Reaper),"completed Recon path did not unlock flights");
            }
            void Dispatch(Skirmish game,Vector2 point)
            {
                Research(game,game.Own);
                Require(new BattleOrder(Request.CallAir){Point=point}.Apply(game).Ok,"fresh call refused");
                for (int i=0;i<Sortie.Travel;i++) game.Tick();
            }
            var call=new BattleOrder(Request.CallAir) { Side=-1, Point=station };
            var district=new Skirmish(flat,rules.With(alderFaction:Faction.FreeTowns),17) { Viewer=-1 };
            foreach (var order in new[]{new BattleOrder(Request.Study,value:(int)Tech.Reaper),
                new BattleOrder(Request.Study,value:(int)Tech.Tanks),
                new BattleOrder(Request.Recruit,value:(int)Role.Specialist),
                new BattleOrder(Request.Recruit,value:(int)Role.IFV),
                new BattleOrder(Request.Mission,district.Groups[0]),
                new BattleOrder(Request.Watch,flag:true){Watch=PostRoster.Empty.With(Role.Mortar,true)},
                new BattleOrder(Request.PostTeam,value:(int)Role.Sniper,flag:true){Site=district.Company.Sites[0]},
                new BattleOrder(Request.CallAir){Point=station}})
            {
                Require(!order.Apply(district).Ok,"District accepted a restricted order");
                try { Transfer(district,district,order); Require(false,"District packet accepted for "+order.Kind); }
                catch (InvalidDataException) { }
            }
            Require(Transfer(district,district,new BattleOrder(Request.Study,value:(int)Tech.Reaper){Side=-1})
                .Apply(district).Ok,"Union opponent lost its Recon path");
            Require(Transfer(district,district,new BattleOrder(Request.Study,value:(int)Tech.Sweep)).Apply(district).Ok &&
                district.Company.NextProject?.Id==Tech.Drones,"District lost its survey path on the wire");
            foreach (var game in new[]{a,b}) game.Rival.Supplies=Sortie.Price*3;
            Send(call,false);
            Require(!a.Own.Air.Active && a.Own.Supplies==Sortie.Price*3,"funded opening call was accepted");
            foreach (var game in new[]{a,b})
            {
                Research(game,game.Rival);
                game.Rival.Supplies=rules.Supplies;
            }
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
            Send(strike);
            Advance(Sortie.Delay-1);
            Require(a.Shells.Count==0 && a.Own.Air.Strike==AirStrike.Inbound,"strike landed early");
            Advance(1);
            var victim=a.Sections(1)[^1].People[0];
            Require(a.Shells.Count==1 && a.Shells[0].Burst && b.Shells.Count==1 && b.Shells[0].Burst &&
                a.Shells[0].Explosion==a.Ticks && a.Own.Air.Strike==AirStrike.Complete && victim.Injuries>0,
                "missing impact, damage or second peer's burst");
            Send(strike,false);
            Advance(a.Own.Air.Remaining(a.Ticks)-1);
            Require(a.Own.Air.Active,"drone departed early");
            Advance(1);
            Require(!a.Own.Air.Active && !b.Rival.Air.Active && a.Own.Air.UntilReady(a.Ticks)==Sortie.Refit,
                "expiry failed to start refit");

            var edge=new Skirmish(flat,rules.With(supplies:Sortie.Price));
            var home=edge.Foe.Yard;
            var direction=(station-home).normalized;
            float radius=Skirmish.YardProtection(edge.Foe.Sites[0]);
            Dispatch(edge,home+direction*(radius+15));
            var guard=edge.StageCheck(-1,Role.Hauler,home+direction*(radius-5)).Leader;
            var border=new BattleOrder(Request.Strike,value:guard.Key){Ticket=edge.Own.Air.Ticket};
            Require(edge.HasAirContact(guard.Key) && border.Apply(edge).Error==Skirmish.YardNotice,
                "panning past the station reached a protected unit");
            guard.Position=home+direction*(radius+5);
            Require(border.Apply(edge).Ok,"unit outside the protected area refused");
            guard.Position=home+direction*(radius-5);
            edge.Tick();
            Require(edge.Own.Air.Strike==AirStrike.Protected && edge.Shells.Count==0,"base protection lost on entry");

            var abort=new Skirmish(flat,rules.With(supplies:Sortie.Price));
            Research(abort,abort.Own);
            Require(new BattleOrder(Request.CallAir){Point=station}.Apply(abort).Ok &&
                new BattleOrder(Request.RecallAir){Ticket=abort.Own.Air.Ticket}.Apply(abort).Ok &&
                abort.Own.Supplies==0 && !abort.Own.Air.Active && abort.Own.Air.UntilReady(abort.Ticks)==Sortie.Refit,
                "recalling a flight in transit refunded or skipped refit");

            void Interrupted(bool friend,bool death)
            {
                var game=new Skirmish(flat,rules.With(supplies:Sortie.Price));
                Dispatch(game,station);
                var enemy=game.StageCheck(-1,Role.Line,station+Vector2.up*80).Leader;
                var f=game.Own;
                var order=new BattleOrder(Request.Strike,value:enemy.Key){Ticket=f.Air.Ticket};
                var at=enemy.Position;
                enemy.Position=station+Vector2.up*(VehicleLibrary.DroneRadius+1);
                game.Headquarters.Receive(new Sighting(enemy.Key,0,"Old report",at,Vector2.left,Role.Line),0);
                game.AirContacts(1,visible);
                Require(!visible.Exists(p=>p.Key==enemy.Key) && !order.Apply(game).Ok,"old report gave live sight");
                enemy.Position=at;
                Require(order.Apply(game).Ok,"returning contact still rejected");
                if (friend) game.StageCheck(1,Role.Line,at+Vector2.right*24);
                else if (death) enemy.Health=Condition.Dead;
                else game.Map.BlockSite(at-Vector2.up*8,3);
                game.Tick();
                game.AirContacts(1,visible);
                Require(friend || !visible.Exists(p=>p.Key==enemy.Key),"lost contact still drawn");
                Require(f.Air.Strike==(friend ? AirStrike.Blocked : AirStrike.Lost),"strike survived interruption");
                for (int i=0;i<Sortie.Delay;i++) game.Tick();
                Require(game.Shells.Count==0 && !order.Apply(game).Ok,"interrupted strike repeated");
            }
            Interrupted(false,false);
            Interrupted(false,true);
            Interrupted(true,false);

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
            wreck.Position=station+Vector2.left*(VehicleLibrary.DroneRadius+1);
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
            Require(haze.VisibleSmoke(haze.Map.Smoke[0],air:true) && !haze.HasAirContact(far.Key) &&
                !obscured.Apply(haze).Ok,"smoke did not obscure the contact");
            for (int i=0;i<Sortie.Duration-Sortie.Delay;i++) haze.Tick();
            Require(haze.HasAirContact(far.Key) && !obscured.Apply(haze).Ok && haze.Own.Air.Strike==AirStrike.Ready,
                "cleared view lost contact or accepted a strike too late");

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
            Require(timed.HasAirContact(close.Key) && !nearby.Apply(timed).Ok &&
                timed.Own.Air.Strike==AirStrike.Ready,"friendly proximity spent the strike");
            for (int i=timed.Ticks;i<timed.Rules.Deadline;i++) timed.Tick();
            Require(timed.Winner!=0 && !timed.Own.Air.Active && !nearby.Apply(timed).Ok,"flight survived the result");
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

        static void DelayedStudyCancel(Vale vale)
        {
            var a=new Skirmish(vale);
            var b=new Skirmish(vale);
            var f=a.Company;
            foreach (var game in new[]{a,b})
            {
                game.Company.CreditLoss(Role.Line);
                game.Company.Personnel=Profile.Roster[(int)Role.Line].Personnel;
                Require(game.Prebuild(Works.Research)!=null && game.Research(Tech.Guards)==null,"could not start study");
            }
            BattleOrder Cancel() => new(Request.CancelStudy,value:(int)f.ActiveStudy.Id){Ticket=f.StudyTicket};
            void Send(BattleOrder order,string error=null)
            {
                var copy=Transfer(a,b,order);
                Require(order.Apply(a).Error==error && copy.Apply(b).Error==error && a.LanFingerprint()==b.LanFingerprint(),
                    $"unexpected result or peer mismatch for {order.Kind} ticket {order.Ticket}");
            }

            // Direct, automatic and queued starts of the same study, all on one tick.
            var direct=Cancel();
            Send(direct);
            Send(direct,BattleOrder.Stale);
            Require(f.ActiveStudy==null && f.ResearchPoints==1,"study did not refund exactly once");
            Send(new(Request.Auto,flag:true));
            var automatic=Cancel();
            Require(automatic.Value==direct.Value,"auto chose a different study");
            Send(direct,BattleOrder.Stale);
            Send(automatic);
            Send(new(Request.Study,value:(int)Tech.Muster));
            Send(new(Request.Study,value:(int)Tech.Signals));
            Send(new(Request.Auto,flag:true));
            var queued=Cancel();
            // A later purchase advances LastTicket without invalidating this study.
            Send(new(Request.Recruit,value:(int)Role.Line));
            uint before=a.LanFingerprint();
            Send(automatic,BattleOrder.Stale);
            Send(new(Request.CancelStudy,value:(int)Tech.Signals){Ticket=queued.Ticket},BattleOrder.Stale);
            Require(a.LanFingerprint()==before && f.ActiveStudy?.Id==Tech.Guards && f.ResearchPoints==0 &&
                f.PlannedStudies.Count==2 && f.PlannedStudies[0].Id==Tech.Muster && f.PlannedStudies[1].Id==Tech.Signals &&
                !f.StudyQueuePaused && f.AutoResearch,"stale cancellation changed the restarted study or queue");
            Send(queued);
            Require(f.ResearchPoints==1 && f.StudyQueuePaused && !f.AutoResearch &&
                f.PlannedStudies.Count==1 && f.NextProject.Id==Tech.Signals,"fresh cancel lost the unrelated plan");
        }

        static int Versus(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl,supplies:300,versus:true);
            var a=new Skirmish(vale,rules,17) { Viewer=-1 };
            var b=new Skirmish(vale,rules,17);
            var blue=a.Groups[2];
            var red=a.OwnGroups[2];
            var truck=a.OwnGroups[3];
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
                a.OwnDesk==a.ResidentDesk && red==a.ResidentDesk.Units[2] && a.CanOrder(red) && !a.CanOrder(blue),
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

            var engineer=a.OwnGroups[0];
            // Leave the truck parked. Clearing the site would require a radio stop on detach.
            var plot=a.FindSite(a.Rival,Works.Outpost,truck.Position,180,16);
            Require(plot.HasValue,"missing outpost plot");
            var build=new BattleOrder(Request.Commission,value:(int)Works.Outpost)
                { Side=-1, Point=plot.Value, Yaw=180, Teams=new(){engineer} };
            Send(build);
            int job=a.Rival.Works[0].Ticket;
            var watch=new BattleOrder(Request.Watch,flag:true) { Side=-1, Ticket=job, Watch=PostRoster.Infantry };
            var help=new BattleOrder(Request.Help) { Side=-1, Ticket=job, Teams=new(){engineer} };
            var cancel=new BattleOrder(Request.CancelWork) { Side=-1, Ticket=job };
            Send(watch);
            var clear=new BattleOrder(Request.Watch) { Side=-1, Ticket=job, Watch=a.Rival.Works[0].Watch };
            Send(new(Request.Watch,flag:true) { Side=-1, Ticket=job, Watch=PostRoster.Empty.With(Role.Medic,true) });
            Send(watch);
            // Each request fits with infantry alone. Together they need 13 seats.
            var engineers=new BattleOrder(Request.Watch,flag:true) { Side=-1, Ticket=job, Watch=PostRoster.Empty.With(Role.Engineer,true) };
            Send(engineers,false);
            var both=a.Rival.Works[0].Watch;
            Require(both.Slots==2 && both.Has(Role.Line) && both.Has(Role.Medic),"one outpost edit erased another");
            Send(clear);
            var remaining=a.Rival.Works[0].Watch;
            Require(remaining.Slots==1 && remaining.Has(Role.Medic),"late clear removed a teammate's new request");
            Send(engineers);
            Send(help);
            Send(cancel);
            Send(build);
            Send(watch,false);
            Send(help,false);
            Send(cancel,false);
            Require(a.Company.Works.Count==0 && a.Rival.Works.Count==1 && a.Rival.Works[0].Watch.Slots==0,
                "late construction order changed the replacement or the other force");
            Send(new(Request.CancelWork) { Side=-1, Ticket=a.Rival.Works[0].Ticket });

            Send(new(Request.Move,blue) { Side=0, Point=goal });
            Require(blue.Issued>0 && red.Issued==0,"solo default moved both squads");
            Send(new(Request.Move,red) { Side=-1, Point=goal });
            Send(new(Request.Posture,red,(int)Stance.Crouch) { Side=-1 });
            Send(new(Request.Suppress) { Side=-1, Teams=new(){red} });
            Send(new(Request.Rally) { Side=-1, Point=goal });
            Send(new(Request.Study,value:(int)Tech.Tanks) { Side=-1 });
            Send(new(Request.Study,value:(int)Tech.Guards) { Side=-1 });
            var first=new BattleOrder(Request.PrioritizeStudy,value:(int)Tech.Guards) { Side=-1 };
            Send(first);
            Require(a.Rival.NextProject?.Id==Tech.Guards && a.Company.NextProject==null,"research priority crossed sides");
            Send(first,false);
            Reject(new(Request.PrioritizeStudy,value:-1) { Side=-1 });
            Send(new(Request.RemoveStudy,value:(int)Tech.Guards) { Side=-1 });
            Send(first,false);
            Send(new(Request.Auto,flag:true) { Side=-1 });
            var dispatch=new BattleOrder(Request.Assign,truck) { Side=-1, Target=red, Source=home };
            Send(dispatch);
            Require(red.Issued>0 && a.Posture(red)==Stance.Crouch && a.Posture(blue)==null &&
                a.Rival.HasRally && !a.Company.HasRally && a.Rival.AutoResearch && !a.Company.AutoResearch &&
                a.Rival.ResearchGoals.Count==1 && a.Company.ResearchGoals.Count==0 &&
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
            var reroute=new BattleOrder(Request.Deliver,truck) { Side=-1, Target=engineer };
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
            var squad=a.Groups[2];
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
            Require(a.PlanResearch(Tech.Tanks)==null && !Synced(),"missed a research plan");
            Require(b.PlanResearch(Tech.Tanks)==null && Synced(),"matching research did not restore agreement");

            var start=vale.home+new Vector2(9,-2);
            var dig=new BattleOrder(Request.Commission,value:(int)Works.Trench)
            {
                Point=start, Path=new(){start,start+Vector2.right*7}, Teams=new(){a.Groups[1]}
            };
            var wire=Transfer(a,b,dig);
            Require(dig.Apply(a).Ok && wire.Apply(b).Ok && Synced(),"construction order changed in transit");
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
            using var counter=new AllocationCheck();
            counter.Start();
            for (int i=0;i<32;i++) Require(a.LanFingerprint()==expected,"sampling changed the world");
            long allocations=counter.Stop();
            Require(allocations==0,$"{allocations} GC.Alloc events across 32 samples");
            ForcedTarget();
            Transport();
            AirSupport();
            DelayedMuster(vale);
            DelayedRefund(new Skirmish(vale,new MatchRules(BattleMode.Conquest,supplies:300)));
            DelayedStudyCancel(vale);
            Require(!rules.Versus && a.Viewer==1 && a.LastCommandTick>0,"solo commander stood down");
            return $"{a.Ticks} solo and {Versus(vale)} Versus ticks with independent views, {allocations} GC.Alloc events across 32 samples";
        }
    }
}
