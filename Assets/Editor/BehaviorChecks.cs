using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class BehaviorChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Behavior: "+message);
        }

        internal static void Run()
        {
            var flat=Vale.Load();
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var start=new Vector2(25.5f,157.5f);
            Gestures(flat,start);
            Contacts(flat,start);
            SightBoundary(flat,start);
            SupportRoles(flat,start);
            MovingFire(flat,start);
            Priorities(flat,start);
            OpenGround(flat,start);
            ArmorCrossing(flat,start);
            Displacement(flat,start);
            Triage(flat,start);
            Volunteers(flat,start);
            Rendezvous(flat,start);
            Escort(flat,start);
            Recovery(flat,start);
        }

        static void Gestures(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var subject=new Section(0,-1,Role.Scout,"Subject",at,-1,map,0).Leader;
            foreach (var role in new[]{ Role.Scout,Role.Tank })
            {
                var actor=new Section(1,1,role,"Observer",at,-1,map,20).Leader;
                subject.Position=actor.Position+Vector2.right*6;
                actor.Acquire(subject,100);
                subject.Position=actor.Position+Vector2.left*6;
                var view=new Motion(actor,1,101);
                Check(view.Aiming && !view.Firing && view.ActionFacing==Vector2.right,
                    role+" did not start a turn on sighting, or followed an unobserved change");
                actor.Acquire(subject,102);
                Check(new Motion(actor,1,102).ActionFacing==Vector2.left,role+" ignored a fresh sighting");
                Check(!new Motion(actor,1,102+Person.ContactInterval).Aiming,role+" attention never expired");
                actor.ShotFacing=Vector2.up;
                actor.FireUntil=120;
                actor.Acquire(null,115);
                Check(new Motion(actor,1,116).ActionFacing==Vector2.up &&
                    new Motion(actor,1,120).ActionFacing==Vector2.zero,role+" gesture changed after losing sight");
            }
        }

        static void Contacts(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var actor=game.StageCheck(1,Role.Guard,at).Leader;
            var hidden=game.StageCheck(-1,Role.Line,at+Vector2.right*20);
            var visible=game.StageCheck(-1,Role.Scout,at+Vector2.up*37);
            game.StageCheck(-1,Role.Tank,at+Vector2.right*24);
            game.StageCheck(-1,Role.IFV,at+new Vector2(19,36));
            game.Map.BlockSite(at+Vector2.right*10,5,8);
            actor.NextCheck=0;
            game.Tick();
            Check(actor.Target?.Team==visible,"hidden candidates masked an exposed contact");
            Check(actor.ArmorAlert(game.Ticks),"missed a visible vehicle while watching another contact");

            var contact=actor.Target;
            actor.Facing=Vector2.down;
            actor.FireUntil=10;
            actor.ShotFacing=actor.LookFacing;
            contact.Position+=Vector2.right*4;
            actor.Track(game.Map,2);
            var pose=new Motion(actor,1,2);
            Check(actor.Target==contact && pose.Firing &&
                Vector2.Angle(pose.ActionFacing,contact.Position-actor.Position)<.1f,
                "lost sight or kept stale aim while turning during a burst");
            var unknown=hidden.Leader;
            unknown.Position=contact.Position;
            Check(!new Look(actor,2).Sees(game.Map,unknown),"tracking granted rear vision for new contacts");
            int traces=game.Map.SightTraces;
            for (int t=3;t<=22;t++) actor.Track(game.Map,t);
            Check(actor.Target==contact && game.Map.SightTraces==traces,
                "kept tracing unchanged terrain between stationary actors");
            contact.Position+=Vector2.right*.05f;
            actor.Track(game.Map,23);
            Check(game.Map.SightTraces==traces+1,"movement within a cell reused the old sight line");
            game.Map.BlockSite((actor.Position+contact.Position)*.5f,4,8);
            actor.Track(game.Map,24);
            Check(actor.Target==null && actor.NextCheck==25,"kept tracking through cover");
        }

        static void SightBoundary(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var observer=new Section(0,1,Role.Line,"Observer",at,-1,map,0).Leader;
            var subject=new Section(0,-1,Role.Line,"Subject",at,-1,map,30).Leader;
            observer.Position=at;
            observer.Facing=Vector2.up;
            subject.Position=at+Vector2.up*(observer.Sight-1);
            subject.Stance=Stance.Stand;
            Check(new Look(observer,100).Sees(map,subject),"standing contact at the sight boundary");
            observer.See(new Sighting(subject.Key,100,"Observer",subject.Position,Vector2.down,Role.Line));
            subject.Position+=Vector2.up*2;
            Check(new Look(observer,101).Sees(map,subject) && !new Look(observer,101,true).Sees(map,subject),
                "lost a known contact or gave new contacts the retention margin");
            subject.Witness=observer;
            Check(new Look(observer,101,true).Sees(map,subject) &&
                !new Look(observer,100+Person.ContactMemory).Sees(map,subject),"personal memory never expired");
            map.BlockSite((observer.Position+subject.Position)*.5f,4,8);
            Check(!new Look(observer,102).Sees(map,subject) && !new Look(observer,102,true).Sees(map,subject),
                "retained a live contact through a wall");
        }

        static void SupportRoles(Vale flat,Vector2 at)
        {
            var encounter=new Skirmish(flat);
            encounter.StageCheck(-1,Role.AntiArmor,at);
            encounter.StageCheck(1,Role.Warden,at-Vector2.right*17);
            bool responded=false;
            for (int i=0;i<80 && !responded;i++)
            {
                encounter.Tick();
                foreach (var shot in encounter.Shots)
                    if (shot.Side<0 && shot.Weapon==Weapon.Launcher) responded=true;
            }
            Check(responded,"rival specialist did not respond to the vehicle");

            var game=new Skirmish(flat);
            var team=game.StageCheck(-1,Role.Mortar,at);
            for (int i=0;i<Skirmish.LayTicks+20;i++) game.Tick();
            Check(team.Mission==null,"automatic mission without a report");
            var point=at+Vector2.up*190;
            game.ResidentDesk.Receive(new Sighting(9001,game.Ticks,"Scout",point,Vector2.down,Role.Line),game.Ticks);
            for (int i=0;i<300 && team.Mission==null;i++) game.Tick();
            Check(team.Mission is { Ordered:false } && team.Mission.Target==point,"rival ignored a valid team report");
            for (int i=0;i<600 && game.Shells.Count==0;i++) game.Tick();
            var group=game.ResidentDesk.Units[team.Id];
            Check(game.Shells.Count>0 && group.OnMission && !group.Pending,
                $"automatic mission interrupted: {group.Task} {group.Feedback}, active={group.OnMission}, setup={team.LaidAt}, at {team.Position}");
        }

        static void MovingFire(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var actor=game.StageCheck(1,Role.Sniper,at).Leader;
            var contact=game.StageCheck(-1,Role.Hauler,at+Vector2.right*38).Leader;
            actor.NextCheck=0;
            game.Tick();
            Check(actor.Target==contact,"failed to establish contact before moving");
            Check(actor.Accept(game.Map,at+new Vector2(-15,26),1),"failed to start movement");
            for (int i=0;i<65;i++)
            {
                game.Tick();
                if (actor.FireUntil!=game.Ticks+Person.FireGestureTicks || actor.Velocity.sqrMagnitude<1) continue;
                var aim=contact.Aperture-actor.Aperture;
                Check(Vector2.Angle(actor.ShotFacing,aim)<.1f,"moving shot followed feet instead of contact");
                if (Vector2.Angle(actor.Facing,aim)>105) return;
            }
            Check(false,"no moving shot after turning away from a visible contact");
        }

        static void Priorities(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            Person Unit(Role role) => new Section(0,1,role,"Sample",at,-1,map,0).Leader;
            var rifle=Unit(Role.Line);
            var tank=Unit(Role.Tank);
            var anti=Unit(Role.AntiArmor);
            var sniper=Unit(Role.Sniper);
            var guard=Unit(Role.Guard);
            Check(anti.TargetScore(tank,70*70,100)<anti.TargetScore(rifle,5*5,100),"ignored armor");
            Check(sniper.TargetScore(guard,40*40,100)<sniper.TargetScore(rifle,35*35,100),"ignored gunner");
            sniper.Velocity=Vector2.right*2;
            Check(guard.TargetScore(sniper,30*30,100)<guard.TargetScore(rifle,30*30,100),"ignored crossing contact");
            rifle.Facing=Vector2.right;
            tank.Position=rifle.Position+Vector2.right*15;
            rifle.NextThrow=101;
            Check(rifle.TargetScore(tank,225,100)==float.MaxValue,"selected armor during personal cooldown");
            rifle.Acquire(tank,101);
            rifle.Track(map,101);
            Check(rifle.Target==tank,"acquisition restarted a ready grenade cooldown");
            rifle.Team.NextAreaEvent=120;
            rifle.Track(map,102);
            Check(rifle.Target==null && rifle.TargetScore(tank,225,103)==float.MaxValue,
                "section cooldown left a rifleman focused on armor");
            float steady=rifle.MovementAccuracy();
            rifle.Velocity=Vector2.right*.6f;
            float shuffle=rifle.MovementAccuracy();
            rifle.Velocity=Vector2.right*rifle.Team.Stats.Speed;
            float walk=rifle.MovementAccuracy();
            rifle.Velocity=Vector2.right*6;
            Check(steady>shuffle && shuffle>walk && walk>rifle.MovementAccuracy(),"flat movement accuracy");
        }

        static void Triage(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Medic,at);
            var medic=team.Leader;
            var patients=game.StageCheck(1,Role.Line,at+Vector2.up*6).People;
            // One observer on this tick; the actual sector and visibility
            // pass must prefer a nearly expired case over two nearer people.
            foreach (var p in team.People) p.NextCheck=20;
            foreach (var p in patients) p.NextCheck=20;
            medic.NextCheck=0;
            patients[0].Position=at+Vector2.up*2;
            patients[0].Health=Condition.Injured;
            patients[1].Position=at+Vector2.up*4;
            patients[1].Health=Condition.Unable;
            var urgent=patients[2];
            urgent.Position=at+Vector2.up*9;
            urgent.Health=Condition.Unable;
            urgent.Bleeding=urgent.AidDeadline-80;
            game.Tick();
            Check(urgent.Helper==medic && medic.Duty==Duty.Assisting && patients[1].Helper==null,
                "medic ignored urgent visible case");
            team.LastOrder=1;
            medic.Accept(game.Map,medic.Position,1);
            Check(urgent.Helper==null && !medic.Walking && !medic.ReturningPatient,
                "stop retained the reservation");
            medic.Step(game.Map,2);
            Check(float.IsPositiveInfinity(medic.AidCost(urgent,81,3)),"hold permitted a distant pickup");
            // A blocked candidate should not win the following scan.
            var map=new Battlefield(flat);
            var helper=new Section(3,1,Role.Medic,"Local",at,-1,map,90).Leader;
            for (int x=0;x<Battlefield.Width;x++) map.Routes.Block(new Vector2(x+.5f,164.5f),.51f,Travel.Foot);
            helper.Assist(map,urgent,null,10);
            Check(urgent.Helper==null && float.IsPositiveInfinity(helper.AidCost(urgent,81,11)) &&
                float.IsFinite(helper.AidCost(patients[1],16,11)) && float.IsFinite(helper.AidCost(urgent,81,171)),
                "failed approach did not back off per patient");
        }

        static void Volunteers(Vale flat,Vector2 at)
        {
            var game=new Skirmish(flat);
            var team=game.StageCheck(1,Role.Guard,at);
            var kind=Array.Find(team.People,p=>p.Temper==Disposition.Kind);
            var hurt=Array.Find(team.People,p=>p.Temper==Disposition.Careful);
            var steady=Array.Find(team.People,p=>p.Temper==Disposition.Steady);
            kind.Position=at;
            hurt.Position=at+Vector2.up*3;
            hurt.Health=Condition.Injured;
            foreach (var p in team.People) p.NextCheck=0;
            game.Tick();
            Check(hurt.Helper==kind,"kind volunteer did not offer routine aid");
            var second=Array.Find(team.People,p=>p.Temper==Disposition.Impulsive);
            second.Health=Condition.Unable;
            Check(float.IsPositiveInfinity(steady.AidCost(second,9,2)),"too many volunteers from one team");
            kind.Wound(true);
            Check(hurt.Helper==null && float.IsFinite(steady.AidCost(second,9,3)),
                "loss of helper left a stale claim");
            Check(float.IsPositiveInfinity(steady.AidCost(second,100,3)),"guard left its local area");
        }

        static void StartLeg(Battlefield map,Person p,Vector2 at)
        {
            p.Position=p.Previous=at;
            p.Team.MarchOrder=p.Team.LastOrder=1;
            p.MarchGoal=at+Vector2.up*32;
            Check(p.Accept(map,p.MarchGoal,1) && p.Walking,"missing test route");
            p.CheckPassage(map.Routes);
        }

        static void OpenGround(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var team=new Section(0,-1,Role.Line,"Crossing",at,-1,map,0);
            var runner=team.Leader;
            var guard=team.People[1];
            StartLeg(map,runner,at);
            StartLeg(map,guard,at+Vector2.right*3);
            runner.Fatigue=guard.Fatigue=.2f;
            team.Overwatch=true;
            team.Bound=guard.Slot%2;
            runner.Facing=guard.Facing=Vector2.up;
            var rear=at-Vector2.up*20;
            runner.Suppress(rear,.11f,1);
            guard.Suppress(at+Vector2.up*24,.11f,1);
            runner.See(new Sighting(66,1,"Scout",at+Vector2.up*30,Vector2.down,Role.Line));
            for (int t=1;t<=35;t++)
            {
                runner.Previous=runner.Position;
                runner.Step(map,t);
                guard.Step(map,t);
                if (t==17)
                    Check(runner.Facing.y<-.8f && runner.Position.y>at.y+1 && !runner.Running && runner.Target==null,
                        "lost the rear alert, sprinted backwards or acquired an unseen contact");
            }
            var pose=new Motion(runner,1,35);
            Check(pose.Facing.y>.8f && pose.Stance==Stance.Stand && pose.Speed>3.8f &&
                runner.Running && runner.Fatigue>guard.Fatigue,
                $"exposed walker did not accelerate: {pose.Stance}, {pose.Speed:F2}");
            Check(guard.Position.y==at.y && guard.Stance!=Stance.Stand,"covering member rushed too");
            guard.CheckPassage(map.Routes);
            Check(!guard.Delayed && !guard.InPassage && guard.Fatigue<.2f,
                $"covering counted as a jam or a march: delayed={guard.Delayed}, fatigue={guard.Fatigue:F3}");
            team.Bound=runner.Slot%2;
            for (int t=36;t<=52;t++) guard.Step(map,t);
            Check(guard.Running && guard.Position.y>at.y+2,"covering member missed the handover");
            team.OrderedStance=Stance.Crouch;
            runner.Step(map,36);
            Check(runner.Stance==Stance.Crouch && !runner.Running,"dash ignored explicit crouch");
            team.OrderedStance=null;
            team.Overwatch=false;
            for (int t=37;t<=75;t++) runner.Step(map,t);
            Check(!runner.Running && runner.Walking && runner.Destination==runner.Goal,
                "short dash persisted after danger or cost the march order");

            var game=new Skirmish(flat);
            var squad=game.StageCheck(1,Role.Line,at);
            foreach (var p in squad.People) StartLeg(game.Map,p,p.Position);
            squad.Leader.See(new Sighting(66,0,"Scout",at+Vector2.up*30,Vector2.down,Role.Line));
            game.Tick();
            Check(squad.Overwatch,"no handover on contact");
            foreach (var p in squad.People)
                if (p.Slot%2!=squad.Leader.Slot%2) p.Accept(game.Map,p.Position,1);
            game.Tick();
            Check(!squad.Overwatch && squad.Leader.Walking,"waited for a half that had already arrived");
        }

        static void ArmorCrossing(Vale flat,Vector2 at)
        {
            var obstacle=at+Vector2.up*20;
            foreach (bool occupied in new[]{true,false})
            {
                var map=new Battlefield(flat);
                var p=new Section(0,-1,Role.Line,"Crossing",at,-1,map,0).Leader;
                var goal=occupied ? obstacle : at+Vector2.up*44;
                p.Team.LastOrder=p.Team.MarchOrder=1;
                p.MarchGoal=goal;
                Check(p.Accept(map,goal,1),"armor crossing refused");
                p.Team.Overwatch=true;
                p.Team.Bound=1;
                int searches=map.Routes.Searches;
                for (int t=1;t<=500;t++)
                {
                    p.Previous=p.Position;
                    if (t%10==1) p.See(new Sighting(77,t,"Contact",obstacle,Vector2.down,Role.Tank));
                    p.Step(map,t);
                    Check((p.Position-obstacle).sqrMagnitude>=8*8 && p.Goal==goal && !p.Stalled,
                        $"walked into known vehicle or lost route at {t}, {p.Position}");
                }
                Check(map.Routes.Searches-searches<6,"repeated route searches around a parked vehicle");
                if (occupied)
                {
                    Check(p.Walking && p.Velocity.sqrMagnitude<.01f && p.Facing.y>.7f,
                        "failed to stop short of occupied destination");
                    p.Team.Overwatch=false;
                    for (int t=501;t<=750;t++) p.Step(map,t);
                }
                Check(!p.Walking && (p.Position-goal).sqrMagnitude<.1f,
                    $"failed to {(occupied ? "resume" : "go around")} at {p.Position}");
            }
        }

        static void Displacement(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var house=new Structure(0,"Farm","House",at,0,4,map.Routes,at+Vector2.down*15);
            var p=new Section(0,-1,Role.Guard,"Watch",house.Door+Vector2.down*15,-1,map,0).Leader;
            int tick=0;
            void ReachPost()
            {
                for (int i=0;i<400 && !p.AtPost;i++) p.Step(map,++tick);
                Check(p.AtPost,"never reached the window");
            }
            Check(p.Hold(map,house,1) && p.Walking,"entry refused");
            int lost=p.Post, searches=map.Routes.Searches;
            house.BreakOrigin=house.Post(lost);
            house.Integrity=.74f;
            p.LosePost(map,tick);
            Check(p.Post>=0 && house.Available(p.Post) && house.Holders[lost]==null &&
                p.Walking && map.Routes.Searches==searches,"lost reservation discarded a good approach");
            ReachPost();
            house.BreakOrigin=house.Post(p.Post);
            house.Integrity=.49f;
            Check(!house.Available(p.Post),"damage missed the occupied room");
            p.LosePost(map,tick);
            Check(p.Accept(map,p.Position,2) && p.Hold(map,house,3),"halt or repeat hold refused");
            var threat=house.Door+Vector2.right*25;
            for (int i=0;i<300 && p.Inside;i++)
            {
                p.Hear(new Sighting(90,tick,"Watch",threat,Vector2.left,Role.Line));
                p.Step(map,++tick);
            }
            Check(!p.Inside && p.Post<0 && p.Walking && p.Goal.x<house.Door.x &&
                p.NextCheck==tick+1 && p.Target==null,"left a lost post into danger or skipped fresh observation");
            for (int i=0;i<12;i++) p.Step(map,++tick);
            Check(p.Facing.x>.8f && p.Position.x<house.Door.x,"walked away still facing down the hall");
            Check(p.Hold(map,house,4),"reentry refused");
            ReachPost();
            var order=house.Door+Vector2.down*15;
            Check(p.Accept(map,order,5),"evacuation refused");
            p.Step(map,++tick);
            house.Integrity=0;
            p.Eject(map,tick);
            Check(!p.Inside && p.Building==null && p.Walking && p.Goal==order && p.Lift==0,
                "collapse cancelled the newer move");
            for (int i=0;i<400 && p.Walking;i++) p.Step(map,++tick);
            Check((p.Position-order).sqrMagnitude<.1f,"never finished the interrupted move");

            var blocked=new Structure(1,"Farm","Blocked",at+Vector2.right*25,0,4,map.Routes,order);
            map.Routes.Block(blocked.Door,3,Travel.Foot);
            Check(!p.Hold(map,blocked,6) && p.Building==null && !p.Walking &&
                Array.TrueForAll(blocked.Holders,h=>h==null),"kept trying a sealed doorway");
        }

        static void Rendezvous(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var patient=new Section(0,1,Role.Scout,"Walker",at,-1,map,30).Leader;
            var medic=new Section(1,1,Role.Medic,"Support",at-Vector2.up*3,-1,map,40).Leader;
            StartLeg(map,patient,at);
            patient.Health=Condition.Injured;
            medic.Assist(map,patient);
            for (int t=1;t<=180;t++)
            {
                patient.Step(map,t);
                medic.Step(map,t);
                if (t==10) Check(patient.Position==at && patient.Duty==Duty.Resting,
                    "walker led the approaching helper away");
            }
            Check(patient.Health==Condition.Fit && patient.Helper==null && patient.Walking &&
                patient.Position.y>at.y && patient.Destination==patient.MarchGoal &&
                medic.Duty==Duty.Waiting && (medic.Position-medic.Goal).sqrMagnitude<.1f,
                "treatment did not return both walkers to their orders");
            patient.Health=Condition.Injured;
            medic.Assist(map,patient,null,181);
            for (int t=181;t<=205;t++) medic.Step(map,t);
            Check(patient.Helper==medic && (medic.Position-medic.Goal).sqrMagnitude>1,
                "second approach did not start");
            patient.Team.LastOrder=patient.Team.MarchOrder=2;
            patient.MarchGoal=at+Vector2.right*15;
            patient.Accept(map,patient.MarchGoal,2);
            medic.Step(map,206);
            Check(patient.Helper==null && patient.Destination==patient.MarchGoal &&
                medic.Walking && medic.Destination==medic.Goal,"recall stranded the helper");
        }

        static void Escort(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var team=new Section(0,1,Role.Guard,"Escort",at,-1,map,0);
            var slow=team.Leader;
            var kind=Array.Find(team.People,p=>p.Temper==Disposition.Kind);
            var peer=Array.Find(team.People,p=>p.Temper==Disposition.Impulsive);
            StartLeg(map,slow,at);
            StartLeg(map,kind,at+new Vector2(2,5));
            StartLeg(map,peer,at+new Vector2(-2,4));
            slow.Health=Condition.Injured;
            team.PaceEscort(map.Routes,1);
            Check(kind.Headway<.6f && peer.Headway==1 && kind.Destination==kind.Goal,
                "expected one volunteer to pace the injured walker");
            kind.Headway=1;
            kind.InPassage=true;
            team.PaceEscort(map.Routes,2);
            Check(kind.Headway==1 && peer.Headway==1,"escort obstructed passage");
            kind.InPassage=false;
            slow.ReceiveAid(1);
            team.PaceEscort(map.Routes,3);
            Check(kind.Headway==1 && peer.Headway==1,"recovery did not release escort");
        }

        static void Recovery(Vale flat,Vector2 at)
        {
            var map=new Battlefield(flat);
            var team=new Section(0,1,Role.Line,"Rest",at,-1,map,0);
            var careful=team.Leader;
            var resolute=Array.Find(team.People,p=>p.Temper==Disposition.Resolute);
            StartLeg(map,careful,at);
            StartLeg(map,resolute,at+Vector2.right*3);
            careful.Fatigue=resolute.Fatigue=.83f;
            careful.Step(map,1);
            resolute.Step(map,1);
            Check(careful.Duty==Duty.Resting && careful.Position==at && resolute.Walking,
                "quiet rest did not reflect temperament");
            for (int t=2;t<=210;t++) careful.Step(map,t);
            Check(careful.Walking && careful.Destination==careful.Goal && careful.Position.y>at.y,
                "rest did not resume the same order");
        }
    }
}
