using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class InfantrySmokeChecks
    {
        internal static void Run(Vale vale)
        {
            VehicleScreens(vale.Size.Center);
            HoldForFriend(vale.Size.Center);
            SplitScreen(vale.Size.Center);
            var game=CheckTerrain.Flat().Duel(Faction.FreeTowns,Faction.Frontier);
            var map=game.Map;
            var (squad,backup)=game.Stage(1,Role.Line,vale.Size.Center);
            var casualty=Array.Find(squad.People,p=>p.Kit.Carried!=Special.Smoke);
            var at=casualty.Position;
            var (team,unit)=game.Stage(1,Role.Medic,at-Vector2.right*14);
            var medic=Array.Find(team.People,p=>p.Kit.Carried==Special.Smoke);
            casualty.Wound(true);
            medic.Assist(map,casualty,medic.Position);
            var left=at-Vector2.right*10;
            var right=at+Vector2.right*10;
            bool Clear(Vector2 from,Vector2 to) => map.ClearSight(from,1.59f,to,1.59f);
            Require(casualty.Helper==medic && Clear(left,right),"missing rescue or obstructed starting lane");
            uint before=game.LanFingerprint();
            Require(game.SmokeOrder(unit,at,false)==null &&
                game.SmokeOrder(unit,medic.Position+Vector2.right*25,true)!=null &&
                game.LanFingerprint()==before && game.SmokeThrows.Count==0,"preview or rejected throw changed play");
            Require(game.SmokeOrder(backup,at,false)==null && game.SmokeOrder(unit,at,true)==null &&
                game.SmokeOrder(unit,at,true)!=null && game.SmokeOrder(backup,at,true)!=null &&
                game.SmokeThrows.Count==1 && !medic.Kit.Spent,"duplicate order or premature spend");

            // A remote player's order must apply independently of the local camera.
            var other=game.StageCheck(-1,Role.Line,at+Vector2.up*260);
            var rifle=Array.Find(other.People,p=>p.Kit.Carried==Special.Smoke);
            var remote=game.ResidentDesk.Units[other.Id];
            Require(game.SmokeOrder(remote,rifle.Position,true)==null,"opposite seat could not throw");
            rifle.Wound(true);
            int release=game.SmokeThrows[0].round.Release;
            game.AdvanceTicks(release);
            Require(!rifle.Kit.Spent && game.SmokeThrows.Count==1 && medic.Kit.Spent &&
                casualty.Helper==medic && medic.Duty==Duty.Assisting,"interruption, spend or rescue assignment");
            var round=game.SmokeThrows[0].round;
            var hand=round.From+new Vector3(.32f,.39f,.12f);
            Require(FieldEffects.SmokePoint(round,release-1,hand)==hand &&
                FieldEffects.SmokePoint(round,release,hand)==hand &&
                FieldEffects.SmokePoint(round,release,null)==round.From &&
                FieldEffects.SmokePoint(round,release+4,hand)==FieldEffects.SmokePoint(round,release+4,null),
                "visible smoke throw missed the glove or drifted from its simulated flight");
            Require(!FieldEffects.GrenadePoint(round,release-1,out _) &&
                FieldEffects.GrenadePoint(round,(release+round.Lands)*.5f,out var apex) && apex.y>round.From.y,
                "canister missing its release or arc");
            while (game.Ticks<round.Lands-1) game.Tick();
            Require(map.Smoke.Count==0 && Clear(left,right),"smoke before deployment");
            game.Tick();
            Require(map.Smoke.Count==1 && map.Smoke[0].Side==1 &&
                (map.Smoke[0].Origin.Ground()-at).sqrMagnitude<1 && game.Grenades.Count==0,
                "smoke missed the rescue or became an explosive");
            game.AdvanceTicks(70);
            Require(game.SmokeThrows.Count==0 && !Clear(left,right) && !Clear(right,left) &&
                map.ClearView(left,1.59f,right,1.59f) && game.SmokeOrder(backup,at,false)!=null,
                "rescue lane still visible, physically blocked or open to duplicate throws");
            for (int i=70;i<SmokeCloud.Lifetime;i++) game.Tick();
            Require(map.Smoke.Count==0 && Clear(left,right) && Clear(right,left) &&
                game.SmokeOrder(unit,medic.Position,true)!=null && game.SmokeOrder(backup,at,false)==null,
                "lane stayed blind, smoke replenished or fresh throw still blocked");
        }

        static void SplitScreen(Vector2 centre)
        {
            var game=CheckTerrain.Flat().Duel();
            var tank=game.StageCheck(1,Role.Tank,centre);
            tank.Leader.TurretFacing=tank.Leader.PreviousTurret=Vector2.right;
            var block=centre+new Vector2(14,7);
            game.Map.Raise(block,block-Vector2.up*15);
            Require(game.SmokeOrder(game.Groups[tank.Id],centre+Vector2.right*22,true)==null,"screen by a house");
            int release=game.SmokeThrows[0].round.Release;
            while (game.Ticks<release) game.Tick();
            Require(game.SmokeThrows.Exists(t=>Vector2.Distance(t.round.Landing.Ground(),centre)<18) &&
                game.SmokeThrows.Exists(t=>Vector2.Distance(t.round.Landing.Ground(),centre)>21.9f),
                "a house across one wing did not stop just part of the salvo");
        }

        static void HoldForFriend(Vector2 centre)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,
                alderFaction:Faction.China));
            var tank=game.StageCheck(1,Role.Tank,centre).Leader;
            var flank=Person.Rotate(Vector2.right,55)*Skirmish.ThreatScreenRange;
            tank.TurretFacing=tank.PreviousTurret=Vector2.right;
            tank.Wound(false,game.Ticks+1);
            game.Tick();
            Require(game.SmokeThrows.Count==1,"no reflex salvo before the flank was occupied");
            var squad=game.StageCheck(1,Role.Line,centre+flank);
            int release=game.SmokeThrows[0].round.Release;
            Require((release-game.Ticks)*Skirmish.Step>=Laws.SimpleReaction+Grenade.WindUp*Skirmish.Step,"the smoke went up before anybody could have pressed the button");
            while (game.Ticks<release) game.Tick();
            Require(game.SmokeThrows.Count==0 && tank.Crew.NextSmoke==0 && tank.Crew.SmokeSpent==0,
                "a reflex salvo screened a friend on the outer arc");
            foreach (var p in squad.People) p.Position+=Vector2.up*30;
            tank.TurretFacing=tank.PreviousTurret=Vector2.right;
            tank.Wound(false,game.Ticks+1);
            game.Tick();
            Require(game.SmokeThrows.Count==1,"screen still held after the flank cleared");
            while (game.Ticks<game.SmokeThrows[0].round.Release) game.Tick();
            Require(game.SmokeThrows.Count==5 && game.SmokeThrows.FindAll(t=>t.round.SmokeTube<0).Count==3,
                "five-tube bank did not split the first launch three and two");
        }

        static void VehicleScreens(Vector2 centre)
        {
            var game=CheckTerrain.Flat().Duel();
            var team=game.StageCheck(-1,Role.Tank,centre);
            var unit=game.ResidentDesk.Units[team.Id];
            var hull=team.Leader;
            hull.TurretFacing=hull.PreviousTurret=Vector2.right;
            unit.People=new[]{new PersonReport(hull,game.Ticks)};
            var at=hull.Position+Vector2.right*14;
            var state=game.LanFingerprint();
            string Order(Vector2 point,bool apply) => game.FieldOrder(unit,FieldOp.Smoke,point,apply,unit.Issued);
            game.Viewer=-1;
            var points=new List<Vector2>();
            Require(Order(at,false)==null && game.SmokePreview(unit,at,points)==null && points.Count==6 &&
                Order(hull.Position-Vector2.right*10,true)!=null &&
                Order(hull.Position+Vector2.right*25,true)!=null && game.LanFingerprint()==state,
                "vehicle preview, rear or out-of-range order changed the match");
            Require(Mathf.Abs(Vector2.Angle(points[0]-centre,points[5]-centre)-110)<.01f,
                "short-range screen did not span the capped arc");
            var far=new List<Vector2>();
            Require(game.SmokePreview(unit,centre+Vector2.right*22,far)==null && far.Count==6,"long-range preview");
            for (int i=1;i<far.Count;i++)
                Require(Mathf.Abs(Vector2.Distance(far[i-1],far[i])-5.5f)<.001f,"preview left a gap in the smoke arc");
            game.Viewer=1;
            Require(Order(at,true)==null && Order(at,true)=="Smoke launchers recovering" && game.SmokeThrows.Count==1,
                "vehicle launch depended on viewer or spent a bank twice");
            var tubes=new HashSet<int>();
            void CheckExits()
            {
                int release=game.SmokeThrows[0].round.Release;
                while (game.Ticks<release) game.Tick();
                int left=0;
                foreach (var (_,round) in game.SmokeThrows)
                {
                    if (round.SmokeTube<0) ++left;
                    var bank=round.SmokeTube<0 ? team.Vehicle.Plates.SmokeL : team.Vehicle.Plates.SmokeR;
                    var offset=team.Vehicle.SmokeTubes[Math.Abs(round.SmokeTube)-1];
                    Require(round.Release==release && tubes.Add(round.SmokeTube) &&
                        FieldEffects.GrenadePoint(round,release,out var origin) &&
                        Mathf.Abs(origin.y-hull.PhysicalBed(game.Map).Height-bank.y-offset.y)<.001f &&
                        FieldEffects.GrenadePoint(round,release+.1f,out var next) &&
                        Vector3.Dot(round.LaunchDirection,(next-origin).normalized)>.999f,
                        "screen repeated a tube, missed its mouth or left on the wrong bearing");
                }
                Require(left==3 && game.SmokeThrows.Count==6,"both banks must fire together");
            }
            CheckExits();
            foreach (var (_,round) in game.SmokeThrows)
                Require(points.Exists(p=>(p-round.Landing.Ground()).sqrMagnitude<.01f),"unobstructed screen missed its preview");
            int last=game.SmokeThrows.Max(t=>t.round.Lands);
            var others=new List<string>();
            var known=new HashSet<(int,int)>(game.SmokeThrows.Select(t=>(t.round.ThrowerKey,t.round.SmokeTube)));
            void Step()
            {
                game.Tick();
                foreach (var (who,round) in game.SmokeThrows)
                    if (known.Add((round.ThrowerKey,round.SmokeTube)))
                        others.Add($"{who.Team.Stats.Name} of side {who.Team.Side}, {who.Team.Call}, {(who.Position-hull.Position).ToString("F1")} from the tank, thrown {round.Tick}, lands {round.Lands} at {(round.Landing.Ground()-hull.Position).ToString("F1")}");
            }
            while (game.Ticks<last+30) Step();
            Require(!game.Map.ClearSight(hull.Position,2.1f,at+Vector2.right*10,1.59f),"screen still open 1.5 seconds after the last round burst");
            while (game.Ticks<last+50) Step();
            Require(game.Map.Smoke.Count==6 && game.Map.Smoke.TrueForAll(c=>c.Side==team.Side && tubes.Contains(c.SmokeTube)),
                $"tick {game.Ticks}, tank's rounds land by {last}; others: {string.Join("; ",others)}. {game.Map.Smoke.Count} clouds from six rounds, starts {string.Join(" ",game.Map.Smoke.Select(c=>(c.Origin.Ground()-hull.Position).ToString("F1")))}, sides {string.Join(" ",game.Map.Smoke.Select(c=>c.Side))}, tubes {string.Join(" ",game.Map.Smoke.Select(c=>c.SmokeTube))}");
            float beside=game.Map.Smoke.Min(c=>(c.Origin.Ground()-at).magnitude);
            Require(beside<.1f,$"the nearest cloud began {beside:F2} m from where the gunner aimed; all: {string.Join(" ",game.Map.Smoke.Select(c=>(c.Origin.Ground()-hull.Position).ToString("F2")))}, previewed {string.Join(" ",points.Select(p=>(p-hull.Position).ToString("F2")))}");
            Require(hull.Crew.SmokeSpent==1,$"{hull.Crew.SmokeSpent} banks spent");
            Require(!game.Map.ClearSight(hull.Position,1.59f,at+Vector2.right*10,1.59f),"vehicle smoke did not obstruct sight");
            while (game.Ticks<hull.Crew.NextSmoke) game.Tick();
            hull.TurretFacing=hull.PreviousTurret=Vector2.up;
            hull.Wound(false,game.Ticks+1);
            game.Tick();
            Require(game.SmokeThrows.Count==1,"a surviving crew failed to respond to a hit");
            int ready=game.Ticks+Skirmish.ScreenDelay;
            CheckExits();
            while (game.Ticks<ready) game.Tick();
            Require(hull.Crew.SmokeSpent==2 && Order(at,true)!=null && hull.NeedsVehicleAmmo,
                "spent launchers still fired");
            var truck=game.StageCheck(-1,Role.Hauler,hull.Position+Vector2.left*9);
            truck.Reserve=6;
            game.Distribute(game.Rival);
            Require(hull.Crew.SmokeSpent==1 && truck.Reserve==0,"a truck failed to replenish one paid bank");
            hull.TurretFacing=Vector2.left;
            Require(Order(hull.Position-Vector2.right*18,true)==null,"a replenished bank could not launch");

            var escort=game.StageCheck(-1,Role.IFV,centre+Vector2.up*150).Leader;
            var launcher=game.StageCheck(1,Role.AntiArmor,escort.Position+Vector2.right*35).Leader;
            escort.TurretFacing=escort.PreviousTurret=escort.Facing=Vector2.right;
            launcher.Facing=Vector2.left;
            var shot=game.StageShot(launcher,escort);
            game.Tick();
            Require(shot.Weapon==Weapon.Launcher && game.SmokeThrows.Exists(t=>t.carrier==escort) &&
                escort.DamageTick<0,"a visible incoming rocket did not trigger a screen before impact");
        }
    }
}
