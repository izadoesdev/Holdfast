using System;
using UnityEngine;
using static Siltline.CheckStage;

namespace Siltline.Editor
{
    public static class ResponseChecks
    {
        public static void Run()
        {
            var game=new Skirmish(Vale.Load());
            var desk=game.ResidentDesk;
            var home=game.Rival.Sites[0].Position;
            void Report(int key,Vector2 point,int age=0) =>
                desk.Receive(new Sighting(key,game.Ticks-age,"Test",point,Vector2.right,Role.Line),game.Ticks);
            void Next(int expected)
            {
                game.Tick();
                Require(game.Winner==0 && game.LastCommandTick==expected,
                    $"Unexpected command at {game.Ticks}: last {game.LastCommandTick}, expected {expected}");
            }

            // Compare a scheduled pass with and without the opening batch.
            var baseline=new Skirmish(Vale.Load());
            baseline.ResidentDesk.ReviewPending=false;
            baseline.Tick();
            Next(1);
            Require(!desk.ReviewPending && game.Rival.Supplies==baseline.Rival.Supplies &&
                game.Rival.Personnel==baseline.Rival.Personnel && game.Rival.Works.Count==baseline.Rival.Works.Count &&
                game.Rival.Queue.Count==baseline.Rival.Queue.Count && game.Resident.Orders.Count==baseline.Resident.Orders.Count,
                "Scheduled review processed the opening batch twice");
            CaptureWithReport(baseline);
            DirectOrders();
            LookedAtFromAbove();
            RollCalls();
            RidgeContacts();
            WitnessedFire();
            Overflown();
            ConversionRace(1);
            ConversionRace(-1);
            RecalledCrew();
            Next(1);
            var supplies=game.Rival.Supplies;
            int jobs=game.Rival.Works.Count, purchases=game.Rival.Queue.Count;
            var far=home-Vector2.right*150;
            Report(1000,far);
            Report(1001,far+Vector2.up);
            Next(3);
            var staff=game.Resident.picture;
            Report(1000,far+Vector2.right);
            Require(staff.Contacts[1000].Position==far && staff.Latest(staff.Contacts[1000]).Position==far+Vector2.right,
                "A new fix must reach a live query before the next staff review");
            Next(4);
            Require(staff.Contacts[1000].Position==far+Vector2.right,"The next staff review missed the new fix");
            Report(1000,home,2);
            Report(1000,home,1);
            desk.BaseReport(0,game.Company.Yard,true,4);
            desk.BaseReport(0,game.Company.Yard,false,3);
            Next(4);
            Require(desk.Contacts[1000].Position==far+Vector2.right && desk.KnownBases.ContainsKey(0),
                "Old reports replaced current information");
            desk.BaseReport(0,game.Company.Yard,false,5);
            Require(desk.ReviewPending,"Missed base change");
            Next(6);
            Require(game.Rival.Supplies==supplies && game.Rival.Works.Count==jobs && game.Rival.Queue.Count==purchases,
                "Urgent review changed production");
            Require(!game.Resident.Orders.Exists(d=>d.Kind!=Directive.Move && d.Kind!=Directive.Garrison),
                "Urgent review retained spending orders");

            // Give the desk a fresh responder and observe the radio acknowledgement.
            game.Rival.Personnel+=Profile.Roster[(int)Role.Line].Personnel;
            game.Rival.Supplies+=game.Rival.UnitCost(Role.Line);
            string error=game.Deploy(game.Rival,Role.Line,out var team);
            Require(error==null,error);
            Report(1002,home-Vector2.right*45);
            Next(7);
            var responder=desk.Units[team.Id];
            Require(responder.Pending,"No immediate response order");
            bool acknowledged=false;
            while (game.Ticks<80)
            {
                game.Tick();
                if (responder.Acknowledged>0 && !acknowledged)
                {
                    Require(game.LastCommandTick==game.Ticks,"Delayed roll call review");
                    acknowledged=true;
                }
            }
            Require(acknowledged,"No acknowledgement received");
            while (game.Ticks<101)
            {
                Report(1002,home);
                Next(game.Ticks+1);
                Require(responder.Issued==1,"Repeated response order");
                Require(game.Ticks>=101 || !game.Resident.Orders.Exists(d=>d.Kind!=Directive.Move && d.Kind!=Directive.Garrison),
                    "Unscheduled spending");
            }
        }

        // A scout who looks into a marked spot and finds nobody there clears it for the staff. One in view there keeps it marked.
        static void LookedAtFromAbove()
        {
            foreach (bool held in new[]{false,true})
            {
                var game=CheckTerrain.Flat().Duel();
                var at=game.Map.Size.Center;
                var pilots=game.StageCheck(1,Role.Drone,at+Vector2.left*90);
                var desk=game.Desk(1);
                var group=desk.Units[pilots.Id];
                Require(game.AdvanceUntil(30*Production.TicksPerSecond,()=>group.Scouting),"No drone up");
                if (held) game.StageCheck(-1,Role.Line,at+Vector2.right*3).HoldFire=pilots.HoldFire=true;
                int reported=game.Ticks;
                desk.Receive(new Sighting(9000,reported,"Test",at,Vector2.right,Role.Line),reported);
                Require(game.SetPatrol(group,at,true)==null,"Patrol refused");
                game.AdvanceSeconds(25);
                Require(HeavyWeapons.StoodQuiet(desk,game.Map,at,reported)!=held && (held || !desk.Contacts.ContainsKey(9000)),
                    held ? "A spot with the enemy in view was taken for empty" : "The empty spot stayed marked under the drone");
            }
        }

