using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    // Every building does its job once finished, with nobody touching it, or
    // says on its label why it can't.
    public static class BuildingChecks
    {
        static void Require(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Building check failed: "+message);
        }

        public static string Run()
        {
            var report=new List<string>();
            foreach (var type in new[]{ Works.MGNest, Works.Bunker, Works.Watchtower, Works.Outpost })
                report.Add(Manned(type));
            report.Add(GunFires());
            report.Add(Remanned());
            report.Add(Nobody());
            report.Add(Services());
            return string.Join("; ",report);
        }

        static Structure Raise(Skirmish game,Works type,Vector2 near)
        {
            var f=game.Company;
            var spot=game.FindSite(f,type,near,0,4);
            Require(spot.HasValue,"no room for "+type);
            game.Complete(new Assignment { Type=type, Side=1, Start=spot.Value, End=spot.Value });
            var b=game.Map.Structures[game.Map.Structures.Count-1];
            Require(b.BuiltBy==1,"not a built work: "+type);
            return b;
        }

        static int Until(Skirmish game,int seconds,Func<bool> done)
        {
            for (int t=0;t<seconds*20;t++)
            {
                if (done()) return t/20;
                game.Tick();
            }
            return done() ? seconds : -1;
        }

        static (Skirmish game,Structure work,Section squad) Fixture(Works type)
        {
            var game=new Skirmish(Vale.Load());
            var work=Raise(game,type,game.Company.Yard+new Vector2(30,10));
            var squad=game.StageCheck(1,Role.Line,work.Door+new Vector2(-14,6));
            return (game,work,squad);
        }

        // A finished gun pit, bunker, tower or outpost is held within a minute.
        static string Manned(Works type)
        {
            var (game,work,_)=Fixture(type);
            int seconds=Until(game,60,() => work.Inside>0);
            Require(seconds>=0,$"{type} never manned: {game.CrewStatus(work)}");
            return $"{type} manned in {seconds}s";
        }

        static string GunFires()
        {
            var (game,nest,_)=Fixture(Works.MGNest);
            Require(Until(game,60,() => nest.Inside>0)>=0,"nest never manned");
            var at=nest.Window(0)+nest.Facing(0)*32;
            game.Map.Routes.Nearest(at,Travel.Foot,out at,8);
            game.StageCheck(-1,Role.Line,at);
            bool fired=false;
            int seconds=Until(game,40,() =>
            {
                foreach (var p in game.People)
                    if (p.Team.Side>0 && p.OnGun && p.FireUntil>game.Ticks) fired=true;
                return fired;
            });
            Require(seconds>=0,"the nest's gun never fired at an enemy 32 m out");
            return $"MG fired after {seconds}s";
        }

        static string Remanned()
        {
            var (game,nest,first)=Fixture(Works.MGNest);
            Require(Until(game,60,() => nest.Inside>0)>=0,"nest never manned");
            var second=game.StageCheck(1,Role.Line,nest.Door+new Vector2(12,-8));
            foreach (var p in first.People)
                for (int i=0;i<5 && p.Health!=Condition.Dead;i++) p.ResolveInjury(game.Map,true,0,game.Ticks);
            int seconds=Until(game,90,() => nest.Inside>0 && Holds(nest,second));
            Require(seconds>=0,$"nest not re-manned after its crew fell: {game.CrewStatus(nest)}");
            return $"re-manned in {seconds}s";
        }

        static bool Holds(Structure b,Section s)
        {
            foreach (var p in s.People) if (p.Inside && p.Building==b) return true;
            return false;
        }

        // Nobody free: the label says so and headquarters hears it once.
        static string Nobody()
        {
            var game=new Skirmish(Vale.Load());
            // Everyone sent well beyond reach of the new nest.
            foreach (var g in game.Groups) game.Move(g,game.Company.Yard+new Vector2(10,140));
            var nest=Raise(game,Works.MGNest,game.Company.Yard+new Vector2(30,10));
            for (int t=0;t<20*60;t++) game.Tick();
            var status=game.CrewStatus(nest);
            Require(status!=null && status.StartsWith("Unmanned: needs",StringComparison.Ordinal),$"wrong reason: '{status}', inside {nest.Inside}");
            int notices=0;
            foreach (var d in game.Headquarters.Log) if (d.Text.Contains("Unmanned")) ++notices;
            Require(notices==1,$"{notices} notices for one unmanned nest");
            return "unmanned shown: "+status;
        }

        // Services start on completion: a depot gets stores, a clinic treats
        // the hurt beside it, production buildings can train at once.
        static string Services()
        {
            var game=new Skirmish(Vale.Load());
            var f=game.Company;
            var depot=game.Prebuild(f,Works.Depot);
            Require(depot!=null && depot.Type==Works.Depot,"no depot");
            var clinic=game.Prebuild(f,Works.Clinic);
            Require(clinic!=null && clinic.Type==Works.Clinic,"no clinic");
            var hurt=game.StageCheck(1,Role.Line,clinic.Position+new Vector2(0,-9)).People[2];
            hurt.Wound(false);
            Require(hurt.Health==Condition.Injured,"fixture wound");
            foreach (var type in new[]{ Works.Barracks, Works.MotorPool, Works.Helipad, Works.Lookout, Works.FieldSchool })
                Require(game.Prebuild(f,type)!=null,"no room for "+type);
            foreach (var role in new[]{ Role.Line, Role.Tank, Role.Kite, Role.Sniper, Role.Specialist })
            {
                var error=game.RecruitError(role);
                Require(error==null || !error.StartsWith("Build a",StringComparison.Ordinal),$"{role} not trainable: {error}");
            }
            int healed=Until(game,120,() => hurt.Health==Condition.Fit);
            int stocked=Until(game,360,() => depot.Ammo>0);
            Require(healed>=0,"clinic never treated a casualty beside it");
            Require(stocked>=0,$"depot never stocked: {depot.Run.State} / {depot.Run.Reason}");
            return $"clinic healed, depot stocked, five production buildings train";
        }
    }
}
