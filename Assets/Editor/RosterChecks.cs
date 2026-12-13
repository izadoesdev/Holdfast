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
            CheckInfantry(Role.Sniper,Works.Lookout,2);
            CheckInfantry(Role.Specialist,Works.FieldSchool,4);
            Require(Blueprint.Trains(Role.AntiArmor)==Works.Barracks && Blueprint.Trains(Role.AirGuard)==Works.Barracks,
                "Specialists must train at barracks");
            for (int i=0;i<roles.Length;i++)
            {
                var role=roles[i];
                Require((int)role==14+i && Profile.Roster[(int)role].Travel==Travel.Wheel,"Invalid roster entry: "+role);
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