        static void DirectOrders()
        {
            for (int seat=0;seat<4;seat++)
            {
                var game=new Skirmish(CheckTerrain.Flat(),new MatchRules(BattleMode.Conquest,versus:true,teamCount:4,aiMask:0));
                int side=game.Viewer=MatchRules.SideAt(seat);
                var at=game.Map.Size.Center;
                var squad=game.StageCheck(side,Role.Line,at);
                var group=game.Desk(side).Units[squad.Id];
                game.AdvanceTicks(Production.TicksPerSecond);
                squad.NextReport=int.MaxValue;
                squad.FreeChannel=game.Ticks+3*Production.TicksPerSecond;
                int busy=squad.FreeChannel;
                for (int i=0;i<6;i++)
                {
                    Require(game.Move(group,at+Vector2.right*(i%2==0 ? -30 : 30)),"refused a change of direction");
                    game.Tick();
                    Require(squad.LastReceived==0,"started a superseded order");
                }
                int due=group.OrderDue;
                Require(due-game.Ticks+1==Radio.OrderDelay(game.Of(side),group.Position,group) &&
                    due-game.Ticks+1<=.3f*Production.TicksPerSecond && squad.FreeChannel==busy,
                    "the order queued behind speech or disagreed with its preview");
                var leader=squad.Leader;
                var start=leader.Position;
                while (game.Ticks<due) game.Tick();
                Require(leader.LastOrder==group.Issued && leader.Position.x>start.x,$"Seat {side} at {game.Ticks} order {leader.LastOrder}/{group.Issued} from {start} to {leader.Position}, {leader.Duty}, {squad.Response}");
            }
        }

        static void RidgeContacts()
        {
            var layout=CheckTerrain.Flat();
            // Keep the opening patrol out of sight of the test ridge.
            layout.home=new Vector2(500,80);
            // A four-metre crest slopes down to the flag.
            for (int z=76;z<=156;z++)
            for (int x=98;x<=118;x++)
                layout.levels[z*(FieldSize.Standard.Width+1)+x]=checked((short)(10*(40-Math.Abs(z-116))));
            // The eastern ray from x=116 to x=110 crosses x=113 halfway to the flag.
            layout.levels[136*(FieldSize.Standard.Width+1)+113]+=120;
            // The diagonal between the two low corners crests at two metres.
            layout.levels[220*(FieldSize.Standard.Width+1)+61]=400;
            layout.levels[221*(FieldSize.Standard.Width+1)+60]=400;
            var game=new Skirmish(layout,new MatchRules(BattleMode.TownControl,versus:true));
            var map=game.Map;
            var town=new Vector2(110,156);
            var crest=town-Vector2.up*40;
            // Keep an upper-course bag over the centre line before the cut opens it.
            map.Excavate(crest-Vector2.right*8.6f,crest+Vector2.right*8.6f);
            float eye=Profile.Roster[(int)Role.Line].Eye;
            // The stacked bank blocks the watch until the firing bays open.
            CheckSight(map,crest,town,eye,false);
            for (int x=-6;x<=6;x+=2)
            {
                var bay=crest+Vector2.right*x;
                map.Excavate(bay,bay+Vector2.up);
            }
            CheckSight(map,crest,town,eye,true);
            CheckSight(map,crest-Vector2.right*6,town,eye,true);
            CheckSight(map,crest+Vector2.right*6,town,eye,false);
            CheckSight(map,crest-Vector2.up*40,town,eye,false);

            // Start with nobody on the ridge. A new observation must recheck
            // the missed camera sample without giving the others rear vision.
            var guests=game.StageCheck(-1,Role.Line,town);
            guests.People.HoldShots();
            game.Tick();
            var watch=game.StageCheck(1,Role.Line,crest);
            foreach (var p in watch.People)
            {
                p.Position=p.Previous=p.Goal=crest+Vector2.right*((p.Slot-2)*2);
                p.HoldShots();
                p.Facing=p==watch.Leader ? Vector2.up : Vector2.down;
            }
            watch.Leader.NextCheck=0;
            var listener=watch.People[1];
            game.Tick();
            var contact=watch.Leader.Target;
            Require(contact?.Team==guests && contact.SightAt(0).LiveWitness!=null && !listener.Heard.HasValue &&
                !listener.Seen.HasValue,"Missed a direct observation or shared it before delivery");
            Require(game.AdvanceUntil(Production.TicksPerSecond,()=>listener.Heard.HasValue) &&
                Array.Exists(guests.People,p=>p.Key==listener.Heard?.Key && p.SightAt(0).LiveWitness==watch.Leader) &&
                !listener.Seen.HasValue && listener.Target==null,
                "A local report was lost or granted a personal contact");
            Require(game.AdvanceUntil(Production.TicksPerSecond,()=>listener.Target!=null) && listener.Target?.Team==guests &&
                listener.Seen?.Key==listener.Target.Key,"A stationary listener never looked toward the report");
            map.BlockSite((crest+town)*.5f,6,6);
            game.Tick();
            Require(listener.Target==null && contact.SightAt(0).LiveWitness==null && listener.Seen.HasValue,
                "A new obstruction preserved sight or erased the report");

            // Keep the driver and target clear of the forward patrol and ridge witnesses.
            var observer=game.StageCheck(1,Role.Hauler,new Vector2(330.5f,400.5f)).Leader;
            observer.Facing=Vector2.down;
            var hidden=observer.Position+Vector2.down*(observer.Sight+1);
            var edge=game.StageCheck(-1,Role.Hauler,hidden).Leader;
            game.Tick();
            Require(edge.SightAt(0).LiveWitness==null,"Saw beyond the sight boundary");
            edge.Position+=Vector2.up*2;
            observer.NextCheck=0;
            game.Tick();
            Require(observer.Target==null && observer.Seen?.Key==edge.Key && edge.SightAt(0).LiveWitness==observer,
                "The first report after a miss had no live view");
            edge.Previous=hidden;
            var samples=new System.Collections.Generic.List<VisibleEnemy>();
            game.Viewer=-1;
            game.VisibleEnemies(0,samples);
            Require(!samples.Exists(e=>e.Key==edge.Key) && samples.Exists(e=>e.Key==observer.Key),
                "Switching sides reused the other view");
            game.Viewer=1;
            game.VisibleEnemies(0,samples);
            Require(samples.Exists(e=>e.Key==edge.Key && e.Motion.Position==edge.Position),
                "Reacquisition showed the previous hidden position");

            edge.Position=hidden;
            game.Tick();
            Require(edge.SightAt(0).LiveWitness==observer,"An uninterrupted view lost its release margin");

            // A loss between frames still belongs to the last uninterrupted view.
            edge.Position+=Vector2.down;
            edge.Wound(false,game.Ticks+1);
            game.Tick();
            Require(game.WitnessedLoss(edge.Key,game.Ticks),"An event discarded the current witness at the sight boundary");

            SightCells(map);
            ReportConfidence(map);
            ContactAge(map);
            SimultaneousReports(map,town);
        }

