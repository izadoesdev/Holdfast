using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class DecisionChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        public static void Run()
        {
            var vale=Vale.Load();
            var field=new Battlefield(vale);
            var home=vale.home;
            var own=new Force(-1,home,"Test",0);
            var reports=new CommandPost();
            var teams=new Section[5];
            for (int i=0;i<teams.Length;++i)
            {
                teams[i]=new Section(i,-1,Role.Line,"Test "+i,home,-1,field,i*100);
                reports.Register(teams[i]);
            }
            void Refresh(int tick)
            {
                foreach (var team in teams) reports.Receive(new RollCall(team,tick),tick);
            }
            Refresh(1);
            var first=home+Vector2.right*100;
            var second=home+Vector2.up*100;
            reports.BaseReport(1,second,true,1);
            reports.BaseReport(0,first,true,1);
            var ai=new Commander(own,vale.relays);
            var cash=own.Supplies;
            int staff=own.Personnel;
            ai.Think(reports,1);
            Require(ai.Attacks==1 && Vector2.Distance(ai.Approaches[0],first)<41,"Unstable site tie");
            ai.Think(reports,101);
            Require(!ai.Orders.Exists(d=>d.Group>=0),"Repeated unchanged orders");
            for (int tick=201;tick<=2401;tick+=100)
            {
                Refresh(tick);
                ai.Think(reports,tick);
            }
            Require(ai.Attacks==2 && Vector2.Distance(ai.Approaches[0],second)<41,"Stalled choice not rotated");
            reports.BaseReport(1,second,false,2501);
            Refresh(2501);
            ai.Think(reports,2501);
            Require(!ai.Orders.Exists(d=>d.Reason=="Fall back"),"Completed objective counted as failure");
            Refresh(3401);
            ai.Think(reports,3401);
            Require(ai.Attacks==3 && Vector2.Distance(ai.Approaches[0],first)<41,"Failed site never reconsidered");
            Require(own.Supplies==cash && own.Personnel==staff && own.Queue.Count==0,"Planning spent resources");

            var depleted=teams[4];
            for (int i=depleted.People.Length/2;i<depleted.People.Length;++i)
            {
                depleted.People[i].Health=Condition.Dead;
                depleted.LocalReports[i]=new PersonReport(depleted.People[i],3501);
            }
            Refresh(3501);
            var fresh=new Commander(own,vale.relays);
            fresh.Think(reports,3501);
            Require(fresh.Attacks==0 && fresh.Orders.Exists(d=>d.Group==4 && d.Reason=="Recover and resupply"),
                "Vacancies ignored in readiness");
            reports.Units[3].Issued++;
            fresh.Think(reports,3601);
            Require(!fresh.Orders.Exists(d=>d.Group==3 || d.Group==4),"Pending or recovering group reordered");
            fresh.Think(reports,16001);
            Require(fresh.Attacks==0,"Expired roll calls started a new commitment");
            Refresh(16101);
            reports.Units[2].Issued++;
            fresh.Think(reports,16101);
            Require(fresh.Attacks==1 && fresh.Orders.FindAll(d=>d.Reason=="Form up").Count==2 &&
                !fresh.Orders.Exists(d=>d.Group>=2 && d.Reason=="Form up"),
                "Small late roster stalled or reused unavailable groups");
            MixedRoster(vale,field);
            Debug.Log("Commander decision checks passed");
        }

        static void MixedRoster(Vale vale,Battlefield field)
        {
            const int tick=14*60*20;
            var own=new Force(-1,vale.home,"Test",0) { Supplies=1000, Personnel=80 };
            var pool=new Site { Side=-1,Type=Works.MotorPool,Position=vale.home };
            own.Sites.Add(pool);
            own.Sites.Add(new Site { Side=-1,Type=Works.Barracks,Position=vale.home });
            own.Sites.Add(new Site { Side=-1,Type=Works.Barracks,Position=vale.home });
            var reports=new CommandPost();
            void Add(Role role)
            {
                int id=own.Count++;
                // Do not start all four vehicles on the same blocked FOB cell:
                // the first could already be at the proposed meeting point.
                var start=vale.home+(Profile.Roster[(int)role].Travel==Travel.Wheel ?
                    new Vector2(5+(id-7)*6,-18) : Vector2.right*12);
                var team=new Section(id,-1,role,"Test "+id,start,-1,field,id*100);
                reports.Register(team);
                reports.Receive(new RollCall(team,tick),tick);
            }
            Add(Role.Engineer);
            for (int i=0;i<5;++i) Add(Role.Line);
            Add(Role.Guard);
            var buyer=new Commander(own,vale.relays);
            var models=new[]{Role.Warden,Role.IFV,Role.AFV,Role.Tank};
            foreach (var role in models)
            {
                buyer.Think(reports,tick);
                Require(buyer.Orders.Exists(d=>d.Kind==Directive.Recruit && d.Role==role),
                    "Missing model or duplicate queued purchase: "+role);
                own.Queue.Add(new Production { Role=role,Source=pool,Left=200 });
                ++own.Reserved;
            }
            own.Queue.Clear();
            own.Reserved=0;
            foreach (var role in models) Add(role);
            reports.BaseReport(0,vale.home+Vector2.right*100,true,tick);
            var ai=new Commander(own,vale.relays);
            ai.Think(reports,tick);
            int members=0,groups=0,support=0;
            foreach (var d in ai.Orders)
            {
                Require(d.Kind!=Directive.Recruit || d.Role!=Role.Line,"Expanded a saturated Line roster");
                if (d.Reason.StartsWith("Support ")) ++support;
                if (d.Reason!="Form up") continue;
                ++groups;
                members+=reports.Units[d.Group].Present;
            }
            Require(groups==2 && members==17 && support==1,$"Expected one Line, one Guard and one vehicle: {groups} groups, {members} members, {support} support; "+string.Join(", ",ai.Orders.ConvertAll(d=>$"{d.Group}:{d.Reason}")));
            ai.Think(reports,tick+100);
            Require(!ai.Orders.Exists(d=>d.Group>=0),"Mixed roster reordered after five seconds");
        }
    }
}
