using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class InfantrySmokeChecks
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Infantry smoke: "+reason);
        }

        internal static void Run(Vale vale)
        {
            var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,
                alderFaction:Faction.FreeTowns,thornFaction:Faction.Frontier));
            var map=game.Map;
            var squad=game.StageCheck(1,Role.Line,vale.Size.Center);
            var backup=game.Groups[squad.Id];
            var casualty=Array.Find(squad.People,p=>p.Kit.Carried!=Special.Smoke);
            var at=casualty.Position;
            var team=game.StageCheck(1,Role.Medic,at-Vector2.right*14);
            var unit=game.Groups[team.Id];
            var medic=Array.Find(team.People,p=>p.Kit.Carried==Special.Smoke);
            casualty.Wound(true);
            medic.Assist(map,casualty,medic.Position);
            var left=at-Vector2.right*10;
            var right=at+Vector2.right*10;
            bool Clear(Vector2 from,Vector2 to) => map.ClearSight(from,1.59f,to,1.59f);
            Check(casualty.Helper==medic && Clear(left,right),"missing rescue or obstructed starting lane");
            uint before=game.LanFingerprint();
            Check(game.SmokeOrder(unit,at,false)==null &&
                game.SmokeOrder(unit,medic.Position+Vector2.right*25,true)!=null &&
                game.LanFingerprint()==before && game.SmokeThrows.Count==0,"preview or rejected throw changed play");
            Check(game.SmokeOrder(backup,at,false)==null && game.SmokeOrder(unit,at,true)==null &&
                game.SmokeOrder(unit,at,true)!=null && game.SmokeOrder(backup,at,true)!=null &&
                game.SmokeThrows.Count==1 && !medic.Kit.Spent,"duplicate order or premature spend");

            // A remote player's order must apply independently of the local camera.
            var other=game.StageCheck(-1,Role.Line,at+Vector2.up*260);
            var rifle=Array.Find(other.People,p=>p.Kit.Carried==Special.Smoke);
            var remote=game.ResidentDesk.Units[other.Id];
            Check(game.SmokeOrder(remote,rifle.Position,true)==null,"opposite seat could not throw");
            rifle.Wound(true);
            int release=game.SmokeThrows[0].round.Release;
            for (int i=0;i<release;i++) game.Tick();
            Check(!rifle.Kit.Spent && game.SmokeThrows.Count==1 && medic.Kit.Spent &&
                casualty.Helper==medic && medic.Duty==Duty.Assisting,"interruption, spend or rescue assignment");
            var round=game.SmokeThrows[0].round;
            var hand=round.From+new Vector3(.32f,.39f,.12f);
            Check(FieldEffects.SmokePoint(round,release-1,hand)==hand &&
                FieldEffects.SmokePoint(round,release,hand)==hand &&
                FieldEffects.SmokePoint(round,release,null)==round.From &&
                FieldEffects.SmokePoint(round,release+4,hand)==FieldEffects.SmokePoint(round,release+4,null),
                "visible smoke throw missed the glove or drifted from its simulated flight");
            Check(!FieldEffects.GrenadePoint(round,release-1,out _) &&
                FieldEffects.GrenadePoint(round,(release+Grenade.Flight)*.5f,out var apex) && apex.y>round.From.y,
                "canister missing its release or arc");
            for (int i=release;i<Grenade.Flight-1;i++) game.Tick();
            Check(map.Smoke.Count==0 && Clear(left,right),"smoke before deployment");
            game.Tick();
            Check(map.Smoke.Count==1 && map.Smoke[0].Side==1 &&
                (map.Smoke[0].Origin.Ground()-at).sqrMagnitude<.01f && game.Grenades.Count==0,
                "smoke missed the rescue or became an explosive");
            for (int i=0;i<70;i++) game.Tick();
            Check(game.SmokeThrows.Count==0 && !Clear(left,right) && !Clear(right,left) &&
                map.ClearView(left,1.59f,right,1.59f) && game.SmokeOrder(backup,at,false)!=null,
                "rescue lane still visible, physically blocked or open to duplicate throws");
            for (int i=70;i<SmokeCloud.Lifetime;i++) game.Tick();
            Check(map.Smoke.Count==0 && Clear(left,right) && Clear(right,left) &&
                game.SmokeOrder(unit,medic.Position,true)!=null && game.SmokeOrder(backup,at,false)==null,
                "lane stayed blind, smoke replenished or fresh throw still blocked");
        }
    }
}
