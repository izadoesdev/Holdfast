using System;
using System.Collections.Generic;
using UnityEngine;

namespace Siltline.Editor
{
    static class CaptureChecks
    {
        static void Require(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Vehicle capture: "+reason);
        }

        internal static void Run(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:Faction.FreeTowns));
            var f=game.Company;
            var at=game.OpenField(Vector2.right,p=>(p-f.Yard).sqrMagnitude>300*300 &&
                (p-game.Rival.Yard).sqrMagnitude>300*300 && game.Map.Routes.Free(p,Travel.Wheel),district:true);
            int enemyCount=game.Rival.Count;
            var old=game.StageCheck(-1,Role.IFV,at);
            var hull=old.Leader;
            hull.Ammo=7;
            old.Reserve=23;
            hull.Wound(false,game.Ticks,Profile.Durability(old.Role)-1);
            game.Tick();
            Require(old.Wiped && !hull.Mobile && hull.HullPresent(game.Ticks),"critical hit left no standing hull");
            game.AbandonVehicle(hull);
            Require(game.Rival.Count==enemyCount,"crew loss retired the same vehicle twice");
            var marks=new List<(Vector2 at,Profile stats,int progress)>();
            game.CaptureMarks(marks);
            Require(marks.Count==0 && game.CaptureOrder(game.Groups[0],at,true)!=null,"hidden hull exposed");

            var squad=game.StageCheck(1,Role.Guard,at-Vector2.right*9);
            var unit=game.Groups[squad.Id];
            f.Personnel=old.Stats.Personnel;
            f.Supplies=Skirmish.CaptureCost(old.Stats);
            int count=f.Count,people=game.People.Count;
            for (int i=1;i<squad.People.Length;i++) squad.People[i].Health=Condition.Exhausted;
            Require(game.CaptureOrder(unit,at,true)!=null,"one fit soldier could take the vehicle");
            foreach (var p in squad.People) p.Health=Condition.Fit;
            f.Reserved=f.Slots-count;
            Require(game.CaptureOrder(unit,at,true)!=null,"stole a reserved slot");
            f.Reserved=0;
            uint before=game.LanFingerprint();
            Require(game.CaptureOrder(unit,at,false)==null && game.LanFingerprint()==before,"preview changed state");
            Require(game.CaptureOrder(unit,at,true)==null,"could not approach");
            game.Stop(unit);
            for (int i=0;i<Skirmish.CaptureTicks+60;i++) game.Tick();
            var record=game.ResidentDesk.Units[old.Id];
            Require(record.LostAt>=0 && !record.Ready && record.Wounded==0,"crewless report stayed active");
            Require(f.Count==count && f.Personnel==old.Stats.Personnel && f.Supplies==Skirmish.CaptureCost(old.Stats),
                "superseded approach charged or recruited");

            void Secure()
            {
                Require(game.CaptureOrder(unit,at,true)==null,"retry refused");
                for (int i=0;i<500;i++)
                {
                    game.Tick();
                    game.CaptureMarks(marks);
                    if (marks.Count==1 && marks[0].progress==Skirmish.CaptureTicks-1) return;
                }
                throw new InvalidOperationException("Squad never secured the hatch");
            }
            Secure();
            f.Personnel=0;
            float supplies=f.Supplies;
            game.Tick();
            Require(f.Supplies==supplies && f.Count==count && hull.HullPresent(game.Ticks),
                "lost the hull or paid for an unavailable crew");
            f.Personnel=old.Stats.Personnel;
            Secure();
            supplies=f.Supplies;
            int staff=f.Personnel;
            game.Viewer=-1;
            Require(game.FriendlyMotion(record,0,1).Recovered,"former crew retained eyes on the hull");
            game.Tick();
            var captured=game.Teams(1)[^1];
            var driver=captured.Leader;
            Require(f.Count==count+1 && f.Personnel==staff-old.Stats.Personnel &&
                f.Supplies==supplies-Skirmish.CaptureCost(old.Stats),"wrong charge at handover");
            Require(game.People.Count==people+1 && game.People[hull.Key]==hull && game.People[driver.Key]==driver &&
                game.Teams(-1)[old.Id]==old && captured.Side==1 && driver.Mobile && !hull.HullPresent(game.Ticks),
                "identity reused or old hull still obstructing");
            var report=game.Groups[captured.Id].Reports[0];
            Require(report.Ammo==7 && report.Reserve==23 && report.Injuries==hull.Injuries &&
                driver.Ammo==7 && captured.Reserve==23 && old.Reserve==0 && hull.Ammo==0 &&
                game.CaptureOrder(unit,at,true)!=null,"cargo, damage or ownership changed twice");

            var riders=game.StageCheck(1,Role.Line,driver.Position);
            riders.Riding=captured;
            foreach (var p in riders.People) p.TravelWith(driver.Position,driver.Facing);
            game.AbandonVehicle(driver);
            game.Tick();
            Require(riders.Riding==null && riders.Leader.Mobile && f.Count==count+1,"passengers lost on bailout");
            var wreck=game.StageCheck(1,Role.Tank,at+Vector2.up*10).Leader;
            wreck.Wound(false,game.Ticks,Profile.Durability(Role.Tank));
            game.AbandonVehicle(wreck);
            Require(wreck.Health==Condition.Dead && game.CaptureOrder(unit,wreck.Position,true)!=null,
                "lethal damage created a recoverable hull");
        }
    }
}
