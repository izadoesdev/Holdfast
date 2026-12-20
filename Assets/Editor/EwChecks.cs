using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class EwChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Electronic warfare: "+reason);
        }

        internal static void Run(Vale vale)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,teamCount:4)) { Viewer=-1 };
            void Advance(int ticks) { for (int i=0;i<ticks;i++) game.Tick(); }
            Group Unit(Section s) => game.Desk(s.Side).Units[s.Id];
            Section Transport(int side,Vector2 at)
            {
                var force=game.Of(side);
                Require(force.Offers(force.LightTransport),"missing light transport");
                var team=game.StageCheck(side,force.LightTransport,at);
                team.HoldFire=true;
                return team;
            }

            var center=vale.Size.Center;
            var carrier=Transport(1,center);
            var north=Transport(-1,center+Vector2.up*300);
            var south=Transport(2,center+Vector2.down*300);
            var pilots=game.StageCheck(-1,Role.Drone,center+Vector2.left*170);
            var local=game.StageCheck(-2,Role.Drone,north.Position+Vector2.right*75);
            pilots.HoldFire=local.HoldFire=true;
            var drone=Unit(pilots);
            var point=carrier.Position+Vector2.right*Skirmish.JamReach;
            var hover=carrier.Position+Vector2.left*40;
            var target=carrier.Leader;
            bool SeesSmoke() => game.VisibleSmoke(new SmokeCloud(target.Position.World(2),game.Ticks,1,game.Ticks));
            Advance(80);
            Require(game.SetPatrol(drone,hover,true)==null,"remote patrol rejected");
            Advance(250);
            Require(game.DroneSees(pilots,target) && SeesSmoke() && Unit(local).Scouting,"missing initial feeds");

            var vehicle=Unit(carrier);
            game.Company.Supplies=Skirmish.JamPrice-1;
            Require(game.JamOrder(vehicle,point,true)!=null && game.Company.Supplies==Skirmish.JamPrice-1,"unfunded deployment");
            game.Company.Supplies=2*Skirmish.JamPrice;
            uint before=game.LanFingerprint();
            Require(game.JamOrder(drone,pilots.Position,true)!=null && game.JamOrder(vehicle,point+Vector2.right,true)!=null &&
                game.JamOrder(vehicle,point,false)==null && game.LanFingerprint()==before,"invalid order or preview spent supplies");
            Require(game.JamOrder(vehicle,point,true)==null && game.JamOrder(vehicle,point,true)!=null &&
                game.Company.Supplies==Skirmish.JamPrice,"deployment charged twice");
            game.Company.Supplies+=Skirmish.JamPrice;
            Require(game.LanFingerprint()!=before,"deployment missing from LAN agreement at equal supplies");
            Require(game.JamOrder(Unit(north),north.Position,true)==null && game.JamOrder(Unit(south),south.Position,true)==null,
                "another faction could not deploy");
            Advance(Skirmish.JamDeploy-1);
            Require(!game.Jammed(-1,point) && drone.Scouting,"jammed during setup");
            Advance(1);
            var edge=point+Vector2.down*Skirmish.JamRadius;
            Require(!game.Jammed(1,point) && game.Jammed(-1,edge) && !game.Jammed(-1,edge+Vector2.down) &&
                game.Jammed(2,point) && game.Jammed(-2,point) && !game.Jammed(2,south.Position),"wrong side or radius");
            var visible=new List<VisibleEnemy>();
            game.VisibleEnemies(1,visible);
            Require(!drone.Scouting && pilots.DroneTask==Patrol.Returning && !game.DroneContact(pilots,target.Key) && !SeesSmoke() &&
                !visible.Exists(p=>p.Key==target.Key) && game.OrderDive(drone,target.Key)!=null,"lost link kept a live target");
            var radio=new Radio(game.ResidentDesk,pilots.Position);
            game.Sweep(pilots,radio);
            Require(radio.Backlog==0 && !Unit(local).Scouting,"blind sweep or jammed operator kept scouting");

            north.Leader.Wound(false,game.Ticks,damage:Profile.Durability(north.Role));
            Require(!game.Jammed(-2,local.Position) && game.JamOrder(Unit(north),north.Position,true)!=null,"wreck still transmitting");
            var parked=south.Position;
            Require(game.Move(Unit(south),parked+Vector2.right*32),"could not displace jammer");
            Advance(180);
            Require(Unit(local).Scouting && south.Position!=parked && !game.Jammed(1,parked),"movement or destruction failed to restore service");
            Advance(Skirmish.JamDuration-180);
            Require(!game.Jammed(-1,point) && game.JamOrder(vehicle,point,true)!=null &&
                game.SetPatrol(drone,hover,true)==null,"timeout did not restore control or enforce cooling");
            Advance(Skirmish.JamCooldown);
            Require(game.DroneSees(pilots,target) && game.JamOrder(vehicle,point,true)==null,"recovery failed");
            Advance(Skirmish.JamDeploy-1);
            Require(game.OrderDive(drone,target.Key)==null,"clear link could not start a dive");
            Advance(1);
            Require(pilots.DroneTarget<0 && drone.FlightState==DroneState.Diving,"committed dive retained guidance");
        }
    }
}
