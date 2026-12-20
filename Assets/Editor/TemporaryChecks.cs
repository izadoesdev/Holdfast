using System;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Siltline.Editor
{
    internal static class TemporaryChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Temporary bridge: "+reason);
        }

        internal static void Run(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,supplies:300,teamCount:3));
            var gap=game.Bridges[1];
            var road=game.Bridges[2];
            var machine=game.StageCheck(1,Role.Mole,gap.A-gap.Axis*8);
            var excavator=game.Groups[machine.Id];
            var force=machine.Company;
            var at=gap.Center;
            void Until(Func<bool> ready,string reason)
            {
                for (int i=0;i<60*Production.TicksPerSecond && !ready();i++) game.Tick();
                Require(ready(),reason);
            }

            Require(!gap.Open && road.Open && game.BridgeOrder(game.Groups[0],at,true)!=null &&
                game.BridgeOrder(excavator,road.Center,true)!=null &&
                game.BridgeOrder(excavator,force.Yard,true)!=null,"invalid site or crew accepted");
            force.Supplies=Skirmish.BridgeCost-1;
            Require(game.BridgeOrder(excavator,at,true)!=null && machine.BridgeWork==null,"unfunded order");
            force.Supplies=300;
            uint before=game.LanFingerprint();
            Require(game.BridgeOrder(excavator,gap.A,false)==null && before==game.LanFingerprint(),
                "preview changed the battle");
            Require(game.BridgeOrder(excavator,at,true)==null && force.Supplies==300-Skirmish.BridgeCost &&
                game.BridgeOrder(game.Groups[3],at,true)!=null && game.TemporaryAt(gap,-1)==null &&
                game.BridgeOrder(game.ResidentDesk.Units[3],at,false)==null,"reservation or enemy information leak");
            Until(()=>machine.BridgeWork?.Built>=20,"excavator never began work");
            Require(!gap.Open && !game.Map.Routes.Free(at,Travel.Foot),"unfinished deck took traffic");
            var job=machine.BridgeWork;
            int initial=job.Built;
            game.PauseBridgeWork(job.Bank,game.Ticks+3);
            game.Tick();
            Require(job.Built==initial,"excavator worked through an impact");
            Until(()=>job.Built>initial,"excavator never resumed");
            float stock=force.Supplies;
            game.Stop(excavator);
            game.Tick();
            Require(machine.BridgeWork==null && !gap.Open && force.Supplies>stock &&
                force.Supplies<stock+Skirmish.BridgeCost,"stop failed to return just the unused supplies");

            game.DamageBridges(BlastCharge.Hellfire,road.Center.World(road.Height(road.Center)));
            var crew=game.StageCheck(-1,Role.Engineer,road.B+road.Axis*6);
            var engineers=game.ResidentDesk.Units[crew.Id];
            Require(road.Ruined && game.BridgeOrder(engineers,road.Center,true)==null && crew.BridgeWork.Reverse &&
                game.BridgeOrder(excavator,at,true)==null,"repair from the far bank or retry failed");
            Until(()=>crew.BridgeWork?.Built>=20,"engineers never began work");
            int laid=crew.BridgeWork.Built;
            foreach (var p in crew.People) p.Suppress(road.Center,.9f,game.Ticks);
            game.Tick();
            Require(crew.BridgeWork.Built==laid,"engineers worked through suppression");
            Until(()=>gap.Open && road.Open,"crossings did not open after recovery");
            Require(gap.Temporary && road.Temporary && crew.BridgeWork==null && machine.BridgeWork==null &&
                game.Map.Routes.Free(at,Travel.Wheel) && game.Map.Routes.Free(road.Center,Travel.Foot),
                "deck and traffic disagree");
            CheckMesh(gap);

            game.DamageBridges(BlastCharge.Hellfire,at.World(gap.Height(at)));
            var relief=game.StageCheck(2,Role.Mole,gap.B+gap.Axis*5);
            Require(gap.Ruined && game.BridgeOrder(game.Desk(2).Units[relief.Id],at,true)==null,
                "a third army could not rebuild the destroyed deck");
            relief.Leader.Wound(true,game.Ticks,Profile.Durability(Role.Mole));
            game.Tick();
            Require(relief.BridgeWork==null && !gap.Open,"a destroyed machine kept building");
        }

        static void CheckMesh(BridgeSpan span)
        {
            var parent=new GameObject("Temporary deck check");
            float length=Vector2.Distance(span.A,span.B);
            var deck=new FieldView.ConstructionKit().TemporaryDeck(parent.transform,length,span.HalfWidth);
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
