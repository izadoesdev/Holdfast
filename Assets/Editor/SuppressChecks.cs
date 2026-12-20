using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class SuppressChecks
    {
        static void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException("Suppress area: "+message);
        }

        internal static void Run(Vale vale)
        {
            var flat=Vale.Load(vale.Id);
            flat.props=Array.Empty<Vale.Prop>();
            Array.Clear(flat.levels,0,flat.levels.Length);
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,teamCount:3));
            void Advance(int ticks) { for (int i=0;i<ticks;i++) game.Tick(); }
            var start=new Vector2(325.5f,420.5f);
            var mark=start+Vector2.right*42;
            var team=game.StageCheck(1,Role.Guard,start);
            var unit=game.Groups[team.Id];
            var gun=team.Leader;
            var mate=team.People[1];
            team.Reserve=0;
            foreach (var p in team.People)
            {
                p.Position=p.Previous=p.Goal=start+Vector2.up*(3*p.Slot);
                p.Ammo=0;
            }
            bool Order(Vector2 at,bool apply=true) => game.SuppressAreaOrder(unit,at,apply)==null;
            Check(!Order(mark),"empty squad accepted a fire order");
            gun.Ammo=60;
            var hash=game.LanFingerprint();
            Check(Order(mark,false) && !Order(start) && !Order(start+Vector2.right*170) &&
                !Order(new Vector2(float.NaN,0)) && team.SuppressArea==null && game.LanFingerprint()==hash,
                "preview or rejected order changed the match");
            Check(Order(mark),"clear empty ground refused");
            hash=game.LanFingerprint();
            Check(Order(mark+Vector2.up) && game.LanFingerprint()!=hash && Order(mark),
                "retarget did not change the network state");
            for (int i=0;i<25 && gun.Ammo==60;i++) game.Tick();
            Check(gun.Ammo==59 && gun.PersonalFeed.Loaded==59 && gun.Burst>0 && gun.Suppressing(game.Ticks) &&
                gun.Target==null && game.Shots[^1].Weapon==Weapon.Machinegun && game.Shots[^1].Strike==Strike.Ground,
                "first round missing from belt, burst or field");
            game.Viewer=2;
            var unseen=game.Shots[^1];
            Check(!unseen.Seen && unseen.Muzzle==default && unseen.Impact==default && unseen.Shooter<0,
                "unobserved ground shot exposed a position");
            game.Viewer=1;

            var safe=mate.Position;
            mate.Position=mate.Previous=mate.Goal=(start+mark)*.5f;
            Advance(5);
            Check(gun.Ammo==59 && !Order(mark,false),"fired across a friendly");
            mate.Position=mate.Previous=mate.Goal=mark;
            Advance(5);
            Check(gun.Ammo==59 && team.SuppressArea.HasValue,"unsafe impact or lost order");
            mate.Position=mate.Previous=mate.Goal=safe;
            var enemy=game.StageCheck(-1,Role.Line,mark);
            enemy.DirectFire(game.Ticks,hold:true);
            enemy.Leader.Position=enemy.Leader.Previous=enemy.Leader.Goal=mark;
            Advance(18);
            Check(gun.Ammo<58 && enemy.Leader.Strain>0 && gun.Target==null && team.ForcedTarget==null,
                "clear lane did not resume pressure independently of contacts");
            // A body in the lane can intercept a round before the mark. Clear the
            // whole squad and sample fresh rounds across the pause between bursts.
            foreach (var p in enemy.People)
                p.Position=p.Previous=p.Goal=mark+Vector2.up*(12+2*p.Slot);
            Vector3? first=null;
            bool swept=false;
            for (int i=0;i<40 && !swept;i++)
            {
                game.Tick();
                Check(gun.Target==null && team.SuppressArea?.at==mark,"point order followed a soldier");
                if (gun.LastSuppression!=game.Ticks) continue;
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side!=unit.Side || shot.Shooter!=unit.Id ||
                        shot.Weapon!=Weapon.Machinegun) continue;
                    Check(shot.Strike==Strike.Ground && (shot.Impact.Ground()-mark).sqrMagnitude<9,
                        $"round left the mark at {shot.Impact}, {shot.Strike} toward {mark}");
                    first??=shot.Impact;
                    swept|=first.Value!=shot.Impact;
                }
            }
            Check(swept,$"no sweep after clearing the lane, first impact {first}, belt {gun.Ammo}");
            int remaining=gun.Ammo;
            Check(game.DirectFire(new(){unit},null,true,out _)==null && team.SuppressArea==null,"hold fire failed");
            Advance(10);
            Check(gun.Ammo==remaining && Order(mark) && !team.HoldFire,"hold spent rounds or prevented a fresh order");
            Check(game.ToggleSuppression(new(){unit})==true && team.SuppressArea==null,"contact toggle left a point order");
            Check(Order(mark) && !team.SuppressionOrdered,"point order left contact suppression on");
            game.Stop(unit);
            Check(team.SuppressArea==null,"hold position waited for radio delivery to cancel fire");
            Check(Order(mark),"new fire order refused while a route was in transit");
            for (int i=0;i<100 && team.AwaitingOrder(unit);i++) game.Tick();
            Check(!team.AwaitingOrder(unit) && team.SuppressArea.HasValue,"older radio message cancelled a newer order");
            team.DirectFire(game.Ticks,hold:true);

            var rifles=game.StageCheck(2,Role.Line,start+Vector2.up*230);
            var group=game.Desk(2).Units[rifles.Id];
            var point=rifles.Position+Vector2.right*40;
            Check(game.SuppressAreaOrder(group,point,true)==null,"Free Towns infantry refused a valid order");
            Advance(35);
            Check(Array.Exists(rifles.People,p=>p.LastSuppression>=0),"no rifle bursts");
            var wall=point-Vector2.right*6;
            game.Map.Fence(Works.Sandbags,wall-Vector2.up*10,wall+Vector2.up*10);
            int stopped=game.Ticks;
            Advance(140);
            Check(rifles.SuppressArea==null && Array.TrueForAll(rifles.People,p=>p.LastSuppression<=stopped) &&
                game.SuppressAreaOrder(group,point,false)!=null,"fired through cover or order failed to expire");
        }
    }
}
