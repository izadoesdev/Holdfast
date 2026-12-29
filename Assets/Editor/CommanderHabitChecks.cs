using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;
using Habit=Siltline.Commander.Habit;

namespace Siltline.Editor
{
    internal static class CommanderHabitChecks
    {
        const int Seed=17;

        internal static string Run()
        {
            var land=CheckTerrain.Flat();
            Replay(land);
            var game=land.Duel(seed:Seed);
            var map=game.StartingGround;
            var flag=TownChecks.Seen(map,2);
            var target=new Vector2(400,300);
            var from=target+Vector2.left*230;
            var bid=new float[4];
            var tank=new float[4];
            var turn=new float[4];
            var raid=new int[4];
            var patrol=new int[4];
            var names=new HashSet<string>();
            Commander haddad=null;
            uint? draw=null;
            float? sight=null;
            var normal=new Force(-1,game.Rival.Yard,"Test",0);
            // Rotate just the public draw position. Same yard, kit, clock, reports and decision stream.
            for (int seat=0;seat<4;seat++)
            {
                var force=new Force(-1,game.Rival.Yard,"Test",0) { Turn=seat };
                var desk=new CommandPost();
                var line=Station(desk,map,Role.Line,flag.BlockCenter(0),1);
                var ai=new Commander(force,map,seed:Seed,towns:new[]{flag},desk:desk);
                int i=(int)ai.Style;
                names.Add(ai.Name);
                if (ai.Style==Habit.Haddad) haddad=ai;
                draw??=ai.DecisionState;
                Require(draw==ai.DecisionState,"A habit consumed a decision draw");
                ai.Think(desk,1,false);
                var quote=force.RecruitOffer(Role.IFV);
                bid[i]=ai.Bids(Role.IFV,1,quote,0).escort;
                tank[i]=ai.Bids(Role.Tank,1,force.RecruitOffer(Role.Tank),0).escort;
                sight??=new Look(line.Leader,1).Radius;
                Require(line.Stats==Profile.Roster[(int)Role.Line] && new Look(line.Leader,1).Radius==sight &&
                    force.Supplies==normal.Supplies && force.Personnel==normal.Personnel &&
                    force.Inbound.Interval==normal.Inbound.Interval && force.Draft==normal.Draft,
                    "A preference changed the quote or income");
                foreach (var unit in Profile.Roster)
                    Require(force.Offers(unit)==normal.Offers(unit) && (!force.Offers(unit) ||
                        force.RecruitOffer(unit.Family)==normal.RecruitOffer(unit.Family)),"Roster or cost changed");
                Require(ai.PlanFlank(target,from),"No route around an open field");
                turn[i]=Vector2.Angle(ai.attack.FirePost-target,ai.attack.FlankPost-target);
                desk.BaseReport(0,target,true,1,main:true);
                desk.BaseReport(1,from,true,1);
                ai.Secured=3;
                raid[i]=ai.RaidSites()[0].id;
                for (int guard=0;guard<=Laws.Quarter;guard++)
                    ai.picture.Contacts[guard]=new Sighting(guard,1,"Guard",from,Vector2.right,Role.Line);
                Require(ai.RaidSites()[0].id==0,"A guarded site still got priority");
                desk.BaseReport(1,from,false,2);
                Require(ai.RaidSites().Count==1,"A lost report still drew a raid");
                patrol[i]=Opening(ai.Style,flag,desk.Units[0]);
            }
            Require(names.Count==4,"Repeated name");
            Cover(haddad,map,target,from);
            string result=$"Seed {Seed}. IFV {bid[1]:F5} to {bid[0]:F5}, tank {tank[1]:F5} to {tank[0]:F5}, turn {turn[0]:F1} to {turn[1]:F1}, "+
                $"raid first site {raid[0]} to {raid[2]}, crossing patrol {patrol[0]} to {patrol[3]}";
            for (int i=0;i<4;i++)
                Require((bid[i]>bid[1] && tank[i]>tank[1])==(i==(int)Habit.Voss) && (turn[i]>turn[0])==(i==(int)Habit.Haddad) &&
                    raid[i]==(i==(int)Habit.Nadir ? 1 : 0) && patrol[i]==(i==(int)Habit.Vale ? Town.FrontBlocks : 0),result);
            return result;
        }

        static void Cover(Commander ai,Battlefield map,Vector2 target,Vector2 from)
        {
            ai.picture.Contacts.Clear();
            var direct=ai.attack.FirePost;
            var cover=target+Commander.Turn(direct-target,15);
            map.BlockSite(direct+Vector2.left,0.65f);
            map.Dig(cover-Vector2.up*3,cover+Vector2.up*3);
            Require(ai.PlanFlank(target,from) && map.Sheltered(ai.attack.FirePost),
                $"Haddad missed cover at {cover}, chose {ai.attack.FirePost}");
            ai.Operations.Add(new Operation { Objective=target,Axis=ai.attack.FirePost,Kind=Approach.Flank,End=0,Failed=true });
            Require(ai.PlanFlank(target,from) && !map.Sheltered(ai.attack.FirePost),"Retried the failed sector");
        }

        static int Opening(Habit style,Town flag,Group squad)
        {
            var report=flag.Reported(-1,1);
            var plan=new Commander.TownPlan(new[]{new Commander.TownView{Report=report},new Commander.TownView{Report=report}},-1,-1,1);
            plan.Begin(1,Town.Standard,-1);
            for (int i=0;i<Town.FrontBlocks;i++)
            {
                var place=plan.Enlist(i==0 ? squad : new Group(i,"Patrol",Role.Line,-1,i),-1,false,DeliverySchedule.FirstRecruits,true,false);
                plan.Reach(place,0,60);
                plan.Reach(place,1,65);
            }
            Require(plan.OpeningTarget(1,Seed,1,style)==0,"Opening repeated a ruled-out crossing");
            int choice=plan.OpeningTarget(-1,Seed,1,style);
            plan.Settle(0,true,choice);
            return plan.Army.FindAll(p=>p.Fixed && p.Town==1).Count;
        }

        static void Replay(Vale land)
        {
            var rules=new MatchRules(BattleMode.TownControl);
            var a=new Skirmish(land,rules,Seed);
            var b=new Skirmish(land,rules,a.MatchSeed) { Viewer=-1 };
            var name=a.Resident.Name;
            for (int t=0;t<120;t++) { a.Tick(); b.Tick(); }
            Require(a.Resident.Name==name && b.Resident.Name==name && a.StateHash()==b.StateHash() &&
                a.LanFingerprint()==b.LanFingerprint(),"Selection or opening diverged");
            a.Result=Ending.TownsWon;
            b.Result=Ending.TownsLost;
            a.Rival.Beaten=true;
            var lost=new BattleReport(a);
            var won=new BattleReport(b);
            Require(a.Planner(a.Rival)==null && lost.Armies[0].Leader==null && lost.Armies[0].Plan==null &&
                lost.Armies[1].Plan.StartsWith(name.Split(' ')[1]+" lost · ") && won.Armies[1].Plan.StartsWith(name.Split(' ')[1]+" won · ") &&
                a.Resident.OpeningTown>=0 && lost.Armies[1].Plan.Contains(a.Towns[a.Resident.OpeningTown].Name),
                "The report lost the commander or misrepresented the opening: "+lost.Armies[1].Plan);
            var four=new Skirmish(land,rules.Armies(4,15),Seed);
            var names=new HashSet<string>();
            foreach (var army in four.sides)
                Require(four.Planner(army) is Commander ai && names.Add(ai.Name),"Duplicate commander in one battle");
        }
    }
}
