using System;
using UnityEngine;
using Object=UnityEngine.Object;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class TemporaryChecks
    {
        internal static void Run(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,supplies:300,teamCount:3));
            var gap=game.Bridges[1];
            var road=game.Bridges[2];
            var (machine,excavator)=game.Stage(1,Role.Mole,gap.A-gap.Axis*8);
            var force=machine.Company;
            var at=gap.Center;
            void Until(Func<bool> ready,string reason) => Require(game.Wait(ready,60),reason);

            Require(!gap.Open && road.Open && game.Decks.Order(game.Groups[0],at,true)!=null &&
                game.Decks.Order(excavator,road.Center,true)!=null &&
                game.Decks.Order(excavator,force.Yard,true)!=null,"invalid site or crew accepted");
            force.Supplies=Skirmish.TemporaryBridges.Cost-1;
            Require(game.Decks.Order(excavator,at,true)!=null && machine.BridgeWork==null,"unfunded order");
            force.Supplies=300;
            uint before=game.LanFingerprint();
            Require(game.Decks.Order(excavator,gap.A,false)==null && before==game.LanFingerprint(),
                "preview changed the battle");
            Require(game.Decks.Order(excavator,at,true)==null && force.Supplies==300-Skirmish.TemporaryBridges.Cost &&
                game.Decks.Order(game.Groups[3],at,true)!=null && game.Decks.At(gap,-1)==null &&
                game.Decks.Order(game.ResidentDesk.Units[3],at,false)==null,"reservation or enemy information leak");
            Until(()=>machine.BridgeWork?.Completed>.05,"excavator never began work");
            Require(!gap.Open && !game.Map.Routes.Free(at,Travel.Foot),"unfinished deck took traffic");
            var job=machine.BridgeWork;
            double initial=job.Completed;
            game.Decks.Pause(job.Bank,game.Ticks+3);
            game.Tick();
            Require(job.Completed==initial,"excavator worked through an impact");
            Until(()=>job.Completed>initial,"excavator never resumed");
            float stock=force.Supplies;
            game.Stop(excavator);
            for (int i=0;i<100 && machine.AwaitingOrder(excavator);i++)
            {
                Require(machine.BridgeWork==job,"excavator stopped before the word had arrived");
                // A supply truck can arrive while Stop is on the radio.
                int trips=game.Inbound.Deliveries, supplies=force.NextSupplies;
                game.Tick();
                if (game.Inbound.Deliveries>trips) stock+=supplies;
            }
            double done=job.Completed;
            Require(machine.BridgeWork==null && !gap.Open && force.Supplies==stock && game.Decks.At(gap,1)==job &&
                job.Crew==null && done>initial,"the deck or its price went with the crew that left it");

            game.DamageBridges(BlastCharge.Hellfire,road.Center.World(road.Height(road.Center)));
            var crew=game.StageCheck(-1,Role.Engineer,road.B+road.Axis*6);
            var engineers=game.ResidentDesk.Units[crew.Id];
            stock=force.Supplies;
            Require(road.Ruined && game.Decks.Order(engineers,road.Center,true)==null && crew.BridgeWork.Reverse &&
                game.Decks.Order(excavator,at,true)==null && machine.BridgeWork==job && force.Supplies==stock,
                "repair from the far bank failed, or going on began again or cost supplies");
            Until(()=>crew.BridgeWork?.Completed>.05,"engineers never began work");
            double laid=crew.BridgeWork.Completed;
            foreach (var p in crew.People) p.Suppress(road.Center,.9f,game.Ticks);
            game.Tick();
            Require(crew.BridgeWork.Completed==laid,"engineers worked through suppression");
            Until(()=>gap.Open && road.Open,"crossings did not open after recovery");
            Require(gap.Temporary && road.Temporary && crew.BridgeWork==null && machine.BridgeWork==null &&
                game.Map.Routes.Free(at,Travel.Wheel) && game.Map.Routes.Free(road.Center,Travel.Foot),
                "deck and traffic disagree");
            CheckMesh(gap);
            Handover(vale);

            game.DamageBridges(BlastCharge.Hellfire,at.World(gap.Height(at)));
            var relief=game.StageCheck(2,Role.Mole,gap.B+gap.Axis*5);
            Require(gap.Ruined && game.Decks.Order(game.Desk(2).Units[relief.Id],at,true)==null,
                "a third army could not rebuild the destroyed deck");
            relief.Leader.Wound(true,game.Ticks,Profile.Durability(Role.Mole));
            game.Tick();
            Require(relief.BridgeWork==null && !gap.Open,"a destroyed machine kept building");
        }

        // An excavator begins the deck and engineers finish it: from the same bank, for no new price, as fast as they are many.
        static void Handover(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,supplies:500));
            var gap=game.Bridges[1];
            var force=game.Of(1);
            var at=gap.Center;
            Section Crew(int side,Role role,Vector2 place)
            {
                var team=game.StageCheck(side,role,place);
                team.HoldFire=true;
                return team;
            }
            Group Unit(Section team) => game.Desk(team.Side).Units[team.Id];
            void Until(Func<bool> ready,string reason) => Require(game.Wait(ready,60),reason);
            BridgeWork Half(Section team)
            {
                string refused=game.Decks.Order(Unit(team),at,true);
                Require(refused==null,$"crew refused: {refused}");
                var job=team.BridgeWork;
                Until(()=>job.Completed>=.5,"half a deck was never laid");
                game.Stop(Unit(team));
                Until(()=>job.Crew==null && !Unit(team).Pending,"the crew never left");
                return job;
            }

            var machine=Crew(1,Role.Mole,gap.A-gap.Axis*8);
            var deck=Half(machine);
            double share=deck.Completed;
            var across=Crew(1,Role.Engineer,gap.B+gap.Axis*6);
            Require(game.Decks.Order(Unit(across),at,true)==null && across.BridgeWork==deck,"a crew that can walk round was refused");
            game.AdvanceTicks(100);
            Require(deck.Completed==share && game.Decks.At(gap,-1)==null && !gap.Open,"the deck grew from the bank where it wasn't begun");
            game.Stop(Unit(across));
            Until(()=>deck.Crew==null && !Unit(across).Pending,"the crew on its way never left");
            Require(deck.Completed==share && game.Decks.At(gap,1)==deck,"nobody was there and the deck changed");

            force.Supplies=0;
            var second=Crew(1,Role.Engineer,gap.A-gap.Axis*6+Vector2.Perpendicular(gap.Axis)*5);
            uint before=game.LanFingerprint();
            Require(game.Decks.Order(Unit(second),at,false)==null && game.LanFingerprint()==before &&
                game.Decks.Order(Unit(second),at,true)==null && second.BridgeWork==deck && deck.Completed==share && force.Supplies==0,
                "going on took supplies or began again");
            Require(game.Decks.Order(Unit(machine),at,true)!=null,"two crews on one deck");
            int Hands() => Array.FindAll(second.People,p=>p.Duty==Duty.Working).Length;
            double Step() { double was=deck.Completed; game.Tick(); return deck.Completed-was; }
            Until(()=>Hands()==3,"engineers never took over");
            double three=Step();
            second.People[2].Wound(true,game.Ticks);
            game.Tick();
            Until(()=>Hands()==2 || gap.Open,"the others stopped as well");
            double two=Step();
            Require(three>0 && Math.Abs(two/three-2/3.0)<1e-6,$"three lay {three} a tick, two {two}");
            Until(()=>gap.Open,"engineers never finished the deck");
            Require(game.Decks.At(gap,1)==null && second.BridgeWork==null,"a finished deck was kept as work");

            // Given up, it returns what isn't built. If somebody else opens the crossing first, all of it goes back.
            foreach (bool rival in new[]{false,true})
            {
                game.DamageBridges(BlastCharge.Hellfire,at.World(gap.Height(at)));
                force.Supplies=Skirmish.TemporaryBridges.Cost;
                deck=Half(machine);
                int rest=rival ? Skirmish.TemporaryBridges.Cost : deck.Unspent(Skirmish.TemporaryBridges.Cost);
                float stock=force.Supplies;
                Require(rival || rest is >0 and <=Skirmish.TemporaryBridges.Cost/2 && game.Engineering.Clear(Unit(machine),at,true)==null,
                    "the crew couldn't give its deck up");
                if (rival)
                {
                    Require(game.Decks.Order(Unit(Crew(-1,Role.Mole,gap.B+gap.Axis*8)),at,true)==null,"the other side noticed the deck");
                    Until(()=>
                    {
                        if (game.Decks.At(gap,1)==null) return true;
                        stock=force.Supplies;
                        return false;
                    },"the rival never finished");
                }
                Require(force.Supplies==stock+rest && game.Decks.At(gap,1)==null && gap.Open==rival,
                    $"{force.Supplies-stock} of {rest} supplies came back");
            }
        }

        static void CheckMesh(BridgeSpan span)
        {
            var parent=new GameObject("Temporary deck check");
            float length=Vector2.Distance(span.A,span.B);
            var deck=FieldView.TemporaryDeck(new Blockwork(),parent.transform,length,span.HalfWidth);
            try
            {
                bool Supports(float x,float z,float y) =>
                    ConstructionChecks.Supports(deck.Mesh.vertices,deck.Mesh.triangles,new Vector2(-x,z),y);
                deck.Show(.5f);
                Require(Supports(-length*.4f,0,0) && !Supports(length*.4f,0,0),"deck did not advance from the bank");
                deck.Show(1);
                Require(Supports(length*.4f,0,0) && Supports(length*.4f,BridgeSpan.TrackOffset,BridgeSpan.TrackLift) &&
                    Supports(-length*.4f,-BridgeSpan.TrackOffset,BridgeSpan.TrackLift),"missing wheel or foot support");
            }
            finally
            {
                Object.DestroyImmediate(parent);
                Object.DestroyImmediate(deck.Mesh);
            }
        }
    }
}