        // A scout drone comes over a squad in a street. With nothing else to do they all react within a second: one keeps his rifle on it
        // from shot to shot, the others get off the road once and stay. Whoever is to hold his ground only looks up.
        static void Overflown()
        {
            foreach (bool hold in new[]{false,true})
            {
                var game=new Skirmish(Vale.Load(District.Fallujah),new MatchRules(BattleMode.TownControl,versus:true,aiMask:0),3);
                var map=game.Map;
                var at=new Vector2(724,142);
                var squad=game.StageCheck(1,Role.Line,at);
                var unit=game.Desk(1).Units[squad.Id];
                var pilots=game.StageCheck(-1,Role.Drone,at+Vector2.left*140);
                var flight=game.Desk(-1).Units[pilots.Id];
                pilots.HoldFire=true;
                if (hold) Require(game.HoldOrder(unit)==null,"The squad can't hold");
                Require(game.Wait(()=>flight.Scouting,30),"The scout never took off");
                var drone=pilots.Drone;
                drone.DroneTask=Patrol.Hover;
                drone.PatrolCenter=at+Vector2.left*24;
                drone.DronePoint=drone.PreviousDronePoint=at+Vector2.left*70;
                Require(game.Wait(()=>squad.Overheard.since>0 || squad.Overhead.until>0,10),"Nobody heard the scout");
                int since=game.Ticks, reacted=0, went=0, again=0;
                var last=new int[squad.People.Length];
                var from=Array.ConvertAll(squad.People,p=>p.Position);
                bool raised=false, lowered=false, checkedCourse=false;
                float worst=0;
                for (int i=0;i<20*Production.TicksPerSecond && flight.Scouting;i++)
                {
                    game.Tick();
                    if (!checkedCourse && !hold && unit.EnRoute)
                    {
                        game.UpdateCourse(unit);
                        Require(unit.Course.Count==0,"Men finding cover drew a march back into the street");
                        checkedCourse=true;
                    }
                    foreach (var p in squad.People)
                    {
                        var pose=new Motion(p,1,game.Ticks,forView:true);
                        if (i<Production.TicksPerSecond && (pose.StreetLook.y>0 || pose.Aiming && pose.GunSlope>0 || p.Walking)) reacted|=1<<p.Slot;
                        if (p.Position!=p.Previous)
                        {
                            if (last[p.Slot]==0 || game.Ticks-last[p.Slot]>Production.TicksPerSecond)
                                if ((went>>p.Slot&1)==0) went|=1<<p.Slot; else again|=1<<p.Slot;
                            last[p.Slot]=game.Ticks;
                        }
                        if (drone.Defender!=p || !flight.Scouting) continue;
                        raised|=pose.Aiming;
                        lowered|=raised && !pose.Aiming;
                        if (pose.Aiming) worst=Mathf.Max(worst,Vector3.Angle(pose.ActionFacing.World(pose.GunSlope),
                            drone.DronePoint.World(map.Elevation(drone.DronePoint)+VehicleLibrary.DroneHeight)-game.FiringPoint(p)));
                    }
                }
                int all=(1<<squad.People.Length)-1;
                Require(hold || checkedCourse,"No report of the squad moving to cover reached the player");
                Require(reacted==all,$"Within a second of the first sound of a scout only {Convert.ToString(reacted,2)} of the squad reacted (hold {hold})");
                Require(raised && !lowered && worst<5,$"The rifle came off the scout: raised {raised}, lowered {lowered}, {worst:F0} degrees off (hold {hold})");
                int open=0;
                foreach (var p in squad.People)
                    if (hold ? p.Position!=from[p.Slot] : !map.AtEdge(p.Position)) ++open;
                Require(hold ? open==0 : open<=1 && again==0,hold ? $"{open} of a squad on hold left their places for a scout" :
                    $"Under a scout {open} still stand in the open, {Convert.ToString(again,2)} moved twice");
            }
        }

        static void WitnessedFire()
        {
            var layout=CheckTerrain.Flat();
            var game=new Skirmish(layout,new MatchRules(BattleMode.Conquest,teamCount:3));
            var at=new Vector2(410,370);
            var squad=game.StageCheck(1,Role.Line,at).People;
            var enemies=game.StageCheck(-1,Role.Sniper,at+Vector2.right*18).People;
            var thrower=squad[0];
            var target=enemies[0];
            var second=enemies[1];
            thrower.Position=at;
            thrower.Facing=Vector2.right;
            target.Position=at+Vector2.right*18;
            second.Position=target.Position+Vector2.up;
            second.Ducked=true;
            int stock=thrower.Grenades;
            Require(!game.TryThrow(thrower,target) && thrower.Grenades==stock,"An unseen neighbour prompted a grenade");
            second.Ducked=false;
            squad[1].Position=target.Position+Vector2.down;
            Require(!game.TryThrow(thrower,target),"Ignored a friendly in the blast area");
            squad[1].Position=at;
            Require(game.TryThrow(thrower,target) && thrower.Grenades==stock-1,
                "A visible pair did not qualify after the friendly moved away");

            // Neither the receiving team nor the third army witnessed this launch.
            foreach (var team in game.Teams(-1)) team.Isolated=true;
            foreach (var team in game.Teams(2)) team.Isolated=true;
            at+=Vector2.up*80;
            var gun=game.StageCheck(1,Role.AntiArmor,at).People[0];
            var truck=game.StageCheck(-1,Role.Hauler,at+Vector2.right*40).Leader;
            truck.Team.Isolated=true;
            var flight=game.StageShot(gun,truck);
            for (int i=0;i<16 && flight.Strike!=Strike.Armor;++i) flight=game.StageShot(gun,truck);
            Require(flight.Hit && flight.Strike==Strike.Armor && flight.Bend!=default && flight.ImpactNormal!=default,
                "Missing physical rocket contact");
            foreach (int side in new[]{-1,2})
            {
                game.Viewer=side;
                var report=game.Shots[^1];
                Require(!report.Seen && report.Shooter<0 && report.Slot<0 && report.Muzzle==report.Impact &&
                    report.Bend==default && report.ImpactTangent==-report.ImpactNormal &&
                    !(side==-1 ? report.Impact!=flight.Impact || report.ImpactNormal!=flight.ImpactNormal ||
                    report.LandingTick!=flight.LandingTick : !report.DepartureOnly || report.Impact!=default),
                    "An unseen rocket exposed its origin or lost a witnessed impact");
            }
            truck.Team.Isolated=false;
            game.AdvanceTicks(flight.FlightTicks);
            Require(truck.Injuries!=0,"Redacting a launch prevented physical damage");
            Reloads(game,target);
        }

