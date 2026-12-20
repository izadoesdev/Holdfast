using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class StealthChecks
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Stealth / "+reason);
        }

        internal static void Run(Vale vale)
        {
            Spotting(vale.Size.Center);
            FireOrders();
            Approach();
        }

        static void Spotting(Vector2 at)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true));
            var watch=game.StageCheck(1,Role.Line,at);
            foreach (var p in watch.People) p.Facing=Vector2.up;
            var eye=watch.Leader;
            var lane=eye.Position+Vector2.right*86;
            var line=game.StageCheck(-1,Role.Line,lane);
            var recon=game.StageCheck(-1,Role.Scout,lane);
            var marksmen=game.StageCheck(-1,Role.Sniper,lane);
            var contacts=new List<VisibleEnemy>();
            bool Camera(Person p)
            {
                game.VisibleEnemies(1,contacts);
                return contacts.Exists(c=>c.Key==p.Key);
            }
            bool Sees(Person p,int tick=0) => new Look(eye,tick).Sees(game.Map,p);
            foreach (var team in new[]{line,recon,marksmen})
            foreach (var p in team.People)
            {
                p.Position=p.Previous=lane;
                p.Velocity=Vector2.right;
                p.Stance=Stance.Crouch;
            }
            var scout=recon.Leader;
            Check(Camera(scout) && Sees(scout),"ordinary crossing was hidden");
            foreach (var team in new[]{line,recon,marksmen})
                Check(game.StealthOrder(game.Desk(-1).Units[team.Id],true)==null,"other seat could not sneak");
            Check(Sees(line.Leader) && Camera(line.Leader) && !Sees(scout) && !Camera(scout) &&
                Array.TrueForAll(marksmen.People,p=>!Sees(p) && !Camera(p)),"flank or marksman pair spotted at the wrong range");
            var unit=game.Desk(-1).Units[recon.Id];
            watch.People[1].Facing=Vector2.right;
            uint hash=game.LanFingerprint();
            Check(game.StealthOrder(unit,false)==null && game.LanFingerprint()!=hash,"missing LAN state");
            Check(game.StealthOrder(unit,true)==null && Camera(scout),"second witness reused the first bearing");
            eye.Facing=Vector2.right;
            Check(Sees(scout),"open front concealed");
            scout.Sheltered=true;
            Check(!Sees(scout),"cover ignored");
            scout.FlareLight=1;
            Check(Sees(scout),"illumination failed to reveal");
            scout.FlareLight=0;
            scout.Sheltered=false;
            eye.Facing=Vector2.up;
            scout.Suppress(eye.Position,.1f,10);
            Check(Sees(scout,10) && !Sees(scout,100),"incoming fire did not break stealth temporarily");
            scout.Position=eye.Position+Vector2.right*8;
            Check(Sees(scout,100) && scout.TargetScore(eye,64,100)<float.MaxValue,"close defence lost");
            recon.DirectFire(100,hold:true);
            Check(scout.TargetScore(eye,64,100)==float.MaxValue,"close contact overrode hold fire");
        }

        static void FireOrders()
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true));
            var mortar=game.StageCheck(1,Role.Mortar,new Vector2(260,300));
            var crew=game.Groups[mortar.Id];
            Check(game.StealthOrder(crew,true)==null && !mortar.CanFireMortar &&
                game.FireMission(crew,crew.Position+Vector2.right*180)==null,"mortar fire discipline");
            for (int i=0;i<180 && mortar.Mission==null;i++) game.Tick();
            Check(mortar.Mission is { Ordered:true } && mortar.CanFireMortar,"ordered mortar mission blocked");

            var team=game.StageCheck(1,Role.Sniper,new Vector2(270,260));
            var unit=game.Groups[team.Id];
            var p=team.Leader;
            team.People[1].Position=team.People[1].Previous=p.Position+Vector2.down*3;
            var truck=game.StageCheck(-1,Role.Hauler,p.Position+Vector2.right*150).Leader;
            Check(game.StealthOrder(game.Desk(-1).Units[truck.Team.Id],true)!=null,"truck accepted stealth");
            Check(game.StealthOrder(unit,true)==null && game.Stealthy(unit),"marksmen refused stealth");
            int ammo=p.Ammo;
            for (int i=0;i<36;i++) game.Tick();
            Check(p.Seen?.Key==truck.Key && p.Target==null && p.Ammo==ammo,"observation failed or unsolicited shot");
            Check(game.DirectFire(new(){unit},truck.Key,false,out _)==null,"direct shot refused");
            for (int i=0;i<50 && p.Ammo==ammo;i++) game.Tick();
            var guard=game.StageCheck(-1,Role.Line,p.Position+Vector2.up*86).Leader;
            guard.Team.DirectFire(game.Ticks,hold:true);
            Check(p.Ammo<ammo && !p.Sneaking(game.Ticks) && new Look(guard,game.Ticks).Sees(game.Map,p),
                "direct fire did not reveal the shooter");
            Check(p.Accept(game.Map,p.Position+Vector2.up*10,p.LastOrder+1) && new Look(guard,game.Ticks).Sees(game.Map,p) &&
                !new Look(guard,game.Ticks+80).Sees(game.Map,p),"new route erased the shot or stealth never recovered");
        }

        static void Approach()
        {
            var layout=CheckTerrain.Flat();
            layout.props=new[]{ new Vale.Prop { model="PostOffice",x=210,z=211,size=1,radius=4 } };
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true));
            var house=game.Map.Structures.Find(b=>b.Model=="PostOffice");
            var team=game.StageCheck(1,Role.Scout,house.Door+Vector2.down*68);
            var unit=game.Groups[team.Id];
            var p=team.Leader;
            team.DirectFire(0,hold:true);
            Check(game.SetPosture(unit,Stance.Prone) && game.StealthOrder(unit,true)==null,"stance refused");
            game.Tick();
            Check(p.Stance==Stance.Prone && team.HoldFire && game.SetPosture(unit,null),"standing orders overwritten");
            Check(game.Move(unit,house.Door+Vector2.down*5),"move refused");
            for (int i=0;i<200 && p.Velocity.sqrMagnitude<1;i++) game.Tick();
            Check(p.Walking && p.Sneaking(game.Ticks) && p.Stance==Stance.Crouch && p.Velocity.magnitude<team.Speed,
                "quiet approach did not slow down");
            Check(game.Move(unit,house.Door+Vector2.down*8,run:true),"run refused");
            for (int i=0;i<200 && !p.Running;i++) game.Tick();
            Check(p.Running && !p.Sneaking(game.Ticks) && game.Garrison(unit,house),"run or garrison failed");
            for (int i=0;i<800 && !p.CrossingDoor;i++) game.Tick();
            Check(p.CrossingDoor && p.Sneaking(game.Ticks) && team.HoldFire,"doorway order lost");
            var guard=game.StageCheck(-1,Role.Line,p.Position+Vector2.down*98).Leader;
            guard.Facing=Vector2.up;
            var look=new Look(guard,game.Ticks);
            Check(!look.Sees(game.Map,p) && game.StealthOrder(unit,false)==null && look.Sees(game.Map,p),
                "doorway ignored concealment or hid an ordinary crossing");
        }
    }
}
