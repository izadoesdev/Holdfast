using System;
using System.Linq;
using Siltline.Editor;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline
{
    // What a raid team is bought for, each time beside a rifle squad with the same start.
    internal static class RaidChecks
    {
        static readonly Role[] pair={Role.Specialist,Role.Line};

        internal static string Run()
        {
            string report="";
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            {
                var enemy=army==Faction.Union ? Faction.Frontier : Faction.Union;
                report+=army+": "+Tank(army,enemy)+", "+Helicopter(army,enemy)+", "+Rooftop(army)+"; ";
                Refill(army);
            }
            foreach (bool above in new[]{false,true}) report+=House(above)+"; ";
            Parked();
            return report;
        }

        static Skirmish Open(Faction army,Faction enemy,Vale.Prop[] props=null,int luck=0)
        {
            var layout=CheckTerrain.Flat();
            if (props!=null) layout.props=props;
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:army,thornFaction:enemy),luck);
            game.StageEncounter(0);
            return game;
        }

        // A tank shows its side, with riflemen in the open beyond it. Nobody gives an order. The launchers are for the tank,
        // the rifles for the rest. An Abrams shoots down the first two rounds that would hit it, and that counts as well.
        static string Tank(Faction army,Faction enemy)
        {
            const int runs=4;
            var harm=new int[2];
            int stopped=0;
            for (int i=0;i<2;i++)
            for (int run=0;run<runs;run++)
            {
                var game=Open(army,enemy,luck:run+1);
                var at=game.Map.Size.Center;
                var team=game.StageCheck(1,pair[i],at);
                var tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*62);
                tank.HoldFire=true;
                tank.Leader.Facing=tank.Leader.PreviousFacing=Vector2.up;
                var men=game.StageCheck(-1,Role.Line,at+new Vector2(50,40));
                men.HoldFire=true;
                int all=team.People.Sum(p=>p.BlastAmmo), tubes=all;
                for (int t=0;t<30*Production.TicksPerSecond && !tank.Wiped;t++)
                {
                    var marks=team.People.Select(p=>(p,p.BlastAmmo,p.Target)).ToArray();
                    game.Tick();
                    foreach (var (p,had,mark) in marks)
                        Require(p.BlastAmmo==had || p.Target==tank.Leader || mark==tank.Leader,army+" spent a launcher on somebody on foot");
                    tubes=team.People.Sum(p=>p.BlastAmmo);
                }
                harm[i]+=tank.Wiped ? tank.Durability : tank.Leader.Injuries;
                if (i>0) continue;
                stopped+=tank.Leader.Crew.InterceptorsSpent;
                Require(all-tubes>=2 && team.People[6].BlastAmmo==1,$"{army}: {all-tubes} rounds at a tank, air missile left {team.People[6].BlastAmmo}");
            }
            Require(harm[0]+stopped>harm[1],$"{army} raid team never hit a tank: {harm[0]} and {stopped} shot down against {harm[1]}");
            return $"tank {harm[0]}:{harm[1]} in {runs}, {stopped} shot down";
        }

        // A gunship hovers beyond the reach of any rifle.
        static string Helicopter(Faction army,Faction enemy)
        {
            var hits=new int[2];
            int first=0;
            for (int i=0;i<2;i++)
            {
                var game=Open(army,enemy);
                var at=game.Map.Size.Center;
                var team=game.StageCheck(1,pair[i],at);
                foreach (var p in team.People) p.Facing=p.PreviousFacing=Vector2.right;
                var craft=game.StageCheck(-1,Role.Apache,at+Vector2.right*170);
                craft.HoldFire=true;
                var pilot=craft.Leader;
                pilot.Flight.SetLevel(Laws.LowHeight,0);
                for (int t=0;t<40*Production.TicksPerSecond && pilot.Injuries==0 && pilot.Mobile;t++)
                {
                    game.Tick();
                    if (i==0 && first==0 && team.People[6].BlastAmmo==0) first=game.Ticks;
                }
                hits[i]=pilot.Mobile ? pilot.Injuries : craft.Durability;
                if (i==0) Require(team.People.Where(p=>p.Slot!=6).All(p=>p.BlastAmmo==team.Stats.ShoulderLoad(army,p.Slot)),army+" fired an anti-tank round at a helicopter");
            }
            Require(first>0 && hits[0]>0 && hits[1]==0,$"{army} at a gunship: {hits[0]} against {hits[1]}, missile gone at {first}");
            return $"gunship {hits[0]}:{hits[1]} after {first*Skirmish.Step:F0} s";
        }

        // Eight on one roof, down the ropes, and everybody ends up in the house.
        static string Rooftop(Faction army)
        {
            var layout=Vale.Load(District.RedSalt);
            var yard=Skirmish.Home(layout,1)+new Vector2(130,70);
            Array.Clear(layout.levels,0,layout.levels.Length);
            layout.props=new[]{new Vale.Prop { model="PostOffice",x=yard.x+70,z=yard.y+60,yaw=31,radius=4,size=1 }};
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true,teamCount:2,alderFaction:army));
            game.StageEncounter(0);
            var house=game.Structures.Single(b=>b.RoofAccess);
            var (carrier,unit)=game.Stage(1,Role.BlackHawk,yard);
            var (squad,riders)=game.Stage(1,Role.Specialist,yard+Vector2.right*16);
            Require(game.Board(riders,unit)==null && game.Wait(()=>game.SeatsUsed(unit)==squad.People.Length,90),$"{army}: eight did not fit one helicopter");
            Require(game.Move(unit,house.Center) && game.Wait(()=>carrier.Leader.Position==house.Center && carrier.Leader.Velocity==default,60),army+" missed the roof");
            int from=game.Ticks;
            var refused=game.Unload(unit);
            Require(refused==null && game.Wait(()=>squad.Riding==null,60),$"{army}: {refused ?? carrier.Response}, {squad.People.Count(p=>p.Aboard)} still aboard");
            int down=game.Ticks-from;
            Require(squad.Garrison==house && game.Wait(()=>squad.People.All(p=>p.Inside && p.AtPost),60),
                $"{army}: {squad.People.Count(p=>p.AtPost)} of eight at a post");
            return $"eight down in {down*Skirmish.Step:F0} s";
        }

        // The door of a house six riflemen hold, or its roof.
        static string House(bool above)
        {
            var won=new int[2];
            var lost=new int[2];
            const int runs=6;
            for (int i=0;i<2;i++)
            for (int run=0;run<runs;run++)
            {
                var layout=CheckTerrain.Flat();
                var at=layout.Size.Center;
                layout.props=new[]{new Vale.Prop { model="PostOffice",x=at.x,z=at.y,yaw=31,radius=4,size=1 }};
                var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,versus:true),run+1);
                game.StageEncounter(0);
                var house=game.Structures.Single(b=>b.RoofAccess);
                var enemy=game.StageCheck(-1,Role.Line,house.Door+(house.Door-house.Center).normalized*4);
                Require(game.Garrison(game.Desk(-1).Units[enemy.Id],house) && game.Wait(()=>enemy.People.All(p=>p.Inside),60),"nobody took the house");
                var (team,unit)=game.Stage(1,pair[i],above ? house.Center+Vector2.right*150 : house.Center-(house.Door-house.Center).normalized*34);
                if (above)
                {
                    foreach (var p in enemy.People) if (p.OnDeck) { p.Eject(game.Map,game.Ticks); p.Health=Condition.Dead; }
                    house.Census();
                    var (carrier,lift)=game.Stage(1,Role.BlackHawk,house.Center+new Vector2(150,16));
                    Require(game.Board(unit,lift)==null && game.Wait(()=>team.Riding==carrier && game.SeatsUsed(lift)==team.People.Length,90),"no lift to the held roof");
                    if (game.Move(lift,house.Center)) game.Wait(()=>carrier.Leader.Position==house.Center && carrier.Leader.Velocity==default,60);
                    game.Unload(lift);
                }
                else game.Garrison(unit,house);
                game.Wait(()=>team.Wiped || enemy.Wiped || house.Side==1 && !house.Contested,150);
                if (house.Side==1 && !house.Contested) ++won[i];
                lost[i]+=team.People.Count(p=>p.Health is Condition.Dead or Condition.Unable);
            }
            string score=$"{(above ? "held roof" : "held door")} {won[0]}:{won[1]} of {runs}, losses {lost[0]}:{lost[1]}";
            Require(won[0]>=won[1],"riflemen did better: "+score);
            return score;
        }

        // Everything that was fired and set comes back from a parked truck and from a depot, at its own price.
        static void Refill(Faction army)
        {
            foreach (bool depot in new[]{false,true})
            {
                var game=Open(army,Faction.China);
                var home=game.Company.Sites[0];
                var at=depot ? home.Position+Vector2.right*12 : game.Map.Size.Center;
                var (team,unit)=game.Stage(1,Role.Specialist,at);
                foreach (var p in team.People) p.BlastAmmo=0;
                team.ChargeSpent=true;
                int price=Skirmish.DemolitionCost+Enumerable.Range(0,team.People.Length).Sum(i=>team.Stats.ShoulderLoad(army,i)*team.Stats.ShoulderCost(army,i));
                Section truck=null;
                if (!depot)
                {
                    truck=game.StageCheck(1,Role.Hauler,at+Vector2.up*9);
                    truck.Reserve=truck.Capacity;
                }
                else home.Ammo=home.Goal;
                int before=depot ? home.Ammo : truck.Reserve;
                bool Full() => !team.ChargeSpent && team.People.All(p=>p.BlastAmmo==team.Stats.ShoulderLoad(army,p.Slot));
                Require(game.Wait(Full,30),$"{army} {(depot ? "depot" : "truck")}: charge spent {team.ChargeSpent}, launchers {string.Join(",",team.People.Select(p=>p.BlastAmmo))}");
                Require(before-(depot ? home.Ammo : truck.Reserve)>=price || depot,$"{army}: new launchers for less than {price}");
                Require(game.Wait(()=>!unit.ChargeSpent && unit.Shoulders(air:true) && unit.ArmedLauncher,20),army+" never reported the new launchers");
            }
        }

        // Fire held, they let the launcher go first and both within a moment. A parked helicopter is a target for it too.
        static void Parked()
        {
            var game=Open(Faction.Union,Faction.Frontier);
            var at=game.Map.Size.Center;
            var (team,unit)=game.Stage(1,Role.Specialist,at);
            team.HoldFire=true;
            var tank=game.StageCheck(-1,Role.Tank,at+Vector2.right*60);
            tank.HoldFire=true;
            game.Wait(()=>false,12);
            Require(tank.Leader.Injuries==0 && team.People.All(p=>p.Ammo==p.LoadLimit) && team.People.Count(p=>p.DrawTicks==LauncherSpec.UnslingTicks)==2,
                "a held team fired, or did not shoulder both launchers");
            int word=game.Ticks;
            Require(game.DirectFire(new(){unit},tank.Leader.Key,false,out _,out _)==null && game.Wait(()=>team.People[2].BlastAmmo+team.People[5].BlastAmmo==0,6),
                $"both launchers were not away {(game.Ticks-word)*Skirmish.Step:F1} s after the word");

            game=Open(Faction.China,Faction.Frontier);
            (team,unit)=game.Stage(1,Role.Specialist,at);
            var craft=game.StageCheck(-1,Role.Apache,at+Vector2.right*60);
            Require(game.Wait(()=>craft.Leader.Injuries>0 && team.People[2].BlastAmmo+team.People[5].BlastAmmo<2,20) && team.People[6].BlastAmmo==1,
                "left a helicopter on the ground alone, or fired the air missile at it");
        }
    }
}
