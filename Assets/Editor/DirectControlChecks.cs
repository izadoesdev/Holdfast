using System.Collections.Generic;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    internal static class DirectControlChecks
    {
        static Skirmish Start(out Group unit,out Person tank,out Person enemy,Role role=Role.Tank,Faction army=Faction.Union)
        {
            var game=new Skirmish(CheckTerrain.Flat(),InTheYard(alder:army));
            game.StageEncounter(0);
            var at=new Vector2(60.5f,120.5f);
            var (team,group)=game.Stage(1,role,at);
            unit=group;
            tank=team.Leader;
            tank.Facing=tank.TurretFacing=tank.PreviousTurret=Vector2.right;
            tank.Ammo=2;
            tank.BlastAmmo=0;
            var offset=role switch
            {
                Role.SPG9 => new Vector2(55,42),
                Role.AFT10 => Vector2.up*250,
                _ => Vector2.up*42
            };
            enemy=game.StageQuiet(-1,role==Role.Tank || Profile.TankHunter(role) ? Role.Tank : Role.Hauler,at+offset).Leader;
            if (role==Role.AFT10) game.StageQuiet(1,Role.Line,enemy.Position+Vector2.right*35);
            enemy.Crew.SmokeSpent=enemy.Team.Vehicle.SmokeBanks;
            return game;
        }

        static void CannotFire(bool hidden)
        {
            var game=Start(out var unit,out var tank,out var enemy);
            // A free driver can move round the house for a clear shot.
            Require(new BattleOrder(Request.Hold,unit).Apply(game).Ok,"Could not hold the firing position");
            if (hidden) game.Map.Raise((tank.Position+enemy.Position)*.5f,game.Map.Yard);
            else tank.Ammo=0;
            Require(new Look(tank,game.Ticks).Sees(game.Map,enemy)!=hidden,"Initial sight fixture");
            int ammo=tank.Ammo;
            var order=new BattleOrder(Request.ControlGun,unit,enemy.Key,true) { Point=enemy.Position };
            for (int i=0;i<2*tank.Hull.Gun.ReloadTicks;i++)
            {
                if (i%(Production.TicksPerSecond/2)==0) Require(order.Apply(game).Ok,"Rejected control input");
                game.Tick();
                Require(new Look(tank,game.Ticks).Sees(game.Map,enemy)!=hidden,
                    $"Sight changed at {game.Ticks}, {tank.Position} to {enemy.Position}");
                Require(tank.Ammo==ammo && tank.FireUntil!=game.Ticks+Person.FireGestureTicks,
                    $"Blocked shot (hidden {hidden}) tick {game.Ticks}, ammo {tank.Ammo}/{ammo}, sight {new Look(tank,game.Ticks).Sees(game.Map,enemy)}, fire {tank.FireUntil}");
            }
            Require(new Look(tank,game.Ticks).Sees(game.Map,enemy)!=hidden,"Invalid gun sight fixture");
            if (hidden) Require(tank.Target==null,"Acquired a hidden enemy");
            else Require(tank.GunContact==enemy.Key,"Dry gun had no contact");
            tank.Crew.Drive=HullPart.LeftTrack;
            game.Tick();
            Require(!tank.AtGunControls && !order.Apply(game).Ok,"Disabled hull retained control");
        }

        // Ground nearer than the gun can be lowered to still gets a round, just over it.
        static void FiresClose(Vector2 side)
        {
            var game=Start(out var unit,out var tank,out _);
            int ammo=tank.Ammo;
            var order=new BattleOrder(Request.ControlGun,unit,-1,true){Point=tank.Position+side*7};
            for (int i=0;i<10*Production.TicksPerSecond && tank.Ammo==ammo;i++)
            {
                if (i%(Production.TicksPerSecond/2)==0) Require(order.Apply(game).Ok,"Rejected a close mark");
                game.Tick();
            }
            Require(tank.Ammo<ammo,"No shot at ground beside the hull");
        }

        // A click on somebody the gunner is still making out sends the round where the player points, not a second later.
        static void FiresAtOnce()
        {
            var game=Start(out var unit,out var tank,out var enemy);
            tank.TurretFacing=tank.PreviousTurret=(enemy.Position-tank.Position).normalized;
            int ammo=tank.Ammo, found=0;
            for (int i=0;i<10*Production.TicksPerSecond && tank.Ammo==ammo;i++)
            {
                if (i%(Production.TicksPerSecond/2)==0)
                    Require(new BattleOrder(Request.ControlGun,unit,enemy.Key,true){Point=enemy.Position,Yaw=1}.Apply(game).Ok,"Rejected a mark on an enemy");
                game.Tick();
                if (found==0 && tank.Target==enemy) found=tank.AcquiredAt;
            }
            Require(tank.Ammo==ammo-1 && found>game.Ticks,$"The gun waited for its gunner: fired at {game.Ticks}, found at {found}");
        }

        // Eight house corners, two head-on stops, four glancing walls and six wrecks per chassis.
        internal static string Approaches()
        {
            var rows=new List<string>();
            foreach (var role in new[]{Role.Tank,Role.IFV,Role.AFV})
                for (int i=0;i<22;i++) rows.Add(Approach(role,i,false));
            return string.Join("\n",rows);
        }

        static string Approach(Role role,int index,bool verify)
        {
            bool corner=index<8, square=index is 8 or 9, wreck=index>=14 && index<20, crush=index>=20;
            var center=new Vector2(80.5f,120.5f);
            float yaw=crush ? 90 : index*45;
            var axis=(BattleMath.Yaw(yaw)*Vector3.right).Ground().normalized;
            int side=index%2==0 ? 1 : -1;
            // Each pair mirrors the approach and steering lock.
            var (slant,steer)=(index/2) switch
            {
                1 => (15,side), 2 => (22,-side), 3 => (29,side), // corners
                5 => (30,0), 6 => (55,side),                    // walls
                7 => (15,0), 8 => (30,side), 9 => (45,-side),   // wrecks
                _ => (0,0)
            };
            var facing=Person.Rotate(axis,side*slant);
            var drive=new Vector2(steer,1);
            Skirmish Scene(out Person hull,out Group group)
            {
                var land=CheckTerrain.Flat();
                if (index==20) land.props=new[]{new Vale.Prop { model="SplitRail",x=center.x,z=center.y,size=1 }};
                if (index==21) land.yards=new[]{new YardSurvey { path=new[]{center.x-8,center.y,center.x+8,center.y},gate=-1 }};
                var game=new Skirmish(land,InTheYard());
                game.StageEncounter(0);
                var (team,unit)=game.Stage(1,role,center);
                hull=team.Leader;
                group=unit;
                var half=Routes.WreckSize(team);
                var wall=crush ? default : wreck ? Routes.WreckSize(Role.Tank) : game.Map.Raise(center,game.Map.Yard,yaw).Half;
                if (wreck)
                {
                    var body=game.StageQuiet(1,Role.Tank,center).Leader;
                    body.Facing=body.PreviousFacing=axis;
                    body.Health=Condition.Dead;
                }
                float over=half.y*Mathf.Abs(Vector2.Dot(facing,Vector2.Perpendicular(axis)));
                var at=center-axis*(wall.x+over+.5f)-facing*half.x;
                if (corner) at+=Vector2.Perpendicular(axis)*(side*(wall.y+(index<2 ? half.y*.5f : -.5f)));
                hull.Put(at);
                hull.Facing=hull.PreviousFacing=hull.TurretFacing=hull.PreviousTurret=facing;
                Require(!game.Map.Routes.Hits(at,facing,half,tracked:hull.Tracked),"Invalid start "+role+index);
                return game;
            }
            var game=Scene(out var tank,out var unit);
            var start=tank.Position;
            var peer=verify ? Scene(out _,out _) : null;
            using var record=verify ? new LanSession() : null;
            if (verify)
            {
                peer.Viewer=-1;
                record.Record(game);
            }
            void Same(Skirmish other) => Require(game.StateHash()==other.StateHash() && game.LanFingerprint()==other.LanFingerprint(),
                $"{role} approach {index} diverged at {game.Ticks}");
            int still=0, flips=0, reversals=0, longest=0, run=0;
            float lastTurn=0;
            Vector2 lastStep=default;
            for (int t=0;t<5*Production.TicksPerSecond;t++)
            {
                if (t%(Production.TicksPerSecond/2)==0)
                {
                    var order=new BattleOrder(Request.ControlGun,unit,-1){Heading=drive,Point=center};
                    if (verify)
                    {
                        var wire=LanStateChecks.Transfer(game,peer,order);
                        Require(record.SoloOrder(order).Ok && wire.Apply(peer).Ok,"Drive refused");
                        Same(peer);
                    }
                    else Require(order.Apply(game).Ok,"Drive refused");
                }
                var before=tank.Position;
                var direction=tank.Facing;
                game.Tick();
                if (verify)
                {
                    Require(!game.Map.Routes.Hits(tank.Position,tank.Facing,tank.Driver.Half,tracked:tank.Tracked),
                        $"{role} drove into solid scenery on approach {index}");
                    if (wreck) Require(game.Map.Routes.WreckClear(tank.Driver,tank.Position,tank.Facing),"Crossed a wreck");
                    peer.Tick();
                    Same(peer);
                    if (square && t>=2*Production.TicksPerSecond)
                        Require(tank.Position.Equals(before) && tank.Facing.Equals(direction),"Shook against a square wall");
                }
                var step=tank.Position-before;
                float turn=Vector2.Dot(Vector2.Perpendicular(direction),tank.Facing);
                if (t<Production.TicksPerSecond) continue;
                if (step.magnitude<.001f) { ++still; longest=Mathf.Max(longest,++run); }
                else run=0;
                if (Mathf.Abs(turn)>.0001f)
                {
                    if (lastTurn*turn<0) ++flips;
                    lastTurn=turn;
                }
                if (step.magnitude>=.001f)
                {
                    if (Vector2.Dot(lastStep,step)<0) ++reversals;
                    lastStep=step;
                }
            }
            if (verify)
            {
                Require(flips==0 && reversals==0,$"{role} shook on approach {index}");
                if (crush)
                {
                    bool broken=index==20 ? game.Map.Cleared.Count==1 && !game.Map.Rail(center) : game.Map.YardGaps.Count>0;
                    bool passed=Vector2.Dot(tank.Position-center,facing)>0;
                    Require(broken==tank.Tracked && passed==tank.Tracked,
                        $"{role} failed the {(index==20 ? "fence" : "yard")} crossing");
                }
                else if (!square) Require(longest==0 && (tank.Position-start).magnitude>1,$"{role} wedged on approach {index}");
                var save=record.Capture(start,FieldCamera.Opening,0,0,new List<Group>(),new List<Group>[9]);
                using var playback=new LanSession();
                var replay=Scene(out _,out _);
                playback.Replay(save,replay);
                playback.Advance(0,double.PositiveInfinity,save.Tick);
                Require(playback.CaughtUp(save),"Corner replay stopped early");
                Same(replay);
            }
            return $"{role} {index} {still} {longest} {flips} {reversals} {(tank.Position-start).magnitude:F2} {game.Map.Cleared.Count} {game.Map.YardGaps.Count}";
        }

        internal static string Run()
        {
            var keys=new BattleKeys(false);
            Require(keys.Physical(Action.TakeWheel) is >=UnityEngine.InputSystem.Key.A and <=UnityEngine.InputSystem.Key.Z &&
                !keys.Shifted(Action.TakeWheel),"Taking control needs a plain letter on the button");
            Require(BattleKeys.Cap("ф",UnityEngine.InputSystem.Key.A)=="A" && BattleKeys.Cap(";",UnityEngine.InputSystem.Key.Semicolon)==";" &&
                BattleKeys.Cap("é",UnityEngine.InputSystem.Key.Quote)=="É" && BattleKeys.Cap("ς",UnityEngine.InputSystem.Key.W)=="W",
                "A key on a non-Latin layout has no readable cap");
            string Refused(UnityEngine.InputSystem.Key key) => keys.Error(BattleKeys.Index(Action.Halt),(int)key,-1);
            foreach (var key in new[]{UnityEngine.InputSystem.Key.Numpad0,UnityEngine.InputSystem.Key.Numpad9,
                UnityEngine.InputSystem.Key.NumpadDivide,UnityEngine.InputSystem.Key.NumpadPeriod,UnityEngine.InputSystem.Key.Insert,
                UnityEngine.InputSystem.Key.End,UnityEngine.InputSystem.Key.PageDown})
                Require(Refused(key)==null,$"No order can go on {key}");
            foreach (var key in new[]{UnityEngine.InputSystem.Key.NumpadPlus,UnityEngine.InputSystem.Key.NumpadMinus,
                UnityEngine.InputSystem.Key.NumpadEnter,UnityEngine.InputSystem.Key.Home})
                Require(Refused(key)!=null,$"An order took {key}, which the game reads itself");
            foreach (int i in new[]{0,2,3,9,15,20,21}) Approach(Role.Tank,i,true);
            foreach (int i in new[]{8,20,21}) Approach(Role.IFV,i,true);
            foreach (int i in new[]{2,4,9,16,20,21}) Approach(Role.AFV,i,true);
            CannotFire(true);
            CannotFire(false);
            foreach (var side in new[]{Vector2.right,Vector2.up,Vector2.left}) FiresClose(side);
            FiresAtOnce();
            var scene=Start(out _,out var carrier,out _,Role.Warden,Faction.FreeTowns);
            Require(carrier.NextPull(scene.Ticks,42,null,false,carrier.Ammo-1,out _).Mode==FireMode.Measured,
                "The carrier gun could not fire at the ground without a contact");
            return "Shot/reload/ticks, exact replay + LAN: "+string.Join(", ",
                Drive(Role.Tank,mouse:true),Drive(Role.Tank),Drive(Role.IFV),Drive(Role.IFV,Faction.Frontier),Drive(Role.IFV,Faction.China),
                Drive(Role.AFV),Drive(Role.Warden,Faction.FreeTowns),Drive(Role.SPG9,Faction.FreeTowns),Drive(Role.AFT10,Faction.China),
                Fly(Weapon.Autocannon),Fly(Weapon.Cannon),Fly(Weapon.Launcher));
        }

        // The player fires, the pilot keeps the order he had. Every input goes over the wire and is replayed.
        static string Fly(Weapon weapon)
        {
            Skirmish Scene(out Group craft,out Person pilot,out Person target)
            {
                var field=CheckTerrain.Flat().Encounter();
                var at=field.Company.Yard+new Vector2(80,60);
                var (team,group)=field.Stage(1,Role.Apache,at);
                craft=group;
                pilot=team.Leader;
                pilot.Flight.SetLevel(Laws.LowHeight,0);
                pilot.Facing=Vector2.right;
                pilot.TurretFacing=pilot.PreviousTurret=Vector2.up;
                if (weapon!=Weapon.Autocannon) pilot.Ammo=0;
                target=field.StageQuiet(-1,weapon switch { Weapon.Launcher => Role.Tank, Weapon.Cannon => Role.Hauler, _ => Role.Line },at+Vector2.right*165).Leader;
                return field;
            }
            var game=Scene(out var unit,out var pilot,out var enemy);
            var peer=Scene(out _,out _,out _);
            peer.Viewer=-1;
            using var desk=new LanSession();
            desk.Record(game);
            void Same(Skirmish other) => Require(game.StateHash()==other.StateHash() &&
                game.LanFingerprint()==other.LanFingerprint(),$"{weapon} gunner diverged at tick {game.Ticks}");
            void Send(BattleOrder order)
            {
                var wire=LanStateChecks.Transfer(game,peer,order);
                Require(desk.SoloOrder(order).Ok && wire.Apply(peer).Ok,$"{weapon} gunner's order rejected at {game.Ticks}");
                Same(peer);
            }
            void Step()
            {
                var before=pilot.TurretFacing;
                game.Tick();
                peer.Tick();
                Same(peer);
                Require(Vector2.Angle(before,pilot.TurretFacing)<=pilot.Hull.Gun.Traverse*Skirmish.Step+.01f,"The gun snapped round");
            }
            int Rounds() => pilot.RoundsLeft;
            var start=pilot.Position;
            var goal=start+Vector2.right*200;
            Require(!new BattleOrder(Request.ControlGun,unit){Heading=Vector2.up,Point=goal}.Apply(game).Ok,"The pilot took a driving order");
            Send(new(Request.Move,unit){Point=goal});
            void Aim(bool fire=false) => Send(new(Request.ControlGun,unit,enemy.Key,fire){Point=enemy.Position});
            int rounds=Rounds();
            for (int i=0;i<10*Production.TicksPerSecond;i++)
            {
                if (i%(Production.TicksPerSecond/2)==0) Aim();
                Step();
                Require(Rounds()==rounds,"The gunship fired before the click");
                if (pilot.Goal==goal && pilot.Position!=start && pilot.Target==enemy && game.Ticks>=pilot.AcquiredAt+Production.TicksPerSecond) break;
            }
            Require(pilot.AtGunControls && !pilot.Driving && pilot.Position.x>start.x && pilot.Goal==goal,
                $"{weapon} gunner changed the pilot's order {pilot.Goal}/{goal} at {pilot.Position}");
            int order=pilot.LastOrder, ammo=pilot.Ammo;
            Aim(true);
            for (int i=0;i<10*Production.TicksPerSecond && Rounds()==rounds;i++)
            {
                Step();
                if ((i+1)%(Production.TicksPerSecond/2)==0) Aim();
            }
            int fired=game.Ticks;
            bool expected=weapon==Weapon.Autocannon && pilot.Ammo==ammo-1 && pilot.NextRound>fired;
            for (int i=0;i<pilot.Stations.Length;i++)
                if (pilot.Stations[i].FiredAt==fired) expected=pilot.Hull.Secondary[i].Weapon==weapon;
            Require(Rounds()==rounds-1 && !pilot.Trigger && pilot.Target==enemy && expected,
                $"{weapon} failed at {fired}, contact {pilot.GunContact}/{enemy.Key}, target {pilot.Target?.Key}, rounds {Rounds()}/{rounds}");
            Step();
            Require(Rounds()==rounds-1,"One click fired twice");
            if (weapon==Weapon.Autocannon)
            {
                // The ground is a mark as well.
                for (int i=0;i<10*Production.TicksPerSecond && Rounds()==rounds-1;i++)
                {
                    if (i%(Production.TicksPerSecond/2)==0) Send(new(Request.ControlGun,unit,-1,true){Point=enemy.Position+Vector2.up*20});
                    Step();
                }
                Require(Rounds()==rounds-2 && pilot.Target==null && !pilot.Trigger,"No single round at the ground");
            }
            Send(new(Request.ControlGun,unit){Connect=true});
            Require(!pilot.AtGunControls && !pilot.Trigger && pilot.LastOrder==order && pilot.Goal==goal,"The pilot lost his order on release");
            if (weapon==Weapon.Autocannon)
            {
                int left=Rounds();
                for (int i=0;i<5*Production.TicksPerSecond && Rounds()==left;i++) Step();
                Require(Rounds()<left,"The gunner did not take over again");
                Aim();
                for (int i=0;i<=Production.TicksPerSecond;i++) Step();
                Require(!pilot.AtGunControls,"Lost input left the gunner idle");
                // A clicked round waits until the gun has come round. Letting go of a held button takes it back.
                foreach (bool letGo in new[]{false,true})
                {
                    var behind=pilot.Position-pilot.TurretFacing*60;
                    left=Rounds();
                    Send(new(Request.ControlGun,unit,-1,true){Point=behind});
                    if (letGo) Send(new(Request.ControlGun,unit,-1){Point=behind,Ticket=BattleOrder.LetGo});
                    for (int i=0;i<5*Production.TicksPerSecond;i++)
                    {
                        if (i%(Production.TicksPerSecond/2)==0) Send(new(Request.ControlGun,unit,-1){Point=behind});
                        Step();
                    }
                    Require(Rounds()==(letGo ? left : left-1) && !pilot.Trigger,$"{left-Rounds()} rounds, let go {letGo}");
                }
            }
            var save=desk.Capture(start,FieldCamera.Opening,0,0,new List<Group>(),new List<Group>[9]);
            using var playback=new LanSession();
            var replay=Scene(out _,out _,out _);
            playback.Replay(save,replay);
            playback.Advance(0,double.PositiveInfinity,save.Tick);
            Require(playback.CaughtUp(save),"The recording did not play to the last frame");
            Same(replay);
            var gun=new BattleOrder(Request.ControlGun,unit){Point=enemy.Position};
            Require(gun.Apply(game).Ok && pilot.AtGunControls,"The gun was not free after the replay");
            pilot.Crew.Wound(1);
            game.Tick();
            Require(!pilot.AtGunControls && !gun.Apply(game).Ok,"A wounded gunner still fires");
            return $"Apache {weapon} {fired}/{game.Ticks}";
        }

        static string Drive(Role role,Faction army=Faction.Union,bool mouse=false)
        {
            Skirmish Scene(out Group group,out Person hull,out Person foe)
            {
                var scene=Start(out group,out hull,out foe,role,army);
                if (mouse)
                {
                    scene.Map.Raise(hull.Position+Vector2.right*90,scene.Map.Yard);
                    hull.Ammo=3;
                }
                return scene;
            }
            var game=Scene(out var unit,out var tank,out var enemy);
            var peer=Scene(out _,out _,out _);
            string model=tank.Hull.Build;
            peer.Viewer=-1;
            using var desk=new LanSession();
            desk.Record(game);
            void Same(Skirmish other) => Require(game.StateHash()==other.StateHash() &&
                game.LanFingerprint()==other.LanFingerprint(),$"{model} control diverged at tick {game.Ticks}");
            void Send(BattleOrder order)
            {
                var wire=LanStateChecks.Transfer(game,peer,order);
                Require(desk.SoloOrder(order).Ok && wire.Apply(peer).Ok,$"{model} order rejected at {game.Ticks}");
                Same(peer);
            }
            BattleOrder last=default;
            int sent=0;
            void Input(Action action,Vector2 drive=default,bool target=false,bool fire=false,Vector2? at=null,bool move=false,float height=0)
            {
                var order=FieldGame.WheelOrder(last,game.Ticks-sent,unit,action,drive,at ?? enemy.Position,target ? enemy.Key : null,fire,move,height);
                if (!order.HasValue) return;
                Send(order.Value);
                last=order.Value.Connect ? default : order.Value;
                sent=game.Ticks;
            }
            void Aim(Vector2 drive=default,bool target=false,bool fire=false) =>
                Input(last.Unit==null ? Action.TakeWheel : Action.Ground,drive,target,fire);
            void Step()
            {
                var before=tank.TurretFacing;
                game.Tick();
                peer.Tick();
                Same(peer);
                Require(Vector2.Angle(before,tank.TurretFacing)<=tank.Hull.Gun.Traverse*Skirmish.Step+.01f,$"{model} Turret snapped");
            }
            void RunFor(int ticks,Vector2 drive=default,bool target=false)
            {
                for (int i=0;i<ticks;i++)
                {
                    if (i%(Production.TicksPerSecond/2)==0) Aim(drive,target);
                    Step();
                }
            }
            var wrong=new BattleOrder(Request.ControlGun,unit){Side=-1};
            Require(!wrong.Apply(game).Ok && !new BattleOrder(Request.ControlGun,unit){Heading=Vector2.one*2}.Apply(game).Ok,
                "Foreign or invalid control accepted");
            Same(peer);
            var start=tank.Position;
            void Replay()
            {
                var save=desk.Capture(start,FieldCamera.Opening,0,0,new List<Group>(),new List<Group>[9]);
                using var playback=new LanSession();
                var replay=Scene(out _,out _,out _);
                playback.Replay(save,replay);
                playback.Advance(0,double.PositiveInfinity,save.Tick);
                Require(playback.CaughtUp(save),"Recording did not play to the last frame");
                Same(replay);
            }
            if (mouse)
            {
                var normal=Scene(out var other,out var driver,out _);
                var destination=start+Vector2.right*170;
                // Told on the spot like the one at the wheel, or the radio would start it later.
                Require(new BattleOrder(Request.ControlGun,other,-1){Point=destination}.Apply(normal).Ok &&
                    new BattleOrder(Request.Move,other){Point=destination}.Apply(normal).Ok,"Ordinary move rejected");
                Input(Action.TakeWheel);
                Input(Action.Ground,at:destination,move:true);
                var earth=start+Vector2.down*65;
                Input(Action.Ground,fire:true,at:earth);
                int first=0;
                for (int i=0;i<5*Production.TicksPerSecond;i++)
                {
                    Input(Action.Ground,at:earth);
                    Step();
                    normal.Tick();
                    Require(tank.Position.Equals(driver.Position) && tank.Goal==driver.Goal,"Gun control changed the ordinary route");
                    Require(tank.Target==null && !System.Array.Exists(tank.Stations,s=>s.Target!=null),"Crew chose a target");
                    if (tank.Ammo!=3 && first==0)
                    {
                        first=game.Ticks;
                        Require(tank.Walking && tank.Velocity!=default && game.AllShots[^1].Strike==Strike.Ground,"No ground shot on the move");
                    }
                }
                Require(first>1 && tank.Ammo==2 && tank.NextRound>game.Ticks && tank.Position.x>start.x,"No traverse, drive or reload");
                int ready=tank.NextRound;
                var wall=start+Vector2.right*90;
                var hit=ShotPath.Pick(game.Map,start.World(2),wall.World(2));
                Require(hit.Wall!=null,"No wall under pointer");
                Input(Action.Ground,fire:true,at:hit.Point.Ground(),height:hit.Point.y-game.Map.CollisionFloor(hit.Point.Ground()));
                while (game.Ticks<ready+5*Production.TicksPerSecond && tank.Ammo==2)
                {
                    Input(Action.Ground,at:earth);
                    Step();
                    Require(game.Ticks>=ready || tank.Ammo==2,"Point shot bypassed reload");
                }
                Require(tank.Ammo==1 && game.AllShots[^1].Strike==Strike.Wall && !tank.Trigger,"Second click missed the wall");
                int second=game.Ticks;
                Aim(Vector2.up);
                Require(tank.Driving && tank.DriveOrder==0 && tank.Goal!=destination,"W retained the mouse goal");
                RunFor(Production.TicksPerSecond,Vector2.up);
                Input(Action.Ground,at:destination,move:true);
                Require(!tank.Driving && tank.DriveOrder!=0,"Click did not retake the wheel");
                Aim(Vector2.left);
                Require(tank.Driving && tank.DriveOrder==0,"A left a pending click in flight");
                Input(Action.Back);
                for (int i=0;i<10*Production.TicksPerSecond && tank.Target==null;i++) Step();
                Require(!tank.AtGunControls && tank.Target==enemy && tank.Goal!=destination,"Crew failed to recover or resumed a cancelled move");
                Replay();
                return $"mouse ground/wall {first}/{second}/{game.Ticks}";
            }
            var goal=start+Vector2.right*100;
            Send(new(Request.Move,unit){Point=goal});
            Input(Action.TakeWheel);
            Require(tank.AtGunControls && !tank.Driving && !tank.Trigger,$"{model} button did not take the gun alone");
            Input(Action.TakeWheel);
            Require(!tank.AtGunControls,$"{model} button failed to return control");
            // The mark moves behind the turret as the crew drives past it. Allow the full half-turn.
            RunFor(tank.SwingTicks(-tank.TurretFacing));
            float error=Vector2.Angle(tank.TurretFacing,enemy.Position-tank.Position);
            Require(error<1,$"{model} Mouse aim missed by {error} degrees at tick {game.Ticks}");
            Require(tank.AtGunControls && !tank.Driving && tank.Walking && tank.Position.x>start.x && tank.Ammo==2,
                $"{model} Aiming interrupted the driver or fired without a click at {tank.Position}");
            var route=tank.Goal;
            int order=tank.LastOrder;
            var facing=tank.Facing;
            var throttle=tank.Tracked ? default : Vector2.up;
            RunFor(Production.TicksPerSecond,Vector2.right+throttle);
            Require(tank.Driving && Vector2.Dot(tank.Facing,Vector2.Perpendicular(facing))<0,$"{model} D did not steer right");
            facing=tank.Facing;
            RunFor(2*Production.TicksPerSecond,Vector2.left+throttle);
            Require(Vector2.Dot(tank.Facing,Vector2.Perpendicular(facing))>0,$"{model} A did not steer left");
            var from=tank.Position;
            RunFor(Production.TicksPerSecond,Vector2.up);
            Require(Vector2.Dot(tank.Position-from,tank.Facing)>0,$"{model} W did not drive forward");
            RunFor(2*Production.TicksPerSecond,Vector2.down);
            Require(tank.Backing && Vector2.Dot(tank.Velocity,tank.Facing)<0,$"{model} S did not reverse");
            RunFor(2*Production.TicksPerSecond);
            var still=tank.Position;
            if (!tank.Tracked)
            {
                var heading=tank.Facing;
                RunFor(Production.TicksPerSecond,Vector2.left);
                Require(tank.Position.Equals(still) && tank.Facing.Equals(heading) && tank.Rack>0,$"{model} pivoted without rolling or lost steering");
            }
            RunFor(Production.TicksPerSecond,default,true);
            Require(tank.Position.Equals(still) && tank.Ammo==2 && tank.GunContact==enemy.Key,$"{model} Creep, lost sight or automatic fire");
            Send(new BattleOrder(Request.ControlGun,unit,int.MaxValue,true){Point=enemy.Position});
            Require(tank.AtGunControls && tank.Driving && !tank.Trigger && tank.GunContact==-1 && tank.Ammo==2,
                $"{model} Stale contact fired at the ground or lost control");
            Input(Action.Ground,fire:true);
            Require(tank.AtGunControls && tank.Driving && tank.Trigger && tank.GunContact==-1 && tank.Ammo==2,
                $"{model} ground click lost control or spent ammunition before the tick");
            Aim(target:true,fire:true);
            for (int i=0;i<10*Production.TicksPerSecond && tank.Ammo==2;i++)
            {
                Step();
                if ((i+1)%(Production.TicksPerSecond/2)==0) Aim(target:true);
            }
            Require(tank.Ammo==1 && tank.Target==enemy && !tank.Trigger && tank.NextRound>game.Ticks,
                $"{model} No single aimed shot at {game.Ticks}, ammo {tank.Ammo}, contact {tank.GunContact}, target {tank.Target?.Key}, distance {(tank.Position-enemy.Position).magnitude}, range {tank.Range}");
            int fired=game.Ticks, reload=tank.NextRound;
            Aim(target:true,fire:true);
            RunFor(reload-game.Ticks-1,default,true);
            Require(tank.Ammo==1,$"{model} Second click bypassed reload");
            Input(Action.Back);
            Require(!tank.AtGunControls && !tank.Driving && !tank.Trigger && tank.Goal==route && tank.LastOrder==order,
                $"{model} Release lost the crew order");
            float gap=(route-tank.Position).magnitude;
            for (int i=0;i<5*Production.TicksPerSecond;i++) Step();
            Require((route-tank.Position).magnitude<gap,$"{model} Crew failed to resume the interrupted drive");
            Aim(Vector2.up);
            for (int i=0;i<=Production.TicksPerSecond;i++) Step();
            Require(!tank.AtGunControls && !tank.Driving,$"{model} Lost input left a stuck throttle");
            Replay();
            return $"{model} {fired}/{reload}/{game.Ticks}";
        }
    }
}