        static void Reloads(Skirmish game,Person target)
        {
            var team=game.StageCheck(1,Role.Line,new Vector2(240,410));
            var p=team.Leader;
            int tick=game.Ticks;
            p.Ammo=1;
            Require(p.SpendRound(),"Last rifle round unavailable");
            p.Cycle(tick,25,0,target,false,out _);
            tick+=200;
            p.AdvanceReload(tick);
            Require(p.Ammo==0 && p.PersonalFeed.Loaded==0 && p.Burst==0,"An empty rifle reloaded without ammunition");
            int stock=team.Reserve;
            game.Distribute(game.Company);
            Require(!p.Ready(tick),"A dry volunteer became ready before starting a reload");
            p.AdvanceReload(tick);
            int due=p.PersonalFeed.ReloadUntil;
            Require(due>tick && !p.Ready(due-1) && p.Ammo!=0 && team.Reserve+p.Ammo==stock,
                "Dry rifle skipped its reload or created ammunition");
            game.Distribute(game.Company);
            p.AdvanceReload(due-1);
            Require(p.PersonalFeed.Loaded==0 && p.PersonalFeed.ReloadUntil==due,"A top-up changed the active reload");
            p.AdvanceReload(due);
            Require(p.Ready(due) && p.PersonalFeed.Loaded==p.Ammo && team.Reserve+p.Ammo==stock,
                "Missing paid rifle rounds after reload");

            int loaded=p.PersonalFeed.Loaded;
            game.Distribute(game.Company);
            Require(p.Ammo>loaded && p.PersonalFeed.Loaded==loaded,"The truck topped up a magazine in use");
            uint lan=game.LanFingerprint();
            ulong state=game.StateHash();
            --p.PersonalFeed.Loaded;
            Require(lan!=game.LanFingerprint() && state!=game.StateHash(),"Magazine divergence went unnoticed");
            ++p.PersonalFeed.Loaded;
            var mode=p.PersonalFeed.Mode;
            p.PersonalFeed.Mode=FireMode.Dump;
            Require(lan!=game.LanFingerprint() && state!=game.StateHash(),"Fire mode divergence went unnoticed");
            p.PersonalFeed.Mode=mode;
            ++p.PersonalFeed.Fired;
            Require(lan!=game.LanFingerprint() && state!=game.StateHash(),"Recoil divergence went unnoticed");
            --p.PersonalFeed.Fired;
            Require(lan==game.LanFingerprint() && state==game.StateHash(),"Restoring the magazine did not restore both hashes");
        }

        static void CheckSight(Battlefield map,Vector2 a,Vector2 b,float height,bool clear)
        {
            // Also walk the reverse line without the shared terrain cache.
            bool forward=map.ClearSight(a,height,b,height), reverse=map.ClearSight(b,height,a,height);
            bool uncached=map.ClearViewAt(b,map.Elevation(b)+height,a,map.Elevation(a)+height);
            Require(forward==clear && reverse==clear && uncached==clear,
                $"Sight {a} to {b} at {height} m expected {clear}, forward {forward}, reverse {reverse}, uncached {uncached}");
        }

