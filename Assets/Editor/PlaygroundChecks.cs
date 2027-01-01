using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class PlaygroundChecks
    {
        static Skirmish Empty(int seed=17) => new(CheckTerrain.Flat(),new MatchRules(BattleMode.Playground),seed);

        static Section Put(Skirmish game,int side,Faction army,Role role,Vector2 at,LanSession desk=null) =>
            Put(game,side,army,Profile.Find(role),at,desk);

        static Section Put(Skirmish game,int side,Faction army,Profile unit,Vector2 at,LanSession desk=null)
        {
            var order=BattleOrder.Place(side,army,unit,at);
            var receipt=desk?.SoloOrder(order) ?? order.Apply(game);
            Require(receipt.Ok,$"{army} {unit.Family} for {side} was refused: {receipt.Error}");
            return game.Sections(side)[^1];
        }

        static void Remove(Skirmish game,Section unit,LanSession desk=null)
        {
            var order=BattleOrder.TakeAway(unit);
            var receipt=desk?.SoloOrder(order) ?? order.Apply(game);
            Require(receipt.Ok,$"{unit.Call} could not be taken away: {receipt.Error}");
        }

        static void Play(Skirmish game,int seconds) { for (int i=0;i<seconds*Production.TicksPerSecond;i++) game.Tick(); }

        static int Losses(Skirmish game,int side) => game.Sections(side).Sum(s=>s.People.Sum(p=>p.Injuries));

        // Two squads of armies that aren't even in this battle meet, stop for an edit and go on.
        static void FightAndEdit()
        {
            var game=Empty();
            var middle=game.Map.Size.Center;
            Play(game,5);
            Require(game.Company.Count==0 && game.Rival.Count==0 && game.Winner==0,"an empty playground has units or a winner");
            var (stores,people)=(game.Company.Supplies,game.Company.Personnel);
            var ours=Put(game,1,Faction.China,Role.Line,middle-Vector2.right*20);
            var theirs=Put(game,-1,Faction.FreeTowns,Role.Line,middle+Vector2.right*20);
            Require(ours.Equipment==Faction.China && theirs.Equipment==Faction.FreeTowns && ours.Side==1 && theirs.Side==-1,"wrong side or army");
            Require((ours.Position-middle).magnitude<25 && game.OwnGroups[ours.Id].Commandable,"the squad isn't there or takes no orders");
            Require(game.Company.Supplies==stores && game.Company.Personnel==people && game.Company.Queue.Count==0,"placing cost something");
            Require(game.Wait(()=>Losses(game,1)+Losses(game,-1)>0,60),"two squads forty metres apart never hurt each other");

            // The clock stands. One leaves, a tank and a helicopter come.
            int tick=game.Ticks, before=game.Rival.Count;
            Remove(game,theirs);
            Require(theirs.Safe && game.Rival.Count==before-1 && theirs.People.All(p=>!p.Mobile),"the removed squad still stands there");
            Require(theirs.People.All(p=>!game.Headquarters.Contacts.ContainsKey(p.Key)) &&
                game.people.All(p=>p.Target?.Team!=theirs),"somebody still aims at the removed squad");
            Require(!BattleOrder.TakeAway(theirs).Apply(game).Ok,"a removed squad was removed twice");
            var parked=Put(game,1,Faction.Frontier,Role.Tank,middle-Vector2.right*100);
            var blocked=middle-Vector2.up*100;
            game.Map.Routes.Block(blocked,30,Travel.Wheel);
            Require(BattleOrder.Restage(parked,blocked).Apply(game).Error==Skirmish.NoRoom && !parked.Safe,
                "a blocked move lost the original tank");
            var next=middle-Vector2.right*60;
            Require(BattleOrder.Restage(parked,next).Apply(game).Ok && parked.Safe,"the tank could not be moved after a refusal");
            var tank=game.Sections(1)[^1];
            Require(tank.Position==next && tank.Equipment==parked.Equipment,"move changed army or position");
            var pickup=Put(game,-1,Faction.FreeTowns,Role.Hauler,middle+Vector2.right*40);
            var gunship=Put(game,-1,Faction.Union,Role.Apache,middle+new Vector2(60,60));
            Require(game.Ticks==tick && tank.Vehicle==VehicleLibrary.For(tank.Stats,Faction.Frontier) && gunship.Leader.Flight!=null,"wrong vehicle");
            Play(game,40);
            Require(pickup.Leader.Injuries>0,"the tank never fired on the truck in front of it");
            Require(game.Winner==0 && game.Ticks==tick+40*Production.TicksPerSecond,"the battle didn't go on");
        }

        // Everything every army fields, on both sides, each on its own ground. Then the clock runs.
        static void Everybody()
        {
            var game=Empty();
            var hulls=new List<Section>();
            foreach (int side in new[]{1,-1})
            foreach (Faction army in Enum.GetValues(typeof(Faction)))
            foreach (var unit in Profile.Orders.Where(p=>!p.Attached && p.Serves(army)))
            {
                // All on the same spot: they make room for each other.
                var at=game.Map.Size.Center+new Vector2(side*140,((int)army-1.5f)*70+(hulls.Count%3-1)*20);
                if (!game.StandingRoom(side,unit,army,at,out _)) at+=Vector2.right*side*40;
                var put=Put(game,side,army,unit,at);
                Require(put.Equipment==army && put.Stats==unit && put.Leader!=null,$"{army} {unit.Family} came as something else");
                if (!unit.Human) hulls.Add(put);
            }
            for (int i=0;i<hulls.Count;i++)
            for (int j=0;j<i;j++)
                Require((hulls[i].Position-hulls[j].Position).magnitude>1,$"{hulls[i].Call} stands in {hulls[j].Call}");
            Play(game,3);
            foreach (var unit in hulls) if (!unit.Wiped) Remove(game,unit);
            Play(game,2);
        }

        // Riders leave with their vehicle, and a wrong order is refused before it does anything.
        static void Limits()
        {
            var game=Empty();
            var middle=game.Map.Size.Center;
            var truck=Put(game,1,Faction.Union,Role.Hauler,middle);
            var squad=Put(game,1,Faction.Union,Role.Line,middle-Vector2.right*12);
            Require(game.Board(game.Groups[squad.Id],game.Groups[truck.Id])==null && game.Wait(()=>squad.Riding==truck,90),"nobody got in");
            Require(!BattleOrder.Restage(truck,middle+Vector2.up*60).Apply(game).Ok && squad.Riding==truck && !truck.Safe,
                "moving a loaded truck lost its passengers");
            Remove(game,truck);
            Require(squad.Safe && game.Company.Count==0,"the riders stayed behind in the air");
            Play(game,3);

            game.Map.Routes.Block(middle,6,Travel.Foot);
            game.Map.Routes.Block(middle,6,Travel.Wheel);
            var aside=Put(game,1,Faction.Union,Role.Line,middle);
            Require((aside.Position-middle).magnitude is >4 and <20,"blocked ground didn't push the squad aside");

            // Three clicks on the same place.
            var spot=middle+Vector2.up*60;
            var one=Put(game,1,Faction.Union,Role.Line,spot);
            var two=Put(game,-1,Faction.China,Role.Line,spot);
            var tank=Put(game,1,Faction.Union,Role.Tank,spot);
            Require((one.Leader.Position-two.Leader.Position).magnitude>=1 && one.People.Concat(two.People).All(p=>
                (p.Position-tank.Position).magnitude>=Routes.WreckSize(tank).magnitude),"units put on the same place stand in each other");

            bool Passes(Skirmish battle,BattleOrder order)
            {
                try { LanStateChecks.Transfer(battle,battle,order); return true; }
                catch (InvalidDataException) { return false; }
            }
            var line=Profile.Find(Role.Line);
            var good=BattleOrder.Place(-1,Faction.China,line,middle);
            Require(!Passes(game,new BattleOrder(Request.StartArmies,value:(int)BattleStart.Artillery)),
                "a peer could add opening units");
            Require(Passes(game,good) && !Passes(CheckTerrain.Flat().Duel(),good),"placing must work in the playground and nowhere else");
            Require(!Passes(game,BattleOrder.Place(2,Faction.Union,line,middle)) &&
                !Passes(game,BattleOrder.Place(1,Faction.Union,Profile.Runner,middle)),"a side or unit that isn't there was accepted");
        }

        // The computer leads what it was given, attacks with it and never buys.
        static void Computer()
        {
            var game=Empty();
            // Out in the field. One squad alone at its own yard stays there as the guard.
            var field=Vector2.Lerp(game.Map.Size.Center,game.Rival.Yard,.4f);
            var line=Put(game,-1,Faction.Frontier,Role.Line,field);
            Put(game,-1,Faction.Frontier,Role.Engineer,field+Vector2.up*12);
            var from=line.Position;
            float farthest=0;
            for (int i=0;i<180;i++)
            {
                Play(game,1);
                farthest=Mathf.Max(farthest,(line.Position-from).magnitude);
                Require(game.Rival.Queue.Count==0 && game.Sections(-1).Count(s=>!s.Stats.Attached)==2 && !game.Rival.Air.Active,"the computer called for more");
            }
            Require(farthest>40,$"the computer left its squad where it stood: {farthest:F0} m");
        }

        // The recorded battle gives the same one again, and its first step gives back the first setup.
        static void ResetAndReplay()
        {
            var game=Empty(23);
            var desk=new LanSession();
            desk.Record(game);
            var middle=game.Map.Size.Center;
            var first=Put(game,1,Faction.Union,Role.Line,middle-Vector2.right*20,desk);
            var mistake=Put(game,-1,Faction.China,Role.Tank,middle+Vector2.right*50,desk);
            var second=Put(game,-1,Faction.Frontier,Role.Line,middle+Vector2.right*20,desk);
            Remove(game,mistake,desk);
            var move=new BattleOrder(Request.Move,game.Groups[first.Id]) { Point=middle-Vector2.right*50 };
            Require(desk.SoloOrder(move).Ok,"no order before the first step");
            var spots=game.people.Select(p=>p.Position).ToArray();
            Play(game,20);
            Remove(game,second,desk);
            Put(game,-1,Faction.FreeTowns,Role.Mortar,middle+Vector2.right*60,desk);
            Play(game,20);
            var groups=new List<Group>[9];
            var saved=desk.Capture(middle,100,0,0,new(),groups);
            uint end=game.LanFingerprint();

            Skirmish Again(BattleResume save)
            {
                var copy=Empty(save.Seed);
                var replay=new LanSession();
                replay.Replay(save,copy);
                for (int i=0;i<1000 && !replay.CaughtUp(save);i++) replay.Advance(0,1,int.MaxValue);
                return copy;
            }
            var again=Again(saved);
            Require(again.Ticks==game.Ticks && again.LanFingerprint()==end,"the same orders made another battle");
            var reset=Again(desk.Opening(middle,100,0));
            Require(reset.Ticks==0 && reset.people.Select(p=>p.Position).SequenceEqual(spots),"Reset didn't bring back the first setup");
            Require(reset.Company.Count==1 && reset.Rival.Count==1 && !reset.Sections(-1)[1].Safe && reset.Sections(-1)[0].Safe &&
                reset.Groups[0].Destination==middle-Vector2.right*50,"Reset lost a unit, an order or a removal");
            Play(reset,20);
            Require(reset.Ticks==20*Production.TicksPerSecond,"a reset battle doesn't start");
        }

        static void Starts()
        {
            foreach (BattleMode mode in Enum.GetValues(typeof(BattleMode)))
            foreach (var start in new[]{BattleStart.Storm,BattleStart.Helicopters,BattleStart.Artillery,BattleStart.LastStand})
            {
                var rules=new MatchRules(mode,alderFaction:Faction.FreeTowns,thornFaction:Faction.China);
                var game=new Skirmish(Vale.Load(),rules,17);
                using var desk=new LanSession();
                desk.Record(game);
                // Seed 17 draws a clear day.
                float clear=game.Map.Layout.Land.Visibility;
                Require(game.Map.WeatherAt(0).Visibility==clear,"seed 17 has weather of its own");
                var order=new BattleOrder(Request.StartArmies,value:(int)start);
                Require(desk.SoloOrder(order).Ok,$"{mode} refused {start}");
                foreach (var f in game.Armies)
                {
                    var troops=game.Sections(f.Side);
                    Require(start switch {
                        BattleStart.Helicopters=>troops.Count(s=>s.Stats.Gunship && s.Equipment==f.Faction)==1,
                        BattleStart.Artillery=>troops.Count(s=>Profile.Battery(s.Role) && s.Stats.Serves(f.Faction) && s.Equipment==f.Faction)==2,
                        BattleStart.Storm=>game.Map.WeatherAt(0).Visibility<clear && game.StartingGround.WeatherAt(0).Visibility<clear,
                        _=>f.Supplies==0 && f.Personnel==0 && troops.Any(s=>s.Role==Role.Line)
                    },$"{mode} {start} wrong for {f.Faction}");
                }
                var copy=new Skirmish(Vale.Load(),rules,17);
                using var replay=new LanSession();
                var reset=desk.Opening(game.Map.Size.Center,100,0);
                replay.Replay(reset,copy);
                replay.Advance(0,1,int.MaxValue);
                Require(replay.CaughtUp(reset) && copy.LanFingerprint()==game.LanFingerprint() && copy.Started==start &&
                    copy.Map.WeatherAt(0).Visibility==game.Map.WeatherAt(0).Visibility,
                    $"{mode} lost {start} on replay");
                game.Tick();
                Require(!order.Apply(game).Ok,"late opening accepted");
            }
        }

        public static void Run()
        {
            FightAndEdit();
            Everybody();
            Limits();
            Computer();
            ResetAndReplay();
            Starts();
            Debug.Log("Playground checks passed");
        }
    }
}
