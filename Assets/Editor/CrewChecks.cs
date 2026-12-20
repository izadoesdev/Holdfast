using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class CrewChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Vehicle crew: "+reason);
        }

        internal static string Run(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true));
            var force=game.Company;
            var tank=game.StageCheck(1,Role.Tank,force.Yard+Vector2.right*70);
            var hull=tank.Leader;
            var card=game.Groups[tank.Id];
            var truck=game.StageCheck(1,Role.Hauler,hull.Position+Vector2.up*8);
            truck.Reserve=0;
            force.Supplies=tank.Stats.RepairCost;
            var plate=tank.Vehicle.Plates;
            var turret=hull.Position.World(game.Map.Natural(hull.Position)+plate.Turret.center.y);
            void Hit(Weapon weapon) => game.Impact(new Shot(turret+Vector3.right*40,turret,-1,game.Ticks,
                true,true,weapon,Strike.Armor),hull,null,false);
            Hit(Weapon.MountedGun);
            Require(hull.DamageTick<0 && hull.Crew.Wounds==0,"a stopped round injured the crew");
            float accuracy=game.VehicleEngagementChance(hull,truck.Leader,40);
            Hit(Weapon.Cannon);
            Require(hull.Crew.GunnerHurt && !hull.Crew.DriverHurt && card.Reports[0].Crew.Wounds==0,
                "turret hit missed the gunner or bypassed the radio");
            var injured=hull.Crew;
            uint state=game.LanFingerprint();
            hull.Crew.Treat();
            Require(game.LanFingerprint()!=state,"crew missing from LAN state");
            hull.Crew=injured;

            // Let the short hit reaction wear off. An empty truck cannot treat the gunner.
            for (int i=0;i<160;i++) game.Tick();
            Require(card.Reports[0].Crew.GunnerHurt && card.Wounded==0 && hull.Crew.GunnerHurt &&
                game.VehicleEngagementChance(hull,truck.Leader,40)<accuracy,"missing report or lasting aim penalty");
            truck.Reserve=truck.Capacity;
            for (int i=0;i<100 && hull.Crew.GunnerHurt;i++) game.Tick();
            Require(!hull.Crew.GunnerHurt && force.Supplies==0 && card.Reports[0].Crew.GunnerHurt &&
                game.VehicleEngagementChance(hull,truck.Leader,40)==accuracy,"paid care, aim or radio delay failed");
            for (int i=0;i<80 && card.Reports[0].Crew.GunnerHurt;i++) game.Tick();
            Require(!card.Reports[0].Crew.GunnerHurt,"recovery never reached the card");

            var carrier=game.StageCheck(1,Role.Warden,hull.Position+Vector2.right*32);
            var driver=carrier.Leader;
            driver.Wound(false,game.Ticks,5,crewSeat:0);
            driver.Wound(false,game.Ticks,5,crewSeat:1);
            Require(driver.Mobile && driver.CrewLost,"lost crew destroyed the hull");
            game.Tick();
            Require(carrier.Wiped && !driver.Mobile,"crewless vehicle kept its orders");

            var lane=new Battlefield(CheckTerrain.Crossing());
            float Progress(Faction faction,bool wounded)
            {
                lane.Routes.NewTick();
                var p=new Section(0,1,Profile.Roster[(int)Role.Warden],"Driver",new Vector2(155.5f,40.5f),
                    -1,lane,4,faction:faction).Leader;
                p.Facing=Vector2.right;
                p.Driver=new RoadUser(p,null);
                if (wounded) p.Wound(false,0,7,crewSeat:0);
                var start=p.Position;
                Require(p.Accept(lane,start+Vector2.right*60,1),"driver refused the test lane");
                for (int t=1;t<=120;t++)
                {
                    lane.Routes.NewTick();
                    p.Previous=p.Position;
                    p.Driver.Begin(p.Position,p.Facing,true,p.RoadTarget,1);
                    p.Step(lane,t);
                }
                return p.Position.x-start.x;
            }
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            {
                float healthy=Progress(faction,false), hurt=Progress(faction,true);
                Require(hurt>0 && hurt<healthy*.8f,faction+" driver wound did not reduce travel");
            }
            return "Vehicle crew injury, radio delay, driving, aim, care and abandonment";
        }
    }
}