        static void SightCells(Battlefield map)
        {
            var start=new Vector2(80,120);
            var end=new Vector2(92,120);
            map.Excavate(start,end);
            CheckSight(map,start,end,.8f,true);
            map.BlockSite(new Vector2(86.5f,120.5f),.2f);
            CheckSight(map,start,end,.8f,false);

            // Look over the unbagged end to isolate the narrow crest of the spoil.
            var floor=new Vector2(180,200);
            map.Excavate(floor-Vector2.up*8,floor);
            CheckSight(map,floor,floor+Vector2.up*40,1.4f,false);
            CheckSight(map,floor,floor+Vector2.up*40,1.45f,true);

            // The segment crosses the corner (108,156), never the cell to its northwest.
            var a=new Vector2(28,142);
            var b=new Vector2(228,177);
            map.BlockSite(new Vector2(107.5f,156.5f),.2f);
            CheckSight(map,a,b,1.5f,true);
            map.BlockSite(new Vector2(108.5f,156.5f),.2f);
            CheckSight(map,a,b,1.5f,false);

            // After two detailed tiles and one clear tile, lowering the start
            // by one float step clips the cell just below the corner (32,247).
            a=new Vector2(20,245.5f);
            b=new Vector2(36,247.5f);
            map.BlockSite(new Vector2(22.5f,244.5f),.2f);
            map.BlockSite(new Vector2(26.5f,245.5f),.2f);
            map.BlockSite(new Vector2(32.5f,246.5f),.2f);
            CheckSight(map,a,b,1.5f,true);
            CheckSight(map,new Vector2(20,245.49998f),b,1.5f,false);

            // Cross several empty blocks, then just graze (128,320) after construction.
            a=new Vector2(16,306);
            b=new Vector2(176,326);
            CheckSight(map,a,b,1.5f,true);
            map.BlockSite(new Vector2(128.5f,319.5f),.2f);
            CheckSight(map,a,b,1.5f,true);
            CheckSight(map,new Vector2(16,305.99997f),b,1.5f,false);

            // A falling diagonal only touches the corner. Moving it uphill
            // crosses a short piece of the cell between the old samples.
            a=new Vector2(40,210);
            b=new Vector2(50,200);
            map.BlockSite(new Vector2(45.5f,205.5f),.2f);
            CheckSight(map,a,b,1.5f,true);
            map.BlockSite(new Vector2(47.5f,203.5f),.2f);
            CheckSight(map,new Vector2(46,204.25f),new Vector2(56,194.25f),1.5f,false);
            a=new Vector2(60,220);
            CheckSight(map,a,a+Vector2.one,1.9f,false);
            CheckSight(map,a,a+Vector2.one,2.1f,true);

            // Travel west from a tile boundary. The line just clears the next
            // tile at its edge and never enters either cell beyond the endpoints.
            var west=new Vector2(80,224.5f);
            var east=new Vector2(96,224.5f);
            var lip=new Vector2(87.5f,224.5f);
            map.BlockSite(west-Vector2.right*.5f,.2f,4);
            map.BlockSite(east+Vector2.right*.5f,.2f,4);
            map.BlockSite(lip,.2f,2);
            Require(!map.ClearView(west,2.99f,east,1) && map.ClearView(west,3,east,1),
                "Wrong clearance at a tile edge or endpoint");
            int traces=map.SightTraces;
            Require(map.ClearView(east,1,west,3) && map.SightTraces==traces,"Failed to share the reverse line");
            Require(!map.ClearView(east,1,west,2.99f) && map.ClearView(west,3,east,1) && map.SightTraces==traces,
                "Alternating views through the same cells lost a terrain trace");
            // Distant construction leaves both solid traces reusable. Smoke still moves through them.
            map.Excavate(new Vector2(38,184),new Vector2(46,184));
            map.BlockSite(new Vector2(42,190),.2f);
            map.AddSmoke(lip.World(0),0);
            map.AdvanceSmoke(48);
            Require(!map.ClearSight(west,3,east,1) && map.ClearView(east,1,west,3) && !map.ClearView(west,2.99f,east,1),
                "A reused terrain trace hid the smoke or changed the solid edge");
            var moving=west+Vector2.right*.25f;
            Require(!map.ClearGroundSight(moving,3,0,east,3,0) && map.SightTraces==traces,
                "A fresh sight line through dense smoke traced the ground");
            map.AdvanceSmoke(SmokeCloud.Lifetime);
            Require(map.ClearSight(east,1,west,3) && map.SightTraces==traces,
                "Distant work retraced the ridge or the smoke never cleared");
            map.BlockSite(lip,.2f,2.01f);
            map.BlockSite(new Vector2(44,190),.2f);
            Require(!map.ClearView(east,1,west,3),"Stale height at the tile edge");
            Require(!map.ClearView(west,2.99f,east,1) && map.SightTraces==traces+2,
                "Changing the tile left a cached view intact");
            Require(map.ClearGroundSight(east,3,0,moving,3,0) && map.SightTraces==traces+3,
                "Expired smoke left a solid blocker on a moving sight line");
            Battlefield.SightHint ridge=default;
            Require(!map.ClearGroundSight(west,1,0,east,1,0,ref ridge) && ridge.Cell!=0,
                "The ridge did not block the low sight line");
            map.AddSmoke(lip.World(0),0);
            map.AdvanceSmoke(48);
            Require(!map.ClearGroundSight(moving,3,0,east,3,0,ref ridge,moving:true) && ridge.Cell==0,
                "Moving above the ridge lost the smoke or retained the old obstruction");
            map.AdvanceSmoke(SmokeCloud.Lifetime);
            Require(map.ClearGroundSight(moving,3,0,east,3,0,ref ridge),
                "A stationary observer failed to see over the ridge after smoke cleared");

            // Only the sample at x=128 raises this line on the previous block's side of the seam.
            a=new Vector2(127.875f,188.5f);
            b=new Vector2(127.875f,196.5f);
            CheckSight(map,a,b,.03f,true);
            map.Excavate(new Vector2(129.75f,192.5f),new Vector2(137.75f,192.5f));
            CheckSight(map,a,b,.03f,false);

            // On the lower slope the floor stays level above the downhill window.
            var farm=new Structure(0,"Farm",null,new Vector2(108,80),0,3.6f,map.Routes);
            var window=farm.Window(0);
            var outside=window+farm.Facing(0)*20;
            float eye=Profile.Roster[(int)Role.Line].Eye;
            float windowEye=eye+farm.Floor;
            map.BlockSite(window+farm.Facing(0)*6,.2f,windowEye);
            Require(map.ClearSight(window,windowEye,outside,eye,farm) && map.ClearSight(outside,eye,window,windowEye,null,farm) &&
                !map.ClearSight(window,windowEye,outside,eye),"The downhill window and the ground below used the same height");
        }

        static void ReportConfidence(Battlefield map)
        {
            var p=new Section(0,1,Role.Hauler,"Truck 01",map.Yard,-1,map,1).Leader;
            var parked=new Sighting(p,10,"Observer");
            p.Velocity=Vector2.right;
            var moving=new Sighting(p,10,"Observer");
            int now=10+10*Production.TicksPerSecond;
            float near=Laws.ReportChance(moving,now,4);
            Require(near>0 && near<.5f && Laws.ReportChance(parked,now,4)>.5f &&
                Laws.ReportChance(moving,now,Town.SearchRadius)>near,"Motion or search radius lost");
            var edge=moving.Position+Vector2.right*(Skirmish.ContestRadius-4);
            Require(moving.CloseTo(edge,moving.At) && !moving.CloseTo(edge,now) && parked.CloseTo(edge,now),
                "A nearby report ignored the remaining distance to the boundary");
            p.Position+=Vector2.right*100;
            p.Velocity=default;
            Require(Laws.ReportChance(moving,now,4)==near && Laws.ReportChance(moving,now+1,4)<near &&
                Laws.ReportChance(moving,10,4)==1 && Laws.ReportChance(moving,9,4)==0 && Laws.ReportChance(moving,now,0)==0,
                "Confidence used live data or the wrong clock");

            var desk=new CommandPost();
            desk.Receive(new Sighting(p,9,"Observer"),9);
            desk.Expire(now);
            Require(desk.Contacts.ContainsKey(p.Key),"Parked marker faded early");
            desk.Receive(moving,now);
            Require(!desk.Contacts.ContainsKey(p.Key),"A late departure left a parked marker");
            Require(desk.Log.Count==2 && desk.Log[0].Position==null && desk.Log[0].ObservedAt==moving.At,
                "A late report lost its call or gave away a stale position");
            desk.Receive(parked,now);
            Require(!desk.Contacts.ContainsKey(p.Key) && desk.Log.Count==2,"A duplicate restored a retired fix or repeated the call");
            var other=new CommandPost();
            other.Receive(new Sighting(p,9,"Observer"),9);
            other.Expire(9);
            other.Receive(moving,moving.At);
            other.Expire(now);
            Require(other.Contacts.Count==0,"Departure failed to advance the marker review");
            other.Receive(new Sighting(p,9,"Observer"),now);
            Require(!other.Contacts.ContainsKey(p.Key),"A delayed parked fix overruled a departure");
            other.ReviewPending=false;
            var retired=Skirmish.LanHash.Start;
            var empty=retired;
            retired.Reports(other);
            empty.Reports(new CommandPost());
            Require(retired.Value!=empty.Value,"The fingerprint lost a retired fix");
            desk.Receive(new Sighting(p,now,"Observer"),now);
            Require(desk.Contacts.ContainsKey(p.Key),"Fresh fix failed to restore the marker");
        }

