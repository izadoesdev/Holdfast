using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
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
            var wire=new Wire();
            BattleOrder.Pass(wire,from,order);
            return BattleOrder.Pass(wire.Read(wire.Bytes.ToArray()),to);
        }

        static void TakeDownOrders()
        {
            var rules=new MatchRules(BattleMode.Conquest,versus:true,supplies:900);
            var host=new Skirmish(CheckTerrain.Flat(),rules,17);
            var peer=new Skirmish(CheckTerrain.Flat(),rules,17) { Viewer=-1 };
            bool Same() => host.LanFingerprint()==peer.LanFingerprint() && host.StateHash()==peer.StateHash();
            var hq=host.Company.Sites[0];
            Require(!new BattleOrder(Request.TakeDown){Site=hq}.Apply(host).Ok && Same(),"headquarters taken down");
            var at=host.Map.Size.Center;
            foreach (var type in new[]{ Works.Outpost,Works.MGNest,Works.Bunker,Works.Depot })
            {
                at+=Vector2.right*24;
                var plan=Blueprint.Of(type);
                foreach (var game in new[]{host,peer})
                {
                    game.Complete(new Assignment { Type=type,Side=1,Start=at,End=at });
                    if (type==Works.Depot)
                    {
                        var (_,truck)=game.Stage(1,Role.Hauler,at+Vector2.up*15);
                        Require(game.AssignSupply(truck,game.Company.Sites[0],game.Company.Sites[^1])==null,"could not dispatch truck");
                        continue;
                    }
                    var post=game.Structures[^1];
                    var (crew,group)=game.Stage(1,Role.Engineer,post.Door);
                    Require(game.Garrison(group,post) && game.AdvanceUntil(1600,()=>crew.People.Any(p=>p.AtPost)),
                        "nobody manned "+type);
                    if (plan.Ring)
                    {
                        game.Company.Personnel+=Profile.Runner.Personnel;
                        Require(game.HireRunner(post.Service)==null,"could not send a runner");
                    }
                }
                var house=plan.Garrison ? host.Structures[^1] : null;
                var site=plan.Gun ? null : host.Company.Sites[^1];
                var runner=site?.Courier;
                var order=new BattleOrder(Request.TakeDown){Site=site,House=plan.Gun ? house : null};
                var enemy=order;
                enemy.Side=-1;
                Require(!enemy.Apply(host).Ok && Same(),"enemy removed "+type);
                var copy=Transfer(host,peer,order);
                var map=host.Map;
                var a=at+Vector2.up*8;
                var b=at-Vector2.up*8;
                float y=map.Natural(at)+.6f;
                bool Clear() => ShotPath.First(map,a.World(y),b.World(y)).Passed;
                Require(!map.Routes.OpenSegment(a,b,Travel.Wheel) && (plan.Ring || !Clear()),"missing obstacle "+type);
                int hubs=map.TrenchHubs.Count,staff=host.Company.Personnel;
                Require(order.Apply(host).Ok && !Same() && copy.Apply(peer).Ok && Same(),"different removal of "+type);
                Require(!order.Apply(host).Ok && Same(),"removed twice "+type);
                Require(map.TrenchHubs.Count==hubs-1 && map.StructureAt(at)==null && map.Routes.OpenSegment(a,b,Travel.Wheel) &&
                    map.Routes.Free(at,Travel.Foot) && (plan.Ring || Clear()),"blocked after removal "+type);
                if (house!=null) Require(!house.Holdable && house.Inside==0 && house.Holders.All(p=>p==null) &&
                    host.Sections(1).All(t=>t.Garrison!=house && t.People.All(p=>p.Building!=house)),"crew stuck in "+type);
                if (site!=null) Require(!host.CanSupplyTo(site) && site.Parent==null && !FieldView.ShowsSite(site,1,true) &&
                    site.Courier==null && runner?.PostedAt==null,"service survived "+type);
                if (type==Works.Depot) Require(host.Company.Personnel==staff+plan.Staff &&
                    host.Sections(1).All(t=>t.Supply?.Destination!=site),"depot kept staff or deliveries");
                host.Tick();
                peer.Tick();
                Require(Same() && (site==null || site.Lost),"removed site came back "+type);
            }
            at+=Vector2.right*24;
            foreach (var game in new[]{host,peer})
            {
                var room=game.Map.Raise(at,game.Map.Yard);
                game.Complete(new Assignment { Type=Works.Depot,Side=1,Building=room,Start=at,End=at });
                int staff=game.Company.Personnel;
                Require(room.Service!=null && new BattleOrder(Request.TakeDown){Site=room.Service}.Apply(game).Ok &&
                    room.Service==null && room.Holdable && game.Map.StructureAt(at)==room &&
                    game.Company.Personnel==staff+Blueprint.Of(Works.Depot).ConversionStaff,"lost the building or staff of a converted depot");
            }
            Require(Same(),"different converted depot removal");
            var spot=host.Map.Size.Center+Vector2.up*48;
            foreach (var type in new[]{ Works.Clinic,Works.Relay,Works.Bunkhouse })
            {
                spot+=Vector2.right*24;
                foreach (var game in new[]{host,peer}) game.Complete(new Assignment { Type=type,Side=1,Start=spot,End=spot });
                var service=host.Company.Sites[^1];
                int staff=host.Company.Personnel;
                var order=new BattleOrder(Request.TakeDown){Site=service};
                var copy=Transfer(host,peer,order);
                Require(order.Apply(host).Ok && copy.Apply(peer).Ok && Same() && service.Gone &&
                    host.Company.Personnel==staff+Blueprint.Of(type).Staff && host.Map.Routes.Free(spot,Travel.Foot),
                    "could not take down "+type);
            }
        }

        static void RaidOrders()
        {
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            var host=new Skirmish(CheckTerrain.Flat(),rules,17);
            var peer=new Skirmish(CheckTerrain.Flat(),rules,17) { Viewer=-1 };
            var at=new Vector2(300,300);
            Group Stage(Skirmish game)
            {
                var crew=game.StageCheck(1,Role.Specialist,at-Vector2.up*6);
                var soldier=crew.People[1];
                soldier.Position=soldier.Previous=at-Vector2.up*5;
                var gun=game.StageCheck(-1,Role.TOS1A,at);
                gun.HoldFire=crew.HoldFire=true;
                return game.Groups[crew.Id];
            }
            var unit=Stage(host);
            Stage(peer);
            bool Same() => host.LanFingerprint()==peer.LanFingerprint() && host.StateHash()==peer.StateHash();
            const FieldOp op=FieldOp.Demolish;
            var order=new BattleOrder(Request.Field,unit,(int)op){Side=1,Point=at,Ticket=host.FieldTicket(unit,op,at)};
            var received=Transfer(host,peer,order);
            Require(Same() && order.Apply(host).Ok && !Same() && received.Apply(peer).Ok && Same(),
                "raid placement differed by viewer");
            Require(!received.Apply(peer).Ok && Same(),"duplicate raid planted twice");
            for (int i=0;i<=Skirmish.DemolitionSeconds*Production.TicksPerSecond;i++) { host.Tick(); peer.Tick(); }
            Require(Same(),"raid detonation depends on the viewer");
        }

        static void LookingAtTheBattleDoesNotChangeIt()
        {
            var map=new Battlefield(CheckTerrain.Flat());
            var bags=map.Size.Center;
            map.Fence(Works.Sandbags,bags-Vector2.up*4,bags+Vector2.up*4);
            var open=bags-Vector2.right*5;
            (float behind,float clear) Cross(bool watched)
            {
                var man=new Section(0,1,Role.Line,"Guard",open,-1,map,0).Leader;
                man.Stance=Stance.Crouch;
                man.Facing=Vector2.right;
                float Shoulders(Vector2 at)
                {
                    man.Position=man.Previous=at;
                    if (watched) new Look(man,0,true).Sees(map,bags+Vector2.right*8,1.5f);
                    return man.ShoulderDrop(map);
                }
                return (Shoulders(bags-Vector2.right*.8f),Shoulders(open));
            }
            var seen=Cross(true);
            Require(seen.behind>seen.clear && seen==Cross(false),"looking at a guard changed his posture at the sandbags");
        }

        static void PendingThrows()
        {
            var flat=CheckTerrain.Flat();
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            var a=new Skirmish(flat,rules,17);
            var b=new Skirmish(flat,rules,17) { Viewer=-1 };
            foreach (var game in new[]{a,b})
            {
                var at=game.Map.Size.Center;
                var man=game.StageCheck(1,Role.Line,at).Leader;
                var guard=game.StageCheck(-1,Role.Line,at+Vector2.right*18).Leader;
                game.LaunchGrenade(man,guard,guard.Position);
            }
            Require(a.LanFingerprint()==b.LanFingerprint(),"throw depended on viewer");
            // Same order and resting place, different first contact.
            var order=a.AllGrenades.Single();
            var path=new[]{new Grenade.Leg(0,order.Landing)};
            a.SmokeThrows.Add((a.Sections(1)[^1].Leader,new Grenade(order,path,1,0)));
            b.SmokeThrows.Add((b.Sections(1)[^1].Leader,new Grenade(order,path,2,0)));
            Require(a.LanFingerprint()!=b.LanFingerprint(),"missed a different vent tick");
            a.SmokeThrows.Clear(); b.SmokeThrows.Clear();

            // Only the record of starting at a post differs. Leaving it interrupts the release.
            var field=typeof(Skirmish).GetField("windups",BindingFlags.Instance|BindingFlags.NonPublic);
            var pending=(List<(Person actor,int release,bool atPost)>)field.GetValue(b);
            var (actor,release,atPost)=pending.Single();
            pending[0]=(actor,release,!atPost);
            bool detected=a.LanFingerprint()!=b.LanFingerprint();
            a.Tick(); b.Tick();
            Require(a.AllGrenades[0].Release!=b.AllGrenades[0].Release,"throw was not interrupted");
            Require(detected,"missed an interrupted throw before release");
        }

        static void CombatSeed()
        {
            var flat=CheckTerrain.Flat();
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            var host=new Skirmish(flat,rules,17);
            var replay=new Skirmish(flat,rules,host.MatchSeed) { Viewer=-1 };
            var next=new Skirmish(flat,rules,1273);
            bool different=false;
            foreach (var game in new[]{host,replay,next})
            {
                var at=game.Map.Size.Center;
                game.StageCheck(1,Role.Line,at);
                game.StageCheck(-1,Role.Line,at+Vector2.right*65);
            }
            Shot Fire(Skirmish game) => game.StageShot(game.Sections(1)[^1].Leader,game.Sections(-1)[^1].Leader);
            for (int i=0;i<8;i++)
            {
                var a=Fire(host);
                var b=Fire(replay);
                var c=Fire(next);
                Require(a.Hit==b.Hit && a.Impact.Equals(b.Impact),"replaying the setup changed a shot");
                different|=a.Hit!=c.Hit || !a.Impact.Equals(c.Impact);
            }
            Require(different && host.StateHash()==replay.StateHash() && host.LanFingerprint()==replay.LanFingerprint(),
                "combat reused its fixed sequence or the two viewers disagreed");
        }

        static void WeaponHolds(Faction faction,Role role)
        {
            var rules=new MatchRules(BattleMode.Conquest,versus:true,alderFaction:faction,thornFaction:Faction.China);
            var a=new Skirmish(CheckTerrain.Flat(),rules,17);
            var b=new Skirmish(CheckTerrain.Flat(),rules,17) { Viewer=-1 };
            foreach (var game in new[]{a,b})
            {
                game.StageEncounter(0);
                var at=game.Map.Size.Center;
                var carrier=game.StageCheck(1,role,at);
                // The T-90M reserves its missile for targets beyond autocannon range.
                if (role==Role.Tank) carrier.Leader.NextRound=carrier.Vehicle.Gun.ReloadTicks;
                var target=game.StageCheck(-1,Role.Tank,at+Vector2.right*(role==Role.Tank ? VehicleLibrary.AutocannonRange+30 : 90));
                target.DirectFire(0,hold:true);
                target.Leader.Crew.SmokeSpent=target.Vehicle.SmokeBanks;
                carrier.DirectFire(0,new Sighting(target.Leader,0,"Contact"));
            }
            var team=a.Sections(1)[^1];
            var unit=a.Groups[team.Id];
            int issued=unit.Issued;
            bool Same() => a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash();
            void Toggle(VehicleMount mount,bool hold)
            {
                var order=BattleOrder.ToggleWeapon(unit,mount);
                var copy=Transfer(a,b,order);
                var result=order.Apply(a);
                Require(result.Ok && result.HoldingFire==hold && a.WeaponHeld(unit,mount)==hold &&
                    a.LanFingerprint()!=b.LanFingerprint() && a.StateHash()!=b.StateHash() &&
                    copy.Apply(b).Ok && Same() && unit.Issued==issued && team.ForcedTarget.HasValue,
                    "weapon switch lost its target, route or replay: "+mount);
            }
            var hull=team.Leader;
            int rounds=hull.Ammo;
            if (role==Role.Tank)
            {
                // Hold the fully aimed missile just as the shared barrel becomes ready.
                int tube=team.Vehicle.TubeIndex;
                int settle=team.Vehicle.Secondary[tube].Gun.SettleTicks;
                int ready=hull.NextRound;
                while (a.Ticks+1<ready) { a.Tick(); b.Tick(); }
                ref var missile=ref hull.Stations[tube];
                Require(hull.Target!=null && missile.Target==hull.Target && missile.AimTicks>=settle && missile.Ready<=ready,
                    "tank missile not ready to take priority over the shell");
                Toggle(VehicleMount.Tube,true);
                a.Tick(); b.Tick();
                Require(Same() && hull.Ammo==rounds-1 && missile.FiredAt<0,
                    "held missile blocked the shell or fired through the shared barrel");
                Toggle(VehicleMount.Main,true);
                Toggle(VehicleMount.Tube,false);
                int reload=hull.NextRound;
                while (a.Ticks<reload+settle && missile.FiredAt<0) { a.Tick(); b.Tick(); }
                Require(Same() && missile.FiredAt>=reload && hull.Ammo==rounds-1,
                    "released missile missed its turn or bypassed the cannon reload");
                return;
            }
            foreach (int bad in new[]{(int)VehicleMount.SmokeL,(int)VehicleMount.Tube,256,-1})
            {
                var order=new BattleOrder(Request.ToggleWeapon,unit,bad);
                Require(!order.Apply(a).Ok && Same(),"invalid weapon changed a local order");
                try { Transfer(a,b,order); }
                catch (InvalidDataException) { continue; }
                throw new InvalidOperationException("LAN accepted an absent weapon");
            }
            Toggle(VehicleMount.MissileL,true);
            Toggle(VehicleMount.MissileR,true);
            for (int i=0;i<120;i++) { a.Tick(); b.Tick(); }
            int left=Array.FindIndex(team.Vehicle.Secondary,m=>m.Id==VehicleMount.MissileL);
            int right=Array.FindIndex(team.Vehicle.Secondary,m=>m.Id==VehicleMount.MissileR);
            Require(Same() && hull.Ammo<rounds && hull.Stations[left].FiredAt<0 && hull.Stations[right].FiredAt<0,
                "holding both rails stopped the cannon or spent a missile");
            Toggle(VehicleMount.Main,true);
            Toggle(VehicleMount.MissileR,false);
            rounds=hull.Ammo;
            for (int i=0;i<120;i++) { a.Tick(); b.Tick(); }
            Require(Same() && hull.Ammo==rounds && hull.Stations[left].FiredAt<0 && hull.Stations[right].FiredAt>0,
                "releasing one rail fired a held weapon or failed to launch");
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
                game.StageCheck(1,Role.Tank,at-new Vector2(32,12)).Leader.HoldShots();
                game.StageCheck(1,Role.IFV,at-Vector2.right*53).Leader.HoldShots();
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
            var observer=ifv.SightAt(0).LiveWitness;
            ifv.SightAt(0).LiveWitness=null;
            Require(observer!=null && a.LanFingerprint()!=b.LanFingerprint(),"missing retained IFV witness");
            ifv.SightAt(0).LiveWitness=observer;
            ++ifv.SightAt(0).NextLook;
            Require(a.LanFingerprint()!=b.LanFingerprint(),"missing IFV visibility deadline");
            --ifv.SightAt(0).NextLook;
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
            var attack=order;
            attack.Flag=true;
            Require(attack.Apply(a).Ok && Transfer(a,b,attack).Apply(b).Ok && squad.Pursuing &&
                b.Sections(-1)[squad.Id].Pursuing && a.LanFingerprint()==b.LanFingerprint(),"advance permission did not replay");
            Require(order.Apply(a).Ok && Transfer(a,b,order).Apply(b).Ok,"could not retarget");
            Require(!squad.Pursuing && !b.Sections(-1)[squad.Id].Pursuing,"focus inherited permission to advance");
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
                Require(game.Mines.Order(game.Groups[team.Id],FieldOp.AP,mine,true)==null,"field across escape route");
                while (game.Mines.Working(game.Groups[team.Id]) || team.Leader.Walking) game.Tick();
                Require(game.Mines.All.Count==1 && game.Mines.All[0].Armed,"escape route was clear");
                var enemy=game.StageCheck(-1,Role.Line,at-Vector2.right*65);
                team.HoldFire=enemy.HoldFire=true;
                team.OrderedStance=Stance.Crouch;
                team.Leader.See(new Sighting(enemy.Leader,game.Ticks,"Contact"));
                game.Groups[team.Id].People[team.Leader.Slot]=new PersonReport(team.Leader,game.Ticks);
            }
            var unit=a.Groups[^1];
            var squad=a.Sections(1)[unit.Id];
            BattleOrder Pace(Tempo tempo) => new(Request.Tempo,value:(int)tempo){Teams=new(){unit}};
            var quiet=Pace(Tempo.Quiet);
            var retreat=new BattleOrder(Request.Withdraw,unit);
            Require(quiet.Apply(a).Ok && a.LanFingerprint()!=b.LanFingerprint() &&
                Transfer(a,b,quiet).Apply(b).Ok && a.LanFingerprint()==b.LanFingerprint(),"stealth order failed to replay");
            var auto=Pace(Tempo.Auto);
            Require(auto.Apply(a).Ok && Transfer(a,b,auto).Apply(b).Ok && !squad.Stealth &&
                a.LanFingerprint()==b.LanFingerprint(),"Auto did not end stealth on both copies");
            // An order is checked where it comes in from the other player.
            foreach (int value in new[]{ -1,3 })
            {
                bool refused=false;
                try { Transfer(a,b,new(Request.Tempo,value:value){Teams=new(){unit}}); }
                catch (InvalidDataException) { refused=true; }
                Require(refused,"accepted a pace that does not exist");
            }
            Require(quiet.Apply(a).Ok && Transfer(a,b,quiet).Apply(b).Ok && squad.Stealth,"could not restore stealth");
            Require(retreat.Apply(a).Ok && Transfer(a,b,retreat).Apply(b).Ok &&
                unit.Destination.x>at.x+16 && squad.Stealth,"retreat ignored the last report or skipped the radio");
            Require(Battlefield.DistanceToLine(mine,unit.Position,unit.Destination)>Skirmish.Minefields.Radius,
                "withdrawing squad chose a marked minefield");
            bool ran=false;
            for (int i=0;i<400;i++)
            {
                a.Tick(); b.Tick();
                if (squad.Leader.Running && squad.Leader.BreakingContact)
                {
                    ran=true;
                    Require(!squad.Leader.Marching,"leader kept file pace while breaking contact");
                }
            }
            Require(ran && !squad.Stealth && squad.HoldFire && squad.Leader.Position.x>at.x+16 &&
                squad.OrderedStance==Stance.Crouch && !squad.Leader.BreakingContact && a.Mines.All.Count==1 &&
                a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),
                $"withdrawal failed to run, recover or replay (ran {ran}, at {squad.Leader.Position}, {squad.Leader.Duty})");
        }

        static void DecoyDiversion()
        {
            foreach (bool witnessed in new[]{false,true})
            {
                var game=CheckTerrain.Flat().Duel();
                var at=game.Map.Size.Center;
                var layer=game.StageQuiet(1,Role.Engineer,at+Vector2.up*14);
                var crew=game.Groups[layer.Id];
                Require(game.Mines.Order(crew,FieldOp.Decoy,at,true)==null &&
                    game.Wait(()=>game.Mines.All[0].Armed,60),"decoy never armed");
                if (!witnessed) foreach (var team in game.Sections(1)) team.Isolated=true;
                var enemy=game.StageQuiet(-1,Role.Engineer,at+Vector2.right*18);
                var group=game.ResidentDesk.Units[enemy.Id];
                group.Busy=false;
                game.AdvanceTicks(6);
                var field=game.Mines.All.Single();
                bool Report(Dispatch d) => d.Kind==DeskUpdate.Decoyed;
                Require(field.SeenBy(-1) && !game.OwnDesk.Log.Any(Report),"sighting alone gave away the enemy");
                Require(game.Move(group,at-Vector2.right*18) &&
                    game.Wait(()=>enemy.PausedFor==OrderPause.Minefield || enemy.People.Any(p=>p.Skirts),30),
                    "the enemy never checked its advance");
                game.AdvanceTicks(5*Production.TicksPerSecond);
                var calls=game.OwnDesk.Log.Where(Report).ToArray();
                Require(calls.Length==(witnessed ? 1 : 0) && calls.All(d=>d.Position==at && !d.Urgent) &&
                    !game.ResidentDesk.Log.Any(Report),$"decoy witnessed {witnessed}, {calls.Length} calls");
            }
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
            void Finish(Group g)
            {
                // Until he is back with the others too. A squad on the move takes no field order.
                while (a.Mines.Working(g) || a.Sections(g.Side)[g.Id].Leader.TravelPending) { a.Tick(); b.Tick(); }
                Require(Sync(),"field work depended on the viewer");
            }
            void Order(Group g,FieldOp kind,bool ok=true,int? stale=null)
            {
                int ticket=stale ?? a.Mines.Ticket(g,kind,point);
                string preview=a.FieldOrder(g,kind,point,false);
                if (stale.HasValue) preview=BattleOrder.Stale;
                Require(Sync(),"field preview changed the world");
                var order=new BattleOrder(Request.Field,g,(int)kind){Side=g.Side,Point=point,Ticket=ticket};
                var received=Transfer(a,b,order);
                string result=order.Apply(a).Error;
                Require((result==null)==ok && result==preview &&
                    received.Apply(b).Error==result && Sync(),
                    $"{kind} field order differed / {result}");
            }
            // One man of the squad kneels to it, without his rifle, for as long as the field has the squad and no longer.
            void Hands(Group g,Labour labour)
            {
                foreach (var game in new[]{a,b})
                {
                    var people=game.Sections(g.Side)[g.Id].People;
                    var busy=people.Where(p=>p.Mine!=null || p.Duty==Duty.Working).ToArray();
                    Require(labour==Labour.None ? busy.Length==0 : busy.Length==1 && busy[0].Duty==Duty.Working &&
                            busy[0].FieldLabour==labour && !busy[0].WeaponAvailable &&
                            new Motion(busy[0],0,game.Ticks).Labour==labour,
                        $"{g.Role} at a field: {busy.Length} busy, {busy.FirstOrDefault()?.Duty} {busy.FirstOrDefault()?.FieldLabour}, expected {labour}");
                }
            }
            const int second=Production.TicksPerSecond;
            // Nothing counts before he has walked there.
            void Begin(Group g)
            {
                var field=a.Mines.All.Single(m=>m.Worker==g);
                double share=field.Completed;
                for (int i=0;i<20*second && field.Hand is { Duty:not Duty.Working };i++)
                {
                    Require(field.Completed==share,"the field filled before anybody was there");
                    Advance(1);
                }
                Require(field.Hand?.Duty==Duty.Working,"nobody reached the field");
            }
            void StopWork()
            {
                foreach (var game in new[]{a,b}) game.Stop(game.Groups[infantry.Id]);
                var team=a.Sections(1)[infantry.Id];
                for (int i=0;i<4*second && team.AwaitingOrder(infantry);i++)
                {
                    Require(a.Mines.Working(infantry),"field work was given up before the word had arrived");
                    Advance(1);
                }
            }
            Order(tank,FieldOp.AP,false);
            float opening=a.Company.Supplies;
            Order(engineer,FieldOp.IED);
            Order(engineer,FieldOp.Trigger,false);
            Require(a.Company.Supplies==opening-65 && !a.Mines.All[0].SeenBy(-1),"hidden IED cost or visibility");
            var ied=a.Mines.All[0];
            Begin(engineer);
            Hands(engineer,Labour.Mine);
            // The first of the four seconds' ticks was the one in which he knelt down.
            Advance(4*second-2);
            Hands(engineer,Labour.Mine);
            Advance(1);
            Require(ied.Progress>=1 && !ied.Armed && ied.Contains(ied.Hand.Position),"it went live around the man who laid it");
            Finish(engineer);
            Hands(engineer,Labour.None);
            Require(ied.Armed && ied.SeenBy(1) && !ied.SeenBy(-1) &&
                a.Mines.Ticket(a.ResidentDesk.Units[0],FieldOp.Clear,point)==0,"unreported marker leaked");
            Order(engineer,FieldOp.Trigger,false);
            Order(command,FieldOp.Trigger);
            Order(command,FieldOp.Trigger,false);
            Advance(2*second-1);
            Require(a.Mines.All.Count==1 && a.AllGrenades.Count==0,"IED skipped warning");
            Advance(1);
            Require(a.Mines.All.Count==0 && a.AllGrenades.Count==1 && a.Map.Routes.BadLanding(point),
                "manual burst did not resolve once");
            var remote=a.AllGrenades.Single();
            Require(remote.Cause==BattleCause.IED && remote.Explosion==a.Ticks &&
                FieldEffects.GroundBurst(remote)==BlastCharge.Tank,"roadside charge played as a grenade");

            float before=a.Company.Supplies;
            Order(infantry,FieldOp.Decoy);
            Require(a.Company.Supplies==before-15,"decoy cost");
            Begin(infantry);
            // A delivery can come in while he walks there.
            before=a.Company.Supplies+15;
            Hands(infantry,Labour.Mine);
            StopWork();
            Hands(infantry,Labour.None);
            // What was laid until the word arrived stays. Given up, the field returns the rest.
            var half=a.Mines.All.Single();
            int rest=half.Unspent(15);
            Require(!half.Armed && half.Worker==null && rest is >0 and <15 && a.Company.Supplies==before-15,"stopped decoy lost its share");
            // Headquarters waits for the squad's answer before it sends the next order.
            for (int i=0;i<10*second && infantry.Pending;i++) Advance(1);
            Order(infantry,FieldOp.Clear);
            Require(a.Mines.All.Count==0 && a.Company.Supplies==before-15+rest,"cancelled decoy kept its charge");
            // Told to stop, he stays where he worked. He has to be called out before anybody lays mines there.
            Order(engineer,FieldOp.AP,false);
            foreach (var game in new[]{a,b})
                Require(game.DirectedMove(game.Groups[infantry.Id],point+Vector2.up*14)==null,"he refused to come out");
            for (int i=0;i<30*second && (infantry.Pending || a.Sections(1)[infantry.Id].People.Any(p=>p.TravelPending));i++) Advance(1);

            Order(engineer,FieldOp.AP);
            // The distant Hold and its acknowledgement cross the radio meanwhile.
            Finish(engineer);
            Order(infantry,FieldOp.Clear,false,ied.Id);
            Order(infantry,FieldOp.Clear);
            Begin(infantry);
            Advance(Mathf.CeilToInt(a.Mines.Seconds(FieldOp.AP,true,a.Sections(1)[engineer.Id])*second));
            Require(a.Mines.Working(infantry),"infantry matched specialist clearance speed");
            Hands(infantry,Labour.Probe);
            StopWork();
            Hands(infantry,Labour.None);
            Require(!a.Mines.Working(infantry) && a.Mines.All[0].Armed,"interrupted clearance removed field");
            Order(engineer,FieldOp.Clear);
            Finish(engineer);
            Require(a.Mines.All.Count==0 && a.AllGrenades.Count==0,"engineer clearance caused a blast");
            Hands(engineer,Labour.None);

            Order(infantry,FieldOp.Decoy);
            Begin(infantry);
            Advance(second);
            before=a.Company.Supplies+15;
            Hands(infantry,Labour.Mine);
            foreach (var game in new[]{a,b})
                game.Sections(1)[infantry.Id].People.Single(p=>p.Mine!=null).Wound(true,game.Ticks);
            Advance(1);
            Hands(infantry,Labour.None);
            half=a.Mines.All.Single();
            rest=half.Unspent(15);
            Require(!a.Mines.Working(infantry) && !half.Armed && rest is >0 and <15 && a.Company.Supplies==before-15,
                "a man hit at his field took his share of it with him");
            Order(engineer,FieldOp.Clear);
            Require(a.Mines.All.Count==0 && a.Company.Supplies==before-15+rest,"the field he left kept its charge");

            Order(engineer,FieldOp.AT);
            Finish(engineer);
            foreach (var game in new[]{a,b})
                Require(game.DirectedMove(game.Groups[tank.Id],point)==null,"tank refused marked destination");
            for (int i=0;i<20*second && a.Mines.All.Count!=0;i++) { a.Tick(); b.Tick(); }
            var driver=a.Sections(1)[tank.Id].Leader;
            Require(Sync() && a.Mines.All.Count==0 && driver.Mobile && driver.Injuries==5 &&
                driver.SlowedUntil>a.Ticks,"explicit friendly move did not take a single AT hit");

            var mine=a.Grenades.Single(e=>e.Explosion==a.Ticks);
            Require(mine.Cause==BattleCause.ATMine && FieldEffects.GroundBurst(mine)==BlastCharge.Tank &&
                driver.Crew.TrackBroken && driver.Team.Response==driver.Crew.Report(driver.Team.Stats),
                "vehicle mine lost its ground burst or broken track report");
            Require(a.BattleEvents.Any(e=>e.Cause==BattleCause.ATMine && e.Actor.Unit==engineer.Id &&
                e.Actor.Side==driver.Team.Side && e.Victim.Key==driver.Key && e.Seat>=0),"friendly AT mine lost its owner");

            point=engineer.Position-Vector2.up*13;
            Order(engineer,FieldOp.Alarm);
            Finish(engineer);
            foreach (var game in new[]{a,b})
            {
                var scout=game.StageCheck(-1,Role.Engineer,point+Vector2.left*16);
                foreach (var team in game.Sections(1)) team.HoldFire=true;
                scout.HoldFire=true;
                Require(!game.Mines.All[0].SeenBy(-1),"alarm known before observation");
            }
            Advance(6);
            Require(a.Mines.All[0].SeenBy(-1),"engineers failed to mark an exposed alarm");
            void SurveyFrom(float distance)
            {
                foreach (var game in new[]{a,b})
                    foreach (var p in game.Sections(-1)[game.ResidentDesk.Units[^1].Id].People)
                        p.Position=p.Previous=p.Goal=point+Vector2.left*distance+Vector2.up*p.Slot;
            }
            // Out of sight of the crew too, which doesn't work with an enemy that near.
            SurveyFrom(200);
            Advance(Skirmish.Minefields.Fresh+6);
            Require(a.Rival.MarkedFields.Single().Uncertain(-1,a.Ticks),"unobserved field stayed confirmed");
            Order(engineer,FieldOp.Clear);
            Finish(engineer);
            Require(a.Mines.All.Count==0 && a.Rival.MarkedFields.Count==1 &&
                a.Mines.Ticket(a.ResidentDesk.Units[^1],FieldOp.Clear,point)!=0,"distant clearance leaked through fog");
            SurveyFrom(16);
            Advance(6);
            Require(a.Rival.MarkedFields.Count==0,"returning observers failed to retire a stale field");
            SurveyFrom(200);
            Order(engineer,FieldOp.Alarm);
            Finish(engineer);
            SurveyFrom(16);
            Advance(6);
            Require(a.Mines.All[0].SeenBy(-1),"replacement alarm was not sighted");
            foreach (var game in new[]{a,b})
            {
                var crew=game.StageCheck(-1,Role.Line,point+Vector2.down*10);
                crew.HoldFire=true;
                game.ResidentDesk.Units[crew.Id].Busy=false;
            }
            var clearing=a.ResidentDesk.Units[^1];
            Order(clearing,FieldOp.Clear);
            // With the enemy in sight he takes cover on the way and kneels to nothing, but he goes to it and keeps it.
            var alarm=a.Mines.All.Single();
            for (int i=0;i<30*second && (alarm.Hand.TravelPending || !alarm.InHand);i++) Advance(1);
            Require(a.Mines.Working(clearing) && alarm.InHand && !alarm.Contains(alarm.Hand.Position),"nobody came to clear the alarm");
            foreach (var game in new[]{a,b})
                Require(game.Move(game.ResidentDesk.Units[^2],point,true),"opposing advance refused");
            // Riflemen need ten seconds, and longer with the enemy this near.
            int finish=a.Ticks+10*second;
            for (int i=0;i<20*second && a.Mines.All.Count!=0;i++) { a.Tick(); b.Tick(); }
            Require(Sync() && a.Ticks<finish && a.Mines.All.Count==0 && a.AllGrenades.Count==0 &&
                a.Headquarters.Log.Any(d=>d.Urgent && d.Position==point),"alarm failed to report without harm");
            Hands(clearing,Labour.None);
            Advance(5);
            Require(!a.Mines.Working(clearing) && a.Rival.MarkedFields.Count==0 &&
                a.Mines.Ticket(clearing,FieldOp.Clear,point)==0,"spent alarm retained the crew or blocked a fresh survey");
        }

        // Refused orders are neither saved nor sent, so none may leave a trace: a helicopter keeps the stops waiting in line.
        static void RefusedFlight()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true),17);
            var at=game.Map.Size.Center;
            var craft=game.Stage(1,Role.BlackHawk,at).group;
            Require(game.FlyOrder(craft,FlightAct.Move,at+Vector2.right*90,default,null,null,false)==null &&
                game.FlyOrder(craft,FlightAct.Move,at+Vector2.up*90,default,null,null,true)==null &&
                game.FlyOrder(craft,FlightAct.Return,at,default,null,null,true)==null && game.Stops(craft).Count==2,
                "no stops waiting behind the flight");
            foreach (var act in new[]{ FlightAct.Attack,FlightAct.Ropes })
            {
                var order=new BattleOrder(Request.Fly,craft,(int)act) { Point=at+Vector2.up*40,Heading=at,Ticket=act==FlightAct.Attack ? 9999 : 0 };
                ulong before=game.StateHash();
                Require(!order.Apply(game).Ok && game.StateHash()==before && game.Stops(craft).Count==2,"a refused "+act+" left a trace");
            }
        }

        static void Transport()
        {
            TownDrag();
            RefusedFlight();
            WaitForRiders();
            RedirectRiders();
            DropOff();
            BlockedUnload();
            var flat=CheckTerrain.Flat();
            var rules=new MatchRules(BattleMode.Conquest,versus:true);
            for (int caseId=0;caseId<4;caseId++) InterruptPickup(caseId);
            FallenPassenger(false);
            FallenPassenger(true);
            BlockedPickup(1);
            BlockedPickup(3.4f);
            BlockedPickup(3.4f,stragglers:2);
            BlockedPickup(3.4f,redirect:true);
            BlockedPickup(3.4f,boxed:true);
            var a=new Skirmish(flat,rules,17);
            var b=new Skirmish(flat,rules,17) { Viewer=-1 };
            var park=new Vector2(25.5f,157.5f);
            foreach (var game in new[]{a,b})
            {
                game.StageCheck(1,Role.Hauler,park);
                // Board the squad with the onward order last, so it has the seats nearest the gate.
                game.StageCheck(1,Role.Line,park-Vector2.up*44);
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
            Require(a.SeatsUsed(truck)==12 && a.SeatsReserved(truck)==0 && !a.CanOrder(first) && a.CanDirect(first),
                "reported riders still orderable or counted twice");
            // Told where to go while it rides, a squad stays in its seat and shows the order as sent.
            var riders=teams[first.Id];
            void Send(Vector2 to)
            {
                Order(new(Request.Move,first){Point=to});
                Until(()=>a.Ticks>first.OrderDue+1,"order to a squad aboard");
                Require(first.Pending && riders.Riding==teams[truck.Id] && riders.LastOrder<first.Issued &&
                    first.Activity=="Sent to "+first.Place,"an order took a squad out of its seat or was lost: "+first.Activity);
            }
            // On the ground it goes by the last word it had, without waiting for another call.
            void SetsOff(Vector2 to)
            {
                a.Tick(); b.Tick();
                Require(Synced() && riders.LastOrder==first.Issued && riders.Accepted.Kind==Intent.Move && riders.Destination==to &&
                    riders.Leader.TravelPending,$"a squad on the ground did not start its order: {riders.Response}");
            }
            Send(park);
            Order(new(Request.Move,truck){Point=park+Vector2.right*22});
            Until(()=>(driver.Position-park).sqrMagnitude>64,"drive with passengers");
            foreach (var p in riders.People)
                Require(p.Aboard && !p.Mobile && p.Position==driver.Position && !first.Reports[p.Slot].OnField,
                    "a rider was left on the field");
            var post=park+new Vector2(22,-20);
            Send(post);
            Order(new(Request.Unload,truck));
            var otherSquad=teams[second.Id];
            Until(()=>riders.Landings!=null && otherSquad.Landings!=null,"reserve both files");
            riders.UnloadStart++;
            Require(a.LanFingerprint()!=b.LanFingerprint() && a.StateHash()!=b.StateHash(),"missed the walk to the tailgate");
            riders.UnloadStart--;
            Require(Synced(),"restoring the unload clock left the two games apart");
            foreach (var aSpot in riders.Landings)
                foreach (var bSpot in otherSquad.Landings)
                    Require((aSpot-bSpot).sqrMagnitude>=Battlefield.SlotGapSquared,"overlapping landing places");
            int seated=12;
            bool Leaving(Section team)
            {
                int count=riders.People.Count(p=>p.Aboard)+otherSquad.People.Count(p=>p.Aboard);
                Require(seated-count is 0 or 1,"two men used the gate at once");
                if (count<seated) Require(driver.Team.Gate==driver.Team.OpenTicks,"jumped through a closed gate");
                seated=count;
                return team.Riding==null;
            }
            Until(()=>Leaving(riders),"first squad dismount");
            Require(seated>0 && riders.People.All(p=>p.Mobile),"first squad waited for the second");
            SetsOff(post);
            Until(()=>Leaving(otherSquad),"second squad dismount");
            // The first file is marching on its next order, away from its reserved places.
            foreach (var p in riders.People)
            {
                Require(p.Mobile && a.Map.Routes.Free(p.Position,Travel.Foot),"invalid passenger exit");
                foreach (var q in teams[id+2].People)
                    Require(Vector2.Distance(p.Position,q.Position)+.0001f>=
                        (p.Walking || q.Walking ? Skirmish.BodyGap : Mathf.Sqrt(Battlefield.SlotGapSquared)),"overlapping squads");
            }
            Until(()=>first.Riding==null && second.Riding==null,"dismount report");
            Require(!driver.TravelPending && a.CanOrder(first) && a.SeatsUsed(truck)==0 &&
                teams[second.Id].Accepted.Kind==null,
                "unloaded in motion, sent the other squad off too or left it on a hold nobody gave");
            Until(()=>(riders.Position-post).sqrMagnitude<3*3,"march on from the truck");
            Until(()=>!truck.ActiveOrder,"unload acknowledgement");
            Require(truck.AllowsDispatch,"the driver is still held where his last passenger got out");
            Order(board);
            Until(()=>first.Riding==truck,"second pickup");
            // Braking sooner leaves the second squad beside the original parking spot.
            // Give the survivors a clear destination so forming up alongside it cannot mask a lost order.
            var rally=park+Vector2.up*15;
            Require(!a.Taken(riders,new Routes.Strip(rally,Vector2.right,Vector2.zero)),"wreck rally already occupied");
            Send(rally);
            foreach (var game in new[]{a,b})
                game.Sections(1)[id].Leader.Wound(false,game.Ticks,damage:Profile.Durability(Role.Hauler));
            Until(()=>riders.Riding==null,"leave the wreck");
            SetsOff(rally);
            Until(()=>first.Riding==null,"escape wreck");
            Require(a.CanOrder(first) && riders.Leader.Strain>0,"wreck stranded passengers or caused no pressure");
            Until(()=>(riders.Position-rally).sqrMagnitude<3*3,"march on from the wreck");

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
            Order(new(Request.Move,truck){Point=road+Vector2.right*55});
            Require(truck.Order==Intent.Hold && a.SeatsReserved(truck)==12,"first move abandoned a rolling pickup");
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
            Until(()=>(driver.Position-(road+Vector2.right*30)).sqrMagnitude<4*4 && !truck.ActiveOrder,
                "the truck forgot its drive when it stopped for them");
            Until(()=>!truck.Holding && !teams[truck.Id].Holding,"driver released after last pickup");
            Require(truck.HasPassengers && truck.Activity.Contains("aboard"),"loaded truck reported idle");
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
            int previous=hull.Team.Awaited;
            hull.Team.Awaited=a.Ticks;
            Require(hull.ReactionFingerprint(a.Ticks)!=parked,"boarding hold missing from the traffic fingerprint");
            hull.Team.Awaited=previous;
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
            Until(()=>teams[aid.Id].LastReceived==aid.Issued,"pickup heard during treatment");
            Require(teams[aid.Id].People[1].Helper==teams[aid.Id].Leader && aid.Boarding==carrier,
                "a late boarding order released a patient or gave up the seats");
            Until(()=>aid.Riding==carrier,"boarding once the man was seen to");
            Until(()=>!carrier.Holding,"driver released after the pickup");
        }

        static string TownDrag()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.TownControl,versus:true),17);
            game.StageEncounter(0);
            var town=game.Towns[1];
            var left=town.BlockCenter(0);
            var right=town.BlockCenter(2);
            var front=(right-left).normalized;
            game.Map.Excavate(left-Vector2.right*7,left+Vector2.right*7,-1);
            game.Map.Raise(right,game.Map.Yard);
            var defenders=new[]{game.StageQuiet(-1,Role.Line,left),game.StageQuiet(-1,Role.Line,right)};
            defenders[0].Leader.Put(left);
            defenders[1].Leader.Put(right);
            var selected=new List<Group>();
            foreach (var role in new[]{Role.Line,Role.Line,Role.Guard,Role.Hauler})
                selected.Add(game.Stage(1,role,town.Center-front*80+Vector2.Perpendicular(front)*selected.Count*14).group);
            var plans=new List<AssaultPlan>();
            Require(game.PlanTown(selected,town,front,plans)==null,"unreported targets changed preview");
            foreach (var team in defenders)
                game.Desk(1).Receive(new Sighting(team.Leader,game.Ticks,"Check"),game.Ticks);
            uint hash=game.LanFingerprint();
            game.PlanTown(selected,town,-front,plans);
            Require(plans.Count==2 && plans[0].Target.Contains(right,.5f),"reversed drag missed first position: "+plans.Count);
            var reserve=game.PlanTown(selected,town,front,plans);
            Require(plans.Count==2 && plans[0].Target.Contains(left,.5f) && hash==game.LanFingerprint() &&
                plans.Sum(p=>1+p.Supports.Count)+reserve.Count==selected.Count,"preview changed play or dropped units");
            var order=Transfer(game,game,new(Request.Assault){Teams=selected,Point=town.Center,Heading=front});
            var receipt=order.Apply(game);
            Require(receipt.Ok && selected.All(g=>g.Assault!=null || g.Order==Intent.Move),"town order lost a unit: "+receipt.Error);
            var first=plans[0].Runners;
            var next=plans[1].Runners;
            Require(next.Assault.After==first.Id && reserve.Count==1 && plans.Sum(p=>p.Supports.Count)==1,
                "missing fire support, reserve or sequence");
            var truck=reserve[0].Unit;
            int following=truck.Issued;
            Require(new BattleOrder(Request.Move,first){Point=first.Position+Vector2.right*10}.Apply(game).Ok &&
                first.Assault==null && next.Assault.After<0 && truck.Issued>following,"manual move left the attack locked");
            Require(new BattleOrder(Request.Hold,truck).Apply(game).Ok && next.Assault.Reserve.Count==0,
                "reserve held by the player was still following");
            var move=first.Issued;
            game.AdvanceTicks(Production.TicksPerSecond);
            Require(first.Assault==null && first.Issued==move && truck.Order==Intent.Hold,
                "attack reclaimed a manually redirected unit");
            return $"two attacks, {plans.Sum(p=>p.Supports.Count)} covering, {reserve.Count} reserve, zero dropped";
        }

        static void WaitForRiders()
        {
            var flat=CheckTerrain.Flat();
            (Skirmish game,Section truck,Group vehicle,Section team,Group squad) Start()
            {
                var game=flat.Duel(seed:17);
                var at=game.Map.Size.Center;
                var (truck,vehicle)=game.Stage(1,Role.Hauler,at);
                var (team,squad)=game.Stage(1,Role.Line,at-Vector2.right*24);
                Require(game.Board(squad,vehicle)==null && game.Move(vehicle,at+Vector2.right*70),"move refused during boarding");
                return (game,truck,vehicle,team,squad);
            }
            var (game,truck,vehicle,team,squad)=Start();
            var park=game.Map.Size.Center;
            var stop=park+Vector2.right*70;
            Require(game.AdvanceUntil(60*Production.TicksPerSecond,()=>team.Riding==truck,
                ()=>Require(truck.Position==park,"left before the last man was in")) &&
                game.Wait(()=>(truck.Position-stop).sqrMagnitude<1,60) && team.People.All(p=>p.Aboard),
                "truck never arrived with the squad");

            (game,truck,vehicle,team,squad)=Start();
            game.Stop(vehicle);
            Require(game.Wait(()=>squad.Riding==vehicle && vehicle.Holding,60) && truck.Departure==null &&
                truck.Position==park && !truck.Leader.TravelPending,"Stop left the departure armed");

            (game,truck,vehicle,team,squad)=Start();
            Require(game.DropOff(vehicle,new(){squad},stop+Vector2.up*30,stop,null,false)==null &&
                game.Wait(()=>truck.Position!=park,30) && team.Carrier==null && squad.Boarding==null &&
                truck.Destination==stop+Vector2.up*30,"second destination did not override the wait");

            foreach (bool lost in new[]{false,true})
            {
                (game,truck,vehicle,team,squad)=Start();
                if (lost) foreach (var man in team.People) man.Health=Condition.Dead;
                else Require(game.Move(squad,park-Vector2.right*60),"could not redirect the squad");
                Require(game.Wait(()=>truck.Position!=park,30) && truck.Destination==stop && team.Carrier==null,
                    "a cancelled pickup held the truck");
            }

            // Called to while it drives to let one squad out, it stops for the other and then goes on to do it.
            var drive=flat.Duel(seed:17);
            var (lorry,wagon)=drive.Stage(1,Role.Hauler,park);
            var (riders,first)=drive.Stage(1,Role.Line,park-Vector2.right*16);
            var (walkers,second)=drive.Stage(1,Role.Line,park+Vector2.right*36+Vector2.up*16);
            Require(drive.Board(first,wagon)==null && drive.Wait(()=>riders.Riding==lorry,60) &&
                drive.DropOff(wagon,new(){first},stop+Vector2.right*40,stop+Vector2.right*60,null,false)==null &&
                drive.Wait(()=>lorry.Leader.Velocity.sqrMagnitude>1,30) && drive.Board(second,wagon)==null &&
                drive.Wait(()=>walkers.Riding==lorry,90) && riders.Riding==lorry &&
                drive.Wait(()=>riders.Carrier==null && (lorry.Position-(stop+Vector2.right*40)).sqrMagnitude<4*4,90) &&
                walkers.Riding==lorry,"the truck forgot its drop when it stopped for more");

            var pair=flat.Duel(seed:17);
            var (_,bus)=pair.Stage(1,Role.Hauler,park);
            var (left,a)=pair.Stage(1,Role.Line,park-Vector2.right*16);
            var (right,b)=pair.Stage(1,Role.Line,park+Vector2.up*18);
            var posts=new List<Vector2> {stop+Vector2.up*40,stop-Vector2.up*40};
            Require(pair.Board(a,bus)==null && pair.Board(b,bus)==null &&
                pair.DropOff(bus,new(){a,b},stop,stop,null,false,new(){stop})!=null &&
                pair.DropOff(bus,new(){a,b},stop,stop,null,false,new(){stop,-stop})!=null &&
                pair.DropOff(bus,new(){a,b},stop,stop,null,false,posts)==null &&
                pair.Wait(()=>left.Destination==posts[0] && right.Destination==posts[1] &&
                    left.Carrier==null && right.Carrier==null,90),"two squads lost their street destinations");
        }

        static void RedirectRiders()
        {
            var at=new Vector2(400,320);
            var stop=at+Vector2.right*70;
            var walk=stop+Vector2.right*40;
            foreach (bool enter in new[]{false,true})
            {
                var flat=CheckTerrain.Flat();
                if (enter) flat.props=new[]{new Vale.Prop{model="PostOffice",x=walk.x,z=walk.y,radius=4,size=1}};
                var game=flat.Duel(seed:17);
                var (truck,vehicle)=game.Stage(1,Role.Hauler,at);
                var (team,squad)=game.Stage(1,Role.Line,at-Vector2.right*16);
                Require(game.Board(squad,vehicle)==null && game.Wait(()=>team.Riding==truck,60) &&
                    game.DropOff(vehicle,new(){squad},stop,stop,null,false)==null &&
                    game.Wait(()=>truck.Leader.Velocity.sqrMagnitude>1,30),"could not start passenger trip");
                var house=game.Map.StructureAt(walk,0);
                Require(enter ? house!=null && game.Garrison(squad,house) : game.Move(squad,walk),"rider destination refused");
                Require(game.Wait(()=>team.Riding==null && (enter ? team.People.All(p=>p.Building==house && p.Inside) :
                    team.Destination==walk && !team.Leader.TravelPending && (team.Leader.Position-walk).sqrMagnitude<1),90),
                    "changing the onward order stranded the passengers");
            }
        }

        static void DropOff()
        {
            foreach (var (role,all) in new[]{(Role.Hauler,false),(Role.Hauler,true),(Role.IFV,false),(Role.BlackHawk,false)})
            {
                var at=new Vector2(400,320);
                var stop=at+Vector2.right*70;
                var walk=stop+Vector2.right*40;
                var flat=CheckTerrain.Flat();
                if (role==Role.IFV)
                    flat.props=new[]{new Vale.Prop{model="PostOffice",x=walk.x,z=walk.y,radius=4,size=1}};
                var rules=new MatchRules(BattleMode.Conquest,versus:true);
                var a=new Skirmish(flat,rules,17);
                var b=new Skirmish(flat,rules,17) { Viewer=-1 };
                foreach (var game in new[]{a,b})
                {
                    game.StageEncounter(0);
                    if (role==Role.BlackHawk)
                        game.Complete(new Assignment{Type=Works.Helipad,Side=1,Start=at,End=at});
                    game.StageCheck(1,role,at);
                    game.StageCheck(1,Role.Line,at-Vector2.right*16);
                    if (role==Role.Hauler) game.StageCheck(1,Role.Line,at+Vector2.up*18);
                }
                var carrier=a.Sections(1).Last(s=>s.Role==role);
                var vehicle=a.Groups[carrier.Id];
                var squad=a.Sections(1)[carrier.Id+1];
                var first=a.Groups[squad.Id];
                var second=role==Role.Hauler ? a.Groups[squad.Id+1] : null;
                void Send(BattleOrder order,bool accepted=true)
                {
                    var copy=Transfer(a,b,order);
                    var x=order.Apply(a);
                    var y=copy.Apply(b);
                    Require(x.Ok==accepted && x.Error==y.Error,$"{role} {order.Kind} failed: {x.Error} / {y.Error}");
                }
                void Wait(Func<bool> done,string why)
                {
                    for (int i=0;i<90*Production.TicksPerSecond && !done();i++) { a.Tick(); b.Tick(); }
                    Require(done() && a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),
                        $"{role} {why} at {a.Ticks}: {carrier.Position}, {carrier.Response}, {squad.Response}");
                }
                if (second!=null) Send(new(Request.Board,second){Target=vehicle});
                if (all)
                {
                    Wait(()=>second.Riding==vehicle,"existing passenger");
                    Send(new(Request.Move,vehicle){Point=stop});
                    Wait(()=>carrier.Leader.Velocity.sqrMagnitude>1,"moving pickup");
                }
                Send(new(Request.Board,first){Target=vehicle});
                if (!all && role!=Role.IFV) Wait(()=>first.Riding==vehicle && (second==null || second.Riding==vehicle),"pickup");
                var order=new BattleOrder(Request.DropOff,vehicle){Point=stop,Teams=new(){first},Heading=walk};
                if (all)
                {
                    Send(order);
                    Wait(()=>first.Riding==vehicle,"rolling pickup before drop");
                    Wait(()=>first.Riding==null && squad.Riding==null && squad.Destination==walk,"walk from moving pickup");
                    Require(second.Riding==vehicle && (carrier.Position-stop).sqrMagnitude<1,"unselected riders followed the pickup");
                    Send(new(Request.Board,first){Target=vehicle});
                    Wait(()=>first.Riding==vehicle && second.Riding==vehicle,"pickup for both squads");
                    stop+=Vector2.up*60;
                    order.Point=stop;
                    order.Teams.Clear();
                    Require(a.DropCarrier(new(){vehicle},order.Teams)==vehicle && order.Teams.SequenceEqual(new[]{first,second}),
                        "dragging the carrier missed a passenger");
                }
                if (role==Role.IFV)
                {
                    order.House=a.Map.StructureAt(walk,0);
                    Require(order.House!=null,"missing house for rider order");
                    order.Heading=default;
                }
                void BlockExit(bool opening)
                {
                    bool flies=role==Role.BlackHawk;
                    // Blocked further than a driver or a pilot moves over for a free spot.
                    float reach=flies ? 56 : 70;
                    if (flies)
                    {
                        // Known before take-off, it is refused there. Found out on the way, it brings them home.
                        foreach (var game in new[]{a,b}) game.Map.Routes.Block(stop,reach,Travel.Foot);
                        Send(order,false);
                        Require(!carrier.Leader.Airborne && carrier.Drop==null,"refused drop took off");
                        foreach (var game in new[]{a,b}) game.Map.Routes.Block(stop,reach,Travel.Foot,remove:true);
                        Send(order);
                        Wait(()=>carrier.Leader.Airborne,"take off");
                    }
                    if (opening)
                    {
                        Send(order);
                        Wait(()=>squad.Dismounting,"open the ramp");
                    }
                    foreach (var game in new[]{a,b}) game.Map.Routes.Block(stop,reach,Travel.Foot);
                    if (!flies) Require(!a.DropClear(vehicle,stop),"truck planned a drop with no foot exit");
                    if (!opening && !flies) Send(order);
                    Wait(()=>carrier.Drop==null && !first.Pending,"blocked drop");
                    Require(carrier.Reply==OrderReply.Unreachable && first.Riding==vehicle && !squad.Dismounting &&
                        carrier.Response.Contains(role==Role.BlackHawk ? "landing area" : "farther back") &&
                        squad.People.All(p=>p.Aboard) && squad.LastOrder!=first.Issued,"blocked exit abandoned its riders");
                    if (role==Role.BlackHawk)
                        Wait(()=>!carrier.Leader.Airborne && carrier.Position==at,"return with blocked riders");
                    foreach (var game in new[]{a,b}) game.Map.Routes.Block(stop,reach,Travel.Foot,remove:true);
                    if (!flies) Require(a.DropClear(vehicle,stop),"clear ground still refused both squads");
                }
                if (!all && role is Role.Hauler or Role.BlackHawk) BlockExit(opening:false);
                if (!all && role==Role.Hauler) BlockExit(opening:true);
                if (all)
                {
                    var earlier=order;
                    earlier.Point=stop+Vector2.up*60;
                    Send(earlier);
                }
                Send(order);
                if (role==Role.IFV)
                {
                    Wait(()=>first.Riding==vehicle,"board before house drop");
                    Require(carrier.Position==at,"left before boarding at the house pickup");
                }
                Wait(()=>squad.People.Any(p=>!p.Aboard),"first man off");
                Require((carrier.Position-stop).sqrMagnitude<1 && first.Pending &&
                    (role!=Role.BlackHawk || carrier.Leader.HasRopers),"left before stopping or moved before clearing the exit");
                Wait(()=>squad.LastOrder==first.Issued,"walk after last man");
                Require(squad.Riding==null && squad.People.All(p=>!p.Aboard && p.Descent==null) &&
                    (all || (order.House==null ? squad.Destination==walk : squad.Garrison==order.House)) &&
                    (all || second==null || second.Riding==vehicle && a.Sections(1)[second.Id].People.All(p=>p.Aboard)),
                    "wrong destination or an unselected squad got out");
                Send(order,false);
                if (all)
                {
                    var other=a.Sections(1)[second.Id];
                    Wait(()=>other.LastOrder==second.Issued && carrier.Drop==null,"all squads off");
                    Require(other.Riding==null && other.People.All(p=>!p.Aboard) && other.Accepted.Kind==Intent.Move,
                        "the second squad never followed");
                    // Either squad can clear the gate first. The other forms up alongside it on this empty field, to the centimetre an order gives.
                    float gap=Skirmish.Camp(squad.Stats)+Skirmish.Camp(other.Stats);
                    Require(squad.Accepted.Kind==Intent.Move && (squad.Destination==walk || other.Destination==walk) &&
                        Mathf.Abs(Vector2.Distance(squad.Destination,other.Destination)-gap)<.02f,
                        $"drop-off missed the order or split the squads: {squad.Destination}, {other.Destination}");
                    continue;
                }
                if (order.House!=null)
                    Wait(()=>squad.People.All(p=>p.Inside && p.Building==order.House),"enter the selected house");
                if (second==null) continue;
                order.Teams=new(){second};
                order.Point=stop+Vector2.up*60;
                Send(order);
                Send(new(Request.Hold,vehicle));
                Wait(()=>carrier.Drop==null && !second.Pending && !vehicle.Pending,"cancel the stop");
                Require(second.Riding==vehicle,"holding the driver unloaded the squad");
                Send(order);
                Wait(()=>carrier.Leader.TravelPending && (carrier.Position-stop).sqrMagnitude>4,"leave for second stop");
                foreach (var game in new[]{a,b})
                    game.Sections(1)[carrier.Id].Leader.Wound(false,game.Ticks,damage:Profile.Durability(role));
                var survivors=a.Sections(1)[second.Id];
                Wait(()=>second.Riding==null && !second.Pending,"leave the wreck");
                Require(survivors.People.Any(p=>p.Mobile) && survivors.LastOrder!=second.Issued &&
                    survivors.Accepted.Kind==null && (survivors.Destination-carrier.Position).sqrMagnitude<12*12,
                    $"survivors marched from a wreck to the planned endpoint or were left on a hold nobody gave: {survivors.Accepted.Kind}, going to {survivors.Destination}, standing at {survivors.Position}, wreck {carrier.Position}");
            }
        }

        static void BlockedUnload()
        {
            foreach (var order in new[]{Request.DropOff,Request.Unload,Request.Move,Request.Garrison})
            {
                var at=new Vector2(400,320);
                var walk=at+Vector2.right*40;
                var flat=CheckTerrain.Flat();
                flat.props=new[]{new Vale.Prop{model="PostOffice",x=walk.x,z=walk.y+30,radius=4,size=1}};
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true),17);
                game.StageEncounter(0);
                var carrier=game.StageCheck(1,order==Request.Unload ? Role.Hauler : Role.IFV,at);
                var squad=game.StageCheck(1,Role.Line,at-Vector2.right*16);
                var vehicle=game.Groups[carrier.Id];
                var riders=game.Groups[squad.Id];
                var house=game.Map.StructureAt(walk+Vector2.up*30,0);
                Require(game.Board(riders,vehicle)==null && game.Wait(()=>riders.Riding==vehicle,60),"blocked exit pickup");
                Require(game.TransportDoor(carrier,default,out var door,exit:true),"missing rear door");
                if (order==Request.Garrison)
                {
                    // Further than a driver looks for a place with room.
                    game.Map.Routes.Block(at,70,Travel.Foot);
                    Require(game.Move(riders,walk) && game.Wait(()=>!riders.Pending,30) && squad.Reply==OrderReply.Unreachable &&
                        squad.Riding==carrier && carrier.Position==at,"boxed squad did not report a blocked exit");
                    game.Map.Routes.Block(at,70,Travel.Foot,remove:true);
                }
                game.Map.Routes.Block(door,3,Travel.Foot);
                Require(!game.TransportDoor(carrier,default,out _,exit:true),"ramp still clear");
                if (order==Request.DropOff)
                    Require(game.DropOff(vehicle,new(){riders},at,default,house,false)==null,"blocked house drop");
                else
                {
                    if (order==Request.Unload) Require(game.Unload(vehicle)==null,"blocked unload");
                    Require(order==Request.Garrison ? game.Garrison(riders,house) : game.Move(riders,walk),"onward order");
                }
                Require(game.Wait(()=>squad.Dismounting,30) && carrier.Position!=at && !carrier.Leader.TravelPending &&
                    game.TransportDoor(carrier,default,out _,exit:true),$"{order} never pulled clear: {carrier.Position} {carrier.Response}");
                Require(game.Wait(()=>squad.Riding==null && squad.LastOrder==riders.Issued &&
                    (order is Request.Garrison or Request.DropOff ? squad.People.All(p=>p.Inside && p.Building==house) :
                        (squad.Position-walk).sqrMagnitude<16),90),$"{order} lost onward order: {squad.Response}");
            }
        }

        static void BlockedPickup(float crater,bool boxed=false,bool redirect=false,int stragglers=1)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true),17);
            var at=game.Map.Size.Center;
            var truck=game.StageCheck(1,Role.Hauler,at);
            var squad=game.StageCheck(1,Role.Line,at-Vector2.right*12);
            var riders=game.Groups[squad.Id];
            var carrier=game.Groups[truck.Id];
            var last=squad.People[5];
            int boarded=squad.People.Length-stragglers;
            for (int k=0;k<stragglers;k++)
                squad.People[boarded+k].Position=at-Vector2.right*52+Vector2.up*(3*k);
            Require(game.Board(riders,carrier)==null,"no pickup at rear step");
            var onward=at+Vector2.right*60;
            Require(game.Move(carrier,onward),"no onward move at the rear step");
            for (int i=0;i<390 && squad.People.Count(p=>p.Aboard)<boarded;i++) game.Tick();
            Require(!last.Aboard && squad.People.Count(p=>p.Aboard)==boarded,"missing last passenger");
            var gate=squad.Destination;
            // The ground at the step gives way while the last man is inbound.
            game.Map.Routes.Block(gate,crater,Travel.Foot);
            if (boxed) game.Map.Routes.Block(at,26,Travel.Wheel);
            var ordered=at+Vector2.right*30;
            // Waiting at the blocked step, the drive round and two men one after the other through the door take about forty seconds.
            // Only the outcome counts here.
            for (int i=0;i<1600 && squad.Riding==null && riders.Boarding!=null;i++)
            {
                game.Tick();
                if (!redirect || squad.PickupMove==0) continue;
                game.Map.Routes.Block(gate,crater,Travel.Foot,remove:true);
                Require(game.Move(carrier,ordered),"could not redirect the pickup");
                for (int j=0;j<500 && (squad.Pickup!=null || truck.Destination!=ordered);j++) game.Tick();
                Require(squad.Pickup==null && riders.Boarding==null && truck.Destination==ordered,
                    "pickup won over the driver's new order");
                return;
            }
            Require(!redirect,"truck did not try to meet the last passenger");
            if (!boxed)
                Require(squad.Riding==truck && (truck.Position==at)==(crater==1) && last.Doorway!=gate &&
                    Vector2.Distance(truck.Position,at)<=25,
                    $"last passenger missed pickup, gap {crater}: {squad.Response} {truck.Position} {last.Position}");
            else
            {
                Require(riders.Boarding==null && squad.Reply==OrderReply.Unreachable && truck.Position==at,
                    "unreachable pickup never released the order");
                Require(game.Move(riders,at-Vector2.right*40),"replacement order refused");
                for (int i=0;i<40;i++) game.Tick();
                Require(squad.LastOrder!=riders.Issued,"orders ran before the step was clear");
                game.Map.Routes.Block(gate,crater,Travel.Foot,remove:true);
                game.Map.Routes.Block(at,26,Travel.Wheel,remove:true);
                for (int i=0;i<300 && squad.LastOrder!=riders.Issued;i++) game.Tick();
                Require(squad.LastOrder==riders.Issued && squad.People.All(p=>!p.Aboard),"passengers ignored the new order");
            }
            Require(game.Wait(()=>truck.Destination==onward && truck.Position!=at,60),"blocked door lost the drive after pickup");
        }

        static void FallenPassenger(bool wreck)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,
                alderFaction:Faction.FreeTowns),17);
            var at=game.Map.Size.Center;
            var pickup=game.StageCheck(1,Role.Warden,at);
            var hull=pickup.Leader;
            var squad=game.StageCheck(1,Role.Line,at-Vector2.right*12);
            var riders=game.Groups[squad.Id];
            var truck=game.Groups[pickup.Id];
            Require(game.Board(riders,truck)==null,"pickup refused its squad");
            for (int i=0;i<600 && game.SeatsUsed(truck)==0;i++) game.Tick();
            Require(game.SeatsUsed(truck)==6 && game.Move(truck,at+Vector2.right*60),"pickup did not depart");
            for (int i=0;i<200 && (pickup.Position-at).sqrMagnitude<25;i++) game.Tick();
            var man=squad.People[0];
            int seat=man.Seat,post=pickup.CrewSize+seat;
            var hit=pickup.Position;
            Require(hit!=at && hull.CrewPresent(post),"missing passenger on the moving pickup");
            for (int i=0;i<3 && man.Health!=Condition.Unable;i++) hull.HitOpenSeat(post,game.Ticks,default);
            Require(man.Health==Condition.Unable && !hull.CrewPresent(post),"struck rider still exposed");
            man.Bleeding=man.AidDeadline-1;
            squad.NextReport=game.Ticks+1;
            game.Tick();
            Require(man.Health==Condition.Dead,"passenger did not bleed out");
            for (int i=0;i<100 && riders.Reports[0].Condition!=Condition.Dead;i++) game.Tick();
            Require(riders.Reports[0].Condition==Condition.Dead && riders.Present==5 && game.SeatsUsed(truck)==6,
                "roll call confused an occupied seat with a survivor");
            Require(pickup.Position!=hit && man.Position==pickup.Position && man.Aboard && man.Seat==seat &&
                hull.Bench[seat]==man && !hull.CrewPresent(post) && squad.Leader!=man,
                "dead passenger lost his place or remained a target");
            if (wreck)
            {
                hull.Wound(false,game.Ticks,damage:pickup.Durability);
                game.Tick();
                Require(hull.Velocity!=default && man.Aboard && man.Position==hull.Position,
                    "the sliding pickup left a passenger behind");
            }
            else Require(game.Unload(truck)==null,"pickup refused to unload");
            for (int i=0;i<600 && squad.Riding!=null;i++) game.Tick();
            Require(squad.Riding==null && !man.Aboard && man.Carrier==null && man.Seat<0 && hull.Bench[seat]==null &&
                !hull.Driver.Touches(man.Position) && (man.Position-pickup.Position).sqrMagnitude<100,
                "fallen passenger left in the road or under the hull");
        }

        static void InterruptPickup(int cause)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true),17);
            var at=game.Map.Size.Center;
            var truck=game.StageCheck(1,Role.Hauler,at);
            var squad=game.StageCheck(1,Role.Line,at-Vector2.right*12);
            var group=game.Groups[squad.Id];
            var carrier=game.Groups[truck.Id];
            Require(game.Board(group,carrier)==null,"no pickup");
            int aboard=0;
            for (int i=0;i<400 && (cause==3 ? squad.Riding==null : aboard<2);i++)
            {
                game.Tick();
                int n=0,occupied=0;
                foreach (var p in squad.People)
                {
                    var view=game.FriendlyMotion(group,p.Slot,1);
                    if (!p.Aboard) continue;
                    Require(view.CarrierKey==truck.Leader.Key && view.Seat>=0 && (occupied&(1<<view.Seat))==0,
                        "no bench or two riders in one place");
                    occupied|=1<<view.Seat;
                    ++n;
                }
                Require(n-aboard is 0 or 1 && (n==aboard || truck.Gate==truck.OpenTicks),"boarding skipped the gate");
                aboard=n;
            }
            Require(aboard==(cause==3 ? 6 : 2),"could not interrupt pickup");
            var goal=at+Vector2.up*24;
            if (cause==0) Require(game.Move(group,goal),"refused a replacement order at the door");
            else if (cause==1) Require(game.Move(carrier,goal) && game.Move(carrier,at+Vector2.right*30),"could not recall the truck");
            else
            {
                if (cause==3) squad.People[1].Health=Condition.Unable;
                truck.Leader.Wound(false,game.Ticks,damage:Profile.Durability(Role.Hauler));
            }
            for (int i=0;i<200;i++)
            {
                game.Tick();
                Require(truck.Gate==0 || truck.Position==at,"driver left while the gate was open");
                if (squad.Riding==null && squad.Pickup==null && group.Boarding==null && truck.Gate==0 &&
                    (cause!=0 || squad.LastOrder==group.Issued) && (cause!=1 || truck.Position!=at)) break;
            }
            Require(squad.Riding==null && squad.Pickup==null && group.Boarding==null &&
                squad.People.All(p=>p.Carrier==null && !p.Aboard && p.Seat<0),"stranded passenger "+cause);
            if (cause==0) Require(squad.Destination==goal && squad.LastOrder==group.Issued,"lost the replacement order");
            if (cause==1) Require(truck.Position!=at,"gate never released the driver");
            if (cause==3) Require(squad.People[1].Health==Condition.Unable &&
                !truck.Leader.Driver.Touches(squad.People[1].Position),"left a casualty under the wreck");
        }

        static void NationalFlights(Vale flat,Vector2 station)
        {
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                bool single=faction==Faction.FreeTowns;
                int price=single ? 600 : 750;
                var rules=new MatchRules(BattleMode.Conquest,supplies:price-1,versus:true,
                    alderFaction:faction,thornFaction:faction);
                var a=new Skirmish(flat,rules,17);
                var b=new Skirmish(flat,rules,17) { Viewer=-1 };
                foreach (var game in new[]{a,b})
                {
                    var f=game.Company;
                    Require(game.CallAir(f,0,station)!=null && !f.Air.Active && f.Supplies==price-1,
                        faction+" short call mutated the flight");
                    f.Supplies=price;
                    Require(game.CallAir(f,0,station)==null && f.Supplies==0 && game.CallAir(f,0,station)!=null,
                        faction+" air price or duplicate call");
                    for (int i=0;i<Sortie.Travel;i++) game.Tick();
                    Require(game.OrderStrike(f,1,game.Map.Size.StrikePointKey(station))==null,faction+" failed to strike");
                    for (int i=0;i<Sortie.Delay;i++) game.Tick();
                    Require(game.AllShells.Count==1 && (single ?
                        !f.Air.Active && f.Air.UntilReady(game.Ticks)==Sortie.Refit :
                        f.Air.OnStation(game.Ticks) && f.Air.Strike==AirStrike.Complete),
                        faction+" lost the feed or retained a spent aircraft");
                }
                Require(a.LanFingerprint()==b.LanFingerprint() && a.StateHash()==b.StateHash(),
                    faction+" air replay changed with the viewer");
            }
        }

        static string AirSupport()
        {
            var flat=CheckTerrain.Flat();
            var rules=new MatchRules(BattleMode.Conquest,supplies:Sortie.Price-1,versus:true);
            var a=new Skirmish(flat,rules,17) { Viewer=-1 };
            var b=new Skirmish(flat,rules,17);
            var station=new Vector2(320,200);
            NationalFlights(flat,station);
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
            foreach (var order in new[]{new BattleOrder(Request.Recruit,value:(int)Role.Workshop),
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
            district.Company.Supplies=district.Company.Aircraft.Price;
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
            armor.StageCheck(1,Role.Hauler,tank.Position+Vector2.right*24);
            for (int i=1;i<Sortie.Delay;i++) armor.Tick();
            Require(tank.Injuries==0,"tank already damaged before impact");
            armor.Tick();
            Require(armor.Own.Air.Strike==AirStrike.Complete && tank.Health==Condition.Dead &&
                nearbyTank.Mobile && !armor.HasAirContact(tank.Key),
                $"Hellfire damage to targeted and adjacent tanks: {tank.Injuries}, {nearbyTank.Injuries}");

            Require(armor.BattleEvents.Any(e=>e.Cause==BattleCause.AirStrike && e.Actor.Side==armor.Own.Side &&
                e.Actor.Unit==-1 && e.Kind==BattleOutcome.VehicleDestroyed && e.Victim.Key==tank.Key),"uncredited air strike");
            Require(tank.ImpactWeapon==Weapon.Launcher && tank.LoadedSideLoss,"a Hellfire left an unburnt hull");

            var edge=new Skirmish(flat,rules.With(supplies:Sortie.Price));
            var home=edge.Foe.Yard;
            var direction=(station-home).normalized;
            float radius=Skirmish.YardProtection(edge.Foe.Sites[0]);
            Dispatch(edge,home+direction*(radius+15));
            var guard=edge.StageCheck(-1,Role.Hauler,home+direction*(radius-5)).Leader;
            var border=new BattleOrder(Request.Strike,value:guard.Key){Ticket=edge.Own.Air.Ticket};
            Require(edge.HasAirContact(guard.Key) && border.Apply(edge).Error==Skirmish.YardNotice,
                "panning past the station reached a protected unit");
            var yard=new BattleOrder(Request.Strike,value:edge.Map.Size.StrikePointKey(guard.Position)){Ticket=edge.Own.Air.Ticket};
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

            void Interrupted(bool death,Faction faction=Faction.Union,bool wall=false)
            {
                var game=new Skirmish(flat,rules.With(supplies:Sortie.Price,alderFaction:faction));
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
                if (wall) game.Map.BlockSite(at-Vector2.up*8,3);
                else if (death) enemy.Health=Condition.Dead;
                else enemy.Position=station+Vector2.up*(Sortie.Radius+1);
                game.Tick();
                game.AirContacts(1,visible);
                Require(!visible.Exists(p=>p.Key==enemy.Key),"lost contact still drawn");
                if (faction==Faction.FreeTowns)
                    Require(!f.Air.Active && f.Air.UntilReady(game.Ticks)==Sortie.Refit,
                        "one-way flight survived a lost target");
                else Require(f.Air.Strike==AirStrike.Lost,"strike survived interruption");
                for (int i=0;i<Sortie.Delay;i++) game.Tick();
                Require(game.Shells.Count==0 && !order.Apply(game).Ok,"interrupted strike repeated");
            }
            Interrupted(false);
            Interrupted(false,wall:true);
            Interrupted(true);
            Interrupted(false,Faction.FreeTowns);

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
            Require(haze.VisibleSmoke(haze.Map.Smoke[0],air:true) && !visible.Exists(p=>p.Key==far.Key) &&
                !obscured.Apply(haze).Ok && !haze.OwnDesk.Contacts.ContainsKey(far.Key),
                "smoke revealed a Reaper target or leaked a field report");
            for (int i=0;i<Sortie.Duration-Sortie.Delay;i++) haze.Tick();
            Require(haze.HasAirContact(far.Key) && !obscured.Apply(haze).Ok && haze.Own.Air.Strike==AirStrike.Ready,
                "cleared view lost contact or accepted a strike too late");

            var house=haze.Map.Structures.Find(b=>b.Model=="PostOffice");
            var sentry=haze.StageCheck(-1,Role.Line,house.Door).Leader;
            sentry.Previous=sentry.Position=house.Door;
            Require(sentry.Hold(haze.Map,house,1),"sentry refused entry");
            for (int i=1;i<=300 && !sentry.AtPost;i++)
            {
                sentry.Step(haze.Map,haze.Ticks+i);
                if (sentry.Inside && !sentry.AtPost && !sentry.OnDeck)
                    Require(!haze.HasAirContact(sentry.Key),"aircraft saw inside a room");
            }
            Require(sentry.AtPost && !sentry.OnDeck,"missing window sentry");
            void Window(float distance,bool seen)
            {
                scout.Drone.DronePoint=haze.Own.Air.Station=sentry.Aperture+house.Facing(sentry.Post)*distance;
                haze.AirContacts(1,visible);
                Require(haze.DroneSees(scout,sentry)==seen && haze.HasAirContact(sentry.Key)==seen &&
                    visible.Exists(p=>p.Key==sentry.Key)==seen,"air views disagreed at window "+distance);
            }
            Window(-65,false);
            Window(65,true);
            sentry.Ducked=true;
            Window(65,false);
            var roofGuard=sentry.Team.People[1];
            roofGuard.Position=house.Center;
            haze.Own.Air.Station=house.Center;
            Require(roofGuard.LandOnRoof(haze.Map,haze.Ticks,house) && roofGuard.OnDeck &&
                haze.HasAirContact(roofGuard.Key),"clear roof hidden from aircraft");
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
                int pointKey=a.Map.Size.StrikePointKey(aim);
                Require(a.Map.Size.TryStrikePoint(pointKey,out var point) && point==aim &&
                    !a.Map.Size.TryStrikePoint(key,out _) && !a.HasAirContact(pointKey),"strike point and personnel key collided");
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
            // One order from the ground launches and flies there, on both sides alike.
            Send(task);
            Require(!unit.Scouting,"patrol skipped the launch");
            Advance(CheckStage.DroneUp);
            Require(unit.Scouting && pilots.DroneTask==Patrol.Hover && pilots.PatrolCenter==perch,"the grounded drone forgot its patrol");
            var crewStart=pilots.Position;
            var launch=pilots.DronePoint;
            Send(task);
            Require(pilots.DronePoint==launch && pilots.DroneTask==Patrol.Hover,"patrol teleported or lost hover");
            var bad=task;
            bad.Point=new Vector2(-1,station.y);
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
                    while (pilots.AwaitingOrder(unit) && a.Ticks<round.Explosion-1)
                    {
                        Require(pilots.DroneTask!=Patrol.Returning,"the drone turned back before its crew had heard");
                        Advance(1);
                    }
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
            Advance(CheckStage.DroneUp);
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
            Require(a.BattleEvents.Any(e=>e.Cause==BattleCause.Drone && e.Actor.Unit==pilots.Id &&
                e.Actor.Side==-1 && e.Victim.Key==tracked.Key && e.Seat>=0),"uncredited drone strike");
            Advance(Skirmish.DroneRefit-1);
            Require(!a.DronePose(unit,1,out _) && !unit.Scouting,"replacement arrived early");
            Advance(CheckStage.DroneUp);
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

        static void ArrivalOrders(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl,versus:true,supplies:300);
            foreach (int seed in new[]{17,43})
            foreach (var kind in new[]{Request.Move,Request.Garrison,Request.Unload,Request.DropOff})
            {
                var host=new Skirmish(vale,rules,seed);
                var peer=new Skirmish(vale,rules,seed){Viewer=-1};
                bool Same() => host.LanFingerprint()==peer.LanFingerprint() && host.StateHash()==peer.StateHash();
                void Send(BattleOrder order,bool accepted=true)
                {
                    var copy=Transfer(host,peer,order);
                    var receipt=order.Apply(host);
                    Require(receipt.Ok==accepted && (accepted ? !Same() : Same()) &&
                        copy.Apply(peer).Error==receipt.Error && Same(),
                        $"arrival {order.Kind} side {order.Side} seed {seed} / {receipt.Error}");
                }
                var house=host.Structures.First(b=>b.Holdable);
                var town=host.Towns[0];
                Vector2 Goal(int side) => seed==17 ? host.Map.Size.Center : town.BlockCenter(town.Keystone(side));
                foreach (int side in new[]{1,-1})
                {
                    var f=host.Of(side);
                    bool mounted=kind is Request.Unload or Request.DropOff;
                    var buy=BattleOrder.Recruit(Profile.Roster[(int)(mounted ? Role.IFV : Role.Line)],null,mounted:mounted);
                    buy.Side=side;
                    f.Personnel=peer.Of(side).Personnel=100;
                    f.Supplies=peer.Of(side).Supplies=seed==17 ? 2000 : 0;
                    Send(new(Request.Recruit,value:(int)Role.Line){Side=side});
                    var cancelled=new BattleOrder(Request.Move){Side=side,Ticket=f.Queue[0].Ticket,Point=Goal(side)};
                    Send(cancelled);
                    Send(buy);
                    var job=f.Queue[1];
                    Require(job.Waiting && job.Paid==(seed==17),"missing funded or unfunded follower");
                    Send(new(Request.HoldFire){Side=side,Ticket=job.Ticket});
                    Send(new(kind){Side=side,Ticket=job.Ticket,House=kind==Request.Garrison ? house : null,
                        Point=kind is Request.Move or Request.DropOff ? Goal(side) : default});
                    if (!mounted) Send(new(Request.Unload){Side=side,Ticket=job.Ticket},false);
                    Send(new(Request.Refund){Side=side,Ticket=cancelled.Ticket});
                    Send(cancelled,false);
                    Require(f.Queue.Single()==job && job.HoldFire,"promotion lost the waiting order");
                    if (!job.Paid) f.Supplies=peer.Of(side).Supplies=job.Cost;
                    job.Left=peer.Of(side).Queue.Single().Left=2;
                }
                host.Tick(); peer.Tick();
                Require(Same() && host.Armies.All(f=>f.Queue.Count==1),"early or divergent muster");
                host.Tick(); peer.Tick();
                var arrivals=host.Armies.Select(f=>host.Sections(f.Side).Single(s=>s.PurchaseTicket!=0)).ToArray();
                foreach (var team in arrivals)
                {
                    var group=host.Desk(team.Side).Units[team.Id];
                    Require(team.Company.Queue.Count==0 && team.HoldFire && group.Issued==1 && Same() && kind switch {
                        Request.Garrison=>group.Target==house.Id, Request.Unload=>group.Purpose==MovePurpose.Unload,
                        _=>group.Destination==Goal(team.Side) && (team.Drop!=null)==(kind==Request.DropOff)
                    },$"{kind} lost at muster / {team.Side} / {seed}");
                }
                int due=arrivals.Max(s=>host.Desk(s.Side).Units[s.Id].OrderDue);
                while (host.Ticks<=due) { host.Tick(); peer.Tick(); }
                foreach (var team in arrivals)
                {
                    Require(team.LastOrder==1 && team.HoldFire && Same(),$"{kind} not obeyed after radio delivery / {team.Side} / {seed}");
                    Send(new(Request.FireAtWill){Side=team.Side,Ticket=team.PurchaseTicket});
                    Require(!team.HoldFire,"late command missed the new unit");
                }
            }
        }

        static void DelayedMuster(Vale vale)
        {
            var rules=CheckStage.InTheYard(300);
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
            Commit(hire,"This outpost already has a runner");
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

        static void SurveySites()
        {
            var vale=CheckTerrain.Flat();
            // The two current surveys happen to mirror the first pair of bases.
            vale.homes[1]+=Vector2.left*29;
            (vale.homes[2],vale.homes[3])=(vale.homes[3],vale.homes[2]);
            vale.towns[0].x+=19;
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,teamCount:4));
            foreach (var force in game.Armies)
            {
                Require(force.Yard==vale.homes[MatchRules.IndexOf(force.Side)],"army moved away from its surveyed yard");
                float nearest=float.PositiveInfinity;
                foreach (var other in game.Armies)
                    if (other!=force) nearest=Mathf.Min(nearest,Vector2.Distance(other.Yard,force.Yard));
                Require(Vector2.Distance(game.Resident.Opponent(force).OpponentYard,force.Yard)==nearest,
                    "commander did not take its enemy from the surveyed yards");
            }
            Require(vale.WithArmies(3).Opposing(2)==1,"third army planned against an empty yard");
            Require(Vector2.Distance(game.Towns[0].Center,vale.towns[0].point)<=6,"town moved away from the survey");
            var original=Vale.Load();
            Require(original.homes[1]!=vale.homes[1] && original.towns[0].x!=vale.towns[0].x,
                "an edited survey leaked into the next game");
            var initial=game.LanFingerprint();
            game.Tick();
            var restart=new Skirmish(vale,game.Rules,game.MatchSeed,game.StartingGround);
            Require(restart.LanFingerprint()==initial,"reusing the starting survey changed the opening");
            restart.Tick();
            Require(restart.LanFingerprint()==game.LanFingerprint(),"the first tick inherited another match's state");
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
            // Every commander draws its own luck: the same in each copy of the match, another in the next match.
            var next=new Skirmish(vale,rules,18);
            var luck=new HashSet<uint>();
            foreach (var force in a.Armies)
            {
                uint draw=a.Resident.Opponent(force).DecisionState;
                Require(b.Resident.Opponent(force).DecisionState==draw && luck.Add(draw) &&
                    luck.Add(next.Resident.Opponent(force).DecisionState),"two commanders share their luck");
            }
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
                if (i==10)
                {
                    CheckFlint();
                    foreach (var game in peers)
                    {
                        game.Reclaim(-2);
                        var teams=game.Sections(-2);
                        Require(teams[0].OrderedStance==Stance.Prone && teams[1].SuppressionOrdered &&
                            !game.Sections(2)[unit.Id].HoldFire,"Flint did not recover its own orders alone");
                    }
                }
                if (i==20)
                    foreach (var game in peers)
                    {
                        game.Reclaim(2);
                        Require(game.Sections(2)[unit.Id].HoldFire,"Birch lost its hold-fire order");
                    }
                a.Tick();
                b.Tick();
                if (i==0) CheckFlint();
                Require(a.LanFingerprint()==b.LanFingerprint(),"four-army handover diverged");
            }
            foreach (var game in peers)
            {
                var squad=game.Sections(-2)[0];
                var enemy=game.Sections(2)[0].Leader;
                var mark=new Sighting(enemy,game.Ticks,"Observer");
                squad.DirectFire(game.Ticks,mark,advance:true);
                squad.Tempo=Tempo.Quiet;
                game.Handover(-2);
                Require(!squad.HasFireOrder && !squad.Stealth,"AI inherited the player's focus");
                game.Reclaim(-2);
                Require(squad.ForcedTarget?.Key==enemy.Key && squad.Pursuing && squad.Stealth,
                    "the returning player lost a live target");
                game.Handover(-2);
                enemy.Team.Safe=true;
                game.Reclaim(-2);
                Require(!squad.ForcedTarget.HasValue && !squad.Pursuing,"reclaimed a departed target");
                enemy.Team.Safe=false;
                squad.SuppressArea=new AreaFire { at=mark.Position, since=game.Ticks, steady=true };
                game.Handover(-2);
                game.Reclaim(-2);
                Require(squad.SuppressArea is { steady:true } area && area.at==mark.Position,
                    "return lost the suppression area or restarted its opening burst");
                game.Handover(-2);
                squad.Safe=true;
                game.Reclaim(-2);
                Require(squad.OnReturn==null && !squad.HasFireOrder && squad.OrderedStance==null,
                    "the return reissued orders to a departed squad");
                squad.Safe=false;
            }
            Require(a.LanFingerprint()==b.LanFingerprint(),"restored fire orders diverged");
            // Somebody drops out while his mortar is in position. It looks for work in the next step, before his commander has planned.
            var yard=a.Of(2).Yard;
            var mortar=a.StageCheck(2,Role.Mortar,yard+(a.Map.Size.Center-yard).normalized*150);
            for (int i=0;i<1200 && !(mortar.LaidAt>=0 && a.Ticks>mortar.LaidAt && a.Ticks%100==1);i++) a.Tick();
            Require(mortar.LaidAt>=0 && a.Ticks>mortar.LaidAt && mortar.CanFireMortar,"the mortar never got into position");
            a.Handover(2);
            mortar.NextMortar=0;
            a.Tick();
            Require(mortar.NextMortar>a.Ticks,"the mortar did not look for work");
            // His fire mission goes on under the new commander while its target is still in the reports, and only then.
            var target=mortar.Baseplate+(a.Map.Size.Center-yard).normalized*200;
            const int seen=1<<20;
            bool Fires(System.Action before)
            {
                a.Reclaim(2);
                a.Desk(2).Receive(new Sighting(seen,a.Ticks,"Scout",target,Vector2.down,Role.Line),a.Ticks);
                mortar.Lay=(target-mortar.Baseplate).normalized;
                var mission=mortar.Mission=new FireMission { Target=target, Rounds=3, Effect=true, Ordered=true };
                before();
                mortar.NextMortar=0;
                a.Tick();
                return mortar.Mission==mission;
            }
            void Moved() => a.Desk(2).Receive(new Sighting(seen,a.Ticks,"Scout",target+Vector2.up*60,Vector2.down,Role.Line),a.Ticks);
            Require(Fires(()=>a.Handover(2)),"a takeover stopped a mission whose target was still reported");
            for (int i=0;i<10;i++) a.Tick();
            Require(!Fires(()=>{ a.Tick(); Moved(); a.Handover(2); }),
                "the new commander fired at a place the enemy had left");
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
            foreach (var game in new[]{a,b}) game.Teams(-1)[red.Id].People[1].ResolveInjury(game.Map,true,1,game.Ticks,Vector2.right);
            Send(new(Request.Fetch,value:1) { Side=-1, Teams=new(){red}, Target=red });
            Require(a.Teams(-1)[red.Id].Fetch==a.Teams(-1)[red.Id].People[1],"nobody was sent to the wounded man");
            uint sent=a.LanFingerprint();
            a.Teams(-1)[red.Id].GoFetch(null,0);
            Require(a.LanFingerprint()!=sent,"a peer that forgot the wounded man passed");
            a.Teams(-1)[red.Id].GoFetch(a.Teams(-1)[red.Id].People[1],red.Issued);
            Require(Synced(),"the order to the wounded man did not come back");
            Reject(new(Request.Fetch,value:1) { Side=-1, Teams=new(){red}, Target=blue });
            Send(new(Request.Rally) { Side=-1, Point=goal });
            var dispatch=new BattleOrder(Request.Assign,truck) { Side=-1, Target=red, Source=home };
            Send(dispatch);
            Require(red.Issued>0 && a.Posture(red)==Stance.Crouch && a.Posture(blue)==null &&
                a.Rival.Rally.HasValue && a.Company.Rally==null &&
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
                a.ReportedTaken(a.Foe,0);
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

        // A fault in each half of the step, in every step and on both machines of a match: one man's way leads nowhere, and one who
        // rides in a truck hangs on a helicopter's rope. Each costs its own part of the step. The clock, the other player's order
        // and all that comes after a fault go on, both machines agree every second, and put right, both squads carry on. An order that
        // fails is refused. Where nobody is there to name a fault, as in every other check, it ends the run.
        static void CarryOn()
        {
            const int second=Production.TicksPerSecond;
            (Skirmish game,Section indoors,Section riders,Section truck,Section lost,Section other,Dictionary<string,int> faults)
                Machine(int viewer,bool named=true)
            {
                var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true),17) { Viewer=viewer };
                var house=game.Structures[0];
                var at=game.Map.Size.Center;
                var indoors=game.StageCheck(1,Role.Line,house.Door);
                var truck=game.StageCheck(1,Role.Hauler,at);
                var riders=game.StageCheck(1,Role.Line,at-Vector2.right*12);
                var lost=game.StageCheck(1,Role.Line,at+Vector2.up*40);
                var other=game.StageCheck(-1,Role.Line,at-Vector2.up*60);
                foreach (var team in new[] { indoors,riders,lost,other }) team.HoldFire=true;
                Require(game.Garrison(game.Groups[indoors.Id],house),"the house refused a squad");
                Require(game.Board(game.Groups[riders.Id],game.Groups[truck.Id])==null,"no pickup");
                bool Ready() => indoors.People.All(p=>p.AtPost) && riders.Riding==truck;
                for (int i=0;i<60*second && !Ready();i++) game.Tick();
                Require(Ready(),"the squads never took their places");
                var faults=new Dictionary<string,int>();
                if (named) game.Fault=(squad,part,error)=>
                {
                    string name=(squad==null ? "part " : squad==indoors ? "indoors " : squad.Call+" ")+error.GetType().Name;
                    faults[name]=faults.GetValueOrDefault(name)+1;
                };
                return (game,indoors,riders,truck,lost,other,faults);
            }
            static void Way(Section squad,params int[] course)
            {
                void Set(string name,object value) =>
                    typeof(Person).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(squad.People[1],value);
                Set("course",course);
                Set("step",0);
                Set("end",course.Length);
            }
            static void Rope(Section squad,bool on) => squad.People[1].Descent=on ? new RopeSlide(0,0,5,0,1) : null;

            var host=Machine(1);
            var guest=Machine(-1);
            var machines=new[] { host,guest };
            void Send(BattleOrder order)
            {
                var received=Transfer(host.game,guest.game,order);
                Require(order.Apply(host.game).Ok && received.Apply(guest.game).Ok,order.Kind+" refused");
            }
            void Play(int seconds,string when)
            {
                int clock=host.game.Ticks;
                for (int s=1;s<=seconds;s++)
                {
                    for (int t=0;t<second;t++) foreach (var m in machines) m.game.Tick();
                    Require(host.game.LanFingerprint()==guest.game.LanFingerprint(),$"two machines drifted apart {s} s {when}");
                }
                foreach (var m in machines) Require(m.game.Ticks==clock+seconds*second,"the clock stood still "+when);
            }

            foreach (var m in machines)
            {
                Way(m.indoors,9999);
                Rope(m.riders,true);
                foreach (var p in m.lost.People) p.Health=Condition.Dead;
            }
            Play(1,"after a fault");
            var goal=host.other.Position+Vector2.up*20;
            Send(new BattleOrder(Request.Move,host.game.Desk(-1).Units[host.other.Id]) { Side=-1,Point=goal });
            Play(39,"after a fault");
            foreach (var m in machines)
            {
                Require(m.faults.Count==2 && m.faults.GetValueOrDefault("indoors IndexOutOfRangeException")==40*second &&
                    m.faults.GetValueOrDefault("part NullReferenceException")==40*second,
                    "not the two staged faults in every step: "+string.Join(", ",m.faults.Select(f=>f.Key+" "+f.Value)));
                Require((m.other.Position-goal).magnitude<6,"a fault held up the other player's squad");
                Require(m.lost.Wiped,"what comes after a fault was left out");
                m.faults.Clear();
                Way(m.indoors);
                Rope(m.riders,false);
            }
            Send(new BattleOrder(Request.Move,host.game.Groups[host.indoors.Id]) { Point=host.game.Structures[0].Door+Vector2.down*40 });
            Send(new BattleOrder(Request.Unload,host.game.Groups[host.truck.Id]));
            Play(60,"after its end");
            foreach (var m in machines)
                Require(m.faults.Count==0 && m.riders.Riding==null && m.riders.People.All(p=>!p.Aboard) &&
                    m.indoors.People.All(p=>p.Building==null),"a squad did not recover from its fault");

            // An order that fails is refused on both machines, and the next one is carried out.
            var failing=new BattleOrder(Request.HoldFire) { Teams=new List<Group> { null } };
            foreach (var m in machines)
                Require(!failing.Apply(m.game).Ok && m.faults.Count==1 && m.faults.GetValueOrDefault("part NullReferenceException")==1,
                    "an order that failed was not refused and named");
            Send(new BattleOrder(Request.Move,host.game.Groups[host.indoors.Id]) { Point=host.indoors.Position+Vector2.down*20 });
            Play(5,"after an order that failed");

            foreach (bool first in new[] { true,false })
            {
                var alone=Machine(1,named:false);
                if (first) Way(alone.indoors,9999);
                else Rope(alone.riders,true);
                bool stopped=false;
                try { alone.game.Tick(); }
                catch (Exception error) when (error is IndexOutOfRangeException or NullReferenceException) { stopped=true; }
                Require(stopped,"a check went on over a fault");
            }
            bool refused=false;
            try { refused=!failing.Apply(Machine(1,named:false).game).Ok; }
            catch (NullReferenceException) { }
            Require(!refused,"a check went on over an order that failed");
        }

        const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static FieldInfo StateField(Type type,string name) => type.GetField(name,flags) ??
            type.GetField("<"+name+">k__BackingField",flags) ?? throw new MissingFieldException(type.FullName,name);

        static HashSet<FieldInfo> FingerprintExceptions()
        {
            var ignored=new HashSet<FieldInfo>();
            void Ignore<T>(string names)
            {
                foreach (var name in names.Split(' ')) ignored.Add(StateField(typeof(T),name));
            }

            // Existing owners move these reasons to LanLocal as their declarations move.
            Ignore<Skirmish>("guidePath trenchCourses drawnFire drawnSide column bends quote defenceBlocks plannedBlocks lineBlocks singleBuilder excavation dock dockRoute"); // Construction previews and route planning scratch.
            Ignore<Skirmish>("nextAudioId AllEmplacements LastShellContact mortarCells mortarReports"); // Shell reports and sound cues.
            Ignore<Skirmish>("CellWidth cells occupiedCells roadGrid separations Columns Rows sectors occupants nearbySides indexed"); // Spatial index and separation scratch.
            Ignore<Skirmish>("visibleAt visibleSide pictures"); // Sight index and views.
            Ignore<Skirmish>("AllShots AllGrenades countedLossTick"); // Picture history.
            Ignore<Skirmish>("reached weighed stretches screenPoints"); // One fire pass.
            Ignore<Skirmish>("contactLine frontageCover clickCover clickStreet clickRound clickPosts clickWidth clickAsked faced walks bystanders formation placed fitting claims anchors nearest marchPlan previewPlan marchCover choosing"); // Formation planning buffers.
            Ignore<Skirmish>("trenchPaths postSearch reservedLine postWalk postOptionsAt postOptions watchRoll lineEnds staffAccess centerline bypass"); // Layout search and trench path caches.
            Ignore<Skirmish>("assaultThreats suppressionSurvey trenchGuard guardPosts manning manningPosts diggers freshCasualties"); // Orders and casualty scratch within one tick.
            Ignore<Skirmish>("Viewer OpeningCount stagedEncounter WalkingSample Fault"); // Local viewer, diagnostics and editor fixtures.
            Ignore<Skirmish>("drawn turns"); // Force order from seed and yards.
            Ignore<Skirmish>("controlCost yardSupport changes"); // Terrain tables and debrief.
            Ignore<Skirmish>("vehicles aloft"); // Reverse index of vehicles.
            Ignore<Skirmish>("dives strikeContacts surveys"); // One air or sight pass.
            Ignore<Skirmish>("battleEvents"); // After-action history.
            Ignore<Skirmish>("stormThreats aboard"); // Selection scratch.
            Ignore<Assignment>("Excavating Helpers Bucket Drivers Hands"); // Work crew totals recomputed in Orders before each build step.
            Ignore<Face>("Rate"); // The same for one stretch.
            Ignore<RoadUser>("vehicle Alliance Half"); // Fixed owner, alliance and chassis.
            Ignore<RoadUser>("Bystanders PairHead TrafficIndex"); // Traffic index rebuilt before use.
            Ignore<RoadUser>("Forward Facing Target Pace Speed crossingLimit Moving map eyeAt"); // Derived by Begin from the road and vehicle.
            Ignore<RoadUser>("AboutToTurn CornerStop SideLook LetsOut Departing warning"); // Single traffic pass.
            Ignore<SupplyLine>("Truck"); // The squad which owns this order.
            Ignore<SupplyLine>("Why"); // Map caption.
            Ignore<Person>("Name ReportName PersonalPace Temper"); // Roster, squad and slot.
            Ignore<Section>("Alliance Call Luck"); // Match rules, seat, seed and squad number.
            Ignore<Force>("Alliance Size Yard"); // Rules and district.
            Ignore<Group>("Call Number Party Side"); // Fixed dispatch identity.
            Ignore<CommandPost>("size"); // District.
            Ignore<Commander>("ahead facing gate middle rearTown seat seed side"); // Seed, starting yard and district.
            Ignore<Radio>("camp"); // Starting yard.
            Ignore<Structure>("TwoStorey Center cos sin Variant Yaw"); // Fixed model and placement.
            Ignore<Person>("Member"); // Fixed by the roster.
            Ignore<Person>("Bench"); // Reverse index of passenger Carrier and Seat.
            Ignore<Person>("PreviousTurret PreviousCrewPositions displayed"); // Interpolation.
            Ignore<Person>("FlinchTick StartleTick HeadImpact LimbLoss ImpactWeapon Blast LoadedSideLoss EjectedFireUntil InterceptTick InterceptFrom"); // Hit animation.
            Ignore<Person>("saved woundedBy ErrandProblem Medbay CriticalCare"); // Debrief, runner caption and patient display.
            Ignore<Person>("sightBlockers directReport"); // Sight lookup and immutable copy of Seen.
            Ignore<Person>("openGround openMask surveyedAt surveyRevision"); // Trench view cached by position and map revision.
            Ignore<Person>("laneTick laneRevision laneAim laneEnd laneGround tailCursor tail bypass"); // Route cache and temporary detour buffer.
            Ignore<Person>("NextHull NextInSector Neighbor FallenNearby WreckContact Blocker hull HullGap severalHulls"); // Rebuilt spatial lists.
            Ignore<Person>("Steering Headway FootStride InPassage Leg Lag MarchSide MarchLimit MarchPace Marching LineTurn rushing"); // This step's formation pass.
            Ignore<Person>("CrossingFront shoulder shoulderError shoulderTime stopShort LandedAt"); // Recomputed before the next step.
            Ignore<Person>("WatchSection Watched firingAtStart LastBlast manGun"); // Scratch within a watch or firing pass.
            Ignore<Section>("Field Company Stats Vehicle"); // Fixed world, owner and equipment lookup.
            Ignore<Section>("History response WatchStart"); // Debrief, reply text and map cues.
            Ignore<Section>("GateStep"); // Animation.
            Ignore<Section>("marchTick TrenchPaths"); // Tick stamp and path search cache.
            Ignore<Section>("Shield Preparing GateRequest Awaited"); // Formation and door requests within a tick.
            Ignore<Person>("onRubble"); // The heap under him, from his place and the time.
            Ignore<OrderDetails>("Place Watch"); // Wording for the reply and the map.
            Ignore<Group>("Stats"); // Fixed profile.
            Ignore<Group>("privateReports SpareReports"); // Ownership and buffer reuse.
            Ignore<Group>("ReceivedAt Course CourseRevision CourseReview CourseCost CourseFire Feedback GarrisonName CaptionAt ArrivalReported IncomingAt prefix subject activity"); // Link display, map lines and captions.
            Ignore<Group>("Service fallen"); // After-action records.
            Ignore<Force>("Enlisted mineCells"); // Call numbering and spatial index of MarkedFields.
            Ignore<Force>("Known"); // Sight lines and tables worked out from the desk's own reports.
            Ignore<Force>("Turn"); // Follows from the seed and the yards.
            Ignore<Site>("Name CoverIndex"); // Label and index into generated scenery.
            Ignore<Structure>("Name Plan shell Desert fallen Heap Furnishing Floor Foundation Radius Doorway"); // Fixed district and model data.
            Ignore<Structure>("places outlooks paths openings portCount half gunRest entrances stopped marked links coursed floors"); // Geometry and ways rebuilt from model and damage.
            Ignore<Structure>("halls pieces middles covered corners aside beside overlooked searched floored climbs"); // The floors in pieces and what can be seen from each, from the same.
            Ignore<Structure>("holders"); // Reverse index of Person.Building and Post.
            Ignore<Structure>("fracturedWalls fracturedFloors openPosts mappedStage mappedOrigin FractureRevision SightMap"); // Damage and visibility caches.
            Ignore<Structure>("drawn Repaired altered"); // Visual effects.
            Ignore<Structure>("watch preview stack stacked"); // Window surveys and approach previews.
            Ignore<Radio>("game desk"); // Fixed endpoints.
            Ignore<Radio>("now nextDue arrived"); // Match clock, minimum due time and current delivery batch.
            Ignore<Radio>("spare reportBuffers FreshArrays FreshSlots ReportsSent"); // Pools and allocation counters.
            Ignore<CommandPost>("Ally"); // Follows from the rules.
            Ignore<CommandPost>("Notice Reported Net Log dispatchSerial fireCalls WhiteFlags"); // Notifications and radio captions.
            Ignore<CommandPost>("siteByPosition oldestWitness nextMarkerReview expired"); // Indices, review hints and expiry scratch.
            Ignore<Commander>("own map buildings towns"); // Fixed inputs from the match and district.
            Ignore<Commander>("patrol"); // Follows from the district and the rival.
            Ignore<Commander>("picture"); // Probed by itself.
            Ignore<Commander.Picture>("own buildings map"); // Fixed inputs from the match and district.
            Ignore<Commander.Picture>("Desk Now"); // Bound before each review.
            Ignore<Commander.Picture>("overlooking overlooked"); // Cached map queries.
            Ignore<Commander.Picture>("Heavy"); // His side's own file, hashed with its reports.
            Ignore<HeavyWeapons>("game own"); // Fixed inputs from the match.
            Ignore<Commander>("HeldGround Hulls DropClear"); // Bound from the match before each review.
            Ignore<Commander>("decision hostile approachesOnMap sampled indexedBuildings"); // Cached map queries.
            Ignore<Commander>("barrages"); // Recomputable shots on the fixed survey.
            Ignore<Commander>("Orders Ambushes captions Attacks"); // Already issued orders and debrief.
            Ignore<Commander>("claimed roster placing fortifying"); // Cleared before planning or construction.
            Ignore<Commander>("fieldPatients fieldShortages requests responders assigned available answering armour posted hunters escorted escortDelays duelDelays escortRoad homeward"); // Rebuilt at each relevant review.
            Ignore<Commander>("activeGuns firingLines raidTargets retreatClouds mortarWarnings watchPosts skyPosts"); // Candidate lists for one decision.
            Ignore<Commander>("townApproaches reportedTown reportedVehicle"); // Recounted from town reports.
            Ignore<Commander>("views"); // One for each town of the match, probed by itself.
            Ignore<Commander>("townPlan placed leaving"); // The plan for the towns, made anew at every review.
            Ignore<Commander.TownView>("Buildings Report Challenged Needed Seen Known Against Unseen Exposed Arrivals Guard Taken Relief"); // Recounted or planned anew at every review.
            ignored.Add(StateField(typeof(Radio).GetNestedType("Message",flags),"Reporter")); // Unit name on the contact log.
            return ignored;
        }

        // Temporary inventory of records still awaiting a live example. Remove entries as they
        // gain probes. Closing a record cannot make room for an unrelated field on another.
        static void CheckOpen(Dictionary<Type,FieldInfo[]> open)
        {
            var limits=new Dictionary<string,int>();
            void Left(int count,string names)
            {
                foreach (string name in names.Split(' ')) limits.Add(name,count);
            }
            Left(0,"CraterBed+Page FieldSize IStrongpoint");
            Left(1,"Routes+Solid Sighting+Snapshot Skirmish+Witnesses");
            Left(2,"Battlefield+SightHint Skirmish+PhoneEnd Town+Sight");
            Left(3,"CraterBed+Hole Person+Evasion Routes+FootLink StructureFire TurnStroke Vale+Place");
            Left(4,"AssaultPlan+Support Grenade+Leg ParachuteFlare Person+Shift PersonalKit PostRoster Posture+Pivot RoadSample "+
                "Routes+SearchHeap+Node ShotPath+Course Structure+WallHit TrenchBanks+Step");
            Left(5,"Battlefield+SightCell CraterBed MedbayReport Routes+SearchHeap Routes+Strip TrenchBanks+Batch");
            Left(6,"Commander+Request RoadGrid");
            Left(7,"AreaFire Routes+WallSpan Sortie TrafficCall TrenchBanks+Line TrenchBanks+Sack VehicleClaim WallBox");
            Left(8,"EntryReport KnownFire+Gun StaffRequest TrenchHub Vale+Prop");
            Left(9,"Skirmish+Tow Town+BlockState TurnSearch+Pose");
            Left(10,"FireMission HitSource Skirmish+Crew");
            Left(11,"Battlefield+Scenery Sighting TrenchBanks");
            Left(12,"Battlefield+SightLine Grenade SmokeCloud TrenchBanks+Cut");
            Left(13,"KnownFire+View Operation StreetMarch");
            Left(14,"ControlHistory CoverMesh TurnSearch");
            Left(15,"RopeSlide Vale");
            Left(16,"BridgeSpan");
            Left(17,"AssaultPlan MatchRules Routes+Pieces");
            Left(19,"DeliverySchedule");
            Left(24,"KnownFire");
            Left(25,"Town");
            Left(30,"Routes+Frontier");
            Left(31,"RollCall");
            Left(38,"Shot");
            Left(66,"PersonReport Routes");
            Left(68,"Battlefield");
            foreach (var (type,fields) in open)
            {
                var name=type.FullName.Replace("Siltline.","");
                if (limits.TryGetValue(name,out int limit) && fields.Length<=limit) continue;
                throw new InvalidOperationException("Missing LAN example for "+name+": "+
                    string.Join(", ",fields.Select(f=>name+"."+f.Name)));
            }
        }

        // The row is shared. Which row a squad or an order uses is still battle state.
        static System.Action FixedRows(HashSet<Type> rows,ICollection<Type> open,List<object> examples)
        {
            var checks=new List<System.Action>();
            var seen=new HashSet<object>();
            void Remember(object value,string path)
            {
                if (value==null || !seen.Add(value)) return;
                if (value is System.Collections.IList list)
                {
                    var items=list.Cast<object>().ToArray();
                    checks.Add(()=>Require(list.Cast<object>().SequenceEqual(items),"table changed: "+path));
                    foreach (var item in items) Remember(item,path);
                    return;
                }
                var type=value.GetType();
                if (type.Assembly!=typeof(Skirmish).Assembly || type.IsEnum) return;
                foreach (var field in type.GetFields(flags))
                {
                    string name=type.Name+"."+field.Name;
                    object before=field.GetValue(value);
                    if (!field.IsInitOnly) checks.Add(()=>Require(Equals(before,field.GetValue(value)),"row changed: "+name));
                    Remember(before,name);
                }
            }

            // Matches share the survey records. Opening a house must leave its outline and yard intact.
            var city=Vale.Load(District.Fallujah);
            var yard=city.yards.First(y=>y.gate>=0);
            Remember(yard,nameof(YardSurvey));
            Remember(city.houses[yard.house],nameof(HouseSurvey));
            city.City()[yard.house].Open();
            checks.ForEach(check=>check());

            foreach (var owner in typeof(Skirmish).Assembly.GetTypes())
            foreach (var table in owner.GetFields(BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
            {
                if (!table.IsInitOnly) continue;
                var t=table.FieldType;
                var row=t.IsArray ? t.GetElementType() :
                    t.IsGenericType && t.GetGenericTypeDefinition()==typeof(IReadOnlyList<>) ? t.GetGenericArguments()[0] :
                    t==owner ? t : null;
                if (row==null || !open.Contains(row) || !row.IsSealed || !row.IsClass || owner.ContainsGenericParameters ||
                    row.GetConstructors().Length!=0 || row.GetFields(flags).Any(f=>!f.IsPrivate && !f.IsInitOnly) ||
                    row.GetProperties(flags).Any(p=>p.SetMethod is { IsPrivate:false })) continue;
                object value=table.GetValue(null);
                if (value==null || t!=row && value is not System.Collections.IList { Count:>0 }) continue;
                Remember(value,owner.Name+"."+table.Name);
                rows.Add(row);
            }
            // A static default does not make separately constructed instances into catalogue rows.
            foreach (var owner in examples)
            foreach (var field in owner.GetType().GetFields(flags))
                if (rows.Contains(field.FieldType) && field.GetValue(owner) is { } row && !seen.Contains(row))
                    rows.Remove(field.FieldType);
            return ()=>checks.ForEach(check=>check());
        }

        static string FingerprintFields(Vale vale,out System.Action checkRows)
        {
            static FieldInfo Field(object owner,string name) => StateField(owner.GetType(),name);
            static void Set(object owner,string name,object value) => Field(owner,name).SetValue(owner,value);

            // Load the models of all four armies before checking shared catalogue rows.
            var game=new Skirmish(vale,new MatchRules(BattleMode.TownControl,teamCount:4,aiMask:15,
                birchFaction:Faction.China,flintFaction:Faction.FreeTowns),17);
            game.Tick();
            var force=game.Rival;
            var desk=game.Desk(force.Side);
            var ai=game.Resident;
            var radio=game.RadioFor(force.Side);
            var team=game.Sections(force.Side)[0];
            var group=desk.Units[0];
            var man=team.Leader;
            var other=team.People[1];
            var home=force.Sites[0];
            var house=game.Map.Structures.First(b=>b.Shell!=null && !b.Collapsed);
            var at=home.Position+Vector2.right;
            var truck=game.Sections(force.Side).First(s=>s.Role==Role.Hauler);
            var hauler=desk.Units[truck.Id];
            var hull=game.StageCheck(force.Side,Role.IFV,at);
            var drone=game.StageCheck(force.Side,Role.Drone,at);
            var tube=game.StageCheck(force.Side,Role.Mortar,at);
            var scout=game.StageCheck(force.Side,Role.Scout,at);
            var raiders=game.StageCheck(force.Side,Role.Specialist,at);
            var pad=game.Prebuild(force,Works.Helipad);
            Require(pad!=null,"no helipad for the flight fingerprint");
            var helicopter=game.StageCheck(force.Side,Role.BlackHawk,pad.Position);
            var order=new Assignment();
            var face=new Face { To=3, Hand=man };
            order.Faces.Add(face);
            force.Works.Add(order);
            var report=new Sighting(other,game.Ticks,"Observer");
            var wall=new Routes.WallSpan(1,at,home.Position,1,1,default,false);
            var link=new Routes.FootLink(wall,at,home.Position);
            var driver=new RoadUser(truck.Leader);
            var line=new SupplyLine(hauler,home,null,group,true);
            var packet=new RollCall(team,game.Ticks);
            var status=new PersonReport(other,game.Ticks);
            object wheels=default(WheelSteer), turn=default(PlannedTurn);
            Set(wheels,"Rack",4f);
            Set(turn,"strokes",new List<TurnStroke> { new(2,1,true) });
            // One different value per type. Collections need real keys and references into this match.
            var samples=new object[] {
                "Bunker", ai, wheels, turn, new List<Person> { other }, new List<Section> { truck }, new BridgeWork { Ticket=1 },
                new Dictionary<int,(Vector2,bool)> { [0]=(at,true) }, new Dictionary<int,(int,bool)> { [0]=(3,true) },
                new List<string> { "Bunker" }, new Skirmish.FieldTrip { Ticket=1 },
                new DeliverySchedule(home.Position) { Fleet=2 }, new List<Skirmish.Minefield> { new() }, new Skirmish.Minefield { Id=7 },
                at, (at,true), (at,OwnStep.Look), at.World(2), other, truck, hauler, home, house, order, report, new Sighting.Snapshot(report),
                link, driver, new TrafficCall(man,driver,2), line, packet, status, new EntryReport(house.Id,1,true,1), new AssaultPlan(),
                new StaffRequest(Role.Line,2), new Raid(other.Team,2,false,2), new StructureFire(), new FireMission(),
                new Sortie { Ticket=1 }, new VehicleCrew { SmokeSpent=1 }, new Magazine { Loaded=1 },
                new RopeSlide(game.Ticks,1,Laws.RopeHeight,0,1),
                new OrderDetails { OrderedAt=10 }, new PersonalKit(default,Special.Smoke,true),
                new Person.Shift(Stance.Prone), new Person.Evasion(Stance.Crouch,5,Vector2.right), new Person.SightMemory { NextLook=42 },
                new StreetMarch { Next=1 }, new AreaFire { at=at }, FloorSet.One(1), new CrewReaction { NextMove=42 }, new SquadAnswer { From=Vector2.right }, new GunDrive { Speed=42 }, new MountState[] { new() { Ammo=9 } },
                new PersonReport[] { status }, new Vector2[] { at }, new int[] { 5,4,3 },
                new List<Vector2> { at }, new List<(Vector2,Vector2)> { (at,at) }, new List<TurnStroke> { new(4,-1,true) }, new[] { (at,at) }, new List<(Person,int,int)> { (other,other.Injuries,90) },
                new List<Structure.WallHit> { default }, new List<Operation> { new() },
                new List<Site> { home,home }, new List<Assignment>(), new List<Face>(), new List<(float,float,int)> { (1,2,3) }, new List<Production> { new(force,home) },
                new List<VehicleClaim> { new() { Squad=group,Hull=hull.Leader } },
                new List<Skirmish.PhoneLine> { new(new(home),new(house)) }, new Skirmish.PhoneEnd(pad),
                new HashSet<int> { 0,game.Sections(1)[0].Leader.Key }, new Dictionary<int,int> { [0]=40 },
                new Dictionary<int,Vector2> { [0]=at }, new Dictionary<int,(Vector2,float)> { [0]=(at,40) }, new Dictionary<Vector2,(int,bool)> { [at]=(40,true) },
                new Dictionary<int,Sighting> { [0]=report },
                new Dictionary<Works,(Vector2,int)> { [Works.Trench]=(at,40) },
                new Commander.Errand { tick=1 }, (at,40), (1,2f,3,4,5),
                new List<Sighting> { report }, new List<(int,int)> { (1,40) }, new List<(int,int,int)> { (1,2,40) },
                (home,at), (at,at), (3,4), (3,4,5), (true,at), (at.World(2),at.World(1),40), (0,0,0,false,true),
                (0,0,3,home,""), (scout.LastOrder,2,at), (other,2),
                new Queue<(int,int,Vector2[])>(new[] { (1,2,new[] { at }) }),
                new List<Group>(desk.Units) { group }, new Person[] { other }, new System.Action(()=>{})
            }.ToDictionary(x=>x.GetType());
            var ignored=FingerprintExceptions();
            var fields=new HashSet<FieldInfo>();
            var covered=new HashSet<FieldInfo>();
            var liveExamples=new List<object>();
            static string Key(FieldInfo field) => field.ReflectedType.FullName+"."+field.Name;
            static bool Local(FieldInfo field)
            {
                if (field.GetCustomAttribute<LanLocalAttribute>() is not { } local) return false;
                Require(!string.IsNullOrWhiteSpace(local.Reason),"unexplained exclusion "+Key(field));
                return true;
            }
            void Register(Type type)
            {
                foreach (var field in type.GetFields(flags))
                    if (fields.Add(field) && Local(field)) ignored.Add(field);
            }
            // Discover empty queues too. Forgetting the entire example must fail by field name.
            foreach (var type in typeof(Skirmish).Assembly.GetTypes())
                if (type.IsDefined(typeof(LanStateAttribute),false)) Register(type);

            // A field can be dormant on one example (a foot soldier has no turret).
            // It has to move the real wire hash on at least one of them, then restore it.
            void Probe(object owner,Skirmish match=null,Action<object> store=null)
            {
                match??=game;
                liveExamples.Add(owner);
                var type=owner.GetType();
                Register(type);
                foreach (var field in type.GetFields(flags))
                {
                    if (ignored.Contains(field) || covered.Contains(field)) continue;
                    var t=field.FieldType;
                    string key=Key(field);
                    var old=field.GetValue(owner);
                    t=Nullable.GetUnderlyingType(t) ?? t;
                    object value;
                    if (t==typeof(int)) value=(int?)old==2 ? 3 : 2;
                    else if (t==typeof(bool)) value=!(bool)old;
                    else if (t==typeof(float)) value=(float)old==12 ? 13f : 12f;
                    else if (t==typeof(double)) value=(double?)old==.5 ? .75 : .5;
                    else if (t==typeof(uint)) value=42u;
                    else if (t==typeof(ulong)) value=42ul;
                    else if (t==typeof(byte)) value=(byte)1;
                    else if (t.IsEnum) value=Enum.ToObject(t,Convert.ToInt32(old)==0 ? 1 : 0);
                    else if (!samples.TryGetValue(t,out value)) continue;
                    uint before=match.LanFingerprint();
                    try
                    {
                        field.SetValue(owner,value);
                        store?.Invoke(owner);
                        if (match.LanFingerprint()!=before) covered.Add(field);
                    }
                    catch (Exception e) { throw new InvalidOperationException(key+" "+e.Message,e); }
                    finally { field.SetValue(owner,old); store?.Invoke(owner); }
                    Require(match.LanFingerprint()==before,key+" did not restore");
                }
            }

            var attacks=(List<AssaultPlan>)Field(game,"assaults").GetValue(game);
            var wave=new AssaultPlan { Runners=group, Target=house, Pressure=Array.Empty<(Vector3,float,bool)>() };
            attacks.Add(wave);
            samples[typeof(IStrongpoint)]=game.Structures.First(b=>b!=house);
            samples[typeof(List<(Group,int)>)]=new List<(Group,int)>{(hauler,hauler.Issued)};
            samples[typeof(List<AssaultPlan.Support>)]=new List<AssaultPlan.Support>{new(){Unit=hauler}};
            samples[wave.Pressure.GetType()]=new (Vector3,float,bool)[1];
            Probe(game.Map.Size,store:value=>Set(game.Map,"Size",value));
            Probe(wave);
            attacks.Remove(wave);
            var cuts=game.Map.Cuts;
            cuts.Add(new(home.Position,home.Position+Vector2.up,1,1));
            Probe(cuts[^1],store:value=>cuts[^1]=(Battlefield.Excavation)value);
            var gaps=game.Map.YardGaps;
            gaps.Add(new(1,Vector2.one,Vector2.one*2,Vector2.up,3));
            Probe(gaps[^1],store:value=>gaps[^1]=(Battlefield.YardGap)value);
            gaps.RemoveAt(gaps.Count-1);
            cuts.RemoveAt(cuts.Count-1);

            // Open the paths for light, surrender and contested doors.
            Set(game.Mines,"last",1);
            game.Flares.Add(default);
            game.Sections(1)[0].Surrendered=true;
            var work=new Skirmish.FieldWork();
            game.Engineering.Jobs.Add(work);
            samples.Add(work.Fence.GetType(),(Works.Trench,at,home.Position,force.Side));
            Probe(work);
            var salvage=new Skirmish.SalvageJob { Unit=group, Hand=man, Wreck=hull.Leader };
            game.Salvage.Jobs.Add(salvage);
            Probe(salvage);
            Probe(face);
            var equipment=new FieldEquipment();
            game.Deployed.All.Add(equipment);
            Probe(equipment);
            var mine=new Skirmish.Minefield { Id=1 };
            game.Mines.All.Add(mine);
            force.MarkedFields.Add(mine);
            samples[typeof(int[])]=new[] { 5,4,3,2 };
            Probe(mine);
            var travelling=(System.Collections.IList)Field(game,"travelling").GetValue(game);
            object round=Activator.CreateInstance(typeof(Skirmish).GetNestedType("Flight",flags));
            int index=travelling.Add(round);
            object shot=default(Shot);
            Set(shot,"Tick",game.Ticks+1);
            samples.Add(typeof(Shot),shot);
            Probe(round,store:value=>travelling[index]=value);

            Probe(force); Probe(home); Probe(pad); Probe(desk); Probe(house);
            var purchase=new Production(force,pad) { Role=Role.Line };
            samples[typeof(Profile)]=Profile.Roster[(int)Role.IFV];
            force.Queue.Add(purchase);
            Probe(purchase);
            force.Queue.Remove(purchase);

            // Halted on the last run of an attack, so that everything about an order counts.
            var accepted=team.Accepted;
            team.Accepted.Pause=OrderPause.UnderFire;
            team.Accepted.Entry=at+Vector2.up;
            var wording=samples[typeof(string)];
            samples[typeof(string)]=Commander.TakeVehicle;
            Probe(team.Accepted,store:value=>team.Accepted=(OrderDetails)value);
            samples[typeof(string)]=wording;
            team.Accepted=accepted;
            Set(house,"Raid",new Raid(team,game.Ticks,false,2));
            house.Raid.Men.Add(man);
            // A squad that was driven off.
            var repelled=new List<(Section,int,bool)>{(team,1,false)};
            Set(house,"repelled",repelled);
            uint drivenOff=game.LanFingerprint();
            var opposite=game.Sections(-team.Side)[team.Id];
            Require(opposite.Id==team.Id,"entry needs two squads with the same number");
            repelled[0]=(opposite,1,false);
            Require(game.LanFingerprint()!=drivenOff,"Structure.repelled lost the squad side");
            repelled[0]=(team,1,false);
            house.Raid.Squads[0]=opposite;
            Require(game.LanFingerprint()!=drivenOff,"Raid.Squads lost the squad side");
            house.Raid.Squads[0]=team;
            samples[typeof(List<(Section,int,bool)>)]=new List<(Section,int,bool)>();
            Probe(house); Probe(house.Raid);
            Probe(house.Raid.Unseen,store:value=>house.Raid.Unseen=(FloorSet)value);
            var nest=new Structure(game.Map.Structures.Count,"MGNest","Pit",at,0,2,game.Map.Routes);
            game.Map.Structures.Add(nest);
            Probe(nest);
            var conquest=new Skirmish(vale,new MatchRules(BattleMode.Conquest),17);
            Probe(conquest.Rival,conquest);
            var gap=conquest.Bridges[1];
            var machine=conquest.StageCheck(1,Role.Mole,gap.A-gap.Axis*8);
            var crew=conquest.Groups[machine.Id];
            machine.Company.Supplies=300;
            string problem=conquest.FieldOrder(crew,FieldOp.Bridge,gap.Center,true,crew.Issued);
            Require(problem==null,"bridge order failed: "+problem);
            samples.Add(typeof(BridgeSpan),conquest.Bridges[0]);
            Probe(machine.BridgeWork,conquest);

            var holdout=new Skirmish(vale,new MatchRules(BattleMode.Holdout),17);
            Probe(holdout.Company,holdout);
            group.Trip=new Skirmish.FieldTrip();
            Probe(group.Trip);
            group.Trip=null;

            Set(team,"nextCall",new TrafficCall(other,driver,game.Ticks));
            team.MarchOrder=team.LastOrder;
            (team.Opener,team.OpenBy)=(team.Leader,game.Ticks+1);
            team.RiskField=1;
            group.Issued=team.LastReceived+1;
            group.ReportedPosts=new[] { home.Position };
            drone.Drone.PatrolAfter=5;
            drone.Drone.Flight=1;
            drone.Drone.OrbitStart=1;
            drone.Drone.BreakAt=2;
            desk.Units[drone.Id].FlightState=DroneState.Diving;
            drone.Drone.Given=Patrol.Hover;
            samples.Add(typeof(Skirmish.ScoutDrone),new Skirmish.ScoutDrone());
            Probe(drone.Drone);
            // The stop a driver holds while his passengers wait for their own orders.
            var dropping=new PassengerStop { Order=1, Point=at+Vector2.right };
            samples.Add(typeof(PassengerStop),dropping);
            var departure=new PassengerDeparture();
            samples.Add(typeof(PassengerDeparture),departure);
            // What a helicopter is told to do after its present order.
            var leg=new FlightLeg();
            samples.Add(typeof(FlightLeg),leg);
            samples.Add(typeof(List<FlightLeg>),new List<FlightLeg> { leg });
            samples[typeof(List<(Group,int,Vector2)>)]=new List<(Group,int,Vector2)> { (group,1,at) };
            samples[typeof(List<(Group,int)>)]=new List<(Group,int)> { (group,0) };
            foreach (var s in new[] {team,truck,drone,tube,hull,scout,raiders})
            {
                Probe(s);
                Probe(desk.Units[s.Id]);
            }

            samples[typeof(Section.PlayerOrders)]=new Section.PlayerOrders(team);
            Probe(team);
            team.OnReturn=new Section.PlayerOrders(team);
            Probe(team.OnReturn);
            team.OnReturn=null;
            team.GoFetch(other,1);
            Probe(team);
            team.GoFetch(null,0);
            team.Landings=new[] { at };
            team.WatchNext=1;
            // Focus and Attack differ in pursuit only while they share a live target.
            team.ForcedTarget=new Sighting(opposite.Leader,game.Ticks,"Observer");
            Probe(team);
            team.ForcedTarget=null;
            team.WatchNext=0;
            team.Landings=null;
            truck.Departure=departure;
            Probe(departure);
            truck.Departure=null;
            truck.Drop=dropping;
            Probe(dropping);
            truck.Legs.Add(leg);
            Probe(leg);
            truck.Legs.Clear();

            // A camera may choose a witness. Only the simulation's witness belongs on the wire.
            uint quiet=game.LanFingerprint();
            man.SightAt(0).Witness=other;
            foreach (string clock in new[] { "readyAt","pauseUntil","moveUntil" })
                Set(man,clock,game.Ticks);
            Require(quiet==game.LanFingerprint(),"a preview or an expired firing clock changed the match");
            var position=man.Position;
            man.Position=Vector2.one;
            uint rounded=game.LanFingerprint();
            ulong exact=game.StateHash();
            man.Position+=Vector2.right*.0001f;
            Require(rounded==game.LanFingerprint() && exact!=game.StateHash(),"lost exact replay position or LAN rounding");
            man.Position=position;
            Probe(man.PersonalFeed,store:value=>man.PersonalFeed=(Magazine)value);
            var memory=game.Towns[0].Known(team.Side);
            var sights=new Town.Sight[Town.BlockCount];
            sights[0]=new Town.Sight(game.Towns[0].Block(0),7);
            samples[typeof(Town.Sight[])]=sights;
            var lookouts=new Person[Town.BlockCount];
            lookouts[0]=other;
            samples[typeof(Person[])]=lookouts;
            Probe(memory);
            var vehicle=hull.Leader;
            Probe(vehicle.Crew,store:value=>vehicle.Crew=(VehicleCrew)value);
            object relief=vehicle.Crew;
            Set(relief,"gunSeat",(byte)1);
            vehicle.Crew=(VehicleCrew)relief;
            Probe(relief,store:value=>vehicle.Crew=(VehicleCrew)value);
            Probe(man);
            vehicle.Reaction=new CrewReaction { Doing=Reaction.Searching };
            Probe(vehicle.Reaction,store:value=>vehicle.Reaction=(CrewReaction)value);
            team.Answer=new SquadAnswer { From=Vector2.right };
            Probe(team.Answer,store:value=>team.Answer=(SquadAnswer)value);
            Probe(vehicle.Turret,store:value=>vehicle.Turret=(GunDrive)value);
            Probe(vehicle.Stations[0],store:value=>vehicle.Stations[0]=(MountState)value);
            // His road ended here: from the same spot he doesn't look for a nearer place again.
            object spent=default(PlannedTurn);
            var roadEnd=vehicle.Position;
            bool Ends()
            {
                var turning=(PlannedTurn)spent;
                bool first=turning.EndsAt(roadEnd,4);
                spent=turning;
                return first;
            }
            Require(Ends() && !Ends(),"a driver forgot where his road ended");
            var turnField=typeof(Person).GetField("turn",flags);
            var planned=turnField.GetValue(vehicle);
            Set(spent,"strokes",new List<TurnStroke> { new(2,1,true),new(3,0,false) });
            turnField.SetValue(vehicle,spent);
            Probe(spent,store:value=>turnField.SetValue(vehicle,value));
            turnField.SetValue(vehicle,planned);
            Probe(man.SightFor(-team.Side),store:value=>man.SightFor(-team.Side)=(Person.SightMemory)value);

            // Branches for cover, recovery, marching and passenger movement.
            man.ThreatUntil=40;
            man.Stalled=true;
            man.BelowDeck=true;
            man.Errand=RunnerLeg.Returning;
            Set(man,"closedUntil",20);
            Set(man,"overUntil",20);
            Set(man,"passing",driver);
            Set(man,"settledInjury",man.Injuries);
            Set(man,"settleOrder",man.LastOrder);
            man.ThrowUntil=man.DiveUntil=40;
            Set(man,"Evade",new Person.Evasion(Stance.Prone,3,Vector2.one));
            man.WallLink=link;
            man.Carrier=helicopter;
            man.Duty=Duty.Carrying;
            man.Health=Condition.Unable;
            Set(man,"Stall",1);
            Set(man,"Inside",true);
            Set(man,"course",new int[5]);
            Set(man,"end",3);
            Set(man,"patient",other);
            Set(man,"pendingFoot",true);
            Set(man,"wary",true);
            Set(man,"relief",1);
            Set(man,"interruptedOrder",man.LastOrder);
            Set(man,"nextBreakRange",5f);
            Set(man,"standDownAt",10);
            Set(man,"warnedUntil",10);
            Set(man,"alarmUntil",10);
            samples[typeof((Vector2,float))]=(Vector2.one,1f);
            Set(man,"shotTick",1);
            Set(man,"crawlTo",(Vector2?)at);
            Set(man,"armorUntil",10);
            Set(man,"missedRefuge",(0,0,0));
            ((List<Vector2>)Field(man,"steps").GetValue(man)).Add(at);
            Probe(man);
            Set(hull.Leader,"tracks",new (Vector2,Vector2)[3]);
            Set(hull.Leader,"trackCount",1);
            Set(hull.Leader,"DamageTick",game.Ticks);
            vehicle.ControlUntil=game.Ticks+Production.TicksPerSecond;
            Probe(hull.Leader); Probe(truck.Leader);
            vehicle.ControlUntil=0;
            order.Type=Works.Outpost;
            samples.Add(typeof(PostRoster),PostRoster.Infantry);
            Probe(order);
            truck.Supply=line;
            samples[typeof(Site)]=pad;
            Probe(line);
            object steering=default(WheelSteer);
            Probe(steering,store:value=>Set(truck.Leader,"wheels",value));
            var cab=truck.Leader.Driver ??= driver;
            var strip=new Routes.Strip(at,Vector2.up,Vector2.one);
            samples[typeof(Routes.Strip)]=strip;
            samples[typeof(List<Routes.Strip>)]=new List<Routes.Strip> { strip };
            samples[typeof(RoadUser)]=driver;
            cab.HeldBy=cab.WaitedFor=man;
            Set(cab,"obstructedAt",game.Ticks);
            Probe(cab);
            uint waiting=game.LanFingerprint();
            cab.HeldFor++;
            Require(game.LanFingerprint()!=waiting,"missed the length of a driver's wait");
            cab.HeldFor--;
            cab.HeldBy=other;
            Require(game.LanFingerprint()!=waiting,"missed a different person blocking the lane");
            cab.HeldBy=cab.WaitedFor=null;

            samples.Add(typeof(FlightState),new FlightState(helicopter.Vehicle.Airframe) { Land=true });
            helicopter.Leader.Flight.BreakUntil=game.Ticks+10;
            helicopter.Leader.Flight.BreakPoint=home.Position;
            Probe(helicopter.Leader);
            var flight=helicopter.Leader.Flight;
            flight.Falling=true;
            flight.RiseAt=game.Ticks+1;
            samples.Add(typeof(HitSource),new HitSource(force));
            Probe(flight);
            flight.Falling=false;
            flight.RiseAt=0;
            flight.Rotor=1;
            uint gliding=game.LanFingerprint();
            flight.FellAt++;
            Require(game.LanFingerprint()!=gliding,"missed the start of autorotation");
            flight.FellAt--;
            flight.Rotor=.5f;
            Require(game.LanFingerprint()!=gliding,"missed rotor speed without power");
            flight.Rotor=0;
            // On a rope from an aircraft onto a roof, and on one that hangs from a house.
            var roper=game.StageCheck(force.Side,Role.Line,at).Leader;
            roper.Team.DropRoof=house;
            roper.Descent=new RopeSlide(game.Ticks,1,Laws.RopeHeight,0,1);
            Probe(roper.Descent);
            roper.Descent=new RopeSlide(game.Ticks,20,Laws.RopeHeight,0,home.Position,home.Position+Vector2.up,home.Position+Vector2.down);
            Probe(roper.Descent);
            roper.Descent=null;
            roper.Team.DropRoof=null;
            Probe(game.StageCheck(force.Side,Role.AntiArmor,at).People.First(p=>p.Launcher));
            Probe(game.StageCheck(-2,Role.Warden,at).Leader);

            // A new inner class needs a live example too, even when its list starts empty.
            object Inner(Type parent,string name) => Activator.CreateInstance(parent.GetNestedType(name,flags),true);
            var lift=Inner(typeof(Commander),"Lift");
            var run=Inner(typeof(Commander),"Run");
            var message=Inner(typeof(Radio),"Message");
            var view=((System.Array)Field(ai,"views").GetValue(ai)).GetValue(0);
            var picture=Field(ai,"picture").GetValue(ai);
            // Worked out anew at every review or on the fixed survey: nothing in them to compare.
            object plan=Field(ai,"townPlan").GetValue(ai), barrages=Field(ai,"barrages").GetValue(ai);
            object attack=Field(ai,"attack").GetValue(ai);
            object notes=typeof(Commander).GetMethod("Notes",flags,null,new[]{typeof(int)},null).Invoke(ai,new object[]{0});
            var examples=new[]{ lift,attack,notes,run,message,picture,view,plan,barrages };
            foreach (var parent in new[]{typeof(Commander),typeof(Radio)})
                foreach (var t in parent.GetNestedTypes(flags))
                    if (t.IsClass && !t.IsAbstract && !t.IsDefined(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute),false))
                        Require(examples.Any(x=>x.GetType()==t),"missing example for "+t.Name);
            void Include(object owner,string name,object item)
            {
                var field=Field(owner,name);
                var list=(System.Collections.IList)field.GetValue(owner);
                samples[field.FieldType]=Activator.CreateInstance(field.FieldType);
                list.Add(item);
            }
            Set(picture,"Desk",desk);
            Set(ai,"retryArmourExit",40);
            Set(lift,"Who",group);
            samples[Field(lift,"Riders").FieldType]=new List<(Group,int)> { (group,0) };
            samples[typeof((Vector2,int))]=(Vector2.one,1);
            Include(ai,"trips",lift);
            var threat=new Threat();
            Include(force.Heavy,"All",threat);
            Include(force.Heavy,"Parked",new Threat());
            samples[typeof(HeavyWeapons)]=new HeavyWeapons();
            Probe(lift); Probe(attack); Probe(threat); Probe(view); Probe(picture); Probe(force.Heavy); Probe(force);

            var kept=Field(ai,"allNotes").FieldType;
            samples[kept]=Activator.CreateInstance(kept);
            samples[typeof(Commander.Errand)]=default(Commander.Errand);
            var next=Activator.CreateInstance(attack.GetType());
            Set(next,"Launched",1);
            samples[attack.GetType()]=next;
            Probe(notes);
            Set(notes,"Last",default(Commander.Errand));
            Probe(default(Commander.Errand),store:value=>Set(notes,"Last",value));
            // No outstanding dispatch. A failed trip matters up to, but not including, the tick of the next try.
            uint idle=game.LanFingerprint();
            Set(notes,"Failed",(home.Position,hauler.Id,game.Ticks));
            Require(game.LanFingerprint()==idle,"expired supply retry");
            Set(notes,"Failed",(home.Position,hauler.Id,game.Ticks+1));
            Require(game.LanFingerprint()!=idle,"idle responder lost its failed trip");
            samples[Field(notes,"Failed").FieldType]=(home.Position+Vector2.one,hauler.Id+1,game.Ticks+2);
            Probe(notes);
            var errand=Field(run,"For").GetValue(run);
            Set(errand,"Team",3);
            samples[errand.GetType()]=errand;
            Set(run,"Who",group); Set(run,"TransferAt",1);
            Include(ai,"trips",run);
            Probe(run); Probe(ai);

            Set(message,"Packet",new RollCall(truck,1));
            Include(radio,"messages",message);
            Probe(radio); Probe(message);
            Set(message,"Team",team); Probe(message);
            Set(message,"Contact",new Sighting.Snapshot(report));
            Set(message,"Observer",man); Probe(message);
            Set(message,"Callback",new System.Action(()=>{})); Probe(message);

            // Probe the actual battle roots after populating their queues.
            samples[typeof(MatchRules)]=new MatchRules(BattleMode.Conquest);
            samples[typeof(List<int>)]=new List<int> { 1 };
            samples[typeof(List<(int,Person,Vector3,int,Site)>)]=new List<(int,Person,Vector3,int,Site)> { (1,other,at.World(1),2,home) };
            Include(game.SupplyNetwork,"stockReports",(1,home,2,1));
            samples[typeof(List<(Person,int,bool)>)]=new List<(Person,int,bool)> { (man,1,false) };
            game.SmokeThrows.Add((man,default));
            game.Engineering.Passages.Add((1,at,Vector2.up,Travel.Wheel,3));
            game.Wards.Ward(home,true);
            samples[typeof(List<AssaultPlan>)]=new List<AssaultPlan> { new() { Runners=group,Target=house,Pressure=Array.Empty<(Vector3,float,bool)>() } };
            var jam=new Skirmish.Jammer(raiders,home.Position,game.Ticks);
            game.Jammers.Add(jam);
            Probe(jam);
            game.Tows.Add(new Skirmish.Tow(group,hauler,home.Position,hull.Leader,1));
            var wire=new Skirmish.PhoneLine(new(home),new(house));
            force.Phones.Add(wire);
            Probe(wire);
            game.Map.Craters.Holes.Add(new CraterBed.Hole(at,1));
            var walls=Field(game.Map,"walls").GetValue(game.Map);
            Include(walls,"Defences",(Works.Sandbags,at,home.Position,force.Side));
            Probe(walls);
            samples[travelling.GetType()]=Activator.CreateInstance(travelling.GetType());
            Probe(holdout,holdout);
            // Alternate roots from a second valid match keep seats and roster indexes aligned.
            var second=new Skirmish(vale,game.Rules,18);
            second.Tick();
            void SystemPair<T>(T active,T empty,Skirmish match=null)
            {
                samples[typeof(T)]=empty;
                foreach (var list in typeof(T).GetFields(flags))
                    if (!list.FieldType.IsArray && typeof(System.Collections.IList).IsAssignableFrom(list.FieldType))
                        samples[list.FieldType]=list.GetValue(empty);
                Probe(active,match);
            }
            SystemPair(game.Mines,second.Mines);
            SystemPair(game.Engineering,second.Engineering);
            SystemPair(game.Salvage,second.Salvage);
            SystemPair(game.Deployed,second.Deployed);
            SystemPair(game.Wards,second.Wards);
            SystemPair(conquest.Decks,second.Decks,conquest);
            SystemPair(game.Light,second.Light);
            SystemPair(game.Towing,second.Towing);
            SystemPair(game.Interference,second.Interference);
            SystemPair(game.Canisters,second.Canisters);
            SystemPair(game.Phones,second.Phones);
            SystemPair(game.SupplyNetwork,second.SupplyNetwork);
            SystemPair(game.CraterWatch,second.CraterWatch);
            Probe(conquest,conquest);
            foreach (string name in new[] { "Map","resident","extraPlanners","radios","rosters","sides","towns","ground" })
            {
                var field=Field(game,name);
                samples[field.FieldType]=field.GetValue(second);
            }
            var desks=(CommandPost[])Field(game,"desks").GetValue(game);
            var posts=(CommandPost[])desks.Clone();
            posts[0]=second.Headquarters;
            samples[typeof(CommandPost[])]=posts;
            Set(((Array)samples[Field(game,"ground").FieldType]).GetValue(0),"ClaimHash",123);
            Set(second.Towns[0],"FriendlyGround",123);
            var guns=Field(game,"crews");
            var crewState=Inner(typeof(Skirmish),"Crew");
            Set(crewState,"Team",team);
            Set(nest,"BuiltBy",team.Side);
            ((System.Collections.IDictionary)guns.GetValue(game))[nest]=crewState;
            samples[guns.FieldType]=Activator.CreateInstance(guns.FieldType);
            ((List<Shell>)game.AllShells).Add(default);
            samples[typeof(List<(int,Section,FireMission,Person)>)]=new List<(int,Section,FireMission,Person)> { (0,tube,null,man) };
            var live=Field(game,"live").FieldType;
            var grenades=(System.Collections.IList)Activator.CreateInstance(live);
            grenades.Add(Activator.CreateInstance(live.GetGenericArguments()[0]));
            samples[live]=grenades;
            Probe(game);

            void CheckRule(string name,object value)
            {
                var field=StateField(typeof(MatchRules),name);
                var rules=game.Rules;
                object changed=rules;
                field.SetValue(changed,value);
                uint originalHash=game.LanFingerprint();
                Set(game,nameof(Skirmish.Rules),changed);
                Require(game.LanFingerprint()!=originalHash,name+" missing from LAN state");
                Set(game,nameof(Skirmish.Rules),rules);
                Require(game.LanFingerprint()==originalHash,name+" did not restore");
                covered.Add(field);
            }
            CheckRule(nameof(MatchRules.PreviousOpening),vale.towns.Length/2);
            CheckRule(nameof(MatchRules.Guided),!game.Rules.Guided);
            CheckRule(nameof(MatchRules.Sky),Sky.Clear);
            foreach (string name in new[] { nameof(Town.FriendlyGround),nameof(Town.EnemyGround) })
            {
                var field=StateField(typeof(Town),name);
                var town=game.Towns[0];
                var before=field.GetValue(town);
                uint originalHash=game.LanFingerprint();
                field.SetValue(town,(int)before^1);
                Require(game.LanFingerprint()!=originalHash,name+" missing from LAN state");
                field.SetValue(town,before);
                covered.Add(field);
            }

            var gun=desk.Units[tube.Id];
            var original=gun.People[0];
            void CheckReport(string name,object value)
            {
                var field=StateField(typeof(PersonReport),name);
                object changed=original;
                field.SetValue(changed,value);
                var before=game.LanFingerprint();
                gun.People[0]=(PersonReport)changed;
                Require(game.LanFingerprint()!=before,name+" missing from LAN state");
                gun.People[0]=original;
                Require(game.LanFingerprint()==before,name+" did not restore");
                covered.Add(field);
            }
            CheckReport(nameof(PersonReport.GunReadyAt),original.GunReadyAt+1);
            CheckReport(nameof(PersonReport.OutOfReach),!original.OutOfReach);
            CheckReport(nameof(PersonReport.Covers),!original.Covers);
            CheckReport(nameof(PersonReport.Dashes),!original.Dashes);
            CheckReport(nameof(PersonReport.Aside),original.Aside==OwnStep.None ? OwnStep.Trench : OwnStep.None);

            foreach (string name in new[]{"waiting","moving"})
            {
                var routes=game.Map.Routes;
                var field=Field(routes,name);
                var queue=(Queue<(Person,int,Battlefield,int?)>)field.GetValue(routes);
                var before=game.LanFingerprint();
                routes.Enqueue(man,1,game.Map,underWay:name=="moving");
                Require(game.LanFingerprint()!=before,name+" route not fingerprinted");
                var looking=Field(routes,name=="moving" ? "review" : "foot").GetValue(routes);
                var paused=Field(looking,"Paused"); var guided=Field(looking,"Guided");
                var (wasPaused,wasGuided)=((bool)paused.GetValue(looking),(bool)guided.GetValue(looking));
                paused.SetValue(looking,true);
                var steered=game.LanFingerprint();
                guided.SetValue(looking,!wasGuided);
                Require(game.LanFingerprint()!=steered,"missed whether a paused search is steered");
                paused.SetValue(looking,wasPaused); guided.SetValue(looking,wasGuided);
                covered.Add(guided);
                for (int i=1;i<queue.Count;i++) queue.Enqueue(queue.Dequeue());
                var ordinary=game.LanFingerprint();
                if (name=="moving")
                {
                    var saved=routes.Fitting;
                    routes.Fitting=new Routes.TrackFit();
                    Require(game.LanFingerprint()!=ordinary,"missed an unfinished tank detour");
                    samples[typeof((Vector2,Vector2))]=(at,Vector2.up);
                    samples[typeof(List<bool>)]=new List<bool>{true};
                    Probe(routes.Fitting);
                    covered.Add(Field(Field(routes,"review").GetValue(routes),"Bend"));
                    routes.Fitting=saved;
                }
                var entry=queue.Dequeue();
                queue.Enqueue((entry.Item1,entry.Item2,entry.Item3,1));
                for (int i=1;i<queue.Count;i++) queue.Enqueue(queue.Dequeue());
                Require(game.LanFingerprint()!=ordinary,"missed the supply ticket of a road review");
                queue.Dequeue();
                Require(game.LanFingerprint()==before,name+" route did not restore");
                covered.Add(field);
            }

            // Walk declared element types too, even when a queue is empty in every test battle.
            var rows=new HashSet<Type>();
            var seen=new HashSet<Type>();
            var open=new Dictionary<Type,FieldInfo[]>();
            var tested=new HashSet<Type>(fields.Select(f=>f.ReflectedType));
            void Visit(Type type)
            {
                if (!seen.Add(type)) return;
                if (type.IsArray) { Visit(type.GetElementType()); return; }
                foreach (var argument in type.GetGenericArguments()) Visit(argument);
                // The Mono runner supplies Unity's Bounds from inside the simulation assembly.
                if (type.IsEnum || type==typeof(Bounds) || type.Assembly!=typeof(Skirmish).Assembly || rows.Contains(type)) return;
                // Nobody is only the base class. Each kind of it brings the shared fields along and needs its own example.
                if (type.IsClass && type.IsAbstract)
                {
                    foreach (var kind in type.Assembly.GetTypes()) if (kind.IsSubclassOf(type)) Visit(kind);
                    return;
                }
                var members=type.GetFields(flags);
                if (!tested.Contains(type))
                {
                    members=Array.FindAll(members,f=>!Local(f) && !covered.Contains(f));
                    open.Add(type,members);
                }
                foreach (var f in members)
                    if (!ignored.Contains(f)) Visit(f.FieldType);
            }
            Visit(typeof(Skirmish));
            checkRows=FixedRows(rows,open.Keys,liveExamples);
            seen.Clear();
            open.Clear();
            Visit(typeof(Skirmish));
            int count=open.Values.Sum(members=>members.Length);
            var names=open.Keys.Select(t=>t.FullName.Replace("Siltline.","")).OrderBy(n=>n);
            string pending=$"{open.Count} open types ({count} fields): "+string.Join(", ",names);
            Debug.Log(pending);
            var stale=ignored.Except(fields).Select(Key).ToArray();
            Require(stale.Length==0,"stale field exceptions: "+string.Join(", ",stale));
            var missing=fields.Except(ignored).Except(covered).Select(Key).OrderBy(x=>x).ToArray();
            Require(missing.Length==0,"not fingerprinted or missing a live example: "+string.Join(", ",missing));
            CheckOpen(open);
            return $"{covered.Count} fields changed the fingerprint, {ignored.Count} explained exclusions";
        }

        static void BattleArithmetic()
        {
            foreach (float origin in new[] { 0f, 1024f, 1<<21, 1<<22 })
                for (int i=-16;i<=16;i++)
                {
                    float v=origin+i*.125f;
                    Require(Skirmish.LanHash.Rounded(v)==Mathf.RoundToInt(v) &&
                        Skirmish.LanHash.Rounded(-v)==Mathf.RoundToInt(-v),"LAN rounding drift at "+v);
                }
            static void Close(float value,double reference)
            {
                float expected=(float)reference;
                if (value!=expected && Math.Abs((long)BitConverter.SingleToInt32Bits(value)-BitConverter.SingleToInt32Bits(expected))>1)
                    throw new InvalidOperationException($"Battle math: {value:R} differs from {expected:R}");
            }
            for (int i=-512;i<=512;i++)
            {
                float t=i/512f, a=i*307.2f;
                Close(BattleMath.Sin(a),Math.Sin(a));
                Close(BattleMath.Cos(a),Math.Cos(a));
                Close(BattleMath.Tan(t),Math.Tan(t));
                Close(BattleMath.Asin(t),Math.Asin(t));
                Close(BattleMath.Acos(t),Math.Acos(t));
                Close(BattleMath.Atan(a),Math.Atan(a));
                Close(BattleMath.Atan2(t,.25f-t*t),Math.Atan2(t,.25f-t*t));
                Close(BattleMath.Exp(80*t),Math.Exp(80*t));
                Close(BattleMath.Log(1.001f+t),Math.Log(1.001f+t));
            }
            var box=new Bounds(Vector3.zero,Vector3.one*2);
            Require(BattleMath.Contains(box,box.max) && BattleMath.Contains(box,box.min) &&
                !BattleMath.Contains(box,Vector3.up*1.01f),"bounds include their surface");
            Require(BattleMath.SqrDistance(box,Vector3.zero)==0 && BattleMath.SqrDistance(box,new Vector3(-4,5,0))==25,
                "distance to a breach");
            Require(BattleMath.SignedAngle(Vector2.right,Vector2.down)==-90 &&
                BattleMath.Angle(Vector2.zero,Vector2.left)==0,"signed or degenerate angle");
            foreach (var forward in new[]{Vector3.forward,Vector3.back,Vector3.up,Vector3.left,new Vector3(3,-7,2).normalized})
            {
                Require((BattleMath.LookRotation(forward)*Vector3.forward-forward).sqrMagnitude<1e-10f,"look rotation");
                Require((BattleMath.FromToRotation(Vector3.forward,forward)*Vector3.forward-forward).sqrMagnitude<1e-10f,
                    "shortest rotation");
            }
            Require((BattleMath.Yaw(90)*Vector3.forward-Vector3.right).sqrMagnitude<1e-10f,"yaw");
        }

        internal static string Run(Vale vale)
        {
            string fields=FingerprintFields(vale,out var checkRows);
            BattleArithmetic();
            ArrivalOrders(vale);
            RaidOrders();
            TakeDownOrders();
            LookingAtTheBattleDoesNotChangeIt();
            CombatSeed();
            PendingThrows();
            OutpostReports();
            CarryOn();
            // A runner looks like infantry and the command bus shares the truck role.
            static uint Contact(Profile unit,float height=0)
            {
                var hash=Skirmish.LanHash.Start;
                hash.Contact(new Sighting(7,11,"Observer",Vector2.zero,Vector2.up,unit,flightHeight:height));
                return hash.Value;
            }
            Require(Contact(Profile.Runner)!=Contact(Profile.Roster[(int)Role.Line]) &&
                Contact(Profile.FieldBus)!=Contact(Profile.Roster[(int)Role.Hauler]),
                "contact lost the difference between units with a shared role");
            var apache=Profile.Roster[(int)Role.Apache];
            Require(Contact(apache)!=Contact(apache,.0001f),"contact lost the difference between standing and flying");

            var rules=new MatchRules(BattleMode.TownControl);
            var a=new Skirmish(vale,rules,17);
            var b=new Skirmish(vale,rules,17);
            bool Synced() => a.LanFingerprint()==b.LanFingerprint();
            Require(Synced(),"different initial states");
            var rematch=new Skirmish(vale,rules.With(previousOpening:vale.towns.Length/2),17);
            Require(rematch.LanFingerprint()!=a.LanFingerprint(),"missed the last opening target");
            rematch.Tick();
            var repeat=new Skirmish(vale,rematch.Rules,rematch.MatchSeed);
            repeat.Tick();
            int opening=rematch.Resident.OpeningTown;
            // The patrol may board first while its gun screens a different town.
            Require(opening>=0 && opening!=rematch.Rules.PreviousOpening &&
                rematch.Resident.Orders.Exists(d=>d.Group>=0 && (d.Kind==Directive.Board
                    ? rematch.Resident.RidingTo(d.Group,opening)
                    : d.Kind is Directive.Move or Directive.Garrison && rematch.Towns[opening].Contains(d.Point))) &&
                rematch.StateHash()==repeat.StateHash(),"repeated the last patrol or diverged on replay");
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
            Commander.TownDamage(house,8);
            Commander.TownDamage(peer,9);
            house.Integrity=peer.Integrity=1;
            Require(!Synced() && a.StateHash()!=b.StateHash(),"missed a different window loss before repair");
            house.Integrity=.2f;
            Commander.TownDamage(house,9);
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
                // Only one peer asks for the way to the ground under the pointer.
                a.Entering(squad,null,start+Vector2.right*(i/100*6));
                a.UpdateCourses(selected);
                a.VisibleEnemies(.25f,visible);
                a.FriendlyMotion(squad,0,.75f);
                if (i%7==0)
                {
                    foreach (var man in a.Sections(1)[squad.Id].People)
                        if (man.Mobile) new Look(man,a.Ticks,true).Sees(a.Map,goal,1.5f);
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
            // A squad told to walk instead of ride looks the same until it sets off.
            a.Resident.BoardResult(0,"No room");
            Require(!Synced(),"missed a change in the commander's plans");
            b.Resident.BoardResult(0,"No room");
            Require(Synced(),"the same plans did not restore agreement");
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
            WeaponHolds(Faction.Union,Role.IFV);
            WeaponHolds(Faction.Frontier,Role.Tank);
            ForcedTarget();
            SurveySites();
            IndependentArmies(vale);
            BreakContact();
            Minefields();
            DecoyDiversion();
            Transport();
            string air=AirSupport();
            DelayedMuster(vale);
            DelayedRefund(new Skirmish(vale,new MatchRules(BattleMode.Conquest,supplies:300)));
            Require(!rules.Versus && a.Viewer==1 && a.LastCommandTick>0,"solo commander stood down");
            int versus=Versus(vale);
            checkRows();
            return $"{fields}, {a.Ticks} solo and {versus} Versus ticks with independent views, {sampling}, {air}";
        }
    }
}
