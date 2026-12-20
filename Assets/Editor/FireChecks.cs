using System;
using UnityEngine;

namespace Siltline.Editor
{
    internal static class FireChecks
    {
        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException("Structural fire: "+reason);
        }

        internal static void Run(Vale vale)
        {
            var game=new Skirmish(vale,new MatchRules(BattleMode.Conquest,versus:true));
            var map=game.Map;
            var house=game.Structures[0];
            const int second=Production.TicksPerSecond;
            void Advance(int ticks) { for (int i=0;i<ticks;i++) game.Tick(); }
            uint FireState()
            {
                var hash=Skirmish.LanHash.Start;
                game.HashFire(ref hash);
                return hash.Value;
            }

            // Reserve an upstairs lookout and take the real stairs before the roof hit.
            var guard=game.StageCheck(1,Role.Sniper,house.Door).Leader;
            guard.Position=guard.Previous=house.Door;
            guard.Team.DirectFire(game.Ticks,hold:true);
            const int post=2;
            house.Holders[post]=guard;
            Check(guard.Hold(map,house,1),"watch refused");
            for (int i=0;i<400 && !guard.AtPost;i++) game.Tick();
            Check(guard.AtPost && guard.Post==post && house.Storey(post)>0,"lookout missed the upstairs window");
            uint cold=FireState();
            game.Detonate(house.Post(post));
            Check(house.Fire!=null && FireState()!=cold && house.SafePost(post),"roof hit skipped ignition or the escape interval");
            Advance(second);
            Check(!house.SafePost(post) && house.Available(post) && guard.Relief>=0 && !guard.AtPost,
                "heat did not force a move from an intact window");
            Advance(5*second);
            Check(guard.AtPost && guard.Post!=post && house.Holders[post]==null && guard.Team.HoldFire &&
                guard.Injuries==0 && house.Storey(guard.Post)==house.Storey(post),"lost the guard, the floor or fire discipline");
            var cloud=map.Smoke.Find(c=>c.Side==0);
            var center=cloud.Center(game.Ticks);
            var a=center-Vector3.right*6;
            var b=center+Vector3.right*6;
            game.Viewer=-1;
            Check(!game.VisibleSmoke(cloud) && !map.ClearSmoke(a,b) && !map.ClearSmoke(b,a) &&
                Vector3.Dot(center-cloud.Origin,Battlefield.Breeze)>0,"unseen smoke leaked, failed to drift or screened only one side");
            game.Viewer=1;
            float wear=house.Integrity;
            Advance(3*second);
            Check(house.Fire?.Vents.Count>1 && house.Integrity<wear && house.PendingDamage==0,
                "fire failed to spread or kept the incoming-fire stall alive");

            var machine=game.StageCheck(1,Role.Mole,house.ToWorld(new Vector2(0,9)));
            Check(game.Fortify(house,game.Groups[machine.Id])==null,"could not order containment");
            var work=game.WorksInProgress[0];
            for (int i=0;i<18*second && work.Done==0;i++) game.Tick();
            Check(work.Done>0 && house.Fire!=null,"repair never reached the burning building");
            Advance(3*second);
            Check(house.Fire==null && house.Integrity<1 && house.SafePost(post),"crew failed to contain fire before full repair");
            Advance(15*second);
            Check(house.Integrity==1 && house.Fortification==1 && map.ClearSmoke(a,b) && FireState()==cold,
                "repair left heat, smoke or structural damage");

            var mill=game.Structures[1];
            mill.Fortification=Structure.Fortified;
            game.Detonate(mill.ToWorld(Vector2.right));
            Check(mill.Fire==null && mill.PendingDamage>0,"reinforced mill caught fire from a mortar hit");
            mill.Fortification=0;
            game.Detonate(mill.ToWorld(Vector2.right));
            mill.Integrity=mill.PendingDamage+.003f;
            Advance(2*second);
            Check(mill.Fire!=null && !mill.Collapsed && mill.PendingDamage==0,"impact alone brought down the mill");
            Advance(6*second);
            Check(mill.Rubble && mill.Fire==null && FireState()==cold,"fire failed to collapse and release the weakened shell");
            Advance(SmokeCloud.Lifetime);
            Check(!map.Smoke.Exists(c=>c.Side==0),"rubble kept producing smoke");
        }
    }
}