        static void ContactAge(Battlefield map)
        {
            var team=new Section(0,1,Role.Line,"Watch",map.Yard,-1,map,0);
            var desk=new CommandPost();
            desk.Register(team);
            var radio=new Radio(desk,map.Yard);
            var group=desk.Units[0];
            Sighting Seen(int tick) => new(42,tick,team.Call,map.Yard,Vector2.up,Role.Line);
            team.Leader.Heard=Seen(17);
            desk.Receive(Seen(17),18);
            desk.Receive(new RollCall(team,18),19);
            desk.ReviewPending=false;
            radio.Advance(101);
            Require(group.Contact && !desk.ReviewPending,"Contact expired early");
            radio.Advance(102);
            Require(!group.Contact && desk.ReviewPending && group.People[0].Shared?.At==17 && desk.Contacts.ContainsKey(42),
                "A silent unit kept live contact or lost its last report");
            desk.ReviewPending=false;
            team.Leader.See(Seen(103));
            desk.Receive(new RollCall(team,103),104);
            Require(group.Contact && desk.ReviewPending,"Fresh contact went unnoticed");
            var observer=team.Leader;
            observer.Health=Condition.Unable;
            team.LocalReports[observer.Slot]=new PersonReport(observer,105);
            desk.Receive(new RollCall(team,106),107);
            Require(!group.Contact && group.People[observer.Slot].Direct?.At==103,
                "An incapacitated observer kept a live contact or lost its history");

            // A roll call brings the fix its unit had, never a newer one of its own, and the map keeps that after the unit falls silent.
            int expiry=103;
            while (Laws.ReportChance(Seen(103),expiry,Laws.MarkerRadius)>.5f) ++expiry;
            radio.Advance(expiry-1);
            Require(desk.Contacts[42].At==103,"A roll call moved the map marker");
            radio.Advance(expiry);
            Require(!desk.Contacts.ContainsKey(42),"A map marker outlived its report");

            // One soldier's memory is separate from the map and the squad's live warning.
            var watch=new Section(0,1,Role.Line,"Relief",map.Yard,-1,map,0);
            var post=new CommandPost();
            post.Register(watch);
            watch.Leader.Heard=new Sighting(42,17,"Neighbour",map.Yard+Vector2.right,Vector2.up,Role.Line);
            watch.Leader.See(Seen(17));
            post.Receive(new RollCall(watch,18),19);
            var picture=new System.Collections.Generic.Dictionary<int,Sighting>();
            int end=17+CommandPost.Expiry;
            post.CopyContacts(picture,end-1,post.Units[0],watch.Leader.Slot);
            Require(picture[42].Position==map.Yard && post.Contacts.Count==1 && post.Contacts[42].Position==map.Yard,
                "Shared report won a tie, or the roll call put more than its own sighting on the map");
            picture.Clear();
            post.CopyContacts(picture,end,post.Units[0],watch.Leader.Slot);
            Require(picture.Count==0,"Member history outlived its last tick");

            // A warning alone must not invent a direction. The map is north up even when the camera turns.
            desk.Incoming(team,110);
            Require(FieldHud.MapFire(group,110)==0,"Incoming rounds supplied an unknown bearing");
            var north=Group.Octant(Vector2.up);
            var west=Group.Octant(Vector2.left);
            for (int i=0;i<2;i++)
            {
                var p=team.People[i+1];
                p.Suppress(p.Position+(i==0?Vector2.up:Vector2.left)*30,.3f,111);
                team.LocalReports[p.Slot]=new PersonReport(p,111);
            }
            desk.Receive(new RollCall(team,111),112);
            Require(FieldHud.MapFire(group,112)==((1<<north)|(1<<west)) &&
                FieldHud.MapBearing(north).y<-.99f && FieldHud.MapBearing(west).x<-.99f,
                "Corner map lost or reversed a reported fire sector");
            Require(FieldHud.MapFire(group,group.ReportedAt+Group.FireQuietTicks)==0,
                "A silent report kept its incoming fire arrows");

            var cluster=new FieldHud.EnemyCluster { Plate=new Rect(100,50,80,44) };
            for (int degrees=0;degrees<360;degrees++)
            {
                float angle=degrees*Mathf.Deg2Rad;
                var bearing=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                var (tip,area,slide)=FieldHud.FireMarker(cluster.Plate,bearing);
                Require(Vector2.Dot((tip-cluster.Plate.center).normalized,bearing)>.999f && area.Contains(tip),
                    "Fire marker lost its bearing");
                for (int lane=-1;lane<=1;lane++)
                    Require(!cluster.Plate.Overlaps(new Rect(area.position+slide*lane,area.size)),
                        "The unit's own badge prevented its incoming fire marker");
            }
            cluster.Add(1,20,false);
            cluster.Add(2,2,false);
            Require(cluster.First==2 && cluster.Visible==0,"Map lost the latest report");
            Require(!cluster.CanTarget(cluster.Plate.center),"An old report accepted a target");
            cluster.Add(3,10,true);
            var shoulder=cluster.Plate.min+Vector2.Scale(cluster.Plate.size,new Vector2(.2f,.1f));
            Require(cluster.CanTarget(cluster.Plate.center) && cluster.CanTarget(shoulder) &&
                cluster.CanTarget(cluster.Plate.min) && !cluster.CanTarget(cluster.Plate.min-5*Vector2.one),"Contact picking disagrees with the sides of the plate");
            cluster.Add(4,1,false);
            Require(cluster.First==3 && cluster.Visible==1 && cluster.Count==4,
                "A newer historical report replaced the visible map icon");
            cluster.Add(5,5,true);
            cluster.Add(6,5,true);
            Require(cluster.First==5 && cluster.Age==5 && cluster.Visible==3 && cluster.Count==6,
                "Map lost the newest visible report or changed on a tie");
            var blink=new FieldHud.EnemyCluster { Plate=cluster.Plate };
            blink.Add(3,10,false,held:true);
            Require(blink.Showing && !blink.CanTarget(blink.Plate.center),"Held ink made a lost target live");
            blink.Add(5,0,true);
            Require(blink.MarkKey==cluster.MarkKey && blink.First==5 && blink.CanTarget(blink.Plate.center),
                "A change of visible gunner moved the sign or hid the live target");
        }

