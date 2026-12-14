using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    static class TownChecks
    {
        static void Require(bool ok,string detail)
        {
            if (!ok) throw new InvalidOperationException("Town Control: "+detail);
        }

        static string Routes(Skirmish game)
        {
            var map=game.Map;
            Require(game.Towns.Count==5,map.Layout.Name+" town count");
            var path=new List<Vector2>();
            float Distance(Vector2 at,Town town)
            {
                Require(map.Routes.Plan(at,town.Center,Travel.Foot,path),"unreachable "+town.Name);
                float length=0;
                foreach (var p in path) { length+=Vector2.Distance(at,p); at=p; }
                return length;
            }
            string summary="";
            float west=0,east=0;
            var fromWest=new List<float>();
            var fromEast=new List<float>();
            foreach (var town in game.Towns)
            {
                Require(map.Routes.Free(town.Center,Travel.Foot),"blocked "+town.Name);
                Require(map.Structures.FindAll(b=>Vector2.Distance(b.Center,town.Center)<=Town.Radius).Count>=2,
                    "not built up: "+town.Name);
                foreach (var other in game.Towns)
                    Require(other==town || other.Name!=town.Name && Vector2.Distance(other.Center,town.Center)>80,
                        "duplicate or crowded: "+town.Name);
                float a=Distance(map.Yard,town),b=Distance(map.Opposite,town);
                west+=a; east+=b;
                fromWest.Add(a);
                fromEast.Add(b);
                summary+=$" {town.Name} {a:F0}/{b:F0}m";
            }
            Require(Mathf.Abs(fromWest[0]-fromEast[4])<=8 && Mathf.Abs(fromWest[1]-fromEast[3])<=5 &&
                Mathf.Abs(fromWest[2]-fromEast[2])<=4,"uneven opening routes:"+summary);
            Require(Mathf.Abs(fromWest[3]-fromEast[1])<=10 && Mathf.Abs(fromWest[4]-fromEast[0])<=25 &&
                Mathf.Abs(west-east)<=.03f*Mathf.Min(west,east),"uneven cross-map routes:"+summary);
            return map.Layout.Name+":"+summary;
        }

        static void Flags(Skirmish game)
        {
            var flag=new Town(game.Map,0);
            var p=game.Sections(1)[0].Leader;
            var vehicle=game.Sections(-1)[1].Leader;
            p.Position=vehicle.Position=flag.Center;
            var sample=new List<Person>{p,vehicle};
            p.Health=Condition.Unable;
            flag.Sample(sample);
            p.Health=Condition.Fit;
            p.Duty=Duty.Evacuated;
            flag.Sample(sample);
            p.Duty=Duty.Waiting;
            p.Team.Isolated=true;
            flag.Sample(sample);
            Require(flag.Claim==0 && !flag.Contested,"incapacitated, evacuated, absent or vehicle captured");
            p.Team.Isolated=false;
            flag.Sample(sample);
            Require(flag.Claim==1 && !flag.Contested,"one person beside a vehicle");
            flag.Advance(false,false);
            Require(flag.Claim==0,"abandoned claim");
            foreach (bool blue in new[]{true,false})
            {
                int side=blue?1:-1;
                for (int i=1;i<Town.Seconds;++i) flag.Advance(blue,!blue);
                flag.Advance(true,true);
                Require(flag.Contested && flag.Owner==0 && flag.Claim==side*(Town.Seconds-1),"contest did not freeze");
                flag.Advance(blue,!blue);
                Require(flag.Owner==side && flag.Scoring==0,"capture boundary");
                flag.Advance(false,false);
                Require(flag.Scoring==side,"empty owned flag");
                flag.Advance(true,true);
                Require(flag.Scoring==0 && flag.Owner==side,"contested income");
                for (int i=1;i<Town.Seconds;++i) flag.Advance(!blue,blue);
                Require(flag.Owner==side && flag.Scoring==0,"neutralization timing");
                flag.Advance(!blue,blue);
                Require(flag.Owner==0 && flag.Claim==0,"skipped neutral phase");
                for (int i=0;i<Town.Seconds;i++) flag.Advance(blue,!blue);
                for (int i=0;i<Town.Grace;i++) flag.Advance(false,false);
                Require(flag.Owner==side && flag.Scoring==side,"early abandonment");
                flag.Advance(!blue,blue);
                Require(flag.VacantSeconds==Town.Grace && flag.Scoring==0,"challenger renewed an empty flag");
                flag.Advance(blue,!blue);
                Require(flag.VacantSeconds==0 && flag.Scoring==side,"relief did not renew control");
                for (int i=0;i<=Town.Grace;i++) flag.Advance(false,false);
                Require(flag.Owner==0 && flag.Scoring==0,"unguarded town kept scoring");
            }
            game.Company.Sites[0].Lost=game.Rival.Sites[0].Lost=true;
            Ending Result(int a,int b) => game.Rules.Resolve(100000,game.Company,game.Rival,a,b);
            Require(Result(0,0)==Ending.None && Result(Town.Standard,Town.Standard)==Ending.None &&
                Result(Town.Standard+1,Town.Standard)==Ending.TownsWon && Result(Town.Standard,Town.Standard+1)==Ending.TownsLost,
                "HQ shortcut or side-biased tiebreak");
        }

        static void Relief(Skirmish game)
        {
            var near=game.Towns[4];
            var desk=new CommandPost();
            for (int i=0;i<2;i++)
            {
                var s=new Section(i,-1,Role.Line,"Town "+i,i==0?near.Center:game.Map.Opposite,-1,game.Map,i*100);
                desk.Register(s);
                desk.Receive(new RollCall(s,1),1);
            }
            var ai=new Commander(game.Rival,game.Map.Layout.relays,towns:game.Towns);
            for (int i=0;i<Town.Seconds;i++) near.Advance(false,true);
            near.Advance(true,true);
            ai.Think(desk,1,false);
            Require(ai.Orders.Exists(d=>d.Group==1 && d.Point==near.Center && d.Reason=="Reinforce town"),
                "ignored contested town");
            for (int i=0;i<2*Town.Seconds;i++) near.Advance(true,false);
            desk.Units[0].Safe=true;
            desk.Units[1].ReportedAt=301;
            ai.Think(desk,301,false);
            Require(ai.Orders.Exists(d=>d.Group==1 && d.Point==near.Center && d.Reason=="Retake town"),"ignored lost town");
        }

        internal static string Run(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl);
            Require(rules.TownTarget==4500,"default points");
            foreach (int target in new[]{Town.Short,Town.Medium,Town.Standard,Town.Long})
            {
                var match=new MatchRules(BattleMode.TownControl,townTarget:target);
                Require(match.Resolve(0,null,null,target-1,0)==Ending.None &&
                    match.Resolve(0,null,null,target,target)==Ending.None &&
                    match.Resolve(0,null,null,target,0)==Ending.TownsWon &&
                    match.Resolve(0,null,null,0,target)==Ending.TownsLost,"point goal "+target);
            }
            var game=new Skirmish(vale,rules,17);
            var replay=new Skirmish(vale,rules,17);
            string summary=Routes(game)+"; "+Routes(new Skirmish(vale.Frostmill(),rules,17));
            Require(game.Towns.Count==5 && game.Rules.Deadline==0,"setup");
            for (int i=0;i<20*100;++i) { game.Tick(); replay.Tick(); }
            Require(game.StateHash()==replay.StateHash() && game.RivalScore>0,"opening stalled or diverged");
            Flags(replay);
            Relief(replay);
            bool defended=false;
            while (game.Winner==0 && game.Ticks<20*(Town.Standard+120))
            {
                game.Tick();
                if (game.Ticks%100!=0) continue;
                int staffed=0;
                foreach (var town in game.Towns)
                    if (town.Owner<0)
                        foreach (var g in game.ResidentDesk.Units)
                            if (g.Ready && g.Stats.Human && !g.EnRoute && Vector2.Distance(g.Position,town.Center)<Town.Radius)
                            { ++staffed; break; }
                defended|=staffed>=2;
                Require(game.Resident.Attacks==0 && !game.Company.Sites[0].Lost,"scripted base attack");
            }
            Require(defended && game.Result==Ending.TownsLost && game.RivalScore>=Town.Standard,
                $"passive battle: defended={defended}, score {game.RivalScore} at {game.Seconds}s");
            Require(game.Seconds>=Town.Standard/5+Town.Seconds,"faster than a five-town sweep");
            int end=game.Ticks;
            game.Tick();
            Require(game.Ticks==end,"continued after victory");

            // Same sim path as -check-towns, with no camera or input devices.
            // The player scenario selects the short goal; the passive battle above uses the default.
            var player=new Skirmish(vale,new MatchRules(BattleMode.TownControl,townTarget:Town.Short));
            var first=player.Towns[0];
            Require(player.CompanyScore==0 && player.RivalScore==0 && first.Owner==0,"fresh match");
            var scout=player.Groups[3];
            Require(scout.Role==Role.Scout && player.Move(scout,first.Center),"opening order");
            while (player.CompanyScore==0 && player.Ticks<2400) player.Tick();
            int score=player.CompanyScore;
            Require(score>0 && first.Owner==1,"company never reached first town");
            player.StageTownContest();
            Require(first.Contested && player.CompanyScore==score,"income during contest");
            player.FinishTownCheck();
            Require(player.Result==Ending.TownsWon,$"company score {player.CompanyScore} vs {player.RivalScore}");
            return summary+$"; resident held multiple towns and won at {game.Seconds:F0}s; company won at {player.Seconds:F0}s";
        }
    }
}
