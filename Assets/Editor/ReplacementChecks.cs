using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class ReplacementChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static void Advance(Skirmish game,int ticks)
        {
            for (int i=0;i<ticks;++i) game.Tick();
        }

        // Exercise actual body recovery, without recruiting a medic or changing
        // the commander's production budget during the timing checks.
        static void Recover(Skirmish game,Person p)
        {
            var medic=new Section(0,p.Team.Side,Role.Medic,"Recovery",p.Position,-1,game.Map,900).Leader;
            medic.Assist(game.Map,p,p.Position);
            for (int i=1;i<=100 && !p.Recovered;++i) medic.Step(game.Map,i);
            Require(p.Recovered && p.Health==Condition.Dead && p.Helper==null,"Recovery fixture failed");
        }

        static int LineShare(Force f) =>
            Mathf.CeilToInt((float)f.UnitCost(Role.Line)/Profile.Roster[(int)Role.Line].Members);

        static void Relief()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var team=game.StageCheck(1,Role.Line,f.Yard+Vector2.right*44);
            var lost=team.People[1];
            lost.Health=Condition.Dead;
            Recover(game,lost);
            f.Personnel=1;
            f.Supplies=LineShare(f);
            Advance(game,60);
            Require(team.ReplacementDue==0,"Ordinary replacement started beyond the assembly area");

            foreach (var member in team.People) member.Position+=new Vector2(-30,-6);
            Advance(game,220);
            var recruit=team.People[1];
            Require(game.PersonIndex(recruit.Key)==lost.Key && game.PersonIndex(lost.Key)<0 &&
                game.PersonIndex(recruit.Key+1)<0,"Contact lookup lost a replacement or reused a retired identity");
            Require(recruit!=lost && recruit.Experience==0 && f.Supplies==0 && f.Personnel==0 &&
                Vector2.Distance(recruit.Position,f.Yard)<=20,"Relief failed inside the assembly area");

            foreach (var role in new[]{Role.Line,Role.Medic})
            {
                var helpers=game.StageCheck(1,role,f.Yard+Vector2.right*30);
                var helper=Array.Find(helpers.People,p=>p.Kit.Carried!=Special.Dressing);
                var patient=Array.Find(helpers.People,p=>p!=helper);
                patient.Position=helper.Position+Vector2.right*.4f;
                patient.Health=Condition.Injured;
                int before=helper.Experience;
                helper.Assist(game.Map,patient);
                int elapsed=0;
                while (patient.Helper!=null && elapsed<180) helper.Step(game.Map,++elapsed);
                int normal=(role==Role.Medic ? 4 : 8)*Production.TicksPerSecond;
                Require(Mathf.Abs(elapsed-normal)<=2 && helper.Experience==before+16 &&
                    patient.Health==Condition.Fit && patient.Fatigue==.2f,"First aid failed for "+role);
            }

            recruit.Duty=Duty.Resting;
            recruit.Health=Condition.Exhausted;
            recruit.RestUntil=game.Ticks+40;
            recruit.Fatigue=.5f;
            recruit.Strain=.15f;
            recruit.InTrench=true;
            recruit.Step(game.Map,game.Ticks+1);
            Require(recruit.Health==Condition.Fit && recruit.Fatigue<.5f && recruit.Strain<.15f,
                "Rest did not help an exhausted recruit in a trench");
        }

        static void FieldRelief(Role role)
        {
            var layout=Vale.Load();
            Array.Clear(layout.levels,0,layout.levels.Length);
            layout.props=new[]{new Vale.Prop { model="PostOffice",x=210,z=211,size=1,radius=4 }};
            var game=new Skirmish(layout);
            game.StageEncounter(0);
            var house=game.Map.Structures.Find(b=>b.Model=="PostOffice");
            var team=game.StageCheck(1,role,house.Door);
            var group=game.Groups[team.Id];
            var lost=team.People[1];
            lost.Health=Condition.Dead;
            lost.Position=game.Rival.Yard;
            var survivor=team.Leader;
            survivor.Position=survivor.Previous=house.Door;
            Require(game.Garrison(group,house),"Garrison refused the survivor");
            for (int i=0;i<400 && (!survivor.AtPost || team.MembersInTransit || group.Dead==0);i++) game.Tick();
            Require(survivor.AtPost && group.Dead==1 && !lost.Recovered,"Missing unrecovered casualty");
            var carrier=game.StageCheck(1,Role.IFV,house.Door+(house.Door-house.Center).normalized*6);
            carrier.Reserve=0;
            game.Company.Personnel=1;
            game.Company.Supplies=team.Stats.ReplacementCost;
            Advance(game,20);
            Require(team.ReplacementDue==0,"Empty carrier provided relief");
            carrier.Reserve=carrier.Capacity;
            Advance(game,20);
            int due=team.ReplacementDue, order=team.LastOrder;
            Require(due>game.Ticks,"Stocked carrier did not start relief");
            game.Stop(group);
            Advance(game,due-game.Ticks);
            var recruit=team.People[1];
            Require(recruit.MemberRole==lost.MemberRole && recruit.Ammo>0,"Replacement lost the rifle kit for "+role);
            Require(team.LastOrder>order && recruit!=lost && !recruit.Inside && recruit.Building==house &&
                recruit.Post>=0 && survivor.AtPost,"Hold restarted the muster or bypassed the door");
            for (int i=0;i<400 && !recruit.AtPost;i++) game.Tick();
            Require(recruit.AtPost && recruit.Post!=survivor.Post && house.Holders[recruit.Post]==recruit &&
                group.Fallen.Count==1 && !group.Fallen[0].Recovered,"Garrison failed to admit the replacement");
        }

        static void CommandHandover()
        {
            var game=new Skirmish(Vale.Load());
            game.StageEncounter(0);
            var team=game.Sections(1)[0];
            var lost=team.Leader;
            lost.Health=Condition.Dead;
            Recover(game,lost);
            game.Company.Personnel=1;
            game.Company.Supplies=LineShare(game.Company);
            Advance(game,80);
            Require(team.ReplacementDue>game.Ticks,"Missing command replacement");
            var acting=team.Leader;
            acting.FireUntil=team.ReplacementDue+60;
            Advance(game,team.ReplacementDue-game.Ticks-1);
            var before=team.Position;
            game.Tick();
            Require(team.People[0]!=lost && team.Leader==acting && (team.Position-before).sqrMagnitude<.01f,
                "Recruit moved the command point during contact");
            Advance(game,50);
            var group=game.Groups[team.Id];
            Require(team.Leader==acting && group.LeaderSlot==acting.Slot && group.Reports[0].Key==team.People[0].Key,
                "The first roll call missed the recruit or transferred command during contact");
            int lastReport=group.Reports[acting.Slot].At;
            for (int i=0;i<80 && group.LeaderSlot==acting.Slot;i++) game.Tick();
            Require(team.Leader==team.People[0] && group.LeaderSlot==0,"Quiet team did not hand over");
            Require(group.Reports[acting.Slot].At>=lastReport,"Handover replayed an older member report");
        }

        static void BaseReports(bool reported)
        {
            var game=new Skirmish(Vale.Load());
            game.StageEncounter(0);
            var team=game.Sections(1)[0];
            var lost=team.People[1];
            lost.Health=Condition.Dead;
            Recover(game,lost);
            game.Company.Personnel=1;
            game.Company.Supplies=LineShare(game.Company);
            Advance(game,80);
            Require(team.ReplacementDue>game.Ticks,"Missing muster");
            Advance(game,team.ReplacementDue-game.Ticks-1);
            // Keep the visitor outside the team's close glance and defer its
            // next full scan for one tick. Only the desk report differs.
            var visitor=game.StageCheck(-1,Role.Line,game.Company.Yard+Vector2.up*29).Leader;
            foreach (var person in game.People) person.NextCheck=game.Ticks+2;
            if (reported)
                game.Headquarters.Receive(new Sighting(visitor.Key,game.Ticks,"Watch",visitor.Position,visitor.Facing,visitor.Team.Stats),game.Ticks);
            game.Tick();
            Require(game.Headquarters.Contacts.ContainsKey(visitor.Key)==reported &&
                (team.People[1]==lost)==reported && game.Personnel==(reported ? 1 : 0),
                "Replacement ignored base reports or used hidden positions");
        }

        static void TwoVacancies()
        {
            var game=new Skirmish(Vale.Load());
            game.StageEncounter(0);
            var team=game.Sections(1)[0];
            var first=team.People[2];
            var second=team.People[1];
            game.Company.Personnel=1;
            game.Company.Supplies=LineShare(game.Company);
            first.Health=Condition.Dead;
            Recover(game,first);
            Advance(game,80);
            int due=team.ReplacementDue;
            Require(due>game.Ticks,"Missing first muster");
            second.Health=Condition.Dead;
            Recover(game,second);
            Advance(game,due-game.Ticks);
            Require(game.Groups[team.Id].Reports[1].Recovered && team.People[1]==second &&
                team.People[2]!=first && game.Personnel==0,"Newer vacancy took the first recruit");
        }

        static void LastReturn()
        {
            var game=new Skirmish(Vale.Load());
            game.StageEncounter(0);
            var unit=game.Sections(1)[0];
            var group=game.Groups[unit.Id];
            foreach (var member in unit.People) member.Health=Condition.Dead;
            Advance(game,80);
            var final=group.People;
            int last=group.ReportedAt, lost=group.LostAt;
            Require(unit.Wiped && lost>=0 && group.Fallen.Count==final.Length,"missing final roll call");
            var person=unit.People[0];
            var medic=game.StageCheck(1,Role.Medic,person.Position).Leader;
            foreach (var member in medic.Team.People) member.NextCheck=int.MaxValue;
            medic.Assist(game.Map,person,tick:game.Ticks);
            for (int i=0;i<400 && !person.Recovered;i++) game.Tick();
            Require(person.Recovered && !group.Reports[0].Recovered,"late recovery missed the radio delay");
            Advance(game,80);
            Require(!final[0].Recovered && group.Reports[0].Recovered && group.ReportedAt==last &&
                group.LostAt==lost && group.Dead==final.Length && game.Headquarters.Fatalities==final.Length &&
                group.Fallen.Count==final.Length && group.Fallen[0].Key==person.Key && group.Fallen[0].Recovered &&
                group.Service[0].Latest.What==Milestone.Recovered,"late recovery changed losses or revived the unit");
        }

        public static void Run()
        {
            // Both squads must wait for their replacements without an AI order interrupting assembly.
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Conquest,versus:true));
            var forces=new[]{game.Company,game.Rival};
            var lost=new Person[2];
            int count=game.People.Count;
            for (int i=0;i<2;++i)
            {
                var f=forces[i];
                f.Personnel=2;
                f.Supplies=2*LineShare(f);
                var p=lost[i]=game.Sections(f.Side)[0].People[1];
                p.Experience=63;
                p.Injuries=2;
                p.Health=Condition.Dead;
                Recover(game,p);
            }
            Advance(game,80);
            foreach (var f in forces)
            {
                var s=game.Sections(f.Side)[0];
                Require(s.ReplacementDue>game.Ticks && f.Supplies==2*LineShare(f) && f.Personnel==2,
                    $"{f.Faction} replacement due {s.ReplacementDue} at {game.Ticks}, {f.Supplies} supplies, {f.Personnel} people, {(s.Position-f.Yard).magnitude:F1} m from home");
            }
            Advance(game,210); // Before first inbound truck.
            for (int i=0;i<2;++i)
            {
                var f=forces[i];
                var s=game.Sections(f.Side)[0];
                var desk=i==0 ? game.Headquarters : game.ResidentDesk;
                var g=desk.Units[0];
                var old=lost[i];
                var next=s.People[1];
                Require(next!=old && next.Key!=old.Key && next.Name!=old.Name && next.Experience==0 &&
                    next.Health==Condition.Fit && old.Health==Condition.Dead,
                    $"{f.Faction} at {game.Ticks}, due {s.ReplacementDue}, {old.Key}/{old.Name} {old.Health} to {next.Key}/{next.Name} {next.Health}, XP {next.Experience}, {s.Position}");
                Require(game.People.Count==count && game.People[old.Key]==next && s.People.Length==6 &&
                    g.People[1].Key==next.Key && g.Present==6 && g.Dead==0,"World or radio roster out of sync");
                Require(desk.Fatalities==1 && g.Fallen.Count==1 && g.Fallen[0].Name==old.Name &&
                    g.Fallen[0].Experience==63 && g.Fallen[0].Injuries==2 && g.Fallen[0].Recovered,"Lost service record");
                Require(f.Supplies==LineShare(f) && f.Personnel==1 && s.LastOrder==0 && f.Count==game.OpeningCount,"Wrong debit or forced order");
            }
            Advance(game,240);
            int balance=LineShare(game.Company)+DeliverySchedule.Stores;
            Require(game.Supplies==balance && game.Personnel==1+DeliverySchedule.FirstRecruits,
                "Full section charged twice");
            var replacement=game.Sections(1)[0].People[1];
            replacement.Health=Condition.Dead;
            Advance(game,260);
            Require(game.Headquarters.Fatalities==2 && game.Groups[0].Fallen.Count==2 &&
                game.Groups[0].Fallen[1].Key==replacement.Key && !game.Groups[0].Fallen[1].Recovered &&
                game.Groups[0].Dead==0 && game.Sections(1)[0].People[1]!=replacement &&
                game.Supplies==balance-LineShare(game.Company) && game.Personnel==DeliverySchedule.FirstRecruits,
                "Unrecovered death lost its record or blocked a second replacement");

            var blocked=new Skirmish(Vale.Load());
            foreach (var unit in blocked.Sections(1)) if (!unit.Stats.Human) unit.Isolated=true;
            var team=blocked.Sections(1)[0];
            var casualty=team.People[0];
            casualty.Health=Condition.Dead;
            Recover(blocked,casualty);
            int share=LineShare(blocked.Company);
            blocked.Company.Supplies=share;
            Advance(blocked,70);
            Require(team.ReplacementDue==0,"No personnel");
            blocked.Company.Personnel=1;
            blocked.Company.Supplies=share-1;
            Advance(blocked,20);
            Require(team.ReplacementDue==0,"Insufficient supplies");
            blocked.Company.Supplies=share;
            Advance(blocked,20);
            Require(team.ReplacementDue>blocked.Ticks,"Didn't resume after funding");
            blocked.Company.Sites[0].Capture=.8f;
            Advance(blocked,10);
            Require(team.ReplacementDue==0,"Contested base kept progress");
            blocked.Company.Sites[0].Capture=0;
            blocked.Company.Sites[0].Lost=true;
            Advance(blocked,10);
            Require(team.ReplacementDue==0,"Lost base served recruits");
            blocked.Company.Sites[0].Lost=false;
            team.Leader.Position=blocked.Rival.Yard;
            Advance(blocked,10);
            Require(team.ReplacementDue==0 && blocked.Supplies==share && blocked.Personnel==1,"Field replacement");
            foreach (var member in team.People) member.Health=Condition.Dead;
            Advance(blocked,260);
            Require(team.Wiped && blocked.Groups[0].Dead==6 && blocked.Headquarters.Fatalities==6 &&
                team.People[0]==casualty,"Wiped section revived");
            Relief();
            FieldRelief(Role.Sniper);
            FieldRelief(Role.Engineer);
            FieldRelief(Role.Scout);
            CommandHandover();
            TwoVacancies();
            LastReturn();
            BaseReports(false);
            BaseReports(true);
            Debug.Log("Replacement checks passed");
        }
    }
}
