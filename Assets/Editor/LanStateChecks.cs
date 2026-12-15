using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class LanStateChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("LAN fingerprint: "+reason);
        }

        static BattleOrder Transfer(Skirmish from,Skirmish to,BattleOrder order)
        {
            using var data=new MemoryStream();
            using (var writer=new BinaryWriter(data,System.Text.Encoding.UTF8,true)) order.Write(writer,from);
            data.Position=0;
            using var reader=new BinaryReader(data);
            return BattleOrder.Read(reader,to);
        }

        static void DelayedRefund(Skirmish game)
        {
            game.Company.Personnel=Profile.Roster[(int)Role.Line].Personnel;
            var item=new BattleOrder(Request.Recruit,value:(int)Role.Line);
            Require(item.Apply(game).Ok,"could not queue a team");
            var queue=game.Company.Queue;
            var cancel=new BattleOrder(Request.Refund) {Ticket=queue[0].Ticket};
            var delayed=Transfer(game,game,cancel);
            Require(cancel.Apply(game).Ok && item.Apply(game).Ok,"could not replace an order");
            var replacement=queue[0];
            float stock=game.Company.Supplies;
            Require(!delayed.Apply(game).Ok && queue.Count==1 && queue[0]==replacement &&
                game.Company.Supplies==stock,"late refund took the replacement");
        }

        internal static string Run(Vale vale)
        {
            var rules=new MatchRules(BattleMode.TownControl);
            var a=new Skirmish(vale,rules,17);
            var b=new Skirmish(vale,rules,17);
            bool Synced() => a.LanFingerprint()==b.LanFingerprint();
            Require(Synced(),"different initial states");
            var enemy=b.Sections(-1)[0].Leader;
            enemy.Fatigue+=.00001f;
            Require(Synced(),"rounding noise counted as a change");
            enemy.Fatigue=a.Sections(-1)[0].Leader.Fatigue;
            --enemy.Ammo;
            Require(!Synced(),"missed a rival ammunition change");
            ++enemy.Ammo;
            Require(Synced(),"restoring ammunition did not restore agreement");

            var goal=a.Towns[0].Center;
            var squad=a.Groups[2];
            var move=new BattleOrder(Request.Move,squad){ Point=goal, Heading=Vector2.left };
            Require(move.Apply(a).Ok && !Synced(),"missed an order still on the radio");
            var copy=Transfer(a,b,move);
            Require(copy.Unit==b.Groups[squad.Id] && copy.Apply(b).Ok && Synced(),"wire order did not restore agreement");
            try
            {
                Transfer(a,b,new BattleOrder(Request.Move,squad){Point=new Vector2(float.NaN,1)});
                throw new InvalidOperationException("LAN accepted a non-finite destination");
            }
            catch (InvalidDataException) { }
            try
            {
                Transfer(a,b,new BattleOrder(Request.Recruit,value:Profile.Roster.Length));
                throw new InvalidOperationException("LAN accepted a vehicle order outside the roster");
            }
            catch (InvalidDataException) { }
            Require(a.PlanResearch(Tech.Tanks)==null && !Synced(),"missed a research plan");
            Require(b.PlanResearch(Tech.Tanks)==null && Synced(),"matching research did not restore agreement");

            var start=vale.home+new Vector2(9,-2);
            var dig=new BattleOrder(Request.Commission,value:(int)Works.Trench)
            {
                Point=start, Path=new(){start,start+Vector2.right*7}, Teams=new(){a.Groups[1]}
            };
            var wire=Transfer(a,b,dig);
            Require(dig.Apply(a).Ok && wire.Apply(b).Ok && Synced(),"construction order changed in transit");
            foreach (var game in new[]{a,b}) game.StageCheck(-1,Role.Line,goal+Vector2.right*8);
            // Only one peer draws routes, checks placement and samples visibility.
            var visible=new List<VisibleEnemy>();
            var selected=new List<Group> { squad };
            var preview=new List<Vector2>();
            for (int i=0;i<900;i++)
            {
                a.UpdateCourse(squad);
                a.VisibleEnemies(.25f,visible);
                a.FriendlyMotion(squad,0,.75f);
                if (i%7==0)
                {
                    a.PlanOccupation(selected,start,preview);
                    a.PreviewAccess(Works.Outpost,start+Vector2.up*14,0,preview,out _,out _);
                    a.DropPoint(a.Sites[0],out _);
                }
                a.Tick();
                b.Tick();
                if (i%20==19 && !Synced())
                    throw new InvalidOperationException($"LAN peers diverged at tick {a.Ticks}");
            }
            Require(a.Inbound.Deliveries>0 && a.Map.Cuts.Count>0,"scenario missed deliveries or construction");
            var tank=a.StageCheck(1,Role.Tank,vale.home+Vector2.right*50).Leader;
            b.StageCheck(1,Role.Tank,vale.home+Vector2.right*50);
            Require(Synced(),"different starting loads");
            --tank.BlastAmmo;
            Require(!Synced(),"missed a different mix with the same total");
            ++tank.BlastAmmo;
            Require(Synced(),"restoring the load did not restore agreement");
            uint expected=a.LanFingerprint();
            long before=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<32;i++) Require(a.LanFingerprint()==expected,"sampling changed the world");
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Require(allocated==0,$"allocated {allocated} bytes across 32 samples");
            DelayedRefund(new Skirmish(vale,new MatchRules(BattleMode.Conquest,supplies:300)));
            return $"{a.Ticks} ticks with independent views, {allocated} bytes allocated";
        }
    }
}
