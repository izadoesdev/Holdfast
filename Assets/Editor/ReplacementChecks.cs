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

        public static void Run()
        {
            var game=new Skirmish(Vale.Load());
            var forces=new[]{game.Company,game.Rival};
            var lost=new Person[2];
            int count=game.People.Count;
            for (int i=0;i<2;++i)
            {
                var f=forces[i];
                f.Personnel=2;
                f.Supplies=28; // Two engineer shares, below any production order.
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
                Require(s.ReplacementDue>game.Ticks && f.Supplies==28 && f.Personnel==2,"No progress or charged early");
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
                    next.Health==Condition.Fit && old.Health==Condition.Dead,"Reused a dead identity");
                Require(game.People.Count==count && game.People[old.Key]==next && s.People.Length==4 &&
                    g.People[1].Key==next.Key && g.Present==4 && g.Dead==0,"World or radio roster out of sync");
                Require(desk.Fatalities==1 && g.Fallen.Count==1 && g.Fallen[0].Name==old.Name &&
                    g.Fallen[0].Experience==63 && g.Fallen[0].Injuries==2 && g.Fallen[0].Recovered,"Lost service record");
                Require(f.Supplies==14 && f.Personnel==1 && s.LastOrder==0 && f.Count==2,"Wrong debit or forced order");
            }
            Advance(game,240);
            Require(game.Supplies==14+DeliverySchedule.Stores && game.Personnel==1+DeliverySchedule.FirstRecruits,
                "Full section charged twice");
            var replacement=game.Sections(1)[0].People[1];
            replacement.Health=Condition.Dead;
            Advance(game,260);
            Require(game.Headquarters.Fatalities==2 && game.Groups[0].Fallen.Count==2 &&
                game.Groups[0].Fallen[1].Key==replacement.Key && game.Groups[0].Dead==1 &&
                game.Supplies==104 && game.Personnel==1+DeliverySchedule.FirstRecruits,"Unrecovered second death lost or replaced");

            var blocked=new Skirmish(Vale.Load());
            var team=blocked.Sections(1)[0];
            var casualty=team.People[0];
            casualty.Health=Condition.Dead;
            Recover(blocked,casualty);
            blocked.Company.Supplies=14;
            Advance(blocked,70);
            Require(team.ReplacementDue==0,"No personnel");
            blocked.Company.Personnel=1;
            blocked.Company.Supplies=13;
            Advance(blocked,20);
            Require(team.ReplacementDue==0,"Insufficient supplies");
            blocked.Company.Supplies=14;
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
            Require(team.ReplacementDue==0 && blocked.Supplies==14 && blocked.Personnel==1,"Field replacement");
            foreach (var member in team.People) member.Health=Condition.Dead;
            Advance(blocked,260);
            Require(team.Wiped && blocked.Groups[0].Dead==4 && blocked.Headquarters.Fatalities==4 &&
                team.People[0]==casualty,"Wiped section revived");
            Debug.Log("Replacement checks passed");
        }
    }
}
