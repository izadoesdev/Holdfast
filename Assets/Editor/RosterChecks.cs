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

        static void CheckDrone()
        {
            var game=new Skirmish(Vale.Load());
            var team=game.StageCheck(1,Role.Drone,game.Map.Layout.home+Vector2.right*25);
            var group=game.Groups[team.Id];
            game.Tick();
            Require(group.Activity=="Launching" && !group.Scouting,"Scouted before takeoff");
            for (int i=1;i<80;i++) game.Tick();
            Require(group.Activity=="Scouting","Idle team did not launch");
            var corner=new Vector2(2,2);
            var previous=Skirmish.DroneLoop(corner,0);
            for (int i=1;i<=64;i++)
            {
                var at=Skirmish.DroneLoop(corner,i*Mathf.PI/32);
                Require(Battlefield.Inside(at) && (at-previous).sqrMagnitude>1,"Drone stuck on board edge");
                previous=at;
            }
            var visitor=game.StageCheck(-1,Role.Medic,team.DronePoint);
            game.Tick(); // Include the new group in this tick's spatial index.
            Require(game.DronePose(group,1,out var start),"Missing airborne pose");
            Require(game.DroneSees(team,visitor.Leader),"Drone missed an open contact");
            var desk=game.Headquarters;
            var radio=new Radio(desk,team.Position);
            radio.Advance(game.Ticks);
            game.Sweep(team,radio);
            game.Sweep(team,radio);
            Require(radio.Backlog>0,"No contact queued for the test sweep");
            Require(radio.Backlog==desk.PendingDroneReports.Count,
                "Overlapping sweeps queued duplicate map markers");
            radio.Advance(game.Ticks+100);
            Require(desk.PendingDroneReports.Count==0 && desk.Contacts.Count>0,"Map reports never arrived");
            Require(game.Map.Routes.Nearest(team.Position+Vector2.right*24,Travel.Foot,out var goal,12) &&
                game.Move(group,goal),"Drone team refused movement");
            game.Tick();
            Require(group.FlightState==DroneState.Recalling && game.DronePose(group,0,out var previousPose) &&
                (previousPose-start).sqrMagnitude<.001f,"Recall jumped between frames");
            Require(!group.Scouting && !game.DroneSees(team,visitor.Leader),"Drone kept scouting after recall");
            bool moved=false;
            for (int i=0;i<600 && !group.Scouting;i++)
            {
                game.Tick();
                moved |= team.Leader.Walking;
            }
            Require(moved && group.Scouting,"Team failed to move and resume scouting");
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
            CheckInfantry(Role.Drone,Works.Lookout,2);
            CheckDrone();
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
            Debug.Log("ROSTER OK: infantry sizes and training, motor pool, IFV stock and AFV relay");
        }
    }
}