        static void SimultaneousReports(Battlefield map,Vector2 town)
        {
            var team=new Section(0,1,Role.Line,"Watch",map.Yard,-1,map,0);
            var desk=new CommandPost();
            desk.Register(team);
            var radio=new Radio(desk,map.Yard);
            radio.Advance(1);
            void Call(int slot,Vector2 point)
            {
                var p=team.People[slot];
                p.See(new Sighting(40+slot,1,team.Call,point,Vector2.up,Role.Line));
                radio.Share(p,p.DirectReport,false);
            }
            var far=town+Vector2.right*35;
            Call(1,town);
            Call(2,far);
            team.People[3].Position=team.Position+Vector2.right*30;
            Call(3,town+Vector2.left);
            radio.Advance(20);
            Require(desk.Contacts.Count==0 && team.Leader.Heard?.Position==far && !team.Leader.Seen.HasValue,
                "A local call bypassed the radio or granted direct sight");
            // Only the two calls already forwarded can survive loss of the relay.
            team.Leader.See(new Sighting(44,20,team.Call,town,Vector2.up,Role.Line));
            radio.Share(team.Leader,team.Leader.DirectReport,false);
            foreach (var member in team.People) member.Health=Condition.Unable;
            radio.Advance(40);
            radio.Advance(100);
            Require(desk.Contacts.Count==2 && desk.Contacts[41].Position==town && desk.Contacts[42].Position==far,
                "Simultaneous reports lost a caller or included an unheard one");
        }

        static void CaptureWithReport(Skirmish game)
        {
            while (game.Ticks<19) game.Tick();
            var desk=game.ResidentDesk;
            var at=game.Teams(-1)[0].Position;
            var site=new Site { Side=1,Type=Works.ForwardBase,Position=at,Capture=.96f,Name="Test" };
            int index=game.Company.Sites.Count;
            game.Company.Sites.Add(site);
            desk.BaseReport(index,at,true,19);
            game.Tick();
            Require(site.Lost && !desk.KnownBases.ContainsKey(index) && !desk.ReviewPending && game.LastCommandTick==20,
                "Capture missed the same-tick review");
            desk.BaseReport(index,at,true,19);
            Require(!desk.ReviewPending && !desk.KnownBases.ContainsKey(index),
                "Delayed scouting report restored a captured base");
        }

        static void ConversionRace(int first)
        {
            var game=Vale.Load().Duel();
            // The hall has two working faces outside the opposing machine's standoff.
            var house=game.Map.Structures.Find(b=>b.Model=="GoodsHall");
            var winner=game.Of(first);
            var loser=game.Of(-first);
            var desk=game.Desk(loser.Side);
            var forces=new[]{game.Company,game.Rival};
            foreach (var f in forces)
            {
                f.Personnel=1;
                var type=f==winner ? Works.Relay : Works.Clinic;
                game.StageCheck(f.Side,Role.Mole,house.Center+Vector2.up*(13*f.Side));
                var refusal=game.Refit(house,type,side:f.Side).Error;
                Require(refusal==null,refusal);
            }

            game.Tick();
            var opening=winner.Works[0];
            var cancelled=loser.Works[0];
            Require(opening.Done==0 && cancelled.Done==0,"A conversion advanced before its excavator arrived");
            while ((!opening.Excavating || !cancelled.Excavating) && game.Ticks<20*Production.TicksPerSecond)
                game.Tick();
            Require(house.Side==0 && opening.Excavating && cancelled.Excavating && opening.Done>0 && cancelled.Done>0,
                $"Expected two machines on neutral {house.Name}, side {house.Side}, work {opening.Done}/{cancelled.Done}");

            opening.Done=.99999f;
            cancelled.Done=.5f;
            float supplies=loser.Supplies+cancelled.CancellationRefund;
            int personnel=loser.Personnel+cancelled.Staff;
            int notices=0;
            string notice=null;
            desk.Notice+=text=>{ ++notices; notice=text; };
            game.Tick();
            var site=house.Service;
            Require(site!=null && site.Side==first && site.Type==opening.Type && site.Host==house && !site.Seen &&
                winner.Sites.Contains(site) && !winner.Works.Contains(opening) && !loser.Works.Contains(cancelled),
                $"Side {first} did not win sole use of the house");
            Require(loser.Supplies==supplies && loser.Personnel==personnel && notices==1,
                "Conversion refund or cancellation notice was lost");

            game.Viewer=first;
            string Blockage() => game.PlanLine(loser,Works.Wire,new(){house.Center,house.Door},out _,out _,out _);
            var hidden=Blockage();
            Require(game.GroundAt(Works.Trench,house.Center)?.Contains(site.Name)==true && hidden?.Contains(house.Name)==true &&
                !hidden.Contains(site.Plan.Name),"A placement message used the viewer's knowledge for the other side");

            game.Cancel(cancelled);
            var late=new BattleOrder(Request.CancelWork) { Side=loser.Side, Ticket=cancelled.Ticket };
            Require(!late.Apply(game).Ok && loser.Supplies==supplies && loser.Personnel==personnel && notices==1,
                "A repeat cancellation changed the conversion result");
            bool NamesService(string text) => text?.Contains(site.Plan.Name,StringComparison.OrdinalIgnoreCase)==true;
            Require(!site.Seen && !NamesService(notice) && !desk.Log.Exists(d=>NamesService(d.Text)) &&
                !desk.Units.Exists(g=>NamesService(g.Feedback)),"Cancellation disclosed the rival service");
            site.Seen=true;
            Require(Blockage()?.Contains(site.Name)==true,"A reported service stayed hidden from the other side");
        }

