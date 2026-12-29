using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class EwChecks
    {
        internal static void Run(Vale vale)
        {
            DiveDefence();
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,teamCount:4)) { Viewer=-1 };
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
            game.AdvanceTicks(CheckStage.DroneUp);
            Require(game.SetPatrol(drone,hover,true)==null,"remote patrol rejected");
            game.AdvanceTicks(250);
            Require(game.DroneSees(pilots,target) && SeesSmoke() && Unit(local).Scouting,"missing initial feeds");

            var vehicle=Unit(carrier);
            game.Company.Supplies=Skirmish.JamPrice-1;
            Require(game.Interference.Order(vehicle,point,true)!=null && game.Company.Supplies==Skirmish.JamPrice-1,"unfunded deployment");
            game.Company.Supplies=2*Skirmish.JamPrice;
            uint before=game.LanFingerprint();
            Require(game.Interference.Order(drone,pilots.Position,true)!=null && game.Interference.Order(vehicle,point+Vector2.right,true)!=null &&
                game.Interference.Order(vehicle,point,false)==null && game.LanFingerprint()==before,"invalid order or preview spent supplies");
            Require(game.Interference.Order(vehicle,point,true)==null && game.Interference.Order(vehicle,point,true)!=null &&
                game.Company.Supplies==Skirmish.JamPrice,"deployment charged twice");
            game.Company.Supplies+=Skirmish.JamPrice;
            Require(game.LanFingerprint()!=before,"deployment missing from LAN agreement at equal supplies");
            Require(game.Interference.Order(Unit(north),north.Position,true)==null && game.Interference.Order(Unit(south),south.Position,true)==null,
                "another faction could not deploy");
            game.AdvanceTicks(Skirmish.JamDeploy-1);
            Require(!game.Interference.Jammed(-1,point) && drone.Scouting,"jammed during setup");
            game.AdvanceTicks(1);
            var edge=point+Vector2.down*Skirmish.JamRadius;
            Require(!game.Interference.Jammed(1,point) && game.Interference.Jammed(-1,edge) && !game.Interference.Jammed(-1,edge+Vector2.down) &&
                game.Interference.Jammed(2,point) && game.Interference.Jammed(-2,point) && !game.Interference.Jammed(2,south.Position),"wrong side or radius");
            var visible=new List<VisibleEnemy>();
            game.VisibleEnemies(1,visible);
            Require(!drone.Scouting && pilots.DroneTask==Patrol.Returning && !game.DroneContact(pilots,target.Key) && !SeesSmoke() &&
                !visible.Exists(p=>p.Key==target.Key) && game.OrderDive(drone,target.Key)!=null,"lost link kept a live target");
            var radio=new Radio(game.ResidentDesk,pilots.Position);
            game.Sweep(pilots,radio);
            Require(radio.Backlog==0 && !Unit(local).Scouting,"blind sweep or jammed operator kept scouting");

            north.Leader.Wound(false,game.Ticks,damage:Profile.Durability(north.Role));
            Require(!game.Interference.Jammed(-2,local.Position) && game.Interference.Order(Unit(north),north.Position,true)!=null,"wreck still transmitting");
            var parked=south.Position;
            Require(game.Move(Unit(south),parked+Vector2.right*32),"could not displace jammer");
            game.AdvanceTicks(180+CheckStage.DroneUp);
            Require(Unit(local).Scouting && south.Position!=parked && !game.Interference.Jammed(1,parked),"movement or destruction failed to restore service");
            game.AdvanceTicks(Skirmish.JamDuration-180);
            Require(!game.Interference.Jammed(-1,point) && game.Interference.Order(vehicle,point,true)!=null &&
                game.SetPatrol(drone,hover,true)==null,"timeout did not restore control or enforce cooling");
            game.AdvanceTicks(Skirmish.JamCooldown);
            Require(game.DroneSees(pilots,target) && game.Interference.Order(vehicle,point,true)==null,"recovery failed");
            game.AdvanceTicks(Skirmish.JamDeploy-1);
            Require(game.OrderDive(drone,target.Key)==null,"clear link could not start a dive");
            Require(vehicle.IncomingAt==game.Ticks,"targeted vehicle missed the launch warning");
            game.AdvanceTicks(1);
            Require(pilots.DroneTarget<0 && drone.FlightState==DroneState.Diving,"committed dive retained guidance");
        }

        static void DiveDefence()
        {
            var field=CheckTerrain.Flat();
            bool stopped=false,passed=false;
            for (int seed=0;seed<32 && !(stopped && passed);seed++)
            {
                var game=field.Duel(seed:seed);
                var at=field.Size.Center;
                var truck=game.StageCheck(1,Role.Hauler,at).Leader;
                var escort=game.StageCheck(1,Role.Line,at+Vector2.up*22);
                var (pilots,drone)=game.Stage(-1,Role.Drone,at+Vector2.left*166);
                pilots.HoldFire=true;
                escort.HoldFire=seed==0;
                game.AdvanceTicks(CheckStage.DroneUp);
                Require(game.SetPatrol(drone,at+Vector2.left*48,true)==null,"escort trial patrol refused");
                game.AdvanceTicks(220);
                truck.Team.Reserve=escort.Reserve=0;
                int rounds=0,spent=0;
                foreach (var p in escort.People) spent+=p.Ammo;
                Require(game.OrderDive(drone,truck.Key)==null,"escort trial dive refused");
                for (int i=0;i<200 && drone.FlightState==DroneState.Diving;i++)
                {
                    game.Tick();
                    foreach (var shot in game.Shots)
                        if (shot.Tick==game.Ticks && shot.Side==1 && shot.AirDefence)
                        {
                            Require(shot.Impact.y>game.Map.Elevation(at)+5 && !new Shot(shot).AirDefence,
                                "a tracer missed the sky or revealed an unseen shooter");
                            ++rounds;
                        }
                }
                foreach (var p in escort.People) spent-=p.Ammo;
                Require(rounds==spent && (seed==0 ? rounds==0 : rounds>0 && rounds<=escort.People.Length),
                    $"escort fired {rounds} tracers for {spent} cartridges on seed {seed}");
                Require(drone.FlightState==DroneState.Refitting && game.AllShells.Count>0 &&
                    game.AllShells[game.AllShells.Count-1].Landing.Ground()==pilots.DronePoint,"missing burst at fall");
                bool fell=Vector2.Distance(pilots.DronePoint,at)>5;
                Require(seed!=0 || !fell,"a silent escort stopped the aircraft");
                if (seed!=0) { stopped|=fell; passed|=!fell; }
            }
            Require(stopped && passed,"a squad always or never stopped a dive");
        }
    }
}
