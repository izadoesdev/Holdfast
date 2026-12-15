using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class LanStateChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("LAN fingerprint: "+reason);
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
            Require(a.Move(squad,goal) && !Synced(),"missed an order still on the radio");
            Require(b.Move(b.Groups[squad.Id],goal) && Synced(),"matching order did not restore agreement");
            Require(a.PlanResearch(Tech.Tanks)==null && !Synced(),"missed a research plan");
            Require(b.PlanResearch(Tech.Tanks)==null && Synced(),"matching research did not restore agreement");

            var start=vale.home+new Vector2(9,-2);
            foreach (var game in new[]{a,b})
            {
                Require(game.Commission(Works.Trench,start,start+Vector2.right*7,game.Groups[1])==null,"dig order");
                game.StageCheck(-1,Role.Line,goal+Vector2.right*8);
            }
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
            uint expected=a.LanFingerprint();
            long before=GC.GetAllocatedBytesForCurrentThread();
            for (int i=0;i<32;i++) Require(a.LanFingerprint()==expected,"sampling changed the world");
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Require(allocated==0,$"allocated {allocated} bytes across 32 samples");
            return $"{a.Ticks} ticks with independent views, {allocated} bytes allocated";
        }
    }
}
