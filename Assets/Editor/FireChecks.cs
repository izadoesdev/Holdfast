using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class FireChecks
    {
        // A number that the file leaves out would read as zero, and one that no code knows would do nothing.
        static void Numbers()
        {
            var said=Regex.Matches(Tuning.Built,"\"(\\w+)\"\\s*:").Select(m=>m.Groups[1].Value).ToHashSet();
            said.SymmetricExceptWith(typeof(Tuning).GetFields().Select(f=>f.Name));
            Require(said.Count==0,"Tuning.json and Tuning.cs differ over "+string.Join(", ",said));
        }

        internal static void Run(Vale vale)
        {
            Numbers();
            var game=vale.Duel();
            var map=game.Map;
            var house=game.Structures[0];
            const int second=Production.TicksPerSecond;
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
            Require(guard.Hold(map,house,1),"watch refused");
            Require(game.AdvanceUntil(400,()=>guard.AtPost) && guard.Post==post && house.Storey(post)>0,
                "lookout missed the upstairs window");
            uint cold=FireState();
            // Measure the chance through this opening, then restore the roof for the actual hit.
            var aim=house.Post(post);
            var impact=game.ShellLanding(aim,out _);
            house.StrikeWall(impact,BlastCharge.Mortar.Breach,game.Ticks);
            var reached=new System.Collections.Generic.List<(Person who,float share)>();
            game.Explode(BlastCharge.Mortar,impact,house,reached:reached);
            float chance=reached.Find(item=>item.who==guard).share;
            house.Integrity=1;
            Require(chance>0 && chance<1,"the lookout must be exposed and able to survive");
            // CheckLuck allows .02 either way. Right under the hole the safe interval is much narrower.
            CheckLuck.Next(guard,1);
            uint draw=guard.DrawState;
            while (Dice.Roll(ref draw)<chance) guard.DrawState=draw;
            game.Detonate(house.Post(post));
            Require(house.FractureCount==1 && house.Fracture(0).OnRoof && house.Fracture(0).Opened &&
                draw==guard.DrawState && guard.Injuries==0,"the guard did not survive the open roof by luck");
            Require(house.Fire!=null && FireState()!=cold && house.SafePost(post),"roof hit skipped ignition or the escape interval");
            game.AdvanceTicks(second);
            Require(!house.SafePost(post) && house.Available(post) && guard.Relief>=0 && !guard.AtPost,
                "heat did not force a move from an intact window");
            // Smoke fills the storey. He goes down to the one below, where it doesn't reach.
            Require(game.AdvanceUntil(12*second,()=>guard.AtPost && house.Storey(guard.Post)==0) && house.Holders[post]==null &&
                guard.Team.HoldFire && guard.Injuries==0,"lost the guard, the floor below or fire discipline");
            for (int i=0;i<house.Holders.Length;i++)
                Require(house.IsRoof(i) || house.SafePost(i)==(house.Level(i)==0),$"smoke at the wrong opening, {i}");
            var cloud=map.Smoke.Find(c=>c.Side==0);
            var center=cloud.Center(game.Ticks);
            var a=center-Vector3.right*6;
            var b=center+Vector3.right*6;
            game.Viewer=-1;
            Require(!game.VisibleSmoke(cloud) && !map.ClearSmoke(a,b) && !map.ClearSmoke(b,a) &&
                Vector3.Dot(center-cloud.Origin,Battlefield.Breeze)>0,"unseen smoke leaked, failed to drift or screened only one side");
            game.Viewer=1;
            float wear=house.Integrity;
            game.AdvanceTicks(2*second);
            Require(house.Fire?.Vents.Count>1 && house.Integrity<wear && house.PendingDamage==0,
                "fire failed to spread or kept the incoming-fire stall alive");

            var machine=game.StageCheck(1,Role.Mole,house.ToWorld(new Vector2(0,9)));
            Require(game.Refit(house,Works.Fortify,new[]{game.Groups[machine.Id]}).Error==null,"could not order containment");
            var work=game.WorksInProgress[0];
            Require(game.AdvanceUntil(18*second,()=>work.LastWorkTick>=0) && house.Fire!=null,
                "repair never reached the burning building");
            // The crew needs the time a fire on that floor takes, and repairs nothing before it is out.
            float most=Laws.Quenches(house.Fire.Floor(house)), least=Laws.Quenches(house.Fire.Megawatts(house,game.Ticks)/Laws.FloorHeat);
            int from=game.Ticks;
            bool early=false;
            Require(game.AdvanceUntil(Mathf.CeilToInt(2*most*second),()=>
                {
                    early|=house.Fire!=null && work.Done>0;
                    return house.Fire==null;
                }) && !early && game.Ticks-from>=.5f*least*second && house.Integrity<1 && house.SafePost(post),
                $"crew failed to contain fire before the repair, {(game.Ticks-from)/(float)second:F1} s of {least:F1} to {most:F1}");
            game.AdvanceTicks((15+game.WorkSeconds(work))*second);
            Require(house.Integrity==1 && house.Fortification==1 && map.ClearSmoke(a,b) && FireState()==cold,
                "repair left heat, smoke or structural damage");

            var mill=game.Structures[1];
            mill.Fortification=Structure.Fortified;
            game.Detonate(mill.ToWorld(Vector2.right));
            Require(mill.Fire==null && mill.PendingDamage>0,"reinforced mill caught fire from a mortar hit");
            mill.Fortification=0;
            game.Detonate(mill.ToWorld(Vector2.right));
            mill.Integrity=mill.PendingDamage+.003f;
            game.AdvanceUntil(5*second,()=>mill.PendingDamage==0);
            Require(mill.Fire!=null && !mill.Collapsed && mill.PendingDamage==0,"impact alone brought down the mill");
            game.AdvanceUntil(20*second,()=>mill.Rubble);
            Require(mill.Rubble && mill.Fire==null && FireState()==cold,"fire failed to collapse and release the weakened shell");
            // Its dust hides the place from both sides, further out than the smoke of the fire, and then lets go.
            var beside=mill.Center.World(mill.Foundation+1.6f)+Vector3.forward*6;
            bool Crossed() => map.ClearSmoke(beside-Vector3.right*30,beside+Vector3.right*30);
            map.AdvanceSmoke(mill.FellAt.Value+2*second);
            Require(!Crossed() && !map.ClearSmoke(beside,beside+Vector3.right*30) && !map.ClearSmoke(beside+Vector3.right*30,beside),
                "a man was in sight through the dust of a falling house");
            map.AdvanceSmoke(mill.FellAt.Value+8*second);
            Require(Crossed(),"the dust of a fall hid the ruin after it had settled");
            game.AdvanceTicks(SmokeCloud.Lifetime);
            Require(!map.Smoke.Exists(c=>c.Side==0),"rubble kept producing smoke");
            HeatAtCover(vale);
            PassFire();
            Alone(vale);
        }

        static void PassFire()
        {
            var game=CheckTerrain.Flat().Duel();
            game.StageEncounter(0);
            var map=game.Map;
            var house=map.Raise(map.Size.Center,map.Yard);
            int window=0;
            while (house.Level(window)!=0) ++window;
            var face=house.Facing(window);
            var middle=house.Port(window)+face*1.5f;
            var along=Vector2.Perpendicular(face)*14;
            var start=middle-along;
            var end=middle+along;
            Skirmish.Kindle(house,game.Ticks,StructureFire.Mouth(house,window));
            game.AdvanceTicks(20*Production.TicksPerSecond);
            Require(map.Routes.OpenSegment(start,end,Travel.Foot) && !map.TooHot(start) &&
                map.TooHot(middle) && !map.TooHot(end),"expected heat only along the walk");
            var walker=game.StageQuiet(1,Role.Sniper,start).Leader;
            walker.Put(start);
            Require(walker.Accept(map,end,walker.LastOrder+1) && game.Wait(()=>
            {
                Require(!map.TooHot(walker.Position),"walked under burning windows");
                return (walker.Position-end).sqrMagnitude<.25f;
            },20),"detour lost the original destination");
            house.Fire.Wet=1;
            game.Tick();
            Require(walker.Accept(map,start,walker.LastOrder+1) &&
                game.Wait(()=>(walker.Position-middle).sqrMagnitude<.25f,15),"avoided a cooled wall");
        }

        static void HeatAtCover(Vale vale)
        {
            var game=vale.Duel();
            var map=game.Map;
            var house=game.Structures[0];
            int window=0;
            while (house.Level(window)!=0) ++window;
            var mouth=house.Port(window);
            var spots=new System.Collections.Generic.List<(Vector2 at,bool sheltered)>();
            void Search() => map.CoverPlaces(mouth,1,null,6,spots);
            Search();
            var front=mouth+house.Facing(window);
            Require(spots.Exists(s=>(s.at-front).sqrMagnitude<1),"no cover outside the test window");
            var post=spots.Find(s=>(s.at-front).sqrMagnitude<1).at;
            var guard=game.StageQuiet(1,Role.Sniper,post).Leader;
            guard.Put(post);
            Skirmish.Kindle(house,game.Ticks,StructureFire.Mouth(house,window));
            Require(game.Wait(()=>map.TooHot(post),10),"window never heated the post");
            Require(!map.TooHot(post,true,-1),"the distant side found a fire it could not see");
            Search();
            Require(!spots.Exists(s=>s.at==post),"offered cover in radiant heat");
            game.AdvanceTicks(10*Production.TicksPerSecond);
            Require(guard.Mobile && map.TooHot(post) && !map.TooHot(guard.Position),
                $"guard stayed at a burning window, {post} to {guard.Position}, {guard.Duty}");
            game.AdvanceTicks(15*Production.TicksPerSecond);
            Require(guard.Mobile && !map.TooHot(guard.Position) && !guard.Walking && house.Fire!=null,
                $"guard did not settle clear of the fire, {guard.Position}, {guard.Duty}");
            house.Fire.Wet=1;
            game.Tick();
            Search();
            Require(!map.TooHot(post) && spots.Exists(s=>s.at==post),"cooling did not restore the post");
        }

        // Nobody puts it out: who has to leave, what it leaves standing and which house catches from it.
        static void Alone(Vale vale)
        {
            const int second=Production.TicksPerSecond;
            var game=vale.Duel();
            var house=game.Structures[0];
            var guard=game.StageCheck(1,Role.Sniper,house.Door).Leader;
            guard.Position=guard.Previous=house.Door;
            guard.Team.DirectFire(game.Ticks,hold:true);
            house.Holders[2]=guard;
            Require(guard.Hold(game.Map,house,1) && game.AdvanceUntil(400,()=>guard.AtPost) && house.Level(guard.Post)==1,"watch refused");
            int below=0;
            while (house.Level(below)!=0) below++;
            // Set alight from outside, as by the house next door. No blast that could hurt him.
            Skirmish.Kindle(house,game.Ticks,StructureFire.Mouth(house,below));
            var fire=house.Fire;
            Require(fire!=null && !fire.Smothers(house,guard,game.Ticks+7*second) && fire.Smothers(house,guard,game.Ticks+9*second),
                $"smoke kills whoever stays too soon or never, from {house.Level(fire?.Vents[0].post ?? 0)} to {guard.Lift:F1} m");
            Require(game.AdvanceUntil(18*second,()=>!guard.Inside) && guard.Mobile && guard.Injuries==0,
                $"fire below did not clear the house, or hurt a man who left in time: injuries {guard.Injuries}, on his way {guard.OnTheMove}");
            int lasts=fire.Lasts(house);
            Require(game.AdvanceUntil(4*lasts,()=>house.Fire==null) && !house.Collapsed && house.Integrity<.9f && fire.Left(house)<.01f,
                "a stone house did not burn out and stand");
            game.Detonate(house.Post(below));
            Require(house.PendingDamage>0 && house.Fire==null,"a house caught fire again with nothing left to burn");

            // Only what stands within reach of a whole wall in flames may catch, and somewhere it does.
            game=Vale.Load(District.Foundry).Duel();
            int caught=0;
            foreach (var hall in game.Structures)
            {
                if (hall.Walling is not ("timber" or "log") || hall.Fire!=null || hall.Burnt>0) continue;
                game.Detonate(hall.Post(0));
                game.AdvanceTicks(45*second);
                float wall=2*Mathf.Max(hall.Half.x,hall.Half.y)*hall.WallHeight, reach=Laws.LightsNext(wall,1);
                foreach (var next in game.Structures)
                {
                    if (next==hall || next.Fire==null || next.Fire.Vents[0].tick<game.Ticks-45*second) continue;
                    caught++;
                    Require((next.Center-hall.Center).magnitude<reach+hall.Half.magnitude+next.Half.magnitude,
                        $"{next.Model} caught from too far away");
                }
                if (caught>0) return;
            }
            Require(false,"no neighbour ever caught fire");
        }
    }
}
