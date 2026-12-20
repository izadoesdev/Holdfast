using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class VeteransChecks
    {
        static void Check(bool condition,string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static void Run(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,teamCount:3,aiMask:0));
            var target=game.Teams(-1)[0].Leader;
            var crew=game.StageCheck(1,Role.Mortar,Vector2.Lerp(game.Company.Yard,target.Position,.7f));
            int before=crew.Leader.Experience;
            void Fire() => game.QueueShell(crew,new FireMission { Effect=true },crew.Position.World(1),
                target.Position,120,true,false);
            Fire();
            game.Tick();
            Check(crew.Leader.Experience==before,"Blind fire trained the crew");
            game.Headquarters.Receive(new Sighting(target,game.Ticks,"Scout"),game.Ticks);
            Fire();
            game.Tick();
            Check(crew.Leader.Experience>before,"Plotted fire on a reported enemy gave no experience");

            foreach (var force in game.Armies)
            {
                int side=force.Side;
                var unit=game.Teams(side)[0];
                var group=game.Desk(side).Units[unit.Id];
                var radio=game.RadioFor(side);
                var leader=unit.Leader;
                var near=unit.People[1];
                var far=unit.People[2];
                var down=unit.People[3];
                near.Position=leader.Position+Vector2.right;
                far.Position=leader.Position+Vector2.right*(Radio.VoiceReach+1);
                down.Health=Condition.Unable;
                leader.Experience=ServiceRecord.VeteranXP-1;
                near.Experience=Person.FieldExperienceLimit-1;
                int apart=far.Experience, hurt=down.Experience;
                var camp=leader.Position+Vector2.up*240;
                int delay=Radio.Delay(unit,camp,false);
                int tick=game.Ticks;
                void Relay(Person subject)
                {
                    leader.See(subject,tick);
                    radio.Share(leader,false);
                    radio.Advance(tick+=24);
                }
                Relay(near);
                Check(leader.Experience<ServiceRecord.VeteranXP,"Friendly contact earned a promotion");
                var enemy=game.Teams(side==1 ? 2 : 1)[1];
                Relay(enemy.Leader);
                int earned=leader.Experience;
                Check(earned>=ServiceRecord.VeteranXP && Radio.Delay(unit,camp,false)<delay &&
                    near.Experience==Person.FieldExperienceLimit && far.Experience==apart && down.Experience==hurt,
                    $"Field credit or veteran command failed for {force.Faction}");
                Check(group.Reports[0].Experience<ServiceRecord.VeteranXP,"Promotion outran the roll call");
                Relay(enemy.People[1]);
                Check(leader.Experience==earned,"Multiple contacts stacked in one engagement");
                radio.Report(unit,false);
                radio.Advance(tick+=100);
                Check(group.Reports[0].Experience==earned && group.Service[0].Latest.What==Milestone.Promoted,
                    "Reported promotion missing from the service record");
                down.ReceiveAid(1);
                down.Position=near.Position;
                tick=leader.NextFieldExperience;
                radio.Advance(tick);
                Relay(enemy.People[2]);
                Check(leader.Experience>earned && down.Experience>hurt && near.Experience==Person.FieldExperienceLimit,
                    "Recovered squadmate missed the next contact or the field cap failed");
                leader.Health=near.Health=Condition.Unable;
                Check(Radio.Delay(unit,camp,false)>=delay,"Incapacitated veterans still ran the radio");

                var driver=game.Teams(side)[2].Leader;
                int prior=driver.Experience;
                driver.See(enemy.People[3],tick);
                radio.Share(driver,false);
                radio.Advance(tick+24);
                Check(driver.Experience>prior,"A vehicle crew could not earn experience");
            }
        }
    }
}
