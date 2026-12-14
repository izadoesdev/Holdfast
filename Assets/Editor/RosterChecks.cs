using System;
using UnityEngine;

namespace Siltline.Editor
{
    public static class RosterChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static void CheckInfantry(Role role,Works producer,int members)
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=500;
            f.Personnel=20;
            var stats=Profile.Roster[(int)role];
            Require(stats.Human && stats.Members==members,"Incorrect profile: "+role);
            Require(Blueprint.Trains(role)==producer && game.Enqueue(role)!=null,"Missing training gate: "+role);
            var site=game.Prebuild(producer);
            Require(site!=null && game.Enqueue(role)==null && f.Queue[0].Source==site,"Wrong producer: "+role);
            Require(f.Supplies==500-stats.Cost && f.Personnel==20-members && f.Reserved==1,"Incorrect debit: "+role);
            var units=game.Sections(f.Side);
            int start=units.Count;
            f.Queue[0].Left=1;
            game.Tick();
            Require(f.Reserved==0 && f.Queue.Count==0 && units.Count==start+1 &&
                units[start].Role==role && units[start].People.Length==members,"Failed muster: "+role);
        }

        static void CheckQueue()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            game.Prebuild(Works.MotorPool);
            game.Prebuild(Works.Barracks);
            f.Supplies=1500;
            f.Personnel=100;
            Require(game.Enqueue(Role.Hauler)==null && game.Enqueue(Role.Line)==null &&
                game.Enqueue(Role.Workshop)==null && game.Enqueue(Role.Hauler,true)==null &&
                game.Enqueue(Role.Hauler)==null,"Interleaved queue fixture");
            var q=f.Queue;
            var line=q[1];
            var fleet=q[3];
            var last=q[4];
            int left=last.Left;
            var error=game.RecruitError(Role.Hauler);
            Require(error!=null && game.Enqueue(Role.Hauler)==error && q.Count==5 && f.Reserved==4,
                "Full motor pool accepted an order");
            game.CancelProduction(2);
            Require(fleet.Waiting && last.Waiting && f.Reserved==3,"Middle cancellation promoted a follower");
            game.CancelProduction(0);
            Require(q.Count==3 && q[0]==line && q[1]==fleet && q[2]==last &&
                !line.Waiting && !fleet.Waiting && last.Waiting && f.Reserved==2,
                "Head cancellation did not immediately promote the next motor pool order");
            Require(f.Supplies==1500-line.Cost-fleet.Cost-last.Cost && f.Personnel==100-line.Staff-fleet.Staff-last.Staff,
                "Cancellation did not restore the original debits");

            int parallel=line.Left;
            f.Sites[0].Lost=true;
            game.Tick();
            Require(q.Count==2 && q[0]==line && q[1]==last && line.Left==parallel-1 &&
                !last.Waiting && last.Left==left && f.Reserved==2 && f.Inbound.Fleet==1 &&
                f.Supplies==1500-line.Cost-last.Cost && f.Personnel==100-line.Staff-last.Staff,
                "Fleet refund changed slots or consumed the next order's first tick");
            f.Sites[0].Lost=false;
            Require(game.Enqueue(Role.Workshop)==null && q[2].Waiting,"Missing motor pool follower");
            var next=q[2];
            int duration=next.Left;
            last.Left=1;
            game.Tick();
            Require(q.Count==2 && q[1]==next && !next.Waiting && next.Left==duration && f.Reserved==2,
                "Completion did not immediately promote exactly one follower");
            game.Tick();
            Require(next.Left==duration-1 && line.Left==parallel-3,"Parallel production lost a tick");
        }

        static void CheckActivity()
        {
            var crew=new Group(0,"Crew",Role.Engineer,-1,1) {
                People=new PersonReport[1], Present=1, ReportedAt=20, Task="Build barracks", Busy=true
            };
            Require(crew.Activity=="Build barracks","Missing work activity");
            crew.Busy=false;
            Require(crew.ReportedAt==20 && crew.Activity=="Idle","Cancelled work stayed visible until the next report");
        }

        static void CheckReports(Skirmish game)
        {
            var team=game.Teams(1)[0];
            var point=new Person("Point",team,game.Map.Yard,0,0) { Duty=Duty.Moving, Stance=Stance.Prone };
            var mate=new Person("Mate",team,game.Map.Yard,1,1) { Duty=Duty.Moving };
            var group=new Group(0,"Crew",team.Role,-1,1);
            Require(group.Activity=="Awaiting report","Unreported crew labelled as casualties");
            group.People=new[]{new PersonReport(point,20),new PersonReport(mate,20)};
            group.Present=2;
            group.EnRoute=true;
            group.Place="A1";
            group.ReportedAt=20;
            Require(FieldHud.Status(group.People[0])=="Crawling" && group.Activity=="Moving to A1",
                "One member's posture misreported as the pace of the whole crew");
            mate.Duty=Duty.Carrying;
            mate.Dragging=true;
            group.People[1]=new PersonReport(mate,21);
            mate.Dragging=false;
            Require(group.Activity=="Dragging casualty" && FieldHud.Status(group.People[1])=="Dragging",
                "March obscured an evacuation or the card read a live gesture");
            mate.Duty=Duty.Assisting;
            group.People[1]=new PersonReport(mate,22);
            Require(group.Activity=="Giving aid","An interruption stayed stuck on the previous duty");
            point.Duty=Duty.Waiting;
            point.Stalled=true;
            var stalled=new PersonReport(point,23);
            point.Stalled=false;
            point.Health=Condition.Exhausted;
            Require(FieldHud.Status(stalled)=="Held up" && FieldHud.Status(new PersonReport(point,24))=="Winded",
                "Lost hold or exhaustion in the roll call");
            point.Health=Condition.Unable;
            point.Duty=Duty.Evacuated;
            point.Aid=.5f;
            var down=new PersonReport(point,25);
            point.ReceiveAid(.5f);
            Require(down.AidPercent==50 && FieldHud.Status(down)=="Carried" &&
                new PersonReport(point,26).AidPercent==0,"Care changed an old packet or failed to reset after recovery");
            point.Health=Condition.Dead;
            Require(FieldHud.Status(new PersonReport(point,27))=="KIA","Death retained a live status");

            var forward=new Site { Type=Works.ForwardBase, Ammo=120 };
            Require(game.ReportedStores(forward)<0,"Missing stock report read as current");
            forward.Reported=24;
            Require(game.ReportedStores(forward)==24,"Remote stores bypassed the radio");
            // The original site is standing: a retake is invisible until reported.
            game.Headquarters.BaseReport(0,game.Rival.Yard,false,100);
            Require(game.ReportedTaken(0),"Unseen retake revealed on the command map");
            game.Headquarters.BaseReport(0,game.Rival.Yard,true,101);
            Require(!game.ReportedTaken(0),"New report did not restore the site");
        }

        static void CheckClocks(Vector2 home)
        {
            var job=new Assignment { CountedAt=50, Workers=3 };
            Require(job.WorkingAt(50)==3 && job.WorkingAt(51)==0,"Old crew count survived a work interruption");
            job.ResumeAt=90;
            Require(job.WorkingAt(50)==0 && job.WorkingAt(90)==0,"Shelter delay manufactured work");
            var order=new Production { Fleet=true };
            const int hz=Production.TicksPerSecond;
            Require(order.DurationTicks==30*hz && order.RefundIn(0)==-1,"Unblocked convoy refund clock");
            order.BlockedSince=100;
            Require(order.RefundIn(100)==30 && order.RefundIn(100+30*hz-1)==1 && order.RefundIn(100+30*hz)==0,
                "Blocked queue refund clock expired at the wrong tick");
            var schedule=new DeliverySchedule(home);
            for (int i=0;i<(DeliverySchedule.First+10)*hz;i++) schedule.Advance();
            float progress=schedule.CycleProgress;
            schedule.Fleet=2;
            Require(Mathf.Approximately(progress,10f/DeliverySchedule.Period) && schedule.CycleProgress==progress &&
                schedule.Remaining==DeliverySchedule.Period-10,"Fleet change moved a delivery already scheduled");
            for (int i=0;i<(DeliverySchedule.Period-10)*hz;i++) schedule.Advance();
            Require(schedule.Deliveries==2 && schedule.CycleProgress==0 && schedule.Remaining==schedule.Interval,
                "Next delivery missed the fleet upgrade");
        }

        public static void Run()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            f.Supplies=1000;
            f.Personnel=50;
            var roles=new[]{ Role.Tank, Role.IFV, Role.AFV };
            Require(Profile.Roster.Length==Enum.GetValues(typeof(Role)).Length,"Missing profile");
            foreach (Role role in Enum.GetValues(typeof(Role)))
            {
                var profile=Profile.Roster[(int)role];
                if (profile.Human) Require(profile.Members>0 && profile.Members<=6 && profile.Personnel==profile.Members,
                    "Invalid infantry headcount: "+role);
            }
            var line=Profile.Roster[(int)Role.Line];
            Require(line.Members==6 && line.Cost==60 && Skirmish.Duration(Role.Line)==12,"Incorrect rifle squad");
            CheckInfantry(Role.AntiArmor,Works.Barracks,3);
            CheckInfantry(Role.Sniper,Works.Lookout,2);
            CheckInfantry(Role.Specialist,Works.FieldSchool,4);
            CheckInfantry(Role.Mortar,Works.Barracks,3);
            CheckQueue();
            CheckActivity();
            for (int i=0;i<roles.Length;i++)
            {
                var role=roles[i];
                Require((int)role==11+i && Profile.Roster[(int)role].Travel==Travel.Wheel,"Invalid roster entry: "+role);
                Require(Blueprint.Trains(role)==Works.MotorPool && game.Enqueue(role)!=null,"Missing motor pool gate: "+role);
                foreach (var plan in Blueprint.Catalog) Require(!plan.CanBuild(role),"Unexpected builder: "+role);
            }

            var pool=game.Prebuild(Works.MotorPool);
            Require(pool!=null,"No motor pool fixture");
            var units=game.Sections(f.Side);
            int start=units.Count;
            foreach (var role in roles)
            {
                var stats=Profile.Roster[(int)role];
                float before=f.Supplies;
                int staff=f.Personnel;
                Require(game.Enqueue(role)==null && f.Reserved==1,"Could not reserve "+role);
                var job=f.Queue[0];
                Require(job.Source==pool && job.Seconds==Skirmish.Duration(role) &&
                    f.Supplies==before-stats.Cost && f.Personnel==staff-stats.Personnel,"Incorrect order: "+role);
                job.Left=1;
                game.Tick();
                Require(f.Reserved==0 && f.Queue.Count==0 && units[units.Count-1].Role==role,"Failed muster: "+role);
            }

            var infantry=units[0];
            var carrier=units[start+1];
            var relay=units[start+2];
            var home=f.Sites[0];
            infantry.Reserve=0;
            infantry.Leader.Position=home.Position+Vector2.right*60;
            carrier.Leader.Position=home.Position;
            carrier.Reserve=0;
            home.Ammo=36;
            game.Distribute(f);
            Require(home.Ammo==0 && carrier.Reserve==36 && infantry.Reserve==0,"IFV reload or distance check failed");
            carrier.Leader.Position=infantry.Position;
            game.Distribute(f);
            Require(infantry.Reserve>0 && infantry.Reserve+carrier.Reserve==36,"IFV transfer lost or created stock");

            relay.Leader.Position=home.Position;
            Require(!game.MobileRelay(infantry),"Relay reached distant unit");
            relay.Leader.Position=infantry.Position;
            Require(game.MobileRelay(infantry),"Missing relay");
            var rival=game.Sections(-1)[0];
            rival.Leader.Position=infantry.Position;
            Require(!game.MobileRelay(rival),"Relay crossed sides");
            relay.Leader.Health=Condition.Dead;
            Require(!game.MobileRelay(infantry),"Lost relay still active");
            CheckReports(game);
            CheckClocks(game.Map.Yard);
            Debug.Log("ROSTER OK: infantry, training, motor pool, stock, relay, delayed reports and delivery clocks");
        }
    }
}
