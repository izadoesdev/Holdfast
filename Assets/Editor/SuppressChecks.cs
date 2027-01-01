using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class SuppressChecks
    {
        internal static void Run(Vale vale)
        {
            var flat=CheckTerrain.Flat(vale.Id);
            var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,teamCount:3));
            var start=new Vector2(325.5f,420.5f);
            var mark=start+Vector2.right*42;
            var (team,unit)=game.Stage(1,Role.Guard,start);
            var gun=team.Leader;
            var mate=team.People[1];
            team.Reserve=0;
            foreach (var p in team.People)
            {
                p.Put(start+Vector2.up*(3*p.Slot));
                p.Ammo=0;
            }
            bool Order(Vector2 at,bool apply=true) => game.SuppressAreaOrder(unit,at,apply)==null;
            Require(!Order(mark),"empty squad accepted a fire order");
            // The last third stays for the enemies he sees.
            int kept=AreaFire.Reserve(gun.LoadLimit), load=kept+60;
            gun.Ammo=kept;
            Require(!Order(mark),"the last third of the ammunition went into a fire order");
            gun.Ammo=load;
            var hash=game.LanFingerprint();
            Require(Order(mark,false) && !Order(start) && !Order(start+Vector2.right*170) &&
                !Order(new Vector2(float.NaN,0)) && team.SuppressArea==null && game.LanFingerprint()==hash,
                "preview or rejected order changed the match");
            Require(Order(mark),"clear empty ground refused");
            hash=game.LanFingerprint();
            Require(Order(mark+Vector2.up) && game.LanFingerprint()!=hash && Order(mark),
                "retarget did not change the network state");
            // He goes down behind the gun first and shoulders it there.
            Require(game.AdvanceUntil(25+gun.ProneAimTicks,()=>gun.Ammo!=load) && gun.Ammo==load-1 &&
                gun.PersonalFeed.Loaded==gun.PersonalWeapon.Feed(load).capacity-1 &&
                gun.Burst>0 && gun.Suppressing(game.Ticks) && gun.Target==null && game.Shots[^1].Weapon==Weapon.Machinegun &&
                game.Shots[^1].Strike==Strike.Ground,$"first round missing from belt, burst or field: {gun.Ammo} of {load} left, {gun.PersonalFeed.Loaded} on the belt, burst {gun.Burst}");
            game.Viewer=2;
            var unseen=game.Shots[^1];
            Require(!unseen.Seen && unseen.Muzzle==default && unseen.Impact==default && unseen.Shooter<0,
                "unobserved ground shot exposed a position");
            game.Viewer=1;

            var safe=mate.Position;
            mate.Put((start+mark)*.5f);
            game.AdvanceTicks(5);
            Require(gun.Ammo==load-1 && !Order(mark,false),"fired across a friendly");
            mate.Put(mark);
            game.AdvanceTicks(5);
            Require(gun.Ammo==load-1 && team.SuppressArea.HasValue,"unsafe impact or lost order");
            mate.Put(safe);
            var enemy=game.StageQuiet(-1,Role.Line,mark);
            enemy.Leader.Put(mark);
            game.AdvanceTicks(18);
            Require(gun.Ammo<load-2 && enemy.Leader.Strain>0 && gun.Target==null && team.ForcedTarget==null,
                "clear lane did not resume pressure independently of contacts");
            // A body in the lane can intercept a round before the mark. Clear the
            // whole squad and sample fresh rounds across the pause between bursts.
            foreach (var p in enemy.People)
                p.Put(mark+Vector2.up*(12+2*p.Slot));
            Vector3? first=null;
            bool swept=false;
            // A scheduled burst pause can outlast the obstruction. Account for it
            // exactly and require fire to resume on the first clear tick.
            int due=gun.NextRound, fired=gun.PersonalFeed.Fired;
            if (gun.Burst==0)
            {
                var clock=FireClock.For(FireClass.Medium,FireMode.Suppress);
                int elapsed=(fired-1)*60000/gun.PersonalWeapon.Rpm/FireClock.TickMs;
                Require(due==gun.LastSuppression+clock.Period(fired)-elapsed,"unexplained delay after the lane cleared");
            }
            int resume=Math.Max(game.Ticks+1,due);
            while (game.Ticks<resume+40 && !swept)
            {
                game.Tick();
                Require(gun.Target==null && team.SuppressArea?.at==mark,"point order followed a soldier");
                if (game.Ticks==resume) Require(gun.LastSuppression==resume,"missed the first clear shot");
                if (gun.LastSuppression!=game.Ticks) continue;
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Side!=unit.Side || shot.Shooter!=unit.Id ||
                        shot.Weapon!=Weapon.Machinegun) continue;
                    Require(shot.Strike==Strike.Ground && (shot.Impact.Ground()-mark).sqrMagnitude<9,
                        $"round left the mark at {shot.Impact}, {shot.Strike} toward {mark}");
                    first??=shot.Impact;
                    swept|=first.Value!=shot.Impact;
                }
            }
            Require(swept,$"no sweep after clearing the lane, first impact {first}, belt {gun.Ammo}");
            int remaining=gun.Ammo;
            Require(game.DirectFire(new(){unit},null,true,out _,out _)==null && team.SuppressArea==null,"hold fire failed");
            game.AdvanceTicks(10);
            Require(gun.Ammo==remaining && Order(mark) && !team.HoldFire,"hold spent rounds or prevented a fresh order");
            Require(game.ToggleSuppression(new(){unit})==true && team.SuppressArea==null,"contact toggle left a point order");
            Require(Order(mark) && !team.SuppressionOrdered,"point order left contact suppression on");
            game.Stop(unit);
            Require(team.AwaitingOrder(unit) && team.SuppressArea.HasValue,"stopped firing before the word had arrived");
            Require(game.AdvanceUntil(100,()=>!team.AwaitingOrder(unit)) && team.SuppressArea==null,
                "kept firing after the word to hold had arrived");
            Require(Order(mark),"fire order refused after holding");
            game.Stop(unit);
            Require(Order(mark),"new fire order refused while a route was in transit");
            Require(game.AdvanceUntil(100,()=>!team.AwaitingOrder(unit)) && team.SuppressArea.HasValue,
                "older radio message cancelled a newer order");
            team.DirectFire(game.Ticks,hold:true);

            var (rifles,group)=game.Stage(2,Role.Line,start+Vector2.up*230);
            var point=rifles.Position+Vector2.right*40;
            Require(game.SuppressAreaOrder(group,point,true)==null,"Free Towns infantry refused a valid order");
            game.AdvanceTicks(35+rifles.Leader.ProneAimTicks);
            Require(Array.Exists(rifles.People,p=>p.LastSuppression>=0),"no rifle bursts");
            var wall=point-Vector2.right*6;
            game.Map.Fence(Works.Sandbags,wall-Vector2.up*10,wall+Vector2.up*10);
            var near=wall-Vector2.right*.3f;
            var behind=wall+Vector2.right*.8f;
            Require(!game.Map.ClearWalls(near.World(.7f),behind.World(.7f)) &&
                game.Map.PressureReaches(near.World(.7f),behind.World(.7f)),
                "low cover must stop the round but leave its crew under pressure");
            var house=game.Map.Raise(point+Vector2.right*32,point+Vector2.right*32-Vector2.up*15);
            Require(!game.Map.PressureReaches(house.ToWorld(new Vector2(1,-5)).World(.35f),
                house.ToWorld(new Vector2(1,5)).World(.35f)),"pressure went through a solid house");
            int stopped=game.Ticks;
            game.AdvanceTicks(140);
            Require(rifles.SuppressArea==null && Array.TrueForAll(rifles.People,p=>p.LastSuppression<=stopped) &&
                game.SuppressAreaOrder(group,point,false)!=null,"fired through cover or order failed to expire");
            Require(game.SuppressAreaOrder(group,behind,true)==null,"refused a burst over the lip of the bags");
            game.AdvanceTicks(Mathf.Max(0,rifles.Leader.Change.End-game.Ticks)+55);
            Require(Array.Exists(rifles.People,p=>p.LastSuppression>stopped) && rifles.SuppressArea?.at==behind,
                "the accepted order never fired over the bags or moved the mark");
            Postures(flat);
            Halting(flat);
            GettingRound(flat);
            Overhead(flat);
            SteppingOut(flat);
            CoverOutOfReach(flat);
            StandingGuard(flat);
            GuardObeys(flat);
            foreach (Ahead ahead in Enum.GetValues(typeof(Ahead))) Lying(vale,ahead);
            Standing(flat);
            Lift(flat);
            Rising(flat);
            foreach (bool missed in new[]{ false,true })
            {
                Daring(flat,false,missed);
                Daring(flat,true,missed);
            }
            Announcing(flat);
            FromWindows(flat);
            Storming(flat);
            HouseArrow();
            QuietApproach();
            ScreenedDoor(flat);
            CoveredDoor(flat);
            ThrowingIn(flat);
            Previewing(flat);
            ReportedLines(flat);
            HullReports();
            foreach (var district in new[]{ District.Foundry,District.RedSalt }) SightPreview(district);
            foreach (int side in new[]{ 1,-1 })
            {
                Attacking(flat,side);
                FormsUp(flat,side);
            }
            // One throw can skip off the rim, or nobody gets to throw in time, so what counts is in how many attacks the grenades get there.
            // Before the bags closed the rim and men stood up to it that was 1964 of 2400, on 400 seeds of 02d2551d7 and of e8d746c576.
            // Two standard errors of as many attacks as run here below that share is a step back.
            const float share=1964f/2400;
            const int seeds=12;
            int attacks=3*seeds, reached=0;
            for (int seed=0;seed<seeds;seed++)
                foreach (var (side,along) in new[]{ (1,false),(-1,false),(1,true) })
                    if (Trench(flat,side,along:along,seed:seed)) ++reached;
            float least=attacks*share-2*Mathf.Sqrt(attacks*share*(1-share));
            Require(reached>=least,$"in {reached} of {attacks} attacks on a trench the grenades reached everybody reported in there, {least:F1} at least");
            Trench(flat,1,abandoned:true);
            Trench(flat,1,late:true);
            Searching(flat);
            Following(flat);
            Vacated(flat);
            foreach (bool dug in new[]{ false,true })
            {
                Interrupted(flat,dug);
                Wounded(flat,dug);
            }
            Backdrop(flat);
            FromAfar(flat,Role.Tank,195);
            FromAfar(flat,Role.IFV,135);
            FromAfar(flat,Role.Tank,181.5f);
            Relayed(flat,dug:false);
            Relayed(flat,dug:true);
            Relayed(flat,dug:true,stopped:true);
            Bearings(flat);
            WeaponSwitches();
            Raking(flat);
            Emptied(flat);
        }

        // An enemy reported out in the open, far off, is in nobody's house. A crew keeps no house under fire for him
        // and does not leave the wall it is laid on for an empty one.
        static void Emptied(Vale flat)
        {
            foreach (bool inside in new[]{ false,true })
            foreach (bool laidOnSpot in new[]{ false,true })
            {
                var game=flat.Duel();
                var center=new Vector2(325.5f,420.5f);
                var house=game.Map.Raise(center,center-Vector2.up*12);
                var start=center-Vector2.up*45;
                var (crew,_)=game.Stage(1,Role.Tank,start);
                var hull=crew.Leader;
                game.AdvanceTicks(2);
                // Out in the open 280 metres away, or inside the house itself, where he has no window.
                var enemy=game.StageQuiet(-1,Role.Line,center+new Vector2(200,200)).Leader;
                if (inside) enemy.Put(center);
                game.Desk(1).Receive(new Sighting(enemy,game.Ticks,"Check"),game.Ticks);
                var spot=start+new Vector2(14,25);
                var mark=laidOnSpot ? new AreaFire { at=spot,since=game.Ticks,hard=game.Ticks,open=game.Ticks,steady=true } :
                    new AreaFire { at=house.Center,target=house,since=game.Ticks,hard=game.Ticks,open=game.Ticks,steady=true };
                // Still being shot at from that side, it chooses again. Left alone, it only keeps what it has.
                hull.Reaction=new CrewReaction { Doing=Reaction.ReturningFire, Order=crew.LastOrder, Since=game.Ticks,
                    From=laidOnSpot ? Vector2.up : default, Until=laidOnSpot ? game.Ticks+100 : 0, Fire=mark };
                game.AdvanceTicks(12);
                var fire=hull.Reaction.Fire;
                string now=fire is not { } kept ? "nothing" : kept.house!=null ? "the house" : $"the ground at {kept.at}";
                if (laidOnSpot)
                    Require(inside ? fire?.house==house : fire is { house: null },
                        $"laid on a wall, with a man reported {(inside ? "in the house" : "far off in the open")}, the crew went on to {now}");
                else
                    Require(inside ? fire?.house==house : fire==null,
                        $"with nobody shooting and a man reported {(inside ? "in the house" : "far off in the open")}, the crew stayed on {now}");
            }
        }

        static void WeaponSwitches()
        {
            var game=CheckTerrain.Flat().Duel();
            var at=game.Map.Size.Center;
            var (tank,group)=game.Stage(1,Role.Tank,at);
            foreach (var gun in tank.Vehicle.Secondary)
                if (gun.Weapon==Weapon.MountedGun)
                    Require(BattleOrder.ToggleWeapon(group,gun.Id).Apply(game).Ok,"cannot hold a machine gun");
            Require(Skirmish.RakeRange(tank.Leader)==0 &&
                game.SuppressAreaOrder(group,at+Vector2.right*30,true)==null,"held guns lost the mark or counted as ready");
            game.AdvanceTicks(60);
            Require(tank.Leader.LastSuppression<0 && BattleOrder.ToggleWeapon(group,VehicleMount.Coax).Apply(game).Ok &&
                game.Wait(()=>tank.Leader.LastSuppression>=0,10),"releasing just the coax did not start area fire");

            var (gunner,unit)=game.Stage(1,Role.Badger,at-Vector2.up*50);
            var toggle=BattleOrder.ToggleWeapon(unit,VehicleMount.Main);
            Require(toggle.Apply(game).Ok && game.FireMission(unit,gunner.Position+Vector2.right*300)==null &&
                game.Wait(()=>unit.OnMission && unit.Feedback==gunner.MissionPause,15) && !gunner.CanFireMortar,
                "held battery lost the mission or reported the wrong block");
            string paused=unit.Feedback;
            Require(toggle.Apply(game).Ok && gunner.CanFireMortar && game.Wait(()=>unit.Feedback!=paused,15),
                "releasing the gun kept the old pause");
        }

        // Every army's hulls hold a house down with their machine guns, through smoke. A tank keeps its cannon loaded.
        static void Raking(Vale flat)
        {
            foreach (var army in new[]{ Faction.Union, Faction.Frontier, Faction.China, Faction.FreeTowns })
            foreach (var wanted in new[]{ Role.Tank, Role.IFV, Role.AFV })
            {
                var game=flat.Duel(army);
                var role=wanted==Role.AFV ? game.Of(1).LightTransport : wanted;
                var center=new Vector2(325.5f,420.5f);
                var house=game.Map.Raise(center,center-Vector2.up*12);
                var guards=Man(game,-1,house,quiet:true);
                var start=center-Vector2.up*45;
                var (crew,unit)=game.Stage(1,role,start);
                var hull=crew.Leader;
                string name=$"{army} {role}";
                game.Map.AddSmoke((center-Vector2.up*22).World(1),game.Ticks,1);
                game.AdvanceTicks(40);
                int cannon=hull.Ammo, belts=0, down=0, open=0, struck=0;
                int Belts()
                {
                    int sum=crew.Stats.MountedGun ? hull.Ammo : 0;
                    for (int i=0;hull.Stations!=null && i<hull.Stations.Length;i++)
                        if (crew.Vehicle.Secondary[i].Weapon==Weapon.MountedGun) sum+=hull.Stations[i].Ammo;
                    return sum;
                }
                belts=Belts();
                bool twin=role==Role.IFV && army==Faction.FreeTowns;
                if (twin)
                    foreach (var p in guards.People) game.Desk(1).Receive(new Sighting(p,game.Ticks,"Check"),game.Ticks);
                Require(game.SuppressAreaOrder(unit,center,true) is not string refusal,$"{name}: {game.SuppressAreaOrder(unit,center,false)}");
                // Until the smoke thins out nobody can aim at anyone.
                int first=-1, rounds=0;
                for (int i=0;i<130;i++)
                {
                    // Whoever is hit still shows whether his window is held down.
                    foreach (var p in guards.People) p.Health=Condition.Fit;
                    game.Tick();
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=1) continue;
                        if (shot.WallId==house.Id || house.Contains(shot.Impact.Ground(),2)) ++struck;
                        if (!twin || shot.Weapon!=Weapon.Autocannon || rounds>=crew.Vehicle.Gun.Burst) continue;
                        if (first<0) first=shot.Tick;
                        Require((shot.Tick-first)*FireClock.TickMs+shot.OffsetMs==rounds*60000/crew.Vehicle.Gun.Rpm,
                            $"{name} area fire delayed round {rounds+1}");
                        ++rounds;
                    }
                    if (i<50) continue;
                    foreach (var p in guards.People)
                        if (p.AtPost && p.Mobile && house.Faces(p.Post,start,true)) { ++open; if (p.Pinned || p.Ducked) ++down; }
                }
                float off=Vector2.Angle(hull.TurretFacing,center-hull.Position);
                if (twin) Require(rounds==crew.Vehicle.Gun.Burst,$"{name} area burst stopped after {rounds} rounds");
                Require(belts-Belts()>20 && struck>18 && down>.4f*open && off<12 && (crew.Stats.MountedGun || role==Role.IFV || hull.Ammo==cannon),
                    $"{name}: {belts-Belts()} rounds, {struck} on the house, windows down {down} of {open}, turret {off:F0} degrees off, cannon {cannon}->{hull.Ammo}");
                // Aimed fire at whoever shows himself goes on beside it and does not count.
                int aimed=0;
                for (int i=0;i<4000 && crew.SuppressArea.HasValue;i++)
                {
                    int had=hull.Target!=null || hull.Stations!=null && Array.Exists(hull.Stations,s=>s.Target!=null) ? Belts() : 0;
                    game.Tick();
                    aimed+=Mathf.Max(0,had-Belts());
                }
                Require(!crew.SuppressArea.HasValue && (Belts()+aimed)*4>=belts,$"{name}: {Belts()} of {belts} rounds left at the end, {aimed} of them aimed");

                // Open ground can be held too, but not while our own people are on it. A second crew does that with full belts.
                crew.DirectFire(game.Ticks,hold:true);
                crew=game.StageCheck(1,role,start+new Vector2(10,-14));
                hull=crew.Leader;
                unit=game.Groups[crew.Id];
                var field=start+Vector2.right*40;
                var mates=game.StageCheck(1,Role.Line,field);
                Require(game.SuppressAreaOrder(unit,field,false)!=null,$"{name} would fire at its own squad");
                foreach (var p in mates.People) p.Put(start-Vector2.up*200);
                game.Tick();
                Require(game.SuppressAreaOrder(unit,field,true)==null,$"{name} refused open ground");
                int near=0, wide=0;
                // Eight seconds from when the gun has come round. The slowest turret takes two for that.
                for (int i=0,laid=0;laid<160 && i<400;i++)
                {
                    game.Tick();
                    if (laid>0 || Vector2.Angle(hull.TurretFacing,field-hull.Position)<5) ++laid;
                    foreach (var shot in game.Shots)
                        if (shot.Tick==game.Ticks && shot.Side==1)
                            if ((shot.Impact.Ground()-field).sqrMagnitude<36) ++near; else ++wide;
                }
                Require(near>10 && near>4*wide,$"{name}: {near} rounds on the ground it was given, {wide} elsewhere");
            }
        }

        // Covering fire stops where another squad closes in, the order stays, and it may shift clear of them.
        static void Lift(Vale flat)
        {
            var game=flat.Duel();
            var mark=game.Map.Size.Center;
            var (cover,unit)=game.Stage(1,Role.Line,mark-Vector2.right*80);
            var assault=game.StageCheck(1,Role.Line,mark+Vector2.up*45);
            var lead=assault.Leader;
            void Place(float x,float y) => lead.Put(mark+new Vector2(x,y));
            Place(-21,6);
            Require(game.SuppressAreaOrder(unit,mark,true)==null,"failed to cover the approach");
            game.AdvanceTicks(60);
            int lift=game.Ticks;
            Require(Array.Exists(cover.People,p=>p.LastSuppression>0),"cover never opened fire");
            Place(-16,6);
            Require(game.SuppressAreaOrder(unit,mark,false)!=null,"accepted fire on the assault");
            game.AdvanceTicks(60);
            Place(0,2);
            game.AdvanceTicks(160);
            Require(cover.SuppressArea.HasValue && Array.TrueForAll(cover.People,p=>p.LastSuppression<=lift),
                "resumed fire while the assault was on the mark");
            var flank=mark-Vector2.up*17;
            Require(game.SuppressAreaOrder(unit,flank,true)==null,"refused to shift clear of the assault");
            game.AdvanceTicks(80);
            Require(Array.Exists(cover.People,p=>p.LastSuppression>lift),"fire failed to resume on the flank");
        }

        // A fright keeps people down in a trench only as long as their nerve needs, even with rounds passing and somebody walking up.
        static void Rising(Vale flat)
        {
            var game=flat.Duel();
            var at=game.Map.Size.Center;
            game.Map.Excavate(at-Vector2.up*8,at+Vector2.up*8,1);
            var held=game.StageCheck(1,Role.Line,at);
            foreach (var p in held.People) p.Put(at+Vector2.up*(1.5f*p.Slot-3.7f));
            held.DirectFire(game.Ticks,hold:true);
            game.AdvanceTicks(100);
            Require(Array.TrueForAll(held.People,p=>p.InTrench),"the squad is not in the trench");
            var coming=game.StageQuiet(-1,Role.Line,at+Vector2.right*60);
            foreach (var p in held.People)
                for (int i=0;i<3;i++) p.Suppress(coming.Position,1,game.Ticks);
            Require(Array.TrueForAll(held.People,p=>p.Pinned),"nobody was frightened");
            var up=new HashSet<Person>();
            for (int i=0;i<200;i++)
            {
                foreach (var p in coming.People) p.Put(at+new Vector2(60-.15f*i,3*p.Slot-7));
                if (i%20==0)
                    foreach (var p in held.People) p.Suppress(coming.Position,.02f,game.Ticks);
                game.Tick();
                foreach (var p in held.People)
                    if (Skirmish.BodyStance(game.Map,p,game.Ticks)==Stance.Stand)
                    {
                        Require(!p.Pinned,"a pinned man stood up");
                        up.Add(p);
                    }
            }
            Require(up.Count==held.People.Length,$"{up.Count} of {held.People.Length} looked over the edge again");
        }

        static float OffLine(Person p) => Vector2.Angle(p.Facing,p.ShotFacing);

        // Getting down, getting up and coming round take their time. Nobody fires, loads or throws before he is there.
        static void Postures(Vale flat)
        {
            // Six men who have stood, or lain, for a while. Then an enemy who never fires steps out, some ticks after a near miss.
            (Skirmish game,Section squad) Scene(Stance? held,float distance,Vector2 facing,int missed=-1)
            {
                var game=flat.Duel();
                var at=game.Map.Size.Center;
                var squad=game.StageCheck(1,Role.Line,at);
                squad.OrderedStance=held;
                foreach (var p in squad.People) p.Put(at+Vector2.up*(2.5f*p.Slot-6));
                game.AdvanceTicks(60);
                if (missed>=0) foreach (var p in squad.People) p.Suppress(at+Vector2.right*distance,.02f,game.Ticks);
                game.AdvanceTicks(missed);
                var foe=game.StageQuiet(-1,Role.Line,at+Vector2.right*distance);
                foreach (var p in foe.People) p.Put(at+new Vector2(distance,2.5f*p.Slot-6));
                foreach (var p in squad.People) p.Facing=p.PreviousFacing=facing;
                return (game,squad);
            }
            float Chest(Skirmish game,Person p) => Skirmish.BodyHeight(game.Map,p,game.Ticks);
            // Ticks until each man's first shot. His chest never jumps on the way.
            int[] FirstShots(Skirmish game,Section squad,Action<Person,int> before=null)
            {
                var shots=new int[squad.People.Length];
                var last=Array.ConvertAll(squad.People,p=>Chest(game,p));
                // Up to 66 ticks to come round on the ground and a look. Settle after finding the target.
                const int scanBy=66+Person.ScanInterval;
                int start=game.Ticks, found=scanBy;
                for (int i=1;i<=found+26;i++)
                {
                    // Whoever fires first may not leave the others without a target.
                    foreach (var p in game.Teams(-1)[^1].People) p.Health=Condition.Fit;
                    game.Tick();
                    foreach (var p in squad.People)
                    {
                        float height=Chest(game,p);
                        Require(Mathf.Abs(height-last[p.Slot])<.35f,$"a chest jumped from {last[p.Slot]:F2} to {height:F2} m");
                        last[p.Slot]=height;
                        if (shots[p.Slot]!=0) continue;
                        if (i<=scanBy) found=Mathf.Max(found,p.AcquiredAt-start);
                        if (p.FireUntil!=game.Ticks+Person.FireGestureTicks) { before?.Invoke(p,i); continue; }
                        shots[p.Slot]=i;
                        Require(OffLine(p)<9,$"a man fired {OffLine(p):F0} degrees off his body line");
                    }
                }
                Require(!Array.Exists(shots,i=>i==0),"somebody never fired");
                return shots;
            }

            // Down. Whoever is loading goes on when he lies.
            var (game,squad)=Scene(Stance.Stand,60,Vector2.right);
            squad.OrderedStance=Stance.Prone;
            foreach (var p in squad.People) if (p.Slot%2==1) p.PersonalFeed.ReloadUntil=game.Ticks+30;
            var shots=FirstShots(game,squad,(p,i)=>Require((i>=10 || Chest(game,p)>.6f) && (i>=24 || p.AimTicks==0),
                $"after {i} ticks a man going down was at {Chest(game,p):F2} m and had aimed for {p.AimTicks}"));
            foreach (var p in squad.People) Require(shots[p.Slot]>=(p.Slot%2==1 ? 53 : 25+p.ProneAimTicks),$"soldier {p.Slot} fired {shots[p.Slot]} ticks after he began to lie down");

            // A planted elbow is enough for the first sweep. Replant only between sweeps.
            Require(Posture.ProneTurn(squad.Leader,Posture.Sweep,0).Total==0,"replanted a supporting elbow early");
            var quarter=new Posture.Pivot(-90,1,0);
            int rests=0;
            float last=0;
            for (int i=1;i<=quarter.Total;++i)
            {
                float angle=quarter.Swept(i);
                Require(angle<=last && angle>=-90,"elbow turn reversed or overshot");
                if (angle==last && angle!=quarter.Swept(i-2)) ++rests;
                last=angle;
            }
            Require(quarter.Rise==0 && last==-90 && rests==Mathf.CeilToInt(90/Posture.Sweep)-1,
                "lost a supporting elbow or got up during a quarter turn");
            var calm=new Posture.Pivot(Posture.Sweep*5+.1f,1,0);
            var threatened=new Posture.Pivot(calm.Degrees,1,7);
            Require(calm.Rise>0 && threatened.Rise==0 && threatened.Total>calm.Total && threatened.Total<=calm.Total+7,
                "stood up under fire for less than his reaction time");

            (game,squad)=Scene(Stance.Prone,60,new Vector2(2,1).normalized);
            FirstShots(game,squad,(p,i)=>Require(p.Change.Pivot.Rise==0 && p.Shape(game.Ticks)==Stance.Prone,
                "a prone man got up for a small turn"));

            // The target is initially out of view. The order brings them round to see it.
            (game,squad)=Scene(Stance.Prone,60,Person.Rotate(Vector2.right,150));
            foreach (var p in squad.People)
            {
                if (p.Slot%2==0) p.PreviousFacing=p.Facing=Vector2.up;
                p.FaceWatch(Vector2.right);
            }
            var turned=new int[squad.People.Length];
            var raised=new bool[squad.People.Length];
            shots=FirstShots(game,squad,(p,i) =>
            {
                if (p.Change.Pivot.Total==0) return;
                turned[p.Slot]=i+p.Change.End-game.Ticks;
                raised[p.Slot]|=Chest(game,p)>=Skirmish.TorsoHeight(true,Stance.Crouch)-.01f;
                var motion=new Motion(p,.5f,game.Ticks,true);
                Require(!p.Ready(game.Ticks) && motion.PivotAge==game.Ticks-p.Change.Since+.5f &&
                    motion.Pivot.Total==p.Change.Pivot.Total,"turn clock differs between the rifle and the figure");
                float facing=(p.Slot%2==0 ? 90 : 150)+motion.Pivot.Swept(game.Ticks-p.Change.Since);
                Require(Vector2.Angle(p.Facing,Person.Rotate(Vector2.right,facing))<1,"body turned ahead of its supports");
            });
            foreach (var p in squad.People)
                Require(raised[p.Slot]==(p.Slot%2==1) && turned[p.Slot]>0 && shots[p.Slot]>=turned[p.Slot],
                    $"soldier {p.Slot} took the wrong turn or fired before landing");

            // A fresh order during the fall takes effect on landing, from the ground.
            (game,squad)=Scene(Stance.Stand,60,Vector2.right);
            var one=squad.Leader;
            squad.OrderedStance=Stance.Prone;
            game.AdvanceTicks(8);
            int touchdown=one.Change.End;
            Require(touchdown>game.Ticks && Chest(game,one) is > .5f and < 1.3f,"did not catch the fall in progress");
            squad.OrderedStance=Stance.Stand;
            while (game.Ticks<touchdown)
            {
                Require(one.Stance==Stance.Prone && one.Change.End==touchdown,"a new order interrupted the fall");
                game.Tick();
            }
            Require(one.Change.From==Stance.Prone && one.Change.To==Stance.Stand && one.Change.Since==touchdown &&
                Chest(game,one)<.5f,"he missed the queued order on landing");
            game.AdvanceTicks(Posture.ChangeTicks(Stance.Prone,Stance.Stand));
            Require(one.Change.Over(game.Ticks) && Chest(game,one)>1.37f,"he never finished getting up");

            // Continue through the knee in either direction, without resetting to the starting height.
            foreach (var from in new[]{ Stance.Stand,Stance.Prone })
            {
                (game,squad)=Scene(from,60,Vector2.right);
                one=squad.Leader;
                squad.OrderedStance=Stance.Crouch;
                game.AdvanceTicks(Posture.ChangeTicks(from,Stance.Crouch)/2);
                var to=from==Stance.Stand ? Stance.Prone : Stance.Stand;
                float before=Chest(game,one);
                squad.OrderedStance=to;
                game.Tick();
                float delta=Chest(game,one)-before;
                Require(one.Change.From==from && one.Change.To==to && one.Change.Since<game.Ticks &&
                    (to==Stance.Prone ? -delta : delta) is >=0 and <.25f,"restarted or reversed at the knee");
            }

            // A clear close shot takes priority before the fall. Once committed he lands and aims first.
            foreach (int missed in new[]{ -1,0,2 })
            {
                (game,squad)=Scene(null,15,Vector2.right,missed);
                foreach (var p in squad.People) p.Grenades=0; // One of them would throw before he fires.
                var found=Array.ConvertAll(squad.People,p=>Laws.SearchTicks(p,game.Teams(-1)[^1].People[p.Slot],Vector2.right*15,game.Ticks));
                int start=game.Ticks;
                var down=new int[squad.People.Length];
                shots=FirstShots(game,squad,(p,i)=>
                {
                    // The law times his search from the tick he looks up, within one scan.
                    if (p.Target==null && i<Person.ScanInterval)
                        found[p.Slot]=Laws.SearchTicks(p,game.Teams(-1)[^1].People[p.Slot],Vector2.right*15,game.Ticks);
                    if (i==1 && p.Change.To==Stance.Prone && !p.Change.Over(game.Ticks))
                        down[p.Slot]=p.Change.End-start+p.ProneAimTicks;
                    if (down[p.Slot]==0) Require(Chest(game,p)>.95f,"a man lay down with a clear shot at 15 m");
                });
                foreach (var p in squad.People)
                {
                    int due=down[p.Slot], shot=shots[p.Slot];
                    Require(missed>=0 || due==0,"a clear shot lost to an unstarted drop");
                    Require(missed!=2 || due>0,"a man broke off a drop on sighting a target");
                    int ready=Mathf.Max(due==0 ? Person.RiseTicks : due,found[p.Slot]);
                    Require(shot>=due && shot<=ready+Person.ScanInterval,
                        $"soldier {p.Slot} fired after {shot} ticks at 15 m, due at {due}");
                }
            }

            // A man who lies behind a comrade gets up on one knee as soon as he has chosen his target, or once somebody lies down there.
            foreach (int alone in new[]{ 0,10 })
            {
                (game,squad)=Scene(Stance.Prone,40,Vector2.right);
                squad.OrderedStance=null;
                // Time the rise behind a comrade with the target already seen.
                foreach (var p in squad.People) p.See(game.Teams(-1)[^1].People[p.Slot],game.Ticks);
                game.AdvanceTicks(alone);
                foreach (var p in squad.People)
                    if (p.Slot%2==1) p.Put(squad.People[p.Slot-1].Position+Vector2.left*4);
                shots=FirstShots(game,squad);
                for (int i=1;i<shots.Length;i+=2) Require(shots[i] is >= 26 and <= 45,$"a man lying behind a comrade fired after {shots[i]} ticks");
            }

            // A dive is a fall.
            (game,squad)=Scene(Stance.Stand,60,Vector2.right);
            one=squad.Leader;
            Require(Chest(game,one)>1.3f,"a man told to stand does not stand");
            int fall=Posture.FlatTicks(Stance.Stand)+1;
            one.Dive(game.Map,one.Position+Vector2.left,game.Ticks+fall,game.Ticks,game);
            squad.OrderedStance=Stance.Prone;
            float height=Chest(game,one), fastest=0;
            for (int i=0;i<fall;i++)
            {
                game.Tick();
                fastest=Mathf.Max(fastest,height-Chest(game,one));
                height=Chest(game,one);
            }
            Require(height<.4f && fastest<.2f,$"a man who threw himself down was at {height:F2} m, at most {fastest:F2} m lower in a tick");
            int landing=one.DiveUntil-game.Ticks;
            shots=FirstShots(game,squad);
            Require(landing>0 && shots[one.Slot]>=landing+one.ProneAimTicks,
                $"a man fired {shots[one.Slot]-landing} ticks after landing");

            // A grenade leaves his hand once he has come round.
            (game,squad)=Scene(null,300,Vector2.right);
            one=squad.Leader;
            int wait=0;
            for (;wait<60 && !game.TryLob(one,one.Position+Vector2.left*18);wait++) game.Tick();
            // Where it comes down scatters, so ask how he stands to the place he was given.
            float off=Vector2.Angle(one.Facing,Vector2.left);
            Require(wait is >= 12 and < 60 && off<9,$"a man threw behind him after {wait} ticks, {off:F0} degrees off his body line");

            // The smoke goes out once its thrower has come round.
            (game,squad)=Scene(null,300,Vector2.right);
            Require(game.SmokeOrder(game.Groups[squad.Id],squad.Position-Vector2.right*15,true)==null,"smoke refused");
            var (thrower,round)=game.SmokeThrows[0];
            float behind=Vector2.Angle(Vector2.right,round.Landing.Ground()-thrower.Position);
            Require(behind>90 && round.Tick-game.Ticks>=Posture.TurnTicks(thrower.Stance,behind),$"a man with his back to the place throws after {round.Tick-game.Ticks} ticks");
            while (game.Ticks<round.Release) game.Tick();
            Require(thrower.Kit.Spent && OffLine(thrower)<9,$"the smoke left his hand {OffLine(thrower):F0} degrees off his body line");
        }

        // A lone rifleman on the march halts, fires on his feet and goes on. Nobody puts the next rocket on while he gets down.
        // An enemy in view and one of our own hulls before the muzzle: a step to the side, a shot, and back to the place.
        // The same for a crew and for a squad, on either side, and never off a Hold.
        static void SteppingOut(Vale flat)
        {
            foreach (int side in new[]{1,-1})
            foreach (var role in new[]{Role.IFV,Role.Line})
            foreach (bool hold in new[]{false,true})
            {
                // The same army on either side and nobody else's orders. CrewChecks.MaskedCarrier has the computer's own crew.
                var game=new Skirmish(flat,new MatchRules(BattleMode.Conquest,versus:true,alderFaction:side>0 ? Faction.Union : Faction.Frontier,
                    thornFaction:side>0 ? Faction.Frontier : Faction.Union));
                var at=game.Map.Size.Center;
                var ahead=Vector2.right;
                var (team,unit)=game.Stage(side,role,at);
                var truck=game.StageQuiet(side,Role.Hauler,at+ahead*9);
                truck.Leader.Facing=Vector2.up;
                game.Stop(game.Desk(side).Units[truck.Id]);
                foreach (var p in team.People)
                {
                    // In file, so that the hull covers everybody.
                    if (team.Stats.Human) p.Put(at-ahead*(1.6f*p.Slot));
                    p.Facing=ahead;
                }
                if (hold) game.Stop(unit);
                game.AdvanceTicks(40);
                var homes=Array.ConvertAll(team.People,p => p.Goal);
                var foe=game.StageQuiet(-side,role,at+ahead*42);
                foe.HoldFire=true;
                string name=$"{(side>0 ? "west" : "east")} {role}{(hold ? " on Hold" : "")}";
                int started=-1,steps=0,due=team.Stats.Human ? 2 : 1;
                var wasOut=new bool[team.People.Length];
                bool fired=false;
                for (int t=0;t<900 && !(fired && steps>=due);t++)
                {
                    game.Tick();
                    int moving=0;
                    foreach (var p in team.People)
                    {
                        if (p.OnLocalStep && p.TravelPending) ++moving;
                        if (p.OnLocalStep && !wasOut[p.Slot])
                        {
                            Require(started<0 || game.Ticks-started>=80,name+": two steps without a pause");
                            started=game.Ticks;
                            ++steps;
                        }
                        wasOut[p.Slot]=p.OnLocalStep;
                    }
                    Require(moving<=1,name+": more than one stepped out at a time");
                    foreach (var shot in game.AllShots) fired|=shot.Tick==game.Ticks && shot.Side==side;
                }
                if (hold)
                {
                    Require(steps==0,name+" was left for a shot");
                    foreach (var p in team.People) Require((p.Position-homes[p.Slot]).magnitude<2,name+" was left");
                    continue;
                }
                Require(steps>=due && fired,$"{name}: {steps} steps, fired {fired}, with our own truck in the way");
                // Quiet means nobody in view, so the squads that arrive later go too.
                Require(game.AdvanceUntil(1200,() => Array.TrueForAll(team.People,p =>
                    !p.OnLocalStep && (p.Position-homes[p.Slot]).magnitude<3),() =>
                    {
                        foreach (var s in game.Sections(-side))
                            foreach (var p in s.People)
                                if (p.Mobile) p.Die(game.Map,game.Ticks);
                    }),name+" never went back to the place: "+
                    string.Join(", ",Array.ConvertAll(team.People,p => $"{(p.Position-homes[p.Slot]).magnitude:0.0} m off {p.Duty}")));
            }
        }

        // Cover he couldn't get to is given up for good. He fights from where he stands instead of trying the same step again.
        static void CoverOutOfReach(Vale flat)
        {
            foreach (bool shut in new[]{false,true})
            {
                var game=new Skirmish(flat);
                var at=game.Map.Size.Center;
                var (team,_)=game.Stage(1,Role.Line,at);
                var p=team.Leader;
                foreach (var mate in team.People) if (mate!=p) mate.Put(at+Vector2.down*(30+3*mate.Slot));
                game.Map.Fence(Works.Sandbags,at+new Vector2(6,-4),at+new Vector2(6,4));
                game.AdvanceTicks(40);
                p.Put(at);
                if (shut) p.GiveUpCover(game.Map);
                int seeking=0;
                for (int t=0;t<200;t++)
                {
                    p.Suppress(at+Vector2.right*60,.2f,game.Ticks);
                    game.Tick();
                    if (p.Duty==Duty.SeekingShelter) ++seeking;
                }
                Require(shut ? seeking==0 : seeking>0,$"cover {(shut ? "given up" : "within reach")}: {seeking} ticks on the way to it");
            }
        }

        // Behind a house, on guard over one of them: an order wins, and nobody guards a man for ever whom nobody goes to.
        static void GuardObeys(Vale flat)
        {
            foreach (var order in new[]{"move","attack","hold"})
            {
                var game=flat.Duel();
                var center=game.Map.Size.Center;
                game.Map.Raise(center,center-Vector2.right*12);
                var at=center-Vector2.up*9;
                var (team,unit)=game.Stage(1,Role.Line,at);
                var down=team.People[^1];
                // Told to stay where they are, they don't go to one who lies further off.
                if (order=="hold")
                {
                    down.Put(at+Vector2.right*6);
                    game.Stop(unit);
                }
                game.AdvanceTicks(4*Production.TicksPerSecond);
                for (int t=0;t<60;t++)
                {
                    foreach (var p in team.People) p.Suppress(at+Vector2.right*90,.05f,game.Ticks);
                    game.Tick();
                }
                down.Wound(true,game.Ticks);
                if (order=="hold")
                {
                    game.AdvanceTicks(CommandPost.FightQuiet/2);
                    Require(team.Guard.HasValue && down.Health==Condition.Unable && down.Helper==null,$"on hold: guard {team.Guard}, {down.Health}, helper {down.Helper?.Slot}");
                    game.AdvanceTicks(CommandPost.FightQuiet/2+Production.TicksPerSecond);
                    Require(down.Health==Condition.Unable && down.Helper==null && team.Guard==null,$"still on guard long after the fight, {down.Health}");
                    continue;
                }
                Require(game.AdvanceUntil(600,()=>down.Helper is { Helping:true }),"nobody saw to him");
                game.AdvanceTicks(4*Production.TicksPerSecond);
                var watch=System.Array.FindAll(team.People,p=>p.Mobile && !p.Helping);
                Require(team.Guard.HasValue && watch.Length>2,"nobody on guard");
                if (order=="move")
                {
                    var left=new HashSet<Person>();
                    Require(game.Move(unit,at-Vector2.up*60),"march refused");
                    Require(game.AdvanceUntil(5*Production.TicksPerSecond,()=>
                    {
                        foreach (var p in watch) if (p.Walking && p.Duty==Duty.Moving) left.Add(p);
                        return left.Count==watch.Length;
                    }),$"{left.Count} of {watch.Length} left their guard for a march");
                    continue;
                }
                var enemy=game.StageQuiet(-1,Role.Line,at+Vector2.right*60);
                // Another squad sees them and holds its fire.
                var lookout=game.StageQuiet(1,Role.Line,at+new Vector2(35,-15));
                foreach (var p in lookout.People) p.Facing=(enemy.Position-p.Position).normalized;
                string no=null;
                Require(game.AdvanceUntil(5*Production.TicksPerSecond,()=>
                    (no=game.DirectFire(new List<Group>{unit},enemy.Leader.Key,false,out _,out _,advance:true))==null),"attack refused: "+no);
                var fired=new HashSet<Person>();
                Require(game.AdvanceUntil(20*Production.TicksPerSecond,()=>
                {
                    foreach (var p in watch) if (p.FireUntil>game.Ticks) fired.Add(p);
                    return fired.Count==watch.Length;
                }),$"{fired.Count} of {watch.Length} on guard took part in the attack");
            }
        }

        // While one of them is seen to after fire the others watch from cover, or on one knee where there is none, and keep still.
        // Long after the last shot they stand easy meanwhile.
        static void StandingGuard(Vale flat)
        {
            foreach (bool shot in new[]{true,false})
            {
                var game=new Skirmish(flat);
                var at=game.Map.Size.Center;
                var (team,_)=game.Stage(1,Role.Line,at);
                game.Map.Fence(Works.Sandbags,at+new Vector2(6,-6),at+new Vector2(6,6));
                game.AdvanceTicks(40);
                var down=team.People[^1];
                for (int t=0;t<60 && shot;t++)
                {
                    foreach (var p in team.People) p.Suppress(at+Vector2.right*90,.05f,game.Ticks);
                    game.Tick();
                }
                down.Wound(true,game.Ticks);
                Require(down.Health==Condition.Unable && game.AdvanceUntil(600,()=>down.Helper is { Helping:true }),$"shot at {shot}: nobody saw to him, {down.Health}");
                game.AdvanceTicks(8*Production.TicksPerSecond);
                int upright=0, covered=0, low=0;
                var place=new Dictionary<Person,Vector2>();
                while (down.Health==Condition.Unable && down.Helper!=null)
                {
                    game.Tick();
                    foreach (var p in team.People)
                    {
                        if (!p.Mobile || p.Helping || p.Helper!=null) continue;
                        if (p.Stance==Stance.Stand) ++upright; else ++low;
                        if (p.Sheltered) ++covered;
                        if (!place.TryGetValue(p,out var stood)) place[p]=p.Position;
                        else Require((p.Position-stood).magnitude<.5f,$"shot at {shot}: {p.Slot} doesn't keep still, {p.Duty}");
                    }
                }
                Require(shot ? upright==0 && low>0 && covered>low/2 : upright>low,
                    $"shot at {shot}: {upright} ticks upright, {low} low, {covered} in cover while he was seen to");
            }
        }

        // The move preview marks a reported soldier as open from where his own cover would not screen him from a burst.
        static void GettingRound(Vale flat)
        {
            var game=new Skirmish(flat);
            game.StageEncounter(0);
            var at=game.Map.Size.Center;
            game.Map.Fence(Works.Sandbags,at+new Vector2(-.7f,-4),at+new Vector2(-.7f,4));
            var report=new Sighting(7,game.Ticks,"x",at,Vector2.left,Role.Line);
            Vector2 front=at-Vector2.right*60, behind=at+Vector2.right*60;
            Require(!game.GetsRound(report,front,Person.RifleRange,1) && game.GetsRound(report,behind,Person.RifleRange,1),
                "the bags screen him from the front and not from behind him");
            float Strain(Vector2 from)
            {
                var man=game.StageCheck(-1,Role.Line,at).Leader;
                man.Position=man.Previous=at;
                man.Suppress(from,.1f,game.Ticks);
                return man.Strain;
            }
            Require(Strain(front)<Strain(behind),"the mark says open where a burst weighs no more than from the front");
        }

        static void Halting(Vale flat)
        {
            var game=flat.Duel();
            var at=game.Map.Size.Center;
            var team=game.StageCheck(1,Role.Line,at);
            var p=team.Leader;
            foreach (var mate in team.People) if (mate!=p) mate.Health=Condition.Dead;
            Require(game.Move(game.Groups[team.Id],at+Vector2.right*60),"march refused");
            Require(game.AdvanceUntil(200,()=>p.Velocity.sqrMagnitude>=4),"nobody set out");
            var foe=game.StageQuiet(-1,Role.Line,p.Position+Vector2.right*75);
            int from=game.Ticks;
            Require(game.AdvanceUntil(Person.ScanInterval,()=>p.Target?.Team==foe),"missed the squad on the march");
            // If the search outlasts the halt, he must finish the next leg before he can aim again.
            int ready=p.AcquiredAt;
            Require(game.AdvanceUntil(ready-game.Ticks+p.TicksBetweenHalts+40,()=>p.FireUntil==game.Ticks+Person.FireGestureTicks) &&
                game.Ticks>=ready && p.Stance==Stance.Stand && p.Steady(game.Ticks),
                $"marching shot after {game.Ticks-from} ticks, ready at {ready-from}, posture {p.Stance}");

            // Shot at by somebody nobody sees he stops, answers with one burst and goes on, whichever man of the squad is left.
            // From behind he has to turn round for it first.
            foreach (int left in new[]{ 0,1 })
            foreach (var way in new[]{ Vector2.right,Vector2.left })
            {
                game=flat.Duel();
                var few=game.StageCheck(1,Role.Line,at);
                foreach (var mate in few.People) if (mate.Slot!=left) mate.Health=Condition.Dead;
                var one=few.People[left];
                Require(game.Move(game.Groups[few.Id],at+Vector2.right*60) &&
                    game.AdvanceUntil(200,()=>one.Velocity.sqrMagnitude>=4),"nobody set out");
                one.Suppress(one.Position+way*80,Laws.Pressure,game.Ticks);
                Require(game.AdvanceUntil(Laws.OpeningSeconds*Production.TicksPerSecond,()=>one.LastSuppression>=few.Answer.Since),
                    $"man {left}, alone on the march, didn't answer fire from {way}: line {few.Answer.Lines}, place {few.Answer.Fire?.at}, {one.Velocity.magnitude:F1} m/s");
                Require(game.AdvanceUntil(Person.QuietTicks,()=>one.Velocity.sqrMagnitude>=4),$"man {left} stayed there after his burst at {way}");
            }

            // The same on the way to a house, with an order to fire at some other place, and when the march leads away from somebody he sees.
            foreach (var errand in new[]{ "to a house","with a place to fire at","away from an enemy" })
            {
                game=flat.Duel();
                var way=errand=="away from an enemy" ? Vector2.left : Vector2.up;
                var goal=at+Vector2.right*100;
                var few=game.StageCheck(1,Role.Line,at);
                foreach (var mate in few.People) if (mate.Slot!=0) mate.Health=Condition.Dead;
                var one=few.People[0];
                if (errand=="to a house") Enter(game,few,game.Map.Raise(goal,goal+Vector2.down*12));
                else Require(game.Move(game.Groups[few.Id],goal),"march refused");
                Require(game.AdvanceUntil(200,()=>one.Velocity.sqrMagnitude>=4),"nobody set out");
                if (errand=="with a place to fire at") few.SuppressArea=new AreaFire { at=one.Position+new Vector2(50,-50), since=game.Ticks };
                if (errand=="away from an enemy") game.StageQuiet(-1,Role.Line,one.Position+way*70);
                int begun=game.Ticks;
                one.Suppress(one.Position+way*70,Laws.Pressure,begun);
                Require(game.AdvanceUntil(Laws.OpeningSeconds*Production.TicksPerSecond,()=>game.Shots.Count>0 && game.Shots[^1].Tick>begun && game.Shots[^1].Side==1),
                    $"alone on his way {errand} he didn't fire back: place {few.Answer.Fire?.at}, target {one.Target?.Team.Id}, {one.Velocity.magnitude:F1} m/s");
            }

            // Once it is quiet some of them still watch the place it came from, whoever has been hit, and the others look round.
            foreach (int fallen in new[]{ -1,0 })
            foreach (var way in new[]{ Vector2.up,Vector2.left,Vector2.down })
            {
                game=flat.Duel();
                var few=game.StageCheck(1,Role.Line,at);
                if (fallen>=0) few.People[fallen].Health=Condition.Dead;
                game.AdvanceTicks(40);
                foreach (var mate in few.People) mate.Suppress(at+way*60,.05f,game.Ticks);
                game.AdvanceTicks(2*Person.QuietTicks);
                int watching=few.People.Count(q=>q.Mobile && Vector2.Dot(q.Facing,way)>.7f), up=few.People.Count(q=>q.Mobile);
                Require(watching>=2 && watching<up,$"{watching} of {up} still look to where they were shot at from, {way}");
            }

            var rockets=game.StageCheck(1,Role.AntiArmor,at+Vector2.up*60);
            var gunner=Array.Find(rockets.People,q=>q.Launcher);
            rockets.OrderedStance=Stance.Stand;
            game.AdvanceTicks(60);
            gunner.NextRound=game.Ticks+100;
            rockets.OrderedStance=Stance.Prone;
            game.AdvanceTicks(40);
            Require(gunner.NextRound-game.Ticks is >= 83 and <= 85,$"{gunner.NextRound-game.Ticks} ticks left of 100, 40 later, 24 of them on the way down");
        }

        // Under fire from a gunship they see or hear, nobody takes the house below it for the place the rounds come from.
        static void Overhead(Vale flat)
        {
            foreach (var role in new[]{ Role.Line,Role.IFV,Role.Tank })
            foreach (var look in new[]{ Vector2.right,Vector2.left })
            {
                var game=flat.Duel();
                var at=game.Map.Size.Center;
                foreach (int y in new[]{ -22,22 }) game.Map.Raise(at+new Vector2(55,y),at+new Vector2(55,y-12));
                var team=game.StageCheck(1,role,at);
                foreach (var p in team.People) p.Facing=look;
                var pilot=game.StageCheck(-1,Role.Apache,at+Vector2.right*180).Leader;
                pilot.Facing=Vector2.left;
                pilot.Flight.SetLevel(game.Map.RotorClearance(pilot.Position,pilot.Team.Vehicle.Airframe.Radius),game.Map.PhysicalHeight(pilot.Position));
                Report(game,team);
                bool struck=false;
                for (int i=0;i<30*Production.TicksPerSecond && !team.Safe;i++)
                {
                    game.Tick();
                    struck|=Array.Exists(team.People,p=>p.UnderFire(game.Ticks));
                    Require(!team.FireMark.HasValue,$"{role} looking {look} fired at {team.FireMark?.at} after {i} ticks, under a gunship");
                }
                Require(struck,$"the gunship never fired at the {role}");
            }
        }

        enum Ahead { Nothing, Fold, Comrade }

        // Whoever keeps a place under fire stays down between his bursts. With the ground or a comrade in front of his rifle
        // he gets up on one knee, and only then.
        static void Lying(Vale vale,Ahead ahead)
        {
            var land=CheckTerrain.Flat(vale.Id);
            var at=land.Size.Center;
            if (ahead==Ahead.Fold)
                for (int z=0;z<=land.Size.Height;z++) land.levels[z*(land.Size.Width+1)+(int)at.x+10]=60;
            var game=land.Duel();
            var squad=game.StageCheck(1,Role.Line,at);
            foreach (var p in squad.People)
                p.Put(at+(ahead==Ahead.Comrade ? new Vector2(-4*(p.Slot%2),4*(p.Slot/2)) : Vector2.up*(3*p.Slot)));
            Require(game.SuppressAreaOrder(game.Groups[squad.Id],at+Vector2.right*60,true)==null,"fire order refused");
            int[] lying=new int[squad.People.Length], kneeling=new int[squad.People.Length];
            for (int i=0;i<400;i++)
            {
                game.Tick();
                foreach (var p in squad.People)
                {
                    bool masked=ahead==Ahead.Fold || ahead==Ahead.Comrade && p.Slot%2==1, fired=p.LastSuppression==game.Ticks;
                    Require(!fired || p.Steady(game.Ticks),$"{ahead} ahead: soldier {p.Slot} fired on his way after {i} ticks");
                    Require(masked || i<60 || p.Stance==Stance.Prone,$"{ahead} ahead: soldier {p.Slot} got up to {p.Stance} after {i} ticks");
                    if (fired) ++(p.Change.To==Stance.Prone ? lying : kneeling)[p.Slot];
                }
            }
            // A sweep takes some rounds past the comrade.
            foreach (var p in squad.People)
                Require(ahead==Ahead.Nothing || ahead==Ahead.Comrade && p.Slot%2==0 ? lying[p.Slot]>=5 && kneeling[p.Slot]==0 :
                    kneeling[p.Slot]>=5 && (ahead==Ahead.Comrade || lying[p.Slot]==0),
                    $"{ahead} ahead: soldier {p.Slot} fired {lying[p.Slot]} rounds lying and {kneeling[p.Slot]} on one knee");
        }

        // A pinned man never fires out of hiding. He comes up first and can be hit there, and one round or a near miss ends it.
        static void Daring(Vale flat,bool dug,bool missed)
        {
            var game=flat.Duel();
            var at=game.Map.Size.Center;
            if (dug) game.Map.Excavate(at-Vector2.up*8,at+Vector2.up*8,1);
            var held=game.StageCheck(1,Role.Line,at);
            foreach (var p in held.People) p.Put(at+Vector2.up*(2.5f*p.Slot-6));
            game.AdvanceTicks(100);
            var seen=game.StageQuiet(-1,Role.Line,at+Vector2.right*14);
            foreach (var p in held.People)
            {
                var foe=seen.People[p.Slot];
                foe.Put(at+new Vector2(14,2.5f*p.Slot-6));
                p.See(foe,game.Ticks);
            }
            // The fire comes from another side than the enemy he can see.
            var flank=at+Vector2.up*40;
            // The dice say yes the first time a pinned man asks them, and never again.
            uint yes=1, no=1;
            for (uint next=yes;Dice.Roll(ref next)>.1f;next=yes) ++yes;
            for (uint next=no;Dice.Roll(ref next)<.9f;next=no) ++no;
            var up=new int[held.People.Length];
            var asked=new bool[held.People.Length];
            int pinned=0, shots=0, settle=0;
            foreach (var p in held.People) settle=Mathf.Max(settle,p.ProneAimTicks);
            for (int i=0;i<60+settle;i++)
            {
                foreach (var p in held.People)
                {
                    if (!p.Pinned && p.Target!=null)
                    {
                        for (int k=0;k<4;k++) p.Suppress(flank,1,game.Ticks);
                        p.NextRound=game.Ticks;
                        up[p.Slot]=0;
                        asked[p.Slot]=false;
                        ++pinned;
                    }
                    if (!p.Pinned) continue;
                    p.Strain=.9f;
                    p.DrawState=asked[p.Slot] ? no : yes;
                    if (missed && up[p.Slot]==3) p.Suppress(flank,.05f,game.Ticks);
                }
                foreach (var p in seen.People)
                {
                    p.Health=Condition.Fit;
                    p.Put(at+new Vector2(14,2.5f*p.Slot-6));
                }
                game.Tick();
                foreach (var p in held.People)
                {
                    if (!p.Pinned) continue;
                    asked[p.Slot]|=p.Exposed;
                    if (p.FireUntil==game.Ticks+Person.FireGestureTicks)
                    {
                        Require(up[p.Slot]>=7,$"a pinned man fired after {up[p.Slot]} ticks up");
                        Require(OffLine(p)<9,$"a pinned man fired {OffLine(p):F0} degrees off his body line");
                        ++shots;
                    }
                    bool shows=dug ? Skirmish.BodyStance(game.Map,p,game.Ticks)==Stance.Stand : p.Exposed;
                    up[p.Slot]=shows ? up[p.Slot]+1 : 0;
                    Require(up[p.Slot]<=(missed ? 3 : Person.RiseTicks+1),$"a pinned man stayed up for {up[p.Slot]} ticks");
                }
            }
            Require(pinned==held.People.Length && (missed ? shots==0 : shots>=pinned-1),
                $"{shots} shots from {pinned} men pinned {(dug ? "in a trench" : "in the open")}{(missed ? " and still under fire" : "")}");
        }

        // Nobody fires out of nowhere. However he came to it, everybody can see his rifle come up and point there first.
        static void Announcing(Vale flat)
        {
            // Follows a squad and stops at any round that nobody could see coming.
            void Follow(string who,Skirmish game,Section squad,int ticks,int least,Action<int> before=null)
            {
                Vector2 Shown(Person p)
                {
                    var pose=new Motion(p,0,game.Ticks,forView:true);
                    return pose.Ducked ? Vector2.zero : !pose.Aiming ? pose.Means : pose.ActionFacing!=Vector2.zero ? pose.ActionFacing : pose.Facing;
                }
                int shots=0, looks=0, along=0;
                var way=Array.ConvertAll(squad.People,Shown);
                var up=Array.ConvertAll(way,w=>w==Vector2.zero ? 0u : ~0u);
                var held=Array.ConvertAll(squad.People,p=>p.AimTicks);
                var swing=new (int at,float angle)[way.Length];
                // Search times vary. Watch the whole scene, then up to one more pass for the required shots.
                for (int i=0;i<ticks || shots<least && i<2*ticks;i++)
                {
                    before?.Invoke(i);
                    game.Tick();
                    foreach (var p in squad.People)
                    {
                        if (p.FireUntil==game.Ticks+Person.FireGestureTicks)
                        {
                            int aimed=0;
                            for (uint last=up[p.Slot]&0xffff;last!=0;last&=last-1) ++aimed;
                            float off=way[p.Slot]==Vector2.zero ? 180 : Vector2.Angle(way[p.Slot],p.ShotFacing);
                            Require(aimed>=8 && off<=15,$"{who}: after {i} ticks soldier {p.Slot} fired with his rifle up for {aimed} of 16, {off:F0} degrees off");
                            Require(p.AimTicks<=held[p.Slot]+4,$"{who}: soldier {p.Slot} had aimed for {p.AimTicks} ticks and shown himself for {held[p.Slot]}");
                            var (at,angle)=swing[p.Slot];
                            Require(angle<30 || i-at>=Posture.TurnTicks(p.Stance,angle),$"{who}: soldier {p.Slot} swung {angle:F0} degrees and fired after {i-at} ticks");
                            ++shots;
                        }
                        var old=way[p.Slot];
                        var next=way[p.Slot]=Shown(p);
                        up[p.Slot]=up[p.Slot]<<1|(next==Vector2.zero ? 0u : 1);
                        held[p.Slot]=next==Vector2.zero ? 0 : held[p.Slot]+1;
                        if (old==Vector2.zero || next==Vector2.zero) swing[p.Slot]=default;
                        else if (Vector2.Angle(old,next)>15) swing[p.Slot]=(i,Vector2.Angle(old,next));
                        // Both his hands are at the magazine while he changes it.
                        if (game.Ticks<p.PersonalFeed.ReloadUntil) continue;
                        if (!p.Exposed || p.Pinned || p.Inside || p.Target!=null || !p.HasNews(game.Ticks) || p.Seen is not Sighting report) continue;
                        ++looks;
                        if (Vector2.Dot(next,(report.Position-p.Position).normalized)>.95f) ++along;
                    }
                }
                Require(shots>=least,$"{who}: {shots} rounds");
                Require(along*10>=looks*9,$"{who}: {along} of {looks} looks at a reported place along the rifle");
            }
            // Somebody who never fires back steps out over there.
            Section Foe(Skirmish game,Vector2 at)
            {
                var foe=game.StageQuiet(-1,Role.Line,at);
                return foe;
            }
            void Heal(Section squad) { foreach (var p in squad.People) p.Health=Condition.Fit; }

            var game=flat.Duel();
            var at=game.Map.Size.Center;
            Section squad, foe;
            // Behind the lip he loses sight of the enemy while he is pinned. Lying in the open he does not.
            foreach (bool dug in new[]{false,true})
            {
                game=flat.Duel();
                if (dug) game.Map.Excavate(at-Vector2.up*8,at+Vector2.up*8,1);
                squad=game.StageCheck(1,Role.Line,at);
                foreach (var p in squad.People) p.Put(at+Vector2.up*(2.5f*p.Slot-6));
                game.AdvanceTicks(100);
                foe=Foe(game,at+Vector2.right*60);
                string where=dug ? "over the lip" : "in the open";
                Follow(where,game,squad,300,20,_=>Heal(foe));
                Follow(where+", under near misses",game,squad,300,20,i=>
                {
                    Heal(foe);
                    if (i%20==0) foreach (var p in squad.People) p.Suppress(foe.Position,.1f,game.Ticks);
                });
                Follow(where+", pinned and up again",game,squad,600,10,i=>
                {
                    Heal(foe);
                    foreach (var p in squad.People) if (i%100<24) p.Suppress(at+Vector2.up*40,1,game.Ticks); else p.Strain=0;
                });
            }

            game=flat.Duel();
            squad=game.StageCheck(1,Role.Line,at);
            foreach (var p in squad.People) p.PersonalFeed.ReloadUntil=30+5*p.Slot;
            foe=Foe(game,at+Vector2.right*60);
            Follow("just loaded",game,squad,120,6,_=>Heal(foe));

            game=flat.Duel();
            var truck=game.Groups[game.StageCheck(1,Role.Hauler,at).Id];
            squad=game.StageCheck(1,Role.Line,at-Vector2.right*12);
            Require(game.Board(game.Groups[squad.Id],truck)==null,"no seats");
            game.AdvanceUntil(600,()=>game.SeatsUsed(truck)>=6);
            foe=Foe(game,at+Vector2.up*50);
            Require(game.Unload(truck)==null,"nobody got off");
            Follow("off the truck",game,squad,600,6,_=>Heal(foe));

            var (farm,house)=Farm(flat);
            squad=Man(farm,1,house);
            foe=Foe(farm,house.Center+Vector2.right*45);
            Follow("at the windows",farm,squad,900,20,i=>
            {
                Heal(foe);
                var side=(i/150%4) switch { 0=>Vector2.right, 1=>Vector2.up, 2=>Vector2.left, _=>-Vector2.up };
                if (i%150==0) foreach (var p in foe.People) p.Put(house.Center+side*45+Vector2.Perpendicular(side)*(2.5f*p.Slot-6));
            });
        }

        // A squad fires at a house for half a minute. Returns how much of it the men at the windows it faces kept down.
        static (Skirmish game,Section squad,float down,float expected) HouseUnderFire(Vale flat,Vector2 start)
        {
            var game=flat.Duel();
            var (squad,unit)=game.Stage(1,Role.Line,start);
            squad.DirectFire(game.Ticks,hold:true);
            var center=start+Vector2.right*48;
            var house=game.Map.Raise(center,center+Vector2.right*12,90);
            var guards=Send(game,-1,house,center+Vector2.right*9);
            // Neither side may shoot the other while the guards are still walking to their posts.
            guards.DirectFire(game.Ticks,hold:true);
            Require(game.AdvanceUntil(700,()=>!Array.Exists(guards.People,p=>!p.AtPost)) &&
                Array.TrueForAll(squad.People,p=>p.Injuries==0),"the squad came under fire during setup");
            bool Fronts(Person p) => p.AtPost && house.Faces(p.Post,start,true);
            Require(Array.Exists(guards.People,Fronts),"no guard at a window facing the squad");
            Require(game.SuppressAreaOrder(unit,center,true)==null,"refused a house");
            int pinned=0, open=0;
            float expected=0;
            var windows=new (float strain,bool pinned,int until)[guards.People.Length];
            for (int i=0;i<600;i++)
            {
                // A screen in between hides the windows. The rounds still go there.
                if (i==200) game.Map.AddSmoke((start+Vector2.right*20).World(1),game.Ticks,1);
                game.Tick();
                foreach (var p in guards.People)
                {
                    if (!p.Mobile || !Fronts(p)) continue;
                    // Predict from the actual spread at the opening, without reading the guard’s reaction.
                    ref var w=ref windows[p.Slot];
                    w.strain=Laws.RecoverStrain(w.strain,Skirmish.Step);
                    w.pinned=Laws.HeldDown(w.strain,w.pinned);
                    var at=house.PortOrigin(p.Post);
                    float height=w.pinned ? Skirmish.DuckedHeight : house.PortHeight(p.Post);
                    var point=at.World(game.Map.SightBase(at,house)+p.FloorHeight+height);
                    foreach (var shot in game.Shots)
                    {
                        if (shot.Tick!=game.Ticks || shot.Side!=squad.Side) continue;
                        var line=shot.Impact-shot.Muzzle;
                        float d=Laws.MissSquared(shot.Muzzle,line,Mathf.Max(.0001f,line.sqrMagnitude),point,out var near);
                        if (d>=Laws.PassRadius*Laws.PassRadius || Mathf.Abs(near.y-point.y)>Skirmish.FloorTolerance ||
                            shot.WallId!=house.Id && !game.Map.PressureReaches(near,point)) continue;
                        float dose=Laws.PassStrain(Mathf.Sqrt(d),w.pinned)*Laws.ExposedShare(Stance.Stand,true);
                        w.strain=Laws.AddStrain(w.strain,dose,w.pinned);
                        w.pinned=Laws.HeldDown(w.strain,w.pinned);
                        // Passes that press him put him down until what is left no longer does, and one within a metre keeps
                        // him there for the refresh interval. The start of a burst also puts down whoever aims at nobody. That is left out.
                        if (w.strain>Laws.Pressure && Laws.PassStrain(Mathf.Sqrt(d),w.pinned)>=Laws.Startle)
                            w.until=Mathf.Max(w.until,game.Ticks+Person.RiseTicks+Mathf.CeilToInt(Laws.PressedSeconds(w.strain)*Production.TicksPerSecond));
                        if (d<=1 && (w.pinned || game.Ticks<w.until)) w.until=Mathf.Max(w.until,game.Ticks+Laws.RefreshSeconds*Production.TicksPerSecond);
                    }
                    if (i<100) continue;
                    if (w.pinned || game.Ticks<w.until) ++expected;
                    ++open;
                    if (p.Pinned || p.Ducked) ++pinned;
                }
            }
            Require(open>0 && expected>0,"no rounds reached an occupied front window");
            return (game,squad,pinned/(float)open,expected/open);
        }

        // One order lasts a whole attack, reaches men behind windows, and leaves the squad able to fight on.
        static void Standing(Vale flat)
        {
            var start=new Vector2(325.5f,420.5f);
            var (game,squad,down,expected)=HouseUnderFire(flat,start);
            const int places=12;
            float sum=down-expected, squares=sum*sum;
            for (int i=1;i<places;i++)
            {
                var sample=HouseUnderFire(flat,start+new Vector2(i%4*7.3f,i/4*5.7f));
                float diff=sample.down-sample.expected;
                sum+=diff;
                squares+=diff*diff;
            }
            // Houses are the independent samples. Adjacent ticks at the same window are not.
            float mean=sum/places, error=Mathf.Sqrt(Mathf.Max(0,squares/places-mean*mean)/(places-1));
            Require(mean>=-3*error,$"front windows down {mean:P1} relative to prediction (standard error {error:P1})");
            Require(squad.SuppressArea.HasValue,"the order ran out during the attack");
            // The squad halts in a cluster. Nobody may stay behind a comrade's back.
            foreach (var p in squad.People)
                Require(game.Ticks-p.LastSuppression<200,$"soldier {p.Slot} never got a lane at {p.Position-start}");

            var flanker=game.StageCheck(-1,Role.Line,start-Vector2.right*7);
            game.Tick();
            bool turned=false;
            game.AdvanceUntil(60,()=>turned,()=>turned=Array.Exists(squad.People,p=>p.Target?.Team==flanker));
            Require(turned && squad.SuppressArea.HasValue,"nobody turned on an enemy at arm's length");
            int departure=game.Ticks;
            foreach (var p in flanker.People) p.Put(start+Vector2.up*300);
            for (int i=0;i<6000 && squad.SuppressArea.HasValue;i++)
            {
                game.Tick();
                // A burst at a man he sees is aimed fire, and for that he has every round.
                foreach (var p in squad.People)
                    Require(p.LastSuppression!=game.Ticks || p.Target!=null || p.Ammo>=p.LoadLimit/3,
                        $"area fire went into the last third, {p.Ammo} rounds left");
            }
            Require(Array.Exists(squad.People,p=>p.LastSuppression>departure),"nobody resumed area fire after the flanker left");
            Require(!squad.SuppressArea.HasValue,"the order outlived the ammunition for it");
        }

        static void HullReports()
        {
            var game=CheckTerrain.Flat().Duel();
            var desk=game.Desk(1);
            var at=new Vector2(325.5f,420.5f);
            var from=at+Vector2.up*35;
            var hull=game.StageCheck(1,Role.Tank,at).Leader;
            hull.Position=at;
            hull.Facing=Vector2.right;
            var tank=desk.Units[hull.Team.Id];
            var survey=new Battlefield.SurveyMask(game.Map);
            survey.Refresh(game.Armies,1);
            var road=new KnownFire(game.Map,game.Company,desk,game.Company,game.Rival);
            void Report(Person enemy)
            {
                desk.Contacts.Clear();
                desk.Receive(new Sighting(enemy,game.Ticks,"Check"),game.Ticks);
            }
            int Warning() => game.ReportedFire(tank,at,tank.Stats.Eye,false,survey);
            int Cost() => road.For(tank.Stats,tank.Equipment,0,0,default,at,at+Vector2.right*10,unit:tank.Id)?.Pace((int)at.x,(int)at.y,1,0) ?? 100;
            var rise=hull.CrewPositions;
            hull.CrewPositions=0;
            tank.People[0]=new PersonReport(hull,game.Ticks);
            var squad=game.StageCheck(-1,Role.Line,from);
            Report(squad.Leader);
            Require(!squad.Leader.CanFireAt(hull) && Warning()==0 && Cost()==100,"a rifle squad reported a launcher");
            var carrier=Array.Find(game.StageCheck(-1,Role.AntiArmor,from).People,p=>p.Launcher);
            Report(carrier);
            int loaded=Cost();
            Require(carrier.CanFireAt(hull) && Warning()==1 && loaded>100,"AT team missed on a clear road");
            carrier.Ammo=0;
            Require(Warning()==1 && Cost()==loaded,"the desk read unseen ammunition");
            var belt=game.StageCheck(-1,Role.Guard,from).Leader;
            Report(belt);
            Require(!belt.CanFireAt(hull) && Warning()==0 && Cost()==100,"a closed hatch drew small arms");
            hull.CrewPositions=rise;
            Require(belt.CanFireAt(hull) && Warning()==0 && Cost()==100,"an unreported hatch change reached the desk");
            var shut=Skirmish.LanHash.Start;
            shut.Status(tank.Reports[0]);
            tank.People[0]=new PersonReport(hull,game.Ticks);
            var open=Skirmish.LanHash.Start;
            open.Status(tank.Reports[0]);
            Require(shut.Value!=open.Value,"the roll call lost the hatch position");
            Require(tank.Reports[0].OpenArea(tank.Vehicle,at,from)==hull.OpenArea(from) &&
                Warning()==1 && Cost()>100,"a reported open seat was safe");
            game.Map.Raise((at+from)/2,at);
            int before=road.Traced;
            Require(Cost()==100 && road.Traced>before,"the new house did not screen the crew");
            int screened=road.Traced;
            Require(Cost()==100 && road.Traced==screened,"traced the same blocked crew sight line twice");
            belt.Put(from+Vector2.right*24);
            Report(belt);
            Require(Cost()>100,"the old house still screened the crew from a different angle");
            var pilot=game.StageCheck(-1,Role.Apache,from).Leader;
            Report(pilot);
            Require(!pilot.CanFireAt(hull) && Warning()==0 && Cost()==100,"a landed helicopter covered the road");
        }

        static (Skirmish game,Structure house) Farm(Vale flat)
        {
            var game=flat.Duel();
            var center=new Vector2(325.5f,420.5f);
            return (game,game.Map.Raise(center,center-Vector2.up*12));
        }

        static void Enter(Skirmish game,Section squad,Structure house)
        {
            var unit=game.Desk(squad.Side).Units[squad.Id];
            unit.Busy=false;
            Require(game.Garrison(unit,house),$"the squad refused the {house.Model}");
        }

        static Section Send(Skirmish game,int side,Structure house,Vector2 from)
        {
            var squad=game.StageCheck(side,Role.Line,from);
            Enter(game,squad,house);
            return squad;
        }

        // A squad at the windows of a house, which may have been told to hold its fire.
        static Section Man(Skirmish game,int side,Structure house,bool quiet=false)
        {
            var squad=Send(game,side,house,house.Center-Vector2.up*13);
            if (quiet) squad.DirectFire(game.Ticks,hold:true);
            Settle(game,squad);
            return squad;
        }

        static void Settle(Skirmish game,Section squad)
        {
            Require(game.AdvanceUntil(700,()=>!Array.Exists(squad.People,p=>!p.AtPost)) &&
                Array.TrueForAll(squad.People,p=>p.AtPost),"the squad never manned the house");
        }

        // A held house is stormed from both sides of its door: force it, throw a grenade in, and go in together behind it.
        static void Storming(Vale flat)
        {
            var (game,house)=Farm(flat);
            var hosts=Man(game,-1,house,quiet:true);
            // Two of them are left, so that the squad outside is the stronger one by far.
            for (int i=2;i<hosts.People.Length;i++) while (hosts.People[i].Mobile) hosts.People[i].Wound(true,game.Ticks);
            var guests=Send(game,1,house,house.Center-Vector2.up*16);
            int contested=-1, forced=-1, thrown=0, burst=-1, entered=-1, met=0;
            var hurt=new int[guests.People.Length];
            var sill=new int[guests.People.Length];
            var inLine=new bool[guests.People.Length];
            var places=new Vector2?[guests.People.Length];
            for (int i=0;i<1600 && house.Side!=1;i++)
            {
                // Out in the open one of them could throw at a window. Here the door is what counts.
                if (contested<0) foreach (var p in guests.People) p.NextThrow=game.Ticks+2;
                game.Tick();
                foreach (var p in guests.People)
                {
                    bool bang=game.AllGrenades.Exists(g=>g.Side==1 && g.Explosion==game.Ticks);
                    Require(!bang || p.Injuries==hurt[p.Slot],$"their own grenade hit a man at {house.ToLocal(p.Position)}");
                    hurt[p.Slot]=p.Injuries;
                }
                if (contested<0 && house.Contested) contested=game.Ticks;
                if (forced<0 && !house.DoorRemains) (forced,met)=(game.Ticks,Array.FindAll(hosts.People,p=>p.Inside && p.Mobile).Length);
                foreach (var p in guests.People)
                {
                    // One pushed in front of the opening, or throwing himself past it, is out of the way at his next step.
                    // Only the next two step up to it once they go in.
                    bool stands=p.Building==house && !p.Inside && !p.Walking && game.Ticks>=p.DiveUntil && house.Contested &&
                        !house.Raid.Open(game.Ticks+Skirmish.RunUp) && p.WaitingAtDoor(game.Map) && house.InLine(p.Position);
                    Require(!stands || !inLine[p.Slot],$"waits in line with the opening at {house.ToLocal(p.Position)}");
                    inLine[p.Slot]=stands;
                    sill[p.Slot]=p.Inside && p.Mobile && (p.Position-house.Doorway).sqrMagnitude<.25f ? sill[p.Slot]+1 : 0;
                    Require(sill[p.Slot]<=1.5f*Production.TicksPerSecond,"stopped in the doorway");
                    if (house.Raid is not { Go:>0 } raid || game.Ticks+Skirmish.RunUp>=raid.Go || p.Walking && p.Duty!=Duty.Moving) places[p.Slot]=null;
                    Require(places[p.Slot] is not { } place || p.Goal==place,
                        $"changed places at the door, from {house.ToLocal(places[p.Slot] ?? default)} to {house.ToLocal(p.Goal)}, with a grenade in there");
                }
                if (entered<0 && Array.Exists(guests.People,p=>p.Inside)) entered=game.Ticks;
                foreach (var round in game.AllGrenades)
                {
                    if (round.Tick!=game.Ticks) continue;
                    ++thrown;
                    if (entered<0)
                    {
                        burst=round.Explosion;
                        foreach (var p in guests.People)
                            places[p.Slot]=p.Building==house && p.WaitingAtDoor(game.Map) && !p.Walking && !house.InLine(p.Position) ? p.Goal : null;
                    }
                    Require(round.Side==1 && house.Contains(round.Landing.Ground()),$"a grenade came down at {house.ToLocal(round.Landing.Ground())}");
                }
            }
            Require(forced-contested>=20 && house.DoorHangs && thrown>0 && house.Side==1 && Array.TrueForAll(hosts.People,p=>!p.Mobile),
                $"contested {contested}, open {forced}, {thrown} grenades, first in at {entered}, held by {house.Side}, contested {house.Contested}, " +
                $"{Array.FindAll(guests.People,p=>p.Mobile).Length} against {Array.FindAll(hosts.People,p=>p.Mobile).Length}, guests {string.Join(" ",Array.ConvertAll(guests.People,p=>$"{house.ToLocal(p.Position)}{p.Duty}{(p.Inside ? "in" : "")}{p.Lift:0.0}"))}, reply {guests.Reply}");
            Require(entered>=forced && entered-burst<=2*Production.TicksPerSecond && met>0,
                $"grenade went off at {burst}, first man in at {entered}, {met} able to meet them when the door gave way");
            game.AdvanceTicks(700);
            Require(house.DoorRemains,"the new occupants left the door open");

            // A dressing comes out of the squad's load as well, so the wounded come first.
            Require(game.Wait(()=>Array.TrueForAll(guests.People,p=>!p.Mobile || p.Health==Condition.Fit),60),"the wounded were never dressed");
            // Grenades come back with a delivery. The squad's own load has none.
            var thrower=guests.Leader;
            foreach (var p in guests.People) (p.Ammo,p.Grenades)=(p.LoadLimit,2);
            (thrower.Grenades,guests.Reserve)=(0,guests.Capacity/2);
            game.AdvanceTicks(40);
            Require(thrower.Grenades==0 && guests.Reserve==guests.Capacity/2,"grenades came out of the squad's own load");
            game.StageCheck(1,Role.Hauler,house.Door-Vector2.up*5);
            game.AdvanceTicks(80);
            Require(thrower.Grenades==2,$"{thrower.Grenades} grenades beside a loaded truck");

            // Told to hold fire, a squad forces the door and goes in, but neither throws nor shoots before it is face to face
            // with somebody.
            (game,house)=Farm(flat);
            hosts=Man(game,-1,house,quiet:true);
            guests=Send(game,1,house,house.Center-Vector2.up*16);
            guests.DirectFire(game.Ticks,hold:true);
            game.AdvanceUntil(600,()=>!house.DoorRemains);
            var hash=game.LanFingerprint();
            ++house.Raid.Thrown;
            Require(!house.DoorRemains && game.LanFingerprint()!=hash,"the door stayed shut or its state is missing from the hash");
            // Somebody who would run past the opening before it goes off keeps it in the hand. One who comes too late for it doesn't.
            var middle=house.ToWorld(new Vector2(0,-1)).World(game.Map.Natural(house.Center)+house.Floor+Grenade.Radius);
            var laid=new Grenade(middle,middle,0,game.Ticks);
            var runner=game.StageCheck(1,Role.Line,house.Door-Vector2.right*40).Leader;
            foreach (var p in runner.Team.People) p.Put(house.Door-Vector2.right*(60+2*p.Slot));
            var stood=Array.ConvertAll(guests.People,p=>p.Position);
            foreach (var p in guests.People) p.Position=house.Door-Vector2.up*(60+2*p.Slot);
            bool Passing(float from,float to)
            {
                runner.Position=runner.Previous=house.Door+Vector2.right*from;
                // Whoever knows of the enemy in there walks behind the house.
                game.Desk(1).Contacts.Clear();
                Require(runner.Accept(game.Map,house.Door+Vector2.right*to,++runner.Team.LastOrder),"the runner refused his way");
                return game.Endangers(laid,house,1);
            }
            Require(!Passing(-9,-20) && Passing(-9,9) && !Passing(-45,9),"weighed a comrade's way past the opening wrongly");
            foreach (var p in guests.People) p.Position=stood[p.Slot];
            foreach (var p in runner.Team.People) p.Put(house.Door-Vector2.right*(60+2*p.Slot));
            --house.Raid.Thrown;
            for (int i=0;i<400 && !Array.Exists(guests.People,p=>p.Inside);i++)
            {
                // Stores nearby may top them up meanwhile. Whoever fires at a man he meets may be hit himself in that tick.
                var loads=Array.ConvertAll(guests.People,p=>(p.Ammo,met:p.Target!=null && p.Meets(p.Target)));
                game.Tick();
                Require(Array.TrueForAll(guests.People,p=>p.Grenades==2 && (p.Ammo>=loads[p.Slot].Ammo || loads[p.Slot].met || p.Target!=null && p.Meets(p.Target))),
                    "a squad on hold fire threw or fired into the house");
            }
            Require(Array.Exists(guests.People,p=>p.Inside),"a squad on hold fire stayed outside the open door");
        }

        // A squad told to take the house leaves the throwing to its man at the door. Anybody else throws in at a window, or not at all.
        static void ThrowingIn(Vale flat)
        {
            int thrown=0, refused=0;
            foreach (bool ordered in new[]{true,false})
                for (int side=-1;side<=1;side++)
                {
                    var (game,house)=Farm(flat);
                    var hosts=Man(game,-1,house,quiet:true);
                    var from=house.Center+new Vector2(-1.2f+side*3,-16.8f);
                    var squad=game.StageQuiet(1,Role.Line,from);
                    if (ordered)
                    {
                        Enter(game,squad,house);
                        game.AdvanceUntil(100,()=>squad.Garrison==house);
                    }
                    var p=squad.Leader;
                    foreach (var target in hosts.People)
                        for (int i=0;i<30 && target.Inside && target.Mobile;i++)
                        {
                            p.Position=p.Previous=from;
                            p.Grenades=2;
                            int before=game.AllGrenades.Count;
                            if (game.TryThrow(p,target))
                            {
                                ++thrown;
                                var round=game.AllGrenades[^1];
                                Require(!ordered,"a man waiting for the word to go in threw at a window");
                                Require(house.Contains(round.Landing.Ground()),$"a grenade for a man in a room came down at {house.ToLocal(round.Landing.Ground())}");
                                while (game.AllGrenades.Count>before) game.Tick();
                            }
                            else { ++refused; game.Tick(); }
                        }
                }
            Require(thrown>0,$"nobody threw in at a window, {refused} refused");
        }

        // The places under the pointer are the ones the men take. Asking changes nothing and gives nothing away.
        static void Previewing(Vale flat)
        {
            var (game,house)=Farm(flat);
            var (squad,unit)=game.Stage(1,Role.Line,house.Center-Vector2.up*50);
            unit.Busy=false;
            squad.DirectFire(game.Ticks,hold:true);
            var bags=squad.Position-Vector2.right*35;
            game.Map.Fence(Works.Sandbags,bags-Vector2.up*5,bags+Vector2.up*5);
            var places=new List<Place>();
            var threats=new List<Sighting>();
            string Answer() => string.Join(" ",places.ConvertAll(p=>$"{p.Slot}:{p.At}:{p.Kind}:{p.Post}:{p.Shields}"));
            string Ask(Func<bool> ask)
            {
                var hash=game.LanFingerprint();
                Require(ask(),"no answer for a valid order");
                string first=Answer();
                Require(ask() && Answer()==first && game.LanFingerprint()==hash,"asking for the places changed something");
                return first;
            }
            void Obeyed(string what,Func<bool> ask,Func<bool> order,Func<Person,Place,bool> same)
            {
                for (int i=0;i<900 && (i<60 || unit.ActiveOrder || Array.Exists(squad.People,p=>p.Walking));i++) game.Tick();
                string answer=Ask(ask);
                Require(places.Count==squad.People.Length && order(),$"{what}: {places.Count} places or refused");
                game.AdvanceUntil(120,()=>!Array.Exists(squad.People,p=>p.LastOrder<unit.Issued));
                foreach (var place in places)
                    Require(same(squad.People[place.Slot],place),$"{what}: man {place.Slot} went elsewhere than shown, {answer}");
            }
            bool Moves(Vector2 at,Vector2 arrival=default) => game.PlacesAt(unit,at,places,threats,arrival);
            bool Near(Person p,Place place) => (p.MarchGoal-place.At).sqrMagnitude<.6f*.6f;
            var open=squad.Position+Vector2.right*30;
            Obeyed("open ground",()=>Moves(open),()=>game.Move(unit,open),Near);
            Require(places.TrueForAll(p=>p.Kind==PlaceKind.Open && p.Shields==0),"cover on a bare field: "+Answer());
            Obeyed("a line",()=>Moves(open-Vector2.up*20,Vector2.up),()=>game.Move(unit,open-Vector2.up*20,arrival:Vector2.up),Near);
            Obeyed("the wall",()=>Moves(bags),()=>game.Move(unit,bags),Near);
            Require(places.FindAll(p=>p.Kind==PlaceKind.Wall).Count>=5,"nobody at the bags: "+Answer());
            Obeyed("a house",()=>game.PlacesIn(unit,house,places,threats),()=>game.Garrison(unit,house),(p,place)=>p.Post==place.Post);
            Settle(game,squad);

            // Nobody has seen these yet, neither the squad beyond the bags nor the truck on the spot.
            string before=Ask(()=>Moves(bags));
            var foe=game.StageCheck(-1,Role.Line,bags-Vector2.right*40);
            game.StageCheck(-1,Role.Hauler,bags+Vector2.right*2);
            Require(Ask(()=>Moves(bags))==before && threats.Count==0,"the places gave an unseen enemy away");
            var survey=new Battlefield.SurveyMask(game.Map);
            survey.Refresh(game.Armies,game.Viewer);
            var test=foe.Position-Vector2.right*20;
            int Incoming() => game.ReportedFire(unit,test,unit.Stats.Eye,false,survey);
            Require(Incoming()==0,"an unreported rifle appeared on the forecast");
            int revision=game.PlacesRevision(unit);
            game.Desk(1).Receive(new Sighting(foe.Leader,game.Ticks,"Check"),game.Ticks);
            Require(Incoming()==1,"the reported rifle was missing");
            var position=foe.Leader.Position;
            foe.Leader.Position=test+Vector2.right*300;
            Require(Incoming()==1,"a hidden movement removed the threat");
            foe.Leader.Position=position;
            Ask(()=>Moves(bags));
            Require(threats.Count==1 && threats[0].Key==foe.Leader.Key && places.FindAll(p=>p.Kind==PlaceKind.Wall).TrueForAll(p=>p.Shields==1),
                $"{threats.Count} reported, bags in between, {Answer()}");
            Ask(()=>game.PlacesIn(unit,house,places,threats));
            Require(threats.Count==1 && places.TrueForAll(p=>p.Shields==1),"walls without protection: "+Answer());
            game.AdvanceTicks(10);
            Require(game.PlacesRevision(unit)!=revision,"the places never have to be asked for again");
        }

        // Compare against the real lookout at every forecast place, including both
        // ends of the range and every storey. The observations must not issue an order.
        static void ReportedLines(Vale flat)
        {
            var (game,house)=Farm(flat);
            var south=house.Center-Vector2.up*25;
            var north=house.Center+Vector2.up*25;
            var (infantry,unit)=game.Stage(1,Role.Line,south);
            var flight=game.Groups[game.StageCheck(1,Role.BlackHawk,south-Vector2.up*60).Id];
            var survey=new Battlefield.SurveyMask(game.Map);
            survey.Refresh(game.Armies,1);
            var scout=new Look.Preview(game.Map,survey,unit,new Place(0,south,PlaceKind.Open,-1,0),null,Vector2.up);
            var squad=game.StageCheck(-1,Role.Line,north);
            var rifle=new Sighting(squad.Leader,game.Ticks,"Check");
            game.Desk(1).Receive(rifle,game.Ticks);
            Require(scout.Sight(rifle,out var blocker)==Look.Obstruction.Building && blocker==house,
                "the house between the report and the proposed place was not named");
            Require(game.ReportedFire(unit,south,unit.Stats.Eye,false,survey)==0,"a rifle threatened through the house");
            var hull=game.StageCheck(1,Role.Tank,south-Vector2.right*25).Leader;
            var tank=game.Groups[hull.Team.Id];
            // The escort can threaten an exposed crewman without revealing the launcher.
            hull.CrewPositions=0;
            tank.People[0]=new PersonReport(hull,game.Ticks);
            int Road() => game.ReportedFire(tank,north+Vector2.right*35,tank.Stats.Eye,false,survey);
            var team=game.StageCheck(-1,Role.AntiArmor,north);
            game.Desk(1).Receive(new Sighting(team.People[2],game.Ticks,"Check"),game.Ticks);
            Require(Road()==0,"a rifle or escort revealed an unseen launcher");
            game.Desk(1).Receive(new Sighting(team.Leader,game.Ticks,"Check"),game.Ticks);
            Require(Road()==1,"observed AT gunner missing on the road");
            team.Leader.Ammo=0;
            Require(Road()==1,"the forecast read the enemy's remaining rounds");
            var near=north+Vector2.up*35;
            Require(game.ReportedFire(flight,near,10,true,survey)==0,"an ordinary rifle tracked an aircraft");
            var carrier=game.StageCheck(-1,Role.IFV,north+Vector2.right*10);
            game.Desk(1).Receive(new Sighting(carrier.Leader,game.Ticks,"Check"),game.Ticks);
            var reports=new List<Sighting>();
            Require(game.ReportedFire(flight,near,10,true,survey,reports)==1 && reports[0].Key==carrier.Leader.Key,
                "the reported carrier did not cover the flight");
            Require(game.ReportedFire(flight,south-Vector2.up*500,10,true,survey,reports)==0 && reports.Count==0,
                "a flight kept a previous threat outside the district");
            var air=game.StageCheck(-1,Role.AirDefense,north-Vector2.right*8);
            var escort=air.People[1];
            game.Desk(1).Receive(new Sighting(escort,game.Ticks,"Check"),game.Ticks);
            Require(game.ReportedFire(flight,near,10,true,survey)==1,"the rifle escort gave away an unseen launcher");
            game.Desk(1).Receive(new Sighting(air.People[0],game.Ticks,"Check"),game.Ticks);
            Require(game.ReportedFire(flight,near,10,true,survey,reports)==2 &&
                reports.Exists(r=>r.Key==air.People[0].Key),"the reported launcher did not cover the flight");
            game.ReportedFire(unit,near,unit.Stats.Eye,false,survey,reports);
            Require(reports.Exists(r=>r.Key==escort.Key) && !reports.Exists(r=>r.Key==air.People[0].Key),
                "the rifle and launcher did not keep their own target classes");
        }

        static void SightPreview(District district)
        {
            var game=Vale.Load(district).Duel(seed:17);
            var map=game.Map;
            var survey=new Battlefield.SurveyMask(map);
            survey.Refresh(game.Armies,game.Viewer);
            var places=new List<Place>();
            var cover=new List<Sighting>();
            var squad=game.StageCheck(1,Role.Line,game.Own.Yard);
            var tank=game.StageCheck(1,Role.Tank,game.Own.Yard);
            int open=0,closed=0;
            void Compare(Section team,Vector2 at,Structure house=null)
            {
                var unit=game.Groups[team.Id];
                unit.Busy=false;
                int traces=map.SightTraces;
                var hash=game.LanFingerprint();
                Require(game.SightPlaces(unit,at,house,places,cover,survey) && places.Count>0,$"{district} no places at {at}");
                var facing=(at-unit.Position).normalized;
                var forecast=new Look.Preview[places.Count];
                for (int i=0;i<places.Count;i++)
                    forecast[i]=new Look.Preview(map,survey,unit,places[i],house,facing);
                var answers=new bool[places.Count,16];
                Vector2 Target(int i,int j) => map.Size.Clamp(forecast[i].Eye+
                    Person.Rotate(Vector2.right,j*137.5f)*(forecast[i].Radius*(j+1)/15));
                for (int i=0;i<places.Count;i++)
                for (int j=0;j<16;j++)
                    answers[i,j]=forecast[i].Sight(Target(i,j),out _)==Look.Obstruction.Clear;
                Require(map.SightTraces==traces && hash==game.LanFingerprint(),"sight preview entered live sight or changed the match");
                int tick=0;
                for (int i=0;i<places.Count;i++)
                {
                    var spot=places[i];
                    var p=team.People[spot.Slot];
                    p.Facing=facing;
                    p.Position=p.Previous=spot.Post<0 ? spot.At : house.Door;
                    if (spot.Post>=0)
                    {
                        Require(p.Hold(map,house,1) && p.Post==spot.Post,"preview disagrees with reservation");
                        for (int t=0;t<900 && !p.AtPost;t++) p.Step(map,++tick);
                        Require(p.AtPost,"lookout never arrived in "+house.Name);
                    }
                    var real=new Look(p,tick,true);
                    for (int j=0;j<16;j++)
                    {
                        var point=Target(i,j);
                        bool seen=real.Sees(map,point,Profile.Roster[(int)Role.Line].Eye);
                        Require(seen==answers[i,j],$"{district} at {spot.At}, post {spot.Post}, target {point}, saw {seen}");
                        if (seen) open++; else closed++;
                    }
                }
            }
            int ground=0,windows=0;
            for (int i=1;ground<180 && i<500;i++)
            {
                var team=ground%2==0 ? squad : tank;
                var point=new Vector2(40+i*97%(map.Width-80),40+i*167%(map.Height-80));
                if (!map.Routes.Free(point,team.Stats.Travel)) continue;
                Compare(team,point);
                ground++;
            }
            foreach (var house in game.Structures)
            {
                if (!house.Holdable || !house.TwoStorey || house.Capacity<6 || house.Inside!=0) continue;
                Compare(game.StageCheck(1,Role.Line,house.Door),house.Center,house);
                if (++windows==20) break;
            }
            Require(ground+windows==200 && open>0 && closed>0,$"{district}: {ground} ground, {windows} houses, {open} clear, {closed} blocked");
        }

        // A squad holds the house or the trench, rifles stand before its door and the machine guns still out of reach behind them.
        // Its leader is reported in there. An abandoned trench is empty before any of them can see it.
        static (Skirmish game,IStrongpoint target,List<Group> attackers,Section rifles,Section guns,Section hosts) Held(Vale flat,int side,bool dug=false,float back=45,
            bool abandoned=false,Vector2? cover=null,float half=10,int seed=0)
        {
            var (game,house)=dug ? (flat.Duel(seed:seed),null) : Farm(flat);
            var center=new Vector2(325.5f,420.5f);
            if (dug) game.Map.Excavate(center-Vector2.right*half,center+Vector2.right*half,-side);
            var hosts=dug ? game.StageQuiet(-side,Role.Line,center) : Man(game,-side,house,quiet:true);
            if (dug)
            {
                foreach (var p in hosts.People) p.Put(center+Vector2.right*(1.5f*p.Slot-3.7f));
                game.AdvanceTicks(20);
                Require(Array.TrueForAll(hosts.People,p=>p.InTrench),"nobody holds the trench");
            }
            IStrongpoint target=dug ? game.TrenchAt(center) : house;
            var last=new Sighting(hosts.Leader,game.Ticks,"Check");
            if (abandoned)
                foreach (var p in hosts.People)
                {
                    p.Put(center+Vector2.up*150);
                    // Whoever falls on his way somewhere would still be reported as on the move.
                    Require(p.Accept(game.Map,p.Position,hosts.LastOrder) && !p.Walking,"can't stand still");
                    p.Health=Condition.Dead;
                }
            var attackers=new List<Group>();
            Section Add(Role role,Vector2 at)
            {
                var squad=game.StageCheck(side,role,center+at);
                attackers.Add(game.Desk(side).Units[squad.Id]);
                attackers[^1].Busy=false;
                squad.NextReport=game.Ticks+1;
                return squad;
            }
            var rifles=Add(Role.Line,new Vector2(0,-back));
            var guns=Add(Role.Guard,cover ?? new Vector2(30,-125));
            Require(!game.PlanAssault(attackers,target,new AssaultPlan()),"planned an attack on a garrison nobody has reported");
            game.AdvanceTicks(80);
            game.Desk(side).Receive(abandoned ? last : new Sighting(hosts.Leader,game.Ticks,"Check"),game.Ticks);
            return (game,target,attackers,rifles,guns,hosts);
        }

        // On the floor of a trench, standing or on the way along it.
        static bool InCut(Skirmish game,Person p) => game.Map.CutWeight(p.Position)>=Battlefield.TrenchFloor;

        // Half of those reported at a place that looks this way are held down: really, or as the attackers reckon it.
        static bool HeldDown(Skirmish game,IStrongpoint target,Section hosts,Vector2 from,out int known,AssaultPlan reckoned=null)
        {
            int down=known=0;
            foreach (var p in hosts.People)
            {
                int place=game.Desk(-hosts.Side).Contacts.TryGetValue(p.Key,out var seen) ? target.PlaceOf(seen) : -1;
                if (place<0 || !target.Faces(place,from)) continue;
                ++known;
                if (reckoned!=null ? reckoned.Pressure[place].pinned : p.Pinned || !p.Mobile) ++down;
            }
            return known>0 && down*2>=known;
        }

        static void Report(Skirmish game,Section squad)
        {
            foreach (var p in squad.People) game.Desk(squad.Side).Units[squad.Id].People[p.Slot]=new PersonReport(p,game.Ticks);
        }

        // How the fight inside a house goes is another question. Here they win it once the first of them is in.
        static void WinInside(Skirmish game,IStrongpoint target,Section hosts)
        {
            if (target is not Structure { Contested:true } house || house.Raid.Inside==0) return;
            foreach (var p in hosts.People) while (p.Mobile) p.Wound(true,game.Ticks);
        }

        static void ScreenedDoor(Vale flat)
        {
            var (game,target,teams,_,_,_)=Held(flat,1);
            var door=((Structure)target).Door;
            var routes=game.Map.Routes;
            for (int x=-20;x<=20;x++) routes.Block(door+new Vector2(x,-3),.8f,Travel.Foot);
            var plan=new AssaultPlan();
            uint before=game.LanFingerprint();
            Require(!routes.OpenSegment(teams[0].Position,door,Travel.Foot) && game.PlanAssault(teams,target,plan) &&
                routes.OpenSegment(plan.StepOff,door,Travel.Foot) && game.LanFingerprint()==before,
                "could not preview the last leg around a courtyard wall");
            routes.Block(door,3,Travel.Foot);
            Require(!game.PlanAssault(teams,target,plan),"planned a run through a sealed door");
        }

        // A manual suppress-then-enter gets the same crossing as a combined order, but the gun stays independent.
        static void CoveredDoor(Vale flat)
        {
            var (game,target,teams,rifles,guns,_)=Held(flat,1,back:26,cover:new Vector2(32,-40));
            var house=(Structure)target;
            var enter=new BattleOrder(Request.Garrison,teams[0]) { House=house };
            Require(game.SuppressAreaOrder(teams[1],house.Center,true)==null &&
                game.AdvanceUntil(200,()=>Array.Exists(guns.People,p=>p.LastSuppression>=0)),"cover never opened fire");
            Require(enter.Apply(game).Ok && game.AdvanceUntil(100,()=>rifles.Garrison==house) &&
                rifles.Accepted.Covered && rifles.Accepted.Entry==house.Door && teams[0].Assault?.Step==AssaultStep.Running,
                "the entry order ignored fire on this house");
            Require(new BattleOrder(Request.Hold,teams[0]).Apply(game).Ok && teams[0].Assault==null &&
                guns.SuppressArea?.house==house,"halting the run cancelled the independent fire order");
            guns.DirectFire(game.Ticks,hold:true);
            Require(game.AdvanceUntil(100,()=>!rifles.AwaitingOrder(teams[0])) && enter.Apply(game).Ok &&
                game.AdvanceUntil(100,()=>rifles.Garrison==house) && !rifles.Accepted.Covered && teams[0].Assault==null,
                "counted cover after the guns were told to stop");
        }

        static void QuietApproach()
        {
            var (game,house)=Farm(CheckTerrain.Flat());
            var hosts=Man(game,-1,house,quiet:true);
            var (team,unit)=game.Stage(1,Role.Line,house.Center-Vector2.right*60);
            team.HoldFire=true;
            game.AdvanceSeconds(4);
            game.Headquarters.Receive(new Sighting(hosts.Leader,game.Ticks,"Check"),game.Ticks);
            var units=new List<Group>{unit};
            Require(game.AssaultOrder(units,house)==null,"quiet house assault refused");
            var plan=unit.Assault;
            game.AdvanceSeconds(1);
            foreach (var change in new[]{new BattleOrder(Request.Posture,unit,(int)Stance.Crouch),
                new BattleOrder(Request.Tempo,value:(int)Tempo.Quiet){Teams=units},new BattleOrder(Request.Suppress){Teams=units}})
                Require(change.Apply(game).Ok && unit.Assault==plan,$"{change.Kind} interrupted the assault");
            // A late approach is still a march, even with defenders in sight.
            plan.Until=game.Ticks;
            Require(game.AdvanceUntil(120*Production.TicksPerSecond,()=>plan.Step==AssaultStep.Running,
                ()=>Require(team.PausedFor!=OrderPause.Storm && unit.Assault==plan,
                    $"stopped at {team.Position}, {plan.Step}, {team.PausedFor}, {team.LastReceived}/{plan.Serial} {team.Response}")),
                $"never reached the door from {team.Position}, still {plan.Step}");
        }

        static void HouseArrow()
        {
            var (game,house,teams,_,_,_)=Held(CheckTerrain.Flat(),1);
            var tank=game.StageCheck(1,Role.Tank,house.Center+new Vector2(-40,-70));
            teams.Add(game.Desk(1).Units[tank.Id]);
            var shown=new AssaultPlan();
            uint before=game.LanFingerprint();
            var front=new Vector2(1,1).normalized;
            Require(game.PlanStorm(teams,house,front,shown)!=null,"no plan for the left approach");
            var left=shown.StepOff;
            front.x=-front.x;
            var reserve=game.PlanStorm(teams,house,front,shown);
            Require(reserve!=null && shown.StepOff.x>left.x && shown.Supports.Count>0 &&
                1+shown.Supports.Count+reserve.Count==teams.Count && game.LanFingerprint()==before,
                $"drawing the other approach lost the team or changed the battle, {left} to {shown.StepOff}");
            var order=LanStateChecks.Transfer(game,game,BattleOrder.Attack(teams,house,front));
            Require(order.Apply(game).Ok && shown.Runners.Assault is { } sent && sent.StepOff==shown.StepOff &&
                sent.Smoke==shown.Smoke && sent.Supports.Count==shown.Supports.Count &&
                shown.Supports.TrueForAll(s=>sent.Supports.Exists(t=>s.Unit==t.Unit && s.At==t.At)),
                "the house order changed the approach, smoke or covering positions");
        }

        // One order carries out what the player was shown: cover first, then the run. It works the same for either army.
        static void Attacking(Vale flat,int side)
        {
            var (game,target,attackers,rifles,guns,hosts)=Held(flat,side);
            var house=(Structure)target;
            var plan=new AssaultPlan();
            bool Ask() => game.PlanAssault(attackers,house,plan);
            string Shown() => $"{plan.Runners?.Id} from {plan.StepOff}, smoke {plan.Smoke}, "+
                string.Join(" ",plan.Supports.ConvertAll(c=>$"{c.Unit.Id} at {c.At} {c.Stays}"));
            var hash=game.LanFingerprint();
            Require(Ask() && plan.Runners==attackers[0] && plan.Supports.Count==1 && plan.Supports[0].Unit==attackers[1] &&
                !plan.Supports[0].Stays,"rifles run and machine guns move up to cover, got "+Shown());
            var run=new List<Group>{plan.Runners};
            float alone=game.ForecastStorm(run,house,roof:false).Chance, together=game.ForecastStorm(run,house,roof:false,plan.Supports).Chance;
            Require(together>alone,$"covering fire is worth nothing: {together} with it, {alone} without");
            string shown=Shown();
            Require(Ask() && Shown()==shown && game.LanFingerprint()==hash,"asking for the plan changed something");

            // Empty guns cover nobody and wounded men storm nothing.
            foreach (var p in guns.People) p.Ammo=0;
            Report(game,guns);
            Require(Ask() && plan.Supports.Count==0,"counted on empty machine guns");
            foreach (var p in guns.People) p.Ammo=p.LoadLimit;
            Report(game,guns);
            for (int i=1;i<rifles.People.Length;i++) rifles.People[i].Health=Condition.Injured;
            Report(game,rifles);
            Require(!Ask() || plan.Runners!=attackers[0],"sent the wounded in");
            foreach (var p in rifles.People) p.Health=Condition.Fit;
            Report(game,rifles);

            hash=game.LanFingerprint();
            Require(game.AssaultOrder(attackers,house)==null && attackers[0].Assault is not null &&
                attackers[1].Assault==attackers[0].Assault && game.LanFingerprint()!=hash,"the attack was refused or is missing from the hash");
            plan=attackers[0].Assault;
            Require(Shown()==shown,$"carried out {Shown()}, shown {shown}");
            int covered=-1, away=-1, left=-1, ordered=game.Ticks;
            bool down=false;
            var stood=rifles.Leader.Position;
            for (int i=0;i<3000 && house.Side!=side;i++)
            {
                game.Tick();
                if (covered<0 && plan.Fire!=0)
                {
                    covered=game.Ticks;
                    int there=Array.FindAll(guns.People,p=>(p.Position-plan.Supports[0].At).sqrMagnitude<=10*10).Length;
                    Require(there*2>=guns.People.Length,$"{there} machine gunners in place and their fire already counted");
                }
                WinInside(game,target,hosts);
                if (left>=0)
                {
                    // Whether six men get past the door alive is up to the odds (StormOdds). Once they run, nobody stops them here.
                    foreach (var p in hosts.People) while (p.Mobile) p.Wound(true,game.Ticks);
                    continue;
                }
                // Under the machine guns half of the men reported at the windows over the run really are held down, or out of
                // action. With nobody reported there it takes an opening burst.
                if (covered>=0) down|=HeldDown(game,target,hosts,plan.StepOff,out int known) ||
                    known==0 && game.Ticks-covered>=Laws.OpeningSeconds*Production.TicksPerSecond;
                // Not a step towards the house before that, nor before the run.
                if (away<0 && (rifles.Leader.Position-stood).sqrMagnitude>3*3)
                {
                    away=game.Ticks;
                    Require(down,$"set out at {away}, fire from {covered}, and nobody was held down");
                }
                if (plan.Step!=AssaultStep.Running) continue;
                left=game.Ticks;
                Require(down,$"left cover at {left}, fire from {covered}, and nobody was held down");
            }
            Require(left>0 && house.Side==side,$"ordered {ordered}, covered {covered}, left {left}, now {plan.Step}, held by {house.Side}");
            game.AdvanceTicks(10);
            Require(attackers.TrueForAll(g=>g.Assault==null) && guns.SuppressArea==null,"the attack outlived its house");
            Require(!Ask(),"planned an attack on our own house");
        }

        // On the way to where it forms up a squad weighs every reported gun but those of the place it is to attack.
        static void FormsUp(Vale flat,int side)
        {
            var (game,trench,attackers,rifles,_,_)=Held(flat,side,dug:true,back:110);
            Require(rifles.Leader.Fears(trench.Center)!=null,"nobody fears a held trench, so this shows nothing");
            var plan=new AssaultPlan();
            Require(game.PlanAssault(attackers,trench,plan),"the trench was refused");
            Require(game.Move(plan.Runners,plan.StepOff,arrival:plan.Toward) && rifles.AwaitingOrder(plan.Runners),
                "no ordinary move to the start line on the radio");
            game.Begin(plan);
            Require(plan.Runners.Details.Entry.Equals(plan.Entry),"the pending move swallowed the attack entry");
            int walked=0;
            for (int i=0;i<1200 && plan.Step==AssaultStep.Forming;i++)
            {
                game.Tick();
                if (!rifles.Leader.Walking || rifles.Accepted.Kind!=Intent.Move) continue;
                ++walked;
                Require(rifles.Leader.Fears(rifles.Leader.Goal)==null,"a squad goes round the trench it is to attack");
            }
            Require(walked>0 && plan.Step>AssaultStep.Forming,$"walked {walked} ticks and is still at {plan.Step}");
        }

        // At a trench the squad goes to ground short of it, gets up on the bang of its own grenades and works along to everybody
        // reported there. Without a report it throws nothing and goes in all the same. The machine guns can also fire along the trench.
        // Whether the grenades reached everybody who was still reported able to fight in there.
        static bool Trench(Vale flat,int side,bool abandoned=false,bool along=false,bool late=false,int seed=0)
        {
            var (game,trench,attackers,rifles,guns,hosts)=Held(flat,side,dug:true,abandoned:abandoned,cover:along ? new Vector2(80,-30) : null,seed:seed);
            game.Viewer=side;
            var desk=game.OwnDesk;
            foreach (var p in hosts.People) if (!abandoned) desk.Receive(new Sighting(p,game.Ticks,"Check"),game.Ticks);
            var hash=game.LanFingerprint();
            var plan=new AssaultPlan();
            Require(game.PlanAssault(attackers,trench,plan) && plan.Runners==attackers[0] && plan.Supports.Count==1 &&
                game.LanFingerprint()==hash,"no plan for a held trench, or asking changed something");
            Require(game.AssaultOrder(attackers,trench)==null && game.LanFingerprint()!=hash,"the trench was refused");
            // The one report there was is withdrawn once they are on their way.
            if (abandoned) desk.Contacts.Clear();
            plan=attackers[0].Assault;
            int thrown=0, bang=0, full=0, slack=0;
            bool down=false, aimed=false, quiet=false;
            var gap=new float[rifles.People.Length];
            // Where somebody able to fight was still reported when they got up, and where grenades came down before the first of them was in.
            List<Vector2> held=null;
            var struck=new List<Vector2>();
            bool Within(Person p) => InCut(game,p);
            for (int i=0;i<4000 && attackers[0].Assault!=null;i++)
            {
                foreach (var p in rifles.People)
                {
                    // Only the missing report keeps them from throwing.
                    if (abandoned && plan.Step>=AssaultStep.Grenades) p.Facing=p.PreviousFacing=(plan.Entry-p.Position).normalized;
                    // The bang would come after the word to get up.
                    if (late) p.Grenades=plan.Step==AssaultStep.Running && rifles.LastReceived<plan.Serial && plan.Until-game.Ticks<Grenade.Life ? 1 : 0;
                }
                var known=new List<Sighting>(desk.Contacts.Values);
                game.Tick();
                // Whoever sees him lie dead takes his report off the map.
                foreach (var seen in known)
                    Require(desk.Contacts.ContainsKey(seen.Key) || desk.Surrendered(seen.Key) || game.Ticks-seen.At>=Sighting.ReportLife ||
                        Array.Exists(hosts.People,p=>p.Key==seen.Key && p.Health==Condition.Dead),
                        $"took back a report {game.Ticks-seen.At} ticks old");
                if (plan.Step<AssaultStep.Closing) down|=HeldDown(game,trench,hosts,plan.StepOff,out _);
                // The guns can hit every head the plan counts on, along the trench too.
                if (!aimed && plan.Step==AssaultStep.Firing && plan.Fire!=0)
                {
                    aimed=true;
                    ulong counted=game.PlacesFrom(attackers[1],trench,~0ul);
                    for (int place=0;place<trench.Places;place++)
                        Require((counted>>place&1)==0 || Array.Exists(guns.People,p=>trench.Aim(game,new Look(p,game.Ticks,true),place,game.SuppressionMuzzle(p)+game.Knee(p),out _)),
                            $"nobody can aim at place {place} of {trench.Places}, {trench.Place(place)-trench.Center}, which the plan counts on");
                }
                // Hard fire all the way across, and an order that has settled again a while after the first of them is in. The attack is
                // reviewed every 5 ticks, the fire every 10.
                bool crossing=plan.Step>=AssaultStep.Closing && !Array.Exists(rifles.People,Within), steady=guns.SuppressArea is { steady:true };
                if (!crossing || !steady) full=game.Ticks;
                if (crossing || steady) slack=game.Ticks;
                Require(game.Ticks-full<=15,$"covering fire slackened at {plan.Step} with nobody in the trench");
                // Judged as they stop. Another word on its way later doesn't make that wrong.
                bool ceased=plan.Step>=AssaultStep.Closing && !rifles.SuppressArea.HasValue;
                Require(!ceased || quiet || rifles.LastReceived>=plan.Serial, $"they stopped firing at {plan.Step} before the word to go on reached them");
                quiet=ceased;
                Require(plan.Step<AssaultStep.Running || guns.SuppressArea==null || game.Ticks-slack<=8*Production.TicksPerSecond+15,"still firing hard long after they got in");
                foreach (var round in game.AllGrenades)
                {
                    if (round.Tick!=game.Ticks) continue;
                    ++thrown;
                    bang=Mathf.Max(bang,round.Explosion);
                    if (!Array.Exists(rifles.People,Within)) struck.Add(round.Landing.Ground());
                    var thrower=Array.Find(rifles.People,p=>p.Key==round.ThrowerKey);
                    string miss="";
                    Require(round.Side==side && thrower!=null && new List<Sighting>(desk.Contacts.Values).Exists(seen=>Meant(seen.Position)),
                        $"a grenade came down farther from every report than anybody throws wide:{miss}");

                    // It comes down short of its mark by what it rolls, and wide by the worst throw there is. Each way round is flown
                    // from where he stands, on a ring just outside that throw so that none falls between two of them.
                    bool Meant(Vector2 mark)
                    {
                        const int ways=32;
                        float off=(round.At(round.Lands).Ground()-mark).magnitude, most=0;
                        for (int way=0;way<ways && most<off;way++)
                        {
                            float turn=way*2*Mathf.PI/ways;
                            var wide=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*(Skirmish.WideMiss/Mathf.Cos(Mathf.PI/ways));
                            var law=game.GrenadeFlight(thrower,null,mark,out _,wide);
                            most=Mathf.Max(most,(law.At(law.Lands).Ground()-mark).magnitude);
                        }
                        miss+=$" {off:F1} of {most:F1} m";
                        return off<=most;
                    }
                }
                if (held==null && plan.Step==AssaultStep.Running && rifles.LastReceived>=plan.Serial)
                {
                    held=new();
                    foreach (var p in hosts.People)
                        if (p.Mobile && desk.Contacts.TryGetValue(p.Key,out var seen) && trench.Contains(seen.Position,.5f)) held.Add(seen.Position);
                }
                foreach (var shot in game.Shots)
                {
                    if (shot.Tick!=game.Ticks || shot.Shooter!=guns.Id) continue;
                    // Where the machine guns fire across the trench, 20 m from the first of the others and closer than 15 m to him.
                    var way=(shot.Impact-shot.Muzzle).Ground();
                    // A round aimed at somebody he sees up at the wall keeps the distance of aimed fire, its own spread. Nobody hit by
                    // his own side, below, holds for both.
                    if (Array.Exists(guns.People,q=>q.Target!=null && q.FireUntil==game.Ticks+Person.FireGestureTicks &&
                        (shot.Muzzle.Ground()-q.Position).magnitude<1.2f)) continue;
                    var across=shot.Muzzle.Ground()+way*((trench.Center.y-shot.Muzzle.z)/way.y);
                    var near=Array.Find(rifles.People,p=>p.Mobile && (p.Position-across).magnitude<20 &&
                        Battlefield.DistanceToLine(p.Position,shot.Muzzle.Ground(),across)<14);
                    Require(near==null,$"covering fire {(near==null ? 0 : (near.Position-across).magnitude):F0} m from their own people");
                }
                foreach (var p in rifles.People)
                {
                    float before=gap[p.Slot];
                    gap[p.Slot]=Mathf.Abs(p.Position.y-trench.Center.y);
                    Require(p.Injuries==0 && Array.TrueForAll(guns.People,q=>q.Injuries==0),"hit by their own side, the enemy holds fire");
                    Require(game.Ticks>=bang || gap[p.Slot]>=trench.Halt-1 || gap[p.Slot]>=before,$"left cover at {gap[p.Slot]:F0} m with a grenade still to go off");
                    if (game.Ticks!=bang-1) continue;
                    var behind=Array.Find(rifles.People,q=>q!=p && q.Mobile && p.Mobile && Mathf.Abs(q.Position.x-p.Position.x)<1);
                    Require(behind==null,$"{p.Slot} and {behind?.Slot} lie one behind the other, {string.Join(", ",Array.ConvertAll(rifles.People,q=>q.Position-trench.Center))}");
                }
            }
            Require(attackers.TrueForAll(g=>g.Assault==null) && guns.SuppressArea==null,$"the attack is still at {plan.Step}");
            Require(game.Cleared((TrenchLine)trench,side),"they stopped before the trench was clear");
            // What one of them in there sees counts before his report of it has got round.
            var first=Array.Find(rifles.People,p=>p.Mobile && Within(p) && trench.Contains(p.Position,0));
            var last=first.Seen;
            first.Seen=new Sighting(-1,game.Ticks,"Check",trench.Center,default,Role.Line);
            Require(!game.Cleared((TrenchLine)trench,side),"clear with an enemy in there in full view");
            first.Seen=last;
            // The half that fired last is still on its way.
            Person[] Outside() => Array.FindAll(rifles.People,p=>!Within(p));
            game.AdvanceUntil(600,()=>Outside().Length<=0);
            var outside=Outside();
            // One of them can find a casualty lying on his place.
            Require(outside.Length<=1,"not in the trench: "+string.Join(", ",Array.ConvertAll(outside,p=>$"{p.Slot} at {p.Position-trench.Center}, {p.Duty}")));
            Require(abandoned || down,"closed on a reported trench with nobody held down in there");
            int left=Array.FindAll(hosts.People,p=>p.Mobile && trench.Contains(p.Position,0)).Length;
            Require(left==0,$"{left} of the enemy in there are still able to fight");
            held.RemoveAll(at=>struck.Exists(s=>(s-at).magnitude<=BlastCharge.Grenade.PressureRadius));
            Require(thrown==0 || !abandoned && !late,$"{thrown} grenades thrown at nobody reported, or too late");
            return held.Count==0;
        }

        // Two old reports in an empty trench, too far apart to see both places from one: they look at one, then at the other, and that is it.
        static void Searching(Vale flat)
        {
            var (game,trench,attackers,_,_,hosts)=Held(flat,1,dug:true,abandoned:true,half:20);
            var desk=game.Desk(1);
            // Whatever is still on the radio gets through first.
            game.AdvanceTicks(100);
            desk.Contacts.Clear();
            for (int i=0;i<2;i++)
            {
                var p=hosts.People[i];
                var away=p.Position;
                p.Position=trench.Center+Vector2.right*(34*i-17);
                p.InTrench=true;
                desk.Receive(new Sighting(p,game.Ticks,"Check"),game.Ticks);
                p.Position=away;
            }
            Require(game.AssaultOrder(attackers,trench)==null,"refused an attack on two reports");
            var plan=attackers[0].Assault;
            var goal=plan.Entry;
            int sent=0;
            while (attackers[0].Assault!=null)
            {
                game.Tick();
                if (plan.Entry==goal) continue;
                goal=plan.Entry;
                ++sent;
            }
            Require(sent==1 && desk.Contacts.Count==0,$"sent on {sent} times in an empty trench, {desk.Contacts.Count} reports left");
        }

        // One squad moves up behind the first once that runs, and goes in as soon as that has a man in the trench it attacks. Any other
        // trench on the way doesn't count.
        static void Following(Vale flat)
        {
            var (game,target,attackers,rifles,_,_)=Held(flat,1,dug:true);
            var halt=target.Center-Vector2.up*target.Halt;
            game.Map.Excavate(halt-Vector2.right*12,halt+Vector2.right*12,1);
            foreach (int side in new[]{ -1,1 })
            {
                var squad=game.StageCheck(1,Role.Line,target.Center+new Vector2(30*side,-50));
                squad.NextReport=game.Ticks+1;
                attackers.Add(game.Desk(1).Units[squad.Id]);
            }
            game.AdvanceTicks(10);
            Require(game.AssaultOrder(attackers,target)==null,"three squads for cover were refused");
            var plan=attackers[0].Assault;
            Require(plan.Runners==attackers[0] && plan.Supports.Count==3,$"{plan.Supports.Count} squads give cover");
            var orders=plan.Supports.ConvertAll(cover=>(cover.Unit,cover.Serial));
            int sent=0, late=0;
            bool waited=false;
            while (attackers[0].Assault!=null)
            {
                var firing=game.Teams(1).FindAll(squad=>squad!=rifles && squad.SuppressArea.HasValue);
                var heard=firing.ConvertAll(squad=>squad.LastReceived);
                game.Tick();
                bool inside=Array.Exists(rifles.People,p=>p.Mobile && InCut(game,p) && target.Contains(p.Position,0));
                waited|=!inside && plan.Step==AssaultStep.Running && Array.Exists(rifles.People,p=>InCut(game,p));
                var moved=orders.FindAll(order=>order.Unit.Issued!=order.Serial);
                Require(moved.Count==0 || moved.Count==1 && plan.Step==AssaultStep.Running,$"{moved.Count} squads left their cover at {plan.Step}");
                for (int i=0;i<firing.Count;i++)
                    Require(firing[i].SuppressArea.HasValue || firing[i].LastReceived>heard[i] || game.Desk(1).Units[firing[i].Id].Assault==null,
                        "a squad stopped firing before the word that calls it forward had reached it");
                int before=sent;
                sent=moved.FindAll(order=>target.Contains(order.Unit.Destination,0)).Count;
                Require(sent==before || inside && sent==1,$"squad {sent} sent after the first, which has {(inside ? "a" : "no")} man in there");
                Require(sent>0 || !inside || moved.Count==1,"the first man is in and nobody has moved up behind them");
                late=inside && sent==0 ? late+1 : 0;
                Require(late<=5,"the first man is in and the second squad still waits");
            }
            Require(waited && sent==1,$"{sent} squads followed, {(waited ? "after" : "without")} lying in the other trench");
        }

        // An old report stands until one of ours beside the place could see a man there, sees nobody and has told headquarters.
        static void Vacated(Vale flat)
        {
            var at=new Vector2(325.5f,420.5f);
            // How many ticks after it was made a report is taken back within twenty seconds, or none.
            int? Gone(Skirmish game,Section squad,Vector2 place,int post=-1,System.Action each=null)
            {
                squad.DirectFire(game.Ticks,hold:true);
                var away=game.StageCheck(-1,Role.Line,at+Vector2.up*150);
                foreach (var p in away.People) p.Health=Condition.Dead;
                var desk=game.Desk(1);
                int key=away.Leader.Key, made=game.Ticks, looked=-1;
                Sighting Seen() => new(key,game.Ticks,"Check",place,Vector2.up,Profile.Roster[(int)Role.Line],post);
                desk.Receive(Seen(),made);
                for (int i=0;i<400;i++)
                {
                    if (i%100==0) each?.Invoke();
                    game.Tick();
                    if (looked<0 && Array.Exists(squad.People,p=>p.Mobile && p.Empty is var (gone,_) && gone==key)) looked=game.Ticks;
                    if (desk.Contacts.ContainsKey(key)) continue;
                    Require(looked>=made+Sighting.ReportLife && game.Ticks>looked,$"looked at {looked-made}, gone at {game.Ticks-made}");
                    int taken=game.Ticks-made;
                    desk.Receive(Seen(),game.Ticks);
                    Require(desk.Contacts.ContainsKey(key),"nobody can be reported there any more");
                    return taken;
                }
                return null;
            }
            int? Open(float metres,Action<Skirmish> set=null,Action<Skirmish> each=null)
            {
                var game=flat.Duel();
                var squad=game.StageCheck(1,Role.Line,at-Vector2.up*metres);
                foreach (var p in squad.People) p.Put(at+new Vector2(1.5f*p.Slot-3.7f,-metres));
                set?.Invoke(game);
                return Gone(game,squad,at,each:()=>each?.Invoke(game));
            }
            Require(Open(6)!=null,"they stand beside it, see nobody, and the report stays");
            Require(Open(30)==null,"taken back from 30 m away");
            Require(Open(6,each:game=>
            {
                for (int i=0;i<10;i++) game.Map.AddSmoke((at+new Vector2(2*(i%5)-4,-2-2*(i/5))).World(game.Map.Elevation(at)),game.Ticks-60);
            })==null,"taken back through smoke");
            Require(Open(6,game=>
            {
                var other=game.StageQuiet(-1,Role.Line,at+Vector2.up*3);
                foreach (var p in other.People) { p.Ammo=p.Grenades=0; if (p.Slot>0) p.Health=Condition.Dead; }
            })==null,"taken back with somebody still standing there");

            // Only somebody on the same floor knows who is at its windows.
            int? Room(bool same,bool outside=false)
            {
                var (game,house)=Farm(flat);
                var squad=outside ? game.StageCheck(1,Role.Line,house.Center-Vector2.up*9) : Man(game,1,house);
                int post=0, other=0;
                for (int i=0;house.HasPort(i);i++)
                {
                    if (house.Storey(i)>house.Storey(post)) post=i;
                    if (house.Storey(i)<house.Storey(other)) other=i;
                }
                Require(house.Storey(post)>house.Storey(other),"a house with one floor");
                if (!same && !outside)
                    foreach (var p in squad.People) if (house.Storey(p.Post)==house.Storey(post)) p.Health=Condition.Dead;
                return Gone(game,squad,house.Center,post);
            }
            Require(Room(true)!=null,"they hold the floor and the report of an enemy on it stays");
            Require(Room(false)==null,"taken back from another floor");
            Require(Room(false,outside:true)==null,"taken back from outside the house");
        }

        // Any other order takes a unit out of the attack. Without cover, or with too many down, nobody runs.
        static void Interrupted(Vale flat,bool dug)
        {
            void Ends(string what,Action<Skirmish,List<Group>,Section> change,string news)
            {
                var (game,target,attackers,rifles,_,_)=Held(flat,1,dug,back:dug ? 100 : 45);
                Require(game.AssaultOrder(attackers,target)==null,"refused before "+what);
                game.AdvanceTicks(30);
                var plan=attackers[0].Assault;
                Require(plan!=null && plan.Step==(dug ? AssaultStep.Forming : AssaultStep.Firing),"over before "+what);
                var cover=game.Teams(1).Find(team=>team.Id==attackers[1].Id);
                int asked=attackers[1].Issued;
                Require(cover.SuppressArea.HasValue,"nobody gave cover before "+what);
                change(game,attackers,rifles);
                game.AdvanceTicks(10,()=>
                    Require(attackers[1].Issued==asked || !cover.AwaitingOrder(attackers[1]) || cover.SuppressArea.HasValue,"the cover stopped firing before it had heard "+what));
                Require(attackers.TrueForAll(g=>g.Assault==null),"still attacking after "+what);
                bool told=game.Desk(1).Log.Exists(line=>line.Text.EndsWith("Attack called off / "+news));
                Require(news==null || told,$"no word of \"{news}\" after {what}");
            }
            Ends("a new order for the cover",(game,attackers,_)=>
                Require(game.Move(attackers[1],attackers[1].Position+Vector2.right*20),"move refused"),"No covering fire");
            Ends("a new order for the runners",(game,attackers,_)=>
                Require(game.Move(attackers[0],attackers[0].Position-Vector2.up*20),"move refused"),null);
            Ends("losses on the way",(_,_,rifles)=>
            {
                for (int i=0;i<4;i++) rifles.People[i].Health=Condition.Unable;
            },"Too many losses");
        }

        // Nobody goes in wounded. He stays where he is, the next fit man leads, and once it is taken he comes up.
        static void Wounded(Vale flat,bool dug)
        {
            var (game,target,attackers,rifles,_,hosts)=Held(flat,1,dug);
            // WinInside stages a successful entry. Hold fire alone ends at the open door, before anyone is inside.
            if (!dug) foreach (var defender in hosts.People) defender.NextRound=int.MaxValue;
            Require(game.AssaultOrder(attackers,target)==null,"refused with everybody fit");
            var plan=attackers[0].Assault;
            var hurt=new List<Person>{ rifles.Leader, rifles.People[3] };
            var told=new Dictionary<Person,float>();
            int led=0;
            bool In(Person p) => p.Health==Condition.Dead || (dug ? InCut(game,p) && target.Contains(p.Position,0) : p.Inside);
            while (attackers[0].Assault!=null)
            {
                foreach (var p in hurt) (p.Health,p.Aid)=(Condition.Injured,0);
                game.Tick();
                WinInside(game,target,hosts);
                if (plan.Step<AssaultStep.Closing || rifles.LastReceived<plan.Serial) continue;
                // Whoever is hit on the run itself still leads it. When he falls the next fit man has it a step later.
                led=hurt.Contains(rifles.Leader) && Array.Exists(rifles.People,p=>p.Health==Condition.Fit) ? led+1 : 0;
                Require(led<=1,$"a wounded man leads at {plan.Step}");
                foreach (var p in hurt)
                {
                    if (p.LastOrder<plan.Serial) continue;
                    float away=(p.Position-target.Center).magnitude;
                    told.TryAdd(p,away);
                    Require(away>told[p]-2,$"wounded man {p.Slot} went along at {plan.Step}, {told[p]:F0} m away when he was told and now {away:F0}");
                }
            }
            Require(told.Count==hurt.Count && !target.Open(game,1),"not taken without the wounded");
            Require(game.AdvanceUntil(1600,()=>Array.TrueForAll(rifles.People,In)),
                "stayed behind after it was taken: "+ string.Join(", ",
                Array.ConvertAll(Array.FindAll(rifles.People,p=>!In(p)),
                p=>$"{p.Slot} {p.Health} at {p.Position-target.Center}, {p.Duty}")));
        }

        // With his own people right behind the enemy he goes on firing, but keeps every round that would pass the one and end in the other.
        static void Backdrop(Vale flat)
        {
            int Rounds(bool behind)
            {
                var (game,house)=Farm(flat);
                var squad=Man(game,1,house);
                var at=house.Center-Vector2.up*35;
                var foe=game.StageCheck(-1,Role.Line,at);
                var mates=game.StageCheck(1,Role.Line,at);
                foreach (var other in new[]{ foe,mates }) other.DirectFire(game.Ticks,hold:true);
                int fired=0;
                for (int i=0;i<1200;i++)
                {
                    foreach (var other in new[]{ foe,mates })
                        foreach (var p in other.People)
                        {
                            p.Put(at+new Vector2(1.5f*p.Slot-3.7f,other==foe ? 0 : behind ? -3 : -60));
                            (p.Health,p.Injuries,p.Stance)=(Condition.Fit,0,Stance.Stand);
                        }
                    game.Tick();
                    foreach (var shot in game.Shots) if (shot.Tick==game.Ticks && shot.Side==1 && shot.Shooter==squad.Id) ++fired;
                    foreach (var p in mates.People) Require(p.Injuries==0,$"round {fired} went past the enemy into man {p.Slot} of their own");
                }
                return fired;
            }
            int clear=Rounds(false), crowded=Rounds(true);
            Require(crowded*2>clear,$"{crowded} rounds with their own people behind the enemy, {clear} without");
        }

        // A hull covers with its machine guns. Farther off than they reach it moves up first, even if its cannon reaches or the near
        // end of the trench is close enough. With empty belts it covers nobody.
        static void FromAfar(Vale flat,Role role,float metres)
        {
            var (game,target,attackers,_,_,hosts)=Held(flat,1,dug:true);
            var crew=game.StageCheck(1,role,target.Center+new Vector2(.8f,-.6f)*metres);
            var hull=crew.People[0];
            attackers[1]=game.Desk(1).Units[crew.Id];
            attackers[1].Busy=false;
            crew.NextReport=game.Ticks+1;
            game.AdvanceTicks(10);
            float reach=Skirmish.RakeRange(hull);
            Require(reach>0 && reach<metres && metres<crew.Vehicle.Gun.Range,$"machine guns of a {role} reach {reach} m");
            var plan=new AssaultPlan();
            Require(game.PlanAssault(attackers,target,plan) && plan.Supports.Count==1 && !plan.Supports[0].Stays,
                $"covering fire expected from a {role} {metres} m away");
            // Without smoke to wait for, only the fire on all of them in there keeps the squad from setting off too early.
            foreach (var p in hosts.People) game.Desk(1).Receive(new Sighting(p,game.Ticks,"Check"),game.Ticks);
            plan.Smoke=null;
            game.Begin(plan);
            bool down=false;
            while (plan.Step<AssaultStep.Closing && attackers[0].Assault!=null)
            {
                game.Tick();
                down|=HeldDown(game,target,hosts,plan.StepOff,out _,plan);
            }
            Require(plan.Step==AssaultStep.Closing && down,
                $"with a {role} for cover it came to {plan.Step}, fire from {plan.Fire}, {(down ? "half" : "less than half")} of the enemy reckoned held down");
            game.Stop(attackers[0]);
            for (int i=0;i<hull.Stations.Length;i++) hull.Stations[i].Ammo=0;
            Report(game,crew);
            Require(game.PlanAssault(attackers,target,plan=new AssaultPlan()) && plan.Supports.Count==0,$"counted on a {role} with empty belts");
        }

        // One machine shows plans again and again and gives the order, the other only receives it. Both carry out what was shown, and a
        // squad that is stopped on the way finds the same new start line on both, whatever the player holds the mouse over.
        static void Relayed(Vale flat,bool dug,bool stopped=false)
        {
            // Others lie flat in a trench so far to the left that they see the left half of the ground in front of this one and not the right.
            Vector2 aside=default;
            (Skirmish game,IStrongpoint target,List<Group> squads,Section rifles,Section others) Machine(int viewer)
            {
                var (game,target,squads,rifles,_,hosts)=Held(flat,1,dug,back:dug ? 70 : 45);
                game.Viewer=viewer;
                aside=new Vector2(5-new Sighting(hosts.Leader,game.Ticks,"Check").Coverage,-45);
                var at=target.Center+aside;
                game.Map.Excavate(at-Vector2.up*5,at+Vector2.up*5,-1);
                var others=game.StageQuiet(-1,Role.Line,at);
                foreach (var p in others.People) p.Stance=Stance.Prone;
                others.OrderedStance=Stance.Prone;
                game.Desk(1).Receive(new Sighting(others.Leader,game.Ticks,"Check"),game.Ticks);
                return (game,target,squads,rifles,others);
            }
            var machines=new[]{Machine(1),Machine(-1)};
            var (here,target,squads,rifles,_)=machines[0];
            var there=machines[1].game;
            var other=here.TrenchAt(target.Center+aside);
            var shown=new AssaultPlan();
            var elsewhere=new AssaultPlan();
            bool Ask() => here.PlanAssault(squads,dug ? here.TrenchAt(target.Center+Vector2.right*(here.Ticks%5)) : target,shown);
            void Same(string when) => Require(here.LanFingerprint()==there.LanFingerprint(),"the two machines differ "+when);
            for (int i=0;i<30;i++) Require(Ask(),"no plan to show");
            Same("after showing the plan");
            Require(!new BattleOrder(Request.Assault){ Teams=squads, Point=target.Center+Vector2.up*30 }.Apply(here).Ok,"stormed open ground");
            var order=BattleOrder.Attack(squads,shown.Target);
            var received=LanStateChecks.Transfer(here,there,order);
            Require(order.Apply(here).Ok && received.Apply(there).Ok,"the order was refused");
            var plan=squads[0].Assault;
            Require(plan.StepOff==shown.StepOff && plan.Entry==shown.Entry && plan.Smoke==shown.Smoke && plan.Target.Center==shown.Target.Center,
                "carried out something else than was shown");
            Same("on the same order");
            plan.Since++;
            Require(here.LanFingerprint()!=there.LanFingerprint(),"a different plan on one machine goes unnoticed");
            plan.Since--;
            if (dug)
            {
                var whole=plan.Target;
                var moved=new Vector2[whole.Places];
                for (int i=0;i<moved.Length;i++) moved[i]=whole.Place(i)+(i==0 ? default : Vector2.up);
                plan.Target=new TrenchLine(here,moved);
                Require(here.LanFingerprint()!=there.LanFingerprint(),"another trench with the same middle on one machine goes unnoticed");
                plan.Target=whole;
            }
            bool held=false, again=false;
            // At the house, the first deadline is for covering fire. FormUp can then set a new one for the runners.
            int until=dug ? here.Ticks+1500 : plan.Until;
            for (int i=0;here.Ticks<until && squads[0].Assault!=null;i++)
            {
                if (!dug && plan.Step==AssaultStep.Forming) until=plan.Until;
                foreach (var (game,_,units,squad,others) in machines)
                {
                    if (i%200==0) game.Desk(1).Receive(new Sighting(others.Leader,game.Ticks,"Check"),game.Ticks);
                    if (!stopped) continue;
                    // The machine guns have everybody down who was reported in there, so the squad tries again.
                    var down=units[0].Assault.Pressure;
                    for (int j=0;j<down.Length;j++) down[j]=(down[j].point,1,true);
                    if (i!=60) continue;
                    squad.People[4].Wound(false);
                    squad.People[5].Wound(false);
                    squad.Leader.Suppress(target.Center,.12f,game.Ticks);
                }
                Require(here.PlanAssault(squads,other,elsewhere),"no plan for the other trench");
                here.Tick();
                there.Tick();
                // At a house the runners get their own muster deadline once the covering guns open.
                if (!dug && plan.Step==AssaultStep.Forming) until=Mathf.Max(until,plan.Until);
                held|=rifles.Reply==OrderReply.HeldUp;
                again|=held && rifles.Reply!=OrderReply.HeldUp;
                if (i%20==19) Same($"{i} ticks later, at {plan.Step}");
            }
            // Two men down either don't stop them, or they try again while the machine guns keep everybody down.
            Require(plan.Step==AssaultStep.Running && again==held && (stopped || !held),$"over at {plan.Step}, stopped {held}, tried again {again}");
            Require(!dug || plan.StepOff.x>target.Center.x+5,$"lined up at {plan.StepOff-target.Center} in view of the others");
        }

        // A squad reports where rounds come from, not where it has seen somebody.
        static void Bearings(Vale flat)
        {
            var game=flat.Duel();
            var start=new Vector2(325.5f,420.5f);
            var (squad,unit)=game.Stage(1,Role.Line,start);
            squad.DirectFire(game.Ticks,hold:true);
            for (int i=0;i<8;i++) Require(Group.Octant(Group.Bearing(i))==i,$"direction {i} does not come back");
            var foe=game.StageQuiet(-1,Role.Line,start+Vector2.right*60);
            game.AdvanceTicks(100,()=>Require(unit.FireFrom==0,"a sighting counted as fire"));
            Require(Array.Exists(unit.People,p=>p.Direct.HasValue),"the squad never saw them");
            foe.DirectFire(game.Ticks);
            foe.NextReport=game.Ticks;
            int east=0, other=0;
            bool firing=false;
            for (int i=0;i<200 && squad.Leader.Mobile;i++)
            {
                game.Tick();
                if ((unit.FireFrom&1)!=0) ++east;
                if ((unit.FireFrom&~0b10000011)!=0) ++other;
                firing|=Array.Exists(game.Desk(-1).Units[foe.Id].People,p=>p.Firing);
            }
            Require(east>60 && other==0 && firing,$"{east} ticks from the east, {other} from elsewhere, firing {firing}");

            // Shells that burst on every side of them still come from the carrier that fires them. A burst alone names no side
            // and turns nobody round, and it doesn't make them forget the carrier.
            foreach (bool gun in new[]{true,false})
            {
                game=flat.Duel();
                (squad,unit)=game.Stage(1,Role.Line,start);
                squad.DirectFire(game.Ticks,hold:true);
                foreach (var p in squad.People) p.Facing=Vector2.right;
                if (gun) game.StageQuiet(-1,Role.IFV,start+Vector2.right*150).DirectFire(game.Ticks);
                east=other=0;
                bool pressed=false;
                for (int i=0;i<400;i++)
                {
                    if (i%60==(gun ? 30 : 0)) game.Detonate(start+Vector2.left*45,BlastCharge.Mortar);
                    game.Tick();
                    pressed|=unit.UnderFire;
                    foreach (var p in squad.People)
                        if (p.FireFrom(game.Ticks) is var from and not 0) { if (from is 1 or 2 or 8) ++east; else ++other; }
                }
                Require(pressed && other==0 && east>0==gun,$"{(gun ? "carrier" : "bursts alone")}: under fire {pressed}, {east} reports from the east, {other} from elsewhere");
            }
        }

        // Whoever watches the wrong side of a house comes over to a window that faces the mark.
        static void FromWindows(Vale flat)
        {
            var (game,house)=Farm(flat);
            var center=house.Center;
            var squad=Man(game,1,house);
            var unit=game.Groups[squad.Id];
            foreach (var axis in new[]{ Vector2.right, Vector2.up, Vector2.left })
            {
                var mark=center+axis*45;
                int Facing() => Array.FindAll(squad.People,p=>p.AtPost && house.Faces(p.Post,mark,true)).Length;
                int before=Facing(), room=0;
                for (int i=0;i<house.Holders.Length;i++) if (house.HasPort(i) && house.Faces(i,mark,true)) ++room;
                Require(game.SuppressAreaOrder(unit,mark,true)==null,$"refused {mark} with {before} at a window facing it");
                int ordered=game.Ticks;
                game.AdvanceTicks(500);
                int firing=Array.FindAll(squad.People,p=>p.LastSuppression>ordered+300).Length;
                Require(squad.SuppressArea.HasValue && firing>=Mathf.Min(room,squad.People.Length)-1,
                    $"{firing} firing, {Facing()} at {room} windows facing {axis}, {before} before");
            }

            // A crew has only its slits. A mark behind them is refused, one in front is taken.
            var at=center+Vector2.right*60;
            var bunker=new Structure(game.Map.Structures.Count,"Bunker","Post",at,0,3,game.Map.Routes,at-Vector2.up*10);
            game.Map.Structures.Add(bunker);
            var crew=game.StageCheck(1,Role.Guard,at-Vector2.up*10);
            Enter(game,crew,bunker);
            Settle(game,crew);
            string Order(Vector2 mark) => game.SuppressAreaOrder(game.Groups[crew.Id],at+mark*45,false) ?? "taken";
            Require(Order(-Vector2.up)=="No clear line of fire" && Order(Vector2.up)=="taken",
                $"from a bunker, behind: {Order(-Vector2.up)}, ahead: {Order(Vector2.up)}");
        }
    }
}
