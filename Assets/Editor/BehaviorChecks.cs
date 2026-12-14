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
            MovingFire(flat,start);
            Priorities(flat,start);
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
            game.Map.BlockSite(at+Vector2.right*10,5,8);
            actor.NextCheck=0;
            game.Tick();
            Check(actor.Target?.Team==visible,"hidden candidates masked an exposed contact");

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
            game.Map.BlockSite((actor.Position+contact.Position)*.5f,4,8);
            actor.Track(game.Map,3);
            Check(actor.Target==null && actor.NextCheck==4,"kept tracking through cover");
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
