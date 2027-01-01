using System;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class ReplacementChecks
    {
        const int BeforeDelivery=DeliverySchedule.First*Production.TicksPerSecond-1;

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

        static void PlaygroundRelief()
        {
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Playground));
            var squad=game.StageCheck(1,Role.Line,game.Company.Yard+Vector2.right*12);
            var first=squad.People[0];
            first.Health=Condition.Dead;
            Recover(game,first);
            Require(game.Wait(()=>squad.People[0]!=first,60),"no replacement at the yard");
            var move=LanStateChecks.Transfer(game,game,BattleOrder.Restage(squad,game.Company.Yard+Vector2.right*24));
            var remove=LanStateChecks.Transfer(game,game,BattleOrder.TakeAway(squad));
            Require(move.Apply(game).Ok && squad.Safe,"could not move the replacement's squad");
            Require(!remove.Apply(game).Ok && !game.Sections(1)[^1].Safe,"a late removal took the new squad");
        }

        static void Relief()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var f=game.Company;
            var team=game.StageCheck(1,Role.Line,f.Yard+Vector2.right*44);
            var lost=team.People[1];
            lost.Health=Condition.Dead;
            Recover(game,lost);
            f.Personnel=1;
            f.Supplies=LineShare(f);
            game.AdvanceTicks(60);
            Require(team.ReplacementDue==0,"Ordinary replacement started beyond the assembly area");
            var waits=game.ReplacementWaits(game.Desk(1).Units[team.Id]);
            Require(waits=="Replacement: stop by a base or supply truck",$"the card gave the reason as: {waits}");

            foreach (var member in team.People) member.Position+=new Vector2(-30,-6);
            game.AdvanceTicks(BeforeDelivery-game.Ticks);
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
                float fatigue=patient.Fatigue=.6f;
                float seconds=Laws.AidSeconds(patient.WoundSite,patient.Health,role==Role.Medic);
                int normal=Mathf.CeilToInt(seconds/Skirmish.Step);
                int before=helper.Experience;
                helper.Assist(game.Map,patient);
                int elapsed=0;
                while (patient.Helper!=null && elapsed<=normal+2) helper.Step(game.Map,++elapsed);
                Require(Mathf.Abs(elapsed-normal)<=2 && helper.Experience==before+16 &&
                    patient.Health==Condition.Fit && patient.Fatigue==fatigue,"First aid failed for "+role);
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
            var game=layout.Encounter();
            var house=game.Map.Structures.Find(b=>b.Model=="PostOffice");
            var (team,group)=game.Stage(1,role,house.Door);
            var lost=team.People[1];
            lost.Health=Condition.Dead;
            lost.Position=game.Rival.Yard;
            var survivor=team.Leader;
            survivor.Position=survivor.Previous=house.Door;
            Require(game.Garrison(group,house),"Garrison refused the survivor");
            Require(game.AdvanceUntil(500,()=>survivor.AtPost && !team.MembersInTransit && group.Dead!=0) && survivor.AtPost &&
                group.Dead==1 && !lost.Recovered,"Missing unrecovered casualty");
            var carrier=game.StageCheck(1,Role.IFV,house.Door+(house.Door-house.Center).normalized*6);
            carrier.Reserve=0;
            game.Company.Personnel=1;
            game.Company.Supplies=Mathf.CeilToInt((float)game.Company.UnitCost(role)/team.People.Length);
            game.AdvanceTicks(20);
            Require(team.ReplacementDue==0,"Empty carrier provided relief");
            carrier.Reserve=carrier.Capacity;
            game.AdvanceTicks(20);
            int due=team.ReplacementDue, order=team.LastOrder;
            Require(due>game.Ticks,"Stocked carrier did not start relief");
            game.Stop(group);
            game.AdvanceTicks(due-game.Ticks);
            var recruit=team.People[1];
            Require(recruit.MemberRole==lost.MemberRole && recruit.Ammo>0,"Replacement lost the rifle kit for "+role);
            Require(team.LastOrder>order && recruit!=lost && !recruit.Inside && recruit.Building==house &&
                recruit.Post>=0 && survivor.AtPost,"Hold restarted the muster or bypassed the door");
            Require(game.AdvanceUntil(400,()=>recruit.AtPost) && recruit.Post!=survivor.Post &&
                house.Holders[recruit.Post]==recruit && group.Fallen.Count==1 && !group.Fallen[0].Recovered,
                "Garrison failed to admit the replacement");
        }

        // A man who joins a squad in a trench takes the post that is empty. He does not stand beside it, out in the open.
        static void TrenchRelief()
        {
            // Nobody else in the yard to stand on a post.
            var game=new Skirmish(Vale.Load(),new MatchRules(BattleMode.Playground));
            var at=game.Company.Yard+new Vector2(12,0);
            game.Map.Excavate(at-Vector2.right*9,at+Vector2.right*9,1);
            var team=game.StageCheck(1,Role.Line,at-Vector2.up*6);
            var unit=game.Groups[team.Id];
            var selected=new System.Collections.Generic.List<Group> { unit };
            var posts=new System.Collections.Generic.List<Vector2>();
            game.PlanOccupation(selected,at,posts);
            // With a front drawn by the player as well.
            Require(game.OccupyTrench(selected,posts,false,Vector2.up) && game.Wait(()=>unit.Trench.posted==unit.Present,60),
                "the squad never took its posts");
            var lost=team.People[1];
            // Off the post, so whoever fetches him doesn't stand on it.
            lost.Position=lost.Previous=at-Vector2.up*8;
            lost.Health=Condition.Dead;
            Recover(game,lost);
            Require(game.Wait(()=>team.People[1]!=lost,90),"no replacement in the trench: "+game.ReplacementWaits(unit));
            var recruit=team.People[1];
            Require(game.Wait(()=>recruit.AtTrench && unit.Trench.posted==unit.Present,30),
                $"the new man has no post: {unit.Trench.posted}/{unit.Present} posted, {unit.Activity}");
        }

        // An opening squad at its base that has lost one man and mustered his replacement.
        static (Skirmish game,Section team,Person lost) Vacancy(int slot)
        {
            var game=Vale.Load().Encounter();
            var team=game.Sections(1)[0];
            var lost=team.People[slot];
            lost.Health=Condition.Dead;
            Recover(game,lost);
            game.Company.Personnel=1;
            game.Company.Supplies=LineShare(game.Company);
            game.AdvanceTicks(80);
            Require(team.ReplacementDue>game.Ticks,"Missing muster");
            return (game,team,lost);
        }

        static void CommandHandover()
        {
            var (game,team,lost)=Vacancy(0);
            var acting=team.Leader;
            acting.FireUntil=team.ReplacementDue+60;
            game.AdvanceTicks(team.ReplacementDue-game.Ticks-1);
            var before=team.Position;
            game.Tick();
            Require(team.People[0]!=lost && team.Leader==acting && (team.Position-before).sqrMagnitude<.01f,
                "Recruit moved the command point during contact");
            game.AdvanceTicks(50);
            var group=game.Groups[team.Id];
            Require(team.Leader==acting && group.LeaderSlot==acting.Slot && group.Reports[0].Key==team.People[0].Key,
                "The first roll call missed the recruit or transferred command during contact");
            int lastReport=group.Reports[acting.Slot].At;
            Require(game.AdvanceUntil(80,()=>group.LeaderSlot!=acting.Slot) && team.Leader==team.People[0] && group.LeaderSlot==0,
                "Quiet team did not hand over");
            Require(group.Reports[acting.Slot].At>=lastReport,"Handover replayed an older member report");
        }

        static void BaseReports(bool reported)
        {
            var (game,team,lost)=Vacancy(1);
            game.AdvanceTicks(team.ReplacementDue-game.Ticks-1);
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
            var game=Vale.Load().Encounter();
            var team=game.Sections(1)[0];
            var first=team.People[2];
            var second=team.People[1];
            game.Company.Personnel=1;
            game.Company.Supplies=LineShare(game.Company);
            first.Health=Condition.Dead;
            Recover(game,first);
            game.AdvanceTicks(80);
            int due=team.ReplacementDue;
            Require(due>game.Ticks,"Missing first muster");
            second.Health=Condition.Dead;
            Recover(game,second);
            game.AdvanceTicks(due-game.Ticks);
            Require(game.Groups[team.Id].Reports[1].Recovered && team.People[1]==second &&
                team.People[2]!=first && game.Personnel==0,"Newer vacancy took the first recruit");
        }

        static void LastReturn()
        {
            var game=Vale.Load().Encounter();
            var unit=game.Sections(1)[0];
            var group=game.Groups[unit.Id];
            foreach (var member in unit.People) member.Health=Condition.Dead;
            game.AdvanceTicks(80);
            var final=group.People;
            int last=group.ReportedAt, lost=group.LostAt;
            Require(unit.Wiped && lost>=0 && group.Fallen.Count==final.Length,"missing final roll call");
            var person=unit.People[0];
            var medic=game.StageCheck(1,Role.Medic,person.Position).Leader;
            foreach (var member in medic.Team.People) member.NextCheck=int.MaxValue;
            medic.Assist(game.Map,person,tick:game.Ticks);
            Require(game.AdvanceUntil(400,()=>person.Recovered) && !group.Reports[0].Recovered,
                "late recovery missed the radio delay");
            game.AdvanceTicks(80);
            Require(!final[0].Recovered && group.Reports[0].Recovered && group.ReportedAt==last &&
                group.LostAt==lost && group.Dead==final.Length && game.Headquarters.Fatalities==final.Length &&
                group.Fallen.Count==final.Length && group.Fallen[0].Key==person.Key && group.Fallen[0].Recovered &&
                group.Service[0].Latest.What==Milestone.Recovered,"late recovery changed losses or revived the unit");
        }

        public static void Run()
        {
            // Both squads must wait for their replacements without an AI order interrupting assembly.
            var game=Vale.Load().Encounter();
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
            game.AdvanceTicks(80);
            foreach (var f in forces)
            {
                var s=game.Sections(f.Side)[0];
                Require(s.ReplacementDue>game.Ticks && f.Supplies==2*LineShare(f) && f.Personnel==2,
                    $"{f.Faction} replacement due {s.ReplacementDue} at {game.Ticks}, {f.Supplies} supplies, {f.Personnel} people, {(s.Position-f.Yard).magnitude:F1} m from home");
            }
            var waiting=game.Sections(1)[0];
            var walk=waiting.Arrival;
            int identity=waiting.RecruitKey;
            Require(walk!=null && identity!=lost[0].Key && game.PersonIndex(identity)<0,"March replaced a casualty before roll call");
            int due=waiting.ReplacementDue;
            var onWay=walk.At(game.Ticks,1);
            var last=walk.At(due-1,1);
            var post=game.Company.Sites[0];
            var flap=Footprint.ToLocal(walk.At(0,0).Position,post.Position,post.Yaw);
            Require(onWay.Pose==Duty.Moving && (onWay.Position-last.Position).sqrMagnitude>0 &&
                flap.y<0 && Mathf.Abs(flap.x)<Blueprint.FrontGap && game.Map.Routes.Free(last.Position,Travel.Foot),
                "Recruit missed the walk from the post");
            game.AdvanceTicks(due-game.Ticks);
            var admitted=waiting.People[walk.Slot];
            Require(admitted.Key==identity && waiting.Arrival==null &&
                Vector2.Distance(admitted.Position,last.Position)<=last.Speed*Skirmish.Step+.001f &&
                Vector2.Dot(last.Facing,admitted.Facing)>.99f,"Recruit jumped at the end of his walk");
            game.AdvanceTicks(BeforeDelivery-game.Ticks);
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
            game.AdvanceTicks(240);
            int balance=LineShare(game.Company)+DeliverySchedule.Stores;
            Require(game.Supplies==balance && game.Personnel==1+DeliverySchedule.FirstRecruits,
                "Full section charged twice");
            var replacement=game.Sections(1)[0].People[1];
            replacement.Health=Condition.Dead;
            int end=game.Ticks+260;
            Require(game.AdvanceUntil(260,()=>game.Sections(1)[0].People[1]!=replacement),"No second recruit");
            var group=game.Groups[0];
            var arriving=game.FriendlyMotion(group,1,1);
            Require(game.Headquarters.LeftBehind.Count==1,"Recovered man returned or unrecovered body lost");
            var body=game.Headquarters.LeftBehind[0];
            Require(body.group==group && body.slot==1 && body.key==replacement.Key && body.pose.Dead &&
                body.pose.Position==replacement.Position && !arriving.Dead && arriving.Position!=body.pose.Position,
                "Recruit and fallen man shared a pose at handover");
            game.AdvanceTicks(end-game.Ticks);
            Require(game.Headquarters.LeftBehind[0].pose.Position==replacement.Position,"Body moved with recruit");
            Require(game.Headquarters.Fatalities==2 && game.Groups[0].Fallen.Count==2 &&
                game.Groups[0].Fallen[1].Key==replacement.Key && !game.Groups[0].Fallen[1].Recovered &&
                game.Groups[0].Dead==0 && game.Sections(1)[0].People[1]!=replacement &&
                game.Supplies==balance-LineShare(game.Company) && game.Personnel==DeliverySchedule.FirstRecruits,
                "Unrecovered death lost its record or blocked a second replacement");

            var blocked=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            foreach (var unit in blocked.Sections(1)) if (!unit.Stats.Human) unit.Isolated=true;
            var team=blocked.Sections(1)[0];
            var casualty=team.People[0];
            casualty.Health=Condition.Dead;
            Recover(blocked,casualty);
            int share=LineShare(blocked.Company);
            blocked.Company.Personnel=0;
            blocked.Company.Supplies=share;
            blocked.AdvanceTicks(70);
            Require(team.ReplacementDue==0,"No personnel");
            blocked.Company.Personnel=1;
            blocked.Company.Supplies=share-1;
            blocked.AdvanceTicks(20);
            Require(team.ReplacementDue==0,"Insufficient supplies");
            blocked.Company.Supplies=share;
            blocked.AdvanceTicks(20);
            Require(team.ReplacementDue>blocked.Ticks,"Didn't resume after funding");
            blocked.Company.Sites[0].Capture=.8f;
            blocked.AdvanceTicks(10);
            Require(team.ReplacementDue==0 && team.Arrival==null,"Contested base kept progress");
            blocked.Company.Sites[0].Capture=0;
            blocked.Company.Sites[0].Lost=true;
            blocked.AdvanceTicks(10);
            Require(team.ReplacementDue==0,"Lost base served recruits");
            blocked.Company.Sites[0].Lost=false;
            team.Leader.Position=blocked.Rival.Yard;
            blocked.AdvanceTicks(10);
            Require(team.ReplacementDue==0 && blocked.Supplies==share && blocked.Personnel==1,"Field replacement");
            foreach (var member in team.People) member.Health=Condition.Dead;
            blocked.AdvanceTicks(260);
            Require(team.Wiped && blocked.Groups[0].Dead==6 && blocked.Headquarters.Fatalities==6 &&
                team.People[0]==casualty,"Wiped section revived");
            PlaygroundRelief();
            Relief();
            TrenchRelief();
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