        // Two excavators dig and a gun is reported in view of the front one. Its crew waits out of sight, keeps the job
        // and goes back once the gun is gone. When an enemy squad walks into the site the crew drops that job, only its
        // own, drives off and isn't sent back to it.
        static void RecalledCrew()
        {
            var game=new Skirmish(CheckTerrain.Flat());
            var desk=game.ResidentDesk;
            (Section crew,Assignment job) Dig(Vector2 near)
            {
                var crew=game.StageCheck(-1,Role.Mole,near);
                crew.NextReport=game.Ticks+1;
                game.Rival.Supplies+=Skirmish.Price(Works.Bunker);
                game.Rival.Personnel+=Blueprint.Of(Works.Bunker).Staff;
                var plot=game.FindSite(game.Rival,Works.Bunker,near,0,8) ?? near;
                var refusal=game.Commission(Works.Bunker,plot,null,0,new[]{desk.Units[crew.Id]},side:-1);
                Require(refusal==null,$"No room for a bunker at {plot}: {refusal}");
                return (crew,game.Rival.Works[^1]);
            }
            var front=Dig(game.Map.Size.Center);
            var rear=Dig(front.job.Start+(game.Rival.Yard-front.job.Start).normalized*(Person.RifleRange+15));
            Require(game.AdvanceUntil(400,()=>rear.crew.Work!=null && front.crew.Work!=null &&
                !desk.Units[front.crew.Id].Pending) && rear.crew.Work==rear.job && front.crew.Work==front.job,
                "Two excavators never started");
            var ahead=(front.job.Start-game.Rival.Yard).normalized;
            // It keeps its job and stays away from it.
            bool Away() => front.crew.PausedFor==OrderPause.RoadClosed && front.crew.Work==front.job;
            bool left=false;
            Sighting gun=default;
            for (int i=0;i<300;i++)
            {
                gun=new Sighting(1000,game.Ticks,"Test",front.job.Start+ahead*(Person.RifleRange-20),Vector2.left,Role.Line);
                desk.Receive(gun,game.Ticks);
                game.Tick();
                Require(!left || Away(),"The crew was sent back into view of the gun");
                left=Away();
            }
            Require(left && game.Rival.Works.Contains(front.job) && rear.crew.Work==rear.job,
                "A gun in view of one site stopped the wrong crew or took its job away");
            while (gun.Located(game.Ticks)) game.Tick();
            Require(game.AdvanceUntil(400,()=>!Away() && front.crew.Work==front.job),
                "The crew never went back once the gun had probably gone");
            var site=front.job.Start;
            game.StageCheck(1,Role.Line,site+ahead*6).HoldFire=true;
            Require(game.AdvanceUntil(400,()=>!game.Rival.Works.Contains(front.job)) && front.crew.Work==null,
                "An excavator kept digging among enemy soldiers");
            Require(rear.job.Progress>=1 || rear.crew.Work==rear.job,"An excavator that left took the job behind it along");
            game.AdvanceTicks(600);
            float gap=Vector2.Distance(front.crew.Leader.Position,site);
            Require(gap>=40 && !game.Rival.Works.Exists(w=>w!=rear.job && Vector2.Distance(w.Start,site)<Skirmish.ContestRadius),
                $"The crew waits {gap:F0} m from the fight or was sent back to it");
        }

        static void RollCalls()
        {
            var game=new Skirmish(Vale.Load(),CheckStage.InTheYard());
            var desk=game.ResidentDesk;
            var team=game.Teams(-1)[0];
            var group=desk.Units[0];
            desk.ReviewPending=false;
            team.Respond("Standing by");
            desk.Receive(new RollCall(team,8),9);
            Require(!desk.ReviewPending && group.Feedback=="Standing by","A change in radio wording triggered a review");
            team.Respond("Standing by",OrderReply.Unreachable);
            desk.Receive(new RollCall(team,9),10);
            Require(desk.ReviewPending && group.Reply==OrderReply.Unreachable,
                "A changed order result with the same wording was ignored");
            desk.ReviewPending=false;
            var routine=new RollCall(team,10);
            desk.Receive(routine,12);
            desk.Receive(routine,13);
            Require(!desk.ReviewPending && group.ReceivedAt==12 && group.ReportedAt==10,
                "Heartbeat or duplicate triggered a review");
            team.Wiped=true;
            foreach (var member in team.People) member.Health=Condition.Dead;
            var final=new RollCall(team,10);
            desk.Receive(final,14);
            Require(desk.ReviewPending && group.LostAt==14 && desk.Fatalities==team.People.Length,
                "Routine report masked final losses");
            desk.ReviewPending=false;
            desk.Receive(routine,15);
            desk.Receive(final,16);
            Require(!desk.ReviewPending && group.ReceivedAt==14 && !group.Ready,"Duplicate roll call reopened a loss");
            WorkEstimate(game);
        }

        static void WorkEstimate(Skirmish game)
        {
            var crew=game.Teams(1)[0];
            var group=game.Groups[0];
            void Report(int tick)
            {
                foreach (var p in crew.People) crew.LocalReports[p.Slot]=new PersonReport(p,tick);
                game.Headquarters.Receive(new RollCall(crew,tick),tick,fromRadio:true);
            }
            // A depot is the digger's work: a squad can dig a bunker now, and its losses would tell there.
            int Estimate() => game.BuildSeconds(Works.Depot,0,group,group.Position);
            crew.People[0].Duty=Duty.Resting;
            crew.People[1].Health=Condition.Unable;
            crew.People[2].Duty=Duty.Assisting;
            crew.People[3].Duty=Duty.Carrying;
            Report(1);
            Require(group.SpareReports.Count==1,"The private arrival report was not recycled");
            crew.Leader.Duty=Duty.Waiting;
            int nominal=game.BuildSeconds(Works.Depot,0,null,Vector2.positiveInfinity);
            Require(Estimate()==nominal,"A casualty changed the work estimate");
            Report(2);
            Require(game.BuildSeconds(Works.Depot,0,null,group.Position)==Estimate() && group.SpareReports.Count==2,
                "Preview required a selection or retained a radio packet");
            var snapshot=group.People;
            Report(3);
            Require(!group.SpareReports.Contains(snapshot) && snapshot[group.LeaderSlot].At==2,
                "A published roll call was reused");
        }
    }
}
